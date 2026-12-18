//! Drag window lewat OS (Windows Snap / FancyZones) — 1 Des 2026.
//!
//! Masalah (keluhan abeng 1 Des 08:21): saat window chrome bukan native
//! (custom / frameless), window tidak bisa masuk Windows Snap atau
//! FancyZones dan tidak bisa di-resize dari tepi.
//!
//! Akar masalahnya dua:
//! 1. **Drag titlebar manual.** Semua titlebar (utama + sekunder)
//!    menggeser window lewat `set_position` per gerakan mouse
//!    (`on_move_window` di main.rs). OS tidak pernah melihat "caption
//!    drag", jadi drag-ke-tepi (Aero Snap) dan FancyZones — yang
//!    mengait ke drag loop OS — tidak pernah terpicu.
//! 2. **Zona resize 0px.** Slint 1.19.1 sudah punya mekanisme resize
//!    frameless (`drag_resize_window.rs` di backend winit: kursor di
//!    dekat tepi → `drag_resize_window`), tapi lebar zonanya dibaca
//!    dari properti Window `resize-border-width` yang default-nya 0.
//!    Aplikasi tidak pernah mengesetnya → resize dari tepi tidak
//!    pernah terpicu. Perbaikannya di .slint (`resize-border-width:
//!    8px`), bukan di sini.
//!
//! Perbaikan di sini (drag saja): saat pointer ditekan di titlebar,
//! .slint memanggil callback `drag-start` → fungsi ini meneruskan
//! drag ke OS dengan mekanisme yang SAMA persis seperti
//! `winit::Window::drag_window` (winit 0.30, `handle_os_dragging`):
//! `ReleaseCapture()` + `PostMessageW(WM_NCLBUTTONDOWN, HTCAPTION)`.
//! OS mengambil alih drag loop sampai tombol dilepas, sehingga snap
//! + FancyZones bekerja seperti window native.
//!
//! FFI user32 mentah (pola `src/fullscreen.rs`, tanpa crate baru —
//! `windows-sys` tidak ada di cache offline). Windows-only; di Linux
//! fungsi ini no-op dan drag manual `set_position` tetap dipakai.

/// Mulai drag OS untuk window Slint ini. Aman dipanggil kapan saja:
/// bila HWND belum tersedia (window belum tampil) atau bukan Windows,
/// tidak terjadi apa-apa.
pub fn begin_os_drag(win: &slint::Window) {
    #[cfg(target_os = "windows")]
    {
        imp::begin_os_drag(win);
    }
    #[cfg(not(target_os = "windows"))]
    {
        let _ = win;
    }
}

/// Geser window secara manual (dipakai drag titlebar di Linux).
///
/// Di Windows ini NO-OP — dan itu sengaja (bug 2 Des 2026, laporan
/// abeng: window NEMPEL ke mouse sesudah klik dilepas). Penyebabnya:
/// .slint memanggil `begin_os_drag` DAN drag manual bersamaan; flag
/// `dragging` di .slint hanya dibersihkan saat pointer-up, tapi loop
/// drag OS menelan event button-up sehingga flag macet `true` dan
/// setiap gerakan mouse sesudahnya memanggil `set_position` lewat
/// `on_move_window`. Dengan mematikan drag manual di Windows, flag
/// yang macet itu tidak lagi menggerakkan window — drag sepenuhnya
/// ditangani loop drag OS (snap + FancyZones tetap jalan).
///
/// Di Linux `begin_os_drag` no-op, jadi drag manual inilah satu-satunya
/// jalur — tetap dipakai.
///
/// JANGAN dipakai untuk drag Dynamic Bar (notch): notch TIDAK memakai
/// OS drag sama sekali (manual murni + ada logika clamp layar), jadi
/// handler `on_move_window`-nya harus tetap `set_position` langsung.
pub fn move_window_manual(win: &slint::Window, dx: f32, dy: f32) {
    #[cfg(not(target_os = "windows"))]
    {
        let scale = win.scale_factor();
        let pos = win.position();
        win.set_position(slint::PhysicalPosition::new(
            pos.x + (dx * scale) as i32,
            pos.y + (dy * scale) as i32,
        ));
    }
    #[cfg(target_os = "windows")]
    {
        let _ = (win, dx, dy);
    }
}

/// Pack posisi kursor layar (x, y) ke lparam WM_NCLBUTTONDOWN
/// (MAKELPARAM: word rendah = x, word tinggi = y).
#[cfg_attr(not(target_os = "windows"), allow(dead_code))]
fn pack_lparam(x: i32, y: i32) -> isize {
    (((y as isize) << 16) | ((x as isize) & 0xFFFF)) as isize
}

#[cfg(target_os = "windows")]
mod imp {
    use raw_window_handle::{HasWindowHandle, RawWindowHandle};

    use super::pack_lparam;

    #[repr(C)]
    struct Point {
        x: i32,
        y: i32,
    }

    // FFI user32 mentah — pola src/fullscreen.rs (tanpa crate baru).
    #[link(name = "user32")]
    unsafe extern "C" {
        fn ReleaseCapture() -> i32;
        fn PostMessageW(hwnd: isize, msg: u32, wparam: usize, lparam: isize) -> i32;
        fn GetCursorPos(point: *mut Point) -> i32;
    }

    const WM_NCLBUTTONDOWN: u32 = 0x00A1;
    const HTCAPTION: usize = 2;

    pub fn begin_os_drag(win: &slint::Window) {
        // HWND window Slint — butuh fitur Slint `raw-window-handle-06`
        // (Cargo.toml). Belum tersedia sebelum window tampil.
        // `win.window_handle()` mengembalikan temporary — harus diikat dulu
        // supaya `handle` tidak meminjam nilai yang sudah dibebaskan
        // (borrow error, hanya ketahuan saat build Windows; di Linux
        // kode ini di-cfg-out sehingga build VM lolos).
        let binding = win.window_handle();
        let Ok(handle) = binding.window_handle() else {
            return;
        };
        let RawWindowHandle::Win32(h) = handle.as_raw() else {
            return;
        };
        let hwnd = h.hwnd.get() as isize;
        // Posisi kursor layar saat ini — sama seperti winit.
        let mut pt = Point { x: 0, y: 0 };
        let lparam = if unsafe { GetCursorPos(&mut pt) } != 0 {
            pack_lparam(pt.x, pt.y)
        } else {
            0
        };
        unsafe {
            ReleaseCapture();
            PostMessageW(hwnd, WM_NCLBUTTONDOWN, HTCAPTION, lparam);
        }
    }
}

#[cfg(test)]
mod tests {
    use super::pack_lparam;

    #[test]
    fn pack_lparam_low_word_x_high_word_y() {
        // (100, 200) -> 0x00C80064.
        assert_eq!(pack_lparam(100, 200), 0x00C8_0064);
        assert_eq!(pack_lparam(0, 0), 0);
        // Koordinat negatif (monitor kiri/atas) terbungkus 16 bit.
        assert_eq!(pack_lparam(-1, -1), -1);
    }
}
