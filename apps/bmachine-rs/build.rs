fn main() {
    slint_build::compile("ui/main.slint").expect("Slint compile failed");

    // Icon exe Windows (bunglon, abeng 29 Nov 2026): winres meng-embed
    // assets/icon/chameleon.ico ke exe hasil build Windows. Gate
    // cfg(windows) supaya build Linux tidak menyentuh winres sama
    // sekali (crate-nya pun hanya build-dep target Windows di
    // Cargo.toml). compile() gagal (mis. windres/rc.exe tidak ada di
    // PC) = warning saja, build tetap jalan tanpa icon exe.
    #[cfg(target_os = "windows")]
    {
        let mut res = winres::WindowsResource::new();
        res.set_icon("assets/icon/chameleon.ico");
        res.set("FileDescription", "BMachine");
        res.set("ProductName", "BMachine");
        if let Err(e) = res.compile() {
            println!("cargo:warning=winres gagal ({e}); exe icon tidak di-embed");
        }
    }
}
