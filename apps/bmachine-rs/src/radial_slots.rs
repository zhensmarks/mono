//! Slot radial yang bisa diedit user — pindah dari hardcode
//! `ui/radial.slint` (`p1-ids` dkk.) ke DB (`Radial.Slots`, JSON).
//!
//! Model (abeng 29 Nov 2026, Editor Radial Menu):
//! - Tiap slot: id stabil, label, kode singkat (max 4, ala C#
//!   `ShortName`), nama ikon, halaman (0/1), sudut 0–315°
//!   (langkah 45°), path JSX ("" = tidak terikat file), visible,
//!   jenis ("aksi" | "submenu" | "grup" | "nav"), anggota
//!   (path JSX, hanya untuk grup).
//! - 8 slot default = TEMPLATE (boleh dihapus semua, bisa
//!   dipulihkan lewat "Pulihkan Template Default"); tidak ada
//!   slot yang dikunci.
//! - Halaman 0 = 8 default dari spek (SEND-LOGO [Sub] 0°,
//!   SEND-TEXT [Sub] 45°, TOOLBOX [Grup] 90°, CROP-CENTER 135°,
//!   MORE [Nav] 180°, COLOR-MATCH 225°, AUTO-SAVE 270°,
//!   EXPORT-JPG 315°). Halaman 1 = 7 aksi + BACK [Nav] 180°
//!   (template lanjutan dari hardcode lama).
//! - Roda menampilkan slot visible per halaman, diurutkan sudut,
//!   nav mengikuti sudutnya (MORE 180° = indeks 4/Selatan; split rule — jumlah segmen =
//!   jumlah slot terlihat; picker "Jumlah segmen" dihapus karena
//!   kini diturunkan dari slot).
//! - JSX boleh relatif terhadap folder Scripts
//!   (`Action/SEND-LOGO.jsx`) atau absolut; file tidak ada →
//!   "file tidak ditemukan" (tidak crash). Berbeda dari C#:
//!   file .jsx yang dipilih TIDAK disalin ke Scripts/Action —
//!   slot merujuk ke file milik user apa adanya.

use std::path::{Path, PathBuf};
use std::sync::{Arc, Mutex};

use serde::{Deserialize, Serialize};

use crate::db::DatabaseService;

/// Kunci DB untuk slot radial (data user — updater tidak boleh menimpa).
pub const DB_KEY: &str = "Radial.Slots";

/// Kapasitas satu ring: 8 slot (langkah 45°) — sama dengan roda
/// yang dipakai sekarang (abeng, 14 Des 2026: "kita tetapkan 8,
/// kalau lebih dari 8 maka di luar penempatannya"). Slot ke-9 dst
/// nanti otomatis ke ring LUAR (layer), bukan halaman kedua.
///
/// Hitungan tombol 36x36 di R=72: jarak tetangga 2·R·sin(180°/N) —
/// N=8 → 55,1px (celah 19,1px).
pub const SLOTS_PER_RING: usize = 8;

/// Langkah sudut antar-slot dalam derajat (360 / SLOTS_PER_RING).
pub const ANGLE_STEP: i32 = 45;

/// Ring LUAR (layer berikutnya): radius 120px, tombol 36px →
/// jarak tetangga 2·120·sin(180/N): N=16 → 46,9px; N=18 → 41,8px;
/// N=20 → 37,6px (terlalu rapat, celah 1,6). Jadi maksimum ring
/// luar = 18 slot. Ring dalam tetap 8 (celah 19px, lega).

/// Satu anggota grup radial — ala C# `ScriptItem` (MemberItems di
/// `RadialGroupConfig`): nama tampil + kode singkat + ikon PER
/// ANGGOTA, bukan cuma path file. Metadata disimpan di DB
/// `Radial.Slots` bersama slotnya (bukan di scripts.json seperti C# —
/// port tidak punya `ScriptConfig`/alias per file).
///
/// Skema JSON (3 Des 2026, item 5): anggota ditulis sebagai OBJEK
/// `{"path": ..., "name": ..., "code": ..., "icon": ...}`; ketiga
/// field metadata boleh kosong ("" = fallback). Data LAMA hanya
/// menyimpan path sebagai STRING (`"Action/_tb_FOOTNOTE.jsx"`) —
/// tetap terbaca: string diartikan sebagai anggota tanpa metadata
/// (fallback: nama dari nama file, kode auto, ikon per file).
/// Simpan SELALU menulis objek, jadi data lama termigrasi otomatis
/// saat slotnya disimpan lagi.
#[derive(Debug, Clone, PartialEq, Serialize, Deserialize)]
pub struct RadialMember {
    /// Path JSX anggota (relatif Scripts / absolut — sama seperti
    /// `RadialSlot.jsx`).
    pub path: String,
    /// Nama tampil anggota; "" = nama dari nama file
    /// (`member_display_label`).
    #[serde(default)]
    pub name: String,
    /// Kode singkat (max 4, huruf besar); "" = auto dari nama
    /// (`generate_short_name`, ala C# `GenerateShortName`).
    #[serde(default)]
    pub code: String,
    /// Nama ikon SvgIcon; "" = tanpa ikon kustom (editor
    /// menampilkan kode; roda memakai ikon per file
    /// `member_icon`).
    #[serde(default)]
    pub icon: String,
}

impl RadialMember {
    /// Anggota baru dari path saja (dipakai tambah file + seed
    /// template + migrasi data lama).
    pub fn from_path(path: impl Into<String>) -> Self {
        RadialMember {
            path: path.into(),
            name: String::new(),
            code: String::new(),
            icon: String::new(),
        }
    }

    /// Nama tampil efektif: nama kustom, atau nama dari file.
    pub fn display_name(&self) -> String {
        if self.name.trim().is_empty() {
            member_display_label(&self.path)
        } else {
            self.name.trim().to_string()
        }
    }

    /// Kode tampil efektif: kode kustom, atau auto dari nama tampil.
    pub fn display_code(&self) -> String {
        if self.code.trim().is_empty() {
            generate_short_name(&self.display_name())
        } else {
            self.code.trim().to_uppercase()
        }
    }

    /// Ikon tampil efektif di roda: ikon kustom, atau ikon per file
    /// (`member_icon` — 5 file `_tb_` bawaan punya ikonnya sendiri).
    pub fn display_icon(&self) -> String {
        if self.icon.trim().is_empty() {
            member_icon(&self.path).to_string()
        } else {
            self.icon.trim().to_string()
        }
    }
}

/// Deserializer anggota grup: terima STRING (data lama, hanya path)
/// maupun OBJEK (skema baru) — satu array boleh campuran keduanya.
fn de_members<'de, D>(d: D) -> Result<Vec<RadialMember>, D::Error>
where
    D: serde::Deserializer<'de>,
{
    let raw = Vec::<serde_json::Value>::deserialize(d)?;
    let mut out: Vec<RadialMember> = Vec::with_capacity(raw.len());
    for v in raw {
        match v {
            serde_json::Value::String(s) => out.push(RadialMember::from_path(s)),
            serde_json::Value::Object(map) => {
                let path = map
                    .get("path")
                    .and_then(|p| p.as_str())
                    .unwrap_or("")
                    .to_string();
                if path.is_empty() {
                    continue;
                }
                let s = |k: &str| {
                    map.get(k)
                        .and_then(|p| p.as_str())
                        .unwrap_or("")
                        .to_string()
                };
                out.push(RadialMember {
                    path,
                    name: s("name"),
                    code: s("code"),
                    icon: s("icon"),
                });
            }
            _ => {}
        }
    }
    Ok(out)
}

/// Satu slot radial.
#[derive(Debug, Clone, PartialEq, Serialize, Deserialize)]
pub struct RadialSlot {
    pub id: String,
    pub label: String,
    /// Kode singkat di tombol roda (max 4 karakter, ala C# ShortName).
    pub short: String,
    /// Nama ikon SvgIcon (mis. "image", "wrench").
    pub icon: String,
    /// Halaman roda: 0 atau 1.
    pub page: u8,
    /// Sudut slot: 0, 45, ..., 315 (0° = Utara).
    pub angle: i32,
    /// Path JSX: relatif terhadap folder Scripts
    /// ("Action/SEND-LOGO.jsx") atau absolut; "" = tidak terikat file.
    #[serde(default)]
    pub jsx: String,
    pub visible: bool,
    /// "aksi" | "submenu" | "grup" | "nav".
    pub kind: String,
    /// Anggota grup (metadata per anggota, hanya untuk kind
    /// "grup"). Data lama = array string (hanya path); skema baru
    /// = array objek — keduanya terbaca (`de_members`).
    #[serde(default, deserialize_with = "de_members")]
    pub members: Vec<RadialMember>,
}

impl RadialSlot {
    pub fn is_nav(&self) -> bool {
        self.kind == "nav"
    }

    /// Punya submenu luar (DOC tab / anggota grup).
    pub fn has_sub(&self) -> bool {
        self.kind == "submenu" || self.kind == "grup"
    }

    fn new(
        id: &str,
        label: &str,
        short: &str,
        icon: &str,
        page: u8,
        angle: i32,
        jsx: &str,
        kind: &str,
        members: Vec<RadialMember>,
    ) -> Self {
        RadialSlot {
            id: id.to_string(),
            label: label.to_string(),
            short: short.to_string(),
            icon: icon.to_string(),
            page,
            angle,
            jsx: jsx.to_string(),
            visible: true,
            kind: kind.to_string(),
            members,
        }
    }
}

/// 16 slot template default (halaman 0 = 8 dari spek, halaman 1 =
/// 7 aksi + BACK dari hardcode lama).
pub fn default_slots() -> Vec<RadialSlot> {
    let mut v = vec![
        RadialSlot::new(
            "send-logo",
            "Send Logo",
            "LG",
            "image",
            0,
            0,
            "Action/SEND-LOGO.jsx",
            "submenu",
            vec![],
        ),
        RadialSlot::new(
            "send-text",
            "Send Text",
            "TX",
            "file-text",
            0,
            45,
            "Action/SEND-TEXT.jsx",
            "submenu",
            vec![],
        ),
        RadialSlot::new(
            "toolbox",
            "Toolbox",
            "TB",
            "wrench",
            0,
            90,
            "",
            "grup",
            vec![
                RadialMember::from_path("Action/_tb_C-REDAKSI.jsx"),
                RadialMember::from_path("Action/_tb_FOOTNOTE.jsx"),
                RadialMember::from_path("Action/_tb_IMAGE_SIZE.jsx"),
                RadialMember::from_path("Action/_tb_NOMORSATSET.jsx"),
                RadialMember::from_path("Action/_tb_SELEKSI_ALAM.jsx"),
            ],
        ),
        RadialSlot::new("crop-center", "Crop Center", "CR", "crop", 0, 135, "", "aksi", vec![]),
        RadialSlot::new("more", "More...", "•••", "more-horizontal", 0, 180, "", "nav", vec![]),
        RadialSlot::new(
            "color-match",
            "Color Match",
            "CM",
            "palette",
            0,
            225,
            "",
            "aksi",
            vec![],
        ),
        RadialSlot::new("auto-save", "Auto Save", "SV", "save", 0, 270, "", "aksi", vec![]),
        RadialSlot::new(
            "export-jpg",
            "Export JPG",
            "EX",
            "download",
            0,
            315,
            "",
            "aksi",
            vec![],
        ),
    ];
    // Grid lama 45° (8 posisi) → grid baru 30° (12 posisi, maks ring).
    // Posisi template dipetakan per-ring supaya slot bawaan tetap
    // menyebar rapi dan nav tetap di Selatan (180°).
    const P0: [i32; 8] = [0, 45, 90, 135, 180, 225, 270, 315];
    const P1: [i32; 8] = [0, 45, 90, 135, 180, 225, 270, 315];
    for s in v.iter_mut() {
        let i = ((s.angle.rem_euclid(360) / 45) as usize).min(7);
        s.angle = if s.page == 0 { P0[i] } else { P1[i] };
    }
    v
}

/// Parse JSON `Radial.Slots` → `None` bila rusak / bukan array.
pub fn parse_slots(text: &str) -> Option<Vec<RadialSlot>> {
    let v: Vec<RadialSlot> = serde_json::from_str(text.trim()).ok()?;
    Some(v)
}

/// Serialisasi slot ke JSON (disimpan mentah di DB).
pub fn slots_to_json(slots: &[RadialSlot]) -> String {
    serde_json::to_string(slots).unwrap_or_else(|_| "[]".to_string())
}

/// Muat slot dari DB; bila kunci belum ada / rusak → seed template
/// default + simpan (fresh install langsung punya 8 slot).
/// Versi guard (dipakai startup yang sudah memegang lock DB).
pub fn load_slots_guard(db: &mut DatabaseService) -> Vec<RadialSlot> {
    // Migrasi ring (14 Des 2026): halaman 2 lama = ring LUAR. Slot
    // bawaan halaman 2 dibuang SEKALI supaya layer luar mulai kosong
    // (diisi manual / overflow); marker mencegah pengulangan.
    {
        let g = &mut *db;
        if g.get("Radial.Ring1Cleared").is_none() {
            let mut slots = parse_slots(&g.get(DB_KEY).unwrap_or_default()).unwrap_or_default();
            slots.retain(|s| s.page == 0);
            let _ = g.set(DB_KEY, &slots_to_json(&slots), "String");
            let _ = g.set("Radial.Ring1Cleared", "1", "String");
        }
    }

    match db.get(DB_KEY) {
        Some(text) => match parse_slots(&text) {
            Some(mut slots) => {
                slots
            }
            None => {
                let seed = default_slots();
                let _ = db.set(DB_KEY, &slots_to_json(&seed), "String");
                seed
            }
        },
        None => {
            let seed = default_slots();
            let _ = db.set(DB_KEY, &slots_to_json(&seed), "String");
            seed
        }
    }
}

/// Muat slot dari DB (mengunci sendiri; dipakai handler callback).
pub fn load_slots(db: &Option<Arc<Mutex<DatabaseService>>>) -> Vec<RadialSlot> {
    let Some(db_mutex) = db else {
        return default_slots();
    };
    let Ok(mut guard) = db_mutex.lock() else {
        return default_slots();
    };
    load_slots_guard(&mut guard)
}

/// Simpan slot ke DB (data user — jangan pernah menimpa dari updater).
/// Versi guard.
pub fn save_slots_guard(db: &mut DatabaseService, slots: &[RadialSlot]) {
    let _ = db.set(DB_KEY, &slots_to_json(slots), "String");
}

/// Simpan slot ke DB (mengunci sendiri; dipakai handler callback).
pub fn save_slots(db: &Option<Arc<Mutex<DatabaseService>>>, slots: &[RadialSlot]) {
    if let Some(db_mutex) = db {
        if let Ok(mut guard) = db_mutex.lock() {
            save_slots_guard(&mut guard, slots);
        }
    }
}

/// Slot terlihat di satu halaman, urut sudut naik; navigasi SELALU
/// terakhir (apa pun sudutnya — roda menaruh nav di segmen akhir).
pub fn visible_page_slots<'a>(slots: &'a [RadialSlot], page: u8) -> Vec<&'a RadialSlot> {
    let mut v: Vec<&RadialSlot> = slots
        .iter()
        .filter(|s| s.page == page && s.visible)
        .collect();
    // Urut SUDUT saja (29 Nov 2026): geometri roda menaruh sektor i
    // di sudut i*360/n, jadi urutan array HARUS sama dengan urutan
    // sudut — nav di 180° harus jadi indeks 4 (Selatan), bukan
    // dipindah ke akhir. Aturan lama "nav selalu terakhir" membuat
    // ikon/nama slot bergeser satu posisi (MORE tampil di NW,
    // COLOR-MATCH di Selatan) — terverifikasi di Xvfb.
    v.sort_by(|a, b| (a.angle, a.id.clone()).cmp(&(b.angle, b.id.clone())));
    v
}

/// Indeks posisi absolut sebuah slot: `ring * 12 + angle / 30`.
/// `page` di DB kini berarti RING (0 = lingkaran pertama; ring
/// berikutnya menyusul saat fitur layer dipakai).
pub fn slot_index(slot: &RadialSlot) -> usize {
    (slot.page as usize) * SLOTS_PER_RING
        + ((slot.angle.rem_euclid(360) / ANGLE_STEP) as usize)
}

/// Cari slot pada posisi (halaman, sudut).
pub fn slot_at<'a>(slots: &'a [RadialSlot], page: u8, angle: i32) -> Option<&'a RadialSlot> {
    slots
        .iter()
        .find(|s| s.page == page && s.angle.rem_euclid(360) == angle.rem_euclid(360))
}

/// Tukar posisi dua slot untuk pratinjau drag (C# `PreviewRadialSwap`:
/// tukar dalam URUTAN TAMPIL — di port = tukar sudut kedua slot.
/// `source_idx`/`target_idx` = posisi absolut (halaman*8 + sudut/45).
/// Target -1 = tidak ada target (pratinjau kembali ke snapshot —
/// pemanggil yang memulihkan). Target kosong = PINDAH (slot sumber
/// pindah ke sudut target). Beda halaman = no-op (roda pratinjau
/// hanya menampilkan satu halaman; C# pindah halaman via dwell nav
/// 600ms — belum di-port). Slot nav tidak pernah jadi sumber/target
/// (Slint sudah menyaring; di sini dipertahankan sebagai guard).
/// Mengembalikan true bila ada perubahan.
pub fn preview_swap_slots(slots: &mut [RadialSlot], source_idx: i32, target_idx: i32) -> bool {
    if target_idx < 0 {
        return false;
    }
    let s_page = (source_idx as usize / SLOTS_PER_RING).clamp(0, 1) as u8;
    let s_angle = (source_idx as usize % SLOTS_PER_RING) as i32 * ANGLE_STEP;
    let t_page = (target_idx as usize / SLOTS_PER_RING).clamp(0, 1) as u8;
    let t_angle = (target_idx as usize % SLOTS_PER_RING) as i32 * ANGLE_STEP;
    if s_page != t_page || s_angle == t_angle {
        return false;
    }
    let Some(s_pos) = slots
        .iter()
        .position(|s| s.page == s_page && s.angle.rem_euclid(360) == s_angle.rem_euclid(360))
    else {
        return false;
    };
    if slots[s_pos].is_nav() {
        return false;
    }
    match slots
        .iter()
        .position(|s| s.page == t_page && s.angle.rem_euclid(360) == t_angle.rem_euclid(360))
    {
        Some(t_pos) => {
            if slots[t_pos].is_nav() {
                return false;
            }
            slots[t_pos].angle = s_angle;
            slots[s_pos].angle = t_angle;
            true
        }
        None => {
            slots[s_pos].angle = t_angle;
            true
        }
    }
}

/// Sudut kosong pertama di halaman (0..315), `None` bila penuh.
pub fn first_empty_angle(slots: &[RadialSlot], page: u8) -> Option<i32> {
    (0..SLOTS_PER_RING)
        .map(|i| i as i32 * ANGLE_STEP)
        .find(|a| slot_at(slots, page, *a).is_none())
}

/// Id unik untuk slot baru ("slot-17", "slot-18", ... — dihitung dari
/// jumlah slot tertinggi yang pernah ada supaya tidak bentrok dengan
/// id template).
pub fn next_slot_id(slots: &[RadialSlot]) -> String {
    let mut max_n = 16;
    for s in slots {
        if let Some(rest) = s.id.strip_prefix("slot-") {
            if let Ok(n) = rest.parse::<usize>() {
                max_n = max_n.max(n);
            }
        }
    }
    format!("slot-{}", max_n + 1)
}

/// Kode singkat dari label (dipakai slot baru): huruf pertama tiap
/// kata (pisah spasi / "-"), max 2 huruf, huruf besar; bila cuma
/// satu kata, ambil 2 huruf pertamanya. "Send Logo" → "SL".
pub fn short_for_label(label: &str) -> String {
    let words: Vec<&str> = label
        .split(|c: char| c == ' ' || c == '-' || c == '_')
        .filter(|w| !w.is_empty())
        .collect();
    let mut out = String::new();
    for w in &words {
        if let Some(c) = w.chars().next() {
            out.push(c.to_ascii_uppercase());
        }
        if out.len() >= 2 {
            break;
        }
    }
    if out.len() < 2 {
        if let Some(w) = words.first() {
            for c in w.chars().skip(1) {
                out.push(c.to_ascii_uppercase());
                if out.len() >= 2 {
                    break;
                }
            }
        }
    }
    if out.is_empty() {
        out = "SL".to_string();
    }
    out
}

/// Nama tampil anggota grup dari path file (ala C#
/// `GetGroupFileDisplay`): buang prefix `_tb_` / `_`, buang
/// ekstensi, "_" → spasi. "Action/_tb_C-REDAKSI.jsx" → "C-REDAKSI".
pub fn member_display_label(path: &str) -> String {
    let fname = Path::new(path)
        .file_name()
        .map(|f| f.to_string_lossy().into_owned())
        .unwrap_or_else(|| path.to_string());
    let stem = fname.strip_suffix(".jsx").unwrap_or(&fname);
    let stem = stem.strip_prefix("_tb_").unwrap_or(stem);
    let stem = stem.strip_prefix('_').unwrap_or(stem);
    stem.replace('_', " ")
}

/// Ikon petal anggota grup: 5 file `_tb_` bawaan punya ikonnya
/// sendiri (sama seperti hardcode lama); sisanya "file-text".
pub fn member_icon(path: &str) -> &'static str {
    let fname = Path::new(path)
        .file_name()
        .map(|f| f.to_string_lossy().into_owned())
        .unwrap_or_default();
    match fname.as_str() {
        "_tb_C-REDAKSI.jsx" => "file-text",
        "_tb_FOOTNOTE.jsx" => "book-open",
        "_tb_IMAGE_SIZE.jsx" => "maximize",
        "_tb_NOMORSATSET.jsx" => "hash",
        "_tb_SELEKSI_ALAM.jsx" => "crop",
        _ => "file-text",
    }
}

/// Nama file anggota grup (C# `OriginalName`, tampil di bawah
/// nama slot di baris anggota): "Action/_tb_C-REDAKSI.jsx" →
/// "_tb_C-REDAKSI.jsx".
pub fn member_file_name(path: &str) -> String {
    Path::new(path)
        .file_name()
        .map(|f| f.to_string_lossy().into_owned())
        .unwrap_or_else(|| path.to_string())
}

/// Selesaikan path JSX: absolut → apa adanya; relatif → di bawah
/// folder Scripts.
pub fn resolve_jsx_path(scripts_dir: &Path, jsx: &str) -> PathBuf {
    let p = Path::new(jsx);
    if p.is_absolute() {
        p.to_path_buf()
    } else {
        scripts_dir.join(p)
    }
}

/// `true` bila slot tidak terikat file (jsx kosong) atau filenya ada.
pub fn slot_file_exists(scripts_dir: &Path, slot: &RadialSlot) -> bool {
    if slot.jsx.trim().is_empty() {
        return true;
    }
    resolve_jsx_path(scripts_dir, &slot.jsx).is_file()
}

/// Simpan path yang dipilih user: bila di bawah folder Scripts,
/// simpan relatif ("Action/FOO.jsx") supaya portabel; bila di luar,
/// simpan absolut apa adanya.
pub fn store_picked_path(scripts_dir: &Path, picked: &str) -> String {
    let p = Path::new(picked);
    if let Ok(rel) = p.strip_prefix(scripts_dir) {
        rel.to_string_lossy().replace('\\', "/")
    } else {
        picked.to_string()
    }
}

/// Validasi jenis slot ("aksi" | "submenu" | "grup" | "nav").
pub fn valid_kind(raw: &str) -> String {
    match raw.trim().to_lowercase().as_str() {
        "submenu" => "submenu".to_string(),
        "grup" => "grup".to_string(),
        "nav" => "nav".to_string(),
        _ => "aksi".to_string(),
    }
}

/// Kode singkat: huruf besar, max 4 karakter.
pub fn valid_short(raw: &str) -> String {
    let s: String = raw.trim().chars().take(4).collect();
    if s.is_empty() {
        "SL".to_string()
    } else {
        s.to_uppercase()
    }
}

/// Kode singkat anggota dari nama tampil — salinan persis C#
/// `RadialMenuItem.GenerateShortName` (dipakai bila anggota tidak
/// punya kode kustom; komentar C# di atasnya sudah basi — yang
/// diikuti adalah KODE-nya): nama ≤ 4 huruf → nama itu utuh
/// ("PAS" → "PAS"); ≥ 2 kata → huruf pertama 2 kata pertama
/// ("REPLACE PAS FOTO" → "RP"); satu kata → 2 huruf pertama
/// ("PROFESI" → "PR"); kosong → "?".
pub fn generate_short_name(full_name: &str) -> String {
    let name = full_name.trim();
    if name.is_empty() {
        return "?".to_string();
    }
    if name.chars().count() <= 4 {
        return name.to_uppercase();
    }
    let parts: Vec<&str> = name
        .split(|c: char| c == ' ' || c == '_' || c == '-')
        .filter(|w| !w.is_empty())
        .collect();
    if parts.len() >= 2 {
        let mut out = String::new();
        for p in parts.iter().take(2) {
            if let Some(c) = p.chars().next() {
                out.push(c.to_ascii_uppercase());
            }
        }
        return out;
    }
    name.chars().take(2).collect::<String>().to_uppercase()
}

/// Kode kustom anggota: trim, huruf besar, max 4 karakter;
/// kosong tetap kosong (= auto dari nama, bukan "SL" seperti slot).
pub fn valid_member_code(raw: &str) -> String {
    raw.trim().chars().take(4).collect::<String>().to_uppercase()
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn seed_has_16_slots_with_spec_page0() {
        let slots = default_slots();
        assert_eq!(slots.len(), 8);
        let p0 = visible_page_slots(&slots, 0);
        assert_eq!(p0.len(), 8); // template 8 dari kapasitas 12
        // Urut sudut murni (29 Nov 2026): nav di 180° jadi indeks 4
        // (Selatan) — BUKAN dipindah ke akhir; geometri roda menaruh
        // sektor i di sudut i*360/n, jadi urutan array harus sama
        // dengan urutan sudut.
        let angles: Vec<i32> = p0.iter().map(|s| s.angle).collect();
        assert_eq!(angles, vec![0, 45, 90, 135, 180, 225, 270, 315]);
        assert_eq!(p0[0].id, "send-logo");
        assert_eq!(p0[0].kind, "submenu");
        assert_eq!(p0[1].id, "send-text");
        assert_eq!(p0[2].id, "toolbox");
        assert_eq!(p0[2].kind, "grup");
        assert_eq!(p0[2].members.len(), 5);
        assert_eq!(p0[4].id, "more");
        assert!(p0[4].is_nav());
        // Ring luar (page 1) mulai KOSONG — diisi manual/overflow.
        assert!(visible_page_slots(&slots, 1).is_empty());
    }

    #[test]
    fn round_trip_json_keeps_all_fields() {
        let slots = default_slots();
        let json = slots_to_json(&slots);
        let back = parse_slots(&json).expect("parse");
        assert_eq!(back, slots);
        assert!(parse_slots("bukan json").is_none());
        assert!(parse_slots("{}").is_none());
        assert_eq!(parse_slots("[]").unwrap().len(), 0);
    }

    #[test]
    fn hidden_slots_excluded_and_nav_follows_angle() {
        let mut slots = default_slots();
        // Sembunyikan CROP-CENTER (135°) + pindah MORE ke 0°: nav
        // mengikuti sudutnya (jadi pertama), bukan dipaksa terakhir.
        slots.iter_mut().find(|s| s.id == "crop-center").unwrap().visible = false;
        slots.iter_mut().find(|s| s.id == "more").unwrap().angle = 0;
        let p0 = visible_page_slots(&slots, 0);
        assert_eq!(p0.len(), 7);
        assert!(!p0.iter().any(|s| s.id == "crop-center"));
        assert_eq!(p0[0].id, "more");
    }

    #[test]
    fn delete_all_then_restore_gives_seed_back() {
        let mut slots = default_slots();
        slots.clear();
        assert!(visible_page_slots(&slots, 0).is_empty());
        slots = default_slots();
        assert_eq!(slots.len(), 8);
        assert_eq!(visible_page_slots(&slots, 0).len(), 8);
    }

    #[test]
    fn move_swaps_angles_and_index_follows() {
        let mut slots = default_slots();
        // Pindah CROP-CENTER (135°) ke 90° (ditempati TOOLBOX) → tukar.
        let a = slot_at(&slots, 0, 135).unwrap().clone();
        let b = slot_at(&slots, 0, 90).unwrap().clone();
        for s in slots.iter_mut() {
            if s.id == a.id {
                s.angle = b.angle;
            } else if s.id == b.id {
                s.angle = a.angle;
            }
        }
        assert_eq!(slot_at(&slots, 0, 90).unwrap().id, "crop-center");
        assert_eq!(slot_at(&slots, 0, 135).unwrap().id, "toolbox");
        assert_eq!(slot_index(slot_at(&slots, 0, 90).unwrap()), 2);
    }

    #[test]
    fn first_empty_angle_finds_gap_and_none_when_full() {
        let slots = default_slots();
        assert_eq!(first_empty_angle(&slots, 0), None);
        let mut thin = slots.clone();
        thin.retain(|s| s.id != "color-match");
        assert_eq!(first_empty_angle(&thin, 0), Some(225));
    }

    #[test]
    fn short_for_label_derives_two_letters() {
        assert_eq!(short_for_label("Send Logo"), "SL");
        assert_eq!(short_for_label("Crop Center"), "CC");
        assert_eq!(short_for_label("Watermark"), "WA");
        assert_eq!(short_for_label("FOO"), "FO");
        assert_eq!(short_for_label(""), "SL");
    }

    #[test]
    fn member_display_label_strips_tb_prefix_and_ext() {
        assert_eq!(member_display_label("Action/_tb_C-REDAKSI.jsx"), "C-REDAKSI");
        assert_eq!(member_display_label("_tb_IMAGE_SIZE.jsx"), "IMAGE SIZE");
        assert_eq!(member_display_label("Action/FOO_BAR.jsx"), "FOO BAR");
        assert_eq!(member_display_label("SEND-LOGO.jsx"), "SEND-LOGO");
    }

    #[test]
    fn member_icon_maps_known_tb_files() {
        assert_eq!(member_icon("Action/_tb_FOOTNOTE.jsx"), "book-open");
        assert_eq!(member_icon("Action/_tb_SELEKSI_ALAM.jsx"), "crop");
        assert_eq!(member_icon("Action/lain.jsx"), "file-text");
    }

    #[test]
    fn member_file_name_is_just_the_file_part() {
        assert_eq!(
            member_file_name("Action/_tb_C-REDAKSI.jsx"),
            "_tb_C-REDAKSI.jsx"
        );
        assert_eq!(member_file_name("FOO.jsx"), "FOO.jsx");
        assert_eq!(member_file_name(""), "");
    }

    #[test]
    fn resolve_jsx_path_relative_under_scripts() {
        let dir = Path::new("/x/Scripts");
        assert_eq!(
            resolve_jsx_path(dir, "Action/SEND-LOGO.jsx"),
            PathBuf::from("/x/Scripts/Action/SEND-LOGO.jsx")
        );
        assert_eq!(
            resolve_jsx_path(dir, "/abs/FOO.jsx"),
            PathBuf::from("/abs/FOO.jsx")
        );
    }

    #[test]
    fn slot_file_exists_empty_jsx_is_ok_missing_is_not() {
        let dir = std::env::temp_dir();
        let mut slot = default_slots().into_iter().find(|s| s.id == "crop-center").unwrap();
        assert!(slot_file_exists(&dir, &slot));
        slot.jsx = "Action/TIDAK-ADA.jsx".to_string();
        assert!(!slot_file_exists(&dir, &slot));
    }

    #[test]
    fn store_picked_path_prefers_relative_under_scripts() {
        let dir = Path::new("/x/Scripts");
        assert_eq!(
            store_picked_path(dir, "/x/Scripts/Action/FOO.jsx"),
            "Action/FOO.jsx"
        );
        assert_eq!(
            store_picked_path(dir, "/home/u/FOO.jsx"),
            "/home/u/FOO.jsx"
        );
    }

    #[test]
    fn valid_kind_and_short() {
        assert_eq!(valid_kind("Grup"), "grup");
        assert_eq!(valid_kind("NAV"), "nav");
        assert_eq!(valid_kind("aneh"), "aksi");
        assert_eq!(valid_short("abcdef"), "ABCD");
        assert_eq!(valid_short(""), "SL");
        assert_eq!(valid_short("lg"), "LG");
    }

    #[test]
    fn preview_swap_exchanges_angles() {
        let mut slots = default_slots();
        // CROP-CENTER (idx 3, 135°) ↔ TOOLBOX (idx 2, 90°).
        assert!(preview_swap_slots(&mut slots, 3, 2));
        assert_eq!(slot_at(&slots, 0, 90).unwrap().id, "crop-center");
        assert_eq!(slot_at(&slots, 0, 135).unwrap().id, "toolbox");
        // Tukar balik = kembali ke semula.
        assert!(preview_swap_slots(&mut slots, 2, 3));
        assert_eq!(slot_at(&slots, 0, 135).unwrap().id, "crop-center");
        assert_eq!(slot_at(&slots, 0, 90).unwrap().id, "toolbox");
    }

    #[test]
    fn preview_swap_moves_to_empty_angle() {
        let mut slots = default_slots();
        slots.retain(|s| s.id != "color-match"); // 225° kosong
        assert!(preview_swap_slots(&mut slots, 3, 5));
        assert_eq!(slot_at(&slots, 0, 225).unwrap().id, "crop-center");
        assert!(slot_at(&slots, 0, 135).is_none());
    }

    #[test]
    fn preview_swap_rejects_nav_same_and_cross_page() {
        let mut slots = default_slots();
        // Nav (MORE, idx 4) tidak bisa jadi sumber maupun target.
        assert!(!preview_swap_slots(&mut slots, 4, 2));
        assert!(!preview_swap_slots(&mut slots, 2, 4));
        // Sama = no-op; beda halaman = no-op; target -1 = no-op.
        assert!(!preview_swap_slots(&mut slots, 2, 2));
        assert!(!preview_swap_slots(&mut slots, 2, 10));
        assert!(!preview_swap_slots(&mut slots, 2, -1));
        // Urutan tidak berubah setelah semua penolakan.
        assert_eq!(slot_at(&slots, 0, 90).unwrap().id, "toolbox");
        assert_eq!(slot_at(&slots, 0, 135).unwrap().id, "crop-center");
    }

    #[test]
    fn legacy_string_members_parse_with_empty_metadata() {
        // Data lama (item 5a): anggota = array string, hanya path.
        let json = r#"[{"id":"toolbox","label":"Toolbox","short":"TB","icon":"wrench","page":0,"angle":90,"jsx":"","visible":true,"kind":"grup","members":["Action/_tb_FOOTNOTE.jsx","Action/FOO.jsx"]}]"#;
        let slots = parse_slots(json).expect("parse legacy");
        assert_eq!(slots.len(), 1);
        assert_eq!(slots[0].members.len(), 2);
        assert_eq!(slots[0].members[0].path, "Action/_tb_FOOTNOTE.jsx");
        assert_eq!(slots[0].members[0].name, "");
        assert_eq!(slots[0].members[0].code, "");
        assert_eq!(slots[0].members[0].icon, "");
        // Fallback: nama dari file, kode auto, ikon per file.
        assert_eq!(slots[0].members[0].display_name(), "FOOTNOTE");
        assert_eq!(slots[0].members[0].display_code(), "FO");
        assert_eq!(slots[0].members[0].display_icon(), "book-open");
        assert_eq!(slots[0].members[1].display_name(), "FOO");
        assert_eq!(slots[0].members[1].display_code(), "FOO");
        assert_eq!(slots[0].members[1].display_icon(), "file-text");
        // Simpan ulang menulis OBJEK (migrasi otomatis) + terbaca lagi.
        let json2 = slots_to_json(&slots);
        assert!(json2.contains("\"path\":\"Action/_tb_FOOTNOTE.jsx\""));
        let back = parse_slots(&json2).expect("parse migrated");
        assert_eq!(back, slots);
    }

    #[test]
    fn object_members_keep_custom_name_code_icon() {
        let json = r#"[{"id":"g","label":"G","short":"G","icon":"","page":0,"angle":0,"jsx":"","visible":true,"kind":"grup","members":[{"path":"Action/_tb_FOOTNOTE.jsx","name":"Catatan Kaki","code":"CK","icon":"book-open"},{"path":"Action/FOO.jsx","name":"","code":"zz","icon":""}]}]"#;
        let slots = parse_slots(json).expect("parse object");
        let m = &slots[0].members[0];
        assert_eq!(m.display_name(), "Catatan Kaki");
        assert_eq!(m.display_code(), "CK");
        assert_eq!(m.display_icon(), "book-open");
        // Nama kosong → fallback file; kode kecil → huruf besar.
        let m2 = &slots[0].members[1];
        assert_eq!(m2.display_name(), "FOO");
        assert_eq!(m2.display_code(), "ZZ");
        assert_eq!(m2.display_icon(), "file-text");
        // Round-trip objek utuh.
        let back = parse_slots(&slots_to_json(&slots)).expect("parse back");
        assert_eq!(back, slots);
    }

    #[test]
    fn generate_short_name_mirrors_csharp() {
        // Contoh dari komentar + kode C# GenerateShortName.
        assert_eq!(generate_short_name("PAS"), "PAS");
        assert_eq!(generate_short_name("PROFESI"), "PR");
        assert_eq!(generate_short_name("REPLACE PAS FOTO"), "RP");
        assert_eq!(generate_short_name("REPLACE PAS FOTO 4X6"), "RP");
        assert_eq!(generate_short_name("C-REDAKSI"), "CR");
        assert_eq!(generate_short_name("A"), "A");
        assert_eq!(generate_short_name(""), "?");
        assert_eq!(generate_short_name("  "), "?");
    }

    #[test]
    fn valid_member_code_trims_uppercases_caps_at_4_keeps_empty() {
        assert_eq!(valid_member_code("abcd"), "ABCD");
        assert_eq!(valid_member_code("abcdef"), "ABCD");
        assert_eq!(valid_member_code(" ab "), "AB");
        assert_eq!(valid_member_code(""), "");
        assert_eq!(valid_member_code("   "), "");
    }

    #[test]
    fn load_slots_without_db_returns_seed_never_empty() {
        // Bug radial Windows 29 Nov 2026: dicurigai slot kosong di
        // Windows (→ toast "Radial kosong" / roda tidak dibuka).
        // TERBUKTI BUKAN: load_slots TIDAK PERNAH mengembalikan
        // kosong — DB hilang / terkunci / JSON rusak → seed default
        // 16 slot (8+8), bukan vec kosong. Tes ini mengunci perilaku
        // itu supaya regresi ketahuan langsung.
        let slots = load_slots(&None);
        assert_eq!(slots.len(), 8);
        assert_eq!(visible_page_slots(&slots, 0).len(), 8);
        // Ring luar (layer 2) mulai kosong — diisi manual saat >8 slot.
        assert_eq!(visible_page_slots(&slots, 1).len(), 0);
    }
}
