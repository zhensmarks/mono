//! Sistem update BMachine (port Rust dari C# `LocalUpdateService.cs`).
//!
//! Dua sumber update, sesuai kesepakatan rilis (29 Nov 2026):
//! 1. **GitHub (utama)** — rilis publik repo `zhensmarks/mono` dengan tag
//!    `bmachine-v*` (mis. `bmachine-v0.2.0`, judul rilis "BMachine v0.2.0").
//!    Aset rilis: `BMachine-Setup-<ver>.exe` (installer NSIS) +
//!    `BMachine-Portable-<ver>.exe` + `SHA256SUMS.txt`. Pengecekan memakai
//!    `https://api.github.com/repos/zhensmarks/mono/releases` (tanpa login).
//! 2. **Folder LAN (cadangan)** — `manifest.json` di folder update jaringan,
//!    seperti C# (`Update.LocalPath`). Dipakai bila GitHub tidak terjangkau.
//!    Folder diatur di Settings → Tentang (DB `Update.Folder`) atau env var
//!    `BMACHINE_UPDATE_DIR`.
//!
//! **Aturan pelestarian kustomisasi user (abeng, 29 Nov 10:00)** — updater
//! HANYA menyalin file yang terdaftar di komponen manifest (`Aplikasi` +
//! `Master`). Yang TIDAK PERNAH disentuh updater maupun installer:
//! `Scripts/Action/**` (Action JSX / radial menu), file buatan user di luar
//! daftar manifest, dan database/settings user di `%APPDATA%\BMachine`
//! (termasuk `Radial.Slots` dan avatar). Installer menulis daftar file yang
//! dipasangnya ke `installed-files.txt` supaya uninstaller pun hanya
//! menghapus file itu.
//!
//! **Versi:** yang dibandingkan updater adalah versi PORT Rust dari
//! `Cargo.toml` (`env!("CARGO_PKG_VERSION")`, mis. `0.2.0`) — BUKAN versi
//! tampilan C# (`APP_VERSION = "15.15"`) yang dipakai footer/about.

use serde::{Deserialize, Serialize};
use sha2::Digest;
use std::collections::HashMap;
use std::fs;
use std::io::Write;
use std::path::{Path, PathBuf};

/// Versi port Rust ini — sumber kebenaran `Cargo.toml`.
pub const CURRENT_VERSION: &str = env!("CARGO_PKG_VERSION");

/// Prefix tag rilis GitHub untuk BMachine (repo mono adalah monorepo — tag
/// harus spesifik app ini, tanpa "-rs" sesuai keputusan abeng 29 Nov 19:52).
pub const TAG_PREFIX: &str = "bmachine-v";

/// API daftar rilis repo (tanpa login; limit 60 req/jam/IP bila tanpa token).
pub const GITHUB_RELEASES_API: &str = "https://api.github.com/repos/zhensmarks/mono/releases";

/// Nama exe BMachine yang terpasang (nama publik; binary dev `bmachine`,
/// installer menamai ulang jadi `BMachine.exe` saat pasang).
pub const INSTALL_EXE_NAME: &str = "BMachine.exe";

/// Prefix nama aset installer di GitHub Release.
pub const SETUP_ASSET_PREFIX: &str = "BMachine-Setup-";

/// Nama file daftar hash di GitHub Release.
pub const SHA256SUMS_ASSET: &str = "SHA256SUMS.txt";

pub const MANIFEST_FILE_NAME: &str = "manifest.json";
pub const CHANGELOG_FILE_NAME: &str = "changelog.json";
pub const REMOVE_LIST_FILE_NAME: &str = "remove-on-update.txt";
/// Folder NAS port Rust (terpisah dari payload C#). Default otomatis di UI.
pub const DEFAULT_LAN_UPDATE_DIR: &str = r"\\delapanmataair\Editor\#MASTER DESIGN\SOFTWARE\#PROJECT ROBOT\BMachine-Rust";

/// Folder update LAN default C# SENGAJA tidak dipakai di port ini:
/// folder itu (`\\delapanmataair\...`) berisi payload C# (`BMachine.App.exe`,
/// manifest versi 8.x) — bila port ikut membacanya, cek-update akan
/// menawarkan "update" C# yang tidak boleh dipasang ke port Rust.
/// Folder LAN port Rust diatur eksplisit di Settings → Tentang.

#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct ManifestComponentInfo {
    #[serde(default)]
    pub name: String,
    #[serde(default)]
    pub changed: bool,
    #[serde(default = "default_true")]
    pub included: bool,
    #[serde(default)]
    pub paths: Vec<String>,
    /// Peta `path-relatif -> sha256-hex` (dipakai mode per-file).
    #[serde(default)]
    pub files: Option<HashMap<String, String>>,
    #[serde(default)]
    pub atomic: bool,
}

fn default_true() -> bool {
    true
}

#[derive(Debug, Clone, Serialize, Deserialize, Default)]
pub struct ChangelogSection {
    #[serde(default)]
    pub version: String,
    #[serde(default)]
    pub notes: Vec<String>,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct UpdateInfo {
    #[serde(default)]
    pub is_update_available: bool,
    #[serde(default)]
    pub already_applied_without_restart: bool,
    #[serde(default)]
    pub latest_version: String,
    #[serde(default)]
    pub current_version: String,
    #[serde(default)]
    pub source_folder: String,
    #[serde(default)]
    pub payload_folder: String,
    #[serde(default)]
    pub notes: Vec<String>,
    #[serde(default)]
    pub sha256: String,
    #[serde(default)]
    pub size_bytes: i64,
    #[serde(default)]
    pub components: Vec<ManifestComponentInfo>,
    /// true = sumber GitHub, false = sumber folder LAN.
    #[serde(default)]
    pub is_github_source: bool,
    /// URL unduhan installer (hanya sumber GitHub).
    #[serde(default)]
    pub download_url: String,
    /// URL file SHA256SUMS.txt (hanya sumber GitHub; "" bila tidak ada).
    #[serde(default)]
    pub sha256sums_url: String,
    /// URL halaman rilis di GitHub (hanya sumber GitHub).
    #[serde(default)]
    pub release_page_url: String,
    /// Catatan rilis versi-versi antara (opsional, dari changelog.json).
    #[serde(default)]
    pub changelog: Vec<ChangelogSection>,
}

impl Default for UpdateInfo {
    fn default() -> Self {
        Self {
            is_update_available: false,
            already_applied_without_restart: false,
            latest_version: CURRENT_VERSION.to_string(),
            current_version: CURRENT_VERSION.to_string(),
            source_folder: String::new(),
            payload_folder: String::new(),
            notes: Vec::new(),
            sha256: String::new(),
            size_bytes: 0,
            components: Vec::new(),
            is_github_source: false,
            download_url: String::new(),
            sha256sums_url: String::new(),
            release_page_url: String::new(),
            changelog: Vec::new(),
        }
    }
}

impl UpdateInfo {
    /// Semua catatan untuk dialog update: catatan manifest/rilis + changelog
    /// versi-versi antara (terlama dulu, seperti C#).
    pub fn all_notes(&self) -> Vec<String> {
        let mut out: Vec<String> = self.notes.clone();
        for section in &self.changelog {
            if section.notes.is_empty() {
                continue;
            }
            out.push(format!("------- v{} -------", section.version));
            out.extend(section.notes.iter().cloned());
        }
        out
    }
}

/// Hasil penerapan update. `restart_required` = aplikasi harus ditutup dulu
/// (exe berubah); false = skrip saja yang berubah, langsung berlaku.
#[derive(Debug, Clone)]
pub struct ApplyResult {
    pub ok: bool,
    pub message: String,
    pub restart_required: bool,
}

impl ApplyResult {
    pub fn ok(message: impl Into<String>, restart_required: bool) -> Self {
        Self {
            ok: true,
            message: message.into(),
            restart_required,
        }
    }

    pub fn err(message: impl Into<String>) -> Self {
        Self {
            ok: false,
            message: message.into(),
            restart_required: false,
        }
    }
}

/// Laporan penyalinan per-file (dipakai tes + log).
#[derive(Debug, Clone, Default)]
pub struct ApplyReport {
    pub copied: usize,
    pub skipped_same: usize,
    pub removed: Vec<String>,
}

// ---------------------------------------------------------------------------
// Versi
// ---------------------------------------------------------------------------

/// Parse "v1.2.3" / "1.2" / "0.2.0" jadi (mayor, minor, patch).
/// Bagian yang hilang = 0; gagal parse = None.
pub fn parse_version(value: &str) -> Option<(u64, u64, u64)> {
    let clean = value.trim().trim_start_matches(|c| c == 'v' || c == 'V');
    if clean.is_empty() {
        return None;
    }
    let mut parts = clean.split('.');
    let major: u64 = parts.next()?.trim().parse().ok()?;
    let minor: u64 = parts
        .next()
        .map(|p| p.trim().parse().unwrap_or(0))
        .unwrap_or(0);
    let patch: u64 = parts
        .next()
        .map(|p| {
            // "3-rc1" -> 3 (abaikan suffix prerelease).
            let num: String = p.chars().take_while(|c| c.is_ascii_digit()).collect();
            num.parse().unwrap_or(0)
        })
        .unwrap_or(0);
    Some((major, minor, patch))
}

/// true bila `latest` LEBIH BARU dari `current` (banding numerik, bukan
/// string — "0.10.0" > "0.2.0", downgrade bukan update).
pub fn is_newer(latest: &str, current: &str) -> bool {
    match (parse_version(latest), parse_version(current)) {
        (Some(l), Some(c)) => l > c,
        _ => {
            // Fallback lama: beda string + bukan string kosong.
            let l = latest.trim().trim_start_matches(|c| c == 'v' || c == 'V');
            let c = current.trim().trim_start_matches(|c| c == 'v' || c == 'V');
            !l.is_empty() && !c.eq_ignore_ascii_case(l)
        }
    }
}

/// "0.2.0" dari tag "bmachine-v0.2.0"; None bila prefix tidak cocok.
pub fn version_from_tag(tag: &str) -> Option<String> {
    let t = tag.trim();
    let rest = t.strip_prefix(TAG_PREFIX)?;
    let v = rest.trim();
    if parse_version(v).is_some() {
        Some(v.to_string())
    } else {
        None
    }
}

// ---------------------------------------------------------------------------
// Hash file (SHA-256)
// ---------------------------------------------------------------------------

fn hex_encode(bytes: &[u8]) -> String {
    let mut out = String::with_capacity(bytes.len() * 2);
    for b in bytes {
        out.push_str(&format!("{:02x}", b));
    }
    out
}

/// SHA-256 hex (huruf kecil) isi file; Err bila file tidak bisa dibaca.
pub fn sha256_file(path: &Path) -> Result<String, String> {
    let data = fs::read(path).map_err(|e| format!("Gagal membaca {}: {}", path.display(), e))?;
    let mut hasher = sha2::Sha256::new();
    hasher.update(&data);
    Ok(hex_encode(&hasher.finalize()))
}

/// Parse isi SHA256SUMS.txt (`<hex>  <nama-file>` per baris) jadi peta
/// nama-file -> hash. Dipakai memverifikasi aset unduhan dari GitHub.
pub fn parse_sha256sums(text: &str) -> HashMap<String, String> {
    let mut map = HashMap::new();
    for line in text.lines() {
        let line = line.trim();
        if line.is_empty() || line.starts_with('#') {
            continue;
        }
        let mut parts = line.split_whitespace();
        if let (Some(hash), Some(name)) = (parts.next(), parts.next()) {
            let name = name.trim_start_matches('*');
            if !hash.is_empty() && !name.is_empty() {
                map.insert(name.to_string(), hash.to_lowercase());
            }
        }
    }
    map
}

// ---------------------------------------------------------------------------
// Rilis GitHub
// ---------------------------------------------------------------------------

/// Satu rilis BMachine dari API GitHub (yang relevan untuk update).
#[derive(Debug, Clone, Default)]
pub struct GithubRelease {
    pub version: String,
    pub tag: String,
    pub setup_url: String,
    pub setup_name: String,
    pub setup_size: i64,
    pub portable_url: String,
    pub sha256sums_url: String,
    pub html_url: String,
    pub notes: Vec<String>,
}

/// Pilih rilis BMachine terbaru dari JSON array `GET /releases`:
/// tag harus `bmachine-v*`, bukan draft, bukan prerelease; API mengembalikan
/// rilis dari yang terbaru — yang pertama cocok menang. Tag app lain di
/// monorepo (mis. `pixacompact-v*`) diabaikan.
pub fn parse_github_releases(json_text: &str) -> Option<GithubRelease> {
    let value: serde_json::Value = serde_json::from_str(json_text).ok()?;
    let arr = value.as_array()?;
    for rel in arr {
        if rel.get("draft").and_then(|v| v.as_bool()).unwrap_or(false) {
            continue;
        }
        if rel
            .get("prerelease")
            .and_then(|v| v.as_bool())
            .unwrap_or(false)
        {
            continue;
        }
        let tag = rel
            .get("tag_name")
            .and_then(|v| v.as_str())
            .unwrap_or("")
            .to_string();
        let Some(version) = version_from_tag(&tag) else {
            continue;
        };
        let mut out = GithubRelease {
            version,
            tag,
            html_url: rel
                .get("html_url")
                .and_then(|v| v.as_str())
                .unwrap_or("")
                .to_string(),
            ..Default::default()
        };
        // Catatan rilis (body) -> baris-baris catatan.
        if let Some(body) = rel.get("body").and_then(|v| v.as_str()) {
            for line in body.lines() {
                let t = line
                    .trim()
                    .trim_start_matches(['-', '*', '•'])
                    .trim()
                    .to_string();
                if !t.is_empty() {
                    out.notes.push(t);
                }
            }
        }
        if let Some(assets) = rel.get("assets").and_then(|v| v.as_array()) {
            for asset in assets {
                let name = asset
                    .get("name")
                    .and_then(|v| v.as_str())
                    .unwrap_or("")
                    .to_string();
                let url = asset
                    .get("browser_download_url")
                    .and_then(|v| v.as_str())
                    .unwrap_or("")
                    .to_string();
                let size = asset.get("size").and_then(|v| v.as_i64()).unwrap_or(0);
                if name.starts_with(SETUP_ASSET_PREFIX) && name.ends_with(".exe") {
                    out.setup_url = url;
                    out.setup_name = name;
                    out.setup_size = size;
                } else if name.starts_with("BMachine-Portable-") && name.ends_with(".exe") {
                    out.portable_url = url;
                } else if name == SHA256SUMS_ASSET {
                    out.sha256sums_url = url;
                }
            }
        }
        // Rilis tanpa aset installer bukan update yang bisa dipasang.
        if out.setup_url.is_empty() {
            continue;
        }
        return Some(out);
    }
    None
}

fn github_client() -> Result<reqwest::blocking::Client, String> {
    reqwest::blocking::Client::builder()
        .timeout(std::time::Duration::from_secs(15))
        .user_agent("BMachine")
        .build()
        .map_err(|e| e.to_string())
    // reqwest membaca proxy dari env (HTTP_PROXY/HTTPS_PROXY) bila ada.
}

/// Cek rilis GitHub. Ok = berhasil menghubungi API (ada/tidak ada update
/// baru); Err = jaringan/API gagal (panggil fallback LAN).
fn check_github() -> Result<(UpdateInfo, String), String> {
    let client = github_client()?;
    let res = client
        .get(GITHUB_RELEASES_API)
        .send()
        .map_err(|e| format!("GitHub tidak terjangkau: {}", e))?;
    if !res.status().is_success() {
        return Err(format!("GitHub menjawab HTTP {}", res.status()));
    }
    let text = res
        .text()
        .map_err(|e| format!("Gagal membaca jawaban GitHub: {}", e))?;
    let Some(rel) = parse_github_releases(&text) else {
        let mut info = UpdateInfo::default();
        info.is_github_source = true;
        return Ok((
            info,
            "Belum ada rilis BmaSlint di GitHub.".to_string(),
        ));
    };
    let mut info = UpdateInfo::default();
    info.is_github_source = true;
    info.latest_version = rel.version.clone();
    info.notes = rel.notes.clone();
    info.download_url = rel.setup_url.clone();
    info.sha256sums_url = rel.sha256sums_url.clone();
    info.release_page_url = rel.html_url.clone();
    info.size_bytes = rel.setup_size;
    info.is_update_available = is_newer(&rel.version, CURRENT_VERSION);
    // Penanda "sudah diterapkan tanpa restart" (C#): bila versi yang sama
    // sudah di-hot-apply, jangan tawarkan lagi sampai restart.
    if info.is_update_available {
        if let Some(applied) = read_applied_hot_version() {
            if applied.eq_ignore_ascii_case(rel.version.trim_start_matches('v')) {
                info.is_update_available = false;
                info.already_applied_without_restart = true;
            }
        }
    }
    let status = if info.already_applied_without_restart {
        format!(
            "v{}: pembaruan skrip sudah diterapkan tanpa restart (versi program baru terpasang setelah aplikasi dibuka ulang).",
            info.current_version
        )
    } else if info.is_update_available {
        format!("Versi baru v{} tersedia.", rel.version)
    } else {
        format!("Sudah versi terbaru (v{}).", CURRENT_VERSION)
    };
    Ok((info, status))
}

// ---------------------------------------------------------------------------
// Folder LAN (cadangan — paritas C# LocalUpdateService, tanpa default NAS)
// ---------------------------------------------------------------------------

/// Kandidat folder update LAN, urutan: env var → isian user. Default NAS
/// C# SENGAJA tidak masuk (isinya payload C#, bukan port Rust).
pub fn resolve_candidates(configured: Option<&str>) -> Vec<String> {
    let mut list = Vec::new();
    let mut add = |p: Option<String>| {
        if let Some(val) = p {
            let trimmed = val.trim().trim_matches('"').to_string();
            if !trimmed.is_empty()
                && !list
                    .iter()
                    .any(|existing: &String| existing.eq_ignore_ascii_case(&trimmed))
            {
                list.push(trimmed);
            }
        }
    };

    if let Ok(env_dir) = std::env::var("BMACHINE_UPDATE_DIR") {
        add(Some(env_dir));
    }
    add(configured.map(|s| s.to_string()));
    list
}

fn read_notes(value: &serde_json::Value) -> Vec<String> {
    let mut notes = Vec::new();
    let Some(notes_val) = value.get("notes") else {
        return notes;
    };
    if let Some(arr) = notes_val.as_array() {
        for item in arr {
            if let Some(s) = item.as_str() {
                let t = s.trim();
                if !t.is_empty() {
                    notes.push(t.to_string());
                }
            }
        }
    } else if let Some(s) = notes_val.as_str() {
        for line in s.lines() {
            let t = line.trim().trim_start_matches(['-', '*', '•']).trim();
            if !t.is_empty() {
                notes.push(t.to_string());
            }
        }
    }
    notes
}

/// Baca changelog.json (opsional): seksi versi > saat ini dan <= terbaru,
/// urut naik — dipakai dialog update saat user tertinggal beberapa versi.
fn read_changelog(folder: &Path, latest_version: &str) -> Vec<ChangelogSection> {
    let mut sections = Vec::new();
    let Ok(content) = read_text_no_bom(&folder.join(CHANGELOG_FILE_NAME)) else {
        return sections;
    };
    let Ok(doc) = serde_json::from_str::<serde_json::Value>(&content) else {
        return sections;
    };
    let Some(arr) = doc.as_array() else {
        return sections;
    };
    for entry in arr {
        if !entry.is_object() {
            continue;
        }
        let version = entry
            .get("version")
            .and_then(|v| v.as_str())
            .unwrap_or("")
            .trim()
            .trim_start_matches(|c| c == 'v' || c == 'V')
            .to_string();
        let Some(parsed) = parse_version(&version) else {
            continue;
        };
        if let Some(cur) = parse_version(CURRENT_VERSION) {
            if parsed <= cur {
                continue;
            }
        }
        if let Some(lat) = parse_version(latest_version) {
            if parsed > lat {
                continue;
            }
        }
        let notes = read_notes(entry);
        if notes.is_empty() {
            continue;
        }
        sections.push(ChangelogSection { version, notes });
    }
    sections.sort_by(|a, b| {
        let va = parse_version(&a.version);
        let vb = parse_version(&b.version);
        match (va, vb) {
            (Some(x), Some(y)) => x.cmp(&y),
            _ => a.version.cmp(&b.version),
        }
    });
    sections
}

/// Cek manifest LAN. Ok = manifest terbaca (ada/tidak ada update baru);
/// Err = tidak ada folder / manifest tidak terbaca.
fn check_lan(folder: Option<&str>) -> Result<(UpdateInfo, String), String> {
    let candidates = resolve_candidates(folder);
    if candidates.is_empty() {
        return Err(
            "Folder update LAN belum diatur (Settings → Tentang → Folder update)."
                .to_string(),
        );
    }
    let mut errors = Vec::new();
    for candidate in candidates {
        let manifest_path = Path::new(&candidate).join(MANIFEST_FILE_NAME);
        if !manifest_path.exists() {
            errors.push(format!("manifest.json tidak ditemukan di {}", candidate));
            continue;
        }
        let content = match read_text_no_bom(&manifest_path) {
            Ok(c) => c,
            Err(e) => {
                errors.push(format!("Gagal membaca {}: {}", candidate, e));
                continue;
            }
        };
        let json: serde_json::Value = match serde_json::from_str(&content) {
            Ok(j) => j,
            Err(_) => {
                errors.push(format!("Format json salah di {}", candidate));
                continue;
            }
        };
        let latest_ver = json
            .get("version")
            .and_then(|v| v.as_str())
            .unwrap_or("")
            .trim()
            .trim_start_matches(|c| c == 'v' || c == 'V')
            .to_string();
        if latest_ver.is_empty() {
            errors.push(format!("manifest.json di {} tidak punya field 'version'.", candidate));
            continue;
        }
        let payload_name = json
            .get("payload")
            .and_then(|v| v.as_str())
            .unwrap_or("payload");
        let mut info = UpdateInfo::default();
        info.source_folder = candidate.clone();
        info.latest_version = latest_ver.clone();
        info.payload_folder = Path::new(&candidate)
            .join(payload_name)
            .to_string_lossy()
            .to_string();
        info.sha256 = json
            .get("sha256")
            .and_then(|v| v.as_str())
            .unwrap_or("")
            .trim()
            .to_string();
        info.size_bytes = json.get("sizeBytes").and_then(|v| v.as_i64()).unwrap_or(0);
        info.notes = read_notes(&json);
        info.changelog = read_changelog(Path::new(&candidate), &latest_ver);
        if let Some(comps) = json.get("components").and_then(|v| v.as_array()) {
            for c in comps {
                if let Ok(comp) = serde_json::from_value::<ManifestComponentInfo>(c.clone()) {
                    info.components.push(comp);
                }
            }
        }
        info.is_update_available = is_newer(&latest_ver, CURRENT_VERSION);
        if info.is_update_available {
            if let Some(applied) = read_applied_hot_version() {
                if applied.eq_ignore_ascii_case(latest_ver.trim_start_matches('v')) {
                    info.is_update_available = false;
                    info.already_applied_without_restart = true;
                }
            }
        }
        let status = if info.already_applied_without_restart {
            format!(
                "v{}: pembaruan skrip sudah diterapkan tanpa restart (versi program baru terpasang setelah aplikasi dibuka ulang).",
                info.current_version
            )
        } else if info.is_update_available {
            format!("Versi baru v{} tersedia.", latest_ver)
        } else {
            format!("Sudah versi terbaru (v{}).", CURRENT_VERSION)
        };
        return Ok((info, status));
    }
    Err(errors.join(" | "))
}

/// Subfolder laporan bug di dalam folder update LAN.
pub const BUG_REPORTS_DIR_NAME: &str = "bug-reports";

/// Tulis laporan bug sebagai file JSON ke subfolder `bug-reports/` di folder
/// update LAN (Settings → Tentang → Folder update, atau env
/// `BMACHINE_UPDATE_DIR`).
///
/// Alasan (abeng, 3 Des 2026): laporan bug yang hanya tersimpan di database
/// lokal PC tidak bisa dibaca Dex tanpa RDP; GitHub Issues hanya jalan bila
/// build punya token (build GitHub Actions saja). File di folder NAS bisa
/// dibaca langsung dari NAS — tanpa RDP, tanpa token.
///
/// Best-effort: Ok(path file) bila tertulis; Err = folder belum diatur /
/// tidak bisa ditulis. Pemanggil TIDAK BOLEH menggagalkan laporan — laporan
/// sudah tersimpan lokal di DB sebelum fungsi ini dipanggil.
pub fn write_bug_report(
    folder: &str,
    title: &str,
    detail: &str,
    version: &str,
    user: &str,
) -> Result<PathBuf, String> {
    let folder = folder.trim();
    if folder.is_empty() {
        return Err("Folder update LAN belum diatur.".to_string());
    }
    let dir = Path::new(folder).join(BUG_REPORTS_DIR_NAME);
    fs::create_dir_all(&dir)
        .map_err(|e| format!("Tidak bisa membuat {}: {}", dir.display(), e))?;
    let stamp = chrono::Local::now().format("%Y%m%d-%H%M%S").to_string();
    let slug: String = title
        .chars()
        .map(|c| {
            if c.is_alphanumeric() || c == '-' || c == '_' {
                c
            } else {
                '-'
            }
        })
        .collect::<String>()
        .trim_matches('-')
        .chars()
        .take(40)
        .collect();
    let slug = if slug.is_empty() {
        "laporan".to_string()
    } else {
        slug
    };
    let path = dir.join(format!("{}-{}.json", stamp, slug));
    let body = serde_json::json!({
        "title": title.trim(),
        "detail": detail.trim(),
        "version": version,
        "os": std::env::consts::OS,
        "user": user,
        "reported_at": chrono::Local::now().to_rfc3339(),
    });
    let text = serde_json::to_string_pretty(&body)
        .map_err(|e| format!("Gagal menyusun JSON laporan: {}", e))?;
    fs::write(&path, text).map_err(|e| format!("Gagal menulis {}: {}", path.display(), e))?;
    Ok(path)
}

/// Cek update: GitHub dulu; bila GitHub gagal, fallback folder LAN.
/// Bila GitHub berhasil TAPI tidak menawarkan update (belum ada rilis
/// `bmachine-v*`, atau sudah versi terbaru), folder LAN tetap dicek bila
/// dikonfigurasi — LAN menang bila ada versi lebih baru di sana.
///
/// Alasan: tanpa ini, selama belum ada satu pun rilis GitHub, jalur LAN
/// tidak pernah tercapai (GitHub mengembalikan Ok "Belum ada rilis...").
/// GitHub menang bila ia sendiri menawarkan update.
fn prefer_update(
    github: Result<(UpdateInfo, String), String>,
    lan: impl FnOnce() -> Result<(UpdateInfo, String), String>,
) -> (UpdateInfo, String) {
    match github {
        Ok((info, status)) if info.is_update_available => (info, status),
        Ok(github_no_update) => match lan() {
            Ok(lan_result) if lan_result.0.is_update_available => lan_result,
            _ => github_no_update,
        },
        Err(github_err) => match lan() {
            Ok(result) => result,
            Err(lan_err) => {
                let mut info = UpdateInfo::default();
                info.is_github_source = true;
                (
                    info,
                    format!("Gagal memeriksa update ({} | LAN: {})", github_err, lan_err),
                )
            }
        },
    }
}

/// Cek update: GitHub dulu; bila GitHub gagal, fallback folder LAN.
/// Selalu mengembalikan (info, status) — tidak pernah panic.
pub fn check(folder: Option<&str>) -> (UpdateInfo, String) {
    prefer_update(check_github(), || check_lan(folder))
}

/// Cek hanya dari sumber yang dipilih pengguna; tidak melakukan dua query.
/// `auto` mempertahankan perilaku GitHub lalu LAN untuk pengguna lama.
pub fn check_source(folder: Option<&str>, source: &str) -> (UpdateInfo, String) {
    match source {
        "github" => check_github().unwrap_or_else(|err| {
            let mut info = UpdateInfo::default();
            info.is_github_source = true;
            (info, format!("Gagal memeriksa GitHub: {err}"))
        }),
        "lan" => {
            let selected = folder
                .filter(|s| !s.trim().is_empty())
                .unwrap_or(DEFAULT_LAN_UPDATE_DIR);
            check_lan(Some(selected)).unwrap_or_else(|err| {
                let mut info = UpdateInfo::default();
                (info, format!("Gagal memeriksa folder LAN: {err}"))
            })
        }
        _ => check(folder),
    }
}

pub struct LocalUpdateService;

impl LocalUpdateService {
    pub fn resolve_candidates(configured: Option<&str>) -> Vec<String> {
        resolve_candidates(configured)
    }

    pub fn check(folder: Option<&str>) -> (UpdateInfo, String) {
        check(folder)
    }

    pub fn check_source(folder: Option<&str>, source: &str) -> (UpdateInfo, String) {
        check_source(folder, source)
    }

    /// Terapkan update yang sudah dicek (lihat `apply_update`).
    pub fn apply(info: &UpdateInfo, install_dir: &Path) -> ApplyResult {
        apply_update(info, install_dir)
    }
}

// ---------------------------------------------------------------------------
// Versi hot-apply (C# AppliedHotVersionFile)
// ---------------------------------------------------------------------------

/// Penanda versi hot-update port Rust — DIPISAH dari C# (keputusan
/// abeng 1 Des 2026): C# memakai file yang sama namanya di
/// `%APPDATA%\BMachine`, jadi marker di folder bersama bisa dibaca
/// silang dan membuat salah satu aplikasi melewatkan update-nya
/// sendiri. Marker port tinggal di `%APPDATA%\BMachine-Rust`.
fn applied_hot_file() -> PathBuf {
    crate::db::rust_app_data_dir().join("applied_hot_version.txt")
}

pub fn read_applied_hot_version() -> Option<String> {
    read_applied_hot_version_from(&applied_hot_file())
}

/// Baca teks dan buang BOM UTF-8 di awal. Manifest/changelog/sums bisa ditulis
/// alat lain (script rilis PowerShell) yang menambahkan BOM, dan serde_json
/// MENOLAK BOM ("Format json salah di ..."). Semua pembacaan lewat helper ini.
pub fn read_text_no_bom(path: &Path) -> std::io::Result<String> {
    let text = fs::read_to_string(path)?;
    Ok(match text.strip_prefix('\u{feff}') {
        Some(rest) => rest.to_string(),
        None => text,
    })
}

pub fn read_applied_hot_version_from(path: &Path) -> Option<String> {
    read_text_no_bom(path)
        .ok()
        .map(|s| s.trim().trim_start_matches('v').to_string())
        .filter(|s| !s.is_empty())
}

pub fn save_applied_hot_version(version: &str) {
    save_applied_hot_version_to(&applied_hot_file(), version);
}

pub fn save_applied_hot_version_to(path: &Path, version: &str) {
    let v = version.trim().trim_start_matches('v');
    if v.is_empty() {
        return;
    }
    if let Some(dir) = path.parent() {
        let _ = fs::create_dir_all(dir);
    }
    let _ = fs::write(path, v);
}

// ---------------------------------------------------------------------------
// Penyalinan per-file (mesin update — dipakai langsung untuk hot-apply,
// dan dicerminkan helper PowerShell untuk update yang butuh restart)
// ---------------------------------------------------------------------------

fn is_app_component(name: &str) -> bool {
    name.eq_ignore_ascii_case("Aplikasi")
}

/// Komponen yang dipilih user (kosong = semua). Komponen yang tidak ada
/// di manifest diabaikan diam-diam.
fn chosen_components<'a>(
    components: &'a [ManifestComponentInfo],
    selected: &[String],
) -> Vec<&'a ManifestComponentInfo> {
    if selected.is_empty() {
        return components.iter().collect();
    }
    components
        .iter()
        .filter(|c| {
            selected
                .iter()
                .any(|s| s.eq_ignore_ascii_case(&c.name))
        })
        .collect()
}

/// Salin file-file komponen dari payload ke folder instalasi, HANYA file
/// yang terdaftar di peta `files` manifest (hash beda / belum ada).
/// File user di luar daftar TIDAK PERNAH disentuh — termasuk
/// `Scripts/Action/**` (Action JSX) dan file .py tambahan user di Master.
/// `remove-on-update.txt` di payload (bila ada) menghapus file yang
/// terdaftar di dalamnya, hanya bila komponen Aplikasi ikut dipilih.
/// Exe lama di-backup ke `.bak` sebelum ditimpa; gagal di tengah jalan →
/// backup dipulihkan.
pub fn apply_payload_files(
    install_dir: &Path,
    payload_dir: &Path,
    components: &[ManifestComponentInfo],
    selected: &[String],
) -> Result<ApplyReport, String> {
    let chosen = chosen_components(components, selected);
    let mut report = ApplyReport::default();
    let mut exe_backup: Option<PathBuf> = None;

    // Backup exe SEBELUM menyalin apa pun (bila komponen Aplikasi dipilih
    // dan exe sudah ada) — pemulihan saat gagal ada di bawah.
    let app_selected = chosen.iter().any(|c| is_app_component(&c.name));
    let exe_target = install_dir.join(INSTALL_EXE_NAME);
    if app_selected && exe_target.exists() {
        let bak = install_dir.join(format!("{}.bak", INSTALL_EXE_NAME));
        fs::copy(&exe_target, &bak)
            .map_err(|e| format!("Gagal membackup exe lama: {}", e))?;
        exe_backup = Some(bak);
    }

    let result: Result<ApplyReport, String> = (|| {
        let mut report = ApplyReport::default();
        for comp in &chosen {
            let Some(files) = &comp.files else {
                continue;
            };
            // Komponen atomic (Master): bila ada satu file berubah, salin
            // SELURUH komponen supaya isi folder tetap satu kesatuan.
            let copy_all = if comp.atomic {
                files.iter().any(|(rel, want)| {
                    let target = install_dir.join(rel.replace('/', &std::path::MAIN_SEPARATOR.to_string()));
                    match sha256_file(&target) {
                        Ok(have) => !have.eq_ignore_ascii_case(want),
                        Err(_) => true,
                    }
                })
            } else {
                false
            };
            for (rel, want_hash) in files {
                let rel_path = rel.replace('/', &std::path::MAIN_SEPARATOR.to_string());
                let target = install_dir.join(&rel_path);
                if !copy_all {
                    if let Ok(have) = sha256_file(&target) {
                        if have.eq_ignore_ascii_case(want_hash) {
                            report.skipped_same += 1;
                            continue;
                        }
                    }
                }
                let src = payload_dir.join(&rel_path);
                if !src.exists() {
                    return Err(format!("File payload tidak ada: {}", rel));
                }
                if let Some(parent) = target.parent() {
                    fs::create_dir_all(parent)
                        .map_err(|e| format!("Gagal membuat folder {}: {}", parent.display(), e))?;
                }
                fs::copy(&src, &target)
                    .map_err(|e| format!("Gagal menyalin {}: {}", rel, e))?;
                report.copied += 1;
            }
        }
        // Hapus file yang tidak ada lagi di versi baru (daftar dari payload).
        if app_selected {
            let remove_list = payload_dir.join(REMOVE_LIST_FILE_NAME);
            if remove_list.exists() {
                if let Ok(content) = fs::read_to_string(&remove_list) {
                    for line in content.lines() {
                        let rel = line.trim();
                        if rel.is_empty() || rel.starts_with('#') {
                            continue;
                        }
                        let target =
                            install_dir.join(rel.replace('/', &std::path::MAIN_SEPARATOR.to_string()));
                        if target.exists() {
                            match fs::remove_file(&target) {
                                Ok(()) => report.removed.push(rel.to_string()),
                                Err(e) => {
                                    return Err(format!("Gagal menghapus {}: {}", rel, e));
                                }
                            }
                        }
                    }
                }
            }
        }
        Ok(report)
    })();

    match result {
        Ok(r) => {
            // Sukses: hapus backup exe.
            if let Some(bak) = exe_backup {
                let _ = fs::remove_file(bak);
            }
            report = r;
            Ok(report)
        }
        Err(e) => {
            // Gagal: pulihkan exe lama dari backup.
            if let Some(bak) = exe_backup {
                let _ = fs::copy(&bak, &exe_target);
                let _ = fs::remove_file(&bak);
            }
            Err(e)
        }
    }
}

// ---------------------------------------------------------------------------
// Evaluasi restart (port C# EvaluateRestart)
// ---------------------------------------------------------------------------

/// Perlu restart atau tidak. Restart WAJIB bila exe/Assets berubah, ada file
/// skrip BARU/HILANG, atau manifest lama tanpa daftar file. Hanya ISI file
/// skrip yang berubah → cukup disalin tanpa menutup aplikasi.
pub fn evaluate_restart(info: &UpdateInfo, install_dir: &Path) -> (bool, String) {
    let comps: Vec<&ManifestComponentInfo> = info
        .components
        .iter()
        .filter(|c| c.files.as_ref().map(|f| !f.is_empty()).unwrap_or(false))
        .collect();
    if comps.is_empty() {
        return (true, "Manifest lama tanpa daftar file: pakai jalur salin penuh.".to_string());
    }
    for comp in &comps {
        let is_app = is_app_component(&comp.name);
        let files = comp.files.as_ref().unwrap();
        for rel in files.keys() {
            let target = install_dir.join(rel.replace('/', &std::path::MAIN_SEPARATOR.to_string()));
            if !target.exists() {
                if is_app {
                    return (true, "EXE/Assets belum lengkap di folder instalasi.".to_string());
                }
                return (
                    true,
                    format!("Ada file skrip baru ({}); daftar tombol dibangun saat start.", rel),
                );
            }
            if is_app {
                match sha256_file(&target) {
                    Ok(have) => {
                        if !have.eq_ignore_ascii_case(&files[rel]) {
                            return (true, "Program (exe/Assets) berubah.".to_string());
                        }
                    }
                    Err(_) => {
                        return (true, "Gagal memeriksa file program.".to_string());
                    }
                }
            }
        }
        // File yang ADA di install tapi tidak ada lagi di payload = dihapus
        // di versi baru (hanya komponen skrip, mengikuti `paths`).
        if !is_app && !comp.paths.is_empty() {
            let wanted: std::collections::HashSet<String> = files
                .keys()
                .map(|k| k.replace('\\', "/"))
                .collect();
            for p in &comp.paths {
                let dir = install_dir
                    .join(p.replace('\\', "/").replace('/', &std::path::MAIN_SEPARATOR.to_string()));
                if !dir.is_dir() {
                    continue;
                }
                let mut stack = vec![dir];
                while let Some(d) = stack.pop() {
                    if let Ok(entries) = fs::read_dir(&d) {
                        for entry in entries.flatten() {
                            let path = entry.path();
                            if path.is_dir() {
                                stack.push(path);
                            } else if let Ok(rel) = path.strip_prefix(install_dir) {
                                let rel_s = rel
                                    .to_string_lossy()
                                    .replace('\\', "/");
                                if !wanted.contains(&rel_s) {
                                    return (
                                        true,
                                        format!("Ada file skrip yang dihapus ({}).", rel_s),
                                    );
                                }
                            }
                        }
                    }
                }
            }
        }
    }
    (
        false,
        "Hanya isi file skrip yang berubah: cukup disalin tanpa menutup aplikasi.".to_string(),
    )
}

// ---------------------------------------------------------------------------
// Helper PowerShell (port C# BuildApplyScript) — update butuh restart
// ---------------------------------------------------------------------------

/// Bangun skrip PowerShell yang menyalin payload ke folder instalasi
/// SETELAH aplikasi keluar (exe terkunci saat aplikasi jalan), lalu membuka
/// aplikasi lagi. Hanya file komponen terpilih yang disalin (mode per-file
/// bila manifest membawa peta file; bila tidak, mode salin penuh seperti
/// perilaku lama C#). Skrip menulis log ke `%TEMP%\bmachine-update.log`
/// dan menghapus dirinya sendiri setelah selesai.
pub fn build_apply_script(
    payload: &Path,
    install_dir: &Path,
    process_id: u32,
    selected_components: &[String],
    manifest_components: &[ManifestComponentInfo],
    restart_app: bool,
) -> String {
    fn q(value: &str) -> String {
        format!("'{}'", value.replace('\'', "''"))
    }
    let log = std::env::var("TEMP")
        .unwrap_or_else(|_| ".".to_string())
        + "\\bmachine-update.log";

    let comps: Vec<&ManifestComponentInfo> = manifest_components.iter().collect();
    let has_file_maps = comps
        .iter()
        .any(|c| c.files.as_ref().map(|f| !f.is_empty()).unwrap_or(false));
    let mut selected: Vec<String> = selected_components
        .iter()
        .filter(|s| !s.trim().is_empty())
        .cloned()
        .collect();
    if has_file_maps && selected.is_empty() {
        selected = comps.iter().map(|c| c.name.clone()).collect();
    }
    // Satu klik = semua file yang dibutuhkan versi baru: komponen Aplikasi
    // (exe utama) SELALU ikut, apa pun pilihan dialog. Dulu exe bisa
    // tertinggal -> app jalan versi lama -> update ditawari lagi (rantai).
    for c in comps.iter() {
        if is_app_component(&c.name) && !selected.iter().any(|s| s.eq_ignore_ascii_case(&c.name)) {
            selected.push(c.name.clone());
        }
    }

    let mut sb = String::new();
    sb.push_str("$ErrorActionPreference = 'Continue'\n");
    sb.push_str(&format!("$log = {}\n", q(&log)));
    sb.push_str("function Write-Log([string]$m) {\n");
    sb.push_str("    try { Add-Content -LiteralPath $log -Value ('[{0}] {1}' -f (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'), $m) } catch { }\n");
    sb.push_str("}\n\n");
    sb.push_str(&format!("$install = {}\n", q(&install_dir.to_string_lossy())));
    sb.push_str(&format!("$payload = {}\n", q(&payload.to_string_lossy())));
    sb.push_str(&format!("$exe     = Join-Path $install '{}'\n\n", INSTALL_EXE_NAME));
    sb.push_str("Write-Log '--- mulai update ---'\n");
    if restart_app {
        sb.push_str(&format!(
            "try {{ Wait-Process -Id {} -Timeout 180 -ErrorAction SilentlyContinue }} catch {{ }}\n",
            process_id
        ));
    } else {
        sb.push_str("Write-Log 'update tanpa restart: aplikasi tetap jalan'\n");
    }
    sb.push_str("Start-Sleep -Milliseconds 800\n\n");

    if has_file_maps {
        // Mode per-file: daftar file + hash dari manifest (JSON).
        let comp_json = serde_json::json!({
            "selected": selected,
            "components": comps.iter().map(|c| serde_json::json!({
                "name": c.name, "changed": c.changed, "included": c.included,
                "paths": c.paths, "atomic": c.atomic, "files": c.files,
            })).collect::<Vec<_>>(),
        });
        let json_str = serde_json::to_string(&comp_json).unwrap_or_default();
        sb.push_str(&format!("$componentsJson = {}\n", q(&json_str)));
        sb.push_str("$components = ($componentsJson | ConvertFrom-Json).components\n");
        sb.push_str("$selectedSet = @(($componentsJson | ConvertFrom-Json).selected)\n");
        sb.push_str("function Copy-One([string]$rel) {\n");
        sb.push_str("    $dst = [IO.Path]::Combine($install, ($rel -replace '/', [IO.Path]::DirectorySeparatorChar))\n");
        sb.push_str("    $dir = [IO.Path]::GetDirectoryName($dst)\n");
        sb.push_str("    if ($dir -and -not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }\n");
        sb.push_str("    $src = Join-Path $payload ($rel -replace '/', [IO.Path]::DirectorySeparatorChar)\n");
        sb.push_str("    # Exe bisa masih terkunci sesaat setelah proses lama mati: coba 10x1s.\n");
        sb.push_str("    for ($i = 0; $i -lt 10; $i++) {\n");
        sb.push_str("        try { Copy-Item -LiteralPath $src -Destination $dst -Force -ErrorAction Stop; return $true }\n");
        sb.push_str("        catch { Start-Sleep -Seconds 1 }\n");
        sb.push_str("    }\n");
        sb.push_str("    Write-Log ('GAGAL salin: ' + $rel)\n");
        sb.push_str("    return $false\n");
        sb.push_str("}\n");
        sb.push_str("function Get-InstalledHash([string]$rel) {\n");
        sb.push_str("    $dst = [IO.Path]::Combine($install, ($rel -replace '/', [IO.Path]::DirectorySeparatorChar))\n");
        sb.push_str("    if (-not (Test-Path -LiteralPath $dst)) { return '' }\n");
        sb.push_str("    try { return (Get-FileHash -LiteralPath $dst -Algorithm SHA256).Hash } catch { return '' }\n");
        sb.push_str("}\n");
        sb.push_str("if ($selectedSet -contains 'Aplikasi') {\n");
        sb.push_str("    if (Test-Path -LiteralPath $exe) {\n");
        sb.push_str("        try { Copy-Item -LiteralPath $exe -Destination ($exe + '.bak') -Force } catch { Write-Log ('backup gagal: ' + $_.Exception.Message) }\n");
        sb.push_str("    }\n");
        sb.push_str("    $removeList = Join-Path $payload 'remove-on-update.txt'\n");
        sb.push_str("    if (Test-Path -LiteralPath $removeList) {\n");
        sb.push_str("        foreach ($rel in (Get-Content -LiteralPath $removeList)) {\n");
        sb.push_str("            $rel = $rel.Trim()\n");
        sb.push_str("            if ($rel -eq '' -or $rel.StartsWith('#')) { continue }\n");
        sb.push_str("            $t = [IO.Path]::Combine($install, $rel.Replace('/', [IO.Path]::DirectorySeparatorChar))\n");
        sb.push_str("            if (Test-Path -LiteralPath $t) {\n");
        sb.push_str("                try { Remove-Item -LiteralPath $t -Force -ErrorAction Stop; Write-Log ('dihapus: ' + $rel) }\n");
        sb.push_str("                catch { Write-Log ('gagal hapus ' + $rel + ': ' + $_.Exception.Message) }\n");
        sb.push_str("            }\n");
        sb.push_str("        }\n");
        sb.push_str("    }\n");
        sb.push_str("}\n");
        sb.push_str("try {\n");
        sb.push_str("    foreach ($comp in $components) {\n");
        sb.push_str("        if (-not ($selectedSet -contains $comp.name)) { Write-Log ('komponen ' + $comp.name + ' dilewati (tidak dipilih)'); continue }\n");
        sb.push_str("        if (-not $comp.files) { Write-Log ('komponen ' + $comp.name + ': manifest tanpa daftar file, dilewati'); continue }\n");
        sb.push_str("        $props = @($comp.files.PSObject.Properties)\n");
        sb.push_str("        $copyAll = $false\n");
        sb.push_str("        if ($comp.atomic) {\n");
        sb.push_str("            foreach ($p in $props) { if ((Get-InstalledHash $p.Name) -ne $p.Value) { $copyAll = $true; break } }\n");
        sb.push_str("            if (-not $copyAll) { Write-Log ('komponen ' + $comp.name + ' sudah sama, dilewati'); continue }\n");
        sb.push_str("        }\n");
        sb.push_str("        $n = 0\n");
        sb.push_str("        $copied = 0; $bad = 0\n");
        sb.push_str("        foreach ($p in $props) {\n");
        sb.push_str("            if (-not $copyAll -and (Get-InstalledHash $p.Name) -eq $p.Value) { continue }\n");
        sb.push_str("            if (Copy-One $p.Name) { $copied++ } else { $bad++ }\n");
        sb.push_str("        }\n");
        sb.push_str("        $n = $copied\n");
        sb.push_str("        if ($bad -gt 0) { Write-Log ('komponen ' + $comp.name + ': ' + $bad + ' file GAGAL') }\n");
        sb.push_str("        Write-Log ('komponen ' + $comp.name + ': ' + $n + ' dari ' + $props.Count + ' file disalin')\n");
        sb.push_str("    }\n");
        sb.push_str("    if (Test-Path -LiteralPath ($exe + '.bak')) { try { Remove-Item -LiteralPath ($exe + '.bak') -Force } catch { } }\n");
        sb.push_str("} catch {\n");
        sb.push_str("    Write-Log ('gagal update: ' + $_.Exception.Message)\n");
        sb.push_str("    if (Test-Path -LiteralPath ($exe + '.bak')) { try { Copy-Item -LiteralPath ($exe + '.bak') -Destination $exe -Force; Write-Log 'exe lama dipulihkan' } catch { } }\n");
        sb.push_str("}\n");
    } else {
        // Mode lama: salin seluruh payload apa adanya.
        sb.push_str("try {\n");
        sb.push_str("    Copy-Item -Path (Join-Path $payload '*') -Destination $install -Force -Recurse\n");
        sb.push_str("    Write-Log 'payload tersalin (mode lama)'\n");
        sb.push_str("} catch {\n");
        sb.push_str("    Write-Log ('gagal salin payload: ' + $_.Exception.Message)\n");
        sb.push_str("}\n");
    }

    if restart_app {
        // Verifikasi dulu: exe di disk harus sama dengan manifest.
        // Gagal = JANGAN buka aplikasi lama (dulu Start-Process selalu
        // membuka exe LAMA bila copy gagal karena terkunci).
        sb.push_str("$failed = $false\n");
        sb.push_str("if ($selectedSet -contains 'Aplikasi') {\n");
        sb.push_str("    foreach ($comp in $components) {\n");
        sb.push_str("        if (-not $comp.files -or -not ($selectedSet -contains $comp.name)) { continue }\n");
        sb.push_str("        if ($comp.name -ne 'Aplikasi') { continue }\n");
        sb.push_str("        foreach ($p in @($comp.files.PSObject.Properties)) {\n");
        sb.push_str("            if ((Get-InstalledHash $p.Name) -ne $p.Value) { $failed = $true; Write-Log ('BEDA: ' + $p.Name) }\n");
        sb.push_str("        }\n");
        sb.push_str("    }\n");
        sb.push_str("}\n");
        sb.push_str("if ($failed) {\n");
        sb.push_str("    Write-Log 'VERIFIKASI GAGAL - aplikasi tidak dibuka otomatis'\n");
        sb.push_str("    exit 1\n");
        sb.push_str("}\n");
        sb.push_str("Write-Log 'membuka aplikasi'\n");
        sb.push_str("Start-Process -FilePath $exe\n");
    } else {
        sb.push_str("Write-Log 'selesai tanpa restart'\n");
    }
    sb.push_str("Remove-Item -LiteralPath $MyInvocation.MyCommand.Path -Force -ErrorAction SilentlyContinue\n");
    sb
}

// ---------------------------------------------------------------------------
// Penerapan update
// ---------------------------------------------------------------------------

/// Unduh file lewat HTTP(S) ke `dest` (dipakai aset GitHub). Mengembalikan
/// ukuran byte yang diunduh.
pub fn download_to_file(url: &str, dest: &Path) -> Result<u64, String> {
    let client = github_client()?;
    let mut res = client
        .get(url)
        .send()
        .map_err(|e| format!("Gagal mengunduh {}: {}", url, e))?;
    if !res.status().is_success() {
        return Err(format!("Unduhan menjawab HTTP {}", res.status()));
    }
    if let Some(parent) = dest.parent() {
        fs::create_dir_all(parent)
            .map_err(|e| format!("Gagal membuat folder {}: {}", parent.display(), e))?;
    }
    let mut file =
        fs::File::create(dest).map_err(|e| format!("Gagal membuat {}: {}", dest.display(), e))?;
    let bytes = res
        .copy_to(&mut file)
        .map_err(|e| format!("Gagal menulis {}: {}", dest.display(), e))?;
    file.flush()
        .map_err(|e| format!("Gagal menulis {}: {}", dest.display(), e))?;
    Ok(bytes)
}

/// Terapkan update yang sudah dicek. Cabang Windows saja yang benar-benar
/// memasang (installer / helper PowerShell); di Linux/macOS mengembalikan
/// pesan jujur — logika per-file-nya tetap bisa dites lewat
/// `apply_payload_files` (dipakai unit test).
pub fn apply_update(info: &UpdateInfo, install_dir: &Path) -> ApplyResult {
    if !cfg!(target_os = "windows") {
        return ApplyResult::err(
            "Pemasangan update hanya tersedia di Windows (cek-update tetap jalan di Linux).",
        );
    }
    if info.is_github_source {
        return apply_github(info, install_dir);
    }
    apply_lan(info, install_dir)
}

fn apply_github(info: &UpdateInfo, install_dir_for_github: &Path) -> ApplyResult {
    if info.download_url.is_empty() {
        return ApplyResult::err("Tidak ada URL unduhan installer di info update.");
    }
    let temp = std::env::temp_dir();
    let setup_path = temp.join(
        info.download_url
            .rsplit('/')
            .next()
            .filter(|s| !s.is_empty())
            .unwrap_or("BMachine-Setup.exe"),
    );
    if let Err(e) = download_to_file(&info.download_url, &setup_path) {
        return ApplyResult::err(format!("Gagal mengunduh installer: {}", e));
    }
    // Verifikasi SHA-256 bila rilis membawa SHA256SUMS.txt.
    if !info.sha256sums_url.is_empty() {
        let sums_path = temp.join("BMachine-SHA256SUMS.txt");
        match download_to_file(&info.sha256sums_url, &sums_path) {
            Ok(_) => {
                if let Ok(text) = read_text_no_bom(&sums_path) {
                    let sums = parse_sha256sums(&text);
                    let file_name = setup_path
                        .file_name()
                        .map(|n| n.to_string_lossy().to_string())
                        .unwrap_or_default();
                    if let Some(want) = sums.get(&file_name) {
                        match sha256_file(&setup_path) {
                            Ok(have) => {
                                if !have.eq_ignore_ascii_case(want) {
                                    return ApplyResult::err(
                                        "Installer tidak cocok dengan SHA256SUMS.txt. Update dibatalkan.",
                                    );
                                }
                            }
                            Err(e) => {
                                return ApplyResult::err(format!(
                                    "Gagal memeriksa hash installer: {}",
                                    e
                                ));
                            }
                        }
                    }
                }
            }
            Err(e) => {
                return ApplyResult::err(format!("Gagal mengunduh SHA256SUMS.txt: {}", e));
            }
        }
    }
    // Jalankan installer 2 detik lagi (aplikasi menutup dulu supaya exe
    // lama tidak terkunci), lalu pemanggil menutup aplikasi.
    // `/S /D=<folder app yang sedang jalan>`: installer NSIS default
    // memasang ke $LOCALAPPDATA\BMachine (atau dir registry lama) — bila
    // user menjalankan BmaSlint dari folder lain (mis. salinan harian),
    // exe yang dijalankan TIDAK pernah berubah dan update ditawari lagi
    // (rantai). `/D=` harus argumen TERAKHIR dan tanpa tanda kutip.
    let target_dir = install_dir_for_github.to_string_lossy().to_string();
    let ps = format!(
        "Start-Sleep -Seconds 2; Start-Process -FilePath '{}' -ArgumentList '/S', '/D={}'",
        setup_path.to_string_lossy().replace('\'', "''"),
        target_dir.replace('\'', "''")
    );
    // Item 14 (3 Des 2026): powershell.exe tanpa CREATE_NO_WINDOW
    // bikin console kedip (walau sudah -WindowStyle Hidden).
    let mut cmd = std::process::Command::new("powershell.exe");
    cmd.args([
        "-NoProfile",
        "-ExecutionPolicy",
        "Bypass",
        "-WindowStyle",
        "Hidden",
        "-Command",
        &ps,
    ]);
    crate::platform::no_console_window(&mut cmd);
    match cmd.spawn() {
        Ok(_) => ApplyResult::ok(
            "Installer BmaSlint akan berjalan setelah aplikasi menutup.",
            true,
        ),
        Err(e) => ApplyResult::err(format!("Gagal menjalankan installer: {}", e)),
    }
}

fn apply_lan(info: &UpdateInfo, install_dir: &Path) -> ApplyResult {
    if info.payload_folder.is_empty() {
        return ApplyResult::err("Sumber update tidak valid.");
    }
    let payload = Path::new(&info.payload_folder);
    if !payload.is_dir() {
        return ApplyResult::err(format!(
            "Folder payload tidak ditemukan: {}",
            info.payload_folder
        ));
    }
    let payload_exe = payload.join(INSTALL_EXE_NAME);
    if !payload_exe.exists() {
        return ApplyResult::err(format!(
            "Payload tidak berisi {}. (Payload C# berisi BMachine.App.exe — bukan untuk port ini.)",
            INSTALL_EXE_NAME
        ));
    }
    // Verifikasi hash exe payload bila manifest membawa sha256.
    if !info.sha256.is_empty() {
        match sha256_file(&payload_exe) {
            Ok(have) => {
                if !have.eq_ignore_ascii_case(&info.sha256) {
                    return ApplyResult::err(
                        "Payload tidak cocok dengan manifest (SHA256 beda). Update dibatalkan.",
                    );
                }
            }
            Err(e) => return ApplyResult::err(format!("Gagal memeriksa hash payload: {}", e)),
        }
    }
    let (need_restart, reason) = evaluate_restart(info, install_dir);
    // Marker hanya untuk update skrip murni: kalau exe/Assets ikut berubah,
    // marker bisa menelan update exe (cek berikutnya "sudah diterapkan
    // tanpa restart" padahal app masih versi lama) -> selalu restart.
    if !need_restart {
        // Hanya isi skrip berubah: salin langsung saat aplikasi jalan.
        match apply_payload_files(install_dir, payload, &info.components, &[]) {
            Ok(report) => {
                save_applied_hot_version(&info.latest_version);
                return ApplyResult::ok(
                    format!(
                        "Update skrip diterapkan tanpa menutup aplikasi ({} file disalin; langsung berlaku saat tombol dipakai).",
                        report.copied
                    ),
                    false,
                );
            }
            Err(e) => return ApplyResult::err(e),
        }
    }
    // Butuh restart: tulis helper PowerShell, jalankan tersembunyi.
    let script = build_apply_script(
        payload,
        install_dir,
        std::process::id(),
        &[],
        &info.components,
        true,
    );
    let script_path = std::env::temp_dir().join(format!(
        "bmachine-update-{}.ps1",
        std::time::SystemTime::now()
            .duration_since(std::time::UNIX_EPOCH)
            .map(|d| d.as_millis())
            .unwrap_or(0)
    ));
    if let Err(e) = fs::write(&script_path, &script) {
        return ApplyResult::err(format!("Gagal menulis helper update: {}", e));
    }
    // Item 14 (3 Des 2026): lihat installer di atas — powershell
    // helper update juga tanpa console.
    let mut cmd = std::process::Command::new("powershell.exe");
    cmd.args([
        "-NoProfile",
        "-ExecutionPolicy",
        "Bypass",
        "-WindowStyle",
        "Hidden",
        "-File",
        &script_path.to_string_lossy(),
    ]);
    crate::platform::no_console_window(&mut cmd);
    match cmd.spawn() {
        Ok(_) => ApplyResult::ok(
            format!(
                "Update disiapkan ({}). Aplikasi akan menutup lalu terbuka lagi dengan versi baru.",
                reason
            ),
            true,
        ),
        Err(e) => ApplyResult::err(format!("Gagal menyiapkan update: {}", e)),
    }
}

// ---------------------------------------------------------------------------
// Tes
// ---------------------------------------------------------------------------

#[cfg(test)]
mod tests {
    use super::*;
    use std::io::Write as _;

    fn write_file(path: &Path, content: &[u8]) {
        if let Some(p) = path.parent() {
            let _ = fs::create_dir_all(p);
        }
        let mut f = fs::File::create(path).unwrap();
        f.write_all(content).unwrap();
    }

    fn comp(name: &str, files: &[(&str, &str)]) -> ManifestComponentInfo {
        ManifestComponentInfo {
            name: name.to_string(),
            changed: true,
            included: true,
            paths: vec![],
            files: Some(
                files
                    .iter()
                    .map(|(k, v)| (k.to_string(), v.to_string()))
                    .collect(),
            ),
            atomic: false,
        }
    }

    #[test]
    fn version_parse_and_compare() {
        assert_eq!(parse_version("0.2.0"), Some((0, 2, 0)));
        assert_eq!(parse_version("v1.0.0"), Some((1, 0, 0)));
        assert_eq!(parse_version("15.15"), Some((15, 15, 0)));
        assert_eq!(parse_version(""), None);
        assert_eq!(parse_version("abc"), None);
        assert!(is_newer("0.2.0", "0.1.1"));
        assert!(is_newer("0.10.0", "0.2.0"));
        assert!(!is_newer("0.2.0", "0.2.0"));
        assert!(!is_newer("0.1.1", "0.2.0")); // downgrade bukan update
        assert!(is_newer("v0.3.0", "0.2.0"));
        assert!(!is_newer("8.4.0", "8.4.0"));
    }

    #[test]
    fn tag_prefix_is_bmachine_v() {
        assert_eq!(TAG_PREFIX, "bmachine-v");
        assert_eq!(version_from_tag("bmachine-v0.2.0"), Some("0.2.0".to_string()));
        assert_eq!(version_from_tag("bmachine-v1.0.0"), Some("1.0.0".to_string()));
        // Tag app lain di monorepo + pola lama ditolak.
        assert_eq!(version_from_tag("bmachine-rs-v0.2.0"), None);
        assert_eq!(version_from_tag("pixacompact-v1.0.0"), None);
        assert_eq!(version_from_tag("v0.2.0"), None);
        assert_eq!(version_from_tag("bmachine-vabc"), None);
    }

    #[test]
    fn github_release_parsing_filters_tags() {
        let json = r#"[
            {"tag_name": "pixacompact-v2.0.0", "draft": false, "prerelease": false,
             "html_url": "https://example/x", "body": "lain",
             "assets": [{"name": "Pixa-Setup-2.0.0.exe", "browser_download_url": "https://example/pixa.exe", "size": 1}]},
            {"tag_name": "bmachine-v0.2.0", "draft": false, "prerelease": true,
             "html_url": "https://example/y", "body": "prerelease",
             "assets": [{"name": "BMachine-Setup-0.2.0.exe", "browser_download_url": "https://example/pre.exe", "size": 1}]},
            {"tag_name": "bmachine-v0.1.1", "draft": false, "prerelease": false,
             "html_url": "https://github.com/zhensmarks/mono/releases/tag/bmachine-v0.1.1",
             "body": "- Perbaikan A\n- Perbaikan B",
             "assets": [
               {"name": "BMachine-Setup-0.1.1.exe", "browser_download_url": "https://example/setup.exe", "size": 123456},
               {"name": "BMachine-Portable-0.1.1.exe", "browser_download_url": "https://example/port.exe", "size": 999},
               {"name": "SHA256SUMS.txt", "browser_download_url": "https://example/sums.txt", "size": 200}
             ]}
        ]"#;
        let rel = parse_github_releases(json).expect("rilis bmachine-v0.1.1 harus ketemu");
        assert_eq!(rel.version, "0.1.1");
        assert_eq!(rel.setup_url, "https://example/setup.exe");
        assert_eq!(rel.setup_name, "BMachine-Setup-0.1.1.exe");
        assert_eq!(rel.setup_size, 123456);
        assert_eq!(rel.portable_url, "https://example/port.exe");
        assert_eq!(rel.sha256sums_url, "https://example/sums.txt");
        assert_eq!(rel.notes, vec!["Perbaikan A", "Perbaikan B"]);
    }

    #[test]
    fn github_release_none_when_no_bmachine_tag() {
        let json = r#"[{"tag_name": "pixacompact-v2.0.0", "draft": false, "prerelease": false,
             "html_url": "https://example/x", "body": "", "assets": []}]"#;
        assert!(parse_github_releases(json).is_none());
        assert!(parse_github_releases("[]").is_none());
        assert!(parse_github_releases("bukan json").is_none());
    }

    #[test]
    fn sha256sums_parsing() {
        let text = "abc123  BMachine-Setup-0.2.0.exe\nDEF456 *BMachine-Portable-0.2.0.exe\n# komentar\n";
        let map = parse_sha256sums(text);
        assert_eq!(map.get("BMachine-Setup-0.2.0.exe").unwrap(), "abc123");
        assert_eq!(
            map.get("BMachine-Portable-0.2.0.exe").unwrap(),
            "def456"
        );
    }

    #[test]
    fn sha256_file_matches_known_hash() {
        let dir = std::env::temp_dir().join("bm-test-hash");
        let _ = fs::remove_dir_all(&dir);
        let p = dir.join("a.txt");
        write_file(&p, b"abc");
        // SHA-256("abc") yang dikenal.
        assert_eq!(
            sha256_file(&p).unwrap(),
            "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad"
        );
        let _ = fs::remove_dir_all(&dir);
    }

    #[test]
    fn resolve_candidates_order_env_then_configured() {
        // Rust 1.100: set_var/remove_var unsafe — bungkus unsafe (seperti credman.rs).
        unsafe { std::env::set_var("BMACHINE_UPDATE_DIR", "  \"C:\\Update\"  ") };
        let c = resolve_candidates(Some("D:\\LanUpdate"));
        assert_eq!(c[0], "C:\\Update");
        assert_eq!(c[1], "D:\\LanUpdate");
        unsafe { std::env::remove_var("BMACHINE_UPDATE_DIR") };
        let c2 = resolve_candidates(Some("D:\\LanUpdate"));
        assert_eq!(c2, vec!["D:\\LanUpdate".to_string()]);
        // Tanpa konfigurasi apa pun: kosong (default NAS C# SENGAJA tidak ada).
        let c3 = resolve_candidates(None);
        assert!(c3.is_empty());
    }

    fn hash_of(content: &[u8]) -> String {
        let mut h = sha2::Sha256::new();
        h.update(content);
        hex_encode(&h.finalize())
    }

    /// Simulasi update LAN: kustomisasi user WAJIB selamat.
    #[test]
    fn apply_preserves_user_customizations() {
        let base = std::env::temp_dir().join("bm-test-preserve");
        let _ = fs::remove_dir_all(&base);
        let install = base.join("install");
        let payload = base.join("payload");

        // --- Instalasi lama: exe + Master lama + kustomisasi user ---
        write_file(&install.join("BMachine.exe"), b"exe-lama");
        write_file(&install.join("Scripts/Master/buat_master.py"), b"master-lama");
        // Kustomisasi user: Action JSX + file .py tambahan di Master + DB.
        write_file(
            &install.join("Scripts/Action/SEND-LOGO.jsx"),
            b"jsx-kustom-user",
        );
        write_file(
            &install.join("Scripts/Action/_tb_C-REDAKSI.jsx"),
            b"toolbox-kustom",
        );
        write_file(
            &install.join("Scripts/Master/skrip_saya.py"),
            b"punya-user",
        );
        write_file(&install.join("BMachine.db"), b"db-user");

        // --- Payload baru: exe baru + buat_master.py baru (terdaftar) ---
        let exe_baru = b"exe-baru";
        let master_baru = b"master-baru";
        write_file(&payload.join("BMachine.exe"), exe_baru);
        write_file(&payload.join("Scripts/Master/buat_master.py"), master_baru);
        // Payload TIDAK berisi Action JSX maupun skrip_saya.py.
        let comps = vec![
            comp(
                "Aplikasi",
                &[("BMachine.exe", &hash_of(exe_baru))],
            ),
            comp(
                "Master",
                &[("Scripts/Master/buat_master.py", &hash_of(master_baru))],
            ),
        ];

        let report = apply_payload_files(&install, &payload, &comps, &[]).unwrap();
        assert_eq!(report.copied, 2);

        // Yang di-update berubah:
        assert_eq!(fs::read(install.join("BMachine.exe")).unwrap(), exe_baru);
        assert_eq!(
            fs::read(install.join("Scripts/Master/buat_master.py")).unwrap(),
            master_baru
        );
        // Kustomisasi user UTUH byte-per-byte:
        assert_eq!(
            fs::read(install.join("Scripts/Action/SEND-LOGO.jsx")).unwrap(),
            b"jsx-kustom-user"
        );
        assert_eq!(
            fs::read(install.join("Scripts/Action/_tb_C-REDAKSI.jsx")).unwrap(),
            b"toolbox-kustom"
        );
        assert_eq!(
            fs::read(install.join("Scripts/Master/skrip_saya.py")).unwrap(),
            b"punya-user"
        );
        assert_eq!(fs::read(install.join("BMachine.db")).unwrap(), b"db-user");
        // Tidak ada file .bak tertinggal setelah sukses:
        assert!(!install.join("BMachine.exe.bak").exists());

        let _ = fs::remove_dir_all(&base);
    }

    #[test]
    fn apply_skips_unchanged_and_restores_exe_on_failure() {
        let base = std::env::temp_dir().join("bm-test-apply2");
        let _ = fs::remove_dir_all(&base);
        let install = base.join("install");
        let payload = base.join("payload");
        write_file(&install.join("BMachine.exe"), b"exe-lama");
        write_file(&install.join("Scripts/Master/buat_master.py"), b"sama");
        // Payload: exe baru OK, tapi satu file Master HILANG dari payload.
        write_file(&payload.join("BMachine.exe"), b"exe-baru");
        let comps = vec![
            comp("Aplikasi", &[("BMachine.exe", &hash_of(b"exe-baru"))]),
            comp(
                "Master",
                &[
                    ("Scripts/Master/buat_master.py", &hash_of(b"sama")),
                    ("Scripts/Master/wisuda.py", &hash_of(b"baru")),
                ],
            ),
        ];
        let err = apply_payload_files(&install, &payload, &comps, &[]).unwrap_err();
        assert!(err.contains("wisuda.py"), "pesan error: {}", err);
        // Exe lama DIPULIHKAN dari .bak walau penyalinan gagal di tengah:
        assert_eq!(fs::read(install.join("BMachine.exe")).unwrap(), b"exe-lama");
        assert!(!install.join("BMachine.exe.bak").exists());
        let _ = fs::remove_dir_all(&base);
    }

    #[test]
    fn evaluate_restart_rules() {
        let base = std::env::temp_dir().join("bm-test-restart");
        let _ = fs::remove_dir_all(&base);
        let install = base.join("install");
        write_file(&install.join("BMachine.exe"), b"exe");
        write_file(&install.join("Scripts/Master/buat_master.py"), b"v1");

        // Hanya isi skrip berubah -> tanpa restart.
        let mut info = UpdateInfo::default();
        info.components = vec![
            comp("Aplikasi", &[("BMachine.exe", &hash_of(b"exe"))]),
            comp(
                "Master",
                &[("Scripts/Master/buat_master.py", &hash_of(b"v2"))],
            ),
        ];
        let (need, _) = evaluate_restart(&info, &install);
        assert!(!need, "isi skrip saja berubah harus hot-apply");

        // Exe berubah -> restart.
        info.components[0] = comp("Aplikasi", &[("BMachine.exe", &hash_of(b"exe-baru"))]);
        let (need, reason) = evaluate_restart(&info, &install);
        assert!(need, "exe berubah harus restart: {}", reason);

        // File skrip baru di manifest -> restart (daftar tombol dibangun saat start).
        let mut info2 = UpdateInfo::default();
        info2.components = vec![comp(
            "Master",
            &[("Scripts/Master/skrip_baru.py", &hash_of(b"x"))],
        )];
        let (need, _) = evaluate_restart(&info2, &install);
        assert!(need, "file skrip baru harus restart");

        // Manifest tanpa daftar file -> restart (jalur lama).
        let info3 = UpdateInfo::default();
        let (need, _) = evaluate_restart(&info3, &install);
        assert!(need, "manifest lama harus restart");
        let _ = fs::remove_dir_all(&base);
    }

    #[test]
    fn apply_script_mentions_only_listed_components() {
        let comps = vec![
            comp("Aplikasi", &[("BMachine.exe", "aa")]),
            comp("Master", &[("Scripts/Master/buat_master.py", "bb")]),
        ];
        let script = build_apply_script(
            Path::new("C:\\payload"),
            Path::new("C:\\BMachine"),
            1234,
            &[],
            &comps,
            true,
        );
        // Wajib ada: tunggu proses keluar, backup .bak, buka lagi aplikasi.
        assert!(script.contains("Wait-Process -Id 1234"));
        assert!(script.contains(".bak"));
        assert!(script.contains("Start-Process -FilePath $exe"));
        assert!(script.contains("bmachine-update.log"));
        // TIDAK PERNAH menyalin Action JSX: skrip hanya menyalin file dari
        // peta komponen (Aplikasi + Master) — tidak ada blok Action.
        assert!(!script.contains("Scripts\\Action"));
        assert!(!script.contains("Scripts/Action"));
        // Hapus diri sendiri setelah selesai.
        assert!(script.contains("MyInvocation.MyCommand.Path"));
    }

    #[test]
    fn manifest_with_utf8_bom_still_parses() {
        // Regresi 4 Des 2026: script rilis PowerShell menulis manifest.json
        // dengan BOM -> serde_json gagal -> dialog update berkata
        // "Format json salah di \\delapanmataair\...". Manifest dengan BOM
        // harus tetap terbaca (dan rilis baru menulis tanpa BOM).
        let dir = std::env::temp_dir().join("bm-test-manifest-bom");
        let _ = fs::remove_dir_all(&dir);
        let _ = fs::create_dir_all(&dir);
        let body = r#"{"version":"9.9.9","notes":["naik"],"sha256":"abc","sizeBytes":12}"#;
        let mut bytes = vec![0xEF, 0xBB, 0xBF];
        bytes.extend_from_slice(body.as_bytes());
        write_file(&dir.join(MANIFEST_FILE_NAME), &bytes);

        let (info, status) = check_lan(Some(&dir.to_string_lossy())).expect("LAN harus OK");
        assert_eq!(info.latest_version, "9.9.9", "status: {status}");
        assert!(info.is_update_available);
        let _ = fs::remove_dir_all(&dir);
    }

    #[test]
    fn applied_hot_version_roundtrip() {
        let dir = std::env::temp_dir().join("bm-test-hot");
        let _ = fs::remove_dir_all(&dir);
        let path = dir.join("applied_hot_version.txt");
        assert_eq!(read_applied_hot_version_from(&path), None);
        save_applied_hot_version_to(&path, "v0.2.0");
        assert_eq!(
            read_applied_hot_version_from(&path).as_deref(),
            Some("0.2.0")
        );
        let _ = fs::remove_dir_all(&dir);
    }

    fn fake_info(version: &str, available: bool, github: bool) -> (UpdateInfo, String) {
        let mut info = UpdateInfo::default();
        info.is_github_source = github;
        info.latest_version = version.to_string();
        info.is_update_available = available;
        (info, format!("status {}", version))
    }

    #[test]
    fn prefer_update_lan_wins_when_github_has_no_release() {
        // Regresi 29 Nov 2026 (batch20): GitHub Ok "Belum ada rilis..."
        // menelan fallback LAN — folder LAN tidak pernah dicek selama
        // belum ada rilis GitHub. LAN 9.9.9 harus menang.
        let github = Ok(fake_info("0.2.0", false, true));
        let (info, _) = prefer_update(github, || Ok(fake_info("9.9.9", true, false)));
        assert!(info.is_update_available);
        assert_eq!(info.latest_version, "9.9.9");
        assert!(!info.is_github_source);
    }

    #[test]
    fn prefer_update_github_wins_when_it_offers_update() {
        let github = Ok(fake_info("0.3.0", true, true));
        let (info, _) = prefer_update(github, || Ok(fake_info("9.9.9", true, false)));
        assert_eq!(info.latest_version, "0.3.0");
        assert!(info.is_github_source);
    }

    #[test]
    fn prefer_update_keeps_github_status_when_lan_has_nothing() {
        let github = Ok(fake_info("0.2.0", false, true));
        let (info, status) = prefer_update(github, || Ok(fake_info("0.2.0", false, false)));
        assert!(!info.is_update_available);
        assert_eq!(status, "status 0.2.0");
        // LAN error juga tidak mengubah status GitHub.
        let github2 = Ok(fake_info("0.2.0", false, true));
        let (info2, _) = prefer_update(github2, || Err("folder tidak ada".to_string()));
        assert!(!info2.is_update_available);
    }

    #[test]
    fn prefer_update_lan_wins_when_github_unreachable() {
        let github = Err("GitHub tidak terjangkau".to_string());
        let (info, _) = prefer_update(github, || Ok(fake_info("9.9.9", true, false)));
        assert!(info.is_update_available);
        assert_eq!(info.latest_version, "9.9.9");
    }
}
