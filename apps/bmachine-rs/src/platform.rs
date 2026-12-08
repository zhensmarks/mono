use std::process::Command;

/// Pasang `CREATE_NO_WINDOW` (0x08000000) pada `Command` di Windows
/// supaya program console (reg, powershell, cmd, python, taskkill,
/// ...) TIDAK memunculkan jendela console yang kedip sebentar —
/// item 14 (3 Des 2026): exe utama memang sudah GUI-subsystem
/// (`#![windows_subsystem = "windows"]` di main.rs), tapi spawn
/// program console tanpa flag ini tetap bikin console muncul-hilang,
/// paling kentara saat startup (`is_windows_light_mode()` di theme.rs
/// → `reg.exe`, dipanggil `apply_appearance` sebelum splash).
/// No-op di non-Windows (cfg-gated) supaya port Linux tetap jalan.
/// Hanya tambah flag — argumen, stdin/stdout, dan return code
/// program TIDAK berubah.
pub fn no_console_window(cmd: &mut Command) {
    #[cfg(target_os = "windows")]
    {
        use std::os::windows::process::CommandExt;
        cmd.creation_flags(0x0800_0000);
    }
    #[cfg(not(target_os = "windows"))]
    {
        let _ = cmd;
    }
}

// ==== Pantau proses induk (--parent-pid) ==============================
// Dipakai proses anak hasil Ctrl+N (--view=EXPLORER, main.rs) supaya
// ikut mati saat aplikasi utama ditutup/logout — keluhan abeng 5 Des
// 2026: "ketika new window terbuka lalu aplikasi utama di-close, new
// window seperti Explorer masih stay". FFI mentah tanpa crate baru
// (pola fullscreen.rs / credman.rs; windows-sys tidak ada di cache
// offline).

/// Hasil buka penanda induk.
#[allow(dead_code)] // varian tidak terpakai di OS tanpa dukungan
pub enum ParentWatchResult {
    /// Penanda siap — pasang timer cek berkala (lihat main.rs).
    Watch(ParentWatch),
    /// PID tidak ada (induk sudah mati sejak awal) → anak keluar sekarang.
    Gone,
    /// Tidak bisa dibuka (izin ditolak / OS tanpa dukungan) → jangan
    /// pasang apa-apa: lebih baik satu window yatim daripada anak
    /// dibunuh karena kegagalan baca.
    Unknown,
}

/// Penanda hidup-mati proses induk.
#[allow(dead_code)] // tidak pernah dibangun di OS tanpa dukungan
pub struct ParentWatch {
    // Windows: HANDLE OpenProcess dipegang seumur hidup penanda —
    // selama handle terbuka, PID tidak bisa dipakai ulang untuk objek
    // proses lain, jadi GetExitCodeProcess tidak pernah salah mengira
    // proses BARU sebagai induk.
    #[cfg(target_os = "windows")]
    handle: *mut std::ffi::c_void,
    #[cfg(target_os = "linux")]
    pid: u32,
}

#[cfg(target_os = "windows")]
#[link(name = "kernel32")]
unsafe extern "system" {
    fn OpenProcess(access: u32, inherit: i32, pid: u32) -> *mut std::ffi::c_void;
    fn GetExitCodeProcess(process: *mut std::ffi::c_void, code: *mut u32) -> i32;
    fn CloseHandle(object: *mut std::ffi::c_void) -> i32;
}

#[cfg(target_os = "windows")]
impl ParentWatch {
    /// true = induk masih hidup (atau tidak bisa dipastikan);
    /// false = induk SUDAH keluar.
    pub fn parent_alive(&self) -> bool {
        // 259 (0x103) = STILL_ACTIVE, konstanta Win32 resmi — BUKAN 256.
        const STILL_ACTIVE: u32 = 259;
        let mut code: u32 = 0;
        unsafe {
            // Gagal baca pada handle valid hampir mustahil; kalau terjadi,
            // anggap HIDUP (jangan membunuh anak karena API gagal).
            if GetExitCodeProcess(self.handle, &mut code) == 0 {
                return true;
            }
            code == STILL_ACTIVE
        }
    }
}

#[cfg(target_os = "windows")]
impl Drop for ParentWatch {
    fn drop(&mut self) {
        unsafe {
            CloseHandle(self.handle);
        }
    }
}

#[cfg(target_os = "linux")]
impl ParentWatch {
    pub fn parent_alive(&self) -> bool {
        unsafe {
            if libc::kill(self.pid as i32, 0) == 0 {
                return true; // hidup
            }
            // EPERM = hidup tapi tanpa izin; selain itu ESRCH = mati.
            std::io::Error::last_os_error().raw_os_error() == Some(libc::EPERM)
        }
    }
}

#[cfg(not(any(target_os = "windows", target_os = "linux")))]
impl ParentWatch {
    pub fn parent_alive(&self) -> bool {
        true
    }
}

/// Buka penanda proses induk untuk dipantau berkala.
pub fn watch_parent(pid: u32) -> ParentWatchResult {
    // PID 0 / diri sendiri tidak valid untuk dipantau.
    if pid == 0 || pid == std::process::id() {
        return ParentWatchResult::Unknown;
    }
    #[cfg(target_os = "windows")]
    {
        // 0x1000 = PROCESS_QUERY_LIMITED_INFORMATION — cukup untuk
        // GetExitCodeProcess dan tidak menolak proses sesi sama.
        const PROCESS_QUERY_LIMITED_INFORMATION: u32 = 0x1000;
        let handle = unsafe { OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, 0, pid) };
        if handle.is_null() {
            // 87 = ERROR_INVALID_PARAMETER: PID tidak ada (induk sudah
            // mati); error lain (mis. akses ditolak) → Unknown.
            return if std::io::Error::last_os_error().raw_os_error() == Some(87) {
                ParentWatchResult::Gone
            } else {
                ParentWatchResult::Unknown
            };
        }
        ParentWatchResult::Watch(ParentWatch { handle })
    }
    #[cfg(target_os = "linux")]
    {
        let watch = ParentWatch { pid };
        if watch.parent_alive() {
            ParentWatchResult::Watch(watch)
        } else {
            ParentWatchResult::Gone
        }
    }
    #[cfg(not(any(target_os = "windows", target_os = "linux")))]
    {
        let _ = pid;
        ParentWatchResult::Unknown
    }
}

/// Hasil dialog pilih file/folder — dibedakan karena penanganannya
/// beda (27 Nov 2026, perbaikan export/import database):
/// - Picked: user memilih sesuatu → lanjut.
/// - Cancelled: user menutup/membatalkan dialog → DIAM, tanpa toast.
/// - Unavailable: dialog gagal / platform tidak mendukung → toast
///   jujur berisi penyebabnya (bukan "hanya tersedia di Windows"
///   saat sedang di Windows).
/// (Di Linux varian Picked/Cancelled tidak pernah dibangun — dialog
/// hanya ada di Windows — jadi dead_code di sini sengaja diizinkan.)
#[allow(dead_code)]
pub enum PickResult {
    Picked(String),
    Cancelled,
    Unavailable(String),
}

pub fn open_url(url: &str) -> Result<(), String> {
    let u = url.trim();
    if u.is_empty() {
        return Err("URL kosong".to_string());
    }
    #[cfg(target_os = "windows")]
    {
        let mut cmd = Command::new("cmd");
        cmd.args(["/c", "start", "", u]);
        no_console_window(&mut cmd);
        cmd.spawn()
            .map_err(|e| format!("Gagal membuka browser: {}", e))?;
        return Ok(());
    }
    #[cfg(not(target_os = "windows"))]
    {
        Command::new("xdg-open")
            .arg(u)
            .spawn()
            .map_err(|e| format!("Gagal membuka browser: {}", e))?;
        Ok(())
    }
}

pub fn pick_folder(title: &str) -> PickResult {
    #[cfg(target_os = "windows")]
    {
        // Dialog MODERN IFileDialog (gaya File Explorer: address bar,
        // Quick Access, search) — DIPANGGIL LANGSUNG dari Rust via COM
        // (crate `windows`), TANPA PowerShell + Add-Type C#.
        //
        // KENAPA DIGANTI (29 Nov 2026, terbukti di PC asli via RDP):
        // pendekatan lama (d417cbc: PowerShell `-STA` + Add-Type P/Invoke
        // IFileOpenDialog) gagal `E_NOINTERFACE (0x80004002)` di PC abeng
        // — toast "No such interface supported", dialog TIDAK PERNAH
        // terbuka (2x reproduktif, Forja PILIH FOLDER). Penyebab pastinya
        // tidak bisa dibuktikan dari Linux (thread/apartment PowerShell
        // tidak terlihat dari sini); yang pasti, rantai PowerShell +
        // kompilasi C# runtime + interop .NET itu rapuh dan tidak perlu:
        // aplikasi C# sendiri memanggil IFileDialog langsung via COM.
        // Pendekatan baru memakai API yang SAMA PERSIS (IFileOpenDialog +
        // FOS_PICKFOLDERS | FOS_FORCEFILESYSTEM | FOS_PATHMUSTEXIST,
        // Cancelled = HRESULT 0x800704C7, hasil via
        // GetDisplayName(SIGDN_FILESYSPATH)) tapi tanpa perantara —
        // CoInitializeEx(STA) + CoCreateInstance + binding `windows`
        // crate (0.62, sudah transitif di Cargo.lock).
        // Dialog jalan di thread STA KHUSUS yang dibuat di sini (bukan
        // thread pemanggil): pemanggil ada yang dari UI thread Slint
        // (export/import DB) dan ada yang dari worker thread — keduanya
        // tidak dijamin STA; thread baru selalu bersih, jadi
        // CoInitializeEx(STA) tidak pernah kena RPC_E_CHANGED_MODE.
        // pick_file juga sudah native sejak item 5b (3 Des 2026) —
        // lihat win_file (PowerShell bikin app "Not Responding").
        win_folder::pick_folder_native(title)
    }
    #[cfg(not(target_os = "windows"))]
    {
        // Linux: zenity dulu, lalu kdialog; keduanya dialog folder
        // beneran (bukan toast). Dipakai BATCH "+ Tambah Folder" agar
        // bisa dites di Xvfb, dan supaya port Linux tidak buta.
        for (prog, args) in [
            ("zenity", vec!["--file-selection", "--directory", "--title", title]),
            ("kdialog", vec!["--getexistingdirectory", ".", "--title", title]),
        ] {
            let out = match Command::new(prog).args(&args).output() {
                Ok(o) => o,
                Err(_) => continue,
            };
            if !out.status.success() {
                return PickResult::Cancelled;
            }
            let s = String::from_utf8_lossy(&out.stdout).trim().to_string();
            if s.is_empty() {
                return PickResult::Cancelled;
            }
            return PickResult::Picked(s);
        }
        PickResult::Unavailable(
            "Pemilih folder butuh zenity atau kdialog (tidak terpasang).".to_string(),
        )
    }
}


/// Nama HRESULT yang umum + nilai hex, untuk pesan error dialog yang
/// jujur (bukan angka mentah). Dipakai jalur Windows (`win_folder` di
/// bawah); di Linux tidak dipakai — `dead_code` diizinkan supaya tetap
/// bisa dites di sini (`tests::hresult_desc_known_codes`).
#[allow(dead_code)]
fn hresult_desc(code: i32) -> String {
    let name = match code as u32 {
        0x8000_4002 => "E_NOINTERFACE (No such interface supported)",
        0x8001_0106 => "RPC_E_CHANGED_MODE (thread sudah COM MTA)",
        0x8004_01F0 => "CO_E_NOTINITIALIZED (COM belum diinisialisasi)",
        0x8007_000E => "E_OUTOFMEMORY",
        0x8007_0057 => "E_INVALIDARG",
        0x8000_4005 => "E_FAIL",
        0x8007_04C7 => "ERROR_CANCELLED (user batal)",
        0x8007_0002 => "ERROR_FILE_NOT_FOUND",
        _ => "",
    };
    if name.is_empty() {
        format!("HRESULT 0x{:08X}", code as u32)
    } else {
        format!("{} (0x{:08X})", name, code as u32)
    }
}

/// Dialog pilih folder modern Windows via COM native (IFileDialog).
///
/// Dipakai `pick_folder` — lihat komentar di sana untuk kenapa PowerShell
/// + Add-Type diganti. Semua `unsafe` terkumpul di sini supaya pemanggil
/// tetap aman; hasil dikembalikan sebagai `PickResult` (bukan panic).
#[cfg(target_os = "windows")]
mod win_folder {
    use super::PickResult;
    use std::sync::mpsc;

    /// HRESULT user menekan Cancel / menutup dialog (bukan error).
    const HRESULT_CANCELLED: i32 = 0x8007_04C7u32 as i32;

    /// Jalankan dialog di thread STA khusus; pemanggil diblokir sampai
    /// dialog ditutup (sama seperti pendekatan PowerShell lama yang
    /// `.output()`-nya juga blocking). Thread dibuat di sini supaya
    /// apartment selalu STA bersih, apa pun thread pemanggilnya.
    pub fn pick_folder_native(title: &str) -> PickResult {
        let title = title.to_string();
        let (tx, rx) = mpsc::channel();
        std::thread::spawn(move || {
            let r = pick_folder_sta(&title);
            let _ = tx.send(r);
        });
        match rx.recv() {
            Ok(r) => r,
            Err(_) => PickResult::Unavailable(
                "Thread dialog folder mati sebelum selesai.".to_string(),
            ),
        }
    }

    /// Satu kali jalan dialog di thread STA ini. `CoInitializeEx(STA)`
    /// + `CoUninitialize` dijaga RAII (`ComSta`) supaya selalu beres
    /// walau ada early-return.
    fn pick_folder_sta(title: &str) -> PickResult {
        use windows::Win32::Foundation::S_OK;
        use windows::Win32::System::Com::{
            CoCreateInstance, CoInitializeEx, CoTaskMemFree, CoUninitialize,
            CLSCTX_INPROC_SERVER, COINIT_APARTMENTTHREADED,
        };
        use windows::Win32::UI::Shell::{
            FileOpenDialog, FOS_FORCEFILESYSTEM, FOS_PATHMUSTEXIST, FOS_PICKFOLDERS,
            IFileOpenDialog, SIGDN_FILESYSPATH,
        };
        use windows::core::HSTRING;

        struct ComSta(bool);
        impl Drop for ComSta {
            fn drop(&mut self) {
                if self.0 {
                    unsafe { CoUninitialize() };
                }
            }
        }

        unsafe {
            let hr = CoInitializeEx(None, COINIT_APARTMENTTHREADED);
            if hr.is_err() {
                return PickResult::Unavailable(format!(
                    "Dialog folder gagal: COM tidak bisa diinisialisasi (STA): {}",
                    super::hresult_desc(hr.0)
                ));
            }
            // S_FALSE = thread sudah STA (tidak mungkin di thread baru,
            // tapi ditangani: jalan terus, tanpa CoUninitialize).
            let _com = ComSta(hr == S_OK);

            let dlg: IFileOpenDialog = match CoCreateInstance(
                &FileOpenDialog,
                None,
                CLSCTX_INPROC_SERVER,
            ) {
                Ok(d) => d,
                Err(e) => {
                    return PickResult::Unavailable(format!(
                        "Dialog folder gagal: IFileDialog tidak bisa dibuat: {}",
                        super::hresult_desc(e.code().0)
                    ));
                }
            };
            if let Err(e) =
                dlg.SetOptions(FOS_PICKFOLDERS | FOS_FORCEFILESYSTEM | FOS_PATHMUSTEXIST)
            {
                return PickResult::Unavailable(format!(
                    "Dialog folder gagal: SetOptions: {}",
                    super::hresult_desc(e.code().0)
                ));
            }
            if !title.is_empty() {
                if let Err(e) = dlg.SetTitle(&HSTRING::from(title)) {
                    return PickResult::Unavailable(format!(
                        "Dialog folder gagal: SetTitle: {}",
                        super::hresult_desc(e.code().0)
                    ));
                }
            }
            // Show(None) = tanpa parent window (top-level sendiri).
            // Err di sini HARUS dibedakan: Cancelled = user batal (diam),
            // HRESULT lain = error beneran (toast).
            if let Err(e) = dlg.Show(None) {
                if e.code().0 == HRESULT_CANCELLED {
                    return PickResult::Cancelled;
                }
                return PickResult::Unavailable(format!(
                    "Dialog folder gagal: Show: {}",
                    super::hresult_desc(e.code().0)
                ));
            }
            let item = match dlg.GetResult() {
                Ok(i) => i,
                Err(e) => {
                    return PickResult::Unavailable(format!(
                        "Dialog folder gagal: GetResult: {}",
                        super::hresult_desc(e.code().0)
                    ));
                }
            };
            let raw = match item.GetDisplayName(SIGDN_FILESYSPATH) {
                Ok(p) => p,
                Err(e) => {
                    return PickResult::Unavailable(format!(
                        "Dialog folder gagal: GetDisplayName: {}",
                        super::hresult_desc(e.code().0)
                    ));
                }
            };
            // PWSTR dari GetDisplayName dialokasikan CoTaskMem — salin
            // ke String dulu, lalu bebaskan (jangan bocor per klik).
            let path = pwstr_to_string(&raw);
            CoTaskMemFree(Some(raw.0 as *const std::ffi::c_void));
            if path.is_empty() {
                PickResult::Cancelled
            } else {
                PickResult::Picked(path)
            }
        }
    }

    /// PWSTR null-terminated → String (lossy bila bukan UTF-16 valid).
    /// PWSTR kosong/null → string kosong (pemanggil anggap Cancelled).
    unsafe fn pwstr_to_string(p: &windows::core::PWSTR) -> String {
        if p.is_null() {
            return String::new();
        }
        let mut len = 0usize;
        while *p.0.add(len) != 0 {
            len += 1;
        }
        let slice = std::slice::from_raw_parts(p.0, len);
        String::from_utf16_lossy(slice)
    }
}

/// Dialog pilih file modern Windows via COM native (IFileDialog).
///
/// Dipakai `pick_file` — cermin `win_folder`, ditambah
/// `SetFileTypes` dari filter gaya WinForms
/// ("Label (*.jsx)|*.jsx").
///
/// KENAPA DIGANTI (item 5b, 3 Des 2026 — abeng: tambah file
/// radial bikin app lag sampai "Not Responding"): pendekatan lama
/// men-spawn `powershell -NoProfile -STA` + `Add-Type` WinForms
/// lalu `.output()` — SEMUA itu jalan sambil menahan UI thread
/// Slint: cold start PowerShell + kompilasi C# runtime (±1-3 detik,
/// lebih di disk lambat) MEMBEKUkan app SEBELUM dialog muncul,
/// dan selama user memilih file di dialog (proses lain) event
/// loop utama tetap tertahan → Windows menandai window
/// "Not Responding". Dialog native di thread STA khusus muncul
/// hampir instan (tanpa proses luar) — dan pemanggil radial
/// (main.rs) kini menjalankannya dari worker thread + menerapkan
/// hasil lewat `invoke_from_event_loop`, jadi UI thread tidak
/// pernah tertahan dialog. Pemanggil lain masih blocking seperti
/// sebelumnya, tapi tanpa cold start PowerShell.
#[cfg(target_os = "windows")]
mod win_file {
    use super::PickResult;
    use std::sync::mpsc;

    /// HRESULT user menekan Cancel / menutup dialog (bukan error).
    const HRESULT_CANCELLED: i32 = 0x8007_04C7u32 as i32;

    /// Jalankan dialog di thread STA khusus; pemanggil diblokir sampai
    /// dialog ditutup (pola sama seperti `win_folder`).
    pub fn pick_file_native(title: &str, filter: &str) -> PickResult {
        let title = title.to_string();
        let filter = filter.to_string();
        let (tx, rx) = mpsc::channel();
        std::thread::spawn(move || {
            let r = pick_file_sta(&title, &filter);
            let _ = tx.send(r);
        });
        match rx.recv() {
            Ok(r) => r,
            Err(_) => PickResult::Unavailable(
                "Thread dialog file mati sebelum selesai.".to_string(),
            ),
        }
    }

    /// Filter gaya WinForms "Label (*.jsx;*.js)|*.jsx;*.js" →
    /// (label, "*.jsx;*.js") untuk COMDLG_FILTERSPEC (pola
    /// dipisah ';' seperti aslinya). Tanpa '|' → label "File",
    /// seluruh filter dianggap daftar pola.
    fn win_filter_spec(filter: &str) -> (String, String) {
        let (label_raw, pats_raw) = match filter.split_once('|') {
            Some((l, p)) => (l, p),
            None => ("File", filter),
        };
        let label = label_raw
            .split('(')
            .next()
            .unwrap_or("File")
            .trim()
            .to_string();
        let pats = pats_raw
            .split(';')
            .map(|s| s.trim())
            .filter(|s| !s.is_empty())
            .collect::<Vec<_>>()
            .join(";");
        (
            if label.is_empty() {
                "File".to_string()
            } else {
                label
            },
            if pats.is_empty() {
                "*.*".to_string()
            } else {
                pats
            },
        )
    }

    /// String Rust → UTF-16 null-terminated untuk PCWSTR
    /// (COMDLG_FILTERSPEC meminjam buffer hanya selama
    /// `SetFileTypes`, jadi Vec lokal cukup).
    fn to_wide(s: &str) -> Vec<u16> {
        s.encode_utf16().chain(std::iter::once(0)).collect()
    }

    /// Satu kali jalan dialog di thread STA ini. `CoInitializeEx(STA)`
    /// + `CoUninitialize` dijaga RAII (`ComSta`) supaya selalu beres
    /// walau ada early-return.
    fn pick_file_sta(title: &str, filter: &str) -> PickResult {
        use windows::Win32::Foundation::S_OK;
        use windows::Win32::System::Com::{
            CoCreateInstance, CoInitializeEx, CoTaskMemFree, CoUninitialize,
            CLSCTX_INPROC_SERVER, COINIT_APARTMENTTHREADED,
        };
        use windows::Win32::UI::Shell::{
            FileOpenDialog, FOS_FILEMUSTEXIST, FOS_FORCEFILESYSTEM, FOS_PATHMUSTEXIST,
            IFileOpenDialog, SIGDN_FILESYSPATH,
        };
        // COMDLG_FILTERSPEC tinggal di Shell::Common, bukan Shell
        // langsung — butuh fitur Win32_UI_Shell_Common di Cargo.toml
        // (perbaikan build Windows, ronde RDP 14, 3 Des 2026; tanpa ini
        // E0432 saat build Windows).
        use windows::Win32::UI::Shell::Common::COMDLG_FILTERSPEC;
        use windows::core::{HSTRING, PCWSTR};

        struct ComSta(bool);
        impl Drop for ComSta {
            fn drop(&mut self) {
                if self.0 {
                    unsafe { CoUninitialize() };
                }
            }
        }

        unsafe {
            let hr = CoInitializeEx(None, COINIT_APARTMENTTHREADED);
            if hr.is_err() {
                return PickResult::Unavailable(format!(
                    "Dialog file gagal: COM tidak bisa diinisialisasi (STA): {}",
                    super::hresult_desc(hr.0)
                ));
            }
            // S_FALSE = thread sudah STA (tidak mungkin di thread baru,
            // tapi ditangani: jalan terus, tanpa CoUninitialize).
            let _com = ComSta(hr == S_OK);

            let dlg: IFileOpenDialog = match CoCreateInstance(
                &FileOpenDialog,
                None,
                CLSCTX_INPROC_SERVER,
            ) {
                Ok(d) => d,
                Err(e) => {
                    return PickResult::Unavailable(format!(
                        "Dialog file gagal: IFileDialog tidak bisa dibuat: {}",
                        super::hresult_desc(e.code().0)
                    ));
                }
            };
            if let Err(e) = dlg.SetOptions(
                FOS_FILEMUSTEXIST | FOS_FORCEFILESYSTEM | FOS_PATHMUSTEXIST,
            ) {
                return PickResult::Unavailable(format!(
                    "Dialog file gagal: SetOptions: {}",
                    super::hresult_desc(e.code().0)
                ));
            }
            let (label, pats) = win_filter_spec(filter);
            let name_w = to_wide(&label);
            let spec_w = to_wide(&pats);
            let filters = [COMDLG_FILTERSPEC {
                pszName: PCWSTR(name_w.as_ptr()),
                pszSpec: PCWSTR(spec_w.as_ptr()),
            }];
            if let Err(e) = dlg.SetFileTypes(&filters) {
                return PickResult::Unavailable(format!(
                    "Dialog file gagal: SetFileTypes: {}",
                    super::hresult_desc(e.code().0)
                ));
            }
            if let Err(e) = dlg.SetFileTypeIndex(1) {
                return PickResult::Unavailable(format!(
                    "Dialog file gagal: SetFileTypeIndex: {}",
                    super::hresult_desc(e.code().0)
                ));
            }
            if !title.is_empty() {
                if let Err(e) = dlg.SetTitle(&HSTRING::from(title)) {
                    return PickResult::Unavailable(format!(
                        "Dialog file gagal: SetTitle: {}",
                        super::hresult_desc(e.code().0)
                    ));
                }
            }
            // Show(None) = tanpa parent window (top-level sendiri).
            // Err di sini HARUS dibedakan: Cancelled = user batal (diam),
            // HRESULT lain = error beneran (toast).
            if let Err(e) = dlg.Show(None) {
                if e.code().0 == HRESULT_CANCELLED {
                    return PickResult::Cancelled;
                }
                return PickResult::Unavailable(format!(
                    "Dialog file gagal: Show: {}",
                    super::hresult_desc(e.code().0)
                ));
            }
            let item = match dlg.GetResult() {
                Ok(i) => i,
                Err(e) => {
                    return PickResult::Unavailable(format!(
                        "Dialog file gagal: GetResult: {}",
                        super::hresult_desc(e.code().0)
                    ));
                }
            };
            let raw = match item.GetDisplayName(SIGDN_FILESYSPATH) {
                Ok(p) => p,
                Err(e) => {
                    return PickResult::Unavailable(format!(
                        "Dialog file gagal: GetDisplayName: {}",
                        super::hresult_desc(e.code().0)
                    ));
                }
            };
            // PWSTR dari GetDisplayName dialokasikan CoTaskMem — salin
            // ke String dulu, lalu bebaskan (jangan bocor per klik).
            let path = pwstr_to_string(&raw);
            CoTaskMemFree(Some(raw.0 as *const std::ffi::c_void));
            if path.is_empty() {
                PickResult::Cancelled
            } else {
                PickResult::Picked(path)
            }
        }
    }

    /// PWSTR null-terminated → String (lossy bila bukan UTF-16 valid).
    /// PWSTR kosong/null → string kosong (pemanggil anggap Cancelled).
    /// Duplikat dari `win_folder` supaya modul ini mandiri (tidak
    /// menyentuh kode folder yang sudah jalan).
    unsafe fn pwstr_to_string(p: &windows::core::PWSTR) -> String {
        if p.is_null() {
            return String::new();
        }
        let mut len = 0usize;
        while *p.0.add(len) != 0 {
            len += 1;
        }
        let slice = std::slice::from_raw_parts(p.0, len);
        String::from_utf16_lossy(slice)
    }
}

pub fn pick_file(title: &str, filter: &str) -> PickResult {
    #[cfg(target_os = "windows")]
    {
        // Dialog MODERN IFileDialog native (lihat win_file di bawah)
        // — PENGGANTI PowerShell (item 5b, 3 Des 2026): lihat
        // komentar di win_file kenapa PowerShell membuat app
        // "Not Responding" saat tambah file radial.
        win_file::pick_file_native(title, filter)
    }
    #[cfg(not(target_os = "windows"))]
    {
        // Linux: zenity dulu, lalu kdialog — cermin pick_folder, supaya
        // "Tambah dokumen" bisa dites di Xvfb dan port Linux tidak buta.
        // Filter gaya Windows "Label (*.doc;*.docx)|*.doc;*.docx"
        // diterjemahkan ke glob zenity/kdialog (lihat win_filter_parts).
        let (label, globs) = win_filter_parts(filter);
        let zenity_filter = if globs.is_empty() {
            None
        } else {
            Some(format!("--file-filter={} | {}", label, globs))
        };
        // zenity (exit 1 = user batal -> langsung Cancelled, jangan buka
        // dialog kedua; error lain / biner tidak ada -> coba kdialog).
        {
            let mut args: Vec<&str> = vec!["--file-selection", "--title", title];
            if let Some(f) = &zenity_filter {
                args.push(f.as_str());
            }
            match Command::new("zenity").args(&args).output() {
                Ok(o) if o.status.success() => {
                    let s = String::from_utf8_lossy(&o.stdout).trim().to_string();
                    if !s.is_empty() {
                        return PickResult::Picked(s);
                    }
                    return PickResult::Cancelled;
                }
                Ok(o) if o.status.code() == Some(1) => {
                    return PickResult::Cancelled;
                }
                _ => {}
            }
        }
        // kdialog (fallback bila zenity tidak ada / tidak jalan).
        if which_exists("kdialog") {
            let kfilter = if globs.is_empty() {
                String::new()
            } else {
                format!("{}|{}", globs, label)
            };
            let out = Command::new("kdialog")
                .args(["--getopenfilename", ".", kfilter.as_str()])
                .output();
            if let Ok(o) = out {
                if o.status.success() {
                    let s = String::from_utf8_lossy(&o.stdout).trim().to_string();
                    if !s.is_empty() {
                        return PickResult::Picked(s);
                    }
                    return PickResult::Cancelled;
                }
            }
        }
        PickResult::Unavailable(
            "Pemilih file butuh zenity atau kdialog (tidak terpasang).".to_string(),
        )
    }
}

/// Terjemahkan filter gaya Windows `"Label (*.doc;*.docx)|*.doc;*.docx"`
/// jadi (label, "glob1 glob2"). Tanpa `|` → label "File", seluruh filter
/// dianggap daftar glob dipisah `;`.
fn win_filter_parts(filter: &str) -> (String, String) {
    let (label_raw, pats_raw) = match filter.split_once('|') {
        Some((l, p)) => (l, p),
        None => ("File", filter),
    };
    let label = label_raw
        .split('(')
        .next()
        .unwrap_or("File")
        .trim()
        .to_string();
    let globs = pats_raw
        .split(';')
        .map(|s| s.trim())
        .filter(|s| !s.is_empty())
        .collect::<Vec<_>>()
        .join(" ");
    (
        if label.is_empty() {
            "File".to_string()
        } else {
            label
        },
        globs,
    )
}

fn which_exists(prog: &str) -> bool {
    std::process::Command::new("which")
        .arg(prog)
        .output()
        .map(|o| o.status.success())
        .unwrap_or(false)
}

/// Salin teks ke clipboard sistem (BATCH: klik nama folder = salin
/// path — LANJUTKAN §10; harus BENERAN masuk clipboard, bukan toast).
/// - Windows: `clip` (bawaan).
/// - Linux: `xclip` → `xsel` → `wl-copy` (yang pertama ada).
/// Teks dikirim lewat stdin supaya karakter aneh (spasi, `&`, dll)
/// tidak pecah di shell.
/// Riwayat clipboard "Board" (Dynanotch): nomor urut clipboard OS.
/// Berubah tiap ada yang meng-copy, jadi dipakai untuk mendeteksi isi
/// baru tanpa hook global. 0 = tidak tersedia.
#[cfg(target_os = "windows")]
pub fn clipboard_sequence() -> u32 {
    use std::ffi::c_void;
    unsafe extern "system" {
        fn GetClipboardSequenceNumber() -> u32;
    }
    unsafe { GetClipboardSequenceNumber() }
}

#[cfg(not(target_os = "windows"))]
pub fn clipboard_sequence() -> u32 {
    0
}

/// Isi clipboard sebagai teks ("" bila bukan teks / kosong).
pub fn clipboard_text() -> String {
    paste_from_clipboard().unwrap_or_default()
}

pub fn copy_to_clipboard(text: &str) -> Result<(), String> {
    use std::io::Write;
    #[cfg(target_os = "windows")]
    {
        let mut cmd = Command::new("cmd");
        cmd.args(["/c", "clip"])
            .stdin(std::process::Stdio::piped());
        no_console_window(&mut cmd);
        let mut child = cmd
            .spawn()
            .map_err(|e| format!("Gagal menjalankan clip: {}", e))?;
        child
            .stdin
            .as_mut()
            .ok_or("stdin clip tidak tersedia")?
            .write_all(text.as_bytes())
            .map_err(|e| format!("Gagal menulis ke clip: {}", e))?;
        let st = child.wait().map_err(|e| format!("Gagal menunggu clip: {}", e))?;
        if st.success() {
            Ok(())
        } else {
            Err(format!("clip exit {}", st.code().unwrap_or(-1)))
        }
    }
    #[cfg(not(target_os = "windows"))]
    {
        let attempts: &[(&str, &[&str])] = &[
            ("xclip", &["-selection", "clipboard", "-i"]),
            ("xsel", &["--clipboard", "--input"]),
            ("wl-copy", &[]),
        ];
        let mut last_err = String::new();
        for (prog, args) in attempts {
            match Command::new(prog)
                .args(*args)
                .stdin(std::process::Stdio::piped())
                .spawn()
            {
                Ok(mut child) => {
                    let w = child.stdin.as_mut().unwrap().write_all(text.as_bytes());
                    if w.is_err() {
                        last_err = format!("Gagal menulis ke {}: {}", prog, w.unwrap_err());
                        continue;
                    }
                    match child.wait() {
                        Ok(st) if st.success() => return Ok(()),
                        Ok(st) => {
                            last_err = format!("{} exit {}", prog, st.code().unwrap_or(-1));
                            continue;
                        }
                        Err(e) => {
                            last_err = format!("Gagal menunggu {}: {}", prog, e);
                            continue;
                        }
                    }
                }
                Err(e) => {
                    last_err = format!("{} tidak ada: {}", prog, e);
                    continue;
                }
            }
        }
        Err(format!(
            "Clipboard tidak tersedia (xclip/xsel/wl-copy): {}",
            last_err
        ))
    }
}

/// MIME clipboard untuk ekstensi gambar (dipakai copy_image_to_clipboard).
/// `None` = bukan gambar yang didukung clipboard (C# hanya .png/.jpg/
/// .jpeg/.bmp/.webp — port tambah .gif seperti slot logo).
pub fn image_mime_for_ext(ext: &str) -> Option<&'static str> {
    match ext.to_lowercase().as_str() {
        "png" => Some("image/png"),
        "jpg" | "jpeg" => Some("image/jpeg"),
        "gif" => Some("image/gif"),
        "bmp" => Some("image/bmp"),
        "webp" => Some("image/webp"),
        _ => None,
    }
}

/// Salin file GAMBAR ke clipboard sistem sebagai gambar (bukan path teks)
/// — C# `CopySchoolLogo` (BatchViewModel.cs, logo hover overlay).
/// - Windows: PowerShell `[System.Windows.Forms.Clipboard]::SetImage`
///   (cara yang sama persis seperti C#).
/// - Linux: `xclip -selection clipboard -t <mime> -i` (byte file lewat
///   stdin) → `wl-copy --type <mime>` (yang pertama ada).
/// PR #8 (30 Nov 2026): sebelumnya port TIDAK menawarkan salin logo —
/// DESIGN §18.5 mencatat "clipboard Linux hanya teks" — itu sudah tidak
/// benar: xclip/wl-copy menerima gambar.
pub fn copy_image_to_clipboard(path: &str) -> Result<(), String> {
    let p = std::path::Path::new(path);
    let ext = p
        .extension()
        .map(|e| e.to_string_lossy().to_string())
        .unwrap_or_default();
    let mime = image_mime_for_ext(&ext)
        .ok_or_else(|| format!("Ekstensi .{} bukan gambar yang bisa disalin.", ext))?;
    let bytes = std::fs::read(p).map_err(|e| format!("Gagal membaca {}: {}", path, e))?;
    #[cfg(target_os = "windows")]
    {
        let escaped = path.replace('\'', "''");
        let script = format!(
            "Add-Type -AssemblyName System.Windows.Forms; Add-Type -AssemblyName System.Drawing; \
             $img = [System.Drawing.Image]::FromFile('{}'); \
             [System.Windows.Forms.Clipboard]::SetImage($img); $img.Dispose()",
            escaped
        );
        let mut cmd = Command::new("powershell");
        cmd.args(["-NoProfile", "-NonInteractive", "-Command", &script]);
        no_console_window(&mut cmd);
        let out = cmd
            .output()
            .map_err(|e| format!("Gagal menjalankan powershell: {}", e))?;
        if out.status.success() {
            Ok(())
        } else {
            Err("PowerShell gagal menyalin gambar ke clipboard.".to_string())
        }
    }
    #[cfg(not(target_os = "windows"))]
    {
        // xclip: byte lewat stdin; wl-copy: byte lewat stdin + --type.
        let attempts: &[(&str, &[&str])] = &[
            ("xclip", &["-selection", "clipboard", "-t", mime, "-i"]),
            ("wl-copy", &["--type", mime]),
        ];
        let mut last_err = String::new();
        for (prog, args) in attempts {
            match Command::new(prog)
                .args(*args)
                .stdin(std::process::Stdio::piped())
                .spawn()
            {
                Ok(mut child) => {
                    use std::io::Write;
                    let w = child
                        .stdin
                        .as_mut()
                        .ok_or("stdin tidak tersedia")?
                        .write_all(&bytes);
                    if w.is_err() {
                        last_err = format!("Gagal menulis ke {}: {}", prog, w.unwrap_err());
                        continue;
                    }
                    match child.wait() {
                        Ok(st) if st.success() => return Ok(()),
                        Ok(st) => {
                            last_err = format!("{} exit {}", prog, st.code().unwrap_or(-1));
                            continue;
                        }
                        Err(e) => {
                            last_err = format!("Gagal menunggu {}: {}", prog, e);
                            continue;
                        }
                    }
                }
                Err(e) => {
                    last_err = format!("{} tidak ada: {}", prog, e);
                    continue;
                }
            }
        }
        Err(format!(
            "Clipboard gambar tidak tersedia (xclip/wl-copy): {}",
            last_err
        ))
    }
}
/// - Windows: PowerShell `Get-Clipboard -Raw`.
/// - Linux: `xclip -o` → `xsel -o` → `wl-paste` (yang pertama ada).
pub fn paste_from_clipboard() -> Result<String, String> {
    #[cfg(target_os = "windows")]
    {
        let mut cmd = Command::new("powershell");
        cmd.args(["-NoProfile", "-Command", "Get-Clipboard -Raw"]);
        no_console_window(&mut cmd);
        let out = cmd
            .output()
            .map_err(|e| format!("Gagal menjalankan powershell: {}", e))?;
        if out.status.success() {
            Ok(String::from_utf8_lossy(&out.stdout).trim().to_string())
        } else {
            Err("Get-Clipboard gagal".to_string())
        }
    }
    #[cfg(not(target_os = "windows"))]
    {
        let attempts: &[(&str, &[&str])] = &[
            ("xclip", &["-selection", "clipboard", "-o"]),
            ("xsel", &["--clipboard", "--output"]),
            ("wl-paste", &[]),
        ];
        let mut last_err = String::new();
        for (prog, args) in attempts {
            match Command::new(prog).args(*args).output() {
                Ok(out) if out.status.success() => {
                    return Ok(String::from_utf8_lossy(&out.stdout).trim().to_string());
                }
                Ok(out) => {
                    last_err = format!("{} exit {}", prog, out.status.code().unwrap_or(-1));
                }
                Err(e) => {
                    last_err = format!("{} tidak ada: {}", prog, e);
                }
            }
        }
        Err(format!(
            "Clipboard tidak tersedia (xclip/xsel/wl-paste): {}",
            last_err
        ))
    }
}

/// Resolusi target sebuah shortcut Windows (`.lnk`) — C#
/// `ResolveShortcutTarget` (BatchViewModel) memakai `WScript.Shell`; di
/// port ini COM `IShellLinkW` + `IPersistFile` langsung (crate `windows`,
/// tanpa PowerShell). Mengembalikan path target bila link valid, `None`
/// bila gagal / target bukan direktori tidak diperiksa di sini.
#[cfg(target_os = "windows")]
pub fn resolve_shortcut(lnk: &str) -> Option<String> {
    use windows::core::{Interface, HSTRING};
    use windows::Win32::System::Com::{
        CoCreateInstance, CoInitializeEx, CoUninitialize, IPersistFile, CLSCTX_INPROC_SERVER,
        COINIT_APARTMENTTHREADED, STGM_READ,
    };
    use windows::Win32::UI::Shell::{IShellLinkW, ShellLink, SLGP_RAWPATH};

    struct ComSta(bool);
    impl Drop for ComSta {
        fn drop(&mut self) {
            if self.0 {
                unsafe { CoUninitialize() }
            }
        }
    }

    unsafe {
        let hr = CoInitializeEx(None, COINIT_APARTMENTTHREADED);
        // RPC_E_CHANGED_MODE = thread sudah MTA; COM tetap bisa dipakai,
        // jadi jangan gagal hanya karena mode berbeda.
        let _com = ComSta(hr.is_ok());
        let link: IShellLinkW = CoCreateInstance(&ShellLink, None, CLSCTX_INPROC_SERVER).ok()?;
        let persist: IPersistFile = link.cast().ok()?;
        persist.Load(&HSTRING::from(lnk), STGM_READ).ok()?;
        let mut buf = [0u16; 1024];
        link.GetPath(&mut buf, std::ptr::null_mut(), SLGP_RAWPATH.0 as u32)
            .ok()?;
        let len = buf.iter().position(|c| *c == 0).unwrap_or(0);
        if len == 0 {
            return None;
        }
        Some(String::from_utf16_lossy(&buf[..len]))
    }
}

#[cfg(not(target_os = "windows"))]
pub fn resolve_shortcut(_lnk: &str) -> Option<String> {
    None
}

/// Buka path dengan aplikasi default OS (C# `Process.Start(path)`):
/// folder -> Explorer, file -> aplikasi default.
/// - Windows: `cmd /c start`.
/// - Linux: `xdg-open`.
pub fn open_path(path: &str) -> Result<(), String> {
    let p = path.trim();
    if p.is_empty() {
        return Err("Path kosong".to_string());
    }
    #[cfg(target_os = "windows")]
    {
        let mut cmd = Command::new("cmd");
        cmd.args(["/c", "start", "", p]);
        no_console_window(&mut cmd);
        cmd.spawn()
            .map_err(|e| format!("Gagal membuka {}: {}", p, e))?;
        Ok(())
    }
    #[cfg(not(target_os = "windows"))]
    {
        Command::new("xdg-open")
            .arg(p)
            .spawn()
            .map_err(|e| format!("Gagal membuka {}: {}", p, e))?;
        Ok(())
    }
}

/// Pindah path ke Recycle Bin / Trash (C# `Microsoft.VisualBasic.
/// FileIO.FileSystem.DeleteFile(path, RecycleOption.SendToRecycleBin)`).
/// - Windows: COM `Shell.Application` `NameSpace(0xA).MoveHere`.
/// - Linux: freedesktop Trash (`~/.local/share/Trash/files` +
///   `.trashinfo`); tanpa crate `trash` (tidak ada di cache offline).
/// Mengembalikan Ok(()) bila berhasil; Err(pesan) bila gagal — pemanggil
/// memutuskan fallback (hapus permanen dengan konfirmasi).
/// Salin satu path rekursif tanpa progress (untuk fallback trash lintas
/// filesystem). Symlink disalin sebagai symlink, bukan mengikuti target.
#[cfg(not(target_os = "windows"))]
fn copy_tree_plain(src: &std::path::Path, dst: &std::path::Path) -> Result<(), String> {
    let md = std::fs::symlink_metadata(src).map_err(|e| e.to_string())?;
    if md.file_type().is_symlink() {
        let target = std::fs::read_link(src).map_err(|e| e.to_string())?;
        #[cfg(unix)]
        std::os::unix::fs::symlink(&target, dst).map_err(|e| e.to_string())?;
        #[cfg(not(unix))]
        std::fs::copy(src, dst).map_err(|e| e.to_string())?;
        return Ok(());
    }
    if md.is_dir() {
        std::fs::create_dir_all(dst).map_err(|e| e.to_string())?;
        for ent in std::fs::read_dir(src).map_err(|e| e.to_string())? {
            let ent = ent.map_err(|e| e.to_string())?;
            copy_tree_plain(&ent.path(), &dst.join(ent.file_name()))?;
        }
        Ok(())
    } else {
        std::fs::copy(src, dst).map_err(|e| e.to_string())?;
        Ok(())
    }
}

pub fn move_to_trash(path: &str) -> Result<(), String> {
    let p = std::path::Path::new(path);
    if !p.exists() && std::fs::symlink_metadata(p).is_err() {
        return Err(format!("{} tidak ditemukan", path));
    }
    #[cfg(target_os = "windows")]
    {
        // PowerShell COM; path di-escape untuk single-quote.
        let esc = path.replace('\'', "''");
        let script = format!(
            "$s = New-Object -ComObject Shell.Application; \
             $s.NameSpace(0xA).MoveHere('{}')",
            esc
        );
        let mut cmd = Command::new("powershell");
        cmd.args(["-NoProfile", "-Command", &script]);
        no_console_window(&mut cmd);
        let out = cmd
            .output()
            .map_err(|e| format!("Gagal menjalankan PowerShell: {}", e))?;
        if out.status.success() {
            Ok(())
        } else {
            Err(format!(
                "Gagal memindahkan ke Recycle Bin: {}",
                String::from_utf8_lossy(&out.stderr).trim()
            ))
        }
    }
    #[cfg(not(target_os = "windows"))]
    {
        let home = std::env::var("HOME").map_err(|_| "HOME tidak disetting".to_string())?;
        let trash_files = std::path::Path::new(&home).join(".local/share/Trash/files");
        let trash_info = std::path::Path::new(&home).join(".local/share/Trash/info");
        std::fs::create_dir_all(&trash_files).map_err(|e| e.to_string())?;
        std::fs::create_dir_all(&trash_info).map_err(|e| e.to_string())?;
        let name = p
            .file_name()
            .map(|n| n.to_string_lossy().into_owned())
            .unwrap_or_else(|| "item".to_string());
        let mut dest = trash_files.join(&name);
        let mut n = 2;
        while dest.exists() || std::fs::symlink_metadata(&dest).is_ok() {
            dest = trash_files.join(format!("{} {}", name, n));
            n += 1;
        }
        // Path asal absolut untuk .trashinfo (spec freedesktop: Path =
        // lokasi asal, bukan lokasi di Trash) — dihitung SEBELUM pindah.
        let orig_abs = std::fs::canonicalize(p).unwrap_or_else(|_| p.to_path_buf());
        match std::fs::rename(p, &dest) {
            Ok(()) => {}
            // Lintas filesystem (mis. /tmp tmpfs vs /home): rename gagal
            // EXDEV — spec freedesktop: salin lalu hapus.
            Err(e) if e.kind() == std::io::ErrorKind::CrossesDevices => {
                copy_tree_plain(p, &dest)?;
                if p.is_dir() && !p.is_symlink() {
                    std::fs::remove_dir_all(p).map_err(|e| e.to_string())?;
                } else {
                    std::fs::remove_file(p).map_err(|e| e.to_string())?;
                }
            }
            Err(e) => return Err(e.to_string()),
        }
        // File .trashinfo (spec freedesktop): Path absolut asal + tanggal hapus.
        let info_name = format!(
            "{}.trashinfo",
            dest.file_name().unwrap().to_string_lossy()
        );
        let now = chrono::Local::now().format("%Y-%m-%dT%H:%M:%S").to_string();
        let content = format!("[Trash Info]\nPath={}\nDeletionDate={}\n", orig_abs.display(), now);
        let _ = std::fs::write(trash_info.join(info_name), content);
        Ok(())
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn no_console_window_keeps_command_usable() {
        // Item 14 (3 Des 2026): helper CREATE_NO_WINDOW tidak boleh
        // merusak spawn — di Linux ini no-op, di Windows hanya tambah
        // creation flag (argumen + return code tetap sama).
        let mut cmd = Command::new("echo");
        cmd.arg("ok");
        no_console_window(&mut cmd);
        let out = cmd.output().expect("echo tersedia");
        assert!(out.status.success());
        assert_eq!(String::from_utf8_lossy(&out.stdout).trim(), "ok");
    }

    #[test]
    fn win_filter_parts_windows_style() {
        let (label, globs) =
            win_filter_parts("Dokumen (*.doc;*.docx;*.pdf)|*.doc;*.docx;*.pdf");
        assert_eq!(label, "Dokumen");
        assert_eq!(globs, "*.doc *.docx *.pdf");
    }

    #[test]
    fn win_filter_parts_plain_globs() {
        let (label, globs) = win_filter_parts("*.pdf;*.doc");
        assert_eq!(label, "File");
        assert_eq!(globs, "*.pdf *.doc");
    }

    #[test]
    fn hresult_desc_known_codes() {
        assert_eq!(
            hresult_desc(0x8000_4002u32 as i32),
            "E_NOINTERFACE (No such interface supported) (0x80004002)"
        );
        assert_eq!(
            hresult_desc(0x8007_04C7u32 as i32),
            "ERROR_CANCELLED (user batal) (0x800704C7)"
        );
        assert_eq!(
            hresult_desc(0x8001_0106u32 as i32),
            "RPC_E_CHANGED_MODE (thread sudah COM MTA) (0x80010106)"
        );
        assert_eq!(hresult_desc(0x1234_5678u32 as i32), "HRESULT 0x12345678");
    }
    #[test]
    fn win_filter_parts_empty() {
        let (label, globs) = win_filter_parts("");
        assert_eq!(label, "File");
        assert_eq!(globs, "");
    }

    #[test]
    fn image_mime_for_ext_known() {
        // PR #8 (30 Nov 2026): pemetaan MIME untuk salin gambar.
        assert_eq!(image_mime_for_ext("png"), Some("image/png"));
        assert_eq!(image_mime_for_ext("JPG"), Some("image/jpeg"));
        assert_eq!(image_mime_for_ext("jpeg"), Some("image/jpeg"));
        assert_eq!(image_mime_for_ext("gif"), Some("image/gif"));
        assert_eq!(image_mime_for_ext("bmp"), Some("image/bmp"));
        assert_eq!(image_mime_for_ext("webp"), Some("image/webp"));
        assert_eq!(image_mime_for_ext("pdf"), None);
        assert_eq!(image_mime_for_ext(""), None);
    }
}
