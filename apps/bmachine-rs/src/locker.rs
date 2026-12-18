// Locker — enkripsi file/folder pakai password (terintegrasi flow Forja).
//
// Format file `.dma` SAMA PERSIS dengan C# `AesGcmCryptor`
// (src/BMachine.Core/Security/AesGcmCryptor.cs) + Python DMA Locker,
// supaya file terkunci bisa dibuka silang antar implementasi:
//   HEADER "DMA2" (4 byte) + SALT (16) + NONCE (12) + CIPHERTEXT + TAG (16)
//   kunci = PBKDF2-HMAC-SHA256(password, salt, 200.000 iterasi, 32 byte)
//   plaintext dikompres dulu (zlib, header 0x78 0x9C — sama seperti C#)
//   lalu dienkripsi AES-256-GCM (tag 16 byte di ekor).
//
// Aturan abeng (29 Nov 2026):
// - Password TIDAK disimpan di mana pun (tidak di DB, file, atau log).
//   Lupa password = file tidak bisa dibuka (tidak ada pemulihan).
// - Lock: file → `<nama>.dma`, file asli dipindah ke Trash/Recycle Bin
//   (bukan dihapus permanen). BEDA dari C# FolderLockerService yang
//   membuat duplikat folder "_ORI" dan MEMBIARKAN aslinya — abeng
//   minta asli ke trash (spesifikasi tugas 29 Nov 14:48).
// - Unlock: `.dma` → dekripsi → nama asli, lalu `.dma` dihapus.
// - Password salah / file rusak → DITOLAK, file `.dma` tetap utuh
//   (tidak dihapus, tidak ditimpa, tidak dirusak).
// - Enkripsi/dekripsi sinkron (v1): folder besar (ratusan MB) bisa
//   membuat UI diam beberapa detik saat kompresi berjalan — dicatat
//   sebagai batasan; belum dijalankan lewat Task Monitor background.
//   PBKDF2 sendiri hanya sekali per operasi lock folder (satu salt
//   untuk semua file — nonce tetap acak per file) dan sekali per salt
//   berbeda saat unlock folder, supaya folder puluhan file tidak
//   membekukan UI puluhan detik (temuan verifikasi GUI 29 Nov 2026:
//   3 file butuh >2 dtk sebelum perbaikan ini).

use std::io::{Read, Write};
use std::num::NonZeroU32;
use std::path::{Path, PathBuf};

use ring::rand::SecureRandom;

use crate::platform;

pub const MAGIC: &[u8; 4] = b"DMA2";
pub const SALT_SIZE: usize = 16;
pub const NONCE_SIZE: usize = 12;
pub const TAG_SIZE: usize = 16;
pub const PBKDF2_ITERATIONS: u32 = 200_000;

/// Hasil lock/unlock satu path (file atau folder).
#[derive(Debug, Clone, Default)]
pub struct LockerReport {
    /// Jumlah file yang berhasil dikunci/dibuka.
    pub ok: usize,
    /// (nama file, alasan) untuk tiap file yang gagal.
    pub failed: Vec<(String, String)>,
}

impl LockerReport {
    pub fn total(&self) -> usize {
        self.ok + self.failed.len()
    }
}

fn derive_key(password: &str, salt: &[u8; SALT_SIZE]) -> [u8; 32] {
    let mut key = [0u8; 32];
    ring::pbkdf2::derive(
        ring::pbkdf2::PBKDF2_HMAC_SHA256,
        NonZeroU32::new(PBKDF2_ITERATIONS).expect("iterasi > 0"),
        salt,
        password.as_bytes(),
        &mut key,
    );
    key
}

fn compress(data: &[u8]) -> Result<Vec<u8>, String> {
    use flate2::write::ZlibEncoder;
    use flate2::Compression;
    let mut enc = ZlibEncoder::new(Vec::new(), Compression::default());
    enc.write_all(data).map_err(|e| format!("Gagal kompres: {}", e))?;
    enc.finish().map_err(|e| format!("Gagal kompres: {}", e))
}

fn decompress(data: &[u8]) -> Result<Vec<u8>, String> {
    use flate2::read::ZlibDecoder;
    let mut dec = ZlibDecoder::new(data);
    let mut out = Vec::new();
    dec.read_to_end(&mut out)
        .map_err(|_| "File rusak: isi terkompres tidak bisa dibuka".to_string())?;
    Ok(out)
}

/// Enkripsi byte menjadi blob format DMA2 (tanpa menyentuh disk).
/// Salt baru + kunci baru diturunkan dari password tiap panggilan.
pub fn encrypt_bytes(data: &[u8], password: &str) -> Result<Vec<u8>, String> {
    if password.is_empty() {
        return Err("Password tidak boleh kosong".to_string());
    }
    let rng = ring::rand::SystemRandom::new();
    let mut salt = [0u8; SALT_SIZE];
    rng.fill(&mut salt)
        .map_err(|_| "Gagal membuat salt acak".to_string())?;
    let key = derive_key(password, &salt);
    encrypt_with_key(data, &key, &salt)
}

/// Enkripsi dengan kunci + salt yang sudah diturunkan. Dipakai
/// `lock_path` untuk folder: SATU derivasi PBKDF2 (200.000 iterasi,
/// ~0,5–1 dtk di debug build) untuk SEMUA file dalam satu operasi,
/// bukan satu derivasi per file — kalau tidak, folder berisi puluhan
/// file membekukan UI puluhan detik (temuan verifikasi GUI 29 Nov
/// 2026: 3 file butuh >2 dtk). Aman: tiap file tetap memakai NONCE
/// acak baru (12 byte) sehingga ciphertext tiap file berbeda walau
/// kuncinya sama; format file tidak berubah (salt tetap disimpan di
/// header tiap `.dma`, jadi tiap file tetap bisa dibuka sendiri).
fn encrypt_with_key(
    data: &[u8],
    key: &[u8; 32],
    salt: &[u8; SALT_SIZE],
) -> Result<Vec<u8>, String> {
    let rng = ring::rand::SystemRandom::new();
    let mut nonce_bytes = [0u8; NONCE_SIZE];
    rng.fill(&mut nonce_bytes)
        .map_err(|_| "Gagal membuat nonce acak".to_string())?;
    let compressed = compress(data)?;
    let unbound = ring::aead::UnboundKey::new(&ring::aead::AES_256_GCM, key)
        .map_err(|_| "Gagal membuat kunci AES".to_string())?;
    let sealing = ring::aead::LessSafeKey::new(unbound);
    let mut sealed = compressed;
    sealing
        .seal_in_place_append_tag(
            ring::aead::Nonce::assume_unique_for_key(nonce_bytes),
            ring::aead::Aad::empty(),
            &mut sealed,
        )
        .map_err(|_| "Gagal mengenkripsi".to_string())?;
    let mut out = Vec::with_capacity(MAGIC.len() + SALT_SIZE + NONCE_SIZE + sealed.len());
    out.extend_from_slice(MAGIC);
    out.extend_from_slice(salt);
    out.extend_from_slice(&nonce_bytes);
    out.extend_from_slice(&sealed);
    Ok(out)
}

/// Salt dari satu blob DMA2 (untuk cache kunci saat unlock folder).
fn salt_of(blob: &[u8]) -> Option<[u8; SALT_SIZE]> {
    if blob.len() < MAGIC.len() + SALT_SIZE || &blob[..MAGIC.len()] != MAGIC {
        return None;
    }
    let mut salt = [0u8; SALT_SIZE];
    salt.copy_from_slice(&blob[MAGIC.len()..MAGIC.len() + SALT_SIZE]);
    Some(salt)
}

/// Dekripsi blob dengan kunci yang sudah diturunkan (dipakai
/// `unlock_path` bersama cache kunci per salt).
fn decrypt_with_key(blob: &[u8], key: &[u8; 32]) -> Result<Vec<u8>, String> {
    let min_len = MAGIC.len() + SALT_SIZE + NONCE_SIZE + TAG_SIZE;
    if blob.len() < min_len {
        return Err("File rusak: terlalu pendek, bukan file .dma yang sah".to_string());
    }
    if &blob[..MAGIC.len()] != MAGIC {
        return Err("File rusak: header bukan DMA2".to_string());
    }
    let mut nonce_bytes = [0u8; NONCE_SIZE];
    nonce_bytes.copy_from_slice(
        &blob[MAGIC.len() + SALT_SIZE..MAGIC.len() + SALT_SIZE + NONCE_SIZE],
    );
    let unbound = ring::aead::UnboundKey::new(&ring::aead::AES_256_GCM, key)
        .map_err(|_| "Gagal membuat kunci AES".to_string())?;
    let opening = ring::aead::LessSafeKey::new(unbound);
    let mut sealed = blob[MAGIC.len() + SALT_SIZE + NONCE_SIZE..].to_vec();
    let plain = opening
        .open_in_place(
            ring::aead::Nonce::assume_unique_for_key(nonce_bytes),
            ring::aead::Aad::empty(),
            &mut sealed,
        )
        .map_err(|_| {
            "Password salah atau file rusak — file .dma tidak diubah".to_string()
        })?;
    decompress(plain)
}

/// Dekripsi blob format DMA2. Password salah / file rusak → Err, dan
/// pemanggil WAJIB membiarkan file `.dma` utuh (fungsi ini tidak
/// menghapus atau menulis apa pun).
pub fn decrypt_bytes(blob: &[u8], password: &str) -> Result<Vec<u8>, String> {
    if password.is_empty() {
        return Err("Password tidak boleh kosong".to_string());
    }
    let min_len = MAGIC.len() + SALT_SIZE + NONCE_SIZE + TAG_SIZE;
    if blob.len() < min_len {
        return Err("File rusak: terlalu pendek, bukan file .dma yang sah".to_string());
    }
    if &blob[..MAGIC.len()] != MAGIC {
        return Err("File rusak: header bukan DMA2".to_string());
    }
    let mut salt = [0u8; SALT_SIZE];
    salt.copy_from_slice(&blob[MAGIC.len()..MAGIC.len() + SALT_SIZE]);
    let key = derive_key(password, &salt);
    decrypt_with_key(blob, &key)
}

/// Apakah path ini file `.dma` (berdasarkan nama, case-insensitive).
pub fn is_dma_file(path: &Path) -> bool {
    path.extension()
        .map(|e| e.eq_ignore_ascii_case("dma"))
        .unwrap_or(false)
}

/// Path hasil lock untuk satu file: `<nama>.dma` di folder yang sama.
pub fn dma_path_for(path: &Path) -> PathBuf {
    let mut s = path.as_os_str().to_owned();
    s.push(".dma");
    PathBuf::from(s)
}

/// Path asli dari satu file `.dma` (buang akhiran `.dma`).
pub fn original_path_for(dma_path: &Path) -> Option<PathBuf> {
    let name = dma_path.file_name()?.to_str()?;
    if !name.to_ascii_lowercase().ends_with(".dma") {
        return None;
    }
    Some(dma_path.with_file_name(&name[..name.len() - 4]))
}

/// Kunci SATU file dengan kunci + salt yang sudah diturunkan
/// (dipakai `lock_path` untuk folder — satu derivasi untuk semua).
fn lock_file_with_key(
    path: &Path,
    key: &[u8; 32],
    salt: &[u8; SALT_SIZE],
) -> Result<PathBuf, String> {
    if !path.is_file() {
        return Err(format!("{} bukan file", path.display()));
    }
    if is_dma_file(path) {
        return Err(format!("{} sudah terkunci (.dma)", path.display()));
    }
    let data = std::fs::read(path).map_err(|e| format!("Gagal membaca {}: {}", path.display(), e))?;
    let blob = encrypt_with_key(&data, key, salt)?;
    let dma = dma_path_for(path);
    std::fs::write(&dma, &blob).map_err(|e| format!("Gagal menulis {}: {}", dma.display(), e))?;
    if let Err(e) = platform::move_to_trash(&path.to_string_lossy()) {
        // Trash gagal → jangan tinggalkan duplikat: hapus .dma, asli utuh.
        let _ = std::fs::remove_file(&dma);
        return Err(format!(
            "Gagal memindahkan file asli ke Trash ({}); kunci dibatalkan, file asli utuh",
            e
        ));
    }
    Ok(dma)
}

/// Kunci SATU file: enkripsi → `<nama>.dma`, lalu file asli ke Trash.
/// Gagal di langkah apa pun → file asli tetap utuh (`.dma` parsial
/// dihapus bila sempat tertulis).
pub fn lock_file(path: &Path, password: &str) -> Result<PathBuf, String> {
    if !path.is_file() {
        return Err(format!("{} bukan file", path.display()));
    }
    if is_dma_file(path) {
        return Err(format!("{} sudah terkunci (.dma)", path.display()));
    }
    let data = std::fs::read(path).map_err(|e| format!("Gagal membaca {}: {}", path.display(), e))?;
    let blob = encrypt_bytes(&data, password)?;
    let dma = dma_path_for(path);
    std::fs::write(&dma, &blob).map_err(|e| format!("Gagal menulis {}: {}", dma.display(), e))?;
    if let Err(e) = platform::move_to_trash(&path.to_string_lossy()) {
        // Trash gagal → jangan tinggalkan duplikat: hapus .dma, asli utuh.
        let _ = std::fs::remove_file(&dma);
        return Err(format!(
            "Gagal memindahkan file asli ke Trash ({}); kunci dibatalkan, file asli utuh",
            e
        ));
    }
    Ok(dma)
}

/// Buka SATU file `.dma` dengan kunci yang sudah diturunkan (blob
/// sudah dibaca pemanggil — dipakai `unlock_path` bersama cache kunci).
fn unlock_file_with_key(
    dma_path: &Path,
    blob: &[u8],
    key: &[u8; 32],
) -> Result<PathBuf, String> {
    let orig = original_path_for(dma_path)
        .ok_or_else(|| format!("Nama {} tidak valid", dma_path.display()))?;
    let data = decrypt_with_key(blob, key)?;
    std::fs::write(&orig, &data)
        .map_err(|e| format!("Gagal menulis {}: {}", orig.display(), e))?;
    if let Err(e) = std::fs::remove_file(dma_path) {
        // Asli sudah kembali; .dma yang tertinggal dilaporkan (tidak fatal).
        return Err(format!(
            "File asli sudah kembali, tapi {} gagal dihapus: {}",
            dma_path.display(),
            e
        ));
    }
    Ok(orig)
}

/// Buka SATU file `.dma`: dekripsi → nama asli, lalu `.dma` dihapus.
/// Password salah / rusak → Err dan `.dma` tetap utuh.
pub fn unlock_file(dma_path: &Path, password: &str) -> Result<PathBuf, String> {
    if !is_dma_file(dma_path) {
        return Err(format!("{} bukan file .dma", dma_path.display()));
    }
    let blob =
        std::fs::read(dma_path).map_err(|e| format!("Gagal membaca {}: {}", dma_path.display(), e))?;
    let data = decrypt_bytes(&blob, password)?;
    let orig = original_path_for(dma_path)
        .ok_or_else(|| format!("Nama {} tidak valid", dma_path.display()))?;
    std::fs::write(&orig, &data)
        .map_err(|e| format!("Gagal menulis {}: {}", orig.display(), e))?;
    if let Err(e) = std::fs::remove_file(dma_path) {
        // Asli sudah kembali; .dma yang tertinggal dilaporkan (tidak fatal).
        return Err(format!(
            "File asli sudah kembali, tapi {} gagal dihapus: {}",
            dma_path.display(),
            e
        ));
    }
    Ok(orig)
}

/// Kumpulkan semua file di bawah `dir` secara rekursif (terurut).
fn collect_files(dir: &Path, out: &mut Vec<PathBuf>) {
    let entries = match std::fs::read_dir(dir) {
        Ok(e) => e,
        Err(_) => return,
    };
    let mut paths: Vec<PathBuf> = entries.flatten().map(|e| e.path()).collect();
    paths.sort();
    for p in paths {
        if p.is_dir() {
            collect_files(&p, out);
        } else if p.is_file() {
            out.push(p);
        }
    }
}

/// Apakah ada file yang BISA dikunci di bawah `dir` (rekursif) —
// file apa pun yang belum `.dma`. Dipakai untuk visibilitas menu
// "KUNCI" pada folder (folder yang isinya sudah semua `.dma`
// tidak menampilkan KUNCI lagi).
pub fn has_unlockable_files(dir: &Path) -> bool {
    if dir.is_file() {
        return !is_dma_file(dir);
    }
    if !dir.is_dir() {
        return false;
    }
    let mut files = Vec::new();
    collect_files(dir, &mut files);
    files.iter().any(|f| !is_dma_file(f))
}

/// Apakah ada file `.dma` di bawah `dir` (rekursif)? Dipakai untuk
/// visibilitas menu "BUKA KUNCI" + badge terkunci di tree.
pub fn has_dma_files(dir: &Path) -> bool {
    if is_dma_file(dir) {
        return true;
    }
    if !dir.is_dir() {
        return false;
    }
    let mut files = Vec::new();
    collect_files(dir, &mut files);
    files.iter().any(|f| is_dma_file(f))
}

/// Jumlah file `.dma` di bawah `dir` (rekursif). 0 = tidak ada.
pub fn count_dma_files(dir: &Path) -> usize {
    if is_dma_file(dir) {
        return 1;
    }
    if !dir.is_dir() {
        return 0;
    }
    let mut files = Vec::new();
    collect_files(dir, &mut files);
    files.iter().filter(|f| is_dma_file(f)).count()
}

/// Kunci satu path (file atau folder). Folder: semua file di dalamnya
/// (rekursif, kecuali yang sudah `.dma`) dikunci satu per satu; yang
/// gagal dicatat di laporan, yang berhasil tetap jalan.
pub fn lock_path(path: &Path, password: &str) -> Result<LockerReport, String> {
    if password.is_empty() {
        return Err("Password tidak boleh kosong".to_string());
    }
    if path.is_file() {
        match lock_file(path, password) {
            Ok(_) => Ok(LockerReport { ok: 1, failed: vec![] }),
            Err(e) => Ok(LockerReport {
                ok: 0,
                failed: vec![(file_label(path), e)],
            }),
        }
    } else if path.is_dir() {
        let mut files = Vec::new();
        collect_files(path, &mut files);
        // SATU salt + SATU derivasi kunci untuk semua file dalam
        // operasi ini (lihat `encrypt_with_key` — tanpa ini, folder
        // berisi puluhan file membekukan UI puluhan detik).
        let rng = ring::rand::SystemRandom::new();
        let mut salt = [0u8; SALT_SIZE];
        rng.fill(&mut salt)
            .map_err(|_| "Gagal membuat salt acak".to_string())?;
        let key = derive_key(password, &salt);
        let mut report = LockerReport::default();
        for f in files {
            if is_dma_file(&f) {
                continue; // sudah terkunci — lewati, bukan gagal
            }
            match lock_file_with_key(&f, &key, &salt) {
                Ok(_) => report.ok += 1,
                Err(e) => report.failed.push((file_label(&f), e)),
            }
        }
        Ok(report)
    } else {
        Err(format!("{} tidak ditemukan", path.display()))
    }
}

/// Buka satu path (file `.dma` atau folder berisi `.dma`). Password
/// salah → semua gagal, semua `.dma` tetap utuh.
pub fn unlock_path(path: &Path, password: &str) -> Result<LockerReport, String> {
    if password.is_empty() {
        return Err("Password tidak boleh kosong".to_string());
    }
    if path.is_file() {
        if !is_dma_file(path) {
            return Err(format!("{} bukan file .dma", path.display()));
        }
        match unlock_file(path, password) {
            Ok(_) => Ok(LockerReport { ok: 1, failed: vec![] }),
            Err(e) => Ok(LockerReport {
                ok: 0,
                failed: vec![(file_label(path), e)],
            }),
        }
    } else if path.is_dir() {
        let mut files = Vec::new();
        collect_files(path, &mut files);
        // Cache kunci per salt: file yang dikunci dalam satu operasi
        // berbagi salt yang sama (lihat `lock_path`), jadi derivasi
        // PBKDF2 hanya sekali per salt berbeda, bukan per file.
        let mut keys: std::collections::HashMap<[u8; SALT_SIZE], [u8; 32]> =
            std::collections::HashMap::new();
        let mut report = LockerReport::default();
        for f in files {
            if !is_dma_file(&f) {
                continue;
            }
            let blob = match std::fs::read(&f) {
                Ok(b) => b,
                Err(e) => {
                    report
                        .failed
                        .push((file_label(&f), format!("Gagal membaca {}: {}", f.display(), e)));
                    continue;
                }
            };
            let r = (|| -> Result<PathBuf, String> {
                let salt = salt_of(&blob)
                    .ok_or_else(|| "File rusak: header bukan DMA2".to_string())?;
                let key = match keys.get(&salt) {
                    Some(k) => *k,
                    None => {
                        let k = derive_key(password, &salt);
                        keys.insert(salt, k);
                        k
                    }
                };
                unlock_file_with_key(&f, &blob, &key)
            })();
            match r {
                Ok(_) => report.ok += 1,
                Err(e) => report.failed.push((file_label(&f), e)),
            }
        }
        Ok(report)
    } else {
        Err(format!("{} tidak ditemukan", path.display()))
    }
}

fn file_label(path: &Path) -> String {
    path.file_name()
        .map(|n| n.to_string_lossy().into_owned())
        .unwrap_or_else(|| path.display().to_string())
}

#[cfg(test)]
mod tests {
    use super::*;
    use std::sync::atomic::{AtomicU64, Ordering};

    static COUNTER: AtomicU64 = AtomicU64::new(0);

    fn test_dir(tag: &str) -> PathBuf {
        let n = COUNTER.fetch_add(1, Ordering::SeqCst);
        let d = std::env::temp_dir().join(format!(
            "bmachine-locker-test-{}-{}-{}",
            std::process::id(),
            n,
            tag
        ));
        let _ = std::fs::remove_dir_all(&d);
        std::fs::create_dir_all(&d).unwrap();
        d
    }

    #[test]
    fn encrypt_decrypt_round_trip() {
        let data = b"foto sekolah pas foto, data biner \x00\x01\x02 acak";
        let blob = encrypt_bytes(data, "rahasia123").unwrap();
        assert_eq!(&blob[..4], b"DMA2");
        assert_eq!(decrypt_bytes(&blob, "rahasia123").unwrap(), data);
    }

    #[test]
    fn wrong_password_rejected_and_blob_untouched() {
        let data = b"isi penting";
        let blob = encrypt_bytes(data, "benar").unwrap();
        let before = blob.clone();
        let err = decrypt_bytes(&blob, "salah").unwrap_err();
        assert!(err.contains("Password salah") || err.contains("rusak"));
        assert_eq!(blob, before, ".dma tidak boleh berubah saat gagal");
    }

    #[test]
    fn corrupt_blob_rejected() {
        // Header rusak.
        let mut blob = encrypt_bytes(b"abc", "pw").unwrap();
        blob[0] = b'X';
        assert!(decrypt_bytes(&blob, "pw").is_err());
        // Terpotong.
        let blob = encrypt_bytes(b"abc", "pw").unwrap();
        assert!(decrypt_bytes(&blob[..10], "pw").is_err());
        // Ciphertext diacak (tag GCM gagal).
        let mut blob = encrypt_bytes(b"abc", "pw").unwrap();
        let n = blob.len();
        blob[n - 1] ^= 0xFF;
        assert!(decrypt_bytes(&blob, "pw").is_err());
        // Password kosong ditolak.
        assert!(encrypt_bytes(b"abc", "").is_err());
        assert!(decrypt_bytes(&blob, "").is_err());
    }

    #[test]
    fn lock_unlock_single_file() {
        let d = test_dir("file");
        let f = d.join("foto.jpg");
        std::fs::write(&f, b"JPEGDATA-12345").unwrap();
        let dma = lock_file(&f, "pw123").unwrap();
        assert!(dma.exists(), ".dma harus ada setelah lock");
        assert!(!f.exists(), "asli harus sudah ke Trash");
        // .dma bisa didekripsi balik.
        let back = decrypt_bytes(&std::fs::read(&dma).unwrap(), "pw123").unwrap();
        assert_eq!(back, b"JPEGDATA-12345");
        // Unlock dengan password salah: ditolak, .dma utuh.
        let before = std::fs::read(&dma).unwrap();
        assert!(unlock_file(&dma, "salah").is_err());
        assert_eq!(std::fs::read(&dma).unwrap(), before);
        assert!(!f.exists());
        // Unlock dengan password benar: asli kembali, .dma hilang.
        let orig = unlock_file(&dma, "pw123").unwrap();
        assert_eq!(orig, f);
        assert_eq!(std::fs::read(&f).unwrap(), b"JPEGDATA-12345");
        assert!(!dma.exists());
        let _ = std::fs::remove_dir_all(&d);
    }

    #[test]
    fn lock_folder_one_derivation_shared_salt() {
        // Lock folder: semua .dma berbagi salt yang sama (satu
        // derivasi PBKDF2 untuk semua file) dan tetap bisa dibuka
        // satu per satu maupun sekaligus.
        let d = test_dir("folder-salt");
        std::fs::write(d.join("a.jpg"), b"A").unwrap();
        std::fs::write(d.join("b.png"), b"B").unwrap();
        std::fs::write(d.join("c.psd"), b"C").unwrap();
        let rep = lock_path(&d, "pw").unwrap();
        assert_eq!(rep.ok, 3);
        let blobs: Vec<Vec<u8>> = ["a.jpg.dma", "b.png.dma", "c.psd.dma"]
            .iter()
            .map(|n| std::fs::read(d.join(n)).unwrap())
            .collect();
        let salts: Vec<[u8; SALT_SIZE]> =
            blobs.iter().map(|b| salt_of(b).unwrap()).collect();
        assert_eq!(salts[0], salts[1]);
        assert_eq!(salts[0], salts[2]);
        // Nonce berbeda → ciphertext berbeda walau kunci sama.
        assert_ne!(blobs[0], blobs[1]);
        // Unlock folder sekaligus: semua kembali.
        let rep = unlock_path(&d, "pw").unwrap();
        assert_eq!(rep.ok, 3);
        assert_eq!(std::fs::read(d.join("a.jpg")).unwrap(), b"A");
        assert_eq!(std::fs::read(d.join("b.png")).unwrap(), b"B");
        assert_eq!(std::fs::read(d.join("c.psd")).unwrap(), b"C");
        let _ = std::fs::remove_dir_all(&d);
    }

    #[test]
    fn lock_folder_skips_dma_and_reports() {
        let d = test_dir("folder");
        let sub = d.join("sub");
        std::fs::create_dir_all(&sub).unwrap();
        std::fs::write(d.join("a.jpg"), b"A").unwrap();
        std::fs::write(sub.join("b.png"), b"B").unwrap();
        std::fs::write(d.join("sudah.dma"), b"palsu-bukan-dma").unwrap();
        let rep = lock_path(&d, "pw").unwrap();
        assert_eq!(rep.ok, 2);
        assert!(rep.failed.is_empty());
        assert!(d.join("a.jpg.dma").exists());
        assert!(sub.join("b.png.dma").exists());
        assert!(d.join("sudah.dma").exists(), ".dma lama dilewati, bukan dihapus");
        assert_eq!(count_dma_files(&d), 3);
        // Unlock folder dengan password salah: semua gagal, semua utuh.
        let rep = unlock_path(&d, "salah").unwrap();
        assert_eq!(rep.ok, 0);
        assert_eq!(rep.failed.len(), 3, "3 .dma gagal semua");
        assert!(d.join("a.jpg.dma").exists());
        // Unlock benar: 2 yang asli kembali (sudah.dma palsu gagal — bukan
        // format DMA2 — dan tetap utuh).
        let rep = unlock_path(&d, "pw").unwrap();
        assert_eq!(rep.ok, 2);
        assert_eq!(rep.failed.len(), 1);
        assert_eq!(std::fs::read(d.join("a.jpg")).unwrap(), b"A");
        assert_eq!(std::fs::read(sub.join("b.png")).unwrap(), b"B");
        assert!(d.join("sudah.dma").exists(), ".dma palsu tetap utuh");
        let _ = std::fs::remove_dir_all(&d);
    }
}
