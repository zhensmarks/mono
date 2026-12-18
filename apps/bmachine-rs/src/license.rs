// ============================================================
// Lisensi tema Sakuga — validasi OFFLINE, machine-bound
// (abeng, 29 Nov 09:30 + koreksi 09:33 + kode admin 09:34).
//
// Alur: pembeli bayar (QRIS/transfer, manual) → kirim "ID
// Komputer Saya" ke abeng → abeng generate kode khusus ID itu
// (tools/license-gen/) → pembeli masukkan kode di Settings →
// Tema → Sakuga kebuka permanen (DB `License.Sakuga`).
//
// Kode PEMBELI — `SAKUGA-XXXX-XXXX-XXXX` (12 karakter
// Crockford base32, tanpa I/L/O/U supaya gampang diketik):
//   - 4 karakter pertama = sidik jari mesin: 20 bit pertama
//     SHA256(machine_id ternormalisasi). Dipakai untuk membedakan
//     "kode untuk komputer lain" dari "kode salah".
//   - 8 karakter berikutnya = tag: 40 bit pertama
//     HMAC-SHA256(secret, "sakuga-license-v1:" + machine_id).
//   Validasi: sidik jari cocok → tag cocok → diterima. Sidik
//   jari beda → WrongMachine ("Kode ini untuk komputer lain").
//   Tag beda → WrongCode.
//
// Kode ADMIN — `SAKUGA-ADMIN-XXXX-XXXX` (8 karakter tag):
//   tag = 40 bit pertama HMAC-SHA256(secret,
//   "sakuga-license-admin-v1"). TIDAK terikat machine ID —
//   membuka Sakuga di komputer mana saja, khusus abeng (dev +
//   testing + demo). Domain pesan ("...-admin-v1") memisahkan
//   admin dari pembeli: kode pembeli tidak bisa dipakai sebagai
//   kode admin dan sebaliknya. NILAI kode admin TIDAK BOLEH
//   ditulis di repo/log/screenshot/UI — hanya format + cara
//   kerja yang didokumentasikan.
//
// Keamanan — JUJUR: HMAC itu simetris, secret verifikasi ADA di
// binary (harus, karena validasi offline). Ini cukup untuk
// cegah pemalsuan kasual + bagi-bagi kode (machine-bound), tapi
// BUKAN anti-bajak sempurna: siapa pun yang mengekstrak secret
// dari binary bisa generate kode. Itu batasan yang diterima
// abeng (bukan DRM enterprise). Secret WAJIB diganti sebelum
// rilis: set env `BMACHINE_LICENSE_SECRET` saat build (dan nilai
// yang sama saat menjalankan generator). Mengganti secret
// membatalkan SEMUA kode yang sudah diterbitkan (pembeli +
// admin) — jadi ganti sekali, sebelum rilis, lalu jangan diubah.
// ============================================================

use sha2::{Digest, Sha256};

use crate::db::DatabaseService;
use crate::machine_id::normalize_machine_id;

/// Kunci DB: "1" bila Sakuga aktif.
pub const LICENSE_KEY: &str = "License.Sakuga";
/// Kunci DB: kode yang dipakai aktivasi (untuk validasi ulang
/// saat startup + dukungan; hanya di DB lokal, tidak pernah
/// ditampilkan di UI/log).
pub const LICENSE_CODE_KEY: &str = "License.Sakuga.Code";
/// Kunci DB: "buyer" | "admin".
pub const LICENSE_KIND_KEY: &str = "License.Sakuga.Kind";

/// Secret default — PLACEHOLDER, WAJIB diganti abeng sebelum
/// rilis (env `BMACHINE_LICENSE_SECRET` saat build). Generator
/// (tools/license-gen/) memakai default yang sama bila env
/// tidak diset, supaya build dev + generator cocok.
pub const DEFAULT_LICENSE_SECRET: &str =
    "P0Aj7Dn3f2pYGMXOFzNEuNyzqhz8Qa3kaDz4jvBavxnfZ4Zw";

/// Secret aktif: env build-time, fallback placeholder.
pub fn license_secret() -> String {
    match option_env!("BMACHINE_LICENSE_SECRET") {
        Some(s) if !s.is_empty() => s.to_string(),
        _ => DEFAULT_LICENSE_SECRET.to_string(),
    }
}

/// Jenis lisensi yang berhasil divalidasi.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum LicenseKind {
    Buyer,
    Admin,
}

impl LicenseKind {
    pub fn as_str(&self) -> &'static str {
        match self {
            LicenseKind::Buyer => "buyer",
            LicenseKind::Admin => "admin",
        }
    }

    pub fn from_str(s: &str) -> Option<Self> {
        match s {
            "buyer" => Some(LicenseKind::Buyer),
            "admin" => Some(LicenseKind::Admin),
            _ => None,
        }
    }
}

/// Alasan penolakan kode.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum LicenseError {
    /// Format salah (panjang/karakter/prefix tidak cocok).
    InvalidFormat,
    /// Format benar, tapi tanda tangan tidak cocok.
    WrongCode,
    /// Kode valid, tapi untuk komputer lain (sidik jari beda).
    WrongMachine,
    /// Kode pembeli tapi ID komputer ini tidak bisa dibaca.
    NoMachineId,
}

impl LicenseError {
    /// Pesan untuk user (toast).
    pub fn message(&self) -> &'static str {
        match self {
            LicenseError::InvalidFormat => {
                "Format kode salah — pakai format SAKUGA-XXXX-XXXX-XXXX"
            }
            LicenseError::WrongCode => {
                "Kode lisensi tidak valid — periksa lagi kodenya"
            }
            LicenseError::WrongMachine => {
                "Kode ini untuk komputer lain — minta kode baru untuk ID komputer ini"
            }
            LicenseError::NoMachineId => {
                "ID komputer tidak bisa dibaca — aktivasi tidak bisa dilakukan"
            }
        }
    }
}

// ---------- HMAC-SHA256 (hand-rolled di atas crate sha2) ----------

/// HMAC-SHA256 (RFC 2104). `sha2` sudah dependensi app, jadi
/// tidak perlu crate `hmac` baru.
pub fn hmac_sha256(key: &[u8], msg: &[u8]) -> [u8; 32] {
    // Kunci > 64 byte di-hash dulu; < 64 byte di-pad nol.
    let mut k = [0u8; 64];
    if key.len() > 64 {
        let h = Sha256::digest(key);
        k[..32].copy_from_slice(&h);
    } else {
        k[..key.len()].copy_from_slice(key);
    }
    let mut ipad = [0x36u8; 64];
    let mut opad = [0x5cu8; 64];
    for i in 0..64 {
        ipad[i] ^= k[i];
        opad[i] ^= k[i];
    }
    let mut inner = Sha256::new();
    inner.update(ipad);
    inner.update(msg);
    let inner_hash = inner.finalize();
    let mut outer = Sha256::new();
    outer.update(opad);
    outer.update(inner_hash);
    outer.finalize().into()
}

// ---------- Crockford base32 (tanpa I/L/O/U) ----------

const CROCKFORD: &[u8; 32] = b"0123456789ABCDEFGHJKMNPQRSTVWXYZ";

fn is_crockford(c: char) -> bool {
    c.is_ascii_alphanumeric() && CROCKFORD.contains(&(c as u8))
}

/// Encode `nbits` pertama (kelipatan 5) dari `bytes` sebagai
/// karakter Crockford, big-endian.
pub fn crockford_bits(bytes: &[u8], nbits: usize) -> String {
    debug_assert_eq!(nbits % 5, 0);
    let mut out = String::with_capacity(nbits / 5);
    let mut acc: u32 = 0;
    let mut acc_bits: u32 = 0;
    let mut emitted = 0;
    for &b in bytes {
        acc = (acc << 8) | b as u32;
        acc_bits += 8;
        while acc_bits >= 5 && emitted < nbits / 5 {
            let shift = acc_bits - 5;
            let idx = ((acc >> shift) & 0x1F) as usize;
            out.push(CROCKFORD[idx] as char);
            emitted += 1;
            acc_bits -= 5;
            acc &= (1 << acc_bits) - 1;
        }
    }
    out
}

/// Bandingkan dua string tanpa early-exit (hindari bocor lewat
/// timing — murah, tanpa crate `subtle`).
fn ct_equal(a: &str, b: &str) -> bool {
    let ab = a.as_bytes();
    let bb = b.as_bytes();
    if ab.len() != bb.len() {
        return false;
    }
    let mut diff: u8 = 0;
    for i in 0..ab.len() {
        diff |= ab[i] ^ bb[i];
    }
    diff == 0
}

// ---------- Kode pembeli ----------

/// Sidik jari mesin: 4 karakter = 20 bit pertama
/// SHA256(machine_id ternormalisasi).
pub fn machine_fingerprint(machine_id_norm: &str) -> String {
    let h = Sha256::digest(machine_id_norm.as_bytes());
    crockford_bits(&h, 20)
}

/// Tag pembeli: 8 karakter = 40 bit pertama HMAC(secret,
/// "sakuga-license-v1:" + machine_id).
pub fn buyer_tag(secret: &str, machine_id_norm: &str) -> String {
    let msg = format!("sakuga-license-v1:{}", machine_id_norm);
    let tag = hmac_sha256(secret.as_bytes(), msg.as_bytes());
    crockford_bits(&tag, 40)
}

/// Kode pembeli lengkap untuk satu machine ID (tanpa strip —
/// pemformatan `SAKUGA-XXXX-XXXX-XXXX` dilakukan pemanggil).
pub fn buyer_code(secret: &str, machine_id_raw: &str) -> String {
    let mid = normalize_machine_id(machine_id_raw);
    format!("{}{}", machine_fingerprint(&mid), buyer_tag(secret, &mid))
}

// ---------- Kode admin ----------

/// Tag admin: 8 karakter = 40 bit pertama HMAC(secret,
/// "sakuga-license-admin-v1"). Tanpa machine ID.
pub fn admin_tag(secret: &str) -> String {
    let tag = hmac_sha256(secret.as_bytes(), b"sakuga-license-admin-v1");
    crockford_bits(&tag, 40)
}

/// Kode admin lengkap (tanpa strip).
pub fn admin_code(secret: &str) -> String {
    admin_tag(secret)
}

// ---------- Format ----------

/// Format kode pembeli untuk ditampilkan/diketik:
/// `SAKUGA-XXXX-XXXX-XXXX`.
pub fn format_buyer_code(code12: &str) -> String {
    let c: Vec<char> = code12.chars().collect();
    if c.len() != 12 {
        return code12.to_string();
    }
    format!(
        "SAKUGA-{}-{}-{}",
        c[0..4].iter().collect::<String>(),
        c[4..8].iter().collect::<String>(),
        c[8..12].iter().collect::<String>()
    )
}

/// Format kode admin: `SAKUGA-ADMIN-XXXX-XXXX`.
pub fn format_admin_code(tag8: &str) -> String {
    let c: Vec<char> = tag8.chars().collect();
    if c.len() != 8 {
        return tag8.to_string();
    }
    format!(
        "SAKUGA-ADMIN-{}-{}",
        c[0..4].iter().collect::<String>(),
        c[4..8].iter().collect::<String>()
    )
}

/// Normalisasi input user: huruf besar, buang strip + spasi.
pub fn normalize_code(raw: &str) -> String {
    raw.chars()
        .filter(|c| *c != '-' && !c.is_whitespace())
        .flat_map(|c| c.to_uppercase())
        .collect()
}

// ---------- Validasi ----------

/// Validasi satu kode terhadap machine ID komputer ini
/// (mentah — dinormalisasi di dalam). Admin tidak butuh
/// machine ID; pembeli butuh (None/kosong → NoMachineId).
pub fn validate_license(
    code_raw: &str,
    machine_id_raw: &str,
) -> Result<LicenseKind, LicenseError> {
    validate_license_with_secret(code_raw, machine_id_raw, &license_secret())
}

/// Sama seperti `validate_license`, tapi secret disuntik
/// (untuk unit test — app selalu pakai `license_secret()`).
pub fn validate_license_with_secret(
    code_raw: &str,
    machine_id_raw: &str,
    secret: &str,
) -> Result<LicenseKind, LicenseError> {
    let code = normalize_code(code_raw);
    // Admin dulu — "SAKUGAADMIN" juga berawalan "SAKUGA".
    if let Some(rest) = code.strip_prefix("SAKUGAADMIN") {
        if rest.len() != 8 || !rest.chars().all(is_crockford) {
            return Err(LicenseError::InvalidFormat);
        }
        if ct_equal(rest, &admin_tag(secret)) {
            return Ok(LicenseKind::Admin);
        }
        return Err(LicenseError::WrongCode);
    }
    if let Some(rest) = code.strip_prefix("SAKUGA") {
        if rest.len() != 12 || !rest.chars().all(is_crockford) {
            return Err(LicenseError::InvalidFormat);
        }
        let mid = normalize_machine_id(machine_id_raw);
        if mid.is_empty() {
            return Err(LicenseError::NoMachineId);
        }
        // Sidik jari dulu — supaya pesan "komputer lain" bisa
        // dibedakan dari "kode salah".
        let (fp, tag) = rest.split_at(4);
        if !ct_equal(fp, &machine_fingerprint(&mid)) {
            return Err(LicenseError::WrongMachine);
        }
        if ct_equal(tag, &buyer_tag(secret, &mid)) {
            return Ok(LicenseKind::Buyer);
        }
        return Err(LicenseError::WrongCode);
    }
    Err(LicenseError::InvalidFormat)
}

// ---------- Penyimpanan DB ----------

/// Apakah Sakuga sedang aktif (DB `License.Sakuga` = "1")?
pub fn is_licensed(db: &DatabaseService) -> bool {
    db.get(LICENSE_KEY)
        .map(|v| crate::theme::unquote(&v) == "1")
        .unwrap_or(false)
}

/// Simpan aktivasi ke DB (dipanggil setelah validasi lolos).
/// `code_raw` disimpan apa adanya (untuk validasi ulang saat
/// startup); hanya di DB lokal, tidak pernah ditampilkan.
pub fn store_license(
    db: &mut DatabaseService,
    code_raw: &str,
    kind: LicenseKind,
) {
    let _ = db.set(LICENSE_KEY, "1", "String");
    let _ = db.set(LICENSE_CODE_KEY, code_raw, "String");
    let _ = db.set(LICENSE_KIND_KEY, kind.as_str(), "String");
}

/// Hapus aktivasi (dipanggil bila validasi ulang startup gagal
/// — mis. kode pembeli dipakai di komputer lain setelah DB
/// disalin).
pub fn clear_license(db: &mut DatabaseService) {
    let _ = db.set(LICENSE_KEY, "0", "String");
    let _ = db.set(LICENSE_CODE_KEY, "", "String");
    let _ = db.set(LICENSE_KIND_KEY, "", "String");
}

/// Validasi ulang lisensi tersimpan terhadap machine ID saat
/// ini. `true` = tetap aktif. Aturan:
/// - Tidak ada lisensi tersimpan → false.
/// - Kode tidak tersimpan (hanya flag "1" — DB lama) → true
///   (fail open: tidak bisa validasi ulang tanpa kode).
/// - Admin → validasi tag saja (tanpa mesin).
/// - Pembeli → butuh machine ID terbaca; bila ID tidak terbaca
///   → true (fail open: jangan cabut lisensi karena gagal baca
///   sesaat); bila kode tidak cocok → false (penelepon wajib
///   memanggil `clear_license`).
pub fn revalidate_stored(db: &DatabaseService, machine_id_raw: &str) -> bool {
    if !is_licensed(db) {
        return false;
    }
    let code = match db.get(LICENSE_CODE_KEY) {
        Some(v) => crate::theme::unquote(&v),
        None => return true,
    };
    if code.trim().is_empty() {
        return true;
    }
    let kind = db
        .get(LICENSE_KIND_KEY)
        .and_then(|v| LicenseKind::from_str(crate::theme::unquote(&v).as_str()));
    match kind {
        Some(LicenseKind::Admin) => {
            validate_license_with_secret(&code, "", &license_secret())
                == Ok(LicenseKind::Admin)
        }
        Some(LicenseKind::Buyer) => {
            if normalize_machine_id(machine_id_raw).is_empty() {
                return true;
            }
            validate_license(&code, machine_id_raw) == Ok(LicenseKind::Buyer)
        }
        // Jenis tidak dikenal (DB lama/rusak) → validasi sebagai
        // pembeli; admin lama tanpa jenis ikut jalur ini dan akan
        // gagal — abeng aktivasi ulang dengan kode baru.
        None => {
            if normalize_machine_id(machine_id_raw).is_empty() {
                return true;
            }
            validate_license(&code, machine_id_raw) == Ok(LicenseKind::Buyer)
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    const TEST_SECRET: &str = "test-secret-jangan-dipakai-rilis";
    const MACHINE_A: &str = "AAAAAAAA-1111-2222-3333-444444444444";
    const MACHINE_B: &str = "BBBBBBBB-9999-8888-7777-666666666666";

    #[test]
    fn hmac_sha256_matches_rfc4231_test_case_1() {
        // RFC 4231 TC1: key = 20x 0x0b, data = "Hi There".
        let key = [0x0b_u8; 20];
        let tag = hmac_sha256(&key, b"Hi There");
        let hex: String = tag.iter().map(|b| format!("{:02x}", b)).collect();
        assert_eq!(
            hex,
            "b0344c61d8db38535ca8afceaf0bf12b881dc200c9833da726e9376c2e32cff7"
        );
    }

    #[test]
    fn crockford_bits_encodes_known_values() {
        // 0xFF 0xFF → 16 bit = "ZZZZ"? 0xFFFF = 11111 11111 11111 1
        // (15 bit pertama "ZZZ" + sisa). Pakai kasus pasti: 5 bit.
        assert_eq!(crockford_bits(&[0b11111000], 5), "Z");
        assert_eq!(crockford_bits(&[0b00000000], 5), "0");
        assert_eq!(crockford_bits(&[0b00001000], 5), "1");
        // Tanpa I/L/O/U dalam output.
        let h = Sha256::digest(b"test");
        let s = crockford_bits(&h, 40);
        assert_eq!(s.len(), 8);
        assert!(s.chars().all(|c| is_crockford(c) && !"ILOU".contains(c)));
    }

    #[test]
    fn buyer_code_valid_for_own_machine() {
        let code = format_buyer_code(&buyer_code(TEST_SECRET, MACHINE_A));
        assert_eq!(
            validate_license_with_secret(&code, MACHINE_A, TEST_SECRET),
            Ok(LicenseKind::Buyer)
        );
        // Huruf kecil + tanpa strip tetap diterima.
        let lower = code.to_lowercase().replace('-', "");
        assert_eq!(
            validate_license_with_secret(&lower, MACHINE_A, TEST_SECRET),
            Ok(LicenseKind::Buyer)
        );
        // ID dengan/tanpa strip dianggap sama.
        assert_eq!(
            validate_license_with_secret(
                &code,
                "aaaaaaaa111122223333444444444444",
                TEST_SECRET
            ),
            Ok(LicenseKind::Buyer)
        );
    }

    #[test]
    fn buyer_code_rejected_on_other_machine() {
        let code = format_buyer_code(&buyer_code(TEST_SECRET, MACHINE_A));
        assert_eq!(
            validate_license_with_secret(&code, MACHINE_B, TEST_SECRET),
            Err(LicenseError::WrongMachine)
        );
    }

    #[test]
    fn buyer_code_tampered_tag_rejected() {
        let code = buyer_code(TEST_SECRET, MACHINE_A);
        // Ubah satu karakter TAG (posisi terakhir).
        let mut chars: Vec<char> = format_buyer_code(&code).chars().collect();
        let last = chars.len() - 1;
        chars[last] = if chars[last] == '0' { '1' } else { '0' };
        let tampered: String = chars.into_iter().collect();
        assert_eq!(
            validate_license_with_secret(&tampered, MACHINE_A, TEST_SECRET),
            Err(LicenseError::WrongCode)
        );
    }

    #[test]
    fn wrong_format_rejected() {
        for bad in [
            "",
            "SAKUGA",
            "SAKUGA-XXXX",
            "SAKUGA-XXXX-XXXX-XXX",   // 11 karakter
            "SAKUGA-XXXX-XXXX-XXXXX", // 13 karakter
            "SAKUGA-XXXX-XXXX-XXIX",  // mengandung I
            "SAKUGA-XXXX-XXXX-XXLX",  // mengandung L
            "SAKUGA-XXXX-XXXX-XXOX",  // mengandung O
            "HELLO-XXXX-XXXX-XXXX",
        ] {
            assert_eq!(
                validate_license_with_secret(bad, MACHINE_A, TEST_SECRET),
                Err(LicenseError::InvalidFormat),
                "kode {:?} harus InvalidFormat",
                bad
            );
        }
    }

    #[test]
    fn buyer_code_without_machine_id_rejected() {
        let code = format_buyer_code(&buyer_code(TEST_SECRET, MACHINE_A));
        assert_eq!(
            validate_license_with_secret(&code, "", TEST_SECRET),
            Err(LicenseError::NoMachineId)
        );
    }

    #[test]
    fn admin_code_valid_on_any_machine() {
        let code = format_admin_code(&admin_code(TEST_SECRET));
        assert!(code.starts_with("SAKUGA-ADMIN-"));
        for mid in [MACHINE_A, MACHINE_B, "", "komputer-lain-apa-saja"] {
            assert_eq!(
                validate_license_with_secret(&code, mid, TEST_SECRET),
                Ok(LicenseKind::Admin),
                "kode admin harus jalan di machine {:?}",
                mid
            );
        }
    }

    #[test]
    fn admin_code_tampered_rejected() {
        let code = admin_code(TEST_SECRET);
        let mut chars: Vec<char> = format_admin_code(&code).chars().collect();
        let last = chars.len() - 1;
        chars[last] = if chars[last] == '0' { '1' } else { '0' };
        let tampered: String = chars.into_iter().collect();
        assert_eq!(
            validate_license_with_secret(&tampered, MACHINE_A, TEST_SECRET),
            Err(LicenseError::WrongCode)
        );
        // Bentuk admin tapi panjang salah → format.
        assert_eq!(
            validate_license_with_secret("SAKUGA-ADMIN-XXXX", MACHINE_A, TEST_SECRET),
            Err(LicenseError::InvalidFormat)
        );
    }

    #[test]
    fn cross_check_with_python_generator() {
        // Vektor ini dibuat tools/license-gen/gen_license.py dengan
        // secret TEST yang sama — membuktikan implementasi Rust dan
        // Python cocok. (Secret TEST ini publik di kode tes; kode
        // rilis memakai secret lain.)
        assert_eq!(
            validate_license_with_secret(
                "SAKUGA-9QPJ-ZZTG-Z9EG",
                MACHINE_A,
                TEST_SECRET
            ),
            Ok(LicenseKind::Buyer)
        );
        assert_eq!(
            validate_license_with_secret(
                "SAKUGA-ADMIN-XMYD-9RWA",
                MACHINE_B,
                TEST_SECRET
            ),
            Ok(LicenseKind::Admin)
        );
    }

    #[test]
    fn buyer_and_admin_codes_never_collide() {
        // Kode pembeli tidak bisa lolos sebagai admin dan sebaliknya.
        let buyer = format_buyer_code(&buyer_code(TEST_SECRET, MACHINE_A));
        let admin = format_admin_code(&admin_code(TEST_SECRET));
        assert_ne!(buyer, admin);
        assert_eq!(
            validate_license_with_secret(&buyer, MACHINE_A, TEST_SECRET),
            Ok(LicenseKind::Buyer)
        );
        assert_eq!(
            validate_license_with_secret(&admin, MACHINE_A, TEST_SECRET),
            Ok(LicenseKind::Admin)
        );
    }

    #[test]
    fn error_messages_are_clear() {
        assert!(LicenseError::WrongMachine
            .message()
            .contains("komputer lain"));
        assert!(LicenseError::WrongCode.message().contains("tidak valid"));
        assert!(LicenseError::InvalidFormat
            .message()
            .contains("SAKUGA-XXXX-XXXX-XXXX"));
    }
}
