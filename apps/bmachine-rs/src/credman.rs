//! Kredensial Trello di Windows Credential Manager (paritas C#).
//!
//! C# `DatabaseService.IsTrelloSecret` mengalihkan `Trello.ApiKey` /
//! `Trello.Token` KELUAR dari SQLite ke vault OS
//! (`BMachine.Core/Security/PlatformCredentialStore.cs`,
//! `WindowsCredentialStore`): target `BMachine/{key}` (atau
//! `BMachine/{scope}/{key}` bila env `BMACHINE_CREDENTIAL_SCOPE`
//! diset — dev scope), GenericCredential, blob UTF-8 (maks 5120
//! byte), Persist LocalMachine, UserName "BMachine".
//!
//! Port selama ini HANYA membaca DB — jadi di Windows ia tidak pernah
//! bisa melihat kredensial yang disimpan aplikasi C# (DB asli abeng
//! tidak punya baris `Trello.ApiKey`/`Trello.Token` sama sekali).
//! Modul ini menutup gap itu: baca CredMgr dulu, fallback DB.
//!
//! Implementasi FFI mentah (`CredReadW`/`CredWriteW`/`CredDeleteW`/
//! `CredFree` dari Advapi32) TANPA crate baru — `windows-sys` tidak
//! ada di cache offline (pola sama seperti `fullscreen.rs`).
//! Di luar Windows semua fungsi mengembalikan "tidak ada" / error
//! — pemanggil memakai DB sebagai satu-satunya sumber.

/// true bila kunci ini secret Trello (C# `IsTrelloSecret` — case-insensitive).
pub fn is_trello_secret(key: &str) -> bool {
    key.eq_ignore_ascii_case("Trello.ApiKey") || key.eq_ignore_ascii_case("Trello.Token")
}

/// Target vault untuk satu kunci (paritas C# `Target()`).
pub fn credential_target(key: &str) -> String {
    let scope = std::env::var("BMACHINE_CREDENTIAL_SCOPE")
        .unwrap_or_default()
        .trim()
        .to_string();
    if scope.is_empty() {
        format!("BMachine/{}", key)
    } else {
        format!("BMachine/{}/{}", scope, key)
    }
}

/// Baca satu secret dari vault OS. Di luar Windows → None.
pub fn read_secret(key: &str) -> Option<String> {
    #[cfg(target_os = "windows")]
    {
        imp::read_secret(key)
    }
    #[cfg(not(target_os = "windows"))]
    {
        let _ = key;
        None
    }
}

/// Tulis satu secret ke vault OS (timpa bila sudah ada).
/// Di luar Windows → Err (pemanggil memakai DB).
pub fn write_secret(key: &str, value: &str) -> Result<(), String> {
    #[cfg(target_os = "windows")]
    {
        imp::write_secret(key, value)
    }
    #[cfg(not(target_os = "windows"))]
    {
        let _ = (key, value);
        Err("Credential Manager hanya tersedia di Windows".to_string())
    }
}

/// Hapus satu secret dari vault OS (tidak ada = sukses, paritas C#).
/// Di luar Windows → Ok (tidak ada yang dihapus).
pub fn delete_secret(key: &str) -> Result<(), String> {
    #[cfg(target_os = "windows")]
    {
        imp::delete_secret(key)
    }
    #[cfg(not(target_os = "windows"))]
    {
        let _ = key;
        Ok(())
    }
}

/// Decode blob kredensial: UTF-8 dulu (yang ditulis C#); bila gagal,
/// coba UTF-16LE (blob lama / ditulis tool lain) — fungsi murni,
/// di-unit-test supaya perilaku decode tidak bergantung OS.
pub fn decode_credential_blob(bytes: &[u8]) -> Option<String> {
    // Kredensial (API key / token) tidak pernah mengandung NUL —
    // blob UTF-16LE yang "lolos" sebagai UTF-8 (byte 0x00 = NUL
    // valid di UTF-8) harus ditolak supaya jatuh ke cabang UTF-16.
    if let Ok(s) = std::str::from_utf8(bytes) {
        if !s.contains('\0') {
            return Some(s.to_string());
        }
    }
    if bytes.len() >= 2 && bytes.len() % 2 == 0 {
        let units: Vec<u16> = bytes
            .chunks_exact(2)
            .map(|c| u16::from_le_bytes([c[0], c[1]]))
            .collect();
        if let Ok(s) = String::from_utf16(&units) {
            // Hanya terima bila hasilnya masuk akal (tanpa NUL di
            // tengah — blob UTF-8 acak tidak boleh lolos sebagai
            // UTF-16).
            if !s.contains('\0') {
                return Some(s);
            }
        }
    }
    None
}

#[cfg(target_os = "windows")]
mod imp {
    use super::{credential_target, decode_credential_blob};
    use std::ffi::c_void;
    use std::os::windows::ffi::OsStrExt;

    const CRED_TYPE_GENERIC: u32 = 1;
    const CRED_PERSIST_LOCAL_MACHINE: u32 = 2;
    const ERROR_NOT_FOUND: u32 = 1168;
    /// Batas blob C# (5120 byte) — di atas itu C# menolak menulis.
    const MAX_BLOB_BYTES: usize = 5120;

    #[repr(C)]
    struct Credential {
        flags: u32,
        cred_type: u32,
        target_name: *mut u16,
        comment: *mut u16,
        last_written_low: u32,
        last_written_high: u32,
        credential_blob_size: u32,
        credential_blob: *mut u8,
        persist: u32,
        attribute_count: u32,
        attributes: *mut c_void,
        target_alias: *mut u16,
        user_name: *mut u16,
    }

    #[link(name = "advapi32")]
    unsafe extern "C" {
        fn CredReadW(
            target_name: *const u16,
            cred_type: u32,
            flags: u32,
            credential: *mut *mut Credential,
        ) -> i32;
        fn CredWriteW(credential: *const Credential, flags: u32) -> i32;
        fn CredDeleteW(target_name: *const u16, cred_type: u32, flags: u32) -> i32;
        fn CredFree(buffer: *mut c_void);
    }

    fn to_wide(s: &str) -> Vec<u16> {
        std::ffi::OsStr::new(s)
            .encode_wide()
            .chain(std::iter::once(0))
            .collect()
    }

    pub fn read_secret(key: &str) -> Option<String> {
        let target = to_wide(&credential_target(key));
        let mut out: *mut Credential = std::ptr::null_mut();
        let ok = unsafe { CredReadW(target.as_ptr(), CRED_TYPE_GENERIC, 0, &mut out) };
        if ok == 0 || out.is_null() {
            return None;
        }
        let result = unsafe {
            let cred = &*out;
            let size = cred.credential_blob_size as usize;
            if size == 0 || size > MAX_BLOB_BYTES || cred.credential_blob.is_null() {
                None
            } else {
                let bytes =
                    std::slice::from_raw_parts(cred.credential_blob, size);
                decode_credential_blob(bytes)
            }
        };
        unsafe { CredFree(out as *mut c_void) };
        result
    }

    pub fn write_secret(key: &str, value: &str) -> Result<(), String> {
        let blob = value.as_bytes();
        if blob.len() > MAX_BLOB_BYTES {
            return Err(format!(
                "Kredensial melebihi batas Credential Manager ({} byte)",
                MAX_BLOB_BYTES
            ));
        }
        let target = to_wide(&credential_target(key));
        let user = to_wide("BMachine");
        let mut blob_buf: Vec<u8> = blob.to_vec();
        if blob_buf.is_empty() {
            blob_buf.push(0);
        }
        let cred = Credential {
            flags: 0,
            cred_type: CRED_TYPE_GENERIC,
            target_name: target.as_ptr() as *mut u16,
            comment: std::ptr::null_mut(),
            last_written_low: 0,
            last_written_high: 0,
            credential_blob_size: blob.len() as u32,
            credential_blob: blob_buf.as_mut_ptr(),
            persist: CRED_PERSIST_LOCAL_MACHINE,
            attribute_count: 0,
            attributes: std::ptr::null_mut(),
            target_alias: std::ptr::null_mut(),
            user_name: user.as_ptr() as *mut u16,
        };
        let ok = unsafe { CredWriteW(&cred, 0) };
        // Hapus isi blob dari memori (paritas C# yang meng-nol-kan buffer).
        for b in blob_buf.iter_mut() {
            *b = 0;
        }
        if ok == 0 {
            return Err("Gagal menyimpan kredensial ke Windows Credential Manager".to_string());
        }
        Ok(())
    }

    pub fn delete_secret(key: &str) -> Result<(), String> {
        let target = to_wide(&credential_target(key));
        let ok = unsafe { CredDeleteW(target.as_ptr(), CRED_TYPE_GENERIC, 0) };
        if ok == 0 {
            let err = unsafe { windows_last_error() };
            if err == ERROR_NOT_FOUND {
                return Ok(());
            }
            return Err(
                "Gagal menghapus kredensial dari Windows Credential Manager".to_string(),
            );
        }
        Ok(())
    }

    #[link(name = "kernel32")]
    unsafe extern "C" {
        fn GetLastError() -> u32;
    }

    unsafe fn windows_last_error() -> u32 {
        GetLastError()
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    // Env var proses-global: dua tes scope ini harus jalan
    // berurutan (tes Rust paralel → race bila satu set "dev"
    // sementara yang lain membaca tanpa scope).
    static ENV_LOCK: std::sync::Mutex<()> = std::sync::Mutex::new(());

    fn env_guard() -> std::sync::MutexGuard<'static, ()> {
        ENV_LOCK.lock().unwrap_or_else(|e| e.into_inner())
    }

    #[test]
    fn target_without_scope() {
        let _g = env_guard();
        unsafe { std::env::remove_var("BMACHINE_CREDENTIAL_SCOPE") };
        assert_eq!(credential_target("Trello.ApiKey"), "BMachine/Trello.ApiKey");
        assert_eq!(credential_target("Trello.Token"), "BMachine/Trello.Token");
    }

    #[test]
    fn target_with_scope() {
        let _g = env_guard();
        unsafe { std::env::set_var("BMACHINE_CREDENTIAL_SCOPE", "dev") };
        assert_eq!(
            credential_target("Trello.ApiKey"),
            "BMachine/dev/Trello.ApiKey"
        );
        unsafe { std::env::remove_var("BMACHINE_CREDENTIAL_SCOPE") };
    }

    #[test]
    fn decode_utf8_blob() {
        assert_eq!(
            decode_credential_blob(b"abc123TOKEN"),
            Some("abc123TOKEN".to_string())
        );
        assert_eq!(decode_credential_blob(b""), Some(String::new()));
    }

    #[test]
    fn decode_utf16le_fallback() {
        // "AB" sebagai UTF-16LE.
        let bytes: Vec<u8> = vec![0x41, 0x00, 0x42, 0x00];
        assert_eq!(decode_credential_blob(&bytes), Some("AB".to_string()));
        // Blob acak bukan UTF-8 valid & bukan UTF-16 bersih → None.
        assert_eq!(decode_credential_blob(&[0xff, 0xfe, 0x00]), None);
    }

    #[test]
    fn is_trello_secret_matches_case_insensitive() {
        assert!(is_trello_secret("Trello.ApiKey"));
        assert!(is_trello_secret("trello.token"));
        assert!(!is_trello_secret("Trello.EditingListId"));
    }

    #[test]
    #[cfg(not(target_os = "windows"))]
    fn non_windows_read_returns_none() {
        assert_eq!(read_secret("Trello.ApiKey"), None);
        assert!(write_secret("Trello.ApiKey", "x").is_err());
        assert!(delete_secret("Trello.ApiKey").is_ok());
    }
}
