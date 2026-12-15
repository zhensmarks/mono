# Build tanpa menelan storage (bmachine-rs)

Ditulis 16 Des 2026 setelah `D:` penuh gara-gara artefak build, bukan gara-gara
kode.

## Angka penyebab (terukur, bukan perkiraan)

`apps/bmachine-rs/target/` sebelum dibersihkan = **177,1 GB**:

| Folder | Ukuran | Sebab |
|---|---|---|
| `target/debug/incremental` | 100,1 GB | snapshot inkremental tiap `cargo build` / `cargo test`, tidak pernah dibersihkan |
| `target/release/build` | 30,5 GB | output build script (slint-build, sqlite3 bundled) per versi crate |
| `target/release/deps` | 16,5 GB | 182 exe sisa rebuild LTO, @120 MB |
| `target/release/{.fingerprint,…}` | ~2 GB | metadata |
| `target/x86_64-pc-windows-gnu` | 2,7 GB | sisa build triple lain |

Sesudah pembersihan (16 Des 2026, terukur):

| Tahap | `target/` |
|---|---|
| sebelum | 177,1 GB |
| `debug` + triple lain dihapus, deps disisakan 1 exe, `build/` tua dibuang | 24,6 GB |
| + build/bmachine-* profil lama (851 dir @0,14 GB) dibuang | **10,0 GB** |

Disk `D:` saat itu: 298 GB terpakai → 146 GB (786 GB bebas).

## Kenapa tetap `cargo`

Rust tidak bisa dikompilasi tanpa `rustc`, dan `cargo` adalah yang menyusun
argumen `rustc` + urutan crate + build script (`slint-build`, `rusqlite bundled`).
Mengganti `cargo` dengan `rustc` manual untuk app ini = menulis ulang resolusi
dependensi 500+ crate. Jadi yang dibereskan bukan alatnya, tapi **kebiasaan
build-nya** — itu sumber 150+ GB, bukan cargo-nya.

## Aturan baru

1. **Tidak ada lagi build dev ber-incremental.**
   `Cargo.toml` → `[profile.dev] incremental = false, debug = 0`.
   `installer/build-release.ps1` juga mengunci `CARGO_INCREMENTAL=0`.
   Efek: artefak dev tinggal ratusan MB, tidak ada folder `incremental` yang
   tumbuh tanpa batas.

2. **Iterasi UI pakai profil `quick`** (`lto = false`, `codegen-units = 16`):

   ```powershell
   cd apps\bmachine-rs
   cargo build --profile quick        # exe: target\quick\bmachine.exe
   ```

3. **LTO dimatikan di jalur publish** — bukan selera, ini hasil ukur
   (rebuild setelah `touch src/main.rs`):

   | Config | Rebuild 1 file | Cold build | Ukuran exe |
   |---|---|---|---|
   | fat-LTO + 1 unit (GNU ld) | 11m 42s | 19m 44s | 35,3 MB |
   | thin-LTO + 4 unit (GNU ld) | 11m 42s | 19m 44s | 40,2 MB |
   | **no LTO + 16 unit (GNU ld) — DIPAKAI** | **8m 45s** | **10m 42s** | 49,4 MB |
   | no LTO + rust-lld | 7m 16s | 10m 00s | 49,5 MB (**RUSAK**) |
   | fat-LTO + rust-lld | >13 menit | 34m 41s | 35,3 MB |

   Yang bikin build lama itu **LTO**, bukan linker. `[profile.release]`
   sekarang `lto = false`, `codegen-units = 16`: satu file berubah →
   publish siap dalam ~9 menit (dari ~12). Harga: exe 49 MB (naik 14 MB) —
   tidak ada artinya dibanding 150 GB storage.

   **rust-lld DITOLAK.** Dua kali gagal:
   - `-C link-arg=-fuse-ld=lld` → mingw gcc kirim objek lewat response file,
     lld pecah path pada spasi (`could not open 'ABENG\#PROJECT\...'`).
   - `linker = "rust-lld"` → build jalan, tapi exe **crash saat start**
     (`thread 'main' has overflowed its stack`, 0xC00000FD): rustc tidak
     mengirim `--stack` di jalur lld, jadi PE dapat stack default 1 MB.
     Keuntungannya cuma ~1,5 menit — tidak sebanding risikonya.
     Kalau nanti mau dicoba lagi: tambahkan `-C link-arg=--stack=8388608`
     lalu **wajib** jalankan exe hasilnya sebelum dipakai.

   Sisa waktu 8m45s itu murni kompilasi crate `bmachine` (satu crate besar
   berisi kode hasil generate Slint). Untuk turun lebih jauh, kode harus
   dipecah jadi beberapa crate — itu refactor, bukan setelan.

4. **Rilis selalu lewat `installer/build-release.ps1`** — sekarang otomatis:
   - set env anti-incremental,
   - catat durasi build,
   - setelah exe + payload aman di `dist/`, jalankan `tools/prune-target.ps1`
     (lewati dengan `-SkipPrune`).

5. **Prune manual kapan saja:**

   ```powershell
   powershell -ExecutionPolicy Bypass -File tools\prune-target.ps1 -DryRun     # lihat dulu
   powershell -ExecutionPolicy Bypass -File tools\prune-target.ps1             # bersihkan
   powershell -ExecutionPolicy Bypass -File tools\prune-target.ps1 -Aggressive # hapus target\release juga
   ```

   Yang dibuang: `target/debug`, semua `incremental`, exe `.pdb/.d` lama
   `bmachine-*` (sisakan `-KeepExe`, default 1), `build/<crate>` lebih tua dari
   `-BuildDirDays` (default 7). **Cache crate tetap disimpan**, jadi build
   berikutnya bukan full rebuild.

## Kalau benar-benar mau nol build lokal

Opsi yang tersedia tanpa menyentuh kode:

- **Build di mesin lain** (VM `C:\bm\mono` atau PC lain), lalu salin
  `dist\BMachine-Portable-<ver>.exe` + `dist\lan\` ke folder update NAS. PC ini
  tidak menyimpan `target/` sama sekali.
- **`-Aggressive` setelah tiap rilis**: `target/release` dihapus → sisa ~0 GB,
  harga: build berikutnya full (~10 menit untuk slint).
- GitHub Actions **tidak dipakai** (billing diblokir) — jangan andalkan jalur ini.

## Membersihkan `target` yang sudah bengkak

`rmdir` / `rd` gagal senyap di path panjang. Cara yang terbukti:

```bash
mkdir -p /d/_empty_for_wipe
robocopy 'D:\_empty_for_wipe' 'D:\...\target\debug' /MIR /MT:16 /NFL /NDL /NJH /NJS /R:1 /W:1
rm -rf target/debug
```
