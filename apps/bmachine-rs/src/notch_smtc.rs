//! Kontrol media sistem (SMTC) untuk panel Music/Lyrics island.
//! Dibuat 4 Des 2026 (audit paritas Bapil — tombol play/skip
//! panel musik tadinya dekoratif, tidak memanggil apa-apa).
//!
//! Yang JALAN di sini: KONTROL — play/pause, next, previous
//! dikirim sebagai media key sistem (VK_MEDIA_*, SendInput) ke
//! pemutar mana pun yang sedang aktif (Spotify, browser, dsb.),
//! sama seperti fallback VK di SelaBar (`smtc.rs`,
//! `send_vk_media`). Tanpa dependensi baru: FFI `user32` mentah
//! mengikuti pola `src/fullscreen.rs` (tanpa crate `windows`).
//!
//! Yang BELUM jalan: BACA status SMTC (judul/artis/posisi/
//! playing). Itu butuh WinRT
//! `GlobalSystemMediaTransportControlsSessionManager` — dua
//! jalurnya sama-sama tertunda di tugas ini:
//! (1) crate `windows` 0.62 SUDAH ada di Cargo.toml, tapi fitur
//! `Media_Control` belum diaktifkan — mengaktifkannya berarti
//! mengedit Cargo.toml (dilarang di tugas ini; satu baris:
//! tambah `"Media_Control"` ke features `windows`);
//! (2) aktivasi WinRT mentah via FFI (`RoActivateInstance` +
//! vtable COM) tidak bisa diuji dari VM Linux ini dan berisiko
//! crash bila satu offset vtable salah — tidak ditempuh.
//! Sampai salah satu jalur itu dibuka, `poll_now_playing()`
//! mengembalikan None dan panel menampilkan "Tidak ada media"
//! bila tidak ada sesi (properti `media-*` di `ui/notch.slint`
//! sudah siap menerima datanya; snippet wiring di laporan).
//! JANGAN klaim info lagu jalan sebelum SMTC-read di-wire.

use std::sync::atomic::{AtomicU64, Ordering};

/// Info sesi media (diisi `poll_now_playing` bila SMTC-read ada).
#[derive(Debug, Clone, Default, PartialEq, Eq)]
pub struct MediaInfo {
    pub title: String,
    pub artist: String,
    pub album: String,
    pub playing: bool,
    pub position_ms: u64,
    pub duration_ms: u64,
    /// User Model ID aplikasi sumber (mis. "SpotifyAB.SpotifyMusic").
    pub source_app: String,
}

/// Virtual-key media (Win32, `VK_MEDIA_*`).
pub const VK_MEDIA_NEXT_TRACK: u16 = 0xB0;
pub const VK_MEDIA_PREV_TRACK: u16 = 0xB1;
pub const VK_MEDIA_PLAY_PAUSE: u16 = 0xB3;

/// Petakan aksi ("play-pause" | "next" | "prev") ke VK media.
/// Pure — di-unit-test. Aksi tak dikenal → None.
pub fn action_vk(action: &str) -> Option<u16> {
    match action.trim().to_ascii_lowercase().as_str() {
        "play-pause" | "playpause" | "toggle" | "play" | "pause" => {
            Some(VK_MEDIA_PLAY_PAUSE)
        }
        "next" => Some(VK_MEDIA_NEXT_TRACK),
        "previous" | "prev" => Some(VK_MEDIA_PREV_TRACK),
        _ => None,
    }
}

/// Jeda minimum antar kirim play/pause (ms) — klik ganda yang
/// terlalu cepat akan toggle dua kali (main → jeda → main lagi).
/// Sama seperti SelaBar (380 ms).
pub const PLAY_PAUSE_DEBOUNCE_MS: u64 = 380;

/// Apakah kirim play/pause ini harus ditahan (pure, di-test).
pub fn should_debounce_play_pause(last_ms: u64, now_ms: u64) -> bool {
    last_ms != 0 && now_ms.saturating_sub(last_ms) < PLAY_PAUSE_DEBOUNCE_MS
}

/// Jam monotonik (ms) untuk debounce.
fn now_ms() -> u64 {
    use std::sync::OnceLock;
    use std::time::Instant;
    static EPOCH: OnceLock<Instant> = OnceLock::new();
    let start = EPOCH.get_or_init(Instant::now);
    1000u64.saturating_add(start.elapsed().as_millis() as u64)
}

static LAST_PLAY_PAUSE_MS: AtomicU64 = AtomicU64::new(0);

/// Kirim satu aksi media ke pemutar aktif. Mengembalikan true
/// bila tombol berhasil dikirim (bukan berarti ada pemutar yang
/// merespons — media key disiarkan ke sistem).
/// - Windows: SendInput VK media.
/// - Linux: tidak ada media key sistem → false (tombol tetap
///   aman diklik, tidak merusak apa-apa).
pub fn media_key(action: &str) -> bool {
    let Some(vk) = action_vk(action) else {
        return false;
    };
    let norm = action.trim().to_ascii_lowercase();
    if norm == "play-pause" || norm == "playpause" || norm == "toggle" {
        let now = now_ms();
        let last = LAST_PLAY_PAUSE_MS.load(Ordering::SeqCst);
        if should_debounce_play_pause(last, now) {
            return false;
        }
        LAST_PLAY_PAUSE_MS.store(now, Ordering::SeqCst);
    }
    imp::send_media_vk(vk)
}

/// Baca sesi media aktif (judul/artis/posisi/playing).
/// SELALU None sampai SMTC-read diimplementasikan (lihat header
/// modul). Dipanggil dari thread poll di main (snippet wiring);
/// None = panel tetap "Tidak ada media".
pub fn poll_now_playing() -> Option<MediaInfo> {
    None
}

/// Format posisi "m:ss" (untuk `media-position-text`).
pub fn fmt_media_time(ms: u64) -> String {
    let total_secs = ms / 1000;
    format!("{}:{:02}", total_secs / 60, total_secs % 60)
}

/// Format sisa durasi "-m:ss" (untuk `media-duration-text`).
pub fn fmt_media_remaining(duration_ms: u64, position_ms: u64) -> String {
    let left_ms = duration_ms.saturating_sub(position_ms);
    let total_secs = left_ms / 1000;
    format!("-{}:{:02}", total_secs / 60, total_secs % 60)
}

#[cfg(target_os = "windows")]
mod imp {
    // INPUT (Win32): type u32 + union 32 byte (MOUSEINPUT paling
    // besar: 4+4+4+4+4+8=28 → pad ke 32, align 8) = 40 byte.
    // Hanya KEYBDINPUT yang dipakai; anggota lain diwakili
    // byte array ukuran yang sama supaya layout INPUT tepat.
    #[repr(C)]
    #[derive(Clone, Copy)]
    struct KeybdInput {
        vk: u16,
        scan: u16,
        flags: u32,
        time: u32,
        extra: usize,
    }

    #[repr(C)]
    #[derive(Clone, Copy)]
    union InputUnion {
        ki: KeybdInput,
        _pad: [u8; 32],
    }

    #[repr(C)]
    #[derive(Clone, Copy)]
    struct Input {
        input_type: u32,
        union_: InputUnion,
    }

    const INPUT_KEYBOARD: u32 = 1;
    const KEYEVENTF_EXTENDEDKEY: u32 = 0x0001;
    const KEYEVENTF_KEYUP: u32 = 0x0002;

    #[link(name = "user32")]
    unsafe extern "C" {
        fn SendInput(inputs: u32, p_inputs: *const Input, cb_size: i32) -> u32;
    }

    /// Kirim tekan+lepas satu VK media. wScan = 0 (sistem
    /// memetakan dari wVk); flag EXTENDEDKEY wajib untuk
    /// VK 0xB0–0xB3.
    pub fn send_media_vk(vk: u16) -> bool {
        unsafe {
            let down = Input {
                input_type: INPUT_KEYBOARD,
                union_: InputUnion {
                    ki: KeybdInput {
                        vk,
                        scan: 0,
                        flags: KEYEVENTF_EXTENDEDKEY,
                        time: 0,
                        extra: 0,
                    },
                },
            };
            let up = Input {
                input_type: INPUT_KEYBOARD,
                union_: InputUnion {
                    ki: KeybdInput {
                        vk,
                        scan: 0,
                        flags: KEYEVENTF_EXTENDEDKEY | KEYEVENTF_KEYUP,
                        time: 0,
                        extra: 0,
                    },
                },
            };
            let inputs = [down, up];
            SendInput(
                inputs.len() as u32,
                inputs.as_ptr(),
                std::mem::size_of::<Input>() as i32,
            ) == 2
        }
    }
}

#[cfg(not(target_os = "windows"))]
mod imp {
    /// Di luar Windows tidak ada media key sistem.
    pub fn send_media_vk(_vk: u16) -> bool {
        false
    }
}

#[cfg(test)]
mod notch_smtc_tests {
    use super::*;

    #[test]
    fn action_vk_maps_all_actions() {
        assert_eq!(action_vk("play-pause"), Some(0xB3));
        assert_eq!(action_vk("toggle"), Some(0xB3));
        assert_eq!(action_vk("play"), Some(0xB3));
        assert_eq!(action_vk("pause"), Some(0xB3));
        assert_eq!(action_vk("next"), Some(0xB0));
        assert_eq!(action_vk("prev"), Some(0xB1));
        assert_eq!(action_vk("previous"), Some(0xB1));
        assert_eq!(action_vk("  Next  "), Some(0xB0));
        assert_eq!(action_vk("stop"), None);
        assert_eq!(action_vk(""), None);
    }

    #[test]
    fn play_pause_debounce_window() {
        assert!(!should_debounce_play_pause(0, 1_050));
        assert!(should_debounce_play_pause(1_000, 1_000));
        assert!(should_debounce_play_pause(1_000, 1_379));
        assert!(!should_debounce_play_pause(1_000, 1_380));
        assert!(!should_debounce_play_pause(1_000, 2_000));
    }

    #[test]
    fn unknown_action_sends_nothing() {
        assert!(!media_key("stop"));
        assert!(!media_key(""));
    }

    #[test]
    fn fmt_media_times() {
        assert_eq!(fmt_media_time(0), "0:00");
        assert_eq!(fmt_media_time(65_000), "1:05");
        assert_eq!(fmt_media_time(3_599_000), "59:59");
        assert_eq!(fmt_media_remaining(180_000, 65_000), "-1:55");
        assert_eq!(fmt_media_remaining(60_000, 90_000), "-0:00");
    }

    #[test]
    fn poll_returns_none_until_smtc_read_lands() {
        // Kontrak sementara (lihat header modul): None sampai
        // SMTC-read diimplementasikan. Tes ini sengaja gagal
        // bila ada yang mengubah kontrak tanpa memperbarui UI.
        assert!(poll_now_playing().is_none());
    }
}
