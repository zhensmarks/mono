// Popup window (PR #2, 30 Nov 2026) — dropdown/flyout sebagai OS window
// terpisah supaya BISA melewati batas window utama.
//
// Akar masalah: Slint 1.19.1 di backend winit TIDAK me-render popup
// sebagai window terpisah ("We don't render popups as separate
// windows yet", i-slint-backend-winit/winitwindowadapter.rs) —
// `PopupWindow` bawaan dirender di dalam window induk dan DIJEPIT ke
// ukuran window (`popup::place_popup` + clip region = ukuran window,
// i-slint-core/window.rs `show_popup`). ComboBox kustom port
// (`ui/design.slint`) pun in-flow. Akibatnya flyout profil yang
// diposisikan absolut di dalam AppWindow terpotong di tepi window
// (laporan abeng 30 Nov 09:41 + screenshot).
//
// Solusi: popup = TopLevel Slint window sendiri (pola window terlepas
// yang sudah ada: RadialMenuWindow/BatchWindow/DocWindow) —
// `PopupListWindow` (daftar opsi ComboBox) + `FlyoutWindow` (menu
// profil) + `ThemePopupWindow` (daftar tema, PR #3), dibuat EAGER
// saat startup (Slint 1.19.1: pembuatan window DEFERRED — preseden
// radial 29 Nov 2026), diposisikan Rust dari anchor
// (`absolute-position` Slint) + posisi window utama. Satu popup
// tampil dalam satu waktu; `PopupState.host` mencatat window induk
// (AppWindow vs BatchWindow terlepas) supaya hasil seleksi / batal
// kembali ke host yang benar.
//
// Modul ini HANYA berisi matematika posisi (murni, bisa dites unit)
// + state popup yang dipakai main.rs. Window-nya sendiri didefinisikan
// di `ui/main.slint` (`PopupListWindow` + `FlyoutWindow` — keduanya
// HARUS di main.slint: komponen di file .slint lain yang tidak pernah
// diinstansiasi di .slint tidak digenerate struct Rust-nya);
// wiring Rust ada di `src/main.rs` (create_popup_windows dkk.).

use std::time::Instant;

/// Jenis popup yang sedang tampil (satu popup dalam satu waktu —
/// membuka popup baru menutup yang lama, seperti menu native).
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum PopupKind {
    /// Daftar opsi ComboBox (`PopupListWindow`).
    List,
    /// Menu profil (`FlyoutWindow`).
    Flyout,
    /// Daftar tema (`ThemePopupWindow`, PR #3) — baris ThemeRow
    /// (label + 4 swatch + kunci Premium + hapus tema user).
    Theme,
}

/// Window induk yang meminta popup — hasil seleksi / batal harus
/// kembali ke host yang benar (PR #3: ComboBox BatchView hidup di
/// DUA host: AppWindow dan BatchWindow terlepas).
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum PopupHost {
    /// Window utama (`AppWindow`).
    App,
    /// Window Forja terlepas (`BatchWindow`).
    Batch,
}

/// Keadaan popup yang sedang tampil (disimpan `Rc<RefCell<...>>` di
/// main.rs; dibaca timer drain hook untuk klik-di-luar).
#[derive(Debug, Clone)]
pub struct PopupState {
    pub kind: PopupKind,
    /// Window induk yang membuka popup (hasil kembali ke sini).
    pub host: PopupHost,
    /// Id popup (ComboBox `popup-id`, atau "flyout" untuk menu profil)
    /// — dipakai mencocokkan hasil seleksi ke ComboBox yang membukanya.
    pub id: String,
    /// Rect popup di layar (physical px): (x, y, w, h).
    pub rect: (i32, i32, i32, i32),
    /// Saat popup dibuka — klik hook yang datang < GRACE_MS sesudah ini
    /// adalah klik PEMBUKA (event yang sama dengan klik field/avatar),
    /// bukan klik-di-luar; diabaikan supaya popup tidak langsung tutup.
    pub opened_at: Instant,
}

impl PopupState {
    pub fn new(kind: PopupKind, host: PopupHost, id: &str, rect: (i32, i32, i32, i32)) -> Self {
        Self { kind, host, id: id.to_string(), rect, opened_at: Instant::now() }
    }

    /// Klik (physical px) jatuh di dalam rect popup?
    pub fn contains(&self, x: i32, y: i32) -> bool {
        let (rx, ry, rw, rh) = self.rect;
        x >= rx && x < rx + rw && y >= ry && y < ry + rh
    }
}

/// Jeda (ms) sesudah popup dibuka — klik hook di dalam jeda ini
/// diabaikan (itu klik pembuka yang sama).
pub const POPUP_CLICK_GRACE_MS: u64 = 200;

/// Penanda "popup ini barusan ditutup oleh klik-di-luar" untuk gesture
/// yang SEDANG berjalan (press → release).
///
/// Akar masalah yang diperbaiki (abeng 8 Des 2026: "1x klik tampil,
/// klik ke 2 harusnya tutup bukan buka lagi"): klik-di-luar diputuskan
/// dari event PRES S (hook global) sementara handler anchor menjalankan
/// TOGGLE-nya dari event RELEASE. Urutannya press → popup ditutup
/// (`show-flyout`/`open` dimatikan Rust) → release → toggle membaca
/// state yang sudah false → MEMBUKA LAGI. Hasilnya popup tidak pernah
/// bisa ditutup lewat anchor-nya sendiri.
///
/// Perbaikan: klik-di-luar mencatat penanda (kind + host + id popup
/// yang ditutup). Permintaan "buka" berikutnya yang id-nya cocok
/// dianggap ekor gesture yang sama → ditolak (popup tetap tertutup),
/// penanda dikonsumsi sekali. Penanda dibuang pada SETIAP press baru,
/// jadi gesture berikutnya (klik ke-3, atau klik anchor lain) selalu
/// membuka normal — tidak ada jendela waktu, tidak butuh timer.
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct DismissGuard {
    pub kind: PopupKind,
    pub host: PopupHost,
    pub id: String,
}

impl DismissGuard {
    pub fn new(kind: PopupKind, host: PopupHost, id: &str) -> Self {
        Self { kind, host, id: id.to_string() }
    }

    /// Apakah permintaan buka (kind/host/id) ini bagian dari gesture
    /// yang menutup popup ini?
    pub fn blocks(&self, kind: PopupKind, host: PopupHost, id: &str) -> bool {
        self.kind == kind && self.host == host && self.id == id
    }
}

/// Sel bersama `DismissGuard` (dipegang main.rs: ditulis timer drain
/// hook global, dibaca fungsi `open_*`).
pub type DismissGuardCell = std::rc::Rc<std::cell::RefCell<Option<DismissGuard>>>;

/// true = permintaan buka ini harus DITOLAK karena ia ekor klik yang
/// barusan menutup popup yang sama (penanda dikonsumsi).
pub fn consume_reopen_block(
    cell: &DismissGuardCell,
    kind: PopupKind,
    host: PopupHost,
    id: &str,
) -> bool {
    let mut guard = cell.borrow_mut();
    let blocked = guard
        .as_ref()
        .map(|g| g.blocks(kind, host, id))
        .unwrap_or(false);
    if blocked {
        *guard = None;
    }
    blocked
}

/// Hitung origin (kiri-atas, physical px) popup dari anchor.
///
/// - `anchor`: rect anchor dalam koordinat LOGICAL window induk
///   (x, y, w, h) — dari `absolute-position` Slint.
/// - `popup_size`: ukuran popup (w, h) dalam LOGICAL px.
/// - `main_pos`: posisi window induk di layar (physical px,
///   `Window::position()`).
/// - `scale`: faktor DPI window induk (`Window::scale_factor()`).
/// - `screen`: ukuran layar (physical px, `rdev::display_size()`).
/// - `prefer_below`: true = buka di BAWAH anchor (dropdown biasa);
///   false = buka di ATAS anchor.
///
/// Aturan: buka di bawah anchor bila muat (sisi bawah popup <= tepi
/// bawah layar); bila tidak muat dan di atas muat, balik ke atas
/// (flip-up); bila keduanya tidak muat, jepit ke tepi layar. Sisi
/// horizontal: rata kiri anchor, dijepit ke [0, screen_w - popup_w]
/// (bila popup lebih lebar dari layar, x = 0).
pub fn popup_origin(
    anchor: (f32, f32, f32, f32),
    popup_size: (f32, f32),
    main_pos: (i32, i32),
    scale: f32,
    screen: (u32, u32),
    prefer_below: bool,
) -> (i32, i32) {
    let s = if scale > 0.0 { scale } else { 1.0 };
    let (ax, ay, _aw, ah) = anchor;
    let (pw, ph) = popup_size;
    // Anchor dalam physical px (relatif layar).
    let axp = main_pos.0 as f32 + ax * s;
    let ayp = main_pos.1 as f32 + ay * s;
    let ahp = ah * s;
    let pwp = pw * s;
    let php = ph * s;
    let sw = screen.0 as f32;
    let sh = screen.1 as f32;

    // Horizontal: rata kiri anchor, jepit ke layar.
    let mut x = axp;
    if x + pwp > sw {
        x = sw - pwp;
    }
    if x < 0.0 {
        x = 0.0;
    }

    // Vertikal: bawah dulu (atau atas bila prefer_below false),
    // flip bila tidak muat, jepit bila keduanya tidak muat.
    let below_y = ayp + ahp + 4.0 * s;
    let above_y = ayp - 4.0 * s - php;
    let mut y = if prefer_below { below_y } else { above_y };
    let fits = |yy: f32| yy >= 0.0 && yy + php <= sh;
    if !fits(y) {
        let other = if prefer_below { above_y } else { below_y };
        if fits(other) {
            y = other;
        } else if y + php > sh {
            y = sh - php;
        }
        if y < 0.0 {
            y = 0.0;
        }
    }

    (x.round() as i32, y.round() as i32)
}

/// Offset kiri-atas window FlyoutWindow terhadap anchor (logical px).
/// Gaya blob: lingkarannya meluber 50px ke kiri + 10px ke atas dari
/// kartu (lihat ui/main.slint FlyoutWindow) — window harus digeser
/// supaya KARTU (bukan window) yang menempel anchor.
pub fn flyout_window_offset(style: &str) -> (f32, f32) {
    if style == "blob" {
        (-50.0, -10.0)
    } else {
        (0.0, 0.0)
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    // Layar 1280x800 (VM/RDP abeng), scale 1.0, main window di (0,0).
    fn origin(
        anchor: (f32, f32, f32, f32),
        popup: (f32, f32),
        main: (i32, i32),
        screen: (u32, u32),
        below: bool,
    ) -> (i32, i32) {
        popup_origin(anchor, popup, main, 1.0, screen, below)
    }

    #[test]
    fn popup_opens_below_anchor_when_it_fits() {
        // Anchor (100,100,200,36), popup 200x144 → bawah: y=140.
        assert_eq!(origin((100.0, 100.0, 200.0, 36.0), (200.0, 144.0), (0, 0), (1280, 800), true), (100, 140));
    }

    #[test]
    fn popup_flips_up_when_no_room_below() {
        // Anchor dekat bawah (y=700): bawah = 740+144 > 800 → atas = 700-4-144 = 552.
        assert_eq!(origin((100.0, 700.0, 200.0, 36.0), (200.0, 144.0), (0, 0), (1280, 800), true), (100, 552));
    }

    #[test]
    fn popup_clamps_to_right_screen_edge() {
        // Anchor x=1150, popup 200 lebar → 1150+200 > 1280 → x=1080.
        assert_eq!(origin((1150.0, 100.0, 200.0, 36.0), (200.0, 144.0), (0, 0), (1280, 800), true), (1080, 140));
    }

    #[test]
    fn popup_clamps_to_left_screen_edge() {
        // Popup lebih lebar dari layar → x=0.
        assert_eq!(origin((100.0, 100.0, 200.0, 36.0), (1400.0, 144.0), (0, 0), (1280, 800), true), (0, 140));
    }

    #[test]
    fn popup_accounts_for_main_window_position_and_scale() {
        // Main window di (200,100) layar, scale 1.5: anchor (100,100)
        // logical → (200+150, 100+150) physical; bawah = 100+150+54+6.
        assert_eq!(
            popup_origin((100.0, 100.0, 200.0, 36.0), (200.0, 144.0), (200, 100), 1.5, (1920, 1080), true),
            (350, 310)
        );
    }

    #[test]
    fn popup_too_tall_clamps_to_screen_top() {
        // Popup 900 tinggi di layar 800: bawah tidak muat, atas tidak
        // muat → y = 800-900 < 0 → 0.
        assert_eq!(origin((100.0, 100.0, 200.0, 36.0), (200.0, 900.0), (0, 0), (1280, 800), true), (100, 0));
    }

    #[test]
    fn popup_prefers_above_when_asked() {
        // prefer_below=false: atas = 400-4-144 = 252.
        assert_eq!(origin((100.0, 400.0, 200.0, 36.0), (200.0, 144.0), (0, 0), (1280, 800), false), (100, 252));
    }

    #[test]
    fn popup_state_contains_rect() {
        let st = PopupState::new(PopupKind::List, PopupHost::App, "x", (100, 140, 200, 144));
        assert!(st.contains(150, 200));
        assert!(!st.contains(50, 200));
        assert!(!st.contains(150, 300));
        assert!(!st.contains(300, 200));
    }

    #[test]
    fn popup_state_records_host_and_theme_kind() {
        // PR #3: popup dari BatchWindow terlepas harus kembali ke
        // host itu (bukan AppWindow); daftar tema punya kind sendiri.
        let st = PopupState::new(PopupKind::List, PopupHost::Batch, "batch-school", (0, 0, 200, 144));
        assert_eq!(st.host, PopupHost::Batch);
        assert_eq!(st.kind, PopupKind::List);
        let th = PopupState::new(PopupKind::Theme, PopupHost::App, "theme", (0, 0, 360, 400));
        assert_eq!(th.host, PopupHost::App);
        assert_eq!(th.kind, PopupKind::Theme);
        assert_eq!(th.id, "theme");
    }

    #[test]
    fn flyout_blob_offset_shifts_window() {
        assert_eq!(flyout_window_offset("blob"), (-50.0, -10.0));
        assert_eq!(flyout_window_offset("standard"), (0.0, 0.0));
        assert_eq!(flyout_window_offset("nav-expand"), (0.0, 0.0));
        assert_eq!(flyout_window_offset("profile-fill"), (0.0, 0.0));
    }

    // ---- DismissGuard: klik ke-2 anchor harus MENUTUP, bukan buka lagi ----

    fn guard_cell(g: Option<DismissGuard>) -> DismissGuardCell {
        std::rc::Rc::new(std::cell::RefCell::new(g))
    }

    #[test]
    fn dismiss_guard_blocks_only_the_same_popup() {
        let g = DismissGuard::new(PopupKind::Flyout, PopupHost::App, "flyout");
        assert!(g.blocks(PopupKind::Flyout, PopupHost::App, "flyout"));
        // Anchor lain (ComboBox) tidak ikut tertahan.
        assert!(!g.blocks(PopupKind::List, PopupHost::App, "settings-lang"));
        // Popup yang sama di host lain (BatchWindow) tidak ikut.
        assert!(!g.blocks(PopupKind::Flyout, PopupHost::Batch, "flyout"));
        assert!(!g.blocks(PopupKind::List, PopupHost::App, "flyout"));
    }

    #[test]
    fn dismiss_guard_consumed_once() {
        let cell = guard_cell(Some(DismissGuard::new(PopupKind::Flyout, PopupHost::App, "flyout")));
        // Permintaan buka dari release klik penutup → ditolak, penanda habis.
        assert!(consume_reopen_block(&cell, PopupKind::Flyout, PopupHost::App, "flyout"));
        assert!(cell.borrow().is_none());
        // Klik berikutnya (gesture baru) membuka normal.
        assert!(!consume_reopen_block(&cell, PopupKind::Flyout, PopupHost::App, "flyout"));
    }

    #[test]
    fn dismiss_guard_empty_never_blocks() {
        let cell = guard_cell(None);
        assert!(!consume_reopen_block(&cell, PopupKind::List, PopupHost::App, "x"));
        assert!(!consume_reopen_block(&cell, PopupKind::Theme, PopupHost::App, "theme"));
    }

    #[test]
    fn dismiss_guard_leaves_foreign_request_untouched() {
        // Klik anchor A menutup popup A, lalu release-nya jatuh di anchor B
        // (drag): penanda A tidak boleh memblokir B, dan tidak dikonsumsi.
        let cell = guard_cell(Some(DismissGuard::new(PopupKind::List, PopupHost::App, "a")));
        assert!(!consume_reopen_block(&cell, PopupKind::List, PopupHost::App, "b"));
        assert!(cell.borrow().is_some());
    }
}
