use serde::{Deserialize, Serialize};

#[derive(Debug, Clone, Serialize, Deserialize)]
#[allow(dead_code)]
pub struct TrelloBoardItem {
    pub id: String,
    pub name: String,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[allow(dead_code)]
pub struct TrelloListItem {
    pub id: String,
    pub name: String,
    pub id_board: Option<String>,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[allow(dead_code)]
pub struct TrelloLabel {
    pub name: Option<String>,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[allow(dead_code)]
pub struct TrelloBadges {
    pub attachments: Option<i64>,
    /// Jumlah item checklist kartu (`badges.checkItems`, C#
    /// `ChecklistTotal` — dipakai progres, bukan badge DONE).
    #[serde(rename = "checkItems", default)]
    pub check_items: Option<i64>,
    /// Item checklist yang sudah selesai (`badges.checkItemsChecked`,
    /// C# `ChecklistCompleted`).
    #[serde(rename = "checkItemsChecked", default)]
    pub check_items_checked: Option<i64>,
}

/// Satu item checklist Trello (`checkItems` — C#
/// `TrelloChecklistItem`: `state` = "complete" / "incomplete").
#[derive(Debug, Clone, Serialize, Deserialize)]
#[allow(dead_code)]
pub struct TrelloChecklistItem {
    pub id: String,
    #[serde(default)]
    pub name: String,
    #[serde(default)]
    pub state: String,
}

/// Satu checklist milik kartu Trello (C# `TrelloChecklist`).
#[derive(Debug, Clone, Serialize, Deserialize)]
#[allow(dead_code)]
pub struct TrelloChecklist {
    pub id: String,
    #[serde(default)]
    pub name: String,
    #[serde(rename = "idCard", default)]
    pub id_card: String,
    #[serde(rename = "checkItems", default)]
    pub check_items: Vec<TrelloChecklistItem>,
}

/// Nama checklist yang menandai kartu DONE (C# `TrelloCard`:
/// `#EDITING {ChecklistOwnerName}` — owner = DB `User.Name`,
/// default "USER"; nama duplikat di C# dibuat
/// `#EDITING {userName.ToUpper()}`).
pub fn checklist_done_name(owner_name: &str) -> String {
    let owner = owner_name.trim();
    let owner = if owner.is_empty() { "USER" } else { owner };
    format!("#EDITING {}", owner)
}

/// DONE ala C# `TrelloCard.IsChecklistDone` /
/// `ChecklistStatusLabel`: kartu punya checklist yang namanya
/// (trim, tak peka huruf besar/kecil) sama dengan
/// `#EDITING <owner>`. BUKAN "semua item selesai" — centang item
/// tidak membalik badge; yang membalik adalah checklist bernama
/// itu (dibuat lewat duplikat, C# `DuplicateChecklist`).
pub fn is_checklist_done(checklist_names: &[String], owner_name: &str) -> bool {
    let want = checklist_done_name(owner_name).to_lowercase();
    checklist_names
        .iter()
        .any(|n| n.trim().to_lowercase() == want)
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[allow(dead_code)]
pub struct TrelloCardItem {
    pub id: String,
    pub name: String,
    pub desc: Option<String>,
    pub due: Option<String>,
    #[serde(rename = "shortUrl")]
    pub short_url: Option<String>,
    pub labels: Option<Vec<TrelloLabel>>,
    pub badges: Option<TrelloBadges>,
    /// Checklist kartu (`checklists=all` di `fetch_cards`, C#
    /// `GET /lists/{id}/cards?...&checklists=all` — dipakai badge
    /// TODO/DONE tanpa buka panel). `None` bila server tidak
    /// mengembalikannya (kantor / tanpa checklist) → badge TODO.
    #[serde(default)]
    pub checklists: Option<Vec<TrelloChecklist>>,
    /// Posisi kartu di list (Trello `pos`, float — dipakai hitung
    /// posisi baru saat drag reorder, ala C# `TrelloCard.Pos`).
    #[serde(default)]
    pub pos: Option<f64>,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct TrelloMember {
    #[serde(rename = "fullName")]
    pub full_name: Option<String>,
    pub username: String,
}

/// Satu komentar kartu dari Trello asli (`GET /cards/{id}/actions?
/// filter=commentCard` — action `commentCard`; `data.text` isi
/// komentar, `memberCreator` penulis, `date` waktu ISO-8601).
/// Semua field `default` supaya server kantor yang tidak
/// mengembalikan salah satunya tidak membuat parse gagal total.
#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct TrelloComment {
    #[serde(default)]
    pub id: String,
    #[serde(rename = "type", default)]
    pub action_type: String,
    #[serde(default)]
    pub data: TrelloCommentData,
    #[serde(rename = "memberCreator", default)]
    pub member_creator: TrelloMemberCreator,
    #[serde(default)]
    pub date: String,
}

#[derive(Debug, Clone, Serialize, Deserialize, Default)]
pub struct TrelloCommentData {
    #[serde(default)]
    pub text: String,
}

#[derive(Debug, Clone, Serialize, Deserialize, Default)]
pub struct TrelloMemberCreator {
    #[serde(rename = "fullName", default)]
    pub full_name: Option<String>,
    #[serde(default)]
    pub username: String,
}

/// Base URL bawaan: API Trello asli. Trello kantor diganti lewat
/// Settings (key DB `Trello.BaseUrl`) — cukup ganti base URL + API
/// Key + Token, tanpa rombak dan tanpa rebuild (lihat
/// ~/workspace/your_files/spesifikasi-api-trello-kantor-untuk-bmachine.md).
pub const DEFAULT_BASE_URL: &str = "https://api.trello.com/1";

/// Interval auto-refresh Trello bawaan (detik) — sama dengan C#
/// (`Settings.Interval.Editing/Revision/Late`, default 60).
pub const DEFAULT_REFRESH_INTERVAL_SECS: u64 = 60;
/// Interval auto-refresh Trello minimum (detik) — di bawah ini
/// dijepit ke 30 supaya API tidak dihujani request.
pub const MIN_REFRESH_INTERVAL_SECS: u64 = 30;
/// Interval auto-refresh Trello maksimum (detik) — 1 jam.
pub const MAX_REFRESH_INTERVAL_SECS: u64 = 3600;

/// Parse interval auto-refresh Trello (detik) dari string Settings
/// (key DB `Trello.RefreshInterval`, satu nilai untuk ketiga list).
/// Tidak valid / kosong -> default 60; di bawah 30 -> 30; di atas
/// 3600 -> 3600.
pub fn parse_refresh_interval_seconds(raw: &str) -> u64 {
    let secs: u64 = raw.trim().parse().unwrap_or(DEFAULT_REFRESH_INTERVAL_SECS);
    secs.clamp(
        MIN_REFRESH_INTERVAL_SECS,
        MAX_REFRESH_INTERVAL_SECS,
    )
}

/// Jumlah list Trello yang di-sync port (EDITING / REVISION / LATE).
/// QC / ACC ada key-nya di DB tapi tidak di-fetch port (lihat
/// DESIGN_SYSTEM.md §15).
pub const TRELLO_SYNC_LIST_COUNT: usize = 3;

/// Status sinkronisasi Trello per list — dipakai timer auto-refresh
/// (1 detik, ala C# DashboardViewModel: tick 1 detik, cek elapsed
/// per list) + refresh manual, supaya tidak ada dua fetch berjalan
/// untuk list yang sama (`if (!IsRefreshing)` di C#).
///
/// `last_sync` di-set saat fetch DIMULAI (ala C#: `_lastEditingSync
/// = DateTime.Now` sebelum `RefreshCommand` jalan) — jadi refresh
/// manual ikut me-reset timer auto-refresh list itu.
pub struct TrelloSyncState {
    /// true = fetch list ini sedang berjalan (thread).
    in_flight: [std::sync::atomic::AtomicBool; TRELLO_SYNC_LIST_COUNT],
    /// Kapan fetch list ini terakhir dimulai.
    last_sync: [std::sync::Mutex<std::time::Instant>; TRELLO_SYNC_LIST_COUNT],
}

impl TrelloSyncState {
    pub fn new() -> Self {
        let now = std::time::Instant::now();
        Self {
            in_flight: [
                std::sync::atomic::AtomicBool::new(false),
                std::sync::atomic::AtomicBool::new(false),
                std::sync::atomic::AtomicBool::new(false),
            ],
            last_sync: [
                std::sync::Mutex::new(now),
                std::sync::Mutex::new(now),
                std::sync::Mutex::new(now),
            ],
        }
    }

    /// true bila fetch list `idx` sedang berjalan.
    pub fn is_running(&self, idx: usize) -> bool {
        self.in_flight[idx].load(std::sync::atomic::Ordering::SeqCst)
    }

    /// true bila sudah `interval` sejak fetch list `idx` terakhir
    /// dimulai (dipakai timer 1 detik untuk memutuskan list mana yang
    /// jatuh tempo).
    pub fn is_due(&self, idx: usize, interval: std::time::Duration) -> bool {
        match self.last_sync[idx].lock() {
            Ok(t) => t.elapsed() >= interval,
            Err(_) => true,
        }
    }

    /// Coba klaim list `idx` untuk fetch: false bila fetch list itu
    /// masih berjalan (tick di-skip, ala C# `if (!IsRefreshing)`).
    /// Berhasil -> `last_sync` di-set ke sekarang.
    pub fn try_begin(&self, idx: usize) -> bool {
        if self.in_flight[idx]
            .compare_exchange(
                false,
                true,
                std::sync::atomic::Ordering::SeqCst,
                std::sync::atomic::Ordering::SeqCst,
            )
            .is_err()
        {
            return false;
        }
        if let Ok(mut t) = self.last_sync[idx].lock() {
            *t = std::time::Instant::now();
        }
        true
    }

    /// Lepas klaim list `idx` (dipanggil thread fetch saat selesai —
    /// sukses maupun gagal).
    pub fn finish(&self, idx: usize) {
        self.in_flight[idx].store(false, std::sync::atomic::Ordering::SeqCst);
    }
}

impl Default for TrelloSyncState {
    fn default() -> Self {
        Self::new()
    }
}

/// Normalisasi base URL dari Settings: trim, kosong -> default,
/// buang garis miring di akhir (supaya `endpoint()` tidak dobel `/`).
pub fn normalize_base_url(raw: &str) -> String {
    let t = raw.trim().trim_end_matches('/');
    if t.is_empty() {
        DEFAULT_BASE_URL.to_string()
    } else {
        t.to_string()
    }
}

/// Gabung base URL + path endpoint, misal
/// `endpoint("http://127.0.0.1:8080", "/lists/x/cards")`.
fn endpoint(base_url: &str, path: &str) -> String {
    format!("{}{}", normalize_base_url(base_url), path)
}

/// Cocok filter autocomplete ala C# (`FilterMode="Contains"`,
/// `MinimumPrefixLength="0"` — dipakai pemilih board/list di
/// Settings → Account, PR #4): query kosong = semua cocok; selain
/// itu nama mengandung query, tak peka huruf besar/kecil.
/// Murni — dipakai Rust saat mengetik di kotak filter popup.
pub fn matches_autocomplete_filter(name: &str, query: &str) -> bool {
    let q = query.trim();
    if q.is_empty() {
        return true;
    }
    name.to_lowercase().contains(&q.to_lowercase())
}

/// Origin web UI board dari base URL API — dipakai untuk membangun
/// link kartu saat API tidak mengembalikan `shortUrl` (misal kartu
/// manual yang ditempel hanya ID-nya).
/// Trello asli: API di `api.trello.com`, web di `trello.com`.
/// Trello kantor diasumsikan melayani web UI di origin yang sama
/// dengan API-nya.
pub fn web_origin(base_url: &str) -> String {
    let base = normalize_base_url(base_url);
    if base == DEFAULT_BASE_URL {
        return "https://trello.com".to_string();
    }
    // Ambil scheme://host[:port] — buang semua path sesudahnya.
    let after_scheme = match base.find("://") {
        Some(i) => &base[i + 3..],
        None => base.as_str(),
    };
    let host = after_scheme.split('/').next().unwrap_or("");
    let scheme = if base.starts_with("http://") {
        "http://"
    } else {
        "https://"
    };
    format!("{}{}", scheme, host)
}

/// Link web satu kartu, misal `https://trello.com/c/<id>`.
pub fn web_url_for_card(base_url: &str, card_id: &str) -> String {
    format!("{}/c/{}", web_origin(base_url), card_id.trim())
}

pub struct TrelloApiService;

impl TrelloApiService {
    #[allow(dead_code)]
    pub fn fetch_boards(
        base_url: &str,
        api_key: &str,
        token: &str,
    ) -> Result<Vec<TrelloBoardItem>, String> {
        let client = reqwest::blocking::Client::builder()
            .timeout(std::time::Duration::from_secs(10))
            .build()
            .map_err(|e| e.to_string())?;

        let url = format!(
            "{}?key={}&token={}&fields=name,id",
            endpoint(base_url, "/members/me/boards"),
            api_key, token
        );

        let res = client
            .get(&url)
            .send()
            .map_err(|e| format!("HTTP request gagal: {}", e))?;
        if !res.status().is_success() {
            return Err(format!("Trello API error: {}", res.status()));
        }

        let boards: Vec<TrelloBoardItem> =
            res.json().map_err(|e| format!("JSON parse error: {}", e))?;
        Ok(boards)
    }

    #[allow(dead_code)]
    pub fn fetch_lists(
        base_url: &str,
        api_key: &str,
        token: &str,
        board_id: &str,
    ) -> Result<Vec<TrelloListItem>, String> {
        let client = reqwest::blocking::Client::builder()
            .timeout(std::time::Duration::from_secs(10))
            .build()
            .map_err(|e| e.to_string())?;

        let url = format!(
            "{}?key={}&token={}&fields=name,id,idBoard",
            endpoint(base_url, &format!("/boards/{}/lists", board_id)),
            api_key, token
        );

        let res = client
            .get(&url)
            .send()
            .map_err(|e| format!("HTTP request gagal: {}", e))?;
        if !res.status().is_success() {
            return Err(format!("Trello API error: {}", res.status()));
        }

        let lists: Vec<TrelloListItem> =
            res.json().map_err(|e| format!("JSON parse error: {}", e))?;
        Ok(lists)
    }

    pub fn verify_connection(
        base_url: &str,
        api_key: &str,
        token: &str,
    ) -> Result<TrelloMember, String> {
        let client = reqwest::blocking::Client::builder()
            .timeout(std::time::Duration::from_secs(10))
            .build()
            .map_err(|e| e.to_string())?;

        let url = format!(
            "{}?key={}&token={}&fields=fullName,username",
            endpoint(base_url, "/members/me"),
            api_key.trim(),
            token.trim()
        );

        let res = client
            .get(&url)
            .send()
            .map_err(|e| format!("HTTP request gagal: {}", e))?;
        if !res.status().is_success() {
            return Err(format!("Trello auth gagal ({})", res.status()));
        }
        res.json::<TrelloMember>()
            .map_err(|e| format!("JSON parse error: {}", e))
    }

    pub fn fetch_cards(
        base_url: &str,
        api_key: &str,
        token: &str,
        list_id: &str,
    ) -> Result<Vec<TrelloCardItem>, String> {
        let client = reqwest::blocking::Client::builder()
            .timeout(std::time::Duration::from_secs(10))
            .build()
            .map_err(|e| e.to_string())?;

        let url = format!(
            "{}?key={}&token={}&fields=name,desc,due,id,shortUrl,labels,badges,pos&checklists=all",
            endpoint(base_url, &format!("/lists/{}/cards", list_id.trim())),
            api_key.trim(),
            token.trim()
        );

        let res = client
            .get(&url)
            .send()
            .map_err(|e| format!("HTTP request gagal: {}", e))?;
        if !res.status().is_success() {
            return Err(format!("Trello API error: {}", res.status()));
        }

        let cards: Vec<TrelloCardItem> =
            res.json().map_err(|e| format!("JSON parse error: {}", e))?;
        Ok(cards)
    }

    #[allow(dead_code)]
    pub fn add_comment(
        base_url: &str,
        api_key: &str,
        token: &str,
        card_id: &str,
        text: &str,
    ) -> Result<(), String> {
        let client = reqwest::blocking::Client::builder()
            .timeout(std::time::Duration::from_secs(10))
            .build()
            .map_err(|e| e.to_string())?;
        let url = format!(
            "{}?key={}&token={}",
            endpoint(
                base_url,
                &format!("/cards/{}/actions/comments", card_id.trim())
            ),
            api_key.trim(),
            token.trim()
        );
        let res = client
            .post(&url)
            .form(&[("text", text)])
            .send()
            .map_err(|e| format!("HTTP request gagal: {}", e))?;
        if !res.status().is_success() {
            return Err(format!("Gagal kirim komentar: {}", res.status()));
        }
        Ok(())
    }

    /// Simpan deskripsi kartu ke Trello (`PUT /cards/{id}?key=&token=
    /// &desc=...`, API Trello asli; `desc` di-encode reqwest via
    /// `.query()` — teks bebas boleh berisi spasi, baris baru, `&`,
    /// `=`). Server kantor mungkin tidak mengimplementasikan endpoint
    /// ini (di luar 5 endpoint spek) — pemanggil harus menangani
    /// error dengan fallback lokal (lihat `save_trello_desc`).
    pub fn update_card_desc(
        base_url: &str,
        api_key: &str,
        token: &str,
        card_id: &str,
        desc: &str,
    ) -> Result<(), String> {
        let client = reqwest::blocking::Client::builder()
            .timeout(std::time::Duration::from_secs(10))
            .build()
            .map_err(|e| e.to_string())?;
        let url = endpoint(base_url, &format!("/cards/{}", card_id.trim()));
        let res = client
            .put(&url)
            .query(&[
                ("key", api_key.trim()),
                ("token", token.trim()),
                ("desc", desc),
            ])
            .send()
            .map_err(|e| format!("HTTP request gagal: {}", e))?;
        if !res.status().is_success() {
            return Err(format!("Gagal simpan deskripsi: {}", res.status()));
        }
        Ok(())
    }

    /// Simpan posisi kartu ke Trello (`PUT /cards/{id}?key=&token=
    /// &pos=...`, API Trello asli; C# `UpdateCardPosition` di
    /// `BaseTrelloListViewModel`: hanya `pos`, tanpa `idList` karena
    /// drag hanya di dalam satu list). Server kantor mungkin tidak
    /// mengimplementasikan endpoint ini (di luar 5 endpoint spek) —
    /// pemanggil harus menangani error dengan mengembalikan urutan
    /// lokal + toast (lihat `trello_drag_drop` di main.rs).
    pub fn update_card_pos(
        base_url: &str,
        api_key: &str,
        token: &str,
        card_id: &str,
        pos: f64,
    ) -> Result<(), String> {
        let client = reqwest::blocking::Client::builder()
            .timeout(std::time::Duration::from_secs(10))
            .build()
            .map_err(|e| e.to_string())?;
        let url = endpoint(base_url, &format!("/cards/{}", card_id.trim()));
        let pos_str = pos.to_string();
        let res = client
            .put(&url)
            .query(&[
                ("key", api_key.trim()),
                ("token", token.trim()),
                ("pos", pos_str.as_str()),
            ])
            .send()
            .map_err(|e| format!("HTTP request gagal: {}", e))?;
        if !res.status().is_success() {
            return Err(format!("Gagal simpan posisi: {}", res.status()));
        }
        Ok(())
    }

    /// Muat komentar kartu dari Trello asli (`GET /cards/{id}/actions?
    /// filter=commentCard`). Server kantor mungkin 404 (di luar 5
    /// endpoint spek) — pemanggil menampilkan catatan, bukan error
    /// keras. Hanya action `commentCard` yang dipakai; yang lain
    /// (mis. `updateCard`) dilewat pemanggil.
    pub fn fetch_comments(
        base_url: &str,
        api_key: &str,
        token: &str,
        card_id: &str,
    ) -> Result<Vec<TrelloComment>, String> {
        let client = reqwest::blocking::Client::builder()
            .timeout(std::time::Duration::from_secs(10))
            .build()
            .map_err(|e| e.to_string())?;
        let url = format!(
            "{}?key={}&token={}&filter=commentCard",
            endpoint(base_url, &format!("/cards/{}/actions", card_id.trim())),
            api_key.trim(),
            token.trim()
        );
        let res = client
            .get(&url)
            .send()
            .map_err(|e| format!("HTTP request gagal: {}", e))?;
        if !res.status().is_success() {
            return Err(format!("Gagal muat komentar: {}", res.status()));
        }
        let comments: Vec<TrelloComment> =
            res.json().map_err(|e| format!("JSON parse error: {}", e))?;
        Ok(comments)
    }

    /// Muat checklist kartu dari Trello (`GET /cards/{id}/checklists`,
    /// C# `SyncChecklists` — `fields=id,name,idCard&checkItems=all&
    /// checkItem_fields=id,name,state,pos`). Server kantor mungkin
    /// 404 (di luar 5 endpoint spek) — pemanggil menampilkan catatan,
    /// bukan error keras.
    pub fn fetch_checklists(
        base_url: &str,
        api_key: &str,
        token: &str,
        card_id: &str,
    ) -> Result<Vec<TrelloChecklist>, String> {
        let client = reqwest::blocking::Client::builder()
            .timeout(std::time::Duration::from_secs(10))
            .build()
            .map_err(|e| e.to_string())?;
        let url = format!(
            "{}?key={}&token={}&fields=id,name,idCard&checkItems=all&checkItem_fields=id,name,state,pos",
            endpoint(base_url, &format!("/cards/{}/checklists", card_id.trim())),
            api_key.trim(),
            token.trim()
        );
        let res = client
            .get(&url)
            .send()
            .map_err(|e| format!("HTTP request gagal: {}", e))?;
        if !res.status().is_success() {
            return Err(format!("Gagal muat checklist: {}", res.status()));
        }
        let lists: Vec<TrelloChecklist> =
            res.json().map_err(|e| format!("JSON parse error: {}", e))?;
        Ok(lists)
    }

    /// Centang / batalkan satu item checklist (`PUT
    /// /cards/{cardId}/checkItem/{itemId}?state=complete|incomplete`,
    /// C# `ToggleCheckItem`). Sukses tidak membalik badge DONE
    /// dengan sendirinya (aturan nama — lihat `is_checklist_done`);
    /// pemanggil memuat ulang checklist + menghitung ulang badge.
    pub fn toggle_check_item(
        base_url: &str,
        api_key: &str,
        token: &str,
        card_id: &str,
        item_id: &str,
        complete: bool,
    ) -> Result<(), String> {
        let client = reqwest::blocking::Client::builder()
            .timeout(std::time::Duration::from_secs(10))
            .build()
            .map_err(|e| e.to_string())?;
        let url = endpoint(
            base_url,
            &format!(
                "/cards/{}/checkItem/{}",
                card_id.trim(),
                item_id.trim()
            ),
        );
        let state = if complete { "complete" } else { "incomplete" };
        let res = client
            .put(&url)
            .query(&[
                ("key", api_key.trim()),
                ("token", token.trim()),
                ("state", state),
            ])
            .send()
            .map_err(|e| format!("HTTP request gagal: {}", e))?;
        if !res.status().is_success() {
            return Err(format!("Gagal ubah item checklist: {}", res.status()));
        }
        Ok(())
    }

    /// Duplikat checklist (C# `DuplicateChecklist` — jalan kartu
    /// jadi DONE: salin checklist sumber dengan nama
    /// `#EDITING <owner>`): `POST /checklists?idCard=..&
    /// idChecklistSource=..&name=..`. Tanpa sumber (`None`) Trello
    /// membuat checklist KOSONG bernama itu (perpanjangan dari C# —
    /// C# tidak punya jalur buat-kosong; ini satu-satunya cara kartu
    /// tanpa checklist bisa jadi DONE tanpa keluar app).
    pub fn duplicate_checklist(
        base_url: &str,
        api_key: &str,
        token: &str,
        card_id: &str,
        source_id: Option<&str>,
        name: &str,
    ) -> Result<TrelloChecklist, String> {
        let client = reqwest::blocking::Client::builder()
            .timeout(std::time::Duration::from_secs(10))
            .build()
            .map_err(|e| e.to_string())?;
        let url = endpoint(base_url, "/checklists");
        let mut q: Vec<(&str, &str)> = vec![
            ("key", api_key.trim()),
            ("token", token.trim()),
            ("idCard", card_id.trim()),
            ("name", name),
        ];
        if let Some(src) = source_id.filter(|s| !s.trim().is_empty()) {
            q.push(("idChecklistSource", src.trim()));
        }
        let res = client
            .post(&url)
            .query(&q)
            .send()
            .map_err(|e| format!("HTTP request gagal: {}", e))?;
        if !res.status().is_success() {
            return Err(format!("Gagal duplikat checklist: {}", res.status()));
        }
        res.json::<TrelloChecklist>()
            .map_err(|e| format!("JSON parse error: {}", e))
    }

    /// Hapus checklist (`DELETE /checklists/{id}`, C#
    /// `DeleteChecklist` — menghapus checklist `#EDITING <owner>`
    /// mengembalikan badge jadi TODO).
    pub fn delete_checklist(
        base_url: &str,
        api_key: &str,
        token: &str,
        checklist_id: &str,
    ) -> Result<(), String> {
        let client = reqwest::blocking::Client::builder()
            .timeout(std::time::Duration::from_secs(10))
            .build()
            .map_err(|e| e.to_string())?;
        let url = format!(
            "{}?key={}&token={}",
            endpoint(base_url, &format!("/checklists/{}", checklist_id.trim())),
            api_key.trim(),
            token.trim()
        );
        let res = client
            .delete(&url)
            .send()
            .map_err(|e| format!("HTTP request gagal: {}", e))?;
        if !res.status().is_success() {
            return Err(format!("Gagal hapus checklist: {}", res.status()));
        }
        Ok(())
    }
}

/// Hitung indeks baru drag kartu (C# `MoveCardToDropTarget` di
/// `EditingCardListView`): newIndex = before ? target : target+1;
/// old < new → new-1. `None` bila tidak ada perpindahan (sama,
/// atau di luar jangkauan).
pub fn drag_new_index(old: usize, target: usize, before: bool, len: usize) -> Option<usize> {
    if len == 0 || old >= len || target >= len {
        return None;
    }
    let mut new_index = if before { target } else { target + 1 };
    if old < new_index {
        new_index -= 1;
    }
    if old == new_index || new_index >= len {
        return None;
    }
    Some(new_index)
}

/// Hitung nilai `pos` baru dari tetangga SETELAH kartu dipindah
/// (C# `MoveCardToDropTarget`: pertama → pos berikut / 2 (atau
/// 10000 bila sendirian); terakhir → pos sebelumnya + 10000;
/// tengah → (sebelum + sesudah) / 2). `prev`/`next` = pos tetangga
/// di urutan baru (`None` bila tidak ada tetangga di sisi itu).
pub fn compute_new_pos(prev: Option<f64>, next: Option<f64>) -> f64 {
    match (prev, next) {
        (None, Some(n)) => n / 2.0,
        (Some(p), None) => p + 10000.0,
        (Some(p), Some(n)) => (p + n) / 2.0,
        (None, None) => 10000.0,
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn normalize_empty_or_blank_uses_default() {
        assert_eq!(normalize_base_url(""), DEFAULT_BASE_URL);
        assert_eq!(normalize_base_url("   "), DEFAULT_BASE_URL);
    }

    #[test]
    fn normalize_trims_and_strips_trailing_slashes() {
        assert_eq!(
            normalize_base_url("  http://127.0.0.1:8080/  "),
            "http://127.0.0.1:8080"
        );
        assert_eq!(
            normalize_base_url("https://api.trello.com/1/"),
            "https://api.trello.com/1"
        );
    }

    #[test]
    fn endpoint_joins_custom_base_without_double_slash() {
        assert_eq!(
            endpoint("http://127.0.0.1:8080/", "/lists/abc/cards"),
            "http://127.0.0.1:8080/lists/abc/cards"
        );
        assert_eq!(
            endpoint("https://trello.kantor.local/api/v1", "/members/me"),
            "https://trello.kantor.local/api/v1/members/me"
        );
        assert_eq!(
            endpoint("", "/members/me"),
            "https://api.trello.com/1/members/me"
        );
    }

    #[test]
    fn web_origin_trello_is_trello_com() {
        assert_eq!(web_origin("https://api.trello.com/1"), "https://trello.com");
        assert_eq!(web_origin(""), "https://trello.com");
    }

    #[test]
    fn web_origin_custom_base_uses_same_origin() {
        assert_eq!(
            web_origin("https://trello.kantor.local/api/v1"),
            "https://trello.kantor.local"
        );
        assert_eq!(
            web_origin("http://127.0.0.1:8080/1"),
            "http://127.0.0.1:8080"
        );
    }

    #[test]
    fn web_url_for_card_builds_card_link() {
        assert_eq!(
            web_url_for_card("https://api.trello.com/1", "abc123"),
            "https://trello.com/c/abc123"
        );
        assert_eq!(
            web_url_for_card("http://127.0.0.1:8080", "abc123"),
            "http://127.0.0.1:8080/c/abc123"
        );
    }

    #[test]
    fn parse_refresh_interval_defaults_and_clamps() {
        assert_eq!(parse_refresh_interval_seconds("60"), 60);
        assert_eq!(parse_refresh_interval_seconds("30"), 30);
        assert_eq!(parse_refresh_interval_seconds("120"), 120);
        // Di bawah minimum -> dijepit ke 30.
        assert_eq!(parse_refresh_interval_seconds("10"), 30);
        assert_eq!(parse_refresh_interval_seconds("0"), 30);
        // Tidak valid / kosong -> default 60.
        assert_eq!(parse_refresh_interval_seconds(""), 60);
        assert_eq!(parse_refresh_interval_seconds("abc"), 60);
        assert_eq!(parse_refresh_interval_seconds("  "), 60);
        // Spasi di sekitar angka ditoleransi; di atas maksimum -> 3600.
        assert_eq!(parse_refresh_interval_seconds("  90 "), 90);
        assert_eq!(parse_refresh_interval_seconds("99999"), 3600);
    }

    #[test]
    fn sync_state_try_begin_skips_while_running() {
        let st = TrelloSyncState::new();
        // List 0 bebas, list lain tidak terpengaruh.
        assert!(!st.is_running(0));
        assert!(st.try_begin(0));
        assert!(st.is_running(0));
        // Klaim kedua selagi berjalan -> ditolak (skip tick).
        assert!(!st.try_begin(0));
        assert!(st.is_running(1) == false);
        assert!(st.try_begin(1));
        // Selesai -> bisa diklaim lagi.
        st.finish(0);
        assert!(!st.is_running(0));
        assert!(st.try_begin(0));
        st.finish(0);
        st.finish(1);
    }

    #[test]
    fn sync_state_is_due_follows_elapsed() {
        let st = TrelloSyncState::new();
        // Baru dibuat: belum jatuh tempo untuk interval besar...
        assert!(!st.is_due(0, std::time::Duration::from_secs(3600)));
        // ...tapi jatuh tempo untuk interval 0.
        assert!(st.is_due(0, std::time::Duration::from_secs(0)));
        // try_begin me-reset last_sync -> belum jatuh tempo lagi.
        assert!(st.try_begin(0));
        assert!(!st.is_due(0, std::time::Duration::from_secs(3600)));
        st.finish(0);
    }

    #[test]
    fn add_comment_posts_to_custom_base_url() {
        // Bukti end-to-end (tanpa jaringan luar): server TCP lokal
        // mencatat request mentah, lalu add_comment harus POST ke
        // base URL custom itu — bukan ke api.trello.com.
        use std::io::{Read, Write};
        use std::net::TcpListener;

        let listener = TcpListener::bind("127.0.0.1:0").unwrap();
        let port = listener.local_addr().unwrap().port();
        let base = format!("http://127.0.0.1:{}/api", port);

        let handle = std::thread::spawn(move || {
            let (mut stream, _) = listener.accept().unwrap();
            stream
                .set_read_timeout(Some(std::time::Duration::from_secs(5)))
                .unwrap();
            let mut buf = Vec::new();
            let mut chunk = [0u8; 1024];
            loop {
                let n = stream.read(&mut chunk).unwrap();
                if n == 0 {
                    break;
                }
                buf.extend_from_slice(&chunk[..n]);
                if let Some(pos) = buf.windows(4).position(|w| w == b"\r\n\r\n") {
                    let header = String::from_utf8_lossy(&buf[..pos]).to_string();
                    let len: usize = header
                        .lines()
                        .find_map(|l| {
                            l.to_ascii_lowercase()
                                .strip_prefix("content-length:")
                                .and_then(|v| v.trim().parse().ok())
                        })
                        .unwrap_or(0);
                    let total = pos + 4 + len;
                    while buf.len() < total {
                        let n = stream.read(&mut chunk).unwrap();
                        if n == 0 {
                            break;
                        }
                        buf.extend_from_slice(&chunk[..n]);
                    }
                    break;
                }
            }
            let req = String::from_utf8_lossy(&buf).to_string();
            let resp =
                b"HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: 2\r\n\r\n{}";
            let _ = stream.write_all(resp);
            req
        });

        let r = TrelloApiService::add_comment(&base, "kunci", "token", "card-9", "halo mock");
        assert!(r.is_ok(), "add_comment gagal: {:?}", r.err());
        let req = handle.join().unwrap();
        assert!(
            req.starts_with("POST /api/cards/card-9/actions/comments?key=kunci&token=token "),
            "request line salah: {}",
            req.lines().next().unwrap_or("")
        );
        assert!(
            req.contains("text=halo+mock"),
            "body form salah: {}",
            req
        );
    }

    #[test]
    fn update_card_desc_puts_to_custom_base_url() {
        // PUT /cards/{id}?key=&token=&desc=... ke base custom.
        use std::io::{Read, Write};
        use std::net::TcpListener;

        let listener = TcpListener::bind("127.0.0.1:0").unwrap();
        let port = listener.local_addr().unwrap().port();
        let base = format!("http://127.0.0.1:{}/api", port);

        let handle = std::thread::spawn(move || {
            let (mut stream, _) = listener.accept().unwrap();
            stream
                .set_read_timeout(Some(std::time::Duration::from_secs(5)))
                .unwrap();
            let mut buf = Vec::new();
            let mut chunk = [0u8; 1024];
            loop {
                let n = stream.read(&mut chunk).unwrap();
                if n == 0 {
                    break;
                }
                buf.extend_from_slice(&chunk[..n]);
                if buf.windows(4).position(|w| w == b"\r\n\r\n").is_some() {
                    break;
                }
            }
            let req = String::from_utf8_lossy(&buf).to_string();
            let resp =
                b"HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: 2\r\n\r\n{}";
            let _ = stream.write_all(resp);
            req
        });

        let r = TrelloApiService::update_card_desc(&base, "kunci", "token", "card-9", "desc-baru");
        assert!(r.is_ok(), "update_card_desc gagal: {:?}", r.err());
        let req = handle.join().unwrap();
        assert!(
            req.starts_with("PUT /api/cards/card-9?key=kunci&token=token&desc=desc-baru "),
            "request line salah: {}",
            req.lines().next().unwrap_or("")
        );
    }

    #[test]
    fn fetch_comments_parses_comment_actions() {
        // GET /cards/{id}/actions?filter=commentCard -> array action;
        // pemanggil menyaring type == "commentCard".
        use std::io::{Read, Write};
        use std::net::TcpListener;

        let listener = TcpListener::bind("127.0.0.1:0").unwrap();
        let port = listener.local_addr().unwrap().port();
        let base = format!("http://127.0.0.1:{}/api", port);
        let body = r#"[{"id":"act-1","type":"commentCard","data":{"text":"Komentar satu"},"memberCreator":{"fullName":"Budi Santoso","username":"budi"},"date":"2026-11-28T10:00:00.000Z"},{"id":"act-2","type":"updateCard","data":{},"memberCreator":{"fullName":"Siti","username":"siti"},"date":"2026-11-28T11:00:00.000Z"}]"#;

        let handle = std::thread::spawn(move || {
            let (mut stream, _) = listener.accept().unwrap();
            stream
                .set_read_timeout(Some(std::time::Duration::from_secs(5)))
                .unwrap();
            let mut buf = Vec::new();
            let mut chunk = [0u8; 1024];
            loop {
                let n = stream.read(&mut chunk).unwrap();
                if n == 0 {
                    break;
                }
                buf.extend_from_slice(&chunk[..n]);
                if buf.windows(4).position(|w| w == b"\r\n\r\n").is_some() {
                    break;
                }
            }
            let req = String::from_utf8_lossy(&buf).to_string();
            let resp = format!(
                "HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: {}\r\n\r\n{}",
                body.len(),
                body
            );
            let _ = stream.write_all(resp.as_bytes());
            req
        });

        let r = TrelloApiService::fetch_comments(&base, "kunci", "token", "card-9");
        assert!(r.is_ok(), "fetch_comments gagal: {:?}", r.err());
        let comments = r.unwrap();
        assert_eq!(comments.len(), 2);
        assert_eq!(comments[0].action_type, "commentCard");
        assert_eq!(comments[0].data.text, "Komentar satu");
        assert_eq!(
            comments[0].member_creator.full_name.as_deref(),
            Some("Budi Santoso")
        );
        assert_eq!(comments[0].date, "2026-11-28T10:00:00.000Z");
        assert_eq!(comments[1].action_type, "updateCard");
        let req = handle.join().unwrap();
        assert!(
            req.starts_with("GET /api/cards/card-9/actions?key=kunci&token=token&filter=commentCard "),
            "request line salah: {}",
            req.lines().next().unwrap_or("")
        );
    }

    #[test]
    fn drag_new_index_follows_csharp_move_math() {
        // 5 kartu (0..4). Pindah 1 ke sebelum 3 → new 2.
        assert_eq!(drag_new_index(1, 3, true, 5), Some(2));
        // Pindah 1 ke sesudah 3 → new 3.
        assert_eq!(drag_new_index(1, 3, false, 5), Some(3));
        // Pindah 3 ke sebelum 1 → new 1.
        assert_eq!(drag_new_index(3, 1, true, 5), Some(1));
        // Pindah 3 ke sesudah 1 → new 2.
        assert_eq!(drag_new_index(3, 1, false, 5), Some(2));
        // Ke posisi sendiri = no-op; di luar jangkauan = no-op.
        assert_eq!(drag_new_index(2, 2, true, 5), None);
        assert_eq!(drag_new_index(2, 2, false, 5), None);
        assert_eq!(drag_new_index(0, 9, true, 5), None);
        assert_eq!(drag_new_index(9, 0, true, 5), None);
        assert_eq!(drag_new_index(0, 0, true, 0), None);
        // Pindah 0 ke sesudah terakhir (4) → new 4.
        assert_eq!(drag_new_index(0, 4, false, 5), Some(4));
        // Pindah terakhir (4) ke sebelum pertama (0) → new 0.
        assert_eq!(drag_new_index(4, 0, true, 5), Some(0));
    }

    #[test]
    fn compute_new_pos_follows_csharp_neighbors() {
        // Tengah: (10000 + 30000) / 2.
        assert_eq!(compute_new_pos(Some(10000.0), Some(30000.0)), 20000.0);
        // Pertama: berikut / 2.
        assert_eq!(compute_new_pos(None, Some(20000.0)), 10000.0);
        // Terakhir: sebelum + 10000.
        assert_eq!(compute_new_pos(Some(40000.0), None), 50000.0);
        // Sendirian: 10000.
        assert_eq!(compute_new_pos(None, None), 10000.0);
    }

    #[test]
    fn update_card_pos_puts_to_custom_base_url() {
        // PUT /cards/{id}?key=&token=&pos=... ke base custom.
        use std::io::{Read, Write};
        use std::net::TcpListener;

        let listener = TcpListener::bind("127.0.0.1:0").unwrap();
        let port = listener.local_addr().unwrap().port();
        let base = format!("http://127.0.0.1:{}/api", port);

        let handle = std::thread::spawn(move || {
            let (mut stream, _) = listener.accept().unwrap();
            stream
                .set_read_timeout(Some(std::time::Duration::from_secs(5)))
                .unwrap();
            let mut buf = Vec::new();
            let mut chunk = [0u8; 1024];
            loop {
                let n = stream.read(&mut chunk).unwrap();
                if n == 0 {
                    break;
                }
                buf.extend_from_slice(&chunk[..n]);
                if buf.windows(4).position(|w| w == b"\r\n\r\n").is_some() {
                    break;
                }
            }
            let req = String::from_utf8_lossy(&buf).to_string();
            let resp =
                b"HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: 2\r\n\r\n{}";
            let _ = stream.write_all(resp);
            req
        });

        let r = TrelloApiService::update_card_pos(&base, "kunci", "token", "card-9", 25000.0);
        assert!(r.is_ok(), "update_card_pos gagal: {:?}", r.err());
        let req = handle.join().unwrap();
        assert!(
            req.starts_with("PUT /api/cards/card-9?key=kunci&token=token&pos=25000 "),
            "request line salah: {}",
            req.lines().next().unwrap_or("")
        );
    }

    #[test]
    fn autocomplete_filter_empty_query_matches_all() {
        assert!(matches_autocomplete_filter("E. 5 EDITING", ""));
        assert!(matches_autocomplete_filter("E. 5 EDITING", "   "));
    }

    #[test]
    fn autocomplete_filter_contains_case_insensitive() {
        assert!(matches_autocomplete_filter("E. 5 EDITING", "edit"));
        assert!(matches_autocomplete_filter("E. 5 EDITING", "EDIT"));
        assert!(matches_autocomplete_filter("E. 5.3 REVISI EDITING", "revisi"));
        assert!(matches_autocomplete_filter(".51 EDITING SUSULAN", "51"));
        assert!(!matches_autocomplete_filter("E. 5 EDITING", "qc"));
        assert!(!matches_autocomplete_filter("ABENG", "xyz"));
    }

    #[test]
    fn checklist_done_name_uses_owner_or_user_default() {
        assert_eq!(checklist_done_name("abeng"), "#EDITING abeng");
        assert_eq!(checklist_done_name("  ABENG  "), "#EDITING ABENG");
        assert_eq!(checklist_done_name(""), "#EDITING USER");
        assert_eq!(checklist_done_name("   "), "#EDITING USER");
    }

    #[test]
    fn is_checklist_done_follows_csharp_name_rule() {
        // DONE = ada checklist bernama "#EDITING <owner>" (trim,
        // tak peka huruf) — C# TrelloCard.HasEditingChecklist.
        let names = vec!["QC ABENG".to_string(), "#EDITING abeng".to_string()];
        assert!(is_checklist_done(&names, "abeng"));
        assert!(is_checklist_done(&names, "ABENG"));
        assert!(is_checklist_done(&["  #editing ABENG ".to_string()], "abeng"));
        // Nama lain / tanpa checklist / owner beda = TODO — walau
        // semua item selesai, itu BUKAN aturan C#.
        assert!(!is_checklist_done(&["QC ABENG".to_string()], "abeng"));
        assert!(!is_checklist_done(&[], "abeng"));
        assert!(!is_checklist_done(&["#EDITING fenti".to_string()], "abeng"));
        assert!(!is_checklist_done(&["#EDITING".to_string()], "abeng"));
    }

    #[test]
    fn fetch_checklists_parses_groups_and_item_states() {
        // GET /cards/{id}/checklists -> array checklist + checkItems.
        use std::io::{Read, Write};
        use std::net::TcpListener;

        let listener = TcpListener::bind("127.0.0.1:0").unwrap();
        let port = listener.local_addr().unwrap().port();
        let base = format!("http://127.0.0.1:{}/api", port);
        let body = r##"[{"id":"cl-1","name":"QC ABENG","idCard":"card-9","checkItems":[{"id":"ci-1","name":"Crop foto","state":"complete","pos":10000},{"id":"ci-2","name":"Logo terlihat","state":"incomplete","pos":20000}]},{"id":"cl-2","name":"#EDITING ABENG","idCard":"card-9","checkItems":[]}]"##;

        let handle = std::thread::spawn(move || {
            let (mut stream, _) = listener.accept().unwrap();
            stream
                .set_read_timeout(Some(std::time::Duration::from_secs(5)))
                .unwrap();
            let mut buf = Vec::new();
            let mut chunk = [0u8; 1024];
            loop {
                let n = stream.read(&mut chunk).unwrap();
                if n == 0 {
                    break;
                }
                buf.extend_from_slice(&chunk[..n]);
                if buf.windows(4).position(|w| w == b"\r\n\r\n").is_some() {
                    break;
                }
            }
            let req = String::from_utf8_lossy(&buf).to_string();
            let resp = format!(
                "HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: {}\r\n\r\n{}",
                body.len(),
                body
            );
            let _ = stream.write_all(resp.as_bytes());
            req
        });

        let r = TrelloApiService::fetch_checklists(&base, "kunci", "token", "card-9");
        assert!(r.is_ok(), "fetch_checklists gagal: {:?}", r.err());
        let lists = r.unwrap();
        assert_eq!(lists.len(), 2);
        assert_eq!(lists[0].name, "QC ABENG");
        assert_eq!(lists[0].check_items.len(), 2);
        assert_eq!(lists[0].check_items[0].state, "complete");
        assert_eq!(lists[0].check_items[1].state, "incomplete");
        assert_eq!(lists[1].name, "#EDITING ABENG");
        let names: Vec<String> = lists.iter().map(|c| c.name.clone()).collect();
        assert!(is_checklist_done(&names, "abeng"));
        let req = handle.join().unwrap();
        assert!(
            req.starts_with("GET /api/cards/card-9/checklists?key=kunci&token=token&fields=id,name,idCard&checkItems=all&checkItem_fields=id,name,state,pos "),
            "request line salah: {}",
            req.lines().next().unwrap_or("")
        );
    }

    #[test]
    fn toggle_check_item_puts_state_to_custom_base_url() {
        // PUT /cards/{id}/checkItem/{itemId}?key=&token=&state=complete.
        use std::io::{Read, Write};
        use std::net::TcpListener;

        let listener = TcpListener::bind("127.0.0.1:0").unwrap();
        let port = listener.local_addr().unwrap().port();
        let base = format!("http://127.0.0.1:{}/api", port);

        let handle = std::thread::spawn(move || {
            let (mut stream, _) = listener.accept().unwrap();
            stream
                .set_read_timeout(Some(std::time::Duration::from_secs(5)))
                .unwrap();
            let mut buf = Vec::new();
            let mut chunk = [0u8; 1024];
            loop {
                let n = stream.read(&mut chunk).unwrap();
                if n == 0 {
                    break;
                }
                buf.extend_from_slice(&chunk[..n]);
                if buf.windows(4).position(|w| w == b"\r\n\r\n").is_some() {
                    break;
                }
            }
            let req = String::from_utf8_lossy(&buf).to_string();
            let resp =
                b"HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: 2\r\n\r\n{}";
            let _ = stream.write_all(resp);
            req
        });

        let r = TrelloApiService::toggle_check_item(&base, "kunci", "token", "card-9", "ci-2", true);
        assert!(r.is_ok(), "toggle_check_item gagal: {:?}", r.err());
        let req = handle.join().unwrap();
        assert!(
            req.starts_with("PUT /api/cards/card-9/checkItem/ci-2?key=kunci&token=token&state=complete "),
            "request line salah: {}",
            req.lines().next().unwrap_or("")
        );
    }

    #[test]
    fn duplicate_checklist_posts_with_source_and_name() {
        // POST /checklists?idCard=..&idChecklistSource=..&name=.. (+key/token).
        use std::io::{Read, Write};
        use std::net::TcpListener;

        let listener = TcpListener::bind("127.0.0.1:0").unwrap();
        let port = listener.local_addr().unwrap().port();
        let base = format!("http://127.0.0.1:{}/api", port);
        let body = r##"{"id":"cl-baru","name":"#EDITING ABENG","idCard":"card-9","checkItems":[{"id":"ci-9","name":"Crop foto","state":"complete","pos":10000}]}"##;

        let handle = std::thread::spawn(move || {
            let (mut stream, _) = listener.accept().unwrap();
            stream
                .set_read_timeout(Some(std::time::Duration::from_secs(5)))
                .unwrap();
            let mut buf = Vec::new();
            let mut chunk = [0u8; 1024];
            loop {
                let n = stream.read(&mut chunk).unwrap();
                if n == 0 {
                    break;
                }
                buf.extend_from_slice(&chunk[..n]);
                if buf.windows(4).position(|w| w == b"\r\n\r\n").is_some() {
                    break;
                }
            }
            let req = String::from_utf8_lossy(&buf).to_string();
            let resp = format!(
                "HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: {}\r\n\r\n{}",
                body.len(),
                body
            );
            let _ = stream.write_all(resp.as_bytes());
            req
        });

        let r = TrelloApiService::duplicate_checklist(
            &base,
            "kunci",
            "token",
            "card-9",
            Some("cl-1"),
            "#EDITING ABENG",
        );
        assert!(r.is_ok(), "duplicate_checklist gagal: {:?}", r.err());
        let created = r.unwrap();
        assert_eq!(created.id, "cl-baru");
        assert_eq!(created.name, "#EDITING ABENG");
        assert_eq!(created.check_items.len(), 1);
        let req = handle.join().unwrap();
        let first = req.lines().next().unwrap_or("").to_string();
        assert!(
            first.starts_with("POST /api/checklists?"),
            "request line salah: {}",
            first
        );
        for part in [
            "key=kunci",
            "token=token",
            "idCard=card-9",
            "idChecklistSource=cl-1",
            "name=%23EDITING+ABENG",
        ] {
            assert!(first.contains(part), "query kurang {}: {}", part, first);
        }
    }

    #[test]
    fn delete_checklist_deletes_to_custom_base_url() {
        // DELETE /checklists/{id}?key=&token=.
        use std::io::{Read, Write};
        use std::net::TcpListener;

        let listener = TcpListener::bind("127.0.0.1:0").unwrap();
        let port = listener.local_addr().unwrap().port();
        let base = format!("http://127.0.0.1:{}/api", port);

        let handle = std::thread::spawn(move || {
            let (mut stream, _) = listener.accept().unwrap();
            stream
                .set_read_timeout(Some(std::time::Duration::from_secs(5)))
                .unwrap();
            let mut buf = Vec::new();
            let mut chunk = [0u8; 1024];
            loop {
                let n = stream.read(&mut chunk).unwrap();
                if n == 0 {
                    break;
                }
                buf.extend_from_slice(&chunk[..n]);
                if buf.windows(4).position(|w| w == b"\r\n\r\n").is_some() {
                    break;
                }
            }
            let req = String::from_utf8_lossy(&buf).to_string();
            let resp =
                b"HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: 2\r\n\r\n{}";
            let _ = stream.write_all(resp);
            req
        });

        let r = TrelloApiService::delete_checklist(&base, "kunci", "token", "cl-1");
        assert!(r.is_ok(), "delete_checklist gagal: {:?}", r.err());
        let req = handle.join().unwrap();
        assert!(
            req.starts_with("DELETE /api/checklists/cl-1?key=kunci&token=token "),
            "request line salah: {}",
            req.lines().next().unwrap_or("")
        );
    }
}
