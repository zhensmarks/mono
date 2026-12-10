//! Benchmark: `fast_read_dir` (Atlas-style) vs `std::fs::read_dir`.
//!
//! Cara pakai (Windows):
//!   atlas-bench.exe [folder] [jumlah-file-uji]
//! Tanpa argumen: memakai folder test di %TEMP%\atlas-bench-test dan
//! membuat 5000 file kosong di dalamnya bila belum ada.
//!
//! Output: waktu tiap metode (ms) + jumlah entri + rasio speedup.
//! Di Linux, `fast_read_dir` memakai fallback `std::fs::read_dir`,
//! jadi kedua angka akan mirip — itu wajar; angka Windows-lah yang
//! menentukan.

use atlas_proto::fast_read_dir;
use std::env;
use std::fs;
use std::path::{Path, PathBuf};
use std::time::Instant;

fn std_read_dir(
    path: &Path,
) -> std::io::Result<Vec<(String, bool, bool, u64, std::time::SystemTime)>> {
    let mut out = Vec::new();
    for entry in fs::read_dir(path)? {
        let entry = entry?;
        let name = entry.file_name().to_string_lossy().into_owned();
        let ft = entry.file_type()?;
        let md = entry.metadata().ok();
        out.push((
            name,
            ft.is_dir(),
            ft.is_symlink(),
            md.as_ref().map(|m| m.len()).unwrap_or(0),
            md.as_ref()
                .and_then(|m| m.modified().ok())
                .unwrap_or(std::time::UNIX_EPOCH),
        ));
    }
    Ok(out)
}

fn main() {
    let args: Vec<String> = env::args().collect();
    let dir: PathBuf = args
        .get(1)
        .map(PathBuf::from)
        .unwrap_or_else(|| env::temp_dir().join("atlas-bench-test"));
    let count: usize = args
        .get(2)
        .and_then(|s| s.parse().ok())
        .unwrap_or(5000);

    // Siapkan folder uji dengan file-file kosong + 1 subfolder + 1 symlink.
    if !dir.exists() {
        fs::create_dir_all(&dir).expect("buat folder uji");
    }
    // Subfolder + symlink (untuk uji is_dir / is_symlink).
    let _ = fs::create_dir_all(dir.join("test-subfolder"));
    #[cfg(unix)]
    {
        use std::os::unix::fs::symlink;
        let _ = symlink(dir.join("test-file-00000.txt"), dir.join("test-link.txt"));
    }
    #[cfg(windows)]
    {
        use std::os::windows::fs::symlink_file;
        let _ = symlink_file(
            dir.join("test-file-00000.txt"),
            dir.join("test-link.txt"),
        );
    }
    let existing = fs::read_dir(&dir).map(|rd| rd.count()).unwrap_or(0);
    if existing < count {
        println!(
            "Membuat {} file uji di {} ...",
            count - existing,
            dir.display()
        );
        for i in existing..count {
            let p = dir.join(format!("test-file-{i:05}.txt"));
            let _ = fs::write(&p, b"");
        }
    }

    // Pemanasan (isi cache OS).
    let _ = fast_read_dir(&dir);
    let _ = std_read_dir(&dir);

    // Ukur fast_read_dir.
    let t0 = Instant::now();
    let fast = fast_read_dir(&dir).expect("fast_read_dir");
    let fast_ms = t0.elapsed().as_secs_f64() * 1000.0;

    // Ukur std::fs::read_dir + metadata per entri (cara BMachine kini).
    let t0 = Instant::now();
    let slow = std_read_dir(&dir).expect("std_read_dir");
    let slow_ms = t0.elapsed().as_secs_f64() * 1000.0;

    // Sanity: jumlah entri harus sama.
    println!("Folder: {}", dir.display());
    println!("Entri: fast={} std={}", fast.len(), slow.len());
    println!("fast_read_dir (NtQueryDirectoryFile): {fast_ms:.2} ms");
    println!("std::fs::read_dir + metadata:        {slow_ms:.2} ms");
    if fast_ms > 0.0 {
        println!("Speedup: {:.2}x", slow_ms / fast_ms);
    }
    // Cek isi cocok (nama + is_dir + is_symlink + size + modified
    // sama sesudah diurutkan). Ini yang dipakai `read_folder` BMachine.
    let mut a: Vec<_> = fast
        .iter()
        .map(|e| {
            (
                e.name.clone(),
                e.is_dir,
                e.is_symlink,
                e.size,
                e.modified,
            )
        })
        .collect();
    let mut b: Vec<_> = slow
        .iter()
        .map(|(n, d, s, sz, m)| (n.clone(), *d, *s, *sz, *m))
        .collect();
    a.sort();
    b.sort();
    println!("Isi sama: {}", a == b);
    if a != b {
        // Tampilkan bedanya (maks 5) supaya gampang debug.
        for (x, y) in a.iter().zip(b.iter()).take(5) {
            if x != y {
                println!("  beda: fast={x:?} std={y:?}");
            }
        }
    }
}
