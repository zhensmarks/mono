# Spec: island-trello

## Objective
Beri glanceable read-only ringkasan Trello yang membantu user memilih tindakan berikutnya, lalu satu klik membuka daftar/kartu yang sama di BMachine. Sukses berarti kartu tertunda/due/checklist terlihat tanpa membuat pulau memuat semua detail board.

## Fakta baseline
BMachine punya `TrelloRequestSecurity`, token/api-key di secure credential store, `BaseTrelloListViewModel`, `UnifiedTrelloViewModel`, dan daftar Editing/Revision/Late. `TrelloCard` berisi Name, DueDate/IsOverdue, ChecklistCompleted/Total, ChecklistProgressText. Daftar Editing memakai refresh 60 detik ketika aktif. Dynamic Island belum terintegrasi langsung dengan Trello.

## Scope
- Ringkasan aggregate per daftar terpilih: count kartu perlu perhatian (due/overdue sesuai model yang ada) dan/atau checklist count. User memilih daftar/status yang diikuti.
- Daftar compact opsional menampilkan paling banyak beberapa kartu yang user setujui; judul kartu privat default tersembunyi. Klik ringkasan membuka Unified Trello ke Editing/Revision/Late. Detail kartu hanya setelah pilihan user.
- Data read-only. Reuse authenticated Trello client/configuration existing; jangan menyimpan atau memindahkan token ke Island settings.
- Tidak ada polling Island berkala. Saat user membuka tab Trello Island atau menekan Refresh, minta `RequestRefresh` ke VM Trello hanya jika belum `IsRefreshing` dan snapshot tidak tersedia/stale; piggyback refresh/listener yang telah berjalan jika masih segar.
- Saat startup BMachine membuka Island, itu sendiri tidak memicu request Trello; data baru diminta pada navigasi user ke tampilan Trello/Island atau klik Refresh.
- Refresh Island harus memakai daftar VM Trello yang sama. Jangan membuat klien API atau timer refresh kedua.

## Keputusan pemicu refresh
Snapshot Trello diberi waktu terakhir berhasil diperbarui (atau memanfaatkan timestamp existing bila tersedia). Default freshness yang dipakai implementer adalah 60 detik, mengikuti auto-refresh daftar Editing saat aktif. Saat offline/refresh gagal, pertahankan snapshot terakhir dengan label Offline/Stale; jangan tampilkan sebagai data terkini. Tombol refresh eksplisit dapat meminta refresh segera, tetapi tetap dedupe bila request sedang berjalan.

## Success criteria tambahan
- Navigasi ke tab Trello Island hanya memicu paling banyak satu refresh on-demand ketika snapshot stale/unknown; masuk/keluar tab tidak menciptakan timer.
- Refresh eksplisit saat request berjalan tidak memulai request bersamaan.
- Stale/offline state menampilkan timestamp atau label yang jelas tanpa menghapus data terakhir.
- Jelas menampilkan offline, belum dikonfigurasi, loading, dan umur snapshot; stale data tidak dianggap live.

## Non-goals
Checklist toggle, comment, move, ACC, create/delete card, perubahan board, Trello token onboarding baru, API integration second client.

## Tech and boundaries
Adapter ke UnifiedTrello/BaseTrelloList state dengan stable IDs. Batasi response fields untuk UI; jangan masukkan desc, attachment URL, member details atau konten lain yang tak diperlukan. Requests menggunakan HTTPS klien yang sudah ada dan tidak membawa credential ke host lain.

## Commands and project structure
- Existing integration: `TrelloRequestSecurity`, `BaseTrelloListViewModel`, `UnifiedTrelloViewModel`, `EditingCardListViewModel`, `RevisionCardListViewModel`, `LateCardListViewModel`, `TrelloCard`.
- Build: `dotnet build apps/bmachine/src/BMachine.UI/BMachine.UI.csproj -c Release -p:NuGetAudit=false`
- Tests: `dotnet test apps/bmachine/tests/BMachine.UI.RegressionTests/BMachine.UI.RegressionTests.csproj -c Release -p:NuGetAudit=false --filter "FullyQualifiedName~DynamicIsland"`

## Code style and testing strategy
Reuse existing DB/auth and VM commands; typed summary model, no duplicate API client. Mock service/response tests for configured, unconfigured, stale, offline and refreshing states. Never call live user board from tests. Runtime QA uses an authorized session only after user is present/consents; no mutation endpoints.

## Boundaries
Always read-only and preserve last good snapshot with stale/offline label. Ask before adding any Trello write or exposing card titles by default. Never copy secrets to Island config or log.

## Success criteria
- Koneksi Trello tidak diset tidak menyebabkan exception atau network request; user melihat instruksi ke Settings.
- Saat terhubung, counts sama dengan source list dan status refresh/offline terwakili.
- Klik buka tab Trello yang tepat tanpa mutasi data.
- Tidak ada request berkala tambahan saat halaman Trello tidak aktif; manual refresh tidak overlap.
- Test mock API/service cover empty, offline, stale, lists, due date, checklist aggregation, and no-mutating methods called.

## Commands
Build/test UI focused + Trello unit tests; integration use mock responses only, tidak mengakses board asli.

## Boundaries
MVP read-only. Sebelum aksi write apa pun, minta keputusan user dan tetapkan confirmation/feedback. Jangan menampilkan detail kartu sensitif tanpa opt-in.