//! Model BATCH (Batch Master) — logika murni, tanpa Slint.
//!
//! Sesuai `BATCH_DASHBOARD.md` (abeng) + `LANJUTKAN.md` §10 (studi C#
//! 28 Nov 2026): pasangan folder SOURCE → OUTPUT, prediksi output dari
//! folder bulan, klik nama = salin path, multi-select manual (Shift
//! range + Ctrl toggle + anchor), Replace (Auto) multi-pasangan, dan
//! Folder Reguler ala master_creator.
//!
//! Tree dirender di Slint sebagai DAFTAR DATAR (flat rows): Rust yang
//! meratakan tree terlihat (hormat expand) ke `FlatRow`, Slint hanya
//! menampilkan baris + indentasi dari `depth`. Ini pola yang sama
//! dengan spreadsheet (parallel arrays), bukan nested component.

use std::cmp::Ordering;
use std::collections::{HashMap, HashSet};
use std::path::{Path, PathBuf};

// ---------------------------------------------------------------------------
// Natural sort ("2" sebelum "10") — seperti C# (natural sort di tree)
// ---------------------------------------------------------------------------

/// Bandingkan dua nama file secara natural: potongan angka dibandingkan
/// sebagai bilangan, bukan sebagai teks.
pub fn natural_cmp(a: &str, b: &str) -> Ordering {
    let ac: Vec<char> = a.chars().collect();
    let bc: Vec<char> = b.chars().collect();
    let mut i = 0usize;
    let mut j = 0usize;
    while i < ac.len() && j < bc.len() {
        let ca = ac[i];
        let cb = bc[j];
        if ca.is_ascii_digit() && cb.is_ascii_digit() {
            let mut x = 0usize;
            let mut y = 0usize;
            while i < ac.len() && ac[i].is_ascii_digit() {
                x = x.saturating_mul(10).saturating_add((ac[i] as u8 - b'0') as usize);
                i += 1;
            }
            while j < bc.len() && bc[j].is_ascii_digit() {
                y = y.saturating_mul(10).saturating_add((bc[j] as u8 - b'0') as usize);
                j += 1;
            }
            match x.cmp(&y) {
                Ordering::Equal => continue,
                o => return o,
            }
        }
        // Huruf dibandingkan tanpa peduli besar-kecil (seperti Explorer).
        match ca.to_ascii_lowercase().cmp(&cb.to_ascii_lowercase()) {
            Ordering::Equal => {
                i += 1;
                j += 1;
            }
            o => return o,
        }
    }
    (ac.len() - i).cmp(&(bc.len() - j))
}

/// Nama yang disembunyikan dari tree BATCH (C# BatchNodeItem):
/// shortcut `.lnk` dan `desktop.ini`.
pub fn is_hidden_name(name: &str) -> bool {
    name.eq_ignore_ascii_case("desktop.ini") || name.to_ascii_lowercase().ends_with(".lnk")
}

// ---------------------------------------------------------------------------
// Prediksi OUTPUT path ("Smart Path Prediction", BATCH_DASHBOARD §4.3)
// ---------------------------------------------------------------------------

/// Apakah nama folder cocok pola bulan `DD BULAN YYYY`,
/// mis. "02 AGUSTUS 2025" / "11 November 2026".
/// Dipakai tanpa crate regex (pola sederhana: 2 digit + kata + 4 digit).
pub fn is_month_folder(name: &str) -> bool {
    let parts: Vec<&str> = name.split_whitespace().collect();
    if parts.len() != 3 {
        return false;
    }
    let day_ok = parts[0].len() == 2 && parts[0].bytes().all(|b| b.is_ascii_digit());
    let year_ok = parts[2].len() == 4 && parts[2].bytes().all(|b| b.is_ascii_digit());
    let month_ok = !parts[1].is_empty() && parts[1].chars().all(|c| c.is_alphanumeric());
    day_ok && year_ok && month_ok
}

/// Prediksi output path untuk satu folder SOURCE.
///
/// - Cari folder bulan di atas path (maks 5 level ke atas, regex
///   `^\d{2}\s+\w+\s+\d{4}$`); `relative` = path relatif dari folder
///   bulan itu.
/// - Kasus khusus `PILIHAN` (termasuk typo seperti PILIHIN/PLIHIN,
///   via `is_pilihan_name` — abeng 29 Nov 2026): output diarahkan ke
///   parent folder (folder proyeknya), bukan ke folder `PILIHAN` itu
///   sendiri.
/// - Kalau tidak ketemu folder bulan: fallback = nama folder saja.
/// - `OutputPath = LocalOutput + relative`.
pub fn predict_output_path(local_output: &Path, source_path: &Path) -> PathBuf {
    // Efektif: PILIHAN → parent-nya.
    let effective = match source_path.file_name().and_then(|n| n.to_str()) {
        Some(n) if is_pilihan_name(n) => {
            source_path.parent().map(|p| p.to_path_buf()).unwrap_or_else(|| source_path.to_path_buf())
        }
        _ => source_path.to_path_buf(),
    };
    // Cari folder bulan ke atas (maks 5 level).
    let mut cur: Option<&Path> = Some(effective.as_path());
    for _ in 0..5 {
        let Some(p) = cur else { break };
        if let Some(name) = p.file_name().and_then(|n| n.to_str()) {
            if is_month_folder(name) {
                // Relatif dihitung dari PARENT folder bulan, bukan dari
                // folder bulan itu sendiri — C# GetRelativePathFromMonth
                // ikut menyertakan nama bulan
                // (`D:\#GAWENA NOVEMBER 2026\BANDUNG (RUDI). RA RAUDHOH`).
                // Dulu bulan terbuang sehingga OUTPUT selalu "(pending)"
                // untuk sekolah di dalam folder bulan (abeng 8 Des 2026).
                let base = p.parent().unwrap_or(p);
                if let Ok(rel) = effective.strip_prefix(base) {
                    if rel.as_os_str().is_empty() {
                        return local_output.to_path_buf();
                    }
                    return local_output.join(rel);
                }
            }
        }
        cur = p.parent();
    }
    // Fallback: nama folder saja.
    match effective.file_name() {
        Some(n) => local_output.join(n),
        None => local_output.to_path_buf(),
    }
}

// ---------------------------------------------------------------------------
// Tree node + root
// ---------------------------------------------------------------------------

#[derive(Debug, Clone)]
pub struct BatchNode {
    pub name: String,
    pub path: PathBuf,
    pub is_dir: bool,
    pub children: Vec<BatchNode>,
    pub children_loaded: bool,
    pub expanded: bool,
}

impl BatchNode {
    pub fn new_file(path: &Path) -> Self {
        BatchNode {
            name: path.file_name().map(|n| n.to_string_lossy().into_owned()).unwrap_or_default(),
            path: path.to_path_buf(),
            is_dir: false,
            children: Vec::new(),
            children_loaded: true,
            expanded: false,
        }
    }

    pub fn new_dir(path: &Path) -> Self {
        BatchNode {
            name: path.file_name().map(|n| n.to_string_lossy().into_owned()).unwrap_or_default(),
            path: path.to_path_buf(),
            is_dir: true,
            children: Vec::new(),
            children_loaded: false,
            expanded: false,
        }
    }

    /// Apakah folder ini punya anak (cek murah tanpa memuat semua).
    pub fn has_kids(&self) -> bool {
        if !self.is_dir {
            return false;
        }
        if self.children_loaded {
            return !self.children.is_empty();
        }
        match std::fs::read_dir(&self.path) {
            Ok(mut rd) => rd.any(|e| match e {
                Ok(en) => !is_hidden_name(&en.file_name().to_string_lossy()),
                Err(_) => false,
            }),
            Err(_) => false,
        }
    }

    /// Muat anak (lazy load, seperti C# BatchNodeItem.LoadChildren).
    pub fn load_children(&mut self) {
        if !self.is_dir || self.children_loaded {
            return;
        }
        self.children = scan_children(&self.path);
        self.children_loaded = true;
    }
}

/// Baca isi satu folder: natural sort, sembunyikan `.lnk`/`desktop.ini`.
/// Anak folder belum dimuat (lazy) — hanya 1 level.
pub fn scan_children(dir: &Path) -> Vec<BatchNode> {
    let mut entries: Vec<(String, PathBuf, bool)> = Vec::new();
    if let Ok(rd) = std::fs::read_dir(dir) {
        for e in rd.flatten() {
            let name = e.file_name().to_string_lossy().into_owned();
            if is_hidden_name(&name) {
                continue;
            }
            let is_dir = e.file_type().map(|t| t.is_dir()).unwrap_or(false);
            entries.push((name, e.path(), is_dir));
        }
    }
    entries.sort_by(|a, b| natural_cmp(&a.0, &b.0));
    entries
        .into_iter()
        .map(|(name, path, is_dir)| {
            let mut n = if is_dir { BatchNode::new_dir(&path) } else { BatchNode::new_file(&path) };
            n.name = name;
            n
        })
        .collect()
}

#[derive(Debug, Clone)]
pub struct BatchRoot {
    pub source_path: PathBuf,
    pub output_path: PathBuf,
    /// Tree SOURCE — node akar = folder sumber itu sendiri (tidak
    /// ditampilkan sebagai baris bila hanya ada 1 root, §4.4).
    pub source_root: BatchNode,
    /// Tree OUTPUT — `None` = folder output belum ada di disk
    /// ("(pending)", teks oranye di dalam card kosong).
    pub output_root: Option<BatchNode>,
}

impl BatchRoot {
    pub fn new(source_path: &Path, local_output: &Path) -> Self {
        let output_path = predict_output_path(local_output, source_path);
        let mut source_root = BatchNode::new_dir(source_path);
        source_root.load_children();
        let output_root = if output_path.is_dir() {
            let mut o = BatchNode::new_dir(&output_path);
            o.load_children();
            Some(o)
        } else {
            None
        };
        BatchRoot { source_path: source_path.to_path_buf(), output_path, source_root, output_root }
    }

    /// Refresh OUTPUT: cek ulang apakah folder output sudah ada di disk
    /// (dipanggil setelah script selesai — C# BatchViewModel:399).
    /// Mengembalikan `true` bila status pending berubah.
    pub fn refresh_output(&mut self) -> bool {
        let was_pending = self.output_root.is_none();
        let exists = self.output_path.is_dir();
        match (was_pending, exists) {
            (true, true) => {
                let mut o = BatchNode::new_dir(&self.output_path);
                o.load_children();
                self.output_root = Some(o);
                true
            }
            (false, false) => {
                self.output_root = None;
                true
            }
            (false, true) => {
                if let Some(o) = self.output_root.as_mut() {
                    o.load_children();
                }
                false
            }
            (true, false) => false,
        }
    }
}

// ---------------------------------------------------------------------------
// Flat rows (yang dikirim ke Slint sebagai parallel arrays)
// ---------------------------------------------------------------------------

#[derive(Debug, Clone, PartialEq)]
pub struct FlatRow {
    pub id: String,
    pub name: String,
    pub path: String,
    pub depth: i32,
    pub is_dir: bool,
    pub expanded: bool,
    pub has_kids: bool,
    pub selected: bool,
    pub is_root: bool,
    /// Jumlah file (rekursif) di folder ini untuk ekstensi yang dipilih
    /// user; -1 = bukan folder / jangan tampilkan angkanya.
    pub file_count: i32,
    /// Sub-text kombinasi ("2 jpg, 5 png") saat Hitung = "Semua":
    /// hanya jenis yang hitungannya > 0 yang disebut; "" = tidak ada
    /// sub-text (mode satu ekstensi, atau semua hitungan 0).
    /// Diisi `fill_file_counts` bersama `file_count` (29 Nov 2026,
    /// abeng — sub-text di bawah nama folder, font jelas).
    pub count_text: String,
    /// Terkunci (Locker, 29 Nov 2026): file = namanya berakhiran
    /// `.dma`; folder = ada file `.dma` di dalamnya (rekursif,
    /// diisi `fill_file_counts` dari jalan hitung yang sama).
    /// Tree menampilkan badge "TERKUNCI" untuk baris ini.
    pub locked: bool,
}

fn flatten_node(node: &BatchNode, depth: i32, selected: &HashSet<String>, out: &mut Vec<FlatRow>, is_root: bool) {
    let id = node.path.to_string_lossy().into_owned();
    out.push(FlatRow {
        id: id.clone(),
        name: node.name.clone(),
        path: id.clone(),
        depth,
        is_dir: node.is_dir,
        expanded: node.expanded,
        has_kids: node.has_kids(),
        selected: selected.contains(&id),
        is_root,
        // Diisi `fill_file_counts` oleh src_rows/out_rows (hitung
        // rekursif per folder yang terlihat); -1 = belum diisi.
        file_count: -1,
        count_text: String::new(),
        // File: terkunci bila namanya berakhiran `.dma` (Locker).
        // Folder: diisi `fill_file_counts` (ada `.dma` di dalamnya).
        locked: !node.is_dir && is_dma_name(&node.name),
    });
    if node.is_dir && node.expanded {
        for c in &node.children {
            flatten_node(c, depth + 1, selected, out, false);
        }
    }
}

/// Isi `file_count` + `count_text` tiap baris folder dari CACHE
/// hitungan (PR #9, 30 Nov 2026): TIDAK ADA jalan di disk di sini —
/// dulu fungsi ini memanggil `count_files_recursive` untuk tiap
/// baris terlihat di UI thread (sekali per push), yang membekukan
/// aplikasi (di VM 4,7 dtk untuk 99 ribu file; di PC abeng dengan
/// folder lebih besar + share jaringan, menit-menit sampai Windows
/// menandai "Not Responding"). Kini: cache hit → angka langsung;
/// cache miss → baris -1 (pending, tidak tampil) + path diminta ke
/// worker latar lewat `tx` (sekali saja — `pending` mencegah
/// duplikat). Hasil worker masuk lewat `BatchState::apply_count_result`
/// lalu UI di-push ulang. Baris file tetap -1 (tidak tampil).
/// - `ext` satu jenis (jpg/png/psd): `file_count` = hitungan jenis
///   itu, `count_text` = "" (angka biasa di kanan nama).
/// - `ext` = "all" (Hitung = "Semua"): kombinasi dari Settings
///   (`combo`, mis. ["jpg", "png"]) — bila 2+ jenis ada isinya,
///   `file_count` = -1 dan `count_text` = "2 jpg, 5 png" (sub-text di
///   bawah nama); bila hanya 1 jenis ada isinya, tampil angka biasa
///   saja; bila semua 0, tidak ada angka maupun sub-text.
pub fn fill_file_counts(
    rows: &mut [FlatRow],
    ext: &str,
    combo: &[String],
    counts: &mut CountsState,
    tx: Option<&std::sync::mpsc::Sender<String>>,
) {
    for r in rows.iter_mut() {
        if r.is_dir {
            match counts.cache.get(&r.path) {
                Some(c) => {
                    let c = *c;
                    // Badge terkunci (Locker): ada file `.dma` di folder ini.
                    r.locked = c.has_dma;
                    if valid_file_count_ext(ext) == "all" {
                        let parts = combo_count_parts(&c, combo);
                        if parts.len() == 1 {
                            r.file_count = parts[0].0 as i32;
                            r.count_text = String::new();
                        } else if parts.is_empty() {
                            r.file_count = -1;
                            r.count_text = String::new();
                        } else {
                            r.file_count = -1;
                            r.count_text = parts
                                .iter()
                                .map(|(n, e)| format!("{} {}", n, e))
                                .collect::<Vec<_>>()
                                .join(", ");
                        }
                    } else {
                        r.file_count = c.get(ext) as i32;
                        r.count_text = String::new();
                    }
                }
                None => {
                    // Belum dihitung: pending (tidak tampil) + minta
                    // ke worker latar — sekali saja per path.
                    r.file_count = -1;
                    r.count_text = String::new();
                    r.locked = false;
                    if counts.pending.insert(r.path.clone()) {
                        if let Some(tx) = tx {
                            let _ = tx.send(r.path.clone());
                        }
                    }
                }
            }
        }
    }
}

/// Bagian-bagian sub-text kombinasi: (hitungan, ekstensi) untuk tiap
/// jenis di `combo` yang hitungannya > 0, sesuai urutan `combo`.
/// Jenis yang 0 tidak disebut — "2 jpg, 5 png", bukan "2 jpg, 0 png".
pub fn combo_count_parts(counts: &FileCounts, combo: &[String]) -> Vec<(u32, String)> {
    let mut parts: Vec<(u32, String)> = Vec::new();
    for ext in combo {
        let n = counts.get(ext.as_str());
        if n > 0 {
            parts.push((n, ext.clone()));
        }
    }
    parts
}

/// Sub-text kombinasi ("2 jpg, 5 png") dari hitungan per keranjang;
/// "" bila tidak ada jenis yang ada isinya.
pub fn combo_count_text(counts: &FileCounts, combo: &[String]) -> String {
    combo_count_parts(counts, combo)
        .iter()
        .map(|(n, e)| format!("{} {}", n, e))
        .collect::<Vec<_>>()
        .join(", ")
}

/// Validasi kombinasi jenis file yang dihitung (Settings,
/// `Settings.Batch.CountExts`, format "jpg,png"): hanya jpg/png/psd,
/// tanpa duplikat, sesuai urutan yang ditulis user; kosong/rusak →
/// ["jpg"] (default lama — Hitung = jpg).
pub fn valid_count_exts(raw: &str) -> Vec<String> {
    let mut out: Vec<String> = Vec::new();
    for part in raw.split(',') {
        let e = part.trim().to_ascii_lowercase();
        if (e == "jpg" || e == "png" || e == "psd") && !out.contains(&e) {
            out.push(e);
        }
    }
    if out.is_empty() {
        out.push("jpg".to_string());
    }
    out
}

/// Gabung kombinasi jenis file ke format simpan ("jpg,png").
pub fn count_exts_string(exts: &[String]) -> String {
    exts.join(",")
}
/// Ratakan tree SOURCE yang terlihat (hormat expand).
/// - 1 root → baris root disembunyikan, isinya jadi baris teratas
///   (nama tampil di header, BATCH_DASHBOARD §4.4).
/// - >1 root → tiap folder tampil sebagai baris root.
pub fn flatten_source(roots: &[BatchRoot], selected: &HashSet<String>) -> Vec<FlatRow> {
    let mut out = Vec::new();
    if roots.len() == 1 {
        if roots[0].source_root.children.is_empty() {
            // Folder kosong: tampilkan root-nya sendiri sebagai satu
            // baris — kalau tidak, src-rows kosong dan drop zone muncul
            // lagi seolah folder tidak terpilih (temuan verifikasi Dex
            // 28 Nov 2026: hanya toast yang membuktikan pilihannya).
            flatten_node(&roots[0].source_root, 0, selected, &mut out, true);
        } else {
            for c in &roots[0].source_root.children {
                flatten_node(c, 0, selected, &mut out, false);
            }
        }
    } else {
        for r in roots {
            flatten_node(&r.source_root, 0, selected, &mut out, true);
        }
    }
    out
}

/// Ratakan tree OUTPUT (hanya root yang output-nya sudah ada).
pub fn flatten_output(roots: &[BatchRoot], selected: &HashSet<String>) -> Vec<FlatRow> {
    let mut out = Vec::new();
    for r in roots {
        if let Some(o) = &r.output_root {
            if roots.len() == 1 {
                for c in &o.children {
                    flatten_node(c, 0, selected, &mut out, false);
                }
            } else {
                flatten_node(o, 0, selected, &mut out, true);
            }
        }
    }
    out
}

// ---------------------------------------------------------------------------
// Selection model — manual, seperti C# (LANJUTKAN §10)
// ---------------------------------------------------------------------------

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum BatchPanel {
    Source,
    Output,
}

#[derive(Debug, Clone, Default)]
pub struct BatchSelection {
    pub panel: Option<BatchPanel>,
    pub ids: Vec<String>,
    pub anchor: Option<String>,
    /// Snapshot sebelum klik kanan (C#: OnBatchTreePointerPressed
    /// menyimpan seleksi; RestoreBatchTreeSelection mengembalikannya
    /// setelah TreeView native meruntuhkannya).
    saved: Option<(Option<BatchPanel>, Vec<String>, Option<String>)>,
}

/// Deteksi klik ganda untuk tree BATCH: klik kedua pada (panel, id)
/// yang sama dalam 450ms = double-click. Dipakai di Rust (main.rs)
/// karena Slint `TouchArea.double-clicked` tidak bisa diandalkan di
/// sini: tiap klik tunggal mengganti model `src-rows`/`out-rows`
/// wholesale, sehingga elemen baris dibuat ulang dan deteksi
/// double-click winit kehilangan jejak klik pertama.
pub fn is_double_click(
    last: &mut Option<(String, String, std::time::Instant)>,
    panel: &str,
    id: &str,
    now: std::time::Instant,
) -> bool {
    let dbl = matches!(&*last, Some((p, i, t))
        if p == panel && i == id
            && now.duration_since(*t) < std::time::Duration::from_millis(450));
    *last = if dbl {
        None
    } else {
        Some((panel.to_string(), id.to_string(), now))
    };
    dbl
}

impl BatchSelection {
    /// Klik kiri pada satu baris (visible = baris yang sedang tampil
    /// di panel itu, dalam urutan tampil).
    /// - Tanpa modifier: seleksi = [id] + anchor = id. Pemanggil
    ///   (Rust, bukan Slint) juga set MASTER target + salin path.
    /// - Ctrl: toggle id; anchor = id.
    /// - Shift: range anchor..id (anchor = item terakhir diklik).
    pub fn click(&mut self, panel: BatchPanel, visible: &[FlatRow], id: &str, shift: bool, ctrl: bool) {        if self.panel != Some(panel) {
            self.panel = Some(panel);
            self.ids.clear();
            self.anchor = None;
        }
        if ctrl {
            if let Some(pos) = self.ids.iter().position(|x| x == id) {
                self.ids.remove(pos);
            } else {
                self.ids.push(id.to_string());
            }
            self.anchor = Some(id.to_string());
            return;
        }
        if shift {
            if let Some(anchor) = self.anchor.clone() {
                let ai = visible.iter().position(|r| r.id == anchor);
                let bi = visible.iter().position(|r| r.id == id);
                if let (Some(a), Some(b)) = (ai, bi) {
                    let (lo, hi) = if a <= b { (a, b) } else { (b, a) };
                    self.ids = visible[lo..=hi].iter().map(|r| r.id.clone()).collect();
                    return;
                }
            }
            self.ids = vec![id.to_string()];
            self.anchor = Some(id.to_string());
            return;
        }
        self.ids = vec![id.to_string()];
        self.anchor = Some(id.to_string());
    }

    /// Simpan seleksi sebelum klik kanan (tunnel).
    pub fn save(&mut self) {
        self.saved = Some((self.panel, self.ids.clone(), self.anchor.clone()));
    }

    /// Pulihkan seleksi setelah klik kanan (dispatcher Input).
    pub fn restore(&mut self) {
        if let Some((p, ids, a)) = self.saved.take() {
            self.panel = p;
            self.ids = ids;
            self.anchor = a;
        }
    }

    /// Snapshot ulang saat pointer dilepas — seleksi final yang dipakai
    /// command context menu (C#: OnBatchTreePointerReleased).
    pub fn snapshot(&mut self) {
        self.saved = Some((self.panel, self.ids.clone(), self.anchor.clone()));
    }

    pub fn clear(&mut self) {
        self.panel = None;
        self.ids.clear();
        self.anchor = None;
        self.saved = None;
    }

    pub fn contains(&self, id: &str) -> bool {
        self.ids.iter().any(|x| x == id)
    }
}

// ---------------------------------------------------------------------------
// Replace (Auto) — resolve pasangan (output, source)
// ---------------------------------------------------------------------------

/// Cari node berdasarkan id (full path) di semua root SOURCE/OUTPUT.
pub fn find_node<'a>(roots: &'a [BatchRoot], panel: BatchPanel, id: &str) -> Option<&'a BatchNode> {
    fn walk<'b>(n: &'b BatchNode, id: &str) -> Option<&'b BatchNode> {
        if n.path.to_string_lossy() == id {
            return Some(n);
        }
        for c in &n.children {
            if let Some(f) = walk(c, id) {
                return Some(f);
            }
        }
        None
    }
    for r in roots {
        let tree = match panel {
            BatchPanel::Source => &r.source_root,
            BatchPanel::Output => match &r.output_root {
                Some(o) => o,
                None => continue,
            },
        };
        if let Some(f) = walk(tree, id) {
            return Some(f);
        }
    }
    None
}

/// Versi mutable dari `find_node`.
pub fn find_node_mut<'a>(roots: &'a mut [BatchRoot], panel: BatchPanel, id: &str) -> Option<&'a mut BatchNode> {
    fn walk<'b>(n: &'b mut BatchNode, id: &str) -> Option<&'b mut BatchNode> {
        if n.path.to_string_lossy() == id {
            return Some(n);
        }
        for c in &mut n.children {
            if let Some(f) = walk(c, id) {
                return Some(f);
            }
        }
        None
    }
    for r in roots {
        let tree = match panel {
            BatchPanel::Source => &mut r.source_root,
            BatchPanel::Output => match &mut r.output_root {
                Some(o) => o,
                None => continue,
            },
        };
        if let Some(f) = walk(tree, id) {
            return Some(f);
        }
    }
    None
}

/// Toggle expand satu node direktori (lazy load anak saat pertama
/// dibuka — C# BatchNodeItem.LoadChildren). Mengembalikan `true`
/// bila node ditemukan.
pub fn toggle_expand(roots: &mut [BatchRoot], panel: BatchPanel, id: &str) -> bool {
    match find_node_mut(roots, panel, id) {
        Some(n) if n.is_dir => {
            n.load_children();
            n.expanded = !n.expanded;
            true
        }
        _ => false,
    }
}

/// Muat ulang anak-anak satu node direktori dari disk (setelah
/// buat/hapus subfolder di dalamnya).
/// Gabung hasil scan segar dengan subtree lama: node yang path-nya
/// masih ada memakai kembali anak + status expand yang sudah dimuat,
/// dan level yang sudah dimuat di-scan ulang secara rekursif (jadi
/// Refresh tidak menutup folder yang sedang dibuka, tidak membuang
/// seleksi pada cucu, dan tetap menampilkan perubahan di disk).
/// Tanpa ini, `rescan_all` membuang cucu yang sudah dimuat → seleksi
/// pada cucu tidak bisa di-resolve (Replace diam-diam kehilangan
/// pasangan; ketemu saat verifikasi GUI 28 Nov 2026).
fn merge_children(old: Vec<BatchNode>, dir: &Path) -> Vec<BatchNode> {
    let fresh = scan_children(dir);
    let mut old_map: std::collections::HashMap<PathBuf, BatchNode> =
        old.into_iter().map(|n| (n.path.clone(), n)).collect();
    fresh
        .into_iter()
        .map(|mut f| {
            if let Some(o) = old_map.remove(&f.path) {
                if o.children_loaded {
                    f.children = merge_children(o.children, &f.path);
                    f.children_loaded = true;
                }
                f.expanded = o.expanded;
                f
            } else {
                f
            }
        })
        .collect()
}

pub fn rescan_node(roots: &mut [BatchRoot], panel: BatchPanel, id: &str) {
    if let Some(n) = find_node_mut(roots, panel, id) {
        if n.is_dir {
            let old = std::mem::take(&mut n.children);
            n.children = merge_children(old, &n.path);
            n.children_loaded = true;
        }
    }
}

/// Hapus satu path dari tree (setelah dihapus dari disk): bila path
/// adalah root → buang root-nya; bila anak → muat ulang induknya.
pub fn remove_from_tree(roots: &mut Vec<BatchRoot>, panel: BatchPanel, path: &Path) {
    let key = path.to_string_lossy().into_owned();
    match panel {
        BatchPanel::Source => {
            if let Some(i) = roots.iter().position(|r| r.source_path.to_string_lossy() == key) {
                roots.remove(i);
                return;
            }
        }
        BatchPanel::Output => {
            if let Some(i) = roots.iter().position(|r| r.output_path.to_string_lossy() == key) {
                roots[i].output_root = None;
                return;
            }
        }
    }
    if let Some(parent) = path.parent() {
        let pid = parent.to_string_lossy().into_owned();
        rescan_node(roots, panel, &pid);
    }
}

/// Muat ulang SEMUA root dari disk (Refresh): baca ulang anak + cek
/// output pending.
pub fn rescan_all(roots: &mut [BatchRoot]) {
    for r in roots {
        let old = std::mem::take(&mut r.source_root.children);
        r.source_root.children = merge_children(old, &r.source_path);
        r.source_root.children_loaded = true;
        r.refresh_output();
        if let Some(o) = r.output_root.as_mut() {
            let old_o = std::mem::take(&mut o.children);
            o.children = merge_children(old_o, &o.path);
            o.children_loaded = true;
        }
    }
}

/// Resolve SATU item ke pasangan (output, source) — C#
/// `TryResolveReplaceFolders`:
/// - Root → path yang diklik, relatif "" → (OutputPath, SourcePath).
/// - Node direktori → root yang cocok dengan PREFIX TERPANJANG di
///   antara SourceFolders (menang bila folder bersarang); sisi yang
///   diklik dipakai apa adanya, sisi lain = root + relatif.
pub fn resolve_replace_pair(roots: &[BatchRoot], panel: BatchPanel, id: &str) -> Option<(PathBuf, PathBuf)> {
    let node = find_node(roots, panel, id)?;
    if !node.is_dir {
        return None;
    }
    let clicked = node.path.clone();
    // Cari root dengan prefix terpanjang yang mengandung node ini.
    let mut best: Option<(&BatchRoot, PathBuf)> = None;
    for r in roots {
        let base = match panel {
            BatchPanel::Source => &r.source_path,
            BatchPanel::Output => &r.output_path,
        };
        if let Ok(rel) = clicked.strip_prefix(base) {
            let len = base.as_os_str().len();
            if best.as_ref().map(|(_, b)| b.as_os_str().len()).unwrap_or(0) < len {
                best = Some((r, rel.to_path_buf()));
            }
        }
    }
    let (root, rel) = best?;
    match panel {
        BatchPanel::Source => Some((root.output_path.join(&rel), clicked)),
        BatchPanel::Output => Some((clicked, root.source_path.join(&rel))),
    }
}

/// Resolve SEMUA item terpilih ke pasangan (output, source).
/// Target klik kanan hanya fallback bila 1 item terpilih (pemanggil
/// yang menentukan: bila seleksi > 1, pakai seleksi; bila 1, pakai
/// target klik kanan bila ada, kalau tidak pakai seleksi itu).
pub fn resolve_replace_pairs(
    roots: &[BatchRoot],
    panel: BatchPanel,
    selected_ids: &[String],
) -> Vec<(PathBuf, PathBuf)> {
    let mut out = Vec::new();
    let mut seen = HashSet::new();
    for id in selected_ids {
        if let Some(p) = resolve_replace_pair(roots, panel, id) {
            let key = format!("{}|{}", p.0.display(), p.1.display());
            if seen.insert(key) {
                out.push(p);
            }
        }
    }
    out
}

// ---------------------------------------------------------------------------
// Folder Reguler (ala master_creator) — daftar direktori kerja tersimpan
// ---------------------------------------------------------------------------

#[derive(Debug, Clone, PartialEq, serde::Serialize, serde::Deserialize)]
pub struct RegulerRow {
    pub bulan: String,
    pub marketing: String,
    pub sekolah: String,
    pub path: String,
    /// Jumlah file di dalam folder sekolah (rekursif), per keranjang
    /// ekstensi — dihitung saat scan (penuh / inkremental per bulan)
    /// dan disimpan di cache, supaya daftar tampil instan tanpa
    /// menghitung ulang tiap baris (28 Nov 2026).
    /// `#[serde(default)]` = cache lama (tanpa field ini) tetap bisa
    /// dibaca; hitungannya 0 sampai scan ulang berikutnya.
    #[serde(default)]
    pub counts: FileCounts,
    /// Nomor prefix ala Master Creator (`parse_prefix_number`):
    /// "26. TK..." → 26; "26_TK..." → 26 (underscore diterima sebagai
    /// pemisah — penyimpangan dari MC, abeng 29 Nov 2026 "ubah saja").
    /// `#[serde(default)]` = cache lama.
    #[serde(default)]
    pub number: Option<u32>,
    /// Jenis ala Master Creator (`detect_kind`): WISUDA / PROFESI /
    /// PAS_FOTO / ... / UNKNOWN. "" = cache lama (belum dianalisis).
    #[serde(default)]
    pub kind: String,
    /// Kode dari NOTE sekolah (TIPE/WSD/MSK/bersama), format tampil
    /// ("TIPE 12, WSD 3") — "" bila tidak ada kode.
    #[serde(default)]
    pub note_codes: String,
    /// PSD master paling cocok untuk nomor sekolah ini (path lengkap)
    /// — "" bila tidak ada yang cocok / tidak ada lib master.
    #[serde(default)]
    pub best_psd: String,
}

// ---------------------------------------------------------------------------
// Hitungan file per folder (28 Nov 2026 — angka di kanan nama folder)
// ---------------------------------------------------------------------------

/// Cache hitungan file per folder + daftar permintaan yang masih
/// berjalan (PR #9, 30 Nov 2026): jalan rekursif di disk dipindah
/// ke worker latar — UI thread tidak pernah menghitung lagi.
/// `cache`: path folder → hitungan; `pending`: path yang sudah
/// diminta ke worker tapi hasilnya belum kembali (mencegah
/// permintaan duplikat tiap push).
#[derive(Debug, Default)]
pub struct CountsState {
    pub cache: HashMap<String, FileCounts>,
    pub pending: HashSet<String>,
}

/// Jumlah file rekursif di dalam satu folder, dikelompokkan per
/// keranjang ekstensi. `jpg` mencakup `.jpg` + `.jpeg` (case-insensitive);
/// `all` = semua file. Dipakai daftar Folder Reguler (per sekolah) dan
/// treeview (per folder) — ekstensi yang ditampilkan dipilih user
/// (`Batch.FileCountExtension`), keranjang lain tetap tersimpan supaya
/// ganti ekstensi tidak butuh scan ulang.
#[derive(Debug, Clone, Copy, Default, PartialEq, serde::Serialize, serde::Deserialize)]
pub struct FileCounts {
    pub all: u32,
    pub jpg: u32,
    pub png: u32,
    pub psd: u32,
    /// Ada file `.dma` (terkunci Locker) di dalam folder — diisi
    /// jalan hitung yang sama, tanpa jalan disk tambahan (29 Nov 2026).
    pub has_dma: bool,
}

/// Apakah nama file berakhiran `.dma` (case-insensitive)? Dipakai
/// badge terkunci baris file di tree (Locker, 29 Nov 2026).
pub fn is_dma_name(name: &str) -> bool {
    name.to_ascii_lowercase().ends_with(".dma")
}

impl FileCounts {
    /// Ambil keranjang sesuai pilihan ekstensi (`jpg` | `png` | `psd` |
    /// `all`; nilai lain = `jpg`).
    pub fn get(&self, ext: &str) -> u32 {
        match ext {
            "png" => self.png,
            "psd" => self.psd,
            "all" => self.all,
            _ => self.jpg,
        }
    }
}

/// Pilihan ekstensi yang sah untuk hitungan file. Nilai di luar daftar
/// (mis. dari DB lama/rusak) → `"jpg"` (default).
pub fn valid_file_count_ext(ext: &str) -> &'static str {
    match ext {
        "png" => "png",
        "psd" => "psd",
        "all" => "all",
        _ => "jpg",
    }
}

/// Label yang ditampilkan di samping angka (daftar Folder Reguler):
/// ekstensi itu sendiri, kecuali `all` → `"file"`.
pub fn file_count_ext_label(ext: &str) -> &'static str {
    match valid_file_count_ext(ext) {
        "all" => "file",
        other => other,
    }
}

/// Hitung file rekursif di bawah `dir`, dikelompokkan per keranjang.
/// - Hanya file (bukan direktori); nama tersembunyi (`.lnk`,
///   `desktop.ini`, dotfile) dilewati — sama seperti yang ditampilkan
///   tree (is_hidden_name).
/// - Symlink TIDAK diikuti (file_type entri, bukan target) — tidak
///   ada risiko putaran.
/// - Folder yang tidak bisa dibaca → 0 (bukan error): daftar tetap
///   tampil, angkanya saja 0.
pub fn count_files_recursive(dir: &Path) -> FileCounts {
    let mut counts = FileCounts::default();
    let mut stack: Vec<PathBuf> = vec![dir.to_path_buf()];
    while let Some(d) = stack.pop() {
        let Ok(rd) = std::fs::read_dir(&d) else {
            continue;
        };
        for e in rd.flatten() {
            let name = e.file_name().to_string_lossy().into_owned();
            if is_hidden_name(&name) {
                continue;
            }
            let ft = match e.file_type() {
                Ok(t) => t,
                Err(_) => continue,
            };
            if ft.is_dir() {
                stack.push(e.path());
            } else if ft.is_file() {
                counts.all += 1;
                match e.path().extension().and_then(|x| x.to_str()).unwrap_or("").to_ascii_lowercase().as_str() {
                    "jpg" | "jpeg" => counts.jpg += 1,
                    "png" => counts.png += 1,
                    "psd" => counts.psd += 1,
                    "dma" => counts.has_dma = true,
                    _ => {}
                }
            }
        }
    }
    counts
}

/// Baca MARKETING dari NOTE.txt di folder sekolah, bila ada baris
/// `MARKETING: <nama>` (master_creator memakai NOTE.txt untuk
/// automation). Kalau tidak ada → "".
pub fn marketing_from_note(folder: &Path) -> String {
    let note = folder.join("NOTE.txt");
    let Ok(text) = std::fs::read_to_string(&note) else {
        return String::new();
    };
    for line in text.lines() {
        let t = line.trim();
        if let Some(rest) = t.strip_prefix("MARKETING:").or_else(|| t.strip_prefix("Marketing:")) {
            return rest.trim().to_string();
        }
    }
    String::new()
}

/// Scan folder root untuk tabel Folder Reguler: tiap folder bulan
/// (pola `DD BULAN YYYY`) → tiap subfolder = satu baris sekolah.
/// Jalan di thread latar (pemanggil) supaya UI tidak lag.
/// `master_dirs` = folder-folder lib master PSD (induk dari path
/// template master yang terkonfigurasi) — untuk `best_psd` tiap
/// baris; kosong = best_psd selalu "".
pub fn scan_reguler(root: &Path, master_dirs: &[PathBuf]) -> Vec<RegulerRow> {
    let mut rows = Vec::new();
    for (bulan, mpath) in month_folders_sorted(root) {
        rows.extend(scan_reguler_month(root, &bulan, &mpath, master_dirs));
    }
    rows
}

/// Folder bulan di bawah root, urut natural (nama + path).
fn month_folders_sorted(root: &Path) -> Vec<(String, PathBuf)> {
    let Ok(rd) = std::fs::read_dir(root) else {
        return Vec::new();
    };
    let mut months: Vec<(String, PathBuf)> = rd
        .flatten()
        .filter_map(|e| {
            let name = e.file_name().to_string_lossy().into_owned();
            let is_dir = e.file_type().map(|t| t.is_dir()).unwrap_or(false);
            if is_dir && is_month_folder(&name) {
                Some((name, e.path()))
            } else {
                None
            }
        })
        .collect();
    months.sort_by(|a, b| natural_cmp(&a.0, &b.0));
    months
}

/// Pindai SATU folder bulan → baris-baris sekolah di bulan itu.
/// Dipakai scan penuh (scan_reguler) dan refresh inkremental
/// (hanya bulan yang mtime-nya berubah yang dipindai ulang).
/// Tiap baris diperkaya analisis ala Master Creator (nomor, jenis,
/// kode NOTE, PSD master paling cocok) — lihat `enrich_reguler_row`.
pub fn scan_reguler_month(
    _root: &Path,
    bulan: &str,
    mpath: &Path,
    master_dirs: &[PathBuf],
) -> Vec<RegulerRow> {
    let mut rows = Vec::new();
    let Ok(sd) = std::fs::read_dir(mpath) else {
        return rows;
    };
    let mut entries: Vec<(String, PathBuf)> = sd
        .flatten()
        .filter_map(|e| {
            let name = e.file_name().to_string_lossy().into_owned();
            let is_dir = e.file_type().map(|t| t.is_dir()).unwrap_or(false);
            if is_dir && !is_hidden_name(&name) {
                Some((name, e.path()))
            } else {
                None
            }
        })
        .collect();
    entries.sort_by(|a, b| natural_cmp(&a.0, &b.0));
    for (name, path) in entries {
        // Dua bentuk layout bulan: langsung sekolah (bulan →
        // sekolah, berisi file foto) atau lewat kategori bernomor
        // (bulan → "1. PAS FOTO" → sekolah). Kategori dikenali
        // karena isinya HANYA subfolder sekolah (tanpa file);
        // sekolah dikenali karena berisi file (foto/catatan).
        let child_dirs = subdirs_sorted(&path);
        let has_files = std::fs::read_dir(&path)
            .map(|rd| {
                rd.flatten().any(|e| {
                    e.file_type().map(|t| t.is_file()).unwrap_or(false)
                })
            })
            .unwrap_or(false);
        // Sekolah dikenali juga dari anak isi-sekolahnya: kategori
        // (mis. "1. PAS FOTO") berisi sekolah, bukan DOC/MENTAHAN/
        // PILIHAN langsung — jadi folder yang punya anak bernama
        // DOC / MENTAHAN* / PILIHAN* adalah sekolah, walau tidak
        // punya file langsung (tanpa NOTE.txt). Tanpa ini, sekolah
        // semacam itu salah dibaca sebagai kategori dan namanya jadi
        // "DOC"/"PILIHAN" (temuan verifikasi 28 Nov 2026: SDN-B
        // yang hanya berisi folder PILIHAN; 29 Nov 2026: sekolah
        // tes yang hanya berisi DOC).
        let has_school_child = child_dirs.iter().any(|(n, _)| {
            let up = n.to_ascii_uppercase();
            up == "DOC"
                || up.starts_with("MENTAHAN")
                || up.starts_with("PILIHAN")
                // Typo PILIHAN ("PILIHIN", "PLIHIN") juga menandai
                // sekolah (abeng 29 Nov 2026).
                || is_pilihan_name(&up)
        });
        if !child_dirs.is_empty() && !has_files && !has_school_child {
            // Folder perantara = nama MARKETING (aturan abeng 30 Nov
            // 2026: Bulan → Marketing → Sekolah) — namanya dibawa ke
            // baris supaya kolom MARKETING terisi dari path, bukan
            // cuma dari NOTE.txt (yang sering tidak ada).
            for (sekolah, spath) in child_dirs {
                rows.push(enrich_reguler_row(bulan, &sekolah, &spath, master_dirs, Some(&name)));
            }
        } else {
            rows.push(enrich_reguler_row(bulan, &name, &path, master_dirs, None));
        }
    }
    rows
}

/// Bangun satu baris sekolah + analisis ala Master Creator:
/// nomor prefix, jenis dari nama, kode dari NOTE, PSD master.
/// Hitungan file rekursif dihitung di sini (thread scan latar).
/// `marketing_folder`: nama folder INDUK sekolah bila sekolah duduk
/// di bawah satu folder perantara (Bulan → Marketing → Sekolah) —
/// dipakai sebagai kolom MARKETING bila NOTE.txt sekolah TIDAK
/// menyebut marketing. NOTE menang bila ada: eksplisit mengalahkan
/// tebakan dari nama folder (1 Des 2026, aturan abeng: struktur
/// path Bulan → Marketing → Sekolah; tes lama "1. PAS FOTO" +
/// NOTE "Nunuy" tetap "Nunuy").
fn enrich_reguler_row(
    bulan: &str,
    sekolah: &str,
    spath: &Path,
    master_dirs: &[PathBuf],
    marketing_folder: Option<&str>,
) -> RegulerRow {
    let from_note = marketing_from_note(spath);
    let marketing = if !from_note.is_empty() {
        from_note
    } else {
        marketing_folder
            .map(str::trim)
            .filter(|s| !s.is_empty())
            .unwrap_or("")
            .to_string()
    };
    let number = crate::mc_scan::parse_prefix_number(sekolah);
    let kind = crate::mc_scan::detect_kind(sekolah);
    let note_blob = crate::mc_scan::collect_note_text(spath);
    let note_codes = crate::mc_scan::format_note_codes(
        &crate::mc_scan::extract_note_codes(&note_blob),
    );
    // PSD master: hanya bila ada nomor (MC butuh `num3`) + ada lib.
    let best_psd = match number {
        Some(n) if !master_dirs.is_empty() => {
            let must = crate::mc_scan::must_contain_for_kind(kind);
            crate::mc_scan::find_best_psd_in_dirs(
                master_dirs,
                &crate::mc_scan::num3_str(n),
                &must,
            )
        }
        _ => String::new(),
    };
    RegulerRow {
        bulan: bulan.to_string(),
        marketing,
        sekolah: sekolah.to_string(),
        path: spath.to_string_lossy().into_owned(),
        counts: count_files_recursive(spath),
        number,
        kind: kind.label().to_string(),
        note_codes,
        best_psd,
    }
}

// ---------------------------------------------------------------------------
// Folder Reguler — CACHE + REFRESH INKREMENTAL (28 Nov 2026, temuan
// master_creator: tiap buka dialog, _RegularScanWorker jalan ulang
// penuh dari nol + _fill_table membangun ulang ribuan baris; hasil
// scan TIDAK pernah disimpan; root UNC jadi tiap listing = satu
// round-trip SMB. Port menyimpan hasil scan terakhir di DB dan
// hanya memindai ulang bulan yang mtime-nya berubah — tanpa
// FileSystemWatcher lewat SMB (event sering tidak sampai),
// bandingkan mtime seperti watcher Explorer (polling 2 detik).
// ---------------------------------------------------------------------------

/// Detik epoch sekarang (untuk `scanned_at`).
pub fn now_unix() -> u64 {
    std::time::SystemTime::now()
        .duration_since(std::time::UNIX_EPOCH)
        .map(|d| d.as_secs())
        .unwrap_or(0)
}

/// Fingerprint satu folder bulan: nama + mtime (nanodetik epoch).
/// Nanodetik — bukan detik — supaya perubahan dalam detik yang sama
/// tetap terdeteksi (scan lalu tambah sekolah seketika).
/// mtime 0 = metadata tak terbaca → selalu dianggap berubah (aman).
#[derive(Debug, Clone, PartialEq, serde::Serialize, serde::Deserialize)]
pub struct MonthFp {
    pub name: String,
    pub mtime: u64,
}

/// Cache hasil scan Folder Reguler (DB `Batch.FolderReguler.Cache`,
/// JSON): baris terakhir + fingerprint mtime tiap folder bulan +
/// waktu scan. Daftar tampil instan dari cache; worker latar
/// membandingkan fingerprint dan hanya memindai ulang bulan berubah.
#[derive(Debug, Clone, PartialEq, serde::Serialize, serde::Deserialize)]
pub struct RegulerCache {
    pub dir: String,
    pub scanned_at: u64,
    pub months: Vec<MonthFp>,
    pub rows: Vec<RegulerRow>,
    /// Versi hitungan file per baris (28 Nov 2026): 0 = cache lama
    /// tanpa `counts` (sebelum angka file) — refresh inkremental
    /// memindai ulang semua bulan sekali untuk mengisinya, lalu
    /// menyimpan 1. `#[serde(default)]` = cache lama tetap terbaca.
    #[serde(default)]
    pub counts_v: u32,
}

/// Fingerprint murah satu root: daftar + mtime folder bulan saja
/// (segelintir round-trip — tanpa membaca isi tiap bulan).
pub fn reguler_month_fingerprints(root: &Path) -> Vec<MonthFp> {
    month_folders_sorted(root)
        .iter()
        .map(|(name, path)| MonthFp {
            name: name.clone(),
            mtime: std::fs::metadata(path)
                .and_then(|m| m.modified())
                .ok()
                .and_then(|t| t.duration_since(std::time::UNIX_EPOCH).ok())
                .map(|d| d.as_nanos() as u64)
                .unwrap_or(0),
        })
        .collect()
}

/// Bandingkan fingerprint cache dengan fingerprint sekarang:
/// (bulan berubah/baru → pindai ulang, bulan hilang → buang barisnya).
/// Bulan yang mtime-nya sama persis dilewati.
pub fn reguler_cache_diff(
    old: &RegulerCache,
    new_fps: &[MonthFp],
) -> (Vec<String>, Vec<String>) {
    let changed: Vec<String> = new_fps
        .iter()
        .filter(|fp| {
            old.months
                .iter()
                .find(|m| m.name == fp.name)
                .map(|m| m.mtime != fp.mtime)
                .unwrap_or(true)
        })
        .map(|fp| fp.name.clone())
        .collect();
    let removed: Vec<String> = old
        .months
        .iter()
        .filter(|m| !new_fps.iter().any(|fp| fp.name == m.name))
        .map(|m| m.name.clone())
        .collect();
    (changed, removed)
}

/// Gabungkan baris cache dengan hasil pindai ulang bulan-bulan yang
/// berubah: buang baris bulan berubah/hilang, lalu tambah baris baru;
/// urut lagi (bulan natural, lalu sekolah natural — sama seperti
/// scan penuh).
pub fn reguler_merge_rows(
    cached: &[RegulerRow],
    changed: &[String],
    removed: &[String],
    fresh: Vec<RegulerRow>,
) -> Vec<RegulerRow> {
    let mut rows: Vec<RegulerRow> = cached
        .iter()
        .filter(|r| !changed.contains(&r.bulan) && !removed.contains(&r.bulan))
        .cloned()
        .collect();
    rows.extend(fresh);
    rows.sort_by(|a, b| {
        natural_cmp(&a.bulan, &b.bulan).then_with(|| natural_cmp(&a.sekolah, &b.sekolah))
    });
    rows
}

/// Resolusi PILIHAN (temuan master_creator `_resolve_pilihan_dir`,
/// open_folder_reguler_popup — dibaca PERSIS dari bytecode,
/// carve.py → mc_extract/, Python 3.13 + mc_dis_local.py,
/// 28 Nov 2026 14:55; hal terbuka sebelumnya kini TERTUTUP).
/// Urutan kandidat, berhenti di yang pertama ketemu:
/// 1. pp = normpath(path.strip()); kosong / bukan dir → None.
/// 2. base = basename(pp); base.strip().upper() == "PILIHAN" →
///    kembalikan pp apa adanya (path itu sendiri sudah PILIHAN).
/// 3. cand = join(pp, "PILIHAN"); isdir(cand) → kembalikan cand.
/// 4. Scan anak-anak pp satu-satu; nama .strip().upper() ==
///    "PILIHAN" DAN is_dir → kembalikan join(pp, nama) — jadi
///    "Pilihan"/"pilihan" huruf apa pun diterima di langkah ini,
///    tapi langkah 3 yang persis huruf besar dicek dulu.
/// 5. Tidak ada → None (missing; folder tidak ditambahkan).
/// Semua kegagalan (basename/listdir) ditangkap → None/lanjut.
/// (Rust PathBuf dari read_dir join sudah ternormalisasi —
/// setara normpath; tidak ada trailing-slash.)
///
/// PENYIMPANGAN dari MC (abeng 29 Nov 2026, WAJIB): pencocokan nama
/// memakai `is_pilihan_name` — jarak Levenshtein ≤ 2 ke "PILIHAN",
/// bukan exact "PILIHAN". Folder pick_root di lapangan sering typo
/// ("PILIHIN", "PLIHIN"). Langkah 3+4 digabung jadi satu scan yang
/// memilih kandidat TERBAIK (jarak terkecil; seri → nama terkecil,
/// deterministik) — exact "PILIHAN" (jarak 0) selalu menang bila ada.
/// Berlaku untuk tampilan SOURCE di tree DAN pemicu proses (keduanya
/// lewat fungsi ini).
pub fn resolve_pilihan_dir(school: &Path) -> Option<PathBuf> {
    // 1. Bukan dir → missing.
    if !school.is_dir() {
        return None;
    }
    // 2. Folder itu sendiri sudah PILIHAN (termasuk typo).
    if let Some(base) = school.file_name().and_then(|n| n.to_str()) {
        if is_pilihan_name(base) {
            return Some(school.to_path_buf());
        }
    }
    // 3+4. Scan anak-anak: kandidat terbaik (jarak terkecil ke
    // "PILIHAN"; seri → nama terkecil supaya deterministik).
    //
    // 10 Des 2026 (bug mirror SOURCE=OUTPUT, terbukti di PC abeng):
    // folder OUTPUT memuat PILIHAN sebagai SHORTCUT ".lnk", bukan
    // folder — dulu hanya is_dir() yang diperiksa sehingga .lnk ini
    // dilewati dan fungsi jatuh ke fallback (folder output sendiri)
    // → panel SOURCE menampilkan isi OUTPUT (mirror). C# menangani
    // kedua bentuk (folder via drag, shortcut via ResolveShortcutTarget
    // — "user biasanya antara drag folder PILIHAN atau shortcut PILIHAN",
    // abeng 10 Des 2026). Sekarang: folder PILIHAN LANGSUNG dipakai;
    // "PILIHAN*.lnk" di-resolve targetnya dan dipakai bila target itu
    // folder valid.
    let mut best: Option<(usize, String, PathBuf)> = None;
    if let Ok(rd) = std::fs::read_dir(school) {
        for e in rd.flatten() {
            let is_dir = e.file_type().map(|t| t.is_dir()).unwrap_or(false);
            let name = e.file_name().to_string_lossy().into_owned();
            if !is_dir {
                // Shortcut PILIHAN.lnk / PILIHIN.lnk di folder output:
                // resolve target .lnk (jalur COM yang sama dengan C#).
                let is_lnk = name.to_ascii_lowercase().ends_with(".lnk");
                if !is_lnk {
                    continue;
                }
                let stem = name.trim_end_matches(".lnk").trim_end_matches(".LNK").trim();
                let d = pilihan_distance(stem);
                if d > 2 {
                    continue;
                }
                let target = match crate::platform::resolve_shortcut(
                    &e.path().to_string_lossy(),
                ) {
                    Some(t) => t,
                    None => continue,
                };
                let tp = std::path::PathBuf::from(&target);
                if !tp.is_dir() {
                    continue;
                }
                let replace = match &best {
                    None => true,
                    Some((bd, bn, _)) => d < *bd || (d == *bd && (stem) < (bn.as_str())),
                };
                if replace {
                    best = Some((d, stem.to_string(), tp));
                }
                continue;
            }
            let d = pilihan_distance(&name);
            if d > 2 {
                continue;
            }
            let replace = match &best {
                None => true,
                Some((bd, bn, _)) => d < *bd || (d == *bd && name < *bn),
            };
            if replace {
                best = Some((d, name, e.path()));
            }
        }
    }
    // 5. Tidak ada.
    best.map(|(_, _, p)| p)
}

/// Jarak Levenshtein (edit distance) antara dua string pendek.
fn levenshtein(a: &str, b: &str) -> usize {
    let a: Vec<char> = a.chars().collect();
    let b: Vec<char> = b.chars().collect();
    let mut prev: Vec<usize> = (0..=b.len()).collect();
    let mut cur = vec![0usize; b.len() + 1];
    for (i, ca) in a.iter().enumerate() {
        cur[0] = i + 1;
        for (j, cb) in b.iter().enumerate() {
            let cost = if ca == cb { 0 } else { 1 };
            cur[j + 1] = (prev[j + 1] + 1).min(cur[j] + 1).min(prev[j] + cost);
        }
        std::mem::swap(&mut prev, &mut cur);
    }
    prev[b.len()]
}

/// Jarak nama folder (trim + huruf besar) ke "PILIHAN".
fn pilihan_distance(name: &str) -> usize {
    levenshtein(&name.trim().to_ascii_uppercase(), "PILIHAN")
}

/// Apakah nama folder ini varian (termasuk typo) dari "PILIHAN"?
/// Cocok bila jarak Levenshtein ≤ 2 — mencakup "PILIHAN", "Pilihan",
/// "PILIHIN", "PLIHIN", "PILIH", "PILIHAN2"; menolak "DOC",
/// "MENTAHAN", "PILOT", "PILIHAN SEKOLAH" (jarak > 2).
/// (Abeng 29 Nov 2026: folder pick_root di lapangan sering typo —
/// resolve harus robust, bukan exact "PILIHAN" saja. Penyimpangan
/// dari MC yang disengaja, seperti underscore pemisah nomor.)
pub fn is_pilihan_name(name: &str) -> bool {
    pilihan_distance(name) <= 2
}

/// Subdirektori (bukan file tersembunyi) satu folder, urut natural.
fn subdirs_sorted(path: &Path) -> Vec<(String, PathBuf)> {
    let Ok(rd) = std::fs::read_dir(path) else {
        return Vec::new();
    };
    let mut v: Vec<(String, PathBuf)> = rd
        .flatten()
        .filter_map(|e| {
            let name = e.file_name().to_string_lossy().into_owned();
            let is_dir = e.file_type().map(|t| t.is_dir()).unwrap_or(false);
            if is_dir && !is_hidden_name(&name) {
                Some((name, e.path()))
            } else {
                None
            }
        })
        .collect();
    v.sort_by(|a, b| natural_cmp(&a.0, &b.0));
    v
}

// ---------------------------------------------------------------------------
// Folder Reguler — satu direktori kerja tersimpan (ala master_creator:
// _dir_manager_*: dropdown + tombol hapus, status per-direktori dengan
// warna, work lock, ingat konteks output per direktori).
// Disimpan di DB `Batch.FolderReguler` sebagai JSON array.
// ---------------------------------------------------------------------------

#[derive(Debug, Clone, PartialEq, serde::Serialize, serde::Deserialize)]
pub struct RegulerDir {
    pub path: String,
    /// Kunci manual (pin): tidak bisa dihapus dari daftar selama terkunci.
    #[serde(default)]
    pub locked: bool,
    /// Konteks output terakhir yang dipakai bersama direktori ini
    /// (nilai `Paths.LocalOutput` saat run terakhir) — dipulihkan saat
    /// direktori dipilih lagi (master_creator: _remember_output_context
    /// / _dir_manager_restore_output_context).
    #[serde(default)]
    pub last_output: String,
}

impl RegulerDir {
    pub fn new(path: &str) -> Self {
        RegulerDir { path: path.to_string(), locked: false, last_output: String::new() }
    }

    /// Nama tampil di dropdown (nama folder terakhir).
    pub fn display_name(&self) -> String {
        std::path::Path::new(&self.path)
            .file_name()
            .map(|n| n.to_string_lossy().into_owned())
            .unwrap_or_else(|| self.path.clone())
    }
}

// ---------------------------------------------------------------------------
// Working set — sekolah/folder yang sudah dibuka sebagai SOURCE (daftar
// Folder Reguler, Pilih Folder, kirim dari Explorer). Tampil di dropdown
// direktori di atas treeview (ala "Direktori :" master_creator):
// ganti dropdown = ganti sekolah di treeview. Terbaru dulu, maks 20.
// HANYA SESI (2 Des 2026, prinsip abeng: tampilan Forja Reguler khusus
// search folder saja, TIDAK menyimpan history direktori yang dimasukkan/
// dibuka) — TIDAK lagi disimpan ke DB `Batch.WorkingSet`; kunci lama
// dihapus saat startup (main.rs). Restart app = working set kosong.
// ---------------------------------------------------------------------------

#[derive(Debug, Clone, PartialEq, serde::Serialize, serde::Deserialize)]
pub struct WorkingSetEntry {
    pub name: String,
    pub path: String,
}

pub const WORKING_SET_MAX: usize = 20;

/// Masukkan (nama, path) ke depan working set: dedup berdasarkan path
/// (tak peka huruf besar — Windows), potong ke maks 20.
pub fn working_set_add(set: &mut Vec<WorkingSetEntry>, name: &str, path: &str) {
    let lower = path.to_ascii_lowercase();
    set.retain(|e| e.path.to_ascii_lowercase() != lower);
    set.insert(
        0,
        WorkingSetEntry { name: name.to_string(), path: path.to_string() },
    );
    set.truncate(WORKING_SET_MAX);
}

/// Status satu direktori reguler (teks kunci untuk .slint — warna
/// dipetakan di sana; prioritas: hilang > dipakai > terkunci > kosong).
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum RegulerStatus {
    Ready,
    Empty,
    Missing,
    Locked,
    InUse,
}

impl RegulerStatus {
    pub fn key(&self) -> &'static str {
        match self {
            RegulerStatus::Ready => "ready",
            RegulerStatus::Empty => "empty",
            RegulerStatus::Missing => "missing",
            RegulerStatus::Locked => "locked",
            RegulerStatus::InUse => "inuse",
        }
    }

    pub fn label(&self) -> &'static str {
        match self {
            RegulerStatus::Ready => "Siap",
            RegulerStatus::Empty => "Kosong",
            RegulerStatus::Missing => "Tidak ada",
            RegulerStatus::Locked => "Terkunci",
            RegulerStatus::InUse => "Dipakai",
        }
    }
}

/// Apakah direktori punya minimal satu subfolder bulan
/// (pola `DD BULAN YYYY`)?
pub fn reguler_has_months(path: &Path) -> bool {
    let Ok(rd) = std::fs::read_dir(path) else {
        return false;
    };
    rd.flatten().any(|e| {
        let name = e.file_name().to_string_lossy().into_owned();
        e.file_type().map(|t| t.is_dir()).unwrap_or(false) && is_month_folder(&name)
    })
}

/// Apakah path ini tampak seperti ROOT Folder Reguler (bahan scan):
/// punya minimal satu folder bulan langsung di bawahnya. Dipakai
/// `apply_reguler_root` (Settings → Paths) untuk memutuskan: root
/// (disimpan + dipindai) atau bukan (ditolak). Sama dengan
/// `reguler_has_months`, nama saja yang membedakan maksudnya
/// (1 Des 2026, aturan abeng: yang disimpan = link path ROOT).
pub fn is_reguler_root(path: &Path) -> bool {
    !reguler_month_fingerprints(path).is_empty()
}

pub fn reguler_status(dir: &RegulerDir, in_use: bool) -> RegulerStatus {
    let p = std::path::Path::new(&dir.path);
    if !p.is_dir() {
        return RegulerStatus::Missing;
    }
    if in_use {
        return RegulerStatus::InUse;
    }
    if dir.locked {
        return RegulerStatus::Locked;
    }
    if reguler_has_months(p) {
        RegulerStatus::Ready
    } else {
        RegulerStatus::Empty
    }
}

/// Bulan-bulan unik dari hasil scan (urut natural), untuk filter bulan.
pub fn reguler_months(rows: &[RegulerRow]) -> Vec<String> {
    let mut months: Vec<String> = rows.iter().map(|r| r.bulan.clone()).collect();
    months.sort_by(|a, b| natural_cmp(a, b));
    months.dedup();
    months
}

/// Filter baris scan: teks cari (nama sekolah / jenis / kode NOTE,
/// tak peka huruf besar) + bulan ("" = semua bulan).
pub fn filter_reguler_rows(rows: &[RegulerRow], query: &str, month: &str) -> Vec<RegulerRow> {
    let q = query.trim().to_ascii_lowercase();
    rows.iter()
        .filter(|r| {
            (month.is_empty() || r.bulan == month)
                && (q.is_empty()
                    || r.sekolah.to_ascii_lowercase().contains(&q)
                    || r.marketing.to_ascii_lowercase().contains(&q)
                    || r.kind.to_ascii_lowercase().contains(&q)
                    || r.note_codes.to_ascii_lowercase().contains(&q))
        })
        .cloned()
        .collect()
}

// ---------------------------------------------------------------------------
// Task Manager — tugas BATCH (desain master_creator, MEMORY 28 Nov 00:56)
// ---------------------------------------------------------------------------

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum PhaseState {
    Pending,
    Running,
    Done,
    Failed,
    Waiting,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum TaskState {
    Queued,
    Running,
    /// Barrier: menunggu save Photoshop selesai sebelum lanjut
    /// (master_creator: _automation_wait_for_save + prompt lanjut).
    WaitingSave,
    Done,
    Failed,
    Cancelled,
}

#[derive(Debug, Clone)]
pub struct TaskPhase {
    pub label: String,
    pub state: PhaseState,
}

#[derive(Debug, Clone)]
pub struct BatchTask {
    pub id: String,
    pub title: String,
    pub state: TaskState,
    /// 0..100
    pub progress: i32,
    pub phases: Vec<TaskPhase>,
    pub lines: Vec<String>,
    /// Follow-up yang antre setelah tugas ini (mis. duplikat setelah
    /// save) — master_creator: _automation_enqueue_followup.
    pub followups: Vec<String>,
}

impl BatchTask {
    pub fn new(id: &str, title: &str, phase_labels: &[&str]) -> Self {
        BatchTask {
            id: id.to_string(),
            title: title.to_string(),
            state: TaskState::Queued,
            progress: 0,
            phases: phase_labels.iter().map(|l| TaskPhase { label: l.to_string(), state: PhaseState::Pending }).collect(),
            lines: Vec::new(),
            followups: Vec::new(),
        }
    }

    pub fn set_phase(&mut self, idx: usize, state: PhaseState) {
        if let Some(p) = self.phases.get_mut(idx) {
            p.state = state;
        }
        let total = self.phases.len().max(1) as i32;
        let done = self.phases.iter().filter(|p| p.state == PhaseState::Done).count() as i32;
        self.progress = done * 100 / total;
    }

    /// Tandai fase yang labelnya sama dengan path root (cocokkan nama
    /// folder terakhir) — dipakai timer drain saat RootDone tiba.
    ///
    /// Urutan fallback (29 Nov 2026, temuan verifikasi GUI): root src
    /// bisa jadi subfolder PILIHAN (`resolve_pilihan_dir`), jadi nama
    /// folder terakhir ("PILIHAN") TIDAK cocok dengan label sekolah.
    /// (1) cocok label; (2) fase yang sedang Running; (3) fase Pending
    /// pertama — root jalan berurutan, jadi Pending pertama adalah
    /// root yang baru selesai. Tanpa (3), RootDone hilang diam-diam
    /// bila tidak ada fase Running (tidak ada yang memajukan Running
    /// ke fase berikut), dan tugas tampil "Selesai" dengan satu fase
    /// masih ○ Pending. Setelah menandai, fase Pending berikut
    /// dimajukan jadi Running supaya progres live terlihat.
    pub fn set_phase_by_root(&mut self, root_path: &str, state: PhaseState) {
        let name = std::path::Path::new(root_path)
            .file_name()
            .map(|n| n.to_string_lossy().into_owned())
            .unwrap_or_else(|| root_path.to_string());
        let idx = self
            .phases
            .iter()
            .position(|p| p.label == name)
            .or_else(|| {
                self.phases
                    .iter()
                    .position(|p| p.state == PhaseState::Running)
            })
            .or_else(|| {
                self.phases
                    .iter()
                    .position(|p| p.state == PhaseState::Pending)
            });
        if let Some(idx) = idx {
            self.set_phase(idx, state);
            // Majukan fase Pending berikut jadi Running (bila ada).
            if let Some(next) = self
                .phases
                .iter()
                .position(|p| p.state == PhaseState::Pending)
            {
                if let Some(p) = self.phases.get_mut(next) {
                    p.state = PhaseState::Running;
                }
            }
        }
    }

    /// Tambah baris log ke detail tugas (hanya N terakhir disimpan).
    pub fn append_line(&mut self, line: &str) {
        self.lines.push(line.to_string());
        if self.lines.len() > 40 {
            let excess = self.lines.len() - 40;
            self.lines.drain(..excess);
        }
    }

    /// Kunci teks state untuk .slint (warna dipetakan di sana).
    pub fn state_key(&self) -> &'static str {
        match self.state {
            TaskState::Queued => "queued",
            TaskState::Running => "running",
            TaskState::WaitingSave => "waiting",
            TaskState::Done => "done",
            TaskState::Failed => "failed",
            TaskState::Cancelled => "cancelled",
        }
    }

    pub fn state_label(&self) -> &'static str {
        match self.state {
            TaskState::Queued => "Antre",
            TaskState::Running => "Berjalan",
            TaskState::WaitingSave => "Menunggu save",
            TaskState::Done => "Selesai",
            TaskState::Failed => "Gagal",
            TaskState::Cancelled => "Dibatalkan",
        }
    }
}

// ---------------------------------------------------------------------------
// Manifest copy-edit (28 Nov 2026 — indikator manifest saat sekolah
// dibuka ulang). Cermin PERSIS `_photoshop_utils.manifest_path_for`
// (buat_master.py): path STABIL per folder PILIHAN, supaya DUPLIKAT
// bisa menemukannya lagi kapan saja setelah fase 1 selesai:
//   <oke_base>/_bm_copy_edit/manifest_<sha1(normcase(abspath(pilihan)))[:12]>.json
// `normcase` = di Windows huruf kecil + '/' → '\'; di POSIX identitas
// (sama seperti Python). SHA-1 ditulis tangan di sini (bukan crate
// baru — build offline; vektor uji di bawah dicocokkan ke hashlib).
// ---------------------------------------------------------------------------

/// SHA-1 (FIPS 180-1), mengembalikan hex lowercase 40 karakter.
pub fn sha1_hex(data: &[u8]) -> String {
    let mut h: [u32; 5] = [0x67452301, 0xEFCDAB89, 0x98BADCFE, 0x10325476, 0xC3D2E1F0];
    let bitlen = (data.len() as u64).wrapping_mul(8);
    let mut msg = data.to_vec();
    msg.push(0x80);
    while msg.len() % 64 != 56 {
        msg.push(0);
    }
    msg.extend_from_slice(&bitlen.to_be_bytes());
    for chunk in msg.chunks_exact(64) {
        let mut w = [0u32; 80];
        for i in 0..16 {
            w[i] = u32::from_be_bytes([chunk[i * 4], chunk[i * 4 + 1], chunk[i * 4 + 2], chunk[i * 4 + 3]]);
        }
        for i in 16..80 {
            w[i] = (w[i - 3] ^ w[i - 8] ^ w[i - 14] ^ w[i - 16]).rotate_left(1);
        }
        let (mut a, mut b, mut c, mut d, mut e) = (h[0], h[1], h[2], h[3], h[4]);
        for (i, &wi) in w.iter().enumerate() {
            let (f, k) = match i {
                0..=19 => ((b & c) | ((!b) & d), 0x5A827999u32),
                20..=39 => (b ^ c ^ d, 0x6ED9EBA1),
                40..=59 => ((b & c) | (b & d) | (c & d), 0x8F1BBCDC),
                _ => (b ^ c ^ d, 0xCA62C1D6),
            };
            let tmp = a
                .rotate_left(5)
                .wrapping_add(f)
                .wrapping_add(e)
                .wrapping_add(k)
                .wrapping_add(wi);
            e = d;
            d = c;
            c = b.rotate_left(30);
            b = a;
            a = tmp;
        }
        h[0] = h[0].wrapping_add(a);
        h[1] = h[1].wrapping_add(b);
        h[2] = h[2].wrapping_add(c);
        h[3] = h[3].wrapping_add(d);
        h[4] = h[4].wrapping_add(e);
    }
    h.iter().map(|x| format!("{:08x}", x)).collect()
}

/// Path manifest untuk satu folder PILIHAN (sumber aktif), cermin
/// `manifest_path_for(pilihan_path, output_base)` — output_base =
/// OKE BASE (`Paths.OkeBase`). `None` bila oke_base kosong.
pub fn manifest_path_for(pilihan: &Path, oke_base: &str) -> Option<PathBuf> {
    if oke_base.trim().is_empty() {
        return None;
    }
    // normcase: Windows → huruf kecil + '/' → '\'; POSIX → apa adanya.
    let abs = if pilihan.is_absolute() {
        pilihan.to_path_buf()
    } else {
        std::env::current_dir().unwrap_or_default().join(pilihan)
    };
    let key_src = {
        let s = abs.to_string_lossy().into_owned();
        #[cfg(windows)]
        let s = s.replace('/', "\\").to_ascii_lowercase();
        s
    };
    let key = &sha1_hex(key_src.as_bytes())[..12];
    Some(
        PathBuf::from(oke_base)
            .join("_bm_copy_edit")
            .join(format!("manifest_{}.json", key)),
    )
}

/// Apakah file manifest untuk folder sumber ini ada di disk.
pub fn manifest_exists(pilihan: &Path, oke_base: &str) -> bool {
    manifest_path_for(pilihan, oke_base)
        .map(|p| p.is_file())
        .unwrap_or(false)
}

// ---------------------------------------------------------------------------
// State keseluruhan BATCH (dipegang main.rs)
// ---------------------------------------------------------------------------

#[derive(Debug, Default)]
pub struct BatchState {
    pub roots: Vec<BatchRoot>,
    pub local_output: String,
    pub oke_base: String,
    pub selection: BatchSelection,
    pub has_manifest: bool,
    /// Ekstensi yang dihitung untuk angka file di treeview SOURCE
    /// (`jpg` | `png` | `psd` | `all`; DB
    /// `Batch.FileCountExtensionSource`, fallback
    /// `Batch.FileCountExtension` lama; default `"jpg"`).
    /// "" = belum dimuat dari DB — `valid_file_count_ext`
    /// mengembalikannya ke `"jpg"`. (29 Nov 2026, abeng: tiap panel
    /// punya Hitung sendiri — SOURCE dan OUTPUT bisa beda jenis.)
    pub file_count_ext_src: String,
    /// Sama untuk treeview OUTPUT (DB
    /// `Batch.FileCountExtensionOutput`, fallback
    /// `Batch.FileCountExtension` lama).
    pub file_count_ext_out: String,
    /// Kombinasi jenis file yang dihitung saat Hitung = "Semua"
    /// (Settings, DB `Settings.Batch.CountExts`, format "jpg,png";
    /// default ["jpg"]). Dipakai sub-text "2 jpg, 5 png".
    /// Disanitasi `valid_count_exts` saat dimuat.
    pub count_exts: Vec<String>,
    /// Cache hitungan file per folder + permintaan yang berjalan
    /// (PR #9, 30 Nov 2026): `fill_file_counts` membaca dari sini,
    /// tidak pernah jalan di disk. Mutex dalam supaya `src_rows`
    /// (`&self`) bisa meminta hitung tanpa `&mut` — semua akses
    /// BatchState sudah lewat Mutex luar, jadi tidak ada dead-lock
    /// (urutan kunci selalu luar → dalam; worker tidak pernah
    /// menyentuh BatchState).
    pub counts: std::sync::Mutex<CountsState>,
    /// Pengirim permintaan hitung ke worker latar (`main()` yang
    /// mengisi; None = tanpa worker, mis. di tes — baris tetap
    /// -1/pending sampai `apply_count_result` dipanggil manual).
    pub count_tx: Option<std::sync::mpsc::Sender<String>>,
    /// Folder Reguler tersimpan (DB `Batch.FolderReguler`, JSON array).
    pub reguler_dirs: Vec<RegulerDir>,
    pub reguler_active: String,
    /// Working set: sekolah/folder yang sudah dibuka sebagai SOURCE
    /// (HANYA SESI sejak 2 Des 2026 — tidak disimpan ke DB).
    /// Dropdown di atas treeview.
    pub working_set: Vec<WorkingSetEntry>,
    /// Pasangan (path .lnk, path target) shortcut yang terakhir dibaca dari
    /// folder output untuk dropdown Kelola (8 Des 2026). Dipakai untuk
    /// membuang entri lama saat shortcut-nya dihapus.
    pub shortcut_links: Vec<(String, String)>,
    /// Tugas Task Manager (terbaru dulu, maks 8 — lihat `push_task`).
    pub tasks: Vec<BatchTask>,
    /// ID tugas run yang sedang aktif ("" = tidak ada).
    pub current_task_id: String,
}

impl BatchState {
    /// Tambah tugas baru di depan (maks 8, yang lama dibuang).
    pub fn push_task(&mut self, task: BatchTask) {
        self.current_task_id = task.id.clone();
        self.tasks.insert(0, task);
        self.tasks.truncate(8);
    }

    pub fn active_task_mut(&mut self) -> Option<&mut BatchTask> {
        if self.current_task_id.is_empty() {
            return None;
        }
        let id = self.current_task_id.clone();
        self.tasks.iter_mut().find(|t| t.id == id)
    }

    pub fn task_mut(&mut self, id: &str) -> Option<&mut BatchTask> {
        self.tasks.iter_mut().find(|t| t.id == id)
    }
}

impl BatchState {
    /// AddFolders() C#: MENGGANTI seluruh koleksi (bukan append).
    /// Sumber baru juga masuk working set (dropdown treeview).
    /// Nama working set = nama folder (file_name).
    pub fn add_folder(&mut self, source_path: &Path) {
        let name = source_path
            .file_name()
            .map(|n| n.to_string_lossy().into_owned())
            .unwrap_or_else(|| source_path.to_string_lossy().into_owned());
        self.add_folder_named(source_path, &name);
    }

    /// Seperti add_folder, tapi nama working set diberikan eksplisit —
    /// dipakai saat sumbernya hasil resolusi PILIHAN (nama yang tampil
    /// tetap nama sekolah yang dipilih user, bukan "PILIHAN").
    pub fn add_folder_named(&mut self, source_path: &Path, name: &str) {
        let local = PathBuf::from(&self.local_output);
        working_set_add(
            &mut self.working_set,
            name,
            &source_path.to_string_lossy(),
        );
        self.roots = vec![BatchRoot::new(source_path, &local)];
        self.selection.clear();
        // Indikator manifest mencerminkan FILE di disk (28 Nov 2026):
        // dulu selalu false saat sekolah dibuka (ulang) padahal file
        // manifestnya masih ada — kini dibaca dari
        // <oke_base>/_bm_copy_edit/manifest_<hash>.json (cermin
        // manifest_path_for Python). Oke base kosong → false.
        self.has_manifest = manifest_exists(source_path, &self.oke_base.clone());
        // Sumber baru = isi folder belum tentu sama: buang cache
        // hitungan lama supaya angka diminta ulang ke worker.
        self.invalidate_counts();
    }

    /// Terapkan hasil hitung worker latar (PR #9): hanya bila path
    /// masih `pending` — bila cache sudah di-invalidate sesudah
    /// path diminta, hasil basi ini dibuang. Kembalikan true bila
    /// ada yang berubah (UI perlu di-push ulang).
    pub fn apply_count_result(&self, path: &str, counts: FileCounts) -> bool {
        let mut c = self.counts.lock().unwrap();
        if c.pending.remove(path) {
            c.cache.insert(path.to_string(), counts);
            true
        } else {
            false
        }
    }

    /// Sinkronkan dropdown Kelola dengan shortcut `.lnk` di folder output
    /// (permintaan abeng 8 Des 2026): tiap `.lnk` valid yang menunjuk folder
    /// menjadi satu entri dropdown, sehingga user pindah sekolah tanpa
    /// membuka folder manual. Shortcut yang dihapus otomatis hilang dari
    /// dropdown. Mengembalikan true bila daftar berubah (UI perlu push ulang).
    pub fn sync_shortcut_links(&mut self) -> bool {
        let dir = std::path::PathBuf::from(self.local_output.trim());
        // (lnk, nama, target, (detik, nanos)-waktu-dibuat) — waktu
        // dipakai untuk urutan dropdown: abeng 10 Des 2026 minta urutan
        // mengikuti "urutan yang saya buat" (shortcut dibuat berurutan),
        // bukan urutan abjad nama sekolah.
        let mut found: Vec<(String, String, String, (u64, u32))> = Vec::new();
        if !self.local_output.trim().is_empty() {
            if let Ok(rd) = std::fs::read_dir(&dir) {
                for e in rd.flatten() {
                    let p = e.path();
                    let is_lnk = p
                        .extension()
                        .map(|x| x.eq_ignore_ascii_case("lnk"))
                        .unwrap_or(false);
                    if !is_lnk {
                        continue;
                    }
                    let name = p
                        .file_stem()
                        .map(|s| s.to_string_lossy().into_owned())
                        .unwrap_or_default();
                    let Some(target) = crate::platform::resolve_shortcut(&p.to_string_lossy())
                    else {
                        continue;
                    };
                    if !std::path::Path::new(&target).is_dir() {
                        continue;
                    }
                    // Urutan dropdown = waktu .lnk DIBUAT (bukan abjad).
                    // `created()` = creation time NTFS/Windows; fallback
                    // `modified()` bila FS tidak mendukung (Linux/VM).
                    let stamp = std::fs::metadata(&p)
                        .ok()
                        .and_then(|m| m.created().or_else(|_| m.modified()).ok())
                        .and_then(|t| t.duration_since(std::time::UNIX_EPOCH).ok())
                        .map(|d| (d.as_secs(), d.subsec_nanos()))
                        .unwrap_or((0, 0));
                    found.push((p.to_string_lossy().into_owned(), name, target, stamp));
                }
            }
        }
        // Kronologis: yang dibuat lebih dulu di atas, jadi urutannya
        // sama dengan urutan abeng membuat shortcut-nya. Seri →
        // abjad nama supaya deterministik.
        found.sort_by(|a, b| a.3.cmp(&b.3).then_with(|| natural_cmp(&a.1, &b.1)));

        let new_targets: Vec<String> = found.iter().map(|f| f.2.to_ascii_lowercase()).collect();
        let mut changed = false;

        // Buang entri bekerja yang berasal dari shortcut yang sudah tidak ada.
        for (_lnk, target) in self.shortcut_links.clone() {
            if !new_targets.contains(&target.to_ascii_lowercase()) {
                let before = self.working_set.len();
                self.working_set
                    .retain(|e| e.path.to_ascii_lowercase() != target.to_ascii_lowercase());
                if self.working_set.len() != before {
                    changed = true;
                }
            }
        }

        // Tambah / perbarui entri dari shortcut yang ada sekarang.
        for (_lnk, name, target, _mt) in &found {
            let had = self
                .working_set
                .iter()
                .any(|e| e.path.eq_ignore_ascii_case(target));
            working_set_add(&mut self.working_set, name, target);
            if !had {
                changed = true;
            }
        }
        // Kembalikan urutan working set ke urutan `found` (waktu dibuat).
        // Dulu diurutkan abjad nama di sini sehingga urutan di atas hilang.
        // Entri yang tidak berasal dari shortcut ditaruh di akhir.
        let order: Vec<String> = found
            .iter()
            .map(|f| f.2.to_ascii_lowercase())
            .collect();
        self.working_set.sort_by(|a, b| {
            let ia = order.iter().position(|t| *t == a.path.to_ascii_lowercase());
            let ib = order.iter().position(|t| *t == b.path.to_ascii_lowercase());
            match (ia, ib) {
                (Some(x), Some(y)) => x.cmp(&y),
                (Some(_), None) => std::cmp::Ordering::Less,
                (None, Some(_)) => std::cmp::Ordering::Greater,
                (None, None) => natural_cmp(&a.name, &b.name),
            }
        });

        let new_links: Vec<(String, String)> =
            found.into_iter().map(|(lnk, _n, target, _s)| (lnk, target)).collect();
        if new_links != self.shortcut_links {
            self.shortcut_links = new_links;
            changed = true;
        }
        changed
    }

    /// Kosongkan cache + pending hitungan (PR #9): dipanggil saat
    /// isi folder bisa berubah — tambah folder, refresh, selesai
    /// run, kunci/buka kunci. Hitungan diminta ulang di push
    /// berikut (latar, UI tetap responsif).
    pub fn invalidate_counts(&mut self) {
        let mut c = self.counts.lock().unwrap();
        c.cache.clear();
        c.pending.clear();
    }

    pub fn clear(&mut self) {
        self.roots.clear();
        self.selection.clear();
        self.has_manifest = false;
        self.invalidate_counts();
    }

    pub fn is_empty(&self) -> bool {
        self.roots.is_empty()
    }

    /// Path snap.bat sekolah aktif (`<output>/snap.bat`), bila file-nya
    /// ada di disk. snap.bat (SNAP PORTAL) dibuat script tipe saat buat
    /// master — kirim folder output ke OKE BASE. Dipakai tombol KIRIM
    /// di footer tree (abeng 29 Nov 2026, 13:52): tombol hanya aktif
    /// bila file ini ada; handler Rust memverifikasi ulang sebelum
    /// menjalankan (fail safe — file hilang di tengah jalan -> toast).
    pub fn snap_bat_path(&self) -> Option<PathBuf> {
        let p = self.roots.first()?.output_path.join("snap.bat");
        if p.is_file() {
            Some(p)
        } else {
            None
        }
    }

    pub fn src_rows(&self) -> Vec<FlatRow> {
        let sel: HashSet<String> = self.selection.ids.iter().cloned().collect();
        let mut rows = flatten_source(&self.roots, &sel);
        let mut counts = self.counts.lock().unwrap();
        fill_file_counts(
            &mut rows,
            &self.file_count_ext_src,
            &self.count_exts,
            &mut counts,
            self.count_tx.as_ref(),
        );
        rows
    }

    pub fn out_rows(&self) -> Vec<FlatRow> {
        let sel: HashSet<String> = self.selection.ids.iter().cloned().collect();
        let mut rows = flatten_output(&self.roots, &sel);
        let mut counts = self.counts.lock().unwrap();
        fill_file_counts(
            &mut rows,
            &self.file_count_ext_out,
            &self.count_exts,
            &mut counts,
            self.count_tx.as_ref(),
        );
        rows
    }

    /// Nama folder aktif untuk header (1 root → nama folder sumbernya;
    /// >1 → nama root terpilih; kosong → "").
    pub fn header_source_name(&self) -> String {
        if self.roots.len() == 1 {
            let p = &self.roots[0].source_path;
            // Sumber hasil resolusi PILIHAN: header menampilkan nama
            // sekolah (parent), bukan "PILIHAN" — user memilih sekolah,
            // isi tree-nya memang dari folder PILIHAN. Berlaku juga
            // untuk typo ("PILIHIN", "PLIHIN") — abeng 29 Nov 2026.
            if p.file_name()
                .map(|n| is_pilihan_name(&n.to_string_lossy()))
                .unwrap_or(false)
            {
                return p
                    .parent()
                    .and_then(|par| par.file_name())
                    .map(|n| n.to_string_lossy().into_owned())
                    .unwrap_or_default();
            }
            p.file_name()
                .map(|n| n.to_string_lossy().into_owned())
                .unwrap_or_default()
        } else {
            String::new()
        }
    }

    /// Apakah ada output yang pending (folder output belum ada di disk).
    pub fn any_output_pending(&self) -> bool {
        self.roots.iter().any(|r| r.output_root.is_none())
    }
}

// ---------------------------------------------------------------------------
// Unit tests
// ---------------------------------------------------------------------------

#[cfg(test)]
mod tests {
    use super::*;
    use std::fs;

    fn tmpdir(name: &str) -> PathBuf {
        let p = std::env::temp_dir().join(format!("bmachine-batch-test-{}", name));
        let _ = fs::remove_dir_all(&p);
        fs::create_dir_all(&p).unwrap();
        p
    }

    #[test]
    fn natural_sort_orders_numbers_numerically() {
        let mut v = vec!["10RP", "2", "1. PAS FOTO", "02 POSE", "1"];
        v.sort_by(|a, b| natural_cmp(a, b));
        assert_eq!(v, vec!["1", "1. PAS FOTO", "2", "02 POSE", "10RP"]);
    }

    #[test]
    fn month_folder_detection() {
        assert!(is_month_folder("02 AGUSTUS 2025"));
        assert!(is_month_folder("11 November 2026"));
        assert!(!is_month_folder("27_SDN RANCAIYUH I"));
        assert!(!is_month_folder("AGUSTUS 2025"));
        assert!(!is_month_folder("02 AGUSTUS"));
    }

    #[test]
    fn predict_output_with_month_folder() {
        let local = Path::new("/tmp/OUT");
        let src = Path::new("/data/02 AGUSTUS 2025/27_SDN RANCAIYUH I");
        assert_eq!(
            predict_output_path(local, src),
            PathBuf::from("/tmp/OUT/02 AGUSTUS 2025/27_SDN RANCAIYUH I")
        );
        // Subfolder di bawah sekolah ikut relatif.
        let src2 = Path::new("/data/02 AGUSTUS 2025/27_SDN RANCAIYUH I/PILIHAN");
        assert_eq!(
            predict_output_path(local, src2),
            PathBuf::from("/tmp/OUT/02 AGUSTUS 2025/27_SDN RANCAIYUH I")
        );
        // Struktur nyata #GAWENA: bulan / kota / sekolah.
        let src3 = Path::new("/data/05 NOVEMBER 2026/BANDUNG (RUDI)/22. RA RAUDHOH");
        assert_eq!(
            predict_output_path(local, src3),
            PathBuf::from("/tmp/OUT/05 NOVEMBER 2026/BANDUNG (RUDI)/22. RA RAUDHOH")
        );
    }

    #[test]
    fn predict_output_pilihan_maps_to_parent() {
        let local = Path::new("/tmp/OUT");
        let src = Path::new("/data/11 NOVEMBER 2026/28_SDN BANTAR KAMBING 03/PILIHAN");
        assert_eq!(
            predict_output_path(local, src),
            PathBuf::from("/tmp/OUT/11 NOVEMBER 2026/28_SDN BANTAR KAMBING 03")
        );
        // Typo pick_root (abeng 29 Nov 2026) ikut dipetakan ke parent.
        for typo in ["PILIHIN", "PLIHIN", "Pilihan"] {
            let src = Path::new("/data/11 NOVEMBER 2026/28_SDN BANTAR KAMBING 03").join(typo);
            assert_eq!(
                predict_output_path(local, &src),
                PathBuf::from("/tmp/OUT/11 NOVEMBER 2026/28_SDN BANTAR KAMBING 03"),
                "typo {typo} harus dipetakan ke folder sekolah"
            );
        }
    }

    #[test]
    fn predict_output_fallback_is_folder_name() {
        let local = Path::new("/tmp/OUT");
        let src = Path::new("/data/random/27_SDN RANCAIYUH I");
        assert_eq!(
            predict_output_path(local, src),
            PathBuf::from("/tmp/OUT/27_SDN RANCAIYUH I")
        );
    }

    #[test]
    fn scan_hides_lnk_and_desktop_ini() {
        let d = tmpdir("scan");
        fs::create_dir(d.join("1. PAS FOTO")).unwrap();
        fs::write(d.join("desktop.ini"), b"x").unwrap();
        fs::write(d.join("jalan pintas.lnk"), b"x").unwrap();
        fs::write(d.join("foto_001.jpg"), b"x").unwrap();
        let kids = scan_children(&d);
        let names: Vec<&str> = kids.iter().map(|k| k.name.as_str()).collect();
        assert_eq!(names, vec!["1. PAS FOTO", "foto_001.jpg"]);
    }

    #[test]
    fn selection_plain_ctrl_shift() {
        let rows: Vec<FlatRow> = ["a", "b", "c", "d", "e"]
            .iter()
            .map(|n| FlatRow {
                id: n.to_string(),
                name: n.to_string(),
                path: n.to_string(),
                depth: 0,
                is_dir: true,
                expanded: false,
                has_kids: false,
                selected: false,
                is_root: false,
                file_count: -1,
                count_text: String::new(),
                locked: false,
            })
            .collect();
        let mut s = BatchSelection::default();
        s.click(BatchPanel::Source, &rows, "b", false, false);
        assert_eq!(s.ids, vec!["b"]);
        // Ctrl toggle tambah.
        s.click(BatchPanel::Source, &rows, "d", false, true);
        assert_eq!(s.ids, vec!["b", "d"]);
        // Ctrl toggle lepas.
        s.click(BatchPanel::Source, &rows, "b", false, true);
        assert_eq!(s.ids, vec!["d"]);
        // Shift range dari anchor (b, item terakhir diklik) ke e → b,c,d,e.
        s.click(BatchPanel::Source, &rows, "e", true, false);
        assert_eq!(s.ids, vec!["b", "c", "d", "e"]);
        // Save/restore klik kanan.
        s.save();
        s.ids = vec!["e".to_string()];
        s.restore();
        assert_eq!(s.ids, vec!["b", "c", "d", "e"]);
    }

    #[test]
    fn replace_pairs_longest_prefix_wins() {
        let d = tmpdir("replace");
        // Root luar + root bersarang di dalamnya.
        let outer = d.join("27_SDN RANCAIYUH I");
        let inner = outer.join("1. PAS FOTO");
        fs::create_dir_all(&inner).unwrap();
        fs::create_dir(inner.join("SUB")).unwrap();
        let local = d.join("OUT");
        let mut st = BatchState::default();
        st.local_output = local.to_string_lossy().into_owned();
        // Dua root: luar (source=outer) + bersarang (source=inner).
        st.roots = vec![
            BatchRoot::new(&outer, &local),
            BatchRoot::new(&inner, &local),
        ];
        // Expand root luar supaya node SUB terlihat oleh find_node
        // (find_node jalan di children yang sudah dimuat).
        st.roots[0].source_root.load_children();
        st.roots[1].source_root.load_children();
        let sub_id = inner.join("SUB").to_string_lossy().into_owned();
        let pairs = resolve_replace_pairs(&st.roots, BatchPanel::Source, &[sub_id]);
        assert_eq!(pairs.len(), 1);
        // Prefix terpanjang = inner → output = OUT/1. PAS FOTO/SUB.
        assert_eq!(pairs[0].0, local.join("1. PAS FOTO").join("SUB"));
        assert_eq!(pairs[0].1, inner.join("SUB"));
    }

    #[test]
    fn flatten_single_root_hides_root_row() {
        let d = tmpdir("flat");
        fs::create_dir(d.join("1. PAS FOTO")).unwrap();
        fs::create_dir(d.join("2. WISUDA")).unwrap();
        let local = d.join("OUT");
        let mut st = BatchState::default();
        st.local_output = local.to_string_lossy().into_owned();
        st.add_folder(&d);
        let rows = st.src_rows();
        let names: Vec<&str> = rows.iter().map(|r| r.name.as_str()).collect();
        assert_eq!(names, vec!["1. PAS FOTO", "2. WISUDA"]);
        assert!(rows.iter().all(|r| !r.is_root && r.depth == 0));
    }

    #[test]
    fn output_pending_until_folder_exists() {
        let d = tmpdir("pending");
        fs::create_dir(d.join("1. PAS FOTO")).unwrap();
        let local = d.join("OUT");
        let mut st = BatchState::default();
        st.local_output = local.to_string_lossy().into_owned();
        st.add_folder(&d);
        assert!(st.any_output_pending());
        assert!(st.out_rows().is_empty());
        // Script membuat folder output → refresh → tidak pending.
        fs::create_dir_all(local.join(d.file_name().unwrap())).unwrap();
        let changed = st.roots[0].refresh_output();
        assert!(changed);
        assert!(!st.any_output_pending());
    }

    #[test]
    fn double_click_detection() {
        use std::time::{Duration, Instant};
        let mut last = None;
        let t0 = Instant::now();
        assert!(!is_double_click(&mut last, "SOURCE", "a", t0));
        assert!(is_double_click(&mut last, "SOURCE", "a", t0 + Duration::from_millis(100)));
        // Setelah double-click, klik berikutnya = single baru.
        assert!(!is_double_click(&mut last, "SOURCE", "a", t0 + Duration::from_millis(200)));
        // Lewat 450ms dari klik terakhir = bukan double-click.
        assert!(!is_double_click(&mut last, "SOURCE", "a", t0 + Duration::from_millis(700)));
        assert!(is_double_click(&mut last, "SOURCE", "a", t0 + Duration::from_millis(800)));
        // Id/panel berbeda = bukan double-click.
        assert!(!is_double_click(&mut last, "SOURCE", "b", t0 + Duration::from_millis(900)));
        assert!(!is_double_click(&mut last, "OUTPUT", "b", t0 + Duration::from_millis(950)));
    }

    #[test]
    fn toggle_expand_lazy_loads_children() {
        let d = tmpdir("toggle");
        let sub = d.join("1. PAS FOTO");
        fs::create_dir(&sub).unwrap();
        fs::write(sub.join("foto_001.jpg"), b"x").unwrap();
        let local = d.join("OUT");
        let mut st = BatchState::default();
        st.local_output = local.to_string_lossy().into_owned();
        st.add_folder(&d);
        let id = sub.to_string_lossy().into_owned();
        // Belum expand → anak tidak tampil.
        assert!(!st.src_rows().iter().any(|r| r.name == "foto_001.jpg"));
        assert!(toggle_expand(&mut st.roots, BatchPanel::Source, &id));
        let rows = st.src_rows();
        assert!(rows.iter().any(|r| r.name == "foto_001.jpg" && r.depth == 1));
        assert!(toggle_expand(&mut st.roots, BatchPanel::Source, &id));
        assert!(!st.src_rows().iter().any(|r| r.name == "foto_001.jpg"));
    }

    #[test]
    fn remove_from_tree_reloads_parent() {
        let d = tmpdir("remove");
        let sub = d.join("1. PAS FOTO");
        fs::create_dir(&sub).unwrap();
        let local = d.join("OUT");
        let mut st = BatchState::default();
        st.local_output = local.to_string_lossy().into_owned();
        st.add_folder(&d);
        assert_eq!(st.src_rows().len(), 1);
        fs::remove_dir(&sub).unwrap();
        remove_from_tree(&mut st.roots, BatchPanel::Source, &sub);
        // Root yang jadi kosong tetap tampil sebagai satu baris
        // (fix folder kosong 28 Nov 2026) — bukan tree kosong.
        let rows = st.src_rows();
        assert_eq!(rows.len(), 1);
        assert_eq!(
            rows[0].name,
            d.file_name().unwrap().to_string_lossy().into_owned()
        );
    }

    #[test]
    fn rescan_all_keeps_loaded_grandchildren_and_selection_resolvable() {
        let d = tmpdir("rescan-keep");
        let month = d.join("07 Juli 2026");
        let sub = month.join("1. PAS FOTO");
        let school = sub.join("SDN X");
        fs::create_dir_all(&school).unwrap();
        let local = d.join("OUT");
        let out_school = local.join("07 Juli 2026").join("1. PAS FOTO").join("SDN X");
        fs::create_dir_all(&out_school).unwrap();
        let mut st = BatchState::default();
        st.local_output = local.to_string_lossy().into_owned();
        st.add_folder(&month);
        // Expand + seleksi cucu, lalu Refresh: pasangan cucu harus
        // tetap bisa di-resolve (regresi: rescan dulu membuang cucu).
        let sub_id = sub.to_string_lossy().into_owned();
        assert!(toggle_expand(&mut st.roots, BatchPanel::Source, &sub_id));
        let school_id = school.to_string_lossy().into_owned();
        let visible = st.src_rows();
        st.selection.click(BatchPanel::Source, &visible, &sub_id, false, false);
        st.selection.click(BatchPanel::Source, &visible, &school_id, false, true);
        assert_eq!(st.selection.ids.len(), 2);
        rescan_all(&mut st.roots);
        assert!(st.src_rows().iter().any(|r| r.id == school_id));
        let pairs = resolve_replace_pairs(&st.roots, BatchPanel::Source, &st.selection.ids);
        assert_eq!(pairs.len(), 2, "pasangan cucu hilang setelah rescan: {:?}", pairs);
    }

    #[test]
    fn reguler_scan_months_and_marketing() {
        let d = tmpdir("reguler");
        let m = d.join("02 AGUSTUS 2025");
        let s = m.join("27_SDN RANCAIYUH I");
        fs::create_dir_all(&s).unwrap();
        fs::write(s.join("NOTE.txt"), "MARKETING: AMEL\nlain-lain\n").unwrap();
        fs::create_dir(m.join("28_SDN BANTAR KAMBING 03")).unwrap();
        fs::create_dir(d.join("bukan bulan")).unwrap();
        let rows = scan_reguler(&d, &[]);
        assert_eq!(rows.len(), 2);
        assert_eq!(rows[0].bulan, "02 AGUSTUS 2025");
        assert_eq!(rows[0].sekolah, "27_SDN RANCAIYUH I");
        assert_eq!(rows[0].marketing, "AMEL");
        assert_eq!(rows[1].marketing, "");
    }

    #[test]
    fn reguler_scan_root_marketing_from_folder() {
        // Aturan abeng 30 Nov 2026: root → Bulan → Marketing →
        // Sekolah (punya PILIHAN); kolom MARKETING dari nama folder
        // Marketing bila NOTE.txt tidak menyebut marketing.
        let d = tmpdir("reguler-root-marketing");
        // Bulan 1: dua marketing, masing-masing satu sekolah.
        let s1 = d.join("01 JULI 2026").join("ANDI").join("001 TK MELATI");
        fs::create_dir_all(s1.join("PILIHAN")).unwrap();
        fs::create_dir(s1.join("DOC")).unwrap();
        fs::write(s1.join("PILIHAN").join("foto_001.jpg"), b"x").unwrap();
        let s2 = d.join("01 JULI 2026").join("BUDI").join("002 TK DAHLIA");
        fs::create_dir_all(s2.join("PILIHAN")).unwrap();
        // Bulan 2: marketing CICI, tapi NOTE menyebut DEDI → NOTE
        // menang (eksplisit > nama folder).
        let s3 = d.join("02 AGUSTUS 2026").join("CICI").join("003 TK KENANGA");
        fs::create_dir_all(s3.join("PILIHAN")).unwrap();
        fs::write(s3.join("NOTE.txt"), "MARKETING: DEDI\n").unwrap();
        // Sekolah langsung di bawah bulan (tanpa marketing) + NOTE.
        let s4 = d.join("02 AGUSTUS 2026").join("004 TK LANGSUNG");
        fs::create_dir_all(s4.join("PILIHAN")).unwrap();
        fs::write(s4.join("NOTE.txt"), "MARKETING: LANGSUNG\n").unwrap();
        // Bukan bulan (pola tidak cocok) → TIDAK ikut di-scan,
        // walau isinya sekolah (cerminan "#BACKUP EDITING" di root
        // asli abeng).
        let bak = d.join("#BACKUP EDITING 2026-2027").join("999 TK LAMA");
        fs::create_dir_all(bak.join("PILIHAN")).unwrap();

        assert!(is_reguler_root(&d));
        assert!(!is_reguler_root(&s1));
        assert!(!is_reguler_root(&d.join("tidak-ada")));

        let rows = scan_reguler(&d, &[]);
        assert_eq!(rows.len(), 4);
        let by_name = |n: &str| rows.iter().find(|r| r.sekolah == n).unwrap();
        assert_eq!(by_name("001 TK MELATI").bulan, "01 JULI 2026");
        assert_eq!(by_name("001 TK MELATI").marketing, "ANDI");
        assert_eq!(by_name("002 TK DAHLIA").marketing, "BUDI");
        assert_eq!(by_name("003 TK KENANGA").marketing, "DEDI");
        assert_eq!(by_name("004 TK LANGSUNG").marketing, "LANGSUNG");
        assert!(!rows.iter().any(|r| r.sekolah == "999 TK LAMA"));
        assert_eq!(
            reguler_months(&rows),
            vec!["01 JULI 2026".to_string(), "02 AGUSTUS 2026".to_string()]
        );
        // Filter bulan dari root ini (= isi dropdown Bulan).
        assert_eq!(filter_reguler_rows(&rows, "", "02 AGUSTUS 2026").len(), 2);
        assert_eq!(filter_reguler_rows(&rows, "", "01 JULI 2026").len(), 2);
        assert_eq!(filter_reguler_rows(&rows, "kenanga", "").len(), 1);
    }

    #[test]
    fn empty_source_folder_still_shows_its_root_row() {
        // Temuan verifikasi Dex 28 Nov 2026: folder kosong → src-rows
        // kosong → drop zone muncul lagi. Root-nya sendiri harus tampil.
        let d = tmpdir("empty-src");
        let local = d.join("OUT");
        let mut st = BatchState::default();
        st.local_output = local.to_string_lossy().into_owned();
        st.add_folder(&d);
        let rows = st.src_rows();
        assert_eq!(rows.len(), 1);
        assert_eq!(rows[0].name, "bmachine-batch-test-empty-src");
        assert!(rows[0].is_dir);
    }

    #[test]
    fn nonempty_source_folder_keeps_old_flattening() {
        let d = tmpdir("nonempty-src");
        fs::create_dir(d.join("1. PAS FOTO")).unwrap();
        let local = d.join("OUT");
        let mut st = BatchState::default();
        st.local_output = local.to_string_lossy().into_owned();
        st.add_folder(&d);
        let rows = st.src_rows();
        assert_eq!(rows.len(), 1);
        assert_eq!(rows[0].name, "1. PAS FOTO");
        assert!(!rows[0].is_root);
    }

    #[test]
    fn reguler_status_and_filter() {
        let d = tmpdir("reguler-status");
        let missing = RegulerDir::new("/tmp/tidak-ada-pasti-xyz-123");
        assert_eq!(reguler_status(&missing, false), RegulerStatus::Missing);
        let empty = RegulerDir::new(d.to_str().unwrap());
        assert_eq!(reguler_status(&empty, false), RegulerStatus::Empty);
        let m = d.join("07 Juli 2026");
        fs::create_dir_all(m.join("27_SDN RANCAIYUH I")).unwrap();
        assert_eq!(reguler_status(&empty, false), RegulerStatus::Ready);
        assert_eq!(reguler_status(&empty, true), RegulerStatus::InUse);
        let mut locked = RegulerDir::new(d.to_str().unwrap());
        locked.locked = true;
        assert_eq!(reguler_status(&locked, false), RegulerStatus::Locked);
        // JSON lama (array string) tetap bisa dibaca → migrasi.
        let old: Vec<RegulerDir> =
            serde_json::from_str::<Vec<String>>("[\"/tmp/a\", \"/tmp/b\"]")
                .unwrap()
                .into_iter()
                .map(|p| RegulerDir::new(&p))
                .collect();
        assert_eq!(old.len(), 2);
        assert!(!old[0].locked);
        // Filter: cari sekolah + bulan.
        let rows = scan_reguler(&d, &[]);
        assert_eq!(rows.len(), 1);
        assert_eq!(filter_reguler_rows(&rows, "rancaiyuh", "").len(), 1);
        assert_eq!(filter_reguler_rows(&rows, "bantar", "").len(), 0);
        assert_eq!(filter_reguler_rows(&rows, "", "07 Juli 2026").len(), 1);
        assert_eq!(filter_reguler_rows(&rows, "", "02 AGUSTUS 2025").len(), 0);
        assert_eq!(reguler_months(&rows), vec!["07 Juli 2026".to_string()]);
    }

    #[test]
    fn scan_reguler_nested_category_and_flat() {
        let d = tmpdir("reguler-scan-nested");
        // Layout bersarang (asli DMA): bulan → kategori → sekolah.
        let school_a = d
            .join("07 Juli 2026")
            .join("1. PAS FOTO")
            .join("SDN Kedung Waringin 3");
        fs::create_dir_all(&school_a).unwrap();
        fs::write(school_a.join("foto_001.jpg"), b"x").unwrap();
        fs::write(school_a.join("NOTE.txt"), "MARKETING: Nunuy\n").unwrap();
        let school_b = d
            .join("07 Juli 2026")
            .join("2. PROFESI")
            .join("SDN Bantar Kambing 03");
        fs::create_dir_all(&school_b).unwrap();
        fs::write(school_b.join("profesi_001.jpg"), b"x").unwrap();
        // Layout datar: bulan → sekolah langsung.
        let school_c = d.join("08 Agustus 2026").join("SDN Langsung");
        fs::create_dir_all(&school_c).unwrap();
        fs::write(school_c.join("foto.jpg"), b"x").unwrap();
        let rows = scan_reguler(&d, &[]);
        assert_eq!(rows.len(), 3);
        let names: Vec<&str> = rows.iter().map(|r| r.sekolah.as_str()).collect();
        assert!(names.contains(&"SDN Kedung Waringin 3"));
        assert!(names.contains(&"SDN Bantar Kambing 03"));
        assert!(names.contains(&"SDN Langsung"));
        // Kategori ("1. PAS FOTO") TIDAK boleh muncul sebagai sekolah.
        assert!(!names.iter().any(|n| n.contains("PAS FOTO")));
        let a = rows.iter().find(|r| r.sekolah == "SDN Kedung Waringin 3").unwrap();
        assert_eq!(a.bulan, "07 Juli 2026");
        assert_eq!(a.marketing, "Nunuy");
        let b = rows.iter().find(|r| r.sekolah == "SDN Bantar Kambing 03").unwrap();
        // Tanpa NOTE, marketing = nama folder perantara (1 Des 2026 —
        // di struktur abeng folder itu NAMA MARKETING; di layout lama
        // ini kategori bernomor, tapi namanya tetap lebih berguna
        // daripada kosong).
        assert_eq!(b.marketing, "2. PROFESI");
        assert_eq!(reguler_months(&rows).len(), 2);
    }

    #[test]
    fn reguler_rows_enriched_mc_scan() {
        // Pengayaan ala Master Creator saat scan: nomor, jenis, kode
        // NOTE, PSD master paling cocok.
        let d = tmpdir("reguler-mc-enrich");
        let m = d.join("05 November 2026");
        // Sekolah bernomor + jenis WISUDA + NOTE berisi TIPE.
        let wis = m.join("2. WISUDA SDN X");
        fs::create_dir_all(&wis).unwrap();
        fs::write(wis.join("foto.jpg"), b"x").unwrap();
        fs::write(wis.join("NOTE.txt"), "TIPE 12\nMARKETING: AMEL\n").unwrap();
        // Sekolah underscore (gaya nyata abeng): nomor 26 (underscore =
        // pemisah, abeng 29 Nov 2026), kind UNKNOWN, PSD cocok nomor 26.
        let sus = m.join("26_TK PUTRA AMANAH (SUSULAN)");
        fs::create_dir_all(sus.join("DOC")).unwrap();
        fs::write(sus.join("DOC").join("a.jpg"), b"x").unwrap();
        // Lib master: PSD WISUDA-002 di subfolder.
        let lib = d.join("MASTERLIB");
        fs::create_dir_all(lib.join("WISUDA")).unwrap();
        fs::write(lib.join("WISUDA").join("WISUDA-002.psd"), b"x").unwrap();
        fs::write(lib.join("WISUDA").join("WISUDA-026.psd"), b"x").unwrap();
        let rows = scan_reguler(&d, &[lib.clone()]);
        assert_eq!(rows.len(), 2);
        let w = rows.iter().find(|r| r.sekolah == "2. WISUDA SDN X").unwrap();
        assert_eq!(w.number, Some(2));
        assert_eq!(w.kind, "WISUDA");
        assert_eq!(w.note_codes, "TIPE 12");
        assert_eq!(w.marketing, "AMEL");
        assert!(
            w.best_psd.ends_with("WISUDA-002.psd"),
            "best_psd={}",
            w.best_psd
        );
        let s = rows.iter().find(|r| r.sekolah == "26_TK PUTRA AMANAH (SUSULAN)").unwrap();
        assert_eq!(s.number, Some(26));
        assert_eq!(s.kind, "UNKNOWN");
        assert_eq!(s.note_codes, "");
        assert!(
            s.best_psd.ends_with("WISUDA-026.psd"),
            "best_psd={}",
            s.best_psd
        );
        // Tanpa lib master → best_psd selalu kosong.
        let rows2 = scan_reguler(&d, &[]);
        let w2 = rows2.iter().find(|r| r.sekolah == "2. WISUDA SDN X").unwrap();
        assert_eq!(w2.best_psd, "");
        assert_eq!(w2.number, Some(2));
        assert_eq!(w2.kind, "WISUDA");
        // Filter ikut mencocokkan jenis + kode NOTE.
        assert_eq!(filter_reguler_rows(&rows, "wisuda", "").len(), 1);
        assert_eq!(filter_reguler_rows(&rows, "tipe 12", "").len(), 1);
    }

    #[test]
    fn reguler_cache_diff_and_merge_only_touched_month() {
        let root = tmpdir("cache-diff");
        let m1 = root.join("02 AGUSTUS 2026");
        let m2 = root.join("03 SEPTEMBER 2026");
        fs::create_dir_all(m1.join("SDN-A")).unwrap();
        fs::create_dir_all(m2.join("SDN-B")).unwrap();
        fs::write(m1.join("SDN-A").join("foto.jpg"), b"x").unwrap();
        fs::write(m2.join("SDN-B").join("foto.jpg"), b"x").unwrap();
        let rows = scan_reguler(&root, &[]);
        assert_eq!(rows.len(), 2);
        let fps = reguler_month_fingerprints(&root);
        assert_eq!(fps.len(), 2);
        let cache = RegulerCache {
            dir: root.to_string_lossy().into_owned(),
            scanned_at: now_unix(),
            months: fps.clone(),
            rows: rows.clone(),
            counts_v: 1,
        };
        // Tanpa perubahan -> tidak ada bulan yang dipindai ulang.
        let (changed, removed) = reguler_cache_diff(&cache, &fps);
        assert!(changed.is_empty() && removed.is_empty());
        // Tambah sekolah di bulan 2 saja -> hanya bulan 2 berubah.
        fs::create_dir_all(m2.join("SDN-C")).unwrap();
        fs::write(m2.join("SDN-C").join("foto.jpg"), b"x").unwrap();
        // Sentuh mtime folder bulan 2 (buat dir baru mengubah mtime
        // parent di Linux; pastikan dengan set mtime bila perlu).
        let fps2 = reguler_month_fingerprints(&root);
        let (changed2, removed2) = reguler_cache_diff(&cache, &fps2);
        assert_eq!(changed2, vec!["03 SEPTEMBER 2026".to_string()]);
        assert!(removed2.is_empty());
        // Merge: baris bulan 1 dipertahankan, bulan 2 diganti hasil baru.
        let fresh = scan_reguler_month(&root, "03 SEPTEMBER 2026", &m2, &[]);
        assert_eq!(fresh.len(), 2);
        let merged = reguler_merge_rows(&rows, &changed2, &removed2, fresh);
        assert_eq!(merged.len(), 3);
        assert_eq!(merged[0].sekolah, "SDN-A");
        assert_eq!(merged[1].sekolah, "SDN-B");
        assert_eq!(merged[2].sekolah, "SDN-C");
        // Hapus bulan 1 -> terdeteksi sebagai removed. Cache di sini
        // = keadaan setelah merge (fps2 + merged), bukan cache awal.
        let cache2 = RegulerCache {
            dir: root.to_string_lossy().into_owned(),
            scanned_at: now_unix(),
            months: fps2.clone(),
            rows: merged.clone(),
            counts_v: 1,
        };
        fs::remove_dir_all(&m1).unwrap();
        let fps3 = reguler_month_fingerprints(&root);
        let (changed3, removed3) = reguler_cache_diff(&cache2, &fps3);
        assert_eq!(removed3, vec!["02 AGUSTUS 2026".to_string()]);
        assert!(changed3.is_empty());
        let merged3 = reguler_merge_rows(&merged, &changed3, &removed3, Vec::new());
        assert_eq!(merged3.len(), 2);
        assert_eq!(merged3[0].sekolah, "SDN-B");
        assert_eq!(merged3[1].sekolah, "SDN-C");
    }

    #[test]
    fn resolve_pilihan_dir_follows_bytecode_order() {
        let root = tmpdir("pilihan");
        // 1. Bukan dir -> None.
        let notdir = root.join("bukan-dir.txt");
        fs::write(&notdir, b"x").unwrap();
        assert!(resolve_pilihan_dir(&notdir).is_none());
        assert!(resolve_pilihan_dir(&root.join("tidak-ada")).is_none());
        // 2. Folder itu sendiri sudah PILIHAN -> kembalikan apa adanya.
        let p = root.join("PILIHAN");
        fs::create_dir_all(&p).unwrap();
        assert_eq!(resolve_pilihan_dir(&p).unwrap(), p);
        // 3. Subfolder persis "PILIHAN".
        let school = root.join("SDN-A");
        fs::create_dir_all(&school).unwrap();
        assert!(resolve_pilihan_dir(&school).is_none());
        let cand = school.join("PILIHAN");
        fs::create_dir_all(&cand).unwrap();
        assert_eq!(resolve_pilihan_dir(&school).unwrap(), cand);
        // 4. Varian huruf ("Pilihan") diterima bila yang persis tak ada.
        let school2 = root.join("SDN-B");
        let v = school2.join("Pilihan");
        fs::create_dir_all(&v).unwrap();
        assert_eq!(resolve_pilihan_dir(&school2).unwrap(), v);
        // Tanpa PILIHAN tapi ada subfolder lain -> tetap None.
        let school3 = root.join("SDN-C");
        fs::create_dir_all(school3.join("LAIN")).unwrap();
        assert!(resolve_pilihan_dir(&school3).is_none());
    }

    #[test]
    fn resolve_pilihan_dir_accepts_pilihan_typos() {
        // Abeng 29 Nov 2026 (WAJIB): folder pick_root sering typo —
        // "PILIHIN", "PLIHIN", dst. — resolve harus robust (fuzzy).
        assert!(is_pilihan_name("PILIHAN"));
        assert!(is_pilihan_name("Pilihan"));
        assert!(is_pilihan_name("pilihan"));
        assert!(is_pilihan_name("PILIHIN"));
        assert!(is_pilihan_name("PLIHIN"));
        assert!(is_pilihan_name("PILIH"));
        assert!(is_pilihan_name("PILIHAN2"));
        assert!(is_pilihan_name("PILHAN"));
        assert!(!is_pilihan_name("DOC"));
        assert!(!is_pilihan_name("MENTAHAN"));
        assert!(!is_pilihan_name("PILOT"));
        assert!(!is_pilihan_name("PILIHAN SEKOLAH"));
        assert!(!is_pilihan_name(""));

        let root = tmpdir("pilihan-typo");
        // Typo sebagai subfolder.
        let s1 = root.join("SDN-T1");
        fs::create_dir_all(s1.join("PILIHIN")).unwrap();
        assert_eq!(resolve_pilihan_dir(&s1).unwrap(), s1.join("PILIHIN"));
        let s2 = root.join("SDN-T2");
        fs::create_dir_all(s2.join("PLIHIN")).unwrap();
        assert_eq!(resolve_pilihan_dir(&s2).unwrap(), s2.join("PLIHIN"));
        // Folder itu sendiri typo -> kembalikan apa adanya.
        let s3 = root.join("PILIHIN");
        fs::create_dir_all(&s3).unwrap();
        assert_eq!(resolve_pilihan_dir(&s3).unwrap(), s3);
        // Exact menang atas typo bila keduanya ada.
        let s4 = root.join("SDN-T4");
        fs::create_dir_all(s4.join("PILIHIN")).unwrap();
        fs::create_dir_all(s4.join("PILIHAN")).unwrap();
        assert_eq!(resolve_pilihan_dir(&s4).unwrap(), s4.join("PILIHAN"));
        // Bukan varian PILIHAN -> tetap None.
        let s5 = root.join("SDN-T5");
        fs::create_dir_all(s5.join("PILOT")).unwrap();
        assert!(resolve_pilihan_dir(&s5).is_none());
    }

    #[test]
    fn header_source_name_shows_school_for_pilihan_source() {
        let mut st = BatchState::default();
        st.local_output = "/tmp/out".to_string();
        st.add_folder(Path::new("/data/28 NOVEMBER 2026/SDN-A/PILIHAN"));
        assert_eq!(st.header_source_name(), "SDN-A");
        st.add_folder(Path::new("/data/28 NOVEMBER 2026/SDN-B"));
        assert_eq!(st.header_source_name(), "SDN-B");
        // Typo PILIHIN tetap tampil nama sekolah (abeng 29 Nov 2026).
        st.add_folder(Path::new("/data/28 NOVEMBER 2026/SDN-C/PILIHIN"));
        assert_eq!(st.header_source_name(), "SDN-C");
    }

    #[test]
    fn working_set_add_prepends_dedups_and_caps() {
        let mut set = Vec::new();
        working_set_add(&mut set, "SDN-A", "/x/SDN-A");
        working_set_add(&mut set, "SDN-B", "/x/SDN-B");
        assert_eq!(set.len(), 2);
        assert_eq!(set[0].name, "SDN-B");
        // Buka lagi SDN-A (path sama, huruf beda) -> naik ke depan, tetap 2.
        working_set_add(&mut set, "SDN-A", "/X/sdn-a");
        assert_eq!(set.len(), 2);
        assert_eq!(set[0].name, "SDN-A");
        assert_eq!(set[0].path, "/X/sdn-a");
        for i in 0..25 {
            working_set_add(&mut set, &format!("S{}", i), &format!("/x/S{}", i));
        }
        assert_eq!(set.len(), WORKING_SET_MAX);
        assert_eq!(set[0].name, "S24");
    }

    #[test]
    fn task_phase_progress_and_lines() {
        let mut t = BatchTask::new("t1", "buat_master.py — 07 Juli 2026", &["07 Juli 2026", "08 Juli 2026"]);
        assert_eq!(t.progress, 0);
        t.set_phase_by_root("/x/07 Juli 2026", PhaseState::Done);
        assert_eq!(t.progress, 50);
        assert_eq!(t.state_key(), "queued");
        for i in 0..45 {
            t.append_line(&format!("baris {}", i));
        }
        assert_eq!(t.lines.len(), 40);
        assert_eq!(t.lines[0], "baris 5");
        t.followups.push("BUAT MASTER (duplikat)".to_string());
        assert_eq!(t.followups.len(), 1);
    }

    #[test]
    fn set_phase_by_root_pilihan_src_never_loses_rootdone() {
        // Regresi 29 Nov 2026 (verifikasi GUI batch3-28): otomasi 3
        // sekolah, src root 1 & 3 = subfolder PILIHAN (resolve_pilihan_dir)
        // sehingga file_name "PILIHAN" tidak cocok label sekolah; tugas
        // tampil "Selesai" tapi fase ke-3 tetap ○ Pending karena tidak
        // ada fase Running saat RootDone ke-3 tiba.
        let labels = [
            "1. PAS FOTO SDN Y",
            "2. WISUDA SDN X",
            "26_TK PUTRA AMANAH (SUSULAN)",
        ];
        let mut t = BatchTask::new("t2", "Otomasi — 3 sekolah", &labels);
        t.phases[0].state = PhaseState::Running;
        // Root 1: src PILIHAN -> fallback fase Running (0) -> Done;
        // fase berikut (1) maju jadi Running.
        t.set_phase_by_root(
            "/x/05 November 2026/1. PAS FOTO SDN Y/PILIHAN",
            PhaseState::Done,
        );
        assert_eq!(t.phases[0].state, PhaseState::Done);
        assert_eq!(t.phases[1].state, PhaseState::Running);
        // Root 2: tanpa PILIHAN -> cocok label -> Done; fase 2 Running.
        t.set_phase_by_root("/x/05 November 2026/2. WISUDA SDN X", PhaseState::Done);
        assert_eq!(t.phases[1].state, PhaseState::Done);
        assert_eq!(t.phases[2].state, PhaseState::Running);
        // Root 3: src PILIHAN lagi -> fallback Running (2) -> Done.
        t.set_phase_by_root(
            "/x/05 November 2026/26_TK PUTRA AMANAH (SUSULAN)/PILIHAN",
            PhaseState::Done,
        );
        assert_eq!(t.phases[2].state, PhaseState::Done);
        assert_eq!(t.progress, 100);
        // Kasus tanpa fase Running sama sekali: fallback ke Pending
        // pertama (urutan jalan berurutan).
        let mut u = BatchTask::new("t3", "Otomasi — 2 sekolah", &["A", "B"]);
        u.set_phase_by_root("/x/A/PILIHAN", PhaseState::Done);
        assert_eq!(u.phases[0].state, PhaseState::Done);
        assert_eq!(u.phases[1].state, PhaseState::Running);
    }

    #[test]
    fn sha1_hex_matches_known_vectors() {
        // Vektor FIPS 180-1 (dicocokkan ke Python hashlib.sha1).
        assert_eq!(sha1_hex(b""), "da39a3ee5e6b4b0d3255bfef95601890afd80709");
        assert_eq!(sha1_hex(b"abc"), "a9993e364706816aba3e25717850c26c9cd0d89d");
        assert_eq!(
            sha1_hex(b"/tmp/batchfix-fixture/reguler/28 November 2026/SDN-A/PILIHAN"),
            "b781a54fa4a9feb9c52f06c8d7414ae1a3277067"
        );
    }

    #[test]
    fn manifest_path_for_matches_python() {
        // Hash dihitung Python hashlib untuk path persis ini (POSIX)
        // dan normcase Windows (huruf kecil + '\') untuk jalur Windows.
        let p = manifest_path_for(
            Path::new("/tmp/bmachine-batch-test-manifest/SDN-A/PILIHAN"),
            "/tmp/bmachine-batch-test-manifest/oke",
        )
        .unwrap();
        #[cfg(windows)]
        assert_eq!(
            p,
            PathBuf::from("/tmp/bmachine-batch-test-manifest/oke/_bm_copy_edit/manifest_447f656a9fea.json")
        );
        #[cfg(not(windows))]
        assert_eq!(
            p,
            PathBuf::from("/tmp/bmachine-batch-test-manifest/oke/_bm_copy_edit/manifest_e93cd222a464.json")
        );
        assert!(manifest_path_for(Path::new("/x/PILIHAN"), "").is_none());
        assert!(manifest_path_for(Path::new("/x/PILIHAN"), "   ").is_none());
    }

    #[test]
    fn manifest_exists_reads_file_on_disk() {
        let d = tmpdir("manifest");
        let pilihan = d.join("SDN-A").join("PILIHAN");
        fs::create_dir_all(&pilihan).unwrap();
        let oke = d.join("oke");
        assert!(!manifest_exists(&pilihan, oke.to_str().unwrap()));
        // Buat file manifest di path yang dihitung (seperti yang
        // ditulis buat_master.py setelah Fase 1 sukses).
        let mp = manifest_path_for(&pilihan, oke.to_str().unwrap()).unwrap();
        fs::create_dir_all(mp.parent().unwrap()).unwrap();
        fs::write(&mp, "{}").unwrap();
        assert!(manifest_exists(&pilihan, oke.to_str().unwrap()));
    }

    #[test]
    fn add_folder_named_restores_manifest_indicator() {
        let d = tmpdir("manifest-restore");
        let pilihan = d.join("SDN-A").join("PILIHAN");
        fs::create_dir_all(&pilihan).unwrap();
        let oke = d.join("oke");
        let mut st = BatchState::default();
        st.local_output = d.join("out").to_string_lossy().into_owned();
        st.oke_base = oke.to_string_lossy().into_owned();
        // Tanpa file manifest -> false (perilaku lama tetap benar).
        st.add_folder_named(&pilihan, "SDN-A");
        assert!(!st.has_manifest);
        // File manifest ada -> buka (ulang) sekolah = indikator true.
        let mp = manifest_path_for(&pilihan, st.oke_base.as_str()).unwrap();
        fs::create_dir_all(mp.parent().unwrap()).unwrap();
        fs::write(&mp, "{}").unwrap();
        st.add_folder_named(&pilihan, "SDN-A");
        assert!(st.has_manifest);
    }

    #[test]
    fn snap_bat_path_only_when_file_exists() {
        // Tombol KIRIM (abeng 29 Nov 2026, 13:52): aktif hanya bila
        // <output>/snap.bat ada di disk.
        let d = tmpdir("snap");
        let pilihan = d.join("28 November 2026").join("SDN-A").join("PILIHAN");
        fs::create_dir_all(&pilihan).unwrap();
        let mut st = BatchState::default();
        st.local_output = d.join("out").to_string_lossy().into_owned();
        // Tanpa root -> None; dengan root tapi tanpa snap.bat -> None.
        assert!(st.snap_bat_path().is_none());
        st.add_folder_named(&pilihan, "SDN-A");
        assert!(st.snap_bat_path().is_none());
        // snap.bat dibuat script tipe di folder output sekolah
        // (predict_output_path: PILIHAN -> parent SDN-A).
        let out = d.join("out").join("SDN-A");
        fs::create_dir_all(&out).unwrap();
        fs::write(out.join("snap.bat"), "@echo off\r\n").unwrap();
        assert_eq!(st.snap_bat_path(), Some(out.join("snap.bat")));
        // File dihapus lagi -> kembali None (fail safe).
        fs::remove_file(out.join("snap.bat")).unwrap();
        assert!(st.snap_bat_path().is_none());
    }

    #[test]
    fn count_files_recursive_buckets() {
        let d = tmpdir("filecount");
        let school = d.join("SDN-A");
        let pilihan = school.join("PILIHAN");
        fs::create_dir_all(pilihan.join("1. PAS FOTO")).unwrap();
        fs::write(pilihan.join("foto1.jpg"), b"x").unwrap();
        fs::write(pilihan.join("foto2.JPG"), b"x").unwrap();
        fs::write(pilihan.join("foto3.jpeg"), b"x").unwrap();
        fs::write(pilihan.join("1. PAS FOTO").join("a.png"), b"x").unwrap();
        fs::write(pilihan.join("1. PAS FOTO").join("b.PSD"), b"x").unwrap();
        fs::write(pilihan.join("catatan.txt"), b"x").unwrap();
        fs::write(pilihan.join("NOTE.txt"), b"x").unwrap();
        // Tersembunyi tidak dihitung (desktop.ini / .lnk — sama
        // seperti yang disembunyikan tree; dotfile TIDAK termasuk
        // hidden di sini, jadi tetap dihitung bila ada).
        fs::write(pilihan.join("desktop.ini"), b"x").unwrap();
        let c = count_files_recursive(&school);
        assert_eq!(c.jpg, 3);
        assert_eq!(c.png, 1);
        assert_eq!(c.psd, 1);
        assert_eq!(c.all, 7);
        assert_eq!(c.get("jpg"), 3);
        assert_eq!(c.get("png"), 1);
        assert_eq!(c.get("all"), 7);
        assert_eq!(c.get("tidak-ada"), 3);
        assert_eq!(count_files_recursive(&d.join("tidak-ada")), FileCounts::default());
    }

    #[test]
    fn scan_reguler_month_counts_files() {
        let d = tmpdir("filecount-scan");
        let school = d.join("28 November 2026").join("SDN-A");
        let pilihan = school.join("PILIHAN");
        fs::create_dir_all(&pilihan).unwrap();
        fs::write(pilihan.join("f1.jpg"), b"x").unwrap();
        fs::write(pilihan.join("f2.jpg"), b"x").unwrap();
        fs::write(pilihan.join("f3.png"), b"x").unwrap();
        let rows = scan_reguler(&d, &[]);
        assert_eq!(rows.len(), 1);
        assert_eq!(rows[0].counts.jpg, 2);
        assert_eq!(rows[0].counts.png, 1);
        assert_eq!(rows[0].counts.all, 3);
        // Cache lama (tanpa field counts) tetap bisa dibaca.
        let old: RegulerCache = serde_json::from_str(
            r#"{"dir":"/x","scanned_at":0,"months":[],"rows":[{"bulan":"28 November 2026","marketing":"","sekolah":"SDN-A","path":"/x/SDN-A"}]}"#,
        )
        .unwrap();
        assert_eq!(old.rows[0].counts, FileCounts::default());
    }

    #[test]
    fn scan_reguler_school_with_only_pilihan_child() {
        // Sekolah yang isinya HANYA folder PILIHAN (tanpa NOTE.txt /
        // file langsung) tetap dibaca sebagai sekolah "SDN-B", bukan
        // sebagai kategori yang turun satu level jadi "PILIHAN"
        // (temuan verifikasi GUI 28 Nov 2026).
        let d = tmpdir("filecount-pilihan-only");
        let pilihan = d
            .join("28 November 2026")
            .join("SDN-B")
            .join("PILIHAN");
        fs::create_dir_all(&pilihan).unwrap();
        fs::write(pilihan.join("b1.jpg"), b"x").unwrap();
        let rows = scan_reguler(&d, &[]);
        assert_eq!(rows.len(), 1);
        assert_eq!(rows[0].sekolah, "SDN-B");
        assert_eq!(rows[0].counts.jpg, 1);
    }

    #[test]
    fn file_count_ext_validation_and_labels() {
        assert_eq!(valid_file_count_ext("jpg"), "jpg");
        assert_eq!(valid_file_count_ext("png"), "png");
        assert_eq!(valid_file_count_ext("psd"), "psd");
        assert_eq!(valid_file_count_ext("all"), "all");
        assert_eq!(valid_file_count_ext(""), "jpg");
        assert_eq!(valid_file_count_ext("exe"), "jpg");
        assert_eq!(file_count_ext_label("jpg"), "jpg");
        assert_eq!(file_count_ext_label("all"), "file");
    }

    #[test]
    fn src_rows_fill_file_counts() {
        // PR #9 (30 Nov 2026): hitungan TIDAK LAGI jalan di disk
        // saat push — push pertama mengembalikan pending (-1) +
        // meminta hitung ke worker; hasil worker (di sini
        // disimulasikan: hitung sinkron lalu `apply_count_result`)
        // baru menampilkan angka di push berikut.
        let d = tmpdir("filecount-rows");
        let pilihan = d.join("SDN-A").join("PILIHAN");
        fs::create_dir_all(pilihan.join("1. PAS FOTO")).unwrap();
        fs::write(pilihan.join("a.jpg"), b"x").unwrap();
        fs::write(pilihan.join("1. PAS FOTO").join("b.jpg"), b"x").unwrap();
        fs::write(pilihan.join("1. PAS FOTO").join("c.png"), b"x").unwrap();
        let mut st = BatchState::default();
        st.local_output = d.join("out").to_string_lossy().into_owned();
        st.file_count_ext_src = "jpg".to_string();
        st.add_folder_named(&pilihan, "SDN-A");
        // Push pertama: cache kosong -> pending, tanpa jalan disk.
        let rows = st.src_rows();
        let folder = rows.iter().find(|r| r.name == "1. PAS FOTO").unwrap();
        assert_eq!(folder.file_count, -1);
        assert_eq!(folder.count_text, "");
        // Hasil worker tiba -> push berikut menampilkan angka.
        let sub = pilihan.join("1. PAS FOTO");
        let counts = count_files_recursive(&sub);
        assert!(st.apply_count_result(&sub.to_string_lossy(), counts));
        let rows = st.src_rows();
        // Baris folder "1. PAS FOTO": 1 jpg rekursif; baris file: -1.
        let folder = rows.iter().find(|r| r.name == "1. PAS FOTO").unwrap();
        assert_eq!(folder.file_count, 1);
        assert_eq!(folder.count_text, "");
        // Ganti ekstensi -> angka ikut tanpa scan ulang (satu
        // FileCounts menyimpan semua keranjang).
        st.file_count_ext_src = "png".to_string();
        let rows = st.src_rows();
        let folder = rows.iter().find(|r| r.name == "1. PAS FOTO").unwrap();
        assert_eq!(folder.file_count, 1);
        assert_eq!(folder.count_text, "");
        // Hitung = "Semua" + kombinasi jpg+png -> sub-text
        // "1 jpg, 1 png" (angka biasa disembunyikan).
        st.file_count_ext_src = "all".to_string();
        st.count_exts = vec!["jpg".to_string(), "png".to_string()];
        let rows = st.src_rows();
        let folder = rows.iter().find(|r| r.name == "1. PAS FOTO").unwrap();
        assert_eq!(folder.file_count, -1);
        assert_eq!(folder.count_text, "1 jpg, 1 png");
        // Kombinasi satu jenis saja -> kembali angka biasa.
        st.count_exts = vec!["jpg".to_string()];
        let rows = st.src_rows();
        let folder = rows.iter().find(|r| r.name == "1. PAS FOTO").unwrap();
        assert_eq!(folder.file_count, 1);
        assert_eq!(folder.count_text, "");
        // Folder tanpa isi yang di-sort -> tidak ada angka/sub-text.
        st.count_exts = vec!["psd".to_string()];
        let rows = st.src_rows();
        let folder = rows.iter().find(|r| r.name == "1. PAS FOTO").unwrap();
        assert_eq!(folder.file_count, -1);
        assert_eq!(folder.count_text, "");
    }

    #[test]
    fn counts_cache_beats_disk_request_deduped_and_stale_dropped() {
        // PR #9: (1) cache mengalahkan disk — angka yang diterapkan
        // manual tampil walau isi folder sebenarnya beda; (2) dua
        // push berturut-turut hanya mengirim SATU permintaan per
        // path; (3) hasil untuk path yang tidak pernah diminta
        // dibuang; (4) invalidate membuang cache → pending lagi +
        // permintaan ulang.
        let d = tmpdir("filecount-cache");
        let pilihan = d.join("SDN-A").join("PILIHAN");
        fs::create_dir_all(pilihan.join("1. PAS FOTO")).unwrap();
        fs::write(pilihan.join("1. PAS FOTO").join("b.jpg"), b"x").unwrap();
        let (tx, rx) = std::sync::mpsc::channel::<String>();
        let mut st = BatchState::default();
        st.local_output = d.join("out").to_string_lossy().into_owned();
        st.file_count_ext_src = "jpg".to_string();
        st.count_tx = Some(tx);
        st.add_folder_named(&pilihan, "SDN-A");
        let rows = st.src_rows();
        let folder = rows.iter().find(|r| r.name == "1. PAS FOTO").unwrap();
        assert_eq!(folder.file_count, -1);
        // Push kedua: tidak ada permintaan duplikat.
        let _ = st.src_rows();
        let mut requested: Vec<String> = Vec::new();
        while let Ok(p) = rx.try_recv() {
            requested.push(p);
        }
        assert!(!requested.is_empty());
        assert_eq!(
            requested.iter().collect::<HashSet<_>>().len(),
            requested.len(),
            "tiap path diminta sekali saja"
        );
        let sub = pilihan.join("1. PAS FOTO").to_string_lossy().into_owned();
        assert!(requested.iter().any(|p| p == &sub));
        // Hasil untuk path yang tidak diminta -> dibuang.
        assert!(!st.apply_count_result("/tidak/ada", FileCounts::default()));
        // Cache mengalahkan disk: terapkan angka palsu (42 jpg)
        // untuk folder yang sebenarnya berisi 1 jpg.
        let fake = FileCounts {
            all: 42,
            jpg: 42,
            ..Default::default()
        };
        assert!(st.apply_count_result(&sub, fake));
        let rows = st.src_rows();
        let folder = rows.iter().find(|r| r.name == "1. PAS FOTO").unwrap();
        assert_eq!(folder.file_count, 42);
        // Invalidate -> angka hilang (pending) + diminta ulang.
        st.invalidate_counts();
        let rows = st.src_rows();
        let folder = rows.iter().find(|r| r.name == "1. PAS FOTO").unwrap();
        assert_eq!(folder.file_count, -1);
        let mut requested2: Vec<String> = Vec::new();
        while let Ok(p) = rx.try_recv() {
            requested2.push(p);
        }
        assert!(requested2.iter().any(|p| p == &sub));
    }

    #[test]
    fn count_exts_validation_and_combo_text() {
        assert_eq!(valid_count_exts("jpg,png"), vec!["jpg", "png"]);
        assert_eq!(valid_count_exts("png, jpg, png"), vec!["png", "jpg"]);
        assert_eq!(valid_count_exts(""), vec!["jpg"]);
        assert_eq!(valid_count_exts("exe,bmp"), vec!["jpg"]);
        assert_eq!(valid_count_exts("psd"), vec!["psd"]);
        assert_eq!(count_exts_string(&["jpg".to_string(), "png".to_string()]), "jpg,png");
        let counts = FileCounts { all: 8, jpg: 2, png: 5, psd: 1, has_dma: false };
        // Jenis yang 0 tidak disebut.
        assert_eq!(
            combo_count_text(&counts, &["jpg".to_string(), "png".to_string(), "psd".to_string()]),
            "2 jpg, 5 png, 1 psd"
        );
        assert_eq!(combo_count_text(&counts, &["jpg".to_string()]), "2 jpg");
        let empty = FileCounts::default();
        assert_eq!(combo_count_text(&empty, &["jpg".to_string(), "png".to_string()]), "");
    }
}
