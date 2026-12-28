# Spec: island-shortcuts

## Objective
Sediakan akses satu klik ke halaman kerja BMachine dan tampilan Trello yang user pilih. Sukses berarti aksi pintas membuka konteks yang benar tanpa user harus menelusuri beberapa halaman.

## Fakta baseline
`DashboardViewModel` menerima `NavigateToPageMessage` dan memiliki `ShowEmbeddedTrello(tabIndex)` untuk Editing/Revision/Late. `DynamicIslandService` memegang `DynamicIslandViewModel` tunggal, tetapi belum ada jembatan langsung dari Island ke navigasi dashboard/Trello. `DashboardViewModel` mengelola instance `UnifiedTrelloViewModel`.

## Scope
- Katalog pintasan tervalidasi ber-ID: halaman BMachine yang memang memiliki route, Trello Editing/Revision/Late, dan tautan ke halaman internal Island.
- User pin maksimal sejumlah kecil pintasan yang muat di toolbar/panel ringkas; tambahan ada di “Semua fitur”. Batas visual dan ukuran maksimum ditentukan saat implementasi, tidak boleh menambah scroll tak terduga ke toolbar.
- Klik pintasan meminta navigasi melalui kontrak/message yang ada atau kontrak baru yang terdokumentasi. Dashboard/Trello aktif menerima permintaan.
- Bila Dashboard belum aktif, default tidak mencuri fokus: tampilkan Dashboard secara non-activating bila platform mengizinkan. Jika non-activating show tidak andal, beri feedback yang bisa diklik user untuk membuka/activate; jangan paksa fokus.
- External URL hanya dibuka bila route memang didefinisikan sebagai URL dan user memilihnya. Shortcut Trello default membuka view Trello BMachine, bukan web.
- Klik hanya membuka view. Tidak menjalankan operasi script, move/delete/ACC, mengubah checklist atau mengirim pesan.

## Keputusan integrasi Trello
Shortcut Trello membuka tab target dan meminta refresh on-demand melalui `RequestRefresh` hanya jika belum ada refresh aktif dan data snapshot stale/unknown. Halaman Trello tetap pemilik autentikasi dan refresh; Island tidak membuat klien poll kedua. Tombol refresh eksplisit boleh meminta refresh yang sama.

## Non-goals
Macro builder, arbitrary command execution, script arguments, deep-link URL arbitrary, dan mutasi Trello.

## Tech and boundaries
Reuse Messenger/navigation contracts; hindari static locator baru dari UI ke DashboardViewModel. Simpan hanya stable IDs, bukan object VM, URL hasil API, atau token. Jika window/page target belum hidup, tampilkan feedback yang jelas dan jangan diam-diam gagal.

## Commands and project structure
- Integrasi: `DashboardViewModel`, `Messages/NavigateToPageMessage.cs`, `Messages/NavigateToNextTrelloViewMessage.cs`, `UnifiedTrelloViewModel`, `DynamicIslandService`, `DynamicIslandSurface.axaml(.cs)`.
- Build: `dotnet build apps/bmachine/src/BMachine.UI/BMachine.UI.csproj -c Release -p:NuGetAudit=false`
- Tests: `dotnet test apps/bmachine/tests/BMachine.UI.RegressionTests/BMachine.UI.RegressionTests.csproj -c Release -p:NuGetAudit=false --filter "FullyQualifiedName~DynamicIsland"`

## Code style and testing strategy
Use typed allowlisted route IDs and Messenger contracts; no arbitrary commands. Unit tests for route resolution and Avalonia headless interaction tests for every route, invalid IDs, dashboard inactive/active and no mutation. Runtime Windows test verifies focus behavior without sending physical input to the user's desktop.

## Boundaries
Always preserve current dashboard route behavior and avoid focus stealing. Ask before adding URL shortcuts or mutative actions. Never execute arbitrary script, change Trello or expose auth credentials.

## Success criteria
- User dapat memilih/mengurutkan pinned shortcuts; pilihan tersimpan dan invalid IDs diabaikan aman.
- Setiap shortcut berakhir di route yang benar; Trello tab index terverifikasi dengan tes.
- Shortcut saat Dashboard tertutup mempertahankan foreground/focus aplikasi lain; feedback aktivasi hanya terjadi melalui aksi eksplisit user.
- Refresh Trello tidak berjalan bila `IsRefreshing`, dan buka Island/Trello tidak menambah polling berkala saat tidak ada interaksi.
- Tidak ada aksi data mutatif yang terpicu dari shortcut MVP.
- Tes mencakup receiver aktif, receiver belum aktif, route invalid, config fallback, no-side-effect, dan perilaku fokus di Windows.

## Commands
Build dan tests sama dengan `island-navigation`; tambah tes navigasi Messenger/route yang terfokus.

## Boundaries
Selalu pakai route allowlist dan aksi read-only/open-only. Minta persetujuan user sebelum menambahkan command yang mengubah data atau menjalankan automation. Jangan membuka URL/kartu privat otomatis.