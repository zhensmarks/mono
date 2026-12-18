# BMachine — Design System (Port Rust/Slint)

> **Catatan restorasi (26 Nov 2026).** File ini sempat tertimpa Build B
> (Explorer) sehingga hanya berisi §20 (237 baris); isi asli §§1–19
> (1378 baris) hilang dari disk tanpa backup. §§1–19 di bawah ini
> **direkonstruksi** dari kode (`ui/*.slint`, `src/main.rs`), ringkasan
> sesi, `ANALISIS_BMACHINE.md`, `EXPLORER_SPEC.md`, dan dua dokumen
> abeng (`BATCH_DASHBOARD.md`, `BMACHINE_ALUR_APLIKASI.md`). Bagian
> yang sumbernya tidak verbatim ditandai **[rekonstruksi]** — jangan
> anggap kata-katanya sama persis dengan aslinya; aturannya sendiri
> diverifikasi dari kode (kode mengalahkan ingatan). §20 di bawah
> utuh dari Build B. 4 edit Build B (§14, §14.1, §18.2) sudah
> diterapkan ulang di tempatnya.
>
> Prinsip: SATU sumber kebenaran visual = `ui/design.slint`
> (token + komponen bersama). Jangan hardcode warna/radius/font
> di view — pakai token. Aturan abeng yang MENGIKAT ditandai.



## 1. Tipografi

Satu-satunya font UI adalah **Inter** (Regular / Medium / SemiBold /
Bold / ExtraBold — dibundel di aplikasi C# DAN di port sejak PR #12,
30 Nov 2026: file di `assets/fonts/`, di-import di `ui/design.slint`,
ditanam ke binary saat compile — lihat §14). **JetBrains Mono**
untuk angka/mono (nomor baris, kode, path). Black (900) dilarang di
UI — hanya untuk logo. Token ukuran di `Design` (`ui/design.slint`):

| Token | Ukuran | Peran |
|---|---|---|
| `font-caption` | 11px | caption, teks kecil, footer |
| `font-button` | 12px | teks tombol, menu, item daftar |
| `font-body` | 13px | isi / body |
| `font-h3` | 14px | judul kecil (h3) |
| `font-h2` | 18px | judul sedang (h2) |
| `font-h1` | 24px | judul besar (h1) |

Kelas teks (dari C#, dipertahankan di port):

- **h1** — 24px, Bold, tracking 0.3.
- **h2** — 18px, SemiBold.
- **h3** — 14px, SemiBold.
- **body** — 13px, Normal, warna sekunder.
- **caption** — 11px, Medium, `#71717A`.
- **eyebrow** — 10.5px, SemiBold, mono, tracking 1.2, `#52525B`.
- **mono** — 12px, JetBrains Mono.
- **navLabel** — 12px, ExtraBold, tracking 1 — hanya untuk label
  tab navigasi. ExtraBold dipakai di navLabel dan label StatWidget.
- Label StatWidget — 13px, weight 800 (ExtraBold, sama seperti navLabel),
  letter-spacing 1px, warna sekunder (lihat §8).

### 1.1 Sistem tipografi — SATU sistem di semua layar [MENGIKAT — abeng, 26 Nov 16:13]

Di aplikasi C# font-nya "ngacak, tidak simetris" — tombol di layar
ini tampilannya beda dengan tombol di layar itu; kadang informasi
PENTING justru pakai font aneh dengan ukuran kecil. Aturan port
ini MENGIKAT dan tidak boleh dilanggar:

1. **Satu peran = satu gaya.** Setiap peran teks (tombol, isi,
   judul, info penting, caption) punya SATU gaya tetap yang cocok
   dengan fungsinya — dipakai sama di semua layar.
2. **Tombol yang sama = tipografi yang sama.** Tombol yang sama
   di layar mana pun harus punya font / ukuran / weight yang sama.
3. **Informasi penting HARUS menonjol.** Ukuran memadai, weight
   jelas — tidak boleh kecil atau pakai font aneh.
4. Inkonsistensi C# JANGAN dibawa ke port. Kalau menemukan layar
   yang tipografinya menyimpang, perbaiki ke sistem ini — jangan
   meniru penyimpangannya.

### 1.2 Aturan pemilih font (Settings) [MENGIKAT — abeng, 26 Nov 16:11]

Font itu tricky: ada yang tebal, ada yang tidak, ada yang extra
tebal — kalau bebas, tampilannya jadi aneh. Karena itu:

1. Pemilih font HANYA menawarkan font dengan **keluarga weight
   LENGKAP** (Regular / Medium / SemiBold / Bold / ExtraBold),
   seperti Inter dan JetBrains Mono.
2. Mengganti font hanya mengganti **FAMILY** — weight desain
   (400 / 600 / 700 / 800) tetap dipetakan ke weight yang sama
   di font pilihan, tidak pernah diubah bebas.
3. Tampilkan preview tiap font dengan weight-nya (regular +
   bold + extrabold) di Settings.
4. Jangan pernah biarkan renderer mensintesis weight yang hilang.

[rekonstruksi — §1.1/§1.2 diringkas dari arahan abeng 26 Nov 16:11
dan 16:13; angka kelas teks dari `DESIGN_SYSTEM.md` C# dan token
`ui/design.slint`.]

### 1.3 Aturan capslock teks [MENGIKAT — abeng, 29 Nov 13:54]

Sebagian teks app CAPSLOCK semua, sebagian tidak. Aturannya:

- **CAPSLOCK = chrome UI**: tombol navigasi (HOME, FORJA, …), SEMUA
  tombol (aksi utama, sekunder, dialog, utilitas — BUAT MASTER,
  REPLACE, BATALKAN, LANJUTKAN, KELOLA, ‹ DAFTAR, ☰ TUGAS, ⧉ LEPAS,
  SIMPAN, …), chip script (AUTO, PROFESI, MANASIK, …), label
  panel/kartu (SOURCE, OUTPUT), kategori status (EDITING, REVISION,
  LATE, POINTS), judul section (GENERAL, PATHS, DYNAMIC ISLAND, …),
  header kolom tabel (BULAN, MARKETING, SEKOLAH, …), item menu aksi
  (NEW SUBFOLDER…, REPLACE (AUTO), COPY PATH, DELETE, …).
- **BUKAN capslock = konten/data + kalimat**: nama sekolah / file /
  folder (apa adanya), kalimat/pesan ("Master: belum dibuat",
  "Output akan muncul di sini."), deskripsi/teks bantuan, isi
  dropdown/input/placeholder, label field form ("Nama Sekolah",
  "Sekolah:", "Hitung:"), template komentar ("Siap, diperbaiki.").
- **Nama proper dipertahankan**: nama tema ("BMachine Dark",
  "Sakuga"), brand icon pack ("Lucide", "Tabler"), nama tool
  ("MantraNama"), nama slot radial, nama file — casing aslinya.
- Status "(pending)" tetap huruf kecil (penanda status, bukan judul).

Audit 29 Nov 2026 (commit batch9): ~240 string UI disamakan dengan
aturan ini di semua layar (bukan hanya tree Forja).

## 2. Warna

Tema gelap = tema utama (sama seperti `DarkTheme.axaml` C#).
Semua token ada di `Design` (`ui/design.slint`) — baca kode untuk
nilai pastinya. Tema terang ada di C# tapi **belum diimplementasi
di port** (TODO, lihat §14).

### 2.1 Dasar (gelap)

| Token | Nilai | Peran |
|---|---|---|
| `app-bg` | `#121212` | latar aplikasi |
| `card-bg` | `#1A1C20` | latar kartu |
| `surface-elevated` | `#202226` | permukaan terangkat (dialog, panel) |
| `separator` | `#26282C` | garis pemisah / border kartu |
| `text-primary` | `#FFFFFF` | teks utama |
| `text-secondary` | `#999999` | teks sekunder |
| `text-muted` | `#71717A` | teks redup / caption |
| `accent` | `#3b82f6` | aksen / biru utama |
| `accent-subtle` | `#1F2B40` | latar aksen samar (tab aktif, chip terpilih) |
| `bg-hover` | `#22272B` | latar saat hover |
| `bg-input` | `#0C0C0E` | latar input |
| `border-default` | `#232326` | border default |
| `border-hover` | `#3F3F46` | border saat hover |
| `border-focus` | `#4B4B52` | border saat fokus |
| `ghost-hover` | `#28282D` | latar ghost saat hover |
| `ghost-pressed` | `#313136` | latar ghost saat ditekan |
| `toggle-off-bg` | `#2A2A2A` | latar toggle mati |

### 2.2 Status

| Token | Nilai |
|---|---|
| `status-danger` | `#ef4444` |
| `status-success` | `#4ade80` |
| `status-warning` | `#f59e0b` |

### 2.3 Kategori kartu Trello

| Token | Nilai | Kategori |
|---|---|---|
| `cat-editing` | `#3b82f6` | EDITING |
| `cat-revision` | `#f97316` | REVISION |
| `cat-late` | `#ef4444` | LATE |
| `cat-points` | `#2dd4bf` | POINTS |

### 2.4 Tombol

| Token | Nilai |
|---|---|
| `btn-primary-bg` / `-hover` / `-pressed` | `#EDEDED` / `#FFFFFF` / `#D4D4D4` |
| `btn-primary-fg` | `#111111` |
| `btn-secondary-bg` / `-hover` / `-pressed` | `#1C1C1F` / `#27272B` / `#222226` |
| `btn-secondary-fg` | `#E4E4E7` |
| `btn-secondary-border` | `#3F3F46` |
| `btn-danger-bg` / `-hover` | `#1C0F0F` / `#2A1010` |
| `btn-danger-fg` | `#A05252` |
| `btn-danger-border` | `#5A2020` |

### 2.5 Warna modul (C#)

ModuleBlue bg `#1B2B45` fg `#7FB4FF`; ModuleTeal bg `#13302F`
fg `#5EEAD4`; ModuleViolet bg `#221F38` fg `#C3AEFF`. Dipakai
untuk aksen modul (lihat §19).

### 2.6 Tema terang (C# — belum di port)

Latar `#F5F5F5`, kartu `#FFFFFF`, separator `#E5E7EB`, teks
`#121212` / `#666666`. Token terang BELUM ada di `Design` —
bila mengimplementasikan tema terang, tambahkan token terang
di `design.slint` (bukan hardcode di view).

## 3. Radius & Spacing

| Token | Nilai |
|---|---|
| `radius-xxs` | 2px |
| `radius-xs` | 4px |
| `radius-sm` | 6px |
| `radius-md` | 8px |
| `radius-lg` | 10px |
| `radius-xl` | 12px |
| `radius-pill` | 999px |

| Token | Nilai |
|---|---|
| `space-xs` | 4px |
| `space-sm` | 8px |
| `space-md` | 12px |
| `space-lg` | 16px |
| `space-xl` | 20px |

Aturan pakai:

- Tombol: radius 6 (`radius-sm`).
- Kartu: radius 10 (`radius-lg`); kartu kecil radius 8.
- StatWidget: radius 12 (`radius-xl`).
- Nav pill: radius 8; tab di dalamnya radius 6.
- Toggle: track radius 12, thumb radius 9.
- Chip: radius 4 (`radius-xs`).
- Padding isi kartu: 16px; kartu kecil 12px.
- Jarak antar kartu dashboard: 12px (margin 6 tiap sisi).

Mode densitas C# (Compact 24/11, Normal 36/12.5, Comfortable
40/13.5, dari token Density, tersimpan di `Settings.UiDensity`)
belum diimplementasikan di port — bila ditambahkan, ikuti pola
yang sama (satu token, bukan angka tersebar). [rekonstruksi]

## 4. Btn — Tombol

Komponen `Btn` (`ui/design.slint`). 5 varian — `variant`:
`"primary" | "secondary" | "ghost" | "danger" | "accent"`.
Tinggi 36px, radius 6, font 12 SemiBold, padding horizontal 16px.
Varian kecil (`small: true`): font 11px, padding 10px — untuk
tombol script bernama di footer BATCH (5 tombol harus muat di
lebar 520px). Skala fluid lewat properti `scale` (1 = ukuran
desain, diberi pemakai via `ui-scale`).

| Varian | Latar | Teks | Border |
|---|---|---|---|
| primary | `#EDEDED` (hover `#FFFFFF`, tekan `#D4D4D4`) | `#111111` | tanpa border |
| secondary | `#1C1C1F` (hover `#27272B`, tekan `#222226`) | `#E4E4E7` | 1px `#3F3F46` |
| ghost | transparan (hover `#28282D`, tekan `#313136`) | `#E4E4E7` | tanpa border |
| danger | `#1C0F0F` (hover `#2A1010`) | `#A05252` | 1px `#5A2020` |
| accent | latar kartu | warna aksen | 1px aksen |

Aturan:

- **Setiap Button WAJIB punya class (varian).** Tidak ada tombol
  tanpa varian.
- WAJIB punya hover + pressed + focus. **Tidak ada tombol mati**
  — tombol yang belum berfungsi jangan ditampilkan, atau tampilkan
  sebagai toast yang menjelaskan (lihat §10.1).
- Teks tombol tidak wrap (`NoWrap`); label mewarisi warna
  Foreground tombol.
- Disabled = opacity 0.4.
- Transisi background/border 150ms (`anim-normal`).
- Tekan (pressed) boleh scale 0.97 — satu-satunya transform yang
  diizinkan (lihat §10.3).

## 5. TextField & Toggle

### 5.1 TextField

Komponen `TextField` (`ui/design.slint`). Latar `bg-input`
(`#0C0C0E`), border default `#232326`, radius 6, tinggi 36px,
padding kiri 10px, font 13. Border berubah saat fokus
(`border-focus` `#4B4B52`); hover border `#3F3F46`, latar
`#111113`. Placeholder warna muted, hilang saat ada teks atau
fokus. Seleksi teks: foreground putih, background aksen.
Callback: `accepted(string)` (Enter) dan `edited(string)`.

### 5.2 Toggle

Komponen `Toggle` (`ui/design.slint`) — SATU komponen untuk semua
saklar on/off di aplikasi (Settings, flyout profil via `FlyoutItem`,
Explorer Settings, Toolbox Auto-pair). Gaya dipilih di Settings →
Appearance → "Gaya toggle", DB `Settings.ToggleStyle`
(`"classic"` | `"pill"` | `"outline"`, tak dikenal → `"classic"`),
berlaku ke semua Toggle app-wide, live tanpa restart (Rust:
`valid_toggle_style()` di `src/theme.rs`, load di startup +
`on_toggle_settings_changed` simpan DB + dorong ke ToolboxWindow
— satu-satunya window sekunder yang berisi Toggle; Toggle di window
utama ikut via binding `app-toggle-style`).

- **Klasik** (bawaan): track 44×24, radius 12; thumb 18px, radius 9,
  putih. Hidup = latar aksen; mati = latar `toggle-off-bg`
  (`#2A2A2A`).
- **Pill geser** (ref `~/workspace/pet-refs/toggle-ref.gif`): pill
  hitam lebar 64×24 (`#111111`), knob putih 30×18 berisi teks ON/OFF
  (hitam, 9px, ExtraBold) yang ikut geser; sisi track yang kosong
  menampilkan label satunya (`#666666`). Knob ON di kiri, OFF di
  kanan.
- **Outline**: track 44×24 transparan + border 2px (aksen saat hidup,
  `#555555` saat mati); thumb lingkaran solid 16px (aksen saat hidup,
  `#888888` saat mati).

Animasi latar + posisi thumb 250ms (`anim-slow`, ease-in-out) di
semua gaya. Callback `toggled(bool)`.

### 5.3 CheckBox [rekonstruksi]

CheckBox C#: 16×16, radius 4. Belum ada komponen CheckBox di
port — bila dibutuhkan, buat komponen baru di `design.slint`
dengan ukuran yang sama (bukan Toggle yang dikecilkan).

## 6. Card — Kartu / Bento

Komponen `Card` (`ui/design.slint`). Latar `card-bg`, border
separator 1px, radius 10, **tanpa shadow/glow**. Isi diberi
padding oleh pemakai (biasanya `VerticalLayout` padding 16).
Kartu kecil (`cardSm` di C#): radius 8, padding 12.

Aturan:

- Satu garis per batas: bila dua garis berjarak < 6px, hapus
  yang kanan.
- Separator selalu lewat komponen `HSeparator`, jangan gambar
  persegi 1px manual.
- Warna garis harus opaque (alpha 00 merusak tema Classic).
- Judul kartu boleh wrap; isi kartu tidak boleh meluber.

## 7. NavTab — Tab Navigasi

Komponen `NavTab` (`ui/design.slint`). **Lebar mengikuti isi**
(label + padding horizontal 12px × scale) — jangan pernah
set lebar eksplisit di tab. Tinggi 36px × scale. Label
ExtraBold 11px, letter-spacing 0.5px, selalu di tengah (horizontal
+ vertikal) dan **selalu tampil** (bukan ikon-saja saat tidak aktif).

Gaya aktif = SAMA dengan `TrelloTab` di panel samping
(`ui/windows.slint`) — satu bahasa visual untuk tab dashboard dan
tab panel (permintaan abeng 8 Des 2026):

- Latar `accent-subtle` + teks `text-primary` (bukan aksen penuh).
- Garis indikator aksen 14×3px, diposisikan **ABSOLUT** di bawah
  tengah tab (`x = (parent.width − 14px×scale) / 2`,
  `y = parent.height − 3px×scale`).
- Hover / ditekan (tidak aktif) = latar `bg-hover`, teks
  `text-secondary`; tidak ada animasi highlight, tidak ada
  perubahan lebar label, tidak ada efek puff/terangkat Sakuga.
- Alasan: highlight harus terasa langsung. Animasi lebar label
  200ms + `y` spring membuat perpindahan tab terasa tertinggal.

Nav pill (wadah tab): kartu radius 8, padding 4; pill **mengikuti
isi** — lebar pill = `preferred-width` layout dalamnya (tombol
profil + separator + tab + padding 6×scale). Pill ikut membesar
dengan `ui-scale`. Nav berisi **HOME + BATCH saja** (LOCKER
dihapus 26 Nov 13:50 atas permintaan abeng; Settings, Explorer,
dan Modul BUKAN tab nav — lihat §18).

**Aturan ikon+teks (27 Nov 2026, perbaikan keluhan abeng):**
`HorizontalLayout { alignment: center }` hanya menengahkan sumbu
horizontal — SvgIcon ber-height eksplisit nempel ke ATAS baris,
sedangkan Text di-stretch dan menengah sendiri, jadi ikon selalu
~8px di atas teks. WAJIB: bungkus tiap SvgIcon di baris ikon+teks
dengan `VerticalLayout { alignment: center; ... }`. Berlaku di
semua tampilan (nav, tombol, search field, baris Settings/panel,
judul window, item radial).

**Perluasan aturan (1 Des 2026, keluhan abeng "selalu tidak
sejajar"):** aturan di atas berlaku untuk SEMUA anak ber-height
eksplisit di `HorizontalLayout`, bukan cuma SvgIcon — `Rectangle`,
`IconBtn`, `Btn`, Rect alamat. Mekanisme yang sama (anak
ber-height eksplisit tidak di-stretch → menempel atas; anak tanpa
height seperti `Text`/`Flickable` ter-stretch + menengah sendiri)
terbukti di empat bar: breadcrumb panel 5px, TARGET 4px, alamat
Explorer 2px, toolbar Explorer 2px — semua diperbaiki dengan
bungkus `VerticalLayout { alignment: center; }` yang sama (tanpa
height, ikut ter-stretch setinggi baris). Jangan ubah anak yang
sudah sejajar (teks ter-stretch, dot yang sudah terbungkus).
Ukuran: pusat-y diukur dari piksel screenshot (ambang lum>40 di
latar gelap); optik font ±1px (teks 13px terukur +1px) dan optik
glyph ±0.5px BUKAN misalignment — jangan "memperbaiki" yang
sudah dalam toleransi ≤1px.

**Paket ikon (28 Nov 2026; diperluas 30 Nov 2026, PR #12; Hairline 1 Des 2026):** `SvgIcon`
tidak lagi menyimpan path di `.slint` — path tiap ikon (69 nama,
urutan `icons::ALL_ICON_NAMES`) diambil dari `Design.icon-paths`,
diisi Rust per paket aktif (`theme::push_icons`, DB
`Settings.IconPack`, default `"hairline"`).
Paket: Hairline (bawaan, 0.1.0 MIT — outline 20px, solid `*-solid` untuk
`*-filled`, selected-state/live belum di-wire) + Lucide, Tabler,
Phosphor, Heroicons, Feather,
Material Symbols (semua open-source, path dinormalisasi ke viewBox
24×24; Phosphor + Material fill-based → `Design.icon-fill`, sisanya
stroke). Paket yang tidak punya padanan satu ikon fallback ke Lucide
(28 kasus, dicatat di header `src/icons_data.rs`). Pilih di Settings →
Appearance ("Paket ikon", + pratinjau 4 ikon), berlaku live tanpa
restart ke SEMUA window (sync Design menyalin ketiga properti ikon;
window sekunder ikut saat dibuka + saat ganti paket).

**Aturan ikon vektor [MENGIKAT — PR #12, 30 Nov 2026]:** ikon TIDAK
BOLEH digambar sebagai karakter font (`Text` berisi simbol Unicode)
— di Windows tanpa font yang tepat simbol itu jadi kotak kosong
(tofu), karena fallback Windows tidak mencapai Segoe UI Symbol/
Emoji. Semua ikon HARUS `SvgIcon` vektor (atau `icon-name` /
properti `icon` di `Btn`/`IconBtn`/`DocMiniBtn`). Teks-simbol
BOLEH tetap hanya bila glyph-nya ADA di Inter (dibuktikan cmap
Inter 4.0 via fontTools): × − • · … — – ‹ › ← → ↑ ↓ ↔ ↗ ↪ ● ■ □
○ ✓ ✗ ↺ ↻ ∑ ▶ § ° π ≈. Simbol yang TIDAK ada di Inter (─ ▾ ▸ ▤
⋯ ⋮ ✕ ✎ ☰ ⧉ ⚙ ♪ ◷ ◒ ⏮ ⏭ ⏸ ☕ 💬 🎯 🧩 🎧 ⎘ ▣ ▯ ◧ ◉ ＋ ✚ ⌀
dan semua emoji) WAJIB vektor atau teks-pengganti ASCII. Audit:
script cmap fontTools atas baris kode `ui/*.slint` + `src/*.rs`
(komentar dikecualikan) — hasilnya harus NOL karakter hilang.
Catatan: screenshot Linux TIDAK bisa membuktikan bebas-tofu
(font Noto menutupi masalah) — bukti di Linux bersifat struktural;
bukti akhir di PC Windows.

**Nav dinamis (abeng 27 Nov 18:46):** tab terpilih tampil ikon +
teks; tab tidak terpilih hanya ikon saja (lebar label dianimasikan
200ms, pill mengikuti preferred-width). **Flyout profil (abeng
27 Nov 18:48):** menempel tombol avatar — `x: 20px*scale`,
`y: chrome + 60px*scale` (bawah tombol + jarak 8px*scale), bukan
di tengah layar.

## 8. StatWidget — Kartu Statistik Dashboard

Komponen `StatWidget` (`ui/design.slint`). Gaya C# (pilihan abeng
26 Nov 14:24, opsi C: tanpa sub-teks, tanpa ikon huruf).

**Struktur dua lapis** (supaya garis aksen atas mengikuti
lengkung sudut kartu):

- Lapisan luar = warna aksen, radius 12.
- Lapisan dalam = permukaan kartu, digeser ke bawah 2px × scale,
  tinggi = `parent.height − 2px × scale`, radius 12, border
  separator (jadi aksen saat hover). Aksen hanya terlihat
  sebagai garis 2px di tepi atas; **semua sudut tetap rounded**.

**Isi** (di dalam lapisan dalam, padding 20px × scale):

- Atas: dot warna aksen (glyph "●", 8px × scale) + label
  (13px × scale, weight 600, warna sekunder, letter-spacing
  1px × scale) + spacer + panah "→" (16px × scale, muted).
- Bawah: nilai BESAR + suffix satuan (warna aksen).
  **Rata bawah** — bawah suffix sejajar dengan bawah angka
  (bukan rata tengah). Keduanya diposisikan absolut di dalam
  Rectangle setinggi `val-size × 1.25`: nilai di x 0, y 0;
  suffix di `x = val.width + 8px × scale`,
  `y = val-size − suffix-size`.
- **Ukuran font nilai SAMA untuk semua kartu**: `val-size =
  root.width × 0.18` (proporsional lebar kartu, bukan per
  kartu). Suffix = 25% dari font nilai. Jadi "1.280 POIN"
  tetap muat di kartu 234px (520×600) dan tetap besar di
  kartu 614px (1280×800); tidak ada angka yang ukurannya beda.

**Latar widget (bisa dipilih user — setting `widget-bg`)**:
`"doodle" | "dots" | "impulse" | "none"`. Default `"doodle"`.
Semua StatWidget membaca `bg: root.widget-bg` dari AppWindow,
jadi ganti satu tempat = ganti semua kartu. Tambah varian =
tambah satu wadah + satu nilai.

- `"doodle"`: plus kiri atas & kiri bawah, lingkaran outline
  kanan atas (56px) & kanan bawah (28px), 3 titik kecil —
  semua warna aksen, opacity 0.15–0.22.
- `"dots"`: dua baris titik 3px (opacity 0.14) di tepi atas
  (y 14px) dan bawah (y `parent.height − 17px`).
- `"impulse"`: 14 titik 4px (opacity 0.25) membentuk gelombang
  pulsa di paruh bawah kartu (`y = parent.height × 0.72 −
  wave[i] × 52px`). Dekorasi, bukan grafik data.
- `"none"`: polos.

**Gaya latar widget (permukaan kartu — setting `widget-style`,
bagian dari tema, 27 Nov 2026):** `"solid" | "gradient" |
"glass" | "outline" | "gauge"`. Default `"solid"`. BEDA dengan pola latar
di atas: pola = motif dekorasi di ATAS kartu; gaya = permukaan
kartunya sendiri. Semua StatWidget membaca `bg-style:
root.widget-style` dari AppWindow, jadi ganti satu tempat =
ganti semua kartu. Per preset (lihat §22): BMachine Dark/Light =
solid, Catppuccin Mocha + Sakuga = gradient, Emerald Studio =
glass (`outline` tidak dipakai preset bawaan lagi — tetap
tersedia untuk tema user / pilihan manual). Pilih manual
di Settings → Appearance → "Gaya latar widget" (override →
preset jadi `custom`); tersimpan di SQLite key
`Settings.WidgetStyle`. AUDIT C#: C# TIDAK punya gaya latar
widget — `AppearancePalette.cs` hanya warna (Primary/Secondary/
Background/LightBackground + 4 warna widget), StatWidget C#
selalu permukaan `CardBackgroundBrush` + garis aksen; keempat
gaya ini murni invensi port, konsisten dengan design system.

- `"solid"`: permukaan `card-bg`, border separator, garis aksen
  2px di tepi atas (tampilan C# asli).
- `"gradient"`: permukaan `card-bg` + overlay gradien vertikal
  tint aksen (alpha 0,22 di atas → 0 di 65% tinggi), garis aksen
  atas tetap ada.
- `"glass"`: permukaan `surface-elevated` (lebih terang) +
  border tint aksen (alpha 0,45), garis aksen atas tetap ada.
- `"outline"`: transparan (latar app) + border aksen penuh
  1,5px, TANPA garis aksen atas (lapisan luar dibuat
  transparan, lapisan dalam y=0 setinggi penuh).
- `"gauge"` (template tambahan, abeng 27 Nov 21:15, ref
  `widget-template-ref.jpg`): layout kartu BERUBAH — bukan
  cuma permukaan. Atas: dot + label + panah (sama). Tengah:
  arc elips bercahaya (viewbox 100×42, dari (0,40) ke (100,40)
  lewat puncak (50,12) — UJUNG-KE-UJUNG selebar penuh card,
  ujung menyentuh tepi kiri-kanan TANPA margin garis; koreksi
  abeng 28 Nov 13:07 dari contoh Stress — dulu (6,40)→(94,40),
  rx 44, arc hanya ~80% lebar card) + dot di ujung busur
  terisi (dijepit sejauh jari-jarinya dari tepi supaya tidak
  terpotong saat rasio 0/1). Bawah: caption ("Jumlah card" /
  "Total poin") + angka besar di TENGAH (62% dari ukuran angka
  biasa). Badge pill status "Tinggi/Sedang/Rendah" DIHAPUS
  28 Nov 2026 (abeng 07:50 — "ya hapus saja yang sedang rendah
  atau tinggi itu deh") dan TIDAK dipasang lagi saat koreksi
  contoh (abeng 28 Nov 13:07). Glow warna aksen hidup DI
  BACKGROUND: gradien radial aksen (alpha 0,20 → transparan
  70%) menyebar di background area atas card di belakang
  arc/teks dan memudar ke card-bg — BUKAN pita tipis di bawah
  arc (wash pita lama dihapus 28 Nov 13:07). Arc = nilai widget
  / nilai TERBESAR keempat widget (0..1, `gauge-ratio`,
  dihitung Rust `update_gauge_ratios` di `main.rs` tiap 2 detik
  lewat timer sinkronisasi bar — sama seperti salinan stat ke
  bar). Busur terisi = busur elips PARSIAL yang titik akhirnya
  mengikuti rasio (`commands` dihitung Rust `gauge_arc_commands`
  di `main.rs` → prop `gauge-arc-cmds` di StatWidget) — BUKAN
  busur penuh yang di-clip: clip + Path di Slint merender busur
  terisi sebagai GARIS LURUS saat rasio < 1 (bug 28 Nov 2026 —
  busur lurus di EDITING/REVISION/LATE, hanya POINTS rasio 1,0
  yang melengkung; dibuktikan di scratch crate
  `~/tmp-gaugetest`: konstruksi clip melengkung benar hanya saat
  rasio 1,0, busur parsial mengikuti track di semua rasio).
  CATATAN: `clip: true` pada wadah arc HANYA memotong kelebihan
  stroke di tepi card (ujung busur persis di x=0/100) — Path
  terisi tetap busur parsial dari Rust, jadi TIDAK memicu bug
  garis lurus (terverifikasi GUI 28 Nov 13:07 — semua rasio
  tetap melengkung). Pola latar (doodle/dots/impulse)
  disembunyikan di mode gauge (arc adalah dekorasinya); garis
  aksen atas juga hilang (border aksen alpha 0,35, hover →
  aksen penuh). Warna mengikuti aksen widget + token tema
  (`card-bg` / `text-*`) — gelap/terang ikut tema aktif, BUKAN
  kartu gelap tetap seperti ref. Glow garis = 3 lapis stroke
  (9px alpha 0,12 + 5px alpha 0,22 + 2,5px aksen) + glow
  background radial aksen alpha 0,20. GOTCHA Slint: `Path`
  default `fit: contain` (letterbox — busur menyusut ke tengah,
  dot tidak sejajar); keempat Path gauge WAJIB `fit: fill`.
  Pratinjau di Settings memakai `gauge-ratio: 0,72` tetap (+
  `gauge-arc-cmds` harfiah untuk 0,72). Pilih manual di
  Settings → Appearance → "Gaya latar widget" (chip ke-5,
  "Gauge"); validator `valid_widget_style` di `theme.rs`
  menerima "gauge".

**Hover**: border dalam jadi warna aksen. **Klik**: callback
`clicked()` — membuka daftar kartu Fase 3 (lihat §15).
Skala fluid lewat properti `scale` (diberi AppWindow via
`card-scale`, lihat §11).

Kartu dashboard: EDITING 24 "CARD" (biru) · REVISION 7 "CARD"
(oranye) · LATE 3 "CARD" (merah) · POINTS 1.280 "POIN" (teal).
[Catatan: angka hero (24/7) vs daftar Fase 3 (6/5) belum
diselaraskan — pertanyaan terbuka untuk abeng, lihat §19.]

## 9. IconBtn, Chip, HSeparator

### 9.1 IconBtn

Komponen `IconBtn` (`ui/design.slint`). Tombol ikon persegi
untuk toolbar & baris aksi BATCH. Varian `"secondary"` (latar
gelap + border), `"ghost"` (transparan, hover saja), `"danger"`
(latar merah gelap + teks merah, untuk hapus). Glyph = satu
karakter teks (bukan emoji) — mis. "＋", "↻", "×". Ukuran sisi
lewat properti `size` (default 32px); samakan dengan tinggi
baris (36px) bila bersebelahan dengan Btn. Font glyph 16px
× scale, weight 700.

### 9.2 Chip

Komponen `Chip` (`ui/design.slint`). Label kecil: tinggi 18px,
latar `bg-hover`, border warna label (properti `accent`), radius
4, font 10px weight 600 warna aksen. Lebar diatur pemakai.
Dipakai untuk teks "(pending)" di dalam card OUTPUT yang kosong
(oranye) dan indikator lain.

### 9.3 HSeparator

Komponen `HSeparator` (`ui/design.slint`). Garis horizontal
1px, warna `separator`. Satu-satunya cara membuat garis
pemisah — jangan gambar persegi 1px manual.

## 10. Interaksi

Aturan interaksi ini MENGIKAT — perbaikan atas C# (di C# banyak
interaksi yang kurang; port ini harus benar-benar interaktif).
[rekonstruksi — urutan/nomor sub-bagian direkonstruksi dari kode
dan arahan abeng; §10.7 dan §10.11 sesuai acuan silang di kode
dan §20.]

### 10.1 Tidak ada tombol mati

Setiap tombol / kartu / baris yang tampil HARUS berbuat sesuatu
saat diklik. Tombol yang fungsinya belum dibangun jangan
ditampilkan sebagai tombol aktif — tampilkan toast yang
menjelaskan ("akan hadir …") atau sembunyikan. Jangan pernah
tampilkan kontrol yang tidak merespons.

### 10.2 Hover / aktif / fokus / disabled

- Hover = perubahan latar / border (transisi 120–150ms), tanpa
  scale / rotate.
- Aktif (terpilih) = latar `accent-subtle` + indikator aksen
  singkat, bukan blok solid.
- Fokus = border `#4B4B52` (border-focus).
- Disabled = opacity 0.4.
- Hover pada tab nonaktif tetap abu-abu — tidak pernah aksen.

### 10.3 Transisi

Durasi token: `anim-fast` 120ms, `anim-normal` 150ms,
`anim-slow` 250ms. Hover / aktif / fokus = transisi latar atau
border 0.12–0.15 detik. Satu-satunya transform yang diizinkan:
tombol saat ditekan scale 0.97. Tidak ada scale / rotate lain.

### 10.4 Toast — umpan balik setiap aksi

Setiap aksi menampilkan toast (teks singkat di bawah layar).
Toast hilang sendiri setelah 2,5 detik (Timer di AppWindow).
Toast dipakai untuk: konfirmasi aksi, error (mis. "Master
belum dibuat — jalankan script buat_master dulu"), dan penjelasan tombol yang
belum dibangun. Jangan diam saat user mengklik sesuatu.

### 10.5 Menu konteks

Semua permukaan teks memakai menu konteks aplikasi sendiri
(bukan menu default yang berisi item bahasa asing). Komponen
bersama `CtxMenu` + `CtxItem` (`ui/design.slint`, 2 Des 2026 —
selaras C# `App.axaml`): kartu `card-bg`, border 1 `separator`,
radius lg 10, padding 6; item 32px, font 12, radius sm 6, hover
`bg-hover`; separator 1px; label **Title Case** (§1.3 — menu =
aksi, bukan navigasi; "BUAT MASTER" tetap CAPS, literal C#);
shortcut label kanan 10px muted; item `disabled` (opacity 0.4),
`checked`/`radio` (centang), `danger` (merah, mis. Delete),
`bold` (mis. Open). Tinggi menu mengikuti isi
(`preferred-height`) — pemakai tidak perlu rumus tinggi.
Submenu dibuka via hover (`hover-changed`), tetap terbuka sampai
menu ditutup, buka ke kiri bila tidak muat di kanan. Posisi menu
di dekat kursor + clamp ke dalam layar. Menu tertutup saat: klik
item, klik di luar (scrim), Esc, klik kanan di tempat lain.
Menu konteks BATCH: New Subfolder…, Replace (Auto), Copy Path,
Delete (lihat §16). Menu konteks Explorer: lihat §20.

### 10.6 Scrollbar tersembunyi

Scrollbar disembunyikan secara global (seperti C#). Konten
yang panjang di-scroll dengan roda / geser, tanpa bilah
scroll yang terlihat.

### 10.7 Shortcut keyboard

- **Ctrl+,** = buka Settings (overlay).
- **Ctrl+L** = buka Log Panel dengan tab EXPLORER
  (arahan abeng 26 Nov 16:22 — MENGALAHKAN bacaan kode lama
  yang bilang Ctrl+L = Focus Address Bar Explorer).
- **Esc** = tutup popup / overlay, dengan prioritas (lihat
  §10.10 dan §20.6 untuk Explorer).
- **Ctrl+C / V / X / A** di menu konteks (copy / paste /
  cut / select-all).
- Shortcut Explorer selengkapnya: lihat §20.6.
- Shortcut bisa direkam ulang di C# (Explorer Settings);
  di port, nilai default yang dipakai adalah yang di §20.6.
- **Daftar lengkap di Settings → General → PINTASAN
  KEYBOARD (1 Des 2026, dilengkapi 3 Des 2026 item 11):** hanya
  pintasan yang TERBUKTI ada di kode (KeyBinding `ui/main.slint` +
  `ui/explorer.slint`, hotkey global radial, klik kanan kembali) —
  GLOBAL: Ctrl+L, Ctrl+,, Esc, Shift + klik tengah (Radial Menu),
  Klik kanan (kembali/tutup); EXPLORER: Alt+D, Ctrl+F, F2, Return,
  Ctrl+C/X/V, Ctrl+Z, Ctrl+A, Delete / Ctrl+D, Shift+Delete, Ctrl+N,
  Ctrl+T/W, Ctrl+Tab, Alt+Kiri/Kanan/Atas, Backspace, Shift+Backspace,
  Ctrl+Shift+1-6, Ctrl+Shift+N, Ctrl+Shift+T, Ctrl+Shift+C,
  Ctrl+Shift+V, F5. Daftar ini JUGA sumber kebenaran untuk
  §20.6 — bila keduanya berbeda, cek kode dulu, jangan tebak.
  Ctrl+L membuka panel tab FILES TAPI juga mekar lagi bila panel
  sedang ciut (item 11). Ctrl+D = hapus, paritas C#
  (OutputExplorerView mengikat Ctrl+D DAN Delete ke hapus).
- **Merekam shortcut radial (item 12, 3 Des 2026):** Settings →
  Radial Menu → "Shortcut menu": klik KOTAK tampilan shortcut
  ATAU tombol "Rekam Shortcut" → teks jadi "MENUNGGU INPUT…" →
  tekan kombinasi keyboard / tombol mouse → tersimpan ke DB
  `ShortcutConfig` (format JSON sama seperti C#) + langsung aktif.
  Esc = batal merekam. Klik kiri/kanan DI DALAM window saat merekam
  diabaikan (itu klik UI, mis. tombol "Batal") — tombol mouse
  direkam dengan klik DI LUAR window; klik tengah di dalam window
  tetap terekam. Klik kiri polos tanpa modifier DITOLAK (akan
  membuka radial di tiap klik). Beda dari C#: di C# hanya tombol
  "Record New" yang memulai rekam (kotak tampilan tidak bisa
  diklik), dan Esc saat merekam malah TEREKAM jadi trigger
  (label tombol "Cancel (Esc)" tidak sesuai kodenya) — port ini
  memperbaiki keduanya, dicatat di PERUBAHAN.md.

### 10.8 Satu garis per batas

Bila dua garis berjarak < 6px, hapus yang kanan. Separator
selalu lewat komponen `HSeparator` (§9.3), bukan persegi
manual. Warna garis harus opaque.

### 10.9 Wrap & ellipsis

- Judul kartu boleh wrap.
- Item dropdown tidak pernah wrap (ellipsis).
- Teks tombol tidak wrap.
- Angka statistik tidak wrap.

### 10.10 Dialog & Esc

Dialog konfirmasi (mis. hapus permanen, duplikasi) memakai
kartu dengan tombol yang tingginya MinHeight 36 (bukan Height
tetap) supaya kedua tombol punya area isi yang sama. Esc
menutup dialog dulu, baru overlay. Urutan prioritas Esc di
Explorer: dialog → tab-ctx → ctx → rename → addr-edit →
search → buffer type-ahead → tutup overlay (§20.6).

**Dropdown overlay (PR #2 + #3, 30 Nov 2026):** ComboBox
kustom TIDAK lagi membuka daftar in-flow — daftar tampil
sebagai **window OS terpisah** (`PopupListWindow`,
`no-frame`, `always-on-top`) di atas konten; konten di
bawahnya TIDAK bergeser (Δ = 0 px, terverifikasi piksel).
Dropdown Theme di Settings → Appearance memakai window
khusus `ThemePopupWindow` (daftar ThemeRow: label + 4 swatch
+ badge selected/locked PREMIUM + × hapus tema user). Penutup
konsisten: Esc menutup, klik-di-luar menutup, pilih item
menutup + menerapkan pilihan. **PopupListWindow +
ThemePopupWindow dibuat ULANG tiap buka** — window dipakai
ulang antar buka menahan piksel daftar lama (repeater tidak
selalu dicat ulang; terbukti: model `[\"Semua bulan\"]` tapi
tampil \"NUNUY\"/KOSONG). **PENGECUALIAN — dropdown Hitung
Forja (SOURCE + OUTPUT) SENGAJA tetap in-flow mendorong isi**
(instruksi abeng 29 Nov, commit `48b9a68`); pertanyaan
terbuka ke abeng: apakah overlay berlaku untuk semua
dropdown atau hanya Settings?

**TouchArea tombol × dialog HARUS punya geometri eksplisit
+ jadi anak TERAKHIR (PR #8, 1 Des 2026):** tombol × dialog
"Pengaturan DOC" tampak tapi MATI — `TouchArea` tanpa
geometri (default 0×0) + dideklarasi SEBELUM Text "×"
sehingga klik tidak pernah sampai (akar terverifikasi dari
kode + tes klik; pola sama dipakai `ReportBugDialog` —
diduga mati juga, BELUM diperbaiki/diverifikasi). Perbaikan:
`width/height: 100%` + pindahkan TouchArea ke anak terakhir.
Esc dialog ini jalan (KeyBinding + FocusScope, pola sama
dengan DocWindow). Aturan umum: SETIAP TouchArea yang
bukan di layout WAJIB punya geometri eksplisit — tanpa itu
ukurannya 0×0.

**Tombol footer dialog (Btn telanjang) bisa me-collapse
jadi ~11px (1 Des 2026, `DocSettingsWindow`):** footer
DEFAULT/BATAL/SIMPAN hanya menampilkan huruf pertama
("DBS") di tepi kanan + tidak bisa diklik — lebar
preferensi `Btn` tidak terhitung di `Window` ini (akar
pasti belum ditemukan; `Btn` yang sama tampil normal di
Settings). Perbaikan: bungkus tiap `Btn` dalam
`Rectangle { width: <N>px; height: 36px; Btn {
width: 100%; height: 100%; ... } }` — pola yang sudah
dipakai footer `ReportBugDialog` (BATAL 90px, KIRIM
110px). Aturan: footer dialog Window SELALU pakai
pembungkus lebar eksplisit, jangan `Btn` telanjang.

**Dialog logout = window OS terpisah + blur Windows (3 Des
2026, item 6 — keputusan abeng: "blur logout boleh cara lain
saja kalau tidak bisa blur").** Slint 1.19.1 tidak punya
backdrop-blur (item 7a), jadi `ExitConfirmDialog` (overlay
dalam window utama, dimmer `#D9000000`) kini hanya JALUR
FALLBACK. Jalur utama: `ExitConfirmWindow` (`ui/windows.slint`)
— window transparan `no-frame` + `always-on-top` SEUKURAN window
utama, kartu tengahnya `ExitConfirmCard` yang SAMA dengan overlay
(`ui/dialog.slint` — isi + tiga tombol SIGN OUT / CANCEL / RESTART
identik), dimmer Slint `#66000000` (40%, lebih terang dari overlay
supaya blur terbaca), Esc = batal, klik dimmer TIDAK menutup
(paritas C#). Blur = `DwmEnableBlurBehindWindow` seluruh window
(Rust `src/win_blur.rs`, crate `windows` fitur
`Win32_Graphics_Dwm` + `Win32_Graphics_Gdi`) — API DWM
terdokumentasi untuk Windows 10/11; dipilih atas
`SetWindowCompositionAttribute` (tidak terdokumentasi, tidak ada
di windows-rs) karena winit 0.30.13 SUDAH memanggil API ini untuk
window transparan (dengan region kosong — tanpa blur); panggilan
di sini hanya mengubah regionnya jadi NULL = seluruh window.
Di Linux tidak ada API blur — window tetap dibuka dengan dimmer
saja. Bila window gagal dibuat / gagal tampil / blur Windows
gagal → Rust menutup window dan membuka overlay lama
(`dialog-open = "EXIT"`) — jangan crash, jangan tampil tanpa
blur. Disembunyikan dari taskbar (pola PopupListWindow).

### 10.11 Klik kanan = kembali / tutup [MENGIKAT — abeng, 26 Nov 16:58]

Abeng menanamkan gesture klik kanan untuk kembali / menutup
di aplikasi C#, dan gesture ini HARUS ada di port:

1. **DashboardView (embedded view)** — klik kanan = kembali
   (`NavigateBack`). Di port: klik kanan di daftar / detail
   Fase 3 kembali ke dashboard (detail → daftar, daftar →
   grid). Implementasi: `TouchArea` latar + `PointerEventButton.right`
   (contoh: `list-back-touch` di `ui/main.slint`, `modul-back-touch`
   / `toolbox-back-touch` di `ui/modul.slint`).
2. **CardListWindow** — klik kanan GANDA (2× dalam 500ms) =
   tutup window (C#). Di port (28 Nov 2026, ronde perbaikan Windows
   — diputuskan: SATU klik kanan, bukan ganda, supaya sama dengan
   daftar embedded): klik kanan di detail = kembali ke daftar
   (`selected-idx = -1`), klik kanan di daftar = tutup window
   (`close-window()`). Implementasi: `cardlist-back-touch`
   (TouchArea latar di belakang isi, area kosong) +
   `pointer-event` di `row-touch`/`chk-touch` (tiap baris).
3. **CardDetailPanelHost** — klik kanan di panel detail =
   tutup detail + batal pilih kartu (kembali ke daftar);
   klik kanan di sub-panel (komentar / checklist / pindah /
   lampiran) = tutup sub-panel, kembali ke panel detail.
   Di port: klik kanan di detail Fase 3 menutup detail ke
   daftar; klik kanan di panel komentar menutup panel itu
   (`show-comments` di AppWindow, direset true tiap kartu
   dibuka).
4. **ImageLightboxWindow** — klik kanan di latar / gambar =
   tutup. Di port: semua tampilan gambar layar penuh di
   masa depan menutup dengan klik kanan.
5. **Radial Menu (Fase 4)** — pemicu global: tombol mouse
   yang bisa dikonfigurasi (default Shift + Middle Mouse;
   indeks tombol 0=Kiri, 1=Kanan, 2=Tengah, 3=X1, 4=X2) +
   modifier, dengan mode rekam; roda mouse juga di-hook.
   Ini spesifikasi pemicu Radial Menu — JANGAN bangun hook
   system-wide sekarang (Fase 6 / butuh izin).
   Latch trigger (`active`, `src/main.rs`): `Arc<AtomicBool>`
   bersama thread hook + timer pump 16ms; timer me-reset latch
   bila `radial-open == false` (tanda Key/ButtonRelease terlewat)
   supaya trigger berikutnya tidak macet sampai restart (28 Nov
   2026, ronde perbaikan Windows). Jalur tutup radial yang nyata:
   lepas trigger, klik-kanan (bila event sampai ke window —
   tidak saat tombol tengah masih ditahan, OS implicit
   capture/grab meneruskan press ke main window), eksekusi
   segmen, buka toolbox. Esc dan tombol × TIDAK menutup radial
   (tidak ada handler / window no-frame).
6. **Explorer overlay** — klik kanan di latar overlay =
   tutup overlay (`explorer-back-touch`, TouchArea anak
   pertama root). BATCH dikecualikan (klik kanan di BATCH
   membuka menu konteks, bukan menutup).

**Window sekunder lain (28 Nov 2026, ronde perbaikan Windows):**
CommentWindow dan DocWindow — klik kanan di area kosong = tutup
window (`comment-back-touch` / `doc-back-touch`, cermin panel
komentar inline yang menutup saat klik kanan). Toolbox sudah
benar sejak awal (`toolbox-back-touch` → `back()` →
`close-window()`, terverifikasi GUI). Spreadsheet + BATCH
dikecualikan — C# klik kanan = menu konteks (Copy Row ID /
Open in Trello), bukan tutup.

**Aturan TouchArea bertumpuk (temuan 28 Nov 2026, dibaca dari
i-slint-core 1.19.1 `TouchArea::input_event`):** TouchArea mana
pun — walau tanpa handler `pointer-event` — men-grab SEMUA Pressed
termasuk klik kanan (`GrabMouse`), dan event TIDAK diteruskan ke
TouchArea di belakangnya. Jadi TouchArea latar SAJA tidak cukup:
klik kanan tepat di baris/tombol/input harus ditangani elemen itu
sendiri (`pointer-event` per baris). Ini yang membuat `row-touch` /
`chk-touch` CardList butuh handler sendiri; tanpa itu klik kanan
di baris tidak menutup window.

**TIDAK ADA tombol kembali (abeng, 26 Nov 19:48 — MENGIKAT):**
karena gesture klik kanan ini sudah ada, tombol "← Kembali ke
Dashboard" / "← Kembali" / "← Kembali ke Daftar" TIDAK BOLEH
ada di layar mana pun. Ketujuh tombol itu dihapus 26 Nov 19:48
(Toolbox, Spreadsheet, Leaderboard, Settings, daftar + detail
Trello embedded, detail window Trello) — build bersih, grep
"← Kembali" = 0, terverifikasi hilang lewat screenshot klik
sungguhan, dan klik kanan detail → daftar → dashboard tetap
jalan. Kembali / tutup HANYA via klik kanan (+ Esc). Yang tetap
ada: tombol "Tutup" di detail Trello (penutup panel, bukan
tombol kembali) dan tombol × di title bar window Trello.
Jangan tambah lagi tombol kembali di layar baru apa pun
(Fase 4+). Catatan: klik kanan SUDAH terbukti terdeteksi di
Slint (semua handler di atas terverifikasi), jadi tidak ada
lagi alasan memakai tombol kembali sebagai fallback.

## 11. Layout & Responsif

- **Grid dashboard mengisi window.** Grid 2×2 StatWidget
  mengisi seluruh window (margin samping 20px, bawah 30px) —
  bukan kotak 600×400 di tengah seperti C#.
- **Sel HARUS sama besar** — lewat ukuran eksplisit, jangan
  andalkan stretch saja (anak layout dengan preferred size
  berbeda + stretch sama = hasil akhir tidak sama). Lebar
  sel = `(root.width − 52px) / 2`; tinggi baris =
  `(root.height − 68px × ui-scale − 42px) / 2`.
- **Font fluid via `ui-scale`** (di AppWindow):
  `scale-w = ((width − 40px) / 1px) / 600`,
  `scale-h = ((height − 98px) / 1px) / 400`,
  `ui-scale = max(1, min(min(scale-w, scale-h), 2.5))` —
  1 pada / di bawah ukuran desain, ≈1.755 pada 1280×800,
  cap 2.5. Tidak pernah di bawah 1 supaya tetap terbaca.
- **`card-scale`** (teks kartu): `max(ui-scale,
  ((root.height − 68px × ui-scale − 42px) / 1px) / 400)` —
  yang terbesar dari ui-scale dan rasio tinggi baris grid
  terhadap baris desain (200px), supaya di window kecil
  yang tinggi teks tidak ketinggalan kecil.
- **Nav pill ikut membesar** dengan `ui-scale` (tinggi area
  nav 68px × ui-scale; padding 12px × ui-scale).
- **Tab bertumpuk** di dalam satu wadah Rectangle (anak-anak
  di `x: 0; y: 0; width: 100%; height: 100%`, toggle
  `visible`) — jangan pakai GridLayout untuk konten tab
  yang tumpang-tindih (kolom GridLayout mengikuti isi).
- **Tree BATCH padat**: baris folder 36px, baris anak 28px (BUKAN
  26px — ambang Slint 1.19.1, lihat §18.4), font 12px — TIDAK ikut
  ui-scale (seperti tree C# yang padat).
- **Satu garis per batas** (§10.8); **scrollbar tersembunyi**
  (§10.6); aturan wrap §10.9.
- **Uji di dua ukuran**: 1280×800 DAN 520×600, sebelum
  mengklaim layar sudah cocok. Ukuran window desain di
  `Design.window-width/height` (1280×800); lebar minimum
  `window-min-width` 520px.

### 11.1 Pelajaran Slint (dari build 26 Nov)

- Mengatur `x`/`y` pada elemen di dalam layout = error
  compile — pakai padding / spacer / stretch.
- Rectangle TIDAK auto-size ke anaknya — tapi lebar Rectangle
  bisa diikat ke `preferred-width` layout anak (cara pill nav
  mengikuti isi).
- `opacity` pada Rectangle meredupkan anaknya juga — pakai
  Rectangle SAUDARA (bukan induk) bila hanya latar yang
  perlu transparan.
- `visible: false` TETAP memakan ruang layout di Slint.
- Aritmetika persen − panjang = error compile
  (`width: 100% - 2px` tidak bisa) — pakai `parent.height − …`.
- Array TIDAK bisa di-append dari kode .slint — hanya bisa
  DIGANTI seluruhnya (`root.x = [ … ]`, termasuk `= []`).
  Data dinamis memakai **dua array sejajar** (nama `[string]`
  + hitung `[int]`); struct array tidak bisa di-append.
- Deklarasi callback HANYA tipe
  (`callback edited(string);` benar, `callback edited(string text);`
  salah sintaks).
- Properti kustom bernama `color` pada turunan Rectangle gagal
  ("Cannot override property 'color'") — pakai nama lain
  (mis. `accent` di Chip).
- `for` di dalam `for` langsung = error sintaks — hindari
  loop bersarang; pakai loop tunggal terpisah.
- Mengindeks literal array inline (`[0.0, …][i]`) = error
  sintaks — definisikan array sebagai properti komponen dulu,
  baru indeks propertinya.
- `clip: true` TIDAK memotong anak ke rounded rect di software
  renderer — pakai struktur dua lapis (lihat §8).
- `string.length` TIDAK bisa diakses — ukuran font per nilai
  harus diatur eksplisit.
- Mengacu `width` Text saudara dari dalam layout menghasilkan
  ~0 — jangan posisikan suffix via `val.width` dari dalam
  layout (berfungsi bila kedua Text diposisikan absolut
  sebagai saudara di Rectangle biasa — itu implementasi
  suffix saat ini).
- `xdotool type` MERUSAK teks (paste via xclip + Ctrl+V;
  kirim KP_Enter terpisah dengan jeda).
- Jangan rantai `cargo build && run &` dalam satu perintah
  background — build dulu di foreground, lalu jalankan di
  perintah terpisah (pernah menghasilkan frame hitam kecil
  karena race).

## 12. Cara Menambah Layar Baru [rekonstruksi]

1. Buat komponen baru di file `.slint` yang sesuai (atau file
   baru bila layarnya besar — mis. `ui/explorer.slint`), import
   token/komponen dari `design.slint`. Jangan hardcode warna /
   radius / font.
2. Bila layar tampil sebagai overlay layar penuh, daftarkan
   nilainya di `overlay-view` AppWindow (`ui/main.slint`) dan
   sembunyikan pill nav saat overlay terbuka (lihat §18).
3. Sediakan tombol kembali yang jelas (ghost Btn "← Kembali…")
   DAN gesture klik kanan = kembali (§10.11) bila layarnya
   turunan dari embedded view.
4. Ikuti sistem tipografi §1.1 — peran teks yang sama =
   gaya yang sama; info penting menonjol.
5. Verifikasi screenshot di 1280×800 DAN 520×600; baca kembali
   screenshot dan perbaiki yang salah sebelum mengklaim selesai.
6. Catat layar baru di §14 (status penerapan) dan, bila ada
   aturan baru, di bagian yang sesuai di file ini.

## 13. Yang Tidak Boleh

- Jangan hardcode warna / radius / font di view — pakai token
  `Design`.
- Jangan pakai emoji sebagai ikon UI. Ikon = glyph teks /
  bentuk (Tabler outline di C#; monogram 2 huruf di port
  untuk kartu modul).
- Jangan buat Button tanpa varian (class).
- Jangan atur `MaxDropDownHeight` per view (aturan global
  C#: 240, lebar list min 160) — bila ada dropdown di port,
  satu aturan global.
- Jangan gambar separator dengan persegi 1px manual — pakai
  `HSeparator`.
- Jangan biarkan item dropdown wrap — pakai ellipsis.
- Jangan pakai weight Black di UI (hanya logo).
- Jangan pakai `visible: false` untuk menyembunyikan elemen
  dari layout — elemen itu tetap memakan ruang (lihat §11.1).
- Jangan append array dari kode .slint — ganti seluruh array
  (lihat §11.1).
- Jangan meniru inkonsistensi C# (font ngacak, tombol beda
  gaya per layar) — ikuti §1.1.
- Jangan mengklaim layar selesai tanpa screenshot yang dibaca
  kembali di 1280×800 dan 520×600.
- Jangan mengubah alur kerja BATCH / Explorer (yang harus
  teliti, tidak boleh salah sedikit pun — arahan abeng
  26 Nov 16:07). Tampilan boleh dirombak; alur kerja tidak.
- Jangan membangun Master File Browser di BATCH (ditunda
  bertahap — abeng 26 Nov 15:57; lokasinya di side panel /
  Log Panel, lihat §16 & §20.5).
- Jangan memakai `rembg` lokal untuk hapus latar — pakai
  Pixelcut (aturan workflow, dicatat di sini supaya tidak
  terulang).
- Jangan mengotak-atik file hasil build / `target/` — itu
  artefak, bukan sumber.

### 13.1 Pelajaran proses — JANGAN PERNAH timpa file dengan `muse.write` default (26 Nov 2026)

Insiden: Build B (Explorer) menambahkan §20 ke file ini dengan
`muse.write` mode default (overwrite) — akibatnya seluruh isi
§§1–19 (1378 baris) hilang dan harus direkonstruksi. Aturan
ini MENGIKAT untuk semua pekerjaan berikutnya:

1. **Jangan pernah pakai `muse.write` default-overwrite pada
   file yang sudah ada.** Untuk menambah / mengganti isi,
   pakai `muse.edit` dengan anchor unik yang pendek, atau
   `muse.write` mode `append`.
2. **Sebelum menulis, baca dulu file target.** Pastikan tahu
   isinya dan anchor yang dipakai benar-benar unik.
3. **Setelah selesai, baca kembali file hasil dan hitung
   barisnya** — pastikan tidak ada bagian yang hilang.
4. Bila perlu menulis ulang file besar, bangun dulu di file
   baru, verifikasi, baru gabungkan dengan `muse.edit`.

## 14. Status Penerapan

- [x] Token + komponen (`ui/design.slint`): Design (semua token),
  Btn, Card, HSeparator, Chip, TextField, Toggle, NavTab,
  StatWidget, IconBtn.
- [x] HOME — grid 2×2 di atas token; fluid grid + `ui-scale`;
  sel sama besar (ukuran eksplisit); StatWidget mengikuti
  aturan §8 (garis aksen atas dua lapis; latar bisa dipilih
  via `widget-bg` — 4 varian; suffix rata bawah — posisi
  absolut, `y = val-size − suffix-size`; font nilai seragam —
  `val-size = root.width × 0.18`, suffix = 25%).
- [x] NavTab mengikuti isi (pill `preferred-width`); gaya
  aktif Trello (highlight + garis indikator absolut).
- [x] LOCKER dihapus dari nav (abeng, 26 Nov 13:50) — nav
  hanya HOME + BATCH.
- [x] Fase 3 — daftar kartu + detail (lihat §15).
- [x] BATCH v3 — sesuai `BATCH_DASHBOARD.md` (lihat §16).
- [x] Settings — overlay layar penuh, panel samping berkelompok lengkap 7 menu C#: General, Appearance, Account (Trello & Sheets), Extensions (Plugins), Script Manager (Radial 8 slot & Master scripts), Explorer/Paths, About (lihat §17).
- [x] Toolbox / Spreadsheet / Leaderboard (lihat §19) — launcher Modul DIHAPUS 26 Nov (tidak ada di C#).
- [x] Log Panel (sidebar kanan, Ctrl+L — lihat §18): tab EXPLORER / LOG / MASTER / DOC; tab EXPLORER = compact (path D:\#GAWENA + 5 baris, klik → buka folder itu di overlay Explorer) + tombol "⧉ Buka Window Baru" → overlay "EXPLORER" (disambung Build B, 26 Nov — lihat §20).
- [x] Explorer (Build B / LANGKAH 3, 26 Nov — ui/explorer.slint + ui/explorer-data.slint + src/main.rs, overlay "EXPLORER", lihat §20): tab (maks 4, pin badge 30px palet 8 warna), 5 layout, sort/group via dataset terurut, search rekursif (Rust) + kolom Lokasi, type-ahead, preview .txt/.docx, operasi file + undo maks 50 + Task Monitor, ctx menu + "BUAT MASTER" / "Kirim ke BATCH", Quick Access, klik-kanan latar = tutup overlay, Esc prioritas. Terverifikasi 1280×800 (Vertical, Thumbnail, search, ctx menu, Task Monitor) dan 520×600 (sidebar/preview sembunyi, toolbar scroll horizontal).
- [x] Fase 5 — Dialog (Exit "Sign Out of Session" — sejak 3 Des 2026 item 6 sebagai window OS terpisah + blur Windows, overlay lama jadi fallback; LAN Update manifest reader & dialog 380px, Splash BmaSlint responsif memakai design tokens, status loading → siap, progres selesai dan handoff setelah bootstrap aktual + tampilan minimum; tanpa tahapan/persen/log hardcode).
- [x] Radial Menu — Dibenahi total sesuai C#: Submenu TOOLBOX memuat 5 file skrip `_tb_*.jsx` asli (`_tb_C-REDAKSI.jsx`, `_tb_FOOTNOTE.jsx`, `_tb_IMAGE_SIZE.jsx`, `_tb_NOMORSATSET.jsx`, `_tb_SELEKSI_ALAM.jsx`), submenu SEND-* terhubung dinamis dengan tab DOC.
- [x] Log Panel & DOC — Tab redaksi DOC multi-tab (1, 2, tambah +, hapus x) + sinkronisasi state `doc_info.json`. Buffer log proses maks 1000 entri.
- [x] Font Inter / JetBrains Mono dibundel (PR #12, 30 Nov 2026):
  Inter 4.0 (Regular/Medium/SemiBold/Bold/ExtraBold) + JetBrains
  Mono 2.304 (Regular/Bold) di `assets/fonts/` + lisensi SIL OFL;
  bare `import` di `ui/design.slint` → tertanam di binary (Slint
  1.19). Bobot 300→400, 900→800 (terdekat).
- [ ] Tema terang — TODO (token terang belum ada di `Design`).

Riwayat yang dibatalkan (jangan dibangun ulang tanpa arahan
abeng): grafik batang 7 hari ("aneh banget"), daftar 3 item
("masa dibuat detail gitu"), hero number + blob aksen ("aneh").
Subtitle delta di StatWidget dihapus (pilihan abeng: opsi C,
gaya C# — suffix satuan, lihat §8).

### 14.1 Koreksi REA (laporan `~/workspace/rea-analysis/LAPORAN_REA_BMACHINE.md`)

Koreksi K1–K11 dari analisis REA atas binari v6.5.0 (sebagian
besar selisih awal adalah drift versi — binari v6.5.0 berumur
~3 bulan dari source kini). Status di port:

- **K1** — BATCH panel OUTPUT mendukung New Subfolder… /
  Delete folder (hapus dari disk) + input inline nama folder
  baru. **DITERAPKAN** (sebelum Build B): menu konteks OUTPUT
  = New Subfolder… / Delete / Copy Path / Copy Output Path
  (tanpa Replace); input inline `newfolder-*` di kedua panel.
- **K2** — Explorer harus punya Undo stack + cut payload
  terpisah. **DITERAPKAN 26 Nov (Build B)**: undo maks 50 + cut terpisah.
- **K3** — Explorer tab + pinned tab berwarna (persist). **DITERAPKAN 26 Nov (Build B)**: pin 30px/palet 8/Change Color/Rename, persistensi `Explorer_PinnedTabs` TIDAK ada (pin sesi saja).
- **K4** — Explorer ikon sistem + thumbnail + address bar
  editable + zoom ikon. **DITERAPKAN 26 Nov (Build B)**:
  thumbnail/address-bar/natural-sort ✓, ikon sistem + zoom Ctrl+roda TIDAK (lihat §20).
- **K5** — Settings berisi editor grup Radial Menu lengkap
  (grup / anggota incl. Toolbox, urutan + preview +
  snapshot-rollback / ikon) + Apply / Reset palet Appearance.
  TODO (Fase 5).
- **K6** — Radial Menu punya submenu luar + submenu Toolbox +
  buka-via-dwell. TODO (Fase 4).
- **K7** — Panel DOC multi-tab. TODO (Fase 5).
- **K8** — Folder AppData `BMachine.v2` → `BMachine`.
  Catatan (port belum memakai AppData — Fase 6).
- **K9–K10** — Trello Vault (kredensial di OS Credential
  Store) + LAN update adalah fitur baru C#. Bukan bagian
  mockup — Fase 6.
- **K11** — Jangan pernah menyamakan port dengan v6.5.0.
  Pengingat permanen.

## 15. Fase 3 — Daftar Kartu + Detail (Trello)

Navigasi widget — CARA KERJA ASLI C# [MENGIKAT — abeng, 26 Nov 18:47]:

- **Klik BADAN widget EDITING / REVISION / LATE** → tampilan
  Trello EMBEDDED (UnifiedTrelloView C#): daftar kategori itu
  dengan 3 tab **EDITING / REVISI / SUSULAN** di atasnya; tab
  sesuai widget yang diklik dalam keadaan aktif. Pindah tab =
  ganti daftar. Back → dashboard.
- **Klik TANDA PANAH (→) di widget EDITING / REVISION / LATE**
  → daftar kategori itu sebagai WINDOW terpisah (CardListWindow
  C#): panel mengambang di tengah + title bar + tombol tutup;
  klik baris → detail seperti Fase 3. Klik kanan di window /
  Esc = tutup window (kembali ke grid, bukan ke daftar).
- **Klik BADAN widget POINTS** → tampilan Leaderboard (overlay
  `"LEADERBOARD"`, Harian/Bulanan + 5 peringkat).
- **Klik TANDA PANAH (→) di widget POINTS** → window
  Spreadsheet BMachine (overlay `"SHEETS"`).
- Panah adalah TouchArea sendiri di `StatWidget`
  (`arrow-clicked()`); klik panah TIDAK memicu klik badan.
  Tampilan widget tidak berubah (dot + label + panah + angka +
  suffix, accent line, background doodle tetap).
- TIDAK ADA launcher "Modul" di port ini (dihapus 26 Nov —
  tidak ada layar Modul di C#; lihat §19): Toolbox dibuka
  langsung dari flyout profil; Spreadsheet dari panah POINTS;
  Leaderboard dari badan POINTS.

State di AppWindow (`ui/main.slint`):

- `list-category`: `""` = grid dashboard; `"EDITING"` /
  `"REVISION"` / `"LATE"` = daftar kategori itu (POINTS tidak
  lagi membuka daftar — badan POINTS → Leaderboard).
- `trello-window-cat`: `""` = tidak ada window Trello;
  `"EDITING"` / `"REVISION"` / `"LATE"` = window kategori itu
  terbuka (`overlay-view` `"TRELLO-WINDOW"`). Window TIDAK
  memakai `list-category` (supaya menutup window kembali ke
  grid). Judul/aksen window dari properti ini (`tw-accent`).
  WAJIB direset ke `""` saat window ditutup — SEMUA jalur
  tutup (klik-kanan/`×` via `on_close_window` Rust, Esc via
  handler Esc TRELLO-WINDOW): properti ini dipakai dua tempat
  kritis — (1) `list-*` derived (id/desc/label/dll) mendahulukan
  `trello-window-cat` atas `list-category`, (2) `spawn_trello_sync`
  menimpa `list-titles` embedded bila kategori sync cocok dengan
  salah satunya. Bila basi (window sudah tutup tapi cat masih
  terisi), daftar embedded "melompat" ke kartu kategori window
  tiap auto-refresh + detail menampilkan data kategori yang
  salah (tertangkap 28 Nov 2026: tab SUSULAN menampilkan 3 kartu
  EDITING).
- `editing-titles/subs/due`, `revision-titles/subs/due`,
  `late-titles/subs/due`: data daftar — SATU sumber (jangan
  duplikasi literal di tiap handler; pola sama seperti
  `kids-b-*` BATCH). Handler klik badan, tab, dan panah
  window semuanya mengisi `list-titles/subs/due` dari sini.
- `selected-card`: `""` = tidak ada detail; berisi judul kartu.
- `selected-index`: indeks kartu yang dipilih (untuk ambil
  sub / due di detail).
- `list-titles` / `list-subs` / `list-due`: tiga array sejajar
  (Slint tidak bisa append — ganti seluruh array sekaligus
  saat kategori dipilih).
- `list-accent`: warna aksen kategori yang sedang dibuka
  (EDITING biru, REVISION oranye, LATE merah, POINTS teal).
- `show-comments`: panel komentar di detail kartu (klik kanan
  di panel komentar menutup panel — C# CardDetailPanelHost;
  direset true tiap kartu dibuka).

### 15.0 Provider board — Trello asli / Trello kantor (27 Nov 2026)

Semua panggilan board terkumpul di SATU file `src/trello_api.rs`
(`TrelloApiService`, 5 endpoint: boards, lists, members/me, cards,
add comment — spesifikasi untuk tim kantor:
`~/workspace/your_files/spesifikasi-api-trello-kantor-untuk-bmachine.md`).
Pindah provider cukup ganti pengaturan di **Settings > Account >
Trello Integration**, tanpa rombak dan tanpa rebuild:

- **Base URL** — key DB `Trello.BaseUrl`, default
  `https://api.trello.com/1` (kosong = default; garis miring di
  akhir dibuang otomatis). **TIDAK tampil di UI** (PR #4, 30 Nov
  2026 — paritas C# yang juga tidak punya field Base URL di
  Settings; ganti Trello kantor cukup via BaseUrl + ApiKey/Token
  yang tersimpan). API Key / Token TIDAK di-rename
  (`Trello.ApiKey` / `Trello.Token` — DB lama tetap terbaca).
- **Tes koneksi** — tombol Connect yang sama memanggil
  `verify_connection` ke base URL yang dikonfigurasi; sukses →
  Base URL + Key + Token disimpan, sync langsung jalan ke server
  baru. Simpan pengaturan akun juga menyimpan Base URL.
  Berlaku langsung tanpa restart (aturan port).
- **Pemilih board/list (PR #4, 30 Nov 2026)** — kartu BOARD
  SYNCHRONIZATION paritas C# `SettingsView.axaml`: 5 baris
  (Editing / Revisi / Susulan / Target Move / Marketing ACC),
  label 140px + `AutoCompleteBox` board + list dari API
  (`GET /members/me/boards`, `GET /boards/{id}/lists` —
  `trello_api::TrelloApiService::fetch_boards` / `fetch_lists`,
  thread latar + cache Rust `TrelloPickerState`); field
  menampilkan NAMA, ID tersimpan ke DB saat dipilih (kunci
  `Trello.*BoardId` / `Trello.*ListId` TIDAK berubah); ganti
  board → list lama dikosongkan + list board baru dimuat. Filter
  ketik ada DI DALAM popup (`PopupListWindow`, contains tak peka
  huruf — `trello_api::matches_autocomplete_filter`), bukan di
  field (popup window merebut fokus keyboard). Bila belum
  tersambung → panel "Not Connected" ala C#; bila API gagal →
  status + toast jujur + tombol MUAT ULANG.
- **Link web kartu** — diambil dari `shortUrl` API
  (`editing/revision/late-urls` → `list-urls` → detail
  `card-url-override`); bila server tidak mengembalikan shortUrl,
  tombol buka-link di detail disembunyikan. Link kartu manual yang
  ditempel apa adanya dipertahankan domainnya; bila yang ditempel
  hanya ID polos, link dibangun dari origin base URL
  (`trello_api::web_url_for_card` — Trello asli → `trello.com`).
- Tombol **Get Key** hanya tampil bila base URL = Trello asli
  (Trello kantor key-nya dari server kantor sendiri).
- Checklist SUDAH API live (Des 2026, item 1b — lihat §15.2:
  GET checklists + PUT centang + POST duplikat + DELETE;
  badge DONE/TODO dari nama checklist, bukan mockup).
  Lampiran / label / webhook BELUM dipakai API live (masih
  mockup di UI) — Trello kantor versi pertama cukup
  menyediakan 5 endpoint di atas.

### 15.1 Daftar kartu

TANPA header besar nama list (dihapus 28 Nov 2026, abeng:
redundan — tab sudah menunjukkan list aktif). Di atas
daftar hanya bar status (di bawah) lalu bar tab NavTab
**EDITING / REVISI / SUSULAN** (tab aktif = kategori kini;
klik tab = ganti daftar; label tab memakai EDITING / REVISI /
SUSULAN — bukan nilai internal REVISION / LATE). Baris 48px (C#
EditingCardListView, diubah 26 Nov 19:20): checkbox seleksi
16px di kiri + NAMA kartu (13px, weight 700, elide — prioritas
utama) + badge checklist TODO/DONE di kanan (pill 62×22px, dot
+ label 9px Bold; warna persis BoolToColorConverter C# — DONE:
bg #173F2D, border #3FAF78, dot #45C98A, teks #9DE8C1; TODO:
bg transparan, border #46505C, dot #7B8794, teks #AAB4BF).
Badge = penanda apakah kartu punya checklist bernama
`#EDITING <nama user>` (C# `TrelloCard.IsChecklistDone` /
`HasEditingChecklist` — cocok nama, trim, tak peka huruf;
owner = DB `User.Name`, default "USER"). BUKAN "semua item
selesai": centang item tidak membalik badge; yang membalik
adalah duplikat checklist bernama itu (TODO→DONE) dan hapus
checklist itu (DONE→TODO). Badge dihitung saat sync
(`fetch_cards?checklists=all` → `trello_cards_done`) dan
dihitung ulang sesudah duplikat/hapus/muat checklist panel.
JANGAN dihilangkan.
Sub + due TIDAK tampil di baris (tetap ada di detail). Klik
checkbox = toggle seleksi (biru + ✓, tidak membuka detail);
klik baris → buka detail + toast. Klik kanan di daftar (area
kosong maupun baris, termasuk kotak checkbox 16px — TouchArea
checkbox men-grab press duluan, jadi perlu handler sendiri)
= kembali ke dashboard (§10.11).
Berlaku sama di daftar embedded dan window Trello (§15.3).
Bar status (C# UnifiedTrelloView Row 0/Row 3, ditambahkan 26 Nov
19:25 — abeng menandai yang hilang di screenshot): di ATAS tab,
dot status hijau (online) + teks "Dimuat N card" (12px Medium,
secondary; N = kartu tab aktif + kartu manual di EDITING) +
tombol + (ghost, HANYA di EDITING — Add Manual Cards) + tombol
Refresh (ghost, SvgIcon `icon: "refresh"` — glyph "↻" jadi tofu
di Windows, item 10 Des 2026; RefreshActiveListCommand —
memuat ulang daftar aktif, tombol redup 0.4 saat memuat, toast
"Trello di-refresh — N card dimuat"). Di C# embedded bar ini
aslinya ada di BAWAH (Row 3); di port ditaruh di atas sesuai
screenshot abeng. Bar ini hanya ada di daftar embedded —
CardListWindow C# tidak punya bar ini (di port, bar window ada
di dalam kolom kiri, lihat §15.3).
Daftar TETAP tampil (menyempit) saat detail maupun Add Manual
terbuka di kolom kanan — jangan sembunyikan daftar (bug 26 Nov:
`visible` daftar sempat mengecualikan `add-manual-open`).
Panel Add Manual Cards (C#): dibuka dari tombol + (EDITING
saja), header "Add Manual Cards" + subjudul + TextBox multi-
baris 200px (watermark https://trello.com/c/...) + tombol
"Import Cards" (primary, full width). Import: parse link per
baris (ID setelah /c/, nama dari slug — nama asli dari API
Trello di Fase 6), link duplikat dilewati, slot maks 5 di
mockup; toast "Ditambahkan N card manual[, M gagal.]"; panel
menutup otomatis. Kartu manual: baris 64px (nama + Url di bawah
nama — C# Url IsVisible=IsManual), badge TODO/DONE, detailnya
lihat §15.2 (chip tanggal "—", tanpa badge ID/Due, tombol
Unlink ganti Move — klik Unlink = hapus nyata via remove-manual,
toast "Kartu manual dihapus dari daftar."). Daftar
di-scroll via Flickable (C#: ScrollViewer) — 6 kartu + 1 manual
tidak muat di Card 1280×800.

Isi contoh (data nyata DMA dari Trello):

- **EDITING — 6 kartu**: "47276395_SDN RANCAIYUH 1_GUSFIARI"
  ("KELAS 2 · Pas Foto", due 28 Nov 2026),
  "48328499_SDN BANTAR KAMBING 03_YOGA" ("9 anak · 1 belum
  dikirim", 30 Nov 2026), "30816883_TK ISLAM ARAFAH 1024_NISSA"
  ("QC · Revisi", 1 Des 2026),
  "29332964_PAUD CAHAYA UMMAT 0724_NISSA" ("Revisi Alfan",
  2 Des 2026), "49109072_TK ISLAM AL GHIFARI_NISSA"
  ("Revisi Alfan", 3 Des 2026), "TK ASSALAM_FENTI"
  ("QC Alif", 4 Des 2026).
- **REVISION — 5 kartu**: "TK ASSALAM_FENTI",
  "PAUD HAUR WANGUN_FENTI", "PAUD AL FURQON_SURYA",
  "PAUD TUNAS BANGSA_SURYA", "RA ATS-TSABIT_SURYA"
  (subs "Revisi Alif / Alif / Surya / Riyan / Rahmah").
- **LATE — 3 kartu**: "PAUD TUNAS BANGSA GUNUNG PUTRI_SURYA"
  ("Telat 2 hari"), "RA ATS-TSABIT_SURYA" ("Telat 3 hari"),
  "SDN BANTAR KAMBING 03_YOGA" ("Telat 1 hari").
- **POINTS — tidak lagi membuka daftar Fase 3.** Badan widget
  POINTS → Leaderboard; panah widget POINTS → Spreadsheet
  (§15 awal). Daftar leaderboard 4 editor yang dulu di sini
  ("1. abeng" 1.280, "2. nissa" 980, "3. fenti" 760,
  "4. surya" 640) kini tampil di overlay Leaderboard (5
  peringkat: + yoga 520).

### 15.2 Detail kartu — TrelloDetailPanel (sama persis C#)

Komponen mandiri `ui/trello-detail.slint` (TrelloDetailPanel) —
satu komponen dipakai embedded (kolom kanan 400px, margin 20,
judul 24px) dan window (varian B: margin 24, judul 20px, bg
surface-elevated, lebar `tw-detail-w`). Ukuran C# tetap (tanpa
ui-scale): chip 11px SemiBold, badge meta 30px, tombol aksi 32px,
header sub-panel 18px SemiBold, label Description 13px SemiBold,
isi 12px.

Isi detail (C# CardDetailPanelHost): chip kategori + tanggal event
→ judul + × → meta WrapPanel (badge ID "ID: <DisplayId>" klik →
toast spreadsheet; badge Attachments "Attachments: 0"; badge Due;
ikon copy-link ⎘ + open-in-browser ↗ 30×30) → separator → baris
aksi: Comment (split button C# — segmen kiri "Comment" buka panel Comments INLINE di panel samping, segmen kanan segitiga solid 9×10 lebar 16px buka CommentWindow 400×600 window OS terpisah; state komentar dibagi dengan detail pembuka, Rust isi saat dibuka + tulis balik saat ditutup; tombol × in-content di header CommentWindow HANYA tampil saat chrome = headless (28 Nov 2026 — C# sepenuhnya frameless sehingga butuh tombol close pengganti di dalam konten; di port, saat window punya titlebar (custom / wrapped / native) hanya X titlebar yang tampil — X ganda "janggal" dihilangkan) + Checklist + Move (sembunyi bila manual)
+ Unlink (HANYA bila manual) → separator → label "Description" +
isi ("Edit pas foto sekolah — crop, centering kepala di guide,
logo terlihat."). Kartu manual: chip tanggal "—", tanpa badge ID /
Due, Unlink ganti Move. Kartu tanpa prefix (REVISI/LATE, TK
ASSALAM): tanpa badge ID. Badge Attachments selalu tampil ("0")
supaya panelnya terjangkau — C# menyembunyikannya bila 0 (Fase 6:
sembunyikan bila API mengembalikan 0).

Detail bisa di-scroll (28 Nov 2026, polish abeng): seluruh
detail dibungkus Flickable luar — judul 2–3 baris + deskripsi
panjang dari API sebelumnya terpotong di tepi bawah panel
tanpa bisa dibaca sisanya (deskripsi kartu EDITING 1 dari API
mock mencapai ujung "TEAM EVENT" yang tadinya tidak terlihat).
Roda mouse di luar area deskripsi menggulung seluruh detail;
deskripsi sendiri dibatasi 240px + scroll sendiri (ala C#),
jadi roda mouse di area deskripsi menggulung deskripsi dulu.
Deskripsi pendek tidak menyisakan ruang kosong (tinggi =
min(240px, isi)). Klik kanan latar detail tetap menutup ke
daftar (Flickable luar tidak memakan klik kanan).

Sub-panel menggantikan detail di kolom yang sama (header 18px
SemiBold + nama kartu 12px + ×; klik kanan sub-panel = kembali ke
detail): Comments (eye toggle ◉/○, 2 komentar mockup Alif 2 jam
lalu + Surya 5 jam lalu, tambah maks 3 komentar "abeng / baru
saja" via Enter / tombol →, quick-reply "Siap, diperbaiki." /
"Sudah dicek.", attach + → toast), Checklists — API NYATA
(Des 2026, item 1b): dimuat saat sub-panel dibuka (GET
/cards/{id}/checklists); per grup: nama + progres "n/m" +
tombol duplikat (copy, POST /checklists sebagai
"#EDITING <user>" — kartu jadi DONE) + tombol hapus ×
(DELETE /checklists/{id}); per item: checkbox + nama, klik =
PUT .../checkItem/{itemId}?state=complete|incomplete (centang
saja tidak membalik badge — aturan nama, lihat §15.1);
bila kartu belum punya checklist, tombol "BUAT CHECKLIST
#EDITING <user>" membuat checklist kosong bernama itu
(perpanjangan dari C# — C# tidak punya jalur buat-kosong);
tombol refresh checklist pakai SvgIcon; catatan "Memuat
checklist…" / "Checklist Trello tidak bisa dimuat (server
tidak mendukung)" bila GET di luar 5 endpoint spek kantor),
Move Card (Destination Board + Destination List, Confirm
Move validasi keduanya terisi → toast + kembali ke detail),
Attachments ("No attachments."). Komentar sudah API nyata
sejak trello2; Move/Attachments masih mockup.

Navigasi (tanpa tombol kembali — §10.11): klik kanan latar
detail = tutup ke daftar; klik kanan sub-panel = kembali ke
detail; × = tutup; Esc = sub-panel → detail → daftar (window:
sub-panel → detail → tutup window). Klik tab HOME / BATCH atau
StatWidget mereset `selected-card` + `detail-panel`. Detail
POINTS = rincian poin ("Minggu ini +120" / "Bulan ini +480" /
"Total 1.280"), bukan detail kartu.

Posisi baris aksi BERGANTUNG pada judul + meta row 2 (judul 2
baris / meta row 2 ada → baris aksi lebih rendah) — saat menguji
klik, ukur dulu posisi render tombolnya (jangan pakai satu
koordinat tetap untuk semua kartu). Pelajaran 26 Nov: tombol
sempat dikira rusak pada kartu berjudul pendek (TK ASSALAM, kartu
manual, REVISI) — ternyata koordinat klik pengujinya yang salah
(baris aksi kartu 1 baris ada di y~295, bukan y~360).

Des 2026, item 1c + 9 (batch feedback abeng 3 Des): panel
detail embedded bisa di-resize lewat handle 8px di celah
kirinya (drag kiri = melebar, clamp 320–650 ala C# + sisa
minimal 330px untuk daftar; lebar user di
`trello-detail-w-user`, sesi saja, tidak disimpan; handle
sembunyi saat single-view atau panel tertutup). Single-view
dashboard bila `content-width` < 680px (dulu lebar window
≤ 520px — kalah saat Log Panel terbuka: window 852px hanya
menyisakan ~528px untuk Trello; yang menentukan adalah ruang
tersedia, bukan lebar window). 680px = detail min 320 +
daftar min ~330 + celah 6 + padding 24. Di bawah itu klik
kartu menampilkan detail layar penuh (single view), di atas
itu panel samping seperti biasa.

#### Markdown deskripsi + komentar (28 Nov 2026)

Deskripsi kartu + isi komentar di-render Markdown ala Trello
asli (parser Rust `src/markdown.rs`, render Slint
`MarkdownView` di `ui/trello-detail.slint`): bold `**`,
italic `*`/`_`, bold-italic `***`, heading `#`–`###`, list
bullet `-`/`*`/`+` + numbered `N.`/`N)`, quote `> `, code
inline `` ` `` + blok fenced `` ``` ``, link `[teks](url)` +
URL telanjang (`www.` → `https://`, hanya http(s) — bisa
diklik, buka browser), mention `@nama` (chip, klik → toast
"Profil … belum tersedia (mockup — Fase 6)"). Editor:
toolbar `MdToolbar` (B, I, •, 1., Link, `</>`, @) + input
multi-line + pratinjau live saat mengetik; deskripsi lewat
tombol "Edit" kecil di label Description (Simpan/Batal) —
simpan ke `edited_descs` (Arc<Mutex<HashMap>>) yang menang
atas deskripsi API di `spawn_trello_sync` + refresh
berikutnya, lalu PUT ke API Trello (`PUT /cards/{id}?desc=...`
via `TrelloApiService::update_card_desc`, id asli `c.id` dari
model `editing-card-ids`/`revision-card-ids`/`late-card-ids`
yang sejajar display id — panel membaca `card-id` dari derived
`list-card-ids` / `card-api-ids` CardListWindow) di thread:
sukses toast "Deskripsi disimpan ke Trello" + hapus override
lokal; gagal (server tidak mendukung PUT / token tanpa tulis /
offline) → tulis override `Trello.DescOverride.<display-id>`
ke DB + toast "Tersimpan lokal — Trello tidak mendukung simpan
deskripsi" (jujur, tidak pura-pura tersimpan); override dimuat
kembali ke `edited_descs` saat startup (`keys_with_prefix`) dan
menang atas deskripsi API. Tanpa id API (model belum terisi)
→ simpan lokal saja + override + toast "Deskripsi disimpan
(lokal saja)"; komentar via toolbar + input multi-line di
sub-panel Comments / CommentWindow (Enter = baris baru,
kirim hanya tombol `→` / quick-reply). **Label kartu dari
API di-strip Markdown-nya saat sync** (`trello_label_plain`
→ `plain_first_line`) — chip label menampilkan teks polos,
bukan sintaks mentah seperti `**5 NOVEMBER 2026**`. Berlaku di SEMUA
tempat: detail embedded, detail CardListWindow, CommentWindow
— CardListWindow punya salinan `card-desc`/`card-ids`/
`card-urls`/`card-label1/2`/`card-atts` + callback
`parse-md`/`md-insert`/`save-desc` sendiri (diisi Rust saat
window dibuka dari model AppWindow kategori aktif). Subtitle
daftar kartu = `plain_first_line` (baris pertama deskripsi
tanpa sintaks Markdown — `#`, `**`, link, `@`, dsb. di-strip).
Komentar nyata dari API Trello (28 Nov 2026, polish ronde 2
item 4): buka sub-panel "comments" → Rust GET
`/cards/{id}/actions?filter=commentCard` (hanya `commentCard`,
author = nama lengkap, tanggal saja YYYY-MM-DD) di thread,
render di atas komentar sesi (struct Slint `ApiComment`);
gagal (404 — di luar 5 endpoint spek kantor — / offline) →
catatan "Komentar Trello tidak bisa dimuat (server tidak
mendukung)", komentar sesi tetap tampil. Kirim komentar →
slot lokal dulu (maks 3 sesi) + POST
`/cards/{id}/actions/comments` di thread: sukses toast
"Komentar terkirim ke Trello", gagal toast "Komentar tersimpan
lokal (Trello tidak mendukung)". Sama di CommentWindow
(`card-id` + `api-comments` diisi Rust saat dibuka; komentar
yang baru di-POST muncul lagi saat window dibuka ulang karena
GET mengembalikannya). Catatan: instans detail embedded +
overlay sama-sama memicu `load-comments` (sub-panel di-bind dua
arah di keduanya) — fetch idempotent, hasil sama, hanya 2×
request tiap buka panel.
Batasan Slint 1.19: callback biasa impure — `parse-md` harus
`pure callback` supaya bisa dipanggil dari binding/`for`;
`MdLine` di-flatten (maks 6 segmen/baris, baris lebih dari itu
dipecah jadi baris lanjutan); lebar wrap diestimasi dari
lebar font Inter (faktor aman 0,97; code monospace 0,60em;
bold ×1,05; CJK 1,0em). Posisi kursor setelah sisipan toolbar
tidak bisa diatur (TextInput tidak mengekspos setter kursor).

### 15.3 Window Trello (dari panah widget)

CardListWindow — OS window terpisah (`ui/windows.slint`,
dibuka panah widget EDITING / REVISION / LATE; 450×600 di
tengah layar). Titlebar kustom "Trello — EDITING (N Kartu)"
(custom/wrapped; native = titlebar OS; headless = tanpa
titlebar, drag via strip 28px teratas) + search bar + daftar
kategori itu (baris 48px, sama seperti §15.1 — nama + sub +
due di kanan, tanpa header besar nama list); klik baris →
detail §15.2 varian B (TrelloDetailPanel yang sama, sub-panel
berfungsi, Comment/▷ tetap terpisah). Catatan: daftar window
BELUM menampilkan kartu manual (hitung "N kartu" hanya kartu
biasa) — kartu manual hanya ada di daftar embedded; selaraskan
di Fase 6 (atau saat merapikan window).
KOREKSI 28 Nov 2026: overlay `overlay-view`
`"TRELLO-WINDOW"` di `ui/main.slint` adalah kode mati
(`overlay-view` tidak pernah diset ke `"TRELLO-WINDOW"` di
main.slint maupun main.rs) — jangan pakai sebagai acuan
tampilan window Trello.
Tutup window: tombol × titlebar (custom/wrapped/native).
Celah UX (28 Nov 2026, belum diperbaiki): di chrome headless
CardListWindow tidak punya tombol tutup yang terlihat dan
klik kanan di daftar tidak menutupnya.

Des 2026, item 1a/1c/1d/9 (batch feedback abeng 3 Des):
statusbar "Dimuat N card" + tombol +/Refresh TIDAK lagi
full-width di atas konten (dulu memotong atas panel detail) —
kini di dalam kolom kiri, di atas tab, sehingga panel detail
full-height dari bawah titlebar sampai bawah window; di
single-view saat detail dibuka, kolom kiri (termasuk bar)
sembunyi — detail layar penuh. Grip resize sudut kanan-bawah
DIHAPUS (strip 16px + dot + `grip-touch` + properti
resize-*); resize window tetap via tepi OS
(`resize-border-width: 8px`). Panel detail bisa di-resize
lewat handle 8px di antara daftar dan detail (drag kiri =
melebar, clamp 320–650 ala C# + sisa minimal 300px untuk
daftar; lebar user di `detail-w-user`, efektif di
`detail-w-eff`, diterapkan via min/max-width kolom detail;
sesi saja, tidak disimpan). Single-view bila lebar window
< 680px (dulu ≤ 520px): detail min 320 + daftar min ~280 +
spacing + padding — di bawah itu daftar ATAU detail penuh,
di atas itu split.

### 15.4 Auto-refresh interval (28 Nov 2026 — ala C# DashboardViewModel)

- **Bukan realtime** (keputusan abeng 28 Nov 00:30 — realtime
  bikin PC lag; bottleneck = network + rate limit API + redraw
  UI, bukan bahasa). Tidak ada webhook / push / server penerima
  publik. Yang ada: timer interval seperti C#.
- **Mekanisme (C#):** `DispatcherTimer` tick 1 detik,
  `SyncTrelloStats()` cek elapsed per list terhadap intervalnya
  (`Settings.Interval.Editing/Revision/Late`, default 60 detik);
  list yang jatuh tempo di-refresh, tick di-skip bila refresh
  list itu masih berjalan (`if (!IsRefreshing)`).
  **Port:** timer Slint 1 detik (`_trello_auto_timer`,
  `src/main.rs`) + state per list `TrelloSyncState`
  (`src/trello_api.rs`: `in_flight` per list +
  `last_sync` yang di-set saat fetch DIMULAI — jadi refresh
  manual ikut me-reset timer list itu). Hanya list yang jatuh
  tempo yang di-sync (yang lain dilewat dengan string kosong).
- **Interval:** satu nilai untuk ketiga list — field Settings >
  General "Interval refresh Trello", key DB baru
  `Trello.RefreshInterval` (Int), **default 60 detik**,
  **minimum 30 detik** (di bawah itu dijepit ke 30; tidak valid /
  kosong → 60). Field itu sebelumnya mati (default "30"
  hardcode di `.slint`, tidak tersimpan, toast "Disimpan"-nya
  bohong) — mulai run ini field hidup: tampilkan nilai DB,
  ketikan mengubah properti langsung (timer membaca properti
  tiap detik — ganti interval berlaku tanpa restart), simpan
  lewat tombol Simpan General (nilai clamp ditulis balik ke
  field). Override env `BMACHINE_TRELLO_INTERVAL_SECS` HANYA
  untuk tes (tanpa clamp) — di produksi tidak diset.
- **Tick diam-diam:** tidak ada toast tiap tick, tidak
  menyentuh `trello-refreshing` (timer `.slint` 600ms akan
  toast bila flag itu disentuh — hanya refresh manual yang
  menutup flag + toast "Trello di-refresh — N card dimuat").
  Sync hanya mengganti array model (sama seperti refresh
  manual): detail kartu yang terbuka + `selected-card` +
  seleksi tidak disentuh; status bar tetap "Dimuat N card".
- **Refresh manual (tombol ↻):** tetap jalan; list yang sedang
  di-fetch auto di-skip oleh manual (fetch yang berjalan
  mengirim data segar juga), dan list yang di-claim manual
  me-reset `last_sync`-nya — tidak ada double-fire tepat
  setelah refresh manual.

## 16. BATCH — Batch Master (v3)

Sesuai `BATCH_DASHBOARD.md` (dokumen abeng, 26 Nov 15:52 —
otoritatif) dan `BMACHINE_ALUR_APLIKASI.md` §7/§10. BATCH =
Batch Master: pasangan folder SOURCE (hasil foto / PILIHAN)
→ OUTPUT (ekspor siap cetak). **Alur kerja BATCH harus
benar-benar teliti — jangan sampai salah sedikit pun**
(arahan abeng 26 Nov 16:07). Tampilan boleh dirombak; alur
kerja tidak.

### 16.1 Struktur layar — DUA TAMPILAN (28 Nov 2026)

BATCH punya dua tampilan (satu `BatchView` bersama, dipakai
AppWindow embedded + BatchWindow terlepas):

1. **Daftar Folder Reguler (tampilan awal).** Satu kolom,
   sekolah-diutamakan: nama sekolah besar baris 1, bulan +
   marketing kecil redup baris 2 (contoh: `12_PAUD TERPADU NUR
   INDAH` / `02 Agustus 2026 · CIREBON (RANGGA)`); tanpa nomor
   urut. Baris 2 juga menampilkan angka isi file ("· N jpg",
   §16.2) bila cache sudah punya hitungan. **TABEL = fokus utama
   (1 Des 2026, abeng):** header setipis mungkin — satu baris:
   kotak cari paling menonjol (filter-as-you-type; daftar bisa 3203
   sekolah) + dropdown bulan kecil + tombol Refresh ↻ + aksi
   (Kelola… / ☰ Tugas / ⧉ Lepas); TIDAK ada baris path — root
   diatur di Settings → Paths, bukan di tampilan Forja. Klik satu
   kali baris sekolah = pilih sekolah itu dan pindah ke treeview.
   Rapi di 520px (satu kolom, nama kebaca penuh, tidak ada kolom
   kepotong).
2. **Treeview (SOURCE/OUTPUT sekolah terpilih).** Header SATU
   baris (29 Nov 13:25, abeng — dulu dua baris: baris 1 HANYA
   aksi rata kanan, baris 2 pemilih sekolah; grip ⋮⋮ + judul
   "Kaze" sudah DIHAPUS dari baris 1, 29 Nov 13:06 — nav sudah
   menunjukkan modul aktif): [Sekolah: dropdown direktori
   (working set = sekolah yang sudah dipilih dari Folder
   Reguler, max 20, terbaru dulu; ganti dropdown = ganti
   sekolah di treeview)] [‹ Daftar (kembali ke daftar Folder
   Reguler)] [☰ Tugas] [⧉ Lepas (tear-off via tombol, pola
   Daftar)]. Dropdown "Hitung" TIDAK lagi di baris ini —
   tiap panel punya Hitung sendiri di header kartunya
   (§16.2, abeng 29 Nov 14:02). Di bawahnya dua panel: SOURCE (kiri) dan OUTPUT
   (kanan). Di bawah panel: footer DUA BARIS (§16.6):
   baris 1 = Master + BUAT MASTER + KIRIM + Replace + Stop + ↻ + ×;
   baris 2 = strip chip script selebar penuh.

**Aturan header 36px (perbaikan 28 Nov 2026, laporan abeng
15:39 — tombol menggantung ~14px di bawah garis tengah
field):** SEMUA kontrol header daftar + treeview tingginya
36px, `scale: 1` (tidak ikut ui-scale), teks/glyph terpusat
vertikal — TextField cari, ComboBox bulan, ComboBox
working-set, ComboBox "Hitung:", Btn teks (Kelola… / ☰ Tugas / ⧉ Lepas / ‹ Daftar), IconBtn ↻.
(Grip ⋮⋮ + judul header sudah dihapus — Daftar 29 Nov 2026,
tree 29 Nov 13:06.) Diukur dari pixel di 1280×800, 960×640,
520px: field tepat 36px, garis tengah semua kontrol sejajar
(Δ ≤ 3px, sisa variasi bentuk glyph, mis. ⧉/g). ComboBox
tetap tanpa tinggi baris tetap — daftar pilihan yang terbuka
mendorong konten ke bawah (bukan overlay).

Responsif: header daftar membungkus ke dua baris hanya bila
content-width < 650px (`list-narrow` — 1 Des 2026, ambang lama
1000px membuat tombol turun di jendela 960px padahal sebaris masih
muat, dan baris 2 itu menelan ruang tabel); header treeview juga
membungkus ke dua baris bila < 650px (`tree-narrow` — baris 2 =
aksi ‹ Daftar / ☰ Tugas / ⧉ Lepas rata kanan, pola header Daftar
— 29 Nov 13:25); sempit hanya memendekkan teks indikator Master
footer ("✓/✗ Master"); semua tombol tetap terjangkau di 1280×800,
960×640, dan 520px (terbukti 28 Nov 2026 — dulu "+ Tambah
Folder" terpotong di 1280px, "Folder Reguler…" / "☰ Tugas" tak
terjangkau di 520px, footer ↻/× tak terjangkau di 960×640 /
1280×790).

Tinggi baris daftar = `preferred-height` VL dalam (eksplisit).
Tanpa ini, Flickable meregangkan VL konten ke tinggi viewport
dan Slint 1.19 membagi ruang ekstra ke semua baris sehingga
tiap baris jadi ~163px (defect 28 Nov 2026). Daftar juga
dibungkus `Rectangle { vertical-stretch: 1; clip: true; }`
(pola panel tree) — Flickable sebagai anak langsung layout
membuat konten tidak rata atas (daftar terdorong ke bawah).
Nama sekolah satu baris elide (bukan wrap): `wrap` membuat
Slint menghitung tinggi Text dari layout wrap yang salah.

### 16.2 Panel SOURCE — tree isi folder sekolah

SOURCE menampilkan **TREE isi folder sekolah yang dipilih**,
bukan daftar master. Level-1 = subfolder bernomor di dalam
folder sekolah ("1. PAS FOTO" / "2. FOTO10RP_FREE SEKOLAH_GRAIS" /
"3. SOUVENIR_FREE ID CARD" / "4. SOUVENIR_FREE KARTU PELAJA" —
dataset A, folder "27_SDN RANCAIYUH I"). Header RINGKAS (abeng
29 Nov 13:20 — font nama 11px, baris label 18px, tanpa jarak
antar-baris): "SOURCE 27_SDN RANCAIYUH I" + counter "N dipilih"
(nama panjang tetap wrap, tidak dipotong). "(pending)" TIDAK
lagi di header (abeng 29 Nov 13:21 — pending hanya untuk OUTPUT,
tampil di dalam card OUTPUT yang kosong).

- Baris folder 36px, baris anak 28px (BUKAN 26px — ambang Slint
  1.19.1, lihat §18.4), font 12px — TIDAK ikut ui-scale (tree padat
  seperti C#).
- **Angka isi file (28 Nov 2026, ide abeng 15:45; "⋯" DIGANTI
  ANGKA 29 Nov 14:01, abeng):** tiap baris folder menampilkan
  jumlah file rekursif di dalamnya, di kanan nama (12px tebal,
  warna sekunder — harus TERLIHAT JELAS, abeng 14:02); baris
  file tidak berangka. Folder yang tidak punya isi yang
  di-sort TIDAK menampilkan angka sama sekali (bukan "0").
  TOMBOL "⋯" PER BARIS DIHAPUS TOTAL (29 Nov 14:01) — diganti
  angka saja, bukan "2 ⋯". Extension yang dihitung diatur
  user lewat dropdown "Hitung:" DI HEADER KARTU TIAP PANEL
  (29 Nov 14:02, abeng — SOURCE dan OUTPUT punya Hitung
  sendiri-sendiri, isi kedua panel bisa beda jenis): jpg /
  png / psd / semua (default jpg); pilihan tiap panel
  disimpan di DB `Batch.FileCountExtensionSource` /
  `Batch.FileCountExtensionOutput` (fallback kunci lama
  `Batch.FileCountExtension`), berlaku langsung tanpa rescan.
  Hitungan daftar Folder Reguler ikut dari cache
  (`RegulerRow.counts`, `counts_v: 1`) dan tampil di baris 2
  ("· N jpg" / "· N file"); hitungan tree dihitung segar
  tiap push dari disk (`fill_file_counts`) sehingga ikut
  berubah saat file bertambah/hilang. "semua" = KOMBINASI
  jenis file dari Settings → General → "Jenis file yang
  dihitung" (toggle JPG/PNG/PSD, disimpan
  `Settings.Batch.CountExts`, default hanya jpg): bila 2+
  jenis ada isinya, tampil sebagai SUB-TEXT satu baris kecil
  di bawah nama folder ("2 jpg, 5 png", 11px/600/sekunder,
  baris jadi 50px); bila hanya 1 jenis ada isinya, tampil
  angka biasa; bila semua 0, tidak ada angka maupun sub-text.
  Baris "Hitung" di header kartu WAJIB baris sendiri (bukan
  sebaris label) — ComboBox kustom membuka daftar INLINE;
  baris height tetap membuat daftar meluber menumpuk tree dan
  klik item ditelan baris tree (defect 28 Nov 2026, terbukti
  ulang 29 Nov saat Hitung masih sebaris label).
- Chevron ▸/▾ (klik = expand/collapse, menampilkan 3 file
  contoh dari array `kids-N`, indent dengan ikon ▤).
- Klik nama = toggle multi-select (maks 3) + highlight
  accent-subtle + toast "Path disalin: …".
- Menu konteks (klik KANAN baris — tombol "⋯" per baris DIHAPUS
  29 Nov 14:01, abeng): New Subfolder… / Replace (Auto) /
  Replace (Manual) / Copy Path / **Delete — HAPUS DARI DISK**
  (toast "Dihapus dari disk: <nama>"; menghapus folder
  menomori ulang sisanya). Di panel OUTPUT, menu yang sama
  ditambah **Copy Output Path** (tanpa Replace) — menyalin
  path output baris itu. Delete dari disk — ini koreksi atas
  analisis lama yang salah bilang delete hanya menghapus
  dari daftar; Clear yang hanya mengosongkan daftar.
- **SELESAI 29 Nov 2026 (abeng 14:01):** tombol ⋯ di tiap baris
  tree SUDAH diganti angka isi file folder itu (sesuai
  "Hitung:" panelnya) — lihat bullet angka di atas. Menu
  konteks tetap ada lewat klik kanan.
- **"+ Tambah Folder" MENGGANTI seluruh SOURCE** (per
  `AddFolders()`): beralih antara dua dataset contoh — A
  "27_SDN RANCAIYUH I" ↔ B "28_SDN BANTAR KAMBING 03"
  (isi sendiri, mis. "1. PAS FOTO", "2. WISUDA",
  "3. ID CARD") — + toast "SOURCE diganti: …".

State (AppWindow): `src-name`, `src-folders` [string],
`kids-0..3` [string] (3 nama file per folder, "" = kosong),
`expanded-node` (string, "" = tidak ada), `selected-nodes`
[string] (multi-select, maks 3), `selected-source`,
`ctx-node` / `ctx-folder-idx` / `ctx-child-idx` /
`ctx-is-child` / `ctx-panel` ("SOURCE" | "OUTPUT").

### 16.3 Panel OUTPUT — tree sendiri, bukan cermin tampilan

OUTPUT punya **tree sendiri** (`out-folders` + `out-kids-0..3`,
expand state `expanded-out` — TIDAK dibagi dengan SOURCE).
Header RINGKAS (abeng 29 Nov 13:20, sama seperti SOURCE):
"OUTPUT 27_SDN RANCAIYUH I" (tanpa "(pending)" di header —
abeng 29 Nov 13:21). Isi: teks "(pending)" oranye + "Output akan
muncul di sini." selama output belum siap (pending = folder
output belum ada di disk; hilang setelah BUAT MASTER berhasil);
setelah BUAT MASTER berhasil, tree OUTPUT terisi (disalin dari
struktur SOURCE saat itu).
Dikosongkan kembali saat Clear. Klik panel = pilih folder
output.

Kenapa OUTPUT sama dengan SOURCE: BATCH bekerja berpasangan
SOURCE→OUTPUT — script membaca SOURCE, memakai template PSD
master, dan menulis hasilnya ke OUTPUT file demi file, sehingga
struktur OUTPUT berakhir identik dengan SOURCE (bukan karena
tampilannya disalin). "(pending)" berarti folder output belum
ada di disk; FileSystemWatcher mengisi tree begitu proses
membuatnya.

Menu konteks OUTPUT (K1 REA): New Subfolder… / Delete /
Copy Path / Copy Output Path (tanpa Replace). Input inline
nama subfolder baru (`newfolder-*`) tersedia di kedua panel.

### 16.4 Dua fase master

Indikator Master (● merah "Master: belum dibuat" / ● hijau
"Master: sudah dibuat") — di FOOTER dua baris (baris 1), di samping BUAT MASTER
(dipindah dari "Baris A" 29 Nov 2026, rombak layout tree; sempit:
teks pendek "✗/✓ Master"). Label "Manifest" diganti "Master"
29 Nov 13:19 (abeng — kata Manifest terlalu teknis buat user);
logika `has-manifest` + file manifest JSON TIDAK berubah. **TIDAK ADA tombol "▶ Fase 1"**
(dihapus 28 Nov 2026, per abeng 28 Nov 13:41 — fase 1 harus jalan
otomatis seperti C#). Fase 1 = chip `AUTO` di footer (§16.6) —
`buat_master.py` sebagai dispatcher (29 Nov 13:28, abeng:
default = AUTO, app deteksi jenis/kode folder lalu panggil
script yang cocok; klik chip script tertentu = paksa script
itu) — persis tombol footer C# (satu tombol per `.py` di
Scripts/Master); klik chip = `ExecuteMaster` → `buat_master.py`
→ `has-manifest = true`, template dibuka di Photoshop, edit +
SAVE. Tombol **"⧉ BUAT MASTER" — di FOOTER** (baris 1 bar aksi,
dipindah dari dalam panel OUTPUT 29 Nov 2026, rombak layout
tree) = duplikat (`buat_master_duplikat.py`). Tombol ▤
(placeholder Master File Browser) DIHAPUS dari tree — rumahnya
nanti di side panel / log panel sesuai rencana awal.

- Bila `has-manifest` false → toast error "Master belum dibuat
  — jalankan script buat_master dulu." dan tidak lanjut.
- Bila true → isi tree OUTPUT + set gate output-ready.
- Fase 2 sengaja manual ("agar tidak otomatis jadi kita tau
  kapan diproses") — jangan pernah mengotomasi ulang. C#
  default mode buat_master.py juga MANUAL (bukan --auto);
  Task Manager menampilkan "Menunggu save" + tombol
  "Lanjutkan" untuk follow-up "BUAT MASTER (duplikat)" (§16.9).

Catatan: indikator manifest TIDAK lagi direset saat sekolah
dibuka (ulang) — diperbaiki 28 Nov 2026: `add_folder_named`
kini mengisi `has_manifest` dari `manifest_exists()` saat
sekolah dibuka, jadi indikator mencerminkan file manifest di
disk (`manifest_<sha1(path)[:12]>.json` di
`<oke>/_bm_copy_edit/`). Perilaku lama (reset ke false walau
file ada) sudah dihapus.

### 16.5 Replace

Tombol "Replace" (secondary) — di FOOTER baris 1, di ujung kanan
(dipindah dari "Baris A" 29 Nov 2026, rombak layout tree): 0
terpilih → toast "Pilih folder dulu"; 1 → toast Replace
(replace.jsx) tunggal; >1 → toast "Multiple Replace: N folder
dipasangkan & dikirim sekaligus ke Photoshop". Menu konteks
"Replace (Auto)" juga memicu replace untuk node itu. Multi-select
via klik-toggle (Shift-click tidak diimplementasi — Slint tidak
mengekspos modifier key di TouchArea; toggle-click mencapai hasil
yang sama untuk mockup).

### 16.6 Footer — DUA BARIS (1 Des 2026)

Footer = DUA baris (Card 100px; 1 Des 2026 — dulu SATU baris:
tombol BUAT MASTER/KIRIM/REPLACE melebar sampai ~240px tiap
tombol karena lebar preferred Btn tidak terhitung (layout dalam
Btn `width: 100%`) dan mendesak strip chip script sampai hanya
"AP" yang mengintip; header tree pun sama: ‹ DAFTAR/TUGAS/LEPAS
tersebar jarak ~90px dan kolom cari menyusut ke ~190px).
Baris 1: indikator Master (● + "Master: sudah dibuat/belum dibuat";
sempit: "✓/✗ Master") + tombol ⧉ BUAT MASTER (§16.4, fase 2)
+ tombol → KIRIM (jalankan snap.bat sekolah aktif — SNAP PORTAL,
kirim folder output ke OKE BASE; abeng 29 Nov 13:52) +
tombol Replace (§16.5) + ■ Stop (hanya saat batch jalan) + Refresh
↻ IconBtn (scan ulang SOURCE & OUTPUT, toast) + Clear × merah
IconBtn (kosongkan SEMUA folder → kembali ke daftar Folder
Reguler; file tetap ada di disk). Baris 2: strip chip script
selebar penuh (scroll horizontal ala Master Creator bila melebihi
lebar). **Pelajaran: lebar tombol di header/footer Forja WAJIB
eksplisit** (BUAT MASTER 160px, KIRIM/REPLACE 110px, KELOLA 95px,
TUGAS/LEPAS/‹ DAFTAR 105–110px — label + padding 32px + ikon;
tombol di-inline, BUKAN komponen HorizontalLayout) — Btn tanpa
lebar eksplisit ikut melebar di layout dan menyebar; kolom
cari/dropdown (stretch) yang mengambil sisa ruang.
KIRIM hanya aktif bila `<output>/snap.bat` ada di disk
(`BatchState::snap_bat_path`, dicek tiap push ke UI; handler Rust
memverifikasi ulang sebelum menjalankan). Windows: `cmd /C call`
+ `current_dir` folder output — console TAMPIL (user melihat
progres SNAP PORTAL + pause saat error); `call` menjaga path
ber-spasi / ber-karakter khusus (&, kurung) tetap utuh, dan
`current_dir` menjaga `for /d %%D in (*)` di snap.bat mengiterasi
folder output yang benar. Linux: file .bat tidak bisa jalan —
klik menampilkan toast penjelasan ("snap.bat hanya bisa dijalankan
di Windows"), bukan crash; eksekusi .bat di Windows asli belum
dites (butuh PC).
Strip chip: `Flickable` horizontal (scroll bila chip melebihi
lebar; `content-width: chips-row.preferred-width` +
`chips-row width: self.preferred-width` — mengikat
`content-width` ke `width` baris menimbulkan binding loop).
Chip: **AUTO, manasik, wisuda, pasfoto, profesi** (dari
`scripts.json` + scan `Scripts/Master/*.py`, font 11px) —
**AUTO** = `buat_master.py` (dispatcher, selalu chip pertama
dan terpilih default, 29 Nov 13:28, abeng — highlight accent
saat terpilih, `batch-selected-script`; klik chip = pilih +
jalankan script itu; klik AUTO = jalankan dispatcher seperti
biasa; Task Monitor + alur duplikat tetap jalan di mode AUTO).
Satu komponen `BatchScriptChip` (label teks sekarang; properti
`glyph` kosong = teks, bila nanti diisi tampil ikon — abeng
13:06: tombol script nantinya jadi ikon; footer tidak perlu
dirombak saat itu). File berawalan `_` (helper),
`master_codes.py` (library aturan impor-saja — 29 Nov 13:28)
dan `enabled: false` tidak muncul; `buat_master_duplikat.py`
TIDAK di chip (duplikat) — tombolnya sendiri ada di footer
(§16.4). ↻/× dipasang tetap di ujung kanan (tanpa spacer
`Rectangle { horizontal-stretch: 1; }` sebelumnya — spacer
telanjang itu menelan/menolkan tombol sesudahnya, sehingga ↻/×
dan Replace tak terjangkau; yang stretch adalah strip chip
`Flickable`).

Klik tombol script = ExecuteMaster: toast menyatakan proses
**SEMUA** folder SOURCE (bukan hanya yang terpilih), lalu
OUTPUT terisi + toast "[SUCCESS] Batch Selesai.". Chip
`AUTO` = Fase 1 (§16.4) — tidak ada tombol Fase 1
terpisah.

**Kesenjangan vs ALUR §10 (terbuka):** urutan scripts.json
lengkap punya 11 entri (PROFESI, C-REDAKSI, MANASIK, PAS FOTO,
WISUDA, FOOTNOTE, BUCIN, OPEN PSD, BUKA EDIT PSD, BUAT MASTER,
DUPLIKAT PSD) — footer port saat ini hanya 5 script master
Python; C-REDAKSI / FOOTNOTE / BUCIN / OPEN PSD / BUKA EDIT
PSD belum ada di footer (ditanyakan ke abeng 26 Nov 16:04,
belum dijawab — jangan tanya ulang).

**Pelajaran Slint (28 Nov 2026):** `current-index` ComboBox
(working-set + bulan) WAJIB ikatan dua arah `<=>`, bukan satu
arah `:`. ComboBox menulis `current-index` sendiri saat user
memilih (daftar internal), sehingga binding satu arah putus;
saat Rust lalu memperbarui indeks (dan model diurut ulang —
sekolah terpilih naik ke depan working set), indeks internal
yang usang menunjuk item yang salah (dropdown menampilkan
PAUD padahal treeview sudah SDN-A). Perbaikan: `<=>` di ketiga
ComboBox BATCH (`ui/batch.slint`).

### 16.7 Master File Browser — DITUNDA

"Master file browser bertahap saja karena master file browser
itu ada di side panel log panel navigasi button" (abeng,
26 Nov 15:57). TIDAK dibangun di BATCH. Ikon ▤ di panel OUTPUT
hanya placeholder toast ("Master File Browser akan hadir di
side panel (bertahap)."). Lokasinya di side panel / Log Panel
(lihat §20.5).

### 16.8 Folder Reguler — daftar sebagai tampilan awal, cache + refresh inkremental, PILIHAN (28 Nov 2026)

Sumber: studi master_creator (`~/workspace/master-creator-study/`,
`open_folder_reguler_popup` + `_RegularScanWorker` + `_dir_manager_*`
+ `_resolve_pilihan_dir` dari bytecode master_creator.exe yang
abeng kirim langsung, dibaca dengan Python 3.13 + mc_dis_local.py).

**Dua tampilan (§16.1).** Tampilan awal = daftar Folder Reguler
langsung (bukan drop zone, bukan popup). Tabel sekolah (BULAN /
MARKETING / SEKOLAH) yang dulu di popup Kelola kini hidup di
tampilan daftar utama: filter ketik ("Cari nama sekolah…",
filter-as-you-type, substring case-insensitive atas nama sekolah
atau marketing) + dropdown bulan + tombol Refresh ↻. Klik satu
kali baris sekolah = jadikan SOURCE + pindah ke treeview (jalur
cepat, seperti pilih direktori di master_creator). **Root diatur
di Settings → Paths (1 Des 2026, abeng):** seksi "FORJA REGULER"
+ field "Folder Reguler" + BROWSE; kunci DB tetap
`Batch.FolderReguler.Active` (data lama kebaca). Ganti root →
dropdown Bulan + filter ikut reset, rescan, toast. Folder yang
bukan root (tidak berisi folder Bulan) DITOLAK + field kembali ke
root lama. Tombol "Pilih Folder" di header Daftar DIHAPUS
(1 Des 2026) beserta rantainya; folder dadakan di luar Folder
Reguler masuk lewat Explorer ("Kirim ke Forja").

- **Working set.** Sekolah yang sudah dipilih tersimpan sebagai
  working set (max 20, terbaru dulu, dedup path case-insensitive,
  persist DB `Batch.WorkingSet` JSON). Dropdown di atas treeview
  berisi working set ini; ganti dropdown = ganti sekolah di
  treeview. Tombol "‹ Daftar" kembali ke daftar (SOURCE
  dikosongkan, working set tetap). Dropdown header lama (seluruh
  direktori sebagai SOURCE) + "Jadikan Source" + klik ganda
  sudah DIHAPUS bersama popup tabel sekolah.
- **Kelola… = MANAJEMEN DIREKTORI saja.** Popup "Folder Reguler"
  kini hanya: daftar direktori tersimpan (nama + status berwarna
  + ikon kunci + ×), tombol "+ Tambah…", hint, tombol "Tutup".
  Tidak ada lagi tabel sekolah / filter / "Jadikan Source" di
  popup (pindah ke tampilan daftar). Tinggi popup mengikuti
  konten. Tutup popup: × / "Tutup" / klik di luar / klik kanan /
  Esc (Esc menutup popup Kelola dulu sebelum yang lain).
- **Status direktori** (`RegulerStatus`, prioritas tertinggi dulu):
  Hilang (path tidak ada) > Dipakai (root SOURCE sama/dibawahnya saat
  run aktif) > Terkunci > Siap / Kosong. Warna mengikuti token status
  (§22); dot hijau = Siap.
- **Kunci (work lock):** direktori terkunci tidak bisa dihapus (klik ×
  ditolak + toast); toggle lewat ikon gembok di baris; `locked`
  tersimpan di `Batch.FolderReguler` (JSON `[{path, locked,
  last_output}]`, migrasi otomatis dari format lama `Vec<String>`).
- **Konteks output per direktori (DIHAPUS 28 Nov 2026):** pemulihan
  `last_output` saat memilih direktori sebagai SOURCE sudah tidak
  ada — jalur itu ikut terhapus bersama dropdown header lama
  (seluruh direktori sebagai SOURCE). `last_output` masih tersimpan
  di JSON direktori tapi tidak lagi dibaca/dipulihkan.
- **Scan latar + CACHE + REFRESH INKREMENTAL.** Kenapa
  master_creator lambat tiap buka: `_refresh_scan` membuat
  `_RegularScanWorker` BARU yang scan ulang penuh dari nol (root →
  bulan → marketing → sekolah, `_subdirs_sorted` tiap level) +
  `_fill_table` membangun ulang 3203 baris; yang disimpan cuma
  pilihan bulan — hasil scan TIDAK pernah disimpan. Root-nya share
  jaringan (UNC `//delapanmataair/...`) jadi tiap listing direktori
  = satu round-trip SMB; ribuan round-trip = lama. Port
  mengatasinya:
  - (a) **Cache + tampil instan:** hasil scan terakhir disimpan di
    DB (`Batch.FolderReguler.Cache`, JSON: baris bulan/marketing/
    sekolah/path + fingerprint mtime tiap folder bulan + waktu
    scan). Buka BATCH → daftar langsung tampil dari cache, tanpa
    menunggu scan. Filter bulan + cari jalan di atas cache.
- **Lebar sempit (1 Des 2026):** di `list-narrow` (content-width
  < 650px) baris Daftar 46px (bukan 30px) + teks SEKOLAH
  `wrap: word-wrap` (maks 2 baris, elide hanya bila > 2 baris)
  supaya nama panjang tampil utuh di lebar minimum 520px
  (dulu "26_TK PUTRA AMANAH (SUSULAN)" meng-elide jadi
  "…(SU…"). Kolom BULAN/MARKETING TIDAK diperkecil (akan
  membuat kolom itu yang terpotong). Header "SEKOLAH" tetap
  satu baris; lebar tetap baris 30px + satu baris + elide.
- **Dobel-klik HANYA kolom SEKOLAH (1 Des 2026, abeng: "forja tree
  itu khusus sekolah bukan marketingnya"):** dobel-klik sel
  SEKOLAH = buka sekolah (masuk working set → treeview);
  dobel-klik sel BULAN / MARKETING tidak berbuat apa-apa.
  Klik-satu di mana saja di baris tetap menandai baris
  (`reguler-selected-idx`). Implementasi: TouchArea baris hanya
  `clicked` (tanpa `double-clicked`); sel SEKOLAH punya
  TouchArea sendiri (anak terakhir + geometri 100%) dengan
  `clicked` (tandai) + `double-clicked`
  (`batch-list-open-school`); hover baris =
  `list-row-touch.has-hover || school-touch.has-hover`.
  Wiring callback tidak berubah (`batch.slint:661` →
  `main.slint:2231/3445` → Rust `on_batch_list_open_school`).
  Jalur dobel-klik tree (Rust `batch_handle_double_click`,
  deteksi di `on_batch_row_clicked`) TIDAK kena — itu jalur
  tree SOURCE/OUTPUT, bukan Daftar.
- **Ganti root → seleksi baris di-reset (1 Des 2026):**
  `reguler-selected-idx` diangkat ke AppWindow (two-way ke
  BatchView + BatchWindow) dan di-set -1 di `apply_reguler_root`
  SEBELUM `sync_batch_window` — dulu idx bertahan melewati
  ganti root sehingga baris 0 tampak terpilih padahal dari
  root lama. Reset TIDAK di `push_reguler_to_ui_inner` (itu
  juga jalan saat scan inkremental + ganti jenis hitung —
  akan menghapus seleksi user yang sah).
  - (b) **Refresh inkremental di background:** sesudah tampil,
    worker latar membandingkan daftar + mtime folder bulan saja
    (murah, segelintir round-trip); hanya bulan yang mtime-nya
    berubah / baru / hilang yang di-scan ulang; baris baru/hilang
    diperbarui di tempat; selesai diam-diam, toast kecil hanya
    kalau ada perubahan (mis. "diperbarui: 2 sekolah baru").
    Jangan pakai FileSystemWatcher lewat SMB (event sering tidak
    sampai) — bandingkan mtime seperti watcher Explorer (polling
    2 detik) yang sudah ada di port. Fingerprint mtime dalam
    **nanodetik epoch** (detik gagal mendeteksi perubahan dalam
    satu detik yang sama). Cache lama (resolusi detik) memicu satu
    kali scan ulang semua bulan saat pertama dibaca kode baru
    (migrasi sekali jalan, lalu tersimpan nanodetik).
  - (c) **Tombol Refresh (↻)** tetap ada untuk paksa scan penuh.
  - Timer drain 250ms kini selalu mendorong hasil scan ke UI
    (dulu hanya bila popup Kelola terbuka).
- **Heuristik scan (TETAP, adaptasi layout C#):** anak folder bulan
  yang isinya HANYA subfolder (tanpa file) = kategori (mis.
  "1. PAS FOTO") dan turun satu level; yang berisi file = sekolah.
  **Pengecualian (28 Nov 2026, temuan verifikasi GUI):** folder
  yang punya anak bernama PILIHAN adalah SEKOLAH walau tanpa file
  langsung (tanpa NOTE.txt) — kategori berisi sekolah, bukan
  PILIHAN langsung; tanpa ini sekolah semacam itu salah terbaca
  sebagai kategori dan namanya jadi "PILIHAN" (kasus SDN-B).
  Marketing dibaca dari `NOTE.txt` di folder sekolah (baris
  `MARKETING:`). Bulan = nama folder bulan apa adanya ("07 Juli
  2026"). Scan worker master_creator TERBUKTI jalan 3 tingkat murni
  root → bulan → marketing → sekolah, TANPA filter nama (tiap
  subfolder kedalaman 3 = satu baris); bila satu bulan dipilih
  (`selected_month`), bulan lain dilewati seluruhnya; ada cek
  `isInterruptionRequested` tiap level (worker lama dibatalkan saat
  refresh baru); error → `failed_scan`. Port TIDAK mengubah walk
  scan-nya jadi 3 tingkat kaku — bentuk kategori + sekolah-langsung
  adalah adaptasi layout C#, dipertahankan.
- **Filter bulan:** dropdown berisi "Semua bulan" + bulan-bulan unik
  dari hasil scan (urut natural); pilihan tersimpan di
  `Batch.FolderReguler.Month` dan dipulihkan saat daftar dibuka.
  Perbaikan 28 Nov 2026 (defect ComboBox — lihat PERUBAHAN.md):
  daftar bulan kini mendorong tabel ke bawah saat terbuka (bukan
  menumpuknya), jadi item bisa diklik. Akar masalah: layout Slint
  TIDAK memakai binding `height` ComboBox untuk mengukur tinggi
  baris induk — baris tetap setinggi field, daftar hanya meluber
  visual dan klik item ditelan elemen di bawahnya (z-order).
  Perbaikan: `preferred-height` di komponen `ComboBox`
  (`ui/design.slint`) + hapus height tetap pada baris induk di
  header BATCH dan baris filter popup ini.
  **Update PR #3 (30 Nov 2026): dropdown bulan kini OVERLAY
  (window OS terpisah, `PopupListWindow`) — tidak lagi mendorong
  tabel. Push-down hanya tersisa di dropdown Hitung (sengaja,
  instruksi abeng 29 Nov).**
- **PILIHAN — urutan kandidat PERSIS dari bytecode
  `_resolve_pilihan_dir(path_sekolah)`** (berhenti di yang pertama
  ketemu; diterapkan saat sekolah dipilih):
  1. `pp = normpath(str(path_sekolah).strip())`; kosong / bukan dir
     → '' (missing).
  2. `base = basename(pp.rstrip('\\/'))`; bila
     `base.strip().upper() == 'PILIHAN'` → kembalikan `pp` apa adanya
     (path itu sendiri sudah folder PILIHAN).
  3. `cand = join(pp, 'PILIHAN')`; bila `isdir(cand)` → kembalikan
     `normpath(cand)`.
  4. Scan anak-anak `pp` satu-satu (`listdir`); yang namanya
     `.strip().upper() == 'PILIHAN'` DAN `is_dir` → `cand2 =
     join(pp, name)` → kembalikan `normpath(cand2)`. ('Pilihan' /
     'pilihan' huruf apa pun diterima di langkah ini, tapi langkah 3
     yang persis huruf besar dicek dulu.)
  5. Bila tidak ada → '' (missing; `_add_selected` melaporkannya,
     folder tidak ditambahkan).
  Semua kegagalan (basename/listdir) ditangkap Exception → '' /
  lanjut. Bila PILIHAN ada, jadikan itu SOURCE utama di treeview
  (header tetap nama sekolah, bukan "PILIHAN"; output diarahkan ke
  folder sekolah); bila tidak ada, pakai folder sekolah apa adanya
  dan jangan gagal.

### 16.9 Task Manager — panel Tugas (tahap 5, 28 Nov 2026)

Sumber: studi master_creator (`_position_task_panel`: panel Tasks
menempel di samping main window, mode floating).

- **Bentuk:** window OS TERPISAH ("Tugas — BATCH", 340×600), BUKAN
  dock dalam layout dan BUKAN log panel. Alasan: panel dalam-layout
  gagal total — header BATCH punya min-width efektif ~1080px sehingga
  panel dock kanan terdorong keluar layar (terbukti 28 Nov 2026: kartu
  SOURCE/OUTPUT menyusut saat auto-open tapi panel tetap tak terlihat).
- **Posisi (dock):** menempel di KANAN window utama + gap 8px logis,
  y sejajar atas window utama (`dock_task_panel_pos`, hasil physical
  px untuk `set_position`; clamp >= 0). Posisi dihitung ulang tiap
  kali panel dibuka / run baru dimulai. Di layar 1280px dengan window
  utama 1280px, panel jatuh di x=1288 (di luar layar) — itu benar
  secara rumus; untuk verifikasi panel digeser manual dengan
  `xdotool windowmove`.
- **Buka/tutup:** otomatis terbuka saat run dimulai; tombol "☰ Tugas"
  di header BATCH toggle buka/tutup; × di panel menutup (hide +
  bersihkan slot — buka-ulang selalu buat window BARU, karena reuse
  hide→show tidak andal; JANGAN tahan `borrow_mut()` melewati
  `push_tasks_to_panel` — panic "RefCell already mutably borrowed",
  ditemukan 28 Nov 2026).
- **Tema:** tiap window OS punya instance `Design` sendiri — token
  disalin eksplisit via `theme::sync_design_to_task` saat panel dibuka
  dan saat tema diterapkan/di-reset (pola `sync_design_to_bar`).
- **Satu tugas per run** (judul `script — <nama folder>` atau
  `script — N folder`, cap 8, terbaru dulu). Fase = tiap root SOURCE
  (✓ Done / ▶ Running / ✗ Failed / … Waiting / ○ Pending).
  Detail kartu: judul + label state, progress bar, teks fase, 3 baris
  log terakhir (live dari `batch_exec` via drain timer 200ms),
  follow-up ("Lanjutan: …" + tombol "Lanjutkan"), tombol "Batalkan"
  bila state Antre/Berjalan/Menunggu save.
- **State tugas:** Antre / Berjalan / Menunggu save / Selesai / Gagal /
  Dibatalkan. Fase 1 (`buat_master.py`) sukses → "Menunggu save"
  (barrier: menunggu semua save Photoshop sebelum lanjut) + follow-up
  "BUAT MASTER (duplikat)". "Lanjutkan" (atau tombol BUAT MASTER di
  panel OUTPUT) menjalankan Fase 2 (`buat_master_duplikat.py`, gate
  manifest sama). Fase 2 sukses → tugas Fase 1 ikut "Selesai"
  (fase "BUAT MASTER (duplikat)" ikut ✓); Fase 2 dibatalkan → tugas
  Fase 1 kembali "Menunggu save" + follow-up utuh (bisa diulang);
  Fase 2 gagal → tugas Fase 1 "Gagal". "Batalkan" pada tugas yang
  sedang berjalan = `handle.stop()` (bunuh tree proses, sama seperti
  tombol Stop); pada tugas antre/menunggu save = langsung "Dibatalkan"
  + follow-up dibersihkan (tugas batal tidak bisa dilanjutkan lagi).
- **Batasan stop (warisan tahap 3):** `stop_requested` hanya dicek
  ANTAR root — run satu root tidak bisa dihentikan di tengah root
  (selesai dulu baru berhenti). Batalkan tetap tercatat; efek
  penghentian terasa pada run multi-root.
- **Log panel TIDAK dihapus di tahap ini.** Cek dependensi 28 Nov 2026:
  log panel menampung 4 alat yang hanya bisa dijangkau lewatnya — LOG
  (process log + log run BATCH), EXPLORER (mini explorer), MASTER
  (daftar template PSD), DOC (tab redaksi). Entry point: flyout switch
  "Terminal", Ctrl+L (buka tab EXPLORER), arg `--log`, klik ganda file
  teks di BATCH (tab LOG), tombol nav Explorer (tab EXPLORER).
  Penghapusan diputuskan terpisah setelah panel Tugas terbukti.

### 16.10 Tear-off BATCH — lepas jadi window OS sendiri (28 Nov 2026)

Pola ini dipakai ulang Panel DOC nanti (window terpisah + forward
callback + sync dari AppWindow). Scope saat ini HANYA BATCH.

- **Batas jujur Slint:** Slint TIDAK punya OS drag-drop dan event
  pointer berhenti saat kursor keluar window — drag-out murni TIDAK
  mungkin. Yang jalan: grip `⋮⋮` di header BATCH (kursor grab);
  drag > 48px ke arah mana pun memicu `batch-tear-off(x, y)` dengan
  posisi pointer (logis, `absolute-position` + mouse); Rust
  menempatkan window baru supaya titlebar-nya mendarat di bawah
  pointer, lalu user melanjutkan dengan menarik titlebar window baru.
  Alternatif: tombol "⧉ Lepas" di baris Folder Reguler drop zone
  (lepas di tengah atas main window, `center_over_main(ui, 1100, 700)`).
  **Pemusatan tanpa geometri tersimpan (diperbaiki 28 Nov 2026):**
  window baru yang belum pernah ditampilkan melaporkan
  `size() == (0,0)`, sehingga `center_over_main(ui, 0, 0)`
  mendaratkan window di TITIK tengah layar (640,400) — bukan
  terpusat (90,50). `detach_batch_window`/`detach_doc_window`
  kini memakai ukuran deklarasi (1100×700 / 560×640) bila ukuran
  terukur 0. Grip/tombol disembunyikan di window terlepas (`show-tear-off: false`).
- **Satu komponen bersama, tanpa duplikasi:** `ui/batch.slint` —
  `export component BatchView` (header, tree SOURCE/OUTPUT, drop zone,
  Folder Reguler, footer script, popup manage reguler, ctx menu),
  dipakai AppWindow (embedded) DAN `BatchWindow`. Struct
  `BatchRow`/`RegulerDirRow`/`RegulerSchoolRow` + `BatchTreeRow`/
  `BatchCtxMenu` tinggal di sini supaya kedua window memakai tipe Rust
  hasil generate yang SAMA. `TaskRow` tetap di main.slint (dipakai
  TaskManagerWindow). `selected-master`, `task-rows`,
  `task-manager-open`, `batch-file-filter` adalah prop AppWindow yang
  TIDAK dipakai view BATCH — tidak masuk BatchView.
- **AppWindow sumber kebenaran tunggal.** Callback BatchWindow
  diteruskan ke handler AppWindow via `invoke_batch_*` hasil generate.
  Setelah tiap mutasi batch AppWindow, Rust menyalin SEMUA prop batch
  AppWindow → BatchWindow (`sync_batch_window`, ~30 prop). Popup manage
  Folder Reguler tinggal DI DALAM BatchView (jalan saat terlepas);
  handler Esc AppWindow untuk popup itu tetap jalan (prop two-way).
- **Dua handler membaca state UI lewat getter — diperbaiki dengan
  argumen dari .slint:** `batch-confirm-new-folder(string, string)` =
  (nama, panel) — handler Rust memakai argumen, bukan
  `ui.get_newfolder_name()/get_newfolder_panel()` (basi saat terlepas).
  `batch-reguler-load-selected` tetap membaca
  `ui.get_reguler_selected_row()` (AppWindow sumber kebenaran), tapi
  jalur klik-tunggal row memanggil sync supaya highlight popup di
  window terlepas ikut berubah.
- **Tutup → dock, window baru tiap lepas:** titlebar × memanggil
  `close-window()` → Rust hide + kosongkan cell + `batch-detached=false`.
  OS × (chrome native) ditangkap `slint::Window::on_close_requested`
  → `CloseRequestResponse::HideWindow` + dock yang sama. Re-detach
  selalu membuat window BARU (reuse hide→show tidak andal di Linux).
  Geometri tersimpan di DB kunci `"BatchWindow"` (pola
  `read_window_geometry`/`save_window_geometry` yang sudah ada).
  **Lepas → pindah → tutup → Lepas lagi = window kembali di posisi
  tersimpan, BUKAN terpusat** (diperbaiki 28 Nov 2026, pola
  `detach_doc_window` commit 87fbc76: bila geometri tersimpan ada,
  `detach_batch_window` tidak menimpa posisi — `ensure_batch_window`
  sudah menaruh window di posisi terakhir saat dock; pemusatan
  hanya bila belum ada geometri tersimpan).
  Placeholder saat terlepas: kartu tengah "BATCH sedang terbuka di
  window terpisah." + tombol "Kembalikan ke Dashboard" → `batch-dock()`.
  `ex-send-batch` saat terlepas tetap menambah folder (sync mendorongnya
  ke window terlepas); placeholder tetap tampil.
- **Chrome:** BatchWindow mengikuti chrome aktif via
  `push_chrome_to_batch` (cermin `push_chrome_to_sheet`) saat dibuat +
  via `sync_chrome_to_windows` saat setting berubah (terbukti live:
  ganti ke Headless → titlebar window terlepas ikut hilang). WARNA tema
  TIDAK tersinkron ke window sekunder (gap #13, sama seperti
  Spreadsheet/Toolbox/CardList) — BatchWindow tampil default gelap.
- **Ukuran:** BatchWindow 1100×700; `min-width` TIDAK dipakai (Slint
  menolak `width` + `min-width` bersamaan — pola ToolboxWindow).
  Konten rapi di lebar 520 (drop zone + tree terverifikasi).
- **Diketahui (layout BatchView lama, bukan tear-off):** header meluber
  (tombol "+ Tambah Folder" terpotong di 1280px; di 520px tombol
  "Folder Reguler…"/"☰ Tugas" tak terjangkau); footer ↻/×
  (refresh/clear) tidak terjangkau di 960×640 maupun 1280×790 karena
  konten lebih tinggi dari window. Di chrome headless, window terlepas
  tidak punya tombol tutup yang terlihat — dock lewat placeholder.

## 17. Settings

Settings BUKAN tab nav — dibuka via flyout profil (item
"Settings") dan/atau tombol gear / Ctrl+, (lihat §18).
Layar Settings sendiri dinilai bagus oleh abeng (panel samping
+ grup) — yang dikoreksi hanya cara membukanya.

### 17.1 Panel samping berkelompok

Pola panel samping (contoh yang dikirim abeng 26 Nov 16:54):
judul "Settings" + **search bar** di atas + **grup dengan
header kecil** + item ber-**ikon + label**, item terpilih
di-highlight. Grup di port (`ui/settings.slint`, 10 grup —
C# aslinya 7; Dynamic Island / Radial Menu / Profile grup
khusus port, abeng 28 Nov 11:04/11:05/11:07):
**General, Appearance, Profile, Account, Extensions,
Dynamic Island, Radial Menu, Script Manager, Paths, About**
— item-item BMachine sendiri di dalamnya (hanya polanya yang
diambil dari contoh, bukan item aplikasi lain).

**Panel konten rounded + sidebar ciut (abeng, 27 Nov 21:21):**
konten tiap grup duduk dalam panel rounded (`card-bg`, border
`separator` 1px, radius `radius-lg`, padding dalam 16px) — ref
`settings-rounded-content-ref.jpg`. Sidebar bisa diciutkan jadi
rail ikon 56px (dari 180px) via tombol "← Ciutkan" / "→" di bawah
sidebar (ref `settings-collapse-ref.jpg`); judul + search
disembunyikan saat ciut TAPI ruangnya tetap dicadangkan (tinggi
30+36+8px dipertahankan, `visible:false` tetap makan ruang di
Slint) supaya daftar nav TIDAK naik — posisi Y item nav sama
persis saat terbuka maupun ciut (abeng, 29 Nov 17:27; terverifikasi
ΔY = 0px); saat ciut ruang header diisi **icon gear** (klik →
sidebar mengembang) dan ruang search diisi **icon search saja**
(klik → sidebar mengembang + fokus ke kotak search, abeng 29 Nov
18:33); label grup
hilang (`if`, bukan `visible:false`), ikon terpusat, grup tetap
bisa dipilih dari rail;
nama grup tetap terlihat dari heading konten ("General" / "Paths"
ditambahkan — grup lain sudah punya heading). Pilihan tersimpan di
DB `Settings.SidebarCollapsed` (Bool, default false), live tanpa
restart, dimuat saat startup. Saat chrome `wrapped`, panel konten
dilewati (konten = panel window itu sendiri — anti double-wrap
§23) dan panel window mulai x=208 (terbuka) / x=84 (ciut).

**Kategori + jarak sidebar (abeng, 28 Nov 07:05) + sidebar polos
(abeng, 28 Nov 07:09, dikonfirmasi 07:11):** 10 grup dikelompokkan
ke 5 kategori — APLIKASI (General, Appearance), AKUN (Profile,
Account, Extensions), FITUR (Dynamic Island, Radial Menu),
SKRIP & FILE (Script Manager, Paths), INFO (About) —
label kategori kecil (11px/700, `text-muted`, huruf kapital) +
garis separator tipis antar kategori (ruang 17px: 8px jarak + 1px
garis + 8px jarak); label + separator ikut sembunyi bila kategori
kosong (filter search). Di rail ciut label hilang visualnya tapi
ruang 16px-nya tetap dicadangkan supaya item nav di bawahnya
tidak naik (abeng, 29 Nov 17:27), garis separator tetap tampil
sebagai pemisah ikon. Sidebar POLOS tanpa panel
sendiri di semua mode chrome — HANYA konten yang dapat panel
rounded (build 4f0696f salah memberi sidebar kartu rounded sendiri
sehingga tampil dua panel berdampingan; diperbaiki 28 Nov).

### 17.2 Appearance — kustomisasi penuh [MENGIKAT — abeng, 26 Nov 16:09]

Isi Settings bukan hanya yang "berguna", tapi **yang memang
memungkinkan user customize** (abeng, 26 Nov 16:11). Hapus
HANYA kata / label yang benar-benar tidak berguna DAN tidak
memberi kontrol. Bila ragu apakah sebuah opsi memberi kontrol
kustomisasi, masukkan saja.

Grup Appearance (referensi layout: halaman "Visual style"
aplikasi lain — diambil POLA layout-nya, bukan nilainya):

- **Color mode** ("Use light or dark colors, or follow your
  system setting") — 3 kartu preview visual (terang / gelap /
  ikut sistem); yang terpilih ber-border aksen.
- **Theme** ("Start with a preset, then adjust its colors and
  fonts") — dropdown preset (preset BMachine sendiri, bukan
  "ChatGPT").
- **Accent** ("Set the color for highlights and selected
  controls") — dropdown Custom + swatch warna + hex.
- **Background** ("Set the color behind app content") —
  swatch + hex.
- **Foreground** ("Choose the main text color") — swatch + hex.
- **Font** ("Set the font for menus and controls") — dropdown
  (aturan §1.2: hanya font keluarga weight lengkap; preview
  weight per font).
- **Latar widget** — pemilih gaya latar StatWidget
  (`widget-bg`: doodle / dots / impulse / none) — lihat §8.
- **Window chrome** — pilihan chrome window (`use-native-chrome`:
  boolean). Title bar kustom + tombol close/minimize/maximize
  terikat `visible: !use-native-chrome` (tampil saat chrome
  OFF / frameless, sembunyi saat ON); konten menyesuaikan
  title bar kustom ~40px. Mengubah chrome OS asli saat runtime
  butuh `set_decorations` via winit di `main.rs`, atau setting
  berlaku setelah restart. Settings bisa menawarkan beberapa
  gaya title bar (Native OS, Custom BMachine, varian).

State di `SettingsView` (`ui/settings.slint`): `color-mode`
("dark"), `theme-preset` ("BMachine Dark"), `accent-color`
(`#339CFF`) + `accent-hex`, `bg-color` (`#191919`) + `bg-hex`,
`fg-color` (`#FFFFFF`) + `fg-hex`, `font-choice` ("Inter"),
`chrome` ("custom"), `widget-bg` ("doodle").

**Polish alignment (26 Nov, permintaan abeng "rapihkan ... agar tidak
terlihat menclok-menclok")** — aturan yang diterapkan di semua layar:
SATU tinggi kontrol (Btn / TextField / ThemeRow / OptionChip = 36px;
NavTab / PanelTab = 32px); baris input sejajar kiri-kanan (field Nama
General 260px, penuh saat menumpuk; field hex 120px sama di Accent /
Background / Foreground (swatch 36px + dot 28px, baris 36px — garis
atas/bawah lurus, 26 Nov; saat menumpuk, konten <560px, field jadi
80px + jarak 2px + dot compact 24px supaya baris hex tetap muat di
konten 256px pada 520px — tinggi tetap 36px, garis tetap lurus); baris
hex tinggi eksplisit 36px); dot swatch terpilih ring
aksen (kelihatan di semua warna) + dot tak terpilih outline
`border-hover` (dot gelap tetap kelihatan); bar preview kartu "Ikut
sistem" dibatasi separuh terang supaya tidak menyeberang garis belah;
kartu Font tinggi responsif (140px di layar sempit) + contoh font
di-wrap; kotak preview responsif (220px, mengecil di 520px); konten
Flickable tiap grup punya `padding-bottom` (item terakhir tidak
menempel tepi bawah); grid launcher Modul dipusatkan vertikal
(launcher sudah DIHAPUS 26 Nov — lihat §19.1); path bar
Explorer seragam 36px (field search 140px + status disembunyikan saat
search di <700px — search terjangkau di 520px); baris file Explorer
ikon lebar tetap 14px (sejajar header Nama); Task Monitor / kartu tugas
diperbaiki dari meluber (TaskCard 100px, baris bawah 36px); context
menu Explorer tidak lagi meluber (item tersembunyi tinggi 0); flyout
profil dipusatkan + tinggi hug content; context menu BATCH hug content.
**Border-width selalu konstan** (hanya warna yang berubah saat
selected) — tidak ada elemen yang berubah ukuran saat diklik.
Terverifikasi visual 1280x800 + 520x600 (screenshot
`bmachine-slint-align-*.png` di `~/workspace/rust-gui-contoh/`).
Sisa (belum diperbaiki, perlu keputusan): baris `MasterRow` yang
terfilter di Log Panel meninggalkan celah 36px (`visible: false`
tetap memakan ruang) — perbaikannya butuh `height: 0` kondisional.

### 17.3 Grup lain

- **General**: Bahasa ("Indonesia"),
  Animasi startup, Kecepatan animasi statistik, Interval
  refresh Trello ("30"), Data (Export/Import database).
  **Baris Data butuh `min-width: 176px` pada kontrolnya
  (1 Des 2026):** tanpa lantai ini layout Slint hanya
  mengalokasikan ~108px untuk kontrol 2-baris di window
  960px — tombol EXPORT/IMPORT terjepit 42px (label
  terpotong) + tombol ">" hilang di tepi kartu (pra-ada;
  baris lain berkontrol 1-baris tidak kena). Di mode
  stacked (520px) kontrol full-width, tak berpengaruh.
  **Simpan langsung (1 Des 2026):** Bahasa, Animasi startup,
  dan Kecepatan animasi kini ditulis ke DB SAAT diubah
  (`save-general-live()` → `Settings.Language` /
  `Settings.StartupAnim` / `Settings.StatSpeed`) + dimuat saat
  startup — dulu ketiganya HANYA ditulis lewat tombol SIMPAN
  padahal toast-nya mengklaim "Disimpan:" (toggle Animasi
  startup bahkan tidak pernah dimuat — selalu tampil nyala).
  Tombol SIMPAN tetap menulis semuanya (pengaman).
  **PANEL SAMPING (1 Des 2026):** toggle "Tab Explorer di
  Panel Samping" — HANYA mengatur tab FILES panel
  (driver C#: `IsOutputExplorerVisible` →
  `PanelNavigationLayout`); widget dashboard port SELALU
  tampil (keputusan abeng 28 Nov 2026 di bawah tetap berlaku
  untuk widget-nya — yang dihapus dulu adalah toggle
  dashboard-nya, bukan kunci `Settings.Dash.Explorer` untuk
  tab panel; kunci itu kini dibaca/ditulis lagi HANYA untuk
  tab panel). **PINTASAN KEYBOARD (1 Des 2026):** seksi
  daftar pintasan yang memang ada di kode (lihat §10.7).
  Visibilitas dashboard DIHAPUS 28 Nov 2026 (abeng) — BATCH +
  Output Explorer selalu tampil; key DB `Settings.Dash.*` tidak
  lagi dibaca/ditulis port, tapi TIDAK dihapus dari database.
  (Koreksi 1 Des 2026: `Settings.Dash.Explorer` dibaca/ditulis
  LAGI — khusus tab FILES panel, lihat PANEL SAMPING di atas;
  BATCH/Locker tidak punya toggle karena tidak ada widgetnya.)
  (Smart Orb / Floating Widget DIHAPUS
  27 Nov 2026 — abeng: orb sudah dihapus penuh dari C# dan
  diganti radial menu, bukan orb lagi. Key DB lama
  `Settings.FloatingWidget` / `Settings.Orb.*` /
  `Configs.Widget.Position` tidak lagi dibaca/ditulis port,
  tapi TIDAK dihapus dari database.) "Nama user" PINDAH ke
  grup Profile dan "Shortcut menu" (rekam hotkey radial)
  PINDAH ke grup Radial Menu (28 Nov 2026 — jangan tumpuk
  semua di General/Appearance).
- **Account**: Trello Integration — API Key, Token, tombol
  Connect (= Tes koneksi); **Base URL TIDAK tampil di UI** (PR #4,
  30 Nov 2026 — paritas C#; `Trello.BaseUrl` tetap internal di
  kode + DB, default `https://api.trello.com/1`); Google
  Integration; Board Synchronization — 5 baris ala C# (label
  140px + AutoCompleteBox board + list dari API, bukan ketik ID;
  lihat §15.0 + §17.4). Lihat §15.0.
- **Explorer**: Default Explorer Path (`D:\#GAWENA`), View
  Mode ("Details"), Sort ("Name"), Group ("None"), Show
  hidden files, Show file extensions, Content zoom (75–200%).
- **Paths**: Local Output (`D:\#GAWENA`), OKE BASE, Photoshop
  Path, lalu master template per grup + ukuran — paritas C#
  `PathSettingsView.axaml` (PR abeng #5, 30 Nov 2026): **Profesi &
  Sporty** = Master Profesi 10RP (Biasa) / Master Profesi 8R /
  Master Sporty; **Manasik** = Master Manasik 10RP / 8R; **Wisuda**
  = Master Wisuda 10RP / 8R; **Pas Foto** = Master Pas Foto.
  Tersimpan ke kunci C# yang sama (`Configs.Master.Profesi`,
  `.Profesi8R`, `.Sporty`, `.Manasik10RP`, `.Manasik8R`,
  `.Wisuda10RP`, `.Wisuda8R`, `.PasFoto`); kunci port lama
  (`Paths.Manasik` = 10RP, dst.) hanya dibaca bila kunci C# kosong
  dan dihapus saat user menyimpan dari UI (migrasi — lihat
  `master_db_get`). Pemakaian ukuran saat buat master mengikuti C#
  `ExecuteMaster`: wisuda → (10RP, 8R); manasik → (10RP, 8R);
  profesi → (Profesi 10RP, Sporty, Profesi 8R); pasfoto → (PasFoto).
  Baris Photoshop Path punya tombol
  petir di samping BROWSE (port C# `FixPhotoshopWarningCommand`,
  29 Nov 2026): menulis `WarnRunningScripts 0` ke `PSUserConfig.txt`
  di tiap folder `Adobe Photoshop * Settings` supaya Photoshop tidak
  lagi menampilkan peringatan script saat JSX dijalankan (perlu restart
  Photoshop sekali); di Linux/macOS klik menampilkan toast jujur
  Windows-only. Fungsinya dijelaskan di `desc` baris itu (bukan
  tooltip — tooltip hanya untuk tombol ikon-saja, §22.2).
- **About**: versi + info aplikasi. Menampilkan "v" + versi port dari
  `Cargo.toml` (mis. v0.2.0) + "Port Rust/Slint" + asal C#. **Pembaruan
  (29 Nov 2026):** field "Folder update (LAN)" (TextField, lebar
  eksplisit 360px saat tidak menumpuk — tanpa ini field menciut 0px dan
  tak terlihat), toggle "Periksa update otomatis" (default aktif, simpan
  langsung ke DB), teks status, tombol PERIKSA UPDATE + SIMPAN. Cek:
  rilis GitHub `zhensmarks/mono` tag `bmachine-v*` dulu, fallback folder
  LAN (`manifest.json`) bila GitHub tidak menawarkan update / tidak
  terjangkau; dialog "PEMBARUAN TERSEDIA" bila ada versi baru. Kunci DB:
  `Update.Folder`, `Update.AutoCheck`. Updater HANYA menulis exe +
  skrip Python inti — Action JSX / radial menu / `scripts.json` / DB
  user tidak pernah di-overwrite (aturan abeng 29 Nov 10:00).

Setiap perubahan field menampilkan toast "Disimpan: …" —
untuk Bahasa / Animasi startup / Kecepatan animasi toast itu
BENAR (tersimpan langsung, 1 Des 2026); field lain tetap
disimpan lewat tombol SIMPAN grupnya.

### 17.4 Baris setting horizontal + wrap responsif (abeng, 28 Nov 09:57/09:59/10:01)

Keluhan abeng: daftar preset Theme 8 baris full-width boros;
baris setting label-di-atas + kontrol full-width di bawahnya aneh
(Nama User cuma nama pendek tapi textbox full-width, Bahasa
dropdown di bawah label). Aturan baru, mengikat di semua grup:

- **Komponen `SettingRow`** (`ui/settings.slint`, sesudah
  `FieldLabel`): label + subtext di KIRI, kontrol di KANAN
  secukupnya lebarnya. Kontrol ditulis SEKALI sebagai `@children`;
  lebarnya diatur di tiap pemakaian. Saat `stacked` — lebar konten
  `< 560px` (`property <bool> stacked: content-rect.width < 560px`)
  — kontrol pindah ke BAWAH label (wrap, memang diharapkan abeng).
  Di window 520 konten 288px (sidebar terbuka) / 412px (rail ciut)
  → menumpuk; di 800 konten 568px → horizontal; di 1280 konten
  1048px → horizontal.
- **Lebar kontrol saat lebar:** TextField Nama 260px, Bahasa 140px,
  filter ekstensi 140px, field path 420px, field Trello/Google
  420px, field hex 120px (80px saat menumpuk), chip secukupnya
  (lebar natural dari label), Toggle natural. Saat menumpuk semua
  field/dropdown jadi penuh lebar baris.
- **Theme jadi dropdown** (in-flow, pola sama seperti ComboBox
  `ui/design.slint` — BUKAN popup overlay): tertutup menampilkan
  nama preset aktif + 4 dot warna (accent, revision, bg, fg) +
  chevron-down; terbuka menampilkan daftar in-flow berisi 6 preset
  + Custom + tema user (tetap bisa dihapus ×). Pilih → handler
  `apply-theme-preset` / `apply-user-theme` yang sudah ada (live +
  tersimpan DB, tanpa perubahan Rust). Tinggi eksplisit **dan**
  `preferred-height` keduanya = `36px + (terbuka ? 4px + jumlah
  baris × 36px : 0px)` supaya layout induk mengukur benar (pelajaran
  defect dropdown bulan, commit c84d621).
- **Perbaikan 520px:** baris hex — field 80px, spacing 2px,
  `SwatchDot compact` 24px (total 248px, muat di konten 256px);
  `WidgetColorRow` saat menumpuk jadi 2 baris (dot+label+field di
  atas, 4 swatch di bawah), tinggi 76px; roda radial saat menumpuk
  — roda di atas (tengah) + 8 chip rincian penuh lebar di bawah
  (komponen `RadialWheelPreview` + `SlotChip`, dipakai di kedua
  layout supaya tidak duplikasi ~90 baris); Shortcut menu saat
  menumpuk — kotak + tombol menumpuk (kotak penuh, tombol penuh);
  Extensions saat menumpuk — header judul wrap + tombol di bawah,
  baris plugin nama di atas + tombol di bawah (tinggi baris 100px);
  judul card Account/Script Manager + 3 teks deskripsi Script
  Manager diberi `wrap: word-wrap` (judul panjang terpotong di
  520px); deret 3 tombol Script Manager menumpuk jadi 3 tombol
  penuh lebar; baris Worksheet/Kolom/Baris Account menumpuk jadi
  Worksheet penuh + Kolom/Baris berdampingan di bawah.
- **Yang dipertahankan sebagai blok penuh** (bukan baris setting):
  kartu preview Color mode (Terang/Gelap/Ikut sistem), kartu Font,
  blok Preview, roda radial, daftar Pet, baris multi-kolom Account
  (Worksheet/Kolom/Baris, Refresh intervals 4-kolom — sudah ringkas
  horizontal; Board sync BUKAN lagi 2-kolom: 5 baris ala C# — label
  140px + board + list, PR #4 30 Nov 2026).
- **Catatan Slint:** ternary `kondisi ? 100% : Npx` TIDAK bisa
  dikompilasi ("Cannot convert length to percent") — pakai
  `kondisi ? parent.width : Npx` (keduanya length). `parent.width`
  aman di sini: saat menumpuk lebar wrapper ditentukan layout luar
  (stretch 1), bukan oleh kontrol.
- **Penyerap ruang ekstra (28 Nov, dua tempat):** layout Slint
  membagi rata ruang ekstra ke SEMUA anak bila total stretch <= 0
  (tiap anak dianggap stretch 1 — `i-slint-core/layout.rs`),
  dan cross-axis default adalah `stretch`, dan `alignment` default
  layout adalah `Stretch`. Akibatnya (a) label `FieldLabel` yang
  barisnya lebih tinggi dari label (dropdown Theme terbuka, Paket
  ikon 2 baris chip + preview) membuat deskripsi melayang ke tengah
  baris; (b) grup yang kontennya lebih pendek dari viewport (Paths,
  Extensions, About) ikut direnggangkan ke tinggi penuh sehingga
  baris tersebar. Perbaikan: (a) `FieldLabel` diakhiri `Rectangle
  { vertical-stretch: 1; }` tak terlihat (tinggi natural 0) +
  `vertical-stretch: 0` di kedua `Text`-nya — penyerap mengambil
  semua slack di dalam label; (b) tiap layout konten grup memakai
  `alignment: start` supaya anak-anaknya tetap pada tinggi natural
  dan ruang ekstra dibiarkan kosong di bawah (penyerap di akhir
  konten grup sempat dicoba — TIDAK cukup untuk Extensions karena
  Card yang berisi `Rectangle` melaporkan stretch 1 sehingga ikut
  menyerap separuh slack; `alignment: start` mematikan distribusi
  itu di akar). (Percobaan `vertical-stretch: 0` saja TIDAK mempan
  karena aturan total <= 0 di atas; `vertical-alignment: top` saja
  juga tidak — yang meregang adalah kotaknya, bukan posisi teks di
  dalamnya. Mekanisme dibuktikan di scratch crate
  `~/tmp-childtest`.)
- **Prinsip umum (mengikat, abeng 28 Nov 10:01):** SEMUA view/window
  harus matang tampilannya dari ukuran kecil (520) sampai besar —
  verifikasi di lebar 1280 DAN 520.

### 17.5 Grup khusus per fitur (abeng, 28 Nov 11:04/11:05/11:07)

Jangan tumpuk semua setting di Appearance / General — setting
akan makin banyak (full customisasi), jadi tiap fitur besar
punya grup sendiri di sidebar, disusun per seksi ala OpenBot
("Dynamic Island": Behavior / Servers / Size). Aturan pindah:
kontrol PINDAH (bukan duplikat), key DB TETAP SAMA, semua tetap
live tanpa restart, pakai komponen `SettingRow` horizontal §17.4.

- **Profile** (kategori AKUN, ikon "user"; ikon Account
  berubah "user" → "grid" supaya tidak dobel): kartu preview
  avatar (lingkaran 44px + ikon user, nama) + baris "Nama user"
  (pindah dari General; `accepted` kini benar-benar menyimpan
  via `save-general-settings()` — dulu hanya toast, simpan
  sebenarnya lewat tombol Simpan General) + tombol Simpan
  sendiri. Avatar kustom (abeng, 29 Nov 2026): tombol
  "GANTI GAMBAR" (picker OS JPG/PNG) + "HAPUS GAMBAR" di kartu
  preview — file disalin ke folder data aplikasi
  (`<APPDATA>/BMachine/avatar.<ext>`), path salinan disimpan di
  DB `User.Avatar` = `custom:<path>` (konvensi C#); berlaku
  langsung tanpa tombol SIMPAN. Gambar tampil bulat di nav
  (ikut `nav-pill-radius`), flyout blob 88px, dan flyout
  profile-fill 48px; tanpa gambar → ikon generik / huruf
  pertama nama seperti sebelumnya. File bukan gambar / rusak →
  toast, tidak crash. Gambar besar tidak di-downscale saat
  salin (disalin apa adanya; Slint me-scale saat render).
- **Dynamic Island** (kategori FITUR, ikon "layers"): seksi
  Behavior (on/off Dynamic Island — Toggle terikat
  `dynamic-bar-visible` ↔ `app-dynamic-bar-visible`, on/off
  lewat callback `open-dynamic-bar()` / `hide-dynamic-bar()`
  yang sudah ada — Rust menyimpan
  `Settings.DynamicBar.Visible` + tampil/sembunyikan window
  bar; Mode Notch / Avatar Pet), Tampilan (Gaya mata
  Nusa/Baymax/Bulat), Suara (Suara maskot on/off, Pilih suara,
  Volume suara + Tes suara), Pet (ComboBox pet aktif + install
  + daftar PetRow). Semua kontrol Notch pindah dari Appearance
  (satu sumber kebenaran).
- **Radial Menu** (kategori FITUR, ikon "rotate-cw"): kartu
  RADIAL WHEEL SLOTS (pratinjau roda + 8 SlotChip) + kartu
  GAYA & SEGMEN RADIAL (Gaya radial Kaca/HUD/Flat, Jumlah
  segmen 2/3/4/5/6/8) + baris "Shortcut menu" (rekam hotkey
  global, pindah dari General). Semua kontrol radial pindah
  dari Script Manager (Script Manager kini hanya urusan
  scripts.json / Master).

Filter search sidebar (§17.1): kata kunci baru — Profile
("profile"/"profil"/"nama"/"avatar"/"user"), Dynamic Island
("dynamic"/"island"/"notch"/"pet"/"voice"/"suara"/"mata"),
Radial Menu ("radial"/"menu"); kata kunci "radial" dihapus
dari Script Manager.

## 18. Arsitektur Overlay & Navigasi

### 18.1 Overlay layar penuh

AppWindow memakai `overlay-view` (string): `""` = dashboard
tampil (pill nav terlihat); selain itu overlay tampil + pill
nav disembunyikan (seperti C#: MainWindow ContentControl
beralih dari DashboardView). Nilai: `""` | `"SETTINGS"` |
`"TOOLBOX"` | `"SHEETS"` | `"LEADERBOARD"` |
`"EXPLORER"` | `"TRELLO-WINDOW"`.

- **Settings** dibuka via flyout profil ("Settings") atau
  Ctrl+, — BUKAN tab nav.
- **Toolbox / Spreadsheet / Leaderboard** adalah overlay
  masing-masing (`"TOOLBOX"` / `"SHEETS"` / `"LEADERBOARD"`),
  kembali ke dashboard via tombol "← Kembali ke Dashboard"
  atau klik kanan (§10.11). TIDAK ADA launcher Modul
  (dihapus 26 Nov — tidak ada di C#; lihat §19).
- **Window Trello** overlay `"TRELLO-WINDOW"` (§15.3).
- **Explorer** overlay `"EXPLORER"` — lihat §18.2 dan §20.
- **Esc**: bila overlay Explorer → `explorer-view.esc-pressed()`
  (prioritas §20.6); bila overlay lain → tutup overlay; bila
  tidak ada overlay tapi flyout terbuka → tutup flyout.
- **Log Panel** (sidebar kanan, lebar 300px): konten utama
  menyusut (`content-width = root.width − 300px`) supaya tidak
  tertutup panel. Dibuka via saklar "Terminal" di flyout
  profil; ditutup via × di header panel. Ctrl+L membuka Log
  Panel dengan tab EXPLORER (§10.7). Log Panel disembunyikan
  saat overlay layar penuh terbuka.

### 18.2 Membuka Explorer

(a) Tab EXPLORER di Log Panel = mode compact (§3.3
`EXPLORER_SPEC.md`): path `D:\#GAWENA` + 5 baris, klik baris
membuka folder itu di overlay Explorer.

(b) window Explorer terpisah = overlay "EXPLORER" (Build B, selesai 26 Nov — lihat §20). Tombol "⧉ Buka Window Baru" dan klik baris di tab EXPLORER membuka folder itu di overlay Explorer; Log Panel disembunyikan saat overlay terbuka (overlay layar penuh seperti Settings).

### 18.3 Flyout profil

Tombol profil (ikon user-circle, tanpa label) di pill nav
membuka flyout 256px: username "abeng" (14 SemiBold), dot
hijau + greeting "Selamat datang kembali" (11), separator,
menu — item update (hanya bila ada pembaruan, dot aksen +
"Ada pembaruan v{0}"), "Toolbox", saklar Terminal (Log
Panel), "Laporkan Bug", "Settings" (Bold), "Log Out" (Bold,
merah), separator, footer "BMACHINE · v6.5.0" (9px).
Flyout TIDAK ikut `ui-scale` (hanya pill nav yang ikut).
Klik item → toast (mockup) kecuali Settings (buka overlay)
dan Terminal (buka Log Panel).

#### 18.3.1 Gaya flyout profil (28 Nov 2026 — keputusan abeng 27 Nov 21:03: polish dulu, sync BMachine bertahap nanti)

Pemilih gaya: Settings → Profile → "Gaya flyout profil"
(ComboBox Standar / Blob / Nav melebar / Isi profil).
Disimpan di DB `Settings.ProfileFlyoutStyle`
(`"standard" | "blob" | "nav-expand" | "profile-fill"`,
default `"standard"`; nilai tak dikenal/kosong → `standard`),
berlaku langsung tanpa restart, bertahan setelah restart.
Validasi di Rust `theme::valid_flyout_style` (case-insensitive,
unquote). Isi/menu SAMA di keempat gaya — hanya wadahnya yang
berbeda (komponen `FlyoutMenu` dipakai bersama: header nama +
sapaan, grup APLIKASI [Terminal, Dynamic Bar, Settings],
LAINNYA [Laporkan Bug, Log Out], footer versi + "Terbaru").

- **(a) Standar** — kartu 256px seperti di atas. Penjajaran
  terukur dari screenshot (28 Nov): Terminal ikon/label/toggle
  semua di tengah 227.5 (Δ0px); Dynamic Bar ikon 267.5, toggle
  267.5, label 269.0 (selisih 1.5px = artefak descender 'y');
  Settings 307.0/309.0/308.0 ('g' descender); dot sapaan 165.5
  vs teks 166.5 (Δ1px); footer 452.0/452.0; label grup Δ1px.
- **(b) Blob** (ref `radial-refs/10-flyout.jpg`) — wadah
  transparan 280px, 3 lingkaran `surface-elevated` bertumpuk
  (utama 380px di (-50,60), satelit 150px di (110,-10),
  satelit 160px di (-40, `parent.height-120`)); baris avatar
  88px (huruf pertama nama user, di atas aksen) + nama/sapaan;
  menu tetap baris lengkap (bukan 3 ikon seperti ref — ada 5
  item + 2 saklar). Geometri diukur dari screenshot: lingkaran
  utama 340px memotong baris footer ("Terbaru" di luar blob)
  dan satelit x 150px memotong nama user — diperbesar/digeser
  sampai nama + footer sepenuhnya di atas blob.
- **(c) Nav melebar** — pill nav itu sendiri melebar ke bawah:
  x = tepi kiri avatar, y = bawah avatar + 4px·scale, lebar =
  44px·scale + nav-gap + `pill-content.preferred-width`
  (±281px), bg/border token pill nav, overlay (tanpa reflow).
  Radius dibatasi `min(nav-pill-radius, 22px·scale)` — radius
  999px di panel ±350px jadi stadion yang memakan header
  (nama di luar panel) dan footer ("Terbaru" di luar panel).
  Tutup via klik-di-luar (TouchArea penangkap di bawah nav),
  klik-kanan (di baris/padding/toggle), Esc. Klik-kanan di
  baris HANYA menutup di gaya ini (`FlyoutMenu.close-on-right-click`;
  standar/blob/profile-fill tidak terpengaruh — terverifikasi:
  klik-kanan di standar tidak menutup). Pelajaran Slint:
  TouchArea baris menelan klik-kanan, jadi `FlyoutItem` +
  `Toggle` meneruskan `right-clicked` secara eksplisit.
- **(d) Isi profil** (ref `pet-refs/profile-theme-ref.jpg`) —
  kartu 256px; blok header diisi warna aksen profil
  (`Settings.Accent` / preset aktif) dengan avatar bulat 48px
  putih (huruf pertama warna aksen) + nama + sapaan putih
  (sapaan alpha 0.85); `clip: true` agar blok aksen mengikuti
  radius kartu. Blok aksen x 340-593, y 124-194 (71px);
  avatar 48px, tengah 158.5 vs blok teks ±160.5 (Δ2px =
  leading font, tampak seimbang).

Terverifikasi GUI 28 Nov (Xvfb :98, APPDATA terisolasi):
keempat gaya tampil; ganti gaya tersimpan + langsung berlaku;
semua item berfungsi (Terminal → panel samping, Dynamic Bar →
notch hilang/muncul, Settings → overlay, Laporkan Bug →
dialog, Log Out → konfirmasi); nav-expand tertutup via
klik-di-luar/klik-kanan/Esc; penjajaran sama di lebar 520px
dan 960px; gaya bertahan setelah restart. Celah kecil yang
sudah ada sebelumnya (bukan dari tugas ini): klik di celah
4px antar-baris flyout tembus ke widget di belakangnya.

### 18.4 Panel Samping — grup TAMBAHAN MASTER + DOKUMEN + Master Browser tree (28 Nov 2026, tree 30 Nov 2026)

- **Ciutkan jadi strip ikon + visibilitas tab (1 Des 2026,
  parity C#):** chevron › di kiri header = ciutkan (panel jadi
  strip 44px: hanya ikon tab 40px + chevron ‹ di atas + × di
  bawah; klik tab di strip = pilih tab + lebarkan lagi);
  resize handle sembunyi saat ciut; `content-width` memakai
  lebar efektif (44px saat ciut). State tersimpan di DB
  `Dashboard.LogPanelCollapsed` (baru), persisten sesudah
  restart. Tab mengikuti driver C# (`PanelNavigationLayout` —
  slot tersembunyi lebar 0): tab FILES hilang bila "Tab
  Explorer di Panel Samping" dimatikan di Settings → General
  (`Settings.Dash.Explorer`, default true); tab DOC hilang
  saat DOC terlepas jadi window (`show-doc-tab:
  !doc-detached`); MASTER selalu tampil. Bila tab aktif jadi
  tersembunyi, fallback: DOC terlepas → EXPLORER (bila
  tampil) / MASTER; FILES dimatikan → MASTER (di Rust,
  `detach_doc_window` + `on_dash_explorer_changed`).
  Perhatian: "chevron expand/collapse + compact 40" di C#
  BUKAN collapse panel (chevron itu template TreeViewItem,
  "40" = lebar tombol nav) — strip ikon adalah desain baru
  sesuai brief, jangan klaim "sama persis C#".
- **Tab FILES: sidebar Quick Access (1 Des 2026, abeng:
  "harusnya di files panel samping tuh harusnya tampil dong
  sidebar tersebut", contoh = Explorer penuh):** tab FILES kini
  punya sidebar kiri Quick Access 104px (judul "QUICK ACCESS",
  maks 8 baris 28px: ikon + label elide, klik = navigasi
  daftar file panel, × saat hover = hapus pin; roda gigi
  ikon-saja (tanpa label) yang selalu menempel di bawah
  sidebar = buka Pengaturan Explorer) — pola yang sama dengan
  sidebar Explorer penuh
  (`ui/explorer.slint` ~2048). Data SATU sumber dengan
  Explorer penuh (AppWindow `ex-qa-*`, didorong Rust dari
  `Configs.Explorer.QuickAccess`); tambah/hapus di satu
  tempat tercermin di tempat lain; tanpa Rust baru (panel
  mengikat satu arah dari AppWindow). **Ambang lebar:** sidebar
  HANYA tampil bila lebar panel >= 380px (`show-qa-sidebar`):
  di 288px default, sidebar 104px akan menelan kolom nama
  daftar file (nama tinggal ~0px — terukur: kolom tetap
  ExplorerRow 176px vs file area ~152px); bila panel
  dipersempit, sidebar hilang dan daftar file kembali selebar
  penuh. Konsekuensi jujur: di lebar default 288px sidebar
  TIDAK terlihat — muncul sesudah panel dilebarkan (>= 380px)
  via handle drag (lebar tersimpan `Dashboard.LogPanelWidth`).
  C# memang menanam OutputExplorerView utuh di tab FILES
  (sidebar lebar 25% panel, maks 160px, min 32px) — port
  memakai ambang tampil/sembunyi karena baris file panel
  (size 56px + date 76px) lebih lebar daripada baris C#.
  **Roda gigi ikon-saja + bawah (1 Des 2026, abeng):** tombol
  "EXPLORER" berlabel diganti `IconBtn` roda gigi 32px tanpa
  teks, di KEDUA tempat (sidebar panel + sidebar Explorer
  penuh); stretch dipindah ke ATAS tombol supaya roda gigi
  selalu menempel bawah sidebar — tidak peduli daftar QA
  pendek/panjang. Fungsi tetap (buka Pengaturan Explorer);
  isi overlay settings tidak diubah. C#: tidak ada tombol
  settings di sidebar — settings dibuka lewat
  `OpenSettings_Click` (`OutputExplorerView.axaml.cs:188`,
  jendela `ExplorerSettingsWindow` terpisah).
  **Footer tab FILES tanpa tombol (1 Des 2026, abeng):**
  "KIRIM KE FORJA" + "Buka Window Baru" dihapus dari panel —
  di C# panel tidak punya keduanya (`LogPanelSidebar.axaml` /
  `OutputExplorerView.axaml` tidak ada tombol Kirim); kirim
  tetap lewat toolbar Explorer penuh, window baru lewat
  Ctrl+N (global, keys-scope `ui/main.slint` — parity C#
  `ShortcutNewWindowGesture`; rute keyboard = callback
  `open-explorer` panel; bila overlay EXPLORER sudah terbuka
  Ctrl+N tidak berbuat apa-apa — port satu window). Ctrl+T
  tetap tab baru (duplikat lama Ctrl+N = tab baru dihapus
  dari `ui/explorer.slint`).
- **Ikon arah ASLI, jangan rotasi (1 Des 2026):**
  `transform-rotation: 180deg` di Slint ternyata TIDAK
  memutar glyph (terbukti GUI: chevron strip tetap ›,
  tombol Up panel tetap ⌄, Back/Up Explorer tetap ›/⌄ —
  baik rotasi di SvgIcon langsung maupun di wrapper
  Rectangle). Registry kini punya `chevron-left` (indeks 69)
  + `chevron-up` (indeks 70) — cerminan path `chevron-right`
  / `chevron-down` di paket Hairline (default) + Lucide
  (fallback); paket lain ikut fallback Lucide (konvensi yang
  sudah ada — mis. hexagon di heroicons). Semua flip-ikon
  180° dihapus (strip, Up panel, Back/Up Explorer) dan
  diganti nama ikon asli. Aturan: butuh arah lain → tambah
  ikon ke registry, JANGAN rotasi.
- Tab MASTER — HANYA tree (keputusan abeng 30 Nov 2026 15:30, PR #7):
  editor TAMBAHAN MASTER DICOPOT dari tab ini ("untuk tab master
  harusnya langsung tidak ada path tambah disitu, berantakan dong.
  harusnya kan untuk menyimpan path dan edit nama edit icon di setting
  bukan disitu") — kartu PR #6 (tombol + TAMBAH, Edit Link, kotak Ikon
  Root, Warna Root, Reset, pensil, trash) + header "TAMBAHAN MASTER" +
  header "TEMPLATE MASTER" DIHAPUS dari ui/logpanel.slint. Tab kini
  HANYA: search di atas, tree di tengah, bar TARGET + refresh di bawah
  — sama seperti gambar abeng (C# Master Browser). Tree tetap
  menampilkan semua root (tambahan master + template master) dengan
  ikon + warna root dari DB. Backend TIDAK dihapus: src/master_tree.rs,
  DB Paths.AdditionalMaster, handler am-* dan komponen MasterExtraRow
  tetap ada (dead code sementara) untuk dipakai lagi oleh editor
  Settings → Paths (PR susulan terpisah — JANGAN dibangun dalam PR ini).
  Bentuk kartu lama (62px tertutup / 218px terbuka, tap buka/tutup
  kotak penampilan, drag-only reorder pitch 74px, 13 ikon + 8 dot palet
  + Reset) tetap didokumentasikan di entri PERUBAHAN.md PR #6
  30 Nov 2026 — itu spek editor Settings nanti.
- Editor TAMBAHAN MASTER di Settings → Paths (PR susulan #6, 30 Nov
  2026): seksi TAMBAHAN MASTER di akhir grup PATHS (setelah "Master Pas
  Foto"), judul + desc C# + loop `MasterExtraRow` (baru
  `ui/master_extra.slint`, diekstrak dari logpanel) + tombol "Tambah
  Folder Master". Kartu: baris 1 dot + ikon 15px + nama + pensil +
  "Edit Link" + browse + trash merah; baris 2 path (klik = edit
  inline); kotak penampilan 100px: "Ikon Root" 13 ikon C# + "Warna
  Root" field hex bebas + swatch + 8 dot preset + Reset; kartu terbuka
  164px / tertutup 62px. **"Warna Root" = ColorPicker bebas ala C#**
  (`PathSettingsView.axaml:164`): field hex bebas adalah pemilih
  utamanya, 8 dot hanya preset; `am-set-color-hex` menolak hex tidak
  valid dengan toast. `init` WAJIB untuk nilai awal turunan repush:
  repush Rust dengan ModelRc baru membuat ulang baris `for` — handler
  `changed` tidak jalan untuk nilai awal instance baru, jadi
  `hex-draft` diisi di `init` (`root.hex-draft = root.color-hex;`).
  **Drag reorder di dalam Flickable:** Flickable merebut drag vertikal
  (konten scroll, kartu ikut pointer, target drop tak pernah berubah)
  dan menonaktifkannya di tengah gesture membatalkan gesture
  (`cancel` mematikan drag). Aturan: `sv-paths.interactive:
  root.am-press-idx < 0;` — Flickable nonaktif sejak TEKAN pada kartu,
  bukan sejak drag aktif; scroll halaman tetap bisa dari area lain.
  Edit di Settings berlaku LANGSUNG ke tree panel (repush yang sama)
  tanpa restart; urutan tree mengikuti urutan kartu.
- Tab MASTER — Master Browser tree (C# `BatchVM.MasterNodes`, 30 Nov
  2026, komplain abeng 30 Nov 03:47): root = tiap path tambahan +
  path master utama (`Configs.Master.LastTemplatePath`, tanpa
  warna/ikon kustom → nama folder + warna/ikon default). Baris folder
  36px / file **28px** (BUKAN 26px — TERBUKTI GUI
  30 Nov 2026: baris file 26px TIDAK menerima klik/hover di Slint
  1.19.1, 28px ke atas jalan; ambang persis di (26, 28], penyebab di
  dalam Slint belum dipastikan — jangan "dirapikan" kembali ke 26px
  tanpa tes klik ulang; `BatchTreeRow` tree Forja juga sudah 28px
  sejak commit ini, klik file-nya terverifikasi jalan). root: dot
  + nama tebal berwarna; subfolder: chevron ▸/▾ + nama tebal; file
  `.psd`/`.psb`: ikon ▤ + nama biasa. Anak dimuat LAZY saat node
  di-expand (C# `ScanDirectory`: subfolder dulu lalu file `.psd`/`.psb`,
  natural sort, sembunyikan nama tersembunyi). Filter dari search:
  node yang namanya cocok → anak dimuat tanpa filter; yang tidak cocok
  → anak dimuat terfilter (rekursif, C# `childFilter`). Klik = pilih;
  klik ganda folder = expand/collapse; klik ganda file = salin ke
  folder output Forja aktif (auto-rename `nama (n).ext` bila bentrok,
  toast hasil; tanpa root Forja → toast minta buka folder sekolah
  dulu). **Chevron WAJIB bisa diklik (PR #7, bug dari tes PC 30 Nov):**
  `chev-touch` TouchArea di `MasterTreeRow` HARUS punya geometri
  eksplisit (`x: 0; y: 0; width: 100%; height: 100%`) — tanpa itu
  TouchArea = 0×0 dan klik tidak pernah sampai (Slint 1.19.1:
  `input_event_filter_before_children` hanya dipanggil bila titik di
  dalam geometri item; dispatch top-down, child yang grab menghentikan
  traversal — parent `clicked` TIDAK ikut menembak; jadi chevron
  ber-geometri yang benar menang atas row-touch). **Search debounce
  350ms ala C#** (`OnMasterSearchTextChanged` + DispatcherTimer 350ms):
  Timer Slint WAJIB dideklarasi `running: false` + `self.running =
  false;` di `triggered` (single-shot) — default Timer Slint adalah
  `running: true` (selalu jalan, berulang): tanpa ini timer menembak
  `am-search-changed()` tiap 350ms tanpa henti → `repush_panel_extra`
  → rebuild tree → keadaan expand hilang (ini yang membuat klik chevron
  30 Nov tampak tidak meng-expand padahal handler `mb-toggle-expand`
  menembak). **Bar TARGET + refresh (PR #7):** footer di bawah tab
  MASTER, di LUAR Flickable (tidak ikut scroll): dot 6px + "TARGET:" +
  nama folder tujuan (mono 11px bold, letter-spacing 1, elide) +
  tombol refresh ↻ (ikon "rotate-cw" 14px). Target = output root Forja
  aktif pertama (`st.roots.first().output_path`); nama = nama folder;
  siap = path absolut. Dot HIJAU = target absolut siap disalin;
  ABU-ABU + "—" = belum ada target (belum ada sekolah dibuka). TARGET
  ikut berubah tiap state BATCH berubah (buka sekolah/rescan/tutup —
  helper `master_target_display` + `push_master_target_to_ui`
  dipanggil di `push_batch_to_ui_inner`). Refresh ↻ =
  `repush_panel_extra` (C# `RefreshMasterCommand` →
  `LoadMasterNodes(MasterSearchText)`) — rebuild tree, expand direset.
  Rebuild tree SELALU mereset keadaan expand (sengaja —
  `MasterTreeState::rebuild` membersihkan seleksi basi); expand TIDAK
  disimpan ke DB (sama seperti C# yang membuat node baru tiap load):
  restart → tree tertutup, TARGET kembali "—" bila belum ada sekolah
  dibuka (Forja mulai dari Daftar — working set tidak auto-restore saat
  startup). Placeholder "Belum ada template master" tampil bila tree
  kosong (tidak ada path / filter tidak cocok). ADAPTASI dari C#: target salin C# =
  `MasterBrowserTargetPath` (node batch terpilih); port tidak punya
  target per-node, jadi target = output root Forja aktif pertama, dan
  folder output dibuat bila belum ada (C# menolak bila target tidak
  ada). Teks TARGET 11px (C# 9px); path lengkap tidak tampil di bar
  TARGET — tooltip nama TARGET belum dipasang (kandidat, lihat
  PERUBAHAN.md 1 Des 2026; muncul di toast hasil salin). Guard: target harus absolut — bila LocalOutput belum diatur,
  `predict_output_path` mengembalikan path relatif (tergantung CWD);
  salin ditolak dengan toast "Folder output lokal belum diatur — atur
  di Settings → Paths dulu" (pernah membuat folder `sekolah-src` di
  dalam repo saat tes tanpa guard ini). Overlay Master File Browser di dalam tab BATCH (C# DashboardView
  `ShowMasterBrowserCommand`, saat ini `IsVisible="False"` + komentar
  "Removed") TIDAK dibangun — tree di panel samping ini yang dipakai,
  sesuai kata abeng ("panel samping dashboard"); pertanyaan terbuka
  EXPLORER_SPEC §6 kini terjawab.
  **Thumbnail 2+ kolom (item 4, 3 Des 2026, keputusan abeng
  "boleh mengikuti ukuran saja muatnya berapa, tapi minimal 2 kalau
  ada thumbnail"):** file `.psd`/`.psb` yang punya JPG pasangan tampil
  sebagai kartu thumbnail 88px (gambar cover + nama 10px di overlay
  bawah) yang ditata GridLayout mengikuti lebar area — kolom = sebanyak
  kartu 140px yang muat (gap antar kolom 8px), MINIMAL 2 bila ada
  thumbnail; di lebar panel default (konten ~264px) hasilnya 2, sama
  seperti C#. C# `ThumbnailWrapPanel` selalu tepat 2 kolom, kartu
  `(lebar-8)/2`, gap kolom 8, gap baris 2; port menggeneralisasi ke N
  kolom (patokan 140px = lebar kartu C# pada panel default 288px) —
  gap vertikal antar baris tetap 8px (space-sm port, bukan 2px C#).
  Satu thumbnail saja tetap 1 kartu setengah lebar (bukan dipaksa 2,
  bukan dilebarkan penuh). Posisi grid dihitung Rust murni
  (`layout_master_grid` + `master_thumb_columns` di
  `src/master_tree.rs`, dipicu `changed width` Flickable; hanya kolom
  yang berubah yang me-rebuild tree); baris folder/file tanpa preview
  tetap lebar penuh dan memutus barisan thumbnail (sama seperti C#);
  thumbnail beda depth (bukan saudara sekandung) tidak dipasangkan.
- Tab DOC: grup "DOKUMEN" di bawah INSTAN REDAKSI — daftar dokumen kerja
  kurasi user (.doc/.docx/.pdf): + Tambah (file picker), klik teks = pilih,
  double-click / tombol buka = buka di aplikasi default, × = hapus dari
  daftar saja (file di disk TIDAK dihapus). File hilang ditampilkan redup.
  Simpan: DB `Panel.Dokumen`. Interpretasi grup ini dari Dex (tidak ada
  spesifikasi di C#) — abeng boleh koreksi.
- **Aturan TouchArea baris (pelajaran 28 Nov, TERBUKTI GUI):** TouchArea
  baris yang punya handler `clicked` MENELAN klik tombol anak di dalam
  baris itu. Pola yang benar: `row-touch` HANYA hover (tanpa `clicked`),
  tombol anak (RowBtn) punya TouchArea sendiri, dan pilih/double-click
  tinggal di TouchArea terpisah yang HANYA menutupi kolom teks
  (MasterExtraRow sudah benar sejak awal; DokumenRow diperbaiki 28 Nov
  dengan pola yang sama). MasterExtraRow (PR #6) mendeteksi tap manual
  dari `pointer-event` down/up (< 6px) — tanpa handler `clicked` di
  row-touch, supaya klik tombol anak tidak tertelan.

### 18.5 Tear-off DOC — tab Panel Samping + DocWindow (28 Nov 2026)

Keputusan abeng 28 Nov 07:05: DUA-DUANYA — tab DOC di Panel Samping DAN
window mengambang yang bisa dilepas; menutup window mengembalikan DOC ke
panel. Pola = tear-off BATCH (§16.10); komponen bersama `DocView`
(`ui/doc.slint`) dipakai tab maupun window, jadi isinya identik.

- **Tab DOC (INSTAN REDAKSI) — PR #8 (30 Nov 2026, "seperti gambar"
  abeng):** judul 11px + grip ⋮⋮ + 4 tombol ikon 32x32 SEBARIS
  (Pengaturan Teks / Pop Out / circle-plus aksen = Logo 2 / trash
  danger = Reset); nama sekolah bold 14px + alamat abu-abu 12px
  sebagai teks polos (tanpa baris label, border hanya saat fokus);
  slot Logo Utama (MinHeight 100, placeholder "[Logo Utama] Drop Di
  Sini") + opsional Logo Alternatif berdampingan (80px); strip chip
  tab 24x24 bernomor + chip "+" 24x24 di BAWAH, tengah; tutup tab =
  klik TENGAH chip (C#). Grup DOKUMEN + tombol "Sinkronisasi Redaksi"
  DIHAPUS (lihat di bawah).
- **DocWindow (560×640, `ui/windows.slint`):** titlebar "DOC — <nama
- **DocWindow (560×640, `ui/windows.slint`):** titlebar "DOC — <nama
  sekolah>", DocView yang sama (`show-tear-off: false`, `two-col: true`),
  chrome disinkronkan via `push_chrome_to_doc` (warna tema TIDAK ikut —
  celah tema #13, sama seperti BatchWindow). Esc / × titlebar / OS × →
  dock kembali ke tab. Geometri tersimpan kunci `DocWindow.*`
  (X/Y/Width/Height); Pop Out membuka di posisi TERAKHIR saat dock
  (bukan di tengah) — perbaikan 28 Nov: `detach_doc_window` dengan
  `pos=None` dan geometri tersimpan tidak lagi menimpa posisi dengan
  `center_over_main` (bug yang sama masih ada di `detach_batch_window`:
  tombol "Lepas" BATCH selalu memusatkan — belum diperbaiki).
- **Grip drag > 48px** (di dalam window — drag-out murni OS TIDAK
  MUNGKIN di Slint, pointer berhenti di tepi window; batasan yang sama
  seperti §16.10): window baru terbit dengan titlebar di bawah pointer
  (240px kiri, 14px atas dari posisi pointer saat ambang 48px tercapai).
  Tombol "Pop Out" = lepas di posisi tersimpan / tengah bila belum ada.
- **Satu-satunya sumber kebenaran = DocManager + prop AppWindow.**
  DocWindow hanya cermin (`sync_doc_window`); semua callback-nya
  diteruskan ke AppWindow via `invoke_doc_*`. Edit dari window terlepas
  TIDAK memperbarui prop AppWindow otomatis (window terpisah, tanpa
  binding .slint) — handler Rust memakai argumen callback sebagai nilai
  baru, lalu `set_doc_*` eksplisit sebelum persist + sync balik.
- **Persistensi:** tab → DB `Doc.Tabs` (JSON, tiap edit field /
  tambah / pilih / tutup tab); daftar teks sumber → DB
  `Doc.NameSources` / `Doc.AddressSources`; `doc_info.json` ditulis
  OTOMATIS tiap mutasi redaksi (Rust `export_doc_json` — C# ekspor
  saat pindah tab + simpan debounce 250ms) ke
  `%APPDATA%\BMachine.v2\doc_info.json` (nama, alamat, logo, logo2,
  nameSources, addressSources). Tombol "Sinkronisasi Redaksi" dihapus
  PR #8 karena ekspor sudah otomatis — tombol manual rawan stale
  untuk SEND-LOGO/SEND-TEXT radial.
- **DocSettingsWindow (520×460, dibuat baru tiap dibuka):** dua TextBox
  multiline "Teks Nama (placeholder)" / "Teks Alamat (placeholder)",
  satu variasi per baris; Simpan = parse baris (`parse_doc_sources`)
  → DB + DocManager; Batal / Esc / × = tutup tanpa menyimpan; Default
  = nilai bawaan C# (`DEFAULT_NAME_SOURCES` / `DEFAULT_ADDRESS_SOURCES`:
  "TK DELAPAN MATA AIR" + 2 baris alamat — PR #8 memperbaiki port lama
  yang salah mengosongkan kedua daftar).
- **Penyimpangan dari C# (dicatat, disengaja):** aksi field (Dari PS /
  Salin) muncul saat FOKUS, bukan hover (C# hover+focus — Slint tidak
  bisa hover-track tanpa TouchArea yang menelan klik TextInput);
  pratinjau logo = kotak tint + nama file (port tidak pernah decode
  gambar — sama seperti thumbnail Explorer); "Salin" logo (copy gambar)
  ADA sejak PR #8 — xclip/wl-copy di Linux, PowerShell SetImage di
  Windows (cara sama seperti C#); klik kanan chip TIDAK membuka menu
  (C# punya menu Hapus tab) — right-click = back/close aturan app,
  tutup tab hanya klik tengah; klik zona logo = pilih file (C# hanya
  drop/paste — port tidak punya drop target file); border slot solid
  1px (Slint tidak punya border dashed); floating 1 logo = logo 90x90
  kiri + teks kanan, 2 logo = grid 2x2 (logo 90px, teks 36/46px) —
  layout C# `DocFloatingWindow.axaml`; "Dari PS" / "Kirim ke PS" =
  toast jujur (butuh Photoshop di Windows); "Tempel" logo hanya
  menerima clipboard berupa path file gambar yang ada di disk.
- **Grup DOKUMEN DIHAPUS (PR #8):** interpretasi port (§18.4 lama),
  tidak ada di C# dan tidak ada di gambar abeng. Data `Panel.Dokumen`
  di DB TIDAK dihapus (masih dimuat ke memori lewat `panel_docs`,
  tidak ditulis lagi) — bisa dihidupkan lagi bila abeng minta.

## 19. Fase 4 — Toolbox, Spreadsheet, Leaderboard (BUKAN "Modul")

[rekonstruksi — dari kode `ui/modul.slint` + `BMACHINE_ALUR_APLIKASI.md`
§4.5 + `ANALISIS_BMACHINE.md` §6.2/§6.4/§6.5. Detail yang belum
terverifikasi ditandai.]

### 19.1 TIDAK ADA launcher Modul — DIHAPUS 26 Nov

Dulu ada `ModulView` (launcher 4 kartu: Toolbox /
Spreadsheet / Leaderboard / Log Panel) di port ini. Dihapus
26 Nov 2026 karena TIDAK ADA layar "Modul" di C# (abeng,
26 Nov 18:45 — "perasaan di bmachine saya yang dibangun C#
tidak ada module"). Yang ada di C# adalah `ToolboxWindow`
(berisi 4 modul Mantra — tipe `ToolboxModule`),
`SpreadsheetWindow`, dan `LeaderboardView` /
`PointLeaderboardWindow` — masing-masing dibuka lewat
jalurnya sendiri. Jangan bangun ulang launcher tanpa arahan
abeng.

| Layar | Buka dari (port) |
|---|---|
| Toolbox | item "Toolbox" di flyout profil → overlay `"TOOLBOX"` |
| Spreadsheet | panah (→) widget POINTS → overlay `"SHEETS"` |
| Leaderboard | badan widget POINTS → overlay `"LEADERBOARD"` |
| Log Panel | saklar Terminal di flyout / Ctrl+L (tab EXPLORER) |

### 19.2 Toolbox — TAMPILAN DIROMBAK [abeng, 26 Nov 17:19]

"Kurang lebih update-an tampilan toolbox itu" — tampilan
Toolbox di port HARUS di-update / dirombak (bukan ditiru
persis dari C#). Alur kerja tetap persis (lihat di bawah);
yang dirombak adalah tampilannya, mengikuti design system
port ini.

`ToolboxView` (`ui/modul.slint`): 3 tab NavTab —
**MantraNama / MantraGanda / PsdBucin**
(`BMACHINE_ALUR_APLIKASI.md` §4.5). Klik kanan = kembali
ke dashboard (§10.11). **TIDAK ADA tombol kembali** —
dihapus dari semua layar 26 Nov 19:48 (abeng): klik kanan
(+ Esc) sudah menjadi cara kembali/tutup; jangan tambah
lagi tombol kembali di layar mana pun (§10.11).
Isi tiap tab bisa di-scroll (Flickable, lihat §19.8) supaya
tombol bawah tetap terjangkau di 520×600.

**Yang tetap persis (alur kerja):**

- **MantraNama** — rapikan nama file. Kartu SUMBER (DropZone
  + TextField contoh "47276395_SDN RANCAIYUH 1_GUSFIARI" +
  Toggle Auto-pair + "Proses Nama" / "Bersihkan") + kartu
  PREVIEW PASANGAN (3 baris referensi → target + ✓ setelah
  proses) + toast mockup.
- **MantraGanda** — gandakan file. Kartu FILE/FOLDER MASTER
  (DropZone + Pilih) + KONFIGURASI (Jumlah "2", Mulai dari
  "1", Pisah) + PROGRESS (Timer mockup ~3 dtk, Gandakan /
  Berhenti / Bersihkan) + toast mockup.
- **PsdBucin** — duplicator PSD via `psdbucin_v3.pyw`.
  Kartu MASTER & OUTPUT (DropZone + path + Pilih) + INPUT
  FOTO (DropZone + path + Pilih) + STATUS ("Menunggu
  Folder..." → progress → "Selesai — PSD dibuat...") +
  MULAI / Clear + validasi toast bila folder belum dipilih.
  Chip "MANTRA DATA · LOCKED" di strip bawah — MantraData
  tetap LOCKED, tidak ada tab ke-4.

**Yang dirombak (tampilan):** layout tab + drop zone +
field + tombol mengikuti design system port (bukan window
Toolbox C#); kartu / panel mengikuti Card + Btn port.

**Yang TIDAK dibangun:** eksekusi nyata (dialog pilih file,
menjalankan `psdbucin_v3.pyw` / script Mantra) — semua aksi
saat ini toast mockup; eksekusi nyata Fase 6.

### 19.3 Spreadsheet — spreadsheet beneran (27 Nov 2026)

`SpreadsheetComponent` (`ui/spreadsheet.slint`, dipakai `SheetsView`
embedded + `SpreadsheetWindow` 1000×600): grid SATU Google Sheet.
**Sejak 28 Nov 2026 kolom DINAMIS dari sheet live** (bukan 7 kolom
tetap): header terdeteksi dari isi (baris pertama dalam 10 baris
pertama yang punya ≥2 sel tak-kosong dan ≥1 huruf — ALL DATA REGULER
= baris 3, EDITOR HARIAN = baris 1; jangan hardcode baris 3), data
mulai baris setelahnya. ALL DATA REGULER tampil apa adanya: 20
kolom A–T (NO FAKTUR | ORDER TIME | PIC | MARKETING | ID PELANGGAN
/ ID TRELLO | CUSTOMER NAME | ALAMAT | ITEM NAME | QTY | H+1 ADMIN
| ADM OPS | SELEKTOR | TGL DONE | EDITOR | TGL DONE | CETAK PACKING
SLIP | PRINTING | QC AKHIR | NAMA DRIVER | TGL PENGIRIMAN).
Bila tidak terhubung (tanpa JSON/ID), grid memakai model lokal
7 kolom di bawah + status bar jujur ("Belum terhubung ke Google
Sheets" / "Data lokal (N baris) · Belum terhubung…").

Model lokal (offline) — 7 kolom tetap A–G:

| Kolom | Header | Jenis | Kunci? | Opsi |
|---|---|---|---|---|
| A | KODE | teks | ya (ID, "Copy Row ID") | – |
| B | SEKOLAH | teks | tidak | – |
| C | JENJANG | dropdown | tidak | TK, PAUD, SD, SMP, SMA, SMK |
| D | STATUS | dropdown | tidak | SELESAI, PROSES, REVISI, ANTRIAN |
| E | POIN | angka | tidak | – |
| F | CATATAN | teks | tidak | – |
| G | TANGGAL | tanggal | tidak | – |

Definisi kolom lokal di `src/sheet_model.rs` (`SHEET_COLUMNS`);
kolom live di `src/sheets_api.rs` (`LiveSheet` + `to_dyn_columns`):
jenis ditebak dari kata kunci header seperti C# (TGL/DATE/TIME/
DEADLINE → tanggal; EDITOR/STATUS/SELEKSI/HKS/NR → dropdown,
opsi = nilai unik kolom maks 30; QTY/POIN/JUMLAH → angka; sisanya
teks). Kolom NO FAKTUR terkunci (kecuali sel kosong baris baru —
order baru harus bisa diisi NO FAKTUR-nya); ORDER TIME terkunci
sebagai teks (jangan timpa timestamp order). Header duplikat
(dua "TGL DONE") diberi sufiks supaya unik. Lebar kolom dari
`Configs.Spreadsheet.ColumnWidths` bila ada, kalau tidak heuristik
dari isi (70–260px). Paging 100 baris/halaman; gutter menampilkan
nomor baris sheet asli; footer "Menampilkan X–Y dari Z · Kolom:
N (A–T) · Sel Aktif: <huruf><baris>".

**Koneksi live — Google Sheets API (28 Nov 2026, "jantung
kerjaan"):** `src/sheets_api.rs` — baca JSON service account
(`client_email` + `private_key` PEM), JWT RS256 (ring 0.17, tanpa
crate baru di luar yang sudah ada) → tukar ke access token
(`Google.TokenUrl`, default oauth2.googleapis.com) → `GET
spreadsheets.values.get` (`Google.ApiBase`, default
sheets.googleapis.com) untuk `{tab}!{range}`. Kredensial dari
Settings (`Google.CredsPath`, `Google.SheetId`,
`Spreadsheet.SheetName`, `Spreadsheet.Range` default "A1:Z") —
dibaca SEGAR dari DB tiap sync, jadi perubahan Settings berlaku
tanpa restart. Fetch jalan di thread latar (tidak memblokir splash)
+ hasil diterapkan timer inbox 250 ms di thread UI; timeout operasi
45 detik (draft dipertahankan). **POINTS widget live dari sheet**
seperti C#: baca sel `{Google.SheetName}!{Google.SheetColumn}
{Google.SheetRow}` (EDITOR HARIAN!J14) tiap fetch, cache ke
`Stat.Points` + `Cache.GSheet.Points` — sebelumnya `Stat.Points`
mati (tidak ada yang menulisnya di port).

**Anti-menclok (MENGIKAT — abeng, 28 Nov 2026 00:25):** (a) SELALU
ambil data live terbaru sebelum Simpan DAN saat buka/Muat Ulang —
snapshot lokal saja tidak cukup; (b) baris dikenali kunci tetap
**NO FAKTUR** (kolom A, unik per order), BUKAN nomor baris —
`DraftEntry.RowKey` + `RowAnchor.row_key`, `apply_drafts` mencari
baris dari kunci (draft tanpa kunci TIDAK PERNAH diterapkan dari
posisi); sisipan baris di atas TIDAK memblokir simpan, perubahan isi
/ penghapusan baris berkunci MEMBLOKIR; (c) bila sheet berubah dari
luar, Simpan DIBLOKIR + pesan menyebut NO FAKTUR + nama kolom +
nilai lama vs baru + "klik Muat Ulang" (draft tetap tersimpan dan
dipulihkan setelah muat ulang). Pesan guard ditulis Rust ke status
bar JUGA (bukan hanya `guard-result` — `guard-result` hanya dibaca
`commit-save()` secara sinkron, jadi blokir async tidak terlihat
tanpa status bar; footer status wrap 2–3 baris, bukan elide).
Selama simpan live berjalan, Simpan/Muat Ulang ganda diblokir;
edit tetap bisa masuk dan draft yang tiba selama flight
dipertahankan. Simpan tanpa perubahan menerapkan data live segar
yang sudah di tangan (bukan commit grid basi).
"harus mengikuti sheet, jangan egois"):** aturan alignment grid
mengikuti format sheet kantor per kolom — dan karena sheet kantor
("ORDER PT DMA - NSJ 26-27", tab ALL DATA REGULER) menengahkan
SEMUA sel (header + isi, termasuk teks ALAMAT yang panjang dan
angka QTY), grid port pun rata tengah semua: header + semua sel
data, semua jenis kolom (teks, angka, tanggal, dropdown), baik
tampilan (`GridCell` Text) maupun editor (`TextInput` saat mengetik).
Aturan lama (teks kiri / angka kanan / tanggal tengah) sudah dihapus.
Ikon sel (▾ dropdown, gembok KODE, kalender tanggal) digambar DI ATAS
teks, jadi teks dipusatkan di lebar sel penuh. Daftar opsi dropdown
(popup pemilih, bukan sel) tetap rata kiri seperti ComboBox C#.
Saat kolom dinamis dari Sheets API dibangun, alignment tetap mengikuti
format per kolom dari sheet — bukan aturan keras port.

**Seleksi (model C#):** klik = satu sel; Shift+klik / seret =
rentang dari anchor; Ctrl+klik = tambah/hapus baris dari seleksi.
Sorotan = baris terpilih × kolom fokus saja (bukan seluruh blok);
sel aktif = border aksen 2px + titik fill-handle. Nomor baris di
gutter kiri = nomor baris sheet (bukan indeks grid).

**Edit:** klik tunggal hanya memilih; edit mulai dari klik-ganda /
F2 / Enter / mengetik langsung. Sel dropdown & tanggal membuka
editornya saat klik tunggal (C# — "dulu harus klik ganda, jadi
terasa tidak bisa diklik"). Sel terkunci → toast, tidak jadi edit.
Enter = terapkan, Esc = batal, klik sel lain = terapkan (teks/
angka) atau batal (dropdown/tanggal). State edit eksplisit
(`editing`), bukan toggling `IsReadOnly` seperti C# (§19.3a).

**Dropdown:** daftar opsi muncul di bawah/atas sel (dibalik bila
tidak muat), ✓ pada nilai saat ini, sorotan keyboard naik/turun +
Enter memilih; dijepit horizontal supaya tidak keluar window.

**Tanggal:** kalender 240px (Senin dulu, 6×7), bulan digeser ‹ ›,
hari terpilih = nilai sel, hari ini ditandai; tombol TODAY menulis
tanggal hari ini (bukan hari yang sama di bulan tampil); pilih
hari menulis `yyyy-MM-dd`.

**Ctrl+D (Fill Down, row-based, seperti C#):** nilai baris teratas
seleksi disalin ke baris lain di kolom fokus saja; butuh ≥2 baris
terpilih (kalau tidak, toast — bukan diam seperti C#).
Delete/Backspace: mengosongkan sel kolom fokus di baris terpilih
(sel terkunci dilewati).

**Keyboard:** panah pindah sel, Shift+panah perluas seleksi,
F2/Enter mulai edit, Esc batal, Delete/Backspace hapus,
Ctrl+D fill down, ketik langsung = type-to-edit. Fokus keyboard
kembali ke grid setelah edit selesai (commit/batal/pilih) —
sebelumnya fokus hilang bersama editor yang tersembunyi sehingga
panah/Ctrl+D tidak jalan setelah Enter.

**Toolbar:** Search (belum memfilter — dekoratif), + Baris (tambah
baris kosong di akhir data, tanpa batas 6 baris lagi), ∑ SUM (total
kolom angka pertama — POIN untuk model lokal, QTY untuk sheet
kantor — dihitung Rust), zoom 0.8–1.4 (belum mengubah skala grid —
dekoratif), Muat Ulang (ambil ulang data live bila terhubung,
kalau tidak snapshot lokal), Simpan (N) = jumlah draft hidup.

**Guard + draft (jalur simpan sama, kini keyed NO FAKTUR):**
fingerprint guard + anchor per baris memblokir Simpan bila sheet
berubah di luar (lihat "Anti-menclok" di atas); draft dipersist ke
SQLite `Spreadsheet.Draft` tiap edit dan dipulihkan saat app dibuka
/ Muat Ulang — draft yang berhasil diterapkan TETAP jadi edit belum
tersimpan sampai Simpan (perbaikan 27 Nov 2026: sebelumnya draft
diterapkan lalu dibuang, sehingga SpreadsheetWindow yang dibuka
belakangan menampilkan nilai asli dan guard kehilangan baris yang
berubah). "Muat Ulang" memuat ulang data live + menerapkan lagi
draft yang masih cocok (dicocokkan dari NO FAKTUR + nilai asli).

**Yang belum dibangun:** pencarian & zoom masih dekoratif.
Koneksi live sudah jalan (terverifikasi melawan mock server lokal
dengan data sheet kantor asli — lihat PERUBAHAN.md 28 Nov 2026);
verifikasi dengan JSON service account asli dilakukan nanti di PC
abeng (JANGAN minta JSON-nya untuk tes di sini). Setelah Simpan
live berhasil, grid belum me-refresh otomatis untuk menampilkan
baris yang disisipkan dari luar — tekan Muat Ulang (terbuka).

### 19.3a Yang sengaja TIDAK ditiru dari C# ("aneh" — abeng, 27 Nov 2026)

Dibaca dari `SpreadsheetView.axaml.cs` + `SpreadsheetViewModel.cs`,
perilaku di bawah ini TIDAK disalin — port membuat yang benar:

1. **Edit gating rapuh:** C# mengutak-atik `IsReadOnly` di beberapa
   tempat + flag `_openDropdownOnNextEdit` + dispatcher post untuk
   membuka editor. Port: state `editing` eksplisit.
2. **Tebak jenis kolom dari header:** C# menebak dropdown/tanggal
   dari kata kunci header (EDITOR/STATUS/TGL/...) atau isi sel.
   Port (27 Nov 2026): jenis kolom tetap di `SHEET_COLUMNS` untuk
   model lokal. **Koreksi 28 Nov 2026:** untuk kolom LIVE dari
   Sheets API, port menebak jenis dari kata kunci header PERSIS
   seperti C# (itu yang benar — header sheet kantor yang menentukan
   jenisnya); model lokal 7 kolom tetap fixed.
3. **Tidak ada lock per-sel:** C# `IsReadOnly = false` di grid;
   proteksi sheet kantor hanya ditegakkan Google Sheets. Port:
   kolom KODE terkunci dan ditolak di aplikasi (toast).
4. **FillDown diam:** C# diam saja bila <2 baris terpilih +
   menulis teks debug ke status. Port: toast jelas.
5. **`FixHeaderContentCentering` (+16px margin hack):** workaround
   tema Avalonia — tidak diperlukan di Slint.
6. **Format tanggal mendua:** C# bimbang antara "6 Februari 2026"
   vs ISO. Port: `yyyy-MM-dd` di mana-mana (seperti yang ditulis
   C# saat commit).
7. **Pesan guard C#** (`Describe`) menampilkan nilai pengenal baris
   (sel pertama tak-kosong) di kedua sisi pesan — bila hanya kolom
   lain yang berubah, pesannya tampak "berisi 'X', sedangkan yang
   dimuat 'X'" (nilai sama). Perilaku blokirnya benar; wording ini
   **sudah diperbaiki 28 Nov 2026**: `describe_mismatches` menyebut
   NO FAKTUR + nama kolom yang berubah + nilai baru vs nilai yang
   dimuat, tidak pernah pengenal yang sama di kedua sisi.

### 19.4 Leaderboard

`LeaderboardView` (`ui/modul.slint`): poin harian & bulanan.
Chip pilihan Harian / Bulanan (`OptionChip` — font Btn
12/600, terpilih = `accent-subtle` + border aksen).
`LeaderRow`: tinggi 56px, peringkat (18px, weight 800,
warna peringkat), nama (13px, 700) + bar poin (tinggi 8px,
proporsional terhadap yang teratas, warna teal), poin
("N poin", 13px, 700, rata kanan). Peringkat 1–3 pakai
warna teks (emas / perak / perunggu), tanpa emoji.
Contoh: 1. abeng 1.280 · 2. nissa 980 · 3. fenti 760 ·
4. surya 640 · 5. yoga 520 (harian); bulanan 4.860 /
4.210 / 3.980 / 3.120 / 2.740. Klik baris → toast rincian.
Klik kanan = kembali ke dashboard (§10.11).

Catatan: layar ini dibuka dari klik BADAN widget POINTS
(26 Nov — cara kerja asli C#); panah widget POINTS membuka
Spreadsheet (§15).

### 19.5 Pertanyaan terbuka [rekonstruksi — perlu konfirmasi abeng]

1. Data contoh hero (EDITING 24 / REVISION 7) vs daftar
   Fase 3 (EDITING 6 / REVISION 5) — belum diselaraskan;
   angka mana yang benar?
2. Lokasi Master File Browser — abeng: side panel / Log
   Panel (bertahap); tab MASTER Log Panel tetap daftar +
   toast sampai diputuskan.
3. Spreadsheet: detail draft persisten + guard fingerprint —
   perilaku persisnya saat sheet berubah di luar (blokir
   save saja, atau tawarkan gabung?).
4. Leaderboard vs Trello: apakah klik StatWidget POINTS
   harus membuka UnifiedTrelloView 3 tab (EDITING / REVISI /
   SUSULAN) seperti C#, atau daftar Fase 3 yang
   disederhanakan sudah cukup?

### 19.6 Verifikasi Fase 4 (26 Nov 2026 — klik sungguhan + screenshot dibaca)

- Build bersih (`cargo build` exit 0, Slint 1.19.1, Rust 1.100).
- Semua layar terverifikasi klik sungguhan (xdotool XTest) +
  screenshot dibaca koordinator, 1280×800 DAN 520×600,
  prefix `bmachine-slint-fase4-` di `~/workspace/rust-gui-contoh/`:
  dashboard 65/76/79; radial 02/03/07/08/41–46/53–57/66;
  Toolbox 09–18/20–25/58–61/67–71/82; Sheets 32/35–40/63/
  74/81; Leaderboard 26–31/62/72/73.
- Radial: orb + Shift+Klik Tengah (41) → submenu TOOLBOX
  (08) & SEND-LOGO Tab 1 → toast (42/43) → Esc tutup (54,
  setelah perbaikan fokus §19.8); REPLACE (55), SAVE MASTER
  (56), OPEN PSD (57) → toast; BUCIN → Toolbox PsdBucin (58).
- Toolbox: Proses Nama → ✓ (10); Gandakan tanpa master →
  toast, dengan master → progress → selesai (12–15);
  PsdBucin validasi (17) + full run Pilih master/foto →
  MULAI → 10/20 → selesai (59–61); klik kanan di DropZone
  → dashboard (21/25, setelah perbaikan §19.8).
- Sheets: edit → indikator draft (36); Simpan → commit (37);
  Simulasi → status merah (38); Simpan terblokir, draft
  dipertahankan (39); Muat ulang → hijau + draft tetap (40);
  draft bertahan pindah overlay (63).
- Leaderboard: Harian 4.180 / Bulanan 18.910 (26/27); klik
  baris → toast (29); Refresh → toast (30); klik kanan di
  baris → dashboard (31); kartu mengisi layar (62).
- 520×600: dashboard (65), radial (66), Toolbox PsdBucin +
  scroll → MULAI terjangkau (67–71), Leaderboard (72/73),
  Sheets (81). Catatan: toast sementara menutupi footer
  di 520×600 (hilang setelah 2,5 dtk, layout-nya sendiri muat).

### 19.7 Radial Menu (Fase 4, 26 Nov)

`RadialMenuView` (`ui/radial.slint`, 467 baris) + wiring di
`ui/main.slint` (import, `overlay-view` `"RADIAL"`,
`toolbox-tab`). Wheel 400×400 di tengah, dim hitam 60%.
Ring dalam 7 slot (sudut grid 8-slot C#, `MaxVisibleItems`=7,
tanpa More/Back): TOOLBOX 0° atas, REPLACE 45°, SAVE MASTER
315°, BUCIN 90°, OPEN PSD 270°, SEND-LOGO 135°, SEND-TEXT
225°, Selatan 180° kosong. Lingkaran 56px + kode + label
lengkap di luar ring (radius label 171px — perbaikan dari
140px: label sempat terpotong lingkaran, "EPLACE"/"BUC3").
Submenu luar + dwell 300ms (Timer): hover 300ms atau klik
grup membukanya; tetap terbuka saat pointer ke ring luar;
tutup saat hover slot lain / radial ditutup. Submenu TOOLBOX:
3 pill Mantra (klik → Toolbox langsung di tab itu, tanpa
`back()`); SEND-LOGO/SEND-TEXT: 2 tab contoh "Tab 1"/"Tab 2"
→ toast mockup (port belum punya DOC). Semua slot berfungsi,
tanpa dead button (§10.1): BUCIN → Toolbox PsdBucin;
REPLACE/SAVE MASTER/OPEN PSD → toast mockup. Hub tengah
108px: judul slot yang di-hover + subtitle "Pilih" /
"klik / tahan — submenu". Tutup: klik kanan di mana saja di
radial, klik kiri backdrop, Esc, × kanan-atas wheel.
Caption: "Shift + Klik Tengah di dashboard • Klik kanan /
Esc untuk menutup". `reset()` membersihkan hover/submenu/
dwell di semua jalur buka/tutup.
Entry point: **orb** di bar nav (ujung kanan, di luar pill,
48px, ring aksen + dot, tanpa emoji, ikut `ui-scale`) dan
**Shift+Klik Tengah** di latar dashboard (TouchArea latar —
hanya di celah: padding 20px, gutter 12px, strip bawah 30px,
BATCH kosong; klik tengah DI ATAS widget/baris tidak sampai
ke TouchArea latar). **Tidak ada** system-wide hook
(`GlobalInputHookService`) — itu Fase 6, butuh izin.
Penyimpangan dari C#: submenu TOOLBOX 3 tab Mantra (bukan
5 file `_tb_*.jsx`); tanpa PieWedge — highlight = bg
accent-subtle + border aksen; label horizontal, bukan
tangensial; tipografi §1.1; tidak ada slot yang membuka
Spreadsheet/Leaderboard.

### 19.7a Radial Menu — tema + aturan pintah (27 Nov 2026)

Menggantikan sebagian §19.7 (roda overlay 400×400 + orb sudah
tidak berlaku sejak P0: radial kini OS window 320×320 di posisi
kursor, `RadialMenuWindow` di `ui/windows.slint`, pemicu SATU —
hotkey global Shift+klik tengah).

**Tema (abeng 27 Nov 20:03, ref `~/workspace/radial-refs/`).**
Segmen radial mengikuti warna aksen preset aktif — Emerald =
hijau `#10B981`, Sakuga = ungu, dst. — live tanpa restart.
Mekanisme: tiap OS window punya instance `Design` sendiri, jadi
aksen disalin ke window radial lewat `theme::sync_design_to_radial`
(`src/theme.rs`) — dipanggil saat radial dibuka, tiap handler
tema (preset / reset / tema user), dan tiap perubahan pengaturan
radial. Gaya radial dipilih di Settings → Script Manager →
"GAYA & SEGMEN RADIAL" (DB `Settings.Radial.Style`, default
`"glass"`; nilai tak dikenal → `"glass"`):
- **Kaca** (default): pelat kaca gelap (`surface-elevated`
  alpha 0.88), segmen hover = aksen 0.35 + busur glow aksen
  2.5px di tepi luar, divider putih 0.18.
- **HUD**: pelat transparan, outline aksen 0.45, segmen hover
  = aksen 0.15 + busur glow, divider aksen 0.3, border hub
  aksen (ala ref 3a/2).
- **Flat**: pelat `card-bg` datar, segmen hover =
  `accent-subtle` penuh, tanpa busur glow, border hub
  `separator`.
Label tengah = nama item yang di-hover/dwell.

**Aturan pintah / split rule (ref 8-layout.jpg).** Ring dibagi
N segmen SAMA RATA sesuai jumlah item (2–12); sudut tiap segmen
= 360/N dari Utara searah jarum jam, bukan hardcode 8. Mesin
geometri murni di `src/radial_geom.rs` (`sector_angle_deg`,
`sector_index`, `wedge_path`, `wedge_arc_path`,
`divider_commands`, `button_top_left`, `radial_geometry`) —
didorong Rust ke Slint saat radial dibuka / pengaturan berubah
(`push_radial_geometry` di `src/main.rs`): `sector-count`,
`wedge-cmds`, `arc-cmds`, `divider-cmds`, `btn-x`, `btn-y`.
Unit test: N ∈ {2,3,4,5,6,8,9,10,12}; regresi N=8 sama persis
dengan layout hardcode lama (tombol (142,70)…(91,91), 8 wedge,
divider); posisi tombol dibulatkan ke piksel utuh (konvensi
hardcode lama: 72·sin45° = 50,91 → 51).
**Batas roda: 2–8.** Mesin mendukung 2–12, tapi satu halaman
roda hanya memuat 8 slot (paritas C#) — Settings menawarkan
2/3/4/5/6/8 (DB `Settings.Radial.Segments`, default 8; di luar
2–8 dijepit). 9–12 baru terbuka bila slot radial bisa diedit
user. Bila segmen < 8, segmen terakhir SELALU navigasi
More/Back (slot 4) — `vis-idx(i)` di `ui/radial.slint` memetakan
segmen ke slot halaman (N=4: Utara/Timur/Selatan = slot 0/1/2,
Barat = More); pointer (`update-pointer`) dan klik tombol
memakai `resolve-sector` yang sama. Submenu luar (TOOLBOX 5
skrip, SEND 2 tab DOC) tetap busur sama rata seperti sebelumnya.

**Perbaikan startup terkait (27 Nov 2026).** `load_theme_from_db`
dulu hanya mengisi prop `app-theme-preset` — warna preset (aksen
dst.) tidak pernah masuk ke prop hex, jadi `apply_appearance`
di akhir memakai aksen default biru `#3B82F6` meski DB berisi
`Appearance.Palette = "spider"` (ditemukan saat verifikasi
radial Spider). Sekarang warna preset disalin ke prop dulu
(`set_hex_pair`); override eksplisit (`Settings.Accent`,
`Appearance.Background.*`, `Settings.Color.*`) tetap menang
karena ditulis setelahnya. DB asli abeng: aksen tetap
`#10B981` (override `Settings.Accent` menang atas merah Spider).

**Terverifikasi 27 Nov 2026 (Xvfb :98, APPDATA terisolasi).**
Build exit 0, 64 test lolos (8 baru: 6 geometri + 2 validasi
pengaturan). Piksel: N=8 divider di 22,0/67,4/112,2/157,8/
202,6/248,0/292,6/337,4°; N=4 di 44,5/135,0/225,5/315,0°;
wedge N=8 membentang ±22,5°. Spider: wedge HUD (32,5,6) =
0,15×`#D9272E`, busur Kaca tepat `#D9272E` (217,39,46);
pelat Kaca (32,32,32), HUD (0,0,0) transparan, Flat
`card-bg` (31,31,31). Kartu Settings tampil + chip
Kaca/HUD/Flat & 2/3/4/5/6/8; klik Kaca + 8 tersimpan di DB
(`Settings.Radial.Style=glass`, `Segments=8`) dan radial
yang dibuka ulang menampilkan Kaca + 8 segmen. **Hotkey
global TERBUKTI bisa dites di Xvfb** (membatalkan catatan
lama "tidak bisa dipicu via xdotool"): Shift+klik tengah
via xdotool (`keydown shift` + `mousedown 2`) membuka radial
di kursor, lepas menutupnya (release-to-execute).
**Masih terbuka:** (1) hover saat tombol tengah DITAHAN tidak
ter-update di X11 (implicit grab X11: move pergi ke window
tempat press terjadi; di Windows tanpa implicit capture
seharusnya jalan — belum terverifikasi di PC abeng); (2)
klik/eksekusi item radial via release-to-execute belum dites
langsung (hanya buka + hover + tutup); (3) radial sekali
ditemukan unmapped di tengah sesi uji Settings — pemicu
hide-nya tidak terekan ulang; buka-ulang via hotkey jalan,
kemungkinan artefak operasi X eksternal (windowraise/
windowmove xdotool), bukan alur user normal; (4) 9–12
segmen menunggu slot radial bisa diedit user.

**Latar transparan (29 Nov 2026, abeng: "background dari radial
yang membuatnya jadi kotak itu transparan di windows ya").**
C# `RadialMenuWindow.axaml`: Window `Background="Transparent"` +
root Border transparan — TIDAK ADA dim backdrop; di luar roda
200px langsung tembus ke desktop. Port dulu punya Rectangle
`Design.overlay-solid` (#000000, opacity 0.65) selebar window
320×320 di `ui/radial.slint` — di Windows (DWM compositor) itu
tampil sebagai KOTAK gelap 320×320; di Xvfb tanpa compositor
tampil kotak hitam juga (catatan lama "artefak Xvfb" hanya
separuh benar — dim-nya nyata, artefaknya hanya warnanya).
Perbaikan: dim DIHAPUS total (ikuti C#); `RadialMenuWindow`
sudah `background: transparent` (`ui/windows.slint`), jadi area
luar roda transparan. Klik di luar roda tetap menutup radial
(`back-touch` invisible + `wheel-touch`: klik di zona mati
>156px / <44px → `execute-current` → `back()`; handler
keduanya TIDAK diubah). `ToolboxWindow` tidak kena: itu window
biasa 1024×730 dengan `win-bg` solid (sesuai C#); submenu
petal ada di dalam window radial yang sama, bukan window
terpisah. Terverifikasi Linux dengan compositor `xcompmgr` di
Xvfb :98: screenshot `batch12-03` — sudut-sudut window radial
menampilkan dashboard di bawahnya (piksel (490,250) dll.:
(26,26,26) = card dashboard, bukan (0,0,0)); hub tengah
tidak berubah ((226,226,226)). Tanpa compositor, area
transparan tetap tampil hitam di Xvfb — itu batas alat tes,
bukan bug. Masih terbuka: verifikasi akhir di Windows asli
(Dex via RDP di PC abeng).

### 19.7b Radial Menu — Editor Slot (29 Nov 2026)

Slot radial pindah dari hardcode (`ui/radial.slint` `p1-ids` dkk.
+ `SlotChip` di Settings) ke DB **`Radial.Slots`** (JSON, data
user — updater tidak boleh menimpa). Model `src/radial_slots.rs`:
tiap slot = id stabil, label, short (max 4, ala C# `ShortName`),
ikon, halaman (0/1), sudut 0–315° (langkah 45°), path JSX ("" =
tidak terikat file), visible, jenis ("aksi" | "submenu" | "grup" |
"nav"), anggota (path JSX, hanya grup). Fresh install men-seed 16
slot template (halaman 0 = 8 dari spek: SEND-LOGO [Sub] 0°,
SEND-TEXT [Sub] 45°, TOOLBOX [Grup] 90°, CROP-CENTER 135°, MORE
[Nav] 180°, COLOR-MATCH 225°, AUTO-SAVE 270°, EXPORT-JPG 315°;
halaman 1 = 7 aksi + BACK [Nav] 180° dari hardcode lama).

**Roda baca dari DB.** Rust mendorong array slot terlihat per
halaman (urut sudut murni — nav di 180° = indeks 4/Selatan) + geometri ring halaman
aktif ke `RadialMenuWindow` (`push_radial_page`); jumlah segmen =
jumlah slot terlihat — **picker "Jumlah segmen" dihapus** (kini
diturunkan dari slot; `Settings.Radial.Segments` di DB lama tidak
lagi dibaca, `valid_radial_segments` dihapus). Halaman kosong tidak
dibuka dari roda (nav ke halaman kosong → toast "Halaman X kosong")
dan roda tidak dibuka sama sekali bila dua halaman kosong (toast
"Radial kosong — tambah slot di Settings"). Satu slot terlihat =
cincin penuh (kasus khusus n=1 di `radial_geom.rs`: wedge/arc dua
busur 180°, tanpa divider). Submenu luar generik: grup (anggota
`_tb_*.jsx` / JSX pilihan user) maupun submenu DOC (tab 1..N) —
Rust mendorong label/ikon/skrip/posisi petal lewat `open-submenu`;
petal dirender sebagai annular wedge cincin luar R 104..152
(path SVG dari `radial_geom.rs`, ala C# `BuildOuterSubmenu` —
PieWedge InnerRadius 104, OuterRadius 152), tersebar 45°-an
simetris di sekitar sudut tampil slot induk; label dirotasi
mengikuti busur (TextRotation C#), kotak teks boleh menjorok
melewati tepi wedge (ClipToBounds=False di C#) tapi tidak boleh
terpotong kanvas 320×320. Klik
sektor TOOLBOX tetap membuka ToolboxWindow langsung (perilaku lama);
klik grup lain membuka submenu; induk grup tidak dieksekusi (C#).
Eksekusi kirim ID slot ke Rust (`on_execute_script`): slot aksi
dengan JSX yang filenya tidak ada → toast "file tidak ditemukan:
\<path\>" (tidak crash); slot tanpa JSX → jalankan by nama (toast
lama); petal grup → cek file anggota yang sama.

**Editor (Settings → Radial Menu).** Daftar 8 posisi halaman aktif
(klik = pilih) + pratinjau roda live + rincian slot — URUTAN FORM
(3 Des 2026, item 5a): "Jenis slot" PALING ATAS, lalu nama slot
("Nama grup" saat kind Grup), kode singkat, ikon, File .jsx (hanya
Aksi/Submenu), FILE GRUP (hanya Grup: tiap file = kotak ikon 22px
+ nama slot + nama file asli + ↑ ↓ HAPUS, lalu tombol TAMBAH FILE),
"Terlihat di roda". **Edit per anggota (item 5, 3 Des 2026 — ala C#
`ScriptItem.ToggleEdit`):** tiap baris anggota punya tombol pensil
→ baris jadi mode ubah (Nama + Kode max 4 + tombol ikon 28px +
SIMPAN/BATAL, Enter = simpan, Batal/ganti slot = buang editan);
grid picker ikon yang sama dipakai slot + anggota (sasaran
"slot"/"member"). Anggota = `RadialMember { path, name, code,
icon }` di DB `Radial.Slots` (skema baru = objek; data lama = string
path saja, tetap terbaca — fallback nama dari file, kode auto ala
`GenerateShortName`, ikon per file — dan termigrasi ke objek saat
disimpan). Kotak 22px menampilkan ikon KUSTOM bila ada, bila tidak
KODE singkat (sama seperti C#); roda (petal) memakai ikon kustom
atau ikon per file bila tanpa ikon kustom. Ikon dipilih dari GRID VISUAL (item 2, 3 Des
2026 — ala C# `IconPickerWindow`: grid 8 kolom × sel 38px berisi
gambar ikonnya langsung, 75 ikon `icons::ALL_ICON_NAMES`; klik =
pilih + tutup; hover menampilkan nama; "HAPUS IKON" = tanpa ikon,
roda menampilkan kode singkat). Path JSX (ketik / PILIH FILE via
`platform::pick_file`), terlihat (Toggle), pindah posisi (↑↓, tukar
sudut, melingkar 315°↔0°), SIMPAN, HAPUS SLOT. File .jsx yang
dipilih TIDAK disalin ke Scripts/Action (beda dari C#) — slot
merujuk ke file milik user apa adanya; path di bawah folder Scripts
disimpan relatif ("Action/FOO.jsx"), di luar disimpan absolut.
**Dialog pilih file TIDAK PERNAH menahan UI thread** (item 5b,
3 Des 2026): `pick_file` Windows kini `IFileOpenDialog` native
(`src/platform.rs` `win_file`, bukan PowerShell — cold start
PowerShell + `.output()` dari UI thread adalah akar "Not
Responding" saat tambah file radial), dan kedua callback radial
menjalankan dialog di worker thread + menerapkan hasil lewat
`invoke_from_event_loop` (`apply_radial_file_picked`); dorongan
live ke roda yang sedang tampil dilewati di jalur async ini (roda
baca ulang dari DB saat dibuka lagi). Template boleh
dihapus: hapus satu-satu, "HAPUS SEMUA TEMPLATE" (konfirmasi
dua-klik), "PULIHKAN TEMPLATE DEFAULT" (dua-klik, 16 slot kembali);
tidak ada slot yang dikunci. Perubahan tersimpan ke DB + didorong
live ke roda yang sedang tampil (`after_radial_slots_changed`).

**Catatan perbaikan 29 Nov 2026.** (1) Urutan slot WAJIB urut sudut
murni — aturan lama "nav selalu terakhir" menggeser posisi semua
slot setelah 135° (MORE di Selatan malah mengeksekusi Color Match);
nav mengikuti sudutnya (MORE 180° = indeks 4). (2) Petal submenu
Timur/Barat (90°/270°) lebarnya dicap 88px supaya teks tidak
tertutup tombol sektor (\"IMAGE SIZE\" sempat tampil \"GE SIZE\");
nama lengkap tetap tampil di hub saat petal di-hover. (3) Membuka
overlay apa pun (termasuk Settings) menutup roda (`changed
overlay-view` → `radial-open = false`), jadi "live tanpa restart"
artinya: edit di Settings → roda dibuka lagi (hotkey) → langsung
tampil slot baru, tanpa restart aplikasi; roda membaca `Radial.Slots`
dari DB setiap kali dibuka.

### 19.8 Pelajaran teknis Fase 4 (26 Nov 2026)

- **Rantai persentase jatuh ke preferred-height.** `height:
  100%` / `vertical-stretch: 1` langsung di `Card` TIDAK
  mengembang (Sheets/Leaderboard terbukti live 2×: kartu
  hanya setinggi isi, void hitam di bawah). Membungkus Card
  dalam `Rectangle { vertical-stretch: 1; }` juga TIDAK
  mengembang. Pelajaran yang sama sudah ada di `main.slint`
  ~536 (konten dashboard pakai tinggi eksplisit). Perbaikan
  yang jalan: tinggi EKSPLISIT `max(300px, root.height -
  232px)` (Sheets) dan `max(330px, root.height - 195px)`
  (Leaderboard) — `max()` menjaga isi tidak terpotong bila
  `root.height` ternyata setinggi isi. `root.height` sendiri
  = tinggi window (800) — aritmetik eksplisit jalan,
  rantai persentase yang gagal.
- **Toolbox scroll tanpa merusak fill.** Tiap tab dibungkus
  `Flickable` (100%×100%) + layout dalam `height:
  max(parent.height, self.preferred-height)` — di layar
  tinggi kartu stretch mengisi area seperti sebelumnya
  (PREVIEW tetap ke y=707 di 1280×800, terverifikasi
  regresi 82); di layar pendek isi melebihi viewport dan
  bisa di-scroll (MULAI PsdBucin terjangkau di 520×600,
  69–71). `self.preferred-height` bisa dibaca di binding
  Slint (pola yang sama sudah dipakai `nama-card-layout.
  preferred-height`).
- **Esc mati saat FocusScope kehilangan fokus.** `KeyBinding`
  Esc di `keys-scope` hanya aktif bila scope memegang fokus;
  klik mouse tidak memberi fokus ke elemen mana pun (Btn =
  TouchArea), jadi begitu dashboard tersembunyi (overlay
  dibuka) / flyout dibuka, fokus hilang dan Esc + Ctrl+,
  mati — terverifikasi live: Esc tidak menutup radial maupun
  flyout, tapi Esc menutup Sheets saat TextInput sedang
  fokus. Perbaikan (`ui/main.slint`): `changed overlay-view
  => { keys-scope.focus(); }` + `changed show-flyout =>
  { if (root.show-flyout) { keys-scope.focus(); } }`.
  Terverifikasi: Esc menutup radial (54) dan mengembalikan
  dashboard dari Leaderboard (79). (Explorer aman:
  `open-explorer` memanggil `focus-list()` SETELAH
  overlay-view diset.)
- **Klik kanan ditelan TouchArea anak.** `toolbox-back-touch`
  / `sheets-back-touch` / `leaderboard-back-touch` adalah
  TouchArea latar, tapi TouchArea anak di atasnya (DropZone,
  LeaderRow) menelan klik kanan — klik kanan DI ATAS DropZone
  / baris tidak kembali ke dashboard (hanya celah kosong
  yang bisa). Perbaikan: `callback right-clicked()` +
  forwarding `pointer-event` right-down di `DropZone` dan
  `LeaderRow`, di-wire ke `root.back()` di 4 pemakaian
  DropZone + 5 LeaderRow. Terverifikasi live (21/25/31).
- **Uji 520×600 butuh ubah konstanta window.** `xdotool
  windowsize` TIDAK me-re-layout: ukuran AppWindow terikat
  ke `Design.window-width/height` (1280×800), jadi window
  X mengecil tapi isi tetap layout 1280 (terpotong). Cara
  uji: ubah sementara `window-width/height` di
  `ui/design.slint` → 520/600, build, uji, KEMBALIKAN ke
  1280/800 + build ulang (sudah dilakukan 26 Nov; pastikan
  tidak tertinggal 520 di commit).
- **Toast menutupi footer sementara di 520×600.** Toast
  diposisikan bottom-anchored; di tinggi 600px ia menutupi
  baris footer Leaderboard/Sheets selama 2,5 dtk. Layout
  di bawahnya sendiri muat (footer terbaca penuh setelah
  toast habis, 73). Kosmetik, bukan overflow layout.
- **sendkey2 `type`:** tanpa Shift (huruf jadi kecil) dan
  melewati spasi ("SDN RANCAIYUH I 2" jadi "sdnrancaiyuhi2")
  — artefak alat uji, bukan bug TextInput. Verifikasi edit
  tetap sah (indikator draft menyala).
- **Klik xdotool kadang gagal:** pakai `mousedown` +
  `sleep 0,4–0,5` + `mouseup` (bukan `click` polos);
  klik kanan kadang flaky — ulangi dengan hold 0,5 dtk
  atau pakai Esc (sesudah perbaikan fokus) untuk kembali.

### 19.9 Pertanyaan terbuka Fase 4 (untuk abeng — jangan ditanya ulang tanpa konteks)

1. Radial submenu TOOLBOX: 3 tab Mantra sudah benar, atau
   5 file `_tb_*.jsx` (klik = toast "dijalankan di
   Photoshop")?
2. Radial SEND-*: pertahankan 2 tab contoh ("Tab 1"/"Tab 2")
   sebagai placeholder, atau slot SEND langsung toast sampai
   DOC dibangun (Fase 5)?
3. Shift+Klik Tengah hanya jalan di celah latar dashboard —
   cukup sebagai sekunder, atau perlu shortcut keyboard
   tambahan?
4. Spreadsheet: pesan guard memakai nilai tersimpan yang
   di-hardcode ("dimuat: 'SDN RANCAIYUH I'") — sesudah
   Simpan, pesannya basi. Perlu dinamis?
   **TERJAWAB 27 Nov 2026 (dari source C#):** tidak ada
   hardcode — `SpreadsheetRowAnchorGuard.Describe`
   (SpreadsheetRowAnchorGuard.cs:63) sepenuhnya dinamis:
   nomor baris pertama yang mismatch + `ActualDisplay`
   (nilai baris di sheet saat ini) vs `ExpectedDisplay`
   (nilai saat dimuat), plus `"(dan N baris lain)"` bila
   lebih dari satu baris bergeser. Port sudah sama
   (`src/spreadsheet_guard.rs: describe`, terverifikasi
   klik 27 Nov: "baris 1 di sheet berisi '47276395',
   sedangkan yang dimuat '47276395'"). Catatan: yang
   ditampilkan adalah sel pertama non-kosong baris itu
   (`DisplayOf`), jadi bila sel yang berubah bukan kolom
   pertama, kedua nilainya bisa tampak sama — itu perilaku
   C# apa adanya, bukan bug port.
5. Spreadsheet: draft bertahan pindah overlay (mockup)
   vs C# yang membuang draft sel yang berubah saat
   reload — perilaku mana yang dipakai?
   **TERJAWAB 27 Nov 2026 (dari source C#):** premis
   pertanyaan SALAH — C# TIDAK membuang draft itu.
   `SpreadsheetDraftStore.Apply` (SpreadsheetDraft.cs:81):
   draft yang nilai aslinya sudah tidak cocok dengan sheet
   ("Sheet sudah berubah di sel itu: jangan timpa, simpan
   sebagai sisa") masuk `remaining`, dan
   `RestoreDraftsAsync` (SpreadsheetViewModel.cs:719)
   menulis ulang `remaining` ke penyimpanan. Draft hanya
   tidak DITERAPKAN ke grid saat reload, tapi tetap
   tersimpan dan dicoba lagi di reload berikutnya. Port
   sudah sama (`reload` → `remaining`, terverifikasi klik
   27 Nov: setelah Muat Ulang B1 menampilkan nilai baru
   sheet, draft tetap ada di `Spreadsheet.Draft`).
6. Spreadsheet: draft hanya di memori sesi — persistensi
   antar-sesi (SQLite?) atau cukup sesi?
   **TERJAWAB 27 Nov 2026 (dari source C#):** persist
   antar-sesi di SQLite. `PersistDraftsAsync`
   (SpreadsheetViewModel.cs:680) menulis JSON draft ke
   key `Spreadsheet.Draft` (`SpreadsheetDraftStore
   .StorageKey`); `RestoreDraftsAsync` membacanya kembali
   saat load. Port sudah sama (key `Spreadsheet.Draft`,
   persist tiap edit + tiap save/refresh, restore saat
   startup; terverifikasi: draft bertahan di DB setelah
   Muat Ulang dan setelah restart aplikasi).
7. Leaderboard: perunggu `#cd7f32` masih literal, belum
   token Design — tokenisasi nanti.
8. Data contoh: EDITING 24 / REVISION 7 (widget, diubah
   saat kerja Trello bersamaan) vs toast daftar "5 kartu" —
   angka mana yang benar? (lihat §19.5 butir 1).

## 20. Explorer (Build B / LANGKAH 3, 26 Nov 2026)

Overlay layar penuh `"EXPLORER"` (`ui/explorer.slint` + `ui/explorer-data.slint`
+ `src/main.rs`; wiring di `ui/main.slint` + `ui/logpanel.slint`).
Dibuka dari tab EXPLORER Log Panel (tombol "⧉ Buka Window Baru" → root
`D:\#GAWENA`; klik baris folder → folder itu; klik baris file → root).
Log Panel disembunyikan saat overlay terbuka. Ditutup via tombol × di
header, Esc (prioritas §20.6), atau klik kanan di latar overlay
(`explorer-back-touch`, TouchArea anak pertama root — arahan abeng
26 Nov 16:58, §10.11; BATCH dikecualikan).

### 20.1 Yang dibangun

- **Tab bar (maks 4):** tab = path folder; "+" tambah tab; × tutup tab
  (tab terakhir ditutup → overlay ikut tertutup; Ctrl+W pada
  satu-satunya tab tidak berbuat apa-apa). Satu tab unpinned →
  tampilkan nama folder aktif rata tengah sebagai judul (bukan tab bar).
  Pin via menu tab → badge 30px berisi inisial maks 2 huruf + warna
  palet 8 (`#F97316` oranye default, `#8B5CF6`, `#10B981`, `#3B82F6`,
  `#F43F5E`, `#FBBF24`, `#06B6D4`, `#EC4899`); pin memindah tab ke
  posisi 0. Menu tab (klik kanan badge / tombol ⋯): Pin Tab, Unpin Tab,
  Change Color (siklus 8 warna), Rename… (label 2 huruf), Close Tab.
  Back/Forward satu stack bersama antar tab (maks 10), dibersihkan
  saat ganti tab.
- **Path bar:** Back / Forward / Up / Refresh, address bar dual-mode
  (breadcrumb display-only — segmen TIDAK bisa diklik; klik permukaan
  → mode edit TextField + SelectAll, Enter commit hanya untuk folder
  yang dikenal — kalau tidak, error toast + batal — Esc batal),
  StatusSummary ("N items" / "N items, M selected"), tombol Cari
  (Ctrl+F). Up tidak bisa naik di atas RootPath (`D:\#GAWENA`); Up
  untuk folder generik = folder sebelumnya.
- **Sidebar Quick Access (120px, sembunyi bila lebar < 700px):**
  `D:\#GAWENA`, `27_SDN RANCAIYUH I`, `28_SDN BANTAR KAMBING 03`,
  `D:\#DATA ABENG\MASTER` — klik → navigasi; klik kanan item →
  "Remove Pin" (hapus + toast). Gear di bawahnya → Settings grup
  Explorer (`settings-group = "Explorer"`).
- **6 layout** (tombol teks Detail/Daftar/Thumb/Tiles/Split/List +
  shortcut Ctrl+Shift+1..6, disebut di toast saat ganti layout):
  Vertical (baris detail 26px: ikon + nama + ukuran + tanggal
  `dd MMM yyyy` + kolom Lokasi saat search), Horizontal (kartu
  ringkas, COLS 5), Thumbnail (grid kartu 140px, COLS 6; thumbnail =
  kotak warna + glyph), Tiles (kartu 240×56, COLS 3), Split (dua
  kolom satu scroll: kiri = grup ekstensi terbanyak — folder = grup
  "Folder" — kanan = sisanya; 1 grup → belah dua), **List (3 Des
  2026, item 3c — tambahan Rust atas permintaan abeng, C# TIDAK
  punya: baris ringkas 28px ikon 16 + nama, COLS 4, tanpa kolom
  ukuran/tanggal; menu konteksnya = varian Horizontal)**. **List
  dibaca ATAS-KE-BAWAH per kolom, lalu kolom berikutnya
  (column-major, ala Windows Explorer biasa — 3 Des 2026, feedback
  abeng 14:11): baris = ceil(jumlah item / 4), `row = pos mod
  list-rows`, `col = pos / list-rows`; BUKAN kiri-ke-kanan per
  baris.** Default
  Vertical. **TIDAK ADA tombol cycle-view-mode** (CycleViewMode
  sudah hilang di source kini — koreksi parent 26 Nov 17:13).
  Toolbar bisa disembunyikan (item 4, 3 Des 2026 — C# tidak punya):
  toggle "Show toolbar" di Explorer Settings, persisten DB
  `Configs.Explorer.ShowToolbar`; ruang toolbar tertutup daftar
  file. KIRIM KE FORJA dipin di tepi kanan toolbar (di luar
  Flickable) supaya tidak pernah terpotong di lebar sempit.
- **Sort (Name/Date/Type + Asc/Desc) + Group (None/Date/Type,
  default Date):** folder dulu, lalu shortcut (.lnk), lalu file — di
  semua sort; natural sort ("2" sebelum "10"); Desc membalik tiap
  kelompok terpisah. Group Date: Today → Yesterday → Earlier this
  week → Last week → Earlier this month → Last month → A long time
  ago (header tidak bisa dipilih).
- **Search:** TextField di header (Ctrl+F fokus); debounce 300ms
  (Timer, ketikan baru reset timer); rekursif (folder ini + subfolder);
  `*`/`?` literal; Enter = buka hit pertama; hasil menampilkan kolom
  Lokasi (nama folder induk); 0 hit → "Tidak ada hasil untuk …";
  status "Mencari…" saat debounce; cap 5000 + catatan "(dibatasi)"
  bila melebihi cap. Menutup search / pindah folder mengosongkan search.
- **Type-ahead:** ketik huruf/angka tanpa modifier saat daftar fokus →
  lompat ke item pertama yang namanya diawali buffer (case-insensitive,
  diputuskan di Rust); buffer reset bila jeda > 800ms; Esc mengosongkan.
  Implementasi: `FocusScope list-scope` + `key-pressed` + callback Rust
  `ex-typeahead` → `ta-index` → `select-index`. **Status: BELUM
  terverifikasi runtime** — Ctrl+F via injeksi key tidak membuka search
  saat startup (list-scope belum fokus; alur nyata via Log Panel
  memanggil `focus-list()`), sehingga type-ahead belum terbukti jalan;
  jangan klaim jalan sampai diuji dengan klik-daftar-dulu + ketik
  (lihat §20.5).
- **Preview (kanan, 280px; sembunyi bila lebar < 900px):** hanya SATU
  file terpilih — `.txt` isi penuh, `.docx` placeholder "(Preview for
  .docx: open with default app to view.)", file lain/folder/multi-select
  → panel tertutup.
- **Operasi file** (state lokal + toast + Task Monitor): New Folder /
  New File (dialog: TextField nama, Enter = buat, Esc = batal; file
  baru tanpa "." otomatis +.txt; folder baru langsung mode rename
  inline), Rename inline (F2 / ctx: hanya bagian nama di-select,
  ekstensi tidak ikut; Enter commit, Esc cancel), Delete (Recycle Bin,
  TANPA konfirmasi + toast), Permanent Delete (Shift+Delete — SELALU
  dialog konfirmasi), Duplicate (dialog stepper 1–100 → "x - Copy",
  "x - Copy (2)" …), Copy/Cut/Paste (cut: opacity 0.45 + payload cut
  terpisah lintas tab; cut+paste ke folder sama = no-op toast "Sudah
  di folder ini"; paste folder ke subtree-nya sendiri diblok; bentrok
  nama → "x - Copy"), Copy Path (multi-path newline; tanpa seleksi →
  CurrentPath), Select All (Ctrl+A), Undo (Ctrl+Z, maks 50 — §20.4).
  Pengaman: folder yang dibuka di tab lain + ancestor-nya tidak bisa
  dihapus (toast bila dicoba).
- **Buka file:** double-click / Enter — folder → navigasi; `.lnk` ke
  folder → navigasi ke target; `.jpg/.jpeg/.png` → toast aplikasi
  default; `.psd/.tif/.webp` → toast Photoshop smart-open; lain →
  toast aplikasi default; "Open with…" di ctx → dialog pilih aplikasi
  Windows (`rundll32 shell32.dll,OpenAs_RunDLL`); di luar Windows →
  toast "hanya tersedia di Windows".
- **Context menu item** (klik ⋯ / klik kanan, posisi di kursor,
  komponen bersama `CtxMenu`/`CtxItem` — §10.5; label Title Case):
  Open (**bold**), Open in New Tab (folder/drive saja), Open with…
  (file saja), Pin to Sidebar (folder/drive saja), Copy (Ctrl+C),
  Cut (Ctrl+X), Paste (Ctrl+V, disabled bila clipboard kosong),
  Rename (F2), Duplicate, Delete (merah), Permanent Delete, Copy
  Path, Copy Name, Batch Rename dari Clipboard, "BUAT MASTER" (bold,
  CAPS, di bawah separator) — **"BUAT MASTER" HANYA di Vertical/
  Horizontal/Split/List, TIDAK di menu background dan TIDAK di
  Thumbnail/Tiles** (spec §2.9). Horizontal DAN List TIDAK punya Open /
  Open in New Tab / Open with… (C# varian B) — gantinya Refresh.
  Split TIDAK punya Open in New Tab. Thumbnail/Tiles TIDAK punya
  menu item — klik kanan jatuh ke menu background (C#).
  Menu background (klik area kosong): Sort by ▸ (Name/Date/Type
  radio + Descending checkbox), Group by ▸ ((None)/Date/Type radio),
  Undo (Ctrl+Z, disabled bila tidak ada yang bisa di-undo —
  `ex-can-undo` dari Rust), Paste, Select All (tambahan Rust, C#
  tidak punya), New ▸ (Folder, Text File),
  Refresh (F5), "This Folder Only" (checkbox). Menu Quick Access
  (klik kanan item): Remove Pin.
- **"Kirim ke BATCH" (toolbar) + "BUAT MASTER" (ctx):** kirim folder
  ke BATCH (set `src-name` + `src-folders` sesuai folder itu +
  `has-manifest = true` + pindah ke tab BATCH + `overlay-view = ""`).
  Toast toolbar: "Dikirim ke BATCH: …"; toast ctx: "BUAT MASTER:
  \<folder\> → Batch (fase 1: manifest dibuat, template dibuka di
  Photoshop)". Folder sekolah A/B → 4 subfolder BATCH-nya; "1. PAS
  FOTO" → KELAS 1 B; folder generik → isi generiknya.
- **Task Monitor:** kartu mengambang pojok kanan-bawah (420px), muncul
  otomatis saat operasi background dimulai, tanpa mencuri fokus; badge
  COPY (biru) / MOVE (oranye) / DELETE (merah), nama file, progress
  bar + % + ukuran + kecepatan + ETA (Timer 120ms, +4/tick), tombol
  Batalkan (berjalan) / Coba lagi (gagal) / Hapus dari daftar; footer
  "Bersihkan yang selesai"; TIDAK menutup otomatis — hanya tombol ×.
- **Multi-select:** klik toggle item (tanpa batas, beda dengan BATCH
  maks 3); pil bawah-tengah "N items selected" bila > 1 terpilih.

### 20.2 Pendekatan sort/group (Slint tidak bisa sort array)

Dataset per folder SUDAH terurut per sort — `ExplorerData`
(`ui/explorer-data.slint`, digenerate `tools/gen_explorer_data.py`,
satu sumber kebenaran) berisi tabel kanonis per folder (urutan
name-asc) + permutasi indeks per sort (Name/Date/Type × Asc/Desc),
grup (Date/Type + array header), dan split. `ExplorerView` memilih
`disp-order` lewat properti perantara `ord-*` per varian, baru
diseleksi per sort/group. Natural sort dihitung di generator
(`natkey`: angka sebagai angka). Tanggal contoh relatif ke 26 Nov 2026.

### 20.3 Search + type-ahead di Rust

String Slint tidak punya `contains`/substring/index-of — operasi
string lewat callback Rust (`src/main.rs`): `ex-search` (substring
case-insensitive, scope subtree, urutan folder → link → file
name-asc, cap 5000 + `truncated`, hasil via properti in-out `sr-*`
termasuk `sr-paths` + `sr-half` untuk Split), `ex-typeahead` (prefix
case-insensitive di folder itu, urutan kanonis → `ta-index`),
`ex-add-txt-ext`, `ex-initials`, `ex-split-ext`, `ex-name-base`,
`ex-is-typeahead-char`. Tabel `EXPLORER_ITEMS` + `EXPLORER_SUBTREE`
ditempel dari `tools/explorer-data-rust.txt` (digenerate).

### 20.4 Undo maks 50 + cut terpisah (K2)

Stack undo 50 entri (`undo-kinds`/`undo-names`/`undo-extra`, array
52 elemen pola map-per-slot, `undo-count = min(count+1, 50)`).
Kind: `new`/`rename`/`copy`/`move`/`recycle` — recycle = info toast
saja ("Sudah di Recycle Bin — restore dari sana"); permanent delete
tanpa entri undo. Cut memakai payload TERPISAH dari copy
(`cut-names`/`cut-folder` vs `cb-names`/`cb-folder`/`cb-mode`),
item ter-cut opacity 0.45 dan bertahan lintas tab.

### 20.5 Yang disederhanakan / belum terverifikasi

- **Mutasi murni Slint, satu snapshot:** operasi file mengubah array
  tampil via pola "map per slot" + `live-mode`; setelah mutasi, urutan
  tampil = urutan array. Hanya SATU snapshot (`snap-*`, folder terakhir
  yang dimutasi) yang bertahan — pindah folder lalu kembali memuat ulang
  data kanonis dan mutasi di folder lain hilang. Keterbatasan mockup.
- **Type-ahead belum terverifikasi runtime** (lihat §20.1) — butuh uji
  klik-daftar-dulu + ketik; bila tidak jalan di Slint, catat sebagai
  pertanyaan terbuka, jangan pura-pura jalan.
- **Pin tab tidak persisten antar sesi** (tidak ada kunci
  `Explorer_PinnedTabs`; Slint tanpa I/O file — pin hidup di memori).
- **Unpin tidak mengurut ulang tab;** tab pin selalu di posisi 0.
- **Ikon bukan ikon sistem Windows asli** (glyph/emoji + kotak warna);
  Slint tidak bisa mengekstrak ikon shell.
- **Zoom ikon Ctrl+roda mouse TIDAK ada** — Slint 1.19 tidak punya
  event roda mouse di `TouchArea`.
- **Menu konteks posisi tetap** (x = lebar−280, y = 160, lebar 240),
  bukan di posisi kursor — supaya tidak menabrak header kolom
  (y awal 140 menabrak header, digeser ke 160 setelah screenshot).
- **Toolbar scroll horizontal di layar sempit** (Flickable): di 520px
  semua tombol tetap ada + label utuh, digeser — "Kirim ke BATCH"
  tercapai dengan scroll, bukan terpotong hilang.
- **Breadcrumb display-only** (segmen tidak bisa diklik).
- **Guard hapus** hanya mode browse (cek subtree dalam di mode search
  tidak diimplementasi).
- **Data contoh hero vs daftar Fase 3** (EDITING 24 vs 6, REVISION 7
  vs 5) — TIDAK diubah, tetap pertanyaan terbuka untuk abeng.
- **Master File Browser DITUNDA** (abeng 26 Nov 15:57) — tidak
  dibangun; tab MASTER Log Panel tetap daftar + toast.

### 20.6 Shortcut Explorer

| Aksi | Shortcut |
|---|---|
| Buka Log Panel tab EXPLORER | Ctrl+L (global, `keys-scope`; mekar lagi bila panel sedang ciut — item 11, 3 Des 2026) |
| Fokus address bar | Alt+D (`@keys(Alt + D)`; Ctrl+L dipakai Log Panel) |
| Fokus search | Ctrl+F |
| Rename | F2 |
| Buka item | Return |
| Undo | Ctrl+Z (maks 50) |
| Select all | Ctrl+A |
| Copy / Cut / Paste | Ctrl+C / Ctrl+X / Ctrl+V |
| Delete (Recycle Bin) | Delete / Ctrl+D (Ctrl+D paritas C# — item 11) |
| Permanent delete (konfirmasi) | Shift+Delete |
| Layout Vertical/Horizontal/Thumbnail/Tiles/Split/List | Ctrl+Shift+1..6 |
| New Window | Ctrl+N (global, `keys-scope` `main.slint` → proses kedua `--view=EXPLORER`; window lama tidak disentuh — 3 Des 2026, item 3a). **Window baru PURE Explorer saja, tanpa dashboard (3 Des 2026, feedback abeng 14:11, `is-explorer-window`): klik kanan latar tidak kembali ke dashboard (tidak ada dashboard), Esc/×/tutup tab terakhir menutup window (confirm-exit), bukan kembali.** |
| New Tab / Close Tab | Ctrl+T / Ctrl+W |
| Back / Forward / Up | Alt+Left / Alt+Right / Alt+Up; Backspace / Shift+Backspace (Backspace = permintaan abeng 2 Des; C# sengaja TIDAK mengikat Back) |
| New Folder / New File | Ctrl+Shift+N / Ctrl+Shift+T |
| Copy Path / Paste Path | Ctrl+Shift+C / Ctrl+Shift+V |
| Esc (prioritas) | dialog → tab-ctx → ctx → rename → addr-edit → search → buffer type-ahead → tutup overlay |

Esc global di `main.slint`: bila `overlay-view == "EXPLORER"` →
`explorer-view.esc-pressed()` (bukan langsung tutup overlay).

### 20.7 Responsif

- Lebar < 700px: sidebar Quick Access disembunyikan; 5 tombol layout
  tetap tampil (tanpa tombol siklus — CycleViewMode tidak dibangun).
- Lebar < 900px: preview disembunyikan.
- Toolbar: Flickable horizontal (lihat §20.5); KIRIM KE FORJA dipin
  di luar Flickable (selalu tampil penuh, 3 Des 2026); toolbar bisa
  disembunyikan via Settings ("Show toolbar", item 4).
- Menu konteks bersama `CtxMenu` mengikuti tema aktif termasuk Sakuga
  (sk-paper + outline sk-ink 2px, 3 Des 2026); dropdown command bar
  (New/Sort/View/Group) dijangkar di bawah tombolnya (sebelumnya
  muncul di pojok kiri atas karena tanpa x/y, 3 Des 2026).
- Path bar mengikuti "Show path bar" di SEMUA tampilan Explorer —
  termasuk bar breadcrumb tab FILES di panel samping (3 Des 2026).
- Log Panel disembunyikan saat overlay terbuka (overlay layar penuh
  seperti Settings) — keputusan Build B untuk 520px + Log Panel.

### 20.8 Verifikasi (26 Nov 2026)

- Build bersih (`cargo build` exit 0, Slint 1.19.1 + Rust 1.100).
- Screenshot (semua dibaca kembali + diperbaiki yang salah):
  `~/workspace/rust-gui-contoh/bmachine-slint-explorer.png` (Vertical
  1280×800), `bmachine-slint-explorer-thumb.png` (Thumbnail 1280×800),
  `bmachine-slint-explorer-search.png` (search "template" → 3 hasil +
  kolom Lokasi 1280×800), `bmachine-slint-explorer-ctx.png` (ctx menu
  + "BUAT MASTER" 1280×800), `bmachine-slint-explorer-taskmon.png`
  (Task Monitor COPY 40% 1280×800),
  `bmachine-slint-explorer-small.png` (520×600).
- Ctrl+L terverifikasi live via injeksi key X11 (`tools/sendkey2.c`,
  `XSendEvent` + `XSetInputFocus`): Log Panel tab EXPLORER terbuka.
- Keyboard search via injeksi key TIDAK membuka search saat startup
  (list-scope belum fokus) — search terverifikasi lewat state awal
  sementara + debounce timer; alur nyata (buka via Log Panel →
  `focus-list()`) memanggil fokus secara eksplisit.
- Temuan saat verifikasi + perbaikan: (a) `loc` hasil search folder
  generik sempat `D:\#GAWENA` — diperbaiki: path representatif gen =
  `D:\#GAWENA\08 AGUSTUS 2026`, loc = "08 AGUSTUS 2026"; (b) menu
  konteks y=140 menabrak header kolom → y=160; (c) toolbar meluber
  di 520px → Flickable horizontal; (d) window selalu 1280×800
  (`Design.window-width/height`) — screenshot 520×600 butuh override
  sementara ukuran window.
- Catatan lingkungan: service restart sempat mematikan Xvfb + menghapus
  `libxkbcommon-x11` (app panic) + isi `/tmp` — Xvfb dinyalakan ulang,
  `libxkbcommon-x11-0` di-install ulang dari apt cache (menunggu lock
  dpkg lepas dulu); alat uji keyboard kini disimpan persisten di
  `tools/sendkey2.c` (jangan hanya di `/tmp`).

## 21. Notch Hidup (Dynamic Bar rework — notch ala Nusa + Dynamic Island) — DIREWORK 27 Nov 2026 (abeng, 27 Nov 20:18–20:21)

Pill 560×46 yang SELALU menampilkan angka (`fd4ade3`) DITOLAK abeng 27 Nov 20:18 — maunya notch beneran. Referensi utama: **Nusa** (rama2555.github.io/nusa) — "a living notch for Windows", native Rust: pill hitam di atas-tengah, hover untuk membuka, maskot sepasang mata putih bercahaya yang muncul saat idle, tertidur, dan menyapa saat user kembali. TIDAK ada voice di Nusa — voice adalah tambahan kita sendiri.

### Perilaku

- **Notch minimal (mode Notch, default):** diam = pill 150×32 di TENGAH ATAS LAYAR (monitor utama, y=0), isinya maskot — sepasang mata bercahaya. **Warna pill mengikuti tema + kustom (3 Des 2026, item 6 — abeng: pill pink Sakuga TIDAK mengikuti tema; menggantikan aturan 28 Nov 2026 "pill selalu kustom, default hitam"):** penyebab pink di screenshot = `sync_design_tokens` (`src/theme.rs::apply_appearance`) memaksa pill pink `#FF2E63` + glow cyan `#22D3EE` saat preset Sakuga aktif, menimpa warna kustom user — padahal pink panas itu sendiri sudah dicabut dari Sakuga 2 Des 2026 (terlalu menor). Aturan baru, dihitung di SATU tempat (`apply_appearance`, helper `effective_island_color` + unit test): warna kustom user MENANG atas tema di SEMUA preset (termasuk Sakuga); bila hex kustom DIKOSONGKAN (Settings → Dynamic Island → "Warna pill" / "Warna aksen (glow)" → tombol "Ikuti tema", DB `Settings.Notch.PillColor` / `Settings.Notch.GlowColor` = ""), pill mengikuti tema — permukaan kartu tema (`Design.card-bg`: terang = putih, gelap = bg+8) — dan glow mengikuti aksen tema (`Design.accent`). Instalasi baru default = ikuti tema; nilai lama di DB (mis. `#000000`) tetap dibaca sebagai kustom (bukan dipaksa ikut tema). Reset tampilan mengosongkan kedua hex (persisten via `save_theme_to_db`). Mata/mulut diturunkan otomatis dari luminance warna pill EFEKTIF (Rec. 601, ambang 128 — pill gelap → mata putih `#ffffff`, pill terang → mata gelap `#111111`), pupil = warna pill itu sendiri. Panel mengembang mengikuti warna pill (bukan token tema langsung) — sejak rework 29 Nov panel SAMA di semua mode; karena warna pill-nya kini bisa mengikuti tema, panel ikut berubah saat ganti tema kecuali user mengunci warna kustom. Indikator timer fokus (ikon jam + teks waktu, compact + header panel) kini memakai `Design.accent` + tinta pill, bukan oranye hardcode `#ffa45b`/`#ffd1a8`. Dulu latar hardcode `#0d0d0d` + border putih 15% — pill nyaris tak terlihat di desktop gelap dan tetap hitam di mode Terang; lalu sempat mengikuti tema (commit 321210e) sebelum diganti kustom atas permintaan abeng ("mending diberi customisasi warna saja, defaultnya hitam saja") — kini gabungan keduanya: tema sebagai default, kustom sebagai override. **Border pill di tema Terang (3 Des 2026, item 3 — keputusan abeng: "pill terang di tema Terang boleh tambah border"):** pill bentuk "pill" kini ber-border 1px `Design.separator` HANYA saat tema terang (terang dikenali dari luminance `Design.app-bg` > 140 — rumus `is_light_rgb` yang sama dipakai `apply_appearance`; token Design disalin ke window bar saat dibuat + tiap ganti tema via `sync_design_to_bar`, jadi border ikut ganti tema secara live); tema gelap tetap tanpa border, bentuk pet (blob) dan notch (Path shoulder) tidak berubah, warna pill/glow + logika kustom-vs-tema (item 6) tidak disentuh. Border berlaku untuk pill compact maupun panel mengembang (satu Rectangle latar yang sama). **Pin layar (27 Nov 2026, abeng 22:44 + 22:57):** notch NEMPEL di tengah atas monitor ala Nusa/macOS Dynamic Island — window utama dipindah/diresize, notch TIDAK ikut bergerak; berlaku untuk mode Notch DAN mode Pet, keduanya melayang di atas semua window (window-nya sendiri sudah `always-on-top: true`). Panel mengembang (560px) juga tetap terpusat di tengah layar. Implementasi: ukuran layar dari `rdev::display_size()` (sudah dependensi, tanpa crate baru) — Windows = monitor utama (`GetSystemMetrics` SM_CXSCREEN/SM_CYSCREEN), Linux = ukuran display X; bila display tak terbaca, fallback ke tengah window utama (perilaku lama). Posisi dihitung lewat `centered_x(lebar_wadah, lebar_bar)` di `src/main.rs` + `recenter_notch` (dipakai saat mengembang/mengecil). Multi-monitor Linux: `display_size()` mengembalikan bounding box virtual, jadi "tengah layar" = tengah bounding box — per-monitor (RandR) belum dipakai.
- **Hover mengembang:** mouse di-hover → window membesar 560×(pill + 8 + panel) dan menampilkan 4 chip angka widget dashboard (EDITING/REVISION/LATE/POINTS — sumber data SAMA dengan dashboard, disalin tiap 2 detik oleh timer sinkronisasi Rust, tidak ada angka baru) + baris kontrol volume OS + daftar notifikasi (maks 5 terbaru) + footer "Buka Dashboard". Mouse menjauh → mengecil lagi (tutup tertunda 400 ms; hover-hold counter supaya panel tidak berkedip saat kursor pindah antar elemen).
- **Auto-hide (28 Nov 2026, ref layzee / Dynanotch, abeng 28 Nov 11:58–11:59):** tiga tingkat, timer Rust 500 ms (`_bar_autohide_timer`, satu-satunya otoritas hide/show) membaca mode notch + status layar depan + toggle tiap tick. **Normal:** pill tampil seperti biasa. **Window depan maksimal (bukan fullscreen):** notch mengecil jadi GARIS tipis 150×4 warna `Design.separator` di tengah atas — tidak menutupi tombol close tab, tidak bisa di-hover untuk mengembang (`bar-touch` disabled saat garis). **Fullscreen (video/game):** notch HILANG TOTAL (`w.hide()`) dan TIDAK muncul walau mouse ke area atas; muncul lagi saat keluar fullscreen (restore + `recenter_notch`). **Mode Avatar Pet tidak ikut mengecil/hilang saat maksimal** — pet tetap tampil penuh 84×84 (hanya fullscreen yang menyembunyikannya). Toggle "Auto-hide" di Settings → Dynamic Island → Behavior (default ON, hijau; DB `Settings.Notch.AutoHide`, Bool); saat OFF, perilaku lama (notch selalu tampil). **Batas jujur:** pemicu tingkat-2 adalah "window depan MAKSIMAL", BUKAN "video sedang diputar" — deteksi video beneran butuh Windows SMTC (`GlobalSystemMediaTransportControlsSessionManager`, WinRT/COM), belum diimplementasikan (crate `windows` tidak ada di cache offline; COM/WinRT tidak bisa dites dari VM Linux ini). Konsekuensinya: browser windowed yang memutar video tetap menampilkan pill penuh; aplikasi maksimal apa pun (bukan cuma browser) mendapat garis tipis. Deteksi fullscreen di Windows = rect foreground window menutupi seluruh monitor (bandingkan dengan work area untuk maksimal, toleransi frame tak terlihat ~8px); di Linux = x11rb `_NET_ACTIVE_WINDOW` + `_NET_WM_STATE` (FULLSCREEN / MAXIMIZED_VERT+HORZ), fallback geometri + window terbesar yang terlihat (dipakai di Xvfb tanpa WM). Logika murni di `src/fullscreen.rs` (`decide_bar_display`, `classify_rect`, `classify_coverage`) + unit test. Drag notch untuk reposisi dan hover-sengaja (bukan fly-over) dari video yang sama TIDAK dikerjakan di sini — ide terpisah.
- **Maskot hidup:** mata berkedip (timer 3,4 detik, tutup 140 ms); pupil mengikuti kursor saat di-hover; idle 45 detik → mata tertutup (tidur); hover kembali setelah tidur → mata membesar menyapa 1,6 detik. Semua transisi mata/mulut dianimasikan 250 ms ease-in-out (Slint `animate`).
- **Gaya mata (27 Nov 2026, abeng 21:08 — ref `~/workspace/pet-refs/eyes-ref.gif`):** bentuk mata maskot bisa dipilih di Settings → Appearance → Notch ("Gaya mata", OptionChips): **Nusa** (oval putih bercahaya + pupil hitam, bawaan), **Baymax** (dua titik putih yang dihubungkan garis horizontal — di GIF referensi titik + garisnya HITAM di atas latar terang, tapi di atas pill hitam BMachine warnanya DIBALIK jadi putih supaya terbaca), **Bulat** (lingkaran putih besar + pupil, tanpa glow). Gaya berlaku ke mata notch (pill minimal + panel mengembang) DAN mata blob pet bawaan — BUKAN sprite PetDex (sprite adalah wajahnya sendiri, gaya mata tidak memengaruhinya). Ukuran mata (eye-w/eye-h) tetap dihitung dari mood (idle/happy/surprised/tidur/kedip) sehingga SEMUA animasi yang sudah ada tetap jalan di semua gaya: kedip (mata menciut jadi garis 2px), pupil ikut kursor (gaya Nusa/Bulat: pupil bergeser ±3px; gaya Baymax: titiknya sendiri yang bergeser ±3px karena tidak ada pupil), tidur (garis 2px — di Baymax menyatu dengan garis penghubung jadi satu garis panjang), sapaan (mata membesar). Simpan di DB key `Settings.Notch.EyeStyle` (nilai tak dikenal → "nusa" via `valid_eye_style()`); berlaku live tanpa restart (bar yang sedang tampil di-set ulang lewat `open_dynamic_bar_window`, sama seperti mode notch/pet). Implementasi: komponen `MascotEyes` (sepasang mata + garis Baymax di belakang mata) di `ui/windows.slint`, menggantikan dua instans `MascotEye` yang terpisah; `MascotEye` menerima prop `eye-style` (glow hanya Nusa, pupil hanya bukan-Baymax, "bulat" memaksa lingkaran diameter = sisi terpanjang).
- **Mode Avatar Pet (Settings → Appearance → Notch):** maskot jadi avatar bulat 84×84 yang bisa di-drag ke mana saja; bergerak sendiri (wander) dengan glide halus — timer 120 ms, tiap tick bergerak 8% dari sisa jarak, dibatasi 1–5 px/tick (ease-out, maks ~41 px/detik, BUKAN lompat); target baru tiap 4–8 detik / saat sampai, min 60 px dari posisi sekarang, selalu di dalam LAYAR (bukan window utama lagi — diubah 27 Nov 2026, pin layar); tidak wander saat di-hover, saat panel mengembang, atau 5 detik setelah di-drag. Posisi default pet (belum pernah di-drag) = tengah atas layar, y=60. Posisi pet tersimpan di SQLite (`DynamicBar.X`/`DynamicBar.Y`) dan dipulihkan saat dibuka lagi. Mode notch selalu di tengah atas layar (posisi tidak disimpan).
- **Ekspresi pet (blob bulat, ref `~/workspace/pet-refs/`):** wajah = mata + mulut putih saja (bukan pixel-art). idle: mata bulat + mulut garis kecil; happy (sapaan / poin bertambah): mata sipit + mulut senyum; surprised (kartu baru masuk): mata besar; sleepy: mata garis + mulut titik; running (BATCH jalan): mata fokus agak sipit + mulut garis datar; waiting (Fase 1 menunggu "Lanjutkan"): mata melebar + mulut "o" harap; failed (tugas gagal): mata sayu setengah tertutup + mulut garis kecil; review (tugas selesai, menunggu QC): mata besar memperhatikan + mulut garis pendek. Mood event bertahan 3–5 detik lalu kembali idle — kecuali waiting (30 mnt, sampai user lanjutkan/batalkan Fase 2); tidur/sapaan dihitung di Slint. **SYARAT TEGAS abeng: gerakan HARUS smooth** — ekspresi di-interpolasi (animate 250 ms), posisi di-glide (timer 120 ms), jangan patah-patah.
- **Voice (Windows SAPI, offline, gratis):** maskot mengucapkan kalimat pendek saat event — kartu baru masuk ("Ada kartu baru masuk di EDITING.") dan poin bertambah ("Poin bertambah menjadi 4300.", angka polos tanpa pemisah ribuan). Throttle 1,5 detik antar ucapan. Pengaturan di Settings → Appearance → Notch: on/off, pilih suara (ComboBox, "Otomatis (Indonesia bila ada)" = voice id-ID bila ada, kalau tidak ada voice pertama sistem), volume 0–100, tombol "Tes suara". SAPI hanya ada di Windows — semua kode voice di-gate `cfg(target_os = "windows")` dengan stub di OS lain supaya build Linux lolos. **Voice HANYA bisa dites di PC Windows abeng, bukan di Linux — belum terbukti bunyi.**
- **Kontrol volume OS di panel mengembang** (abeng 27 Nov 20:41 — shortcut radial volume DIBATALKAN, diganti ini): slider + ikon mute + teks persen. Windows: Core Audio `IAudioEndpointVolume` via PowerShell inline C#; Linux: `pactl` (PulseAudio) lalu `wpctl` (PipeWire); bila tidak ada server audio → slider dinonaktifkan (tampil "—"), bukan error. Set volume di-debounce 150 ms (hanya nilai terakhir yang diterapkan ke OS); semua pemanggilan subprocess ber-timeout supaya UI tidak blokir.
- **Yang dipertahankan dari `fd4ade3`:** logika notifikasi (`record_list_sync` / `record_points`, maks 3/sync, maks 10 disimpan, 5 terbaru ditampilkan, hanya di memori sesi); klik chip → tampilan terkait di window utama; klik baris notifikasi → tampilan terkait; klik kanan → tutup (`Settings.DynamicBar.Visible=false`); toggle buka lagi dari flyout profil; tema ikut preset aktif via `sync_design_to_bar` (15 token, saat dibuka + saat tema diterapkan + tiap tick 2 detik); klik diproses di `pointer-event(up)` supaya drag tidak memicu aksi; buka ulang = window baru (reuse hide→show tidak andal di Slint).
- **Panel mengembang saat di-drag** (mode pet): posisi panel ditahan di dalam LAYAR (clamp x ≤ lebar_layar−560, y ≤ tinggi_layar−420 — dulu: window utama, diubah 27 Nov 2026, pin layar); drag saat panel terbuka = posisi baru pet (tidak dikembalikan ke posisi sebelum mengembang).
- **Taskbar (30 Nov 2026, PR #1 abeng — "harusnya 1 aplikasi"):** Dynamic Bar TIDAK tampil sebagai entri taskbar sendiri — hanya main window yang tampil. Caranya (Windows): `WS_EX_TOOLWINDOW` via `hide_window_from_taskbar` di `src/main.rs` (FFI user32 mentah, pola `force_radial_to_front`; dipanggil sesudah `show()` tiap buka — bar dibuat baru tiap buka). Perilaku yang sama diterapkan ke window mengambang/transien lain (paritas C# `ShowInTaskbar=false`): RadialMenuWindow, FlyoutWindow, PopupListWindow, ThemePopupWindow (judul ketiganya diganti jadi unik "BMachine — Flyout/Popup/Theme" supaya `FindWindowW` tidak salah menemukan main window yang sama-sama berjudul "BMachine"). Jendela DOKUMEN tetap tampil di taskbar (BatchWindow terlepas, DocWindow, CardListWindow, ToolboxWindow, SpreadsheetWindow — C# CardListWindow juga tampil). **Batasan jujur:** efek taskbar Windows TIDAK bisa dibuktikan dari Linux/Xvfb (tidak ada taskbar Windows) — yang bisa dibuktikan di Linux hanya bar tetap berfungsi (pill, hover, auto-hide) + tidak ada regresi; verifikasi taskbar sungguhan menunggu PC abeng.

### PetDex — loader (SELESAI 27 Nov 2026, commit `pet:`)

Pet bisa dari PetDex (petdex.dev) — model seperti skill di Hermes (install/tambah/hapus paket): galeri publik 5340+ pet, gratis, kode MIT, API manifest terbuka tanpa login (`https://petdex.dev/api/manifest` → redirect ke `https://assets.petdex.dev/manifests/petdex-v1.json`, tiap entri: slug, displayName, submittedBy, spritesheetUrl, petJsonUrl, zipUrl, spriteVersionNumber). Satu pet = folder berisi pet.json + spritesheet (WebP/PNG); grid atlas 8 kolom × 9 baris (v1) atau 8×11 (v2), frame 192×208; 9 state per baris, urutan: idle, running-right, running-left, waving, jumping, failed, waiting, running, review. pet.json minimal (id, displayName, description, spriteVersionNumber, spritesheetPath) — frame count/timing adalah konvensi format, diambil dari renderer open-source PetDex (`petdex-core/src/animation.rs`, MIT): Idle 6 frame [280,110,110,140,140,320] ms, RunningRight/Left 8 [120×7,220], Waving 4 [140×3,280], Jumping 5 [140×4,280], Failed 8 [140×7,240], Waiting 6 [150×5,260], Running 6 [120×5,220], Review 6 [150×5,280]. Install = tambah folder ke `<APPDATA>/BMachine/Pets/<slug>/` (unduh pet.json + spritesheet, BUKAN zip — tidak ada crate `zip` offline); hapus = hapus foldernya; tanpa akun/sinkronisasi PetDex. Tampilkan kredit pembuat (submittedBy) + link ke halaman pet (`https://petdex.dev/pets/<slug>`, tombol "Buka" di daftar); kebanyakan pet fan art, jangan diklaim sebagai milik BMachine. **Perangkap nyata:** galeri mengirim `submittedBy: null` di sebagian entri — `#[serde(default)]` tidak menerima null eksplisit, jadi semua field String/u32 manifest + pet.json di-parse dengan deserializer toleran-null (`de_null_string`/`de_null_u32` di `src/petdex.rs`); tanpa ini parse seluruh manifest gagal ("error decoding response body"). **Geometri sheet TIDAK diambil dari manifest** — field `spriteVersionNumber` manifest bisa basi/salah (Boba: manifest bilang v1, sheet aslinya v2 8×11); geometri selalu diturunkan dari sheet yang sudah di-decode (lebar % 8 == 0, tinggi % 208 == 0, baris ≥ 9).

- **UI:** Settings → Appearance → Notch → "Pet": ComboBox pet aktif ("Blob bawaan" + pet ter-install), field slug/nama + tombol Install (busy "Mengunduh…", unduhan di thread sendiri), daftar `PetRow` (nama + "oleh pembuat" + Buka + Hapus; klik baris = jadikan aktif). Pet aktif tersimpan di DB key `Settings.Notch.Pet` ("" = blob), berlaku langsung tanpa restart.
- **Renderer:** sheet di-decode sekali saat pet dipilih (crate `image`, WebP/PNG → RGBA8 → `slint::Image::from_rgba8`), tampil sebagai satu `Image` di dalam `clip: true` 84×84, digeser per frame (kolom × lebar-frame, baris × tinggi-frame); satu frame tampil setinggi pill pet (84px), lebar ikut rasio frame (192×208 → ~77px). Sprite menggantikan wajah blob hanya di mode pet; pill notch tetap bermata blob.
- **Animasi + mapping state (TANPA sistem mood baru):** timer Rust 50 ms memajukan `PetAnimationEngine` (port `petdex-core`: `set_state` reset ke frame 0, `tick(dt)` maju per durasi frame, looping); bergerak (dx window ≠ 0) → RunningRight/RunningLeft sesuai arah; diam → `PetState::from_mood` (happy → Waving; surprised → Jumping; running → Running; waiting → Waiting; failed → Failed; review → Review; selebihnya Idle; tidur juga Idle — baris idle sudah berisi frame mata terpejam). Mood diisi timer executor BATCH 200 ms lewat kanal `pet_mood_until` yang sama (`set_pet_mood`): ada pesan masuk saat run jalan → "running" (disegarkan tiap aktivitas, kedaluwarsa 10 dtk); run selesai → "failed" 5 dtk + suara SAPI "Ada tugas batch yang gagal." (ada root gagal — DIDAHULUKAN atas waiting: Fase 1 yang selesai tapi ada root gagal tetap masuk WaitingSave di state tugas, tapi pet menunjukkan "failed"), "waiting" 30 mnt (Fase 1 masuk WaitingSave tanpa root gagal / Fase 2 dibatalkan), "review" 5 dtk (selesai bersih); dihentikan user → tanpa mood (idle). **TIDAK ada fade opacity antar state** — percobaan awal (opacity 0 → 1, 200 ms) membuat sprite tidak pernah terlihat: state berbalik Idle ↔ Running tiap langkah wander (~100 ms) sehingga `fade_until` selalu di-reset; yang membuat animasi smooth adalah durasi per-frame engine (tidak ada frame yang dilewat/dilompati) + wander yang sudah di-ease.
- **File:** `src/petdex.rs` (manifest, install/hapus, decode, engine + 8 unit test + 1 test live `#[ignore]`), `src/main.rs` (`PetRuntime`, `apply_pet_to_bar`, `refresh_pet_lists`, timer frame 50 ms, 4 handler Settings), `ui/windows.slint` (props `pet-sprite*` + render sprite di `DynamicBarWindow`), `ui/settings.slint` (`PetRow` + grup Pet), `ui/main.slint` (props `app-pet-*` + callback). Dep `image 0.25` (`default-features = false`, fitur `webp` + `png`).

### File

- `src/petdex.rs` — loader + renderer PetDex (manifest, install/hapus, decode sheet, `PetAnimationEngine`); lihat § PetDex di atas.
- `src/voice.rs` — SAPI via PowerShell `System.Speech`; `VoiceConfig`, throttle 1,5 detik, `pick_default_voice` (id-* dulu), `list_voices`, `speak_event`/`speak_test`.
- `src/volume.rs` — Core Audio (Windows) / pactl / wpctl (Linux); `get_volume` / `set_volume` (debounce 150 ms) / `set_muted`; parser output + unit test.
- `ui/windows.slint` — `MascotEye` (mata + glow + pupil, blink 3,4 detik, tidur 45 detik, sapaan 1,6 detik), `VolumeSlider`, `DynamicBarWindow` (mode notch 150×32 / pet 84×84; panel mengembang: 4 chip + volume + notifikasi + footer).
- `ui/settings.slint` + `ui/main.slint` — seksi "Notch" di grup Appearance (mode, suara on/off, pilih suara, volume, tes suara); properti `app-notch-*`.
- `src/main.rs` — `open_dynamic_bar_window` (mode-aware), `recenter_notch`, `refresh_bar_volume`, timer wander halus 120 ms, mood event (`pet_mood_until`), handler `on_notch_settings_changed` / `on_test_notch_voice`, pemuatan `Settings.Notch.*` saat startup.

Referensi (dari catatan awal):
- **Nusa** (rama2555.github.io/nusa) — notch hidup di atas layar Windows 10/11: musik + lirik sinkron, timer Pomodoro, file shelf, todo, jadwal sholat, clipboard, widget; native Rust, ~30 MB, 0% CPU saat idle.
- **Oyenza Studio** (studio.oyenza.com, via Threads @lucacadl 25 Okt 2026) — "A living notch", Windows + Mac; contohnya panel Prayer (Subuh/Dzuhur/Ashar/Maghrib/Isya + Qibla).
- Referensi Threads kedua (share/Hn2U2xEMY, dikirim 26 Nov 19:19) — **Dynamic Edge** (Threads @eyuel_eng 10 Nov 2026, "Dynamic Edge - The Dynamic Island for Windows"): WinUI 3 + Windows App SDK, media controls, clipboard history, app/folder launcher, timer, volume, lirik sinkron (bisa pop-out jendela sendiri), gratis di Microsoft Store.

## 22. Sistem Tema — preset terkurasi ala Omarchy (abeng, 27 Nov 19:02–19:06)

Customisasi BMachine mengikuti model Omarchy OS (DHH — Arch +
Hyprland, "omakase"): default opinionated yang langsung jadi,
ringan, sekali klik ubah seluruh aplikasi secara konsisten.

- **Satu tema = satu palet penuh.** `src/theme.rs::ThemePalette`
  (id, nama, mode, accent, bg, fg, editing, revision, late,
  points, widget-style) + `builtin_presets()` — 6 preset
  terkurasi: `bmachine-dark`, `bmachine-light`,
  `catppuccin-mocha`, `emerald-studio`, `sakuga`,
  `sakuga-light` (§22.1). Dihapus 3 Des 2026 (abeng, batch
  feedback item 13): Spider Red, Gwen Pink, Armor Red,
  Midnight Black (Midnight OLED di port), Symbiote Black —
  DB lama yang masih menyimpan nama/id itu dipetakan ke
  `bmachine-dark` saat dimuat (`legacy_preset_id` +
  fallback di `load_theme_from_db`).
  Definisi palet SATU tempat di Rust — Slint hanya memanggil id.
  **Gaya latar widget per preset** (bagian dari palet, 27 Nov
  2026 — C# tidak punya padanan, invensi port): solid =
  `bmachine-dark`, `bmachine-light`; gradient =
  `catppuccin-mocha`, `sakuga`; glass = `emerald-studio`.
  `outline` tidak dipakai preset bawaan lagi — tetap tersedia
  untuk tema user / pilihan manual. Lihat §8 untuk arti
  keempat gaya (solid/gradient/glass/outline) dan bedanya
  dengan pola latar widget (`widget-bg`: doodle/dots/impulse/
  none — motif dekorasi, BUKAN permukaan).
- **Satu palet dibaca semua permukaan.** `apply_appearance()`
  menurunkan SEMUA token global `Design` (warna, `cat-*`, font,
  spacing, radius) dari properti AppWindow; dashboard, nav,
  Settings, Trello, spreadsheet, dialog, radial, log panel, splash
  dan flyout membaca token yang sama — tidak ada warna hardcode
  per permukaan. Preset mengatur juga 4 warna widget
  (`Design.cat-editing/revision/late/points`). **Sinkronisasi
  antar-window (28 Nov 2026, celah tema #13 ditutup):** tiap window
  OS punya instance `Design` sendiri, jadi token disalin eksplisit
  lewat `theme::sync_design_tokens()` (semua token yang diturunkan
  `apply_appearance()` + paket ikon) — dipanggil saat window
  sekunder dibuat/dibuka-ulang (di dalam `push_chrome_to_*`) DAN
  tiap handler tema (`on_apply_appearance`,
  `on_reset_appearance`, `on_apply_theme_preset`,
  `on_apply_user_theme` → `sync_chrome_to_windows`); bar/radial/
  task punya `sync_design_to_bar/radial/task` sendiri. Tanpa ini
  window yang sudah terbuka (atau baru dibuka) ketinggalan tema
  aktif — terverifikasi GUI: CardList ikut Terang saat dibuka dan
  ikut Gelap secara live saat tema diganti.
- **Picker di grup Appearance** (`ui/settings.slint`): tiap preset
  satu `ThemeRow` + preview 4 titik (aksen, revisi, bg, fg) +
  ✓ saat aktif. Di bawahnya: **Tema saya** (tema buatan user),
  **Kepadatan** (Compact/Normal/Comfortable — C#
  `Settings.UiDensity`), **Warna widget** (C# `Settings.Color.*`),
  **Pola latar widget** (`widget-bg`: doodle/dots/impulse/none —
  motif dekorasi di atas kartu), **Gaya latar widget**
  (`widget-style`: Solid/Gradien/Kaca/Outline — permukaan
  kartu; pilih manual = override, preset jadi `custom`). Preview
  miniatur di bawah ikut gaya widget aktif.
- **Tema user = override berlapis.** Simpan snapshot tampilan
  saat ini dengan nama → masuk picker (id `user:<slug>`).
  Ubah warna manual saat tema aktif → preset jadi `custom`
  (tema tersimpan tidak berubah sampai disimpan ulang dengan nama
  yang sama). Hapus via × di barisnya; bila tema yang dihapus
  sedang aktif → kembali ke `custom`.
- **Persistensi (SQLite, `KeyValueStore`).** Preset bawaan:
  `Appearance.Palette` (kompatibel C# — DB lama yang masih
  menyimpan nama/id tema yang dihapus, mis. `"spider"`,
  dipetakan ke `bmachine-dark` saat dimuat) +
  `Settings.ThemePreset`;
  mode `Settings.Theme`; aksen `Settings.Accent`; bg
  `Appearance.Background.Dark/Light`; fg `Settings.Foreground`;
  widget `Settings.Color.Editing/Revision/Late/Points`; density
  `Settings.UiDensity` (Compact/Normal/Comfortable); **gaya
  latar widget `Settings.WidgetStyle`** (`"solid" | "gradient" |
  "glass" | "outline"`, default `"solid"`, nilai tak dikenal →
  `"solid"` via `valid_widget_style()`); tema user
  `Settings.Theme.UserThemes` (satu key, JSON array — tiap tema
  menyimpan juga `widget_style`). Nilai C#
  dikutip JSON dan berawalan alpha `#FF`/`#AARRGGBB` — loader
  mengupas keduanya (`unquote`, `normalize_hex`).
- **RINGAN:** tema hanya palet + token — ganti instan, tanpa
  aset, tanpa restart.

**ATURAN TANPA-RESTART [MENGIKAT — abeng, 27 Nov 19:06]:**
apapun yang diganti user di Settings HARUS langsung berlaku TANPA
restart aplikasi. Di C# masih ada pengaturan yang baru berefek
setelah restart — port harus lebih baik. Mekanisme: setiap
perubahan memanggil `appearance-changed()` → `apply_appearance()`
→ token `Design` → seluruh UI ikut berubah; simpan ke SQLite di
belakang layar. JANGAN pernah meminta/menunggu restart.
Untuk audit: opsi Appearance C# (palet, mode, density, aksen,
warna widget) di C# sendiri sudah live via property-changed
handler; yang butuh restart di C# adalah **import database**
("Import SUCCESS! Please RESTART App." — port sudah
mengatasinya di P0 dengan VACUUM INTO tanpa restart) dan
**update aplikasi** (ganti biner — wajar butuh restart).
`Reset ke Default` mengembalikan SEMUA ke BMachine Dark
(termasuk 4 warna widget + density Normal + gaya latar widget
Solid + pola doodle).

**Pola binding TextField (jebakan Slint):** binding satu arah
`text: root.xxx` PUTUS saat user mengetik (assignment ke properti
ter-binding memutuskan binding-nya) sehingga perubahan
programatik sesudahnya (preset / normalisasi / pengosongan field)
tidak tampil lagi. Semua field hex Appearance + field nama tema
WAJIB pakai `<=>` (dua arah) — lihat komentar di `TextField`
(`ui/design.slint`) dan `WidgetColorRow`.

**Pill nav terpusat (bug 27 Nov 19:03, diperbaiki):** NavTab
40*scale harus sama tinggi dengan slotnya di pill-content —
padding vertikal pill-content 2*scale (slot 40*scale). Jangan
ubah tinggi NavTab. Terukur: tengah pill = tengah kapsul (0px).

**Posisi pill nav (27 Nov 20:04, abeng — koreksi 19:54):** kelompok avatar + gap `nav-gap` 12px*scale + kapsul HOME/BATCH TETAP berdekatan, tapi KESELURUHAN kelompok dipusatkan di bar atas (spacer stretch di depan DAN di belakang kelompok) — BUKAN nempel kiri ("aneh", 20:04) dan bukan kapsul saja di tengah. **Sejajar vertikal (aturan abeng 20:19 — satu garis tengah):** avatar 44px*scale, SAMA tinggi dengan kapsul (dulu 40px — top-aligned di slot 44*scale sehingga tengahnya naik ~3px, terukur pixel). **Bentuk avatar = bentuk tombol navigasi (abeng 29 Nov 2026):** radius avatar ikut `nav-pill-radius` (master style dashboard — Capsule 999px / Rounded 10px / Flat 4px, Sakuga 6px), dibatasi setengah sisi avatar (`min(nav-pill-radius, 22px*scale)`) supaya tetap bulat di tema capsule — pola yang sama dengan highlight NavTab dan panel flyout nav-expand. Sinkron style dashboard ke SEMUA nav button (termasuk tab Trello yang masih pakai style TrelloNavigation.axaml sendiri) = pekerjaan NANTI, bukan bagian tugas ini. Flyout profil menempel avatar lewat `avatar-btn.absolute-position` (x dan y — bukan hardcode lagi, avatar pindah ke tengah dan tingginya berubah).

**Flyout profil (redesain 27 Nov 19:04):** posisi TETAP menempel avatar (`x` dan `y` dari `avatar-btn.absolute-position` + jarak 8px*scale di bawah avatar). Isi:
header (avatar 48px + nama + sapaan jam), grup APLIKASI
(Terminal + Toggle, Settings + shortcut `Ctrl+,`), grup LAINNYA
(Laporkan Bug, Log Out merah), footer (versi + status update
`Terbaru` / `Pembaruan tersedia`). Item = komponen `FlyoutItem`
(`ui/design.slint`): ikon + label + ekor (hint/Toggle), hover
`bg-hover`, ikut aturan ikon+teks §7.

## 22.1. Tema spesial Sakuga — preset ke-5 + burst (abeng, 27 Nov 19:45 "gas")

Preset `sakuga` (mode dark, widget-style gradient): aksen
`#8B5CF6` (ungu violet — dulu pink `#FF2E63`, diganti 2 Des 2026
karena pink terlalu menor; ungu sebagai aksen saja, bukan warna
penuh/solid — dynamic bar tetap warna pill kustom), bg `#0E0E13`,
fg `#F5F5F0`, EDITING `#8B5CF6`, REVISION `#FFC700` (kuning),
LATE `#FF3B30`, POINTS `#22D3EE` (cyan). Dipilih seperti preset lain (Settings → Appearance →
dropdown tema), berlaku langsung tanpa restart, tersimpan di
`Settings.ThemePreset` + `Appearance.Palette` dan bertahan setelah
restart (terverifikasi GUI 28 Nov 2026).

**Rework PR #13 (30 Nov 2026, abeng: tema "benar-benar jauh dari
contoh")** — contoh yang dimaksud = galeri
https://sakuga-vfx.vercel.app/gallery/ (library SAKUGA React,
github.com/finktheartist/sakuga-vfx; dibaca 30 Nov 16:52, 12
komponen). Bahasa gaya galeri yang diadaptasi ke DUA mode
(arahan abeng 16:53: komponen BISA hitam saat mode dark — rework
tidak memaksa putih galeri): outline tebal, shadow offset,
label bold miring, spring squash-and-stretch + overshoot, burst
asap/kristal, huruf manga halftone, palet ungu-pink-biru. Token
baru di `Design` (`sk-active`, `sk-ink`, `sk-shadow`,
`sk-purple`, `sk-paper`, `sk-reduce-motion`) diisi Rust dari
`theme::sakuga_tokens(preset)` di `apply_appearance` dan
disalin ke window sekunder via `sync_design_tokens`:
- Sakuga Dark: outline TERANG `#F5F5F0` di atas kartu hitam
  (manga terbalik), shadow ungu `#7C3AED`, ungu `#A78BFA`,
  permukaan `#16161C`.
- Sakuga Light: outline navy `#1E1B4B`, shadow lavender
  `#C7D2FE`, ungu `#8B5CF6`, permukaan putih `#FFFFFF`.
- Tema lain: `sk-active` false — token tidak dipakai, tampilan
  tidak berubah sama sekali.

**Huruf manga (PR #13):** Inter TIDAK punya katakana (terbukti
fontTools — semua glyph False); tanpa font sendiri, "ドン!" /
"ポン" / "カチッ" jadi tofu di Windows (pelajaran PR #12).
Font `SakugaManga-Bold.ttf` (subset Noto Sans CJK JP Bold, HANYA
8 glyph ド ン ポ カ チ ッ ！ !, 4 KB, SIL OFL — lisensi di
`SakugaManga-OFL.txt`) di-bundle di `assets/fonts/` dan
di-import di `ui/design.slint`; teks onomatopoeia memakai
`font-family: "Sakuga Manga"`. "SELESAI!" (pilihan Dex dulu)
diganti "ドン!" di kedua pemicu selesai (tugas + Batch).

**Burst asap/kristal + onomatopoeia** — komponen `SakugaBurst`
(`ui/design.slint`), overlay seluruh window, PALING AKHIR di
`keys-scope` supaya paling atas, TANPA TouchArea (klik tembus ke
UI di bawahnya). Isi: 12 serpih kristal (terbang radial tiap 30°,
warna berputar aksen/kuning/cyan/UNGU — PR #13), 6 kepul asap
(warna `sk-shadow` lavender/ungu — PR #13: asap putih `#FFFFFF`
tidak terlihat di Sakuga Light), teks onomatopoeia dua lapis
(bayangan hitam offset +4px + depan kuning `cat-revision`,
miring −4°, ukuran 30→76px; font Sakuga Manga bila katakana).
Pemicu (`src/theme.rs::trigger_sakuga_burst`, HANYA bila preset
aktif = `sakuga`): ganti tema ke Sakuga → `"SAKUGA!"` di tengah
(0.5, 0.42); tugas Task Monitor selesai → `"ドン!"` di tengah
(0.5, 0.5); Batch selesai (sukses saja, bukan batal/gagal) →
`"ドン!"`. **Spring HANYA di burst** (bukan di retrofit ke transisi panel/
hover lain). Durasi: animasi 800ms, Timer internal mematikan
950ms setelah menyala — burst sengaja singkat (~0,5 dtk terlihat
jelas), ringan, tidak menutupi kerja.

**Komponen berbahasa Sakuga (PR #13)** — semua hanya saat
`Design.sk-active`, tema lain tidak berubah:
- `Btn`: outline tebal `sk-ink` 2px + shadow offset `sk-shadow`
  (3px kanan/4px bawah; menyusut saat ditekan) + label bold 800
  miring + squash (face turun 2px, spring) + efek klik: primer/
  aksen = burst mini "ドン!" + 4 serpih di tengah tombol,
  sekunder/ghost/danger = 3 garis kecepatan pink di pojok kanan
  atas (galeri: sekunder SENGAJA pelan). Root Btn jadi wadah
  transparan (face + shadow anak) supaya shadow mengintip —
  struktur lama (root = face) tidak bisa shadow offset.
- `IconBtn`: outline + shadow + squash yang sama (tanpa burst —
  tombol ikon kecil, biar tidak ribut).
- `Toggle` (gaya "sakuga"): track outline tebal, knob MELENTING
  (spring 250ms, bukan ease-in-out) + 3 droplet ungu/lavender
  menciprat dari knob saat flip.
- `TextField`: outline tebal + ring pink saat fokus + satu puff
  ungu kecil di pojok kanan atas saat fokus.
- `NavTab`: tab terpilih outline tebal + terangkat 1px + label
  miring + gugus 3 puff kecil di tepi atas saat pindah tab.
- `Card` / `StatWidget`: outline tebal `sk-ink` 2px; label widget
  miring. (Tanpa shadow offset — `Card` `clip: true` memotongnya.)
- Progress TaskCard: isi pink panas + 3 garis kecepatan putih
  diagonal (statis). Tag persen jajar genjang galeri TIDAK
  dipakai — melayang di atas bar akan menutupi baris judul.
- **Toast Sakuga** (`SakugaToast`, komponen baru): pil
  `sk-paper` + outline tebal + shadow offset + lingkaran ungu
  berisi ✓ putih + pesan bold `sk-ink` + tombol ✕ (klik = tutup)
  + masuk spring overshoot + burst "ポン" + puff asap kiri-kanan
  di atasnya. Dipakai AppWindow saat Sakuga aktif; toast biasa
  hanya saat tema bukan Sakuga. Huruf halftone galeri didekati
  dua lapis (bayangan + depan putih) — Slint Text tidak bisa
  titik halftone.
- **Kurangi gerakan Sakuga** (DB `Settings.Sakuga.ReduceMotion`,
  toggle Settings → Appearance di bawah Aktivasi Sakuga):
  burst + spring komponen dimatikan — padanan
  `prefers-reduced-motion` galeri. `trigger_sakuga_burst`
  return awal; efek klik Btn/Toggle/NavTab/SakugaToast
  dilewati; toast muncul langsung tanpa slide.

**Yang TIDAK ada di port (dicatat jujur):** checkbox/radio/
slider/rating tidak ada sebagai komponen bersama di port
(checkbox ad-hoc 16px di list kartu Trello + spreadsheet tidak
diubah PR ini); tooltip ADA sejak 1 Des 2026 (komponen generik
§22.2, gaya Sakuga §22.1);
slider/volume di notch tidak di-restlye Sakuga.

**Pelajaran Slint (bug burst tak terlihat, 28 Nov 2026 —
TIGA jebakan, ketiganya terbukti lewat scratch crate
`~/tmp-gaugetest` + debug Text sementara di komponen):**
(1) Opacity JANGAN diikat ke progres spring — `spring()`
ber-overshoot melewati 1 dalam ~200ms sehingga `1 - burst-t`
langsung 0 dan burst hanya berkedip. Opacity memakai
`burst-fade` terpisah (1→0, ease-out 800ms, monoton).
(2) Progres animasi JANGAN berupa binding
`root.burst-active ? … : …` + `animate` — di Slint 1.19 nilai
itu tidak menganimasikan (lahir langsung di nilai akhir).
`burst-t`/`burst-fade` di-assign dari callback
`changed burst-active` (assignment itulah yang dianimasikan).
(3) Verifikasi animasi singkat JANGAN pakai frame video tiap
0,3 dtk — jendela terlihat burst hanya ~0,5 dtk dan timing klik
di Xvfb bervariasi; pakai tangkapan cepat beruntun tepat setelah
klik, atau debug Text sementara yang menampilkan nilai progres.
**Aturan umum (baru):** opacity TIDAK PERNAH digerakkan oleh
progres spring; spring hanya untuk gerak (posisi/ukuran).
Binding `<=>` WAJIB di situs AppWindow (`burst-active` ditulis
Timer internal komponen saat animasi selesai — binding satu arah
akan putus saat komponen menulis, jebakan Slint yang sama seperti
kasus Trello `sub-panel`/`added-count`).

## 22.2. Tooltip — komponen generik pertama (abeng, 1 Des 2026)

Slint tidak punya tooltip bawaan; port ini membangunnya sendiri
(`ui/design.slint:517`, export `Tooltip`) — SATU overlay bersama +
callback, BUKAN satu Timer/animasi per baris (pelajaran OOM efek
per-instance). Dipakai panel (`tip`, `ui/logpanel.slint`) + Explorer
penuh (`ex-tip`, `ui/explorer.slint`); ronde berikut tinggal pasang
di main/batch/windows (komponen sudah generik).

**Keputusan arsitektur — floating Rectangle, BUKAN PopupWindow.**
`src/popup.rs` PopupWindow adalah window OS terpisah (dropdown/menu,
click-outside-dismiss + grace 200ms); tooltip harus muncul/hilang
mengikuti hover dan TIDAK PERNAH menelan klik — Rectangle ringan di
dalam view melakukan itu tanpa wiring window Rust baru, efek fokus,
atau klik tertelan. Satu instance per view (di akhir view, di atas
semua tab/overlay); tanpa TouchArea (klik menembus).

**Perilaku.** Muncul sesudah hover ~500ms (Timer single-shot di
dalam komponen; bila sudah tampil, pindah langsung tanpa jeda);
hilang saat mouse pergi / klik / scroll (`changed content-y` di tiap
Flickable daftar). `place`: "right" (di kanan ikon, tidak menutupi
ikon), "below" (di bawah baris/tombol), "above" (di atas tombol bila
di bawah tidak muat). Posisi di-clamp ke tepi view (below
diutamakan, flip above, clamp horizontal). Lebar
`min(preferred-width + 16px, host-width - 8px)`, teks panjang
membungkus.

**Gaya mengikuti tema AKTIF lewat Design.* (jangan hardcode).**
Sakuga aktif (`Design.sk-active`): body `sk-paper`, border `sk-ink`
2px, shadow offset Rectangle `sk-shadow` di (2px,3px) — penerapan
pertama bahasa galeri §22.1 ke tooltip. Bukan Sakuga: body
`Design.card-bg`, border `Design.border-default` 1px.

**Cakupan (keputusan abeng 1 Des 19:21, mengikat).** Hanya (a) yang
C# punya `ToolTip.Tip`-nya, dan (b) tombol ikon-saja yang fungsinya
tidak ketebak dari ikonnya saja. JANGAN beri tooltip pada: tombol
berlabel teks, kontrol yang sudah jelas (× tutup, chevron ciutkan
panel, pill tab, tombol KIRIM). Bila ragu, JANGAN pasang — catat
sebagai kandidat di PERUBAHAN.md. `IconBtn` mendukung tooltip
(`tip: ""` + callback `show-tip(string)`/`hide-tip()`; `clicked`
memanggil `hide-tip()` dulu); host mengisi callback dengan anchor
dari posisi instance.

**Pola anchor baris — y LOKAL + host menambahkan base di badan
callback (ATURAN, 1 Des 2026).** Baris di dalam Flickable hanya
meneruskan y lokal di dalam konten Flickable (`root.y + root.height`,
atau `i * 26px + 26px`); host menambahkan posisi atas Flickable +
scroll (`content-y`) di BADAN callback `show-tip` (event handler —
dibaca saat hover). **JANGAN PERNAH baca `content-y`/`content-x`
Flickable di binding properti elemen di dalam konten Flickable itu:**
binding baris → content → geometri Flickable → layout → baris
adalah siklus layout. `content-y` hanya boleh dibaca di badan
callback, handler `changed content-y` (hide saat scroll), atau
WRITE scroll (mis. `vert-flick.content-y = -(idx * 26px)`).

**Aturan Slint yang terbukti saat membangun Tooltip.**
(1) Elemen root komponen TIDAK bisa membaca `parent` (error
"Cannot access id 'parent'") — ukuran host harus properti `in`
(`host-width`/`host-height`) yang diisi host saat instansiasi.
(2) Nilai alignment Slint adalah `start`, bukan `begin`.
(3) Komponen lintas file harus di-import eksplisit (lupa import →
"Unknown property").

**Flickable berisi `for` TIDAK men-stretch (Slint 1.19.1, terbukti
GUI 1 Des 2026).** `Flickable { vertical-stretch: 1; }` yang isinya
`for` mengambil tinggi konten (bar TARGET tab MASTER ikut konten
saat tree terisi, tapi menempel bawah saat tree kosong); isinya
statis men-stretch normal. Perbaikan: bungkus Flickable dengan
`Rectangle { vertical-stretch: 1; }` — Rectangle polos-lah yang
men-stretch, Flickable mengambil `height: 100%` darinya (contoh:
`mb-flick-wrap`, `ui/logpanel.slint`). Jangan kembalikan
`vertical-stretch` ke Flickable berisi `for` tanpa tes elemen
menempel bawah + konten terisi. Pola yang sama (latent) di
`ex-file-flick` (panel FILES) + `vert-flick`/`split-flick`
(Explorer) — belum diperbaiki karena belum ada gejala terlihat.

## 23. Window Chrome — gaya chrome + tombol kontrol + "wrapped" (abeng, 27 Nov 20:28, 20:34, 21:08, 22:03)

Chrome BMachine headless tapi window tetap bisa dipindah + resize + ikut
OS snap. Semua gaya bisa dipilih di Settings → Appearance → "Window
chrome", tersimpan di DB, berlaku live tanpa restart (aturan no-restart
19:06) ke SEMUA window ber-chrome: utama, Spreadsheet, Toolbox,
CardList/Trello. Radial + notch TETAP borderless (popup, tanpa chrome).

**4 gaya (`Settings.Chrome`, validator `valid_chrome_style()`,
nilai tak dikenal → `"custom"`):**

| Gaya | Titlebar | `no-frame` | Konten |
|---|---|---|---|
| `custom` (bawaan) | custom 28px | `true` | `content-y` 28, `overlay-y` 32 |
| `headless` | tanpa titlebar | `true` | `content-y` 0, `overlay-y` 8; drag via strip 28px di atas konten + pita bawah di bawah konten s/d bawah bar nav (item 16, 3 Des 2026 — lihat bawah) |
| `native` | OS (Windows) | `false` | `content-y` 0, `overlay-y` 8; custom titlebar disembunyikan |
| `wrapped` | custom 28px + panel | `true` | `content-y` 36, `overlay-y` 44, `content-bottom` 8 |

`no-frame: root.app-chrome != "native"` — binding langsung di
`ui/main.slint` dan `ui/windows.slint`. Backend winit Slint 1.19.1
menerapkan perubahan `no-frame` secara live via `set_decorations`
(`update_window_properties` di `winitwindowadapter.rs`), jadi ganti
gaya tidak butuh restart. Catatan: sebelum tugas ini, "native" hanya
menyembunyikan titlebar custom tanpa menampilkan chrome OS (bug laten
— `no-frame: true` statis); sekarang diperbaiki.

**Sudut window membulat (28 Nov 2026, ronde perbaikan Windows):**
window frameless (custom/headless/wrapped) dulu kotak di luar padahal
panel dalamnya rounded. Sekarang tiap Window ber-chrome
(`background: transparent`) + Rectangle latar pertama (`win-bg`,
`Design.app-bg`, `border-radius: Design.radius-xl` — mengikuti gaya
sudut Settings) + radius atas yang sama di titlebar kustom; saat
chrome `native` radius = 0px supaya frame OS tidak diganggu.
Berlaku ke AppWindow + 8 window sekunder (Toolbox, ReportBug,
Spreadsheet, CardList, Comment, Batch, Doc, DocSettings). Pengecualian:
`SpreadsheetComponent` full-bleed opaque — radius luarnya diisi window
lewat properti `outer-radius` (0px saat embedded di AppWindow).
Radial + notch tetap popup transparan (sudah membulat sendiri). Di
Xvfb tanpa compositor, piksel sudut menampilkan hitam (X root) =
desktop; di Windows (DWM) menampilkan wallpaper/window di belakang.
Jalur DWMWA tidak dipakai — Windows-only dan tidak bisa diverifikasi
dari Linux.

**Tombol kontrol** — `Settings.Chrome.ButtonStyle`
(`valid_chrome_button_style()`: `"icons"` | `"dots"`, default
`"icons"`) dan `Settings.Chrome.ButtonPosition`
(`valid_chrome_button_position()`: `"right"` | `"left"`, default
`"right"`). Kedua chip hanya tampil untuk custom/wrapped (di native /
headless tidak ada tombol). Komponen `WindowControls`
(`ui/design.slint`): gaya icons = tiga tombol 32×24 (─ □ ×); gaya
dots = pill putih berisi tiga dot pastel 12px (ref
`~/workspace/pet-refs/chrome-buttons-ref.jpg`) — merah bg `#F6C6C6` /
× `#A61B1B`, kuning bg `#F5DFA8` / − `#8A5A00`, hijau bg `#BFE8C0` /
maximize dua segitiga `#166534`; ada varian hover. Lebar dihitung dari
`btn-count`. Area drag titlebar menghindar dari tombol (108px kanan /
130px kiri). Di window sekunder, tinggi titlebar mengikuti window-nya
(Spreadsheet 46px ala C#, sisanya 28px).

**Wrapped** — konten duduk dalam SATU panel rounded inset
(`surface-elevated`, border 1px `separator`, radius 12px): panel
`x=8`, `y=chrome-content-y` (36 di main), lebar `width-16`, bawah
`content-bottom` 8. Titlebar + tombol tetap di frame. Aturan anti
double-wrap (abeng 22:03, "masa bungkus didalam bungkus ya wkwk"):
saat wrapped aktif dan Settings dibuka, sidebar Settings pindah ke area
frame (`x=20..200`, Rectangle sidebar transparan tanpa border) dan
konten Settings = panel window itu sendiri (panel mulai `x=208`) —
BUKAN panel kedua. Saat wrapped tidak aktif, Settings pakai panel
rounded-nya sendiri (lihat §17). **Panel rounded + collapse
sidebar (28 Nov 2026):** sudah diimplementasikan sesuai batasan di
atas — konten Settings pakai panel rounded-nya sendiri kecuali saat
wrapped (dilewati, konten = panel window; panel window mulai x=208
terbuka / x=84 ciut); sidebar ciut jadi rail ikon 56px, DB
`Settings.SidebarCollapsed`. Lihat §17.1. Terverifikasi GUI
(screenshot `settings-*.png`): panel konten x 212–940 (default
chrome), rail 56px + grup bisa dipilih dari rail, persistensi
restart, wrapped tanpa double-wrap (panel x=208/84), tema terang.

**Headless — drag strip (item 16, 3 Des 2026):** DUA pita
`WindowMoveArea` (Slint bawaan, sejak 9b38efc — ganti `TouchArea`
manual + `os_drag`, yang menelan button-up sehingga klik mati
sesudah resize/FancyZone; dobel-klik maximize dicabut f0d9c41
karena `TouchArea` anak menutupi tombol ×). (1) Pita ATAS 28px,
dideklarasikan PALING ATAS (setelah titlebar, sebelum dialog)
supaya drag tetap jalan walau overlay layar penuh terbuka
(`settings-back-touch` full-window + Flickable isi menelan drag).
Konsekuensi: 28px teratas jadi gagang drag — klik di pita itu
tidak sampai ke konten (ujung atas avatar / kapsul nav ±8px;
klik tengah avatar/kapsul tetap jalan). (2) Pita BAWAH (item 16):
pita 28px ternyata hanya menutup ujung atas bar nav (bar =
68px*scale dari y=8px) sehingga hold di tengah avatar/kapsul
HOME/tab FILES (±y 30–70, area yang dilingkari abeng) tidak
memindah window — padahal di C# strip atas itu area caption
(`ExtendClientAreaTitleBarHeightHint` 40px). Pita bawah menutup
y 28px s/d bawah bar nav (`8 + 68*ui-scale`), dideklarasikan DI
BAWAH konten (sesudah `win-bg`): elemen interaktif di atasnya
(avatar, kapsul HOME, ikon layers, tab FILES/MASTER/DOC) tetap
menerima kliknya sendiri, hanya ruang KOSONG bar yang jadi gagang
drag. Tanpa `TouchArea` anak di dalam `WindowMoveArea` mana pun.
Window sekunder: strip headless 28px di bawah konten + titlebar
kustom (Toolbox/Spreadsheet/CardList/Comment/Batch/Doc/
DocSettings/TaskManager); ReportBugDialog dulu TANPA drag sama
sekali — kini drag via `TouchArea` titlebar 38px (lebar dipotong
48px dari kanan supaya × aman) + `drag-start`/`move-window`
di-wire Rust. Jalur tutup
di headless: flyout profil → "Log Out" → dialog EXIT → konfirmasi.
Minimize di headless: tidak ada tombol (taskbar/dock OS saja).

**Sinkronisasi live:** `src/main.rs` — `push_chrome_to_sheet /
toolbox / cardlist` + `sync_chrome_to_windows()`, dipanggil dari
`on_apply_appearance` dan `on_reset_appearance` (reset juga
mengembalikan tombol ke icons + kanan). Window sekunder menerima gaya
saat dibuat DAN saat dibuka-ulang (`push_chrome_to_*` di handler
`on_open_*`); perubahan di Settings saat window sekunder sedang
terbuka langsung diterapkan tanpa restart. Setiap window OS punya
instans `Design` sendiri — sinkronisasi per-window WAJIB (pelajaran
yang sama seperti dynamic bar / radial, lihat §21/§19.7a).

**Resize + OS snap:** native = perilaku OS penuh (resize + snap
bawaan). Gaya frameless (custom/headless/wrapped) = perilaku hari ini:
drag manual untuk pindah; resize via hit-test tepi winit (Windows) —
drag manual TIDAK memicu Aero snap (keterbatasan bawaan, sama seperti
titlebar custom sebelumnya — jangan klaim snap jalan di mode frameless).

**Terverifikasi (27 Nov 2026, Xvfb :98, APPDATA terisolasi
`appdata-chrome-verify/`, DB asli abeng TIDAK disentuh):** build exit
0 (warning lama saja), cargo test **66 passed** (64 lama + 2 baru
validator chrome), 0 failed, 1 ignored. Main window: custom/icons/
kanan (bawaan); dots kanan (pill putih x 882–953, dot merah
`(246,198,198)`, kuning, hijau `(191,232,192)` + ikon ×/−/panah);
dots kiri (pill x 14–85); headless (titlebar hilang, konten dari y=8,
drag strip: dashboard (0,0)→(80,40), dari Settings — sidebar +
konten — (0,0)→(80,40)→(140,70), setelah perbaikan strip-topmost);
wrapped (panel tunggal x 8–952, y 36–632; Settings: sidebar di frame
x 20–200, konten = panel x 208–952, tanpa panel kedua); native
(`Settings.Chrome=native`, titlebar custom hilang, preview "Title bar
OS"). Persistensi: restart → headless tetap, DB
`Settings.Chrome=headless`, `ButtonStyle=dots`, `ButtonPosition=left`
tersimpan. Window sekunder: Spreadsheet ("BMachine — Spreadsheet
Editor" 1000×600) dots kiri → live-sync ke icons kiri saat gaya tombol
diubah di Settings selagi window terbuka (tanpa restart); CardList
("BMachine — Trello Cards" 450×600) icons kiri; Toolbox ("BMachine
Toolbox" 1024×730) icons kiri — dibuka via radial Shift+klik tengah →
segmen TOOLBOX (Timur) → release-to-execute. Tombol close dot merah
terbukti menutup Spreadsheet (klik di pusat dot (149,112) → window
hilang dari daftar visible). Screenshots di
`~/workspace/rust-gui-contoh/`: `chrome-*.png`.

**Masih terbuka:** (1) maximize/minimize: tombol ter-wire (komponen
`WindowControls` yang sama dengan close yang terbukti jalan;
`set_minimized` / `set_maximized` di Rust) tapi efek resize/sembunyi
TIDAK teramati di Xvfb — tanpa window manager, winit tidak bisa
menjalankan permintaan min/max; HARUS dites di PC Windows abeng.
(2) Native: chrome OS sendiri tidak tergambar di Xvfb (tanpa WM);
yang terbukti baru DB + titlebar custom hilang + binding `no-frame`
di sumber Slint — tampilan chrome OS asli HARUS dites di Windows.
(3) OS snap di mode frameless tidak jalan (drag manual saja) —
keterbatasan bawaan, lihat atas. (4) Perilaku Xvfb yang dicatat saat
verifikasi (bukan bug aplikasi): klik panah widget kadang meleset
(handler tidak jalan saat meleset — diduga artefak Xvfb; klik badan
widget tetap jalan); setelah menutup window sekunder, main window
kehilangan fokus (tanpa WM) sehingga klik tidak bereaksi sampai
window di-raise/diklik dulu; `xdotool windowkill` membunuh SELURUH
proses aplikasi (XKillClient) — jangan pakai untuk menutup SATU window
sekunder, pakai tombol close-nya; `xprop` tidak terpasang di VM ini.
