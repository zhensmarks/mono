//! Geometri + easing notch ala Aksara Studio (Dynamic Island).
//!
//! Sumber otoritatif: `~/workspace/aksara-studio/NOTCH-SPEC.md`
//! (hasil reverse-engineering `AksaraStudio.dll` v0.6.1 via ILSpy).
//! Semua angka di sini dibaca dari kode Aksara, bukan README
//! (README sempat salah: hover 140 ms, morph 360 ms — kode: 60 ms,
//! 260 ms).
//!
//! Yang di-port ke BMachine:
//! - Rumus shoulder `NotchFrame` r(h)/s(h) — bentuk notch BUKAN
//!   rounded rect biasa (ada flare "shoulder" di sudut atas).
//! - `ReferenceEase` cubic-bezier (0.34, 1.32, 0.5, 1.0) — overshoot
//!   spring (y1 = 1.32), diselesaikan 18 iterasi bisection.
//! - Lebar compact dinamis (timer → 225, lirik → clamp).
//! - Warna badge playback notice (YouTube/Spotify/lainnya).
//!
//! Penyesuaian BMachine (dicatat di PERUBAHAN.md, bukan diam-diam):
//! - Ukuran panel BMachine (560px, konten 4 chip + volume +
//!   notifikasi) TIDAK dipaksa ke Panel Aksara 420×140 — kontennya
//!   beda. Rumus shoulder dipakai ke tinggi berapa pun (pill 30,
//!   notice 60).
//! - Mata BMachine (maskot Nusa, 14×18) TIDAK dikecilkan ke ukuran
//!   mata Aksara (8,4×12,4) — yang di-port timing-nya (idle 12 dtk,
//!   kedip 4,6 dtk).
//! - Under-glow di BAWAH notch (2 elips radial) tidak dirender —
//!   window BMachine pas seukuran pill (150×30), tidak ada ruang di
//!   bawah pill; mempertinggi window akan menelan klik aplikasi di
//!   bawahnya (tidak ada click-through WM_NCHITTEST seperti Aksara).
//!   Glow diwakili ambient strip di dalam pill (lit saat resting).

/// Radius sudut bawah NotchFrame untuk tinggi `h` (logical px).
/// h ≤ 60: r = 14 + (h−30)/6; h > 60: r = 19 + (h−60)×13/80.
/// Dijepit ke [8, 32].
pub fn notch_radius(h: f32) -> f32 {
    let r = if h <= 60.0 {
        14.0 + (h - 30.0) / 6.0
    } else {
        19.0 + (h - 60.0) * 13.0 / 80.0
    };
    r.clamp(8.0, 32.0)
}

/// Shoulder (flare sudut atas) NotchFrame untuk tinggi `h`.
/// h ≤ 60: s = 10 + (h−30)×0.1; h > 60: s = 13 + (h−60)×9/80.
/// Dijepit ke [7, 22].
pub fn notch_shoulder(h: f32) -> f32 {
    let s = if h <= 60.0 {
        10.0 + (h - 30.0) * 0.1
    } else {
        13.0 + (h - 60.0) * 9.0 / 80.0
    };
    s.clamp(7.0, 22.0)
}

/// Lebar frame total = lebar body + 2× shoulder.
pub fn notch_frame_width(body_w: f32, h: f32) -> f32 {
    body_w + 2.0 * notch_shoulder(h)
}

/// Cubic-bezier easing Aksara (`ReferenceEase`):
/// (0.34, 1.32, 0.5, 1.0) — y1 = 1.32 memberi overshoot spring
/// (nilai melewati target lalu kembali). Diselesaikan 18 iterasi
/// bisection pada kurva-x, persis seperti `ReferenceEase` di
/// `AksaraStudio.Controls`.
/// `t` = progres waktu [0, 1]; hasil bisa > 1 (overshoot) atau < 0.
pub fn reference_ease(t: f32) -> f32 {
    let x = t.clamp(0.0, 1.0);
    // Cari parameter u sehingga bezier_x(u) == x (bisection 18x).
    let (x1, y1, x2, y2) = (0.34f32, 1.32f32, 0.5f32, 1.0f32);
    let bezier = |u: f32, a: f32, b: f32| -> f32 {
        // 3(1-u)²u·a + 3(1-u)u²·b + u³
        let v = 1.0 - u;
        3.0 * v * v * u * a + 3.0 * v * u * u * b + u * u * u
    };
    let mut lo = 0.0f32;
    let mut hi = 1.0f32;
    for _ in 0..18 {
        let mid = (lo + hi) / 2.0;
        if bezier(mid, x1, x2) < x {
            lo = mid;
        } else {
            hi = mid;
        }
    }
    let u = (lo + hi) / 2.0;
    bezier(u, y1, y2)
}

/// Lebar body compact dinamis (`UpdateCompactLayout` Aksara).
/// - default: 150
/// - timer focus jalan: 225
/// - lirik aktif: clamp(lebar_teks + left + 36, 220, max),
///   max = clamp((lebar_window − 16) / scale − 52, 220, 720),
///   left = 110 (timer jalan) atau 38.
/// `lyrics_text_w`: lebar teks lirik saat ini (None = tidak ada lirik).
/// `window_w`: lebar window notch (logical px). `scale`: CompactScale.
pub fn compact_width(
    timer_running: bool,
    lyrics_text_w: Option<f32>,
    window_w: f32,
    scale: f32,
) -> f32 {
    if timer_running && lyrics_text_w.is_none() {
        return 225.0;
    }
    if let Some(tw) = lyrics_text_w {
        let max = ((window_w - 16.0) / scale - 52.0).clamp(220.0, 720.0);
        let left = if timer_running { 110.0 } else { 38.0 };
        return (tw + left + 36.0).clamp(220.0, max);
    }
    150.0
}

/// Warna badge playback notice dari nama player.
/// YouTube #F13B48, Spotify #1CBF63, lainnya #4E78E7.
pub fn playback_badge_rgb(player: &str) -> (u8, u8, u8) {
    let p = player.to_lowercase();
    if p.contains("youtube") {
        (0xF1, 0x3B, 0x48)
    } else if p.contains("spotify") {
        (0x1C, 0xBF, 0x63)
    } else {
        (0x4E, 0x78, 0xE7)
    }
}

/// Durasi-durasi Aksara (ms) — satu tempat supaya Slint + Rust
/// memakai angka yang sama dengan spek.
pub mod timing {
    /// Morph ukuran (shell width + height).
    pub const MORPH_MS: u64 = 260;
    /// Hover-to-open (intent).
    pub const HOVER_OPEN_MS: u64 = 60;
    /// Tutup setelah pointer keluar.
    pub const LEAVE_CLOSE_MS: u64 = 650;
    /// Blokir hover ulang setelah collapse.
    pub const REHOVER_BLOCK_MS: u64 = 80;
    /// Idle → mata resting.
    pub const IDLE_RESTING_MS: u64 = 12_000;
    /// Interval kedip.
    pub const BLINK_MS: u64 = 4_600;
    /// Durasi squash kedip (ScaleY 1→0.12→1).
    pub const BLINK_SQUASH_MS: u64 = 180;
    /// Playback notice tampil.
    pub const PLAYBACK_NOTICE_MS: u64 = 2_200;
    /// Device notice tampil.
    pub const DEVICE_NOTICE_MS: u64 = 4_000;
    /// Guard morph (no-op bila transisi baru membatalkan yang lama).
    pub const MORPH_GUARD_MS: u64 = 280;
    /// Napas under-glow (0.6 ↔ 1.0).
    pub const GLOW_BREATHE_MS: u64 = 2_800;
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn notch_radius_matches_spec_table() {
        // Compact h=30 → r=14; Notice h=60 → r=19; Panel h=140 → 19+80*13/80=32.
        assert!((notch_radius(30.0) - 14.0).abs() < 1e-4);
        assert!((notch_radius(60.0) - 19.0).abs() < 1e-4);
        assert!((notch_radius(140.0) - 32.0).abs() < 1e-4);
        // Clamp bawah (h sangat kecil) dan atas (h sangat besar).
        assert!((notch_radius(0.0) - 9.0).abs() < 1e-4); // 14 + (0-30)/6 = 9
        assert!((notch_radius(300.0) - 32.0).abs() < 1e-4); // 19+240*13/80=58 → 32
        // Kontinu di sambungan h=60.
        assert!((notch_radius(59.0) - notch_radius(61.0)).abs() < 0.5);
    }

    #[test]
    fn notch_shoulder_matches_spec_table() {
        // Compact h=30 → s=10; Notice h=60 → s=13; Panel h=140 → 13+80*9/80=22.
        assert!((notch_shoulder(30.0) - 10.0).abs() < 1e-4);
        assert!((notch_shoulder(60.0) - 13.0).abs() < 1e-4);
        assert!((notch_shoulder(140.0) - 22.0).abs() < 1e-4);
        // Clamp: h=0 → 10+(0-30)*0.1=7 (batas bawah); h=300 → 13+240*9/80=40 → 22.
        assert!((notch_shoulder(0.0) - 7.0).abs() < 1e-4);
        assert!((notch_shoulder(300.0) - 22.0).abs() < 1e-4);
    }

    #[test]
    fn notch_frame_width_adds_two_shoulders() {
        // Compact: body 150 + 2*10 = 170. Panel: 420 + 2*22 = 464.
        // Notice: 310 + 2*13 = 336. Playback: 320 + 2*13 = 346.
        assert!((notch_frame_width(150.0, 30.0) - 170.0).abs() < 1e-4);
        assert!((notch_frame_width(420.0, 140.0) - 464.0).abs() < 1e-4);
        assert!((notch_frame_width(310.0, 60.0) - 336.0).abs() < 1e-4);
        assert!((notch_frame_width(320.0, 60.0) - 346.0).abs() < 1e-4);
    }

    #[test]
    fn reference_ease_endpoints_and_overshoot() {
        // Ujung-ujung: 0 → 0, 1 → 1.
        assert!(reference_ease(0.0).abs() < 1e-4);
        assert!((reference_ease(1.0) - 1.0).abs() < 1e-4);
        // Overshoot spring: di tengah jalan nilai melewati 1 (y1=1.32).
        let mid = reference_ease(0.6);
        assert!(mid > 1.0, "expected overshoot > 1 at t=0.6, got {mid}");
        // Monoton naik di awal (sebelum overshoot).
        assert!(reference_ease(0.2) > reference_ease(0.1));
        assert!(reference_ease(0.2) > 0.0);
        // Di luar [0,1] dijepit.
        assert_eq!(reference_ease(-0.5), reference_ease(0.0));
        assert_eq!(reference_ease(1.5), reference_ease(1.0));
    }

    #[test]
    fn compact_width_defaults_and_timer() {
        assert_eq!(compact_width(false, None, 1280.0, 1.0), 150.0);
        assert_eq!(compact_width(true, None, 1280.0, 1.0), 225.0);
        // Lirik tanpa timer: clamp(teks + 38 + 36, 220, max).
        // Teks 100 → 174 → clamp bawah 220.
        assert_eq!(compact_width(false, Some(100.0), 1280.0, 1.0), 220.0);
        // Teks 300 → 374 (dalam range).
        assert_eq!(compact_width(false, Some(300.0), 1280.0, 1.0), 374.0);
        // Teks 800 → 874 → clamp ke max (1280-16)/1 - 52 = 1212 → 720.
        assert_eq!(compact_width(false, Some(800.0), 1280.0, 1.0), 720.0);
        // Timer + lirik: left 110.
        assert_eq!(compact_width(true, Some(100.0), 1280.0, 1.0), 246.0);
    }

    #[test]
    fn playback_badge_colors() {
        assert_eq!(playback_badge_rgb("Spotify"), (0x1C, 0xBF, 0x63));
        assert_eq!(playback_badge_rgb("YouTube Music"), (0xF1, 0x3B, 0x48));
        assert_eq!(playback_badge_rgb("Chrome"), (0x4E, 0x78, 0xE7));
        assert_eq!(playback_badge_rgb(""), (0x4E, 0x78, 0xE7));
    }
}
