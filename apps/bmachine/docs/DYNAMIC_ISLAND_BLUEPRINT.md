# Dynamic Island BMachine — Blueprint Menu Pengaturan & Implementasi C#

> Status: blueprint + implementasi awal di `apps/bmachine`
> Bahasa UI: Indonesia (label utama), kode/komentar Indonesia mengikuti repo

## 1. Konsep

Dynamic Island adalah **pill kecil mengambang** di atas semua aplikasi (di luar jendela BMachine),
mirip notch/pill HP modern. Isinya ringkas:

- **Ringkas (collapsed)**: ikon status + jam `HH:mm` + tanggal pendek (`min`).
- **Terbuka (expanded)**: jam besar, badge status proses (JALAN/SIAP), 4 kartu statistik
  (EDITING / REVISION / LATE / POINTS — sumber sama dengan widget Dashboard), dan teks status proses.
- **Normal**: permukaan `CardBackgroundBrush`, border `BorderDefaultBrush` 1 DIP, radius pill,
  bayangan lembut.
- **Sakuga**: permukaan `SakugaPaperBrush`, outline `SakugaInkBrush` setebal `ApplicationControlOutline`
  (2 DIP), bayangan keras tanpa blur `ApplicationSurfaceShadow`, plus strip gradasi
  `SakugaPaletteGradientBrush` dari palet Sakuga aktif. Warna mengikuti palet Sakuga Dark/Light
  dan berubah otomatis saat tema/palet diganti.

Island C# ini **bukan** Buleen (plugin Rust). Keduanya bisa hidup bareng; island C# adalah fitur
bawaan BMachine yang dirender Avalonia.

## 2. Menu Pengaturan

Lokasi: **Settings → Dynamic Island** (item ke-9 di sidebar, index `8`, setelah Shortcuts).

### Sidebar
| No | Item | Index `SelectedMenuIndex` | Visibilitas |
|----|------|----------------------------|--------------|
| 0 | General | 0 | `IsGeneralVisible` |
| 1 | Appearance | 1 | `IsAppearanceVisible` |
| 2 | Account | 2 | `IsAccountVisible` |
| 3 | Extensions | 3 | `IsExtensionsVisible` |
| 4 | Automation | 4 | `IsScriptsManagerVisible` |
| 5 | Paths | 5 | `IsPathsVisible` |
| 6 | About | 6 | `IsAboutVisible` |
| 7 | Shortcuts | 7 | `IsShortcutsVisible` |
| **8** | **Dynamic Island** | **8** | `IsDynamicIslandVisible` |

Pencarian sidebar (`SettingsSearchQuery`) mencocokkan: `Dynamic Island Notch Pill Floating Mengambang Dashboard Stats`.

### Tata letak halaman (dari atas ke bawah)
1. **Judul** `DYNAMIC ISLAND` + deskripsi satu baris.
2. **Pratinjau** — kartu berisi `DynamicIslandSurface` asli (`DynamicIslandPreview`), dengan latar
   `AppBackgroundBrush`; chevron bisa diklik untuk buka/tutup, persis pill aslinya.
3. **Sakuga** — penjelasan singkat bahwa warna otomatis ikut palet Sakuga aktif.
4. **Kontrol** (kartu-kartu `Classes="SR"` / `Classes="Card"`):
   - Toggle **Tampilkan Dynamic Island** (`IsDynamicIslandEnabled`) → key `Settings.DynamicIsland.Enabled`.
   - **Posisi** ComboBox (`DynamicIslandPositionIndex`): Atas tengah / Atas kiri / Atas kanan / Bawah tengah → `Settings.DynamicIsland.Position`.
   - **Ukuran** ComboBox (`DynamicIslandSizeIndex`): Compact / Normal / Large → `Settings.DynamicIsland.Size`.
   - **Konten** ComboBox (`DynamicIslandContentIndex`): Minimal / Statistik / Lengkap → `Settings.DynamicIsland.Content`.
   - **Sembunyi otomatis** toggle (`DynamicIslandAutoHide`) → `Settings.DynamicIsland.AutoHide`; delay 1–15 detik (`DynamicIslandAutoHideDelaySeconds`) → `Settings.DynamicIsland.AutoHideDelaySeconds`.
   - **Cara membuka** pilih Click atau Hover (`DynamicIslandActivationMode`) → `Settings.DynamicIsland.InteractionMode`.
   - **Kepekatan (opacity)** Slider 60–100% (`DynamicIslandOpacityPercent`) → `Settings.DynamicIsland.Opacity` (format `0.00` invariant).

### Kontrak perilaku
- Semua perubahan disimpan ke DB lewat `SettingsViewModel.DynamicIsland.cs` → `PersistDynamicIsland(key, value)`
  dan mengirim `DynamicIslandChangedMessage(key, value)`.
- `DynamicIslandService` menerima pesan itu lalu membuka/menutup/mindahkan pill langsung.
- Default: aktif (`true`), posisi `TopCenter`, ukuran `Normal`, konten `Stats`, aktivasi `Hover` jika belum disetel, auto-hide `true` dengan delay 3 detik, opacity `1.0`. Pilihan Click yang tersimpan tetap berlaku.
- Saat `allowExternalIntegrations:false` (QA/preview), island tidak di-start di `App.axaml.cs`.
- Menu Dynamic Island tidak memakai kategori (`Tag`) agar header kategori lama tidak bergeser.
- `SelectedMenuIndex` lama 0–7 tidak berubah; DynamicIsland = 8.

## 3. Arsitektur C# (file)

| File | Peran |
|------|-------|
| `src/BMachine.UI/Services/DynamicIslandAppearance.cs` | Konstanta key DB, daftar pilihan + `Normalize*`, `Parse*`, `Metrics(size)`, `Place(position, …)`, `DescribePosition` |
| `src/BMachine.UI/Services/DynamicIslandService.cs` | Singleton `Current`; `StartAsync/Stop`, `LoadAsync`, setter `SetEnabledAsync/SetPositionAsync/SetSizeAsync/SetContentAsync/SetAutoHideAsync/SetOpacityAsync`, `UpdateStats/UpdateProcess/UpdateSakuga`, listener `ProcessStatusMessage`, `DynamicIslandChangedMessage`, `DashboardVisibilityChangedMessage`, `RefreshDashboardMessage` |
| `src/BMachine.UI/ViewModels/DynamicIslandViewModel.cs` | State tampilan (jam, tanggal, expanded, statistik, status, `IsSakuga`), `Metrics`, properti turunan |
| `src/BMachine.UI/ViewModels/SettingsViewModel.DynamicIsland.cs` | Binding halaman Settings, `LoadDynamicIslandSettingsAsync`, `SyncIslandPreview`, `ToggleDynamicIslandExpandedCommand` |
| `src/BMachine.UI/Views/DynamicIslandWindow.axaml(.cs)` | Window pill: `SystemDecorations=None`, `ShowInTaskbar=False`, `Topmost=True`, `Transparent`, posisi manual; `ApplyLayout()` menghitung ukuran + posisi dari WorkArea/skalasinya |
| `src/BMachine.UI/Controls/DynamicIslandSurface.axaml(.cs)` | Isi pill yang dipakai bersama window nyata dan pratinjau |
| `src/BMachine.UI/Styles/DynamicIsland.axaml` | Style `Border.islandPill`, `Border.islandPill.sakuga`, `Border.islandBadge`, `Border.islandStatTile`, `Button.islandToggle` (di-include dari `BMachineDesignSystem.axaml`) |
| `src/BMachine.UI/Messages/DynamicIslandChangedMessage.cs` | Pesan perubahan setting |
| `tests/BMachine.UI.RegressionTests/DynamicIslandTests.cs` | Tes normalisasi, ukuran/posisi, persistensi halaman Settings, render + toggle pratinjau, service restore |

Titik sambung di kode lama:
- `src/BMachine.UI/ViewModels/SettingsViewModel.cs` — properti `IsDynamicIslandVisible`, `IsDynamicIslandSelected`,
  `SidebarIconDynamicIsland`, notifikasi property, panggilan `LoadDynamicIslandSettingsAsync()` di akhir `LoadSettingsAsync`.
- `src/BMachine.UI/ViewModels/SettingsViewModel.Sakuga.cs` — `SyncIslandPreview()` saat `ApplicationStyle` berubah.
- `src/BMachine.UI/ViewModels/DashboardViewModel.cs` — perubahan `StatEditing/Revision/Late/Points`
  mengirim ke `DynamicIslandService.Current.UpdateStats(...)`.
- `src/BMachine.UI/Services/AppearancePaletteService.cs` — perubahan `SakugaEnabled` mengirim
  `DynamicIslandService.Current.UpdateSakuga(...)`.
- `src/BMachine.App/App.axaml.cs` — `DynamicIslandService.Current.StartAsync(_db)` setelah `mainWindow.Show()`
  (hanya bila `_qaOptions.AllowExternalIntegrations`); `HideWindow()` saat `desktop.Exit`.
- `src/BMachine.App/ViewModels/MainWindowViewModel.cs` — expose `CachedDashboardViewModel` (opsional untuk integrasi lanjutan).
- `src/BMachine.UI/Views/SettingsView.axaml` — item `SettingsItemDynamicIsland` + halaman konten `IsDynamicIslandSelected`.
- `src/BMachine.UI/Views/SettingsView.axaml.cs` — pemetaan index compact `9` item dan item baru => index 8.

## 4. Key DB (SQLite `KeyValueStore`, string)

| Key | Nilai | Default |
|-----|-------|---------|
| `Settings.DynamicIsland.Enabled` | `True` / `False` | `True` |
| `Settings.DynamicIsland.Position` | `TopCenter` / `TopLeft` / `TopRight` / `BottomCenter` | `TopCenter` |
| `Settings.DynamicIsland.Size` | `Compact` / `Normal` / `Large` | `Normal` |
| `Settings.DynamicIsland.Content` | `Minimal` / `Stats` / `Full` | `Stats` |
| `Settings.DynamicIsland.AutoHide` | `True` / `False` | `True` |
| `Settings.DynamicIsland.AutoHideDelaySeconds` | 1–15 seconds | `3` |
| `Settings.DynamicIsland.InteractionMode` | `Click` / `Hover` | `Click` |
| `Settings.DynamicIsland.Opacity` | `0.60`–`1.00` (invariant) | `1.00` |

## 5. Ukuran & posisi (DIP)

Skala ukuran: Compact `0.88`, Normal `1.0`, Large `1.12`.

| Metrik | Compact | Normal | Large |
|--------|---------|--------|-------|
| CollapsedWidth | 172 | 196 | 220 |
| CollapsedHeight | 32 | 36 | 40 |
| ExpandedWidth | 345 | 392 | 439 |
| ExpandedHeight | 137 | 156 | 175 |
| CornerRadius | 16 | 18 | 20 |

Posisi dihitung dari `Screen.WorkingArea` dibagi `Screen.Scaling`; margin tepi 16 DIP,
`TopMargin` 8 (Compact) / 10 (lainnya).

## 6. Style

### Aturan umum
- Semua warna dari token Design System / tema (`DynamicResource`), tidak ada hex raw di view.
- Ikon memakai `PathIcon` dengan resource `TablerIcons.axaml` (`IconPlayerRecord`, `IconPlayerPlay`, `IconChevronDown`).
- Ukuran/radius mengikuti `DynamicIslandMetrics`, bukan angka ajaib di view.

### Sakuga (khusus)
| Elemen | Token |
|--------|-------|
| Permukaan pill | `SakugaPaperBrush` (`CreatePaletteGradient` hanya untuk strip) |
| Border | `SakugaInkBrush`, thickness `ApplicationControlOutline` = 2 DIP |
| Bayangan | `ApplicationSurfaceShadow` (hard offset, blur 0) |
| Strip aksen (expanded) | `SakugaPaletteGradientBrush` |
| Badge status | `AccentSubtleBrush` + border `AccentColorBrush` |
| Tile statistik | `SakugaPaperBrush` + border `SakugaInkBrush` |
| Ikon aktif/status | `AccentColorBrush` |

Palet mengikuti `ApplicationAppearance.SakugaTokens(light, palette)` yang sama dengan seluruh
tema Sakuga; ganti palet di Settings → Appearance langsung mengubah warna pill tanpa kode tambahan.

## 7. Alur data

```
Settings UI (ComboBox/Toggle/Slider)
  -> SettingsViewModel.DynamicIsland.cs
     -> _database.SetAsync(key, value)
     -> WeakReferenceMessenger.Send(DynamicIslandChangedMessage(key, value))
        -> DynamicIslandService.Receive -> setter -> DynamicIslandViewModel
           -> DynamicIslandWindow.ApplyLayout() (ukuran/posisi/opacity)
DashboardViewModel.Stat* berubah
  -> DynamicIslandService.UpdateStats(...)
     -> DynamicIslandViewModel.Stat* -> DynamicIslandSurface (preview + window sama)
ProcessStatusMessage
  -> DynamicIslandService.UpdateProcess(...) -> IsProcessing/ProcessText
AppearancePaletteService (SakugaEnabled berubah)
  -> DynamicIslandService.UpdateSakuga(bool) -> border.sakuga style
App start (AllowExternalIntegrations)
  -> DynamicIslandService.StartAsync(_db) -> LoadAsync -> EnsureWindow -> Show
App exit
  -> HideWindow()
```

## 8. Pengujian

- `DynamicIslandTests`:
  `NormalizeAndParseUseSafeDefaults`, `MetricsScaleBySizeAndKeepCollapsedPillCompact`,
  `PlaceKeepsPillInsideTheWorkArea` (4 posisi), `SettingsDynamicIslandPagePersistsAndRestoresPreview`,
  `DynamicIslandPageRendersInsideSettingsAndToggleExpandsPreview`,
  `ServiceRestoresSavedStateAndSwitchesWithoutTouchingWindowVisibilityOnLoad`.
- Tes menu Settings yang diperbarui: `NavigationNoIconsRegressionTests` (9 item),
  `SettingsIconCatalogTests` (9 item, urutan selector), `SettingsSidebarResizeTests` (9 ikon).
- Suite regresi penuh harus tetap hijau: `dotnet test tests/BMachine.UI.RegressionTests/BMachine.UI.RegressionTests.csproj -c Release -p:SkipBuleenNative=true`.

## 9. Batas / lanjutan yang belum dikerjakan

- Isi saat ini: jam, tanggal, status proses, 4 statistik Dashboard. Media player (SMTC),
  fokus timer, kalender, clipboard, pet (seperti backup Dynamic Island lama / Buleen) adalah
  perluasan berikutnya — tempatnya di `DynamicIslandViewModel` + `DynamicIslandSurface.axaml`
  + sumber data baru di `DynamicIslandService`.
- Interaksi drag untuk memindah pill belum ada; posisi diatur lewat menu Settings.
- Auto-hide mulai saat pointer keluar setelah grace delay yang dapat diatur; scheduler hanya bekerja selama island expanded. Interaksi Click/Hover tersedia sebagai pilihan tersimpan.
- Verifikasi visual di VM/desktop belum dijalankan pada sesi ini; build dan tes headless hijau.

## 10. Riset prior art GitHub: apa yang membuat notch terasa rapi

Riset ini membaca README, design/architecture docs, serta beberapa source file yang tersedia publik.
Ini sintesis pola, bukan klaim sudah menjalankan atau mengukur semua aplikasi di mesin ini.

**Temuan utama dari sumber:**

Holm menjaga ukuran overlay tetap stabil dan menggerakkan bentuk di dalam clip.[11]
Loop spring berhenti setelah gerak settle.[12]
Hit-region notch Holm bisa melewatkan klik di luar pill.[2]
NotchIsland mencatat fixed-size window saat hover dan click-through ketika collapsed sebagai perbaikan hasil uji Windows VM.[3]
Release note NotchIsland juga menyebut perbaikan click-through dan auto-hide fullscreen.[4]
Equalizer NotchIsland hanya animasi saat terlihat.[4]
QNotch memisahkan shell dari feature modules.[6]
QNotch menganjurkan provider nonaktif untuk feature yang dimatikan.[7]
QNotch meminta state data unavailable tidak disamarkan jadi angka nol.[7]
Rainmeter dan Atoll memisahkan glance singkat dari panel.[8]
Idle skin Rainmeter nyaris tidak bekerja ketika tidak ada gerak.[8]
Pola-pola ini mendukung pendekatan aesthetic yang berbasis state dan transisi seperlunya.[1][3][8]


### Contoh relevan

Referensi paling dekat secara teknologi adalah Holm, yang ditulis dengan Avalonia/C#; NotchIsland berguna untuk perilaku hover, sedangkan QNotch untuk disiplin module/performa.[1][3][5]. Rainmeter dan Atoll membantu melihat pola live activity.[8][9]. Rekomendasi visual berikut adalah sintesis untuk identitas BMachine, bukan salinan mockup atau aset.

| Proyek | Pola yang terlihat | Pelajaran untuk BMachine |
|---|---|---|
| [Holm](https://github.com/ademerci/Holm) (C# + Avalonia) | Overlay transparan memakai host tetap; bentuknya di-clip dan dimorph. Detail arsitektur fixed-host tercatat di panduan proyek.[2] | Paling dekat secara teknologi: jangan mengubah ukuran/posisi native window setiap frame. Reserve ruang, morph isi/clip di dalam host, matikan scheduler saat settle, dan batasi hit-region ke pill. |
| [NotchIsland for Windows](https://github.com/Brozovec/NotchIsland-Windows) (C# + Avalonia) | Hover membuka halaman fitur; release v1.1 melaporkan fixed-size window + click-through saat collapsed sebagai perbaikan lompatan hover. Equalizer hanya hidup saat visible dan fullscreen punya auto-hide.[4] | State tertutup harus ringan dan tidak bergeser. Pikirkan fullscreen dan playback sejak awal. |
| [QNotch](https://github.com/Somafet/qnotch) (WPF) | Shell pill/panel dipisah dari feature modules; provider off tidak mulai kerja, data unavailable tidak dipalsukan sebagai nol. Snapshot per state dan batas idle CPU terdokumentasi.[6][7] | Media/fokus/clipboard kelak jadi provider opsional, event-driven. Buat snapshot headless tiap state dan ukur idle collapsed/expanded. |
| [Rainmeter Dynamic Island](https://github.com/itznotnelo/dynamic-island-rainmeter) | Memisahkan idle glance, hover, player, kalender/focus, dan pulse; spring + fade antar konten; warna mengambil nuansa artwork hanya ketika musik aktif.[8] | Idle tenang; event yang mengubah isi/warna; jangan membuat gradient bergerak terus. |
| [Atoll](https://github.com/Fuwni/dynamic-island-windows) / [WinIsland](https://github.com/walged/WinIsland) | Keduanya memakai pill ringkas + panel/halaman saat diminta; Atoll menunjukkan live activity di pill dan tools besar di halaman expanded.[9][10] | Pertahankan hierarki glance → satu live activity → panel, bukan mini-dashboard saat collapsed. |

### Rekomendasi visual BMachine (arah riset; belum mengubah kode)

**At rest**

```text
┌──────────────────────────── pill kecil, tetap di tempat ───────────────────────────┐
│   ●  10:42                                      EDITING 3  ·  1 proses aktif         │
└─────────────────────────────────────────────────────────────────────────────────────┘
```

- Satu baris, tinggi sekitar 34–38 DIP, centered; pilih `TopCenter` sebagai default yang paling familier.
- Isi idle hanya 1–2 glance penting (jam + satu status), tidak menampilkan 4 tile berukuran besar.
- Jika tidak ada aktivitas, status ringkas mereda ke ikon kecil/jam; jangan cetak “SIAP” besar yang terus meminta perhatian.
- Jangan resize OS window ketika pointer masuk. Sediakan lebar host maksimum lebih dulu; pusat visual pill tetap center.

**Hover / click**

```text
┌──────────────────────────  pill melebar dengan spring lembut ──────────────────────┐
│ ●  Proses BMachine berjalan · 03:12                          3 / 8 file             │
└────────────────────────────────────────────────────────────────────────────────────┘
             lalu klik / dwell → panel detail di bawah pill
```

- Hover dwell singkat (sekitar 120–150 ms) menghindari accidental open; keluar punya grace sekitar 300–400 ms agar pointer sempat masuk ke panel. QNotch SPEC menyarankan dwell sekitar 120 ms, close grace 400 ms, dan click/hotkey/Esc sebagai cara eksplisit membuka atau menutup panel.[13]
- Panel terbuka tumbuh dari pill (bukan muncul sebagai kartu terpisah): header mempertahankan anchor, konten masuk dengan fade/slide singkat.
- Ketika feature/provider tidak punya data, hilangkan segmen atau beri unavailable state; jangan menampilkan nol palsu.
- Live activity punya prioritas tunggal: proses BMachine yang sedang berjalan → timer/fokus aktif → musik/media → glance Dashboard → jam. Perubahan aktivitas hanya mengganti segmen relevan.

**Kontrak visual “aesthetic” yang disarankan**

1. **Silhouette bersih:** satu bentuk kapsul/notch; 1 px outline untuk normal; padding rapat dan baseline rapi. Radius besar hanya untuk capsule, kartu panel memakai radius BMachine Design System.
2. **Kontras berlapis, bukan efek berlapis:** latar stabil + satu outline + satu aksen. Hindari shadow bertumpuk, gradient memenuhi seluruh panel, banyak badge dan angka sama-sama bold.
3. **Animasi ada sebabnya:** hanya ketika membuka/menutup, mengganti live activity, atau progress berubah; satu spring untuk shape dan fade konten. Tidak ada timer animasi saat idle; hormati reduced motion.
4. **Teks pendek dan nyata:** judul track/proses diuji dengan string panjang dan Unicode; marquee hanya jika overflow dan hanya saat visible. Status harus memberi arti tanpa mengandalkan warna. NotchIsland memilih click ketika hover dianggap mengganggu browser tabs, jadi click mode perlu jadi alternatif eksplisit.[15]
5. **Tema BMachine biasa:** bentuk dan hierarki sama, warna dari token tema (bukan hardcode “Mac black”); default collapsed dibuat netral dan tidak menyaingi panel utama. QNotch menaruh jam, media, cuaca dan status pada glance pill, dengan panel untuk hal lain.[15]
6. **Sakuga khusus:** jangan sekadar menambahkan gradient. Pakai paper/ink sebagai satu identitas editorial: outline ink tebal, satu aksen palet pada status/progress, pola/speed-mark hanya pada transisi/event singkat, bayangan hard-offset sesuai Sakuga. Ketika idle, tetap bersih; reduced motion/Off menampilkan bentuk statis. Jangan mencampur paper Sakuga dengan kaca/transparansi realistis. WinOrbit memperlihatkan tema visual berbeda (termasuk Sakura) dan warna media yang adaptif; BMachine sebaiknya meminjam gagasan “warna mengikuti konteks” tanpa mengadopsi liquid-glass.[14]
7. **Responsif layar:** ukuran mengikuti DPI/scale dan WorkArea; multi-monitor, taskbar top, fullscreen/video/game, remote desktop, 125/150% scale dan layar sempit perlu QA. Pilihan posisi Settings adalah fallback, bukan pengganti hit-testing baik. WinOrbit juga membedakan capsule/notch/drop serta beberapa ukuran dan edge positions, memperkuat perlunya uji geometri pada beragam tepi layar.[14]

### Rincian implementasi aesthetic dari studi

Holm memakai host selebar tetap dan mengubah ukuran/kurva shape di dalam clip; ini menghindari window frame bergerak setiap tick.[11]
Spring-nya memisahkan width, height, radius, ear dan scale agar siluet bisa terasa kenyal tanpa mengguncang konten.[11][12]
RequestAnimationFrame berjalan hanya selama ada motion atau tween; selesai settle, scheduler berhenti.[12]
NotchIsland membenahi lompatan hover dengan fixed window size dan click-through ketika collapsed.[4]
Perbaikan yang sama membuat equalizer hanya bergerak saat terlihat, bukan terus-menerus di background.[4]
QNotch menetapkan idle CPU sebagai batas desain dan menyediakan snapshot semua state untuk memeriksa tampilan tanpa mengemudikan desktop.[6]
QNotch juga menganjurkan kerja event-driven, coalesce event bursts, dan menonaktifkan kerja tersembunyi yang tidak dibutuhkan.[7]
Windows guide-nya membedakan pill glance dengan panel penuh, serta mendukung click-open saat hover bentrok dengan tab browser.[14]
Rainmeter memakai spring untuk width/height dan fade-out konten lama sebelum konten baru tampil.[8]
Rainmeter mengambil warna gelap dari artwork ketika media aktif, lalu kembali ke tampilan clock ketika idle.[8]
Atoll menaruh waktu, cuaca, musik, timer, notes, clipboard dan mixer pada halaman berbeda, bukan seluruhnya di glance.[9]
Atoll juga menyebut perubahan size, susunan tab, dan item idle sebagai pilihan yang bisa dikustomisasi.[9]
WinIsland membedakan collapsed, mini-media dan expanded modes sebagai tiga tahap informasi.[10]
WinOrbit memisahkan aktivitas sekarang dari Control Centre yang lebih besar, dan menawarkan bentuk/sisi display yang berbeda.[14]
WinOrbit menyediakan bentuk Capsule, Rounded, Square, Notch atau Drop, dengan mode Slim/Regular/Tall.[14]
WinOrbit juga menyebut area transparan tetap click-through, animasi mengikuti pengaturan sistem, dan menipis ketika aplikasi fullscreen menutup posisinya.[14]

Dari studi tersebut, aesthetic yang cocok untuk BMachine bukan “lebih banyak widget”, tetapi **lebih pas konteksnya**: satu bentuk yang stabil, satu aktivitas yang diprioritaskan, gerak yang jarang tapi punya sebab, dan detail baru hanya setelah dibuka.[1][4][8]

### Arah implementasi yang direkomendasikan (tahap lanjut, bukan yang sudah selesai)

1. **Benahi shell sebelum menambah widget:** satu window overlay long-lived, fixed native bounds, non-activating/tool window, no taskbar; shape/hit region mengikuti pill. Untuk Avalonia, validasi platform-specific click-through/no-activate dengan Win32 adapter jika properti Avalonia tidak cukup.
2. **State machine eksplisit:** `CollapsedIdle`, `CollapsedActivity`, `ExpandedHome`, `ExpandedFeature`, `SuppressedFullscreen`, `Disabled`; view model memetakan aktivitas ke state, tidak mengikat semua provider langsung ke XAML.
3. **Animation scheduler tunggal:** event-driven, start hanya saat tween berubah; springs untuk width/height/radius/scale, batched layout, stop saat settled. Tidak ada per-second window resize, no per-control timers.
4. **Provider on-demand:** media via Windows media session; Dashboard stats pakai event saat nilai berubah; timer hanya saat timer aktif; provider dimatikan saat fitur off/hidden. Deduplicate timeline/status sama, decode/downscale cover di background thread dan cache bounded.
5. **Interaksi:** click/keyboard sebagai fallback hover; click-through hanya area transparan ketika collapsed; jangan mengambil keyboard focus sampai user memang membuka control input. Pertahankan panel ketika pointer ada di menu, slider atau field. Esc/tap-away menutup dengan grace period.
6. **Appearance:** normal pakai token BMachine, Sakuga adapter hanya mengganti surface/ink/accent; kedua mode berbagi markup/behavior yang sama. Uji light/dark + lima palet Sakuga, konten panjang, dan contrast.
7. **QA sebelum menyebut siap:** snapshots headless untuk idle, activity, expanded, Sakuga, light, fullscreen suppression, small display; pixel compare; real VM multi-DPI untuk topmost/click-through/focus; ukur startup, idle CPU, working-set, event burst, dan 30 menit idle. Baseline/threshold ditentukan dari pengukuran BMachine, jangan menyalin klaim angka repo lain.

### Status implementasi setelah revisi

Shell tetap berupa pill mengambang, bukan notch. Panel menggantikan pill saat terbuka agar jam dan tanggal tidak ganda. Tab Ringkasan, Statistik, dan Aktivitas memilih satu konten; tab yang tidak relevan disembunyikan sesuai mode konten. Hover keluar dari seluruh panel selama 250 ms mengembalikan pill. Auto-hide adalah tahap terpisah: setelah 1–15 detik di luar pill, yang tersisa adalah garis 44×4 DIP di hitbox 88×12 DIP. Masuk kembali membatalkan deadline dan membangunkan island. Jam diperbarui di batas menit saat terlihat; tidak ada polling saat garis sudah diam. Transisi ukuran window 200 ms; solusi fixed-size/click-through ala NotchIsland belum diadopsi.

Pilihan `Violet · Original Sakuga` memulihkan palet lama (`#0E0E13`, `#16161C`, `#7C3AED`, `#FDFDFB`) sebagai tambahan bagi lima palet yang ada. Palet manual biasa tetap disimpan dan digunakan kembali saat keluar dari Sakuga.

Belum tercakup: fullscreen suppression, click-through pada bagian transparan, media/weather providers, dan pemeriksaan native multi-monitor/DPI. Jangan klaim fitur-fitur itu atau menyebut interaksi native selesai sebelum diuji di VM.

> Catatan lisensi: sumber dipakai untuk studi pola dan bukan disalin ke BMachine. Bila nanti mengambil kode/aset, audit lisensi repo dan atribusi tiap proyek dahulu (misalnya NotchIsland menyatakan custom attribution license; WinOrbit GPL-3.0). [Repo][5][11]

## Sources

[1] https://github.com/ademerci/Holm
[2] https://raw.githubusercontent.com/ademerci/Holm/main/AGENTS.md
[3] https://github.com/Brozovec/NotchIsland-Windows
[4] https://github.com/Brozovec/NotchIsland-Windows/releases/tag/v1.1
[5] https://github.com/Somafet/qnotch
[6] https://raw.githubusercontent.com/Somafet/qnotch/main/ARCHITECTURE.md
[7] https://raw.githubusercontent.com/Somafet/qnotch/main/spec/README.md
[8] https://github.com/itznotnelo/dynamic-island-rainmeter
[9] https://github.com/Fuwni/dynamic-island-windows
[10] https://github.com/walged/WinIsland
[11] https://raw.githubusercontent.com/ademerci/Holm/main/Holm.App/NotchWindow.cs
[12] https://raw.githubusercontent.com/ademerci/Holm/main/Holm.App/NotchWindow.Motion.cs
[13] https://github.com/Somafet/qnotch/blob/main/SPEC.md
[14] https://github.com/Mahadi-Siraj/WinOrbit
[15] https://raw.githubusercontent.com/Somafet/qnotch/main/docs/windows/README.md
