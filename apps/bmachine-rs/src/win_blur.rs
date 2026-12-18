//! Blur latar window di Windows — DwmEnableBlurBehindWindow (3 Des 2026, item 6).
//!
//! Masalah: Slint 1.19.1 TIDAK punya backdrop-blur (item 7a — dicek di
//! source compiler registry cargo), jadi dialog logout tidak bisa blur
//! dari dalam .slint. Keputusan abeng: "blur logout boleh cara lain
//! saja kalau tidak bisa blur" — caranya: dialog logout jadi window OS
//! terpisah (ExitConfirmWindow) dan blur diterapkan di sini, di sisi
//! Win32, sesudah window tampil.
//!
//! API yang dipakai — `DwmEnableBlurBehindWindow` (dwmapi, DWM):
//! API blur-behind DWM yang TERDOKUMENTASI dan benar untuk Windows
//! 10/11. Dipilih atas `SetWindowCompositionAttribute`
//! (ACCENT_ENABLE_BLURBEHIND) karena tiga alasan:
//! 1. winit 0.30.13 (backend Slint 1.19.1) SUDAH memanggil API ini
//!    untuk setiap window transparan — di `on_create`, dengan region
//!    KOSONG (`CreateRectRgn(0, 0, -1, -1)`), supaya window sepenuhnya
//!    transparan tanpa blur. Memanggilnya lagi di sini dengan region
//!    NULL (= seluruh window) hanya mengubah region blur-nya —
//!    mekanisme yang sama, window yang sama, risiko paling kecil.
//! 2. `SetWindowCompositionAttribute` TIDAK TERDOKUMENTASI dan TIDAK
//!    ADA di crate `windows` 0.62 (grep registry: nol hasil) —
//!    memakainya butuh deklarasi FFI mentah + struct ACCENT_POLICY
//!    buatan sendiri, tanpa keuntungan yang dibutuhkan di sini
//!    (tint akrilik tidak perlu — dimmer digambar Slint sendiri).
//! 3. Region NULL = blur mengikuti ukuran window (aman saat resize);
//!    tidak ada region GDI yang harus dibuat/dihapus.
//!
//! Cara kerja: DWM meng-blur konten DI BELAKANG window di seluruh
//! area client, lalu mengomposit permukaan window di atasnya. Piksel
//! permukaan yang transparan (latar window Slint `background:
//! transparent`) menampilkan latar yang sudah blur; dimmer Slint
//! semi-transparan (#66000000) + kartu opaque digambar di atasnya.
//!
//! Catatan winit: ada FIXME di event_loop winit — bila komposisi DWM
//! berubah (WM_DWMCOMPOSITIONCHANGED), winit TIDAK memanggil ulang
//! DwmEnableBlurBehindWindow. Praktisnya komposisi DWM di Windows
//! 10/11 selalu aktif, jadi blur bertahan; bila suatu saat mati,
//! window tetap tampil (dimmer saja, tanpa blur) — bukan crash.

/// Nyalakan blur-behind DWM untuk window Slint ini (seluruh area window).
///
/// Mengembalikan true bila blur berhasil diterapkan (atau bila platform
/// ini tidak punya API blur — di luar Windows selalu true: window OS +
/// dimmer Slint adalah implementasinya di sana). False HANYA bila
/// pemanggilan DWM gagal / HWND belum tersedia — pemanggil WAJIB jatuh
/// ke overlay lama, jangan tampil tanpa blur.
pub fn apply_blur_behind_window(win: &slint::Window) -> bool {
    #[cfg(target_os = "windows")]
    {
        imp::apply_blur_behind_window(win)
    }
    #[cfg(not(target_os = "windows"))]
    {
        let _ = win;
        true
    }
}

#[cfg(target_os = "windows")]
mod imp {
    use raw_window_handle::{HasWindowHandle, RawWindowHandle};
    use windows::Win32::Foundation::HWND;
    use windows::Win32::Graphics::Dwm::{DwmEnableBlurBehindWindow, DWM_BB_ENABLE, DWM_BLURBEHIND};
    use windows::Win32::Graphics::Gdi::HRGN;

    pub fn apply_blur_behind_window(win: &slint::Window) -> bool {
        // HWND window Slint — butuh fitur Slint `raw-window-handle-06`
        // (Cargo.toml). Belum tersedia sebelum window tampil.
        // Pola yang sama seperti os_drag::begin_os_drag: `window_handle()`
        // mengembalikan temporary — harus diikat dulu supaya `handle`
        // tidak meminjam nilai yang sudah dibebaskan.
        let binding = win.window_handle();
        let Ok(handle) = binding.window_handle() else {
            return false;
        };
        let RawWindowHandle::Win32(h) = handle.as_raw() else {
            return false;
        };
        let hwnd = HWND(h.hwnd.get() as *mut core::ffi::c_void);
        // dwFlags = DWM_BB_ENABLE saja (tanpa DWM_BB_BLURREGION) +
        // hRgnBlur NULL = blur di SELURUH area client window.
        let bb = DWM_BLURBEHIND {
            dwFlags: DWM_BB_ENABLE,
            fEnable: true.into(),
            hRgnBlur: HRGN(std::ptr::null_mut()),
            fTransitionOnMaximized: false.into(),
        };
        unsafe { DwmEnableBlurBehindWindow(hwnd, &bb) }.is_ok()
    }
}
