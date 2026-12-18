//! Fix PS Warning — tombol petir di baris "Photoshop Path" (Settings → PATHS).
//!
//! Port C# `WindowsPlatformService.SilencePhotoshopWarnings`
//! (`PathSettingsViewModel.FixPhotoshopWarning`, tombol `IconBolt` class "Warn"
//! di `PathSettingsView.axaml` ~44–53, abeng 29 Nov 18:58 "yah bolehhh").
//!
//! Photoshop menampilkan dialog peringatan keamanan setiap kali BMachine
//! menjalankan script JSX (save, replace, dll.). Tombol ini mematikan
//! peringatan itu dengan menulis `WarnRunningScripts 0` ke `PSUserConfig.txt`
//! di tiap folder settings Photoshop
//! (`%APPDATA%\Adobe\Adobe Photoshop * Settings` — di layout asli folder ini
//! BERSARANG satu level lebih dalam: `Adobe\Adobe Photoshop 2020\Adobe
//! Photoshop 2020 Settings`; lihat `find_photoshop_settings_folders`);
//! Photoshop perlu direstart sekali supaya berlaku.
//!
//! Pesan hasil di Windows SAMA PERSIS seperti C# (bahasa Inggris).
//! Di Linux/macOS fitur ini tidak bermakna — klik tombol menampilkan toast
//! jujur bahwa fitur hanya jalan di Windows, dan tidak ada file yang ditulis.

// Di Linux/macOS, logika tulis-file di bawah hanya dipakai dari tes unit +
// cabang Windows `fix_ps_warning` — dead_code di build non-test Linux
// sengaja diizinkan (pola yang sama seperti `PickResult` di platform.rs).
#![allow(dead_code)]

use std::fs;
use std::path::{Path, PathBuf};

/// Baris yang ditulis ke `PSUserConfig.txt` (cermin C# `WriteWarnRunningScripts`).
pub const WARN_ENTRY: &str = "WarnRunningScripts 0";
/// Kunci yang dicari di tiap baris (C# membandingkan `TrimStart` + case-insensitive).
const WARN_KEY: &str = "WarnRunningScripts";

/// Pemisah baris saat menulis — C# `File.WriteAllLines` memakai
/// `Environment.NewLine` (CRLF di Windows).
#[cfg(target_os = "windows")]
const LINE_SEP: &str = "\r\n";
#[cfg(not(target_os = "windows"))]
const LINE_SEP: &str = "\n";

/// Tulis `WarnRunningScripts 0` ke satu file `PSUserConfig.txt`
/// (cermin C# `WriteWarnRunningScripts`):
/// - file sudah ada + baris kuncinya ada → ganti nilai baris itu, baris lain utuh;
/// - file sudah ada + baris kuncinya belum ada → tambahkan di akhir;
/// - file belum ada → buat baru berisi baris itu saja.
pub fn write_warn_running_scripts(config_file: &Path) -> std::io::Result<()> {
    if config_file.exists() {
        // C# `File.ReadAllLines` juga memakai replacement fallback untuk
        // byte yang bukan UTF-8 valid — `from_utf8_lossy` perilakunya sama.
        let content = fs::read(config_file)?;
        let text = String::from_utf8_lossy(&content);
        let mut lines: Vec<String> = text.lines().map(|l| l.to_string()).collect();
        let idx = lines.iter().position(|l| {
            l.trim_start()
                .to_ascii_lowercase()
                .starts_with(&WARN_KEY.to_ascii_lowercase())
        });
        match idx {
            Some(i) => lines[i] = WARN_ENTRY.to_string(),
            None => lines.push(WARN_ENTRY.to_string()),
        }
        let mut out = lines.join(LINE_SEP);
        out.push_str(LINE_SEP);
        fs::write(config_file, out)
    } else {
        let mut out = WARN_ENTRY.to_string();
        out.push_str(LINE_SEP);
        fs::write(config_file, out)
    }
}

/// Nama folder settings Photoshop: diawali `Adobe Photoshop ` dan diakhiri
/// ` Settings` (cermin pola C# `"Adobe Photoshop * Settings"` — `*` boleh
/// kosong). Contoh cocok: "Adobe Photoshop 2024 Settings".
/// Tidak cocok: "Adobe Photoshop Settings" (tanpa tahun),
/// "Adobe Bridge 2024 Settings".
fn is_settings_folder_name(name: &str) -> bool {
    let Some(rest) = name.strip_prefix("Adobe Photoshop ") else {
        return false;
    };
    rest.strip_suffix(" Settings").is_some()
}

/// Cari folder `Adobe Photoshop * Settings` di bawah `adobe_dir`.
///
/// DIVERGENSI SENGAJA DARI C# — C# hanya mencari langsung di bawah folder
/// Adobe (`Directory.GetDirectories(adobeDir, "Adobe Photoshop * Settings",
/// TopDirectoryOnly)`), padahal layout Photoshop asli BERSARANG:
/// `%APPDATA%\Adobe\Adobe Photoshop 2020\Adobe Photoshop 2020 Settings`
/// (terbukti di PC abeng 29 Nov 2026: top-level `%APPDATA%\Adobe` tidak
/// punya satu pun folder Settings, Settings 2020 + 2021 ada satu level
/// lebih dalam). Akibatnya tombol petir C# — dan port yang menirunya —
/// selalu gagal dengan "Photoshop settings folder not found".
///
/// Karena itu port ini mencari di DUA level:
/// 1. langsung di bawah `adobe_dir` (layout flat — fallback, tetap jalan);
/// 2. satu level lebih dalam, di tiap folder `Adobe Photoshop *`
///    (layout bersarang yang asli).
/// Hasil di-sort + dedup. Hanya folder, bukan file.
pub fn find_photoshop_settings_folders(adobe_dir: &Path) -> Vec<PathBuf> {
    let mut out = Vec::new();
    let Ok(entries) = fs::read_dir(adobe_dir) else {
        return out;
    };
    for entry in entries.flatten() {
        let Ok(ft) = entry.file_type() else {
            continue;
        };
        if !ft.is_dir() {
            continue;
        }
        let name = entry.file_name().to_string_lossy().into_owned();
        if is_settings_folder_name(&name) {
            out.push(entry.path());
            continue;
        }
        // Layout bersarang: "Adobe Photoshop 2020" berisi
        // "Adobe Photoshop 2020 Settings" — hanya cari di dalam folder
        // yang namanya diawali "Adobe Photoshop ", bukan di folder lain.
        if !name.starts_with("Adobe Photoshop ") {
            continue;
        }
        let Ok(nested) = fs::read_dir(entry.path()) else {
            continue;
        };
        for nested_entry in nested.flatten() {
            let Ok(nft) = nested_entry.file_type() else {
                continue;
            };
            if !nft.is_dir() {
                continue;
            }
            let nested_name = nested_entry.file_name().to_string_lossy().into_owned();
            if is_settings_folder_name(&nested_name) {
                out.push(nested_entry.path());
            }
        }
    }
    out.sort();
    out.dedup();
    out
}

/// Cermin C# `SilencePhotoshopWarnings` — pesan hasil sama persis seperti C#.
/// `appdata` = folder `%APPDATA%` (Windows); dipisah sebagai parameter supaya
/// bisa dites unit dengan folder temp di Linux.
pub fn silence_photoshop_warnings(appdata: &Path) -> String {
    let adobe_dir = appdata.join("Adobe");
    if !adobe_dir.is_dir() {
        return "Adobe folder not found. Is Photoshop installed?".to_string();
    }
    let ps_folders = find_photoshop_settings_folders(&adobe_dir);
    if ps_folders.is_empty() {
        return "Photoshop settings folder not found. Open Photoshop once first.".to_string();
    }
    let mut updated = 0;
    for folder in &ps_folders {
        let config = folder.join("PSUserConfig.txt");
        if let Err(e) = write_warn_running_scripts(&config) {
            return format!("Error: {}", e);
        }
        updated += 1;
    }
    format!(
        "Done! Updated {} settings folder(s). Restart Photoshop to apply.",
        updated
    )
}

/// Entry point untuk handler tombol petir.
/// - Windows: baca `%APPDATA%` lalu jalankan logika C# di atas.
/// - Linux/macOS: jujur — fitur hanya tersedia di Windows, tidak menulis apa pun.
pub fn fix_ps_warning() -> String {
    #[cfg(target_os = "windows")]
    {
        match std::env::var("APPDATA") {
            Ok(appdata) if !appdata.trim().is_empty() => {
                silence_photoshop_warnings(Path::new(&appdata))
            }
            _ => "Error: APPDATA tidak ditemukan.".to_string(),
        }
    }
    #[cfg(not(target_os = "windows"))]
    {
        "Fix PS Warning hanya tersedia di Windows.".to_string()
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use std::sync::atomic::{AtomicUsize, Ordering};

    static COUNTER: AtomicUsize = AtomicUsize::new(0);

    /// Folder temp unik per tes (tanpa crate `tempfile` — build offline).
    fn fresh_dir(tag: &str) -> PathBuf {
        let n = COUNTER.fetch_add(1, Ordering::SeqCst);
        let dir = std::env::temp_dir().join(format!(
            "bmachine-ps-test-{}-{}-{}",
            std::process::id(),
            tag,
            n
        ));
        let _ = fs::remove_dir_all(&dir);
        fs::create_dir_all(&dir).unwrap();
        dir
    }

    fn cleanup(dir: &Path) {
        let _ = fs::remove_dir_all(dir);
    }

    /// Isi file yang diharapkan: baris digabung dengan `LINE_SEP`
    /// (CRLF di Windows, LF di POSIX — cermin `File.WriteAllLines`).
    fn expect_lines(lines: &[&str]) -> String {
        let mut s = lines.join(LINE_SEP);
        s.push_str(LINE_SEP);
        s
    }

    #[test]
    fn write_creates_new_file_with_entry() {
        let dir = fresh_dir("new");
        let file = dir.join("PSUserConfig.txt");
        write_warn_running_scripts(&file).unwrap();
        assert_eq!(
            fs::read_to_string(&file).unwrap(),
            expect_lines(&["WarnRunningScripts 0"])
        );
        cleanup(&dir);
    }

    #[test]
    fn write_replaces_existing_value_keeps_other_lines() {
        let dir = fresh_dir("replace");
        let file = dir.join("PSUserConfig.txt");
        fs::write(
            &file,
            "SomeOtherSetting 1\nWarnRunningScripts 1\nAnotherLine x\n",
        )
        .unwrap();
        write_warn_running_scripts(&file).unwrap();
        assert_eq!(
            fs::read_to_string(&file).unwrap(),
            expect_lines(&[
                "SomeOtherSetting 1",
                "WarnRunningScripts 0",
                "AnotherLine x"
            ])
        );
        cleanup(&dir);
    }

    #[test]
    fn write_appends_when_key_absent() {
        let dir = fresh_dir("append");
        let file = dir.join("PSUserConfig.txt");
        fs::write(&file, "SomeOtherSetting 1\n").unwrap();
        write_warn_running_scripts(&file).unwrap();
        assert_eq!(
            fs::read_to_string(&file).unwrap(),
            expect_lines(&["SomeOtherSetting 1", "WarnRunningScripts 0"])
        );
        cleanup(&dir);
    }

    #[test]
    fn write_matches_case_insensitive_and_leading_spaces() {
        let dir = fresh_dir("case");
        let file = dir.join("PSUserConfig.txt");
        fs::write(&file, "  warnrunningscripts 1\n").unwrap();
        write_warn_running_scripts(&file).unwrap();
        assert_eq!(
            fs::read_to_string(&file).unwrap(),
            expect_lines(&["WarnRunningScripts 0"])
        );
        cleanup(&dir);
    }

    #[test]
    fn silence_no_adobe_dir() {
        let dir = fresh_dir("noadobe");
        assert_eq!(
            silence_photoshop_warnings(&dir),
            "Adobe folder not found. Is Photoshop installed?"
        );
        cleanup(&dir);
    }

    #[test]
    fn silence_no_ps_settings_folders() {
        let dir = fresh_dir("nofolders");
        fs::create_dir_all(dir.join("Adobe")).unwrap();
        assert_eq!(
            silence_photoshop_warnings(&dir),
            "Photoshop settings folder not found. Open Photoshop once first."
        );
        cleanup(&dir);
    }

    #[test]
    fn silence_updates_matching_folders_only() {
        let dir = fresh_dir("two");
        let adobe = dir.join("Adobe");
        // Dua folder settings yang cocok + dua yang tidak cocok.
        let ps2024 = adobe.join("Adobe Photoshop 2024 Settings");
        let ps2025 = adobe.join("Adobe Photoshop 2025 Settings");
        let no_year = adobe.join("Adobe Photoshop Settings");
        let bridge = adobe.join("Adobe Bridge 2024 Settings");
        for d in [&ps2024, &ps2025, &no_year, &bridge] {
            fs::create_dir_all(d).unwrap();
        }
        // 2024 sudah punya baris lama; 2025 belum punya file sama sekali.
        fs::write(ps2024.join("PSUserConfig.txt"), "WarnRunningScripts 1\n").unwrap();
        let msg = silence_photoshop_warnings(&dir);
        assert_eq!(
            msg,
            "Done! Updated 2 settings folder(s). Restart Photoshop to apply."
        );
        assert_eq!(
            fs::read_to_string(ps2024.join("PSUserConfig.txt")).unwrap(),
            expect_lines(&["WarnRunningScripts 0"])
        );
        assert_eq!(
            fs::read_to_string(ps2025.join("PSUserConfig.txt")).unwrap(),
            expect_lines(&["WarnRunningScripts 0"])
        );
        assert!(!no_year.join("PSUserConfig.txt").exists());
        assert!(!bridge.join("PSUserConfig.txt").exists());
        cleanup(&dir);
    }

    #[test]
    fn silence_error_when_config_unwritable() {
        let dir = fresh_dir("err");
        let ps = dir
            .join("Adobe")
            .join("Adobe Photoshop 2024 Settings");
        fs::create_dir_all(&ps).unwrap();
        // PSUserConfig.txt berupa folder → tulis gagal → "Error: ...".
        fs::create_dir_all(ps.join("PSUserConfig.txt")).unwrap();
        let msg = silence_photoshop_warnings(&dir);
        assert!(msg.starts_with("Error: "), "pesan: {}", msg);
        cleanup(&dir);
    }

    #[test]
    fn silence_nested_layout_like_real_pc() {
        // Tiruan persis fixture di APPDATA tes PC (Dex, 29 Nov 2026):
        // layout BERSARANG — Settings 2020 berisi PSUserConfig.txt lama,
        // Settings 2021 kosong (belum ada file).
        let dir = fresh_dir("nested");
        let adobe = dir.join("Adobe");
        let ps2020 = adobe
            .join("Adobe Photoshop 2020")
            .join("Adobe Photoshop 2020 Settings");
        let ps2021 = adobe
            .join("Adobe Photoshop 2021")
            .join("Adobe Photoshop 2021 Settings");
        for d in [&ps2020, &ps2021] {
            fs::create_dir_all(d).unwrap();
        }
        fs::write(
            ps2020.join("PSUserConfig.txt"),
            "WarnRunningScripts 1\nSomeOtherSetting 5\n",
        )
        .unwrap();
        let msg = silence_photoshop_warnings(&dir);
        assert_eq!(
            msg,
            "Done! Updated 2 settings folder(s). Restart Photoshop to apply."
        );
        // Baris lama diganti, baris lain utuh.
        assert_eq!(
            fs::read_to_string(ps2020.join("PSUserConfig.txt")).unwrap(),
            expect_lines(&["WarnRunningScripts 0", "SomeOtherSetting 5"])
        );
        // Folder kosong tetap dihitung + file dibuat.
        assert_eq!(
            fs::read_to_string(ps2021.join("PSUserConfig.txt")).unwrap(),
            expect_lines(&["WarnRunningScripts 0"])
        );
        cleanup(&dir);
    }

    #[test]
    fn find_mixed_flat_nested_sorted_and_unique() {
        let dir = fresh_dir("mixed");
        let adobe = dir.join("Adobe");
        // Flat (level 0) + bersarang (level 1) untuk versi yang sama +
        // bersarang untuk versi lain + yang tidak cocok di kedua level.
        let flat = adobe.join("Adobe Photoshop 2020 Settings");
        let nested2020 = adobe
            .join("Adobe Photoshop 2020")
            .join("Adobe Photoshop 2020 Settings");
        let nested2022 = adobe
            .join("Adobe Photoshop 2022")
            .join("Adobe Photoshop 2022 Settings");
        let bad_nested = adobe
            .join("Adobe Photoshop 2023")
            .join("Adobe Bridge 2023 Settings");
        let bad_parent = adobe
            .join("Other Folder")
            .join("Adobe Photoshop 2024 Settings");
        for d in [&flat, &nested2020, &nested2022, &bad_nested, &bad_parent] {
            fs::create_dir_all(d).unwrap();
        }
        // File biasa bernama Settings — bukan folder, harus diabaikan.
        fs::write(adobe.join("Adobe Photoshop 2021 Settings"), "bukan folder").unwrap();
        let found = find_photoshop_settings_folders(&adobe);
        // Ketiga folder yang cocok, terurut (urut PathBuf per komponen —
        // "Adobe Photoshop 2020" < "Adobe Photoshop 2020 Settings"),
        // tanpa duplikat; yang tidak cocok (Bridge, parent bukan
        // "Adobe Photoshop *", file) tidak ada.
        assert_eq!(found, vec![nested2020, flat, nested2022]);
        cleanup(&dir);
    }

    #[test]
    #[cfg(not(target_os = "windows"))]
    fn fix_ps_warning_is_windows_only_off_windows() {
        // Di Linux/macOS: jujur, tidak menulis apa pun.
        assert_eq!(
            fix_ps_warning(),
            "Fix PS Warning hanya tersedia di Windows."
        );
    }
}
