//! Drag & drop file dari Windows Explorer (paritas `AllowDrop` C#).
//!
//! Slint 1.19 TIDAK punya API drop file (backend winit tidak menangani
//! `DroppedFile`), jadi jalur ini memakai Win32 langsung:
//! `DragAcceptFiles` + subclass window (`SetWindowSubclass`) yang hanya
//! mencegat `WM_DROPFILES`; pesan lain diteruskan ke `DefSubclassProc`
//! sehingga perilaku window tidak berubah.
//!
//! Hasil drop dikumpulkan di antrean global lalu dikuras timer UI
//! (`poll`) — jadi tidak ada pekerjaan berat di dalam window-proc.

#[cfg(windows)]
pub use imp::{hwnd_of, install, poll};

#[cfg(windows)]
mod imp {
    use std::path::PathBuf;
    use std::sync::Mutex;
    use windows::Win32::Foundation::{HWND, LPARAM, LRESULT, WPARAM};
    use windows::Win32::UI::Shell::{
        DefSubclassProc, DragAcceptFiles, DragFinish, DragQueryFileW, SetWindowSubclass, HDROP,
    };
    use windows::Win32::UI::WindowsAndMessaging::WM_DROPFILES;

    /// Antrean drop: satu entri = satu operasi drop (daftar path).
    static DROPS: Mutex<Vec<Vec<PathBuf>>> = Mutex::new(Vec::new());

    unsafe extern "system" fn subclass_proc(
        hwnd: HWND,
        msg: u32,
        wparam: WPARAM,
        lparam: LPARAM,
        _id: usize,
        _data: usize,
    ) -> LRESULT {
        if msg == WM_DROPFILES {
            let hdrop = HDROP(wparam.0 as *mut core::ffi::c_void);
            let count = DragQueryFileW(hdrop, u32::MAX, None);
            let mut paths: Vec<PathBuf> = Vec::new();
            for i in 0..count {
                let len = DragQueryFileW(hdrop, i, None);
                if len == 0 {
                    continue;
                }
                let mut buf = vec![0u16; (len + 1) as usize];
                let got = DragQueryFileW(hdrop, i, Some(&mut buf));
                if got == 0 {
                    continue;
                }
                let s = String::from_utf16_lossy(&buf[..got as usize]);
                if !s.is_empty() {
                    paths.push(PathBuf::from(s));
                }
            }
            let _ = DragFinish(hdrop);
            if !paths.is_empty() {
                if let Ok(mut q) = DROPS.lock() {
                    q.push(paths);
                }
            }
            return LRESULT(0);
        }
        DefSubclassProc(hwnd, msg, wparam, lparam)
    }

    /// HWND dari window Slint (untuk dipasangi drop).
    pub fn hwnd_of(win: &slint::Window) -> Option<isize> {
        use raw_window_handle::{HasWindowHandle, RawWindowHandle};
        let binding = win.window_handle();
        let handle = binding.window_handle().ok()?;
        match handle.as_raw() {
            RawWindowHandle::Win32(h) => Some(h.hwnd.get() as isize),
            _ => None,
        }
    }

    /// Aktifkan drop pada window (HWND mentah). Aman dipanggil sekali.
    pub fn install(hwnd: isize) {
        unsafe {
            let h = HWND(hwnd as *mut core::ffi::c_void);
            DragAcceptFiles(h, true);
            let _ = SetWindowSubclass(h, Some(subclass_proc), 1, 0);
        }
    }

    /// Ambil semua drop yang menunggu (dipanggil timer UI ~200 ms).
    pub fn poll() -> Vec<Vec<PathBuf>> {
        let mut out = Vec::new();
        if let Ok(mut q) = DROPS.lock() {
            std::mem::swap(&mut out, &mut *q);
        }
        out
    }
}

#[cfg(not(windows))]
pub fn hwnd_of(_win: &slint::Window) -> Option<isize> {
    None
}

#[cfg(not(windows))]
pub fn install(_hwnd: isize) {}

#[cfg(not(windows))]
pub fn poll() -> Vec<Vec<std::path::PathBuf>> {
    Vec::new()
}
