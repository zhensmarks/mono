// DROP-IN: pengganti `read_folder` di `src/explorer.rs` (plug and play).
//
// CARA PAKAI:
//   1. Salin `fast_dir.rs` ke `apps/bmachine-rs/src/fast_dir.rs` dan
//      tambahkan `mod fast_dir;` di `src/main.rs`.
//   2. Di `src/explorer.rs`, GANTI fungsi `read_folder` yang lama
//      dengan fungsi di bawah ini (nama sama, signature sama).
//   3. `cargo build` — selesai. Tidak ada perubahan Cargo.toml,
//      tidak ada perubahan pemanggil (semua pemanggil `read_folder`
//      tetap jalan tanpa diubah).
//
// PERILAKU DIJAMIN SAMA dengan `read_folder` lama:
//   - Filter file tersembunyi (nama diawali '.') kecuali show_hidden.
//   - Symlink: cek target via `fs::metadata` (hanya untuk symlink).
//   - `.lnk` = link. Folder/file/link, icon, ext, base, size_display,
//     date_bucket, format_date — semua logika lama dipertahankan.
//   - Sorting akhir: kind_rank lalu natural_cmp nama — sama.
// SATU-SATUNYA yang berubah: sumber enumerasi. Dulu `std::fs::read_dir`
// + `metadata()` per entri (satu syscall per file); sekarang satu
// panggilan `fast_read_dir` (NtQueryDirectoryFile) yang mengembalikan
// nama + is_dir + is_symlink + size + modified sekaligus.
//
// CATATAN: `fast_read_dir` mengembalikan entri tanpa path lengkap;
// path lengkap dibangun via `path.join(&fe.name)` (sama seperti
// `entry.path()` pada `read_dir`).

pub fn read_folder(path: &Path, show_hidden: bool) -> Vec<FsItem> {
    let mut out: Vec<FsItem> = Vec::new();
    let entries = match crate::fast_dir::fast_read_dir(path) {
        Ok(v) => v,
        Err(_) => return out,
    };
    for fe in entries {
        let name = fe.name;
        if name.is_empty() {
            continue;
        }
        if !show_hidden && name.starts_with('.') {
            continue;
        }
        let p = path.join(&name);
        let mtime = fe.modified;
        let size = fe.size;
        let (kind, is_dir, ext, base, size, size_display) = if fe.is_symlink {
            // Symlink: target folder -> navigasi, target file -> buka file.
            let target_dir = fs::metadata(&p).map(|m| m.is_dir()).unwrap_or(false);
            (
                "link".to_string(),
                target_dir,
                if target_dir {
                    String::new()
                } else {
                    ext_of(&name)
                },
                if target_dir {
                    name.clone()
                } else {
                    base_of(&name)
                },
                0,
                String::new(),
            )
        } else if fe.is_dir {
            (
                "folder".to_string(),
                true,
                String::new(),
                name.clone(),
                0,
                String::new(),
            )
        } else {
            let ext = ext_of(&name);
            // .lnk Windows = shortcut (C# Shortcut) meski di Linux ini file biasa.
            if ext == ".lnk" {
                (
                    "link".to_string(),
                    false,
                    ext,
                    base_of(&name),
                    0,
                    String::new(),
                )
            } else {
                (
                    "file".to_string(),
                    false,
                    ext.clone(),
                    base_of(&name),
                    size,
                    format_size(size),
                )
            }
        };
        let (bucket, days_ago) = date_bucket(mtime);
        let icon = icon_for(&kind, &ext);
        out.push(FsItem {
            name,
            kind,
            icon: icon.to_string(),
            ext,
            base,
            size,
            size_display,
            mtime,
            date_display: format_date(mtime),
            days_ago,
            bucket,
            path: p,
            is_dir,
        });
    }
    out.sort_by(|a, b| {
        kind_rank(&a.kind)
            .cmp(&kind_rank(&b.kind))
            .then_with(|| natural_cmp(&a.name, &b.name))
    });
    out
}
