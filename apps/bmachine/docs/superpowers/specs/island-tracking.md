# Spec: island-tracking

## Objective
Tampilkan sinyal kerja yang ringkas dan berguna pada pill, dipilih user: aktivitas/progres Task Monitor dan metrik BMachine yang sumber serta artinya jelas. Sukses berarti user dapat mengetahui “sedang jalan apa/perlu perhatian apa” sekilas lalu membuka detail.

## Fakta baseline
`TaskMonitorViewModel.ActiveTasks` berisi `MonitorTask` dengan `Title`, `KindLabel`, `Status`, `Progress`, `IsIndeterminate`, `IsRunning`, `CanCancel`. Dashboard membuat TaskMonitor dan menerima perubahan proses/progress. `DynamicIslandService` telah menerima `ProcessStatusMessage`, `UpdateProcess`, dan Dashboard stats `StatEditing`, `StatRevision`, `StatLate`, `StatPoints`. `MantraDataViewModel` memiliki `TotalRows`, `IsLoading`, `MatchedPhotosCount`, `CocokCount`, `ReviewCount`, `GandaCount`, `BelumCount`; Robot punya summary/status/batch. Island belum menerima state lengkap dari VM tersebut.

## Scope
- Pill status pertama dari Task Monitor: active task count, label aman/singkat, progress indeterminate/determinate, status selesai/gagal singkat. Tap membuka Task Monitor/log panel yang sesuai.
- Metrik opt-in dari katalog allowlist, awal: Dashboard stats yang sudah didukung; Mantra Data photo-match aggregate counts; Robot batch summary (read-only). User memilih 1 slot utama dan opsional sekunder; format selalu berlabel, tidak ada angka tanpa konteks.
- Snapshot/event push dari owner VM ke adapter Island. Tidak polling modul secara global. Stale/unavailable/disabled state dibedakan; data tidak dianggap nol jika belum tersedia.
- Tidak menampilkan nama file, path, nama klien/siswa, isi clipboard, atau judul tugas spesifik secara default. User boleh opt-in ke detail aman yang sudah disetujui.
- Aksi di pill terbatas ke buka detail/halaman; cancel task dan action lain tidak masuk MVP.

## Non-goals
Ekspresi/rumus bebas, dashboard mini semua modul, notifikasi bunyi, atau command/proses baru.

## Tech and boundaries
Kontrak data UI internal harus immutable snapshot berisi ID sumber, label, value ringkas, freshness/availability dan optional progress. Jangan biarkan DynamicIslandViewModel memegang semua feature VM atau query database berulang. Owner mengirim hanya saat state berubah; subscribe/unsubscribe mengikuti lifecycle Island/fitur. Hindari nama/isi data sensitif dalam log.

## Commands and project structure
- Sources: `DashboardViewModel.TaskMonitor`, `TaskMonitorViewModel`, `MantraDataViewModel`, `MantraDataViewModel.Robot.cs`, `DynamicIslandService`, and Dynamic Island view model/surface.
- Build: `dotnet build apps/bmachine/src/BMachine.UI/BMachine.UI.csproj -c Release -p:NuGetAudit=false`
- Tests: `dotnet test apps/bmachine/tests/BMachine.UI.RegressionTests/BMachine.UI.RegressionTests.csproj -c Release -p:NuGetAudit=false --filter "FullyQualifiedName~DynamicIsland"`

## Code style and testing strategy
Use immutable typed snapshots, update-on-change, source-owned lifecycle. Unit-test mapping/formatting and fake snapshot event flows; Avalonia test the pill, unavailable/stale states and tap navigation. Performance check confirms disabled sources do no work and no frequent polling/allocation loop is introduced.

## Boundaries
Always label metrics and freshness. Ask before displaying any identifying work detail or adding cancellation/write actions. Never infer unavailable data as zero or collect disabled source data.

## Success criteria
- Task Monitor progress/status tampil dengan benar dari event nyata; deterministic tests gunakan fake task states tanpa menjalankan kerja nyata.
- Saat tidak ada task, source disabled, atau source stale, pill punya empty/unavailable state berlabel, tidak menampilkan nilai lama seolah live.
- Metrik yang dipilih bertahan restart; angka sama dengan source VM; update didorong berdasarkan perubahan.
- User bisa mematikan setiap source dan kembali ke default; detail sensitif tidak muncul tanpa opt-in.
- Tidak ada high-frequency polling/per-tick allocations; profiler/test instrumentation memverifikasi update hanya pada perubahan state.

## Commands
Build/test DynamicIsland focused, full suite, dan deterministic unit/integration tests adapter snapshots.

## Boundaries
User memilih sumber/privasi. Selalu buka detail sebelum aksi destruktif. Jangan inferensikan total task dari proses flag saat ini bila detail Task Monitor tersedia; pastikan source benar-benar sama.