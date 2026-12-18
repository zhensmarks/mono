use rusqlite::{Connection, Result, params};
use std::fs;
use std::path::{Path, PathBuf};

/// Kupas satu lapis kutip JSON dari nilai string DB (lihat
/// `DatabaseService::get`): `"abc"` → `abc`, `abc` → `abc`,
/// `{"a":1}` / `[1,2]` / `60` / `true` → apa adanya.
pub fn unquote_db_string(raw: &str) -> String {
    let t = raw.trim();
    if t.len() >= 2 && t.starts_with('"') && t.ends_with('"') {
        if let Ok(inner) = serde_json::from_str::<String>(t) {
            return inner;
        }
        // Nilai ber-quote yang BUKAN JSON valid: C#/port lama menyimpan path
        // Windows apa adanya ("C:\bm\out\"), sehingga escape seperti \o
        // ilegal dan serde menolak. Dulu nilai mentah (lengkap dengan tanda
        // kutip) dipakai sebagai path → folder OUTPUT selalu dianggap tidak
        // ada ("(pending)") walau foldernya betul-betul ada. Buang kutip
        // pembungkus lalu kembalikan escape ganda ke satu karakter.
        let inner = &t[1..t.len() - 1];
        return inner.replace("\\\\", "\\").replace("\\\"", "\"");
    }
    raw.to_string()
}

pub struct DatabaseService {
    conn: Connection,
    #[allow(dead_code)]
    pub database_path: PathBuf,
}

/// Folder data port Rust — DIPISAH dari C# (keputusan abeng 1 Des 2026,
/// 08:14–08:15): C# tetap `%APPDATA%\BMachine`, port Rust
/// `%APPDATA%\BMachine-Rust`. Nama file (`BMachine.db`) dan format
/// (KeyValueStore) SAMA — hanya lokasinya beda, supaya pengaturan di
/// satu aplikasi tidak mengubah aplikasi lain.
pub fn rust_app_data_dir() -> PathBuf {
    let app_data = std::env::var("APPDATA").unwrap_or_else(|_| ".".to_string());
    Path::new(&app_data).join("BMachine-Rust")
}

/// Path database C# (`%APPDATA%\BMachine\BMachine.db`) — HANYA dibaca
/// sekali saat seed pertama (lihat `seed_from_csharp`). Port TIDAK
/// PERNAH menulis ke file ini.
pub fn csharp_db_path() -> PathBuf {
    let app_data = std::env::var("APPDATA").unwrap_or_else(|_| ".".to_string());
    Path::new(&app_data).join("BMachine").join("BMachine.db")
}

/// Seed SEKALI dari instalasi C# ke folder Rust: DB + file pendamping
/// milik port yang sudah ada di folder lama. Kedua path eksplisit
/// (bukan baca env di dalam) supaya bisa dites tanpa ubah APPDATA.
/// Dipanggil `init()` hanya bila `BMachine-Rust/BMachine.db` belum
/// ada; tidak pernah menimpa DB Rust yang sudah ada, dan tidak pernah
/// menulis apa pun ke folder C#. Semua kegagalan bersifat best-effort
/// (dicatat ke stderr, lalu mulai dari DB kosong) — seed yang gagal
/// tidak boleh menggagalkan startup aplikasi.
fn seed_from_csharp(rust_dir: &Path, csharp_db: &Path) {
    let _ = fs::create_dir_all(rust_dir);
    let dest = rust_dir.join("BMachine.db");
    if dest.exists() {
        return; // sudah pernah di-seed / sudah ada → jangan timpa
    }
    if !csharp_db.exists() {
        return;
    }
    // Validasi dulu: harus SQLite + tabel KeyValueStore (bila file
    // C# rusak/bukan DB BMachine, mulai dari kosong saja).
    if let Err(e) = DatabaseService::validate_bmachine_db(csharp_db) {
        eprintln!("Seed DB dari C# dilewati: {}", e);
        return;
    }
    // VACUUM INTO = salinan konsisten (snapshot) meski C# sedang
    // jalan dan WAL-nya belum di-checkpoint; salin file mentah bisa
    // kehilangan tulisan yang masih di -wal. Sumber dibuka read-only.
    let seeded = (|| -> std::result::Result<(), String> {
        let src = Connection::open_with_flags(
            &csharp_db,
            rusqlite::OpenFlags::SQLITE_OPEN_READ_ONLY,
        )
        .map_err(|e| format!("tidak bisa membuka DB C#: {}", e))?;
        let _ = src.execute_batch("PRAGMA busy_timeout=15000;");
        src.execute(
            "VACUUM INTO ?1",
            params![dest.to_string_lossy().to_string()],
        )
        .map_err(|e| format!("VACUUM INTO gagal: {}", e))?;
        Ok(())
    })();
    match seeded {
        Ok(()) => {
            eprintln!(
                "Seed DB: menyalin database C# ke {} (sekali saja)",
                dest.display()
            );
        }
        Err(e) => {
            // Fallback: salin file mentah (terbaik yang bisa dilakukan
            // bila VACUUM INTO ditolak — mis. DB C# terkunci). Bila
            // ini pun gagal, mulai dari DB kosong.
            eprintln!("Seed DB via VACUUM INTO gagal ({}); coba salin file", e);
            if fs::copy(&csharp_db, &dest).is_err() {
                eprintln!("Seed DB gagal — mulai dari database kosong");
                return;
            }
        }
    }
    // File pendamping (best-effort, hanya bila tujuan belum ada):
    // - avatar: salin file yang dirujuk kunci `User.Avatar`
    //   (`custom:<path>`), lalu arahkan kunci itu ke salinan baru
    //   supaya avatar tidak terus menunjuk folder C#.
    // - `mantra-nama-settings.json`: pengaturan Toolbox.
    // - `Pets/`: data PetDex milik port.
    // TIDAK disalin: `applied_hot_version.txt` (versi hot-update C#
    // dan Rust berbeda jalurnya — marker tiap aplikasi harus mulai
    // dari kosong di foldernya sendiri) dan `bmachine_log.txt`
    // (log lama tidak perlu dibawa).
    let old_dir = csharp_db
        .parent()
        .map(|p| p.to_path_buf())
        .unwrap_or_else(|| PathBuf::from("."));
    if let Ok(conn) = Connection::open(&dest) {
        let avatar_key: Option<String> = conn
            .query_row(
                "SELECT Value FROM KeyValueStore WHERE Key = 'User.Avatar'",
                [],
                |row| row.get(0),
            )
            .ok()
            .map(|v: String| unquote_db_string(&v));
        if let Some(val) = avatar_key {
            if let Some(old_path) = val.strip_prefix("custom:") {
                let old_path = Path::new(old_path);
                if old_path.starts_with(&old_dir) {
                    if let Some(name) = old_path.file_name() {
                        let new_path = rust_dir.join(name);
                        if !new_path.exists() && fs::copy(old_path, &new_path).is_ok() {
                            let _ = conn.execute(
                                "UPDATE KeyValueStore SET Value = ?1 WHERE Key = 'User.Avatar'",
                                params![format!("custom:{}", new_path.display())],
                            );
                        }
                    }
                }
            }
        }
    }
    let mantra_src = old_dir.join("mantra-nama-settings.json");
    let mantra_dst = rust_dir.join("mantra-nama-settings.json");
    if mantra_src.exists() && !mantra_dst.exists() {
        let _ = fs::copy(&mantra_src, &mantra_dst);
    }
    let pets_src = old_dir.join("Pets");
    let pets_dst = rust_dir.join("Pets");
    if pets_src.is_dir() && !pets_dst.exists() {
        copy_dir_recursive(&pets_src, &pets_dst);
    }
}

/// Salin direktori secara rekursif (best-effort: file yang gagal
/// disalin dilewati, sisanya tetap disalin).
fn copy_dir_recursive(src: &Path, dst: &Path) {
    let Ok(entries) = fs::read_dir(src) else {
        return;
    };
    let _ = fs::create_dir_all(dst);
    for entry in entries.flatten() {
        let from = entry.path();
        let to = dst.join(entry.file_name());
        if from.is_dir() {
            copy_dir_recursive(&from, &to);
        } else {
            let _ = fs::copy(&from, &to);
        }
    }
}

impl DatabaseService {
    pub fn init() -> Result<Self> {
        let dir = rust_app_data_dir();
        let _ = fs::create_dir_all(&dir);
        let db_path = dir.join("BMachine.db");

        // Seed SEKALI dari DB C# (keputusan abeng 1 Des 2026, 08:14–
        // 08:15): bila DB Rust belum ada tapi DB C# ada, salin isinya
        // supaya Trello, path master, dan semua pengaturan lama kebawa
        // tanpa setting ulang. Sesudah seed, kedua DB sepenuhnya
        // independen — tulis di Rust tidak pernah menyentuh file C#,
        // dan sebaliknya. DB Rust yang sudah ada TIDAK PERNAH ditimpa.
        if !db_path.exists() {
            seed_from_csharp(&dir, &csharp_db_path());
        }

        let conn = Connection::open(&db_path)?;

        // WAL mode & timeout 15s persis DatabaseService.cs
        let _ = conn.execute_batch("PRAGMA journal_mode=WAL; PRAGMA busy_timeout=15000;");

        create_tables(&conn)?;

        Ok(Self {
            conn,
            database_path: db_path,
        })
    }

    pub fn open_at(db_path: PathBuf) -> Result<Self> {
        if let Some(parent) = db_path.parent() {
            let _ = fs::create_dir_all(parent);
        }
        let conn = Connection::open(&db_path)?;
        let _ = conn.execute_batch("PRAGMA journal_mode=WAL; PRAGMA busy_timeout=15000;");
        create_tables(&conn)?;
        Ok(Self {
            conn,
            database_path: db_path,
        })
    }

    /// Baca nilai mentah satu kunci (apa adanya di kolom Value —
    /// dipakai bila pemanggil memang butuh JSON mentahnya, mis.
    /// `keys_with_prefix` / debug). Untuk nilai string biasa pakai
    /// `get` (yang mengupas kutip JSON gaya C#).
    pub fn get_raw(&self, key: &str) -> Option<String> {
        let mut stmt = self
            .conn
            .prepare("SELECT Value FROM KeyValueStore WHERE Key = ?1")
            .ok()?;
        let val: Result<String> = stmt.query_row(params![key], |row| row.get(0));
        val.ok()
    }

    /// Baca nilai string satu kunci.
    ///
    /// C# menyimpan SEMUA nilai lewat `JsonSerializer.Serialize`
    /// (`DatabaseService.SetAsync`) — string tersimpan dikutip JSON,
    /// mis. `Trello.EditingListId` = `"68180ea016681efa4f5063c5"`,
    /// `Configs.Master.LocalOutput` = `"D:\\#GAWENA\\"`, `User.Name`
    /// = `"ABENG"`. Port sendiri menulis polos (`set` tanpa kutip).
    /// Fungsi ini mengupas SATU lapis kutip JSON bila ada, supaya
    /// pemanggil selalu dapat string polos apa pun penulisnya
    /// (ditemukan 28 Nov 2026: port memakai nilai mentah → URL
    /// Trello `/lists/"68180..."/cards` 404, `LocalOutput` +
    /// `Google.CredsPath` + path UNC Explorer tidak ketemu,
    /// `Trello.IsConnected` = `"True"` dibaca false).
    /// Bukan string JSON (angka/bool polos, objek/array JSON) →
    /// dikembalikan apa adanya.
    pub fn get(&self, key: &str) -> Option<String> {
        self.get_raw(key).map(|v| unquote_db_string(&v))
    }

    pub fn set(&mut self, key: &str, value: &str, val_type: &str) -> Result<()> {
        self.conn.execute(
            "INSERT INTO KeyValueStore (Key, Value, Type, UpdatedAt)
             VALUES (?1, ?2, ?3, CURRENT_TIMESTAMP)
             ON CONFLICT(Key) DO UPDATE SET Value = ?2, Type = ?3, UpdatedAt = CURRENT_TIMESTAMP",
            params![key, value, val_type],
        )?;
        Ok(())
    }

    /// Hapus satu kunci (mis. override view per-folder Explorer saat
    /// "This Folder Only" dimatikan — C# `DeleteAsync`).
    pub fn delete(&mut self, key: &str) -> Result<()> {
        self.conn
            .execute("DELETE FROM KeyValueStore WHERE Key = ?1", params![key])?;
        Ok(())
    }

    /// Semua pasangan (Key, Value) yang kuncinya berawalan `prefix`
    /// (trello2, item 3: muat override deskripsi
    /// `Trello.DescOverride.*` saat startup ke `edited_descs`).
    /// Urutan kunci naik; prefix dicocokkan persis (bukan LIKE).
    pub fn keys_with_prefix(&self, prefix: &str) -> Vec<(String, String)> {
        let mut stmt = match self.conn.prepare(
            "SELECT Key, Value FROM KeyValueStore WHERE substr(Key, 1, length(?1)) = ?1 ORDER BY Key",
        ) {
            Ok(s) => s,
            Err(_) => return Vec::new(),
        };
        let rows = stmt.query_map(params![prefix], |row| {
            Ok((row.get::<_, String>(0)?, row.get::<_, String>(1)?))
        });
        match rows {
            Ok(mapped) => mapped.filter_map(|r| r.ok()).collect(),
            Err(_) => Vec::new(),
        }
    }

    /// Catat satu aktivitas (mis. laporan bug dari ReportBugDialog).
    pub fn insert_activity(
        &mut self,
        user_id: &str,
        act_type: &str,
        title: &str,
        description: &str,
    ) -> Result<()> {
        self.conn.execute(
            "INSERT INTO Activities (UserId, Type, Title, Description) VALUES (?1, ?2, ?3, ?4)",
            params![user_id, act_type, title, description],
        )?;
        Ok(())
    }

    /// Salin konsisten DB aktif ke file tujuan (VACUUM INTO — aman
    /// meski koneksi sedang terbuka; gagal bila file tujuan sudah ada).
    /// Folder induk dibuat dulu bila belum ada.
    pub fn backup_to(&self, dest: &Path) -> Result<()> {
        if let Some(parent) = dest.parent() {
            if !parent.as_os_str().is_empty() {
                let _ = fs::create_dir_all(parent);
            }
        }
        self.conn.execute(
            "VACUUM INTO ?1",
            params![dest.to_string_lossy().to_string()],
        )?;
        Ok(())
    }

    /// Validasi file import: harus file SQLite yang punya tabel
    /// KeyValueStore (database BMachine). Pesan error berbahasa
    /// Indonesia yang jelas — bukan pesan mentah rusqlite.
    pub fn validate_bmachine_db(path: &Path) -> std::result::Result<(), String> {
        let mut f = fs::File::open(path)
            .map_err(|e| format!("File bukan database BMachine/BmaSlint yang valid (tidak bisa dibuka: {})", e))?;
        use std::io::Read;
        let mut header = [0u8; 16];
        f.read_exact(&mut header).map_err(|_| {
            "File bukan database BMachine/BmaSlint yang valid (bukan file SQLite)".to_string()
        })?;
        if &header != b"SQLite format 3\0" {
            return Err(
                "File bukan database BMachine/BmaSlint yang valid (bukan file SQLite)".to_string(),
            );
        }
        let src = Connection::open_with_flags(
            path,
            rusqlite::OpenFlags::SQLITE_OPEN_READ_ONLY,
        )
        .map_err(|e| format!("File bukan database BMachine/BmaSlint yang valid (tidak bisa dibuka: {})", e))?;
        let has_table: bool = src
            .query_row(
                "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='KeyValueStore'",
                [],
                |row| row.get::<_, i64>(0),
            )
            .map(|n| n > 0)
            .unwrap_or(false);
        if !has_table {
            return Err(
                "File bukan database BMachine/BmaSlint yang valid (tabel KeyValueStore tidak ditemukan)"
                    .to_string(),
            );
        }
        Ok(())
    }

    /// Salin semua baris KeyValueStore dari file DB lain (dibuka
    /// read-only) ke DB aktif, dalam SATU transaksi (semua-atau-
    /// tidak-sama-sekali). File divalidasi dulu. Mengembalikan jumlah
    /// baris disalin. Bila ada baris yang gagal dibaca/ditulis,
    /// transaksi di-rollback dan DB aktif tetap utuh.
    pub fn import_key_values(&mut self, path: &Path) -> std::result::Result<usize, String> {
        Self::validate_bmachine_db(path)?;
        let src = Connection::open_with_flags(
            path,
            rusqlite::OpenFlags::SQLITE_OPEN_READ_ONLY,
        )
        .map_err(|e| format!("Gagal membuka file import: {}", e))?;
        let mut stmt = src
            .prepare("SELECT Key, Value, Type FROM KeyValueStore")
            .map_err(|e| format!("Gagal membaca file import: {}", e))?;
        let rows: Vec<(String, String, String)> = stmt
            .query_map([], |row| Ok((row.get(0)?, row.get(1)?, row.get(2)?)))
            .map_err(|e| format!("Gagal membaca file import: {}", e))?
            .collect::<Result<Vec<_>, _>>()
            .map_err(|e| format!("Gagal membaca file import: {}", e))?;
        let count = rows.len();
        let tx = self
            .conn
            .transaction()
            .map_err(|e| format!("Gagal memulai import: {}", e))?;
        for (k, v, t) in &rows {
            tx.execute(
                "INSERT INTO KeyValueStore (Key, Value, Type, UpdatedAt)
                 VALUES (?1, ?2, ?3, CURRENT_TIMESTAMP)
                 ON CONFLICT(Key) DO UPDATE SET Value = ?2, Type = ?3, UpdatedAt = CURRENT_TIMESTAMP",
                params![k, v, t],
            )
            .map_err(|e| format!("Gagal mengimpor pengaturan: {}", e))?;
        }
        tx.commit()
            .map_err(|e| format!("Gagal menyelesaikan import: {}", e))?;
        Ok(count)
    }

    /// Import database lengkap: validasi → backup DB aktif dulu
    /// (file .bak bertimestamp di samping DB aktif) → import dalam
    /// satu transaksi. Bila import gagal, DB aktif tetap utuh dan
    /// file .bak bisa dipakai memulihkan manual.
    pub fn import_database(&mut self, path: &Path) -> std::result::Result<ImportReport, String> {
        Self::validate_bmachine_db(path)?;
        let dir = self
            .database_path
            .parent()
            .map(|p| p.to_path_buf())
            .unwrap_or_else(|| PathBuf::from("."));
        let stamp = chrono::Local::now().format("%Y%m%d-%H%M%S");
        let bak = unique_path(
            &dir,
            format!("BMachine-sebelum-import-{}.bak", stamp),
        );
        self.backup_to(&bak)
            .map_err(|e| format!("Gagal mencadangkan database aktif sebelum import: {}", e))?;
        let n = self.import_key_values(path)?;
        Ok(ImportReport {
            imported: n,
            backup_path: bak,
        })
    }
}

/// Hasil import_database: jumlah pengaturan dipulihkan + lokasi file
/// cadangan DB aktif sebelum import.
#[derive(Debug)]
pub struct ImportReport {
    pub imported: usize,
    pub backup_path: PathBuf,
}

/// Nama file unik di dalam `dir`: bila sudah ada, tambah -2, -3, ...
/// (VACUUM INTO gagal bila file tujuan sudah ada).
pub fn unique_path(dir: &Path, file_name: String) -> PathBuf {
    let candidate = dir.join(&file_name);
    if !candidate.exists() {
        return candidate;
    }
    let (stem, ext) = match file_name.rfind('.') {
        Some(i) if i > 0 => (file_name[..i].to_string(), file_name[i..].to_string()),
        _ => (file_name.clone(), String::new()),
    };
    let mut n = 2;
    loop {
        let candidate = dir.join(format!("{}-{}{}", stem, n, ext));
        if !candidate.exists() {
            return candidate;
        }
        n += 1;
    }
}

fn create_tables(conn: &Connection) -> Result<()> {
    conn.execute_batch(
        "CREATE TABLE IF NOT EXISTS KeyValueStore (
            Key TEXT PRIMARY KEY,
            Value TEXT NOT NULL,
            Type TEXT NOT NULL,
            UpdatedAt TEXT DEFAULT CURRENT_TIMESTAMP
        );
        CREATE TABLE IF NOT EXISTS Activities (
            Id INTEGER PRIMARY KEY AUTOINCREMENT,
            UserId TEXT,
            Type TEXT,
            Title TEXT,
            Description TEXT,
            CreatedAt TEXT DEFAULT CURRENT_TIMESTAMP
        );",
    )
}

#[cfg(test)]
mod tests {
    #[test]
    fn unquote_db_string_handles_json_and_raw_quoted_paths() {
        // Nilai DB yang ber-quote tapi BUKAN JSON valid (kasus nyata
        // Configs.Master.LocalOutput) dulu dipakai mentah sebagai path,
        // jadi folder OUTPUT selalu dianggap tidak ada → "(pending)".
        let q = '"';
        let bs = '\\';
        let plain = format!("C:{bs}bm{bs}out");
        let json = format!("{q}C:{bs}{bs}bm{bs}{bs}out{q}");
        let raw_quoted = format!("{q}{plain}{q}");
        assert_eq!(unquote_db_string(&json), plain);
        assert_eq!(unquote_db_string(&raw_quoted), plain);
        assert_eq!(unquote_db_string(&plain), plain);
        assert_eq!(unquote_db_string(""), "");
    }

    use super::*;

    fn test_dir(name: &str) -> PathBuf {
        let dir = std::env::temp_dir()
            .join(format!("bmachine-db-test-{}-{}", name, std::process::id()));
        let _ = fs::create_dir_all(&dir);
        dir
    }

    fn open_test_db(path: &Path) -> DatabaseService {
        let _ = fs::remove_file(path);
        let conn = Connection::open(path).unwrap();
        create_tables(&conn).unwrap();
        DatabaseService {
            conn,
            database_path: path.to_path_buf(),
        }
    }

    fn open_existing_db(path: &Path) -> DatabaseService {
        let conn = Connection::open(path).unwrap();
        create_tables(&conn).unwrap();
        DatabaseService {
            conn,
            database_path: path.to_path_buf(),
        }
    }

    /// Lokasi database ASLI abeng (hanya untuk tes lokal; file asli
    /// TIDAK PERNAH ditulis — tes selalu bekerja pada salinan di temp).
    fn real_db_source() -> Option<PathBuf> {
        let home = std::env::var("HOME").ok()?;
        let p = PathBuf::from(home)
            .join("workspace/user/files/BMachine.db");
        if p.exists() {
            Some(p)
        } else {
            None
        }
    }

    #[test]
    fn keys_with_prefix_returns_matching_pairs() {
        let dir = test_dir("prefix");
        let mut db = open_test_db(&dir.join("live.db"));
        db.set("Trello.DescOverride.47276395", "desc satu", "String")
            .unwrap();
        db.set("Trello.DescOverride.48328499", "desc dua", "String")
            .unwrap();
        db.set("Trello.ApiKey", "bukan-override", "String").unwrap();
        db.set("Trello.DescOverrideX", "prefix mirip tapi beda", "String")
            .unwrap();
        let rows = db.keys_with_prefix("Trello.DescOverride.");
        assert_eq!(rows.len(), 2, "hanya 2 kunci berawalan persis: {:?}", rows);
        assert_eq!(rows[0].0, "Trello.DescOverride.47276395");
        assert_eq!(rows[0].1, "desc satu");
        assert_eq!(rows[1].0, "Trello.DescOverride.48328499");
        // Prefix lain tidak ikut.
        assert!(db.keys_with_prefix("Tidak.Ada.").is_empty());
        let _ = fs::remove_dir_all(&dir);
    }

    #[test]
    fn get_unquotes_csharp_json_strings() {
        // DB asli C#: semua string dikutip JSON. Port: polos. get()
        // harus mengembalikan string polos untuk keduanya.
        let dir = test_dir("unquote");
        let mut db = open_test_db(&dir.join("live.db"));
        // Simulasi tulisan C# (JsonSerializer.Serialize).
        db.conn
            .execute(
                "INSERT INTO KeyValueStore (Key, Value, Type) VALUES (?1, ?2, 'System.String')",
                params!["Trello.EditingListId", "\"68180ea016681efa4f5063c5\""],
            )
            .unwrap();
        db.conn
            .execute(
                "INSERT INTO KeyValueStore (Key, Value, Type) VALUES (?1, ?2, 'System.String')",
                params!["Configs.Master.LocalOutput", "\"D:\\\\#GAWENA\\\\\""],
            )
            .unwrap();
        db.conn
            .execute(
                "INSERT INTO KeyValueStore (Key, Value, Type) VALUES (?1, ?2, 'System.String')",
                params!["Trello.IsConnected", "\"True\""],
            )
            .unwrap();
        // Tulisan port (polos) tetap terbaca.
        db.set("User.Name", "ABENG", "String").unwrap();
        db.set("Configs.Window.Width", "960", "String").unwrap();
        db.set("Doc.Tabs", "[{\"a\":1}]", "String").unwrap();

        assert_eq!(
            db.get("Trello.EditingListId").as_deref(),
            Some("68180ea016681efa4f5063c5")
        );
        assert_eq!(
            db.get("Configs.Master.LocalOutput").as_deref(),
            Some("D:\\#GAWENA\\")
        );
        assert_eq!(db.get("Trello.IsConnected").as_deref(), Some("True"));
        assert_eq!(db.get("User.Name").as_deref(), Some("ABENG"));
        assert_eq!(db.get("Configs.Window.Width").as_deref(), Some("960"));
        assert_eq!(db.get("Doc.Tabs").as_deref(), Some("[{\"a\":1}]"));
        // get_raw tetap mengembalikan apa adanya.
        assert_eq!(
            db.get_raw("Trello.EditingListId").as_deref(),
            Some("\"68180ea016681efa4f5063c5\"")
        );
        assert_eq!(unquote_db_string("\"a\\\"b\""), "a\"b");
        assert_eq!(unquote_db_string("polos"), "polos");
        assert_eq!(unquote_db_string(""), "");
        let _ = fs::remove_dir_all(&dir);
    }

    #[test]
    fn backup_and_import_roundtrip() {
        let dir = test_dir("roundtrip");
        let mut src = open_test_db(&dir.join("src.db"));
        src.set("Test.Key", "hello", "String").unwrap();
        src.insert_activity("abeng", "BugReport", "Judul tes", "Detail tes")
            .unwrap();
        let backup_path = dir.join("backup.db");
        let _ = fs::remove_file(&backup_path);
        src.backup_to(&backup_path).unwrap();
        assert!(backup_path.exists());

        let mut dst = open_test_db(&dir.join("dst.db"));
        let n = dst.import_key_values(&backup_path).unwrap();
        assert_eq!(n, 1);
        assert_eq!(dst.get("Test.Key").as_deref(), Some("hello"));
        let _ = fs::remove_dir_all(&dir);
    }

    #[test]
    fn validate_rejects_non_database() {
        let dir = test_dir("validate");
        // File teks berekstensi .db
        let txt = dir.join("bukan.db");
        fs::write(&txt, "ini bukan database, hanya teks biasa").unwrap();
        let err = DatabaseService::validate_bmachine_db(&txt).unwrap_err();
        assert!(
            err.contains("bukan database BMachine/BmaSlint yang valid"),
            "pesan tak jelas: {}",
            err
        );
        // File kosong
        let empty = dir.join("kosong.db");
        fs::write(&empty, b"").unwrap();
        assert!(DatabaseService::validate_bmachine_db(&empty).is_err());
        // SQLite valid tapi tanpa tabel KeyValueStore
        let nodb = dir.join("tanpa-kvs.db");
        let conn = Connection::open(&nodb).unwrap();
        conn.execute_batch("CREATE TABLE Activities (Id INTEGER PRIMARY KEY);")
            .unwrap();
        drop(conn);
        let err = DatabaseService::validate_bmachine_db(&nodb).unwrap_err();
        assert!(
            err.contains("KeyValueStore"),
            "pesan tak jelas: {}",
            err
        );
        let _ = fs::remove_dir_all(&dir);
    }

    #[test]
    fn unique_path_appends_counter() {
        let dir = test_dir("unique");
        let first = unique_path(&dir, "BMachine-backup-20261127-120000.db".to_string());
        assert_eq!(first.file_name().unwrap(), "BMachine-backup-20261127-120000.db");
        fs::write(&first, b"x").unwrap();
        let second = unique_path(&dir, "BMachine-backup-20261127-120000.db".to_string());
        assert_eq!(
            second.file_name().unwrap(),
            "BMachine-backup-20261127-120000-2.db"
        );
        fs::write(&second, b"x").unwrap();
        let third = unique_path(&dir, "BMachine-backup-20261127-120000.db".to_string());
        assert_eq!(
            third.file_name().unwrap(),
            "BMachine-backup-20261127-120000-3.db"
        );
        let _ = fs::remove_dir_all(&dir);
    }

    #[test]
    fn import_is_all_or_nothing_and_backs_up_first() {
        let dir = test_dir("atomic");
        // DB aktif berisi 1 pengaturan yang harus selamat.
        let mut live = open_test_db(&dir.join("live.db"));
        live.set("Tetap.Ada", "jangan-hilang", "String").unwrap();

        // File import VALID (SQLite + tabel KeyValueStore) tapi berisi
        // 1 baris baik + 1 baris rusak (Key NULL) → import harus gagal
        // total, tanpa satu baris pun tertulis ke DB aktif.
        let bad = dir.join("rusak.db");
        let conn = Connection::open(&bad).unwrap();
        create_tables(&conn).unwrap();
        conn.execute(
            "INSERT INTO KeyValueStore (Key, Value, Type) VALUES ('Baik', 'v', 'String')",
            [],
        )
        .unwrap();
        conn.execute(
            "INSERT INTO KeyValueStore (Key, Value, Type) VALUES (NULL, 'v', 'String')",
            [],
        )
        .unwrap();
        drop(conn);

        let err = live.import_database(&bad).unwrap_err();
        assert!(!err.is_empty(), "import rusak harus mengembalikan error");
        // DB aktif utuh: pengaturan lama ada, baris baik TIDAK ikut masuk.
        assert_eq!(live.get("Tetap.Ada").as_deref(), Some("jangan-hilang"));
        assert_eq!(live.get("Baik"), None);
        // Backup .bak dibuat SEBELUM import gagal — berisi keadaan awal.
        let baks: Vec<_> = fs::read_dir(&dir)
            .unwrap()
            .filter_map(|e| e.ok())
            .map(|e| e.file_name().to_string_lossy().to_string())
            .filter(|n| n.starts_with("BMachine-sebelum-import-") && n.ends_with(".bak"))
            .collect();
        assert_eq!(baks.len(), 1, "harus ada tepat 1 file .bak: {:?}", baks);
        let bak_conn = Connection::open(dir.join(&baks[0])).unwrap();
        let n: i64 = bak_conn
            .query_row("SELECT COUNT(*) FROM KeyValueStore", [], |r| r.get(0))
            .unwrap();
        assert_eq!(n, 1, "backup harus berisi 1 baris awal");
        let _ = fs::remove_dir_all(&dir);
    }

    #[test]
    fn import_rejects_non_database_and_keeps_live_db() {
        let dir = test_dir("reject");
        let mut live = open_test_db(&dir.join("live.db"));
        live.set("Tetap.Ada", "jangan-hilang", "String").unwrap();
        let txt = dir.join("palsu.db");
        fs::write(&txt, "bukan sqlite sama sekali").unwrap();
        let err = live.import_database(&txt).unwrap_err();
        assert!(
            err.contains("bukan database BMachine/BmaSlint yang valid"),
            "pesan tak jelas: {}",
            err
        );
        // Validasi gagal sebelum backup/import → DB aktif utuh, tanpa .bak.
        assert_eq!(live.get("Tetap.Ada").as_deref(), Some("jangan-hilang"));
        let baks = fs::read_dir(&dir)
            .unwrap()
            .filter(|e| {
                e.as_ref()
                    .map(|e| e.file_name().to_string_lossy().contains(".bak"))
                    .unwrap_or(false)
            })
            .count();
        assert_eq!(baks, 0, "file tidak valid tidak boleh memicu backup");
        let _ = fs::remove_dir_all(&dir);
    }

    #[test]
    fn transaction_rolls_back_on_drop() {
        // Bukti mekanisme: transaksi yang di-drop tanpa commit tidak
        // meninggalkan jejak — inilah yang dipakai import_key_values.
        let dir = test_dir("tx");
        let mut db = open_test_db(&dir.join("live.db"));
        {
            let tx = db.conn.transaction().unwrap();
            tx.execute(
                "INSERT INTO KeyValueStore (Key, Value, Type) VALUES ('Sementara', 'v', 'String')",
                [],
            )
            .unwrap();
            // sengaja tidak commit — drop = rollback
        }
        let n: i64 = db
            .conn
            .query_row(
                "SELECT COUNT(*) FROM KeyValueStore WHERE Key='Sementara'",
                [],
                |r| r.get(0),
            )
            .unwrap();
        assert_eq!(n, 0, "baris dalam transaksi yang dibatalkan harus hilang");
        let _ = fs::remove_dir_all(&dir);
    }

    #[test]
    fn real_database_backup_import_roundtrip() {
        // Uji terhadap database ASLI abeng (salinan — file asli tidak
        // pernah dibuka untuk tulis). Skip bila file tidak ada di mesin
        // ini (mis. CI / PC lain).
        let Some(src_path) = real_db_source() else {
            eprintln!("SKIP: database asli tidak ada di ~/workspace/user/files/BMachine.db");
            return;
        };
        let orig_len = fs::metadata(&src_path).unwrap().len();
        let dir = test_dir("realdb");
        let copy = dir.join("BMachine-copy.db");
        fs::copy(&src_path, &copy).unwrap();

        // Export (VACUUM INTO) dari salinan DB asli.
        let live = open_existing_db(&copy);
        let backup = dir.join("export.db");
        live.backup_to(&backup).unwrap();
        assert!(backup.exists());

        // File hasil export valid + isinya sama dengan aslinya.
        let bak_conn = Connection::open(&backup).unwrap();
        let kvs: i64 = bak_conn
            .query_row("SELECT COUNT(*) FROM KeyValueStore", [], |r| r.get(0))
            .unwrap();
        let act: i64 = bak_conn
            .query_row("SELECT COUNT(*) FROM Activities", [], |r| r.get(0))
            .unwrap();
        assert_eq!(kvs, 166, "KeyValueStore hasil export harus 166 baris");
        assert_eq!(act, 7674, "Activities hasil export harus 7674 baris");
        let sample: String = bak_conn
            .query_row(
                "SELECT Value FROM KeyValueStore WHERE Key='Appearance.Background.Dark'",
                [],
                |r| r.get(0),
            )
            .unwrap();
        let orig_val: String = Connection::open(&copy)
            .unwrap()
            .query_row(
                "SELECT Value FROM KeyValueStore WHERE Key='Appearance.Background.Dark'",
                [],
                |r| r.get(0),
            )
            .unwrap();
        assert_eq!(sample, orig_val, "nilai contoh harus sama dengan aslinya");
        drop(bak_conn);

        // Import dari file export ke DB kosong → 166 baris, nilai cocok.
        let mut dst = open_test_db(&dir.join("dst.db"));
        let n = dst.import_key_values(&backup).unwrap();
        assert_eq!(n, 166);
        assert_eq!(dst.get("Appearance.Background.Dark").as_deref(), Some(orig_val.as_str()));

        // File asli tidak berubah (hanya dibaca + disalin).
        assert_eq!(fs::metadata(&src_path).unwrap().len(), orig_len);
        let _ = fs::remove_dir_all(&dir);
    }

    /// Skenario seed lengkap (pemakaian `seed_from_csharp` langsung,
    /// tanpa ubah env APPDATA — aman paralel): folder C# palsu berisi
    /// DB (mode WAL) + avatar + mantra + Pets + marker hot-version.
    /// Mengembalikan folder C# + koneksi DB C# yang MASIH TERBUKA —
    /// simulasi C# sedang jalan saat seed dibaca.
    fn fake_csharp_folder(dir: &Path) -> (PathBuf, DatabaseService) {
        let old_dir = dir.join("BMachine");
        let _ = fs::create_dir_all(&old_dir);
        // DB C# dengan satu kunci penanda + kunci avatar.
        let csharp_db = old_dir.join("BMachine.db");
        let mut db = open_test_db(&csharp_db);
        db.conn
            .execute_batch("PRAGMA journal_mode=WAL;")
            .unwrap();
        db.set("Seed.Test.Marker", "dari-C#", "String").unwrap();
        db.set(
            "User.Avatar",
            &format!("custom:{}", old_dir.join("avatar.png").display()),
            "String",
        )
        .unwrap();
        fs::write(old_dir.join("avatar.png"), b"palsu-png").unwrap();
        fs::write(
            old_dir.join("mantra-nama-settings.json"),
            b"{\"use_regex\":true}",
        )
        .unwrap();
        let pets = old_dir.join("Pets").join("kucing");
        let _ = fs::create_dir_all(&pets);
        fs::write(pets.join("sprite.png"), b"palsu-sprite").unwrap();
        fs::write(old_dir.join("applied_hot_version.txt"), b"15.15").unwrap();
        (old_dir, db)
    }

    #[test]
    fn seed_copies_csharp_db_and_sidecars_once() {
        let dir = test_dir("seed-once");
        let (old_dir, _csharp_live) = fake_csharp_folder(&dir);
        let csharp_db = old_dir.join("BMachine.db");
        let before = fs::read(&csharp_db).unwrap();
        let rust_dir = dir.join("BMachine-Rust");

        // Seed pertama: DB + sidecar tersalin, file C# utuh.
        // (`_csharp_live` masih terbuka — C# sedang jalan.)
        seed_from_csharp(&rust_dir, &csharp_db);
        let rust_db = rust_dir.join("BMachine.db");
        assert!(rust_db.exists(), "DB Rust hasil seed harus ada");
        let live = open_existing_db(&rust_db);
        assert_eq!(
            live.get("Seed.Test.Marker").as_deref(),
            Some("dari-C#"),
            "kunci penanda C# harus ikut tersalin"
        );
        assert_eq!(
            fs::read(&csharp_db).unwrap(),
            before,
            "file DB C# tidak boleh berubah oleh seed"
        );
        // Avatar tersalin + kunci diarahkan ke salinan baru.
        assert_eq!(
            fs::read(rust_dir.join("avatar.png")).unwrap(),
            b"palsu-png"
        );
        assert_eq!(
            live.get("User.Avatar").as_deref(),
            Some(&format!("custom:{}", rust_dir.join("avatar.png").display())[..]),
            "kunci avatar harus menunjuk salinan di folder Rust"
        );
        // Mantra + Pets tersalin; marker hot-version TIDAK ikut.
        assert_eq!(
            fs::read_to_string(rust_dir.join("mantra-nama-settings.json")).unwrap(),
            "{\"use_regex\":true}"
        );
        assert_eq!(
            fs::read(rust_dir.join("Pets").join("kucing").join("sprite.png")).unwrap(),
            b"palsu-sprite"
        );
        assert!(
            !rust_dir.join("applied_hot_version.txt").exists(),
            "marker hot-version C# tidak boleh ikut (versi tiap aplikasi beda)"
        );
        drop(live);

        // Seed KEDUA tidak boleh menimpa: ubah DB Rust + tambah kunci
        // baru di C# sesudah seed pertama → Rust tetap seperti semula.
        {
            let mut live = open_existing_db(&rust_db);
            live.set("Seed.Test.Marker", "diubah-di-Rust", "String")
                .unwrap();
        }
        {
            let mut csharp = open_existing_db(&csharp_db);
            csharp
                .set("Seed.Test.Baru", "muncul-belakangan", "String")
                .unwrap();
        }
        seed_from_csharp(&rust_dir, &csharp_db);
        let live = open_existing_db(&rust_db);
        assert_eq!(
            live.get("Seed.Test.Marker").as_deref(),
            Some("diubah-di-Rust"),
            "seed kedua tidak boleh menimpa DB Rust"
        );
        assert_eq!(
            live.get("Seed.Test.Baru"),
            None,
            "kunci C# yang muncul sesudah seed tidak boleh ikut tersalin"
        );
        let _ = fs::remove_dir_all(&dir);
    }

    #[test]
    fn seed_does_not_overwrite_existing_rust_db() {
        let dir = test_dir("seed-keep");
        let (old_dir, _csharp_live) = fake_csharp_folder(&dir);
        let rust_dir = dir.join("BMachine-Rust");
        let _ = fs::create_dir_all(&rust_dir);
        let rust_db = rust_dir.join("BMachine.db");
        {
            let mut live = open_test_db(&rust_db);
            live.set("Seed.Test.Marker", "punya-Rust", "String")
                .unwrap();
        }
        seed_from_csharp(&rust_dir, &old_dir.join("BMachine.db"));
        let live = open_existing_db(&rust_db);
        assert_eq!(
            live.get("Seed.Test.Marker").as_deref(),
            Some("punya-Rust"),
            "DB Rust yang sudah ada tidak boleh ditimpa seed"
        );
        // File C# tetap utuh meski seed dilewati.
        assert!(old_dir.join("BMachine.db").exists());
        let _ = fs::remove_dir_all(&dir);
    }

    #[test]
    fn seed_skips_invalid_csharp_db() {
        let dir = test_dir("seed-invalid");
        let old_dir = dir.join("BMachine");
        let _ = fs::create_dir_all(&old_dir);
        fs::write(old_dir.join("BMachine.db"), b"bukan-sqlite").unwrap();
        let rust_dir = dir.join("BMachine-Rust");
        seed_from_csharp(&rust_dir, &old_dir.join("BMachine.db"));
        assert!(
            !rust_dir.join("BMachine.db").exists(),
            "DB C# tidak valid → mulai kosong, jangan salin sampah"
        );
        let _ = fs::remove_dir_all(&dir);
    }

    #[test]
    fn seed_skips_when_no_csharp_db() {
        let dir = test_dir("seed-none");
        let rust_dir = dir.join("BMachine-Rust");
        seed_from_csharp(&rust_dir, &dir.join("BMachine").join("BMachine.db"));
        assert!(
            !rust_dir.join("BMachine.db").exists(),
            "tanpa DB C# → tidak ada yang di-seed"
        );
        let _ = fs::remove_dir_all(&dir);
    }

    #[test]
    fn rust_and_csharp_db_paths_are_split() {
        // Tanpa ubah env: nama folder tujuan selalu terpisah.
        assert_eq!(
            rust_app_data_dir().file_name().and_then(|s| s.to_str()),
            Some("BMachine-Rust")
        );
        assert_eq!(
            csharp_db_path().file_name().and_then(|s| s.to_str()),
            Some("BMachine.db")
        );
        assert_eq!(
            csharp_db_path()
                .parent()
                .and_then(|p| p.file_name())
                .and_then(|s| s.to_str()),
            Some("BMachine")
        );
        assert_ne!(
            rust_app_data_dir(),
            csharp_db_path().parent().unwrap().to_path_buf(),
            "folder Rust dan folder C# harus berbeda"
        );
    }
}
