// Fingerprint + anchor-guard + draft store untuk Spreadsheet —
// port dari C# (SpreadsheetRowFingerprint.cs, SpreadsheetRowAnchorGuard.cs,
// SpreadsheetDraft.cs). Dipakai alur Simpan/Muat Ulang spreadsheet.
//
// Aturan C# yang ditiru persis:
// - Sidik jari = gabungan SELURUH nilai kolom baris (dipisah \u{1f});
//   kolom kunci tunggal tidak cukup karena satu NO FAKTUR bisa menempati
//   beberapa baris (70% baris), jadi pergeseran 1 baris tidak terlihat.
// - Guard: sebelum menulis, baca ulang range sheet lalu bandingkan sidik
//   jari tiap baris yang berubah dengan sidik jari saat dimuat. Baris
//   yang seluruhnya kosong dilewati (tidak bisa jadi jangkar).
// - Pesan guard DINAMIS (Describe): menyebut NO FAKTUR baris yang
//   bergeser + kolom yang berubah (nama + nilai lama vs baru) — bukan
//   nilai hardcode, dan bukan pengenal baris yang sama di kedua sisi.
// - Draft dipersist ke SQLite key "Spreadsheet.Draft" (JSON array, skema
//   C# + `RowKey`). Saat reload, draft hanya DITERAPKAN bila nilai
//   asli sel di sheet masih sama; draft yang tidak bisa diterapkan tetap
//   tersimpan sebagai sisa dan dicoba lagi di reload berikutnya (BUKAN
//   dibuang — koreksi premis DESIGN_SYSTEM.md §19.9 butir 5).
//
// ANTI-MENCLOK (abeng 28 Nov 00:25, mengikat): baris dikenali dari
// kunci tetap (NO FAKTUR, kolom kunci — `key_column`), BUKAN nomor
// baris. Draft + jangkar menyimpan `row_key`; penerapan draft mencari
// baris berdasarkan kunci, jadi sisipan baris di atas tidak bisa
// menggeser edit ke order lain. Draft lama tanpa kunci (RowKey kosong)
// TIDAK PERNAH diterapkan berdasarkan posisi — tetap jadi sisa.

use serde::{Deserialize, Serialize};

/// Kunci DB untuk draft (sama dengan C# SpreadsheetDraftStore.StorageKey).
pub const DRAFT_KEY: &str = "Spreadsheet.Draft";
/// Kunci DB untuk snapshot sheet terakhir yang dimuat ("sheet truth"
/// lokal — sumber baca-ulang guard saat tidak ada koneksi Sheets live).
pub const SNAPSHOT_KEY: &str = "Spreadsheet.SheetSnapshot";

const SEPARATOR: char = '\u{1f}';

/// Sidik jari satu baris dari nilai-nilai selnya.
pub fn fingerprint_from_values(values: &[String], column_count: usize) -> String {
    if column_count == 0 {
        return String::new();
    }
    let mut parts: Vec<&str> = Vec::with_capacity(column_count);
    for i in 0..column_count {
        parts.push(values.get(i).map(|s| s.as_str()).unwrap_or(""));
    }
    parts.join(&SEPARATOR.to_string())
}

/// True bila semua kolom kosong — baris seperti ini tidak bisa dipakai
/// sebagai jangkar.
pub fn fingerprint_is_empty(fingerprint: &str) -> bool {
    fingerprint.is_empty()
        || fingerprint
            .chars()
            .filter(|c| *c != SEPARATOR)
            .all(|c| c.is_whitespace())
}

/// Nilai pertama yang tidak kosong, dipakai untuk pesan yang bisa dibaca
/// manusia.
pub fn fingerprint_display(fingerprint: &str) -> String {
    if fingerprint.is_empty() {
        return String::new();
    }
    for part in fingerprint.split(SEPARATOR) {
        if !part.trim().is_empty() {
            return part.trim().to_string();
        }
    }
    String::new()
}

/// Jangkar identitas satu baris: kunci tetap baris (NO FAKTUR — nilai
/// kolom kunci saat dimuat; kosong bila baris belum punya kunci),
/// nomor baris sheet (1-based, hanya untuk pesan fallback), sidik jari
/// seluruh baris saat dimuat, dan nilai tampilan (untuk pesan).
#[derive(Debug, Clone, PartialEq)]
pub struct RowAnchor {
    pub sheet_row_number: i32,
    pub row_key: String,
    pub fingerprint: String,
    pub display: String,
}

#[derive(Debug, Clone, PartialEq)]
pub struct AnchorMismatch {
    pub sheet_row_number: i32,
    /// Kunci baris (NO FAKTUR) bila diketahui; kosong = jangkar lama
    /// tanpa kunci.
    pub row_key: String,
    pub expected_display: String,
    pub actual_display: String,
    /// Kolom yang berubah: (indeks kolom, nilai saat dimuat, nilai
    /// di sheet sekarang). Kosong bila baris tidak ditemukan lagi.
    pub changed: Vec<(usize, String, String)>,
}

/// Kolom-kolom yang berbeda antara dua baris (per indeks kolom).
fn changed_columns(expected: &[String], actual: &[String], column_count: usize) -> Vec<(usize, String, String)> {
    let mut out = Vec::new();
    for i in 0..column_count {
        let e = expected.get(i).map(|s| s.as_str()).unwrap_or("");
        let a = actual.get(i).map(|s| s.as_str()).unwrap_or("");
        if e != a {
            out.push((i, e.to_string(), a.to_string()));
        }
    }
    out
}

/// Bandingkan setiap jangkar dengan nilai sheet yang baru dibaca.
/// `sheet_values` adalah hasil bacaan mulai `first_sheet_row`
/// (indeks 0 = baris `first_sheet_row`). Baris yang seluruhnya kosong
/// dilewati karena tidak bisa dipakai sebagai jangkar.
pub fn find_mismatches(
    anchors: &[RowAnchor],
    sheet_values: Option<&[Vec<String>]>,
    first_sheet_row: i32,
    column_count: usize,
) -> Vec<AnchorMismatch> {
    let mut mismatches = Vec::new();
    if first_sheet_row < 1 {
        return mismatches;
    }
    for anchor in anchors {
        if fingerprint_is_empty(&anchor.fingerprint) {
            continue;
        }
        let index = anchor.sheet_row_number - first_sheet_row;
        let row: Option<&Vec<String>> =
            if index >= 0 {
                sheet_values.and_then(|v| v.get(index as usize))
            } else {
                None
            };
        let actual_fp = match row {
            Some(r) => fingerprint_from_values(r, column_count),
            None => fingerprint_from_values(&[], column_count),
        };
        if actual_fp == anchor.fingerprint {
            continue;
        }
        let actual_display = match row {
            Some(r) => r
                .iter()
                .find(|c| !c.trim().is_empty())
                .map(|c| c.trim().to_string())
                .unwrap_or_default(),
            None => String::new(),
        };
        // Nilai baris saat dimuat, direkonstruksi dari sidik jari
        // (sidik jari menyimpan seluruh nilai kolom, dipisah \u{1f}).
        let expected_row: Vec<String> = anchor
            .fingerprint
            .split(SEPARATOR)
            .map(|s| s.to_string())
            .collect();
        let changed = match row {
            Some(r) => changed_columns(&expected_row, r, column_count),
            None => Vec::new(),
        };
        mismatches.push(AnchorMismatch {
            sheet_row_number: anchor.sheet_row_number,
            row_key: anchor.row_key.clone(),
            expected_display: anchor.display.clone(),
            actual_display,
            changed,
        });
    }
    mismatches
}

/// Varian kunci-tetap dari `find_mismatches` (ANTI-MENCLOK): baris
/// dicari berdasarkan `row_key` (NO FAKTUR) di kolom `key_col`, bukan
/// nomor baris — sisipan/hapusan baris di atas tidak menggeser
/// perbandingan. Jangkar tanpa kunci dicek berdasarkan posisi seperti
/// biasa. Baris yang kuncinya tidak ditemukan lagi = mismatch
/// (baris dihapus/dipindah di luar). `sheet_values` mulai dari
/// `first_sheet_row` (sama seperti `find_mismatches`).
pub fn find_mismatches_by_key(
    anchors: &[RowAnchor],
    sheet_values: &[Vec<String>],
    key_col: usize,
    column_count: usize,
    first_sheet_row: i32,
) -> Vec<AnchorMismatch> {
    let mut mismatches = Vec::new();
    for anchor in anchors {
        if fingerprint_is_empty(&anchor.fingerprint) {
            continue;
        }
        let expected_row: Vec<String> = anchor
            .fingerprint
            .split(SEPARATOR)
            .map(|s| s.to_string())
            .collect();
        if anchor.row_key.is_empty() {
            // Jangkar lama tanpa kunci: fallback posisi.
            let idx = anchor.sheet_row_number - first_sheet_row;
            let row = if idx >= 0 {
                sheet_values.get(idx as usize)
            } else {
                None
            };
            let actual_fp = row
                .map(|r| fingerprint_from_values(r, column_count))
                .unwrap_or_else(|| fingerprint_from_values(&[], column_count));
            if actual_fp == anchor.fingerprint {
                continue;
            }
            mismatches.push(AnchorMismatch {
                sheet_row_number: anchor.sheet_row_number,
                row_key: String::new(),
                expected_display: anchor.display.clone(),
                actual_display: row
                    .and_then(|r| r.iter().find(|c| !c.trim().is_empty()))
                    .map(|c| c.trim().to_string())
                    .unwrap_or_default(),
                changed: row
                    .map(|r| changed_columns(&expected_row, r, column_count))
                    .unwrap_or_default(),
            });
            continue;
        }
        let found = sheet_values
            .iter()
            .find(|r| r.get(key_col).map(|s| s.as_str()) == Some(anchor.row_key.as_str()));
        let Some(row) = found else {
            mismatches.push(AnchorMismatch {
                sheet_row_number: anchor.sheet_row_number,
                row_key: anchor.row_key.clone(),
                expected_display: anchor.display.clone(),
                actual_display: String::new(),
                changed: Vec::new(),
            });
            continue;
        };
        if fingerprint_from_values(row, column_count) == anchor.fingerprint {
            continue;
        }
        mismatches.push(AnchorMismatch {
            sheet_row_number: anchor.sheet_row_number,
            row_key: anchor.row_key.clone(),
            expected_display: anchor.display.clone(),
            actual_display: row
                .iter()
                .find(|c| !c.trim().is_empty())
                .map(|c| c.trim().to_string())
                .unwrap_or_default(),
            changed: changed_columns(&expected_row, row, column_count),
        });
    }
    mismatches
}

/// Pesan siap tampil untuk pengguna, menyebut baris pertama yang bergeser.
/// Sama dengan C# SpreadsheetRowAnchorGuard.Describe() — tapi menyebut
/// NO FAKTUR + kolom yang berubah (nama kolom dari `headers`, nilai lama
/// vs baru), bukan pengenal baris yang sama di kedua sisi.
pub fn describe_mismatches(mismatches: &[AnchorMismatch], headers: &[String]) -> String {
    let first = &mismatches[0];
    let more = if mismatches.len() > 1 {
        format!(" (dan {} baris lain)", mismatches.len() - 1)
    } else {
        String::new()
    };
    let who = if !first.row_key.is_empty() {
        format!("NO FAKTUR {}", first.row_key)
    } else {
        format!("baris {}", first.sheet_row_number)
    };
    let what = if first.changed.is_empty() {
        // Baris hilang dari sheet (kunci tidak ditemukan lagi).
        if first.actual_display.is_empty() {
            format!("{} tidak ditemukan lagi di sheet", who)
        } else {
            format!(
                "{} di sheet berisi '{}', sedangkan yang dimuat '{}'",
                who, first.actual_display, first.expected_display
            )
        }
    } else {
        // Sebut kolom yang berubah: nama + nilai lama vs baru.
        let mut parts: Vec<String> = Vec::new();
        for (col, expected, actual) in first.changed.iter().take(2) {
            let name = headers
                .get(*col)
                .map(|h| h.as_str())
                .filter(|h| !h.is_empty())
                .unwrap_or("kolom");
            parts.push(format!(
                "kolom {} berisi '{}', sedangkan yang dimuat '{}'",
                name, actual, expected
            ));
        }
        if first.changed.len() > 2 {
            parts.push(format!("dan {} kolom lain", first.changed.len() - 2));
        }
        format!("{} sudah berubah di sheet: {}", who, parts.join("; "))
    };
    format!(
        "Data di sheet sudah berubah sejak terakhir dimuat{}: {}. Simpan dibatalkan agar data tidak salah baris \u{2014} klik Muat Ulang; edit Anda tetap tersimpan sebagai draft dan dipulihkan setelah muat ulang.",
        more, what
    )
}

// ================= Filter + copy/paste (paritas C# 4 Des 2026) =================
// Port `SpreadsheetViewModel.FilterRows` (teks + tanggal) dan
// `CopyId` (menu "Copy Row ID") — dipakai tampilan + Simpan agar
// pemetaan baris jendela -> baris absolut TIDAK PERNAH memakai
// posisi jendela saat filter aktif (ANTI-MENCLOK).

/// Indeks baris `rows` yang lolos filter C# FilterRows:
/// (1) teks — potongan dipisah " AND " / " and " (case-sensitive
/// seperti C#), tiap potongan harus cocok; potongan `kolom:nilai`
/// mencari di kolom yang headernya mengandung nama kolom
/// (case-insensitive), bila tidak ada kolom yang cocok fallback ke
/// semua sel dengan teks lengkap potongan; tanpa ':' cari di semua
/// sel (contains, case-insensitive). (2) tanggal — nilai kolom
/// "ORDER TIME" harus diawali `yyyy-MM-dd`; bila tidak ada kolom
/// ORDER TIME, filter tanggal diabaikan (seperti C#).
/// `date_filter`: Some("yyyy-MM-dd") atau None.
pub fn filter_row_indices(
    rows: &[Vec<String>],
    headers: &[String],
    query: &str,
    date_filter: Option<&str>,
) -> Vec<usize> {
    let parts = split_and_parts(query);
    let time_col = date_filter
        .and_then(|_| headers.iter().position(|h| h.to_uppercase().contains("ORDER TIME")));
    let mut out = Vec::new();
    for (idx, row) in rows.iter().enumerate() {
        if let (Some(df), Some(tc)) = (date_filter, time_col) {
            let v = row.get(tc).map(|s| s.as_str()).unwrap_or("");
            if !v.starts_with(df) {
                continue;
            }
        }
        let mut ok = true;
        for p in &parts {
            if !row_matches_part(row, headers, p) {
                ok = false;
                break;
            }
        }
        if ok {
            out.push(idx);
        }
    }
    out
}

/// Pisah query seperti C# `Split([" AND ", " and "])`.
fn split_and_parts(query: &str) -> Vec<String> {
    let mut parts = vec![query.to_string()];
    for sep in [" AND ", " and "] {
        let mut next = Vec::new();
        for p in parts {
            for s in p.split(sep) {
                next.push(s.to_string());
            }
        }
        parts = next;
    }
    parts
        .into_iter()
        .map(|p| p.trim().to_string())
        .filter(|p| !p.is_empty())
        .collect()
}

/// Satu potongan pencarian cocok di satu baris?
fn row_matches_part(row: &[String], headers: &[String], part: &str) -> bool {
    let lower = part.to_lowercase();
    if let Some(ci) = lower.find(':') {
        if ci > 0 {
            let col_name = lower[..ci].trim();
            let search = lower[ci + 1..].trim();
            let targets: Vec<usize> = headers
                .iter()
                .enumerate()
                .filter(|(_, h)| h.to_lowercase().contains(col_name))
                .map(|(i, _)| i)
                .collect();
            if !targets.is_empty() {
                return targets.iter().any(|&c| {
                    row.get(c)
                        .map(|v| v.to_lowercase().contains(search))
                        .unwrap_or(false)
                });
            }
            // Fallback C#: cari teks lengkap (termasuk ':') di semua sel.
        }
    }
    row.iter().any(|v| v.to_lowercase().contains(&lower))
}

/// Teks untuk Ctrl+C: bila > 1 baris terpilih, nilai kolom fokus
/// baris-baris terpilih (satu per baris, ala Excel); bila satu baris,
/// nilai sel aktif. Dipakai copy-cells (Rust membacanya dari grid
/// jendela + menulis clipboard via platform::copy_to_clipboard).
pub fn copy_selection_text(
    grid: &[Vec<String>],
    focus_col: usize,
    selected: &[bool],
    active_row: usize,
    active_col: usize,
) -> String {
    let sel_count = selected.iter().filter(|s| **s).count();
    if sel_count > 1 {
        let mut lines = Vec::new();
        for (r, s) in selected.iter().enumerate() {
            if *s {
                lines.push(
                    grid.get(r)
                        .and_then(|row| row.get(focus_col))
                        .cloned()
                        .unwrap_or_default(),
                );
            }
        }
        lines.join("\n")
    } else {
        grid.get(active_row)
            .and_then(|row| row.get(active_col))
            .cloned()
            .unwrap_or_default()
    }
}

/// ID baris untuk "SALIN ID" (C# CopyId): kolom pertama yang
/// headernya mengandung "ID" (case-insensitive — C# case-sensitive
/// "ID", header kantor huruf besar semua); bila tidak ada, kolom
/// kunci; bila kosong juga, "".
pub fn copy_row_id(row: &[String], headers: &[String], key_col: Option<usize>) -> String {
    if let Some(i) = headers
        .iter()
        .position(|h| h.to_uppercase().contains("ID"))
    {
        if let Some(v) = row.get(i) {
            if !v.trim().is_empty() {
                return v.clone();
            }
        }
    }
    match key_col {
        Some(k) => row.get(k).cloned().unwrap_or_default(),
        None => String::new(),
    }
}

/// Pecah teks clipboard jadi nilai per baris (Ctrl+V): pisah
/// baris, buang ekor kosong (salinan Excel diakhiri newline), tiap
/// baris ambil kolom pertama bila ada Tab (tempel satu kolom).
pub fn parse_paste_lines(text: &str) -> Vec<String> {
    let mut lines: Vec<String> = text
        .split('\n')
        .map(|l| {
            let l = l.strip_suffix('\r').unwrap_or(l);
            l.split('\t').next().unwrap_or("").to_string()
        })
        .collect();
    while lines.last().map(|l| l.is_empty()).unwrap_or(false) {
        lines.pop();
    }
    lines
}

/// Satu perubahan yang belum dikirim ke sheet (skema JSON C# +
/// `RowKey` — kunci tetap baris, ANTI-MENCLOK). Draft lama tanpa
/// `RowKey` tetap bisa dibaca (`#[serde(default)]` -> kunci kosong)
/// tapi TIDAK PERNAH diterapkan berdasarkan posisi.
#[derive(Debug, Clone, PartialEq, Serialize, Deserialize)]
pub struct DraftEntry {
    #[serde(rename = "SheetId")]
    pub sheet_id: String,
    #[serde(rename = "SheetName")]
    pub sheet_name: String,
    #[serde(rename = "SheetRowNumber")]
    pub sheet_row_number: i32,
    #[serde(rename = "RowKey", default)]
    pub row_key: String,
    #[serde(rename = "ColumnIndex")]
    pub column_index: i32,
    #[serde(rename = "OriginalValue")]
    pub original_value: String,
    #[serde(rename = "Value")]
    pub value: String,
}

pub fn serialize_drafts(entries: &[DraftEntry]) -> String {
    if entries.is_empty() {
        return String::new();
    }
    serde_json::to_string(entries).unwrap_or_default()
}

/// Data rusak / format lama: jangan sampai menghalangi load spreadsheet.
pub fn deserialize_drafts(json: &str) -> Vec<DraftEntry> {
    if json.trim().is_empty() {
        return Vec::new();
    }
    serde_json::from_str(json).unwrap_or_default()
}

/// Terapkan draft ke baris yang baru dimuat (mutasi `rows` di tempat).
/// Baris dicari berdasarkan `row_key` (kunci tetap, mis. NO FAKTUR)
/// di kolom `key_column` — BUKAN nomor baris, jadi sisipan baris di
/// atas tidak menggeser draft ke order lain (ANTI-MENCLOK). Draft
/// hanya diterapkan bila sel masih berisi nilai asli yang sama; draft
/// yang kuncinya kosong (format lama) atau tidak ditemukan, atau
/// nilainya sudah berubah, dikembalikan sebagai sisa (tidak menimpa
/// data orang lain). Mengembalikan (diterapkan, sisa).
pub fn apply_drafts(
    drafts: &[DraftEntry],
    sheet_id: &str,
    rows: &mut [Vec<String>],
    column_count: usize,
    first_sheet_row: i32,
    key_column: Option<usize>,
) -> (Vec<DraftEntry>, Vec<DraftEntry>) {
    let mut applied: Vec<DraftEntry> = Vec::new();
    let mut remaining = Vec::new();
    for draft in drafts {
        if draft.sheet_id != sheet_id {
            continue;
        }
        if draft.column_index < 0 || draft.column_index as usize >= column_count {
            remaining.push(draft.clone());
            continue;
        }
        // Tanpa kunci tetap, draft TIDAK diterapkan berdasarkan posisi
        // (celah menclok: nilai "DONE"/"1" berulang di banyak baris).
        let Some(key_col) = key_column else {
            remaining.push(draft.clone());
            continue;
        };
        if draft.row_key.is_empty() {
            remaining.push(draft.clone());
            continue;
        }
        let Some(row) = rows
            .iter_mut()
            .find(|r| r.get(key_col).map(|s| s.as_str()) == Some(draft.row_key.as_str()))
        else {
            remaining.push(draft.clone());
            continue;
        };
        if (draft.column_index as usize) >= row.len() {
            remaining.push(draft.clone());
            continue;
        }
        let cell_original = row[draft.column_index as usize].clone();
        if cell_original != draft.original_value {
            remaining.push(draft.clone());
            continue;
        }
        row[draft.column_index as usize] = draft.value.clone();
        applied.push(draft.clone());
    }
    let _ = first_sheet_row; // nomor baris hanya untuk pesan/kompat.
    (applied, remaining)
}

/// Status baris sheet terakhir yang dimuat (snapshot lokal).
#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct SheetSnapshot {
    #[serde(rename = "SheetId")]
    pub sheet_id: String,
    #[serde(rename = "SheetName")]
    pub sheet_name: String,
    #[serde(rename = "Rows")]
    pub rows: Vec<Vec<String>>,
    /// Header kolom snapshot (28 Nov 2026 — supaya setelah sesi live,
    /// restart offline tetap menampilkan data terakhir dengan header
    /// yang benar, bukan 7 kolom lokal). Kosong = snapshot lama.
    #[serde(default)]
    pub headers: Vec<String>,
    /// Indeks kolom kunci (NO FAKTUR) snapshot.
    #[serde(default)]
    pub key_column: Option<usize>,
    /// Nomor baris sheet (1-based) baris data pertama snapshot.
    #[serde(default = "default_first_sheet_row")]
    pub first_sheet_row: i32,
}

fn default_first_sheet_row() -> i32 {
    1
}

/// State spreadsheet yang dipegang Rust (satu sheet logis, dipakai
/// bersama oleh tampilan embedded + window).
pub struct SpreadsheetState {
    pub sheet_id: String,
    pub sheet_name: String,
    pub first_sheet_row: i32,
    pub column_count: usize,
    /// Indeks kolom kunci tetap baris (NO FAKTUR — untuk sheet kantor
    /// kolom A = 0). None = model tanpa kunci (draft tidak bisa
    /// diterapkan — lihat `apply_drafts`).
    pub key_column: Option<usize>,
    /// Nama header per kolom (untuk pesan guard yang menyebut nama kolom).
    pub headers: Vec<String>,
    /// Definisi kolom yang sedang tampil (lokal 7 kolom atau dinamis
    /// dari header sheet live). Sumber kunci / jenis / lebar grid.
    pub columns: Vec<crate::sheet_model::DynColumn>,
    /// True bila grid berasal dari Sheets API live (bukan snapshot
    /// lokal). Menentukan pesan status + jalur simpan.
    pub live: bool,
    /// Paging: Slint hanya merender satu jendela baris (Slint tidak
    /// memvirtualisasi seperti DataGrid C# — 16.308 baris × 20 kolom
    /// tidak bisa jadi elemen). Rust memegang seluruh `loaded`,
    /// jendela = `loaded[page_start..page_start+page_size]`.
    pub page_start: usize,
    pub page_size: usize,
    /// Baris seperti saat dimuat (nilai asli; sumber jangkar).
    pub loaded: Vec<Vec<String>>,
    pub anchors: Vec<RowAnchor>,
    pub drafts: Vec<DraftEntry>,
    /// Simpan live sedang dalam flight (thread fetch/push) — dipakai
    /// mencegah Simpan ganda + Muat Ulang bersamaan (28 Nov 2026).
    /// Edit sel TIDAK diblokir selama flight; draft yang masuk selama
    /// flight dipertahankan di tick SavePushed (lihat main.rs).
    pub saving_live: bool,
    /// Filter tampil (paritas C# 4 Des 2026 — sesi saja, tidak
    /// dipersist): teks pencarian + tanggal (yyyy-MM-dd, Some =
    /// filter TODAY atau tanggal lain). Filter TIDAK mengubah
    /// `loaded` — jendela dihitung dari indeks (lihat view_window).
    pub search_query: String,
    pub date_filter: Option<String>,
    /// Kolom tersembunyi per indeks (C# Spreadsheet.HiddenColumns —
    /// dipersist main.rs sebagai indeks dipisah koma). true =
    /// tersembunyi; lebar tampil 0 (lihat display_columns).
    pub hidden: Vec<bool>,
    /// Baris baru dari tombol +BARIS yang belum disimpan (4 Des 2026).
    /// Dulu baris baru hanya ditempel ke model yang didorong (lihat
    /// `add_sheet_row` lama) sehingga lenyap saat re-push apa pun;
    /// kini barisnya tinggal di state dan `sheet_display_rows`
    /// menempelkannya di akhir tiap tampilan sampai Simpan (saat itu
    /// `commit_save` memindahkannya ke `loaded`) atau Muat Ulang.
    /// Edit sel di baris ini ditulis langsung ke sini oleh
    /// `record_edit` — BUKAN draft, karena draft tanpa `row_key`
    /// tidak pernah diterapkan ulang (`apply_drafts`, ANTI-MENCLOK).
    pub pending_rows: Vec<Vec<String>>,
    /// Zoom grid milik state (0,5–3,0; dari DB
    /// `Configs.Spreadsheet.ZoomLevel`) — didorong ulang ke kedua
    /// tampilan tiap push grid supaya re-push tidak pernah mereset
    /// zoom ke 100% (laporan 4 Des 2026 butir 2b).
    pub zoom_level: f32,
    /// Lebar kolom saat dimuat (SEBELUM override DB — dipakai
    /// changed_widths untuk sinkronisasi lebar ke sheet, seperti C#
    /// OriginalWidthPixels dari metadata; diisi main.rs di
    /// apply_live_to_state).
    pub loaded_widths: Vec<f32>,
    /// Cache indeks jendela terakhir (posisi jendela -> indeks
    /// absolut) — dipakai view_row_absolute supaya edit/fill/clear
    /// saat filter aktif TIDAK memakai posisi jendela. Diisi tiap
    /// view_window. `view_source_len` menyimpan panjang `display`
    /// saat cache diisi: cache dianggap valid bila sumbernya masih
    /// sama (BUKAN dengan membandingkan panjang cache — saat filter
    /// aktif cache berisi indeks terfilter, jadi panjangnya lebih
    /// kecil dari jumlah baris dan dulu selalu dianggap tidak valid
    /// sehingga edit mendarat di baris yang salah).
    view_cache: std::cell::RefCell<Vec<usize>>,
    view_source_len: std::cell::Cell<usize>,
}

/// Jumlah baris per halaman jendela grid.
// 40 (bukan 100): 100 baris x 20 kolom = 2000 GridCell membuat
// re-layout tiap ketikan terasa lag (abeng 11 Des 2026).
// Scroll tetap mulus: load-more menambah 40 baris saat mendekati akhir.
pub const SHEET_PAGE_SIZE: usize = 40;

/// Hasil jendela tampil setelah filter (dipakai push grid): baris
/// tampil + baris asli yang sama + nomor baris sheet absolut per
/// baris jendela (gutter) + total terfilter.
pub struct SheetView {
    pub win_display: Vec<Vec<String>>,
    pub win_loaded: Vec<Vec<String>>,
    pub row_nums: Vec<i32>,
    pub total: usize,
}

impl SpreadsheetState {
    pub fn new(
        sheet_id: String,
        sheet_name: String,
        first_sheet_row: i32,
        column_count: usize,
        loaded: Vec<Vec<String>>,
        key_column: Option<usize>,
    ) -> Self {
        let anchors = build_anchors(&loaded, first_sheet_row, column_count, key_column);
        // Kolom model awal harus sepanjang `column_count` — dulu selalu
        // 7 kolom lokal, sehingga sheet 3 kolom (atau 20 kolom live
        // sebelum set_live_columns) menampilkan jumlah/lebar kolom yang
        // salah: toggle sembunyi, changed_widths, dan grid ikut meleset.
        let mut columns = crate::sheet_model::local_columns();
        columns.truncate(column_count);
        while columns.len() < column_count {
            let i = columns.len();
            columns.push(crate::sheet_model::DynColumn {
                letter: String::new(),
                header: format!("KOLOM {}", i + 1),
                kind: crate::sheet_model::SheetColKind::Text,
                locked: false,
                items: Vec::new(),
                width_px: 110.0,
            });
        }
        Self {
            sheet_id,
            sheet_name,
            first_sheet_row,
            column_count,
            key_column,
            headers: Vec::new(),
            columns,
            live: false,
            page_start: 0,
            page_size: SHEET_PAGE_SIZE,
            loaded,
            anchors,
            drafts: Vec::new(),
            saving_live: false,
            search_query: String::new(),
            date_filter: None,
            hidden: vec![false; column_count],
            pending_rows: Vec::new(),
            zoom_level: 1.0,
            loaded_widths: Vec::new(),
            view_cache: std::cell::RefCell::new(Vec::new()),
            view_source_len: std::cell::Cell::new(0),
        }
    }

    /// Nama header untuk pesan guard (sejumlah `column_count`; bila
    /// kosong, pesan memakai "kolom").
    pub fn set_headers(&mut self, headers: Vec<String>) {
        self.headers = headers;
    }

    /// Beralih ke kolom live dari header sheet (dipanggil setelah fetch
    /// Sheets API berhasil): kolom dinamis, kunci, header, baris awal
    /// data (header_row + 1, 1-based), mode live. Halaman kembali ke awal.
    pub fn set_live_columns(
        &mut self,
        columns: Vec<crate::sheet_model::DynColumn>,
        key_column: Option<usize>,
        headers: Vec<String>,
        first_sheet_row: i32,
    ) {
        self.column_count = columns.len();
        self.columns = columns;
        self.key_column = key_column;
        self.headers = headers;
        self.first_sheet_row = first_sheet_row;
        self.live = true;
        self.page_start = 0;
        // Set kolom berubah: baris pending dibuat untuk lebar kolom
        // lama — buang (pengguna menambah lagi sesudahnya).
        self.pending_rows.clear();
        // Kolom baru: pertahankan status sembunyi per indeks lama.
        let mut h = std::mem::take(&mut self.hidden);
        h.resize(self.column_count, false);
        self.hidden = h;
        self.view_cache.borrow_mut().clear();
        self.view_source_len.set(0);
    }

    /// Kembali ke model lokal 7 kolom (offline / tanpa kredensial).
    pub fn set_local_columns(&mut self) {
        let cols = crate::sheet_model::local_columns();
        self.column_count = cols.len();
        self.columns = cols;
        self.key_column = Some(0);
        self.headers = crate::sheet_model::SHEET_COLUMNS
            .iter()
            .map(|c| c.header.to_string())
            .collect();
        self.live = false;
        self.page_start = 0;
        // Set kolom berubah: baris pending dibuat untuk lebar kolom
        // lama — buang (pengguna menambah lagi sesudahnya).
        self.pending_rows.clear();
        let mut h = std::mem::take(&mut self.hidden);
        h.resize(self.column_count, false);
        self.hidden = h;
        self.view_cache.borrow_mut().clear();
        self.view_source_len.set(0);
    }

    // ===== Filter tampil + sembunyikan kolom + lebar (4 Des 2026) =====

    /// Atur filter tampil (pencarian + tanggal); halaman kembali ke
    /// awal, cache jendela dibersihkan.
    pub fn set_filter(&mut self, query: String, date: Option<String>) {
        self.search_query = query;
        self.date_filter = date;
        self.page_start = 0;
        self.view_cache.borrow_mut().clear();
        self.view_source_len.set(0);
    }

    /// True bila ada filter aktif (teks tak-kosong / tanggal).
    pub fn has_filter(&self) -> bool {
        !self.search_query.trim().is_empty() || self.date_filter.is_some()
    }

    /// Indeks baris tampil (terfilter atau semua) atas `display`
    /// (loaded + draft — nilai draft ikut dicari, seperti C# yang
    /// memfilter Rows yang sudah berisi edit).
    pub fn view_indices(&self, display: &[Vec<String>]) -> Vec<usize> {
        if !self.has_filter() {
            return (0..display.len()).collect();
        }
        filter_row_indices(
            display,
            &self.headers,
            &self.search_query,
            self.date_filter.as_deref(),
        )
    }

    /// Jendela tampil (halaman) + nomor baris sheet absolut per baris
    /// jendela (gutter) + total terfilter. Mengisi cache indeks untuk
    /// view_row_absolute. `display` = loaded + draft; `win_loaded` =
    /// nilai ASLI baris yang sama (grid-orig).
    pub fn view_window(&self, display: &[Vec<String>]) -> SheetView {
        let idx = self.view_indices(display);
        let total = idx.len();
        let start = self.page_start.min(total);
        let end = (start + self.page_size).min(total);
        let win_idx = &idx[start..end];
        let win_display: Vec<Vec<String>> = win_idx
            .iter()
            .map(|&i| display.get(i).cloned().unwrap_or_default())
            .collect();
        let win_loaded: Vec<Vec<String>> = win_idx
            .iter()
            .map(|&i| {
                self.loaded
                    .get(i)
                    .cloned()
                    .unwrap_or_else(|| vec![String::new(); self.column_count])
            })
            .collect();
        let row_nums: Vec<i32> = win_idx
            .iter()
            .map(|&i| self.first_sheet_row + i as i32)
            .collect();
        *self.view_cache.borrow_mut() = idx;
        self.view_source_len.set(display.len());
        SheetView {
            win_display,
            win_loaded,
            row_nums,
            total,
        }
    }

    /// Indeks absolut (di loaded/display) baris jendela ke-`window_row`
    /// — ANTI-MENCLOK: pemetaan edit/fill/clear/simpan saat filter
    /// aktif memakai cache jendela terakhir, BUKAN page_start + r.
    /// Fallback identitas bila cache tidak cocok (mis. belum ada push
    /// sejak filter diubah — tidak terjadi di alur normal karena
    /// setiap perubahan filter langsung push).
    pub fn view_row_absolute(&self, window_row: usize) -> usize {
        let cache = self.view_cache.borrow();
        // Cache valid bila sumber `display` saat view_window terakhir
        // masih sama panjangnya dengan tampilan sekarang. Saat filter
        // aktif cache berisi INDEKS TERFILTER (lebih pendek), jadi
        // jangan membandingkan panjang cache dengan jumlah baris.
        if self.view_source_len.get() == self.loaded.len() + self.pending_rows.len() {
            if let Some(&abs) = cache.get(self.page_start + window_row) {
                return abs;
            }
        }
        self.page_start + window_row
    }

    /// Jumlah seluruh baris (data + baris baru yang belum disimpan) —
    /// dipakai status bar supaya angkanya sama dengan footer
    /// ("Menampilkan X–Y dari Z", yang memakai total jendela).
    pub fn full_row_count(&self) -> usize {
        self.loaded.len() + self.pending_rows.len()
    }

    /// Indeks absolut baris-baris jendela (untuk merge saat Simpan):
    /// `page_len` baris mulai `page_start` dari jendela tampil.
    pub fn view_absolute_indices(
        &self,
        display: &[Vec<String>],
        page_start: usize,
        page_len: usize,
    ) -> Vec<usize> {
        let idx = self.view_indices(display);
        idx.iter().skip(page_start).take(page_len).copied().collect()
    }

    /// Atur kolom tersembunyi dari indeks (dipakai load dari DB
    /// `Spreadsheet.HiddenColumns`).
    pub fn set_hidden_columns(&mut self, indices: &[usize]) {
        self.hidden = vec![false; self.column_count];
        for &i in indices {
            if i < self.hidden.len() {
                self.hidden[i] = true;
            }
        }
    }

    /// Balik status sembunyi satu kolom; mengembalikan true bila kini
    /// tersembunyi.
    pub fn toggle_hidden(&mut self, col: usize) -> bool {
        if col >= self.hidden.len() {
            return false;
        }
        self.hidden[col] = !self.hidden[col];
        self.hidden[col]
    }

    /// Tampilkan semua kolom lagi (C# ShowAllColumns).
    pub fn show_all_columns(&mut self) {
        for h in self.hidden.iter_mut() {
            *h = false;
        }
    }

    /// Indeks kolom tersembunyi (dipersist ke DB).
    pub fn hidden_indices(&self) -> Vec<usize> {
        self.hidden
            .iter()
            .enumerate()
            .filter(|(_, h)| **h)
            .map(|(i, _)| i)
            .collect()
    }

    /// Definisi kolom untuk tampil: kolom tersembunyi lebarnya 0
    /// (offset kumulatif + hit-test Rust ikut 0 — kolom dilewati).
    pub fn display_columns(&self) -> Vec<crate::sheet_model::DynColumn> {
        self.columns
            .iter()
            .enumerate()
            .map(|(i, c)| {
                let mut d = c.clone();
                if self.hidden.get(i).copied().unwrap_or(false) {
                    d.width_px = 0.0;
                }
                d
            })
            .collect()
    }

    /// Simpan lebar saat dimuat: jadikan acuan changed_widths DAN
    /// terapkan ke kolom sekarang. Kalau hanya acuan yang disimpan,
    /// selisih lebar default vs acuan (mis. 110 vs 100) langsung
    /// dilaporkan sebagai "berubah" dan tiap Simpan pertama menulis
    /// ulang lebar kolom ke sheet tanpa ada resize dari pengguna.
    pub fn set_loaded_widths(&mut self, widths: Vec<f32>) {
        for (i, w) in widths.iter().enumerate() {
            if *w > 0.0 {
                if let Some(c) = self.columns.get_mut(i) {
                    c.width_px = *w;
                }
            }
        }
        self.loaded_widths = widths;
    }

    /// Lebar yang berubah >= 1px sejak dimuat (dan >= 30px) — untuk
    /// sinkronisasi ke sheet saat Simpan (C# hanya mengirim yang
    /// berubah dari OriginalWidthPixels).
    pub fn changed_widths(&self) -> Vec<(usize, f32)> {
        self.columns
            .iter()
            .enumerate()
            .filter_map(|(i, c)| {
                let orig = self.loaded_widths.get(i).copied().unwrap_or(0.0);
                if (c.width_px - orig).abs() >= 1.0 && c.width_px >= 30.0 {
                    Some((i, c.width_px))
                } else {
                    None
                }
            })
            .collect()
    }

    /// Setelah lebar berhasil disinkronkan ke sheet: jadikan lebar
    /// saat ini sebagai acuan supaya Simpan berikutnya tidak mengirim
    /// ulang (C# meng-update OriginalWidthPixels).
    pub fn mark_widths_synced(&mut self) {
        self.loaded_widths = self.columns.iter().map(|c| c.width_px).collect();
    }

    /// Jendela baris yang dirender Slint dari `rows` penuh
    /// (loaded / display): `rows[page_start..page_start+page_size]`.
    pub fn window_rows(&self, rows: &[Vec<String>]) -> Vec<Vec<String>> {
        let start = self.page_start.min(rows.len());
        let end = (start + self.page_size).min(rows.len());
        rows[start..end].to_vec()
    }

    /// Nomor baris sheet (1-based) baris pertama jendela — tampil di
    /// gutter (live: header_row + view_start).
    pub fn row_num_base(&self) -> i32 {
        self.first_sheet_row + self.page_start as i32
    }

    /// Pindah halaman (+1 / -1); mengembalikan true bila berubah.
    /// `total` = jumlah baris penuh.
    pub fn turn_page(&mut self, delta: i32, total: usize) -> bool {
        if total == 0 {
            return false;
        }
        let last_start = total.saturating_sub(1) / self.page_size * self.page_size;
        let cur = self.page_start as i32;
        let next = (cur + delta * self.page_size as i32).clamp(0, last_start as i32);
        if next as usize == self.page_start {
            return false;
        }
        self.page_start = next as usize;
        true
    }

    /// Kunci tetap baris ke-`row0` (nilai kolom kunci saat dimuat).
    fn row_key_at(&self, row0: usize) -> String {
        match self.key_column {
            Some(k) => self
                .loaded
                .get(row0)
                .and_then(|r| r.get(k))
                .cloned()
                .unwrap_or_default(),
            None => String::new(),
        }
    }

    /// Catat satu edit sel sebagai draft (satu entri per sel; edit ulang
    /// sel yang sama menimpa entri lama). Draft membawa `row_key` baris
    /// (ANTI-MENCLOK). Mengembalikan true bila ada perubahan draft.
    pub fn record_edit(&mut self, row0: usize, col: usize, original: &str, value: &str) -> bool {
        // Baris baru yang belum disimpan (pending_rows): nilainya
        // tinggal di baris itu sendiri, BUKAN draft — draft tanpa
        // row_key tidak pernah diterapkan ulang (apply_drafts,
        // ANTI-MENCLOK), jadi edit di baris baru akan hilang saat
        // re-push bila dicatat sebagai draft. Mengembalikan true bila
        // nilai berubah (pemanggil me-refresh tampilan).
        if row0 >= self.loaded.len() {
            let Some(prow) = self.pending_rows.get_mut(row0 - self.loaded.len()) else {
                return false;
            };
            if col >= prow.len() || original == value {
                return false;
            }
            prow[col] = value.to_string();
            return true;
        }
        let sheet_row = self.first_sheet_row + row0 as i32;
        let row_key = self.row_key_at(row0);
        if let Some(e) = self.drafts.iter_mut().find(|d| {
            d.column_index == col as i32
                && (if !row_key.is_empty() {
                    d.row_key == row_key
                } else {
                    d.row_key.is_empty() && d.sheet_row_number == sheet_row
                })
        }) {
            if e.value == value {
                return false;
            }
            e.value = value.to_string();
            return true;
        }
        if original == value {
            return false;
        }
        self.drafts.push(DraftEntry {
            sheet_id: self.sheet_id.clone(),
            sheet_name: self.sheet_name.clone(),
            sheet_row_number: sheet_row,
            row_key,
            column_index: col as i32,
            original_value: original.to_string(),
            value: value.to_string(),
        });
        true
    }

    /// Guard sebelum simpan (C# CheckRowsStillAlignedAsync): bandingkan
    /// jangkar baris-baris yang berubah dengan nilai sheet yang baru
    /// dibaca. Bila ada kolom kunci, perbandingan memakai kunci tetap
    /// (ANTI-MENCLOK); bila tidak, memakai nomor baris. None = aman;
    /// Some(pesan) = simpan dibatalkan.
    pub fn check_save(&self, current_sheet: &[Vec<String>]) -> Option<String> {
        let changed_rows: Vec<&RowAnchor> = self
            .anchors
            .iter()
            .filter(|a| {
                self.drafts.iter().any(|d| {
                    if !d.row_key.is_empty() {
                        d.row_key == a.row_key
                    } else {
                        d.sheet_row_number == a.sheet_row_number
                    }
                })
            })
            .collect();
        if changed_rows.is_empty() {
            return None;
        }
        let owned: Vec<RowAnchor> = changed_rows.into_iter().cloned().collect();
        let mismatches = match self.key_column {
            Some(k) => find_mismatches_by_key(
                &owned,
                current_sheet,
                k,
                self.column_count,
                self.first_sheet_row,
            ),
            None => find_mismatches(
                &owned,
                Some(current_sheet),
                self.first_sheet_row,
                self.column_count,
            ),
        };
        if mismatches.is_empty() {
            None
        } else {
            Some(describe_mismatches(&mismatches, &self.headers))
        }
    }

    /// Setelah simpan berhasil: nilai baru menjadi nilai asli, jangkar
    /// dibangun ulang, draft dibersihkan. Baris pending sudah termasuk
    /// di nilai baru (grid yang disimpan) sehingga ikut dibersihkan.
    pub fn commit_save(&mut self, new_values: Vec<Vec<String>>) {
        self.loaded = new_values;
        self.pending_rows.clear();
        self.anchors = build_anchors(
            &self.loaded,
            self.first_sheet_row,
            self.column_count,
            self.key_column,
        );
        self.drafts.clear();
    }

    /// Muat ulang dari snapshot baru: bangun ulang jangkar, lalu pulihkan
    /// draft (hanya yang nilai aslinya masih cocok). Mengembalikan
    /// (baris_tampil, diterapkan, sisa). Draft yang berhasil diterapkan
    /// TETAP jadi edit yang belum tersimpan (bukan "habis dipakai"):
    /// tampilan dihitung dari loaded + drafts di mana-mana
    /// (sheet_display_rows), jadi kalau diterapkan lalu dibuang,
    /// SpreadsheetWindow yang dibuka belakangan menampilkan nilai asli
    /// dan check_save kehilangan baris yang berubah. Draft yang tidak
    /// bisa diterapkan tetap tersimpan sebagai sisa (tidak menimpa).
    pub fn reload(
        &mut self,
        fresh_rows: Vec<Vec<String>>,
    ) -> (Vec<Vec<String>>, usize, Vec<DraftEntry>) {
        // Muat ulang eksplisit membuang baris pending (belum disimpan,
        // tanpa kunci — sama seperti C# yang membaca ulang sheet).
        self.pending_rows.clear();
        self.loaded = fresh_rows;
        self.anchors = build_anchors(
            &self.loaded,
            self.first_sheet_row,
            self.column_count,
            self.key_column,
        );
        let mut display = self.loaded.clone();
        let (applied, remaining) = apply_drafts(
            &self.drafts.clone(),
            &self.sheet_id,
            &mut display,
            self.column_count,
            self.first_sheet_row,
            self.key_column,
        );
        let applied_n = applied.len();
        let mut live = applied;
        live.extend(remaining.iter().cloned());
        self.drafts = live;
        (display, applied_n, remaining)
    }
}

fn build_anchors(
    loaded: &[Vec<String>],
    first_sheet_row: i32,
    column_count: usize,
    key_column: Option<usize>,
) -> Vec<RowAnchor> {
    loaded
        .iter()
        .enumerate()
        .map(|(i, row)| {
            let fp = fingerprint_from_values(row, column_count);
            RowAnchor {
                sheet_row_number: first_sheet_row + i as i32,
                row_key: key_column
                    .and_then(|k| row.get(k))
                    .cloned()
                    .unwrap_or_default(),
                display: fingerprint_display(&fp),
                fingerprint: fp,
            }
        })
        .collect()
}

#[cfg(test)]
mod tests {
    use super::*;

    fn row(vals: &[&str]) -> Vec<String> {
        vals.iter().map(|s| s.to_string()).collect()
    }

    #[test]
    fn fingerprint_joins_all_columns() {
        let fp = fingerprint_from_values(&row(&["A", "B", "C"]), 3);
        assert_eq!(fp, "A\u{1f}B\u{1f}C");
        // Baris lebih pendek dari kolom: sel kosong di kanan dipangkas.
        let fp2 = fingerprint_from_values(&row(&["A"]), 3);
        assert_eq!(fp2, "A\u{1f}\u{1f}");
        assert_eq!(fingerprint_from_values(&[], 0), "");
    }

    #[test]
    fn fingerprint_empty_detection() {
        assert!(fingerprint_is_empty(""));
        assert!(fingerprint_is_empty("\u{1f}\u{1f}"));
        assert!(fingerprint_is_empty("  \u{1f} "));
        assert!(!fingerprint_is_empty("A\u{1f}"));
        assert_eq!(fingerprint_display("SEKOLAH CONTOH\u{1f}SD\u{1f}"), "SEKOLAH CONTOH");
        assert_eq!(fingerprint_display("\u{1f}\u{1f}"), "");
    }

    #[test]
    fn guard_allows_save_when_row_only_moved_by_insert() {
        // ANTI-MENCLOK: sisipan baris di atas saja (isi baris yang
        // diedit TIDAK berubah) tidak boleh memblokir simpan — draft
        // dicari berdasarkan kunci, bukan nomor baris.
        let loaded = vec![
            row(&["540", "SDN A", "SD"]),
            row(&["541", "SDN B", "SD"]),
            row(&["542", "SDN C", "SD"]),
        ];
        let mut state = SpreadsheetState::new("id".into(), "S".into(), 1, 3, loaded, Some(0));
        state.record_edit(1, 1, "SDN B", "SDN B EDIT");
        let current = vec![
            row(&["540", "SDN A", "SD"]),
            row(&["539", "SDN BARU", "SD"]),
            row(&["541", "SDN B", "SD"]),
            row(&["542", "SDN C", "SD"]),
        ];
        assert!(state.check_save(&current).is_none());
    }

    #[test]
    fn guard_blocks_when_keyed_row_changed_externally() {
        let loaded = vec![
            row(&["540", "SDN A", "SD"]),
            row(&["541", "SDN B", "SD"]),
            row(&["542", "SDN C", "SD"]),
        ];
        let mut state = SpreadsheetState::new("id".into(), "S".into(), 1, 3, loaded, Some(0));
        state.set_headers(vec![
            "NO FAKTUR".to_string(),
            "SEKOLAH".to_string(),
            "JENJANG".to_string(),
        ]);
        state.record_edit(1, 1, "SDN B", "SDN B EDIT");
        // Baris kunci 541 berubah di luar (kolom SEKOLAH diganti orang
        // lain) — walau posisinya sama, simpan harus diblokir.
        let current = vec![
            row(&["540", "SDN A", "SD"]),
            row(&["541", "SDN B DIUBAH", "SD"]),
            row(&["542", "SDN C", "SD"]),
        ];
        // Tanpa draft, tidak ada yang dicek.
        let fresh_state =
            SpreadsheetState::new("id".into(), "S".into(), 1, 3, current.clone(), Some(0));
        assert!(fresh_state.check_save(&current).is_none());
        let msg = state.check_save(&current).expect("harus diblokir");
        // Pesan menyebut NO FAKTUR + kolom yang berubah + nilai lama/baru.
        assert!(msg.contains("541"), "pesan: {msg}");
        assert!(msg.contains("SEKOLAH"), "pesan: {msg}");
        assert!(msg.contains("SDN B DIUBAH"), "pesan: {msg}");
        assert!(msg.contains("SDN B"), "pesan: {msg}");
        assert!(msg.contains("Simpan dibatalkan"), "pesan: {msg}");
        // Bukan cacat lama: pengenal baris yang sama di kedua sisi.
        assert!(
            !msg.contains("berisi '541', sedangkan yang dimuat '541'"),
            "pesan: {msg}"
        );
    }

    #[test]
    fn guard_blocks_when_keyed_row_deleted_externally() {
        let loaded = vec![row(&["540", "SDN A", "SD"]), row(&["541", "SDN B", "SD"])];
        let mut state = SpreadsheetState::new("id".into(), "S".into(), 1, 3, loaded, Some(0));
        state.record_edit(1, 1, "SDN B", "SDN B EDIT");
        let current = vec![row(&["540", "SDN A", "SD"])];
        let msg = state.check_save(&current).expect("harus diblokir");
        assert!(msg.contains("541"), "pesan: {msg}");
        assert!(msg.contains("tidak ditemukan lagi"), "pesan: {msg}");
    }

    #[test]
    fn guard_ignores_empty_rows_and_passes_when_unchanged() {
        let loaded = vec![row(&["", "", ""]), row(&["540", "SDN A", "SD"])];
        let mut state = SpreadsheetState::new("id".into(), "S".into(), 1, 3, loaded, Some(0));
        state.record_edit(1, 1, "SDN A", "SDN A EDIT");
        let current = vec![row(&["", "", ""]), row(&["540", "SDN A", "SD"])];
        assert!(state.check_save(&current).is_none());
        // Baris hilang dari sheet (di luar jangkauan bacaan) = mismatch.
        let short = vec![row(&["", "", ""])];
        assert!(state.check_save(&short).is_some());
    }

    #[test]
    fn draft_roundtrip_and_restore_rules() {
        let mut state = SpreadsheetState::new(
            "id".into(),
            "S".into(),
            1,
            2,
            vec![row(&["A1", "B1"]), row(&["A2", "B2"])],
            Some(0),
        );
        state.record_edit(0, 1, "B1", "B1 EDIT");
        state.record_edit(1, 0, "A2", "A2 EDIT");
        let json = serialize_drafts(&state.drafts);
        // Skema JSON sama dengan C# (PascalCase) + RowKey baru.
        assert!(json.contains("\"SheetRowNumber\""));
        assert!(json.contains("\"OriginalValue\""));
        assert!(json.contains("\"RowKey\":\"A1\""));
        let back = deserialize_drafts(&json);
        assert_eq!(back, state.drafts);
        // JSON rusak -> kosong, tidak crash.
        assert!(deserialize_drafts("{bukan json").is_empty());

        // Reload: sel pertama nilainya berubah di luar -> draft tidak
        // diterapkan tapi tetap tersimpan sebagai sisa.
        let fresh = vec![row(&["A1", "B1 BARU"]), row(&["A2", "B2"])];
        let (display, applied, remaining) = state.reload(fresh);
        assert_eq!(applied, 1);
        assert_eq!(remaining.len(), 1);
        assert_eq!(remaining[0].value, "B1 EDIT");
        assert_eq!(display[0][1], "B1 BARU"); // tidak ditimpa
        assert_eq!(display[1][0], "A2 EDIT"); // diterapkan
        // Draft yang diterapkan TETAP tersimpan (edit belum tersimpan),
        // bukan dibuang — kalau tidak, tampilan lain yang dihitung dari
        // loaded + drafts akan kehilangan nilainya.
        assert_eq!(state.drafts.len(), 2);
        assert!(state.drafts.iter().any(|d| d.value == "A2 EDIT"));
        assert!(state.drafts.iter().any(|d| d.value == "B1 EDIT"));
    }

    #[test]
    fn commit_save_reanchors_and_clears_drafts() {
        let mut state = SpreadsheetState::new(
            "id".into(),
            "S".into(),
            1,
            2,
            vec![row(&["A1", "B1"])],
            Some(0),
        );
        state.record_edit(0, 1, "B1", "B1 EDIT");
        state.commit_save(vec![row(&["A1", "B1 EDIT"])]);
        assert!(state.drafts.is_empty());
        assert!(state.check_save(&[row(&["A1", "B1 EDIT"])]).is_none());
        // Edit baru lalu sheet berubah -> diblokir lagi.
        state.record_edit(0, 0, "A1", "A1 EDIT");
        assert!(state
            .check_save(&[row(&["A1 LAIN", "B1 EDIT"])])
            .is_some());
    }

    #[test]
    fn draft_applies_by_key_after_insert_above() {
        // ANTI-MENCLOK (bukti unit): satu baris disisip di atas data,
        // lalu reload — draft harus mendarat di NO FAKTUR yang sama,
        // bukan di nomor baris yang sama.
        let mut state = SpreadsheetState::new(
            "id".into(),
            "S".into(),
            4,
            3,
            vec![
                row(&["6CCC001", "SDN A", "SD"]),
                row(&["6CCC002", "SDN B", "SD"]),
                row(&["6CCC003", "SDN C", "SD"]),
            ],
            Some(0),
        );
        state.record_edit(1, 1, "SDN B", "SDN B EDIT");
        assert_eq!(state.drafts[0].row_key, "6CCC002");
        // Sisip satu baris di atas data (sheet kini 4 baris).
        let fresh = vec![
            row(&["6CCC000", "SDN BARU", "SD"]),
            row(&["6CCC001", "SDN A", "SD"]),
            row(&["6CCC002", "SDN B", "SD"]),
            row(&["6CCC003", "SDN C", "SD"]),
        ];
        let (display, applied, remaining) = state.reload(fresh);
        assert_eq!(applied, 1);
        assert!(remaining.is_empty());
        // Draft mendarat di baris 6CCC002 (kini indeks 2), bukan di
        // baris baru 6CCC000 (indeks 0) atau 6CCC001 (indeks 1).
        assert_eq!(display[0][1], "SDN BARU");
        assert_eq!(display[1][1], "SDN A");
        assert_eq!(display[2][1], "SDN B EDIT");
        assert_eq!(display[3][1], "SDN C");
    }

    #[test]
    fn draft_without_key_never_applied_by_position() {
        // Draft format lama (JSON C# tanpa RowKey) tetap bisa dibaca,
        // tapi TIDAK PERNAH diterapkan berdasarkan posisi — walau sel
        // di nomor baris itu masih berisi nilai asli yang sama.
        let json = r#"[{"SheetId":"id","SheetName":"S","SheetRowNumber":5,"ColumnIndex":1,"OriginalValue":"DONE","Value":"DONE EDIT"}]"#;
        let drafts = deserialize_drafts(json);
        assert_eq!(drafts.len(), 1);
        assert!(drafts[0].row_key.is_empty());
        let mut rows = vec![
            row(&["6CCC001", "DONE"]),
            row(&["6CCC002", "DONE"]),
            row(&["6CCC003", "DONE"]),
        ];
        // Sisip di atas: nomor baris 5 kini menunjuk order lain yang
        // kebetulan berisi "DONE" juga — draft tetap tidak diterapkan.
        let (applied, remaining) = apply_drafts(&drafts, "id", &mut rows, 2, 4, Some(0));
        assert!(applied.is_empty());
        assert_eq!(remaining.len(), 1);
        assert!(rows.iter().all(|r| r[1] == "DONE"));
    }

    #[test]
    fn filter_rows_text_and_colon_and_and() {
        let headers = vec![
            "NO FAKTUR".to_string(),
            "ORDER TIME".to_string(),
            "SEKOLAH".to_string(),
            "STATUS".to_string(),
        ];
        let rows = vec![
            row(&["F001", "2026-12-04 09:00", "SDN A", "SELESAI"]),
            row(&["F002", "2026-12-03 10:00", "SDN B", "PROSES"]),
            row(&["F003", "2026-12-04 11:00", "PAUD C", "SELESAI"]),
        ];
        // Cari bebas (case-insensitive, semua sel).
        assert_eq!(filter_row_indices(&rows, &headers, "sdn", None), vec![0, 1]);
        assert_eq!(filter_row_indices(&rows, &headers, "SDN A", None), vec![0]);
        // AND: kedua potongan harus cocok.
        assert_eq!(
            filter_row_indices(&rows, &headers, "sdn AND selesai", None),
            vec![0]
        );
        assert_eq!(
            filter_row_indices(&rows, &headers, "sdn and proses", None),
            vec![1]
        );
        // kolom:nilai — header mengandung nama kolom.
        assert_eq!(
            filter_row_indices(&rows, &headers, "status:selesai", None),
            vec![0, 2]
        );
        assert_eq!(
            filter_row_indices(&rows, &headers, "sekolah:paud", None),
            vec![2]
        );
        // Kolom tidak dikenal -> fallback semua sel (teks lengkap).
        assert_eq!(
            filter_row_indices(&rows, &headers, "tidakada:selesai", None),
            Vec::<usize>::new()
        );
        // Kosong -> semua.
        assert_eq!(
            filter_row_indices(&rows, &headers, "", None),
            vec![0, 1, 2]
        );
        assert_eq!(
            filter_row_indices(&rows, &headers, "   ", None),
            vec![0, 1, 2]
        );
    }

    #[test]
    fn filter_rows_today_targets_order_time() {
        let headers = vec![
            "NO FAKTUR".to_string(),
            "ORDER TIME".to_string(),
            "SEKOLAH".to_string(),
        ];
        let rows = vec![
            row(&["F001", "2026-12-04 09:00", "SDN A"]),
            row(&["F002", "2026-12-03 10:00", "SDN B"]),
            row(&["F003", "2026-12-04 11:00", "PAUD C"]),
        ];
        // Hanya baris yang ORDER TIME-nya diawali tanggal itu.
        assert_eq!(
            filter_row_indices(&rows, &headers, "", Some("2026-12-04")),
            vec![0, 2]
        );
        // Dikombinasi dengan teks.
        assert_eq!(
            filter_row_indices(&rows, &headers, "paud", Some("2026-12-04")),
            vec![2]
        );
        // Tanpa kolom ORDER TIME -> filter tanggal diabaikan.
        let headers2 = vec!["NO FAKTUR".to_string(), "SEKOLAH".to_string()];
        let rows2 = vec![row(&["F001", "SDN A"]), row(&["F002", "SDN B"])];
        assert_eq!(
            filter_row_indices(&rows2, &headers2, "", Some("2026-12-04")),
            vec![0, 1]
        );
    }

    #[test]
    fn view_window_maps_through_filter_not_position() {
        // ANTI-MENCLOK (bukti unit): saat filter aktif, baris jendela
        // ke-0 BUKAN baris loaded ke-0 — pemetaan edit harus memakai
        // indeks terfilter, bukan page_start + r.
        let mut state = SpreadsheetState::new(
            "id".into(),
            "S".into(),
            4,
            3,
            vec![
                row(&["F001", "SDN A", "SD"]),
                row(&["F002", "SDN B", "SD"]),
                row(&["F003", "SDN C", "SD"]),
            ],
            Some(0),
        );
        state.set_headers(vec![
            "NO FAKTUR".to_string(),
            "SEKOLAH".to_string(),
            "JENJANG".to_string(),
        ]);
        state.set_filter("sdn c".to_string(), None);
        let display = state.loaded.clone();
        let view = state.view_window(&display);
        assert_eq!(view.total, 1);
        assert_eq!(view.win_display, vec![row(&["F003", "SDN C", "SD"])]);
        // Gutter = nomor baris sheet asli (4 + indeks 2 = 6).
        assert_eq!(view.row_nums, vec![6]);
        // Baris jendela 0 -> absolut 2 (bukan 0).
        assert_eq!(state.view_row_absolute(0), 2);
        // Edit lewat pemetaan ini mendarat di kunci yang benar.
        assert!(state.record_edit(state.view_row_absolute(0), 1, "SDN C", "SDN C EDIT"));
        assert_eq!(state.drafts[0].row_key, "F003");
        // Tanpa filter: identitas.
        state.set_filter(String::new(), None);
        let view2 = state.view_window(&display);
        assert_eq!(view2.total, 3);
        assert_eq!(state.view_row_absolute(1), 1);
    }

    #[test]
    fn hide_column_zeroes_width_and_toggles() {
        let mut state = SpreadsheetState::new(
            "id".into(),
            "S".into(),
            1,
            3,
            vec![row(&["A", "B", "C"])],
            Some(0),
        );
        assert!(state.hidden_indices().is_empty());
        assert!(state.toggle_hidden(1));
        assert_eq!(state.hidden_indices(), vec![1]);
        let cols = state.display_columns();
        assert_eq!(cols.len(), 3);
        // Kolom tersembunyi lebar 0; yang lain tetap.
        assert_eq!(cols[1].width_px, 0.0);
        assert!(!state.toggle_hidden(1));
        assert!(state.hidden_indices().is_empty());
        state.set_hidden_columns(&[0, 2]);
        assert_eq!(state.hidden_indices(), vec![0, 2]);
        state.show_all_columns();
        assert!(state.hidden_indices().is_empty());
        // Indeks di luar jangkauan diabaikan.
        state.set_hidden_columns(&[99]);
        assert!(state.hidden_indices().is_empty());
    }

    #[test]
    fn changed_widths_only_reports_real_changes() {
        let mut state = SpreadsheetState::new(
            "id".into(),
            "S".into(),
            1,
            2,
            vec![row(&["A", "B"])],
            Some(0),
        );
        state.set_loaded_widths(vec![100.0, 200.0]);
        assert!(state.changed_widths().is_empty());
        // Ubah lebar kolom 1 (simulasi resize nanti).
        state.columns[1].width_px = 250.0;
        assert_eq!(state.changed_widths(), vec![(1, 250.0)]);
        // Selisih < 1px bukan perubahan; < 30px tidak dikirim.
        state.columns[1].width_px = 200.4;
        assert!(state.changed_widths().is_empty());
        state.columns[0].width_px = 20.0;
        assert!(state.changed_widths().is_empty());
        state.mark_widths_synced();
        assert!(state.changed_widths().is_empty());
    }

    #[test]
    fn copy_selection_and_row_id() {
        let headers = vec![
            "NO FAKTUR".to_string(),
            "SEKOLAH".to_string(),
            "STATUS".to_string(),
        ];
        let grid = vec![
            row(&["F001", "SDN A", "SELESAI"]),
            row(&["F002", "SDN B", "PROSES"]),
            row(&["F003", "SDN C", "SELESAI"]),
        ];
        // Satu sel aktif.
        assert_eq!(
            copy_selection_text(&grid, 1, &[true, false, false], 0, 1),
            "SDN A"
        );
        // Multi-baris: kolom fokus semua baris terpilih.
        assert_eq!(
            copy_selection_text(&grid, 1, &[true, false, true], 0, 1),
            "SDN A\nSDN C"
        );
        // CopyId: kolom header mengandung "ID" — di sini tidak ada
        // "ID" di header ("NO FAKTUR" tidak mengandung "ID") -> kunci.
        assert_eq!(copy_row_id(&grid[1], &headers, Some(0)), "F002");
        // Bila ada kolom ID TRELLO, itu yang dipakai.
        let headers2 = vec![
            "NO FAKTUR".to_string(),
            "ID TRELLO".to_string(),
            "SEKOLAH".to_string(),
        ];
        let row2 = row(&["F002", "abc123", "SDN B"]);
        assert_eq!(copy_row_id(&row2, &headers2, Some(0)), "abc123");
    }

    #[test]
    fn paste_lines_split_and_trim() {
        assert_eq!(parse_paste_lines("SDN A\n"), vec!["SDN A"]);
        assert_eq!(
            parse_paste_lines("SDN A\r\nSDN B\r\n"),
            vec!["SDN A", "SDN B"]
        );
        // Salinan multi-kolom Excel: ambil kolom pertama saja.
        assert_eq!(
            parse_paste_lines("SDN A\tSD\nSDN B\tSD\n"),
            vec!["SDN A", "SDN B"]
        );
        assert_eq!(parse_paste_lines(""), Vec::<String>::new());
        assert_eq!(parse_paste_lines("\n\n"), Vec::<String>::new());
    }
}
