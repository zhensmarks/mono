# BMachine — Alur Keseluruhan Aplikasi

> Dokumen ini disusun dari kode dan dokumentasi aktual di repo `mono`
> (`apps/bmachine`): `src/BMachine.*`, `Scripts/*`, `RANGKUMAN_PROJECT_BMACHINE.md`,
> `BATCH_DASHBOARD.md`, dan catatan skill internal.
> Tujuan: orang yang membacanya paham **seluruh** alur aplikasi — dari tampilan,
> file master, script JSX/Python, sampai ke "siapa konek ke siapa".

---

## 0. TL;DR (30 detik)

BMachine adalah **dashboard automasi desktop (Avalonia/.NET 8) untuk editor
Photoshop**. Satu aplikasi menyatukan:

1. **Trello** (kanban Editing/Revision/Late + statistik),
2. **Batch Master** — pipeline inti: drop folder foto → salin template PSD
   master → edit redaksi di Photoshop → gandakan per foto → isi foto ke
   Smart Object → simpan/export,
3. **Google Sheets/Drive** (sinkron data + upload hasil),
4. **Folder Locker** (AES-256-GCM + TOTP),
5. **MantraData** (olah Excel/Word, transformasi data, yearbook),
6. **Pixelcut AI**, leaderboard poin, radial menu, log panel, dan kanal
   **update LAN** antar PC kantor.

Alur inti sehari-hari (pipeline master) dalam 1 baris:

```
BUAT MASTER (Python, fase 1)  →  edit PSD di Photoshop  →
DUPLIKAT PSD (Python, fase 2)  →  REPLACE (replace.jsx, isi foto)  →
SEND-TEXT / SAVE MASTER (JSX, teks & simpan)  →  output + OKE BASE
```

---

## 1. Siapa yang pakai, apa yang dikerjakan

- Pengguna: **editor Photoshop** di studio (PC kantor, jaringan
  `\\delapanmataair`).
- Setiap event sekolah punya folder kerja berisi banyak subfolder jenis
  (pas foto, manasik, wisuda, profesi, free sekolah, ...) di dalam folder
  `PILIHAN`. Tiap foto harus jadi satu file PSD siap cetak, memakai
  **template master PSD** yang benar (kode mis. `MSK-001`, `PFM-005`).
- Tanpa BMachine itu dikerjakan manual: cari template, gandakan, ganti
  redaksi, tempel foto per gambar. BMachine meng-otomasi semua itu.

---

## 2. Big picture: siapa konek ke siapa

```
                        ┌─────────────────────────────────────┐
                        │          BMachine.App.exe            │
                        │  (Avalonia UI, MVVM, .NET 8)        │
                        │  SQLite: %APPDATA%\BMachine\BMachine.db │
                        └──┬──────┬──────┬──────┬──────┬──────┘
        key/board ──────────┤      │      │      │      │ ──────────── API
            Trello ─────────┘      │      │      │      │         Trello
            (kanban, statistik)    │      │      │      │      Google
                                   │      │      │      │   (Sheets/Drive,
        COM: Photoshop.Application  │      │      │      │    service account
        ┌──────────────┐            │      │      │      │    credentials.json)
        │ Photoshop CC │◄─── JSX ───┘      │      │      │
        └──────┬───────┘  (Scripts/Action) │      │      │
               │  PSD hasil edit            │      │      │
        ┌──────┴─────────────────────────────┴──────┘      │
        │  Python 3.10+ (Scripts/Master/*.py)              │
        │  via batch_wrapper.py                             │
        └──────┬────────────────────────────┬───────────────┘
                │ baca                      │ tulis
   ┌────────────┴───────────┐   ┌───────────┴───────────────┐
   │ FOLDER MASUKAN (share) │   │ FOLDER HASIL (lokal +     │
   │ \\delapanmataair\      │   │  network backup)          │
   │  Editor 5\...\PILIHAN  │   │  D:\#GAWENA\<BULAN>\...   │
   │ (sering via .lnk)      │   │  OKE BASE: \\delapanmataair\
   └────────────────────────┘   │   Editor 2\#BACKUP...     │
                                 └───────────────────────────┘
   Template: D:\#DATA ABENG\MASTER\...\*.psd (di luar repo, setting DB)

   Kanal update:  NAS \\delapanmataair\Editor\#MASTER DESIGN\SOFTWARE\
                  #PROJECT ROBOT\BMachine  (manifest.json + payload + changelog.json)
   Bug report:    POST http://127.0.0.1:21478/bug  (ProjectBot, service lokal)
```

Poin penting:

- **Master PSD tidak ada di repo** — disimpan di folder user
  (`D:\#DATA ABENG\MASTER\...`), path-nya dikonfigurasi lewat database
  (`Configs.Master.*`).
- **JSX dieksekusi di dalam Photoshop** lewat COM (`Photoshop.Application`
  → `DoJavaScriptFile`), di-trigger dari tombol app.
- **Python dipanggil app sebagai subprocess** (stdout/stderr → Log Panel).
- **Share jaringan** = sumber foto; **OKE BASE** = shortcut hasil ke share
  backup; **D:\#GAWENA** = output lokal.

---

## 3. Struktur proyek (teknis)

```
mono/apps/bmachine/
├── src/
│   ├── BMachine.App/     # WinExe: Program.cs, App.axaml, MainWindow
│   ├── BMachine.UI/      # Views(33 .axaml) + ViewModels(32 .cs) + Services + Models
│   ├── BMachine.Core/    # DatabaseService(SQLite), Platform, PluginSystem, Security
│   └── BMachine.SDK/     # interface (IPlugin, IDatabase, IEventBus, ...)
├── shared/BMachine.Shared.BugReporter
├── tests/BMachine.UI.RegressionTests   # xUnit (termasuk tes AXAML string-level)
├── Scripts/
│   ├── Master/   *.py  (pipeline Python)
│   ├── Action/   *.jsx (skrip Photoshop)
│   ├── batch_wrapper.py, folder_locker_v2.py, psdbucin_v3.pyw, bdater_process.jsx
│   └── scripts.json  (alias/ikon/urutan/enabled tombol)
└── build.ps1           # publish single-file → mono\BMachine\BMachine.App.exe
```

Tech stack singkat: Avalonia 11.3.22, C# 12 / .NET 8, CommunityToolkit.Mvvm,
SQLite (`Microsoft.Data.Sqlite`), plugin system (load DLL dari folder
`plugins/`), ikon Tabler, tema dark/light. Detail design system ada di
`RANGKUMAN_PROJECT_BMACHINE.md` §5 (token radius/spacing/warna, aturan nav).

**Alur startup:** `Program.cs` (global crash handler → `crash_report.txt` +
lapor ke ProjectBot) → `SplashWindow` → `Bootstrapper.InitializeAsync()`
(Db → Theme → SettingsPreload → verifikasi script → layanan →
`PluginManager.LoadAllPluginsAsync`) → `MainWindow` → pulihkan posisi/ukuran
window → hook input global (mouse wheel, radial menu, pencatat shortcut).

---

## 4. Tampilan aplikasi

### 4.1 Layout utama

- **Header**: statistik (Editing / Revision / Late / Points), tombol nav,
  indikator update (ikon hijau bila ada versi baru), tombol Settings (gear),
  logout.
- **DashboardView** — tab nav radio: **HOME**, **BATCH**, **LOCKER**
  (masing-masing bisa disembunyikan lewat setting `Settings.Dash.*`).
- **Log Panel** (sidebar, `Ctrl+L`): tab **EXPLORER / LOG / MASTER / DOC**
  (+ PS tersembunyi). Tab LOG = konsol output semua subprocess; tab DOC =
  pengaturan nama sekolah/alamat/logo (untuk SEND-TEXT); tab MASTER =
  setting path master & Photoshop; tab EXPLORER = file explorer.
- **Panel floating**: DocFloatingWindow, Smart Orb (widget mini statistik),
  RadialMenuWindow (dipanggil shortcut global), TaskMonitor, window
  Spreadsheet, window Explorer, toolbox.

### 4.2 Tab HOME

- Statistik real-time dari Trello (jumlah kartu per list Editing/Revision/
  Late) + Points.
- Kartu bento + Smart Orb; activity feed.

### 4.3 Tab BATCH

Tampilan batch (drop zone, panel SOURCE/OUTPUT, footer tombol script,
context menu, Master Browser) dijabarkan terpisah di
**`BATCH_DASHBOARD.md`** — baca itu untuk detail UI. Ringkasannya:

```
drop folder SOURCE  →  app tebak folder OUTPUT  →  [tombol script di footer]
```

### 4.4 Tab LOCKER

FolderLocker: kunci/unlock folder dengan **AES-256-GCM** (format DMA2,
kompatibel Python `folder_locker_v2.py`) + verifikasi **TOTP** (Otp.NET).
Kredensial di OS credential store (Windows Credential Manager).

### 4.5 Modul lain

| Modul | Isi singkat |
|---|---|
| Trello Unified | Kanban 3 list, detail kartu, komentar, attachment, batch move, unlink, color coding |
| Spreadsheet | Editor grid untuk **satu Google Sheet** (service account); nomor baris = baris sheet asli; guard fingerprint baris + draft store |
| MantraData | Parse Excel/Word, cleaner, formula engine, quick transform, merge, yearbook layout, AI lokal |
| Toolbox | Tab `MantraNama`, `MantraGanda`, `PsdBucin` (duplicator PSD via `psdbucin_v3.pyw`) |
| Output Explorer / Explorer | Lihat hasil & file system |
| Leaderboard | Poin harian/bulanan |
| Radial Menu | Shortcut global, slot custom |

---

## 5. Integrasi Trello (alur + konek)

- Kredensial: `Trello.ApiKey` + `Trello.Token` disimpan di **OS credential
  store** (bukan DB), via tombol "Get Key / Get Token" di Settings.
- Board/list ID di DB: `Trello.EditingBoardId/ListId`,
  `Trello.RevisionBoardId/ListId`, `Trello.LateBoardId/ListId`,
  `Trello.QcBoardId`, ...
- `UnifiedTrelloViewModel` + `BaseTrelloListViewModel` (diturunkan jadi
  Editing/Revision/Late list VM) memuat kartu, komentar, attachment,
  checklist; aksi batch move/unlink/color coding menulis balik via REST API.
- Statistik HOME = agregat dari list-list yang sama.

Alur kerja editor: pekerjaan masuk sebagai kartu **Editing** → setelah
selesai dipindah **Revision** (bila revisi) → **Late** kalau lewat →
QC board.

---

## 6. File Master (PSD) — apa, di mana, aturan main

### 6.1 Apa itu file master

Template PSD desain (10RP/8R/A3, per jenis: pas foto, manasik, wisuda,
profesi, free sekolah, dll). Satu event memakai beberapa master; master
mana yang dipakai per folder kerja ditentukan **kode** di file `.txt`
(note) di dalam folder foto.

- Contoh note: `KODE= MSK-001.txt` berisi baris pertama `MSK-001`.
- Bentuk kode yang harus terbaca: `MSK-001`, `MSK 001`, `MSK_001`, `MSK001`
  (pemisah spasi/strip/underscore — aturan tunggal di `master_codes.py`).
- Nomor dibandingkan sebagai integer (`06` == `6`).

### 6.2 Lokasi & konfigurasi

- Master hidup di folder user: `D:\#DATA ABENG\MASTER\...`
  (mis. `DESAIN PASFOTO\PFM-005.psd`), **di luar repo**.
- Setting path di database (tab MASTER di log panel / Settings → Paths):

| DB key | Isi |
|---|---|
| `Configs.Master.PasFoto` | folder master pas foto |
| `Configs.Master.Manasik10RP` / `Manasik8R` | master manasik per ukuran |
| `Configs.Master.Wisuda10RP` / `Wisuda8R` | master wisuda per ukuran |
| `Configs.Master.Profesi` / `Sporty` / `Profesi8R` | master profesi |
| `Configs.Master.LocalOutput` | base folder OUTPUT (mis. `D:\#GAWENA`) |
| `Configs.Master.OkeBase` | share backup OKE BASE |
| `Configs.Master.PhotoshopPath` | exe Photoshop (untuk COM) |
| `Configs.Master.AdditionalPaths` / `PhotoshopPaths` | folder tambahan Master Browser |
| `Configs.Master.LastTemplatePath` | template terakhir yang di-browse manual |

### 6.3 Ukuran & registry

- Folder master dibagi per **ukuran**: subfolder `10RP`, `8R`, `A3`
  (`POSTER` = `A3`). Pencarian: subfolder ukuran cocok dulu → root →
  subfolder lain.
- `master_codes.py` membangun **registry** `prefix → folder master`
  otomatis dari nama PSD + nama folder `(XXX)`; cache di
  `master_index.json` (bump `_CACHE_VERSION` bila aturan berubah).
- Kode yang **tidak punya script khusus** (`FRS`, `HGN`, `KPP`, `BML`,
  `ATN`, `MWS`, ...) diurus `tambahan_flat.py`: hasilnya **SELALU 1 PSD per
  folder kerja**, dinamai **mengikuti nama file master** — bukan `1.psd`.
- `N PCS` di nama folder = jumlah CETAK, bukan jumlah desain.

### 6.4 `#MASTER` (template edit)

- Di alur copy-edit, template yang diedit user ditaruh di subfolder
  `#MASTER` di folder kerja (per grup/per folder gambar).
- `replace.jsx` **sengaja melewatkan** folder `#MASTER` (di sisi template
  maupun input) — hasil gandaan keluar di level folder yang sama, di luar
  `#MASTER`. Jangan "perbaiki" perilaku ini.
- Subfolder berawalan `#` lain (`#BG KATALOG`) = bukan desain, di-skip.

---

## 7. Pipeline Master — alur inti aplikasi (detail)

### 7.1 Dua fase, dua tombol

| Kerja | Fase 1: tombol **BUAT MASTER** (`buat_master.py`) | Fase 2: tombol **DUPLIKAT PSD** (`buat_master_duplikat.py`) |
|---|---|---|
| deteksi semua jenis folder | ✓ (sekali jalan) | — |
| salin **1 template edit per item** ke `#MASTER` | ✓ | — |
| catat daftar tujuan (1.psd, 2.psd, ...) ke **manifest** | ✓ | baca |
| buka template di Photoshop (opsional) | ✓ | — |
| **USER EDIT** redaksi/nama sekolah + save + tutup | (manual) | — |
| salin file `.txt` ke output | ✗ (ditunda) | ✓ |
| shortcut OKE BASE (share backup) | ✓ selalu | idempoten |
| shortcut output lokal (`<EVENT>.lnk`, DOC/MENTAHAN/PILIHAN.lnk di `D:\#GAWENA`) | ✓ selalu | ✓ |
| gandakan template → `1.psd … N.psd` per foto | ✗ | ✓ (SKIP_EXISTING) |

- Manifest di path stabil: `<OUTPUT>\_bm_copy_edit\manifest_<hash(PILIHAN)[:12]>.json`.
- Tombol **BUKA EDIT PSD** (`buat_master_buka_edit.py`) = buka lagi template
  yang sudah dibuat fase 1.
- Duplikasi manual (fase 2) diminta user: "agar tidak otomatis jadi kita
  tau kapan diproses". Jangan dikembalikan ke auto-fase-2.
- Jika 1 folder campur 4 jenis: orchestrator jalan berurutan per jenis
  (profesi → pasfoto → manasik → wisuda), tiap jenis subprocess sendiri.

### 7.2 Struktur output (cermin input)

```
INPUT (share):  \\...\2026-2027\...\<EVENT>\PILIHAN\
  1. PAS FOTO\KELAS 1 B\001.jpg ...
  2. MANASIK\NONREG\... + KODE= MSK-001.txt
  4. FOTO 10RP OB PROFESI GRADASI\KB\{ASTRONOT,TENTARA} ...

OUTPUT (D:\#GAWENA\...\<EVENT>\):
  1. PAS FOTO\KELAS 1 B\{#MASTER\PFM-005.psd, 1.psd, 2.psd, ...}
  2. MANASIK\NONREG\{#MASTER\MSK-001.psd, 1.psd, ...}
  4. ...\KB\{#MASTER\ASTRONOT.psd, #MASTER\TENTARA.psd, 1.psd ...}
  <EVENT>.lnk, DOC\MENTAHAN\PILIHAN.lnk      ← shortcut lokal
  OKE BASE share: shortcut hasil ke \\delapanmataair\Editor 2\#BACKUP ...
```

- Foto dikumpulkan **rekursif** (`os.walk`), struktur subfolder dipertahankan
  di output (folder kelas = satu set hasil sendiri).
- File yang sudah ada = **SKIP_EXISTING**, tidak ditimpa.
- `1(2).jpg` → `1.psd` (nomor dasar), `PIL` / `S` / `TM` dsb tetap ikut
  (mis. `1SINGLE.psd`).

### 7.3 Deteksi jenis (di `buat_master.py`)

Dua lapis: (a) keyword nama folder level-1 di dalam PILIHAN
(`MANASIK`, `WISUDA`, `PAS FOTO`/`1. PAS FOTO`, `PROFESI`, `SPORTY`,
`NONREG`, ...), (b) scan `.txt` rekursif max depth 4 — kata kunci DAN
prefix kode (`MSK`/`BML`/`BMP`/`KML`/`KMP` → manasik, `WSD` → wisuda,
`PFM`/`PFB` → pasfoto). Folder `10RP`/`8R` dianggap profesi **hanya jika
punya subfolder profesi khas** (astronot, tni, polisi, dokter, ...).
Folder tanpa keyword mana pun (mis. `SOUVENIR`, `KALENDER`) = dilewati,
perilaku benar.

---

## 8. Katalog script Python (`Scripts/Master/` + root)

| File | Peran |
|---|---|
| `buat_master.py` | **Orchestrator satu-satunya**. Deteksi semua jenis, panggil script per-jenis, urut. Default `--mode=copy-edit`. Tidak pernah menyalin file sendiri. |
| `manasik.py` | Master MSK (kode `MSK` + `BML/BMP/KML/KMP` legacy). Rekursif, cermin folder. |
| `wisuda.py` | Master WSD (kode `WSD`/`KRA`). Mirip manasik. |
| `pasfoto.py` | Master PFM/PFB. |
| `profesi_flat.py` | Profesi+Sporty: N label = N PSD, per-grup `#MASTER`, 8R vs 10RP (cek 10RP dulu). |
| `tambahan_flat.py` | Semua kode lain (FRS/HGN/KPP/...): selalu 1 PSD, nama = nama master. |
| `master_codes.py` | **Satu sumber aturan** baca kode + registry prefix + cache. Di-import semua skrip — jangan duplikasi logika ke skrip baru. |
| `buat_master_duplikat.py` | Fase 2 (tombol DUPLIKAT PSD) + master buatan manual user. Flag `--overwrite-manual` untuk restore dari template. |
| `buat_master_buka_edit.py` | Buka lagi template edit (fase 1). |
| `_photoshop_utils.py` | Helper: COM open PSD, deteksi lock, duplicate, manifest helper. |
| `_fastio.py` | I/O paralel: `batch_copy` (4 worker), `fast_copy` (robocopy /B /J + fallback), `cached_listdir`. |
| `_test_master_per_folder.py` | Fixture uji 2 fase (prefix `_` = tidak jadi tombol). |
| `../batch_wrapper.py` | Launcher app → script: `--target --pilihan --master --master2 --master3 --output --okebase`, per-baris stdout ke app. |
| `../folder_locker_v2.py` | GUI PySide6 DMA folder locker (`--setup` mode). |
| `../psdbucin_v3.pyw` | Duplicator PSD tkinter drag-drop (tab Toolbox). |

Catatan penting:

- Skrip Python **tidak membuka Photoshop** (kecuali fase copy-edit yang
  memang membuka template via COM/PowerShell fallback). Pengisian foto =
  `replace.jsx`.
- App menjalankan skrip **dari salinan di folder install-nya sendiri**
  (`BaseDirectory\Scripts\Master`). Repo saja tidak cukup — salin juga ke
  instance yang dipakai (lihat §13).
- `env BMACHINE_USER_NAME` dikirim ke skrip (untuk penamaan shortcut).

---

## 9. Katalog script JSX (`Scripts/Action/`) — apa, gimana, konek ke apa

JSX jalan di dalam Photoshop. App memanggil lewat COM
(`PhotoshopBridgeService`: `Dispatch("Photoshop.Application")` di thread STA
→ `DoJavaScriptFile(path)`), memakai `Configs.Master.PhotoshopPath`.
Banyak juga yang bisa di-double-click langsung dari Photoshop.

| File | Fungsi | Konek / data |
|---|---|---|
| `replace.jsx` | **Isi foto ke Smart Object** layer `XL` (foto utama) & `S` (foto kecil), match BY ANGKA nama file. 2 logika: Replace (nama→nomor) dan Replace Revisi (semua SO, mode Persis/Fleksibel). | Setting `%APPDATA%\replacer_settings_v2.json` (filter `auto/jpg/png/psd`, base input/master server). Jalur **Batch Auto** dari app: C# menulis `$.global.BMachineBatchContext = {SourceFolders[], OutputBasePath...}` ke wrapper .jsx sementara, lalu `$.evalFile(replace.jsx)`. Multi-folder sekaligus. Folder `#MASTER` di-eksclude di kedua sisi. |
| `save_master.jsx` | Simpan master + export format lain, dialog mode, dukung artboard (termasuk export artboard yang belum dicentang per folder kelas), custom folder, posisi window persisten. | `Folder.userData` (posisi window). |
| `SEND-TEXT.jsx` | Ganti teks **nama sekolah & alamat** di semua type layer dokumen aktif. Deteksi 2 lapis: isi layer == `nameSources/addressSources` (presisi), fallback nama layer (`ALAMAT`/`NAMA`/`SEKOLAH`, layer data lain ditolak). | Baca `doc_info.json` (`%APPDATA%\BMachine.v2\doc_info.json`) yang ditulis app dari tab DOC → Pengaturan (ikon gerigi). Ganti nama di Pengaturan = langsung berlaku, tanpa restart app. |
| `SEND-LOGO.jsx` | Pasang logo dari `doc_info.json` lewat helper `_place_on_layer.jsx` (protokol `bmachine_place_target.txt` yang sama dengan app). | Sama. |
| `OPEN PSD.jsx` | Buka banyak PSD dari folder dalam treeview (per-folder, natural sort), **filter revisi** per section & nomor per-folder. | Dialog posisi persisten. |
| `bdater_process.jsx` (root) | Mesin ID CARD / BDATER: struktur PSD `LAYER n / ISI n / <header>` + `FOTO n / XL|S`, fallback group `DATA`/`FOTO`. | Scan folder + data. |
| `TOOLBOX.jsx` | Dispatcher: scan folder `Scripts/Action`, tampilkan skrip ber-mark **`_tb_`** sebagai tombol, eksekusi via `$.evalFile`. | Tiap skrip `_tb_*` wajib persistensi posisi window (`Folder.userData/bmachine_<nama>_pos.json`). |
| `_tb_C-REDAKSI.jsx`, `_tb_FOOTNOTE.jsx`, `_tb_IMAGE_SIZE.jsx`, `_tb_NOMORSATSET.jsx`, `_tb_SELEKSI_ALAM.jsx` | Aksi toolbox: ganti redaksi, footnote, ukuran gambar, nomor sat-set, seleksi alam. | Toolbox.jsx. |
| `_kembalikan_seleksi.jsx`, `_place_on_layer.jsx` | Helper internal (seleksi, place layer) — tidak tampil di toolbox. | — |

Aturan umum JSX di sini:

- Filter ekstensi input milik `replace.jsx` berlaku juga untuk **Batch
  Replace (Auto)** dari app — app tidak mengirim filter, JSX membaca
  setting-nya sendiri.
- `#MASTER` = area template edit; di-skip permanen di scan/replace.
- Baris `@target`/`#target photoshop` di baris pertama = wajib.

---

## 10. Tombol-tombol di BATCH (dari `scripts.json`)

Tombol footer tab BATCH **tidak di-hardcode di XAML** — dibangun saat
startup dari `Scripts/Master/*.py` + metadata `scripts.json`:

```
scripts.json: { "<nama_file>": { "Name": "label tombol", "Code": "...",
                                 "IconKey": "IconGraduationCap", "Order": N,
                                 "enabled": true } }
```

- File berawalan `_` (util internal) tidak jadi tombol.
- `enabled: false` (ikon mata di Settings → Script Manager → MASTER SCRIPT)
  = tombol disembunyikan; perubahan langsung ter-apply (pesan
  `ScriptOrderChangedMessage` → `LoadScriptsAsync` ulang, **tanpa restart**).
- `buat_master_duplikat.py` punya tombol sendiri di panel OUTPUT ("BUAT
  MASTER" kecil / DUPLIKAT PSD), jadi default tidak dobel di footer.
- Skrip baru di folder Master baru muncul setelah **restart** app.

Urutan yang terdefinisi saat ini: PROFESI(0), C-REDAKSI(0), MANASIK(1),
PAS FOTO(2), WISUDA(3), FOOTNOTE(4), BUCIN(5), OPEN PSD(6), BUKA EDIT PSD(7),
BUAT MASTER(8), DUPLIKAT PSD(9) — label/ikon lihat `scripts.json`.

---

## 11. Eksekusi & log

- C# menjalankan Python via `WindowsPlatformService.RunPythonScriptAsync`
  (`Process.Start` + stream) — UI thread bebas, app tidak not-responding.
- Setiap baris output subprocess → `ProcessLogService` (buffer + flush
  100ms; mencegah UI frozen saat script mencetak ratusan baris) → tab LOG.
- `batch_wrapper.py` memfilter noise (`[DEBUG]`, `[SCAN]`, ...) sebelum
  dikirim ke UI.
- Stop paksa: `StopProcessMessage` membunuh tree proses (wrapper + anak).

---

## 12. Di mana data disimpan

| Data | Lokasi |
|---|---|
| Setting DB utama (path master, trello list, `Configs.Master.*`, `Settings.Dash.*`, `Spreadsheet.*`, `Google.*`) | SQLite `%APPDATA%\BMachine\BMachine.db` (tabel `KeyValueStore`, `Activities`) |
| Kredensial Trello (API key/token) | **OS credential store** (Windows Credential Manager) — bukan DB |
| Google (Sheets/Drive) | Service account `credentials.json` (path `Google.CredsPath`); spreadsheet/folder di-share ke email service account |
| Nama sekolah/alamat/logo untuk SEND-TEXT | `%APPDATA%\BMachine.v2\doc_info.json` |
| Setting replace.jsx | `%APPDATA%\replacer_settings_v2.json` |
| Crash report | `%AppData%\BMachine\crash_report.txt` (+ lapor ProjectBot) |
| Manifest copy-edit | `<OUTPUT>\_bm_copy_edit\manifest_*.json` |
| Cache registry master | `master_index.json` di folder master |
| Folder locker (password terenkripsi) | config file locker (format DMA2, AES-256-GCM, PBKDF2 200k) |

---

## 13. Koneksitas eksternal (checklist "harus ada apa")

Untuk aplikasi + pipeline jalan penuh di PC editor:

1. **Windows 10/11** + app install (folder kerja harian, mis.
   `D:\#DATA ABENG\BMachine v2\`).
2. **Python 3.10+** di PATH (script master).
3. **Adobe Photoshop CC 2020+** — path-nya di setting DB
   (`Configs.Master.PhotoshopPath`).
4. **Share jaringan** (mapping/mount):
   - Masukan: `\\delapanmataair\Editor 5\...` (folder event + PILIHAN,
     sering diakses lewat shortcut `.lnk` yang di-drop ke app).
   - OKE BASE backup: `\\delapanmataair\Editor 2\#BACKUP EDITING ...`.
   - Output lokal: `D:\#GAWENA`.
   - Master PSD: `D:\#DATA ABENG\MASTER\...`.
5. **Trello**: akun + API key/token (via tombol Get Key/Get Token) +
   Board/List ID di Settings.
6. **Google**: service account (Sheets/Drive) bila pakai tab spreadsheet
   & Drive.
7. **Pixelcut AI**: butuh VPN dari Indonesia.
8. **Kanal update**: folder NAS
   `\\delapanmataair\Editor\#MASTER DESIGN\SOFTWARE\#PROJECT ROBOT\BMachine`
   (`manifest.json` + `payload\` + `changelog.json`). Override: env
   `BMACHINE_UPDATE_DIR`. Fallback cek versi: GitHub Releases
   (`zhensmarks/BMachine.v2`).
9. **ProjectBot lokal** (`127.0.0.1:21478`, NSSM service "ProjectBot") —
   target bug-report & beberapa jembatan otomatis.

### Alur rilis (siapa kirim apa ke mana)

```
edit kode di repo mono
  → git push (GitHub, tempat arsip)
  → publish-update.ps1 -Version X.Y.Z -SkipAuth
      (build single-file → payload + manifest → robocopy ke NAS)
  → semua PC kantor cek update saat start (ikon hijau + dialog)
  → update per-file (JSX/Python/Assets tanpa restart; exe disalin saat
    app ditutup lalu dibuka ulang)
PENTING: PC harian juga punya install sendiri — file runtime (JSX,
Scripts/Master/*.py) harus DISALIN ke install itu; publish ke NAS tidak
menyentuhnya.
```

---

## 14. Contoh end-to-end (satu event sekolah)

```
1. MENTAHAN dari vendor tiba di share:
   \\delapanmataair\Editor 5\...\2026-2027\08 AGUSTUS 2026\
   KOTA A\SEKOLAH BUDI\{PILIHAN.lnk, MENTAHAN.lnk, ...}
   Struktur PILIHAN:
     1. PAS FOTO\KELAS 1 B\*.jpg + PFM-005.txt
     2. MANASIK\*.jpg + KODE= MSK-001.txt
     3. WISUDA\*.jpg
     4. FOTO 10RP OB PROFESI GRADASI\KB\{ASTRONOT,TENTARA}\*.jpg

2. Editor buka BMachine → tab BATCH → drag folder SEKOLAH BUDI (atau
   PILIHAN.lnk). Panel SOURCE = isi PILIHAN; OUTPUT ditebak
   = D:\#GAWENA\08 AGUSTUS 2026\KOTA A\SEKOLAH BUDI\PILIHAN
   (regex bulan; jika tidak ketemu = LocalOutput\nama folder).

3. Klik tombol BUAT MASTER:
   - buat_master.py deteksi 4 jenis sekaligus.
   - Fase 1: salin template (PFM-005.psd, MSK-001.psd, ASTRONOT.psd,
     TENTARA.psd, ...) ke folder #MASTER masing-masing, catat tujuan
     (1.psd..N.psd per folder gambar) ke manifest, buka template di
     Photoshop, bikin shortcut OKE BASE (share backup) + shortcut lokal
     di D:\#GAWENA.
   - Log di tab LOG; output tree (OUTPUT) langsung tumbuh via
     FileSystemWatcher.

4. Editor edit redaksi/nama sekolah di tiap template → save → tutup.

5. Klik DUPLIKAT PSD (fase 2):
   - buat_master_duplikat.py: salin .txt, shortcut lokal (idempoten),
     gandakan tiap template ke 1.psd, 2.psd, ... (SKIP_EXISTING).

6. Klik REPLACE:
   - replace.jsx (via COM): untuk tiap PSD hasil, cari foto input
     (folder MENTAHAN/INPUT per setting) yang nomornya cocok, isi
     Smart Object XL & S. Filter ekstensi sesuai setting (auto).
   - Jalur Batch Auto: semua pasangan folder source↔output dalam satu
     invocation Photoshop (multi-select di tree).

7. Rapihkan: SEND-TEXT (ganti nama/alamat sekolah di semua layer teks),
   FOOTNOTE / C-REDAKSI / NOMORSATSET via TOOLBOX, SAVE MASTER
   (simpan master + export format lain, artboard).

8. Selesai: output tersalin ke OKE BASE (share) lewat shortcut; hasil
   siap QC. Kartu Trello dipindah Editing → Revision/Late; data
   tercatat di Google Sheet; file bisa di-upload ke Drive.
```

---

## 15. Jebakan umum (jangan "diperbaiki" kalau memang sengaja)

1. **Kedalaman scan** — kumpulkan gambar selalu `os.walk` (rekursif);
   `os.listdir` datar = gejala "output cuma 1 file".
2. **Pemisah kode** — `PFM_005` / `PFM-005` / `PFM 005` harus sama
   semuanya; ubah regex di satu skrip, samakan ke semua saudara.
3. **Ranking kandidat** — kode eksplisit (prefix) menang atas angka
   telanjang; jangan percaya urutan file system.
4. **`#MASTER`** — area template, di-skip permanen oleh replace.jsx;
   hasil gandaan di luar `#MASTER`.
5. **Duplikasi manual (fase 2)** — diminta user agar proses terlihat;
   jangan diotomasi ulang.
6. **OKE BASE & shortcut lokal selalu jalan di fase 1** — jangan
   dipindah ke fase 2.
7. **Tambahan = 1 file per folder** — prefix baru otomatis ikut
   `tambahan_flat.py`; jangan tulis cabang per-prefix.
8. **Ukuran master** — cek 10RP dulu baru 8R (nama sama, folder beda).
9. **Skrip dibaca dari install, bukan repo** — salin ke instance harian
   + publish ke NAS kalau mau semua PC dapat.
10. **`manasik.py` dulu memanggil `main()` 2x** — sudah dipangkas; jika
    log fase 1 tampak dua kali, itu bug balik (regres) yang harus
    dihapus, bukan dikira normal.
11. **Spreadsheet** — nomor baris = nomor baris sheet asli (range
    `A3:Z` → baris grid i = sheet row 3+i); guard fingerprint baris
    sengaja memblokir save bila sheet berubah — jangan dilepas.
12. **Versi di csproj bisa tertinggal** — sumber kebenaran versi =
    `manifest.json` / FileVersion exe, bukan `<Version>` csproj.

---

## 16. Peta file (untuk lanjut membaca kode)

| Topik | File |
|---|---|
| Layout tab BATCH | `src/BMachine.UI/Views/DashboardView.axaml` (+ `DashboardView.axaml.cs`) |
| Otak BATCH | `src/BMachine.UI/ViewModels/BatchViewModel.cs` |
| Pasangan folder + watcher | `src/BMachine.UI/ViewModels/BatchFolderRoot.cs` |
| Node tree | `src/BMachine.UI/ViewModels/BatchNodeItem.cs` |
| Tab & visibility | `src/BMachine.UI/ViewModels/DashboardViewModel.cs` |
| Trello | `src/BMachine.UI/ViewModels/UnifiedTrelloViewModel.cs`, `BaseTrelloListViewModel.cs`, `Services/Trello*` |
| Spreadsheet | `src/BMachine.UI/ViewModels/SpreadsheetViewModel.cs` + `SpreadsheetRowAnchorGuard.cs` dsb. |
| COM → Photoshop | `src/BMachine.UI/Services/MantraData/PhotoshopBridgeService.cs` |
| Update LAN | `src/BMachine.UI/Services/LocalUpdateService.cs` |
| Update GitHub | `src/BMachine.UI/Services/UpdateService.cs` |
| DB | `src/BMachine.Core/Database/DatabaseService.cs` |
| Keamanan (locker/TOTP) | `src/BMachine.Core/Security/*` |
| Pipeline Python | `Scripts/Master/*` (mulai dari `buat_master.py` + `master_codes.py`) |
| JSX | `Scripts/Action/*` (mulai dari `replace.jsx` + `TOOLBOX.jsx`) |
| Metadata tombol | `Scripts/scripts.json` |
| Detail UI batch | `apps/bmachine/BATCH_DASHBOARD.md` |
| Design system | `apps/bmachine/RANGKUMAN_PROJECT_BMACHINE.md` §5 |
