use crate::db::DatabaseService;
use crate::{
    AppWindow, BatchWindow, CardListWindow, CommentWindow, Design, DocWindow,
    DynamicBarWindow, ExplorerSettingsWindow, FlyoutWindow, PopupListWindow,
    RadialMenuWindow, SpreadsheetWindow, TaskManagerWindow, ThemePopupWindow, ToolboxWindow,
};
use serde::{Deserialize, Serialize};
use slint::{Color, ComponentHandle, Global, SharedString, VecModel};

/// Satu tema = satu palet warna penuh (mode + aksen + background +
/// foreground + warna 4 widget + gaya latar widget). Inilah unit
/// customisasi ala Omarchy: "change the palette, not three apps" —
/// satu palet dibaca seluruh permukaan (dashboard, nav, Settings,
/// Trello, spreadsheet, dialog, radial, log panel) lewat token
/// global `Design`.
/// Key SQLite: preset bawaan di `Appearance.Palette` (kompatibel C#)
/// + `Settings.ThemePreset`; tema user di `Settings.Theme.UserThemes`
/// (JSON array); gaya latar widget di `Settings.WidgetStyle`.
#[derive(Clone, Debug, PartialEq, Serialize, Deserialize)]
pub struct ThemePalette {
    pub id: String,
    pub name: String,
    pub mode: String,
    pub accent: String,
    pub bg: String,
    pub fg: String,
    pub editing: String,
    pub revision: String,
    pub late: String,
    pub points: String,
    /// Gaya permukaan kartu widget ("solid" | "gradient" | "glass" |
    /// "outline" | "gauge"). `#[serde(default)]` supaya tema user lama (JSON
    /// tanpa field ini) tetap terbaca — default "solid".
    #[serde(default = "default_widget_style")]
    pub widget_style: String,
    /// Pola dekorasi latar widget ("doodle" | "dots" | "impulse" |
    /// "seigaiha" | "none"). `None` = preset ini tidak mengatur pola
    /// (pilihan user dipertahankan). `Some` = preset mengatur pola
    /// saat diaktifkan (Sakuga → "seigaiha", 2 Des 2026 — background
    /// widget Sakuga harus benar-benar jejepangan). `#[serde(default)]`
    /// supaya tema user lama (JSON tanpa field ini) tetap terbaca.
    #[serde(default)]
    pub widget_bg: Option<String>,
}

/// Gaya latar widget default (tema user lama tanpa field ini).
fn default_widget_style() -> String {
    "solid".to_string()
}

/// Validasi gaya latar widget — nilai tak dikenal → "solid".
pub fn valid_widget_style(raw: &str) -> String {
    match unquote(raw).as_str() {
        "gradient" => "gradient".to_string(),
        "glass" => "glass".to_string(),
        "outline" => "outline".to_string(),
        "gauge" => "gauge".to_string(),
        _ => "solid".to_string(),
    }
}

/// Validasi pola dekorasi latar widget — nilai tak dikenal → None
/// (preset tidak mengatur pola, pilihan user dipertahankan).
pub fn valid_widget_bg(raw: &str) -> Option<String> {
    match unquote(raw).as_str() {
        "doodle" | "dots" | "impulse" | "seigaiha" | "none" => {
            Some(unquote(raw))
        }
        _ => None,
    }
}

/// Validasi gaya window chrome — nilai tak dikenal → "custom".
/// "custom" = titlebar kustom 28px; "headless" = tanpa titlebar;
/// "native" = chrome bawaan OS; "wrapped" = titlebar kustom + konten
/// dalam panel rounded inset (lihat DESIGN_SYSTEM.md §23).
pub fn valid_chrome_style(raw: &str) -> String {
    match unquote(raw).to_lowercase().as_str() {
        "headless" => "headless".to_string(),
        "native" => "native".to_string(),
        "wrapped" => "wrapped".to_string(),
        _ => "custom".to_string(),
    }
}

/// Apakah id preset ini salah satu varian Sakuga (dark atau
/// light)? Satu sumber kebenaran untuk: nama dinamis Forja/Kaze,
/// burst, override gaya Sakuga, dan kunci lisensi. Tambah varian
/// Sakuga baru → tambah di sini, bukan di tiap `== "sakuga"`.
pub fn is_sakuga_preset(id: &str) -> bool {
    id == "sakuga" || id == "sakuga-light"
}

/// Token bahasa gaya Sakuga per varian (PR #13, 30 Nov 2026 —
/// galeri sakuga-vfx diadaptasi ke dua mode, arahan abeng 16:53).
/// (ink, shadow, purple, paper) sebagai RGB:
/// - "sakuga" (dark): outline TERANG #F5F5F0 di atas kartu hitam
///   (manga terbalik), shadow ungu #7C3AED, ungu #A78BFA,
///   permukaan #16161C.
/// - "sakuga-light": outline navy #1E1B4B, shadow lavender
///   #C7D2FE, ungu #8B5CF6, permukaan putih #FFFFFF.
/// - preset lain: nilai netral (= light) — komponen tidak
///   memakainya karena `Design.sk-active` false, tapi token tetap
///   terdefinisi supaya tidak pernah kosong.
pub fn sakuga_tokens(
    preset_id: &str,
) -> ((u8, u8, u8), (u8, u8, u8), (u8, u8, u8), (u8, u8, u8)) {
    match preset_id {
        "sakuga" => (
            (0xF5, 0xF5, 0xF0),
            (0x7C, 0x3A, 0xED),
            (0xA7, 0x8B, 0xFA),
            (0x16, 0x16, 0x1C),
        ),
        _ => (
            (0x1E, 0x1B, 0x4B),
            (0xC7, 0xD2, 0xFE),
            (0x8B, 0x5C, 0xF6),
            (0xFF, 0xFF, 0xFF),
        ),
    }
}

/// Validasi gaya tombol kontrol window — nilai tak dikenal → "icons".
/// "icons" = glyph ─ □ ×; "dots" = traffic-light pastel ala macOS
/// (tiga dot dalam pill putih, ref chrome-buttons-ref.jpg);
/// "sakuga" = gaya Sakuga (tombol kotak tajam, hover pink) — hanya
/// dipakai sebagai gaya EFEKTIF saat preset Sakuga aktif (lihat
/// `apply_appearance`); tidak ditawarkan di picker Settings.
pub fn valid_chrome_button_style(raw: &str) -> String {
    match unquote(raw).to_lowercase().as_str() {
        "dots" => "dots".to_string(),
        "sakuga" => "sakuga".to_string(),
        _ => "icons".to_string(),
    }
}

/// Validasi posisi tombol kontrol window — nilai tak dikenal → "right".
/// "left" = gaya macOS (kiri), "right" = gaya Windows (kanan).
pub fn valid_chrome_button_position(raw: &str) -> String {
    match unquote(raw).to_lowercase().as_str() {
        "left" => "left".to_string(),
        _ => "right".to_string(),
    }
}

/// Validasi gaya toggle on/off — nilai tak dikenal → "classic".
/// "classic" = track 44×24 isi aksen + thumb putih 18px (bawaan);
/// "pill" = pill hitam lebar 64×24, knob putih geser berisi teks ON/OFF
/// (ref toggle-ref.gif); "outline" = track transparan border 2px +
/// thumb lingkaran solid; "sakuga" = gaya Sakuga (track pink, thumb
/// kuning, sudut tajam) — hanya sebagai gaya EFEKTIF saat preset
/// Sakuga aktif (lihat `apply_appearance`); tidak ditawarkan di
/// picker Settings.
pub fn valid_toggle_style(raw: &str) -> String {
    match unquote(raw).to_lowercase().as_str() {
        "pill" => "pill".to_string(),
        "outline" => "outline".to_string(),
        "sakuga" => "sakuga".to_string(),
        _ => "classic".to_string(),
    }
}

/// Validasi gaya flyout profil — nilai tak dikenal → "standard".
/// "standard" = kartu 256px biasa (bawaan); "blob" = blob metaball +
/// avatar besar; "nav-expand" = pill nav melebar ke bawah;
/// "profile-fill" = header diisi warna aksen profil.
pub fn valid_flyout_style(raw: &str) -> String {
    match unquote(raw).to_lowercase().as_str() {
        "blob" => "blob".to_string(),
        "nav-expand" => "nav-expand".to_string(),
        "profile-fill" => "profile-fill".to_string(),
        _ => "standard".to_string(),
    }
}

/// Warna swatch UNTUK DITAMPILKAN di dot preview 12px (field Tema +
/// baris ThemeRow). Dot nyaris-putih (semua kanal >= 235, mis. bg
/// #FDFDFB Sakuga Light atau fg #FFFFFF BMachine Dark) di atas popup/
/// field putih hanya kelihatan sebagai cincin kosong 1px — bobot
/// visualnya jauh di bawah dot isi (terukur 30 Nov 2026: 52 px
/// non-putih vs 120 px dot isi). Diganti abu terang #D9D9DE supaya
/// tetap terbaca "terang" tapi berbobot sama. Warna ASLI tema tidak
/// disentuh — ini hanya untuk dot preview.
pub fn display_swatch(c: slint::Color) -> slint::Color {
    let (r, g, b) = (c.red(), c.green(), c.blue());
    if r >= 235 && g >= 235 && b >= 235 {
        slint::Color::from_rgb_u8(0xD9, 0xD9, 0xDE)
    } else {
        c
    }
}

/// Font yang BOLEH dipakai aplikasi — hanya yang di-bundle di
/// `assets/fonts/` (Inter, JetBrains Mono, Sakuga Manga; semua OFL).
/// Nama di luar bundle (mis. "Segoe UI" dari DB lama / DB C#) →
/// fallback "Inter" (trim + case-insensitive, kanonisasi nama).
/// Dipakai di semua jalur font masuk DB → UI supaya font sistem tidak
/// pernah bocor ke tampilan (teguran abeng 30 Nov 2026: font ke depan
/// hanya yang sudah di-bundle).
pub fn bundled_font_family(raw: &str) -> String {
    match raw.trim().to_lowercase().as_str() {
        "inter" => "Inter".to_string(),
        "jetbrains mono" | "jetbrainsmono" => "JetBrains Mono".to_string(),
        "sakuga manga" | "sakugamanga" => "Sakuga Manga".to_string(),
        _ => "Inter".to_string(),
    }
}

/// Daftar font yang bisa dipilih user (dropdown font Settings, 1 Des
/// 2026) — SATU sumber kebenaran: hanya font bundle di atas. C# tidak
/// punya pemilih font (Settings C# hanya memakai `FontPrimary`
/// tunggal), jadi daftar ini milik port saja.
pub fn available_fonts() -> [&'static str; 3] {
    ["Inter", "JetBrains Mono", "Sakuga Manga"]
}

impl ThemePalette {
    fn new(
        id: &str,
        name: &str,
        mode: &str,
        accent: &str,
        bg: &str,
        fg: &str,
        editing: &str,
        revision: &str,
        late: &str,
        points: &str,
    ) -> Self {
        Self {
            id: id.to_string(),
            name: name.to_string(),
            mode: mode.to_string(),
            accent: accent.to_string(),
            bg: bg.to_string(),
            fg: fg.to_string(),
            editing: editing.to_string(),
            revision: revision.to_string(),
            late: late.to_string(),
            points: points.to_string(),
            widget_style: default_widget_style(),
            widget_bg: None,
        }
    }

    /// Gaya latar widget preset ini (rantai setelah `new`).
    /// Nilai divalidasi — tak dikenal → "solid".
    fn with_widget_style(mut self, style: &str) -> Self {
        self.widget_style = valid_widget_style(style);
        self
    }

    /// Pola dekorasi latar widget preset ini (rantai setelah `new`).
    /// Nilai divalidasi — tak dikenal → None (tidak mengatur pola).
    fn with_widget_bg(mut self, bg: &str) -> Self {
        self.widget_bg = valid_widget_bg(bg);
        self
    }
}

/// 6 preset terkurasi (opinionated, bukan color-picker bebas).
/// 4 dari port (BMachine Dark/Light, Catppuccin Mocha, Emerald
/// Studio) + 2 tema spesial Sakuga (28–29 Nov 2026).
/// Dihapus 3 Des 2026 (abeng, batch feedback item 13): Spider Red,
/// Gwen Pink, Armor Red, Midnight Black (Midnight OLED di port),
/// Symbiote Black — tidak lagi terdaftar di picker; DB lama yang
/// masih menyimpan nama/id itu dipetakan ke BMachine Dark saat
/// dimuat (`legacy_preset_id` + fallback di `load_theme_from_db`).
/// Catppuccin Mocha memakai nilai palet Catppuccin (mauve/peach/red/
/// green) — hex palet publik, bukan aset berlisensi.
/// Gaya latar widget tiap preset (opinionated): BMachine Dark/Light
/// = "solid" (bawaan); Catppuccin Mocha + Sakuga =
/// "gradient" (tinta aksen memudar); Emerald Studio =
/// "glass" (permukaan terangkat). "outline" tidak dipakai preset
/// bawaan lagi — tetap tersedia untuk tema user / pilihan manual.
pub fn builtin_presets() -> Vec<ThemePalette> {
    vec![
        ThemePalette::new(
            "bmachine-dark",
            "BMachine Dark",
            "dark",
            "#3B82F6",
            "#121212",
            "#FFFFFF",
            "#3B82F6",
            "#F97316",
            "#EF4444",
            "#2DD4BF",
        ),
        ThemePalette::new(
            "bmachine-light",
            "BMachine Light",
            "light",
            "#3B82F6",
            "#F5F5F5",
            "#111111",
            "#3B82F6",
            "#F97316",
            "#EF4444",
            "#10B981",
        ),
        ThemePalette::new(
            "catppuccin-mocha",
            "Catppuccin Mocha",
            "dark",
            "#CBA6F7",
            "#1E1E2E",
            "#CDD6F4",
            "#CBA6F7",
            "#FAB387",
            "#F38BA8",
            "#A6E3A1",
        )
        .with_widget_style("gradient"),
        ThemePalette::new(
            "emerald-studio",
            "Emerald Studio",
            "dark",
            "#10B981",
            "#0F1715",
            "#ECFDF5",
            "#10B981",
            "#F59E0B",
            "#EF4444",
            "#34D399",
        )
        .with_widget_style("glass"),
        // Sakuga (28 Nov 2026, abeng "gas" 27 Nov 19:45): tema ala
        // animasi sakuga — tinta hitam, aksen ungu violet, kuning
        // impact, cyan kristal. Aksen UNGU dipakai sebagai aksen
        // SAJA (tombol, highlight, status aktif) — bukan warna
        // penuh/solid di permukaan besar (dynamic bar tetap warna
        // pill kustom, bukan ungu solid — 2 Des 2026, abeng: ungu
        // solid di dynamic bar aneh). Pink panas #FF2E63 diganti
        // ungu violet #8B5CF6 (2 Des 2026, abeng: pink terlalu
        // menor/norak; warna diserahkan ke Dex, yang penting tidak
        // norak + aesthetic). Gaya latar widget "gradient" (tinta
        // aksen memudar, terasa bergerak). Efeknya (burst asap/kristal
        // + onomatopoeia + spring) hidup di `SakugaBurst`
        // (ui/design.slint) dan hanya menyala saat preset ini aktif —
        // lihat DESIGN_SYSTEM.md §22.1.
        ThemePalette::new(
            "sakuga",
            "Sakuga",
            "dark",
            "#8B5CF6",
            "#0E0E13",
            "#F5F5F0",
            "#8B5CF6",
            "#FFC700",
            "#FF3B30",
            "#22D3EE",
        )
        .with_widget_style("gradient")
        .with_widget_bg("seigaiha"),
        // Sakuga Light (29 Nov 2026, abeng): estetika Sakuga yang
        // SAMA di atas latar terang — bukan sekadar invert. Latar
        // putih hangat (#FDFDFB, senada kertas #F5F5F0 varian dark),
        // teks tinta (#14141A), permukaan kartu putih. Aksen ungu
        // violet #8B5CF6 + kuning impact + cyan kristal (pink
        // #FF2E63 diganti ungu 2 Des 2026 — terlalu menor; ungu
        // sebagai aksen saja, bukan solid), jadi widget gradient +
        // burst + semua override gaya Sakuga (lihat
        // `apply_appearance`) berlaku sama di kedua varian.
        // Kategori: editing ungu, revision kuning, late merah,
        // points cyan — sama seperti dark, supaya kartu Trello +
        // widget tetap terbaca di permukaan terang.
        ThemePalette::new(
            "sakuga-light",
            "Sakuga Light",
            "light",
            "#8B5CF6",
            "#FDFDFB",
            "#14141A",
            "#8B5CF6",
            "#FFC700",
            "#FF3B30",
            "#22D3EE",
        )
        .with_widget_style("gradient")
        .with_widget_bg("seigaiha"),
    ]
}

pub fn palette_for(id: &str) -> Option<ThemePalette> {
    builtin_presets().into_iter().find(|p| p.id == id)
}

/// Nama preset lama (display name, tersimpan di DB lama sebagai
/// `Settings.ThemePreset`) → id baru. Id yang sudah benar dilewatkan.
/// Nama/id tema yang DIHAPUS 3 Des 2026 (Spider Red, Gwen Pink,
/// Armor Red, Midnight Black/Midnight OLED, Symbiote Black, Classic)
/// dipetakan ke tema default `bmachine-dark` — jangan sampai DB lama
/// meninggalkan app tanpa tema yang dikenal.
pub fn legacy_preset_id(raw: &str) -> String {
    match unquote(raw).as_str() {
        "BMachine Dark" | "bmachine-dark" => "bmachine-dark".to_string(),
        "BMachine Light" | "bmachine-light" => "bmachine-light".to_string(),
        "Catppuccin Mocha" | "catppuccin-mocha" => "catppuccin-mocha".to_string(),
        "Emerald Studio" | "emerald-studio" => "emerald-studio".to_string(),
        "Custom" | "custom" => "custom".to_string(),
        // Tema yang dihapus (3 Des 2026) → tema default.
        "Spider Red" | "spider" | "Gwen Pink" | "gwen" | "Armor Red" | "armor"
        | "Midnight OLED" | "midnight-oled" | "Midnight Black" | "Midnight"
        | "midnight" | "Symbiote Black" | "Symbiote" | "symbiote" | "Classic"
        | "classic" => "bmachine-dark".to_string(),
        other => other.to_string(),
    }
}

/// C# menyimpan sebagian nilai KeyValueStore sebagai JSON string
/// (mis. `"emerald-studio"`, `"#FF10B981"`, `"Comfortable"` — lengkap dengan
/// tanda kutip). Kupas tanda kutip + spasi sebelum dipakai.
pub fn unquote(raw: &str) -> String {
    let s = raw.trim();
    if s.len() >= 2 && s.starts_with('"') && s.ends_with('"') {
        s[1..s.len() - 1].to_string()
    } else {
        s.to_string()
    }
}

/// Normalisasi warna C#/user ke `#RRGGBB` (huruf besar): kupas kutip,
/// buang prefix alpha `#AARRGGBB` (C# `Settings.Color.*` menyimpan
/// `"#FFD9272E"`). `None` bila bukan hex 6 digit.
pub fn normalize_hex(raw: &str) -> Option<String> {
    let s = unquote(raw);
    let body = s.trim().trim_start_matches('#');
    let hex6 = match body.len() {
        6 => body.to_string(),
        8 => body[2..].to_string(),
        _ => return None,
    };
    if !hex6.chars().all(|c| c.is_ascii_hexdigit()) {
        return None;
    }
    Some(format!("#{}", hex6.to_uppercase()))
}

/// Slug untuk id tema user: huruf kecil, spasi → `-`, buang karakter
/// selain huruf/angka/`-`.
pub fn slugify(name: &str) -> String {
    name.trim()
        .to_lowercase()
        .chars()
        .map(|c| {
            if c.is_ascii_alphanumeric() {
                c
            } else if c.is_whitespace() || c == '-' || c == '_' {
                '-'
            } else {
                '\0'
            }
        })
        .filter(|c| *c != '\0')
        .collect::<String>()
        .split('-')
        .filter(|p| !p.is_empty())
        .collect::<Vec<_>>()
        .join("-")
}

pub fn parse_hex_rgb(hex: &str) -> Option<(u8, u8, u8)> {
    let s = hex.trim().trim_start_matches('#');
    if s.len() != 6 {
        return None;
    }
    let r = u8::from_str_radix(&s[0..2], 16).ok()?;
    let g = u8::from_str_radix(&s[2..4], 16).ok()?;
    let b = u8::from_str_radix(&s[4..6], 16).ok()?;
    Some((r, g, b))
}

#[inline]
fn rgb(r: u8, g: u8, b: u8) -> Color {
    Color::from_rgb_u8(r, g, b)
}

#[inline]
fn blend(a: (u8, u8, u8), b: (u8, u8, u8), t: f32) -> (u8, u8, u8) {
    let inv = 1.0 - t;
    (
        ((a.0 as f32 * inv) + (b.0 as f32 * t))
            .round()
            .clamp(0.0, 255.0) as u8,
        ((a.1 as f32 * inv) + (b.1 as f32 * t))
            .round()
            .clamp(0.0, 255.0) as u8,
        ((a.2 as f32 * inv) + (b.2 as f32 * t))
            .round()
            .clamp(0.0, 255.0) as u8,
    )
}

#[inline]
fn shift(c: (u8, u8, u8), delta: i16) -> (u8, u8, u8) {
    (
        (c.0 as i16 + delta).clamp(0, 255) as u8,
        (c.1 as i16 + delta).clamp(0, 255) as u8,
        (c.2 as i16 + delta).clamp(0, 255) as u8,
    )
}

#[inline]
fn is_light_rgb(c: (u8, u8, u8)) -> bool {
    let luma = 0.2126 * c.0 as f32 + 0.7152 * c.1 as f32 + 0.0722 * c.2 as f32;
    luma > 140.0
}

pub fn is_windows_light_mode() -> bool {
    #[cfg(target_os = "windows")]
    {
        // Item 14 (3 Des 2026): `reg.exe` tanpa CREATE_NO_WINDOW
        // bikin console kedip sebentar saat startup (apply_appearance
        // dipanggil sebelum splash bila mode warna = "system").
        let mut cmd = std::process::Command::new("reg");
        cmd.args([
            "query",
            r"HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
            "/v",
            "AppsUseLightTheme",
        ]);
        crate::platform::no_console_window(&mut cmd);
        if let Ok(out) = cmd.output() {
            let text = String::from_utf8_lossy(&out.stdout);
            if text.contains("0x1") {
                return true;
            }
        }
    }
    false
}

/// Warna EFEKTIF Dynamic Island dari hex kustom + token tema
/// (3 Des 2026, item 6): hex kustom terisi → warna user MENANG
/// atas tema di semua preset (termasuk Sakuga); hex kosong ("") →
/// ikuti tema (fallback = token tema yang sama dipakai komponen
/// lain: pill = permukaan kartu, glow = aksen).
pub fn effective_island_color(
    custom_hex: &str,
    user: (u8, u8, u8),
    theme_fallback: (u8, u8, u8),
) -> (u8, u8, u8) {
    if custom_hex.trim().is_empty() {
        theme_fallback
    } else {
        user
    }
}

/// Applies all Appearance settings on `AppWindow` directly to `Design` global tokens.
/// Returns `Ok(())` or `Err(msg)` if a typed hex string is invalid.
pub fn apply_appearance(ui: &AppWindow) -> Result<(), String> {
    let mode = ui.get_app_color_mode().to_string();
    let effective_light = match mode.as_str() {
        "light" => true,
        "system" => is_windows_light_mode(),
        _ => false,
    };

    let accent_hex = ui.get_app_accent_hex().to_string();
    let accent_rgb = match parse_hex_rgb(&accent_hex) {
        Some(c) => {
            let norm = format!("#{:02X}{:02X}{:02X}", c.0, c.1, c.2);
            ui.set_app_accent_color(rgb(c.0, c.1, c.2));
            ui.set_app_accent_hex(SharedString::from(&norm));
            ui.set_app_accent_hex_good(SharedString::from(&norm));
            c
        }
        None => {
            let good = ui.get_app_accent_hex_good().to_string();
            ui.set_app_accent_hex(SharedString::from(&good));
            return Err("Format hex Accent harus #RRGGBB (contoh: #3B82F6)".to_string());
        }
    };

    let bg_hex = ui.get_app_bg_hex().to_string();
    let bg_rgb = match parse_hex_rgb(&bg_hex) {
        Some(c) => {
            let norm = format!("#{:02X}{:02X}{:02X}", c.0, c.1, c.2);
            ui.set_app_bg_color(rgb(c.0, c.1, c.2));
            ui.set_app_bg_color_display(display_swatch(rgb(c.0, c.1, c.2)));
            ui.set_app_bg_hex(SharedString::from(&norm));
            ui.set_app_bg_hex_good(SharedString::from(&norm));
            c
        }
        None => {
            let good = ui.get_app_bg_hex_good().to_string();
            ui.set_app_bg_hex(SharedString::from(&good));
            return Err("Format hex Background harus #RRGGBB".to_string());
        }
    };

    let fg_hex = ui.get_app_fg_hex().to_string();
    let fg_rgb = match parse_hex_rgb(&fg_hex) {
        Some(c) => {
            let norm = format!("#{:02X}{:02X}{:02X}", c.0, c.1, c.2);
            ui.set_app_fg_color(rgb(c.0, c.1, c.2));
            ui.set_app_fg_color_display(display_swatch(rgb(c.0, c.1, c.2)));
            ui.set_app_fg_hex(SharedString::from(&norm));
            ui.set_app_fg_hex_good(SharedString::from(&norm));
            c
        }
        None => {
            let good = ui.get_app_fg_hex_good().to_string();
            ui.set_app_fg_hex(SharedString::from(&good));
            return Err("Format hex Foreground harus #RRGGBB".to_string());
        }
    };

    // Warna 4 widget (C# `Settings.Color.*`): pola yang sama seperti
    // accent/bg/fg — hex tidak valid → kembalikan ke nilai terakhir
    // yang baik, batalkan penerapan.
    let widget_rgb = [
        ("EDITING", ui.get_app_widget_editing_hex().to_string(), ui.get_app_widget_editing_hex_good().to_string()),
        ("REVISION", ui.get_app_widget_revision_hex().to_string(), ui.get_app_widget_revision_hex_good().to_string()),
        ("LATE", ui.get_app_widget_late_hex().to_string(), ui.get_app_widget_late_hex_good().to_string()),
        ("POINTS", ui.get_app_widget_points_hex().to_string(), ui.get_app_widget_points_hex_good().to_string()),
    ]
    .map(|(label, hex, good)| match parse_hex_rgb(&hex) {
        Some(c) => {
            let norm = format!("#{:02X}{:02X}{:02X}", c.0, c.1, c.2);
            Ok((label, norm, c))
        }
        None => Err((label, good)),
    });
    let mut widget_colors: [(u8, u8, u8); 4] = [(0, 0, 0); 4];
    for (i, item) in widget_rgb.into_iter().enumerate() {
        match item {
            Ok((label, norm, c)) => {
                widget_colors[i] = c;
                match label {
                    "EDITING" => ui.set_app_widget_editing_hex(SharedString::from(&norm)),
                    "REVISION" => ui.set_app_widget_revision_hex(SharedString::from(&norm)),
                    "LATE" => ui.set_app_widget_late_hex(SharedString::from(&norm)),
                    _ => ui.set_app_widget_points_hex(SharedString::from(&norm)),
                }
                match label {
                    "EDITING" => ui.set_app_widget_editing_hex_good(SharedString::from(&norm)),
                    "REVISION" => ui.set_app_widget_revision_hex_good(SharedString::from(&norm)),
                    "LATE" => ui.set_app_widget_late_hex_good(SharedString::from(&norm)),
                    _ => ui.set_app_widget_points_hex_good(SharedString::from(&norm)),
                }
            }
            Err((label, good)) => {
                match label {
                    "EDITING" => ui.set_app_widget_editing_hex(SharedString::from(&good)),
                    "REVISION" => ui.set_app_widget_revision_hex(SharedString::from(&good)),
                    "LATE" => ui.set_app_widget_late_hex(SharedString::from(&good)),
                    _ => ui.set_app_widget_points_hex(SharedString::from(&good)),
                }
                return Err(format!(
                    "Format hex warna widget {} harus #RRGGBB",
                    label
                ));
            }
        }
    }

    // If user chose light mode (or system light) while bg is still dark, derive light base;
    // otherwise honor exact custom bg/fg!
    let (eff_bg, eff_fg) = if effective_light && !is_light_rgb(bg_rgb) {
        ((245, 245, 247), (17, 17, 20))
    } else if !effective_light && is_light_rgb(bg_rgb) && mode == "system" {
        ((18, 18, 18), (255, 255, 255))
    } else {
        (bg_rgb, fg_rgb)
    };

    let light_surface = is_light_rgb(eff_bg);
    let d = Design::get(ui);

    // Nama fitur dinamis (29 Nov 2026, abeng): "Kaze" saat preset
    // tema Sakuga aktif (dark ATAU light), "Forja" bila bukan.
    // apply_appearance dipanggil di akhir apply_preset +
    // apply_user_theme + muat tema saat startup, jadi satu tempat
    // ini menutup semua jalur ganti tema — berlaku live tanpa
    // restart.
    let sakuga = is_sakuga_preset(ui.get_app_theme_preset().as_str());
    d.set_forja_name(SharedString::from(if sakuga {
        "Kaze"
    } else {
        "Forja"
    }));
    // Versi CAPSLOCK untuk label tombol/nav (aturan capslock 29 Nov
    // 2026) — Slint tidak punya pengubah huruf, jadi disimpan terpisah.
    d.set_forja_name_upper(SharedString::from(if sakuga {
        "KAZE"
    } else {
        "FORJA"
    }));

    // Gaya EFEKTIF (29 Nov 2026, Sakuga menyeluruh): selama preset
    // Sakuga aktif, gaya komponen di-override ke gaya Sakuga —
    // toggle "sakuga", nav "sakuga", chrome-button "sakuga",
    // flyout "profile-fill" (header isi aksen — varian yang sudah
    // ada, paling cocok dengan pink Sakuga), corner "sharp"
    // (sudut tajam ala poster anime), radial "sakuga". Warna pill
    // + glow island TIDAK lagi di-override di sini (3 Des 2026,
    // item 6 — lihat blok EFEKTIF di bawah). Nilai PILIHAN USER
    // disimpan di properti `*-user` dan TIDAK PERNAH ditulis di
    // sini — jadi saat ganti ke preset lain, gaya langsung kembali
    // ke setelan user (tidak nyangkut), di semua jalur (dropdown
    // preset, tema user, Custom) karena semua jalur berakhir di
    // apply_appearance. Picker Settings terikat ke properti
    // `*-user`, bukan ke properti efektif.
    ui.set_app_nav_style(if sakuga {
        SharedString::from("sakuga")
    } else {
        ui.get_app_nav_style_user()
    });
    ui.set_app_toggle_style(if sakuga {
        SharedString::from("sakuga")
    } else {
        ui.get_app_toggle_style_user()
    });
    ui.set_app_chrome_button_style(if sakuga {
        SharedString::from("sakuga")
    } else {
        ui.get_app_chrome_button_style_user()
    });
    ui.set_app_flyout_style(if sakuga {
        SharedString::from("profile-fill")
    } else {
        ui.get_app_flyout_style_user()
    });
    ui.set_app_corner_style(if sakuga {
        SharedString::from("sharp")
    } else {
        ui.get_app_corner_style_user()
    });
    ui.set_app_radial_style(if sakuga {
        SharedString::from("sakuga")
    } else {
        ui.get_app_radial_style_user()
    });
    // Warna EFEKTIF Dynamic Island (3 Des 2026, item 6 — abeng:
    // pill pink TIDAK mengikuti tema): warna kustom user MENANG
    // atas tema di SEMUA preset, termasuk Sakuga — dulu Sakuga
    // memaksa pill pink #FF2E63 + glow cyan #22D3EE di sini dan
    // menimpa pilihan user (itu pink di screenshot abeng; pink
    // panas itu sendiri sudah dicabut dari Sakuga 2 Des 2026
    // karena terlalu menor). Bila hex kustom DIKOSONGKAN
    // (Settings → Dynamic Island → "Ikuti tema", DB
    // Settings.Notch.PillColor / GlowColor = ""), pill mengikuti
    // tema — permukaan kartu (Design.card-bg, token yang sama
    // dipakai komponen lain; terang = putih, gelap = bg+8) —
    // dan glow mengikuti aksen tema (Design.accent).
    let theme_surface = if light_surface {
        (255, 255, 255)
    } else {
        shift(eff_bg, 8)
    };
    let pill_user = ui.get_app_notch_pill_color_user();
    let pill_eff = effective_island_color(
        &ui.get_app_notch_pill_hex().to_string(),
        (pill_user.red(), pill_user.green(), pill_user.blue()),
        theme_surface,
    );
    ui.set_app_notch_pill_color(rgb(pill_eff.0, pill_eff.1, pill_eff.2));
    let glow_user = ui.get_app_notch_glow_color_user();
    let glow_eff = effective_island_color(
        &ui.get_app_notch_glow_hex().to_string(),
        (glow_user.red(), glow_user.green(), glow_user.blue()),
        accent_rgb,
    );
    ui.set_app_notch_glow_color(rgb(glow_eff.0, glow_eff.1, glow_eff.2));

    // Token bahasa gaya Sakuga (PR #13): outline tebal + shadow
    // offset + ungu + permukaan per mode (lihat sakuga_tokens).
    // sk-reduce-motion dibaca dari properti AppWindow (DB
    // Settings.Sakuga.ReduceMotion) — berlaku live karena handler
    // toggle memanggil apply_appearance lagi.
    let (sk_ink, sk_shadow, sk_purple, sk_paper) =
        sakuga_tokens(ui.get_app_theme_preset().as_str());
    d.set_sk_active(sakuga);
    d.set_sk_ink(rgb(sk_ink.0, sk_ink.1, sk_ink.2));
    d.set_sk_shadow(rgb(sk_shadow.0, sk_shadow.1, sk_shadow.2));
    d.set_sk_purple(rgb(sk_purple.0, sk_purple.1, sk_purple.2));
    d.set_sk_paper(rgb(sk_paper.0, sk_paper.1, sk_paper.2));
    d.set_sk_reduce_motion(ui.get_app_sakuga_reduce_motion());

    d.set_app_bg(rgb(eff_bg.0, eff_bg.1, eff_bg.2));
    d.set_accent(rgb(accent_rgb.0, accent_rgb.1, accent_rgb.2));
    d.set_text_primary(rgb(eff_fg.0, eff_fg.1, eff_fg.2));

    if light_surface {
        let card = if eff_bg.0 >= 250 {
            (255, 255, 255)
        } else {
            (255, 255, 255)
        };
        let elev = (255, 255, 255);
        let sep = shift(eff_bg, -24);
        let hover = shift(eff_bg, -12);
        let input = (240, 242, 245);
        let subtle = blend(card, accent_rgb, 0.14);

        d.set_card_bg(rgb(card.0, card.1, card.2));
        d.set_surface_elevated(rgb(elev.0, elev.1, elev.2));
        d.set_separator(rgb(sep.0, sep.1, sep.2));
        d.set_bg_hover(rgb(hover.0, hover.1, hover.2));
        d.set_bg_input(rgb(input.0, input.1, input.2));
        d.set_border_default(rgb(sep.0, sep.1, sep.2));
        d.set_border_hover(rgb(190, 195, 205));
        d.set_border_focus(rgb(accent_rgb.0, accent_rgb.1, accent_rgb.2));
        d.set_ghost_hover(rgb(232, 234, 238));
        d.set_ghost_pressed(rgb(218, 221, 226));
        d.set_toggle_off_bg(rgb(203, 213, 225));
        d.set_accent_subtle(rgb(subtle.0, subtle.1, subtle.2));

        d.set_text_secondary(rgb(92, 98, 108));
        d.set_text_muted(rgb(130, 137, 148));

        d.set_nav_pill_bg(rgb(255, 255, 255));
        d.set_nav_pill_border(rgb(sep.0, sep.1, sep.2));
        d.set_nav_selected_bg(rgb(24, 24, 27));
        d.set_nav_selected_fg(rgb(255, 255, 255));
        d.set_nav_unselected_fg(rgb(100, 116, 139));

        d.set_btn_primary_bg(rgb(24, 24, 27));
        d.set_btn_primary_bg_hover(rgb(39, 39, 42));
        d.set_btn_primary_bg_pressed(rgb(63, 63, 70));
        d.set_btn_primary_fg(rgb(255, 255, 255));
        d.set_btn_secondary_bg(rgb(255, 255, 255));
        d.set_btn_secondary_bg_hover(rgb(244, 244, 245));
        d.set_btn_secondary_bg_pressed(rgb(228, 228, 231));
        d.set_btn_secondary_fg(rgb(24, 24, 27));
        d.set_btn_secondary_border(rgb(212, 212, 216));

        d.set_done_row_bg(rgb(220, 252, 231));
        d.set_done_row_border(rgb(34, 197, 94));
        d.set_done_text(rgb(21, 128, 61));
        d.set_done_text_alt(rgb(22, 101, 52));
        d.set_row_border_idle(rgb(203, 213, 225));
        d.set_row_text_dim(rgb(100, 116, 139));
        d.set_row_text_alt(rgb(71, 85, 105));
    } else {
        let card = shift(eff_bg, 8);
        let elev = shift(eff_bg, 14);
        let sep = shift(eff_bg, 20);
        let hover = shift(eff_bg, 16);
        let input = shift(eff_bg, -6);
        let subtle = blend(card, accent_rgb, 0.18);

        d.set_card_bg(rgb(card.0, card.1, card.2));
        d.set_surface_elevated(rgb(elev.0, elev.1, elev.2));
        d.set_separator(rgb(sep.0, sep.1, sep.2));
        d.set_bg_hover(rgb(hover.0, hover.1, hover.2));
        d.set_bg_input(rgb(input.0, input.1, input.2));
        d.set_border_default(rgb(sep.0, sep.1, sep.2));
        d.set_border_hover(rgb(63, 63, 70));
        d.set_border_focus(rgb(75, 75, 82));
        d.set_ghost_hover(rgb(40, 40, 45));
        d.set_ghost_pressed(rgb(49, 49, 54));
        d.set_toggle_off_bg(rgb(42, 42, 42));
        d.set_accent_subtle(rgb(subtle.0, subtle.1, subtle.2));

        d.set_text_secondary(rgb(153, 153, 153));
        d.set_text_muted(rgb(113, 113, 122));

        d.set_nav_pill_bg(rgb(card.0, card.1, card.2));
        d.set_nav_pill_border(rgb(sep.0, sep.1, sep.2));
        d.set_nav_selected_bg(rgb(244, 244, 245));
        d.set_nav_selected_fg(rgb(24, 24, 27));
        d.set_nav_unselected_fg(rgb(161, 161, 170));

        d.set_btn_primary_bg(rgb(237, 237, 237));
        d.set_btn_primary_bg_hover(rgb(255, 255, 255));
        d.set_btn_primary_bg_pressed(rgb(212, 212, 212));
        d.set_btn_primary_fg(rgb(17, 17, 17));
        d.set_btn_secondary_bg(rgb(28, 28, 31));
        d.set_btn_secondary_bg_hover(rgb(39, 39, 43));
        d.set_btn_secondary_bg_pressed(rgb(34, 34, 38));
        d.set_btn_secondary_fg(rgb(228, 228, 231));
        d.set_btn_secondary_border(rgb(63, 63, 70));

        d.set_done_row_bg(rgb(23, 63, 45));
        d.set_done_row_border(rgb(63, 175, 120));
        d.set_done_text(rgb(69, 201, 138));
        d.set_done_text_alt(rgb(157, 232, 193));
        d.set_row_border_idle(rgb(70, 80, 92));
        d.set_row_text_dim(rgb(123, 135, 148));
        d.set_row_text_alt(rgb(170, 180, 191));
    }

    // Sakuga menyeluruh (29 Nov 2026): token yang tidak bisa
    // diwakili varian style — tombol UTAMA dan nav terpilih jadi
    // pink. Deviasi SADAR dari bahasa desain BMachine: di tema
    // lain tombol utama itu netral terbalik (terang di dark, tinta
    // di light) dan nav terpilih netral — tapi Sakuga itu tema
    // spesial, jadi pink di sini adalah identitasnya, bukan
    // sekadar aksen. Override di sini (bukan di properti user),
    // jadi ganti preset lain langsung kembali normal.
    if sakuga {
        let hover = blend(accent_rgb, (0, 0, 0), 0.15);
        let pressed = blend(accent_rgb, (0, 0, 0), 0.30);
        d.set_btn_primary_bg(rgb(accent_rgb.0, accent_rgb.1, accent_rgb.2));
        d.set_btn_primary_bg_hover(rgb(hover.0, hover.1, hover.2));
        d.set_btn_primary_bg_pressed(rgb(pressed.0, pressed.1, pressed.2));
        d.set_btn_primary_fg(rgb(255, 255, 255));
        d.set_nav_selected_bg(rgb(accent_rgb.0, accent_rgb.1, accent_rgb.2));
        d.set_nav_selected_fg(rgb(255, 255, 255));
    }

    // Font family — HANYA yang di-bundle (Inter / JetBrains Mono /
    // Sakuga Manga); nama di luar bundle dari DB → "Inter".
    let font = ui.get_app_font_choice().to_string();
    d.set_font_family(SharedString::from(bundled_font_family(&font)));

    // Corner radius
    match ui.get_app_corner_style().as_str() {
        "sharp" => {
            d.set_radius_xs(2.0);
            d.set_radius_sm(3.0);
            d.set_radius_md(4.0);
            d.set_radius_lg(5.0);
            d.set_radius_xl(6.0);
        }
        "rounded" => {
            d.set_radius_xs(6.0);
            d.set_radius_sm(9.0);
            d.set_radius_md(12.0);
            d.set_radius_lg(16.0);
            d.set_radius_xl(20.0);
        }
        _ => {
            d.set_radius_xs(4.0);
            d.set_radius_sm(6.0);
            d.set_radius_md(8.0);
            d.set_radius_lg(10.0);
            d.set_radius_xl(12.0);
        }
    }

    // Nav pill style — "sakuga" = 6px (tajam ala poster, di
    // antara flat 4px dan rounded 10px; capsule 999px tetap
    // bawaan). Bersama nav terpilih pink di atas, nav Sakuga
    // langsung kelihatan beda.
    match ui.get_app_nav_style().as_str() {
        "rounded" => d.set_nav_pill_radius(10.0),
        "flat" => d.set_nav_pill_radius(4.0),
        "sakuga" => d.set_nav_pill_radius(6.0),
        _ => d.set_nav_pill_radius(999.0),
    }

    // Warna 4 widget — SATU palet dibaca semua permukaan: token
    // `cat-*` dipakai StatWidget dashboard, list Trello, spreadsheet,
    // explorer, modul, detail — jadi ganti preset mengubah warna
    // widget di mana-mana, bukan hanya aksen.
    d.set_cat_editing(rgb(widget_colors[0].0, widget_colors[0].1, widget_colors[0].2));
    d.set_cat_revision(rgb(widget_colors[1].0, widget_colors[1].1, widget_colors[1].2));
    d.set_cat_late(rgb(widget_colors[2].0, widget_colors[2].1, widget_colors[2].2));
    d.set_cat_points(rgb(widget_colors[3].0, widget_colors[3].1, widget_colors[3].2));

    // Kepadatan (C# `Settings.UiDensity` / UiDensityService: Compact /
    // Normal / Comfortable — ukuran tombol & ikon). Port menerapkannya
    // lewat token font + spacing (dipakai ~100 tempat di UI) dan
    // `density-scale`. Nilai Normal = token bawaan.
    let (cap, btn, body, h3, h2, h1, xs, sm, md, lg, xl, dscale) =
        match ui.get_app_ui_density().as_str() {
            "compact" => (10.0, 11.0, 12.0, 13.0, 17.0, 22.0, 3.0, 6.0, 10.0, 14.0, 18.0, 0.9),
            "comfortable" => (12.0, 13.5, 14.0, 15.0, 19.0, 26.0, 5.0, 10.0, 15.0, 20.0, 25.0, 1.15),
            _ => (11.0, 12.0, 13.0, 14.0, 18.0, 24.0, 4.0, 8.0, 12.0, 16.0, 20.0, 1.0),
        };
    d.set_font_caption(cap);
    d.set_font_button(btn);
    d.set_font_body(body);
    d.set_font_h3(h3);
    d.set_font_h2(h2);
    d.set_font_h1(h1);
    d.set_space_xs(xs);
    d.set_space_sm(sm);
    d.set_space_md(md);
    d.set_space_lg(lg);
    d.set_space_xl(xl);
    d.set_density_scale(dscale);

    Ok(())
}

/// Salin SEMUA token Design yang bisa berubah lewat Appearance dari
/// satu window ke window lain. Slint memberi tiap window OS instance
/// Design SENDIRI (terbukti 27 Nov 2026: SpreadsheetWindow tetap
/// warna BMachine Dark setelah ganti tema Emerald — dan bar yang sama).
/// Dulu tiap `sync_design_to_*` menyalin SUBSET token yang dibaca
/// window itu — subset itu ketinggalan tiap ada token baru, dan
/// window Spreadsheet/Toolbox/CardList/Comment/Batch/Doc TIDAK
/// disalin sama sekali (celah tema #13: dibuka saat mode Terang,
/// window tetap gelap). Sekarang satu fungsi menyalin semua token
/// yang diturunkan `apply_appearance()` (warna, radius, spacing,
/// font, density, nav) + paket ikon — jadi window apa pun yang
/// dibuka/diubah temanya langsung sama dengan window utama.
/// TIDAK disalin: `anim-*` + `window-min-width` (statis, tidak
/// pernah diubah `apply_appearance`, default-nya sama di semua
/// window).
pub fn sync_design_tokens(src: &Design, dst: &Design) {
    // Warna dasar + permukaan.
    dst.set_app_bg(src.get_app_bg());
    dst.set_card_bg(src.get_card_bg());
    dst.set_surface_elevated(src.get_surface_elevated());
    dst.set_separator(src.get_separator());
    dst.set_text_primary(src.get_text_primary());
    dst.set_text_secondary(src.get_text_secondary());
    dst.set_text_muted(src.get_text_muted());
    dst.set_accent(src.get_accent());
    dst.set_accent_subtle(src.get_accent_subtle());
    dst.set_bg_hover(src.get_bg_hover());
    dst.set_bg_input(src.get_bg_input());
    dst.set_border_default(src.get_border_default());
    dst.set_border_hover(src.get_border_hover());
    dst.set_border_focus(src.get_border_focus());
    dst.set_ghost_hover(src.get_ghost_hover());
    dst.set_ghost_pressed(src.get_ghost_pressed());
    dst.set_toggle_off_bg(src.get_toggle_off_bg());
    // Status + kategori kartu.
    dst.set_status_danger(src.get_status_danger());
    dst.set_status_success(src.get_status_success());
    dst.set_status_warning(src.get_status_warning());
    dst.set_cat_editing(src.get_cat_editing());
    dst.set_cat_revision(src.get_cat_revision());
    dst.set_cat_late(src.get_cat_late());
    dst.set_cat_points(src.get_cat_points());
    // Baris tugas selesai.
    dst.set_done_row_bg(src.get_done_row_bg());
    dst.set_done_row_border(src.get_done_row_border());
    dst.set_done_text(src.get_done_text());
    dst.set_done_text_alt(src.get_done_text_alt());
    dst.set_row_border_idle(src.get_row_border_idle());
    dst.set_row_text_dim(src.get_row_text_dim());
    dst.set_row_text_alt(src.get_row_text_alt());
    // Overlay + medali.
    dst.set_overlay_dim(src.get_overlay_dim());
    dst.set_overlay_solid(src.get_overlay_solid());
    dst.set_medal_bronze(src.get_medal_bronze());
    // Nav pill.
    dst.set_nav_pill_bg(src.get_nav_pill_bg());
    dst.set_nav_pill_border(src.get_nav_pill_border());
    dst.set_nav_pill_radius(src.get_nav_pill_radius());
    dst.set_nav_gap(src.get_nav_gap());
    dst.set_nav_selected_bg(src.get_nav_selected_bg());
    dst.set_nav_selected_fg(src.get_nav_selected_fg());
    dst.set_nav_unselected_fg(src.get_nav_unselected_fg());
    // Tombol.
    dst.set_btn_primary_bg(src.get_btn_primary_bg());
    dst.set_btn_primary_bg_hover(src.get_btn_primary_bg_hover());
    dst.set_btn_primary_bg_pressed(src.get_btn_primary_bg_pressed());
    dst.set_btn_primary_fg(src.get_btn_primary_fg());
    dst.set_btn_secondary_bg(src.get_btn_secondary_bg());
    dst.set_btn_secondary_bg_hover(src.get_btn_secondary_bg_hover());
    dst.set_btn_secondary_bg_pressed(src.get_btn_secondary_bg_pressed());
    dst.set_btn_secondary_fg(src.get_btn_secondary_fg());
    dst.set_btn_secondary_border(src.get_btn_secondary_border());
    dst.set_btn_danger_bg(src.get_btn_danger_bg());
    dst.set_btn_danger_bg_hover(src.get_btn_danger_bg_hover());
    dst.set_btn_danger_fg(src.get_btn_danger_fg());
    dst.set_btn_danger_border(src.get_btn_danger_border());
    // Radius + spacing + font + density.
    dst.set_radius_xxs(src.get_radius_xxs());
    dst.set_radius_xs(src.get_radius_xs());
    dst.set_radius_sm(src.get_radius_sm());
    dst.set_radius_md(src.get_radius_md());
    dst.set_radius_lg(src.get_radius_lg());
    dst.set_radius_xl(src.get_radius_xl());
    dst.set_radius_pill(src.get_radius_pill());
    dst.set_space_xs(src.get_space_xs());
    dst.set_space_sm(src.get_space_sm());
    dst.set_space_md(src.get_space_md());
    dst.set_space_lg(src.get_space_lg());
    dst.set_space_xl(src.get_space_xl());
    dst.set_font_family(src.get_font_family());
    dst.set_density_scale(src.get_density_scale());
    dst.set_font_caption(src.get_font_caption());
    dst.set_font_button(src.get_font_button());
    dst.set_font_body(src.get_font_body());
    dst.set_font_h3(src.get_font_h3());
    dst.set_font_h2(src.get_font_h2());
    dst.set_font_h1(src.get_font_h1());
    // Nama fitur dinamis Forja/Kaze (29 Nov 2026) — ikut disalin ke
    // window sekunder supaya judul/header di sana juga berubah live.
    dst.set_forja_name(src.get_forja_name());
    dst.set_forja_name_upper(src.get_forja_name_upper());
    // Token Sakuga (PR #13) — ikut disalin ke window sekunder
    // supaya Btn/Toggle/Toast di sana juga berbahasa Sakuga.
    dst.set_sk_active(src.get_sk_active());
    dst.set_sk_ink(src.get_sk_ink());
    dst.set_sk_shadow(src.get_sk_shadow());
    dst.set_sk_purple(src.get_sk_purple());
    dst.set_sk_paper(src.get_sk_paper());
    dst.set_sk_reduce_motion(src.get_sk_reduce_motion());
    // Paket ikon (model icon-paths ikut dibagikan).
    sync_icons(src, dst);
}

/// Salin token Design yang dipakai Dynamic Bar dari window utama ke
/// window bar (lihat `sync_design_tokens` — dulu subset, sekarang
/// semua token, supaya pill + panel island mengikuti tema apa pun).
/// Dipanggil saat bar dibuka + setiap kali tema berubah.
pub fn sync_design_to_bar(ui: &AppWindow, bar: &DynamicBarWindow) {
    sync_design_tokens(&Design::get(ui), &Design::get(bar));
}

/// Sama seperti `sync_design_to_bar`, untuk window radial (OS window
/// 320×320). Dipanggil saat radial dibuka + tiap handler tema.
pub fn sync_design_to_radial(ui: &AppWindow, radial: &RadialMenuWindow) {
    sync_design_tokens(&Design::get(ui), &Design::get(radial));
}

/// Sama seperti `sync_design_to_bar`, untuk TaskManagerWindow (OS window
/// 340×600, tahap 5). Dipanggil saat panel dibuka + tiap handler tema.
pub fn sync_design_to_task(ui: &AppWindow, task: &TaskManagerWindow) {
    sync_design_tokens(&Design::get(ui), &Design::get(task));
}

/// Sama seperti `sync_design_to_bar`, untuk SpreadsheetWindow
/// (1000×600). Dipanggil saat window dibuat/dibuka-ulang (via
/// `push_chrome_to_sheet` di main.rs) + tiap handler tema — menutup
/// celah tema #13 (window sekunder tidak ikut ganti tema).
pub fn sync_design_to_sheet(ui: &AppWindow, w: &SpreadsheetWindow) {
    sync_design_tokens(&Design::get(ui), &Design::get(w));
}

/// Sama seperti `sync_design_to_sheet`, untuk ToolboxWindow.
pub fn sync_design_to_toolbox(ui: &AppWindow, w: &ToolboxWindow) {
    sync_design_tokens(&Design::get(ui), &Design::get(w));
}

/// Sama seperti `sync_design_to_sheet`, untuk CardListWindow.
pub fn sync_design_to_cardlist(ui: &AppWindow, w: &CardListWindow) {
    sync_design_tokens(&Design::get(ui), &Design::get(w));
}

/// Sama seperti `sync_design_to_sheet`, untuk CommentWindow.
pub fn sync_design_to_comment(ui: &AppWindow, w: &CommentWindow) {
    sync_design_tokens(&Design::get(ui), &Design::get(w));
}

/// Sama seperti `sync_design_to_sheet`, untuk BatchWindow (tear-off).
pub fn sync_design_to_batch(ui: &AppWindow, w: &BatchWindow) {
    sync_design_tokens(&Design::get(ui), &Design::get(w));
}

/// Sama seperti `sync_design_to_sheet`, untuk PopupListWindow (PR #2).
pub fn sync_design_to_popup_list(ui: &AppWindow, w: &PopupListWindow) {
    sync_design_tokens(&Design::get(ui), &Design::get(w));
}

/// Sama seperti `sync_design_to_sheet`, untuk FlyoutWindow (PR #2).
pub fn sync_design_to_flyout(ui: &AppWindow, w: &FlyoutWindow) {
    sync_design_tokens(&Design::get(ui), &Design::get(w));
}

/// Sama seperti `sync_design_to_popup_list`, untuk ThemePopupWindow
/// (PR #3) — dipanggil saat popup dibuka (tema tidak bisa berubah
/// selagi popup tema tampil: satu-satunya jalan ganti tema adalah
/// memilih dari popup itu sendiri, yang langsung menutupnya).
pub fn sync_design_to_theme_popup(ui: &AppWindow, w: &ThemePopupWindow) {
    sync_design_tokens(&Design::get(ui), &Design::get(w));
}

/// Sama seperti `sync_design_to_sheet`, untuk DocWindow (tear-off).
pub fn sync_design_to_doc(ui: &AppWindow, w: &DocWindow) {
    sync_design_tokens(&Design::get(ui), &Design::get(w));
}

/// Salin seluruh token tema ke ExplorerSettingsWindow (OS popup
/// Pengaturan Explorer). Tanpa sync ini window itu selalu tampil pakai
/// preset DEFAULT — keluhan abeng 4 Des 2026: "tampilan tema dari new
/// window setting explorer masih sama saja, kan pakai tema yang
/// menyeluruh ke semua tampilan". Pola sama seperti `sync_design_to_doc`.
pub fn sync_design_to_explorer_settings(ui: &AppWindow, w: &ExplorerSettingsWindow) {
    sync_design_tokens(&Design::get(ui), &Design::get(w));
}

/// Salin properti paket ikon dari satu Design ke Design lain
/// (ModelRc icon-paths ikut dibagikan — satu model untuk semua
/// window, jadi ganti paket di window utama langsung terlihat di
/// window lain begitu push_icons dipanggil ulang).
pub fn sync_icons(src: &Design, dst: &Design) {
    dst.set_icon_pack(src.get_icon_pack());
    dst.set_icon_paths(src.get_icon_paths());
    dst.set_icon_fill(src.get_icon_fill());
}

/// Isi Design window utama dengan path ikon paket aktif: icon-pack
/// + icon-paths (urutan = icons::ALL_ICON_NAMES) + icon-fill.
/// Dipanggil saat startup (setelah DB dibaca) + tiap ganti paket di
/// Settings. Window lain ikut via sync_design_to_* / push_chrome_*.
pub fn push_icons(design: &Design, pack: &str) {
    let pack = crate::icons::valid_icon_pack(pack);
    let paths: Vec<SharedString> = crate::icons::ALL_ICON_NAMES
        .iter()
        .map(|n| SharedString::from(crate::icons::path_for(&pack, n)))
        .collect();
    design.set_icon_pack(SharedString::from(pack.as_str()));
    design.set_icon_paths(slint::ModelRc::new(VecModel::from(paths)));
    design.set_icon_fill(crate::icons::is_fill_pack(&pack));
}


/// palet (mode + aksen + bg + fg + 4 warna widget), lalu turunkan
/// token Design. Penyimpanan ke DB dilakukan pemanggil (seperti
/// `on_apply_appearance`). `Err` bila id tidak dikenal.
pub fn apply_preset(ui: &AppWindow, id: &str) -> Result<(), String> {
    let p = palette_for(id)
        .ok_or_else(|| format!("Tema tidak dikenal: {}", id))?;
    ui.set_app_color_mode(SharedString::from(p.mode.clone()));
    ui.set_app_theme_preset(SharedString::from(p.id.clone()));
    ui.set_widget_style(SharedString::from(p.widget_style.clone()));
    // Pola latar widget dari preset (2 Des 2026): hanya bila preset
    // mendefinisikannya (Sakuga → "seigaiha"); preset lain (None)
    // tidak mengubah pilihan pola user.
    if let Some(bg) = &p.widget_bg {
        ui.set_widget_bg(SharedString::from(bg.clone()));
    }
    set_hex_pair(ui, "accent", &p.accent);
    set_hex_pair(ui, "bg", &p.bg);
    set_hex_pair(ui, "fg", &p.fg);
    set_hex_pair(ui, "editing", &p.editing);
    set_hex_pair(ui, "revision", &p.revision);
    set_hex_pair(ui, "late", &p.late);
    set_hex_pair(ui, "points", &p.points);
    apply_appearance(ui)
}

fn set_hex_pair(ui: &AppWindow, which: &str, hex: &str) {
    let norm = normalize_hex(hex).unwrap_or_else(|| hex.to_string());
    match which {
        "accent" => {
            ui.set_app_accent_hex(SharedString::from(&norm));
            ui.set_app_accent_hex_good(SharedString::from(&norm));
        }
        "bg" => {
            ui.set_app_bg_hex(SharedString::from(&norm));
            ui.set_app_bg_hex_good(SharedString::from(&norm));
        }
        "fg" => {
            ui.set_app_fg_hex(SharedString::from(&norm));
            ui.set_app_fg_hex_good(SharedString::from(&norm));
        }
        "editing" => {
            ui.set_app_widget_editing_hex(SharedString::from(&norm));
            ui.set_app_widget_editing_hex_good(SharedString::from(&norm));
        }
        "revision" => {
            ui.set_app_widget_revision_hex(SharedString::from(&norm));
            ui.set_app_widget_revision_hex_good(SharedString::from(&norm));
        }
        "late" => {
            ui.set_app_widget_late_hex(SharedString::from(&norm));
            ui.set_app_widget_late_hex_good(SharedString::from(&norm));
        }
        _ => {
            ui.set_app_widget_points_hex(SharedString::from(&norm));
            ui.set_app_widget_points_hex_good(SharedString::from(&norm));
        }
    }
}

/// Terapkan satu tema user (hasil `load_user_themes`): sama seperti
/// preset, tapi id `user:<slug>` dan nama tampilannya nama user.
pub fn apply_user_theme(ui: &AppWindow, theme: &ThemePalette) -> Result<(), String> {
    ui.set_app_color_mode(SharedString::from(theme.mode.clone()));
    ui.set_app_theme_preset(SharedString::from(theme.id.clone()));
    ui.set_widget_style(SharedString::from(
        valid_widget_style(&theme.widget_style),
    ));
    set_hex_pair(ui, "accent", &theme.accent);
    set_hex_pair(ui, "bg", &theme.bg);
    set_hex_pair(ui, "fg", &theme.fg);
    set_hex_pair(ui, "editing", &theme.editing);
    set_hex_pair(ui, "revision", &theme.revision);
    set_hex_pair(ui, "late", &theme.late);
    set_hex_pair(ui, "points", &theme.points);
    apply_appearance(ui)
}

pub const USER_THEMES_KEY: &str = "Settings.Theme.UserThemes";

/// Picu burst Sakuga (asap/kristal + onomatopoeia, komponen
/// `SakugaBurst` di ui/design.slint) — HANYA saat preset Sakuga
/// aktif; tema lain tetap tenang (tanpa efek). `x`/`y` relatif 0..1
/// dari ukuran window. Bila burst sedang jalan, matikan dulu lalu
/// nyalakan lagi 120ms kemudian supaya animasi spring mulai dari
/// awal (bukan menumpuk di tengah jalan).
pub fn trigger_sakuga_burst(ui: &AppWindow, text: &str, x: f32, y: f32) {
    // Kurangi gerakan Sakuga (PR #13): burst dimatikan.
    if ui.get_app_sakuga_reduce_motion() {
        return;
    }
    if !is_sakuga_preset(ui.get_app_theme_preset().as_str()) {
        return;
    }
    if ui.get_sakuga_burst_active() {
        ui.set_sakuga_burst_active(false);
        let weak = ui.as_weak();
        let text = text.to_string();
        slint::Timer::single_shot(std::time::Duration::from_millis(120), move || {
            if let Some(ui) = weak.upgrade() {
                ui.set_sakuga_burst_text(SharedString::from(text));
                ui.set_sakuga_burst_x(x);
                ui.set_sakuga_burst_y(y);
                ui.set_sakuga_burst_active(true);
            }
        });
        return;
    }
    ui.set_sakuga_burst_text(SharedString::from(text));
    ui.set_sakuga_burst_x(x);
    ui.set_sakuga_burst_y(y);
    ui.set_sakuga_burst_active(true);
}

/// Muat tema user dari SQLite (satu key JSON array). Rusak / kosong →
/// daftar kosong (jangan crash startup).
pub fn load_user_themes(db: &DatabaseService) -> Vec<ThemePalette> {
    let Some(raw) = db.get(USER_THEMES_KEY) else {
        return Vec::new();
    };
    serde_json::from_str::<Vec<ThemePalette>>(&raw).unwrap_or_default()
}

pub fn save_user_themes(db: &mut DatabaseService, themes: &[ThemePalette]) {
    let json = serde_json::to_string(themes).unwrap_or_else(|_| "[]".to_string());
    let _ = db.set(USER_THEMES_KEY, &json, "Json");
}

/// Dorong daftar tema user ke array paralel Slint (picker `for`).
/// Warna tidak valid → pakai aksen tema itu sebagai ganti.
pub fn refresh_user_themes(ui: &AppWindow, themes: &[ThemePalette]) {
    let ids: Vec<SharedString> = themes.iter().map(|t| SharedString::from(t.id.clone())).collect();
    let names: Vec<SharedString> =
        themes.iter().map(|t| SharedString::from(t.name.clone())).collect();
    let color_of = |hex: &str, fallback: (u8, u8, u8)| -> Color {
        parse_hex_rgb(hex)
            .map(|(r, g, b)| Color::from_rgb_u8(r, g, b))
            .unwrap_or_else(|| Color::from_rgb_u8(fallback.0, fallback.1, fallback.2))
    };
    let accents: Vec<Color> = themes
        .iter()
        .map(|t| color_of(&t.accent, (59, 130, 246)))
        .collect();
    let revisions: Vec<Color> = themes
        .iter()
        .map(|t| color_of(&t.revision, (249, 115, 22)))
        .collect();
    let bgs: Vec<Color> =
        themes.iter().map(|t| color_of(&t.bg, (18, 18, 18))).collect();
    let fgs: Vec<Color> =
        themes.iter().map(|t| color_of(&t.fg, (255, 255, 255))).collect();
    ui.set_user_theme_ids(std::rc::Rc::new(VecModel::from(ids)).into());
    ui.set_user_theme_names(std::rc::Rc::new(VecModel::from(names)).into());
    ui.set_user_theme_accents(std::rc::Rc::new(VecModel::from(accents)).into());
    ui.set_user_theme_revisions(std::rc::Rc::new(VecModel::from(revisions)).into());
    ui.set_user_theme_bgs(std::rc::Rc::new(VecModel::from(bgs)).into());
    ui.set_user_theme_fgs(std::rc::Rc::new(VecModel::from(fgs)).into());
}

/// Snapshot tampilan saat ini sebagai tema user baru (nama dari user).
/// Nama kosong → Err. Nama sama (slug sama) → timpa tema lama.
pub fn snapshot_current_as_user_theme(ui: &AppWindow, name: &str) -> Result<ThemePalette, String> {
    let name = name.trim();
    if name.is_empty() {
        return Err("Nama tema tidak boleh kosong".to_string());
    }
    let slug = slugify(name);
    if slug.is_empty() {
        return Err("Nama tema harus mengandung huruf atau angka".to_string());
    }
    Ok(ThemePalette {
        id: format!("user:{}", slug),
        name: name.to_string(),
        mode: ui.get_app_color_mode().to_string(),
        accent: ui.get_app_accent_hex_good().to_string(),
        bg: ui.get_app_bg_hex_good().to_string(),
        fg: ui.get_app_fg_hex_good().to_string(),
        editing: ui.get_app_widget_editing_hex_good().to_string(),
        revision: ui.get_app_widget_revision_hex_good().to_string(),
        late: ui.get_app_widget_late_hex_good().to_string(),
        points: ui.get_app_widget_points_hex_good().to_string(),
        widget_style: valid_widget_style(&ui.get_widget_style().to_string()),
        widget_bg: valid_widget_bg(&ui.get_widget_bg().to_string()),
    })
}

pub fn load_theme_from_db(ui: &AppWindow, db: &DatabaseService) {
    if let Some(v) = db.get("Settings.Theme") {
        ui.set_app_color_mode(SharedString::from(unquote(&v)));
    }
    // Preset: kunci C# `Appearance.Palette` didahulukan (DB asli abeng
    // menyimpan id preset di sana), fallback kunci port lama.
    // Nilai C# dikutip JSON — kupas dulu, lalu petakan nama lama.
    // Id yang tidak dikenal (mis. tema yang dihapus 3 Des 2026, atau
    // ejaan lain yang lolos `legacy_preset_id`) → tema default
    // `bmachine-dark`, JANGAN biarkan app jalan tanpa palet yang
    // dikenal. `custom` + tema user (`user:<slug>`) dibiarkan apa
    // adanya — paletnya dibaca dari prop hex / DB tema user.
    let preset_raw = db
        .get("Appearance.Palette")
        .or_else(|| db.get("Settings.ThemePreset"));
    // Terapkan warna preset ke prop — tanpa ini apply_appearance di
    // akhir memakai hex default biru meski preset sudah dimuat
    // (dulu: aksen tetap #3B82F6 padahal DB berisi preset merah).
    // Override eksplisit di bawah (Settings.Accent,
    // Appearance.Background.*, Settings.Color.*) tetap menang karena
    // ditulis setelah preset.
    if let Some(v) = preset_raw.as_ref() {
        let mut id = legacy_preset_id(v);
        if id != "custom" && !id.starts_with("user:") && palette_for(&id).is_none() {
            id = "bmachine-dark".to_string();
        }
        ui.set_app_theme_preset(SharedString::from(id.clone()));
        if let Some(p) = palette_for(&id) {
            set_hex_pair(ui, "accent", &p.accent);
            set_hex_pair(ui, "bg", &p.bg);
            set_hex_pair(ui, "fg", &p.fg);
            set_hex_pair(ui, "editing", &p.editing);
            set_hex_pair(ui, "revision", &p.revision);
            set_hex_pair(ui, "late", &p.late);
            set_hex_pair(ui, "points", &p.points);
            ui.set_widget_style(SharedString::from(p.widget_style.clone()));
        }
    }
    if let Some(v) = db.get("Settings.Accent") {
        if let Some(norm) = normalize_hex(&v) {
            ui.set_app_accent_hex(SharedString::from(&norm));
            ui.set_app_accent_hex_good(SharedString::from(&norm));
        }
    }
    let bg_key = if ui.get_app_color_mode().as_str() == "light" {
        "Appearance.Background.Light"
    } else {
        "Appearance.Background.Dark"
    };
    if let Some(v) = db.get(bg_key) {
        if let Some(norm) = normalize_hex(&v) {
            ui.set_app_bg_hex(SharedString::from(&norm));
            ui.set_app_bg_hex_good(SharedString::from(&norm));
        }
    }
    if let Some(v) = db.get("Settings.Foreground") {
        if let Some(norm) = normalize_hex(&v) {
            ui.set_app_fg_hex(SharedString::from(&norm));
            ui.set_app_fg_hex_good(SharedString::from(&norm));
        }
    }
    // Warna widget (C# `Settings.Color.*`, nilai dikutip + prefix
    // alpha `#FF...` — normalisasi di sini).
    for (key, which) in [
        ("Settings.Color.Editing", "editing"),
        ("Settings.Color.Revision", "revision"),
        ("Settings.Color.Late", "late"),
        ("Settings.Color.Points", "points"),
    ] {
        if let Some(v) = db.get(key) {
            if let Some(norm) = normalize_hex(&v) {
                match which {
                    "editing" => {
                        ui.set_app_widget_editing_hex(SharedString::from(&norm));
                        ui.set_app_widget_editing_hex_good(SharedString::from(&norm));
                    }
                    "revision" => {
                        ui.set_app_widget_revision_hex(SharedString::from(&norm));
                        ui.set_app_widget_revision_hex_good(SharedString::from(&norm));
                    }
                    "late" => {
                        ui.set_app_widget_late_hex(SharedString::from(&norm));
                        ui.set_app_widget_late_hex_good(SharedString::from(&norm));
                    }
                    _ => {
                        ui.set_app_widget_points_hex(SharedString::from(&norm));
                        ui.set_app_widget_points_hex_good(SharedString::from(&norm));
                    }
                }
            }
        }
    }
    if let Some(v) = db.get("Settings.Font") {
        // Sanitasi: hanya font bundle yang lolos ke UI.
        ui.set_app_font_choice(SharedString::from(bundled_font_family(&unquote(&v))));
    }
    if let Some(v) = db.get("Settings.WidgetBg") {
        ui.set_widget_bg(SharedString::from(unquote(&v)));
    }
    // Gaya latar widget (port; C# tidak punya padanan) — nilai tak
    // dikenal → "solid".
    if let Some(v) = db.get("Settings.WidgetStyle") {
        ui.set_widget_style(SharedString::from(valid_widget_style(&v)));
    }
    if let Some(v) = db.get("Settings.CornerRadius") {
        ui.set_app_corner_style_user(SharedString::from(unquote(&v)));
    }
    if let Some(v) = db.get("Settings.NavStyle") {
        ui.set_app_nav_style_user(SharedString::from(unquote(&v)));
    }
    if let Some(v) = db.get("Settings.Chrome") {
        ui.set_app_chrome(SharedString::from(valid_chrome_style(&v)));
    }
    if let Some(v) = db.get("Settings.Chrome.ButtonStyle") {
        ui.set_app_chrome_button_style_user(SharedString::from(valid_chrome_button_style(&v)));
    }
    if let Some(v) = db.get("Settings.Chrome.ButtonPosition") {
        ui.set_app_chrome_button_position(SharedString::from(valid_chrome_button_position(
            &v,
        )));
    }
    // Kepadatan (C# `Settings.UiDensity`: "Compact"/"Normal"/
    // "Comfortable", dikutip JSON) → "compact"/"normal"/"comfortable".
    if let Some(v) = db.get("Settings.UiDensity") {
        let d = match unquote(&v).to_lowercase().as_str() {
            "compact" => "compact",
            "comfortable" => "comfortable",
            _ => "normal",
        };
        ui.set_app_ui_density(SharedString::from(d));
    }
    // Tema user (picker "Tema saya").
    let user_themes = load_user_themes(db);
    refresh_user_themes(ui, &user_themes);

    let _ = apply_appearance(ui);
}

pub fn save_theme_to_db(ui: &AppWindow, db: &mut DatabaseService) {
    let mode = ui.get_app_color_mode().to_string();
    let _ = db.set("Settings.Theme", &mode, "String");
    // Preset ditulis ke KEDUA kunci supaya DB port dan DB C# saling
    // terbaca (C# membaca `Appearance.Palette`).
    let preset = ui.get_app_theme_preset().to_string();
    let _ = db.set("Settings.ThemePreset", &preset, "String");
    let _ = db.set("Appearance.Palette", &preset, "String");
    let _ = db.set(
        "Settings.Accent",
        ui.get_app_accent_hex_good().as_str(),
        "String",
    );
    let bg_key = if mode == "light" {
        "Appearance.Background.Light"
    } else {
        "Appearance.Background.Dark"
    };
    let _ = db.set(bg_key, ui.get_app_bg_hex_good().as_str(), "String");
    let _ = db.set(
        "Settings.Foreground",
        ui.get_app_fg_hex_good().as_str(),
        "String",
    );
    let _ = db.set(
        "Settings.Color.Editing",
        ui.get_app_widget_editing_hex_good().as_str(),
        "String",
    );
    let _ = db.set(
        "Settings.Color.Revision",
        ui.get_app_widget_revision_hex_good().as_str(),
        "String",
    );
    let _ = db.set(
        "Settings.Color.Late",
        ui.get_app_widget_late_hex_good().as_str(),
        "String",
    );
    let _ = db.set(
        "Settings.Color.Points",
        ui.get_app_widget_points_hex_good().as_str(),
        "String",
    );
    // Simpan font TERSANITASI (hanya nama bundle) — nilai racun dari
    // DB lama tidak pernah ditulis balik.
    let _ = db.set(
        "Settings.Font",
        bundled_font_family(ui.get_app_font_choice().as_str()).as_str(),
        "String",
    );
    let _ = db.set("Settings.WidgetBg", ui.get_widget_bg().as_str(), "String");
    let _ = db.set(
        "Settings.WidgetStyle",
        ui.get_widget_style().as_str(),
        "String",
    );
    let _ = db.set(
        "Settings.CornerRadius",
        ui.get_app_corner_style_user().as_str(),
        "String",
    );
    let _ = db.set(
        "Settings.NavStyle",
        ui.get_app_nav_style_user().as_str(),
        "String",
    );
    let _ = db.set(
        "Settings.Chrome",
        valid_chrome_style(ui.get_app_chrome().as_str()).as_str(),
        "String",
    );
    let _ = db.set(
        "Settings.Chrome.ButtonStyle",
        valid_chrome_button_style(ui.get_app_chrome_button_style_user().as_str())
            .as_str(),
        "String",
    );
    let _ = db.set(
        "Settings.Chrome.ButtonPosition",
        valid_chrome_button_position(ui.get_app_chrome_button_position().as_str()).as_str(),
        "String",
    );
    // Kepadatan — nilai kapital seperti C# (`UiDensityService`).
    let density = match ui.get_app_ui_density().as_str() {
        "compact" => "Compact",
        "comfortable" => "Comfortable",
        _ => "Normal",
    };
    let _ = db.set("Settings.UiDensity", density, "String");
    // Warna island (3 Des 2026, item 6): hex-good ditulis balik
    // supaya "Reset tampilan" (hex = "") persisten — "" = ikuti
    // tema. Dipanggil juga dari apply preset/appearance (tanpa
    // mengubah hex), jadi nilai yang sama ditulis balik.
    let _ = db.set(
        "Settings.Notch.PillColor",
        ui.get_app_notch_pill_hex_good().as_str(),
        "String",
    );
    let _ = db.set(
        "Settings.Notch.GlowColor",
        ui.get_app_notch_glow_hex_good().as_str(),
        "String",
    );
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn unquote_strips_json_quotes() {
        assert_eq!(unquote("\"emerald-studio\""), "emerald-studio");
        assert_eq!(unquote("\"#FF10B981\""), "#FF10B981");
        assert_eq!(unquote("dark"), "dark");
        assert_eq!(unquote("  \"Comfortable\"  "), "Comfortable");
        assert_eq!(unquote(""), "");
    }

    #[test]
    fn normalize_hex_handles_csharp_argb() {
        assert_eq!(normalize_hex("\"#FF10B981\"").as_deref(), Some("#10B981"));
        assert_eq!(normalize_hex("#8b5cf6").as_deref(), Some("#8B5CF6"));
        assert_eq!(normalize_hex("#3b82f6").as_deref(), Some("#3B82F6"));
        assert_eq!(normalize_hex("not-a-color"), None);
        assert_eq!(normalize_hex("#12345"), None);
        assert_eq!(normalize_hex(""), None);
    }

    #[test]
    fn builtin_presets_are_six_valid_palettes() {
        let presets = builtin_presets();
        assert_eq!(presets.len(), 6);
        let mut ids: Vec<&str> = presets.iter().map(|p| p.id.as_str()).collect();
        ids.sort_unstable();
        ids.dedup();
        assert_eq!(ids.len(), 6, "id preset harus unik");
        for p in &presets {
            for hex in [
                &p.accent, &p.bg, &p.fg, &p.editing, &p.revision, &p.late, &p.points,
            ] {
                assert!(
                    parse_hex_rgb(hex).is_some(),
                    "preset {} punya hex tidak valid: {}",
                    p.id,
                    hex
                );
            }
            assert!(p.mode == "dark" || p.mode == "light", "mode {}", p.id);
        }
        // Default tetap BMachine Dark; tema yang dihapus 3 Des 2026
        // (Spider Red, Gwen Pink, Armor Red, Midnight Black,
        // Symbiote Black) tidak lagi ada sebagai preset.
        assert_eq!(presets[0].id, "bmachine-dark");
        assert!(palette_for("spider").is_none());
        assert!(palette_for("gwen").is_none());
        assert!(palette_for("armor").is_none());
        assert!(palette_for("midnight-oled").is_none());
        assert!(palette_for("sakuga").is_some());
        assert!(palette_for("sakuga-light").is_some());
        assert!(palette_for("tidak-ada").is_none());
    }

    #[test]
    fn effective_island_color_empty_hex_follows_theme() {
        // Hex kosong = ikuti tema (fallback token tema).
        assert_eq!(
            effective_island_color("", (0, 0, 0), (22, 22, 27)),
            (22, 22, 27)
        );
        assert_eq!(
            effective_island_color("   ", (0, 0, 0), (255, 255, 255)),
            (255, 255, 255)
        );
    }

    #[test]
    fn effective_island_color_custom_hex_wins_over_theme() {
        // Hex terisi = warna kustom menang atas tema (di semua
        // preset, termasuk Sakuga — dulu Sakuga memaksa pink).
        assert_eq!(
            effective_island_color("#ff2e63", (0xFF, 0x2E, 0x63), (22, 22, 27)),
            (0xFF, 0x2E, 0x63)
        );
        assert_eq!(
            effective_island_color("#000000", (0, 0, 0), (255, 255, 255)),
            (0, 0, 0)
        );
    }

    #[test]
    fn sakuga_tokens_match_gallery_modes() {
        // Dark: outline TERANG di atas kartu hitam (manga terbalik),
        // shadow ungu, ungu terang, permukaan hitam.
        let (ink, shadow, purple, paper) = sakuga_tokens("sakuga");
        assert_eq!(ink, (0xF5, 0xF5, 0xF0));
        assert_eq!(shadow, (0x7C, 0x3A, 0xED));
        assert_eq!(purple, (0xA7, 0x8B, 0xFA));
        assert_eq!(paper, (0x16, 0x16, 0x1C));
        // Light: outline navy + shadow lavender (galeri).
        let (ink, shadow, purple, paper) = sakuga_tokens("sakuga-light");
        assert_eq!(ink, (0x1E, 0x1B, 0x4B));
        assert_eq!(shadow, (0xC7, 0xD2, 0xFE));
        assert_eq!(purple, (0x8B, 0x5C, 0xF6));
        assert_eq!(paper, (0xFF, 0xFF, 0xFF));
        // Preset lain: fallback = light (tidak dipakai komponen).
        assert_eq!(sakuga_tokens("bmachine-dark").2, (0x8B, 0x5C, 0xF6));
        assert!(is_sakuga_preset("sakuga"));
        assert!(is_sakuga_preset("sakuga-light"));
        assert!(!is_sakuga_preset("bmachine-dark"));
    }

    #[test]
    fn sakuga_light_is_light_with_same_sakuga_accents() {
        let light = palette_for("sakuga-light").expect("Sakuga Light ada");
        assert_eq!(light.mode, "light");
        assert_eq!(light.name, "Sakuga Light");
        // Aksen SAMA seperti Sakuga Dark (pink/kuning/cyan).
        let dark = palette_for("sakuga").expect("Sakuga Dark ada");
        assert_eq!(light.accent, dark.accent);
        assert_eq!(light.revision, dark.revision);
        assert_eq!(light.points, dark.points);
        assert_eq!(light.widget_style, "gradient");
        // Tapi latar terang + teks gelap (bukan invert mentah).
        assert_ne!(light.bg, dark.bg);
        assert!(is_light_rgb(parse_hex_rgb(&light.bg).unwrap()));
        assert!(!is_light_rgb(parse_hex_rgb(&light.fg).unwrap()));
    }

    #[test]
    fn is_sakuga_preset_covers_both_variants() {
        assert!(is_sakuga_preset("sakuga"));
        assert!(is_sakuga_preset("sakuga-light"));
        assert!(!is_sakuga_preset("emerald-studio"));
        assert!(!is_sakuga_preset("bmachine-dark"));
        assert!(!is_sakuga_preset("custom"));
        assert!(!is_sakuga_preset(""));
    }

    #[test]
    fn valid_toggle_and_chrome_button_accept_sakuga() {
        assert_eq!(valid_toggle_style("sakuga"), "sakuga");
        assert_eq!(valid_toggle_style("nonsense"), "classic");
        assert_eq!(valid_chrome_button_style("sakuga"), "sakuga");
        assert_eq!(valid_chrome_button_style("nonsense"), "icons");
    }

    #[test]
    fn display_swatch_replaces_near_white_with_light_gray() {
        let gray = slint::Color::from_rgb_u8(0xD9, 0xD9, 0xDE);
        // Putih murni + nyaris-putih (bg Sakuga Light #FDFDFB) → abu.
        assert_eq!(display_swatch(slint::Color::from_rgb_u8(255, 255, 255)), gray);
        assert_eq!(display_swatch(slint::Color::from_rgb_u8(0xFD, 0xFD, 0xFB)), gray);
        assert_eq!(display_swatch(slint::Color::from_rgb_u8(235, 235, 235)), gray);
        // Warna isi tetap apa adanya (termasuk lavender Catppuccin
        // yang terang tapi bukan nyaris-putih).
        assert_eq!(
            display_swatch(slint::Color::from_rgb_u8(0xFF, 0x2E, 0x63)),
            slint::Color::from_rgb_u8(0xFF, 0x2E, 0x63)
        );
        assert_eq!(
            display_swatch(slint::Color::from_rgb_u8(0xB4, 0xBE, 0xFE)),
            slint::Color::from_rgb_u8(0xB4, 0xBE, 0xFE)
        );
        assert_eq!(
            display_swatch(slint::Color::from_rgb_u8(0x12, 0x12, 0x12)),
            slint::Color::from_rgb_u8(0x12, 0x12, 0x12)
        );
    }

    #[test]
    fn bundled_font_family_accepts_only_bundled_fonts() {
        assert_eq!(bundled_font_family("Inter"), "Inter");
        assert_eq!(bundled_font_family("  inter  "), "Inter");
        assert_eq!(bundled_font_family("INTER"), "Inter");
        assert_eq!(bundled_font_family("JetBrains Mono"), "JetBrains Mono");
        assert_eq!(bundled_font_family("jetbrains mono"), "JetBrains Mono");
        assert_eq!(bundled_font_family("Sakuga Manga"), "Sakuga Manga");
        // Di luar bundle → fallback Inter (termasuk string kosong
        // dan nama font sistem dari DB lama).
        assert_eq!(bundled_font_family("Segoe UI"), "Inter");
        assert_eq!(bundled_font_family("Arial"), "Inter");
        assert_eq!(bundled_font_family(""), "Inter");
        assert_eq!(bundled_font_family("  "), "Inter");
    }

    #[test]
    fn available_fonts_are_all_bundled() {
        // Daftar dropdown font (1 Des 2026): tiap entri harus lolos
        // bundled_font_family apa adanya (tidak di-fallback).
        for f in available_fonts() {
            assert_eq!(bundled_font_family(f), f);
        }
        assert_eq!(
            available_fonts(),
            ["Inter", "JetBrains Mono", "Sakuga Manga"]
        );
    }

    #[test]
    fn valid_chrome_style_accepts_known_and_defaults_unknown() {
        assert_eq!(valid_chrome_style("custom"), "custom");
        assert_eq!(valid_chrome_style("headless"), "headless");
        assert_eq!(valid_chrome_style("native"), "native");
        assert_eq!(valid_chrome_style("wrapped"), "wrapped");
        assert_eq!(valid_chrome_style("WRAPPED"), "wrapped");
        assert_eq!(valid_chrome_style("\"native\""), "native");
        assert_eq!(valid_chrome_style("aneh"), "custom");
        assert_eq!(valid_chrome_style(""), "custom");
    }

    #[test]
    fn valid_chrome_button_style_and_position_default_unknown() {
        assert_eq!(valid_chrome_button_style("dots"), "dots");
        assert_eq!(valid_chrome_button_style("icons"), "icons");
        assert_eq!(valid_chrome_button_style("DOTS"), "dots");
        assert_eq!(valid_chrome_button_style("aneh"), "icons");
        assert_eq!(valid_chrome_button_position("left"), "left");
        assert_eq!(valid_chrome_button_position("right"), "right");
        assert_eq!(valid_chrome_button_position("LEFT"), "left");
        assert_eq!(valid_chrome_button_position("tengah"), "right");
    }

    #[test]
    fn valid_toggle_style_accepts_known_and_defaults_unknown() {
        assert_eq!(valid_toggle_style("classic"), "classic");
        assert_eq!(valid_toggle_style("pill"), "pill");
        assert_eq!(valid_toggle_style("outline"), "outline");
        assert_eq!(valid_toggle_style("PILL"), "pill");
        assert_eq!(valid_toggle_style("\"outline\""), "outline");
        assert_eq!(valid_toggle_style("aneh"), "classic");
        assert_eq!(valid_toggle_style(""), "classic");
    }

    #[test]
    fn valid_flyout_style_accepts_known_and_defaults_unknown() {
        assert_eq!(valid_flyout_style("standard"), "standard");
        assert_eq!(valid_flyout_style("blob"), "blob");
        assert_eq!(valid_flyout_style("nav-expand"), "nav-expand");
        assert_eq!(valid_flyout_style("profile-fill"), "profile-fill");
        assert_eq!(valid_flyout_style("BLOB"), "blob");
        assert_eq!(valid_flyout_style("\"nav-expand\""), "nav-expand");
        assert_eq!(valid_flyout_style("aneh"), "standard");
        assert_eq!(valid_flyout_style(""), "standard");
    }

    #[test]
    fn legacy_preset_names_map_to_ids() {
        assert_eq!(legacy_preset_id("BMachine Dark"), "bmachine-dark");
        assert_eq!(legacy_preset_id("\"BMachine Light\""), "bmachine-light");
        assert_eq!(legacy_preset_id("Catppuccin Mocha"), "catppuccin-mocha");
        assert_eq!(legacy_preset_id("Emerald Studio"), "emerald-studio");
        assert_eq!(legacy_preset_id("\"Custom\""), "custom");
        // Nama/id tema yang dihapus 3 Des 2026 → tema default.
        assert_eq!(legacy_preset_id("Spider Red"), "bmachine-dark");
        assert_eq!(legacy_preset_id("spider"), "bmachine-dark");
        assert_eq!(legacy_preset_id("Gwen Pink"), "bmachine-dark");
        assert_eq!(legacy_preset_id("gwen"), "bmachine-dark");
        assert_eq!(legacy_preset_id("Armor Red"), "bmachine-dark");
        assert_eq!(legacy_preset_id("armor"), "bmachine-dark");
        assert_eq!(legacy_preset_id("Midnight OLED"), "bmachine-dark");
        assert_eq!(legacy_preset_id("midnight-oled"), "bmachine-dark");
        assert_eq!(legacy_preset_id("Midnight Black"), "bmachine-dark");
        assert_eq!(legacy_preset_id("Symbiote Black"), "bmachine-dark");
        assert_eq!(legacy_preset_id("user:tema-saya"), "user:tema-saya");
    }

    #[test]
    fn slugify_names() {
        assert_eq!(slugify("Tema Saya 1"), "tema-saya-1");
        assert_eq!(slugify("  Merah -- Muda  "), "merah-muda");
        assert_eq!(slugify("!!!"), "");
        assert_eq!(slugify("TokYO_Night"), "tokyo-night");
    }

    #[test]
    fn user_theme_json_roundtrip() {
        let themes = vec![ThemePalette::new(
            "user:tema-saya",
            "Tema Saya",
            "dark",
            "#10B981",
            "#0F1715",
            "#ECFDF5",
            "#10B981",
            "#F59E0B",
            "#EF4444",
            "#34D399",
        )];
        let json = serde_json::to_string(&themes).unwrap();
        let back: Vec<ThemePalette> = serde_json::from_str(&json).unwrap();
        assert_eq!(back, themes);
        // JSON rusak → daftar kosong (startup tidak boleh crash).
        let broken: Vec<ThemePalette> =
            serde_json::from_str("{bukan json").unwrap_or_default();
        assert!(broken.is_empty());
    }

    #[test]
    fn valid_widget_style_falls_back_to_solid() {
        assert_eq!(valid_widget_style("gradient"), "gradient");
        assert_eq!(valid_widget_style("glass"), "glass");
        assert_eq!(valid_widget_style("outline"), "outline");
        assert_eq!(valid_widget_style("gauge"), "gauge");
        assert_eq!(valid_widget_style("solid"), "solid");
        assert_eq!(valid_widget_style("tidak-ada"), "solid");
        assert_eq!(valid_widget_style(""), "solid");
        assert_eq!(valid_widget_style("\"glass\""), "glass");
    }

    #[test]
    fn preset_widget_styles_are_valid_and_mapped() {
        for p in builtin_presets() {
            assert!(
                ["solid", "gradient", "glass", "outline"].contains(&p.widget_style.as_str()),
                "preset {} gaya tidak valid: {}",
                p.id,
                p.widget_style
            );
        }
        // Pemetaan opinionated (§22): default solid;
        // Mocha + Sakuga gradient; Emerald glass.
        assert_eq!(palette_for("bmachine-dark").unwrap().widget_style, "solid");
        assert_eq!(palette_for("bmachine-light").unwrap().widget_style, "solid");
        assert_eq!(
            palette_for("catppuccin-mocha").unwrap().widget_style,
            "gradient"
        );
        assert_eq!(palette_for("sakuga").unwrap().widget_style, "gradient");
        assert_eq!(palette_for("emerald-studio").unwrap().widget_style, "glass");
    }

    #[test]
    fn old_user_theme_json_without_widget_style_still_parses() {
        // Tema user yang disimpan sebelum field widget_style ada
        // (JSON tanpa field itu) harus tetap terbaca, gaya = "solid".
        let old_json = r##"[{"id":"user:tema-lama","name":"Tema Lama","mode":"dark","accent":"#10B981","bg":"#0F1715","fg":"#ECFDF5","editing":"#10B981","revision":"#F59E0B","late":"#EF4444","points":"#34D399"}]"##;
        let back: Vec<ThemePalette> = serde_json::from_str(old_json).unwrap();
        assert_eq!(back.len(), 1);
        assert_eq!(back[0].widget_style, "solid");
        assert_eq!(back[0].name, "Tema Lama");
    }
}
