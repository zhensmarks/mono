//! Tes guard aturan isi installer (abeng, 29 Nov 10:00): yang ikut HANYA
//! exe + skrip Python inti; Action JSX / radial menu / scripts.json TIDAK
//! PERNAH ikut di-overwrite installer maupun updater.
//!
//! Tes ini membaca file installer + skrip release apa adanya (bukan
//! hasil build), jadi gagal bila seseorang menambahkan file terlarang
//! ke daftar staging.

use std::fs;
use std::path::PathBuf;

fn app_dir() -> PathBuf {
    PathBuf::from(env!("CARGO_MANIFEST_DIR"))
}

fn read(rel: &str) -> String {
    let p = app_dir().join(rel);
    fs::read_to_string(&p).unwrap_or_else(|_| panic!("file tidak ketemu: {}", p.display()))
}

/// Baris kode saja (tanpa komentar `;` NSIS / `#` PowerShell-YAML) —
///
/// asersi "tidak boleh ada" tidak boleh gagal hanya karena kata itu
/// disebut di komentar penjelasan.
fn code_lines(text: &str) -> String {
    text.lines()
        .filter(|l| {
            let t = l.trim_start();
            !t.starts_with(';') && !t.starts_with('#')
        })
        .collect::<Vec<_>>()
        .join("\n")
}

#[test]
fn nsi_never_touches_action_jsx_or_user_data() {
    let nsi = read("installer/BMachine.nsi");
    let code = code_lines(&nsi);
    // Installer hanya menulis staging/ (File /r "staging\*.*") — tidak ada
    // perintah File/Copy untuk Action JSX, scripts.json, atau %APPDATA%.
    // (Teks sambutan boleh menyebut "Action JSX" ke user — yang dilarang
    // adalah path file Scripts/Action di perintah.)
    assert!(
        !code.contains("Scripts\\Action") && !code.contains("Scripts/Action"),
        "BMachine.nsi tidak boleh menyebut path Scripts\\Action di perintah"
    );
    assert!(
        !code.contains("scripts.json"),
        "BMachine.nsi tidak boleh menyentuh scripts.json (diatur Script Manager)"
    );
    assert!(
        !code.contains("%APPDATA%") && !code.contains("$APPDATA"),
        "BMachine.nsi tidak boleh menyentuh %APPDATA% (database user)"
    );
    assert!(
        !code.contains(".jsx"),
        "BMachine.nsi tidak boleh membawa file .jsx"
    );
    // Yang wajib ada: exe publik + icon bunglon + daftar file terpasang.
    assert!(nsi.contains("BMachine.exe"), "installer harus memasang BMachine.exe");
    assert!(
        nsi.contains("installed-files.txt"),
        "installer harus menulis installed-files.txt untuk uninstaller"
    );
    assert!(
        nsi.contains("chameleon.ico"),
        "installer harus memakai icon bunglon"
    );
    // Uninstall hanya menghapus file terdaftar, bukan RMDir /r.
    assert!(
        !code.contains("RMDir /r"),
        "uninstaller tidak boleh RMDir /r (bisa menghapus file user)"
    );
    // Nama publik BMachine, bukan bmachine-rs (di baris kode; komentar
    // boleh menyebut path internal apps/bmachine-rs/...).
    assert!(nsi.contains("BMachine"));
    assert!(
        !code.contains("bmachine-rs"),
        "nama publik rilis harus BMachine, bukan bmachine-rs"
    );
}

#[test]
fn build_release_script_stages_only_core_python() {
    let ps = read("installer/build-release.ps1");
    let code = code_lines(&ps);
    // Staging: exe (dinamai ulang BMachine.exe) + batch_wrapper + Master.
    assert!(ps.contains("BMachine.exe"), "staging harus menamai exe BMachine.exe");
    assert!(
        ps.contains("batch_wrapper.py"),
        "staging harus membawa batch_wrapper.py"
    );
    assert!(
        ps.contains("Scripts\\Master"),
        "staging harus membawa Scripts\\Master"
    );
    // Pengecualian yang benar: file tes + __pycache__ tidak ikut.
    assert!(ps.contains("_test_*"), "skrip harus mengecualikan _test_* dari Master");
    // Tidak ada penyalinan Action / scripts.json / database.
    assert!(
        !code.contains("Scripts\\Action"),
        "build-release.ps1 tidak boleh men-stage Scripts\\Action"
    );
    assert!(
        !code.contains("scripts.json"),
        "build-release.ps1 tidak boleh men-stage scripts.json"
    );
    // Versi dari Cargo.toml + gagal bila tidak cocok.
    assert!(ps.contains("Cargo.toml"), "versi harus dibaca dari Cargo.toml");
    assert!(
        ps.contains("tidak cocok"),
        "versi tidak cocok harus menggagalkan build"
    );
    // Manifest LAN: komponen Aplikasi + Master saja.
    assert!(ps.contains("Aplikasi"));
    assert!(ps.contains("Master"));
}

#[test]
fn release_workflow_uses_bmachine_v_tag_and_bmachine_name() {
    let wf = read("../../.github/workflows/release-bmachine.yml");
    // Trigger tag bmachine-v* (bukan bmachine-rs-v*).
    assert!(wf.contains("bmachine-v*"), "trigger harus bmachine-v*");
    assert!(
        !wf.contains("bmachine-rs-v"),
        "pola tag lama bmachine-rs-v* tidak boleh muncul"
    );
    // Aset rilis bernama BMachine.
    assert!(wf.contains("BMachine-Setup-"), "aset installer harus BMachine-Setup-*");
    assert!(wf.contains("BMachine-Portable-"), "aset portable harus BMachine-Portable-*");
    assert!(wf.contains("BMachine v"), "judul rilis harus 'BMachine vX.Y.Z'");
    // Cek versi tag vs Cargo.toml ada di workflow.
    assert!(wf.contains("Cargo.toml"), "workflow harus memvalidasi versi Cargo.toml");
    // Job Windows + NSIS.
    assert!(wf.contains("windows-latest"), "job rilis harus windows-latest");
    assert!(wf.contains("nsis"), "job harus install NSIS");
    assert!(wf.contains("build-release.ps1"), "job harus memakai build-release.ps1");
}
