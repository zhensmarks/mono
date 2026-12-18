//! Master Browser tree — Panel Samping tab MASTER (30 Nov 2026).
//!
//! Paritas C# `BatchViewModel.LoadMasterNodes` + `MasterNode`
//! (`apps/bmachine/src/BMachine.UI/ViewModels/BatchViewModel.cs`
//! ~1651-1760, `Models/MasterNode.cs`):
//! - Root = tiap entri `Configs.Master.AdditionalPaths` (JSON array
//!   `StoredPathEntry` — dibaca di sini lewat
//!   `panel_extra::AdditionalMasterEntry`, yang sudah mem-parse
//!   bentuk C# maupun port) + path master utama
//!   (`Configs.Master.LastTemplatePath`, nama = nama folder, warna +
//!   ikon default). Urutan: additional dulu, main terakhir.
//! - Root yang tidak ada di disk dilewati (C# `Directory.Exists`).
//! - Anak dimuat LAZY saat node di-expand (C# dummy "Loading..." +
//!   `OnIsExpandedChanged`): satu level saja, folder + file
//!   `.psd`/`.psb` saja, natural sort (`batch::natural_cmp`).
//! - Filter pencarian (`master-search`, C# `MasterSearchText`):
//!   nama root cocok → root di-expand, anak dimuat tanpa filter saat
//!   di-expand; nama tidak cocok → isi dicek rekursif, root ikut
//!   bila ada isi yang cocok (anak hasil filter di-preload +
//!   di-expand, C# `SetChildren` + `IsExpanded = true`).
//! - Double-click file = salin ke folder output Forja aktif
//!   (`CopyMasterFileCommand` C# menyalin ke `MasterBrowserTargetPath`
//!   = folder target yang dipilih di tree batch; di port tidak ada
//!   target per-node, jadi targetnya = output root Forja yang aktif;
//!   auto-rename `nama (n).ext` bila sudah ada — SEMANTIK SAMA).
//! - Root tampil tebal + warna/ikon kustom (`MasterNode.IsRoot`,
//!   `NodeColorHex`, `NodeIconKey`); subfolder tidak.

use crate::batch;
use crate::panel_extra::AdditionalMasterEntry;
use std::path::{Path, PathBuf};

/// Ekstensi file yang tampil di Master Browser — SAMA seperti C#
/// `ScanDirectory` (hanya `.psd` / `.psb`).
pub const MASTER_FILE_EXTS: [&str; 2] = ["psd", "psb"];

/// Apakah file ini file master (.psd/.psb, case-insensitive).
pub fn is_master_file(name: &str) -> bool {
    let lower = name.to_lowercase();
    MASTER_FILE_EXTS
        .iter()
        .any(|ext| lower.ends_with(&format!(".{}", ext)))
}

/// Cari JPG/JPEG pasangan file master — port C#
/// `ThumbnailCacheService.ResolvePairJpg`: nama dasar sama + `.jpg` /
/// `.jpeg`, di folder yang sama; fallback scan direktori yang
/// case-insensitive. `None` bila tidak ada pasangan (file tampil
/// sebagai baris biasa, seperti sekarang).
pub fn resolve_pair_jpg(file: &Path) -> Option<PathBuf> {
    let dir = file.parent()?;
    if !dir.is_dir() {
        return None;
    }
    let stem = file.file_stem()?.to_string_lossy().into_owned();
    if stem.is_empty() {
        return None;
    }
    for ext in ["jpg", "jpeg"] {
        let cand = dir.join(format!("{}.{}", stem, ext));
        if cand.is_file() {
            return Some(cand);
        }
    }
    // Fallback case-insensitive (C# memindai direktori).
    let stem_lower = stem.to_lowercase();
    if let Ok(rd) = std::fs::read_dir(dir) {
        for e in rd.flatten() {
            let name = e.file_name().to_string_lossy().into_owned();
            let lower = name.to_lowercase();
            let is_jpg = lower.ends_with(".jpg") || lower.ends_with(".jpeg");
            if !is_jpg {
                continue;
            }
            let base = Path::new(&name)
                .file_stem()
                .map(|s| s.to_string_lossy().to_lowercase())
                .unwrap_or_default();
            if base == stem_lower {
                return Some(e.path());
            }
        }
    }
    None
}

/// Satu root tree master: entri path + node akar `BatchNode` (lazy).
#[derive(Debug, Clone)]
pub struct MasterRoot {
    /// Nama tampil (kustom atau nama folder).
    pub display_name: String,
    pub path: PathBuf,
    /// Warna efektif root (hex, default C# `#4A9EFF`).
    pub color: String,
    /// `true` = warna di atas dipilih user sendiri (di Settings →
    /// Paths); `false` = default — ikon root memakai accent tema
    /// aktif (3 Des 2026, item 8a), bukan biru statis.
    pub custom_color: bool,
    /// Ikon efektif root (nama Lucide port, default `"folder"`).
    pub icon: String,
    /// `true` = path master utama (`LastTemplatePath`), bukan additional.
    pub is_main: bool,
    pub node: batch::BatchNode,
}

/// Satu baris flat yang dikirim ke Slint (sejajar `batch::FlatRow`,
/// ditambah warna + ikon root — dipakai `push_master_tree_to_ui`).
#[derive(Debug, Clone, PartialEq)]
pub struct MasterFlatRow {
    pub id: String,
    pub name: String,
    pub path: String,
    pub depth: i32,
    pub is_dir: bool,
    pub expanded: bool,
    pub has_kids: bool,
    pub selected: bool,
    pub is_root: bool,
    /// Warna root (hex); "" untuk baris bukan-root.
    pub color: String,
    /// `true` = warna root dipilih user sendiri (lihat `MasterRoot`).
    pub custom_color: bool,
    /// Ikon root (nama Lucide); "" untuk baris bukan-root.
    pub icon: String,
    /// Path JPG pasangan file .psd/.psb (C# `ThumbnailSourcePath`);
    /// "" untuk direktori / file tanpa JPG pasangan.
    pub thumb_path: String,
}

/// State tree master: root + filter aktif + seleksi.
#[derive(Debug, Default)]
pub struct MasterTreeState {
    pub roots: Vec<MasterRoot>,
    pub filter: String,
    pub selected: String,
}

/// Cek murah apakah folder punya anak master (subfolder apa pun atau
/// file .psd/.psb, 1 level) — dipakai `has_kids` baris tanpa memuat.
pub fn master_has_kids(dir: &Path) -> bool {
    let Ok(rd) = std::fs::read_dir(dir) else {
        return false;
    };
    for e in rd.flatten() {
        let name = e.file_name().to_string_lossy().into_owned();
        if batch::is_hidden_name(&name) {
            continue;
        }
        let is_dir = e.file_type().map(|t| t.is_dir()).unwrap_or(false);
        if is_dir || is_master_file(&name) {
            return true;
        }
    }
    false
}

/// Baca isi satu folder master: subfolder + file .psd/.psb saja,
/// natural sort (folder dulu, lalu file — SAMA seperti C#
/// `ScanDirectory`). Anak folder BELUM dimuat (lazy) bila `filter`
/// kosong; bila `filter` terisi, semantik filter C# berlaku (lihat
/// `scan_master_children_filtered`).
pub fn scan_master_children(dir: &Path) -> Vec<batch::BatchNode> {
    scan_master_children_filtered(dir, "")
}

/// Varian berfilter (`filter` sudah lowercase + trim; "" = tanpa
/// filter). Aturan C# `ScanDirectory(path, filter)`:
/// - folder yang namanya cocok → ikut, anak dimuat tanpa filter saat
///   di-expand (childFilter = "");
/// - folder yang namanya tidak cocok → dicek rekursif; ikut bila ada
///   isi yang cocok, anak hasil filter di-preload + di-expand;
/// - file .psd/.psb ikut bila namanya cocok.
pub fn scan_master_children_filtered(dir: &Path, filter: &str) -> Vec<batch::BatchNode> {
    let filter = filter.trim().to_lowercase();
    let mut entries: Vec<(String, PathBuf, bool)> = Vec::new();
    if let Ok(rd) = std::fs::read_dir(dir) {
        for e in rd.flatten() {
            let name = e.file_name().to_string_lossy().into_owned();
            if batch::is_hidden_name(&name) {
                continue;
            }
            let is_dir = e.file_type().map(|t| t.is_dir()).unwrap_or(false);
            if !is_dir && !is_master_file(&name) {
                continue;
            }
            entries.push((name, e.path(), is_dir));
        }
    }
    // Folder dulu, lalu file — masing-masing natural sort (C#:
    // `OrderBy(Path.GetFileName, NaturalSortComparer)` per kelompok).
    entries.sort_by(|a, b| {
        b.2.cmp(&a.2)
            .then_with(|| batch::natural_cmp(&a.0, &b.0))
    });
    let mut out = Vec::new();
    for (name, path, is_dir) in entries {
        if filter.is_empty() {
            let mut n = if is_dir {
                batch::BatchNode::new_dir(&path)
            } else {
                batch::BatchNode::new_file(&path)
            };
            n.name = name;
            out.push(n);
            continue;
        }
        let name_matches = name.to_lowercase().contains(&filter);
        if !is_dir {
            if name_matches {
                let mut n = batch::BatchNode::new_file(&path);
                n.name = name;
                out.push(n);
            }
            continue;
        }
        if name_matches {
            // Nama cocok: anak dimuat tanpa filter saat di-expand
            // (childFilter = "" di C#) — tetap lazy di sini.
            let mut n = batch::BatchNode::new_dir(&path);
            n.name = name;
            out.push(n);
            continue;
        }
        // Nama tidak cocok: cek isi rekursif dengan filter yang sama.
        let kids = scan_master_children_filtered(&path, &filter);
        if !kids.is_empty() {
            let mut n = batch::BatchNode::new_dir(&path);
            n.name = name;
            n.children = kids;
            n.children_loaded = true;
            n.expanded = true;
            out.push(n);
        }
    }
    out
}

impl MasterTreeState {
    /// Bangun ulang root dari entri additional + path master utama
    /// (C# `LoadMasterNodes`: additional dulu, main terakhir; path
    /// yang tidak ada di disk dilewati). Tanpa filter semua root
    /// tertutup + anak belum dimuat (lazy); dengan filter, semantik
    /// C# berlaku (nama cocok → expand + anak tanpa filter;
    /// isi cocok → anak hasil filter di-preload + expand).
    pub fn rebuild(&mut self, entries: &[AdditionalMasterEntry], main_path: &str, filter: &str) {
        let filter = filter.trim().to_lowercase();
        self.filter = filter.clone();
        self.roots.clear();
        let mut add_root = |display_name: String,
                            path: &str,
                            color: String,
                            icon: String,
                            is_main: bool,
                            custom_color: bool| {
            let p = PathBuf::from(path);
            if !p.is_dir() {
                return;
            }
            let mut node = batch::BatchNode::new_dir(&p);
            node.name = display_name.clone();
            self.roots.push(MasterRoot {
                display_name,
                path: p,
                color,
                custom_color,
                icon,
                is_main,
                node,
            });
        };
        for e in entries {
            if e.path.trim().is_empty() {
                continue;
            }
            let custom_color = !e.color.trim().is_empty();
            add_root(
                e.display_name(),
                &e.path,
                e.effective_color(),
                e.effective_icon(),
                false,
                custom_color,
            );
        }
        if !main_path.trim().is_empty() {
            let name = crate::panel_extra::folder_name(main_path);
            add_root(
                name,
                main_path,
                crate::panel_extra::DEFAULT_MASTER_COLOR.to_string(),
                "folder".to_string(),
                true,
                false,
            );
        }
        if filter.is_empty() {
            return;
        }
        // Terapkan filter ke tiap root (C# `LoadMasterNodes(filter)`).
        for root in self.roots.iter_mut() {
            let name_matches = root.display_name.to_lowercase().contains(&filter);
            if name_matches {
                // Anak dimuat tanpa filter (C# childFilter = "") —
                // muat 1 level sekarang supaya expand terlihat langsung.
                root.node.children = scan_master_children(&root.path);
                root.node.children_loaded = true;
                root.node.expanded = true;
            } else {
                let kids = scan_master_children_filtered(&root.path, &filter);
                if !kids.is_empty() {
                    root.node.children = kids;
                    root.node.children_loaded = true;
                    root.node.expanded = true;
                }
            }
        }
        // Root yang tidak cocok (nama maupun isi) tidak tampil — sama
        // seperti C# yang tidak menambahkan node dari ScanDirectory
        // yang kosong. Yang cocok ditandai `expanded` di atas.
        self.roots.retain(|r| r.node.expanded);
        // Seleksi yang tidak terlihat lagi ikut dibersihkan.
        if !self.selected.is_empty() && self.find_node(&self.selected).is_none() {
            self.selected.clear();
        }
    }

    /// Cari node (baca saja) berdasarkan path lengkap.
    pub fn find_node(&self, path: &str) -> Option<&batch::BatchNode> {
        for root in &self.roots {
            if root.node.path.to_string_lossy() == path {
                return Some(&root.node);
            }
            if let Some(n) = find_node_in(&root.node, path) {
                return Some(n);
            }
        }
        None
    }

    /// Cari node (mutable) berdasarkan path lengkap.
    pub fn find_node_mut(&mut self, path: &str) -> Option<&mut batch::BatchNode> {
        for root in self.roots.iter_mut() {
            if root.node.path.to_string_lossy() == path {
                return Some(&mut root.node);
            }
            if let Some(n) = find_node_in_mut(&mut root.node, path) {
                return Some(n);
            }
        }
        None
    }

    /// Expand/collapse satu folder. Anak dimuat saat pertama di-expand
    /// (lazy; filter anak = "" bila nama node cocok filter, else
    /// filter aktif — SAMA seperti C# `childFilter`). Mengembalikan
    /// `true` bila node ditemukan + di-toggle.
    pub fn toggle_expand(&mut self, path: &str) -> bool {
        let filter = self.filter.clone();
        let Some(node) = self.find_node_mut(path) else {
            return false;
        };
        if !node.is_dir {
            return false;
        }
        if !node.expanded && !node.children_loaded {
            // Muat anak (1 level) dengan filter yang berlaku untuk
            // subtree ini (C# `ScanDirectory(p, childFilter)`).
            let child_filter = if filter.is_empty()
                || node.name.to_lowercase().contains(&filter)
            {
                ""
            } else {
                filter.as_str()
            };
            node.children = scan_master_children_filtered(&node.path, child_filter);
            node.children_loaded = true;
        }
        node.expanded = !node.expanded;
        true
    }

    /// Pilih satu baris (highlight); "" = tidak ada seleksi.
    pub fn select(&mut self, path: &str) {
        if self.find_node(path).is_some() {
            self.selected = path.to_string();
        } else {
            self.selected.clear();
        }
    }

    /// Baris-baris yang terlihat (root + turunan node yang di-expand).
    pub fn flatten(&self) -> Vec<MasterFlatRow> {
        let mut out = Vec::new();
        for root in &self.roots {
            self.flatten_root(root, &mut out);
        }
        out
    }

    fn flatten_root(&self, root: &MasterRoot, out: &mut Vec<MasterFlatRow>) {
        let n = &root.node;
        let id = n.path.to_string_lossy().into_owned();
        out.push(MasterFlatRow {
            id: id.clone(),
            name: root.display_name.clone(),
            path: id.clone(),
            depth: 0,
            is_dir: true,
            expanded: n.expanded,
            has_kids: if n.children_loaded {
                !n.children.is_empty()
            } else {
                master_has_kids(&n.path)
            },
            selected: self.selected == id,
            is_root: true,
            color: root.color.clone(),
            custom_color: root.custom_color,
            icon: root.icon.clone(),
            thumb_path: String::new(),
        });
        if n.expanded {
            for c in &n.children {
                self.flatten_node(c, 1, out);
            }
        }
    }

    fn flatten_node(&self, node: &batch::BatchNode, depth: i32, out: &mut Vec<MasterFlatRow>) {
        let id = node.path.to_string_lossy().into_owned();
        out.push(MasterFlatRow {
            id: id.clone(),
            name: node.name.clone(),
            path: id.clone(),
            depth,
            is_dir: node.is_dir,
            expanded: node.expanded,
            has_kids: if !node.is_dir {
                false
            } else if node.children_loaded {
                !node.children.is_empty()
            } else {
                master_has_kids(&node.path)
            },
            selected: self.selected == id,
            is_root: false,
            color: String::new(),
            custom_color: false,
            icon: String::new(),
            // File master: cari JPG pasangan (C# ResolvePairJpg di
            // ScanDirectory — di sini saat flatten supaya tes +
            // tampilan memakai satu sumber; murah: 2× stat file,
            // scan direktori hanya bila nama berkas beda case).
            thumb_path: if node.is_dir {
                String::new()
            } else {
                resolve_pair_jpg(&node.path)
                    .map(|p| p.to_string_lossy().into_owned())
                    .unwrap_or_default()
            },
        });
        if node.is_dir && node.expanded {
            for c in &node.children {
                self.flatten_node(c, depth + 1, out);
            }
        }
    }
}

fn find_node_in<'a>(node: &'a batch::BatchNode, path: &str) -> Option<&'a batch::BatchNode> {
    for c in &node.children {
        if c.path.to_string_lossy() == path {
            return Some(c);
        }
        if let Some(n) = find_node_in(c, path) {
            return Some(n);
        }
    }
    None
}

fn find_node_in_mut<'a>(
    node: &'a mut batch::BatchNode,
    path: &str,
) -> Option<&'a mut batch::BatchNode> {
    for c in node.children.iter_mut() {
        if c.path.to_string_lossy() == path {
            return Some(c);
        }
        if let Some(n) = find_node_in_mut(c, path) {
            return Some(n);
        }
    }
    None
}

/// Salin file master ke folder tujuan (C# `CopyMasterFile`):
/// folder tidak bisa disalin; bila nama sudah ada, auto-rename
/// `nama (n).ext`; mengembalikan path tujuan akhir. Error dalam
/// Bahasa Indonesia (ditampilkan sebagai toast).
pub fn copy_master_file(src: &Path, target_dir: &Path) -> Result<PathBuf, String> {
    if !src.is_file() {
        return Err("Bukan file master.".to_string());
    }
    if !target_dir.is_dir() {
        return Err(format!(
            "Folder tujuan tidak ada: {}",
            target_dir.display()
        ));
    }
    let name = src
        .file_name()
        .map(|n| n.to_string_lossy().into_owned())
        .unwrap_or_default();
    let stem = src
        .file_stem()
        .map(|n| n.to_string_lossy().into_owned())
        .unwrap_or_default();
    let ext = src
        .extension()
        .map(|n| format!(".{}", n.to_string_lossy()))
        .unwrap_or_default();
    let mut dest = target_dir.join(&name);
    let mut count = 1;
    while dest.exists() {
        dest = target_dir.join(format!("{} ({}){}", stem, count, ext));
        count += 1;
    }
    std::fs::copy(src, &dest).map_err(|e| format!("Gagal menyalin {}: {}", name, e))?;
    Ok(dest)
}

/// Lebar kartu thumbnail minimum (px) — C# tidak punya lebar kartu
/// tetap (kartu = setengah lebar panel, `(lebar - 8) / 2`), jadi
/// patokan ini diambil dari lebar kartu C# pada lebar panel default
/// 288px: (288 - 8) / 2 = 140.
pub const MASTER_THUMB_CARD_MIN_WIDTH: f32 = 140.0;
/// Jarak antar kolom thumbnail (px) — C#
/// `ThumbnailWrapPanel.ColumnSpacing` = 8.
pub const MASTER_THUMB_COLUMN_SPACING: f32 = 8.0;

/// Jumlah kolom thumbnail dari lebar area konten (px): sebanyak
/// kartu 140px yang muat (gap 8px), MINIMAL 2 bila ada thumbnail
/// (keputusan abeng 3 Des 2026: "boleh mengikuti ukuran saja
/// muatnya berapa, tapi minimal 2 kalau ada thumbnail"). Pada lebar
/// panel default (konten ~264px) hasilnya 2 — sama seperti C# yang
/// selalu 2 kolom; panel yang dilebarkan muat 3+ kolom.
pub fn master_thumb_columns(content_width: f32) -> usize {
    if content_width <= 0.0 {
        return 2;
    }
    let cols = ((content_width + MASTER_THUMB_COLUMN_SPACING)
        / (MASTER_THUMB_CARD_MIN_WIDTH + MASTER_THUMB_COLUMN_SPACING))
        .floor() as usize;
    cols.max(2)
}

/// Posisi grid (baris, kolom, colspan) tiap baris flat — port
/// `ThumbnailWrapPanel` C# (`MeasureOverride`/`ArrangeOverride`,
/// digeneralisasi dari 2 kolom ke N kolom): file ber-preview
/// mengisi sel thumbnail kiri-ke-kanan; baris lain (folder / file
/// tanpa preview) lebar penuh (colspan = cols) dan memaksa baris
/// thumbnail yang tertunda ditutup dulu; thumbnail yang depth-nya
/// beda (bukan saudara sekandung — C# memasangkan hanya anak dari
/// TreeViewItem yang sama) juga memulai baris grid baru.
/// `is_thumb[i]` = baris i benar-benar tampil sebagai kartu
/// (decode JPG berhasil — `mb-has-preview`, BUKAN sekadar punya
/// `thumb_path`), supaya kartu yang gagal decode tidak menyisakan
/// sel setengah lebar.
pub fn layout_master_grid(
    rows: &[MasterFlatRow],
    is_thumb: &[bool],
    cols: usize,
) -> Vec<(i32, i32, i32)> {
    let cols = cols.max(1) as i32;
    let mut out = Vec::with_capacity(rows.len());
    let mut grid_row: i32 = 0;
    let mut col: i32 = 0;
    let mut thumb_depth: Option<i32> = None;
    for (i, r) in rows.iter().enumerate() {
        let thumb = is_thumb.get(i).copied().unwrap_or(false);
        if thumb && thumb_depth == Some(r.depth) && col < cols {
            // Lanjutan baris thumbnail yang sama (saudara sekandung).
            out.push((grid_row, col, 1));
            col += 1;
            if col == cols {
                grid_row += 1;
                col = 0;
                thumb_depth = None;
            }
        } else if thumb {
            // Thumbnail pertama di baris grid baru (baris tertunda
            // ditutup dulu bila ada — `col` langsung jadi 1 di bawah,
            // jadi tidak perlu di-nol-kan di sini).
            if col > 0 {
                grid_row += 1;
            }
            out.push((grid_row, 0, 1));
            col = 1;
            thumb_depth = Some(r.depth);
            if cols == 1 {
                grid_row += 1;
                col = 0;
                thumb_depth = None;
            }
        } else {
            // Baris lebar penuh: tutup baris thumbnail tertunda dulu.
            if col > 0 {
                grid_row += 1;
                col = 0;
                thumb_depth = None;
            }
            out.push((grid_row, 0, cols));
            grid_row += 1;
        }
    }
    out
}

#[cfg(test)]
mod tests {
    use super::*;
    use std::fs;

    fn fixture() -> PathBuf {
        // Dir unik per pemanggilan (counter atomik): tes jalan paralel
        // dalam satu proses, jadi `pid` saja tidak cukup — tanpa ini
        // tes saling menghapus fixture satu sama lain (flaky).
        use std::sync::atomic::{AtomicUsize, Ordering};
        static NEXT: AtomicUsize = AtomicUsize::new(0);
        let n = NEXT.fetch_add(1, Ordering::SeqCst);
        let base = std::env::temp_dir().join(format!(
            "bmachine-master-tree-test-{}-{}",
            std::process::id(),
            n
        ));
        let _ = fs::remove_dir_all(&base);
        // master-a: 2 subfolder + 3 file (1 jpg diabaikan)
        let a = base.join("master-a");
        fs::create_dir_all(a.join("Paket 1")).unwrap();
        fs::create_dir_all(a.join("Paket 10")).unwrap();
        fs::write(a.join("template.psd"), b"psd").unwrap();
        fs::write(a.join("contoh.PSB"), b"psb").unwrap();
        fs::write(a.join("foto.jpg"), b"jpg").unwrap();
        fs::write(a.join("Paket 1").join("isi.psd"), b"psd").unwrap();
        fs::write(a.join("Paket 10").join("lain.psd"), b"psd").unwrap();
        // master-b: kosong (tetap tampil sebagai root)
        fs::create_dir_all(base.join("master-b")).unwrap();
        base
    }

    fn entries(base: &Path) -> Vec<AdditionalMasterEntry> {
        vec![
            AdditionalMasterEntry {
                path: base.join("master-a").to_string_lossy().into_owned(),
                name: "Master A Kustom".into(),
                color: "#FF5722".into(),
                icon: "layers".into(),
                appearance_open: false,
            },
            AdditionalMasterEntry::new(&base.join("master-b").to_string_lossy()),
            AdditionalMasterEntry::new("/tidak/ada/jalan/ini"),
        ]
    }

    #[test]
    fn rebuild_roots_order_and_missing_skipped() {
        let base = fixture();
        let mut st = MasterTreeState::default();
        st.rebuild(&entries(&base), "", "");
        // additional 1 + 2; path yang tidak ada dilewati.
        assert_eq!(st.roots.len(), 2);
        assert_eq!(st.roots[0].display_name, "Master A Kustom");
        assert_eq!(st.roots[0].color, "#FF5722");
        assert_eq!(st.roots[0].icon, "layers");
        assert!(!st.roots[0].is_main);
        assert_eq!(st.roots[1].display_name, "master-b");
        assert!(!st.roots[0].node.expanded);
        assert!(!st.roots[0].node.children_loaded);
        let _ = fs::remove_dir_all(&base);
    }

    #[test]
    fn rebuild_main_path_last_with_defaults() {
        let base = fixture();
        let main = base.join("master-b").to_string_lossy().into_owned();
        let mut st = MasterTreeState::default();
        st.rebuild(&entries(&base)[..1], &main, "");
        assert_eq!(st.roots.len(), 2);
        assert!(st.roots[1].is_main);
        assert_eq!(st.roots[1].display_name, "master-b");
        assert_eq!(st.roots[1].color, crate::panel_extra::DEFAULT_MASTER_COLOR);
        assert_eq!(st.roots[1].icon, "folder");
        let _ = fs::remove_dir_all(&base);
    }

    #[test]
    fn custom_color_flag_only_when_user_picked() {
        let base = fixture();
        let mut st = MasterTreeState::default();
        st.rebuild(&entries(&base), "", "");
        // master-a: warna "#FF5722" dipilih → custom; master-b:
        // tanpa warna → default, bukan custom.
        assert!(st.roots[0].custom_color);
        assert_eq!(st.roots[0].color, "#FF5722");
        assert!(!st.roots[1].custom_color);
        assert_eq!(st.roots[1].color, crate::panel_extra::DEFAULT_MASTER_COLOR);
        // Main path juga bukan custom.
        let main = base.join("master-b").to_string_lossy().into_owned();
        let mut st2 = MasterTreeState::default();
        st2.rebuild(&[], &main, "");
        assert!(!st2.roots[0].custom_color);
        let _ = fs::remove_dir_all(&base);
    }

    #[test]
    fn resolve_pair_jpg_same_stem_jpeg_and_case() {
        let base = fixture();
        let dir = base.join("master-a");
        // template.psd tanpa JPG → None.
        assert_eq!(resolve_pair_jpg(&dir.join("template.psd")), None);
        // Pasangan .jpg (nama sama).
        fs::write(dir.join("template.jpg"), b"jpg").unwrap();
        assert_eq!(
            resolve_pair_jpg(&dir.join("template.psd")),
            Some(dir.join("template.jpg"))
        );
        // Pasangan .jpeg.
        fs::write(dir.join("contoh.jpeg"), b"jpg").unwrap();
        assert_eq!(
            resolve_pair_jpg(&dir.join("contoh.PSB")),
            Some(dir.join("contoh.jpeg"))
        );
        // Case-insensitive: file "LAIN.PSD" + "lain.JPG" (Windows
        // case-insensitive bisa mengembalikan ejaan dari path kueri).
        fs::write(dir.join("lain.JPG"), b"jpg").unwrap();
        let got = resolve_pair_jpg(&dir.join("LAIN.PSD")).unwrap();
        assert_eq!(
            got.file_name()
                .unwrap()
                .to_string_lossy()
                .to_lowercase(),
            "lain.jpg"
        );
        // Direktori → None.
        assert_eq!(resolve_pair_jpg(&dir.join("Paket 1")), None);
        let _ = fs::remove_dir_all(&base);
    }

    #[test]
    fn flatten_marks_thumb_path_for_paired_files() {
        let base = fixture();
        let dir = base.join("master-a");
        fs::write(dir.join("template.jpg"), b"jpg").unwrap();
        let mut st = MasterTreeState::default();
        st.rebuild(&entries(&base), "", "");
        let root_path = st.roots[0].path.to_string_lossy().into_owned();
        assert!(st.toggle_expand(&root_path));
        let rows = st.flatten();
        let tpl = rows.iter().find(|r| r.name == "template.psd").unwrap();
        assert_eq!(tpl.thumb_path, dir.join("template.jpg").to_string_lossy());
        let contoh = rows.iter().find(|r| r.name == "contoh.PSB").unwrap();
        assert_eq!(contoh.thumb_path, "");
        // Folder tidak punya thumb.
        assert_eq!(rows[1].thumb_path, "");
        let _ = fs::remove_dir_all(&base);
    }

    #[test]
    fn scan_only_psd_psb_natural_sort_dirs_first() {
        let base = fixture();
        let kids = scan_master_children(&base.join("master-a"));
        // Folder dulu (Paket 1 < Paket 10 natural), lalu file.
        assert_eq!(kids.len(), 4);
        assert_eq!(kids[0].name, "Paket 1");
        assert_eq!(kids[1].name, "Paket 10");
        assert_eq!(kids[2].name, "contoh.PSB");
        assert_eq!(kids[3].name, "template.psd");
        assert!(kids.iter().all(|k| k.is_dir || is_master_file(&k.name)));
        let _ = fs::remove_dir_all(&base);
    }

    #[test]
    fn toggle_expand_lazy_loads_one_level() {
        let base = fixture();
        let mut st = MasterTreeState::default();
        st.rebuild(&entries(&base), "", "");
        let root_path = st.roots[0].path.to_string_lossy().into_owned();
        assert!(st.toggle_expand(&root_path));
        let rows = st.flatten();
        // root master-a + 4 anak (Paket 1, Paket 10, contoh.PSB,
        // template.psd) + root master-b (masih tertutup).
        assert_eq!(rows.len(), 6);
        assert_eq!(rows[1].depth, 1);
        assert!(rows[1].is_dir && rows[1].has_kids);
        assert!(!rows[3].is_dir);
        assert_eq!(rows[5].name, "master-b");
        // Toggle lagi = collapse.
        assert!(st.toggle_expand(&root_path));
        assert_eq!(st.flatten().len(), 2);
        let _ = fs::remove_dir_all(&base);
    }

    #[test]
    fn filter_name_match_expands_root_unfiltered() {
        let base = fixture();
        let mut st = MasterTreeState::default();
        st.rebuild(&entries(&base), "", "master a");
        // "Master A Kustom" cocok → expand + anak tanpa filter (4).
        assert_eq!(st.roots.len(), 1);
        assert!(st.roots[0].node.expanded);
        assert_eq!(st.flatten().len(), 5);
        let _ = fs::remove_dir_all(&base);
    }

    #[test]
    fn filter_content_match_preloads_filtered_children() {
        let base = fixture();
        let mut st = MasterTreeState::default();
        st.rebuild(&entries(&base), "", "isi");
        // Hanya master-a yang berisi "isi.psd" (di Paket 1).
        assert_eq!(st.roots.len(), 1);
        assert!(st.roots[0].node.expanded);
        let rows = st.flatten();
        // root + Paket 1 (expanded, berisi isi.psd) + isi.psd
        assert_eq!(rows.len(), 3);
        assert_eq!(rows[1].name, "Paket 1");
        assert!(rows[1].expanded);
        assert_eq!(rows[2].name, "isi.psd");
        let _ = fs::remove_dir_all(&base);
    }

    #[test]
    fn filter_no_match_hides_all_roots() {
        let base = fixture();
        let mut st = MasterTreeState::default();
        st.rebuild(&entries(&base), "", "zzzz-tidak-ada");
        assert!(st.roots.is_empty());
        let _ = fs::remove_dir_all(&base);
    }

    #[test]
    fn copy_auto_rename_on_collision() {
        let base = fixture();
        let out = base.join("out");
        fs::create_dir_all(&out).unwrap();
        let src = base.join("master-a").join("template.psd");
        let d1 = copy_master_file(&src, &out).unwrap();
        assert_eq!(d1.file_name().unwrap(), "template.psd");
        let d2 = copy_master_file(&src, &out).unwrap();
        assert_eq!(d2.file_name().unwrap(), "template (1).psd");
        assert!(d1.exists() && d2.exists());
        assert!(copy_master_file(&base.join("master-a"), &out).is_err());
        assert!(copy_master_file(&src, &base.join("tidak-ada")).is_err());
        let _ = fs::remove_dir_all(&base);
    }

    #[test]
    fn has_kids_ignores_non_master_files() {
        let base = fixture();
        assert!(master_has_kids(&base.join("master-a")));
        // master-b kosong → tidak punya anak.
        assert!(!master_has_kids(&base.join("master-b")));
        let only_jpg = base.join("jpg-saja");
        fs::create_dir_all(&only_jpg).unwrap();
        fs::write(only_jpg.join("a.jpg"), b"x").unwrap();
        assert!(!master_has_kids(&only_jpg));
        let _ = fs::remove_dir_all(&base);
    }

    #[test]
    fn select_and_flatten_marks_selected() {
        let base = fixture();
        let mut st = MasterTreeState::default();
        st.rebuild(&entries(&base), "", "");
        let root_path = st.roots[0].path.to_string_lossy().into_owned();
        st.toggle_expand(&root_path);
        let file_path = base
            .join("master-a")
            .join("template.psd")
            .to_string_lossy()
            .into_owned();
        st.select(&file_path);
        let rows = st.flatten();
        let sel: Vec<_> = rows.iter().filter(|r| r.selected).collect();
        assert_eq!(sel.len(), 1);
        assert_eq!(sel[0].name, "template.psd");
        let _ = fs::remove_dir_all(&base);
    }

    /// Baris flat tiruan untuk tes grid: hanya depth + is_thumb yang
    /// dipakai `layout_master_grid`.
    fn grid_rows(specs: &[(i32, bool)]) -> (Vec<MasterFlatRow>, Vec<bool>) {
        let rows = specs
            .iter()
            .enumerate()
            .map(|(i, (depth, _))| MasterFlatRow {
                id: format!("r{}", i),
                name: format!("r{}", i),
                path: format!("/r{}", i),
                depth: *depth,
                is_dir: false,
                expanded: false,
                has_kids: false,
                selected: false,
                is_root: false,
                color: String::new(),
                custom_color: false,
                icon: String::new(),
                thumb_path: String::new(),
            })
            .collect::<Vec<_>>();
        let thumbs = specs.iter().map(|(_, t)| *t).collect::<Vec<_>>();
        (rows, thumbs)
    }

    #[test]
    fn thumb_columns_min_two_and_grows_with_width() {
        // Lebar tidak valid / sangat sempit → tetap 2 (minimal).
        assert_eq!(master_thumb_columns(0.0), 2);
        assert_eq!(master_thumb_columns(-50.0), 2);
        assert_eq!(master_thumb_columns(100.0), 2);
        // Panel default: konten ~264px → 2 (sama seperti C#).
        assert_eq!(master_thumb_columns(264.0), 2);
        // 500px muat 3 kartu 140px (3×140 + 2×8 = 436 ≤ 500 < 592).
        assert_eq!(master_thumb_columns(500.0), 3);
        // 700px muat 4 (4×140 + 3×8 = 584 ≤ 700 < 740).
        assert_eq!(master_thumb_columns(700.0), 4);
        // 1000px muat 6 (6×140 + 5×8 = 880 ≤ 1000 < 1036).
        assert_eq!(master_thumb_columns(1000.0), 6);
    }

    #[test]
    fn layout_grid_pairs_thumbs_two_columns() {
        // folder, 3 thumb (depth 1), file, 1 thumb (depth 1).
        let (rows, thumbs) = grid_rows(&[
            (0, false),
            (1, true),
            (1, true),
            (1, true),
            (1, false),
            (1, true),
        ]);
        let grid = layout_master_grid(&rows, &thumbs, 2);
        assert_eq!(
            grid,
            vec![
                (0, 0, 2), // folder lebar penuh
                (1, 0, 1), // thumb 1
                (1, 1, 1), // thumb 2 (pasangan)
                (2, 0, 1), // thumb 3 (sendiri — baris tertunda)
                (3, 0, 2), // file lebar penuh (tutup baris tertunda)
                (4, 0, 1), // thumb terakhir sendiri
            ]
        );
    }

    #[test]
    fn layout_grid_three_columns_and_depth_break() {
        // dir, 4 thumb depth 1, 1 thumb depth 2 (bukan saudara),
        // dir lagi.
        let (rows, thumbs) = grid_rows(&[
            (0, false),
            (1, true),
            (1, true),
            (1, true),
            (1, true),
            (2, true),
            (0, false),
        ]);
        let grid = layout_master_grid(&rows, &thumbs, 3);
        assert_eq!(
            grid,
            vec![
                (0, 0, 3),
                (1, 0, 1),
                (1, 1, 1),
                (1, 2, 1),
                (2, 0, 1), // thumb ke-4 bungkus ke baris baru
                (3, 0, 1), // depth beda → baris baru walau ada slot
                (4, 0, 3),
            ]
        );
    }

    #[test]
    fn layout_grid_failed_decode_is_full_width() {
        // Thumb yang gagal decode (is_thumb false) = baris biasa.
        let (rows, thumbs) = grid_rows(&[(1, true), (1, false), (1, true)]);
        let grid = layout_master_grid(&rows, &thumbs, 2);
        assert_eq!(grid, vec![(0, 0, 1), (1, 0, 2), (2, 0, 1)]);
    }

    #[test]
    fn layout_grid_empty_and_no_thumbs() {
        let (rows, thumbs) = grid_rows(&[]);
        assert!(layout_master_grid(&rows, &thumbs, 2).is_empty());
        let (rows, thumbs) = grid_rows(&[(0, false), (1, false)]);
        assert_eq!(
            layout_master_grid(&rows, &thumbs, 2),
            vec![(0, 0, 2), (1, 0, 2)]
        );
    }
}
