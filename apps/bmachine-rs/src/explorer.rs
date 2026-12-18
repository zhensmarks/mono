// Explorer — filesystem nyata (bukan mock).
//
// Menggantikan dataset contoh yang dulu digenerate `tools/gen_explorer_data.py`
// (dikosongkan 27 Nov 2026 karena aturan default-clean). Semua urutan dihitung
// di Rust dan didorong ke Slint sebagai array indeks — Slint tidak bisa
// sort/filter array sendiri (alasan yang sama seperti generator dulu).
//
// Aturan urutan (EXPLORER_SPEC.md §2.5, dipertahankan dari generator):
//   - folder dulu, lalu shortcut (.lnk / symlink), lalu file — di semua sort;
//   - natural sort (angka: "2" sebelum "10"); Descending membalik tiap
//     kelompok terpisah (bukan membalik seluruh daftar);
//   - Group Date: Today -> Yesterday -> Earlier this week -> Last week ->
//     Earlier this month -> Last month -> A long time ago;
//   - Group Type: Folders -> Shortcut -> "XXX Files" per ekstensi (alfabetis);
//   - Split: kiri = grup ekstensi terbanyak (folder = grup "Folder"),
//     kanan = sisanya; bila 1 grup -> belah dua (ceil kiri).
use std::collections::HashMap;
use std::fs;
use std::path::{Path, PathBuf};
use std::sync::atomic::{AtomicBool, Ordering as AtomicOrdering};
use std::sync::{Arc, Mutex};
use std::time::{Duration, Instant, SystemTime, UNIX_EPOCH};

use chrono::{Datelike, Local, TimeZone};

use crate::batch::natural_cmp;

/// Urutan kanonis jenis item di semua sort: folder, shortcut, file.
fn kind_rank(kind: &str) -> u8 {
    match kind {
        "folder" => 0,
        "link" => 1,
        _ => 2,
    }
}

/// Satu entri filesystem untuk Explorer.
#[derive(Clone, Debug)]
pub struct FsItem {
    /// Nama tampil (dengan ekstensi).
    pub name: String,
    /// "folder" | "link" | "file" | "drive".
    pub kind: String,
    /// Nama ikon vektor dari registry 69 ikon (SvgIcon) untuk item ini
    /// — dihitung dari kind + ekstensi (bukan ikon shell Windows asli;
    /// C# memakai SHGetFileInfo, port memakai vektor).
    pub icon: String,
    /// Ekstensi lowercase dengan titik (".jpg"), "" untuk folder/link-ke-folder.
    pub ext: String,
    /// Nama tanpa ekstensi (folder: nama penuh).
    pub base: String,
    /// Ukuran byte (0 untuk folder).
    pub size: u64,
    /// Tampil ukuran ("" untuk folder — JANGAN meniru bug C# "0 items", §8.2).
    pub size_display: String,
    /// Waktu modifikasi.
    pub mtime: SystemTime,
    /// Tampil tanggal ("26 Nov 2026").
    pub date_display: String,
    /// Hari sejak tanggal file (0 = hari ini); dipakai sort Date + bucket.
    pub days_ago: i64,
    /// Bucket tanggal (Group Date).
    pub bucket: String,
    /// Path penuh.
    pub path: PathBuf,
    /// true untuk folder dan shortcut-ke-folder (bisa dinavigasi).
    pub is_dir: bool,
}

/// Format ukuran ala C# `BytesToString`: "0 B", "1,5 KB", "12,4 MB", ...
pub fn format_size(bytes: u64) -> String {
    const UNITS: [&str; 6] = ["B", "KB", "MB", "GB", "TB", "PB"];
    if bytes == 0 {
        return "0 B".to_string();
    }
    let mut v = bytes as f64;
    let mut u = 0usize;
    while v >= 1024.0 && u + 1 < UNITS.len() {
        v /= 1024.0;
        u += 1;
    }
    if u == 0 {
        format!("{} B", bytes)
    } else {
        // Koma desimal ala Indonesia; buang ",0" (mis. "2 KB" bukan "2,0 KB").
        let s = format!("{:.1}", v).replace('.', ",");
        let s = s.strip_suffix(",0").unwrap_or(&s);
        format!("{} {}", s, UNITS[u])
    }
}

/// Format tanggal "26 Nov 2026" (bulan Inggris, seperti mock lama).
pub fn format_date(mtime: SystemTime) -> String {
    let secs = mtime
        .duration_since(UNIX_EPOCH)
        .map(|d| d.as_secs() as i64)
        .unwrap_or(0);
    match Local.timestamp_opt(secs, 0).single() {
        Some(dt) => dt.format("%d %b %Y").to_string(),
        None => String::new(),
    }
}

/// Bucket tanggal untuk Group Date (label Inggris, sama seperti mock lama).
pub fn date_bucket(mtime: SystemTime) -> (String, i64) {
    let today = Local::now().date_naive();
    let secs = mtime
        .duration_since(UNIX_EPOCH)
        .map(|d| d.as_secs() as i64)
        .unwrap_or(0);
    let fdate = match Local.timestamp_opt(secs, 0).single() {
        Some(dt) => dt.date_naive(),
        None => today,
    };
    let days = (today - fdate).num_days();
    if days <= 0 {
        return ("Today".to_string(), days.max(0));
    }
    // Awal minggu = Minggu (C# DayOfWeek.Sunday).
    let dow = today.weekday().num_days_from_sunday() as i64;
    let week_start = today - chrono::Duration::days(dow);
    let bucket = if fdate >= week_start {
        "Earlier this week"
    } else if fdate >= week_start - chrono::Duration::days(7) {
        "Last week"
    } else if fdate.year() == today.year() && fdate.month() == today.month() {
        "Earlier this month"
    } else {
        let prev_month = if today.month() == 1 {
            (today.year() - 1, 12)
        } else {
            (today.year(), today.month() - 1)
        };
        if fdate.year() == prev_month.0 && fdate.month() == prev_month.1 {
            "Last month"
        } else {
            "A long time ago"
        }
    };
    (bucket.to_string(), days)
}

/// Baca isi satu folder dari disk, urutan kanonis (name-asc).
/// File tersembunyi (nama diawali '.') disembunyikan kecuali show_hidden.
/// Atribut hidden Windows tidak bisa dibaca via std::fs — dicatat sebagai
/// keterbatasan (lihat PERUBAHAN.md).
pub fn read_folder(path: &Path, show_hidden: bool) -> Vec<FsItem> {
    let mut out: Vec<FsItem> = Vec::new();
    let Ok(rd) = fs::read_dir(path) else {
        return out;
    };
    for entry in rd.flatten() {
        let name = entry.file_name().to_string_lossy().into_owned();
        if name.is_empty() {
            continue;
        }
        if !show_hidden && name.starts_with('.') {
            continue;
        }
        let p = entry.path();
        let ft = match entry.file_type() {
            Ok(t) => t,
            Err(_) => continue,
        };
        let md = entry.metadata().ok();
        let mtime = md
            .as_ref()
            .and_then(|m| m.modified().ok())
            .unwrap_or(UNIX_EPOCH);
        let size = md.as_ref().map(|m| m.len()).unwrap_or(0);
        let (kind, is_dir, ext, base, size, size_display) = if ft.is_symlink() {
            // Symlink: target folder -> navigasi, target file -> buka file.
            let target_dir = fs::metadata(&p).map(|m| m.is_dir()).unwrap_or(false);
            (
                "link".to_string(),
                target_dir,
                if target_dir {
                    String::new()
                } else {
                    ext_of(&name)
                },
                if target_dir {
                    name.clone()
                } else {
                    base_of(&name)
                },
                0,
                String::new(),
            )
        } else if ft.is_dir() {
            (
                "folder".to_string(),
                true,
                String::new(),
                name.clone(),
                0,
                String::new(),
            )
        } else {
            let ext = ext_of(&name);
            // .lnk Windows = shortcut (C# Shortcut) meski di Linux ini file biasa.
            if ext == ".lnk" {
                (
                    "link".to_string(),
                    false,
                    ext,
                    base_of(&name),
                    0,
                    String::new(),
                )
            } else {
                (
                    "file".to_string(),
                    false,
                    ext.clone(),
                    base_of(&name),
                    size,
                    format_size(size),
                )
            }
        };
        let (bucket, days_ago) = date_bucket(mtime);
        let icon = icon_for(&kind, &ext);
        out.push(FsItem {
            name,
            kind,
            icon: icon.to_string(),
            ext,
            base,
            size,
            size_display,
            mtime,
            date_display: format_date(mtime),
            days_ago,
            bucket,
            path: p,
            is_dir,
        });
    }
    out.sort_by(|a, b| {
        kind_rank(&a.kind)
            .cmp(&kind_rank(&b.kind))
            .then_with(|| natural_cmp(&a.name, &b.name))
    });
    out
}

/// Ekstensi lowercase dengan titik (".jpg"), "" bila tidak ada.
pub fn ext_of(name: &str) -> String {
    let p = Path::new(name);
    match p.extension() {
        Some(e) => format!(".{}", e.to_string_lossy().to_lowercase()),
        None => String::new(),
    }
}

/// Nama tanpa ekstensi terakhir.
pub fn base_of(name: &str) -> String {
    match name.rfind('.') {
        Some(i) if i > 0 => name[..i].to_string(),
        _ => name.to_string(),
    }
}

/// Lokasi virtual "This PC" — daftar drive (bukan folder nyata di disk).
/// Dipakai sebagai cur-path saat menampilkan drive; navigasi Up dari
/// root drive kembali ke sini (akses penuh, 1 Des 2026 — C# mengunci
/// Up di atas RootPath, abeng minta Explorer bisa akses semua drive).
pub const THIS_PC: &str = "This PC";

pub fn is_this_pc(path: &Path) -> bool {
    path.as_os_str() == THIS_PC
}

/// Ikon vektor per tipe item (registry 69 ikon SvgIcon — SEMUA nama di
/// sini WAJIB ada di icons::ALL_ICON_NAMES; nama tak dikenal dirender
/// kosong). Pemetaan ini meniru ikon shell Windows yang dipakai C#
/// (SystemIconService / SHGetFileInfo) dengan ikon vektor yang tersedia
/// — BUKAN ikon shell asli.
pub fn icon_for(kind: &str, ext: &str) -> &'static str {
    match kind {
        "folder" => "folder",
        "drive" => "hard-drive",
        "link" => "external-link",
        _ => match ext {
            ".jpg" | ".jpeg" | ".png" | ".gif" | ".bmp" | ".webp" | ".tif" | ".tiff"
            | ".svg" | ".heic" | ".avif" => "image",
            ".psd" | ".ai" | ".xd" | ".fig" => "palette",
            ".mp3" | ".wav" | ".flac" | ".ogg" | ".m4a" | ".aac" | ".wma" => "music",
            ".mp4" | ".mkv" | ".mov" | ".avi" | ".webm" | ".wmv" | ".flv" => "play",
            ".pdf" => "book-open",
            ".xls" | ".xlsx" | ".ods" => "grid",
            ".ppt" | ".pptx" | ".odp" => "layers",
            ".zip" | ".rar" | ".7z" | ".tar" | ".gz" | ".bz2" | ".xz" => "box",
            ".exe" | ".msi" => "settings",
            ".bat" | ".cmd" | ".ps1" | ".sh" | ".py" | ".js" | ".ts" | ".rs" | ".cs"
            | ".java" | ".c" | ".cpp" | ".h" | ".css" | ".html" | ".go" => "terminal",
            ".dll" | ".so" | ".dylib" => "box",
            _ => "file-text",
        },
    }
}

/// Ikon untuk satu path (dipakai Quick Access): root drive → hard-drive,
/// folder → folder, file → icon_for dari ekstensinya.
pub fn icon_for_path(path: &Path) -> &'static str {
    if is_this_pc(path) {
        return "hard-drive";
    }
    if path.is_dir() {
        match path.parent() {
            Some(par) if !par.as_os_str().is_empty() => "folder",
            _ => "hard-drive",
        }
    } else {
        icon_for("file", &ext_of(&path.to_string_lossy()))
    }
}

/// Daftar drive sebagai item (kind "drive") untuk tampilan This PC.
/// Windows: huruf C:..Z: yang ada (A:/B: floppy dilewati — probe-nya
/// bisa lambat/memunculkan dialog). Linux: "/" (+ $HOME bila beda).
pub fn list_drives() -> Vec<FsItem> {
    let mut out: Vec<FsItem> = Vec::new();
    #[cfg(windows)]
    {
        for c in b'C'..=b'Z' {
            let p = format!("{}:\\", c as char);
            if Path::new(&p).is_dir() {
                out.push(drive_item(&format!("{}:", c as char), &p));
            }
        }
    }
    #[cfg(not(windows))]
    {
        out.push(drive_item("/", "/"));
        if let Ok(home) = std::env::var("HOME") {
            if !home.is_empty() && home != "/" && Path::new(&home).is_dir() {
                out.push(drive_item("Home", &home));
            }
        }
    }
    out
}

fn drive_item(name: &str, path: &str) -> FsItem {
    FsItem {
        name: name.to_string(),
        kind: "drive".to_string(),
        icon: "hard-drive".to_string(),
        ext: String::new(),
        base: name.to_string(),
        size: 0,
        size_display: String::new(),
        mtime: UNIX_EPOCH,
        date_display: String::new(),
        days_ago: 0,
        bucket: String::new(),
        path: PathBuf::from(path),
        is_dir: true,
    }
}

/// Induk untuk tombol Up: parent biasa, atau This PC bila sudah di root
/// drive ("/" / "C:\") — None hanya bila sudah di This PC sendiri.
pub fn parent_or_this_pc(path: &Path) -> Option<PathBuf> {
    if is_this_pc(path) {
        return None;
    }
    match path.parent() {
        Some(par) if !par.as_os_str().is_empty() => Some(par.to_path_buf()),
        _ => Some(PathBuf::from(THIS_PC)),
    }
}

/// Breadcrumb ala C# (EXPLORER_SPEC.md §2.3): crumb pertama "This PC",
/// lalu drive (lokal: "C:", UNC: "Server\Share" digabung — tanpa
/// awalan `\\`), lalu tiap subfolder. Mengembalikan (nama, path).
/// Diparse dari string (bukan Path::components — pemisah `\` Windows
/// bukan pemisah di Linux, padahal path UNC/drive harus diuji di VM).
pub fn compute_crumbs(path: &Path) -> Vec<(String, String)> {
    let mut crumbs: Vec<(String, String)> =
        vec![("This PC".to_string(), THIS_PC.to_string())];
    if is_this_pc(path) {
        return crumbs;
    }
    let s = path.to_string_lossy().into_owned();
    // UNC: \\Server\Share\...
    if let Some(rest) = s.strip_prefix("\\\\") {
        let mut parts = rest.split('\\');
        let server = parts.next().unwrap_or("");
        let share = parts.next().unwrap_or("");
        let mut cur = format!("\\\\{}\\{}", server, share);
        crumbs.push((format!("{}\\{}", server, share), cur.clone()));
        for part in parts {
            if part.is_empty() {
                continue;
            }
            cur.push('\\');
            cur.push_str(part);
            crumbs.push((part.to_string(), cur.clone()));
        }
        return crumbs;
    }
    // Drive Windows: C:\... / C:/...
    let bytes = s.as_bytes();
    if bytes.len() >= 3
        && bytes[0].is_ascii_alphabetic()
        && bytes[1] == b':'
        && (bytes[2] == b'\\' || bytes[2] == b'/')
    {
        let drive = s[..2].to_string();
        let mut cur = format!("{}\\", drive);
        crumbs.push((drive, cur.clone()));
        for part in s[3..].split(['\\', '/']) {
            if part.is_empty() {
                continue;
            }
            cur.push_str(part);
            cur.push('\\');
            let p = cur.trim_end_matches('\\').to_string();
            crumbs.push((part.to_string(), p));
        }
        return crumbs;
    }
    // Absolut Unix: /home/...
    if s.starts_with('/') {
        let mut cur = "/".to_string();
        crumbs.push(("/".to_string(), "/".to_string()));
        for part in s.split('/') {
            if part.is_empty() {
                continue;
            }
            if cur != "/" {
                cur.push('/');
            }
            cur.push_str(part);
            crumbs.push((part.to_string(), cur.clone()));
        }
        return crumbs;
    }
    // Relatif (jaga-jaga): pecah di kedua pemisah.
    let mut cur = String::new();
    for part in s.split(['\\', '/']) {
        if part.is_empty() {
            continue;
        }
        if !cur.is_empty() {
            cur.push(std::path::MAIN_SEPARATOR);
        }
        cur.push_str(part);
        crumbs.push((part.to_string(), cur.clone()));
    }
    crumbs
}

/// Semua urutan tampilan untuk satu folder (indeks ke items urutan kanonis).
#[derive(Default, Debug)]
pub struct DisplayOrders {
    pub name_asc: Vec<i32>,
    pub name_desc: Vec<i32>,
    pub date_asc: Vec<i32>,
    pub date_desc: Vec<i32>,
    pub type_asc: Vec<i32>,
    pub type_desc: Vec<i32>,
    /// Group Date: urutan + header ("Today" dst, "" bila bukan awal bucket).
    pub grp_date: Vec<i32>,
    pub grp_date_hdr: Vec<String>,
    /// Group Type: urutan + header ("Folders"/"Shortcut"/"JPG Files").
    pub grp_type: Vec<i32>,
    pub grp_type_hdr: Vec<String>,
    /// Split: kiri + kanan.
    pub split_l: Vec<i32>,
    pub split_r: Vec<i32>,
}

/// Balik tiap kelompok jenis terpisah (bukan balik seluruh daftar) —
///
/// C# `rev_within` di generator lama.
fn rev_within(order: &[i32], items: &[FsItem]) -> Vec<i32> {
    let mut out: Vec<i32> = Vec::with_capacity(order.len());
    for rank in 0..=2u8 {
        let grp: Vec<i32> = order
            .iter()
            .copied()
            .filter(|&i| kind_rank(&items[i as usize].kind) == rank)
            .collect();
        out.extend(grp.into_iter().rev());
    }
    out
}

const DATE_BUCKETS: [&str; 7] = [
    "Today",
    "Yesterday",
    "Earlier this week",
    "Last week",
    "Earlier this month",
    "Last month",
    "A long time ago",
];

/// Hitung semua urutan dari items (urutan kanonis = name-asc).
pub fn compute_orders(items: &[FsItem]) -> DisplayOrders {
    let n = items.len();
    let canon: Vec<i32> = (0..n as i32).collect();
    let mut o = DisplayOrders::default();

    o.name_asc = canon.clone();
    o.name_desc = rev_within(&o.name_asc, items);

    // Date-asc: dalam tiap kelompok jenis, tanggal naik (lama dulu),
    // seri -> nama natural. Date-desc = balik tiap kelompok.
    let mut date_asc: Vec<i32> = Vec::with_capacity(n);
    for rank in 0..=2u8 {
        let mut grp: Vec<i32> = canon
            .iter()
            .copied()
            .filter(|&i| kind_rank(&items[i as usize].kind) == rank)
            .collect();
        grp.sort_by(|&a, &b| {
            let (ia, ib) = (items[a as usize].clone(), items[b as usize].clone());
            // days_ago kecil = baru; asc = lama dulu -> days_ago turun.
            ib.days_ago
                .cmp(&ia.days_ago)
                .then_with(|| natural_cmp(&ia.name, &ib.name))
        });
        date_asc.extend(grp);
    }
    o.date_desc = rev_within(&date_asc, items);
    o.date_asc = date_asc;

    // Type-asc: dalam tiap kelompok jenis, ekstensi lalu nama natural.
    let mut type_asc: Vec<i32> = Vec::with_capacity(n);
    for rank in 0..=2u8 {
        let mut grp: Vec<i32> = canon
            .iter()
            .copied()
            .filter(|&i| kind_rank(&items[i as usize].kind) == rank)
            .collect();
        grp.sort_by(|&a, &b| {
            let (ia, ib) = (&items[a as usize], &items[b as usize]);
            ia.ext
                .cmp(&ib.ext)
                .then_with(|| natural_cmp(&ia.name, &ib.name))
        });
        type_asc.extend(grp);
    }
    o.type_desc = rev_within(&type_asc, items);
    o.type_asc = type_asc;

    // Group Date: bucket kanonis, di dalam bucket (jenis, nama natural).
    for b in DATE_BUCKETS {
        let mut grp: Vec<i32> = canon
            .iter()
            .copied()
            .filter(|&i| items[i as usize].bucket == b)
            .collect();
        grp.sort_by(|&a, &b| {
            let (ia, ib) = (&items[a as usize], &items[b as usize]);
            kind_rank(&ia.kind)
                .cmp(&kind_rank(&ib.kind))
                .then_with(|| natural_cmp(&ia.name, &ib.name))
        });
        for (j, i) in grp.iter().enumerate() {
            o.grp_date.push(*i);
            o.grp_date_hdr
                .push(if j == 0 { b.to_string() } else { String::new() });
        }
    }
    // Drive (This PC) tidak punya bucket tanggal (mtime kosong) —
    // tanpa ini This PC tampil kosong saat Group = Date (terbukti
    // 1 Des 2026: status "2 items", daftar kosong). Grup sendiri
    // di akhir, header "Drives".
    {
        let mut grp: Vec<i32> = canon
            .iter()
            .copied()
            .filter(|&i| items[i as usize].kind == "drive")
            .collect();
        grp.sort_by(|&a, &b| natural_cmp(&items[a as usize].name, &items[b as usize].name));
        for (j, i) in grp.iter().enumerate() {
            o.grp_date.push(*i);
            o.grp_date_hdr
                .push(if j == 0 { "Drives".to_string() } else { String::new() });
        }
    }

    // Group Type: Folders -> Shortcut -> "XXX Files" alfabetis.
    let mut groups: Vec<(String, Vec<i32>)> = Vec::new();
    // Drive dulu (kontainer tingkat atas, ala This PC) — tanpa ini
    // This PC tampil kosong saat Group = Type (1 Des 2026).
    let drives: Vec<i32> = canon
        .iter()
        .copied()
        .filter(|&i| items[i as usize].kind == "drive")
        .collect();
    if !drives.is_empty() {
        groups.push(("Drives".to_string(), drives));
    }
    let folders: Vec<i32> = canon
        .iter()
        .copied()
        .filter(|&i| items[i as usize].kind == "folder")
        .collect();
    if !folders.is_empty() {
        groups.push(("Folders".to_string(), folders));
    }
    let links: Vec<i32> = canon
        .iter()
        .copied()
        .filter(|&i| items[i as usize].kind == "link")
        .collect();
    if !links.is_empty() {
        groups.push(("Shortcut".to_string(), links));
    }
    let mut exts: Vec<String> = items
        .iter()
        .filter(|it| it.kind == "file")
        .map(|it| it.ext.to_uppercase())
        .filter(|e| !e.is_empty())
        .collect();
    exts.sort();
    exts.dedup();
    for e in exts {
        let grp: Vec<i32> = canon
            .iter()
            .copied()
            .filter(|&i| {
                let it = &items[i as usize];
                it.kind == "file" && it.ext.to_uppercase() == e
            })
            .collect();
        if !grp.is_empty() {
            let label = format!("{} Files", e.trim_start_matches('.'));
            groups.push((label, grp));
        }
    }
    for (label, grp) in groups {
        for (j, i) in grp.iter().enumerate() {
            o.grp_type.push(*i);
            o.grp_type_hdr
                .push(if j == 0 { label.clone() } else { String::new() });
        }
    }

    // Split: kiri = grup ekstensi terbanyak (folder = "Folder"), kanan =
    // sisanya; seri -> grup yang item pertamanya paling dulu di kanonis.
    // Bila 1 grup -> belah dua (ceil kiri).
    let mut split_groups: HashMap<String, Vec<i32>> = HashMap::new();
    for &i in &canon {
        let g = if items[i as usize].kind == "folder" {
            "Folder".to_string()
        } else {
            items[i as usize].ext.to_lowercase()
        };
        split_groups.entry(g).or_default().push(i);
    }
    if split_groups.len() >= 2 {
        let mut best: Option<&Vec<i32>> = None;
        let mut best_key = (0usize, usize::MAX);
        for g in split_groups.values() {
            let first_pos = canon.iter().position(|&x| x == g[0]).unwrap_or(usize::MAX);
            let key = (g.len(), usize::MAX - first_pos);
            if best.is_none() || key > best_key {
                best_key = key;
                best = Some(g);
            }
        }
        let left = best.cloned().unwrap_or_default();
        let left_set: std::collections::HashSet<i32> = left.iter().copied().collect();
        let right: Vec<i32> = canon
            .iter()
            .copied()
            .filter(|i| !left_set.contains(i))
            .collect();
        o.split_l = left;
        o.split_r = right;
    } else {
        let half = (n + 1) / 2;
        o.split_l = canon[..half].to_vec();
        o.split_r = canon[half..].to_vec();
    }

    o
}

/// Satu hasil search (rekursif).
#[derive(Clone, Debug)]
pub struct SearchHit {
    pub name: String,
    pub kind: String,
    /// Nama ikon vektor (lihat FsItem.icon).
    pub icon: String,
    pub ext: String,
    pub base: String,
    pub size_display: String,
    pub date_display: String,
    /// Ukuran byte (0 untuk folder/link-ke-folder) — dipakai sort Date
    /// tidak, tapi sort Type pakai ext; size disimpan untuk kelengkapan
    /// dan pemakaian mendatang.
    pub size: u64,
    /// Waktu modifikasi — dipakai sort Date + Group Date (H5, 4 Des
    /// 2026; sebelumnya SearchHit tidak membawa mtime sehingga hasil
    /// cari tidak bisa diurutkan/dikelompokkan seperti browse).
    pub mtime: SystemTime,
    /// Nama folder induk (kolom Location, seperti C#).
    pub loc: String,
    pub path: PathBuf,
    pub is_dir: bool,
}

/// Satu langkah walk search: panggil `emit` untuk tiap item yang
/// cocok; `emit` mengembalikan false bila walk harus berhenti
/// (cap tercapai / streaming dibatalkan).
fn search_walk(
    root: &Path,
    query: &str,
    show_hidden: bool,
    cap: usize,
    mut emit: impl FnMut(SearchHit) -> bool,
) -> bool {
    let q = query.to_lowercase();
    let mut truncated = false;
    let mut stack: Vec<PathBuf> = vec![root.to_path_buf()];
    let mut hits = 0usize;
    while let Some(dir) = stack.pop() {
        let Ok(rd) = fs::read_dir(&dir) else {
            continue;
        };
        let mut entries: Vec<_> = rd.flatten().collect();
        entries.sort_by(|a, b| {
            natural_cmp(
                &a.file_name().to_string_lossy(),
                &b.file_name().to_string_lossy(),
            )
        });
        for entry in entries {
            let name = entry.file_name().to_string_lossy().into_owned();
            if !show_hidden && name.starts_with('.') {
                continue;
            }
            let p = entry.path();
            let ft = match entry.file_type() {
                Ok(t) => t,
                Err(_) => continue,
            };
            if ft.is_dir() || (ft.is_symlink() && fs::metadata(&p).map(|m| m.is_dir()).unwrap_or(false)) {
                stack.push(p.clone());
            }
            if name.to_lowercase().contains(&q) {
                if hits >= cap {
                    truncated = true;
                    break;
                }
                let md = entry.metadata().ok();
                let (size, mtime) = md
                    .as_ref()
                    .map(|m| (m.len(), m.modified().unwrap_or(UNIX_EPOCH)))
                    .unwrap_or((0, UNIX_EPOCH));
                let (kind, is_dir, ext, base, size_display, date_display, size) =
                    if ft.is_symlink() {
                        let target_dir =
                            fs::metadata(&p).map(|m| m.is_dir()).unwrap_or(false);
                        (
                            "link".to_string(),
                            target_dir,
                            if target_dir {
                                String::new()
                            } else {
                                ext_of(&name)
                            },
                            if target_dir {
                                name.clone()
                            } else {
                                base_of(&name)
                            },
                            String::new(),
                            format_date(mtime),
                            0,
                        )
                    } else if ft.is_dir() {
                        (
                            "folder".to_string(),
                            true,
                            String::new(),
                            name.clone(),
                            String::new(),
                            format_date(mtime),
                            0,
                        )
                    } else {
                        (
                            "file".to_string(),
                            false,
                            ext_of(&name),
                            base_of(&name),
                            format_size(size),
                            format_date(mtime),
                            size,
                        )
                    };
                let loc = dir
                    .file_name()
                    .map(|s| s.to_string_lossy().into_owned())
                    .unwrap_or_default();
                let icon = icon_for(&kind, &ext);
                hits += 1;
                if !emit(SearchHit {
                    name,
                    kind,
                    icon: icon.to_string(),
                    ext,
                    base,
                    size_display,
                    date_display,
                    size,
                    mtime,
                    loc,
                    path: p,
                    is_dir,
                }) {
                    return truncated;
                }
            }
        }
        if truncated {
            break;
        }
    }
    truncated
}

/// Search rekursif dari root (C#: cap 5000, `*`/`?` literal, nama saja).
/// Mengembalikan (hasil, truncated). Urutan: folder -> link -> file,
/// nama-asc di dalam grup.
pub fn search_recursive(root: &Path, query: &str, show_hidden: bool) -> (Vec<SearchHit>, bool) {
    const CAP: usize = 5000;
    let mut hits: Vec<SearchHit> = Vec::new();
    let truncated = search_walk(root, query, show_hidden, CAP, |h| {
        hits.push(h);
        true
    });
    hits.sort_by(|a, b| {
        kind_rank(&a.kind)
            .cmp(&kind_rank(&b.kind))
            .then_with(|| natural_cmp(&a.name, &b.name))
    });
    (hits, truncated)
}

/// Search rekursif STREAMING (H5, 4 Des 2026): hasil didorong per
/// batch selagi walk masih jalan, bukan menunggu seluruh pohon selesai
/// — folder besar tidak lagi menampilkan daftar kosong berlama-lama.
///
/// `on_batch` dipanggil dengan (batch-baru, selesai, truncated) tiap
/// `batch` hit baru dan sekali di akhir (batch bisa kosong bila
/// selesai). Kembalikan false untuk menghentikan walk lebih awal
/// (mis. query sudah diganti — generasi baru).
/// Urutan tiap batch = urutan walk (belum di-sort); pemanggil
/// mengurutkan via `sort_search_hits` sebelum mendorong ke UI, atau
/// membiarkan apa adanya untuk batch pertama yang cepat tampil.
pub fn search_recursive_streaming(
    root: &Path,
    query: &str,
    show_hidden: bool,
    batch: usize,
    mut on_batch: impl FnMut(&[SearchHit], bool, bool) -> bool,
) {
    const CAP: usize = 5000;
    let batch = batch.max(1);
    let mut buf: Vec<SearchHit> = Vec::with_capacity(batch);
    let mut keep_going = true;
    let truncated = search_walk(root, query, show_hidden, CAP, |h| {
        buf.push(h);
        if buf.len() >= batch {
            let b = std::mem::take(&mut buf);
            if !on_batch(&b, false, false) {
                keep_going = false;
                return false;
            }
        }
        true
    });
    if keep_going {
        // Batch sisa + tanda selesai (sekali saja).
        let rest = std::mem::take(&mut buf);
        on_batch(&rest, true, truncated);
    }
}

/// Urutkan hasil search mengikuti sort/group yang sedang aktif di
/// Explorer (H5, 4 Des 2026 — sebelumnya hasil cari selalu name-asc
/// dan tanpa header grup, mengabaikan pilihan user).
/// `sort`: "Name" | "Date" | "Type"; `desc`: menurun (balik tiap
/// kelompok jenis, bukan balik seluruh daftar — sama seperti
/// compute_orders); `group`: "None" | "Date" | "Type".
/// Mengembalikan header sejajar hits ("" bila bukan awal grup).
pub fn sort_search_hits(
    hits: &mut Vec<SearchHit>,
    sort: &str,
    desc: bool,
    group: &str,
) -> Vec<String> {
    // Urut dasar dulu (name-asc dalam kelompok jenis).
    hits.sort_by(|a, b| {
        kind_rank(&a.kind)
            .cmp(&kind_rank(&b.kind))
            .then_with(|| natural_cmp(&a.name, &b.name))
    });
    let mut order: Vec<usize> = (0..hits.len()).collect();
    match group {
        "Date" => {
            // Bucket kanonis; di dalam bucket (jenis, nama natural).
            // Folder/link yang mtime-nya epoch ikut "A long time ago".
            let mut out: Vec<usize> = Vec::with_capacity(hits.len());
            for b in DATE_BUCKETS {
                let mut grp: Vec<usize> = order
                    .iter()
                    .copied()
                    .filter(|&i| date_bucket(hits[i].mtime).0 == b)
                    .collect();
                grp.sort_by(|&a, &c| {
                    kind_rank(&hits[a].kind)
                        .cmp(&kind_rank(&hits[c].kind))
                        .then_with(|| natural_cmp(&hits[a].name, &hits[c].name))
                });
                out.extend(grp);
            }
            order = out;
        }
        "Type" => {
            // Folders -> Shortcut -> "XXX Files" alfabetis.
            let mut out: Vec<usize> = Vec::with_capacity(hits.len());
            for want in ["folder", "link"] {
                let mut grp: Vec<usize> = order
                    .iter()
                    .copied()
                    .filter(|&i| hits[i].kind == want)
                    .collect();
                grp.sort_by(|&a, &c| natural_cmp(&hits[a].name, &hits[c].name));
                out.extend(grp);
            }
            let mut exts: Vec<String> = hits
                .iter()
                .filter(|h| h.kind == "file")
                .map(|h| h.ext.to_uppercase())
                .filter(|e| !e.is_empty())
                .collect();
            exts.sort();
            exts.dedup();
            for e in exts {
                let mut grp: Vec<usize> = order
                    .iter()
                    .copied()
                    .filter(|&i| {
                        hits[i].kind == "file" && hits[i].ext.to_uppercase() == e
                    })
                    .collect();
                grp.sort_by(|&a, &c| natural_cmp(&hits[a].name, &hits[c].name));
                out.extend(grp);
            }
            // File tanpa ekstensi: JANGAN dibuang (quirk browse
            // compute_orders grp_type yang menjatuhkan mereka) — grup
            // sendiri di akhir, label "Files".
            {
                let mut grp: Vec<usize> = order
                    .iter()
                    .copied()
                    .filter(|&i| hits[i].kind == "file" && hits[i].ext.is_empty())
                    .collect();
                grp.sort_by(|&a, &c| natural_cmp(&hits[a].name, &hits[c].name));
                out.extend(grp);
            }
            order = out;
        }
        _ => match sort {
            "Date" => {
                // Dalam tiap kelompok jenis: tanggal naik (lama dulu).
                let mut o: Vec<usize> = Vec::with_capacity(hits.len());
                for rank in 0..=2u8 {
                    let mut grp: Vec<usize> = order
                        .iter()
                        .copied()
                        .filter(|&i| kind_rank(&hits[i].kind) == rank)
                        .collect();
                    grp.sort_by(|&a, &c| {
                        hits[a]
                            .mtime
                            .cmp(&hits[c].mtime)
                            .then_with(|| natural_cmp(&hits[a].name, &hits[c].name))
                    });
                    o.extend(grp);
                }
                order = o;
            }
            "Type" => {
                let mut o: Vec<usize> = Vec::with_capacity(hits.len());
                for rank in 0..=2u8 {
                    let mut grp: Vec<usize> = order
                        .iter()
                        .copied()
                        .filter(|&i| kind_rank(&hits[i].kind) == rank)
                        .collect();
                    grp.sort_by(|&a, &c| {
                        hits[a]
                            .ext
                            .cmp(&hits[c].ext)
                            .then_with(|| natural_cmp(&hits[a].name, &hits[c].name))
                    });
                    o.extend(grp);
                }
                order = o;
            }
            _ => {}
        },
    }
    if desc && group != "Date" && group != "Type" {
        // Descending = balik tiap kelompok jenis (bukan seluruh daftar).
        let mut o: Vec<usize> = Vec::with_capacity(order.len());
        for rank in 0..=2u8 {
            let grp: Vec<usize> = order
                .iter()
                .copied()
                .filter(|&i| kind_rank(&hits[i].kind) == rank)
                .collect();
            o.extend(grp.into_iter().rev());
        }
        order = o;
    }
    // Terapkan urutan + bangun header sejajar.
    let sorted: Vec<SearchHit> = order.iter().map(|&i| hits[i].clone()).collect();
    let mut headers: Vec<String> = Vec::with_capacity(sorted.len());
    let mut prev = String::new();
    for h in &sorted {
        let cur = match group {
            "Date" => date_bucket(h.mtime).0,
            "Type" => {
                if h.kind == "folder" {
                    "Folders".to_string()
                } else if h.kind == "link" {
                    "Shortcut".to_string()
                } else if h.ext.is_empty() {
                    "Files".to_string()
                } else {
                    format!("{} Files", h.ext.trim_start_matches('.').to_uppercase())
                }
            }
            _ => String::new(),
        };
        if group == "None" || cur.is_empty() {
            headers.push(String::new());
        } else if cur != prev {
            headers.push(cur.clone());
            prev = cur;
        } else {
            headers.push(String::new());
        }
    }
    *hits = sorted;
    headers
}

/// Nama salinan ala C# `FileNameDeduplicator.BuildCopyPath`: nama asli dulu
/// bila bebas di folder tujuan; baru bila tabrakan, "x - Copy",
/// "x - Copy (2)", ... (28 Nov 2026: port sebelumnya selalu menambah
/// " - Copy" walau nama bebas — paste ke folder lain jadi
/// "FolderB - Copy - Copy", menyimpang dari C#).
pub fn dedup_name(dir: &Path, base: &str, ext: &str) -> String {
    let orig = format!("{}{}", base, ext);
    if !dir.join(&orig).exists() {
        return orig;
    }
    let mut cand = format!("{} - Copy{}", base, ext);
    if !dir.join(&cand).exists() {
        return cand;
    }
    let mut n = 2;
    loop {
        cand = format!("{} - Copy ({}){}", base, n, ext);
        if !dir.join(&cand).exists() {
            return cand;
        }
        n += 1;
    }
}

/// Ukuran total (byte) sebuah path: file = ukurannya, folder = jumlah
/// rekursif. Dipakai total progress copy/move.
pub fn dir_size(path: &Path) -> u64 {
    let Ok(md) = fs::metadata(path) else {
        return 0;
    };
    if !md.is_dir() {
        return md.len();
    }
    let mut total = 0u64;
    let mut stack = vec![path.to_path_buf()];
    while let Some(d) = stack.pop() {
        if let Ok(rd) = fs::read_dir(&d) {
            for e in rd.flatten() {
                let p = e.path();
                match e.file_type() {
                    Ok(t) if t.is_dir() => stack.push(p),
                    Ok(_) => {
                        total += e.metadata().map(|m| m.len()).unwrap_or(0);
                    }
                    Err(_) => {}
                }
            }
        }
    }
    total
}

/// Progress satu tugas file. `done` adalah nilai yang dibaca UI —
/// diterbitkan maks ~8x/detik (125ms, ala C# UpdateCopyProgress) supaya
/// update progress-nya sendiri tidak bikin lag (logika TeraCopy);
/// hitungan byte akurat disimpan di `inner_done` dan selalu ditambah
/// tiap buffer 64KB, jadi total akhir tetap tepat.
pub struct Progress {
    pub done: u64,
    pub total: u64,
    inner_done: u64,
    last_push: Instant,
}

impl Progress {
    pub fn new(total: u64) -> Self {
        Progress { done: 0, total, inner_done: 0, last_push: Instant::now() }
    }

    /// Tambah byte tersalin; terbitkan ke `done` bila sudah ≥125ms sejak
    /// terbit terakhir, atau bila sudah selesai.
    pub fn add(&mut self, n: u64) {
        self.inner_done += n;
        if self.last_push.elapsed() >= Duration::from_millis(125)
            || self.inner_done >= self.total
        {
            self.done = self.inner_done;
            self.last_push = Instant::now();
        }
    }

    /// Paksa terbit 100% saat tugas selesai (pengaman bila add terakhir
    /// tertahan throttle).
    pub fn finish(&mut self) {
        self.done = self.total;
    }
}

/// Satu tugas file di Task Monitor (copy/move/delete).
pub struct FileTask {
    /// "copy" | "move" | "delete".
    pub kind: String,
    /// Nama tampil ("Salin 3 item" / nama file).
    pub name: String,
    /// "run" | "merging" | "cancelling" | "done" | "failed" | "cancelled"
    /// (dibungkus Arc agar thread pekerja bisa mengubahnya).
    pub status: Arc<Mutex<String>>,
    pub error: Arc<Mutex<String>>,
    pub progress: Arc<Mutex<Progress>>,
    pub cancel: Arc<AtomicBool>,
    /// Jeda TeraCopy (baru, tidak ada di C# — disetujui abeng 28 Nov 2026
    /// 08:05): pekerja berhenti sementara antar chunk 64KB sampai flag
    /// ini dicabut; file tidak corrupt karena tulis berhenti di batas chunk.
    pub paused: Arc<AtomicBool>,
    /// Status sebelum dijeda ("run"/"merging") — dipulihkan saat lanjut.
    pub paused_from: Arc<Mutex<String>>,
    /// Kapan pekerja mulai jalan (di-set setelah antrean serial memberi
    /// giliran) — dasar kecepatan + ETA nyata (C# UpdateCopyProgress).
    pub started: Arc<Mutex<Option<Instant>>>,
    /// Sudah diberitahukan ke user (toast + reload) oleh task-poll.
    pub notified: bool,
    /// Info retry: sumber + tujuan + apakah cut.
    pub srcs: Vec<PathBuf>,
    pub dst: PathBuf,
    pub is_cut: bool,
    pub total: u64,
}

impl FileTask {
    pub fn new(kind: &str, name: String, srcs: Vec<PathBuf>, dst: PathBuf, is_cut: bool, total: u64) -> Self {
        FileTask {
            kind: kind.to_string(),
            name,
            status: Arc::new(Mutex::new("run".to_string())),
            error: Arc::new(Mutex::new(String::new())),
            progress: Arc::new(Mutex::new(Progress::new(total))),
            cancel: Arc::new(AtomicBool::new(false)),
            paused: Arc::new(AtomicBool::new(false)),
            paused_from: Arc::new(Mutex::new(String::new())),
            started: Arc::new(Mutex::new(None)),
            notified: false,
            srcs,
            dst,
            is_cut,
            total,
        }
    }

    pub fn status(&self) -> String {
        self.status.lock().map(|s| s.clone()).unwrap_or_default()
    }

    pub fn error(&self) -> String {
        self.error.lock().map(|s| s.clone()).unwrap_or_default()
    }

    /// Kecepatan nyata MB/s ala C# (byte tersalin / detik sejak mulai).
    /// Sebelum 1 detik berlalu (atau belum mulai) = "Menghitung…".
    /// Saat dijeda = "Dijeda".
    pub fn speed_str(&self) -> String {
        if self.paused.load(AtomicOrdering::Relaxed) {
            return "Dijeda".to_string();
        }
        let (done, _) = self.progress.lock().map(|p| (p.done, p.total)).unwrap_or((0, 0));
        let start = self.started.lock().ok().and_then(|s| *s);
        let Some(start) = start else {
            return "Menghitung…".to_string();
        };
        let el = start.elapsed().as_secs_f64();
        if el < 1.0 || done == 0 {
            return "Menghitung…".to_string();
        }
        let bps = done as f64 / el;
        format!("{}/s", format_size(bps as u64))
    }

    /// ETA nyata hh:mm:ss ala C# (sisa byte / kecepatan). Sebelum
    /// kecepatan bisa dihitung = "Menghitung…". Saat dijeda = "--:--:--".
    pub fn eta_str(&self) -> String {
        if self.paused.load(AtomicOrdering::Relaxed) {
            return "--:--:--".to_string();
        }
        let (done, total) = self.progress.lock().map(|p| (p.done, p.total)).unwrap_or((0, 0));
        if total == 0 || done >= total {
            return "00:00:00".to_string();
        }
        let start = self.started.lock().ok().and_then(|s| *s);
        let Some(start) = start else {
            return "Menghitung…".to_string();
        };
        let el = start.elapsed().as_secs_f64();
        if el < 1.0 || done == 0 {
            return "Menghitung…".to_string();
        }
        let bps = done as f64 / el;
        if bps <= 0.0 {
            return "Menghitung…".to_string();
        }
        let secs = ((total - done) as f64 / bps).round() as u64;
        format!("{:02}:{:02}:{:02}", secs / 3600, (secs % 3600) / 60, secs % 60)
    }

    /// Baris "dari … → ke …" ala C# (SourceFolderDisplay /
    /// DestinationDisplay, dipangkas 50 karakter dari belakang).
    /// Delete tidak punya tujuan — hanya "dari …".
    pub fn route_str(&self) -> String {
        fn trim50(s: &str) -> String {
            let chars: Vec<char> = s.chars().collect();
            if chars.len() > 50 {
                format!("...{}", chars[chars.len() - 47..].iter().collect::<String>())
            } else {
                s.to_string()
            }
        }
        let src = self.srcs.first();
        match self.kind.as_str() {
            "delete" => match src {
                Some(p) => format!("dari {}", trim50(&p.to_string_lossy())),
                None => String::new(),
            },
            _ => {
                let from = match src {
                    Some(p) => p
                        .parent()
                        .map(|d| d.to_string_lossy().into_owned())
                        .unwrap_or_else(|| p.to_string_lossy().into_owned()),
                    None => String::new(),
                };
                format!(
                    "dari {} → ke {}",
                    trim50(&from),
                    trim50(&self.dst.to_string_lossy())
                )
            }
        }
    }

    pub fn prog_pct(&self) -> i32 {
        let p = self.progress.lock().map(|p| (p.done, p.total)).unwrap_or((0, 0));
        if p.1 == 0 {
            return if self.status() == "done" { 100 } else { 0 };
        }
        ((p.0 as f64 / p.1 as f64) * 100.0).round() as i32
    }

    pub fn size_str(&self) -> String {
        let p = self.progress.lock().map(|p| (p.done, p.total)).unwrap_or((0, 0));
        format!("{} / {}", format_size(p.0), format_size(p.1))
    }
}


/// Tunggu selama tugas dijeda (TeraCopy pause): cek flag tiap 50ms;
/// batal selalu menang supaya tugas yang dijeda tetap bisa dibatalkan.
/// Dipanggil antar chunk 64KB — tulis berhenti di batas chunk, jadi
/// file tidak corrupt dan lanjut tinggal terus dari posisi terakhir.
fn wait_if_paused(paused: &AtomicBool, cancel: &AtomicBool) -> Result<(), String> {
    while paused.load(AtomicOrdering::Relaxed) {
        if cancel.load(AtomicOrdering::Relaxed) {
            return Err("cancelled".to_string());
        }
        std::thread::sleep(Duration::from_millis(50));
    }
    Ok(())
}

/// Salin satu file dengan progress + cancel. Mengembalikan Ok(()) atau pesan error.
fn copy_file_progress(
    src: &Path,
    dst: &Path,
    cancel: &AtomicBool,
    paused: &AtomicBool,
    progress: &Arc<Mutex<Progress>>,
) -> Result<(), String> {
    use std::io::{Read, Write};
    let mut fin = fs::File::open(src).map_err(|e| e.to_string())?;
    let mut fout = fs::File::create(dst).map_err(|e| e.to_string())?;
    let mut buf = [0u8; 65536];
    loop {
        wait_if_paused(paused, cancel)?;
        if cancel.load(AtomicOrdering::Relaxed) {
            return Err("cancelled".to_string());
        }
        let n = fin.read(&mut buf).map_err(|e| e.to_string())?;
        if n == 0 {
            break;
        }
        fout.write_all(&buf[..n]).map_err(|e| e.to_string())?;
        if let Ok(mut p) = progress.lock() {
            p.add(n as u64);
        }
    }
    Ok(())
}

/// Salin rekursif (file/folder) dengan progress + cancel.
pub fn copy_recursive(
    src: &Path,
    dst: &Path,
    cancel: &AtomicBool,
    paused: &AtomicBool,
    progress: &Arc<Mutex<Progress>>,
) -> Result<(), String> {
    wait_if_paused(paused, cancel)?;
    if cancel.load(AtomicOrdering::Relaxed) {
        return Err("cancelled".to_string());
    }
    let md = fs::symlink_metadata(src).map_err(|e| e.to_string())?;
    if md.file_type().is_symlink() {
        // Salin symlink apa adanya (target tetap).
        let target = fs::read_link(src).map_err(|e| e.to_string())?;
        #[cfg(unix)]
        {
            std::os::unix::fs::symlink(&target, dst).map_err(|e| e.to_string())?;
        }
        #[cfg(not(unix))]
        {
            let _ = target;
            return Err("symlink tidak didukung di platform ini".to_string());
        }
        return Ok(());
    }
    if md.is_dir() {
        fs::create_dir_all(dst).map_err(|e| e.to_string())?;
        let rd = fs::read_dir(src).map_err(|e| e.to_string())?;
        for e in rd.flatten() {
            copy_recursive(&e.path(), &dst.join(e.file_name()), cancel, paused, progress)?;
        }
        return Ok(());
    }
    copy_file_progress(src, dst, cancel, paused, progress)
}

/// Samakan dua path untuk perbandingan "apakah ini path yang sama"
/// (T-20, full test 2 Des 2026): huruf besar/kecil tidak penting di
/// Windows, dan trailing separator (`\` di akhir) membuat PathBuf
/// tampak beda padahal folder yang sama. Bandingkan bentuk
/// ternormalisasi supaya penjaga "sudah di folder ini" tidak lolos.
pub fn paths_equal(a: &Path, b: &Path) -> bool {
    fn norm(p: &Path) -> String {
        let s = p.to_string_lossy();
        let s = s.trim_end_matches(['/', '\\']);
        #[cfg(windows)]
        {
            s.to_lowercase()
        }
        #[cfg(not(windows))]
        {
            s.to_string()
        }
    }
    norm(a) == norm(b)
}

/// Pindah satu path: rename cepat bila satu volume, fallback copy+delete.
/// T-20 (full test 2 Des 2026, KEHILANGAN DATA): JANGAN PERNAH
/// menghapus sumber bila tujuan = sumber itu sendiri (Cut lalu Paste
/// ke folder yang sama) atau tujuan ada DI DALAM sumber. Rename ke
/// path yang sama gagal di Windows, lalu copy_recursive (no-op untuk
/// folder kosong) + delete_recursive menghapus folder sumber TANPA
/// JEJAK dan tanpa error — persis yang terjadi pada `TESTDEX3 - Copy`.
/// Tolak dengan error jelas; pemanggil menampilkan tugas "failed",
/// bukan "done". Pertahanan lapis-terdalam: penjaga di handler paste
/// saja tidak cukup (perbandingan path bisa lolos karena huruf /
/// trailing separator), jadi penjaga ini ada di level operasi file.
pub fn move_one(
    src: &Path,
    dst: &Path,
    cancel: &AtomicBool,
    paused: &AtomicBool,
    progress: &Arc<Mutex<Progress>>,
) -> Result<(), String> {
    wait_if_paused(paused, cancel)?;
    if paths_equal(src, dst) {
        return Err("Tidak bisa memindahkan ke dirinya sendiri.".to_string());
    }
    // Tujuan di dalam sumber (pindah folder ke subfoldernya sendiri)
    // — copy+delete akan merusak sumber. Bandingkan ternormalisasi
    // (huruf besar/kecil di Windows).
    {
        let src_n = {
            let s = src.to_string_lossy();
            let s = s.trim_end_matches(['/', '\\']);
            #[cfg(windows)]
            {
                s.to_lowercase()
            }
            #[cfg(not(windows))]
            {
                s.to_string()
            }
        };
        let dst_n = {
            let s = dst.to_string_lossy();
            let s = s.trim_end_matches(['/', '\\']);
            #[cfg(windows)]
            {
                s.to_lowercase()
            }
            #[cfg(not(windows))]
            {
                s.to_string()
            }
        };
        let src_pb = PathBuf::from(&src_n);
        let dst_pb = PathBuf::from(&dst_n);
        if dst_pb.starts_with(&src_pb) {
            return Err(
                "Tidak bisa memindahkan folder ke dalam dirinya sendiri.".to_string(),
            );
        }
    }
    if fs::rename(src, dst).is_ok() {
        if let Ok(mut p) = progress.lock() {
            p.add(dir_size(dst));
        }
        return Ok(());
    }
    copy_recursive(src, dst, cancel, paused, progress)?;
    if cancel.load(AtomicOrdering::Relaxed) {
        return Err("cancelled".to_string());
    }
    delete_recursive(src, cancel, paused, progress)?;
    Ok(())
}

/// Hapus rekursif dengan progress (done = byte file yang terhapus).
pub fn delete_recursive(
    path: &Path,
    cancel: &AtomicBool,
    paused: &AtomicBool,
    progress: &Arc<Mutex<Progress>>,
) -> Result<(), String> {
    wait_if_paused(paused, cancel)?;
    if cancel.load(AtomicOrdering::Relaxed) {
        return Err("cancelled".to_string());
    }
    let md = fs::symlink_metadata(path).map_err(|e| e.to_string())?;
    if md.is_dir() && !md.file_type().is_symlink() {
        let rd = fs::read_dir(path).map_err(|e| e.to_string())?;
        for e in rd.flatten() {
            delete_recursive(&e.path(), cancel, paused, progress)?;
        }
        fs::remove_dir(path).map_err(|e| e.to_string())?;
    } else {
        let sz = md.len();
        fs::remove_file(path).map_err(|e| e.to_string())?;
        if let Ok(mut p) = progress.lock() {
            p.add(sz);
        }
    }
    Ok(())
}

/// Satu entri undo (maks 50, C# `UndoStack`).
#[derive(Clone, Debug)]
pub struct UndoEntry {
    /// "new" | "rename" | "copy" | "move" | "recycle".
    pub kind: String,
    /// Nama tampil ("Buat folder X").
    pub name: String,
    /// Pasangan (dari, ke). Undo: new/copy -> hapus `ke`; rename/move ->
    /// pindah `ke` kembali ke `dari`.
    pub pairs: Vec<(PathBuf, PathBuf)>,
}

/// State Explorer yang hidup di main.rs (dibagi Arc<Mutex<...>>).
#[derive(Default)]
pub struct ExplorerState {
    /// Path root yang di-resolve ("" bila belum disetting).
    pub root_path: PathBuf,
    pub root_missing: bool,
    /// Pesan untuk empty state bila root ada tapi hilang di disk.
    pub root_error: String,
    pub show_hidden: bool,
    /// Quick Access: (nama tampil, path penuh) — maks 8.
    pub qa: Vec<(String, String)>,
    /// Quick Access + pinned tabs sudah dimuat dari DB (1 Des 2026,
    /// optimasi performa): `ex-open()` jalan di tiap buka panel — muat
    /// ulang dari DB + dorong ulang model tiap kali hanya membuat `for`
    /// Explorer dibangun ulang tanpa alasan. Muat sekali per sesi;
    /// aksi pin/unpin QA memutasi `st.qa` + mendorong langsung via
    /// `ex_push_qa`, dan pinned tabs dikelola properti Slint sendiri
    /// (callback simpan hanya menulis DB) — jadi skip muat ulang tidak
    /// menghilangkan perubahan apa pun. Restart app = muat ulang.
    pub qa_loaded: bool,
    /// Gerbang serial tugas file (satu tugas jalan dalam satu waktu).
    pub task_gate: Arc<Mutex<()>>,
    /// Kapan terakhir operasi KITA mengubah folder (watcher polling
    /// diam 3 detik sesudahnya supaya tidak reload sendiri).
    pub last_own_change: Option<Instant>,
    /// Folder yang sedang tampil + item kanonisnya.
    pub cur_path: PathBuf,
    pub items: Vec<FsItem>,
    /// mtime folder saat terakhir dibaca (polling watcher).
    pub cur_mtime: Option<SystemTime>,
    /// Clipboard: path + mode ("copy"/"cut") + folder sumber.
    pub clipboard: Vec<PathBuf>,
    pub clipboard_mode: String,
    pub clipboard_src: PathBuf,
    pub undo: Vec<UndoEntry>,
    /// Tugas file (maks 3 tampil; antrian serial).
    pub tasks: Vec<FileTask>,
    /// Generasi search (hasil lama dibuang).
    pub search_gen: u64,
    /// Generasi terakhir yang hasilnya sudah didorong ke UI.
    pub search_pushed_gen: u64,
    /// Apakah search sedang berjalan.
    pub searching: bool,
}

impl ExplorerState {
    /// Dorong entri undo (maks 50, yang tertua dibuang).
    pub fn push_undo(&mut self, entry: UndoEntry) {
        self.undo.push(entry);
        if self.undo.len() > 50 {
            self.undo.remove(0);
        }
    }

    /// Cek apakah `child` berada di dalam (atau sama dengan) `parent`.
    pub fn is_inside(parent: &Path, child: &Path) -> bool {
        child.starts_with(parent)
    }
}

/// Normalisasi path kunci per-folder (C#: tanpa trailing slash, lowercase).
/// Kunci DB: `Configs.Explorer.FolderSettings.<base64(path-lowercase)>`.
pub fn folder_settings_key(path: &Path) -> String {
    use base64::Engine;
    let s = path.to_string_lossy().to_lowercase();
    let s = s.trim_end_matches(['/', '\\']).to_string();
    base64::engine::general_purpose::STANDARD.encode(s.as_bytes())
}

/// Resolve root Explorer: `Configs.Explorer.DefaultPath` -> `Paths.LocalOutput`
/// -> `Configs.Master.LocalOutput` -> "" (belum disetting).
pub fn resolve_root(db_get: impl Fn(&str) -> String) -> PathBuf {
    for key in [
        "Configs.Explorer.DefaultPath",
        "Paths.LocalOutput",
        "Configs.Master.LocalOutput",
    ] {
        let v = db_get(key);
        if !v.trim().is_empty() {
            return PathBuf::from(v.trim());
        }
    }
    PathBuf::new()
}

// ============================================================
// H4 — Auto-refresh: DirWatcher (4 Des 2026).
//
// Pengganti polling mtime 2 detik di timer UI (main.rs). C# memakai
// FileSystemWatcher (Created/Deleted/Renamed, debounce 400ms).
// Crate `notify` TIDAK ada di cache offline dan Cargo.toml tidak
// boleh disentuh di tugas ini, jadi watcher ini std-only:
//
// - Linux: inotify asli (libc, sudah dependency langsung) — event
//   Created/Deleted/Moved masuk nyaris instan; bila inotify gagal,
//   jatuh ke fingerprint.
// - Windows/lainnya: fingerprint folder tiap 500ms di thread latar
//   (bukan di UI thread) — tetap jauh lebih responsif dari poll 2
//   detik, tanpa crate baru. ReadDirectoryChangesW asli TERTUNDA:
//   butuh FFI Windows yang tidak bisa diverifikasi compile-nya di VM
//   Linux (kode cfg(windows) tidak ikut ter-check).
//
// Fingerprint = (mtime folder, jumlah entri, hash nama+ukuran+mtime
// tiap entri). Folder yang dihapus di luar -> fingerprint None ->
// changed (pemanggil menaikkan ke induk, seperti logika lama).
// Debounce + "diam 3 detik setelah operasi sendiri" tetap di
// pemanggil (main.rs, logika lama dipertahankan).
// ============================================================

/// Sidik jari murah sebuah folder untuk mendeteksi perubahan.
fn dir_fingerprint(path: &Path) -> Option<u64> {
    use std::collections::hash_map::DefaultHasher;
    use std::hash::{Hash, Hasher};
    let md = fs::metadata(path).ok()?;
    if !md.is_dir() {
        return None;
    }
    let mut h = DefaultHasher::new();
    md.modified().ok().hash(&mut h);
    let Ok(rd) = fs::read_dir(path) else {
        return None;
    };
    let mut count = 0u64;
    for e in rd.flatten() {
        count += 1;
        e.file_name().to_string_lossy().hash(&mut h);
        if let Ok(m) = e.metadata() {
            m.len().hash(&mut h);
            m.modified().ok().hash(&mut h);
        }
    }
    count.hash(&mut h);
    Some(h.finish())
}

/// Watcher folder di thread latar. `watch()` ganti folder yang
/// diawasi; `take_changed()` mengonsumsi flag perubahan (dipanggil
/// pemanggil dari timer UI — murah, hanya swap AtomicBool).
pub struct DirWatcher {
    stop: Arc<AtomicBool>,
    changed: Arc<AtomicBool>,
    path: Arc<Mutex<PathBuf>>,
    path_gen: Arc<std::sync::atomic::AtomicU64>,
    handle: Option<std::thread::JoinHandle<()>>,
}

impl DirWatcher {
    pub fn new() -> Self {
        let stop = Arc::new(AtomicBool::new(false));
        let changed = Arc::new(AtomicBool::new(false));
        let path = Arc::new(Mutex::new(PathBuf::new()));
        let path_gen = Arc::new(std::sync::atomic::AtomicU64::new(0));
        let stop_t = stop.clone();
        let changed_t = changed.clone();
        let path_t = path.clone();
        let gen_t = path_gen.clone();
        let handle = std::thread::spawn(move || {
            Self::run(stop_t, changed_t, path_t, gen_t);
        });
        DirWatcher {
            stop,
            changed,
            path,
            path_gen,
            handle: Some(handle),
        }
    }

    /// Awasi folder ini ("" / "This PC" = tidak mengawasi apa-apa).
    pub fn watch(&self, path: &Path) {
        if let Ok(mut p) = self.path.lock() {
            if *p != path {
                *p = path.to_path_buf();
                self.path_gen
                    .fetch_add(1, std::sync::atomic::Ordering::Relaxed);
            }
        }
    }

    /// true bila ada perubahan sejak panggilan terakhir (sekali baca).
    pub fn take_changed(&self) -> bool {
        self.changed.swap(false, AtomicOrdering::SeqCst)
    }

    pub fn stop(&mut self) {
        self.stop.store(true, AtomicOrdering::Relaxed);
        if let Some(h) = self.handle.take() {
            let _ = h.join();
        }
    }

    fn run(
        stop: Arc<AtomicBool>,
        changed: Arc<AtomicBool>,
        path: Arc<Mutex<PathBuf>>,
        generation: Arc<std::sync::atomic::AtomicU64>,
    ) {
        let mut cur_path = PathBuf::new();
        let mut cur_gen = 0u64;
        let mut fp = dir_fingerprint(&cur_path);
        #[cfg(target_os = "linux")]
        let mut ino = linux_inotify::Inotify::new();
        loop {
            if stop.load(AtomicOrdering::Relaxed) {
                break;
            }
            // Ganti folder yang diawasi bila diminta.
            let g = generation.load(std::sync::atomic::Ordering::Relaxed);
            if g != cur_gen {
                cur_gen = g;
                if let Ok(p) = path.lock() {
                    cur_path = p.clone();
                }
                #[cfg(target_os = "linux")]
                ino.rewatch(&cur_path);
                fp = dir_fingerprint(&cur_path);
                // Folder baru = baseline baru; jangan laporkan sebagai
                // "berubah" (itu navigasi, bukan perubahan isi).
                continue;
            }
            if cur_path.as_os_str().is_empty() || is_this_pc(&cur_path) {
                std::thread::sleep(Duration::from_millis(500));
                continue;
            }
            // Tunggu event (Linux) atau tidur (fallback) — lalu cek
            // fingerprint; fingerprint yang menang atas event mentah
            // supaya rename beruntun / event duplikat tidak memicu
            // reload berulang.
            #[cfg(target_os = "linux")]
            let saw_event = ino.wait_timeout(500);
            #[cfg(not(target_os = "linux"))]
            {
                std::thread::sleep(Duration::from_millis(500));
            }
            #[cfg(target_os = "linux")]
            if !saw_event {
                // Timeout tanpa event: tetap cek fingerprint (jaring
                // pengaman bila ada event yang terlewat).
            }
            let new_fp = dir_fingerprint(&cur_path);
            if new_fp != fp {
                fp = new_fp;
                changed.store(true, AtomicOrdering::SeqCst);
            }
            #[cfg(target_os = "linux")]
            let _ = saw_event;
        }
    }
}

impl Drop for DirWatcher {
    fn drop(&mut self) {
        self.stop.store(true, AtomicOrdering::Relaxed);
    }
}

/// inotify Linux (libc) — dipakai DirWatcher; modul kecil supaya
/// kode unsafe FFI tidak mengotori struct utama.
#[cfg(target_os = "linux")]
mod linux_inotify {
    use std::ffi::CString;
    use std::os::unix::ffi::OsStrExt;
    use std::path::Path;

    pub struct Inotify {
        fd: i32,
        wd: i32,
    }

    impl Inotify {
        pub fn new() -> Self {
            // IN_CLOEXEC | IN_NONBLOCK.
            let fd = unsafe { libc::inotify_init1(libc::IN_CLOEXEC | libc::IN_NONBLOCK) };
            Inotify { fd, wd: -1 }
        }

        /// Awasi folder baru (tutup watch lama). Path bukan folder /
        /// tidak ada -> fd tetap tanpa watch (fingerprint yang bekerja).
        pub fn rewatch(&mut self, path: &Path) {
            if self.wd >= 0 && self.fd >= 0 {
                unsafe { libc::inotify_rm_watch(self.fd, self.wd) };
                self.wd = -1;
            }
            if self.fd < 0 || !path.is_dir() {
                return;
            }
            let Ok(c) = CString::new(path.as_os_str().as_bytes()) else {
                return;
            };
            // CREATE | DELETE | MOVED_FROM | MOVED_TO | MODIFY |
            // ATTRIB | DELETE_SELF | MOVE_SELF.
            let mask = libc::IN_CREATE
                | libc::IN_DELETE
                | libc::IN_MOVED_FROM
                | libc::IN_MOVED_TO
                | libc::IN_MODIFY
                | libc::IN_ATTRIB
                | libc::IN_DELETE_SELF
                | libc::IN_MOVE_SELF;
            let wd = unsafe { libc::inotify_add_watch(self.fd, c.as_ptr(), mask) };
            if wd >= 0 {
                self.wd = wd;
            }
        }

        /// Tunggu event sampai timeout_ms; true bila ada event yang
        /// terbaca (isi event tidak dipakai — fingerprint yang
        /// memutuskan). false bila timeout / tanpa watch / error.
        pub fn wait_timeout(&mut self, timeout_ms: i32) -> bool {
            if self.fd < 0 || self.wd < 0 {
                std::thread::sleep(std::time::Duration::from_millis(timeout_ms as u64));
                return false;
            }
            let mut pfd = libc::pollfd {
                fd: self.fd,
                events: libc::POLLIN,
                revents: 0,
            };
            let r = unsafe { libc::poll(&mut pfd, 1, timeout_ms) };
            if r <= 0 || (pfd.revents & libc::POLLIN) == 0 {
                return false;
            }
            // Kuras antrean event (non-blocking; sekali baca cukup).
            let mut buf = [0u8; 4096];
            let n = unsafe { libc::read(self.fd, buf.as_mut_ptr() as *mut libc::c_void, buf.len()) };
            n > 0
        }
    }

    impl Drop for Inotify {
        fn drop(&mut self) {
            if self.fd >= 0 {
                unsafe { libc::close(self.fd) };
            }
        }
    }
}

// ============================================================
// H6 — Preview: thumbnail gambar asli (4 Des 2026).
//
// Sebelumnya preview hanya .txt (cap 4000 karakter, di main.rs)
// + placeholder .docx; file gambar tidak menampilkan apa-apa.
// Slint `Image::load_from_path` hanya SVG/PNG/JPEG (tanpa fitur
// `image-default-formats`), jadi gambar di-decode + di-downscale
// dulu dengan crate `image` (sudah dependency: png/jpeg/webp) ke
// SharedPixelBuffer — file 24MP tidak dimuat mentah ke memori.
// .svg/.bmp/.gif dicoba lewat load_from_path (SVG jalan; BMP/GIF
// kemungkinan gagal -> None, fallback ikon). .docx TETAP placeholder
// (butuh parser zip+xml — tidak ada crate-nya di cache offline).
// ============================================================

/// Ekstensi gambar yang preview-nya bisa dibuat (lowercase, bertitik).
pub const IMAGE_PREVIEW_EXTS: [&str; 4] = [".jpg", ".jpeg", ".png", ".webp"];

/// true bila ekstensi ini punya preview gambar (dipakai .slint untuk
/// memutuskan panel preview tampil; .svg/.bmp/.gif ikut dicoba lewat
/// load_from_path — lihat load_preview_image).
pub fn is_image_ext(ext: &str) -> bool {
    matches!(
        ext,
        ".jpg" | ".jpeg" | ".png" | ".webp" | ".svg" | ".bmp" | ".gif"
    )
}

/// Batas ukuran file untuk preview gambar (32 MB — foto sekolah
/// umumnya jauh di bawah ini; file raksasa tidak diblokir UI).
pub const PREVIEW_IMAGE_MAX_BYTES: u64 = 32 * 1024 * 1024;

/// Sisi terpanjang thumbnail preview (px). Downscale menjaga memori
/// tetap kecil walau file aslinya 24MP.
pub const PREVIEW_IMAGE_MAX_SIDE: u32 = 256;

/// Muat gambar sebagai `slint::Image` untuk panel preview.
/// None = bukan gambar / file hilang / terlalu besar / gagal decode
/// (pemanggil menampilkan placeholder/ikon seperti biasa).
pub fn load_preview_image(path: &Path) -> Option<slint::Image> {
    let md = fs::metadata(path).ok()?;
    if !md.is_file() || md.len() > PREVIEW_IMAGE_MAX_BYTES {
        return None;
    }
    let ext = ext_of(&path.to_string_lossy());
    if IMAGE_PREVIEW_EXTS.contains(&ext.as_str()) {
        let img = image::open(path).ok()?;
        // Perkecil HANYA bila lebih besar dari batas — `thumbnail`
        // juga memperbesar gambar kecil ke 1024px (preview 8×8 jadi
        // 1024×1024, buram + boros memori). Gambar yang sudah muat
        // dipakai apa adanya.
        let thumb = if img.width() > PREVIEW_IMAGE_MAX_SIDE || img.height() > PREVIEW_IMAGE_MAX_SIDE
        {
            img.thumbnail(PREVIEW_IMAGE_MAX_SIDE, PREVIEW_IMAGE_MAX_SIDE)
        } else {
            img
        };
        let rgb = thumb.to_rgb8();
        let (w, h) = rgb.dimensions();
        let mut buf =
            slint::SharedPixelBuffer::<slint::Rgb8Pixel>::new(w, h);
        buf.make_mut_bytes().copy_from_slice(rgb.as_raw());
        Some(slint::Image::from_rgb8(buf))
    } else if matches!(ext.as_str(), ".svg" | ".bmp" | ".gif") {
        slint::Image::load_from_path(path).ok()
    } else {
        None
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use std::io::Write;
    use std::time::Duration;

    /// Folder sementara std-only (tanpa crate tempfile): dibuat unik per
    /// test, dihapus saat guard di-drop.
    struct TestDir(PathBuf);
    impl TestDir {
        fn new(tag: &str) -> Self {
            static CTR: std::sync::atomic::AtomicU64 = std::sync::atomic::AtomicU64::new(0);
            let n = CTR.fetch_add(1, std::sync::atomic::Ordering::Relaxed);
            let p = std::env::temp_dir().join(format!(
                "bmachine-explorer-test-{}-{}-{}",
                tag,
                std::process::id(),
                n
            ));
            fs::create_dir_all(&p).unwrap();
            TestDir(p)
        }
        fn path(&self) -> &Path {
            &self.0
        }
    }
    impl Drop for TestDir {
        fn drop(&mut self) {
            let _ = fs::remove_dir_all(&self.0);
        }
    }

    fn fixture() -> (TestDir, Vec<FsItem>) {
        let d = TestDir::new("fixture");
        let root = d.path();
        fs::create_dir(root.join("Sekolah 2")).unwrap();
        fs::create_dir(root.join("Sekolah 10")).unwrap();
        fs::create_dir(root.join("sekolah 1")).unwrap();
        fs::write(root.join("b.jpg"), vec![0u8; 2048]).unwrap();
        fs::write(root.join("a.txt"), b"halo").unwrap();
        fs::write(root.join("A10.txt"), b"x").unwrap();
        fs::write(root.join("A2.txt"), b"xx").unwrap();
        #[cfg(unix)]
        std::os::unix::fs::symlink(root.join("a.txt"), root.join("link.txt")).unwrap();
        let items = read_folder(root, false);
        (d, items)
    }

    #[test]
    fn natural_sort_and_kind_order() {
        let (_d, items) = fixture();
        let names: Vec<&str> = items.iter().map(|i| i.name.as_str()).collect();
        // Folder dulu (natural), lalu link, lalu file (natural).
        assert_eq!(names[0], "sekolah 1");
        assert_eq!(names[1], "Sekolah 2");
        assert_eq!(names[2], "Sekolah 10");
        #[cfg(unix)]
        assert!(names.contains(&"link.txt"));
        #[cfg(not(unix))]
        assert!(!names.contains(&"link.txt"));
        assert_eq!(*names.last().unwrap(), "b.jpg");
        // A2 sebelum A10 (natural).
        let pos2 = names.iter().position(|n| *n == "A2.txt").unwrap();
        let pos10 = names.iter().position(|n| *n == "A10.txt").unwrap();
        assert!(pos2 < pos10);
    }

    #[test]
    fn orders_match_generator_rules() {
        let (_d, items) = fixture();
        let o = compute_orders(&items);
        // name-desc: balik tiap kelompok jenis, folder tetap di depan.
        let desc_names: Vec<&str> = o
            .name_desc
            .iter()
            .map(|&i| items[i as usize].name.as_str())
            .collect();
        assert_eq!(desc_names[0], "Sekolah 10");
        assert_eq!(desc_names[1], "Sekolah 2");
        assert_eq!(desc_names[2], "sekolah 1");
        // type-asc: .jpg sebelum .txt di dalam kelompok file.
        let type_names: Vec<&str> = o
            .type_asc
            .iter()
            .map(|&i| items[i as usize].name.as_str())
            .collect();
        let jpg = type_names.iter().position(|n| *n == "b.jpg").unwrap();
        let txt = type_names.iter().position(|n| *n == "a.txt").unwrap();
        assert!(jpg < txt);
        // Group Type headers: "Folders", "Shortcut", "JPG Files", "TXT Files".
        assert!(o.grp_type_hdr.contains(&"Folders".to_string()));
        assert!(o.grp_type_hdr.contains(&"JPG Files".to_string()));
        assert!(o.grp_type_hdr.contains(&"TXT Files".to_string()));
        // Group Date: semua file baru -> bucket "Today" di depan.
        assert_eq!(o.grp_date_hdr[0], "Today");
        // Split 2 kolom: grup TERBESAR di kiri, sisanya di kanan.
        // Grup terkunci = Folder / ekstensi (bukan per item). Di
        // Windows jumlah .txt lebih sedikit (tanpa "link.txt"), jadi
        // pemenangnya bisa "Folder" — jangan kunci ke satu ekstensi.
        let key = |i: &FsItem| {
            if i.kind == "folder" {
                "Folder".to_string()
            } else {
                i.ext.to_lowercase()
            }
        };
        let mut grp: HashMap<String, usize> = HashMap::new();
        for i in &items {
            *grp.entry(key(i)).or_default() += 1;
        }
        let max_group = grp.values().copied().max().unwrap();
        assert_eq!(o.split_l.len(), max_group);
        assert_eq!(o.split_l.len() + o.split_r.len(), items.len());
        let lkey = key(&items[o.split_l[0] as usize]);
        assert!(o
            .split_l
            .iter()
            .all(|&i| key(&items[i as usize]) == lkey));
        assert!(o
            .split_r
            .iter()
            .all(|&i| key(&items[i as usize]) != lkey));
    }

    #[test]
    fn format_size_cases() {
        assert_eq!(format_size(0), "0 B");
        assert_eq!(format_size(512), "512 B");
        assert_eq!(format_size(1024), "1 KB");
        assert_eq!(format_size(1536), "1,5 KB");
        assert_eq!(format_size(2048), "2 KB");
        assert_eq!(format_size(5 * 1024 * 1024), "5 MB");
    }

    #[test]
    fn dedup_name_sequence() {
        let d = TestDir::new("t");
        // Aturan C# FileNameDeduplicator: nama asli dulu bila bebas.
        assert_eq!(dedup_name(d.path(), "y", ".txt"), "y.txt");
        assert_eq!(dedup_name(d.path(), "z", ""), "z");
        // Bila nama asli + " - Copy" sudah ada, lanjut ke " - Copy (2)".
        fs::write(d.path().join("x.txt"), b"").unwrap();
        fs::write(d.path().join("x - Copy.txt"), b"").unwrap();
        assert_eq!(dedup_name(d.path(), "x", ".txt"), "x - Copy (2).txt");
        // Bila hanya " - Copy" yang ada (nama asli bebas), nama asli dipakai.
        fs::write(d.path().join("w - Copy.txt"), b"").unwrap();
        assert_eq!(dedup_name(d.path(), "w", ".txt"), "w.txt");
    }

    #[test]
    fn search_recursive_finds_and_caps() {
        let d = TestDir::new("t");
        let root = d.path();
        fs::create_dir(root.join("sub")).unwrap();
        fs::write(root.join("sub").join("foto-sekolah.jpg"), b"").unwrap();
        fs::write(root.join("catatan.txt"), b"").unwrap();
        let (hits, trunc) = search_recursive(root, "sekolah", false);
        assert_eq!(hits.len(), 1);
        assert_eq!(hits[0].loc, "sub");
        assert!(!trunc);
        let (hits2, _) = search_recursive(root, "txt", false);
        assert_eq!(hits2.len(), 1);
        assert_eq!(hits2[0].kind, "file");
    }

    #[test]
    fn copy_and_delete_roundtrip() {
        let d = TestDir::new("t");
        let root = d.path();
        fs::create_dir(root.join("src")).unwrap();
        let mut f = fs::File::create(root.join("src").join("a.txt")).unwrap();
        f.write_all(b"hello").unwrap();
        drop(f);
        let cancel = Arc::new(AtomicBool::new(false));
        let paused = AtomicBool::new(false);
        let prog = Arc::new(Mutex::new(Progress::new(5)));
        copy_recursive(&root.join("src"), &root.join("dst"), &cancel, &paused, &prog).unwrap();
        assert_eq!(fs::read(root.join("dst").join("a.txt")).unwrap(), b"hello");
        delete_recursive(&root.join("dst"), &cancel, &paused, &prog).unwrap();
        assert!(!root.join("dst").exists());
    }

    // T-20 (full test 2 Des 2026, KEHILANGAN DATA): Cut lalu Paste ke
    // folder yang sama (tujuan = sumber) TIDAK BOLEH menghapus sumber.
    // Sebelum perbaikan, rename ke path yang sama gagal, copy_recursive
    // no-op, lalu delete_recursive menghapus folder kosong tanpa jejak.
    #[test]
    fn move_one_refuses_self_and_descendant() {
        let d = TestDir::new("t");
        let root = d.path();
        fs::create_dir(root.join("src")).unwrap();
        let cancel = Arc::new(AtomicBool::new(false));
        let paused = AtomicBool::new(false);
        let prog = Arc::new(Mutex::new(Progress::new(5)));
        // Pindah ke dirinya sendiri: ditolak, sumber TETAP ADA.
        let err = move_one(&root.join("src"), &root.join("src"), &cancel, &paused, &prog)
            .unwrap_err();
        assert!(err.contains("dirinya sendiri"));
        assert!(root.join("src").exists());
        // Pindah ke subfoldernya sendiri: ditolak, sumber TETAP ADA.
        let err2 = move_one(
            &root.join("src"),
            &root.join("src").join("sub"),
            &cancel,
            &paused,
            &prog,
        )
        .unwrap_err();
        assert!(err2.contains("dirinya sendiri"));
        assert!(root.join("src").exists());
        // Pindah normal tetap jalan.
        move_one(&root.join("src"), &root.join("dst"), &cancel, &paused, &prog).unwrap();
        assert!(!root.join("src").exists());
        assert!(root.join("dst").exists());
    }

    #[test]
    fn date_bucket_today() {
        let (b, days) = date_bucket(SystemTime::now());
        assert_eq!(b, "Today");
        assert_eq!(days, 0);
        let old = SystemTime::now() - Duration::from_secs(86400 * 400);
        let (b2, _) = date_bucket(old);
        assert_eq!(b2, "A long time ago");
    }

    #[test]
    fn folder_settings_key_is_base64_lowercase() {
        let k = folder_settings_key(Path::new("C:\\Data\\Sekolah\\"));
        // Base64 standar dari "c:\data\sekolah" (tanpa trailing slash).
        use base64::Engine;
        let expect = base64::engine::general_purpose::STANDARD
            .encode("c:\\data\\sekolah".as_bytes());
        assert_eq!(k, expect);
    }

    #[test]
    fn icon_for_known_types() {
        // Semua nama hasil HARUS ada di icons::ALL_ICON_NAMES (69 ikon)
        // — nama tak dikenal dirender kosong oleh SvgIcon.
        for (kind, ext, want) in [
            ("folder", "", "folder"),
            ("drive", "", "hard-drive"),
            ("link", "", "external-link"),
            ("file", ".jpg", "image"),
            ("file", ".png", "image"),
            ("file", ".psd", "palette"),
            ("file", ".mp3", "music"),
            ("file", ".mp4", "play"),
            ("file", ".pdf", "book-open"),
            ("file", ".xlsx", "grid"),
            ("file", ".pptx", "layers"),
            ("file", ".zip", "box"),
            ("file", ".exe", "settings"),
            ("file", ".py", "terminal"),
            ("file", ".txt", "file-text"),
            ("file", ".xyz-unknown", "file-text"),
        ] {
            let got = icon_for(kind, ext);
            assert_eq!(got, want, "icon_for({kind}, {ext})");
            assert!(
                crate::icons::ALL_ICON_NAMES.contains(&got),
                "ikon {got} tidak ada di registry"
            );
        }
    }

    #[test]
    fn read_folder_sets_icon_per_type() {
        let d = TestDir::new("t");
        let root = d.path();
        fs::create_dir(root.join("sub")).unwrap();
        fs::write(root.join("foto.jpg"), b"").unwrap();
        fs::write(root.join("lagu.mp3"), b"").unwrap();
        fs::write(root.join("catatan.txt"), b"").unwrap();
        let items = read_folder(root, false);
        let by_name = |n: &str| items.iter().find(|i| i.name == n).unwrap();
        assert_eq!(by_name("sub").icon, "folder");
        assert_eq!(by_name("foto.jpg").icon, "image");
        assert_eq!(by_name("lagu.mp3").icon, "music");
        assert_eq!(by_name("catatan.txt").icon, "file-text");
    }

    #[test]
    fn this_pc_drives_and_up() {
        // Linux (VM): This PC berisi "/" (+ $HOME bila beda).
        let drives = list_drives();
        assert!(!drives.is_empty());
        assert!(drives.iter().any(|d| d.kind == "drive" && d.icon == "hard-drive"));
        assert!(drives.iter().all(|d| d.is_dir));
        // Up dari root drive -> This PC; dari This PC -> mentok.
        assert_eq!(
            parent_or_this_pc(Path::new("/")),
            Some(PathBuf::from(THIS_PC))
        );
        assert_eq!(
            parent_or_this_pc(Path::new("/home/x")),
            Some(PathBuf::from("/home"))
        );
        assert_eq!(parent_or_this_pc(Path::new(THIS_PC)), None);
        assert!(is_this_pc(Path::new(THIS_PC)));
    }

    #[test]
    fn crumbs_linux_and_unc() {
        let c = compute_crumbs(Path::new("/home/abeng/data"));
        assert_eq!(c[0], ("This PC".to_string(), THIS_PC.to_string()));
        assert_eq!(c[1], ("/".to_string(), "/".to_string()));
        assert_eq!(c[2], ("home".to_string(), "/home".to_string()));
        assert_eq!(c[4], ("data".to_string(), "/home/abeng/data".to_string()));
        // UNC: server\share jadi satu crumb pertama (ala C#).
        let u = compute_crumbs(Path::new("\\\\delapanmataair\\Editor 5\\a"));
        assert_eq!(u[1].0, "delapanmataair\\Editor 5");
        assert_eq!(u[2], ("a".to_string(), "\\\\delapanmataair\\Editor 5\\a".to_string()));
        // This PC sendiri: hanya satu crumb.
        assert_eq!(compute_crumbs(Path::new(THIS_PC)).len(), 1);
    }

    #[test]
    fn grouped_orders_include_drives() {
        // Regresi 1 Des 2026: This PC tampil kosong di overlay saat
        // Group = Date/Type — drive tidak punya bucket tanggal dan
        // bukan folder/link/file, jadi tidak masuk grup mana pun.
        let drives = list_drives();
        assert!(!drives.is_empty());
        let o = compute_orders(&drives);
        assert_eq!(o.grp_date.len(), drives.len());
        assert_eq!(o.grp_date_hdr[0], "Drives");
        assert_eq!(o.grp_type.len(), drives.len());
        assert_eq!(o.grp_type_hdr[0], "Drives");
        // Sort biasa tetap memuat drive (kind_rank drive = 2).
        assert_eq!(o.name_asc.len(), drives.len());
        assert_eq!(o.date_asc.len(), drives.len());
        assert_eq!(o.type_asc.len(), drives.len());
    }

    #[test]
    fn hidden_files_filtered() {
        let d = TestDir::new("t");
        fs::write(d.path().join(".hidden"), b"").unwrap();
        fs::write(d.path().join("visible.txt"), b"").unwrap();
        assert_eq!(read_folder(d.path(), false).len(), 1);
        assert_eq!(read_folder(d.path(), true).len(), 2);
    }

    #[test]
    fn search_streaming_batches_cover_all_hits() {
        let d = TestDir::new("t");
        let root = d.path();
        fs::create_dir(root.join("sub")).unwrap();
        for n in ["a1.txt", "a2.txt", "a3.txt", "b.txt"] {
            fs::write(root.join(n), b"x").unwrap();
        }
        fs::write(root.join("sub").join("a4.txt"), b"x").unwrap();
        let (all, trunc) = search_recursive(root, "a", false);
        assert!(!trunc);
        assert_eq!(all.len(), 4);
        // Streaming batch=2: 2 batch isi + 1 batch akhir (bisa kosong).
        let mut got: Vec<SearchHit> = Vec::new();
        let mut dones = 0;
        let mut batches = 0;
        search_recursive_streaming(root, "a", false, 2, |b, done, t| {
            assert!(!t);
            batches += 1;
            if done {
                dones += 1;
            }
            got.extend_from_slice(b);
            true
        });
        assert_eq!(dones, 1);
        assert!(batches >= 2);
        let mut got_paths: Vec<_> = got.iter().map(|h| h.path.clone()).collect();
        let mut all_paths: Vec<_> = all.iter().map(|h| h.path.clone()).collect();
        got_paths.sort();
        all_paths.sort();
        assert_eq!(got_paths, all_paths);
        // Berhenti lebih awal: callback false -> tidak ada batch akhir.
        let mut early_batches = 0;
        let mut early_done = false;
        search_recursive_streaming(root, "a", false, 1, |_, done, _| {
            early_batches += 1;
            if done {
                early_done = true;
            }
            false
        });
        assert_eq!(early_batches, 1);
        assert!(!early_done);
    }

    #[test]
    fn search_sort_respects_sort_and_group() {
        let d = TestDir::new("t");
        let root = d.path();
        fs::create_dir(root.join("dir-a")).unwrap();
        fs::write(root.join("zebra.txt"), b"x").unwrap();
        fs::write(root.join("apel.jpg"), b"x").unwrap();
        fs::write(root.join("mangga.txt"), b"x").unwrap();
        let (mut hits, _) = search_recursive(root, "", false);
        // Sort Name asc (default): folder dulu, lalu file name-asc.
        let h = sort_search_hits(&mut hits, "Name", false, "None");
        assert!(h.iter().all(|x| x.is_empty()));
        assert_eq!(hits[0].name, "dir-a");
        assert_eq!(hits[1].name, "apel.jpg");
        // Sort Type: .jpg sebelum .txt di kelompok file.
        let (mut hits2, _) = search_recursive(root, "", false);
        sort_search_hits(&mut hits2, "Type", false, "None");
        let jpg = hits2.iter().position(|x| x.name == "apel.jpg").unwrap();
        let txt = hits2.iter().position(|x| x.name == "zebra.txt").unwrap();
        assert!(jpg < txt);
        // Group Type: header sejajar — "Folders" di awal, "JPG Files"
        // sebelum "TXT Files".
        let (mut hits3, _) = search_recursive(root, "", false);
        let h3 = sort_search_hits(&mut hits3, "Name", false, "Type");
        assert_eq!(h3[0], "Folders");
        assert!(h3.contains(&"JPG Files".to_string()));
        assert!(h3.contains(&"TXT Files".to_string()));
        let jpg_h = h3.iter().position(|x| x == "JPG Files").unwrap();
        let txt_h = h3.iter().position(|x| x == "TXT Files").unwrap();
        assert!(jpg_h < txt_h);
        // Group Date: semua baru -> header "Today" di awal.
        let (mut hits4, _) = search_recursive(root, "", false);
        let h4 = sort_search_hits(&mut hits4, "Name", false, "Date");
        assert_eq!(h4[0], "Today");
        // Desc Name: balik tiap kelompok — file pertama = zebra.txt.
        let (mut hits5, _) = search_recursive(root, "", false);
        sort_search_hits(&mut hits5, "Name", true, "None");
        let files: Vec<&str> = hits5
            .iter()
            .filter(|x| x.kind == "file")
            .map(|x| x.name.as_str())
            .collect();
        assert_eq!(files[0], "zebra.txt");
        assert_eq!(*files.last().unwrap(), "apel.jpg");
    }

    #[test]
    fn dir_watcher_detects_create_and_delete() {
        let d = TestDir::new("t");
        let mut w = DirWatcher::new();
        w.watch(d.path());
        // Baseline: belum ada perubahan.
        std::thread::sleep(Duration::from_millis(100));
        assert!(!w.take_changed());
        // Buat file -> terdeteksi (inotify / fingerprint 500ms).
        fs::write(d.path().join("baru.txt"), b"x").unwrap();
        let mut seen = false;
        for _ in 0..30 {
            std::thread::sleep(Duration::from_millis(100));
            if w.take_changed() {
                seen = true;
                break;
            }
        }
        assert!(seen, "watcher tidak mendeteksi file baru");
        // Hapus file -> terdeteksi juga.
        fs::remove_file(d.path().join("baru.txt")).unwrap();
        let mut seen2 = false;
        for _ in 0..30 {
            std::thread::sleep(Duration::from_millis(100));
            if w.take_changed() {
                seen2 = true;
                break;
            }
        }
        assert!(seen2, "watcher tidak mendeteksi file terhapus");
        // Ganti folder yang diawasi -> baseline baru, tidak ada flag.
        let d2 = TestDir::new("t2");
        w.watch(d2.path());
        std::thread::sleep(Duration::from_millis(700));
        assert!(!w.take_changed());
        w.stop();
    }

    #[test]
    fn preview_image_loads_small_png_and_rejects_text() {
        let d = TestDir::new("t");
        // PNG 8x8 merah via crate image (fitur png aktif).
        let img = image::RgbImage::from_pixel(8, 8, image::Rgb([255u8, 0, 0]));
        let p = d.path().join("foto.png");
        img.save(&p).unwrap();
        let loaded = load_preview_image(&p);
        assert!(loaded.is_some());
        let im = loaded.unwrap();
        assert_eq!(im.size().width, 8);
        assert_eq!(im.size().height, 8);
        // .txt bukan gambar -> None; file hilang -> None.
        let t = d.path().join("catatan.txt");
        fs::write(&t, b"halo").unwrap();
        assert!(load_preview_image(&t).is_none());
        assert!(load_preview_image(&d.path().join("tidak-ada.jpg")).is_none());
        assert!(is_image_ext(".jpg"));
        assert!(is_image_ext(".png"));
        assert!(!is_image_ext(".txt"));
        assert!(!is_image_ext(".docx"));
    }
}
