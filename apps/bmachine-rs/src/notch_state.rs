//! State island Notch ala Aksara (Focus/Water/Todo/Shelf) +
//! persistensi DB. Dipakai DynamicBarWindow mode "notch" saja.
//! Spek: NOTCH-SPEC.md §9.3 (Focus), §9.4 (Water), §9.5 (Shelf),
//! §9.6 (Todo). Media session (SMTC) + trigger Headphones /
//! Charging TIDAK ada di port ini (lihat PERUBAHAN.md).
//!
//! Sub-modul Bapil (4 Des 2026, audit paritas) dideklarasikan
//! lewat `#[path]` supaya tidak perlu menyentuh `src/main.rs`
//! (file itu di luar area pekerja ini; wiring callback di
//! main.rs dipasang koordinator dari snippet laporan). Bila
//! suatu hari dipindah ke `mod` top-level di main.rs, hapus
//! kedua baris ini — JANGAN biarkan dua deklarasi hidup
//! bersamaan (duplikat modul).
#[path = "notch_smtc.rs"]
pub mod notch_smtc;
#[path = "notch_lrc.rs"]
pub mod notch_lrc;

use std::time::Instant;

/// Durasi Pomodoro (spek §9.3): Focus 25 mnt, Short break 5 mnt.
pub const FOCUS_SECS: i32 = 1500;
pub const BREAK_SECS: i32 = 300;

/// State timer Fokus (Pomodoro). Countdown deadline-based
/// (DateTimeOffset.Now + remaining di Aksara) supaya tetap benar
/// walau sistem tidur; pause menyimpan sisa, resume memasang
/// ulang deadline, reset mengembalikan panjang penuh.
pub struct FocusState {
    /// Detik tersisa (dipakai bila tidak jalan).
    pub remaining: i32,
    pub running: bool,
    pub is_break: bool,
    /// Deadline bila jalan (None = pause/berhenti).
    pub deadline: Option<Instant>,
    /// Label sudah selesai ("Session complete").
    pub finished: bool,
    /// Durasi sesi (detik) — bisa diubah lewat preset cepat
    /// (15/25/45/60 mnt fokus, 5/10 mnt jeda), disimpan di DB.
    pub focus_secs: i32,
    pub break_secs: i32,
}

impl Default for FocusState {
    fn default() -> Self {
        FocusState::new()
    }
}

impl FocusState {
    pub fn new() -> Self {
        FocusState {
            remaining: FOCUS_SECS,
            running: false,
            is_break: false,
            deadline: None,
            finished: false,
            focus_secs: FOCUS_SECS,
            break_secs: BREAK_SECS,
        }
    }

    /// Panjang penuh mode saat ini.
    pub fn total(&self) -> i32 {
        if self.is_break {
            self.break_secs
        } else {
            self.focus_secs
        }
    }

    /// Preset cepat: ubah durasi sesi mode aktif (menit) lalu reset
    /// timer ke panjang baru (pola Dynanotch: pilih 15/25/45 lalu
    /// langsung siap jalan).
    pub fn set_minutes(&mut self, minutes: i32) {
        let secs = (minutes.clamp(1, 180)) * 60;
        if self.is_break {
            self.break_secs = secs;
        } else {
            self.focus_secs = secs;
        }
        self.reset();
    }

    pub fn focus_minutes(&self) -> i32 {
        self.focus_secs / 60
    }

    pub fn break_minutes(&self) -> i32 {
        self.break_secs / 60
    }

    /// Detik tersisa saat ini (dari deadline bila jalan).
    /// Pembulatan ke ATAS (ceil): timer yang baru dimulai
    /// menampilkan panjang penuh (25:00, bukan 24:59) — karena
    /// `as_secs()` memotong, 1499.999 dtk akan tampil 1499.
    pub fn remaining_now(&self) -> i32 {
        if let (true, Some(d)) = (self.running, self.deadline) {
            let left = d.saturating_duration_since(Instant::now());
            ((left.as_millis() + 999) / 1000) as i32
        } else {
            self.remaining
        }
    }

    /// Label timer (spek §9.3): "Focus time" / "Short break" /
    /// "Session complete".
    pub fn label(&self) -> &'static str {
        if self.finished {
            "Session complete"
        } else if self.is_break {
            "Short break"
        } else {
            "Focus time"
        }
    }

    /// Mulai / jeda. Bila selesai (0) dan ditekan lagi → mulai baru.
    pub fn start_pause(&mut self) {
        if self.running {
            self.remaining = self.remaining_now();
            self.running = false;
            self.deadline = None;
        } else {
            if self.finished || self.remaining <= 0 {
                self.remaining = self.total();
                self.finished = false;
            }
            self.deadline = Some(Instant::now() + std::time::Duration::from_secs(self.remaining.max(0) as u64));
            self.running = true;
        }
    }

    /// Ganti mode ("focus" | "break") — reset ke panjang penuh.
    pub fn set_mode(&mut self, mode: &str) {
        self.is_break = mode == "break";
        self.remaining = self.total();
        self.running = false;
        self.deadline = None;
        self.finished = false;
    }

    /// Reset ke panjang penuh mode saat ini.
    pub fn reset(&mut self) {
        self.remaining = self.total();
        self.running = false;
        self.deadline = None;
        self.finished = false;
    }

    /// Dipanggil tiap tick (250ms): bila deadline lewat → selesai.
    /// Mengembalikan true tepat saat selesai (untuk bunyi + toast).
    pub fn tick(&mut self) -> bool {
        if self.running {
            if let Some(d) = self.deadline {
                if Instant::now() >= d {
                    self.remaining = 0;
                    self.running = false;
                    self.deadline = None;
                    self.finished = true;
                    return true;
                }
            }
        }
        false
    }
}

/// State air (spek §9.4). Total harian reset tiap tengah malam;
/// array per-jam (24 int) untuk chart 10 jam terakhir.
pub struct WaterState {
    pub goal_ml: i32,
    pub serving_ml: i32,
    pub reminder_min: i32,
    pub reminder_on: bool,
    /// Tanggal total ini ("YYYY-MM-DD").
    pub date: String,
    pub today_ml: i32,
    pub hours: [i32; 24],
}

impl Default for WaterState {
    fn default() -> Self {
        WaterState {
            goal_ml: 2000,
            serving_ml: 250,
            reminder_min: 60,
            reminder_on: true,
            date: today_ymd(),
            today_ml: 0,
            hours: [0; 24],
        }
    }
}

impl WaterState {
    /// Reset bila tanggal sudah berganti.
    pub fn rollover_if_needed(&mut self) {
        let today = today_ymd();
        if self.date != today {
            self.date = today;
            self.today_ml = 0;
            self.hours = [0; 24];
        }
    }

    /// Catat satu serving (ke total + jam saat ini).
    pub fn drink(&mut self) {
        self.rollover_if_needed();
        self.today_ml += self.serving_ml;
        let h = chrono::Local::now().hour() as usize;
        if h < 24 {
            self.hours[h] += self.serving_ml;
        }
    }

    /// 10 jam terakhir berakhir di jam saat ini (untuk chart).
    pub fn chart_last10(&self) -> Vec<i32> {
        let now = chrono::Local::now().hour() as usize;
        (0..10)
            .map(|i| {
                let h = (now + 24 - 9 + i) % 24;
                self.hours[h]
            })
            .collect()
    }

    /// Persen tercapai (0..100).
    pub fn pct(&self) -> i32 {
        if self.goal_ml <= 0 {
            0
        } else {
            (self.today_ml * 100 / self.goal_ml).clamp(0, 100)
        }
    }
}

/// Satu tugas Todo (spek §9.6).
#[derive(Clone, serde::Serialize, serde::Deserialize)]
pub struct TodoItem {
    pub text: String,
    pub done: bool,
}

impl TodoItem {
    pub fn new(text: String) -> Self {
        TodoItem { text, done: false }
    }
}

/// State Todo.
#[derive(Default)]
pub struct TodoState {
    pub items: Vec<TodoItem>,
}

impl TodoState {
    pub fn done_count(&self) -> usize {
        self.items.iter().filter(|t| t.done).count()
    }
}

/// State Shelf (spek §9.5): daftar path file/folder (dedup,
/// case-insensitive). File asli tidak pernah dihapus.
#[derive(Default)]
pub struct ShelfState {
    pub paths: Vec<String>,
}

impl ShelfState {
    pub fn add(&mut self, path: String) {
        if !self.paths.iter().any(|p| p.eq_ignore_ascii_case(&path)) {
            self.paths.push(path);
        }
    }

    pub fn remove(&mut self, idx: usize) {
        if idx < self.paths.len() {
            self.paths.remove(idx);
        }
    }

    pub fn clear(&mut self) {
        self.paths.clear();
    }
}

/// Tanggal hari ini "YYYY-MM-DD" (waktu lokal).
pub fn today_ymd() -> String {
    chrono::Local::now().format("%Y-%m-%d").to_string()
}

/// Jam "HH:mm" (24 jam) + tanggal "Sab 29 Nov" (waktu lokal).
pub fn clock_and_date() -> (String, String) {
    let now = chrono::Local::now();
    (
        now.format("%H:%M").to_string(),
        now.format("%a %d %b").to_string(),
    )
}

/// Baterai % (0..100) atau None bila tidak tersedia.
/// Linux: /sys/class/power_supply/BAT*/capacity.
/// Windows: belum (butuh GetSystemPowerStatus via FFI — belum
/// ada; kembalikan None supaya tampil "unavailable" seperti
/// fallback Aksara).
pub fn battery_pct() -> Option<i32> {
    #[cfg(target_os = "linux")]
    {
        if let Ok(entries) = std::fs::read_dir("/sys/class/power_supply") {
            for e in entries.flatten() {
                let name = e.file_name().to_string_lossy().to_string();
                if name.starts_with("BAT") {
                    let p = e.path().join("capacity");
                    if let Ok(s) = std::fs::read_to_string(p) {
                        if let Ok(v) = s.trim().parse::<i32>() {
                            return Some(v.clamp(0, 100));
                        }
                    }
                }
            }
        }
        None
    }
    #[cfg(not(target_os = "linux"))]
    {
        None
    }
}

/// Nama file dari path (untuk kartu Shelf).
pub fn shelf_name(path: &str) -> String {
    std::path::Path::new(path)
        .file_name()
        .map(|n| n.to_string_lossy().to_string())
        .unwrap_or_else(|| path.to_string())
}

/// Detail kartu Shelf: ukuran ("N.N MB" / "N.N KB") atau
/// "Unavailable" bila file hilang (spek §9.5).
pub fn shelf_detail(path: &str) -> String {
    match std::fs::metadata(path) {
        Ok(m) => {
            let bytes = m.len();
            if bytes >= 1_000_000 {
                format!("{:.1} MB", bytes as f64 / 1_000_000.0)
            } else {
                format!("{:.1} KB", bytes as f64 / 1_000.0)
            }
        }
        Err(_) => "Unavailable".to_string(),
    }
}

/// Apakah path ini file gambar (thumbnail) — spek §9.5.
pub fn shelf_is_image(path: &str) -> bool {
    let lower = path.to_ascii_lowercase();
    lower.ends_with(".png")
        || lower.ends_with(".jpg")
        || lower.ends_with(".jpeg")
        || lower.ends_with(".webp")
        || lower.ends_with(".bmp")
}

/// Apakah path ini folder.
pub fn shelf_is_folder(path: &str) -> bool {
    std::fs::metadata(path).map(|m| m.is_dir()).unwrap_or(false)
}

use chrono::Timelike;
use chrono::{Datelike, NaiveDate};

/// Nama bulan Indonesia (1 = Januari).
pub fn month_name_id(month: u32) -> &'static str {
    match month {
        1 => "Januari",
        2 => "Februari",
        3 => "Maret",
        4 => "April",
        5 => "Mei",
        6 => "Juni",
        7 => "Juli",
        8 => "Agustus",
        9 => "September",
        10 => "Oktober",
        11 => "November",
        12 => "Desember",
        _ => "",
    }
}

/// Label "Desember 2026".
pub fn month_label(year: i32, month: u32) -> String {
    format!("{} {}", month_name_id(month), year)
}

/// Jumlah hari dalam sebulan (kabisat ikut aturan Gregorian).
pub fn days_in_month(year: i32, month: u32) -> u32 {
    match month {
        1 | 3 | 5 | 7 | 8 | 10 | 12 => 31,
        4 | 6 | 9 | 11 => 30,
        2 => {
            if (year % 4 == 0 && year % 100 != 0) || year % 400 == 0 {
                29
            } else {
                28
            }
        }
        _ => 30,
    }
}

/// Geser bulan sejauh `delta` (untuk tombol ‹ › kalender).
/// Mengembalikan (tahun, bulan) baru.
pub fn shift_month(year: i32, month: u32, delta: i32) -> (i32, u32) {
    let total = (year * 12 + (month as i32 - 1) + delta).max(0);
    ((total / 12), (total % 12 + 1) as u32)
}

// --- Libur nasional + cuti bersama (SKB 3 Menteri) ---
// Disalin dari SelaBar (`src/logic/holidays.rs`) — data offline
// 2025–2027 + tanggal tetap tiap tahun. Bila SKB tahun baru
// keluar, tambah baris di SPECIFIC_HOLIDAYS (bukan logika).
const SPECIFIC_HOLIDAYS: &[(i32, u32, u32, &str, bool)] = &[
    // 2025 (SKB 3 Menteri RI)
    (2025, 1, 27, "Isra Mikraj Nabi Muhammad SAW", false),
    (2025, 1, 28, "Cuti Bersama Tahun Baru Imlek", true),
    (2025, 1, 29, "Tahun Baru Imlek 2576 Kongzili", false),
    (2025, 3, 28, "Cuti Bersama Hari Suci Nyepi", true),
    (2025, 3, 29, "Hari Suci Nyepi 1947 Saka", false),
    (2025, 3, 31, "Hari Raya Idul Fitri 1446 H", false),
    (2025, 4, 1, "Hari Raya Idul Fitri 1446 H", false),
    (2025, 4, 2, "Cuti Bersama Idul Fitri", true),
    (2025, 4, 3, "Cuti Bersama Idul Fitri", true),
    (2025, 4, 4, "Cuti Bersama Idul Fitri", true),
    (2025, 4, 7, "Cuti Bersama Idul Fitri", true),
    (2025, 4, 18, "Wafat Yesus Kristus", false),
    (2025, 4, 20, "Kebangkitan Yesus Kristus (Paskah)", false),
    (2025, 5, 12, "Hari Raya Waisak 2569 BE", false),
    (2025, 5, 13, "Cuti Bersama Hari Raya Waisak", true),
    (2025, 5, 29, "Kenaikan Yesus Kristus", false),
    (2025, 5, 30, "Cuti Bersama Kenaikan Yesus Kristus", true),
    (2025, 6, 6, "Hari Raya Idul Adha 1446 H", false),
    (2025, 6, 9, "Cuti Bersama Idul Adha", true),
    (2025, 6, 27, "Tahun Baru Islam 1447 H", false),
    (2025, 9, 5, "Maulid Nabi Muhammad SAW", false),
    (2025, 12, 26, "Cuti Bersama Kelahiran Yesus Kristus", true),
    // 2026 (SKB 3 Menteri RI)
    (2026, 1, 16, "Isra Mikraj Nabi Muhammad SAW", false),
    (2026, 2, 16, "Cuti Bersama Tahun Baru Imlek", true),
    (2026, 2, 17, "Tahun Baru Imlek 2577 Kongzili", false),
    (2026, 3, 18, "Cuti Bersama Hari Suci Nyepi", true),
    (2026, 3, 19, "Hari Suci Nyepi 1948 Saka", false),
    (2026, 3, 20, "Cuti Bersama Idul Fitri", true),
    (2026, 3, 21, "Hari Raya Idul Fitri 1447 H", false),
    (2026, 3, 22, "Hari Raya Idul Fitri 1447 H", false),
    (2026, 3, 23, "Cuti Bersama Idul Fitri", true),
    (2026, 3, 24, "Cuti Bersama Idul Fitri", true),
    (2026, 4, 3, "Wafat Yesus Kristus", false),
    (2026, 4, 5, "Kebangkitan Yesus Kristus (Paskah)", false),
    (2026, 5, 14, "Kenaikan Yesus Kristus", false),
    (2026, 5, 15, "Cuti Bersama Kenaikan Yesus Kristus", true),
    (2026, 5, 27, "Hari Raya Idul Adha 1447 H", false),
    (2026, 5, 28, "Cuti Bersama Idul Adha", true),
    (2026, 5, 31, "Hari Raya Waisak 2570 BE", false),
    (2026, 6, 16, "Tahun Baru Islam 1448 H", false),
    (2026, 8, 25, "Maulid Nabi Muhammad SAW", false),
    (2026, 12, 24, "Cuti Bersama Kelahiran Yesus Kristus", true),
    // 2027
    (2027, 1, 5, "Isra Mikraj Nabi Muhammad SAW", false),
    (2027, 2, 6, "Tahun Baru Imlek 2578 Kongzili", false),
    (2027, 3, 9, "Hari Suci Nyepi 1949 Saka", false),
    (2027, 3, 10, "Hari Raya Idul Fitri 1448 H", false),
    (2027, 3, 11, "Hari Raya Idul Fitri 1448 H", false),
    (2027, 3, 26, "Wafat Yesus Kristus", false),
    (2027, 3, 28, "Kebangkitan Yesus Kristus (Paskah)", false),
    (2027, 5, 6, "Kenaikan Yesus Kristus", false),
    (2027, 5, 17, "Hari Raya Idul Adha 1448 H", false),
    (2027, 5, 20, "Hari Raya Waisak 2571 BE", false),
    (2027, 6, 6, "Tahun Baru Islam 1449 H", false),
    (2027, 8, 15, "Maulid Nabi Muhammad SAW", false),
    (2027, 12, 26, "Isra Mikraj Nabi Muhammad SAW", false),
];

/// Libur pada satu tanggal: (nama, is_cuti_bersama).
/// None bila hari kerja biasa.
pub fn holiday_for(date: NaiveDate) -> Option<(&'static str, bool)> {
    let (y, m, d) = (date.year(), date.month(), date.day());
    match (m, d) {
        (1, 1) => return Some(("Tahun Baru Masehi", false)),
        (5, 1) => return Some(("Hari Buruh Internasional", false)),
        (6, 1) => return Some(("Hari Lahir Pancasila", false)),
        (8, 17) => return Some(("Hari Kemerdekaan RI", false)),
        (12, 25) => return Some(("Hari Raya Natal", false)),
        _ => {}
    }
    for &(hy, hm, hd, name, is_cuti) in SPECIFIC_HOLIDAYS {
        if hy == y && hm == m && hd == d {
            return Some((name, is_cuti));
        }
    }
    None
}

/// Satu bulan kalender untuk halaman Kalender island.
pub struct CalendarMonth {
    /// "Desember 2026".
    pub label: String,
    /// 42 sel (Senin pertama); 0 = sel kosong.
    pub days: [i32; 42],
    /// Indeks sel hari ini (-1 bila hari ini bukan bulan ini).
    pub today_cell: i32,
    /// Libur nasional / cuti bersama per sel.
    pub holidays: [bool; 42],
    /// Nama libur hari ini (bila hari ini libur).
    pub today_holiday: Option<String>,
}

/// Hitung grid satu bulan (Senin pertama, 6×7 = 42 sel).
/// `today` = tanggal hari ini (untuk penanda sel + libur).
pub fn calendar_month(year: i32, month: u32, today: NaiveDate) -> CalendarMonth {
    let mut days = [0i32; 42];
    let mut holidays = [false; 42];
    let first = NaiveDate::from_ymd_opt(year, month, 1)
        .unwrap_or_else(|| NaiveDate::from_ymd_opt(2026, 1, 1).unwrap());
    // Senin = 0 … Minggu = 6.
    let start_col = first.weekday().num_days_from_monday() as usize;
    let ndays = days_in_month(year, month);
    for d in 1..=ndays {
        let idx = start_col + (d as usize - 1);
        if idx < 42 {
            days[idx] = d as i32;
            if let Some(date) = NaiveDate::from_ymd_opt(year, month, d) {
                holidays[idx] = holiday_for(date).is_some();
            }
        }
    }
    let today_cell = if today.year() == year && today.month() == month {
        let idx = start_col + (today.day() as usize - 1);
        if idx < 42 {
            idx as i32
        } else {
            -1
        }
    } else {
        -1
    };
    let today_holiday = if today_cell >= 0 {
        holiday_for(today).map(|(name, is_cuti)| {
            if is_cuti {
                format!("Cuti bersama: {}", name)
            } else {
                format!("Libur: {}", name)
            }
        })
    } else {
        None
    };
    CalendarMonth {
        label: month_label(year, month),
        days,
        today_cell,
        holidays,
        today_holiday,
    }
}

/// Agenda hari ini: libur (bila ada) + tugas Todo yang belum
/// selesai (maks 5, supaya muat di panel). Kosong = tidak ada
/// agenda (UI menampilkan "Tidak ada agenda hari ini.").
pub fn calendar_agenda(todos: &[TodoItem], today: NaiveDate) -> Vec<String> {
    let mut out: Vec<String> = Vec::new();
    if let Some((name, is_cuti)) = holiday_for(today) {
        if is_cuti {
            out.push(format!("Cuti bersama: {}", name));
        } else {
            out.push(format!("Libur: {}", name));
        }
    }
    for t in todos.iter().filter(|t| !t.done).take(5) {
        out.push(format!("• {}", t.text));
    }
    out
}

#[cfg(test)]
mod notch_state_tests {
    use super::*;

    #[test]
    fn focus_countdown_and_finish() {
        let mut f = FocusState::new();
        assert_eq!(f.total(), 1500);
        assert_eq!(f.label(), "Focus time");
        // Mode break → 300 dtk.
        f.set_mode("break");
        assert_eq!(f.total(), 300);
        assert_eq!(f.label(), "Short break");
        f.set_mode("focus");
        assert_eq!(f.total(), 1500);
        // Start lalu pause menyimpan sisa.
        f.start_pause();
        assert!(f.running);
        f.start_pause();
        assert!(!f.running);
        assert_eq!(f.remaining, 1500);
        // Reset.
        f.reset();
        assert_eq!(f.remaining, 1500);
        assert!(!f.finished);
    }

    #[test]
    fn focus_tick_finishes_at_deadline() {
        let mut f = FocusState::new();
        f.remaining = 60;
        f.start_pause();
        // Paksa deadline ke masa lalu (simulasi waktu habis) →
        // tick selesai.
        f.deadline = Some(Instant::now() - std::time::Duration::from_secs(5));
        assert!(f.tick());
        assert!(f.finished);
        assert_eq!(f.label(), "Session complete");
        assert_eq!(f.remaining_now(), 0);
        // Tick berikutnya tidak mengulang "selesai".
        assert!(!f.tick());
    }

    #[test]
    fn water_chart_last10_wraps_midnight() {
        let mut w = WaterState::default();
        w.hours[23] = 250;
        w.hours[0] = 500;
        let chart = w.chart_last10();
        assert_eq!(chart.len(), 10);
        // Chart berisi 10 nilai dari hours (tidak panik).
        assert!(chart.iter().all(|v| *v >= 0));
    }

    #[test]
    fn water_pct_clamped() {
        let mut w = WaterState::default();
        w.today_ml = 2500;
        assert_eq!(w.pct(), 100);
        w.today_ml = 1000;
        assert_eq!(w.pct(), 50);
    }

    #[test]
    fn todo_done_count() {
        let mut t = TodoState::default();
        t.items.push(TodoItem::new("a".into()));
        t.items.push(TodoItem { text: "b".into(), done: true });
        assert_eq!(t.done_count(), 1);
    }

    #[test]
    fn shelf_add_dedups_case_insensitive() {
        let mut s = ShelfState::default();
        s.add("/tmp/Beach.jpg".to_string());
        s.add("/tmp/beach.jpg".to_string());
        assert_eq!(s.paths.len(), 1);
        s.add("/tmp/Lain.png".to_string());
        assert_eq!(s.paths.len(), 2);
        s.remove(0);
        assert_eq!(s.paths.len(), 1);
    }

    #[test]
    fn shelf_detail_formats() {
        assert_eq!(shelf_detail("/definitely/not/here.txt"), "Unavailable");
        assert!(shelf_is_image("foto.JPG"));
        assert!(!shelf_is_image("doc.pdf"));
        assert_eq!(shelf_name("/a/b/cantik.png"), "cantik.png");
    }

    #[test]
    fn clock_and_date_format() {
        let (clock, date) = clock_and_date();
        assert_eq!(clock.len(), 5);
        assert_eq!(clock.as_bytes()[2], b':');
        assert!(!date.is_empty());
    }

    #[test]
    fn calendar_dec_2026_grid() {
        // 1 Des 2026 = Selasa (kolom ke-2, Senin pertama).
        let today = NaiveDate::from_ymd_opt(2026, 12, 4).unwrap();
        let cal = calendar_month(2026, 12, today);
        assert_eq!(cal.label, "Desember 2026");
        assert_eq!(cal.days[0], 0);
        assert_eq!(cal.days[1], 1);
        assert_eq!(cal.days[31], 31);
        assert_eq!(cal.days[32], 0);
        // 4 Des = sel ke-5 (kolom 1 + 3).
        assert_eq!(cal.today_cell, 4);
        // 25 Des = Natal (sel 1+24=25); 24 Des = cuti bersama.
        assert!(cal.holidays[25]);
        assert!(cal.holidays[24]);
        assert!(!cal.holidays[4]);
        assert!(cal.today_holiday.is_none());
        let natal = calendar_month(2026, 12, NaiveDate::from_ymd_opt(2026, 12, 25).unwrap());
        assert_eq!(natal.today_cell, 25);
        assert_eq!(natal.today_holiday.as_deref(), Some("Libur: Hari Raya Natal"));
    }

    #[test]
    fn calendar_other_month_has_no_today() {
        let today = NaiveDate::from_ymd_opt(2026, 12, 4).unwrap();
        let cal = calendar_month(2027, 1, today);
        assert_eq!(cal.today_cell, -1);
        assert_eq!(cal.label, "Januari 2027");
        // 1 Jan 2027 = Jumat (kolom ke-5).
        assert_eq!(cal.days[4], 1);
        assert!(cal.holidays[4]); // Tahun Baru Masehi
    }

    #[test]
    fn calendar_agenda_holiday_and_todos() {
        let natal = NaiveDate::from_ymd_opt(2026, 12, 25).unwrap();
        let todos = vec![
            TodoItem::new("Beli kado".into()),
            TodoItem { text: "Selesai".into(), done: true },
        ];
        let agenda = calendar_agenda(&todos, natal);
        assert_eq!(agenda.len(), 2);
        assert_eq!(agenda[0], "Libur: Hari Raya Natal");
        assert_eq!(agenda[1], "• Beli kado");
        let biasa = NaiveDate::from_ymd_opt(2026, 12, 4).unwrap();
        let agenda2 = calendar_agenda(&todos, biasa);
        assert_eq!(agenda2, vec!["• Beli kado".to_string()]);
        assert!(calendar_agenda(&[], biasa).is_empty());
    }

    #[test]
    fn shift_month_wraps_year() {
        assert_eq!(shift_month(2026, 12, 1), (2027, 1));
        assert_eq!(shift_month(2026, 1, -1), (2025, 12));
        assert_eq!(shift_month(2026, 12, -1), (2026, 11));
        assert_eq!(days_in_month(2026, 2), 28);
        assert_eq!(days_in_month(2024, 2), 29);
        assert_eq!(days_in_month(2026, 12), 31);
    }
}
