//! Helper komentar CommentWindow — audit paritas 4 Des 2026.
//!
//! Isi: (1) @mention — pindai `@query` + sisipkan `@username`,
//! ambil anggota board dari Trello; (2) lampiran komentar —
//! nama/tipe file + upload multipart ke Trello + sisip markdown
//! gambar; (3) preset Quick Reply — parse/simpan JSON +
//! tambah/hapus (maks 5, ala C# `CommentPresets`); (4) aktivitas
//! kartu — GET actions filter luas + rangkai teks ala C#
//! `BuildActivityText`.
//!
//! Semua fungsi di sini MURNI / blocking-HTTP polos (tanpa tipe
//! Slint) supaya bisa dipakai dari handler mana pun. File ini
//! TIDAK ter-wire sendiri — koordinator menambahkan `mod comment;`
//! di `src/main.rs` + handler di `ensure_comment_window` /
//! `show_comment_window` (snippet persis ada di laporan tugas
//! ini). Tanpa wiring, UI Slint-nya tetap aman: callback yang
//! belum di-wire = no-op, alur kirim komentar lama tetap jalan.
//!
//! Batasan yang disengaja (jujur, bukan pura-pura):
//! - Drag-and-drop file + paste gambar dari clipboard TIDAK ADA:
//!   Slint 1.19 tidak mengekspos drop file / clipboard gambar ke
//!   app — hanya picker file OS (Rust `platform::pick_file`).
//! - Thumbnail lampiran di Slint memuat dari path mentah — belum
//!   terverifikasi di Windows (mungkin perlu prefix `file://`);
//!   nama file + tombol hapus selalu tampil apa pun yang terjadi.
//! - Aktivitas diambil lewat SATU GET actions tambahan per buka
//!   window (di samping GET komentar yang sudah ada) — C# hanya
//!   1× GET lalu dipisah; penyatuan butuh ubah `trello_api.rs`
//!   (di luar area tugas ini).

// ============================================================
// @mention (C# HandleCommentTextChanged / FilterMembers /
// SelectMention di BaseTrelloListViewModel)
// ============================================================

/// Hasil pindai `@query` sebelum kursor.
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct MentionScan {
    /// true = ada `@query` aktif sebelum kursor (popup boleh buka).
    pub open: bool,
    /// Byte offset `@` di draft (-1 bila tidak ada).
    pub start: i32,
    /// Query setelah `@` ("" = tampilkan semua anggota).
    pub query: String,
}

/// Cari `@` terakhir sebelum kursor (berhenti di spasi / baris
/// baru / tab — persis C# `HandleCommentTextChanged`). `caret_byte`
/// = `cursor-position-byte-offset` TextInput Slint.
pub fn scan_mention(draft: &str, caret_byte: i32) -> MentionScan {
    let closed = MentionScan {
        open: false,
        start: -1,
        query: String::new(),
    };
    if draft.is_empty() || caret_byte <= 0 {
        return closed;
    }
    // Kursor harus di batas karakter (Slint menjaminnya); bila
    // tidak, mundur ke batas terdekat supaya slice aman.
    let mut caret = (caret_byte as usize).min(draft.len());
    while caret > 0 && !draft.is_char_boundary(caret) {
        caret -= 1;
    }
    let bytes = draft.as_bytes();
    let mut at: Option<usize> = None;
    let mut i = caret;
    while i > 0 {
        i -= 1;
        match bytes[i] {
            b'@' => {
                at = Some(i);
                break;
            }
            b' ' | b'\n' | b'\t' => break,
            _ => {}
        }
    }
    let Some(at) = at else {
        return closed;
    };
    MentionScan {
        open: true,
        start: at as i32,
        query: draft[at + 1..caret].to_string(),
    }
}

/// Cocok filter popup mention (C# `FilterMembers`: nama / username
/// mengandung query, tak peka huruf — pola sama seperti
/// `trello_api::matches_autocomplete_filter`).
pub fn mention_matches(username: &str, full_name: &str, query: &str) -> bool {
    let q = query.trim().to_lowercase();
    if q.is_empty() {
        return true;
    }
    username.to_lowercase().contains(&q) || full_name.to_lowercase().contains(&q)
}

/// Sisipkan `@username ` menggantikan `@query` (C#
/// `SelectMention`: `before + "@" + username + " " + after`).
/// `start`/`query` dari `scan_mention` — bila tidak konsisten,
/// draft dikembalikan apa adanya (jangan rusak teks user).
pub fn insert_mention(draft: &str, start: i32, query: &str, username: &str) -> String {
    if start < 0 {
        return draft.to_string();
    }
    let start = start as usize;
    if start > draft.len() || !draft.is_char_boundary(start) {
        return draft.to_string();
    }
    let after_end = start + query.len() + 1; // +1 untuk '@'
    if after_end > draft.len() || !draft.is_char_boundary(after_end) {
        return draft.to_string();
    }
    format!("{}@{username} {}", &draft[..start], &draft[after_end..])
}

/// Satu anggota board Trello (C# `TrelloMember`: fullName,
/// username, initials — GET /boards/{id}/members).
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct BoardMember {
    pub name: String,
    pub username: String,
    pub initial: String,
}

/// Inisial dari nama lengkap ("Alif Rahman" -> "AR", satu kata ->
/// huruf pertama, kosong -> "?"). Dipakai bila API tidak
/// mengembalikan `initials`.
pub fn initials_of(full_name: &str) -> String {
    let mut out = String::new();
    for w in full_name.split_whitespace() {
        if let Some(c) = w.chars().next() {
            out.push(c.to_ascii_uppercase());
        }
        if out.chars().count() >= 2 {
            break;
        }
    }
    if out.is_empty() {
        "?".to_string()
    } else {
        out
    }
}

fn endpoint(base_url: &str, path: &str) -> String {
    format!("{}{}", crate::trello_api::normalize_base_url(base_url), path)
}

/// Muat anggota satu board (C# `LoadBoardMembers`:
/// `GET /boards/{id}/members?fields=fullName,username,initials`).
/// Err = jangan tampilkan popup (bukan error keras — komentar
/// tetap bisa diketik tanpa mention).
pub fn fetch_board_members(
    base_url: &str,
    api_key: &str,
    token: &str,
    board_id: &str,
) -> Result<Vec<BoardMember>, String> {
    let client = crate::trello_api::shared_client()?;
    let url = format!(
        "{}?key={}&token={}&fields=fullName,username,initials",
        endpoint(base_url, &format!("/boards/{}", board_id.trim())),
        api_key.trim(),
        token.trim()
    );
    let res = client
        .get(&url)
        .send()
        .map_err(|e| format!("HTTP request gagal: {}", e))?;
    if !res.status().is_success() {
        return Err(format!("Gagal muat anggota board: {}", res.status()));
    }
    let value: serde_json::Value = res.json().map_err(|e| format!("JSON parse error: {}", e))?;
    let mut out = Vec::new();
    if let Some(arr) = value.as_array() {
        for el in arr {
            let name = el
                .get("fullName")
                .and_then(|v| v.as_str())
                .unwrap_or("")
                .to_string();
            let username = el
                .get("username")
                .and_then(|v| v.as_str())
                .unwrap_or("")
                .to_string();
            if name.is_empty() && username.is_empty() {
                continue;
            }
            let initial = el
                .get("initials")
                .and_then(|v| v.as_str())
                .filter(|s| !s.is_empty())
                .map(|s| s.to_string())
                .unwrap_or_else(|| initials_of(&name));
            out.push(BoardMember {
                name,
                username,
                initial,
            });
        }
    }
    Ok(out)
}

// ============================================================
// Lampiran komentar (C# PendingAttachmentItem / AddAttachment /
// SendComment — upload dulu, lalu POST komentar)
// ============================================================

/// Nama file dari satu path (Windows `\` maupun Unix `/`).
pub fn file_name_of(path: &str) -> String {
    let p = path.trim();
    let base = p
        .rsplit(['/', '\\'])
        .next()
        .unwrap_or(p);
    if base.is_empty() {
        p.to_string()
    } else {
        base.to_string()
    }
}

/// True bila path berekstensi gambar (C# `IsImageUrl` +
/// `GetMimeType` — dipakai thumbnail + sisip markdown gambar).
pub fn is_image_path(path: &str) -> bool {
    let lower = path.to_lowercase();
    let clean = lower.split(['?', '#']).next().unwrap_or(&lower);
    clean.ends_with(".png")
        || clean.ends_with(".jpg")
        || clean.ends_with(".jpeg")
        || clean.ends_with(".gif")
        || clean.ends_with(".webp")
        || clean.ends_with(".bmp")
}

/// MIME untuk upload (C# `GetMimeType`).
pub fn mime_of(path: &str) -> &'static str {
    let lower = path.to_lowercase();
    let ext = lower.rsplit('.').next().unwrap_or("");
    match ext {
        "jpg" | "jpeg" => "image/jpeg",
        "png" => "image/png",
        "gif" => "image/gif",
        "webp" => "image/webp",
        "bmp" => "image/bmp",
        "pdf" => "application/pdf",
        _ => "application/octet-stream",
    }
}

/// Sisipkan markdown gambar ke teks komentar (C#
/// `AppendImageMarkdown`: alt = nama file; teks kosong = hanya
/// markdown; selain itu sambung dengan baris kosong).
pub fn append_image_markdown(text: &str, url: &str, file_name: &str) -> String {
    let alt = if file_name.trim().is_empty() {
        "image"
    } else {
        file_name.trim()
    };
    let md = format!("![{alt}]({url})");
    if text.trim().is_empty() {
        md
    } else {
        format!("{}\n\n{}", text.trim_end(), md)
    }
}

/// Upload satu file jadi attachment kartu Trello
/// (`POST /cards/{id}/attachments`, multipart/form-data).
/// Mengembalikan URL hasil upload (field `url` respons).
///
/// reqwest di crate ini TANPA fitur `multipart` — body
/// multipart dibangun manual (boundary + part `file`).
pub fn upload_attachment(
    base_url: &str,
    api_key: &str,
    token: &str,
    card_id: &str,
    path: &str,
) -> Result<String, String> {
    let bytes = std::fs::read(path).map_err(|e| format!("Gagal baca file: {}", e))?;
    let name = file_name_of(path);
    let boundary = format!(
        "bmachine-{}-{}",
        std::process::id(),
        std::time::SystemTime::now()
            .duration_since(std::time::UNIX_EPOCH)
            .map(|d| d.as_nanos())
            .unwrap_or(0)
    );
    let mut body: Vec<u8> = Vec::new();
    body.extend_from_slice(format!("--{boundary}\r\n").as_bytes());
    body.extend_from_slice(
        format!(
            "Content-Disposition: form-data; name=\"file\"; filename=\"{name}\"\r\n"
        )
        .as_bytes(),
    );
    body.extend_from_slice(
        format!("Content-Type: {}\r\n\r\n", mime_of(path)).as_bytes(),
    );
    body.extend_from_slice(&bytes);
    body.extend_from_slice(format!("\r\n--{boundary}--\r\n").as_bytes());
    let client = reqwest::blocking::Client::builder()
        .timeout(std::time::Duration::from_secs(30))
        .build()
        .map_err(|e| e.to_string())?;
    let url = format!(
        "{}?key={}&token={}",
        endpoint(base_url, &format!("/cards/{}/attachments", card_id.trim())),
        api_key.trim(),
        token.trim()
    );
    let res = client
        .post(&url)
        .header(
            "Content-Type",
            format!("multipart/form-data; boundary={boundary}"),
        )
        .body(body)
        .send()
        .map_err(|e| format!("HTTP request gagal: {}", e))?;
    if !res.status().is_success() {
        return Err(format!("Gagal upload lampiran: {}", res.status()));
    }
    let value: serde_json::Value = res.json().map_err(|e| format!("JSON parse error: {}", e))?;
    Ok(value
        .get("url")
        .and_then(|v| v.as_str())
        .unwrap_or("")
        .to_string())
}

// ============================================================
// Preset Quick Reply (C# CommentPresets di DB, maks 5)
// ============================================================

/// Kunci DB preset (C# `_database.SetAsync("CommentPresets", …)` —
/// di Rust ditulis sebagai JSON array lewat `db.set` + dibaca
/// lewat `db.get_raw`, pola sama seperti `Settings.Notch.*`).
pub const PRESETS_DB_KEY: &str = "CommentPresets";

/// Seed bila DB belum punya preset — SAMA dengan 2 balasan yang
/// selama ini hardcode di UI, supaya tidak ada regresi.
pub const DEFAULT_PRESETS: [&str; 2] = ["Siap, diperbaiki.", "Sudah dicek."];

/// Parse isi DB: `None` (kunci belum ada) / JSON rusak -> seed
/// default; `"[]"` (user menghapus semua) -> tetap kosong.
pub fn parse_presets_json(raw: Option<&str>) -> Vec<String> {
    let Some(raw) = raw else {
        return DEFAULT_PRESETS.iter().map(|s| s.to_string()).collect();
    };
    match serde_json::from_str::<Vec<String>>(raw) {
        Ok(list) => list,
        Err(_) => DEFAULT_PRESETS.iter().map(|s| s.to_string()).collect(),
    }
}

/// Serialisasi preset untuk `db.set`.
pub fn presets_to_json(list: &[String]) -> String {
    serde_json::to_string(list).unwrap_or_else(|_| "[]".to_string())
}

/// Tambah preset (C# `AddCommentPreset`): kosong / sudah 5 ->
/// ditolak (false); selain itu masuk + true (pemanggil menyimpan).
pub fn add_preset(list: &mut Vec<String>, text: &str) -> bool {
    let t = text.trim();
    if t.is_empty() || list.len() >= 5 {
        return false;
    }
    list.push(t.to_string());
    true
}

/// Hapus preset ke-`idx` (false bila idx di luar jangkauan).
pub fn delete_preset(list: &mut Vec<String>, idx: usize) -> bool {
    if idx >= list.len() {
        return false;
    }
    list.remove(idx);
    true
}

// ============================================================
// Aktivitas kartu (C# LoadComments filter luas + IsActivity +
// BuildActivityText)
// ============================================================

/// Satu baris aktivitas untuk struct Slint `CardActivity`.
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct CardActivity {
    pub author: String,
    pub time: String,
    pub text: String,
    pub initial: String,
}

/// Filter actions C# `LoadComments` (komentar + semua aksi yang
/// dirender sebagai aktivitas).
const ACTIVITY_FILTER: &str = "commentCard,updateCard:idList,updateCard:closed,updateCard:name,updateCard:desc,updateCard:due,copyCard,moveCardToBoard,addMemberToCard,removeMemberFromCard,addAttachmentToCard,deleteAttachmentFromCard,addChecklistToCard,updateCheckItemStateOnCard,createCard";

fn json_str<'a>(v: &'a serde_json::Value, key: &str) -> &'a str {
    v.get(key).and_then(|x| x.as_str()).unwrap_or("")
}

/// Rangkai teks aktivitas — port 1:1 C# `BuildActivityText`
/// (termasuk keanehannya: `listAfter` string hampir tidak pernah
/// ada — Trello mengirim objek — jadi fallback-nya
/// `data.list.name`, persis C#).
pub fn activity_text(action_type: &str, el: &serde_json::Value) -> String {
    let who = el
        .get("memberCreator")
        .map(|mc| json_str(mc, "fullName"))
        .unwrap_or("");
    let data = el.get("data").cloned().unwrap_or(serde_json::Value::Null);
    let list_after = {
        let la = json_str(&data, "listAfter");
        if !la.is_empty() {
            la.to_string()
        } else {
            data.get("list")
                .map(|l| json_str(l, "name").to_string())
                .unwrap_or_default()
        }
    };
    let list_before = data
        .get("listBefore")
        .map(|lb| json_str(lb, "name").to_string())
        .unwrap_or_default();
    let member = data
        .get("member")
        .map(|m| json_str(m, "fullName").to_string())
        .unwrap_or_default();
    let check = data
        .get("checkItem")
        .map(|c| json_str(c, "name").to_string())
        .unwrap_or_default();
    match action_type {
        "updateCard" if !list_before.is_empty() && !list_after.is_empty() => {
            format!("{who} moved this card from {list_before} to {list_after}")
        }
        "updateCard" if data.get("closed").is_some() => {
            format!("{who} archived/unarchived this card")
        }
        "updateCard" => format!("{who} updated this card"),
        "copyCard" => format!("{who} copied this card"),
        "moveCardToBoard" => format!("{who} moved this card to another board"),
        "addMemberToCard" => format!("{who} added {member} to this card"),
        "removeMemberFromCard" => format!("{who} removed {member} from this card"),
        "addAttachmentToCard" => format!("{who} added an attachment to this card"),
        "deleteAttachmentFromCard" => {
            format!("{who} removed an attachment from this card")
        }
        "addChecklistToCard" => format!("{who} added a checklist to this card"),
        "updateCheckItemStateOnCard" => {
            format!("{who} completed \"{check}\" on this card")
        }
        "createCard" => format!("{who} created this card"),
        other => format!("{who} {other}"),
    }
}

/// Tanggal saja (YYYY-MM-DD) dari ISO-8601 — sama seperti
/// `api_comment_to_slint` untuk komentar.
fn date_only(iso: &str) -> String {
    if iso.len() >= 10 {
        iso[..10].to_string()
    } else {
        iso.to_string()
    }
}

/// Muat aktivitas kartu: GET actions filter luas, buang
/// `commentCard` (itu sudah dirender sebagai komentar), sisanya
/// jadi baris aktivitas. Server kantor mungkin 404 (di luar 5
/// endpoint spek) — pemanggil menampilkan catatan, bukan error
/// keras (pola sama seperti komentar).
pub fn fetch_card_activities(
    base_url: &str,
    api_key: &str,
    token: &str,
    card_id: &str,
) -> Result<Vec<CardActivity>, String> {
    let client = crate::trello_api::shared_client()?;
    let url = format!(
        "{}?key={}&token={}&filter={}&memberCreator=true&memberCreator_fields=fullName,initials",
        endpoint(base_url, &format!("/cards/{}/actions", card_id.trim())),
        api_key.trim(),
        token.trim(),
        ACTIVITY_FILTER
    );
    let res = client
        .get(&url)
        .send()
        .map_err(|e| format!("HTTP request gagal: {}", e))?;
    if !res.status().is_success() {
        return Err(format!("Gagal muat aktivitas: {}", res.status()));
    }
    let value: serde_json::Value = res.json().map_err(|e| format!("JSON parse error: {}", e))?;
    let mut out = Vec::new();
    if let Some(arr) = value.as_array() {
        for el in arr {
            let action_type = json_str(el, "type");
            if action_type.is_empty() || action_type == "commentCard" {
                continue;
            }
            let creator = el.get("memberCreator").cloned().unwrap_or_default();
            let name = json_str(&creator, "fullName").to_string();
            let username = json_str(&creator, "username").to_string();
            let author = if name.is_empty() { username } else { name };
            let initial = {
                let i = json_str(&creator, "initials");
                if i.is_empty() {
                    initials_of(&author)
                } else {
                    i.to_string()
                }
            };
            out.push(CardActivity {
                author,
                time: date_only(json_str(el, "date")),
                text: activity_text(action_type, el),
                initial,
            });
        }
    }
    Ok(out)
}

// ============================================================
// Tes unit (fungsi murni saja — tanpa jaringan)
// ============================================================

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn scan_mention_finds_query_before_caret() {
        let s = scan_mention("cek @ali lanjut", 8);
        assert!(s.open);
        assert_eq!(s.start, 4);
        assert_eq!(s.query, "ali");
    }

    #[test]
    fn scan_mention_empty_query_opens_with_all_members() {
        let s = scan_mention("halo @", 6);
        assert!(s.open);
        assert_eq!(s.query, "");
    }

    #[test]
    fn scan_mention_stops_at_space() {
        assert!(!scan_mention("halo @ali ", 10).open);
        assert!(!scan_mention("tanpa mention", 13).open);
        assert!(!scan_mention("", 0).open);
    }

    #[test]
    fn insert_mention_replaces_query_with_username() {
        assert_eq!(
            insert_mention("cek @ali lanjut", 4, "ali", "alif"),
            "cek @alif  lanjut"
        );
        assert_eq!(insert_mention("halo @", 5, "", "surya"), "halo @surya ");
        // Start tidak konsisten -> draft utuh.
        assert_eq!(insert_mention("abc", 99, "x", "y"), "abc");
    }

    #[test]
    fn mention_matches_is_case_insensitive_contains() {
        assert!(mention_matches("alif", "Alif Rahman", "ALI"));
        assert!(mention_matches("alif", "Alif Rahman", "rahm"));
        assert!(mention_matches("alif", "Alif Rahman", ""));
        assert!(!mention_matches("alif", "Alif Rahman", "surya"));
    }

    #[test]
    fn initials_cover_one_and_two_words() {
        assert_eq!(initials_of("Alif Rahman"), "AR");
        assert_eq!(initials_of("surya"), "S");
        assert_eq!(initials_of(""), "?");
    }

    #[test]
    fn file_name_and_image_detection() {
        assert_eq!(file_name_of(r"C:\Foto\crop 1.png"), "crop 1.png");
        assert_eq!(file_name_of("/home/x/a.pdf"), "a.pdf");
        assert!(is_image_path("foto.PNG"));
        assert!(!is_image_path("doc.pdf"));
        assert_eq!(mime_of("x.pdf"), "application/pdf");
    }

    #[test]
    fn image_markdown_appends_with_blank_line() {
        assert_eq!(
            append_image_markdown("", "https://x/u.png", "u.png"),
            "![u.png](https://x/u.png)"
        );
        assert_eq!(
            append_image_markdown("cek ini", "https://x/u.png", "u.png"),
            "cek ini\n\n![u.png](https://x/u.png)"
        );
    }

    #[test]
    fn presets_seed_default_and_max_five() {
        assert_eq!(parse_presets_json(None), vec!["Siap, diperbaiki.", "Sudah dicek."]);
        assert_eq!(parse_presets_json(Some("[]")), Vec::<String>::new());
        assert_eq!(
            parse_presets_json(Some("[\"a\"]")),
            vec!["a".to_string()]
        );
        let mut list = parse_presets_json(None);
        assert!(add_preset(&mut list, "baru"));
        assert!(!add_preset(&mut list, "  "));
        for i in 0..2 {
            assert!(add_preset(&mut list, &format!("p{i}")));
        }
        assert_eq!(list.len(), 5);
        assert!(!add_preset(&mut list, "kelebihan"));
        assert!(delete_preset(&mut list, 0));
        assert_eq!(list.len(), 4);
        assert!(!delete_preset(&mut list, 99));
        assert_eq!(presets_to_json(&list), serde_json::to_string(&list).unwrap());
    }

    #[test]
    fn activity_text_matches_csharp_build_activity_text() {
        let el: serde_json::Value = serde_json::json!({
            "memberCreator": {"fullName": "Alif"},
            "data": {
                "listBefore": {"name": "EDITING"},
                "list": {"name": "REVISION"},
                "listAfter": {"id": "x"}
            }
        });
        assert_eq!(
            activity_text("updateCard", &el),
            "Alif moved this card from EDITING to REVISION"
        );
        let el2: serde_json::Value = serde_json::json!({
            "memberCreator": {"fullName": "Surya"},
            "data": {"checkItem": {"name": "Crop foto"}}
        });
        assert_eq!(
            activity_text("updateCheckItemStateOnCard", &el2),
            "Surya completed \"Crop foto\" on this card"
        );
        let el3: serde_json::Value = serde_json::json!({
            "memberCreator": {"fullName": "Alif"},
            "data": {"closed": true}
        });
        assert_eq!(
            activity_text("updateCard", &el3),
            "Alif archived/unarchived this card"
        );
    }

    // Bentuk JSON Trello asli terwakili di tes di atas; fungsi
    // jaringan (fetch_*) TIDAK dites unit — butuh server tiruan
    // (pola trello_api.rs: tes server TCP lokal).
}
