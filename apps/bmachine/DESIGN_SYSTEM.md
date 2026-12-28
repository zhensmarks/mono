# BMachine Design System v1.0

Aturan design terpusat agar semua komponen selaras. File token & style: [`BMachineDesignSystem.axaml`](src/BMachine.UI/Styles/BMachineDesignSystem.axaml) + [`TrelloNavigation.axaml`](src/BMachine.UI/Styles/TrelloNavigation.axaml) (pill nav). Theme colors: [`DarkTheme.axaml`](src/BMachine.UI/Themes/DarkTheme.axaml) / [`LightTheme.axaml`](src/BMachine.UI/Themes/LightTheme.axaml). Global overrides: [`App.axaml`](src/BMachine.App/App.axaml).

> **Prinsip:** Jangan hardcode warna/radius/font di View. Pakai token & `Classes` di bawah. Jika butuh varian baru, tambah di DesignSystem, bukan di View.

---

## 1. Typography

**Font hanya dari bundle aplikasi.** Tidak boleh memakai font sistem OS (Segoe UI, Arial, Consolas, dll).

| Token | Value | Sumber |
|-------|-------|--------|
| `FontPrimary` | `avares://BMachine.UI/Assets/Fonts#Inter` | Inter (`Avalonia.Fonts.Inter`, `WithInterFont()`) |
| `FontMono` | `avares://BMachine.UI/Assets/Fonts#JetBrains Mono` | `Assets/Fonts/JetBrainsMono-*.ttf` |

Font yang dipakai (wajib tersedia sebagai file):
- Inter: Regular, Medium, SemiBold, Bold, ExtraBold (ExtraBold hanya untuk `navLabel`, file `Inter-ExtraBold.ttf`, family `Inter ExtraBold`) (Italic jika dibutuhkan)
- JetBrains Mono: Regular, Medium, SemiBold, Bold

**Skala weight (satu-satunya yang boleh dipakai):**

| Weight | Pakai untuk |
|--------|-------------|
| `Light` | Subjudul branding (`MACHINE` di splash) |
| `Normal` | Body, isi teks panjang, input |
| `Medium` | Label menu/nav, caption yang perlu dibaca |
| `SemiBold` | Button, judul kecil (h2/h3), header kolom, label aktif |
| `Bold` | Judul utama (h1), nilai penting, eyebrow |
| `Black` | Dilarang di UI. Hanya untuk logo |
| `ExtraBold` | Hanya untuk label navigasi (`navLabel`, family `Inter ExtraBold`). Lain dilarang |

Aturan:
- Jangan pakai `Black` untuk teks UI; ganti `Bold`.
- `ExtraBold` hanya untuk `navLabel`. Dilarang di teks lain.
- Jangan pakai angka weight ad hoc. Gunakan salah satu di tabel.
- `Italic` hanya untuk teks placeholder/catatan/kutipan. Jangan dipakai untuk penekanan judul atau label.

**Skala ukuran:** `11` caption, `12` body kecil/button/menu, `13` body, `14` h3, `18` h2, `24` h1. Angka lain (9, 9.5, 10.5, 11.5, 12.5, 13.5, 15, 20, 22, 26, 28) jangan dipakai baru, kecuali icon/badge yang diatur ukuran khusus.

**Classes TextBlock:**
- `h1` — 24 Bold, tracking 0.3
- `h2` — 18 SemiBold
- `h3` — 14 SemiBold
- `body` — 13 Normal, TextSecondary
- `caption` — 11 Medium, muted #71717A
- `eyebrow` — 10.5 SemiBold, mono, tracking 1.2, #52525B
- `mono` — mono 12 Normal

Default `TextBlock` = FontPrimary Normal, TextPrimary, line-height 20.

---
## 2. Warna (semantic)

| Token | Dark | Light | Pakai untuk |
|-------|------|-------|-------------|
| `AppBackgroundBrush` | #121212 | #F5F5F5 | window bg |
| `CardBackgroundBrush` | #1A1C20 | #FFFFFF | card/bento |
| `SeparatorBrush` | #26282C | #E5E7EB | border/divider |
| `TextPrimaryBrush` | #FFFFFF | #121212 | teks utama |
| `TextSecondaryBrush` | #99FFFFFF | #666666 | teks sekunder |
| `TextMutedBrush` | #71717A | #71717A | caption |
| `AccentColorBrush` / `AccentBlueBrush` | #3b82f6 | #3b82f6 | primary accent |
| `BgHoverBrush` | #22272B | #22272B | hover pill/nav |
| `BgActiveBrush` / `AccentSubtleBrush` | #263B82F6 (15% Accent) | sama | active pill |
| `BgInputBrush` | #0C0C0E | #0C0C0E | input bg |
| `BorderDefaultBrush` | #232326 | #232326 | input border |
| `BorderHoverBrush` | #3F3F46 | #3F3F46 | hover border |
| `BorderFocusBrush` | #4B4B52 | #4B4B52 | focus border |
| `OverlayBrush` | #CC000000 | #99000000 | scrim/backdrop |
| `ScrimStrongBrush` | #E6000000 | #E6000000 | scrim kuat (lightbox, loading) |
| `ScrimSoftBrush` | #99000000 | #99000000 | scrim lembut |
| `TintHoverBrush` | #0AFFFFFF | #0AFFFFFF | hover tint putih |
| `StatusDangerBrush` / `StatusSuccessBrush` | merah / hijau status | sama | dot/indikator status |
| `SurfaceElevatedBrush` | #202226 | #F1F3F5 | panel detail, comment, checklist |
| `PrimaryBrush` | #3b82f6 | #2563EB | accent primer (sidebar log) |
| `AccentEditingColor` / `AccentLateColor` / `AccentRevisionColor` | #3b82f6 / #ef4444 / #f97316 | sama | warna kategori kartu list |
| `ModuleBlueBgBrush` / `ModuleBlueFgBrush` | #1B2B45 / #7FB4FF | #E7EEFD / #1D4ED8 | tint kotak ikon modul (launcher) |
| `ModuleTealBgBrush` / `ModuleTealFgBrush` | #13302F / #5EEAD4 | #DFF7F3 / #0F766E | tint kotak ikon modul (launcher) |
| `ModuleVioletBgBrush` / `ModuleVioletFgBrush` | #221F38 / #C3AEFF | #F0EBFF / #6D28D9 | tint kotak ikon modul (launcher) |

Amber (`StatusWarningBrush`) khusus status maintenance, bukan warna ikon modul.

Jangan pakai hex random. Jika butuh warna baru, tambah sebagai token di `BMachineDesignSystem.axaml`.

---

## 3. Radius & Spacing

| Token | Value | Pakai untuk |
|-------|-------|-------------|
| `RadiusXxs` | 2 | garis/indikator kecil |
| `RadiusXs` | 4 | badge, chip kecil, tombol inline |
| `RadiusSm` | 6 | button, input, checkbox, tooltip |
| `RadiusMd` | 8 | card kecil, search box |
| `RadiusLg` | 10 | card/bento |
| `RadiusXl` | 12 | modal/dialog |
| `RadiusPill` | 999 | pill/avatar. Lingkaran murni (Width = Height = 2×radius) pakai `RadiusPill` |

Spacing: `SpaceXs 4`, `SpaceSm 8`, `SpaceMd 12`, `SpaceLg 16`, `SpaceXl 20`.

---

## 4. Button — 4 varian selaras

Semua: `Radius 6`, `Height 36`, `Font 12.5 SemiBold`, `Padding 16,8`, `transition 0.15s`.

| Classes | Background | Foreground | Border | Hover | Pressed |
|---------|------------|------------|--------|-------|---------|
| `primary` / `Action` | #EDEDED | #111111 | 0 | #FFFFFF | #D4D4D4 |
| `secondary` / `Muted` | #1C1C1F | #E4E4E7 | 1px #3F3F46 | #27272B / #52525B | #222226 |
| `ghost` / `Clear` | Transparent | inherit | 0 | #10FFFFFF | #1AFFFFFF |
| `danger` / `Warn` | #1C0F0F | #A05252 | 1px #5A2020 | #2A1010 | — |
| `accent` / `Accent` | Transparent | Accent | 1px Accent | AccentSubtle #263B82F6 | — |

> Alias `Action`/`Muted`/`Clear`/`Warn` tetap didukung untuk kompatibilitas. Prefer `primary`/`secondary`/`ghost`/`danger` untuk kode baru.

---

## 5. TextBox / ComboBox / AutoCompleteBox / NumericUpDown

Selaras: `Bg #0C0C0E`, `Border #232326`, `Radius 6`, `MinHeight 36`, `Padding 10,0`, `Font 13`.

- **Hover:** Border #3F3F46, Bg #111113
- **Focus:** Border #4B4B52
- **Disabled:** opacity 0.4

`ComboBoxItem`: padding 10,6, radius 6, margin 2, **MinHeight 32**, hover #22272B, selected AccentSubtle.

**Ukuran daftar pilihan (aturan wajib):** `MaxDropDownHeight 240` dan lebar minimum daftar `160` — HANYA di `BMachineDesignSystem.axaml` (style `ComboBox` + `ComboBox /template/ Border#PART_PopupBorder`; AutoCompleteBox juga 240).
- Dilarang menulis `MaxDropDownHeight` (atau lebar daftar) langsung di view/code-behind.
- Alasannya nyata: dulu nilainya campur — 160 di panel kartu & list, 220 di explorer dan sel spreadsheet, sisanya default tema — sehingga daftar yang isinya sama tinggi/lebarnya berubah begitu pindah tampilan atau kolom. Ukuran daftar harus sama di mana pun.

**Perilaku buka daftar (aturan wajib):** satu klik di MANA PUN pada ComboBox/AutoCompleteBox harus membuka daftarnya, bukan cuma klik chevron kecil. Untuk ComboBox otomatis; untuk AutoCompleteBox dijaga handler global di `BMachine.App/App.axaml.cs` (`InputElement.PointerPressedEvent.AddClassHandler<AutoCompleteBox>` → `IsDropDownOpen = true`). Item daftar saran distyle lewat selector terbatas `AutoCompleteBox ListBoxItem` (hover/selected/padding) supaya item ListBox lain tidak ikut berubah.

Varian: `TextBox.mono` (mono 12), `TextBox.search` (radius 8).

---

## 6. CheckBox

Box 16×16, radius 4, border #3F3F46, transparent bg. Hover border #52525B + bg #1A1A1D. Checked bg Accent + border Accent. Transition 0.15s. Font 12.5, TextSecondary.

---

## 7. Toggle Switch

`ToggleButton.Switch` — Track 44×24, radius 12, thumb 18, radius 9. Off: bg #1AFFFFFF, border #0AFFFFFF, thumb TextSecondary. On: bg Accent, thumb white, margin 23,0,0,0. Hover off #25FFFFFF, on opacity 0.85. Pressed thumb width 22. Transition 0.25s spline.

---

## 8. Icon (PathIcon)

Semua icon UI memakai outline Tabler melalui `PathIcon` + `StreamGeometry` dari `TablerIcons.axaml`. Jangan pakai emoji/unicode glyph sebagai icon UI.

**Ukuran (token, wajib):** `IconXs 12`, `IconSm 14`, `IconMd 16` (default), `IconLg 18`, `IconXl 24`. Classes: `PathIcon.xs` / `.sm` / `.lg` / `.xl`.

**Aturan agar icon tidak terpotong:**
- Icon WAJIB berada di kotak persegi (`Width` = `Height`) dan memakai `Stretch="Uniform"`.
- Ukuran kontainer (button/grid) minimal `IconSize + 8` (contoh icon 16 → kontainer minimal 24). Jangan set `Width`/`Height` kontainer lebih kecil dari itu.
- Jangan set `ClipToBounds="True"` pada button/grid yang membungkus icon kecuali kontainernya sudah cukup besar.
- Untuk paket impor, generator memanggang stroke pada kanvas SVG: Hairline `1.2`, Lucide `1.5`, paket lain `1.8`. Sidebar Settings dan preview paket memakai `PathIcon.iconPackGlyph` (fill saja), bukan template yang menambah stroke kedua. `Settings.IconPack` dimuat sebelum window utama. Template `PathIcon` bersama memilih padanan glyph aplikasi saat paket berubah, termasuk di window lain yang sudah terbuka. Ikon tanpa padanan mempertahankan bentuk aslinya. Gunakan `fixedGlyph` untuk ikon yang dipilih per skrip, folder, atau item; template tetap memilih fill atau stroke yang sesuai tanpa mengganti pilihan itu. Jangan ubah ukuran slot, ikon solid, atau geometri Tabler bawaan untuk mengatur ketebalan paket.
- Icon di dalam Button otomatis ikut `Foreground` button.
- **Teks di dalam Button juga WAJIB ikut `Foreground` button** — jangan mengandalkan
  warisan. Style global `TextBlock` (`Foreground=TextPrimaryBrush`) punya precedence
  lebih tinggi dari nilai warisan, jadi label tombol tanpa style ini mengambil warna
  teks tema: di tema gelap + palet Classic itu = putih di atas bg `#EDEDED` sehingga
  label HILANG (terukur: 0 piksel teks; icon selamat karena sudah punya binding).
  Sudah ditangani style `Button.<variant> TextBlock` → `$parent[Button].Foreground`
  di `BMachineDesignSystem.axaml` (varian primary/secondary/danger/accent).
  Jangan menambah `Foreground` lokal pada label/icon tombol — itu mematikan
  adaptivitas palet (`AppearancePaletteService` meng-override
  `ButtonPrimaryForegroundBrush` + `TextOnPrimaryBrush` bersamaan).
- Icon tanpa teks: beri `ToolTip.Tip` agar label tetap terbaca saat hover.

---
## 9. Card / Bento

`Border.card` — Bg CardBackgroundBrush, border SeparatorBrush 1px, radius 10, padding 16, ClipToBounds True. `Border.cardSm` — radius 8, padding 12. Tanpa shadow/glow.

**Dashboard HOME compact (`NavXs`, lebar < 760 DIP):** empat kartu tetap 2×2. Jarak di bawah header, antarbaris, dan bawah grid menjadi 4 DIP; padding vertikal di dalam kartu menjadi 8 DIP. Panah ikut turun/naik bersama header kartu; inset horizontal tetap. Ruang yang kembali dipakai oleh angka, dengan ukuran tetap dibatasi ruang label satuan dan tinggi kartu. Jangan terapkan kepadatan HOME ke BATCH, LOG, atau window lebar.

---

## 10. Navigation Pill (Trello style)

**Dashboard dan LOG:** sejajarkan posisi atas dan tinggi tombol tab. Lebar tombol teks dibagi per ukuran window: desktop 52 DIP, `NavSm` 48 DIP, `NavXs` 44 DIP. Jika panel LOG sangat sempit, slot teksnya boleh menyusut agar semua tab tetap muat. Tab ikon folder tetap berukuran sesuai isi. Jangan pasang garis horizontal penuh di bawah navigasi LOG; indikator aktif pendek di dalam tombol tetap dipakai.

`RadioButton.TrelloBoardTab` — card bordered (CardBackground + Separator 1px, radius 8, padding 4) berisi pill. Pill: transparent, radius 6, padding 12,7, label `TextBlock.navLabel` (family `Inter ExtraBold`, 12), hover #22272B, active #263B82F6 + indicator 20×3 Accent, opacity 0→1 (reserve space). Hover inactive tetap abu #22272B, bukan Accent. Lihat [`TrelloNavigation.axaml`](src/BMachine.UI/Styles/TrelloNavigation.axaml).

---

### Toolbar seleksi massal Trello (Sakuga)

Saat ada seleksi, ganti tab dengan satu frame kertas bergaris tinta 2 DIP dan bayangan offset. Di kiri, `Semua` memakai kotak centang 17 DIP; di kanan, kelompok aksi setinggi 32 DIP berjeda 4 DIP. `ACC` memakai isian aksen dan `TextOnPrimaryBrush`, `Move` memakai permukaan netral, dan `Unlink` mempertahankan warna bahaya. Beri bayangan pada frame, bukan tiap tombol; jangan sisipkan divider navigasi atau menyisakan slot untuk aksi yang tersembunyi. Status seleksi, urutan fokus, perintah, dan tampilan Default/Ink tetap milik kontrol asli.

**Containment wajib, termasuk saat bergerak (viewport 280 DIP ke atas).** Header memberi margin horizontal 4 DIP kepada toolbar; nav tetap memiliki inset efektif 20 DIP lewat margin tambahan 16 DIP, sehingga posisi tab tidak berubah. Frame memakai `SpaceMd` (12 DIP) pada keempat sisi, bukan sekadar clipping. Struktur: frame → Grid `Auto,Auto,Auto` dengan gap 4 DIP → grup seleksi (gap 2 DIP), divider kondisional, grup aksi satu baris (gap 4 DIP). Padding ACC/Unlink = `4,0`, Move = `8,0`; gunakan token `TrelloBulk*` di design system. Pada 280/300/320/920 DIP, semua sudut bounds tombol, presenter wajah, dan label harus berada ≥3 DIP di dalam garis frame, termasuk hover 1.02, press, squash, tilt, dan rebound Sakuga. Verifikasi font Inter produksi, tema light/dark, seleksi reguler dan campuran. **DILARANG:** menyembunyikan overspill dengan `ClipToBounds`, ellipsis/trimming label aksi, mengecilkan font/ikon, membuang label/perintah, atau mematikan motion untuk meloloskan tes. Tes wajib mengukur bounds terhadap frame (bukan hanya window), lebar/tinggi `TextLayout` utuh, dan satu baris; simpan render regular/mixed serta press/rebound.

## 11. Hover / Active / Focus — aturan umum

- **Hover:** selalu `Background` atau `BorderBrush` transition 0.12–0.15s, jangan pakai scale/rotate kecuali button press (scale 0.97).
- **Active/Checked:** pakai AccentSubtle (#263B82F6) + indicator pendek, bukan full background solid.
- **Focus:** border #4B4B52, jangan pakai outline tebal.
- **Disabled:** opacity 0.4, bukan warna abu terpisah.

---

## 12. Cara pakai

```xml
<!-- Button -->
<Button Classes="primary" Content="Simpan"/>
<Button Classes="secondary" Content="Batal"/>
<Button Classes="ghost" Content="X"/>
<Button Classes="danger" Content="Hapus"/>

<!-- Input -->
<TextBox Watermark="Cari..."/>
<TextBox Classes="mono" Watermark="0x..."/>
<ComboBox SelectedItem="{Binding Foo}"/>
<AutoCompleteBox Watermark="Pilih..."/>
<NumericUpDown Value="{Binding Count}"/>

<!-- Check -->
<CheckBox Content="Ingat saya" IsChecked="{Binding Remember}"/>

<!-- Toggle -->
<ToggleButton Classes="Switch" IsChecked="{Binding Enabled}"/>

<!-- Icon -->
<PathIcon Data="{StaticResource IconSettings}" Classes="sm"/>
<PathIcon Data="{StaticResource IconTrash}" Classes="lg"/>

<!-- Card -->
<Border Classes="card">
  <TextBlock Classes="h3" Text="Judul"/>
</Border>

<!-- Nav pill -->
<Border Background="{DynamicResource CardBackgroundBrush}" BorderBrush="{DynamicResource SeparatorBrush}" BorderThickness="1" CornerRadius="8" Padding="4">
  <StackPanel Orientation="Horizontal" Spacing="2">
    <RadioButton Classes="TrelloBoardTab" Content="TAB A" IsChecked="{Binding IsA}"/>
    <RadioButton Classes="TrelloBoardTab" Content="TAB B" IsChecked="{Binding IsB}"/>
  </StackPanel>
</Border>
```

---

## 13. Yang tidak boleh

- Hardcode `Background="#1A1A1D"` / `CornerRadius="7"` / `FontFamily="..."` di View — pakai token.
- Beda radius untuk komponen sejenis (misal button 6 vs 7 vs 10).
- Icon beda ukuran tanpa alasan (12 vs 14 vs 18 random).
- Hover beda warna per View (harus #22272B untuk pill, #27272B untuk secondary button, #10FFFFFF untuk ghost).
- Set ukuran daftar pilihan (`MaxDropDownHeight`, lebar minimum daftar) di view/code-behind — ukuran daftar ComboBox/AutoCompleteBox hanya dari style global (§5).

## 14. Scrollbar

- Scrollbar di semua ScrollViewer disembunyikan permanen lewat ControlTheme global (`BMachineDesignSystem.axaml`, ScrollBar `IsVisible="False"`).
- Scroll tetap bisa lewat mouse wheel / gesture.
- Jangan tambah scrollbar per-view.

## 16. Border, Separator & Divider

Tiga jenis garis, masing-masing punya peran dan token sendiri. Jangan campur.

| Jenis | Peran | Token | Cara tulis |
|-------|-------|-------|------------|
| **Border** | Batas kontainer/komponen interaktif (card, input, dropdown, dialog) | `BorderDefaultBrush` (input), `SeparatorBrush` (card) | `BorderBrush="{DynamicResource ...}"` `BorderThickness="1"` |
| **Separator** | Garis pemisah antar item dalam satu kelompok (list, menu, form) | `SeparatorBrush` | `<Separator/>` (style global, tinggi 1) |
| **PanelDivider** | Pemisah antar panel yang tampil berdampingan | `PanelDividerBrush` | `Classes="panel-divider"` |

**Aturan:**
- **Satu garis per batas area.** Kalau dua garis berdempetan (jarak < 6px), hapus garis KANAN; garis kiri tetap satu-satunya. Terjadi saat panel punya border sendiri padahal di sebelahnya sudah ada pemisah (mis. `LogPanelResizeHandle` 2px) — border kiri panel (`BorderThickness="1,0,0,0"`) lalu dihilangkan. Berlaku untuk semua tema (light/dark/palette).
- Card/bento: `Border` + `SeparatorBrush` 1px, radius 10 (`Classes="card"`). Tanpa shadow.
- Input (TextBox, ComboBox, dropdown): `BorderDefaultBrush` 1px, berubah ke `BorderHoverBrush` saat hover dan `BorderFocusBrush` saat focus.
- Separator antar baris/item: selalu `<Separator/>`. Jangan buat `Border Height="1"` atau `Rectangle Height="1"` manual.
- Panel berdampingan: `Classes="panel-divider"`. Panel tunggal yang mengisi window tidak boleh diberi divider.
- Dilarang: `BorderBrush="#hex"`, `Stroke="#hex"`, `Fill="#hex"` untuk garis. Pakai token tema agar light mode ikut berubah.
- Warna garis wajib **opaque**: hex AARRGGBB dengan alpha `00` (mis. `#00333333`) = transparan → semua separator/border hilang di tema Classic. `ThemeService` menormalisasi alpha `00`→`FF` saat load & saat simpan; picker border jangan pernah mengirim A=0.
- Dilarang: `Background="#1A1A1D"` atau warna card hardcoded. Pakai `CardBackgroundBrush`.
- Ketebalan standar: 1px. Ketebalan 2px hanya untuk indikator aktif (mis. tab underline).
- Garis tebal/glow (DropShadow) pada border dilarang, kecuali accent pada splash.

---
**Status penerapan:** garis manual `Border Height="1"` pada list/detail sudah diganti `<Separator/>`. Sisa `Rectangle Height="1"` sebagai footer divider pada dialog (Grid, `ColumnSpan`) dibiarkan dan dianggap pola sah.
**Button tanpa class dilarang.** Setiap `<Button>` wajib punya `Classes`:
- `primary` / `Action`: aksi utama.
- `secondary` / `Muted`: aksi sekunder/batal.
- `ghost` / `Clear`: tanpa border, background transparan (inline, toolbar teks).
- `ghostIcon`: tombol ikon borderless.
- `danger` / `Warn`: aksi hapus/destruktif.
- `accent` / `Accent`: aksi outline aksen.
- `small`: varian kompak (tinggi 24, font 11, padding 8,2) untuk aksi inline di baris/list.

Button tanpa `Classes` hanya boleh bila memang tampil sebagai tombol default dari style global (tinggi 36, font 12.5 SemiBold, radius 6).
## 15. Tombol ikon borderless (ghostIcon)

- Tombol ikon tanpa border/background (ikon toolbar: +, refresh, copy, trash, close X, send, dll) WAJIB pakai `Classes="ghostIcon"`.
- `ghostIcon` (di `BMachineDesignSystem.axaml`) memakai template minimal + setter Transparent eksplisit untuk state `:pointerover`/`:pressed`, sehingga tema Semi.Avalonia tidak menyuntikkan hover background/border.
- JANGAN sekadar menghapus blok `<Button.Styles>` hover dari satu view: style lokal itu juga yang menahan tema; setelah dihapus, tema default malah menampilkan hover lagi. Override eksplisit (template minimal) yang benar.
- Tombol ber-label/ber-border (Action, primary, Muted, statusBtn, badge) TIDAK pakai ghostIcon.

## 17. Density (Compact / Normal / Comfortable)

- Ukuran tombol, ikon, dan teks diambil dari token `Density*` (`UiDensityService`), bukan angka lokal di View.
- Mode: Compact (tombol 24, font 11), Normal (36, 12.5), Comfortable (40, 13.5).
- Pilihan disimpan di `Settings.UiDensity` dan diterapkan sebelum splash.
- View tidak boleh memakai `Height`/`FontSize` tetap untuk tombol atau ikon.

## 18. Aturan Font

- Hanya `Inter` (teks) dan `JetBrains Mono` (kode/log), dimuat dari `avares://BMachine.UI/Assets/Fonts`.
- Dilarang memakai font sistem. Explorer hanya menerima dua font ini.
- Bold untuk navigasi header dan judul; SemiBold untuk label tombol; Regular untuk isi.
- Label navigasi (HOME, BATCH, LOCKER, EXPLORER, LOG, MASTER, DOC, nama profil) memakai style `TextBlock.navLabel` (family `Inter ExtraBold`, 12). Isi popup profil (Settings, Log Out) memakai `FontPrimary` weight Bold, bukan `navLabel`. Jangan set FontSize/FontWeight lokal pada teks navigasi.

## 19. Tooltip & Splash

- Tooltip memakai token tema (`CardBackgroundBrush`, `SeparatorBrush`, `TextPrimaryBrush`) pada `ToolTip` dan `ToolTip /template/ Border`.
- Splash memakai `AppBackgroundBrush` solid, tanpa gradient, mengikuti tema tersimpan.

## 20. Shadow Pembatas

- Pembatas panel memakai `Border.panel-divider` dengan `BoxShadow` tipis (`0 0 6 0 #14000000`), bukan garis keras saja.
- Hanya dipakai pada panel yang berdampingan dengan konten lain.

## 21. Wrap — mana yang boleh, mana yang dilarang

Prinsip: **wrap hanya untuk konten yang panjangnya tak terbatas dan tidak dipakai mengukur kontrol lain.** Yang menentukan ukuran (daftar pilihan, baris tombol) tidak boleh wrap, karena tinggi/lebar jadi berubah-ubah dan terlihat "tiba-tiba membesar".

WAJIB wrap (kalau tidak, terpotong di panel sempit):
- Judul/nama kartu: `TextWrapping="Wrap"` di TextBlock judul.
- Badge & label (ID, Attachments, Due, Labels): `WrapPanel`.
- Baris tombol aksi panel detail (Comment/Checklist/Move + 2 tombol ikon): `WrapPanel` — boleh turun baris, tapi ukuran tombolnya tetap 32 px.

DILARANG wrap:
- Item daftar pilihan ComboBox/AutoCompleteBox: satu baris, `TextTrimming="CharacterEllipsis"`, `MinWidth` 150 (lihat §5). Teks panjang jadi elipsis, BUKAN item dua baris.
- Teks di dalam tombol: `NoWrap` supaya tombol tidak menggemuk dan mengubah tinggi baris.
- Angka/nilai di kartu statistik dan kolom tabel: `NoWrap`.

Kalau sebuah elemen butuh ruang lebih: beri ruangnya dari awal (`MinWidth`, lebar kolom, atau ukuran tetap) — jangan biarkan dia "kecil dulu lalu membesar" setelah render.


## 22. Context Menu — wajib seragam di seluruh aplikasi

Menu konteks berbagi `BMachineMenuItemTheme`: font 11 DIP, tinggi minimum 22 DIP,
padding baris 8×3 DIP, padding popup 3 DIP, ikon 16 DIP, dan lebar mengikuti isi.
Submenu memakai inset yang sama. Kolom ikon diratakan per popup; slot shortcut kosong
tidak mengambil ruang. Jangan override padding, border, atau radius pada pemakai.
Pertahankan command, shortcut, submenu dan aturan visibility yang sudah ada.

SEMUA permukaan teks wajib memakai context menu aplikasi (tema ContextMenu/MenuItem
sendiri), BUKAN bawaan Semi.Avalonia:

- `TextBox` (kotak komentar, field, AutoCompleteBox di dalamnya)
- `SelectableTextBlock` (deskripsi kartu, log) — di sini menu bawaan muncul saat teks DIBLOK
- Kontrol lain yang menempelkan `ContextMenu` di ControlTheme-nya

Kenapa: Semi.Avalonia menempelkan menu bawaan berbahasa Mandarin (`剪切`/`复制`/`粘贴`) dengan
tema Semi di setiap ControlTheme TextBox/SelectableTextBlock. Override resource
(`TopLevelMenuItem`, `ItemContainerTheme`) TIDAK berpengaruh karena Semi mendefinisikan
resource itu di dictionary-nya sendiri. Satu-satunya cara andal: ganti `ContextMenu`-nya.

Cara pasang (sudah ada di `src/BMachine.App/App.axaml.cs`):
```csharp
Control.ContextRequestedEvent.AddClassHandler<TextBox>((c, e) => { ... menu.Open(c); e.Handled = true; },
                                                        RoutingStrategies.Tunnel);
```
- Tunnel class handler: jalan lebih dulu dari handler ContextMenu bawaan sehingga bisa
  dibatalkan dengan `e.Handled = true`.
- Item TextBox: Cut / Copy / Paste / Select All (Inggris, pakai `InputGesture` Ctrl+X/C/V/A;
  Cut & Paste di-disable saat `IsReadOnly`).
- Item SelectableTextBlock: Copy / Select All (Copy disabled kalau tidak ada `SelectedText`).
- Muncul permukaan teks baru (mis. kontrol teks pihak ketiga): tambahkan handler tipe itu
  di file yang sama, JANGAN biarkan terpasang menu bawaan.

### Empty state BATCH

Drop zone mengisi baris konten BATCH tanpa tinggi minimum paksa. Isi berupa ikon 18 DIP
dan satu judul, gap 6 DIP dan inset 8 DIP, terpusat dalam `Viewbox` Uniform/DownOnly.
Jangan tambah border kedua atau subtitle yang mengulang instruksi. Seluruh kotak tetap
menerima drop; layout HOME dan panel SOURCE/OUTPUT tidak ikut berubah.

## 23. Panel Edit Slot Radial (Settings → Script Manager → RADIAL MENU)

**Susun menu:** kartu selebar maksimum 354 DIP memuat pemilih submenu, petunjuk, lalu artboard 320×320 yang mengecil proporsional saat sempit. Roda induk memakai radius 72 dan cincin luar 128 DIP; sudut, urutan, dan anggota mengikuti menu live. Klik induk grup di roda atau pilih submenu dari halaman yang aktif; klik dua kali untuk detail induk. Klik anggota preview tidak menjalankan script, modul, atau aksi DOC.

Lepas item di item lain untuk **tukar dua posisi**, bukan geser semua. Slot kosong di roda induk hanya menaruh item di akhir urutan yang dipadatkan (*packed*); cincin luar hanya menerima pertukaran item yang tampil, tanpa slot kosong. Esc, lepas di luar target, atau kehilangan pointer capture tidak menyimpan perubahan. Urutan submenu disimpan per induk dalam `scripts.json` milik pengguna, dengan nama file, ID tab DOC, atau target modul sebagai identitas. Katalog/dokumen asli tidak berubah; jika tab/modul tidak tersedia, pilihan itu tidak digambar.

Dua mode, satu panel:

| Mode | Layout |
|------|--------|
| Awal (belum ada slot dipilih) | Roda radial di **tengah** area konten, panel SLOT DETAILS **tersembunyi** |
| Edit (slot dipilih / slot baru ditambah) | Panel SLOT DETAILS di kolom kanan, roda bergeser ke kiri (layout kiri-kanan) |

Keluar dari mode edit: tombol tutup (X) di header panel atau tombol **Esc**
(`KeyBinding Gesture="Escape"` → `CloseSlotDetailsCommand`) → roda kembali ke tengah.

Implementasi layout: satu `Grid x:Name="RadialRowGrid"` yang **kolomnya diatur code-behind**
(`UpdateRadialRowLayout()` di `SettingsView.axaml.cs`, dipanggil saat resize + saat
`IsSlotDetailsOpen` berubah):

| Kondisi | Kolom | Hasil |
|---------|-------|-------|
| panel tertutup | `*` (kartu maksimal 354 DIP) | roda **center**, dapat menyusut |
| panel buka, lebar cukup | `Auto, *` (roda kiri, panel kanan) | **kiri-kanan**, panel fleksibel |
| panel buka, terlalu sempit | `*` + baris `Auto, Auto` | panel turun baris (fallback, tidak terpotong) |

Kunci "tidak terpotong": kolom panel memakai `*` (bukan `Auto`, bukan lebar tetap) sehingga panel
ikut menyusut mengisi sisa lebar. `MinWidth` panel dipakai sebagai ambang keputusan di code-behind
(roda 354 + gap 16 + panel 280 + 8), bukan sebagai pemaksa lebar.

Chevron `<` `>` di kiri/kanan roda **tidak dipakai lagi** — pindah halaman pakai slot navigasi
`MORE`/`BACK` di roda itu sendiri (`IsNavigationReserved`).

Kenapa tidak boleh `ColumnDefinitions="*, Auto, *"` dengan panel lebar tetap: di jendela kecil
isi panel KELUAR dari tepi kanan jendela (field "Short Code" hilang separuh, tombol Hapus
terpangkas) karena kolom Auto tidak bisa menyusut.

Aturan tambahan untuk panel yang bisa muncul di samping konten lain:
- Panel detail wajib punya `MinWidth` (mis. 348) + `ClipToBounds="True"`.
- Baris tombol di dalam panel pakai `WrapPanel` (lebar alami tombol, turun baris kalau sempit) —
  JANGAN Grid `*, Auto, Auto`; kolom Auto tidak bisa menyusut sehingga label tombol saling menimpa.
- Beri `Margin` kanan/bawah pada anak WrapPanel supaya jarak antar-item tetap ada saat turun baris.

Struktur panel (urutan tetap):
1. Header: judul (eyebrow, `TextPrimaryBrush`) + subjudul 11 px + tombol X 28x28 (`ghost`).
2. Kartu file: permukaan `BgHoverBrush` + border 1 px; ikon 44x44 (bisa diklik ganti ikon);
   nama file 13 px SemiBold; path 11 px `TextSecondaryBrush` + `TextTrimming="CharacterEllipsis"`
   + tooltip berisi path penuh (path TIDAK boleh di-wrap sampai panel melar).
3. Field: dua kolom **sama lebar** (`*, *`), label 11 px Medium di atas input.
4. Baris aksi: tinggi tombol **seragam 32 px** — hanya `danger` (Hapus) + `primary` (Simpan).
   Tombol Mundur/Maju **dihapus**: memindahkan posisi slot dilakukan dengan **drag** slot di roda,
   bukan tombol. Jangan tambahkan tombol geser posisi lagi di panel.

DILARANG di panel ini:
- Baris spacer `*` di `RowDefinitions` (bikin jarak mati besar antar-elemen).
- Kolom field lebar tetap kecil (mis. 90 px) untuk input pendek — pakai `*, *`.
- Tombol aksi beda tinggi / beda padding antar tombol.

## 24. Baris tombol Master (tab BATCH) & isi tombol sekunder

Baris tombol master di bawah panel SOURCE/OUTPUT dibangun dari isi `Scripts/Master/*.py`
(`BatchViewModel.LoadScriptsAsync`), jadi nama file = nama tombol.

- **Hanya skrip PUBLIK yang jadi tombol.** Skrip helper yang di-import skrip lain memakai prefix
  `_` (mis. `_photoshop_utils.py`) dan WAJIB disaring dari baris tombol (`if (fname.StartsWith("_"))
  continue;`) — jangan tampilkan library sebagai aksi yang bisa diklik user. Skrip yang ingin
  disembunyikan sementara (mis. `_buat_master_buka_edit.py`) cukup diberi prefix `_`, bukan dihapus.
- **Label, ikon, dan URUTAN tombol datang dari `Scripts/scripts.json`** (`Name` / `IconKey` /
  `Order`), bukan dari XAML. Skrip tanpa entri memakai nama file apa adanya + ikon fallback
  `IconScript`. Tombol aksi manual yang menyertai alur master (mis. `DUPLIKAT PSD`) diletakkan di
  UJUNG baris — tepat setelah tombol `BUAT MASTER` — supaya urutannya tetap: jenis master
  (PROFESI, MANASIK, PAS FOTO, WISUDA) lalu aksi manual di ujung.
- **Tombol master WAJIB punya tooltip** (ikon-only 32×32 tidak menyebut skrip apa pun):
  `ToolTip.Tip="{Binding ToolTipText}"` dari `BatchScriptOption`. Isi tooltip = nama alias;
  kalau alias beda dari nama file, tulis `NAMA (file.py)` supaya jelas skrip mana yang jalan
  (mis. `ONE FOR ALL (buat_master.py)`). Jangan mengulang nama yang sama dua kali
  (`MANASIK (manasik.py)` salah).
- **Skrip baru muncul setelah app dijalankan ulang**; daftar tombol dibangun sekali saat start.
- **`scripts.json` (nama, urutan, ikon, enabled tombol) adalah DATA USER dan WAJIB hidup di
  `%APPDATA%\BMachine\`**, bukan di folder instalasi. Payload update menimpa seluruh `Scripts\**`,
  jadi menyimpannya di sana membuat pengaturan user balik ke bawaan setiap update (keluhan nyata:
  tata letak radial berubah setelah update). `Scripts\scripts.json` di folder instalasi hanya boleh
  dipakai sebagai **benih sekali pakai** (`File.Copy` saat file AppData belum ada). File AppData yang
  sama juga menyimpan urutan radial, alias, dan status ikon mata — satu sumber untuk semuanya.
  Karena itu `LoadScriptOrder()` juga harus melengkapi entri untuk skrip baru yang dikirim update.
- **Isi tombol sekunder WAJIB beda dari permukaan di belakangnya.** Token
  `ButtonSecondaryBackgroundBrush` tidak boleh dipetakan sama dengan `CardBackgroundBrush`/surface
  (di tema terang keduanya menjadi putih — terukur isi tombol 255,255,255 dengan latar 255,255,255):
  hasilnya tombol terbaca transparan dan hanya border 1 px yang terlihat ("background transparan,
  kelihatan ada garisnya"). Aturan palet: nilai tombol sekunder = surface digeser sedikit
  (lebih gelap di tema terang, lebih terang di tema gelap, `AppearancePaletteService`).
  DILARANG: menyatukan key tombol dengan key card/surface di `Brushes(...)` mana pun.

## 25. Aksi Image Preview (UnifiedTrello)

Image preview attachment memakai `ImageLightboxWindow`. Toolbar kanan-atas harus tetap satu grup
berisi ikon 16 px dalam tombol ikon 36x36 dengan tooltip: **Download Image**, **Copy Image**, lalu
**Close Viewer**. Tombol Copy memakai `IconCopy`, menulis `Bitmap` langsung ke clipboard Avalonia,
dan tidak menyimpan file sementara. Bitmap itu harus kompatibel dengan tombol **Paste Logo** pada tab
DOC; user bisa membuka preview Trello → Copy Image → tab DOC → Paste Logo tanpa download lebih dulu.

DILARANG menambah tombol teks, warna lokal, atau varian tombol berbeda di toolbar preview.

---

## Editor profil Inkfolk

Nama kerja tetap menggunakan `User.Name` (identitas checklist dan badge Trello). Alias disimpan
terpisah di `User.ProfileAlias`; tampilan identitas Dashboard mengutamakan alias dan kembali ke
nama kerja jika alias kosong. Nama untuk avatar adalah seed terpisah; alias tidak mengganti potret
yang sudah tersimpan tanpa perubahan avatar dan aksi Simpan.

Editor memakai Inkfolk 1.1.0 (MIT) secara lokal, enam kartu gaya, opsi yang diambil dari manifest
renderer, dan pratinjau statis. Pemilih baju muncul hanya pada Studio, Clay, dan Doodle. Render
preview didebounce dan diserialkan; ganti seed memperbarui keenam thumbnail, edit trait hanya
memperbarui preview. Desktop: preview dan latar di kiri, gaya dan trait di kanan. Di bawah 570 DIP bagian disusun ke
bawah; badan bisa di-scroll dan aksi tetap di bawah. Simpan membuat PNG dan resep yang berpasangan;
Batal tidak menyimpan alias atau avatar. Upload dan preset lama tetap tersedia.

## 26. Pembaruan (dialog startup + baris di flyout profil)

**Kapan dipakai:** cek update jalan SEKALI saat startup (`CheckForUpdatesBackground`), hasilnya
disimpan di memori (`UpdateInfo`). Hasil itu dipakai dua tempat, tidak pernah dicek ulang:

1. **Dialog startup** — `Views/Dialogs/UpdateDialogWindow` (menggantikan strip banner lama di
   `MainWindow.axaml`). Muncul HANYA kalau ada update dan versinya belum dipilih **Nanti**.
   Ditunda sampai `MainWindow.Show()` selesai (`MarkMainWindowReady()`) lalu dibuka sebagai
   *owned window* + `ClampToVisibleArea`, supaya selalu di depan dan tidak pernah keluar layar.
2. **Baris pembaruan di flyout profil** (atas menu Terminal/Laporkan Bug/Settings/Log Out,
   `DashboardView.axaml`) — muncul selama update tersedia, termasuk setelah user memilih
   **Nanti**. Ini penanda non-intrusif: `IsVisible="{Binding HasPendingUpdate}"` membaca flag
   **in-memory**, jadi membuka flyout TIDAK membaca folder share (UNC) → tanpa lag.

**Struktur dialog (atas ke bawah):** card dengan `RadiusMd` dan inset 16 DIP. Judul 18 DIP di kiri,
X di kolom kanan, lalu versi lama ke versi baru dan ukuran unduhan pada baris terpisah. Badan scroll
memuat peringatan simpan pekerjaan, judul Catatan rilis, poin versi, dan pilihan komponen jika tersedia.
Status ada di footer di luar scroll, selebar area isi, di atas indikator progres. Jangan letakkan
teks di samping indikator atau tampilkan alasan teknis manifest sebagai status sukses.

**Ukuran compact (jangan dinaikkan lagi):** `Width="380"` + `SizeToContent="Height"` +
`MinHeight="200"` `MaxHeight="520"` + `ScrollViewer MaxHeight="200"` untuk badan. Dialog HANYA
setinggi isinya, jadi tidak lagi 460x540: terukur 380x200 (satu versi tertinggal), 380x266 (2 versi),
380x324 (9 versi → badan scroll, tinggi terkunci). Struktur Grid `Auto,Auto,Auto` (bukan `Auto,*,Auto`,
yang memaksa baris badan mengisi sisa tinggi window).

**Baris aksi (§4/§17):** kedua tombol memakai `MinHeight="{DynamicResource DensityBtnHeight}"`
dan `Padding="{DynamicResource DensityBtnPadding}"`; modifier `updateAction` mengikuti font tombol.
Kedua aksi dikelompokkan di tengah dengan jarak 8 DIP; tinggi dan padding tetap mengikuti density.
`WrapPanel` boleh membungkus aksi bila kedua label tidak muat.
Saat menyiapkan update, aksi primary disabled memakai surface/foreground secondary dan opacity 0.8
agar tetap terbaca; status/progress tetap menjelaskan bahwa aksi sedang tidak tersedia.
Tombol primary memakai `BorderThickness="1"` dengan
`BorderBrush="{DynamicResource ButtonPrimaryBackgroundBrush}"` (warna sama dengan background)
agar luas isi kedua tombol IDENTIK (dulu 32 vs 34 px karena `BorderThickness` 0 vs 1 — diukur
user dengan penggaris).

**Alur state:** `CheckForUpdatesBackground` → kirim `UpdateStateMessage(info)` SEBELUM cek
"Nanti" (badge tetap tampil walau sudah didismiss) → `DashboardViewModel.Receive` set
`HasPendingUpdate` + `PendingUpdateVersion` → klik baris kirim `UpdateAvailableMessage(info)`
balik ke `MainWindowViewModel.ShowUpdatePopup`. Karena `messenger tidak mengantre`, state di-push
ULANG saat `DashboardViewModel` dibuat (`MarkInitialLoadComplete`).

DILARANG:
- Membaca `LocalUpdateService.CheckAsync` (folder UNC) saat flyout dibuka — cek hanya saat startup.
- `Height="..."` tetap pada tombol aksi dialog; pakai token `DensityBtnHeight` (§17).
- Warna hardcode di dialog (`Foreground="White"`, `Background="#..."`, `CornerRadius="<angka>"`);
  pakai `TextOnPrimaryBrush`, token brush, `RadiusPill`/`RadiusXxs`.
- `Foreground` lokal pada label/tombol aksi dialog — biarkan style `Button.<variant> TextBlock`
  (§8) yang menurunkan warna dari tombolnya; foreground lokal mematikan adaptivitas palet.
- `WindowStartupLocation="CenterOwner"` tanpa clamp: owner kecil bisa melempar dialog ke luar layar.

**Satu sumber update saja.** Pemilih channel (stable/experimental) sudah dihapus — tidak ada lagi
RadioButton channel di Settings → About, dan tidak ada folder `...\BMachine\experimental`. Urutan
folder yang dipakai `LocalUpdateService.ResolveCandidates` tetap:
`BMACHINE_UPDATE_DIR` → `Update.LocalPath` user → `DefaultFolder` (NAS) → `DriveLetterFolder` (drive U:).
Key DB `Update.Channel` sudah tidak dibaca; nilainya dibiarkan di DB (tidak berbahaya).

---

## 27. Panel Kelola Grup Radial (Settings → Script Manager → RADIAL MENU)

**Kapan dipakai:** mengelola grup custom radial (selain grup bawaan TOOLBOX) — membuat grup,
memasukkan script ke grup, mengosongkan, dan menghapus grup.

**Posisi (jangan dipindah lagi):** panel berada **di bawah roda**, satu kolom penuh, di dalam
`StackPanel` pembungkus — **BUKAN** anak keempat `RadialRowGrid`.

Alasannya konkret: `RadialRowGrid` dikelola `UpdateRadialRowLayout()` (§23) yang hanya mengenal dua
anak (roda + panel SLOT DETAILS) dan menulis ulang `ColumnDefinitions`/`RowDefinitions` saat resize.
Anak lain di grid itu tidak pernah diposisikan, jadi jatuh ke baris 1 kolom 0 (kolom `Auto` sempit di
kiri roda) dan terpotong di jendela kecil — gejalanya judul terpangkas jadi "KELOLA GR" dan tombol
`Tambah Grup` menonjol keluar border kartu.

**Struktur kartu grup (atas ke bawah):** judul 11 bold `TextSecondaryBrush` → baris
TextBox nama grup + tombol `Tambah Grup` (primary, tinggi 32) → teks bantuan 10 `TextFaintBrush` →
daftar kartu grup.

**Baris aksi tiap kartu grup** (Grid `*, Auto, Auto, Auto, Auto`, tinggi tombol **seragam 22 px**,
font 10, padding 0):

| Kolom | Isi | Classes | Lebar |
|-------|-----|---------|-------|
| 0 | nama grup 12 SemiBold | — | `*` |
| 1 | jumlah anggota, `"{0} file"` 11 `TextFaintBrush` | — | Auto |
| 2 | `Impor` | `primary` | 48 |
| 3 | `Kosongkan` | `ghost` | 64 |
| 4 | `Hapus` | `danger` | 44 |

Di bawahnya: daftar nama anggota 11 `TextSecondaryBrush` + `CharacterEllipsis`, lalu baris
`ComboBox` (isi = file `Scripts/Action`) + tombol `+` 28x28 `primary`.

**Semantik hapus (beda per jenis, jangan disamakan):**

| Target | Aksi |
|--------|------|
| Grup custom (`grp_*`) | hapus entri `__groups__.json` **dan** alias di `scripts.json` |
| Grup TOOLBOX (`__tb_group__`) | `Enabled = false` pada alias — grup tetap ada, disembunyikan dari roda |
| Item biasa di roda | `Enabled = false` pada alias; **jangan** hapus entri alias |

Menghapus entri alias untuk item biasa tidak permanen: pemindaian `Scripts/Action` berikutnya
membuat ulang entri tanpa `Enabled=false`, jadi tombolnya kembali muncul.

**Anggota grup = script khusus grup:** file anggota otomatis dikeluarkan dari roda utama (filter
`groupMemberNames` di `SettingsViewModel` dan `RadialMenuViewModel`), jadi tidak muncul dobel.
Akses hanya lewat cincin luar: tahan pointer 300 ms di item grup → cincin luar berisi anggota →
klik segmen menjalankan script. Grup tanpa anggota valid tidak ditampilkan sama sekali.

**Baris anggota bisa diedit:** tiap baris anggota punya tombol pensil → nama + kode + ikon
inline (Enter = simpan, `Batal` = keluar). Nilainya disimpan ke `scripts.json` per **nama file**,
jadi perubahan ikut terbaca oleh roda (cincin luar memakai `MemberDisplay` + `Code`/`IconKey` dari
alias, bukan nama file mentah). Ini satu-satunya jalan mengubah nama/ikon script berprefix `_`
(mis. `_tb_SELEKSI.jsx`) karena file berprefix `_` tidak pernah masuk daftar `ActionScripts`.

**Tampilan cincin luar:** alas segmen memakai `AppBackgroundBrush` yang sama dengan cincin utama,
dengan aksen hover di atas alas solid. Mode **Hanya ikon** menaruh glyph 18 × 18 DIP di pusat segmen,
tegak seperti ikon cincin utama. Nama lengkap tetap muncul di hub saat disorot; item tanpa ikon memakai
kode pendek agar slot tidak kosong. Mode dengan label tetap memakai ikon 12 DIP dan rotasi tangensial.

**Cincin luar menutup sendiri:** `RadialMenuViewModel` menyimpan `_submenuOwner` (item induk yang
cincinnya terbuka). Begitu pointer pindah ke item lain, ke ruang kosong, ke deadzone tengah, atau
keluar roda, `CloseOrphanSubmenu` menutup cincin itu. Cincin TIDAK ditutup selama pointer masih di
item induknya, supaya jalur keluar dari tombol (radius 72) ke cincin (radius 102–154) tetap mulus.
Aturan ini berlaku sama untuk cincin grup maupun cincin pilihan tab DOC.

**Hover hanya SATU elemen:** yang menyala hanya yang ada di bawah pointer. Saat pointer masuk cincin
luar (anggota grup / pilihan tab), wedge cincin DALAM milik tombol induk harus padam —
`HighlightItem` hanya menyalakan wedge dalam untuk item roda utama:
`IsWedgeVisible = VisibleItems.Contains(_currentHighlightedItem);`. `TabId` BUKAN penanda cincin
luar (anggota grup dibuat dengan `TabId = ""`), jadi memakai `TabId` untuk aturan ini membuat dua
sektor menyala sekaligus ("2-2 nya nyala"). Cincin luar tetap punya wedge hover sendiri
(`PieWedge` radius 104–152 dengan `IsVisible={Binding IsHighlighted}`).

`Impor` menyalin file `.jsx`/`.pyw` pilihan user ke `Scripts/Action` lalu menambahkannya sebagai
anggota — satu-satunya jalur untuk script yang belum ada di folder Action.

DILARANG:
- Menaruh panel ini di dalam `RadialRowGrid` (terpotong di jendela kecil, lihat alasan di atas).
- Binding command di dalam `DataTemplate` memakai `AncestorType=ItemsControl` atau
  `AncestorLevel=N` — DataContext-nya milik item, command jadi null dan tombol diam saja.
  Pakai `RelativeSource={RelativeSource AncestorType=UserControl}` + `CommandParameter="{Binding}"`.
- Tinggi tombol berbeda antar tombol di satu baris kartu.
- Menambah warna/radius hardcode; pakai token (§3) dan Classes tombol (§4).

---

## 28. Ikon Mata di MASTER SCRIPT (tampil/tidak di tab BATCH)

**Kapan dipakai:** Pengaturan → Script Manager → **MASTER SCRIPT**, satu baris per file
`Scripts/Master/*.py`. Ikon mata menentukan apakah skrip itu ikut jadi tombol di tab BATCH.

**Letak & ukuran:** baris master memakai Grid `Auto, *, Auto, Auto` — kolom 2 = ikon mata,
kolom 3 = pensil (Edit Script). Tombol memakai `Classes="Clear"`, ikon 14 px, `Margin="8,0,0,0"`,
hanya tampil saat baris TIDAK dalam mode edit.

**Dua ikon, bukan satu yang di-toggle warna:**
`IconEye` (`TextSecondaryBrush`) saat `IsShownInBatch` true, `IconEyeOff` (`TextFaintBrush`) saat
false. Tooltip statis: "Tampilkan / sembunyikan tombol ini di tab BATCH".

**Penyimpanan:** status disimpan sebagai `enabled` di `scripts.json` (key = **nama file**),
memakai field `ScriptConfig.Enabled` yang sama dengan penyembunyian item radial (§27) — dua
permukaan, satu field, karena keduanya berarti "jangan tampilkan". Nilai default (tanpa entri
alias) = **tampil**.

- `SettingsViewModel.ToggleBatchVisibility(ScriptItem)` membalik `IsShownInBatch`, menulis alias,
  lalu `SaveMetadata()` — yang juga mengirim `ScriptOrderChangedMessage`.
- `BatchViewModel` mendengarkan pesan itu dan menjalankan ulang `LoadScriptsAsync()`, jadi baris
  tombol BATCH berubah **tanpa restart app**. Jangan mengganti ini dengan "perlu restart".
- Filter di `BatchViewModel`: `if (hasAlias && !config.Enabled) continue;`.

**`buat_master_duplikat.py` — pengecualian yang disengaja:** file ini punya tombol sendiri di panel
OUTPUT, jadi TIDAK ikut deretan tombol footer. Ia hanya muncul di footer kalau user sendiri
menyalakan ikon matanya (`enabled = true`). Jangan mengembalikannya ke daftar footer secara
default — itu menggandakan tombol yang sama.

**Rename tidak boleh membatalkan status.** `OnSaveRequested` di `LoadScriptsForAsync` membangun
`ScriptConfig` baru; kalau `Enabled` tidak disalin, mengganti nama skrip akan memunculkannya lagi
di tab BATCH. Field itu wajib ikut.

DILARANG:
- Memakai ikon mata untuk hal lain (itu jalur visibilitas BATCH, bukan editor nama/ikon).
- Menampilkan tombol mata saat mode edit (kolom sudah dipakai Cancel/Save Changes).

---

## 29. Launcher Toolbox (layar depan ToolboxWindow)

Layar pertama ToolboxWindow adalah grid kartu modul, bukan lagi tab pill.

**Sumber data:** `ToolboxViewModel.Modules` (`ObservableCollection<ToolboxModule>`). Tambah/hapus/urutkan ulang melalui koleksi; `ItemsControl` memakai satu template. `LauncherCategory` dan `LauncherCaption` opsional; `Icon` yang tidak dikenal mendapat ilustrasi generik. Jangan pin modul tertentu ke sel atau memakai indeks koleksi dalam XAML.

**Grid seragam:** `LauncherTilePanel` memakai dua kolom pada lebar window mulai 760 DIP dan satu kolom di bawahnya. Semua baris memakai tinggi yang sama (isi tertinggi atau jatah viewport), dengan gutter 8 DIP. Baris terakhir yang belum penuh memakai seluruh lebar tanpa slot dummy. Jika isi lebih tinggi dari viewport, pertahankan tinggi minimum dan biarkan scroll. `Button.moduleCard` memakai `Height=NaN` dan presenter stretch agar tinggi tombol global tidak mengunci kartu.

**Header dan wajah kartu Panel Mantra:** brand kecil dan judul layar di satu header, tanpa title bar kedua. Kanan atas hanya tombol tutup; status proses tetap ada pada kartu dan footer, bukan badge SIAP/AKTIF. Setiap kartu punya kolom kiri berisi kategori, nama, deskripsi/detail atau progres, serta aksi BUKA/LIHAT/LOCKED di bawah. Area kanan berisi panel ilustrasi vektor tugas, dengan caption berwarna kontras yang menyesuaikan tema. Di bawah 760 DIP, kategori/detail/caption disembunyikan; judul, deskripsi, status proses, aksi, dan thumbnail tetap tersedia. Dilarang menutupi aksi dengan art, memakai watermark berulang untuk mengisi ruang, atau menambah animasi idle.

**State interaksi:** permukaan memakai `CardBackgroundBrush`, `SeparatorBrush` 1 DIP dan `RadiusLg`. Hover = `BgHoverBrush` dan `AccentColorBrush`, fokus = `BorderFocusBrush`. Area gambar tidak menerima input; seluruh kartu tetap menjalankan satu command native.

**State maintenance:** `IsEnabled=false` → `:disabled` opacity 0.5, status tampil sebagai chip
`Border.maintenanceChip` (amber, 11px) di samping judul, aksi jadi pill `LOCKED` (+ ikon kunci),
BUKAN tombol yang sama dengan OPEN. Jangan taruh status di slot tombol aksi.

**Kembali ke launcher:** `Button.breadcrumb` (`← TOOLBOX`, ghost, 12px `TextMutedBrush`,
hover `BgHoverBrush` + `TextPrimaryBrush`) menempel kiri-atas konten, `Margin="11,20,0,0"`
(11 = 20 padding konten dikurangi padding internal tombol), `IsVisible` = `IsBreadcrumbVisible`
(`!IsHomeVisible && !PsdBucinVM.IsManualModeActive`). DILARANG memakai pill mengambang di tengah-atas;
tombol back selalu di jalur kiri header.

**Buka modul:** kartu memanggil `OpenModuleCommand`; status proses tetap tampil di launcher ketika overlay ditutup.

**Akses radial:** slot lama BUCIN (`psdbucin_v3.pyw`) membuka Toolbox saat dipilih langsung.
Saat hover mencapai dwell radial, cincin luar menampilkan modul Toolbox yang aktif dari katalog launcher.
Pilih modul untuk membuka tabnya di jendela yang sama; slot, alias, urutan, dan grup skrip TOOLBOX (`_tb_*.jsx`) tidak berubah.

**Header modul:** nama modul aktif, breadcrumb Toolbox, dan tombol tutup. Pindah modul dari launcher; tidak ada tab modul kedua di dalam popup.

**Mantra Nama:** preset Hapus Kurung membuang karakter `(` dan `)` saja, bukan isi atau ekstensi.

## 30. Uniform grid responsif Mantra Bucin dan Mantra Nama

Semua panel utama mengisi tinggi ruang konten popup; jangan sisakan bidang kosong besar di bawah kartu atau di antara panel dan footer.

- **Mantra Bucin setup:** footer status/Clear/MULAI tetap di baris bawah. Dua drop-card memakai sel `*` seragam. Pada window landscape dengan lebar ≥720 DIP dan bukan portrait ekstrem, Master dan Foto berdampingan dengan gutter 12 DIP. Pada lebar <720 DIP atau tinggi >1.15× lebar, grid berpindah menjadi satu kolom dan dua baris dengan gutter vertikal 8 DIP. Isi dropzone berada pada row `*`; path + Pilih tetap di row bawah kartu. Drag-drop dan command tidak berubah.
- **Mantra Nama normal:** Preview dan Konfigurasi menjadi dua kartu `*` yang berbagi viewport pada lebar ≥900 DIP dan bukan portrait ekstrem; pada lebar <900 DIP atau tinggi >1.15× lebar, kartu bertumpuk atas-bawah dan masing-masing membagi tinggi yang tersedia. Preview list tetap punya scroll internal; Konfigurasi punya scroll tersembunyi yang tetap dapat digulir. Filter preview berada pada baris sendiri agar judul dan input tidak bertabrakan di panel sempit.
- **Advanced Mode Nama:** pertahankan isi, pasangan kiri/kanan, command, drag, serta pilihan List/Thumbnail. Seluruh panel boleh bergulir vertikal; panel referensi, target, dan review mempertahankan scroll internal. Jangan mengubah urutan atau logika rename.
- **Verifikasi:** ukur layout di window lebar, sempit, dan portrait; pastikan sel grid mengisi tinggi yang tersedia tanpa overlap, clipping, atau overflow horizontal. Pastikan footer Bucin tetap terlihat dan command native masih terpasang. Uji perubahan ukuran berulang agar mode kolom/baris kembali dengan benar.

**Mantra Ganda:** mode manual menawarkan Nama master + nomor dan Nomor saja. Footer menampilkan
nama pertama dan terakhir dari fungsi yang sama dengan eksekusi. Saat master dan folder data
terisi, ringkasan dan panel Aktivitas mengisi seluruh sisa tinggi di atas footer. Hanya daftar
aktivitas yang bergulir di mode folder; form manual tetap bisa digulir. Lokasi output tidak berubah.
## Settings — pengelompokan tujuan

General: bahasa, filter BATCH, visibility workspace, backup/impor dan jam sistem.
Account: nama kerja, alias/avatar, Trello/Google dan sinkronisasi board.
Shortcuts: rekam trigger global, referensi editor dan petunjuk slot radial.
Appearance: mode/palet, gaya, kepadatan, ikon, komponen menu/widget dan gerakan.
Override background/aksen/widget dilipat pada Lanjutan, bukan memenuhi halaman utama.
Automation: isi master script dan slot/grup radial. Paths: editor lokasi kerja.
Extensions: plugin. About: versi dan pembaruan.

Jangan mengubah key DB atau menggabungkan alias dengan nama kerja. Semua binding dan
command tetap digunakan sekali. Indeks navigasi lama 0–6 dipertahankan; Shortcuts=7.
Pencarian kategori mengikuti isi yang baru, bukan lokasi lama. Kontrol Appearance
tidak boleh menawarkan SaveProfile. Gaya radial berbeda dari isi slot radial.

## Sakuga C# — port kontrol bersama dari Rust

Sakuga memakai paper/ink netral dengan aksen ungu: dark #0E0E13/#16161C,
light #FDFDFB/#FFFFFF; outline ink dan shadow hard-offset tanpa blur. Radius
2/3/4/5/6 DIP mengikuti sumber Rust. Style gated melalui SakugaActive agar
Default/Ink kembali tanpa residu. Tidak mengganti template/input/command native.

Tombol aksi, input, kartu dan popup menerima layer bersama; ghost/chrome tetap
ringkas. Toggle memakai vektor, bukan atlas WebP. Scheduler hanya berjalan saat
ada efek aktif, memakai buffer snapshot reusable, lalu melepas referensi callback.
Off/reduced motion diperiksa sebelum membuat host efek. Tidak ada timer per kontrol.

Uji headless 40 tombol / 20 siklus style menghasilkan median 57.3 ms, maksimum
67.0 ms per siklus Default→Sakuga→Default termasuk dua layout; private bytes
88.4→88.1 MiB. Ini BUKAN FPS/latensi klik atau total RAM app harian. Cakupan
lanjutan yang belum parity: toast manga Rust, burst shards/puffs, pola widget,
chrome khusus, serta kontrol custom yang override lokal. Jangan menyebut full parity.

## Sakuga Web VFX — adapter native

Referensi upstream MIT `finktheartist/sakuga-vfx`, commit
7528b254aad27dbb60273ad37961457139da6680. Registry berisi 30 komponen,
gallery 31 kartu karena primary/secondary memakai komponen button yang sama.
38 lettering path asli dibundel di Assets/Sakuga/sfx/web beserta atribusi/lisensi.

Adapter CheckBox/Radio/TextBox/Slider/NumericUpDown/Expander/TabControl/ProgressBar
mengamati perubahan native tanpa mengubah value atau mengeksekusi command.
Satu host per top-level membatasi dua reaksi aktif, interval 100 ms, umur 450 ms.
Vektor burst/puff/slash/sparkle adalah adaptasi ringan, BUKAN salinan frame-perfect
core.js. Input teks/password tidak disimpan atau diperiksa. Progress don hanya
saat mencapai maksimum; tidak menandakan sukses backend. Rail Tabs menggantikan
efek klik/segmented lama pada kelompok yang diadopsi. Theme/reduced/Off/hidden
menonaktifkan reaksi; tidak ada timer per kontrol. Inventaris lengkap dan gap
harus dibaca sebelum mengklaim full parity: registry 30 bukan 30 fitur aplikasi.

Integrasi lanjutan: dropdown/menu/flyout/dialog/tooltip memakai adapter popup;
dropzone BATCH/Toolbox/Mantra memakai adapter drag tanpa mengubah data/Handled;
InAppToast mengirim reaksi arrival tanpa mengubah status hasil. Painted toggle
43 frame asli memakai shared atlas maksimal 128 px per cell (decoded ~3.6 MB).
Semua frame, termasuk ON/OFF, memakai kanvas upstream 150×162.5 terhadap
lebar switch referensi 108, dengan offset −75/−115.6 dari pusat. Jangan pangkas
atau regangkan endpoint. Side Panel di profil Dashboard memakai Switch Sakuga
44×24 sebagai dekorasi; status, klik, fokus, dan aksi keyboard tetap milik baris.
Trigger Katana memakai border pil 2 DIP, paper/ink, dan segitiga yang berbalik
saat daftar terbuka, pada bagian template Semi asli; jangan ganti popup native.
Squash/rebound tombol memakai scheduler yang sama dan mempertahankan transform native.
Renderer menambah bounded cel cube, contrail, splash ring dan lightning.
Belum frame-perfect: choreography staged/smear/liquid dari browser, serta
rating/swipe/hold/dial yang belum punya fitur native.
Jangan menambah hold-confirm pada aksi destruktif atau mengganti OTP enam digit
menjadi empat hanya karena demonstrasi web. Semua pintasan/drag/perintah tetap.

### Sakuga Tabs — Panel Manga

Berlaku pada rail navigasi Dashboard (HOME/BATCH/LOCKER), LogPanel
(EXPLORER/LOG/MASTER/DOC), dan Unified Trello (EDITING/REVISI/SUSULAN),
hanya saat tema Sakuga aktif. Setiap tab menjadi panel kertas `SakugaPaperBrush`
dengan frame tinta `SakugaInkBrush` 1 DIP, radius 4 DIP, inset 2 DIP, dan
bayangan cetak offset `SakugaButtonShadow`. Tab aktif mendapat wash
`AccentSubtleBrush` serta garis halaman tengah 20×2 DIP berwarna aksen; label
manga tetap tegas dan utuh. Hover memakai `AccentSubtleHoverBrush`, tekan
mengurangi bayangan, dan fokus keyboard menegaskan frame dengan `AccentColorBrush`.
Label ringkas di rail LogPanel: `REG`, `LOG`, `MASTER`, `DOC`, `TONE`; nama lengkap tetap di tooltip.
Tanpa separator internal. Margin horizontal 1 DIP per tombol memberi jarak 2 DIP antar tombol.
Pertahankan ukuran hit target, posisi label, perintah native, lebar tab responsif,
dan jarak 4 DIP antarbaris LogPanel pada lebar 180 DIP.

Tidak memakai segmented pill, garis aksen penuh, kotak besar di belakang setiap
menu, atau gerak yang mengubah layout. Pemilihan/fokus/perintah tetap native dan
langsung. Explorer Settings, Settings Light/Dark, workbook sheet, `TabControl`
atas, Default/Ink, nav radial, toolbar Forja, dan tombol aksi tidak berubah.

## Logout — tiga aksi langsung terlihat

Dialog lebar dasar 320 DIP, header dan warning ringkas, tiga tombol
28 DIP dengan gap 6 DIP. Aksi dua baris: Sign Out dan Restart sama lebar
berdampingan di baris pertama; Cancel memenuhi baris kedua. Viewbox Uniform/DownOnly menyusutkan dialog jika viewport
kurang; tidak ada scroll. Cancel/Restart/Sign Out selalu terlihat sekaligus.
Pertahankan command dan urutan aksi; jangan menjalankan logout untuk uji layout.

### Permukaan Sakuga: dialog, flyout, dan dropzone

Dalam tema Sakuga, gambar langsung di background kontrol agar pola sudut, garis tinta,
dan crater tidak mengambil ruang layout, fokus, klik atau data drop. Pada dialog dan
flyout Full, sheet turun singkat; dialog logout dan modal mendarat dengan lettering
ヒュン → ズドン. Saat ditutup, bilah シュッ dilukis di owner, **bukan** menunda penutupan.
Dropzone Toolbox/BATCH menampilkan crater pipih dan enam batu di kaki area; batu naik
pada drag-enter, lalu gelombang dan batu menyebar saat event drop diterima. ゴゴゴゴ dan
ドゴォン menyatakan interaksi, bukan operasi file berhasil. Maksimal 460 ms per beat;
tidak ada loop hover. Reduced motion/Off mempertahankan gambar diam. Default/Ink
mengembalikan background asli. Jangan mengubah susunan tombol logout atau menambah
checkmark/status sukses ketika mengubah dekorasi ini.

## Dynamic Island (Settings -> Dynamic Island, index menu 8)

Pill kecil mengambang di atas aplikasi lain, dirender Avalonia (bukan Buleen Rust).
Window: `SystemDecorations="None"`, `ShowInTaskbar="False"`, `Topmost="True"`,
`TransparencyLevelHint="Transparent"`, `WindowStartupLocation="Manual"`, `CanResize="False"`.
Satu instance static (`DynamicIslandWindow.Instance`), diatur `DynamicIslandService.Current`.

Isi pill (`Controls/DynamicIslandSurface.axaml`) dipakai BERSAMA oleh window nyata dan
pratinjau di Settings. Pill menampilkan jam dan tanggal; panel menggantikan pill, bukan
menumpuk di bawahnya. Panel memakai satu baris tab bernama: Ringkasan, Statistik (mode
Statistik/Lengkap), Aktivitas (mode Lengkap). Minimal hanya menampilkan Ringkasan tanpa
baris tab. Jam/tanggal pada Ringkasan tidak muncul bersamaan dengan jam/tanggal pill.

Aturan DILARANG:
- Jangan hardcode warna/hex di view pill; pakai token tema (`CardBackgroundBrush`,
  `BorderDefaultBrush`, `BgInputBrush`, `SeparatorBrush`, `AccentSubtleBrush`, `AccentColorBrush`).
- Jangan ubah indeks menu Settings lama 0-7 (General..Shortcuts). Dynamic Island = index 8,
  item ke-9, tanpa `Tag` kategori agar header kategori lama tidak bergeser.
- Jangan start island saat `allowExternalIntegrations:false` (QA/preview).
- Jangan pakai glyph Unicode untuk ikon; pakai `PathIcon` + resource `TablerIcons.axaml`.

Gaya Sakuga (khusus): saat `SakugaEnabled` true dan `IsSakuga` VM true (`DynamicIslandService`
menerima perubahan dari `AppearancePaletteService`), `Border.islandPill.sakuga` memakai
`SakugaPaperBrush`, border `SakugaInkBrush` dengan `ApplicationControlOutline` (2 DIP),
`ApplicationSurfaceShadow` (hard shadow, blur 0), dan `SakugaPaletteGradientBrush` untuk
strip. Tile statistik Sakuga memakai `SakugaPaperBrush` + border `SakugaInkBrush`.
Semua warna berasal dari `ApplicationAppearance.SakugaTokens(light, palette)`, jadi ganti
palet di Appearance langsung mengganti warna pill.

Ukuran (DIP) di `DynamicIslandAppearance.Metrics`: Compact 0.88 / Normal 1.0 / Large 1.12 dari
Collapsed 196x36, Expanded 392x220, radius 18, TopMargin 10. Posisi dari `Screen.WorkingArea`
dibagi `Screen.Scaling`, margin tepi 16 DIP. Hover default untuk setting yang belum pernah
disimpan; pilihan Click lama tetap dihormati. Di mode Hover, pointer keluar dari seluruh
panel mengembalikannya ke pill setelah 250 ms, terlepas dari opsi Auto-hide. Auto-hide
menunggu 1–15 detik saat pill ditinggal sebelum menyusut menjadi garis 44×4 DIP di area
interaksi 88×12 DIP. Pointer masuk lagi membatalkan hitung mundur. Satu surface memiliki
event pointer dan satu timer deadline; garis yang sudah idle tidak polling. Transisi window
200 ms mengikuti titik jangkar yang sama. Tidak ada notch, hitbox sebesar panel saat garis,
atau panah dan counter yang menduplikasi navigasi tab.

Palet Violet lama tetap terdaftar sebagai `Violet · Original Sakuga` (Dark `#0E0E13`, Shade `#16161C`, Accent `#7C3AED`, Light `#FDFDFB`) bersama lima pilihan baru; alias DB `Violet` tetap dipetakan ke palet lama. Custom manual warna Appearance tetap tersedia di mode Default/Ink.

Blueprint lengkap: `docs/DYNAMIC_ISLAND_BLUEPRINT.md`. Tes: `tests/BMachine.UI.RegressionTests/DynamicIslandTests.cs` dan `DynamicIslandRevisionTests.cs`.

## 31. Preferensi Tampilan dengan Draft Simpan/Batal

Halaman `SettingsView` → Appearance memakai satu alur edit draft untuk Bahasa, tema System/Light/Dark, warna aksen, palet template, gaya aplikasi, dan Reduced Motion Sakuga. Perubahan draft tidak mengubah resource aktif atau database sebelum `Simpan preferensi`; `Batal` memulihkan draft dari nilai tersimpan dan `Reset ke bawaan` hanya mengatur ulang draft (Dark, English, aksen bawaan, palet Classic, gaya Default, Reduced Motion mati). Tema/palet/aksen/lang wajib ditulis ulang ke state persisten hanya saat Save.

- Kartu tema = tiga pilihan sejajar `Auto`, `Terang`, `Gelap`; ukuran 84 DIP lewat `AppearanceThemeCardHeight`, latar/border pakai token theme, pilihan aktif menonjol lewat `AccentColorBrush`, bukan warna hardcode.
- Swatch aksen = opsi nyata dari `AppearanceAccentSwatches`, ukuran 34 DIP lewat `AppearanceSwatchSize`; warna dari `ColorOption.Brush`, pilihan aktif punya outline dan check. Jangan tampilkan `Random/Campur` atau `Custom` sebagai swatch.
- Gaya aplikasi pakai daftar `ApplicationStyles` (Sakuga hanya jika aktivasi tersedia). Reduced Motion tetap draft dan disabled kecuali gaya Sakuga aktif dan berlisensi; jangan menambah Auto Play/kualitas foto tanpa fungsi BMachine yang terimplementasi.
- Pertahankan palet template dan penyesuaian lanjutan yang sudah ada, tetapi tempatkan terpisah dari hierarki utama. Opsi lanjutan yang masih auto-save harus punya label yang membedakannya; jangan menamai tombol Save seolah menyimpan kontrol yang tetap immediate.
- UI automation/regression wajib membuktikan: mengubah draft tidak mengubah Settings.Theme/Settings.Accent/Appearance.Palette atau tema live; Cancel membuang draft; Save mengubah ketiganya sekaligus dan tema aktif; resize 900/500/360 DIP tidak clipping kartu tema. Screenshot render/test = preview headless; bukan screenshot VM.
- Test: `AppearancePreferencesTransactionTests` dan `SettingsModeTests`. Perubahan UI appearance belum boleh dipublish tanpa gate `mono-publish-guard` dan verifikasi visual VM.
