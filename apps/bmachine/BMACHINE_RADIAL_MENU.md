# BMACHINE_RADIAL_MENU.md

> Untuk: agent lain (termasuk yang akan port ke Rust/Slint). Baca dulu bagian
> **1 Ringkasan** dan **2 Gambaran Besar**, lalu **3 Alur Menu Hidup** dan **4
> Alur Roda Pengaturan**. Daftar file di bagian 13.

---

## 1. Ringkasan bahasa sederhana

**Radial menu** = tombol utama menu akses cepat skrip di BMachine, bentuknya
"bullseye": cincin dalam berisi item item (07 tombol muka + tombol More/BACK
di bawah), cak rawing di atasnya, pusatnya menunjukkan status, dan **cincin
luar** yang muncul kalau dipindah (hover 300 ms) berisi subpilihan: tab DOC
(SEND-TEXT / SEND-LOGO) atau daftar anggota grup custom.

Prinsip yang paling penting:

1. **Ada DUA permukaan yang harus data-datanya sama, tak harus tampilannya
   sama** (inkarnasi live menu, dan roda di Pengaturan > RADIAL MENU).
   Data yang harus sinkron: daftar item, urutan, yang hidden, grup, alias.
2. **Tombol pada mouse Only bisa dibuka lewat hook global** (low-level
   keyboard/mouse hook). Tidak bisa dibuka lewat `PostMessage` / `SendInput`
   dari host komputer lain. Uji pakai xUnit (lihat Bagian 12) atau
   env `BMACHINE_RADIAL_TEST=1` untuk bypass hotkey.
3. **Drag = TUKAR dua item, bukan geser** (kecuali drop ke slot kosong).
   Urutan yang dipakai adalah urutan *yang tampil*, bukan nilai `Order` di
   `scripts.json` (agar item di halaman lain tidak ikut berubah).
4. **Wedge cincin dalam hanya menyala untuk item roda utama**, bukan untuk
   anggota grup / tab DOC. Ini aturan kunci (karena keluhan "2-2 nya nyala").

---

## 2. Gambaran besar

```
User menekan shortcut (default Win+Shift+' , Key=222, Modifiers=12)  ──┐
   │                                                                    │
   ▼                                                                    ▼
GlobalInputHookService (SharpHook TaskPoolGlobalHook, system-wide)
   │  OnTriggerDown → App.OnRadialTrigger(screenPos)
   ▼                                                                    ▼
App.axaml.cs : buat / reuse RadialMenuWindow(320x320, transparent, topmost)
   │                                                                  │
   ▼                                                                  ▼
RadialMenuViewModel(_db, _logService) → LoadScripts() + BuildVisibleItems()
   │                                                                  │
   ▼                                                                  │
Window XAML : VisibleItems (cincin dalam) + SubmenuItems (cincin luar) + │
             PieWedge highlight + hub label + More/BACK at 180°         │
   │                                                                  │
   ▼                                                                  │
PointerMoved → vm.UpdateHighlight(pos, windowSize) → highlight + dwell   │
   │                                                                  │
   ▼                                                                  │
PointerReleased → vm.UpdateHighlight(pos...) → ExecuteHighlighted()     │
   │                                                                  │
   ▼                                                                  ▼
ExecuteItem → (grup __tb_/custom → langsung ExecuteScript) | tab DOC →   │
PrepareDocSend(tabId) → doc_info.json terlebih dulu → ExecuteScript    │
```

Roda pengaturan (SettingsView) memakai arsitektur yang **sama persis** tapi
inject-able: `SettingsViewModel` menyimpan `RadialSlots` (7 slot), build
dari `BuildMergedRadialOrder()` yang sama seperti urutan roda hidup, drag
via `PreviewRadialSwap` / `CommitRadialPreview` / `CancelRadialPreview`.

```
Data: __groups__.json + scripts.json (AppData) ──► LoadScripts / LoadMetadata
     ├──► ActionItems (cincin dalam, aptal "_*" dan TOOLBOX.jsx disembunyikan)
     ├──► SubmenuItems (cincin luar: tab DOC / anggota grup)
     └──► RadialSlots (roda pengaturan, 7 slot + More/BACK)
```

---

## 3. Dua permukaan yang harus sinkron (DATA, bukan LOOK)

| | Permukaan **live** | Permukaan **pengaturan** |
|---|---|---|
| File VM | `src/BMachine.UI/ViewModels/RadialMenuViewModel.cs` | `src/BMachine.UI/ViewModels/SettingsViewModel.cs` |
| File View | `src/BMachine.UI/Views/RadialMenuWindow.axaml` | `src/BMachine.UI/Views/SettingsView.axaml` |
| Kelas slot | `RadialMenuItem` (XAML DataTemplate) | `RadialSlotViewModel` (ItemsControl, Canvas 200x200) |
| Urutan | `LoadScripts` → `ActionItems` diurut Order, lalu FullName | `BuildMergedRadialOrder()` (satu fungsi, dipakai drag juga) |
| Perbedaan look | transparan, wedge highlight dengan `RadialMenuHoverForegroundBrush`, cincin luar sebagai arc petal | solid pill preview, `RadialMenuHoverForegroundBrush` only sebagai foreground highlight |

Aturan: **satu sumber urutan di dalam `SettingsViewModel`** —
`RebuildRadialSlots` WAJIB memakai `BuildMergedRadialOrder()` (yang sama
dipakai drag). Jangan tulis filter/sort lagi di dalam `RebuildRadialSlots`.
Kalau suatu saat ada filter `|| c.Enabled` dobel atau definisi `Ord` ganda, roda
living dan roda pengaturan akan nyawa beda (item disabled tetap keliatan
di pengaturan padahal mati di menu).

---

## 4. Alur menu hidup (live menu)

### 4.1 Pemicu
- Hook global `GlobalInputHookService` (SharpHook `TaskPoolGlobalHook`, thread
  pool, event `OnTriggerDown/OnTriggerUp/OnMouseMove/MouseWheel`).
- Default config di DB kunci `"ShortcutConfig"` = `TriggerConfig`:
  `Type = Keyboard`, `Key = 222`, `Modifiers = 12` (bitmask: 1=Alt, 2=Ctrl,
  4=Shift, 8=Win → 12 = **Win + Shift + '**), *bisa diubah di pengaturan*.
- Ketika pemicu = keyboard: `OnHookKeyPressed` → `CheckModifiers` ok →
  `OnTriggerDown(GetCursorScreenPos())` (posisi kursor nyata via
  `GetCursorPos`, supaya tidak basi), `StartMoveTracking()` (katup mouse move
  hanya aktif selama interaksi).
- `App.OnRadialTrigger(screenPos)` (App.axaml.cs): buat `/ reuse`
  `RadialMenuWindow`; `new RadialMenuViewModel(_db, _logService)`;
  `vm.RequestClose += () => _radialMenuWindow?.Hide();`; bind DataContext;
  set posisi tengah kursor (`screenPos - width/2, screenPos - height/2`);
  `Show()` + `Activate()` + `vm.IsVisible=true` + `vm.ReloadScripts()`.

### 4.2 Isi window (RadialMenuWindow.axaml)
- Window: 320x320, `WindowStartupLocation=Manual`, `Topmost=True`,
  `Background=Transparent`, `TransparencyLevelHint=Transparent`, `CanResize=False`.
- 3 layer di atas background plate lingkaran:
  1. **Divider** (kanvas 200x200, garis 22.5° simetris 8 potong).
  2. **PieWedge highlight** (inner radius 44, outer radius 100, accent biru
     0.5 opacity, `IsVisible={Binding IsWedgeVisible}`).
  3. **Hub** (area 88x88) = `CenterTextTitle` (judul,) + `CenterTextSubtitle`
     ("Select").
  4. **Cincin luar** (`SubmenuItems`, kalau ada): annular wedge (inner 104 /
     outer 152) per tab DOC atau anggota grup; teks 60x28 dengan rotasi
     presisi `TextRotation` mengikuti lengkungan.
  5. **Cincin dalam** (`VisibleItems`): `ItemsControl` di Canvas 200x200, tiap
     item = tombol 36x36 (Button.MenuButton, corner radius 16, 32x32 padding
     0) ditempel di sudut grid.
- Template item `RadialItemTemplate`: tombol `Command={Binding
  DataContext.ExecuteItemCommand, ElementName=RadialRoot}` + `CommandParameter={Binding}`;
  ikon `PathIcon` atau singkatan auto (`GenerateShortName`) — **tidak pernah
  dua-duanya** (kalau ikon ada, teksnya disembunyikan, kalau tidak, teksnya
  tampil).
- Tombol navigasi `More`/`Back` (IsNavigation=true, IsHitTestVisible=False)
  selalu di sudut 180° (South), muncul kalau item lebih dari 7.

### 4.3 Pilihan item (UpdateHighlight)
`UpdateHighlight(Point mousePos, Size windowSize)` di `RadialMenuViewModel`:

1. `dist < 40 || dist > OuterBandMax (154)` → `HighlightItem(null)` +
   `CloseOrphanSubmenu(null)` (jangan tentu pindah halaman).
2. Kalau cincin luar ada (SubmenuItems.Count > 0) dan `dist >= OuterBandMin
   (102)`: cari item terdekat dengan `ClosestByAngle` (0°=Utara, searah jarum
   jam), highlight cuma kalau jarak sudut < langkah/2 (langkah = min(360/n, 45)).
   **Pindah ke item lain / ruang kosong → cincin luar ditutup
   (`CloseOrphanSubmenu`)** — cuma tidak ditutup kalau pointer masih di item
   induk yang sama (`ReferenceEquals(_submenuOwner, innerUnderPointer)`).
3. Band dalam: `ClosestByAngle(VisibleItems, ...)` dengan threshold
   `min(360/n, 45)/2`.
   - Item navigasi (More/BACK): debounce 400 ms setelah ganti halaman; klik
     → `CurrentPage=1` / `0` + `BuildVisibleItems()` (page switch pakai hover,
     **tidak ada chevron**).
   - Item biasa: `HighlightItem(closest)`, `UpdateSubmenuDwell(closest)`.

### 4.4 Dwell → submenu
- Timer 300 ms (`SubmenuDwellMs`) dijalankan pada item yang `HasSubmenu` atau
  `IsGroupSubmenu` dan bukan navigasi.
- `TryEnterSubmenu(item)`:
  - **Grup TOOLBOX / grup custom** (`IsGroupSubmenu`): baca `GroupMembers`
    (path file), bungkus `BuildOuterToolboxSubmenu(item.Angle, files,
    labels)` → cincin luar berisi file anggota grup. Klik langsung
    `ExecuteScript(path)` (tanpa PrepareDocSend).
  - **Tab DOC** (`HasSubmenu`): query tab DOC lewat
    `Messages.GetDocTabsRequestMessage` (lewat BatchViewModel, fresh dari
    memori); kalau hanya ada 0-1 tab, tutup. Kalau ada >1 tab, build outer
    ring: satu segmen per tab, posisi `Angle = ((start + i*45) % 360)`,
    `TabId = tab.Id` (field ini penanda saja; **jangan** dipakai sebagai
    penanda "cincin luar" — anggota grup punya TabId kosong).
- `ClearSubmenu()` di panggil saat reload/close: lepaskan highlight yang
  menunjuk item cincin luar (biar wedge/label tidak menempel).

### 4.5 Eksekusi
`ExecuteHighlighted()` → `ExecuteItem(_currentHighlightedItem)`:
- Item navigasi → abaikan (/servis);
- `IsGroupSubmenu` → abaikan (hanya pembuka cincin luar);
- `TabId` terisi (tab DOC) → `PrepareDocSend(tabId)` dulu; kalau gagal,
  lanjut dengan `doc_info.json` saat ini (BatchViewModel belum ada).
- `ExecuteScript(path)`:
  - `.jsx` → cek konfigurasi Photoshop path (DB `Configs.Master.PhotoshopPath`),
    `RunJsxInPhotoshop`.
  - `.pyw` → `psdbucin_v3.pyw` khusus: buka native `ToolboxWindow`;
    yang lain `RunPythonScript(path, true)`.
  - yang lain → `RunPythonScript(path, false)`.
- `RequestClose` → `_radialMenuWindow.Hide()`.

---

## 5. Alur roda pengaturan (settings wheel)

- **`RadialSlots` / `RadialSlotViewModel`**: 7 slot; `AbsoluteIndex` 0..15,
  `PageIndex` 0/1, `IsNavigationReserved` untuk More/BACK, `NavigationLabel`.
- `RebuildRadialSlots()` — satusatunya titik build slot:
  `var sortedScripts = BuildMergedRadialOrder();` lalu copy logic `ArrangeItems`
  (Canvas 200x200, Center 100,100, ItemRadius 72, ButtonSize 36, `btnHalf=18`),
  `packedAngles = { 0, 45, 315, 90, 270, 135, 225 }`, **tombol navigasi selalu
  180° (South)**. Item page 2 dimulai dari slot 8 (`RadialEditorPage * 7`).
- `UpdateRadialRowLayout()` di `SettingsView.axaml.cs` **hanya** me-_rewrite_
  kolom/row `RadialRowGrid` dan posisi roda + card detail. Panel pengelolaan
  grup harus diletakkan **di luar** grid (StackPanel bawahnya) — kalau masuk
  grid, sempit window → tertusup dan judul dipotong ("KELOLA GR").
- Drag: `PointerMoved/Released` di kartu roda; drop target = slot dengan
  **pusat tombol** (`slot.X/Y + 18`) dalam radius 60 px
  (`RadialSlotPicker.FindNearestForSlots`). JANGAN pakai radius 25 atau sudut
  dari (100,100) — koordinat pointer bergeser karena Canvas 200x200 hanya di
  tengah kartu.
- `UpdateRadialPositions()`: tiap slot menunjuk item dari
  `BuildMergedRadialOrder()` sesuai `AbsoluteIndex`.
- `SelectRadialSlot` / `MoveRadialSlotUp/Down` / `AddScriptToRadialSlotCommand`
  / `RemoveFromRadialSlot` / `SwapRadialSlots` / `PreviewRadialSwap` /
  `CommitRadialPreview` / `CancelRadialPreview` / `BeginRadialPreview` /
  `RestoreRadialSnapshot` — lihat Bagian 8.

---

## 6. Aturan data & file konfigurasi (saling terkait)

### 6.1 scripts.json (AppData `<appdata>\BMachine\scripts.json`)
- Dictionary string→`ScriptConfig` kunci = **nama file**, misal
  `"_tb_C-REDAKSI.jsx"`.
- Field: `Name` (tampil), `Code` (singkatan 4 huruf, kosong=auto), `IconKey`,
  `Order` (kunci urutan), `Enabled` (tersembunyi kalau false).
- **Hidden = alias `Enabled=false`, JANGAN hapus file** dari `scripts.json`.
  Penghapusan saja akan dikembalikan pada scan berikutnya.
- `Order` + `Enabled` juga dipakai untuk grup: key `"__tb_group__"` memberi
  nama/kode/ikon/order (Group TOOLBOX) — item tetap dibuat (supaya alias ada
  untuk `NormalizeAllOrders`) tapi `Type="GRP_DISABLED"` saat disabled.
- Boot: kalau file belum ada, copy dari `BaseDirectory\Scripts\scripts.json`
  (benih sekali). **Jangan tulis ke folder instalasi** — update LAN
  menimpa `Scripts\**`, jadi urutan/nama/ikon balik ke bawaan (gejala "tata
  letak radial berubah setelah update").

### 6.2 __groups__.json (AppData)
- `List<RadialGroupConfig>` (Key / Name / Code / IconKey / Order / Members).
- Key grup user = `grp_<yyyyMMdd_HHmmss>`; dipakai sebagai key di scripts.json
  aliasnya juga.
- `RadialGroupConfig.MemberItems` (`[JsonIgnore]`,
  `ObservableCollection<ScriptItem>`) dibangun ulang dari `Members` + metadata
  setiap kali (bukan disimpan). `OnSaveRequested` menulis alias sambil
  mempertahankan `Order` dan `Enabled`.

### 6.3 Aturan "tidak ada file hilang"
- File dengan prefix `_` tidak masuk `ActionScripts` sama sekali (tidak ada
  ScriptItem), bukan karena dihapus; mereka hanya bisa diakses lewat grup.
- `TOOLBOX.jsx` (file biasa) disembunyikan karena grup radial menggantikannya.
- Anggota grup yang ada di `groupMemberNames` akan diliputi grupnya, jadi
  tidak tampil di main ring.
- Item di luar roda (halaman lain) "diparkir" dengan `Order >= 10000` dan
  urutan relatif tetap (`OrderBy(Order).ThenBy(Name)`).

---

## 7. Aturan urutan & drag (inti: TUKAR, bukan geser)

1. `BeginRadialPreview()` → **jangan normalisasi**. Snapshot urutan sekarang
   (`_scriptAliases.ToDictionary(k => k.Key, kv => kv.Value.Order)`) sebagai
   balikannya. Kalau normalisasi di sini, item di luar roda diparkir ulang dan
   halaman lain ikut berubah — keluhan "jadi mengurut lagi aneh".
2. `PreviewRadialSwap(source, target)`:
   - restore snapshot dulu;
   - kalau `target` kosong → `ApplyRadialMove(source, target.AbsoluteIndex)`
     (remove + insert di urutan tampil);
   - kalau `target` ada → **tukar dua item di urutan tampil**
     (`BuildMergedRadialOrder`), lalu `WriteOrdersFromDisplay(sequence)` (urutan
     tampil 0..n-1) + `UpdateRadialPositions()`;
   - item lain tidak disentuh.
3. `CommitRadialPreview()` → `SaveMetadata()` + `RebuildRadialSlots()`.
4. `CancelRadialPreview()` → `RestoreRadialSnapshot()` + `RebuildRadialSlots()`.
5. `SwapRadialSlots(slotA, slotB)` — command "seperti switch": normalisasi
   urutan dulu (`NormalizeAllOrders()` = `WriteOrdersFromDisplay` dari
   `BuildMergedRadialOrder()`), lalu tukar `Order` dua alias, simpan, rebuild.
6. `ApplyRadialMove(script, targetIndex)` = remove + `Insert(Clamp(targetIndex))`
   pada urutan tampil → `WriteOrdersFromDisplay`.
7. Item di luar roda: `WriteOrdersFromDisplay` parkir mulai 10000, **oleh
   Order lalu Name** (agar relatif tetap, jangan random oleh tie-break nama).

Kenapa `Order` kalau ada dua? `BuildMergedRadialOrder` mengurut `OrderBy(Ord).ThenBy(s => s.Name)`.
Kalau dua alias punya `Order` sama, tie-break nama membuat urutan tidak
dikontrol oleh user — itulah "tidak mau pindah / aneh terurut lagi".

---

## 8. Hover & highlight (aturan "hanya satu elemen yang menyala")

- `HighlightItem(item)`:
  - `WedgeStart/Sweep` dari item yang di-hover;
  - `IsWedgeVisible = VisibleItems.Contains(_currentHighlightedItem)` →
    **cincin dalam hanya nyala kalau item di roda utama**, apa pun
    `TabId`-nya.
  - Catatan: yang dulu dipakai `string.IsNullOrEmpty(_currentHighlightedItem.TabId)`
    → menyebabkan anggota grup (TabId ""))
    ikut menyala wedge dalam. **Jangan kembali ke formula itu**; ada unit test
    `RadialSingleHighlightTests` yang memastikan.
- Cincin luar (anggota grup / tab DOC) punya wedge-nya sendiri
  (`PieWedge` radius 104–152, `IsVisible={Binding IsHighlighted}`).
- `PointerReleased` di `RadialMenuWindow.axaml.cs` (terdaftar bersama
  `PointerMoved` di constructor) memanggil `UpdateHighlight(releasePos)`;
  kalau pos di deadzone (<40) atau luar window (>154) → center point → forced
  clear (mencegah cincin luar menempel setelah lepas tanpa memilih). Karena
  `PointerMoved` cuma fire saat pointer bergerak, titik diam di ikon grup
  lama-kala bikin ring terbuka forever tanpa handler ini.
- `CloseOrphanSubmenu(innerUnderPointer)` dipanggil di 3 jalur: deadzone
  (null), luar window (null), inner band (item di bawah pointer) — dan
  **tidak** menutup saat pointer masih di owner.

---

## 9. Triggers & test infra (jangan asumsikan "harus bisa dipicu dari host")

- Trigger cuma lewat `GlobalInputHookService` (SharpHook, global, low-level).
  `PostMessage` (computer_use key/hotkey) dan `keybd_event`/`SendInput`
  (PowerShell host) **tidak** masuk ke hook. Jangan coba ulang dengan
  delivery mode lain.
- VM headless: akun guest `abeng` passwordless (kosong), tidak "123" — gagal
  login dengan password; `guestcontrol` error `VBOX_E_IPRT_ERROR`. Path ini
  belum terbuka.
- Uji-level (naik biaya): (1) xUnit `RadialMenuViewModel` langsung
  (`new RadialMenuViewModel(null)` + `VisibleItems`/`SubmenuItems` manual +
  `UpdateHighlight(new Point(cx, cy - radius), new Size(320,320))` — radius
  128 = cincin luar, 70 = cincin dalam); (2) minta user trigger manual
  (Win+Shift+' , pindah ke ikon grup, lepas tanpa klik) + screenshot;
  (3) dev flag `BMACHINE_RADIAL_TEST=1` (App.axaml.cs) buka menu otomatis
  tanpa hotkey — beda dari `BMACHINE_APPDATA_ROOT` (isolasi AppData untuk
  test otomatis).

---

## 10. Pastikan perubahan (build & test)

```powershell
dotnet build apps/bmachine/src/BMachine.App/BMachine.App.csproj -c Release
dotnet test apps/bmachine/tests/BMachine.UI.RegressionTests/BMachine.UI.RegressionTests.csproj -c Release
```

- `PanelStateRegressionTests.RadialHoveredItemUsesThemeContrastForeground`
  asserts markup literal `DynamicResource RadialMenuHoverForegroundBrush` di
  `RadialMenuWindow.axaml` — **restyling live menu yang sembarangan akan
  gagal**, dan assertion harus diupdate dalam commit yang sama.
- `RadialSettingsConsistencyTests`: cek ada **satu** filter `|| c.Enabled)` dan
  **satu** definisi `int Ord(ScriptItem s)` di `SettingsViewModel.cs`
  (guard anti-duplikasi filter/sort).
- Nama test yang paling sering direferensikan:
  `RadialSlotPickerTests` (7 kuadran, gap tetap dapat target, deadzone),
  `RadialSingleHighlightTests` (outer-ring hover tidak lights inner wedge),
  `RadialDragBehaviorTests` (drag = swap 2 item saja, item lain tetap, batal
  rollback, simpan scripts.json AppData), `RadialSettingsConsistencyTests`,
  `RadialOuterRingReleaseTests` (PointerReleased handler + owner guard).

---

## 11. Panduan port ke Rust/Slint (`apps/bmachine-rs/`)

Cabang/bobot yang dipakai di C# (pastikan tetap terpantau):

1. **Layout tetap 8 arah**: 0° (North), 45°, 315°, 90°, 270°, 135°, 225°;
   navigasi More/BACK selalu 180°. Jangan ubah grid.
2. **2 permukaan berdatangan**: live menu + roda pengaturan. Dalam Rust,
   satu *source of truth* urutan (mis. `BuildMergedRadialOrder`→sinonim
   Rust: `scripts` + `radial_groups` + `scripts.json` alias), kedua layar
   (Slint `Vector<Slot>`) dirender dari sana.
3. **TOOLBOX di inner ring** = grup script `TOOLBOX` yang membuka outer ring
   berisi 5 `_tb_*.jsx` (`_tb_C-REDAKSI`, `_tb_FOOTNOTE`, `_tb_IMAGE_SIZE`,
   `_tb_NOMORSATSET`, `_tb_SELEKSI_ALAM.jsx`). Jangan ganti dengan launcher
   tab (MantraNama / MantraGanda / PsdBucin).
4. **`SEND-TEXT` / `SEND-LOGO` outer ring** = berdasarkan jumlah tab DOC
   (1, 2, ...) dari state batch/doc, bukan label statis. Saat dipanggil,
   tulis `doc_info.json` untuk tab tersebut dulu.
5. **Rumus geometri yang bersifat hardware-independent** (Slint vs Avalonia
   beda titik nol): gunakan polar-angle formula yang sama: `x = cx + r*cos(a)`,
   `y = cy + r*sin(a)`, angle 0°=Utara, searah jarum jam; `ItemRadius=72`,
   `ButtonSize=36`, `LabelOffset=30`, `OuterBandMin=102`, `OuterBandMax=154`,
   `SubmenuDwellMs=300`, `MaxVisibleItems=7`. Hitung grid angle di Rust,
   bukan di XAML/CSS.
6. **Hook global**: Slint/rust tidak punya SharpHook; butuh low-level input
   hook (mis. raw_input / windows hook) yang memancarkan posisi kursor,
   bukan hanya event jendela. Kunci default tetap `Key=222, Modifiers=12`
   dibaca dari DB `ShortcutConfig` (JSON: Type/Key/Modifiers), dikirim ke VM
   via message (`UpdateTriggerConfigMessage`), hook update confignya sendiri.
7. **State yang harus sync lewat menu**: `scripts.json` (alias Name/Code/
   IconKey/Order/Enabled) + `__groups__.json` (Key/Name/Code/IconKey/Order/
   Members) + `doc_info.json` (tab DOC, ditulis lewat PrepareDocSend).
8. **Biarkan cincin luar tutup saat pointer keluar dari owner** (setidaknya
   di deadzone & luar window), sebab di C# ini baru diperbaiki 2026-11-25
   lewat `PointerReleased`.
9. **Test**: port xUnit test di atas ke Rust (menguji ViewModel logika tanpa
   UI) — jangan cukup menguji teks markup/teks CSS.

---

## 12. File peta (baca urutan)

```
src/BMachine.App/App.axaml.cs                — hook wiring (OnRadialTrigger/Release/Move), _radialMenuWindow, BMACHINE_RADIAL_TEST=1
src/BMachine.App/ViewModels/MainWindowViewModel.cs — LoadShortcutConfig → UpdateTriggerConfigMessage
src/BMachine.UI/ViewModels/RadialMenuViewModel.cs — menu hidup: LoadScripts, ArrangeItems, UpdateHighlight, dwell, ExecuteItem, ClearSubmenu
src/BMachine.UI/ViewModels/RadialSlotViewModel.cs — slot roda pengaturan
src/BMachine.UI/ViewModels/SettingsViewModel.cs — RebuildRadialSlots, BuildMergedRadialOrder, drag (Preview/Commit/Cancel), SaveMetadata
src/BMachine.UI/Views/RadialMenuWindow.axaml(+.cs) — window 320x320, PointerMoved/Released, RadialItemTemplate, wedge & hub
src/BMachine.UI/Views/SettingsView.axaml(+.cs) — roda 7 slot, RadialSlotsControl, UpdateRadialRowLayout, AddScriptToRadialSlotCommand
src/BMachine.UI/Models/RadialGroupConfig.cs / ScriptConfig.cs / ScriptItem.cs — data model
src/BMachine.UI/Services/RadialSlotPicker.cs — FindNearestForSlots (pusat tombol, radius 60)
src/BMachine.UI/Services/GlobalInputHookService.cs — SharpHook TaskPoolGlobalHook, TriggerConfig, events
src/BMachine.UI/Models/TriggerConfig.cs — Type/Key/Modifiers (1=Alt 2=Ctrl 4=Shift 8=Win)
tests/BMachine.UI.RegressionTests/*.cs — 5 test class (lihat Bagian 10)
```

---

## 13. Funfact kecil yang jarang diketahui

- `RadialSlotsControl` di SettingsView.axaml bukan sebuah class; itu
  `x:Name` ItemsControl (`x:Name="RadialSlotsControl"`) dengan `ItemsPanel =
  Canvas 200x200`; posisinya diatur lewat binding `X/Y` dari `RadialSlotViewModel`.
- `RadialSlotViewModel.AbsoluteIndex` 0..15 → maksudnya: 7 slot per halaman +
  8 slot page-2 (namun setiap halaman hanya 7 slot script + 1 nav) — nilai
  tersebut yang dipakai `UpdateRadialPositions` & `ApplyRadialMove` untuk
  menentukan slot tujuan.
- Wedge highlight (inner) dan cincin luar **berbagi** `PieWedge` instances
  dalam XAML (inner wedge `IsWedgeVisible`, outer wedge `IsVisible`), jadi
  perubahan `IsWedgeVisible` langsung mewarnai wedge dalam; anggota grup
  tetap punya wedge-nya sendiri di cincin luar.
- Hardcode window 320x320; `RadialMenuWindow` dibuat sekali dan dipakai
  ulang (`_radialMenuWindow` di App), `Closed += null` dipanggil kalau
  ditutup. `Deactivated` → `Hide()` otomatis (jangan close).
```

Silakan baca ulang bagian yang punya risk (10, 11, 12) sebelum dipakai di port; konstanta yang ada di kode dipastikan match file yang saya baca. 

Satu catatan prosedur: ini **hanya dokumen**, bukan perubahan aplikasi — sesuai aturan cikal-bakal, tanpa version bump dan tanpa distribusi ke server update LAN. 🔒</div>)