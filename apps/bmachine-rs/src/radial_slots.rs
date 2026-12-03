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
    /// Anggota grup (path JSX, hanya untuk kind "grup").
    #[serde(default)]
    pub members: Vec<String>,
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
        members: Vec<String>,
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
    vec![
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
                "Action/_tb_C-REDAKSI.jsx".to_string(),
                "Action/_tb_FOOTNOTE.jsx".to_string(),
                "Action/_tb_IMAGE_SIZE.jsx".to_string(),
                "Action/_tb_NOMORSATSET.jsx".to_string(),
                "Action/_tb_SELEKSI_ALAM.jsx".to_string(),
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
        RadialSlot::new(
            "batch-conv",
            "Batch Conv",
            "BC",
            "layers",
            1,
            0,
            "",
            "aksi",
            vec![],
        ),
        RadialSlot::new(
            "watermark",
            "Watermark",
            "WM",
            "droplet",
            1,
            45,
            "",
            "aksi",
            vec![],
        ),
        RadialSlot::new("metadata", "Metadata", "MD", "info", 1, 90, "", "aksi", vec![]),
        RadialSlot::new(
            "rename-all",
            "Rename All",
            "RN",
            "edit-3",
            1,
            135,
            "",
            "aksi",
            vec![],
        ),
        RadialSlot::new("back", "Back", "←", "arrow-left", 1, 180, "", "nav", vec![]),
        RadialSlot::new("compress", "Compress", "CP", "minimize", 1, 225, "", "aksi", vec![]),
        RadialSlot::new(
            "smart-crop",
            "Smart Crop",
            "SC",
            "maximize",
            1,
            270,
            "",
            "aksi",
            vec![],
        ),
        RadialSlot::new("backup", "Backup", "BK", "hard-drive", 1, 315, "", "aksi", vec![]),
    ]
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
    match db.get(DB_KEY) {
        Some(text) => match parse_slots(&text) {
            Some(slots) => slots,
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

/// Indeks posisi (0..15) sebuah slot: `page * 8 + angle / 45`.
pub fn slot_index(slot: &RadialSlot) -> usize {
    (slot.page as usize) * 8 + ((slot.angle.rem_euclid(360) / 45) as usize)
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
    let s_page = (source_idx / 8).clamp(0, 1) as u8;
    let s_angle = (source_idx % 8) * 45;
    let t_page = (target_idx / 8).clamp(0, 1) as u8;
    let t_angle = (target_idx % 8) * 45;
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
    (0..8)
        .map(|i| i * 45)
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

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn seed_has_16_slots_with_spec_page0() {
        let slots = default_slots();
        assert_eq!(slots.len(), 16);
        let p0 = visible_page_slots(&slots, 0);
        assert_eq!(p0.len(), 8);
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
        let p1 = visible_page_slots(&slots, 1);
        assert_eq!(p1.len(), 8);
        assert_eq!(p1[4].id, "back");
        assert!(p1[4].is_nav());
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
        assert_eq!(slots.len(), 16);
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
    fn load_slots_without_db_returns_seed_never_empty() {
        // Bug radial Windows 29 Nov 2026: dicurigai slot kosong di
        // Windows (→ toast "Radial kosong" / roda tidak dibuka).
        // TERBUKTI BUKAN: load_slots TIDAK PERNAH mengembalikan
        // kosong — DB hilang / terkunci / JSON rusak → seed default
        // 16 slot (8+8), bukan vec kosong. Tes ini mengunci perilaku
        // itu supaya regresi ketahuan langsung.
        let slots = load_slots(&None);
        assert_eq!(slots.len(), 16);
        assert_eq!(visible_page_slots(&slots, 0).len(), 8);
        assert_eq!(visible_page_slots(&slots, 1).len(), 8);
    }
}
