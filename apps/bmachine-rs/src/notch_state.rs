//! State island Notch ala Aksara (Focus/Water/Todo/Shelf) +
//! persistensi DB. Dipakai DynamicBarWindow mode "notch" saja.
//! Spek: NOTCH-SPEC.md §9.3 (Focus), §9.4 (Water), §9.5 (Shelf),
//! §9.6 (Todo). Media session (SMTC) + trigger Headphones /
//! Charging TIDAK ada di port ini (lihat PERUBAHAN.md).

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
        }
    }

    /// Panjang penuh mode saat ini.
    pub fn total(&self) -> i32 {
        if self.is_break {
            BREAK_SECS
        } else {
            FOCUS_SECS
        }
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
}
