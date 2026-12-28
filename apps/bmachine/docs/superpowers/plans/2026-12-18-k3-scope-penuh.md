# K-3 Scope Penuh — Revisi Implementation Plan

> **Untuk pelaksana:** jalankan task-by-task setelah persetujuan abeng, memakai executing-plans. Checkbox di bawah adalah pekerjaan implementasi mendatang, bukan pekerjaan yang telah dilakukan.

**Goal:** membuat kegagalan nyata K-3 dapat didiagnosis tanpa mengubah hasil, status, fallback, urutan eksekusi atau lifecycle aplikasi.

**Architecture:** gunakan `IProcessLogService.AddLog(string)` yang sudah ada untuk UI, ditambah adapter stateless/no-throw untuk kanal diagnostik berkas yang sudah digunakan aplikasi. Tidak menambah library, singleton logger, DI container, atau refactor bisnis. Program crash handler dipisahkan dan dikerjakan terakhir.

**Tech Stack:** C# 12, .NET 8, Avalonia 11, CommunityToolkit.Mvvm, System.IO, logger proses existing.

**Spec:** body task `t_6f803f7a`, keputusan scope abeng 18 Desember, `ARCHITECTURE_AUDIT_FOUNDATION.md` bagian K-3; revisi menggantikan rencana `t_de39ef48`.

**Status:** RENCANA SAJA. Tidak ada kode aplikasi diubah, tidak ada commit/push, build/test/dev-run aplikasi belum dijalankan. Parser inventaris sementara di scratch benar-benar dijalankan dengan SDK 8.0.413; itu bukan build aplikasi. Revisi kecil sesuai verdict `t_7688e599` menunggu pemeriksaan ulang @reviewer, lalu persetujuan eksplisit abeng; bukan izin implementasi otomatis.

## Global constraints

- Hanya K-3; tidak menyentuh S-1 EventBus, S-2 instance DatabaseService, C-1 scheduling/async, K-2 class raksasa.
- Jangan narrow/widen catch/filter, rethrow baru, menghapus rethrow lama, mengganti return, status, rollback, retry, fallback, urutan await, event/messenger, queue atau refresh.
- Observasi task shortcut dan log kegagalan queue di §5 merupakan perubahan observabilitas eksplisit yang perlu persetujuan. Bukan alasan untuk mengubah C-1.
- Tidak mengubah BDater, Rust, scripts updater, resource/XAML/tema, konfigurasi database harian, atau package.
- Working tree sudah dirty sebelum sesi. Baseline adalah SOURCE WORKING TREE, bukan HEAD. SHA HEAD saat baca: `5bd761dc6fa386f72f9ef86ce793c54c2de09a0c`.
- Hotspot dirty: SettingsViewModel, App.axaml.cs, MainWindowViewModel, ThumbnailCacheService, BatchViewModel, BaseTrelloListViewModel dan wiring Dashboard. Tidak boleh overwrite/revert pekerjaan lain. Baseline ulang setelah koordinasi Lead.
- Implementasi nantinya tetap membutuhkan dev-run baru di VM dengan database harian, tanpa `BMACHINE_APPDATA_ROOT`; screenshot capture/background, bukan mouse fisik user. Rencana ini tidak menjalankan UI.

## Review focus

1. Logger gagal/disk readonly/dispatcher mati: diagnostik tidak boleh mengganti exception/return atau memicu recursion.
2. DB/task shortcut gagal setelah method kembali: log nyata, pesan messenger tetap tidak menunggu simpan selesai.
3. Duplicate file gagal di worker: status queue/undo/refresh tetap baseline, error dicatat pada catch worker yang benar.
4. Thumbnail, converter, cancel, cleanup massal: tidak mengisi 1000 log dengan noise setiap item/keystroke.
5. Dashboard InitializationTask gagal: ERROR, tetapi navigation dan IsLoadingDashboard tetap baseline; tidak mengubah startup menjadi fatal.

## 1. Inventaris ulang dan rekonsiliasi

### Metode nyata

Seluruh `src/**/*.cs` (termasuk file untracked feature existing) dibaca dari disk; `bin/obj` dikeluarkan. Parser **Roslyn SDK 8.0.413** memakai `CatchClauseSyntax`, bukan grep untuk menentukan catch C#. String biasa, interpolated/verbatim strings dan script PowerShell bukan syntax catch. Body tanpa statement dipisahkan menjadi whitespace-only dan komentar **di antara brace**; komentar setelah `catch { }` tidak masuk body. Return dihitung hanya bila catch terdekat adalah catch tersebut, sehingga return catch nested tidak dihitung dua kali. Debug adalah catch mengandung `Debug.WriteLine`; bisa overlap return atau catch luar/nested.

Parser sementara dan ledger lengkap disimpan sebagai attachment task, bukan ditambahkan ke project aplikasi. `k3_roslyn.json` mencakup 522 catch C#; `k3_decisions.json` mengklasifikasi semua 293 lokasi union yang relevan. Lampiran A memberi lokasi/method/disposisi setiap kandidat, bukan sekadar nama hotspot.

### Angka yang berlaku

| Metrik | Reviewer | Source sekarang | Penjelasan |
|---|---:|---:|---|
| Catch tanpa tipe, satu baris, regex tekstual | 132 / 35 file | **132 / 35 file** | Cocok; ini masih memasukkan 5 teks PowerShell. |
| Catch tanpa tipe termasuk whitespace multiline, regex tekstual | basis 132 | **134 / 36 file** | Dua multiline: SystemIconService:168, ExcelParserService:127. Bukan dua lokasi baru di luar badan kosong. |
| Catch typed/filtered benar-benar kosong | 6 | **7** | Enam lokasi reviewer + ForjaRegulerInventory:203 dengan filter IO. |
| Catch badan kosong sebelum mengecualikan script | 140 / 37 file | **141 / 39 file** | 132 + 2 multiline + 7 typed/filtered. Angka reviewer kurang satu filter Forja; jumlah file lama 37 tidak cocok dengan distribusi source saat ini. |
| Catch C# kosong scope | angka 140 belum membuang script | **136 / 39 file** | 141 dikurangi 5 PowerShell; LocalUpdateService tetap dihitung satu file karena :390 C# asli. |
| Catch comment-only C# | 52 | **53 / 31 file** | Seluruh 53 dirinci di lampiran. Selisih comment-only 52 ke 53 tidak dapat diatribusikan dengan bukti yang ada: ledger/baseline 52 tidak tersedia untuk menetapkan lokasi terlewat atau baru. Angka 53 berlaku untuk snapshot ini. |
| Catch hanya `return null;` | 15 | **15** | Cocok, tanpa double count catch nested MantraNama:429/436. |
| Catch hanya `return false;` | 8 | **8** | Cocok. |
| Catch hanya `return "";` | 4 | **5** | Ada ForjaRegulerInventory:250 typed/filtered; lima lokasi semuanya ditampilkan. |
| Semua catch punya return sentinel langsung miliknya | tidak dihitung | **19 null / 18 false / 5 ""** | Meliputi catch yang juga mengisi status, MarkFailed, Debug, atau log produksi. Bukan semuanya log kosong. |
| Catch berisi Debug.WriteLine | tidak dihitung | **65** | 64 perlu kanal produksi; 1 Batch:2322 sudah punya produksi. Overlap return dihitung satu lokasi union. |

Delapan catch bertipe/filtered dan multiline tambahan terhadap regex satu-baris versi reviewer sebenarnya sekarang **sembilan**: Settings:2257; MantraNama:412; DocFloatingWindow:88/111; ForjaRegulerViewModel:88/113; **ForjaRegulerInventory:203**; SystemIconService:168; ExcelParserService:127. Rencana tidak memaksa kode cocok dengan total historis yang keliru.

Return sentinel murni lima string kosong: FileOperationManager:47/63; SakugaMachineIdentity:11; OutputExplorerViewModel:1396; **ForjaRegulerInventory:250**. Return di luar catch, misalnya fallback setelah catch kosong Batch:609 atau ResolveShortcutTarget:4339, sudah tercakup lewat catch kosong; tidak dihitung lagi sebagai catch return.

### Bukti khusus LocalUpdateService

- C# asli :390 = `SaveAppliedHotVersion`, catch sesudah `File.WriteAllText(AppliedHotVersionPath, ...)`; masuk scope ERROR.
- :581 berada dalam `sb.Append("... Add-Content ... catch { }\\n")`, fungsi PowerShell Write-Log.
- :654, :657, :690, :751 masing-masing `sb.Append("...")`, cleanup/restore executable PowerShell. Seluruh literal, concatenation, Q/filterBlock, Wait-Process :593, payload/rollback script dilarang berubah.
- Regex enam catch kosong file ini = satu C# + lima literal. Roslyn menemukan **satu empty**, **satu comment-only** (:319 ReadChangelog), dan dua return catches (:237 manifest sudah error-out; :377 hot-version null). Bukan enam catch C# dan bukan hanya satu catch total dalam file.

### Tabel per file

Kolom return berikut adalah **seluruh return sentinel di dalam catch**, termasuk sudah-log/status. Jenis saling overlap, jangan menjumlah semua kolom untuk mengklaim jumlah lokasi. Semua filename relatif dari `src/`.

| File dari `src/` | Kosong | Comment-only | return null | return false | return "" | Debug |
|---|---:|---:|---:|---:|---:|---:|
| `BMachine.App/App.axaml.cs` | 6 | 1 | 0 | 0 | 0 | 0 |
| `BMachine.App/Program.cs` | 6 | 0 | 1 | 0 | 0 | 0 |
| `BMachine.App/ViewModels/MainWindowViewModel.cs` | 6 | 1 | 0 | 0 | 0 | 0 |
| `BMachine.App/Views/MainWindow.axaml.cs` | 0 | 0 | 0 | 0 | 0 | 1 |
| `BMachine.Core/Database/DatabaseService.cs` | 1 | 1 | 2 | 0 | 0 | 0 |
| `BMachine.Core/Platform/LinuxPlatformService.cs` | 2 | 0 | 0 | 2 | 0 | 0 |
| `BMachine.Core/Platform/MacPlatformService.cs` | 1 | 0 | 0 | 1 | 0 | 0 |
| `BMachine.Core/Platform/WindowsPlatformService.cs` | 2 | 0 | 0 | 0 | 0 | 0 |
| `BMachine.Core/PluginSystem/PluginManager.cs` | 0 | 0 | 1 | 0 | 0 | 0 |
| `BMachine.Core/Security/PlatformCredentialStore.cs` | 1 | 0 | 0 | 0 | 0 | 0 |
| `BMachine.UI/Controls/AutoCompleteBoxHelper.cs` | 0 | 2 | 0 | 0 | 0 | 0 |
| `BMachine.UI/Controls/FormattedTextBlock.axaml.cs` | 0 | 0 | 0 | 0 | 0 | 2 |
| `BMachine.UI/Converters/GenericConverters.cs` | 1 | 2 | 0 | 0 | 0 | 0 |
| `BMachine.UI/Models/MantraData/MantraDataSettings.cs` | 2 | 0 | 0 | 0 | 0 | 0 |
| `BMachine.UI/Models/MasterNode.cs` | 0 | 0 | 0 | 0 | 0 | 2 |
| `BMachine.UI/Models/PendingAttachmentItem.cs` | 0 | 1 | 0 | 0 | 0 | 0 |
| `BMachine.UI/Services/BmachineContextService.cs` | 0 | 3 | 0 | 1 | 0 | 0 |
| `BMachine.UI/Services/ExplorerClipboard.cs` | 0 | 1 | 2 | 0 | 0 | 0 |
| `BMachine.UI/Services/FileOperationManager.cs` | 1 | 0 | 0 | 0 | 2 | 0 |
| `BMachine.UI/Services/ForjaRegulerInventory.cs` | 1 | 0 | 0 | 0 | 1 | 0 |
| `BMachine.UI/Services/GlobalMouseHookService.cs` | 1 | 1 | 0 | 0 | 0 | 0 |
| `BMachine.UI/Services/LocalUpdateService.cs` | 1 | 1 | 1 | 1 | 0 | 0 |
| `BMachine.UI/Services/MantraData/ExcelParserService.cs` | 1 | 0 | 0 | 0 | 0 | 0 |
| `BMachine.UI/Services/MantraData/PhotoshopBridgeService.cs` | 1 | 0 | 0 | 0 | 0 | 0 |
| `BMachine.UI/Services/NotificationService.cs` | 0 | 0 | 0 | 0 | 0 | 1 |
| `BMachine.UI/Services/SakugaEntitlementService.cs` | 0 | 0 | 0 | 1 | 0 | 0 |
| `BMachine.UI/Services/SakugaMachineIdentity.cs` | 2 | 0 | 0 | 0 | 1 | 0 |
| `BMachine.UI/Services/SystemIconService.cs` | 2 | 1 | 2 | 0 | 0 | 0 |
| `BMachine.UI/Services/ThumbnailCacheService.cs` | 1 | 3 | 1 | 0 | 0 | 0 |
| `BMachine.UI/Services/ToastNotificationService.cs` | 0 | 0 | 0 | 1 | 0 | 2 |
| `BMachine.UI/Services/TrelloRequestSecurity.cs` | 0 | 0 | 0 | 1 | 0 | 0 |
| `BMachine.UI/Services/WorkspacePresetService.cs` | 0 | 0 | 2 | 0 | 0 | 0 |
| `BMachine.UI/ViewModels/AvatarSelectionViewModel.cs` | 1 | 0 | 0 | 0 | 0 | 0 |
| `BMachine.UI/ViewModels/BaseTrelloListViewModel.cs` | 4 | 4 | 0 | 3 | 0 | 7 |
| `BMachine.UI/ViewModels/BatchFolderRoot.cs` | 1 | 0 | 0 | 0 | 0 | 4 |
| `BMachine.UI/ViewModels/BatchNodeItem.cs` | 0 | 1 | 0 | 0 | 0 | 2 |
| `BMachine.UI/ViewModels/BatchViewModel.Forja.cs` | 0 | 0 | 1 | 0 | 0 | 0 |
| `BMachine.UI/ViewModels/BatchViewModel.cs` | 22 | 2 | 1 | 2 | 0 | 11 |
| `BMachine.UI/ViewModels/DashboardViewModel.cs` | 3 | 1 | 0 | 0 | 0 | 2 |
| `BMachine.UI/ViewModels/EditablePathItem.cs` | 1 | 0 | 0 | 0 | 0 | 0 |
| `BMachine.UI/ViewModels/EditingCardListViewModel.cs` | 0 | 0 | 1 | 0 | 0 | 1 |
| `BMachine.UI/ViewModels/FloatingWidgetViewModel.cs` | 3 | 1 | 0 | 0 | 0 | 1 |
| `BMachine.UI/ViewModels/ForjaRegulerViewModel.cs` | 2 | 0 | 0 | 2 | 0 | 0 |
| `BMachine.UI/ViewModels/MantraDataViewModel.cs` | 0 | 2 | 0 | 0 | 0 | 0 |
| `BMachine.UI/ViewModels/MantraNamaViewModel.cs` | 4 | 0 | 1 | 0 | 0 | 0 |
| `BMachine.UI/ViewModels/OutputExplorerViewModel.cs` | 18 | 7 | 1 | 0 | 1 | 0 |
| `BMachine.UI/ViewModels/PointLeaderboardViewModel.cs` | 0 | 0 | 0 | 0 | 0 | 1 |
| `BMachine.UI/ViewModels/PsdBucinViewModel.cs` | 1 | 0 | 0 | 0 | 0 | 0 |
| `BMachine.UI/ViewModels/RadialMenuViewModel.cs` | 0 | 0 | 0 | 1 | 0 | 0 |
| `BMachine.UI/ViewModels/SettingsViewModel.cs` | 19 | 1 | 0 | 0 | 0 | 6 |
| `BMachine.UI/ViewModels/SpreadsheetViewModel.cs` | 0 | 3 | 0 | 0 | 0 | 7 |
| `BMachine.UI/ViewModels/UnifiedTrelloViewModel.cs` | 1 | 0 | 0 | 0 | 0 | 0 |
| `BMachine.UI/Views/CardDetailPanelHost.axaml.cs` | 0 | 1 | 0 | 0 | 0 | 0 |
| `BMachine.UI/Views/CommentWindow.axaml.cs` | 0 | 1 | 0 | 0 | 0 | 0 |
| `BMachine.UI/Views/DashboardView.axaml.cs` | 0 | 0 | 0 | 0 | 0 | 3 |
| `BMachine.UI/Views/Dialogs/MantraData/ReportBugDialog.axaml.cs` | 0 | 0 | 1 | 0 | 0 | 0 |
| `BMachine.UI/Views/DocFloatingWindow.axaml.cs` | 2 | 0 | 0 | 0 | 0 | 0 |
| `BMachine.UI/Views/DocPanelView.axaml.cs` | 0 | 1 | 0 | 0 | 0 | 0 |
| `BMachine.UI/Views/EditingCardListView.axaml.cs` | 0 | 1 | 0 | 0 | 0 | 0 |
| `BMachine.UI/Views/ExplorerWindow.axaml.cs` | 3 | 0 | 0 | 0 | 0 | 0 |
| `BMachine.UI/Views/ImageLightboxWindow.axaml.cs` | 0 | 1 | 1 | 0 | 0 | 4 |
| `BMachine.UI/Views/LateCardListView.axaml.cs` | 0 | 1 | 0 | 0 | 0 | 0 |
| `BMachine.UI/Views/LogPanelSidebar.axaml.cs` | 0 | 1 | 0 | 0 | 0 | 4 |
| `BMachine.UI/Views/MantraDataView.axaml.cs` | 2 | 0 | 0 | 0 | 0 | 2 |
| `BMachine.UI/Views/OutputExplorerView.axaml.cs` | 1 | 3 | 0 | 0 | 0 | 1 |
| `BMachine.UI/Views/RevisionCardListView.axaml.cs` | 0 | 1 | 0 | 0 | 0 | 0 |
| `BMachine.UI/Views/SettingsView.axaml.cs` | 1 | 0 | 0 | 0 | 0 | 0 |
| `BMachine.UI/Views/SpreadsheetView.axaml.cs` | 6 | 0 | 0 | 0 | 0 | 0 |
| `BMachine.UI/Views/SpreadsheetWindow.axaml.cs` | 0 | 0 | 0 | 0 | 0 | 1 |
| `BMachine.UI/Views/ToolboxWindow.axaml.cs` | 2 | 0 | 0 | 0 | 0 | 0 |
| `Plugins/BMachine.Plugin.Buleen/BuleenNative.cs` | 0 | 2 | 0 | 2 | 0 | 0 |
| **TOTAL C#** | **136** | **53** | **19** | **18** | **5** | **65** |


## 2. Kanal logging, constructor dan wiring — keputusan final rencana

### Fakta source yang mengoreksi premis lama

`ProcessLogService` punya `Logs`, `AddLog`, `Clear`, `Flush`; enqueue `ConcurrentQueue` lalu Dispatcher.UIThread.Post, flush maksimal tiap 100 ms, collection dibatasi 1000. **Bukan log durable ke disk**, dan `AddLog` sendiri tidak dijamin no-throw jika Dispatcher gagal. Tidak refactor timer/flush/global state di K-3.

- **MainWindowViewModel bukan tanpa logger.** Source :25 sudah `_logService: ProcessLogService`, constructor :74–83 sudah menerima instance opsional, dan App sudah meneruskannya. Ini tidak berasal dari perubahan sesi ini; bahkan diff terhadap HEAD menunjukkan field tersebut sudah baseline. Gunakan instance itu, **jangan membuat logger baru atau mengganti signature constructor MainWindow**.
- SettingsViewModel memang tidak punya logger proses. Constructor lengkap :1075–1081 mempunyai `IDatabase`, `Action`, language/notification/platform/theme opsional. Constructor preview tanpa parameter :1061 harus tetap ada dan tidak membuat timer/logger/DB baru.
- OutputExplorerViewModel memang tidak punya logger proses umum, tetapi **sudah ada local Log** di NewExplorerWindow :2768–2772 menuju `~/BMachine_ExplorerWindow.log` dan Console. Jangan menghapus/memindahkan log existing. Nested ExplorerItem/Sidebar di file yang sama juga bukan otomatis punya field milik OutputExplorerViewModel.
- SpreadsheetViewModel :44 hanya menerima IDatabase; SpreadsheetView :32 mempunyai constructor tanpa parameter untuk XAML. Tidak mengubah pattern XAML atau menambah service locator global.

### Adapter minimum, bukan singleton/logger/library baru

**Usulan eksplisit yang dimintakan persetujuan:** tambah utilitas stateless `BMachine.Core/Diagnostics/FailureDiagnostics.cs` dan adaptor kecil `BMachine.UI/Services/FailureLog.cs`. Nama/signature ini keputusan rencana, **belum ada di codebase**.

1. `FailureDiagnostics.TryWrite(string level, string component, string operation, Exception exception)` mengembalikan void dan tidak pernah melempar. Gunakan **berkas existing** `<GetAppDataDirectory()>/.logs/debug.log` dengan append record ringkas. Akses melalui PlatformServiceFactory yang sudah ada; jika path/append gagal, coba Console.Error sekali dalam catch terproteksi. Jika stderr juga gagal, berhenti diam. Tidak menggunakan Trace-only sebagai satu-satunya kanal: listener Trace saat ini hanya dipasang pada DEBUG di Program:79–82.
2. Tanpa state global, singleton, timer, queue baru, lock bisnis, retry, service container, disk rotation atau konfigurasi baru. Stateless static utility bukan global logger instance; satu responsibility: best-effort sink untuk layer Core/static/preview yang tidak boleh bergantung UI. Ini lebih kecil daripada meneruskan UI interface ke Core atau menambah ILogger kedua. I/O hanya pada path kegagalan, bukan sukses/poll/converter. Jangan ubah truncation startup debug.log yang sudah ada; diagnostik sebelum startup mungkin tetap tertimpa baseline, dokumentasikan batas itu.
3. `FailureLog.TryWrite(IProcessLogService? logService, string level, string component, string operation, Exception exception)` mengembalikan void. Format record ringkas sama; bila service tersedia, coba AddLog dalam guard, lalu satu append durable melalui FailureDiagnostics. Bila service null/menolak, durable tetap dicoba; jangan kirim error sink kembali ke logger proses. **Tidak mengakses Logs/Flush langsung**, tidak menambah Dispatcher.Post sendiri. Tidak memanggil IProcessLogService dari Core.
4. Default record: `[ERROR] SettingsViewModel.SaveShortcutConfig: InvalidOperationException` atau `[WARNING] DatabaseService.GetAsync: JsonException`. Pakai tag `[INFO]/[ERROR]/[WARNING]` yang sudah dipakai Batch/Dashboard/Radial; jangan memperkenalkan [WARN] baru walaupun Bootstrapper lama memakainya. Tidak menambah INFO sukses baru di patch ini. Existing Debug/Console/log/status tetap, kecuali penambahan diagnostik yang ditandai ledger.
5. Hanya component/operation konstan dan `exception.GetType().Name` untuk default. **Tidak mencatat exception.Message/ToString/StackTrace, JSON, credential, token, clipboard, lisensi, machine-id, user path, nama sekolah atau query URL** pada log baru. Exception.Message dapat mengandung URL/token dari HTTP. Ini menjaga privasi tanpa mengarang sanitizer; perlu log detail aman nanti harus diputuskan terpisah. Sink failure tidak dipanggil rekursif.
6. Guard no-throw adalah sengaja-diam baru yang beralasan. Jangan hitung guard adapter sebagai penurunan catch lama; scanner harus menghitungnya dalam bucket **guard sink baru yang disetujui**. Tidak mengubah kode existing logger supaya semua AddLog sukses secara global.

**Dampak perilaku:** hanya pesan baru di panel dan append berkas kegagalan. Tidak ada perubahan data bisnis, database instance, UI routing/notification/status, persistence result. Ada biaya best-effort IO pada failure path; sebab itu polling/converter/cache/cleanup tetap diam. Tes fake logger melempar, readonly path, background thread dan Dispatcher unavailable wajib membuktikan hasil baseline tetap. Jika adapter sink lambat, jangan menambah worker/async queue diam-diam; ukur pada fault test dan minta keputusan bila menghambat UI.

### Constructor/wiring yang harus disentuh saat implementasi

| Lokasi | Perubahan minimum yang disetujui dalam rencana | Source call-site |
|---|---|---|
| SettingsViewModel | Tambahkan **parameter terakhir** `IProcessLogService? logService = null` setelah `ThemeService? themeService = null`, simpan readonly field nullable sebelum InitializationTask dijalankan. Preview parameterless tetap, fallback durable jika null. | MainWindowViewModel.NavigateToSettings :491: pertahankan seluruh argumen termasuk `themeService: _themeService`, tambahkan `logService: _logService`. Tidak memulihkan eager-load yang sudah dihapus pekerjaan lain. |
| OutputExplorerViewModel | Tambahkan **parameter terakhir** `IProcessLogService? logService = null` setelah `IExplorerClipboard? clipboard = null`. Jangan mengubah clipboard fallback. | **Source existing seluruhnya positional:** DashboardViewModel:736; ExplorerWindowViewModel:75/129/203/211; OutputExplorerViewModel:2780. Usulan wiring tetap positional: pertahankan empat argumen existing, tambahkan `null` pada slot clipboard lalu logger (`logService` di Dashboard, `_logService` di pemilik lainnya). `null` tetap memakai clipboard fallback existing; tidak membuat ProcessLogService baru. |
| ExplorerWindowViewModel | Tambahkan parameter terakhir `IProcessLogService? logService = null` setelah `OutputExplorerViewModel? initialExplorer = null`; simpan field untuk semua tab baru. | **Source existing positional:** OutputExplorerViewModel:2783 memakai `(_database, _notificationService, _fileManager, _platformService, vm)`. Usulan tambahkan `_logService` sebagai argumen keenam; `vm` tetap instance initialExplorer yang sama. Empat call-site OutputExplorer dalam kelas ini tercantum di baris sebelumnya. |
| SpreadsheetViewModel | Tambahkan parameter terakhir `IProcessLogService? logService = null`, assign sebelum operasi load; internal `LogFailure(string level, string operation, Exception exception)` delegasi FailureLog. | Dashboard :728: `new SpreadsheetViewModel(database, logService)`; semua test `new SpreadsheetViewModel(db)` tetap compile. |
| SpreadsheetView | Constructor **tetap parameterless**. Catch yang perlu log memanggil DataContext SpreadsheetVM.LogFailure; bila belum ada DataContext pakai durable FailureDiagnostics. | Jangan subscribe event baru atau ubah XAML/template. Catch :107,254,258 sengaja diam; :314,374,798 WARNING. |
| MainWindowViewModel | Tidak menambah constructor/wiring logger; sudah punya instance yang benar. Gunakan FailureLog dengan field existing. | App normal/fallback sudah meneruskan ProcessLogService; tidak ubah instance DB/logger atau timing init. |

**Kelengkapan call-site §2:** pencarian constructor di seluruh `apps/bmachine/**/*.cs` menemukan enam instansiasi produksi OutputExplorerViewModel dan satu ExplorerWindowViewModel, semuanya tercantum di tabel. Test juga diperiksa: CompactDialogRegressionTests:61; ExplorerLogicTests:34/50; ForjaRegulerTests:199 (OutputExplorer) dan :201 (ExplorerWindow). Semua argumen test existing positional tetap valid dengan trailing optional logger; test tidak wajib diubah untuk wiring produksi. Definisi constructor bukan call-site.

Untuk file UI/VM/model lain yang belum punya logger, gunakan FailureDiagnostics langsung sebagai alternatif beralasan: kanal durable Release tanpa chain constructor ratusan call-site. Untuk Batch/Dashboard/FloatingWidget yang sudah punya service, gunakan FailureLog dengan field existing. Untuk BaseTrello/controls/static/nested ExplorerItem gunakan durable, **bukan** service locator/singleton baru. Log panel tidak wajib menerima semua Core/static events, tetapi berkas produksi harus. Ini menutup jalur log tanpa menambah arsitektur DI/S-2.

## 3. Pengelompokan, level dan batas perubahan

Lampiran A memetakan **setiap lokasi** ke ERROR / WARNING / DIAM / SUDAH-LOG / SUDAH-STATUS dan alasan. Berat-ringan diputuskan per lokasi, bukan berdasarkan nama file:

- ERROR: aksi user/persist/delete/copy/catalog utama gagal, upload/auto-move gagal, **MainWindow.InitializeDashboardAsync:206**, SaveAppliedHotVersion:390. Tidak menambah throw/notifikasi/ubah loading flag.
- WARNING: load preferensi/default, JSON/cache penting Trello, optional network/metadata, cabang scan inaccessible atau resolve shortcut gagal. Hasil parsial/fallback tetap. Satu record setiap catch yang benar-benar dieksekusi, bukan log tiap item sukses.
- DIAM-CANCEL: pembatalan debounce/thumb yang memang normal (Settings:2257; MantraNama:412; Forja:113; DocFloating:88), cancel CTS yang dapat sudah selesai (Output:292/2031; FileOperationManager:114). **Tidak menjadikan semua OperationCanceledException diam tanpa konteks**.
- DIAM-DISPOSE/SHUTDOWN: cleanup watcher/SharpHook/native saat close/rebuild, filtered ObjectDisposedException DocFloating:111. Tidak narrow catch atau ganti urutan dispose.
- DIAM-CLEANUP: temp JSX/VBS/context yang sudah selesai/digantikan atau masih dipakai. Pengecualian penting: copy/persist data user bukan cleanup, ERROR; File.Copy(source,dest,true) Settings:3066 bukan “already exists” normal karena overwrite=true.
- DIAM-CONVERTER/PREVIEW: enum/color binding fallback, spec transform belum lengkap saat mengetik, preview bitmap per item. Jangan log setiap keystroke/render. MantraDataSettings.Save tetap ERROR karena itu persist, bukan preview.
- DIAM-OPTIONAL/ICON/CACHE: probe machine-id/decoder icon/preset asm berlapis, thumbnail cache rebuild/bad-key, prioritas proses opsional; fallback berjalan dan log massal berbahaya. **Tidak semua platform opsional diam**: gagal aksi OpenWith WARNING, gagal recycle-bin ERROR karena aksi user gagal. Tidak fallback delete permanen.
- DIAM-POLL: Batch :1423 file Photoshop setengah tertulis; warning terminal existing cukup. Tidak menambah retry/await atau logging 40 iterasi.
- DIAM-LOGGER/VERSION: logger sendiri gagal/metadata versi optional di crash; berhenti tanpa recursion. Program dibahas terpisah.
- SUDAH-LOG/STATUS: log produksi / error-out / Notice / LastError sudah memberi failure, jangan menambah log duplikat hanya agar hitungan return turun. MarkFailed thumbnail tetap DIAM-CACHE, bukan sukses.

### Debug.WriteLine di Release

**Masuk K-3 sebagai observabilitas yang dimintakan persetujuan, bukan diabaikan sebagai “sudah log”.** Inventaris 65; Batch.PasteLogo:2322 sudah punya AddLog/produksi dan tetap. **64 lainnya ditambah kanal produksi** sambil mempertahankan Debug.WriteLine serta status/false/null. Dua di antaranya overlap return sentinel (Toast:71 dan EditingCard:593), dan Batch:1830 return false + Debug; union ledger tidak menghitung ganda.

Contoh level: save shortcut/column widths/drafts, delete/copy/export/PrepareDocSend ERROR; decode attachment/members/metadata/notifications/drag WARNING. MainWindow OnClosing:172 adalah WARNING sesuai ledger karena window geometry preference, bukan transaksi data user. LogPanelSidebar watcher/progress/result WARNING; tidak menambah global hook/watcher baru. Debug golongan minor ini tetap produksi satu per failure invocation, tanpa payload pribadi.

### Risiko yang tetap dilarang

- Database null/skip, Trello auto-move false, thumbnail null, recycle false, empty preview string tidak diganti berhasil/throw/new defaults.
- Catch nested tetap nested. MantraNama:429 catch luar mencoba decoder alternatif, **return null milik catch :436**, jangan tambah return atau mengubah fallback kedua.
- Foreach upload skip berikutnya, duplicate createdCopies/Undo/Refresh sebelum completion, navigator dashboard, existing `e.SetObserved()` dan main-loop `throw;` tetap.
- Catch placebo jangan “diperbaiki” dengan await yang mengubah timing/messenger. Penanganan terbatas di bawah harus eksplisit disetujui.

## 4. Target numerik patch (bukan menutup scope lewat angka)

Semua kandidat diaudit dan mendapat disposisi; “scope penuh” tidak berarti semua catch sengaja-diam dipaksa log.

- Dari **136 empty lama**, ledger memilih **90** untuk log dan **46** tetap diam.
- Dari **53 comment-only lama**, ledger memilih **32** untuk log dan **21** tetap diam.
- Gabungan **293 lokasi / 71 file**: **204** penambahan log (142 WARNING, 56 ERROR, 6 emergency WARNING-FALLBACK); **78** DIAM; **11** sudah-log/status (4 + 7). Kategori exact dihitung program, bukan estimasi mental.
- Return total 19/18/5 tetap; pure sentinel 15/8/5 tetap. **Tidak boleh mengurangi jumlah return untuk memenuhi angka**.
- Debug total 65 tetap (mempertahankan existing statements), tetapi 64 memperoleh kanal produksi; 1 sudah-log.
- Dua perubahan observasi di §5 menambah **satu** observer task baru + diagnostik catch worker existing; di luar 293 candidate awal tetapi masih K-3. Helper guards no-throw baru dicatat terpisah. Jadi expected **catch-count bruto akhir bukan 46/21 tanpa koreksi guard baru**.
- Memasukkan komentar alasan ke empty DIAM akan memindahkan bucket empty menjadi comment-only tanpa mengurangi swallowing; **jangan lakukan cosmetic reclassification**. Ledger ini sudah mendokumentasikan alasan. Jika Lead ingin komentar inline, harus hitung E-ke-C tersendiri dan minta baseline target baru.

## 5. Catch placebo async — batas observasi tanpa menyelundupkan C-1

### Settings.SaveShortcutConfig :4166 / catch :4169

Saat ini `_database?.SetAsync("ShortcutConfig", json)` tidak di-await lalu messenger langsung dikirim. Catch :4169 menangkap serialization/messenger/throw sinkron saja, **bukan task fault setelah return**.

Usulan tambahan terbatas: tetap panggil SetAsync di posisi yang sama, ambil task nullable, bila non-null jalankan observer lokal `private async Task ObserveShortcutSaveFailureAsync(Task saveTask)` yang hanya `await saveTask.ConfigureAwait(false)` dalam try, catch log ERROR safe. Pemanggil menggunakan discard `_ = ObserveShortcutSaveFailureAsync(saveTask)` lalu tetap mengirim messenger segera di posisi lama. Observer tidak mengubah CurrentShortcut, IsRecordingShortcut, status, DB writes, message, retry atau return. **Jangan** menjadikan SaveShortcutConfig async void/Task yang ditunggu UI; jangan await DB sebelum messenger.

Perubahan eksplisit yang harus disetujui: task fault ini menjadi observed dan menghasilkan log lebih awal daripada UnobservedTaskException. Itu perubahan jalur diagnostik yang disengaja, bukan perubahan hasil bisnis. Test fake IDatabase: pending TaskCompletionSource, immediate synchronous throw, delayed fault/success, database null preview; messenger tetap terkirim sebelum pending task selesai dan tidak dikirim dua kali. Fake logger throw tidak memfault observer.

### Output.DuplicateItem :3037 / catch :3041

`CopyFileBackground` **mengembalikan void**, bukan Task. Ia enqueue dan `ProcessQueue` async void sudah `await RunTaskAsync` :169 lalu catch :187–192 mengisi `Status="Failed"`, `IsFailed=true`, `ErrorMessage=ex.Message`. Catch :3041 hanya menangkap BuildCopyPath/enqueue failure sinkron, bukan gagal copy worker.

Usulan minimum: :3041 ERROR untuk enqueue/path failure. Tambahkan **satu diagnostik ERROR pada catch worker existing FileOperationManager.ProcessQueue:187** setelah assignment status yang sudah ada, melalui durable FailureDiagnostics. Tidak menambah event subscription/PropertyChanged listener. Tidak mengubah signature void, QueueTask, concurrency `_isProcessing`, RunTaskAsync, progress, cancellation, createdCopies/undo/Refresh/Task.CompletedTask; tidak menunggu copy selesai. Cancellation catch :182 tetap tidak error.

Ini lebih aman daripada “await CopyFileBackground” yang tidak mungkin tanpa API change. Tidak membetulkan C-1/race queue; hanya catch yang sudah benar tempatnya diberi log. Test source hilang/akses tujuan ditolak menunjukkan monitor Failed seperti baseline + ERROR, undo/refresh tetap dilakukan saat enqueue. Test enqueue synchronous failure terpisah dari worker fault.

### Tiga dispatch InvokeAsync tambahan — keputusan tetap tanpa observer lokal

Ketiganya sudah berada dalam ledger 293 kandidat; ini klarifikasi cakupan observasi, bukan tiga catch baru. **Keputusan rencana: tetap diam terhadap fault pekerjaan async yang tidak ditunggu, tanpa menambah observer lokal di ketiga lokasi ini.** Log catch existing tetap sesuai ledger: WARNING / ERROR / WARNING. Tidak mengganti InvokeAsync menjadi await/Post, tidak menambah continuation, try/catch dalam delegate, handler, retry, atau perubahan timing/status/fallback. Batas diagnostik ini disengaja; bukan klaim fault pekerjaan sudah tertangkap.

| Dispatch / catch | Apa yang benar-benar ditangkap catch existing | Keputusan dan batas log |
|---|---|---|
| BatchFolderRoot.cs:90 `InvokeAsync(RefreshOutput)` / :95 | Catch :95 membungkus setup FileSystemWatcher dan subscription. Callback `OnChange` berjalan kemudian, **di luar try tersebut**. Bahkan kegagalan dispatch sinkron dari callback tidak ditangkap :95; fault RefreshOutput juga tidak. | Tetap WARNING hanya untuk kegagalan setup/subscription sinkron; **tanpa observer lokal**, kegagalan callback/pekerjaan tetap tidak diobservasi oleh catch ini. |
| PsdBucinViewModel.cs:503 `InvokeAsync(() => Logs.Add(...))` / :506 | Catch menangkap ComputeTargetName/path/File.Copy dan kegagalan pemanggilan dispatch sinkron di dalam try; **bukan fault Logs.Add saat delegate dijalankan kemudian**. | Tetap ERROR untuk copy/path/dispatch sinkron; **tanpa observer lokal**. Loop/cancel/status dan urutan copy-log tidak berubah. |
| BatchViewModel.cs:4124 `InvokeAsync(...)` / :4132 | Catch menangkap deserialize dan kegagalan dispatch sinkron; **bukan fault FolderTemplates.Clear/Add saat delegate dijalankan kemudian**. | Tetap WARNING untuk parse/dispatch sinkron; **tanpa observer lokal**. Return setelah dispatch serta jalur defaults tetap; fault delegate tidak memicu fallback baru. |

Jadi, log pada catch yang membungkus pemanggilan InvokeAsync hanya dapat menangkap kegagalan dispatch sinkron, bukan kegagalan pekerjaannya. BatchFolderRoot:95 lebih terbatas lagi karena tidak membungkus pemanggilan callback. Tidak menyamakan “catch sudah diberi log” dengan “task sudah observed”. Observer shortcut tetap satu-satunya observer task baru yang diusulkan (§5 di atas).

**Verifikasi setelah persetujuan:** fault setup/parse/copy/dispatch sinkron dicatat terpisah dari fault delegate tertunda. Harness disposable harus menunjukkan fault delegate tidak dilog oleh catch luar dan tidak menambah await/observer/fallback. Jangan menginjeksikan fault dispatcher ke instance harian. Matriks ini membuktikan batas observasi baseline, bukan menjanjikan penanganan fault async baru.

## 6. Program.cs — paling akhir, kanal darurat mandiri

Enam empty :38/:42/:57/:60/:84/:98 adalah kegagalan kanal crash/startup, bukan enam kegagalan aplikasi biasa. ThisVersion:116 tetap null diam (versi opsional).

- **Dilarang IProcessLogService**, FailureLog UI, Dispatcher/ObservableCollection, Task.Run, network reporter baru, atau handler registration baru di sini.
- Usulkan private local emergency writer dalam Program: satu record `[WARNING] Program.<handler>.CrashChannel: <type>` via Console.Error, kemudian satu append best-effort `.logs/debug.log` jika path tersedia. Seluruh kanal masing-masing guard no-throw, tanpa logging kegagalan logger lagi, tanpa memanggil ThisVersion/_bug/handler dari fallback.
- Untuk menghindari chain/recursive error, helper emergency tidak memanggil global crash handlers/ReportCrash dan tidak menulis ke crash_report.txt yang baru gagal. Jika dua sink unavailable, diam adalah terminal guard yang wajib.
- :38/:57/:98 menangkap gagal append crash_report; jangan mengganti payload/berkas laporan utama. :42/:60 menangkap gagal handler/ReportCrash; jangan mengulang ReportCrash. :84 gagal setup debug/Trace; fallback stderr, jangan membuat listener baru di Release.
- Existing main-loop catch :89 tetap ReportCrash lalu **throw;**; unobserved handler tetap **e.SetObserved()** di posisi existing. Urutan startup/listener/BuildAvaloniaApp tetap.
- Test crash di subprocess/VM disposable, bukan crash instance harian; readonly AppData+stderr unavailable, failure sink bersamaan, main-loop exit code failure, handler tidak recursive. Jangan mengirim bug test ke bot produksi; gunakan stub reporter/test process dengan endpoint disposable sesuai kemampuan harness yang disetujui, tanpa mengubah endpoint app harian.

## 7. Urutan implementasi dan estimasi ukuran

Ini urutan **file/kelompok**, bukan izin menulis kode sekarang. Setiap tahap diff kecil + review; setelah tiap tahap baseline log/invariant dicek. Estimasi LOC bukan hasil pengukuran patch yang belum ada.

### Tahap 1 — utilitas diagnostik, paling terisolasi

**Create:** Core/Diagnostics/FailureDiagnostics.cs, UI/Services/FailureLog.cs; tests FailureLoggingContractTests.cs dalam RegressionTests sesuai reference existing. Dua file kecil, perkiraan 80–140 LOC total + 100–180 LOC test; tanpa perubahan perilaku sukses. Interfaces ditetapkan §2.

- [ ] Tes fake sink/logger melempar, null logger, type-only sanitization, background call dan collection melalui service existing. Sebelum utilitas ada, test gagal compile; setelah patch, pass.
- [ ] Tambah utilitas stateless minimum dan guards yang dilisting sebagai intentional sinks.
- [ ] Build/test harness, cek tidak ada package/instance logger baru; test disk writable/readonly dengan root disposable hanya dalam unit harness.

### Tahap 2 — lokasi leaf kecil / review DIAM

49 file kandidat, **109 lokasi**, **60 tambahan log**; setiap file 1–8 lokasi sebelum lanjut. Mulai converter/AutoComplete/thumbnail/SakugaMachineIdentity/DocFloating/native yang **tidak perlu kode berubah** (validasi ledger DIAM). Lalu MantraDataSettings, EditablePath/Avatar/PendingAttachment, ForjaInventory/WorkspacePreset, Clipboard/notifications dan code-behind drop/window kecil. Berkas lengkap anggota tahap tercantum Lampiran A, kecuali grup tahap 3–7 berikut. Estimasi tambahan 120–240 LOC catch logger; jangan otomatis menyentuh 49 file karena DIAM/sudah-status tidak diubah.

- [ ] Tes fault per area dan pastikan fallback existing sama.
- [ ] Tambah log yang dipilih; helper durable untuk leaf tanpa logger, existing lightbox log tetap.
- [ ] FileOperationManager catch worker :187 tambahan observabilitas §5 ikut akhir tahap ini; cancellation/size-display DIAM. Estimasi tambahan 1–4 LOC; tidak mengubah queue.
- [ ] Code-behind MainWindow.OnClosing:172 dikerjakan setelah window leaf lain meskipun single location: close preference lebih sensitif daripada drop parser.

### Tahap 3 — logger existing Batch/Dashboard/Trello

8 file: BatchViewModel.cs, BatchViewModel.Forja.cs, BatchFolderRoot.cs, BatchNodeItem.cs, BaseTrelloListViewModel.cs, DashboardViewModel.cs, EditingCardListViewModel.cs, FloatingWidgetViewModel.cs. **76 lokasi**, **61 tambahan log**; 33 empty + 9 comment baseline dalam grup. Urutan leaf root/node, FloatingWidget, EditingCard/BaseTrello, Dashboard, terakhir Batch 22 empty/polling/temp. Estimasi 125–245 LOC, dibagi patch per file/5–10 catch, bukan satu refactor massal.

- [ ] Tambah fault tests persist/batch/doc/thumbnail/Trello, jalankan tes baseline dulu.
- [ ] Pakai service existing bila ada, durable pada helper/static catch; jangan ubah method static untuk memaksa injection.
- [ ] Pastikan warning terminal polling/temp, partial enumeration, status offline/cache dan upload skip tidak berubah.

### Tahap 4 — hotspot yang memerlukan wiring

4 file utama SettingsViewModel, OutputExplorerViewModel, SpreadsheetViewModel, SpreadsheetView.axaml.cs: **69 lokasi**, **50 tambahan log**, 43 empty + 11 comment baseline. Plus pass-through ExplorerWindowViewModel dan dua wiring call Dashboard/MainWindow yang **tidak mengubah urutan init**. Estimasi 130–240 LOC log+wiring, observer shortcut 12–25 LOC, test 120–220 LOC.

Urutan Spreadsheet VM/view (3 WARNING edits,3 DIAM), OutputExplorer + semua tab/new window, Settings terakhir. Capture snapshot constructor tests terlebih dahulu; parameter baru hanya trailing optional. Wiring OutputExplorer/ExplorerWindow tetap positional sesuai §2; named arg Settings tetap dipertahankan.

- [ ] Tes constructor source compatibility preview/test fake, shared logger instance, Spreadsheet DataContext null tanpa service locator.
- [ ] Tes Settings InitializeTask dan messenger saat task DB pending/fault §5; baru tambahkan observer terbatas.
- [ ] Tes Output duplicate queued/failed worker, semua tab/new window meneruskan logger; jangan menunggu completion di DuplicateItem.
- [ ] Tes ERROR di populate/list/catalog, WARNING per branch scan; preview/icon nested tetap DIAM.

### Tahap 5 — Core/DB/platform dan LocalUpdateService C#

7 file: DatabaseService, LinuxPlatformService, MacPlatformService, WindowsPlatformService, PlatformCredentialStore, PluginManager, LocalUpdateService. **18 lokasi**, **14 tambahan log**, 8 empty + 2 comment baseline. Estimasi 30–60 LOC. PlatformCredentialStore/PluginManager DIAM/sudah-log tidak perlu edit. Urutan platform action/recycle, LocalUpdate C# return/comment, Database terakhir (WAL/null/Query predicates tetap).

- [ ] Tes deserialize corrupt/null/skip/predicate throwing, WAL locked best-effort, recycle false.
- [ ] Byte-compare **seluruh literal generated PowerShell** LocalUpdate baseline sesudah patch; tidak hanya grep lima catch.
- [ ] Native Linux/macOS behavior di VM/CI platform tersedia; bila tidak tersedia tandai unverified, jangan mengklaim manual cross-platform lulus.

### Tahap 6 — shell/startup App dan MainWindowViewModel

2 file, **14 lokasi**, **13 tambahan log**, 12 empty + 2 comment baseline. Estimasi 30–60 LOC; logger wiring Settings sudah pass-through pada tahap 4, bukan constructor MainWindow baru. Urutan MainWindow appearance/preference/update action, lalu **dashboard :206 ERROR**, App UI callbacks/preload terakhir; App.Log:213 tetap terminal DIAM.

- [ ] Simulasikan Dashboard InitializationTask fault dan baseline Navigate/IsLoading false tetap, ERROR tercatat.
- [ ] Tes startup theme/density/Trello credential preload failure; tidak menambah DatabaseService instance atau blocking/await.
- [ ] Dev-run VM baru dan screenshot untuk startup/dashboard/settings/update; jangan mematikan instance harian user.

### Tahap 7 — Program paling berisiko

1 file, **7 lokasi** (6 empty+1 return), **6 fallback logs**. Estimasi 35–65 LOC termasuk no-throw emergency helper; guards baru wajib dilisting. Hanya setelah tahap lain lolos. Persis invariants §6; crash subprocess tests terisolasi. Jangan mengambil shortcut dengan IProcessLogService.

Tahap 2–7 total dari ledger = 293 kandidat, 204 log terpilih. Ditambah dua observasi eksplisit §5 dan guard utility, bukan perubahan C-1. Durasi wall-clock belum diestimasi: bergantung VM/tests platform dan koordinasi dirty hotspots; tidak mengarang angka waktu.

## 8. Pembuktian perilaku tidak berubah

### Baseline sebelum implementasi

- [ ] Setelah izin abeng, ambil SHA/hashes seluruh source, git status/diff baseline dan ledger Roslyn baru; tandai pergeseran source dari rencana. Jangan menganggap semua dirty file milik K-3.
- [ ] Jalankan build & kedua project test **sebelum patch**. Existing failures dicatat terpisah; jangan diperbaiki dalam K-3.
- [ ] Buat fault tests di harness existing/fake IDatabase/platform/logger sebelum perubahan terkait. Tidak mengganti DB harian untuk unit test atau menyuntik failure ke data harian user.

### Perintah verifikasi yang benar-benar akan dijalankan setelah implementasi

Dari `apps/bmachine` (slash portable bash; jangan mengandalkan shell path '#' sebagai workdir native):

```bash
dotnet build --no-restore src/BMachine.App/BMachine.App.csproj
dotnet build --no-restore -c Release src/BMachine.App/BMachine.App.csproj
dotnet test --no-restore tests/BMachine.UI.RegressionTests/BMachine.UI.RegressionTests.csproj
dotnet test --no-restore tests/BMachine.UI.AvatarPixelTests/BMachine.UI.AvatarPixelTests.csproj
dotnet run --no-restore --project src/BMachine.App/BMachine.App.csproj
```

AGENTS menuliskan dev-run Windows `dotnet run --no-restore --project src\BMachine.App\BMachine.App.csproj`; di bash gunakan slash seperti di atas. Restore hanya bila assets memang belum tersedia dan tercatat; bukan mengganti hasil failed build dengan output buatan. Test run harus mencatat actual total/pass/fail/skipped. **Rencana ini belum menjalankan perintah-perintah aplikasi tersebut**, sehingga tidak ada klaim build atau test aplikasi lulus.

### Manual/fault matrix

| Area | Sukses & failure yang diuji | Invariant |
|---|---|---|
| Logger | Release panel + berkas, fake logger throw, readonly disk, no Dispatcher, background writer | no-throw; type-only record; tidak recursive; data/state sama |
| Settings | load/save warna/grup/metadata/urut script/shortcut, JSON rusak, credential vault unavailable, debounce cancel | nilai/default/messenger/preview sama; save ERROR, load WARNING, cancel tidak noise |
| Batch/TONE/DOC | import folder/cancel, corrupt tabs, Photoshop temp locked/partial-write, copy fallback PSD gagal, floating bounds gagal | polling count/delay, temp cleanup, status, skip/fallback tetap |
| Trello | cache offline, members/comments/attachment gagal, auto-move false, credential failure | offline/cache/error-out/skip sama; tanpa token/URL query dalam log baru |
| Explorer | enumerate inaccessible branch, watcher failure/dispose, open/default-app gagal, clipboard denied, new window/tab/pinned restore, duplicate worker gagal | partial result/selection/undo/refresh/queue failure status sama |
| Spreadsheet | normal load/width save/draft, metadata denied, corrupted widths, cell edit/dropdown/close | cell/width fallback dan unsaved-close confirmation sama; DataContext null aman |
| MantraData/MantraNama | settings corrupt/save denied, formula incomplete, thumbnail viewport cancellation | rekomendasi/fallback/preview lama tetap, tidak spam |
| UI leaf/platform | drop item inaccessible, clipboard, windows state, optional icons/native unload, recycle failure | skip/false/default sama, no permanent delete; OS unavailable dinyatakan |
| Update | manifest baik/rusak/unreachable, changelog optional, hot-version read/write denied, generated updater script comparison | status/error-out/fallback sama; seluruh script byte-identical |
| Startup/crash | startup normal, dashboard init fault, App theme/density failure; Program subprocess crash sink unavailable | dashboard ERROR tanpa fatal baru; throw; dan SetObserved tetap; crash logs tidak recursive |

Dev-run wajib instansi baru **di VM** dengan database harian VM; `BMACHINE_APPDATA_ROOT` tidak diset. Screenshot melalui capture-only/background. Tutup hanya PID dev yang dicatat, bukan semua BMachine processes. Fault destructive/crash diuji di subprocess/fake/temp disposable, bukan DB harian. Tidak publish/push dalam task rencana; implementasi/release hanya lewat task dan persetujuan berikutnya.

### Audit diff deterministik

- [ ] Pakai Roslyn sebelum/sesudah, bukan regex string: E lama turun **90** menjadi **46**, C lama turun **32** menjadi **21**, jika ledger ini disetujui tanpa perubahan. Pastikan target per file/location, tidak satu catch hilang dari refactor. Guard baru dan observer baru dicatat terpisah dengan alasan; total bruto harus sesuai baseline + additions.
- [ ] Normalisasi AST **hanya membuang statement log baru**: body catch lama harus sama, kecuali observer shortcut eksplisit. Semua return sentinel expressions/urutan, status assignment, rethrow/throw existing, exception filters, awaited calls, cancellation branch, messenger event/queue/Refresh tetap. Assignment task shortcut dan observer await adalah satu pengecualian approved yang dilisting; tidak ada lainnya.
- [ ] Return murni 15 null/8 false/5 string kosong dan seluruh return 19/18/5 tetap. Debug 65 tetap; 64 punya sink produksi. Jangan mengganti Debug menjadi log hanya untuk mengurangi count.
- [ ] Verifikasi literal LocalUpdate script byte-identical; git diff tidak memuat generated PowerShell, package, AXAML, DB instance, EventBus, Rust, BDater atau unrelated changes.
- [ ] Baru klaim tidak ada regresi setelah actual build/tests/manual/fault/Release log evidence. Test existing saja tidak membuktikan logging; perlu fault tests dan exact ledger diff.

## Handoff dan gate

@reviewer diminta memeriksa ulang **revisi kecil saja**: batas tiga InvokeAsync dan keputusan tanpa observer lokal; tabel positional dan kelengkapan call-site §2; ketidakmampuan mengatribusikan selisih 52 ke 53; gate kelas baru berikut. Bagian scope penuh lainnya tidak direvisi.

Angka snapshot tetap **136 empty + 53 comment-only + 15/8/5 pure return**. **Selisih comment-only 52 ke 53 tidak dapat diatribusikan dengan bukti yang ada; angka 53 berlaku untuk snapshot ini.** Jangan menyimpulkan satu lokasi baru/terlewat tanpa ledger pembanding.

### Gate persetujuan eksplisit abeng — belum disetujui

- [ ] Abeng menyetujui penambahan kelas baru **`BMachine.Core/Diagnostics/FailureDiagnostics.cs`**, termasuk kontrak stateless/no-throw, sink durable existing dan guard terminal §2.
- [ ] Abeng menyetujui penambahan kelas baru **`BMachine.UI/Services/FailureLog.cs`**, termasuk adaptor nullable IProcessLogService dan fallback durable §2.
- [ ] Abeng menyetujui 64 Debug upgrades, observer shortcut, diagnostik worker existing dan keputusan **tanpa observer lokal** pada tiga dispatch tambahan §5.
- [ ] Setelah review ulang revisi kecil, abeng memberi izin eksplisit implementasi K-3 scope penuh melalui task berikutnya.

Dua kelas baru adalah **butir persetujuan terpisah**, bukan asumsi arsitektur yang sudah diizinkan. Verdict reviewer bukan persetujuan abeng. **Berhenti menunggu persetujuan abeng; tidak ada implementasi, commit/push, build/test/dev-run aplikasi dalam revisi rencana ini.**

## Lampiran B — Tabel return sentinel murni per file

Tabel utama menghitung semua catch dengan return sentinel; tabel ini memisahkan pola murni yang dipakai reviewer (body hanya satu return). Catch return yang memiliki status/log tetap tercatat di Lampiran A.

| File dari `src/` | return null | return false | return "" | Baris |
|---|---:|---:|---:|---|
| `BMachine.App/Program.cs` | 1 | 0 | 0 | 116 |
| `BMachine.Core/Database/DatabaseService.cs` | 2 | 0 | 0 | 107, 206 |
| `BMachine.Core/Platform/LinuxPlatformService.cs` | 0 | 2 | 0 | 142, 164 |
| `BMachine.Core/Platform/MacPlatformService.cs` | 0 | 1 | 0 | 230 |
| `BMachine.UI/Services/BmachineContextService.cs` | 0 | 1 | 0 | 68 |
| `BMachine.UI/Services/ExplorerClipboard.cs` | 2 | 0 | 0 | 67, 101 |
| `BMachine.UI/Services/FileOperationManager.cs` | 0 | 0 | 2 | 47, 63 |
| `BMachine.UI/Services/ForjaRegulerInventory.cs` | 0 | 0 | 1 | 250 |
| `BMachine.UI/Services/LocalUpdateService.cs` | 1 | 0 | 0 | 377 |
| `BMachine.UI/Services/SakugaMachineIdentity.cs` | 0 | 0 | 1 | 11 |
| `BMachine.UI/Services/SystemIconService.cs` | 2 | 0 | 0 | 182, 216 |
| `BMachine.UI/Services/TrelloRequestSecurity.cs` | 0 | 1 | 0 | 145 |
| `BMachine.UI/Services/WorkspacePresetService.cs` | 2 | 0 | 0 | 40, 41 |
| `BMachine.UI/ViewModels/BaseTrelloListViewModel.cs` | 0 | 2 | 0 | 2079, 2604 |
| `BMachine.UI/ViewModels/BatchViewModel.Forja.cs` | 1 | 0 | 0 | 26 |
| `BMachine.UI/ViewModels/BatchViewModel.cs` | 1 | 1 | 0 | 763, 3315 |
| `BMachine.UI/ViewModels/MantraNamaViewModel.cs` | 1 | 0 | 0 | 436 |
| `BMachine.UI/ViewModels/OutputExplorerViewModel.cs` | 1 | 0 | 1 | 978, 1396 |
| `BMachine.UI/Views/Dialogs/MantraData/ReportBugDialog.axaml.cs` | 1 | 0 | 0 | 82 |
| **TOTAL** | **15** | **8** | **5** | **28 catch murni** |

## Lampiran A — Disposisi lengkap per lokasi

E = kosong; C = comment-only; R = catch dengan return sentinel; D = berisi Debug.WriteLine. Kategori bisa tumpang tindih. Nomor baris baseline working tree; lihat nama method bila source bergeser. Setiap DIAM sengaja dipertahankan dan diberi alasan pada review ledger, bukan dihapus untuk mengejar angka.

### `BMachine.App/App.axaml.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 93 | `OnFrameworkInitializationCompleted` | E | WARNING | UI context-menu/dropdown gagal; event.Handled dan fallback tetap. |
| 119 | `OnFrameworkInitializationCompleted` | E | WARNING | UI context-menu/dropdown gagal; event.Handled dan fallback tetap. |
| 131 | `OnFrameworkInitializationCompleted` | E | WARNING | UI context-menu/dropdown gagal; event.Handled dan fallback tetap. |
| 191 | `ApplySavedThemeBeforeSplash` | E | WARNING | Load preferensi startup gagal; tema/density default tetap. |
| 204 | `ApplySavedDensityBeforeSplash` | E | WARNING | Load preferensi startup gagal; tema/density default tetap. |
| 213 | `Log` | E | DIAM-LOGGER | Sink startup sendiri gagal; jangan log melalui sink yang sama. |
| 239 | `InitializeAppAsync` | C | WARNING | Preload cache credential gagal; jangan log key/token atau message credential. |

### `BMachine.App/Program.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 38 | `Main` | E | WARNING-FALLBACK | Kegagalan kanal crash/startup: emergency stderr/diagnostic aman, bukan ProcessLogService. |
| 42 | `Main` | E | WARNING-FALLBACK | Kegagalan kanal crash/startup: emergency stderr/diagnostic aman, bukan ProcessLogService. |
| 57 | `Main` | E | WARNING-FALLBACK | Kegagalan kanal crash/startup: emergency stderr/diagnostic aman, bukan ProcessLogService. |
| 60 | `Main` | E | WARNING-FALLBACK | Kegagalan kanal crash/startup: emergency stderr/diagnostic aman, bukan ProcessLogService. |
| 84 | `Main` | E | WARNING-FALLBACK | Kegagalan kanal crash/startup: emergency stderr/diagnostic aman, bukan ProcessLogService. |
| 98 | `Main` | E | WARNING-FALLBACK | Kegagalan kanal crash/startup: emergency stderr/diagnostic aman, bukan ProcessLogService. |
| 116 | `ThisVersion` | R:null | DIAM-VERSION | Metadata versi opsional di jalur crash; null tetap, hindari rekursi ThisVersion(). |

### `BMachine.App/ViewModels/MainWindowViewModel.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 156 | `UpdateBackground` | E | WARNING | Appearance/update/posisi opsional; state dan posisi default tetap. |
| 178 | `OpenUpdatePage` | E | ERROR | Aksi user buka update/refresh skrip gagal; tidak tambah dialog/status. |
| 206 | `InitializeDashboardAsync` | E | ERROR | InitializationTask dashboard gagal; NavigateToDashboard/IsLoadingDashboard tetap seperti semula. |
| 248 | `CheckForUpdatesBackground` | E | WARNING | Appearance/update/posisi opsional; state dan posisi default tetap. |
| 324 | `ClampToVisibleArea` | C | WARNING | Appearance/update/posisi opsional; state dan posisi default tetap. |
| 396 | `RefreshAfterHotUpdate` | E | ERROR | Aksi user buka update/refresh skrip gagal; tidak tambah dialog/status. |
| 572 | `LoadShortcutConfig` | E | WARNING | Load shortcut gagal; konfigurasi sebelumnya/default tetap. |

### `BMachine.App/Views/MainWindow.axaml.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 172 | `OnClosing` | D | WARNING | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |

### `BMachine.Core/Database/DatabaseService.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 50 | `InitializeDatabase` | E | WARNING | PRAGMA WAL best-effort; satu log tiap kegagalan percobaan yang sudah ada, tidak tambah retry. |
| 107 | `GetAsync` | R:null | WARNING | Deserialize/query/legacy-secret gagal; null/skip baris tetap; tanpa JSON, predicate data atau credential. |
| 206 | `GetTrelloSecretAsync` | R:null | WARNING | Deserialize/query/legacy-secret gagal; null/skip baris tetap; tanpa JSON, predicate data atau credential. |
| 285 | `QueryAsync` | C | WARNING | Deserialize/query/legacy-secret gagal; null/skip baris tetap; tanpa JSON, predicate data atau credential. |

### `BMachine.Core/Platform/LinuxPlatformService.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 29 | `OpenDateTimeSettings` | E | WARNING | Aksi shell opsional tidak tersedia; fallback tetap, tidak memicu error UI baru. |
| 125 | `OpenWithDialog` | E | WARNING | Aksi shell opsional tidak tersedia; fallback tetap, tidak memicu error UI baru. |
| 142 | `MoveToRecycleBin` | R:false | ERROR | Recycle-bin gagal; false tetap; jangan delete permanen sebagai pengganti. |
| 164 | `MoveToRecycleBin` | R:false | ERROR | Recycle-bin gagal; false tetap; jangan delete permanen sebagai pengganti. |

### `BMachine.Core/Platform/MacPlatformService.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 207 | `OpenWithDialog` | E | WARNING | Picker OS bisa tidak tersedia atau dibatalkan; tidak ubah hasil/fallback. |
| 230 | `MoveToRecycleBin` | R:false | ERROR | Recycle-bin gagal; false tetap. |

### `BMachine.Core/Platform/WindowsPlatformService.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 124 | `RunPythonScriptAsync` | E | DIAM-OPTIONAL | Pengaturan prioritas proses opsional; proses tetap berjalan pada prioritas OS. |
| 173 | `OpenWithDialog` | E | WARNING | Picker OpenWith gagal; tidak ubah aksi user/fallback. |

### `BMachine.Core/PluginSystem/PluginManager.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 238 | `LoadManifestAsync` | R:null | SUDAH-LOG | _logger.Error sudah menangkap exception; null tetap, tidak gandakan log. |

### `BMachine.Core/Security/PlatformCredentialStore.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 301 | `RunAsync` | E | DIAM-CLEANUP | Kill proses setelah timeout best-effort; exception timeout utama tetap dilempar oleh kode yang sudah ada. |

### `BMachine.UI/Controls/AutoCompleteBoxHelper.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 86 | `OpenDropDownSafe` | C | DIAM-DETACH | Exception spesifik detach popup Avalonia saat close; jangan tambah noise atau ubah filter. |
| 90 | `OpenDropDownSafe` | C | DIAM-DETACH | Exception spesifik detach popup Avalonia saat close; jangan tambah noise atau ubah filter. |

### `BMachine.UI/Controls/FormattedTextBlock.axaml.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 524 | `DownloadAndSetImageAsync` | D | WARNING | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |
| 530 | `DownloadAndSetImageAsync` | D | WARNING | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |

### `BMachine.UI/Converters/GenericConverters.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 105 | `Convert` | C | DIAM-CONVERTER | Input binding/enum tidak valid adalah fallback converter normal; Gray/default/UnsetValue tetap. |
| 126 | `Convert` | C | DIAM-CONVERTER | Input binding/enum tidak valid adalah fallback converter normal; Gray/default/UnsetValue tetap. |
| 199 | `ConvertBack` | E | DIAM-CONVERTER | Input binding/enum tidak valid adalah fallback converter normal; Gray/default/UnsetValue tetap. |

### `BMachine.UI/Models/MantraData/MantraDataSettings.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 64 | `Load` | E | WARNING | Load JSON pengaturan gagal; objek default tetap. |
| 81 | `Save` | E | ERROR | Persist pengaturan gagal; tidak tambah retry atau ubah state. |

### `BMachine.UI/Models/MasterNode.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 139 | `OnIsExpandedChanged` | D | WARNING | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |
| 190 | `EnumerateLeaves` | D | WARNING | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |

### `BMachine.UI/Models/PendingAttachmentItem.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 42 | `LoadThumbnailAsync` | C | WARNING | Preview attachment tidak terbaca; thumbnail null tetap, jangan log tiap render ulang. |

### `BMachine.UI/Services/BmachineContextService.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 43 | `WriteContextAsync` | C | DIAM-CLEANUP | Alias/cleanup context best-effort; file masih dipakai/metadata tidak terbaca tidak menggagalkan context utama. |
| 68 | `TryCleanupStaleFiles` | R:false | DIAM-CLEANUP | Alias/cleanup context best-effort; file masih dipakai/metadata tidak terbaca tidak menggagalkan context utama. |
| 80 | `TryCleanupStaleFiles` | C | DIAM-CLEANUP | Alias/cleanup context best-effort; file masih dipakai/metadata tidak terbaca tidak menggagalkan context utama. |
| 86 | `TryCleanupStaleFiles` | C | DIAM-CLEANUP | Alias/cleanup context best-effort; file masih dipakai/metadata tidak terbaca tidak menggagalkan context utama. |

### `BMachine.UI/Services/ExplorerClipboard.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 67 | `GetTextAsync` | R:null | WARNING | Baca clipboard gagal; null tetap, hanya operasi dan tipe exception. |
| 101 | `GetFilePathsAsync` | R:null | WARNING | Baca clipboard gagal; null tetap, hanya operasi dan tipe exception. |
| 110 | `ClearAsync` | C | DIAM-CLEANUP | Clear clipboard best-effort; tidak boleh mengubah aksi copy yang sudah selesai. |

### `BMachine.UI/Services/FileOperationManager.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 47 | `get` | R:"" | DIAM-DISPLAY | Format path sumber/tujuan untuk display invalid; string kosong tetap, bukan kegagalan copy. |
| 63 | `get` | R:"" | DIAM-DISPLAY | Format path sumber/tujuan untuk display invalid; string kosong tetap, bukan kegagalan copy. |
| 114 | `CancelTask` | E | DIAM-CANCEL | Cancel token yang selesai/disposed best-effort; status cancel tidak diubah. |

### `BMachine.UI/Services/ForjaRegulerInventory.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 203 | `Row` | E | WARNING | NOTE.txt hilang/akses berubah di tengah scan; marketing/kode kosong tetap, filter IO asli tetap. |
| 250 | `NoteCodes` | R:"" | WARNING | NOTE.txt hilang/akses berubah di tengah scan; marketing/kode kosong tetap, filter IO asli tetap. |

### `BMachine.UI/Services/GlobalMouseHookService.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 289 | `Dispose` | E | DIAM-SHUTDOWN | Stop/dispose SharpHook saat shutdown; tidak tambah logger UI atau ubah urutan shutdown. |
| 293 | `Dispose` | C | DIAM-SHUTDOWN | Stop/dispose SharpHook saat shutdown; tidak tambah logger UI atau ubah urutan shutdown. |

### `BMachine.UI/Services/LocalUpdateService.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 237 | `TryReadManifest` | R:false | SUDAH-STATUS | TryReadManifest sudah memberi error out berisi kegagalan; pertahankan error/false, jangan duplikasi. |
| 319 | `ReadChangelog` | C | WARNING | Changelog opsional gagal; catatan manifest tetap fallback. |
| 377 | `ReadAppliedHotVersion` | R:null | WARNING | Hot-version tidak terbaca; null tetap. |
| 390 | `SaveAppliedHotVersion` | E | ERROR | Hot-version gagal disimpan; hasil update/status tetap, jangan sentuh string updater. |

### `BMachine.UI/Services/MantraData/ExcelParserService.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 127 | `SafeGetCellText` | E | DIAM-FORMAT | Format numeric Excel alternatif gagal; konversi integer yang sudah ada tetap dipakai. |

### `BMachine.UI/Services/MantraData/PhotoshopBridgeService.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 141 | `RunProcessAsync` | E | DIAM-CLEANUP | Kill proses setelah timeout best-effort; timeout/return existing tidak diubah. |

### `BMachine.UI/Services/NotificationService.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 57 | `TriggerWindowsNotification` | D | WARNING | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |

### `BMachine.UI/Services/SakugaEntitlementService.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 54 | `ActivateAsync` | R:false | SUDAH-STATUS | Status aktivasi sudah menyatakan gagal; false tetap, jangan log lisensi mentah. |

### `BMachine.UI/Services/SakugaMachineIdentity.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 11 | `Read` | R:"" | DIAM-OPTIONAL | Probe identity berlapis opsional; fallback berikutnya tetap; jangan bocorkan machine-id/serial. |
| 19 | `Read` | E | DIAM-OPTIONAL | Probe identity berlapis opsional; fallback berikutnya tetap; jangan bocorkan machine-id/serial. |
| 25 | `Read` | E | DIAM-OPTIONAL | Probe identity berlapis opsional; fallback berikutnya tetap; jangan bocorkan machine-id/serial. |

### `BMachine.UI/Services/SystemIconService.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 168 | `LoadImageFile` | E | DIAM-PROBE | Decoder Avalonia pertama gagal; lanjut ImageMagick, jangan log error untuk format yang berhasil via fallback. |
| 182 | `LoadImageFile` | R:null | DIAM-ICON | Icon/thumbnail opsional, fallback/null tetap; log per item dapat ribuan pesan pada browse. |
| 216 | `GetIconBytesFromModule` | R:null | DIAM-ICON | Icon/thumbnail opsional, fallback/null tetap; log per item dapat ribuan pesan pada browse. |
| 241 | `ResolveIcon` | C | DIAM-ICON | Icon/thumbnail opsional, fallback/null tetap; log per item dapat ribuan pesan pada browse. |
| 254 | `ResolveIcon` | E | DIAM-ICON | Icon/thumbnail opsional, fallback/null tetap; log per item dapat ribuan pesan pada browse. |

### `BMachine.UI/Services/ThumbnailCacheService.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 84 | `ResolvePairJpg` | C | DIAM-CACHE | Cache/preview opsional; rebuild/fallback/MarkFailed tetap; tidak menambah IO log tiap item. |
| 125 | `BuildKey` | E | DIAM-CACHE | Cache/preview opsional; rebuild/fallback/MarkFailed tetap; tidak menambah IO log tiap item. |
| 150 | `LoadOrCreate` | C | DIAM-CACHE | Cache/preview opsional; rebuild/fallback/MarkFailed tetap; tidak menambah IO log tiap item. |
| 191 | `LoadOrCreate` | C | DIAM-CACHE | Cache/preview opsional; rebuild/fallback/MarkFailed tetap; tidak menambah IO log tiap item. |
| 199 | `LoadOrCreate` | R:null | DIAM-CACHE | Cache/preview opsional; rebuild/fallback/MarkFailed tetap; tidak menambah IO log tiap item. |

### `BMachine.UI/Services/ToastNotificationService.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 71 | `ShowConfirmAsync` | R:false; D | WARNING | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |
| 142 | `ProcessQueueAsync` | D | WARNING | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |

### `BMachine.UI/Services/TrelloRequestSecurity.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 145 | `TryNormalizeMediaUri` | R:false | DIAM-VALIDATION | UriFormatException input ditolak adalah validasi normal; false tetap; URL query mungkin memuat secret. |

### `BMachine.UI/Services/WorkspacePresetService.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 40 | `RestoreAsync` | R:null | WARNING | Preset JSON/operasi restore gagal; null tetap; tidak tambah rollback/migrasi. |
| 41 | `RestoreAsync` | R:null | WARNING | Preset JSON/operasi restore gagal; null tetap; tidak tambah rollback/migrasi. |

### `BMachine.UI/ViewModels/AvatarSelectionViewModel.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 123 | `UploadPhoto` | E | WARNING | Decode foto avatar pilihan user gagal; preview/source/selection sebelumnya tetap, jangan mengubah menjadi avatar default. |

### `BMachine.UI/ViewModels/BaseTrelloListViewModel.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 57 | `LoadAccentColor` | E | WARNING | Load preferensi/member/attachment/activity/cache gagal; fallback existing tetap. |
| 198 | `LoadBoardMembers` | C | WARNING | Load preferensi/member/attachment/activity/cache gagal; fallback existing tetap. |
| 435 | `CopyId` | D | WARNING | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |
| 487 | `CopyCardLink` | D | WARNING | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |
| 626 | `SendComment` | C | ERROR | Upload attachment/persist activity/auto-move gagal; skip/false dan status existing tetap. |
| 692 | `ReadUploadedAttachmentUrlAsync` | E | WARNING | Load preferensi/member/attachment/activity/cache gagal; fallback existing tetap. |
| 802 | `LoadComments` | C | WARNING | Load preferensi/member/attachment/activity/cache gagal; fallback existing tetap. |
| 887 | `PersistShowActivityAsync` | E | ERROR | Upload attachment/persist activity/auto-move gagal; skip/false dan status existing tetap. |
| 904 | `LoadShowActivityAsync` | E | WARNING | Load preferensi/member/attachment/activity/cache gagal; fallback existing tetap. |
| 1685 | `LoadCardCover` | D | WARNING | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |
| 1704 | `LoadThumbnail` | D | WARNING | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |
| 1741 | `OpenAttachment` | D | ERROR | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |
| 1786 | `DownloadAttachment` | D | ERROR | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |
| 2026 | `DataMoveCard` | R:false | SUDAH-STATUS | DataMoveCard sudah mengisi StatusMessage error; false tetap. |
| 2079 | `AutoMoveCard` | R:false | ERROR | Upload attachment/persist activity/auto-move gagal; skip/false dan status existing tetap. |
| 2366 | `FetchCards` | D | WARNING | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |
| 2376 | `FetchCards` | C | WARNING | Load preferensi/member/attachment/activity/cache gagal; fallback existing tetap. |
| 2604 | `CheckForUpdates` | R:false | WARNING | Cek update kartu gagal; false tetap. |

### `BMachine.UI/ViewModels/BatchFolderRoot.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 95 | `SetupOutputWatcher` | E | WARNING | Hanya setup/subscription watcher sinkron. Callback InvokeAsync:90 di luar try; dispatch callback dan fault RefreshOutput tidak tertangkap. Tanpa observer lokal (§5); refresh/timing tetap. |
| 126 | `DeleteFolder` | D | ERROR | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |
| 142 | `DeleteOutputFolder` | D | ERROR | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |
| 161 | `CreateSubFolder` | D | ERROR | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |
| 178 | `CreateOutputSubFolder` | D | ERROR | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |

### `BMachine.UI/ViewModels/BatchNodeItem.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 170 | `LoadChildren` | C | WARNING | Cabang folder gagal di-enumerate; hasil parsial tetap. |
| 227 | `DeleteItem` | D | ERROR | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |
| 260 | `CreateSubFolder` | D | ERROR | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |

### `BMachine.UI/ViewModels/BatchViewModel.Forja.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 26 | `ResolveForjaShortcut` | R:null | WARNING | Resolve shortcut Forja gagal; null tetap, jangan fallback ke root lain. |

### `BMachine.UI/ViewModels/BatchViewModel.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 216 | `KillProcess` | D | WARNING | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |
| 248 | `AddFolders` | E | DIAM-DISPOSE | Dispose watcher lama saat mengganti daftar; jangan mengubah daftar baru atau lifecycle. |
| 327 | `AddFolders` | D | WARNING | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |
| 473 | `GetRelativePathFromMonth` | E | WARNING | Load/parse/probe folder, thumbnail atau shortcut gagal; fallback/null/false/hasil parsial tetap. |
| 588 | `SaveFloatingDocBounds` | E | ERROR | Persist floating bounds/load katalog script utama gagal; fallback UI tetap. |
| 609 | `GetFloatingDocBounds` | E | WARNING | Load/parse/probe folder, thumbnail atau shortcut gagal; fallback/null/false/hasil parsial tetap. |
| 763 | `TryLoadBitmap` | R:null | WARNING | Load/parse/probe folder, thumbnail atau shortcut gagal; fallback/null/false/hasil parsial tetap. |
| 1096 | `ClearTone` | D | WARNING | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |
| 1138 | `WriteToneKeepFile` | D | WARNING | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |
| 1187 | `ResolvePhotoshopExeAsync` | E | WARNING | Load/parse/probe folder, thumbnail atau shortcut gagal; fallback/null/false/hasil parsial tetap. |
| 1250 | `PasteToneCoreAsync` | E | DIAM-CLEANUP | Hapus temp setelah/sebelum operasi best-effort; file terkunci/hilang tidak mengganti hasil utama. |
| 1300 | `PasteToneCoreAsync` | E | DIAM-CLEANUP | Hapus temp setelah/sebelum operasi best-effort; file terkunci/hilang tidak mengganti hasil utama. |
| 1395 | `SendToneCoreAsync` | E | DIAM-CLEANUP | Hapus temp setelah/sebelum operasi best-effort; file terkunci/hilang tidak mengganti hasil utama. |
| 1423 | `SendToneCoreAsync` | E | DIAM-POLL | Polling file hasil Photoshop masih ditulis; warning terminal sudah ada, jangan log 40 percobaan. |
| 1426 | `SendToneCoreAsync` | E | DIAM-CLEANUP | Hapus temp setelah/sebelum operasi best-effort; file terkunci/hilang tidak mengganti hasil utama. |
| 1654 | `LoadToneTabsFromJson` | C | WARNING | Load/parse/probe folder, thumbnail atau shortcut gagal; fallback/null/false/hasil parsial tetap. |
| 1690 | `SaveToneDataAsync` | D | ERROR | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |
| 1754 | `SaveDocDataAsync` | D | ERROR | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |
| 1802 | `ExportDocJsonAsync` | D | ERROR | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |
| 1830 | `PrepareDocSend` | R:false; D | ERROR | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |
| 1994 | `LoadDocTabsFromJson` | C | WARNING | Load/parse/probe folder, thumbnail atau shortcut gagal; fallback/null/false/hasil parsial tetap. |
| 2093 | `PasteTextFromPS` | E | DIAM-CLEANUP | Hapus temp setelah/sebelum operasi best-effort; file terkunci/hilang tidak mengganti hasil utama. |
| 2094 | `PasteTextFromPS` | E | DIAM-CLEANUP | Hapus temp setelah/sebelum operasi best-effort; file terkunci/hilang tidak mengganti hasil utama. |
| 2101 | `PasteTextFromPS` | E | DIAM-CLEANUP | Hapus temp setelah/sebelum operasi best-effort; file terkunci/hilang tidak mengganti hasil utama. |
| 2130 | `CopySchoolLogo` | D | ERROR | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |
| 2268 | `PasteLogo` | E | DIAM-CLEANUP | Hapus temp setelah/sebelum operasi best-effort; file terkunci/hilang tidak mengganti hasil utama. |
| 2273 | `PasteLogo` | E | DIAM-CLEANUP | Hapus temp setelah/sebelum operasi best-effort; file terkunci/hilang tidak mengganti hasil utama. |
| 2322 | `PasteLogo` | D | SUDAH-LOG | Catch punya log produksi juga; tidak gandakan pesan. |
| 2426 | `ProcessLogoFile` | D | ERROR | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |
| 2712 | `ScanDirectoryImages` | E | WARNING | Load/parse/probe folder, thumbnail atau shortcut gagal; fallback/null/false/hasil parsial tetap. |
| 2786 | `ScanDirectory` | E | WARNING | Load/parse/probe folder, thumbnail atau shortcut gagal; fallback/null/false/hasil parsial tetap. |
| 3315 | `TryGetRelativePath` | R:false | WARNING | Load/parse/probe folder, thumbnail atau shortcut gagal; fallback/null/false/hasil parsial tetap. |
| 3667 | `LoadScriptsAsync` | E | ERROR | Persist floating bounds/load katalog script utama gagal; fallback UI tetap. |
| 4132 | `LoadFolderTemplatesAsync` | E | WARNING | Parse/dispatch sinkron :4124 saja; bukan fault delegate Clear/Add. Tanpa observer lokal (§5); return/defaults/timing tetap. |
| 4333 | `ResolveShortcutTarget` | E | DIAM-CLEANUP | Hapus temp setelah/sebelum operasi best-effort; file terkunci/hilang tidak mengganti hasil utama. |
| 4337 | `ResolveShortcutTarget` | E | DIAM-CLEANUP | Hapus temp setelah/sebelum operasi best-effort; file terkunci/hilang tidak mengganti hasil utama. |
| 4339 | `ResolveShortcutTarget` | E | WARNING | Load/parse/probe folder, thumbnail atau shortcut gagal; fallback/null/false/hasil parsial tetap. |

### `BMachine.UI/ViewModels/DashboardViewModel.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 637 | `CheckForUpdatesNow` | D | WARNING | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |
| 1137 | `ParseLog` | C | WARNING | Parse log/sync statistik Trello gagal; fallback/statistik sebelumnya tetap. |
| 1334 | `LoadAvatarImage` | D | WARNING | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |
| 1508 | `SyncTrelloStats` | E | WARNING | Parse log/sync statistik Trello gagal; fallback/statistik sebelumnya tetap. |
| 1532 | `SyncTrelloStats` | E | WARNING | Parse log/sync statistik Trello gagal; fallback/statistik sebelumnya tetap. |
| 1556 | `SyncTrelloStats` | E | WARNING | Parse log/sync statistik Trello gagal; fallback/statistik sebelumnya tetap. |

### `BMachine.UI/ViewModels/EditablePathItem.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 186 | `ParseStoredEntries` | E | WARNING | Parse daftar path tersimpan gagal; hasil fallback tetap. |

### `BMachine.UI/ViewModels/EditingCardListViewModel.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 593 | `FetchSingleCard` | R:null; D | WARNING | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |

### `BMachine.UI/ViewModels/FloatingWidgetViewModel.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 106 | `LoadOrbBreathing` | E | WARNING | Load opsi widget/probe Python gagal; nilai default atau python fallback tetap. |
| 130 | `LoadButtonSize` | E | WARNING | Load opsi widget/probe Python gagal; nilai default atau python fallback tetap. |
| 160 | `LoadOrbSpeed` | E | WARNING | Load opsi widget/probe Python gagal; nilai default atau python fallback tetap. |
| 452 | `SavePriorityToMetadata` | D | ERROR | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |
| 1018 | `InstallContextMenu` | C | WARNING | Load opsi widget/probe Python gagal; nilai default atau python fallback tetap. |

### `BMachine.UI/ViewModels/ForjaRegulerViewModel.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 88 | `InitializeAsync` | E | WARNING | JSON Forja rusak; default existing tetap. |
| 113 | `DebounceAsync` | E | DIAM-CANCEL | Debounce digantikan input baru; OperationCanceledException normal. |
| 278 | `ApplyRootAsync` | R:false | SUDAH-STATUS | Notice dan RootDraft sudah memberi kegagalan; false dan partial-save warning tetap. |
| 298 | `ApplyRootAsync` | R:false | SUDAH-STATUS | Notice dan RootDraft sudah memberi kegagalan; false dan partial-save warning tetap. |

### `BMachine.UI/ViewModels/MantraDataViewModel.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 1062 | `OpenCleanerDialog` | C | WARNING | AI opsional gagal; rekomendasi otomatis existing tetap. |
| 1123 | `ApplyTransformPreview` | C | DIAM-PREVIEW | Formula/spec belum lengkap saat mengetik; preview valid terakhir tetap. |

### `BMachine.UI/ViewModels/MantraNamaViewModel.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 131 | `SaveSettings` | E | ERROR | Simpan setting gagal; tidak tambah retry. |
| 144 | `LoadSettings` | E | WARNING | Load setting/thumbnail batch gagal; fallback tetap. |
| 412 | `LoadVisibleThumbnails` | E | DIAM-CANCEL | Cancel thumbnail viewport yang tidak berlaku; jangan mengubah token atau scheduling. |
| 413 | `LoadVisibleThumbnails` | E | WARNING | Load setting/thumbnail batch gagal; fallback tetap. |
| 436 | `LoadThumbnail` | R:null | DIAM-PREVIEW | Per-image decode alternatif gagal; null tetap, tidak spam thumbnail. |

### `BMachine.UI/ViewModels/OutputExplorerViewModel.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 292 | `OnSearchTextChanged` | E | DIAM-CANCEL | Cancel debounce/search lama best-effort; token/state existing tetap. |
| 926 | `ShowTaskMonitor` | C | DIAM-WINDOW | Window monitor closed/monitor berubah; reuse/default positioning existing tetap. |
| 962 | `SaveTaskMonitorPositionAsync` | C | WARNING | Persist/load posisi atau shortcut/watcher/search cabang gagal; fallback/partial result tetap. Cleanup 1939/1943 khusus temp best-effort. |
| 978 | `LoadTaskMonitorPositionAsync` | R:null | WARNING | Persist/load posisi atau shortcut/watcher/search cabang gagal; fallback/partial result tetap. Cleanup 1939/1943 khusus temp best-effort. |
| 1025 | `PositionTaskMonitorWindow` | C | DIAM-WINDOW | Window monitor closed/monitor berubah; reuse/default positioning existing tetap. |
| 1396 | `UpdatePreviewAsync` | R:"" | WARNING | Resolve preview shortcut gagal; string kosong tetap. |
| 1460 | `OpenFileOrShortcut` | E | ERROR | Aksi open/populate/katalog/duplicate-enqueue gagal; tidak ubah return, undo, refresh atau notifikasi. |
| 1467 | `OpenFileOrShortcut` | E | ERROR | Aksi open/populate/katalog/duplicate-enqueue gagal; tidak ubah return, undo, refresh atau notifikasi. |
| 1479 | `OpenFileOrShortcut` | E | ERROR | Aksi open/populate/katalog/duplicate-enqueue gagal; tidak ubah return, undo, refresh atau notifikasi. |
| 1488 | `OpenWith` | E | ERROR | Aksi open/populate/katalog/duplicate-enqueue gagal; tidak ubah return, undo, refresh atau notifikasi. |
| 1532 | `OpenInPhotoshopSmart` | E | DIAM-CLEANUP | Delayed-delete JSX best-effort; tidak mengubah Task.Delay/ContinueWith. |
| 1538 | `OpenInPhotoshopSmart` | E | ERROR | Aksi open/populate/katalog/duplicate-enqueue gagal; tidak ubah return, undo, refresh atau notifikasi. |
| 1939 | `ResolveShortcutTarget` | E | DIAM-CLEANUP | Hapus VBS temp best-effort; hasil resolve tetap. |
| 1943 | `ResolveShortcutTarget` | E | DIAM-CLEANUP | Hapus VBS temp best-effort; hasil resolve tetap. |
| 1945 | `ResolveShortcutTarget` | E | WARNING | Persist/load posisi atau shortcut/watcher/search cabang gagal; fallback/partial result tetap. Cleanup 1939/1943 khusus temp best-effort. |
| 2026 | `SetupFolderWatcher` | C | WARNING | Persist/load posisi atau shortcut/watcher/search cabang gagal; fallback/partial result tetap. Cleanup 1939/1943 khusus temp best-effort. |
| 2031 | `DisposeFolderWatcher` | E | DIAM-CANCEL | Cancel debounce/search lama best-effort; token/state existing tetap. |
| 2043 | `DisposeFolderWatcher` | E | DIAM-DISPOSE | Detach/dispose watcher lama; fallback manual refresh tetap. |
| 2134 | `BuildTopLevelItems` | E | WARNING | Persist/load posisi atau shortcut/watcher/search cabang gagal; fallback/partial result tetap. Cleanup 1939/1943 khusus temp best-effort. |
| 2380 | `SearchStream` | C | WARNING | Persist/load posisi atau shortcut/watcher/search cabang gagal; fallback/partial result tetap. Cleanup 1939/1943 khusus temp best-effort. |
| 2513 | `LoadItems` | E | ERROR | Aksi open/populate/katalog/duplicate-enqueue gagal; tidak ubah return, undo, refresh atau notifikasi. |
| 2771 | `Log` | E | DIAM-LOGGER | File log NewExplorerWindow gagal; Console.WriteLine berikutnya tetap, jangan recursive local Log(). |
| 2896 | `LoadScriptsAsync` | E | ERROR | Aksi open/populate/katalog/duplicate-enqueue gagal; tidak ubah return, undo, refresh atau notifikasi. |
| 3041 | `DuplicateItem` | E | ERROR | Aksi open/populate/katalog/duplicate-enqueue gagal; tidak ubah return, undo, refresh atau notifikasi. |
| 3502 | `LoadSystemIconAsync` | C | DIAM-ICON | Nested ExplorerItem/Sidebar icon preview opsional; fallback glyph/null tetap; bukan akses folder utama. |
| 3545 | `LoadThumbnailAsync` | C | DIAM-ICON | Nested ExplorerItem/Sidebar icon preview opsional; fallback glyph/null tetap; bukan akses folder utama. |
| 3618 | `LoadSystemIconAsync` | E | DIAM-ICON | Nested ExplorerItem/Sidebar icon preview opsional; fallback glyph/null tetap; bukan akses folder utama. |

### `BMachine.UI/ViewModels/PointLeaderboardViewModel.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 121 | `LoadData` | D | WARNING | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |

### `BMachine.UI/ViewModels/PsdBucinViewModel.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 506 | `ProcessManualFilesAsync` | E | ERROR | Copy/path/dispatch sinkron :503 saja; bukan fault delegate Logs.Add. Tanpa observer lokal (§5); loop/status/timing tetap, tidak copy ulang. |

### `BMachine.UI/ViewModels/RadialMenuViewModel.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 925 | `PrepareDocSend` | R:false | SUDAH-LOG | [WARNING] AddLog sudah ada; false tetap. |

### `BMachine.UI/ViewModels/SettingsViewModel.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 173 | `LoadPresetBitmap` | E | DIAM-PROBE | Preset bitmap fallback beberapa assembly; bukan persist avatar gagal. |
| 688 | `OnDarkBackgroundColorChanged` | E | DIAM-PREVIEW | Hex belum valid saat mengetik; preview terakhir tetap, jangan log per keystroke. |
| 700 | `OnLightBackgroundColorChanged` | E | DIAM-PREVIEW | Hex belum valid saat mengetik; preview terakhir tetap, jangan log per keystroke. |
| 1555 | `OpenUrl` | E | ERROR | Aksi user buka/persist/delete/copy gagal; semua state/messenger/return existing tetap. 4169 hanya failure sinkron; lihat observer async eksplisit. |
| 1773 | `LoadSettings` | D | WARNING | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |
| 1818 | `LoadSettings` | C | WARNING | Load koneksi/warna/grup/katalog/urutan/shortcut gagal; default sebelumnya tetap. |
| 1899 | `LoadWidgetColorAsync` | E | WARNING | Load koneksi/warna/grup/katalog/urutan/shortcut gagal; default sebelumnya tetap. |
| 2101 | `DeleteExtension` | E | ERROR | Aksi user buka/persist/delete/copy gagal; semua state/messenger/return existing tetap. 4169 hanya failure sinkron; lihat observer async eksplisit. |
| 2192 | `ToggleTrelloConnection` | D | WARNING | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |
| 2257 | `SaveTrelloCredentialsAfterTypingAsync` | E | DIAM-CANCEL | Debounce simpan credential diganti; OperationCanceledException normal. |
| 2258 | `SaveTrelloCredentialsAfterTypingAsync` | D | ERROR | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |
| 2281 | `OpenTrelloAdmin` | E | ERROR | Aksi user buka/persist/delete/copy gagal; semua state/messenger/return existing tetap. 4169 hanya failure sinkron; lihat observer async eksplisit. |
| 2349 | `RefreshTrelloData` | D | WARNING | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |
| 2435 | `FetchListsAsync` | D | WARNING | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |
| 2515 | `RefreshTrelloData` | D | WARNING | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |
| 2678 | `LoadRadialGroups` | E | WARNING | Load koneksi/warna/grup/katalog/urutan/shortcut gagal; default sebelumnya tetap. |
| 2690 | `SaveRadialGroups` | E | ERROR | Aksi user buka/persist/delete/copy gagal; semua state/messenger/return existing tetap. 4169 hanya failure sinkron; lihat observer async eksplisit. |
| 2895 | `LoadGroupMemberCandidates` | E | WARNING | Load koneksi/warna/grup/katalog/urutan/shortcut gagal; default sebelumnya tetap. |
| 2990 | `GetGroupMemberCandidates` | E | WARNING | Load koneksi/warna/grup/katalog/urutan/shortcut gagal; default sebelumnya tetap. |
| 3066 | `AddScriptToRadialSlot` | E | ERROR | Aksi user buka/persist/delete/copy gagal; semua state/messenger/return existing tetap. 4169 hanya failure sinkron; lihat observer async eksplisit. |
| 3559 | `SaveMetadata` | E | ERROR | Aksi user buka/persist/delete/copy gagal; semua state/messenger/return existing tetap. 4169 hanya failure sinkron; lihat observer async eksplisit. |
| 4003 | `AppendMissing` | E | WARNING | Load koneksi/warna/grup/katalog/urutan/shortcut gagal; default sebelumnya tetap. |
| 4013 | `LoadScriptOrder` | E | WARNING | Load koneksi/warna/grup/katalog/urutan/shortcut gagal; default sebelumnya tetap. |
| 4105 | `SaveScriptOrder` | E | ERROR | Aksi user buka/persist/delete/copy gagal; semua state/messenger/return existing tetap. 4169 hanya failure sinkron; lihat observer async eksplisit. |
| 4169 | `SaveShortcutConfig` | E | ERROR | Aksi user buka/persist/delete/copy gagal; semua state/messenger/return existing tetap. 4169 hanya failure sinkron; lihat observer async eksplisit. |
| 4189 | `LoadShortcutConfigAsync` | E | WARNING | Load koneksi/warna/grup/katalog/urutan/shortcut gagal; default sebelumnya tetap. |

### `BMachine.UI/ViewModels/SpreadsheetViewModel.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 165 | `LoadData` | D | WARNING | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |
| 340 | `LoadData` | C | WARNING | Metadata/column width preference gagal; data utama dan default widths tetap. |
| 409 | `LoadData` | D | WARNING | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |
| 425 | `LoadData` | C | WARNING | Metadata/column width preference gagal; data utama dan default widths tetap. |
| 445 | `LoadData` | C | WARNING | Metadata/column width preference gagal; data utama dan default widths tetap. |
| 571 | `LoadData` | D | WARNING | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |
| 690 | `PersistDraftsAsync` | D | ERROR | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |
| 747 | `RestoreDraftsAsync` | D | WARNING | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |
| 953 | `DebounceSaveColumnWidths` | D | ERROR | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |
| 1022 | `SaveColumnWidthsToSheetAsync` | D | ERROR | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |

### `BMachine.UI/ViewModels/UnifiedTrelloViewModel.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 122 | `LoadSettingsAsync` | E | WARNING | Load preference panel gagal; ukuran default tetap. |

### `BMachine.UI/Views/CardDetailPanelHost.axaml.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 376 | `HandleClipboardPaste` | C | WARNING | Paste clipboard gagal; tidak ubah attachment/status/event routing. |

### `BMachine.UI/Views/CommentWindow.axaml.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 210 | `HandleClipboardPaste` | C | WARNING | Paste clipboard gagal; fallback existing tetap. |

### `BMachine.UI/Views/DashboardView.axaml.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 468 | `OnBatchDrop` | D | ERROR | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |
| 786 | `CopyToClipboardAsync` | D | WARNING | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |
| 828 | `HandleDoubleTap` | D | WARNING | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |

### `BMachine.UI/Views/Dialogs/MantraData/ReportBugDialog.axaml.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 82 | `AppVersion` | R:null | DIAM-VERSION | Metadata versi laporan opsional; null tetap, tidak mengubah pelaporan bug. |

### `BMachine.UI/Views/DocFloatingWindow.axaml.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 88 | `SaveBoundsAfterDelayAsync` | E | DIAM-CANCEL | Debounce save bounds dibatalkan normal; token/urutan await tetap. |
| 111 | `CancelPendingBoundsSave` | E | DIAM-DISPOSE | CTS sudah disposed saat close; filter ObjectDisposedException tetap. |

### `BMachine.UI/Views/DocPanelView.axaml.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 52 | `HandleLogoDrop` | C | WARNING | Drop item tidak dapat diambil path-nya; item lain tetap diproses. |

### `BMachine.UI/Views/EditingCardListView.axaml.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 412 | `HandleClipboardPaste` | C | WARNING | Paste clipboard gagal; attachment/status existing tetap. |

### `BMachine.UI/Views/ExplorerWindow.axaml.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 206 | `TryAdd` | E | WARNING | Gesture/preference window gagal; binding/ukuran default tetap. |
| 282 | `LoadWindowSize` | E | WARNING | Gesture/preference window gagal; binding/ukuran default tetap. |
| 293 | `SaveWindowSize` | E | ERROR | Persist ukuran window gagal; close tidak dibatalkan. |

### `BMachine.UI/Views/ImageLightboxWindow.axaml.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 39 | `Log` | C | DIAM-LOGGER | Sink lightbox.log gagal; jangan log melalui dirinya sendiri. |
| 163 | `LoadImageAsync` | R:null | SUDAH-LOG | Log(http-error) file produksi sudah ada; null tetap, URL tidak ditambah. |
| 245 | `OnBackgroundPointerPressed` | D | WARNING | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |
| 251 | `OnBackgroundPointerPressed` | D | WARNING | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |
| 277 | `OnImagePointerPressed` | D | WARNING | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |
| 448 | `OnDownloadClick` | D | WARNING | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |

### `BMachine.UI/Views/LateCardListView.axaml.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 412 | `HandleClipboardPaste` | C | WARNING | Paste clipboard gagal; attachment/status existing tetap. |

### `BMachine.UI/Views/LogPanelSidebar.axaml.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 375 | `BindScriptWatchers` | D | WARNING | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |
| 392 | `BindScriptWatchers` | D | WARNING | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |
| 492 | `OnProgressFileChanged` | D | WARNING | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |
| 566 | `OnResultFileChanged` | D | WARNING | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |
| 655 | `OnDrop` | C | WARNING | Drop item path gagal; skip item tetap. |

### `BMachine.UI/Views/MantraDataView.axaml.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 1493 | `RebuildShortcuts` | E | WARNING | Gesture/inspect folder gagal; key binding dan hasil fallback tetap. |
| 2120 | `InspectFolder` | E | WARNING | Gesture/inspect folder gagal; key binding dan hasil fallback tetap. |
| 2130 | `HandleProcessPhotoshopAsync` | D | ERROR | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |
| 2143 | `HandleNewTableAsync` | D | ERROR | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |

### `BMachine.UI/Views/OutputExplorerView.axaml.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 455 | `TryAddKeyBinding` | C | WARNING | Gesture setting invalid; fallback binding tetap; tidak per keystroke. |
| 699 | `HandleGlobalScroll` | E | DIAM-DETACH | Scroll visual dapat detach; offset/fallback existing tetap. |
| 1065 | `OnDrop` | C | WARNING | Drop/drag storage item gagal; skip item tetap. |
| 1186 | `OnItemPointerMoved` | C | WARNING | Drop/drag storage item gagal; skip item tetap. |
| 1202 | `OnItemPointerMoved` | D | WARNING | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |

### `BMachine.UI/Views/RevisionCardListView.axaml.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 412 | `HandleClipboardPaste` | C | WARNING | Paste clipboard gagal; attachment/status existing tetap. |

### `BMachine.UI/Views/SettingsView.axaml.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 529 | `OnScriptDrop` | E | ERROR | Copy script dari drop gagal; loop item berikutnya tetap. |

### `BMachine.UI/Views/SpreadsheetView.axaml.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 107 | `RebuildColumns` | E | DIAM-DISPOSE | Detach column cleanup saat rebuild; jangan ubah koleksi atau detach logic. |
| 254 | `RebuildColumns` | E | DIAM-DETACH | Open dropdown saat attached/deferred bisa detach; fallback edit tetap. |
| 258 | `RebuildColumns` | E | DIAM-DETACH | Open dropdown saat attached/deferred bisa detach; fallback edit tetap. |
| 314 | `RebuildColumns` | E | WARNING | Commit/begin edit sel gagal; nilai cell, selection dan urutan Post tetap. |
| 374 | `RebuildColumns` | E | WARNING | Commit/begin edit sel gagal; nilai cell, selection dan urutan Post tetap. |
| 798 | `OnDataGridPointerPressed` | E | WARNING | Commit/begin edit sel gagal; nilai cell, selection dan urutan Post tetap. |

### `BMachine.UI/Views/SpreadsheetWindow.axaml.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 67 | `ConfirmDiscardUnsavedChangesAsync` | D | WARNING | Debug.WriteLine hilang pada Release; tambah kanal produksi, pertahankan Debug dan seluruh fallback/status existing. |

### `BMachine.UI/Views/ToolboxWindow.axaml.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 191 | `LoadWindowState` | E | WARNING | Load window state gagal; default tetap. |
| 209 | `SaveWindowState` | E | ERROR | Persist window state gagal; close tetap. |

### `Plugins/BMachine.Plugin.Buleen/BuleenNative.cs`
| Baris | Method | Jenis | Keputusan/level | Alasan dan invariant |
|---:|---|---|---|---|
| 120 | `Start` | R:false | SUDAH-STATUS | LastError sudah diisi; false tetap; jangan bocorkan payload native. |
| 148 | `Start` | R:false | SUDAH-STATUS | LastError sudah diisi; false tetap; jangan bocorkan payload native. |
| 186 | `Unload` | C | DIAM-SHUTDOWN | Native free best-effort saat unload; OS cleanup, state tetap. |
| 202 | `OnNativeLog` | C | DIAM-LOGGER | Callback log native tidak boleh melempar ke Rust; jangan log ulang dari callback yang sama. |