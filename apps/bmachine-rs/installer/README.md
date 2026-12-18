# Installer + Rilis BMachine (port Rust)

## Nama rilis (keputusan abeng, 29 Nov 19:52)

Nama publik rilis = **"BMachine"** (bukan "bmachine-rs"):

| Yang dilihat user | Nama |
|---|---|
| Judul GitHub Release | `BMachine vX.Y.Z` |
| Tag Git | `bmachine-vX.Y.Z` (mis. `bmachine-v0.2.0`) |
| File installer | `BMachine-Setup-X.Y.Z.exe` |
| Exe terpasang | `BMachine.exe` |
| Exe portable | `BMachine-Portable-X.Y.Z.exe` |
| Shortcut Desktop / Start Menu | `BMachine` |
| Uninstaller | `BMachine` (di Apps & Features) |
| Folder instalasi | `%LOCALAPPDATA%\BMachine` |
| Folder data user | `%APPDATA%\BMachine` (tidak disentuh installer/uninstaller) |

Nama internal `bmachine-rs`: package Cargo `bmachine`, folder
`apps/bmachine-rs/`, binary dev `bmachine.exe`. Installer menamai ulang
exe menjadi `BMachine.exe` saat staging.

## File di folder ini

| File | Fungsi |
|---|---|
| `BMachine.nsi` | Skrip installer NSIS 3 (branding BMachine, icon bunglon). |
| `build-release.ps1` | Bangun release di Windows: `cargo build --release` → staging → manifest LAN → makensis → `dist/`. |
| `staging/` | (Dibuat saat build — JANGAN commit.) Payload: `BMachine.exe` + `Scripts/` + `installed-files.txt`. |

## Isi installer — aturan binding (abeng, 29 Nov 10:00)

**Ikut:** `BMachine.exe`, `Scripts/batch_wrapper.py`,
`Scripts/Master/*.py` (11 file inti; kecuali `_test_*` dan `__pycache__`).

**TIDAK PERNAH ikut / di-overwrite:**

- `Scripts/Action/**` — Action JSX / radial menu (kustomisasi user).
- `scripts.json` — nama/urutan skrip (diatur Script Manager).
- Database + settings di `%APPDATA%\BMachine` (`Radial.Slots`, avatar, dsb).
- File buatan user di luar daftar staging.

Alasan: di C# dulu user sudah atur-atur posisi radial menu, eh update
datang, kustomisasi kehapus. Updater (di dalam app) memakai daftar file
yang sama dari manifest — hanya file terdaftar yang disalin.

Uninstaller hanya menghapus file yang terdaftar di `installed-files.txt`
(yang dipasang installer ini). Data `%APPDATA%\BMachine` tetap ada.

Kenapa `%LOCALAPPDATA%` (bukan Program Files)? Supaya auto-update di dalam
app bisa menimpa exe tanpa prompt UAC. Instalasi tanpa admin.

## Cara rilis (otomatis — yang utama)

1. Pastikan `Cargo.toml` sudah di versi yang mau dirilis, commit + push.
2. `git tag bmachine-vX.Y.Z` (X.Y.Z **harus sama** dengan `Cargo.toml` —
   workflow menggagalkan job bila tidak cocok).
3. `git push origin bmachine-vX.Y.Z`
4. Workflow `.github/workflows/release-bmachine.yml` jalan di GitHub:
   checkout → Rust stable → `cargo build --release` → MinGW + NSIS →
   `build-release.ps1` → GitHub Release **"BMachine vX.Y.Z"** dengan aset
   `BMachine-Setup-X.Y.Z.exe`, `BMachine-Portable-X.Y.Z.exe`, `SHA256SUMS.txt`
   (release notes auto-generate dari commit).
5. User dapat update dari dalam app: Settings → Tentang → PERIKSA UPDATE
   (cek rilis GitHub tag `bmachine-v*`), atau unduh setup.exe dari halaman
   Releases dan jalankan (installer menimpa file lama, kustomisasi aman).

Jalankan manual dari tab Actions → "Release BMachine" → Run workflow
(masukkan versi, mis. `0.2.0` — tetap harus cocok dengan `Cargo.toml`).

## Cara build manual di PC (tanpa GitHub Actions)

Prasyarat sekali saja: install Rust stable + NSIS
(`choco install nsis -y` atau https://nsis.sourceforge.io) + MinGW
(`choco install mingw -y`, untuk linker target windows-gnu).

```powershell
cd <root repo mono>
.\apps\bmachine-rs\installer\build-release.ps1
```

Hasil di `dist/` (root repo):

- `BMachine-Setup-X.Y.Z.exe` — installer
- `BMachine-Portable-X.Y.Z.exe` — exe saja (tanpa installer)
- `SHA256SUMS.txt` — hash kedua file
- `lan/` — `manifest.json` + `changelog.json` + `payload/` — otomatis
  didorong ke folder update NAS port Rust begitu build beres (langkah 8
  `build-release.ps1`, best-effort — NAS tidak ada = peringatan saja,
  build tetap berhasil). Folder NAS BARU, terpisah dari folder C#:
  `\\delapanmataair\Editor\#MASTER DESIGN\SOFTWARE\#PROJECT ROBOT\BMachine-Rust`
  (C# = `...\BMachine`, isinya payload C# + manifest 8.x — jangan dipakai
  port Rust). Atur di app sekali saja: Settings → Tentang → Folder update
  → isi path NAS di atas. Bisa ditimpa env `BMACHINE_NAS_UPDATE_DIR` atau
  `-NasUpdateDir`; lewati dengan `-SkipNasPush`.

## Auto-update di dalam app

Kode: `src/local_update.rs` (cek GitHub dulu, fallback folder LAN) +
Settings → Tentang (folder LAN, toggle auto-check, tombol PERIKSA UPDATE).

- Cek: `GET https://api.github.com/repos/zhensmarks/mono/releases` →
  rilis terbaru tag `bmachine-v*` (bukan draft/prerelease) → bandingkan
  semver dengan `Cargo.toml`. Tag app lain di monorepo diabaikan.
- Pasang (GitHub): unduh `BMachine-Setup-*.exe` → verifikasi SHA-256
  dengan `SHA256SUMS.txt` bila ada → jalankan installer, app menutup.
- Pasang (LAN): seperti C# `LocalUpdateService` — helper PowerShell
  menyalin file komponen per-file (hash) setelah app keluar; bila hanya
  isi skrip berubah, disalin langsung tanpa restart (hot-apply).
- Pola tag di workflow dan di kode cek-update HARUS sama: `bmachine-v*`.

## Yang belum bisa dites dari Linux

- Build installer final + jalankan setup.exe (butuh Windows).
- Update end-to-end lewat GitHub Release (butuh tag pertama di GitHub).
- Pasang update LAN di PC (butuh folder NAS + Photoshop).

Lihat `PERUBAHAN.md` (entri 29 Nov 2026 — installer + auto-update) untuk
daftar lengkap yang terverifikasi vs yang tersisa.
