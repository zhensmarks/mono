//! Scan pintar ala Master Creator — port dari bytecode master_creator
//! (`dma_app_pyside_6 2.26.25`, dibaca via `mc_dis_local.py`, Python 3.13;
//! studi di `~/workspace/master-creator-study/`).
//!
//! Master Creator adalah PATOKAN (abeng, 29 Nov 2026): semua pola kata
//! kunci + urutan cek di bawah = PERSIS dari disassembly. Penyimpangan
//! yang disengaja (dicatat di PERUBAHAN.md):
//! - Regex ditulis tangan (tanpa crate regex — build offline).
//!   `PL(A)?K(A|E)?T` dicocokkan manual.
//! - Sort kelas memakai `natural_cmp` (batch.rs); lambda sort MC tidak
//!   terekstrak utuh dari bytecode.
//! - `scan_targets` diadaptasi ke baris Daftar via
//!   `batch::select_automation_rows` (MC membuang folder tak bernomor
//!   bila ada yang bernomor; bila tak ada yang bernomor, MC memproses
//!   root sebagai satu target yang kelas-kelasnya = subfolder sekolah).
//! - **Pemisah nomor prefix + underscore `_`** (abeng, 29 Nov 2026,
//!   "ubah saja"): MC hanya kenal `.` `,` `)` — port ini menerima
//!   `_` juga, supaya folder gaya abeng "26_TK..." ikut bernomor.

use std::path::{Path, PathBuf};

use crate::batch::natural_cmp;

// ---------------------------------------------------------------------------
// 1. Parse nomor prefix — MC `_automation_parse_prefix_number`
//    (regex `^\s*(\d{1,4})\s*[\.,\)]\s*`, `re.match`).
//    "26. TK..." → 26; "26) ..." → 26; "26, ..." → 26.
//    PENYIMPANGAN dari MC (abeng, 29 Nov 2026, "ubah saja"):
//    underscore `_` juga diterima sebagai pemisah — "26_TK..." → 26.
//    "26 TK..." / "12345. ..." / "2026-2027" → None (TIDAK cocok).
// ---------------------------------------------------------------------------

/// Parse nomor prefix dari nama folder ala MC. `None` = tidak ada
/// nomor (atau gagal parse — MC mengembalikan None juga saat exception).
pub fn parse_prefix_number(name: &str) -> Option<u32> {
    let b = name.as_bytes();
    let mut i = 0usize;
    while i < b.len() && (b[i] as char).is_ascii_whitespace() {
        i += 1;
    }
    let ds = i;
    while i < b.len() && b[i].is_ascii_digit() && i - ds < 4 {
        i += 1;
    }
    let nd = i - ds;
    if nd == 0 {
        return None;
    }
    // Regex backtracking: coba 4 digit dulu, lalu 3, 2, 1 — tiap
    // percobaan: lewati spasi, lalu SATU pemisah `.` `,` `)` `_` wajib
    // ("_" = penyimpangan dari MC, abeng 29 Nov 2026 "ubah saja").
    for take in (1..=nd).rev() {
        let mut j = ds + take;
        while j < b.len() && (b[j] as char).is_ascii_whitespace() {
            j += 1;
        }
        if j < b.len()
            && (b[j] == b'.' || b[j] == b',' || b[j] == b')' || b[j] == b'_')
        {
            return name[ds..ds + take].parse::<u32>().ok();
        }
    }
    None
}

// ---------------------------------------------------------------------------
// 2. Deteksi jenis — MC `_automation_detect_kind` (urutan cek PERSIS).
//    `up` = nama folder uppercase; semua cek = substring `in`.
// ---------------------------------------------------------------------------

#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash)]
pub enum McKind {
    Sporty,
    NonReg,
    Bersama,
    Wisuda,
    Profesi,
    FreeSekolah,
    PasFoto,
    Plakat,
    Mendali,
    BoxPensil,
    Hanging,
    Unknown,
}

impl McKind {
    /// Label persis seperti string kembalian MC.
    pub fn label(&self) -> &'static str {
        match self {
            McKind::Sporty => "SPORTY",
            McKind::NonReg => "NON_REG",
            McKind::Bersama => "BERSAMA",
            McKind::Wisuda => "WISUDA",
            McKind::Profesi => "PROFESI",
            McKind::FreeSekolah => "FREE_SEKOLAH",
            McKind::PasFoto => "PAS_FOTO",
            McKind::Plakat => "PLAKAT",
            McKind::Mendali => "MENDALI",
            McKind::BoxPensil => "BOX_PENSIL",
            McKind::Hanging => "HANGING",
            McKind::Unknown => "UNKNOWN",
        }
    }

    /// Kebalikan `label` — baca kembali label yang tersimpan di cache
    /// (baris fallback / cache lama). Label tak dikenal → Unknown.
    pub fn from_label(s: &str) -> McKind {
        match s.to_ascii_uppercase().as_str() {
            "SPORTY" => McKind::Sporty,
            "NON_REG" => McKind::NonReg,
            "BERSAMA" => McKind::Bersama,
            "WISUDA" => McKind::Wisuda,
            "PROFESI" => McKind::Profesi,
            "FREE_SEKOLAH" => McKind::FreeSekolah,
            "PAS_FOTO" => McKind::PasFoto,
            "PLAKAT" => McKind::Plakat,
            "MENDALI" => McKind::Mendali,
            "BOX_PENSIL" => McKind::BoxPensil,
            "HANGING" => McKind::Hanging,
            _ => McKind::Unknown,
        }
    }
}

fn contains_any(up: &str, keys: &[&str]) -> bool {
    keys.iter().any(|k| up.contains(k))
}

/// Cocokkan regex MC `PL(A)?K(A|E)?T` (substring, tanpa anchor):
/// "PL" + "A" opsional + "K" + "A"/"E" opsional + "T".
fn matches_plakat_re(up: &str) -> bool {
    let b = up.as_bytes();
    let mut i = 0usize;
    while i + 1 < b.len() {
        if b[i] == b'P' && b[i + 1] == b'L' {
            let mut j = i + 2;
            if j < b.len() && b[j] == b'A' {
                j += 1;
            }
            if j < b.len() && b[j] == b'K' {
                j += 1;
                if j < b.len() && (b[j] == b'A' || b[j] == b'E') {
                    j += 1;
                }
                if j < b.len() && b[j] == b'T' {
                    return true;
                }
            }
        }
        i += 1;
    }
    false
}

/// Deteksi jenis dari nama folder — urutan cek PERSIS MC:
/// SPORTY → NON_REG → BERSAMA → WISUDA → PROFESI → FREE_SEKOLAH →
/// PAS_FOTO → PLAKAT → MENDALI → BOX_PENSIL → HANGING → UNKNOWN.
pub fn detect_kind(folder_name: &str) -> McKind {
    let up = folder_name.to_ascii_uppercase();
    if up.contains("SPORTY") || up.contains("SPOTRY") {
        return McKind::Sporty;
    }
    if up.contains("NON REG") || up.contains("NONREG") || up.contains("NON-REG") {
        return McKind::NonReg;
    }
    if contains_any(&up, &["BERSAMA", "ANGKATAN", "POSTER", "KALENDER"]) {
        return McKind::Bersama;
    }
    if contains_any(&up, &["WISUDA", "WISHUDA", "WSD", "MANASIK", "MSK"]) {
        return McKind::Wisuda;
    }
    if contains_any(&up, &["PROFESI", "OB PROFESI", "OB"]) {
        return McKind::Profesi;
    }
    if up.contains("FREE")
        && contains_any(&up, &["SEKOLAH", "SEKOALAH", "SEKOLA", "SEKOL", "SEKO"])
    {
        return McKind::FreeSekolah;
    }
    if up.contains("PAS") && contains_any(&up, &["FOTO", "PHOTO", "POTO"]) {
        return McKind::PasFoto;
    }
    if up.contains("PLAKAT")
        || up.contains("PLAKET")
        || up.contains("PLKAT")
        || up.contains("PLAKT")
        || matches_plakat_re(&up)
    {
        return McKind::Plakat;
    }
    if up.contains("MEDALI") || up.contains("MENDALI") {
        return McKind::Mendali;
    }
    if up.contains("BOX")
        && (up.contains("PENSIL")
            || up.contains("PENCIL")
            || up.contains("PENSI")
            || up.contains("PENC"))
    {
        return McKind::BoxPensil;
    }
    if up.contains("HANGING") || up.contains("HANGEN") || up.contains("HANGIN") {
        return McKind::Hanging;
    }
    McKind::Unknown
}

// ---------------------------------------------------------------------------
// 3. Scan target — MC `_automation_scan_targets` (PERSIS).
//    Direktori saja; bernomor diurutkan naik; bila TIDAK ADA yang
//    bernomor → satu target = root itu sendiri. Folder tak bernomor
//    DIBUANG bila ada yang bernomor (MC: `others` tidak dipakai).
// ---------------------------------------------------------------------------

#[derive(Debug, Clone)]
pub struct ScanTarget {
    pub name: String,
    pub path: PathBuf,
    pub number: Option<u32>,
    pub kind: McKind,
}

pub fn scan_targets(root_dir: &Path) -> Vec<ScanTarget> {
    if !root_dir.is_dir() {
        return Vec::new();
    }
    let mut subfolders: Vec<String> = Vec::new();
    if let Ok(rd) = std::fs::read_dir(root_dir) {
        for e in rd.flatten() {
            let name = e.file_name().to_string_lossy().into_owned();
            if e.file_type().map(|t| t.is_dir()).unwrap_or(false) {
                subfolders.push(name);
            }
        }
    }
    let mut numbered: Vec<(u32, String)> = Vec::new();
    for f in subfolders {
        if let Some(n) = parse_prefix_number(&f) {
            numbered.push((n, f));
        }
        // MC: tak bernomor → `others` (tidak dipakai di `ordered`).
    }
    if !numbered.is_empty() {
        numbered.sort_by_key(|(n, _)| *n);
        return numbered
            .into_iter()
            .map(|(n, f)| {
                let kind = detect_kind(&f);
                ScanTarget { path: root_dir.join(&f), name: f, number: Some(n), kind }
            })
            .collect();
    }
    // Fallback MC: root sendiri jadi satu target.
    let name = root_dir
        .file_name()
        .map(|n| n.to_string_lossy().into_owned())
        .unwrap_or_else(|| root_dir.to_string_lossy().into_owned());
    let kind = detect_kind(&name);
    vec![ScanTarget { name, path: root_dir.to_path_buf(), number: None, kind }]
}

// ---------------------------------------------------------------------------
// 4. Kategori utama + folder utama + kelas — MC
//    `_automation_detect_primary_category` /
//    `_automation_detect_primary_folder` /
//    `_automation_detect_primary_classes` (PERSIS).
// ---------------------------------------------------------------------------

/// Kategori utama dari daftar target (nama target pertama yang cocok):
/// "MANASIK" | "WISUDA" | "PROFESI" | "" (SPORTY → PROFESI, seperti MC).
pub fn detect_primary_category(targets: &[ScanTarget]) -> &'static str {
    for t in targets {
        let up = t.name.to_ascii_uppercase();
        if up.contains("MANASIK") || up.contains("MSK") {
            return "MANASIK";
        }
        if up.contains("WISUDA") || up.contains("WISHUDA") || up.contains("WSD") {
            return "WISUDA";
        }
        if up.contains("PROFESI") || up.contains("OB PROFESI") || up.trim() == "OB" {
            return "PROFESI";
        }
        if up.contains("SPORTY") || up.contains("SPOTRY") {
            return "PROFESI";
        }
    }
    ""
}

/// Folder utama: target pertama yang jenisnya WISUDA/PROFESI/SPORTY;
/// bila tidak ada → target pertama; bila daftar kosong → None.
pub fn detect_primary_folder(targets: &[ScanTarget]) -> Option<usize> {
    for (i, t) in targets.iter().enumerate() {
        if matches!(t.kind, McKind::Wisuda | McKind::Profesi | McKind::Sporty) {
            return Some(i);
        }
    }
    if targets.is_empty() {
        None
    } else {
        Some(0)
    }
}

/// Apakah nama subfolder "seperti kelas" (MC `is_class_like_name`):
/// mengandung KELAS/KLS/KELOMPOK/KLP/GROUP/GRUP/ROMBEL.
pub fn is_class_like_name(name: &str) -> bool {
    let u = name.trim().to_ascii_uppercase();
    if u.is_empty() {
        return false;
    }
    ["KELAS", "KLS", "KELOMPOK", "KLP", "GROUP", "GRUP", "ROMBEL"]
        .iter()
        .any(|k| u.contains(k))
}

/// Apakah subfolder diabaikan sebagai kelas (MC `is_ignored`): kosong,
/// diawali '.' / '#', bernama NOTE/NOTES, atau mengandung
/// MASTER/PSD/TEMPLATE/BAHAN/HASIL/OUTPUT/EXPORT.
pub fn is_ignored_name(name: &str) -> bool {
    let u = name.trim().to_ascii_uppercase();
    if u.is_empty() {
        return true;
    }
    if u.starts_with('.') || u.starts_with('#') {
        return true;
    }
    if u == "NOTE" || u == "NOTES" {
        return true;
    }
    ["MASTER", "PSD", "TEMPLATE", "BAHAN", "HASIL", "OUTPUT", "EXPORT"]
        .iter()
        .any(|k| u.contains(k))
}

/// Deteksi subfolder kelas dari folder utama (MC PERSIS):
/// - PROFESI + ada kelas → hanya yang "seperti kelas", urut natural;
///   bila tidak ada yang seperti kelas → [].
/// - Satu-satunya subfolder bernama FOTO/PHOTO/JPG/JPEG/PNG → [].
/// - Selain itu → semua subfolder tak-diabaikan, urut natural.
pub fn detect_primary_classes(primary_folder_path: &Path, category: &str) -> Vec<String> {
    if !primary_folder_path.is_dir() {
        return Vec::new();
    }
    let mut subdirs: Vec<String> = Vec::new();
    if let Ok(rd) = std::fs::read_dir(primary_folder_path) {
        for e in rd.flatten() {
            let name = e.file_name().to_string_lossy().into_owned();
            if e.file_type().map(|t| t.is_dir()).unwrap_or(false) {
                subdirs.push(name);
            }
        }
    }
    let mut kelas: Vec<String> =
        subdirs.into_iter().filter(|d| !is_ignored_name(d)).collect();
    let primary_cat = category.trim().to_ascii_uppercase();
    if primary_cat == "PROFESI" && !kelas.is_empty() {
        let kelas_like: Vec<String> =
            kelas.into_iter().filter(|d| is_class_like_name(d)).collect();
        if !kelas_like.is_empty() {
            let mut v = kelas_like;
            v.sort_by(|a, b| natural_cmp(a, b));
            return v;
        }
        return Vec::new();
    }
    if kelas.len() == 1 {
        let only = kelas[0].trim().to_ascii_uppercase();
        if matches!(only.as_str(), "FOTO" | "PHOTO" | "JPG" | "JPEG" | "PNG") {
            return Vec::new();
        }
    }
    kelas.sort_by(|a, b| natural_cmp(a, b));
    kelas
}

/// Ringkasan satu set target: kategori + folder utama + kelas-kelas.
#[derive(Debug, Clone, Default)]
pub struct ScanSummary {
    pub category: String,
    pub primary_name: String,
    pub primary_path: String,
    pub classes: Vec<String>,
}

pub fn summarize_targets(targets: &[ScanTarget]) -> ScanSummary {
    let category = detect_primary_category(targets);
    let (primary_name, primary_path) = match detect_primary_folder(targets) {
        Some(i) => (targets[i].name.clone(), targets[i].path.clone()),
        None => (String::new(), PathBuf::new()),
    };
    let classes = if primary_path.as_os_str().is_empty() {
        Vec::new()
    } else {
        detect_primary_classes(&primary_path, category)
    };
    ScanSummary {
        category: category.to_string(),
        primary_name,
        primary_path: primary_path.to_string_lossy().into_owned(),
        classes,
    }
}

// ---------------------------------------------------------------------------
// 5. NOTE folder — MC `_automation_collect_note_text` (PERSIS).
//    Jalan rekursif; file dibaca bila ekstensi .txt/.text/.md/.rtf
//    (nama apa pun) ATAU tanpa ekstensi dengan nama NOTE/NOTES/BACA/
//    BACAA atau diawali NOTE/TIPE/TP. Isi (UTF-8 lossy) + nama file
//    digabung '\n'. File tak terbaca dilewati diam-diam.
// ---------------------------------------------------------------------------

fn note_file_parts(name: &str) -> (String, String) {
    // Python splitext: ".txt" → (".txt", ""); "NOTE" → ("NOTE", "").
    match name.rfind('.') {
        Some(i) if i > 0 => (name[..i].to_string(), name[i..].to_ascii_lowercase()),
        _ => (name.to_string(), String::new()),
    }
}

fn is_note_file(name: &str) -> bool {
    let (base, ext) = note_file_parts(name);
    let is_text_ext = matches!(ext.as_str(), ".txt" | ".text" | ".md" | ".rtf");
    if is_text_ext {
        return true;
    }
    if ext.is_empty() {
        let ubase = base.to_ascii_uppercase();
        return matches!(ubase.as_str(), "NOTE" | "NOTES" | "BACA" | "BACAA")
            || ubase.starts_with("NOTE")
            || ubase.starts_with("TIPE")
            || ubase.starts_with("TP");
    }
    false
}

/// Kumpulkan isi NOTE dari satu folder (rekursif), ala MC.
pub fn collect_note_text(folder: &Path) -> String {
    if !folder.is_dir() {
        return String::new();
    }
    let mut blob_parts: Vec<String> = Vec::new();
    let mut stack: Vec<PathBuf> = vec![folder.to_path_buf()];
    while let Some(dir) = stack.pop() {
        let Ok(rd) = std::fs::read_dir(&dir) else {
            continue;
        };
        for e in rd.flatten() {
            let name = e.file_name().to_string_lossy().into_owned();
            let ft = match e.file_type() {
                Ok(t) => t,
                Err(_) => continue,
            };
            if ft.is_dir() {
                stack.push(e.path());
                continue;
            }
            if !ft.is_file() || !is_note_file(&name) {
                continue;
            }
            let Ok(bytes) = std::fs::read(e.path()) else {
                continue;
            };
            let txt = String::from_utf8_lossy(&bytes).into_owned();
            if !txt.trim().is_empty() {
                blob_parts.push(txt);
            }
            blob_parts.push(name);
        }
    }
    blob_parts.join("\n")
}

// ---------------------------------------------------------------------------
// 6. Kode dari NOTE — MC `_nonreg_extract_codes` (PERSIS).
//    Blob di-uppercase dulu (jadi pencocokan tak peka huruf):
//    TIPE/WSD/MSK + angka 1-3 digit; kode bersama (ATN/BWL/...)
//    + ukuran opsional (8R/10RP/A3) + angka 3 digit.
// ---------------------------------------------------------------------------

#[derive(Debug, Clone, Default, PartialEq)]
pub struct NoteCodes {
    pub tipe: Vec<u32>,
    pub wsd: Vec<u32>,
    pub msk: Vec<u32>,
    pub bersama: Vec<String>,
}

fn is_word_char(c: char) -> bool {
    c.is_ascii_alphanumeric() || c == '_'
}

/// Cari `\bKEY\s*[-_. ]*\s*(\d{1,3})\b` di teks (sudah uppercase).
/// `\b` = batas kata Python (\w = [A-Za-z0-9_]).
fn find_numbered_codes(text: &str, key: &str) -> Vec<u32> {
    let mut out: Vec<u32> = Vec::new();
    let b = text.as_bytes();
    let kb = key.as_bytes();
    let mut i = 0usize;
    while i + kb.len() <= b.len() {
        if &b[i..i + kb.len()] == kb {
            let prev_ok = i == 0 || !is_word_char(b[i - 1] as char);
            if prev_ok {
                let mut j = i + kb.len();
                while j < b.len() && (b[j] as char).is_ascii_whitespace() {
                    j += 1;
                }
                while j < b.len() && (b[j] == b'-' || b[j] == b'_' || b[j] == b'.' || b[j] == b' ')
                {
                    j += 1;
                }
                while j < b.len() && (b[j] as char).is_ascii_whitespace() {
                    j += 1;
                }
                let ds = j;
                while j < b.len() && b[j].is_ascii_digit() && j - ds < 3 {
                    j += 1;
                }
                let nd = j - ds;
                if nd > 0 {
                    let next_ok = j >= b.len() || !is_word_char(b[j] as char);
                    if next_ok {
                        if let Ok(n) = text[ds..j].parse::<u32>() {
                            out.push(n);
                        }
                    }
                }
                i = j.max(i + 1);
                continue;
            }
        }
        i += 1;
    }
    out
}

const BERSAMA_CODES: &[&str] = &[
    "ATN", "BWL", "BML", "BPL", "BWP", "BMP", "BPP", "KPL", "KPP", "KML", "KMP", "KWL", "KWP",
];

/// Cari kode bersama: `(?<![A-Za-z0-9])(CODE)(?:[^A-Za-z0-9]*(8R|10RP|A3))?[^A-Za-z0-9]*(\d{3})(?!\d)`.
/// Hasil format "BWL 8R 123" / "BWL 123" (ukuran hanya bila ada).
fn find_bersama_codes(text: &str) -> Vec<String> {
    let mut out: Vec<String> = Vec::new();
    let b = text.as_bytes();
    let mut i = 0usize;
    while i < b.len() {
        let prev_ok = i == 0 || !(b[i - 1] as char).is_ascii_alphanumeric();
        if !prev_ok {
            i += 1;
            continue;
        }
        let mut matched: Option<(&str, usize)> = None;
        for code in BERSAMA_CODES {
            let cb = code.as_bytes();
            if i + cb.len() <= b.len() && &b[i..i + cb.len()] == cb {
                matched = Some((code, i + cb.len()));
                break;
            }
        }
        let Some((code, mut j)) = matched else {
            i += 1;
            continue;
        };
        // Bagian opsional: non-alnum + ukuran (8R/10RP/A3).
        let mut size = "";
        let mut k = j;
        while k < b.len() && !(b[k] as char).is_ascii_alphanumeric() {
            k += 1;
        }
        for s in ["10RP", "8R", "A3"] {
            let sb = s.as_bytes();
            if k + sb.len() <= b.len() && &b[k..k + sb.len()] == sb {
                // Ukuran harus diikuti non-alnum / akhir (bukan digit).
                let after = k + sb.len();
                if after >= b.len() || !(b[after] as char).is_ascii_alphanumeric() {
                    size = s;
                    j = after;
                    break;
                }
            }
        }
        // Non-alnum lalu tepat 3 digit yang tidak diikuti digit.
        while j < b.len() && !(b[j] as char).is_ascii_alphanumeric() {
            j += 1;
        }
        if j + 3 <= b.len()
            && b[j..j + 3].iter().all(|c| c.is_ascii_digit())
            && (j + 3 >= b.len() || !b[j + 3].is_ascii_digit())
        {
            let num = &text[j..j + 3];
            if size.is_empty() {
                out.push(format!("{} {}", code, num));
            } else {
                out.push(format!("{} {} {}", code, size, num));
            }
            i = j + 3;
        } else {
            i += 1;
        }
    }
    out
}

/// Ekstrak kode dari isi NOTE (blob di-uppercase dulu, seperti MC).
pub fn extract_note_codes(note_blob: &str) -> NoteCodes {
    let text = note_blob.to_ascii_uppercase();
    let mut dedup = |mut v: Vec<u32>| -> Vec<u32> {
        let mut seen = std::collections::HashSet::new();
        v.retain(|n| seen.insert(*n));
        v
    };
    let mut bersama = find_bersama_codes(&text);
    {
        let mut seen = std::collections::HashSet::new();
        bersama.retain(|c| seen.insert(c.clone()));
    }
    NoteCodes {
        tipe: dedup(find_numbered_codes(&text, "TIPE")),
        wsd: dedup(find_numbered_codes(&text, "WSD")),
        msk: dedup(find_numbered_codes(&text, "MSK")),
        bersama,
    }
}

/// Format kode untuk tampil di Daftar: "TIPE 12, WSD 3, BWL 8R 123".
/// "" bila tidak ada kode sama sekali.
pub fn format_note_codes(codes: &NoteCodes) -> String {
    let mut parts: Vec<String> = Vec::new();
    for n in &codes.tipe {
        parts.push(format!("TIPE {}", n));
    }
    for n in &codes.wsd {
        parts.push(format!("WSD {}", n));
    }
    for n in &codes.msk {
        parts.push(format!("MSK {}", n));
    }
    for c in &codes.bersama {
        parts.push(c.clone());
    }
    parts.join(", ")
}

// ---------------------------------------------------------------------------
// 7. Cari PSD master — MC `_automation_find_best_psd_by_number` (PERSIS).
//    Jalan rekursif; skor nama: varian ["-N","_N"," N","(N)","N"]
//    → 50-5*i (cocok pertama saja) + 10 per token must_contain.
//    Menang bila skor > 0 (terbaik, seri = yang pertama ketemu).
// ---------------------------------------------------------------------------

/// Format nomor jadi 3 digit ala MC (`num3`): 5 → "005", 1234 → "1234".
pub fn num3_str(n: u32) -> String {
    format!("{:03}", n)
}

fn psd_score(name: &str, num3: &str, must_contain: &[&str]) -> i32 {
    let u = name.to_ascii_uppercase();
    let mut s = 0i32;
    let variants = [
        format!("-{}", num3),
        format!("_{}", num3),
        format!(" {}", num3),
        format!("({})", num3),
        num3.to_string(),
    ];
    for (i, tok) in variants.iter().enumerate() {
        if u.contains(tok.as_str()) {
            s += 50 - (i as i32) * 5;
            break;
        }
    }
    for tok in must_contain {
        if !tok.is_empty() && u.contains(&tok.to_ascii_uppercase()) {
            s += 10;
        }
    }
    s
}

/// Cari PSD terbaik di SATU folder master. Kembalikan (path, skor);
/// ("", 0) bila tidak ada yang cocok.
pub fn find_best_psd_by_number(
    base_dir: &Path,
    num3: &str,
    must_contain: &[&str],
) -> (String, i32) {
    if !base_dir.is_dir() || num3.trim().is_empty() {
        return (String::new(), 0);
    }
    let num3 = num3.trim();
    let mut best_fp = String::new();
    let mut best_s = 0i32;
    let mut stack: Vec<PathBuf> = vec![base_dir.to_path_buf()];
    while let Some(dir) = stack.pop() {
        let Ok(rd) = std::fs::read_dir(&dir) else {
            continue;
        };
        for e in rd.flatten() {
            let name = e.file_name().to_string_lossy().into_owned();
            let ft = match e.file_type() {
                Ok(t) => t,
                Err(_) => continue,
            };
            if ft.is_dir() {
                stack.push(e.path());
                continue;
            }
            if !ft.is_file() || !name.to_ascii_lowercase().ends_with(".psd") {
                continue;
            }
            let sc = psd_score(&name, num3, must_contain);
            if sc > best_s {
                best_s = sc;
                best_fp = e.path().to_string_lossy().into_owned();
            }
        }
    }
    if best_s > 0 {
        (best_fp, best_s)
    } else {
        (String::new(), 0)
    }
}

/// Cari PSD terbaik di BEBERAPA folder master (skor tertinggi menang).
pub fn find_best_psd_in_dirs(
    dirs: &[PathBuf],
    num3: &str,
    must_contain: &[&str],
) -> String {
    let mut best = (String::new(), 0i32);
    for d in dirs {
        let (p, s) = find_best_psd_by_number(d, num3, must_contain);
        if s > best.1 {
            best = (p, s);
        }
    }
    best.0
}

/// Token wajib untuk pencocokan PSD per jenis (keputusan port — MC
/// mengisi `must_contain` per workflow pemanggilnya).
pub fn must_contain_for_kind(kind: McKind) -> Vec<&'static str> {
    match kind {
        McKind::Wisuda => vec!["WISUDA"],
        McKind::Profesi => vec!["PROFESI"],
        McKind::Sporty => vec!["SPORTY"],
        McKind::PasFoto => vec!["PAS"],
        McKind::FreeSekolah => vec!["FREE"],
        McKind::Plakat => vec!["PLAKAT"],
        McKind::Mendali => vec!["MEDALI", "MENDALI"],
        McKind::BoxPensil => vec!["BOX"],
        McKind::Hanging => vec!["HANGING"],
        McKind::Bersama => vec!["BERSAMA"],
        McKind::NonReg | McKind::Unknown => vec![],
    }
}

// ---------------------------------------------------------------------------
// 8. Dispatch script per jenis (keputusan port — MC punya alur copy
//    per jenis di dalam aplikasinya; di BMachine tiap jenis = satu
//    script `Scripts/Master/*.py`, fallback `buat_master.py` yang
//    generik/auto-detect). Hanya script yang ADA di `available` yang
//    dipilih; bila tidak ada yang cocok → "buat_master.py".
// ---------------------------------------------------------------------------

/// Pilih script master untuk satu folder sekolah, dari nama + jenisnya.
/// `available` = nama file script hasil `scan_master_scripts`.
pub fn kind_script_file(kind: McKind, folder_name: &str, available: &[String]) -> String {
    let up = folder_name.to_ascii_uppercase();
    let mut candidates: Vec<&str> = Vec::new();
    // MANASIK/MSK di nama → manasik.py (MC: manasik alurnya sendiri,
    // walau jenisnya terdeteksi WISUDA).
    if up.contains("MANASIK") || up.contains("MSK") {
        candidates.push("manasik.py");
    }
    match kind {
        McKind::Wisuda => candidates.push("wisuda.py"),
        McKind::Profesi | McKind::Sporty => candidates.push("profesi.py"),
        McKind::PasFoto => candidates.push("pasfoto.py"),
        McKind::Plakat => candidates.push("plakat.py"),
        McKind::Mendali => candidates.push("mendali.py"),
        McKind::BoxPensil => candidates.push("box_pensil.py"),
        McKind::Hanging => candidates.push("hanging.py"),
        McKind::Bersama => candidates.push("bersama.py"),
        _ => {}
    }
    candidates.push("buat_master.py");
    for c in candidates {
        if available.iter().any(|a| a.eq_ignore_ascii_case(c)) {
            return c.to_string();
        }
    }
    "buat_master.py".to_string()
}

// ---------------------------------------------------------------------------
// Unit tests — perilaku dicocokkan ke bytecode + regex MC yang asli.
// ---------------------------------------------------------------------------

#[cfg(test)]
mod tests {
    use super::*;
    use std::fs;

    fn tmpdir(name: &str) -> PathBuf {
        let p = std::env::temp_dir().join(format!("bmachine-mcscan-test-{}", name));
        let _ = fs::remove_dir_all(&p);
        fs::create_dir_all(&p).unwrap();
        p
    }

    fn write_file(path: &Path, content: &str) {
        if let Some(p) = path.parent() {
            fs::create_dir_all(p).unwrap();
        }
        fs::write(path, content).unwrap();
    }

    #[test]
    fn parse_prefix_number_mc_regex() {
        assert_eq!(parse_prefix_number("26. TK PUTRA AMANAH"), Some(26));
        assert_eq!(parse_prefix_number("26) TK PUTRA AMANAH"), Some(26));
        assert_eq!(parse_prefix_number("26, TK PUTRA AMANAH"), Some(26));
        assert_eq!(parse_prefix_number("  7. SDN X"), Some(7));
        assert_eq!(parse_prefix_number("1. PAS FOTO"), Some(1));
        assert_eq!(parse_prefix_number("1234. ABC"), Some(1234));
        // Penyimpangan dari MC (abeng 29 Nov 2026 "ubah saja"):
        // underscore juga pemisah nomor.
        assert_eq!(parse_prefix_number("26_TK PUTRA AMANAH (SUSULAN)"), Some(26));
        assert_eq!(parse_prefix_number("27_SDN X"), Some(27));
        // Tetap TIDAK cocok: spasi saja, 5 digit, folder tahun ("-" bukan pemisah).
        assert_eq!(parse_prefix_number("26 TK PUTRA AMANAH"), None);
        assert_eq!(parse_prefix_number("12345. ABC"), None);
        assert_eq!(parse_prefix_number("2026-2027"), None);
        assert_eq!(parse_prefix_number("02 AGUSTUS 2025"), None);
        assert_eq!(parse_prefix_number("TK PUTRA AMANAH"), None);
        assert_eq!(parse_prefix_number(""), None);
    }

    #[test]
    fn detect_kind_mc_keywords_in_order() {
        assert_eq!(detect_kind("26. TK WISUDA"), McKind::Wisuda);
        assert_eq!(detect_kind("WISHUDA 2026"), McKind::Wisuda);
        assert_eq!(detect_kind("MANASIK 2026"), McKind::Wisuda);
        assert_eq!(detect_kind("MSK 2026"), McKind::Wisuda);
        assert_eq!(detect_kind("OB PROFESI"), McKind::Profesi);
        assert_eq!(detect_kind("PROFESI"), McKind::Profesi);
        assert_eq!(detect_kind("SPORTY DAY"), McKind::Sporty);
        assert_eq!(detect_kind("SPOTRY DAY"), McKind::Sporty);
        assert_eq!(detect_kind("NON REG SEKOLAH"), McKind::NonReg);
        assert_eq!(detect_kind("NONREG"), McKind::NonReg);
        assert_eq!(detect_kind("BERSAMA ANGKATAN"), McKind::Bersama);
        assert_eq!(detect_kind("POSTER KELAS"), McKind::Bersama);
        assert_eq!(detect_kind("FREE SEKOLAH"), McKind::FreeSekolah);
        assert_eq!(detect_kind("FREE SEKOALAH"), McKind::FreeSekolah);
        assert_eq!(detect_kind("PAS FOTO"), McKind::PasFoto);
        assert_eq!(detect_kind("PAS PHOTO"), McKind::PasFoto);
        assert_eq!(detect_kind("PLAKAT"), McKind::Plakat);
        assert_eq!(detect_kind("PLAKET"), McKind::Plakat);
        assert_eq!(detect_kind("PLKT"), McKind::Plakat);
        assert_eq!(detect_kind("MEDALI"), McKind::Mendali);
        assert_eq!(detect_kind("MENDALI"), McKind::Mendali);
        assert_eq!(detect_kind("BOX PENSIL"), McKind::BoxPensil);
        assert_eq!(detect_kind("BOX PENCIL"), McKind::BoxPensil);
        assert_eq!(detect_kind("HANGING"), McKind::Hanging);
        assert_eq!(detect_kind("HANGEN"), McKind::Hanging);
        // Urutan: SPORTY menang atas WISUDA; NON_REG menang atas BERSAMA.
        assert_eq!(detect_kind("SPORTY WISUDA"), McKind::Sporty);
        assert_eq!(detect_kind("NON REG BERSAMA"), McKind::NonReg);
        // Folder tes nyata: underscore + tanpa kata kunci → UNKNOWN.
        assert_eq!(detect_kind("26_TK PUTRA AMANAH (SUSULAN)"), McKind::Unknown);
        assert_eq!(detect_kind("28_SDN BANTAR KAMBING 03"), McKind::Unknown);
        assert_eq!(detect_kind(""), McKind::Unknown);
    }

    #[test]
    fn scan_targets_numbered_sorted_others_dropped() {
        let d = tmpdir("targets");
        fs::create_dir(d.join("3. WISUDA")).unwrap();
        fs::create_dir(d.join("1. PAS FOTO")).unwrap();
        fs::create_dir(d.join("10. PROFESI")).unwrap();
        fs::create_dir(d.join("26_TK PUTRA AMANAH")).unwrap();
        fs::create_dir(d.join("LAINNYA")).unwrap();
        fs::write(d.join("file.txt"), b"x").unwrap();
        let t = scan_targets(&d);
        let names: Vec<&str> = t.iter().map(|x| x.name.as_str()).collect();
        // "26_TK..." kini ikut bernomor (underscore = pemisah, abeng 29 Nov 2026).
        assert_eq!(
            names,
            vec!["1. PAS FOTO", "3. WISUDA", "10. PROFESI", "26_TK PUTRA AMANAH"]
        );
        assert_eq!(t[0].number, Some(1));
        assert_eq!(t[1].kind, McKind::Wisuda);
        assert_eq!(t[2].kind, McKind::Profesi);
        assert_eq!(t[3].number, Some(26));
    }

    #[test]
    fn scan_targets_no_numbered_falls_back_to_root() {
        let d = tmpdir("targets2");
        fs::create_dir(d.join("TK PUTRA AMANAH")).unwrap();
        fs::create_dir(d.join("SDN X")).unwrap();
        let t = scan_targets(&d);
        assert_eq!(t.len(), 1);
        assert_eq!(t[0].path, d);
        assert_eq!(t[0].number, None);
    }

    #[test]
    fn scan_targets_missing_dir_empty() {
        assert!(scan_targets(Path::new("/tidak/ada/jalan/ini")).is_empty());
    }

    #[test]
    fn primary_category_and_folder() {
        let d = tmpdir("primary");
        let mk = |name: &str| ScanTarget {
            name: name.to_string(),
            path: d.join(name),
            number: parse_prefix_number(name),
            kind: detect_kind(name),
        };
        let t = vec![mk("1. PAS FOTO"), mk("2. WISUDA")];
        assert_eq!(detect_primary_category(&t), "WISUDA");
        assert_eq!(detect_primary_folder(&t), Some(1));
        let t2 = vec![mk("1. PAS FOTO"), mk("2. KELAS 1")];
        assert_eq!(detect_primary_category(&t2), "");
        assert_eq!(detect_primary_folder(&t2), Some(0));
        let t3 = vec![mk("MANASIK 2026")];
        assert_eq!(detect_primary_category(&t3), "MANASIK");
        let t4 = vec![mk("SPORTY DAY")];
        assert_eq!(detect_primary_category(&t4), "PROFESI");
        assert!(detect_primary_folder(&[]).is_none());
    }

    #[test]
    fn primary_classes_profesi_filters_class_like() {
        let d = tmpdir("classes");
        for n in ["KELAS 1", "KELAS 2", "FOTO", "MASTER", "NOTE", ".hidden"] {
            fs::create_dir(d.join(n)).unwrap();
        }
        fs::write(d.join("file.txt"), b"x").unwrap();
        let c = detect_primary_classes(&d, "PROFESI");
        assert_eq!(c, vec!["KELAS 1", "KELAS 2"]);
        // Bukan PROFESI: semua tak-diabaikan.
        let c2 = detect_primary_classes(&d, "WISUDA");
        assert_eq!(c2, vec!["FOTO", "KELAS 1", "KELAS 2"]);
    }

    #[test]
    fn primary_classes_single_foto_returns_empty() {
        let d = tmpdir("classes2");
        fs::create_dir(d.join("FOTO")).unwrap();
        assert!(detect_primary_classes(&d, "WISUDA").is_empty());
    }

    #[test]
    fn collect_note_text_mc_rules() {
        let d = tmpdir("notes");
        write_file(&d.join("NOTE.txt"), "TIPE 12\nWSD 3");
        write_file(&d.join("BACA"), "PLAKAT 5");
        write_file(&d.join("TIPE-7"), "isi tipe");
        write_file(&d.join("random.txt"), "semua txt dibaca");
        write_file(&d.join("foto.jpg"), "bukan teks");
        write_file(&d.join("LAIN.md"), "markdown ikut");
        let blob = collect_note_text(&d);
        assert!(blob.contains("TIPE 12"), "blob: {}", blob);
        assert!(blob.contains("PLAKAT 5"), "blob: {}", blob);
        assert!(blob.contains("semua txt dibaca"), "blob: {}", blob);
        assert!(blob.contains("markdown ikut"), "blob: {}", blob);
        assert!(!blob.contains("bukan teks"), "blob: {}", blob);
    }

    #[test]
    fn extract_note_codes_mc_patterns() {
        let codes = extract_note_codes("tipe 12, TIPE-15, wsd 3, msk 5, BWL 8R 123, KPL 456");
        assert_eq!(codes.tipe, vec![12, 15]);
        assert_eq!(codes.wsd, vec![3]);
        assert_eq!(codes.msk, vec![5]);
        assert_eq!(codes.bersama, vec!["BWL 8R 123", "KPL 456"]);
        assert_eq!(format_note_codes(&codes), "TIPE 12, TIPE 15, WSD 3, MSK 5, BWL 8R 123, KPL 456");
        let empty = extract_note_codes("tidak ada kode di sini");
        assert!(empty.tipe.is_empty() && empty.bersama.is_empty());
        assert_eq!(format_note_codes(&empty), "");
    }

    #[test]
    fn find_best_psd_scoring_mc() {
        let d = tmpdir("psd");
        write_file(&d.join("WISUDA-026.psd"), "x");
        write_file(&d.join("WISUDA 026.psd"), "x");
        write_file(&d.join("WISUDA026.psd"), "x");
        write_file(&d.join("LAIN.psd"), "x");
        write_file(&d.join("WISUDA-026.jpg"), "x");
        // "-026" (50) mengalahkan " 026" (40) dan "026" (30).
        let (p, s) = find_best_psd_by_number(&d, "026", &["WISUDA"]);
        assert!(p.ends_with("WISUDA-026.psd"), "p={}", p);
        assert_eq!(s, 60); // 50 varian + 10 must_contain
        // Tanpa must_contain yang cocok: tetap menang varian, skor 50.
        let (p2, s2) = find_best_psd_by_number(&d, "026", &["PROFESI"]);
        assert!(p2.ends_with("WISUDA-026.psd"));
        assert_eq!(s2, 50);
        // Nomor tidak ada → tidak ada pemenang.
        let (p3, s3) = find_best_psd_by_number(&d, "999", &[]);
        assert_eq!(p3, "");
        assert_eq!(s3, 0);
        // Subfolder ikut dicari (os.walk): tulis di SUB, hapus yang
        // atas, yang bawah menang.
        write_file(&d.join("SUB").join("WISUDA-026.psd"), "x");
        fs::remove_file(d.join("WISUDA-026.psd")).unwrap();
        let (p4, _) = find_best_psd_by_number(&d, "026", &["WISUDA"]);
        assert!(p4.contains("SUB"), "p4={}", p4);
    }

    #[test]
    fn num3_formats_like_python() {
        assert_eq!(num3_str(5), "005");
        assert_eq!(num3_str(26), "026");
        assert_eq!(num3_str(1234), "1234");
    }

    #[test]
    fn kind_script_dispatch_prefers_existing() {
        let avail = vec![
            "buat_master.py".to_string(),
            "wisuda.py".to_string(),
            "manasik.py".to_string(),
            "profesi.py".to_string(),
        ];
        assert_eq!(
            kind_script_file(McKind::Wisuda, "2. WISUDA", &avail),
            "wisuda.py"
        );
        assert_eq!(
            kind_script_file(McKind::Wisuda, "MANASIK 2026", &avail),
            "manasik.py"
        );
        assert_eq!(
            kind_script_file(McKind::Sporty, "SPORTY DAY", &avail),
            "profesi.py"
        );
        assert_eq!(
            kind_script_file(McKind::Plakat, "PLAKAT 5", &avail),
            "buat_master.py"
        );
        assert_eq!(
            kind_script_file(McKind::Unknown, "26_TK PUTRA AMANAH", &avail),
            "buat_master.py"
        );
        // Bila buat_master pun tidak ada → tetap buat_master (validasi
        // di batch_start_run yang memberi pesan jujur).
        let empty: Vec<String> = vec![];
        assert_eq!(
            kind_script_file(McKind::Wisuda, "2. WISUDA", &empty),
            "buat_master.py"
        );
    }
}
