# COMPONENTS.md — Cara kerja komponen UI BMachine (Rust/Slint)

> Dokumen ini menjawab satu pertanyaan: **komponen ini bekerja bagaimana, state apa
> yang sudah ada, dan apa yang belum.** Bukan katalog tampilan — kontrak perilaku.
> Sumber kebenaran visual tetap `ui/design.slint` + `DESIGN_SYSTEM.md`; kalau ada
> beda antara dokumen ini dan kode, **kode yang menang** (perbarui dokumen ini).
>
> Metode penyusunan mengikuti anatomi komponen: **anatomi (bagian-bagian) → state
> (yang ada / yang hilang) → kontrak (input, callback, efek samping) → celah**.
> Nomor baris mengacu ke `design.slint` versi 0.3.15 dan akan bergeser; cari
> berdasarkan nama komponen, bukan nomor.

---

## Status koreksi fondasi 0.3.25

Bagian inventaris di bawah masih memuat celah historis; status implementasi terkini:
- Btn/IconBtn mempunyai fokus keyboard dan nama aksesibilitas; IconBtn mendukung accent.
- TextField disabled mematikan TextInput dan tetap menampilkan placeholder ketika kosong/fokus.
- ComboBox/AutoCompleteBox mempunyai FocusScope; Enter membuka pilihan. ComboBox inline menerima panah atas/bawah dan Escape. Hasil popup ditolak jika kontrol disabled.
- PopupListWindow mempunyai navigasi panah atas/bawah, Enter, Escape dan hit target di atas label.
- QA --components-test memakai komponen produksi tanpa akun/DB. Galeri 520x400, klik dropdown dan perubahan Opsi kedua/Pilihan: 1 sudah diamati di VM.
- Drag window, pembaca layar dan autocomplete API tetap perlu uji end-to-end; deklarasi role/fokus tidak menggantikan pengujian tersebut.

## 0. Aturan main komponen (WAJIB, sudah terbukti di lapangan)

Aturan ini bukan selera — semuanya berasal dari bug yang pernah terjadi dan
tercatat di `DESIGN_SYSTEM.md` / skill port:

1. **`TouchArea` paling AKHIR di dalam komponen.** Rectangle seukuran penuh yang
   dideklarasikan SETELAH TouchArea akan menelan press/hover → klik tidak pernah
   sampai, kursor tetap panah. Berlaku untuk `Btn`, `IconBtn`, `Toggle`, `NavTab`.
2. **Ikon + teks dalam satu baris wajib dibungkus `VerticalLayout { alignment: center }`.**
   `SvgIcon` punya height eksplisit, jadi di `HorizontalLayout` ia menempel ke atas
   baris (~8px di atas teks).
3. **State yang mengubah tinggi WAJIB mengikat `preferred-height` juga.** Layout
   Slint mengukur baris induk dari `preferred-height`, bukan `height`; tanpa itu
   daftar yang terbuka meluber dan elemen di bawahnya menelan klik (`ComboBox`).
4. **Binding satu arah putus saat user mengetik.** Untuk nilai yang bisa diubah
   dari dua sisi pakai `<=>` (`FlyoutItem.toggle-checked`), atau buat ulang
   elemennya dengan `if`.
5. **Jangan pakai `clip` di layout/Flickable** — hanya `Rectangle`/`Path`.
6. **Teks tidak boleh keluar wadahnya**: `overflow: elide` + lebar eksplisit
   (`Btn` label, placeholder `TextField`, label `StatWidget`).
7. **Lebar tombol memakai token**, bukan angka acak: `btn-w-sm` 76 / `btn-w-md` 110 /
   `btn-w-lg` 160; ikon tunggal selalu 36px (`IconBtn`).
8. **Tema Sakuga tidak boleh menambah elemen beranimasi per instance** — pernah
   membuat generated code 48MB → 74MB dan rustc OOM di VM. Efek global lewat
   SATU overlay (`SakugaBurst`).

---

## 1. Primitif input & kontrol

### 1.1 `Btn` — tombol teks (5 varian)
- **Anatomi:** root transparan → (opsional) shadow Sakuga → `face` Rectangle (bg,
  border, radius) → `HorizontalLayout` berisi ikon opsional + `Text` → `TouchArea`.
- **Properti:** `label`, `icon`, `variant` (`primary|secondary|ghost|danger|accent`),
  `enabled`, `small`, `scale`, `height-override`.
- **Callback:** `clicked()`.
- **State yang ADA:** hover, pressed, enabled (opacity 0.4), varian Sakuga (squash
  + shadow + label miring).
- **State yang BELUM ADA:** fokus keyboard + ring fokus, loading/busy, state hasil
  (label berubah → spinner → centang), konfirmasi press-and-hold untuk aksi destruktif,
  ikon kanan, ukuran selain 3 token.
- **Kontrak:** tinggi 36 × `scale`; label di-elide, tidak pernah keluar tombol;
  klik pada varian primary/accent memicu `Design.request-sakuga-burst`.
- **Catatan:** `enabled: false` hanya `opacity` — klik tetap ditolak karena
  `TouchArea.enabled` ikut di-set (lihat 1.2 untuk pembanding).

### 1.2 `IconBtn` — tombol ikon persegi
- **Anatomi:** shadow Sakuga opsional → Rectangle face → glyph teks ATAU `SvgIcon`
  → `TouchArea` (paling akhir).
- **Properti:** `glyph`, `icon`, `variant` (`secondary|ghost|danger`), `scale`,
  `size` (default 32px), `enabled`, `tip`.
- **Callback:** `clicked()`, `show-tip(string)`, `hide-tip()`.
- **State:** hover, pressed, enabled, tooltip (host yang mengatur posisi anchor).
- **Celah:** ring fokus, badge count, long-press, state aktif/selected (toggle-style
  tombol toolbar), ukuran selain 32.
- **Kontrak:** bila `icon` diisi, `glyph` diabaikan; glyph hanya boleh karakter yang
  ADA di Inter (selain itu tofu → pakai ikon vektor).

### 1.3 `TextField`
- **Anatomi:** Rectangle (bg-input, border) → `TextInput` (x 10px, lebar −20px) →
  `Text` placeholder → `clip: true`.
- **Properti:** `placeholder`, `text` (in-out, `<=>` ke TextInput), `input-type`.
- **Callback:** `accepted(string)`, `edited(string)`; `focus-field()`.
- **State:** normal, fokus (border `border-focus`, 150ms), password, Sakuga.
- **Celah:** disabled (properti tidak ada), error + helper text, nilai awal vs
  kosong, tombol clear, ikon prefix/suffix, counter panjang maksimum, validasi
  inline, paste normalisasi (`\r` sisa paste pernah merusak path Settings).
- **Kontrak:** tinggi 36px; placeholder wajib berlebar + elide.

### 1.4 `ComboBox`
- **Anatomi:** `VerticalLayout` → field 36px (Text + chevron) → daftar inline
  (opsional).
- **Dua mode:** *inline* (default) daftar tumbuh di dalam baris — `height` DAN
  `preferred-height` diikat; *popup* (`popup: true`) daftar dibuka di
  `PopupListWindow` (window OS terpisah), hasil kembali lewat
  `popup-result-id/index/seq` sehingga `open` tidak pernah nyangkut.
- **Callback:** `selected(int)`, `request-popup(x, y, w, h, id, index)`.
- **Celah:** filter ketik, navigasi keyboard (↑↓/Enter/Esc), disabled, daftar
  panjang ber-scroll, item dengan ikon/deskripsi, empty state.
- **Kontrak:** item terpilih = bold + warna aksen; klik field lagi = tutup.

### 1.5 `AutoCompleteBox`
- **Anatomi:** Rectangle field → TouchArea → Text (nama atau placeholder) → chevron.
- **Kontrak khusus:** daftar dipegang Rust; **filter diketik di kotak filter
  PopupListWindow**, bukan di field — popup adalah window OS terpisah yang merebut
  fokus, jadi ketikan di field akan hilang.
- **Callback:** `selected(int)`, `request-popup(x, y, w, h, id)`.
- **Celah:** indikator loading/disabled yang jelas di dalam popup, empty state,
  keyboard penuh di field (buka dengan ↓/Enter).

### 1.6 `Toggle`
- **Anatomi:** root track (bg + border) → thumb per gaya → `TouchArea` paling akhir.
- **4 gaya:** `classic` (44×24, thumb 18), `pill` (52×24, knob berisi ON/OFF),
  `outline` (transparan + border 2px), `sakuga` (track pil + knob putih spring).
- **Callback:** `toggled(bool)`, `right-clicked()`.
- **Celah:** disabled (tanpa properti), indeterminate, keyboard (Space), label inline,
  ukuran kecil.
- **Kontrak:** klik kanan WAJIB diteruskan — TouchArea menelan semua press.

### 1.7 `Chip`
- **Anatomi:** Rectangle 18px + Text 10px/600 berwarna `accent`.
- **Celah:** tombol hapus (×), pressed, count, varian terpilih, wadah wrapping
  (filter yang membungkus), chip yang bisa diklik.

---

## 2. Struktur & navigasi

### 2.1 `Card`
- Permukaan `card-bg` + border 1px `separator` (2px `sk-ink` di Sakuga), radius 10,
  `clip: true`. Isi diberi padding oleh pemakai.
- **Celah:** anatomi header/body/footer, kartu interaktif (hover/elevasi), state
  terpilih, kartu bisa dilipat.

### 2.2 `HSeparator`
- Rectangle 1px `separator`. Celah: varian vertikal, separator berlabel.

### 2.3 `CtxMenu` + `CtxItem` — menu konteks bersama
- **CtxMenu:** shell kartu, tinggi **mengikuti isi** (`height: layout.preferred-height`),
  `@children` di dalam `VerticalLayout` padding 6px.
- **CtxItem:** baris 32px (**0px saat `visible: false`** — `visible:false` saja tetap
  memakan ruang layout), ikon 14px, shortcut rata kanan (font 10), chevron submenu,
  varian `danger`/`bold`, `disabled` (opacity 0.4 + klik diblokir).
- **Callback:** `clicked()`, `hover-changed(bool)` (dipakai host untuk submenu hover).
- **Celah:** bayangan/elevasi, max-height + scroll, auto-flip di tepi layar, navigasi
  keyboard (↑↓ Enter Esc), item checkbox/radio, submenu yang dibuka host.

### 2.4 `FlyoutItem`
- Baris 36px: ikon (dibungkus VerticalLayout center) + label (stretch) + `hint`
  opsional + `Toggle` opsional.
- **Kontrak:** `toggle-checked` memakai `<=>` (satu arah pernah membuat toggle
  tampil ON padahal panel tertutup); klik kanan diteruskan ke host.
- **Celah:** disabled, danger, header section, submenu.

### 2.5 `NavTab`
- **Anatomi:** root pill → efek Sakuga (puff) → `HorizontalLayout` → ikon
  (**hanya `layers` dan `home` yang dirender**) → `label-box` yang lebarnya
  dianimasikan (menciut jadi ikon saat tidak terpilih) → TouchArea terakhir.
- **State:** selected, hover, efek pilih Sakuga (`select-t` spring + `select-fade`).
- **Celah:** **ikon selain `layers`/`home` tampil kosong** (harus diganti `SvgIcon`
  berbasis nama), badge count, ring fokus, varian vertikal/rail.

### 2.6 `Tooltip`
- **Kontrak:** SATU instance per view. `show-tip(teks, anchor-x, anchor-y, place,
  tinggi-target)`; delay 500ms di dalam komponen; posisi di-clamp ke tepi view
  (`host-width/height` wajib diisi host); `place`: `right|below|above`; **tanpa
  TouchArea** sehingga klik menembus.
- **Celah:** panah penunjuk, ikut scroll, pemicu keyboard (fokus), tooltip multi-baris kaya.

---

## 3. Ikon & umpan balik

### 3.1 `SvgIcon`
- 24×24 viewbox; `icon-index` = ternary nama → indeks (harus SAMA dengan urutan
  `icons::ALL_ICON_NAMES` di Rust); path diambil dari `Design.icon-paths` (diisi
  Rust per paket ikon); `*-filled` selalu dirender fill.
- **Celah:** indeks -1 = tidak menggambar apa pun (tidak ada fallback), label
  aksesibilitas, transisi saat ganti ikon.

### 3.2 `SakugaBurst`
- Overlay non-interaktif seukuran window; `burst-t` (spring) dan `burst-fade`
  (ease-out) **dipisah** karena spring ber-overshoot; auto-off 950ms; 12 serpih +
  6 puff + teks onomatopoeia dua lapis.
- **Kontrak:** dipicu Rust lewat `Design.request-sakuga-burst`, digambar di SATU
  overlay — jangan bikin efek per tombol (OOM).

### 3.3 `SakugaToast`
- Pil + badge ✓ + teks elide + tombol ×; masuk spring dari bawah; hormati
  `reduce-motion`.
- **Celah:** auto-dismiss, tumpukan (stack), aksi Undo, pause saat hover.

### 3.4 `WindowControls`
- 3 gaya (`icons`, `dots`, `sakuga`); callback `minimize/maximize/close`; lebar
  dihitung dari jumlah tombol. Dipakai titlebar window utama + window sekunder.

### 3.5 `StatWidget`
- **Anatomi:** lapisan luar (warna aksen / garis atas) → lapisan dalam (permukaan)
  → pola latar (`doodle|dots|impulse|seigaiha|none`) → isi (dot + label + panah,
  nilai besar + suffix) ATAU template `gauge` (arc dari Rust + angka tengah).
- **Kontrak:** ukuran font nilai proporsional lebar DAN dibatasi tinggi kartu;
  panah punya `TouchArea` sendiri sehingga klik panah ≠ klik badan.
- **Celah:** angka beranimasi (rolling), delta + sparkline, skeleton, error state,
  satuan dinamis.

---

## 4. Komponen lokal per halaman (bukan di `design.slint`)

| File | Komponen | Peran |
|---|---|---|
| `windows.slint` | `RadialMenuWindow`, `ToolboxWindow`, `ReportBugDialog`, `SpreadsheetWindow`, `TrelloTab`, `CardListWindow`, `CommentWindow`, `DynamicBarWindow`, `BatchWindow`, `DocWindow`, `DocSettingsWindow`, `ExitConfirmWindow`, `ExplorerSettingsWindow` | shell window sekunder + halaman |
| `main.slint` | `AppWindow`, `TaskManagerWindow`, `FlyoutWindow`, `PopupListWindow`, `ThemePopupWindow`, `FlyoutMenu`, `TaskCard` | window utama + popup/menu |
| `settings.slint` | `SettingsView`, `GroupRow`, `SettingRow`, `FieldLabel`, `OptionChip`, `ShortcutRow`, `BoardPickerRow`, `RadialWheelPreview`, `SwatchDot`, `ColorModeCard`, `FontCard`, `ThemeRow`, `PetRow`, `WidgetColorRow`, `SidebarCategoryLabel`, `SidebarSeparator` | halaman Settings (7 seksi) |
| `explorer.slint` | `ExplorerView`, `ExpRow`, `ExpCard`, `CmdDropBtn`, `TaskCard` | file explorer (tier baris: narrow/tight/micro) |
| `batch.slint` | `BatchView`, `BatchScriptChip`, `BatchTreeRow`, `BatchCtxMenu` | dashboard BATCH |
| `modul.slint` | `ToolboxView`, `SheetsView`, `LeaderboardView`, `ModuleCard`, `PairRow`, `MiniProgress`, `SectionLabel`, `OptionChip`, `LeaderRow` | toolbox, sheets, leaderboard |
| `trello-detail.slint` | `TrelloDetailPanel`, `CommentRow`, `MarkdownView`, `MdSeg`, `MdToolbar` | detail card Trello + render markdown yang bisa diblok |
| `doc.slint` | `DocView`, `DocTabChip`, `DocRowBtn`, `DocToolBtn`, `DocTextField`, `DocLogoSlot` | tab dokumen Photoshop |
| `logpanel.slint` | `LogPanelView`, `PanelTab`, `ExplorerRow`, `MasterTreeRow` | panel log + tree master |
| `radial.slint` | `RadialMenuView`, `RadialMenuButton`, `OuterWedge` | radial menu (window terpisah) |
| `notch.slint` | `NotchIsland`, `NotchWaveBars`, `NotchEyes`, `MascotEye`, `MascotEyes` | Dynamic Island |
| `spreadsheet.slint` | `SpreadsheetComponent`, `GridCell` | grid spreadsheet |
| `dialog.slint` | `UpdateDialog`, `ExitConfirmDialog`, `ExitConfirmCard`, `LockerPasswordDialog` | dialog modal |
| `master_extra.slint` | `MasterExtraRow`, `MiniBtn`, `RowBtn`, `IconPickBtn`, `ColorDotBtn` | baris setting master |
| `explorer-settings.slint` | `ExplorerSettingsView`, `ExpSettingRow`, `OptionChip`, `FieldLabel` | settings Explorer |

**Catatan duplikasi:** `OptionChip` dan `FieldLabel` ada di TIGA file
(`settings.slint`, `explorer-settings.slint`, `modul.slint`) dengan implementasi
terpisah — kandidat konsolidasi ke `design.slint`.

---

## 5. Celah lintas komponen (prioritas)

| # | Celah | Dampak | Status (7 Des 2026) |
|---|---|---|---|
| 1 | **`disabled` tidak seragam** | Aksi tidak tersedia tetap bisa diklik / tampak aktif | **Sebagian beres (0.3.16):** `TextField`, `ComboBox`, `Toggle`, `Chip`, `NavTab` kini punya `enabled` (opacity 0.45 + interaksi diblokir). Sisa: `CtxItem` sudah punya `disabled`, `AutoCompleteBox` sudah; yang belum: `Card`, item menu lokal |
| 2 | **Navigasi keyboard hampir nol** | pengguna keyboard tidak bisa memakai app | **Sebagian beres (0.3.16):** `Btn`, `IconBtn`, `Toggle`, `NavTab` fokusable + Enter/Space. Belum: `CtxItem`, `ComboBox`, `AutoCompleteBox`, nav item Explorer, flyout |
| 3 | **Tidak ada ring fokus** | tidak terlihat kontrol mana yang aktif | **Beres (0.3.16)** di 4 primitif itu: ring 2px `Design.accent`, hanya untuk fokus keyboard (`focus-on-click: false`) |
| 4 | Tidak ada keluarga umpan balik: `Skeleton`, `EmptyState`, `Alert`, `ToastStack`, `Badge`/status dot | layar kosong/loading tampak rusak | belum |
| 5 | `NavTab` hanya merender 2 nama ikon | ikon nav lain kosong | belum |
| 6 | `ComboBox`/`AutoCompleteBox` tanpa keyboard & empty state | dropdown besar tidak bisa dipakai tanpa mouse | belum |
| 7 | `SvgIcon` tanpa fallback untuk nama tak dikenal | ikon hilang tanpa gejala | belum |


---

## 6. Cara memakai dokumen ini

- Menambah komponen baru → tambah bagiannya di sini **dan** di `DESIGN_SYSTEM.md`.
- Mengubah state/kontrak komponen yang sudah ada → perbarui tabel state-nya.
- Menemukan bug perilaku → catat di bagian komponen + `PERUBAHAN.md`, jangan hanya
  di commit message.
