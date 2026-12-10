//! DROP-IN: enumerasi folder cepat ala Atlas, untuk BMachine.
//
//! CARA PAKAI (plug and play):
//!   1. Salin file ini ke `apps/bmachine-rs/src/fast_dir.rs`.
//!   2. Di `src/main.rs`, tambahkan: `mod fast_dir;`
//!   3. Di `src/explorer.rs`, ganti isi `read_folder` dengan versi
//!      `read_folder_fast` di bawah (file `read_folder_fast.rs`
//!      di folder ini) — ATAU ganti panggilannya saja.
//!   4. `cargo build` — selesai. Tidak ada dependensi baru, tidak ada
//!      perubahan Cargo.toml.
//!
//! Isi: `NtQueryDirectoryFile` (API kernel Windows via ntdll.dll) —
//! satu panggilan mengembalikan sekumpulan entri sekaligus, lengkap
//! dengan nama + atribut + ukuran + timestamp. Menghindari pola
//! `std::fs::read_dir` + `metadata()` per entri (satu syscall per
//! file) yang dipakai `explorer.rs::read_folder` saat ini.
//!
//! Windows: implementasi NtQueryDirectoryFile via FFI langsung ke
//! ntdll.dll/kernel32.dll (tanpa crate `windows`, supaya ringan).
//! Non-Windows: fallback ke `std::fs::read_dir` (hanya supaya API-nya
//! bisa dites bentuknya di Linux; kecepatan Windows tidak terwakili).
//!
//! Teknik ditulis ulang dari dokumentasi API Windows (bukan salinan
//! kode Atlas) — tidak membawa kewajiban AGPL.
//!
//! PERBAIKAN 10 Des 2026 (temuan Hermes): STATUS_NO_MORE_FILES yang
//! benar 0x80000006 (bukan 0xC0000018); handle dibuka dengan
//! SYNCHRONIZE + FILE_READ_ATTRIBUTES; status otoritatif dari
//! iosb.status; STATUS_PENDING ditunggu.

use std::io;
use std::path::Path;
use std::time::{SystemTime, UNIX_EPOCH};

/// Satu entri folder hasil enumerasi cepat.
#[derive(Debug, Clone)]
pub struct FastEntry {
    /// Nama file/folder saja (bukan path lengkap).
    pub name: String,
    /// true bila folder.
    pub is_dir: bool,
    /// true bila symlink / reparse point (Windows).
    pub is_symlink: bool,
    /// Ukuran file dalam byte (0 untuk folder).
    pub size: u64,
    /// Waktu modifikasi terakhir.
    pub modified: SystemTime,
}

/// Enumerasi cepat isi satu folder.
///
/// Mengembalikan entri apa adanya dari kernel (tidak diurutkan).
/// Pemanggil yang mengurutkan (BMachine mengurutkan name-asc di
/// `read_folder`).
pub fn fast_read_dir(path: &Path) -> io::Result<Vec<FastEntry>> {
    #[cfg(windows)]
    {
        win::fast_read_dir_windows(path)
    }
    #[cfg(not(windows))]
    {
        fast_read_dir_fallback(path)
    }
}

/// Fallback non-Windows: `std::fs::read_dir` biasa. Hanya untuk
/// memastikan bentuk API + benchmark harness bisa jalan di Linux.
#[cfg(not(windows))]
fn fast_read_dir_fallback(path: &Path) -> io::Result<Vec<FastEntry>> {
    let mut out = Vec::new();
    for entry in fs::read_dir(path)? {
        let entry = entry?;
        let name = entry.file_name().to_string_lossy().into_owned();
        let ft = entry.file_type()?;
        let md = entry.metadata().ok();
        out.push(FastEntry {
            name,
            is_dir: ft.is_dir(),
            is_symlink: ft.is_symlink(),
            size: md.as_ref().map(|m| m.len()).unwrap_or(0),
            modified: md
                .as_ref()
                .and_then(|m| m.modified().ok())
                .unwrap_or(UNIX_EPOCH),
        });
    }
    Ok(out)
}

// ---------------------------------------------------------------------
// Windows: NtQueryDirectoryFile via FFI langsung (ntdll + kernel32).
// ---------------------------------------------------------------------

#[cfg(windows)]
mod win {
    use super::*;
    use std::ffi::OsStr;
    use std::os::windows::ffi::OsStrExt;
    use std::time::Duration;

    // -- Konstanta Windows -------------------------------------------
    const FILE_ATTRIBUTE_DIRECTORY: u32 = 0x0000_0010;
    const FILE_ATTRIBUTE_REPARSE_POINT: u32 = 0x0000_0400;
    const FILE_LIST_DIRECTORY: u32 = 0x0000_0001;
    const FILE_READ_ATTRIBUTES: u32 = 0x0000_0080;
    // SYNCHRONIZE WAJIB untuk NtQueryDirectoryFile sinkron (tanpa ini
    // handle ditolak / perilaku tak tentu — temuan Hermes 10 Des 2026).
    const SYNCHRONIZE: u32 = 0x0010_0000;
    const FILE_SHARE_READ: u32 = 0x0000_0001;
    const FILE_SHARE_WRITE: u32 = 0x0000_0002;
    const FILE_SHARE_DELETE: u32 = 0x0000_0004;
    const OPEN_EXISTING: u32 = 3;
    const FILE_FLAG_BACKUP_SEMANTICS: u32 = 0x0200_0000;
    const FILE_DIRECTORY_INFORMATION: u32 = 1; // FILE_INFORMATION_CLASS
    const STATUS_SUCCESS: i32 = 0;
    const STATUS_PENDING: i32 = 0x0000_0103;
    // PERBAIKAN 10 Des 2026: nilai lama 0xC0000018 itu
    // STATUS_NO_MORE_ENTRIES, BUKAN NoMoreFiles. Yang benar:
    const STATUS_NO_MORE_FILES: i32 = 0x8000_0006u32 as i32;
    const STATUS_NO_MORE_ENTRIES: i32 = 0xC000_0018u32 as i32;
    const INFINITE: u32 = 0xFFFF_FFFF;

    type Handle = *mut core::ffi::c_void;
    type Boolean = u8;

    #[repr(C)]
    struct IoStatusBlock {
        status: isize, // NTSTATUS (paling tidak 32-bit; pakai isize aman di 64-bit)
        information: usize,
    }

    #[repr(C)]
    struct UnicodeString {
        length: u16,
        maximum_length: u16,
        buffer: *mut u16,
    }

    // FILE_DIRECTORY_INFORMATION (variabel, FileName di ujung).
    // Layout C: 2x u32 + 6x i64 + 2x u32 = 64 byte; FileName di offset 64.
    // (Dulu sempat hardcode 72 — SALAH; sekarang dihitung dari struct.)
    #[repr(C)]
    struct FileDirectoryInformation {
        next_entry_offset: u32,
        file_index: u32,
        creation_time: i64,
        last_access_time: i64,
        last_write_time: i64,
        change_time: i64,
        end_of_file: i64,
        allocation_size: i64,
        file_attributes: u32,
        file_name_length: u32,
        // file_name: [u16; 1] — dibaca manual dari buffer.
    }

    #[link(name = "kernel32")]
    extern "system" {
        fn CreateFileW(
            file_name: *const u16,
            desired_access: u32,
            share_mode: u32,
            security_attributes: *mut core::ffi::c_void,
            creation_disposition: u32,
            flags_and_attributes: u32,
            template_file: Handle,
        ) -> Handle;
        fn CloseHandle(handle: Handle) -> i32;
        fn WaitForSingleObject(handle: Handle, milliseconds: u32) -> u32;
    }

    #[link(name = "ntdll")]
    extern "system" {
        fn NtQueryDirectoryFile(
            file_handle: Handle,
            event: Handle,
            apc_routine: *mut core::ffi::c_void,
            apc_context: *mut core::ffi::c_void,
            io_status_block: *mut IoStatusBlock,
            file_information: *mut core::ffi::c_void,
            length: u32,
            file_information_class: u32,
            return_single_entry: Boolean,
            file_name: *const UnicodeString,
            restart_scan: Boolean,
        ) -> i32;
    }

    fn filetime_to_systemtime(ft: i64) -> SystemTime {
        // FILETIME: interval 100ns sejak 1601-01-01.
        // UNIX_EPOCH = 11644473600 detik sesudah 1601-01-01.
        if ft <= 0 {
            return UNIX_EPOCH;
        }
        let secs_since_1601 = (ft / 10_000_000) as u64;
        let nanos = ((ft % 10_000_000) * 100) as u32;
        const EPOCH_DIFF: u64 = 11_644_473_600;
        match secs_since_1601.checked_sub(EPOCH_DIFF) {
            Some(s) => UNIX_EPOCH + Duration::new(s, nanos),
            None => UNIX_EPOCH,
        }
    }

    pub fn fast_read_dir_windows(path: &Path) -> io::Result<Vec<FastEntry>> {
        // Buka handle folder (perlu FILE_FLAG_BACKUP_SEMANTICS).
        let mut wide: Vec<u16> = OsStr::new(path)
            .encode_wide()
            .chain(std::iter::once(0))
            .collect();
        // Hilangkan NUL ganda di ujung bila path sudah diakhiri NUL.
        if wide.len() >= 2 && wide[wide.len() - 2] == 0 {
            wide.truncate(wide.len() - 1);
        }
        let handle = unsafe {
            CreateFileW(
                wide.as_ptr(),
                // FILE_LIST_DIRECTORY + SYNCHRONIZE + FILE_READ_ATTRIBUTES
                FILE_LIST_DIRECTORY | SYNCHRONIZE | FILE_READ_ATTRIBUTES,
                FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE,
                std::ptr::null_mut(),
                OPEN_EXISTING,
                FILE_FLAG_BACKUP_SEMANTICS,
                std::ptr::null_mut(),
            )
        };
        if handle.is_null() || handle == (-1isize as Handle) {
            return Err(io::Error::last_os_error());
        }

        let mut out: Vec<FastEntry> = Vec::new();
        // Buffer 64 KiB per panggilan — Atlas memakai buffer besar supaya
        // satu syscall mengembalikan banyak entri.
        let mut buf = vec![0u8; 64 * 1024];
        let mut restart: Boolean = 1;
        loop {
            let mut iosb = IoStatusBlock {
                status: 0,
                information: 0,
            };
            let status = unsafe {
                NtQueryDirectoryFile(
                    handle,
                    std::ptr::null_mut(),
                    std::ptr::null_mut(),
                    std::ptr::null_mut(),
                    &mut iosb,
                    buf.as_mut_ptr() as *mut core::ffi::c_void,
                    buf.len() as u32,
                    FILE_DIRECTORY_INFORMATION,
                    0, // FALSE: ambil sebanyak mungkin per panggilan
                    std::ptr::null(),
                    restart,
                )
            };
            restart = 0;
            // Status otoritatif = iosb.status (bukan hanya return value).
            // Pada redirector/SMB, return value bisa 0 padahal iosb.status
            // yang benar — dan sebaliknya. Kalau PENDING, tunggu sampai
            // selesai lalu baca iosb.status.
            let mut status = status;
            if status == STATUS_PENDING {
                unsafe {
                    WaitForSingleObject(handle, INFINITE);
                }
                status = iosb.status as i32;
            } else if iosb.status != 0 {
                status = iosb.status as i32;
            }
            // Akhir enumerasi yang NORMAL (bukan error): kembalikan
            // entri yang sudah terkumpul.
            if status == STATUS_NO_MORE_FILES
                || status == STATUS_NO_MORE_ENTRIES
            {
                break;
            }
            if status != STATUS_SUCCESS {
                unsafe { CloseHandle(handle) };
                return Err(io::Error::from_raw_os_error(status));
            }
            if iosb.information == 0 {
                break;
            }
            // Parse rantai entri dalam buffer.
            let mut offset: usize = 0;
            loop {
                let base = buf.as_ptr() as usize + offset;
                let info =
                    unsafe { &*(base as *const FileDirectoryInformation) };
                let name_len_chars = (info.file_name_length / 2) as usize;
                // FileName mulai tepat sesudah struct (offset =
                // size_of::<FileDirectoryInformation>() = 64). JANGAN
                // hardcode angka — layout struct yang menentukan.
                let name_ptr = unsafe {
                    (base as *const u8)
                        .add(std::mem::size_of::<FileDirectoryInformation>())
                        as *const u16
                };
                let name_slice =
                    unsafe { std::slice::from_raw_parts(name_ptr, name_len_chars) };
                let name = String::from_utf16_lossy(name_slice);
                // Lewati "." dan ".." (kernel selalu mengembalikannya).
                if name != "." && name != ".." {
                    let is_dir = (info.file_attributes
                        & FILE_ATTRIBUTE_DIRECTORY)
                        != 0;
                    out.push(FastEntry {
                        name,
                        is_dir,
                        is_symlink: (info.file_attributes
                            & FILE_ATTRIBUTE_REPARSE_POINT)
                            != 0,
                        size: if is_dir {
                            0
                        } else {
                            info.end_of_file.max(0) as u64
                        },
                        modified: filetime_to_systemtime(
                            info.last_write_time,
                        ),
                    });
                }
                if info.next_entry_offset == 0 {
                    break;
                }
                offset += info.next_entry_offset as usize;
            }
        }
        unsafe { CloseHandle(handle) };
        Ok(out)
    }
}
