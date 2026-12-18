// ============================================================
// Machine ID — identitas unik komputer untuk lisensi Sakuga
// (abeng, 29 Nov 09:33: lisensi machine-bound, cegah kode
// dibagi-bagi). Dipakai `license.rs` untuk mengikat kode ke
// satu komputer.
//
// Pilihan sumber (tanpa dependensi baru, tanpa crate registry):
// - Windows: MachineGuid registry
//   `HKLM\SOFTWARE\Microsoft\Cryptography\MachineGuid` (sumber
//   utama — stabil, tidak berubah saat ganti hardware minor,
//   dibaca via FFI advapi32 mentah seperti `credman.rs`).
//   Fallback: serial volume C: via GetVolumeInformationW
//   (kernel32, satu call). Serial motherboard via WMI TIDAK
//   dipakai — butuh plumbing COM/WMI penuh (CoInitializeEx,
//   IWbemLocator, query, enumerasi) yang berat untuk FFI mentah;
//   volume serial cukup stabil sebagai fallback (hanya berubah
//   bila volume diformat ulang).
// - Linux (untuk testing + dev): `/etc/machine-id`.
// - Bila semua sumber gagal → None (lisensi TIDAK bisa
//   diaktivasi, tapi lisensi yang sudah aktif TIDAK dicabut
//   karena gagal baca sesaat — lihat `license::is_licensed`).
//
// `normalize_machine_id` — huruf kecil + buang semua karakter
// non-alfanumerik, supaya "AAAAAAAA-BBBB-..." dan
// "aaaaaaaabbbb..." dianggap sama (pembeli boleh kirim ID
// dengan/tanpa strip, huruf besar/kecil bebas).
// ============================================================

/// ID komputer (mentah, apa adanya dari sumber) + sumbernya,
/// untuk ditampilkan di UI ("ID Komputer Saya").
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct MachineId {
    /// Nilai mentah (mis. MachineGuid "xxxxxxxx-xxxx-...").
    pub raw: String,
    /// Sumber: "MachineGuid" | "VolumeSerial" | "machine-id".
    pub source: &'static str,
}

/// Normalisasi ID: lowercase + hanya [0-9a-z].
pub fn normalize_machine_id(raw: &str) -> String {
    raw.chars()
        .filter(|c| c.is_ascii_alphanumeric())
        .flat_map(|c| c.to_lowercase())
        .collect()
}

/// Baca ID komputer dari sumber platform. `None` bila semua
/// sumber gagal dibaca.
pub fn machine_id() -> Option<MachineId> {
    #[cfg(target_os = "windows")]
    {
        windows_machine_id()
    }
    #[cfg(not(target_os = "windows"))]
    {
        linux_machine_id()
    }
}

// ---------------- Linux ----------------

#[cfg(not(target_os = "windows"))]
fn linux_machine_id() -> Option<MachineId> {
    let raw = std::fs::read_to_string("/etc/machine-id").ok()?;
    let raw = raw.trim().to_string();
    if raw.is_empty() {
        return None;
    }
    Some(MachineId {
        raw,
        source: "machine-id",
    })
}

// ---------------- Windows ----------------

#[cfg(target_os = "windows")]
mod win {
    use std::ffi::c_void;
    use std::os::windows::ffi::OsStrExt;

    pub type Hkey = *mut c_void;

    pub const HKEY_LOCAL_MACHINE: Hkey = 0x8000_0002usize as Hkey;
    pub const KEY_READ: u32 = 0x0002_0019;
    pub const ERROR_SUCCESS: i32 = 0;

    #[link(name = "advapi32")]
    unsafe extern "C" {
        pub fn RegOpenKeyExW(
            hkey: Hkey,
            sub_key: *const u16,
            options: u32,
            sam_desired: u32,
            result: *mut Hkey,
        ) -> i32;
        pub fn RegQueryValueExW(
            hkey: Hkey,
            value_name: *const u16,
            reserved: *mut u32,
            value_type: *mut u32,
            data: *mut u8,
            data_len: *mut u32,
        ) -> i32;
        pub fn RegCloseKey(hkey: Hkey) -> i32;
    }

    #[link(name = "kernel32")]
    unsafe extern "C" {
        pub fn GetVolumeInformationW(
            root_path: *const u16,
            volume_name: *mut u16,
            volume_name_size: u32,
            volume_serial: *mut u32,
            max_component_len: *mut u32,
            fs_flags: *mut u32,
            fs_name: *mut u16,
            fs_name_size: u32,
        ) -> i32;
    }

    pub fn to_wide(s: &str) -> Vec<u16> {
        std::ffi::OsStr::new(s)
            .encode_wide()
            .chain(std::iter::once(0))
            .collect()
    }
}

#[cfg(target_os = "windows")]
fn windows_machine_id() -> Option<MachineId> {
    // 1) MachineGuid (utama).
    if let Some(guid) = read_machine_guid() {
        if !guid.trim().is_empty() {
            return Some(MachineId {
                raw: guid,
                source: "MachineGuid",
            });
        }
    }
    // 2) Serial volume C: (fallback).
    if let Some(serial) = read_volume_serial() {
        return Some(MachineId {
            raw: serial,
            source: "VolumeSerial",
        });
    }
    None
}

#[cfg(target_os = "windows")]
fn read_machine_guid() -> Option<String> {
    use win::*;
    let sub_key = to_wide(r"SOFTWARE\Microsoft\Cryptography");
    let value_name = to_wide("MachineGuid");
    unsafe {
        let mut key: Hkey = std::ptr::null_mut();
        let rc = RegOpenKeyExW(
            HKEY_LOCAL_MACHINE,
            sub_key.as_ptr(),
            0,
            KEY_READ,
            &mut key,
        );
        if rc != ERROR_SUCCESS || key.is_null() {
            return None;
        }
        // REG_SZ = UTF-16, buffer 128 u16 cukup (GUID 36 karakter).
        let mut buf = [0u16; 128];
        let mut len_bytes: u32 = (buf.len() * 2) as u32;
        let mut ty: u32 = 0;
        let rc = RegQueryValueExW(
            key,
            value_name.as_ptr(),
            std::ptr::null_mut(),
            &mut ty,
            buf.as_mut_ptr() as *mut u8,
            &mut len_bytes,
        );
        RegCloseKey(key);
        if rc != ERROR_SUCCESS {
            return None;
        }
        let n = (len_bytes as usize / 2).min(buf.len());
        let s = String::from_utf16_lossy(&buf[..n]);
        Some(s.trim_matches('\0').trim().to_string())
    }
}

#[cfg(target_os = "windows")]
fn read_volume_serial() -> Option<String> {
    use win::*;
    let root = to_wide("C:\\");
    unsafe {
        let mut serial: u32 = 0;
        let rc = GetVolumeInformationW(
            root.as_ptr(),
            std::ptr::null_mut(),
            0,
            &mut serial,
            std::ptr::null_mut(),
            std::ptr::null_mut(),
            std::ptr::null_mut(),
            0,
        );
        if rc == 0 || serial == 0 {
            return None;
        }
        Some(format!("{:08X}", serial))
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn normalize_strips_dashes_and_lowercases() {
        assert_eq!(
            normalize_machine_id("AAAAAAAA-BBBB-CCCC-DDDD-EEEEEEEEEEEE"),
            "aaaaaaaabbbbccccddddeeeeeeeeeeee"
        );
        assert_eq!(normalize_machine_id("  ab-12_CD "), "ab12cd");
        assert_eq!(normalize_machine_id(""), "");
    }

    #[test]
    fn machine_id_readable_on_this_host() {
        // Di Linux CI/VM: /etc/machine-id selalu ada. Bila tidak
        // ada (lingkungan aneh), tes ini memberi tahu, bukan gagal
        // diam-diam — tapi jangan gagalkan suite: lingkungan tanpa
        // ID tetap harus bisa jalan (lisensi saja yang tidak bisa
        // diaktivasi).
        match machine_id() {
            Some(mid) => {
                assert!(!mid.raw.is_empty());
                assert!(!normalize_machine_id(&mid.raw).is_empty());
            }
            None => {
                eprintln!("PERINGATAN: machine_id() None di host ini");
            }
        }
    }
}
