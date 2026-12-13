//! Drag & drop dari Windows Explorer DENGAN highlight saat file melayang.
//!
//! Versi lama (`win_drop`) memakai `DragAcceptFiles` + `WM_DROPFILES`: drop
//! diterima, tapi aplikasi tidak pernah tahu posisi kursor SEBELUM tombol
//! dilepas — jadi kotak drop tidak mungkin menyala saat drag melayang.
//!
//! Modul ini mendaftarkan `IDropTarget` (OLE) sendiri: `DragEnter`/`DragOver`
//! memberi koordinat kursor, `DragLeave` saat keluar, `Drop` saat dilepas.
//! Semua event masuk antrean global; timer UI (250 ms) mengubahnya jadi
//! properti Slint (`drag-active`, `drag-x`, `drag-y`) dan memproses path.
//!
//! Catatan: setelah `RegisterDragDrop`, `WM_DROPFILES` tidak lagi dikirim —
//! `DragAcceptFiles` pada window yang sama jadi tidak relevan.

#[cfg(windows)]
pub use imp::{install, poll, DragEvent};

#[cfg(windows)]
mod imp {
    use std::path::PathBuf;
    use std::sync::Mutex;

    use windows::core::{implement, Ref};
    use windows::Win32::Foundation::{HWND, POINT, POINTL};
    use windows::Win32::Graphics::Gdi::ScreenToClient;
    use windows::Win32::System::Com::{
        IDataObject, DVASPECT_CONTENT, FORMATETC, STGMEDIUM, TYMED_HGLOBAL,
    };
    use windows::Win32::System::Ole::{
        IDropTarget, IDropTarget_Impl, OleInitialize, RegisterDragDrop, ReleaseStgMedium, CF_HDROP,
        DROPEFFECT, DROPEFFECT_COPY, DROPEFFECT_NONE,
    };
    use windows::Win32::System::SystemServices::MODIFIERKEYS_FLAGS;
    use windows::Win32::UI::Shell::{DragQueryFileW, HDROP};


    /// Satu kejadian drag dari sisi OS.
    pub enum DragEvent {
        /// Kursor drag berada di atas window, koordinat CLIENT dalam px logis.
        Over { x: f32, y: f32 },
        /// Kursor drag meninggalkan window / drag dibatalkan.
        Leave,
        /// File dilepas.
        Drop(Vec<PathBuf>),
    }

    static EVENTS: Mutex<Vec<DragEvent>> = Mutex::new(Vec::new());
    static HWND_CELL: Mutex<isize> = Mutex::new(0);
    static SCALE_CELL: Mutex<f32> = Mutex::new(1.0);

    fn push(ev: DragEvent) {
        if let Ok(mut q) = EVENTS.lock() {
            // Batasi antrean: drag cepat menghasilkan ratusan DragOver.
            if q.len() > 64 {
                q.clear();
            }
            q.push(ev);
        }
    }

    fn hwnd() -> HWND {
        let h = HWND_CELL.lock().map(|g| *g).unwrap_or(0);
        HWND(h as *mut core::ffi::c_void)
    }

    fn scale() -> f32 {
        let s = SCALE_CELL.lock().map(|g| *g).unwrap_or(1.0);
        if s > 0.1 { s } else { 1.0 }
    }

    /// Terjemahkan titik SCREEN dari OLE ke koordinat client logis Slint.
    fn to_client(pt: &POINTL) -> (f32, f32) {
        let mut p = POINT {
            x: pt.x,
            y: pt.y,
        };
        unsafe {
            let _ = ScreenToClient(hwnd(), &mut p);
        }
        let s = scale();
        (p.x as f32 / s, p.y as f32 / s)
    }

    unsafe fn paths_of(data: Ref<IDataObject>) -> Vec<PathBuf> {
        let Some(obj) = data.as_ref() else {
            return Vec::new();
        };
        let fmt = FORMATETC {
            cfFormat: CF_HDROP.0,
            ptd: core::ptr::null_mut(),
            dwAspect: DVASPECT_CONTENT.0,
            lindex: -1,
            tymed: TYMED_HGLOBAL.0 as u32,
        };
        let mut medium: STGMEDIUM = match obj.GetData(&fmt) {
            Ok(m) => m,
            Err(_) => return Vec::new(),
        };
        let hdrop = HDROP(medium.u.hGlobal.0 as *mut core::ffi::c_void);
        let count = DragQueryFileW(hdrop, u32::MAX, None);
        let mut out = Vec::new();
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
                out.push(PathBuf::from(s));
            }
        }
        ReleaseStgMedium(&mut medium);
        out
    }

    #[implement(IDropTarget)]
    struct Target;

    impl IDropTarget_Impl for Target_Impl {
        fn DragEnter(
            &self,
            _data: Ref<IDataObject>,
            _keys: MODIFIERKEYS_FLAGS,
            pt: &POINTL,
            effect: *mut DROPEFFECT,
        ) -> windows::core::Result<()> {
            let (x, y) = to_client(pt);
            push(DragEvent::Over { x, y });
            unsafe {
                if !effect.is_null() {
                    *effect = DROPEFFECT_COPY;
                }
            }
            Ok(())
        }

        fn DragOver(
            &self,
            _keys: MODIFIERKEYS_FLAGS,
            pt: &POINTL,
            effect: *mut DROPEFFECT,
        ) -> windows::core::Result<()> {
            let (x, y) = to_client(pt);
            push(DragEvent::Over { x, y });
            unsafe {
                if !effect.is_null() {
                    *effect = DROPEFFECT_COPY;
                }
            }
            Ok(())
        }

        fn DragLeave(&self) -> windows::core::Result<()> {
            push(DragEvent::Leave);
            Ok(())
        }

        fn Drop(
            &self,
            data: Ref<IDataObject>,
            _keys: MODIFIERKEYS_FLAGS,
            pt: &POINTL,
            effect: *mut DROPEFFECT,
        ) -> windows::core::Result<()> {
            let (x, y) = to_client(pt);
            push(DragEvent::Over { x, y });
            let paths = unsafe { paths_of(data) };
            let empty = paths.is_empty();
            if empty {
                push(DragEvent::Leave);
            } else {
                push(DragEvent::Drop(paths));
            }
            unsafe {
                if !effect.is_null() {
                    *effect = if empty { DROPEFFECT_NONE } else { DROPEFFECT_COPY };
                }
            }
            Ok(())
        }
    }

    /// Pasang drop target OLE pada window (sekali per window).
    pub fn install(hwnd_raw: isize, scale_factor: f32) {
        unsafe {
            let _ = OleInitialize(None);
            if let Ok(mut h) = HWND_CELL.lock() {
                *h = hwnd_raw;
            }
            if let Ok(mut s) = SCALE_CELL.lock() {
                *s = scale_factor;
            }
            let target: IDropTarget = Target.into();
            let hwnd = HWND(hwnd_raw as *mut core::ffi::c_void);
            if let Err(e) = RegisterDragDrop(hwnd, &target) {
                eprintln!("[drop] RegisterDragDrop gagal: {e:?} (fallback WM_DROPFILES aktif)");
            }
        }
    }

    /// Kuras antrean event drag (dipanggil timer UI).
    pub fn poll() -> Vec<DragEvent> {
        match EVENTS.lock() {
            Ok(mut q) => {
                if q.is_empty() {
                    Vec::new()
                } else {
                    core::mem::take(&mut *q)
                }
            }
            Err(_) => Vec::new(),
        }
    }
}
