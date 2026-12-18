//! Toolbox: logika modul Mantra — port C# `ToolboxViewModel` +
//! `PsdBucinViewModel` / `MantraNamaViewModel` / `MantraGandaViewModel`
//! (`apps/bmachine/src/BMachine.UI/ViewModels/`).
//!
//! Aturan: logika file (validasi, penamaan target, duplikasi, rename)
//! disamakan PERSIS dengan C# — termasuk urutan sortir, pesan status,
//! dan perilaku skip-bila-tujuan-sudah-ada. UI (Slint) hanya memanggil
//! fungsi di sini lewat callback Rust di `main.rs`; pekerjaan berat
//! jalan di thread worker dan mengalir lewat `ToolboxMsg` + timer
//! inbox (pola yang sama dengan executor BATCH).
//!
//! Catatan divergensi yang disengaja (dicatat di PERUBAHAN.md):
//! - C# memakai `NaturalSort.Extension` (`WithNaturalSort`); port
//!   memakai `batch::natural_cmp` (sudah ada, perilaku sama untuk
//!   nama file bernomor).
//! - C# memuat thumbnail lewat ImageMagick; port TIDAK memuat
//!   thumbnail panel MantraNama advanced (mode thumbnail belum
//!   dibangun) — logika pairing/rename/undo tetap penuh.

use crate::batch::natural_cmp;
use regex::Regex;
use std::cmp::Ordering;
use std::collections::{HashMap, HashSet};
use std::fs;
use std::path::{Path, PathBuf};
use std::sync::atomic::{AtomicBool, Ordering as AtomicOrdering};
use std::sync::{Arc, OnceLock};

// =====================================================================
// Util bersama
// =====================================================================

/// `ComputeTargetName` — SAMA PERSIS di PsdBucin dan MantraGanda (C#):
/// nama file tanpa ekstensi, di-trim, lalu tiga pola regex berurutan:
/// `(12)` -> `12`; `12 (34) ...` -> `12`; `12(34)` -> `34`; bila
/// tidak cocok, nama itu sendiri.
pub fn compute_target_name(stem: &str) -> String {
    static ONLY_PAREN: OnceLock<Regex> = OnceLock::new();
    static SPACE_FORM: OnceLock<Regex> = OnceLock::new();
    static TIGHT_FORM: OnceLock<Regex> = OnceLock::new();
    let only_paren = ONLY_PAREN
        .get_or_init(|| Regex::new(r"^\(\s*(\d+)\s*\)$").expect("regex OnlyParen valid"));
    let space_form = SPACE_FORM.get_or_init(|| {
        Regex::new(r"^(\d+)\s*\(\s*\d+\s*\)(?:\b.*)?$").expect("regex SpaceForm valid")
    });
    let tight_form = TIGHT_FORM
        .get_or_init(|| Regex::new(r"^\d+\(\s*(\d+)\s*\)$").expect("regex TightForm valid"));

    let n = stem.trim();
    if let Some(m) = only_paren.captures(n) {
        return m[1].to_string();
    }
    if let Some(m) = space_form.captures(n) {
        return m[1].to_string();
    }
    if let Some(m) = tight_form.captures(n) {
        return m[1].to_string();
    }
    n.to_string()
}

/// Apakah path berakhiran salah satu ekstensi (tanpa titik, case-insensitive).
pub fn has_extension(path: &Path, exts: &[&str]) -> bool {
    let Some(ext) = path.extension().and_then(|e| e.to_str()) else {
        return false;
    };
    exts.iter().any(|e| e.eq_ignore_ascii_case(ext))
}

/// Ekstensi gambar yang didukung MantraNama advanced (C# `SupportedImage`).
pub fn is_supported_image(path: &Path) -> bool {
    has_extension(path, &["jpg", "jpeg", "png", "webp", "bmp", "gif"])
}

/// Enumerasi file rekursif (semua subfolder), mengabaikan folder yang
/// tidak bisa dibaca — perilaku C# `Directory.EnumerateFiles(..., AllDirectories)`.
/// Hasil diurutkan berdasarkan path relatif terhadap `root`, lowercase
/// (cara `PrepareData` PsdBucin: `OrderBy(RelPath.ToLower())`).
pub fn enumerate_recursive_sorted(root: &Path) -> Vec<PathBuf> {
    let mut out: Vec<PathBuf> = Vec::new();
    enumerate_recursive_into(root, &mut out);
    out.sort_by(|a, b| {
        let ra = a
            .strip_prefix(root)
            .unwrap_or(a)
            .to_string_lossy()
            .to_lowercase();
        let rb = b
            .strip_prefix(root)
            .unwrap_or(b)
            .to_string_lossy()
            .to_lowercase();
        ra.cmp(&rb)
    });
    out
}

fn enumerate_recursive_into(dir: &Path, out: &mut Vec<PathBuf>) {
    let Ok(rd) = fs::read_dir(dir) else {
        return;
    };
    for entry in rd.flatten() {
        let p = entry.path();
        if p.is_dir() {
            enumerate_recursive_into(&p, out);
        } else if p.is_file() {
            out.push(p);
        }
    }
}

/// Path relatif terhadap root, dengan pemisah `/` (C# `Path.GetRelativePath`).
pub fn rel_path(root: &Path, path: &Path) -> String {
    match path.strip_prefix(root) {
        Ok(rel) => rel.to_string_lossy().replace('\\', "/"),
        Err(_) => path.to_string_lossy().replace('\\', "/"),
    }
}

/// Thumbnail untuk panel advanced MantraNama (mode Thumbnail).
/// Decode gambar lalu perkecil agar muat dalam kotak `box_w` x `box_h`
/// (aspect ratio dipertahankan — C# memakai ImageMagick, port memakai
/// crate `image` yang sudah dipakai avatar/petdex). None = gagal
/// decode (file rusak / format tak didukung build ini).
pub fn adv_make_thumb(path: &Path, box_w: u32, box_h: u32) -> Option<image::RgbaImage> {
    let img = image::open(path).ok()?;
    img.thumbnail(box_w, box_h).to_rgba8().into()
}

/// Bandingkan dua nama file secara natural (angka diurutkan numerik),
/// case-insensitive — `batch::natural_cmp`.
pub fn natural_cmp_ci(a: &str, b: &str) -> Ordering {
    natural_cmp(&a.to_lowercase(), &b.to_lowercase())
}

// =====================================================================
// Pesan dari thread worker ke UI (dikuras timer inbox 200ms)
// =====================================================================

/// Satu pesan kemajuan dari thread worker modul Toolbox.
#[derive(Debug)]
pub enum ToolboxMsg {
    /// Ganda: kemajuan numerik.
    GandaProgress { value: usize, max: usize },
    /// Ganda: baris log `[OK] ...` / `[SKIP] ...` / `[FAIL] ...` / `[INFO] ...`.
    GandaLog(String),
    /// Ganda: status akhir (C# `StatusText`).
    GandaStatus(String),
    /// Ganda: selesai (IsProcessing=false).
    GandaDone,
    /// Nama simple: baris yang berhasil di-rename (path + nama baru),
    /// supaya UI memperbarui daftar (C# memperbarui `OriginalPath` /
    /// `OriginalName` tiap item sesudah `File.Move`).
    NamaRenamed(Vec<NamaItem>),
    /// Bucin: kemajuan `ProcessManualFilesAsync`.
    BucinProgress { value: usize, max: usize, text: String },
    /// Bucin: baris log.
    BucinLog(String),
    /// Bucin: status akhir.
    BucinStatus(String),
    /// Bucin: selesai.
    BucinDone,
    /// Bucin viewer: gambar foto saat ini (sudah di-downscale) + rotasi
    /// (270 bila landscape, 0 bila portrait — C# `LoadNextImage`).
    BucinImage { rgba: image::RgbaImage, rotation: i32 },
    /// Nama simple: status akhir.
    NamaStatus(String),
    /// Nama simple: selesai.
    NamaDone,
    /// Nama advanced: status akhir.
    NamaAdvStatus(String),
    /// Nama advanced: selesai.
    NamaAdvDone,
    /// Nama advanced: rename sukses — tumpukan undo (lama, baru) +
    /// label tombol undo ("Batalkan rename (N file)").
    AdvUndoReady(Vec<(PathBuf, PathBuf)>, String),
    /// Bucin viewer: foto terakhir sudah diproses — tutup viewer.
    BucinViewerDone,
    /// MantraNama advanced: thumbnail siap (mode Thumbnail).
    /// `gen` = generasi job; hasil generasi lama diabaikan.
    AdvThumbs {
        job: u64,
        panel: i32,
        items: Vec<(PathBuf, image::RgbaImage)>,
    },
}

/// Bendera pembatalan bersama (tombol BERHENTI / Stop).
pub type CancelFlag = Arc<AtomicBool>;

pub fn new_cancel_flag() -> CancelFlag {
    Arc::new(AtomicBool::new(false))
}

pub fn is_cancelled(flag: &CancelFlag) -> bool {
    flag.load(AtomicOrdering::Relaxed)
}

// =====================================================================
// MANTRA GANDA — port `MantraGandaViewModel.cs` (390 baris)
// =====================================================================

/// Konfigurasi MantraGanda (nilai dari field UI).
#[derive(Debug, Clone)]
pub struct GandaConfig {
    pub master_path: String,
    pub data_folder: String,
    pub duplicate_count: i32,
    pub start_number: i32,
    pub separator: String,
    pub custom_base_name: String,
    /// 0=JPG, 1=PNG, 2=PSD, 3=JPG + PNG (C# `DataFileFormats`).
    pub data_file_format: usize,
}

impl Default for GandaConfig {
    fn default() -> Self {
        Self {
            master_path: String::new(),
            data_folder: String::new(),
            duplicate_count: 10,
            start_number: 1,
            separator: " ".to_string(),
            custom_base_name: String::new(),
            data_file_format: 0,
        }
    }
}

/// Hasil `CheckState` C#: teks status + teks tombol aksi + visibilitas
/// panel konfigurasi.
#[derive(Debug, Clone, PartialEq)]
pub struct GandaCheck {
    pub status_text: String,
    pub action_button_text: String,
    pub manual_config_visible: bool,
    pub manual_fields_visible: bool,
}

pub const GANDA_FILE_FORMATS: [&str; 4] = ["JPG", "PNG", "PSD", "JPG + PNG"];

/// Ekstensi file sumber per format (C# `SourceFileExtensions`).
pub fn ganda_source_extensions(format: usize) -> &'static [&'static str] {
    match format.min(3) {
        0 => &[".jpg", ".jpeg"],
        1 => &[".png"],
        2 => &[".psd", ".psb"],
        _ => &[".jpg", ".jpeg", ".png"],
    }
}

fn ganda_format_label(format: usize) -> &'static str {
    GANDA_FILE_FORMATS[format.min(3)]
}

/// Port PERSIS `CheckState()` — dipanggil tiap kali MasterPath /
/// DataFolder / DuplicateCount / DataFileFormat berubah.
pub fn ganda_check_state(cfg: &GandaConfig) -> GandaCheck {
    if cfg.master_path.trim().is_empty() {
        return GandaCheck {
            status_text: "Pilih file/folder sumber terlebih dahulu".to_string(),
            action_button_text: "Gandakan Sekarang".to_string(),
            manual_config_visible: cfg.data_folder.trim().is_empty(),
            manual_fields_visible: cfg.data_folder.trim().is_empty(),
        };
    }
    if !cfg.data_folder.trim().is_empty() {
        return GandaCheck {
            status_text: format!(
                "Siap menggandakan berdasarkan folder data ({})",
                ganda_format_label(cfg.data_file_format)
            ),
            action_button_text: "Sesuaikan Ganda".to_string(),
            manual_config_visible: true,
            manual_fields_visible: false,
        };
    }
    if cfg.duplicate_count <= 0 {
        return GandaCheck {
            status_text: "Jumlah duplikat harus lebih dari 0".to_string(),
            action_button_text: "Gandakan Sekarang".to_string(),
            manual_config_visible: true,
            manual_fields_visible: true,
        };
    }
    GandaCheck {
        status_text: format!(
            "Siap membuat {} duplikat manual ({})",
            cfg.duplicate_count,
            ganda_format_label(cfg.data_file_format)
        ),
        action_button_text: "Gandakan Sekarang".to_string(),
        manual_config_visible: true,
        manual_fields_visible: true,
    }
}

/// Port PERSIS `ExecuteDuplicateAsync` — jalan di thread worker.
/// Guard di awal sama seperti C# (master kosong / sedang proses /
/// mode manual dengan jumlah <= 0 -> diam, tanpa pesan).
/// Mengirim `GandaProgress` / `GandaLog` / `GandaStatus` / `GandaDone`.
pub fn ganda_execute(
    cfg: GandaConfig,
    cancel: CancelFlag,
    tx: std::sync::mpsc::Sender<ToolboxMsg>,
) {
    if cfg.master_path.trim().is_empty() {
        return;
    }
    if cfg.data_folder.trim().is_empty() && cfg.duplicate_count <= 0 {
        return;
    }
    let send = |m: ToolboxMsg| {
        let _ = tx.send(m);
    };
    send(ToolboxMsg::GandaProgress {
        value: 0,
        max: cfg.duplicate_count.max(0) as usize,
    });
    let master_path = PathBuf::from(&cfg.master_path);
    let is_master_dir = master_path.is_dir();
    // Mode folder data.
    if !cfg.data_folder.trim().is_empty() && Path::new(&cfg.data_folder).is_dir() {
        let source_exts = ganda_source_extensions(cfg.data_file_format);
        let data_files: Vec<PathBuf> = enumerate_recursive_sorted(Path::new(&cfg.data_folder))
            .into_iter()
            .filter(|f| {
                source_exts.iter().any(|e| {
                    f.to_string_lossy()
                        .to_lowercase()
                        .ends_with(&e.to_lowercase())
                })
            })
            .collect();
        send(ToolboxMsg::GandaProgress {
            value: 0,
            max: data_files.len(),
        });
        let data_folder = PathBuf::from(&cfg.data_folder);
        if is_master_dir {
            // Cari PSD/PSB di master (source of truth) + gambar bila
            // format gambar dipilih. Master tetap PSD agar layer tersimpan.
            let master_exts = [".psd", ".psb", ".jpg", ".jpeg", ".png"];
            let master_files: Vec<PathBuf> =
                enumerate_recursive_sorted(&master_path)
                    .into_iter()
                    .filter(|f| {
                        master_exts.iter().any(|e| {
                            f.to_string_lossy()
                                .to_lowercase()
                                .ends_with(&e.to_lowercase())
                        })
                    })
                    .collect();
            let mut psd_map: HashMap<String, PathBuf> = HashMap::new();
            let psd_files: Vec<&PathBuf> = master_files
                .iter()
                .filter(|f| has_extension(f, &["psd", "psb"]))
                .collect();
            for mf in &psd_files {
                let rel_dir = Path::new(&rel_path(&master_path, mf))
                    .parent()
                    .map(|p| p.to_string_lossy().replace('\\', "/"))
                    .unwrap_or_default();
                let rel_dir = rel_dir.trim().to_string();
                psd_map.entry(rel_dir).or_insert_with(|| (*mf).clone());
            }
            // Bila tidak ada PSD, pakai gambar sebagai fallback map.
            if psd_map.is_empty() {
                for mf in &master_files {
                    let rel_dir = Path::new(&rel_path(&master_path, mf))
                        .parent()
                        .map(|p| p.to_string_lossy().replace('\\', "/"))
                        .unwrap_or_default();
                    let rel_dir = rel_dir.trim().to_string();
                    psd_map.entry(rel_dir).or_insert_with(|| (*mf).clone());
                }
            }
            let fallback_psd: Option<PathBuf> = psd_files
                .first()
                .map(|p| (*p).clone())
                .or_else(|| master_files.first().cloned());
            let mut used_parent_match = false;
            for (i, df) in data_files.iter().enumerate() {
                if is_cancelled(&cancel) {
                    break;
                }
                let rel = rel_path(&data_folder, df);
                let rel_dir = Path::new(&rel)
                    .parent()
                    .map(|p| p.to_string_lossy().replace('\\', "/"))
                    .unwrap_or_default();
                let rel_dir = rel_dir.trim().to_string();
                // Master dicari di folder yang sama dulu; kalau tidak
                // ada, naik ke folder induk.
                let mut selected: Option<PathBuf> = None;
                let mut probe = rel_dir.clone();
                loop {
                    if let Some(mapped) = psd_map.get(&probe) {
                        selected = Some(mapped.clone());
                        if !probe.eq_ignore_ascii_case(&rel_dir) {
                            used_parent_match = true;
                        }
                        break;
                    }
                    if probe.is_empty() {
                        break;
                    }
                    probe = Path::new(&probe)
                        .parent()
                        .map(|p| p.to_string_lossy().replace('\\', "/"))
                        .unwrap_or_default();
                }
                let Some(selected_master) = selected.or_else(|| fallback_psd.clone()) else {
                    send(ToolboxMsg::GandaLog(format!(
                        "[FAIL] Master PSD tidak ditemukan untuk {rel}"
                    )));
                    send(ToolboxMsg::GandaProgress {
                        value: i + 1,
                        max: data_files.len(),
                    });
                    continue;
                };
                let data_name = df
                    .file_stem()
                    .map(|s| s.to_string_lossy().to_string())
                    .unwrap_or_default();
                let target_name = compute_target_name(&data_name);
                let master_ext = selected_master
                    .extension()
                    .map(|e| format!(".{}", e.to_string_lossy()))
                    .unwrap_or_default();
                let target_dir = if rel_dir.is_empty() {
                    master_path.clone()
                } else {
                    master_path.join(rel_dir.replace('/', &std::path::MAIN_SEPARATOR.to_string()))
                };
                let _ = fs::create_dir_all(&target_dir);
                let target_path = target_dir.join(format!("{target_name}{master_ext}"));
                if !target_path.exists() {
                    match fs::copy(&selected_master, &target_path) {
                        Ok(_) => send(ToolboxMsg::GandaLog(format!(
                            "[OK] Dibuat: {rel} -> {}",
                            target_path
                                .file_name()
                                .map(|n| n.to_string_lossy().to_string())
                                .unwrap_or_default()
                        ))),
                        Err(e) => send(ToolboxMsg::GandaLog(format!("[FAIL] {rel} -> {e}"))),
                    }
                } else {
                    send(ToolboxMsg::GandaLog(format!(
                        "[SKIP] {rel} sudah ada di master"
                    )));
                }
                send(ToolboxMsg::GandaProgress {
                    value: i + 1,
                    max: data_files.len(),
                });
            }
            if used_parent_match {
                send(ToolboxMsg::GandaLog(
                    "[INFO] Sebagian master PSD diambil dari folder induk (data lebih dalam dari master)"
                        .to_string(),
                ));
            }
        } else {
            // Single master file: salinan dibuat di struktur subfolder
            // yang sama dengan folder data.
            let master_dir = master_path
                .parent()
                .map(|p| p.to_path_buf())
                .unwrap_or_default();
            for (i, df) in data_files.iter().enumerate() {
                if is_cancelled(&cancel) {
                    break;
                }
                let rel = rel_path(&data_folder, df);
                let rel_dir = Path::new(&rel)
                    .parent()
                    .map(|p| p.to_string_lossy().replace('\\', "/"))
                    .unwrap_or_default();
                let rel_dir = rel_dir.trim().to_string();
                let target_dir = if rel_dir.is_empty() {
                    master_dir.clone()
                } else {
                    master_dir.join(rel_dir.replace('/', &std::path::MAIN_SEPARATOR.to_string()))
                };
                let _ = fs::create_dir_all(&target_dir);
                let data_name = df
                    .file_stem()
                    .map(|s| s.to_string_lossy().to_string())
                    .unwrap_or_default();
                let target_name = compute_target_name(&data_name);
                let master_ext = master_path
                    .extension()
                    .map(|e| format!(".{}", e.to_string_lossy()))
                    .unwrap_or_default();
                let new_path = target_dir.join(format!("{target_name}{master_ext}"));
                if !new_path.exists() {
                    match fs::copy(&master_path, &new_path) {
                        Ok(_) => {
                            send(ToolboxMsg::GandaLog(format!("[OK] Dibuat: {rel}")))
                        }
                        Err(e) => send(ToolboxMsg::GandaLog(format!("[FAIL] {rel} -> {e}"))),
                    }
                } else {
                    send(ToolboxMsg::GandaLog(format!(
                        "[SKIP] {rel} sudah ada"
                    )));
                }
                send(ToolboxMsg::GandaProgress {
                    value: i + 1,
                    max: data_files.len(),
                });
            }
        }
        send(ToolboxMsg::GandaStatus(format!(
            "Selesai. {} file diproses dari folder data.",
            data_files.len()
        )));
    } else {
        // Mode manual: master HARUS single file.
        if is_master_dir {
            send(ToolboxMsg::GandaStatus(
                "Mode duplikat manual memerlukan single master file, bukan folder."
                    .to_string(),
            ));
            send(ToolboxMsg::GandaDone);
            return;
        }
        let directory = master_path
            .parent()
            .map(|p| p.to_path_buf())
            .unwrap_or_default();
        let original_stem = master_path
            .file_stem()
            .map(|s| s.to_string_lossy().to_string())
            .unwrap_or_default();
        let extension = master_path
            .extension()
            .map(|e| format!(".{}", e.to_string_lossy()))
            .unwrap_or_default();
        let base = if cfg.custom_base_name.trim().is_empty() {
            original_stem
        } else {
            cfg.custom_base_name.clone()
        };
        send(ToolboxMsg::GandaProgress {
            value: 0,
            max: cfg.duplicate_count.max(0) as usize,
        });
        for i in 0..cfg.duplicate_count.max(0) {
            if is_cancelled(&cancel) {
                break;
            }
            let current = cfg.start_number + i;
            let new_name = format!("{}{}{}{}", base, cfg.separator, current, extension);
            let new_path = directory.join(&new_name);
            if !new_path.exists() {
                match fs::copy(&master_path, &new_path) {
                    Ok(_) => send(ToolboxMsg::GandaLog(format!("[OK] Dibuat: {new_name}"))),
                    Err(e) => send(ToolboxMsg::GandaLog(format!("[FAIL] {new_name} -> {e}"))),
                }
            } else {
                send(ToolboxMsg::GandaLog(format!(
                    "[SKIP] {new_name} sudah ada"
                )));
            }
            send(ToolboxMsg::GandaProgress {
                value: (i + 1) as usize,
                max: cfg.duplicate_count.max(0) as usize,
            });
        }
        send(ToolboxMsg::GandaStatus(format!(
            "Selesai. {} file manual diproses.",
            cfg.duplicate_count
        )));
    }
    send(ToolboxMsg::GandaDone);
}

// =====================================================================
// MANTRA BUCIN (PsdBucin) — port `PsdBucinViewModel.cs` (522 baris)
// =====================================================================

/// Hasil `ValidateSetupAsync`: teks status + boleh mulai atau tidak.
#[derive(Debug, Clone, PartialEq)]
pub struct BucinValidate {
    pub status_text: String,
    pub can_start: bool,
}

/// Port PERSIS `ValidateSetupAsync` (hitung rekursif; PSD/PSB di
/// master, JPG/JPEG/PNG di foto).
pub fn bucin_validate(master: &str, photo: &str) -> BucinValidate {
    if master.trim().is_empty() && photo.trim().is_empty() {
        return BucinValidate {
            status_text: "Menunggu Folder...".to_string(),
            can_start: false,
        };
    }
    if master.trim().is_empty() || photo.trim().is_empty() {
        return BucinValidate {
            status_text: "Pilih kedua folder terlebih dahulu".to_string(),
            can_start: false,
        };
    }
    let (psd_count, jpg_count) = match bucin_count_folders(master, photo) {
        Ok(v) => v,
        Err(e) => {
            return BucinValidate {
                status_text: format!("Error: {e}"),
                can_start: false,
            }
        }
    };
    if psd_count == 0 {
        BucinValidate {
            status_text: "Peringatan: Tidak ada PSD di folder Master".to_string(),
            can_start: false,
        }
    } else if jpg_count == 0 {
        BucinValidate {
            status_text: "Peringatan: Tidak ada Foto di folder".to_string(),
            can_start: false,
        }
    } else {
        BucinValidate {
            status_text: format!("Siap: {psd_count} Template • {jpg_count} Foto"),
            can_start: true,
        }
    }
}

fn bucin_count_folders(master: &str, photo: &str) -> Result<(usize, usize), String> {
    let mut psd = 0usize;
    let mut jpg = 0usize;
    if Path::new(master).is_dir() {
        for f in enumerate_recursive_sorted(Path::new(master)) {
            if has_extension(&f, &["psd", "psb"]) {
                psd += 1;
            }
        }
    }
    if Path::new(photo).is_dir() {
        for f in enumerate_recursive_sorted(Path::new(photo)) {
            if has_extension(&f, &["jpg", "jpeg", "png"]) {
                jpg += 1;
            }
        }
    }
    Ok((psd, jpg))
}

/// Data siap proses (C# `PrepareData`): master PSD diurutkan RelPath
/// lowercase; foto JPG diurutkan RelPath lowercase. PERHATIAN —
///
/// C# `PrepareData` hanya mengambil `.jpg`/`.jpeg` untuk foto
/// (BUKAN `.png`), walau `ValidateSetupAsync` menghitung `.png` juga.
/// Perilaku itu dipertahankan persis (quirk C#, bukan bug port).
pub struct BucinPrepared {
    /// (rel path, full path) master PSD/PSB.
    pub psd_masters: Vec<(String, PathBuf)>,
    /// (full path, rel path) foto JPG/JPEG.
    pub jpg_photos: Vec<(PathBuf, String)>,
}

pub fn bucin_prepare(master: &str, photo: &str) -> BucinPrepared {
    let mut psd_masters: Vec<(String, PathBuf)> = Vec::new();
    if Path::new(master).is_dir() {
        for f in enumerate_recursive_sorted(Path::new(master)) {
            if has_extension(&f, &["psd", "psb"]) {
                psd_masters.push((rel_path(Path::new(master), &f), f));
            }
        }
    }
    let mut jpg_photos: Vec<(PathBuf, String)> = Vec::new();
    if Path::new(photo).is_dir() {
        for f in enumerate_recursive_sorted(Path::new(photo)) {
            if has_extension(&f, &["jpg", "jpeg"]) {
                jpg_photos.push((f.clone(), rel_path(Path::new(photo), &f)));
            }
        }
    }
    BucinPrepared {
        psd_masters,
        jpg_photos,
    }
}

/// Satu tombol shortcut viewer manual (C# `ManualPsdButton`).
#[derive(Debug, Clone)]
pub struct ManualButton {
    pub name: String,
    pub path: String,
    pub key: String,
    pub color: String,
}

/// Warna tombol berputar (C# `StartManualViewer`).
pub const BUCIN_BUTTON_COLORS: [&str; 5] =
    ["#4F46E5", "#16A34A", "#D97706", "#9333EA", "#E11D48"];

/// Port `StartManualViewer` (bagian bangun tombol): nama = nama file
/// tanpa ekstensi dari rel path; shortcut `1`..`9`, lalu `?`.
pub fn bucin_manual_buttons(masters: &[(String, PathBuf)]) -> Vec<ManualButton> {
    masters
        .iter()
        .enumerate()
        .map(|(i, (rel, full))| {
            let name = Path::new(rel)
                .file_stem()
                .map(|s| s.to_string_lossy().to_string())
                .unwrap_or_else(|| rel.clone());
            let key = if i + 1 <= 9 {
                (i + 1).to_string()
            } else {
                "?".to_string()
            };
            ManualButton {
                name,
                path: full.to_string_lossy().to_string(),
                key,
                color: BUCIN_BUTTON_COLORS[i % BUCIN_BUTTON_COLORS.len()].to_string(),
            }
        })
        .collect()
}

/// Port `ProcessSingleManualAsync` (bagian salin file, tanpa async):
/// target = `<MasterDirectory>/<ComputeTargetName(nama jpg)><ext master>`.
/// Mengembalikan baris log `[OK] <rel> -> <master>` / `[EXIST] <rel>` /
/// `[FAIL] <rel> -> <pesan>`.
pub fn bucin_process_single(
    master_dir: &Path,
    jpg_rel: &str,
    master_path: &Path,
) -> String {
    let master_name = master_path
        .file_stem()
        .map(|s| s.to_string_lossy().to_string())
        .unwrap_or_default();
    let jpg_file = Path::new(jpg_rel)
        .file_name()
        .map(|s| s.to_string_lossy().to_string())
        .unwrap_or_else(|| jpg_rel.to_string());
    let jpg_stem = Path::new(&jpg_file)
        .file_stem()
        .map(|s| s.to_string_lossy().to_string())
        .unwrap_or_default();
    let tname = compute_target_name(&jpg_stem);
    let ext = master_path
        .extension()
        .map(|e| format!(".{}", e.to_string_lossy()))
        .unwrap_or_default();
    let dst = master_dir.join(format!("{tname}{ext}"));
    if dst.exists() {
        return format!("[EXIST] {jpg_rel}");
    }
    match fs::copy(master_path, &dst) {
        Ok(_) => format!("[OK] {jpg_rel} -> {master_name}"),
        Err(e) => format!("[FAIL] {jpg_rel} -> {e}"),
    }
}

/// Port `ProcessManualFilesAsync` — jalan di thread worker: untuk tiap
/// file drop yang valid (jpg/jpeg/png), salin `fallbackPsd` (master
/// pertama) ke folder file itu dengan nama target; bila sudah ada,
/// lewati diam-diam (tanpa log, seperti C#). Akhir: `BucinStatus`
/// "Selesai (Manual)" + `BucinDone`.
pub fn bucin_process_manual_files(
    master_dir: &str,
    dropped: Vec<PathBuf>,
    cancel: CancelFlag,
    tx: std::sync::mpsc::Sender<ToolboxMsg>,
) {
    let master_path = PathBuf::from(master_dir);
    if !master_path.is_dir() {
        let _ = tx.send(ToolboxMsg::BucinStatus(
            "Pilih Folder Master PSD terlebih dahulu!".to_string(),
        ));
        let _ = tx.send(ToolboxMsg::BucinDone);
        return;
    }
    let master_files: Vec<PathBuf> = enumerate_recursive_sorted(&master_path)
        .into_iter()
        .filter(|f| has_extension(f, &["psd", "psb"]))
        .collect();
    if master_files.is_empty() {
        let _ = tx.send(ToolboxMsg::BucinStatus(
            "Tidak ada file PSD di folder Master!".to_string(),
        ));
        let _ = tx.send(ToolboxMsg::BucinDone);
        return;
    }
    let valid: Vec<PathBuf> = dropped
        .into_iter()
        .filter(|f| has_extension(f, &["jpg", "jpeg", "png"]))
        .collect();
    let total = valid.len();
    let _ = tx.send(ToolboxMsg::BucinProgress {
        value: 0,
        max: total,
        text: String::new(),
    });
    let fallback = master_files[0].clone();
    let fallback_ext = fallback
        .extension()
        .map(|e| format!(".{}", e.to_string_lossy()))
        .unwrap_or_default();
    for (i, file) in valid.iter().enumerate() {
        if is_cancelled(&cancel) {
            break;
        }
        let fname = file
            .file_name()
            .map(|s| s.to_string_lossy().to_string())
            .unwrap_or_default();
        let _ = tx.send(ToolboxMsg::BucinProgress {
            value: i + 1,
            max: total,
            text: format!("Manual: {fname}"),
        });
        let stem = file
            .file_stem()
            .map(|s| s.to_string_lossy().to_string())
            .unwrap_or_default();
        let tname = compute_target_name(&stem);
        let tdir = file.parent().map(|p| p.to_path_buf()).unwrap_or_default();
        let dst = tdir.join(format!("{tname}{fallback_ext}"));
        if !dst.exists() {
            if fs::copy(&fallback, &dst).is_ok() {
                let _ = tx.send(ToolboxMsg::BucinLog(format!("[OK] {tname}")));
            }
        }
    }
    let _ = tx.send(ToolboxMsg::BucinStatus("Selesai (Manual)".to_string()));
    let _ = tx.send(ToolboxMsg::BucinDone);
}

/// Decode satu foto viewer manual (dipanggil thread worker): baca file
/// → downscale (Lanczos3, sisi panjang max 1200px — pola avatar) →
/// rotasi 270 bila landscape, 0 bila portrait (C# `LoadNextImage`).
/// `None` bila file bukan gambar valid.
pub fn bucin_decode_viewer_image(path: &Path) -> Option<(image::RgbaImage, i32)> {
    let bytes = fs::read(path).ok()?;
    if bytes.is_empty() {
        return None;
    }
    let img = image::load_from_memory(&bytes).ok()?;
    let (w, h) = (img.width(), img.height());
    if w == 0 || h == 0 {
        return None;
    }
    let rotation = if w > h { 270 } else { 0 };
    let max_side = 1200u32;
    let scaled = if w.max(h) > max_side {
        let (nw, nh) = if w >= h {
            (max_side, ((h as u64 * max_side as u64) / w as u64).max(1) as u32)
        } else {
            (((w as u64 * max_side as u64) / h as u64).max(1) as u32, max_side)
        };
        img.resize(nw, nh, image::imageops::FilterType::Lanczos3)
    } else {
        img
    };
    Some((scaled.to_rgba8(), rotation))
}

// =====================================================================
// PSD BUCIN — mode ketik (C# `ExecuteTypingMode`)
// =====================================================================

/// Port `ExecuteTypingMode` langkah 2–5 (langkah 1, `SelectedPsdButton`,
/// tidak ada di port — klik tombol langsung mengeksekusi, bukan memilih):
/// shortcut persis → nama persis → awalan nama → substring, semua
/// case-insensitive, urutan tombol = urutan master. `None` bila tidak
/// ada yang cocok / query kosong.
pub fn bucin_typing_match(buttons: &[ManualButton], query: &str) -> Option<String> {
    let q = query.trim();
    if q.is_empty() {
        return None;
    }
    let q_lower = q.to_lowercase();
    if let Some(b) = buttons.iter().find(|b| b.key.eq_ignore_ascii_case(q)) {
        return Some(b.path.clone());
    }
    if let Some(b) = buttons.iter().find(|b| b.name.eq_ignore_ascii_case(q)) {
        return Some(b.path.clone());
    }
    if let Some(b) = buttons
        .iter()
        .find(|b| b.name.to_lowercase().starts_with(&q_lower))
    {
        return Some(b.path.clone());
    }
    buttons
        .iter()
        .find(|b| b.name.to_lowercase().contains(&q_lower))
        .map(|b| b.path.clone())
}

// =====================================================================
// MANTRA NAMA (mode sederhana) — port bagian bawah
// `MantraNamaViewModel.cs` (pengaturan, preview, eksekusi rename)
// =====================================================================

/// Pengaturan find/replace (C# `MantraNamaSettings`, JSON di
/// `%APPDATA%\BMachine\mantra-nama-settings.json`).
#[derive(Debug, Clone, PartialEq, serde::Serialize, serde::Deserialize)]
pub struct NamaSettings {
    #[serde(rename = "useRegex", default)]
    pub use_regex: bool,
    #[serde(rename = "caseSensitive", default)]
    pub case_sensitive: bool,
    #[serde(rename = "matchAllOccurrences", default = "nama_default_match_all")]
    pub match_all: bool,
    #[serde(rename = "excludeExtension", default = "nama_default_exclude_ext")]
    pub exclude_ext: bool,
}

fn nama_default_match_all() -> bool {
    true
}

fn nama_default_exclude_ext() -> bool {
    true
}

impl Default for NamaSettings {
    fn default() -> Self {
        Self {
            use_regex: false,
            case_sensitive: false,
            match_all: true,
            exclude_ext: true,
        }
    }
}

/// Path file pengaturan (C# `SettingsPath` — nama file sama, tapi
/// DIPISAH dari C# (keputusan abeng 1 Des 2026): port menyimpan di
/// `%APPDATA%\BMachine-Rust`, bukan lagi folder `BMachine` bersama;
/// isi lama di-seed sekali dari folder C# saat pertama jalan).
pub fn nama_settings_path() -> PathBuf {
    crate::db::rust_app_data_dir().join("mantra-nama-settings.json")
}

pub fn load_nama_settings() -> NamaSettings {
    let Ok(text) = fs::read_to_string(nama_settings_path()) else {
        return NamaSettings::default();
    };
    serde_json::from_str(&text).unwrap_or_default()
}

pub fn save_nama_settings(settings: &NamaSettings) {
    let path = nama_settings_path();
    if let Some(dir) = path.parent() {
        let _ = fs::create_dir_all(dir);
    }
    if let Ok(json) = serde_json::to_string_pretty(settings) {
        let _ = fs::write(path, json);
    }
}

/// Satu baris preview rename (C# `RenamePreviewItem`, mode sederhana).
#[derive(Debug, Clone, PartialEq)]
pub struct NamaItem {
    pub original_name: String,
    pub original_path: String,
    pub new_name: String,
}

impl NamaItem {
    pub fn new(path: &Path) -> Self {
        let name = path
            .file_name()
            .map(|s| s.to_string_lossy().to_string())
            .unwrap_or_default();
        Self {
            original_name: name.clone(),
            original_path: path.to_string_lossy().to_string(),
            new_name: name,
        }
    }
}

/// Port `AddFiles`: gabung file baru (natural sort, dedup per path).
/// Mengembalikan daftar master yang diperbarui.
pub fn nama_add_files(master: &mut Vec<NamaItem>, files: &[PathBuf]) {
    let mut sorted: Vec<PathBuf> = files.to_vec();
    sorted.sort_by(|a, b| natural_cmp_ci(&a.to_string_lossy(), &b.to_string_lossy()));
    for f in sorted {
        let key = f.to_string_lossy().to_lowercase();
        if !master
            .iter()
            .any(|x| x.original_path.to_lowercase() == key)
        {
            master.push(NamaItem::new(&f));
        }
    }
}

/// Port `ApplyFilter` + `RefreshPreview`: filter nama (contains,
/// case-insensitive) lalu hitung nama baru untuk tiap baris.
/// Mengembalikan (baris preview, jumlah berubah, teks status).
/// Pesan status PERSIS C#: "Pilih file atau folder sumber terlebih
/// dahulu" / "Masukkan teks yang ingin dicari" / "Regex tidak valid" /
/// "N file akan diubah".
pub fn nama_refresh_preview(
    master: &[NamaItem],
    filter: &str,
    find: &str,
    replace: &str,
    settings: &NamaSettings,
) -> (Vec<NamaItem>, usize, String) {
    let mut preview: Vec<NamaItem> = master
        .iter()
        .filter(|x| {
            filter.trim().is_empty()
                || x
                    .original_name
                    .to_lowercase()
                    .contains(&filter.to_lowercase())
        })
        .cloned()
        .collect();
    if preview.is_empty() {
        return (
            preview,
            0,
            "Pilih file atau folder sumber terlebih dahulu".to_string(),
        );
    }
    if find.is_empty() {
        for item in &mut preview {
            item.new_name = item.original_name.clone();
        }
        return (
            preview,
            0,
            "Masukkan teks yang ingin dicari".to_string(),
        );
    }
    let regex = match build_find_regex(find, settings) {
        Ok(r) => r,
        Err(_) => {
            for item in &mut preview {
                item.new_name = item.original_name.clone();
            }
            return (preview, 0, "Regex tidak valid".to_string());
        }
    };
    let mut changed = 0usize;
    for item in &mut preview {
        let (target, extension) = if settings.exclude_ext {
            let p = Path::new(&item.original_name);
            let ext = p
                .extension()
                .map(|e| format!(".{}", e.to_string_lossy()))
                .unwrap_or_default();
            let stem = p
                .file_stem()
                .map(|s| s.to_string_lossy().to_string())
                .unwrap_or_else(|| item.original_name.clone());
            (stem, ext)
        } else {
            (item.original_name.clone(), String::new())
        };
        // C#: `regex.Replace(target, ReplaceText, maxReplacements)` —
        // maxReplacements -1 = semua, 1 = pertama saja. `regex` crate:
        // `replacen` untuk 1, `replace_all` untuk semua.
        let mut new_target = if settings.match_all {
            regex
                .replace_all(&target, replace)
                .into_owned()
        } else {
            regex.replacen(&target, 1, replace).into_owned()
        };
        // `replace_all` dengan `$`-capture di teks pengganti: C#
        // menafsirkan `$1` sebagai grup; `regex` crate juga memakai
        // `$` — perilaku sama untuk pengganti polos maupun `$1`.
        new_target.push_str(&extension);
        if new_target != item.original_name {
            changed += 1;
        }
        item.new_name = new_target;
    }
    (preview, changed, format!("{changed} file akan diubah"))
}

fn build_find_regex(find: &str, settings: &NamaSettings) -> Result<Regex, regex::Error> {
    let pattern = if settings.use_regex {
        find.to_string()
    } else {
        regex::escape(find)
    };
    let mut builder = regex::RegexBuilder::new(&pattern);
    builder.case_insensitive(!settings.case_sensitive);
    builder.build()
}

/// Port `RemoveParentheses`: preset cepat "Hapus Kurung".
/// Mengembalikan (find, replace, use_regex, status).
pub fn nama_remove_parentheses() -> (String, String, bool, String) {
    (
        r"\(\s*\)|\([^)]*\)".to_string(),
        String::new(),
        true,
        "Siap hapus semua kurung (1) → 1 | (teks) → kosong".to_string(),
    )
}

/// Port `ExecuteRenameAsync` — jalan di thread worker: untuk tiap
/// baris yang namanya berubah, pindah ke `<source_dir>/<nama baru>`
/// BILA tujuan belum ada (tujuan sudah ada = lewati diam-diam, seperti
/// C#). Baris yang berhasil di-rename dikembalikan (path LAMA + nama
/// baru) supaya UI memperbarui daftar. Akhir: `NamaStatus`
/// "Selesai. N file berhasil direname." / "Error: ..." + `NamaDone`.
/// `source_dir` adalah C# `SourceDirectory` (bukan folder tiap file).
pub fn nama_execute(
    items: Vec<NamaItem>,
    source_dir: &str,
    tx: std::sync::mpsc::Sender<ToolboxMsg>,
) {
    let source = PathBuf::from(source_dir);
    let mut count = 0usize;
    let mut renamed: Vec<NamaItem> = Vec::new();
    let result: Result<(), String> = (|| {
        for item in &items {
            if item.original_name == item.new_name {
                continue;
            }
            let old_path = PathBuf::from(&item.original_path);
            let new_path = source.join(&item.new_name);
            if !new_path.exists() {
                fs::rename(&old_path, &new_path).map_err(|e| e.to_string())?;
                // Item yang dikembalikan MEMBAWA path/nama LAMA
                // (original_*) + nama baru (new_name) — penerima
                // mencocokkan lewat original_path lama, lalu menghitung
                // path baru sendiri (parent lama + new_name).
                renamed.push(item.clone());
                count += 1;
            }
        }
        Ok(())
    })();
    // Urutan pesan: NamaRenamed DULU (UI memperbarui daftar + preview),
    // baru NamaStatus (teks akhir "Selesai..." tidak tertimpa preview).
    let _ = tx.send(ToolboxMsg::NamaRenamed(renamed));
    match result {
        Ok(()) => {
            let _ = tx.send(ToolboxMsg::NamaStatus(format!(
                "Selesai. {count} file berhasil direname."
            )));
        }
        Err(e) => {
            let _ = tx.send(ToolboxMsg::NamaStatus(format!("Error: {e}")));
        }
    }
    let _ = tx.send(ToolboxMsg::NamaDone);
}

// =====================================================================
// MANTRA NAMA (mode advanced) — port logika pairing/rename
// `MantraNamaViewModel.cs` bagian advanced
// =====================================================================

/// Satu file di panel advanced (C# `RenamePreviewItem` + header folder).
#[derive(Debug, Clone, PartialEq)]
pub struct AdvFile {
    pub name: String,
    pub path: String,
    pub folder_name: String,
    pub folder_label: String,
    pub is_header: bool,
    /// Teks jumlah file header folder ("N file", C# `NewName` header).
    /// Kosong untuk baris file biasa.
    pub header_count: String,
    /// Sudah terpasang di `AdvancedPairs` (badge TERPASANG).
    pub is_paired: bool,
}

/// Satu usulan pasangan (C# `AdvancedRenamePair`).
#[derive(Debug, Clone)]
pub struct AdvPair {
    pub reference_name: String,
    pub reference_path: String,
    pub target_name: String,
    pub target_path: String,
    pub result_name: String,
    pub is_reviewed: bool,
    pub is_selected_for_bulk: bool,
    pub status: String,
}

impl AdvPair {
    pub fn review_label(&self) -> &'static str {
        if self.is_reviewed {
            "SUDAH DITINJAU"
        } else {
            "BELUM DITINJAU"
        }
    }
}

/// Filter file advanced (C# `AdvancedFileFilters`).
pub fn adv_matches_filter(path: &Path, filter: &str) -> bool {
    if filter.trim().is_empty() || filter.eq_ignore_ascii_case("Semua gambar") {
        return true;
    }
    let ext = path
        .extension()
        .map(|e| e.to_string_lossy().to_lowercase())
        .unwrap_or_default();
    if filter.to_lowercase().contains("jpg") || filter.to_lowercase().contains("jpeg") {
        return ext == "jpg" || ext == "jpeg";
    }
    ext == filter.trim().to_lowercase()
}

fn adv_relative_folder(root: &Path, file: &Path) -> String {
    let dir = file.parent().map(|p| p.to_path_buf()).unwrap_or_default();
    if dir == root {
        return ".".to_string();
    }
    match dir.strip_prefix(root) {
        Ok(rel) => {
            let s = rel.to_string_lossy().replace('\\', "/");
            if s.is_empty() {
                ".".to_string()
            } else {
                s
            }
        }
        Err(_) => file
            .parent()
            .and_then(|p| p.file_name())
            .map(|n| n.to_string_lossy().to_string())
            .unwrap_or_default(),
    }
}

/// Port `LoadAdvancedFiles`: muat file gambar (maks 10.000), urutkan
/// natural (per folder bila grouping aktif, lalu nama; atau per tipe
/// bila sort = "Tipe"). Mengembalikan daftar master (tanpa header —
/// header folder dibuat saat membangun daftar tampil, C#
/// `BuildDisplayList`).
pub fn adv_load_files(
    directory: &str,
    filter: &str,
    sort_by: &str,
    include_subfolders: bool,
    group_by_folder: bool,
) -> Vec<AdvFile> {
    let root = PathBuf::from(directory);
    if !root.is_dir() {
        return Vec::new();
    }
    let files: Vec<PathBuf> = if include_subfolders {
        enumerate_recursive_sorted(&root)
    } else {
        let Ok(rd) = fs::read_dir(&root) else {
            return Vec::new();
        };
        let mut v: Vec<PathBuf> = rd
            .flatten()
            .map(|e| e.path())
            .filter(|p| p.is_file())
            .collect();
        v.sort_by(|a, b| natural_cmp_ci(&a.to_string_lossy(), &b.to_string_lossy()));
        v
    };
    let mut files: Vec<PathBuf> = files
        .into_iter()
        .filter(|f| is_supported_image(f) && adv_matches_filter(f, filter))
        .take(10_000)
        .collect();
    let group = include_subfolders && group_by_folder;
    let by_type = sort_by.eq_ignore_ascii_case("Tipe");
    if group {
        files.sort_by(|a, b| {
            let fa = adv_relative_folder(&root, a);
            let fb = adv_relative_folder(&root, b);
            natural_cmp_ci(&fa, &fb)
                .then_with(|| {
                    if by_type {
                        natural_cmp_ci(
                            &a.extension()
                                .map(|e| e.to_string_lossy().to_string())
                                .unwrap_or_default(),
                            &b.extension()
                                .map(|e| e.to_string_lossy().to_string())
                                .unwrap_or_default(),
                        )
                    } else {
                        Ordering::Equal
                    }
                })
                .then_with(|| {
                    natural_cmp_ci(
                        &a.file_name().map(|n| n.to_string_lossy().to_string()).unwrap_or_default(),
                        &b.file_name().map(|n| n.to_string_lossy().to_string()).unwrap_or_default(),
                    )
                })
        });
    } else if by_type {
        files.sort_by(|a, b| {
            natural_cmp_ci(
                &a.extension()
                    .map(|e| e.to_string_lossy().to_string())
                    .unwrap_or_default(),
                &b.extension()
                    .map(|e| e.to_string_lossy().to_string())
                    .unwrap_or_default(),
            )
            .then_with(|| {
                natural_cmp_ci(
                    &a.file_name().map(|n| n.to_string_lossy().to_string()).unwrap_or_default(),
                    &b.file_name().map(|n| n.to_string_lossy().to_string()).unwrap_or_default(),
                )
            })
        });
    } else {
        files.sort_by(|a, b| natural_cmp_ci(&a.to_string_lossy(), &b.to_string_lossy()));
    }
    files
        .into_iter()
        .map(|f| {
            let folder_label = if group {
                adv_relative_folder(&root, &f)
            } else {
                String::new()
            };
            let folder_name = if group {
                f.parent()
                    .map(|p| p.to_string_lossy().to_string())
                    .unwrap_or_default()
            } else {
                String::new()
            };
            AdvFile {
                name: f
                    .file_name()
                    .map(|n| n.to_string_lossy().to_string())
                    .unwrap_or_default(),
                path: f.to_string_lossy().to_string(),
                folder_name,
                folder_label,
                is_header: false,
                header_count: String::new(),
                is_paired: false,
            }
        })
        .collect()
}

/// Port `BuildDisplayList`: filter nama + sisipkan header folder
/// (`IsHeader`, `NewName` = "N file") bila grouping aktif. Maks `max`
/// file (C# memakai 500 untuk tampilan).
pub fn adv_build_display_list(
    master: &[AdvFile],
    search: &str,
    max: usize,
) -> Vec<AdvFile> {
    let filtered: Vec<&AdvFile> = master
        .iter()
        .filter(|x| {
            search.trim().is_empty()
                || x.name.to_lowercase().contains(&search.to_lowercase())
        })
        .collect();
    let group = master.iter().any(|x| !x.folder_name.is_empty());
    let mut result: Vec<AdvFile> = Vec::new();
    if !group {
        for item in filtered.into_iter().take(max) {
            result.push(item.clone());
        }
        return result;
    }
    let mut last: Option<String> = None;
    let mut shown = 0usize;
    for item in &filtered {
        if last.as_deref() != Some(item.folder_name.as_str()) {
            last = Some(item.folder_name.clone());
            let count = filtered
                .iter()
                .filter(|x| x.folder_name.eq_ignore_ascii_case(&item.folder_name))
                .count();
            result.push(AdvFile {
                name: item.folder_label.clone(),
                path: String::new(),
                folder_name: item.folder_name.clone(),
                folder_label: item.folder_label.clone(),
                is_header: true,
                header_count: format!("{count} file"),
                is_paired: false,
            });
        }
        if shown >= max {
            break;
        }
        result.push((*item).clone());
        shown += 1;
    }
    result
}

/// Port `AutoPairByOrder`: pasangkan urutan ke-i referensi dengan
/// urutan ke-i target (maks 500 tiap sisi). `ResultName` = stem
/// referensi + ekstensi target. Status awal dihitung
/// `adv_refresh_pair_statuses`.
pub fn adv_auto_pair(refs: &[AdvFile], targets: &[AdvFile]) -> (Vec<AdvPair>, String) {
    let ref_list: Vec<&AdvFile> = refs.iter().take(500).collect();
    let tgt_list: Vec<&AdvFile> = targets.iter().take(500).collect();
    let count = ref_list.len().min(tgt_list.len());
    let mut pairs: Vec<AdvPair> = Vec::new();
    for i in 0..count {
        let r = ref_list[i];
        let t = tgt_list[i];
        let result = format!(
            "{}{}",
            Path::new(&r.name)
                .file_stem()
                .map(|s| s.to_string_lossy().to_string())
                .unwrap_or_default(),
            Path::new(&t.name)
                .extension()
                .map(|e| format!(".{}", e.to_string_lossy()))
                .unwrap_or_default()
        );
        pairs.push(AdvPair {
            reference_name: r.name.clone(),
            reference_path: r.path.clone(),
            target_name: t.name.clone(),
            target_path: t.path.clone(),
            result_name: result,
            is_reviewed: false,
            is_selected_for_bulk: false,
            status: String::new(),
        });
    }
    adv_refresh_pair_statuses(&mut pairs);
    let status = if count > 0 {
        format!("Draf awal dibuat: {count} pasangan BELUM DITINJAU. Urutan hanya saran awal—bukan pengenalan identitas visual. Periksa thumbnail dan koreksi target sebelum menandai ditinjau.")
    } else {
        "Tidak ada file untuk dibuatkan usulan".to_string()
    };
    (pairs, status)
}

/// Port `RefreshPairStatuses`: aturan status tiap pasangan, PERSIS C#
/// (urutan pengecekan sama): target belum dipilih / tidak ditemukan /
/// target ganda / nama tujuan ganda / nama tidak valid / tidak berubah
/// / tujuan sudah ada / belum ditinjau / Siap.
pub fn adv_refresh_pair_statuses(pairs: &mut [AdvPair]) {
    let mut target_counts: HashMap<String, usize> = HashMap::new();
    for p in pairs.iter() {
        if !p.target_path.trim().is_empty() {
            *target_counts
                .entry(p.target_path.to_lowercase())
                .or_insert(0) += 1;
        }
    }
    let duplicate_targets: HashSet<String> = target_counts
        .iter()
        .filter(|(_, c)| **c > 1)
        .map(|(k, _)| k.clone())
        .collect();
    let mut dest_counts: HashMap<String, usize> = HashMap::new();
    for p in pairs.iter() {
        if !p.target_path.trim().is_empty() && !p.result_name.trim().is_empty() {
            let dir = Path::new(&p.target_path)
                .parent()
                .map(|d| d.to_path_buf())
                .unwrap_or_default();
            let dest = dir.join(&p.result_name).to_string_lossy().to_lowercase();
            *dest_counts.entry(dest).or_insert(0) += 1;
        }
    }
    let duplicate_dests: HashSet<String> = dest_counts
        .iter()
        .filter(|(_, c)| **c > 1)
        .map(|(k, _)| k.clone())
        .collect();
    let reviewed_sources: HashSet<String> = pairs
        .iter()
        .filter(|p| p.is_reviewed && !p.target_path.trim().is_empty())
        .map(|p| p.target_path.to_lowercase())
        .collect();
    for p in pairs.iter_mut() {
        if p.target_path.trim().is_empty() {
            p.status = "Target belum dipilih".to_string();
            continue;
        }
        if !Path::new(&p.target_path).exists() {
            p.status = "Target tidak ditemukan".to_string();
            continue;
        }
        if duplicate_targets.contains(&p.target_path.to_lowercase()) {
            p.status = "Konflik: target ganda".to_string();
            continue;
        }
        let dest = Path::new(&p.target_path)
            .parent()
            .map(|d| d.join(&p.result_name))
            .unwrap_or_default();
        if duplicate_dests.contains(&dest.to_string_lossy().to_lowercase()) {
            p.status = "Konflik: nama tujuan ganda".to_string();
            continue;
        }
        if p.result_name.trim().is_empty()
            || Path::new(&p.result_name).file_name().map(|n| n.to_string_lossy().to_string())
                != Some(p.result_name.clone())
            || p.result_name.chars().any(|c| {
                ['<', '>', ':', '"', '/', '\\', '|', '?', '*'].contains(&c)
                    || (c as u32) < 32
            })
        {
            p.status = "Konflik: nama tidak valid".to_string();
            continue;
        }
        if dest
            .to_string_lossy()
            .eq_ignore_ascii_case(&p.target_path)
        {
            p.status = if p.is_reviewed {
                "Tidak berubah".to_string()
            } else {
                "Belum ditinjau".to_string()
            };
            continue;
        }
        if (dest.exists()) && !reviewed_sources.contains(&dest.to_string_lossy().to_lowercase()) {
            p.status = "Konflik: tujuan sudah ada".to_string();
            continue;
        }
        if !p.is_reviewed {
            p.status = "Belum ditinjau".to_string();
            continue;
        }
        p.status = "Siap".to_string();
    }
}

/// Port `RefreshUnmatchedFiles`: file referensi/target tanpa pasangan.
/// Mengembalikan (daftar tak-berpasangan, ringkasan).
pub fn adv_unmatched(
    refs: &[AdvFile],
    targets: &[AdvFile],
    pairs: &[AdvPair],
) -> (Vec<(String, String)>, String) {
    let refs_in_pairs: HashSet<String> = pairs
        .iter()
        .map(|p| p.reference_path.to_lowercase())
        .collect();
    let tgts_in_pairs: HashSet<String> = pairs
        .iter()
        .filter(|p| !p.target_path.trim().is_empty())
        .map(|p| p.target_path.to_lowercase())
        .collect();
    let unmatched_refs: Vec<&AdvFile> = refs
        .iter()
        .filter(|f| !refs_in_pairs.contains(&f.path.to_lowercase()))
        .collect();
    let unmatched_tgts: Vec<&AdvFile> = targets
        .iter()
        .filter(|f| !tgts_in_pairs.contains(&f.path.to_lowercase()))
        .collect();
    let mut out: Vec<(String, String)> = Vec::new();
    for f in &unmatched_refs {
        out.push(("Referensi".to_string(), f.name.clone()));
    }
    for f in &unmatched_tgts {
        out.push(("Foto".to_string(), f.name.clone()));
    }
    let mut parts: Vec<String> = Vec::new();
    if !unmatched_refs.is_empty() {
        let names: Vec<String> = unmatched_refs
            .iter()
            .take(4)
            .map(|f| f.name.clone())
            .collect();
        parts.push(format!(
            "referensi tanpa pasangan ({}): {}",
            unmatched_refs.len(),
            names.join(", ")
        ));
    }
    if !unmatched_tgts.is_empty() {
        let names: Vec<String> = unmatched_tgts
            .iter()
            .take(4)
            .map(|f| f.name.clone())
            .collect();
        parts.push(format!(
            "foto tanpa pasangan ({}): {}",
            unmatched_tgts.len(),
            names.join(", ")
        ));
    }
    if refs.len() > 500 || targets.len() > 500 {
        parts.push("daftar usulan dibatasi 500 file per sisi".to_string());
    }
    let summary = if parts.is_empty() {
        "Tidak ada file tersisa tanpa pasangan.".to_string()
    } else {
        parts.join(" · ")
    };
    (out, summary)
}

/// Satu operasi rename terencana (C# `PlannedRenameOperation`).
#[derive(Debug, Clone)]
pub struct RenameOp {
    pub pair_index: Option<usize>,
    pub source: PathBuf,
    pub dest: PathBuf,
}

/// Port `BuildRenameOperations`: dari pasangan yang siap — operasi
/// utama (target → ResultName) + file pendamping (siblings: file
/// dengan stem sama, ekstensi lain, di folder yang sama) bila
/// `rename_siblings` aktif.
pub fn adv_build_operations(
    pairs: &[AdvPair],
    rename_siblings: bool,
) -> Result<Vec<RenameOp>, String> {
    let mut ops: Vec<RenameOp> = Vec::new();
    let primary: HashSet<String> = pairs
        .iter()
        .map(|p| p.target_path.to_lowercase())
        .collect();
    for (idx, pair) in pairs.iter().enumerate() {
        let dir = Path::new(&pair.target_path)
            .parent()
            .ok_or_else(|| format!("Folder target tidak valid: {}", pair.target_name))?;
        if dir.as_os_str().is_empty() {
            return Err(format!("Folder target tidak valid: {}", pair.target_name));
        }
        let dest = dir.join(&pair.result_name);
        if !pair
            .target_path
            .eq_ignore_ascii_case(&dest.to_string_lossy())
        {
            ops.push(RenameOp {
                pair_index: Some(idx),
                source: PathBuf::from(&pair.target_path),
                dest: dest.clone(),
            });
        }
        if !rename_siblings {
            continue;
        }
        let old_stem = Path::new(&pair.target_name)
            .file_stem()
            .map(|s| s.to_string_lossy().to_string())
            .unwrap_or_default();
        let new_stem = Path::new(&pair.result_name)
            .file_stem()
            .map(|s| s.to_string_lossy().to_string())
            .unwrap_or_default();
        if old_stem.eq_ignore_ascii_case(&new_stem) {
            continue;
        }
        let Ok(rd) = fs::read_dir(dir) else {
            continue;
        };
        for entry in rd.flatten() {
            let sib = entry.path();
            if !sib.is_file() {
                continue;
            }
            let sib_stem = sib
                .file_stem()
                .map(|s| s.to_string_lossy().to_string())
                .unwrap_or_default();
            if primary.contains(&sib.to_string_lossy().to_lowercase()) {
                continue;
            }
            if !sib_stem.eq_ignore_ascii_case(&old_stem) {
                continue;
            }
            let sib_ext = sib
                .extension()
                .map(|e| format!(".{}", e.to_string_lossy()))
                .unwrap_or_default();
            let sib_dest = dir.join(format!("{new_stem}{sib_ext}"));
            if !sib
                .to_string_lossy()
                .eq_ignore_ascii_case(&sib_dest.to_string_lossy())
            {
                ops.push(RenameOp {
                    pair_index: Some(idx),
                    source: sib,
                    dest: sib_dest,
                });
            }
        }
    }
    Ok(ops)
}

/// Port `InspectRenamePlan`: periksa rencana sebelum eksekusi.
/// Mengembalikan (error per pasangan, error global).
pub fn adv_inspect_plan(
    ops: &[RenameOp],
) -> (HashMap<usize, String>, Option<String>) {
    let mut pair_errors: HashMap<usize, String> = HashMap::new();
    let mut global_error: Option<String> = None;
    let mut mark = |pair: Option<usize>, reason: &str,
                     pair_errors: &mut HashMap<usize, String>,
                     global_error: &mut Option<String>| {
        if let Some(idx) = pair {
            pair_errors.entry(idx).or_insert_with(|| reason.to_string());
        } else if global_error.is_none() {
            *global_error = Some(reason.to_string());
        }
    };
    let mut src_counts: HashMap<String, usize> = HashMap::new();
    for op in ops {
        *src_counts
            .entry(op.source.to_string_lossy().to_lowercase())
            .or_insert(0) += 1;
    }
    for op in ops {
        if src_counts[&op.source.to_string_lossy().to_lowercase()] > 1 {
            mark(
                op.pair_index,
                "satu file sumber dipakai lebih dari sekali",
                &mut pair_errors,
                &mut global_error,
            );
        }
    }
    let mut dst_counts: HashMap<String, usize> = HashMap::new();
    for op in ops {
        *dst_counts
            .entry(op.dest.to_string_lossy().to_lowercase())
            .or_insert(0) += 1;
    }
    for op in ops {
        if dst_counts[&op.dest.to_string_lossy().to_lowercase()] > 1 {
            mark(
                op.pair_index,
                "beberapa file memiliki nama tujuan yang sama",
                &mut pair_errors,
                &mut global_error,
            );
        }
    }
    for op in ops {
        if !op.source.exists() {
            mark(
                op.pair_index,
                "file sumber tidak ditemukan",
                &mut pair_errors,
                &mut global_error,
            );
        }
    }
    loop {
        let prev = pair_errors.len() + usize::from(global_error.is_some());
        let active: Vec<&RenameOp> = ops
            .iter()
            .filter(|op| match op.pair_index {
                Some(idx) => !pair_errors.contains_key(&idx),
                None => global_error.is_none(),
            })
            .collect();
        let active_sources: HashSet<String> = active
            .iter()
            .map(|op| op.source.to_string_lossy().to_lowercase())
            .collect();
        for op in &active {
            if op
                .source
                .to_string_lossy()
                .eq_ignore_ascii_case(&op.dest.to_string_lossy())
            {
                continue;
            }
            if (op.dest.exists()) && !active_sources.contains(&op.dest.to_string_lossy().to_lowercase())
            {
                mark(
                    op.pair_index,
                    "nama tujuan sudah digunakan oleh file yang tidak ikut dipindahkan",
                    &mut pair_errors,
                    &mut global_error,
                );
            }
        }
        if pair_errors.len() + usize::from(global_error.is_some()) == prev {
            break;
        }
    }
    (pair_errors, global_error)
}

/// Port `ExecuteTwoPhaseRename`: fase 1 pindah semua sumber ke file
/// sementara `.bmachine-rename-<guid>.tmp`; fase 2 pindah ke tujuan.
/// Gagal di tengah → rollback (kembalikan yang sudah committed dari
/// tujuan, yang belum dari file sementara). Mengembalikan daftar undo
/// (old, new) bila sukses.
pub fn adv_execute_two_phase(
    ops: &[RenameOp],
) -> Result<Vec<(PathBuf, PathBuf)>, String> {
    let (pair_errors, global_error) = adv_inspect_plan(ops);
    if let Some(g) = global_error {
        return Err(g);
    }
    if !pair_errors.is_empty() {
        let first = pair_errors.values().next().cloned().unwrap_or_default();
        return Err(first);
    }
    let mut staged: Vec<(RenameOp, PathBuf, bool)> = Vec::new();
    let result: Result<Vec<(PathBuf, PathBuf)>, String> = (|| {
        for op in ops {
            let dir = op
                .source
                .parent()
                .ok_or_else(|| "Folder sumber tidak valid.".to_string())?;
            let mut tmp: PathBuf;
            loop {
                tmp = dir.join(format!(
                    ".bmachine-rename-{}.tmp",
                    format!("{:x}", rand_suffix())
                ));
                if !tmp.exists() {
                    break;
                }
            }
            fs::rename(&op.source, &tmp).map_err(|e| e.to_string())?;
            staged.push((op.clone(), tmp, false));
        }
        for index in 0..staged.len() {
            if staged[index].0.dest.exists() {
                return Err(format!(
                    "Tujuan muncul saat proses berjalan: {}",
                    staged[index].0.dest.to_string_lossy()
                ));
            }
            let (tmp, dest) = (staged[index].1.clone(), staged[index].0.dest.clone());
            fs::rename(&tmp, &dest).map_err(|e| e.to_string())?;
            staged[index].2 = true;
        }
        Ok(ops
            .iter()
            .map(|op| (op.source.clone(), op.dest.clone()))
            .collect())
    })();
    match result {
        Ok(undo) => Ok(undo),
        Err(failure) => {
            let mut rollback_errors: Vec<String> = Vec::new();
            for entry in staged.iter().rev() {
                let current = if entry.2 {
                    entry.0.dest.clone()
                } else {
                    entry.1.clone()
                };
                if current.exists()
                    && !entry.0.source.exists()
                {
                    if let Err(e) = fs::rename(&current, &entry.0.source) {
                        rollback_errors
                            .push(format!("{}: {}", current.to_string_lossy(), e));
                    }
                } else if current.exists() {
                    rollback_errors.push(format!(
                        "{} tetap ada karena {} sudah digunakan",
                        current.to_string_lossy(),
                        entry.0.source.to_string_lossy()
                    ));
                }
            }
            if rollback_errors.is_empty() {
                Err(failure)
            } else {
                Err(format!(
                    "Rename gagal ({}); pemulihan sebagian gagal: {}",
                    failure,
                    rollback_errors.join("; ")
                ))
            }
        }
    }
}

/// Sufiks acak untuk nama file sementara (pengganti `Guid.NewGuid()`).
fn rand_suffix() -> u128 {
    use std::time::{SystemTime, UNIX_EPOCH};
    let nanos = SystemTime::now()
        .duration_since(UNIX_EPOCH)
        .map(|d| d.as_nanos())
        .unwrap_or(0);
    // Campur dengan alamat stack + counter agar unik antar panggilan.
    static COUNTER: std::sync::atomic::AtomicU64 = std::sync::atomic::AtomicU64::new(0);
    let c = COUNTER.fetch_add(1, std::sync::atomic::Ordering::Relaxed);
    nanos ^ ((std::process::id() as u128) << 64) ^ ((c as u128) << 32)
}

// =====================================================================
// Tes unit — logika Toolbox (dibuktikan terhadap perilaku C#)
// =====================================================================

#[cfg(test)]
mod tests {
    use super::*;
    use std::sync::atomic::AtomicU64;

    static TEST_COUNTER: AtomicU64 = AtomicU64::new(0);

    fn test_dir(name: &str) -> PathBuf {
        let n = TEST_COUNTER.fetch_add(1, std::sync::atomic::Ordering::Relaxed);
        let dir = std::env::temp_dir().join(format!(
            "bmachine-toolbox-test-{}-{}-{}",
            std::process::id(),
            name,
            n
        ));
        let _ = fs::remove_dir_all(&dir);
        fs::create_dir_all(&dir).expect("buat dir tes");
        dir
    }

    fn write_file(dir: &Path, rel: &str, content: &[u8]) -> PathBuf {
        let p = dir.join(rel);
        if let Some(parent) = p.parent() {
            fs::create_dir_all(parent).expect("buat parent tes");
        }
        fs::write(&p, content).expect("tulis file tes");
        p
    }

    fn drain(rx: &std::sync::mpsc::Receiver<ToolboxMsg>) -> Vec<ToolboxMsg> {
        let mut out = Vec::new();
        while let Ok(m) = rx.try_recv() {
            out.push(m);
        }
        out
    }

    #[test]
    fn target_name_three_forms() {
        assert_eq!(compute_target_name("(12)"), "12");
        assert_eq!(compute_target_name("( 7 )"), "7");
        assert_eq!(compute_target_name("12 (34)"), "12");
        // "(?:\\b.*)?" C# tidak cocok bila sesudah ")" ada spasi + teks
        // (tidak ada word boundary) — nama dikembalikan apa adanya.
        assert_eq!(compute_target_name("12 (34) extra"), "12 (34) extra");
        // "12(34)" → "12": SpaceForm C# cocok duluan (grup 1 = "12") —
        // TightForm tidak pernah tercapai karena SpaceForm mencakup
        // semua yang dicakupnya (dead code di C# juga, dipertahankan).
        assert_eq!(compute_target_name("12(34)"), "12");
        assert_eq!(compute_target_name("Foto Sekolah"), "Foto Sekolah");
        assert_eq!(compute_target_name("  (3)  "), "3");
    }

    #[test]
    fn ganda_check_state_branches() {
        // Master kosong.
        let c = ganda_check_state(&GandaConfig::default());
        assert_eq!(c.status_text, "Pilih file/folder sumber terlebih dahulu");
        assert_eq!(c.action_button_text, "Gandakan Sekarang");
        assert!(c.manual_config_visible);
        assert!(c.manual_fields_visible);
        // Folder data terisi.
        let mut cfg = GandaConfig {
            master_path: "/tmp/m.psd".into(),
            data_folder: "/tmp/data".into(),
            ..Default::default()
        };
        cfg.data_file_format = 3;
        let c = ganda_check_state(&cfg);
        assert_eq!(
            c.status_text,
            "Siap menggandakan berdasarkan folder data (JPG + PNG)"
        );
        assert_eq!(c.action_button_text, "Sesuaikan Ganda");
        assert!(c.manual_config_visible);
        assert!(!c.manual_fields_visible);
        // Jumlah <= 0.
        let cfg = GandaConfig {
            master_path: "/tmp/m.psd".into(),
            duplicate_count: 0,
            ..Default::default()
        };
        let c = ganda_check_state(&cfg);
        assert_eq!(c.status_text, "Jumlah duplikat harus lebih dari 0");
        // Siap manual.
        let cfg = GandaConfig {
            master_path: "/tmp/m.psd".into(),
            duplicate_count: 3,
            ..Default::default()
        };
        let c = ganda_check_state(&cfg);
        assert_eq!(c.status_text, "Siap membuat 3 duplikat manual (JPG)");
    }

    #[test]
    fn ganda_execute_manual_copies_and_skips_existing() {
        let dir = test_dir("ganda-manual");
        let master = write_file(&dir, "master.psd", b"PSD");
        // Satu duplikat sudah ada (harus di-SKIP, bukan ditimpa).
        write_file(&dir, "master 2.psd", b"LAMA");
        let cfg = GandaConfig {
            master_path: master.to_string_lossy().to_string(),
            duplicate_count: 3,
            start_number: 1,
            separator: " ".to_string(),
            ..Default::default()
        };
        let (tx, rx) = std::sync::mpsc::channel();
        ganda_execute(cfg, new_cancel_flag(), tx);
        let msgs = drain(&rx);
        assert!(msgs.iter().any(|m| matches!(m, ToolboxMsg::GandaDone)));
        assert_eq!(fs::read(dir.join("master 2.psd")).unwrap(), b"LAMA");
        assert!(dir.join("master 1.psd").exists());
        assert!(dir.join("master 3.psd").exists());
        assert!(msgs.iter().any(|m| matches!(m,
            ToolboxMsg::GandaLog(l) if l.contains("[SKIP] master 2.psd sudah ada"))));
        assert!(msgs.iter().any(|m| matches!(m,
            ToolboxMsg::GandaStatus(s) if s.contains("Selesai. 3 file manual diproses."))));
        let _ = fs::remove_dir_all(&dir);
    }

    #[test]
    fn ganda_execute_manual_requires_single_file() {
        let dir = test_dir("ganda-dir");
        let cfg = GandaConfig {
            master_path: dir.to_string_lossy().to_string(),
            duplicate_count: 2,
            ..Default::default()
        };
        let (tx, rx) = std::sync::mpsc::channel();
        ganda_execute(cfg, new_cancel_flag(), tx);
        let msgs = drain(&rx);
        assert!(msgs.iter().any(|m| matches!(m,
            ToolboxMsg::GandaStatus(s) if s.contains("memerlukan single master file"))));
        let _ = fs::remove_dir_all(&dir);
    }

    #[test]
    fn ganda_execute_data_folder_parent_probe() {
        let dir = test_dir("ganda-data");
        let master_dir = dir.join("master");
        let data_dir = dir.join("data");
        // Master hanya di "KELAS B1", data lebih dalam "KELAS B1/LAYER KE 1".
        write_file(&master_dir, "KELAS B1/template.psd", b"PSD");
        write_file(&data_dir, "KELAS B1/LAYER KE 1/01 (1).jpg", b"JPG");
        write_file(&data_dir, "KELAS B1/LAYER KE 1/02.jpg", b"JPG");
        let cfg = GandaConfig {
            master_path: master_dir.to_string_lossy().to_string(),
            data_folder: data_dir.to_string_lossy().to_string(),
            ..Default::default()
        };
        let (tx, rx) = std::sync::mpsc::channel();
        ganda_execute(cfg, new_cancel_flag(), tx);
        let msgs = drain(&rx);
        // 01 (1).jpg -> target "01.psd" di master/KELAS B1/LAYER KE 1/.
        assert!(master_dir.join("KELAS B1/LAYER KE 1/01.psd").exists());
        assert!(master_dir.join("KELAS B1/LAYER KE 1/02.psd").exists());
        assert!(msgs.iter().any(|m| matches!(m,
            ToolboxMsg::GandaLog(l) if l.contains("folder induk"))));
        assert!(msgs.iter().any(|m| matches!(m,
            ToolboxMsg::GandaStatus(s) if s.contains("2 file diproses dari folder data"))));
        let _ = fs::remove_dir_all(&dir);
    }

    #[test]
    fn bucin_validate_branches() {
        let dir = test_dir("bucin-val");
        let master = dir.join("master");
        let photo = dir.join("foto");
        // Dua-duanya kosong.
        let v = bucin_validate("", "");
        assert_eq!(v.status_text, "Menunggu Folder...");
        assert!(!v.can_start);
        // Satu kosong.
        let v = bucin_validate(master.to_str().unwrap(), "");
        assert_eq!(v.status_text, "Pilih kedua folder terlebih dahulu");
        // Tidak ada PSD.
        fs::create_dir_all(&photo).unwrap();
        write_file(&photo, "a.jpg", b"J");
        let v = bucin_validate(master.to_str().unwrap(), photo.to_str().unwrap());
        assert_eq!(v.status_text, "Peringatan: Tidak ada PSD di folder Master");
        // Tidak ada foto.
        write_file(&master, "t.psd", b"P");
        fs::remove_file(photo.join("a.jpg")).unwrap();
        let v = bucin_validate(master.to_str().unwrap(), photo.to_str().unwrap());
        assert_eq!(v.status_text, "Peringatan: Tidak ada Foto di folder");
        // Siap (png dihitung sebagai foto).
        write_file(&photo, "b.png", b"P");
        let v = bucin_validate(master.to_str().unwrap(), photo.to_str().unwrap());
        assert_eq!(v.status_text, "Siap: 1 Template • 1 Foto");
        assert!(v.can_start);
        let _ = fs::remove_dir_all(&dir);
    }

    #[test]
    fn bucin_prepare_jpg_only_quirk() {
        let dir = test_dir("bucin-prep");
        let master = dir.join("master");
        let photo = dir.join("foto");
        write_file(&master, "b.psd", b"P");
        write_file(&master, "a.psb", b"P");
        write_file(&photo, "2.jpg", b"J");
        write_file(&photo, "1.jpeg", b"J");
        write_file(&photo, "3.png", b"P");
        let prep = bucin_prepare(
            master.to_str().unwrap(),
            photo.to_str().unwrap(),
        );
        // PSD diurutkan rel lowercase: a.psb, b.psd.
        assert_eq!(prep.psd_masters.len(), 2);
        assert_eq!(prep.psd_masters[0].0, "a.psb");
        // Foto: .png TIDAK ikut (quirk C# PrepareData).
        assert_eq!(prep.jpg_photos.len(), 2);
        assert_eq!(prep.jpg_photos[0].1, "1.jpeg");
        let _ = fs::remove_dir_all(&dir);
    }

    #[test]
    fn bucin_typing_match_order() {
        let buttons = vec![
            ManualButton {
                name: "dokter bedah".into(),
                path: "/m/dokter bedah.psd".into(),
                key: "1".into(),
                color: "#4F46E5".into(),
            },
            ManualButton {
                name: "dokter".into(),
                path: "/m/dokter.psd".into(),
                key: "2".into(),
                color: "#16A34A".into(),
            },
        ];
        // Shortcut persis menang atas nama.
        assert_eq!(
            bucin_typing_match(&buttons, "1"),
            Some("/m/dokter bedah.psd".to_string())
        );
        // Nama persis menang atas awalan ("dokter" bukan "dokter bedah").
        assert_eq!(
            bucin_typing_match(&buttons, "dokter"),
            Some("/m/dokter.psd".to_string())
        );
        // Awalan.
        assert_eq!(
            bucin_typing_match(&buttons, "dokter b"),
            Some("/m/dokter bedah.psd".to_string())
        );
        // Substring.
        assert_eq!(
            bucin_typing_match(&buttons, "bedah"),
            Some("/m/dokter bedah.psd".to_string())
        );
        // Tidak cocok / kosong.
        assert_eq!(bucin_typing_match(&buttons, "zzz"), None);
        assert_eq!(bucin_typing_match(&buttons, "  "), None);
    }

    #[test]
    fn bucin_manual_buttons_keys_and_colors() {
        let masters: Vec<(String, PathBuf)> = (0..11)
            .map(|i| (format!("t{i}.psd"), PathBuf::from(format!("/m/t{i}.psd"))))
            .collect();
        let btns = bucin_manual_buttons(&masters);
        assert_eq!(btns.len(), 11);
        assert_eq!(btns[0].key, "1");
        assert_eq!(btns[8].key, "9");
        assert_eq!(btns[9].key, "?");
        assert_eq!(btns[10].key, "?");
        assert_eq!(btns[0].color, "#4F46E5");
        assert_eq!(btns[5].color, "#4F46E5");
        assert_eq!(btns[1].color, "#16A34A");
    }

    #[test]
    fn bucin_process_single_copy_and_exist() {
        let dir = test_dir("bucin-single");
        let master_dir = dir.join("master");
        fs::create_dir_all(&master_dir).unwrap();
        let master = write_file(&master_dir, "dokter.psd", b"PSD");
        let log = bucin_process_single(&master_dir, "01 (1).jpg", &master);
        assert_eq!(log, "[OK] 01 (1).jpg -> dokter");
        assert!(master_dir.join("01.psd").exists());
        let log2 = bucin_process_single(&master_dir, "01 (1).jpg", &master);
        assert_eq!(log2, "[EXIST] 01 (1).jpg");
        let _ = fs::remove_dir_all(&dir);
    }

    #[test]
    fn nama_preview_plain_and_regex() {
        let master = vec![
            NamaItem::new(Path::new("/x/SDN 01 (1).jpg")),
            NamaItem::new(Path::new("/x/SDN 02.jpg")),
        ];
        let settings = NamaSettings::default();
        // Find/replace polos, skip ekstensi, semua kemunculan.
        let (prev, changed, status) =
            nama_refresh_preview(&master, "", "SDN", "SEKOLAH", &settings);
        assert_eq!(changed, 2);
        assert_eq!(status, "2 file akan diubah");
        assert_eq!(prev[0].new_name, "SEKOLAH 01 (1).jpg");
        assert_eq!(prev[1].new_name, "SEKOLAH 02.jpg");
        // Hanya kemunculan pertama.
        let mut s1 = NamaSettings::default();
        s1.match_all = false;
        let (prev, _, _) = nama_refresh_preview(&master, "", "0", "X", &s1);
        assert_eq!(prev[0].new_name, "SDN X1 (1).jpg");
        // Regex aktif.
        let mut sr = NamaSettings::default();
        sr.use_regex = true;
        let (prev, changed, _) = nama_refresh_preview(&master, "", r"\(\d+\)", "", &sr);
        assert_eq!(changed, 1);
        // Regex menghapus "(1)" saja — spasi sebelumnya tetap ada (C# sama).
        assert_eq!(prev[0].new_name, "SDN 01 .jpg");
        // Regex tidak valid.
        let (prev, _, status) = nama_refresh_preview(&master, "", "(", "x", &sr);
        assert_eq!(status, "Regex tidak valid");
        assert_eq!(prev[0].new_name, prev[0].original_name);
        // Find kosong.
        let (_, _, status) = nama_refresh_preview(&master, "", "", "x", &settings);
        assert_eq!(status, "Masukkan teks yang ingin dicari");
    }

    #[test]
    fn nama_remove_parentheses_preset() {
        let (find, replace, use_regex, status) = nama_remove_parentheses();
        assert_eq!(find, r"\(\s*\)|\([^)]*\)");
        assert!(replace.is_empty());
        assert!(use_regex);
        assert!(status.contains("hapus semua kurung"));
        // Preset benar-benar menghapus kurung.
        let master = vec![NamaItem::new(Path::new("/x/Foto (1).jpg"))];
        let mut s = NamaSettings::default();
        s.use_regex = true;
        let (prev, changed, _) = nama_refresh_preview(&master, "", &find, &replace, &s);
        assert_eq!(changed, 1);
        assert_eq!(prev[0].new_name, "Foto .jpg");
    }

    #[test]
    fn nama_execute_renames_and_skips_existing() {
        let dir = test_dir("nama-exec");
        let a = write_file(&dir, "lama 1.jpg", b"1");
        let b = write_file(&dir, "lama 2.jpg", b"2");
        write_file(&dir, "baru 2.jpg", b"ADA");
        let items = vec![
            NamaItem {
                original_name: "lama 1.jpg".into(),
                original_path: a.to_string_lossy().to_string(),
                new_name: "baru 1.jpg".into(),
            },
            NamaItem {
                original_name: "lama 2.jpg".into(),
                original_path: b.to_string_lossy().to_string(),
                new_name: "baru 2.jpg".into(),
            },
        ];
        let (tx, rx) = std::sync::mpsc::channel();
        nama_execute(items, dir.to_str().unwrap(), tx);
        let msgs = drain(&rx);
        assert!(dir.join("baru 1.jpg").exists());
        assert!(!dir.join("lama 1.jpg").exists());
        // Tujuan sudah ada -> dilewati, file lama tetap.
        assert!(dir.join("lama 2.jpg").exists());
        assert_eq!(fs::read(dir.join("baru 2.jpg")).unwrap(), b"ADA");
        assert!(msgs.iter().any(|m| matches!(m,
            ToolboxMsg::NamaStatus(s) if s.contains("Selesai. 1 file berhasil direname."))));
        assert!(msgs.iter().any(|m| matches!(m, ToolboxMsg::NamaRenamed(v) if v.len() == 1)));
        let _ = fs::remove_dir_all(&dir);
    }

    #[test]
    fn adv_auto_pair_and_statuses() {
        let dir = test_dir("adv-pair");
        let ref_dir = dir.join("ref");
        let tgt_dir = dir.join("tgt");
        write_file(&ref_dir, "A.jpg", b"1");
        write_file(&ref_dir, "B.jpg", b"2");
        write_file(&tgt_dir, "1.jpg", b"1");
        write_file(&tgt_dir, "2.jpg", b"2");
        let refs = adv_load_files(ref_dir.to_str().unwrap(), "Semua gambar", "Nama / No", false, false);
        let tgts = adv_load_files(tgt_dir.to_str().unwrap(), "Semua gambar", "Nama / No", false, false);
        assert_eq!(refs.len(), 2);
        let (mut pairs, status) = adv_auto_pair(&refs, &tgts);
        assert_eq!(pairs.len(), 2);
        assert!(status.contains("Draf awal dibuat: 2 pasangan BELUM DITINJAU"));
        // ResultName = stem referensi + ekstensi target.
        assert_eq!(pairs[0].result_name, "A.jpg");
        // Belum ditinjau -> "Belum ditinjau".
        assert_eq!(pairs[0].status, "Belum ditinjau");
        // Tandai ditinjau -> "Siap" (tujuan belum ada, nama berubah).
        pairs[0].is_reviewed = true;
        adv_refresh_pair_statuses(&mut pairs);
        assert_eq!(pairs[0].status, "Siap");
        // Dua pasangan memakai target yang sama -> konflik target ganda.
        pairs[1].target_path = pairs[0].target_path.clone();
        pairs[1].target_name = pairs[0].target_name.clone();
        pairs[1].result_name = "B.jpg".to_string();
        adv_refresh_pair_statuses(&mut pairs);
        assert_eq!(pairs[0].status, "Konflik: target ganda");
        let _ = fs::remove_dir_all(&dir);
    }

    #[test]
    fn adv_two_phase_rename_with_undo_and_rollback() {
        let dir = test_dir("adv-rename");
        let a = write_file(&dir, "foto1.jpg", b"1");
        let b = write_file(&dir, "foto2.jpg", b"2");
        let ops = vec![
            RenameOp {
                pair_index: Some(0),
                source: a.clone(),
                dest: dir.join("A.jpg"),
            },
            RenameOp {
                pair_index: Some(1),
                source: b.clone(),
                dest: dir.join("B.jpg"),
            },
        ];
        let undo = adv_execute_two_phase(&ops).expect("rename sukses");
        assert_eq!(undo.len(), 2);
        assert!(dir.join("A.jpg").exists());
        assert!(!a.exists());
        // Undo = jalankan operasi terbalik.
        let undo_ops: Vec<RenameOp> = undo
            .iter()
            .map(|(old, new)| RenameOp {
                pair_index: None,
                source: new.clone(),
                dest: old.clone(),
            })
            .collect();
        adv_execute_two_phase(&undo_ops).expect("undo sukses");
        assert!(a.exists());
        assert!(!dir.join("A.jpg").exists());
        // Rencana bentrok (dua sumber ke satu tujuan) ditolak TANPA perubahan.
        let c = write_file(&dir, "foto3.jpg", b"3");
        let d = write_file(&dir, "foto4.jpg", b"4");
        let bad = vec![
            RenameOp {
                pair_index: Some(0),
                source: c.clone(),
                dest: dir.join("SAMA.jpg"),
            },
            RenameOp {
                pair_index: Some(1),
                source: d.clone(),
                dest: dir.join("SAMA.jpg"),
            },
        ];
        assert!(adv_execute_two_phase(&bad).is_err());
        assert!(c.exists() && d.exists());
        assert!(!dir.join("SAMA.jpg").exists());
        let _ = fs::remove_dir_all(&dir);
    }

    #[test]
    fn adv_build_operations_includes_siblings() {
        let dir = test_dir("adv-sib");
        let tgt = write_file(&dir, "foto.png", b"P");
        write_file(&dir, "foto.jpg", b"J");
        write_file(&dir, "lain.jpg", b"L");
        let pairs = vec![AdvPair {
            reference_name: "R.jpg".into(),
            reference_path: "/r/R.jpg".into(),
            target_name: "foto.png".into(),
            target_path: tgt.to_string_lossy().to_string(),
            result_name: "baru.png".into(),
            is_reviewed: true,
            is_selected_for_bulk: false,
            status: "Siap".into(),
        }];
        let ops = adv_build_operations(&pairs, true).expect("operasi");
        // Operasi utama + sibling foto.jpg -> baru.jpg.
        assert_eq!(ops.len(), 2);
        assert!(ops.iter().any(|o| o.dest.file_name().unwrap() == "baru.jpg"));
        // Tanpa siblings: hanya operasi utama.
        let ops2 = adv_build_operations(&pairs, false).expect("operasi");
        assert_eq!(ops2.len(), 1);
        let _ = fs::remove_dir_all(&dir);
    }

    #[test]
    fn adv_unmatched_summary() {
        let refs = vec![
            AdvFile {
                name: "A.jpg".into(),
                path: "/r/A.jpg".into(),
                folder_name: String::new(),
                folder_label: String::new(),
                is_header: false,
                header_count: String::new(),
                is_paired: false,
            },
            AdvFile {
                name: "B.jpg".into(),
                path: "/r/B.jpg".into(),
                folder_name: String::new(),
                folder_label: String::new(),
                is_header: false,
                header_count: String::new(),
                is_paired: false,
            },
        ];
        let tgts = vec![AdvFile {
            name: "1.jpg".into(),
            path: "/t/1.jpg".into(),
            folder_name: String::new(),
            folder_label: String::new(),
            is_header: false,
            header_count: String::new(),
            is_paired: false,
        }];
        let pairs = vec![AdvPair {
            reference_name: "A.jpg".into(),
            reference_path: "/r/A.jpg".into(),
            target_name: "1.jpg".into(),
            target_path: "/t/1.jpg".into(),
            result_name: "A.jpg".into(),
            is_reviewed: false,
            is_selected_for_bulk: false,
            status: String::new(),
        }];
        let (unmatched, summary) = adv_unmatched(&refs, &tgts, &pairs);
        assert_eq!(unmatched.len(), 1);
        assert_eq!(unmatched[0], ("Referensi".to_string(), "B.jpg".to_string()));
        assert!(summary.contains("referensi tanpa pasangan (1): B.jpg"));
    }
}
