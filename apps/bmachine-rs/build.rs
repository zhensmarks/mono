fn main() {
    slint_build::compile("ui/main.slint").expect("Slint compile failed");

    // Icon exe Windows (bunglon, abeng 29 Nov 2026): winres meng-embed
    // assets/icon/chameleon.ico ke exe hasil build Windows. Gate
    // cfg(windows) supaya build Linux tidak menyentuh winres sama
    // sekali (crate-nya pun hanya build-dep target Windows di
    // Cargo.toml). compile() gagal = warning saja, build tetap jalan
    // tanpa icon exe.
    //
    // PENTING — kenapa path icon harus ABSOLUT (bukan relatif, 29 Nov
    // 2026, setelah build PC gagal "Could not compile resource file"):
    // crate winres 0.1.12 menulis .rc ke OUT_DIR dengan path icon
    // apa adanya (`1 ICON "assets/icon/chameleon.ico"`) lalu
    // menjalankan windres dengan `-I<CARGO_MANIFEST_DIR>` dan cwd =
    // toolkit_path (di Windows-GNU: `\`, bukan crate root) — jadi
    // path relatif HANYA ketemu lewat pencarian -I windres (terbukti:
    // windres tanpa -I gagal "can't open icon file"). Path absolut
    // menghilangkan ketergantungan itu sepenuhnya (windres membuka
    // file langsung). Dipakai slash `/` (diterima API file Windows)
    // supaya tidak ada urusan escaping backslash di .rc.
    #[cfg(target_os = "windows")]
    {
        let manifest =
            std::env::var("CARGO_MANIFEST_DIR").unwrap_or_else(|_| ".".to_string());
        let icon_abs = format!(
            "{}/assets/icon/chameleon.ico",
            manifest.replace('\\', "/")
        );
        if !std::path::Path::new(&icon_abs).is_file() {
            println!("cargo:warning=winres dilewati: icon tidak ditemukan di {icon_abs}");
        } else {
            let mut res = winres::WindowsResource::new();
            res.set_icon(&icon_abs);
            res.set("FileDescription", "BMachine");
            res.set("ProductName", "BMachine");
            match res.compile() {
                Ok(()) => {
                    // Sanity: compile() OK harus menghasilkan libresource.a.
                    let out_dir = std::env::var("OUT_DIR").unwrap_or_default();
                    let lib = format!("{out_dir}/libresource.a");
                    if !std::path::Path::new(&lib).is_file() {
                        println!(
                            "cargo:warning=winres: compile() OK tapi {lib} tidak ditemukan — icon mungkin tetap tidak ke-embed"
                        );
                    }
                }
                Err(e) => {
                    println!("cargo:warning=winres gagal ({e}); exe icon tidak di-embed");
                    diagnose_winres_failure(&icon_abs);
                }
            }
        }
    }
}

/// Diagnosa kegagalan windres (29 Nov 2026): crate winres menelan
/// stderr windres (compile_with_toolkit_gnu memakai `.status()`,
/// bukan `.output()`), sehingga build PC hanya menampilkan pesan
/// generik "Could not compile resource file" tanpa penyebab.
/// Fungsi ini — dipanggil hanya saat compile() gagal — menjalankan
/// ulang windres dengan argumen yang sama + menangkap output, lalu
/// mencetak semua yang dibutuhkan untuk reproduksi manual.
/// Sengaja TIDAK memakai crate winres (hanya std::process) dan TIDAK
/// di-gate cfg(windows), supaya sintaksnya tetap terverifikasi oleh
/// build Linux (di Linux fungsi ini tidak pernah dipanggil).
#[allow(dead_code)]
fn diagnose_winres_failure(icon_abs: &str) {
    let manifest = std::env::var("CARGO_MANIFEST_DIR").unwrap_or_default();
    let out_dir = std::env::var("OUT_DIR").unwrap_or_default();
    let rc = format!("{out_dir}/resource.rc");
    println!("cargo:warning=winres diag: manifest={manifest}");
    println!(
        "cargo:warning=winres diag: icon={icon_abs} ada={}",
        std::path::Path::new(icon_abs).is_file()
    );
    println!(
        "cargo:warning=winres diag: rc={rc} ada={}",
        std::path::Path::new(&rc).is_file()
    );
    if let Ok(content) = std::fs::read_to_string(&rc) {
        println!("cargo:warning=winres diag: isi resource.rc:\n{content}");
    }
    // windres + preprocessor yang dibutuhkannya (default windres:
    // `gcc -E -xc-header -DRC_INVOKED`; tanpa gcc, windres gagal
    // "preprocessing failed" — dan crate hanya melaporkan pesan generik).
    for prog in ["windres.exe", "gcc.exe"] {
        match std::process::Command::new(prog).arg("--version").output() {
            Ok(o) => println!(
                "cargo:warning=winres diag: {prog} --version -> {}",
                String::from_utf8_lossy(&o.stdout)
                    .lines()
                    .next()
                    .unwrap_or("(tanpa output)")
            ),
            Err(e) => println!("cargo:warning=winres diag: {prog} tidak bisa dijalankan: {e}"),
        }
    }
    // Jalankan ulang windres dengan output ditangkap (argumen sama
    // seperti yang dipakai crate: -I<manifest>, cwd = toolkit path).
    let diag_o = format!("{out_dir}/resource-diag.o");
    match std::process::Command::new("windres.exe")
        .current_dir("\\")
        .arg(format!("-I{manifest}"))
        .arg(&rc)
        .arg(&diag_o)
        .output()
    {
        Ok(o) => {
            println!(
                "cargo:warning=winres diag: windres ulang sukses={}",
                o.status.success()
            );
            println!(
                "cargo:warning=winres diag: windres stdout:\n{}",
                String::from_utf8_lossy(&o.stdout)
            );
            println!(
                "cargo:warning=winres diag: windres stderr:\n{}",
                String::from_utf8_lossy(&o.stderr)
            );
        }
        Err(e) => println!("cargo:warning=winres diag: windres ulang gagal dijalankan: {e}"),
    }
    println!("cargo:warning=winres diag: reproduksi manual: windres.exe -I{manifest} {rc} {diag_o}");
}
