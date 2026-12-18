// ============================================================
// Markdown — renderer deskripsi & komentar Trello ala Trello
// asli (keputusan abeng 27 Nov 20:54).
//
// Slint 1.19 TIDAK punya rich text (satu `Text` = satu gaya),
// jadi parsing + word-wrap dikerjakan di sini (Rust), lalu
// `.slint` merendernya sebagai baris-baris segmen
// (`MarkdownView` di ui/trello-detail.slint, model `MdLine`).
//
// Didukung: **bold**, *italic*, ***bold-italic***, ~~coret~~
// (strikethrough), `code` inline, blok kode ``` ```, list bullet
// (`- `) + bernomor (`1. `), heading `#`/`##`/`###`, quote `> `,
// link `[teks](url)` + URL telanjang (otomatis jadi link),
// gambar inline `![alt](url)` (dirender sebagai link yang bisa
// diklik — bitmap inline penuh belum didukung Slint di sini;
// klik membuka URL di browser/penampil bawaan), mention `@nama`
// (chip aksen, klik = toast — belum ada data member, Fase 6).
// Baris baru tunggal = baris baru (ala Trello, bukan digabung
// jadi spasi).
//
// Word-wrap: greedy per kata dengan estimasi lebar karakter
// (font proporsional Inter; faktor aman 0,97) — di Slint
// tiap baris sudah jadi, segmen tidak perlu wrap sendiri.
// Estimasi tidak sempurna (font proporsional); bila screenshot
// verifikasi menunjukkan baris meluber, naikkan faktor aman.
// ============================================================

/// Jenis segmen inline.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum MdSegKind {
    Plain,
    Bold,
    Italic,
    BoldItalic,
    Strike,
    Code,
    Link,
    Mention,
}

/// Satu segmen inline: teks + gaya (+ URL untuk link).
#[derive(Debug, Clone, PartialEq)]
pub struct MdSeg {
    pub text: String,
    pub kind: MdSegKind,
    pub url: String,
}

impl MdSeg {
    fn plain(text: &str) -> Self {
        MdSeg { text: text.to_string(), kind: MdSegKind::Plain, url: String::new() }
    }
}

/// Jenis baris hasil render.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum MdLineKind {
    Para,
    H1,
    H2,
    H3,
    Bullet,
    Numbered,
    Quote,
    Code,
    Blank,
}

/// Satu baris render: kind + indent + marker + segmen
/// (maks 6 — lebih dari itu dipecah jadi baris lanjutan)
/// + `text` untuk blok kode (teks penuh multi-baris).
/// `gap` = ruang (px) setelah baris ini.
#[derive(Debug, Clone)]
pub struct MdLine {
    pub kind: MdLineKind,
    pub indent: i32,
    pub marker: String,
    pub text: String,
    pub segments: Vec<MdSeg>,
    pub gap: f32,
}

impl MdLine {
    fn blank() -> Self {
        MdLine { kind: MdLineKind::Blank, indent: 0, marker: String::new(), text: String::new(), segments: vec![], gap: 0.0 }
    }
}

/// Jumlah maksimum segmen per baris (slot di struct Slint
/// `MdLine` — lebih dari itu dipecah jadi baris lanjutan).
pub const MAX_SEGMENTS_PER_LINE: usize = 6;

/// Lebar indent per tingkat list (px) — harus sama dengan
/// yang dipakai `.slint` (marker 20px + indent 18px/tingkat).
pub const LIST_MARKER_W: f32 = 20.0;
pub const LIST_INDENT_W: f32 = 18.0;
/// Lebar bar quote (3px) + celah (8px) di `.slint`.
pub const QUOTE_BAR_W: f32 = 11.0;

/// Ukuran font (px) per jenis baris — harus sama dengan yang
/// dipakai `.slint` (heading lebih besar dari isi 12px).
fn font_px_for(kind: MdLineKind, base: f32) -> f32 {
    match kind {
        MdLineKind::H1 => base * 1.33,
        MdLineKind::H2 => base * 1.17,
        MdLineKind::H3 => base * 1.08,
        _ => base,
    }
}

// ------------------------- lebar karakter -------------------------

/// Estimasi lebar satu karakter, dalam satuan em (lebar huruf
/// relatif terhadap ukuran font). Font proporsional Inter.
fn char_width_em(c: char) -> f32 {
    match c {
        ' ' => 0.25,
        '!' | '.' | ',' | ':' | ';' | '\'' | '"' | '|' | '(' | ')' | '[' | ']' | '{' | '}' | '<' | '>' => 0.30,
        'i' | 'I' | 'l' | 'j' => 0.28,
        't' | 'f' => 0.34,
        '-' | '~' | '/' | '\\' => 0.33,
        'm' | 'w' | 'M' | 'W' | '@' | '%' => 0.84,
        'A'..='Z' => 0.68,
        '0'..='9' => 0.55,
        '#' | '$' | '&' | '+' | '=' | '?' | '*' | '_' | '^' => 0.56,
        _ if is_wide_char(c) => 1.0,
        _ => 0.52,
    }
}

fn is_wide_char(c: char) -> bool {
    let u = c as u32;
    (0x1100..=0x11ff).contains(&u)   // Hangul Jamo
        || (0x2e80..=0x9fff).contains(&u) // CJK
        || (0xac00..=0xd7a3).contains(&u) // Hangul
        || (0xf900..=0xfaff).contains(&u) // CJK compat
}

fn seg_text_width(seg: &MdSeg, font_px: f32) -> f32 {
    if seg.kind == MdSegKind::Code {
        // Monospace (JetBrains Mono): semua karakter sama lebar.
        return seg.text.chars().count() as f32 * 0.60 * font_px;
    }
    let bold = matches!(seg.kind, MdSegKind::Bold | MdSegKind::BoldItalic);
    let mult = if bold { 1.05 } else { 1.0 };
    seg.text.chars().map(|c| char_width_em(c) * mult * font_px).sum()
}

// ------------------------- parsing inline -------------------------

fn flush_buf(segs: &mut Vec<MdSeg>, buf: &mut String) {
    if !buf.is_empty() {
        segs.push(MdSeg::plain(buf));
        buf.clear();
    }
}

fn merge_adjacent(mut segs: Vec<MdSeg>) -> Vec<MdSeg> {
    let mut out: Vec<MdSeg> = Vec::new();
    for s in segs.drain(..) {
        if s.text.is_empty() {
            continue;
        }
        if let Some(last) = out.last_mut() {
            if last.kind == s.kind && last.url == s.url {
                last.text.push_str(&s.text);
                continue;
            }
        }
        out.push(s);
    }
    out
}

/// Cari penanda penutup: `n` karakter `c` berurutan mulai dari
/// `from`. Untuk `n == 1`, lewati pasangan `**` (itu pembuka
/// bold, bukan penutup italic).
fn find_marker(chars: &[char], from: usize, c: char, n: usize) -> Option<usize> {
    let mut j = from;
    while j + n <= chars.len() {
        if chars[j..j + n].iter().all(|&x| x == c) {
            if n == 1 {
                // Jangan makan `*` pertama dari `**`.
                if j + 1 < chars.len() && chars[j + 1] == c {
                    j += 2;
                    continue;
                }
                // Jangan makan `*` kedua dari `**`.
                if j > from && chars[j - 1] == c {
                    j += 1;
                    continue;
                }
            }
            return Some(j);
        }
        j += 1;
    }
    None
}

fn is_url_char(c: char) -> bool {
    !c.is_whitespace() && !matches!(c, ')' | ']' | '<' | '"' | '\'')
}

fn starts_bare_url(chars: &[char], i: usize) -> bool {
    let rest: String = chars[i..].iter().collect();
    rest.starts_with("http://") || rest.starts_with("https://") || rest.starts_with("www.")
}

/// Parse `[teks](url)` mulai dari `[` di posisi `i`.
/// Kembalikan (teks, url, posisi setelah `)`) bila valid
/// (url harus http(s)://), else None.
fn parse_link(chars: &[char], i: usize) -> Option<(String, String, usize)> {
    let mut j = i + 1;
    let mut text = String::new();
    while j < chars.len() && chars[j] != ']' {
        if chars[j] == '[' {
            return None; // tidak ada nesting
        }
        text.push(chars[j]);
        j += 1;
    }
    if j >= chars.len() || text.is_empty() {
        return None;
    }
    if j + 1 >= chars.len() || chars[j + 1] != '(' {
        return None;
    }
    let mut k = j + 2;
    let mut url = String::new();
    while k < chars.len() && chars[k] != ')' {
        url.push(chars[k]);
        k += 1;
    }
    if k >= chars.len() {
        return None;
    }
    if !(url.starts_with("http://") || url.starts_with("https://")) {
        return None;
    }
    Some((text, url, k + 1))
}

/// Parse segmen inline dari satu potong teks (tanpa `\n`).
pub fn parse_inline(s: &str) -> Vec<MdSeg> {
    let chars: Vec<char> = s.chars().collect();
    let mut segs: Vec<MdSeg> = Vec::new();
    let mut buf = String::new();
    let mut i = 0usize;
    while i < chars.len() {
        let c = chars[i];
        // Escape: `\*` `\_` `` \` `` `\[` `\]` `\\` `\@` -> literal.
        if c == '\\' && i + 1 < chars.len()
            && matches!(chars[i + 1], '*' | '_' | '`' | '[' | ']' | '\\' | '@')
        {
            buf.push(chars[i + 1]);
            i += 2;
            continue;
        }
        // Code span `...`.
        if c == '`' {
            if let Some(end) = find_marker(&chars, i + 1, '`', 1) {
                if end > i + 1 {
                    let text: String = chars[i + 1..end].iter().collect();
                    flush_buf(&mut segs, &mut buf);
                    segs.push(MdSeg { text, kind: MdSegKind::Code, url: String::new() });
                    i = end + 1;
                    continue;
                }
            }
            buf.push(c);
            i += 1;
            continue;
        }
        // Link [teks](url).
        if c == '[' {
            if let Some((text, url, end)) = parse_link(&chars, i) {
                flush_buf(&mut segs, &mut buf);
                segs.push(MdSeg { text, kind: MdSegKind::Link, url });
                i = end;
                continue;
            }
            buf.push(c);
            i += 1;
            continue;
        }
        // Gambar inline ![alt](url) — dirender sebagai link yang
        // bisa diklik (teks = alt, tanpa "!" yang menggantung);
        // bitmap inline penuh belum didukung renderer ini.
        if c == '!' && i + 1 < chars.len() && chars[i + 1] == '[' {
            if let Some((text, url, end)) = parse_link(&chars, i + 1) {
                flush_buf(&mut segs, &mut buf);
                segs.push(MdSeg { text, kind: MdSegKind::Link, url });
                i = end;
                continue;
            }
            buf.push(c);
            i += 1;
            continue;
        }
        // Strikethrough ~~teks~~ (harus sebelum cabang `*`/`_`
        // tidak relevan — `~` tidak dipakai di tempat lain).
        // Tanpa penutup -> literal (jangan telan `~` berikutnya).
        if c == '~' {
            if i + 1 < chars.len() && chars[i + 1] == '~' {
                if let Some(end) = find_marker(&chars, i + 2, '~', 2) {
                    let inner: String = chars[i + 2..end].iter().collect();
                    if !inner.trim().is_empty() {
                        flush_buf(&mut segs, &mut buf);
                        segs.push(MdSeg { text: inner, kind: MdSegKind::Strike, url: String::new() });
                        i = end + 2;
                        continue;
                    }
                }
                buf.push(c);
                buf.push(c);
                i += 2;
                continue;
            }
            buf.push(c);
            i += 1;
            continue;
        }
        // Bold / italic.
        if c == '*' || c == '_' {
            let triple = i + 2 < chars.len() && chars[i + 1] == c && chars[i + 2] == c;
            let dbl = i + 1 < chars.len() && chars[i + 1] == c;
            if triple {
                if let Some(end) = find_marker(&chars, i + 3, c, 3) {
                    let inner: String = chars[i + 3..end].iter().collect();
                    if !inner.trim().is_empty() {
                        flush_buf(&mut segs, &mut buf);
                        segs.push(MdSeg { text: inner, kind: MdSegKind::BoldItalic, url: String::new() });
                        i = end + 3;
                        continue;
                    }
                }
                // Tanpa penutup: telan ketiganya sebagai literal
                // (jangan biarkan `*` sisanya dibaca ulang sebagai
                // pembuka italic).
                buf.push(c);
                buf.push(c);
                buf.push(c);
                i += 3;
                continue;
            } else if dbl {
                if let Some(end) = find_marker(&chars, i + 2, c, 2) {
                    let inner: String = chars[i + 2..end].iter().collect();
                    if !inner.trim().is_empty() {
                        flush_buf(&mut segs, &mut buf);
                        segs.push(MdSeg { text: inner, kind: MdSegKind::Bold, url: String::new() });
                        i = end + 2;
                        continue;
                    }
                }
                buf.push(c);
                buf.push(c);
                i += 2;
                continue;
            } else {
                // Italic tunggal. `_` intra-kata (foo_bar) BUKAN
                // italic (ala CommonMark); `*` boleh intra-kata.
                let word_ok = if c == '_' {
                    let prev_word = i > 0 && (chars[i - 1].is_alphanumeric());
                    let next_word = i + 1 < chars.len() && chars[i + 1].is_alphanumeric();
                    !(prev_word && next_word)
                } else {
                    true
                };
                if word_ok {
                    if let Some(end) = find_marker(&chars, i + 1, c, 1) {
                        let inner: String = chars[i + 1..end].iter().collect();
                        if !inner.trim().is_empty() {
                            flush_buf(&mut segs, &mut buf);
                            segs.push(MdSeg { text: inner, kind: MdSegKind::Italic, url: String::new() });
                            i = end + 1;
                            continue;
                        }
                    }
                }
            }
            buf.push(c);
            i += 1;
            continue;
        }
        // Mention @nama — bukan bagian dari email (char sebelum
        // @ bukan huruf/angka).
        if c == '@' {
            let prev_ok = i == 0 || !chars[i - 1].is_alphanumeric();
            if prev_ok {
                let mut j = i + 1;
                while j < chars.len()
                    && (chars[j].is_alphanumeric() || matches!(chars[j], '_' | '-' | '.'))
                {
                    j += 1;
                }
                if j > i + 1 {
                    let name: String = chars[i..j].iter().collect();
                    flush_buf(&mut segs, &mut buf);
                    segs.push(MdSeg { text: name, kind: MdSegKind::Mention, url: String::new() });
                    i = j;
                    continue;
                }
            }
            buf.push(c);
            i += 1;
            continue;
        }
        // URL telanjang.
        if starts_bare_url(&chars, i) {
            let mut j = i;
            while j < chars.len() && is_url_char(chars[j]) {
                j += 1;
            }
            let mut end = j;
            while end > i && matches!(chars[end - 1], '.' | ',' | ';' | ':' | '!' | '?') {
                end -= 1;
            }
            if end > i {
                let mut url: String = chars[i..end].iter().collect();
                if url.starts_with("www.") {
                    url = format!("https://{url}");
                }
                let text: String = chars[i..end].iter().collect();
                flush_buf(&mut segs, &mut buf);
                segs.push(MdSeg { text, kind: MdSegKind::Link, url });
                i = end;
                continue;
            }
        }
        buf.push(c);
        i += 1;
    }
    flush_buf(&mut segs, &mut buf);
    merge_adjacent(segs)
}

// ------------------------- word wrap -------------------------

/// Satu kata beserta gayanya (unit wrap). `space_before` = ada spasi
/// di sumber sebelum kata ini (antar kata maupun antar segmen —
/// mis. `**tebal** biasa`: kata "biasa" didahului spasi dari segmen
/// sebelumnya; tanpa ini render jadi "tebalbiasa").
#[derive(Debug, Clone)]
struct Word {
    text: String,
    kind: MdSegKind,
    url: String,
    width: f32,
    space_before: bool,
}

fn seg_to_words(seg: &MdSeg, font_px: f32, prev_ended_with_space: bool) -> Vec<Word> {
    let mut out = Vec::new();
    // Kata pertama: spasi di awal segmen ini, atau segmen
    // sebelumnya berakhir dengan spasi. Kata berikut: selalu
    // dipisah spasi (split(' ') membuang pemisahnya).
    let mut space_before = prev_ended_with_space || seg.text.starts_with(' ');
    for w in seg.text.split(' ') {
        if w.is_empty() {
            continue;
        }
        let probe = MdSeg { text: w.to_string(), kind: seg.kind, url: seg.url.clone() };
        out.push(Word {
            text: w.to_string(),
            kind: seg.kind,
            url: seg.url.clone(),
            width: seg_text_width(&probe, font_px),
            space_before,
        });
        space_before = true;
    }
    out
}

/// Pecah satu kata panjang jadi potongan-potongan muat lebar.
/// Hanya potongan pertama mewarisi `space_before` kata asal.
fn split_long_word(word: &Word, avail: f32, font_px: f32) -> Vec<Word> {
    let mut out = Vec::new();
    let mut cur = String::new();
    let mut cur_w = 0.0f32;
    let mut first_piece = true;
    for ch in word.text.chars() {
        let probe = MdSeg { text: ch.to_string(), kind: word.kind, url: word.url.clone() };
        let cw = seg_text_width(&probe, font_px);
        if !cur.is_empty() && cur_w + cw > avail {
            out.push(Word { text: std::mem::take(&mut cur), kind: word.kind, url: word.url.clone(), width: cur_w, space_before: if first_piece { word.space_before } else { false } });
            cur_w = 0.0;
            first_piece = false;
        }
        cur.push(ch);
        cur_w += cw;
    }
    if !cur.is_empty() {
        out.push(Word { text: cur, kind: word.kind, url: word.url.clone(), width: cur_w, space_before: if first_piece { word.space_before } else { false } });
    }
    out
}

fn words_to_segments(words: &[Word]) -> Vec<MdSeg> {
    let mut segs: Vec<MdSeg> = Vec::new();
    for w in words {
        if let Some(last) = segs.last_mut() {
            if last.kind == w.kind && last.url == w.url {
                if w.space_before {
                    last.text.push(' ');
                }
                last.text.push_str(&w.text);
                continue;
            }
        }
        // Spasi antar-segmen ditempel di depan teks segmen baru
        // (kecuali kata pertama baris — spasi awal baris dibuang).
        let text = if w.space_before && !segs.is_empty() {
            format!(" {}", w.text)
        } else {
            w.text.clone()
        };
        segs.push(MdSeg { text, kind: w.kind, url: w.url.clone() });
    }
    segs
}

/// Bungkus segmen-segmen jadi baris-baris muat `avail_px`.
/// Baris pertama memakai `marker`, baris lanjutan marker "".
fn wrap_segments(
    segs: &[MdSeg],
    avail_px: f32,
    font_px: f32,
    kind: MdLineKind,
    indent: i32,
    marker: &str,
) -> Vec<MdLine> {
    let avail = (avail_px * 0.97).max(24.0);
    let space_w = 0.25 * font_px;
    let mut words: Vec<Word> = Vec::new();
    let mut prev_space = false;
    for s in segs {
        words.extend(seg_to_words(s, font_px, prev_space));
        prev_space = s.text.ends_with(' ');
    }
    // Kata yang sendirian sudah lebih lebar dari baris -> pecah.
    let mut flat: Vec<Word> = Vec::new();
    for w in words {
        if w.width > avail {
            flat.extend(split_long_word(&w, avail, font_px));
        } else {
            flat.push(w);
        }
    }
    let mut rows: Vec<MdLine> = Vec::new();
    let mut cur: Vec<Word> = Vec::new();
    let mut cur_w = 0.0f32;
    let mut first = true;
    for w in flat {
        let w_width = w.width;
        let add = if cur.is_empty() { w_width } else { cur_w + space_w + w_width };
        if !cur.is_empty() && add > avail {
            rows.push(make_row(kind, indent, if first { marker } else { "" }, &cur, 0.0));
            first = false;
            cur = vec![w];
            cur_w = w_width;
        } else {
            cur_w = add;
            cur.push(w);
        }
    }
    if !cur.is_empty() || rows.is_empty() {
        rows.push(make_row(kind, indent, if first { marker } else { "" }, &cur, 0.0));
    }
    // Pecah baris yang segmennya > batas slot Slint.
    let mut out: Vec<MdLine> = Vec::new();
    for row in rows {
        if row.segments.len() <= MAX_SEGMENTS_PER_LINE {
            out.push(row);
        } else {
            let mut rest = row.segments;
            let mut first_chunk = true;
            while !rest.is_empty() {
                let take = rest.len().min(MAX_SEGMENTS_PER_LINE);
                let chunk: Vec<MdSeg> = rest.drain(..take).collect();
                // `text` = versi POLOS (markup di-strip) supaya baris
                // ini tetap selectable seperti teks biasa (keluhan
                // abeng 9 Des 2026: deskripsi/komentar harus bisa
                // diblok normal). Segmen bergaya tidak lagi dirender
                // saat text terisi.
                let plain: String = chunk.iter().map(|s| s.text.clone()).collect();
                out.push(MdLine {
                    kind: row.kind,
                    indent: row.indent,
                    marker: if first_chunk { row.marker.clone() } else { String::new() },
                    text: plain,
                    segments: chunk,
                    gap: 0.0,
                });
                first_chunk = false;
            }
        }
    }
    out
}

fn make_row(kind: MdLineKind, indent: i32, marker: &str, words: &[Word], gap: f32) -> MdLine {
    let segments = words_to_segments(words);
    // Teks polos untuk seleksi normal (markup dibuang): heading tebal /
    // bullet ber-bold / baris ber-link tetap bisa diblok & Ctrl+C bersih.
    let text: String = segments.iter().map(|s| s.text.clone()).collect();
    MdLine {
        kind,
        indent,
        marker: marker.to_string(),
        text,
        segments,
        gap,
    }
}

// ------------------------- parsing blok -------------------------

/// Parse Markdown lengkap jadi baris-baris render.
/// `width_px` = lebar area teks (px logis), `base_font_px`
/// = ukuran font isi (12px di detail/komentar).
/// Teks polos PENUH dari sumber Markdown (tanpa sintaks `**`, backtick,
/// `[]()`), dipakai Slint sebagai sumber Ctrl+C setelah Ctrl+A
/// (keluhan abeng 9 Des 2026: Ctrl+A hanya memblok satu blok).
/// Diparse dengan lebar sangat besar supaya TIDAK ada pemecahan baris
/// buatan; struktur list tetap lewat prefix marker.
pub fn plain_text(src: &str) -> String {
    let lines = parse_markdown(src, 100_000.0, 12.0);
    let mut out: Vec<String> = Vec::new();
    for l in lines {
        let body = if l.text.is_empty() {
            l.segments.iter().map(|s| s.text.as_str()).collect::<String>()
        } else {
            l.text.clone()
        };
        match l.kind {
            MdLineKind::Blank => out.push(String::new()),
            MdLineKind::Bullet | MdLineKind::Numbered => {
                // 10 Des 2026 (pilihan abeng): marker TIDAK ikut teks —
                // diganti indent spasi (lebar marker + 1 spasi). Spasi ini
                // ikut tercopy, tapi marker "•"/"1." tidak.
                let indent = " ".repeat(if l.marker.is_empty() { 2 } else { l.marker.chars().count() + 1 });
                let extra = l.indent as usize * 2;
                out.push(format!("{}{}{}", " ".repeat(extra), indent, body));
            }
            _ => out.push(body),
        }
    }
    while out.last().map(|s| s.is_empty()).unwrap_or(false) {
        out.pop();
    }
    out.join("\n")
}
pub fn parse_markdown(src: &str, width_px: f32, base_font_px: f32) -> Vec<MdLine> {
    let src = src.replace("\r\n", "\n").replace('\r', "\n");
    let lines: Vec<&str> = src.lines().collect();
    let mut out: Vec<MdLine> = Vec::new();
    let mut i = 0usize;
    let mut in_code = false;
    let mut code_buf: Vec<String> = Vec::new();
    // Paragraf berjalan: baris-barisnya dirender satu-satu
    // (baris baru tunggal = baris baru, ala Trello).
    let mut para: Vec<String> = Vec::new();
    let flush_para = |out: &mut Vec<MdLine>, para: &mut Vec<String>| {
        if para.is_empty() {
            return;
        }
        let mut rows = std::mem::take(para);
        // Baris kosong di ekor = pemisah ke blok berikutnya: buang dari
        // teks selectable (jaraknya dari gap blok).
        let mut trail_blanks = 0usize;
        while rows.last().map(|l| l.trim().is_empty()).unwrap_or(false) {
            rows.pop();
            trail_blanks += 1;
        }
        if rows.is_empty() {
            return;
        }
        // Trail blank TIDAK jadi MdLine sendiri: jarak antar blok sudah
        // datang dari gap 8px blok (Blank terpisah malah memutus seleksi).
        let push_trail = |_out: &mut Vec<MdLine>, _n: usize| {};
        // Paragraf POLOS (semua baris = tepat satu segmen Plain,
        // tanpa markup apa pun) → SATU MdLine ber-"text". MarkdownView
        // (ui/trello-detail.slint) merendernya sebagai SATU TextInput
        // multi-baris read-only: seleksi bisa LINTAS baris + Ctrl+C
        // bersih tanpa sintaks Markdown, dan Slint yang m-wrap teks
        // (metrik font asli, bukan estimasi di sini). Baris yang
        // mengandung markup tetap lewat jalur wrap per baris.
        // Segmen tetap diisi untuk paragraf satu-baris supaya bentuk
        // lama (kind Para + 1 segmen) dipertahankan.
        // Paragraf multi-baris SELALU digabung jadi satu blok polos
        // (markup di-strip lewat teks segmen) supaya seleksi lintas
        // baris sama seperti Trello. Baris tunggal ber-markup tetap
        // lewat jalur segmen bergaya di bawah.
        if rows.len() > 1 {
            let text = rows
                .iter()
                .map(|l| parse_inline(l).iter().map(|s| s.text.clone()).collect::<String>())
                .collect::<Vec<_>>()
                .join("\n");
            out.push(MdLine {
                kind: MdLineKind::Para,
                indent: 0,
                marker: String::new(),
                text,
                segments: vec![],
                gap: 8.0,
            });
            push_trail(out, trail_blanks);
            return;
        }
        // Baris kosong di tengah paragraf bukan pemutus seleksi: paragraf
        // polos yang dipisah baris kosong tetap SATU blok multi-baris
        // (drag bisa turun melewatinya, seperti Trello).
        let all_plain = rows.iter().all(|l| {
            if l.trim().is_empty() {
                return true;
            }
            let s = parse_inline(l);
            s.len() == 1 && s[0].kind == MdSegKind::Plain
        });
        if all_plain {
            let text = rows.join("\n");
            let segments = if rows.len() == 1 {
                parse_inline(&rows[0])
            } else {
                vec![]
            };
            out.push(MdLine {
                kind: MdLineKind::Para,
                indent: 0,
                marker: String::new(),
                text,
                segments,
                gap: 8.0,
            });
            push_trail(out, trail_blanks);
            return;
        }
        let n = rows.len();
        for (idx, line) in rows.into_iter().enumerate() {
            let segs = parse_inline(&line);
            let font_px = font_px_for(MdLineKind::Para, base_font_px);
            let mut wrapped = wrap_segments(&segs, width_px, font_px, MdLineKind::Para, 0, "");
            let last = wrapped.len().saturating_sub(1);
            for (wi, w) in wrapped.iter_mut().enumerate() {
                if wi == last && idx == n - 1 {
                    w.gap = 8.0;
                }
            }
            out.append(&mut wrapped);
        }
    };

    while i < lines.len() {
        let raw = lines[i];
        let line = raw.trim_end();
        let stripped = line.trim_start();
        let lead = line.len() - stripped.len();

        // Pagar blok kode ``` — buka/tutup.
        if stripped.starts_with("```") {
            if in_code {
                // Tutup blok.
                in_code = false;
                let text = code_buf.join("\n");
                code_buf.clear();
                out.push(MdLine {
                    kind: MdLineKind::Code,
                    indent: 0,
                    marker: String::new(),
                    text,
                    segments: vec![],
                    gap: 8.0,
                });
            } else {
                flush_para(&mut out, &mut para);
                in_code = true;
            }
            i += 1;
            continue;
        }
        if in_code {
            code_buf.push(line.to_string());
            i += 1;
            continue;
        }

        // Baris kosong = pemisah blok, TAPI tetap dicatat di paragraf
        // berjalan supaya blok polos berikutnya menyambung (selectable
        // ala Trello). flush_para memisahkan blank di ekor.
        if stripped.is_empty() {
            if !para.is_empty() {
                // Masih di tengah paragraf: blank ikut ke blok selectable
                // (drag bisa turun melewatinya, ala Trello).
                para.push(String::new());
            } else if out.last().map(|l| l.kind) != Some(MdLineKind::Blank) {
                // Di antara blok bergaya: tetap satu Blank (jarak).
                out.push(MdLine::blank());
            }
            i += 1;
            continue;
        }

        // Heading # / ## / ### (butuh spasi setelah pagar).
        if stripped.starts_with('#') {
            let hashes = stripped.chars().take_while(|&c| c == '#').count();
            if (1..=3).contains(&hashes)
                && stripped.chars().nth(hashes) == Some(' ')
            {
                flush_para(&mut out, &mut para);
                let content = stripped[hashes + 1..].trim();
                let kind = match hashes {
                    1 => MdLineKind::H1,
                    2 => MdLineKind::H2,
                    _ => MdLineKind::H3,
                };
                let segs = parse_inline(content);
                let font_px = font_px_for(kind, base_font_px);
                let mut wrapped = wrap_segments(&segs, width_px, font_px, kind, 0, "");
                let last = wrapped.len().saturating_sub(1);
                for (wi, w) in wrapped.iter_mut().enumerate() {
                    if wi == last {
                        w.gap = 8.0;
                    }
                }
                out.append(&mut wrapped);
                i += 1;
                continue;
            }
        }

        // Quote > ...
        if stripped.starts_with("> ") || stripped == ">" {
            flush_para(&mut out, &mut para);
            let content = stripped.strip_prefix('>').unwrap_or("").trim_start();
            let segs = parse_inline(content);
            let font_px = font_px_for(MdLineKind::Quote, base_font_px);
            let avail = (width_px - QUOTE_BAR_W).max(24.0);
            let mut wrapped = wrap_segments(&segs, avail, font_px, MdLineKind::Quote, 0, "");
            let last = wrapped.len().saturating_sub(1);
            for (wi, w) in wrapped.iter_mut().enumerate() {
                if wi == last {
                    w.gap = 8.0;
                }
            }
            out.append(&mut wrapped);
            i += 1;
            continue;
        }

        // Bullet - / * / + (indent 0..3 spasi; 2 spasi = tingkat 1).
        if lead <= 3 {
            if let Some(rest) = stripped
                .strip_prefix("- ")
                .or_else(|| stripped.strip_prefix("* "))
                .or_else(|| stripped.strip_prefix("+ "))
            {
                flush_para(&mut out, &mut para);
                let indent = (lead / 2) as i32;
                let segs = parse_inline(rest);
                let font_px = font_px_for(MdLineKind::Bullet, base_font_px);
                let avail = (width_px - LIST_MARKER_W - LIST_INDENT_W * indent as f32).max(24.0);
                let mut wrapped =
                    wrap_segments(&segs, avail, font_px, MdLineKind::Bullet, indent, "•");
                // Baris lanjutan item yang sama (indent >= 2 spasi).
                let mut j = i + 1;
                while j < lines.len() {
                    let l2 = lines[j].trim_end();
                    let s2 = l2.trim_start();
                    let lead2 = l2.len() - s2.len();
                    if lead2 >= 2 && !s2.is_empty() && !s2.starts_with("```") {
                        let segs2 = parse_inline(s2);
                        let mut w2 = wrap_segments(
                            &segs2,
                            avail,
                            font_px,
                            MdLineKind::Bullet,
                            indent,
                            "",
                        );
                        wrapped.append(&mut w2);
                        j += 1;
                    } else {
                        break;
                    }
                }
                let last = wrapped.len().saturating_sub(1);
                for (wi, w) in wrapped.iter_mut().enumerate() {
                    if wi == last {
                        w.gap = 8.0;
                    }
                }
                out.append(&mut wrapped);
                i = j;
                continue;
            }
            // Numbered 1. / 1)
            if let Some((num, rest)) = parse_numbered(stripped) {
                flush_para(&mut out, &mut para);
                let indent = (lead / 2) as i32;
                // (6 Des 2026) Item bernomor = SATU blok polos
                // multi-baris (text) supaya seleksi drag bisa lintas
                // baris seperti Trello; marker "1." tetap di luar
                // area seleksi (dirender Text terpisah di Slint).
                // Gaya inline di dalam item di-strip, sama seperti
                // paragraf multi-baris.
                let mut parts: Vec<String> = vec![rest.to_string()];
                let mut j = i + 1;
                while j < lines.len() {
                    let l2 = lines[j].trim_end();
                    let s2 = l2.trim_start();
                    let lead2 = l2.len() - s2.len();
                    if lead2 >= 2 && !s2.is_empty() && !s2.starts_with("```") {
                        parts.push(s2.to_string());
                        j += 1;
                    } else {
                        break;
                    }
                }
                let text = parts
                    .iter()
                    .map(|l| parse_inline(l).iter().map(|s| s.text.clone()).collect::<String>())
                    .collect::<Vec<_>>()
                    .join("\n");
                out.push(MdLine {
                    kind: MdLineKind::Numbered,
                    indent,
                    marker: format!("{num}."),
                    text,
                    segments: vec![],
                    gap: 8.0,
                });
                i = j;
                continue;
            }
        }

        // Baris biasa = paragraf (satu baris = satu baris render).
        // Blok bersintaks (list/heading/quote/kode) mengakhiri paragraf;
        // sesudah blank hanya teks polos yang boleh menyambung.
        if !para.is_empty() && para.iter().any(|l| l.trim().is_empty()) {
            let is_plain = {
                let segs = parse_inline(line);
                !line.trim().is_empty()
                    && segs.len() == 1
                    && segs[0].kind == MdSegKind::Plain
            };
            if !is_plain {
                flush_para(&mut out, &mut para);
            }
        }
        para.push(line.to_string());
        i += 1;
    }
    if in_code {
        // Pagar penutup hilang — tetap render isi sebagai kode.
        let text = code_buf.join("\n");
        out.push(MdLine {
            kind: MdLineKind::Code,
            indent: 0,
            marker: String::new(),
            text,
            segments: vec![],
            gap: 8.0,
        });
    }
    flush_para(&mut out, &mut para);
    // Buang baris kosong di akhir (ruang kosong di bawah).
    while matches!(out.last(), Some(l) if l.kind == MdLineKind::Blank) {
        out.pop();
    }
    out
}

/// Parse `12. teks` / `12) teks` -> (12, "teks").
fn parse_numbered(s: &str) -> Option<(u32, &str)> {
    let mut digits = String::new();
    for c in s.chars() {
        if c.is_ascii_digit() {
            digits.push(c);
        } else {
            break;
        }
    }
    if digits.is_empty() || digits.len() > 3 {
        return None;
    }
    let rest = &s[digits.len()..];
    if let Some(after) = rest.strip_prefix(". ").or_else(|| rest.strip_prefix(") ")) {
        digits.parse::<u32>().ok().map(|n| (n, after))
    } else {
        None
    }
}

/// Apakah baris (tanpa indent) adalah item list?
fn is_list_line(rest: &str) -> bool {
    rest.starts_with("- ") || rest.starts_with("+ ") || parse_numbered(rest).is_some()
}

/// Satu blok render `MarkdownView` (0.3.55): paragraf (marker kosong)
/// atau satu item list (marker "•" / "1." di luar teks seleksi).
///
/// Latar: Slint `StyledText` memasukkan marker list ke dalam teks
/// paragrafnya (`i-slint-common::styled_text::begin_paragraph` menulis
/// "• "/"1. " ke `text`), jadi satu StyledText untuk seluruh deskripsi
/// membuat marker ikut terblok saat drag-select / ikut tersalin —
/// padahal di Trello asli marker TIDAK ikut seleksi. Blok list
/// dirender marker-nya sebagai `Text` terpisah (tidak selectable),
/// isinya StyledText sendiri.
#[derive(Debug, Clone, PartialEq)]
pub struct MdBlock {
    pub marker: String,
    pub indent: i32,
    pub source: String,
}

/// Pecah sumber Markdown (SUDAH disanitasi oleh
/// `sanitize_md_for_styled`) jadi blok-blok render.
///
/// - Baris-baris non-list berurutan digabung jadi satu blok paragraf
///   (seleksi lintas baris tetap jalan di dalam satu StyledText).
/// - Tiap item list jadi blok sendiri: marker di luar `source`, jadi
///   tidak ikut terblok; isi tetap bisa di-select seperti teks biasa.
/// - Nomor urut dihitung ulang per run dan per tingkat indent (ala
///   CommonMark/Trello: "1. a\n1. b" tampil "1."/"2."); baris kosong
///   tidak memutus run, baris teks biasa memutusnya.
/// - Baris lanjutan item (indent ≥ 2 spasi, tanpa baris kosong di
///   antaranya) menempel ke item di atasnya.
pub fn split_md_blocks(src: &str) -> Vec<MdBlock> {
    let src = src.replace("\r\n", "\n").replace('\r', "\n");
    let lines: Vec<&str> = src.lines().collect();
    let mut blocks: Vec<MdBlock> = Vec::new();
    let mut para: Vec<String> = Vec::new();
    // Nomor berikut per tingkat indent untuk run list bernomor.
    let mut ordered_next: Vec<(i32, u32)> = Vec::new();
    // Gabungkan para jadi satu blok (buang baris kosong di ujung).
    let flush_para = |blocks: &mut Vec<MdBlock>, para: &mut Vec<String>| {
        let start = para.iter().position(|l| !l.trim().is_empty());
        let end = para.iter().rposition(|l| !l.trim().is_empty());
        if let (Some(start), Some(end)) = (start, end) {
            blocks.push(MdBlock {
                marker: String::new(),
                indent: 0,
                source: para[start..=end].join("\n"),
            });
        }
        para.clear();
    };
    let mut i = 0usize;
    while i < lines.len() {
        let line = lines[i];
        let lead = line.len() - line.trim_start_matches(' ').len();
        let rest = &line[lead..];
        let level = (lead / 2) as i32;
        let mut marker: Option<String> = None;
        let mut content = "";
        if let Some(c) = rest
            .strip_prefix("- ")
            .or_else(|| rest.strip_prefix("+ "))
        {
            marker = Some("•".to_string());
            content = c;
            // Item bullet memulai list baru di tingkatnya: run bernomor
            // di tingkat ini dan di bawahnya dihitung ulang, tapi run
            // di tingkat atas (list induk) tetap jalan.
            ordered_next.retain(|(ind, _)| *ind < level);
        } else if let Some((num, c)) = parse_numbered(rest) {
            match ordered_next.iter_mut().find(|(ind, _)| *ind == level) {
                Some((_, next)) => {
                    marker = Some(format!("{next}."));
                    *next += 1;
                }
                None => {
                    ordered_next.push((level, num + 1));
                    marker = Some(format!("{num}."));
                }
            }
            content = c;
        }
        if let Some(marker) = marker {
            flush_para(&mut blocks, &mut para);
            let mut source = content.to_string();
            // Baris lanjutan item (indent ≥ 2, tanpa baris kosong di
            // antaranya, dan bukan item list baru) menempel ke item.
            let mut j = i + 1;
            while j < lines.len() {
                let l2 = lines[j];
                let lead2 = l2.len() - l2.trim_start_matches(' ').len();
                let rest2 = &l2[lead2..];
                if l2.trim().is_empty() || lead2 < 2 || is_list_line(rest2) {
                    break;
                }
                source.push('\n');
                source.push_str(l2);
                j += 1;
            }
            blocks.push(MdBlock { marker, indent: level, source });
            i = j;
            continue;
        }
        // Baris teks biasa mengakhiri semua run list bernomor; baris
        // kosong tidak memutus run (loose list ala CommonMark/Trello).
        if !rest.trim().is_empty() {
            ordered_next.clear();
        }
        para.push(line.to_string());
        i += 1;
    }
    flush_para(&mut blocks, &mut para);
    blocks
}

// ------------------------- toolbar editor -------------------------

/// Baris pertama deskripsi sebagai teks polos (tanpa sintaks
/// Markdown) — dipakai subtitle satu-baris di daftar kartu
/// (CardListWindow) supaya `**tebal**` / `# Judul` tidak tampil
/// mentah di sana. Marker blok di awal baris dikupas, sisanya
/// di-parse inline lalu teks segmen digabung (teks link/mention/
/// kode dipertahankan, sintaksnya dibuang).
pub fn plain_first_line(desc: &str) -> String {
    let first = desc.lines().next().unwrap_or("").trim();
    let mut s = first;
    loop {
        let t = s.trim_start();
        if let Some(rest) = t.strip_prefix('#') {
            s = rest.trim_start();
            continue;
        }
        if let Some(rest) = t.strip_prefix('>') {
            s = rest.trim_start();
            continue;
        }
        if let Some(rest) = t
            .strip_prefix("- ")
            .or_else(|| t.strip_prefix("* "))
            .or_else(|| t.strip_prefix("+ "))
        {
            s = rest;
            continue;
        }
        let digits: String = t.chars().take_while(|c| c.is_ascii_digit()).collect();
        if !digits.is_empty() {
            let rest = &t[digits.len()..];
            if let Some(r) = rest
                .strip_prefix(". ")
                .or_else(|| rest.strip_prefix(") "))
            {
                s = r;
                continue;
            }
        }
        break;
    }
    parse_inline(s)
        .into_iter()
        .map(|seg| seg.text)
        .collect::<String>()
        .trim()
        .to_string()
}

/// Sisipkan snippet Markdown (toolbar editor) ke dalam `text`.
/// `cursor`/`anchor` = byte offset kursor/seleksi dari Slint
/// (`cursor-position-byte-offset`, `anchor-position-byte-offset`).
/// Ada seleksi -> bungkus seleksi; tidak ada -> sisipkan
/// snippet di posisi kursor. Kembalikan teks baru (posisi
/// kursor setelah sisipan tidak bisa diatur dari Slint —
/// TextInput tidak mengekspos setter kursor).
pub fn md_insert(kind: &str, text: &str, cursor: i32, anchor: i32) -> String {
    let len = text.len() as i32;
    let clamp_byte = |p: i32| -> usize {
        let mut p = p.clamp(0, len) as usize;
        while p < text.len() && !text.is_char_boundary(p) {
            p += 1;
        }
        p
    };
    let cur = clamp_byte(cursor);
    let anc = clamp_byte(anchor);
    let (lo, hi) = if cur <= anc { (cur, anc) } else { (anc, cur) };
    let has_sel = lo != hi;

    // Prefix tiap baris (untuk list).
    let prefix_lines = |s: &str, prefix: &dyn Fn(usize) -> String| -> String {
        let mut out = String::new();
        for (idx, line) in s.split('\n').enumerate() {
            if idx > 0 {
                out.push('\n');
            }
            out.push_str(&prefix(idx));
            out.push_str(line);
        }
        out
    };

    if has_sel {
        let sel = &text[lo..hi];
        let replaced = match kind {
            "bold" => format!("**{sel}**"),
            "italic" => format!("*{sel}*"),
            "strike" => format!("~~{sel}~~"),
            "code" => format!("`{sel}`"),
            "link" => format!("[{sel}](https://)"),
            "mention" => format!("@{sel}"),
            "bullet" => prefix_lines(sel, &|_| "- ".to_string()),
            "numbered" => prefix_lines(sel, &|i| format!("{}. ", i + 1)),
            _ => return text.to_string(),
        };
        let mut out = String::with_capacity(text.len() + replaced.len());
        out.push_str(&text[..lo]);
        out.push_str(&replaced);
        out.push_str(&text[hi..]);
        return out;
    }

    let snippet: String = match kind {
        "bold" => "**teks tebal**".to_string(),
        "italic" => "*teks miring*".to_string(),
        "strike" => "~~teks dicoret~~".to_string(),
        "code" => "`kode`".to_string(),
        "link" => "[teks](https://)".to_string(),
        "mention" => "@".to_string(),
        "bullet" => {
            let at_line_start = cur == 0 || text.as_bytes().get(cur - 1) == Some(&b'\n');
            if at_line_start {
                "- ".to_string()
            } else {
                "\n- ".to_string()
            }
        }
        "numbered" => {
            let at_line_start = cur == 0 || text.as_bytes().get(cur - 1) == Some(&b'\n');
            if at_line_start {
                "1. ".to_string()
            } else {
                "\n1. ".to_string()
            }
        }
        _ => return text.to_string(),
    };
    let mut out = String::with_capacity(text.len() + snippet.len());
    out.push_str(&text[..cur]);
    out.push_str(&snippet);
    out.push_str(&text[cur..]);
    out
}

// ------------------------- unit tests -------------------------

#[cfg(test)]
mod tests {
    use super::*;

    fn kinds(segs: &[MdSeg]) -> Vec<MdSegKind> {
        segs.iter().map(|s| s.kind).collect()
    }

    #[test]
    fn inline_bold_italic_code() {
        let segs = parse_inline("Crop **foto** dan *centering* plus `guide`.");
        assert_eq!(
            kinds(&segs),
            vec![
                MdSegKind::Plain,
                MdSegKind::Bold,
                MdSegKind::Plain,
                MdSegKind::Italic,
                MdSegKind::Plain,
                MdSegKind::Code,
                MdSegKind::Plain
            ]
        );
        assert_eq!(segs[1].text, "foto");
        assert_eq!(segs[3].text, "centering");
        assert_eq!(segs[5].text, "guide");
    }

    #[test]
    fn inline_bold_italic_triple() {
        let segs = parse_inline("***penting*** sekali");
        assert_eq!(segs[0].kind, MdSegKind::BoldItalic);
        assert_eq!(segs[0].text, "penting");
    }

    #[test]
    fn inline_underscore_intra_word_not_italic() {
        let segs = parse_inline("file foto_pas.jpg jangan miring");
        assert!(segs.iter().all(|s| s.kind == MdSegKind::Plain));
        let segs = parse_inline("_miring_ dong");
        assert_eq!(segs[0].kind, MdSegKind::Italic);
    }

    #[test]
    fn inline_strikethrough() {
        let segs = parse_inline("ini ~~sudah tidak berlaku~~ lagi");
        assert_eq!(
            kinds(&segs),
            vec![MdSegKind::Plain, MdSegKind::Strike, MdSegKind::Plain]
        );
        assert_eq!(segs[1].text, "sudah tidak berlaku");
        // Tanpa penutup -> literal, `~` tidak ditelan.
        let segs = parse_inline("a ~~b c");
        assert!(segs.iter().all(|s| s.kind == MdSegKind::Plain));
        assert_eq!(segs[0].text, "a ~~b c");
        // Isi kosong / spasi saja -> literal.
        let segs = parse_inline("a ~~~~ b");
        assert!(segs.iter().all(|s| s.kind == MdSegKind::Plain));
    }

    #[test]
    fn inline_image_link_renders_as_clickable_link() {
        let segs = parse_inline("lihat ![foto](https://x.com/f.png) ya");
        assert_eq!(
            kinds(&segs),
            vec![MdSegKind::Plain, MdSegKind::Link, MdSegKind::Plain]
        );
        assert_eq!(segs[1].text, "foto");
        assert_eq!(segs[1].url, "https://x.com/f.png");
        // `!` tanpa link valid tetap literal.
        let segs = parse_inline("hei ![bukan link]");
        assert!(segs.iter().all(|s| s.kind == MdSegKind::Plain));
    }

    #[test]
    fn inline_link_and_bare_url() {
        let segs = parse_inline("lihat [panduan](https://example.com/a) dan https://trello.com/c/xyz.");
        assert_eq!(segs[1].kind, MdSegKind::Link);
        assert_eq!(segs[1].text, "panduan");
        assert_eq!(segs[1].url, "https://example.com/a");
        let link = segs.iter().find(|s| s.kind == MdSegKind::Link && s.text.contains("trello")).unwrap();
        assert_eq!(link.url, "https://trello.com/c/xyz");
        // Titik di akhir URL tidak ikut.
        assert!(!link.url.ends_with('.'));
    }

    #[test]
    fn inline_mention_not_email() {
        let segs = parse_inline("tanya @alif dan @surya-2 ya");
        let mentions: Vec<&MdSeg> =
            segs.iter().filter(|s| s.kind == MdSegKind::Mention).collect();
        assert_eq!(mentions.len(), 2);
        assert_eq!(mentions[0].text, "@alif");
        let segs = parse_inline("email ke budi@sekolah.id bukan mention");
        assert!(segs.iter().all(|s| s.kind != MdSegKind::Mention));
    }

    #[test]
    fn inline_unclosed_markers_are_literal() {
        let segs = parse_inline("bintang ** tanpa tutup dan * satu");
        assert!(segs.iter().all(|s| s.kind == MdSegKind::Plain));
    }

    #[test]
    fn blocks_lists_heading_quote_code() {
        let md = "# Judul\n\n- satu\n- **dua** tebal\n\n1. pertama\n2. kedua\n\n> kutipan *miring*\n\n```\nbaris kode\nkedua\n```\n\nparagraf biasa";
        let lines = parse_markdown(md, 360.0, 12.0);
        let kinds: Vec<MdLineKind> = lines.iter().map(|l| l.kind).collect();
        assert!(kinds.contains(&MdLineKind::H1));
        assert_eq!(kinds.iter().filter(|k| **k == MdLineKind::Bullet).count(), 2);
        assert_eq!(kinds.iter().filter(|k| **k == MdLineKind::Numbered).count(), 2);
        assert!(kinds.contains(&MdLineKind::Quote));
        assert!(kinds.contains(&MdLineKind::Code));
        assert!(kinds.contains(&MdLineKind::Para));
        let code = lines.iter().find(|l| l.kind == MdLineKind::Code).unwrap();
        assert_eq!(code.text, "baris kode\nkedua");
        let numbered: Vec<&MdLine> =
            lines.iter().filter(|l| l.kind == MdLineKind::Numbered).collect();
        assert_eq!(numbered[0].marker, "1.");
        assert_eq!(numbered[1].marker, "2.");
    }

    #[test]
    fn wrap_never_exceeds_width() {
        let md = "Ini kalimat yang cukup panjang dengan **kata tebal** di tengahnya dan sebuah [tautan panjang](https://example.com/jalan/panjang) supaya baris terpaksa membungkus.";
        let lines = parse_markdown(md, 200.0, 12.0);
        assert!(lines.len() > 1);
        for l in &lines {
            if l.kind == MdLineKind::Para {
                // Spasi antar-kata hidup DI DALAM teks segmen (bukan
                // antar-segmen), jadi lebar baris = jumlah lebar
                // segmen saja — tanpa tambahan per batas segmen.
                let w: f32 = l.segments.iter().map(|s| seg_text_width(s, 12.0)).sum::<f32>();
                assert!(w <= 200.0 * 0.97 + 1.0, "baris meluber: {w} {l:?}");
                assert!(l.segments.len() <= MAX_SEGMENTS_PER_LINE);
            }
        }
    }

    #[test]
    fn wrap_short_text_stays_one_line() {
        let lines = parse_markdown("Edit pas foto sekolah.", 360.0, 12.0);
        let paras: Vec<&MdLine> = lines.iter().filter(|l| l.kind == MdLineKind::Para).collect();
        assert_eq!(paras.len(), 1);
        assert_eq!(paras[0].segments.len(), 1);
    }

    #[test]
    fn wrap_keeps_space_between_segments() {
        // Regresi 28 Nov 2026: spasi antar-segmen hilang di render
        // ("**Diperbaiki** via" jadi "Diperbaikivia").
        let lines = parse_markdown(
            "**Diperbaiki** via editor — *cek lagi* [panduan](https://trello.com/b/contoh) @achmadysaifuloh dan `accent`",
            2000.0,
            12.0,
        );
        // Satu paragraf bisa jadi >1 MdLine (chunk maks 6 segmen)
        // — gabung semua baris Para untuk teks render utuh.
        let rendered: String = lines
            .iter()
            .filter(|l| l.kind == MdLineKind::Para)
            .flat_map(|l| l.segments.iter())
            .map(|s| s.text.as_str())
            .collect();
        assert_eq!(
            rendered,
            "Diperbaiki via editor — cek lagi panduan @achmadysaifuloh dan accent"
        );
        // Kata pertama baris tidak boleh berawalan spasi.
        let first = lines.iter().find(|l| l.kind == MdLineKind::Para).unwrap();
        assert!(!first.segments[0].text.starts_with(' '));
    }

    #[test]
    fn plain_first_line_strips_markdown() {
        assert_eq!(
            plain_first_line("**Diperbaiki** via editor — *cek lagi* [panduan](https://trello.com/b/contoh) @achmadysaifuloh"),
            "Diperbaiki via editor — cek lagi panduan @achmadysaifuloh"
        );
        assert_eq!(plain_first_line("# Catatan MI Manaratul Islam\nisi"), "Catatan MI Manaratul Islam");
        assert_eq!(plain_first_line("- PAS FOTO (20RB)\n- ID CARD"), "PAS FOTO (20RB)");
        assert_eq!(plain_first_line("1. Cek logo terlihat\n2. Simpan"), "Cek logo terlihat");
        assert_eq!(plain_first_line("> Catatan QC: terang"), "Catatan QC: terang");
        assert_eq!(plain_first_line("Kode warna `accent` dipakai"), "Kode warna accent dipakai");
        assert_eq!(plain_first_line(""), "");
        assert_eq!(plain_first_line("\n\nisi"), "");
    }

    #[test]
    fn plain_paragraph_merges_into_one_selectable_block() {
        // Paragraf polos = SATU MdLine `text` multi-baris — MarkdownView
        // merendernya jadi satu TextInput (seleksi lintas baris).
        let lines = parse_markdown("baris satu\nbaris dua", 360.0, 12.0);
        assert_eq!(lines.len(), 1);
        assert_eq!(lines[0].kind, MdLineKind::Para);
        assert_eq!(lines[0].text, "baris satu\nbaris dua");
        // Satu baris polos: bentuk lama dipertahankan (Para + 1 segmen).
        let one = parse_markdown("Edit pas foto sekolah.", 360.0, 12.0);
        assert_eq!(one.len(), 1);
        assert_eq!(one[0].segments.len(), 1);
        assert!(!one[0].text.is_empty());
        // Baris mengandung markup BUKAN blok polos (tetap per segmen).
        // Paragraf multi-baris digabung jadi SATU blok polos (markup
        // di-strip) supaya seleksi lintas baris seperti Trello.
        let mixed = parse_markdown("polos
**tebal**", 360.0, 12.0);
        assert_eq!(mixed.len(), 1);
        assert_eq!(mixed[0].text, "polos
tebal");
    }

    #[test]
    fn plain_text_joins_every_block_without_markup() {
        // 10 Des 2026 (keputusan abeng): marker list DIGANTI indent spasi,
        // jadi marker "•"/"1." TIDAK boleh muncul di teks yang bisa
        // diblok/dicopy — hanya spasinya.
        let md = "# Judul\n\n- bullet **dua**\n1. nomor `satu`\n> kutipan [link](https://x)";
        let plain = plain_text(md);
        assert!(!plain.contains("**"));
        assert!(!plain.contains('`'));
        assert!(!plain.contains("]("));
        assert!(plain.contains("Judul"));
        assert!(!plain.contains("\u{2022}"), "marker bullet tidak boleh ikut: {plain:?}");
        assert!(!plain.contains("1. nomor"), "marker angka tidak boleh ikut: {plain:?}");
        assert!(plain.contains("bullet dua"));
        assert!(plain.contains("nomor satu"));
        assert!(plain.contains("kutipan link"));
        // Indent spasi HARUS ada di depan isi item list.
        assert!(plain.lines().any(|l| l.starts_with("  bullet dua")), "indent bullet: {plain:?}");
    }
    #[test]
    fn styled_lines_are_selectable_plain_text() {
        // 9 Des 2026 (permintaan abeng): SEMUA baris harus punya `text`
        // polos supaya dirender satu TextInput selectable — bukan potongan
        // segmen per kata. Markup inline dibuang dari teks, struktur tetap.
        let md = "# Judul\n- bullet **dua**\n1. nomor `satu`\n> kutipan [link](https://x)";
        let lines = parse_markdown(md, 320.0, 12.0);
        for l in &lines {
            assert!(!l.text.contains("**"), "marker bold tersisa: {:?}", l.text);
            assert!(!l.text.contains('`'), "backtick tersisa: {:?}", l.text);
            assert!(!l.text.contains("]("), "sintaks link tersisa: {:?}", l.text);
        }
        let h1 = lines.iter().find(|l| l.kind == MdLineKind::H1).expect("heading hilang");
        assert_eq!(h1.text, "Judul");
        let bullet = lines.iter().find(|l| l.kind == MdLineKind::Bullet).expect("bullet hilang");
        assert_eq!(bullet.text, "bullet dua");
        assert_eq!(bullet.marker, "•");
        let num = lines.iter().find(|l| l.kind == MdLineKind::Numbered).expect("numbered hilang");
        assert_eq!(num.text, "nomor satu");
        assert_eq!(num.marker, "1.");
        let quote = lines.iter().find(|l| l.kind == MdLineKind::Quote).expect("quote hilang");
        assert_eq!(quote.text, "kutipan link");
    }

    #[test]
    fn blank_line_between_plain_paragraphs_stays_selectable() {
        // Baris kosong di antara dua paragraf polos tidak boleh memutus
        // blok seleksi: dulu tiap paragraf jadi TextInput sendiri dan
        // baris kosong = MdLine Blank 6px -> drag berhenti di situ.
        // Sekarang paragraf yang hanya dipisah baris kosong digabung
        // jadi SATU blok multi-baris (baris kosong ikut di dalam teks).
        let md = "NAMA SISWA DAN GURU KEBESARAN TOLONG DIPERKECIL

GELAR GURU S.Pd BUKAN S.PD

Gina Alusihana, S.Pd";
        let lines = parse_markdown(md, 360.0, 12.0);
        let blocks: Vec<&MdLine> = lines.iter().filter(|l| !l.text.is_empty()).collect();
        assert_eq!(blocks.len(), 1, "harus satu blok seleksi, dapat {blocks:?}");
        assert_eq!(blocks[0].text, md);
        // Baris kosong beruntun dirapatkan, tidak ada Blank tersisa.
        assert!(lines.iter().all(|l| l.kind != MdLineKind::Blank));
    }

    #[test]
    fn empty_and_plain_text() {
        assert!(parse_markdown("", 360.0, 12.0).is_empty());
        let lines = parse_markdown("NAMA SEKOLAH : MI MANARATUL ISLAM\n\nALAMAT : Jl. Madrasah No.12", 360.0, 12.0);
        // Dua paragraf yang hanya dipisah baris kosong = SATU blok
        // selectable (drag bisa turun melewati baris kosong ala Trello).
        let paras: Vec<&MdLine> = lines.iter().filter(|l| l.kind == MdLineKind::Para).collect();
        assert_eq!(paras.len(), 1);
        assert_eq!(paras[0].text, "NAMA SEKOLAH : MI MANARATUL ISLAM

ALAMAT : Jl. Madrasah No.12");
    }

    #[test]
    fn md_insert_wrap_selection() {
        assert_eq!(md_insert("bold", "crop foto", 5, 9), "crop **foto**");
        assert_eq!(md_insert("italic", "crop foto", 0, 4), "*crop* foto");
        assert_eq!(md_insert("strike", "crop foto", 5, 9), "crop ~~foto~~");
        assert_eq!(md_insert("code", "a b", 0, 1), "`a` b");
        assert_eq!(md_insert("link", "panduan", 0, 7), "[panduan](https://)");
        assert_eq!(md_insert("bullet", "satu\ndua", 0, 8), "- satu\n- dua");
        assert_eq!(md_insert("numbered", "satu\ndua", 0, 8), "1. satu\n2. dua");
    }

    #[test]
    fn md_insert_snippet_at_cursor() {
        assert_eq!(md_insert("bold", "halo ", 5, 5), "halo **teks tebal**");
        assert_eq!(md_insert("strike", "halo ", 5, 5), "halo ~~teks dicoret~~");
        assert_eq!(md_insert("bullet", "halo", 4, 4), "halo\n- ");
        assert_eq!(md_insert("bullet", "", 0, 0), "- ");
        assert_eq!(md_insert("mention", "tanya ", 6, 6), "tanya @");
        // Offset byte di tengah karakter multi-byte dijepit ke boundary.
        assert_eq!(md_insert("bold", "aé b", 2, 2), "aé**teks tebal** b");
    }

    #[test]
    fn split_md_blocks_para_and_lists() {
        // Paragraf digabung jadi satu blok; marker di luar source.
        let b = split_md_blocks("halo dunia\nbaris dua\n\n- bullet satu\n- bullet **dua**\n\n1. nomor satu\n1. nomor dua");
        assert_eq!(b.len(), 5);
        assert_eq!(b[0].marker, "");
        assert_eq!(b[0].source, "halo dunia\nbaris dua");
        assert_eq!(b[1].marker, "•");
        assert_eq!(b[1].indent, 0);
        assert_eq!(b[1].source, "bullet satu");
        assert_eq!(b[2].marker, "•");
        assert_eq!(b[2].source, "bullet **dua**");
        assert_eq!(b[3].marker, "1.");
        assert_eq!(b[3].source, "nomor satu");
        // Run bernomor dihitung ulang: "1." kedua tampil "2.".
        assert_eq!(b[4].marker, "2.");
        assert_eq!(b[4].source, "nomor dua");
        // Marker tidak ada di dalam source — tidak ikut terblok.
        assert!(b.iter().all(|x| !x.source.contains('•')));
    }

    #[test]
    fn split_md_blocks_nested_and_continuation() {
        let b = split_md_blocks("- induk\n  - anak\n  1. anak nomor\n\nteks biasa\n\n1. lagi");
        assert_eq!(b[0].marker, "•");
        assert_eq!(b[0].source, "induk");
        assert_eq!(b[1].marker, "•");
        assert_eq!(b[1].indent, 1);
        assert_eq!(b[1].source, "anak");
        assert_eq!(b[2].marker, "1.");
        assert_eq!(b[2].indent, 1);
        assert_eq!(b[2].source, "anak nomor");
        assert_eq!(b[3].marker, "");
        assert_eq!(b[3].source, "teks biasa");
        // Baris teks memutus run: "1. lagi" mulai dari 1 lagi.
        assert_eq!(b[4].marker, "1.");
        // Baris lanjutan (indent ≥ 2) menempel ke item di atasnya.
        let b = split_md_blocks("- item\n  lanjutan\n- item dua");
        assert_eq!(b.len(), 2);
        assert_eq!(b[0].source, "item\n  lanjutan");
        assert_eq!(b[1].source, "item dua");
        // Baris kosong di antara item tidak memutus run bernomor.
        let b = split_md_blocks("1. a\n\n1. b");
        assert_eq!(b[1].marker, "2.");
        // Sumber kosong / hanya kosong -> tidak ada blok.
        assert!(split_md_blocks("").is_empty());
        assert!(split_md_blocks("\n\n").is_empty());
    }

}
