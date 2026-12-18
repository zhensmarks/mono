//! Gambar profil kustom (abeng, 29 Nov 2026, 09:36).
//!
//! Model mengikuti C# (`SettingsViewModel.cs`, `User.Avatar`):
//! `"default"` | `"preset:<nama-file>"` | `"custom:<path>"`.
//! Port ini hanya memakai `custom:` — file gambar DIPILIH user lewat
//! file picker lalu DISALIN ke folder data aplikasi (`<APPDATA>/BMachine-Rust`,
//! satu folder dengan `BMachine.db` port) supaya avatar tetap tampil walau
//! file aslinya dipindah/dihapus. C# sendiri hanya menyimpan referensi
//! path (`custom:path` tanpa salin); penyalinan ini penyimpangan sadar
//! dari C# sesuai instruksi abeng ("file gambar DISALIN ke folder data
//! aplikasi").
//!
//! Format nilai `custom:` tetap sama seperti C# (`custom:<path absolut>`)
//! sehingga file DB port tetap bisa dibaca C# (format sama — hanya
//! lokasinya beda sejak pemisahan 1 Des 2026).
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
//!
//! STARTUP CEPAT (abeng, 29 Nov 2026, 19:50 — "ya kalo bikin lambat
//! akali ya"): migrasi salinan lama kebesaran dulu jalan SINKRON saat
//! startup (decode + 2x resize Lanczos3 gambar 12MP → ~2 menit layar
//! hitam di build DEBUG). Sekarang: dimensi file dicek dari header
//! saja (tanpa decode); salinan kecil dimuat sinkron seperti dulu
//! (cepat); salinan kebesaran TIDAK memblokir window — window tampil
//! dulu dengan avatar default, lalu background thread decode +
//! downscale SEKALI (filter cepat Triangle) dan tulis ulang file di
//! tempat, baru gambar dipasang ke UI lewat `invoke_from_event_loop`.
//! Satu decode dipakai untuk tampil DAN untuk tulis file.
//!
//! BATAS MAKSIMAL (abeng, 29 Nov 2026, 19:52): foto yang lewat batas
//! — file > 20 MB ATAU sisi terpanjang > 12000px — ditolak dengan
//! toast yang jelas, dicek SEBELUM decode berat (ukuran file dari
//! metadata + dimensi dari header), supaya foto raksasa tidak sempat
//! di-decode. Di bawah batas, auto-downscale tetap jalan seperti biasa.

use std::fs;
use std::path::{Path, PathBuf};

/// Sisi terpanjang maksimum avatar tersimpan (px). Avatar paling
/// besar tampil 88px (flyout Blob) — 256px memberi ~3x headroom.
pub const AVATAR_MAX_DIM: u32 = 256;

/// Ukuran file gambar maksimum yang diterima saat Ganti Gambar
/// (20 MB). Foto di atas ini ditolak dengan toast batas maksimal —
/// user harus mengecilkan dulu fotonya (abeng, 29 Nov 2026, 19:52).
pub const AVATAR_MAX_FILE_BYTES: u64 = 20 * 1024 * 1024;

/// Sisi terpanjang maksimum gambar sumber (px). Foto di atas ini
/// ditolak dengan toast batas maksimal (abeng, 29 Nov 2026, 19:52).
pub const AVATAR_MAX_DIMENSION: u32 = 12_000;

/// Pesan toast bila foto melewati batas maksimal (satu pesan untuk
/// kedua batas, supaya user langsung tahu angka + solusinya).
pub const AVATAR_TOO_BIG_MSG: &str =
    "Foto terlalu besar (maks 20 MB / sisi terpanjang 12000px) — kecilkan dulu fotonya";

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

/// Downscale CEPAT untuk jalur migrasi/startup (filter Triangle,
/// bukan Lanczos3). Pada output 256px dari gambar besar, beda visual
/// Triangle vs Lanczos3 hampir tidak kelihatan — tapi Triangle jauh
/// lebih cepat (radius 1 vs 3), dan di jalur ini yang dikejar adalah
/// window cepat muncul, bukan kualitas piksel terakhir. Gambar kecil
/// dikembalikan apa adanya, sama seperti `downscale_avatar`.
pub fn downscale_avatar_fast(img: image::DynamicImage) -> image::RgbaImage {
    let (w, h) = (img.width(), img.height());
    let (nw, nh) = downscaled_dimensions(w, h);
    let rgba = img.to_rgba8();
    if (nw, nh) == (w, h) {
        rgba
    } else {
        image::imageops::resize(&rgba, nw, nh, image::imageops::FilterType::Triangle)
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

/// Decode CEPAT untuk jalur migrasi/startup: sama seperti
/// `decode_avatar_rgba`, tapi resize memakai filter Triangle
/// (`downscale_avatar_fast`) supaya decode satu gambar 12MP tidak
/// menahan window lama. Dipakai thread migrasi background.
pub fn decode_avatar_rgba_fast(bytes: &[u8]) -> Option<image::RgbaImage> {
    if bytes.is_empty() {
        return None;
    }
    let img = image::load_from_memory(bytes).ok()?;
    let (w, h) = (img.width(), img.height());
    if w == 0 || h == 0 {
        return None;
    }
    Some(downscale_avatar_fast(img))
}

/// Bungkus RGBA menjadi `slint::Image` (dipakai tampil + ditulis
/// ulang — satu hasil decode dipakai dua kali, tanpa decode kedua).
pub fn rgba_to_image(rgba: &image::RgbaImage) -> slint::Image {
    let (w, h) = (rgba.width(), rgba.height());
    slint::Image::from_rgba8(slint::SharedPixelBuffer::<slint::Rgba8Pixel>::clone_from_slice(
        rgba.as_raw(),
        w,
        h,
    ))
}

/// Muat + decode file gambar dari path jadi RGBA yang SUDAH
/// di-downscale (Lanczos3). `None` bila file tidak ada, bukan gambar,
/// atau rusak. Dipakai jalur Ganti Gambar — satu decode untuk tampil
/// dan untuk simpan (`save_avatar_rgba`).
pub fn load_avatar_rgba(path: &Path) -> Option<image::RgbaImage> {
    let bytes = fs::read(path).ok()?;
    decode_avatar_rgba(&bytes)
}

/// Decode bytes gambar (PNG/JPEG) jadi `slint::Image`.
/// `None` bila bytes bukan gambar valid / rusak / kosong.
pub fn decode_avatar_bytes(bytes: &[u8]) -> Option<slint::Image> {
    let rgba = decode_avatar_rgba(bytes)?;
    Some(rgba_to_image(&rgba))
}

/// Simpan RGBA (yang sudah di-downscale) sebagai PNG ke `dest`.
/// Dipakai bersama `load_avatar_rgba` — decode sekali, simpan dari
/// hasil decode yang sama, tanpa baca + decode kedua.
pub fn save_avatar_rgba(rgba: &image::RgbaImage, dest: &Path) -> Result<(), String> {
    save_avatar_rgba_with_format(rgba, dest, image::ImageFormat::Png)
}

/// Simpan RGBA sebagai file gambar dengan format tertentu.
/// Dipakai migrasi salinan lama (format dipertahankan: PNG tetap PNG,
/// JPG tetap JPG, supaya path `custom:` di DB tetap valid).
pub fn save_avatar_rgba_with_format(
    rgba: &image::RgbaImage,
    dest: &Path,
    format: image::ImageFormat,
) -> Result<(), String> {
    image::DynamicImage::ImageRgba8(rgba.clone())
        .save_with_format(dest, format)
        .map_err(|e| format!("Gagal menyimpan gambar ke folder data: {e}"))?;
    Ok(())
}

/// Format tulis-ulang untuk sebuah path avatar: JPG/JPEG → Jpeg,
/// lainnya → Png (ikuti `shrink_stored_avatar_if_needed` yang lama).
pub fn avatar_format_for_path(path: &Path) -> image::ImageFormat {
    match path
        .extension()
        .and_then(|e| e.to_str())
        .unwrap_or("")
        .to_ascii_lowercase()
        .as_str()
    {
        "jpg" | "jpeg" => image::ImageFormat::Jpeg,
        _ => image::ImageFormat::Png,
    }
}

/// Dimensi gambar dari HEADER saja, tanpa decode piksel
/// (`ImageReader::into_dimensions` — PNG baca IHDR, JPEG baca SOF).
/// `None` bila file tidak ada / header tidak bisa dibaca (format
/// tidak dikenal, file rusak, atau ekstensi tidak cocok dengan isi —
/// pemanggil harus membiarkan decode normal yang memutuskan).
pub fn image_dimensions_from_header(path: &Path) -> Option<(u32, u32)> {
    image::ImageReader::open(path)
        .ok()?
        .into_dimensions()
        .ok()
}

/// Cek batas maksimal SEBELUM decode berat: ukuran file dari metadata
/// + dimensi dari header. `Err` hanya bila SUDAH PASTI lewat batas
/// (pesan toast `AVATAR_TOO_BIG_MSG`); file hilang / header tidak
/// terbaca → `Ok(())`, biar decode normal yang memutuskan (toast
/// "rusak" seperti dulu). Dipakai Ganti Gambar + `save_avatar_downscaled`.
pub fn check_avatar_size_limits(path: &Path) -> Result<(), String> {
    if let Ok(meta) = fs::metadata(path) {
        if meta.len() > AVATAR_MAX_FILE_BYTES {
            return Err(AVATAR_TOO_BIG_MSG.to_string());
        }
    }
    if let Some((w, h)) = image_dimensions_from_header(path) {
        if w.max(h) > AVATAR_MAX_DIMENSION {
            return Err(AVATAR_TOO_BIG_MSG.to_string());
        }
    }
    Ok(())
}

/// Sidik file untuk guard race migrasi background: (ukuran byte,
/// waktu modifikasi). Bila file berubah sejak dibaca (user sempat
/// ganti gambar), thread migrasi harus membatalkan tulis + pasang
/// gambar lama.
pub fn avatar_file_fingerprint(path: &Path) -> Option<(u64, Option<std::time::SystemTime>)> {
    let meta = fs::metadata(path).ok()?;
    Some((meta.len(), meta.modified().ok()))
}

/// Rencana muat avatar saat startup (diputuskan dari header saja,
/// tanpa decode — supaya window tidak tertahan decode gambar besar).
pub enum StartupAvatar {
    /// File hilang / tidak ada gambar kustom — tidak ada yang dimuat.
    Missing,
    /// Salinan sudah kecil (≤256px) — aman dimuat sinkron seperti dulu.
    Small,
    /// Salinan kebesaran — JANGAN dimuat sinkron; window tampil dulu
    /// dengan avatar default, decode + tulis ulang jalan di thread
    /// background (`load_oversized_avatar_for_startup`).
    Oversized,
}

/// Tentukan rencana startup dari dimensi header. File hilang →
/// `Missing`; header tidak terbaca tapi file ada → `Small` (biar
/// decode sinkron yang memutuskan — perilaku lama, fallback default
/// bila rusak).
pub fn startup_avatar_plan(path: &Path) -> StartupAvatar {
    match image_dimensions_from_header(path) {
        Some((w, h)) => {
            if w <= AVATAR_MAX_DIM && h <= AVATAR_MAX_DIM {
                StartupAvatar::Small
            } else {
                StartupAvatar::Oversized
            }
        }
        None => {
            if path.exists() {
                StartupAvatar::Small
            } else {
                StartupAvatar::Missing
            }
        }
    }
}

/// Muat salinan avatar kebesaran untuk startup background: decode +
/// downscale CEPAT (Triangle) SEKALI. Mengembalikan RGBA hasil
/// downscale (untuk ditulis ulang di tempat) + format file asal.
/// `slint::Image` TIDAK dikembalikan dari sini — ia mengandung raw
/// pointer dan tidak `Send`, jadi pemanggil harus membangunnya di UI
/// thread via `rgba_to_image` (di dalam `invoke_from_event_loop`).
/// `None` bila file hilang / rusak — pemanggil diam saja (tetap
/// avatar default, seperti dulu).
pub fn load_oversized_avatar_for_startup(
    path: &Path,
) -> Option<(image::RgbaImage, image::ImageFormat)> {
    let bytes = fs::read(path).ok()?;
    let rgba = decode_avatar_rgba_fast(&bytes)?;
    Some((rgba, avatar_format_for_path(path)))
}

/// Simpan gambar sumber sebagai avatar di `dest` — SELALU sebagai
/// PNG yang sudah di-downscale (maks 256px). Baca dulu seluruh bytes
/// baru tulis, jadi aman walau `src == dest` (user memilih salinan
/// avatar yang sudah ada). File asli user tidak pernah ditulis —
/// `dest` selalu di folder data aplikasi. Batas maksimal dicek dulu
/// (file > 20 MB / sisi > 12000px → toast batas, sebelum decode).
/// Decode hanya sekali — hasil yang sama dipakai untuk simpan.
pub fn save_avatar_downscaled(src: &Path, dest: &Path) -> Result<(), String> {
    check_avatar_size_limits(src)?;
    let bytes = fs::read(src).map_err(|e| format!("Tidak bisa membaca file gambar: {e}"))?;
    let rgba = decode_avatar_rgba(&bytes)
        .ok_or_else(|| "File gambar tidak bisa dibaca atau rusak".to_string())?;
    save_avatar_rgba(&rgba, dest)
}

/// Bila file avatar tersimpan masih lebih besar dari 256px (salinan
/// LAMA dari sebelum ada downscale), tulis ulang versi kecilnya di
/// tempat yang sama — format dipertahankan (PNG tetap PNG, JPG tetap
/// JPG). Best-effort: gagal / sudah kecil → `false`, tanpa error.
/// Resize memakai filter cepat (Triangle) + header probe dulu supaya
/// file kecil tidak sempat di-decode. Dipakai tes + pemanggil
/// sinkron; jalur startup utama memakai thread background
/// (`load_oversized_avatar_for_startup`) supaya window tidak tertahan.
pub fn shrink_stored_avatar_if_needed(path: &Path) -> bool {
    // Header probe dulu: sudah kecil → no-op tanpa decode.
    if let Some((w, h)) = image_dimensions_from_header(path) {
        if w <= AVATAR_MAX_DIM && h <= AVATAR_MAX_DIM {
            return false;
        }
    }
    let Ok(bytes) = fs::read(path) else {
        return false;
    };
    let Ok(img) = image::load_from_memory(&bytes) else {
        return false;
    };
    // Header tidak terbaca tapi decode berhasil (mis. ekstensi tidak
    // cocok isi): cek dimensi asli di sini supaya file kecil tidak
    // ditulis ulang sia-sia.
    if img.width() <= AVATAR_MAX_DIM && img.height() <= AVATAR_MAX_DIM {
        return false;
    }
    let rgba = downscale_avatar_fast(img);
    let format = avatar_format_for_path(path);
    save_avatar_rgba_with_format(&rgba, path, format).is_ok()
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

    /// Gambar tes LEBAR 12001x10 (file kecil, dimensi lewat batas).
    fn wide_test_png() -> Vec<u8> {
        let img = image::RgbImage::from_pixel(12_001, 10, image::Rgb([200, 30, 30]));
        let mut buf = std::io::Cursor::new(Vec::new());
        image::DynamicImage::ImageRgb8(img)
            .write_to(&mut buf, image::ImageFormat::Png)
            .expect("encode PNG tes");
        buf.into_inner()
    }

    /// Gambar tes tepat di batas dimensi: 12000x10.
    fn at_limit_test_png() -> Vec<u8> {
        let img = image::RgbImage::from_pixel(12_000, 10, image::Rgb([30, 200, 30]));
        let mut buf = std::io::Cursor::new(Vec::new());
        image::DynamicImage::ImageRgb8(img)
            .write_to(&mut buf, image::ImageFormat::Png)
            .expect("encode PNG tes");
        buf.into_inner()
    }

    #[test]
    fn header_probe_reads_dimensions_without_decoding() {
        let dir = std::env::temp_dir().join("bmachine-avatar-test-header");
        let _ = fs::create_dir_all(&dir);
        let small = dir.join("kecil.png");
        fs::write(&small, include_bytes!("../assets/icon/chameleon_128.png")).unwrap();
        assert_eq!(image_dimensions_from_header(&small), Some((128, 128)));
        let big = dir.join("besar.png");
        fs::write(&big, big_test_png()).unwrap();
        assert_eq!(image_dimensions_from_header(&big), Some((4000, 3000)));
        let wide = dir.join("lebar.png");
        fs::write(&wide, wide_test_png()).unwrap();
        assert_eq!(image_dimensions_from_header(&wide), Some((12_001, 10)));
        // File rusak / hilang → None (pemanggil biar decode yang memutuskan).
        let bad = dir.join("rusak.png");
        fs::write(&bad, b"bukan gambar").unwrap();
        assert_eq!(image_dimensions_from_header(&bad), None);
        assert_eq!(
            image_dimensions_from_header(&dir.join("tidak-ada.png")),
            None
        );
        let _ = fs::remove_dir_all(&dir);
    }

    #[test]
    fn limits_reject_over_20mb_file() {
        let dir = std::env::temp_dir().join("bmachine-avatar-test-limit-mb");
        let _ = fs::create_dir_all(&dir);
        // 20 MB + 1 byte (isi nol — tidak perlu gambar valid, cek ukuran
        // file jalan duluan sebelum header/decode).
        let huge = dir.join("raksasa.png");
        fs::write(&huge, vec![0u8; (AVATAR_MAX_FILE_BYTES + 1) as usize]).unwrap();
        assert_eq!(
            check_avatar_size_limits(&huge),
            Err(AVATAR_TOO_BIG_MSG.to_string())
        );
        // Tepat 20 MB masih lolos cek ukuran (decode nanti yang menolak
        // karena isinya bukan gambar — bukan urusan batas ini).
        let at = dir.join("pas.png");
        fs::write(&at, vec![0u8; AVATAR_MAX_FILE_BYTES as usize]).unwrap();
        assert!(check_avatar_size_limits(&at).is_ok());
        let _ = fs::remove_dir_all(&dir);
    }

    #[test]
    fn limits_reject_over_12000px_side() {
        let dir = std::env::temp_dir().join("bmachine-avatar-test-limit-px");
        let _ = fs::create_dir_all(&dir);
        let wide = dir.join("lebar.png");
        fs::write(&wide, wide_test_png()).unwrap();
        // File-nya kecil (KB), tapi sisi terpanjang 12001px → ditolak.
        assert_eq!(
            check_avatar_size_limits(&wide),
            Err(AVATAR_TOO_BIG_MSG.to_string())
        );
        // Tepat 12000px masih lolos.
        let at = dir.join("pas.png");
        fs::write(&at, at_limit_test_png()).unwrap();
        assert!(check_avatar_size_limits(&at).is_ok());
        // Gambar normal lolos; file hilang lolos (decode yang menolak).
        let small = dir.join("kecil.png");
        fs::write(&small, include_bytes!("../assets/icon/chameleon_128.png")).unwrap();
        assert!(check_avatar_size_limits(&small).is_ok());
        assert!(check_avatar_size_limits(&dir.join("tidak-ada.png")).is_ok());
        let _ = fs::remove_dir_all(&dir);
    }

    #[test]
    fn save_downscaled_enforces_limits_before_decode() {
        let dir = std::env::temp_dir().join("bmachine-avatar-test-save-limit");
        let _ = fs::create_dir_all(&dir);
        let wide = dir.join("lebar.png");
        fs::write(&wide, wide_test_png()).unwrap();
        assert_eq!(
            save_avatar_downscaled(&wide, &dir.join("avatar.png")),
            Err(AVATAR_TOO_BIG_MSG.to_string())
        );
        assert!(
            !dir.join("avatar.png").exists(),
            "file lewat batas tidak boleh sempat ditulis"
        );
        let _ = fs::remove_dir_all(&dir);
    }

    #[test]
    fn fast_decode_matches_lanczos_dimensions() {
        let bytes = big_test_png();
        let fast = decode_avatar_rgba_fast(&bytes).expect("decode cepat 4000x3000");
        assert_eq!((fast.width(), fast.height()), (256, 192));
        let slow = decode_avatar_rgba(&bytes).expect("decode Lanczos3 4000x3000");
        assert_eq!((slow.width(), slow.height()), (256, 192));
        // Gambar kecil tidak berubah di kedua jalur.
        let small = include_bytes!("../assets/icon/chameleon_128.png");
        assert_eq!(
            (decode_avatar_rgba_fast(small).unwrap().width(),
             decode_avatar_rgba_fast(small).unwrap().height()),
            (128, 128)
        );
    }

    #[test]
    fn single_decode_serves_display_and_save() {
        // Jalur Ganti Gambar yang baru: decode SEKALI, hasilnya dipakai
        // tampil (Slint) DAN simpan — tanpa baca + decode kedua.
        let dir = std::env::temp_dir().join("bmachine-avatar-test-single");
        let _ = fs::create_dir_all(&dir);
        let src = dir.join("foto-besar.png");
        fs::write(&src, big_test_png()).unwrap();
        let rgba = load_avatar_rgba(&src).expect("decode sekali");
        assert_eq!((rgba.width(), rgba.height()), (256, 192));
        let img = rgba_to_image(&rgba);
        assert_eq!(img.size().width, 256);
        assert_eq!(img.size().height, 192);
        let dest = dir.join("avatar.png");
        save_avatar_rgba(&rgba, &dest).expect("simpan dari rgba yang sama");
        let saved = image::load_from_memory(&fs::read(&dest).unwrap()).unwrap();
        assert_eq!((saved.width(), saved.height()), (256, 192));
        // File asli tidak tersentuh.
        assert_eq!(fs::read(&src).unwrap().len(), big_test_png().len());
        let _ = fs::remove_dir_all(&dir);
    }

    #[test]
    fn startup_plan_from_header_only() {
        let dir = std::env::temp_dir().join("bmachine-avatar-test-plan");
        let _ = fs::create_dir_all(&dir);
        let small = dir.join("kecil.png");
        fs::write(&small, include_bytes!("../assets/icon/chameleon_128.png")).unwrap();
        assert!(matches!(startup_avatar_plan(&small), StartupAvatar::Small));
        let big = dir.join("besar.png");
        fs::write(&big, big_test_png()).unwrap();
        assert!(matches!(
            startup_avatar_plan(&big),
            StartupAvatar::Oversized
        ));
        assert!(matches!(
            startup_avatar_plan(&dir.join("tidak-ada.png")),
            StartupAvatar::Missing
        ));
        // File ada tapi header tidak terbaca → Small (fallback: decode
        // sinkron yang memutuskan, seperti perilaku lama).
        let bad = dir.join("rusak.png");
        fs::write(&bad, b"bukan gambar").unwrap();
        assert!(matches!(startup_avatar_plan(&bad), StartupAvatar::Small));
        let _ = fs::remove_dir_all(&dir);
    }

    #[test]
    fn oversized_startup_load_reuses_one_decode() {
        let dir = std::env::temp_dir().join("bmachine-avatar-test-oversized");
        let _ = fs::create_dir_all(&dir);
        let big = dir.join("avatar.png");
        fs::write(&big, big_test_png()).unwrap();
        let (rgba, format) =
            load_oversized_avatar_for_startup(&big).expect("muat salinan kebesaran");
        // Satu decode: RGBA dipakai tampil (dibangun jadi Slint Image
        // di UI thread — `slint::Image` tidak `Send`) + tulis-ulang.
        assert_eq!((rgba.width(), rgba.height()), (256, 192));
        let img = rgba_to_image(&rgba);
        assert_eq!(img.size().width, 256);
        assert_eq!(img.size().height, 192);
        assert_eq!(format, image::ImageFormat::Png);
        // Tulis ulang di tempat dengan rgba yang sama.
        save_avatar_rgba_with_format(&rgba, &big, format).expect("tulis migrasi");
        let after = image::load_from_memory(&fs::read(&big).unwrap()).unwrap();
        assert_eq!((after.width(), after.height()), (256, 192));
        // File hilang / rusak → None (pemanggil diam, tetap default).
        assert!(load_oversized_avatar_for_startup(&dir.join("tidak-ada.png")).is_none());
        let bad = dir.join("rusak.png");
        fs::write(&bad, b"bukan gambar").unwrap();
        assert!(load_oversized_avatar_for_startup(&bad).is_none());
        let _ = fs::remove_dir_all(&dir);
    }

    #[test]
    fn format_for_path_and_fingerprint() {
        assert_eq!(
            avatar_format_for_path(Path::new("a.jpg")),
            image::ImageFormat::Jpeg
        );
        assert_eq!(
            avatar_format_for_path(Path::new("a.JPEG")),
            image::ImageFormat::Jpeg
        );
        assert_eq!(
            avatar_format_for_path(Path::new("a.png")),
            image::ImageFormat::Png
        );
        assert_eq!(
            avatar_format_for_path(Path::new("a.txt")),
            image::ImageFormat::Png
        );
        let dir = std::env::temp_dir().join("bmachine-avatar-test-fingerprint");
        let _ = fs::create_dir_all(&dir);
        let f = dir.join("avatar.png");
        fs::write(&f, big_test_png()).unwrap();
        let before = avatar_file_fingerprint(&f).expect("sidik ada");
        assert_eq!(avatar_file_fingerprint(&f), Some(before));
        // Tulis ulang → sidik berubah (ukuran beda).
        let rgba = decode_avatar_rgba_fast(&fs::read(&f).unwrap()).unwrap();
        save_avatar_rgba_with_format(&rgba, &f, image::ImageFormat::Png).unwrap();
        assert_ne!(avatar_file_fingerprint(&f), Some(before));
        assert_eq!(avatar_file_fingerprint(&dir.join("tidak-ada.png")), None);
        let _ = fs::remove_dir_all(&dir);
    }
}
