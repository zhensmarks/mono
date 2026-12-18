fn main() {
    slint_build::compile("ui/main.slint").expect("Slint compile failed");

    // Icon exe Windows (bunglon, abeng 29 Nov 2026): windres dipanggil
    // MANUAL lewat `embed_windows_icon()` — TANPA crate winres.
    // Gate cfg(windows) supaya build Linux tidak menyentuh jalur ini
    // sama sekali. Gagal di langkah mana pun = warning saja, build
    // tetap jalan tanpa icon exe.
    #[cfg(target_os = "windows")]
    {
        embed_windows_icon();
    }
}

// =====================================================================
// Icon exe Windows — pemanggilan windres manual (29 Nov 2026, ronde 2)
// =====================================================================
//
// KENAPA crate winres TIDAK dipakai lagi (bukti dari PC, bukan tebakan):
// - Ronde 1 (commit b8c4923) memakai crate winres 0.1.12 + path icon
//   absolut. Build PC TETAP gagal (`winres diag: windres ulang
//   sukses=false`, stdout/stderr KOSONG).
// - Dex membuktikan manual di PC: windres 2.47 (Scoop mingw) dengan
//   `-I'D:\#DATA ABENG\#PROJECT\mono\apps\bmachine-rs'` gagal dengan
//   `cc1.exe: fatal error: ABENG\#PROJECT\mono\apps\bmachine-rs:
//   No such file or directory` — windres Windows memecah argumen -I
//   yang mengandung SPASI saat memanggil preprocessor gcc/cc1 (jalur
//   dibangun sebagai string perintah, bukan argv). Yang memecah adalah
//   SPASI setelah `#DATA`, BUKAN karakter `#` (token `D:\#DATA`
//   lolos). Repro Linux ronde 1 lolos semua karena windres Linux
//   men-spawn preprocessor via argv — mekanisme spawn-nya beda.
// - Crate winres SELALU menambahkan `-I<CARGO_MANIFEST_DIR>` (tidak
//   bisa dimatikan lewat API) dan menulis .rc ke OUT_DIR (juga di
//   bawah path berspasi) — jadi tidak bisa dipakai apa adanya di repo
//   ini (repo tinggal di `D:\#DATA ABENG\#PROJECT\mono`).
//
// PERBAIKAN (terbukti manual di PC 29 Nov 2026, exit=0, .res 180.090
// byte): tulis .rc + salin icon ke direktori staging TANPA SPASI
// (`<TEMP>/bmachine-winres`), panggil `windres` langsung TANPA flag
// -I (semua path di .rc sudah absolut), lalu LINK resource.o LANGSUNG
// sebagai input linker (`cargo:rustc-link-arg`) — BUKAN lewat archive.
//
// RONDE 3 (29 Nov 2026): ronde 2 mengarsipkan .o jadi `libresource.a`
// di OUT_DIR + `cargo:rustc-link-lib=static=resource` (persis alur
// crate winres) — TAPI exe hasil build PC tetap TIDAK punya section
// .rsrc sama sekali (objdump Dex: resource.o ADA .rsrc 0x2c0c8 =
// 180.680 byte; libresource.a ADA 180.728 byte; exe 748.133.619 byte
// TIDAK ADA .rsrc). Penyebabnya TERBUKTI dengan eksperimen MinGW
// (windres+ar+gcc 2.41.90, icon bunglon asli): `nm resource.o` tidak
// menunjukkan SATU PUN simbol global (hanya simbol section `.rsrc`)
// — jadi GNU ld TIDAK PERNAH menarik member archive itu (archive
// member hanya ditarik bila mendefinisikan simbol yang dibutuhkan
// untuk me-resolve undefined symbol). Buktinya: link `main.c -L.
// -lresource` → exe 118.783 byte TANPA .rsrc; link `main.c
// resource.o` langsung → exe 299.537 byte DENGAN .rsrc 0x2c0c8;
// kontrol `--whole-archive -lresource` → .rsrc ADA (member archive
// memang berisi resource-nya). Jadi jalur archive tidak pernah bisa
// jalan untuk file .o hanya-resource — yang benar adalah link .o
// langsung. Sukses build script kini SELALU dicetak sebagai
// `cargo:warning=winres OK: ...` supaya kegagalan diam-diam (log
// ronde 2 bersih total tanpa satu baris winres) tidak terulang.
//
// Fungsi-fungsi di bawah ini SENGAJA tidak di-gate cfg(windows)
// (kecuali `embed_windows_icon` yang dipanggil dari main yang
// di-gate), supaya sintaksnya tetap terverifikasi oleh build Linux
// (di Linux fungsi-fungsi ini tidak pernah dipanggil); pakai
// `#[allow(dead_code)]` dengan alasan yang sama seperti `photoshop.rs`.

/// Render isi file .rc untuk windres — format sama persis seperti yang
/// ditulis crate winres 0.1.12 (`write_resource_file`): `#pragma
/// code_page(65001)`, blok `1 VERSIONINFO` (FILEVERSION/PRODUCTVERSION
/// dari versi paket; FILEOS/FILETYPE/FILESUBTYPE/FILEFLAGSMASK/
/// FILEFLAGS default winres), StringFileInfo bahasa netral 0 (blok
/// "000004b0"), lalu `1 ICON "<path icon>"`. Path icon ditulis absolut
/// dengan slash `/` (diterima API file Windows) supaya tidak ada urusan
/// escaping backslash di .rc. Fungsi murni (tidak menyentuh env/disk)
/// supaya bisa diuji unit test.
#[allow(dead_code)]
fn render_resource_rc(
    version: &str,
    major: u16,
    minor: u16,
    patch: u16,
    icon_path: &str,
) -> String {
    use std::fmt::Write as _;
    let mut s = String::new();
    let _ = writeln!(s, "#pragma code_page(65001)");
    let _ = writeln!(s, "1 VERSIONINFO");
    let _ = writeln!(s, "FILEVERSION {major}, {minor}, {patch}, 0");
    let _ = writeln!(s, "PRODUCTVERSION {major}, {minor}, {patch}, 0");
    let _ = writeln!(s, "FILEOS 0x40004");
    let _ = writeln!(s, "FILETYPE 0x1");
    let _ = writeln!(s, "FILESUBTYPE 0x0");
    let _ = writeln!(s, "FILEFLAGSMASK 0x3f");
    let _ = writeln!(s, "FILEFLAGS 0x0");
    let _ = writeln!(s, "{{");
    let _ = writeln!(s, "BLOCK \"StringFileInfo\"");
    let _ = writeln!(s, "{{");
    let _ = writeln!(s, "BLOCK \"000004b0\"");
    let _ = writeln!(s, "{{");
    let _ = writeln!(s, "VALUE \"FileVersion\", \"{version}\"");
    let _ = writeln!(s, "VALUE \"ProductVersion\", \"{version}\"");
    let _ = writeln!(s, "VALUE \"ProductName\", \"BMachine\"");
    let _ = writeln!(s, "VALUE \"FileDescription\", \"BMachine\"");
    let _ = writeln!(s, "}}");
    let _ = writeln!(s, "}}");
    let _ = writeln!(s, "BLOCK \"VarFileInfo\" {{");
    let _ = writeln!(s, "VALUE \"Translation\", 0x0, 0x04b0");
    let _ = writeln!(s, "}}");
    let _ = writeln!(s, "}}");
    let _ = writeln!(s, "1 ICON \"{icon_path}\"");
    s
}

/// Argumen windres untuk kompilasi .rc → .o. SENGAJA tanpa flag `-I`:
/// `-I<manifest>` dari crate winres adalah sumber kegagalan di PC
/// (manifest `D:\#DATA ABENG\...` berspasi → cc1.exe fatal error).
/// Semua path yang dirujuk .rc sudah absolut, jadi -I tidak dibutuhkan
/// (terbukti manual di PC 29 Nov 2026: windres tanpa -I, exit=0).
/// Format output (.o → COFF) diinfer windres dari ekstensi file,
/// sama seperti pemanggilan crate winres.
#[allow(dead_code)]
fn windres_args(rc: &std::path::Path, obj: &std::path::Path) -> Vec<String> {
    vec![
        rc.to_string_lossy().into_owned(),
        obj.to_string_lossy().into_owned(),
    ]
}

/// Direktif cargo untuk me-link resource.o LANGSUNG sebagai input
/// linker (ronde 3, 29 Nov 2026). JANGAN ganti dengan
/// `rustc-link-lib=static=resource` + archive: file .o hanya-resource
/// tidak mendefinisikan simbol apa pun, jadi GNU ld tidak pernah
/// menarik member-nya dari `libresource.a` (terbukti eksperimen MinGW:
/// link lewat `-lresource` → exe TANPA .rsrc; link .o langsung → exe
/// DENGAN .rsrc 0x2c0c8). Path .o selalu di staging tanpa spasi
/// (lihat `pick_staging_dir`), jadi aman dipakai sebagai link-arg
/// tanpa quoting. Fungsi murni supaya bisa diuji unit test.
#[allow(dead_code)]
fn resource_link_arg(obj: &std::path::Path) -> String {
    format!("cargo:rustc-link-arg={}", obj.display())
}

/// Pilih direktori staging TANPA SPASI untuk .rc + salinan icon.
/// Kandidat pertama: `<temp_dir>/bmachine-winres` (di PC abeng:
/// `C:\Users\bengs\AppData\Local\Temp\bmachine-winres` — tanpa spasi).
/// Bila TEMP mengandung spasi, coba `{SystemDrive}:\Windows\Temp\...`
/// (Windows saja). Bila tidak ada kandidat yang bisa dipakai → None
/// (build lanjut tanpa icon, warning saja — jangan gagalkan build).
#[allow(dead_code)]
fn pick_staging_dir() -> Option<std::path::PathBuf> {
    let mut candidates: Vec<std::path::PathBuf> = Vec::new();
    candidates.push(std::env::temp_dir().join("bmachine-winres"));
    #[cfg(target_os = "windows")]
    {
        if let Ok(drive) = std::env::var("SystemDrive") {
            candidates.push(std::path::PathBuf::from(format!(
                "{drive}\\Windows\\Temp\\bmachine-winres"
            )));
        }
    }
    for dir in candidates {
        // Cek spasi DULU sebelum membuat direktori — jangan sampai
        // membuat folder berspasi yang tidak terpakai.
        if dir.to_string_lossy().contains(' ') {
            continue;
        }
        if std::fs::create_dir_all(&dir).is_ok() {
            return Some(dir);
        }
    }
    None
}

/// Embed icon chameleon ke exe Windows. Dipanggil hanya dari main di
/// bawah gate cfg(windows). Gagal di langkah mana pun = warning saja,
/// build tetap jalan tanpa icon exe.
#[allow(dead_code)]
fn embed_windows_icon() {
    println!("cargo:rerun-if-changed=assets/icon/chameleon.ico");
    let manifest = std::env::var("CARGO_MANIFEST_DIR").unwrap_or_default();
    let icon_src = format!(
        "{}/assets/icon/chameleon.ico",
        manifest.replace('\\', "/")
    );
    if !std::path::Path::new(&icon_src).is_file() {
        println!("cargo:warning=winres dilewati: icon tidak ditemukan di {icon_src}");
        return;
    }
    let staging = match pick_staging_dir() {
        Some(d) => d,
        None => {
            println!(
                "cargo:warning=winres dilewati: tidak ada direktori staging tanpa spasi (TEMP mengandung spasi?) — exe icon tidak di-embed"
            );
            return;
        }
    };
    // Salin icon ke staging (path tanpa spasi) + tulis .rc di sana.
    let icon_stage = staging.join("chameleon.ico");
    if std::fs::copy(&icon_src, &icon_stage).is_err() {
        println!(
            "cargo:warning=winres gagal: tidak bisa menyalin icon ke {}",
            icon_stage.display()
        );
        return;
    }
    let (major, minor, patch) = pkg_version_parts();
    let version = std::env::var("CARGO_PKG_VERSION").unwrap_or_else(|_| "0.0.0".into());
    let icon_stage_s = icon_stage.to_string_lossy().replace('\\', "/");
    let rc_content = render_resource_rc(&version, major, minor, patch, &icon_stage_s);
    let rc = staging.join("resource.rc");
    if std::fs::write(&rc, &rc_content).is_err() {
        println!(
            "cargo:warning=winres gagal: tidak bisa menulis {}",
            rc.display()
        );
        return;
    }
    // Panggil windres LANGSUNG, tanpa -I (lihat header modul).
    let obj = staging.join("resource.o");
    let args = windres_args(&rc, &obj);
    match std::process::Command::new("windres.exe").args(&args).output() {
        Ok(o) if o.status.success() => {}
        Ok(o) => {
            println!("cargo:warning=winres gagal: windres exit gagal; exe icon tidak di-embed");
            diagnose_winres_failure(&staging, &rc, &obj, &o.stdout, &o.stderr);
            return;
        }
        Err(e) => {
            println!("cargo:warning=winres gagal: windres.exe tidak bisa dijalankan ({e}); exe icon tidak di-embed");
            return;
        }
    }
    // Link resource.o LANGSUNG sebagai input linker (ronde 3, 29 Nov
    // 2026 — lihat header modul): JANGAN lewat archive `libresource.a`
    // + `cargo:rustc-link-lib=static=resource` lagi — jalur itu
    // terbukti tidak pernah menarik member archive-nya (file .o
    // hanya-resource tidak mendefinisikan simbol). Verifikasi .o ada +
    // tidak kosong dulu, lalu emit link-arg + penanda sukses yang
    // SELALU terlihat di log build (`cargo:warning=winres OK: ...`) —
    // kegagalan diam-diam ronde 2 (log bersih tanpa satu baris winres)
    // tidak boleh terulang.
    let obj_size = std::fs::metadata(&obj).map(|m| m.len()).unwrap_or(0);
    if obj_size == 0 {
        println!(
            "cargo:warning=winres gagal: resource.o kosong/tidak ditemukan ({}) — icon tidak di-embed",
            obj.display()
        );
        return;
    }
    // SALIN resource.o ke OUT_DIR (persisten) lalu LINK DARI SANA.
    // Alasan (bukti build 10 Des 2026, bukan tebakan): linker gagal dengan
    //   ld.exe: cannot find C:\Users\...\Temp\bmachine-winres\resource.o
    // Folder TEMP Windows dibersihkan di antara run, sementara build.rs TIDAK
    // jalan ulang (input tidak berubah) → linker menunjuk file yang sudah
    // hilang dan build gagal total. OUT_DIR berada di dalam target/ sehingga
    // umurnya sama dengan artefak build, tidak dibersihkan cleaner TEMP.
    // windres TETAP dijalankan di staging tanpa spasi (syarat windres),
    // hanya objek hasilnya yang dipindah.
    let mut link_obj = obj.clone();
    if let Ok(out_dir) = std::env::var("OUT_DIR") {
        let persistent = std::path::Path::new(&out_dir).join("bmachine-resource.o");
        match std::fs::copy(&obj, &persistent) {
            Ok(_) => link_obj = persistent,
            Err(e) => println!(
                "cargo:warning=winres: gagal menyalin resource.o ke OUT_DIR ({e}) — memakai path staging (rawan hilang bila TEMP dibersihkan)"
            ),
        }
    }
    println!("{}", resource_link_arg(&link_obj));
    println!(
        "cargo:warning=winres OK: resource.o {obj_size} byte di-link langsung ({}) — verifikasi exe dengan objdump -h, harus ada section .rsrc",
        link_obj.display()
    );
}

/// Versi paket (major, minor, patch) dari env cargo untuk build script.
#[allow(dead_code)]
fn pkg_version_parts() -> (u16, u16, u16) {
    let num = |key: &str| {
        std::env::var(key)
            .ok()
            .and_then(|v| v.parse().ok())
            .unwrap_or(0)
    };
    (
        num("CARGO_PKG_VERSION_MAJOR"),
        num("CARGO_PKG_VERSION_MINOR"),
        num("CARGO_PKG_VERSION_PATCH"),
    )
}

/// Diagnosa kegagalan windres (29 Nov 2026, ronde 2): mencetak staging
/// dir + isi .rc + versi windres/gcc + stdout/stderr dari pemanggilan
/// windres yang gagal, lalu menjalankan ulang windres dengan argumen
/// yang sama (TANPA -I, seperti alur baru) + mencetak perintah
/// reproduksi manual (path di-quote). Dipanggil hanya saat windres
/// manual gagal. Sengaja TIDAK di-gate cfg(windows), supaya sintaksnya
/// tetap terverifikasi oleh build Linux (di Linux fungsi ini tidak
/// pernah dipanggil).
#[allow(dead_code)]
fn diagnose_winres_failure(
    staging: &std::path::Path,
    rc: &std::path::Path,
    obj: &std::path::Path,
    stdout: &[u8],
    stderr: &[u8],
) {
    let manifest = std::env::var("CARGO_MANIFEST_DIR").unwrap_or_default();
    println!("cargo:warning=winres diag: manifest={manifest}");
    println!(
        "cargo:warning=winres diag: staging={} ada={}",
        staging.display(),
        staging.is_dir()
    );
    println!(
        "cargo:warning=winres diag: rc={} ada={}",
        rc.display(),
        rc.is_file()
    );
    if let Ok(content) = std::fs::read_to_string(rc) {
        println!("cargo:warning=winres diag: isi resource.rc:\n{content}");
    }
    // windres + preprocessor yang dibutuhkannya (default windres:
    // `gcc -E -xc-header -DRC_INVOKED`; tanpa gcc, windres gagal
    // "preprocessing failed").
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
    println!(
        "cargo:warning=winres diag: windres stdout:\n{}",
        String::from_utf8_lossy(stdout)
    );
    println!(
        "cargo:warning=winres diag: windres stderr:\n{}",
        String::from_utf8_lossy(stderr)
    );
    // Jalankan ulang windres dengan argumen yang sama + output ditangkap.
    let args = windres_args(rc, obj);
    match std::process::Command::new("windres.exe")
        .args(&args)
        .output()
    {
        Ok(o) => {
            println!(
                "cargo:warning=winres diag: windres ulang sukses={}",
                o.status.success()
            );
            println!(
                "cargo:warning=winres diag: windres ulang stdout:\n{}",
                String::from_utf8_lossy(&o.stdout)
            );
            println!(
                "cargo:warning=winres diag: windres ulang stderr:\n{}",
                String::from_utf8_lossy(&o.stderr)
            );
        }
        Err(e) => println!("cargo:warning=winres diag: windres ulang gagal dijalankan: {e}"),
    }
    println!(
        "cargo:warning=winres diag: reproduksi manual: windres.exe \"{}\" \"{}\"",
        rc.display(),
        obj.display()
    );
}
