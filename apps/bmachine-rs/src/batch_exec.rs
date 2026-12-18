//! Eksekusi script Python BATCH — spawn via batch_wrapper.py, stream
//! log live, stop = bunuh seluruh tree proses (ala C# KillProcess).
//!
//! Rust HANYA menjalankan script (keputusan abeng 28 Nov 2026):
//! `python Scripts/batch_wrapper.py --target <nama> --pilihan <src>
//! --master <m1> --master2 <m2> --output <base> --okebase <oke>
//! [--master3 <m3>]`, env `BMACHINE_USER_NAME`. Satu root = satu
//! proses wrapper, berurutan, seperti C# `ExecuteMaster`.
//!
//! Stop: bunuh wrapper + semua descendant-nya satu-satu per-PID
//! (C# `Process.Kill(true)`). JANGAN group-kill (`kill -9 -<pgid>`):
//! sandbox di sini membunuh sesi pemanggil bila ada group-kill
//! (terbukti 28 Nov 2026, dua kali + eksperimen terisolasi).
//! Wrapper tetap di-spawn setsid (isolasi sinyal terminal);
//! pembunuhan tetap per-PID lewat /proc.
//! Python: `python3` di Linux (tidak ada `python` polos),
//! `python` di Windows (seperti C#).

use std::io::{BufRead, BufReader};
use std::process::{Child, Command, Stdio};
use std::sync::atomic::{AtomicBool, Ordering};
use std::sync::mpsc::{channel, Receiver, Sender};
use std::sync::{Arc, Mutex};

/// Pesan dari thread eksekusi ke UI (dibaca timer 200ms — pola sama
/// seperti `SheetsInboxMsg`).
#[derive(Debug)]
pub enum BatchExecMsg {
    Line(String),
    RootDone { root: String, code: i32 },
    AllDone,
    Stopped,
    Error(String),
}

/// State satu run BATCH yang sedang jalan (dipegang Arc di main.rs).
pub struct BatchRunHandle {
    pub running: AtomicBool,
    pub stop_requested: AtomicBool,
    /// PID wrapper yang sedang jalan (= PGID di Linux via setsid).
    pub current_pid: Mutex<Option<u32>>,
    pub rx: Mutex<Option<Receiver<BatchExecMsg>>>,
    /// Nama file script run saat ini (mis. "buat_master.py") — untuk
    /// menentukan `has-manifest` saat sukses.
    pub script_file: Mutex<String>,
    /// Ada root yang exit != 0 / error selama run ini.
    pub failed: AtomicBool,
}

impl BatchRunHandle {
    pub fn new() -> Self {
        BatchRunHandle {
            running: AtomicBool::new(false),
            stop_requested: AtomicBool::new(false),
            current_pid: Mutex::new(None),
            rx: Mutex::new(None),
            script_file: Mutex::new(String::new()),
            failed: AtomicBool::new(false),
        }
    }

    pub fn is_running(&self) -> bool {
        self.running.load(Ordering::SeqCst)
    }

    /// Minta berhenti + bunuh tree proses yang sedang jalan (bila ada).
    /// Aman dipanggil berkali-kali / saat tidak ada proses.
    pub fn stop(&self) {
        self.stop_requested.store(true, Ordering::SeqCst);
        if let Some(pid) = *self.current_pid.lock().unwrap() {
            kill_process_tree(pid);
        }
    }
}

/// Bunuh tree proses per-PID (bukan per process group).
///
/// JANGAN pakai `kill -9 -<pgid>`: terbukti 28 Nov 2026 — dua kali
/// Stop saat run aktif membunuh BUKAN hanya wrapper, melainkan juga
/// sesi exec pemanggil + aplikasi + Xvfb; eksperimen terisolasi
/// (`setsid sleep 60`, lalu `kill -9 -<pgid>`) membunuh sesi exec
/// yang sama sekali tidak terkait aplikasinya. Sandbox/runtime di
/// sini bereaksi terhadap group-kill dengan membunuh sesi pemanggil.
/// Karena itu: kumpulkan descendant lewat /proc, bunuh satu-satu
/// dengan PID positif (`libc::kill`), anak dulu baru induk.
/// Windows: `taskkill /T /F` (tetap — tree kill resmi di sana).
pub fn kill_process_tree(pid: u32) {
    #[cfg(target_os = "windows")]
    {
        // Item 14 (3 Des 2026): taskkill console tanpa
        // CREATE_NO_WINDOW bikin console kedip saat Stop.
        let mut cmd = Command::new("taskkill");
        cmd.args(["/PID", &pid.to_string(), "/T", "/F"]);
        crate::platform::no_console_window(&mut cmd);
        let _ = cmd.output();
    }
    #[cfg(not(target_os = "windows"))]
    {
        let victims = descendants(pid);
        for v in victims {
            unsafe {
                libc::kill(v as i32, libc::SIGKILL);
            }
        }
        unsafe {
            libc::kill(pid as i32, libc::SIGKILL);
        }
    }
}

/// Semua descendant (anak, cucu, ...) dari `root`, urutan anak-dulu
/// (BFS dibalik: parent selalu muncul setelah keturunannya).
/// Dibaca dari /proc (Linux). Bila /proc tak bisa dibaca, kembalikan
/// vec kosong — pemanggil tetap membunuh `root` sendiri.
#[cfg(not(target_os = "windows"))]
fn descendants(root: u32) -> Vec<u32> {
    use std::collections::HashMap;
    let mut children: HashMap<u32, Vec<u32>> = HashMap::new();
    let Ok(rd) = std::fs::read_dir("/proc") else {
        return Vec::new();
    };
    for e in rd.flatten() {
        let name = e.file_name();
        let Ok(pid) = name.to_string_lossy().parse::<u32>() else {
            continue;
        };
        let Ok(stat) = std::fs::read_to_string(format!("/proc/{}/stat", pid)) else {
            continue;
        };
        // Format: `pid (comm) state ppid ...` — comm bisa berisi
        // spasi/kurung, jadi cari ')' TERAKHIR lalu ambil field sesudahnya.
        let Some(close) = stat.rfind(')') else {
            continue;
        };
        let rest = &stat[close + 1..];
        let mut it = rest.split_whitespace();
        let _state = it.next();
        if let Some(ppid) = it.next().and_then(|s| s.parse::<u32>().ok()) {
            children.entry(ppid).or_default().push(pid);
        }
    }
    let mut out = Vec::new();
    let mut stack = vec![root];
    let mut bfs_order = Vec::new();
    while let Some(p) = stack.pop() {
        bfs_order.push(p);
        if let Some(kids) = children.get(&p) {
            for k in kids {
                stack.push(*k);
            }
        }
    }
    // bfs_order[0] = root; sisanya descendant (parent sebelum anak).
    // Dibalik -> anak sebelum parent.
    bfs_order.remove(0);
    bfs_order.reverse();
    out.append(&mut bfs_order);
    out
}

/// Python yang dipakai: `python3` di Linux, `python` di Windows.
pub fn python_cmd() -> &'static str {
    #[cfg(target_os = "windows")]
    {
        "python"
    }
    #[cfg(not(target_os = "windows"))]
    {
        "python3"
    }
}

/// Satu pemanggilan wrapper untuk satu root. Dipanggil dari thread
/// worker (berurutan per root). Mengembalikan exit code wrapper
/// (`None` bila proses mati oleh sinyal / gagal spawn — pemanggil
/// membedakan stop vs error lewat `stop_requested`).
#[allow(clippy::too_many_arguments)]
fn run_one_root(
    python: &str,
    wrapper: &std::path::Path,
    target: &str,
    pilihan: &str,
    master: &str,
    master2: &str,
    master3: &str,
    output: &str,
    okebase: &str,
    user_name: &str,
    // Path DB port Rust — diteruskan ke Python via env BMACHINE_DB_PATH
    // supaya skrip Master membaca pengaturan port ini, bukan DB C#.
    db_path: &str,
    tx: &Sender<BatchExecMsg>,
    handle: &Arc<BatchRunHandle>,
) -> Option<i32> {
    let mut cmd = Command::new(python);
    cmd.arg(wrapper)
        .arg("--target")
        .arg(target)
        .arg("--pilihan")
        .arg(pilihan)
        .arg("--master")
        .arg(master)
        .arg("--master2")
        .arg(master2)
        .arg("--output")
        .arg(output)
        .arg("--okebase")
        .arg(okebase)
        .env("BMACHINE_USER_NAME", user_name)
        .env("BMACHINE_DB_PATH", db_path)
        .env("PYTHONIOENCODING", "utf-8")
        .env("PYTHONUNBUFFERED", "1")
        .stdout(Stdio::piped())
        .stderr(Stdio::piped());
    if !master3.is_empty() {
        cmd.arg("--master3").arg(master3);
    }
    #[cfg(not(target_os = "windows"))]
    unsafe {
        // Process group sendiri (isolasi sinyal terminal). Stop
        // TIDAK memakai group-kill — lihat kill_process_tree.
        use std::os::unix::process::CommandExt;
        cmd.pre_exec(|| {
            if libc::setsid() == -1 {
                return Err(std::io::Error::last_os_error());
            }
            Ok(())
        });
    }
    // Item 14 (3 Des 2026): python console tanpa CREATE_NO_WINDOW
    // bikin console kedip di Windows; helper no-op di Linux.
    crate::platform::no_console_window(&mut cmd);
    let mut child: Child = match cmd.spawn() {
        Ok(c) => c,
        Err(e) => {
            let _ = tx.send(BatchExecMsg::Error(format!(
                "Gagal meluncurkan python ({}): {}",
                python, e
            )));
            return None;
        }
    };
    *handle.current_pid.lock().unwrap() = Some(child.id());
    let stdout = match child.stdout.take() {
        Some(s) => s,
        None => {
            let _ = tx.send(BatchExecMsg::Error(
                "Tidak bisa membaca stdout wrapper.".to_string(),
            ));
            return None;
        }
    };
    let stderr = match child.stderr.take() {
        Some(s) => s,
        None => {
            let _ = tx.send(BatchExecMsg::Error(
                "Tidak bisa membaca stderr wrapper.".to_string(),
            ));
            return None;
        }
    };
    // Reader stdout + stderr (dua thread, baris -> channel).
    // stderr wrapper berisi diagnostik "[DEBUG...]" — disaring di sini
    // (bukan error); error beneran ("ERROR: ...") diteruskan dengan
    // prefix "[ERROR] " ala C# onError.
    let tx_out = tx.clone();
    let t_out = std::thread::spawn(move || {
        let r = BufReader::new(stdout);
        for line in r.lines() {
            match line {
                Ok(l) => {
                    if tx_out.send(BatchExecMsg::Line(l)).is_err() {
                        break;
                    }
                }
                Err(_) => break,
            }
        }
    });
    let tx_err = tx.clone();
    let t_err = std::thread::spawn(move || {
        let r = BufReader::new(stderr);
        for line in r.lines() {
            match line {
                Ok(l) => {
                    let t = l.trim_start();
                    if t.starts_with("[DEBUG") {
                        continue;
                    }
                    if tx_err
                        .send(BatchExecMsg::Line(format!("[ERROR] {}", l)))
                        .is_err()
                    {
                        break;
                    }
                }
                Err(_) => break,
            }
        }
    });
    let status = child.wait();
    let _ = t_out.join();
    let _ = t_err.join();
    *handle.current_pid.lock().unwrap() = None;
    match status {
        Ok(s) => s.code(),
        Err(_) => None,
    }
}

/// Satu root sumber untuk satu run BATCH: folder sumber + folder
/// keluaran + skrip + template master yang dipakai root itu.
/// Skrip & master bisa berbeda per root (otomasi ala Master Creator
/// memilih skrip dari jenis folder: wisuda.py / profesi.py / ...).
#[derive(Debug, Clone)]
pub struct BatchRunRoot {
    pub src: String,
    pub out: String,
    /// Skrip khusus root ini (mis. "wisuda.py"); None = pakai
    /// `target` (skrip default run ini, mis. "buat_master.py").
    pub script_file: Option<String>,
    pub master: String,
    pub master2: String,
    pub master3: String,
}

impl BatchRunRoot {
    pub fn new(
        src: String,
        out: String,
        master: String,
        master2: String,
        master3: String,
    ) -> Self {
        BatchRunRoot {
            src,
            out,
            script_file: None,
            master,
            master2,
            master3,
        }
    }
}

/// Jalankan script untuk SEMUA root berurutan (C# `ExecuteMaster`).
/// Dipanggil sekali dari thread worker baru; mengirim event ke channel
/// yang dibaca timer UI. Tiap root memakai skrip + master-nya sendiri
/// (`BatchRunRoot`); `target` = skrip default bila root tidak punya
/// skrip sendiri.
#[allow(clippy::too_many_arguments)]
pub fn start_batch_run(
    handle: Arc<BatchRunHandle>,
    wrapper: std::path::PathBuf,
    target: String,
    roots: Vec<BatchRunRoot>,
    output_base: String,
    okebase: String,
    user_name: String,
    // Path DB port Rust (BMachine-Rust/BMachine.db) — diteruskan ke Python
    // via env BMACHINE_DB_PATH supaya skrip Master membaca pengaturan
    // port ini, bukan DB C# (lihat buat_master.py / master_codes.py).
    db_path: String,
) {
    handle.running.store(true, Ordering::SeqCst);
    handle.stop_requested.store(false, Ordering::SeqCst);
    handle.failed.store(false, Ordering::SeqCst);
    *handle.script_file.lock().unwrap() = target.clone();
    let (tx, rx) = channel::<BatchExecMsg>();
    *handle.rx.lock().unwrap() = Some(rx);
    let python = python_cmd();
    std::thread::spawn(move || {
        let _ = tx.send(BatchExecMsg::Line(format!(
            "[INFO] Memulai Batch Master: {}",
            target
        )));
        for root in &roots {
            if handle.stop_requested.load(Ordering::SeqCst) {
                let _ = tx.send(BatchExecMsg::Stopped);
                handle.running.store(false, Ordering::SeqCst);
                return;
            }
            // Skrip per root (otomasi MC) — `handle.script_file`
            // ikut berubah supaya deteksi `has-manifest` saat sukses
            // memakai skrip root yang sedang jalan.
            let script = root
                .script_file
                .clone()
                .unwrap_or_else(|| target.clone());
            *handle.script_file.lock().unwrap() = script.clone();
            let _ = tx.send(BatchExecMsg::Line(format!(
                "[INFO] Memproses: {} ({} )...",
                root.src, script
            )));
            let code = run_one_root(
                python,
                &wrapper,
                &script,
                &root.src,
                &root.master,
                &root.master2,
                &root.master3,
                &output_base,
                &okebase,
                &user_name,
                &db_path,
                &tx,
                &handle,
            );
            if handle.stop_requested.load(Ordering::SeqCst) {
                let _ = tx.send(BatchExecMsg::Stopped);
                handle.running.store(false, Ordering::SeqCst);
                return;
            }
            match code {
                Some(c) => {
                    if c != 0 {
                        handle.failed.store(true, Ordering::SeqCst);
                    }
                    let _ = tx.send(BatchExecMsg::RootDone {
                        root: root.src.clone(),
                        code: c,
                    });
                }
                None => {
                    handle.failed.store(true, Ordering::SeqCst);
                    let _ = tx.send(BatchExecMsg::Error(format!(
                        "Gagal menjalankan wrapper untuk {}",
                        root.src
                    )));
                }
            }
        }
        let _ = tx.send(BatchExecMsg::AllDone);
        handle.running.store(false, Ordering::SeqCst);
    });
}

// ---------------------------------------------------------------------------
// Daftar script master (tombol footer) — scan Scripts/Master/*.py
// ---------------------------------------------------------------------------

/// Satu entri script master (tombol footer): nama tampil, nama file,
/// ikon ("" = chip teks) dan status tampil. `enabled = false` =
/// disembunyikan dari footer TAPI tetap terdaftar di Script Manager
/// supaya bisa dinyalakan lagi (paritas C# `ScriptConfig.Enabled`).
#[derive(Debug, Clone)]
pub struct BatchScriptEntry {
    pub display: String,
    pub filename: String,
    /// Nama ikon Rust (`icons::ALL_ICON_NAMES`, mis. "sun"); "" = chip
    /// teks seperti sebelumnya.
    pub icon: String,
    pub enabled: bool,
}

/// Helper impor-saja (di-import script lain, BUKAN script aksi yang
/// bisa di-run): tidak punya "Name" di scripts.json dan tidak diawali
/// "_" — tanpa daftar ini mereka bocor jadi chip (master_codes.py,
/// abeng 29 Nov 2026). Jangan hapus filenya — hanya sembunyikan
/// dari chip.
const IMPORT_ONLY_HELPERS: &[&str] = &["master_codes.py"];

/// "IconUserCircle" / "icon_user_circle" / "sun" → nama ikon Rust
/// yang dikenal (`ALL_ICON_NAMES`); nama yang tidak dikenal → "" supaya
/// chip tetap tampil sebagai teks (bukan ikon kosong).
pub fn icon_name_from_key(key: &str) -> String {
    let raw = key.trim();
    let raw = raw
        .strip_prefix("Icon")
        .or_else(|| raw.strip_prefix("icon"))
        .unwrap_or(raw);
    let mut out = String::new();
    for (i, ch) in raw.chars().enumerate() {
        if ch.is_ascii_uppercase() {
            if i > 0 && !out.ends_with('-') {
                out.push('-');
            }
            out.push(ch.to_ascii_lowercase());
        } else if ch == '_' || ch == ' ' {
            if !out.is_empty() && !out.ends_with('-') {
                out.push('-');
            }
        } else {
            out.push(ch.to_ascii_lowercase());
        }
    }
    if crate::icons::ALL_ICON_NAMES.contains(&out.as_str()) {
        out
    } else {
        String::new()
    }
}

/// Nama ikon Rust → key ala C# ("circle-dot" → "IconCircleDot") supaya
/// `scripts.json` tetap terbaca app C#.
pub fn icon_key_from_name(name: &str) -> String {
    let mut out = String::from("Icon");
    for part in name.split('-').filter(|p| !p.is_empty()) {
        let mut cs = part.chars();
        if let Some(first) = cs.next() {
            out.extend(first.to_uppercase());
            out.push_str(&cs.as_str().to_lowercase());
        }
    }
    out
}

/// Baca `scripts.json` (objek per nama file). File rusak / tidak ada →
/// objek kosong (perilaku lama: fallback ke nama file).
fn read_scripts_map(dir: &std::path::Path) -> serde_json::Map<String, serde_json::Value> {
    std::fs::read_to_string(dir.join("scripts.json"))
        .ok()
        .and_then(|text| serde_json::from_str::<serde_json::Value>(&text).ok())
        .and_then(|v| v.as_object().cloned())
        .unwrap_or_default()
}

/// Tulis balik `scripts.json` (pretty, LF) — key skrip lain dipertahankan.
fn write_scripts_map(
    dir: &std::path::Path,
    map: &serde_json::Map<String, serde_json::Value>,
) -> Result<(), String> {
    let text = serde_json::to_string_pretty(map).map_err(|e| e.to_string())?;
    std::fs::create_dir_all(dir).map_err(|e| e.to_string())?;
    std::fs::write(dir.join("scripts.json"), format!("{text}\n")).map_err(|e| e.to_string())
}

/// Ubah metadata satu skrip di `scripts.json` (None = jangan diubah).
/// `icon` = nama ikon Rust ("" = chip teks).
pub fn update_script_meta(
    dir: &std::path::Path,
    filename: &str,
    name: Option<&str>,
    icon: Option<&str>,
    enabled: Option<bool>,
) -> Result<(), String> {
    let mut map = read_scripts_map(dir);
    let entry = map
        .entry(filename.to_string())
        .or_insert_with(|| serde_json::Value::Object(Default::default()));
    if !entry.is_object() {
        *entry = serde_json::Value::Object(Default::default());
    }
    let obj = entry.as_object_mut().expect("objek scripts.json");
    if let Some(n) = name {
        obj.insert("Name".into(), serde_json::Value::String(n.to_string()));
    }
    if let Some(ic) = icon {
        obj.insert(
            "IconKey".into(),
            serde_json::Value::String(if ic.is_empty() {
                String::new()
            } else {
                icon_key_from_name(ic)
            }),
        );
    }
    if let Some(en) = enabled {
        obj.insert("Enabled".into(), serde_json::Value::Bool(en));
    }
    if !obj.contains_key("Order") {
        obj.insert("Order".into(), serde_json::Value::Number(9999.into()));
    }
    write_scripts_map(dir, &map)
}

/// Tulis urutan tombol = urutan array (Order 0..n). Urutan hanya
/// berpengaruh antar tombol master; key skrip lain tidak disentuh.
pub fn apply_script_order(dir: &std::path::Path, ordered: &[String]) -> Result<(), String> {
    let mut map = read_scripts_map(dir);
    for (i, filename) in ordered.iter().enumerate() {
        let entry = map
            .entry(filename.clone())
            .or_insert_with(|| serde_json::Value::Object(Default::default()));
        if let Some(obj) = entry.as_object_mut() {
            obj.insert(
                "Order".into(),
                serde_json::Value::Number(serde_json::Number::from(i as i64)),
            );
        }
    }
    write_scripts_map(dir, &map)
}

/// Scan `Scripts/Master/*.py` ala C# `LoadScriptsAsync`: lewati `_*.py`
/// (helper), `master_codes.py` (library aturan impor-saja) dan
/// `buat_master_duplikat.py` (tombol sendiri di panel OUTPUT); nama,
/// urutan, ikon + status tampil dari `scripts.json` bila ada (alias
/// Name / Order / IconKey / Enabled), kalau tidak nama file tanpa
/// ekstensi, order 9999, tanpa ikon, tampil. `buat_master.py` =
/// dispatcher AUTO: default tampil sebagai chip "AUTO" pertama dan
/// terpilih (abeng 29 Nov 13:28) — nama tetap bisa diubah user lewat
/// Script Manager.
pub fn scan_master_scripts(scripts_dir: &std::path::Path) -> Vec<BatchScriptEntry> {
    struct Alias {
        name: String,
        order: i64,
        icon: String,
        enabled: bool,
    }
    let mut aliases: std::collections::HashMap<String, Alias> =
        std::collections::HashMap::new();
    for (k, v) in read_scripts_map(scripts_dir) {
        let name = v
            .get("Name")
            .and_then(|n| n.as_str())
            .unwrap_or("")
            .to_string();
        let order = v.get("Order").and_then(|n| n.as_i64()).unwrap_or(9999);
        let icon = icon_name_from_key(
            v.get("IconKey").and_then(|n| n.as_str()).unwrap_or(""),
        );
        let enabled = v.get("Enabled").and_then(|n| n.as_bool()).unwrap_or(true);
        aliases.insert(
            k.clone(),
            Alias {
                name,
                order,
                icon,
                enabled,
            },
        );
    }
    let master_dir = scripts_dir.join("Master");
    let mut entries: Vec<(BatchScriptEntry, i64)> = Vec::new();
    if let Ok(rd) = std::fs::read_dir(&master_dir) {
        for e in rd.flatten() {
            let fname = e.file_name().to_string_lossy().into_owned();
            if !fname.ends_with(".py") || fname.starts_with('_') {
                continue;
            }
            if fname.eq_ignore_ascii_case("buat_master_duplikat.py") {
                continue;
            }
            if IMPORT_ONLY_HELPERS
                .iter()
                .any(|h| fname.eq_ignore_ascii_case(h))
            {
                continue;
            }
            if !e.file_type().map(|t| t.is_file()).unwrap_or(false) {
                continue;
            }
            let alias = aliases.get(&fname);
            let (display, order) = match alias {
                Some(a) if !a.name.is_empty() => (a.name.clone(), a.order),
                // Dispatcher AUTO: buat_master.py tanpa alias tetap
                // tampil sebagai chip "AUTO" pertama (order
                // i64::MIN — selalu di depan apa pun Order di
                // scripts.json). Klik AUTO = jalankan buat_master.py.
                _ if fname.eq_ignore_ascii_case("buat_master.py") => {
                    ("AUTO".to_string(), i64::MIN)
                }
                _ => (fname.trim_end_matches(".py").to_string(), 9999),
            };
            entries.push((
                BatchScriptEntry {
                    display,
                    filename: fname,
                    icon: alias.map(|a| a.icon.clone()).unwrap_or_default(),
                    enabled: alias.map(|a| a.enabled).unwrap_or(true),
                },
                order,
            ));
        }
    }
    entries.sort_by(|a, b| a.1.cmp(&b.1).then_with(|| a.0.display.cmp(&b.0.display)));
    entries.into_iter().map(|(e, _)| e).collect()
}


#[cfg(test)]
mod tests {
    use super::*;

    fn write_file(path: &std::path::Path, content: &str) {
        if let Some(p) = path.parent() {
            std::fs::create_dir_all(p).unwrap();
        }
        std::fs::write(path, content).unwrap();
    }

    fn tmpdir(name: &str) -> std::path::PathBuf {
        let d = std::env::temp_dir().join(format!(
            "bmachine-batch-exec-test-{}-{}",
            name,
            std::time::SystemTime::now()
                .duration_since(std::time::UNIX_EPOCH)
                .unwrap()
                .as_nanos()
        ));
        std::fs::create_dir_all(&d).unwrap();
        d
    }

    #[test]
    fn scan_master_scripts_skips_helpers_and_duplikat() {
        let d = tmpdir("scan");
        let m = d.join("Master");
        write_file(&m.join("buat_master.py"), "# stub\n");
        write_file(&m.join("manasik.py"), "# stub\n");
        write_file(&m.join("buat_master_duplikat.py"), "# stub\n");
        write_file(&m.join("_photoshop_utils.py"), "# helper\n");
        write_file(&m.join("master_codes.py"), "# library aturan impor-saja\n");
        write_file(&m.join("tambahan_flat.py"), "# stub\n");
        write_file(
            &d.join("scripts.json"),
            r#"{"manasik.py": {"Name": "MANASIK", "Order": 1}, "buat_master.py": {"Name": "BUAT MASTER", "Order": 8}}"#,
        );
        let list = scan_master_scripts(&d);
        let names: Vec<&str> = list.iter().map(|e| e.display.as_str()).collect();
        // Nama + urutan dari scripts.json dihormati (8 Des 2026: tombol
        // master bisa di-rename/diurutkan user), jadi buat_master.py
        // memakai alias "BUAT MASTER" + Order 8 — bukan lagi dipaksa
        // "AUTO" di depan. master_codes.py (library impor-saja) tetap
        // disembunyikan; fallback nama "AUTO" hanya bila tidak ada alias.
        assert_eq!(names, vec!["MANASIK", "BUAT MASTER", "tambahan_flat"]);
        assert_eq!(list[0].filename, "manasik.py");
        assert_eq!(list[1].filename, "buat_master.py");
        assert_eq!(list[2].filename, "tambahan_flat.py");
    }

    #[test]
    fn scan_master_scripts_no_json_falls_back_to_filename() {
        let d = tmpdir("scan2");
        let m = d.join("Master");
        write_file(&m.join("wisuda.py"), "# stub\n");
        write_file(&m.join("pasfoto.py"), "# stub\n");
        let list = scan_master_scripts(&d);
        let names: Vec<&str> = list.iter().map(|e| e.display.as_str()).collect();
        assert_eq!(names, vec!["pasfoto", "wisuda"]);
    }

    #[test]
    fn icon_key_maps_both_ways_and_drops_unknown() {
        assert_eq!(icon_name_from_key("IconSun"), "sun");
        assert_eq!(icon_name_from_key("IconSave"), "save");
        assert_eq!(icon_name_from_key("IconCircleDot"), "circle-dot");
        // Tak ada padanan di pack Rust → "" (chip kembali jadi teks).
        assert_eq!(icon_name_from_key("IconSkull"), "");
        assert_eq!(icon_name_from_key(""), "");
        assert_eq!(icon_key_from_name("sun"), "IconSun");
        assert_eq!(icon_key_from_name("circle-dot"), "IconCircleDot");
    }

    #[test]
    fn scan_master_scripts_keeps_hidden_entry_flagged() {
        let d = tmpdir("scan-hidden");
        let m = d.join("Master");
        write_file(&m.join("manasik.py"), "# stub\n");
        write_file(&m.join("wisuda.py"), "# stub\n");
        write_file(
            &d.join("scripts.json"),
            r#"{"manasik.py": {"Name": "MANASIK", "Order": 1, "Enabled": false, "IconKey": "IconSun"}}"#,
        );
        let list = scan_master_scripts(&d);
        assert_eq!(list.len(), 2, "yang disembunyikan tetap terdaftar");
        let manasik = list.iter().find(|e| e.filename == "manasik.py").unwrap();
        assert!(!manasik.enabled);
        assert_eq!(manasik.icon, "sun");
        assert_eq!(manasik.display, "MANASIK");
        let wisuda = list.iter().find(|e| e.filename == "wisuda.py").unwrap();
        assert!(wisuda.enabled);
        assert_eq!(wisuda.icon, "");
    }

    #[test]
    fn update_script_meta_and_order_persist_json() {
        let d = tmpdir("meta");
        let m = d.join("Master");
        write_file(&m.join("pasfoto.py"), "# stub\n");
        write_file(&m.join("wisuda.py"), "# stub\n");
        update_script_meta(&d, "pasfoto.py", Some("PAS FOTO"), Some("user"), Some(false))
            .unwrap();
        let raw = std::fs::read_to_string(d.join("scripts.json")).unwrap();
        let v: serde_json::Value = serde_json::from_str(&raw).unwrap();
        assert_eq!(v["pasfoto.py"]["Name"], "PAS FOTO");
        assert_eq!(v["pasfoto.py"]["IconKey"], "IconUser");
        assert_eq!(v["pasfoto.py"]["Enabled"], false);

        apply_script_order(&d, &["wisuda.py".to_string(), "pasfoto.py".to_string()]).unwrap();
        let raw = std::fs::read_to_string(d.join("scripts.json")).unwrap();
        let v: serde_json::Value = serde_json::from_str(&raw).unwrap();
        assert_eq!(v["wisuda.py"]["Order"], 0);
        assert_eq!(v["pasfoto.py"]["Order"], 1);
        // Metadata lain tidak terhapus oleh penulisan urutan.
        assert_eq!(v["pasfoto.py"]["Name"], "PAS FOTO");

        // Ikon dikosongkan → chip teks lagi (string kosong, bukan key).
        update_script_meta(&d, "pasfoto.py", None, Some(""), None).unwrap();
        let raw = std::fs::read_to_string(d.join("scripts.json")).unwrap();
        let v: serde_json::Value = serde_json::from_str(&raw).unwrap();
        assert_eq!(v["pasfoto.py"]["IconKey"], "");
    }

    #[test]
    fn kill_process_tree_dead_pid_is_harmless() {
        // PID yang hampir pasti sudah tidak ada — tidak boleh panic.
        kill_process_tree(999_999);
    }

    #[cfg(not(target_os = "windows"))]
    fn proc_is_dead(pid: u32) -> bool {
        match std::fs::read_to_string(format!("/proc/{}/stat", pid)) {
            Err(_) => true, // sudah tidak ada
            Ok(stat) => {
                // state 'Z' = zombie = sudah mati (tinggal nunggu reaping).
                let Some(close) = stat.rfind(')') else {
                    return false;
                };
                stat[close + 1..]
                    .split_whitespace()
                    .next()
                    .map(|s| s == "Z")
                    .unwrap_or(false)
            }
        }
    }

    #[test]
    #[cfg(not(target_os = "windows"))]
    fn descendants_finds_spawned_child() {
        let mut child = Command::new("sleep")
            .arg("60")
            .spawn()
            .expect("sleep tersedia di Linux");
        let pid = child.id();
        let found = descendants(std::process::id());
        assert!(
            found.contains(&pid),
            "descendants harus memuat sleep {:?}",
            found
        );
        kill_process_tree(pid);
        let mut dead = false;
        for _ in 0..20 {
            if proc_is_dead(pid) {
                dead = true;
                break;
            }
            std::thread::sleep(std::time::Duration::from_millis(100));
        }
        assert!(dead, "sleep harus mati setelah kill_process_tree");
        let _ = child.wait();
    }

    #[test]
    #[cfg(not(target_os = "windows"))]
    fn kill_process_tree_kills_grandchild_too() {
        // sh -c 'sleep 60 & wait' -> sh (anak) + sleep (cucu).
        let mut child = Command::new("sh")
            .args(["-c", "sleep 60 & wait"])
            .spawn()
            .expect("sh tersedia");
        let sh_pid = child.id();
        std::thread::sleep(std::time::Duration::from_millis(300));
        let grandkids = descendants(sh_pid);
        assert_eq!(grandkids.len(), 1, "sh harus punya 1 anak sleep");
        let sleep_pid = grandkids[0];
        kill_process_tree(sh_pid);
        let mut dead = false;
        for _ in 0..20 {
            if proc_is_dead(sh_pid) && proc_is_dead(sleep_pid) {
                dead = true;
                break;
            }
            std::thread::sleep(std::time::Duration::from_millis(100));
        }
        assert!(
            dead,
            "sh dan sleep cucu harus mati setelah kill_process_tree"
        );
        let _ = child.wait();
    }
}
