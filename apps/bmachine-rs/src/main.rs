slint::include_modules!();

mod avatar;
mod batch;
mod batch_exec;
mod credman;
mod db;
mod doc_manager;
mod executor;
mod explorer;
mod fullscreen;
mod icons;
mod license;
mod local_update;
mod locker;
mod machine_id;
mod markdown;
mod master_tree;
mod mc_scan;
mod notch_geom;
mod notch_state;
mod panel_extra;
mod petdex;
mod photoshop;
mod platform;
mod popup;
mod process_log;
mod radial_geom;
mod radial_slots;
mod sheets_api;
mod sheet_model;
mod spreadsheet_guard;
mod theme;
mod toolbox;
mod trello_api;
mod voice;

use db::DatabaseService;
#[allow(unused_imports)]
use executor::ScriptExecutor;
#[allow(unused_imports)]
use sheets_api::GoogleSheetsService;

use doc_manager::DocManager;
use local_update::LocalUpdateService;
use process_log::ProcessLogService;
use rdev::{Button, Event, EventType, Key};
use std::cell::Cell;
use std::time::Instant;
use std::sync::atomic::{AtomicBool, Ordering};
use std::sync::mpsc;
use std::sync::{Arc, Mutex};
use std::path::{Path, PathBuf};

// Versi aplikasi untuk footer flyout profil (C# AppVersion =
// assembly ToString(2) — v15.15.3 -> "15.15"). BUKAN versi Cargo.
const APP_VERSION: &str = "15.15";
// Versi lengkap untuk splash (C# SplashViewModel.VersionText =
// "VERSION " + Assembly Version ToString(3) -> "VERSION 15.15.3").
const APP_VERSION_FULL: &str = "15.15.3";

// Posisi cursor terakhir (physical px) — dilacak hook rdev (MouseMove).
// Dipakai cursor_screen_position() di Linux (GetCursorPos hanya Windows).
static LAST_MOUSE_POS: Mutex<(i32, i32)> = Mutex::new((640, 400));

// Modifier keyboard saat ini (Shift/Ctrl) — dilacak hook rdev
// (KeyPress/KeyRelease). Dipakai BATCH: Slint TouchArea tidak
// mengekspos modifier key, jadi klik baris tree membaca state ini
// dari Rust (LANJUTKAN §10: Shift range + Ctrl toggle).
static BATCH_SHIFT_HELD: AtomicBool = AtomicBool::new(false);
static BATCH_CTRL_HELD: AtomicBool = AtomicBool::new(false);
/// Klik terakhir BATCH untuk deteksi klik ganda (panel, id, waktu) —
/// Slint `TouchArea.double-clicked` tidak bisa diandalkan di sini (lihat
/// `batch_handle_double_click`).
static BATCH_LAST_CLICK: Mutex<Option<(String, String, std::time::Instant)>> =
    Mutex::new(None);

// Klik terakhir tree Master Browser (Panel Samping tab MASTER) —
// deteksi double-click di Rust, pola sama seperti BATCH_LAST_CLICK
// (Slint `TouchArea.double-clicked` tidak bisa diandalkan karena
// model `mb-rows` diganti wholesale tiap push).
static MASTER_LAST_CLICK: Mutex<Option<(String, String, std::time::Instant)>> =
    Mutex::new(None);

// Radial menu global trigger config. The C# `ShortcutConfig` JSON shape is
// mirrored here so the Rust port can read the same DB key without changing
// the C# app's storage format.
#[derive(Clone, Copy, Debug, serde::Deserialize, serde::Serialize)]
#[allow(non_snake_case)]
struct RadialShortcutConfig {
    #[serde(default = "default_trigger_type")]
    Type: u8,
    #[serde(default = "default_mouse_button")]
    MouseButton: u8,
    #[serde(default = "default_trigger_key")]
    Key: u32,
    #[serde(default = "default_trigger_modifiers")]
    Modifiers: u8,
}

fn default_trigger_type() -> u8 {
    // C# TriggerConfig.cs: Type = Mouse (0) — default trigger radial C#
    // adalah Shift + Middle Click, BUKAN keyboard.
    0
}
fn default_mouse_button() -> u8 {
    2
}
fn default_trigger_key() -> u32 {
    // C# TriggerConfig.Key default = 0 (tidak dipakai saat Type=Mouse).
    0
}
fn default_trigger_modifiers() -> u8 {
    // C# TriggerConfig.Modifiers default = 4 (Shift).
    // Bitmask: 1=Alt, 2=Ctrl, 4=Shift, 8=Win.
    4
}

fn vk_to_rdev_key(vk: u32) -> Option<Key> {
    match vk {
        1 => Some(Key::Backspace),
        2 => Some(Key::Escape),
        3 => Some(Key::Tab),
        4 => Some(Key::CapsLock),
        5 => Some(Key::F6),
        6 => Some(Key::F5),
        7 => Some(Key::F4),
        8 => Some(Key::F3),
        9 => Some(Key::F2),
        10 => Some(Key::F1),
        11 => Some(Key::Delete),
        12 => Some(Key::Home),
        13 => Some(Key::Return),
        14 => Some(Key::ShiftLeft),
        15 => Some(Key::ShiftLeft),
        16 => Some(Key::ControlLeft),
        17 => Some(Key::ControlRight),
        18 => Some(Key::Alt),
        19 => Some(Key::Alt),
        20 => Some(Key::Alt),
        21 => Some(Key::MetaLeft),
        22 => Some(Key::MetaRight),
        27 => Some(Key::Escape),
        28 => Some(Key::End),
        29 => Some(Key::PageDown),
        30 => Some(Key::PageUp),
        31 => Some(Key::Insert),
        32 => Some(Key::Space),
        33 => Some(Key::LeftArrow),
        34 => Some(Key::UpArrow),
        35 => Some(Key::RightArrow),
        36 => Some(Key::DownArrow),
        37 => Some(Key::PrintScreen),
        38 => Some(Key::ScrollLock),
        39 => Some(Key::Pause),
        91 => Some(Key::MetaLeft),
        92 => Some(Key::MetaRight),
        106 => Some(Key::KpMultiply),
        107 => Some(Key::KpPlus),
        109 => Some(Key::KpMinus),
        110 => Some(Key::Kp0),
        111 => Some(Key::KpDivide),
        112 => Some(Key::F1),
        113 => Some(Key::F2),
        114 => Some(Key::F3),
        115 => Some(Key::F4),
        116 => Some(Key::F5),
        117 => Some(Key::F6),
        118 => Some(Key::F7),
        119 => Some(Key::F8),
        120 => Some(Key::F9),
        121 => Some(Key::F10),
        122 => Some(Key::F11),
        123 => Some(Key::F12),
        186 => Some(Key::SemiColon),
        187 => Some(Key::Equal),
        // PR #10 (30 Nov 2026): 188/191 TERTUKAR di sini — ground truth
        // rdev 0.5.3 `windows/keycodes.rs`: Comma=188, Slash=191.
        // Akibatnya shortcut keyboard `,` atau `/` tidak pernah cocok
        // (trigger), walau `rdev_key_to_vk` merekamnya dengan benar.
        188 => Some(Key::Comma),
        189 => Some(Key::Minus),
        190 => Some(Key::Dot),
        191 => Some(Key::Slash),
        192 => Some(Key::BackQuote),
        // SharpHook KeyCode::VcOem6 / C# legacy radial default.
        219 => Some(Key::LeftBracket),
        // PR #10: 220 (VK_OEM_5, backslash) HILANG — `rdev_key_to_vk`
        // memetakan BackSlash→220, tapi arah baliknya None: shortcut
        // `\` bisa direkam tapi tidak pernah memicu.
        220 => Some(Key::BackSlash),
        221 => Some(Key::RightBracket),
        222 => Some(Key::Quote),
        _ => None,
    }
}

fn rdev_key_to_vk(key: Key) -> Option<u32> {
    match key {
        Key::Backspace => Some(8),
        Key::Tab => Some(9),
        Key::Return => Some(13),
        Key::Escape => Some(27),
        Key::Space => Some(32),
        Key::PageUp => Some(33),
        Key::PageDown => Some(34),
        Key::End => Some(35),
        Key::Home => Some(36),
        Key::LeftArrow => Some(37),
        Key::UpArrow => Some(38),
        Key::RightArrow => Some(39),
        Key::DownArrow => Some(40),
        Key::Insert => Some(45),
        Key::Delete => Some(46),
        Key::KeyA => Some(65),
        Key::KeyB => Some(66),
        Key::KeyC => Some(67),
        Key::KeyD => Some(68),
        Key::KeyE => Some(69),
        Key::KeyF => Some(70),
        Key::KeyG => Some(71),
        Key::KeyH => Some(72),
        Key::KeyI => Some(73),
        Key::KeyJ => Some(74),
        Key::KeyK => Some(75),
        Key::KeyL => Some(76),
        Key::KeyM => Some(77),
        Key::KeyN => Some(78),
        Key::KeyO => Some(79),
        Key::KeyP => Some(80),
        Key::KeyQ => Some(81),
        Key::KeyR => Some(82),
        Key::KeyS => Some(83),
        Key::KeyT => Some(84),
        Key::KeyU => Some(85),
        Key::KeyV => Some(86),
        Key::KeyW => Some(87),
        Key::KeyX => Some(88),
        Key::KeyY => Some(89),
        Key::KeyZ => Some(90),
        Key::Num0 => Some(48),
        Key::Num1 => Some(49),
        Key::Num2 => Some(50),
        Key::Num3 => Some(51),
        Key::Num4 => Some(52),
        Key::Num5 => Some(53),
        Key::Num6 => Some(54),
        Key::Num7 => Some(55),
        Key::Num8 => Some(56),
        Key::Num9 => Some(57),
        Key::F1 => Some(112),
        Key::F2 => Some(113),
        Key::F3 => Some(114),
        Key::F4 => Some(115),
        Key::F5 => Some(116),
        Key::F6 => Some(117),
        Key::F7 => Some(118),
        Key::F8 => Some(119),
        Key::F9 => Some(120),
        Key::F10 => Some(121),
        Key::F11 => Some(122),
        Key::F12 => Some(123),
        Key::SemiColon => Some(186),
        Key::Equal => Some(187),
        Key::Comma => Some(188),
        Key::Minus => Some(189),
        Key::Dot => Some(190),
        Key::Slash => Some(191),
        Key::BackQuote => Some(192),
        Key::LeftBracket => Some(219),
        Key::BackSlash => Some(220),
        Key::RightBracket => Some(221),
        Key::Quote => Some(222),
        _ => None,
    }
}

fn mouse_button_index_to_rdev(index: u8) -> Option<Button> {
    match index {
        0 => Some(Button::Left),
        1 => Some(Button::Right),
        2 => Some(Button::Middle),
        _ => None,
    }
}

// C# GlobalInputHookService.CheckModifiers compares the whole bitmask, not a
// subset. Keep matching pure so both keyboard and mouse paths use one rule.
fn shortcut_matches(
    config: &RadialShortcutConfig,
    key: Option<Key>,
    button: Option<Button>,
    modifiers: u8,
) -> bool {
    if modifiers != config.Modifiers {
        return false;
    }
    match config.Type {
        0 => button == mouse_button_index_to_rdev(config.MouseButton),
        1 => key == vk_to_rdev_key(config.Key),
        _ => false,
    }
}

/// Nama tampil satu virtual key Windows untuk label shortcut.
///
/// (PR #10 abeng, 30 Nov 2026): abeng merekam Shift+Win+`'` tapi yang
/// tampil "Oem7" — nama kode enum `Keys` C# (VK_OEM_7 = 0xDE). Tampilkan
/// KARAKTER aslinya (layout US), bukan nama kode OEM: `;` `=` `,` `-`
/// `.` `/` `` ` `` `[` `\` `]` `'`. Huruf/angka/F1–F12 + tombol bernama
/// umum juga dipetakan; sisanya "Tombol {vk}" — tidak pernah "Oem…"
/// atau "Key …".
fn vk_to_display(vk: u32) -> String {
    match vk {
        8 => "Backspace".to_string(),
        9 => "Tab".to_string(),
        13 => "Enter".to_string(),
        19 => "Pause".to_string(),
        20 => "CapsLock".to_string(),
        27 => "Esc".to_string(),
        32 => "Space".to_string(),
        33 => "PgUp".to_string(),
        34 => "PgDn".to_string(),
        35 => "End".to_string(),
        36 => "Home".to_string(),
        44 => "PrintScreen".to_string(),
        45 => "Insert".to_string(),
        46 => "Delete".to_string(),
        48..=57 => ((vk as u8) as char).to_string(),
        65..=90 => ((vk as u8) as char).to_string(),
        96..=105 => format!("Num {}", vk - 96),
        106 => "*".to_string(),
        107 => "+".to_string(),
        109 => "-".to_string(),
        110 => ".".to_string(),
        111 => "/".to_string(),
        112..=123 => format!("F{}", vk - 111),
        144 => "NumLock".to_string(),
        145 => "ScrollLock".to_string(),
        // Tombol OEM, layout US (VK_OEM_*): karakter yang tercetak di
        // tombolnya, bukan nama kodenya.
        186 => ";".to_string(),
        187 => "=".to_string(),
        188 => ",".to_string(),
        189 => "-".to_string(),
        190 => ".".to_string(),
        191 => "/".to_string(),
        192 => "`".to_string(),
        219 => "[".to_string(),
        220 => "\\".to_string(),
        221 => "]".to_string(),
        222 => "'".to_string(),
        other => format!("Tombol {other}"),
    }
}

fn shortcut_label(config: &RadialShortcutConfig) -> String {
    // Urutan modifier = paritas C# TriggerConfig.ToString():
    // Ctrl, Shift, Alt, Win ("Shift + Win + '" — bukan "Win + Shift").
    let mut parts = Vec::new();
    if config.Modifiers & 2 != 0 {
        parts.push("Ctrl");
    }
    if config.Modifiers & 4 != 0 {
        parts.push("Shift");
    }
    if config.Modifiers & 1 != 0 {
        parts.push("Alt");
    }
    if config.Modifiers & 8 != 0 {
        parts.push("Win");
    }
    let trigger = if config.Type == 0 {
        match config.MouseButton {
            0 => "Mouse Left".to_string(),
            1 => "Mouse Right".to_string(),
            2 => "Mouse Middle".to_string(),
            _ => format!("Mouse {}", config.MouseButton),
        }
    } else {
        vk_to_display(config.Key)
    };
    parts.push(&trigger);
    parts.join(" + ")
}

fn is_modifier_key(key: Key) -> bool {
    match key {
        Key::ShiftLeft
        | Key::ShiftRight
        | Key::ControlLeft
        | Key::ControlRight
        | Key::Alt
        | Key::MetaLeft
        | Key::MetaRight => true,
        // Windows: VK generik (lihat modifier_mask_for_key).
        #[cfg(target_os = "windows")]
        Key::Unknown(16) | Key::Unknown(17) | Key::Unknown(18) => true,
        _ => false,
    }
}

fn modifier_mask_for_key(key: Key) -> u8 {
    match key {
        Key::ShiftLeft | Key::ShiftRight => 4,
        Key::ControlLeft | Key::ControlRight => 2,
        Key::Alt => 1,
        Key::MetaLeft | Key::MetaRight => 8,
        // Windows: rdev 0.5.3 (`windows/keycodes.rs`) hanya memetakan
        // VK 160/161 (ShiftLeft/ShiftRight) — VK generik 16 (VK_SHIFT),
        // 17 (VK_CONTROL), 18 (VK_MENU) jadi `Key::Unknown(vk)`.
        // Low-level hook Windows/RDP bisa mengantarkan VK generik ini,
        // jadi tanpa lengan ini Shift "tidak terlihat" walau ditahan.
        // Di Linux, Unknown(16) adalah keycode evdev lain (KEY_Q) —
        // lengan ini sengaja HANYA Windows.
        #[cfg(target_os = "windows")]
        Key::Unknown(16) => 4,
        #[cfg(target_os = "windows")]
        Key::Unknown(17) => 2,
        #[cfg(target_os = "windows")]
        Key::Unknown(18) => 1,
        _ => 0,
    }
}

/// Mask modifier LIVE dari keyboard fisik saat ini (Windows saja).
///
/// Akar bug hotkey radial di Windows (29 Nov 2026): hook rdev TIDAK
/// selalu mengantarkan event Shift ke callback — `KeyPress(ShiftLeft)`
/// bisa hilang total (log `BMACHINE_DEBUG_HOOK` di PC: 0 event Shift,
/// padahal Ctrl/mouse tercatat normal), dan state `modifiers` yang
/// dilacak dari event bisa MACET di 4 (press tercatat, release hilang).
/// Akibatnya `ButtonPress(Middle)` tercatat `mods=0` walau Shift
/// ditahan, trigger tidak cocok, dan roda radial tidak pernah terbuka
/// — padahal app C# membuka rodanya dengan hotkey yang sama di PC
/// yang sama. `GetAsyncKeyState` membaca state fisik keyboard SAAT
/// INI, jadi keputusan trigger tidak lagi bergantung pada event Shift
/// yang (tidak) sampai. Dipakai lewat `effective_modifier_mask`.
#[cfg(target_os = "windows")]
fn live_modifier_mask() -> u8 {
    unsafe extern "system" {
        fn GetAsyncKeyState(v_key: i32) -> i16;
    }
    // VK_SHIFT=0x10, VK_CONTROL=0x11, VK_MENU=0x12, VK_LWIN=0x5B,
    // VK_RWIN=0x5C. Return negatif (bit 0x8000) = tombol sedang ditekan.
    let mut mask = 0u8;
    unsafe {
        if GetAsyncKeyState(0x10) < 0 {
            mask |= 4;
        }
        if GetAsyncKeyState(0x11) < 0 {
            mask |= 2;
        }
        if GetAsyncKeyState(0x12) < 0 {
            mask |= 1;
        }
        if GetAsyncKeyState(0x5B) < 0 || GetAsyncKeyState(0x5C) < 0 {
            mask |= 8;
        }
    }
    mask
}

/// State modifier live dari OS, bila platform menyediakannya.
#[cfg(target_os = "windows")]
fn live_modifier_mask_opt() -> Option<u8> {
    Some(live_modifier_mask())
}

/// Di luar Windows tidak ada pembacaan live — pakai state terlacak.
#[cfg(not(target_os = "windows"))]
fn live_modifier_mask_opt() -> Option<u8> {
    None
}

/// Pilih mask modifier efektif untuk pencocokan trigger.
///
/// `live` = mask LIVE dari OS (Some di Windows, None di platform lain).
/// State live MENANG atas state terlacak: state terlacak bisa kosong
/// (press Shift terlewat → trigger gagal walau Shift ditahan) atau
/// macet (release terlewat → Shift "nyangkut" → Middle tanpa Shift
/// malah trigger). Bila OS tidak menyediakan state live, jatuh kembali
/// ke state terlacak (perilaku lama).
fn effective_modifier_mask(tracked: u8, live: Option<u8>) -> u8 {
    live.unwrap_or(tracked)
}

fn cursor_screen_position() -> Option<(i32, i32)> {
    #[cfg(target_os = "windows")]
    {
        #[repr(C)]
        struct Point {
            x: i32,
            y: i32,
        }
        unsafe extern "system" {
            fn GetCursorPos(point: *mut Point) -> i32;
        }
        let mut point = Point { x: 0, y: 0 };
        if unsafe { GetCursorPos(&mut point) } != 0 {
            Some((point.x, point.y))
        } else {
            None
        }
    }
    #[cfg(not(target_os = "windows"))]
    {
        LAST_MOUSE_POS.lock().ok().map(|p| *p)
    }
}

/// Asal window radial (C# App.axaml.cs: posisi tengah di cursor:
/// screenPos - w*scaling/2, w = 320). `scale` = faktor DPI window
/// utama; hasil dalam physical px untuk Window::set_position.
fn radial_window_origin(cursor: (i32, i32), scale: f32) -> (i32, i32) {
    let half = (160.0 * scale) as i32;
    (cursor.0 - half, cursor.1 - half)
}

/// Posisi kursor (physical px) → koordinat lokal kanvas roda 320x320
/// (logical px, untuk `update-pointer` Slint). Dipakai poll hover
/// radial (30 Nov 2026): `cursor` dari `cursor_screen_position()`
/// (GetCursorPos di Windows, posisi hook rdev di Linux — keduanya
/// hidup walau mouse di-capture/grab), `origin` dari
/// `window().position()` roda saat ini. Di luar roda (>156px dari
/// pusat) hasilnya di luar 0..320 — `update-pointer` sendiri yang
/// membersihkan hover di deadzone luar.
fn radial_local_coords(cursor: (i32, i32), origin: (i32, i32), scale: f32) -> (f32, f32) {
    let s = if scale > 0.0 { scale } else { 1.0 };
    (
        (cursor.0 - origin.0) as f32 / s,
        (cursor.1 - origin.1) as f32 / s,
    )
}

/// Gated debug logging jalur tampil radial (29 Nov 2026):
/// `BMACHINE_DEBUG_RADIAL=1` mencetak tiap langkah open/show roda
/// ke stderr — dipakai memverifikasi di PC Windows, karena roda
/// tidak pernah tampil walau trigger hotkey-nya jalan (build
/// 6e3fd6c): log ini yang membedakan "callback tidak jalan" /
/// "`new()` gagal" / "`show()` gagal" / "window tampil tapi
/// tertutup roda C#" / "window tampil tapi tidak ter-render".
/// Pola sama dengan `BMACHINE_DEBUG_HOOK`.
fn radial_debug_enabled() -> bool {
    static ENABLED: std::sync::OnceLock<bool> = std::sync::OnceLock::new();
    *ENABLED.get_or_init(|| std::env::var("BMACHINE_DEBUG_RADIAL").is_ok())
}

fn radial_debug_log(msg: &str) {
    if radial_debug_enabled() {
        eprintln!("[radial] {msg}");
    }
}

/// Windows saja: paksa window radial ke PALING ATAS tanpa mencuri
/// fokus (`SetWindowPos(HWND_TOPMOST, SWP_NOACTIVATE)`).
///
/// Kenapa (29 Nov 2026): app C# membuka rodanya dengan hotkey YANG
/// SAMA, di cursor YANG SAMA, dengan piringan 200px yang SAMA —
/// bila roda C# tampil belakangan / di atas, roda port tertutup 100%
/// dan tampak "tidak pernah tampil" walau `show()` berhasil. Slint
/// `show()` tidak menjamin urutan z di antara dua window topmost
/// (dan pola hide+show di codebase ini pun hanya "naik ke depan"
/// terhadap window biasa), jadi tegaskan eksplisit lewat Win32.
/// HWND dicari lewat judul window (`ui/windows.slint`: "BMachine
/// Radial Menu") dengan FFI user32 mentah — pola yang sama seperti
/// `GetCursorPos`/`GetAsyncKeyState` di file ini (tanpa crate baru).
/// Mengembalikan true bila SetWindowPos berhasil.
#[cfg(target_os = "windows")]
fn force_radial_to_front() -> bool {
    use std::ffi::c_void;
    unsafe extern "system" {
        fn FindWindowW(class_name: *const u16, window_name: *const u16) -> *mut c_void;
        fn SetWindowPos(
            hwnd: *mut c_void,
            hwnd_insert_after: *mut c_void,
            x: i32,
            y: i32,
            cx: i32,
            cy: i32,
            flags: u32,
        ) -> i32;
    }
    const HWND_TOPMOST: *mut c_void = -1isize as *mut c_void;
    const SWP_NOSIZE: u32 = 0x0001;
    const SWP_NOMOVE: u32 = 0x0002;
    const SWP_NOACTIVATE: u32 = 0x0010;
    const SWP_SHOWWINDOW: u32 = 0x0040;
    // Judul harus sama dengan `title` RadialMenuWindow di
    // ui/windows.slint.
    let mut title: Vec<u16> = "BMachine Radial Menu".encode_utf16().collect();
    title.push(0);
    let hwnd = unsafe { FindWindowW(std::ptr::null(), title.as_ptr()) };
    if hwnd.is_null() {
        radial_debug_log("to-front: FindWindowW tidak menemukan window radial");
        return false;
    }
    let ok = unsafe {
        SetWindowPos(
            hwnd,
            HWND_TOPMOST,
            0,
            0,
            0,
            0,
            SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE | SWP_SHOWWINDOW,
        )
    } != 0;
    radial_debug_log(&format!("to-front: SetWindowPos(HWND_TOPMOST) = {ok}"));
    ok
}

/// Di luar Windows tidak ada window C# yang menyaingi — no-op.
#[cfg(not(target_os = "windows"))]
fn force_radial_to_front() -> bool {
    false
}

/// Windows saja: sembunyikan satu window dari taskbar (padanan C#
/// `ShowInTaskbar=false` — dipakai Avalonia untuk RadialMenuWindow,
/// TaskMonitorWindow, UpdateDialogWindow, FloatingWidgetView).
///
/// Caranya (Win32 mentah, pola sama seperti `force_radial_to_front` —
/// tanpa crate baru): tambah `WS_EX_TOOLWINDOW` ke extended style
/// lalu `SetWindowPos(SWP_FRAMECHANGED)` supaya shell mengevaluasi
/// ulang tombol taskbar. Tool window juga hilang dari Alt+Tab —
/// sama seperti C# (dan memang yang diinginkan untuk window
/// mengambang/transien, bukan jendela dokumen).
/// HWND dicari lewat judul window — karena itu judul window yang
/// disembunyikan HARUS unik (PopupListWindow/ThemePopupWindow/
/// FlyoutWindow dulu semua berjudul "BMachine" sama seperti main
/// window — sudah diganti jadi unik di `ui/main.slint`, 30 Nov 2026 —
/// supaya FindWindowW tidak salah menemukan main window).
/// Dipanggil sesudah `show()` (HWND ada begitu winit membuat window
/// — terbukti pola radial). Mengembalikan true bila gaya berhasil
/// diterapkan. Log debug lewat `BMACHINE_DEBUG_TASKBAR`.
#[cfg(target_os = "windows")]
fn hide_window_from_taskbar(title: &str) -> bool {
    use std::ffi::c_void;
    unsafe extern "system" {
        fn FindWindowW(class_name: *const u16, window_name: *const u16) -> *mut c_void;
        fn GetWindowLongPtrW(hwnd: *mut c_void, index: i32) -> isize;
        fn SetWindowLongPtrW(hwnd: *mut c_void, index: i32, new_long: isize) -> isize;
        fn SetWindowPos(
            hwnd: *mut c_void,
            hwnd_insert_after: *mut c_void,
            x: i32,
            y: i32,
            cx: i32,
            cy: i32,
            flags: u32,
        ) -> i32;
    }
    const GWL_EXSTYLE: i32 = -20;
    const WS_EX_TOOLWINDOW: isize = 0x0000_0080;
    const SWP_NOSIZE: u32 = 0x0001;
    const SWP_NOMOVE: u32 = 0x0002;
    const SWP_NOZORDER: u32 = 0x0004;
    const SWP_NOACTIVATE: u32 = 0x0010;
    const SWP_FRAMECHANGED: u32 = 0x0020;
    let mut title_w: Vec<u16> = title.encode_utf16().collect();
    title_w.push(0);
    let hwnd = unsafe { FindWindowW(std::ptr::null(), title_w.as_ptr()) };
    if hwnd.is_null() {
        taskbar_debug_log(&format!(
            "hide-from-taskbar: FindWindowW tidak menemukan \"{title}\""
        ));
        return false;
    }
    let ex = unsafe { GetWindowLongPtrW(hwnd, GWL_EXSTYLE) };
    unsafe { SetWindowLongPtrW(hwnd, GWL_EXSTYLE, ex | WS_EX_TOOLWINDOW) };
    let ok = unsafe {
        SetWindowPos(
            hwnd,
            std::ptr::null_mut(),
            0,
            0,
            0,
            0,
            SWP_NOSIZE | SWP_NOMOVE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED,
        )
    } != 0;
    taskbar_debug_log(&format!(
        "hide-from-taskbar: \"{title}\" exstyle {ex:#x} -> {:#x}, SetWindowPos = {ok}",
        ex | WS_EX_TOOLWINDOW
    ));
    ok
}

/// Di luar Windows tidak ada taskbar Windows — no-op.
#[cfg(not(target_os = "windows"))]
fn hide_window_from_taskbar(_title: &str) -> bool {
    false
}

#[cfg(target_os = "windows")]
fn taskbar_debug_enabled() -> bool {
    static ENABLED: std::sync::OnceLock<bool> = std::sync::OnceLock::new();
    *ENABLED.get_or_init(|| std::env::var("BMACHINE_DEBUG_TASKBAR").is_ok())
}

#[cfg(target_os = "windows")]
fn taskbar_debug_log(msg: &str) {
    if taskbar_debug_enabled() {
        eprintln!("[taskbar] {msg}");
    }
}

/// Format angka dengan pemisah ribuan titik (1.280 — C#
/// FormattedPoints / FormattedTotalPoints).
fn format_id_number(n: i64) -> String {
    let neg = n < 0;
    let s = n.abs().to_string();
    let mut out = String::new();
    for (i, ch) in s.chars().enumerate() {
        if i > 0 && (s.len() - i) % 3 == 0 {
            out.push('.');
        }
        out.push(ch);
    }
    if neg {
        format!("-{}", out)
    } else {
        out
    }
}

/// Format satu nilai poin ("1280" atau "1.280" → "1.280"); nilai
/// non-angka dikembalikan apa adanya.
fn format_points_value(s: &str) -> String {
    let t = s.trim();
    match t.replace('.', "").replace(',', "").parse::<i64>() {
        Ok(n) => format_id_number(n),
        Err(_) => t.to_string(),
    }
}

/// Muat baris leaderboard dari DB (Lb.Row.N = "nama\tpoin") + hitung
/// total poin (C# FormattedTotalPoints — jumlah semua baris).
/// Dipakai saat startup + refresh FAB.
fn load_leaderboard(ui: &AppWindow, db: &Option<Arc<Mutex<DatabaseService>>>) {
    let mut lb_rows: Vec<slint::SharedString> = vec![];
    if let Some(db_mutex) = db {
        if let Ok(db_guard) = db_mutex.lock() {
            for i in 1..=10 {
                let key = format!("Lb.Row.{}", i);
                if let Some(v) = db_guard.get(&key) {
                    lb_rows.push(slint::SharedString::from(v.clone()));
                }
            }
        }
    }
    let lb_count = lb_rows.len() as i32;
    let lc0: Vec<slint::SharedString> = lb_rows
        .iter()
        .map(|r| slint::SharedString::from(r.split('\t').next().unwrap_or("").to_string()))
        .collect();
    let lc1: Vec<slint::SharedString> = lb_rows
        .iter()
        .map(|r| {
            slint::SharedString::from(format_points_value(
                r.split('\t').nth(1).unwrap_or(""),
            ))
        })
        .collect();
    let total: i64 = lb_rows
        .iter()
        .map(|r| {
            r.split('\t')
                .nth(1)
                .unwrap_or("")
                .replace('.', "")
                .replace(',', "")
                .trim()
                .parse::<i64>()
                .unwrap_or(0)
        })
        .sum();
    ui.set_lb_rows(slint::ModelRc::new(slint::VecModel::from(lb_rows)));
    ui.set_lb_row_count(lb_count);
    ui.set_lb_col0(slint::ModelRc::new(slint::VecModel::from(lc0)));
    ui.set_lb_col1(slint::ModelRc::new(slint::VecModel::from(lc1)));
    ui.set_lb_total(slint::SharedString::from(format_id_number(total)));
}

/// Posisi window (logis w×h) di tengah window utama (CenterOwner /
/// CenterScreen ala C# — Slint tidak punya API itu; hitung dari
/// pos/ukuran window utama). Hasil physical px untuk set_position.
/// Posisi di-clamp >= 0 supaya titlebar selalu dalam layar (tanpa
/// clamp, window yang lebih besar dari main window — mis. Toolbox
/// 1024x730 vs main 960x640 — terbit di (-32,-45) dan titlebar
/// tidak terjangkau). Slint 1.19 tidak menyediakan ukuran layar,
/// jadi CenterScreen murni tidak bisa — tengah main window + clamp
/// adalah pendekatan terdekat.
fn center_over_main(ui: &AppWindow, w: i32, h: i32) -> (i32, i32) {
    let win = ui.window();
    let pos = win.position();
    let size = win.size();
    let scale = win.scale_factor();
    let pw = (w as f32 * scale) as i32;
    let ph = (h as f32 * scale) as i32;
    (
        (pos.x + (size.width as i32 - pw) / 2).max(0),
        (pos.y + (size.height as i32 - ph) / 2).max(0),
    )
}

/// Baca geometri window (logis x/y/w/h) dari DB; None bila belum
/// ada / tidak valid.
fn read_window_geometry(
    db: &Option<Arc<Mutex<DatabaseService>>>,
    prefix: &str,
) -> Option<(i32, i32, i32, i32)> {
    let db_mutex = db.as_ref()?;
    let guard = db_mutex.lock().ok()?;
    let x: i32 = guard.get(&format!("{}.X", prefix))?.parse().ok()?;
    let y: i32 = guard.get(&format!("{}.Y", prefix))?.parse().ok()?;
    let w: i32 = guard.get(&format!("{}.Width", prefix))?.parse().ok()?;
    let h: i32 = guard.get(&format!("{}.Height", prefix))?.parse().ok()?;
    if w <= 0 || h <= 0 {
        return None;
    }
    Some((x, y, w, h))
}

/// Simpan geometri window (logis) ke DB.
fn save_window_geometry(
    win: &slint::Window,
    db: &Option<Arc<Mutex<DatabaseService>>>,
    prefix: &str,
) {
    let Some(db_mutex) = db.as_ref() else {
        return;
    };
    let Ok(mut guard) = db_mutex.lock() else {
        return;
    };
    let scale = win.scale_factor();
    if scale <= 0.0 {
        return;
    }
    let pos = win.position();
    let size = win.size();
    let x = (pos.x as f32 / scale) as i32;
    let y = (pos.y as f32 / scale) as i32;
    let w = (size.width as f32 / scale) as i32;
    let h = (size.height as f32 / scale) as i32;
    let _ = guard.set(&format!("{}.X", prefix), &x.to_string(), "Int");
    let _ = guard.set(&format!("{}.Y", prefix), &y.to_string(), "Int");
    let _ = guard.set(&format!("{}.Width", prefix), &w.to_string(), "Int");
    let _ = guard.set(&format!("{}.Height", prefix), &h.to_string(), "Int");
}

/// ---- Dynamic Bar: notifikasi kartu masuk + poin bertambah ----
/// Satu notifikasi di panel bar (terbaru dulu, maks
/// BAR_MAX_NOTIFICATIONS). `kind`: "card" | "points"; `category`:
/// "EDITING" | "REVISION" | "LATE" | "POINTS" | "".
#[derive(Clone, Debug)]
struct BarNotification {
    kind: String,
    category: String,
    title: String,
    sub: String,
}

/// State bersama Dynamic Bar: kartu yang sudah pernah terlihat per
/// list Trello + poin terakhir + daftar notifikasi. Dibagi ke
/// thread sync Trello (deteksi kartu baru) dan timer sinkronisasi
/// bar (deteksi poin naik + salin angka ke window bar).
#[derive(Default)]
struct BarState {
    seen_cards: std::collections::HashMap<String, std::collections::HashSet<String>>,
    synced_lists: std::collections::HashSet<String>,
    last_points: Option<i64>,
    notifications: Vec<BarNotification>,
    /// Mood maskot dari event terakhir: ("happy"|"surprised"|
    /// "running"|"waiting"|"failed"|"review", sampai-kapan). Timer
    /// 2 detik membacanya dan mendorong ke properti `pet-mood`
    /// window bar; kedaluwarsa → "idle". Tidur/sapa dihitung sisi
    /// Slint (effective-mood).
    pet_mood_until: Option<(String, Instant)>,
    /// State island Notch (Aksara) — Focus/Water/Todo/Shelf.
    /// Hidup selama aplikasi jalan (bukan per-window); Water /
    /// Todo / Shelf dipersist ke DB (kunci Settings.Notch.*).
    /// Focus ephemeral (tidak dipersist, seperti Aksara).
    pub focus: notch_state::FocusState,
    pub water: notch_state::WaterState,
    pub todo: notch_state::TodoState,
    pub shelf: notch_state::ShelfState,
}

type BarStore = Arc<Mutex<BarState>>;

/// Muat state island Notch (Water/Todo/Shelf) dari DB ke BarState.
/// Dipanggil sekali saat startup (sebelum bar dibuka). Kunci:
/// - Water: Settings.Notch.WaterGoal/ Serving / ReminderMin /
///   ReminderOn / WaterToday (JSON {date, ml, hours[24]}).
/// - Todo: Settings.Notch.TodoList (JSON [{text, done}]).
/// - Shelf: Settings.Notch.ShelfPaths (JSON [path]).
/// Nilai hilang/rusak → default (tidak panik).
fn load_notch_island_from_db(bar_store: &BarStore, db: &Option<Arc<Mutex<DatabaseService>>>) {
    let Some(db_mutex) = db else {
        return;
    };
    let Ok(guard) = db_mutex.lock() else {
        return;
    };
    let mut st = match bar_store.lock() {
        Ok(s) => s,
        Err(_) => return,
    };
    // Water — pengaturan.
    if let Some(v) = guard.get("Settings.Notch.WaterGoal") {
        if let Ok(n) = v.parse::<i32>() {
            st.water.goal_ml = n.clamp(250, 10_000);
        }
    }
    if let Some(v) = guard.get("Settings.Notch.WaterServing") {
        if let Ok(n) = v.parse::<i32>() {
            st.water.serving_ml = n.clamp(50, 1_000);
        }
    }
    if let Some(v) = guard.get("Settings.Notch.WaterReminderMin") {
        if let Ok(n) = v.parse::<i32>() {
            st.water.reminder_min = n.clamp(15, 180);
        }
    }
    if let Some(v) = guard.get("Settings.Notch.WaterReminderOn") {
        st.water.reminder_on = v != "false" && v != "False" && v != "0";
    }
    // Water — total hari ini (JSON).
    if let Some(v) = guard.get("Settings.Notch.WaterToday") {
        if let Ok(j) = serde_json::from_str::<serde_json::Value>(&v) {
            let date = j.get("date").and_then(|d| d.as_str()).unwrap_or("");
            let today = notch_state::today_ymd();
            if date == today {
                if let Some(ml) = j.get("ml").and_then(|m| m.as_i64()) {
                    st.water.today_ml = ml as i32;
                }
                if let Some(hours) = j.get("hours").and_then(|h| h.as_array()) {
                    for (i, h) in hours.iter().enumerate().take(24) {
                        if let Some(n) = h.as_i64() {
                            st.water.hours[i] = n as i32;
                        }
                    }
                }
                st.water.date = today;
            }
        }
    }
    // Todo (JSON).
    if let Some(v) = guard.get("Settings.Notch.TodoList") {
        if let Ok(items) = serde_json::from_str::<Vec<notch_state::TodoItem>>(&v) {
            st.todo.items = items;
        }
    }
    // Shelf (JSON).
    if let Some(v) = guard.get("Settings.Notch.ShelfPaths") {
        if let Ok(paths) = serde_json::from_str::<Vec<String>>(&v) {
            st.shelf.paths = paths;
        }
    }
}

/// Simpan Water ke DB (dipanggil tiap Drink + tiap ubah setting).
fn save_notch_water(db: &Option<Arc<Mutex<DatabaseService>>>, w: &notch_state::WaterState) {
    let Some(db_mutex) = db else {
        return;
    };
    let Ok(mut guard) = db_mutex.lock() else {
        return;
    };
    let _ = guard.set("Settings.Notch.WaterGoal", &w.goal_ml.to_string(), "Int");
    let _ = guard.set("Settings.Notch.WaterServing", &w.serving_ml.to_string(), "Int");
    let _ = guard.set(
        "Settings.Notch.WaterReminderMin",
        &w.reminder_min.to_string(),
        "Int",
    );
    let _ = guard.set(
        "Settings.Notch.WaterReminderOn",
        if w.reminder_on { "true" } else { "false" },
        "Bool",
    );
    let json = serde_json::json!({
        "date": w.date,
        "ml": w.today_ml,
        "hours": w.hours,
    });
    let _ = guard.set("Settings.Notch.WaterToday", &json.to_string(), "String");
}

/// Simpan Todo ke DB.
fn save_notch_todo(db: &Option<Arc<Mutex<DatabaseService>>>, t: &notch_state::TodoState) {
    let Some(db_mutex) = db else {
        return;
    };
    if let Ok(mut guard) = db_mutex.lock() {
        if let Ok(json) = serde_json::to_string(&t.items) {
            let _ = guard.set("Settings.Notch.TodoList", &json, "String");
        }
    }
}

/// Simpan Shelf ke DB.
fn save_notch_shelf(db: &Option<Arc<Mutex<DatabaseService>>>, s: &notch_state::ShelfState) {
    let Some(db_mutex) = db else {
        return;
    };
    if let Ok(mut guard) = db_mutex.lock() {
        if let Ok(json) = serde_json::to_string(&s.paths) {
            let _ = guard.set("Settings.Notch.ShelfPaths", &json, "String");
        }
    }
}

/// Dorong state island Notch ke properti window bar (dipanggil
/// saat bar dibuka + tiap tick 250ms untuk jam/countdown).
/// `clock`/`date`/`battery` diisi pemanggil (tick), sisanya dari
/// BarState.
fn push_notch_to_bar(
    w: &DynamicBarWindow,
    st: &BarState,
    clock: &str,
    date: &str,
    battery: i32,
) {
    w.set_notch_clock(slint::SharedString::from(clock));
    w.set_notch_date(slint::SharedString::from(date));
    w.set_notch_battery(battery);
    w.set_notch_focus_remaining(st.focus.remaining_now());
    w.set_notch_focus_running(st.focus.running);
    w.set_notch_focus_is_break(st.focus.is_break);
    w.set_notch_focus_label(slint::SharedString::from(st.focus.label()));
    w.set_notch_water_today(st.water.today_ml);
    w.set_notch_water_goal(st.water.goal_ml);
    w.set_notch_water_serving(st.water.serving_ml);
    w.set_notch_water_chart(slint::ModelRc::new(slint::VecModel::from(
        st.water.chart_last10(),
    )));
    w.set_notch_water_reminder_min(st.water.reminder_min);
    w.set_notch_water_reminder_on(st.water.reminder_on);
    let texts: Vec<slint::SharedString> = st
        .todo
        .items
        .iter()
        .map(|t| slint::SharedString::from(t.text.as_str()))
        .collect();
    let dones: Vec<bool> = st.todo.items.iter().map(|t| t.done).collect();
    w.set_notch_todo_texts(slint::ModelRc::new(slint::VecModel::from(texts)));
    w.set_notch_todo_dones(slint::ModelRc::new(slint::VecModel::from(dones)));
    w.set_notch_todo_done_count(st.todo.done_count() as i32);
    let paths: Vec<slint::SharedString> = st
        .shelf
        .paths
        .iter()
        .map(|p| slint::SharedString::from(p.as_str()))
        .collect();
    let names: Vec<slint::SharedString> = st
        .shelf
        .paths
        .iter()
        .map(|p| slint::SharedString::from(notch_state::shelf_name(p).as_str()))
        .collect();
    let details: Vec<slint::SharedString> = st
        .shelf
        .paths
        .iter()
        .map(|p| slint::SharedString::from(notch_state::shelf_detail(p).as_str()))
        .collect();
    let is_image: Vec<bool> = st.shelf.paths.iter().map(|p| notch_state::shelf_is_image(p)).collect();
    let is_folder: Vec<bool> = st.shelf.paths.iter().map(|p| notch_state::shelf_is_folder(p)).collect();
    w.set_notch_shelf_paths(slint::ModelRc::new(slint::VecModel::from(paths)));
    w.set_notch_shelf_names(slint::ModelRc::new(slint::VecModel::from(names)));
    w.set_notch_shelf_details(slint::ModelRc::new(slint::VecModel::from(details)));
    w.set_notch_shelf_is_image(slint::ModelRc::new(slint::VecModel::from(is_image)));
    w.set_notch_shelf_is_folder(slint::ModelRc::new(slint::VecModel::from(is_folder)));
}

/// Set mood maskot (PetDex + blob notch) dengan kedaluwarsa —
/// kanal yang sama dengan "happy"/"surprised" yang sudah ada
/// (`pet_mood_until` di BarState; kedaluwarsa → "idle"). Event
/// berikutnya menimpa mood ini.
fn set_pet_mood(bar_store: &BarStore, mood: &str, secs: u64) {
    if let Ok(mut st) = bar_store.lock() {
        st.pet_mood_until = Some((
            mood.to_string(),
            Instant::now() + std::time::Duration::from_secs(secs),
        ));
    }
}

const BAR_MAX_NOTIFICATIONS: usize = 10;
const BAR_MAX_NEW_PER_SYNC: usize = 3;

/// Jarak tepi atas layar untuk mode Pill (abeng 29 Nov 2026):
/// pill MENGAMBANG seperti Dynamic Island iPhone — tidak menempel
/// ke tepi atas, melainkan berjarak segini dari atas layar
/// (logical px, dikali scale factor saat diposisikan).
/// Nilai default 10 px (ala iPhone). Ubah konstanta ini saja
/// bila abeng minta jarak yang lain. HANYA berlaku untuk mode
/// "pill"; mode "notch" (Aksara) tetap menempel di atas (y=0,
/// sesuai spek Aksara) dan mode "pet" memakai posisi tersimpan
/// (default y=60).
const PILL_TOP_MARGIN_LOGICAL: f32 = 10.0;

/// Catat hasil sync satu list Trello: kartu yang id-nya belum
/// pernah terlihat menjadi notifikasi. Sync PERTAMA list itu =
/// baseline (tidak ada notifikasi — kalau tidak, semua kartu lama
/// ikut berbunyi saat aplikasi dibuka). Maks
/// BAR_MAX_NEW_PER_SYNC notifikasi per sync supaya satu refresh
/// besar tidak membanjiri panel.
/// Mengembalikan jumlah kartu BARU yang dicatat (0 bila
/// baseline / tidak ada yang baru) — dipakai pemanggil untuk
/// memicu ucapan voice maskot.
fn record_list_sync(
    state: &mut BarState,
    list_id: &str,
    category: &str,
    cards: &[(String, String)],
) -> usize {
    let baseline = !state.synced_lists.contains(list_id);
    state.synced_lists.insert(list_id.to_string());
    let seen = state.seen_cards.entry(list_id.to_string()).or_default();
    let mut fresh: Vec<(String, String)> = Vec::new();
    for (id, name) in cards {
        if !seen.contains(id) {
            if !baseline && fresh.len() < BAR_MAX_NEW_PER_SYNC {
                fresh.push((id.clone(), name.clone()));
            }
            seen.insert(id.clone());
        }
    }
    let fresh_count = fresh.len();
    for (_id, name) in fresh {
        state.notifications.insert(
            0,
            BarNotification {
                kind: "card".to_string(),
                category: category.to_string(),
                title: name,
                sub: format!("Kartu baru di {}", category),
            },
        );
    }
    state.notifications.truncate(BAR_MAX_NOTIFICATIONS);
    fresh_count
}

/// Catat nilai Stat.Points sekarang: naik dari baseline terakhir
/// → satu notifikasi "Poin bertambah". Panggilan pertama hanya
/// menyimpan baseline (None). Turun / sama / tidak bisa di-parse
/// → None (poin di port tidak pernah turun; bila turun pun tidak
/// ada bunyi — hanya kenaikan yang diberitahukan).
fn record_points(state: &mut BarState, current: &str) -> Option<(i64, i64)> {
    let cur: i64 = current.trim().replace('.', "").parse().ok()?;
    let prev = state.last_points.replace(cur)?;
    if cur > prev {
        state.notifications.insert(
            0,
            BarNotification {
                kind: "points".to_string(),
                category: "POINTS".to_string(),
                title: "Poin bertambah".to_string(),
                sub: format!("{} → {}", prev, cur),
            },
        );
        state.notifications.truncate(BAR_MAX_NOTIFICATIONS);
        Some((prev, cur))
    } else {
        None
    }
}

/// Parse angka stat ("24", "4.180", "-") → f64; gagal → 0.
fn parse_stat_num(s: &str) -> f64 {
    let t = s.trim().replace('.', "").replace(',', "");
    t.parse::<f64>().unwrap_or(0.0)
}

/// Perintah Path busur gauge TERISI (DESIGN_SYSTEM.md §22): busur elips
/// parsial dari (6,40) ke titik ujung rasio — SAMA persis dengan busur
/// track penuh ("M 0 40 A 50 28 0 0 1 100 40"), hanya titik akhirnya
/// mengikuti rasio. Dihitung di Rust (bukan di .slint) karena .slint
/// tidak bisa mengubah angka jadi string untuk `commands`.
/// Geometri SAMA dengan properti .slint gauge-theta/gauge-end-x/
/// gauge-end-y di StatWidget (dot memakai rumus yang sama) — keduanya
/// harus tetap sinkron. Rasio di-clamp 0..1.
/// Geometri ujung-ke-ujung (koreksi abeng 28 Nov 13:07, ref Stress):
/// busur dari x=0 (tepi kiri card) ke x=100 (tepi kanan card), rx=50,
/// tanpa margin garis — dulu (6,40)→(94,40), rx=44, arc hanya ~80%
/// lebar card. Puncak tetap (50,12), baseline y=40.
fn gauge_arc_commands(ratio: f32) -> String {
    let r = ratio.clamp(0.0, 1.0);
    let theta = (1.0 - r) * std::f32::consts::PI;
    let end_x = 50.0 + 50.0 * theta.cos();
    let end_y = 40.0 - 28.0 * theta.sin();
    format!("M 0 40 A 50 28 0 0 1 {end_x:.2} {end_y:.2}")
}

/// Rasio gauge template widget (DESIGN_SYSTEM.md §22): tiap nilai
/// dibagi nilai TERBESAR keempat widget (EDITING/REVISION/LATE/
/// POINTS) → 0..1. Dipanggil timer sinkronisasi bar tiap 2 detik,
/// jadi rasio menyusul perubahan stat paling lambat 2 detik — sama
/// seperti salinan stat ke bar. Semua nol → semua rasio 0.
fn update_gauge_ratios(ui: &AppWindow) {
    let e = parse_stat_num(&ui.get_stat_editing());
    let r = parse_stat_num(&ui.get_stat_revision());
    let l = parse_stat_num(&ui.get_stat_late());
    let p = parse_stat_num(&ui.get_stat_points());
    let max = e.max(r).max(l).max(p);
    let ratio = |v: f64| if max > 0.0 { (v / max) as f32 } else { 0.0f32 };
    ui.set_gauge_editing(ratio(e));
    ui.set_gauge_revision(ratio(r));
    ui.set_gauge_late(ratio(l));
    ui.set_gauge_points(ratio(p));
    ui.set_gauge_arc_editing(slint::SharedString::from(gauge_arc_commands(ratio(e))));
    ui.set_gauge_arc_revision(slint::SharedString::from(gauge_arc_commands(ratio(r))));
    ui.set_gauge_arc_late(slint::SharedString::from(gauge_arc_commands(ratio(l))));
    ui.set_gauge_arc_points(slint::SharedString::from(gauge_arc_commands(ratio(p))));
}

/// Baca posisi tersimpan Dynamic Bar (logis x/y) dari DB; None
/// bila belum ada / tidak valid.
fn read_bar_position(db: &Option<Arc<Mutex<DatabaseService>>>) -> Option<(i32, i32)> {
    let db_mutex = db.as_ref()?;
    let guard = db_mutex.lock().ok()?;
    let x: i32 = guard.get("DynamicBar.X")?.parse().ok()?;
    let y: i32 = guard.get("DynamicBar.Y")?.parse().ok()?;
    Some((x, y))
}

/// Geometri window utama tersimpan (C#: MainWindowViewModel.
/// GetSavedWindowState + App.axaml.cs pre-show + MainWindow.axaml.cs
/// OnOpened). W/H dibaca sebagai f64 (C# double.TryParse); valid bila
/// W > MinWidth port (520 — sama seperti C# MinWidth) dan H > 0.
/// Ukuran di-clamp ke [520, 3840] x [500, 2160]: C# App.axaml.cs
/// meng-clamp [800, 3840] x [500, 2160], tapi floor lebar 800
/// bertentangan dengan MinWidth 520 port (keputusan abeng 27 Nov
/// 2026) — OnOpened sendiri hanya mensyaratkan W > MinWidth — jadi
/// floor lebar mengikuti MinWidth port. None bila key tidak ada/rusak.
fn parse_saved_window_size(w: &str, h: &str) -> Option<(u32, u32)> {
    let wf: f64 = w.trim().parse().ok()?;
    let hf: f64 = h.trim().parse().ok()?;
    if wf <= 520.0 || hf <= 0.0 {
        return None;
    }
    Some((
        wf.clamp(520.0, 3840.0) as u32,
        hf.clamp(500.0, 2160.0) as u32,
    ))
}

/// Posisi window tersimpan (C#: int.TryParse, default 0).
/// (0, 0) = belum pernah disimpan (C# OnOpened: posisi hanya
/// diterapkan bila X != 0 || Y != 0) → None.
fn parse_saved_window_pos(x: &str, y: &str) -> Option<(i32, i32)> {
    let xi: i32 = x.trim().parse().ok()?;
    let yi: i32 = y.trim().parse().ok()?;
    if xi == 0 && yi == 0 {
        return None;
    }
    Some((xi, yi))
}

/// Simpan ukuran + posisi window utama ke DB (C#:
/// MainWindow.OnClosing — hanya saat Normal; bila maximized,
/// hanya State yang ditulis dan geometri Normal lama dipertahankan).
/// Dipanggil dari on_close_requested dan dari
/// on_confirm_exit (process::exit melewatkan close-requested).
fn save_window_state_to_db(db: &Option<Arc<Mutex<DatabaseService>>>, ui: &AppWindow) {
    let Some(db_mutex) = db.as_ref() else {
        return;
    };
    let Ok(mut guard) = db_mutex.lock() else {
        return;
    };
    if ui.window().is_maximized() {
        let _ = guard.set("Configs.Window.State", "Maximized", "String");
        return;
    }
    let size = ui.window().size();
    let pos = ui.window().position();
    let _ = guard.set("Configs.Window.Width", &size.width.to_string(), "String");
    let _ = guard.set(
        "Configs.Window.Height",
        &size.height.to_string(),
        "String",
    );
    let _ = guard.set("Configs.Window.State", "Normal", "String");
    let _ = guard.set("Configs.Window.X", &pos.x.to_string(), "String");
    let _ = guard.set("Configs.Window.Y", &pos.y.to_string(), "String");
}

/// Simpan posisi Dynamic Bar (logis) ke DB. Hanya X/Y — lebar dan
/// tinggi bar diatur .slint (560px / 46px atau mengembang), jadi
/// tidak disimpan seperti window lain.
fn save_bar_position(win: &slint::Window, db: &Option<Arc<Mutex<DatabaseService>>>) {    let Some(db_mutex) = db.as_ref() else {
        return;
    };
    let Ok(mut guard) = db_mutex.lock() else {
        return;
    };
    let scale = win.scale_factor();
    if scale <= 0.0 {
        return;
    }
    let pos = win.position();
    let x = (pos.x as f32 / scale) as i32;
    let y = (pos.y as f32 / scale) as i32;
    let _ = guard.set("DynamicBar.X", &x.to_string(), "Int");
    let _ = guard.set("DynamicBar.Y", &y.to_string(), "Int");
}

/// Nilai default grid spreadsheet — KOSONG (27 Nov 2026, keputusan
/// abeng: default publish harus bersih, tidak ada data contoh).
/// Dipakai bila belum ada snapshot di DB.
const SHEET_DEFAULT_ROWS: [[&str; 7]; 0] = [];

fn sheet_model(v: Vec<String>) -> slint::ModelRc<slint::SharedString> {
    slint::ModelRc::new(slint::VecModel::from(
        v.into_iter().map(slint::SharedString::from).collect::<Vec<_>>(),
    ))
}

fn sheet_model_bool(v: Vec<bool>) -> slint::ModelRc<bool> {
    slint::ModelRc::new(slint::VecModel::from(v))
}

fn sheet_int_model(v: Vec<i32>) -> slint::ModelRc<i32> {
    slint::ModelRc::new(slint::VecModel::from(v))
}

/// Model nested [[string]] untuk grid Slint (satu baris = satu model
/// dalam).
fn str_nested_model(rows: &[Vec<String>]) -> slint::ModelRc<slint::ModelRc<slint::SharedString>> {
    slint::ModelRc::new(slint::VecModel::from(
        rows.iter().map(|r| sheet_model(r.clone())).collect::<Vec<_>>(),
    ))
}

/// Baca model nested [[string]] dari Slint kembali ke Vec<Vec<String>>.
fn read_nested_str_model(
    m: slint::ModelRc<slint::ModelRc<slint::SharedString>>,
) -> Vec<Vec<String>> {
    m.iter()
        .map(|row| row.iter().map(|s| s.to_string()).collect())
        .collect()
}

fn float_model(v: Vec<f32>) -> slint::ModelRc<f32> {
    slint::ModelRc::new(slint::VecModel::from(v))
}

/// Offset-x kumulatif (px) tiap kolom dari lebarnya.
fn col_x_offsets(cols: &[sheet_model::DynColumn]) -> Vec<f32> {
    let mut offs = Vec::with_capacity(cols.len());
    let mut acc = 0.0f32;
    for c in cols {
        offs.push(acc);
        acc += c.width_px;
    }
    offs
}

/// Hit-test kolom dari posisi x (px, koordinat isi Flickable):
/// x < 43px = gutter -> -1; selebihnya jalan di offset kumulatif
/// lebar kolom. Dihitung Rust karena Slint 1.19 tidak punya `for`
/// di dalam fungsi.
fn sheet_hit_col(x_px: f32, cols: &[sheet_model::DynColumn]) -> i32 {
    let px = x_px - 43.0;
    if px < 0.0 {
        return -1;
    }
    let mut acc = 0.0f32;
    for (i, c) in cols.iter().enumerate() {
        if px < acc + c.width_px {
            return i as i32;
        }
        acc += c.width_px;
    }
    cols.len() as i32 - 1
}

/// Hitung model sel-rows baru dari seleksi lama.
/// mode 0 = satu baris (klik biasa), 1 = tambah rentang anchor..r
/// (Shift+klik/seret), 2 = balik baris (Ctrl+klik).
fn sheet_select_rows(current: &[bool], row: usize, mode: i32, anchor: usize) -> Vec<bool> {
    let mut sel = current.to_vec();
    if row >= sel.len() || sel.is_empty() {
        return sel;
    }
    let anchor = anchor.min(sel.len() - 1);
    match mode {
        1 => {
            let (lo, hi) = if anchor <= row { (anchor, row) } else { (row, anchor) };
            for i in lo..=hi.min(sel.len() - 1) {
                sel[i] = true;
            }
        }
        2 => {
            sel[row] = !sel[row];
        }
        _ => {
            for v in sel.iter_mut() {
                *v = false;
            }
            sel[row] = true;
        }
    }
    sel
}

/// Label halaman ("Hal 1 dari 164") — dihitung Rust.
fn page_label(st: &spreadsheet_guard::SpreadsheetState, total: usize) -> String {
    if total == 0 {
        return "Hal 0 dari 0".to_string();
    }
    let pages = total.div_ceil(st.page_size);
    let cur = st.page_start / st.page_size + 1;
    format!("Hal {} dari {}", cur, pages)
}

/// Dorong definisi kolom + paging dari state ke window utama.
/// Dipanggil tiap push grid (kolom bisa berubah saat beralih
/// lokal <-> live).
fn push_sheet_defs_main(ui: &AppWindow, st: &spreadsheet_guard::SpreadsheetState) {
    let cols = &st.columns;
    ui.set_sheet_col_headers(sheet_model(
        cols.iter().map(|c| c.header.clone()).collect(),
    ));
    ui.set_sheet_col_letters(sheet_model(
        cols.iter().map(|c| c.letter.clone()).collect(),
    ));
    ui.set_sheet_col_kinds(sheet_model(
        cols.iter().map(|c| c.kind.as_str().to_string()).collect(),
    ));
    ui.set_sheet_col_locked(sheet_model_bool(cols.iter().map(|c| c.locked).collect()));
    ui.set_sheet_col_widths(float_model(cols.iter().map(|c| c.width_px).collect()));
    ui.set_sheet_col_x_offsets(float_model(col_x_offsets(cols)));
    ui.set_sheet_col_items(str_nested_model(
        &cols.iter().map(|c| c.items.clone()).collect::<Vec<_>>(),
    ));
    ui.set_sheet_key_col(st.key_column.map(|k| k as i32).unwrap_or(-1));
    ui.set_sheet_page_start(st.page_start as i32);
    ui.set_sheet_page_size(st.page_size as i32);
    ui.set_sheet_total_rows(st.loaded.len() as i32);
    ui.set_sheet_row_num_base(st.row_num_base());
    ui.set_sheet_page_label(slint::SharedString::from(page_label(st, st.loaded.len())));
}

/// Sama untuk SpreadsheetWindow.
fn push_sheet_defs_win(w: &SpreadsheetWindow, st: &spreadsheet_guard::SpreadsheetState) {
    let cols = &st.columns;
    w.set_col_headers(sheet_model(
        cols.iter().map(|c| c.header.clone()).collect(),
    ));
    w.set_col_letters(sheet_model(
        cols.iter().map(|c| c.letter.clone()).collect(),
    ));
    w.set_col_kinds(sheet_model(
        cols.iter().map(|c| c.kind.as_str().to_string()).collect(),
    ));
    w.set_col_locked(sheet_model_bool(cols.iter().map(|c| c.locked).collect()));
    w.set_col_widths(float_model(cols.iter().map(|c| c.width_px).collect()));
    w.set_col_x_offsets(float_model(col_x_offsets(cols)));
    w.set_col_items(str_nested_model(
        &cols.iter().map(|c| c.items.clone()).collect::<Vec<_>>(),
    ));
    w.set_key_col(st.key_column.map(|k| k as i32).unwrap_or(-1));
    w.set_page_start(st.page_start as i32);
    w.set_page_size(st.page_size as i32);
    w.set_total_rows(st.loaded.len() as i32);
    w.set_row_num_base(st.row_num_base());
    w.set_page_label(slint::SharedString::from(page_label(st, st.loaded.len())));
}

/// Dorong state kalender (bulan yang ditampilkan + sel hari) ke window
/// utama. `selected_day`: hari yang disorot — di-clamp ke jumlah hari
/// bulan itu (mis. pindah dari 31 Jan ke Feb jadi 28).
fn push_cal_state_main(ui: &AppWindow, year: i32, month: u32, selected_day: u32) {
    let days = sheet_model::days_in_month(year, month) as u32;
    let sel = selected_day.clamp(1, days);
    let (ty, tm, td) = sheet_model::today_ymd();
    ui.set_sheet_cal_year(year);
    ui.set_sheet_cal_month(month as i32);
    ui.set_sheet_cal_label(slint::SharedString::from(sheet_model::month_label(year, month)));
    ui.set_sheet_cal_cells(sheet_int_model(sheet_model::month_grid(year, month)));
    ui.set_sheet_cal_today(if year == ty && month == tm { td as i32 } else { 0 });
    ui.set_sheet_cal_days_in_month(days as i32);
    ui.set_sheet_cal_today_iso(slint::SharedString::from(sheet_model::today_iso()));
    ui.set_sheet_cal_selected_day(sel as i32);
}

/// Sama untuk SpreadsheetWindow.
fn push_cal_state_win(w: &SpreadsheetWindow, year: i32, month: u32, selected_day: u32) {
    let days = sheet_model::days_in_month(year, month) as u32;
    let sel = selected_day.clamp(1, days);
    let (ty, tm, td) = sheet_model::today_ymd();
    w.set_cal_year(year);
    w.set_cal_month(month as i32);
    w.set_cal_label(slint::SharedString::from(sheet_model::month_label(year, month)));
    w.set_cal_cells(sheet_int_model(sheet_model::month_grid(year, month)));
    w.set_cal_today(if year == ty && month == tm { td as i32 } else { 0 });
    w.set_cal_days_in_month(days as i32);
    w.set_cal_today_iso(slint::SharedString::from(sheet_model::today_iso()));
    w.set_cal_selected_day(sel as i32);
}

/// Tambah baris kosong di AKHIR data penuh (bukan akhir jendela —
/// bila jendela bukan halaman terakhir, lompat dulu ke halaman
/// terakhir). Baris baru belum ada di sheet — nilai aslinya ""
/// (jangkar UI saja; `st.loaded` tidak diubah sampai Simpan, supaya
/// guard tidak menganggap sheet berubah). Dipakai tombol "+ Baris"
/// di kedua tampilan. Mengembalikan jumlah baris jendela.
fn add_sheet_row(
    st: &mut spreadsheet_guard::SpreadsheetState,
    ui: &AppWindow,
    sheet_win: &std::rc::Rc<std::cell::RefCell<Option<SpreadsheetWindow>>>,
    grid: Vec<Vec<String>>,
) -> usize {
    // Baris baru di akhir data penuh.
    let full_len = st.loaded.len().max(st.page_start + grid.len());
    let last_start = full_len.saturating_sub(1) / st.page_size * st.page_size;
    let mut display = if st.page_start != last_start {
        st.page_start = last_start;
        st.window_rows(&sheet_display_rows(st))
    } else {
        grid
    };
    display.push(vec![String::new(); st.column_count]);
    // Nilai asli per baris tampil: baris baru + baris-baris baru
    // sebelumnya yang belum tersimpan semuanya "".
    let mut orig = st.window_rows(&st.loaded);
    while orig.len() < display.len() {
        orig.push(vec![String::new(); st.column_count]);
    }
    push_window_grid_to_main(ui, st, &display, &orig);
    if let Some(w) = sheet_win.borrow().as_ref() {
        push_window_grid_to_sheet_win(w, st, &display, &orig);
    }
    display.len()
}

/// Terapkan daftar edit sel (r, c, nilai baru) ke state bersama: catat
/// draft (nilai asli = grid saat ini), persist, dorong grid baru ke
/// kedua tampilan + perbarui status draft. Dipakai fill-down dan
/// clear-cells — keduanya edit massal dari seleksi. Mengembalikan
/// jumlah sel yang benar-benar berubah.
fn apply_sheet_edits_and_refresh(
    st: &mut spreadsheet_guard::SpreadsheetState,
    db: &Option<Arc<Mutex<DatabaseService>>>,
    ui: &AppWindow,
    sheet_win: &std::rc::Rc<std::cell::RefCell<Option<SpreadsheetWindow>>>,
    grid: &[Vec<String>],
    edits: &[(usize, usize, String)],
) -> usize {
    let mut changed = 0;
    for (r, c, val) in edits {
        let orig = grid
            .get(*r)
            .and_then(|row| row.get(*c))
            .map(|s| s.as_str())
            .unwrap_or("");
        // Edit (r, c) dari jendela halaman -> baris absolut.
        if st.record_edit(*r + st.page_start, *c, orig, val) {
            changed += 1;
        }
    }
    if changed > 0 {
        persist_sheet_drafts(db, &st.drafts);
        let display = sheet_display_rows(st);
        push_grid_to_main(ui, st, &display);
        ui.set_sheet_has_draft(!st.drafts.is_empty());
        ui.set_sheet_draft_count(st.drafts.len() as i32);
        if let Some(w) = sheet_win.borrow().as_ref() {
            push_grid_to_sheet_win(w, st, &display);
            w.set_sheet_has_draft(!st.drafts.is_empty());
            w.set_sheet_draft_count(st.drafts.len() as i32);
        }
    }
    changed
}

/// Baca grid tampil (jendela halaman, nested model) dari window utama.
fn grid_from_main(ui: &AppWindow) -> Vec<Vec<String>> {
    read_nested_str_model(ui.get_sheet_grid())
}

/// Baca grid tampil (jendela halaman, nested model) dari SpreadsheetWindow.
fn grid_from_sheet_win(w: &SpreadsheetWindow) -> Vec<Vec<String>> {
    read_nested_str_model(w.get_grid())
}

/// Gabungkan grid jendela halaman kembali ke grid penuh (dipakai
/// Simpan dengan paging): baris halaman menimpa irisan yang sama di
/// grid penuh; baris baru di luar grid penuh ditambahkan di akhir
/// (dengan celah diisi baris kosong bila ada lompatan).
fn merge_page_into_full(
    full: &[Vec<String>],
    page: Vec<Vec<String>>,
    page_start: usize,
    col_count: usize,
) -> Vec<Vec<String>> {
    let mut out = full.to_vec();
    for (i, row) in page.into_iter().enumerate() {
        let idx = page_start + i;
        let mut r = row;
        r.resize(col_count, String::new());
        if idx < out.len() {
            out[idx] = r;
        } else {
            while out.len() < idx {
                out.push(vec![String::new(); col_count]);
            }
            out.push(r);
        }
    }
    out
}

/// Dorong jendela halaman (sudah diiris) + definisi kolom + paging ke
/// window utama. Seleksi dipertahankan sepanjang mungkin (ukuran =
/// jendela; baris pertama terpilih bila sebelumnya kosong).
fn push_window_grid_to_main(
    ui: &AppWindow,
    st: &spreadsheet_guard::SpreadsheetState,
    win_display: &[Vec<String>],
    win_loaded: &[Vec<String>],
) {
    ui.set_sheet_grid(str_nested_model(win_display));
    ui.set_sheet_grid_orig(str_nested_model(win_loaded));
    push_sheet_defs_main(ui, st);
    let mut sel = read_bool_model(ui.get_sheet_sel_rows());
    sel.resize(win_display.len(), false);
    if sel.iter().all(|s| !*s) && !win_display.is_empty() {
        sel[0] = true;
    }
    ui.set_sheet_sel_rows(sheet_model_bool(sel));
}

/// Sama untuk SpreadsheetWindow.
fn push_window_grid_to_sheet_win(
    w: &SpreadsheetWindow,
    st: &spreadsheet_guard::SpreadsheetState,
    win_display: &[Vec<String>],
    win_loaded: &[Vec<String>],
) {
    w.set_grid(str_nested_model(win_display));
    w.set_grid_orig(str_nested_model(win_loaded));
    push_sheet_defs_win(w, st);
    let mut sel = read_bool_model(w.get_sel_rows());
    sel.resize(win_display.len(), false);
    if sel.iter().all(|s| !*s) && !win_display.is_empty() {
        sel[0] = true;
    }
    w.set_sel_rows(sheet_model_bool(sel));
}

/// Dorong baris tampil + baris asli (penuh — diiris ke jendela halaman
/// di sini) ke window utama.
fn push_grid_to_main(
    ui: &AppWindow,
    st: &spreadsheet_guard::SpreadsheetState,
    display: &[Vec<String>],
) {
    let win_display = st.window_rows(display);
    let win_loaded = st.window_rows(&st.loaded);
    push_window_grid_to_main(ui, st, &win_display, &win_loaded);
}

/// Dorong baris tampil + baris asli (penuh) ke SpreadsheetWindow.
fn push_grid_to_sheet_win(
    w: &SpreadsheetWindow,
    st: &spreadsheet_guard::SpreadsheetState,
    display: &[Vec<String>],
) {
    let win_display = st.window_rows(display);
    let win_loaded = st.window_rows(&st.loaded);
    push_window_grid_to_sheet_win(w, st, &win_display, &win_loaded);
}

/// Baca snapshot sheet dari DB; bila belum ada, inisialisasi dari data
/// default dan simpan.
fn read_sheet_snapshot(
    db: &Option<Arc<Mutex<DatabaseService>>>,
    sheet_id: &str,
    sheet_name: &str,
) -> spreadsheet_guard::SheetSnapshot {
    let default_rows: Vec<Vec<String>> = SHEET_DEFAULT_ROWS
        .iter()
        .map(|r| r.iter().map(|s| s.to_string()).collect())
        .collect();
    let Some(db_mutex) = db.as_ref() else {
        return spreadsheet_guard::SheetSnapshot {
            sheet_id: sheet_id.to_string(),
            sheet_name: sheet_name.to_string(),
            rows: default_rows,
            headers: Vec::new(),
            key_column: None,
            first_sheet_row: 1,
        };
    };
    let Ok(guard) = db_mutex.lock() else {
        return spreadsheet_guard::SheetSnapshot {
            sheet_id: sheet_id.to_string(),
            sheet_name: sheet_name.to_string(),
            rows: default_rows,
            headers: Vec::new(),
            key_column: None,
            first_sheet_row: 1,
        };
    };
    if let Some(json) = guard.get(spreadsheet_guard::SNAPSHOT_KEY) {
        if let Ok(snap) = serde_json::from_str::<spreadsheet_guard::SheetSnapshot>(&json) {
            if !snap.rows.is_empty() {
                return snap;
            }
        }
    }
    drop(guard);
    let snap = spreadsheet_guard::SheetSnapshot {
        sheet_id: sheet_id.to_string(),
        sheet_name: sheet_name.to_string(),
        rows: default_rows,
        headers: Vec::new(),
        key_column: None,
        first_sheet_row: 1,
    };
    persist_sheet_snapshot(db, &snap);
    snap
}

fn persist_sheet_snapshot(
    db: &Option<Arc<Mutex<DatabaseService>>>,
    snap: &spreadsheet_guard::SheetSnapshot,
) {
    if let Some(db_mutex) = db.as_ref() {
        if let Ok(mut guard) = db_mutex.lock() {
            let json = serde_json::to_string(snap).unwrap_or_default();
            let _ = guard.set(spreadsheet_guard::SNAPSHOT_KEY, &json, "String");
        }
    }
}

fn persist_sheet_drafts(
    db: &Option<Arc<Mutex<DatabaseService>>>,
    drafts: &[spreadsheet_guard::DraftEntry],
) {
    if let Some(db_mutex) = db.as_ref() {
        if let Ok(mut guard) = db_mutex.lock() {
            let json = spreadsheet_guard::serialize_drafts(drafts);
            let _ = guard.set(spreadsheet_guard::DRAFT_KEY, &json, "String");
        }
    }
}

fn load_sheet_drafts(db: &Option<Arc<Mutex<DatabaseService>>>) -> Vec<spreadsheet_guard::DraftEntry> {
    if let Some(db_mutex) = db.as_ref() {
        if let Ok(guard) = db_mutex.lock() {
            if let Some(json) = guard.get(spreadsheet_guard::DRAFT_KEY) {
                return spreadsheet_guard::deserialize_drafts(&json);
            }
        }
    }
    Vec::new()
}

/// Baris tampil dari state (nilai asli + draft yang masih cocok).
fn sheet_display_rows(state: &spreadsheet_guard::SpreadsheetState) -> Vec<Vec<String>> {
    let mut display = state.loaded.clone();
    let _ = spreadsheet_guard::apply_drafts(
        &state.drafts,
        &state.sheet_id,
        &mut display,
        state.column_count,
        state.first_sheet_row,
        state.key_column,
    );
    display
}

/// Kolom angka pertama dari state (live: QTY/dll; lokal: POIN col 4)
/// — dipakai auto-sum. Mengembalikan (indeks, nama header).
fn first_number_column(
    st: &spreadsheet_guard::SpreadsheetState,
) -> (usize, String) {
    st.columns
        .iter()
        .enumerate()
        .find(|(_, c)| c.kind == sheet_model::SheetColKind::Number)
        .map(|(i, c)| (i, c.header.clone()))
        .unwrap_or((4, "POIN".to_string()))
}

/// Pindah halaman grid (delta +1/-1); dorong ulang kedua tampilan bila
/// berubah (no-op bila sudah di ujung).
fn turn_sheet_page(
    st: &mut spreadsheet_guard::SpreadsheetState,
    ui: &AppWindow,
    sheet_win: &std::rc::Rc<std::cell::RefCell<Option<SpreadsheetWindow>>>,
    delta: i32,
) {
    let total = st.loaded.len();
    if !st.turn_page(delta, total) {
        return;
    }
    let display = sheet_display_rows(st);
    push_grid_to_main(ui, st, &display);
    if let Some(w) = sheet_win.borrow().as_ref() {
        push_grid_to_sheet_win(w, st, &display);
    }
}

/// Hasil guard saat Simpan — dipakai bersama oleh handler window utama
/// dan SpreadsheetWindow.
enum SheetSaveOutcome {
    Blocked(String),
    Saved(Vec<Vec<String>>),
}

/// Jalankan guard + commit bila lolos. `current_grid` = nilai grid yang
/// tampil di window pemanggil. Mengembalikan hasil; pemanggil yang
/// mendorong nilai baru + status ke UI-nya.
fn run_sheet_save(
    state: &mut spreadsheet_guard::SpreadsheetState,
    db: &Option<Arc<Mutex<DatabaseService>>>,
    current_grid: Vec<Vec<String>>,
) -> SheetSaveOutcome {
    // Baca ulang snapshot dari DB (C#: baca ulang range sheet sebelum tulis).
    let fresh = read_sheet_snapshot(db, &state.sheet_id.clone(), &state.sheet_name.clone());
    if let Some(msg) = state.check_save(&fresh.rows) {
        return SheetSaveOutcome::Blocked(msg);
    }
    state.commit_save(current_grid.clone());
    let snap = spreadsheet_guard::SheetSnapshot {
        sheet_id: state.sheet_id.clone(),
        sheet_name: state.sheet_name.clone(),
        rows: current_grid.clone(),
        headers: state.headers.clone(),
        key_column: state.key_column,
        first_sheet_row: state.first_sheet_row,
    };
    persist_sheet_snapshot(db, &snap);
    persist_sheet_drafts(db, &state.drafts);
    SheetSaveOutcome::Saved(current_grid)
}

/// Muat ulang dari snapshot terbaru + pulihkan draft (C# LoadData +
/// RestoreDraftsAsync). Mengembalikan (baris_tampil, diterapkan, sisa).
fn run_sheet_refresh(
    state: &mut spreadsheet_guard::SpreadsheetState,
    db: &Option<Arc<Mutex<DatabaseService>>>,
) -> (Vec<Vec<String>>, usize, Vec<spreadsheet_guard::DraftEntry>) {
    // Draft sudah dipersist tiap edit (C#: PersistDraftsAsync sebelum load).
    persist_sheet_drafts(db, &state.drafts);
    let fresh = read_sheet_snapshot(db, &state.sheet_id.clone(), &state.sheet_name.clone());
    let (display, applied, remaining) = state.reload(fresh.rows);
    persist_sheet_drafts(db, &state.drafts);
    (display, applied, remaining)
}

/// Pesan status setelah Muat Ulang (C# RestoreDraftsAsync).
fn sheet_restore_status(applied: usize, remaining: &[spreadsheet_guard::DraftEntry]) -> String {
    if applied > 0 {
        let leftover = if !remaining.is_empty() {
            format!(
                " {} draft tidak bisa diterapkan karena data sheet sudah berubah.",
                remaining.len()
            )
        } else {
            String::new()
        };
        format!(
            "{} perubahan draft dipulihkan, belum di-push ke sheet.{}",
            applied, leftover
        )
    } else {
        "Data dimuat ulang dari sheet.".to_string()
    }
}

// ================= Google Sheets LIVE (28 Nov 2026 — jantung kerjaan) =================
// Data spreadsheet + POINTS harus live dari Sheets API (seperti C#
// SpreadsheetViewModel / PointLeaderboardViewModel), bukan snapshot
// lokal. Alur: fetch di thread latar (UI tidak beku — splash tidak
// boleh tertahan) -> hasil dikirim lewat channel mpsc -> timer inbox
// (250 ms, jalan di thread UI) menerapkannya ke state. State adalah
// Rc<RefCell<..>> (tidak Send) jadi TIDAK BISA disentuh dari thread
// fetch — semua mutasi state terjadi di tick timer.

/// Konfigurasi Google Sheets dari DB — dibaca SEGAR tiap sinkronisasi
/// supaya perubahan di Settings langsung berlaku tanpa restart.
struct SheetsConfig {
    sheet_id: String,
    /// Nama tab spreadsheet (Spreadsheet.SheetName).
    sheet_name: String,
    /// Range tab (Spreadsheet.Range, default A1:Z).
    range: String,
    creds_path: String,
    /// Tab poin (Google.SheetName, default EDITOR HARIAN).
    points_sheet: String,
    /// Kolom poin (Google.SheetColumn, default J).
    points_col: String,
    /// Baris poin (Google.SheetRow, default 14).
    points_row: String,
    /// Override base URL API (Google.ApiBase) — default Google asli;
    /// dipakai mock server lokal saat verifikasi (pola Trello.BaseUrl).
    api_base: String,
    /// Override URL token (Google.TokenUrl).
    token_url: String,
}

impl SheetsConfig {
    fn from_db(db: &Option<Arc<Mutex<DatabaseService>>>) -> Self {
        let mut cfg = SheetsConfig {
            sheet_id: String::new(),
            sheet_name: "ALL DATA REGULER".to_string(),
            range: "A1:Z".to_string(),
            creds_path: String::new(),
            points_sheet: "EDITOR HARIAN".to_string(),
            points_col: "J".to_string(),
            points_row: "14".to_string(),
            api_base: sheets_api::DEFAULT_API_BASE.to_string(),
            token_url: sheets_api::DEFAULT_TOKEN_URL.to_string(),
        };
        if let Some(db_mutex) = db.as_ref() {
            if let Ok(g) = db_mutex.lock() {
                let get = |k: &str| g.get(k).filter(|s| !s.is_empty());
                if let Some(v) = get("Google.SheetId") {
                    cfg.sheet_id = v;
                }
                if let Some(v) = get("Spreadsheet.SheetName") {
                    cfg.sheet_name = v;
                }
                if let Some(v) = get("Spreadsheet.Range") {
                    cfg.range = v;
                }
                if let Some(v) = get("Google.CredsPath") {
                    cfg.creds_path = v;
                }
                if let Some(v) = get("Google.SheetName") {
                    cfg.points_sheet = v;
                }
                if let Some(v) = get("Google.SheetColumn") {
                    cfg.points_col = v;
                }
                if let Some(v) = get("Google.SheetRow") {
                    cfg.points_row = v;
                }
                if let Some(v) = get("Google.ApiBase") {
                    cfg.api_base = v;
                }
                if let Some(v) = get("Google.TokenUrl") {
                    cfg.token_url = v;
                }
            }
        }
        cfg
    }

    /// Lengkap untuk fetch live? (ID + file kredensial ada; "LOCAL"
    /// = model lokal tanpa sheet.)
    fn is_live_ready(&self) -> bool {
        !self.sheet_id.is_empty()
            && self.sheet_id != "LOCAL"
            && !self.creds_path.is_empty()
    }

    fn values_range(&self) -> String {
        format!("{}!{}", self.sheet_name, self.range)
    }

    fn points_range(&self) -> String {
        format!("{}!{}{}", self.points_sheet, self.points_col, self.points_row)
    }

    /// Nomor baris sheet (1-based) awal range (A1:Z -> 1, A3:Z -> 3).
    /// Dipakai menghitung nomor baris sheet absolut dari header_row
    /// (indeks di dalam values yang diambil).
    fn range_start_row(&self) -> i32 {
        range_start_row(&self.range)
    }
}

/// Nomor baris awal sebuah range A1 ("A1:Z" -> 1, "A3:Z" -> 3,
/// "J14" -> 14; tanpa angka -> 1).
fn range_start_row(range: &str) -> i32 {
    let after_bang = range.split('!').nth(1).unwrap_or(range);
    let digits: String = after_bang
        .chars()
        .skip_while(|c| !c.is_ascii_digit())
        .take_while(|c| c.is_ascii_digit())
        .collect();
    digits.parse::<i32>().unwrap_or(1).max(1)
}

/// Lebar kolom tersimpan (C# Configs.Spreadsheet.ColumnWidths =
/// JSON Dictionary<string,double> {"0":177,"1":103.2,...}).
fn read_column_widths(
    db: &Option<Arc<Mutex<DatabaseService>>>,
) -> std::collections::HashMap<usize, f32> {
    let mut out = std::collections::HashMap::new();
    if let Some(db_mutex) = db.as_ref() {
        if let Ok(g) = db_mutex.lock() {
            if let Some(raw) = g.get("Configs.Spreadsheet.ColumnWidths") {
                // C# kadang menyimpan string JSON yang di-escape
                // (string di dalam string) — kupas satu lapis bila perlu.
                let mut s = raw.trim().to_string();
                if s.starts_with('"') && s.ends_with('"') {
                    if let Ok(inner) = serde_json::from_str::<String>(&s) {
                        s = inner;
                    }
                }
                if let Ok(map) =
                    serde_json::from_str::<std::collections::HashMap<String, f64>>(&s)
                {
                    for (k, v) in map {
                        if let Ok(i) = k.parse::<usize>() {
                            out.insert(i, v as f32);
                        }
                    }
                }
            }
        }
    }
    out
}

/// Hasil fetch live: sheet (header + baris data + kolom dinamis) dan
/// nilai POINTS (satu sel EDITOR HARIAN!J14; None = gagal dibaca).
struct LiveFetch {
    live: sheets_api::LiveSheet,
    points: Option<String>,
    /// Nomor baris sheet (1-based) baris data pertama.
    first_sheet_row: i32,
}

/// Fetch sheet + POINTS dari Sheets API (jalan di thread latar).
/// Mengembalikan Err bila kredensial/ID tidak lengkap atau API gagal.
fn fetch_live_sheets(cfg: &SheetsConfig) -> Result<LiveFetch, String> {
    // File kredensial hilang = penyebab POINTS 0 yang paling sering
    // (28 Nov 2026: Google.CredsPath menunjuk file yang sudah tidak
    // ada di PC) — sebutkan jalurnya + tempat memperbaikinya, jangan
    // hanya "gagal membaca" (dulu POINTS diam-diam 0).
    if !std::path::Path::new(&cfg.creds_path).is_file() {
        return Err(format!(
            "File kredensial Google tidak ditemukan: {} — atur ulang di Settings > Account (Google Integration)",
            cfg.creds_path
        ));
    }
    let creds = sheets_api::ServiceAccount::from_file(&cfg.creds_path)?;
    let mut client =
        sheets_api::SheetsClient::new(creds).with_bases(&cfg.api_base, &cfg.token_url);
    let values = client.get_values(&cfg.sheet_id, &cfg.values_range())?;
    let widths = std::collections::HashMap::new();
    let live = sheets_api::parse_live_sheet(values, &widths);
    if live.headers.is_empty() {
        return Err(
            "Sheet tidak mengembalikan header — periksa nama tab / range di Settings (Google Integration)"
                .to_string(),
        );
    }
    let points = client.get_cell(&cfg.sheet_id, &cfg.points_range()).ok();
    Ok(LiveFetch {
        first_sheet_row: cfg.range_start_row() + live.header_row as i32 + 1,
        live,
        points,
    })
}

/// Terapkan hasil fetch live ke state: kolom dinamis + kunci + jangkar
/// dibangun ulang, draft dipulihkan berdasarkan kunci (ANTI-MENCLOK),
/// snapshot lokal diperbarui ke data live terakhir (dipakai saat
/// offline). Mengembalikan (baris_tampil, diterapkan, sisa).
fn apply_live_to_state(
    st: &mut spreadsheet_guard::SpreadsheetState,
    db: &Option<Arc<Mutex<DatabaseService>>>,
    fetch: &LiveFetch,
) -> (Vec<Vec<String>>, usize, Vec<spreadsheet_guard::DraftEntry>) {
    let widths = read_column_widths(db);
    let widths_vec: Vec<f32> = fetch
        .live
        .columns
        .iter()
        .enumerate()
        .map(|(i, c)| widths.get(&i).copied().unwrap_or(c.width_px))
        .collect();
    let cols = sheets_api::to_dyn_columns(&fetch.live, Some(&widths_vec));
    st.set_live_columns(
        cols,
        fetch.live.key_col,
        fetch.live.headers.clone(),
        fetch.first_sheet_row,
    );
    let (display, applied, remaining) = st.reload(fetch.live.rows.clone());
    persist_sheet_snapshot(
        db,
        &spreadsheet_guard::SheetSnapshot {
            sheet_id: st.sheet_id.clone(),
            sheet_name: st.sheet_name.clone(),
            rows: fetch.live.rows.clone(),
            headers: fetch.live.headers.clone(),
            key_column: fetch.live.key_col,
            first_sheet_row: fetch.first_sheet_row,
        },
    );
    persist_sheet_drafts(db, &st.drafts);
    (display, applied, remaining)
}

/// Status jujur saat offline (dipakai startup + refresh gagal +
/// SpreadsheetWindow dibuka tanpa koneksi): jumlah baris lokal
/// ditampilkan APA ADANYA bersama keterangan belum terhubung —
//  status lama ("Belum terhubung ke Google Sheets" berdampingan
/// dengan 6 baris tanpa penjelasan) adalah bug tampilan.
fn offline_sheet_status(st: &spreadsheet_guard::SpreadsheetState) -> String {
    format!(
        "Data lokal ({} baris) · Belum terhubung ke Google Sheets",
        st.loaded.len()
    )
}

/// Status setelah fetch live berhasil (dipakai juga sebagai status
/// SpreadsheetWindow saat dibuka dalam mode live).
fn live_sheet_status(
    st: &spreadsheet_guard::SpreadsheetState,
    applied: usize,
    remaining: &[spreadsheet_guard::DraftEntry],
) -> String {
    let base = format!(
        "✓ Terhubung ke Google Sheets — {} baris · {} kolom ({})",
        st.loaded.len(),
        st.column_count,
        st.sheet_name
    );
    if applied > 0 {
        let leftover = if !remaining.is_empty() {
            format!(
                " {} draft tidak bisa diterapkan karena data sheet sudah berubah.",
                remaining.len()
            )
        } else {
            String::new()
        };
        format!(
            "{}. {} perubahan draft dipulihkan, belum di-push ke sheet.{}",
            base, applied, leftover
        )
    } else {
        base
    }
}

/// Cari indeks baris berdasarkan kunci tetap (NO FAKTUR) — ANTI-MENCLOK:
/// posisi baris tidak pernah dipakai untuk mengenali order.
fn find_row_by_key(
    rows: &[Vec<String>],
    key_col: Option<usize>,
    key: &str,
) -> Option<usize> {
    let k = key_col?;
    if key.is_empty() {
        return None;
    }
    rows.iter()
        .position(|r| r.get(k).map(|v| v.as_str()) == Some(key))
}

/// Rencana tulis live: update sel (range A1 -> nilai) + baris baru
/// (append). `pushed_drafts` = snapshot draft saat rencana dibuat —
/// dipakai mendeteksi draft yang masuk SELAMA save flight.
#[derive(Debug)]
struct LiveSavePlan {
    updates: Vec<(String, String)>,
    appends: Vec<Vec<String>>,
    draft_snapshot: Vec<spreadsheet_guard::DraftEntry>,
}

/// Hitung rencana tulis dari draft + grid penuh (jalan di thread UI,
/// setelah fresh fetch tiba). Err = simpan DIBLOKIR (pesan menyebut
/// NO FAKTUR-nya + minta Muat Ulang dulu).
fn compute_live_save(
    st: &spreadsheet_guard::SpreadsheetState,
    live: &sheets_api::LiveSheet,
    merged: &[Vec<String>],
    range_start_row: i32,
) -> Result<LiveSavePlan, String> {
    let first_row = range_start_row + live.header_row as i32 + 1;
    let mut updates: Vec<(String, String)> = Vec::new();
    // Draft berkunci -> update sel di baris yang KUNCINYA sama (bukan
    // nomor baris — sisipan di atas tidak menggeser).
    for d in &st.drafts {
        if d.row_key.is_empty() {
            continue; // baris baru — ditangani append di bawah
        }
        let Some(idx) = find_row_by_key(&live.rows, live.key_col, &d.row_key) else {
            return Err(format!(
                "NO FAKTUR {} tidak ditemukan lagi di sheet — barisnya mungkin dihapus dari luar. Muat Ulang dulu, lalu simpan kembali.",
                d.row_key
            ));
        };
        let Some(col) = live.columns.get(d.column_index as usize) else {
            continue;
        };
        let range = format!(
            "{}!{}{}",
            st.sheet_name,
            col.letter,
            first_row + idx as i32
        );
        updates.push((range, d.value.clone()));
    }
    // Baris baru = baris di grid yang kunci (NO FAKTUR)-nya masih
    // kosong. Baris baru TANPA NO FAKTUR memblokir simpan — tanpa
    // kunci, edit berikutnya tidak bisa dilacak (dan C# pun
    // mengharuskan NO FAKTUR terisi sebelum order dikenal).
    let mut appends: Vec<Vec<String>> = Vec::new();
    if let Some(kc) = live.key_col {
        for row in merged {
            let key = row.get(kc).map(|v| v.trim()).unwrap_or("");
            if key.is_empty() {
                // Baris yang seluruhnya kosong bukan order — lewati
                // (baris kosong di ekor grid).
                if row.iter().all(|c| c.trim().is_empty()) {
                    continue;
                }
                return Err(
                    "Ada baris baru tanpa NO FAKTUR — isi dulu NO FAKTUR baris baru sebelum menyimpan."
                        .to_string(),
                );
            }
        }
        // Baris baru yang kuncinya SUDAH terisi tapi belum ada di sheet
        // (belum pernah di-append) -> append. Baris yang kuncinya sudah
        // ada di live.rows bukan baris baru.
        for row in merged {
            let key = row.get(kc).map(|v| v.trim()).unwrap_or("");
            if key.is_empty() {
                continue;
            }
            if find_row_by_key(&live.rows, live.key_col, key).is_none() {
                appends.push(row.clone());
            }
        }
    }
    Ok(LiveSavePlan {
        updates,
        appends,
        draft_snapshot: st.drafts.clone(),
    })
}

/// Jalankan tulis live (jalan di thread latar): batchUpdate untuk sel
/// draft + append untuk baris baru.
fn push_live_updates(
    cfg: &SheetsConfig,
    plan: &LiveSavePlan,
) -> Result<(), String> {
    let creds = sheets_api::ServiceAccount::from_file(&cfg.creds_path)?;
    let mut client =
        sheets_api::SheetsClient::new(creds).with_bases(&cfg.api_base, &cfg.token_url);
    client.update_cells(&cfg.sheet_id, &plan.updates)?;
    for row in &plan.appends {
        client.append_row(&cfg.sheet_id, &cfg.values_range(), row)?;
    }
    Ok(())
}

/// Pesan yang dikirim thread fetch/tulis ke inbox timer (thread UI).
enum SheetsInboxMsg {
    /// Fetch startup/refresh berhasil.
    SyncLive(LiveFetch),
    /// Fetch startup/refresh gagal (state tidak disentuh).
    SyncFailed(String),
    /// Konfigurasi belum lengkap — mode lokal, status jujur.
    SyncOffline,
    /// Fresh fetch untuk Simpan berhasil (grid penuh ikut serta).
    SaveFresh {
        live: sheets_api::LiveSheet,
        range_start_row: i32,
        merged: Vec<Vec<String>>,
    },
    /// Fresh fetch untuk Simpan gagal.
    SaveFreshFailed(String),
    /// batchUpdate + append selesai.
    SavePushed,
    /// batchUpdate / append gagal (draft dipertahankan).
    SavePushFailed(String),
}

/// Konteks simpan live yang menunggu giliran kedua (setelah push
/// selesai): grid penuh saat Simpan diklik + snapshot draft saat
/// rencana dibuat (untuk mendeteksi draft yang masuk selama flight).
struct PendingLiveSave {
    merged: Vec<Vec<String>>,
    draft_snapshot: Vec<spreadsheet_guard::DraftEntry>,
}

/// Minta fetch live (startup / Muat Ulang) di thread latar.
fn request_live_fetch(
    db: Option<Arc<Mutex<DatabaseService>>>,
    tx: mpsc::Sender<SheetsInboxMsg>,
) {
    std::thread::spawn(move || {
        let cfg = SheetsConfig::from_db(&db);
        if !cfg.is_live_ready() {
            let _ = tx.send(SheetsInboxMsg::SyncOffline);
            return;
        }
        match fetch_live_sheets(&cfg) {
            Ok(fetch) => {
                let _ = tx.send(SheetsInboxMsg::SyncLive(fetch));
            }
            Err(e) => {
                let _ = tx.send(SheetsInboxMsg::SyncFailed(e));
            }
        }
    });
}

/// Minta fresh fetch untuk Simpan di thread latar (ANTI-MENCLOK:
/// selalu baca live terbaru SEBELUM tulis).
fn request_live_save_fetch(
    db: Option<Arc<Mutex<DatabaseService>>>,
    tx: mpsc::Sender<SheetsInboxMsg>,
    merged: Vec<Vec<String>>,
) {
    std::thread::spawn(move || {
        let cfg = SheetsConfig::from_db(&db);
        if !cfg.is_live_ready() {
            let _ = tx.send(SheetsInboxMsg::SaveFreshFailed(
                "Belum terhubung ke Google Sheets.".to_string(),
            ));
            return;
        }
        match fetch_live_sheets(&cfg) {
            Ok(fetch) => {
                let _ = tx.send(SheetsInboxMsg::SaveFresh {
                    live: fetch.live,
                    range_start_row: cfg.range_start_row(),
                    merged,
                });
            }
            Err(e) => {
                let _ = tx.send(SheetsInboxMsg::SaveFreshFailed(e));
            }
        }
    });
}

/// Minta push tulis live (batchUpdate + append) di thread latar.
fn request_live_push(
    db: Option<Arc<Mutex<DatabaseService>>>,
    tx: mpsc::Sender<SheetsInboxMsg>,
    plan: LiveSavePlan,
) {
    std::thread::spawn(move || {
        let cfg = SheetsConfig::from_db(&db);
        match push_live_updates(&cfg, &plan) {
            Ok(()) => {
                let _ = tx.send(SheetsInboxMsg::SavePushed);
            }
            Err(e) => {
                let _ = tx.send(SheetsInboxMsg::SavePushFailed(e));
            }
        }
    });
}

/// Set status text sheet di window utama + SpreadsheetWindow (bila terbuka).
fn set_sheet_status_both(
    ui: &AppWindow,
    sheet_win: &std::rc::Rc<std::cell::RefCell<Option<SpreadsheetWindow>>>,
    msg: &str,
) {
    ui.set_sheet_status_text(slint::SharedString::from(msg));
    if let Some(w) = sheet_win.borrow().as_ref() {
        w.set_sheet_status_text(slint::SharedString::from(msg));
    }
}

/// Sama untuk guard result (pesan blokir simpan).
fn set_sheet_guard_both(
    ui: &AppWindow,
    sheet_win: &std::rc::Rc<std::cell::RefCell<Option<SpreadsheetWindow>>>,
    msg: &str,
) {
    ui.set_sheet_guard_result(slint::SharedString::from(msg));
    if let Some(w) = sheet_win.borrow().as_ref() {
        w.set_sheet_guard_result(slint::SharedString::from(msg));
    }
}

/// Dorong grid + status draft ke kedua tampilan sheet.
fn push_sheet_grids_both(
    ui: &AppWindow,
    sheet_win: &std::rc::Rc<std::cell::RefCell<Option<SpreadsheetWindow>>>,
    st: &spreadsheet_guard::SpreadsheetState,
    display: &[Vec<String>],
) {
    push_grid_to_main(ui, st, display);
    ui.set_sheet_has_draft(!st.drafts.is_empty());
    ui.set_sheet_draft_count(st.drafts.len() as i32);
    if let Some(w) = sheet_win.borrow().as_ref() {
        push_grid_to_sheet_win(w, st, display);
        w.set_sheet_has_draft(!st.drafts.is_empty());
        w.set_sheet_draft_count(st.drafts.len() as i32);
    }
}

/// Terapkan nilai POINTS live ke widget + cache DB (C# LoadData:
/// satu sel {Google.SheetName}!{Col}{Row}). Kosong = biarkan cache lama.
fn apply_live_points(
    ui: &AppWindow,
    db: &Option<Arc<Mutex<DatabaseService>>>,
    points: Option<String>,
) {
    let Some(p) = points.filter(|v| !v.trim().is_empty()) else {
        return;
    };
    ui.set_stat_points(slint::SharedString::from(p.as_str()));
    if let Some(db_mutex) = db.as_ref() {
        if let Ok(mut g) = db_mutex.lock() {
            let _ = g.set("Stat.Points", &p, "String");
            let _ = g.set("Cache.GSheet.Points", &p, "String");
        }
    }
}

/// Buat window radial OS + daftarkan semua handler-nya (tutup,
/// eksekusi slot, toast, buka toolbox, pindah halaman, submenu).
/// Dipakai dua kali: SEKALI saat startup (eager — window dibuat
/// tersembunyi supaya `show()` saat hotkey ditekan langsung bekerja
/// pada native window yang sudah ada, tanpa menunggu pembuatan
/// tertunda di `about_to_wait` berikutnya — jeda itulah yang memberi
/// roda C# kesempatan tampil duluan dan menutupi roda port), dan
/// sebagai fallback lazy di `on_open_radial_at_cursor` bila eager
/// gagal. Mengembalikan None bila `RadialMenuWindow::new()` gagal
/// (pemanggil mencatatnya lewat `radial_debug_log`).
/// Parse nama eksekusi tab DOC "send-logo - Tab N" / "send-text - Tab N"
/// (dibangun `on_open_submenu`: `format!("{} - Tab {}", id, t + 1)`).
/// Kembalikan (id slot induk, nomor tab 1-based).
fn parse_doc_send_name(name: &str) -> Option<(String, usize)> {
    let (action, rest) = name.split_once(" - Tab ")?;
    let tab_no: usize = rest.trim().parse().ok()?;
    if tab_no == 0 || action.trim().is_empty() {
        return None;
    }
    Some((action.trim().to_string(), tab_no))
}

/// Jalankan satu file .jsx radial di Photoshop — paritas C#
/// `RadialMenuViewModel.ExecuteScript`:
/// 1. resolve + cek file ada (toast "file tidak ditemukan" bila tidak);
/// 2. tulis context JSON (best-effort, paritas C# — pembaca script
///    memakai file terbaru; gagal tulis tidak membatalkan eksekusi);
/// 3. baca path Photoshop (`Paths.Photoshop`, fallback C#
///    `Configs.Master.PhotoshopPath`); kosong / bukan file → toast
///    jujur minta atur di Settings → Paths (paritas C#: log ERROR +
///    batal);
/// 4. `photoshop.exe -r "<jsx>"` (paritas C#
///    `WindowsPlatformService.RunJsxInPhotoshop`); gagal spawn → toast
///    error; sukses → toast "[Photoshop] Menjalankan: {label}".
fn execute_radial_jsx(
    ui: &AppWindow,
    db: &Option<Arc<Mutex<DatabaseService>>>,
    jsx_rel: &str,
    label: &str,
) {
    let dir = batch_scripts_dir(db);
    let p = radial_slots::resolve_jsx_path(&dir, jsx_rel);
    if !p.is_file() {
        ui.set_toast(slint::SharedString::from(format!(
            "file tidak ditemukan: {}",
            jsx_rel
        )));
        return;
    }
    if !jsx_rel.to_lowercase().ends_with(".jsx") {
        ui.set_toast(slint::SharedString::from(format!(
            "{} bukan file .jsx — tidak bisa dijalankan dari radial.",
            label
        )));
        return;
    }
    let _ = crate::executor::ScriptExecutor::write_radial_context_json();
    let ps_path = batch_db_get(db, "Paths.Photoshop", "Configs.Master.PhotoshopPath");
    if ps_path.trim().is_empty() || !std::path::Path::new(ps_path.trim()).is_file() {
        ui.set_toast(slint::SharedString::from(
            "Photoshop belum diatur — atur executable Photoshop di Settings → Paths.",
        ));
        return;
    }
    match crate::executor::ScriptExecutor::run_jsx_in_photoshop(ps_path.trim(), &p) {
        Ok(()) => {
            ui.set_toast(slint::SharedString::from(format!(
                "[Photoshop] Menjalankan: {}",
                label
            )));
        }
        Err(e) => {
            ui.set_toast(slint::SharedString::from(format!(
                "Gagal menjalankan di Photoshop: {}",
                e
            )));
        }
    }
}

fn create_radial_window(
    radial_vis: &std::rc::Rc<std::cell::Cell<bool>>,
    ui_weak: &slint::Weak<AppWindow>,
    db_open: &Option<std::sync::Arc<std::sync::Mutex<DatabaseService>>>,
    radial_page_open: &std::rc::Rc<std::cell::Cell<i32>>,
    toolbox_cell: &std::rc::Rc<std::cell::RefCell<Option<ToolboxWindow>>>,
    toolbox_visible_radial: &std::rc::Rc<std::cell::Cell<bool>>,
    toolbox_state: &std::rc::Rc<std::cell::RefCell<ToolboxState>>,
    doc_mgr: &std::sync::Arc<std::sync::Mutex<DocManager>>,
) -> Option<RadialMenuWindow> {
    let w = RadialMenuWindow::new().ok()?;
    let w_weak = w.as_weak();
    let vis_close = radial_vis.clone();
    let ui_weak_close = ui_weak.clone();
    w.on_close_window(move || {
        radial_debug_log("close-window (back/klik-kanan/backdrop) — hide");
        // back() dari roda (klik-kanan / tengah / backdrop):
        // tutup saja, JANGAN release-execute.
        vis_close.set(false);
        if let Some(w) = w_weak.upgrade() {
            let _ = w.hide();
        }
        if let Some(ui) = ui_weak_close.upgrade() {
            ui.set_radial_open(false);
        }
    });
    // Eksekusi slot — PARITAS C# (RadialMenuViewModel.ExecuteScript):
    // dulu handler ini HANYA toast "[Photoshop] Menjalankan: …" tanpa
    // pernah menjalankan apa pun (PR #10: abeng pilih item Photoshop,
    // tidak ada respon). Kini: tulis context JSON → jalankan
    // `photoshop.exe -r "<jsx>"` (WindowsPlatformService.RunJsxInPhotoshop).
    let ui_weak_exec = ui_weak.clone();
    let db_exec = db_open.clone();
    let doc_exec = doc_mgr.clone();
    w.on_execute_script(move |name| {
        let Some(ui) = ui_weak_exec.upgrade() else {
            return;
        };
        let slots = radial_slots::load_slots(&db_exec);
        // 1. ID slot roda.
        if let Some(slot) = slots.iter().find(|s| s.id.as_str() == name.as_str()) {
            if slot.jsx.trim().is_empty() {
                // Induk grup / nav tidak dieksekusi (grup hanya membuka
                // cincin luar, nav pindah halaman) — diam saja.
                if slot.kind == "grup" || slot.kind == "nav" {
                    return;
                }
                ui.set_toast(slint::SharedString::from(format!(
                    "{} belum terikat file JSX — atur di Settings → Radial Menu.",
                    slot.label
                )));
                return;
            }
            execute_radial_jsx(&ui, &db_exec, &slot.jsx, &slot.label);
            return;
        }
        // 2. Tab DOC "send-logo - Tab N" / "send-text - Tab N": siapkan
        // doc_info.json tab itu dulu (paritas C# PrepareDocSend), lalu
        // jalankan JSX slot induknya. Gagal menyiapkan DOC = jalan
        // dengan doc_info.json saat ini (fallback C# ExecuteItem).
        if let Some((action, tab_no)) = parse_doc_send_name(name.as_str()) {
            if let Ok(mgr) = doc_exec.lock() {
                let _ = mgr.write_doc_info_json(tab_no.saturating_sub(1));
            }
            match slots.iter().find(|s| s.id == action) {
                Some(slot) if !slot.jsx.trim().is_empty() => {
                    execute_radial_jsx(
                        &ui,
                        &db_exec,
                        &slot.jsx,
                        &format!("{} (DOC Tab {})", slot.label, tab_no),
                    );
                }
                _ => {
                    ui.set_toast(slint::SharedString::from(format!(
                        "Slot {action} belum terikat file JSX — atur di Settings → Radial Menu."
                    )));
                }
            }
            return;
        }
        // 3. Path JSX (petal anggota grup).
        if name.ends_with(".jsx") || name.contains('/') || name.contains('\\') {
            let label = radial_slots::member_display_label(&name);
            execute_radial_jsx(&ui, &db_exec, &name, &label);
            return;
        }
        // 4. Nama lain — tidak ada aksi yang terikat.
        ui.set_toast(slint::SharedString::from(format!(
            "{name} tidak terikat aksi apa pun."
        )));
    });
    let ui_weak_toast = ui_weak.clone();
    w.on_toast(move |msg| {
        if let Some(ui) = ui_weak_toast.upgrade() {
            ui.set_toast(msg);
        }
    });
    let radial_weak_tb = w.as_weak();
    let vis_tb = radial_vis.clone();
    let ui_weak_tb = ui_weak.clone();
    let tb_cell_inner = toolbox_cell.clone();
    let tb_vis_inner = toolbox_visible_radial.clone();
    let tb_state_inner = toolbox_state.clone();
    w.on_open_toolbox(move |tab| {
        // Radial ditutup (tanpa eksekusi), Toolbox dibuka.
        vis_tb.set(false);
        if let Some(rw) = radial_weak_tb.upgrade() {
            let _ = rw.hide();
        }
        if let Some(ui) = ui_weak_tb.upgrade() {
            ui.set_radial_open(false);
        }
        open_toolbox_window(&tb_cell_inner, &tb_vis_inner, &ui_weak_tb, &tb_state_inner, tab.to_string());
    });
    // Pindah halaman (More/Back): dorong ulang slot +
    // geometri ring halaman baru.
    let w_weak_page = w.as_weak();
    let radial_page_cb = radial_page_open.clone();
    let ui_weak_page = ui_weak.clone();
    let db_page = db_open.clone();
    w.on_page_changed(move |page| {
        radial_page_cb.set(page);
        let Some(w) = w_weak_page.upgrade() else {
            return;
        };
        let Some(ui) = ui_weak_page.upgrade() else {
            return;
        };
        let slots = radial_slots::load_slots(&db_page);
        push_radial_page(
            &w,
            &slots,
            page.clamp(0, 1) as u8,
            &valid_radial_style(&ui.get_app_radial_style()),
        );
    });
    // Submenu dibuka (dwell / klik): dorong item luar
    // (anggota grup / tab DOC) + posisi petal.
    let w_weak_sub = w.as_weak();
    let radial_page_sub = radial_page_open.clone();
    let ui_weak_sub = ui_weak.clone();
    let db_sub = db_open.clone();
    w.on_open_submenu(move |id| {
        // Log hover (BMACHINE_DEBUG_RADIAL=1): membuktikan
        // update-pointer jalan — di PC, baris ini yang membedakan
        // "hover state ter-update" dari "release mengeksekusi".
        radial_debug_log(&format!("open-submenu (hover): {id}"));
        let Some(w) = w_weak_sub.upgrade() else {
            return;
        };
        let slots = radial_slots::load_slots(&db_sub);
        let page = radial_page_sub.get().clamp(0, 1) as u8;
        let vis = radial_slots::visible_page_slots(&slots, page);
        // Sudut tampil slot induk = sektornya di roda.
        let parent_angle = vis
            .iter()
            .position(|s| s.id.as_str() == id.as_str())
            .map(|i| i as f64 * 360.0 / vis.len().max(1) as f64)
            .unwrap_or(0.0);
        let mut labels: Vec<String> = vec![];
        let mut icons: Vec<String> = vec![];
        let mut scripts: Vec<String> = vec![];
        if let Some(slot) = slots.iter().find(|s| s.id.as_str() == id.as_str()) {
            if slot.kind == "grup" {
                if slot.members.is_empty() {
                    if let Some(ui) = ui_weak_sub.upgrade() {
                        ui.set_toast(slint::SharedString::from(format!(
                            "Grup {} kosong — tambah anggota di Settings → Radial Menu",
                            slot.label
                        )));
                    }
                }
                for m in &slot.members {
                    labels.push(radial_slots::member_display_label(m));
                    icons.push(radial_slots::member_icon(m).to_string());
                    scripts.push(m.clone());
                }
            } else if slot.kind == "submenu" {
                let tabs = w.get_doc_tab_count().max(1);
                for t in 0..tabs {
                    labels.push(format!("DOC Tab {}", t + 1));
                    icons.push("file-text".to_string());
                    scripts.push(format!("{} - Tab {}", id, t + 1));
                }
            }
        }
        let g = radial_geom::outer_submenu_geometry(parent_angle, labels.len());
        w.set_outer_labels(shared_str_model(labels));
        w.set_outer_icons(shared_str_model(icons));
        w.set_outer_scripts(shared_str_model(scripts));
        w.set_outer_wedge_cmds(shared_str_model(g.wedge_cmds));
        w.set_outer_text_x(length_model(
            g.text_x.into_iter().map(|v| v as f32).collect(),
        ));
        w.set_outer_text_y(length_model(
            g.text_y.into_iter().map(|v| v as f32).collect(),
        ));
        w.set_outer_text_rot(float_model(
            g.text_rot.into_iter().map(|v| v as f32).collect(),
        ));
        w.set_outer_parent_angle(parent_angle as f32);
    });
    Some(w)
}

/// State Toolbox (launcher + 3 modul) — dipegang main, dibagikan ke
/// callback ToolboxWindow lewat Rc<RefCell>. Pekerjaan berat jalan di
/// thread worker dan melapor lewat channel; `toolbox-tick` (Timer Slint
/// 200ms) menguras channel dan mendorong properti window.
struct ToolboxState {
    tx: std::sync::mpsc::Sender<toolbox::ToolboxMsg>,
    rx: std::sync::mpsc::Receiver<toolbox::ToolboxMsg>,
    // MantraNama simple
    nama_items: Vec<toolbox::NamaItem>,
    nama_settings: toolbox::NamaSettings,
    nama_find: String,
    nama_replace: String,
    nama_filter: String,
    nama_running: bool,
    // MantraNama advanced
    adv_refs: Vec<toolbox::AdvFile>,
    adv_tgts: Vec<toolbox::AdvFile>,
    adv_pairs: Vec<toolbox::AdvPair>,
    adv_ref_folder: String,
    adv_target_folder: String,
    adv_filter_index: i32,
    adv_include_sub: bool,
    adv_group_folder: bool,
    adv_sort_index: i32,
    adv_running: bool,
    adv_undo: Vec<(PathBuf, PathBuf)>,
    adv_undo_label: String,
    // MantraGanda
    ganda_config: toolbox::GandaConfig,
    ganda_cancel: toolbox::CancelFlag,
    ganda_running: bool,
    ganda_step: usize,
    ganda_max: usize,
    // PsdBucin
    bucin_master: String,
    bucin_photo: String,
    bucin_prepared: Option<toolbox::BucinPrepared>,
    bucin_buttons: Vec<toolbox::ManualButton>,
    bucin_viewer_index: usize,
    bucin_viewer_busy: bool,
    bucin_running: bool,
    bucin_step: usize,
    bucin_max: usize,
}

impl ToolboxState {
    fn new() -> Self {
        let (tx, rx) = std::sync::mpsc::channel();
        Self {
            tx,
            rx,
            nama_items: Vec::new(),
            nama_settings: toolbox::load_nama_settings(),
            nama_find: String::new(),
            nama_replace: String::new(),
            nama_filter: String::new(),
            nama_running: false,
            adv_refs: Vec::new(),
            adv_tgts: Vec::new(),
            adv_pairs: Vec::new(),
            adv_ref_folder: String::new(),
            adv_target_folder: String::new(),
            adv_filter_index: 0,
            adv_include_sub: false,
            adv_group_folder: false,
            adv_sort_index: 0,
            adv_running: false,
            adv_undo: Vec::new(),
            adv_undo_label: String::new(),
            ganda_config: toolbox::GandaConfig::default(),
            ganda_cancel: toolbox::new_cancel_flag(),
            ganda_running: false,
            ganda_step: 0,
            ganda_max: 0,
            bucin_master: String::new(),
            bucin_photo: String::new(),
            bucin_prepared: None,
            bucin_buttons: Vec::new(),
            bucin_viewer_index: 0,
            bucin_viewer_busy: false,
            bucin_running: false,
            bucin_step: 0,
            bucin_max: 0,
        }
    }
}

fn toolbox_adv_filter_label(index: i32) -> &'static str {
    match index {
        1 => "JPG / JPEG",
        2 => "PNG",
        3 => "WEBP",
        4 => "BMP",
        5 => "GIF",
        _ => "Semua gambar",
    }
}

fn toolbox_adv_sort_label(index: i32) -> &'static str {
    if index == 1 {
        "Tipe"
    } else {
        "Nama / No"
    }
}

/// Dorong preview rename simple (baris + status) ke window.
fn toolbox_push_nama_preview(w: &ToolboxWindow, st: &ToolboxState) {
    let (preview, _changed, status) = toolbox::nama_refresh_preview(
        &st.nama_items,
        &st.nama_filter,
        &st.nama_find,
        &st.nama_replace,
        &st.nama_settings,
    );
    w.set_nama_row_original(sheet_model(
        preview.iter().map(|i| i.original_name.clone()).collect(),
    ));
    w.set_nama_row_new(sheet_model(
        preview.iter().map(|i| i.new_name.clone()).collect(),
    ));
    w.set_nama_row_changed(sheet_model_bool(
        preview
            .iter()
            .map(|i| i.original_name != i.new_name)
            .collect(),
    ));
    w.set_nama_status(slint::SharedString::from(status));
}

/// Tandai file ref/target yang sudah terpasang (badge ✓).
fn toolbox_mark_paired(st: &mut ToolboxState) {
    for f in st.adv_refs.iter_mut() {
        f.is_paired = st
            .adv_pairs
            .iter()
            .any(|p| p.reference_path == f.path);
    }
    for f in st.adv_tgts.iter_mut() {
        f.is_paired = st.adv_pairs.iter().any(|p| p.target_path == f.path);
    }
}

/// Muat ulang daftar advanced dari folder (pakai filter/sort saat ini).
/// Pasangan dihapus — draf pasangan merujuk file yang baru dimuat.
fn toolbox_reload_adv(st: &mut ToolboxState) {
    let filter = toolbox_adv_filter_label(st.adv_filter_index);
    let sort = toolbox_adv_sort_label(st.adv_sort_index);
    if !st.adv_ref_folder.trim().is_empty() {
        st.adv_refs = toolbox::adv_load_files(
            &st.adv_ref_folder,
            filter,
            sort,
            st.adv_include_sub,
            st.adv_group_folder,
        );
    }
    if !st.adv_target_folder.trim().is_empty() {
        st.adv_tgts = toolbox::adv_load_files(
            &st.adv_target_folder,
            filter,
            sort,
            st.adv_include_sub,
            st.adv_group_folder,
        );
    }
    st.adv_pairs.clear();
}

/// Dorong daftar advanced (ref/target + pasangan + unmatched) ke window.
fn toolbox_push_adv_lists(w: &ToolboxWindow, st: &mut ToolboxState) {
    toolbox::adv_refresh_pair_statuses(&mut st.adv_pairs);
    toolbox_mark_paired(st);
    let ref_disp = toolbox::adv_build_display_list(&st.adv_refs, "", 500);
    let tgt_disp = toolbox::adv_build_display_list(&st.adv_tgts, "", 500);
    w.set_adv_ref_names(sheet_model(
        ref_disp.iter().map(|f| f.name.clone()).collect(),
    ));
    w.set_adv_ref_paired(sheet_model_bool(
        ref_disp.iter().map(|f| f.is_paired).collect(),
    ));
    w.set_adv_ref_header(sheet_model_bool(
        ref_disp.iter().map(|f| f.is_header).collect(),
    ));
    w.set_adv_ref_count(sheet_model(
        ref_disp.iter().map(|f| f.header_count.clone()).collect(),
    ));
    w.set_adv_target_names(sheet_model(
        tgt_disp.iter().map(|f| f.name.clone()).collect(),
    ));
    w.set_adv_target_paired(sheet_model_bool(
        tgt_disp.iter().map(|f| f.is_paired).collect(),
    ));
    w.set_adv_target_header(sheet_model_bool(
        tgt_disp.iter().map(|f| f.is_header).collect(),
    ));
    w.set_adv_target_count(sheet_model(
        tgt_disp.iter().map(|f| f.header_count.clone()).collect(),
    ));
    w.set_adv_pair_ref(sheet_model(
        st.adv_pairs.iter().map(|p| p.reference_name.clone()).collect(),
    ));
    w.set_adv_pair_target(sheet_model(
        st.adv_pairs.iter().map(|p| p.target_name.clone()).collect(),
    ));
    w.set_adv_pair_result(sheet_model(
        st.adv_pairs.iter().map(|p| p.result_name.clone()).collect(),
    ));
    w.set_adv_pair_status(sheet_model(
        st.adv_pairs.iter().map(|p| p.status.clone()).collect(),
    ));
    w.set_adv_pair_reviewed(sheet_model_bool(
        st.adv_pairs.iter().map(|p| p.is_reviewed).collect(),
    ));
    let (_unmatched, summary) =
        toolbox::adv_unmatched(&st.adv_refs, &st.adv_tgts, &st.adv_pairs);
    w.set_adv_unmatched(slint::SharedString::from(summary));
    w.set_adv_undo_label(slint::SharedString::from(st.adv_undo_label.clone()));
    w.set_adv_can_undo(!st.adv_undo.is_empty());
}

/// Dorong status Ganda (CheckState) ke window.
fn toolbox_push_ganda_state(w: &ToolboxWindow, st: &ToolboxState) {
    let c = toolbox::ganda_check_state(&st.ganda_config);
    w.set_ganda_status(slint::SharedString::from(c.status_text));
    w.set_ganda_action_label(slint::SharedString::from(c.action_button_text));
    w.set_ganda_manual_visible(c.manual_fields_visible);
}

/// Dorong ringkasan footer (C# BackgroundSummary).
fn toolbox_push_summary(w: &ToolboxWindow, st: &ToolboxState) {
    let mut parts: Vec<String> = Vec::new();
    if st.bucin_running {
        parts.push(format!("BUCIN {}/{}", st.bucin_step, st.bucin_max));
    }
    if st.nama_running {
        parts.push("NAMA BERJALAN".to_string());
    }
    if st.ganda_running {
        parts.push(format!("GANDA {}/{}", st.ganda_step, st.ganda_max));
    }
    let s = if parts.is_empty() {
        "SIAP".to_string()
    } else {
        parts.join(" • ")
    };
    w.set_background_summary(slint::SharedString::from(s));
}

/// Dorong tombol master Bucin ke window.
fn toolbox_push_bucin_buttons(w: &ToolboxWindow, st: &ToolboxState) {
    w.set_bucin_btn_name(sheet_model(
        st.bucin_buttons.iter().map(|b| b.name.clone()).collect(),
    ));
    w.set_bucin_btn_key(sheet_model(
        st.bucin_buttons.iter().map(|b| b.key.clone()).collect(),
    ));
    w.set_bucin_btn_color(slint::ModelRc::new(slint::VecModel::from(
        st.bucin_buttons
            .iter()
            .map(|b| toolbox_hex_color(&b.color))
            .collect::<Vec<_>>(),
    )));
    w.set_bucin_btn_path(sheet_model(
        st.bucin_buttons
            .iter()
            .map(|b| b.path.clone())
            .collect(),
    ));
}

/// "#RRGGBB" (C# ColorHex tombol manual) → Slint Color.
fn toolbox_hex_color(s: &str) -> slint::Color {
    let h = s.trim_start_matches('#');
    let rgb = u32::from_str_radix(h, 16).unwrap_or(0);
    slint::Color::from_argb_encoded(0xFF00_0000 | rgb)
}

/// Dorong meta viewer (n/total + nama file) ke window.
fn toolbox_push_viewer_meta(w: &ToolboxWindow, st: &ToolboxState) {
    let total = st
        .bucin_prepared
        .as_ref()
        .map(|p| p.jpg_photos.len())
        .unwrap_or(0);
    let file = st
        .bucin_prepared
        .as_ref()
        .and_then(|p| p.jpg_photos.get(st.bucin_viewer_index))
        .map(|(_, rel)| rel.clone())
        .unwrap_or_default();
    w.set_bucin_viewer_index((st.bucin_viewer_index + 1) as i32);
    w.set_bucin_viewer_total(total as i32);
    w.set_bucin_viewer_file(slint::SharedString::from(file));
}

/// Muat gambar viewer untuk indeks saat ini (worker thread → BucinImage).
fn toolbox_load_viewer_image(st: &ToolboxState) {
    let Some(prep) = st.bucin_prepared.as_ref() else {
        return;
    };
    let Some((full, _rel)) = prep.jpg_photos.get(st.bucin_viewer_index) else {
        return;
    };
    let path = full.clone();
    let tx = st.tx.clone();
    std::thread::spawn(move || {
        if let Some((rgba, rotation)) = toolbox::bucin_decode_viewer_image(&path) {
            let _ = tx.send(toolbox::ToolboxMsg::BucinImage { rgba, rotation });
        }
    });
}

/// Kuras channel worker Toolbox → dorong properti window.
fn toolbox_drain_channel(w: &ToolboxWindow, st: &mut ToolboxState) {
    while let Ok(msg) = st.rx.try_recv() {
        match msg {
            toolbox::ToolboxMsg::GandaProgress { value, max } => {
                st.ganda_step = value;
                st.ganda_max = max;
                w.set_ganda_step(value as i32);
                w.set_ganda_max(max as i32);
                w.set_ganda_progress(if max == 0 {
                    0.0
                } else {
                    value as f32 / max as f32
                });
                toolbox_push_summary(w, st);
            }
            toolbox::ToolboxMsg::GandaLog(_) => {}
            toolbox::ToolboxMsg::GandaStatus(s) => {
                w.set_ganda_status(slint::SharedString::from(s));
            }
            toolbox::ToolboxMsg::GandaDone => {
                st.ganda_running = false;
                w.set_ganda_running(false);
                toolbox_push_summary(w, st);
            }
            toolbox::ToolboxMsg::NamaRenamed(items) => {
                // Cocokkan lewat path LAMA (item membawa original_path
                // lama + new_name); path baru = parent lama + new_name.
                for it in items {
                    if let Some(old) = st
                        .nama_items
                        .iter_mut()
                        .find(|i| i.original_path == it.original_path)
                    {
                        let new_path = PathBuf::from(&it.original_path)
                            .parent()
                            .map(|p| p.join(&it.new_name))
                            .unwrap_or_else(|| PathBuf::from(&it.new_name));
                        old.original_name = it.new_name.clone();
                        old.original_path = new_path.to_string_lossy().to_string();
                    }
                }
                toolbox_push_nama_preview(w, st);
            }
            toolbox::ToolboxMsg::NamaStatus(s) => {
                w.set_nama_status(slint::SharedString::from(s));
            }
            toolbox::ToolboxMsg::NamaDone => {
                st.nama_running = false;
                w.set_nama_running(false);
                toolbox_push_summary(w, st);
            }
            toolbox::ToolboxMsg::BucinProgress { value, max, text } => {
                st.bucin_step = value;
                st.bucin_max = max;
                w.set_bucin_step(value as i32);
                w.set_bucin_max(max as i32);
                w.set_bucin_progress(if max == 0 {
                    0.0
                } else {
                    value as f32 / max as f32
                });
                w.set_bucin_status(slint::SharedString::from(text));
                toolbox_push_summary(w, st);
            }
            toolbox::ToolboxMsg::BucinLog(_) => {}
            toolbox::ToolboxMsg::BucinStatus(s) => {
                w.set_bucin_status(slint::SharedString::from(s));
            }
            toolbox::ToolboxMsg::BucinDone => {
                st.bucin_running = false;
                w.set_bucin_running(false);
                toolbox_push_summary(w, st);
            }
            toolbox::ToolboxMsg::BucinImage { rgba, rotation } => {
                // Rotasi diterapkan di Rust (bukan Slint): C# memutar
                // 270° bila landscape — sama dengan hasil tampil.
                let img = if rotation == 270 {
                    image::imageops::rotate270(&rgba)
                } else {
                    rgba
                };
                w.set_bucin_viewer_image(avatar::rgba_to_image(&img));
                w.set_bucin_viewer_loading(false);
                w.set_bucin_viewer_saving(false);
                st.bucin_viewer_busy = false;
            }
            toolbox::ToolboxMsg::BucinViewerDone => {
                st.bucin_viewer_busy = false;
                w.set_bucin_viewer(false);
                w.set_bucin_viewer_image(slint::Image::default());
                w.set_bucin_status(slint::SharedString::from(
                    "Selesai memproses semua foto.",
                ));
            }
            toolbox::ToolboxMsg::NamaAdvStatus(s) => {
                w.set_adv_status(slint::SharedString::from(s));
            }
            toolbox::ToolboxMsg::NamaAdvDone => {
                st.adv_running = false;
                // File sudah berubah nama — muat ulang daftar dari folder.
                toolbox_reload_adv(st);
                toolbox_push_adv_lists(w, st);
            }
            toolbox::ToolboxMsg::AdvUndoReady(undo, label) => {
                st.adv_undo = undo;
                st.adv_undo_label = label;
                w.set_adv_undo_label(slint::SharedString::from(st.adv_undo_label.clone()));
                w.set_adv_can_undo(true);
            }
        }
    }
}

/// Proses foto viewer saat ini dengan satu master (C#
/// `ProcessSingleManualAsync`): copy di thread worker, lalu muat foto
/// berikut (atau tutup viewer bila ini foto terakhir).
fn toolbox_bucin_process_current(
    w: &ToolboxWindow,
    st: &mut ToolboxState,
    master: PathBuf,
) {
    if st.bucin_viewer_busy {
        return;
    }
    let (rel_jpg, next_photo) = {
        let Some(prep) = st.bucin_prepared.as_ref() else {
            return;
        };
        let idx = st.bucin_viewer_index;
        if idx >= prep.jpg_photos.len() {
            return;
        }
        let rel = prep.jpg_photos[idx].1.clone();
        let next = prep.jpg_photos.get(idx + 1).map(|p| p.0.clone());
        (rel, next)
    };
    let master_dir = PathBuf::from(st.bucin_master.clone());
    let tx = st.tx.clone();
    st.bucin_viewer_busy = true;
    w.set_bucin_viewer_saving(true);
    match next_photo {
        None => {
            // Foto terakhir: proses lalu tutup viewer.
            std::thread::spawn(move || {
                let _log = toolbox::bucin_process_single(&master_dir, &rel_jpg, &master);
                let _ = tx.send(toolbox::ToolboxMsg::BucinViewerDone);
            });
        }
        Some(next_path) => {
            st.bucin_viewer_index += 1;
            toolbox_push_viewer_meta(w, st);
            w.set_bucin_viewer_loading(true);
            std::thread::spawn(move || {
                let _log = toolbox::bucin_process_single(&master_dir, &rel_jpg, &master);
                if let Some((rgba, rotation)) =
                    toolbox::bucin_decode_viewer_image(&next_path)
                {
                    let _ = tx.send(toolbox::ToolboxMsg::BucinImage { rgba, rotation });
                }
            });
        }
    }
}

/// Daftarkan semua callback ToolboxWindow → ToolboxState.
fn wire_toolbox_callbacks(
    w: &ToolboxWindow,
    state: &std::rc::Rc<std::cell::RefCell<ToolboxState>>,
) {
    // --- Tick: kuras channel worker. ---
    {
        let st = state.clone();
        let w_weak = w.as_weak();
        w.on_toolbox_tick(move || {
            let Some(w) = w_weak.upgrade() else {
                return;
            };
            let mut st = st.borrow_mut();
            toolbox_drain_channel(&w, &mut st);
        });
    }
    // --- MantraNama simple ---
    {
        let st = state.clone();
        let w_weak = w.as_weak();
        w.on_nama_add_files(move || {
            let Some(w) = w_weak.upgrade() else {
                return;
            };
            match platform::pick_file("Tambah File", "Semua file (*.*)|*.*") {
                platform::PickResult::Cancelled => {}
                platform::PickResult::Unavailable(msg) => {
                    w.set_nama_status(slint::SharedString::from(msg));
                }
                platform::PickResult::Picked(path) => {
                    let mut st = st.borrow_mut();
                    toolbox::nama_add_files(&mut st.nama_items, &[PathBuf::from(path)]);
                    toolbox_push_nama_preview(&w, &st);
                }
            }
        });
    }
    {
        let st = state.clone();
        let w_weak = w.as_weak();
        w.on_nama_add_folder(move || {
            let Some(w) = w_weak.upgrade() else {
                return;
            };
            match platform::pick_folder("Tambah Folder") {
                platform::PickResult::Cancelled => {}
                platform::PickResult::Unavailable(msg) => {
                    w.set_nama_status(slint::SharedString::from(msg));
                }
                platform::PickResult::Picked(dir) => {
                    let mut files: Vec<PathBuf> = Vec::new();
                    if let Ok(rd) = std::fs::read_dir(&dir) {
                        for e in rd.flatten() {
                            let p = e.path();
                            if p.is_file() {
                                files.push(p);
                            }
                        }
                    }
                    files.sort_by(|a, b| {
                        toolbox::natural_cmp_ci(
                            &a.file_name().unwrap_or_default().to_string_lossy(),
                            &b.file_name().unwrap_or_default().to_string_lossy(),
                        )
                    });
                    let mut st = st.borrow_mut();
                    toolbox::nama_add_files(&mut st.nama_items, &files);
                    toolbox_push_nama_preview(&w, &st);
                }
            }
        });
    }
    {
        let st = state.clone();
        let w_weak = w.as_weak();
        w.on_nama_refresh(
            move |find, replace, use_regex, case_sensitive, match_all, exclude_ext, filter| {
                let Some(w) = w_weak.upgrade() else {
                    return;
                };
                let mut st = st.borrow_mut();
                st.nama_find = find.to_string();
                st.nama_replace = replace.to_string();
                st.nama_filter = filter.to_string();
                st.nama_settings = toolbox::NamaSettings {
                    use_regex,
                    case_sensitive,
                    match_all,
                    exclude_ext,
                };
                toolbox::save_nama_settings(&st.nama_settings);
                toolbox_push_nama_preview(&w, &st);
            },
        );
    }
    {
        let st = state.clone();
        let w_weak = w.as_weak();
        w.on_nama_remove_parentheses(move || {
            let Some(w) = w_weak.upgrade() else {
                return;
            };
            let (find, replace, use_regex, _) = toolbox::nama_remove_parentheses();
            let mut st = st.borrow_mut();
            st.nama_find = find.clone();
            st.nama_replace = replace.clone();
            st.nama_settings.use_regex = use_regex;
            toolbox::save_nama_settings(&st.nama_settings);
            w.set_nama_find(slint::SharedString::from(find));
            w.set_nama_replace(slint::SharedString::from(replace));
            w.set_nama_use_regex(use_regex);
            toolbox_push_nama_preview(&w, &st);
        });
    }
    {
        let st = state.clone();
        let w_weak = w.as_weak();
        w.on_nama_execute(move || {
            let Some(w) = w_weak.upgrade() else {
                return;
            };
            let mut st = st.borrow_mut();
            if st.nama_running {
                return;
            }
            let (preview, changed, _status) = toolbox::nama_refresh_preview(
                &st.nama_items,
                &st.nama_filter,
                &st.nama_find,
                &st.nama_replace,
                &st.nama_settings,
            );
            if changed == 0 {
                toolbox_push_nama_preview(&w, &st);
                return;
            }
            // C# memakai satu SourceDirectory — ambil folder item pertama.
            let dir = preview
                .first()
                .and_then(|i| PathBuf::from(&i.original_path).parent().map(|p| p.to_path_buf()))
                .unwrap_or_default();
            st.nama_running = true;
            w.set_nama_running(true);
            toolbox_push_summary(&w, &st);
            let tx = st.tx.clone();
            let dir_s = dir.to_string_lossy().to_string();
            std::thread::spawn(move || {
                toolbox::nama_execute(preview, &dir_s, tx);
            });
        });
    }
    {
        let st = state.clone();
        let w_weak = w.as_weak();
        w.on_nama_clear(move || {
            let Some(w) = w_weak.upgrade() else {
                return;
            };
            let mut st = st.borrow_mut();
            st.nama_items.clear();
            toolbox_push_nama_preview(&w, &st);
        });
    }
    // --- MantraNama advanced ---
    {
        let st = state.clone();
        let w_weak = w.as_weak();
        w.on_adv_pick_ref(move || {
            let Some(w) = w_weak.upgrade() else {
                return;
            };
            match platform::pick_folder("Pilih Folder Referensi") {
                platform::PickResult::Cancelled => {}
                platform::PickResult::Unavailable(msg) => {
                    w.set_adv_status(slint::SharedString::from(msg));
                }
                platform::PickResult::Picked(dir) => {
                    let mut st = st.borrow_mut();
                    st.adv_ref_folder = dir.clone();
                    w.set_adv_ref_folder(slint::SharedString::from(dir));
                    toolbox_reload_adv(&mut st);
                    toolbox_push_adv_lists(&w, &mut st);
                }
            }
        });
    }
    {
        let st = state.clone();
        let w_weak = w.as_weak();
        w.on_adv_pick_target(move || {
            let Some(w) = w_weak.upgrade() else {
                return;
            };
            match platform::pick_folder("Pilih Folder Target") {
                platform::PickResult::Cancelled => {}
                platform::PickResult::Unavailable(msg) => {
                    w.set_adv_status(slint::SharedString::from(msg));
                }
                platform::PickResult::Picked(dir) => {
                    let mut st = st.borrow_mut();
                    st.adv_target_folder = dir.clone();
                    w.set_adv_target_folder(slint::SharedString::from(dir));
                    toolbox_reload_adv(&mut st);
                    toolbox_push_adv_lists(&w, &mut st);
                }
            }
        });
    }
    {
        let st = state.clone();
        let w_weak = w.as_weak();
        w.on_adv_refresh(
            move |filter_index, include_sub, group_folder, sort_index| {
                let Some(w) = w_weak.upgrade() else {
                    return;
                };
                let mut st = st.borrow_mut();
                st.adv_filter_index = filter_index;
                st.adv_include_sub = include_sub;
                st.adv_group_folder = group_folder;
                st.adv_sort_index = sort_index;
                toolbox_reload_adv(&mut st);
                toolbox_push_adv_lists(&w, &mut st);
            },
        );
    }
    {
        let st = state.clone();
        let w_weak = w.as_weak();
        w.on_adv_auto_pair(move || {
            let Some(w) = w_weak.upgrade() else {
                return;
            };
            let mut st = st.borrow_mut();
            let (pairs, status) = toolbox::adv_auto_pair(&st.adv_refs, &st.adv_tgts);
            st.adv_pairs = pairs;
            w.set_adv_status(slint::SharedString::from(status));
            toolbox_push_adv_lists(&w, &mut st);
        });
    }
    {
        let st = state.clone();
        let w_weak = w.as_weak();
        w.on_adv_review_all(move |reviewed| {
            let Some(w) = w_weak.upgrade() else {
                return;
            };
            let mut st = st.borrow_mut();
            for p in st.adv_pairs.iter_mut() {
                p.is_reviewed = reviewed;
            }
            toolbox_push_adv_lists(&w, &mut st);
        });
    }
    {
        let st = state.clone();
        let w_weak = w.as_weak();
        w.on_adv_pair_review_changed(move |idx, on| {
            let Some(w) = w_weak.upgrade() else {
                return;
            };
            let mut st = st.borrow_mut();
            if let Some(p) = st.adv_pairs.get_mut(idx as usize) {
                p.is_reviewed = on;
            }
            toolbox_push_adv_lists(&w, &mut st);
        });
    }
    {
        let st = state.clone();
        let w_weak = w.as_weak();
        w.on_adv_execute(move || {
            let Some(w) = w_weak.upgrade() else {
                return;
            };
            let mut st = st.borrow_mut();
            if st.adv_running {
                return;
            }
            if st.adv_pairs.is_empty() {
                w.set_adv_status(slint::SharedString::from(
                    "Belum ada pasangan untuk di-rename.",
                ));
                return;
            }
            let ops = match toolbox::adv_build_operations(&st.adv_pairs, true) {
                Ok(ops) => ops,
                Err(e) => {
                    w.set_adv_status(slint::SharedString::from(e));
                    return;
                }
            };
            if ops.is_empty() {
                w.set_adv_status(slint::SharedString::from(
                    "Tidak ada pasangan yang siap di-rename.",
                ));
                return;
            }
            st.adv_running = true;
            let tx = st.tx.clone();
            std::thread::spawn(move || {
                match toolbox::adv_execute_two_phase(&ops) {
                    Ok(undo) => {
                        let n = undo.len();
                        let label = format!("Batalkan rename ({n} file)");
                        let _ = tx.send(toolbox::ToolboxMsg::NamaAdvStatus(format!(
                            "Selesai. {n} file berhasil di-rename."
                        )));
                        let _ = tx.send(toolbox::ToolboxMsg::AdvUndoReady(undo, label));
                    }
                    Err(e) => {
                        let _ = tx.send(toolbox::ToolboxMsg::NamaAdvStatus(format!(
                            "Error: {e}"
                        )));
                    }
                }
                let _ = tx.send(toolbox::ToolboxMsg::NamaAdvDone);
            });
        });
    }
    {
        let st = state.clone();
        let w_weak = w.as_weak();
        w.on_adv_undo(move || {
            let Some(w) = w_weak.upgrade() else {
                return;
            };
            let mut st = st.borrow_mut();
            if st.adv_undo.is_empty() {
                return;
            }
            let undo = std::mem::take(&mut st.adv_undo);
            st.adv_undo_label.clear();
            w.set_adv_can_undo(false);
            w.set_adv_undo_label(slint::SharedString::from(""));
            let tx = st.tx.clone();
            std::thread::spawn(move || {
                let ops: Vec<toolbox::RenameOp> = undo
                    .iter()
                    .map(|(old, new)| toolbox::RenameOp {
                        pair_index: None,
                        source: new.clone(),
                        dest: old.clone(),
                    })
                    .collect();
                match toolbox::adv_execute_two_phase(&ops) {
                    Ok(_) => {
                        let _ = tx.send(toolbox::ToolboxMsg::NamaAdvStatus(
                            "Undo selesai — nama file dikembalikan.".to_string(),
                        ));
                    }
                    Err(e) => {
                        let _ = tx.send(toolbox::ToolboxMsg::NamaAdvStatus(format!(
                            "Error undo: {e}"
                        )));
                    }
                }
                let _ = tx.send(toolbox::ToolboxMsg::NamaAdvDone);
            });
        });
    }
    {
        let st = state.clone();
        let w_weak = w.as_weak();
        w.on_adv_clear(move || {
            let Some(w) = w_weak.upgrade() else {
                return;
            };
            let mut st = st.borrow_mut();
            st.adv_refs.clear();
            st.adv_tgts.clear();
            st.adv_pairs.clear();
            st.adv_ref_folder.clear();
            st.adv_target_folder.clear();
            w.set_adv_ref_folder(slint::SharedString::from(""));
            w.set_adv_target_folder(slint::SharedString::from(""));
            w.set_adv_status(slint::SharedString::from(
                "Pilih folder referensi & target.",
            ));
            toolbox_push_adv_lists(&w, &mut st);
        });
    }
    // --- MantraGanda ---
    {
        let st = state.clone();
        let w_weak = w.as_weak();
        w.on_ganda_pick_master(move || {
            let Some(w) = w_weak.upgrade() else {
                return;
            };
            match platform::pick_file(
                "Pilih File Master",
                "PSD (*.psd;*.psb)|*.psd;*.psb|Semua file (*.*)|*.*",
            ) {
                platform::PickResult::Cancelled => {}
                platform::PickResult::Unavailable(msg) => {
                    w.set_ganda_status(slint::SharedString::from(msg));
                }
                platform::PickResult::Picked(path) => {
                    let mut st = st.borrow_mut();
                    st.ganda_config.master_path = path.clone();
                    w.set_ganda_master(slint::SharedString::from(path));
                    toolbox_push_ganda_state(&w, &st);
                }
            }
        });
    }
    {
        let st = state.clone();
        let w_weak = w.as_weak();
        w.on_ganda_pick_data(move || {
            let Some(w) = w_weak.upgrade() else {
                return;
            };
            match platform::pick_folder("Pilih Folder Data") {
                platform::PickResult::Cancelled => {}
                platform::PickResult::Unavailable(msg) => {
                    w.set_ganda_status(slint::SharedString::from(msg));
                }
                platform::PickResult::Picked(dir) => {
                    let mut st = st.borrow_mut();
                    st.ganda_config.data_folder = dir.clone();
                    w.set_ganda_data(slint::SharedString::from(dir));
                    toolbox_push_ganda_state(&w, &st);
                }
            }
        });
    }
    {
        let st = state.clone();
        let w_weak = w.as_weak();
        w.on_ganda_clear(move || {
            let Some(w) = w_weak.upgrade() else {
                return;
            };
            let mut st = st.borrow_mut();
            st.ganda_config.master_path.clear();
            st.ganda_config.data_folder.clear();
            w.set_ganda_master(slint::SharedString::from(""));
            w.set_ganda_data(slint::SharedString::from(""));
            toolbox_push_ganda_state(&w, &st);
        });
    }
    {
        let st = state.clone();
        let w_weak = w.as_weak();
        w.on_ganda_refresh(
            move |count, start, sep, format, base| {
                let Some(w) = w_weak.upgrade() else {
                    return;
                };
                let mut st = st.borrow_mut();
                st.ganda_config.duplicate_count =
                    count.to_string().trim().parse().unwrap_or(0);
                st.ganda_config.start_number =
                    start.to_string().trim().parse().unwrap_or(1);
                st.ganda_config.separator = sep.to_string();
                st.ganda_config.data_file_format = format as usize;
                st.ganda_config.custom_base_name = base.to_string();
                st.ganda_config.master_path = w.get_ganda_master().to_string();
                st.ganda_config.data_folder = w.get_ganda_data().to_string();
                toolbox_push_ganda_state(&w, &st);
            },
        );
    }
    {
        let st = state.clone();
        let w_weak = w.as_weak();
        w.on_ganda_execute(move || {
            let Some(w) = w_weak.upgrade() else {
                return;
            };
            let mut st = st.borrow_mut();
            if st.ganda_running {
                return;
            }
            st.ganda_config.master_path = w.get_ganda_master().to_string();
            st.ganda_config.data_folder = w.get_ganda_data().to_string();
            let check = toolbox::ganda_check_state(&st.ganda_config);
            if st.ganda_config.master_path.trim().is_empty()
                || (st.ganda_config.data_folder.trim().is_empty()
                    && st.ganda_config.duplicate_count <= 0)
            {
                w.set_ganda_status(slint::SharedString::from(check.status_text));
                return;
            }
            st.ganda_running = true;
            st.ganda_step = 0;
            st.ganda_max = 0;
            w.set_ganda_running(true);
            w.set_ganda_step(0);
            w.set_ganda_max(0);
            w.set_ganda_progress(0.0);
            toolbox_push_summary(&w, &st);
            st.ganda_cancel = toolbox::new_cancel_flag();
            let cfg = st.ganda_config.clone();
            let cancel = st.ganda_cancel.clone();
            let tx = st.tx.clone();
            std::thread::spawn(move || {
                toolbox::ganda_execute(cfg, cancel, tx);
            });
        });
    }
    {
        let st = state.clone();
        let w_weak = w.as_weak();
        w.on_ganda_stop(move || {
            let Some(w) = w_weak.upgrade() else {
                return;
            };
            let st = st.borrow_mut();
            st.ganda_cancel.store(true, Ordering::Relaxed);
            w.set_ganda_status(slint::SharedString::from("Membatalkan..."));
        });
    }
    // --- PsdBucin ---
    {
        let st = state.clone();
        let w_weak = w.as_weak();
        w.on_bucin_pick_master(move || {
            let Some(w) = w_weak.upgrade() else {
                return;
            };
            match platform::pick_folder("Pilih Folder Master (PSD)") {
                platform::PickResult::Cancelled => {}
                platform::PickResult::Unavailable(msg) => {
                    w.set_bucin_status(slint::SharedString::from(msg));
                }
                platform::PickResult::Picked(dir) => {
                    let mut st = st.borrow_mut();
                    st.bucin_master = dir.clone();
                    w.set_bucin_master(slint::SharedString::from(dir));
                    let v = toolbox::bucin_validate(&st.bucin_master, &st.bucin_photo);
                    w.set_bucin_status(slint::SharedString::from(v.status_text));
                }
            }
        });
    }
    {
        let st = state.clone();
        let w_weak = w.as_weak();
        w.on_bucin_pick_photo(move || {
            let Some(w) = w_weak.upgrade() else {
                return;
            };
            match platform::pick_folder("Pilih Folder Foto") {
                platform::PickResult::Cancelled => {}
                platform::PickResult::Unavailable(msg) => {
                    w.set_bucin_status(slint::SharedString::from(msg));
                }
                platform::PickResult::Picked(dir) => {
                    let mut st = st.borrow_mut();
                    st.bucin_photo = dir.clone();
                    w.set_bucin_photo(slint::SharedString::from(dir));
                    let v = toolbox::bucin_validate(&st.bucin_master, &st.bucin_photo);
                    w.set_bucin_status(slint::SharedString::from(v.status_text));
                }
            }
        });
    }
    {
        let st = state.clone();
        let w_weak = w.as_weak();
        w.on_bucin_start_manual(move || {
            let Some(w) = w_weak.upgrade() else {
                return;
            };
            let mut st = st.borrow_mut();
            if st.bucin_running {
                return;
            }
            st.bucin_master = w.get_bucin_master().to_string();
            st.bucin_photo = w.get_bucin_photo().to_string();
            if st.bucin_master.trim().is_empty() || st.bucin_photo.trim().is_empty() {
                w.set_bucin_status(slint::SharedString::from(
                    "Pilih kedua folder terlebih dahulu",
                ));
                return;
            }
            let prep = toolbox::bucin_prepare(&st.bucin_master, &st.bucin_photo);
            if prep.jpg_photos.is_empty() || prep.psd_masters.is_empty() {
                w.set_bucin_status(slint::SharedString::from("Folder kosong!"));
                return;
            }
            st.bucin_buttons = toolbox::bucin_manual_buttons(&prep.psd_masters);
            st.bucin_viewer_index = 0;
            st.bucin_viewer_busy = false;
            st.bucin_prepared = Some(prep);
            w.set_bucin_viewer(true);
            w.set_bucin_viewer_loading(true);
            toolbox_push_bucin_buttons(&w, &st);
            toolbox_push_viewer_meta(&w, &st);
            toolbox_load_viewer_image(&st);
        });
    }
    {
        let st = state.clone();
        let w_weak = w.as_weak();
        w.on_bucin_process_file(move || {
            let Some(w) = w_weak.upgrade() else {
                return;
            };
            let mut st = st.borrow_mut();
            if st.bucin_running {
                return;
            }
            let master_dir = w.get_bucin_master().to_string();
            if master_dir.trim().is_empty() {
                w.set_bucin_status(slint::SharedString::from(
                    "Pilih Folder Master PSD terlebih dahulu!",
                ));
                return;
            }
            match platform::pick_file(
                "Proses File Foto",
                "Gambar (*.jpg;*.jpeg;*.png)|*.jpg;*.jpeg;*.png",
            ) {
                platform::PickResult::Cancelled => {}
                platform::PickResult::Unavailable(msg) => {
                    w.set_bucin_status(slint::SharedString::from(msg));
                }
                platform::PickResult::Picked(path) => {
                    st.bucin_running = true;
                    w.set_bucin_running(true);
                    toolbox_push_summary(&w, &st);
                    let cancel = toolbox::new_cancel_flag();
                    let tx = st.tx.clone();
                    std::thread::spawn(move || {
                        toolbox::bucin_process_manual_files(
                            &master_dir,
                            vec![PathBuf::from(path)],
                            cancel,
                            tx,
                        );
                    });
                }
            }
        });
    }
    {
        let st = state.clone();
        let w_weak = w.as_weak();
        w.on_bucin_viewer_skip(move || {
            let Some(w) = w_weak.upgrade() else {
                return;
            };
            let mut st = st.borrow_mut();
            if st.bucin_viewer_busy {
                return;
            }
            let total = st
                .bucin_prepared
                .as_ref()
                .map(|p| p.jpg_photos.len())
                .unwrap_or(0);
            if total == 0 {
                return;
            }
            st.bucin_viewer_index += 1;
            if st.bucin_viewer_index >= total {
                // C# LoadNextImage: habis → ExitManualMode + status selesai.
                w.set_bucin_viewer(false);
                w.set_bucin_viewer_image(slint::Image::default());
                w.set_bucin_status(slint::SharedString::from(
                    "Selesai memproses semua foto.",
                ));
                return;
            }
            w.set_bucin_viewer_loading(true);
            toolbox_push_viewer_meta(&w, &st);
            toolbox_load_viewer_image(&st);
        });
    }
    {
        let st = state.clone();
        let w_weak = w.as_weak();
        w.on_bucin_viewer_process(move |master_path| {
            let Some(w) = w_weak.upgrade() else {
                return;
            };
            let mut st = st.borrow_mut();
            toolbox_bucin_process_current(&w, &mut st, PathBuf::from(master_path.to_string()));
        });
    }
    {
        let st = state.clone();
        let w_weak = w.as_weak();
        w.on_bucin_typing(move |query| {
            let Some(w) = w_weak.upgrade() else {
                return;
            };
            let mut st = st.borrow_mut();
            if st.bucin_viewer_busy {
                return;
            }
            let Some(master) = toolbox::bucin_typing_match(&st.bucin_buttons, &query) else {
                return;
            };
            toolbox_bucin_process_current(&w, &mut st, PathBuf::from(master));
        });
    }
    {
        let st = state.clone();
        let w_weak = w.as_weak();
        w.on_bucin_viewer_close(move || {
            let Some(w) = w_weak.upgrade() else {
                return;
            };
            let mut st = st.borrow_mut();
            // C# ExitManualMode: viewer mati, gambar dibuang.
            st.bucin_viewer_busy = false;
            w.set_bucin_viewer(false);
            w.set_bucin_viewer_image(slint::Image::default());
        });
    }
}

/// Buka (atau buka-ulang) ToolboxWindow di tengah window utama.
/// Dipakai callback AppWindow open-toolbox-window + radial open-toolbox.
fn open_toolbox_window(
    cell: &std::rc::Rc<std::cell::RefCell<Option<ToolboxWindow>>>,
    visible: &std::rc::Rc<std::cell::Cell<bool>>,
    ui_weak: &slint::Weak<AppWindow>,
    state: &std::rc::Rc<std::cell::RefCell<ToolboxState>>,
    tab: String,
) {
    let mut opt = cell.borrow_mut();
    // Buka-ulang setelah tutup selalu buat window baru (alasan sama
    // seperti SpreadsheetWindow: hide->show reuse tidak andal).
    if !visible.get() {
        *opt = None;
    }
    if opt.is_none() {
        if let Ok(w) = ToolboxWindow::new() {
            let w_weak = w.as_weak();
            let vis_close = visible.clone();
            w.on_close_window(move || {
                vis_close.set(false);
                if let Some(w) = w_weak.upgrade() {
                    let _ = w.hide();
                }
            });
            let ui_weak2 = ui_weak.clone();
            w.on_toast(move |msg| {
                if let Some(ui) = ui_weak2.upgrade() {
                    ui.set_toast(msg);
                }
            });
            // Tombol kontrol chrome (min/max) + drag (titlebar kustom
            // / strip headless) + gaya chrome awal dari AppWindow
            // (lihat DESIGN_SYSTEM.md §23).
            let w_weak_min = w.as_weak();
            w.on_minimize_window(move || {
                if let Some(w) = w_weak_min.upgrade() {
                    w.window().set_minimized(true);
                }
            });
            let w_weak_max = w.as_weak();
            w.on_maximize_window(move || {
                if let Some(w) = w_weak_max.upgrade() {
                    let m = w.window().is_maximized();
                    w.window().set_maximized(!m);
                }
            });
            let w_weak_move = w.as_weak();
            w.on_move_window(move |dx, dy| {
                if let Some(w) = w_weak_move.upgrade() {
                    let scale = w.window().scale_factor();
                    let pos = w.window().position();
                    w.window().set_position(slint::PhysicalPosition::new(
                        pos.x + (dx * scale) as i32,
                        pos.y + (dy * scale) as i32,
                    ));
                }
            });
            if let Some(ui) = ui_weak.upgrade() {
                push_chrome_to_toolbox(&w, &ui);
                push_toggle_style_to_toolbox(&w, &ui);
            }
            wire_toolbox_callbacks(&w, state);
            *opt = Some(w);
        }
    }
    if let Some(w) = opt.as_ref() {
        // Gaya chrome saat ini (bisa berubah selagi window tertutup
        // — dorong lagi tiap buka-ulang).
        if let Some(ui) = ui_weak.upgrade() {
            push_chrome_to_toolbox(w, &ui);
            push_toggle_style_to_toolbox(w, &ui);
        }
        // Launcher-first (C# parity): overlay selalu tertutup saat
        // window dibuka, apa pun tab yang diminta radial/flag.
        // State proses yang sedang jalan tetap didorong (kartu + footer
        // menampilkan progres yang benar bila dibuka saat proses jalan).
        w.set_overlay_open(false);
        {
            let mut st = state.borrow_mut();
            w.set_nama_use_regex(st.nama_settings.use_regex);
            w.set_nama_case_sensitive(st.nama_settings.case_sensitive);
            w.set_nama_match_all(st.nama_settings.match_all);
            w.set_nama_exclude_ext(st.nama_settings.exclude_ext);
            w.set_nama_find(slint::SharedString::from(st.nama_find.clone()));
            w.set_nama_replace(slint::SharedString::from(st.nama_replace.clone()));
            w.set_nama_filter(slint::SharedString::from(st.nama_filter.clone()));
            w.set_ganda_master(slint::SharedString::from(
                st.ganda_config.master_path.clone(),
            ));
            w.set_ganda_data(slint::SharedString::from(
                st.ganda_config.data_folder.clone(),
            ));
            w.set_ganda_count(slint::SharedString::from(
                st.ganda_config.duplicate_count.to_string(),
            ));
            w.set_ganda_start(slint::SharedString::from(
                st.ganda_config.start_number.to_string(),
            ));
            w.set_ganda_sep(slint::SharedString::from(
                st.ganda_config.separator.clone(),
            ));
            w.set_ganda_base(slint::SharedString::from(
                st.ganda_config.custom_base_name.clone(),
            ));
            w.set_ganda_format(st.ganda_config.data_file_format as i32);
            w.set_bucin_master(slint::SharedString::from(st.bucin_master.clone()));
            w.set_bucin_photo(slint::SharedString::from(st.bucin_photo.clone()));
            w.set_adv_ref_folder(slint::SharedString::from(st.adv_ref_folder.clone()));
            w.set_adv_target_folder(slint::SharedString::from(
                st.adv_target_folder.clone(),
            ));
            w.set_adv_filter_index(st.adv_filter_index);
            w.set_adv_include_sub(st.adv_include_sub);
            w.set_adv_group_folder(st.adv_group_folder);
            w.set_adv_sort_index(st.adv_sort_index);
            w.set_ganda_running(st.ganda_running);
            w.set_ganda_step(st.ganda_step as i32);
            w.set_ganda_max(st.ganda_max as i32);
            w.set_ganda_progress(if st.ganda_max == 0 {
                0.0
            } else {
                st.ganda_step as f32 / st.ganda_max as f32
            });
            w.set_bucin_running(st.bucin_running);
            w.set_bucin_step(st.bucin_step as i32);
            w.set_bucin_max(st.bucin_max as i32);
            w.set_bucin_progress(if st.bucin_max == 0 {
                0.0
            } else {
                st.bucin_step as f32 / st.bucin_max as f32
            });
            w.set_nama_running(st.nama_running);
            w.set_bucin_viewer(st.bucin_prepared.is_some());
            toolbox_push_nama_preview(w, &st);
            toolbox_push_ganda_state(w, &st);
            toolbox_push_adv_lists(w, &mut st);
            toolbox_push_bucin_buttons(w, &st);
            toolbox_push_viewer_meta(w, &st);
            if st.bucin_prepared.is_some() {
                // Viewer dibuka ulang: gambar window lama hilang — muat lagi.
                w.set_bucin_viewer_loading(true);
                toolbox_load_viewer_image(&st);
            }
            toolbox_push_summary(w, &st);
        }
        w.set_tool_tab(slint::SharedString::from(tab));
        if let Some(ui) = ui_weak.upgrade() {
            let (cx, cy) = center_over_main(&ui, 1024, 730);
            w.window()
                .set_position(slint::PhysicalPosition::new(cx, cy));
        }
        // Hide + show = naik ke depan (Slint tidak punya Activate).
        let _ = w.hide();
        let _ = w.show();
        visible.set(true);
    }
}

/// Buka (atau buka-ulang) DynamicBarWindow sebagai NOTCH HIDUP
/// (rework 27 Nov 2026, referensi Nusa).
/// Mode notch: pill 150×32 di TENGAH ATAS LAYAR, y=0 (menempel
/// tepi atas layar seperti notch beneran — pin layar sejak
/// 27 Nov 2026, bukan tengah window utama lagi); tidak bisa
/// di-drag — posisinya tetap. Mode pet: avatar bulat 84×84 di
/// posisi tersimpan DynamicBar.X/Y (atau default tengah atas
/// layar, y=60),
/// Runtime pet PetDex aktif — dibagikan timer frame, pembuka bar,
/// dan handler Settings. Sheet di-decode sekali saat pet dipilih,
/// lalu dipakai ulang (gambar Slint + geometri frame). "" = blob
/// bawaan (tanpa sprite).
struct PetRuntime {
    active_slug: String,
    sheet: Option<petdex::DecodedSheet>,
    image: Option<slint::Image>,
    engine: petdex::PetAnimationEngine,
    last_frame: (u32, u32),
    last_x: Option<i32>,
}

impl PetRuntime {
    fn new() -> Self {
        Self {
            active_slug: String::new(),
            sheet: None,
            image: None,
            engine: petdex::PetAnimationEngine::new(),
            last_frame: (0, 0),
            last_x: None,
        }
    }

    /// Muat pet aktif dari folder (`""` = blob bawaan). Sheet rusak /
    /// tidak ada → fallback blob (sprite None), jangan crash.
    fn load_active(&mut self, slug: &str) {
        self.active_slug = slug.to_string();
        self.engine = petdex::PetAnimationEngine::new();
        self.last_frame = (0, 0);
        self.last_x = None;
        if slug.is_empty() {
            self.sheet = None;
            self.image = None;
            return;
        }
        match petdex::load_sheet(slug) {
            Ok(sheet) => {
                let img = slint::Image::from_rgba8(
                    slint::SharedPixelBuffer::<slint::Rgba8Pixel>::clone_from_slice(
                        &sheet.rgba,
                        sheet.width,
                        sheet.height,
                    ),
                );
                self.image = Some(img);
                self.sheet = Some(sheet);
            }
            Err(e) => {
                eprintln!("PetDex: sheet '{slug}' gagal dimuat ({e}) — pakai blob bawaan.");
                self.sheet = None;
                self.image = None;
            }
        }
    }
}

/// Terapkan pet aktif ke window bar (dipanggil saat bar dibuka).
/// Mode pet + sprite ada → tampilkan sprite; selebihnya blob.
fn apply_pet_to_bar(w: &DynamicBarWindow, runtime: &PetRuntime, is_pet_mode: bool) {
    if !is_pet_mode {
        w.set_pet_sprite_active(false);
        return;
    }
    if let (Some(sheet), Some(img)) = (&runtime.sheet, &runtime.image) {
        // Satu frame tampil setinggi pill pet (84px); lebar ikut
        // rasio frame asli (192×208 → ~77px).
        let frame_h = 84.0f32;
        let frame_w = frame_h * sheet.frame_w as f32 / sheet.frame_h as f32;
        w.set_pet_sprite(img.clone());
        w.set_pet_sprite_active(true);
        w.set_pet_frame_w(frame_w);
        w.set_pet_frame_h(frame_h);
        w.set_pet_sheet_cols(petdex::ATLAS_COLS as i32);
        w.set_pet_sheet_rows(sheet.rows as i32);
        let f = runtime.engine.current_frame();
        w.set_pet_frame_row(f.row as i32);
        w.set_pet_frame_col(f.col as i32);
        w.set_pet_sprite_opacity(1.0);
    } else {
        w.set_pet_sprite_active(false);
    }
}

/// Dorong daftar pet ter-install + pet aktif ke properti AppWindow
/// (ComboBox + daftar di Settings). Index 0 = blob bawaan.
fn refresh_pet_lists(ui: &AppWindow, active_slug: &str) {
    let installed = petdex::list_installed();
    let mut names: Vec<slint::SharedString> = vec![slint::SharedString::from("Blob bawaan")];
    let mut authors: Vec<slint::SharedString> = vec![slint::SharedString::from("")];
    let mut slugs: Vec<slint::SharedString> = vec![slint::SharedString::from("")];
    let mut in_names: Vec<slint::SharedString> = Vec::new();
    let mut in_authors: Vec<slint::SharedString> = Vec::new();
    let mut in_slugs: Vec<slint::SharedString> = Vec::new();
    for p in &installed {
        names.push(slint::SharedString::from(p.display_name.as_str()));
        authors.push(slint::SharedString::from(p.submitted_by.as_str()));
        slugs.push(slint::SharedString::from(p.slug.as_str()));
        in_names.push(slint::SharedString::from(p.display_name.as_str()));
        in_authors.push(slint::SharedString::from(p.submitted_by.as_str()));
        in_slugs.push(slint::SharedString::from(p.slug.as_str()));
    }
    ui.set_app_pet_names(slint::ModelRc::new(slint::VecModel::from(names)));
    ui.set_app_pet_authors(slint::ModelRc::new(slint::VecModel::from(authors)));
    ui.set_app_pet_slugs(slint::ModelRc::new(slint::VecModel::from(slugs)));
    ui.set_app_pet_installed_names(slint::ModelRc::new(slint::VecModel::from(in_names)));
    ui.set_app_pet_installed_authors(slint::ModelRc::new(slint::VecModel::from(in_authors)));
    ui.set_app_pet_installed_slugs(slint::ModelRc::new(slint::VecModel::from(in_slugs)));
    let idx = if active_slug.is_empty() {
        0
    } else {
        installed
            .iter()
            .position(|p| p.slug == active_slug)
            .map(|i| i + 1)
            .unwrap_or(0)
    };
    ui.set_app_pet_active_index(idx as i32);
}

/// Mode Dynamic Island ("pill" | "notch" | "pet") — 3 tampilan
/// (abeng 29 Nov 2026, 06:15):
/// - "pill"  = pill sekarang (bentuk + perilaku lama: pill 150×32,
///   mata maskot, warna pill kustom).
/// - "notch" = Notch ala Aksara (BARU: geometri shoulder NotchFrame
///   + perilaku penuh Aksara — states, panel per mode, notice, glow).
/// - "pet"   = Avatar Pet (tidak berubah).
/// Pemetaan 3 style layzee (abeng 29 Nov 2026, 06:34):
/// layzee "Dynamic Island" (mengambang) ≈ "pill"; layzee "Notch"
/// (flush) ≈ "notch"; layzee "Bubble" (maskot) ≈ "pet".
/// Default = "pill" (dulu default "notch" = pill; nama diganti
/// 29 Nov 2026 — JANGAN ubah default ke "notch" diam-diam).
/// Migrasi: nilai "notch" yang tersimpan SEBELUM update ini artinya
/// pill (dulu "notch" = pill). Karena nilai baru "notch" juga dipakai
/// untuk Aksara, migrasi dibedakan dengan penanda
/// `Settings.Notch.ModeMigrated` ("1" = sudah migrasi).
/// `migrate_notch_mode` mengembalikan (mode_aktif, perlu_tulis_balik).
/// Nilai DB bisa dikutip JSON (warisan C#) — kupas dulu.
fn migrate_notch_mode(stored: Option<&str>, migrated: bool) -> (String, bool) {
    let raw = stored.map(|s| theme::unquote(s)).unwrap_or_default();
    if migrated {
        // Format baru: nilai apa adanya (tak dikenal → pill).
        return match raw.as_str() {
            "pet" => ("pet".to_string(), false),
            "notch" => ("notch".to_string(), false),
            "pill" => ("pill".to_string(), false),
            _ => ("pill".to_string(), false),
        };
    }
    // Belum migrasi: "notch" lama = pill; sisanya sudah benar.
    match raw.as_str() {
        "pet" => ("pet".to_string(), true),
        "pill" => ("pill".to_string(), true),
        _ => ("pill".to_string(), true),
    }
}

#[cfg(test)]
mod notch_mode_tests {
    use super::*;

    #[test]
    fn migrate_notch_mode_old_notch_becomes_pill() {
        // Nilai "notch" lama (sebelum update) = pill; perlu tulis balik.
        assert_eq!(
            migrate_notch_mode(Some("notch"), false),
            ("pill".to_string(), true)
        );
        assert_eq!(
            migrate_notch_mode(Some("\"notch\""), false),
            ("pill".to_string(), true)
        );
        // "pet" lama tetap pet (tapi penanda ditulis).
        assert_eq!(
            migrate_notch_mode(Some("pet"), false),
            ("pet".to_string(), true)
        );
        // Kosong / tak dikenal → pill (default).
        assert_eq!(
            migrate_notch_mode(None, false),
            ("pill".to_string(), true)
        );
        assert_eq!(
            migrate_notch_mode(Some("kaca"), false),
            ("pill".to_string(), true)
        );
    }

    #[test]
    fn migrate_notch_mode_new_notch_stays_notch() {
        // Sesudah migrasi, "notch" = Aksara (tidak ditulis balik).
        assert_eq!(
            migrate_notch_mode(Some("notch"), true),
            ("notch".to_string(), false)
        );
        assert_eq!(
            migrate_notch_mode(Some("pill"), true),
            ("pill".to_string(), false)
        );
        assert_eq!(
            migrate_notch_mode(Some("pet"), true),
            ("pet".to_string(), false)
        );
        assert_eq!(
            migrate_notch_mode(None, true),
            ("pill".to_string(), false)
        );
    }
}

/// Gaya mata maskot yang valid ("nusa" | "baymax" | "bulat") —
/// nilai tak dikenal (termasuk dari DB lama) → "nusa".
/// Nilai DB bisa dikutip JSON (warisan C#) — kupas dulu.
fn valid_eye_style(raw: &str) -> String {
    match theme::unquote(raw).as_str() {
        "baymax" => "baymax".to_string(),
        "bulat" => "bulat".to_string(),
        _ => "nusa".to_string(),
    }
}

/// Warna pill notch dari hex (#RRGGBB) — nilai tak valid → hitam
/// (#000000, default abeng 28 Nov 19:37). Dipakai startup +
/// handler Settings supaya DB kotor tidak pernah merusak pill.
fn valid_pill_color(raw: &str) -> slint::Color {
    match theme::parse_hex_rgb(&theme::unquote(raw)) {
        Some((r, g, b)) => slint::Color::from_rgb_u8(r, g, b),
        None => slint::Color::from_rgb_u8(0, 0, 0),
    }
}

/// Normalisasi hex warna pill ke "#rrggbb" huruf kecil — None bila
/// tak valid (dipakai simpan DB + samakan field hex Settings).
fn normalize_pill_hex(raw: &str) -> Option<String> {
    theme::parse_hex_rgb(&theme::unquote(raw))
        .map(|(r, g, b)| format!("#{:02x}{:02x}{:02x}", r, g, b))
}

/// Gaya radial ("glass" | "hud" | "flat") — nilai tak dikenal → "glass".
fn valid_radial_style(raw: &str) -> String {
    match theme::unquote(raw).as_str() {
        "hud" => "hud".to_string(),
        "flat" => "flat".to_string(),
        // "sakuga" hanya sebagai gaya EFEKTIF saat preset Sakuga
        // aktif (theme.rs::apply_appearance); tidak ditawarkan di
        // picker Settings.
        "sakuga" => "sakuga".to_string(),
        _ => "glass".to_string(),
    }
}

/// Jumlah segmen ring radial (2–8). Mesin geometri
/// (`src/radial_geom.rs`) mendukung 2–12 (ref 8-layout.jpg), tapi satu
/// halaman roda hanya memuat 8 slot (paritas C#) — 9–12 baru terbuka
/// bila slot radial bisa diedit user. Di luar 2–8 → dijepit.
#[cfg(test)]
mod radial_settings_tests {
    use super::*;

    #[test]
    fn valid_radial_style_accepts_known_styles_and_defaults_unknown() {
        assert_eq!(valid_radial_style("glass"), "glass");
        assert_eq!(valid_radial_style("hud"), "hud");
        assert_eq!(valid_radial_style("flat"), "flat");
        assert_eq!(valid_radial_style(""), "glass");
        assert_eq!(valid_radial_style("kaca"), "glass");
        assert_eq!(valid_radial_style("\"hud\""), "hud");
    }

    #[test]
    fn saved_window_size_parses_and_clamps() {
        assert_eq!(parse_saved_window_size("960", "640"), Some((960, 640)));
        assert_eq!(parse_saved_window_size("800.0", "600.0"), Some((800, 600)));
        assert_eq!(parse_saved_window_size("5000", "3000"), Some((3840, 2160)));
        assert_eq!(parse_saved_window_size("600", "100"), Some((600, 500)));
        assert_eq!(parse_saved_window_size("520", "640"), None); // W harus > 520
        assert_eq!(parse_saved_window_size("960", "0"), None);
        assert_eq!(parse_saved_window_size("abc", "640"), None);
        assert_eq!(parse_saved_window_size("960", ""), None);
        assert_eq!(parse_saved_window_size("", ""), None);
    }

    #[test]
    fn saved_window_pos_skips_zero() {
        assert_eq!(parse_saved_window_pos("100", "80"), Some((100, 80)));
        assert_eq!(parse_saved_window_pos("0", "0"), None);
        assert_eq!(parse_saved_window_pos("-50", "100"), Some((-50, 100)));
        assert_eq!(parse_saved_window_pos("x", "80"), None);
    }
}

#[cfg(test)]
mod eye_style_tests {
    use super::*;

    #[test]
    fn valid_eye_style_accepts_known_styles_and_defaults_unknown() {
        assert_eq!(valid_eye_style("nusa"), "nusa");
        assert_eq!(valid_eye_style("baymax"), "baymax");
        assert_eq!(valid_eye_style("bulat"), "bulat");
        assert_eq!(valid_eye_style(""), "nusa");
        assert_eq!(valid_eye_style("kucing"), "nusa");
        // Nilai DB warisan C# yang dikutip JSON.
        assert_eq!(valid_eye_style("\"baymax\""), "baymax");
    }

    #[test]
    fn valid_pill_color_parses_hex_and_defaults_invalid_to_black() {
        use slint::Color;
        assert_eq!(valid_pill_color("#3b82f6"), Color::from_rgb_u8(0x3b, 0x82, 0xf6));
        assert_eq!(valid_pill_color("ffffff"), Color::from_rgb_u8(255, 255, 255));
        assert_eq!(valid_pill_color("#000000"), Color::from_rgb_u8(0, 0, 0));
        // Nilai tak valid → hitam (bukan panic / warna sembarang).
        assert_eq!(valid_pill_color(""), Color::from_rgb_u8(0, 0, 0));
        assert_eq!(valid_pill_color("#zzz"), Color::from_rgb_u8(0, 0, 0));
        assert_eq!(valid_pill_color("#12345"), Color::from_rgb_u8(0, 0, 0));
        // Nilai DB warisan C# yang dikutip JSON.
        assert_eq!(
            valid_pill_color("\"#f97316\""),
            Color::from_rgb_u8(0xf9, 0x73, 0x16)
        );
        assert_eq!(normalize_pill_hex("#3B82F6"), Some("#3b82f6".to_string()));
        assert_eq!(normalize_pill_hex("  #FFFFFF "), Some("#ffffff".to_string()));
        assert_eq!(normalize_pill_hex("bukan-warna"), None);
    }
}

/// bisa di-drag + wander sendiri. Angka diisi dari properti
/// AppWindow (sumber yang sama dengan widget dashboard) +
/// notifikasi dari BarStore. Pola buka-ulang sama seperti
/// ToolboxWindow: hide->show reuse tidak andal, jadi window
/// yang sudah ditutup selalu dibuat baru.
fn open_dynamic_bar_window(
    cell: &std::rc::Rc<std::cell::RefCell<Option<DynamicBarWindow>>>,
    visible: &std::rc::Rc<std::cell::Cell<bool>>,
    ui_weak: &slint::Weak<AppWindow>,
    bar_store: &BarStore,
    db: &Option<Arc<Mutex<DatabaseService>>>,
    pet_last_drag: &Arc<Mutex<Instant>>,
    pet_runtime: &std::rc::Rc<std::cell::RefCell<PetRuntime>>,
) {
    let mut opt = cell.borrow_mut();
    // Buka-ulang setelah tutup selalu buat window baru (alasan sama
    // seperti SpreadsheetWindow/ToolboxWindow).
    if !visible.get() {
        *opt = None;
    }
    if opt.is_none() {
        if let Ok(w) = DynamicBarWindow::new() {
            // Tutup (klik kanan di bar): simpan posisi, hide, tandai
            // tidak tampil, persist + sinkronkan toggle flyout.
            // Window TIDAK di-drop di sini (callback milik window
            // yang sedang berjalan) — di-drop saat buka berikutnya.
            let w_weak = w.as_weak();
            let vis_close = visible.clone();
            let db_close = db.clone();
            let ui_weak_close = ui_weak.clone();
            w.on_close_window(move || {
                vis_close.set(false);
                if let Some(w) = w_weak.upgrade() {
                    save_bar_position(w.window(), &db_close);
                    let _ = w.hide();
                }
                if let Some(ref db_mutex) = db_close {
                    if let Ok(mut guard) = db_mutex.lock() {
                        let _ = guard.set("Settings.DynamicBar.Visible", "false", "Bool");
                    }
                }
                if let Some(ui) = ui_weak_close.upgrade() {
                    ui.set_app_dynamic_bar_visible(false);
                }
            });
            // Drag bar (hanya mode pet yang menggerakkan window —
            // .slint sudah membatasi drag ke mode pet). Panel yang
            // sedang mengembang ditahan di dalam LAYAR supaya
            // tidak keluar layar (dulu: di dalam window utama —
            // diubah 27 Nov 2026, pet melayang di atas semua
            // window, bukan di dalam window BMachine); pet yang
            // mengecil bebas di-drag ke mana saja. (Dalam praktik
            // drag selalu mulai dari panel mengembang — hover
            // mengembang sebelum mousedown.)
            let w_weak2 = w.as_weak();
            let ui_weak_move = ui_weak.clone();
            w.on_move_window(move |dx, dy| {
                if let Some(w) = w_weak2.upgrade() {
                    let scale = w.window().scale_factor();
                    let pos = w.window().position();
                    let mut nx = pos.x + (dx * scale) as i32;
                    let mut ny = pos.y + (dy * scale) as i32;
                    if w.get_expanded() {
                        let size = w.window().size();
                        let (bx0, by0, bx1, by1) = match screen_size() {
                            Some((sw, sh)) => (0, 0, sw, sh),
                            None => match ui_weak_move.upgrade() {
                                Some(ui) => {
                                    let win = ui.window();
                                    let mpos = win.position();
                                    let msize = win.size();
                                    (
                                        mpos.x,
                                        mpos.y,
                                        mpos.x + msize.width as i32,
                                        mpos.y + msize.height as i32,
                                    )
                                }
                                None => (pos.x, pos.y, pos.x, pos.y),
                            },
                        };
                        nx = nx.clamp(bx0, (bx1 - size.width as i32).max(bx0));
                        ny = ny.clamp(by0, (by1 - size.height as i32).max(by0));
                    }
                    w.window()
                        .set_position(slint::PhysicalPosition::new(nx, ny));
                }
            });
            // Posisi pet sebelum panel mengembang — dipakai
            // mengembalikan pet ke tempat semula saat panel
            // mengecil. Dibatalkan (None) bila user men-drag
            // saat panel terbuka: pet tetap di tempat di-drop.
            let pet_pos_before_expand: std::rc::Rc<std::cell::RefCell<Option<(i32, i32)>>> =
                std::rc::Rc::new(std::cell::RefCell::new(None));
            // Simpan posisi saat drag selesai + catat waktu drag
            // terakhir (pet tidak wander 5 detik setelah di-drag).
            let w_weak3 = w.as_weak();
            let db_save = db.clone();
            let drag_stamp = pet_last_drag.clone();
            let pet_pos_drag = pet_pos_before_expand.clone();
            w.on_save_position(move || {
                if let Ok(mut t) = drag_stamp.lock() {
                    *t = Instant::now();
                }
                // Drag saat panel terbuka = posisi baru pet;
                // jangan kembalikan ke posisi sebelum mengembang.
                *pet_pos_drag.borrow_mut() = None;
                if let Some(w) = w_weak3.upgrade() {
                    save_bar_position(w.window(), &db_save);
                }
            });
            // Notch mengembang/mengecil mengubah lebar window
            // (150 <-> 560) sementara tepi kiri OS diam — pusatkan
            // ulang secara horizontal bila mode notch. Mode pet:
            // panel 560×~420 mengembang dari posisi pet — tahan
            // di dalam window utama supaya tidak keluar layar,
            // lalu kembalikan pet saat mengecil lagi.
            let w_weak_exp = w.as_weak();
            let ui_weak_exp = ui_weak.clone();
            let pet_pos_exp = pet_pos_before_expand.clone();
            w.on_expanded_changed(move |expanded| {
                let Some(w) = w_weak_exp.upgrade() else {
                    return;
                };
                let Some(ui) = ui_weak_exp.upgrade() else {
                    return;
                };
                // Notch/Pill: recenter ditangani morph-follow
                // (island-size-changed → recenter_notch_live tiap
                // 16ms selama morph) — jangan recenter di sini
                // dengan lebar hardcode (dulu 560/150, kini island
                // 170–564px tergantung halaman). Pet bebas
                // (free-floating) — jangan recenter, tapi tahan
                // panel di dalam layar saat mengembang.
                if ui.get_app_notch_mode().as_str() != "pet" {
                    return;
                }
                if expanded {
                    let pos = w.window().position();
                    *pet_pos_exp.borrow_mut() = Some((pos.x, pos.y));
                    let win = ui.window();
                    let scale = win.scale_factor();
                    // Panel pet maks 520×260 (Lyrics 520 lebar,
                    // Dashboard 260 tinggi) — clamp konservatif
                    // supaya panel tidak pernah keluar LAYAR (dulu
                    // 560×420 untuk panel pill lama).
                    let pw = (520f32 * scale) as i32;
                    let ph = (260f32 * scale) as i32;
                    let (bx0, by0, bx1, by1) = match screen_size() {
                        Some((sw, sh)) => (0, 0, sw, sh),
                        None => {
                            let mpos = win.position();
                            let msize = win.size();
                            (
                                mpos.x,
                                mpos.y,
                                mpos.x + msize.width as i32,
                                mpos.y + msize.height as i32,
                            )
                        }
                    };
                    let nx = pos.x.clamp(bx0, (bx1 - pw).max(bx0));
                    let ny = pos.y.clamp(by0, (by1 - ph).max(by0));
                    if nx != pos.x || ny != pos.y {
                        w.window()
                            .set_position(slint::PhysicalPosition::new(nx, ny));
                    }
                } else if let Some((px, py)) = *pet_pos_exp.borrow() {
                    w.window()
                        .set_position(slint::PhysicalPosition::new(px, py));
                }
            });
            // ---- Island Notch (Aksara) — morph-follow + aksi ----
            // Morph-follow (§6): lebar window dianimasikan Slint
            // 260ms (ReferenceEase); x harus mengikuti lebar yang
            // sedang berjalan supaya island tetap di tengah (bukan
            // tumbuh ke kanan). Timer 16ms selama ~320ms.
            let morph_follow_cell: std::rc::Rc<
                std::cell::RefCell<Option<slint::Timer>>,
            > = std::rc::Rc::new(std::cell::RefCell::new(None));
            let morph_stop_cell: std::rc::Rc<
                std::cell::RefCell<Option<slint::Timer>>,
            > = std::rc::Rc::new(std::cell::RefCell::new(None));
            {
                let follow_cell = morph_follow_cell.clone();
                let stop_cell = morph_stop_cell.clone();
                let w_weak_island = w.as_weak();
                w.on_island_size_changed(move || {
                    // Pet bebas (free-floating): JANGAN recenter —
                    // panel mengembang dari posisi pet (di-clamp
                    // on_expanded_changed), bukan ditarik ke tengah
                    // layar. Notch/Pill: recenter tiap 16ms.
                    if let Some(w) = w_weak_island.upgrade() {
                        if w.get_bar_mode().as_str() == "pet" {
                            return;
                        }
                    } else {
                        return;
                    }
                    // Hentikan follow lama (bila ada), mulai baru.
                    *follow_cell.borrow_mut() = None;
                    *stop_cell.borrow_mut() = None;
                    let timer = slint::Timer::default();
                    let w_weak_f = w_weak_island.clone();
                    timer.start(
                        slint::TimerMode::Repeated,
                        std::time::Duration::from_millis(16),
                        move || {
                            if let Some(w) = w_weak_f.upgrade() {
                                recenter_notch_live(&w);
                            }
                        },
                    );
                    *follow_cell.borrow_mut() = Some(timer);
                    // Berhenti setelah ~320ms (morph 260ms + margin).
                    let stop_timer = slint::Timer::default();
                    let follow_cell_s = follow_cell.clone();
                    stop_timer.start(
                        slint::TimerMode::SingleShot,
                        std::time::Duration::from_millis(320),
                        move || {
                            *follow_cell_s.borrow_mut() = None;
                        },
                    );
                    *stop_cell.borrow_mut() = Some(stop_timer);
                    // Recenter langsung (lebar target) juga.
                    if let Some(w) = w_weak_island.upgrade() {
                        recenter_notch_live(&w);
                    }
                });
            }
            // Aksi Focus (Pomodoro).
            {
                let store_f = bar_store.clone();
                let db_f = db.clone();
                let w_weak_f = w.as_weak();
                w.on_notch_focus_start_pause(move || {
                    let mut push = false;
                    if let Ok(mut st) = store_f.lock() {
                        st.focus.start_pause();
                        push = true;
                    }
                    if push {
                        if let Some(w) = w_weak_f.upgrade() {
                            if let Ok(st) = store_f.lock() {
                                let (clock, date) = notch_state::clock_and_date();
                                let battery = notch_state::battery_pct().unwrap_or(-1);
                                push_notch_to_bar(&w, &st, &clock, &date, battery);
                            }
                        }
                    }
                    let _ = db_f;
                });
                let store_fm = bar_store.clone();
                let w_weak_fm = w.as_weak();
                w.on_notch_focus_set_mode(move |mode| {
                    if let Ok(mut st) = store_fm.lock() {
                        st.focus.set_mode(mode.as_str());
                    }
                    if let Some(w) = w_weak_fm.upgrade() {
                        if let Ok(st) = store_fm.lock() {
                            let (clock, date) = notch_state::clock_and_date();
                            let battery = notch_state::battery_pct().unwrap_or(-1);
                            push_notch_to_bar(&w, &st, &clock, &date, battery);
                        }
                    }
                });
                let store_fr = bar_store.clone();
                let w_weak_fr = w.as_weak();
                w.on_notch_focus_reset(move || {
                    if let Ok(mut st) = store_fr.lock() {
                        st.focus.reset();
                    }
                    if let Some(w) = w_weak_fr.upgrade() {
                        if let Ok(st) = store_fr.lock() {
                            let (clock, date) = notch_state::clock_and_date();
                            let battery = notch_state::battery_pct().unwrap_or(-1);
                            push_notch_to_bar(&w, &st, &clock, &date, battery);
                        }
                    }
                });
            }
            // Aksi Water.
            {
                let store_w = bar_store.clone();
                let db_w = db.clone();
                let w_weak_w = w.as_weak();
                w.on_notch_water_drink(move || {
                    if let Ok(mut st) = store_w.lock() {
                        st.water.drink();
                        save_notch_water(&db_w, &st.water);
                    }
                    if let Some(w) = w_weak_w.upgrade() {
                        if let Ok(st) = store_w.lock() {
                            let (clock, date) = notch_state::clock_and_date();
                            let battery = notch_state::battery_pct().unwrap_or(-1);
                            push_notch_to_bar(&w, &st, &clock, &date, battery);
                        }
                    }
                });
                let store_ws = bar_store.clone();
                let db_ws = db.clone();
                let w_weak_ws = w.as_weak();
                w.on_notch_water_save_settings(move |goal, serving, reminder| {
                    if let Ok(mut st) = store_ws.lock() {
                        st.water.goal_ml = goal.clamp(250, 10_000);
                        st.water.serving_ml = serving.clamp(50, 1_000);
                        st.water.reminder_min = reminder.clamp(15, 180);
                        save_notch_water(&db_ws, &st.water);
                    }
                    if let Some(w) = w_weak_ws.upgrade() {
                        if let Ok(st) = store_ws.lock() {
                            let (clock, date) = notch_state::clock_and_date();
                            let battery = notch_state::battery_pct().unwrap_or(-1);
                            push_notch_to_bar(&w, &st, &clock, &date, battery);
                        }
                    }
                });
            }
            // Aksi Todo.
            {
                let store_t = bar_store.clone();
                let db_t = db.clone();
                let w_weak_t = w.as_weak();
                let refresh = move || {
                    if let Some(w) = w_weak_t.upgrade() {
                        if let Ok(st) = store_t.lock() {
                            let (clock, date) = notch_state::clock_and_date();
                            let battery = notch_state::battery_pct().unwrap_or(-1);
                            push_notch_to_bar(&w, &st, &clock, &date, battery);
                        }
                    }
                };
                let store_ta = bar_store.clone();
                let db_ta = db.clone();
                let refresh_a = refresh.clone();
                w.on_notch_todo_add(move |text| {
                    let text = text.trim().to_string();
                    if text.is_empty() {
                        return;
                    }
                    if let Ok(mut st) = store_ta.lock() {
                        st.todo.items.push(notch_state::TodoItem::new(text));
                        save_notch_todo(&db_ta, &st.todo);
                    }
                    refresh_a();
                });
                let store_tt = bar_store.clone();
                let db_tt = db.clone();
                let refresh_tt = refresh.clone();
                w.on_notch_todo_toggle(move |idx| {
                    let idx = idx as usize;
                    if let Ok(mut st) = store_tt.lock() {
                        if idx < st.todo.items.len() {
                            st.todo.items[idx].done = !st.todo.items[idx].done;
                            save_notch_todo(&db_tt, &st.todo);
                        }
                    }
                    refresh_tt();
                });
                let store_te = bar_store.clone();
                let db_te = db.clone();
                let refresh_te = refresh.clone();
                w.on_notch_todo_edit(move |idx, text| {
                    let idx = idx as usize;
                    let text = text.trim().to_string();
                    if text.is_empty() {
                        return;
                    }
                    if let Ok(mut st) = store_te.lock() {
                        if idx < st.todo.items.len() {
                            st.todo.items[idx].text = text;
                            save_notch_todo(&db_te, &st.todo);
                        }
                    }
                    refresh_te();
                });
                let store_td = bar_store.clone();
                let db_td = db.clone();
                let refresh_td = refresh.clone();
                w.on_notch_todo_delete(move |idx| {
                    let idx = idx as usize;
                    if let Ok(mut st) = store_td.lock() {
                        if idx < st.todo.items.len() {
                            st.todo.items.remove(idx);
                            save_notch_todo(&db_td, &st.todo);
                        }
                    }
                    refresh_td();
                });
            }
            // Aksi Shelf.
            {
                let store_s = bar_store.clone();
                let db_s = db.clone();
                let w_weak_s = w.as_weak();
                let refresh_s = move || {
                    if let Some(w) = w_weak_s.upgrade() {
                        if let Ok(st) = store_s.lock() {
                            let (clock, date) = notch_state::clock_and_date();
                            let battery = notch_state::battery_pct().unwrap_or(-1);
                            push_notch_to_bar(&w, &st, &clock, &date, battery);
                        }
                    }
                };
                let store_sa = bar_store.clone();
                let db_sa = db.clone();
                let refresh_sa = refresh_s.clone();
                w.on_notch_shelf_add(move || {
                    // File picker OS (platform::pick_file: PowerShell
                    // di Windows, zenity/kdialog di Linux). Folder
                    // belum bisa dipilih lewat picker (batas).
                    if let platform::PickResult::Picked(path) =
                        platform::pick_file("Tambah ke Shelf", "All Files (*.*)|*.*")
                    {
                        if let Ok(mut st) = store_sa.lock() {
                            st.shelf.add(path);
                            save_notch_shelf(&db_sa, &st.shelf);
                        }
                        refresh_sa();
                    }
                });
                let store_so = bar_store.clone();
                let w_weak_so = w.as_weak();
                w.on_notch_shelf_open(move |idx| {
                    let idx = idx as usize;
                    let path = if let Ok(st) = store_so.lock() {
                        st.shelf.paths.get(idx).cloned()
                    } else {
                        None
                    };
                    if let Some(path) = path {
                        open_shelf_path(&path);
                    }
                    let _ = w_weak_so;
                });
                let store_su = bar_store.clone();
                let db_su = db.clone();
                let refresh_su = refresh_s.clone();
                w.on_notch_shelf_unpin(move |idx| {
                    let idx = idx as usize;
                    if let Ok(mut st) = store_su.lock() {
                        st.shelf.remove(idx);
                        save_notch_shelf(&db_su, &st.shelf);
                    }
                    refresh_su();
                });
                let store_sc = bar_store.clone();
                let db_sc = db.clone();
                let refresh_sc = refresh_s.clone();
                w.on_notch_shelf_clear(move || {
                    if let Ok(mut st) = store_sc.lock() {
                        st.shelf.clear();
                        save_notch_shelf(&db_sc, &st.shelf);
                    }
                    refresh_sc();
                });
            }
            *opt = Some(w);
        }
    }
    if let Some(w) = opt.as_ref() {
        // Mode dari AppWindow (sumber kebenaran; Settings
        // mengikat ke properti yang sama).
        let mode = ui_weak
            .upgrade()
            .map(|ui| ui.get_app_notch_mode().to_string())
            .unwrap_or_else(|| "pill".to_string());
        w.set_bar_mode(slint::SharedString::from(mode.as_str()));
        // Gaya mata dari AppWindow (sumber kebenaran; Settings
        // mengikat ke properti yang sama) — berlaku live ke
        // window bar yang sedang tampil.
        if let Some(ui) = ui_weak.upgrade() {
            w.set_eye_style(slint::SharedString::from(valid_eye_style(
                &ui.get_app_notch_eye_style(),
            )));
            // Warna pill kustom dari AppWindow (sumber kebenaran) —
            // berlaku live ke window bar yang sedang tampil.
            w.set_pill_color(ui.get_app_notch_pill_color());
        }
        // Posisi: mode pet = simpanan dulu (default tengah atas
        // LAYAR, y=60); mode "notch" (Aksara) SELALU tengah atas
        // LAYAR, y=0 (menempel tepi atas — sesuai spek Aksara);
        // mode "pill" tengah atas LAYAR, y=PILL_TOP_MARGIN_LOGICAL
        // (mengambang seperti Dynamic Island iPhone — keputusan
        // abeng 29 Nov 2026: pill jangan terlalu nempel ke atas).
        // Posisi simpanan lama dari pill 560px sengaja diabaikan
        // supaya notch/pill kembali ke tengah.
        // Fallback bila ukuran layar tak terbaca: tengah window
        // utama (perilaku lama).
        let scale = w.window().scale_factor();
        if mode == "pet" {
            if let Some((x, y)) = read_bar_position(db) {
                w.window().set_position(slint::PhysicalPosition::new(
                    ((x.max(0)) as f32 * scale) as i32,
                    ((y.max(0)) as f32 * scale) as i32,
                ));
            } else if let Some(ui) = ui_weak.upgrade() {
                let bw = (84f32 * scale) as i32;
                let cy = (60f32 * scale) as i32;
                let cx = match screen_size() {
                    Some((sw, _)) => centered_x(sw, bw),
                    None => {
                        let win = ui.window();
                        let pos = win.position();
                        let size = win.size();
                        (pos.x + (size.width as i32 - bw) / 2).max(0)
                    }
                };
                w.window()
                    .set_position(slint::PhysicalPosition::new(cx, cy.max(0)));
            }
        } else if let Some(ui) = ui_weak.upgrade() {
            let bw = (150f32 * scale) as i32;
            let cx = match screen_size() {
                Some((sw, _)) => centered_x(sw, bw),
                None => {
                    let win = ui.window();
                    let pos = win.position();
                    let size = win.size();
                    (pos.x + (size.width as i32 - bw) / 2).max(0)
                }
            };
            // Pill mengambang (margin atas), Notch menempel (y=0).
            let cy = if mode == "pill" {
                (PILL_TOP_MARGIN_LOGICAL * scale) as i32
            } else {
                0
            };
            w.window()
                .set_position(slint::PhysicalPosition::new(cx, cy));
        }
        // Tema disalin eksplisit (tiap window OS punya instance
        // Design sendiri).
        if let Some(ui) = ui_weak.upgrade() {
            theme::sync_design_to_bar(&ui, w);
        }
        // Island Notch (Aksara): ReduceMotion + warna glow
        // EFEKTIF dari AppWindow (Sakuga → cyan; selain itu nilai
        // user dari DB — lihat theme::apply_appearance), lalu
        // dorong state island (jam, Focus, Water, Todo, Shelf)
        // ke properti window bar.
        if let Some(ui) = ui_weak.upgrade() {
            w.set_notch_reduce_motion(ui.get_app_notch_reduce_motion());
            w.set_notch_glow_color(ui.get_app_notch_glow_color());
        }
        if let Ok(st) = bar_store.lock() {
            let (clock, date) = notch_state::clock_and_date();
            let battery = notch_state::battery_pct().unwrap_or(-1);
            push_notch_to_bar(w, &st, &clock, &date, battery);
        }
        // Pet PetDex aktif (mode pet): tampilkan sprite; mode
        // notch / blob → wajah blob biasa.
        {
            let rt = pet_runtime.borrow();
            apply_pet_to_bar(w, &rt, mode == "pet");
        }
        // Hide + show = naik ke depan (Slint tidak punya Activate).
        let _ = w.hide();
        let _ = w.show();
        // Windows: sembunyikan dari taskbar (PR #1 abeng 30 Nov —
        // taskbar menampilkan "BMachine — Dynamic Bar" terpisah).
        // Judul harus sama dengan `title` DynamicBarWindow di
        // ui/windows.slint. Bar dibuat baru tiap buka, jadi gaya
        // diterapkan tiap buka (bukan sekali saat startup).
        let _ = hide_window_from_taskbar("BMachine — Dynamic Bar");
        visible.set(true);
        if let Some(db_mutex) = db {
            if let Ok(mut guard) = db_mutex.lock() {
                let _ = guard.set("Settings.DynamicBar.Visible", "true", "Bool");
            }
        }
        if let Some(ui) = ui_weak.upgrade() {
            ui.set_app_dynamic_bar_visible(true);
        }
        // Test hook notice (verifikasi Linux; tidak ada SMTC):
        // BMACHINE_NOTCH_NOTICE_TEST=play → notice playback 2s
        // setelah bar dibuka; =device → notice device (charging).
        // Hanya untuk pengujian — tidak dipakai di produksi.
        if let Ok(kind) = std::env::var("BMACHINE_NOTCH_NOTICE_TEST") {
            if !kind.is_empty() {
                let w_weak_hook = w.as_weak();
                let kind_hook = kind.clone();
                let hook_timer = slint::Timer::default();
                hook_timer.start(
                    slint::TimerMode::SingleShot,
                    std::time::Duration::from_secs(2),
                    move || {
                        let Some(w) = w_weak_hook.upgrade() else {
                            return;
                        };
                        if kind_hook == "device" {
                            w.set_notch_device_kind(slint::SharedString::from("charging"));
                            w.set_notch_device_title(slint::SharedString::from("Charging"));
                            w.set_notch_device_sub(slint::SharedString::from(
                                "Charger connected",
                            ));
                            w.set_notch_device_value(slint::SharedString::from("70%"));
                            let cur = w.get_notch_device_trigger();
                            w.set_notch_device_trigger(cur + 1);
                        } else {
                            w.set_notch_playback_kind(slint::SharedString::from("play"));
                            w.set_notch_playback_title(slint::SharedString::from("Paper Sky"));
                            w.set_notch_playback_player(slint::SharedString::from("Spotify"));
                            let cur = w.get_notch_playback_trigger();
                            w.set_notch_playback_trigger(cur + 1);
                        }
                    },
                );
                // Simpan supaya tidak langsung mati (drop = stop).
                std::mem::forget(hook_timer);
            }
        }
    }
}

/// Ukuran layar (physical px) via `rdev::display_size()` —
/// SUDAH ada sebagai dependensi (dipakai hotkey global), jadi tanpa
/// crate baru dan build offline tetap jalan.
/// Windows = monitor utama (`GetSystemMetrics` SM_CXSCREEN /
/// SM_CYSCREEN); Linux = ukuran display X (bounding box virtual
/// bila multi-monitor — RandR per-monitor belum dipakai, jadi di
/// Linux multi-monitor "tengah layar" = tengah bounding box virtual;
/// lihat "Masih terbuka" di PERUBAHAN.md).
/// None bila display tidak bisa dibaca — pemanggil fallback ke
/// tengah window utama (perilaku lama sebelum 27 Nov 2026).
fn screen_size() -> Option<(i32, i32)> {
    let (w, h) = rdev::display_size().ok()?;
    if w == 0 || h == 0 || w > i32::MAX as u64 || h > i32::MAX as u64 {
        return None;
    }
    Some((w as i32, h as i32))
}

/// x agar bar selebar `bar_w` terpusat di wadah selebar
/// `container_w` (physical px); clamp >= 0 bila bar lebih lebar
/// dari wadah.
fn centered_x(container_w: i32, bar_w: i32) -> i32 {
    ((container_w - bar_w) / 2).max(0)
}

#[cfg(test)]
mod screen_center_tests {
    use super::*;

    #[test]
    fn centered_x_puts_bar_in_middle_of_screen() {
        // Layar Xvfb 1280×800: notch 150 → x=565, panel 560 → 360,
        // pet 84 → 598 (pusat 640 di semua lebar).
        assert_eq!(centered_x(1280, 150), 565);
        assert_eq!(centered_x(1280, 560), 360);
        assert_eq!(centered_x(1280, 84), 598);
        assert_eq!(centered_x(1920, 150), 885);
        // Bar lebih lebar dari layar → clamp 0, bukan negatif.
        assert_eq!(centered_x(100, 150), 0);
        assert_eq!(centered_x(0, 150), 0);
    }

    #[test]
    fn screen_size_returns_something_sane_when_display_exists() {
        // Di CI tanpa display boleh None; bila ada, harus > 0.
        if let Some((w, h)) = screen_size() {
            assert!(w > 0 && h > 0);
        }
    }
}

/// Pusatkan window bar ke tengah layar berdasarkan LEBAR SAAT INI
/// (dipakai morph-follow Notch: lebar window sedang dianimasikan
/// Slint 260ms, jadi x harus mengikuti lebar yang sedang berjalan,
/// bukan lebar target — kalau tidak island tumbuh ke kanan).
/// (Dulu ada `recenter_notch` dengan lebar hardcode 560/150 —
/// dihapus 29 Nov 2026 saat island disatukan: lebar island kini
/// 84–564px tergantung mode + halaman, jadi hanya lebar saat ini
/// yang benar.)
fn recenter_notch_live(w: &DynamicBarWindow) {
    let size = w.window().size();
    let bw = size.width as i32;
    let cx = match screen_size() {
        Some((sw, _)) => centered_x(sw, bw),
        None => w.window().position().x,
    };
    let cur = w.window().position();
    w.window()
        .set_position(slint::PhysicalPosition::new(cx, cur.y));
}

/// Buka path Shelf dengan aplikasi OS (shell execute): file dibuka
/// aplikasi default, folder dibuka file manager.
fn open_shelf_path(path: &str) {
    #[cfg(target_os = "windows")]
    {
        let _ = std::process::Command::new("explorer").arg(path).spawn();
    }
    #[cfg(target_os = "linux")]
    {
        let _ = std::process::Command::new("xdg-open").arg(path).spawn();
    }
    #[cfg(not(any(target_os = "windows", target_os = "linux")))]
    {
        let _ = path;
    }
}

/// Sembunyikan Dynamic Bar (dari flyout profil / toggle):
/// simpan posisi, hide, persist + sinkronkan toggle. Window
/// di-drop saat buka berikutnya (pola yang sama dengan close).
fn hide_dynamic_bar_window(
    cell: &std::rc::Rc<std::cell::RefCell<Option<DynamicBarWindow>>>,
    visible: &std::rc::Rc<std::cell::Cell<bool>>,
    ui_weak: &slint::Weak<AppWindow>,
    db: &Option<Arc<Mutex<DatabaseService>>>,
) {
    if let Some(w) = cell.borrow().as_ref() {
        save_bar_position(w.window(), db);
        let _ = w.hide();
    }
    visible.set(false);
    if let Some(db_mutex) = db {
        if let Ok(mut guard) = db_mutex.lock() {
            let _ = guard.set("Settings.DynamicBar.Visible", "false", "Bool");
        }
    }
    if let Some(ui) = ui_weak.upgrade() {
        ui.set_app_dynamic_bar_visible(false);
    }
}

/// Sinkronkan token Design ke Dynamic Bar bila sedang tampil
/// (dipakai handler tema + timer sinkronisasi — lihat
/// theme::sync_design_to_bar).
fn sync_bar_theme(ui: &AppWindow, cell: &std::rc::Rc<std::cell::RefCell<Option<DynamicBarWindow>>>) {
    if let Some(w) = cell.borrow().as_ref() {
        theme::sync_design_to_bar(ui, w);
        // Warna pill + glow EFEKTIF (Sakuga → pill pink + glow
        // cyan) ikut tema — tanpa ini bar yang sudah tampil tidak
        // berubah saat ganti tema (29 Nov 2026, Sakuga menyeluruh).
        w.set_pill_color(ui.get_app_notch_pill_color());
        w.set_notch_glow_color(ui.get_app_notch_glow_color());
    }
}

/// Sinkronkan token Design ke window radial bila sudah dibuat
/// (dipakai handler tema — radial punya instance Design sendiri,
/// seperti bar; tanpa ini aksen radial ketinggalan preset).
fn sync_radial_theme(ui: &AppWindow, cell: &std::rc::Rc<std::cell::RefCell<Option<RadialMenuWindow>>>) {
    if let Some(w) = cell.borrow().as_ref() {
        theme::sync_design_to_radial(ui, w);
    }
}

/// Sinkronkan token Design ke panel Tugas terpisah bila sedang tampil
/// (dipakai handler tema — panel punya instance Design sendiri,
/// seperti bar/radial).
fn sync_task_theme(ui: &AppWindow, cell: &std::rc::Rc<std::cell::RefCell<Option<TaskManagerWindow>>>) {
    if let Some(w) = cell.borrow().as_ref() {
        theme::sync_design_to_task(ui, w);
    }
}

/// Sinkronkan token Design ke popup window bila sudah dibuat
/// (dipakai handler tema — popup punya instance Design sendiri,
/// seperti bar/radial).
fn sync_popup_theme(
    ui: &AppWindow,
    list_cell: &PopupListCell,
    flyout_cell: &FlyoutWinCell,
) {
    if let Some(w) = list_cell.borrow().as_ref() {
        theme::sync_design_to_popup_list(ui, w);
    }
    if let Some(w) = flyout_cell.borrow().as_ref() {
        theme::sync_design_to_flyout(ui, w);
    }
}

// ===== Popup window (PR #2) =====
// Dropdown/flyout sebagai OS window terpisah supaya bisa melewati
// batas window utama (Slint 1.19.1 me-render popup di DALAM window
// induk dan meng-clamp ke ukurannya — lihat popup.rs).
// Sel window + state popup yang sedang tampil dibuat sekali di
// main() dan dishare ke callback buka/tutup + drain timer hook.
// `close_popup_windows` = satu-satunya jalan menutup (sembunyikan
// window + bersihkan state + kirim hasil batal ke ComboBox bila
// daftar sedang tampil).
type PopupListCell = std::rc::Rc<std::cell::RefCell<Option<PopupListWindow>>>;
type FlyoutWinCell = std::rc::Rc<std::cell::RefCell<Option<FlyoutWindow>>>;
type ThemeWinCell = std::rc::Rc<std::cell::RefCell<Option<ThemePopupWindow>>>;
type PopupStateCell = std::rc::Rc<std::cell::RefCell<Option<popup::PopupState>>>;

/// Kirim hasil tutup PopupListWindow ke AppWindow (kanal
/// popup-result-*): `index >= 0` = item dipilih, `-1` = batal
/// (Esc / klik-di-luar / toggle). `seq` selalu naik supaya `changed`
/// di ComboBox menembak walau hasil sama dengan sebelumnya.
fn deliver_popup_result(ui: &AppWindow, id: &str, index: i32) {
    ui.set_popup_result_id(slint::SharedString::from(id));
    ui.set_popup_result_index(index);
    ui.set_popup_result_seq(ui.get_popup_result_seq() + 1);
}

/// Sama seperti `deliver_popup_result`, untuk ComboBox di BatchWindow
/// terlepas (host Batch, PR #3): hasil kembali ke BatchWindow,
/// bukan ke AppWindow.
fn deliver_popup_result_batch(batch: &BatchWindow, id: &str, index: i32) {
    batch.set_popup_result_id(slint::SharedString::from(id));
    batch.set_popup_result_index(index);
    batch.set_popup_result_seq(batch.get_popup_result_seq() + 1);
}

/// Sembunyikan semua popup window + bersihkan state + matikan
/// `popup-open`. Mengembalikan state sebelumnya (untuk id/kind/host).
/// TIDAK mengirim hasil ke ComboBox — pemanggil yang memutuskan
/// (batal → `close_popup_windows`, pilih → `deliver_popup_result`).
/// Bila yang ditutup adalah popup tema, matikan juga
/// `theme-popup-open` (border fokus field Theme).
fn hide_popup_windows(
    ui: &AppWindow,
    list_cell: &PopupListCell,
    flyout_cell: &FlyoutWinCell,
    theme_cell: &ThemeWinCell,
    state_cell: &PopupStateCell,
) -> Option<popup::PopupState> {
    let prev = state_cell.borrow_mut().take();
    if let Some(w) = list_cell.borrow().as_ref() {
        let _ = w.hide();
    }
    if let Some(w) = flyout_cell.borrow().as_ref() {
        let _ = w.hide();
    }
    if let Some(w) = theme_cell.borrow().as_ref() {
        let _ = w.hide();
    }
    ui.set_popup_open(false);
    // `show-flyout` = sumber kebenaran AppWindow: matikan supaya
    // `changed show-flyout` tidak memanggil buka lagi. Bila sudah
    // false (tutup dari dalam FlyoutWindow), set ini no-op.
    if matches!(
        prev.as_ref(),
        Some(popup::PopupState { kind: popup::PopupKind::Flyout, .. })
    ) {
        ui.set_show_flyout(false);
    }
    if matches!(
        prev.as_ref(),
        Some(popup::PopupState { kind: popup::PopupKind::Theme, .. })
    ) {
        ui.set_theme_popup_open(false);
    }
    prev
}

/// Tutup popup apa pun yang sedang tampil. Bila daftar ComboBox
/// sedang tampil, kirim hasil batal (-1) supaya `open` ComboBox
/// tidak nyangkut — ke host yang membukanya (AppWindow atau
/// BatchWindow terlepas, PR #3). Idempotent (aman dipanggil saat
/// tidak ada popup).
fn close_popup_windows(
    ui: &AppWindow,
    list_cell: &PopupListCell,
    flyout_cell: &FlyoutWinCell,
    theme_cell: &ThemeWinCell,
    state_cell: &PopupStateCell,
    batch_cell: &BatchWinCell,
) {
    let prev = hide_popup_windows(ui, list_cell, flyout_cell, theme_cell, state_cell);
    if let Some(s) = prev {
        if s.kind == popup::PopupKind::List {
            match s.host {
                popup::PopupHost::App => deliver_popup_result(ui, &s.id, -1),
                popup::PopupHost::Batch => {
                    if let Some(w) = batch_cell.borrow().as_ref() {
                        deliver_popup_result_batch(w, &s.id, -1);
                    }
                }
            }
        }
    }
}

/// Buat PopupListWindow + kaitkan callback pilih/tutup-nya.
/// `selected` = pilih item (kirim index + tutup — ke host yang
/// membukanya, App atau Batch, PR #3); `closed` = Esc
/// dari dalam window (batal).
fn create_popup_list_window(
    ui_weak: &slint::Weak<AppWindow>,
    list_cell: &PopupListCell,
    flyout_cell: &FlyoutWinCell,
    theme_cell: &ThemeWinCell,
    state_cell: &PopupStateCell,
    batch_cell: &BatchWinCell,
) -> Option<PopupListWindow> {
    let w = PopupListWindow::new().ok()?;
    {
        let ui_weak = ui_weak.clone();
        let list_cell = list_cell.clone();
        let flyout_cell = flyout_cell.clone();
        let theme_cell = theme_cell.clone();
        let state_cell = state_cell.clone();
        let batch_cell = batch_cell.clone();
        w.on_selected(move |idx| {
            let Some(ui) = ui_weak.upgrade() else {
                return;
            };
            let prev =
                hide_popup_windows(&ui, &list_cell, &flyout_cell, &theme_cell, &state_cell);
            if let Some(s) = prev {
                match s.host {
                    popup::PopupHost::App => deliver_popup_result(&ui, &s.id, idx),
                    popup::PopupHost::Batch => {
                        if let Some(w) = batch_cell.borrow().as_ref() {
                            deliver_popup_result_batch(w, &s.id, idx);
                        }
                    }
                }
            }
        });
    }
    {
        let ui_weak = ui_weak.clone();
        let list_cell = list_cell.clone();
        let flyout_cell = flyout_cell.clone();
        let theme_cell = theme_cell.clone();
        let state_cell = state_cell.clone();
        let batch_cell = batch_cell.clone();
        w.on_closed(move || {
            let Some(ui) = ui_weak.upgrade() else {
                return;
            };
            close_popup_windows(&ui, &list_cell, &flyout_cell, &theme_cell, &state_cell, &batch_cell);
        });
    }
    Some(w)
}

/// Buat FlyoutWindow + kaitkan callback aksi-nya ke AppWindow
/// (perilaku sama seperti handler lama di dalam AppWindow).
fn create_flyout_window(
    ui_weak: &slint::Weak<AppWindow>,
    list_cell: &PopupListCell,
    flyout_cell: &FlyoutWinCell,
    theme_cell: &ThemeWinCell,
    state_cell: &PopupStateCell,
    batch_cell: &BatchWinCell,
) -> Option<FlyoutWindow> {
    let w = FlyoutWindow::new().ok()?;
    {
        let ui_weak = ui_weak.clone();
        let list_cell = list_cell.clone();
        let flyout_cell = flyout_cell.clone();
        let theme_cell = theme_cell.clone();
        let state_cell = state_cell.clone();
        let batch_cell = batch_cell.clone();
        w.on_close(move || {
            let Some(ui) = ui_weak.upgrade() else {
                return;
            };
            close_popup_windows(&ui, &list_cell, &flyout_cell, &theme_cell, &state_cell, &batch_cell);
        });
    }
    {
        let ui_weak = ui_weak.clone();
        let list_cell = list_cell.clone();
        let flyout_cell = flyout_cell.clone();
        let theme_cell = theme_cell.clone();
        let state_cell = state_cell.clone();
        let batch_cell = batch_cell.clone();
        w.on_open_settings(move || {
            let Some(ui) = ui_weak.upgrade() else {
                return;
            };
            close_popup_windows(&ui, &list_cell, &flyout_cell, &theme_cell, &state_cell, &batch_cell);
            ui.set_overlay_view(slint::SharedString::from("SETTINGS"));
            ui.set_list_category(slint::SharedString::from(""));
            ui.set_selected_card(slint::SharedString::from(""));
        });
    }
    {
        let ui_weak = ui_weak.clone();
        w.on_open_report_bug(move || {
            if let Some(ui) = ui_weak.upgrade() {
                ui.invoke_open_report_bug();
            }
        });
    }
    {
        let ui_weak = ui_weak.clone();
        let list_cell = list_cell.clone();
        let flyout_cell = flyout_cell.clone();
        let theme_cell = theme_cell.clone();
        let state_cell = state_cell.clone();
        let batch_cell = batch_cell.clone();
        w.on_open_update(move || {
            let Some(ui) = ui_weak.upgrade() else {
                return;
            };
            close_popup_windows(&ui, &list_cell, &flyout_cell, &theme_cell, &state_cell, &batch_cell);
            ui.set_dialog_open(slint::SharedString::from("UPDATE"));
        });
    }
    {
        let ui_weak = ui_weak.clone();
        let list_cell = list_cell.clone();
        let flyout_cell = flyout_cell.clone();
        let theme_cell = theme_cell.clone();
        let state_cell = state_cell.clone();
        let batch_cell = batch_cell.clone();
        w.on_open_exit(move || {
            let Some(ui) = ui_weak.upgrade() else {
                return;
            };
            close_popup_windows(&ui, &list_cell, &flyout_cell, &theme_cell, &state_cell, &batch_cell);
            ui.set_dialog_open(slint::SharedString::from("EXIT"));
        });
    }
    {
        let ui_weak = ui_weak.clone();
        w.on_terminal_toggled(move |checked| {
            if let Some(ui) = ui_weak.upgrade() {
                ui.set_show_logpanel(checked);
            }
        });
    }
    {
        let ui_weak = ui_weak.clone();
        w.on_dynamic_bar_toggled(move |checked| {
            if let Some(ui) = ui_weak.upgrade() {
                if checked {
                    ui.invoke_open_dynamic_bar();
                } else {
                    ui.invoke_hide_dynamic_bar();
                }
            }
        });
    }
    Some(w)
}

/// Buka PopupListWindow untuk satu ComboBox. Anchor dalam logical px
/// relatif window utama; posisi akhir (logical layar) dihitung
/// `popup::popup_origin` (flip ke atas bila tidak muat di bawah,
/// clamp ke tepi layar). Bila popup yang sama sudah tampil (klik
/// ulang field), tutup (toggle). Gagal membuat/menampilkan window
/// → kirim hasil batal supaya ComboBox tidak nyangkut `open`.
#[allow(clippy::too_many_arguments)]
fn open_popup_list(
    ui: &AppWindow,
    list_cell: &PopupListCell,
    flyout_cell: &FlyoutWinCell,
    theme_cell: &ThemeWinCell,
    state_cell: &PopupStateCell,
    batch_cell: &BatchWinCell,
    anchor_x: f32,
    anchor_y: f32,
    anchor_w: f32,
    anchor_h: f32,
    id: &str,
    current_index: i32,
) {
    // Toggle: klik ulang field yang sama menutup popup.
    if let Some(s) = state_cell.borrow().as_ref() {
        if s.kind == popup::PopupKind::List
            && s.host == popup::PopupHost::App
            && s.id == id
        {
            close_popup_windows(ui, list_cell, flyout_cell, theme_cell, state_cell, batch_cell);
            return;
        }
    }
    // Satu popup tampil dalam satu waktu — tutup yang lain dulu.
    close_popup_windows(ui, list_cell, flyout_cell, theme_cell, state_cell, batch_cell);
    // Buat ULANG PopupListWindow tiap buka (PR #3, 30 Nov 2026):
    // window dipakai ulang antar buka menahan piksel daftar lama —
    // repeater tidak selalu dicat ulang (terbukti Xvfb: model
    // ["Semua bulan"] tapi tampil "NOVI" dari popup sebelumnya;
    // sekali tampil KOSONG). Pola sama seperti FlyoutWindow saat
    // gaya berubah + CardListWindow tiap buka-ulang. Gagal buat
    // baru = pakai window lama (eager) sebagai fallback.
    if let Some(w) = create_popup_list_window(
        &ui.as_weak(),
        list_cell,
        flyout_cell,
        theme_cell,
        state_cell,
        batch_cell,
    ) {
        *list_cell.borrow_mut() = Some(w);
    }
    let model = ui.get_combo_popup_model();
    let items: Vec<slint::SharedString> = (0..model.row_count())
        .map(|i| model.row_data(i).unwrap_or_default())
        .collect();
    let scale = ui.window().scale_factor();
    let main_pos = ui.window().position();
    if !show_popup_list(
        ui,
        list_cell,
        state_cell,
        popup::PopupHost::App,
        id,
        items,
        current_index,
        (anchor_x, anchor_y, anchor_w, anchor_h),
        (main_pos.x, main_pos.y),
        scale,
    ) {
        deliver_popup_result(ui, id, -1);
    }
}

/// Buka PopupListWindow untuk satu ComboBox di BatchWindow terlepas
/// (PR #3). Sama seperti `open_popup_list`, tapi model dibaca dari
/// BatchWindow, posisi dihitung dari posisi BatchWindow, dan hasil
/// (pilih / batal) kembali ke BatchWindow (host Batch).
#[allow(clippy::too_many_arguments)]
fn open_popup_list_batch(
    ui: &AppWindow,
    batch: &BatchWindow,
    list_cell: &PopupListCell,
    flyout_cell: &FlyoutWinCell,
    theme_cell: &ThemeWinCell,
    state_cell: &PopupStateCell,
    batch_cell: &BatchWinCell,
    anchor_x: f32,
    anchor_y: f32,
    anchor_w: f32,
    anchor_h: f32,
    id: &str,
    current_index: i32,
) {
    // Toggle: klik ulang field yang sama menutup popup.
    if let Some(s) = state_cell.borrow().as_ref() {
        if s.kind == popup::PopupKind::List
            && s.host == popup::PopupHost::Batch
            && s.id == id
        {
            close_popup_windows(ui, list_cell, flyout_cell, theme_cell, state_cell, batch_cell);
            return;
        }
    }
    // Satu popup tampil dalam satu waktu — tutup yang lain dulu.
    close_popup_windows(ui, list_cell, flyout_cell, theme_cell, state_cell, batch_cell);
    // Buat ULANG PopupListWindow tiap buka — alasan sama seperti
    // `open_popup_list` (piksel daftar lama tertinggal di window
    // dipakai ulang, PR #3 30 Nov 2026). Gagal buat baru = pakai
    // window lama sebagai fallback.
    if let Some(w) = create_popup_list_window(
        &ui.as_weak(),
        list_cell,
        flyout_cell,
        theme_cell,
        state_cell,
        batch_cell,
    ) {
        *list_cell.borrow_mut() = Some(w);
    }
    let model = batch.get_combo_popup_model();
    let items: Vec<slint::SharedString> = (0..model.row_count())
        .map(|i| model.row_data(i).unwrap_or_default())
        .collect();
    let scale = batch.window().scale_factor();
    let batch_pos = batch.window().position();
    if !show_popup_list(
        ui,
        list_cell,
        state_cell,
        popup::PopupHost::Batch,
        id,
        items,
        current_index,
        (anchor_x, anchor_y, anchor_w, anchor_h),
        (batch_pos.x, batch_pos.y),
        scale,
    ) {
        deliver_popup_result_batch(batch, id, -1);
    }
}

/// Inti tampil PopupListWindow (dipakai kedua host): hitung posisi
/// dari anchor + ukuran (`popup_origin` — flip ke atas bila tidak
/// muat di bawah, clamp ke tepi layar), isi model, sync tema, show
/// + catat state. Gagal membuat/menampilkan window → false
/// (pemanggil mengirim hasil batal ke host-nya supaya ComboBox
/// tidak nyangkut `open`).
#[allow(clippy::too_many_arguments)]
fn show_popup_list(
    ui: &AppWindow,
    list_cell: &PopupListCell,
    state_cell: &PopupStateCell,
    host: popup::PopupHost,
    id: &str,
    items: Vec<slint::SharedString>,
    current_index: i32,
    anchor: (f32, f32, f32, f32),
    host_pos: (i32, i32),
    scale: f32,
) -> bool {
    let list_borrow = list_cell.borrow();
    let Some(w) = list_borrow.as_ref() else {
        return false;
    };
    let (anchor_x, anchor_y, anchor_w, anchor_h) = anchor;
    let count = items.len().max(1) as f32;
    // Baris 36px (sama dengan row di PopupListWindow .slint);
    // lebar = lebar anchor (min 120px).
    let popup_w = anchor_w.max(120.0);
    let popup_h = count * 36.0;
    let screen = rdev::display_size()
        .map(|(w, h)| (w as u32, h as u32))
        .unwrap_or((1920, 1080));
    let (px, py) = popup::popup_origin(
        (anchor_x, anchor_y, anchor_w, anchor_h),
        (popup_w, popup_h),
        host_pos,
        scale,
        screen,
        true,
    );
    w.set_popup_width(popup_w);
    w.set_current_index(current_index);
    w.set_model(slint::ModelRc::new(slint::VecModel::from(items)));
    theme::sync_design_to_popup_list(ui, w);
    w.window()
        .set_position(slint::PhysicalPosition::new(px, py));
    if w.show().is_err() {
        return false;
    }
    // Windows: sembunyikan dari taskbar (PR #1 abeng 30 Nov — popup
    // PR #2 sempat muncul sebentar di taskbar). Judul harus sama
    // dengan `title` PopupListWindow di ui/main.slint.
    let _ = hide_window_from_taskbar("BMachine — Popup");
    // Paksa repaint penuh sesudah show + posisi: window dipakai ulang
    // antar buka (dan antar ukuran) — tanpa ini piksel dari isi lama
    // bisa tertinggal di area yang tidak dianggap rusak oleh
    // pelacak damage (terlihat saat ganti gaya flyout blob →
    // nav-expand: avatar blob lama menempel di atas menu baru).
    w.window().request_redraw();
    *state_cell.borrow_mut() = Some(popup::PopupState::new(
        popup::PopupKind::List,
        host,
        id,
        (px, py, (popup_w * scale) as i32, (popup_h * scale) as i32),
    ));
    ui.set_popup_open(true);
    true
}

/// Hex `#RRGGBB` → `slint::Color` (fallback hitam bila tidak valid —
/// preset bawaan selalu valid; tema user bisa korup di DB).
fn hex_color(hex: &str) -> slint::Color {
    theme::parse_hex_rgb(hex)
        .map(|(r, g, b)| slint::Color::from_rgb_u8(r, g, b))
        .unwrap_or_else(|| slint::Color::from_rgb_u8(0, 0, 0))
}

/// Bangun model ThemePopupWindow (murni — bisa dites unit):
/// preset bawaan (urutan = `theme::builtin_presets`, sama dengan
/// daftar lama di Settings) + baris "Custom" (warna live saat ini)
/// + tema user dari DB. `selected` = preset aktif; `locked` =
/// Sakuga tanpa lisensi; tema user `deletable`.
fn theme_popup_items_from(
    presets: &[theme::ThemePalette],
    user_themes: &[theme::ThemePalette],
    current_preset: &str,
    sakuga_licensed: bool,
    custom_sw: (slint::Color, slint::Color, slint::Color, slint::Color),
) -> Vec<ThemePopupItem> {
    let mut items: Vec<ThemePopupItem> = presets
        .iter()
        .map(|p| ThemePopupItem {
            id: slint::SharedString::from(p.id.clone()),
            label: slint::SharedString::from(p.name.clone()),
            sw1: hex_color(&p.accent),
            sw2: hex_color(&p.revision),
            sw3: hex_color(&p.bg),
            sw4: hex_color(&p.fg),
            selected: p.id == current_preset,
            locked: theme::is_sakuga_preset(&p.id) && !sakuga_licensed,
            deletable: false,
        })
        .collect();
    items.push(ThemePopupItem {
        id: slint::SharedString::from("custom"),
        label: slint::SharedString::from("Custom"),
        sw1: custom_sw.0,
        sw2: custom_sw.1,
        sw3: custom_sw.2,
        sw4: custom_sw.3,
        selected: current_preset == "custom",
        locked: false,
        deletable: false,
    });
    for t in user_themes {
        items.push(ThemePopupItem {
            id: slint::SharedString::from(t.id.clone()),
            label: slint::SharedString::from(t.name.clone()),
            sw1: hex_color(&t.accent),
            sw2: hex_color(&t.revision),
            sw3: hex_color(&t.bg),
            sw4: hex_color(&t.fg),
            selected: t.id == current_preset,
            locked: false,
            deletable: true,
        });
    }
    items
}

/// Kumpulkan input `theme_popup_items_from` dari AppWindow + DB.
fn theme_popup_items(
    ui: &AppWindow,
    db: &Option<Arc<Mutex<DatabaseService>>>,
) -> Vec<ThemePopupItem> {
    let user_themes: Vec<theme::ThemePalette> = (|| {
        let db_mutex = db.as_ref()?;
        let db_guard = db_mutex.lock().ok()?;
        Some(theme::load_user_themes(&db_guard))
    })()
    .unwrap_or_default();
    let design = Design::get(ui);
    theme_popup_items_from(
        &theme::builtin_presets(),
        &user_themes,
        ui.get_app_theme_preset().as_str(),
        ui.get_app_sakuga_licensed(),
        (
            ui.get_app_accent_color(),
            design.get_cat_revision(),
            ui.get_app_bg_color(),
            ui.get_app_fg_color(),
        ),
    )
}

/// Buat ThemePopupWindow + kaitkan callback-nya.
/// `picked(id, is-user)` = pilih tema: Sakuga terkunci → toast +
/// popup TETAP terbuka (sama seperti daftar lama); selain itu
/// terapkan (pakai handler `apply-theme-preset` / `apply-user-theme`
/// yang sudah ada — termasuk simpan DB + sync tema + burst Sakuga)
/// lalu tutup. `deleted(id)` = hapus tema user lalu bangun ulang
/// model (popup TETAP terbuka). `closed` = Esc dari dalam window.
fn create_theme_popup_window(
    ui_weak: &slint::Weak<AppWindow>,
    list_cell: &PopupListCell,
    flyout_cell: &FlyoutWinCell,
    theme_cell: &ThemeWinCell,
    state_cell: &PopupStateCell,
    batch_cell: &BatchWinCell,
    db: &Option<Arc<Mutex<DatabaseService>>>,
) -> Option<ThemePopupWindow> {
    let w = ThemePopupWindow::new().ok()?;
    {
        let ui_weak = ui_weak.clone();
        let list_cell = list_cell.clone();
        let flyout_cell = flyout_cell.clone();
        let theme_cell = theme_cell.clone();
        let state_cell = state_cell.clone();
        let batch_cell = batch_cell.clone();
        w.on_picked(move |id, is_user| {
            let Some(ui) = ui_weak.upgrade() else {
                return;
            };
            if !is_user
                && theme::is_sakuga_preset(id.as_str())
                && !ui.get_app_sakuga_licensed()
            {
                ui.set_toast(slint::SharedString::from(
                    "Sakuga adalah tema Premium — aktifkan dengan kode lisensi di bawah",
                ));
                return;
            }
            if is_user {
                ui.invoke_apply_user_theme(id);
            } else {
                ui.invoke_apply_theme_preset(id);
            }
            close_popup_windows(&ui, &list_cell, &flyout_cell, &theme_cell, &state_cell, &batch_cell);
        });
    }
    {
        let ui_weak = ui_weak.clone();
        let theme_cell = theme_cell.clone();
        let db_clone = db.clone();
        w.on_deleted(move |id| {
            let Some(ui) = ui_weak.upgrade() else {
                return;
            };
            ui.invoke_delete_user_theme(id);
            // Model dibangun ulang (baris terhapus hilang; bila tema
            // aktif yang dihapus, preset kini "custom") — popup
            // TETAP terbuka supaya bisa hapus beberapa tema.
            if let Some(tw) = theme_cell.borrow().as_ref() {
                tw.set_model(slint::ModelRc::new(slint::VecModel::from(
                    theme_popup_items(&ui, &db_clone),
                )));
            }
        });
    }
    {
        let ui_weak = ui_weak.clone();
        let list_cell = list_cell.clone();
        let flyout_cell = flyout_cell.clone();
        let theme_cell = theme_cell.clone();
        let state_cell = state_cell.clone();
        let batch_cell = batch_cell.clone();
        w.on_closed(move || {
            let Some(ui) = ui_weak.upgrade() else {
                return;
            };
            close_popup_windows(&ui, &list_cell, &flyout_cell, &theme_cell, &state_cell, &batch_cell);
        });
    }
    Some(w)
}

/// Buka ThemePopupWindow di anchor field Theme (logical px relatif
/// window utama). Toggle: klik ulang field saat popup terbuka =
/// tutup. Model dibangun Rust (preset bawaan + Custom + tema user);
/// tinggi dijepit ke layar (Flickable meng-scroll bila tema user
/// banyak). Gagal membuat/menampilkan → `theme-popup-open` dimatikan
/// supaya border fokus field tidak nyangkut.
#[allow(clippy::too_many_arguments)]
fn open_theme_popup(
    ui: &AppWindow,
    list_cell: &PopupListCell,
    flyout_cell: &FlyoutWinCell,
    theme_cell: &ThemeWinCell,
    state_cell: &PopupStateCell,
    batch_cell: &BatchWinCell,
    db: &Option<Arc<Mutex<DatabaseService>>>,
    anchor_x: f32,
    anchor_y: f32,
    anchor_w: f32,
    anchor_h: f32,
) {
    // Toggle: klik ulang field Theme menutup popup.
    if matches!(
        state_cell.borrow().as_ref(),
        Some(popup::PopupState { kind: popup::PopupKind::Theme, .. })
    ) {
        close_popup_windows(ui, list_cell, flyout_cell, theme_cell, state_cell, batch_cell);
        return;
    }
    // Satu popup tampil dalam satu waktu — tutup yang lain dulu.
    close_popup_windows(ui, list_cell, flyout_cell, theme_cell, state_cell, batch_cell);
    // Buat ULANG ThemePopupWindow tiap buka — kelas bug yang sama
    // seperti PopupListWindow (piksel daftar lama tertinggal di
    // window dipakai ulang; pola FlyoutWindow/CardListWindow).
    // Gagal buat baru = pakai window lama sebagai fallback.
    if let Some(w) = create_theme_popup_window(
        &ui.as_weak(),
        list_cell,
        flyout_cell,
        theme_cell,
        state_cell,
        batch_cell,
        db,
    ) {
        *theme_cell.borrow_mut() = Some(w);
    }
    let theme_borrow = theme_cell.borrow();
    let Some(w) = theme_borrow.as_ref() else {
        ui.set_theme_popup_open(false);
        return;
    };
    let items = theme_popup_items(ui, db);
    let count = items.len().max(1) as f32;
    let popup_w = anchor_w.max(200.0);
    // Baris 36px + padding 4px; dijepit ke tinggi layar (min 100px
    // supaya selalu ada yang terlihat walau layar kecil).
    let content_h = count * 36.0 + 4.0;
    let scale = ui.window().scale_factor();
    let screen = rdev::display_size()
        .map(|(w, h)| (w as u32, h as u32))
        .unwrap_or((1920, 1080));
    let max_h = (screen.1 as f32 / scale - 16.0).max(100.0);
    let popup_h = content_h.min(max_h);
    let main_pos = ui.window().position();
    let (px, py) = popup::popup_origin(
        (anchor_x, anchor_y, anchor_w, anchor_h),
        (popup_w, popup_h),
        (main_pos.x, main_pos.y),
        scale,
        screen,
        true,
    );
    w.set_popup_width(popup_w);
    w.set_popup_height(popup_h);
    w.set_model(slint::ModelRc::new(slint::VecModel::from(items)));
    theme::sync_design_to_theme_popup(ui, w);
    w.window()
        .set_position(slint::PhysicalPosition::new(px, py));
    if w.show().is_err() {
        ui.set_theme_popup_open(false);
        return;
    }
    // Windows: sembunyikan dari taskbar (PR #1). Judul harus sama
    // dengan `title` ThemePopupWindow di ui/main.slint.
    let _ = hide_window_from_taskbar("BMachine — Theme");
    w.window().request_redraw();
    *state_cell.borrow_mut() = Some(popup::PopupState::new(
        popup::PopupKind::Theme,
        popup::PopupHost::App,
        "theme",
        (px, py, (popup_w * scale) as i32, (popup_h * scale) as i32),
    ));
    ui.set_popup_open(true);
    ui.set_theme_popup_open(true);
}

/// Skala fluid AppWindow (`ui-scale` di main.slint — plain property,
/// tidak ada getter Rust): font & padding mengikuti ukuran window;
/// 1 = ukuran desain (grid 600x400); naik saat window membesar
/// (maks 1.8), tidak pernah di bawah 1. Rumus SAMA dengan .slint
/// (scale-w dari lebar, scale-h dari tinggi, keduanya logical px).
fn app_ui_scale(ui: &AppWindow) -> f32 {
    let size = ui.window().size().to_logical(ui.window().scale_factor());
    let scale_w = (size.width - 40.0) / 600.0;
    let scale_h = (size.height - 98.0) / 400.0;
    1.0f32.max(scale_w.min(scale_h).min(1.8))
}

/// Buka FlyoutWindow di anchor avatar (logical px relatif window
/// utama, sudah termasuk +8px di bawah avatar dari .slint).
/// Ukuran window dibaca SETELAH show (tinggi = konten, per gaya);
/// posisi akhir dihitung dari ukuran nyata + offset gaya (blob:
/// kartu di (50,10) dalam window 380px). Bila ukuran belum siap
/// (0), pakai perkiraan supaya flyout tidak muncul di (0,0).
fn open_flyout(
    ui: &AppWindow,
    list_cell: &PopupListCell,
    flyout_cell: &FlyoutWinCell,
    theme_cell: &ThemeWinCell,
    state_cell: &PopupStateCell,
    batch_cell: &BatchWinCell,
    last_style_cell: &std::rc::Rc<std::cell::RefCell<String>>,
    anchor_x: f32,
    anchor_y: f32,
    style: &str,
    nav_expand_w: f32,
) {
    // Satu popup tampil dalam satu waktu — tutup yang lain dulu.
    close_popup_windows(ui, list_cell, flyout_cell, theme_cell, state_cell, batch_cell);
    // Window dibuat ULANG bila gaya berubah sejak terakhir dibuka:
    // window dipakai ulang lintas gaya menahan piksel gaya lama di
    // area yang tidak dicat ulang saat ukuran menyusut (blob 380px →
    // nav-expand 283px: avatar + lingkaran blob lama menempel di atas
    // menu baru; `request_redraw()` sesudah show TIDAK memperbaikinya
    // — terbukti Xvfb 30 Nov 2026). Buat baru = back-buffer segar.
    // Buka pertama sesudah startup memakai window eager (last kosong
    // = pakai apa adanya, tanpa buat ulang). Pola sama seperti
    // CardListWindow yang dibuat baru tiap buka-ulang.
    {
        let mut last = last_style_cell.borrow_mut();
        if last.is_empty() {
            *last = style.to_string();
        } else if *last != style {
            *flyout_cell.borrow_mut() = None;
            match create_flyout_window(
                &ui.as_weak(),
                list_cell,
                flyout_cell,
                theme_cell,
                state_cell,
                batch_cell,
            ) {
                Some(w) => *flyout_cell.borrow_mut() = Some(w),
                None => return,
            }
            *last = style.to_string();
        }
    }
    let flyout_borrow = flyout_cell.borrow();
    let Some(w) = flyout_borrow.as_ref() else {
        return;
    };
    // Sync props dari AppWindow (sumber kebenaran) + tema.
    w.set_style(slint::SharedString::from(style));
    w.set_nav_expand_width(nav_expand_w);
    w.set_ui_scale(app_ui_scale(ui));
    w.set_user_name(ui.get_app_user_name());
    w.set_greeting_text(ui.get_greeting_text());
    w.set_has_pending_update(ui.get_has_pending_update());
    w.set_update_latest_version(ui.get_update_latest_version());
    w.set_app_version(ui.get_app_version());
    w.set_logpanel_visible(ui.get_show_logpanel());
    w.set_dynamic_bar_visible(ui.get_app_dynamic_bar_visible());
    w.set_toggle_style(ui.get_app_toggle_style());
    w.set_avatar_image(ui.get_app_avatar_image());
    w.set_avatar_set(ui.get_app_avatar_set());
    w.set_user_initial(ui.get_app_user_initial());
    theme::sync_design_to_flyout(ui, w);
    let scale = ui.window().scale_factor();
    let main_pos = ui.window().position();
    let main_pos = (main_pos.x, main_pos.y);
    let screen = rdev::display_size()
        .map(|(w, h)| (w as u32, h as u32))
        .unwrap_or((1920, 1080));
    // Perkiraan ukuran per gaya (dipakai posisi awal sebelum show;
    // dikoreksi setelah show bila ukuran nyata berbeda).
    let est_w = if style == "blob" {
        380.0
    } else if style == "nav-expand" {
        nav_expand_w
    } else {
        256.0
    };
    let est_h = 340.0;
    let (ox, oy) = popup::flyout_window_offset(style);
    let (px0, py0) = popup::popup_origin(
        (anchor_x + ox, anchor_y + oy, 0.0, 0.0),
        (est_w, est_h),
        main_pos,
        scale,
        screen,
        true,
    );
    w.window()
        .set_position(slint::PhysicalPosition::new(px0, py0));
    if w.show().is_err() {
        return;
    }
    // Windows: sembunyikan dari taskbar (PR #1). Judul harus sama
    // dengan `title` FlyoutWindow di ui/main.slint.
    let _ = hide_window_from_taskbar("BMachine — Flyout");
    // Paksa repaint penuh sesudah show (lihat open_popup_list:
    // window dipakai ulang antar ukuran — piksel isi lama bisa
    // tertinggal tanpa ini).
    w.window().request_redraw();
    // Ukuran nyata setelah show (tinggi = konten per gaya).
    let win_size = w.window().size().to_logical(scale);
    let (fw, fh) = (win_size.width, win_size.height);
    let (fw, fh) = if fw > 0.0 && fh > 0.0 { (fw, fh) } else { (est_w, est_h) };
    let (px, py) = popup::popup_origin(
        (anchor_x + ox, anchor_y + oy, 0.0, 0.0),
        (fw, fh),
        main_pos,
        scale,
        screen,
        true,
    );
    if (px, py) != (px0, py0) {
        w.window()
            .set_position(slint::PhysicalPosition::new(px, py));
    }
    *state_cell.borrow_mut() = Some(popup::PopupState::new(
        popup::PopupKind::Flyout,
        popup::PopupHost::App,
        "flyout",
        (px, py, (fw * scale) as i32, (fh * scale) as i32),
    ));
    ui.set_popup_open(true);
}

/// Dorong gaya chrome (style + gaya/posisi tombol) + token tema ke
/// satu window sekunder ber-chrome. Dipakai saat window dibuat
/// (nilai awal dari AppWindow) dan saat pengaturan chrome/tema
/// berubah. Token tema ikut di sini (bukan hanya ikon) supaya window
/// yang dibuka SETELAH ganti tema langsung memakai tema aktif —
/// celah tema #13 (window sekunder tetap gelap saat mode Terang).
fn push_chrome_to_sheet(w: &SpreadsheetWindow, ui: &AppWindow) {
    theme::sync_design_to_sheet(ui, w);
    w.set_chrome_style(slint::SharedString::from(ui.get_app_chrome()));
    w.set_chrome_button_style(slint::SharedString::from(
        ui.get_app_chrome_button_style(),
    ));
    w.set_chrome_button_position(slint::SharedString::from(
        ui.get_app_chrome_button_position(),
    ));
}

fn push_chrome_to_toolbox(w: &ToolboxWindow, ui: &AppWindow) {
    theme::sync_design_to_toolbox(ui, w);
    w.set_chrome_style(slint::SharedString::from(ui.get_app_chrome()));
    w.set_chrome_button_style(slint::SharedString::from(
        ui.get_app_chrome_button_style(),
    ));
    w.set_chrome_button_position(slint::SharedString::from(
        ui.get_app_chrome_button_position(),
    ));
}

/// Dorong gaya toggle on/off ke ToolboxWindow (satu-satunya window
/// sekunder yang berisi Toggle — Auto-pair di ToolboxView).
fn push_toggle_style_to_toolbox(w: &ToolboxWindow, ui: &AppWindow) {
    w.set_toggle_style(slint::SharedString::from(ui.get_app_toggle_style()));
}

fn push_chrome_to_cardlist(w: &CardListWindow, ui: &AppWindow) {
    theme::sync_design_to_cardlist(ui, w);
    w.set_chrome_style(slint::SharedString::from(ui.get_app_chrome()));
    w.set_chrome_button_style(slint::SharedString::from(
        ui.get_app_chrome_button_style(),
    ));
    w.set_chrome_button_position(slint::SharedString::from(
        ui.get_app_chrome_button_position(),
    ));
}

fn push_chrome_to_batch(w: &BatchWindow, ui: &AppWindow) {
    // Jangan sentuh window mati (crash window terlepas, 29 Nov 2026):
    // window yang dihancurkan dari luar tanpa WM_DELETE_WINDOW tidak
    // bisa disentuh lagi — Slint 1.19 mengabaikan WindowEvent::Destroyed
    // sehingga adapter tetap pegang winit Window mati.
    if !batch_window_alive(w) {
        return;
    }
    theme::sync_design_to_batch(ui, w);
    w.set_chrome_style(slint::SharedString::from(ui.get_app_chrome()));
    w.set_chrome_button_style(slint::SharedString::from(
        ui.get_app_chrome_button_style(),
    ));
    w.set_chrome_button_position(slint::SharedString::from(
        ui.get_app_chrome_button_position(),
    ));
}

fn push_chrome_to_doc(w: &DocWindow, ui: &AppWindow) {
    // Jangan sentuh window mati (crash window terlepas, 29 Nov 2026).
    if !doc_window_alive(w) {
        return;
    }
    theme::sync_design_to_doc(ui, w);
    w.set_chrome_style(slint::SharedString::from(ui.get_app_chrome()));
    w.set_chrome_button_style(slint::SharedString::from(
        ui.get_app_chrome_button_style(),
    ));
    w.set_chrome_button_position(slint::SharedString::from(
        ui.get_app_chrome_button_position(),
    ));
}

fn push_chrome_to_comment(w: &CommentWindow, ui: &AppWindow) {
    theme::sync_design_to_comment(ui, w);
    w.set_chrome_style(slint::SharedString::from(ui.get_app_chrome()));
    w.set_chrome_button_style(slint::SharedString::from(
        ui.get_app_chrome_button_style(),
    ));
    w.set_chrome_button_position(slint::SharedString::from(
        ui.get_app_chrome_button_position(),
    ));
}

/// Sinkronkan gaya chrome ke window sekunder yang sedang tampil
/// (dipakai handler appearance — tanpa ini window yang sudah
/// terbuka ketinggalan gaya chrome baru; berlaku live tanpa restart).
fn sync_chrome_to_windows(
    ui: &AppWindow,
    sheet_cell: &std::rc::Rc<std::cell::RefCell<Option<SpreadsheetWindow>>>,
    toolbox_cell: &std::rc::Rc<std::cell::RefCell<Option<ToolboxWindow>>>,
    card_cell: &std::rc::Rc<std::cell::RefCell<Option<CardListWindow>>>,
    comment_cell: &std::rc::Rc<std::cell::RefCell<Option<CommentWindow>>>,
    batch_cell: &BatchWinCell,
    doc_cell: &DocWinCell,
) {
    if let Some(w) = sheet_cell.borrow().as_ref() {
        push_chrome_to_sheet(w, ui);
    }
    if let Some(w) = toolbox_cell.borrow().as_ref() {
        push_chrome_to_toolbox(w, ui);
    }
    if let Some(w) = card_cell.borrow().as_ref() {
        push_chrome_to_cardlist(w, ui);
    }
    if let Some(w) = comment_cell.borrow().as_ref() {
        push_chrome_to_comment(w, ui);
    }
    if let Some(w) = batch_cell.borrow().as_ref() {
        push_chrome_to_batch(w, ui);
    }
    if let Some(w) = doc_cell.borrow().as_ref() {
        push_chrome_to_doc(w, ui);
    }
}

/// Buat CommentWindow bila belum ada + pasang handler chrome /
/// tutup (sekali per instans; dibuat baru tiap buka-ulang setelah
/// tutup, pola sama seperti CardListWindow — hide→show reuse
/// tidak andal di Linux). Saat ditutup, draft komentar ditulis
/// balik ke host pembuka (AppWindow atau CardListWindow, sesuai
/// `source`) — state komentar dibagi seperti C# (DataContext =
/// Konversi satu baris hasil parse Markdown (src/markdown.rs) ke
/// struct Slint `MdLine` (ui/trello-detail.slint) untuk callback
/// `parse-md`.
fn md_line_to_slint(l: markdown::MdLine) -> MdLine {
    fn seg_kind(k: markdown::MdSegKind) -> slint::SharedString {
        slint::SharedString::from(match k {
            markdown::MdSegKind::Plain => "plain",
            markdown::MdSegKind::Bold => "bold",
            markdown::MdSegKind::Italic => "italic",
            markdown::MdSegKind::BoldItalic => "bold-italic",
            markdown::MdSegKind::Code => "code",
            markdown::MdSegKind::Link => "link",
            markdown::MdSegKind::Mention => "mention",
        })
    }
    let mut out = MdLine::default();
    out.kind = slint::SharedString::from(match l.kind {
        markdown::MdLineKind::Para => "para",
        markdown::MdLineKind::H1 => "h1",
        markdown::MdLineKind::H2 => "h2",
        markdown::MdLineKind::H3 => "h3",
        markdown::MdLineKind::Bullet | markdown::MdLineKind::Numbered => "li",
        markdown::MdLineKind::Quote => "quote",
        markdown::MdLineKind::Code => "code",
        markdown::MdLineKind::Blank => "blank",
    });
    out.indent = l.indent;
    out.marker = slint::SharedString::from(l.marker);
    out.text = slint::SharedString::from(l.text);
    out.gap = l.gap;
    let mut segs = l.segments.into_iter();
    let mut set = |slot_text: &mut slint::SharedString,
                   slot_kind: &mut slint::SharedString,
                   slot_url: &mut slint::SharedString| {
        if let Some(s) = segs.next() {
            *slot_text = slint::SharedString::from(s.text);
            *slot_kind = seg_kind(s.kind);
            *slot_url = slint::SharedString::from(s.url);
        }
    };
    set(&mut out.seg1_text, &mut out.seg1_kind, &mut out.seg1_url);
    set(&mut out.seg2_text, &mut out.seg2_kind, &mut out.seg2_url);
    set(&mut out.seg3_text, &mut out.seg3_kind, &mut out.seg3_url);
    set(&mut out.seg4_text, &mut out.seg4_kind, &mut out.seg4_url);
    set(&mut out.seg5_text, &mut out.seg5_kind, &mut out.seg5_url);
    set(&mut out.seg6_text, &mut out.seg6_kind, &mut out.seg6_url);
    out
}

/// Parse Markdown jadi model `[MdLine]` untuk callback `parse-md`
/// (AppWindow + CommentWindow — handler yang sama).
fn md_parse_model(text: slint::SharedString, width: f32) -> slint::ModelRc<MdLine> {
    let lines = markdown::parse_markdown(text.as_str(), width, 12.0);
    slint::ModelRc::new(slint::VecModel::from(
        lines.into_iter().map(md_line_to_slint).collect::<Vec<_>>(),
    ))
}

/// Simpan deskripsi hasil edit (editor Markdown di detail kartu):
/// kunci dari model ids kategori aktif (list-ids adalah plain
/// property — getter-nya privat di Rust), tulis ke `edited_descs`,
/// update model desc + subs AppWindow supaya langsung ter-render
/// (refresh Trello berikutnya memakai edited_descs yang sama).
/// Kembalikan `(display_key, real_id)`: display key = kunci
/// edited_descs (display id) untuk override DB lokal; real id =
/// `c.id` API Trello (None bila model api-id belum terisi — pemanggil
/// lalu hanya menyimpan lokal). Toast BUKAN di sini — pemanggil
/// men-toast hasil PUT (trello2, item 3).
/// Dipakai AppWindow.on_save_desc + CardListWindow.on_save_desc.
fn save_trello_desc(
    ui: &AppWindow,
    edited_descs: &std::sync::Arc<
        std::sync::Mutex<std::collections::HashMap<String, String>>,
    >,
    cat: &str,
    idx: usize,
    text: slint::SharedString,
) -> (Option<String>, Option<String>) {
    let (desc_model, subs_model, ids_model, api_model, fallback) = match cat {
        "REVISION" => (
            ui.get_revision_desc(),
            ui.get_revision_subs(),
            ui.get_revision_ids(),
            ui.get_revision_card_ids(),
            "Revisi",
        ),
        "LATE" => (
            ui.get_late_desc(),
            ui.get_late_subs(),
            ui.get_late_ids(),
            ui.get_late_card_ids(),
            "Susulan",
        ),
        _ => (
            ui.get_editing_desc(),
            ui.get_editing_subs(),
            ui.get_editing_ids(),
            ui.get_editing_card_ids(),
            "Trello Card",
        ),
    };
    if idx >= ids_model.row_count() {
        return (None, None);
    }
    let Some(key) = ids_model.row_data(idx) else {
        return (None, None);
    };
    let key = key.to_string();
    // ID API asli (c.id) — "" bila model belum terisi.
    let real_id: Option<String> = if idx < api_model.row_count() {
        api_model
            .row_data(idx)
            .map(|s| s.to_string())
            .filter(|s| !s.is_empty())
    } else {
        None
    };
    if let Ok(mut g) = edited_descs.lock() {
        g.insert(key.clone(), text.to_string());
    }
    // Subtitle satu-baris = baris pertama TANPA sintaks Markdown.
    let sub = {
        let first = markdown::plain_first_line(text.as_str());
        if first.is_empty() {
            fallback.to_string()
        } else {
            first
        }
    };
    let mut descs: Vec<slint::SharedString> = (0..desc_model.row_count())
        .filter_map(|i| desc_model.row_data(i))
        .collect();
    let mut subs: Vec<slint::SharedString> = (0..subs_model.row_count())
        .filter_map(|i| subs_model.row_data(i))
        .collect();
    if idx < descs.len() && idx < subs.len() {
        descs[idx] = text.clone();
        subs[idx] = slint::SharedString::from(sub);
        match cat {
            "REVISION" => {
                ui.set_revision_desc(slint::ModelRc::new(slint::VecModel::from(descs)));
                ui.set_revision_subs(slint::ModelRc::new(slint::VecModel::from(subs)));
            }
            "LATE" => {
                ui.set_late_desc(slint::ModelRc::new(slint::VecModel::from(descs)));
                ui.set_late_subs(slint::ModelRc::new(slint::VecModel::from(subs)));
            }
            _ => {
                ui.set_editing_desc(slint::ModelRc::new(slint::VecModel::from(descs)));
                ui.set_editing_subs(slint::ModelRc::new(slint::VecModel::from(subs)));
            }
        }
    }
    (Some(key), real_id)
}

/// Kirim deskripsi kartu ke API Trello di thread latar (trello2,
/// item 3): PUT `/cards/{id}?desc=...` via
/// `TrelloApiService::update_card_desc`.
/// Sukses -> toast "Deskripsi disimpan ke Trello" + hapus override
/// lokal `Trello.DescOverride.<display_key>` bila ada (server kini
/// sumber kebenaran); gagal (server tidak mendukung PUT / token
/// tanpa tulis / offline) -> tulis override ke DB + toast
/// "Tersimpan lokal — ..." (jujur: tidak pura-pura tersimpan di
/// Trello). Override dimuat kembali ke `edited_descs` saat startup.
fn spawn_trello_desc_put(
    ui_weak: slint::Weak<AppWindow>,
    db: Option<std::sync::Arc<std::sync::Mutex<DatabaseService>>>,
    base_url: String,
    api_key: String,
    token: String,
    card_id: String,
    display_key: String,
    text: String,
) {
    std::thread::spawn(move || {
        let res = trello_api::TrelloApiService::update_card_desc(
            &base_url, &api_key, &token, &card_id, &text,
        );
        match res {
            Ok(()) => {
                if let Some(ref db_mutex) = db {
                    if let Ok(mut g) = db_mutex.lock() {
                        let _ = g.delete(&format!("Trello.DescOverride.{}", display_key));
                    }
                }
                let _ = ui_weak.upgrade_in_event_loop(move |u| {
                    u.set_toast(slint::SharedString::from("Deskripsi disimpan ke Trello"));
                });
            }
            Err(e) => {
                if let Some(ref db_mutex) = db {
                    if let Ok(mut g) = db_mutex.lock() {
                        let _ = g.set(
                            &format!("Trello.DescOverride.{}", display_key),
                            &text,
                            "String",
                        );
                    }
                }
                eprintln!("[trello] update_card_desc gagal: {}", e);
                let _ = ui_weak.upgrade_in_event_loop(move |u| {
                    u.set_toast(slint::SharedString::from(
                        "Tersimpan lokal — Trello tidak mendukung simpan deskripsi",
                    ));
                });
            }
        }
    });
}

/// Id API (`c.id`) kartu Trello yang sedang dipilih di AppWindow
/// (None bila kartu manual / belum ada yang dipilih / model belum
/// terisi). Kategori aktif = trello-window-cat bila tidak kosong
/// else list-category (cermin derived prop list-card-ids — plain
/// property, getter-nya privat di Rust, jadi baca model kategori
/// yang sesuai).
fn trello_active_card_id(ui: &AppWindow) -> Option<String> {
    if ui.get_selected_is_manual() {
        return None;
    }
    let cat = {
        let tw = ui.get_trello_window_cat();
        if !tw.is_empty() {
            tw.to_string()
        } else {
            ui.get_list_category().to_string()
        }
    };
    let model = match cat.as_str() {
        "REVISION" => ui.get_revision_card_ids(),
        "LATE" => ui.get_late_card_ids(),
        _ => ui.get_editing_card_ids(),
    };
    let idx = ui.get_selected_index() as usize;
    if idx >= model.row_count() {
        return None;
    }
    model
        .row_data(idx)
        .map(|s| s.to_string())
        .filter(|s| !s.is_empty())
}

/// Satu komentar Trello API -> struct Slint `ApiComment`
/// (ui/trello-detail.slint): author = nama lengkap (fallback
/// username, lalu "USER"), time = tanggal saja (YYYY-MM-DD dari
/// ISO-8601), initial = huruf pertama nama (kapital).
fn api_comment_to_slint(c: &trello_api::TrelloComment) -> ApiComment {
    let author = c
        .member_creator
        .full_name
        .clone()
        .filter(|s| !s.trim().is_empty())
        .unwrap_or_else(|| {
            if c.member_creator.username.is_empty() {
                "USER".to_string()
            } else {
                c.member_creator.username.clone()
            }
        });
    let initial = author
        .chars()
        .next()
        .map(|ch| ch.to_uppercase().collect::<String>())
        .unwrap_or_else(|| "U".to_string());
    let time = c.date.get(..10).unwrap_or(c.date.as_str()).to_string();
    let mut out = ApiComment::default();
    out.author = slint::SharedString::from(author);
    out.time = slint::SharedString::from(time);
    out.body = slint::SharedString::from(c.data.text.clone());
    out.initial = slint::SharedString::from(initial);
    out
}

/// Muat komentar API kartu (trello2, item 4): GET actions +
/// saring hanya `commentCard` + petakan ke model Slint. Err bila
/// server tidak mendukung (404 — GET actions di luar 5 endpoint
/// spek kantor) / offline.
fn fetch_trello_comments_mapped(
    base_url: &str,
    api_key: &str,
    token: &str,
    card_id: &str,
) -> Result<Vec<ApiComment>, String> {
    let comments =
        trello_api::TrelloApiService::fetch_comments(base_url, api_key, token, card_id)?;
    Ok(comments
        .iter()
        .filter(|c| c.action_type == "commentCard")
        .map(api_comment_to_slint)
        .collect())
}

/// Kirim komentar baru ke API Trello di thread latar (trello2,
/// item 4): POST `/cards/{id}/actions/comments`.
/// Sukses -> toast "Komentar terkirim ke Trello"; gagal (server
/// tidak mendukung / token tanpa tulis / offline) -> toast
/// "Komentar tersimpan lokal (Trello tidak mendukung)" — komentar
/// tetap tampil lokal di slot draft sesi ini.
fn spawn_trello_comment_post(
    ui_weak: slint::Weak<AppWindow>,
    base_url: String,
    api_key: String,
    token: String,
    card_id: String,
    text: String,
) {
    std::thread::spawn(move || {
        let res = trello_api::TrelloApiService::add_comment(
            &base_url, &api_key, &token, &card_id, &text,
        );
        let _ = ui_weak.upgrade_in_event_loop(move |u| match res {
            Ok(()) => {
                u.set_toast(slint::SharedString::from("Komentar terkirim ke Trello"));
            }
            Err(e) => {
                eprintln!("[trello] add_comment gagal: {}", e);
                u.set_toast(slint::SharedString::from(
                    "Komentar tersimpan lokal (Trello tidak mendukung)",
                ));
            }
        });
    });
}

/// Muat komentar API ke CommentWindow (trello2, item 4): dipanggil
/// saat window dibuka (dari `show_comment_window`); hasil basi
/// (window sudah dibuka untuk kartu lain) dibuang via `card-id`.
fn load_comments_into_comment_window(
    w_weak: slint::Weak<CommentWindow>,
    base_url: String,
    api_key: String,
    token: String,
    card_id: String,
) {
    if card_id.is_empty() {
        return;
    }
    if let Some(w) = w_weak.upgrade() {
        w.set_comments_note(slint::SharedString::from("Memuat komentar…"));
        w.set_api_comments(slint::ModelRc::new(slint::VecModel::from(
            Vec::<ApiComment>::new(),
        )));
    }
    std::thread::spawn(move || {
        let res = fetch_trello_comments_mapped(&base_url, &api_key, &token, &card_id);
        let card_id_check = card_id.clone();
        let _ = w_weak.upgrade_in_event_loop(move |w| {
            if w.get_card_id().to_string() != card_id_check {
                return;
            }
            match res {
                Ok(list) => {
                    w.set_api_comments(slint::ModelRc::new(slint::VecModel::from(list)));
                    w.set_comments_note(slint::SharedString::from(""));
                }
                Err(e) => {
                    eprintln!("[trello] fetch_comments gagal: {}", e);
                    w.set_comments_note(slint::SharedString::from(
                        "Komentar Trello tidak bisa dimuat (server tidak mendukung)",
                    ));
                }
            }
        });
    });
}

/// VM yang sama untuk CommentWindow + CardDetailPanelHost).
fn ensure_comment_window(
    cell: &std::rc::Rc<std::cell::RefCell<Option<CommentWindow>>>,
    vis: &std::rc::Rc<std::cell::Cell<bool>>,
    source: &std::rc::Rc<std::cell::Cell<u8>>,
    ui_weak: &slint::Weak<AppWindow>,
    card_cell: &std::rc::Rc<std::cell::RefCell<Option<CardListWindow>>>,
) {
    let mut opt = cell.borrow_mut();
    if !vis.get() {
        *opt = None;
    }
    if opt.is_some() {
        return;
    }
    if let Ok(w) = CommentWindow::new() {
        let w_weak = w.as_weak();
        let vis_close = vis.clone();
        let source_close = source.clone();
        let ui_weak_close = ui_weak.clone();
        let card_cell_close = card_cell.clone();
        w.on_close_window(move || {
            // Sync-back draft ke host pembuka sebelum disembunyikan.
            if let Some(w) = w_weak.upgrade() {
                let added = w.get_added_count();
                let d1 = w.get_draft_1();
                let d2 = w.get_draft_2();
                let d3 = w.get_draft_3();
                if source_close.get() == 1 {
                    if let Some(card) = card_cell_close.borrow().as_ref() {
                        card.set_detail_added_count(added);
                        card.set_detail_draft_1(d1);
                        card.set_detail_draft_2(d2);
                        card.set_detail_draft_3(d3);
                    }
                } else if let Some(ui) = ui_weak_close.upgrade() {
                    ui.set_detail_added_count(added);
                    ui.set_detail_draft_1(d1);
                    ui.set_detail_draft_2(d2);
                    ui.set_detail_draft_3(d3);
                }
            }
            vis_close.set(false);
            if let Some(w) = w_weak.upgrade() {
                let _ = w.hide();
            }
        });
        let ui_weak2 = ui_weak.clone();
        w.on_toast(move |msg| {
            if let Some(ui) = ui_weak2.upgrade() {
                ui.set_toast(msg);
            }
        });
        // Markdown (komentar): parse + toolbar editor + buka link
        // — handler yang sama dengan AppWindow.
        w.on_parse_md(|text, width| md_parse_model(text, width));
        w.on_md_insert(|kind, text, cursor, anchor| {
            slint::SharedString::from(markdown::md_insert(
                kind.as_str(),
                text.as_str(),
                cursor,
                anchor,
            ))
        });
        let ui_weak_url = ui_weak.clone();
        w.on_open_url(move |url| {
            if let Err(e) = platform::open_url(&url) {
                if let Some(ui) = ui_weak_url.upgrade() {
                    ui.set_toast(slint::SharedString::from(e));
                }
            }
        });
        // Tombol kontrol chrome (min/max) + drag (titlebar kustom /
        // strip headless) + gaya chrome awal dari AppWindow (lihat
        // DESIGN_SYSTEM.md §23).
        let w_weak_min = w.as_weak();
        w.on_minimize_window(move || {
            if let Some(w) = w_weak_min.upgrade() {
                w.window().set_minimized(true);
            }
        });
        let w_weak_max = w.as_weak();
        w.on_maximize_window(move || {
            if let Some(w) = w_weak_max.upgrade() {
                let m = w.window().is_maximized();
                w.window().set_maximized(!m);
            }
        });
        let w_weak_move = w.as_weak();
        w.on_move_window(move |dx, dy| {
            if let Some(w) = w_weak_move.upgrade() {
                let scale = w.window().scale_factor();
                let pos = w.window().position();
                w.window().set_position(slint::PhysicalPosition::new(
                    pos.x + (dx * scale) as i32,
                    pos.y + (dy * scale) as i32,
                ));
            }
        });
        // Komentar baru dikirim dari CommentWindow (trello2, item 4):
        // POST ke API Trello (id dari `card-id` window).
        let ui_weak_post = ui_weak.clone();
        let w_weak_post = w.as_weak();
        w.on_comment_posted(move |text| {
            let Some(ui) = ui_weak_post.upgrade() else {
                return;
            };
            let Some(w) = w_weak_post.upgrade() else {
                return;
            };
            let card_id = w.get_card_id().to_string();
            if card_id.is_empty() {
                return;
            }
            spawn_trello_comment_post(
                ui_weak_post.clone(),
                ui.get_trello_base_url().to_string(),
                ui.get_trello_api_key().to_string(),
                ui.get_trello_token().to_string(),
                card_id,
                text.to_string(),
            );
        });
        if let Some(ui) = ui_weak.upgrade() {
            push_chrome_to_comment(&w, &ui);
        }
        *opt = Some(w);
    }
}

/// Isi + tampilkan CommentWindow untuk satu kartu (dipakai pembuka
/// dari AppWindow maupun CardListWindow).
#[allow(clippy::too_many_arguments)]
fn show_comment_window(
    cell: &std::rc::Rc<std::cell::RefCell<Option<CommentWindow>>>,
    vis: &std::rc::Rc<std::cell::Cell<bool>>,
    ui: &AppWindow,
    title: slint::SharedString,
    date: slint::SharedString,
    user_name: slint::SharedString,
    user_initial: slint::SharedString,
    added: i32,
    d1: slint::SharedString,
    d2: slint::SharedString,
    d3: slint::SharedString,
    card_id: slint::SharedString,
) {
    if let Some(w) = cell.borrow().as_ref() {
        push_chrome_to_comment(w, ui);
        w.set_card_title(title);
        w.set_event_date(date);
        w.set_user_name(user_name);
        w.set_user_initial(user_initial);
        w.set_added_count(added);
        w.set_draft_1(d1);
        w.set_draft_2(d2);
        w.set_draft_3(d3);
        w.set_card_id(card_id.clone());
        // Komentar API kartu ini (trello2, item 4).
        load_comments_into_comment_window(
            w.as_weak(),
            ui.get_trello_base_url().to_string(),
            ui.get_trello_api_key().to_string(),
            ui.get_trello_token().to_string(),
            card_id.to_string(),
        );
        // Tengah window utama (C# CenterScreen; 400x600 sesuai
        // ukuran CommentWindow di .slint).
        let (cx, cy) = center_over_main(ui, 400, 600);
        w.window()
            .set_position(slint::PhysicalPosition::new(cx, cy));
        // Hide + show = naik ke depan (Slint tidak punya Activate).
        // show() saja tidak andal di sini.
        let _ = w.hide();
        let _ = w.show();
        vis.set(true);
    }
}

/// Dorong gaya + geometri ring ke window radial: gaya ("glass" |
/// "hud" | "flat"), jumlah segmen, dan semua perintah Path / posisi
/// tombol yang dihitung mesin geometri dari N (split rule).
/// Dipakai saat radial dibuka dan saat pengaturan radial berubah
/// (live tanpa restart).
fn push_radial_geometry(w: &RadialMenuWindow, style: &str, n: usize) {
    let g = radial_geom::radial_geometry(n);
    w.set_radial_style(slint::SharedString::from(style));
    w.set_sector_count(n as i32);
    w.set_wedge_cmds(slint::ModelRc::new(slint::VecModel::from(
        g.wedge_cmds
            .into_iter()
            .map(slint::SharedString::from)
            .collect::<Vec<_>>(),
    )));
    w.set_arc_cmds(slint::ModelRc::new(slint::VecModel::from(
        g.arc_cmds
            .into_iter()
            .map(slint::SharedString::from)
            .collect::<Vec<_>>(),
    )));
    w.set_divider_cmds(slint::SharedString::from(g.divider_cmds));
    w.set_btn_x(slint::ModelRc::new(slint::VecModel::from(
        g.btn_x
            .into_iter()
            .map(|v| v as f32)
            .collect::<Vec<_>>(),
    )));
    w.set_btn_y(slint::ModelRc::new(slint::VecModel::from(
        g.btn_y
            .into_iter()
            .map(|v| v as f32)
            .collect::<Vec<_>>(),
    )));
}

fn shared_str_model(items: Vec<String>) -> slint::ModelRc<slint::SharedString> {
    slint::ModelRc::new(slint::VecModel::from(
        items
            .into_iter()
            .map(slint::SharedString::from)
            .collect::<Vec<_>>(),
    ))
}

fn bool_model(items: Vec<bool>) -> slint::ModelRc<bool> {
    slint::ModelRc::new(slint::VecModel::from(items))
}

fn length_model(items: Vec<f32>) -> slint::ModelRc<f32> {
    slint::ModelRc::new(slint::VecModel::from(items))
}

/// Dorong model editor slot radial ke AppWindow: 16 posisi
/// (halaman*8 + sudut/45), "" = kosong.
fn push_radial_editor_arrays(ui: &AppWindow, slots: &[radial_slots::RadialSlot]) {
    let mut ids = vec![String::new(); 16];
    let mut labels = vec![String::new(); 16];
    let mut shorts = vec![String::new(); 16];
    let mut icons = vec![String::new(); 16];
    let mut kinds = vec![String::new(); 16];
    let mut visible = vec![false; 16];
    let mut jsx = vec![String::new(); 16];
    for s in slots {
        let i = radial_slots::slot_index(s);
        if i < 16 {
            ids[i] = s.id.clone();
            labels[i] = s.label.clone();
            shorts[i] = s.short.clone();
            icons[i] = s.icon.clone();
            kinds[i] = s.kind.clone();
            visible[i] = s.visible;
            jsx[i] = s.jsx.clone();
        }
    }
    ui.set_app_radial_slot_ids(shared_str_model(ids));
    ui.set_app_radial_slot_labels(shared_str_model(labels));
    ui.set_app_radial_slot_shorts(shared_str_model(shorts));
    ui.set_app_radial_slot_icons(shared_str_model(icons));
    ui.set_app_radial_slot_kinds(shared_str_model(kinds));
    ui.set_app_radial_slot_visible(bool_model(visible));
    ui.set_app_radial_slot_jsx(shared_str_model(jsx));
}

/// Dorong anggota + status file slot terpilih ke AppWindow (panel
/// rincian editor): anggota grup + label tampil + ada-tidaknya
/// file, indeks ikon (Slint tidak punya index-of), dan peringatan
/// JSX slot terpilih tidak ditemukan.
fn push_radial_editor_selection(
    ui: &AppWindow,
    db: &Option<Arc<Mutex<DatabaseService>>>,
    slots: &[radial_slots::RadialSlot],
    sel: i32,
) {
    let mut members: Vec<String> = vec![];
    let mut member_labels: Vec<String> = vec![];
    let mut member_missing: Vec<bool> = vec![];
    let mut icon_idx = 0i32;
    let mut jsx_missing = false;
    if sel >= 0 && (sel as usize) < 16 {
        if let Some(slot) = slots
            .iter()
            .find(|s| radial_slots::slot_index(s) == sel as usize)
        {
            icon_idx = icons::ALL_ICON_NAMES
                .iter()
                .position(|n| *n == slot.icon)
                .map(|i| i as i32)
                .unwrap_or(0);
            let dir = batch_scripts_dir(db);
            jsx_missing = !slot.jsx.trim().is_empty()
                && !radial_slots::resolve_jsx_path(&dir, &slot.jsx).is_file();
            if slot.kind == "grup" {
                for m in &slot.members {
                    members.push(m.clone());
                    member_labels.push(radial_slots::member_display_label(m));
                    member_missing.push(!radial_slots::resolve_jsx_path(&dir, m).is_file());
                }
            }
        }
    }
    ui.set_app_radial_slot_members(shared_str_model(members));
    ui.set_app_radial_slot_member_labels(shared_str_model(member_labels));
    ui.set_app_radial_slot_member_missing(bool_model(member_missing));
    ui.set_app_radial_edit_icon_idx(icon_idx);
    ui.set_app_radial_sel_jsx_missing(jsx_missing);
}

/// Dorong slot roda (kedua halaman) + geometri ring halaman `page`
/// ke window radial: jumlah segmen = jumlah slot terlihat di halaman
/// itu. `page` dijamin punya >= 1 slot terlihat
/// (pemanggil memilih halaman non-kosong / menolak buka).
fn push_radial_page(
    w: &RadialMenuWindow,
    slots: &[radial_slots::RadialSlot],
    page: u8,
    style: &str,
) {
    let mut counts = [0i32; 2];
    for p in 0..2u8 {
        let vis = radial_slots::visible_page_slots(slots, p);
        counts[p as usize] = vis.len() as i32;
        let ids: Vec<String> = vis.iter().map(|s| s.id.clone()).collect();
        let names: Vec<String> = vis.iter().map(|s| s.label.clone()).collect();
        let icons: Vec<String> = vis.iter().map(|s| s.icon.clone()).collect();
        let shorts: Vec<String> = vis.iter().map(|s| s.short.clone()).collect();
        let kinds: Vec<String> = vis.iter().map(|s| s.kind.clone()).collect();
        if p == 0 {
            w.set_p1_ids(shared_str_model(ids));
            w.set_p1_names(shared_str_model(names));
            w.set_p1_icons(shared_str_model(icons));
            w.set_p1_shorts(shared_str_model(shorts));
            w.set_p1_kinds(shared_str_model(kinds));
            w.set_p1_count(counts[0]);
        } else {
            w.set_p2_ids(shared_str_model(ids));
            w.set_p2_names(shared_str_model(names));
            w.set_p2_icons(shared_str_model(icons));
            w.set_p2_shorts(shared_str_model(shorts));
            w.set_p2_kinds(shared_str_model(kinds));
            w.set_p2_count(counts[1]);
        }
    }
    let n = counts[page as usize].max(1) as usize;
    push_radial_geometry(w, style, n);
}

/// Sesudah slot berubah (editor): simpan ke DB + dorong ke editor +
/// bila roda sedang tampil, dorong ulang halaman aktif (live tanpa
/// restart). Bila halaman aktif jadi kosong, dorongan roda dilewati
/// (buka berikutnya baca dari DB — tidak pernah tampil sektor kosong).
/// Dorong slot ke editor + roda yang sedang tampil TANPA menyimpan
/// ke DB — dipakai pratinjau drag radial (C# `PreviewRadialSwap` +
/// `UpdateRadialPositions`): urutan tampil berubah live, DB baru
/// ditulis saat commit (`radial-drag-commit`).
fn push_radial_preview(
    ui: &AppWindow,
    radial_cell: &std::rc::Rc<std::cell::RefCell<Option<RadialMenuWindow>>>,
    radial_vis: &std::rc::Rc<std::cell::Cell<bool>>,
    radial_page: &std::rc::Rc<std::cell::Cell<i32>>,
    slots: &[radial_slots::RadialSlot],
) {
    push_radial_editor_arrays(ui, slots);
    if radial_vis.get() {
        if let Some(w) = radial_cell.borrow().as_ref() {
            let page = radial_page.get().clamp(0, 1) as u8;
            if !radial_slots::visible_page_slots(slots, page).is_empty() {
                push_radial_page(
                    w,
                    slots,
                    page,
                    &valid_radial_style(&ui.get_app_radial_style()),
                );
            }
        }
    }
}

fn after_radial_slots_changed(
    ui: &AppWindow,
    db: &Option<Arc<Mutex<DatabaseService>>>,
    radial_cell: &std::rc::Rc<std::cell::RefCell<Option<RadialMenuWindow>>>,
    radial_vis: &std::rc::Rc<std::cell::Cell<bool>>,
    radial_page: &std::rc::Rc<std::cell::Cell<i32>>,
    slots: &[radial_slots::RadialSlot],
    sel: i32,
) {
    radial_slots::save_slots(db, slots);
    push_radial_editor_arrays(ui, slots);
    push_radial_editor_selection(ui, db, slots, sel);
    if radial_vis.get() {
        if let Some(w) = radial_cell.borrow().as_ref() {
            let page = radial_page.get().clamp(0, 1) as u8;
            if !radial_slots::visible_page_slots(slots, page).is_empty() {
                push_radial_page(
                    w,
                    slots,
                    page,
                    &valid_radial_style(&ui.get_app_radial_style()),
                );
            }
        }
    }
}

/// Buka ReportBugDialog di tengah window utama. Kirim laporan =
/// simpan ke tabel Activities + toast; ringkasan kosong ditolak.
fn open_report_bug_window(
    cell: &std::rc::Rc<std::cell::RefCell<Option<ReportBugDialog>>>,
    visible: &std::rc::Rc<std::cell::Cell<bool>>,
    ui_weak: &slint::Weak<AppWindow>,
    db: &Option<Arc<Mutex<DatabaseService>>>,
) {
    let mut opt = cell.borrow_mut();
    // Buka-ulang setelah tutup selalu buat window baru (alasan sama
    // seperti SpreadsheetWindow: hide->show reuse tidak andal).
    if !visible.get() {
        *opt = None;
    }
    if opt.is_none() {
        if let Ok(w) = ReportBugDialog::new() {
            let w_weak = w.as_weak();
            let vis_close = visible.clone();
            w.on_close_window(move || {
                vis_close.set(false);
                if let Some(w) = w_weak.upgrade() {
                    let _ = w.hide();
                }
            });
            let ui_weak2 = ui_weak.clone();
            let db_clone = db.clone();
            let w_weak_send = w.as_weak();
            let vis_send = visible.clone();
            w.on_send_report(move |summary, detail| {
                let summary = summary.trim().to_string();
                if summary.is_empty() {
                    if let Some(ui) = ui_weak2.upgrade() {
                        ui.set_toast(slint::SharedString::from("Isi ringkasan dulu"));
                    }
                    return;
                }
                if let Some(ref db_mutex) = db_clone {
                    if let Ok(mut db_guard) = db_mutex.lock() {
                        let user = ui_weak2
                            .upgrade()
                            .map(|ui| ui.get_app_user_name().to_string())
                            .unwrap_or_default();
                        let _ = db_guard.insert_activity(
                            &user,
                            "BugReport",
                            &summary,
                            detail.as_str(),
                        );
                    }
                }
                if let Some(ui) = ui_weak2.upgrade() {
                    ui.set_toast(slint::SharedString::from("Laporan terkirim"));
                }
                vis_send.set(false);
                if let Some(w) = w_weak_send.upgrade() {
                    let _ = w.hide();
                }
            });
            let ui_weak3 = ui_weak.clone();
            w.on_toast(move |msg| {
                if let Some(ui) = ui_weak3.upgrade() {
                    ui.set_toast(msg);
                }
            });
            *opt = Some(w);
        }
    }
    if let Some(w) = opt.as_ref() {
        w.set_summary_text(slint::SharedString::from(""));
        w.set_detail_text(slint::SharedString::from(""));
        if let Some(ui) = ui_weak.upgrade() {
            let (cx, cy) = center_over_main(&ui, 560, 400);
            w.window()
                .set_position(slint::PhysicalPosition::new(cx, cy));
        }
        let _ = w.hide();
        let _ = w.show();
        visible.set(true);
    }
}

#[derive(Clone, Copy)]
enum RadialHookEvent {
    TriggerDown,
    TriggerUp,
    Recorded(RadialShortcutConfig),
    /// Klik mouse global (kiri/kanan) + posisi cursor saat itu
    /// (physical px, dari LAST_MOUSE_POS) — dipakai popup window
    /// PR #2: klik-di-luar menutup popup. Dikirim untuk SEMUA klik;
    /// drain di main thread yang memutuskan (popup sedang tampil
    /// + klik di luar rect + lewat masa tenggang).
    GlobalClick { x: i32, y: i32 },
}

#[cfg(test)]
mod radial_shortcut_tests {
    use super::*;

    #[test]
    fn csharp_default_shortcut_config_is_preserved() {
        // Default C# TriggerConfig.cs: Type=Mouse(0), MouseButton=2
        // (Middle), Modifiers=4 (Shift), Key=0 (tidak dipakai utk Mouse).
        // Nilai lama port (Type=1/Key=222/Modifiers=12 = Win+Shift+')
        // BUKAN default C# — diperbaiki 27 Nov 2026 (keputusan abeng
        // 16:54: hotkey global default sama seperti C#).
        let cfg: RadialShortcutConfig =
            serde_json::from_str(r#"{"Type":0,"MouseButton":2,"Key":0,"Modifiers":4}"#).unwrap();
        assert_eq!(cfg.Type, 0);
        assert_eq!(cfg.MouseButton, 2);
        assert_eq!(cfg.Key, 0);
        assert_eq!(cfg.Modifiers, 4);
        assert_eq!(shortcut_label(&cfg), "Shift + Mouse Middle");
        assert!(shortcut_matches(&cfg, None, Some(Button::Middle), 4));
    }

    #[test]
    fn shortcut_json_missing_properties_uses_csharp_defaults() {
        let cfg: RadialShortcutConfig = serde_json::from_str("{}").unwrap();
        assert_eq!(cfg.Type, default_trigger_type());
        assert_eq!(cfg.MouseButton, default_mouse_button());
        assert_eq!(cfg.Key, default_trigger_key());
        assert_eq!(cfg.Modifiers, default_trigger_modifiers());
    }

    #[test]
    fn keyboard_shortcut_requires_exact_modifiers_and_matching_key() {
        let cfg = RadialShortcutConfig {
            Type: 1,
            MouseButton: 2,
            Key: 222,
            Modifiers: 12,
        };
        assert!(shortcut_matches(&cfg, Some(Key::Quote), None, 12));
        assert!(!shortcut_matches(&cfg, Some(Key::Quote), None, 4));
        assert!(!shortcut_matches(&cfg, Some(Key::Quote), None, 13));
        assert!(!shortcut_matches(&cfg, Some(Key::F1), None, 12));
        assert!(!shortcut_matches(&cfg, None, Some(Button::Middle), 12));
    }

    #[test]
    fn rdev_recording_maps_back_to_csharp_virtual_keys() {
        assert_eq!(rdev_key_to_vk(Key::Quote), Some(222));
        assert_eq!(rdev_key_to_vk(Key::LeftBracket), Some(219));
        assert_eq!(rdev_key_to_vk(Key::F1), Some(112));
    }

    #[test]
    fn oem_keys_display_as_characters_not_oem_names() {
        // PR #10: abeng merekam Shift+Win+`'` — label harus "Shift + Win + '",
        // bukan "Shift + Win + Oem7". Semua VK OEM tampil sebagai karakter
        // layout US, tidak pernah "Oem…".
        let cases: [(u32, &str); 11] = [
            (186, ";"),
            (187, "="),
            (188, ","),
            (189, "-"),
            (190, "."),
            (191, "/"),
            (192, "`"),
            (219, "["),
            (220, "\\"),
            (221, "]"),
            (222, "'"),
        ];
        for (vk, ch) in cases {
            assert_eq!(vk_to_display(vk), ch, "VK {vk}");
            let cfg = RadialShortcutConfig {
                Type: 1,
                MouseButton: 2,
                Key: vk,
                Modifiers: 4,
            };
            assert!(
                !shortcut_label(&cfg).contains("Oem"),
                "label {:?} masih mengandung Oem",
                shortcut_label(&cfg)
            );
            assert_eq!(shortcut_label(&cfg), format!("Shift + {ch}"));
        }
        // Kombinasi persis abeng: Shift+Win+apostrof.
        let cfg = RadialShortcutConfig {
            Type: 1,
            MouseButton: 2,
            Key: 222,
            Modifiers: 12,
        };
        assert_eq!(shortcut_label(&cfg), "Shift + Win + '");
        // Fallback tidak pernah "Key N" / "OemN".
        assert_eq!(vk_to_display(255), "Tombol 255");
    }

    #[test]
    fn oem_vk_round_trips_through_rdev() {
        // PR #10: 188/191 tertukar di vk_to_rdev_key (Comma↔Slash) dan
        // 220 (BackSlash) hilang — shortcut `,` `/` `\` direkam benar
        // tapi tidak pernah cocok saat ditekan. Ground truth: rdev 0.5.3
        // windows/keycodes.rs (Comma=188, Slash=191, BackSlash=220).
        for key in [
            Key::SemiColon,
            Key::Equal,
            Key::Comma,
            Key::Minus,
            Key::Dot,
            Key::Slash,
            Key::BackQuote,
            Key::LeftBracket,
            Key::BackSlash,
            Key::RightBracket,
            Key::Quote,
        ] {
            let vk = rdev_key_to_vk(key).expect("rdev_key_to_vk");
            assert_eq!(vk_to_rdev_key(vk), Some(key), "VK {vk}");
        }
    }

    #[test]
    fn comma_slash_backslash_shortcuts_match() {
        // Dulu gagal: vk_to_rdev_key(188)=LeftBracket, (191)=Comma,
        // (220)=None — trigger tidak pernah cocok.
        for (vk, key) in [(188, Key::Comma), (191, Key::Slash), (220, Key::BackSlash)] {
            let cfg = RadialShortcutConfig {
                Type: 1,
                MouseButton: 2,
                Key: vk,
                Modifiers: 4,
            };
            assert!(shortcut_matches(&cfg, Some(key), None, 4), "VK {vk}");
        }
    }

    #[test]
    fn mouse_shortcut_requires_matching_button_and_exact_modifiers() {
        let cfg = RadialShortcutConfig {
            Type: 0,
            MouseButton: 2,
            Key: 222,
            Modifiers: 4,
        };
        assert!(shortcut_matches(&cfg, None, Some(Button::Middle), 4));
        assert!(!shortcut_matches(&cfg, None, Some(Button::Middle), 12));
        assert!(!shortcut_matches(&cfg, None, Some(Button::Left), 4));
        assert!(!shortcut_matches(&cfg, Some(Key::Quote), None, 4));
    }

    #[test]
    fn effective_mask_live_state_wins_over_tracked() {
        // Bug hotkey Windows 29 Nov 2026: state modifier terlacak bisa
        // kosong (press Shift terlewat → trigger gagal walau Shift
        // ditahan) atau macet (release terlewat → Shift "nyangkut").
        // State live dari OS menang atas state terlacak.
        assert_eq!(effective_modifier_mask(0, Some(4)), 4);
        assert_eq!(effective_modifier_mask(4, Some(0)), 0);
        assert_eq!(effective_modifier_mask(4, None), 4);
        assert_eq!(effective_modifier_mask(0, None), 0);
        assert_eq!(effective_modifier_mask(2, Some(6)), 6);
    }

    #[test]
    fn mouse_trigger_follows_effective_mods() {
        // Skenario persis bug di PC: Shift ditahan + Middle ditekan,
        // tapi state terlacak 0 → tanpa state live, trigger gagal.
        let cfg = RadialShortcutConfig {
            Type: 0,
            MouseButton: 2,
            Key: 0,
            Modifiers: 4,
        };
        let live = effective_modifier_mask(0, Some(4));
        assert!(shortcut_matches(&cfg, None, Some(Button::Middle), live));
        // Kebalikannya: state terlacak macet di 4 padahal Shift sudah
        // dilepas → Middle tanpa Shift TIDAK boleh trigger.
        let stuck_cleared = effective_modifier_mask(4, Some(0));
        assert!(!shortcut_matches(&cfg, None, Some(Button::Middle), stuck_cleared));
    }

    #[test]
    #[cfg(target_os = "windows")]
    fn unknown_generic_vk_counts_as_modifier_on_windows() {
        // rdev 0.5.3 tidak memetakan VK generik 16/17/18 → Unknown.
        assert_eq!(modifier_mask_for_key(Key::Unknown(16)), 4);
        assert_eq!(modifier_mask_for_key(Key::Unknown(17)), 2);
        assert_eq!(modifier_mask_for_key(Key::Unknown(18)), 1);
        assert!(is_modifier_key(Key::Unknown(16)));
        assert!(is_modifier_key(Key::Unknown(17)));
        assert!(is_modifier_key(Key::Unknown(18)));
    }

    #[test]
    #[cfg(not(target_os = "windows"))]
    fn unknown_16_is_not_shift_off_windows() {
        // Di Linux, Unknown(16) adalah keycode evdev lain (KEY_Q) —
        // JANGAN diperlakukan sebagai Shift.
        assert_eq!(modifier_mask_for_key(Key::Unknown(16)), 0);
        assert!(!is_modifier_key(Key::Unknown(16)));
    }
}

#[cfg(test)]
mod radial_window_tests {
    use super::*;

    #[test]
    fn doc_send_name_parses_tab_number() {
        // PR #10: nama eksekusi tab DOC "send-logo - Tab N".
        assert_eq!(
            parse_doc_send_name("send-logo - Tab 1"),
            Some(("send-logo".to_string(), 1))
        );
        assert_eq!(
            parse_doc_send_name("send-text - Tab 3"),
            Some(("send-text".to_string(), 3))
        );
        assert_eq!(parse_doc_send_name("send-logo"), None);
        assert_eq!(parse_doc_send_name("send-logo - Tab 0"), None);
        assert_eq!(parse_doc_send_name("send-logo - Tab x"), None);
        assert_eq!(parse_doc_send_name("Action/_tb_C-REDAKSI.jsx"), None);
    }

    #[test]
    fn radial_origin_centers_320_window_on_cursor() {
        // C# App.axaml.cs: screenPos - w*scaling/2, w = 320.
        // Layar PC abeng 1280x800, cursor tengah (640,400), scale 1.0
        // → origin (480,240): window 320x320 tepat di tengah cursor.
        assert_eq!(radial_window_origin((640, 400), 1.0), (480, 240));
        // Cursor di pojok kiri-atas: origin boleh negatif (window
        // menempel sebagian di luar layar — Slint/Win32 men-clamp
        // saat tampil; rumus sendiri tidak memotong).
        assert_eq!(radial_window_origin((0, 0), 1.0), (-160, -160));
        // Cursor di pojok kanan-bawah layar 1280x800.
        assert_eq!(radial_window_origin((1280, 800), 1.0), (1120, 640));
    }

    #[test]
    fn radial_origin_scales_with_dpi_factor() {
        // Scale 1.25 (display 125%): setengah = 200px.
        assert_eq!(radial_window_origin((640, 400), 1.25), (440, 200));
        // Scale 1.5: setengah = 240px.
        assert_eq!(radial_window_origin((640, 400), 1.5), (400, 160));
        // Scale 2.0: setengah = 320px — window 640px fisik, origin
        // tetap di tengah cursor (bukan di luar layar untuk cursor
        // tengah).
        assert_eq!(radial_window_origin((640, 400), 2.0), (320, 80));
    }

    #[test]
    fn radial_local_coords_maps_cursor_to_wheel_canvas() {
        // Poll hover (30 Nov 2026): kursor di tengah roda → (160,160).
        assert_eq!(radial_local_coords((640, 400), (480, 240), 1.0), (160.0, 160.0));
        // Sektor timur (wrench, 65px dari pusat) → (225,160).
        assert_eq!(radial_local_coords((705, 400), (480, 240), 1.0), (225.0, 160.0));
        // Sektor utara (45px ke atas, masih dalam band) → (160,115).
        assert_eq!(radial_local_coords((640, 355), (480, 240), 1.0), (160.0, 115.0));
        // Scale 2.0: window 640px fisik, origin (320,80) — kursor
        // tengah tetap (160,160) logis.
        assert_eq!(radial_local_coords((640, 400), (320, 80), 2.0), (160.0, 160.0));
        // Scale 1.25: origin (440,200), kursor tengah → (160,160).
        assert_eq!(radial_local_coords((640, 400), (440, 200), 1.25), (160.0, 160.0));
        // Di luar roda (300px dari pusat) → di luar 0..320, dan
        // update-pointer yang membersihkan hover di deadzone luar.
        assert_eq!(radial_local_coords((940, 400), (480, 240), 1.0), (460.0, 160.0));
        // Scale 0 / negatif → fallback 1.0 (tidak boleh bagi-nol).
        assert_eq!(radial_local_coords((640, 400), (480, 240), 0.0), (160.0, 160.0));
    }

    #[test]
    fn radial_to_front_is_noop_off_windows() {
        // Di luar Windows tidak ada roda C# yang menyaingi — helper
        // harus no-op (false) dan tidak panic.
        assert!(!force_radial_to_front());
    }

    #[test]
    fn hide_from_taskbar_is_noop_off_windows() {
        // Di luar Windows tidak ada taskbar Windows — helper harus
        // no-op (false) dan tidak panic, untuk semua judul window
        // yang disembunyikan (PR #1, 30 Nov 2026).
        assert!(!hide_window_from_taskbar("BMachine — Dynamic Bar"));
        assert!(!hide_window_from_taskbar("BMachine Radial Menu"));
        assert!(!hide_window_from_taskbar("BMachine — Popup"));
        assert!(!hide_window_from_taskbar("BMachine — Theme"));
        assert!(!hide_window_from_taskbar("BMachine — Flyout"));
    }
}

#[cfg(test)]
mod dynamic_bar_tests {
    use super::*;

    fn cards(pairs: &[(&str, &str)]) -> Vec<(String, String)> {
        pairs
            .iter()
            .map(|(id, name)| (id.to_string(), name.to_string()))
            .collect()
    }

    #[test]
    fn first_sync_is_baseline_no_notification() {
        let mut st = BarState::default();
        record_list_sync(&mut st, "list1", "EDITING", &cards(&[("a", "Kartu A"), ("b", "Kartu B")]));
        assert!(st.notifications.is_empty());
        assert_eq!(st.seen_cards["list1"].len(), 2);
    }

    #[test]
    fn second_sync_new_card_notifies_once() {
        let mut st = BarState::default();
        record_list_sync(&mut st, "list1", "EDITING", &cards(&[("a", "Kartu A")]));
        record_list_sync(
            &mut st,
            "list1",
            "EDITING",
            &cards(&[("a", "Kartu A"), ("b", "Kartu B")]),
        );
        assert_eq!(st.notifications.len(), 1);
        assert_eq!(st.notifications[0].kind, "card");
        assert_eq!(st.notifications[0].category, "EDITING");
        assert_eq!(st.notifications[0].title, "Kartu B");
        assert_eq!(st.notifications[0].sub, "Kartu baru di EDITING");
        // Sync ketiga tanpa kartu baru = tidak ada notifikasi lagi.
        record_list_sync(
            &mut st,
            "list1",
            "EDITING",
            &cards(&[("a", "Kartu A"), ("b", "Kartu B")]),
        );
        assert_eq!(st.notifications.len(), 1);
    }

    #[test]
    fn new_cards_capped_per_sync_and_total() {
        let mut st = BarState::default();
        record_list_sync(&mut st, "list1", "EDITING", &cards(&[("a", "A")]));
        // 5 kartu baru sekaligus → maks 3 notifikasi dari sync ini.
        record_list_sync(
            &mut st,
            "list1",
            "EDITING",
            &cards(&[
                ("a", "A"),
                ("b", "B"),
                ("c", "C"),
                ("d", "D"),
                ("e", "E"),
                ("f", "F"),
            ]),
        );
        assert_eq!(st.notifications.len(), 3);
        // Semua kartu tetap tercatat sebagai sudah terlihat.
        assert_eq!(st.seen_cards["list1"].len(), 6);
    }

    #[test]
    fn points_first_call_is_baseline_then_increase_notifies() {
        let mut st = BarState::default();
        assert_eq!(record_points(&mut st, "4180"), None);
        assert!(st.notifications.is_empty());
        // Sama → tidak ada notifikasi.
        assert_eq!(record_points(&mut st, "4180"), None);
        // Naik → notifikasi + delta.
        assert_eq!(record_points(&mut st, "4210"), Some((4180, 4210)));
        assert_eq!(st.notifications.len(), 1);
        assert_eq!(st.notifications[0].kind, "points");
        assert_eq!(st.notifications[0].category, "POINTS");
        assert_eq!(st.notifications[0].title, "Poin bertambah");
        assert_eq!(st.notifications[0].sub, "4180 → 4210");
        // Turun → tidak ada notifikasi (dan baseline ikut turun).
        assert_eq!(record_points(&mut st, "4200"), None);
        assert_eq!(st.notifications.len(), 1);
        // Tidak bisa di-parse → None.
        assert_eq!(record_points(&mut st, "abc"), None);
    }
}

use slint::Model;
use slint::Global;

// ---- Kartu manual Trello (C# ManualCards.Editing) ----
// Parse satu link kartu board -> (id, judul, url). Judul diambil dari
// slug di link (nama asli dari API Trello di Fase 6); kalau tidak
// ada slug, judul = ID. Link kosong/salah -> None.
// Link ditempel apa adanya dipertahankan (domain Trello kantor ikut
// terbawa); bila yang ditempel hanya ID polos, link dibangun dari
// base URL yang dikonfigurasi (lihat trello_api::web_url_for_card).
fn parse_trello_link(link: &str, base_url: &str) -> Option<(String, String, String)> {
    let link = link.trim();
    if link.is_empty() {
        return None;
    }
    if let Some(pos) = link.find("/c/") {
        let rest = &link[pos + 3..];
        let mut parts = rest.split(|c| c == '/' || c == '?' || c == '#');
        let id = parts.next().unwrap_or("").trim();
        if id.is_empty() {
            return None;
        }
        let slug = parts.next().unwrap_or("").trim();
        let title = if slug.is_empty() {
            id.to_string()
        } else {
            slug.replace('-', " ")
        };
        return Some((id.to_string(), title, link.to_string()));
    }
    if link.len() >= 8 && link.chars().all(|c| c.is_ascii_alphanumeric()) {
        return Some((
            link.to_string(),
            link.to_string(),
            trello_api::web_url_for_card(base_url, link),
        ));
    }
    None
}

fn read_str_model(m: slint::ModelRc<slint::SharedString>) -> Vec<slint::SharedString> {
    (0..m.row_count())
        .map(|i| m.row_data(i).unwrap_or_default())
        .collect()
}

fn read_bool_model(m: slint::ModelRc<bool>) -> Vec<bool> {
    (0..m.row_count())
        .map(|i| m.row_data(i).unwrap_or(false))
        .collect()
}

// ================= BATCH (Batch Master) =================

/// Target menu konteks BATCH yang sedang terbuka (dipegang Rust supaya
/// aksi menu tidak bergantung pada binding Slint yang bisa usang).
#[derive(Default, Clone)]
struct BatchCtxTarget {
    panel: Option<batch::BatchPanel>,
    id: String,
    name: String,
    is_dir: bool,
    is_root: bool,
    /// Parent (full path) untuk input inline subfolder baru.
    newfolder_parent: String,
}

/// Target Locker yang menunggu password di dialog (29 Nov 2026):
/// path + panel + mode ("lock"/"unlock"). Password TIDAK disimpan
/// di sini — hanya hidup di argumen callback dialog, lalu hilang.
#[derive(Clone)]
struct LockerPending {
    path: String,
    panel: batch::BatchPanel,
    is_dir: bool,
    mode: String,
}

fn batch_rows_model(rows: &[batch::FlatRow]) -> slint::ModelRc<BatchRow> {
    slint::ModelRc::new(slint::VecModel::from(
        rows.iter()
            .map(|r| BatchRow {
                id: slint::SharedString::from(r.id.as_str()),
                name: slint::SharedString::from(r.name.as_str()),
                path: slint::SharedString::from(r.path.as_str()),
                depth: r.depth,
                is_dir: r.is_dir,
                expanded: r.expanded,
                has_kids: r.has_kids,
                selected: r.selected,
                is_root: r.is_root,
                file_count: r.file_count,
                count_text: slint::SharedString::from(r.count_text.as_str()),
                locked: r.locked,
            })
            .collect::<Vec<_>>(),
    ))
}

/// Dorong seluruh state BATCH ke Slint (dipanggil setelah tiap perubahan).
/// Sel BatchWindow terlepas (tear-off BATCH, 28 Nov 2026).
type BatchWinCell = std::rc::Rc<std::cell::RefCell<Option<BatchWindow>>>;

fn push_batch_to_ui(
    ui: &AppWindow,
    st: &batch::BatchState,
    batch_win: &BatchWinCell,
) {
    push_batch_to_ui_inner(ui, st);
    // Jendela BATCH terlepas (bila ada) ikut diperbarui dari AppWindow.
    sync_batch_to_open_window(batch_win, ui);
}

/// Isi push_batch_to_ui tanpa sinkronisasi window terlepas — dipakai
/// dari closure lintas-thread (Rc tidak Send; yang dikirim adalah
/// Weak<BatchWindow>, lalu sync_batch_window dipanggil manual di sana).
fn push_batch_to_ui_inner(ui: &AppWindow, st: &batch::BatchState) {
    ui.set_src_rows(batch_rows_model(&st.src_rows()));
    ui.set_out_rows(batch_rows_model(&st.out_rows()));
    ui.set_src_name(slint::SharedString::from(st.header_source_name()));
    let out_name = st
        .roots
        .first()
        .and_then(|r| r.output_path.file_name().map(|n| n.to_string_lossy().into_owned()))
        .unwrap_or_default();
    ui.set_selected_output(slint::SharedString::from(out_name));
    ui.set_batch_out_pending(st.any_output_pending());
    ui.set_batch_sel_count(st.selection.ids.len() as i32);
    ui.set_has_manifest(st.has_manifest);
    ui.set_batch_has_snap(st.snap_bat_path().is_some());
    // Working set (dropdown di atas treeview): nama sekolah/folder
    // yang sudah dibuka; indeks = posisi SOURCE aktif di dalamnya
    // (-1 = SOURCE bukan dari working set).
    ui.set_batch_working_set_names(sheet_model(
        st.working_set.iter().map(|e| e.name.clone()).collect(),
    ));
    let ws_idx = st
        .roots
        .first()
        .and_then(|r| {
            let cur = r.source_path.to_string_lossy().to_ascii_lowercase();
            st.working_set
                .iter()
                .position(|e| e.path.to_ascii_lowercase() == cur)
                .map(|i| i as i32)
        })
        .unwrap_or(-1);
    ui.set_batch_working_set_idx(ws_idx);
    // Hitungan file (28 Nov 2026; 29 Nov 2026: tiap panel punya
    // Hitung sendiri — SOURCE dan OUTPUT bisa beda jenis): indeks
    // ComboBox "Hitung" di header kartu SOURCE / OUTPUT.
    let ext_src = batch::valid_file_count_ext(&st.file_count_ext_src);
    let ext_out = batch::valid_file_count_ext(&st.file_count_ext_out);
    ui.set_batch_file_count_ext_src_idx(file_count_ext_idx(ext_src));
    ui.set_batch_file_count_ext_out_idx(file_count_ext_idx(ext_out));
    push_tasks_to_ui(ui, st);
}

/// Indeks ComboBox "Hitung" untuk satu ekstensi ("jpg" 0, "png" 1,
/// "psd" 2, "all"/Semua 3).
fn file_count_ext_idx(ext: &str) -> i32 {
    match ext {
        "png" => 1,
        "psd" => 2,
        "all" => 3,
        _ => 0,
    }
}

/// Terapkan pilihan "Hitung" satu panel (SOURCE/OUTPUT — 29 Nov
/// 2026, abeng: tiap panel punya Hitung sendiri): simpan ke state +
/// DB, hitung ulang angka treeview dari disk (fill_file_counts di
/// src_rows/out_rows); angka daftar tinggal ambil keranjang lain
/// dari cache — tanpa scan ulang.
#[allow(clippy::too_many_arguments)]
fn apply_file_count_ext(
    ui: &AppWindow,
    st: &Arc<Mutex<batch::BatchState>>,
    db: &Option<Arc<Mutex<DatabaseService>>>,
    scan: &Arc<Mutex<RegulerScanState>>,
    batch_win: &BatchWinCell,
    run_active: bool,
    panel_src: bool,
    idx: i32,
) {
    let ext = match idx {
        1 => "png",
        2 => "psd",
        3 => "all",
        _ => "jpg",
    };
    {
        let mut s = st.lock().unwrap();
        if panel_src {
            s.file_count_ext_src = ext.to_string();
        } else {
            s.file_count_ext_out = ext.to_string();
        }
    }
    if let Some(dbm) = db {
        if let Ok(mut g) = dbm.lock() {
            let key = if panel_src {
                "Batch.FileCountExtensionSource"
            } else {
                "Batch.FileCountExtensionOutput"
            };
            let _ = g.set(key, ext, "String");
        }
    }
    push_batch_to_ui(ui, &st.lock().unwrap(), batch_win);
    let sc = scan.lock().unwrap();
    push_reguler_to_ui(ui, &st.lock().unwrap(), &sc, run_active, batch_win);
}

/// Tulis pilihan jenis file yang dihitung (checkbox Settings) ke
/// properti AppWindow — dipakai saat dimuat dari DB dan saat
/// pilihan terakhir dicentang habis (kembalikan pilihan lama).
fn set_batch_count_bools(ui: &AppWindow, exts: &[String]) {
    ui.set_batch_count_jpg(exts.iter().any(|e| e == "jpg"));
    ui.set_batch_count_png(exts.iter().any(|e| e == "png"));
    ui.set_batch_count_psd(exts.iter().any(|e| e == "psd"));
}

/// Baca kombinasi jenis file yang dihitung dari checkbox Settings.
fn batch_count_exts_from_ui(ui: &AppWindow) -> Vec<String> {
    let mut out: Vec<String> = Vec::new();
    if ui.get_batch_count_jpg() {
        out.push("jpg".to_string());
    }
    if ui.get_batch_count_png() {
        out.push("png".to_string());
    }
    if ui.get_batch_count_psd() {
        out.push("psd".to_string());
    }
    out
}

/// Salin SELURUH state BATCH dari AppWindow ke BatchWindow terlepas.
/// Satu-satunya sumber kebenaran = AppWindow; window terlepas hanya
/// cermin — callback-nya meneruskan ke AppWindow via invoke_* (Rust),
/// jadi semua perubahan state mengalir lewat handler AppWindow.
fn sync_batch_window(w: &BatchWindow, ui: &AppWindow) {
    // Jangan sentuh window mati (crash window terlepas, 29 Nov
    // 2026): set properti apa pun akan mengotori window properties
    // dan winit panic di set_title/position saat evaluasi berikutnya.
    if !batch_window_alive(w) {
        return;
    }
    w.set_src_rows(ui.get_src_rows());
    w.set_out_rows(ui.get_out_rows());
    w.set_src_name(ui.get_src_name());
    w.set_selected_output(ui.get_selected_output());
    w.set_batch_out_pending(ui.get_batch_out_pending());
    w.set_batch_sel_count(ui.get_batch_sel_count());
    w.set_has_manifest(ui.get_has_manifest());
    w.set_batch_has_snap(ui.get_batch_has_snap());
    w.set_batch_working_set_names(ui.get_batch_working_set_names());
    w.set_batch_working_set_idx(ui.get_batch_working_set_idx());
    w.set_batch_file_count_ext_src_idx(ui.get_batch_file_count_ext_src_idx());
    w.set_batch_file_count_ext_out_idx(ui.get_batch_file_count_ext_out_idx());
    w.set_newfolder_open(ui.get_newfolder_open());
    w.set_newfolder_panel(ui.get_newfolder_panel());
    w.set_newfolder_parent(ui.get_newfolder_parent());
    w.set_newfolder_name(ui.get_newfolder_name());
    w.set_ctx_node(ui.get_ctx_node());
    w.set_ctx_node_id(ui.get_ctx_node_id());
    w.set_ctx_panel(ui.get_ctx_panel());
    w.set_ctx_is_dir(ui.get_ctx_is_dir());
    w.set_ctx_is_root(ui.get_ctx_is_root());
    w.set_ctx_can_lock(ui.get_ctx_can_lock());
    w.set_ctx_has_locked(ui.get_ctx_has_locked());
    w.set_locker_open(ui.get_locker_open());
    w.set_locker_mode(ui.get_locker_mode());
    w.set_locker_target_name(ui.get_locker_target_name());
    w.set_locker_password(ui.get_locker_password());
    w.set_reguler_scan_rows(ui.get_reguler_scan_rows());
    w.set_reguler_scan_status(ui.get_reguler_scan_status());
    w.set_reguler_filter(ui.get_reguler_filter());
    w.set_reguler_months(ui.get_reguler_months());
    w.set_reguler_month_idx(ui.get_reguler_month_idx());
    w.set_batch_scripts(ui.get_batch_scripts());
    w.set_batch_running(ui.get_batch_running());
}

/// Sinkronkan ke BatchWindow bila sedang terlepas (no-op bila tidak).
fn sync_batch_to_open_window(cell: &BatchWinCell, ui: &AppWindow) {
    // Probe dulu: bila window sudah mati dari luar, buang (Forja
    // kembali ke dashboard) alih-alih menyentuh handle mati.
    // Borrow pertama dilepas sebelum drop (NLL) supaya tidak bentrok
    // dengan borrow_mut di drop_dead_batch_window.
    let alive = cell.borrow().as_ref().map(batch_window_alive).unwrap_or(true);
    if !alive {
        drop_dead_batch_window(cell, ui);
        return;
    }
    if let Some(w) = cell.borrow().as_ref() {
        sync_batch_window(w, ui);
    }
}

/// Sel DocWindow terlepas (tear-off DOC, 28 Nov 2026) — pola sama
/// seperti BatchWinCell.
type DocWinCell = std::rc::Rc<std::cell::RefCell<Option<DocWindow>>>;

/// Dorong state redaksi aktif (DocManager) ke AppWindow.
fn push_doc_to_ui(ui: &AppWindow, mgr: &DocManager) {
    let titles: Vec<String> = mgr.tabs.iter().map(|t| t.title.clone()).collect();
    ui.set_doc_tab_titles(sheet_model(titles));
    ui.set_doc_tab_idx(mgr.active_index as i32);
    if let Some(t) = mgr.active_tab() {
        ui.set_doc_school(slint::SharedString::from(t.name.clone()));
        ui.set_doc_address(slint::SharedString::from(t.address.clone()));
        ui.set_doc_logo_path(slint::SharedString::from(t.logo_path.clone()));
        ui.set_doc_logo2_path(slint::SharedString::from(t.logo_path2.clone()));
        ui.set_doc_show_second_logo(t.show_second_logo);
        ui.set_doc_logo_exists(
            !t.logo_path.trim().is_empty() && std::path::Path::new(&t.logo_path).exists(),
        );
        ui.set_doc_logo2_exists(
            !t.logo_path2.trim().is_empty() && std::path::Path::new(&t.logo_path2).exists(),
        );
    }
}

/// Simpan SEMUA tab redaksi ke DB (key port `Doc.Tabs`, JSON array).
fn persist_doc_tabs(db: &Option<Arc<Mutex<DatabaseService>>>, mgr: &DocManager) {
    let Some(dbm) = db else { return };
    if let Ok(mut g) = dbm.lock() {
        let _ = g.set("Doc.Tabs", &mgr.to_json(), "String");
    }
}

/// Simpan daftar teks sumber pengaturan DOC ke DB (key port
/// `Doc.NameSources` / `Doc.AddressSources`, JSON array string).
fn persist_doc_sources(db: &Option<Arc<Mutex<DatabaseService>>>, mgr: &DocManager) {
    let Some(dbm) = db else { return };
    if let Ok(mut g) = dbm.lock() {
        if let Ok(json) = serde_json::to_string(&mgr.name_sources) {
            let _ = g.set("Doc.NameSources", &json, "String");
        }
        if let Ok(json) = serde_json::to_string(&mgr.address_sources) {
            let _ = g.set("Doc.AddressSources", &json, "String");
        }
    }
}

/// Salin SELURUH state DOC dari AppWindow ke DocWindow terlepas.
/// Satu-satunya sumber kebenaran = AppWindow; window terlepas hanya
/// cermin — callback-nya meneruskan ke AppWindow via invoke_* (Rust),
/// jadi semua perubahan state mengalir lewat handler AppWindow.
fn sync_doc_window(w: &DocWindow, ui: &AppWindow) {
    // Jangan sentuh window mati (crash window terlepas, 29 Nov 2026).
    if !doc_window_alive(w) {
        return;
    }
    w.set_doc_school(ui.get_doc_school());
    w.set_doc_address(ui.get_doc_address());
    w.set_doc_tab_titles(ui.get_doc_tab_titles());
    w.set_doc_tab_idx(ui.get_doc_tab_idx());
    w.set_doc_show_second_logo(ui.get_doc_show_second_logo());
    w.set_doc_logo_path(ui.get_doc_logo_path());
    w.set_doc_logo2_path(ui.get_doc_logo2_path());
    w.set_doc_logo_exists(ui.get_doc_logo_exists());
    w.set_doc_logo2_exists(ui.get_doc_logo2_exists());
    w.set_doc_names(ui.get_doc_names());
    w.set_doc_paths(ui.get_doc_paths());
    w.set_doc_exists(ui.get_doc_exists());
    // doc-sel-idx (pilihan di daftar DOKUMEN) sengaja TIDAK disalin:
    // itu state lokal LogPanelView, bukan AppWindow; di window
    // terlepas pilihannya mulai dari -1 (tidak ada yang dipilih).
}

/// Sinkronkan ke DocWindow bila sedang terlepas (no-op bila tidak).
fn sync_doc_to_open_window(cell: &DocWinCell, ui: &AppWindow) {
    // Sama seperti sync_batch_to_open_window (crash window terlepas,
    // 29 Nov 2026): window mati dibuang, bukan disentuh.
    let alive = cell.borrow().as_ref().map(doc_window_alive).unwrap_or(true);
    if !alive {
        drop_dead_doc_window(cell, ui);
        return;
    }
    if let Some(w) = cell.borrow().as_ref() {
        sync_doc_window(w, ui);
    }
}

/// Simpan daftar TAMBAHAN MASTER ke DB (key port `Paths.AdditionalMaster`,
/// JSON array `StoredPathEntry` — bentuk sama dengan C#).
fn persist_additional_master(
    db: &Option<Arc<Mutex<DatabaseService>>>,
    entries: &[panel_extra::AdditionalMasterEntry],
) {
    let Some(dbm) = db else { return };
    if let Ok(mut g) = dbm.lock() {
        if let Ok(json) = serde_json::to_string(entries) {
            let _ = g.set("Paths.AdditionalMaster", &json, "String");
        }
    }
}

/// Simpan daftar DOKUMEN panel ke DB (key port `Panel.Dokumen`).
fn persist_panel_docs(db: &Option<Arc<Mutex<DatabaseService>>>, docs: &[panel_extra::DokumenEntry]) {
    let Some(dbm) = db else { return };
    if let Ok(mut g) = dbm.lock() {
        if let Ok(json) = serde_json::to_string(docs) {
            let _ = g.set("Panel.Dokumen", &json, "String");
        }
    }
}

/// Dorong grup TAMBAHAN MASTER + DOKUMEN Panel Samping ke UI.
/// `search` = isi `master-search` saat ini (filter nama/path,
/// case-insensitive, ala C# `MasterSearchText`); `view_map` diisi peta
/// indeks tampilan -> indeks asli supaya callback am-* (yang menerima
/// indeks tampilan) menyentuh entri yang benar.
fn push_panel_extra_to_ui(
    ui: &AppWindow,
    master: &[panel_extra::AdditionalMasterEntry],
    docs: &[panel_extra::DokumenEntry],
    search: &str,
    view_map: &Arc<Mutex<Vec<usize>>>,
) {
    let q = search.trim().to_lowercase();
    let mut names: Vec<slint::SharedString> = Vec::new();
    let mut paths: Vec<slint::SharedString> = Vec::new();
    let mut colors: Vec<slint::Color> = Vec::new();
    let mut icons: Vec<slint::SharedString> = Vec::new();
    let mut map: Vec<usize> = Vec::new();
    for (i, e) in master.iter().enumerate() {
        if !q.is_empty() {
            let hay = format!("{} {}", e.display_name(), e.path).to_lowercase();
            if !hay.contains(&q) {
                continue;
            }
        }
        names.push(slint::SharedString::from(e.display_name()));
        paths.push(slint::SharedString::from(e.path.clone()));
        let (r, g, b) =
            panel_extra::parse_hex_color(&e.effective_color()).unwrap_or((0x4A, 0x9E, 0xFF));
        colors.push(slint::Color::from_rgb_u8(r, g, b));
        icons.push(slint::SharedString::from(e.effective_icon()));
        map.push(i);
    }
    *view_map.lock().unwrap() = map;
    ui.set_am_names(slint::ModelRc::new(slint::VecModel::from_slice(&names)));
    ui.set_am_paths(slint::ModelRc::new(slint::VecModel::from_slice(&paths)));
    ui.set_am_colors(slint::ModelRc::new(slint::VecModel::from_slice(&colors)));
    ui.set_am_icons(slint::ModelRc::new(slint::VecModel::from_slice(&icons)));
    ui.set_doc_names(sheet_model(
        docs.iter().map(|d| d.file_name()).collect(),
    ));
    ui.set_doc_paths(sheet_model(docs.iter().map(|d| d.path.clone()).collect()));
    ui.set_doc_exists(sheet_model_bool(
        docs.iter().map(|d| Path::new(&d.path).exists()).collect(),
    ));
}

/// Dorong ulang grup panel dari state + `master-search` UI saat ini.
/// Tree Master Browser ikut dibangun ulang dari daftar yang sama
/// (C# `MasterPathsChangedMessage` → `LoadMasterNodes`): tiap
/// perubahan path tambahan (tambah/hapus/pindah/rename/ganti
/// warna/ikon) maupun perubahan search ikut me-refresh tree.
fn repush_panel_extra(
    ui: &AppWindow,
    master: &Arc<Mutex<Vec<panel_extra::AdditionalMasterEntry>>>,
    docs: &Arc<Mutex<Vec<panel_extra::DokumenEntry>>>,
    view_map: &Arc<Mutex<Vec<usize>>>,
    tree: &Arc<Mutex<master_tree::MasterTreeState>>,
    main_path: &Arc<Mutex<String>>,
) {
    let search = ui.get_master_search().to_string();
    push_panel_extra_to_ui(
        ui,
        &master.lock().unwrap(),
        &docs.lock().unwrap(),
        &search,
        view_map,
    );
    let (entries, main) = {
        let entries = master.lock().unwrap().clone();
        let main = main_path.lock().unwrap().clone();
        (entries, main)
    };
    {
        let mut t = tree.lock().unwrap();
        t.rebuild(&entries, &main, &search);
        push_master_tree_to_ui(ui, &t);
    }
}

/// Dorong baris tree Master Browser ke Slint (array sejajar:
/// `mb-rows` + warna/ikon root — pola sama seperti `am-*`).
fn push_master_tree_to_ui(ui: &AppWindow, tree: &master_tree::MasterTreeState) {
    let rows = tree.flatten();
    ui.set_mb_rows(master_rows_model(&rows));
    let colors: Vec<slint::Color> = rows
        .iter()
        .map(|r| {
            if r.is_root {
                panel_extra::parse_hex_color(&r.color)
                    .map(|(a, b, c)| slint::Color::from_rgb_u8(a, b, c))
                    .unwrap_or_else(|| {
                        slint::Color::from_rgb_u8(0x4A, 0x9E, 0xFF)
                    })
            } else {
                slint::Color::default()
            }
        })
        .collect();
    ui.set_mb_colors(slint::ModelRc::new(slint::VecModel::from(colors)));
    ui.set_mb_icons(sheet_model(
        rows.iter().map(|r| r.icon.clone()).collect(),
    ));
}

fn master_rows_model(rows: &[master_tree::MasterFlatRow]) -> slint::ModelRc<BatchRow> {
    slint::ModelRc::new(slint::VecModel::from(
        rows.iter()
            .map(|r| BatchRow {
                id: slint::SharedString::from(r.id.as_str()),
                name: slint::SharedString::from(r.name.as_str()),
                path: slint::SharedString::from(r.path.as_str()),
                depth: r.depth,
                is_dir: r.is_dir,
                expanded: r.expanded,
                has_kids: r.has_kids,
                selected: r.selected,
                is_root: r.is_root,
                // Tree master tidak menghitung isi file (bukan tree
                // BATCH) dan tidak memakai badge Locker.
                file_count: -1,
                count_text: slint::SharedString::from(""),
                locked: false,
            })
            .collect::<Vec<_>>(),
    ))
}

/// Petakan indeks tampilan (hasil filter search) ke indeks asli daftar master.
fn panel_master_real_idx(view_map: &Arc<Mutex<Vec<usize>>>, view_idx: i32) -> Option<usize> {
    if view_idx < 0 {
        return None;
    }
    view_map.lock().unwrap().get(view_idx as usize).copied()
}

/// Simpan daftar Folder Reguler ke DB (JSON array RegulerDir).
fn persist_reguler_dirs(db: &Option<Arc<Mutex<DatabaseService>>>, dirs: &[batch::RegulerDir]) {
    let Some(dbm) = db else { return };
    if let Ok(mut g) = dbm.lock() {
        if let Ok(json) = serde_json::to_string(dirs) {
            let _ = g.set("Batch.FolderReguler", &json, "String");
        }
    }
}

/// Simpan working set (dropdown treeview) ke DB `Batch.WorkingSet`.
fn persist_working_set(db: &Option<Arc<Mutex<DatabaseService>>>, set: &[batch::WorkingSetEntry]) {
    let Some(dbm) = db else { return };
    if let Ok(mut g) = dbm.lock() {
        if let Ok(json) = serde_json::to_string(set) {
            let _ = g.set("Batch.WorkingSet", &json, "String");
        }
    }
}

/// State scan popup Kelola Folder Reguler (tahap 4).
struct RegulerScanState {
    dir: String,
    all: Vec<batch::RegulerRow>,
    filter: String,
    month: String,
    scanning: bool,
}

/// Jalankan scan satu direktori reguler di thread latar (supaya UI
/// tidak lag — master_creator: _RegularScanWorker). Hasil dikirim
/// lewat channel; timer 250ms membacanya.
/// `master_dirs` = folder lib master PSD (induk template master)
/// untuk `best_psd` tiap baris (ala Master Creator).
fn spawn_reguler_scan(
    dir: &str,
    rx_holder: &Arc<Mutex<Option<std::sync::mpsc::Receiver<(String, Vec<batch::RegulerRow>)>>>>,
    master_dirs: Vec<std::path::PathBuf>,
) {
    let (tx, rx) = std::sync::mpsc::channel::<(String, Vec<batch::RegulerRow>)>();
    *rx_holder.lock().unwrap() = Some(rx);
    let dir_owned = dir.to_string();
    std::thread::spawn(move || {
        let rows = batch::scan_reguler(std::path::Path::new(&dir_owned), &master_dirs);
        let _ = tx.send((dir_owned, rows));
    });
}

/// Muat cache scan Folder Reguler dari DB `Batch.FolderReguler.Cache`.
fn load_reguler_cache(db: &Option<Arc<Mutex<DatabaseService>>>) -> Option<batch::RegulerCache> {
    let dbm = db.as_ref()?;
    let g = dbm.lock().ok()?;
    let v = g.get("Batch.FolderReguler.Cache")?;
    serde_json::from_str::<batch::RegulerCache>(v.as_str()).ok()
}

/// Simpan cache scan Folder Reguler ke DB.
fn save_reguler_cache(
    db: &Option<Arc<Mutex<DatabaseService>>>,
    cache: &batch::RegulerCache,
) {
    let Some(dbm) = db else { return };
    if let Ok(mut g) = dbm.lock() {
        if let Ok(json) = serde_json::to_string(cache) {
            let _ = g.set("Batch.FolderReguler.Cache", &json, "String");
        }
    }
}

/// Refresh INKREMENTAL Folder Reguler (28 Nov 2026, temuan
/// master_creator): daftar sudah tampil dari cache; worker latar
/// membandingkan fingerprint murah (daftar + mtime folder bulan
/// saja) dan hanya memindai ulang bulan yang berubah/baru;
/// bulan hilang dibuang barisnya. Selesai diam-diam; toast kecil
/// hanya kalau ada sekolah baru/hilang. Jangan tumpuk dengan scan
/// penuh yang sedang jalan (guard `scanning`).
#[allow(clippy::too_many_arguments)]
fn spawn_reguler_incremental(
    dir: String,
    cache: batch::RegulerCache,
    db: Option<Arc<Mutex<DatabaseService>>>,
    st: Arc<Mutex<batch::BatchState>>,
    scan_state: Arc<Mutex<RegulerScanState>>,
    ui_weak: slint::Weak<AppWindow>,
    batch_win: BatchWinCell,
) {
    // Weak (Send) — Rc di BatchWinCell tidak boleh masuk thread
    // (pola sama seperti handler pick-folder).
    let batch_w = batch_win.borrow().as_ref().map(|w| w.as_weak());
    std::thread::spawn(move || {
        {
            let sc = scan_state.lock().unwrap();
            if sc.scanning {
                return;
            }
        }
        let root = std::path::Path::new(&dir);
        let new_fps = batch::reguler_month_fingerprints(root);
        let (mut changed, removed) = batch::reguler_cache_diff(&cache, &new_fps);
        // Migrasi cache lama (sebelum hitungan file, counts_v == 0,
        // atau sebelum analisis MC, counts_v == 1): baris cache
        // tidak punya hitungan / field MC — pindai ulang SEMUA bulan
        // sekali supaya terisi, lalu cache tersimpan counts_v = 2.
        if cache.counts_v < 2 {
            changed = new_fps.iter().map(|fp| fp.name.clone()).collect();
        }
        if changed.is_empty() && removed.is_empty() {
            eprintln!("[reguler-refresh] {}: tidak ada perubahan ({} bulan, {} baris dari cache)",
                dir, cache.months.len(), cache.rows.len());
            return;
        }
        eprintln!(
            "[reguler-refresh] {}: bulan berubah/baru={:?} hilang={:?} — hanya bulan itu yang dipindai ulang",
            dir, changed, removed
        );
        {
            let mut sc = scan_state.lock().unwrap();
            sc.scanning = true;
        }
        let mut fresh: Vec<batch::RegulerRow> = Vec::new();
        let master_dirs = master_lib_dirs(&db);
        for bulan in &changed {
            fresh.extend(batch::scan_reguler_month(
                root,
                bulan,
                &root.join(bulan),
                &master_dirs,
            ));
        }
        let old_rows = cache.rows.clone();
        let rows = batch::reguler_merge_rows(&old_rows, &changed, &removed, fresh);
        let old_paths: std::collections::HashSet<&str> =
            old_rows.iter().map(|r| r.path.as_str()).collect();
        let new_paths: std::collections::HashSet<&str> =
            rows.iter().map(|r| r.path.as_str()).collect();
        let n_added = new_paths.difference(&old_paths).count();
        let n_removed = old_paths.difference(&new_paths).count();
        let new_cache = batch::RegulerCache {
            dir: dir.clone(),
            scanned_at: batch::now_unix(),
            months: new_fps,
            rows: rows.clone(),
            counts_v: 2,
        };
        save_reguler_cache(&db, &new_cache);
        let toast = if n_added > 0 && n_removed > 0 {
            format!(
                "Folder Reguler diperbarui: {} sekolah baru, {} dihapus.",
                n_added, n_removed
            )
        } else if n_added > 0 {
            format!("Folder Reguler diperbarui: {} sekolah baru.", n_added)
        } else if n_removed > 0 {
            format!("Folder Reguler diperbarui: {} sekolah dihapus.", n_removed)
        } else {
            String::new()
        };
        let _ = ui_weak.upgrade_in_event_loop(move |ui| {
            {
                let mut sc = scan_state.lock().unwrap();
                sc.all = rows;
                sc.scanning = false;
            }
            let s = st.lock().unwrap();
            let sc = scan_state.lock().unwrap();
            push_reguler_to_ui_inner(&ui, &s, &sc, false);
            if let Some(w) = batch_w.as_ref().and_then(|w| w.upgrade()) {
                sync_batch_window(&w, &ui);
            }
            if !toast.is_empty() {
                ui.set_toast(slint::SharedString::from(toast));
            }
        });
    });
}

/// Jadikan satu folder sekolah sebagai SOURCE BATCH (jalur cepat
/// daftar Folder Reguler / dropdown working set): resolusi PILIHAN
/// dulu (master_creator `_resolve_pilihan_dir`) — kalau sekolah
/// punya subfolder PILIHAN, sumbernya folder PILIHAN itu (treeview
/// menampilkan isinya; output ke folder sekolah); kalau tidak ada,
/// pakai folder sekolah apa adanya dan jangan gagal. Nama working
/// set tetap nama sekolah yang dipilih user. Tutup popup Kelola
/// bila terbuka; dorong UI + toast.
#[allow(clippy::too_many_arguments)]
/// Nama fitur Forja/Kaze (29 Nov 2026, abeng): "Kaze" saat salah
/// satu varian Sakuga aktif, "Forja" bila bukan — dipakai
/// toast/pesan Rust supaya konsisten dengan label Slint
/// (Design.forja-name, diisi theme::apply_appearance).
fn forja_name(ui: &AppWindow) -> &'static str {
    if theme::is_sakuga_preset(ui.get_app_theme_preset().as_str()) {
        "Kaze"
    } else {
        "Forja"
    }
}

fn load_school_as_source(
    ui: &AppWindow,
    st: &Arc<Mutex<batch::BatchState>>,
    db: &Option<Arc<Mutex<DatabaseService>>>,
    batch_win: &BatchWinCell,
    path: &str,
    school: &str,
    active_dir: Option<&str>,
) {
    let msg = {
        let mut s = st.lock().unwrap();
        let p = std::path::PathBuf::from(path);
        if !p.is_dir() {
            format!("Folder sekolah tidak ditemukan: {}", path)
        } else {
            if let Some(dir) = active_dir {
                s.reguler_active = dir.to_string();
            }
            let resolved = batch::resolve_pilihan_dir(&p).unwrap_or_else(|| p.clone());
            s.add_folder_named(&resolved, school);
            format!("Folder Reguler: {}", school)
        }
    };
    if let Some(dir) = active_dir {
        if let Some(dbm) = db {
            if let Ok(mut g) = dbm.lock() {
                let _ = g.set("Batch.FolderReguler.Active", dir, "String");
            }
        }
    }
    let ws = st.lock().unwrap().working_set.clone();
    persist_working_set(db, &ws);
    push_batch_to_ui(ui, &st.lock().unwrap(), batch_win);
    sync_batch_to_open_window(batch_win, ui);
    ui.set_toast(slint::SharedString::from(msg));
}

/// Dorong state Folder Reguler ke Slint: daftar sekolah hasil scan
/// (sudah difilter — dibaca tampilan daftar BATCH) + daftar bulan +
/// status scan. Daftar DIREKTORI (popup Kelola) DIHAPUS 29 Nov 2026
/// (abeng: Kelola = buka treeview, bukan popup) — `run_active`
/// dipertahankan sebagai `_run_active` supaya 18 call-site tidak
/// perlu diubah; dulu dipakai status "inuse" direktori popup.
fn push_reguler_to_ui(
    ui: &AppWindow,
    st: &batch::BatchState,
    scan: &RegulerScanState,
    _run_active: bool,
    batch_win: &BatchWinCell,
) {
    push_reguler_to_ui_inner(ui, st, scan, _run_active);
    sync_batch_to_open_window(batch_win, ui);
}

/// Isi push_reguler_to_ui tanpa sinkronisasi window terlepas
/// (alasan sama seperti push_batch_to_ui_inner).
/// Baris Daftar untuk UI + klik: hasil scan Folder Reguler, atau
/// (bila scan kosong — DB asli tidak punya kunci
/// `Batch.FolderReguler`, jadi tidak ada yang di-scan) sekolah
/// working-set. Tanpa fallback ini Daftar kosong setelah tambah
/// sekolah lewat "Pilih Folder" lalu kembali (28 Nov 2026), padahal
/// sekolahnya sudah ada di working set. Mengembalikan (baris,
/// dari-working-set?) — baris fallback tidak punya hitungan file
/// (file_count -1 = tidak tampil).
fn reguler_display_rows(
    st: &batch::BatchState,
    scan: &RegulerScanState,
) -> (Vec<batch::RegulerRow>, bool) {
    let filtered = batch::filter_reguler_rows(&scan.all, &scan.filter, &scan.month);
    if !filtered.is_empty() || !scan.month.is_empty() {
        return (filtered, false);
    }
    let q = scan.filter.trim().to_ascii_lowercase();
    let rows: Vec<batch::RegulerRow> = st
        .working_set
        .iter()
        .filter(|e| q.is_empty() || e.name.to_ascii_lowercase().contains(&q))
        .map(|e| batch::RegulerRow {
            bulan: String::new(),
            marketing: String::new(),
            sekolah: e.name.clone(),
            path: e.path.clone(),
            counts: batch::FileCounts::default(),
            // Baris fallback (working set, tanpa scan): analisis MC
            // dihitung dari nama saja — nomor + jenis tetap berguna
            // untuk filter cari; NOTE/PSD tidak dicari di sini.
            number: crate::mc_scan::parse_prefix_number(&e.name),
            kind: crate::mc_scan::detect_kind(&e.name).label().to_string(),
            note_codes: String::new(),
            best_psd: String::new(),
        })
        .collect();
    // Dedup per nama sekolah (28 Nov 2026): satu sekolah bisa punya
    // DUA entri working set — folder sekolahnya (dari "Pilih Folder")
    // dan subfolder PILIHAN-nya (dari klik baris Daftar, yang me-resolve
    // ke PILIHAN via resolve_pilihan_dir). Daftar menampilkan SEKOLAH,
    // jadi nama yang sama hanya boleh muncul sekali (entri terbaru menang).
    let mut seen: std::collections::HashSet<String> = std::collections::HashSet::new();
    let rows: Vec<batch::RegulerRow> = rows
        .into_iter()
        .filter(|r| seen.insert(r.sekolah.to_ascii_lowercase()))
        .collect();
    let is_fallback = !rows.is_empty();
    (rows, is_fallback)
}

fn push_reguler_to_ui_inner(
    ui: &AppWindow,
    st: &batch::BatchState,
    scan: &RegulerScanState,
    _run_active: bool,
) {
    let (filtered, is_fallback) = reguler_display_rows(st, scan);
    let rows: Vec<RegulerSchoolRow> = filtered
        .iter()
        .map(|r| RegulerSchoolRow {
            bulan: slint::SharedString::from(r.bulan.as_str()),
            marketing: slint::SharedString::from(r.marketing.as_str()),
            sekolah: slint::SharedString::from(r.sekolah.as_str()),
            path: slint::SharedString::from(r.path.as_str()),
            // Angka dari cache scan (keranjang ekstensi pilihan
            // SOURCE — Daftar = sekolah sumber); cache lama (counts 0
            // semua) dimigrasikan refresh inkremental sekali
            // (counts_v) sebelum tampil di sini.
            // Baris fallback (working set) belum dihitung → -1.
            file_count: if is_fallback {
                -1
            } else {
                r.counts.get(&st.file_count_ext_src) as i32
            },
            // Analisis MC: jenis + kode NOTE + basename PSD master
            // (path lengkap disimpan di cache, tampil cukup namanya);
            // number -1 = tidak ada nomor prefix.
            kind: slint::SharedString::from(r.kind.as_str()),
            note_codes: slint::SharedString::from(r.note_codes.as_str()),
            best_psd: slint::SharedString::from(
                std::path::Path::new(&r.best_psd)
                    .file_name()
                    .map(|n| n.to_string_lossy().into_owned())
                    .unwrap_or_default()
                    .as_str(),
            ),
            number: r.number.map(|n| n as i32).unwrap_or(-1),
        })
        .collect();
    let row_count = rows.len();
    ui.set_reguler_scan_rows(slint::ModelRc::new(slint::VecModel::from(rows)));
    let mut months = vec!["Semua bulan".to_string()];
    months.extend(batch::reguler_months(&scan.all));
    let month_idx = if scan.month.is_empty() {
        0
    } else {
        months
            .iter()
            .position(|m| m == &scan.month)
            .map(|i| i as i32)
            .unwrap_or(0)
    };
    ui.set_reguler_months(sheet_model(months));
    ui.set_reguler_month_idx(month_idx);
    let status = if scan.scanning {
        "Memindai…".to_string()
    } else if row_count == 0 && scan.dir.is_empty() {
        "Pilih direktori dulu".to_string()
    } else if row_count == 0 {
        "Tidak ada sekolah".to_string()
    } else {
        format!("{} sekolah", row_count)
    };
    ui.set_reguler_scan_status(slint::SharedString::from(status.as_str()));
}

/// Dorong daftar tugas Task Manager ke Slint (dipanggil dari
/// push_batch_to_ui + timer drain saat ada pesan run baru).
/// Model baris tugas untuk Slint (dipakai window utama + panel Tugas
/// terpisah — satu builder supaya isinya selalu sama).
fn task_rows_model(st: &batch::BatchState) -> Vec<TaskRow> {
    st.tasks
        .iter()
        .map(|t| {
            let phases = t
                .phases
                .iter()
                .map(|p| {
                    let mark = match p.state {
                        batch::PhaseState::Done => "✓",
                        batch::PhaseState::Running => "▶",
                        batch::PhaseState::Failed => "✗",
                        batch::PhaseState::Waiting => "…",
                        batch::PhaseState::Pending => "○",
                    };
                    format!("{} {}", mark, p.label)
                })
                .collect::<Vec<_>>()
                .join("  ·  ");
            let lines = t.lines.iter().rev().take(3).cloned().collect::<Vec<_>>();
            let lines = lines.into_iter().rev().collect::<Vec<_>>().join("\n");
            TaskRow {
                id: slint::SharedString::from(t.id.as_str()),
                title: slint::SharedString::from(t.title.as_str()),
                state: slint::SharedString::from(t.state_key()),
                state_label: slint::SharedString::from(t.state_label()),
                progress: t.progress,
                phases: slint::SharedString::from(phases.as_str()),
                followup: slint::SharedString::from(
                    t.followups.first().map(|s| s.as_str()).unwrap_or(""),
                ),
                lines: slint::SharedString::from(lines.as_str()),
            }
        })
        .collect()
}

fn push_tasks_to_ui(ui: &AppWindow, st: &batch::BatchState) {
    ui.set_task_rows(slint::ModelRc::new(slint::VecModel::from(
        task_rows_model(st),
    )));
}

/// Dorong tugas ke panel Tugas terpisah (bila sedang terbuka). Dipanggil
/// di samping push_tasks_to_ui di semua titik yang mengubah tugas.
fn push_tasks_to_panel(
    cell: &std::rc::Rc<std::cell::RefCell<Option<TaskManagerWindow>>>,
    st: &batch::BatchState,
) {
    if let Some(w) = cell.borrow().as_ref() {
        w.set_task_rows(slint::ModelRc::new(slint::VecModel::from(
            task_rows_model(st),
        )));
    }
}

/// Posisi panel Tugas terpisah (tahap 5, master_creator
/// _position_task_panel: dock + main_geom + gap): menempel di KANAN
/// window utama + gap 8px (logis), y sejajar atas window utama.
/// Hasil physical px untuk set_position; clamp >= 0.
fn dock_task_panel_pos(ui: &AppWindow) -> (i32, i32) {
    let win = ui.window();
    let pos = win.position();
    let size = win.size();
    let gap = 8;
    ((pos.x + size.width as i32 + gap).max(0), pos.y.max(0))
}

/// Buka (atau buka-ulang) TaskManagerWindow: window OS terpisah di
/// samping window utama. Pola sama seperti open_dynamic_bar_window:
/// buka-ulang setelah tutup selalu buat window baru; posisi dihitung
/// dari geometri window utama saat dibuka.
#[allow(clippy::too_many_arguments)]
fn open_task_manager_window(
    ui: &AppWindow,
    cell: &std::rc::Rc<std::cell::RefCell<Option<TaskManagerWindow>>>,
    visible: &std::rc::Rc<std::cell::Cell<bool>>,
    st: &Arc<Mutex<batch::BatchState>>,
    handle: &Arc<batch_exec::BatchRunHandle>,
    db: &Option<Arc<Mutex<DatabaseService>>>,
    pl: &Arc<Mutex<ProcessLogService>>,
    batch_win: &BatchWinCell,
) {
    // Bersihkan slot bila panel ditandai tertutup — buka-ulang selalu
    // buat window baru (reuse hide→show tidak andal). Borrow dilepas
    // sebelum push_tasks_to_panel di bawah (borrow_mut yang ditahan
    // sambil borrow() = panic "RefCell already mutably borrowed").
    if !visible.get() {
        *cell.borrow_mut() = None;
    }
    if cell.borrow().is_none() {
        if let Ok(w) = TaskManagerWindow::new() {
            let ui_weak = ui.as_weak();
            let st_c = st.clone();
            let handle_c = handle.clone();
            let pl_c = pl.clone();
            let cell_c = cell.clone();
            // Batalkan tugas dari panel (logika sama dengan tombol
            // Batalkan di kartu tugas window utama).
            w.on_cancel(move |id| {
                let Some(ui) = ui_weak.upgrade() else {
                    return;
                };
                batch_task_cancel_ui(&ui, &st_c, &handle_c, &pl_c, &cell_c, id.as_str());
            });
            let ui_weak = ui.as_weak();
            let st_f = st.clone();
            let handle_f = handle.clone();
            let db_f = db.clone();
            let pl_f = pl.clone();
            let cell_f = cell.clone();
            let vis_f = visible.clone();
            let batch_win_f = batch_win.clone();
            // Lanjutan (follow-up) dari panel — sama seperti tombol
            // "Lanjutkan" di kartu / BUAT MASTER di panel OUTPUT.
            w.on_followup(move |id| {
                let Some(ui) = ui_weak.upgrade() else {
                    return;
                };
                batch_task_followup_ui(
                    &ui, &st_f, &handle_f, &db_f, &pl_f, &cell_f, &vis_f, id.as_str(),
                    &batch_win_f,
                );
            });
            let ui_weak = ui.as_weak();
            let cell_close = cell.clone();
            let vis_close = visible.clone();
            // × di panel: sembunyikan window + bersihkan slot agar
            // buka-ulang membuat window baru (bukan orphan yang tetap
            // tampil — on_closed lama hanya mengubah flag, window
            // tidak pernah di-hide sehingga menumpuk).
            w.on_closed(move || {
                if let Some(w2) = cell_close.borrow().as_ref() {
                    let _ = w2.hide();
                }
                *cell_close.borrow_mut() = None;
                vis_close.set(false);
                if let Some(ui) = ui_weak.upgrade() {
                    ui.set_task_manager_open(false);
                }
            });
            *cell.borrow_mut() = Some(w);
        }
    }
    if let Some(w) = cell.borrow().as_ref() {
        theme::sync_design_to_task(ui, w);
        push_tasks_to_panel(cell, &st.lock().unwrap());
        let (x, y) = dock_task_panel_pos(ui);
        w.window()
            .set_position(slint::PhysicalPosition::new(x, y));
        let _ = w.show();
        visible.set(true);
        ui.set_task_manager_open(true);
    }
}

/// Buat BatchWindow bila belum ada + pasang handler (sekali per instans;
/// dibuat baru tiap lepas-ulang setelah dock — pola sama seperti
/// TaskManagerWindow: hide->show reuse tidak andal di Linux).
/// Semua callback BATCH diteruskan ke AppWindow via invoke_* — AppWindow
/// tetap satu-satunya sumber kebenaran; BatchWindow hanya cermin yang
/// disinkronkan lewat sync_batch_window. Chrome disinkronkan via
/// push_chrome_to_batch (warna tema TIDAK ikut — celah tema #13, sama
/// seperti Spreadsheet/Toolbox/CardList).
fn ensure_batch_window(
    ui: &AppWindow,
    cell: &BatchWinCell,
    db: &Option<Arc<Mutex<DatabaseService>>>,
    list_cell: &PopupListCell,
    flyout_cell: &FlyoutWinCell,
    theme_cell: &ThemeWinCell,
    state_cell: &PopupStateCell,
) {
    if cell.borrow().is_some() {
        return;
    }
    if let Ok(w) = BatchWindow::new() {
        // --- Chrome window (pola CardListWindow). ---
        let ui_weak = ui.as_weak();
        let cell_c = cell.clone();
        let db_c = db.clone();
        // x titlebar -> dock (kembali ke dashboard).
        w.on_close_window(move || {
            if let Some(ui) = ui_weak.upgrade() {
                dock_batch_window(&ui, &cell_c, &db_c);
            }
        });
        let w_weak_min = w.as_weak();
        w.on_minimize_window(move || {
            if let Some(w) = w_weak_min.upgrade() {
                w.window().set_minimized(true);
            }
        });
        let w_weak_max = w.as_weak();
        w.on_maximize_window(move || {
            if let Some(w) = w_weak_max.upgrade() {
                let m = w.window().is_maximized();
                w.window().set_maximized(!m);
            }
        });
        let w_weak2 = w.as_weak();
        w.on_move_window(move |dx, dy| {
            if let Some(w) = w_weak2.upgrade() {
                let scale = w.window().scale_factor();
                let pos = w.window().position();
                let nx = pos.x + (dx * scale) as i32;
                let ny = pos.y + (dy * scale) as i32;
                w.window()
                    .set_position(slint::PhysicalPosition::new(nx, ny));
            }
        });
        // Toast diteruskan ke AppWindow (toast hanya ada di dashboard).
        let ui_weak = ui.as_weak();
        w.on_batch_toast(move |t| {
            if let Some(ui) = ui_weak.upgrade() {
                ui.set_toast(t);
            }
        });
        let ui_weak = ui.as_weak();
        w.on_batch_pick_folder(move || {
            if let Some(ui) = ui_weak.upgrade() {
                ui.invoke_batch_pick_folder();
            }
        });
        let ui_weak = ui.as_weak();
        w.on_batch_close_ctx(move || {
            if let Some(ui) = ui_weak.upgrade() {
                ui.invoke_batch_close_ctx();
            }
        });
        let ui_weak = ui.as_weak();
        w.on_batch_ctx_new_subfolder(move || {
            if let Some(ui) = ui_weak.upgrade() {
                ui.invoke_batch_ctx_new_subfolder();
            }
        });
        let ui_weak = ui.as_weak();
        w.on_batch_ctx_replace_auto(move || {
            if let Some(ui) = ui_weak.upgrade() {
                ui.invoke_batch_ctx_replace_auto();
            }
        });
        let ui_weak = ui.as_weak();
        w.on_batch_ctx_replace_manual(move || {
            if let Some(ui) = ui_weak.upgrade() {
                ui.invoke_batch_ctx_replace_manual();
            }
        });
        let ui_weak = ui.as_weak();
        w.on_batch_ctx_copy_path(move || {
            if let Some(ui) = ui_weak.upgrade() {
                ui.invoke_batch_ctx_copy_path();
            }
        });
        let ui_weak = ui.as_weak();
        w.on_batch_ctx_copy_output_path(move || {
            if let Some(ui) = ui_weak.upgrade() {
                ui.invoke_batch_ctx_copy_output_path();
            }
        });
        let ui_weak = ui.as_weak();
        w.on_batch_ctx_delete(move || {
            if let Some(ui) = ui_weak.upgrade() {
                ui.invoke_batch_ctx_delete();
            }
        });
        let ui_weak = ui.as_weak();
        w.on_batch_ctx_lock(move || {
            if let Some(ui) = ui_weak.upgrade() {
                ui.invoke_batch_ctx_lock();
            }
        });
        let ui_weak = ui.as_weak();
        w.on_batch_ctx_unlock(move || {
            if let Some(ui) = ui_weak.upgrade() {
                ui.invoke_batch_ctx_unlock();
            }
        });
        let ui_weak = ui.as_weak();
        w.on_batch_locker_confirm(move |password| {
            if let Some(ui) = ui_weak.upgrade() {
                ui.invoke_batch_locker_confirm(password);
            }
        });
        let ui_weak = ui.as_weak();
        w.on_batch_locker_cancel(move || {
            if let Some(ui) = ui_weak.upgrade() {
                ui.invoke_batch_locker_cancel();
            }
        });
        let ui_weak = ui.as_weak();
        w.on_batch_cancel_new_folder(move || {
            if let Some(ui) = ui_weak.upgrade() {
                ui.invoke_batch_cancel_new_folder();
            }
        });
        let ui_weak = ui.as_weak();
        w.on_batch_copy_master(move || {
            if let Some(ui) = ui_weak.upgrade() {
                ui.invoke_batch_copy_master();
            }
        });
        let ui_weak = ui.as_weak();
        w.on_batch_run_snap(move || {
            if let Some(ui) = ui_weak.upgrade() {
                ui.invoke_batch_run_snap();
            }
        });
        let ui_weak = ui.as_weak();
        w.on_batch_stop(move || {
            if let Some(ui) = ui_weak.upgrade() {
                ui.invoke_batch_stop();
            }
        });
        let ui_weak = ui.as_weak();
        w.on_batch_replace_auto(move || {
            if let Some(ui) = ui_weak.upgrade() {
                ui.invoke_batch_replace_auto();
            }
        });
        let ui_weak = ui.as_weak();
        w.on_batch_refresh(move || {
            if let Some(ui) = ui_weak.upgrade() {
                ui.invoke_batch_refresh();
            }
        });
        let ui_weak = ui.as_weak();
        w.on_batch_clear(move || {
            if let Some(ui) = ui_weak.upgrade() {
                ui.invoke_batch_clear();
            }
        });
        let ui_weak = ui.as_weak();
        w.on_batch_reguler_manage(move || {
            if let Some(ui) = ui_weak.upgrade() {
                ui.invoke_batch_reguler_manage();
            }
        });
        let ui_weak = ui.as_weak();
        w.on_batch_list_open_school(move |a| {
            if let Some(ui) = ui_weak.upgrade() {
                ui.invoke_batch_list_open_school(a);
            }
        });
        let ui_weak = ui.as_weak();
        w.on_batch_working_set_picked(move |a| {
            if let Some(ui) = ui_weak.upgrade() {
                ui.invoke_batch_working_set_picked(a);
            }
        });
        let ui_weak = ui.as_weak();
        w.on_batch_back_to_list(move || {
            if let Some(ui) = ui_weak.upgrade() {
                ui.invoke_batch_back_to_list();
            }
        });
        let ui_weak = ui.as_weak();
        w.on_batch_reguler_refresh(move || {
            if let Some(ui) = ui_weak.upgrade() {
                ui.invoke_batch_reguler_refresh();
            }
        });
        let ui_weak = ui.as_weak();
        w.on_batch_open_task_manager(move || {
            if let Some(ui) = ui_weak.upgrade() {
                ui.invoke_batch_open_task_manager();
            }
        });
        let ui_weak = ui.as_weak();
        w.on_batch_add_folder(move |a| {
            if let Some(ui) = ui_weak.upgrade() {
                ui.invoke_batch_add_folder(a);
            }
        });
        let ui_weak = ui.as_weak();
        w.on_batch_run_script(move |a| {
            if let Some(ui) = ui_weak.upgrade() {
                ui.invoke_batch_run_script(a);
            }
        });
        let ui_weak = ui.as_weak();
        w.on_batch_reguler_filter_changed(move |a| {
            if let Some(ui) = ui_weak.upgrade() {
                ui.invoke_batch_reguler_filter_changed(a);
            }
        });
        let ui_weak = ui.as_weak();
        w.on_batch_row_clicked(move |a, b| {
            if let Some(ui) = ui_weak.upgrade() {
                ui.invoke_batch_row_clicked(a, b);
            }
        });
        let ui_weak = ui.as_weak();
        w.on_batch_row_right_down(move |a, b| {
            if let Some(ui) = ui_weak.upgrade() {
                ui.invoke_batch_row_right_down(a, b);
            }
        });
        let ui_weak = ui.as_weak();
        w.on_batch_row_right_up(move |a, b| {
            if let Some(ui) = ui_weak.upgrade() {
                ui.invoke_batch_row_right_up(a, b);
            }
        });
        let ui_weak = ui.as_weak();
        w.on_batch_toggle_expand(move |a, b| {
            if let Some(ui) = ui_weak.upgrade() {
                ui.invoke_batch_toggle_expand(a, b);
            }
        });
        let ui_weak = ui.as_weak();
        w.on_batch_confirm_new_folder(move |a, b| {
            if let Some(ui) = ui_weak.upgrade() {
                ui.invoke_batch_confirm_new_folder(a, b);
            }
        });
        let ui_weak = ui.as_weak();
        w.on_batch_reguler_month_picked(move |a| {
            if let Some(ui) = ui_weak.upgrade() {
                ui.invoke_batch_reguler_month_picked(a);
            }
        });
        // Popup ComboBox (PR #3): ComboBox mode popup di BatchView
        // terlepas (sekolah + bulan) membuka PopupListWindow dari
        // posisi window INI; hasil kembali ke BatchWindow (host
        // Batch), bukan AppWindow.
        {
            let ui_weak = ui.as_weak();
            let w_weak = w.as_weak();
            let list_cell = list_cell.clone();
            let flyout_cell = flyout_cell.clone();
            let theme_cell = theme_cell.clone();
            let state_cell = state_cell.clone();
            let batch_cell = cell.clone();
            w.on_open_combo_popup(move |ax, ay, aw, ah, id, idx| {
                let (Some(ui), Some(batch)) = (ui_weak.upgrade(), w_weak.upgrade()) else {
                    return;
                };
                open_popup_list_batch(
                    &ui,
                    &batch,
                    &list_cell,
                    &flyout_cell,
                    &theme_cell,
                    &state_cell,
                    &batch_cell,
                    ax,
                    ay,
                    aw,
                    ah,
                    id.as_str(),
                    idx,
                );
            });
        }
        // OS x (chrome native) -> dock juga, bukan tutup proses.
        let ui_weak2 = ui.as_weak();
        let cell_c2 = cell.clone();
        let db_c2 = db.clone();
        w.window().on_close_requested(move || {
            if let Some(ui) = ui_weak2.upgrade() {
                dock_batch_window(&ui, &cell_c2, &db_c2);
            }
            slint::CloseRequestResponse::HideWindow
        });
        // Geometri tersimpan (kunci "BatchWindow", pola Spreadsheet).
        let scale = w.window().scale_factor();
        if let Some((x, y, lw, lh)) = read_window_geometry(db, "BatchWindow") {
            let x = x.max(0);
            let y = y.max(0);
            w.window().set_position(slint::PhysicalPosition::new(
                (x as f32 * scale) as i32,
                (y as f32 * scale) as i32,
            ));
            w.window().set_size(slint::PhysicalSize::new(
                (lw as f32 * scale) as u32,
                (lh as f32 * scale) as u32,
            ));
        }
        push_chrome_to_batch(&w, ui);
        sync_batch_window(&w, ui);
        *cell.borrow_mut() = Some(w);
    }
}

/// Lepas BATCH ke window OS sendiri. `pos` = posisi kiri-atas (physical
/// px) bila Some; None = di tengah window utama (dari ukuran window
/// sebenarnya). Sekali lepas, AppWindow menampilkan placeholder sampai dock.
fn detach_batch_window(
    ui: &AppWindow,
    cell: &BatchWinCell,
    db: &Option<Arc<Mutex<DatabaseService>>>,
    pos: Option<(i32, i32)>,
    list_cell: &PopupListCell,
    flyout_cell: &FlyoutWinCell,
    theme_cell: &ThemeWinCell,
    state_cell: &PopupStateCell,
) {
    if ui.get_batch_detached() {
        return;
    }
    ensure_batch_window(ui, cell, db, list_cell, flyout_cell, theme_cell, state_cell);
    // Posisi: drag grip memberi posisi eksplisit (titlebar di bawah
    // pointer); tombol Lepas tanpa geometri tersimpan -> pusatkan di
    // atas window utama; bila ada geometri tersimpan, JANGAN timpa —
    // ensure_batch_window sudah menaruh window di posisi terakhir
    // saat dock (pola detach_doc_window, commit 87fbc76 — dulu
    // detach_batch_window selalu memusatkan dan menimpa posisi
    // tersimpan itu).
    let pos: Option<(i32, i32)> = match pos {
        Some(p) => Some(p),
        None => match read_window_geometry(db, "BatchWindow") {
            Some(_) => None,
            None => {
                let (lw, lh) = match cell.borrow().as_ref() {
                    Some(w) => {
                        let scale = w.window().scale_factor().max(1.0);
                        let size = w.window().size();
                        let lw = (size.width as f32 / scale) as i32;
                        let lh = (size.height as f32 / scale) as i32;
                        // Window baru belum pernah ditampilkan: size()
                        // masih (0,0) — pakai ukuran deklarasi
                        // (1100x700) supaya pemusatan tidak jatuh ke
                        // titik tengah layar (temuan verifikasi
                        // 28 Nov 2026: Lepas pertama mendarat di
                        // (640,400), bukan terpusat (90,50)).
                        if lw > 0 && lh > 0 { (lw, lh) } else { (1100, 700) }
                    }
                    None => (1100, 700),
                };
                Some(center_over_main(ui, lw, lh))
            }
        },
    };
    if let Some(w) = cell.borrow().as_ref() {
        if let Some((px, py)) = pos {
            w.window()
                .set_position(slint::PhysicalPosition::new(px, py));
        }
        let _ = w.hide();
        let _ = w.show();
    }
    ui.set_batch_detached(true);
}

/// Probe apakah OS window di balik window terlepas masih hidup.
///
/// Latar (29 Nov 2026, crash window terlepas): bila OS window
/// dihancurkan dari luar app (tutup via WM yang tidak melewati
/// WM_DELETE_WINDOW — mis. `xdotool windowclose` di X tanpa WM,
/// XKillClient), handler `on_close_requested` TIDAK jalan, jadi cell
/// tetap memegang handle mati. Slint 1.19 tidak menangani
/// `WindowEvent::Destroyed` (backend winit-nya membuang event itu),
/// sehingga adapter tetap pegang winit Window yang X window-nya
/// sudah tidak ada — sentuhan apa pun sesudahnya (`position()`,
/// `set_title` lewat evaluasi properti) membuat winit panic dan
/// SELURUH app mati (`BadDrawable` / `BadWindow`).
///
/// `position()` dipakai sebagai probe: pada window hidup ia
/// mengembalikan posisi; pada window mati winit panic — panic itu
/// ditangkap di sini, BUKAN dibiarkan membunuh app. Setelah panic
/// ditangkap, koneksi X tetap bisa dipakai (panic berasal dari
/// `.expect()` winit atas error X yang sudah diterima).
fn batch_window_alive(w: &BatchWindow) -> bool {
    std::panic::catch_unwind(std::panic::AssertUnwindSafe(|| {
        let _ = w.window().position();
    }))
    .is_ok()
}

/// Sama seperti `batch_window_alive`, untuk DocWindow terlepas.
fn doc_window_alive(w: &DocWindow) -> bool {
    std::panic::catch_unwind(std::panic::AssertUnwindSafe(|| {
        let _ = w.window().position();
    }))
    .is_ok()
}

/// Buang window terlepas yang OS-nya sudah mati TANPA menyimpan
/// geometri (tidak ada yang bisa disimpan dari window mati) —
/// placeholder hilang, Forja/DOC kembali ke dashboard. Dipakai
/// sync saat probe mendeteksi window mati. Drop handle mati aman
/// (winit `Window::drop` mengabaikan error X) — dibungkus
/// catch_unwind untuk jaga-jaga bila destructor Slint menyentuh
/// window mati. Catatan jujur: membuang handle TIDAK mencegah
/// panic `set_title` yang datang dari evaluasi properti internal
/// Slint sesudahnya (eksperimen 29 Nov 2026) — itu keterbatasan
/// Slint 1.19 + winit 0.30; jalur tutup OS yang normal
/// (WM_DELETE_WINDOW → CloseRequested → dock) tidak kena ini.
fn drop_dead_batch_window(cell: &BatchWinCell, ui: &AppWindow) {
    if let Some(old) = cell.borrow_mut().take() {
        let _ = std::panic::catch_unwind(std::panic::AssertUnwindSafe(|| {
            drop(old);
        }));
    }
    ui.set_batch_detached(false);
}

/// Sama seperti `drop_dead_batch_window`, untuk DocWindow terlepas.
fn drop_dead_doc_window(cell: &DocWinCell, ui: &AppWindow) {
    if let Some(old) = cell.borrow_mut().take() {
        let _ = std::panic::catch_unwind(std::panic::AssertUnwindSafe(|| {
            drop(old);
        }));
    }
    ui.set_doc_detached(false);
}

/// Kembalikan BATCH ke dashboard: sembunyikan + buang window terlepas
/// (lepas-ulang selalu buat window baru), simpan geometrinya.
/// `take()` dulu supaya tidak ada destructor yang jalan sebelum
/// waktunya; lalu simpan + sembunyikan + drop masing-masing
/// dibungkus `catch_unwind` SENDIRI — bila window sudah mati dari
/// luar, winit panic di `position()`/`hide()` (terbukti 29 Nov
/// 2026, insiden pertama) — tangkap satu-satu supaya panic di
/// langkah pertama tidak melewatkan langkah berikut dan tidak
/// lolos ke pemanggil (klik "Kembalikan ke Dashboard" sesudah
/// window mati dari luar tidak boleh membunuh app).
fn dock_batch_window(
    ui: &AppWindow,
    cell: &BatchWinCell,
    db: &Option<Arc<Mutex<DatabaseService>>>,
) {
    let Some(w) = cell.borrow_mut().take() else {
        ui.set_batch_detached(false);
        return;
    };
    let _ = std::panic::catch_unwind(std::panic::AssertUnwindSafe(|| {
        save_window_geometry(w.window(), db, "BatchWindow");
    }));
    let _ = std::panic::catch_unwind(std::panic::AssertUnwindSafe(|| {
        let _ = w.hide();
    }));
    let _ = std::panic::catch_unwind(std::panic::AssertUnwindSafe(|| {
        drop(w);
    }));
    ui.set_batch_detached(false);
}

/// Buat DocWindow bila belum ada + pasang handler (sekali per instans;
/// dibuat baru tiap lepas-ulang setelah dock — pola sama seperti
/// BatchWindow: hide->show reuse tidak andal di Linux).
/// Semua callback DOC diteruskan ke AppWindow via invoke_* — AppWindow
/// tetap satu-satunya sumber kebenaran; DocWindow hanya cermin yang
/// disinkronkan lewat sync_doc_window. Chrome disinkronkan via
/// push_chrome_to_doc (warna tema TIDAK ikut — celah tema #13, sama
/// seperti Spreadsheet/Toolbox/CardList/BatchWindow).
fn ensure_doc_window(
    ui: &AppWindow,
    cell: &DocWinCell,
    db: &Option<Arc<Mutex<DatabaseService>>>,
) {
    if cell.borrow().is_some() {
        return;
    }
    if let Ok(w) = DocWindow::new() {
        // --- Chrome window (pola BatchWindow). ---
        let ui_weak = ui.as_weak();
        let cell_c = cell.clone();
        let db_c = db.clone();
        // x titlebar -> dock (kembali ke tab panel).
        w.on_close_window(move || {
            if let Some(ui) = ui_weak.upgrade() {
                dock_doc_window(&ui, &cell_c, &db_c);
            }
        });
        let w_weak_min = w.as_weak();
        w.on_minimize_window(move || {
            if let Some(w) = w_weak_min.upgrade() {
                w.window().set_minimized(true);
            }
        });
        let w_weak_max = w.as_weak();
        w.on_maximize_window(move || {
            if let Some(w) = w_weak_max.upgrade() {
                let m = w.window().is_maximized();
                w.window().set_maximized(!m);
            }
        });
        let w_weak2 = w.as_weak();
        w.on_move_window(move |dx, dy| {
            if let Some(w) = w_weak2.upgrade() {
                let scale = w.window().scale_factor();
                let pos = w.window().position();
                let nx = pos.x + (dx * scale) as i32;
                let ny = pos.y + (dy * scale) as i32;
                w.window()
                    .set_position(slint::PhysicalPosition::new(nx, ny));
            }
        });
        // Toast diteruskan ke AppWindow (toast hanya ada di dashboard).
        let ui_weak = ui.as_weak();
        w.on_doc_toast(move |t| {
            if let Some(ui) = ui_weak.upgrade() {
                ui.set_toast(t);
            }
        });
        // Semua callback DOC diteruskan ke AppWindow via invoke_* —
        // AppWindow tetap satu-satunya sumber kebenaran; DocWindow hanya
        // cermin yang disinkronkan lewat sync_doc_window.
        let ui_weak = ui.as_weak();
        w.on_doc_open_settings(move || {
            if let Some(ui) = ui_weak.upgrade() {
                ui.invoke_doc_open_settings();
            }
        });
        let ui_weak = ui.as_weak();
        w.on_doc_toggle_second_logo(move || {
            if let Some(ui) = ui_weak.upgrade() {
                ui.invoke_doc_toggle_second_logo();
            }
        });
        let ui_weak = ui.as_weak();
        w.on_doc_reset(move || {
            if let Some(ui) = ui_weak.upgrade() {
                ui.invoke_doc_reset();
            }
        });
        let ui_weak = ui.as_weak();
        w.on_doc_sync(move || {
            if let Some(ui) = ui_weak.upgrade() {
                ui.invoke_doc_sync();
            }
        });
        let ui_weak = ui.as_weak();
        w.on_doc_tab_add(move || {
            if let Some(ui) = ui_weak.upgrade() {
                ui.invoke_doc_tab_add();
            }
        });
        let ui_weak = ui.as_weak();
        w.on_doc_tab_select(move |a| {
            if let Some(ui) = ui_weak.upgrade() {
                ui.invoke_doc_tab_select(a);
            }
        });
        let ui_weak = ui.as_weak();
        w.on_doc_tab_close(move |a| {
            if let Some(ui) = ui_weak.upgrade() {
                ui.invoke_doc_tab_close(a);
            }
        });
        let ui_weak = ui.as_weak();
        w.on_doc_school_edited(move |a| {
            if let Some(ui) = ui_weak.upgrade() {
                ui.invoke_doc_school_edited(a);
            }
        });
        let ui_weak = ui.as_weak();
        w.on_doc_address_edited(move |a| {
            if let Some(ui) = ui_weak.upgrade() {
                ui.invoke_doc_address_edited(a);
            }
        });
        let ui_weak = ui.as_weak();
        w.on_doc_from_ps(move |a| {
            if let Some(ui) = ui_weak.upgrade() {
                ui.invoke_doc_from_ps(a);
            }
        });
        let ui_weak = ui.as_weak();
        w.on_doc_copy_field(move |a| {
            if let Some(ui) = ui_weak.upgrade() {
                ui.invoke_doc_copy_field(a);
            }
        });
        let ui_weak = ui.as_weak();
        w.on_doc_pick_logo(move |a| {
            if let Some(ui) = ui_weak.upgrade() {
                ui.invoke_doc_pick_logo(a);
            }
        });
        let ui_weak = ui.as_weak();
        w.on_doc_clear_logo(move |a| {
            if let Some(ui) = ui_weak.upgrade() {
                ui.invoke_doc_clear_logo(a);
            }
        });
        let ui_weak = ui.as_weak();
        w.on_doc_send_logo(move |a| {
            if let Some(ui) = ui_weak.upgrade() {
                ui.invoke_doc_send_logo(a);
            }
        });
        let ui_weak = ui.as_weak();
        w.on_doc_paste_logo(move |a| {
            if let Some(ui) = ui_weak.upgrade() {
                ui.invoke_doc_paste_logo(a);
            }
        });
        let ui_weak = ui.as_weak();
        w.on_doc_add(move || {
            if let Some(ui) = ui_weak.upgrade() {
                ui.invoke_doc_add();
            }
        });
        let ui_weak = ui.as_weak();
        w.on_doc_open(move |a| {
            if let Some(ui) = ui_weak.upgrade() {
                ui.invoke_doc_open(a);
            }
        });
        let ui_weak = ui.as_weak();
        w.on_doc_remove(move |a| {
            if let Some(ui) = ui_weak.upgrade() {
                ui.invoke_doc_remove(a);
            }
        });
        // OS x (chrome native) -> dock juga, bukan tutup proses.
        let ui_weak2 = ui.as_weak();
        let cell_c2 = cell.clone();
        let db_c2 = db.clone();
        w.window().on_close_requested(move || {
            if let Some(ui) = ui_weak2.upgrade() {
                dock_doc_window(&ui, &cell_c2, &db_c2);
            }
            slint::CloseRequestResponse::HideWindow
        });
        // Geometri tersimpan (kunci "DocWindow", pola BatchWindow).
        let scale = w.window().scale_factor();
        if let Some((x, y, lw, lh)) = read_window_geometry(db, "DocWindow") {
            let x = x.max(0);
            let y = y.max(0);
            w.window().set_position(slint::PhysicalPosition::new(
                (x as f32 * scale) as i32,
                (y as f32 * scale) as i32,
            ));
            w.window().set_size(slint::PhysicalSize::new(
                (lw as f32 * scale) as u32,
                (lh as f32 * scale) as u32,
            ));
        }
        push_chrome_to_doc(&w, ui);
        sync_doc_window(&w, ui);
        *cell.borrow_mut() = Some(w);
    }
}

/// Lepas DOC ke window OS sendiri. `pos` = posisi kiri-atas (physical
/// px) bila Some; None = di tengah window utama (dari ukuran window
/// sebenarnya). Sekali lepas, tab DOC menampilkan placeholder sampai dock.
fn detach_doc_window(
    ui: &AppWindow,
    cell: &DocWinCell,
    db: &Option<Arc<Mutex<DatabaseService>>>,
    pos: Option<(i32, i32)>,
) {
    if ui.get_doc_detached() {
        return;
    }
    ensure_doc_window(ui, cell, db);
    // Posisi: drag grip memberi posisi eksplisit (titlebar di bawah
    // pointer); tombol Pop Out tanpa geometri tersimpan -> pusatkan di
    // atas window utama; bila ada geometri tersimpan, JANGAN timpa —
    // ensure_doc_window sudah menaruh window di posisi terakhir saat
    // dock (C# mengembalikan window ke posisi terakhirnya).
    let pos: Option<(i32, i32)> = match pos {
        Some(p) => Some(p),
        None => match read_window_geometry(db, "DocWindow") {
            Some(_) => None,
            None => {
                let (lw, lh) = match cell.borrow().as_ref() {
                    Some(w) => {
                        let scale = w.window().scale_factor().max(1.0);
                        let size = w.window().size();
                        let lw = (size.width as f32 / scale) as i32;
                        let lh = (size.height as f32 / scale) as i32;
                        // Sama seperti BatchWindow: window baru belum
                        // pernah ditampilkan, size() masih (0,0) —
                        // pakai ukuran deklarasi (560x640) supaya
                        // pemusatan tidak jatuh ke titik tengah layar.
                        if lw > 0 && lh > 0 { (lw, lh) } else { (560, 640) }
                    }
                    None => (560, 640),
                };
                Some(center_over_main(ui, lw, lh))
            }
        },
    };
    if let Some(w) = cell.borrow().as_ref() {
        if let Some((px, py)) = pos {
            w.window()
                .set_position(slint::PhysicalPosition::new(px, py));
        }
        let _ = w.hide();
        let _ = w.show();
    }
    ui.set_doc_detached(true);
}

/// Kembalikan DOC ke tab panel: sembunyikan + buang window terlepas
/// (lepas-ulang selalu buat window baru), simpan geometrinya.
/// Pola sama seperti dock_batch_window (crash window terlepas,
/// 29 Nov 2026): take() dulu, lalu simpan + sembunyikan + drop
/// masing-masing dalam catch_unwind sendiri.
fn dock_doc_window(
    ui: &AppWindow,
    cell: &DocWinCell,
    db: &Option<Arc<Mutex<DatabaseService>>>,
) {
    let Some(w) = cell.borrow_mut().take() else {
        ui.set_doc_detached(false);
        return;
    };
    let _ = std::panic::catch_unwind(std::panic::AssertUnwindSafe(|| {
        save_window_geometry(w.window(), db, "DocWindow");
    }));
    let _ = std::panic::catch_unwind(std::panic::AssertUnwindSafe(|| {
        let _ = w.hide();
    }));
    let _ = std::panic::catch_unwind(std::panic::AssertUnwindSafe(|| {
        drop(w);
    }));
    ui.set_doc_detached(false);
}

/// Buka DocSettingsWindow ("Pengaturan DOC", C#). Dibuat baru tiap
/// dibuka (pola ReportBugDialog). Simpan = tulis daftar sumber ke DB +
/// DocManager; Batal/x = tutup tanpa menyimpan.
fn open_doc_settings_window(
    ui_weak: &slint::Weak<AppWindow>,
    db: &Option<Arc<Mutex<DatabaseService>>>,
    doc_mgr: &Arc<Mutex<DocManager>>,
) {
    let Ok(w) = DocSettingsWindow::new() else {
        return;
    };
    {
        let mgr = doc_mgr.lock().unwrap();
        w.set_name_text(slint::SharedString::from(mgr.name_sources.join("\n")));
        w.set_address_text(slint::SharedString::from(
            mgr.address_sources.join("\n"),
        ));
    }
    let w_weak = w.as_weak();
    w.on_close_window(move || {
        if let Some(w) = w_weak.upgrade() {
            let _ = w.hide();
        }
    });
    let ui_weak2 = ui_weak.clone();
    let db_clone = db.clone();
    let mgr_clone = doc_mgr.clone();
    let w_weak_save = w.as_weak();
    w.on_save_settings(move |name_text, address_text| {
        let name_sources = doc_manager::parse_doc_sources(&name_text);
        let address_sources = doc_manager::parse_doc_sources(&address_text);
        {
            let mut mgr = mgr_clone.lock().unwrap();
            mgr.name_sources = name_sources;
            mgr.address_sources = address_sources;
            persist_doc_sources(&db_clone, &mgr);
        }
        if let Some(ui) = ui_weak2.upgrade() {
            ui.set_toast(slint::SharedString::from(
                "Pengaturan teks DOC disimpan.",
            ));
        }
        if let Some(w) = w_weak_save.upgrade() {
            let _ = w.hide();
        }
    });
    let ui_weak3 = ui_weak.clone();
    w.on_toast(move |msg| {
        if let Some(ui) = ui_weak3.upgrade() {
            ui.set_toast(msg);
        }
    });
    if let Some(ui) = ui_weak.upgrade() {
        let (cx, cy) = center_over_main(&ui, 520, 460);
        w.window()
            .set_position(slint::PhysicalPosition::new(cx, cy));
    }
    let _ = w.show();
}


/// Batalkan tugas Task Manager — dipakai tombol Batalkan di kartu tugas
/// (window utama + panel terpisah). Tugas yang sedang berjalan = bunuh
/// tree proses (sama seperti tombol Stop); tugas antre / menunggu save
/// langsung ditandai Dibatalkan.
fn batch_task_cancel_ui(
    ui: &AppWindow,
    st: &Arc<Mutex<batch::BatchState>>,
    handle: &Arc<batch_exec::BatchRunHandle>,
    pl: &Arc<Mutex<ProcessLogService>>,
    task_cell: &std::rc::Rc<std::cell::RefCell<Option<TaskManagerWindow>>>,
    id: &str,
) {
    let is_active = {
        let mut s = st.lock().unwrap();
        let is_current = !s.current_task_id.is_empty() && s.current_task_id == id;
        is_current
            && matches!(
                s.task_mut(id).map(|t| t.state),
                Some(batch::TaskState::Running) | Some(batch::TaskState::WaitingSave)
            )
    };
    if is_active && handle.is_running() {
        handle.stop();
        pl.lock()
            .unwrap()
            .add_log("[WARNING] Proses dihentikan oleh User.".to_string());
        push_log_lines(ui, pl);
    } else {
        let mut s = st.lock().unwrap();
        if let Some(t) = s.task_mut(id) {
            t.state = batch::TaskState::Cancelled;
            // Dibatalkan = ditinggalkan: follow-up ikut hilang agar
            // tombol "Lanjutkan" tidak membangkitkan tugas yang
            // sudah dibatalkan.
            t.followups.clear();
        }
        push_tasks_to_ui(ui, &s);
        push_tasks_to_panel(task_cell, &s);
    }
    ui.set_toast(slint::SharedString::from("Tugas dibatalkan."));
}

/// Jalankan follow-up tugas yang menunggu save (Fase 2 =
/// buat_master_duplikat.py, dengan gate manifest yang sama seperti
/// tombol BUAT MASTER di panel OUTPUT). Dipakai kartu tugas window
/// utama + panel terpisah.
#[allow(clippy::too_many_arguments)]
fn batch_task_followup_ui(
    ui: &AppWindow,
    st: &Arc<Mutex<batch::BatchState>>,
    handle: &Arc<batch_exec::BatchRunHandle>,
    db: &Option<Arc<Mutex<DatabaseService>>>,
    pl: &Arc<Mutex<ProcessLogService>>,
    task_cell: &std::rc::Rc<std::cell::RefCell<Option<TaskManagerWindow>>>,
    task_visible: &std::rc::Rc<std::cell::Cell<bool>>,
    id: &str,
    batch_win: &BatchWinCell,
) {
    let followup = {
        let s = st.lock().unwrap();
        s.tasks
            .iter()
            .find(|t| t.id == id)
            .and_then(|t| t.followups.first().cloned())
    };
    let Some(f) = followup else {
        return;
    };
    if f == "BUAT MASTER (duplikat)" {
        let has_manifest = st.lock().unwrap().has_manifest;
        if !has_manifest {
            ui.set_toast(slint::SharedString::from(
                "Master belum dibuat — jalankan script buat_master dulu.",
            ));
            return;
        }
        if let Err(msg) = batch_start_run(
            ui,
            handle,
            db,
            st,
            pl,
            task_cell,
            task_visible,
            "buat_master_duplikat.py",
            batch_win,
        ) {
            ui.set_toast(slint::SharedString::from(msg));
        }
    }
}

/// Baca satu key DB (port dulu, lalu key C# sebagai fallback — DB asli
/// abeng memakai key C# `Configs.Master.*`).
/// Simpan secret Trello (`Trello.ApiKey` / `Trello.Token`) dengan
/// paritas C# `SetAsync` (`DatabaseService.cs`): di Windows tulis ke
/// Windows Credential Manager + hapus baris legacy di DB (C#
/// `DeleteLegacyValueAsync`); kosong = hapus dari vault + DB.
/// Bila tulis vault gagal, simpan ke DB sebagai fallback (jangan
/// sampai kredensial hilang). Di luar Windows (tidak ada vault)
/// tulis ke DB seperti biasa.
fn save_trello_secret(db: &mut DatabaseService, key: &str, value: &str) {
    let v = value.trim();
    if cfg!(target_os = "windows") {
        if v.is_empty() {
            let _ = credman::delete_secret(key);
            let _ = db.delete(key);
        } else {
            match credman::write_secret(key, v) {
                Ok(()) => {
                    let _ = db.delete(key);
                }
                Err(e) => {
                    eprintln!(
                        "[trello] gagal simpan {} ke vault ({}); disimpan ke DB sebagai fallback",
                        key, e
                    );
                    let _ = db.set(key, v, "String");
                }
            }
        }
    } else {
        let _ = db.set(key, v, "String");
    }
}

fn batch_db_get(db: &Option<Arc<Mutex<DatabaseService>>>, port_key: &str, csharp_key: &str) -> String {
    let Some(dbm) = db else { return String::new() };
    let Ok(g) = dbm.lock() else { return String::new() };
    g.get(port_key)
        .or_else(|| g.get(csharp_key))
        .unwrap_or_default()
}

/// Folder `Scripts/` (batch_wrapper.py + Master/*.py + Action/*.jsx):
/// 1. override Settings `Configs.System.ScriptsPath`,
/// 2. `<exe dir>/Scripts`, 3. `<cwd>/Scripts` (dev).
fn batch_scripts_dir(db: &Option<Arc<Mutex<DatabaseService>>>) -> std::path::PathBuf {
    let override_path = batch_db_get(db, "Configs.System.ScriptsPath", "Configs.System.ScriptsPath");
    if !override_path.trim().is_empty() {
        return std::path::PathBuf::from(override_path.trim());
    }
    if let Ok(exe) = std::env::current_exe() {
        if let Some(dir) = exe.parent() {
            let cand = dir.join("Scripts");
            if cand.is_dir() {
                return cand;
            }
        }
    }
    std::env::current_dir()
        .unwrap_or_else(|_| std::path::PathBuf::from("."))
        .join("Scripts")
}

/// Tulis wrapper `bmachine_replace_auto_<unik>.jsx` (C#
/// LaunchReplaceScriptAsync): konteks JSON + evalFile replace.jsx.
/// Mengembalikan path wrapper.
fn batch_write_replace_wrapper(
    pairs: &[(std::path::PathBuf, std::path::PathBuf)],
    scripts_dir: &std::path::Path,
) -> Result<std::path::PathBuf, String> {
    let replace_jsx = scripts_dir.join("Action").join("replace.jsx");
    if !replace_jsx.is_file() {
        return Err(format!("replace.jsx tidak ditemukan di {}", replace_jsx.display()));
    }
    let folders: Vec<serde_json::Value> = pairs
        .iter()
        .map(|(o, s)| {
            serde_json::json!({"SourcePath": s.to_string_lossy(), "OutputPath": o.to_string_lossy()})
        })
        .collect();
    let first_out = &pairs[0].0;
    let ctx = serde_json::json!({
        "SourceFolders": folders,
        "OutputBasePath": first_out.parent().map(|p| p.to_string_lossy().into_owned()).unwrap_or_else(|| first_out.to_string_lossy().into_owned()),
        "UseInput": true,
        "UseOutput": true,
        "MasterTemplatePath": first_out.to_string_lossy(),
        "BatchAutoReplace": true,
    });
    let wrapper = format!(
        "$.global.BMachineBatchContext = {};\n$.evalFile(new File({}));\ndelete $.global.BMachineBatchContext;\n",
        serde_json::to_string(&ctx).map_err(|e| e.to_string())?,
        serde_json::to_string(&replace_jsx.to_string_lossy()).map_err(|e| e.to_string())?
    );
    let uniq = std::time::SystemTime::now()
        .duration_since(std::time::UNIX_EPOCH)
        .map(|d| d.as_nanos())
        .unwrap_or(0);
    let path = std::env::temp_dir().join(format!("bmachine_replace_auto_{:x}.jsx", uniq));
    std::fs::write(&path, wrapper).map_err(|e| format!("Gagal menulis wrapper: {}", e))?;
    Ok(path)
}

/// Jalankan Replace (Auto) untuk pasangan-pasangan (output, source):
/// validasi (kedua folder harus ada — pasangan tidak valid di-skip +
/// dicatat, seperti C#), tulis wrapper, jalankan di Photoshop.
/// Di Linux tidak ada Photoshop: wrapper tetap ditulis (bukti pasangan
/// benar) + toast jujur; eksekusi Photoshop hanya di Windows.
fn batch_launch_replace(
    pairs_in: Vec<(std::path::PathBuf, std::path::PathBuf)>,
    db: &Option<Arc<Mutex<DatabaseService>>>,
    proc_log: &Arc<Mutex<ProcessLogService>>,
) -> String {
    let mut pairs: Vec<(std::path::PathBuf, std::path::PathBuf)> = Vec::new();
    let mut skipped = 0;
    for (o, s) in pairs_in {
        if !o.is_dir() || !s.is_dir() {
            skipped += 1;
            proc_log.lock().unwrap().add_log(format!(
                "[WARN] Replace: lewati pasangan (folder tidak ada): {} | {}",
                o.display(),
                s.display()
            ));
            continue;
        }
        pairs.push((o, s));
    }
    if pairs.is_empty() {
        return "Replace: tidak ada pasangan folder yang valid.".to_string();
    }
    let scripts_dir = batch_scripts_dir(db);
    let wrapper = match batch_write_replace_wrapper(&pairs, &scripts_dir) {
        Ok(p) => p,
        Err(e) => return format!("Replace gagal: {}", e),
    };
    let ps_path = batch_db_get(db, "Paths.Photoshop", "Configs.Master.PhotoshopPath");
    #[cfg(target_os = "windows")]
    {
        if ps_path.trim().is_empty() || !std::path::Path::new(ps_path.trim()).is_file() {
            return format!(
                "Replace: {} pasangan siap, wrapper ditulis di {} — atur dulu executable Photoshop di Settings → Paths.",
                pairs.len(),
                wrapper.display()
            );
        }
        match std::process::Command::new(ps_path.trim()).arg(&wrapper).spawn() {
            Ok(_) => {
                let msg = format!("Replace diluncurkan ({} pasangan) ke Photoshop.", pairs.len());
                proc_log.lock().unwrap().add_log(format!("[INFO] {}", msg));
                for (o, s) in &pairs {
                    proc_log.lock().unwrap().add_log(format!(
                        "[INFO]   Master: {} | Input: {}",
                        o.display(),
                        s.display()
                    ));
                }
                proc_log.lock().unwrap().add_log(format!("[INFO] Replace wrapper: {}", wrapper.display()));
                if skipped > 0 {
                    format!("{} ({} pasangan dilewati: folder tidak ada)", msg, skipped)
                } else {
                    msg
                }
            }
            Err(e) => format!("Replace gagal diluncurkan ke Photoshop: {}", e),
        }
    }
    #[cfg(not(target_os = "windows"))]
    {
        let _ = ps_path;
        let msg = format!(
            "Replace: {} pasangan siap, wrapper ditulis di {} — Photoshop hanya ada di Windows, jalankan wrapper ini di Photoshop PC.{}",
            pairs.len(),
            wrapper.display(),
            if skipped > 0 {
                format!(" ({} pasangan dilewati: folder tidak ada)", skipped)
            } else {
                String::new()
            }
        );
        proc_log.lock().unwrap().add_log(format!("[INFO] {}", msg));
        for (o, s) in &pairs {
            proc_log.lock().unwrap().add_log(format!(
                "[INFO]   Master: {} | Input: {}",
                o.display(),
                s.display()
            ));
        }
        msg
    }
}

/// Dorong 12 baris log terakhir ke panel log. Dipakai aksi BATCH yang
/// menulis ke ProcessLogService di luar watcher proses — watcher hanya
/// jalan saat ada proses aktif, jadi tanpa dorongan ini baris baru
/// tidak tampil sampai proses berikutnya jalan (ketemu saat verifikasi
/// GUI 28 Nov 2026: isi file teks tidak muncul di Log Panel).
fn push_log_lines(ui: &AppWindow, pl: &Arc<Mutex<ProcessLogService>>) {
    let lines: Vec<slint::SharedString> = pl
        .lock()
        .unwrap()
        .get_display_lines(12)
        .into_iter()
        .map(slint::SharedString::from)
        .collect();
    ui.set_log_lines(slint::ModelRc::new(slint::VecModel::from(lines)));
}

/// Aksi klik ganda BATCH (folder = expand/collapse, file teks = buka
/// di Log Panel). Dipanggil dari deteksi klik-ganda di Rust — Slint
/// `TouchArea.double-clicked` tidak bisa diandalkan di sini karena
/// tiap klik tunggal mengganti model `src-rows`/`out-rows` wholesale,
/// sehingga elemen baris dibuat ulang dan deteksi double-click winit
/// kehilangan jejak klik pertama (ketemu saat verifikasi GUI 28 Nov
/// 2026: double-click file teks tidak pernah membuka Log Panel).
fn batch_handle_double_click(
    ui_weak: &slint::Weak<AppWindow>,
    st: &Arc<Mutex<batch::BatchState>>,
    _pl: &Arc<Mutex<ProcessLogService>>,
    panel: batch::BatchPanel,
    id: &str,
    batch_win: &BatchWinCell,
) {
    let (is_dir, path, _name) = {
        let s = st.lock().unwrap();
        match batch::find_node(&s.roots, panel, id) {
            Some(n) => (n.is_dir, n.path.clone(), n.name.clone()),
            None => (false, std::path::PathBuf::new(), String::new()),
        }
    };
    if is_dir {
        {
            let mut s = st.lock().unwrap();
            batch::toggle_expand(&mut s.roots, panel, id);
        }
        if let Some(ui) = ui_weak.upgrade() {
            push_batch_to_ui(&ui, &st.lock().unwrap(), batch_win);
        }
        return;
    }
    if path.as_os_str().is_empty() {
        return;
    }
    // File teks dulu dibuka isinya di tab LOG panel — tab LOG dihapus
    // (keputusan abeng 28 Nov 07:05: tab LOG dihapus, FILES/MASTER/DOC
    // tetap), jadi semua file kini dibuka di aplikasi default.
    let _ = platform::open_url(&path.to_string_lossy());
}

/// Master template paths per jenis script (C# `ExecuteMaster`):
/// wisuda → Wisuda10RP/Wisuda8R; manasik → Manasik10RP/Manasik8R;
/// profesi → Profesi/Sporty/Profesi8R; pasfoto → PasFoto; lain →
/// kosong (`buat_master` tidak butuh master — auto-detect).
fn batch_master_paths(
    db: &Option<Arc<Mutex<DatabaseService>>>,
    script_file: &str,
) -> (String, String, String) {
    let lower = script_file.to_ascii_lowercase();
    if lower.contains("wisuda") {
        (
            batch_db_get(db, "Paths.Wisuda", "Configs.Master.Wisuda10RP"),
            batch_db_get(db, "Paths.Wisuda8R", "Configs.Master.Wisuda8R"),
            String::new(),
        )
    } else if lower.contains("manasik") {
        (
            batch_db_get(db, "Paths.Manasik", "Configs.Master.Manasik10RP"),
            batch_db_get(db, "Paths.Manasik8R", "Configs.Master.Manasik8R"),
            String::new(),
        )
    } else if lower.contains("profesi") {
        (
            batch_db_get(db, "Paths.Profesi", "Configs.Master.Profesi"),
            batch_db_get(db, "Paths.Sporty", "Configs.Master.Sporty"),
            batch_db_get(db, "Paths.Profesi8R", "Configs.Master.Profesi8R"),
        )
    } else if lower.contains("pasfoto") || lower.contains("pas_foto") {
        (
            batch_db_get(db, "Paths.PasFoto", "Configs.Master.PasFoto"),
            String::new(),
            String::new(),
        )
    } else {
        (String::new(), String::new(), String::new())
    }
}

/// Mulai satu run script BATCH (C# `ExecuteMaster`): validasi, lalu
/// `batch_exec::start_batch_run` (thread worker, stream via channel).
/// Mengembalikan Err(pesan toast) bila tidak bisa jalan.
#[allow(clippy::too_many_arguments)]
fn batch_start_run(
    ui: &AppWindow,
    handle: &Arc<batch_exec::BatchRunHandle>,
    db: &Option<Arc<Mutex<DatabaseService>>>,
    st: &Arc<Mutex<batch::BatchState>>,
    pl: &Arc<Mutex<ProcessLogService>>,
    task_cell: &std::rc::Rc<std::cell::RefCell<Option<TaskManagerWindow>>>,
    task_visible: &std::rc::Rc<std::cell::Cell<bool>>,
    script_file: &str,
    batch_win: &BatchWinCell,
) -> Result<(), String> {
    if handle.is_running() {
        return Err("Proses sedang berjalan — tekan Stop dulu.".to_string());
    }
    let (roots, output_base, okebase) = {
        let s = st.lock().unwrap();
        if s.roots.is_empty() {
            return Err("Pilih folder sumber dulu.".to_string());
        }
        let (master, master2, master3) = batch_master_paths(db, script_file);
        let roots: Vec<batch_exec::BatchRunRoot> = s
            .roots
            .iter()
            .map(|r| {
                batch_exec::BatchRunRoot::new(
                    r.source_path.to_string_lossy().into_owned(),
                    r.output_path.to_string_lossy().into_owned(),
                    master.clone(),
                    master2.clone(),
                    master3.clone(),
                )
            })
            .collect();
        (roots, s.local_output.clone(), s.oke_base.clone())
    };
    let is_buat_master = script_file
        .to_ascii_lowercase()
        .contains("buat_master");
    let (master, master2, master3) = batch_master_paths(db, script_file);
    if master.trim().is_empty() && !is_buat_master {
        return Err(format!(
            "Master Template belum diset untuk '{}' di Settings > Paths.",
            script_file
        ));
    }
    let scripts_dir = batch_scripts_dir(db);
    let script_path = scripts_dir.join("Master").join(script_file);
    if !script_path.is_file() {
        return Err(format!(
            "Script '{}' tidak ditemukan di {} — cek folder Scripts di Settings.",
            script_file,
            scripts_dir.join("Master").display()
        ));
    }
    let wrapper = scripts_dir.join("batch_wrapper.py");
    if !wrapper.is_file() {
        return Err(format!(
            "batch_wrapper.py tidak ditemukan di {} — atur ScriptsPath di Settings.",
            scripts_dir.display()
        ));
    }
    let user_name = {
        let n = batch_db_get(db, "User.Name", "User.Name");
        if n.trim().is_empty() {
            "USER".to_string()
        } else {
            n
        }
    };
    {
        let mut lg = pl.lock().unwrap();
        if !master.trim().is_empty() {
            lg.add_log(format!("[INFO] Master 1: {}", master.trim()));
        }
        if !master2.trim().is_empty() {
            lg.add_log(format!("[INFO] Master 2: {}", master2.trim()));
        }
        if !master3.trim().is_empty() {
            lg.add_log(format!("[INFO] Master 3: {}", master3.trim()));
        }
        lg.add_log(format!("[INFO] Memproses {} folder...", roots.len()));
    }
    push_log_lines(ui, pl);
    // Task Manager (tahap 5): satu tugas per run — fasenya = tiap
    // root SOURCE. Fase 2 (duplikat) yang dipicu dari panel akan
    // melanjutkan tugas Fase 1 yang sedang menunggu save.
    {
        let mut s = st.lock().unwrap();
        let is_duplikat = script_file.to_ascii_lowercase().contains("duplikat");
        if is_duplikat {
            for t in s.tasks.iter_mut() {
                if t.state == batch::TaskState::WaitingSave {
                    t.state = batch::TaskState::Running;
                    t.phases.push(batch::TaskPhase {
                        label: "BUAT MASTER (duplikat)".to_string(),
                        state: batch::PhaseState::Running,
                    });
                    t.followups.clear();
                }
            }
        }
        let labels: Vec<String> = roots
            .iter()
            .map(|r| {
                std::path::Path::new(&r.src)
                    .file_name()
                    .map(|n| n.to_string_lossy().into_owned())
                    .unwrap_or_else(|| r.src.clone())
            })
            .collect();
        let title = if labels.len() == 1 {
            format!("{} — {}", script_file, labels[0])
        } else {
            format!("{} — {} folder", script_file, labels.len())
        };
        let id = format!(
            "{}-{}",
            script_file,
            std::time::SystemTime::now()
                .duration_since(std::time::UNIX_EPOCH)
                .map(|d| d.as_millis())
                .unwrap_or(0)
        );
        let label_refs: Vec<&str> = labels.iter().map(|l| l.as_str()).collect();
        let mut task = batch::BatchTask::new(&id, &title, &label_refs);
        task.state = batch::TaskState::Running;
        if let Some(first) = task.phases.first_mut() {
            first.state = batch::PhaseState::Running;
        }
        s.push_task(task);
        push_tasks_to_ui(ui, &s);
        push_tasks_to_panel(task_cell, &s);
    }
    // Task Manager tampil otomatis saat run dimulai (window terpisah
    // di samping window utama, ala master_creator) — user menutupnya
    // via × di panel atau tombol "☰ Tugas".
    open_task_manager_window(ui, task_cell, task_visible, st, handle, db, pl, batch_win);
    batch_exec::start_batch_run(
        Arc::clone(handle),
        wrapper,
        script_file.to_string(),
        roots,
        output_base,
        okebase,
        user_name,
    );
    ui.set_batch_running(true);
    sync_batch_to_open_window(batch_win, ui);
    Ok(())
}

/// Folder-folder lib master PSD (induk dari tiap path template master
/// yang terkonfigurasi) — dipakai scan Reguler untuk `best_psd`
/// (ala Master Creator `find_best_psd_by_number`). Path template
/// yang kosong / tidak ada filenya dilewati; duplikat dibuang.
fn master_lib_dirs(db: &Option<Arc<Mutex<DatabaseService>>>) -> Vec<std::path::PathBuf> {
    let keys = [
        ("Paths.Wisuda", "Configs.Master.Wisuda10RP"),
        ("Paths.Wisuda8R", "Configs.Master.Wisuda8R"),
        ("Paths.Manasik", "Configs.Master.Manasik10RP"),
        ("Paths.Manasik8R", "Configs.Master.Manasik8R"),
        ("Paths.Profesi", "Configs.Master.Profesi"),
        ("Paths.Sporty", "Configs.Master.Sporty"),
        ("Paths.Profesi8R", "Configs.Master.Profesi8R"),
        ("Paths.PasFoto", "Configs.Master.PasFoto"),
    ];
    let mut dirs: Vec<std::path::PathBuf> = Vec::new();
    for (port_key, csharp_key) in keys {
        let p = batch_db_get(db, port_key, csharp_key);
        if p.trim().is_empty() {
            continue;
        }
        let pb = std::path::PathBuf::from(&p);
        let Some(parent) = pb.parent().map(|x| x.to_path_buf()) else {
            continue;
        };
        if !dirs.contains(&parent) {
            dirs.push(parent);
        }
    }
    dirs
}

// ---- Explorer nyata (src/explorer.rs): helper Rust <-> Slint ----
// Dipakai callback ex-* di bawah + timer watcher (polling mtime).

type ExDb = Option<Arc<Mutex<DatabaseService>>>;
type ExState = Arc<Mutex<explorer::ExplorerState>>;

fn ex_db_get(db: &ExDb, key: &str) -> String {
    match db {
        Some(m) => m.lock().ok().and_then(|g| g.get(key)).unwrap_or_default(),
        None => String::new(),
    }
}

fn ex_db_set(db: &ExDb, key: &str, value: &str) {
    if let Some(m) = db {
        if let Ok(mut g) = m.lock() {
            let _ = g.set(key, value, "String");
        }
    }
}

fn ex_db_delete(db: &ExDb, key: &str) {
    if let Some(m) = db {
        if let Ok(mut g) = m.lock() {
            let _ = g.delete(key);
        }
    }
}

/// Baca Vec<SharedString> dari model Slint (untuk callback ber-arg array).
fn read_i32_model(m: slint::ModelRc<i32>) -> Vec<i32> {
    m.iter().collect()
}

/// Pengaturan tampilan satu folder: per-folder (bila ada) else global.
/// Mengembalikan (sort, desc, group, layout, local_only).
fn ex_view_settings(db: &ExDb, path: &Path) -> (String, bool, String, String, bool) {
    let local_key = format!(
        "Configs.Explorer.FolderSettings.{}",
        explorer::folder_settings_key(path)
    );
    let raw = ex_db_get(db, &local_key);
    if !raw.is_empty() {
        if let Ok(v) = serde_json::from_str::<serde_json::Value>(&raw) {
            let sort = v
                .get("SortBy")
                .and_then(|x| x.as_str())
                .unwrap_or("Name")
                .to_string();
            let desc = v
                .get("IsSortDescending")
                .and_then(|x| x.as_bool())
                .unwrap_or(false);
            let layout = v
                .get("LayoutMode")
                .and_then(|x| x.as_str())
                .unwrap_or("Vertical")
                .to_string();
            let group = v
                .get("GroupBy")
                .and_then(|x| x.as_str())
                .unwrap_or("Date")
                .to_string();
            return (sort, desc, group, layout, true);
        }
    }
    let sort = ex_db_get(db, "Configs.Explorer.SortBy");
    let sort = if sort.is_empty() {
        "Name".to_string()
    } else {
        sort
    };
    let desc = ex_db_get(db, "Configs.Explorer.IsSortDescending") == "true";
    let group = ex_db_get(db, "Configs.Explorer.GroupBy");
    let group = if group.is_empty() {
        "Date".to_string()
    } else {
        group
    };
    let layout = ex_db_get(db, "Configs.Explorer.ViewMode");
    let layout = if layout.is_empty() {
        "Vertical".to_string()
    } else {
        layout
    };
    (sort, desc, group, layout, false)
}

/// Simpan pengaturan tampilan: per-folder bila local_only, else global
/// (+ hapus override per-folder bila ada).
fn ex_save_view_settings(
    db: &ExDb,
    path: &Path,
    sort: &str,
    desc: bool,
    group: &str,
    layout: &str,
    local_only: bool,
) {
    let local_key = format!(
        "Configs.Explorer.FolderSettings.{}",
        explorer::folder_settings_key(path)
    );
    if local_only {
        let dto = serde_json::json!({
            "SortBy": sort,
            "IsSortDescending": desc,
            "LayoutMode": layout,
            "GroupBy": group,
        });
        ex_db_set(db, &local_key, &dto.to_string());
    } else {
        ex_db_delete(db, &local_key);
        ex_db_set(db, "Configs.Explorer.SortBy", sort);
        ex_db_set(
            db,
            "Configs.Explorer.IsSortDescending",
            if desc { "true" } else { "false" },
        );
        ex_db_set(db, "Configs.Explorer.GroupBy", group);
        ex_db_set(db, "Configs.Explorer.ViewMode", layout);
    }
}

fn ex_shared_vec(v: &[String]) -> Vec<slint::SharedString> {
    v.iter().map(|s| slint::SharedString::from(s.as_str())).collect()
}

/// Dorong folder saat ini (state.items) + semua urutan + view settings
/// + status root ke properti root ex-* (terikat ke ExplorerView).
fn ex_push_folder(ui: &AppWindow, st: &explorer::ExplorerState, db: &ExDb) {
    let items = &st.items;
    let names: Vec<slint::SharedString> =
        items.iter().map(|i| slint::SharedString::from(i.name.as_str())).collect();
    let kinds: Vec<slint::SharedString> =
        items.iter().map(|i| slint::SharedString::from(i.kind.as_str())).collect();
    let exts: Vec<slint::SharedString> =
        items.iter().map(|i| slint::SharedString::from(i.ext.as_str())).collect();
    let bases: Vec<slint::SharedString> =
        items.iter().map(|i| slint::SharedString::from(i.base.as_str())).collect();
    let sizes: Vec<slint::SharedString> = items
        .iter()
        .map(|i| slint::SharedString::from(i.size_display.as_str()))
        .collect();
    let dates: Vec<slint::SharedString> = items
        .iter()
        .map(|i| slint::SharedString::from(i.date_display.as_str()))
        .collect();
    let previews: Vec<slint::SharedString> =
        items.iter().map(|_| slint::SharedString::new()).collect();
    let paths: Vec<slint::SharedString> = items
        .iter()
        .map(|i| slint::SharedString::from(i.path.to_string_lossy().into_owned()))
        .collect();
    let isdir: Vec<bool> = items.iter().map(|i| i.is_dir).collect();
    let o = explorer::compute_orders(items);
    ui.set_ex_it_names(slint::ModelRc::new(slint::VecModel::from_slice(&names)));
    ui.set_ex_it_kinds(slint::ModelRc::new(slint::VecModel::from_slice(&kinds)));
    ui.set_ex_it_exts(slint::ModelRc::new(slint::VecModel::from_slice(&exts)));
    ui.set_ex_it_bases(slint::ModelRc::new(slint::VecModel::from_slice(&bases)));
    ui.set_ex_it_sizes(slint::ModelRc::new(slint::VecModel::from_slice(&sizes)));
    ui.set_ex_it_dates(slint::ModelRc::new(slint::VecModel::from_slice(&dates)));
    ui.set_ex_it_previews(slint::ModelRc::new(slint::VecModel::from_slice(&previews)));
    ui.set_ex_it_paths(slint::ModelRc::new(slint::VecModel::from_slice(&paths)));
    ui.set_ex_it_isdir(slint::ModelRc::new(slint::VecModel::from_slice(&isdir)));
    ui.set_ex_ord_name_asc(slint::ModelRc::new(slint::VecModel::from_slice(&o.name_asc)));
    ui.set_ex_ord_name_desc(slint::ModelRc::new(slint::VecModel::from_slice(&o.name_desc)));
    ui.set_ex_ord_date_asc(slint::ModelRc::new(slint::VecModel::from_slice(&o.date_asc)));
    ui.set_ex_ord_date_desc(slint::ModelRc::new(slint::VecModel::from_slice(&o.date_desc)));
    ui.set_ex_ord_type_asc(slint::ModelRc::new(slint::VecModel::from_slice(&o.type_asc)));
    ui.set_ex_ord_type_desc(slint::ModelRc::new(slint::VecModel::from_slice(&o.type_desc)));
    ui.set_ex_ord_grp_date(slint::ModelRc::new(slint::VecModel::from_slice(&o.grp_date)));
    ui.set_ex_ord_grp_date_hdr(slint::ModelRc::new(slint::VecModel::from_slice(
        &ex_shared_vec(&o.grp_date_hdr),
    )));
    ui.set_ex_ord_grp_type(slint::ModelRc::new(slint::VecModel::from_slice(&o.grp_type)));
    ui.set_ex_ord_grp_type_hdr(slint::ModelRc::new(slint::VecModel::from_slice(
        &ex_shared_vec(&o.grp_type_hdr),
    )));
    ui.set_ex_ord_split_l(slint::ModelRc::new(slint::VecModel::from_slice(&o.split_l)));
    ui.set_ex_ord_split_r(slint::ModelRc::new(slint::VecModel::from_slice(&o.split_r)));
    ui.set_ex_root_path(slint::SharedString::from(
        st.root_path.to_string_lossy().into_owned(),
    ));
    ui.set_ex_root_missing(st.root_missing);
    ui.set_ex_root_error(slint::SharedString::from(st.root_error.as_str()));
    let can_up = !st.cur_path.as_os_str().is_empty()
        && !st.root_path.as_os_str().is_empty()
        && st.cur_path != st.root_path;
    ui.set_ex_can_up(can_up);
    let (sort, desc, group, layout, local_only) = ex_view_settings(db, &st.cur_path);
    ui.set_ex_view_sort(slint::SharedString::from(sort));
    ui.set_ex_view_desc(desc);
    ui.set_ex_view_group(slint::SharedString::from(group));
    ui.set_ex_view_layout(slint::SharedString::from(layout));
    ui.set_ex_view_local_only(local_only);
    ui.set_ex_preview_text(slint::SharedString::new());
}

/// Baca folder dari disk + dorong ke UI. Path kosong = resolve root.
/// Mengembalikan true bila state berhasil didorong (termasuk empty state
/// root-belum-disetting / root-hilang); false hanya bila path tidak ada
/// di disk (Slint tidak jadi navigasi, toast sudah diset).
fn ex_load_folder(ui: &AppWindow, st: &mut explorer::ExplorerState, db: &ExDb, path: &Path) -> bool {
    let mut p = path.to_path_buf();
    if p.as_os_str().is_empty() {
        p = explorer::resolve_root(|k| ex_db_get(db, k));
        if p.as_os_str().is_empty() {
            st.root_path = PathBuf::new();
            st.root_missing = true;
            st.root_error = String::new();
            st.cur_path = PathBuf::new();
            st.items.clear();
            st.cur_mtime = None;
            ex_push_folder(ui, st, db);
            ui.set_ex_cur_path(slint::SharedString::from(""));
            return true;
        }
    }
    if !p.is_dir() {
        let is_root = !st.root_path.as_os_str().is_empty() && p == st.root_path;
        if is_root {
            st.root_missing = true;
            st.root_error = format!("Folder tidak ditemukan: {}", p.display());
            st.cur_path = p.clone();
            st.items.clear();
            st.cur_mtime = None;
            ex_push_folder(ui, st, db);
            ui.set_ex_cur_path(slint::SharedString::from(p.to_string_lossy().into_owned()));
            return true;
        }
        ui.set_toast(slint::SharedString::from(format!(
            "Folder tidak ditemukan: {}",
            p.display()
        )));
        return false;
    }
    st.root_missing = false;
    st.root_error = String::new();
    if st.root_path.as_os_str().is_empty() {
        st.root_path = explorer::resolve_root(|k| ex_db_get(db, k));
    }
    st.cur_path = p.clone();
    st.items = explorer::read_folder(&p, st.show_hidden);
    st.cur_mtime = std::fs::metadata(&p).and_then(|m| m.modified()).ok();
    st.last_own_change = Some(std::time::Instant::now());
    ex_push_folder(ui, st, db);
    // Path saat ini (dipakai tab EXPLORER panel compact) — selalu
    // diperbarui tiap load, supaya panel tidak ketinggalan overlay.
    ui.set_ex_cur_path(slint::SharedString::from(p.to_string_lossy().into_owned()));
    true
}

/// Baca ulang folder saat ini (dipakai task-poll + watcher + save settings).
fn ex_reload_cur(ui: &AppWindow, st: &mut explorer::ExplorerState, db: &ExDb) {
    let path = st.cur_path.clone();
    if path.as_os_str().is_empty() {
        return;
    }
    let _ = ex_load_folder(ui, st, db, &path);
}

/// Dorong Task Monitor ke properti root ex-tm-*.
/// Urutan tampil ala C# (Insert(0) = terbaru dulu): 3 tugas TERBARU,
/// bukan 3 tertua — kalau tidak, tugas baru tak pernah terlihat sampai
/// yang lama dibersihkan. Daftar disimpan maks 50 (C# FileOperationManager).
fn ex_push_tasks(ui: &AppWindow, st: &explorer::ExplorerState) {
    let mut kinds = vec![String::new(); 3];
    let mut names = vec![String::new(); 3];
    let mut progs = vec![0i32; 3];
    let mut statuses = vec![String::new(); 3];
    let mut sizes = vec![String::new(); 3];
    let mut speeds = vec![String::new(); 3];
    let mut etas = vec![String::new(); 3];
    let mut routes = vec![String::new(); 3];
    let mut errors = vec![String::new(); 3];
    let n = st.tasks.len();
    let start = n.saturating_sub(3);
    for (i, t) in st.tasks[start..].iter().rev().enumerate() {
        kinds[i] = t.kind.to_uppercase();
        names[i] = t.name.clone();
        progs[i] = t.prog_pct();
        statuses[i] = t.status();
        sizes[i] = t.size_str();
        speeds[i] = t.speed_str();
        etas[i] = t.eta_str();
        routes[i] = t.route_str();
        errors[i] = t.error();
    }
    ui.set_ex_tm_kind(slint::ModelRc::new(slint::VecModel::from_slice(
        &ex_shared_vec(&kinds),
    )));
    ui.set_ex_tm_name(slint::ModelRc::new(slint::VecModel::from_slice(
        &ex_shared_vec(&names),
    )));
    ui.set_ex_tm_prog(slint::ModelRc::new(slint::VecModel::from_slice(&progs)));
    ui.set_ex_tm_status(slint::ModelRc::new(slint::VecModel::from_slice(
        &ex_shared_vec(&statuses),
    )));
    ui.set_ex_tm_size(slint::ModelRc::new(slint::VecModel::from_slice(
        &ex_shared_vec(&sizes),
    )));
    ui.set_ex_tm_speed(slint::ModelRc::new(slint::VecModel::from_slice(
        &ex_shared_vec(&speeds),
    )));
    ui.set_ex_tm_eta(slint::ModelRc::new(slint::VecModel::from_slice(
        &ex_shared_vec(&etas),
    )));
    ui.set_ex_tm_route(slint::ModelRc::new(slint::VecModel::from_slice(
        &ex_shared_vec(&routes),
    )));
    ui.set_ex_tm_error(slint::ModelRc::new(slint::VecModel::from_slice(
        &ex_shared_vec(&errors),
    )));
    ui.set_ex_tm_visible(!st.tasks.is_empty());
}

/// Petakan indeks kartu tampil (0 = terbaru) ke indeks st.tasks.
/// Kebalikan dari ex_push_tasks (rev + 3 terbaru).
fn tm_task_idx(st: &explorer::ExplorerState, display_i: usize) -> Option<usize> {
    let n = st.tasks.len();
    if display_i >= 3 || display_i >= n {
        return None;
    }
    Some(n - 1 - display_i)
}

/// Dorong Quick Access (maks 8) ke properti root ex-qa-*.
fn ex_push_qa(ui: &AppWindow, st: &explorer::ExplorerState) {
    let mut paths = vec![String::new(); 8];
    let mut labels = vec![String::new(); 8];
    for (i, (name, path)) in st.qa.iter().take(8).enumerate() {
        paths[i] = path.clone();
        labels[i] = name.clone();
    }
    ui.set_ex_qa_paths(slint::ModelRc::new(slint::VecModel::from_slice(
        &ex_shared_vec(&paths),
    )));
    ui.set_ex_qa_labels(slint::ModelRc::new(slint::VecModel::from_slice(
        &ex_shared_vec(&labels),
    )));
}

/// Muat Quick Access + pinned tabs dari DB, dorong ke UI.
/// Pinned tabs dipulihkan di depan; tab aktif = tab baru di belakangnya
/// (tempat folder yang dibuka) — supaya path pin tidak tertimpa nav.
/// Bila semua 4 tab ter-pin, tab aktif = 0 (pin pertama ikut nav).
fn ex_load_qa_pins(ui: &AppWindow, st: &mut explorer::ExplorerState, db: &ExDb) {
    st.qa.clear();
    let raw = ex_db_get(db, "Configs.Explorer.QuickAccess");
    if !raw.is_empty() {
        if let Ok(v) = serde_json::from_str::<serde_json::Value>(&raw) {
            if let Some(arr) = v.as_array() {
                for it in arr {
                    let name = it
                        .get("Name")
                        .and_then(|x| x.as_str())
                        .unwrap_or("")
                        .to_string();
                    let path = it
                        .get("Path")
                        .and_then(|x| x.as_str())
                        .unwrap_or("")
                        .to_string();
                    if !path.is_empty() {
                        st.qa.push((name, path));
                    }
                }
            }
        }
    }
    ex_push_qa(ui, st);

    let mut paths = vec![String::new(); 4];
    let mut names = vec![String::new(); 4];
    let mut pinned = vec![false; 4];
    let mut labels = vec![String::new(); 4];
    let mut colors = vec![0i32; 4];
    let mut saved = 0usize;
    let raw = ex_db_get(db, "Explorer_PinnedTabs");
    if !raw.is_empty() {
        if let Ok(v) = serde_json::from_str::<serde_json::Value>(&raw) {
            let mut saved_paths: Vec<String> = Vec::new();
            if let Some(arr) = v.get("PinnedPaths").and_then(|x| x.as_array()) {
                for p in arr {
                    if let Some(s) = p.as_str() {
                        saved_paths.push(s.to_string());
                    }
                }
            }
            let saved_labels: Vec<String> = v
                .get("CustomLabels")
                .and_then(|x| x.as_array())
                .map(|arr| {
                    arr.iter()
                        .map(|x| x.as_str().unwrap_or("").to_string())
                        .collect()
                })
                .unwrap_or_default();
            let saved_colors: Vec<i32> = v
                .get("CustomColors")
                .and_then(|x| x.as_array())
                .map(|arr| arr.iter().map(|x| x.as_i64().unwrap_or(0) as i32).collect())
                .unwrap_or_default();
            for (i, p) in saved_paths.iter().take(4).enumerate() {
                if p.is_empty() {
                    continue;
                }
                paths[i] = p.clone();
                let base = Path::new(p)
                    .file_name()
                    .map(|n| n.to_string_lossy().into_owned())
                    .unwrap_or_else(|| p.clone());
                names[i] = base.clone();
                pinned[i] = true;
                let lab = saved_labels.get(i).cloned().unwrap_or_default();
                labels[i] = if lab.is_empty() {
                    base.chars().take(2).collect::<String>().to_uppercase()
                } else {
                    lab
                };
                colors[i] = saved_colors.get(i).copied().unwrap_or(0);
                saved += 1;
            }
        }
    }
    let count = if saved >= 4 { 4 } else { saved as i32 + 1 };
    let active = if saved >= 4 { 0 } else { saved as i32 };
    ui.set_ex_tabs_path(slint::ModelRc::new(slint::VecModel::from_slice(
        &ex_shared_vec(&paths),
    )));
    ui.set_ex_tabs_name(slint::ModelRc::new(slint::VecModel::from_slice(
        &ex_shared_vec(&names),
    )));
    ui.set_ex_tabs_pinned(slint::ModelRc::new(slint::VecModel::from_slice(&pinned)));
    ui.set_ex_tabs_label(slint::ModelRc::new(slint::VecModel::from_slice(
        &ex_shared_vec(&labels),
    )));
    ui.set_ex_tabs_color(slint::ModelRc::new(slint::VecModel::from_slice(&colors)));
    ui.set_ex_tab_count(count);
    ui.set_ex_active_tab(active);
}

/// Pekerja satu tugas file: copy (dedup "x - Copy") / move (merge bila
/// tujuan sudah ada — C# MoveDirectoryAsync: Directory.Move bila tujuan
/// belum ada, copy+delete = merge bila sudah ada; file ditimpa) /
/// delete. Mengembalikan pasangan (dari, ke) untuk undo (copy/move);
/// delete -> kosong.
fn ex_run_file_task(
    kind: &str,
    srcs: &[PathBuf],
    dst: &Path,
    cancel: &AtomicBool,
    paused: &AtomicBool,
    progress: &Arc<Mutex<explorer::Progress>>,
    status: &Arc<Mutex<String>>,
) -> Result<Vec<(PathBuf, PathBuf)>, String> {
    use std::sync::atomic::Ordering as AtomicOrdering;
    let mut pairs: Vec<(PathBuf, PathBuf)> = Vec::new();
    match kind {
        "copy" => {
            for src in srcs {
                if cancel.load(AtomicOrdering::Relaxed) {
                    return Err("cancelled".to_string());
                }
                let name = src
                    .file_name()
                    .map(|n| n.to_string_lossy().into_owned())
                    .unwrap_or_default();
                let is_dir = src.is_dir();
                let (base, ext) = if is_dir {
                    (name.clone(), String::new())
                } else {
                    (explorer::base_of(&name), explorer::ext_of(&name))
                };
                let target = dst.join(explorer::dedup_name(dst, &base, &ext));
                explorer::copy_recursive(src, &target, cancel, paused, progress)?;
                pairs.push((src.clone(), target));
            }
            Ok(pairs)
        }
        "move" => {
            for src in srcs {
                if cancel.load(AtomicOrdering::Relaxed) {
                    return Err("cancelled".to_string());
                }
                let name = src
                    .file_name()
                    .map(|n| n.to_string_lossy().into_owned())
                    .unwrap_or_default();
                let target = dst.join(&name);
                // Tujuan sudah ada + keduanya folder = merge (C#:
                // status "Merging..." + copy+delete). move_one sendiri
                // sudah merge (rename gagal -> copy_recursive yang
                // create_dir_all + timpa file, lalu hapus sumber);
                // di sini hanya tandai statusnya.
                if target.exists() && src.is_dir() && target.is_dir() {
                    if let Ok(mut s) = status.lock() {
                        *s = "merging".to_string();
                    }
                }
                explorer::move_one(src, &target, cancel, paused, progress)?;
                pairs.push((src.clone(), target));
            }
            Ok(pairs)
        }
        "delete" => {
            for src in srcs {
                explorer::delete_recursive(src, cancel, paused, progress)?;
            }
            Ok(pairs)
        }
        _ => Err(format!("Jenis tugas tidak dikenal: {}", kind)),
    }
}

/// Jalankan satu tugas file di thread pekerja (serial via task_gate).
/// Daftar maks 50 ala C# (terlama non-berjalan digeser); tampil 3 terbaru.
/// Bila semuanya berjalan (hanya mungkin 1 karena antrean serial),
/// tolak (false).
fn ex_spawn_task(
    ex_state: &ExState,
    kind: &str,
    name: String,
    srcs: Vec<PathBuf>,
    dst: PathBuf,
    is_cut: bool,
    total: u64,
) -> bool {
    use std::sync::atomic::Ordering as AtomicOrdering;
    let mut st = match ex_state.lock() {
        Ok(s) => s,
        Err(_) => return false,
    };
    if st.tasks.len() >= 50 {
        if let Some(pos) = st
            .tasks
            .iter()
            .position(|t| !matches!(t.status().as_str(), "run" | "merging" | "cancelling"))
        {
            st.tasks.remove(pos);
        } else {
            return false;
        }
    }
    let task = explorer::FileTask::new(kind, name.clone(), srcs.clone(), dst.clone(), is_cut, total);
    let status = task.status.clone();
    let error = task.error.clone();
    let progress = task.progress.clone();
    let cancel = task.cancel.clone();
    let paused = task.paused.clone();
    let started = task.started.clone();
    let gate = st.task_gate.clone();
    let ex_state2 = ex_state.clone();
    let kind_owned = kind.to_string();
    st.tasks.push(task);
    drop(st);
    std::thread::spawn(move || {
        // Serial: tunggu giliran (tugas lain selesai dulu). Waktu mulai
        // dihitung dari sini, bukan dari spawn (kecepatan/ETA nyata).
        let _guard = gate.lock().unwrap();
        if let Ok(mut s) = started.lock() {
            *s = Some(std::time::Instant::now());
        }
        let status_c = status.clone();
        let res = ex_run_file_task(&kind_owned, &srcs, &dst, &cancel, &paused, &progress, &status_c);
        match res {
            Ok(pairs) => {
                // Paksa progress 100% (add terakhir bisa tertahan throttle).
                if let Ok(mut p) = progress.lock() {
                    p.finish();
                }
                if !pairs.is_empty() && (kind_owned == "copy" || kind_owned == "move") {
                    if let Ok(mut s2) = ex_state2.lock() {
                        s2.push_undo(explorer::UndoEntry {
                            kind: kind_owned.clone(),
                            name: name.clone(),
                            pairs,
                        });
                    }
                }
                if let Ok(mut s) = status.lock() {
                    // Batal ditekan di detik terakhir: jangan klaim selesai.
                    *s = if cancel.load(AtomicOrdering::Relaxed) {
                        "cancelled".to_string()
                    } else {
                        "done".to_string()
                    };
                }
            }
            Err(e) if e == "cancelled" => {
                if let Ok(mut s) = status.lock() {
                    *s = "cancelled".to_string();
                }
            }
            Err(e) => {
                if let Ok(mut er) = error.lock() {
                    *er = e;
                }
                if let Ok(mut s) = status.lock() {
                    *s = "failed".to_string();
                }
            }
        }
    });
    true
}

/// Nama tampil satu path (untuk toast / nama tugas).
fn ex_display_name(p: &Path) -> String {
    p.file_name()
        .map(|n| n.to_string_lossy().into_owned())
        .unwrap_or_else(|| p.to_string_lossy().into_owned())
}

/// Daftar path dari string gabungan "\n" (Slint sel-paths-joined).
fn ex_split_joined(joined: &str) -> Vec<PathBuf> {
    joined
        .lines()
        .filter(|s| !s.trim().is_empty())
        .map(PathBuf::from)
        .collect()
}

/// Nama file tidak boleh mengandung karakter ini (aturan Windows, C#).
fn ex_bad_name(name: &str) -> bool {
    name.contains(['/', '\\', ':', '*', '?', '"', '<', '>', '|'])
}

/// Tampilkan dialog update (dipakai cek manual + auto-check startup):
/// isi versi/ukuran/catatan, tandai ada pembaruan, buka dialog UPDATE.
fn show_update_available(ui: &AppWindow, info: &local_update::UpdateInfo, status: &str) {
    ui.set_update_latest_version(slint::SharedString::from(format!(
        "v{}",
        info.latest_version
    )));
    // Item "Ada pembaruan vX" muncul di flyout profil.
    ui.set_has_pending_update(true);
    ui.set_update_size_text(slint::SharedString::from(if info.size_bytes > 0 {
        format!("{:.1} MB", info.size_bytes as f64 / 1_048_576.0)
    } else {
        "—".to_string()
    }));
    let notes = info.all_notes();
    if !notes.is_empty() {
        let decorated: Vec<String> = notes
            .iter()
            .map(|n| {
                if n.starts_with("-------") {
                    n.clone()
                } else {
                    format!("• {}", n)
                }
            })
            .collect();
        ui.set_update_notes(slint::SharedString::from(decorated.join("\n")));
    }
    ui.set_app_update_status(slint::SharedString::from(status));
    ui.set_dialog_open(slint::SharedString::from("UPDATE"));
}

/// Folder instalasi aplikasi (folder exe yang sedang jalan) — dipakai
/// penerapan update LAN (salin per-file ke sini).
fn install_dir() -> std::path::PathBuf {
    std::env::current_exe()
        .ok()
        .and_then(|e| e.parent().map(|p| p.to_path_buf()))
        .unwrap_or_else(|| std::path::PathBuf::from("."))
}

fn main() -> Result<(), slint::PlatformError> {
    let ui = AppWindow::new()?;

    // Ukuran awal window utama 960x640 (keputusan abeng 27 Nov 2026
    // 16:54: resizable, min-width 520 di .slint; BUKAN 1280x800).
    // Di-set di sini karena Slint melarang width + min-width pada satu
    // Window — .slint hanya memegang min-width, Rust memegang ukuran awal.
    ui.window().set_size(slint::PhysicalSize::new(960, 640));

    // QA/report helper: membuka state tertentu lewat argumen startup, tanpa
    // menyuntik klik mouse/keyboard ke user. Dipakai runner screenshot VM;
    // tidak ada efek bila aplikasi dijalankan normal (tanpa argumen).
    let mut no_splash = false;
    let mut radial_test = false;
    let mut toolbox_test = false;
    let mut simulate_hotkey = false;
    let mut log_arg = false;
    for arg in std::env::args().skip(1) {
        if let Some(v) = arg.strip_prefix("--view=") {
            ui.set_overlay_view(v.into());
        } else if let Some(v) = arg.strip_prefix("--group=") {
            ui.set_settings_group(v.into());
        } else if let Some(v) = arg.strip_prefix("--tab=") {
            ui.set_current_tab(v.into());
        } else if arg == "--log" {
            log_arg = true;
            ui.set_show_logpanel(true);
        } else if arg == "--flyout" {
            ui.set_show_flyout(true);
        } else if arg == "--no-splash" {
            no_splash = true;
        } else if arg == "--radial-test" {
            radial_test = true;
        } else if arg == "--toolbox" {
            toolbox_test = true;
        } else if arg == "--simulate-hotkey" {
            simulate_hotkey = true;
        } else if let Some(v) = arg.strip_prefix("--dialog=") {
            ui.set_dialog_open(v.into());
        }
    }

    // QA helper --radial-test / --toolbox: dijalankan di AKHIR main
    // (lihat sebelum ui.run()) — watcher radial memanggil callback
    // Rust, jadi membuka sebelum callback terdaftar = no-op.

    // Timer simulasi disimpan di Vec agar hidup sampai ui.run()
    // selesai (alasan sama: Drop Timer membatalkan timer).
    let mut _sim_timers: Vec<slint::Timer> = Vec::new();
    if simulate_hotkey {
        // Simulasi trigger default saat ini (Shift + Middle, ditahan
        // 3 detik): tekan Shift + Middle di 2 dtk, lepas di 5 dtk.
        // (Dulu mensimulasi Win+Shift+' — default lama yang sudah
        // diganti ke Mouse/Middle/Shift pada 27 Nov 2026.)
        let sim_down = slint::Timer::default();
        sim_down.start(
            slint::TimerMode::SingleShot,
            std::time::Duration::from_secs(2),
            move || {
                let _ = rdev::simulate(&rdev::EventType::KeyPress(Key::ShiftLeft));
                let _ = rdev::simulate(&rdev::EventType::ButtonPress(Button::Middle));
            },
        );
        _sim_timers.push(sim_down);
        let sim_up = slint::Timer::default();
        sim_up.start(
            slint::TimerMode::SingleShot,
            std::time::Duration::from_secs(5),
            move || {
                let _ = rdev::simulate(&rdev::EventType::ButtonRelease(Button::Middle));
                let _ = rdev::simulate(&rdev::EventType::KeyRelease(Key::ShiftLeft));
            },
        );
        _sim_timers.push(sim_up);
    }

    // Inisialisasi Database SQLite BMachine.db nyata di AppData/BMachine
    let db = match DatabaseService::init() {
        Ok(d) => Some(Arc::new(Mutex::new(d))),
        Err(e) => {
            eprintln!("Warning: SQLite init error: {}", e);
            None
        }
    };

    // Configs.Window (C#: GetSavedWindowState + OnOpened + App.axaml.cs
    // pre-show): pulihkan ukuran + posisi window utama dari DB.
    // Fallback 960x640 (di-set di atas) bila key tidak ada/rusak.
    // State Maximized dipulihkan via set_maximized (Slint punya API-nya)
    // — TAPI harus setelah window tampil (lihat timer di bawah:
    // set_maximized sebelum show tidak diteruskan WM). LogPanel
    // dipulihkan jalur Dashboard.* yang sudah ada (di bawah).
    // Geometri tersimpan (untuk splash — lihat di bawah): ukuran +
    // posisi yang harus dipulihkan sesudah splash selesai. None =
    // tidak ada kunci valid di DB (fallback 960x640 + posisi OS).
    let mut saved_win_size: Option<(u32, u32)> = None;
    let mut saved_win_pos: Option<(i32, i32)> = None;
    let restore_maximized = if let Some(db_arc) = &db {
        if let Ok(g) = db_arc.lock() {
            let w = g.get("Configs.Window.Width").unwrap_or_default();
            let h = g.get("Configs.Window.Height").unwrap_or_default();
            // C#: bila W/H tidak parse, SELURUH state diabaikan
            // (GetSavedWindowState mengembalikan null) — posisi pun
            // tidak diterapkan.
            if let Some((cw, ch)) = parse_saved_window_size(&w, &h) {
                ui.window().set_size(slint::PhysicalSize::new(cw, ch));
                saved_win_size = Some((cw, ch));
                let x = g.get("Configs.Window.X").unwrap_or_default();
                let y = g.get("Configs.Window.Y").unwrap_or_default();
                if let Some((px, py)) = parse_saved_window_pos(&x, &y) {
                    ui.window().set_position(slint::PhysicalPosition::new(px, py));
                    saved_win_pos = Some((px, py));
                }
            }
            g.get("Configs.Window.State").as_deref() == Some("Maximized")
        } else {
            false
        }
    } else {
        false
    };

    // Splash SELALU di tengah desktop (keputusan abeng 29 Nov 17:38)
    // — bukan di posisi tersimpan seperti sebelumnya (terbukti RDP:
    // splash 960x640 muncul di (78, 78) padahal tengah layar 1280x800
    // adalah (160, 80)). Posisi + ukuran tersimpan diterapkan lagi
    // saat splash selesai (thread bootstrapper di bawah). --no-splash:
    // langsung main di posisi tersimpan, tanpa lewat tengah. Bila
    // ukuran layar tidak terbaca (fail safe), window tetap di posisi
    // restore / default OS.
    if !no_splash {
        if let Some((sw, sh)) = fullscreen::screen_size() {
            let size = ui.window().size();
            let (cx, cy) = fullscreen::centered_window_pos(
                sw,
                sh,
                size.width as i32,
                size.height as i32,
            );
            ui.window().set_position(slint::PhysicalPosition::new(cx, cy));
        }
    }

    // Configs.Window: Maximized diterapkan ~2,5 detik setelah start
    // — window utama baru tampil setelah splash/bootstrapper (~2
    // detik, sama seperti timer buka Dynamic Bar); set_maximized
    // sebelum window tampil tidak diteruskan WM (terbukti di
    // Xvfb+openbox: timer 300 ms tidak mempan, window tetap 960x640).
    // Timer dideklarasi di scope main() (bukan di dalam if) supaya
    // hidup sampai ui.run() selesai.
    let _max_restore_timer = slint::Timer::default();
    if restore_maximized {
        _max_restore_timer.start(
            slint::TimerMode::SingleShot,
            std::time::Duration::from_millis(2500),
            {
                let ui_weak = ui.as_weak();
                move || {
                    if let Some(ui) = ui_weak.upgrade() {
                        ui.window().set_maximized(true);
                    }
                }
            },
        );
    }

    // Configs.Window (C#: MainWindow.OnClosing): simpan ukuran +
    // posisi saat window ditutup (klik × / Alt+F4).
    {
        let db_c = db.clone();
        let ui_weak = ui.as_weak();
        ui.window().on_close_requested(move || {
            if let Some(ui) = ui_weak.upgrade() {
                save_window_state_to_db(&db_c, &ui);
            }
            slint::CloseRequestResponse::HideWindow
        });
    }

    // Dynamic Bar: state bersama (kartu terlihat + poin terakhir +
    // notifikasi). Dibuat di sini supaya blok load SQLite di bawah
    // bisa mengisi baseline poin + visibilitas tersimpan.
    let bar_store: BarStore = Arc::new(Mutex::new(BarState::default()));

    // Island Notch (Aksara): muat Water/Todo/Shelf dari DB ke
    // BarState (sekali saat startup; Focus ephemeral).
    load_notch_island_from_db(&bar_store, &db);

    // Explorer nyata (src/explorer.rs): state bersama — folder saat ini,
    // clipboard, undo, tugas file, Quick Access. Dibuat awal supaya
    // callback settings + timer watcher di bawah bisa memakainya.
    let explorer_state: ExState = Arc::new(Mutex::new(explorer::ExplorerState::default()));

    // Explorer Settings: muat dari DB ke properti root (sekali saat startup;
    // ExplorerSettingsView terikat <=> ke sini).
    {
        let path = ex_db_get(&db, "Configs.Explorer.DefaultPath");
        ui.set_ex_set_path(slint::SharedString::from(path));
        let layout = ex_db_get(&db, "Configs.Explorer.ViewMode");
        let view = match layout.as_str() {
            "Horizontal" => "List",
            "Thumbnail" => "Thumbnails",
            "Tiles" => "Tiles",
            "Split" => "Split",
            _ => "Details",
        };
        ui.set_ex_set_view(slint::SharedString::from(view));
        let sort = ex_db_get(&db, "Configs.Explorer.SortBy");
        ui.set_ex_set_sort(slint::SharedString::from(if sort.is_empty() {
            "Name".to_string()
        } else {
            sort
        }));
        let group = ex_db_get(&db, "Configs.Explorer.GroupBy");
        ui.set_ex_set_group(slint::SharedString::from(if group.is_empty() {
            "Date".to_string()
        } else {
            group
        }));
        ui.set_ex_set_hidden(ex_db_get(&db, "Configs.Explorer.ShowHiddenFiles") == "true");
        let ext = ex_db_get(&db, "Configs.Explorer.ShowFileExtensions");
        ui.set_ex_set_ext(ext != "false"); // default tampil
        let zoom = ex_db_get(&db, "Configs.Explorer.ContentZoom")
            .parse::<i32>()
            .unwrap_or(100);
        ui.set_ex_set_zoom(zoom.clamp(75, 200));
        let showbar = ex_db_get(&db, "Configs.Explorer.ShowPathBar");
        ui.set_ex_set_showbar(showbar != "false"); // default tampil
        ui.set_ex_show_pathbar(showbar != "false");
        let font = ex_db_get(&db, "Configs.Explorer.FontFamily");
        let font = if font.is_empty() { "Inter".to_string() } else { font };
        ui.set_ex_set_font(slint::SharedString::from(font.as_str()));
        ui.set_ex_font(slint::SharedString::from(font.as_str()));
    }
    // Window + flag tampil Dynamic Bar — dibuat awal supaya handler
    // tema (di bawah) bisa menyinkronkan token Design ke bar saat
    // tema berubah.
    let bar_win_cell: std::rc::Rc<std::cell::RefCell<Option<DynamicBarWindow>>> =
        std::rc::Rc::new(std::cell::RefCell::new(None));
    // Window radial — dibuat EAGER saat startup (tersembunyi, 29 Nov
    // 2026; lihat blok eager di bawah): handler tema harus bisa
    // menyinkronkan aksen ke radial yang sedang tampil, dan `show()`
    // saat hotkey ditekan harus bekerja pada native window yang sudah
    // ada (bukan menunggu pembuatan tertunda — jeda itu memberi roda
    // C# kesempatan tampil duluan dan menutupi roda port).
    let radial_win_cell: std::rc::Rc<std::cell::RefCell<Option<RadialMenuWindow>>> =
        std::rc::Rc::new(std::cell::RefCell::new(None));
    // Window sekunder ber-chrome (Spreadsheet / CardList / Toolbox) —
    // dibuat awal juga (alasan sama: handler appearance harus bisa
    // mendorong gaya chrome ke window yang sedang tampil, live tanpa
    // restart; window-nya sendiri baru dibuat saat dibuka).
    let sheet_win_cell: std::rc::Rc<std::cell::RefCell<Option<SpreadsheetWindow>>> =
        std::rc::Rc::new(std::cell::RefCell::new(None));
    let card_win_cell: std::rc::Rc<std::cell::RefCell<Option<CardListWindow>>> =
        std::rc::Rc::new(std::cell::RefCell::new(None));
    let toolbox_win_cell: std::rc::Rc<std::cell::RefCell<Option<ToolboxWindow>>> =
        std::rc::Rc::new(std::cell::RefCell::new(None));
    // State Toolbox (launcher + 3 modul) — hidup sepanjang sesi main,
    // dibagikan ke callback ToolboxWindow (proses background tetap
    // jalan walau window Toolbox ditutup).
    let toolbox_state: std::rc::Rc<std::cell::RefCell<ToolboxState>> =
        std::rc::Rc::new(std::cell::RefCell::new(ToolboxState::new()));
    // CommentWindow (komentar kartu di window terpisah) — dibuat
    // saat segmen panah split button Comment diklik; satu window
    // dipakai ulang untuk semua kartu (dibuat baru tiap buka-ulang
    // setelah tutup, pola sama seperti CardListWindow).
    let comment_win_cell: std::rc::Rc<std::cell::RefCell<Option<CommentWindow>>> =
        std::rc::Rc::new(std::cell::RefCell::new(None));
    let comment_visible: std::rc::Rc<std::cell::Cell<bool>> =
        std::rc::Rc::new(std::cell::Cell::new(false));
    // Asal pembuka CommentWindow (untuk sync-back draft saat
    // ditutup): 0 = AppWindow (detail embedded / Trello window),
    // 1 = CardListWindow.
    let comment_source: std::rc::Rc<std::cell::Cell<u8>> =
        std::rc::Rc::new(std::cell::Cell::new(0));
    // Deskripsi kartu hasil edit lokal (editor Markdown di detail
    // kartu) — kunci = display-id-atau-id-penuh (lihat
    // trello_card_desc_key); diterapkan saat membangun model
    // desc/subs di spawn_trello_sync supaya edit bertahan melewati
    // refresh Trello. Persistensi: edit yang PUT-nya ke Trello
    // gagal tersimpan sebagai override `Trello.DescOverride.<key>`
    // di DB (trello2, item 3) dan dimuat kembali di bawah ini —
    // override menang atas deskripsi API, sama seperti edit sesi.
    // Arc<Mutex<...>> (bukan Rc<RefCell>) karena spawn_trello_sync
    // memindahkannya ke thread sinkronisasi (harus Send).
    let edited_descs: std::sync::Arc<
        std::sync::Mutex<std::collections::HashMap<String, String>>,
    > = std::sync::Arc::new(std::sync::Mutex::new(std::collections::HashMap::new()));
    // Muat override deskripsi dari DB (trello2, item 3).
    if let Some(ref db_mutex) = db {
        let overrides: Vec<(String, String)> = match db_mutex.lock() {
            Ok(g) => g.keys_with_prefix("Trello.DescOverride."),
            Err(_) => Vec::new(),
        };
        if !overrides.is_empty() {
            if let Ok(mut m) = edited_descs.lock() {
                for (k, v) in overrides {
                    if let Some(display_key) = k.strip_prefix("Trello.DescOverride.") {
                        m.insert(display_key.to_string(), v);
                    }
                }
            }
        }
    }
    // BatchWindow terlepas (tear-off BATCH, 28 Nov 2026) — dibuat saat
    // tab BATCH diseret keluar; None = BATCH masih embedded di dashboard.
    let batch_win_cell: BatchWinCell =
        std::rc::Rc::new(std::cell::RefCell::new(None));
    // DocWindow terlepas (tear-off DOC, 28 Nov 2026) — pola sama dengan
    // BatchWindow; None = DOC masih di tab Panel Samping.
    let doc_win_cell: DocWinCell = std::rc::Rc::new(std::cell::RefCell::new(None));
    // Popup window (PR #2): PopupListWindow (daftar ComboBox) +
    // FlyoutWindow (menu profil) — dibuat EAGER di bawah (pola sama
    // dengan radial) + state popup yang sedang tampil (satu popup
    // dalam satu waktu; None = tidak ada popup).
    let popup_list_cell: PopupListCell =
        std::rc::Rc::new(std::cell::RefCell::new(None));
    let flyout_win_cell: FlyoutWinCell =
        std::rc::Rc::new(std::cell::RefCell::new(None));
    // ThemePopupWindow (daftar tema, PR #3) — dibuat EAGER di bawah.
    let theme_win_cell: ThemeWinCell =
        std::rc::Rc::new(std::cell::RefCell::new(None));
    let popup_state_cell: PopupStateCell =
        std::rc::Rc::new(std::cell::RefCell::new(None));
    // Gaya flyout saat FlyoutWindow terakhir dibuka ("" = belum
    // pernah dibuka sesi ini) — bila gaya berubah, open_flyout
    // membuat ulang window (piksel gaya lama bisa tertinggal bila
    // window dipakai ulang lintas gaya + menyusut).
    let flyout_last_style: std::rc::Rc<std::cell::RefCell<String>> =
        std::rc::Rc::new(std::cell::RefCell::new(String::new()));
    // Waktu drag terakhir mode pet (wander tidak jalan 5 detik
    // setelah user selesai men-drag avatar).
    let pet_last_drag: Arc<Mutex<Instant>> =
        Arc::new(Mutex::new(Instant::now()));
    // Pet PetDex aktif — runtime sheet + mesin animasi (dibagi
    // timer frame, pembuka bar, handler Settings).
    let pet_runtime: std::rc::Rc<std::cell::RefCell<PetRuntime>> =
        std::rc::Rc::new(std::cell::RefCell::new(PetRuntime::new()));
    let bar_visible: std::rc::Rc<std::cell::Cell<bool>> =
        std::rc::Rc::new(std::cell::Cell::new(false));

    // Pulihkan lebar + state Log Panel dari DB (C#: LogPanelWidth +
    // IsLogPanelOpen; nilai nyata abeng 287.6 / True). Default 288px
    // bila belum ada simpanan; lebar di-clamp >= 180 (maks di-clamp
    // saat drag, bukan di sini). Argumen --log (QA) menang atas state
    // tersimpan — restore state dilewati bila --log diberikan.
    if let Some(ref db_mutex) = db {
        if let Ok(db_guard) = db_mutex.lock() {
            if let Some(v) = db_guard.get("Dashboard.LogPanelWidth") {
                if let Ok(w) = v.parse::<f32>() {
                    if w >= 180.0 {
                        ui.set_log_panel_width(w);
                    }
                }
            }
            if !log_arg {
                if let Some(v) = db_guard.get("Dashboard.IsLogPanelOpen") {
                    ui.set_show_logpanel(v == "True" || v == "true");
                }
            }
        }
    }

    let doc_mgr = Arc::new(Mutex::new(DocManager::default()));
    // Muat tab redaksi tersimpan (DB `Doc.Tabs`) + daftar teks sumber
    // pengaturan DOC (`Doc.NameSources` / `Doc.AddressSources`).
    if let Some(dbm) = &db {
        if let Ok(g) = dbm.lock() {
            if let Some(json) = g.get("Doc.Tabs") {
                let mut mgr = doc_mgr.lock().unwrap();
                *mgr = DocManager::from_json(&json);
            }
            if let Some(json) = g.get("Doc.NameSources") {
                if let Ok(v) = serde_json::from_str::<Vec<String>>(&json) {
                    doc_mgr.lock().unwrap().name_sources = v;
                }
            }
            if let Some(json) = g.get("Doc.AddressSources") {
                if let Ok(v) = serde_json::from_str::<Vec<String>>(&json) {
                    doc_mgr.lock().unwrap().address_sources = v;
                }
            }
        }
    }
    {
        let mgr = doc_mgr.lock().unwrap();
        push_doc_to_ui(&ui, &mgr);
    }
    let proc_log = Arc::new(Mutex::new(ProcessLogService::default()));

    // BATCH state (Batch Master): roots + seleksi + Folder Reguler.
    // LocalOutput/OkeBase dibaca dari DB (key port dulu, lalu key C#).
    let batch_state = Arc::new(Mutex::new(batch::BatchState::default()));
    // Worker hitung file latar (PR #9, 30 Nov 2026): jalan rekursif
    // `count_files_recursive` dipindah dari UI thread ke sini — dulu
    // tiap push treeview menghitung ulang SEMUA folder terlihat di
    // UI thread (terukur 4,7 dtk untuk 99 ribu file di VM; di PC
    // abeng menit-menit → Windows menandai "Not Responding").
    // UI kini membaca cache (`BatchState::counts`); worker mengisi
    // cache lewat kanal, timer 250ms di bawah mengurasnya. Thread
    // mati sendiri saat semua pengirim di-drop (tutup aplikasi).
    let (count_req_tx, count_req_rx) = std::sync::mpsc::channel::<String>();
    let (count_res_tx, count_res_rx) = std::sync::mpsc::channel::<(String, batch::FileCounts)>();
    std::thread::spawn(move || {
        while let Ok(path) = count_req_rx.recv() {
            let counts = batch::count_files_recursive(std::path::Path::new(&path));
            if count_res_tx.send((path, counts)).is_err() {
                break;
            }
        }
    });
    batch_state.lock().unwrap().count_tx = Some(count_req_tx);
    let count_res_rx = Arc::new(Mutex::new(count_res_rx));
    let batch_ctx = Arc::new(Mutex::new(BatchCtxTarget::default()));
    // Target Locker yang menunggu password (dialog BUKA/KUNCI):
    // diisi saat menu konteks KUNCI/BUKA KUNCI dipilih, dibaca saat
    // password dikonfirmasi, dikosongkan setelahnya (29 Nov 2026).
    // Password sendiri TIDAK PERNAH disimpan di sini — hanya path +
    // panel + mode; password hanya hidup di argumen callback dialog.
    let locker_pending: Arc<Mutex<Option<LockerPending>>> = Arc::new(Mutex::new(None));
    {
        let mut st = batch_state.lock().unwrap();
        st.local_output = batch_db_get(&db, "Paths.LocalOutput", "Configs.Master.LocalOutput");
        st.oke_base = batch_db_get(&db, "Paths.OkeBase", "Configs.Master.OkeBase");
        // Hitungan file (28 Nov 2026; 29 Nov 2026: tiap panel punya
        // Hitung sendiri — SOURCE dan OUTPUT bisa beda jenis;
        // kunci baru dibaca dulu, fallback kunci lama supaya
        // pilihan abeng yang sudah tersimpan tidak hilang).
        st.file_count_ext_src = batch::valid_file_count_ext(&batch_db_get(
            &db,
            "Batch.FileCountExtensionSource",
            "Batch.FileCountExtension",
        ))
        .to_string();
        st.file_count_ext_out = batch::valid_file_count_ext(&batch_db_get(
            &db,
            "Batch.FileCountExtensionOutput",
            "Batch.FileCountExtension",
        ))
        .to_string();
        // Kombinasi jenis file yang dihitung saat Hitung = "Semua"
        // (Settings, sub-text "2 jpg, 5 png"); default ["jpg"].
        st.count_exts = batch::valid_count_exts(&batch_db_get(
            &db,
            "Settings.Batch.CountExts",
            "Settings.Batch.CountExts",
        ));
        if let Some(ref dbm) = db {
            if let Ok(g) = dbm.lock() {
                if let Some(v) = g.get("Batch.FolderReguler") {
                    // Format baru: JSON array RegulerDir {path, locked,
                    // last_output}; format lama (array string) dimigrasi.
                    if let Ok(list) = serde_json::from_str::<Vec<batch::RegulerDir>>(v.as_str()) {
                        st.reguler_dirs = list.into_iter().filter(|d| !d.path.trim().is_empty()).collect();
                    } else if let Ok(list) = serde_json::from_str::<Vec<String>>(v.as_str()) {
                        st.reguler_dirs = list
                            .into_iter()
                            .filter(|p| !p.trim().is_empty())
                            .map(|p| batch::RegulerDir::new(&p))
                            .collect();
                    }
                }
                if let Some(v) = g.get("Batch.FolderReguler.Active") {
                    st.reguler_active = v.clone();
                }
                if let Some(v) = g.get("Batch.WorkingSet") {
                    if let Ok(list) = serde_json::from_str::<Vec<batch::WorkingSetEntry>>(v.as_str()) {
                        st.working_set = list
                            .into_iter()
                            .filter(|e| !e.path.trim().is_empty())
                            .take(batch::WORKING_SET_MAX)
                            .collect();
                    }
                }
            }
        }
    }
    // Dorong state BATCH awal ke UI (drop zone kosong sampai folder dipilih).
    push_batch_to_ui(&ui, &batch_state.lock().unwrap(), &batch_win_cell);

    // Panel Samping — grup TAMBAHAN MASTER + DOKUMEN (28 Nov 2026).
    // Master: key port `Paths.AdditionalMaster`, baca jatuh ke C#
    // `Configs.Master.AdditionalPaths`; dokumen: `Panel.Dokumen`.
    let panel_master = Arc::new(Mutex::new(Vec::<panel_extra::AdditionalMasterEntry>::new()));
    let panel_docs = Arc::new(Mutex::new(Vec::<panel_extra::DokumenEntry>::new()));
    // Peta indeks tampilan (hasil filter `master-search`) -> indeks asli;
    // callback am-* menerima indeks tampilan (lihat push_panel_extra_to_ui).
    let panel_master_view = Arc::new(Mutex::new(Vec::<usize>::new()));
    {
        if let Some(ref dbm) = db {
            if let Ok(g) = dbm.lock() {
                let raw = g
                    .get("Paths.AdditionalMaster")
                    .or_else(|| g.get("Configs.Master.AdditionalPaths"))
                    .unwrap_or_default();
                *panel_master.lock().unwrap() = panel_extra::parse_additional_master(&raw);
                if let Some(v) = g.get("Panel.Dokumen") {
                    *panel_docs.lock().unwrap() = panel_extra::parse_panel_docs(&v);
                }
            }
        }
    }
    push_panel_extra_to_ui(
        &ui,
        &panel_master.lock().unwrap(),
        &panel_docs.lock().unwrap(),
        "",
        &panel_master_view,
    );

    // Master Browser tree — Panel Samping tab MASTER (30 Nov 2026).
    // Path master utama = key C# `Configs.Master.LastTemplatePath`
    // (di port tidak ada UI yang menulisnya; dibaca untuk interop
    // bila abeng mengaturnya lewat C#). Tree dibangun dari daftar
    // yang sama dengan grup TAMBAHAN MASTER di atas.
    let master_main_path = Arc::new(Mutex::new(String::new()));
    let master_tree_state = Arc::new(Mutex::new(master_tree::MasterTreeState::default()));
    {
        if let Some(ref dbm) = db {
            if let Ok(g) = dbm.lock() {
                if let Some(v) = g.get("Configs.Master.LastTemplatePath") {
                    *master_main_path.lock().unwrap() = v;
                }
            }
        }
    }
    {
        let mut t = master_tree_state.lock().unwrap();
        t.rebuild(
            &panel_master.lock().unwrap(),
            &master_main_path.lock().unwrap(),
            "",
        );
        push_master_tree_to_ui(&ui, &t);
    }

    // BATCH executor (tahap 3): handle run + daftar script master dari
    // Scripts/Master/*.py (nama/urutan dari scripts.json bila ada).
    let batch_run_handle = Arc::new(batch_exec::BatchRunHandle::new());
    let batch_scripts = Arc::new(Mutex::new(batch_exec::scan_master_scripts(
        &batch_scripts_dir(&db),
    )));
    {
        let names: Vec<String> = batch_scripts
            .lock()
            .unwrap()
            .iter()
            .map(|e| e.display.clone())
            .collect();
        if !names.is_empty() {
            ui.set_batch_scripts(sheet_model(names));
        }
    }

    // Folder Reguler — state scan popup Kelola (tahap 4): hasil scan
    // penuh + filter aktif. Scan jalan di thread latar; hasilnya masuk
    // lewat channel, dibaca timer 250ms (pola _sheets_inbox_timer).
    let reguler_scan_state = Arc::new(Mutex::new(RegulerScanState {
        dir: String::new(),
        all: Vec::new(),
        filter: String::new(),
        month: db
            .as_ref()
            .and_then(|m| m.lock().ok())
            .and_then(|g| g.get("Batch.FolderReguler.Month"))
            .unwrap_or_default(),
        scanning: false,
    }));
    let reguler_scan_rx: Arc<
        Mutex<Option<std::sync::mpsc::Receiver<(String, Vec<batch::RegulerRow>)>>>,
    > = Arc::new(Mutex::new(None));

    // Daftar Folder Reguler = tampilan awal BATCH (28 Nov 2026):
    // tampil INSTAN dari cache scan terakhir (DB), lalu worker latar
    // refresh inkremental (hanya bulan yang mtime-nya berubah).
    // Tanpa cache (baru pertama kali / ganti direktori) → scan penuh.
    {
        let dir = {
            let s = batch_state.lock().unwrap();
            if !s.reguler_active.is_empty()
                && s.reguler_dirs.iter().any(|d| d.path == s.reguler_active)
            {
                s.reguler_active.clone()
            } else {
                s.reguler_dirs
                    .first()
                    .map(|d| d.path.clone())
                    .unwrap_or_default()
            }
        };
        if !dir.is_empty() && std::path::Path::new(&dir).is_dir() {
            let cache = load_reguler_cache(&db);
            let cache_hit = cache.as_ref().map(|c| c.dir == dir).unwrap_or(false);
            if cache_hit {
                let cache = cache.unwrap();
                {
                    let mut sc = reguler_scan_state.lock().unwrap();
                    sc.dir = dir.clone();
                    sc.all = cache.rows.clone();
                    sc.scanning = false;
                }
                // Dorong daftar dari cache sekarang (tampil instan).
                {
                    let s = batch_state.lock().unwrap();
                    let sc = reguler_scan_state.lock().unwrap();
                    push_reguler_to_ui_inner(&ui, &s, &sc, false);
                }
                spawn_reguler_incremental(
                    dir,
                    cache,
                    db.clone(),
                    batch_state.clone(),
                    reguler_scan_state.clone(),
                    ui.as_weak(),
                    batch_win_cell.clone(),
                );
            } else {
                {
                    let mut sc = reguler_scan_state.lock().unwrap();
                    sc.dir = dir.clone();
                    sc.scanning = true;
                }
                spawn_reguler_scan(&dir, &reguler_scan_rx, master_lib_dirs(&db));
            }
        }
    }

    // Daftar awal dari working set bila tidak ada cache/scan yang
    // mengisinya (28 Nov 2026): tanpa ini reguler-scan-rows tetap
    // model kosong sampai ada scan/refresh, padahal working set
    // (tersimpan di DB) sudah berisi sekolah — Daftar tampak kosong
    // di tab BATCH pertama kali dibuka. Fallback working-set di
    // reguler_display_rows yang mengisi barisnya.
    {
        let s = batch_state.lock().unwrap();
        let sc = reguler_scan_state.lock().unwrap();
        push_reguler_to_ui_inner(&ui, &s, &sc, false);
    }

    // Task Manager — window OS terpisah (tahap 5): cell + flag tampil,
    // pola sama seperti sheet_win / DynamicBarWindow (buka-ulang selalu
    // buat window baru).
    let task_win: std::rc::Rc<std::cell::RefCell<Option<TaskManagerWindow>>> =
        std::rc::Rc::new(std::cell::RefCell::new(None));
    let task_win_visible: std::rc::Rc<std::cell::Cell<bool>> =
        std::rc::Rc::new(std::cell::Cell::new(false));

    {
        // Benih log startup nyata (mencerminkan langkah bootstrapper C#).
        proc_log.lock().unwrap().seed_boot();
    }

    // Sinkronisasi baca setting awal dari SQLite jika ada
    let mut init_trello_key = String::new();
    let mut init_trello_tok = String::new();
    let mut init_trello_base_url = String::new();
    let mut init_edit_list = String::new();
    let mut init_rev_list = String::new();
    let mut init_late_list = String::new();

    if let Some(ref db_mutex) = db {
        if let Ok(mut db_guard) = db_mutex.lock() {
            // Kredensial Trello: C# menyimpannya di Windows Credential
            // Manager (bukan DB) — baca vault dulu, fallback DB
            // (credman.rs). Tanpa ini port tidak pernah melihat
            // kredensial C# (DB asli tidak punya baris
            // Trello.ApiKey/Token sama sekali — ditemukan 28 Nov
            // 2026, dashboard 0 card). Nilai DB di sini sudah
            // di-unquote oleh db.get (C# menulis string dikutip JSON).
            let vault_key = credman::read_secret("Trello.ApiKey");
            let vault_tok = credman::read_secret("Trello.Token");
            if let Some(key) = vault_key
                .clone()
                .or_else(|| db_guard.get("Trello.ApiKey"))
            {
                eprintln!(
                    "[trello] api-key dimuat ({} karakter, sumber: {})",
                    key.chars().count(),
                    if vault_key.is_some() { "vault" } else { "db" }
                );
                init_trello_key = key.clone();
                ui.set_trello_api_key(slint::SharedString::from(key));
            }
            if let Some(token) = vault_tok
                .clone()
                .or_else(|| db_guard.get("Trello.Token"))
            {
                eprintln!(
                    "[trello] token dimuat ({} karakter, sumber: {})",
                    token.chars().count(),
                    if vault_tok.is_some() { "vault" } else { "db" }
                );
                init_trello_tok = token.clone();
                ui.set_trello_token(slint::SharedString::from(token));
            }
            // Base URL server board (default Trello asli; Trello
            // kantor diganti di Settings — tanpa rebuild).
            if let Some(v) = db_guard.get("Trello.BaseUrl") {
                init_trello_base_url = trello_api::normalize_base_url(&v);
            }
            if init_trello_base_url.is_empty() {
                init_trello_base_url = trello_api::DEFAULT_BASE_URL.to_string();
            }
            ui.set_trello_base_url(slint::SharedString::from(init_trello_base_url.as_str()));
            if let Some(v) = db_guard.get("Trello.EditingBoardId") {
                ui.set_editing_board_id(slint::SharedString::from(v));
            }
            if let Some(v) = db_guard.get("Trello.EditingListId") {
                init_edit_list = v.clone();
                ui.set_editing_list_id(slint::SharedString::from(v));
            }
            if let Some(v) = db_guard.get("Trello.RevisionBoardId") {
                ui.set_revision_board_id(slint::SharedString::from(v));
            }
            if let Some(v) = db_guard.get("Trello.RevisionListId") {
                init_rev_list = v.clone();
                ui.set_revision_list_id(slint::SharedString::from(v));
            }
            if let Some(v) = db_guard.get("Trello.LateBoardId") {
                ui.set_late_board_id(slint::SharedString::from(v));
            }
            if let Some(v) = db_guard.get("Trello.LateListId") {
                init_late_list = v.clone();
                ui.set_late_list_id(slint::SharedString::from(v));
            }
            if let Some(v) = db_guard.get("Trello.QcBoardId") {
                ui.set_qc_board_id(slint::SharedString::from(v));
            }
            if let Some(v) = db_guard.get("Trello.AccBoardId") {
                ui.set_acc_board_id(slint::SharedString::from(v));
            }
            if let Some(v) = db_guard.get("Trello.AccListId") {
                ui.set_acc_list_id(slint::SharedString::from(v));
            }
            // Interval auto-refresh Trello (detik) — key baru
            // `Trello.RefreshInterval`; kosong = default 60 (C#
            // `Settings.Interval.*`). Field Settings selama ini mati
            // (default "30" hardcode, tidak tersimpan) — mulai run ini
            // field itu hidup dan dibaca timer auto-refresh.
            if let Some(v) = db_guard.get("Trello.RefreshInterval") {
                ui.set_app_trello_interval(slint::SharedString::from(v));
            } else {
                ui.set_app_trello_interval(slint::SharedString::from("60"));
            }
            if let Some(sheet_id) = db_guard.get("Google.SheetId") {
                ui.set_google_sheet_id(slint::SharedString::from(sheet_id));
            }
            if let Some(v) = db_guard.get("Google.CredsPath") {
                ui.set_google_creds_path(slint::SharedString::from(v));
            }
            if let Some(v) = db_guard.get("Google.SheetName") {
                ui.set_google_sheet_name(slint::SharedString::from(v));
            }
            if let Some(v) = db_guard.get("Google.SheetColumn") {
                ui.set_google_sheet_col(slint::SharedString::from(v));
            }
            if let Some(v) = db_guard.get("Google.SheetRow") {
                ui.set_google_sheet_row(slint::SharedString::from(v));
            }
            if let Some(v) = db_guard.get("Spreadsheet.SheetName") {
                ui.set_spreadsheet_sheet_name(slint::SharedString::from(v));
            }
            if let Some(v) = db_guard.get("Spreadsheet.Range") {
                ui.set_spreadsheet_range(slint::SharedString::from(v));
            }
            if let Some(v) = db_guard.get("Leaderboard.Range") {
                ui.set_lb_harian_range(slint::SharedString::from(v));
            }
            if let Some(v) = db_guard.get("Leaderboard.MonthlyRange") {
                ui.set_lb_bulanan_range(slint::SharedString::from(v));
            }
            if let Some(pts) = db_guard.get("Stat.Points") {
                ui.set_stat_points(slint::SharedString::from(pts.as_str()));
                // Baseline poin Dynamic Bar: timer sinkronisasi tidak
                // boleh mengira poin naik saat pertama jalan.
                if let Ok(mut st) = bar_store.lock() {
                    st.last_points = pts.trim().replace('.', "").parse::<i64>().ok();
                }
            } else {
                ui.set_stat_points(slint::SharedString::from("0"));
            }
            // Dynamic Bar tampil atau tidak (default tampil bila
            // belum pernah diatur).
            if let Some(v) = db_guard.get("Settings.DynamicBar.Visible") {
                ui.set_app_dynamic_bar_visible(!(v == "false" || v == "0"));
            }
            // Notch hidup: mode + voice (default: notch, voice
            // nyala, volume 80, suara otomatis = Bahasa Indonesia
            // bila ada voice id-ID di sistem, kalau tidak ada
            // pakai suara default sistem).
            // Tampilan Dynamic Island (default "pill"; abeng
            // 29 Nov 2026: 3 tampilan — "pill" (pill lama),
            // "notch" (Notch ala Aksara), "pet" (Avatar Pet).
            // Nilai "notch" lama = pill → dimigrasi sekali via
            // penanda Settings.Notch.ModeMigrated).
            let mode_migrated = db_guard
                .get("Settings.Notch.ModeMigrated")
                .map(|v| v == "1")
                .unwrap_or(false);
            let (notch_mode, need_mode_write) = migrate_notch_mode(
                db_guard.get("Settings.Notch.Mode").as_deref(),
                mode_migrated,
            );
            if need_mode_write {
                if let Err(e) = db_guard.set("Settings.Notch.Mode", &notch_mode, "String") {
                    eprintln!("gagal migrasi Settings.Notch.Mode: {e}");
                }
                if let Err(e) = db_guard.set("Settings.Notch.ModeMigrated", "1", "String") {
                    eprintln!("gagal tulis Settings.Notch.ModeMigrated: {e}");
                }
            }
            ui.set_app_notch_mode(slint::SharedString::from(notch_mode.as_str()));
            // Kurangi gerakan (ReduceMotion, Aksara): semua durasi
            // animasi island Notch → 1ms. Default false.
            let reduce_motion = db_guard
                .get("Settings.Notch.ReduceMotion")
                .map(|v| v == "true" || v == "True" || v == "1")
                .unwrap_or(false);
            ui.set_app_notch_reduce_motion(reduce_motion);
            // Gaya mata maskot (default "nusa"; nilai tak dikenal
            // → "nusa" via valid_eye_style).
            let mut eye_style = "nusa".to_string();
            if let Some(v) = db_guard.get("Settings.Notch.EyeStyle") {
                eye_style = valid_eye_style(&v);
            }
            ui.set_app_notch_eye_style(slint::SharedString::from(eye_style.as_str()));
            // Warna pill notch (default hitam #000000; nilai tak
            // valid → hitam via normalize_pill_hex).
            let mut pill_hex = "#000000".to_string();
            if let Some(v) = db_guard.get("Settings.Notch.PillColor") {
                if let Some(norm) = normalize_pill_hex(&v) {
                    pill_hex = norm;
                }
            }
            ui.set_app_notch_pill_hex(slint::SharedString::from(pill_hex.as_str()));
            ui.set_app_notch_pill_hex_good(slint::SharedString::from(pill_hex.as_str()));
            // Warna pill + glow disimpan ke properti `*-user`
            // (29 Nov 2026, Sakuga menyeluruh); efektif diturunkan
            // apply_appearance dari sini + preset (Sakuga → pill
            // pink + glow cyan).
            ui.set_app_notch_pill_color_user(valid_pill_color(&pill_hex));
            let mut glow_hex = "#3388ff".to_string();
            if let Some(v) = db_guard.get("Settings.Notch.GlowColor") {
                if let Some(norm) = normalize_pill_hex(&v) {
                    glow_hex = norm;
                }
            }
            ui.set_app_notch_glow_color_user(valid_pill_color(&glow_hex));
            // Gaya radial (default "glass"; nilai tak dikenal →
            // "glass"). Jumlah segmen ring DITURUNKAN dari slot
            // terlihat (DB `Radial.Slots`, Editor Radial Menu,
            // 29 Nov 2026) — Settings.Radial.Segments tidak lagi
            // dibaca.
            let mut radial_style = "glass".to_string();
            if let Some(v) = db_guard.get("Settings.Radial.Style") {
                radial_style = valid_radial_style(&v);
            }
            ui.set_app_radial_style_user(slint::SharedString::from(radial_style.as_str()));
            // Slot radial (seed template bila fresh install) +
            // daftar nama ikon untuk picker editor.
            let radial_slots = radial_slots::load_slots_guard(&mut db_guard);
            push_radial_editor_arrays(&ui, &radial_slots);
            push_radial_editor_selection(&ui, &db, &radial_slots, -1);
            ui.set_app_radial_icon_names(shared_str_model(
                icons::ALL_ICON_NAMES
                    .iter()
                    .map(|n| n.to_string())
                    .collect(),
            ));
            // Gaya toggle on/off (default "classic"; nilai tak
            // dikenal → "classic" via valid_toggle_style).
            let mut toggle_style = "classic".to_string();
            if let Some(v) = db_guard.get("Settings.ToggleStyle") {
                toggle_style = theme::valid_toggle_style(&v);
            }
            ui.set_app_toggle_style_user(slint::SharedString::from(toggle_style.as_str()));
            // Paket ikon (default "lucide"; nilai tak dikenal →
            // "lucide" via valid_icon_pack). Path didorong ke Design
            // window utama di sini — sebelum ui.run() — supaya ikon
            // splash + dashboard sudah benar sejak frame pertama.
            let mut icon_pack = "lucide".to_string();
            if let Some(v) = db_guard.get("Settings.IconPack") {
                icon_pack = icons::valid_icon_pack(&v);
            }
            ui.set_app_icon_pack(slint::SharedString::from(icon_pack.as_str()));
            theme::push_icons(&Design::get(&ui), &icon_pack);
            // Gaya flyout profil (default "standard"; nilai tak
            // dikenal → "standard" via valid_flyout_style).
            let mut flyout_style = "standard".to_string();
            if let Some(v) = db_guard.get("Settings.ProfileFlyoutStyle") {
                flyout_style = theme::valid_flyout_style(&v);
            }
            ui.set_app_flyout_style_user(slint::SharedString::from(flyout_style.as_str()));
            // Sidebar Settings ciut/lebarkan (default terbuka;
            // nilai tak dikenal → terbuka).
            let mut sidebar_collapsed = false;
            if let Some(v) = db_guard.get("Settings.SidebarCollapsed") {
                sidebar_collapsed = v == "true" || v == "1";
            }
            ui.set_app_settings_sidebar_collapsed(sidebar_collapsed);
            let mut vcfg = voice::VoiceConfig::default();
            if let Some(v) = db_guard.get("Settings.Notch.VoiceEnabled") {
                vcfg.enabled = !(v == "false" || v == "0");
            }
            if let Some(v) = db_guard.get("Settings.Notch.VoiceName") {
                vcfg.voice_name = v;
            }
            if let Some(v) = db_guard.get("Settings.Notch.VoiceVolume") {
                if let Ok(n) = v.parse::<i32>() {
                    vcfg.volume = n.clamp(0, 100);
                }
            }
            ui.set_app_notch_voice_enabled(vcfg.enabled);
            ui.set_app_notch_voice_name(slint::SharedString::from(vcfg.voice_name.as_str()));
            ui.set_app_notch_voice_volume(slint::SharedString::from(vcfg.volume.to_string()));
            // Auto-hide Dynamic Island ala layzee (default ON;
            // nilai tak dikenal → ON).
            let mut notch_auto_hide = true;
            if let Some(v) = db_guard.get("Settings.Notch.AutoHide") {
                notch_auto_hide = !(v == "false" || v == "0");
            }
            ui.set_app_notch_auto_hide(notch_auto_hide);
            voice::set_config(vcfg.clone());
            // Daftar suara SAPI (Windows saja; di Linux kosong —
            // ComboBox di Settings hanya menampilkan "Otomatis").
            // Di Windows enumerasi ini ~0,5 detik.
            let voices = voice::list_voices();
            let mut voice_display: Vec<slint::SharedString> =
                vec![slint::SharedString::from("Otomatis (Indonesia bila ada)")];
            let mut voice_names: Vec<slint::SharedString> =
                vec![slint::SharedString::from("")];
            for v in &voices {
                voice_display.push(slint::SharedString::from(format!(
                    "{} ({})",
                    v.name, v.culture
                )));
                voice_names.push(slint::SharedString::from(v.name.as_str()));
            }
            ui.set_app_notch_voices(slint::ModelRc::new(slint::VecModel::from(
                voice_display,
            )));
            ui.set_app_notch_voice_names(slint::ModelRc::new(slint::VecModel::from(
                voice_names,
            )));
            let voice_idx = if vcfg.voice_name.is_empty() {
                0
            } else {
                voices
                    .iter()
                    .position(|v| v.name == vcfg.voice_name)
                    .map(|i| i + 1)
                    .unwrap_or(0)
            };
            ui.set_app_notch_voice_index(voice_idx as i32);
            // Pet PetDex aktif ("" = blob bawaan) + daftar
            // ter-install (ComboBox + daftar di Settings).
            let mut active_pet = String::new();
            if let Some(v) = db_guard.get("Settings.Notch.Pet") {
                active_pet = v;
            }
            pet_runtime.borrow_mut().load_active(&active_pet);
            refresh_pet_lists(&ui, &active_pet);
            if let Some(v) = db_guard.get("User.Name") {
                ui.set_app_user_name(slint::SharedString::from(v.clone()));
                let initial = v
                    .chars()
                    .next()
                    .map(|c| c.to_uppercase().collect::<String>())
                    .filter(|s| !s.is_empty())
                    .unwrap_or_else(|| "U".to_string());
                ui.set_app_user_initial(slint::SharedString::from(initial));
            }
            // Gambar profil kustom (abeng, 29 Nov 2026): DB `User.Avatar`
            // = `custom:<path>` (konvensi C#). File hilang / rusak →
            // diam-diam kembali ke default (ikon generik / huruf awal),
            // jangan crash saat startup.
            // STARTUP CEPAT (abeng, 29 Nov 2026, 19:50 — "kalo bikin
            // lambat akali ya"): rencana diputuskan dari header saja
            // (tanpa decode). Salinan kecil → muat sinkron seperti dulu
            // (cepat). Salinan kebesaran → window tampil dulu dengan
            // avatar default; decode + tulis ulang jalan di thread
            // background, gambar dipasang lewat `invoke_from_event_loop`
            // begitu siap. Pilihan yang diambil: default dulu, bukan
            // menahan window — layar hitam ~2 menit jauh lebih
            // mengganggu daripada avatar yang muncul menyusul.
            if let Some(v) = db_guard.get("User.Avatar") {
                if let avatar::AvatarValue::Custom(path) = avatar::parse_avatar_value(&v) {
                    match avatar::startup_avatar_plan(&path) {
                        avatar::StartupAvatar::Missing => {}
                        avatar::StartupAvatar::Small => {
                            if let Some(img) = avatar::load_avatar_image(&path) {
                                ui.set_app_avatar_image(img);
                                ui.set_app_avatar_set(true);
                            }
                        }
                        avatar::StartupAvatar::Oversized => {
                            let ui_weak = ui.as_weak();
                            let path_clone = path.clone();
                            std::thread::spawn(move || {
                                let before =
                                    avatar::avatar_file_fingerprint(&path_clone);
                                let Some((rgba, format)) =
                                    avatar::load_oversized_avatar_for_startup(&path_clone)
                                else {
                                    // Hilang / rusak di tengah jalan →
                                    // diam, tetap avatar default.
                                    return;
                                };
                                // File berubah sejak dibaca (user sempat
                                // ganti gambar) → jangan timpa hasil baru
                                // dan jangan pasang gambar lama.
                                if avatar::avatar_file_fingerprint(&path_clone) != before {
                                    return;
                                }
                                // Tulis ulang versi kecil di tempat
                                // (format dipertahankan) — satu decode
                                // dipakai tampil + tulis, tanpa decode kedua.
                                let _ = avatar::save_avatar_rgba_with_format(
                                    &rgba, &path_clone, format,
                                );
                                // `slint::Image` tidak `Send` — bangun di
                                // UI thread dari RGBA (Vec<u8>, `Send`).
                                let _ = slint::invoke_from_event_loop(move || {
                                    if let Some(ui) = ui_weak.upgrade() {
                                        ui.set_app_avatar_image(avatar::rgba_to_image(&rgba));
                                        ui.set_app_avatar_set(true);
                                    }
                                });
                            });
                        }
                    }
                }
            }
            if let Some(v) = db_guard.get("Paths.LocalOutput") {
                ui.set_app_path_local(slint::SharedString::from(v));
            }
            if let Some(v) = db_guard.get("Paths.OkeBase") {
                ui.set_app_path_okebase(slint::SharedString::from(v));
            }
            if let Some(v) = db_guard.get("Paths.Photoshop") {
                ui.set_app_path_photoshop(slint::SharedString::from(v));
            }
            if let Some(v) = db_guard.get("Paths.PasFoto") {
                ui.set_app_path_pasfoto(slint::SharedString::from(v));
            }
            if let Some(v) = db_guard.get("Paths.Manasik") {
                ui.set_app_path_manasik(slint::SharedString::from(v));
            }
            if let Some(v) = db_guard.get("Paths.Wisuda") {
                ui.set_app_path_wisuda(slint::SharedString::from(v));
            }
            if let Some(v) = db_guard.get("Paths.Profesi") {
                ui.set_app_path_profesi(slint::SharedString::from(v));
            }
            // Pembaruan (29 Nov 2026): folder LAN + auto-check.
            // Default auto-check true bila belum pernah disimpan.
            if let Some(v) = db_guard.get("Update.Folder") {
                ui.set_app_update_folder(slint::SharedString::from(v));
            }
            if let Some(v) = db_guard.get("Update.AutoCheck") {
                let on = !(v.eq_ignore_ascii_case("false") || v == "0");
                ui.set_app_update_auto_check(on);
            }
            if let Some(v) = db_guard.get("Trello.IsConnected") {
                // C# menulis "True" (kapital) — bandingkan tak peka
                // huruf; sebelumnya "True" dibaca false (28 Nov 2026).
                let conn = v.eq_ignore_ascii_case("true") || v == "1";
                ui.set_app_trello_connected(conn);
                if conn {
                    ui.set_app_trello_status(slint::SharedString::from("Tersambung ke Trello."));
                }
            }
            if let Some(v) = db_guard.get("Settings.Language") {
                ui.set_app_lang(slint::SharedString::from(v));
            }
            if let Some(v) = db_guard.get("Settings.Batch.Filter") {
                ui.set_batch_file_filter(slint::SharedString::from(v));
            }
            // Jenis file yang dihitung saat Hitung = "Semua" (Settings,
            // sub-text "2 jpg, 5 png"; default ["jpg"]).
            if let Some(v) = db_guard.get("Settings.Batch.CountExts") {
                set_batch_count_bools(&ui, &batch::valid_count_exts(&v));
            }
            theme::load_theme_from_db(&ui, &db_guard);
            // Lisensi Sakuga (29 Nov 2026): baca ID komputer +
            // status lisensi. Bila preset tersimpan Sakuga tapi
            // lisensi tidak lolos validasi ulang (mis. DB disalin
            // ke komputer lain) → cabut lisensi + kembali ke
            // BMachine Dark, sebelum ui.run() (tidak ada kilas
            // Sakuga).
            let machine_id = machine_id::machine_id();
            ui.set_app_machine_id(slint::SharedString::from(
                machine_id.as_ref().map(|m| m.raw.clone()).unwrap_or_default(),
            ));
            let machine_raw = machine_id
                .as_ref()
                .map(|m| m.raw.as_str())
                .unwrap_or("");
            if theme::is_sakuga_preset(ui.get_app_theme_preset().as_str())
                && !license::revalidate_stored(&db_guard, machine_raw)
            {
                license::clear_license(&mut db_guard);
                let _ = theme::apply_preset(&ui, "bmachine-dark");
                theme::save_theme_to_db(&ui, &mut db_guard);
            }
            ui.set_app_sakuga_licensed(license::is_licensed(&db_guard));
        }
    }

    // Sapaan flyout profil dari jam lokal (C# DashboardViewModel:
    // <12 GoodMorning, <15 GoodAfternoon, else GoodEvening).
    {
        use chrono::Timelike;
        let hour = chrono::Local::now().hour();
        let greeting = if hour < 12 {
            "Selamat pagi"
        } else if hour < 15 {
            "Selamat siang"
        } else {
            "Selamat sore"
        };
        ui.set_greeting_text(slint::SharedString::from(greeting));
    }
    // Versi aplikasi untuk footer flyout (C# AppVersion =
    // assembly ToString(2) = "15.15").
    ui.set_app_version(slint::SharedString::from(APP_VERSION));
    // Versi port Rust (Cargo.toml) untuk About + updater — yang
    // dibandingkan dengan tag rilis `bmachine-v*` (bukan "15.15").
    ui.set_port_version(slint::SharedString::from(
        local_update::CURRENT_VERSION,
    ));
    // Versi lengkap untuk splash (C# SplashViewModel.VersionText).
    ui.set_splash_version(slint::SharedString::from(format!(
        "VERSION {}",
        APP_VERSION_FULL
    )));

    // Default widget status awal persis C# (0 jika belum tersambung, bukan angka demo)
    ui.set_stat_editing(slint::SharedString::from("0"));
    ui.set_stat_revision(slint::SharedString::from("0"));
    ui.set_stat_late(slint::SharedString::from("0"));

    // ---- Spreadsheet: state guard + draft (C# SpreadsheetRowAnchorGuard
    // + SpreadsheetDraftStore). Satu state dipakai bersama tampilan
    // embedded (SheetsView) + window (SpreadsheetWindow).
    let sheet_state: std::rc::Rc<std::cell::RefCell<spreadsheet_guard::SpreadsheetState>> = {
        let (sheet_id, sheet_name) = if let Some(ref db_mutex) = db {
            match db_mutex.lock() {
                Ok(g) => (
                    g.get("Google.SheetId").filter(|s| !s.is_empty()).unwrap_or_else(|| "LOCAL".to_string()),
                    // NAMA TAB spreadsheet = Spreadsheet.SheetName (bukan
                    // Google.SheetName — itu tab POIN, mis. EDITOR HARIAN;
                    // memakai tab poin di sini membuat simpan live menulis
                    // ke tab yang salah — ditemukan saat verifikasi mock
                    // 28 Nov 2026: status menampilkan "(EDITOR HARIAN)").
                    g.get("Spreadsheet.SheetName").filter(|s| !s.is_empty()).unwrap_or_else(|| "ALL DATA REGULER".to_string()),
                ),
                Err(_) => ("LOCAL".to_string(), "ALL DATA REGULER".to_string()),
            }
        } else {
            ("LOCAL".to_string(), "ALL DATA REGULER".to_string())
        };
        let snap = read_sheet_snapshot(&db, &sheet_id, &sheet_name);
        // Snapshot dari sesi live sebelumnya (offline): pulihkan kolom
        // dari header tersimpan supaya data terakhir tampil dengan
        // header yang benar (bukan 7 kolom lokal) — mode tetap lokal
        // (live=false) sampai fetch live berhasil.
        let restored_live_cols: Option<(
            Vec<sheet_model::DynColumn>,
            Option<usize>,
            Vec<String>,
            i32,
        )> = if !snap.headers.is_empty() && !snap.rows.is_empty() {
            let mut values = vec![snap.headers.clone()];
            values.extend(snap.rows.iter().cloned());
            let widths = read_column_widths(&db);
            let live = sheets_api::parse_live_sheet(values, &widths);
            if live.headers.is_empty() {
                None
            } else {
                let widths_vec: Vec<f32> = live
                    .columns
                    .iter()
                    .enumerate()
                    .map(|(i, c)| widths.get(&i).copied().unwrap_or(c.width_px))
                    .collect();
                Some((
                    sheets_api::to_dyn_columns(&live, Some(&widths_vec)),
                    live.key_col,
                    live.headers.clone(),
                    snap.first_sheet_row,
                ))
            }
        } else {
            None
        };
        let (init_cols, init_first_row, init_key) = match &restored_live_cols {
            Some((cols, key, _, first)) => (cols.len(), *first, *key),
            None => (7, 1, Some(0)),
        };
        let mut st = spreadsheet_guard::SpreadsheetState::new(
            sheet_id,
            sheet_name,
            init_first_row,
            init_cols,
            snap.rows.clone(),
            init_key,
        );
        if let Some((cols, key, headers, _)) = restored_live_cols {
            st.set_live_columns(cols, key, headers, init_first_row);
            st.live = false; // kolom live, data lokal — belum terhubung
        } else {
            st.set_headers(
                sheet_model::SHEET_COLUMNS
                    .iter()
                    .map(|c| c.header.to_string())
                    .collect(),
            );
        }
        st.drafts = load_sheet_drafts(&db);
        // Pulihkan draft ke grid (hanya yang nilai aslinya masih cocok —
        // C# RestoreDraftsAsync; sisa tetap tersimpan di DB).
        let (display, applied, remaining) = st.reload(snap.rows.clone());
        persist_sheet_drafts(&db, &st.drafts);
        push_grid_to_main(&ui, &st, &display);
        // Kalender bulan ini.
        {
            let (ty, tm, td) = sheet_model::today_ymd();
            push_cal_state_main(&ui, ty, tm, td);
        }
        // Jumlah draft hidup = diterapkan + sisa (keduanya belum
        // tersimpan); status "dipulihkan" tetap pakai `applied`.
        if !st.drafts.is_empty() {
            ui.set_sheet_has_draft(true);
            ui.set_sheet_draft_count(st.drafts.len() as i32);
            let leftover = if !remaining.is_empty() {
                format!(
                    " {} draft tidak bisa diterapkan karena data sheet sudah berubah.",
                    remaining.len()
                )
            } else {
                String::new()
            };
            ui.set_sheet_status_text(slint::SharedString::from(format!(
                "{} perubahan draft dipulihkan, belum di-push ke sheet.{}",
                applied, leftover
            )));
        }
        std::rc::Rc::new(std::cell::RefCell::new(st))
    };

    // ---- Google Sheets LIVE: channel inbox + pemicu fetch startup ----
    // Thread fetch/tulis mengirim SheetsInboxMsg lewat channel ini;
    // timer _sheets_inbox_timer (di bawah, dekat _bar_sync_timer) yang
    // menerapkan ke state di thread UI. Dibuat di sini supaya fetch
    // startup bisa langsung diminta (tidak menahan splash).
    let (sheets_tx_raw, sheets_rx) = mpsc::channel::<SheetsInboxMsg>();
    let sheets_tx = std::rc::Rc::new(sheets_tx_raw);
    let sheets_inbox: std::rc::Rc<std::cell::RefCell<Option<mpsc::Receiver<SheetsInboxMsg>>>> =
        std::rc::Rc::new(std::cell::RefCell::new(Some(sheets_rx)));
    let sheets_pending_save: std::rc::Rc<
        std::cell::RefCell<Option<PendingLiveSave>>,
    > = std::rc::Rc::new(std::cell::RefCell::new(None));
    let sheets_op_deadline: std::rc::Rc<std::cell::RefCell<Option<Instant>>> =
        std::rc::Rc::new(std::cell::RefCell::new(None));
    // Fetch live saat startup (thread latar — splash tidak tertahan).
    // Bila konfigurasi belum lengkap, status jujur offline langsung.
    {
        let cfg = SheetsConfig::from_db(&db);
        if cfg.is_live_ready() {
            ui.set_sheet_status_text(slint::SharedString::from(
                "Menghubungkan ke Google Sheets…",
            ));
            *sheets_op_deadline.borrow_mut() = Some(Instant::now());
            request_live_fetch(db.clone(), (*sheets_tx).clone());
        } else {
            let st = sheet_state.borrow();
            ui.set_sheet_status_text(slint::SharedString::from(offline_sheet_status(&st)));
        }
    }

    // Baris sheet di-preload dari DB (Rust mengisi, bukan demo UI);
    // leaderboard dimuat load_leaderboard() (dipakai juga saat refresh FAB).
    {
        let mut sheet_rows: Vec<slint::SharedString> = vec![];
        if let Some(ref db_mutex) = db {
            if let Ok(db_guard) = db_mutex.lock() {
                for i in 1..=10 {
                    let key = format!("Sheet.Row.{}", i);
                    if let Some(v) = db_guard.get(&key) {
                        sheet_rows.push(slint::SharedString::from(v.clone()));
                    }
                }
            }
        }
        let sheet_count = sheet_rows.len() as i32;
        let sc0: Vec<slint::SharedString> = sheet_rows
            .iter()
            .map(|r| slint::SharedString::from(r.split('\t').next().unwrap_or("").to_string()))
            .collect();
        let sc1: Vec<slint::SharedString> = sheet_rows
            .iter()
            .map(|r| slint::SharedString::from(r.split('\t').nth(1).unwrap_or("").to_string()))
            .collect();
        let sc2: Vec<slint::SharedString> = sheet_rows
            .iter()
            .map(|r| slint::SharedString::from(r.split('\t').nth(2).unwrap_or("").to_string()))
            .collect();
        ui.set_sheet_rows(slint::ModelRc::new(slint::VecModel::from(sheet_rows)));
        ui.set_sheet_row_count(sheet_count);
        ui.set_sheet_col0(slint::ModelRc::new(slint::VecModel::from(sc0)));
        ui.set_sheet_col1(slint::ModelRc::new(slint::VecModel::from(sc1)));
        ui.set_sheet_col2(slint::ModelRc::new(slint::VecModel::from(sc2)));
    }
    load_leaderboard(&ui, &db);

    // Sinkronisasi kartu Trello live (mengisi count widget + daftar kartu nyata)
    fn extract_card_display_id(name: &str) -> String {
        if let Some(idx) = name.find('_') {
            let prefix = &name[..idx];
            if !prefix.is_empty() && prefix.chars().all(|c| c.is_ascii_digit()) {
                return prefix.to_string();
            }
        }
        String::new()
    }

    // Kunci deskripsi hasil edit lokal: display-id-atau-id-penuh,
    // SAMA seperti konstruksi `list-ids` (lihat blok EDITING di
    // bawah) — supaya edit bertahan melewati refresh Trello.
    fn trello_card_desc_key(c: &trello_api::TrelloCardItem) -> String {
        let did = extract_card_display_id(&c.name);
        if did.is_empty() {
            c.id.clone()
        } else {
            did
        }
    }

    /// Nama label kartu Trello sebagai teks polos — nama label dari
    /// API bisa mengandung sintaks Markdown (mis. "**5 NOVEMBER
    /// 2026**"); chip label menampilkan teks polos, bukan sintaks
    /// mentah (trello2, item 5).
    fn trello_label_plain(
        labels: &Option<Vec<trello_api::TrelloLabel>>,
        idx: usize,
    ) -> String {
        let raw = labels
            .as_ref()
            .and_then(|l| l.get(idx))
            .and_then(|l| l.name.clone())
            .unwrap_or_default();
        markdown::plain_first_line(&raw)
    }

    // Deskripsi efektif kartu: hasil edit lokal (edited_descs) bila
    // ada, else deskripsi dari API Trello.
    fn trello_effective_desc(
        edited: &std::collections::HashMap<String, String>,
        c: &trello_api::TrelloCardItem,
    ) -> String {
        let key = trello_card_desc_key(c);
        edited
            .get(&key)
            .cloned()
            .unwrap_or_else(|| c.desc.clone().unwrap_or_default())
    }

    // Interval auto-refresh Trello (detik) dari properti Settings
    // (`app-trello-interval`, key DB `Trello.RefreshInterval`).
    // Override env `BMACHINE_TRELLO_INTERVAL_SECS` HANYA untuk tes
    // (mempercepat siklus verifikasi — tanpa clamp, tanpa minimum) —
    // di produksi variabel ini tidak diset sehingga jalurnya selalu
    // lewat parse + clamp (default 60, min 30).
    fn trello_refresh_interval(ui: &AppWindow) -> std::time::Duration {
        if let Ok(v) = std::env::var("BMACHINE_TRELLO_INTERVAL_SECS") {
            if let Ok(s) = v.trim().parse::<u64>() {
                if s > 0 {
                    return std::time::Duration::from_secs(s);
                }
            }
        }
        std::time::Duration::from_secs(trello_api::parse_refresh_interval_seconds(
            &ui.get_app_trello_interval(),
        ))
    }

    /// Urutan + pos kartu Trello per list (EDITING=0, REVISION=1,
    /// LATE=2) — sumber kebenaran lokal untuk drag reorder (diisi
    /// tiap sync berhasil; pratinjau drag mengurutkan ulang ini,
    /// commit PUT pos ke API; gagal PUT → snapshot dikembalikan).
    type TrelloCardStore =
        std::sync::Arc<std::sync::Mutex<[Vec<trello_api::TrelloCardItem>; 3]>>;

    /// State drag kartu Trello (satu drag dalam satu waktu; dipakai
    /// juga sebagai guard supaya auto-refresh tidak menimpa urutan
    /// pratinjau / urutan yang menunggu PUT selesai).
    struct TrelloDragState {
        active: bool,
        category: String,
        snapshot: Vec<trello_api::TrelloCardItem>,
        dragged_id: String,
    }

    type TrelloDragShared = std::sync::Arc<std::sync::Mutex<TrelloDragState>>;

    fn trello_cat_index(cat: &str) -> Option<usize> {
        match cat {
            "EDITING" => Some(0),
            "REVISION" => Some(1),
            "LATE" => Some(2),
            _ => None,
        }
    }

    /// Pindah satu baris model (old → new) lewat pertukaran
    /// bersebelahan (C# `ObservableCollection.Move` — tanpa downcast
    /// ke VecModel; `set_row_data` ada di trait `slint::Model`).
    fn move_model_row<T: Clone>(model: &slint::ModelRc<T>, old: usize, new: usize) {
        if old == new {
            return;
        }
        let count = model.row_count();
        if old >= count || new >= count {
            return;
        }
        if old < new {
            for i in old..new {
                let (Some(a), Some(b)) = (model.row_data(i), model.row_data(i + 1)) else {
                    return;
                };
                model.set_row_data(i, b);
                model.set_row_data(i + 1, a);
            }
        } else {
            for i in (new..old).rev() {
                let (Some(a), Some(b)) = (model.row_data(i), model.row_data(i + 1)) else {
                    return;
                };
                model.set_row_data(i, b);
                model.set_row_data(i + 1, a);
            }
        }
    }

    /// Terapkan pindah baris ke 11 array kartu sejajar AppWindow
    /// kategori itu (titles/subs/due/done/desc/ids/api-ids/urls/
    /// label1/label2/atts).
    fn move_app_card_models(ui: &AppWindow, cat_idx: usize, old: usize, new: usize) {
        match cat_idx {
            0 => {
                move_model_row(&ui.get_editing_titles(), old, new);
                move_model_row(&ui.get_editing_subs(), old, new);
                move_model_row(&ui.get_editing_due(), old, new);
                move_model_row(&ui.get_editing_done(), old, new);
                move_model_row(&ui.get_editing_desc(), old, new);
                move_model_row(&ui.get_editing_ids(), old, new);
                move_model_row(&ui.get_editing_card_ids(), old, new);
                move_model_row(&ui.get_editing_urls(), old, new);
                move_model_row(&ui.get_editing_label1(), old, new);
                move_model_row(&ui.get_editing_label2(), old, new);
                move_model_row(&ui.get_editing_atts(), old, new);
            }
            1 => {
                move_model_row(&ui.get_revision_titles(), old, new);
                move_model_row(&ui.get_revision_subs(), old, new);
                move_model_row(&ui.get_revision_due(), old, new);
                move_model_row(&ui.get_revision_done(), old, new);
                move_model_row(&ui.get_revision_desc(), old, new);
                move_model_row(&ui.get_revision_ids(), old, new);
                move_model_row(&ui.get_revision_card_ids(), old, new);
                move_model_row(&ui.get_revision_urls(), old, new);
                move_model_row(&ui.get_revision_label1(), old, new);
                move_model_row(&ui.get_revision_label2(), old, new);
                move_model_row(&ui.get_revision_atts(), old, new);
            }
            _ => {
                move_model_row(&ui.get_late_titles(), old, new);
                move_model_row(&ui.get_late_subs(), old, new);
                move_model_row(&ui.get_late_due(), old, new);
                move_model_row(&ui.get_late_done(), old, new);
                move_model_row(&ui.get_late_desc(), old, new);
                move_model_row(&ui.get_late_ids(), old, new);
                move_model_row(&ui.get_late_card_ids(), old, new);
                move_model_row(&ui.get_late_urls(), old, new);
                move_model_row(&ui.get_late_label1(), old, new);
                move_model_row(&ui.get_late_label2(), old, new);
                move_model_row(&ui.get_late_atts(), old, new);
            }
        }
    }

    /// Terapkan pindah baris ke 11 array kartu CardListWindow.
    fn move_window_card_models(w: &CardListWindow, old: usize, new: usize) {
        move_model_row(&w.get_card_titles(), old, new);
        move_model_row(&w.get_card_subs(), old, new);
        move_model_row(&w.get_card_due(), old, new);
        move_model_row(&w.get_card_done(), old, new);
        move_model_row(&w.get_card_desc(), old, new);
        move_model_row(&w.get_card_ids(), old, new);
        move_model_row(&w.get_card_api_ids(), old, new);
        move_model_row(&w.get_card_urls(), old, new);
        move_model_row(&w.get_card_label1(), old, new);
        move_model_row(&w.get_card_label2(), old, new);
        move_model_row(&w.get_card_atts(), old, new);
    }

    /// `true` bila dua ModelRc menunjuk instance yang sama (window
    /// menyalin ModelRc AppWindow saat dibuka — bila sama, pindah
    /// sekali saja cukup; bila refresh sudah mengganti model AppWindow,
    /// window memegang instance lama dan keduanya harus dipindah).
    fn models_shared<T>(a: &slint::ModelRc<T>, b: &slint::ModelRc<T>) -> bool {
        std::ptr::eq(a.as_any(), b.as_any())
    }

    /// Terapkan pindah baris kartu ke AppWindow + CardListWindow yang
    /// sedang terbuka (kategori sama). `win` = window yang sedang
    /// terbuka (None bila tertutup); sengaja `&CardListWindow`, bukan
    /// Rc cell — supaya bisa dipakai dari thread PUT (Weak upgrade
    /// di event loop) tanpa melanggar Send.
    fn apply_card_move(
        ui: &AppWindow,
        win: Option<&CardListWindow>,
        cat_idx: usize,
        old: usize,
        new: usize,
    ) {
        move_app_card_models(ui, cat_idx, old, new);
        if let Some(w) = win {
            let cat = w.get_category();
            if trello_cat_index(cat.as_str()) != Some(cat_idx) {
                return;
            }
            // Bila window memegang instance model yang sama dengan
            // AppWindow, pindah sekali (di atas) sudah cukup.
            let shared = match cat_idx {
                0 => models_shared(&ui.get_editing_titles(), &w.get_card_titles()),
                1 => models_shared(&ui.get_revision_titles(), &w.get_card_titles()),
                _ => models_shared(&ui.get_late_titles(), &w.get_card_titles()),
            };
            if !shared {
                move_window_card_models(w, old, new);
            }
        }
    }

    /// Pulihkan urutan kartu dari snapshot (drag batal / drop tanpa
    /// pindah / PUT gagal): store = snapshot, model dipindah balik
    /// dari posisi saat ini ke `orig`.
    fn restore_trello_drag_snapshot(
        ui: &AppWindow,
        win: Option<&CardListWindow>,
        card_store: &TrelloCardStore,
        cat_idx: usize,
        snapshot: Vec<trello_api::TrelloCardItem>,
        dragged_id: &str,
        orig: usize,
    ) {
        if let Ok(mut store) = card_store.lock() {
            if let Some(cards) = store.get_mut(cat_idx) {
                let cur = cards.iter().position(|c| c.id == dragged_id);
                *cards = snapshot;
                if let Some(cur) = cur {
                    if cur != orig {
                        apply_card_move(ui, win, cat_idx, cur, orig);
                    }
                }
            }
        }
    }

    fn spawn_trello_sync(
        ui_weak: slint::Weak<AppWindow>,
        k: String,
        t: String,
        base_url: String,
        el: String,
        rl: String,
        ll: String,
        show_toast: bool,
        bar_store: BarStore,
        trello_state: std::sync::Arc<trello_api::TrelloSyncState>,
        edited_descs: std::sync::Arc<
            std::sync::Mutex<std::collections::HashMap<String, String>>,
        >,
        card_store: TrelloCardStore,
        drag_state: TrelloDragShared,
    ) {
        std::thread::spawn(move || {
            let mut synced = 0usize;
            // Error fetch pertama (trello2, item 6): refresh manual
            // harus memberi tahu bila gagal, bukan toast "sukses".
            let mut first_err: Option<String> = None;
            // Log diagnosis (28 Nov 2026: dashboard 0 card di PC
            // tanpa jejak — kredensial/list ID tidak pernah
            // tercatat). Hanya PANJANG kredensial, bukan isinya.
            eprintln!(
                "[trello] sync mulai: key {} karakter, token {} karakter, base {}, lists editing={} revision={} late={}",
                k.chars().count(),
                t.chars().count(),
                base_url,
                !el.is_empty(),
                !rl.is_empty(),
                !ll.is_empty()
            );
            if !k.is_empty() && !t.is_empty() {
                // Skip bila list ini masih di-fetch thread lain
                // (auto-refresh / refresh manual — `if (!IsRefreshing)`
                // ala C#). `try_begin` juga me-reset `last_sync` list
                // ini, jadi refresh manual ikut me-reset timer.
                if !el.is_empty() && trello_state.try_begin(0) {
                    let cards_res =
                        trello_api::TrelloApiService::fetch_cards(&base_url, &k, &t, &el);
                    if let Err(e) = &cards_res {
                        eprintln!("[trello] EDITING fetch gagal: {}", e);
                        if first_err.is_none() {
                            first_err = Some(format!("EDITING: {}", e));
                        }
                    }
                    if let Ok(cards) = cards_res
                    {
                        synced += cards.len();
                        // Store urutan + pos (batch13 drag reorder) —
                        // dilewat bila drag sedang berjalan di list ini
                        // (jangan timpa urutan pratinjau dengan API).
                        let dragging_editing = drag_state
                            .lock()
                            .map(|d| d.active && d.category == "EDITING")
                            .unwrap_or(false);
                        if !dragging_editing {
                            if let Ok(mut store) = card_store.lock() {
                                store[0] = cards.clone();
                            }
                        }
                        // Dynamic Bar: kartu baru di list ini.
                        if let Ok(mut st) = bar_store.lock() {
                            let fresh = record_list_sync(
                                &mut st,
                                &el,
                                "EDITING",
                                &cards
                                    .iter()
                                    .map(|c| (c.id.clone(), c.name.clone()))
                                    .collect::<Vec<_>>(),
                            );
                            if fresh > 0 {
                                voice::speak_event("Ada kartu baru masuk di EDITING.");
                                // Maskot kaget sebentar (ekspresi blob, lihat
                                // effective-mood di DynamicBarWindow).
                                st.pet_mood_until = Some((
                                    "surprised".to_string(),
                                    Instant::now() + std::time::Duration::from_secs(3),
                                ));
                            }
                        }
                        let count = format!("{}", cards.len());
                        let titles: Vec<slint::SharedString> = cards
                            .iter()
                            .map(|c| slint::SharedString::from(c.name.as_str()))
                            .collect();
                        // Deskripsi efektif: hasil edit lokal
                        // (edited_descs) mengalahkan deskripsi API —
                        // dipakai subs (baris pertama) + descs.
                        let edited = edited_descs.lock().unwrap();
                        let eff_descs: Vec<String> = cards
                            .iter()
                            .map(|c| trello_effective_desc(&edited, c))
                            .collect();
                        drop(edited);
                        let subs: Vec<slint::SharedString> = eff_descs
                            .iter()
                            .map(|d| {
                                let s = markdown::plain_first_line(d);
                                slint::SharedString::from(if s.is_empty() {
                                    "Trello Card"
                                } else {
                                    s.as_str()
                                })
                            })
                            .collect();
                        let dues: Vec<slint::SharedString> = cards
                            .iter()
                            .map(|c| {
                                let d = c.due.as_deref().unwrap_or("-");
                                slint::SharedString::from(d.get(..10).unwrap_or(d))
                            })
                            .collect();
                        let ids: Vec<slint::SharedString> = cards
                            .iter()
                            .map(|c| {
                                let did = extract_card_display_id(&c.name);
                                slint::SharedString::from(if did.is_empty() {
                                    c.id.clone()
                                } else {
                                    did
                                })
                            })
                            .collect();
                        // ID API asli (c.id) — dipakai PUT deskripsi +
                        // komentar ke API (trello2, item 3/4).
                        let card_ids: Vec<slint::SharedString> = cards
                            .iter()
                            .map(|c| slint::SharedString::from(c.id.as_str()))
                            .collect();
                        let dones: Vec<bool> = vec![false; cards.len()];
                        // Link web kartu dari API (`shortUrl`) — detail
                        // kartu membukanya di browser; kosong bila server
                        // tidak mengembalikannya.
                        let urls: Vec<slint::SharedString> = cards
                            .iter()
                            .map(|c| {
                                slint::SharedString::from(
                                    c.short_url.clone().unwrap_or_default(),
                                )
                            })
                            .collect();
                        let descs: Vec<slint::SharedString> = eff_descs
                            .iter()
                            .map(|d| slint::SharedString::from(d.as_str()))
                            .collect();
                        // Label Trello kartu (nama label; maks 2 dipakai
                        // detail: label-1 + label-2) + jumlah lampiran
                        // (badges.attachments) — tampil di detail kartu
                        // (ref trello-sidepanel-ref.jpg, 28 Nov 2026).
                        let label1s: Vec<slint::SharedString> = cards
                            .iter()
                            .map(|c| slint::SharedString::from(trello_label_plain(&c.labels, 0)))
                            .collect();
                        let label2s: Vec<slint::SharedString> = cards
                            .iter()
                            .map(|c| slint::SharedString::from(trello_label_plain(&c.labels, 1)))
                            .collect();
                        let atts: Vec<i32> = cards
                            .iter()
                            .map(|c| {
                                c.badges
                                    .as_ref()
                                    .and_then(|b| b.attachments)
                                    .unwrap_or(0) as i32
                            })
                            .collect();
                        let drag_guard_editing = drag_state.clone();
                        let _ = ui_weak.upgrade_in_event_loop(move |u| {
                            // Drag reorder sedang berjalan di list ini:
                            // jangan timpa urutan pratinjau dengan
                            // urutan API (refresh berikutnya yang akan
                            // menyelaraskan).
                            if drag_guard_editing
                                .lock()
                                .map(|d| d.active && d.category == "EDITING")
                                .unwrap_or(false)
                            {
                                return;
                            }
                            u.set_stat_editing(count.into());
                            u.set_editing_titles(slint::ModelRc::new(slint::VecModel::from(
                                titles.clone(),
                            )));
                            u.set_editing_subs(slint::ModelRc::new(slint::VecModel::from(
                                subs.clone(),
                            )));
                            u.set_editing_due(slint::ModelRc::new(slint::VecModel::from(
                                dues.clone(),
                            )));
                            u.set_editing_ids(slint::ModelRc::new(slint::VecModel::from(ids)));
                            u.set_editing_card_ids(slint::ModelRc::new(slint::VecModel::from(card_ids)));
                            u.set_editing_urls(slint::ModelRc::new(slint::VecModel::from(urls)));
                            u.set_editing_done(slint::ModelRc::new(slint::VecModel::from(dones)));
                            u.set_editing_desc(slint::ModelRc::new(slint::VecModel::from(descs.clone())));
                            u.set_editing_label1(slint::ModelRc::new(slint::VecModel::from(label1s.clone())));
                            u.set_editing_label2(slint::ModelRc::new(slint::VecModel::from(label2s.clone())));
                            u.set_editing_atts(slint::ModelRc::new(slint::VecModel::from(atts.clone())));
                            if u.get_list_category().as_str() == "EDITING"
                                || u.get_trello_window_cat().as_str() == "EDITING"
                            {
                                u.set_list_titles(slint::ModelRc::new(slint::VecModel::from(
                                    titles,
                                )));
                                u.set_list_subs(slint::ModelRc::new(slint::VecModel::from(subs)));
                                u.set_list_due(slint::ModelRc::new(slint::VecModel::from(dues)));
                            }
                        });
                    }
                    trello_state.finish(0);
                }
                if !rl.is_empty() && trello_state.try_begin(1) {
                    let cards_res =
                        trello_api::TrelloApiService::fetch_cards(&base_url, &k, &t, &rl);
                    if let Err(e) = &cards_res {
                        eprintln!("[trello] REVISION fetch gagal: {}", e);
                        if first_err.is_none() {
                            first_err = Some(format!("REVISION: {}", e));
                        }
                    }
                    if let Ok(cards) = cards_res
                    {
                        synced += cards.len();
                        // Store urutan + pos (batch13 drag reorder) —
                        // dilewat bila drag sedang berjalan di list ini.
                        let dragging_revision = drag_state
                            .lock()
                            .map(|d| d.active && d.category == "REVISION")
                            .unwrap_or(false);
                        if !dragging_revision {
                            if let Ok(mut store) = card_store.lock() {
                                store[1] = cards.clone();
                            }
                        }
                        // Dynamic Bar: kartu baru di list ini.
                        if let Ok(mut st) = bar_store.lock() {
                            let fresh = record_list_sync(
                                &mut st,
                                &rl,
                                "REVISION",
                                &cards
                                    .iter()
                                    .map(|c| (c.id.clone(), c.name.clone()))
                                    .collect::<Vec<_>>(),
                            );
                            if fresh > 0 {
                                voice::speak_event("Ada kartu baru masuk di REVISION.");
                                // Maskot kaget sebentar (ekspresi blob, lihat
                                // effective-mood di DynamicBarWindow).
                                st.pet_mood_until = Some((
                                    "surprised".to_string(),
                                    Instant::now() + std::time::Duration::from_secs(3),
                                ));
                            }
                        }
                        let count = format!("{}", cards.len());
                        let titles: Vec<slint::SharedString> = cards
                            .iter()
                            .map(|c| slint::SharedString::from(c.name.as_str()))
                            .collect();
                        let edited = edited_descs.lock().unwrap();
                        let eff_descs: Vec<String> = cards
                            .iter()
                            .map(|c| trello_effective_desc(&edited, c))
                            .collect();
                        drop(edited);
                        let subs: Vec<slint::SharedString> = eff_descs
                            .iter()
                            .map(|d| {
                                let s = markdown::plain_first_line(d);
                                slint::SharedString::from(if s.is_empty() { "Revisi" } else { s.as_str() })
                            })
                            .collect();
                        let dues: Vec<slint::SharedString> = cards
                            .iter()
                            .map(|c| {
                                let d = c.due.as_deref().unwrap_or("-");
                                slint::SharedString::from(d.get(..10).unwrap_or(d))
                            })
                            .collect();
                        let ids: Vec<slint::SharedString> = cards
                            .iter()
                            .map(|c| slint::SharedString::from(extract_card_display_id(&c.name)))
                            .collect();
                        // ID API asli (c.id) — dipakai PUT deskripsi +
                        // komentar ke API (trello2, item 3/4).
                        let card_ids: Vec<slint::SharedString> = cards
                            .iter()
                            .map(|c| slint::SharedString::from(c.id.as_str()))
                            .collect();
                        let dones: Vec<bool> = vec![false; cards.len()];
                        let urls: Vec<slint::SharedString> = cards
                            .iter()
                            .map(|c| {
                                slint::SharedString::from(
                                    c.short_url.clone().unwrap_or_default(),
                                )
                            })
                            .collect();
                        let descs: Vec<slint::SharedString> = eff_descs
                            .iter()
                            .map(|d| slint::SharedString::from(d.as_str()))
                            .collect();
                        // Label Trello kartu (nama label; maks 2 dipakai
                        // detail: label-1 + label-2) + jumlah lampiran
                        // (badges.attachments) — tampil di detail kartu
                        // (ref trello-sidepanel-ref.jpg, 28 Nov 2026).
                        let label1s: Vec<slint::SharedString> = cards
                            .iter()
                            .map(|c| slint::SharedString::from(trello_label_plain(&c.labels, 0)))
                            .collect();
                        let label2s: Vec<slint::SharedString> = cards
                            .iter()
                            .map(|c| slint::SharedString::from(trello_label_plain(&c.labels, 1)))
                            .collect();
                        let atts: Vec<i32> = cards
                            .iter()
                            .map(|c| {
                                c.badges
                                    .as_ref()
                                    .and_then(|b| b.attachments)
                                    .unwrap_or(0) as i32
                            })
                            .collect();
                        let drag_guard_revision = drag_state.clone();
                        let _ = ui_weak.upgrade_in_event_loop(move |u| {
                            // Drag reorder sedang berjalan di list ini:
                            // jangan timpa urutan pratinjau dengan
                            // urutan API.
                            if drag_guard_revision
                                .lock()
                                .map(|d| d.active && d.category == "REVISION")
                                .unwrap_or(false)
                            {
                                return;
                            }
                            u.set_stat_revision(count.into());
                            u.set_revision_titles(slint::ModelRc::new(slint::VecModel::from(
                                titles.clone(),
                            )));
                            u.set_revision_subs(slint::ModelRc::new(slint::VecModel::from(
                                subs.clone(),
                            )));
                            u.set_revision_due(slint::ModelRc::new(slint::VecModel::from(
                                dues.clone(),
                            )));
                            u.set_revision_ids(slint::ModelRc::new(slint::VecModel::from(ids)));
                            u.set_revision_card_ids(slint::ModelRc::new(slint::VecModel::from(card_ids)));
                            u.set_revision_urls(slint::ModelRc::new(slint::VecModel::from(urls)));
                            u.set_revision_done(slint::ModelRc::new(slint::VecModel::from(dones)));
                            u.set_revision_desc(slint::ModelRc::new(slint::VecModel::from(descs.clone())));
                            u.set_revision_label1(slint::ModelRc::new(slint::VecModel::from(label1s.clone())));
                            u.set_revision_label2(slint::ModelRc::new(slint::VecModel::from(label2s.clone())));
                            u.set_revision_atts(slint::ModelRc::new(slint::VecModel::from(atts.clone())));
                            if u.get_list_category().as_str() == "REVISION"
                                || u.get_trello_window_cat().as_str() == "REVISION"
                            {
                                u.set_list_titles(slint::ModelRc::new(slint::VecModel::from(
                                    titles,
                                )));
                                u.set_list_subs(slint::ModelRc::new(slint::VecModel::from(subs)));
                                u.set_list_due(slint::ModelRc::new(slint::VecModel::from(dues)));
                            }
                        });
                    }
                    trello_state.finish(1);
                }
                if !ll.is_empty() && trello_state.try_begin(2) {
                    let cards_res =
                        trello_api::TrelloApiService::fetch_cards(&base_url, &k, &t, &ll);
                    if let Err(e) = &cards_res {
                        eprintln!("[trello] LATE fetch gagal: {}", e);
                        if first_err.is_none() {
                            first_err = Some(format!("LATE: {}", e));
                        }
                    }
                    if let Ok(cards) = cards_res
                    {
                        synced += cards.len();
                        // Store urutan + pos (batch13 drag reorder) —
                        // dilewat bila drag sedang berjalan di list ini.
                        let dragging_late = drag_state
                            .lock()
                            .map(|d| d.active && d.category == "LATE")
                            .unwrap_or(false);
                        if !dragging_late {
                            if let Ok(mut store) = card_store.lock() {
                                store[2] = cards.clone();
                            }
                        }
                        // Dynamic Bar: kartu baru di list ini.
                        if let Ok(mut st) = bar_store.lock() {
                            let fresh = record_list_sync(
                                &mut st,
                                &ll,
                                "LATE",
                                &cards
                                    .iter()
                                    .map(|c| (c.id.clone(), c.name.clone()))
                                    .collect::<Vec<_>>(),
                            );
                            if fresh > 0 {
                                voice::speak_event("Ada kartu baru masuk di LATE.");
                                // Maskot kaget sebentar (ekspresi blob, lihat
                                // effective-mood di DynamicBarWindow).
                                st.pet_mood_until = Some((
                                    "surprised".to_string(),
                                    Instant::now() + std::time::Duration::from_secs(3),
                                ));
                            }
                        }
                        let count = format!("{}", cards.len());
                        let titles: Vec<slint::SharedString> = cards
                            .iter()
                            .map(|c| slint::SharedString::from(c.name.as_str()))
                            .collect();
                        let edited = edited_descs.lock().unwrap();
                        let eff_descs: Vec<String> = cards
                            .iter()
                            .map(|c| trello_effective_desc(&edited, c))
                            .collect();
                        drop(edited);
                        let subs: Vec<slint::SharedString> = eff_descs
                            .iter()
                            .map(|d| {
                                let s = markdown::plain_first_line(d);
                                slint::SharedString::from(if s.is_empty() { "Susulan" } else { s.as_str() })
                            })
                            .collect();
                        let dues: Vec<slint::SharedString> = cards
                            .iter()
                            .map(|c| {
                                let d = c.due.as_deref().unwrap_or("-");
                                slint::SharedString::from(d.get(..10).unwrap_or(d))
                            })
                            .collect();
                        let ids: Vec<slint::SharedString> = cards
                            .iter()
                            .map(|c| slint::SharedString::from(extract_card_display_id(&c.name)))
                            .collect();
                        // ID API asli (c.id) — dipakai PUT deskripsi +
                        // komentar ke API (trello2, item 3/4).
                        let card_ids: Vec<slint::SharedString> = cards
                            .iter()
                            .map(|c| slint::SharedString::from(c.id.as_str()))
                            .collect();
                        let dones: Vec<bool> = vec![false; cards.len()];
                        let urls: Vec<slint::SharedString> = cards
                            .iter()
                            .map(|c| {
                                slint::SharedString::from(
                                    c.short_url.clone().unwrap_or_default(),
                                )
                            })
                            .collect();
                        let descs: Vec<slint::SharedString> = eff_descs
                            .iter()
                            .map(|d| slint::SharedString::from(d.as_str()))
                            .collect();
                        // Label Trello kartu (nama label; maks 2 dipakai
                        // detail: label-1 + label-2) + jumlah lampiran
                        // (badges.attachments) — tampil di detail kartu
                        // (ref trello-sidepanel-ref.jpg, 28 Nov 2026).
                        let label1s: Vec<slint::SharedString> = cards
                            .iter()
                            .map(|c| slint::SharedString::from(trello_label_plain(&c.labels, 0)))
                            .collect();
                        let label2s: Vec<slint::SharedString> = cards
                            .iter()
                            .map(|c| slint::SharedString::from(trello_label_plain(&c.labels, 1)))
                            .collect();
                        let atts: Vec<i32> = cards
                            .iter()
                            .map(|c| {
                                c.badges
                                    .as_ref()
                                    .and_then(|b| b.attachments)
                                    .unwrap_or(0) as i32
                            })
                            .collect();
                        let drag_guard_late = drag_state.clone();
                        let _ = ui_weak.upgrade_in_event_loop(move |u| {
                            // Drag reorder sedang berjalan di list ini:
                            // jangan timpa urutan pratinjau dengan
                            // urutan API.
                            if drag_guard_late
                                .lock()
                                .map(|d| d.active && d.category == "LATE")
                                .unwrap_or(false)
                            {
                                return;
                            }
                            u.set_stat_late(count.into());
                            u.set_late_titles(slint::ModelRc::new(slint::VecModel::from(
                                titles.clone(),
                            )));
                            u.set_late_subs(slint::ModelRc::new(slint::VecModel::from(
                                subs.clone(),
                            )));
                            u.set_late_due(slint::ModelRc::new(slint::VecModel::from(
                                dues.clone(),
                            )));
                            u.set_late_ids(slint::ModelRc::new(slint::VecModel::from(ids)));
                            u.set_late_card_ids(slint::ModelRc::new(slint::VecModel::from(card_ids)));
                            u.set_late_urls(slint::ModelRc::new(slint::VecModel::from(urls)));
                            u.set_late_done(slint::ModelRc::new(slint::VecModel::from(dones)));
                            u.set_late_desc(slint::ModelRc::new(slint::VecModel::from(descs.clone())));
                            u.set_late_label1(slint::ModelRc::new(slint::VecModel::from(label1s.clone())));
                            u.set_late_label2(slint::ModelRc::new(slint::VecModel::from(label2s.clone())));
                            u.set_late_atts(slint::ModelRc::new(slint::VecModel::from(atts.clone())));
                            if u.get_list_category().as_str() == "LATE"
                                || u.get_trello_window_cat().as_str() == "LATE"
                            {
                                u.set_list_titles(slint::ModelRc::new(slint::VecModel::from(
                                    titles,
                                )));
                                u.set_list_subs(slint::ModelRc::new(slint::VecModel::from(subs)));
                                u.set_list_due(slint::ModelRc::new(slint::VecModel::from(dues)));
                            }
                        });
                    }
                    trello_state.finish(2);
                }
            }
            // Sync otomatis / startup (show_toast=false) diam-diam:
            // jangan sentuh `trello-refreshing` (timer .slint 600ms
            // adalah watchdog flag ini) dan jangan toast. Hanya
            // refresh manual yang menutup flag + toast.
            if show_toast {
                let _ = ui_weak.upgrade_in_event_loop(move |u| {
                    u.set_trello_refreshing(false);
                    if let Some(err) = first_err {
                        u.set_toast(slint::SharedString::from(format!(
                            "Gagal memuat Trello — {}",
                            err
                        )));
                    } else if synced > 0 {
                        u.set_toast(slint::SharedString::from(format!(
                            "Trello di-refresh — {} card dimuat",
                            synced
                        )));
                    } else if k.is_empty() || t.is_empty() {
                        u.set_toast(slint::SharedString::from(
                            "Isi API Key & Token Trello di Settings > Account",
                        ));
                    } else {
                        u.set_toast(slint::SharedString::from("Trello di-refresh"));
                    }
                });
            } else if let Some(err) = first_err {
                // Startup / auto-refresh gagal: jangan toast (spam
                // tiap 60 detik), tapi JANGAN diam — tulis ke status
                // Trello + log, supaya "0 card" karena fetch gagal
                // tidak terlihat seperti "tidak ada kartu" (28 Nov
                // 2026: dashboard PC 0/0/0 tanpa pesan apa pun).
                eprintln!("[trello] sync gagal: {}", err);
                let _ = ui_weak.upgrade_in_event_loop(move |u| {
                    u.set_app_trello_status(slint::SharedString::from(format!(
                        "Gagal memuat Trello — {}",
                        err
                    )));
                });
            } else {
                eprintln!("[trello] sync selesai: {} card", synced);
            }
        });
    }

    // Status sinkronisasi Trello per list (dipakai startup / refresh
    // manual / timer auto-refresh — lihat `TrelloSyncState`).
    let trello_sync_state = std::sync::Arc::new(trello_api::TrelloSyncState::new());

    // Urutan + pos kartu per list + state drag reorder (batch13).
    let trello_card_store: TrelloCardStore = std::sync::Arc::new(std::sync::Mutex::new([
        Vec::new(),
        Vec::new(),
        Vec::new(),
    ]));
    let trello_drag_state: TrelloDragShared = std::sync::Arc::new(std::sync::Mutex::new(
        TrelloDragState {
            active: false,
            category: String::new(),
            snapshot: Vec::new(),
            dragged_id: String::new(),
        },
    ));

    // Tarik data live bila kredensial & list sudah ada di database
    if !init_trello_key.is_empty() && !init_trello_tok.is_empty() {
        spawn_trello_sync(
            ui.as_weak(),
            init_trello_key.clone(),
            init_trello_tok.clone(),
            init_trello_base_url.clone(),
            init_edit_list.clone(),
            init_rev_list.clone(),
            init_late_list.clone(),
            false,
            bar_store.clone(),
            trello_sync_state.clone(),
            edited_descs.clone(),
            trello_card_store.clone(),
            trello_drag_state.clone(),
        );
    }

    // ---- Appearance, Window Controls, Trello & Path Callbacks ----
    {
        let ui_weak = ui.as_weak();
        let db_clone = db.clone();
        let bar_cell_sync = bar_win_cell.clone();
        let radial_cell_sync = radial_win_cell.clone();
        let task_cell_sync = task_win.clone();
        let sheet_cell_sync = sheet_win_cell.clone();
        let toolbox_cell_sync = toolbox_win_cell.clone();
        let card_cell_sync = card_win_cell.clone();
        let comment_cell_sync = comment_win_cell.clone();
        let batch_cell_sync = batch_win_cell.clone();
        let doc_cell_sync = doc_win_cell.clone();
        let popup_list_sync = popup_list_cell.clone();
        let flyout_sync = flyout_win_cell.clone();
        ui.on_apply_appearance(move || {
            if let Some(ui) = ui_weak.upgrade() {
                match theme::apply_appearance(&ui) {
                    Ok(()) => {
                        if let Some(ref db_mutex) = db_clone {
                            if let Ok(mut db_guard) = db_mutex.lock() {
                                theme::save_theme_to_db(&ui, &mut db_guard);
                            }
                        }
                        sync_bar_theme(&ui, &bar_cell_sync);
                        sync_radial_theme(&ui, &radial_cell_sync);
                        sync_popup_theme(&ui, &popup_list_sync, &flyout_sync);
                        sync_task_theme(&ui, &task_cell_sync);
                        sync_chrome_to_windows(
                            &ui,
                            &sheet_cell_sync,
                            &toolbox_cell_sync,
                            &card_cell_sync,
                            &comment_cell_sync,
                            &batch_cell_sync,
                            &doc_cell_sync,
                        );
                    }
                    Err(msg) => {
                        ui.set_toast(slint::SharedString::from(msg));
                    }
                }
            }
        });
    }
    {
        let ui_weak = ui.as_weak();
        let db_clone = db.clone();
        let bar_cell_sync = bar_win_cell.clone();
        let radial_cell_sync = radial_win_cell.clone();
        let task_cell_sync = task_win.clone();
        let sheet_cell_sync = sheet_win_cell.clone();
        let toolbox_cell_sync = toolbox_win_cell.clone();
        let card_cell_sync = card_win_cell.clone();
        let comment_cell_sync = comment_win_cell.clone();
        let batch_cell_sync = batch_win_cell.clone();
        let doc_cell_sync = doc_win_cell.clone();
        let popup_list_sync = popup_list_cell.clone();
        let flyout_sync = flyout_win_cell.clone();
        ui.on_reset_appearance(move || {
            if let Some(ui) = ui_weak.upgrade() {
                ui.set_app_color_mode(slint::SharedString::from("dark"));
                ui.set_app_theme_preset(slint::SharedString::from("bmachine-dark"));
                ui.set_app_accent_hex(slint::SharedString::from("#3B82F6"));
                ui.set_app_accent_hex_good(slint::SharedString::from("#3B82F6"));
                ui.set_app_bg_hex(slint::SharedString::from("#121212"));
                ui.set_app_bg_hex_good(slint::SharedString::from("#121212"));
                ui.set_app_fg_hex(slint::SharedString::from("#FFFFFF"));
                ui.set_app_fg_hex_good(slint::SharedString::from("#FFFFFF"));
                // Warna widget + kepadatan ikut kembali ke default
                // (reset yang tidak lengkap = tema setengah jalan).
                ui.set_app_widget_editing_hex(slint::SharedString::from("#3B82F6"));
                ui.set_app_widget_editing_hex_good(slint::SharedString::from("#3B82F6"));
                ui.set_app_widget_revision_hex(slint::SharedString::from("#F97316"));
                ui.set_app_widget_revision_hex_good(slint::SharedString::from("#F97316"));
                ui.set_app_widget_late_hex(slint::SharedString::from("#EF4444"));
                ui.set_app_widget_late_hex_good(slint::SharedString::from("#EF4444"));
                ui.set_app_widget_points_hex(slint::SharedString::from("#2DD4BF"));
                ui.set_app_widget_points_hex_good(slint::SharedString::from("#2DD4BF"));
                ui.set_app_ui_density(slint::SharedString::from("normal"));
                ui.set_app_font_choice(slint::SharedString::from("Inter"));
                ui.set_widget_bg(slint::SharedString::from("doodle"));
                ui.set_widget_style(slint::SharedString::from("solid"));
                // Gaya komponen ikut kembali ke default — via
                // properti `*-user` (29 Nov 2026, Sakuga
                // menyeluruh); efektif diturunkan apply_appearance
                // di bawah, jadi reset tidak ditimpa nilai lama.
                ui.set_app_corner_style_user(slint::SharedString::from("default"));
                ui.set_app_nav_style_user(slint::SharedString::from("capsule"));
                ui.set_app_chrome(slint::SharedString::from("custom"));
                ui.set_app_chrome_button_style_user(slint::SharedString::from("icons"));
                ui.set_app_chrome_button_position(slint::SharedString::from("right"));
                ui.set_app_toggle_style_user(slint::SharedString::from("classic"));
                ui.set_app_flyout_style_user(slint::SharedString::from("standard"));
                ui.set_app_radial_style_user(slint::SharedString::from("glass"));
                ui.set_app_notch_pill_color_user(slint::Color::from_rgb_u8(0, 0, 0));
                ui.set_app_notch_pill_hex(slint::SharedString::from("#000000"));
                ui.set_app_notch_pill_hex_good(slint::SharedString::from("#000000"));
                ui.set_app_notch_glow_color_user(slint::Color::from_rgb_u8(0x33, 0x88, 0xff));
                let _ = theme::apply_appearance(&ui);
                sync_bar_theme(&ui, &bar_cell_sync);
                sync_radial_theme(&ui, &radial_cell_sync);
                sync_popup_theme(&ui, &popup_list_sync, &flyout_sync);
                sync_task_theme(&ui, &task_cell_sync);
                sync_chrome_to_windows(
                    &ui,
                    &sheet_cell_sync,
                    &toolbox_cell_sync,
                    &card_cell_sync,
                    &comment_cell_sync,
                    &batch_cell_sync,
                    &doc_cell_sync,
                );
                if let Some(ref db_mutex) = db_clone {
                    if let Ok(mut db_guard) = db_mutex.lock() {
                        theme::save_theme_to_db(&ui, &mut db_guard);
                    }
                }
                ui.set_toast(slint::SharedString::from(
                    "Tema dikembalikan ke BMachine Dark default",
                ));
            }
        });
    }
    // ---- Sistem tema: preset bawaan + tema user (Omarchy-style) ----
    {
        let ui_weak = ui.as_weak();
        let db_clone = db.clone();
        let bar_cell_sync = bar_win_cell.clone();
        let radial_cell_sync = radial_win_cell.clone();
        let task_cell_sync = task_win.clone();
        let sheet_cell_sync = sheet_win_cell.clone();
        let toolbox_cell_sync = toolbox_win_cell.clone();
        let card_cell_sync = card_win_cell.clone();
        let comment_cell_sync = comment_win_cell.clone();
        let batch_cell_sync = batch_win_cell.clone();
        let doc_cell_sync = doc_win_cell.clone();
        let popup_list_sync = popup_list_cell.clone();
        let flyout_sync = flyout_win_cell.clone();
        ui.on_apply_theme_preset(move |id| {
            if let Some(ui) = ui_weak.upgrade() {
                // Sakuga terkunci (29 Nov 2026): tanpa lisensi,
                // preset Sakuga (dark/light) tidak bisa dipilih —
                // arahkan ke aktivasi, jangan terapkan.
                if theme::is_sakuga_preset(id.as_str()) && !ui.get_app_sakuga_licensed() {
                    ui.set_toast(slint::SharedString::from(
                        "Sakuga adalah tema Premium — aktifkan dengan kode lisensi di bawah",
                    ));
                    return;
                }
                match theme::apply_preset(&ui, id.as_str()) {
                    Ok(()) => {
                        if let Some(ref db_mutex) = db_clone {
                            if let Ok(mut db_guard) = db_mutex.lock() {
                                theme::save_theme_to_db(&ui, &mut db_guard);
                            }
                        }
                        sync_bar_theme(&ui, &bar_cell_sync);
                        sync_radial_theme(&ui, &radial_cell_sync);
                        sync_popup_theme(&ui, &popup_list_sync, &flyout_sync);
                        sync_task_theme(&ui, &task_cell_sync);
                        // Tema + chrome ke window sekunder yang sedang
                        // terbuka (push_chrome_to_* kini ikut dorong
                        // token tema — celah tema #13; dulu preset
                        // hanya sampai ke bar/radial/task).
                        sync_chrome_to_windows(
                            &ui,
                            &sheet_cell_sync,
                            &toolbox_cell_sync,
                            &card_cell_sync,
                            &comment_cell_sync,
                            &batch_cell_sync,
                            &doc_cell_sync,
                        );
                        // Sakuga (§22.1): ganti ke preset Sakuga =
                        // burst "SAKUGA!" di tengah window.
                        if theme::is_sakuga_preset(id.as_str()) {
                            theme::trigger_sakuga_burst(&ui, "SAKUGA!", 0.5, 0.42);
                        }
                        let name = theme::palette_for(id.as_str())
                            .map(|p| p.name)
                            .unwrap_or_else(|| id.to_string());
                        ui.set_toast(slint::SharedString::from(format!(
                            "Tema {} diterapkan",
                            name
                        )));
                    }
                    Err(msg) => {
                        ui.set_toast(slint::SharedString::from(msg));
                    }
                }
            }
        });
    }
    // Aktivasi lisensi Sakuga (29 Nov 2026): validasi kode
    // (pembeli machine-bound / admin) → simpan ke DB + buka
    // kunci. Kode dikosongkan dari field setelah BERHASIL
    // (jangan tertinggal tampil di layar); bila gagal, kode
    // dibiarkan supaya user bisa koreksi typo.
    {
        let ui_weak = ui.as_weak();
        let db_clone = db.clone();
        ui.on_license_activate(move |code| {
            let Some(ui) = ui_weak.upgrade() else {
                return;
            };
            let machine_raw = ui.get_app_machine_id().to_string();
            match license::validate_license(code.as_str(), machine_raw.as_str()) {
                Ok(kind) => {
                    if let Some(ref db_mutex) = db_clone {
                        if let Ok(mut guard) = db_mutex.lock() {
                            license::store_license(&mut guard, code.as_str(), kind);
                        }
                    }
                    ui.set_app_sakuga_licensed(true);
                    ui.set_app_license_code(slint::SharedString::from(""));
                    ui.set_toast(slint::SharedString::from(
                        "Sakuga aktif — tema Dark + Light sudah terbuka",
                    ));
                }
                Err(e) => {
                    ui.set_toast(slint::SharedString::from(e.message()));
                }
            }
        });
    }
    // Salin ID komputer (29 Nov 2026): pembeli kirim ID ini ke
    // abeng untuk dibuatkan kode lisensi.
    {
        let ui_weak = ui.as_weak();
        ui.on_copy_machine_id(move || {
            let Some(ui) = ui_weak.upgrade() else {
                return;
            };
            let id = ui.get_app_machine_id().to_string();
            if id.trim().is_empty() {
                ui.set_toast(slint::SharedString::from(
                    "ID komputer tidak bisa dibaca",
                ));
                return;
            }
            match platform::copy_to_clipboard(&id) {
                Ok(()) => {
                    ui.set_toast(slint::SharedString::from("ID komputer disalin"));
                }
                Err(msg) => {
                    ui.set_toast(slint::SharedString::from(msg));
                }
            }
        });
    }
    {
        let ui_weak = ui.as_weak();
        let db_clone = db.clone();
        ui.on_save_user_theme(move |name| {
            if let Some(ui) = ui_weak.upgrade() {
                match theme::snapshot_current_as_user_theme(&ui, name.as_str()) {
                    Ok(theme) => {
                        let saved_name = theme.name.clone();
                        let saved_id = theme.id.clone();
                        if let Some(ref db_mutex) = db_clone {
                            if let Ok(mut db_guard) = db_mutex.lock() {
                                let mut themes = theme::load_user_themes(&db_guard);
                                if let Some(existing) =
                                    themes.iter_mut().find(|t| t.id == theme.id)
                                {
                                    *existing = theme;
                                } else {
                                    themes.push(theme);
                                }
                                theme::save_user_themes(&mut db_guard, &themes);
                                theme::refresh_user_themes(&ui, &themes);
                            }
                        }
                        // Tema yang baru disimpan langsung jadi aktif.
                        ui.set_app_theme_preset(slint::SharedString::from(saved_id));
                        ui.set_new_user_theme_name(slint::SharedString::from(""));
                        if let Some(ref db_mutex) = db_clone {
                            if let Ok(mut db_guard) = db_mutex.lock() {
                                theme::save_theme_to_db(&ui, &mut db_guard);
                            }
                        }
                        ui.set_toast(slint::SharedString::from(format!(
                            "Tema '{}' disimpan",
                            saved_name
                        )));
                    }
                    Err(msg) => {
                        ui.set_toast(slint::SharedString::from(msg));
                    }
                }
            }
        });
    }
    {
        let ui_weak = ui.as_weak();
        let db_clone = db.clone();
        let bar_cell_sync = bar_win_cell.clone();
        let radial_cell_sync = radial_win_cell.clone();
        let task_cell_sync = task_win.clone();
        let sheet_cell_sync = sheet_win_cell.clone();
        let toolbox_cell_sync = toolbox_win_cell.clone();
        let card_cell_sync = card_win_cell.clone();
        let comment_cell_sync = comment_win_cell.clone();
        let batch_cell_sync = batch_win_cell.clone();
        let doc_cell_sync = doc_win_cell.clone();
        let popup_list_sync = popup_list_cell.clone();
        let flyout_sync = flyout_win_cell.clone();
        ui.on_apply_user_theme(move |id| {
            if let Some(ui) = ui_weak.upgrade() {
                let found: Option<theme::ThemePalette> = (|| {
                    let db_mutex = db_clone.as_ref()?;
                    let db_guard = db_mutex.lock().ok()?;
                    theme::load_user_themes(&db_guard)
                        .into_iter()
                        .find(|t| t.id == id.as_str())
                })();
                match found {
                    Some(theme) => {
                        let name = theme.name.clone();
                        match theme::apply_user_theme(&ui, &theme) {
                            Ok(()) => {
                                if let Some(ref db_mutex) = db_clone {
                                    if let Ok(mut db_guard) = db_mutex.lock() {
                                        theme::save_theme_to_db(&ui, &mut db_guard);
                                    }
                                }
                                sync_bar_theme(&ui, &bar_cell_sync);
                                sync_radial_theme(&ui, &radial_cell_sync);
                                sync_popup_theme(&ui, &popup_list_sync, &flyout_sync);
                                sync_task_theme(&ui, &task_cell_sync);
                                // Sama seperti preset: tema ke window
                                // sekunder yang sedang terbuka (celah #13).
                                sync_chrome_to_windows(
                                    &ui,
                                    &sheet_cell_sync,
                                    &toolbox_cell_sync,
                                    &card_cell_sync,
                                    &comment_cell_sync,
                                    &batch_cell_sync,
                                    &doc_cell_sync,
                                );
                                ui.set_toast(slint::SharedString::from(format!(
                                    "Tema {} diterapkan",
                                    name
                                )));
                            }
                            Err(msg) => {
                                ui.set_toast(slint::SharedString::from(msg));
                            }
                        }
                    }
                    None => {
                        ui.set_toast(slint::SharedString::from("Tema tidak ditemukan"));
                    }
                }
            }
        });
    }
    {
        let ui_weak = ui.as_weak();
        let db_clone = db.clone();
        ui.on_delete_user_theme(move |id| {
            if let Some(ui) = ui_weak.upgrade() {
                if let Some(ref db_mutex) = db_clone {
                    if let Ok(mut db_guard) = db_mutex.lock() {
                        let mut themes = theme::load_user_themes(&db_guard);
                        let before = themes.len();
                        themes.retain(|t| t.id != id.as_str());
                        if themes.len() != before {
                            theme::save_user_themes(&mut db_guard, &themes);
                            theme::refresh_user_themes(&ui, &themes);
                            // Bila tema yang dihapus sedang aktif →
                            // kembali ke Custom (warna saat ini tetap).
                            if ui.get_app_theme_preset().as_str() == id.as_str() {
                                ui.set_app_theme_preset(slint::SharedString::from(
                                    "custom",
                                ));
                                theme::save_theme_to_db(&ui, &mut db_guard);
                            }
                            ui.set_toast(slint::SharedString::from("Tema dihapus"));
                        }
                    }
                }
            }
        });
    }
    {
        let ui_weak = ui.as_weak();
        let db_clone = db.clone();
        ui.on_save_general_settings(move || {
            if let Some(ui) = ui_weak.upgrade() {
                if let Some(ref db_mutex) = db_clone {
                    if let Ok(mut db_guard) = db_mutex.lock() {
                        let _ =
                            db_guard.set("User.Name", ui.get_app_user_name().as_str(), "String");
                        let initial = ui
                            .get_app_user_name()
                            .chars()
                            .next()
                            .map(|c| c.to_uppercase().collect::<String>())
                            .filter(|s| !s.is_empty())
                            .unwrap_or_else(|| "U".to_string());
                        ui.set_app_user_initial(slint::SharedString::from(initial));
                        let _ = db_guard.set(
                            "Settings.StartupAnim",
                            if ui.get_app_anim_startup() {
                                "true"
                            } else {
                                "false"
                            },
                            "Bool",
                        );
                        let _ = db_guard.set(
                            "Settings.StatSpeed",
                            ui.get_app_anim_speed().as_str(),
                            "String",
                        );
                        let _ = db_guard.set(
                            "Settings.Language",
                            ui.get_app_lang().as_str(),
                            "String",
                        );
                        let _ = db_guard.set(
                            "Settings.Batch.Filter",
                            ui.get_batch_file_filter().as_str(),
                            "String",
                        );
                        // Jenis file yang dihitung (kombinasi, sub-text
                        // "2 jpg, 5 png") — juga disimpan di sini
                        // supaya tombol Simpan General ikut
                        // mempertahankannya (disimpan langsung saat
                        // toggle diubah; ini hanya pengaman).
                        let _ = db_guard.set(
                            "Settings.Batch.CountExts",
                            &batch::count_exts_string(&batch_count_exts_from_ui(&ui)),
                            "String",
                        );
                        // Interval auto-refresh Trello: simpan hasil
                        // clamp (min 30, default 60) + tulis balik ke
                        // properti supaya field menampilkan nilai yang
                        // dipakai timer (bukan ketikan mentah).
                        let interval_secs =
                            trello_api::parse_refresh_interval_seconds(
                                &ui.get_app_trello_interval(),
                            );
                        let _ = db_guard.set(
                            "Trello.RefreshInterval",
                            &interval_secs.to_string(),
                            "Int",
                        );
                        ui.set_app_trello_interval(slint::SharedString::from(
                            interval_secs.to_string(),
                        ));
                    }
                }
                ui.set_toast(slint::SharedString::from("Pengaturan General disimpan"));
            }
        });
    }
    // Gambar profil kustom (abeng, 29 Nov 2026): "Ganti Gambar" di
    // Settings → Profile. File dipilih lewat picker OS, divalidasi
    // (harus JPG/PNG yang bisa di-decode), DISALIN ke folder data
    // aplikasi (satu folder dengan BMachine.db), path salinan
    // disimpan di DB `User.Avatar` = `custom:<path>` (konvensi C#).
    // Berlaku langsung — tidak menunggu tombol SIMPAN.
    {
        let ui_weak = ui.as_weak();
        let db_clone = db.clone();
        ui.on_change_avatar(move || {
            let Some(ui) = ui_weak.upgrade() else {
                return;
            };
            match platform::pick_file(
                "Pilih gambar profil",
                "Gambar (*.jpg;*.jpeg;*.png)|*.jpg;*.jpeg;*.png",
            ) {
                platform::PickResult::Cancelled => {}
                platform::PickResult::Unavailable(msg) => {
                    ui.set_toast(slint::SharedString::from(msg));
                }
                platform::PickResult::Picked(path) => {
                    let path = std::path::PathBuf::from(path);
                    if avatar::avatar_ext(&path).is_none() {
                        ui.set_toast(slint::SharedString::from(
                            "Pilih file gambar JPG atau PNG",
                        ));
                        return;
                    };
                    // BATAS MAKSIMAL (abeng, 29 Nov 2026, 19:52): tolak
                    // foto > 20 MB / sisi > 12000px SEBELUM decode berat.
                    if let Err(msg) = avatar::check_avatar_size_limits(&path) {
                        ui.set_toast(slint::SharedString::from(msg));
                        return;
                    }
                    // SATU decode untuk tampil + simpan (dulu decode dua
                    // kali: `load_avatar_image` lalu `save_avatar_downscaled`).
                    let Some(rgba) = avatar::load_avatar_rgba(&path) else {
                        ui.set_toast(slint::SharedString::from(
                            "File gambar tidak bisa dibaca atau rusak",
                        ));
                        return;
                    };
                    let img = avatar::rgba_to_image(&rgba);
                    let Some(ref db_mutex) = db_clone else {
                        ui.set_toast(slint::SharedString::from(
                            "Database tidak tersedia — gambar tidak disimpan",
                        ));
                        return;
                    };
                    let Ok(mut db_guard) = db_mutex.lock() else {
                        return;
                    };
                    let Some(app_dir) = db_guard.database_path.parent().map(|p| p.to_path_buf())
                    else {
                        ui.set_toast(slint::SharedString::from(
                            "Folder data tidak ditemukan — gambar tidak disimpan",
                        ));
                        return;
                    };
                    // DOWNSCALE (abeng, 29 Nov 2026, 19:08): gambar
                    // di-downscale dulu (maks 256px) lalu disimpan
                    // SELALU sebagai avatar.png di folder data — foto
                    // puluhan MB tidak ikut besar di folder data.
                    // Simpan dari RGBA hasil decode di atas (bukan
                    // baca + decode kedua seperti dulu); aman walau
                    // user memilih salinan avatar yang sudah ada
                    // (src == dest) karena RGBA sudah di memori.
                    let dest = avatar::avatar_copy_path(&app_dir, "png");
                    if let Err(msg) = avatar::save_avatar_rgba(&rgba, &dest) {
                        ui.set_toast(slint::SharedString::from(msg));
                        return;
                    }
                    // Bersihkan salinan lama berekstensi lain (bila
                    // ekstensi berubah) — dest sendiri dipertahankan.
                    avatar::remove_other_avatar_copies(&app_dir, &dest);
                    let _ = db_guard.set(
                        "User.Avatar",
                        &format!("custom:{}", dest.display()),
                        "String",
                    );
                    ui.set_app_avatar_image(img);
                    ui.set_app_avatar_set(true);
                    ui.set_toast(slint::SharedString::from("Gambar profil diganti"));
                }
            }
        });
    }
    // "Hapus Gambar": kembali ke default (ikon generik / huruf awal),
    // DB `User.Avatar` = "default", salinan avatar di folder data
    // dihapus. File asli user TIDAK pernah disentuh.
    {
        let ui_weak = ui.as_weak();
        let db_clone = db.clone();
        ui.on_remove_avatar(move || {
            let Some(ui) = ui_weak.upgrade() else {
                return;
            };
            if let Some(ref db_mutex) = db_clone {
                if let Ok(mut db_guard) = db_mutex.lock() {
                    let _ = db_guard.set("User.Avatar", "default", "String");
                    if let Some(dir) = db_guard.database_path.parent().map(|p| p.to_path_buf())
                    {
                        avatar::remove_old_avatar_copies(&dir);
                    }
                }
            }
            ui.set_app_avatar_set(false);
            ui.set_app_avatar_image(slint::Image::default());
            ui.set_toast(slint::SharedString::from("Gambar profil dihapus"));
        });
    }
    {
        let ui_weak = ui.as_weak();
        let db_clone = db.clone();
        ui.on_save_paths_settings(move || {
            if let Some(ui) = ui_weak.upgrade() {
                if let Some(ref db_mutex) = db_clone {
                    if let Ok(mut db_guard) = db_mutex.lock() {
                        let _ = db_guard.set(
                            "Paths.LocalOutput",
                            ui.get_app_path_local().as_str(),
                            "String",
                        );
                        let _ = db_guard.set(
                            "Paths.OkeBase",
                            ui.get_app_path_okebase().as_str(),
                            "String",
                        );
                        let _ = db_guard.set(
                            "Paths.Photoshop",
                            ui.get_app_path_photoshop().as_str(),
                            "String",
                        );
                        let _ = db_guard.set(
                            "Paths.PasFoto",
                            ui.get_app_path_pasfoto().as_str(),
                            "String",
                        );
                        let _ = db_guard.set(
                            "Paths.Manasik",
                            ui.get_app_path_manasik().as_str(),
                            "String",
                        );
                        let _ = db_guard.set(
                            "Paths.Wisuda",
                            ui.get_app_path_wisuda().as_str(),
                            "String",
                        );
                        let _ = db_guard.set(
                            "Paths.Profesi",
                            ui.get_app_path_profesi().as_str(),
                            "String",
                        );
                    }
                }
                ui.set_toast(slint::SharedString::from(
                    "Path folder disimpan ke database",
                ));
            }
        });
    }
    {
        // Pembaruan (29 Nov 2026): folder LAN + auto-check.
        let ui_weak = ui.as_weak();
        let db_clone = db.clone();
        ui.on_save_update_settings(move || {
            if let Some(ui) = ui_weak.upgrade() {
                if let Some(ref db_mutex) = db_clone {
                    if let Ok(mut db_guard) = db_mutex.lock() {
                        let _ = db_guard.set(
                            "Update.Folder",
                            ui.get_app_update_folder().as_str(),
                            "String",
                        );
                        let _ = db_guard.set(
                            "Update.AutoCheck",
                            if ui.get_app_update_auto_check() {
                                "true"
                            } else {
                                "false"
                            },
                            "String",
                        );
                    }
                }
                ui.set_toast(slint::SharedString::from(
                    "Pengaturan pembaruan disimpan ke database",
                ));
            }
        });
    }
    {
        let ui_weak = ui.as_weak();
        let db_c = db.clone();
        let ex_state = explorer_state.clone();
        ui.on_save_explorer_settings(move || {
            let Some(ui) = ui_weak.upgrade() else { return; };
            let path = ui.get_ex_set_path().to_string();
            let view = ui.get_ex_set_view().to_string();
            let sort = ui.get_ex_set_sort().to_string();
            let group = ui.get_ex_set_group().to_string();
            let hidden = ui.get_ex_set_hidden();
            let show_ext = ui.get_ex_set_ext();
            let zoom = ui.get_ex_set_zoom();
            let showbar = ui.get_ex_set_showbar();
            let font = ui.get_ex_set_font().to_string();
            ex_db_set(&db_c, "Configs.Explorer.DefaultPath", &path);
            // Details->Vertical, List->Horizontal, Thumbnails->Thumbnail,
            // Tiles->Tiles, Split->Split (C# ViewMode vs tampilan Settings).
            let layout = match view.as_str() {
                "List" => "Horizontal",
                "Thumbnails" => "Thumbnail",
                "Tiles" => "Tiles",
                "Split" => "Split",
                _ => "Vertical",
            };
            ex_db_set(&db_c, "Configs.Explorer.ViewMode", layout);
            ex_db_set(&db_c, "Configs.Explorer.SortBy", &sort);
            ex_db_set(&db_c, "Configs.Explorer.GroupBy", &group);
            ex_db_set(
                &db_c,
                "Configs.Explorer.ShowHiddenFiles",
                if hidden { "true" } else { "false" },
            );
            ex_db_set(
                &db_c,
                "Configs.Explorer.ShowFileExtensions",
                if show_ext { "true" } else { "false" },
            );
            ex_db_set(&db_c, "Configs.Explorer.ContentZoom", &zoom.to_string());
            ex_db_set(
                &db_c,
                "Configs.Explorer.ShowPathBar",
                if showbar { "true" } else { "false" },
            );
            ex_db_set(
                &db_c,
                "Configs.Explorer.FontFamily",
                if font.is_empty() { "Inter" } else { font.as_str() },
            );
            // Berlaku langsung tanpa restart: hidden files + root baru +
            // path bar + font. Reload SELALU (dulu hanya bila overlay ==
            // "EXPLORER" — dari EXPLORER-SETTINGS tidak pernah reload,
            // jadi sort/group/layout baru tidak terlihat saat kembali).
            ui.set_ex_show_pathbar(showbar);
            ui.set_ex_font(slint::SharedString::from(
                if font.is_empty() { "Inter" } else { font.as_str() },
            ));
            {
                let mut st = ex_state.lock().unwrap();
                st.show_hidden = hidden;
                if !path.is_empty() {
                    st.root_path = PathBuf::from(&path);
                }
                ex_reload_cur(&ui, &mut st, &db_c);
            }
            ui.set_toast(slint::SharedString::from("Pengaturan Explorer disimpan"));
        });
    }
    {
        let ui_weak = ui.as_weak();
        let db_clone = db.clone();
        ui.on_browse_path(move |target| {
            let ui_w = ui_weak.clone();
            let db_c = db_clone.clone();
            let kind = target.to_string();
            std::thread::spawn(move || {
                let picked = match kind.as_str() {
                    "creds" => platform::pick_file(
                        "Pilih credentials.json",
                        "JSON Files (*.json)|*.json|All Files (*.*)|*.*",
                    ),
                    "photoshop" => platform::pick_file(
                        "Pilih Photoshop.exe",
                        "Executable (*.exe)|*.exe|All Files (*.*)|*.*",
                    ),
                    _ => platform::pick_folder("Pilih Folder"),
                };
                // Picked -> isi field + simpan DB; Cancelled -> diam;
                // Unavailable -> toast jujur (29 Nov 2026: gagal dialog
                // JANGAN PERNAH diam-diam lagi — sebelumnya BROWSE
                // Settings mati total tanpa toast di PC Windows).
                match picked {
                    platform::PickResult::Picked(path) => {
                        let _ = ui_w.upgrade_in_event_loop(move |ui| {
                            let p = slint::SharedString::from(&path);
                            match kind.as_str() {
                                "creds" => ui.set_google_creds_path(p.clone()),
                                "local" => ui.set_app_path_local(p.clone()),
                                "okebase" => ui.set_app_path_okebase(p.clone()),
                                "photoshop" => ui.set_app_path_photoshop(p.clone()),
                                "pasfoto" => ui.set_app_path_pasfoto(p.clone()),
                                "manasik" => ui.set_app_path_manasik(p.clone()),
                                "wisuda" => ui.set_app_path_wisuda(p.clone()),
                                "profesi" => ui.set_app_path_profesi(p.clone()),
                                "explorer" => ui.set_ex_set_path(p.clone()),
                                _ => {}
                            }
                            if let Some(ref db_mutex) = db_c {
                                if let Ok(mut g) = db_mutex.lock() {
                                    let key = match kind.as_str() {
                                        "creds" => Some("Google.CredsPath"),
                                        "local" => Some("Paths.LocalOutput"),
                                        "okebase" => Some("Paths.OkeBase"),
                                        "photoshop" => Some("Paths.Photoshop"),
                                        "pasfoto" => Some("Paths.PasFoto"),
                                        "manasik" => Some("Paths.Manasik"),
                                        "wisuda" => Some("Paths.Wisuda"),
                                        "profesi" => Some("Paths.Profesi"),
                                        "explorer" => Some("Configs.Explorer.DefaultPath"),
                                        _ => None,
                                    };
                                    if let Some(k) = key {
                                        let _ = g.set(k, &path, "String");
                                    }
                                }
                            }
                            ui.set_toast(slint::SharedString::from(format!("Dipilih: {}", path)));
                        });
                    }
                    platform::PickResult::Cancelled => {}
                    platform::PickResult::Unavailable(e) => {
                        let what = if kind == "creds" || kind == "photoshop" {
                            "file"
                        } else {
                            "folder"
                        };
                        let _ = ui_w.upgrade_in_event_loop(move |ui| {
                            ui.set_toast(slint::SharedString::from(format!(
                                "Pemilih {} tidak tersedia: {}",
                                what, e
                            )));
                        });
                    }
                }
            });
        });
    }
    // Fix PS Warning — tombol petir di baris "Photoshop Path" (Settings → PATHS),
    // port C# `PathSettingsViewModel.FixPhotoshopWarning` (abeng 29 Nov 18:58).
    // File PSUserConfig.txt kecil — jalan sinkron di UI thread, tanpa thread.
    {
        let ui_weak = ui.as_weak();
        ui.on_fix_ps_warning(move || {
            let msg = crate::photoshop::fix_ps_warning();
            if let Some(ui) = ui_weak.upgrade() {
                ui.set_toast(slint::SharedString::from(msg));
            }
        });
    }
    {
        let ui_weak = ui.as_weak();
        let db_clone = db.clone();
        let bar_store_test = bar_store.clone();
        let trello_state_test = trello_sync_state.clone();
        let card_store_test = trello_card_store.clone();
        let drag_state_test = trello_drag_state.clone();
    // ================= BATCH callbacks (Stage 2 + stub tahap 3/4/5) =================
    {
        // -- Tambah folder: dialog folder (thread, blocking) --
        // (29 Nov 2026, abeng — popup Kelola dihapus, manajemen
        // direktori lewat "Pilih Folder"): bila folder yang dipilih
        // berisi folder bulan (tampak seperti root Reguler),
        // daftarkan JUGA sebagai direktori Reguler + pindai, supaya
        // sekolah di dalamnya muncul di Daftar. Folder sekolah biasa
        // (DOC/MENTAHAN/PILIHAN, tanpa folder bulan) tidak
        // didaftarkan — hanya jadi SOURCE seperti sebelumnya.
        let ui_weak = ui.as_weak();
        let batch_c = batch_win_cell.clone();
        let st = batch_state.clone();
        let db_c = db.clone();
        let scan_c = reguler_scan_state.clone();
        let rxh = reguler_scan_rx.clone();
        let handle_c = batch_run_handle.clone();
        ui.on_batch_pick_folder(move || {
            let ui_w = ui_weak.clone();
            let st_c = st.clone();
            let db_cc = db_c.clone();
            let scan_cc = scan_c.clone();
            let rxh_c = rxh.clone();
            let handle_cc = handle_c.clone();
            // Weak (Send) — Rc di BatchWinCell tidak boleh masuk thread.
            let batch_w = batch_c.borrow().as_ref().map(|w| w.as_weak());
            std::thread::spawn(move || {
                match platform::pick_folder("Pilih Folder Sumber") {
                    platform::PickResult::Picked(path) => {
                        let p = std::path::PathBuf::from(&path);
                        let (msg, registered) = {
                            let mut s = st_c.lock().unwrap();
                            if !p.is_dir() {
                                (format!("Bukan folder: {}", path), false)
                            } else {
                                let mut registered = false;
                                if !batch::reguler_month_fingerprints(&p).is_empty()
                                    && !s.reguler_dirs.iter().any(|d| {
                                        d.path.to_ascii_lowercase()
                                            == path.to_ascii_lowercase()
                                    })
                                {
                                    s.reguler_dirs.push(batch::RegulerDir::new(&path));
                                    persist_reguler_dirs(&db_cc, &s.reguler_dirs);
                                    registered = true;
                                }
                                s.add_folder(&p);
                                let out = s
                                    .roots
                                    .first()
                                    .map(|r| r.output_path.display().to_string())
                                    .unwrap_or_default();
                                let mut m = format!(
                                    "SOURCE: {}  →  Output: {}",
                                    p.file_name()
                                        .map(|n| n.to_string_lossy().into_owned())
                                        .unwrap_or(path.clone()),
                                    out
                                );
                                if registered {
                                    m = format!("Folder Reguler ditambah: {} — {}", path, m);
                                }
                                (m, registered)
                            }
                        };
                        if registered {
                            {
                                let mut sc = scan_cc.lock().unwrap();
                                sc.dir = path.clone();
                                sc.all.clear();
                                sc.scanning = true;
                            }
                            spawn_reguler_scan(&path, &rxh_c, master_lib_dirs(&db_cc));
                        }
                        // Working set ikut berubah (add_folder mencatat
                        // sumber baru) — klon SEBELUM st_c dipindah ke
                        // closure event-loop di bawah.
                        let ws = st_c.lock().unwrap().working_set.clone();
                        let scan_ccc = scan_cc.clone();
                        let _ = ui_w.upgrade_in_event_loop(move |ui| {
                            {
                                let s = st_c.lock().unwrap();
                                push_batch_to_ui_inner(&ui, &s);
                                let sc = scan_ccc.lock().unwrap();
                                push_reguler_to_ui_inner(
                                    &ui,
                                    &s,
                                    &sc,
                                    handle_cc.is_running(),
                                );
                                if let Some(w) =
                                    batch_w.as_ref().and_then(|w| w.upgrade())
                                {
                                    sync_batch_window(&w, &ui);
                                }
                            }
                            ui.set_toast(slint::SharedString::from(msg));
                        });
                        persist_working_set(&db_cc, &ws);
                    }
                    platform::PickResult::Cancelled => {}
                    platform::PickResult::Unavailable(e) => {
                        let _ = ui_w.upgrade_in_event_loop(move |ui| {
                            ui.set_toast(slint::SharedString::from(format!(
                                "Pemilih folder tidak tersedia: {}",
                                e
                            )));
                        });
                    }
                }
            });
        });
    }
    {
        // -- Dari Explorer: kirim folder ke BATCH (satu argumen = full path) --
        let ui_weak = ui.as_weak();
        let batch_c = batch_win_cell.clone();
        let st = batch_state.clone();
        let db_c = db.clone();
        ui.on_batch_add_folder(move |path| {
            let p = std::path::PathBuf::from(path.to_string());
            let fname = ui_weak
                .upgrade()
                .map(|u| forja_name(&u))
                .unwrap_or("Forja");
            let msg = {
                let mut s = st.lock().unwrap();
                if !p.is_dir() {
                    format!("Folder tidak ditemukan: {}", p.display())
                } else {
                    s.add_folder(&p);
                    format!(
                        "Dikirim ke {}: {}",
                        fname,
                        p.file_name()
                            .map(|n| n.to_string_lossy().into_owned())
                            .unwrap_or_else(|| p.display().to_string())
                    )
                }
            };
            // Working set ikut berubah — simpan.
            let ws = st.lock().unwrap().working_set.clone();
            persist_working_set(&db_c, &ws);
            if let Some(ui) = ui_weak.upgrade() {
                push_batch_to_ui(&ui, &st.lock().unwrap(), &batch_c);
                ui.set_toast(slint::SharedString::from(msg));
            }
        });
    }
    {
        // -- Klik nama: seleksi + salin path (LANJUTKAN §10). --
        // Klik ganda dideteksi di sini (bukan lewat Slint
        // `double-clicked` — lihat batch_handle_double_click).
        let ui_weak = ui.as_weak();
        let batch_c = batch_win_cell.clone();
        let st = batch_state.clone();
        let pl = proc_log.clone();
        ui.on_batch_row_clicked(move |panel_s, id| {
            let panel = if panel_s == "OUTPUT" {
                batch::BatchPanel::Output
            } else {
                batch::BatchPanel::Source
            };
            let is_dbl = batch::is_double_click(
                &mut BATCH_LAST_CLICK.lock().unwrap(),
                panel_s.as_str(),
                id.as_str(),
                std::time::Instant::now(),
            );
            if is_dbl {
                batch_handle_double_click(&ui_weak, &st, &pl, panel, &id, &batch_c);
                return;
            }
            let shift = BATCH_SHIFT_HELD.load(Ordering::SeqCst);
            let ctrl = BATCH_CTRL_HELD.load(Ordering::SeqCst);
            let (toast, master_name) = {
                let mut s = st.lock().unwrap();
                let visible = match panel {
                    batch::BatchPanel::Source => s.src_rows(),
                    batch::BatchPanel::Output => s.out_rows(),
                };
                let plain = !shift && !ctrl;
                s.selection.click(panel, &visible, &id, shift, ctrl);
                let mut toast = String::new();
                let mut master = String::new();
                if plain {
                    if let Some(n) = batch::find_node(&s.roots, panel, &id) {
                        master = n.name.clone();
                        let path = n.path.to_string_lossy().into_owned();
                        match platform::copy_to_clipboard(&path) {
                            Ok(_) => toast = format!("Path disalin: {}", path),
                            Err(e) => toast = format!("Gagal menyalin path: {}", e),
                        }
                    }
                }
                (toast, master)
            };
            if let Some(ui) = ui_weak.upgrade() {
                if !master_name.is_empty() {
                    ui.set_selected_master(slint::SharedString::from(master_name));
                }
                push_batch_to_ui(&ui, &st.lock().unwrap(), &batch_c);
                if !toast.is_empty() {
                    ui.set_toast(slint::SharedString::from(toast));
                }
            }
        });
    }
    {
        // -- Klik kanan DOWN pada nama: simpan seleksi, lalu expand/collapse. --
        let ui_weak = ui.as_weak();
        let batch_c = batch_win_cell.clone();
        let st = batch_state.clone();
        ui.on_batch_row_right_down(move |panel_s, id| {
            let panel = if panel_s == "OUTPUT" {
                batch::BatchPanel::Output
            } else {
                batch::BatchPanel::Source
            };
            {
                let mut s = st.lock().unwrap();
                s.selection.save();
                if let Some(n) = batch::find_node(&s.roots, panel, &id) {
                    if n.is_dir {
                        batch::toggle_expand(&mut s.roots, panel, &id);
                    }
                }
            }
            if let Some(ui) = ui_weak.upgrade() {
                push_batch_to_ui(&ui, &st.lock().unwrap(), &batch_c);
            }
        });
    }
    {
        // -- Klik kanan UP: snapshot seleksi, siapkan target menu konteks. --
        let ui_weak = ui.as_weak();
        let batch_c = batch_win_cell.clone();
        let st = batch_state.clone();
        let ctx = batch_ctx.clone();
        ui.on_batch_row_right_up(move |panel_s, id| {
            let panel = if panel_s == "OUTPUT" {
                batch::BatchPanel::Output
            } else {
                batch::BatchPanel::Source
            };
            let (name, is_dir, is_root) = {
                let mut s = st.lock().unwrap();
                s.selection.snapshot();
                if s.selection.ids.is_empty() {
                    let visible = match panel {
                        batch::BatchPanel::Source => s.src_rows(),
                        batch::BatchPanel::Output => s.out_rows(),
                    };
                    s.selection.click(panel, &visible, &id, false, false);
                }
                match batch::find_node(&s.roots, panel, &id) {
                    Some(n) => {
                        let is_root = s
                            .roots
                            .iter()
                            .any(|r| r.source_path == n.path || r.output_path == n.path);
                        (n.name.clone(), n.is_dir, is_root)
                    }
                    None => (id.to_string(), true, false),
                }
            };
            *ctx.lock().unwrap() = BatchCtxTarget {
                panel: Some(panel),
                id: id.to_string(),
                name: name.clone(),
                is_dir,
                is_root,
                newfolder_parent: String::new(),
            };
            if let Some(ui) = ui_weak.upgrade() {
                push_batch_to_ui(&ui, &st.lock().unwrap(), &batch_c);
                ui.set_ctx_node(slint::SharedString::from(name));
                ui.set_ctx_node_id(slint::SharedString::from(id.to_string()));
                ui.set_ctx_panel(slint::SharedString::from(panel_s.to_string()));
                ui.set_ctx_is_dir(is_dir);
                ui.set_ctx_is_root(is_root);
                // Visibilitas menu Locker (29 Nov 2026): KUNCI bila
                // ada yang bisa dikunci (file bukan .dma / folder
                // berisi file bukan .dma); BUKA KUNCI bila ada yang
                // sudah terkunci (file .dma / folder berisi .dma).
                // Folder campuran menampilkan keduanya.
                let p = std::path::Path::new(id.as_str());
                let (can_lock, has_locked) = if p.is_file() {
                    (!locker::is_dma_file(p), locker::is_dma_file(p))
                } else if p.is_dir() {
                    (
                        locker::has_unlockable_files(p),
                        locker::has_dma_files(p),
                    )
                } else {
                    (false, false)
                };
                ui.set_ctx_can_lock(can_lock);
                ui.set_ctx_has_locked(has_locked);
                sync_batch_to_open_window(&batch_c, &ui);
            }
        });
    }
    {
        // -- Tutup menu konteks (klik di luar / Esc / klik kanan). --
        let ui_weak = ui.as_weak();
        let batch_c = batch_win_cell.clone();
        let ctx = batch_ctx.clone();
        ui.on_batch_close_ctx(move || {
            *ctx.lock().unwrap() = BatchCtxTarget::default();
            if let Some(ui) = ui_weak.upgrade() {
                ui.set_ctx_node(slint::SharedString::from(""));
                ui.set_ctx_node_id(slint::SharedString::from(""));
                sync_batch_to_open_window(&batch_c, &ui);
            }
        });
    }
    {
        // -- Expand/collapse via chevron. --
        let ui_weak = ui.as_weak();
        let batch_c = batch_win_cell.clone();
        let st = batch_state.clone();
        ui.on_batch_toggle_expand(move |panel_s, id| {
            let panel = if panel_s == "OUTPUT" {
                batch::BatchPanel::Output
            } else {
                batch::BatchPanel::Source
            };
            {
                let mut s = st.lock().unwrap();
                batch::toggle_expand(&mut s.roots, panel, &id);
            }
            if let Some(ui) = ui_weak.upgrade() {
                push_batch_to_ui(&ui, &st.lock().unwrap(), &batch_c);
            }
        });
    }
    {
        // -- Menu konteks: Subfolder baru (buka input inline). --
        let ui_weak = ui.as_weak();
        let batch_c = batch_win_cell.clone();
        let ctx = batch_ctx.clone();
        let st = batch_state.clone();
        ui.on_batch_ctx_new_subfolder(move || {
            let t = ctx.lock().unwrap().clone();
            let panel = t.panel.unwrap_or(batch::BatchPanel::Source);
            let parent_path = {
                let s = st.lock().unwrap();
                match batch::find_node(&s.roots, panel, &t.id) {
                    Some(n) if n.is_dir => n.path.clone(),
                    Some(n) => n
                        .path
                        .parent()
                        .map(|p| p.to_path_buf())
                        .unwrap_or_else(|| n.path.clone()),
                    None => return,
                }
            };
            ctx.lock().unwrap().newfolder_parent = parent_path.display().to_string();
            if let Some(ui) = ui_weak.upgrade() {
                ui.set_newfolder_open(true);
                ui.set_newfolder_panel(slint::SharedString::from(
                    if panel == batch::BatchPanel::Output {
                        "OUTPUT"
                    } else {
                        "SOURCE"
                    },
                ));
                ui.set_newfolder_parent(slint::SharedString::from(parent_path.display().to_string()));
                ui.set_newfolder_name(slint::SharedString::from(""));
                ui.set_ctx_node(slint::SharedString::from(""));
                sync_batch_to_open_window(&batch_c, &ui);
            }
        });
    }
    {
        // -- Konfirmasi subfolder baru (Enter / tombol Buat). --
        let ui_weak = ui.as_weak();
        let batch_c = batch_win_cell.clone();
        let st = batch_state.clone();
        let ctx = batch_ctx.clone();
        // Nama + panel diterima sebagai argumen dari BatchView — saat
        // terlepas, nilainya hidup di BatchWindow, bukan AppWindow
        // (membaca ui.get_newfolder_name() di sini akan kosong).
        ui.on_batch_confirm_new_folder(move |name, panel_s| {
            let name = name.to_string();
            let panel_s = panel_s.to_string();
            let parent = ctx.lock().unwrap().newfolder_parent.clone();
            let name = name.trim().to_string();
            let toast: String = if name.is_empty() {
                "Nama folder tidak boleh kosong.".to_string()
            } else if name.contains(['/', '\\', ':', '*', '?', '"', '<', '>', '|']) {
                "Nama folder tidak boleh mengandung / \\ : * ? \" < > |".to_string()
            } else {
                let panel = if panel_s == "OUTPUT" {
                    batch::BatchPanel::Output
                } else {
                    batch::BatchPanel::Source
                };
                let new_path = std::path::PathBuf::from(&parent).join(&name);
                match std::fs::create_dir(&new_path) {
                    Ok(_) => {
                        let mut s = st.lock().unwrap();
                        batch::rescan_node(&mut s.roots, panel, &parent);
                        // PR #9: isi folder berubah -> hitungan basi.
                        s.invalidate_counts();
                        format!("Subfolder '{}' dibuat di {}", name, parent)
                    }
                    Err(e) => format!("Gagal membuat subfolder: {}", e),
                }
            };
            if let Some(ui) = ui_weak.upgrade() {
                if toast.starts_with("Subfolder") {
                    ui.set_newfolder_open(false);
                    ui.set_newfolder_name(slint::SharedString::from(""));
                }
                push_batch_to_ui(&ui, &st.lock().unwrap(), &batch_c);
                ui.set_toast(slint::SharedString::from(toast));
            }
        });
    }
    {
        // -- Batal subfolder baru (Esc / tombol Batal). --
        let ui_weak = ui.as_weak();
        let batch_c = batch_win_cell.clone();
        ui.on_batch_cancel_new_folder(move || {
            if let Some(ui) = ui_weak.upgrade() {
                ui.set_newfolder_open(false);
                ui.set_newfolder_name(slint::SharedString::from(""));
                sync_batch_to_open_window(&batch_c, &ui);
            }
        });
    }
    {
        // -- Menu konteks: Salin path (folder terpilih). --
        let ui_weak = ui.as_weak();
        let ctx = batch_ctx.clone();
        ui.on_batch_ctx_copy_path(move || {
            let t = ctx.lock().unwrap().clone();
            let msg = match platform::copy_to_clipboard(&t.id) {
                Ok(_) => format!("Path disalin: {}", t.id),
                Err(e) => format!("Gagal menyalin path: {}", e),
            };
            if let Some(ui) = ui_weak.upgrade() {
                ui.set_ctx_node(slint::SharedString::from(""));
                ui.set_toast(slint::SharedString::from(msg));
            }
        });
    }
    {
        // -- Menu konteks: Salin path OUTPUT pasangan folder terpilih. --
        let ui_weak = ui.as_weak();
        let ctx = batch_ctx.clone();
        let st = batch_state.clone();
        ui.on_batch_ctx_copy_output_path(move || {
            let t = ctx.lock().unwrap().clone();
            let panel = t.panel.unwrap_or(batch::BatchPanel::Source);
            let out_path = {
                let s = st.lock().unwrap();
                match batch::resolve_replace_pair(&s.roots, panel, &t.id) {
                    Some((o, _)) => o.to_string_lossy().into_owned(),
                    None => t.id.clone(),
                }
            };
            let msg = match platform::copy_to_clipboard(&out_path) {
                Ok(_) => format!("Output path disalin: {}", out_path),
                Err(e) => format!("Gagal menyalin path: {}", e),
            };
            if let Some(ui) = ui_weak.upgrade() {
                ui.set_ctx_node(slint::SharedString::from(""));
                ui.set_toast(slint::SharedString::from(msg));
            }
        });
    }
    {
        // -- Menu konteks: Hapus dari disk + dari tree. --
        let ui_weak = ui.as_weak();
        let batch_c = batch_win_cell.clone();
        let ctx = batch_ctx.clone();
        let st = batch_state.clone();
        ui.on_batch_ctx_delete(move || {
            let t = ctx.lock().unwrap().clone();
            let panel = t.panel.unwrap_or(batch::BatchPanel::Source);
            let path = std::path::PathBuf::from(&t.id);
            let msg = if !path.exists() {
                format!("Sudah tidak ada: {}", t.name)
            } else {
                let r = if path.is_dir() {
                    std::fs::remove_dir_all(&path)
                } else {
                    std::fs::remove_file(&path)
                };
                match r {
                    Ok(_) => {
                        let mut s = st.lock().unwrap();
                        s.selection.ids.retain(|x| x != &t.id);
                        batch::remove_from_tree(&mut s.roots, panel, &path);
                        format!("Dihapus dari disk: {}", t.name)
                    }
                    Err(e) => format!("Gagal menghapus {}: {}", t.name, e),
                }
            };
            if let Some(ui) = ui_weak.upgrade() {
                ui.set_ctx_node(slint::SharedString::from(""));
                push_batch_to_ui(&ui, &st.lock().unwrap(), &batch_c);
                ui.set_toast(slint::SharedString::from(msg));
            }
        });
    }
    {
        // -- Locker: buka dialog password untuk KUNCI (dari menu konteks).
        // Target disimpan di locker_pending; password TIDAK disimpan —
        // hanya hidup di argumen callback konfirmasi dialog.
        let ui_weak = ui.as_weak();
        let batch_c = batch_win_cell.clone();
        let ctx = batch_ctx.clone();
        let pending = locker_pending.clone();
        ui.on_batch_ctx_lock(move || {
            let t = ctx.lock().unwrap().clone();
            let panel = t.panel.unwrap_or(batch::BatchPanel::Source);
            *pending.lock().unwrap() = Some(LockerPending {
                path: t.id.clone(),
                panel,
                is_dir: t.is_dir,
                mode: "lock".to_string(),
            });
            if let Some(ui) = ui_weak.upgrade() {
                ui.set_ctx_node(slint::SharedString::from(""));
                ui.set_locker_mode(slint::SharedString::from("lock"));
                ui.set_locker_target_name(slint::SharedString::from(t.name));
                ui.set_locker_password(slint::SharedString::from(""));
                ui.set_locker_open(true);
                sync_batch_to_open_window(&batch_c, &ui);
            }
        });
    }
    {
        // -- Locker: buka dialog password untuk BUKA KUNCI. --
        let ui_weak = ui.as_weak();
        let batch_c = batch_win_cell.clone();
        let ctx = batch_ctx.clone();
        let pending = locker_pending.clone();
        ui.on_batch_ctx_unlock(move || {
            let t = ctx.lock().unwrap().clone();
            let panel = t.panel.unwrap_or(batch::BatchPanel::Source);
            *pending.lock().unwrap() = Some(LockerPending {
                path: t.id.clone(),
                panel,
                is_dir: t.is_dir,
                mode: "unlock".to_string(),
            });
            if let Some(ui) = ui_weak.upgrade() {
                ui.set_ctx_node(slint::SharedString::from(""));
                ui.set_locker_mode(slint::SharedString::from("unlock"));
                ui.set_locker_target_name(slint::SharedString::from(t.name));
                ui.set_locker_password(slint::SharedString::from(""));
                ui.set_locker_open(true);
                sync_batch_to_open_window(&batch_c, &ui);
            }
        });
    }
    {
        // -- Locker: password dikonfirmasi → kunci/buka, refresh tree. --
        let ui_weak = ui.as_weak();
        let batch_c = batch_win_cell.clone();
        let st = batch_state.clone();
        let db_c = db.clone();
        let pending = locker_pending.clone();
        ui.on_batch_locker_confirm(move |password| {
            let password = password.to_string();
            let p = match pending.lock().unwrap().take() {
                Some(p) => p,
                None => return,
            };
            let path = std::path::PathBuf::from(&p.path);
            let name = path
                .file_name()
                .map(|n| n.to_string_lossy().into_owned())
                .unwrap_or_else(|| p.path.clone());
            let toast: String = if password.is_empty() {
                "Password tidak boleh kosong.".to_string()
            } else {
                let result = if p.mode == "unlock" {
                    locker::unlock_path(&path, &password)
                } else {
                    locker::lock_path(&path, &password)
                };
                match result {
                    Ok(rep) => {
                        // Muat ulang tree: isi folder berubah di disk.
                        let mut s = st.lock().unwrap();
                        let rescan_id = if p.is_dir {
                            p.path.clone()
                        } else {
                            path.parent()
                                .map(|x| x.to_string_lossy().into_owned())
                                .unwrap_or_else(|| p.path.clone())
                        };
                        batch::rescan_node(&mut s.roots, p.panel, &rescan_id);
                        // PR #9: isi folder berubah (jpg <-> .dma) ->
                        // hitungan basi, minta ulang ke worker.
                        s.invalidate_counts();
                        // Perbarui flag terkunci Folder Reguler yang
                        // menaungi path ini + simpan ke DB.
                        let target_lower = p.path.to_ascii_lowercase();
                        let mut changed = false;
                        for d in s.reguler_dirs.iter_mut() {
                            let dl = d.path.to_ascii_lowercase();
                            if target_lower == dl
                                || target_lower.starts_with(&format!("{}\\", dl))
                                || target_lower.starts_with(&format!("{}/", dl))
                            {
                                let locked =
                                    locker::has_dma_files(std::path::Path::new(&d.path));
                                if locked != d.locked {
                                    d.locked = locked;
                                    changed = true;
                                }
                            }
                        }
                        if changed {
                            persist_reguler_dirs(&db_c, &s.reguler_dirs);
                        }
                        drop(s);
                        // Ringkasan hasil untuk toast.
                        if rep.total() == 0 {
                            if p.mode == "unlock" {
                                format!("Tidak ada file .dma di {}", name)
                            } else {
                                format!("Tidak ada file yang dikunci di {}", name)
                            }
                        } else if rep.failed.is_empty() {
                            if !p.is_dir && rep.ok == 1 {
                                if p.mode == "unlock" {
                                    format!("Dibuka: {} (.dma dihapus)", name)
                                } else {
                                    format!(
                                        "Terkunci: {} → {}.dma (asli dipindah ke Trash)",
                                        name, name
                                    )
                                }
                            } else if p.mode == "unlock" {
                                format!("Dibuka: {} file di {} (.dma dihapus)", rep.ok, name)
                            } else {
                                format!(
                                    "Terkunci: {} file di {} (asli dipindah ke Trash)",
                                    rep.ok, name
                                )
                            }
                        } else {
                            let (fname, why) = &rep.failed[0];
                            format!(
                                "{}: {} berhasil, {} gagal — {}: {}",
                                if p.mode == "unlock" { "Buka kunci" } else { "Kunci" },
                                rep.ok,
                                rep.failed.len(),
                                fname,
                                why
                            )
                        }
                    }
                    Err(e) => e,
                }
            };
            if let Some(ui) = ui_weak.upgrade() {
                ui.set_locker_open(false);
                ui.set_locker_password(slint::SharedString::from(""));
                push_batch_to_ui(&ui, &st.lock().unwrap(), &batch_c);
                ui.set_toast(slint::SharedString::from(toast));
            }
        });
    }
    {
        // -- Locker: batal dialog password (tombol BATAL / Esc). --
        let ui_weak = ui.as_weak();
        let batch_c = batch_win_cell.clone();
        let pending = locker_pending.clone();
        ui.on_batch_locker_cancel(move || {
            *pending.lock().unwrap() = None;
            if let Some(ui) = ui_weak.upgrade() {
                ui.set_locker_open(false);
                ui.set_locker_password(slint::SharedString::from(""));
                sync_batch_to_open_window(&batch_c, &ui);
            }
        });
    }
    {
        // -- Menu konteks: Replace (Auto) — semua yang terseleksi sekaligus. --
        let ui_weak = ui.as_weak();
        let ctx = batch_ctx.clone();
        let st = batch_state.clone();
        let db_c = db.clone();
        let pl = proc_log.clone();
        ui.on_batch_ctx_replace_auto(move || {
            let t = ctx.lock().unwrap().clone();
            let panel = t.panel.unwrap_or(batch::BatchPanel::Source);
            let fname = ui_weak
                .upgrade()
                .map(|u| forja_name(&u))
                .unwrap_or("Forja");
            let ids: Vec<String> = {
                let s = st.lock().unwrap();
                if s.selection.ids.len() > 1 {
                    s.selection.ids.clone()
                } else {
                    vec![t.id.clone()]
                }
            };
            let pairs = {
                let s = st.lock().unwrap();
                batch::resolve_replace_pairs(&s.roots, panel, &ids)
            };
            let msg = if pairs.is_empty() {
                format!(
                    "Replace: folder yang dipilih bukan direktori / bukan bagian dari pasangan {}.",
                    fname
                )
            } else {
                batch_launch_replace(pairs, &db_c, &pl)
            };
            if let Some(ui) = ui_weak.upgrade() {
                push_log_lines(&ui, &pl);
                ui.set_ctx_node(slint::SharedString::from(""));
                ui.set_toast(slint::SharedString::from(msg));
            }
        });
    }
    {
        // -- Menu konteks: Replace (Manual) — tanya folder pasangan via picker. --
        let ui_weak = ui.as_weak();
        let ctx = batch_ctx.clone();
        let st = batch_state.clone();
        let db_c = db.clone();
        let pl = proc_log.clone();
        ui.on_batch_ctx_replace_manual(move || {
            let t = ctx.lock().unwrap().clone();
            let panel = t.panel.unwrap_or(batch::BatchPanel::Source);
            let title = if panel == batch::BatchPanel::Output {
                "Pilih Folder Source (Input) yang cocok"
            } else {
                "Pilih Folder Output (Master) yang cocok"
            };
            let ui_w = ui_weak.clone();
            let st_c = st.clone();
            let db_cc = db_c.clone();
            let pl_c = pl.clone();
            let fname = ui_weak
                .upgrade()
                .map(|u| forja_name(&u))
                .unwrap_or("Forja");
            std::thread::spawn(move || {
                let msg = match platform::pick_folder(title) {
                    platform::PickResult::Picked(p) => {
                        let picked_path = std::path::PathBuf::from(&p);
                        let base_pair = {
                            let s = st_c.lock().unwrap();
                            batch::resolve_replace_pair(&s.roots, panel, &t.id)
                        };
                        match base_pair {
                            Some((mut o, mut s2)) => {
                                match panel {
                                    batch::BatchPanel::Source => o = picked_path,
                                    batch::BatchPanel::Output => s2 = picked_path,
                                }
                                batch_launch_replace(vec![(o, s2)], &db_cc, &pl_c)
                            }
                            None => format!(
                                "Replace: folder yang dipilih bukan direktori / bukan bagian dari pasangan {}.",
                                fname
                            ),
                        }
                    }
                    platform::PickResult::Cancelled => return,
                    platform::PickResult::Unavailable(e) => {
                        format!("Pemilih folder tidak tersedia: {}", e)
                    }
                };
                let pl_ui = pl_c.clone();
                let _ = ui_w.upgrade_in_event_loop(move |ui| {
                    push_log_lines(&ui, &pl_ui);
                    ui.set_ctx_node(slint::SharedString::from(""));
                    ui.set_toast(slint::SharedString::from(msg));
                });
            });
        });
    }
    {
        // -- Replace (Auto) dari tombol aksi baris A — seleksi saja, tanpa fallback ctx. --
        let ui_weak = ui.as_weak();
        let st = batch_state.clone();
        let db_c = db.clone();
        let pl = proc_log.clone();
        ui.on_batch_replace_auto(move || {
            let (panel, ids) = {
                let s = st.lock().unwrap();
                (
                    s.selection.panel.unwrap_or(batch::BatchPanel::Source),
                    s.selection.ids.clone(),
                )
            };
            if ids.is_empty() {
                if let Some(ui) = ui_weak.upgrade() {
                    ui.set_toast(slint::SharedString::from(
                        "Pilih folder dulu (klik nama folder).",
                    ));
                }
                return;
            }
            let fname = ui_weak
                .upgrade()
                .map(|u| forja_name(&u))
                .unwrap_or("Forja");
            let pairs = {
                let s = st.lock().unwrap();
                batch::resolve_replace_pairs(&s.roots, panel, &ids)
            };
            let msg = if pairs.is_empty() {
                format!(
                    "Replace: folder yang dipilih bukan direktori / bukan bagian dari pasangan {}.",
                    fname
                )
            } else {
                batch_launch_replace(pairs, &db_c, &pl)
            };
            if let Some(ui) = ui_weak.upgrade() {
                push_log_lines(&ui, &pl);
                ui.set_toast(slint::SharedString::from(msg));
            }
        });
    }
    {
        // -- Refresh: muat ulang SOURCE & OUTPUT dari disk. --
        let ui_weak = ui.as_weak();
        let batch_c = batch_win_cell.clone();
        let st = batch_state.clone();
        let db_c = db.clone();
        let scripts = batch_scripts.clone();
        ui.on_batch_refresh(move || {
            // Daftar script ikut di-scan ulang: folder Scripts bisa
            // muncul/diperbaiki setelah startup — daftar yang dipindai
            // sekali di startup akan basi (28 Nov 2026: Scripts
            // disalin ke <exe>/Scripts setelah app jalan, chip tetap
            // label default).
            {
                let dir = batch_scripts_dir(&db_c);
                let fresh = batch_exec::scan_master_scripts(&dir);
                let names: Vec<String> =
                    fresh.iter().map(|e| e.display.clone()).collect();
                *scripts.lock().unwrap() = fresh;
                if !names.is_empty() {
                    if let Some(ui) = ui_weak.upgrade() {
                        ui.set_batch_scripts(sheet_model(names));
                    }
                }
            }
            {
                let mut s = st.lock().unwrap();
                batch::rescan_all(&mut s.roots);
                // PR #9: refresh = hitungan diminta ulang ke worker.
                s.invalidate_counts();
            }
            if let Some(ui) = ui_weak.upgrade() {
                push_batch_to_ui(&ui, &st.lock().unwrap(), &batch_c);
                ui.set_toast(slint::SharedString::from("Memuat ulang SOURCE & OUTPUT…"));
            }
        });
    }
    {
        // -- Bersihkan SOURCE (file tetap ada di disk). --
        let ui_weak = ui.as_weak();
        let batch_c = batch_win_cell.clone();
        let st = batch_state.clone();
        ui.on_batch_clear(move || {
            {
                let mut s = st.lock().unwrap();
                s.clear();
            }
            if let Some(ui) = ui_weak.upgrade() {
                push_batch_to_ui(&ui, &st.lock().unwrap(), &batch_c);
                ui.set_toast(slint::SharedString::from(
                    "SOURCE dibersihkan (file tetap ada di disk).",
                ));
            }
        });
    }
    {
        // -- Kelola (29 Nov 2026, abeng): BUKA TREEVIEW SOURCE +
        // OUTPUT, bukan popup "Folder Reguler" (popup dihapus).
        // Sekolah yang dibuka = working set PALING BARU (indeks 0,
        // working_set_add prepend). Belum ada yang dibuka → toast
        // dan tetap di Daftar.
        let ui_weak = ui.as_weak();
        let batch_c = batch_win_cell.clone();
        let st = batch_state.clone();
        let db_c = db.clone();
        ui.on_batch_reguler_manage(move || {
            let Some(ui) = ui_weak.upgrade() else {
                return;
            };
            let entry = {
                let s = st.lock().unwrap();
                s.working_set.first().cloned()
            };
            let Some(entry) = entry else {
                ui.set_toast(slint::SharedString::from(
                    "Belum ada sekolah yang dibuka — pilih sekolah dari Daftar dulu.",
                ));
                return;
            };
            load_school_as_source(&ui, &st, &db_c, &batch_c, &entry.path, &entry.name, None);
        });
    }
    {
        // -- Folder Reguler: ketik di kolom cari → filter tabel.
        let ui_weak = ui.as_weak();
        let batch_c = batch_win_cell.clone();
        let st = batch_state.clone();
        let scan = reguler_scan_state.clone();
        let handle = batch_run_handle.clone();
        ui.on_batch_reguler_filter_changed(move |text| {
            let Some(ui) = ui_weak.upgrade() else {
                return;
            };
            {
                let mut sc = scan.lock().unwrap();
                sc.filter = text.to_string();
            }
            let run_active = handle.is_running();
            push_reguler_to_ui(&ui, &st.lock().unwrap(), &scan.lock().unwrap(), run_active, &batch_c);
        });
    }
    {
        // -- Folder Reguler: filter bulan (dipersisten ke DB).
        let ui_weak = ui.as_weak();
        let batch_c = batch_win_cell.clone();
        let st = batch_state.clone();
        let db_c = db.clone();
        let scan = reguler_scan_state.clone();
        let handle = batch_run_handle.clone();
        ui.on_batch_reguler_month_picked(move |idx| {
            let Some(ui) = ui_weak.upgrade() else {
                return;
            };
            let month = {
                let sc = scan.lock().unwrap();
                if idx <= 0 {
                    String::new()
                } else {
                    let mut months = vec!["Semua bulan".to_string()];
                    months.extend(batch::reguler_months(&sc.all));
                    months.get(idx as usize).cloned().unwrap_or_default()
                }
            };
            {
                let mut sc = scan.lock().unwrap();
                sc.month = month.clone();
            }
            if let Some(ref dbm) = db_c {
                if let Ok(mut g) = dbm.lock() {
                    let _ = g.set("Batch.FolderReguler.Month", &month, "String");
                }
            }
            let run_active = handle.is_running();
            push_reguler_to_ui(&ui, &st.lock().unwrap(), &scan.lock().unwrap(), run_active, &batch_c);
        });
    }
    {
        // -- Folder Reguler (daftar): klik satu kali pada baris sekolah
        // = pilih sekolah itu dan pindah ke treeview (jalur cepat,
        // seperti pilih direktori di master_creator). Resolusi PILIHAN
        // di load_school_as_source.
        let ui_weak = ui.as_weak();
        let batch_c = batch_win_cell.clone();
        let st = batch_state.clone();
        let db_c = db.clone();
        let scan = reguler_scan_state.clone();
        ui.on_batch_list_open_school(move |idx| {
            let Some(ui) = ui_weak.upgrade() else {
                return;
            };
            let (path, school, dir) = {
                let s = st.lock().unwrap();
                let sc = scan.lock().unwrap();
                // Baris yang sama dengan yang ditampilkan Daftar
                // (termasuk fallback working-set — reguler_display_rows).
                let (rows, _) = reguler_display_rows(&s, &sc);
                match rows.get(idx as usize) {
                    Some(r) => (r.path.clone(), r.sekolah.clone(), sc.dir.clone()),
                    None => return,
                }
            };
            load_school_as_source(&ui, &st, &db_c, &batch_c, &path, &school, Some(&dir));
        });
    }
    {
        // -- Treeview: ganti sekolah via dropdown working set.
        let ui_weak = ui.as_weak();
        let batch_c = batch_win_cell.clone();
        let st = batch_state.clone();
        let db_c = db.clone();
        ui.on_batch_working_set_picked(move |idx| {
            let Some(ui) = ui_weak.upgrade() else {
                return;
            };
            let entry = {
                let s = st.lock().unwrap();
                s.working_set.get(idx as usize).cloned()
            };
            let Some(entry) = entry else {
                return;
            };
            load_school_as_source(&ui, &st, &db_c, &batch_c, &entry.path, &entry.name, None);
        });
    }
    {
        // -- Treeview: ganti ekstensi hitungan file ("Hitung" —
        // jpg/png/psd/semua) PER PANEL (29 Nov 2026, abeng: SOURCE
        // dan OUTPUT punya Hitung sendiri). Angka treeview dihitung
        // ulang dari disk; angka daftar tinggal ambil keranjang lain
        // dari cache — tanpa scan ulang.
        let ui_weak = ui.as_weak();
        let batch_c = batch_win_cell.clone();
        let st = batch_state.clone();
        let db_c = db.clone();
        let scan = reguler_scan_state.clone();
        let handle = batch_run_handle.clone();
        ui.on_batch_file_count_ext_src_picked(move |idx| {
            let Some(ui) = ui_weak.upgrade() else {
                return;
            };
            apply_file_count_ext(
                &ui,
                &st,
                &db_c,
                &scan,
                &batch_c,
                handle.is_running(),
                true,
                idx,
            );
        });
    }
    {
        // -- Treeview: ganti ekstensi hitungan file panel OUTPUT
        // (lihat blok SOURCE di atas).
        let ui_weak = ui.as_weak();
        let batch_c = batch_win_cell.clone();
        let st = batch_state.clone();
        let db_c = db.clone();
        let scan = reguler_scan_state.clone();
        let handle = batch_run_handle.clone();
        ui.on_batch_file_count_ext_out_picked(move |idx| {
            let Some(ui) = ui_weak.upgrade() else {
                return;
            };
            apply_file_count_ext(
                &ui,
                &st,
                &db_c,
                &scan,
                &batch_c,
                handle.is_running(),
                false,
                idx,
            );
        });
    }
    {
        // -- Settings: jenis file yang dihitung saat Hitung = "Semua"
        // (kombinasi, sub-text "2 jpg, 5 png" — 29 Nov 2026, abeng).
        // Disimpan LANGSUNG + angka treeview dihitung ulang supaya
        // user langsung melihat sub-text berubah (live, tanpa
        // restart dan tanpa menunggu tombol Simpan General).
        // Minimal satu jenis harus tercentang — bila yang terakhir
        // dicentang habis, kembalikan pilihan lama + toast.
        let ui_weak = ui.as_weak();
        let batch_c = batch_win_cell.clone();
        let st = batch_state.clone();
        let db_c = db.clone();
        ui.on_batch_count_exts_changed(move || {
            let Some(ui) = ui_weak.upgrade() else {
                return;
            };
            let picked = batch_count_exts_from_ui(&ui);
            if picked.is_empty() {
                let prev = st.lock().unwrap().count_exts.clone();
                set_batch_count_bools(&ui, &prev);
                ui.set_toast(slint::SharedString::from(
                    "Minimal satu jenis file harus dipilih",
                ));
                return;
            }
            {
                let mut s = st.lock().unwrap();
                s.count_exts = picked.clone();
            }
            if let Some(dbm) = &db_c {
                if let Ok(mut g) = dbm.lock() {
                    let _ = g.set(
                        "Settings.Batch.CountExts",
                        &batch::count_exts_string(&picked),
                        "String",
                    );
                }
            }
            push_batch_to_ui(&ui, &st.lock().unwrap(), &batch_c);
            ui.set_toast(slint::SharedString::from(format!(
                "Jenis file yang dihitung: {}",
                picked.join(", ")
            )));
        });
    }
    {
        // -- Treeview: kembali ke daftar Folder Reguler (SOURCE
        // dikosongkan; working set tetap tersimpan).
        let ui_weak = ui.as_weak();
        let batch_c = batch_win_cell.clone();
        let st = batch_state.clone();
        let scan = reguler_scan_state.clone();
        let handle = batch_run_handle.clone();
        ui.on_batch_back_to_list(move || {
            let Some(ui) = ui_weak.upgrade() else {
                return;
            };
            {
                let mut s = st.lock().unwrap();
                s.clear();
            }
            push_batch_to_ui(&ui, &st.lock().unwrap(), &batch_c);
            // Daftar juga harus disegarkan di sini: push_batch_to_ui
            // TIDAK menyentuh reguler-scan-rows, jadi tanpa ini Daftar
            // tetap kosong walau working set berisi sekolah (28 Nov
            // 2026 — reguler_display_rows punya fallback working-set
            // yang tidak pernah dipanggil dari jalur ini).
            let sc = scan.lock().unwrap();
            push_reguler_to_ui(&ui, &st.lock().unwrap(), &sc, handle.is_running(), &batch_c);
        });
    }
    {
        // -- Folder Reguler: tombol Refresh (↻) — paksa scan penuh
        // direktori aktif (abaikan cache), lalu simpan cache baru.
        let ui_weak = ui.as_weak();
        let batch_c = batch_win_cell.clone();
        let st = batch_state.clone();
        let scan = reguler_scan_state.clone();
        let rxh = reguler_scan_rx.clone();
        let handle = batch_run_handle.clone();
        let db_c = db.clone();
        ui.on_batch_reguler_refresh(move || {
            let Some(ui) = ui_weak.upgrade() else {
                return;
            };
            let dir = scan.lock().unwrap().dir.clone();
            if dir.is_empty() {
                ui.set_toast(slint::SharedString::from("Pilih direktori dulu (Pilih Folder)."));
                return;
            }
            {
                let mut sc = scan.lock().unwrap();
                sc.scanning = true;
            }
            spawn_reguler_scan(&dir, &rxh, master_lib_dirs(&db_c));
            let run_active = handle.is_running();
            push_reguler_to_ui(&ui, &st.lock().unwrap(), &scan.lock().unwrap(), run_active, &batch_c);
        });
    }
    {
        // -- Jalankan script footer (C# ExecuteMaster): SEMUA root SOURCE
        // berurutan via batch_wrapper.py; log mengalir live; Stop = bunuh
        // tree proses. Nama tampil (alias scripts.json) -> nama file. --
        let ui_weak = ui.as_weak();
        let batch_c = batch_win_cell.clone();
        let handle = batch_run_handle.clone();
        let st = batch_state.clone();
        let db_c = db.clone();
        let pl = proc_log.clone();
        let scripts = batch_scripts.clone();
        let task_cell = task_win.clone();
        let task_visible = task_win_visible.clone();
        ui.on_batch_run_script(move |name| {
            let Some(ui) = ui_weak.upgrade() else {
                return;
            };
            let filename = {
                let list = scripts.lock().unwrap();
                let lower = name.to_string().to_ascii_lowercase();
                list.iter()
                    .find(|e| e.display == name.to_string())
                    .or_else(|| {
                        list.iter().find(|e| {
                            e.filename
                                .trim_end_matches(".py")
                                .to_ascii_lowercase()
                                .starts_with(&lower)
                        })
                    })
                    .map(|e| e.filename.clone())
                    .unwrap_or_else(|| {
                        let n = name.to_string();
                        if n.ends_with(".py") {
                            n
                        } else {
                            format!("{}.py", n)
                        }
                    })
            };
            eprintln!("[batch] run-script '{}' -> file '{}'", name, filename);
            if let Err(msg) = batch_start_run(
                &ui, &handle, &db_c, &st, &pl, &task_cell, &task_visible, &filename, &batch_c,
            ) {
                eprintln!("[batch] run-script '{}' gagal: {}", name, msg);
                ui.set_toast(slint::SharedString::from(msg));
            }
        });
    }
    {
        // -- Stop (C# KillProcess): bunuh tree wrapper + python. --
        let ui_weak = ui.as_weak();
        let handle = batch_run_handle.clone();
        let pl = proc_log.clone();
        ui.on_batch_stop(move || {
            handle.stop();
            pl.lock()
                .unwrap()
                .add_log("[WARNING] Proses dihentikan oleh User.".to_string());
            if let Some(ui) = ui_weak.upgrade() {
                push_log_lines(&ui, &pl);
                ui.set_toast(slint::SharedString::from("Proses dihentikan."));
            }
        });
    }
    {
        // -- BUAT MASTER di panel OUTPUT (DESIGN_SYSTEM.md §16.4, fase 2 =
        // buat_master_duplikat.py): BUTUH manifest (Fase 1 dulu); tanpa
        // manifest = toast error dan berhenti. --
        let ui_weak = ui.as_weak();
        let batch_c = batch_win_cell.clone();
        let handle = batch_run_handle.clone();
        let st = batch_state.clone();
        let db_c = db.clone();
        let pl = proc_log.clone();
        let task_cell = task_win.clone();
        let task_visible = task_win_visible.clone();
        ui.on_batch_copy_master(move || {
            let Some(ui) = ui_weak.upgrade() else {
                return;
            };
            let has_manifest = st.lock().unwrap().has_manifest;
            if !has_manifest {
                ui.set_toast(slint::SharedString::from(
                    "Master belum dibuat — jalankan script buat_master dulu.",
                ));
                return;
            }
            if let Err(msg) = batch_start_run(
                &ui,
                &handle,
                &db_c,
                &st,
                &pl,
                &task_cell,
                &task_visible,
                "buat_master_duplikat.py",
                &batch_c,
            ) {
                ui.set_toast(slint::SharedString::from(msg));
            }
        });
    }
    {
        // -- KIRIM snap.bat (29 Nov 2026, abeng 13:52): jalankan SNAP
        // PORTAL sekolah aktif — kirim folder output ke OKE BASE.
        // Tombol hanya aktif bila snap.bat ada; handler tetap
        // memverifikasi ulang dari disk (fail safe: file hilang di
        // tengah jalan -> toast, bukan crash). Windows: `cmd /C call`
        // + current_dir folder output — console TAMPIL supaya user
        // melihat progres SNAP PORTAL + pause saat error; `call`
        // menjaga path ber-spasi / ber-karakter khusus (&, kurung)
        // tetap utuh, dan current_dir menjaga `for /d %%D in (*)`
        // di snap.bat mengiterasi folder output yang benar (bukan
        // cwd aplikasi). Linux: file .bat tidak bisa jalan -> toast
        // penjelasan, bukan crash / error misterius.
        let ui_weak = ui.as_weak();
        let st = batch_state.clone();
        ui.on_batch_run_snap(move || {
            let Some(ui) = ui_weak.upgrade() else {
                return;
            };
            let Some(snap) = st.lock().unwrap().snap_bat_path() else {
                ui.set_toast(slint::SharedString::from(
                    "snap.bat belum ada — buat master dulu.",
                ));
                return;
            };
            #[cfg(target_os = "windows")]
            {
                let parent = snap.parent().map(|p| p.to_path_buf());
                let mut cmd = std::process::Command::new("cmd");
                cmd.arg("/C")
                    .arg("call")
                    .arg(snap.as_os_str());
                if let Some(dir) = parent {
                    cmd.current_dir(dir);
                }
                if let Err(e) = cmd.spawn() {
                    ui.set_toast(slint::SharedString::from(format!(
                        "Gagal menjalankan snap.bat: {e}"
                    )));
                }
            }
            #[cfg(not(target_os = "windows"))]
            {
                let _ = snap;
                ui.set_toast(slint::SharedString::from(
                    "snap.bat hanya bisa dijalankan di Windows.",
                ));
            }
        });
    }
    {
        // -- Task Manager (tahap 5): buka/tutup panel tugas terpisah
        // (window OS di samping window utama). Panel tampil otomatis
        // saat run dimulai.
        let ui_weak = ui.as_weak();
        let batch_c = batch_win_cell.clone();
        let st = batch_state.clone();
        let handle = batch_run_handle.clone();
        let db_c = db.clone();
        let pl = proc_log.clone();
        let task_cell = task_win.clone();
        let task_visible = task_win_visible.clone();
        ui.on_batch_open_task_manager(move || {
            let Some(ui) = ui_weak.upgrade() else {
                return;
            };
            if task_visible.get() {
                task_visible.set(false);
                if let Some(w) = task_cell.borrow().as_ref() {
                    let _ = w.hide();
                }
                ui.set_task_manager_open(false);
            } else {
                open_task_manager_window(
                    &ui,
                    &task_cell,
                    &task_visible,
                    &st,
                    &handle,
                    &db_c,
                    &pl,
                    &batch_c,
                );
            }
        });
    }
    {
        // -- Task Manager: batalkan tugas (logika bersama — lihat
        // batch_task_cancel_ui; panel terpisah memanggil yang sama).
        let ui_weak = ui.as_weak();
        let handle = batch_run_handle.clone();
        let st = batch_state.clone();
        let pl = proc_log.clone();
        let task_cell = task_win.clone();
        ui.on_batch_task_cancel(move |id| {
            let Some(ui) = ui_weak.upgrade() else {
                return;
            };
            batch_task_cancel_ui(&ui, &st, &handle, &pl, &task_cell, id.as_str());
        });
    }
    {
        // -- Task Manager: jalankan follow-up tugas yang menunggu save
        // (Fase 2 = buat_master_duplikat.py — logika bersama, lihat
        // batch_task_followup_ui; panel terpisah memanggil yang sama).
        let ui_weak = ui.as_weak();
        let batch_c = batch_win_cell.clone();
        let handle = batch_run_handle.clone();
        let st = batch_state.clone();
        let db_c = db.clone();
        let pl = proc_log.clone();
        let task_cell = task_win.clone();
        let task_visible = task_win_visible.clone();
        ui.on_batch_task_followup(move |id| {
            let Some(ui) = ui_weak.upgrade() else {
                return;
            };
            batch_task_followup_ui(
                &ui,
                &st,
                &handle,
                &db_c,
                &pl,
                &task_cell,
                &task_visible,
                id.as_str(),
                &batch_c,
            );
        });
    }

    {
        // -- Tear-off BATCH (28 Nov 2026): seret grip tab BATCH keluar
        // -> window OS sendiri; tutup window itu -> kembali ke dashboard.
        // Jujur soal batas Slint: pointer event berhenti saat kursor
        // keluar window (tidak ada grab pointer OS), jadi lepas terjadi
        // saat grip digeser > 48px DI DALAM window; window baru terbit
        // dengan titlebar di bawah pointer supaya drag bisa dilanjutkan
        // dari titlebar-nya (lihat DESIGN_SYSTEM.md §16.10).
        let ui_weak = ui.as_weak();
        let batch_c = batch_win_cell.clone();
        let db_c = db.clone();
        let list_c = popup_list_cell.clone();
        let flyout_c = flyout_win_cell.clone();
        let theme_c = theme_win_cell.clone();
        let state_c = popup_state_cell.clone();
        ui.on_batch_tear_off(move |x, y| {
            let Some(ui) = ui_weak.upgrade() else {
                return;
            };
            // Posisi pointer (logis, relatif window utama) -> fisik.
            let win = ui.window();
            let pos = win.position();
            let scale = win.scale_factor();
            let px = pos.x + (x * scale) as i32;
            let py = pos.y + (y * scale) as i32;
            // Titlebar window baru di bawah pointer (240px dari kiri,
            // 14px dari atas) supaya drag bisa dilanjutkan; clamp >= 0.
            let nx = (px - (240.0 * scale) as i32).max(0);
            let ny = (py - (14.0 * scale) as i32).max(0);
            detach_batch_window(&ui, &batch_c, &db_c, Some((nx, ny)), &list_c, &flyout_c, &theme_c, &state_c);
        });
    }
    {
        // -- Tear-off via tombol "Lepas" (drop zone): window di tengah
        // window utama (posisi dihitung dari ukuran window sebenarnya).
        let ui_weak = ui.as_weak();
        let batch_c = batch_win_cell.clone();
        let db_c = db.clone();
        let list_c = popup_list_cell.clone();
        let flyout_c = flyout_win_cell.clone();
        let theme_c = theme_win_cell.clone();
        let state_c = popup_state_cell.clone();
        ui.on_batch_tear_off_center(move || {
            let Some(ui) = ui_weak.upgrade() else {
                return;
            };
            detach_batch_window(&ui, &batch_c, &db_c, None, &list_c, &flyout_c, &theme_c, &state_c);
        });
    }
    {
        // -- Dock: placeholder "Kembalikan ke Dashboard".
        let ui_weak = ui.as_weak();
        let batch_c = batch_win_cell.clone();
        let db_c = db.clone();
        ui.on_batch_dock(move || {
            let Some(ui) = ui_weak.upgrade() else {
                return;
            };
            dock_batch_window(&ui, &batch_c, &db_c);
        });
    }

        let edited_descs_test = edited_descs.clone();
        ui.on_test_trello(move || {
            if let Some(ui) = ui_weak.upgrade() {
                let k = ui.get_trello_api_key().to_string();
                let t = ui.get_trello_token().to_string();
                let base_url = ui.get_trello_base_url().to_string();
                if k.trim().is_empty() || t.trim().is_empty() {
                    ui.set_toast(slint::SharedString::from(
                        "Isi API Key dan Token Trello dulu",
                    ));
                    return;
                }
                ui.set_app_trello_status(slint::SharedString::from("Menghubungkan ke Trello..."));
                let ui_w = ui_weak.clone();
                let db_c = db_clone.clone();
                let el = ui.get_editing_list_id().to_string();
                let rl = ui.get_revision_list_id().to_string();
                let ll = ui.get_late_list_id().to_string();
                let bar_store_thread = bar_store_test.clone();
                let trello_state_thread = trello_state_test.clone();
                let edited_descs_thread = edited_descs_test.clone();
                let card_store_thread = card_store_test.clone();
                let drag_state_thread = drag_state_test.clone();
                std::thread::spawn(move || {
                    match trello_api::TrelloApiService::verify_connection(&base_url, &k, &t) {
                        Ok(member) => {
                            let name = member.full_name.unwrap_or(member.username);
                            if let Some(ref db_mutex) = db_c {
                                if let Ok(mut g) = db_mutex.lock() {
                                    save_trello_secret(&mut g, "Trello.ApiKey", &k);
                                    save_trello_secret(&mut g, "Trello.Token", &t);
                                    let _ = g.set(
                                        "Trello.BaseUrl",
                                        &trello_api::normalize_base_url(&base_url),
                                        "String",
                                    );
                                    let _ = g.set("Trello.IsConnected", "true", "Bool");
                                }
                            }
                            let _ = ui_w.upgrade_in_event_loop(move |u| {
                                u.set_app_trello_connected(true);
                                u.set_app_trello_status(slint::SharedString::from(format!(
                                    "Tersambung sebagai {}",
                                    name
                                )));
                                u.set_toast(slint::SharedString::from(format!(
                                    "Trello tersambung ({})",
                                    name
                                )));
                            });
                            spawn_trello_sync(ui_w, k, t, base_url, el, rl, ll, false, bar_store_thread, trello_state_thread, edited_descs_thread, card_store_thread, drag_state_thread);
                        }
                        Err(e) => {
                            let _ = ui_w.upgrade_in_event_loop(move |u| {
                                u.set_app_trello_connected(false);
                                u.set_app_trello_status(slint::SharedString::from(format!(
                                    "Gagal: {}",
                                    e
                                )));
                                u.set_toast(slint::SharedString::from(e));
                            });
                        }
                    }
                });
            }
        });
    }
    {
        let ui_weak = ui.as_weak();
        ui.on_open_url(move |url| {
            if let Err(e) = platform::open_url(&url) {
                if let Some(ui) = ui_weak.upgrade() {
                    ui.set_toast(slint::SharedString::from(e));
                }
            }
        });
    }
    // Markdown (deskripsi & komentar): parse ke model [MdLine],
    // toolbar editor (md-insert), simpan deskripsi yang diedit.
    ui.on_parse_md(|text, width| md_parse_model(text, width));
    ui.on_md_insert(|kind, text, cursor, anchor| {
        slint::SharedString::from(markdown::md_insert(
            kind.as_str(),
            text.as_str(),
            cursor,
            anchor,
        ))
    });
    {
        let ui_weak = ui.as_weak();
        let edited_descs_save = edited_descs.clone();
        let db_save = db.clone();
        ui.on_save_desc(move |text| {
            let Some(ui) = ui_weak.upgrade() else {
                return;
            };
            if ui.get_selected_is_manual() {
                ui.set_toast(slint::SharedString::from(
                    "Kartu manual tidak punya deskripsi",
                ));
                return;
            }
            let idx = ui.get_selected_index() as usize;
            // Kategori aktif = trello-window-cat bila tidak kosong
            // else list-category (cermin derived prop list-desc di
            // ui/main.slint).
            let cat = {
                let tw = ui.get_trello_window_cat();
                if !tw.is_empty() {
                    tw.to_string()
                } else {
                    ui.get_list_category().to_string()
                }
            };
            let (display_key, real_id) =
                save_trello_desc(&ui, &edited_descs_save, &cat, idx, text.clone());
            let Some(display_key) = display_key else {
                return;
            };
            match real_id {
                Some(card_id) => {
                    spawn_trello_desc_put(
                        ui_weak.clone(),
                        db_save.clone(),
                        ui.get_trello_base_url().to_string(),
                        ui.get_trello_api_key().to_string(),
                        ui.get_trello_token().to_string(),
                        card_id,
                        display_key,
                        text.to_string(),
                    );
                }
                None => {
                    // Tanpa id API (model belum terisi) — simpan lokal
                    // saja + override DB supaya bertahan restart.
                    if let Some(ref db_mutex) = db_save {
                        if let Ok(mut g) = db_mutex.lock() {
                            let _ = g.set(
                                &format!("Trello.DescOverride.{}", display_key),
                                text.as_str(),
                                "String",
                            );
                        }
                    }
                    ui.set_toast(slint::SharedString::from("Deskripsi disimpan (lokal saja)"));
                }
            }
        });
    }
    // ---- Komentar Trello nyata (trello2, item 4): muat komentar
    // API saat sub-panel "comments" dibuka (panel -> Rust) + kirim
    // komentar baru ke API.
    {
        let ui_weak = ui.as_weak();
        ui.on_load_comments(move |card_id| {
            let Some(ui) = ui_weak.upgrade() else {
                return;
            };
            // Muat ulang tiap buka sub-panel (komentar bisa
            // bertambah dari Trello lain); kosongkan dulu supaya
            // komentar kartu sebelumnya tidak sekilas tampil.
            ui.set_detail_comments_note(slint::SharedString::from("Memuat komentar…"));
            ui.set_detail_api_comments(slint::ModelRc::new(slint::VecModel::from(
                Vec::<ApiComment>::new(),
            )));
            let base_url = ui.get_trello_base_url().to_string();
            let api_key = ui.get_trello_api_key().to_string();
            let token = ui.get_trello_token().to_string();
            let card_id = card_id.to_string();
            let ui_weak_load = ui_weak.clone();
            std::thread::spawn(move || {
                let res = fetch_trello_comments_mapped(&base_url, &api_key, &token, &card_id);
                let card_id_check = card_id.clone();
                let _ = ui_weak_load.upgrade_in_event_loop(move |u| {
                    // Kartu sudah berganti selagi fetch jalan ->
                    // buang hasil basi (panel kini milik kartu lain).
                    if trello_active_card_id(&u).as_deref() != Some(card_id_check.as_str()) {
                        return;
                    }
                    match res {
                        Ok(list) => {
                            u.set_detail_api_comments(slint::ModelRc::new(
                                slint::VecModel::from(list),
                            ));
                            u.set_detail_comments_note(slint::SharedString::from(""));
                        }
                        Err(e) => {
                            eprintln!("[trello] fetch_comments gagal: {}", e);
                            u.set_detail_comments_note(slint::SharedString::from(
                                "Komentar Trello tidak bisa dimuat (server tidak mendukung)",
                            ));
                        }
                    }
                });
            });
        });
    }
    {
        let ui_weak = ui.as_weak();
        ui.on_comment_posted(move |text| {
            let Some(ui) = ui_weak.upgrade() else {
                return;
            };
            let Some(card_id) = trello_active_card_id(&ui) else {
                return;
            };
            spawn_trello_comment_post(
                ui_weak.clone(),
                ui.get_trello_base_url().to_string(),
                ui.get_trello_api_key().to_string(),
                ui.get_trello_token().to_string(),
                card_id,
                text.to_string(),
            );
        });
    }
    {
        let ui_weak = ui.as_weak();
        let bar_store_refresh = bar_store.clone();
        let trello_state_refresh = trello_sync_state.clone();
        let edited_descs_refresh = edited_descs.clone();
        let card_store_refresh = trello_card_store.clone();
        let drag_state_refresh = trello_drag_state.clone();
        ui.on_refresh_trello(move || {
            if let Some(ui) = ui_weak.upgrade() {
                spawn_trello_sync(
                    ui_weak.clone(),
                    ui.get_trello_api_key().to_string(),
                    ui.get_trello_token().to_string(),
                    ui.get_trello_base_url().to_string(),
                    ui.get_editing_list_id().to_string(),
                    ui.get_revision_list_id().to_string(),
                    ui.get_late_list_id().to_string(),
                    true,
                    bar_store_refresh.clone(),
                    trello_state_refresh.clone(),
                    edited_descs_refresh.clone(),
                    card_store_refresh.clone(),
                    drag_state_refresh.clone(),
                );
            }
        });
    }
    {
        let ui_weak = ui.as_weak();
        ui.on_win_minimize(move || {
            if let Some(ui) = ui_weak.upgrade() {
                ui.window().set_minimized(true);
            }
        });
    }
    {
        let ui_weak = ui.as_weak();
        ui.on_win_maximize(move || {
            if let Some(ui) = ui_weak.upgrade() {
                let m = ui.window().is_maximized();
                ui.window().set_maximized(!m);
            }
        });
    }
    {
        let ui_weak = ui.as_weak();
        ui.on_win_move(move |dx, dy| {
            if let Some(ui) = ui_weak.upgrade() {
                let scale = ui.window().scale_factor();
                let pos = ui.window().position();
                let nx = pos.x + (dx * scale) as i32;
                let ny = pos.y + (dy * scale) as i32;
                ui.window()
                    .set_position(slint::PhysicalPosition::new(nx, ny));
            }
        });
    }

    // ---- Log Panel: simpan lebar + state buka/tutup ke DB (C#
    // Dashboard.LogPanelWidth / Dashboard.IsLogPanelOpen; lebar
    // disimpan saat drag handle dilepas, state lewat watcher
    // `changed show-logpanel` di .slint). ----
    {
        let db_clone = db.clone();
        ui.on_save_logpanel_width(move |w| {
            if let Some(ref db_mutex) = db_clone {
                if let Ok(mut db_guard) = db_mutex.lock() {
                    let _ = db_guard.set("Dashboard.LogPanelWidth", &w.to_string(), "Float");
                }
            }
        });
    }
    {
        let db_clone = db.clone();
        ui.on_save_logpanel_open(move |open| {
            if let Some(ref db_mutex) = db_clone {
                if let Ok(mut db_guard) = db_mutex.lock() {
                    let _ = db_guard.set(
                        "Dashboard.IsLogPanelOpen",
                        if open { "True" } else { "False" },
                        "Bool",
                    );
                }
            }
        });
    }

    // ---- Leaderboard: refresh FAB (C# LoadDataCommand) — muat ulang
    // baris + total dari DB. Status "Loading..." 600ms diatur Timer
    // di .slint sebelum callback ini dipanggil. ----
    {
        let ui_weak = ui.as_weak();
        let db_clone = db.clone();
        ui.on_refresh_leaderboard(move || {
            if let Some(ui) = ui_weak.upgrade() {
                load_leaderboard(&ui, &db_clone);
                ui.set_toast(slint::SharedString::from(
                    "Leaderboard di-refresh — data dimuat dari database",
                ));
            }
        });
    }

    // ---- Standalone Multi-Window Handlers (SpreadsheetWindow & CardListWindow) ----

    {
        let sheet_cell = sheet_win_cell.clone();
        // Window sedang tampil atau tidak. Buka-ulang setelah tutup
        // SELALU membuat window baru: window yang sudah di-hide
        // tidak andal di-show ulang di Slint/winit Linux (reopen
        // sering gagal — window tetap tersembunyi). Window yang
        // masih tampil cukup di-raise (hide+show).
        let sheet_visible = std::rc::Rc::new(std::cell::Cell::new(false));
        let ui_weak = ui.as_weak();
        let db_clone = db.clone();
        let sheet_state_clone = sheet_state.clone();
        // Salinan Rc untuk dipakai di dalam closure buka-window (move) —
        // sheets_tx / sheets_op_deadline sendiri masih dipakai handler
        // window utama di bawah.
        let tx_sheet_win = sheets_tx.clone();
        let deadline_sheet_win = sheets_op_deadline.clone();
        ui.on_open_new_sheet_window(move || {
            let sheet_state = sheet_state_clone.clone();
            let mut opt = sheet_cell.borrow_mut();
            if !sheet_visible.get() {
                *opt = None;
            }
            if opt.is_none() {
                if let Ok(w) = SpreadsheetWindow::new() {
                    let w_weak = w.as_weak();
                    let db_clone2 = db_clone.clone();
                    let vis_close = sheet_visible.clone();
                    w.on_close_window(move || {
                        vis_close.set(false);
                        if let Some(w) = w_weak.upgrade() {
                            // Simpan posisi/ukuran terakhir (C#
                            // DashboardViewModel: Closing -> simpan).
                            save_window_geometry(w.window(), &db_clone2, "SpreadsheetWindow");
                            let _ = w.hide();
                        }
                    });
                    // Drag titlebar (C# drag handle 46px, kanan 420px bebas).
                    let w_weak2 = w.as_weak();
                    w.on_move_window(move |dx, dy| {
                        if let Some(w) = w_weak2.upgrade() {
                            let scale = w.window().scale_factor();
                            let pos = w.window().position();
                            let nx = pos.x + (dx * scale) as i32;
                            let ny = pos.y + (dy * scale) as i32;
                            w.window()
                                .set_position(slint::PhysicalPosition::new(nx, ny));
                        }
                    });
                    // Tombol kontrol chrome (min/max) + gaya chrome
                    // awal dari AppWindow (lihat DESIGN_SYSTEM.md §23).
                    let w_weak_min = w.as_weak();
                    w.on_minimize_window(move || {
                        if let Some(w) = w_weak_min.upgrade() {
                            w.window().set_minimized(true);
                        }
                    });
                    let w_weak_max = w.as_weak();
                    w.on_maximize_window(move || {
                        if let Some(w) = w_weak_max.upgrade() {
                            let m = w.window().is_maximized();
                            w.window().set_maximized(!m);
                        }
                    });
                    if let Some(ui) = ui_weak.upgrade() {
                        push_chrome_to_sheet(&w, &ui);
                    }
                    // Spreadsheet guard + draft: teruskan callback window
                    // ke state bersama (sama seperti handler window utama).
                    let state_edit = sheet_state.clone();
                    let db_edit = db_clone.clone();
                    w.on_sheet_cell_edited(move |row, col, orig, val| {
                        let mut st = state_edit.borrow_mut();
                        // Baris dari jendela halaman -> baris absolut.
                        let abs_row = row as usize + st.page_start;
                        if st.record_edit(abs_row, col as usize, orig.as_str(), val.as_str())
                        {
                            persist_sheet_drafts(&db_edit, &st.drafts);
                        }
                    });
                    let state_save = sheet_state.clone();
                    let db_save = db_clone.clone();
                    let w_weak_save = w.as_weak();
                    let ui_weak_save = ui_weak.clone();
                    let tx_save_w = tx_sheet_win.clone();
                    let deadline_save_w = deadline_sheet_win.clone();
                    w.on_sheet_save(move || {
                        if let Some(w) = w_weak_save.upgrade() {
                            let current_grid = grid_from_sheet_win(&w);
                            let mut st = state_save.borrow_mut();
                            // Grid window = satu halaman: gabungkan dulu
                            // ke grid penuh sebelum guard + commit.
                            let page_start = st.page_start;
                            let col_count = st.column_count;
                            let full_display = sheet_display_rows(&st);
                            let merged = merge_page_into_full(
                                &full_display,
                                current_grid,
                                page_start,
                                col_count,
                            );
                            // Mode live: baca data live terbaru DULU
                            // (thread latar), guard + tulis di tick inbox.
                            if st.live {
                                if st.saving_live {
                                    if let Some(ui) = ui_weak_save.upgrade() {
                                        ui.set_toast(slint::SharedString::from(
                                            "Masih menyimpan ke Google Sheets — tunggu sebentar.",
                                        ));
                                    }
                                    return;
                                }
                                st.saving_live = true;
                                w.set_sheet_status_text(slint::SharedString::from(
                                    "Menyimpan ke Google Sheets…",
                                ));
                                *deadline_save_w.borrow_mut() = Some(Instant::now());
                                request_live_save_fetch(
                                    db_save.clone(),
                                    (*tx_save_w).clone(),
                                    merged,
                                );
                                return;
                            }
                            let saved_msg =
                                "✓ Perubahan tersimpan lokal (SQLite) — belum terhubung ke Google Sheets";
                            match run_sheet_save(&mut st, &db_save, merged) {
                                SheetSaveOutcome::Blocked(msg) => {
                                    w.set_sheet_guard_result(slint::SharedString::from(msg));
                                }
                                SheetSaveOutcome::Saved(new_values) => {
                                    w.set_sheet_guard_result(slint::SharedString::from(""));
                                    push_grid_to_sheet_win(&w, &st, &new_values);
                                    w.set_sheet_status_text(slint::SharedString::from(saved_msg));
                                    // Sinkronkan tampilan embedded.
                                    if let Some(ui) = ui_weak_save.upgrade() {
                                        push_grid_to_main(&ui, &st, &new_values);
                                        ui.set_sheet_guard_result(slint::SharedString::from(""));
                                        ui.set_sheet_has_draft(false);
                                        ui.set_sheet_draft_count(0);
                                        ui.set_sheet_status_text(slint::SharedString::from(saved_msg));
                                    }
                                }
                            }
                        }
                    });
                    let state_refresh = sheet_state.clone();
                    let db_refresh = db_clone.clone();
                    let w_weak_refresh = w.as_weak();
                    let ui_weak_refresh = ui_weak.clone();
                    let tx_refresh_w = tx_sheet_win.clone();
                    let deadline_refresh_w = deadline_sheet_win.clone();
                    w.on_sheet_refresh(move || {
                        if let Some(w) = w_weak_refresh.upgrade() {
                            if SheetsConfig::from_db(&db_refresh).is_live_ready() {
                                {
                                    let st = state_refresh.borrow();
                                    if st.saving_live {
                                        if let Some(ui) = ui_weak_refresh.upgrade() {
                                            ui.set_toast(slint::SharedString::from(
                                                "Masih menyimpan ke Google Sheets — tunggu sebentar.",
                                            ));
                                        }
                                        return;
                                    }
                                }
                                w.set_sheet_status_text(slint::SharedString::from(
                                    "Memuat ulang dari Google Sheets…",
                                ));
                                *deadline_refresh_w.borrow_mut() = Some(Instant::now());
                                request_live_fetch(
                                    db_refresh.clone(),
                                    (*tx_refresh_w).clone(),
                                );
                                return;
                            }
                            let mut st = state_refresh.borrow_mut();
                            let (display, applied, remaining) =
                                run_sheet_refresh(&mut st, &db_refresh);
                            let status = sheet_restore_status(applied, &remaining);
                            push_grid_to_sheet_win(&w, &st, &display);
                            let live_drafts = applied + remaining.len();
                            w.set_sheet_has_draft(live_drafts > 0);
                            w.set_sheet_draft_count(live_drafts as i32);
                            w.set_sheet_status_text(slint::SharedString::from(status.clone()));
                            // Sinkronkan tampilan embedded.
                            if let Some(ui) = ui_weak_refresh.upgrade() {
                                push_grid_to_main(&ui, &st, &display);
                                ui.set_sheet_has_draft(live_drafts > 0);
                                ui.set_sheet_draft_count(live_drafts as i32);
                                ui.set_sheet_status_text(slint::SharedString::from(status));
                            }
                        }
                    });
                    // Pindah halaman jendela grid.
                    let state_page = sheet_state.clone();
                    let ui_weak_page = ui_weak.clone();
                    let sheet_page = sheet_cell.clone();
                    w.on_sheet_prev_page(move || {
                        if let Some(ui) = ui_weak_page.upgrade() {
                            let mut st = state_page.borrow_mut();
                            turn_sheet_page(&mut st, &ui, &sheet_page, -1);
                        }
                    });
                    let state_page2 = sheet_state.clone();
                    let ui_weak_page2 = ui_weak.clone();
                    let sheet_page2 = sheet_cell.clone();
                    w.on_sheet_next_page(move || {
                        if let Some(ui) = ui_weak_page2.upgrade() {
                            let mut st = state_page2.borrow_mut();
                            turn_sheet_page(&mut st, &ui, &sheet_page2, 1);
                        }
                    });
                    // Toast window -> toast window utama (sebelum ini
                    // callback toast SpreadsheetWindow tidak di-wire, jadi
                    // semua toast dari komponen spreadsheet di window ini
                    // hilang — termasuk "Spreadsheet tersimpan").
                    let ui_weak_toast = ui_weak.clone();
                    w.on_toast(move |msg| {
                        if let Some(ui) = ui_weak_toast.upgrade() {
                            ui.set_toast(msg);
                        }
                    });
                    // Fill down (Ctrl+D) — baris teratas seleksi -> baris
                    // lain, kolom fokus saja (C# FillDown row-based).
                    let state_fd = sheet_state.clone();
                    let db_fd = db_clone.clone();
                    let w_weak_fd = w.as_weak();
                    let ui_weak_fd = ui_weak.clone();
                    let sheet_fd = sheet_cell.clone();
                    w.on_sheet_fill_down(move || {
                        if let Some(w) = w_weak_fd.upgrade() {
                            let grid = grid_from_sheet_win(&w);
                            let sel = read_bool_model(w.get_sel_rows());
                            let focus = w.get_focus_col() as usize;
                            let edits = sheet_model::fill_down(&grid, focus, &sel, &state_fd.borrow().columns);
                            let mut st = state_fd.borrow_mut();
                            if let Some(ui) = ui_weak_fd.upgrade() {
                                let n = apply_sheet_edits_and_refresh(
                                    &mut st, &db_fd, &ui, &sheet_fd, &grid, &edits,
                                );
                                let msg = if n == 0 {
                                    "Fill down butuh minimal 2 baris terpilih".to_string()
                                } else {
                                    format!("✓ Fill down: {} sel disalin ke bawah", n)
                                };
                                w.set_sheet_status_text(slint::SharedString::from(msg.clone()));
                                ui.set_toast(slint::SharedString::from(msg));
                            }
                        }
                    });
                    // Hapus isi (Delete/Backspace) — sel terpilih di kolom
                    // fokus saja, sel terkunci dilewati.
                    let state_cl = sheet_state.clone();
                    let db_cl = db_clone.clone();
                    let w_weak_cl = w.as_weak();
                    let ui_weak_cl = ui_weak.clone();
                    let sheet_cl = sheet_cell.clone();
                    w.on_sheet_clear_cells(move || {
                        if let Some(w) = w_weak_cl.upgrade() {
                            let grid = grid_from_sheet_win(&w);
                            let sel = read_bool_model(w.get_sel_rows());
                            let focus = w.get_focus_col() as usize;
                            let edits = sheet_model::clear_cells(&grid, focus, &sel, &state_cl.borrow().columns);
                            let mut st = state_cl.borrow_mut();
                            if let Some(ui) = ui_weak_cl.upgrade() {
                                let n = apply_sheet_edits_and_refresh(
                                    &mut st, &db_cl, &ui, &sheet_cl, &grid, &edits,
                                );
                                let letter = st
                                    .columns
                                    .get(focus)
                                    .map(|c| c.letter.as_str())
                                    .unwrap_or("?");
                                let msg = if n == 0 {
                                    format!(
                                        "Tidak ada sel berisi di kolom {} yang terpilih",
                                        letter
                                    )
                                } else {
                                    format!("✓ {} sel di kolom {} dikosongkan", n, letter)
                                };
                                w.set_sheet_status_text(slint::SharedString::from(msg.clone()));
                                ui.set_toast(slint::SharedString::from(msg));
                            }
                        }
                    });
                    // Auto-sum kolom angka pertama dari SELURUH data
                    // (bukan hanya halaman tampil — sebelumnya hardcode).
                    let state_sum = sheet_state.clone();
                    let w_weak_sum = w.as_weak();
                    let ui_weak_sum = ui_weak.clone();
                    w.on_sheet_auto_sum(move || {
                        if let Some(w) = w_weak_sum.upgrade() {
                            let st = state_sum.borrow();
                            let display = sheet_display_rows(&st);
                            let (col, name) = first_number_column(&st);
                            let total = sheet_model::sum_column(&display, col);
                            let msg = format!("∑ Total {}: {} ({} baris)", name, total, display.len());
                            w.set_sheet_status_text(slint::SharedString::from(msg.clone()));
                            if let Some(ui) = ui_weak_sum.upgrade() {
                                ui.set_toast(slint::SharedString::from(msg));
                            }
                        }
                    });
                    // Kalender tanggal: buka di bulan nilai sel (atau
                    // bulan ini bila kosong/bukan tanggal), geser bulan
                    // dengan hari terpilih yang sama (di-clamp).
                    let w_weak_cal = w.as_weak();
                    w.on_sheet_cal_open(move |val| {
                        if let Some(w) = w_weak_cal.upgrade() {
                            let (y, m, d) = sheet_model::parse_iso_date(val.as_str())
                                .unwrap_or_else(sheet_model::today_ymd);
                            push_cal_state_win(&w, y, m, d);
                        }
                    });
                    let w_weak_nav = w.as_weak();
                    w.on_sheet_cal_nav(move |delta| {
                        if let Some(w) = w_weak_nav.upgrade() {
                            let (ny, nm) = sheet_model::shift_month(
                                w.get_cal_year(),
                                w.get_cal_month() as u32,
                                delta,
                            );
                            let sel = w.get_cal_selected_day() as u32;
                            push_cal_state_win(&w, ny, nm, sel);
                        }
                    });
                    // Tambah baris kosong (maks 6).
                    let state_add = sheet_state.clone();
                    let w_weak_add = w.as_weak();
                    let ui_weak_add = ui_weak.clone();
                    let sheet_add = sheet_cell.clone();
                    w.on_sheet_add_row(move || {
                        if let Some(w) = w_weak_add.upgrade() {
                            let grid = grid_from_sheet_win(&w);
                            let mut st = state_add.borrow_mut();
                            if let Some(ui) = ui_weak_add.upgrade() {
                                let n = add_sheet_row(&mut st, &ui, &sheet_add, grid);
                                ui.set_toast(slint::SharedString::from(format!(
                                    "Baris {} ditambahkan",
                                    n
                                )));
                            }
                        }
                    });
                    // Type-to-edit: satu karakter boleh memulai edit bila
                    // bukan karakter kontrol (Enter/Tab/Esc dsb).
                    w.on_sheet_is_typeahead_char(move |text| {
                        text.chars().next().map(|c| !c.is_control()).unwrap_or(false)
                    });
                    // Hit-test kolom + seleksi baris (Rust — alasan sama
                    // seperti tampilan embedded).
                    {
                        let state = sheet_state.clone();
                        w.on_sheet_hit_col(move |x| {
                            let st = state.borrow();
                            sheet_hit_col(x, &st.columns)
                        });
                    }
                    {
                        let w_weak = w.as_weak();
                        w.on_sheet_select_rows(move |r, _c, mode, anchor| {
                            if let Some(w) = w_weak.upgrade() {
                                let cur = read_bool_model(w.get_sel_rows());
                                let sel = sheet_select_rows(
                                    &cur,
                                    r.max(0) as usize,
                                    mode,
                                    anchor.max(0) as usize,
                                );
                                return sheet_model_bool(sel);
                            }
                            sheet_model_bool(Vec::new())
                        });
                    }
                    *opt = Some(w);
                }
            }
            if let Some(w) = opt.as_ref() {
                // Gaya chrome saat ini (bisa berubah selagi window
                // tertutup — dorong lagi tiap buka-ulang).
                if let Some(ui) = ui_weak.upgrade() {
                    push_chrome_to_sheet(w, &ui);
                }
                // Pulihkan posisi/ukuran terakhir dari DB (C#: buka ->
                // pulihkan, Activate() bila sudah terbuka). Posisi di-clamp
                // >= 0: simpanan lama X=-20 (center 1000px di main 960px
                // sebelum clamp) pernah membuat window terbit 20px ke kiri
                // layar; DB asli abeng sendiri X=817 (tidak kena).
                let scale = w.window().scale_factor();
                if let Some((x, y, lw, lh)) =
                    read_window_geometry(&db_clone, "SpreadsheetWindow")
                {
                    let x = x.max(0);
                    let y = y.max(0);
                    w.window().set_position(slint::PhysicalPosition::new(
                        (x as f32 * scale) as i32,
                        (y as f32 * scale) as i32,
                    ));
                    w.window().set_size(slint::PhysicalSize {
                        width: (lw as f32 * scale) as u32,
                        height: (lh as f32 * scale) as u32,
                    });
                } else if let Some(ui) = ui_weak.upgrade() {
                    // Belum ada simpanan: tengah window utama (ukuran
                    // default 1000x600 sudah di .slint).
                    let (cx, cy) = center_over_main(&ui, 1000, 600);
                    w.window()
                        .set_position(slint::PhysicalPosition::new(cx, cy));
                }
                // Isi grid dari state bersama (nilai tampil + nilai asli
                // + status draft) — sinkron dengan tampilan embedded.
                {
                    let st = sheet_state.borrow();
                    let display = sheet_display_rows(&st);
                    push_grid_to_sheet_win(w, &st, &display);
                    w.set_sheet_has_draft(!st.drafts.is_empty());
                    w.set_sheet_draft_count(st.drafts.len() as i32);
                    if !st.drafts.is_empty() {
                        w.set_sheet_status_text(slint::SharedString::from(format!(
                            "Perubahan belum disimpan ({} sel)",
                            st.drafts.len()
                        )));
                    } else {
                        // Status jujur (bukan default .slint): live ->
                        // terhubung, offline -> data lokal + belum
                        // terhubung.
                        let status = if st.live {
                            live_sheet_status(&st, 0, &[])
                        } else {
                            offline_sheet_status(&st)
                        };
                        w.set_sheet_status_text(slint::SharedString::from(status));
                    }
                    w.set_sheet_guard_result(slint::SharedString::from(""));
                }
                // Hide + show = naik ke depan (Slint tidak punya Activate).
                let _ = w.hide();
                let _ = w.show();
                sheet_visible.set(true);
            }
        });
    }

    // ---- Spreadsheet: guard + draft, handler window utama (tampilan
    // embedded). Sinkronkan ke SpreadsheetWindow bila sedang terbuka.
    // ----
    {
        let state = sheet_state.clone();
        let db_clone = db.clone();
        ui.on_sheet_cell_edited(move |row, col, orig, val| {
            let mut st = state.borrow_mut();
            // Baris dari jendela halaman -> baris absolut.
            let abs_row = row as usize + st.page_start;
            if st.record_edit(abs_row, col as usize, orig.as_str(), val.as_str()) {
                persist_sheet_drafts(&db_clone, &st.drafts);
            }
        });
    }
    {
        let state = sheet_state.clone();
        let db_clone = db.clone();
        let ui_weak = ui.as_weak();
        let sheet_cell = sheet_win_cell.clone();
        let tx_save = sheets_tx.clone();
        let deadline_save = sheets_op_deadline.clone();
        ui.on_sheet_save(move || {
            if let Some(ui) = ui_weak.upgrade() {
                let current_grid = grid_from_main(&ui);
                let mut st = state.borrow_mut();
                // Grid window = satu halaman: gabungkan dulu ke grid
                // penuh sebelum guard + commit.
                let page_start = st.page_start;
                let col_count = st.column_count;
                let full_display = sheet_display_rows(&st);
                let merged = merge_page_into_full(
                    &full_display,
                    current_grid,
                    page_start,
                    col_count,
                );
                // Mode live: ANTI-MENCLOK — baca data live terbaru
                // DULU (thread latar), guard + tulis di tick inbox.
                // Simpan lokal tetap sinkron seperti sebelumnya.
                if st.live {
                    if st.saving_live {
                        ui.set_toast(slint::SharedString::from(
                            "Masih menyimpan ke Google Sheets — tunggu sebentar.",
                        ));
                        return;
                    }
                    st.saving_live = true;
                    ui.set_sheet_status_text(slint::SharedString::from(
                        "Menyimpan ke Google Sheets…",
                    ));
                    *deadline_save.borrow_mut() = Some(Instant::now());
                    request_live_save_fetch(
                        db_clone.clone(),
                        (*tx_save).clone(),
                        merged,
                    );
                    return;
                }
                let saved_msg =
                    "✓ Perubahan tersimpan lokal (SQLite) — belum terhubung ke Google Sheets";
                match run_sheet_save(&mut st, &db_clone, merged) {
                    SheetSaveOutcome::Blocked(msg) => {
                        ui.set_sheet_guard_result(slint::SharedString::from(msg));
                    }
                    SheetSaveOutcome::Saved(new_values) => {
                        ui.set_sheet_guard_result(slint::SharedString::from(""));
                        push_grid_to_main(&ui, &st, &new_values);
                        ui.set_sheet_status_text(slint::SharedString::from(saved_msg));
                        if let Some(w) = sheet_cell.borrow().as_ref() {
                            push_grid_to_sheet_win(w, &st, &new_values);
                            w.set_sheet_guard_result(slint::SharedString::from(""));
                            w.set_sheet_has_draft(false);
                            w.set_sheet_draft_count(0);
                            w.set_sheet_status_text(slint::SharedString::from(saved_msg));
                        }
                    }
                }
            }
        });
    }
    {
        let state = sheet_state.clone();
        let db_clone = db.clone();
        let ui_weak = ui.as_weak();
        let sheet_cell = sheet_win_cell.clone();
        let tx_refresh = sheets_tx.clone();
        let deadline_refresh = sheets_op_deadline.clone();
        ui.on_sheet_refresh(move || {
            if let Some(ui) = ui_weak.upgrade() {
                // Bila konfigurasi live lengkap: ambil data live terbaru
                // di thread latar (hasil diterapkan tick inbox) — snapshot
                // lokal saja tidak cukup (ANTI-MENCLOK). Tanpa konfigurasi:
                // muat ulang lokal seperti sebelumnya.
                if SheetsConfig::from_db(&db_clone).is_live_ready() {
                    {
                        let st = state.borrow();
                        if st.saving_live {
                            ui.set_toast(slint::SharedString::from(
                                "Masih menyimpan ke Google Sheets — tunggu sebentar.",
                            ));
                            return;
                        }
                    }
                    ui.set_sheet_status_text(slint::SharedString::from(
                        "Memuat ulang dari Google Sheets…",
                    ));
                    *deadline_refresh.borrow_mut() = Some(Instant::now());
                    request_live_fetch(db_clone.clone(), (*tx_refresh).clone());
                    return;
                }
                let mut st = state.borrow_mut();
                let (display, applied, remaining) = run_sheet_refresh(&mut st, &db_clone);
                let status = sheet_restore_status(applied, &remaining);
                push_grid_to_main(&ui, &st, &display);
                let live_drafts = applied + remaining.len();
                ui.set_sheet_has_draft(live_drafts > 0);
                ui.set_sheet_draft_count(live_drafts as i32);
                ui.set_sheet_status_text(slint::SharedString::from(status.clone()));
                if let Some(w) = sheet_cell.borrow().as_ref() {
                    push_grid_to_sheet_win(w, &st, &display);
                    w.set_sheet_has_draft(live_drafts > 0);
                    w.set_sheet_draft_count(live_drafts as i32);
                    w.set_sheet_status_text(slint::SharedString::from(status));
                }
            }
        });
    }

    // ---- Spreadsheet: pindah halaman jendela grid (tampilan embedded).
    {
        let state = sheet_state.clone();
        let ui_weak = ui.as_weak();
        let sheet_cell = sheet_win_cell.clone();
        ui.on_sheet_prev_page(move || {
            if let Some(ui) = ui_weak.upgrade() {
                let mut st = state.borrow_mut();
                turn_sheet_page(&mut st, &ui, &sheet_cell, -1);
            }
        });
    }
    {
        let state = sheet_state.clone();
        let ui_weak = ui.as_weak();
        let sheet_cell = sheet_win_cell.clone();
        ui.on_sheet_next_page(move || {
            if let Some(ui) = ui_weak.upgrade() {
                let mut st = state.borrow_mut();
                turn_sheet_page(&mut st, &ui, &sheet_cell, 1);
            }
        });
    }

    // ---- Spreadsheet beneran: fill-down / hapus / auto-sum / kalender,
    // handler tampilan embedded (sinkron ke SpreadsheetWindow bila terbuka).
    {
        let state = sheet_state.clone();
        let db_clone = db.clone();
        let ui_weak = ui.as_weak();
        let sheet_cell = sheet_win_cell.clone();
        ui.on_sheet_fill_down(move || {
            if let Some(ui) = ui_weak.upgrade() {
                let grid = grid_from_main(&ui);
                let sel = read_bool_model(ui.get_sheet_sel_rows());
                let focus = ui.get_sheet_focus_col() as usize;
                let edits = sheet_model::fill_down(&grid, focus, &sel, &state.borrow().columns);
                let mut st = state.borrow_mut();
                let n = apply_sheet_edits_and_refresh(
                    &mut st, &db_clone, &ui, &sheet_cell, &grid, &edits,
                );
                let msg = if n == 0 {
                    "Fill down butuh minimal 2 baris terpilih".to_string()
                } else {
                    format!("✓ Fill down: {} sel disalin ke bawah", n)
                };
                ui.set_sheet_status_text(slint::SharedString::from(msg.clone()));
                ui.set_toast(slint::SharedString::from(msg));
            }
        });
    }
    {
        let state = sheet_state.clone();
        let db_clone = db.clone();
        let ui_weak = ui.as_weak();
        let sheet_cell = sheet_win_cell.clone();
        ui.on_sheet_clear_cells(move || {
            if let Some(ui) = ui_weak.upgrade() {
                let grid = grid_from_main(&ui);
                let sel = read_bool_model(ui.get_sheet_sel_rows());
                let focus = ui.get_sheet_focus_col() as usize;
                let edits = sheet_model::clear_cells(&grid, focus, &sel, &state.borrow().columns);
                let mut st = state.borrow_mut();
                let n = apply_sheet_edits_and_refresh(
                    &mut st, &db_clone, &ui, &sheet_cell, &grid, &edits,
                );
                let letter = st
                    .columns
                    .get(focus)
                    .map(|c| c.letter.as_str())
                    .unwrap_or("?");
                let msg = if n == 0 {
                    format!("Tidak ada sel berisi di kolom {} yang terpilih", letter)
                } else {
                    format!("✓ {} sel di kolom {} dikosongkan", n, letter)
                };
                ui.set_sheet_status_text(slint::SharedString::from(msg.clone()));
                ui.set_toast(slint::SharedString::from(msg));
            }
        });
    }
    {
        let state = sheet_state.clone();
        let ui_weak = ui.as_weak();
        ui.on_sheet_auto_sum(move || {
            if let Some(ui) = ui_weak.upgrade() {
                let st = state.borrow();
                let display = sheet_display_rows(&st);
                let (col, name) = first_number_column(&st);
                let total = sheet_model::sum_column(&display, col);
                let msg = format!("∑ Total {}: {} ({} baris)", name, total, display.len());
                ui.set_sheet_status_text(slint::SharedString::from(msg.clone()));
                ui.set_toast(slint::SharedString::from(msg));
            }
        });
    }
    {
        let ui_weak = ui.as_weak();
        ui.on_sheet_cal_open(move |val| {
            if let Some(ui) = ui_weak.upgrade() {
                let (y, m, d) = sheet_model::parse_iso_date(val.as_str())
                    .unwrap_or_else(sheet_model::today_ymd);
                push_cal_state_main(&ui, y, m, d);
            }
        });
    }
    {
        let ui_weak = ui.as_weak();
        ui.on_sheet_cal_nav(move |delta| {
            if let Some(ui) = ui_weak.upgrade() {
                let (ny, nm) = sheet_model::shift_month(
                    ui.get_sheet_cal_year(),
                    ui.get_sheet_cal_month() as u32,
                    delta,
                );
                let sel = ui.get_sheet_cal_selected_day() as u32;
                push_cal_state_main(&ui, ny, nm, sel);
            }
        });
    }
    {
        let state = sheet_state.clone();
        let ui_weak = ui.as_weak();
        let sheet_cell = sheet_win_cell.clone();
        ui.on_sheet_add_row(move || {
            if let Some(ui) = ui_weak.upgrade() {
                let grid = grid_from_main(&ui);
                let mut st = state.borrow_mut();
                let n = add_sheet_row(&mut st, &ui, &sheet_cell, grid);
                ui.set_toast(slint::SharedString::from(format!(
                    "Baris {} ditambahkan",
                    n
                )));
            }
        });
    }
    {
        ui.on_sheet_is_typeahead_char(move |text| {
            text.chars().next().map(|c| !c.is_control()).unwrap_or(false)
        });
    }

    // ---- Spreadsheet: hit-test kolom + seleksi baris (dihitung Rust —
    // Slint 1.19 tidak punya `for` di dalam fungsi, jadi .slint hanya
    // memanggil callback ini).
    {
        let state = sheet_state.clone();
        ui.on_sheet_hit_col(move |x| {
            let st = state.borrow();
            sheet_hit_col(x, &st.columns)
        });
    }
    {
        let ui_weak = ui.as_weak();
        ui.on_sheet_select_rows(move |r, _c, mode, anchor| {
            if let Some(ui) = ui_weak.upgrade() {
                let cur = read_bool_model(ui.get_sheet_sel_rows());
                let sel = sheet_select_rows(
                    &cur,
                    r.max(0) as usize,
                    mode,
                    anchor.max(0) as usize,
                );
                return sheet_model_bool(sel);
            }
            sheet_model_bool(Vec::new())
        });
    }

    {
        let card_cell = card_win_cell.clone();
        // Sama seperti sheet: buka-ulang setelah tutup selalu buat
        // window baru (hide->show reuse tidak andal di Linux).
        let card_visible = std::rc::Rc::new(std::cell::Cell::new(false));
        // Untuk segmen panah split button Comment di detail CardList:
        // buka CommentWindow (state dibagi — lihat ensure/show di atas).
        let comment_cell = comment_win_cell.clone();
        let comment_vis = comment_visible.clone();
        let comment_src = comment_source.clone();
        let edited_descs_cw = edited_descs.clone();
        let db_cw = db.clone();
        let card_store_cw = trello_card_store.clone();
        let drag_state_cw = trello_drag_state.clone();
        let ui_weak = ui.as_weak();
        ui.on_open_new_card_window(move |cat| {
            let cat_str = cat.as_str().to_string();
            let mut opt = card_cell.borrow_mut();
            if !card_visible.get() {
                *opt = None;
            }
            if opt.is_none() {
                if let Ok(w) = CardListWindow::new() {
                    let w_weak = w.as_weak();
                    let vis_close = card_visible.clone();
                    let ui_weak_close = ui_weak.clone();
                    w.on_close_window(move || {
                        vis_close.set(false);
                        // Reset kategori window: tanpanya
                        // trello-window-cat tetap menunjuk kategori
                        // terakhir yang dibuka, dan auto-refresh
                        // berkala (spawn_trello_sync) lalu menimpa
                        // list-titles embedded dengan kartu kategori
                        // itu — daftar terlihat "melompat" ke kategori
                        // lain saat user sedang di tab lain (tertangkap
                        // saat polish: tab SUSULAN menampilkan 3 kartu
                        // EDITING). Esc sudah mereset ini (§ Esc
                        // TRELLO-WINDOW); tutup via klik-kanan/× belum.
                        if let Some(ui) = ui_weak_close.upgrade() {
                            ui.set_trello_window_cat(
                                slint::SharedString::from(""),
                            );
                        }
                        if let Some(w) = w_weak.upgrade() {
                            let _ = w.hide();
                        }
                    });
                    // Markdown (deskripsi & komentar): parse + toolbar
                    // editor + buka link + simpan deskripsi — handler
                    // yang sama dengan AppWindow (simpan memakai helper
                    // save_trello_desc + segarkan salinan card-desc).
                    w.on_parse_md(|text, width| md_parse_model(text, width));
                    w.on_md_insert(|kind, text, cursor, anchor| {
                        slint::SharedString::from(markdown::md_insert(
                            kind.as_str(),
                            text.as_str(),
                            cursor,
                            anchor,
                        ))
                    });
                    let ui_weak_url = ui_weak.clone();
                    w.on_open_url(move |url| {
                        if let Err(e) = platform::open_url(&url) {
                            if let Some(ui) = ui_weak_url.upgrade() {
                                ui.set_toast(slint::SharedString::from(e));
                            }
                        }
                    });
                    // Drag reorder kartu (batch13, C# EditingCardListView):
                    // begin = snapshot urutan sebelum drag (JANGAN
                    // normalisasi); preview = pulihkan snapshot, hitung
                    // indeks baru ala C# (MoveCardToDropTarget), pindah
                    // di store + model, kembalikan indeks baru ke Slint
                    // (placeholder/ghost/garis drop); drop = PUT pos ke
                    // API di thread, gagal → pulihkan snapshot + toast;
                    // cancel/Esc = pulihkan snapshot.
                    {
                        let card_store_begin = card_store_cw.clone();
                        let drag_state_begin = drag_state_cw.clone();
                        w.on_card_drag_begin(move |cat, idx| {
                            let Some(cat_idx) = trello_cat_index(cat.as_str()) else {
                                return;
                            };
                            let Ok(store) = card_store_begin.lock() else {
                                return;
                            };
                            let Some(cards) = store.get(cat_idx) else {
                                return;
                            };
                            let Some(card) = cards.get(idx.max(0) as usize) else {
                                return;
                            };
                            if let Ok(mut d) = drag_state_begin.lock() {
                                d.active = true;
                                d.category = cat.to_string();
                                d.snapshot = cards.clone();
                                d.dragged_id = card.id.clone();
                            }
                        });
                    }
                    {
                        let card_store_preview = card_store_cw.clone();
                        let drag_state_preview = drag_state_cw.clone();
                        let ui_weak_preview = ui_weak.clone();
                        let card_cell_preview = card_cell.clone();
                        w.on_card_drag_preview(move |cat, orig, target, before| {
                            let Some(cat_idx) = trello_cat_index(cat.as_str()) else {
                                return orig;
                            };
                            let orig = orig.max(0) as usize;
                            let target = target.max(0) as usize;
                            let Ok(d) = drag_state_preview.lock() else {
                                return orig as i32;
                            };
                            let snapshot = d.snapshot.clone();
                            let dragged_id = d.dragged_id.clone();
                            drop(d);
                            if snapshot.is_empty() {
                                // Begin tidak pernah jalan (store kosong
                                // saat drag mulai) — jangan sentuh store.
                                return orig as i32;
                            }
                            let Some(new_index) = trello_api::drag_new_index(
                                orig,
                                target,
                                before,
                                snapshot.len(),
                            ) else {
                                // Tidak ada perpindahan → kembalikan
                                // ke snapshot (pratinjau sempat geser).
                                if let Some(ui) = ui_weak_preview.upgrade() {
                                    let win = card_cell_preview.borrow();
                                    restore_trello_drag_snapshot(
                                        &ui,
                                        win.as_ref(),
                                        &card_store_preview,
                                        cat_idx,
                                        snapshot,
                                        &dragged_id,
                                        orig,
                                    );
                                }
                                return orig as i32;
                            };
                            // Pindah di store (dari snapshot) + model.
                            if let Ok(mut store) = card_store_preview.lock() {
                                if let Some(cards) = store.get_mut(cat_idx) {
                                    let mut moved = snapshot.clone();
                                    let item = moved.remove(orig);
                                    moved.insert(new_index, item);
                                    let cur =
                                        cards.iter().position(|c| c.id == dragged_id);
                                    *cards = moved;
                                    if let Some(cur) = cur {
                                        if cur != new_index {
                                            if let Some(ui) = ui_weak_preview.upgrade() {
                                                let win = card_cell_preview.borrow();
                                                apply_card_move(
                                                    &ui,
                                                    win.as_ref(),
                                                    cat_idx,
                                                    cur,
                                                    new_index,
                                                );
                                            }
                                        }
                                    }
                                }
                            }
                            new_index as i32
                        });
                    }
                    {
                        let card_store_drop = card_store_cw.clone();
                        let drag_state_drop = drag_state_cw.clone();
                        let ui_weak_drop = ui_weak.clone();
                        let card_cell_drop = card_cell.clone();
                        let w_weak_drop = w.as_weak();
                        w.on_card_drag_drop(move |cat, orig, target, before| {
                            let Some(cat_idx) = trello_cat_index(cat.as_str()) else {
                                return;
                            };
                            let orig = orig.max(0) as usize;
                            let target = target.max(0) as usize;
                            let Ok(d) = drag_state_drop.lock() else {
                                return;
                            };
                            let snapshot = d.snapshot.clone();
                            let dragged_id = d.dragged_id.clone();
                            drop(d);
                            if snapshot.is_empty() {
                                // Begin tidak pernah jalan — jangan sentuh
                                // store; bersihkan state saja.
                                if let Ok(mut d) = drag_state_drop.lock() {
                                    d.active = false;
                                }
                                return;
                            }
                            let Some(new_index) = trello_api::drag_new_index(
                                orig,
                                target,
                                before,
                                snapshot.len(),
                            ) else {
                                // Tidak pindah → pulihkan snapshot.
                                if let Some(ui) = ui_weak_drop.upgrade() {
                                    let win = card_cell_drop.borrow();
                                    restore_trello_drag_snapshot(
                                        &ui,
                                        win.as_ref(),
                                        &card_store_drop,
                                        cat_idx,
                                        snapshot,
                                        &dragged_id,
                                        orig,
                                    );
                                }
                                if let Ok(mut d) = drag_state_drop.lock() {
                                    d.active = false;
                                    d.snapshot.clear();
                                    d.dragged_id.clear();
                                }
                                return;
                            };
                            // Pindah di store + model, hitung pos baru
                            // dari tetangga SETELAH pindah (C#).
                            let mut moved = snapshot.clone();
                            let item = moved.remove(orig);
                            moved.insert(new_index, item);
                            let prev = if new_index == 0 {
                                None
                            } else {
                                moved.get(new_index - 1).and_then(|c| c.pos)
                            };
                            let next =
                                moved.get(new_index + 1).and_then(|c| c.pos);
                            let new_pos = trello_api::compute_new_pos(prev, next);
                            let card_id = moved[new_index].id.clone();
                            moved[new_index].pos = Some(new_pos);
                            if let Ok(mut store) = card_store_drop.lock() {
                                if let Some(cards) = store.get_mut(cat_idx) {
                                    let cur =
                                        cards.iter().position(|c| c.id == dragged_id);
                                    *cards = moved;
                                    if let Some(cur) = cur {
                                        if cur != new_index {
                                            if let Some(ui) = ui_weak_drop.upgrade() {
                                                let win = card_cell_drop.borrow();
                                                apply_card_move(
                                                    &ui,
                                                    win.as_ref(),
                                                    cat_idx,
                                                    cur,
                                                    new_index,
                                                );
                                            }
                                        }
                                    }
                                }
                            }
                            // PUT pos ke API di thread (jangan blokir
                            // UI). Drag tetap "aktif" sampai PUT selesai
                            // supaya auto-refresh tidak menimpa urutan
                            // baru; gagal → pulihkan snapshot + toast.
                            let Some(ui) = ui_weak_drop.upgrade() else {
                                return;
                            };
                            let base_url = ui.get_trello_base_url().to_string();
                            let api_key = ui.get_trello_api_key().to_string();
                            let token = ui.get_trello_token().to_string();
                            let card_store_put = card_store_drop.clone();
                            let drag_state_put = drag_state_drop.clone();
                            let ui_weak_put = ui_weak_drop.clone();
                            let w_weak_put = w_weak_drop.clone();
                            std::thread::spawn(move || {
                                let res =
                                    trello_api::TrelloApiService::update_card_pos(
                                        &base_url, &api_key, &token, &card_id, new_pos,
                                    );
                                match res {
                                    Ok(()) => {
                                        if let Ok(mut d) = drag_state_put.lock() {
                                            d.active = false;
                                            d.snapshot.clear();
                                            d.dragged_id.clear();
                                        }
                                    }
                                    Err(e) => {
                                        eprintln!(
                                            "[trello] simpan pos gagal: {}",
                                            e
                                        );
                                        // Kembalikan snapshot ke store
                                        // dulu (sumber kebenaran), lalu
                                        // model + toast di event loop.
                                        let mut restored = false;
                                        if let Ok(mut store) = card_store_put.lock()
                                        {
                                            if let Some(cards) =
                                                store.get_mut(cat_idx)
                                            {
                                                let cur = cards
                                                    .iter()
                                                    .position(|c| c.id == dragged_id);
                                                *cards = snapshot;
                                                restored = cur.is_some();
                                                if let Some(cur) = cur {
                                                    if cur != orig {
                                                        let _ = ui_weak_put
                                                            .upgrade_in_event_loop(
                                                                move |ui| {
                                                                    // Weak window (Send) di-upgrade
                                                                    // di event loop — Rc cell
                                                                    // tidak bisa ke thread.
                                                                    let win =
                                                                        w_weak_put.upgrade();
                                                                    apply_card_move(
                                                                        &ui,
                                                                        win.as_ref(),
                                                                        cat_idx,
                                                                        cur,
                                                                        orig,
                                                                    );
                                                                    ui.set_toast(
                                                                        slint::SharedString::from(
                                                                            "Gagal menyimpan posisi kartu ke Trello — urutan dikembalikan",
                                                                        ),
                                                                    );
                                                                },
                                                            );
                                                    } else {
                                                        let _ = ui_weak_put
                                                            .upgrade_in_event_loop(
                                                                move |ui| {
                                                                    ui.set_toast(
                                                                        slint::SharedString::from(
                                                                            "Gagal menyimpan posisi kartu ke Trello — urutan dikembalikan",
                                                                        ),
                                                                    );
                                                                },
                                                            );
                                                    }
                                                }
                                            }
                                        }
                                        if !restored {
                                            let _ = ui_weak_put
                                                .upgrade_in_event_loop(move |ui| {
                                                    ui.set_toast(
                                                        slint::SharedString::from(
                                                            "Gagal menyimpan posisi kartu ke Trello — urutan dikembalikan",
                                                        ),
                                                    );
                                                });
                                        }
                                        if let Ok(mut d) = drag_state_put.lock() {
                                            d.active = false;
                                            d.snapshot.clear();
                                            d.dragged_id.clear();
                                        }
                                    }
                                }
                            });
                        });
                    }
                    {
                        let card_store_cancel = card_store_cw.clone();
                        let drag_state_cancel = drag_state_cw.clone();
                        let ui_weak_cancel = ui_weak.clone();
                        let card_cell_cancel = card_cell.clone();
                        w.on_card_drag_cancel(move |cat| {
                            let Some(cat_idx) = trello_cat_index(cat.as_str()) else {
                                return;
                            };
                            let Ok(d) = drag_state_cancel.lock() else {
                                return;
                            };
                            let snapshot = d.snapshot.clone();
                            let dragged_id = d.dragged_id.clone();
                            let orig = d
                                .snapshot
                                .iter()
                                .position(|c| c.id == d.dragged_id)
                                .unwrap_or(0);
                            drop(d);
                            if snapshot.is_empty() {
                                if let Ok(mut d) = drag_state_cancel.lock() {
                                    d.active = false;
                                }
                                return;
                            }
                            if let Some(ui) = ui_weak_cancel.upgrade() {
                                let win = card_cell_cancel.borrow();
                                restore_trello_drag_snapshot(
                                    &ui,
                                    win.as_ref(),
                                    &card_store_cancel,
                                    cat_idx,
                                    snapshot,
                                    &dragged_id,
                                    orig,
                                );
                            }
                            if let Ok(mut d) = drag_state_cancel.lock() {
                                d.active = false;
                                d.snapshot.clear();
                                d.dragged_id.clear();
                            }
                        });
                    }
                    {
                        let ui_weak_save = ui_weak.clone();
                        let edited_descs_save = edited_descs_cw.clone();
                        let db_save = db_cw.clone();
                        let w_weak_save = w.as_weak();
                        w.on_save_desc(move |text| {
                            let Some(ui) = ui_weak_save.upgrade() else {
                                return;
                            };
                            let Some(card) = w_weak_save.upgrade() else {
                                return;
                            };
                            let cat = card.get_category().to_string();
                            let idx = card.get_selected_idx() as usize;
                            let (display_key, real_id) = save_trello_desc(
                                &ui,
                                &edited_descs_save,
                                &cat,
                                idx,
                                text.clone(),
                            );
                            if let Some(card_id) = real_id {
                                if let Some(display_key) = display_key {
                                    spawn_trello_desc_put(
                                        ui_weak_save.clone(),
                                        db_save.clone(),
                                        ui.get_trello_base_url().to_string(),
                                        ui.get_trello_api_key().to_string(),
                                        ui.get_trello_token().to_string(),
                                        card_id,
                                        display_key,
                                        text.to_string(),
                                    );
                                }
                            } else if let Some(display_key) = display_key {
                                if let Some(ref db_mutex) = db_save {
                                    if let Ok(mut g) = db_mutex.lock() {
                                        let _ = g.set(
                                            &format!(
                                                "Trello.DescOverride.{}",
                                                display_key
                                            ),
                                            text.as_str(),
                                            "String",
                                        );
                                    }
                                }
                                ui.set_toast(slint::SharedString::from(
                                    "Deskripsi disimpan (lokal saja)",
                                ));
                            }
                            // Segarkan salinan card-desc + card-subs
                            // window dari model AppWindow (sudah
                            // ter-update helper).
                            let (desc_model, subs_model) = match cat.as_str() {
                                "REVISION" => {
                                    (ui.get_revision_desc(), ui.get_revision_subs())
                                }
                                "LATE" => (ui.get_late_desc(), ui.get_late_subs()),
                                _ => (ui.get_editing_desc(), ui.get_editing_subs()),
                            };
                            card.set_card_desc(desc_model);
                            card.set_card_subs(subs_model);
                        });
                    }
                    // ---- Komentar Trello nyata (trello2, item 4) —
                    // sama seperti AppWindow, tapi target model milik
                    // window ini (detail-api-comments).
                    {
                        let ui_weak_load = ui_weak.clone();
                        let w_weak_load = w.as_weak();
                        w.on_load_comments(move |card_id| {
                            let Some(ui) = ui_weak_load.upgrade() else {
                                return;
                            };
                            let Some(card) = w_weak_load.upgrade() else {
                                return;
                            };
                            card.set_detail_comments_note(slint::SharedString::from(
                                "Memuat komentar…",
                            ));
                            card.set_detail_api_comments(slint::ModelRc::new(
                                slint::VecModel::from(Vec::<ApiComment>::new()),
                            ));
                            let base_url = ui.get_trello_base_url().to_string();
                            let api_key = ui.get_trello_api_key().to_string();
                            let token = ui.get_trello_token().to_string();
                            let card_id = card_id.to_string();
                            let w_weak_fetch = w_weak_load.clone();
                            std::thread::spawn(move || {
                                let res = fetch_trello_comments_mapped(
                                    &base_url, &api_key, &token, &card_id,
                                );
                                let card_id_check = card_id.clone();
                                let _ = w_weak_fetch.upgrade_in_event_loop(move |w| {
                                    let idx = w.get_selected_idx() as usize;
                                    let ids = w.get_card_api_ids();
                                    let cur = if idx < ids.row_count() {
                                        ids.row_data(idx).unwrap_or_default().to_string()
                                    } else {
                                        String::new()
                                    };
                                    if cur != card_id_check {
                                        return;
                                    }
                                    match res {
                                        Ok(list) => {
                                            w.set_detail_api_comments(slint::ModelRc::new(
                                                slint::VecModel::from(list),
                                            ));
                                            w.set_detail_comments_note(
                                                slint::SharedString::from(""),
                                            );
                                        }
                                        Err(e) => {
                                            eprintln!("[trello] fetch_comments gagal: {}", e);
                                            w.set_detail_comments_note(
                                                slint::SharedString::from(
                                                    "Komentar Trello tidak bisa dimuat (server tidak mendukung)",
                                                ),
                                            );
                                        }
                                    }
                                });
                            });
                        });
                    }
                    {
                        let ui_weak_post = ui_weak.clone();
                        let w_weak_post = w.as_weak();
                        w.on_comment_posted(move |text| {
                            let Some(ui) = ui_weak_post.upgrade() else {
                                return;
                            };
                            let Some(card) = w_weak_post.upgrade() else {
                                return;
                            };
                            let idx = card.get_selected_idx() as usize;
                            let ids = card.get_card_api_ids();
                            if idx >= ids.row_count() {
                                return;
                            }
                            let Some(card_id) = ids
                                .row_data(idx)
                                .map(|s| s.to_string())
                                .filter(|s| !s.is_empty())
                            else {
                                return;
                            };
                            spawn_trello_comment_post(
                                ui_weak_post.clone(),
                                ui.get_trello_base_url().to_string(),
                                ui.get_trello_api_key().to_string(),
                                ui.get_trello_token().to_string(),
                                card_id,
                                text.to_string(),
                            );
                        });
                    }
                    // Tombol kontrol chrome (min/max) + drag (titlebar
                    // kustom / strip headless) + gaya chrome awal dari
                    // AppWindow (lihat DESIGN_SYSTEM.md §23).
                    let w_weak_min = w.as_weak();
                    w.on_minimize_window(move || {
                        if let Some(w) = w_weak_min.upgrade() {
                            w.window().set_minimized(true);
                        }
                    });
                    let w_weak_max = w.as_weak();
                    w.on_maximize_window(move || {
                        if let Some(w) = w_weak_max.upgrade() {
                            let m = w.window().is_maximized();
                            w.window().set_maximized(!m);
                        }
                    });
                    let w_weak_move = w.as_weak();
                    w.on_move_window(move |dx, dy| {
                        if let Some(w) = w_weak_move.upgrade() {
                            let scale = w.window().scale_factor();
                            let pos = w.window().position();
                            w.window().set_position(slint::PhysicalPosition::new(
                                pos.x + (dx * scale) as i32,
                                pos.y + (dy * scale) as i32,
                            ));
                        }
                    });
                    if let Some(ui) = ui_weak.upgrade() {
                        push_chrome_to_cardlist(&w, &ui);
                    }
                    // Segmen panah split button Comment di detail
                    // kartu: buka komentar kartu terpilih di
                    // CommentWindow (C# OnOpenCommentWindowClicked).
                    let comment_cell_cw = comment_cell.clone();
                    let comment_vis_cw = comment_vis.clone();
                    let comment_src_cw = comment_src.clone();
                    let ui_weak_cw = ui_weak.clone();
                    let card_cell_cw = card_cell.clone();
                    let card_weak_cw = w.as_weak();
                    w.on_open_comment_window(move || {
                        let Some(card) = card_weak_cw.upgrade() else {
                            return;
                        };
                        let Some(ui) = ui_weak_cw.upgrade() else {
                            return;
                        };
                        ensure_comment_window(
                            &comment_cell_cw,
                            &comment_vis_cw,
                            &comment_src_cw,
                            &ui_weak_cw,
                            &card_cell_cw,
                        );
                        comment_src_cw.set(1);
                        let idx = card.get_selected_idx() as usize;
                        let titles = card.get_card_titles();
                        let title = if idx < titles.row_count() {
                            titles.row_data(idx).unwrap_or_default()
                        } else {
                            slint::SharedString::from("")
                        };
                        let dues = card.get_card_due();
                        let date = if idx < dues.row_count() {
                            dues.row_data(idx).unwrap_or_default()
                        } else {
                            slint::SharedString::from("")
                        };
                        let api_ids = card.get_card_api_ids();
                        let card_id = if idx < api_ids.row_count() {
                            api_ids.row_data(idx).unwrap_or_default()
                        } else {
                            slint::SharedString::from("")
                        };
                        show_comment_window(
                            &comment_cell_cw,
                            &comment_vis_cw,
                            &ui,
                            title,
                            date,
                            ui.get_app_user_name(),
                            ui.get_app_user_initial(),
                            card.get_detail_added_count(),
                            card.get_detail_draft_1(),
                            card.get_detail_draft_2(),
                            card.get_detail_draft_3(),
                            card_id,
                        );
                    });
                    *opt = Some(w);
                }
            }
            if let Some(w) = opt.as_ref() {
                // Gaya chrome saat ini (bisa berubah selagi window
                // tertutup — dorong lagi tiap buka-ulang).
                if let Some(ui) = ui_weak.upgrade() {
                    push_chrome_to_cardlist(w, &ui);
                }
                w.set_category(slint::SharedString::from(cat_str.clone()));
                if let Some(main_ui) = ui_weak.upgrade() {
                    if cat_str == "EDITING" {
                        w.set_category_accent(slint::Color::from_rgb_u8(59, 130, 246));
                        w.set_card_titles(main_ui.get_editing_titles());
                        w.set_card_subs(main_ui.get_editing_subs());
                        w.set_card_due(main_ui.get_editing_due());
                        w.set_card_done(main_ui.get_editing_done());
                        w.set_card_desc(main_ui.get_editing_desc());
                        w.set_card_ids(main_ui.get_editing_ids());
                        w.set_card_api_ids(main_ui.get_editing_card_ids());
                        w.set_card_urls(main_ui.get_editing_urls());
                        w.set_card_label1(main_ui.get_editing_label1());
                        w.set_card_label2(main_ui.get_editing_label2());
                        w.set_card_atts(main_ui.get_editing_atts());
                    } else if cat_str == "REVISION" {
                        w.set_category_accent(slint::Color::from_rgb_u8(245, 158, 11));
                        w.set_card_titles(main_ui.get_revision_titles());
                        w.set_card_subs(main_ui.get_revision_subs());
                        w.set_card_due(main_ui.get_revision_due());
                        w.set_card_done(main_ui.get_revision_done());
                        w.set_card_desc(main_ui.get_revision_desc());
                        w.set_card_ids(main_ui.get_revision_ids());
                        w.set_card_api_ids(main_ui.get_revision_card_ids());
                        w.set_card_urls(main_ui.get_revision_urls());
                        w.set_card_label1(main_ui.get_revision_label1());
                        w.set_card_label2(main_ui.get_revision_label2());
                        w.set_card_atts(main_ui.get_revision_atts());
                    } else {
                        w.set_category_accent(slint::Color::from_rgb_u8(239, 68, 68));
                        w.set_card_titles(main_ui.get_late_titles());
                        w.set_card_subs(main_ui.get_late_subs());
                        w.set_card_due(main_ui.get_late_due());
                        w.set_card_done(main_ui.get_late_done());
                        w.set_card_desc(main_ui.get_late_desc());
                        w.set_card_ids(main_ui.get_late_ids());
                        w.set_card_api_ids(main_ui.get_late_card_ids());
                        w.set_card_urls(main_ui.get_late_urls());
                        w.set_card_label1(main_ui.get_late_label1());
                        w.set_card_label2(main_ui.get_late_label2());
                        w.set_card_atts(main_ui.get_late_atts());
                    }
                    w.set_user_name(main_ui.get_app_user_name());
                    w.set_user_initial(main_ui.get_app_user_initial());
                }
                // Tengah window utama (C# CenterScreen; 450x600
                // sesuai ukuran CardListWindow di .slint).
                if let Some(main_ui) = ui_weak.upgrade() {
                    let (cx, cy) = center_over_main(&main_ui, 450, 600);
                    w.window()
                        .set_position(slint::PhysicalPosition::new(cx, cy));
                }
                // Hide + show = naik ke depan (Slint tidak punya
                // Activate). show() saja tidak andal di sini.
                let _ = w.hide();
                let _ = w.show();
                card_visible.set(true);
            }
        });
    }

    // ---- CommentWindow: komentar kartu di window OS terpisah ----
    // Segmen panah (▸) split button Comment di detail kartu (C#
    // OnOpenCommentWindowClicked — muat komentar kartu yang diklik,
    // buka window, tutup panel Comments inline).
    {
        let comment_cell = comment_win_cell.clone();
        let comment_vis = comment_visible.clone();
        let comment_src = comment_source.clone();
        let card_cell = card_win_cell.clone();
        let ui_weak = ui.as_weak();
        ui.on_open_comment_window(move || {
            let Some(ui) = ui_weak.upgrade() else {
                return;
            };
            ensure_comment_window(
                &comment_cell,
                &comment_vis,
                &comment_src,
                &ui_weak,
                &card_cell,
            );
            comment_src.set(0);
            let title = ui.get_selected_card();
            let idx = ui.get_selected_index() as usize;
            let date = if ui.get_selected_is_manual() {
                slint::SharedString::from("—")
            } else {
                let dues = ui.get_list_due();
                if idx < dues.row_count() {
                    dues.row_data(idx).unwrap_or_default()
                } else {
                    slint::SharedString::from("")
                }
            };
            show_comment_window(
                &comment_cell,
                &comment_vis,
                &ui,
                title,
                date,
                ui.get_app_user_name(),
                ui.get_app_user_initial(),
                ui.get_detail_added_count(),
                ui.get_detail_draft_1(),
                ui.get_detail_draft_2(),
                ui.get_detail_draft_3(),
                trello_active_card_id(&ui)
                    .map(slint::SharedString::from)
                    .unwrap_or_default(),
            );
            // C#: tutup panel Comments inline saat window dibuka.
            if ui.get_detail_panel() == "comments" {
                ui.set_detail_panel(slint::SharedString::from(""));
            }
        });
    }

    // ---- Dynamic Bar (floating mini-bar) — window OS. ----
    {
        let cell = bar_win_cell.clone();
        let vis = bar_visible.clone();
        let ui_weak = ui.as_weak();
        let store = bar_store.clone();
        let db_clone = db.clone();
        let pet_last_drag = pet_last_drag.clone();
        let pet_runtime = pet_runtime.clone();
        ui.on_open_dynamic_bar(move || {
            open_dynamic_bar_window(
                &cell,
                &vis,
                &ui_weak,
                &store,
                &db_clone,
                &pet_last_drag,
                &pet_runtime,
            );
        });
    }
    {
        let cell = bar_win_cell.clone();
        let vis = bar_visible.clone();
        let ui_weak = ui.as_weak();
        let db_clone = db.clone();
        ui.on_hide_dynamic_bar(move || {
            hide_dynamic_bar_window(&cell, &vis, &ui_weak, &db_clone);
        });
    }

    // ---- Notch hidup: pengaturan mode + voice (Settings >
    // Appearance > Notch). Mode diterapkan langsung tanpa
    // restart — bar yang sedang tampil dibuka-ulang di mode
    // baru (notch: atas-tengah; pet: posisi tersimpan).
    {
        let cell = bar_win_cell.clone();
        let vis = bar_visible.clone();
        let ui_weak = ui.as_weak();
        let store = bar_store.clone();
        let db_clone = db.clone();
        let pet_last_drag = pet_last_drag.clone();
        let pet_runtime = pet_runtime.clone();
        ui.on_notch_settings_changed(move || {
            let Some(ui) = ui_weak.upgrade() else {
                return;
            };
            let mode = ui.get_app_notch_mode().to_string();
            let eye_style = valid_eye_style(&ui.get_app_notch_eye_style());
            // Warna pill kustom (default hitam): ketikan hex tak valid
            // → kembalikan ke hex-good terakhir + toast, jangan simpan
            // nilai rusak ke DB.
            let pill_hex_raw = ui.get_app_notch_pill_hex().to_string();
            let pill_hex = match normalize_pill_hex(&pill_hex_raw) {
                Some(norm) => norm,
                None => {
                    let good = ui.get_app_notch_pill_hex_good().to_string();
                    ui.set_app_notch_pill_hex(slint::SharedString::from(good.as_str()));
                    ui.set_app_notch_pill_color_user(valid_pill_color(&good));
                    ui.set_toast(slint::SharedString::from(
                        "Warna pill tidak valid — dipakai warna sebelumnya",
                    ));
                    good
                }
            };
            let pill_color = valid_pill_color(&pill_hex);
            ui.set_app_notch_pill_hex(slint::SharedString::from(pill_hex.as_str()));
            ui.set_app_notch_pill_hex_good(slint::SharedString::from(pill_hex.as_str()));
            // Pilihan user → properti `*-user` (29 Nov 2026, Sakuga
            // menyeluruh); efektif (Sakuga → pink) diturunkan di sini.
            ui.set_app_notch_pill_color_user(pill_color);
            let _ = theme::apply_appearance(&ui);
            let enabled = ui.get_app_notch_voice_enabled();
            let auto_hide = ui.get_app_notch_auto_hide();
            let vol_str = ui.get_app_notch_voice_volume().to_string();
            let volume = vol_str.parse::<i32>().unwrap_or(80).clamp(0, 100);
            let idx = ui.get_app_notch_voice_index();
            let name = if idx <= 0 {
                String::new()
            } else {
                ui.get_app_notch_voice_names()
                    .iter()
                    .nth(idx as usize)
                    .map(|s| s.to_string())
                    .unwrap_or_default()
            };
            voice::set_config(voice::VoiceConfig {
                enabled,
                voice_name: name.clone(),
                volume,
            });
            if let Some(ref db_mutex) = db_clone {
                if let Ok(mut guard) = db_mutex.lock() {
                    // Penanda migrasi mode (29 Nov 2026): nilai yang
                    // disimpan dari UI ini sudah format baru — "notch"
                    // artinya Aksara, bukan pill lama.
                    let _ = guard.set("Settings.Notch.Mode", &mode, "String");
                    let _ = guard.set("Settings.Notch.ModeMigrated", "1", "String");
                    let _ = guard.set(
                        "Settings.Notch.ReduceMotion",
                        if ui.get_app_notch_reduce_motion() {
                            "true"
                        } else {
                            "false"
                        },
                        "Bool",
                    );
                    let _ = guard.set("Settings.Notch.EyeStyle", &eye_style, "String");
                    let _ = guard.set("Settings.Notch.PillColor", &pill_hex, "String");
                    let _ = guard.set(
                        "Settings.Notch.VoiceEnabled",
                        if enabled { "true" } else { "false" },
                        "Bool",
                    );
                    let _ = guard.set("Settings.Notch.VoiceName", &name, "String");
                    let _ = guard.set(
                        "Settings.Notch.VoiceVolume",
                        &volume.to_string(),
                        "String",
                    );
                    let _ = guard.set(
                        "Settings.Notch.AutoHide",
                        if auto_hide { "true" } else { "false" },
                        "Bool",
                    );
                }
            }
            // Mode baru langsung berlaku: bila bar sedang tampil,
            // buka-ulang di mode baru (notch kembali ke atas-tengah
            // y=0, pill ke atas-tengah y=margin atas, pet ke posisi
            // tersimpan); bila bar tertutup, cukup simpan — posisi
            // diterapkan saat dibuka lagi.
            if vis.get() {
                open_dynamic_bar_window(
                    &cell,
                    &vis,
                    &ui_weak,
                    &store,
                    &db_clone,
                    &pet_last_drag,
                    &pet_runtime,
                );
            }
        });
    }
    {
        let ui_weak = ui.as_weak();
        ui.on_test_notch_voice(move || {
            #[cfg(not(target_os = "windows"))]
            {
                if let Some(ui) = ui_weak.upgrade() {
                    ui.set_toast(slint::SharedString::from(
                        "Voice hanya tersedia di Windows (SAPI).",
                    ));
                }
            }
            #[cfg(target_os = "windows")]
            {
                // Preview sengaja mengabaikan toggle aktif (lihat
                // voice::speak_test) tapi memakai suara + volume
                // yang dipilih di Settings.
                voice::speak_test("Halo, saya maskot BMachine. Notch hidup siap membantu.");
                if let Some(ui) = ui_weak.upgrade() {
                    ui.set_toast(slint::SharedString::from("Mengucapkan tes suara…"));
                }
            }
        });
    }

    // ---- Pet PetDex: pilih aktif / install / hapus / buka halaman.
    // Semua perubahan berlaku langsung tanpa restart (bar yang sedang
    // tampil dibuka-ulang dengan pet baru; install jalan di thread
    // sendiri supaya unduhan tidak memblokir UI).
    {
        let cell = bar_win_cell.clone();
        let vis = bar_visible.clone();
        let ui_weak = ui.as_weak();
        let store = bar_store.clone();
        let db_clone = db.clone();
        let pet_last_drag = pet_last_drag.clone();
        let pet_runtime = pet_runtime.clone();
        ui.on_pet_active_changed(move |idx| {
            let Some(ui) = ui_weak.upgrade() else {
                return;
            };
            let installed = petdex::list_installed();
            let slug = if idx <= 0 {
                String::new()
            } else {
                installed
                    .get((idx - 1) as usize)
                    .map(|p| p.slug.clone())
                    .unwrap_or_default()
            };
            pet_runtime.borrow_mut().load_active(&slug);
            if let Some(ref db_mutex) = db_clone {
                if let Ok(mut guard) = db_mutex.lock() {
                    let _ = guard.set("Settings.Notch.Pet", &slug, "String");
                }
            }
            ui.set_app_pet_active_index(idx);
            if vis.get() {
                open_dynamic_bar_window(
                    &cell,
                    &vis,
                    &ui_weak,
                    &store,
                    &db_clone,
                    &pet_last_drag,
                    &pet_runtime,
                );
            }
        });
    }
    {
        let ui_weak = ui.as_weak();
        let db_clone = db.clone();
        ui.on_pet_install_requested(move |query| {
            let query = query.trim().to_string();
            let Some(ui) = ui_weak.upgrade() else {
                return;
            };
            if query.is_empty() {
                ui.set_toast(slint::SharedString::from(
                    "Ketik slug atau nama pet dulu.",
                ));
                return;
            }
            ui.set_app_pet_install_busy(true);
            let ui_weak2 = ui_weak.clone();
            let db_clone2 = db_clone.clone();
            std::thread::spawn(move || {
                // Cari di manifest galeri, lalu unduh + install.
                let result = (|| -> Result<petdex::InstalledPet, String> {
                    let manifest = petdex::fetch_manifest()?;
                    let entry = petdex::find_in_manifest(&manifest, &query)
                        .ok_or_else(|| format!("Pet '{query}' tidak ada di galeri PetDex"))?;
                    petdex::install_pet(entry)
                })();
                let _ = ui_weak2.upgrade_in_event_loop(move |ui| {
                    ui.set_app_pet_install_busy(false);
                    match result {
                        Ok(pet) => {
                            let active = db_clone2
                                .as_ref()
                                .and_then(|m| m.lock().ok())
                                .and_then(|g| g.get("Settings.Notch.Pet"))
                                .unwrap_or_default();
                            refresh_pet_lists(&ui, &active);
                            ui.set_app_pet_install_input(slint::SharedString::from(""));
                            let credit = if pet.submitted_by.is_empty() {
                                String::new()
                            } else {
                                format!(" oleh {}", pet.submitted_by)
                            };
                            ui.set_toast(slint::SharedString::from(format!(
                                "Pet {} ter-install{} — pilih di Pet aktif.",
                                pet.display_name, credit
                            )));
                        }
                        Err(e) => {
                            ui.set_toast(slint::SharedString::from(format!(
                                "Install pet gagal: {e}"
                            )));
                        }
                    }
                });
            });
        });
    }
    {
        let cell = bar_win_cell.clone();
        let vis = bar_visible.clone();
        let ui_weak = ui.as_weak();
        let store = bar_store.clone();
        let db_clone = db.clone();
        let pet_last_drag = pet_last_drag.clone();
        let pet_runtime = pet_runtime.clone();
        ui.on_pet_remove_requested(move |idx| {
            let Some(ui) = ui_weak.upgrade() else {
                return;
            };
            let installed = petdex::list_installed();
            let Some(pet) = installed.get(idx as usize) else {
                return;
            };
            let slug = pet.slug.clone();
            let name = pet.display_name.clone();
            match petdex::remove_pet(&slug) {
                Ok(()) => {
                    // Pet yang dihapus sedang aktif → kembali ke blob.
                    let mut active = db_clone
                        .as_ref()
                        .and_then(|m| m.lock().ok())
                        .and_then(|g| g.get("Settings.Notch.Pet"))
                        .unwrap_or_default();
                    if active == slug {
                        active = String::new();
                        pet_runtime.borrow_mut().load_active("");
                        if let Some(ref db_mutex) = db_clone {
                            if let Ok(mut guard) = db_mutex.lock() {
                                let _ = guard.set("Settings.Notch.Pet", "", "String");
                            }
                        }
                    }
                    refresh_pet_lists(&ui, &active);
                    ui.set_toast(slint::SharedString::from(format!(
                        "Pet {name} dihapus."
                    )));
                    if vis.get() {
                        open_dynamic_bar_window(
                            &cell,
                            &vis,
                            &ui_weak,
                            &store,
                            &db_clone,
                            &pet_last_drag,
                            &pet_runtime,
                        );
                    }
                }
                Err(e) => {
                    ui.set_toast(slint::SharedString::from(format!("Hapus pet gagal: {e}")));
                }
            }
        });
    }
    {
        let ui_weak = ui.as_weak();
        ui.on_pet_open_page(move |idx| {
            let installed = petdex::list_installed();
            let Some(pet) = installed.get(idx as usize) else {
                return;
            };
            let url = petdex::pet_page_url(&pet.slug);
            if let Err(e) = platform::open_url(&url) {
                if let Some(ui) = ui_weak.upgrade() {
                    ui.set_toast(slint::SharedString::from(format!(
                        "Tidak bisa buka {url} ({e})"
                    )));
                }
            }
        });
    }

    // ---- Radial / Toolbox / ReportBug — window OS (C#
    // RadialMenuWindow / ToolboxWindow / ReportBugDialog). ----
    // (toolbox_win_cell dibuat di atas, dekat bar_win_cell, supaya
    // handler appearance bisa mendorong gaya chrome ke toolbox yang
    // sedang tampil.)
    let toolbox_visible: std::rc::Rc<std::cell::Cell<bool>> =
        std::rc::Rc::new(std::cell::Cell::new(false));
    let bug_win_cell: std::rc::Rc<std::cell::RefCell<Option<ReportBugDialog>>> =
        std::rc::Rc::new(std::cell::RefCell::new(None));
    let bug_visible: std::rc::Rc<std::cell::Cell<bool>> =
        std::rc::Rc::new(std::cell::Cell::new(false));
    // True hanya saat window radial OS sedang tampil — membedakan
    // "tutup karena trigger dilepas" (release-to-execute) dari
    // "tutup karena back()/klik-kanan" (batal, tanpa eksekusi).
    let radial_visible: std::rc::Rc<std::cell::Cell<bool>> =
        std::rc::Rc::new(std::cell::Cell::new(false));
    // Halaman radial yang sedang tampil (0/1) — dilacak Rust supaya
    // page-changed / open-submenu / perubahan gaya tahu geometri
    // halaman mana yang didorong (current-page hidup di Slint).
    let radial_page: std::rc::Rc<std::cell::Cell<i32>> =
        std::rc::Rc::new(std::cell::Cell::new(0));

    {
        let radial_cell = radial_win_cell.clone();
        let radial_vis = radial_visible.clone();
        let radial_page_open = radial_page.clone();
        let toolbox_cell = toolbox_win_cell.clone();
        let toolbox_visible_radial = toolbox_visible.clone();
        let toolbox_state_radial = toolbox_state.clone();
        let ui_weak = ui.as_weak();
        let db_open = db.clone();
        let doc_mgr_open = doc_mgr.clone();
        ui.on_open_radial_at_cursor(move || {
            radial_debug_log("open-radial-at-cursor: watcher radial-open=true");
            let mut opt = radial_cell.borrow_mut();
            if opt.is_none() {
                radial_debug_log("window belum ada (eager gagal) — buat lazy");
                match create_radial_window(
                    &radial_vis,
                    &ui_weak,
                    &db_open,
                    &radial_page_open,
                    &toolbox_cell,
                    &toolbox_visible_radial,
                    &toolbox_state_radial,
                    &doc_mgr_open,
                ) {
                    Some(w) => {
                        radial_debug_log("lazy create: RadialMenuWindow::new() ok");
                        *opt = Some(w);
                    }
                    None => {
                        radial_debug_log("lazy create: RadialMenuWindow::new() GAGAL — roda tidak bisa dibuka");
                        return;
                    }
                }
            }
            if let Some(w) = opt.as_ref() {
                if let Some(ui) = ui_weak.upgrade() {
                    // Halaman pertama yang punya slot terlihat; bila
                    // dua-duanya kosong, roda tidak dibuka.
                    let slots = radial_slots::load_slots(&db_open);
                    let p0 = radial_slots::visible_page_slots(&slots, 0).len();
                    let p1 = radial_slots::visible_page_slots(&slots, 1).len();
                    radial_debug_log(&format!(
                        "slots: total={} page0={} page1={}",
                        slots.len(),
                        p0,
                        p1
                    ));
                    let page: u8 = if p0 > 0 {
                        0
                    } else if p1 > 0 {
                        1
                    } else {
                        radial_debug_log(
                            "slots kosong di kedua halaman — toast Radial kosong",
                        );
                        ui.set_toast(slint::SharedString::from(
                            "Radial kosong — tambah slot di Settings → Radial Menu",
                        ));
                        return;
                    };
                    radial_debug_log(&format!("page dipilih: {page}"));
                    radial_page_open.set(page as i32);
                    w.set_doc_tab_count(ui.get_radial_doc_tab_count());
                    w.set_start_page(page as i32);
                    // Tema + slot + geometri ring (split rule): aksen
                    // mengikuti preset aktif, segmen = jumlah slot
                    // terlihat di halaman itu.
                    theme::sync_design_to_radial(&ui, w);
                    push_radial_page(
                        w,
                        &slots,
                        page,
                        &valid_radial_style(&ui.get_app_radial_style()),
                    );
                    w.invoke_reset_wheel();
                    if let Some(cursor) = cursor_screen_position() {
                        let scale = ui.window().scale_factor();
                        let (ox, oy) = radial_window_origin(cursor, scale);
                        radial_debug_log(&format!(
                            "cursor={cursor:?} scale={scale} origin=({ox},{oy})"
                        ));
                        w.window()
                            .set_position(slint::PhysicalPosition::new(ox, oy));
                    } else {
                        radial_debug_log(
                            "cursor_screen_position() = None — posisi default",
                        );
                    }
                    // `show()` yang gagal DULU dibuang diam-diam
                    // (`let _ =`): catat hasilnya — ini titik yang
                    // membedakan "window tidak pernah dibuat" dari
                    // "window dibuat tapi tidak terlihat" di log PC.
                    match w.show() {
                        Ok(()) => radial_debug_log("show() ok"),
                        Err(e) => {
                            radial_debug_log(&format!("show() GAGAL: {e}"));
                            return;
                        }
                    }
                    // Windows: paksa ke paling atas (roda C# menyaingi
                    // hotkey + posisi + ukuran yang sama — lihat
                    // force_radial_to_front).
                    let _ = force_radial_to_front();
                    // Windows: sembunyikan dari taskbar juga (C#:
                    // RadialMenuWindow.axaml ShowInTaskbar="False").
                    // Judul harus sama dengan `title` RadialMenuWindow
                    // di ui/windows.slint.
                    let _ = hide_window_from_taskbar("BMachine Radial Menu");
                    // Baca-balik keadaan window (bukti untuk log PC:
                    // visible + ukuran + posisi nyata sesudah show).
                    let win = w.window();
                    radial_debug_log(&format!(
                        "after show: visible={} size={}x{} pos=({},{})",
                        win.is_visible(),
                        win.size().width,
                        win.size().height,
                        win.position().x,
                        win.position().y
                    ));
                    radial_vis.set(true);
                } else {
                    radial_debug_log("ui_weak sudah mati — batal buka roda");
                }
            }
        });
    }

    {
        let radial_cell = radial_win_cell.clone();
        let radial_vis = radial_visible.clone();
        ui.on_close_radial_window(move || {
            // Trigger dilepas: release-to-execute, lalu tutup.
            radial_debug_log("close-radial-window: radial-open=false");
            if radial_vis.get() {
                radial_vis.set(false);
                if let Some(w) = radial_cell.borrow().as_ref() {
                    w.invoke_release_execute();
                    let _ = w.hide();
                }
            }
        });
    }

    // Popup window (PR #2): buka/tutup dari AppWindow.
    {
        let list_cell = popup_list_cell.clone();
        let flyout_cell = flyout_win_cell.clone();
        let theme_cell = theme_win_cell.clone();
        let state_cell = popup_state_cell.clone();
        let batch_cell = batch_win_cell.clone();
        let last_style_cell = flyout_last_style.clone();
        let ui_weak = ui.as_weak();
        ui.on_flyout_open_requested(move |ax, ay, style, nav_w| {
            let Some(ui) = ui_weak.upgrade() else {
                return;
            };
            open_flyout(
                &ui,
                &list_cell,
                &flyout_cell,
                &theme_cell,
                &state_cell,
                &batch_cell,
                &last_style_cell,
                ax,
                ay,
                style.as_str(),
                nav_w,
            );
        });
    }
    {
        let list_cell = popup_list_cell.clone();
        let flyout_cell = flyout_win_cell.clone();
        let theme_cell = theme_win_cell.clone();
        let state_cell = popup_state_cell.clone();
        let batch_cell = batch_win_cell.clone();
        let ui_weak = ui.as_weak();
        ui.on_flyout_close_requested(move || {
            let Some(ui) = ui_weak.upgrade() else {
                return;
            };
            // Hanya tutup bila yang tampil memang flyout (jangan
            // kirim hasil batal ke ComboBox yang sedang tampil).
            if matches!(
                state_cell.borrow().as_ref(),
                Some(popup::PopupState { kind: popup::PopupKind::Flyout, .. })
            ) {
                close_popup_windows(&ui, &list_cell, &flyout_cell, &theme_cell, &state_cell, &batch_cell);
            }
        });
    }
    {
        let list_cell = popup_list_cell.clone();
        let flyout_cell = flyout_win_cell.clone();
        let theme_cell = theme_win_cell.clone();
        let state_cell = popup_state_cell.clone();
        let batch_cell = batch_win_cell.clone();
        let ui_weak = ui.as_weak();
        ui.on_open_combo_popup(move |ax, ay, aw, ah, id, idx| {
            let Some(ui) = ui_weak.upgrade() else {
                return;
            };
            open_popup_list(
                &ui,
                &list_cell,
                &flyout_cell,
                &theme_cell,
                &state_cell,
                &batch_cell,
                ax,
                ay,
                aw,
                ah,
                id.as_str(),
                idx,
            );
        });
    }
    {
        let list_cell = popup_list_cell.clone();
        let flyout_cell = flyout_win_cell.clone();
        let theme_cell = theme_win_cell.clone();
        let state_cell = popup_state_cell.clone();
        let batch_cell = batch_win_cell.clone();
        let ui_weak = ui.as_weak();
        ui.on_close_popup_requested(move || {
            let Some(ui) = ui_weak.upgrade() else {
                return;
            };
            close_popup_windows(&ui, &list_cell, &flyout_cell, &theme_cell, &state_cell, &batch_cell);
        });
    }
    // Dropdown Theme (PR #3): buka ThemePopupWindow dari field Theme.
    {
        let list_cell = popup_list_cell.clone();
        let flyout_cell = flyout_win_cell.clone();
        let theme_cell = theme_win_cell.clone();
        let state_cell = popup_state_cell.clone();
        let batch_cell = batch_win_cell.clone();
        let db_clone = db.clone();
        let ui_weak = ui.as_weak();
        ui.on_open_theme_popup(move |ax, ay, aw, ah| {
            let Some(ui) = ui_weak.upgrade() else {
                return;
            };
            open_theme_popup(
                &ui,
                &list_cell,
                &flyout_cell,
                &theme_cell,
                &state_cell,
                &batch_cell,
                &db_clone,
                ax,
                ay,
                aw,
                ah,
            );
        });
    }

    // Popup window dibuat EAGER di sini (tersembunyi) — alasan sama
    // dengan radial (29 Nov 2026): pembuatan window Slint deferred,
    // `show()` saat dibuka harus bekerja pada native window yang
    // sudah ada supaya popup muncul sinkron. Gagal di sini tidak
    // fatal: `open_flyout` / `open_popup_list` mengirim hasil batal
    // / tidak membuka bila window belum ada.
    if popup_list_cell.borrow().is_none() {
        match create_popup_list_window(
            &ui.as_weak(),
            &popup_list_cell,
            &flyout_win_cell,
            &theme_win_cell,
            &popup_state_cell,
            &batch_win_cell,
        ) {
            Some(w) => *popup_list_cell.borrow_mut() = Some(w),
            None => eprintln!("popup: PopupListWindow::new() GAGAL — dropdown popup tidak tersedia"),
        }
    }
    if flyout_win_cell.borrow().is_none() {
        match create_flyout_window(
            &ui.as_weak(),
            &popup_list_cell,
            &flyout_win_cell,
            &theme_win_cell,
            &popup_state_cell,
            &batch_win_cell,
        ) {
            Some(w) => *flyout_win_cell.borrow_mut() = Some(w),
            None => eprintln!("popup: FlyoutWindow::new() GAGAL — flyout popup tidak tersedia"),
        }
    }
    if theme_win_cell.borrow().is_none() {
        match create_theme_popup_window(
            &ui.as_weak(),
            &popup_list_cell,
            &flyout_win_cell,
            &theme_win_cell,
            &popup_state_cell,
            &batch_win_cell,
            &db,
        ) {
            Some(w) => *theme_win_cell.borrow_mut() = Some(w),
            None => eprintln!("popup: ThemePopupWindow::new() GAGAL — dropdown tema tidak tersedia"),
        }
    }

    // Window radial dibuat EAGER di sini (tersembunyi, 29 Nov 2026):
    // dulu window baru dibuat lazy di `on_open_radial_at_cursor` —
    // native window-nya belum ada saat `show()` dipanggil, jadi Slint
    // hanya menyimpan `visible=true` di atribut dan window baru
    // dibuat di `about_to_wait` BERIKUTNYA (deferred). Jeda itu
    // memberi roda C# (hotkey sama, cursor sama, ukuran sama)
    // kesempatan tampil duluan dan menutupi roda port sepenuhnya.
    // Dengan eager, `show()` saat hotkey ditekan bekerja pada native
    // window yang sudah ada (sinkron + langsung naik ke depan lewat
    // force_radial_to_front di bawah). Gagal di sini tidak fatal:
    // `on_open_radial_at_cursor` tetap mencoba buat lazy.
    // (Catatan: window tetap reuse hide→show seperti sebelumnya —
    // pola recreate-per-open window lain TIDAK dipakai di sini karena
    // radial dibuka-tutup berkali-kali per sesi dan pembuatan ulang
    // tiap buka justru mengembalikan jeda deferred itu.)
    {
        let mut opt = radial_win_cell.borrow_mut();
        if opt.is_none() {
            match create_radial_window(
                &radial_visible,
                &ui.as_weak(),
                &db,
                &radial_page,
                &toolbox_win_cell,
                &toolbox_visible,
                &toolbox_state,
                &doc_mgr,
            ) {
                Some(w) => {
                    radial_debug_log("eager create: RadialMenuWindow::new() ok (hidden)");
                    *opt = Some(w);
                }
                None => {
                    radial_debug_log(
                        "eager create: RadialMenuWindow::new() GAGAL — fallback lazy saat dibuka",
                    );
                }
            }
        }
    }

    // Gaya radial berubah di Settings: simpan ke DB; bila window
    // radial sedang tampil, dorong langsung (live tanpa restart).
    // Jumlah segmen TIDAK lagi disimpan di sini — diturunkan dari
    // slot terlihat (DB `Radial.Slots`).
    {
        let radial_cell = radial_win_cell.clone();
        let radial_page_style = radial_page.clone();
        let ui_weak = ui.as_weak();
        let db_clone = db.clone();
        ui.on_radial_settings_changed(move || {
            let Some(ui) = ui_weak.upgrade() else {
                return;
            };
            // Picker menulis properti `*-user` (29 Nov 2026,
            // Sakuga menyeluruh); efektif diturunkan
            // apply_appearance (Sakuga → "sakuga").
            let user_style = valid_radial_style(&ui.get_app_radial_style_user());
            ui.set_app_radial_style_user(slint::SharedString::from(user_style.as_str()));
            if let Some(ref db_mutex) = db_clone {
                if let Ok(mut guard) = db_mutex.lock() {
                    let _ = guard.set("Settings.Radial.Style", &user_style, "String");
                }
            }
            let _ = theme::apply_appearance(&ui);
            if let Some(w) = radial_cell.borrow().as_ref() {
                theme::sync_design_to_radial(&ui, w);
                let eff = ui.get_app_radial_style().to_string();
                let slots = radial_slots::load_slots(&db_clone);
                push_radial_page(
                    w,
                    &slots,
                    radial_page_style.get().clamp(0, 1) as u8,
                    &eff,
                );
            }
        });
    }

    // Editor slot radial (Settings → Radial Menu): semua mutasi
    // simpan ke DB `Radial.Slots` + dorong ke editor + roda yang
    // sedang tampil (live tanpa restart). `idx` = posisi absolut
    // (halaman*8 + sudut/45).
    {
        let radial_cell_ed = radial_win_cell.clone();
        let radial_vis_ed = radial_visible.clone();
        let radial_page_ed = radial_page.clone();
        let ui_weak = ui.as_weak();
        let db_ed = db.clone();

        // Pilih slot → dorong anggota + status file + indeks ikon.
        let ui_weak_sel = ui_weak.clone();
        let db_sel = db_ed.clone();
        ui.on_radial_slot_select(move |idx| {
            let Some(ui) = ui_weak_sel.upgrade() else {
                return;
            };
            let slots = radial_slots::load_slots(&db_sel);
            push_radial_editor_selection(&ui, &db_sel, &slots, idx);
        });

        // Tambah slot baru di posisi idx (label "Slot Baru", ikon zap).
        let ui_weak_add = ui_weak.clone();
        let db_add = db_ed.clone();
        let radial_cell_add = radial_cell_ed.clone();
        let radial_vis_add = radial_vis_ed.clone();
        let radial_page_add = radial_page_ed.clone();
        ui.on_radial_slot_add(move |idx| {
            let Some(ui) = ui_weak_add.upgrade() else {
                return;
            };
            let mut slots = radial_slots::load_slots(&db_add);
            let page = (idx / 8).clamp(0, 1) as u8;
            let angle = (idx % 8) * 45;
            if radial_slots::slot_at(&slots, page, angle).is_some() {
                ui.set_toast(slint::SharedString::from("Posisi sudah terisi"));
                return;
            }
            let id = radial_slots::next_slot_id(&slots);
            slots.push(radial_slots::RadialSlot {
                id,
                label: "Slot Baru".to_string(),
                short: radial_slots::short_for_label("Slot Baru"),
                icon: "zap".to_string(),
                page,
                angle,
                jsx: String::new(),
                visible: true,
                kind: "aksi".to_string(),
                members: vec![],
            });
            ui.set_app_radial_sel_idx(idx);
            after_radial_slots_changed(
                &ui,
                &db_add,
                &radial_cell_add,
                &radial_vis_add,
                &radial_page_add,
                &slots,
                idx,
            );
            ui.set_toast(slint::SharedString::from(format!(
                "Slot baru ditambahkan di {}°",
                angle
            )));
        });

        // Hapus slot di posisi idx.
        let ui_weak_del = ui_weak.clone();
        let db_del = db_ed.clone();
        let radial_cell_del = radial_cell_ed.clone();
        let radial_vis_del = radial_vis_ed.clone();
        let radial_page_del = radial_page_ed.clone();
        ui.on_radial_slot_delete(move |idx| {
            let Some(ui) = ui_weak_del.upgrade() else {
                return;
            };
            let mut slots = radial_slots::load_slots(&db_del);
            let page = (idx / 8).clamp(0, 1) as u8;
            let angle = (idx % 8) * 45;
            let before = slots.len();
            slots.retain(|s| !(s.page == page && s.angle == angle));
            if slots.len() == before {
                return;
            }
            ui.set_app_radial_sel_idx(-1);
            after_radial_slots_changed(
                &ui,
                &db_del,
                &radial_cell_del,
                &radial_vis_del,
                &radial_page_del,
                &slots,
                -1,
            );
            ui.set_toast(slint::SharedString::from("Slot dihapus"));
        });

        // Pindah slot (dir -1 = ke sudut lebih kecil, +1 = lebih
        // besar, melingkar 315°↔0°); tukar sudut dengan penghuni
        // sudut tujuan bila ada, kalau tidak langsung pindah.
        let ui_weak_mv = ui_weak.clone();
        let db_mv = db_ed.clone();
        let radial_cell_mv = radial_cell_ed.clone();
        let radial_vis_mv = radial_vis_ed.clone();
        let radial_page_mv = radial_page_ed.clone();
        ui.on_radial_slot_move(move |idx, dir| {
            let Some(ui) = ui_weak_mv.upgrade() else {
                return;
            };
            let mut slots = radial_slots::load_slots(&db_mv);
            let page = (idx / 8).clamp(0, 1) as u8;
            let angle = (idx % 8) * 45;
            let Some(pos) = slots
                .iter()
                .position(|s| s.page == page && s.angle == angle)
            else {
                return;
            };
            let cur = slots[pos].angle;
            let new_angle = (cur + dir * 45).rem_euclid(360);
            if let Some(other) = slots
                .iter_mut()
                .find(|s| s.page == page && s.angle == new_angle)
            {
                other.angle = cur;
            }
            slots[pos].angle = new_angle;
            let new_idx = page as i32 * 8 + new_angle / 45;
            ui.set_app_radial_sel_idx(new_idx);
            after_radial_slots_changed(
                &ui,
                &db_mv,
                &radial_cell_mv,
                &radial_vis_mv,
                &radial_page_mv,
                &slots,
                new_idx,
            );
        });

        // ---- Drag reorder slot di roda pratinjau (C# SettingsView +
        // SettingsViewModel: BeginRadialPreview / PreviewRadialSwap /
        // CommitRadialPreview / CancelRadialPreview) ----
        // Snapshot diambil SEKALI saat drag mulai (JANGAN dinormalisasi
        // — C# menegaskan normalisasi saat mulai membuat roda terlihat
        // "mengurut sendiri"). Preview = pulihkan snapshot lalu tukar
        // (idempotent, aman dipanggil tiap ganti target). Commit =
        // simpan pratinjau ke DB. Cancel = pulihkan snapshot (tanpa
        // simpan). Pindah halaman saat drag (dwell nav 600ms di C#)
        // belum di-port — target hanya sehalaman.
        let drag_state: std::rc::Rc<
            std::cell::RefCell<(
                Option<Vec<radial_slots::RadialSlot>>,
                Vec<radial_slots::RadialSlot>,
            )>,
        > = std::rc::Rc::new(std::cell::RefCell::new((None, Vec::new())));
        {
            let drag_begin_state = drag_state.clone();
            let db_begin = db_ed.clone();
            ui.on_radial_drag_begin(move |_source_idx| {
                let slots = radial_slots::load_slots(&db_begin);
                let mut st = drag_begin_state.borrow_mut();
                st.0 = Some(slots.clone());
                st.1 = slots;
            });
        }
        {
            let drag_prev_state = drag_state.clone();
            let ui_weak_prev = ui_weak.clone();
            let radial_cell_prev = radial_cell_ed.clone();
            let radial_vis_prev = radial_vis_ed.clone();
            let radial_page_prev = radial_page_ed.clone();
            ui.on_radial_drag_preview(move |source_idx, target_idx| {
                let Some(ui) = ui_weak_prev.upgrade() else { return };
                let mut st = drag_prev_state.borrow_mut();
                let Some(snapshot) = st.0.clone() else { return };
                let mut preview = snapshot;
                radial_slots::preview_swap_slots(&mut preview, source_idx, target_idx);
                st.1 = preview.clone();
                drop(st);
                push_radial_preview(
                    &ui,
                    &radial_cell_prev,
                    &radial_vis_prev,
                    &radial_page_prev,
                    &preview,
                );
            });
        }
        {
            let drag_commit_state = drag_state.clone();
            let db_commit = db_ed.clone();
            let ui_weak_commit = ui_weak.clone();
            let radial_cell_commit = radial_cell_ed.clone();
            let radial_vis_commit = radial_vis_ed.clone();
            let radial_page_commit = radial_page_ed.clone();
            ui.on_radial_drag_commit(move |new_idx| {
                let Some(ui) = ui_weak_commit.upgrade() else { return };
                let mut st = drag_commit_state.borrow_mut();
                let Some(snapshot) = st.0.take() else { return };
                let preview = if st.1.is_empty() { snapshot } else { st.1.clone() };
                st.1 = Vec::new();
                drop(st);
                ui.set_app_radial_sel_idx(new_idx);
                after_radial_slots_changed(
                    &ui,
                    &db_commit,
                    &radial_cell_commit,
                    &radial_vis_commit,
                    &radial_page_commit,
                    &preview,
                    new_idx,
                );
            });
        }
        {
            let drag_cancel_state = drag_state.clone();
            let ui_weak_cancel = ui_weak.clone();
            let radial_cell_cancel = radial_cell_ed.clone();
            let radial_vis_cancel = radial_vis_ed.clone();
            let radial_page_cancel = radial_page_ed.clone();
            ui.on_radial_drag_cancel(move || {
                let Some(ui) = ui_weak_cancel.upgrade() else { return };
                let mut st = drag_cancel_state.borrow_mut();
                let Some(snapshot) = st.0.take() else { return };
                st.1 = Vec::new();
                drop(st);
                push_radial_preview(
                    &ui,
                    &radial_cell_cancel,
                    &radial_vis_cancel,
                    &radial_page_cancel,
                    &snapshot,
                );
            });
        }

        // Simpan rincian slot (nama/kode/ikon/jenis/terlihat/jsx).
        let ui_weak_sv = ui_weak.clone();
        let db_sv = db_ed.clone();
        let radial_cell_sv = radial_cell_ed.clone();
        let radial_vis_sv = radial_vis_ed.clone();
        let radial_page_sv = radial_page_ed.clone();
        ui.on_radial_slot_save(move |idx, label, short, icon, kind, visible, jsx| {
            let Some(ui) = ui_weak_sv.upgrade() else {
                return;
            };
            let mut slots = radial_slots::load_slots(&db_sv);
            let page = (idx / 8).clamp(0, 1) as u8;
            let angle = (idx % 8) * 45;
            let Some(slot) = slots
                .iter_mut()
                .find(|s| s.page == page && s.angle == angle)
            else {
                return;
            };
            let label = label.trim();
            if label.is_empty() {
                ui.set_toast(slint::SharedString::from(
                    "Nama slot tidak boleh kosong",
                ));
                return;
            }
            slot.label = label.to_string();
            slot.short = radial_slots::valid_short(&short);
            if icons::ALL_ICON_NAMES.contains(&icon.as_str()) {
                slot.icon = icon.to_string();
            }
            slot.kind = radial_slots::valid_kind(&kind);
            if slot.kind == "nav" {
                slot.jsx = String::new();
            } else {
                slot.jsx = jsx.trim().to_string();
            }
            if slot.kind != "grup" {
                slot.members.clear();
            }
            slot.visible = visible;
            after_radial_slots_changed(
                &ui,
                &db_sv,
                &radial_cell_sv,
                &radial_vis_sv,
                &radial_page_sv,
                &slots,
                idx,
            );
            ui.set_toast(slint::SharedString::from("Slot disimpan"));
        });

        // Pilih file .jsx untuk slot (dialog file; path disimpan
        // relatif bila di bawah folder Scripts, absolut bila di luar).
        let ui_weak_pick = ui_weak.clone();
        let db_pick = db_ed.clone();
        let radial_cell_pick = radial_cell_ed.clone();
        let radial_vis_pick = radial_vis_ed.clone();
        let radial_page_pick = radial_page_ed.clone();
        ui.on_radial_slot_pick_jsx(move |idx| {
            let Some(ui) = ui_weak_pick.upgrade() else {
                return;
            };
            match platform::pick_file("Pilih file .jsx", "File JSX (*.jsx)|*.jsx") {
                platform::PickResult::Picked(path) => {
                    let mut slots = radial_slots::load_slots(&db_pick);
                    let dir = batch_scripts_dir(&db_pick);
                    let stored = radial_slots::store_picked_path(&dir, &path);
                    let page = (idx / 8).clamp(0, 1) as u8;
                    let angle = (idx % 8) * 45;
                    if let Some(slot) = slots
                        .iter_mut()
                        .find(|s| s.page == page && s.angle == angle)
                    {
                        slot.jsx = stored;
                    }
                    after_radial_slots_changed(
                        &ui,
                        &db_pick,
                        &radial_cell_pick,
                        &radial_vis_pick,
                        &radial_page_pick,
                        &slots,
                        idx,
                    );
                }
                platform::PickResult::Cancelled => {}
                platform::PickResult::Unavailable(msg) => {
                    ui.set_toast(slint::SharedString::from(msg));
                }
            }
        });

        // Tambah anggota grup (pilih .jsx; duplikat ditolak).
        let ui_weak_madd = ui_weak.clone();
        let db_madd = db_ed.clone();
        let radial_cell_madd = radial_cell_ed.clone();
        let radial_vis_madd = radial_vis_ed.clone();
        let radial_page_madd = radial_page_ed.clone();
        ui.on_radial_member_add(move |idx| {
            let Some(ui) = ui_weak_madd.upgrade() else {
                return;
            };
            match platform::pick_file(
                "Pilih file .jsx anggota grup",
                "File JSX (*.jsx)|*.jsx",
            ) {
                platform::PickResult::Picked(path) => {
                    let mut slots = radial_slots::load_slots(&db_madd);
                    let dir = batch_scripts_dir(&db_madd);
                    let stored = radial_slots::store_picked_path(&dir, &path);
                    let page = (idx / 8).clamp(0, 1) as u8;
                    let angle = (idx % 8) * 45;
                    if let Some(slot) = slots
                        .iter_mut()
                        .find(|s| s.page == page && s.angle == angle)
                    {
                        if slot.kind == "grup" && !slot.members.contains(&stored) {
                            slot.members.push(stored);
                        }
                    }
                    after_radial_slots_changed(
                        &ui,
                        &db_madd,
                        &radial_cell_madd,
                        &radial_vis_madd,
                        &radial_page_madd,
                        &slots,
                        idx,
                    );
                }
                platform::PickResult::Cancelled => {}
                platform::PickResult::Unavailable(msg) => {
                    ui.set_toast(slint::SharedString::from(msg));
                }
            }
        });

        // Hapus anggota grup.
        let ui_weak_mdel = ui_weak.clone();
        let db_mdel = db_ed.clone();
        let radial_cell_mdel = radial_cell_ed.clone();
        let radial_vis_mdel = radial_vis_ed.clone();
        let radial_page_mdel = radial_page_ed.clone();
        ui.on_radial_member_delete(move |idx, midx| {
            let Some(ui) = ui_weak_mdel.upgrade() else {
                return;
            };
            let mut slots = radial_slots::load_slots(&db_mdel);
            let page = (idx / 8).clamp(0, 1) as u8;
            let angle = (idx % 8) * 45;
            if let Some(slot) = slots
                .iter_mut()
                .find(|s| s.page == page && s.angle == angle)
            {
                if slot.kind == "grup"
                    && midx >= 0
                    && (midx as usize) < slot.members.len()
                {
                    slot.members.remove(midx as usize);
                }
            }
            after_radial_slots_changed(
                &ui,
                &db_mdel,
                &radial_cell_mdel,
                &radial_vis_mdel,
                &radial_page_mdel,
                &slots,
                idx,
            );
        });

        // Pindah anggota grup (dir -1 = naik, +1 = turun).
        let ui_weak_mmv = ui_weak.clone();
        let db_mmv = db_ed.clone();
        let radial_cell_mmv = radial_cell_ed.clone();
        let radial_vis_mmv = radial_vis_ed.clone();
        let radial_page_mmv = radial_page_ed.clone();
        ui.on_radial_member_move(move |idx, midx, dir| {
            let Some(ui) = ui_weak_mmv.upgrade() else {
                return;
            };
            let mut slots = radial_slots::load_slots(&db_mmv);
            let page = (idx / 8).clamp(0, 1) as u8;
            let angle = (idx % 8) * 45;
            if let Some(slot) = slots
                .iter_mut()
                .find(|s| s.page == page && s.angle == angle)
            {
                if slot.kind == "grup" {
                    let n = slot.members.len() as i32;
                    let j = midx + dir;
                    if midx >= 0 && midx < n && j >= 0 && j < n {
                        slot.members.swap(midx as usize, j as usize);
                    }
                }
            }
            after_radial_slots_changed(
                &ui,
                &db_mmv,
                &radial_cell_mmv,
                &radial_vis_mmv,
                &radial_page_mmv,
                &slots,
                idx,
            );
        });

        // Hapus SEMUA slot template (mulai dari kosong).
        let ui_weak_clr = ui_weak.clone();
        let db_clr = db_ed.clone();
        let radial_cell_clr = radial_cell_ed.clone();
        let radial_vis_clr = radial_vis_ed.clone();
        let radial_page_clr = radial_page_ed.clone();
        ui.on_radial_template_clear(move || {
            let Some(ui) = ui_weak_clr.upgrade() else {
                return;
            };
            let slots: Vec<radial_slots::RadialSlot> = vec![];
            ui.set_app_radial_sel_idx(-1);
            after_radial_slots_changed(
                &ui,
                &db_clr,
                &radial_cell_clr,
                &radial_vis_clr,
                &radial_page_clr,
                &slots,
                -1,
            );
            ui.set_toast(slint::SharedString::from(
                "Semua slot template dihapus — roda kosong",
            ));
        });

        // Pulihkan 16 slot template default.
        let ui_weak_rst = ui_weak.clone();
        let db_rst = db_ed.clone();
        let radial_cell_rst = radial_cell_ed.clone();
        let radial_vis_rst = radial_vis_ed.clone();
        let radial_page_rst = radial_page_ed.clone();
        ui.on_radial_template_restore(move || {
            let Some(ui) = ui_weak_rst.upgrade() else {
                return;
            };
            let slots = radial_slots::default_slots();
            ui.set_app_radial_sel_idx(-1);
            after_radial_slots_changed(
                &ui,
                &db_rst,
                &radial_cell_rst,
                &radial_vis_rst,
                &radial_page_rst,
                &slots,
                -1,
            );
            ui.set_toast(slint::SharedString::from(
                "Template default dipulihkan (16 slot)",
            ));
        });
    }

    // Gaya toggle on/off berubah di Settings (Appearance): simpan ke
    // DB; bila ToolboxWindow sedang tampil, dorong langsung (live
    // tanpa restart). Toggle di window utama ikut via binding
    // app-toggle-style — tidak perlu dorongan Rust.
    {
        let toolbox_cell = toolbox_win_cell.clone();
        let ui_weak = ui.as_weak();
        let db_clone = db.clone();
        ui.on_toggle_settings_changed(move || {
            let Some(ui) = ui_weak.upgrade() else {
                return;
            };
            // Picker menulis properti `*-user` (29 Nov 2026,
            // Sakuga menyeluruh); efektif diturunkan
            // apply_appearance.
            let style = theme::valid_toggle_style(&ui.get_app_toggle_style_user());
            ui.set_app_toggle_style_user(slint::SharedString::from(style.as_str()));
            if let Some(ref db_mutex) = db_clone {
                if let Ok(mut guard) = db_mutex.lock() {
                    let _ = guard.set("Settings.ToggleStyle", &style, "String");
                }
            }
            let _ = theme::apply_appearance(&ui);
            if let Some(w) = toolbox_cell.borrow().as_ref() {
                push_toggle_style_to_toolbox(w, &ui);
            }
        });
    }

    // Paket ikon berubah di Settings (Appearance): validasi +
    // simpan ke DB; dorong path ke Design window utama + semua
    // window sekunder yang sedang tampil (live tanpa restart).
    {
        let bar_cell = bar_win_cell.clone();
        let radial_cell = radial_win_cell.clone();
        let task_cell = task_win.clone();
        let sheet_cell = sheet_win_cell.clone();
        let toolbox_cell = toolbox_win_cell.clone();
        let card_cell = card_win_cell.clone();
        let comment_cell = comment_win_cell.clone();
        let batch_cell = batch_win_cell.clone();
        let doc_cell = doc_win_cell.clone();
        let ui_weak = ui.as_weak();
        let db_clone = db.clone();
        ui.on_icon_pack_settings_changed(move || {
            let Some(ui) = ui_weak.upgrade() else {
                return;
            };
            let pack = icons::valid_icon_pack(&ui.get_app_icon_pack());
            ui.set_app_icon_pack(slint::SharedString::from(pack.as_str()));
            if let Some(ref db_mutex) = db_clone {
                if let Ok(mut guard) = db_mutex.lock() {
                    let _ = guard.set("Settings.IconPack", &pack, "String");
                }
            }
            theme::push_icons(&Design::get(&ui), &pack);
            sync_bar_theme(&ui, &bar_cell);
            sync_radial_theme(&ui, &radial_cell);
            sync_task_theme(&ui, &task_cell);
            sync_chrome_to_windows(&ui, &sheet_cell, &toolbox_cell, &card_cell, &comment_cell, &batch_cell, &doc_cell);
        });
    }

    // Gaya flyout profil (Settings → Profile) — DB
    // `Settings.ProfileFlyoutStyle`, berlaku live tanpa restart
    // (flyout ada di main window, cukup ganti properti).
    {
        let ui_weak = ui.as_weak();
        let db_clone = db.clone();
        ui.on_flyout_style_settings_changed(move || {
            let Some(ui) = ui_weak.upgrade() else {
                return;
            };
            // Picker menulis properti `*-user` (29 Nov 2026,
            // Sakuga menyeluruh); efektif diturunkan
            // apply_appearance.
            let style = theme::valid_flyout_style(&ui.get_app_flyout_style_user());
            ui.set_app_flyout_style_user(slint::SharedString::from(style.as_str()));
            if let Some(ref db_mutex) = db_clone {
                if let Ok(mut guard) = db_mutex.lock() {
                    let _ = guard.set("Settings.ProfileFlyoutStyle", &style, "String");
                }
            }
            let _ = theme::apply_appearance(&ui);
        });
    }

    {
        let ui_weak = ui.as_weak();
        let db_clone = db.clone();
        ui.on_sidebar_collapsed_changed(move || {
            let Some(ui) = ui_weak.upgrade() else {
                return;
            };
            let collapsed = ui.get_app_settings_sidebar_collapsed();
            if let Some(ref db_mutex) = db_clone {
                if let Ok(mut guard) = db_mutex.lock() {
                    let _ = guard.set(
                        "Settings.SidebarCollapsed",
                        if collapsed { "true" } else { "false" },
                        "Bool",
                    );
                }
            }
        });
    }

    {
        let toolbox_cell = toolbox_win_cell.clone();
        let toolbox_vis = toolbox_visible.clone();
        let toolbox_state_tb = toolbox_state.clone();
        let ui_weak = ui.as_weak();
        ui.on_open_toolbox_window(move |tab| {
            open_toolbox_window(&toolbox_cell, &toolbox_vis, &ui_weak, &toolbox_state_tb, tab.to_string());
        });
    }

    {
        let bug_cell = bug_win_cell.clone();
        let bug_vis = bug_visible.clone();
        let ui_weak = ui.as_weak();
        let db_clone = db.clone();
        ui.on_open_report_bug(move || {
            open_report_bug_window(&bug_cell, &bug_vis, &ui_weak, &db_clone);
        });
    }

    {
        let ui_weak = ui.as_weak();
        let db_clone = db.clone();
        ui.on_export_database(move || {
            if let Some(ui) = ui_weak.upgrade() {
                match platform::pick_folder("Pilih folder cadangan database") {
                    platform::PickResult::Cancelled => {
                        // User membatalkan dialog — diam, tanpa toast.
                    }
                    platform::PickResult::Unavailable(msg) => {
                        ui.set_toast(slint::SharedString::from(msg));
                    }
                    platform::PickResult::Picked(folder) => {
                        let folder_path = std::path::Path::new(&folder);
                        // Pastikan folder tujuan ada sebelum VACUUM INTO.
                        if let Err(e) = std::fs::create_dir_all(folder_path) {
                            ui.set_toast(slint::SharedString::from(format!(
                                "Gagal membuat folder cadangan: {}",
                                e
                            )));
                            return;
                        }
                        // Nama unik (VACUUM INTO gagal bila file sudah ada).
                        let stamp = chrono::Local::now().format("%Y%m%d-%H%M%S");
                        let dest = crate::db::unique_path(
                            folder_path,
                            format!("BMachine-backup-{}.db", stamp),
                        );
                        let Some(ref db_mutex) = db_clone else {
                            ui.set_toast(slint::SharedString::from(
                                "Database tidak tersedia.",
                            ));
                            return;
                        };
                        let Ok(db_guard) = db_mutex.lock() else {
                            ui.set_toast(slint::SharedString::from(
                                "Gagal mengunci database (sedang dipakai proses lain).",
                            ));
                            return;
                        };
                        match db_guard.backup_to(&dest) {
                            Ok(()) => ui.set_toast(slint::SharedString::from(format!(
                                "Database dicadangkan ke {}",
                                dest.display()
                            ))),
                            Err(e) => ui.set_toast(slint::SharedString::from(format!(
                                "Gagal mencadangkan: {}",
                                e
                            ))),
                        }
                    }
                }
            }
        });
    }

    {
        let ui_weak = ui.as_weak();
        let db_clone = db.clone();
        ui.on_import_database(move || {
            if let Some(ui) = ui_weak.upgrade() {
                match platform::pick_file(
                    "Pilih file cadangan database",
                    "Database (*.db)|*.db",
                ) {
                    platform::PickResult::Cancelled => {
                        // User membatalkan dialog — diam, tanpa toast.
                    }
                    platform::PickResult::Unavailable(msg) => {
                        ui.set_toast(slint::SharedString::from(msg));
                    }
                    platform::PickResult::Picked(path) => {
                        let Some(ref db_mutex) = db_clone else {
                            ui.set_toast(slint::SharedString::from(
                                "Database tidak tersedia.",
                            ));
                            return;
                        };
                        let Ok(mut db_guard) = db_mutex.lock() else {
                            ui.set_toast(slint::SharedString::from(
                                "Gagal mengunci database (sedang dipakai proses lain).",
                            ));
                            return;
                        };
                        // import_database: validasi → backup DB aktif
                        // (.bak bertimestamp) → import satu transaksi.
                        match db_guard
                            .import_database(std::path::Path::new(&path))
                        {
                            Ok(report) => ui.set_toast(slint::SharedString::from(format!(
                                "{} pengaturan dipulihkan — cadangan database lama di {} — restart untuk menerapkan.",
                                report.imported,
                                report.backup_path.display()
                            ))),
                            Err(msg) => ui.set_toast(slint::SharedString::from(msg)),
                        }
                    }
                }
            }
        });
    }

    // Callback simpan pengaturan akun ke SQLite nyata & trigger sync widget
    {
        let ui_weak = ui.as_weak();
        let db_clone = db.clone();
        let bar_store_save = bar_store.clone();
        ui.on_save_account_settings(move || {
            if let Some(ui) = ui_weak.upgrade() {
                let k = ui.get_trello_api_key().to_string();
                let t = ui.get_trello_token().to_string();
                let base_url = ui.get_trello_base_url().to_string();
                let e_b = ui.get_editing_board_id().to_string();
                let e_l = ui.get_editing_list_id().to_string();
                let r_b = ui.get_revision_board_id().to_string();
                let r_l = ui.get_revision_list_id().to_string();
                let l_b = ui.get_late_board_id().to_string();
                let l_l = ui.get_late_list_id().to_string();
                let qc = ui.get_qc_board_id().to_string();
                let a_b = ui.get_acc_board_id().to_string();
                let a_l = ui.get_acc_list_id().to_string();
                let g_c = ui.get_google_creds_path().to_string();
                let g_s = ui.get_google_sheet_id().to_string();
                let g_n = ui.get_google_sheet_name().to_string();
                let g_col = ui.get_google_sheet_col().to_string();
                let g_row = ui.get_google_sheet_row().to_string();
                let sp_n = ui.get_spreadsheet_sheet_name().to_string();
                let sp_r = ui.get_spreadsheet_range().to_string();
                let lb_h = ui.get_lb_harian_range().to_string();
                let lb_b = ui.get_lb_bulanan_range().to_string();

                if let Some(ref db_mutex) = db_clone {
                    if let Ok(mut db_guard) = db_mutex.lock() {
                        save_trello_secret(&mut db_guard, "Trello.ApiKey", &k);
                        save_trello_secret(&mut db_guard, "Trello.Token", &t);
                        let _ = db_guard.set(
                            "Trello.BaseUrl",
                            &trello_api::normalize_base_url(&base_url),
                            "String",
                        );
                        let _ = db_guard.set("Trello.EditingBoardId", &e_b, "String");
                        let _ = db_guard.set("Trello.EditingListId", &e_l, "String");
                        let _ = db_guard.set("Trello.RevisionBoardId", &r_b, "String");
                        let _ = db_guard.set("Trello.RevisionListId", &r_l, "String");
                        let _ = db_guard.set("Trello.LateBoardId", &l_b, "String");
                        let _ = db_guard.set("Trello.LateListId", &l_l, "String");
                        let _ = db_guard.set("Trello.QcBoardId", &qc, "String");
                        let _ = db_guard.set("Trello.AccBoardId", &a_b, "String");
                        let _ = db_guard.set("Trello.AccListId", &a_l, "String");
                        let _ = db_guard.set("Google.CredsPath", &g_c, "String");
                        let _ = db_guard.set("Google.SheetId", &g_s, "String");
                        let _ = db_guard.set("Google.SheetName", &g_n, "String");
                        let _ = db_guard.set("Google.SheetColumn", &g_col, "String");
                        let _ = db_guard.set("Google.SheetRow", &g_row, "String");
                        let _ = db_guard.set("Spreadsheet.SheetName", &sp_n, "String");
                        let _ = db_guard.set("Spreadsheet.Range", &sp_r, "String");
                        let _ = db_guard.set("Leaderboard.Range", &lb_h, "String");
                        let _ = db_guard.set("Leaderboard.MonthlyRange", &lb_b, "String");
                    }
                }

                // Lakukan sinkronisasi live ke endpoint Trello
                let ui_bg = ui_weak.clone();
                let bar_store_bg = bar_store_save.clone();
                std::thread::spawn(move || {
                    if !k.is_empty() && !t.is_empty() {
                        if !e_l.is_empty() {
                            if let Ok(cards) =
                                trello_api::TrelloApiService::fetch_cards(&base_url, &k, &t, &e_l)
                            {
                                let count = format!("{}", cards.len());
                                // Dynamic Bar: kartu baru di list ini.
                                if let Ok(mut st) = bar_store_bg.lock() {
                                    let fresh = record_list_sync(
                                        &mut st,
                                        &e_l,
                                        "EDITING",
                                        &cards
                                            .iter()
                                            .map(|c| (c.id.clone(), c.name.clone()))
                                            .collect::<Vec<_>>(),
                                    );
                                    if fresh > 0 {
                                        voice::speak_event("Ada kartu baru masuk di EDITING.");
                                        // Maskot kaget sebentar (ekspresi blob, lihat
                                        // effective-mood di DynamicBarWindow).
                                        st.pet_mood_until = Some((
                                            "surprised".to_string(),
                                            Instant::now() + std::time::Duration::from_secs(3),
                                        ));
                                    }
                                }
                                let _ = ui_bg.upgrade_in_event_loop(move |u| {
                                    u.set_stat_editing(count.into());
                                });
                            }
                        } else {
                            let _ = ui_bg.upgrade_in_event_loop(|u| u.set_stat_editing("-".into()));
                        }
                        if !r_l.is_empty() {
                            if let Ok(cards) =
                                trello_api::TrelloApiService::fetch_cards(&base_url, &k, &t, &r_l)
                            {
                                let count = format!("{}", cards.len());
                                // Dynamic Bar: kartu baru di list ini.
                                if let Ok(mut st) = bar_store_bg.lock() {
                                    let fresh = record_list_sync(
                                        &mut st,
                                        &r_l,
                                        "REVISION",
                                        &cards
                                            .iter()
                                            .map(|c| (c.id.clone(), c.name.clone()))
                                            .collect::<Vec<_>>(),
                                    );
                                    if fresh > 0 {
                                        voice::speak_event("Ada kartu baru masuk di REVISION.");
                                        // Maskot kaget sebentar (ekspresi blob, lihat
                                        // effective-mood di DynamicBarWindow).
                                        st.pet_mood_until = Some((
                                            "surprised".to_string(),
                                            Instant::now() + std::time::Duration::from_secs(3),
                                        ));
                                    }
                                }
                                let _ = ui_bg.upgrade_in_event_loop(move |u| {
                                    u.set_stat_revision(count.into());
                                });
                            }
                        } else {
                            let _ =
                                ui_bg.upgrade_in_event_loop(|u| u.set_stat_revision("-".into()));
                        }
                        if !l_l.is_empty() {
                            if let Ok(cards) =
                                trello_api::TrelloApiService::fetch_cards(&base_url, &k, &t, &l_l)
                            {
                                let count = format!("{}", cards.len());
                                // Dynamic Bar: kartu baru di list ini.
                                if let Ok(mut st) = bar_store_bg.lock() {
                                    let fresh = record_list_sync(
                                        &mut st,
                                        &l_l,
                                        "LATE",
                                        &cards
                                            .iter()
                                            .map(|c| (c.id.clone(), c.name.clone()))
                                            .collect::<Vec<_>>(),
                                    );
                                    if fresh > 0 {
                                        voice::speak_event("Ada kartu baru masuk di LATE.");
                                        // Maskot kaget sebentar (ekspresi blob, lihat
                                        // effective-mood di DynamicBarWindow).
                                        st.pet_mood_until = Some((
                                            "surprised".to_string(),
                                            Instant::now() + std::time::Duration::from_secs(3),
                                        ));
                                    }
                                }
                                let _ = ui_bg.upgrade_in_event_loop(move |u| {
                                    u.set_stat_late(count.into());
                                });
                            }
                        } else {
                            let _ = ui_bg.upgrade_in_event_loop(|u| u.set_stat_late("-".into()));
                        }
                    }
                });
            }
        });
    }

    // Startup: no blocking dummy HTTP calls!

    // ---- FASE 5: BOOTSTRAPPER & SPLASH SCREEN ----
    // Sesuai siklus C# (Bootstrapper.cs): SQLite -> Theme & UI -> Preload Settings -> Python & Scripts -> Done
    // QA: --no-splash skip siklus animasi, langsung ke main (log tetap terisi).
    if no_splash {
        ui.set_app_stage(slint::SharedString::from("main"));
    } else {
        let ui_handle = ui.as_weak();
        let proc_log_clone = Arc::clone(&proc_log);
        std::thread::spawn(move || {
            let steps = [
                (
                    10,
                    "Menghubungkan Database SQLite...",
                    "> Membuka SQLite BMachine.db",
                ),
                (
                    25,
                    "Memuat Pengaturan Tema & UI...",
                    "> Tema Dark diterapkan",
                ),
                (
                    50,
                    "Memuat Konfigurasi Aplikasi (Preload)...",
                    "> 82 keys tersimpan ke memori",
                ),
                (
                    75,
                    "Memeriksa dependensi Engine & Script Python...",
                    "> Engine Python OK (Scripts/Master)",
                ),
                (
                    90,
                    "Menyiapkan Layanan Eksternal & Dashboard...",
                    "> Menyiapkan dashboard",
                ),
                (
                    100,
                    "BMachine Siap Beroperasi.",
                    "> BMachine Siap Beroperasi",
                ),
            ];

            for (prog, status, log_entry) in steps {
                std::thread::sleep(std::time::Duration::from_millis(320));
                let s_status = slint::SharedString::from(status);
                let s_log = slint::SharedString::from(log_entry);
                let proc_log_step = Arc::clone(&proc_log_clone);

                let _ = slint::invoke_from_event_loop({
                    let ui_weak = ui_handle.clone();
                    move || {
                        if let Some(ui) = ui_weak.upgrade() {
                            ui.set_splash_progress(prog);
                            ui.set_splash_status(s_status);

                            let l2 = ui.get_splash_log2();
                            let l3 = ui.get_splash_log3();
                            ui.set_splash_log1(l2);
                            ui.set_splash_log2(l3);
                            ui.set_splash_log3(s_log.clone());

                            proc_log_step.lock().unwrap().add_log(log_entry.to_string());
                        }
                    }
                });
            }

            // Animasi selesai (350ms seperti C# Task.Delay(350)), lalu tutup splash
            std::thread::sleep(std::time::Duration::from_millis(350));
            let _ = slint::invoke_from_event_loop({
                let ui_weak = ui_handle.clone();
                move || {
                    if let Some(ui) = ui_weak.upgrade() {
                        // Splash selesai: window kembali ke posisi +
                        // ukuran terakhir tersimpan (keputusan abeng
                        // 29 Nov 17:38). Tanpa kunci tersimpan, window
                        // tetap di tengah (fallback yang wajar — tidak
                        // ada posisi lama untuk dikembalikan).
                        if let Some((w, h)) = saved_win_size {
                            ui.window().set_size(slint::PhysicalSize::new(w, h));
                        }
                        if let Some((x, y)) = saved_win_pos {
                            ui.window()
                                .set_position(slint::PhysicalPosition::new(x, y));
                        }
                        ui.set_app_stage(slint::SharedString::from("main"));
                    }
                }
            });
        });
    }

    // ---- UPDATE SYSTEM (GitHub `bmachine-v*` utama, folder LAN cadangan) ----
    // Info update terakhir disimpan di sini supaya on_apply_update bisa
    // memasangnya (cek dan pasang adalah dua langkah terpisah).
    let last_update: std::sync::Arc<std::sync::Mutex<Option<local_update::UpdateInfo>>> =
        std::sync::Arc::new(std::sync::Mutex::new(None));
    {
        let ui_weak = ui.as_weak();
        let last_update = std::sync::Arc::clone(&last_update);
        ui.on_check_update(move || {
            let Some(ui) = ui_weak.upgrade() else {
                return;
            };
            let folder = ui.get_app_update_folder().to_string();
            let folder_opt = if folder.trim().is_empty() {
                None
            } else {
                Some(folder)
            };
            ui.set_app_update_status(slint::SharedString::from("Memeriksa update..."));
            let ui_weak = ui_weak.clone();
            // Clone Arc di dalam callback (bukan di luar): callback Slint
            // itu FnMut — Arc yang dipindah ke thread sekali akan hilang
            // untuk klik berikutnya.
            let last_update = std::sync::Arc::clone(&last_update);
            std::thread::spawn(move || {
                // Cek jaringan bisa makan waktu — jangan blokir UI.
                let (info, status) = LocalUpdateService::check(folder_opt.as_deref());
                let _ = slint::invoke_from_event_loop(move || {
                    if let Some(ui) = ui_weak.upgrade() {
                        if info.is_update_available {
                            *last_update.lock().unwrap() = Some(info.clone());
                            show_update_available(&ui, &info, &status);
                        } else {
                            ui.set_app_update_status(slint::SharedString::from(status.clone()));
                            ui.set_toast(slint::SharedString::from(status));
                        }
                    }
                });
            });
        });
    }

    {
        let ui_weak = ui.as_weak();
        let db_c = db.clone();
        let last_update = std::sync::Arc::clone(&last_update);
        ui.on_apply_update(move || {
            let info = last_update.lock().unwrap().clone();
            let Some(info) = info else {
                if let Some(ui) = ui_weak.upgrade() {
                    ui.set_toast(slint::SharedString::from(
                        "Belum ada info update — periksa update dulu.",
                    ));
                }
                return;
            };
            let ui_weak = ui_weak.clone();
            // Clone di dalam callback (FnMut): yang dipindah ke thread
            // sekali akan hilang untuk klik berikutnya.
            let db_c = db_c.clone();
            std::thread::spawn(move || {
                // Unduhan installer bisa besar — jangan blokir UI.
                let result = LocalUpdateService::apply(&info, &install_dir());
                let _ = slint::invoke_from_event_loop(move || {
                    if let Some(ui) = ui_weak.upgrade() {
                        ui.set_toast(slint::SharedString::from(result.message.clone()));
                        if result.ok && result.restart_required {
                            // Simpan posisi window dulu (process::exit
                            // melewatkan on_close_requested), lalu tutup
                            // supaya installer/helper bisa memasang update.
                            save_window_state_to_db(&db_c, &ui);
                            std::process::exit(0);
                        }
                    }
                });
            });
        });
    }

    {
        let ui_weak = ui.as_weak();
        ui.on_dismiss_update(move || {
            if let Some(ui) = ui_weak.upgrade() {
                ui.set_toast(slint::SharedString::from(
                    "Pembaruan ditunda — bisa diperiksa lagi di Settings → Tentang.",
                ));
            }
        });
    }

    // ---- Auto-check update saat startup (bila aktif di Settings) ----
    // Sekali saat aplikasi dibuka (+8 detik, di thread latar): hanya
    // membuka dialog bila memang ada versi baru; gagal jaringan = diam.
    {
        let ui_weak = ui.as_weak();
        let folder = ui.get_app_update_folder().to_string();
        let auto = ui.get_app_update_auto_check();
        let last_update = std::sync::Arc::clone(&last_update);
        std::thread::spawn(move || {
            if !auto {
                return;
            }
            std::thread::sleep(std::time::Duration::from_secs(8));
            let folder_opt = if folder.trim().is_empty() {
                None
            } else {
                Some(folder.as_str())
            };
            let (info, status) = LocalUpdateService::check(folder_opt);
            if !info.is_update_available {
                return;
            }
            let _ = slint::invoke_from_event_loop(move || {
                if let Some(ui) = ui_weak.upgrade() {
                    *last_update.lock().unwrap() = Some(info.clone());
                    show_update_available(&ui, &info, &status);
                }
            });
        });
    }

    {
        // Keluar via dialog juga menyimpan Configs.Window dulu —
        // process::exit melewatkan on_close_requested di atas.
        let ui_weak = ui.as_weak();
        let db_c = db.clone();
        ui.on_confirm_exit(move || {
            if let Some(ui) = ui_weak.upgrade() {
                save_window_state_to_db(&db_c, &ui);
            }
            std::process::exit(0);
        });
    }

    // ---- FASE 5: DOC TAB DYNAMICS ----
    // Tab DOC di Panel Samping + DocWindow terlepas di-wiring lewat
    // handler `on_doc_*` (lihat blok handler DOC di bawah, dekat
    // handler doc-add/doc-open/doc-remove) — DocManager asli dari
    // startup (`doc_mgr`), BUKAN manajer default sesaat seperti dulu
    // di sini (blok lama itu mati: add_tab/close_tab/write pada
    // manajer yang langsung dibuang).

    // ---- FASE 5: LOG PROGRESS WATCHER (live) ----
    // Thread nyata mem-poll file progress/result C# (%TEMP%\bmachine_*.json)
    // tiap ~150ms (throttle UI, bukan append per-baris) dan mendorong snapshot
    // (baris log terbaru + status + progress + label) ke panel log.
    {
        let ui_weak = ui.as_weak();
        let proc_log_w = Arc::clone(&proc_log);
        std::thread::spawn(move || {
            let mut last_prog_key: String = String::new();
            let mut last_snap: String = String::new();
            loop {
                std::thread::sleep(std::time::Duration::from_millis(150));
                let progress = ProcessLogService::check_progress_file();
                let result = ProcessLogService::check_result_file();

                // Catat step progress baru ke buffer log (dedupe via key).
                if let Some((cur, tot, file)) = &progress {
                    let key = format!("{}|{}", cur, tot);
                    if (*cur != 0 || !file.is_empty()) && key != last_prog_key {
                        last_prog_key = key.clone();
                        let pct = if *tot > 0 { *cur * 100 / *tot } else { 0 };
                        proc_log_w
                            .lock()
                            .unwrap()
                            .add_log(format!("Proses: {} ({}/{}, {}%)", file, cur, tot, pct));
                    }
                }

                // Status + progress + label untuk tampilan panel log.
                let (status, prog_val, label) = match (&progress, &result) {
                    (_, Some((ok, s))) => {
                        let st = if *ok { "DONE" } else { "ERROR" };
                        let lbl = format!("{}: {}", if *ok { "Selesai" } else { "Gagal" }, s);
                        (st.to_string(), 100, lbl)
                    }
                    (Some((cur, tot, file)), None) => {
                        let pct = if *tot > 0 { *cur * 100 / *tot } else { 0 };
                        (
                            "RUNNING".to_string(),
                            pct,
                            format!("{} ({}/{})", file, cur, tot),
                        )
                    }
                    (None, None) => ("IDLE".to_string(), 0, "Siap".to_string()),
                };

                // Dorong snapshot ke UI hanya bila berubah (hemat event loop).
                let lines = proc_log_w.lock().unwrap().get_display_lines(12);
                let snap = format!("{}|{}|{}|{}", status, prog_val, label, lines.len());
                if snap != last_snap {
                    last_snap = snap;
                    let lines_src: Vec<slint::SharedString> =
                        lines.into_iter().map(slint::SharedString::from).collect();
                    let s_status = slint::SharedString::from(status);
                    let s_label = slint::SharedString::from(label);
                    let _ = slint::invoke_from_event_loop({
                        let ui_w = ui_weak.clone();
                        move || {
                            if let Some(ui) = ui_w.upgrade() {
                                let model = slint::ModelRc::new(slint::VecModel::from(lines_src));
                                ui.set_log_lines(model);
                                ui.set_log_status(s_status);
                                ui.set_log_progress(prog_val);
                                ui.set_log_progress_label(s_label);
                            }
                        }
                    });
                }

                // Proses selesai (success/failed) -> hentikan watcher.
                if result.is_some() {
                    break;
                }
            }
        });
    }

    // Aksi panel log (nyata, bukan toast bohong).
    {
        let ui_weak = ui.as_weak();
        let proc_log_w = Arc::clone(&proc_log);
        ui.on_clear_log(move || {
            proc_log_w.lock().unwrap().clear();
            if let Some(ui) = ui_weak.upgrade() {
                ui.set_log_lines(slint::ModelRc::default());
                ui.set_log_status(slint::SharedString::from("IDLE"));
                ui.set_log_progress(0);
                ui.set_log_progress_label(slint::SharedString::from("Siap"));
            }
        });
    }
    {
        let ui_weak = ui.as_weak();
        let proc_log_w = Arc::clone(&proc_log);
        ui.on_copy_log(move || {
            let lines = proc_log_w.lock().unwrap().get_display_lines(1000);
            let dir = std::env::var("APPDATA")
                .map(|a| std::path::PathBuf::from(a).join("BMachine"))
                .unwrap_or_else(|_| std::env::temp_dir());
            let path = dir.join("bmachine_log.txt");
            match std::fs::write(&path, lines.join("\n")) {
                Ok(_) => {
                    let p = path.display().to_string();
                    let _ = slint::invoke_from_event_loop({
                        let ui_w = ui_weak.clone();
                        move || {
                            if let Some(ui) = ui_w.upgrade() {
                                ui.set_toast(slint::SharedString::from(format!(
                                    "Log disalin ke {}",
                                    p
                                )));
                            }
                        }
                    });
                }
                Err(e) => {
                    let _ = slint::invoke_from_event_loop({
                        let ui_w = ui_weak.clone();
                        move || {
                            if let Some(ui) = ui_w.upgrade() {
                                ui.set_toast(slint::SharedString::from(format!(
                                    "Gagal menyimpan log: {}",
                                    e
                                )));
                            }
                        }
                    });
                }
            }
        });
    }
    {
        let ui_weak = ui.as_weak();
        let proc_log_w = Arc::clone(&proc_log);
        ui.on_stop_log(move || {
            proc_log_w.lock().unwrap().add_log(
                "[WARNING] Stop diminta — belum ada proses aktif di port ini (Fase 6).".to_string(),
            );
            let _ = slint::invoke_from_event_loop({
                let ui_w = ui_weak.clone();
                move || {
                    if let Some(ui) = ui_w.upgrade() {
                        ui.set_log_status(slint::SharedString::from("IDLE"));
                        ui.set_log_progress(0);
                        ui.set_log_progress_label(slint::SharedString::from("Siap"));
                    }
                }
            });
        });
    }

    // ---- Explorer nyata (src/explorer.rs) ----
    // State bersama Explorer dibuat di awal main() (setelah bar_store);
    // di sini hanya inisialisasi show-hidden dari DB.
    {
        let mut st = explorer_state.lock().unwrap();
        st.show_hidden = ex_db_get(&db, "Configs.Explorer.ShowHiddenFiles") == "true";
    }

    // ---- Search rekursif (substring case-insensitive, `*`/`?` literal) ----
    // Jalan di thread latar; generasi membuang hasil basi (debounce 300ms
    // di Slint me-restart search — hasil query lama tidak boleh menimpa).
    // Urutan hasil: folder dulu, lalu shortcut, lalu file (tiap kelompok
    // name-asc). Cap 5000 (spec §2.4).
    {
        let ui_weak = ui.as_weak();
        let ex_state = explorer_state.clone();
        ui.on_ex_search(move |query, path| {
            let my_gen = {
                let mut st = ex_state.lock().unwrap();
                st.search_gen += 1;
                st.search_gen
            };
            let ui_w2 = ui_weak.clone();
            let ex2 = ex_state.clone();
            let root = PathBuf::from(path.as_str());
            let q = query.to_string();
            let show_hidden = ex_state.lock().map(|s| s.show_hidden).unwrap_or(false);
            std::thread::spawn(move || {
                let (hits, truncated) = explorer::search_recursive(&root, &q, show_hidden);
                let ui_w3 = ui_w2.clone();
                let _ = slint::invoke_from_event_loop(move || {
                    let Some(ui) = ui_w3.upgrade() else { return; };
                    let Ok(mut st) = ex2.lock() else { return; };
                    if st.search_gen != my_gen {
                        return; // hasil basi — query baru sudah jalan
                    }
                    st.searching = false;
                    let names: Vec<slint::SharedString> = hits
                        .iter()
                        .map(|h| slint::SharedString::from(h.name.as_str()))
                        .collect();
                    let kinds: Vec<slint::SharedString> = hits
                        .iter()
                        .map(|h| slint::SharedString::from(h.kind.as_str()))
                        .collect();
                    let exts: Vec<slint::SharedString> = hits
                        .iter()
                        .map(|h| slint::SharedString::from(h.ext.as_str()))
                        .collect();
                    let bases: Vec<slint::SharedString> = hits
                        .iter()
                        .map(|h| slint::SharedString::from(h.base.as_str()))
                        .collect();
                    let sizes: Vec<slint::SharedString> = hits
                        .iter()
                        .map(|h| slint::SharedString::from(h.size_display.as_str()))
                        .collect();
                    let dates: Vec<slint::SharedString> = hits
                        .iter()
                        .map(|h| slint::SharedString::from(h.date_display.as_str()))
                        .collect();
                    let previews: Vec<slint::SharedString> =
                        hits.iter().map(|_| slint::SharedString::new()).collect();
                    let locs: Vec<slint::SharedString> = hits
                        .iter()
                        .map(|h| slint::SharedString::from(h.loc.as_str()))
                        .collect();
                    let paths: Vec<slint::SharedString> = hits
                        .iter()
                        .map(|h| slint::SharedString::from(h.path.to_string_lossy().into_owned()))
                        .collect();
                    let half = (names.len() + 1) / 2;
                    ui.set_ex_sr_names(slint::ModelRc::new(slint::VecModel::from_slice(&names)));
                    ui.set_ex_sr_kinds(slint::ModelRc::new(slint::VecModel::from_slice(&kinds)));
                    ui.set_ex_sr_exts(slint::ModelRc::new(slint::VecModel::from_slice(&exts)));
                    ui.set_ex_sr_bases(slint::ModelRc::new(slint::VecModel::from_slice(&bases)));
                    ui.set_ex_sr_sizes(slint::ModelRc::new(slint::VecModel::from_slice(&sizes)));
                    ui.set_ex_sr_dates(slint::ModelRc::new(slint::VecModel::from_slice(&dates)));
                    ui.set_ex_sr_previews(slint::ModelRc::new(slint::VecModel::from_slice(
                        &previews,
                    )));
                    ui.set_ex_sr_locs(slint::ModelRc::new(slint::VecModel::from_slice(&locs)));
                    ui.set_ex_sr_paths(slint::ModelRc::new(slint::VecModel::from_slice(&paths)));
                    ui.set_ex_sr_half(half as i32);
                    ui.set_ex_sr_truncated(truncated);
                });
            });
        });
    }

    // ---- Type-ahead: indeks kanonis pertama yang diawali buffer ----
    {
        let ui_weak = ui.as_weak();
        let ex_state = explorer_state.clone();
        ui.on_ex_typeahead(move |path, buffer| {
            let Some(ui) = ui_weak.upgrade() else { return; };
            let st = ex_state.lock().unwrap();
            let b = buffer.to_lowercase();
            let p = PathBuf::from(path.as_str());
            let items = if p == st.cur_path {
                st.items.clone()
            } else {
                explorer::read_folder(&p, st.show_hidden)
            };
            let mut idx: i32 = -1;
            for (i, it) in items.iter().enumerate() {
                if it.name.to_lowercase().starts_with(&b) {
                    idx = i as i32;
                    break;
                }
            }
            ui.set_ex_ta_index(idx);
        });
    }

    // ---- Navigasi: load folder / parent / base-name / is-dir / index ----
    {
        let ui_weak = ui.as_weak();
        let ex_state = explorer_state.clone();
        let db_c = db.clone();
        // Clone untuk handler nav-up panel (closure di bawah me-move
        // aslinya ke on_ex_load_folder).
        let ui_weak_up = ui_weak.clone();
        let ex_state_up = ex_state.clone();
        let db_c_up = db_c.clone();
        ui.on_ex_load_folder(move |path| {
            let Some(ui) = ui_weak.upgrade() else {
                return false;
            };
            let mut st = ex_state.lock().unwrap();
            ex_load_folder(&ui, &mut st, &db_c, Path::new(path.as_str()))
        });
        // Naik satu tingkat dari folder saat ini (panel compact) —
        // tidak boleh di atas root Explorer (C# Up).
        ui.on_ex_nav_up(move || {
            let Some(ui) = ui_weak_up.upgrade() else {
                return;
            };
            let mut st = ex_state_up.lock().unwrap();
            let cur = st.cur_path.clone();
            let root = st.root_path.clone();
            if cur.as_os_str().is_empty() || cur == root {
                return;
            }
            if let Some(par) = cur.parent() {
                if !par.as_os_str().is_empty() {
                    let par = par.to_path_buf();
                    ex_load_folder(&ui, &mut st, &db_c_up, &par);
                }
            }
        });
    }
    ui.on_ex_parent(move |path| {
        let p = Path::new(path.as_str());
        match p.parent() {
            Some(par) if !par.as_os_str().is_empty() => {
                slint::SharedString::from(par.to_string_lossy().into_owned())
            }
            _ => slint::SharedString::new(),
        }
    });
    ui.on_ex_base_name(move |path| {
        let p = Path::new(path.as_str());
        match p.file_name() {
            Some(n) => slint::SharedString::from(n.to_string_lossy().into_owned()),
            None => slint::SharedString::from(path.as_str()),
        }
    });
    ui.on_ex_is_dir(move |path| Path::new(path.as_str()).is_dir());
    ui.on_ex_is_file(move |path| Path::new(path.as_str()).is_file());
    {
        let ex_state = explorer_state.clone();
        ui.on_ex_index_of(move |name| {
            let st = ex_state.lock().unwrap();
            for (i, it) in st.items.iter().enumerate() {
                if it.name == name.as_str() {
                    return i as i32;
                }
            }
            -1
        });
    }
    {
        let ex_state = explorer_state.clone();
        ui.on_ex_name_exists(move |name| {
            let st = ex_state.lock().unwrap();
            std::fs::symlink_metadata(st.cur_path.join(name.as_str())).is_ok()
        });
    }
    {
        let ui_weak = ui.as_weak();
        ui.on_ex_preview(move |path| {
            let Some(ui) = ui_weak.upgrade() else { return; };
            let text = std::fs::read_to_string(path.as_str())
                .map(|s| s.chars().take(4000).collect::<String>())
                .unwrap_or_default();
            ui.set_ex_preview_text(slint::SharedString::from(text));
        });
    }

    // ---- Buat folder / file baru ----
    {
        let ui_weak = ui.as_weak();
        let ex_state = explorer_state.clone();
        let db_c = db.clone();
        ui.on_ex_create_folder(move |dir, name| {
            let Some(ui) = ui_weak.upgrade() else {
                return false;
            };
            let name = name.trim().to_string();
            if name.is_empty() {
                ui.set_toast(slint::SharedString::from("Nama tidak boleh kosong."));
                return false;
            }
            if ex_bad_name(&name) {
                ui.set_toast(slint::SharedString::from(
                    "Nama tidak boleh mengandung / \\ : * ? \" < > |",
                ));
                return false;
            }
            let target = Path::new(dir.as_str()).join(&name);
            if std::fs::symlink_metadata(&target).is_ok() {
                ui.set_toast(slint::SharedString::from(format!("Nama sudah ada: {}", name)));
                return false;
            }
            match std::fs::create_dir(&target) {
                Ok(()) => {
                    let mut st = ex_state.lock().unwrap();
                    st.push_undo(explorer::UndoEntry {
                        kind: "new".to_string(),
                        name: format!("Buat folder {}", name),
                        pairs: vec![(PathBuf::new(), target)],
                    });
                    st.last_own_change = Some(Instant::now());
                    ex_reload_cur(&ui, &mut st, &db_c);
                    ui.set_toast(slint::SharedString::from(format!("Folder dibuat: {}", name)));
                    true
                }
                Err(e) => {
                    ui.set_toast(slint::SharedString::from(format!(
                        "Gagal membuat folder: {}",
                        e
                    )));
                    false
                }
            }
        });
    }
    {
        let ui_weak = ui.as_weak();
        let ex_state = explorer_state.clone();
        let db_c = db.clone();
        ui.on_ex_create_file(move |dir, name| {
            let Some(ui) = ui_weak.upgrade() else {
                return false;
            };
            let name = name.trim().to_string();
            if name.is_empty() {
                ui.set_toast(slint::SharedString::from("Nama tidak boleh kosong."));
                return false;
            }
            if ex_bad_name(&name) {
                ui.set_toast(slint::SharedString::from(
                    "Nama tidak boleh mengandung / \\ : * ? \" < > |",
                ));
                return false;
            }
            let target = Path::new(dir.as_str()).join(&name);
            if std::fs::symlink_metadata(&target).is_ok() {
                ui.set_toast(slint::SharedString::from(format!("Nama sudah ada: {}", name)));
                return false;
            }
            match std::fs::File::create(&target) {
                Ok(_) => {
                    let mut st = ex_state.lock().unwrap();
                    st.push_undo(explorer::UndoEntry {
                        kind: "new".to_string(),
                        name: format!("Buat file {}", name),
                        pairs: vec![(PathBuf::new(), target)],
                    });
                    st.last_own_change = Some(Instant::now());
                    ex_reload_cur(&ui, &mut st, &db_c);
                    ui.set_toast(slint::SharedString::from(format!("File dibuat: {}", name)));
                    true
                }
                Err(e) => {
                    ui.set_toast(slint::SharedString::from(format!("Gagal membuat file: {}", e)));
                    false
                }
            }
        });
    }

    // ---- Rename ----
    {
        let ui_weak = ui.as_weak();
        let ex_state = explorer_state.clone();
        let db_c = db.clone();
        ui.on_ex_rename(move |old_path, new_name| {
            let Some(ui) = ui_weak.upgrade() else {
                return false;
            };
            let old = PathBuf::from(old_path.as_str());
            let new_name = new_name.trim().to_string();
            let old_name = ex_display_name(&old);
            if new_name.is_empty() {
                ui.set_toast(slint::SharedString::from("Nama tidak boleh kosong."));
                return false;
            }
            if ex_bad_name(&new_name) {
                ui.set_toast(slint::SharedString::from(
                    "Nama tidak boleh mengandung / \\ : * ? \" < > |",
                ));
                return false;
            }
            let new = old.with_file_name(&new_name);
            if std::fs::symlink_metadata(&new).is_ok() {
                ui.set_toast(slint::SharedString::from(format!(
                    "Nama sudah ada: {}",
                    new_name
                )));
                return false;
            }
            match std::fs::rename(&old, &new) {
                Ok(()) => {
                    let mut st = ex_state.lock().unwrap();
                    st.push_undo(explorer::UndoEntry {
                        kind: "rename".to_string(),
                        name: format!("Rename {} → {}", old_name, new_name),
                        pairs: vec![(old, new)],
                    });
                    st.last_own_change = Some(Instant::now());
                    ex_reload_cur(&ui, &mut st, &db_c);
                    ui.set_toast(slint::SharedString::from(format!(
                        "Rename: {} → {}",
                        old_name, new_name
                    )));
                    true
                }
                Err(e) => {
                    ui.set_toast(slint::SharedString::from(format!("Gagal rename: {}", e)));
                    false
                }
            }
        });
    }

    // ---- Hapus (Recycle Bin sinkron; permanen via Task Monitor) ----
    {
        let ui_weak = ui.as_weak();
        let ex_state = explorer_state.clone();
        let db_c = db.clone();
        ui.on_ex_delete(move |joined, permanent| {
            let Some(ui) = ui_weak.upgrade() else {
                return false;
            };
            let paths = ex_split_joined(joined.as_str());
            if paths.is_empty() {
                ui.set_toast(slint::SharedString::from("Pilih item dulu."));
                return false;
            }
            if permanent {
                let total: u64 = paths.iter().map(|p| explorer::dir_size(p)).sum();
                let name = if paths.len() == 1 {
                    ex_display_name(&paths[0])
                } else {
                    format!("{} item", paths.len())
                };
                let ok = ex_spawn_task(
                    &ex_state,
                    "delete",
                    name,
                    paths,
                    PathBuf::new(),
                    false,
                    total,
                );
                if ok {
                    // Dorong TM langsung: task bisa selesai sebelum tick
                    // poll pertama (300ms), kalau tidak TM tak pernah muncul.
                    if let Ok(st) = ex_state.lock() {
                        ex_push_tasks(&ui, &st);
                    }
                    ui.set_toast(slint::SharedString::from(
                        "Menghapus permanen (lihat Task Monitor)…",
                    ));
                    true
                } else {
                    ui.set_toast(slint::SharedString::from("Task Monitor penuh (50 tugas)."));
                    false
                }
            } else {
                let mut done = 0usize;
                let mut failed = String::new();
                for p in &paths {
                    match platform::move_to_trash(&p.to_string_lossy()) {
                        Ok(()) => done += 1,
                        Err(e) => failed = e,
                    }
                }
                let mut st = ex_state.lock().unwrap();
                st.push_undo(explorer::UndoEntry {
                    kind: "recycle".to_string(),
                    name: format!("Hapus {} item", done),
                    pairs: vec![],
                });
                st.last_own_change = Some(Instant::now());
                ex_reload_cur(&ui, &mut st, &db_c);
                if done == paths.len() {
                    ui.set_toast(slint::SharedString::from(format!(
                        "Dipindahkan ke Recycle Bin: {} item.",
                        done
                    )));
                    true
                } else {
                    ui.set_toast(slint::SharedString::from(format!(
                        "Sebagian gagal dipindah ke Recycle Bin ({} dari {}): {}",
                        done,
                        paths.len(),
                        failed
                    )));
                    done > 0
                }
            }
        });
    }

    // ---- Duplikat (1–100 salinan, "x - Copy" berurutan) ----
    {
        let ui_weak = ui.as_weak();
        let ex_state = explorer_state.clone();
        ui.on_ex_duplicate(move |path, count| {
            let Some(ui) = ui_weak.upgrade() else {
                return false;
            };
            let src = PathBuf::from(path.as_str());
            let count = (count.max(1).min(100)) as usize;
            let Some(parent) = src.parent().map(|p| p.to_path_buf()) else {
                return false;
            };
            let name = ex_display_name(&src);
            let total = explorer::dir_size(&src) * count as u64;
            // srcs = src diulang N kali -> worker copy membuat N salinan
            // berurutan dengan dedup ("x - Copy", "x - Copy (2)", ...).
            let srcs = vec![src.clone(); count];
            let ok = ex_spawn_task(
                &ex_state,
                "copy",
                format!("Duplikat {} ({} salinan)", name, count),
                srcs,
                parent,
                false,
                total,
            );
            if ok {
                // Dorong TM langsung (lihat delete: task cepat selesai
                // sebelum tick poll pertama).
                if let Ok(st) = ex_state.lock() {
                    ex_push_tasks(&ui, &st);
                }
                ui.set_toast(slint::SharedString::from(format!(
                    "Menduplikasi {} ({} salinan)…",
                    name, count
                )));
                true
            } else {
                ui.set_toast(slint::SharedString::from("Task Monitor penuh (50 tugas)."));
                false
            }
        });
    }

    // ---- Clipboard: copy / cut / paste ----
    {
        let ui_weak = ui.as_weak();
        let ex_state = explorer_state.clone();
        ui.on_ex_clipboard(move |joined, mode| {
            let Some(ui) = ui_weak.upgrade() else {
                return false;
            };
            let paths = ex_split_joined(joined.as_str());
            if paths.is_empty() {
                ui.set_toast(slint::SharedString::from("Pilih item dulu."));
                return false;
            }
            let mut st = ex_state.lock().unwrap();
            st.clipboard_src = st.cur_path.clone();
            st.clipboard = paths.clone();
            st.clipboard_mode = mode.to_string();
            ui.set_ex_cb_count(paths.len() as i32);
            ui.set_toast(slint::SharedString::from(if mode.as_str() == "cut" {
                format!("Dipotong: {} item.", paths.len())
            } else {
                format!("Disalin: {} item.", paths.len())
            }));
            true
        });
    }
    {
        let ui_weak = ui.as_weak();
        let ex_state = explorer_state.clone();
        ui.on_ex_paste(move || {
            let Some(ui) = ui_weak.upgrade() else {
                return false;
            };
            let (srcs, mode, src_folder) = {
                let st = ex_state.lock().unwrap();
                (
                    st.clipboard.clone(),
                    st.clipboard_mode.clone(),
                    st.clipboard_src.clone(),
                )
            };
            if srcs.is_empty() {
                ui.set_toast(slint::SharedString::from("Clipboard kosong."));
                return false;
            }
            let dst = ex_state.lock().unwrap().cur_path.clone();
            if dst.as_os_str().is_empty() {
                ui.set_toast(slint::SharedString::from("Buka folder dulu."));
                return false;
            }
            if mode == "cut" && src_folder == dst {
                ui.set_toast(slint::SharedString::from("Sudah di folder ini"));
                return false;
            }
            for s in &srcs {
                if explorer::ExplorerState::is_inside(s, &dst) {
                    ui.set_toast(slint::SharedString::from(
                        "Tidak bisa paste folder ke dalam folder itu sendiri.",
                    ));
                    return false;
                }
            }
            if mode == "cut" {
                // C# MoveFileBackground: folder ke folder yang sudah ada =
                // merge, file ke file yang sudah ada = timpa. Yang diblok
                // hanya benturan jenis (folder vs file).
                for s in &srcs {
                    if let Some(n) = s.file_name() {
                        let t = dst.join(n);
                        if t.exists() {
                            let both_dir = s.is_dir() && t.is_dir();
                            let both_file = s.is_file() && t.is_file();
                            if !both_dir && !both_file {
                                ui.set_toast(slint::SharedString::from(format!(
                                    "\"{}\" benturan jenis dengan yang ada di folder tujuan",
                                    n.to_string_lossy()
                                )));
                                return false;
                            }
                        }
                    }
                }
            }
            let is_cut = mode == "cut";
            let kind = if is_cut { "move" } else { "copy" };
            let total: u64 = srcs.iter().map(|p| explorer::dir_size(p)).sum();
            let name = if srcs.len() == 1 {
                ex_display_name(&srcs[0])
            } else {
                format!("{} item", srcs.len())
            };
            let ok = ex_spawn_task(&ex_state, kind, name, srcs, dst, is_cut, total);
            if ok {
                // Dorong TM langsung (lihat delete: task cepat selesai
                // sebelum tick poll pertama).
                if let Ok(st) = ex_state.lock() {
                    ex_push_tasks(&ui, &st);
                }
                ui.set_toast(slint::SharedString::from(if is_cut {
                    "Memindahkan (lihat Task Monitor)…"
                } else {
                    "Menyalin (lihat Task Monitor)…"
                }));
                true
            } else {
                ui.set_toast(slint::SharedString::from("Task Monitor penuh (50 tugas)."));
                false
            }
        });
    }

    // ---- Undo (maks 50, C# UndoStack) ----
    {
        let ui_weak = ui.as_weak();
        let ex_state = explorer_state.clone();
        let db_c = db.clone();
        ui.on_ex_undo(move || {
            let Some(ui) = ui_weak.upgrade() else {
                return false;
            };
            let entry = {
                let mut st = ex_state.lock().unwrap();
                st.undo.pop()
            };
            let Some(entry) = entry else {
                ui.set_toast(slint::SharedString::from("Tidak ada yang bisa di-undo."));
                return false;
            };
            match entry.kind.as_str() {
                "recycle" => {
                    ui.set_toast(slint::SharedString::from(
                        "Sudah di Recycle Bin — restore dari sana.",
                    ));
                    true
                }
                "new" | "copy" => {
                    let mut ok = true;
                    for (_, to) in &entry.pairs {
                        let cancel = AtomicBool::new(false);
                        let paused = AtomicBool::new(false);
                        let prog = Arc::new(Mutex::new(explorer::Progress::new(0)));
                        if explorer::delete_recursive(to, &cancel, &paused, &prog).is_err() {
                            ok = false;
                        }
                    }
                    let mut st = ex_state.lock().unwrap();
                    st.last_own_change = Some(Instant::now());
                    ex_reload_cur(&ui, &mut st, &db_c);
                    ui.set_toast(slint::SharedString::from(format!(
                        "Undo: {} {}.",
                        entry.name,
                        if ok { "dibatalkan" } else { "sebagian gagal" }
                    )));
                    ok
                }
                "rename" | "move" => {
                    let mut ok = true;
                    for (from, to) in &entry.pairs {
                        if std::fs::rename(to, from).is_err() {
                            ok = false;
                        }
                    }
                    let mut st = ex_state.lock().unwrap();
                    st.last_own_change = Some(Instant::now());
                    ex_reload_cur(&ui, &mut st, &db_c);
                    // Seleksi mengikuti item yang dipulihkan (nama asal);
                    // view menyeleksi ulang via changed ex-undo-select.
                    if ok {
                        if let Some((from, _)) = entry.pairs.first() {
                            ui.set_ex_undo_select(slint::SharedString::from(
                                ex_display_name(from),
                            ));
                        }
                    }
                    ui.set_toast(slint::SharedString::from(format!(
                        "Undo: {} {}.",
                        entry.name,
                        if ok { "dibatalkan" } else { "sebagian gagal" }
                    )));
                    ok
                }
                // Batch rename dibalikkan BERURUTAN TERBALIK (C# §2.7).
                "batchrename" => {
                    let mut ok = true;
                    for (from, to) in entry.pairs.iter().rev() {
                        if std::fs::rename(to, from).is_err() {
                            ok = false;
                        }
                    }
                    let mut st = ex_state.lock().unwrap();
                    st.last_own_change = Some(Instant::now());
                    ex_reload_cur(&ui, &mut st, &db_c);
                    ui.set_toast(slint::SharedString::from(format!(
                        "Undo: {} {}.",
                        entry.name,
                        if ok { "dibatalkan" } else { "sebagian gagal" }
                    )));
                    ok
                }
                _ => true,
            }
        });
    }

    // ---- Buka file (aplikasi default; .psd/.tif/.webp = Photoshop
    // smart-open di C# — bridge Photoshop belum ada di port, jadi dibuka
    // di aplikasi default + toast jujur) ----
    {
        let ui_weak = ui.as_weak();
        ui.on_ex_open_file(move |path, ext| {
            let Some(ui) = ui_weak.upgrade() else {
                return false;
            };
            let name = ex_display_name(Path::new(path.as_str()));
            // Panel compact memanggil dengan ext "" — turunkan dari path.
            let ext = if ext.as_str().is_empty() {
                Path::new(path.as_str())
                    .extension()
                    .map(|e| format!(".{}", e.to_string_lossy().to_lowercase()))
                    .unwrap_or_default()
            } else {
                ext.to_lowercase()
            };
            match platform::open_path(path.as_str()) {
                Ok(()) => {
                    if matches!(ext.as_str(), ".psd" | ".tif" | ".tiff" | ".webp") {
                        ui.set_toast(slint::SharedString::from(format!(
                            "Photoshop smart-open belum tersedia — dibuka di aplikasi default: {}",
                            name
                        )));
                    } else {
                        ui.set_toast(slint::SharedString::from(format!(
                            "Dibuka di aplikasi default: {}",
                            name
                        )));
                    }
                    true
                }
                Err(e) => {
                    ui.set_toast(slint::SharedString::from(format!("Gagal membuka: {}", e)));
                    false
                }
            }
        });
    }

    // ---- Panel Samping: grup TAMBAHAN MASTER + DOKUMEN (28 Nov 2026) ----
    // Indeks callback am-* = indeks TAMPILAN (hasil filter master-search);
    // dipetakan ke indeks asli lewat panel_master_view.
    {
        let ui_weak = ui.as_weak();
        let db_c = db.clone();
        let master_c = panel_master.clone();
        let docs_c = panel_docs.clone();
        let view_c = panel_master_view.clone();
        let tree_c = master_tree_state.clone();
        let main_c = master_main_path.clone();
        ui.on_am_add(move || {
            let Some(ui) = ui_weak.upgrade() else { return };
            match platform::pick_folder("Pilih folder master tambahan") {
                platform::PickResult::Cancelled => {}
                platform::PickResult::Unavailable(msg) => {
                    ui.set_toast(slint::SharedString::from(msg));
                }
                platform::PickResult::Picked(path) => {
                    let mut list = master_c.lock().unwrap();
                    if list.iter().any(|e| e.path.eq_ignore_ascii_case(&path)) {
                        ui.set_toast(slint::SharedString::from(
                            "Folder itu sudah ada di daftar master tambahan.",
                        ));
                        return;
                    }
                    let name = panel_extra::AdditionalMasterEntry::new(&path).display_name();
                    list.push(panel_extra::AdditionalMasterEntry::new(&path));
                    persist_additional_master(&db_c, &list);
                    drop(list);
                    repush_panel_extra(&ui, &master_c, &docs_c, &view_c, &tree_c, &main_c);
                    ui.set_toast(slint::SharedString::from(format!(
                        "Master tambahan ditambahkan: {}",
                        name
                    )));
                }
            }
        });
    }
    {
        let ui_weak = ui.as_weak();
        let db_c = db.clone();
        let master_c = panel_master.clone();
        let docs_c = panel_docs.clone();
        let view_c = panel_master_view.clone();
        let tree_c = master_tree_state.clone();
        let main_c = master_main_path.clone();
        ui.on_am_delete(move |view_idx| {
            let Some(ui) = ui_weak.upgrade() else { return };
            let Some(real) = panel_master_real_idx(&view_c, view_idx) else { return };
            let mut list = master_c.lock().unwrap();
            if real >= list.len() {
                return;
            }
            let name = list[real].display_name();
            list.remove(real);
            persist_additional_master(&db_c, &list);
            drop(list);
            repush_panel_extra(&ui, &master_c, &docs_c, &view_c, &tree_c, &main_c);
            ui.set_toast(slint::SharedString::from(format!(
                "Master tambahan dihapus: {}",
                name
            )));
        });
    }
    {
        let ui_weak = ui.as_weak();
        let db_c = db.clone();
        let master_c = panel_master.clone();
        let docs_c = panel_docs.clone();
        let view_c = panel_master_view.clone();
        let tree_c = master_tree_state.clone();
        let main_c = master_main_path.clone();
        ui.on_am_move(move |view_idx, dir| {
            let Some(ui) = ui_weak.upgrade() else { return };
            // Tukar posisi dua entri ASLI yang bersebelahan di tampilan
            // (tetap benar saat search memfilter — yang ditukar adalah
            // tetangga yang terlihat, bukan tetangga di daftar penuh).
            let (a, b) = {
                let map = view_c.lock().unwrap();
                let Some(&ra) = map.get(view_idx as usize) else { return };
                let Some(&rb) = map.get((view_idx + dir) as usize) else {
                    return;
                };
                (ra, rb)
            };
            if a == b {
                return;
            }
            let mut list = master_c.lock().unwrap();
            if a < list.len() && b < list.len() {
                list.swap(a, b);
                persist_additional_master(&db_c, &list);
                drop(list);
                repush_panel_extra(&ui, &master_c, &docs_c, &view_c, &tree_c, &main_c);
            }
        });
    }
    // Drag-and-drop reorder Tambahan Master (C#
    // `MoveAdditionalMasterPathAsync` + `MoveToDropTarget` di
    // PathSettingsView: newIndex = before ? target : target+1;
    // old < new → new-1). Indeks dari Slint = indeks TAMPILAN.
    {
        let ui_weak = ui.as_weak();
        let db_c = db.clone();
        let master_c = panel_master.clone();
        let docs_c = panel_docs.clone();
        let view_c = panel_master_view.clone();
        let tree_c = master_tree_state.clone();
        let main_c = master_main_path.clone();
        ui.on_am_drag_drop(move |drag_view_idx, target_view_idx, before| {
            let Some(ui) = ui_weak.upgrade() else { return };
            let (old_real, target_real) = {
                let map = view_c.lock().unwrap();
                let Some(&o) = map.get(drag_view_idx as usize) else { return };
                let Some(&t) = map.get(target_view_idx as usize) else { return };
                (o, t)
            };
            if old_real == target_real {
                return;
            }
            let mut list = master_c.lock().unwrap();
            let len = list.len();
            if old_real >= len || target_real >= len {
                return;
            }
            let mut new_index = if before { target_real } else { target_real + 1 };
            if old_real < new_index {
                new_index -= 1;
            }
            if old_real == new_index || new_index >= len {
                return;
            }
            let item = list.remove(old_real);
            list.insert(new_index, item);
            persist_additional_master(&db_c, &list);
            drop(list);
            repush_panel_extra(&ui, &master_c, &docs_c, &view_c, &tree_c, &main_c);
        });
    }
    {
        let ui_weak = ui.as_weak();
        let db_c = db.clone();
        let master_c = panel_master.clone();
        let docs_c = panel_docs.clone();
        let view_c = panel_master_view.clone();
        let tree_c = master_tree_state.clone();
        let main_c = master_main_path.clone();
        ui.on_am_set_name(move |view_idx, name| {
            let Some(ui) = ui_weak.upgrade() else { return };
            let name = name.trim().to_string();
            if name.is_empty() {
                ui.set_toast(slint::SharedString::from("Nama tidak boleh kosong."));
                return;
            }
            let Some(real) = panel_master_real_idx(&view_c, view_idx) else { return };
            let mut list = master_c.lock().unwrap();
            if real >= list.len() {
                return;
            }
            list[real].name = name;
            persist_additional_master(&db_c, &list);
            drop(list);
            repush_panel_extra(&ui, &master_c, &docs_c, &view_c, &tree_c, &main_c);
        });
    }
    {
        let ui_weak = ui.as_weak();
        let db_c = db.clone();
        let master_c = panel_master.clone();
        let docs_c = panel_docs.clone();
        let view_c = panel_master_view.clone();
        let tree_c = master_tree_state.clone();
        let main_c = master_main_path.clone();
        ui.on_am_set_path(move |view_idx, path| {
            let Some(ui) = ui_weak.upgrade() else { return };
            let path = path.trim().to_string();
            if path.is_empty() {
                ui.set_toast(slint::SharedString::from("Path tidak boleh kosong."));
                return;
            }
            let Some(real) = panel_master_real_idx(&view_c, view_idx) else { return };
            let mut list = master_c.lock().unwrap();
            if real >= list.len() {
                return;
            }
            // Ala C#: bila nama lama adalah nama folder otomatis, nama ikut
            // path baru.
            let old_auto = panel_extra::folder_name(&list[real].path);
            if list[real].name.trim().is_empty() || list[real].name == old_auto {
                list[real].name = panel_extra::folder_name(&path);
            }
            list[real].path = path.clone();
            persist_additional_master(&db_c, &list);
            drop(list);
            repush_panel_extra(&ui, &master_c, &docs_c, &view_c, &tree_c, &main_c);
            if !Path::new(&path).exists() {
                ui.set_toast(slint::SharedString::from(
                    "Path disimpan, tapi folder itu tidak ada di disk.",
                ));
            }
        });
    }
    {
        let ui_weak = ui.as_weak();
        let db_c = db.clone();
        let master_c = panel_master.clone();
        let docs_c = panel_docs.clone();
        let view_c = panel_master_view.clone();
        let tree_c = master_tree_state.clone();
        let main_c = master_main_path.clone();
        ui.on_am_cycle_color(move |view_idx| {
            let Some(ui) = ui_weak.upgrade() else { return };
            let Some(real) = panel_master_real_idx(&view_c, view_idx) else { return };
            let mut list = master_c.lock().unwrap();
            if real >= list.len() {
                return;
            }
            let cur = list[real].effective_color();
            list[real].color = panel_extra::next_color(&cur);
            persist_additional_master(&db_c, &list);
            drop(list);
            repush_panel_extra(&ui, &master_c, &docs_c, &view_c, &tree_c, &main_c);
        });
    }
    {
        let ui_weak = ui.as_weak();
        let db_c = db.clone();
        let master_c = panel_master.clone();
        let docs_c = panel_docs.clone();
        let view_c = panel_master_view.clone();
        let tree_c = master_tree_state.clone();
        let main_c = master_main_path.clone();
        ui.on_am_cycle_icon(move |view_idx| {
            let Some(ui) = ui_weak.upgrade() else { return };
            let Some(real) = panel_master_real_idx(&view_c, view_idx) else { return };
            let mut list = master_c.lock().unwrap();
            if real >= list.len() {
                return;
            }
            let cur = list[real].effective_icon();
            list[real].icon = panel_extra::next_icon(&cur);
            persist_additional_master(&db_c, &list);
            drop(list);
            repush_panel_extra(&ui, &master_c, &docs_c, &view_c, &tree_c, &main_c);
        });
    }
    {
        let ui_weak = ui.as_weak();
        let db_c = db.clone();
        let master_c = panel_master.clone();
        let docs_c = panel_docs.clone();
        let view_c = panel_master_view.clone();
        let tree_c = master_tree_state.clone();
        let main_c = master_main_path.clone();
        ui.on_am_pick_path(move |view_idx| {
            let Some(ui) = ui_weak.upgrade() else { return };
            let Some(real) = panel_master_real_idx(&view_c, view_idx) else { return };
            match platform::pick_folder("Pilih folder master") {
                platform::PickResult::Cancelled => {}
                platform::PickResult::Unavailable(msg) => {
                    ui.set_toast(slint::SharedString::from(msg));
                }
                platform::PickResult::Picked(path) => {
                    let mut list = master_c.lock().unwrap();
                    if real >= list.len() {
                        return;
                    }
                    let old_auto = panel_extra::folder_name(&list[real].path);
                    if list[real].name.trim().is_empty() || list[real].name == old_auto {
                        list[real].name = panel_extra::folder_name(&path);
                    }
                    list[real].path = path;
                    persist_additional_master(&db_c, &list);
                    drop(list);
                    repush_panel_extra(&ui, &master_c, &docs_c, &view_c, &tree_c, &main_c);
                }
            }
        });
    }
    {
        let ui_weak = ui.as_weak();
        let master_c = panel_master.clone();
        let docs_c = panel_docs.clone();
        let view_c = panel_master_view.clone();
        let tree_c = master_tree_state.clone();
        let main_c = master_main_path.clone();
        ui.on_am_search_changed(move || {
            let Some(ui) = ui_weak.upgrade() else { return };
            repush_panel_extra(&ui, &master_c, &docs_c, &view_c, &tree_c, &main_c);
        });
    }
    // -- Master Browser tree (Panel Samping tab MASTER) --
    // Chevron = expand/collapse; klik baris = pilih. Klik ganda
    // dideteksi di Rust (pola BATCH — Slint `TouchArea.double-clicked`
    // tidak bisa diandalkan karena model `mb-rows` diganti wholesale
    // tiap push): folder = expand/collapse, file = salin ke folder
    // output Forja aktif (C# `CopyMasterFileCommand`).
    {
        let ui_weak = ui.as_weak();
        let tree_c = master_tree_state.clone();
        ui.on_mb_toggle_expand(move |path| {
            let Some(ui) = ui_weak.upgrade() else { return };
            let mut t = tree_c.lock().unwrap();
            if t.toggle_expand(path.as_str()) {
                push_master_tree_to_ui(&ui, &t);
            }
        });
    }
    {
        let ui_weak = ui.as_weak();
        let tree_c = master_tree_state.clone();
        let st = batch_state.clone();
        let batch_c = batch_win_cell.clone();
        ui.on_mb_row_clicked(move |path| {
            let Some(ui) = ui_weak.upgrade() else { return };
            let is_dbl = batch::is_double_click(
                &mut MASTER_LAST_CLICK.lock().unwrap(),
                "MASTER",
                path.as_str(),
                std::time::Instant::now(),
            );
            if !is_dbl {
                let mut t = tree_c.lock().unwrap();
                t.select(path.as_str());
                push_master_tree_to_ui(&ui, &t);
                return;
            }
            let (is_dir, name) = {
                let t = tree_c.lock().unwrap();
                match t.find_node(path.as_str()) {
                    Some(n) => (n.is_dir, n.name.clone()),
                    None => return,
                }
            };
            if is_dir {
                let mut t = tree_c.lock().unwrap();
                if t.toggle_expand(path.as_str()) {
                    push_master_tree_to_ui(&ui, &t);
                }
                return;
            }
            let target = {
                let s = st.lock().unwrap();
                s.roots.first().map(|r| r.output_path.clone())
            };
            let Some(target) = target else {
                ui.set_toast(slint::SharedString::from(
                    "Buka folder sekolah di Forja dulu supaya ada folder tujuan.",
                ));
                return;
            };
            // Folder output dibuat bila belum ada (aliran BATCH juga
            // membuatnya saat pertama menulis output; C# menolak bila
            // target tidak ada — port memilih membuat, dicatat di
            // PERUBAHAN.md).
            // Guard: target harus absolut. Bila LocalOutput belum
            // diatur, predict_output_path mengembalikan path relatif
            // (tergantung CWD — pernah membuat folder `sekolah-src`
            // di dalam repo saat tes) — tolak dengan toast jelas
            // daripada menulis ke lokasi sembarang.
            if !target.is_absolute() {
                ui.set_toast(slint::SharedString::from(
                    "Folder output lokal belum diatur — atur di Settings → Paths dulu.",
                ));
                return;
            }
            if let Err(e) = std::fs::create_dir_all(&target) {
                ui.set_toast(slint::SharedString::from(format!(
                    "Folder tujuan tidak bisa dibuat: {}",
                    e
                )));
                return;
            }
            match master_tree::copy_master_file(std::path::Path::new(path.as_str()), &target) {
                Ok(dest) => {
                    {
                        let mut s = st.lock().unwrap();
                        batch::rescan_all(&mut s.roots);
                        // PR #9: file disalin ke output -> hitungan basi.
                        s.invalidate_counts();
                    }
                    push_batch_to_ui(&ui, &st.lock().unwrap(), &batch_c);
                    ui.set_toast(slint::SharedString::from(format!(
                        "Disalin: {} → {}",
                        name,
                        dest.parent()
                            .map(|p| p.to_string_lossy().into_owned())
                            .unwrap_or_default()
                    )));
                }
                Err(e) => {
                    ui.set_toast(slint::SharedString::from(e));
                }
            }
        });
    }
    {
        let ui_weak = ui.as_weak();
        let db_c = db.clone();
        let master_c = panel_master.clone();
        let docs_c = panel_docs.clone();
        let view_c = panel_master_view.clone();
        let tree_c = master_tree_state.clone();
        let main_c = master_main_path.clone();
        ui.on_doc_add(move || {
            let Some(ui) = ui_weak.upgrade() else { return };
            match platform::pick_file(
                "Pilih dokumen",
                "Dokumen (*.doc;*.docx;*.pdf)|*.doc;*.docx;*.pdf",
            ) {
                platform::PickResult::Cancelled => {}
                platform::PickResult::Unavailable(msg) => {
                    ui.set_toast(slint::SharedString::from(msg));
                }
                platform::PickResult::Picked(path) => {
                    if !panel_extra::is_document_path(&path) {
                        ui.set_toast(slint::SharedString::from(
                            "Bukan dokumen (.doc / .docx / .pdf).",
                        ));
                        return;
                    }
                    let mut list = docs_c.lock().unwrap();
                    if list.iter().any(|d| d.path.eq_ignore_ascii_case(&path)) {
                        ui.set_toast(slint::SharedString::from(
                            "Dokumen itu sudah ada di daftar.",
                        ));
                        return;
                    }
                    let name = panel_extra::DokumenEntry { path: path.clone() }.file_name();
                    list.push(panel_extra::DokumenEntry { path });
                    persist_panel_docs(&db_c, &list);
                    drop(list);
                    repush_panel_extra(&ui, &master_c, &docs_c, &view_c, &tree_c, &main_c);
                    ui.set_toast(slint::SharedString::from(format!(
                        "Dokumen ditambahkan: {}",
                        name
                    )));
                }
            }
        });
    }
    {
        let ui_weak = ui.as_weak();
        let docs_c = panel_docs.clone();
        ui.on_doc_open(move |idx| {
            let Some(ui) = ui_weak.upgrade() else { return };
            let Some(entry) = docs_c.lock().unwrap().get(idx as usize).cloned() else {
                return;
            };
            if !Path::new(&entry.path).exists() {
                ui.set_toast(slint::SharedString::from(format!(
                    "File tidak ditemukan: {}",
                    entry.file_name()
                )));
                return;
            }
            match platform::open_path(&entry.path) {
                Ok(()) => {
                    ui.set_toast(slint::SharedString::from(format!(
                        "Dibuka di aplikasi default: {}",
                        entry.file_name()
                    )));
                }
                Err(e) => {
                    ui.set_toast(slint::SharedString::from(format!("Gagal membuka: {}", e)));
                }
            }
        });
    }
    {
        let ui_weak = ui.as_weak();
        let db_c = db.clone();
        let master_c = panel_master.clone();
        let docs_c = panel_docs.clone();
        let view_c = panel_master_view.clone();
        let tree_c = master_tree_state.clone();
        let main_c = master_main_path.clone();
        ui.on_doc_remove(move |idx| {
            let Some(ui) = ui_weak.upgrade() else { return };
            let mut list = docs_c.lock().unwrap();
            if idx < 0 || (idx as usize) >= list.len() {
                return;
            }
            let name = list[idx as usize].file_name();
            list.remove(idx as usize);
            persist_panel_docs(&db_c, &list);
            drop(list);
            repush_panel_extra(&ui, &master_c, &docs_c, &view_c, &tree_c, &main_c);
            ui.set_toast(slint::SharedString::from(format!(
                "Dokumen dihapus dari daftar: {}",
                name
            )));
        });
    }

    // ---- Panel DOC: Instan Redaksi — tab + window mengambang ----
    // (28 Nov 2026; spesifikasi C# di EXPLORER_SPEC.md bagian Tab DOC;
    // pola tear-off = BATCH c208473, DESIGN_SYSTEM.md §16.10.)
    // Satu-satunya sumber kebenaran = DocManager (`doc_mgr`) + prop
    // AppWindow; DocWindow hanya cermin (sync_doc_to_open_window).
    // Catatan: edit dari DocWindow TIDAK memperbarui prop AppWindow
    // otomatis (window terpisah, tanpa binding .slint) — handler di
    // sini memakai argumen callback sebagai nilai baru, lalu set prop
    // AppWindow secara eksplisit sebelum persist + sync balik.
    {
        let ui_weak = ui.as_weak();
        let db_c = db.clone();
        let mgr_c = doc_mgr.clone();
        ui.on_doc_open_settings(move || {
            let Some(ui) = ui_weak.upgrade() else { return };
            open_doc_settings_window(&ui_weak, &db_c, &mgr_c);
            let _ = ui;
        });
    }
    {
        let ui_weak = ui.as_weak();
        let doc_c = doc_win_cell.clone();
        let db_c = db.clone();
        ui.on_doc_pop_out(move || {
            let Some(ui) = ui_weak.upgrade() else { return };
            detach_doc_window(&ui, &doc_c, &db_c, None);
        });
    }
    {
        let ui_weak = ui.as_weak();
        let doc_c = doc_win_cell.clone();
        let db_c = db.clone();
        ui.on_doc_tear_off(move |x, y| {
            let Some(ui) = ui_weak.upgrade() else { return };
            let win = ui.window();
            let pos = win.position();
            let scale = win.scale_factor();
            let px = pos.x + (x * scale) as i32;
            let py = pos.y + (y * scale) as i32;
            let nx = (px - (240.0 * scale) as i32).max(0);
            let ny = (py - (14.0 * scale) as i32).max(0);
            detach_doc_window(&ui, &doc_c, &db_c, Some((nx, ny)));
        });
    }
    {
        let ui_weak = ui.as_weak();
        let doc_c = doc_win_cell.clone();
        let db_c = db.clone();
        ui.on_doc_dock(move || {
            let Some(ui) = ui_weak.upgrade() else { return };
            dock_doc_window(&ui, &doc_c, &db_c);
        });
    }
    {
        let ui_weak = ui.as_weak();
        let db_c = db.clone();
        let mgr_c = doc_mgr.clone();
        let doc_c = doc_win_cell.clone();
        ui.on_doc_toggle_second_logo(move || {
            let Some(ui) = ui_weak.upgrade() else { return };
            let second = {
                let mut mgr = mgr_c.lock().unwrap();
                if let Some(t) = mgr.active_tab_mut() {
                    t.show_second_logo = !t.show_second_logo;
                }
                let s = mgr.active_tab().map(|t| t.show_second_logo).unwrap_or(false);
                persist_doc_tabs(&db_c, &mgr);
                s
            };
            ui.set_doc_show_second_logo(second);
            ui.set_toast(slint::SharedString::from(if second {
                "Logo alternatif ditampilkan."
            } else {
                "Logo alternatif disembunyikan."
            }));
            sync_doc_to_open_window(&doc_c, &ui);
        });
    }
    {
        let ui_weak = ui.as_weak();
        let db_c = db.clone();
        let mgr_c = doc_mgr.clone();
        let doc_c = doc_win_cell.clone();
        ui.on_doc_reset(move || {
            let Some(ui) = ui_weak.upgrade() else { return };
            {
                let mut mgr = mgr_c.lock().unwrap();
                mgr.reset_active();
                persist_doc_tabs(&db_c, &mgr);
                push_doc_to_ui(&ui, &mgr);
            }
            sync_doc_to_open_window(&doc_c, &ui);
            ui.set_toast(slint::SharedString::from("Redaksi direset."));
        });
    }
    {
        let ui_weak = ui.as_weak();
        let mgr_c = doc_mgr.clone();
        ui.on_doc_sync(move || {
            let Some(ui) = ui_weak.upgrade() else { return };
            let mgr = mgr_c.lock().unwrap();
            match mgr.write_doc_info_json(mgr.active_index) {
                Ok(path) => {
                    ui.set_toast(slint::SharedString::from(format!(
                        "doc_info.json ditulis: {}",
                        path.display()
                    )));
                }
                Err(e) => {
                    ui.set_toast(slint::SharedString::from(e));
                }
            }
        });
    }
    {
        let ui_weak = ui.as_weak();
        let db_c = db.clone();
        let mgr_c = doc_mgr.clone();
        let doc_c = doc_win_cell.clone();
        ui.on_doc_tab_add(move || {
            let Some(ui) = ui_weak.upgrade() else { return };
            {
                let mut mgr = mgr_c.lock().unwrap();
                mgr.add_tab();
                persist_doc_tabs(&db_c, &mgr);
                push_doc_to_ui(&ui, &mgr);
            }
            sync_doc_to_open_window(&doc_c, &ui);
        });
    }
    {
        let ui_weak = ui.as_weak();
        let mgr_c = doc_mgr.clone();
        let doc_c = doc_win_cell.clone();
        ui.on_doc_tab_select(move |idx| {
            let Some(ui) = ui_weak.upgrade() else { return };
            {
                let mut mgr = mgr_c.lock().unwrap();
                mgr.set_active(idx as usize);
                push_doc_to_ui(&ui, &mgr);
            }
            sync_doc_to_open_window(&doc_c, &ui);
        });
    }
    {
        let ui_weak = ui.as_weak();
        let db_c = db.clone();
        let mgr_c = doc_mgr.clone();
        let doc_c = doc_win_cell.clone();
        ui.on_doc_tab_close(move |idx| {
            let Some(ui) = ui_weak.upgrade() else { return };
            {
                let mut mgr = mgr_c.lock().unwrap();
                mgr.close_tab(idx as usize);
                persist_doc_tabs(&db_c, &mgr);
                push_doc_to_ui(&ui, &mgr);
            }
            sync_doc_to_open_window(&doc_c, &ui);
        });
    }
    {
        let ui_weak = ui.as_weak();
        let db_c = db.clone();
        let mgr_c = doc_mgr.clone();
        let doc_c = doc_win_cell.clone();
        ui.on_doc_school_edited(move |text| {
            let Some(ui) = ui_weak.upgrade() else { return };
            ui.set_doc_school(text.clone());
            {
                let mut mgr = mgr_c.lock().unwrap();
                mgr.update_active(
                    &text,
                    &ui.get_doc_address(),
                    &ui.get_doc_logo_path(),
                    &ui.get_doc_logo2_path(),
                    ui.get_doc_show_second_logo(),
                );
                persist_doc_tabs(&db_c, &mgr);
            }
            sync_doc_to_open_window(&doc_c, &ui);
        });
    }
    {
        let ui_weak = ui.as_weak();
        let db_c = db.clone();
        let mgr_c = doc_mgr.clone();
        let doc_c = doc_win_cell.clone();
        ui.on_doc_address_edited(move |text| {
            let Some(ui) = ui_weak.upgrade() else { return };
            ui.set_doc_address(text.clone());
            {
                let mut mgr = mgr_c.lock().unwrap();
                mgr.update_active(
                    &ui.get_doc_school(),
                    &text,
                    &ui.get_doc_logo_path(),
                    &ui.get_doc_logo2_path(),
                    ui.get_doc_show_second_logo(),
                );
                persist_doc_tabs(&db_c, &mgr);
            }
            sync_doc_to_open_window(&doc_c, &ui);
        });
    }
    {
        let ui_weak = ui.as_weak();
        ui.on_doc_from_ps(move |field| {
            let Some(ui) = ui_weak.upgrade() else { return };
            // Ambil teks dari layer Photoshop = butuh Photoshop di
            // Windows (jsx); di Linux port ini belum ada — jujur saja.
            let _ = field;
            ui.set_toast(slint::SharedString::from(
                "Ambil dari Photoshop butuh Photoshop di Windows.",
            ));
        });
    }
    {
        let ui_weak = ui.as_weak();
        ui.on_doc_copy_field(move |field| {
            let Some(ui) = ui_weak.upgrade() else { return };
            let text = if field.as_str() == "address" {
                ui.get_doc_address().to_string()
            } else {
                ui.get_doc_school().to_string()
            };
            match platform::copy_to_clipboard(&text) {
                Ok(()) => {
                    ui.set_toast(slint::SharedString::from("Disalin ke clipboard."));
                }
                Err(e) => {
                    ui.set_toast(slint::SharedString::from(e));
                }
            }
        });
    }
    {
        let ui_weak = ui.as_weak();
        let db_c = db.clone();
        let mgr_c = doc_mgr.clone();
        let doc_c = doc_win_cell.clone();
        ui.on_doc_pick_logo(move |n| {
            let Some(ui) = ui_weak.upgrade() else { return };
            match platform::pick_file(
                "Pilih logo",
                "Gambar (*.png;*.jpg;*.jpeg;*.webp;*.bmp;*.gif)|*.png;*.jpg;*.jpeg;*.webp;*.bmp;*.gif",
            ) {
                platform::PickResult::Cancelled => {}
                platform::PickResult::Unavailable(msg) => {
                    ui.set_toast(slint::SharedString::from(msg));
                }
                platform::PickResult::Picked(path) => {
                    let is2 = n == 2;
                    if is2 {
                        ui.set_doc_logo2_path(slint::SharedString::from(path.clone()));
                    } else {
                        ui.set_doc_logo_path(slint::SharedString::from(path.clone()));
                    }
                    {
                        let mut mgr = mgr_c.lock().unwrap();
                        mgr.update_active(
                            &ui.get_doc_school(),
                            &ui.get_doc_address(),
                            &ui.get_doc_logo_path(),
                            &ui.get_doc_logo2_path(),
                            ui.get_doc_show_second_logo(),
                        );
                        persist_doc_tabs(&db_c, &mgr);
                        push_doc_to_ui(&ui, &mgr);
                    }
                    sync_doc_to_open_window(&doc_c, &ui);
                    ui.set_toast(slint::SharedString::from(format!(
                        "Logo {} dipilih: {}",
                        if is2 { "2" } else { "1" },
                        std::path::Path::new(&path)
                            .file_name()
                            .map(|f| f.to_string_lossy().to_string())
                            .unwrap_or(path)
                    )));
                }
            }
        });
    }
    {
        let ui_weak = ui.as_weak();
        let db_c = db.clone();
        let mgr_c = doc_mgr.clone();
        let doc_c = doc_win_cell.clone();
        ui.on_doc_clear_logo(move |n| {
            let Some(ui) = ui_weak.upgrade() else { return };
            if n == 2 {
                ui.set_doc_logo2_path(slint::SharedString::from(""));
            } else {
                ui.set_doc_logo_path(slint::SharedString::from(""));
            }
            {
                let mut mgr = mgr_c.lock().unwrap();
                mgr.update_active(
                    &ui.get_doc_school(),
                    &ui.get_doc_address(),
                    &ui.get_doc_logo_path(),
                    &ui.get_doc_logo2_path(),
                    ui.get_doc_show_second_logo(),
                );
                persist_doc_tabs(&db_c, &mgr);
                push_doc_to_ui(&ui, &mgr);
            }
            sync_doc_to_open_window(&doc_c, &ui);
        });
    }
    {
        let ui_weak = ui.as_weak();
        ui.on_doc_send_logo(move |n| {
            let Some(ui) = ui_weak.upgrade() else { return };
            // Kirim logo ke Photoshop = butuh Photoshop di Windows.
            let _ = n;
            ui.set_toast(slint::SharedString::from(
                "Kirim ke Photoshop butuh Photoshop di Windows.",
            ));
        });
    }
    {
        let ui_weak = ui.as_weak();
        let db_c = db.clone();
        let mgr_c = doc_mgr.clone();
        let doc_c = doc_win_cell.clone();
        ui.on_doc_paste_logo(move |n| {
            let Some(ui) = ui_weak.upgrade() else { return };
            match platform::paste_from_clipboard() {
                Ok(text) => {
                    let t = text.trim().to_string();
                    let p = std::path::Path::new(&t);
                    let is_img = p.exists()
                        && p.extension()
                            .map(|e| {
                                matches!(
                                    e.to_string_lossy().to_lowercase().as_str(),
                                    "png" | "jpg" | "jpeg" | "webp" | "bmp" | "gif"
                                )
                            })
                            .unwrap_or(false);
                    if !is_img {
                        ui.set_toast(slint::SharedString::from(
                            "Clipboard bukan path gambar yang ada.",
                        ));
                        return;
                    }
                    if n == 2 {
                        ui.set_doc_logo2_path(slint::SharedString::from(t));
                    } else {
                        ui.set_doc_logo_path(slint::SharedString::from(t));
                    }
                    {
                        let mut mgr = mgr_c.lock().unwrap();
                        mgr.update_active(
                            &ui.get_doc_school(),
                            &ui.get_doc_address(),
                            &ui.get_doc_logo_path(),
                            &ui.get_doc_logo2_path(),
                            ui.get_doc_show_second_logo(),
                        );
                        persist_doc_tabs(&db_c, &mgr);
                        push_doc_to_ui(&ui, &mgr);
                    }
                    sync_doc_to_open_window(&doc_c, &ui);
                    ui.set_toast(slint::SharedString::from("Logo ditempel dari clipboard."));
                }
                Err(e) => {
                    ui.set_toast(slint::SharedString::from(e));
                }
            }
        });
    }

    // ---- Salin path (clipboard sistem, beneran) ----
    {
        let ui_weak = ui.as_weak();
        ui.on_ex_copy_path(move |text| {
            let Some(ui) = ui_weak.upgrade() else {
                return false;
            };
            match platform::copy_to_clipboard(text.as_str()) {
                Ok(()) => {
                    ui.set_toast(slint::SharedString::from("Path disalin."));
                    true
                }
                Err(e) => {
                    ui.set_toast(slint::SharedString::from(format!(
                        "Gagal menyalin path: {}",
                        e
                    )));
                    false
                }
            }
        });
    }

    // ---- Salin nama (clipboard sistem, beneran) ----
    {
        let ui_weak = ui.as_weak();
        ui.on_ex_copy_name(move |text| {
            let Some(ui) = ui_weak.upgrade() else {
                return false;
            };
            match platform::copy_to_clipboard(text.as_str()) {
                Ok(()) => {
                    ui.set_toast(slint::SharedString::from("Nama disalin."));
                    true
                }
                Err(e) => {
                    ui.set_toast(slint::SharedString::from(format!(
                        "Gagal menyalin nama: {}",
                        e
                    )));
                    false
                }
            }
        });
    }

    // ---- Paste Path (Ctrl+Shift+V, C# §2.7): navigasi ke path teks di
    // clipboard; bila file -> folder induknya. Jalur dikirim lewat prop
    // ex-paste-path, view menavigasi di changed (pola ex-undo-select).
    {
        let ui_weak = ui.as_weak();
        ui.on_ex_paste_path_req(move || {
            let Some(ui) = ui_weak.upgrade() else {
                return;
            };
            match platform::paste_from_clipboard() {
                Ok(text) => {
                    let p = PathBuf::from(text.trim());
                    if p.as_os_str().is_empty() {
                        ui.set_toast(slint::SharedString::from("Clipboard kosong."));
                        return;
                    }
                    let target = if p.is_file() {
                        p.parent().map(|d| d.to_path_buf()).unwrap_or(p)
                    } else if p.is_dir() {
                        p
                    } else {
                        ui.set_toast(slint::SharedString::from(
                            "Path di clipboard tidak ditemukan.",
                        ));
                        return;
                    };
                    ui.set_ex_paste_path(slint::SharedString::from(
                        target.to_string_lossy().into_owned(),
                    ));
                }
                Err(e) => {
                    ui.set_toast(slint::SharedString::from(format!(
                        "Gagal membaca clipboard: {}",
                        e
                    )));
                }
            }
        });
    }

    // ---- Batch rename dari clipboard (C# §2.7): baca teks clipboard
    // per baris; item terpilih diurutkan berdasarkan Nama (bukan urutan
    // seleksi/tampilan); file: ekstensi asli dipertahankan bila nama baru
    // belum punya ekstensi; entri undo "batchrename". Toast memakai
    // jumlah yang BENAR-BENAR berhasil (jangan tiru bug C# yang memakai
    // Min meski sebagian gagal — EXPLORER_SPEC §8.2).
    {
        let ui_weak = ui.as_weak();
        let ex_state = explorer_state.clone();
        let db_c = db.clone();
        ui.on_ex_batch_rename(move |joined| {
            let Some(ui) = ui_weak.upgrade() else {
                return false;
            };
            let names = match platform::paste_from_clipboard() {
                Ok(t) => t
                    .lines()
                    .map(|l| l.trim().to_string())
                    .filter(|l| !l.is_empty())
                    .collect::<Vec<String>>(),
                Err(e) => {
                    ui.set_toast(slint::SharedString::from(format!(
                        "Gagal membaca clipboard: {}",
                        e
                    )));
                    return false;
                }
            };
            if names.is_empty() {
                ui.set_toast(slint::SharedString::from(
                    "Clipboard kosong — salin daftar nama baru dulu.",
                ));
                return false;
            }
            let mut srcs = ex_split_joined(joined.as_str());
            // Urut berdasarkan Nama (C#), bukan urutan seleksi.
            srcs.sort_by(|a, b| {
                batch::natural_cmp(
                    &a.file_name().map(|n| n.to_string_lossy().into_owned()).unwrap_or_default(),
                    &b.file_name().map(|n| n.to_string_lossy().into_owned()).unwrap_or_default(),
                )
            });
            let mut pairs: Vec<(PathBuf, PathBuf)> = Vec::new();
            let mut done = 0usize;
            for (src, new_name) in srcs.iter().zip(names.iter()) {
                if ex_bad_name(new_name) {
                    continue;
                }
                let parent = match src.parent() {
                    Some(p) => p.to_path_buf(),
                    None => continue,
                };
                let target = if src.is_dir() {
                    parent.join(new_name)
                } else if new_name.contains('.') {
                    // Nama baru sudah punya ekstensi -> pakai apa adanya.
                    parent.join(new_name)
                } else {
                    // File + nama baru tanpa ekstensi -> ekstensi asli
                    // dipertahankan (C#).
                    let ext = src
                        .extension()
                        .map(|e| e.to_string_lossy().into_owned())
                        .unwrap_or_default();
                    if ext.is_empty() {
                        parent.join(new_name)
                    } else {
                        parent.join(format!("{}.{}", new_name, ext))
                    }
                };
                if target.exists() || std::fs::rename(src, &target).is_err() {
                    continue;
                }
                pairs.push((src.clone(), target));
                done += 1;
            }
            if done == 0 {
                ui.set_toast(slint::SharedString::from(
                    "Batch rename gagal — periksa nama di clipboard.",
                ));
                return false;
            }
            {
                let mut st = ex_state.lock().unwrap();
                st.push_undo(explorer::UndoEntry {
                    kind: "batchrename".to_string(),
                    name: format!("Batch rename {} item", done),
                    pairs,
                });
                st.last_own_change = Some(Instant::now());
                ex_reload_cur(&ui, &mut st, &db_c);
            }
            ui.set_toast(slint::SharedString::from(format!(
                "Batch rename: {} item diganti.",
                done
            )));
            true
        });
    }

    // ---- Guard hapus: folder yang sedang dibuka (+ leluhurnya, root)
    // tidak bisa dihapus (C#). Mengembalikan nama pemblokir, "" bila OK.
    {
        let ex_state = explorer_state.clone();
        ui.on_ex_delete_blocked(move |joined, tabs_joined| {
            let paths = ex_split_joined(joined.as_str());
            let tabs = ex_split_joined(tabs_joined.as_str());
            let st = ex_state.lock().unwrap();
            let mut open: Vec<PathBuf> = vec![st.cur_path.clone()];
            open.extend(tabs.iter().cloned());
            if !st.root_path.as_os_str().is_empty() {
                open.push(st.root_path.clone());
            }
            for p in &paths {
                for o in &open {
                    if o.as_os_str().is_empty() {
                        continue;
                    }
                    if *p == *o || explorer::ExplorerState::is_inside(p, o) {
                        return slint::SharedString::from(ex_display_name(p));
                    }
                }
            }
            slint::SharedString::new()
        });
    }

    // ---- Task Monitor: poll / cancel / retry / remove / clear-done ----
    {
        let ui_weak = ui.as_weak();
        let ex_state = explorer_state.clone();
        let db_c = db.clone();
        ui.on_ex_task_poll(move || {
            let Some(ui) = ui_weak.upgrade() else { return; };
            let mut st = match ex_state.lock() {
                Ok(s) => s,
                Err(_) => return,
            };
            let mut need_reload = false;
            let mut clear_cut = false;
            let mut msgs: Vec<String> = Vec::new();
            let mut done_count = 0;
            for t in st.tasks.iter_mut() {
                // Status terminal HANYA done/failed/cancelled — "merging"
                // dan "cancelling" masih berjalan; kalau dianggap terminal
                // di sini, notified keburu true dan toast+reload hilang.
                let terminal =
                    matches!(t.status().as_str(), "done" | "failed" | "cancelled");
                if terminal && !t.notified {
                    t.notified = true;
                    match t.status().as_str() {
                        "done" => {
                            msgs.push(format!("Selesai: {}", t.name));
                            done_count += 1;
                            need_reload = true;
                            if t.is_cut {
                                clear_cut = true;
                            }
                        }
                        "failed" => {
                            let e = t.error.lock().map(|e| e.clone()).unwrap_or_default();
                            msgs.push(format!("Gagal: {} — {}", t.name, e));
                            need_reload = true;
                        }
                        "cancelled" => {
                            msgs.push(format!("Dibatalkan: {}", t.name));
                            need_reload = true;
                        }
                        _ => {}
                    }
                }
            }
            if clear_cut {
                st.clipboard.clear();
                st.clipboard_mode.clear();
                ui.set_ex_cb_count(0);
            }
            if need_reload {
                st.last_own_change = Some(Instant::now());
                ex_reload_cur(&ui, &mut st, &db_c);
            }
            ex_push_tasks(&ui, &st);
            if !msgs.is_empty() {
                ui.set_toast(slint::SharedString::from(msgs.join(" | ")));
            }
            // Sakuga (§22.1): tugas selesai = burst "SELESAI!" di
            // tengah window (hanya saat preset Sakuga aktif; helper
            // yang mengecek). `notified` memastikan sekali per tugas.
            if done_count > 0 {
                theme::trigger_sakuga_burst(&ui, "SELESAI!", 0.5, 0.5);
            }
        });
    }
    {
        let ui_weak = ui.as_weak();
        let ex_state = explorer_state.clone();
        ui.on_ex_task_cancel(move |i| {
            // C# CancelTask: status langsung "Cancelling…" + flag batal;
            // pekerja mengubahnya jadi "Cancelled" saat berhenti.
            let idx = {
                let Ok(st) = ex_state.lock() else { return; };
                tm_task_idx(&st, i as usize)
            };
            let Some(idx) = idx else { return };
            let mut push = false;
            if let Ok(st) = ex_state.lock() {
                if let Some(t) = st.tasks.get(idx) {
                    if matches!(t.status().as_str(), "run" | "merging") {
                        if let Ok(mut s) = t.status.lock() {
                            *s = "cancelling".to_string();
                        }
                        t.cancel.store(true, Ordering::Relaxed);
                        push = true;
                    }
                }
            }
            if push {
                if let Some(ui) = ui_weak.upgrade() {
                    if let Ok(st) = ex_state.lock() {
                        ex_push_tasks(&ui, &st);
                    }
                }
            }
        });
    }
    {
        let ui_weak = ui.as_weak();
        let ex_state = explorer_state.clone();
        ui.on_ex_task_pause(move |i| {
            // Jeda (TeraCopy, disetujui abeng 28 Nov 2026 08:05): pekerja
            // berhenti antar chunk; tugas menahan giliran antrean serial
            // (thread tetap memegang gate) sampai lanjut/dibatalkan.
            let idx = {
                let Ok(st) = ex_state.lock() else { return; };
                tm_task_idx(&st, i as usize)
            };
            let Some(idx) = idx else { return };
            let mut push = false;
            if let Ok(st) = ex_state.lock() {
                if let Some(t) = st.tasks.get(idx) {
                    let cur = t.status();
                    if cur == "run" || cur == "merging" {
                        if let Ok(mut pf) = t.paused_from.lock() {
                            *pf = cur;
                        }
                        t.paused.store(true, Ordering::Relaxed);
                        if let Ok(mut s) = t.status.lock() {
                            *s = "paused".to_string();
                        }
                        push = true;
                    }
                }
            }
            if push {
                if let Some(ui) = ui_weak.upgrade() {
                    if let Ok(st) = ex_state.lock() {
                        ex_push_tasks(&ui, &st);
                    }
                }
            }
        });
    }
    {
        let ui_weak = ui.as_weak();
        let ex_state = explorer_state.clone();
        ui.on_ex_task_resume(move |i| {
            // Lanjutkan dari titik berhenti (BUKAN dari nol): pekerja
            // hanya menunggu flag dicabut, posisi file sudah di tempat.
            let idx = {
                let Ok(st) = ex_state.lock() else { return; };
                tm_task_idx(&st, i as usize)
            };
            let Some(idx) = idx else { return };
            let mut push = false;
            if let Ok(st) = ex_state.lock() {
                if let Some(t) = st.tasks.get(idx) {
                    if t.status() == "paused" {
                        let back = t
                            .paused_from
                            .lock()
                            .map(|s| s.clone())
                            .unwrap_or_else(|_| "run".to_string());
                        let back = if back.is_empty() { "run".to_string() } else { back };
                        t.paused.store(false, Ordering::Relaxed);
                        if let Ok(mut s) = t.status.lock() {
                            *s = back;
                        }
                        push = true;
                    }
                }
            }
            if push {
                if let Some(ui) = ui_weak.upgrade() {
                    if let Ok(st) = ex_state.lock() {
                        ex_push_tasks(&ui, &st);
                    }
                }
            }
        });
    }
    {
        let ui_weak = ui.as_weak();
        let ex_state = explorer_state.clone();
        ui.on_ex_task_retry(move |i| {
            let params = {
                let mut st = match ex_state.lock() {
                    Ok(s) => s,
                    Err(_) => return,
                };
                let Some(idx) = tm_task_idx(&st, i as usize) else {
                    return;
                };
                let Some(t) = st.tasks.get(idx) else {
                    return;
                };
                if matches!(
                    t.status().as_str(),
                    "run" | "merging" | "cancelling" | "paused"
                ) {
                    return;
                }
                let p = (
                    t.kind.clone(),
                    t.name.clone(),
                    t.srcs.clone(),
                    t.dst.clone(),
                    t.is_cut,
                    t.total,
                );
                st.tasks.remove(idx);
                p
            };
            ex_spawn_task(
                &ex_state, &params.0, params.1, params.2, params.3, params.4, params.5,
            );
            if let Some(ui) = ui_weak.upgrade() {
                if let Ok(st) = ex_state.lock() {
                    ex_push_tasks(&ui, &st);
                }
            }
        });
    }
    {
        let ui_weak = ui.as_weak();
        let ex_state = explorer_state.clone();
        ui.on_ex_task_remove(move |i| {
            let mut st = match ex_state.lock() {
                Ok(s) => s,
                Err(_) => return,
            };
            let Some(idx) = tm_task_idx(&st, i as usize) else {
                return;
            };
            if let Some(t) = st.tasks.get(idx) {
                if matches!(
                    t.status().as_str(),
                    "run" | "merging" | "cancelling" | "paused"
                ) {
                    return;
                }
                st.tasks.remove(idx);
            }
            drop(st);
            if let Some(ui) = ui_weak.upgrade() {
                if let Ok(st) = ex_state.lock() {
                    ex_push_tasks(&ui, &st);
                }
            }
        });
    }
    {
        let ui_weak = ui.as_weak();
        let ex_state = explorer_state.clone();
        ui.on_ex_task_clear_done(move || {
            let mut st = match ex_state.lock() {
                Ok(s) => s,
                Err(_) => return,
            };
            st.tasks.retain(|t| t.status() == "run");
            drop(st);
            if let Some(ui) = ui_weak.upgrade() {
                if let Ok(st) = ex_state.lock() {
                    ex_push_tasks(&ui, &st);
                }
            }
        });
    }

    // ---- Quick Access: tambah / hapus (DB Configs.Explorer.QuickAccess) ----
    {
        let ui_weak = ui.as_weak();
        let ex_state = explorer_state.clone();
        let db_c = db.clone();
        ui.on_ex_qa_add(move |path| {
            let Some(ui) = ui_weak.upgrade() else {
                return false;
            };
            let path = path.as_str();
            if path.is_empty() {
                return false;
            }
            let name = Path::new(path)
                .file_name()
                .map(|n| n.to_string_lossy().into_owned())
                .unwrap_or_else(|| path.to_string());
            let mut st = ex_state.lock().unwrap();
            if st.qa.iter().any(|(_, p)| p == path) {
                ui.set_toast(slint::SharedString::from("Sudah ada di Quick Access."));
                return false;
            }
            if st.qa.len() >= 8 {
                ui.set_toast(slint::SharedString::from("Quick Access penuh (8)."));
                return false;
            }
            st.qa.push((name.clone(), path.to_string()));
            let arr: Vec<serde_json::Value> = st
                .qa
                .iter()
                .map(|(n, p)| {
                    serde_json::json!({"Name": n, "Path": p, "IsDynamic": false, "Icon": ""})
                })
                .collect();
            ex_db_set(
                &db_c,
                "Configs.Explorer.QuickAccess",
                &serde_json::Value::Array(arr).to_string(),
            );
            ex_push_qa(&ui, &st);
            ui.set_toast(slint::SharedString::from(format!(
                "Ditambah ke Quick Access: {}",
                name
            )));
            true
        });
    }
    {
        let ui_weak = ui.as_weak();
        let ex_state = explorer_state.clone();
        let db_c = db.clone();
        ui.on_ex_qa_remove(move |i| {
            let Some(ui) = ui_weak.upgrade() else {
                return false;
            };
            let mut st = ex_state.lock().unwrap();
            if (i as usize) >= st.qa.len() {
                return false;
            }
            let (name, _) = st.qa.remove(i as usize);
            let arr: Vec<serde_json::Value> = st
                .qa
                .iter()
                .map(|(n, p)| {
                    serde_json::json!({"Name": n, "Path": p, "IsDynamic": false, "Icon": ""})
                })
                .collect();
            ex_db_set(
                &db_c,
                "Configs.Explorer.QuickAccess",
                &serde_json::Value::Array(arr).to_string(),
            );
            ex_push_qa(&ui, &st);
            ui.set_toast(slint::SharedString::from(format!(
                "Pin dihapus: {}",
                name
            )));
            true
        });
    }

    // ---- Pinned tabs: simpan (DB Explorer_PinnedTabs) ----
    {
        let db_c = db.clone();
        ui.on_ex_pins_save(move |paths, _names, pinned, labels, colors| {
            let paths = read_str_model(paths);
            let pinned = read_bool_model(pinned);
            let labels = read_str_model(labels);
            let colors = read_i32_model(colors);
            let pinned_paths: Vec<String> = paths
                .iter()
                .zip(pinned.iter())
                .filter(|(_, p)| **p)
                .map(|(p, _)| p.to_string())
                .collect();
            let pinned_labels: Vec<String> = labels
                .iter()
                .zip(pinned.iter())
                .filter(|(_, p)| **p)
                .map(|(l, _)| l.to_string())
                .collect();
            let pinned_colors: Vec<i32> = colors
                .iter()
                .zip(pinned.iter())
                .filter(|(_, p)| **p)
                .map(|(c, _)| *c)
                .collect();
            let dto = serde_json::json!({
                "PinnedPaths": pinned_paths,
                "CustomLabels": pinned_labels,
                "CustomColors": pinned_colors,
            });
            ex_db_set(&db_c, "Explorer_PinnedTabs", &dto.to_string());
        });
    }

    // ---- View settings berubah (sort/desc/group/layout/local-only) ----
    {
        let ui_weak = ui.as_weak();
        let ex_state = explorer_state.clone();
        let db_c = db.clone();
        ui.on_ex_view_changed(move || {
            let Some(ui) = ui_weak.upgrade() else { return; };
            let sort = ui.get_ex_view_sort().to_string();
            let desc = ui.get_ex_view_desc();
            let group = ui.get_ex_view_group().to_string();
            let layout = ui.get_ex_view_layout().to_string();
            let local_only = ui.get_ex_view_local_only();
            let cur = ex_state.lock().map(|s| s.cur_path.clone()).unwrap_or_default();
            ex_save_view_settings(&db_c, &cur, &sort, desc, &group, &layout, local_only);
        });
    }

    // ---- Overlay dibuka: muat QA + pinned tabs dari DB ----
    {
        let ui_weak = ui.as_weak();
        let ex_state = explorer_state.clone();
        let db_c = db.clone();
        ui.on_ex_open(move || {
            let Some(ui) = ui_weak.upgrade() else { return; };
            let mut st = ex_state.lock().unwrap();
            st.root_path = explorer::resolve_root(|k| ex_db_get(&db_c, k));
            st.show_hidden = ex_db_get(&db_c, "Configs.Explorer.ShowHiddenFiles") == "true";
            ex_load_qa_pins(&ui, &mut st, &db_c);
            // Panel compact (Ctrl+L) butuh folder termuat — muat root
            // bila state belum pernah dimuat; jangan reset bila pengguna
            // sudah bernavigasi di overlay.
            if st.cur_path.as_os_str().is_empty() {
                let root = st.root_path.clone();
                ex_load_folder(&ui, &mut st, &db_c, &root);
            }
        });
    }

    // ---- Resolve root Explorer (dipakai open-explorer + tab baru) ----
    {
        let db_c = db.clone();
        ui.on_ex_resolve_root(move || {
            slint::SharedString::from(
                explorer::resolve_root(|k| ex_db_get(&db_c, k))
                    .to_string_lossy()
                    .into_owned(),
            )
        });
    }

    // ---- Helper string (Slint tidak punya contains/substring) ----
    ui.on_ex_add_txt_ext(move |name| {
        if name.is_empty() {
            slint::SharedString::new()
        } else if name.contains('.') {
            name
        } else {
            slint::SharedString::from(format!("{}.txt", name))
        }
    });
    ui.on_ex_initials(move |name| {
        slint::SharedString::from(name.chars().take(2).collect::<String>().to_uppercase())
    });
    ui.on_ex_split_ext(move |name| match name.rfind('.') {
        Some(i) if i > 0 => slint::SharedString::from(&name[i..]),
        _ => slint::SharedString::new(),
    });
    ui.on_ex_name_base(move |name| match name.rfind('.') {
        Some(i) if i > 0 => slint::SharedString::from(&name[..i]),
        _ => name,
    });
    ui.on_ex_is_typeahead_char(move |ch| {
        ch.chars().count() == 1
            && ch.chars().next().map_or(false, |c| {
                c.is_ascii_alphanumeric() || c == '_' || c == '-' || c == '.'
            })
    });

    ui.on_ex_join_path(move |dir, name| {
        slint::SharedString::from(
            Path::new(dir.as_str())
                .join(name.as_str())
                .to_string_lossy()
                .into_owned(),
        )
    });

    // ---- Import kartu manual (C# ConfirmAddManualCard) ----
    // Satu link per baris; link duplikat dilewati diam-diam (C#:
    // skip if already added); slot penuh (maks 5) dihitung gagal.
    {
        let ui_weak = ui.as_weak();
        ui.on_import_manual(move |input| {
            let ui = ui_weak.upgrade().unwrap();
            let mut titles = read_str_model(ui.get_manual_titles());
            let mut urls = read_str_model(ui.get_manual_urls());
            let mut dones = read_bool_model(ui.get_manual_done());
            let mut count = ui.get_manual_count();
            let mut added = 0;
            let mut failed = 0;
            for line in input.lines() {
                let line = line.trim();
                if line.is_empty() {
                    continue;
                }
                match parse_trello_link(line, &ui.get_trello_base_url()) {
                    Some((_id, title, url)) => {
                        if count as usize >= titles.len() {
                            failed += 1;
                            continue;
                        }
                        if urls.iter().any(|u| u.as_str() == url) {
                            continue;
                        }
                        let slot = count as usize;
                        titles[slot] = title.into();
                        urls[slot] = url.into();
                        dones[slot] = false;
                        count += 1;
                        added += 1;
                    }
                    None => failed += 1,
                }
            }
            ui.set_manual_titles(slint::ModelRc::new(slint::VecModel::from_slice(&titles)));
            ui.set_manual_urls(slint::ModelRc::new(slint::VecModel::from_slice(&urls)));
            ui.set_manual_done(slint::ModelRc::new(slint::VecModel::from_slice(&dones)));
            ui.set_manual_count(count);
            if added > 0 {
                ui.set_add_manual_open(false);
                ui.set_manual_input(slint::SharedString::new());
                ui.set_toast(slint::SharedString::from(if failed > 0 {
                    format!("Ditambahkan {} card manual, {} gagal.", added, failed)
                } else {
                    format!("Ditambahkan {} card manual.", added)
                }));
            } else if failed > 0 {
                ui.set_toast(slint::SharedString::from(format!(
                    "{} link gagal dibaca — tempel link kartu board (https://.../c/...).",
                    failed
                )));
            } else {
                ui.set_toast(slint::SharedString::from("Tempel dulu link kartunya."));
            }
        });
    }

    // ---- Hapus kartu manual (C# Remove Manual Card) ----
    {
        let ui_weak = ui.as_weak();
        ui.on_remove_manual(move |idx| {
            let ui = ui_weak.upgrade().unwrap();
            let count = ui.get_manual_count();
            if idx < 0 || idx >= count {
                return;
            }
            let mut titles = read_str_model(ui.get_manual_titles());
            let mut urls = read_str_model(ui.get_manual_urls());
            let mut dones = read_bool_model(ui.get_manual_done());
            let i = idx as usize;
            for j in i..(count as usize - 1) {
                titles[j] = titles[j + 1].clone();
                urls[j] = urls[j + 1].clone();
                dones[j] = dones[j + 1];
            }
            let last = count as usize - 1;
            titles[last] = slint::SharedString::new();
            urls[last] = slint::SharedString::new();
            dones[last] = false;
            ui.set_manual_titles(slint::ModelRc::new(slint::VecModel::from_slice(&titles)));
            ui.set_manual_urls(slint::ModelRc::new(slint::VecModel::from_slice(&urls)));
            ui.set_manual_done(slint::ModelRc::new(slint::VecModel::from_slice(&dones)));
            ui.set_manual_count(count - 1);
            ui.set_selected_card(slint::SharedString::new());
            ui.set_toast(slint::SharedString::from(
                "Kartu manual dihapus dari daftar.",
            ));
        });
    }

    // C# parity: record in Settings, write the same ShortcutConfig JSON, and
    // update the running hook immediately. Queue edges; do not collapse a tap.
    // Fallback = default C# TriggerConfig.cs (Mouse / Middle / Shift) bila
    // DB belum menyimpan ShortcutConfig.
    let initial_shortcut = {
        let mut cfg = RadialShortcutConfig {
            Type: 0,
            MouseButton: 2,
            Key: 0,
            Modifiers: 4,
        };
        if let Some(ref db_mutex) = db {
            if let Ok(guard) = db_mutex.lock() {
                if let Some(json) = guard.get("ShortcutConfig") {
                    if let Ok(parsed) = serde_json::from_str::<RadialShortcutConfig>(&json) {
                        cfg = parsed;
                    }
                }
            }
        }
        cfg
    };
    ui.set_current_shortcut_label(slint::SharedString::from(shortcut_label(&initial_shortcut)));
    let shortcut = Arc::new(Mutex::new(initial_shortcut));
    let recording = Arc::new(AtomicBool::new(false));
    let (hook_tx, hook_rx) = mpsc::channel::<RadialHookEvent>();

    {
        let recording = Arc::clone(&recording);
        let ui_weak = ui.as_weak();
        ui.on_start_recording_shortcut(move || {
            recording.store(true, Ordering::SeqCst);
            if let Some(ui) = ui_weak.upgrade() {
                ui.set_recording_shortcut(true);
            }
        });
    }
    {
        let recording = Arc::clone(&recording);
        let ui_weak = ui.as_weak();
        ui.on_cancel_recording_shortcut(move || {
            recording.store(false, Ordering::SeqCst);
            if let Some(ui) = ui_weak.upgrade() {
                ui.set_recording_shortcut(false);
            }
        });
    }

    let hook_shortcut = Arc::clone(&shortcut);
    let hook_recording = Arc::clone(&recording);
    // Latch trigger (28 Nov 2026, ronde perbaikan Windows): `active`
    // DULU `Cell<bool>` lokal thread hook — hanya di-reset oleh
    // Key/ButtonRelease yang cocok. Bila release terlewat, semua
    // trigger berikutnya macet sampai restart. Sekarang
    // `Arc<AtomicBool>` bersama: thread hook men-set, timer pump
    // 16ms me-reset bila radial sudah tertutup (lihat bawah).
    let hook_active = Arc::new(AtomicBool::new(false));
    let hook_active_timer = Arc::clone(&hook_active);
    // Debug hook (sementara, 27 Nov 2026): BMACHINE_DEBUG_HOOK=1
    // mencetak tiap event rdev + hasil pencocokan trigger ke stderr.
    // Dipakai memverifikasi hook global di Linux/Xvfb.
    let hook_debug = std::env::var("BMACHINE_DEBUG_HOOK").is_ok();
    std::thread::spawn(move || {
        let modifiers = Cell::new(0u8);
        let active = Arc::clone(&hook_active);
        let _ = rdev::listen(move |event: Event| {
            let mut mods = modifiers.get();
            // Windows: sinkronkan ulang dari state modifier LIVE di tiap
            // event yang memakai `mods` (tombol/klik) — state terlacak
            // dari event bisa kosong (press Shift terlewat → trigger
            // gagal walau Shift ditahan) atau macet (release terlewat →
            // Shift "nyangkut"). MouseMove/Wheel tidak memakai `mods`,
            // jadi dilewati supaya tidak memanggil GetAsyncKeyState di
            // tiap gerakan mouse.
            if !matches!(
                event.event_type,
                EventType::MouseMove { .. } | EventType::Wheel { .. }
            ) {
                mods = effective_modifier_mask(mods, live_modifier_mask_opt());
                modifiers.set(mods);
            }
            if hook_debug {
                eprintln!("[hook] {:?} mods={}", event.event_type, mods);
            }
            match event.event_type {
                EventType::KeyPress(key) => {
                    mods |= modifier_mask_for_key(key);
                    modifiers.set(mods);
                    BATCH_SHIFT_HELD.store(mods & 4 != 0, Ordering::SeqCst);
                    BATCH_CTRL_HELD.store(mods & 2 != 0, Ordering::SeqCst);
                    if hook_recording.load(Ordering::SeqCst) && !is_modifier_key(key) {
                        if let Some(vk) = rdev_key_to_vk(key) {
                            let cfg = RadialShortcutConfig {
                                Type: 1,
                                MouseButton: 2,
                                Key: vk,
                                Modifiers: mods,
                            };
                            let _ = hook_tx.send(RadialHookEvent::Recorded(cfg));
                            hook_recording.store(false, Ordering::SeqCst);
                        }
                        return;
                    }
                    let cfg = *hook_shortcut.lock().unwrap();
                    if !active.load(Ordering::SeqCst) && shortcut_matches(&cfg, Some(key), None, mods) {
                        active.store(true, Ordering::SeqCst);
                        let _ = hook_tx.send(RadialHookEvent::TriggerDown);
                    }
                }
                EventType::KeyRelease(key) => {
                    let cfg = *hook_shortcut.lock().unwrap();
                    if active.load(Ordering::SeqCst) && cfg.Type == 1 && vk_to_rdev_key(cfg.Key) == Some(key) {
                        active.store(false, Ordering::SeqCst);
                        let _ = hook_tx.send(RadialHookEvent::TriggerUp);
                    }
                    mods &= !modifier_mask_for_key(key);
                    modifiers.set(mods);
                    BATCH_SHIFT_HELD.store(mods & 4 != 0, Ordering::SeqCst);
                    BATCH_CTRL_HELD.store(mods & 2 != 0, Ordering::SeqCst);
                }
                EventType::ButtonPress(button) => {
                    // Klik global untuk popup window (PR #2): kirim
                    // posisi cursor terakhir — drain main thread yang
                    // memutuskan ini klik-di-luar popup atau bukan.
                    // Hanya kiri/kanan (tengah = trigger radial).
                    if matches!(button, Button::Left | Button::Right) {
                        let (x, y) =
                            LAST_MOUSE_POS.lock().map(|p| *p).unwrap_or((0, 0));
                        let _ = hook_tx.send(RadialHookEvent::GlobalClick { x, y });
                    }
                    if hook_recording.load(Ordering::SeqCst) {
                        let mouse_button = match button {
                            Button::Left => 0,
                            Button::Right => 1,
                            Button::Middle => 2,
                            _ => return,
                        };
                        let _ = hook_tx.send(RadialHookEvent::Recorded(RadialShortcutConfig {
                            Type: 0,
                            MouseButton: mouse_button,
                            Key: 0,
                            Modifiers: mods,
                        }));
                        hook_recording.store(false, Ordering::SeqCst);
                        return;
                    }
                    let cfg = *hook_shortcut.lock().unwrap();
                    if !active.load(Ordering::SeqCst) && shortcut_matches(&cfg, None, Some(button), mods) {
                        active.store(true, Ordering::SeqCst);
                        let _ = hook_tx.send(RadialHookEvent::TriggerDown);
                    }
                }
                EventType::ButtonRelease(button) => {
                    let cfg = *hook_shortcut.lock().unwrap();
                    if active.load(Ordering::SeqCst)
                        && cfg.Type == 0
                        && mouse_button_index_to_rdev(cfg.MouseButton) == Some(button)
                    {
                        active.store(false, Ordering::SeqCst);
                        let _ = hook_tx.send(RadialHookEvent::TriggerUp);
                    }
                }
                EventType::MouseMove { x, y } => {
                    // Lacak posisi cursor terakhir (dipakai posisi
                    // window radial di Linux — GetCursorPos hanya Windows).
                    if let Ok(mut pos) = LAST_MOUSE_POS.lock() {
                        *pos = (x as i32, y as i32);
                    }
                }
                _ => {}
            }
        });
    });

    let ui_weak = ui.as_weak();
    let db_for_hook = db.clone();
    let shortcut_for_ui = Arc::clone(&shortcut);
    let recording_for_ui = Arc::clone(&recording);
    // Timer HARUS disimpan dalam binding (bukan temporary):
    // Drop Timer menghapusnya dari daftar timer — pola
    // `Timer::default().start(...)` tanpa binding langsung mati dan
    // event hook tidak pernah sampai ke UI. Itu penyebab hotkey
    // global tidak pernah membuka radial (ditemukan 27 Nov 2026).
    // Binding ini hidup sampai main() selesai (setelah ui.run()).
    // Poll hover radial (30 Nov 2026): roda terbuka tapi hover
    // Slint mati saat trigger ditahan — winit Windows men-capture
    // mouse ke window penerima WM_MBUTTONDOWN (SetCapture) dan X11
    // meng-grab pointer ke window itu selama tombol ditahan, jadi
    // pointer-move tidak pernah sampai ke window radial. Poll ini
    // mendorong posisi kursor GLOBAL ke roda tiap tick (paritas C#),
    // hanya bila posisi berubah sejak tick sebelumnya.
    let radial_cell_poll = radial_win_cell.clone();
    let radial_last_cursor: std::rc::Rc<std::cell::Cell<Option<(i32, i32)>>> =
        std::rc::Rc::new(std::cell::Cell::new(None));
    // Popup window (PR #2): sel + state untuk drain GlobalClick
    // (klik-di-luar menutup popup) di closure timer di bawah.
    let popup_list_timer = popup_list_cell.clone();
    let flyout_timer = flyout_win_cell.clone();
    let theme_timer = theme_win_cell.clone();
    let popup_state_timer = popup_state_cell.clone();
    let batch_timer = batch_win_cell.clone();
    let _hook_timer = slint::Timer::default();
    _hook_timer.start(
        slint::TimerMode::Repeated,
        std::time::Duration::from_millis(16),
        move || {
            while let Ok(event) = hook_rx.try_recv() {
                if let Some(ui) = ui_weak.upgrade() {
                    match event {
                        RadialHookEvent::TriggerDown => {
                            radial_debug_log("timer: TriggerDown → set_radial_open(true)");
                            ui.set_radial_open(true);
                        }
                        RadialHookEvent::TriggerUp => {
                            radial_debug_log("timer: TriggerUp → set_radial_open(false)");
                            ui.set_radial_open(false);
                        }
                        RadialHookEvent::GlobalClick { x, y } => {
                            // Klik-di-luar popup (PR #2): tutup bila
                            // klik di luar rect popup + lewat masa
                            // tenggang 200ms (klik pembuka sendiri
                            // tidak langsung menutup). Klik di DALAM
                            // rect dibiarkan (ditangani window popup
                            // itu sendiri). `should_close` dihitung
                            // dulu supaya borrow state lepas sebelum
                            // close (yang mengambil state itu).
                            let should_close = popup_state_timer
                                .borrow()
                                .as_ref()
                                .map(|s| {
                                    !s.contains(x, y)
                                        && s.opened_at.elapsed()
                                            >= std::time::Duration::from_millis(
                                                popup::POPUP_CLICK_GRACE_MS,
                                            )
                                })
                                .unwrap_or(false);
                            if should_close {
                                close_popup_windows(
                                    &ui,
                                    &popup_list_timer,
                                    &flyout_timer,
                                    &theme_timer,
                                    &popup_state_timer,
                                    &batch_timer,
                                );
                            }
                        }
                        RadialHookEvent::Recorded(cfg) => {
                            if let Ok(mut current) = shortcut_for_ui.lock() {
                                *current = cfg;
                            }
                            if let Some(ref db_mutex) = db_for_hook {
                                if let Ok(mut db_guard) = db_mutex.lock() {
                                    if let Ok(json) = serde_json::to_string(&cfg) {
                                        let _ = db_guard.set("ShortcutConfig", &json, "String");
                                    }
                                }
                            }
                            recording_for_ui.store(false, Ordering::SeqCst);
                            ui.set_recording_shortcut(false);
                            ui.set_current_shortcut_label(slint::SharedString::from(
                                shortcut_label(&cfg),
                            ));
                            ui.set_toast(slint::SharedString::from(
                                "Shortcut radial disimpan dan langsung aktif.",
                            ));
                        }
                    }
                }
            }
            // Reset latch (28 Nov 2026, ronde perbaikan Windows):
            // radial sudah tertutup lewat jalur apa pun (lepas trigger,
            // klik-kanan, Esc, tombol ×, buka toolbox) tapi latch hook
            // masih true = Key/ButtonRelease terlewat. Reset di sini
            // supaya trigger berikutnya tidak macet sampai restart.
            // Dicek SETELAH kuras channel supaya TriggerDown yang baru
            // masuk tidak ikut ter-reset.
            if let Some(ui) = ui_weak.upgrade() {
                if !ui.get_radial_open() && hook_active_timer.load(Ordering::SeqCst) {
                    hook_active_timer.store(false, Ordering::SeqCst);
                }
            }
            // Poll hover radial dari kursor global (lihat atas): roda
            // terbuka + posisi berubah → dorong ke update-pointer.
            // Dijalankan SETELAH kuras channel supaya tick yang sama
            // dengan TriggerUp tidak menimpa release-execute (yang
            // membaca hovered-sector dari tick sebelumnya — posisi
            // kursor praktis sama dalam 16ms).
            if let Some(ui) = ui_weak.upgrade() {
                if ui.get_radial_open() {
                    if let Some(w) = radial_cell_poll.borrow().as_ref() {
                        if w.window().is_visible() {
                            if let Some(cursor) = cursor_screen_position() {
                                if radial_last_cursor.get() != Some(cursor) {
                                    radial_last_cursor.set(Some(cursor));
                                    let pos = w.window().position();
                                    let scale = w.window().scale_factor();
                                    let (lx, ly) = radial_local_coords(
                                        cursor,
                                        (pos.x, pos.y),
                                        scale,
                                    );
                                    w.invoke_update_pointer_at(lx, ly);
                                }
                            }
                        }
                    }
                }
            }
        },
    );

    // ---- Dynamic Bar: sinkronisasi angka + notifikasi ----
    // Timer 2 detik ini HANYA menyalin string yang sudah ada di
    // memori (properti AppWindow → window bar) + satu baca key
    // SQLite lokal (`Stat.Points`) — TIDAK ada polling Trello di
    // sini. Trello di-sync saat startup / refresh manual / simpan
    // akun / tes koneksi, PLUS timer auto-refresh 1 detik di bawah
    // (`_trello_auto_timer`: cek elapsed per list terhadap interval
    // Settings > General "Interval refresh Trello", key DB
    // `Trello.RefreshInterval`, default 60 detik).
    // Bila Stat.Points di DB berubah, dashboard ikut berubah
    // (sumber kebenaran tetap satu: properti AppWindow; bar hanya
    // menyalinnya) dan kenaikan dicatat sebagai notifikasi.
    let _bar_sync_timer = slint::Timer::default();
    _bar_sync_timer.start(
        slint::TimerMode::Repeated,
        std::time::Duration::from_millis(2000),
        {
            let ui_weak = ui.as_weak();
            let bar_cell = bar_win_cell.clone();
            let bar_store_timer = bar_store.clone();
            let db_timer = db.clone();
            let explorer_state_timer = explorer_state.clone();
            move || {
                let Some(ui) = ui_weak.upgrade() else {
                    return;
                };
                if let Some(ref db_mutex) = db_timer {
                    if let Ok(guard) = db_mutex.lock() {
                        if let Some(pts) = guard.get("Stat.Points") {
                            if pts != ui.get_stat_points().as_str() {
                                ui.set_stat_points(slint::SharedString::from(pts.as_str()));
                            }
                            if let Ok(mut st) = bar_store_timer.lock() {
                                if let Some((_prev, cur)) = record_points(&mut st, &pts) {
                                    // Maskot bicara (SAPI, Windows
                                    // saja; di Linux speak_event
                                    // no-op). Angka ditulis polos —
                                    // SAPI mengucapkannya sebagai
                                    // bilangan, bukan digit per digit.
                                    voice::speak_event(&format!(
                                        "Poin bertambah menjadi {}.",
                                        cur
                                    ));
                                    // Maskot senang sebentar (ekspresi
                                    // blob, lihat effective-mood).
                                    st.pet_mood_until = Some((
                                        "happy".to_string(),
                                        Instant::now()
                                            + std::time::Duration::from_secs(4),
                                    ));
                                }
                            }
                        }
                    }
                }
                // Rasio gauge template widget — menyusul stat
                // (timer ini juga yang menyalin stat ke bar).
                update_gauge_ratios(&ui);

                // Explorer watcher (polling mtime 2 detik — tidak ada
                // crate notify di cache offline; C# FileSystemWatcher
                // Created/Deleted/Renamed, debounce 400ms). Diam 3 detik
                // setelah operasi kita sendiri (rename/buat/hapus/paste
                // mengubah mtime folder) supaya tidak reload sendiri.
                if ui.get_overlay_view() == "EXPLORER" {
                    if let Ok(mut st) = explorer_state_timer.lock() {
                        let recent_own = st
                            .last_own_change
                            .map(|t| t.elapsed() < std::time::Duration::from_secs(3))
                            .unwrap_or(false);
                        if !recent_own && !st.cur_path.as_os_str().is_empty() {
                            let cur_mtime = std::fs::metadata(&st.cur_path)
                                .and_then(|m| m.modified())
                                .ok();
                            if cur_mtime != st.cur_mtime {
                                let path = st.cur_path.clone();
                                if !ex_load_folder(&ui, &mut st, &db_timer, &path) {
                                    // Folder saat ini dihapus di luar:
                                    // naik ke induk (sampai root).
                                    let mut p = path.clone();
                                    while let Some(par) =
                                        p.parent().map(|x| x.to_path_buf())
                                    {
                                        if par.as_os_str().is_empty() {
                                            break;
                                        }
                                        if ex_load_folder(&ui, &mut st, &db_timer, &par) {
                                            ui.set_toast(slint::SharedString::from(format!(
                                                "Folder sudah tidak ada, kembali ke {}",
                                                par.display()
                                            )));
                                            break;
                                        }
                                        p = par;
                                    }
                                }
                            }
                        }
                    }
                }
                let bar_borrow = bar_cell.borrow();
                let Some(w) = bar_borrow.as_ref() else {
                    return;
                };
                // Tema: tiap window OS punya instance Design sendiri —
                // salin token dari window utama supaya bar tidak
                // ketinggalan bila ada jalur tema yang tidak lewat
                // handler di atas (jaring pengaman; handler sudah
                // menyinkronkan langsung saat tema diklik).
                theme::sync_design_to_bar(&ui, w);
                // Mood maskot dari event terakhir (kartu baru →
                // kaget, poin naik → senang); kedaluwarsa → idle.
                // Tidur/sapa dihitung sisi Slint (effective-mood).
                if let Ok(st) = bar_store_timer.lock() {
                    let mood = match &st.pet_mood_until {
                        Some((m, until)) if *until > Instant::now() => m.clone(),
                        _ => "idle".to_string(),
                    };
                    w.set_pet_mood(slint::SharedString::from(mood.as_str()));
                }
            }
        },
    );

    // ---- Dynamic Island auto-hide (layzee, abeng 28 Nov
    // 11:58–11:59): 3 tingkat — pill penuh (normal), garis tipis
    // 4px (window lain maksimal, mis. browser), hilang total
    // (fullscreen video/game; muncul lagi saat keluar fullscreen).
    // Toggle Settings → Dynamic Island → Auto-hide, key DB
    // `Settings.Notch.AutoHide` (Bool, default ON). Timer 500ms —
    // bukan 2 detik seperti sync bar — supaya hide/show responsif
    // saat user masuk/keluar fullscreen. Timer ini SATU-SATUNYA
    // otoritas hide/show otomatis: tidak mengubah
    // `Settings.DynamicBar.Visible` (tutup user) — sembunyi
    // otomatis dilacak cell `autohidden` sendiri; `last_display`
    // mencegah set prop / hide-show berulang tiap tick.
    let _bar_autohide_timer = slint::Timer::default();
    _bar_autohide_timer.start(
        slint::TimerMode::Repeated,
        std::time::Duration::from_millis(500),
        {
            let ui_weak = ui.as_weak();
            let bar_cell = bar_win_cell.clone();
            let bar_vis = bar_visible.clone();
            let autohidden = std::rc::Rc::new(std::cell::Cell::new(false));
            let last_display =
                std::rc::Rc::new(std::cell::Cell::new(fullscreen::BarDisplay::Full));
            move || {
                let Some(ui) = ui_weak.upgrade() else {
                    return;
                };
                if !bar_vis.get() {
                    // Bar ditutup user — bukan urusan auto-hide.
                    autohidden.set(false);
                    last_display.set(fullscreen::BarDisplay::Full);
                    return;
                }
                let borrow = bar_cell.borrow();
                let Some(w) = borrow.as_ref() else {
                    autohidden.set(false);
                    last_display.set(fullscreen::BarDisplay::Full);
                    return;
                };
                let mut want = fullscreen::decide_bar_display(
                    &ui.get_app_notch_mode(),
                    fullscreen::foreground_screen_state(),
                    ui.get_app_notch_auto_hide(),
                );
                // layzee (29 Nov 2026): kursor ke tepi atas layar →
                // island yang sedang auto-hide (Hidden/ThinLine)
                // tampil lagi (Full). Dicek tiap tick 500ms; bila
                // kursor menjauh, tick berikutnya menyembunyikan
                // lagi (window masih fullscreen/maksimal). Tidak
                // berlaku bila auto-hide mati (want sudah Full).
                if want != fullscreen::BarDisplay::Full
                    && ui.get_app_notch_auto_hide()
                    && fullscreen::cursor_at_top()
                {
                    want = fullscreen::BarDisplay::Full;
                }
                match want {
                    fullscreen::BarDisplay::Hidden => {
                        if !autohidden.get() {
                            // Panel yang sedang mengembang ditutup
                            // dulu (via close-trigger → island
                            // collapse) supaya tidak membeku terbuka
                            // saat bar muncul lagi. Dulu
                            // `set_expanded(false)` untuk panel pill
                            // lama; kini island yang menutup panel.
                            let cur = w.get_bar_close_trigger();
                            w.set_bar_close_trigger(cur + 1);
                            let _ = w.hide();
                            autohidden.set(true);
                        }
                        last_display.set(fullscreen::BarDisplay::Hidden);
                    }
                    _ => {
                        if autohidden.get() {
                            let _ = w.show();
                            autohidden.set(false);
                            // Notch maupun Pill menempel di tengah
                            // atas layar; pet bebas (tidak recenter).
                            if ui.get_app_notch_mode() != "pet" {
                                recenter_notch_live(w);
                            }
                        }
                        if want != last_display.get() {
                            w.set_bar_display(slint::SharedString::from(match want {
                                fullscreen::BarDisplay::Full => "full",
                                fullscreen::BarDisplay::ThinLine => "line",
                                fullscreen::BarDisplay::Hidden => "full", // tak tercapai
                            }));
                            last_display.set(want);
                        }
                    }
                }
            }
        },
    );

    // ---- Island Notch (Aksara): UI tick 250ms (spek §6) ----
    // Jam + tanggal + baterai + countdown Fokus didorong ke window
    // bar tiap 250ms (sama seperti tick UI Aksara). Bila Focus
    // selesai → toast + bunyi (Windows: SystemSounds.Asterisk
    // via voice; Linux: toast saja).
    let _notch_tick_timer = slint::Timer::default();
    {
        let bar_cell_tick = bar_win_cell.clone();
        let bar_store_tick = bar_store.clone();
        let ui_weak_tick = ui.as_weak();
        _notch_tick_timer.start(
            slint::TimerMode::Repeated,
            std::time::Duration::from_millis(250),
            move || {
                // Focus: cek deadline (selesai → toast + bunyi).
                let mut focus_finished = false;
                if let Ok(mut st) = bar_store_tick.lock() {
                    st.water.rollover_if_needed();
                    if st.focus.tick() {
                        focus_finished = true;
                    }
                }
                if focus_finished {
                    if let Some(ui) = ui_weak_tick.upgrade() {
                        ui.set_toast(slint::SharedString::from(
                            "Focus complete — Your focus session is finished. Time for a break.",
                        ));
                    }
                    #[cfg(target_os = "windows")]
                    {
                        voice::speak_event("Focus complete.");
                    }
                }
                // Dorong jam + Focus + Water + Todo + Shelf ke bar.
                let cell = bar_cell_tick.borrow();
                if let Some(w) = cell.as_ref() {
                    if let Ok(st) = bar_store_tick.lock() {
                        let (clock, date) = notch_state::clock_and_date();
                        let battery = notch_state::battery_pct().unwrap_or(-1);
                        push_notch_to_bar(w, &st, &clock, &date, battery);
                    }
                    // Pointer-inside (leave-timer Notch): apakah
                    // kursor di dalam batas window bar? (koordinat
                    // fisik; Slint has-hover tidak bisa dipakai —
                    // false saat kursor di atas tombol panel, panel
                    // menutup sendiri.) Bila kursor tak terbaca,
                    // anggap di dalam (jangan tutup paksa).
                    let inside = match fullscreen::cursor_pos() {
                        Some((cx, cy)) => {
                            let pos = w.window().position();
                            let size = w.window().size();
                            cx >= pos.x
                                && cx < pos.x + size.width as i32
                                && cy >= pos.y
                                && cy < pos.y + size.height as i32
                        }
                        None => true,
                    };
                    w.set_notch_pointer_inside(inside);
                }
            },
        );
    }

    // Rasio gauge pertama (sebelum tick timer 2 detik pertama).
    update_gauge_ratios(&ui);

    // ---- Trello auto-refresh: timer 1 detik (ala C#
    // DashboardViewModel: DispatcherTimer 1 detik + cek elapsed per
    // list terhadap interval — default 60 detik, field Settings >
    // General "Interval refresh Trello", key DB
    // `Trello.RefreshInterval`; skip bila list masih di-refresh —
    // `if (!IsRefreshing)`). BUKAN realtime (webhook/push sengaja
    // tidak dipakai — bikin PC lag, keputusan abeng 28 Nov 00:30).
    // Tick diam-diam: tidak toast, tidak menyentuh
    // `trello-refreshing` (timer .slint 600ms adalah watchdog
    // flag itu). Sync hanya mengganti array model — sama seperti
    // refresh manual — jadi detail kartu yang terbuka + `selected-card`
    // tidak disentuh. List yang jatuh tempo saja yang di-sync
    // (yang lain dilewat dengan string kosong).
    let _trello_auto_timer = slint::Timer::default();
    _trello_auto_timer.start(
        slint::TimerMode::Repeated,
        std::time::Duration::from_secs(1),
        {
            let ui_weak = ui.as_weak();
            let state = trello_sync_state.clone();
            let bar_store_timer = bar_store.clone();
            let edited_descs_timer = edited_descs.clone();
            let card_store_timer = trello_card_store.clone();
            let drag_state_timer = trello_drag_state.clone();
            move || {
                let Some(ui) = ui_weak.upgrade() else {
                    return;
                };
                let interval = trello_refresh_interval(&ui);
                let k = ui.get_trello_api_key().to_string();
                let t = ui.get_trello_token().to_string();
                if k.is_empty() || t.is_empty() {
                    return;
                }
                let base_url = ui.get_trello_base_url().to_string();
                let el = if state.is_due(0, interval) && !state.is_running(0) {
                    ui.get_editing_list_id().to_string()
                } else {
                    String::new()
                };
                let rl = if state.is_due(1, interval) && !state.is_running(1) {
                    ui.get_revision_list_id().to_string()
                } else {
                    String::new()
                };
                let ll = if state.is_due(2, interval) && !state.is_running(2) {
                    ui.get_late_list_id().to_string()
                } else {
                    String::new()
                };
                if el.is_empty() && rl.is_empty() && ll.is_empty() {
                    return;
                }
                spawn_trello_sync(
                    ui_weak.clone(),
                    k,
                    t,
                    base_url,
                    el,
                    rl,
                    ll,
                    false,
                    bar_store_timer.clone(),
                    state.clone(),
                    edited_descs_timer.clone(),
                    card_store_timer.clone(),
                    drag_state_timer.clone(),
                );
            }
        },
    );

    // ---- Google Sheets LIVE: inbox timer (250 ms) ----
    // Thread fetch/tulis mengirim SheetsInboxMsg lewat channel; timer
    // ini (jalan di thread UI) yang menerapkan ke state Rc<RefCell>
    // + mendorong grid + status. Timeout 45 detik: operasi yang
    // menggantung dibatalkan dengan pesan (saving_live direset, draft
    // dipertahankan).
    let _sheets_inbox_timer = slint::Timer::default();
    _sheets_inbox_timer.start(
        slint::TimerMode::Repeated,
        std::time::Duration::from_millis(250),
        {
            let ui_weak = ui.as_weak();
            let db_inbox = db.clone();
            let state_inbox = sheet_state.clone();
            let sheet_cell_inbox = sheet_win_cell.clone();
            let inbox_inbox = sheets_inbox.clone();
            let pending_inbox = sheets_pending_save.clone();
            let deadline_inbox = sheets_op_deadline.clone();
            let tx_inbox = (*sheets_tx).clone();
            move || {
                // Timeout operasi yang menggantung.
                if let Some(started) = *deadline_inbox.borrow() {
                    if started.elapsed() > std::time::Duration::from_secs(45) {
                        *deadline_inbox.borrow_mut() = None;
                        let mut st = state_inbox.borrow_mut();
                        let was_saving = st.saving_live;
                        st.saving_live = false;
                        *pending_inbox.borrow_mut() = None;
                        if let Some(ui) = ui_weak.upgrade() {
                            let msg = if was_saving {
                                "Penyimpanan ke Google Sheets kehabisan waktu — perubahan masih tersimpan sebagai draft."
                            } else {
                                "Pengambilan data Google Sheets kehabisan waktu — menampilkan data terakhir."
                            };
                            set_sheet_status_both(&ui, &sheet_cell_inbox, msg);
                        }
                    }
                }
                let mut rx_guard = inbox_inbox.borrow_mut();
                let Some(rx) = rx_guard.as_mut() else {
                    return;
                };
                while let Ok(msg) = rx.try_recv() {
                    match msg {
                        SheetsInboxMsg::SyncLive(fetch) => {
                            let Some(ui) = ui_weak.upgrade() else {
                                continue;
                            };
                            let mut st = state_inbox.borrow_mut();
                            if st.saving_live {
                                // Simpan sedang jalan — grid fetch ini
                                // sudah basi dibanding rencana simpan;
                                // buang, tapi POINTS tetap dipakai.
                                drop(st);
                                apply_live_points(&ui, &db_inbox, fetch.points);
                                continue;
                            }
                            let (display, applied, remaining) =
                                apply_live_to_state(&mut st, &db_inbox, &fetch);
                            let status = live_sheet_status(&st, applied, &remaining);
                            push_sheet_grids_both(&ui, &sheet_cell_inbox, &st, &display);
                            set_sheet_status_both(&ui, &sheet_cell_inbox, &status);
                            apply_live_points(&ui, &db_inbox, fetch.points);
                            *deadline_inbox.borrow_mut() = None;
                        }
                        SheetsInboxMsg::SyncFailed(e) => {
                            let Some(ui) = ui_weak.upgrade() else {
                                continue;
                            };
                            // Pesan juga di toast (bukan hanya status
                            // spreadsheet) supaya user yang hanya melihat
                            // dashboard tahu kenapa POINTS 0 — fetch
                            // hanya jalan di startup + Muat Ulang manual,
                            // jadi toast tidak spam (28 Nov 2026).
                            ui.set_toast(slint::SharedString::from(format!(
                                "Google Sheets gagal: {}",
                                e
                            )));
                            set_sheet_status_both(
                                &ui,
                                &sheet_cell_inbox,
                                &format!(
                                    "Gagal mengambil data live dari Google Sheets: {} — menampilkan data terakhir.",
                                    e
                                ),
                            );
                            *deadline_inbox.borrow_mut() = None;
                        }
                        SheetsInboxMsg::SyncOffline => {
                            let Some(ui) = ui_weak.upgrade() else {
                                continue;
                            };
                            let mut st = state_inbox.borrow_mut();
                            st.live = false; // kolom dipertahankan
                            let status = offline_sheet_status(&st);
                            drop(st);
                            set_sheet_status_both(&ui, &sheet_cell_inbox, &status);
                            *deadline_inbox.borrow_mut() = None;
                        }
                        SheetsInboxMsg::SaveFresh {
                            live,
                            range_start_row,
                            merged,
                        } => {
                            let Some(ui) = ui_weak.upgrade() else {
                                continue;
                            };
                            let mut st = state_inbox.borrow_mut();
                            // Guard ANTI-MENCLOK terhadap data live terbaru.
                            if let Some(block_msg) = st.check_save(&live.rows) {
                                st.saving_live = false;
                                *deadline_inbox.borrow_mut() = None;
                                drop(st);
                                set_sheet_guard_both(&ui, &sheet_cell_inbox, &block_msg);
                                // Guard saja tidak cukup: guard-result hanya
                                // dibaca commit-save() secara sinkron, jadi
                                // blokir async ini TIDAK terlihat kalau
                                // status bar tidak ikut ditulis (28 Nov
                                // 2026: status macet di "Menyimpan…").
                                set_sheet_status_both(&ui, &sheet_cell_inbox, &block_msg);
                                continue;
                            }
                            match compute_live_save(&st, &live, &merged, range_start_row) {
                                Err(block_msg) => {
                                    st.saving_live = false;
                                    *deadline_inbox.borrow_mut() = None;
                                    drop(st);
                                    set_sheet_guard_both(&ui, &sheet_cell_inbox, &block_msg);
                                    set_sheet_status_both(&ui, &sheet_cell_inbox, &block_msg);
                                }
                                Ok(plan) => {
                                    if plan.updates.is_empty() && plan.appends.is_empty() {
                                        // Tidak ada yang perlu di-push — tapi
                                        // data live segar SUDAH di tangan:
                                        // terapkan supaya baris yang
                                        // disisipkan dari luar ikut terlihat
                                        // (jangan commit_save(merged) — itu
                                        // malah menimpa loaded dengan grid
                                        // basi).
                                        let fetch = LiveFetch {
                                            first_sheet_row: range_start_row
                                                + live.header_row as i32
                                                + 1,
                                            live,
                                            points: None,
                                        };
                                        let (display, _applied, _remaining) =
                                            apply_live_to_state(
                                                &mut st, &db_inbox, &fetch,
                                            );
                                        push_sheet_grids_both(
                                            &ui,
                                            &sheet_cell_inbox,
                                            &st,
                                            &display,
                                        );
                                        set_sheet_guard_both(&ui, &sheet_cell_inbox, "");
                                        set_sheet_status_both(
                                            &ui,
                                            &sheet_cell_inbox,
                                            "✓ Tidak ada perubahan untuk disimpan",
                                        );
                                        st.saving_live = false;
                                        *deadline_inbox.borrow_mut() = None;
                                    } else {
                                        *pending_inbox.borrow_mut() = Some(PendingLiveSave {
                                            merged: merged.clone(),
                                            draft_snapshot: plan.draft_snapshot.clone(),
                                        });
                                        set_sheet_status_both(
                                            &ui,
                                            &sheet_cell_inbox,
                                            "Menyimpan ke Google Sheets…",
                                        );
                                        request_live_push(
                                            db_inbox.clone(),
                                            tx_inbox.clone(),
                                            plan,
                                        );
                                    }
                                }
                            }
                        }
                        SheetsInboxMsg::SaveFreshFailed(e) => {
                            let Some(ui) = ui_weak.upgrade() else {
                                continue;
                            };
                            let mut st = state_inbox.borrow_mut();
                            st.saving_live = false;
                            *deadline_inbox.borrow_mut() = None;
                            drop(st);
                            let msg = format!(
                                "Gagal membaca data terbaru dari Google Sheets: {} — simpan dibatalkan, perubahan masih tersimpan sebagai draft.",
                                e
                            );
                            set_sheet_guard_both(&ui, &sheet_cell_inbox, &msg);
                            // Sama seperti blokir guard: status bar harus
                            // ikut ditulis, kalau tidak pesan ini tidak
                            // terlihat (guard-result hanya dibaca sinkron).
                            set_sheet_status_both(&ui, &sheet_cell_inbox, &msg);
                        }
                        SheetsInboxMsg::SavePushed => {
                            let Some(ui) = ui_weak.upgrade() else {
                                continue;
                            };
                            let Some(pending) = pending_inbox.borrow_mut().take() else {
                                continue;
                            };
                            let mut st = state_inbox.borrow_mut();
                            // Draft yang masuk SELAMA flight dipertahankan:
                            // commit dulu, lalu rekam ulang dengan nilai
                            // asli = nilai sel saat ini (supaya
                            // apply_drafts tetap cocok).
                            let current_drafts = st.drafts.clone();
                            st.commit_save(pending.merged.clone());
                            persist_sheet_snapshot(
                                &db_inbox,
                                &spreadsheet_guard::SheetSnapshot {
                                    sheet_id: st.sheet_id.clone(),
                                    sheet_name: st.sheet_name.clone(),
                                    rows: pending.merged.clone(),
                                    headers: st.headers.clone(),
                                    key_column: st.key_column,
                                    first_sheet_row: st.first_sheet_row,
                                },
                            );
                            for d in &current_drafts {
                                let was_pushed = pending.draft_snapshot.iter().any(|s| {
                                    s.row_key == d.row_key
                                        && s.column_index == d.column_index
                                        && s.sheet_row_number == d.sheet_row_number
                                        && s.value == d.value
                                });
                                if was_pushed {
                                    continue;
                                }
                                let row0 = find_row_by_key(&st.loaded, st.key_column, &d.row_key)
                                    .or_else(|| {
                                        let idx = d.sheet_row_number - st.first_sheet_row;
                                        if idx >= 0 && (idx as usize) < st.loaded.len() {
                                            Some(idx as usize)
                                        } else {
                                            None
                                        }
                                    });
                                if let Some(r) = row0 {
                                    let orig = st
                                        .loaded
                                        .get(r)
                                        .and_then(|row| row.get(d.column_index as usize))
                                        .cloned()
                                        .unwrap_or_default();
                                    st.record_edit(r, d.column_index as usize, &orig, &d.value);
                                }
                            }
                            persist_sheet_drafts(&db_inbox, &st.drafts);
                            let display = sheet_display_rows(&st);
                            push_sheet_grids_both(&ui, &sheet_cell_inbox, &st, &display);
                            set_sheet_guard_both(&ui, &sheet_cell_inbox, "");
                            let late_n = st.drafts.len();
                            let status = if late_n > 0 {
                                format!(
                                    "✓ Semua perubahan tersimpan ke Google Sheets & SQLite ({} perubahan baru masih tersimpan sebagai draft)",
                                    late_n
                                )
                            } else {
                                "✓ Semua perubahan tersimpan ke Google Sheets & SQLite"
                                    .to_string()
                            };
                            set_sheet_status_both(&ui, &sheet_cell_inbox, &status);
                            st.saving_live = false;
                            *deadline_inbox.borrow_mut() = None;
                        }
                        SheetsInboxMsg::SavePushFailed(e) => {
                            let Some(ui) = ui_weak.upgrade() else {
                                continue;
                            };
                            let mut st = state_inbox.borrow_mut();
                            st.saving_live = false;
                            *deadline_inbox.borrow_mut() = None;
                            *pending_inbox.borrow_mut() = None;
                            drop(st);
                            let msg = format!(
                                "Gagal menyimpan ke Google Sheets: {} — perubahan masih tersimpan sebagai draft.",
                                e
                            );
                            set_sheet_guard_both(&ui, &sheet_cell_inbox, &msg);
                            set_sheet_status_both(&ui, &sheet_cell_inbox, &msg);
                        }
                    }
                }
            }
        },
    );

    // ---- Mode pet: idle wander HALUS (SYARAT TEGAS abeng) ----
    // Timer 120 ms menggeser avatar beberapa px per tick menuju
    // satu titik target (ease-out: 8% sisa jarak, 1–5 px/tick)
    // — gerakan meluncur, BUKAN teleport tiap 2 detik seperti
    // wander lama. Target baru diambil tiap 4–8 detik / saat
    // tercapai, selalu di dalam LAYAR (bukan window utama —
    // diubah 27 Nov 2026, pet melayang di atas semua window).
    // Tidak jalan saat di-hover, saat panel mengembang, atau
    // 5 detik setelah di-drag. Mode notch tidak wander.
    let pet_wander_target: std::rc::Rc<std::cell::RefCell<Option<(i32, i32)>>> =
        std::rc::Rc::new(std::cell::RefCell::new(None));
    let pet_wander_deadline: std::rc::Rc<std::cell::RefCell<Instant>> =
        std::rc::Rc::new(std::cell::RefCell::new(Instant::now()));
    // Bounds wander (min_x, min_y, max_x, max_y, physical px) —
    // di-refresh hanya saat target baru dipilih, supaya tidak
    // buka koneksi X tiap tick 120 ms.
    let pet_wander_bounds: std::rc::Rc<std::cell::RefCell<Option<(i32, i32, i32, i32)>>> =
        std::rc::Rc::new(std::cell::RefCell::new(None));
    let _pet_wander_timer = slint::Timer::default();
    _pet_wander_timer.start(
        slint::TimerMode::Repeated,
        std::time::Duration::from_millis(120),
        {
            let ui_weak = ui.as_weak();
            let bar_cell = bar_win_cell.clone();
            let pet_last_drag = pet_last_drag.clone();
            let target_cell = pet_wander_target.clone();
            let deadline_cell = pet_wander_deadline.clone();
            let bounds_cell = pet_wander_bounds.clone();
            move || {
                let Some(ui) = ui_weak.upgrade() else {
                    return;
                };
                if ui.get_app_notch_mode().as_str() != "pet" {
                    return;
                }
                let bar_borrow = bar_cell.borrow();
                let Some(w) = bar_borrow.as_ref() else {
                    return;
                };
                if w.get_pet_hovering() || w.get_expanded() {
                    return;
                }
                let last_drag = pet_last_drag
                    .lock()
                    .map(|t| *t)
                    .unwrap_or(Instant::now());
                if last_drag.elapsed() <= std::time::Duration::from_secs(5) {
                    return;
                }
                let scale = w.window().scale_factor();
                if scale <= 0.0 {
                    return;
                }
                let pet = (84f32 * scale) as i32;
                let pos = w.window().position();
                let now = Instant::now();
                // Target baru bila belum ada, sudah tercapai
                // (±4 px), atau tenggat lewat.
                let need_new = match *target_cell.borrow() {
                    None => true,
                    Some((tx, ty)) => {
                        (pos.x - tx).abs() <= 4 && (pos.y - ty).abs() <= 4
                    }
                } || *deadline_cell.borrow() <= now;
                if need_new {
                    // Bounds = LAYAR; fallback: bounds terakhir /
                    // window utama bila ukuran layar tak terbaca.
                    let bounds = match screen_size() {
                        Some((sw, sh)) => {
                            (0, 0, (sw - pet).max(0), (sh - pet).max(0))
                        }
                        None => match *bounds_cell.borrow() {
                            Some(b) => b,
                            None => {
                                let win = ui.window();
                                let mpos = win.position();
                                let msize = win.size();
                                let min_y = mpos.y + (28f32 * scale) as i32;
                                (
                                    mpos.x,
                                    min_y,
                                    (mpos.x + msize.width as i32 - pet).max(mpos.x),
                                    (mpos.y + msize.height as i32 - pet).max(min_y),
                                )
                            }
                        },
                    };
                    *bounds_cell.borrow_mut() = Some(bounds);
                    let (min_x, min_y, max_x, max_y) = bounds;
                    // Acak dari jam nano (tanpa crate rand) —
                    // target min 60 px dari posisi sekarang.
                    let nanos = std::time::SystemTime::now()
                        .duration_since(std::time::UNIX_EPOCH)
                        .map(|d| d.subsec_nanos())
                        .unwrap_or(0);
                    let mut nx = pos.x;
                    let mut ny = pos.y;
                    for i in 0..6u32 {
                        let seed = nanos.wrapping_add(i.wrapping_mul(2654435761));
                        let cx = min_x
                            + ((seed / 97) % ((max_x - min_x).max(1) as u32)) as i32;
                        let cy = min_y
                            + ((seed / 131) % ((max_y - min_y).max(1) as u32)) as i32;
                        if (cx - pos.x).abs() + (cy - pos.y).abs() >= 60 {
                            nx = cx;
                            ny = cy;
                            break;
                        }
                        if i == 5 {
                            nx = cx;
                            ny = cy;
                        }
                    }
                    *target_cell.borrow_mut() = Some((nx, ny));
                    *deadline_cell.borrow_mut() =
                        now + std::time::Duration::from_secs(4 + (nanos % 4) as u64);
                }
                // Satu langkah halus menuju target (ease-out).
                let Some((tx, ty)) = *target_cell.borrow() else {
                    return;
                };
                let dx = tx - pos.x;
                let dy = ty - pos.y;
                if dx == 0 && dy == 0 {
                    return;
                }
                let step_x = ((dx as f32 * 0.08) as i32).clamp(-5, 5);
                let step_x = if step_x == 0 { dx.signum() } else { step_x };
                let step_y = ((dy as f32 * 0.08) as i32).clamp(-5, 5);
                let step_y = if step_y == 0 { dy.signum() } else { step_y };
                w.window().set_position(slint::PhysicalPosition::new(
                    pos.x + step_x,
                    pos.y + step_y,
                ));
            }
        },
    );

    // ---- Mode pet PetDex: animasi frame sprite (50 ms) ----
    // Timer 50 ms memajukan mesin animasi PetDex (durasi tiap frame
    // 110–320 ms — tick harus lebih cepat dari frame terpendek supaya
    // tidak ada frame yang terlewat) dan mendorong (baris, kolom)
    // frame ke window bar. State diambil dari mood + gerakan yang
    // SUDAH ADA — jangan sistem mood baru: bergerak → RunningRight /
    // RunningLeft (arah x window); diam → PetState::from_mood
    // (happy → Waving, surprised → Jumping, running → Running,
    // waiting → Waiting, failed → Failed, review → Review,
    // selebihnya Idle; tidur juga Idle — baris idle sudah berisi
    // frame mata terpejam). Ganti state TIDAK di-fade (opacity): state berbalik Idle ↔ Running tiap langkah wander,
    // fade akan menahan sprite di opacity 0 terus-menerus; yang
    // membuat animasi smooth adalah durasi per-frame engine
    // (tidak ada frame yang dilewat/dilompati).
    let _pet_frame_timer = slint::Timer::default();
    _pet_frame_timer.start(
        slint::TimerMode::Repeated,
        std::time::Duration::from_millis(50),
        {
            let ui_weak = ui.as_weak();
            let bar_cell = bar_win_cell.clone();
            let pet_runtime = pet_runtime.clone();
            let bar_store_timer = bar_store.clone();
            move || {
                let Some(ui) = ui_weak.upgrade() else {
                    return;
                };
                if ui.get_app_notch_mode().as_str() != "pet" {
                    return;
                }
                let bar_borrow = bar_cell.borrow();
                let Some(w) = bar_borrow.as_ref() else {
                    return;
                };
                if !w.get_pet_sprite_active() {
                    return;
                }
                let mut rt = pet_runtime.borrow_mut();
                if rt.sheet.is_none() {
                    return;
                }
                let pos = w.window().position();
                let dx = rt.last_x.map(|lx| pos.x - lx).unwrap_or(0);
                rt.last_x = Some(pos.x);
                let mood = bar_store_timer
                    .lock()
                    .ok()
                    .and_then(|st| match &st.pet_mood_until {
                        Some((m, until)) if *until > Instant::now() => Some(m.clone()),
                        _ => None,
                    })
                    .unwrap_or_else(|| "idle".to_string());
                let desired = if dx > 0 {
                    petdex::PetState::RunningRight
                } else if dx < 0 {
                    petdex::PetState::RunningLeft
                } else {
                    // Mood → state (PetState::from_mood): happy →
                    // Waving, surprised → Jumping, running → Running,
                    // waiting → Waiting, failed → Failed, review →
                    // Review, selebihnya Idle.
                    petdex::PetState::from_mood(&mood)
                };
                if rt.engine.state() != desired {
                    rt.engine.set_state(desired);
                }
                let frame = rt.engine.tick(50);
                if (frame.row, frame.col) != rt.last_frame {
                    rt.last_frame = (frame.row, frame.col);
                    w.set_pet_frame_row(frame.row as i32);
                    w.set_pet_frame_col(frame.col as i32);
                }
            }
        },
    );

    // Buka Dynamic Bar ~2,5 detik setelah start (setelah splash
    // selesai — bootstrapper ~2 detik) bila visibilitas tersimpan
    // mengizinkan (default tampil).
    let _bar_open_timer = slint::Timer::default();
    _bar_open_timer.start(
        slint::TimerMode::SingleShot,
        std::time::Duration::from_millis(2500),
        {
            let ui_weak = ui.as_weak();
            let cell = bar_win_cell.clone();
            let vis = bar_visible.clone();
            let store = bar_store.clone();
            let db_clone = db.clone();
            let pet_last_drag = pet_last_drag.clone();
            let pet_runtime = pet_runtime.clone();
            move || {
                if let Some(ui) = ui_weak.upgrade() {
                    if ui.get_app_dynamic_bar_visible() {
                        open_dynamic_bar_window(
                            &cell,
                            &vis,
                            &ui_weak,
                            &store,
                            &db_clone,
                            &pet_last_drag,
                            &pet_runtime,
                        );
                    }
                }
            }
        },
    );

    // QA helpers (SETELAH semua callback Rust terdaftar — watcher
    // radial memanggil callback Rust; dibuka sebelum registrasi =
    // no-op). --radial-test: buka radial di cursor; --toolbox: buka
    // ToolboxWindow (tanpa jalur UI — roda radial belum memanggil
    // open-toolbox).
    if radial_test {
        ui.set_radial_open(true);
    }
    if toolbox_test {
        open_toolbox_window(
            &toolbox_win_cell,
            &toolbox_visible,
            &ui.as_weak(),
            &toolbox_state,
            "MantraNama".to_string(),
        );
    }

    // BATCH executor: kuras channel log run tiap 200ms (pola sama
    // seperti _sheets_inbox_timer). Setelah run berakhir: refresh OUTPUT
    // (existence), has-manifest bila buat_master sukses, toast
    // "[SUCCESS] Batch Selesai.".
    let _batch_exec_timer = slint::Timer::default();
    _batch_exec_timer.start(
        slint::TimerMode::Repeated,
        std::time::Duration::from_millis(200),
        {
            let ui_weak = ui.as_weak();
            let handle = batch_run_handle.clone();
            let st = batch_state.clone();
            let pl = proc_log.clone();
            let task_cell = task_win.clone();
            let batch_c = batch_win_cell.clone();
            let doc_c = doc_win_cell.clone();
            let bar_pump = bar_store.clone();
            move || {
                let Some(ui) = ui_weak.upgrade() else {
                    return;
                };
                // TIDAK ada reaper window terlepas mati di sini
                // (crash window terlepas, 29 Nov 2026): eksperimen
                // A/B/D membuktikan membuang handle mati TIDAK
                // mencegah panic `set_title` — pemicunya evaluasi
                // properti internal Slint 1.19 (backend winit
                // mengabaikan WindowEvent::Destroyed), bukan kode
                // kita. Reaper hanya menambah spam panic tertangkap
                // dari probe `position()` tiap 200 ms. Window mati
                // tetap dibersihkan lewat guard sync/chrome (probe
                // → drop_dead_*) dan dock yang dikeraskan; jalur
                // tutup OS yang normal (WM_DELETE_WINDOW →
                // CloseRequested → dock) terverifikasi aman.
                let _ = &batch_c;
                let _ = &doc_c;
                let mut rx_guard = handle.rx.lock().unwrap();
                let Some(rx) = rx_guard.as_mut() else {
                    return;
                };
                let mut changed = false;
                let mut finished: Option<bool> = None; // Some(true)=AllDone, Some(false)=Stopped
                while let Ok(msg) = rx.try_recv() {
                    match msg {
                        batch_exec::BatchExecMsg::Line(l) => {
                            pl.lock().unwrap().add_log(l.clone());
                            // Task Manager (tahap 5): baris log hidup
                            // masuk ke detail tugas aktif.
                            let mut s = st.lock().unwrap();
                            if let Some(t) = s.active_task_mut() {
                                t.append_line(&l);
                                push_tasks_to_ui(&ui, &s);
                                push_tasks_to_panel(&task_cell, &s);
                            }
                            changed = true;
                        }
                        batch_exec::BatchExecMsg::RootDone { root, code } => {
                            let mut lg = pl.lock().unwrap();
                            if code == 0 {
                                lg.add_log(format!("[INFO] Selesai: {}", root));
                            } else {
                                lg.add_log(format!("[ERROR] Gagal (exit {}): {}", code, root));
                            }
                            // Task Manager: fase root ini selesai.
                            let mut s = st.lock().unwrap();
                            if let Some(t) = s.active_task_mut() {
                                t.set_phase_by_root(
                                    &root,
                                    if code == 0 {
                                        batch::PhaseState::Done
                                    } else {
                                        batch::PhaseState::Failed
                                    },
                                );
                                push_tasks_to_ui(&ui, &s);
                                push_tasks_to_panel(&task_cell, &s);
                            }
                            changed = true;
                        }
                        batch_exec::BatchExecMsg::Error(e) => {
                            pl.lock().unwrap().add_log(format!("[ERROR] {}", e));
                            // Task Manager: tugas gagal (AllDone yang
                            // datang sesudahnya tidak menimpa status
                            // ini — lihat penjaga `Failed` di bawah).
                            let mut s = st.lock().unwrap();
                            if let Some(t) = s.active_task_mut() {
                                t.state = batch::TaskState::Failed;
                                t.append_line(&e);
                                push_tasks_to_ui(&ui, &s);
                                push_tasks_to_panel(&task_cell, &s);
                            }
                            changed = true;
                        }
                        batch_exec::BatchExecMsg::AllDone => {
                            finished = Some(true);
                        }
                        batch_exec::BatchExecMsg::Stopped => {
                            finished = Some(false);
                        }
                    }
                }
                // Pet: selama BATCH jalan, segarkan mood "running"
                // (tugas aktif) — hanya bila ada pesan masuk di tick
                // ini (aktivitas nyata) dan run belum selesai; bila
                // run selesai, mood akhir ("failed"/"review"/
                // "waiting") di bawah yang menang.
                if finished.is_none() && changed && handle.is_running() {
                    set_pet_mood(&bar_pump, "running", 10);
                }
                if changed {
                    push_log_lines(&ui, &pl);
                }
                if let Some(ok) = finished {
                    // Mood akhir pet (dipakai di bawah): dihitung dari
                    // apa yang terjadi di blok ini.
                    let mut went_waiting = false;
                    let mut run_failed = false;
                    {
                        let mut s = st.lock().unwrap();
                        batch::rescan_all(&mut s.roots);
                        // PR #9: script bisa membuat/menghapus file ->
                        // hitungan basi, minta ulang ke worker.
                        s.invalidate_counts();
                        if ok && !handle.failed.load(Ordering::SeqCst) {
                            let script = handle.script_file.lock().unwrap().clone();
                            if script.to_ascii_lowercase().contains("buat_master") {
                                s.has_manifest = true;
                            }
                        }
                        // Task Manager (tahap 5): selesaikan tugas
                        // aktif — atau masuk "Menunggu save" bila ini
                        // Fase 1 (buat_master, bukan duplikat) dan ada
                        // Fase 2 yang harus jalan setelah Photoshop
                        // selesai menyimpan.
                        if let Some(t) = s.active_task_mut() {
                            let title = t.title.to_ascii_lowercase();
                            let is_fase1 =
                                title.contains("buat_master") && !title.contains("duplikat");
                            let failed_before = t.state == batch::TaskState::Failed;
                            if ok && is_fase1 && !failed_before {
                                t.state = batch::TaskState::WaitingSave;
                                // Pet: Fase 1 menunggu save Photoshop —
                                // "waiting" (mood akhir di bawah).
                                went_waiting = true;
                                t.followups = vec!["BUAT MASTER (duplikat)".to_string()];
                                for p in t.phases.iter_mut() {
                                    if p.state == batch::PhaseState::Running {
                                        p.state = batch::PhaseState::Done;
                                    }
                                }
                            } else {
                                t.state = if ok && !failed_before {
                                    batch::TaskState::Done
                                } else {
                                    batch::TaskState::Failed
                                };
                                // Pet: gagal bila run dibatalkan / tugas
                                // sudah Failed sebelumnya (mood akhir di
                                // bawah; gagal per-root juga tertangkap
                                // via handle.failed).
                                run_failed = !ok || failed_before;
                                for p in t.phases.iter_mut() {
                                    if p.state == batch::PhaseState::Running {
                                        p.state = if ok && !failed_before {
                                            batch::PhaseState::Done
                                        } else {
                                            batch::PhaseState::Failed
                                        };
                                    }
                                }
                                // Fase 2 selesai → tugas Fase 1 yang
                                // dilanjutkan ikut selesai (atau kembali
                                // menunggu save bila Fase 2 dibatalkan).
                                // Tugas itu dikenali dari fase
                                // "BUAT MASTER (duplikat)": saat duplikat
                                // dimulai, batch_start_run mengubahnya
                                // jadi Running + menambah fase itu — jadi
                                // state WaitingSave sudah tidak ada dan
                                // pencarian WaitingSave tidak pernah
                                // cocok (bug: tugas Fase 1 macet
                                // "Berjalan" selamanya).
                                if title.contains("duplikat") {
                                    for other in s.tasks.iter_mut() {
                                        // Hanya tugas yang masih berjalan
                                        // (jangan bangkitkan yang sudah
                                        // Dibatalkan user saat Fase 2 jalan).
                                        if other.state != batch::TaskState::Running {
                                            continue;
                                        }
                                        let has_dup_phase = other.phases.iter().any(|p| {
                                            p.label == "BUAT MASTER (duplikat)"
                                        });
                                        if !has_dup_phase {
                                            continue;
                                        }
                                        if !ok {
                                            // Dibatalkan: kembali ke posisi
                                            // sebelum Fase 2 — menunggu save,
                                            // follow-up utuh lagi.
                                            other.state = batch::TaskState::WaitingSave;
                                            // Pet: kembali menunggu (mood
                                            // akhir di bawah).
                                            went_waiting = true;
                                            other.followups =
                                                vec!["BUAT MASTER (duplikat)".to_string()];
                                            other.phases.retain(|p| {
                                                p.label != "BUAT MASTER (duplikat)"
                                            });
                                        } else if !failed_before {
                                            other.state = batch::TaskState::Done;
                                            other.followups.clear();
                                            for p in other.phases.iter_mut() {
                                                if p.state == batch::PhaseState::Running
                                                    || p.state == batch::PhaseState::Pending
                                                {
                                                    p.state = batch::PhaseState::Done;
                                                }
                                            }
                                        } else {
                                            other.state = batch::TaskState::Failed;
                                            for p in other.phases.iter_mut() {
                                                if p.label == "BUAT MASTER (duplikat)" {
                                                    p.state = batch::PhaseState::Failed;
                                                }
                                            }
                                        }
                                    }
                                }
                            }
                        }
                        if !ok {
                            if let Some(t) = s.active_task_mut() {
                                t.state = batch::TaskState::Cancelled;
                            }
                        }
                    }
                    push_batch_to_ui(&ui, &st.lock().unwrap(), &batch_c);
                    push_tasks_to_panel(&task_cell, &st.lock().unwrap());
                    ui.set_batch_running(false);
                    sync_batch_to_open_window(&batch_c, &ui);
                    // Pet: mood akhir run (kanal pet_mood_until —
                    // kedaluwarsa → idle). Gagal DIDAHULUKAN atas
                    // menunggu: Fase 1 yang selesai tapi ada root gagal
                    // (exit != 0) tetap masuk WaitingSave di state tugas
                    // (logika BATCH yang sudah ada — jangan diubah),
                    // tapi pet harus menunjukkan "failed", bukan
                    // "waiting". Selesai bersih → "review" 5 dtk (hasil
                    // menunggu QC); dihentikan user → tanpa mood (idle).
                    if ok && (run_failed || handle.failed.load(Ordering::SeqCst)) {
                        set_pet_mood(&bar_pump, "failed", 5);
                        voice::speak_event("Ada tugas batch yang gagal.");
                    } else if went_waiting {
                        set_pet_mood(&bar_pump, "waiting", 1800);
                    } else if ok {
                        set_pet_mood(&bar_pump, "review", 5);
                    }
                    let toast = if ok {
                        if handle.failed.load(Ordering::SeqCst) {
                            "[SUCCESS] Batch Selesai (ada folder yang gagal — cek log)."
                        } else {
                            "[SUCCESS] Batch Selesai."
                        }
                    } else {
                        "[WARNING] Proses dihentikan oleh User."
                    };
                    ui.set_toast(slint::SharedString::from(toast));
                    // Sakuga (§22.1): Batch selesai = burst "SELESAI!"
                    // (hanya saat preset Sakuga aktif; helper yang
                    // mengecek). Gagal/dihentikan user = tanpa burst.
                    if ok {
                        theme::trigger_sakuga_burst(&ui, "SELESAI!", 0.5, 0.5);
                    }
                    pl.lock().unwrap().add_log(toast.to_string());
                    push_log_lines(&ui, &pl);
                }
            }
        },
    );

    // Folder Reguler: kuras hasil scan latar tiap 250ms (pola
    // _batch_exec_timer). Hasil scan masuk ke daftar BATCH + popup
    // Kelola; bulan dipilih ulang dari hasil scan. Scan penuh yang
    // selesai juga menyimpan cache (DB) untuk buka instan berikutnya.
    let _reguler_scan_timer = slint::Timer::default();
    _reguler_scan_timer.start(
        slint::TimerMode::Repeated,
        std::time::Duration::from_millis(250),
        {
            let ui_weak = ui.as_weak();
            let st = batch_state.clone();
            let scan = reguler_scan_state.clone();
            let rxh = reguler_scan_rx.clone();
            let handle = batch_run_handle.clone();
            let batch_c = batch_win_cell.clone();
            let db_c = db.clone();
            let cres_rx = count_res_rx.clone();
            move || {
                let Some(ui) = ui_weak.upgrade() else {
                    return;
                };
                // Kuras hasil hitung file latar (PR #9): masukkan ke
                // cache, lalu push ulang tree supaya angkanya muncul
                // progresif (tiap folder selesai dihitung). Hasil
                // yang sudah di-invalidate dibuang `apply_count_result`.
                {
                    let mut any = false;
                    {
                        let rxg = cres_rx.lock().unwrap();
                        let mut stg = st.lock().unwrap();
                        while let Ok((path, counts)) = rxg.try_recv() {
                            if stg.apply_count_result(&path, counts) {
                                any = true;
                            }
                        }
                    }
                    if any {
                        push_batch_to_ui(&ui, &st.lock().unwrap(), &batch_c);
                    }
                }
                // Hasil scan didorong SELALU (bukan hanya saat popup
                // Kelola terbuka): daftar Folder Reguler di tampilan
                // awal BATCH membaca baris yang sama (28 Nov 2026).
                let mut rx_guard = rxh.lock().unwrap();
                let Some(rx) = rx_guard.as_mut() else {
                    return;
                };
                let mut got: Option<(String, Vec<batch::RegulerRow>)> = None;
                while let Ok(msg) = rx.try_recv() {
                    got = Some(msg);
                }
                drop(rx_guard);
                if let Some((dir, rows)) = got {
                    let mut sc = scan.lock().unwrap();
                    // Abaikan hasil scan lama bila pengguna sudah pindah
                    // direktori sementara scan lama masih berjalan.
                    if sc.dir != dir {
                        return;
                    }
                    sc.all = rows.clone();
                    sc.scanning = false;
                    // Simpan cache scan penuh (buka instan berikutnya).
                    let cache = batch::RegulerCache {
                        dir: dir.clone(),
                        scanned_at: batch::now_unix(),
                        months: batch::reguler_month_fingerprints(std::path::Path::new(&dir)),
                        rows,
                        counts_v: 2,
                    };
                    eprintln!(
                        "[reguler-scan] {}: scan penuh selesai, {} baris, {} bulan — cache disimpan",
                        dir,
                        cache.rows.len(),
                        cache.months.len()
                    );
                    save_reguler_cache(&db_c, &cache);
                    let run_active = handle.is_running();
                    push_reguler_to_ui(&ui, &st.lock().unwrap(), &sc, run_active, &batch_c);
                }
            }
        },
    );

    // ui.run() mengambil alih event loop; show() sudah dipanggil di atas.
    ui.run()?;
    Ok(())
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn range_start_row_parsing() {
        assert_eq!(range_start_row("A1:Z"), 1);
        assert_eq!(range_start_row("A3:Z"), 3);
        assert_eq!(range_start_row("ALL DATA REGULER!A3:Z"), 3);
        assert_eq!(range_start_row("EDITOR HARIAN!J14"), 14);
        assert_eq!(range_start_row(""), 1);
    }

    #[test]
    fn reguler_display_rows_fallback_dedups_same_school() {
        // Satu sekolah bisa punya dua entri working set (folder sekolah
        // + subfolder PILIHAN-nya) — Daftar menampilkan SEKOLAH, jadi
        // nama yang sama hanya boleh muncul sekali (28 Nov 2026).
        let mut st = batch::BatchState::default();
        st.working_set = vec![
            batch::WorkingSetEntry {
                name: "26_TK PUTRA AMANAH (SUSULAN)".to_string(),
                path: "/tmp/x/26_TK PUTRA AMANAH (SUSULAN)/PILIHAN".to_string(),
            },
            batch::WorkingSetEntry {
                name: "26_TK PUTRA AMANAH (SUSULAN)".to_string(),
                path: "/tmp/x/26_TK PUTRA AMANAH (SUSULAN)".to_string(),
            },
            batch::WorkingSetEntry {
                name: "SDN LAIN".to_string(),
                path: "/tmp/x/SDN LAIN".to_string(),
            },
        ];
        let scan = RegulerScanState {
            dir: String::new(),
            all: vec![],
            filter: String::new(),
            month: String::new(),
            scanning: false,
        };
        let (rows, is_fallback) = reguler_display_rows(&st, &scan);
        assert!(is_fallback);
        assert_eq!(rows.len(), 2);
        assert_eq!(rows[0].sekolah, "26_TK PUTRA AMANAH (SUSULAN)");
        assert_eq!(rows[1].sekolah, "SDN LAIN");
    }

    #[test]
    fn gauge_stat_num_parsing() {
        assert_eq!(parse_stat_num("24"), 24.0);
        assert_eq!(parse_stat_num("4.180"), 4180.0);
        assert_eq!(parse_stat_num("0"), 0.0);
        assert_eq!(parse_stat_num("-"), 0.0);
        assert_eq!(parse_stat_num(""), 0.0);
        assert_eq!(parse_stat_num(" 12 "), 12.0);
    }

    #[test]
    fn gauge_arc_commands_follows_ellipse() {
        // Ujung busur = titik pada elips (50+50cos, 40-28sin), sudut
        // theta = (1-rasio)*180 derajat — rumus SAMA dengan .slint
        // (gauge-theta/gauge-end-x/gauge-end-y di StatWidget).
        // Ujung-ke-ujung: x=0 (tepi kiri) .. x=100 (tepi kanan).
        assert_eq!(gauge_arc_commands(0.0), "M 0 40 A 50 28 0 0 1 0.00 40.00");
        assert_eq!(gauge_arc_commands(1.0), "M 0 40 A 50 28 0 0 1 100.00 40.00");
        assert_eq!(gauge_arc_commands(0.4), "M 0 40 A 50 28 0 0 1 34.55 13.37");
        assert_eq!(gauge_arc_commands(0.72), "M 0 40 A 50 28 0 0 1 81.87 18.43");
        // Clamp di luar 0..1.
        assert_eq!(gauge_arc_commands(-0.5), gauge_arc_commands(0.0));
        assert_eq!(gauge_arc_commands(1.5), gauge_arc_commands(1.0));
    }

    #[test]
    fn find_row_by_key_uses_key_not_position() {
        let rows = vec![
            vec!["6CCC001".to_string(), "A".into()],
            vec!["6CCC002".to_string(), "B".into()],
        ];
        assert_eq!(find_row_by_key(&rows, Some(0), "6CCC002"), Some(1));
        assert_eq!(find_row_by_key(&rows, Some(0), "6CCC999"), None);
        assert_eq!(find_row_by_key(&rows, Some(0), ""), None);
        assert_eq!(find_row_by_key(&rows, None, "6CCC001"), None);
    }

    fn live_sheet_adr() -> sheets_api::LiveSheet {
        // Header baris 3 (indeks 2), 2 kolom: NO FAKTUR + EDITOR.
        let values = vec![
            vec!["PT DELAPAN MATA AIR".into(), "".into()],
            vec!["".into(), "".into()],
            vec!["NO FAKTUR".into(), "EDITOR".into()],
            vec!["6CCC001".into(), "NISSA".into()],
            vec!["6CCC002".into(), "CAESAR".into()],
        ];
        sheets_api::parse_live_sheet(values, &std::collections::HashMap::new())
    }

    fn state_with_draft() -> spreadsheet_guard::SpreadsheetState {
        let loaded = vec![
            vec!["6CCC001".into(), "NISSA".into()],
            vec!["6CCC002".into(), "CAESAR".into()],
        ];
        let mut st = spreadsheet_guard::SpreadsheetState::new(
            "id".into(),
            "ALL DATA REGULER".into(),
            4,
            2,
            loaded,
            Some(0),
        );
        // Edit EDITOR baris 6CCC002 -> TESTER (draft berkunci).
        st.record_edit(1, 1, "CAESAR", "TESTER");
        st
    }

    #[test]
    fn compute_live_save_update_lands_on_key_after_insert_above() {
        let st = state_with_draft();
        let mut live = live_sheet_adr();
        // Sisip satu baris DI ATAS data (baris sheet 4) — seperti order
        // baru masuk sementara aplikasi tidak update.
        live.rows.insert(0, vec!["6CCC000".into(), "BARU".into()]);
        let merged = vec![
            vec!["6CCC001".into(), "NISSA".into()],
            vec!["6CCC002".into(), "TESTER".into()],
        ];
        let plan = compute_live_save(&st, &live, &merged, 1).expect("rencana harus jadi");
        // Baris 6CCC002 kini di baris sheet 6 (4 + 2), BUKAN baris 5.
        assert_eq!(
            plan.updates,
            vec![("ALL DATA REGULER!B6".to_string(), "TESTER".to_string())]
        );
        assert!(plan.appends.is_empty());
    }

    #[test]
    fn compute_live_save_blocks_new_row_without_faktur() {
        let st = state_with_draft();
        let live = live_sheet_adr();
        let merged = vec![
            vec!["6CCC001".into(), "NISSA".into()],
            vec!["6CCC002".into(), "TESTER".into()],
            vec!["".into(), "EDITOR BARU".into()], // baris baru tanpa NO FAKTUR
        ];
        let err = compute_live_save(&st, &live, &merged, 1).expect_err("harus diblokir");
        assert!(err.contains("NO FAKTUR"), "pesan: {}", err);
    }

    #[test]
    fn compute_live_save_appends_new_row_with_key() {
        let st = state_with_draft();
        let live = live_sheet_adr();
        let merged = vec![
            vec!["6CCC001".into(), "NISSA".into()],
            vec!["6CCC002".into(), "TESTER".into()],
            vec!["6CCC003".into(), "NISSA".into()], // baris baru berkunci
        ];
        let plan = compute_live_save(&st, &live, &merged, 1).expect("rencana harus jadi");
        assert_eq!(plan.appends.len(), 1);
        assert_eq!(plan.appends[0][0], "6CCC003");
    }

    #[test]
    fn compute_live_save_blocks_missing_key_row() {
        let st = state_with_draft();
        let mut live = live_sheet_adr();
        live.rows.retain(|r| r[0] != "6CCC002"); // baris dihapus dari luar
        let merged = vec![
            vec!["6CCC002".into(), "TESTER".into()],
        ];
        let err = compute_live_save(&st, &live, &merged, 1).expect_err("harus diblokir");
        assert!(err.contains("6CCC002"), "pesan: {}", err);
    }

    #[test]
    fn theme_popup_items_keep_preset_order_and_flags() {
        // PR #3: model popup tema = preset bawaan (urutan sama dengan
        // daftar lama) + Custom + tema user; Sakuga terkunci tanpa
        // lisensi; yang aktif terpilih; tema user deletable.
        let presets = theme::builtin_presets();
        assert_eq!(presets.len(), 10);
        let user = vec![theme::ThemePalette {
            id: "user-1".to_string(),
            name: "Tema Saya".to_string(),
            mode: "dark".to_string(),
            accent: "#112233".to_string(),
            bg: "#445566".to_string(),
            fg: "#778899".to_string(),
            editing: "#112233".to_string(),
            revision: "#445566".to_string(),
            late: "#778899".to_string(),
            points: "#AABBCC".to_string(),
            widget_style: "solid".to_string(),
        }];
        let custom_sw = (
            slint::Color::from_rgb_u8(1, 2, 3),
            slint::Color::from_rgb_u8(4, 5, 6),
            slint::Color::from_rgb_u8(7, 8, 9),
            slint::Color::from_rgb_u8(10, 11, 12),
        );
        let items =
            theme_popup_items_from(&presets, &user, "spider", false, custom_sw);
        // 10 preset + Custom + 1 tema user.
        assert_eq!(items.len(), 12);
        assert_eq!(items[0].id.as_str(), "bmachine-dark");
        assert_eq!(items[5].id.as_str(), "spider");
        assert!(items[5].selected);
        assert_eq!(items[5].sw1, slint::Color::from_rgb_u8(0xD9, 0x27, 0x2E));
        assert_eq!(items[5].sw2, slint::Color::from_rgb_u8(0x15, 0x57, 0xA5));
        // Sakuga terkunci tanpa lisensi, tidak terpilih.
        let sakuga = items.iter().find(|i| i.id.as_str() == "sakuga").unwrap();
        assert!(sakuga.locked);
        assert!(!sakuga.selected);
        assert!(!sakuga.deletable);
        // Custom: warna live + terpilih bila preset aktif "custom".
        assert_eq!(items[10].id.as_str(), "custom");
        assert_eq!(items[10].sw1, custom_sw.0);
        assert!(!items[10].selected);
        // Tema user: deletable + tidak terkunci.
        assert_eq!(items[11].id.as_str(), "user-1");
        assert!(items[11].deletable);
        assert!(!items[11].locked);
    }

    #[test]
    fn theme_popup_items_unlock_sakuga_with_license() {
        let presets = theme::builtin_presets();
        let items = theme_popup_items_from(
            &presets,
            &[],
            "sakuga",
            true,
            (
                slint::Color::from_rgb_u8(0, 0, 0),
                slint::Color::from_rgb_u8(0, 0, 0),
                slint::Color::from_rgb_u8(0, 0, 0),
                slint::Color::from_rgb_u8(0, 0, 0),
            ),
        );
        let sakuga = items.iter().find(|i| i.id.as_str() == "sakuga").unwrap();
        assert!(!sakuga.locked);
        assert!(sakuga.selected);
        // Tanpa tema user: 10 preset + Custom.
        assert_eq!(items.len(), 11);
    }

    #[test]
    fn theme_popup_hex_color_falls_back_to_black() {
        assert_eq!(hex_color("#FF0000"), slint::Color::from_rgb_u8(255, 0, 0));
        assert_eq!(hex_color("bukan-hex"), slint::Color::from_rgb_u8(0, 0, 0));
        assert_eq!(hex_color(""), slint::Color::from_rgb_u8(0, 0, 0));
    }
}
