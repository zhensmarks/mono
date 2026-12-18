//! Deteksi window lain di layar untuk Auto-hide Dynamic Island
//! (ref layzee / Dynanotch, abeng 28 Nov 11:58–11:59; perilaku
//! cursor-to-top diselaraskan ke layzee 29 Nov 2026).
//!
//! Tiga tingkat tampilan notch (mode Notch):
//! - Normal (tidak ada window maksimal/fullscreen) → pill penuh 150×32.
//! - Window lain MAKSIMAL (mis. browser) → garis tipis 4px di tengah
//!   atas — tidak nutupin tombol close tab.
//! - Window lain FULLSCREEN (video / game) → notch HILANG TOTAL.
//!   Muncul lagi saat kursor ke tepi atas layar (layzee) — dicek
//!   tiap tick auto-hide 500ms.
//! Mode Avatar Pet: maksimal → pet tetap tampil (blob tidak duduk di
//! tab bar); fullscreen → hilang juga (blob di atas game sama
//! mengganggunya).
//!
//! Pemetaan 3 style layzee → 3 tampilan BMachine (abeng 29 Nov 2026):
//! - layzee "Dynamic Island" (mengambang) ≈ BMachine "Pill"
//!   (mengambang + margin atas PILL_TOP_MARGIN_LOGICAL).
//! - layzee "Notch" (nempel flush di atas) ≈ BMachine "Notch"
//!   (Aksara, y=0).
//! - layzee "Bubble" (cuma Zee/maskot) ≈ BMachine "Pet" (Avatar Pet).
//!
//! Deteksi:
//! - Windows: Win32 mentah (`GetForegroundWindow` + `GetWindowRect`
//!   vs ukuran layar + work area; `GetCursorPos` untuk cursor)
//!   lewat FFI `extern "C"` — TANPA crate baru (`windows-sys`
//!   tidak ada di cache offline).
//! - Linux: x11rb — `_NET_ACTIVE_WINDOW` + `_NET_WM_STATE`
//!   (FULLSCREEN / MAXIMIZED_VERT+HORZ) bila ada window manager;
//!   fallback geometri (jendela viewable terbesar) bila tidak ada WM
//!   (mis. Xvfb saat verifikasi); `query_pointer` untuk cursor.
//!
//! BATAS YANG JUJUR (bukan klaim): pemicu tingkat 2 adalah "window
//! foreground MAKSIMAL", BUKAN "video sedang diputar". Deteksi
//! "video sedang diputar" yang sebenarnya butuh Windows SMTC
//! (GlobalSystemMediaTransportControlsSessionManager, WinRT/COM) —
//! tidak diimplementasikan: plumbing COM/WinRT mentah tidak bisa
//! diuji dari VM Linux ini, dan `windows` crate tidak ada di cache
//! offline. Konsekuensinya: browser berjendela (tidak maksimal)
//! yang memutar video tetap menampilkan pill penuh, dan aplikasi
//! maksimal apa pun (bukan hanya browser) mendapat garis tipis.
//! Bila abeng minta deteksi video beneran, itu pekerjaan SMTC di
//! PC Windows asli (lihat "Masih terbuka" di PERUBAHAN.md).

/// Keadaan window foreground (aplikasi lain) terhadap layar.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum ScreenState {
    /// Tidak ada window maksimal/fullscreen.
    Normal,
    /// Window foreground menutupi work area (layar minus taskbar)
    /// tapi bukan fullscreen — mis. browser maksimal.
    Maximized,
    /// Window foreground menutupi SELURUH layar — video/game
    /// fullscreen.
    Fullscreen,
}

/// Tampilan notch yang diinginkan.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum BarDisplay {
    /// Pill penuh (150×32 notch / blob 84×84 pet).
    Full,
    /// Garis tipis 4px (hanya mode notch).
    ThinLine,
    /// Window bar disembunyikan total (Rust `w.hide()`).
    Hidden,
}

/// Aturan tampilan: fungsi murni (di-unit-test).
/// - `auto_hide` mati → selalu pill penuh (perilaku lama).
/// - Fullscreen → hilang, apa pun modenya.
/// - Maksimal → garis tipis (notch) / tetap tampil (pet).
/// - Normal → pill penuh.
pub fn decide_bar_display(mode: &str, state: ScreenState, auto_hide: bool) -> BarDisplay {
    if !auto_hide {
        return BarDisplay::Full;
    }
    match state {
        ScreenState::Fullscreen => BarDisplay::Hidden,
        ScreenState::Maximized => {
            if mode == "pet" {
                BarDisplay::Full
            } else {
                BarDisplay::ThinLine
            }
        }
        ScreenState::Normal => BarDisplay::Full,
    }
}

/// Zona tepi atas layar (physical px) untuk "kursor ke atas"
/// ala layzee: bila kursor ada di zona ini, island yang sedang
/// auto-hide (Hidden/ThinLine) tampil lagi (Full). Dicek tiap
/// tick auto-hide 500ms. Nilai 10 px (physical) — cukup lebar
/// supaya mudah kena, cukup tipis supaya tidak ketrigger saat
/// kursor sekadar lewat di dekat atas.
pub const CURSOR_TOP_ZONE_PX: i32 = 10;

/// Apakah posisi kursor (y, physical px) ada di zona tepi atas.
/// Fungsi murni (di-unit-test).
pub fn is_at_top(y: i32, zone: i32) -> bool {
    y >= 0 && y <= zone
}

/// Posisi kursor saat ini (x, y, physical px) atau None bila
/// tidak bisa dibaca. Windows: GetCursorPos (FFI). Linux:
/// x11rb query_pointer.
pub fn cursor_pos() -> Option<(i32, i32)> {
    #[cfg(target_os = "windows")]
    {
        imp::cursor_pos()
    }
    #[cfg(target_os = "linux")]
    {
        imp::cursor_pos()
    }
    #[cfg(not(any(target_os = "windows", target_os = "linux")))]
    {
        None
    }
}

/// Apakah kursor sedang di tepi atas layar (zona layzee).
/// None (tidak terbaca) → false.
pub fn cursor_at_top() -> bool {
    match cursor_pos() {
        Some((_x, y)) => is_at_top(y, CURSOR_TOP_ZONE_PX),
        None => false,
    }
}

/// Klasifikasi rect window foreground (logika Windows, fungsi
/// murni — di-unit-test).
/// - Fullscreen: rect menutupi SELURUH layar.
/// - Maksimal: rect menutupi work area (boleh sedikit lebih besar —
///   jendela maksimal Win10/11 punya frame tak terlihat ~8px di
///   tiap sisi, jadi dicek "menutupi", bukan "sama persis").
/// - Urutan penting: fullscreen dicek dulu (fullscreen juga
///   menutupi work area).
pub fn classify_rect(
    fg: (i32, i32, i32, i32),
    screen: (i32, i32),
    work: Option<(i32, i32, i32, i32)>,
) -> ScreenState {
    let (l, t, r, b) = fg;
    let (sw, sh) = screen;
    if l <= 0 && t <= 0 && r >= sw && b >= sh {
        return ScreenState::Fullscreen;
    }
    if let Some((wl, wt, wr, wb)) = work {
        if l <= wl && t <= wt && r >= wr && b >= wb {
            return ScreenState::Maximized;
        }
    }
    ScreenState::Normal
}

/// Klasifikasi dari ukuran jendela vs layar (logika fallback
/// geometri Linux, fungsi murni — di-unit-test).
/// - Fullscreen: selebar + setinggi layar.
/// - Maksimal: selebar layar + setinggi work area (layar minus
///   taskbar/dock, toleransi 80px).
pub fn classify_coverage(w: i32, h: i32, sw: i32, sh: i32) -> ScreenState {
    if w >= sw && h >= sh {
        return ScreenState::Fullscreen;
    }
    if w >= sw && h >= sh - 80 {
        return ScreenState::Maximized;
    }
    ScreenState::Normal
}

/// Keadaan window foreground saat ini. Gagal baca (tidak ada
/// display, tidak ada window aktif, dst.) → Normal (fail safe:
/// notch tetap tampil).
pub fn foreground_screen_state() -> ScreenState {
    #[cfg(target_os = "windows")]
    {
        imp::foreground_screen_state()
    }
    #[cfg(target_os = "linux")]
    {
        imp::foreground_screen_state()
    }
    #[cfg(not(any(target_os = "windows", target_os = "linux")))]
    {
        ScreenState::Normal
    }
}

/// Ukuran layar UTAMA (physical px) atau None bila tidak bisa dibaca
/// (tidak ada display / koneksi X gagal / GetSystemMetrics gagal).
/// Windows: GetSystemMetrics(SM_CXSCREEN/SM_CYSCREEN); Linux: x11rb
/// root screen. Dipakai splash screen supaya selalu tampil di tengah
/// desktop (keputusan abeng 29 Nov 17:38) — Slint 1.19 tidak
/// menyediakan ukuran layar. Fail safe: None → pemanggil tidak
/// memindahkan window (posisi restore / default OS dipertahankan).
pub fn screen_size() -> Option<(i32, i32)> {
    #[cfg(target_os = "windows")]
    {
        imp::screen_size()
    }
    #[cfg(target_os = "linux")]
    {
        imp::screen_size()
    }
    #[cfg(not(any(target_os = "windows", target_os = "linux")))]
    {
        None
    }
}

/// Posisi window (physical px) supaya window berukuran (ww, wh)
/// tampil DI TENGAH layar (sw, sh). Fungsi murni — di-unit-test.
/// Clamp >= 0: window yang lebih besar dari layar menempel di
/// (0, 0) supaya titlebar tetap terjangkau (pola yang sama seperti
/// `center_over_main` di main.rs).
pub fn centered_window_pos(sw: i32, sh: i32, ww: i32, wh: i32) -> (i32, i32) {
    (((sw - ww) / 2).max(0), ((sh - wh) / 2).max(0))
}

/// Area kerja monitor TERDEKAT dengan titik (x, y) — (kiri, atas, kanan,
/// bawah) physical px, SUDAH di luar taskbar. Dipakai semua pemosisian
/// window supaya tidak pernah muncul di belakang / menabrak taskbar
/// (keluhan abeng 4 Des 2026). Fail safe: None → pemanggil tidak
/// menggeser posisi.
pub fn work_area_for_point(x: i32, y: i32) -> Option<(i32, i32, i32, i32)> {
    #[cfg(target_os = "windows")]
    {
        imp::work_area_for_point(x, y)
    }
    #[cfg(not(target_os = "windows"))]
    {
        let _ = (x, y);
        None
    }
}

/// Bounding box SELURUH layar virtual (semua monitor), (x, y, w, h)
/// physical px — atau None bila tidak bisa dibaca. Dipakai restore
/// window utama (item 15, 3 Des 2026): posisi tersimpan yang tidak
/// bersinggungan dengan rect ini berarti monitornya sudah tidak ada
/// (C# `App.axaml.cs` mengecek `screen.Bounds.Intersects` ke SEMUA
/// layar) → posisi diabaikan, window kembali ke tengah. Windows:
/// GetSystemMetrics(SM_*VIRTUALSCREEN); Linux: ukuran root X11
/// (sudah mencakup semua monitor). Fail safe: None → pemanggil
/// menganggap posisi tersimpan masih berlaku.
pub fn virtual_screen_rect() -> Option<(i32, i32, i32, i32)> {
    #[cfg(target_os = "windows")]
    {
        imp::virtual_screen_rect()
    }
    #[cfg(target_os = "linux")]
    {
        imp::virtual_screen_rect()
    }
    #[cfg(not(any(target_os = "windows", target_os = "linux")))]
    {
        None
    }
}

#[cfg(target_os = "windows")]
mod imp {
    use super::{classify_rect, ScreenState};
    use std::ffi::c_void;

    #[repr(C)]
    #[derive(Clone, Copy, Default)]
    struct Rect {
        left: i32,
        top: i32,
        right: i32,
        bottom: i32,
    }

    #[repr(C)]
    #[derive(Clone, Copy, Default)]
    struct Point {
        x: i32,
        y: i32,
    }

    #[link(name = "user32")]
    unsafe extern "C" {
        fn GetForegroundWindow() -> *mut c_void;
        fn GetWindowRect(hwnd: *mut c_void, rect: *mut Rect) -> i32;
        fn GetSystemMetrics(index: i32) -> i32;
        fn SystemParametersInfoW(action: u32, param: u32, rect: *mut Rect, winini: u32) -> i32;
        fn GetCursorPos(point: *mut Point) -> i32;
    }

    pub fn cursor_pos() -> Option<(i32, i32)> {
        unsafe {
            let mut p = Point::default();
            if GetCursorPos(&mut p) == 0 {
                return None;
            }
            Some((p.x, p.y))
        }
    }

    /// Ukuran layar utama (physical px) — GetSystemMetrics.
    pub fn screen_size() -> Option<(i32, i32)> {
        unsafe {
            let sw = GetSystemMetrics(SM_CXSCREEN);
            let sh = GetSystemMetrics(SM_CYSCREEN);
            if sw <= 0 || sh <= 0 {
                return None;
            }
            Some((sw, sh))
        }
    }

    const SM_CXSCREEN: i32 = 0;
    const SM_CYSCREEN: i32 = 1;
    const SM_XVIRTUALSCREEN: i32 = 76;
    const SM_YVIRTUALSCREEN: i32 = 77;
    const SM_CXVIRTUALSCREEN: i32 = 78;
    const SM_CYVIRTUALSCREEN: i32 = 79;
    const SPI_GETWORKAREA: u32 = 0x0030;

    /// Bounding box layar virtual (semua monitor) — item 15.
    pub fn virtual_screen_rect() -> Option<(i32, i32, i32, i32)> {
        unsafe {
            let x = GetSystemMetrics(SM_XVIRTUALSCREEN);
            let y = GetSystemMetrics(SM_YVIRTUALSCREEN);
            let w = GetSystemMetrics(SM_CXVIRTUALSCREEN);
            let h = GetSystemMetrics(SM_CYVIRTUALSCREEN);
            if w <= 0 || h <= 0 {
                return None;
            }
            Some((x, y, w, h))
        }
    }

    pub fn foreground_screen_state() -> ScreenState {
        unsafe {
            let hwnd = GetForegroundWindow();
            if hwnd.is_null() {
                return ScreenState::Normal;
            }
            let mut r = Rect::default();
            if GetWindowRect(hwnd, &mut r) == 0 {
                return ScreenState::Normal;
            }
            let sw = GetSystemMetrics(SM_CXSCREEN);
            let sh = GetSystemMetrics(SM_CYSCREEN);
            if sw <= 0 || sh <= 0 {
                return ScreenState::Normal;
            }
            classify_rect(
                (r.left, r.top, r.right, r.bottom),
                (sw, sh),
                work_area(),
            )
        }
    }

    fn work_area() -> Option<(i32, i32, i32, i32)> {
        unsafe {
            let mut r = Rect::default();
            if SystemParametersInfoW(SPI_GETWORKAREA, 0, &mut r, 0) == 0 {
                return None;
            }
            Some((r.left, r.top, r.right, r.bottom))
        }
    }

    #[repr(C)]
    #[derive(Clone, Copy, Default)]
    struct MonitorInfo {
        cb_size: u32,
        rc_monitor: Rect,
        rc_work: Rect,
        flags: u32,
    }

    const MONITOR_DEFAULTTONEAREST: u32 = 2;

    #[link(name = "user32")]
    unsafe extern "C" {
        fn MonitorFromPoint(pt: Point, flags: u32) -> *mut c_void;
        fn GetMonitorInfoW(hmon: *mut c_void, info: *mut MonitorInfo) -> i32;
    }

    /// Area kerja monitor TERDEKAT titik (x, y) — sudah DI LUAR taskbar.
    /// Dipakai clamp posisi window supaya tidak menabrak/tertutup taskbar.
    /// Fallback: area kerja monitor utama; None bila keduanya gagal.
    pub fn work_area_for_point(x: i32, y: i32) -> Option<(i32, i32, i32, i32)> {
        unsafe {
            let hmon = MonitorFromPoint(Point { x, y }, MONITOR_DEFAULTTONEAREST);
            if !hmon.is_null() {
                let mut info = MonitorInfo {
                    cb_size: std::mem::size_of::<MonitorInfo>() as u32,
                    ..Default::default()
                };
                if GetMonitorInfoW(hmon, &mut info) != 0 {
                    let r = info.rc_work;
                    if r.right > r.left && r.bottom > r.top {
                        return Some((r.left, r.top, r.right, r.bottom));
                    }
                }
            }
            work_area()
        }
    }
}

#[cfg(target_os = "linux")]
mod imp {
    use super::{classify_coverage, ScreenState};
    use x11rb::connection::Connection;
    use x11rb::protocol::xproto::*;
    use x11rb::rust_connection::RustConnection;

    pub fn cursor_pos() -> Option<(i32, i32)> {
        let Ok((conn, screen_num)) = RustConnection::connect(None) else {
            return None;
        };
        let root = conn.setup().roots[screen_num].root;
        let reply = conn.query_pointer(root).ok()?.reply().ok()?;
        Some((reply.root_x as i32, reply.root_y as i32))
    }

    /// Ukuran layar utama (physical px) — root screen X11.
    pub fn screen_size() -> Option<(i32, i32)> {
        let Ok((conn, screen_num)) = RustConnection::connect(None) else {
            return None;
        };
        let screen = &conn.setup().roots[screen_num];
        let (sw, sh) = (
            screen.width_in_pixels as i32,
            screen.height_in_pixels as i32,
        );
        if sw <= 0 || sh <= 0 {
            return None;
        }
        Some((sw, sh))
    }

    /// Bounding box layar virtual — root X11 sudah mencakup semua
    /// monitor, jadi sama dengan `screen_size()` berorigin (0, 0).
    pub fn virtual_screen_rect() -> Option<(i32, i32, i32, i32)> {
        screen_size().map(|(w, h)| (0, 0, w, h))
    }

    pub fn foreground_screen_state() -> ScreenState {
        let Ok((conn, screen_num)) = RustConnection::connect(None) else {
            return ScreenState::Normal;
        };
        let screen = &conn.setup().roots[screen_num];
        let root = screen.root;
        let (sw, sh) = (
            screen.width_in_pixels as i32,
            screen.height_in_pixels as i32,
        );
        // 1) Jendela aktif + state WM-nya (bila ada window manager).
        if let Some(state) = active_window_state(&conn, root, sw, sh) {
            return state;
        }
        // 2) Fallback tanpa WM (mis. Xvfb saat verifikasi): jendela
        // viewable terbesar — menutupi layar = fullscreen, menutupi
        // work area = maksimal.
        largest_window_state(&conn, root, sw, sh)
    }

    fn active_window_state(
        conn: &RustConnection,
        root: Window,
        sw: i32,
        sh: i32,
    ) -> Option<ScreenState> {
        let net_active = conn
            .intern_atom(false, b"_NET_ACTIVE_WINDOW")
            .ok()?
            .reply()
            .ok()?
            .atom;
        let prop = conn
            .get_property(false, root, net_active, AtomEnum::WINDOW, 0, 1)
            .ok()?
            .reply()
            .ok()?;
        let win = prop.value32()?.next()?;
        if win == 0 {
            return None;
        }
        let net_state = conn
            .intern_atom(false, b"_NET_WM_STATE")
            .ok()?
            .reply()
            .ok()?
            .atom;
        let fs = conn
            .intern_atom(false, b"_NET_WM_STATE_FULLSCREEN")
            .ok()?
            .reply()
            .ok()?
            .atom;
        let mv = conn
            .intern_atom(false, b"_NET_WM_STATE_MAXIMIZED_VERT")
            .ok()?
            .reply()
            .ok()?
            .atom;
        let mh = conn
            .intern_atom(false, b"_NET_WM_STATE_MAXIMIZED_HORZ")
            .ok()?
            .reply()
            .ok()?
            .atom;
        let states = conn
            .get_property(false, win, net_state, AtomEnum::ATOM, 0, 32)
            .ok()?
            .reply()
            .ok()?;
        let list: Vec<u32> = states.value32().map(|v| v.collect()).unwrap_or_default();
        if list.contains(&fs) {
            return Some(ScreenState::Fullscreen);
        }
        if list.contains(&mv) && list.contains(&mh) {
            return Some(ScreenState::Maximized);
        }
        // Jendela aktif ada tapi tanpa state WM yang dikenal →
        // klasifikasikan dari geometrinya.
        let g = conn.get_geometry(win).ok()?.reply().ok()?;
        Some(classify_coverage(g.width as i32, g.height as i32, sw, sh))
    }

    fn largest_window_state(
        conn: &RustConnection,
        root: Window,
        sw: i32,
        sh: i32,
    ) -> ScreenState {
        let Some(tree) = conn
            .query_tree(root)
            .ok()
            .and_then(|c| c.reply().ok())
        else {
            return ScreenState::Normal;
        };
        let mut best: Option<(u32, u32)> = None;
        for child in tree.children {
            let Some(attrs) = conn
                .get_window_attributes(child)
                .ok()
                .and_then(|c| c.reply().ok())
            else {
                continue;
            };
            if attrs.map_state != MapState::VIEWABLE {
                continue;
            }
            let Some(g) = conn
                .get_geometry(child)
                .ok()
                .and_then(|c| c.reply().ok())
            else {
                continue;
            };
            if g.width == 0 || g.height == 0 {
                continue;
            }
            let area = g.width as u64 * g.height as u64;
            let bigger = best
                .map(|(bw, bh)| area > bw as u64 * bh as u64)
                .unwrap_or(true);
            if bigger {
                best = Some((g.width as u32, g.height as u32));
            }
        }
        match best {
            Some((w, h)) => classify_coverage(w as i32, h as i32, sw, sh),
            None => ScreenState::Normal,
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn decide_bar_display_off_means_always_full() {
        for state in [ScreenState::Normal, ScreenState::Maximized, ScreenState::Fullscreen] {
            assert_eq!(decide_bar_display("notch", state, false), BarDisplay::Full);
            assert_eq!(decide_bar_display("pet", state, false), BarDisplay::Full);
        }
    }

    #[test]
    fn decide_bar_display_notch_three_levels() {
        assert_eq!(
            decide_bar_display("notch", ScreenState::Normal, true),
            BarDisplay::Full
        );
        assert_eq!(
            decide_bar_display("notch", ScreenState::Maximized, true),
            BarDisplay::ThinLine
        );
        assert_eq!(
            decide_bar_display("notch", ScreenState::Fullscreen, true),
            BarDisplay::Hidden
        );
    }

    #[test]
    fn decide_bar_display_pet_keeps_full_when_maximized() {
        assert_eq!(
            decide_bar_display("pet", ScreenState::Maximized, true),
            BarDisplay::Full
        );
        assert_eq!(
            decide_bar_display("pet", ScreenState::Fullscreen, true),
            BarDisplay::Hidden
        );
        assert_eq!(
            decide_bar_display("pet", ScreenState::Normal, true),
            BarDisplay::Full
        );
    }

    #[test]
    fn classify_rect_fullscreen_first() {
        // Menutupi seluruh layar → fullscreen (meski juga menutupi
        // work area — fullscreen dicek dulu).
        assert_eq!(
            classify_rect((0, 0, 1920, 1080), (1920, 1080), Some((0, 0, 1920, 1040))),
            ScreenState::Fullscreen
        );
        // Rect sedikit lebih besar dari layar (border tak terlihat)
        // tetap fullscreen.
        assert_eq!(
            classify_rect((-8, -8, 1928, 1088), (1920, 1080), Some((0, 0, 1920, 1040))),
            ScreenState::Fullscreen
        );
    }

    #[test]
    fn classify_rect_maximized_covers_work_area() {
        // Jendela maksimal: rect = work area persis.
        assert_eq!(
            classify_rect((0, 0, 1920, 1040), (1920, 1080), Some((0, 0, 1920, 1040))),
            ScreenState::Maximized
        );
        // Frame tak terlihat ~8px: rect sedikit lebih besar dari
        // work area tapi TIDAK menutupi layar penuh.
        assert_eq!(
            classify_rect((-8, -8, 1928, 1048), (1920, 1080), Some((0, 0, 1920, 1040))),
            ScreenState::Maximized
        );
    }

    #[test]
    fn classify_rect_windowed_is_normal() {
        assert_eq!(
            classify_rect((100, 100, 900, 700), (1920, 1080), Some((0, 0, 1920, 1040))),
            ScreenState::Normal
        );
        // Tanpa work area (SystemParametersInfo gagal): hanya
        // fullscreen yang dikenali, sisanya normal.
        assert_eq!(
            classify_rect((0, 0, 1920, 1040), (1920, 1080), None),
            ScreenState::Normal
        );
    }

    #[test]
    fn classify_coverage_screen_sizes() {
        // Layar Xvfb 1280×800.
        assert_eq!(classify_coverage(1280, 800, 1280, 800), ScreenState::Fullscreen);
        assert_eq!(classify_coverage(1280, 720, 1280, 800), ScreenState::Maximized);
        assert_eq!(classify_coverage(1280, 760, 1280, 800), ScreenState::Maximized);
        assert_eq!(classify_coverage(960, 640, 1280, 800), ScreenState::Normal);
        assert_eq!(classify_coverage(150, 32, 1280, 800), ScreenState::Normal);
        // Jendela lebih besar dari layar tetap fullscreen.
        assert_eq!(classify_coverage(1400, 900, 1280, 800), ScreenState::Fullscreen);
    }

    #[test]
    fn cursor_at_top_zone() {
        // Zona tepi atas (layzee): y 0..=10 → di atas.
        assert!(is_at_top(0, CURSOR_TOP_ZONE_PX));
        assert!(is_at_top(10, CURSOR_TOP_ZONE_PX));
        assert!(!is_at_top(11, CURSOR_TOP_ZONE_PX));
        assert!(!is_at_top(100, CURSOR_TOP_ZONE_PX));
        assert!(!is_at_top(-1, CURSOR_TOP_ZONE_PX));
    }

    #[test]
    fn centered_window_pos_splash() {
        // Bukti RDP 29 Nov 2026: splash 960x640 di layar 1280x800
        // harus di (160, 80) — bukan di posisi tersimpan (78, 78).
        assert_eq!(centered_window_pos(1280, 800, 960, 640), (160, 80));
        // Window pas seukuran layar → (0, 0).
        assert_eq!(centered_window_pos(1280, 800, 1280, 800), (0, 0));
        // Window lebih besar dari layar → clamp (0, 0), titlebar
        // tetap terjangkau.
        assert_eq!(centered_window_pos(1280, 800, 1400, 900), (0, 0));
        // Ukuran lain: pembulatan ke bawah (bagi dua bilangan ganjil).
        assert_eq!(centered_window_pos(1920, 1080, 960, 640), (480, 220));
        assert_eq!(centered_window_pos(1366, 768, 960, 640), (203, 64));
    }
}
