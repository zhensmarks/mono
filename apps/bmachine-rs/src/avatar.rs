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
//! lewat `from_rgba8`.
//!
//! DOWNSCALE (abeng, 29 Nov 2026, 19:08 — "waduh kalo gambar belum di
//! downscale bahaya dong"): gambar BESAR di-downscale dulu sebelum
//! disalin — sisi terpanjang maks 256px, jaga rasio aspek, jangan
//! pernah perbesar gambar kecil. Avatar paling besar tampil 88px
//! (flyout Blob), jadi 256px sudah lebih dari cukup dan salinannya
//! jadi puluhan KB, bukan puluhan MB. Salinan lama yang kebesaran
//! (dari sebelum downscale) dikecilkan juga saat dimuat
//! (`shrink_stored_avatar_if_needed`).

use std::fs;
use std::path::{Path, PathBuf};

/// Sisi terpanjang maksimum avatar tersimpan (px). Avatar paling
/// besar tampil 88px (flyout Blob) — 256px memberi ~3x headroom.
pub const AVATAR_MAX_DIM: u32 = 256;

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

/// Dimensi setelah downscale: sisi terpanjang maks `AVATAR_MAX_DIM`,
/// rasio aspek dijaga, gambar kecil TIDAK PERNAH diperbesar.
pub fn downscaled_dimensions(width: u32, height: u32) -> (u32, u32) {
    let longest = width.max(height);
    if longest <= AVATAR_MAX_DIM || longest == 0 {
        (width, height)
    } else {
        let scale = AVATAR_MAX_DIM as f64 / longest as f64;
        (
            ((width as f64 * scale).round() as u32).max(1),
            ((height as f64 * scale).round() as u32).max(1),
        )
    }
}

/// Downscale gambar ke maks 256px sisi terpanjang (Lanczos3, jaga
/// rasio aspek, jangan perbesar). Gambar kecil dikembalikan apa adanya.
pub fn downscale_avatar(img: image::DynamicImage) -> image::RgbaImage {
    let (w, h) = (img.width(), img.height());
    let (nw, nh) = downscaled_dimensions(w, h);
    let rgba = img.to_rgba8();
    if (nw, nh) == (w, h) {
        rgba
    } else {
        image::imageops::resize(&rgba, nw, nh, image::imageops::FilterType::Lanczos3)
    }
}

/// Decode bytes gambar (PNG/JPEG) jadi RGBA yang SUDAH di-downscale
/// (maks 256px). `None` bila bytes bukan gambar valid / rusak / kosong.
pub fn decode_avatar_rgba(bytes: &[u8]) -> Option<image::RgbaImage> {
    if bytes.is_empty() {
        return None;
    }
    let img = image::load_from_memory(bytes).ok()?;
    let (w, h) = (img.width(), img.height());
    if w == 0 || h == 0 {
        return None;
    }
    Some(downscale_avatar(img))
}

/// Decode bytes gambar (PNG/JPEG) jadi `slint::Image`.
/// `None` bila bytes bukan gambar valid / rusak / kosong.
pub fn decode_avatar_bytes(bytes: &[u8]) -> Option<slint::Image> {
    let rgba = decode_avatar_rgba(bytes)?;
    let (w, h) = (rgba.width(), rgba.height());
    Some(slint::Image::from_rgba8(
        slint::SharedPixelBuffer::<slint::Rgba8Pixel>::clone_from_slice(rgba.as_raw(), w, h),
    ))
}

/// Simpan gambar sumber sebagai avatar di `dest` — SELALU sebagai
/// PNG yang sudah di-downscale (maks 256px). Baca dulu seluruh bytes
/// baru tulis, jadi aman walau `src == dest` (user memilih salinan
/// avatar yang sudah ada). File asli user tidak pernah ditulis —
/// `dest` selalu di folder data aplikasi.
pub fn save_avatar_downscaled(src: &Path, dest: &Path) -> Result<(), String> {
    let bytes = fs::read(src).map_err(|e| format!("Tidak bisa membaca file gambar: {e}"))?;
    let rgba = decode_avatar_rgba(&bytes)
        .ok_or_else(|| "File gambar tidak bisa dibaca atau rusak".to_string())?;
    let img = image::DynamicImage::ImageRgba8(rgba);
    img.save_with_format(dest, image::ImageFormat::Png)
        .map_err(|e| format!("Gagal menyimpan gambar ke folder data: {e}"))?;
    Ok(())
}

/// Bila file avatar tersimpan masih lebih besar dari 256px (salinan
/// LAMA dari sebelum ada downscale), tulis ulang versi kecilnya di
/// tempat yang sama — format dipertahankan (PNG tetap PNG, JPG tetap
/// JPG). Best-effort: gagal / sudah kecil → `false`, tanpa error.
/// Dipanggil saat startup, supaya pengguna lama otomatis ikut hemat
/// tanpa perlu ganti gambar ulang.
pub fn shrink_stored_avatar_if_needed(path: &Path) -> bool {
    let Ok(bytes) = fs::read(path) else {
        return false;
    };
    let Ok(img) = image::load_from_memory(&bytes) else {
        return false;
    };
    if img.width() <= AVATAR_MAX_DIM && img.height() <= AVATAR_MAX_DIM {
        return false;
    }
    let small = downscale_avatar(img);
    let format = match path
        .extension()
        .and_then(|e| e.to_str())
        .unwrap_or("")
        .to_ascii_lowercase()
        .as_str()
    {
        "jpg" | "jpeg" => image::ImageFormat::Jpeg,
        _ => image::ImageFormat::Png,
    };
    image::DynamicImage::ImageRgba8(small)
        .save_with_format(path, format)
        .is_ok()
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

    /// Gambar tes besar 4000x3000 (pola kotak-kotak, dikode PNG).
    fn big_test_png() -> Vec<u8> {
        let mut img = image::RgbImage::new(4000, 3000);
        for (x, y, p) in img.enumerate_pixels_mut() {
            let v = (((x / 100) + (y / 100)) % 2 * 255) as u8;
            *p = image::Rgb([v, 255 - v, 128]);
        }
        let mut buf = std::io::Cursor::new(Vec::new());
        image::DynamicImage::ImageRgb8(img)
            .write_to(&mut buf, image::ImageFormat::Png)
            .expect("encode PNG tes");
        buf.into_inner()
    }

    #[test]
    fn downscaled_dimensions_keeps_aspect_and_never_upscales() {
        assert_eq!(downscaled_dimensions(4000, 3000), (256, 192));
        assert_eq!(downscaled_dimensions(3000, 4000), (192, 256));
        assert_eq!(downscaled_dimensions(256, 256), (256, 256));
        assert_eq!(downscaled_dimensions(100, 100), (100, 100));
        assert_eq!(downscaled_dimensions(50, 200), (50, 200));
        assert_eq!(downscaled_dimensions(512, 100), (256, 50));
    }

    #[test]
    fn decode_downscales_big_image_in_memory() {
        let bytes = big_test_png();
        let rgba = decode_avatar_rgba(&bytes).expect("PNG 4000x3000 harus bisa di-decode");
        assert_eq!((rgba.width(), rgba.height()), (256, 192));
        let img = decode_avatar_bytes(&bytes).expect("decode ke Slint");
        assert_eq!(img.size().width, 256);
        assert_eq!(img.size().height, 192);
    }

    #[test]
    fn decode_keeps_small_image_unchanged() {
        let bytes = include_bytes!("../assets/icon/chameleon_128.png");
        let rgba = decode_avatar_rgba(bytes).expect("PNG 128 harus bisa di-decode");
        assert_eq!((rgba.width(), rgba.height()), (128, 128));
    }

    #[test]
    fn save_downscaled_writes_small_png() {
        let dir = std::env::temp_dir().join("bmachine-avatar-test-save");
        let _ = fs::create_dir_all(&dir);
        let src = dir.join("foto-besar.png");
        let bytes = big_test_png();
        fs::write(&src, &bytes).expect("tulis sumber tes");
        let dest = dir.join("avatar.png");
        save_avatar_downscaled(&src, &dest).expect("simpan downscale");
        let saved = fs::read(&dest).expect("baca hasil");
        let img = image::load_from_memory(&saved).expect("hasil harus gambar valid");
        assert_eq!((img.width(), img.height()), (256, 192));
        assert!(
            saved.len() < bytes.len(),
            "hasil {} byte harus lebih kecil dari sumber {} byte",
            saved.len(),
            bytes.len()
        );
        assert!(
            saved.len() < 500_000,
            "hasil 256x192 harus puluhan–ratusan KB, bukan MB (dapat {} byte)",
            saved.len()
        );
        // File asli tidak tersentuh.
        assert_eq!(fs::read(&src).unwrap().len(), bytes.len());
        let _ = fs::remove_dir_all(&dir);
    }

    #[test]
    fn save_downscaled_same_file_is_safe() {
        // User memilih salinan avatar yang sudah ada (src == dest):
        // baca-dulu-baru-tulis, file tidak boleh kosong.
        let dir = std::env::temp_dir().join("bmachine-avatar-test-same");
        let _ = fs::create_dir_all(&dir);
        let dest = dir.join("avatar.png");
        fs::write(&dest, big_test_png()).expect("tulis sumber tes");
        save_avatar_downscaled(&dest, &dest).expect("simpan ke dirinya sendiri");
        let img = image::load_from_memory(&fs::read(&dest).unwrap()).expect("hasil valid");
        assert_eq!((img.width(), img.height()), (256, 192));
        let _ = fs::remove_dir_all(&dir);
    }

    #[test]
    fn save_downscaled_rejects_garbage() {
        let dir = std::env::temp_dir().join("bmachine-avatar-test-garbage");
        let _ = fs::create_dir_all(&dir);
        let src = dir.join("rusak.png");
        fs::write(&src, b"ini bukan gambar").unwrap();
        assert!(save_avatar_downscaled(&src, &dir.join("avatar.png")).is_err());
        let _ = fs::remove_dir_all(&dir);
    }

    #[test]
    fn shrink_rewrites_oversized_and_ignores_small() {
        let dir = std::env::temp_dir().join("bmachine-avatar-test-shrink");
        let _ = fs::create_dir_all(&dir);
        // Salinan lama kebesaran (sebelum downscale).
        let big = dir.join("avatar.png");
        fs::write(&big, big_test_png()).unwrap();
        assert!(shrink_stored_avatar_if_needed(&big), "harus dikecilkan");
        let img = image::load_from_memory(&fs::read(&big).unwrap()).unwrap();
        assert_eq!((img.width(), img.height()), (256, 192));
        // Panggilan kedua: sudah kecil → no-op.
        assert!(!shrink_stored_avatar_if_needed(&big));
        // File kecil tidak disentuh.
        let small = dir.join("avatar-kecil.png");
        let small_bytes = include_bytes!("../assets/icon/chameleon_128.png");
        fs::write(&small, small_bytes).unwrap();
        assert!(!shrink_stored_avatar_if_needed(&small));
        assert_eq!(fs::read(&small).unwrap(), small_bytes);
        // File hilang / rusak → false, tanpa panic.
        assert!(!shrink_stored_avatar_if_needed(&dir.join("tidak-ada.png")));
        let bad = dir.join("rusak.png");
        fs::write(&bad, b"bukan gambar").unwrap();
        assert!(!shrink_stored_avatar_if_needed(&bad));
        let _ = fs::remove_dir_all(&dir);
    }
}
