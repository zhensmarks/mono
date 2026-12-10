# atlas-proto — Prototype enumerasi folder cepat ala Atlas (untuk BMachine)

Prototype standalone (DI LUAR repo BMachine) — tidak menyentuh
`~/workspace/mono-push` sama sekali, supaya Hermes tidak terganggu.
Dibuat atas permintaan abeng (10 Des 2026): terapkan core + teknik
performa Atlas (neondeex/atlas-filemanager) ke BMachine Rust.

## Ide

BMachine saat ini (`apps/bmachine-rs/src/explorer.rs::read_folder`,
baris ~149) memakai `std::fs::read_dir` + `metadata()` per entri —
satu syscall per file, lambat untuk folder berisi ribuan file.

Atlas memakai `NtQueryDirectoryFile` (API kernel Windows via
ntdll.dll): satu panggilan mengembalikan sekumpulan entri sekaligus,
lengkap dengan nama + atribut + ukuran + timestamp. Klaim Atlas:
enumerasi 100.000 file dalam ~37 ms; buka + sort folder 100.000 file
dalam 48 ms vs 5.000 ms+ di Windows Explorer.

Prototype ini mengimplementasikan teknik itu via FFI langsung
(ke ntdll.dll/kernel32.dll, tanpa crate `windows` supaya ringan),
dengan API sederhana:

```rust
pub struct FastEntry { pub name: String, pub is_dir: bool, pub size: u64, pub modified: SystemTime }
pub fn fast_read_dir(path: &Path) -> io::Result<Vec<FastEntry>>
```

## Status verifikasi (10 Des 2026)

- ✅ Build Linux (native, release): sukses, 0 warning.
- ✅ Build Windows cross-compile (`x86_64-pc-windows-gnu`, release):
  sukses, 0 warning. Hasil: `target/x86_64-pc-windows-gnu/release/atlas-bench.exe` (~1,2 MB).
- ✅ Benchmark Linux: 5.000 file (+ subfolder + symlink) → kedua
  metode 5.000 entri, isi SAMA (`Isi sama: true`) — termasuk nama,
  is_dir, is_symlink, size, dan modified. Di Linux `fast_read_dir`
  memakai fallback `std::fs::read_dir`, jadi angkanya mirip — wajar,
  bukan bukti speedup.
- ✅ **Drop-in terverifikasi:** `fast_dir.rs` (file tunggal siap
  salin ke BMachine) dikompilasi langsung via `rustc` sebagai modul
  mandiri — Linux DAN Windows, keduanya exit 0, 0 warning.
- ⚠️ **BUG DITEMUKAN HERMES 10 Des 2026 (SUDAH DIPERBAIKI di source,
  BELUM terverifikasi ulang di Windows):** `atlas-bench.exe` pertama
  panic `Invalid handle` (0 entri) di folder lokal 5000 file, dan
  0 entri (sukses kosong) di folder NAS. Penyebab:
  1. Konstanta `STATUS_NO_MORE_FILES` salah: tertulis 0xC0000018
     (itu `STATUS_NO_MORE_ENTRIES`), yang benar **0x80000006**.
     Akibatnya akhir enumerasi yang normal dianggap error dan
     semua entri yang sudah terkumpul dibuang → 0 entri + panic.
  2. Handle dibuka tanpa `SYNCHRONIZE` — wajib untuk
     `NtQueryDirectoryFile` sinkron.
  3. Status dibaca dari return value saja; yang otoritatif adalah
     `iosb.status` (penting untuk redirector/SMB), dan
     `STATUS_PENDING` harus ditunggu.
  Perbaikan (commit terbaru branch ini): konstanta dibetulkan,
  `SYNCHRONIZE` + `FILE_READ_ATTRIBUTES` ditambahkan ke
  `CreateFileW`, `iosb.status` dipakai sebagai otoritatif,
  `STATUS_PENDING` ditunggu via `WaitForSingleObject`,
  `NO_MORE_FILES`/`NO_MORE_ENTRIES` diperlakukan sebagai akhir
  enumerasi normal. `cargo check --target x86_64-pc-windows-gnu`
  lolos; `fast_dir.rs` mandiri lolos `rustc` Windows.
  **Verifikasi runtime Windows HARUS diulang Hermes** sebelum
  integrasi — jangan anggap beres sebelum `Isi sama: true`.
- ⏳ **BELUM terukur di Windows.** Speedup riil di Windows HARUS
  diukur dulu sebelum integrasi — jalankan `atlas-bench.exe` di PC
  (lihat bawah). Ini satu-satunya hal yang belum terbukti.
- Catatan jujur (temuan Hermes): `std::fs::read_dir` + metadata
  untuk 5000 file lokal cuma ~4,5 ms — premis "Explorer 5000 ms
  untuk 100k file" tidak tereproduksi di sini. Jadi ruang speedup
  untuk folder lokal kecil; manfaat kemungkinan baru terasa di
  folder jaringan / folder sangat besar. Ukur dulu, baru putuskan.

## Plug and play — isi paket ini

Supaya Hermes tinggal salin-tempel tanpa error:

| File | Guna |
| --- | --- |
| `fast_dir.rs` | Modul tunggal siap salin ke `apps/bmachine-rs/src/fast_dir.rs`. Tanpa dependensi, tanpa ubah `Cargo.toml`. |
| `read_folder_fast.rs` | Pengganti fungsi `read_folder` di `src/explorer.rs` (nama + signature sama). Semua logika lama dipertahankan (symlink, `.lnk`, icon, sorting); hanya sumber enumerasinya diganti. |
| `atlas-bench.exe` | (di `target/x86_64-pc-windows-gnu/release/`) Benchmark buat verifikasi di PC sebelum integrasi. **Versi di branch ini masih yang LAMA (bug) — build ulang dari source.** |
| `src/lib.rs` + `src/main.rs` | Sumber prototype (crate `atlas-proto`) — `fast_dir.rs` adalah salinan mandiri dari `lib.rs`. |

Langkah Hermes (3 langkah):
1. Salin `fast_dir.rs` → `apps/bmachine-rs/src/fast_dir.rs`; tambah `mod fast_dir;` di `src/main.rs`.
2. Ganti fungsi `read_folder` di `src/explorer.rs` dengan isi `read_folder_fast.rs`.
3. `cargo build` — selesai. Pemanggil `read_folder` tidak perlu diubah.

## Bug yang sempat ketemu & diperbaiki (penting buat Hermes)

1. **Offset FileName salah (72 → 64).** `FILE_DIRECTORY_INFORMATION`
   = 2×u32 + 6×i64 + 2×u32 = 64 byte; FileName mulai di offset 64,
   bukan 72. Kode awal hardcode 72 — nama file akan terbaca ngawur.
   Sekarang dihitung dari `size_of::<FileDirectoryInformation>()`,
   jangan pernah hardcode lagi.
2. **Akses handle.** `CreateFileW` harus pakai `FILE_LIST_DIRECTORY`
   (0x0001), bukan 0 — NtQueryDirectoryFile butuh akses itu.
3. Konstanta `FILE_ATTRIBUTE_DIRECTORY` sempat terhapus saat edit —
   sudah dikembalikan.

## Cara Hermes memverifikasi di Windows (PC)

> **10 Des 2026 — build sendiri dulu:** `atlas-bench.exe` prebuilt
> di branch ini adalah versi LAMA (bug, jangan dipakai). Linker
> MinGW di VM sedang dipulihkan, jadi exe perbaikan belum bisa
> saya build. Build dari source (Hermes sudah terbukti bisa):
>
> ```
> cargo build --release --target x86_64-pc-windows-gnu
> ```
>
> Hasilnya di `target/x86_64-pc-windows-gnu/release/atlas-bench.exe`.

1. Build `atlas-bench.exe` dari source (di atas), salin ke PC.
2. Jalankan di PowerShell/CMD:
   ```
   atlas-bench.exe "D:\#PROJECT SEKOLAH\2026-2027" 5000
   ```
   Argumen: folder uji + jumlah file uji (dibuat bila kurang).
   Output: waktu `fast_read_dir` vs `std::fs::read_dir + metadata`,
   jumlah entri, rasio speedup, dan `Isi sama: true/false`.
3. Kriteria lolos: `Isi sama: true` DAN speedup jelas (>1,5x) pada
   folder berisi ribuan file. Kalau `Isi sama: false` → JANGAN
   integrasikan, ada bug parsing.

## Jalur integrasi ke BMachine (untuk Hermes, sesudah verifikasi)

1. Pindahkan `fast_read_dir` (dari `src/lib.rs` sini) ke BMachine,
   misal modul baru `src/fast_dir.rs`, atau langsung ganti isi
   `explorer.rs::read_folder`:
   - Ganti `fs::read_dir(path)` + `entry.metadata()` per entri
     dengan satu panggilan `fast_read_dir(path)`.
   - `FastEntry` sudah membawa `name`, `is_dir`, `size`, `modified`
     — cocok dengan field yang dipakai `read_folder` (kind, ext,
     base, size_display, mtime). Sorting name-asc tetap di
     `read_folder` seperti sekarang.
   - Perhatikan: `read_folder` juga menangani symlink (cek target
     via `fs::metadata`) dan `.lnk` — logika itu TETAP, hanya sumber
     enumerasinya yang diganti.
2. Call site lain yang memakai `std::fs::read_dir` (opsional, tahap
   berikutnya): `mc_scan.rs`, `batch.rs`, `toolbox.rs`, `locker.rs`,
   `petdex.rs` — ukur dulu mana yang paling lambat sebelum diganti.
3. `fast_read_dir` Windows-only; di Linux/macOS tetap fallback ke
   `std::fs::read_dir` (BMachine hanya jalan di Windows, jadi aman).
4. Lisensi: teknik ini ditulis ulang dari dokumentasi API Windows
   (bukan salinan kode Atlas), jadi tidak membawa kewajiban AGPL.
   Jangan salin kode Atlas langsung — pakai prototype ini.

## Build

```sh
cargo build --release            # Linux (fallback)
cargo build --release --target x86_64-pc-windows-gnu   # Windows
```

Tidak ada dependensi eksternal (hanya std).
