# Audit Arsitektur Fondasi BMachine (read-only)

Tanggal: 2026-12-18
Lingkup: `D:/#DATA ABENG/#PROJECT/mono/apps/bmachine/src` (85.171 baris C#/AXAML) + `tests/` (12.805 baris)
Tidak ada kode yang diubah.

## Ringkasan angka yang jadi dasar penilaian

| Ukuran | Nilai |
|---|---|
| Total baris `src/` | 85.171 |
| BMachine.UI | 311 file, ~69.000 baris (ViewModels 31.038 · Views 16.721 · Services 8.386) |
| BMachine.Core | 14 file, ~1.900 baris |
| BMachine.SDK | 9 file |
| BMachine.App | 6 file (~1.400 baris) |
| `async void` | 80 |
| fire-and-forget (`_ =`, `Task.Run`) | 138 |
| `catch { }` kosong | 132 |
| File yang memakai `CancellationTokenSource` | 5 dari ~360 |

---

## 1. Kritis

### K-1. Layer UI memonopoli logika aplikasi; Core praktis kosong

- **Lokasi:** `src/BMachine.UI/` (31k baris ViewModel + 8k Services) vs `src/BMachine.Core/` (14 file: Database, Platform, Security, PluginSystem).
- **Masalah:** hampir seluruh perilaku bisnis (orkestrasi batch, akses file, panggil proses Python, Trello, update, lisensi) hidup di project UI. `BMachine.UI.csproj` mereferensikan Core *dan* SDK sekaligus, jadi UI tidak bisa diuji atau dipakai ulang tanpa Avalonia. `BMachine.Core/Class1.cs` dan `BMachine.SDK/Class1.cs` masih ada sebagai placeholder.
- **Dampak:** tidak ada batas yang bisa dipegang. Perubahan logika memaksa rebuild UI; unit test logika butuh host UI; mau bikin CLI/headless/scheduler hampir mustahil tanpa menyalin kode.
- **Tingkat:** kritis.

### K-2. Class raksasa

- **Lokasi:** `ViewModels/BatchViewModel.cs` 4.345 · `SettingsViewModel.cs` 4.300 · `OutputExplorerViewModel.cs` 3.658 · `BaseTrelloListViewModel.cs` 2.739 · `MantraDataViewModel.cs` 2.479 · `Views/MantraDataView.axaml.cs` 2.379 · `DashboardViewModel.cs` 1.890.
- **Masalah:** satu class menampung banyak tanggung jawab sekaligus (state UI + IO + proses eksternal + parsing). `BatchViewModel` saja punya 124 method, dan menyelipkan `DocTabItem`, `ToneLayerItem`, `ToneTabItem`, `ToneLayerDto` sebagai nested class di file yang sama.
- **Dampak:** merge conflict terus-menerus, sulit dilacak siapa mengubah apa, biaya onboarding tinggi, dan setiap perubahan kecil berisiko merusak bagian lain yang tidak berhubungan.
- **Tingkat:** kritis.

### K-3. Exception ditelan massal

- **Lokasi:** 132 `catch { }`; terbanyak `BatchViewModel.cs` (22), `SettingsViewModel.cs` (18), `OutputExplorerViewModel.cs` (18), `SpreadsheetView.axaml.cs` (6), `LocalUpdateService.cs` (6), `MainWindowViewModel.cs` (6), `Program.cs` (6), `App.axaml.cs` (6).
- **Masalah:** kegagalan IO, DB, proses, dan deserialisasi diabaikan tanpa log. Contoh lain di `Core/Database/DatabaseService.cs`: `catch { return null; }` saat deserialisasi dan `catch { }` saat `PRAGMA journal_mode=WAL` di `InitializeDatabase`.
- **Dampak:** bug menjadi "kadang datanya hilang", "kadang pengaturan tidak tersimpan" tanpa jejak apa pun. Tidak bisa didiagnosis dari log pengguna.
- **Tingkat:** kritis.

---

## 2. Kritis–Sedang: concurrency

### C-1. `async void` dan fire-and-forget tanpa batal

- **Lokasi:** 80 `async void` (terbanyak `Views/MantraDataView.axaml.cs` 18, `ToolboxWindow.axaml.cs` 9, `OutputExplorerViewModel.cs` 6); 138 fire-and-forget (terbanyak `SettingsViewModel.cs` 23, `BatchViewModel.cs` 14).
- **Masalah:** exception di `async void` tidak bisa ditangkap dan mematikan proses; task yang dilepas tidak pernah ditunggu, tidak dibatalkan, dan tidak diketahui kapan selesai. Hanya 5 file memakai `CancellationTokenSource`.
- **Dampak:** crash acak, pekerjaan ganda (dua batch jalan bersamaan setelah klik cepat), state UI diperbarui setelah window ditutup.
- **Tingkat:** kritis (crash) sampai sedang (hasil ganda).

### C-2. State bersama antar-thread tanpa pengamanan

- **Lokasi:** 23 `DispatcherTimer`/`Timer`, hanya 17 titik `lock`/`Interlocked`/`SemaphoreSlim` di 360 file; `FileSystemWatcher` di `BatchFolderRoot.cs:70`, `OutputExplorerViewModel.cs:1994`, `LogPanelSidebar.axaml.cs:342` (dengan debounce "sederhana" buatan sendiri).
- **Masalah:** event watcher dan timer datang di thread pool, lalu menulis ke koleksi/state yang juga dipakai UI.
- **Dampak:** race condition dan exception koleksi berubah saat di-enumerasi, paling sering tepat saat proses batch sedang menulis output.
- **Tingkat:** sedang (kemungkinan besar sudah menifest sebagai bug intermiten).

---

## 3. Sedang

### S-1. EventBus rusak secara semantik

- **Lokasi:** `Services/EventBus.cs:15` dan `:30`.
- **Masalah:** `Subscribe<T>` mendaftarkan `this` (bus) sebagai recipient di `WeakReferenceMessenger`, bukan pemanggil. `Unsubscriber` hanya menyimpan bus. Akibatnya dua subscriber tipe sama akan bentrok (CommunityToolkit menolak recipient+tipe yang sama), dan `Dispose()` satu subscriber mencabut semua handler tipe itu.
- **Dampak:** subscriber kedua gagal diam-diam/error, atau semua subscriber berhenti menerima event setelah satu dibuang. Cukup yakin dari kodenya, belum dijalankan untuk membuktikan.
- **Tingkat:** sedang (bisa naik jadi kritis kalau dipakai untuk alur shutdown).

### S-2. Tidak ada DI; singleton statis dan instance ganda

- **Lokasi:** `new DatabaseService()` di `App.axaml.cs:158, 181, 199, 225`; `Bootstrapper.PluginManager` statis (`Bootstrapper.cs:16`); `ToastNotificationService.Instance` (`ToastNotificationService.cs:22`); cache kredensial statis `TrelloRequestSecurity.cs:17`.
- **Masalah:** `DatabaseService` punya `SemaphoreSlim` per instance. Empat instance berarti empat kunci berbeda, jadi penjagaan kredensial Trello tidak berlaku global. Setiap instance juga menjalankan `InitializeDatabase` sendiri.
- **Dampak:** race pada OS credential vault, pembukaan DB berulang, dan sulit diganti untuk test.
- **Tingkat:** sedang.

### S-3. Lapisan data simpul, tanpa transaksi

- **Lokasi:** `Core/Database/DatabaseService.cs`.
- **Masalah:** satu koneksi dibuka-tutup per operasi; `QueryAsync` memuat semua baris bertipe T lalu memfilter di memori (`:263-289`); kasus khusus `Trello.ApiKey`/`Trello.Token` di-hardcode ke dalam penyimpanan (`IsTrelloSecret`, `:257`); `GetRecentAsync` mem-parse tanggal dengan `DateTime.Parse` (`:341`) yang bisa memicu CultureException; tidak ada transaksi untuk operasi multi-langkah seperti migrasi legacy credential (`GetTrelloSecretAsync` menulis vault lalu menghapus baris).
- **Dampak:** kalau proses mati di antara dua langkah itu, kredensial hilang dari dua tempat sekaligus. Filter in-memory juga akan melambat saat tabel membesar.
- **Tingkat:** sedang.

### S-4. Bootstrapper meniru infrastruktur

- **Lokasi:** `Services/Bootstrapper.cs:126-163`.
- **Masalah:** `AppServiceProvider.GetService` selalu `null`; `ActivityService` semua method kosong; `NavigationService` tidak melakukan apa pun; splash melaporkan "Engine Python OK" dan "Layanan tersambung" tanpa memeriksa apa pun (`:69, :75`).
- **Dampak:** plugin menerima layanan palsu dan gagal saat dipakai di runtime, bukan saat boot. Status splash menyesatkan saat troubleshooting.
- **Tingkat:** sedang.

### S-5. Blocking di jalur startup UI

- **Lokasi:** `BMachine.App/App.axaml.cs:179-183` dan `:197-201` (`Task.Run(...).GetAwaiter().GetResult()` di thread UI), plus konstruktor `DatabaseService` yang melakukan IO sinkron (`InitializeDatabase`).
- **Masalah:** menunggu sambil memblokir thread UI, ditambah `new DatabaseService()` di dalamnya.
- **Dampak:** splash bisa terasa macet atau deadlock bila ada kelanjutan async yang butuh UI thread (polanya berisiko; belum dibuktikan).
- **Tingkat:** sedang.

### S-6. Kode UI terduplikasi tiga kali

- **Lokasi:** `Views/EditingCardListView.axaml.cs`, `LateCardListView.axaml.cs`, `RevisionCardListView.axaml.cs` masing-masing 739 baris; diff Late vs Revision hanya 24 baris. Pola sama di `ViewModels` turunan `BaseTrelloListViewModel` (2.739 baris).
- **Masalah:** salin-tempel untuk tiga jenis kartu, bukan parameterisasi.
- **Dampak:** satu bug harus diperbaiki tiga kali, dan sering hanya diperbaiki di satu tempat.
- **Tingkat:** sedang.

### S-7. Coupling ke skrip Python lewat file temp

- **Lokasi:** `Services/BmachineContextService.cs` (tulis JSON ke temp, pembaca script memilih file `bmachine_context_*` terbaru), `BatchViewModel`/`MantraData*` yang menjalankan proses.
- **Masalah:** kontrak antar komponen adalah file di temp dir plus konvensi "yang terbaru", bukan interface. Kesalahan bisa muncul kalau dua pemicu berjalan paralel atau file dibersihkan.
- **Dampak:** kegagalan yang sulit direproduksi dan sangat bergantung timing.
- **Tingkat:** sedang.

---

## 4. Ringan

- **R-1. Cakupan test tidak sebanding.** `tests/` 12.805 baris tapi hampir seluruhnya widget/polish UI (mis. `WidgetRustVariantsTests.cs`). Tidak ada test untuk `DatabaseService`, `EventBus`, atau ViewModel besar. Dampak: regresi logika hanya ketahuan manual.
- **R-2. Dokumentasi menumpuk di root.** 31 file `*.md` di folder project (handoff, design system, alur aplikasi) tanpa indeks. Dampak: sumber kebenaran ambigu dan cepat basi.
- **R-3. Sisa file placeholder/utility.** `src/BMachine.UI/count_braces.ps1`, `find_premature_close.ps1`, `count_braces_only.ps1` di dalam project library; `Class1.cs` di Core/SDK/Dashboard plugin; `test_db.cs` di root. Dampak: noise dan kebingungan terhadap apa yang benar-benar bagian aplikasi.
- **R-4. App project mengerjakan terlalu banyak.** `App.axaml.cs` 560 baris memuat startup, mutex, tema, hook global, radial menu, dan wiring messenger. Dampak: startup sulit diubah tanpa risiko regresi.

---

## Yang paling menyulitkan perawatan & penambahan fitur

1. **BatchViewModel / SettingsViewModel / OutputExplorerViewModel** — semua fitur baru di area itu jatuh ke file yang sama, dan setiap perubahan menyentuh state UI, IO, dan proses sekaligus.
2. **Tidak ada batas layer** (K-1) — tidak ada tempat "yang benar" untuk meletakkan logika baru, jadi semuanya menumpuk di ViewModel.
3. **Exception tertelan** (K-3) — membuat setiap bug baru sulit dilacak balik ke penyebabnya.
4. **Concurrency tanpa batal** (C-1, C-2) — fitur baru yang menambah operasi async memperbesar area rawan tanpa proteksi.

## Yang tidak yakin

- Deadlock di S-5: polanya terlihat, tapi belum dialami.
- Bentrokan pendaftaran di S-1: berdasarkan perilaku standar `WeakReferenceMessenger`, belum dijalankan.
- Tidak seluruh 85k baris dibaca; temuan ViewModel/Views berasal dari ukuran file, struktur class, dan pola grep yang diperiksa langsung pada file yang dikutip.
