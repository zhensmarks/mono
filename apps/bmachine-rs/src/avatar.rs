//! Gambar profil kustom (abeng, 29 Nov 2026, 09:36).
//!
//! Model mengikuti C# (`SettingsViewModel.cs`, `User.Avatar`):
//! `"default"` | `"preset:<nama-file>"` | `"custom:<path>"`.
//! Port ini hanya memakai `custom:` — file gambar DIPILIH user lewat
//! file picker lalu DISALIN ke folder data aplikasi (`<APPDATA>/BMachine`,
//! satu folder dengan `BMachine.db`) supaya avatar tetap tampil walau
//! file aslinya dipindah/dihapus. C# sendiri hanya menyimpan referensi
//! path (`custom:path` tanpa salin); penyalinan ini penyimpangan sadar
//! dari C# sesuai instruksi abeng ("file gambar DISALIN ke folder data
//! aplikasi").
//!
//! Format nilai `custom:` tetap sama seperti C# (`custom:<path absolut>`)
//! sehingga DB tetap bisa dibaca C# (path salinan ada di folder data
//! yang sama dengan yang dipakai C#).
//!
//! Decode memakai crate `image` (fitur `png` + `jpeg`, pola yang sama
//! dengan `petdex::decode_sheet`) lalu dibungkus jadi `slint::Image`
//! lewat `from_rgba8`. Gambar besar TIDAK di-downscale saat salin
//! (disalin apa adanya; Slint me-scale saat render) — dilaporkan jujur
//! di PERUBAHAN.md.

use std::fs;
use std::path::{Path, PathBuf};

/// Nilai DB `User.Avatar` yang sudah diparse.
#[derive(Debug, Clone, PartialEq, Eq)]
pub enum AvatarValue {
    /// Tanpa gambar kustom — ikon generik / huruf pertama nama.
    Default,
    /// Gambar kustom di path absolut (salinan di folder data aplikasi).
    Custom(PathBuf),
    /// Avatar preset bawaan C# (`Assets/Avatars/<file>`) — port ini
    /// tidak menyediakan preset, jadi diperlakukan sebagai Default.
    Preset(String),
}

/// Parse nilai mentah DB `User.Avatar` (sudah dikupas kutip JSON oleh
/// `DatabaseService::get`).
pub fn parse_avatar_value(value: &str) -> AvatarValue {
    let v = value.trim();
    if v.is_empty() || v == "default" {
        AvatarValue::Default
    } else if let Some(rest) = v.strip_prefix("custom:") {
        let p = rest.trim();
        if p.is_empty() {
            AvatarValue::Default
        } else {
            AvatarValue::Custom(PathBuf::from(p))
        }
    } else if let Some(rest) = v.strip_prefix("preset:") {
        AvatarValue::Preset(rest.trim().to_string())
    } else {
        // Nilai lama / tidak dikenal — aman: anggap default.
        AvatarValue::Default
    }
}

/// Ekstensi gambar yang didukung (lowercase). Hanya JPG/JPEG/PNG —
/// format lain ditolak sebelum decode supaya pesan toast-nya jelas.
pub fn avatar_ext(path: &Path) -> Option<&'static str> {
    let ext = path.extension()?.to_str()?.to_ascii_lowercase();
    match ext.as_str() {
        "jpg" | "jpeg" => Some("jpg"),
        "png" => Some("png"),
        _ => None,
    }
}

/// Path salinan avatar di folder data aplikasi: `avatar.<ext>`.
pub fn avatar_copy_path(app_dir: &Path, ext: &str) -> PathBuf {
    app_dir.join(format!("avatar.{ext}"))
}

/// Hapus semua salinan avatar lama (semua ekstensi yang mungkin) —
/// dipakai saat hapus gambar. HANYA file `avatar.*` di folder data;
/// file asli user tidak pernah disentuh.
pub fn remove_old_avatar_copies(app_dir: &Path) {
    for ext in ["jpg", "jpeg", "png"] {
        let _ = fs::remove_file(app_dir.join(format!("avatar.{ext}")));
    }
}

/// Hapus salinan avatar lama KECUALI `keep` — dipakai sesudah salin
/// gambar baru (bila ekstensi berubah, salinan lama dengan ekstensi
/// lain harus dibersihkan supaya tidak ada dua file avatar).
pub fn remove_other_avatar_copies(app_dir: &Path, keep: &Path) {
    for ext in ["jpg", "jpeg", "png"] {
        let p = app_dir.join(format!("avatar.{ext}"));
        if p != keep {
            let _ = fs::remove_file(p);
        }
    }
}

/// Decode bytes gambar (PNG/JPEG) jadi `slint::Image`.
/// `None` bila bytes bukan gambar valid / rusak / kosong.
pub fn decode_avatar_bytes(bytes: &[u8]) -> Option<slint::Image> {
    if bytes.is_empty() {
        return None;
    }
    let img = image::load_from_memory(bytes).ok()?;
    let rgba = img.to_rgba8();
    let (w, h) = (rgba.width(), rgba.height());
    if w == 0 || h == 0 {
        return None;
    }
    Some(slint::Image::from_rgba8(
        slint::SharedPixelBuffer::<slint::Rgba8Pixel>::clone_from_slice(
            rgba.as_raw(),
            w,
            h,
        ),
    ))
}

/// Muat + decode file gambar dari path. `None` bila file tidak ada,
/// bukan gambar, atau rusak.
pub fn load_avatar_image(path: &Path) -> Option<slint::Image> {
    let bytes = fs::read(path).ok()?;
    decode_avatar_bytes(&bytes)
}

#[cfg(test)]
mod avatar_tests {
    use super::*;

    #[test]
    fn parse_default_variants() {
        assert_eq!(parse_avatar_value(""), AvatarValue::Default);
        assert_eq!(parse_avatar_value("default"), AvatarValue::Default);
        assert_eq!(parse_avatar_value("  default  "), AvatarValue::Default);
        assert_eq!(parse_avatar_value("aneh"), AvatarValue::Default);
    }

    #[test]
    fn parse_custom_and_preset() {
        assert_eq!(
            parse_avatar_value("custom:C:\\Users\\bengs\\foto.png"),
            AvatarValue::Custom(PathBuf::from("C:\\Users\\bengs\\foto.png"))
        );
        assert_eq!(
            parse_avatar_value("custom:/home/x/avatar.jpg"),
            AvatarValue::Custom(PathBuf::from("/home/x/avatar.jpg"))
        );
        assert_eq!(parse_avatar_value("custom:"), AvatarValue::Default);
        assert_eq!(
            parse_avatar_value("preset:avatar_03.png"),
            AvatarValue::Preset("avatar_03.png".to_string())
        );
    }

    #[test]
    fn ext_accepts_jpg_jpeg_png_only() {
        assert_eq!(avatar_ext(Path::new("foto.JPG")), Some("jpg"));
        assert_eq!(avatar_ext(Path::new("foto.jpeg")), Some("jpg"));
        assert_eq!(avatar_ext(Path::new("foto.PnG")), Some("png"));
        assert_eq!(avatar_ext(Path::new("foto.webp")), None);
        assert_eq!(avatar_ext(Path::new("foto.gif")), None);
        assert_eq!(avatar_ext(Path::new("foto")), None);
        assert_eq!(avatar_ext(Path::new("foto.txt")), None);
    }

    #[test]
    fn copy_path_is_avatar_in_app_dir() {
        let dir = Path::new("/tmp/BMachine");
        assert_eq!(
            avatar_copy_path(dir, "jpg"),
            PathBuf::from("/tmp/BMachine/avatar.jpg")
        );
        assert_eq!(
            avatar_copy_path(dir, "png"),
            PathBuf::from("/tmp/BMachine/avatar.png")
        );
    }

    #[test]
    fn decode_valid_png_bytes() {
        let bytes = include_bytes!("../assets/icon/chameleon_128.png");
        let img = decode_avatar_bytes(bytes).expect("PNG bunglon harus bisa di-decode");
        assert_eq!(img.size().width, 128);
        assert_eq!(img.size().height, 128);
    }

    #[test]
    fn decode_valid_jpeg_bytes() {
        // Fixture JPEG 64x64 (dibuat dari chameleon_128.png via PIL).
        let bytes = include_bytes!("../assets/test/avatar_test.jpg");
        let img = decode_avatar_bytes(bytes).expect("JPEG harus bisa di-decode");
        assert_eq!(img.size().width, 64);
        assert_eq!(img.size().height, 64);
    }

    #[test]
    fn decode_garbage_is_rejected() {
        assert!(decode_avatar_bytes(b"ini bukan gambar").is_none());
        assert!(decode_avatar_bytes(&[]).is_none());
        // Header PNG tapi isi terpotong.
        assert!(decode_avatar_bytes(&[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]).is_none());
    }

    #[test]
    fn load_missing_file_is_none() {
        assert!(load_avatar_image(Path::new("/tmp/tidak-ada-avatar-xyz.png")).is_none());
    }

    #[test]
    fn remove_old_copies_only_touches_avatar_files() {
        let dir = std::env::temp_dir().join("bmachine-avatar-test-remove");
        let _ = fs::create_dir_all(&dir);
        let keep = dir.join("foto-asli-user.png");
        let _ = fs::write(&keep, b"jangan dihapus");
        let _ = fs::write(dir.join("avatar.jpg"), b"x");
        let _ = fs::write(dir.join("avatar.png"), b"x");
        remove_old_avatar_copies(&dir);
        assert!(!dir.join("avatar.jpg").exists());
        assert!(!dir.join("avatar.png").exists());
        assert!(keep.exists(), "file asli user TIDAK boleh dihapus");
        let _ = fs::remove_dir_all(&dir);
    }
}
