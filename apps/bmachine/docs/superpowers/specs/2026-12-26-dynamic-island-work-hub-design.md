# Design: Dynamic Island Work Hub

## Intent
Ubah Dynamic Island BMachine menjadi pusat akses kerja yang ringkas: user memilih tab, shortcut, indikator, sumber data, dan detail privasi yang benar-benar dipakai. Island harus mempercepat navigasi/tracking tanpa menjadi dashboard padat atau mengungkap data kerja ke orang sekitar.

## Why / user
User ingin melacak pekerjaan sekilas, langsung menuju fitur BMachine/Trello, dan punya interaksi cepat. Preferensi berdiri di atas user: fitur bisa dipilih, disembunyikan, diurutkan, dan dikembalikan ke default.

## Outcomes
- Pekerjaan umum dapat dibuka dalam satu interaksi.
- Status proses/progres dan metrik yang dipilih terlihat tanpa membuka panel penuh.
- Tab dan isi pill dapat dikustomisasi; semua fitur lama tetap terjangkau.
- Trello ringkasan awal read-only, refresh transparan, tidak ada aksi tulis tersembunyi.
- Konfigurasi pulih aman dari data hilang/rusak; sumber yang dimatikan tidak dipoll/dikumpulkan.

## Capability map and build order
Lihat `2026-12-26-dynamic-island-work-hub-map.md`.
1. `island-navigation`
2. `island-shortcuts`
3. `island-tracking`
4. `island-trello`
5. `island-customization`

Setiap modul memberi pilihan lokalnya agar user bisa mengendalikan fitur segera; modul terakhir menyatukan Settings, privasi, migrasi, reset, dan preview.

## User experience
### Navigation
Delapan tab tetap didukung. User pin dan mengurutkan tab yang sering dipakai; sisanya tetap tersedia di “Semua fitur”. Wheel mengikuti urutan pin. Minimal satu tab pin. Widget visibility tetap terpisah dari page visibility.

### Shortcuts
Katalog allowlist ke route BMachine/Trello. User pin jumlah kecil shortcut yang muat; sisanya di launcher. Shortcut hanya membuka/navigasi. Default jika Dashboard belum aktif: jangan mencuri fokus; platform boleh non-activating show, bila tidak andal beri tombol eksplisit untuk membuka. Shortcut Trello membuka tab internal yang diminta.

### Tracking / pill
Slot utama memperlihatkan Task Monitor: active task/progress/status, tap membuka monitor. Sumber metrik yang dapat dipilih mencakup Dashboard stats yang sudah didukung, Mantra Data (cocok/review/ganda/belum), dan Robot batch read-only. Angka harus punya label, freshness, status unavailable/empty yang berbeda. Default tidak menampilkan nama file, path, isi clipboard, nama kartu/klien/siswa. Mutating actions/cancel tidak ada di MVP.

### Trello
User memilih Editing/Revision/Late. Island membaca summary dari instance VM Trello yang sama. Read-only. Startup Island tidak memanggil jaringan. Ketika user membuka tab Trello Island atau menekan Refresh, request on-demand jika data unknown/stale dan tidak ada refresh berjalan. Freshness awal 60 detik; tidak membuat timer/client kedua. Offline/error mempertahankan snapshot terakhir dengan tanda Offline/Stale. Klik membuka view internal BMachine.

### Customization
Settings Dynamic Island menyatukan Tab, Shortcut, Pill & tracking, Trello, Privasi. Katalog pilihan, bukan rumus/binding/code editor. Reset per kategori atau all untuk pilihan baru; jangan mengubah setting lama seperti posisi/opacity/lyrics/widget saat reset kecuali user memilih kategori itu.

## Architecture direction
- Stable allowlisted IDs; user settings hanya berisi IDs + ordering + supported flags, bukan runtime objects, secrets, arbitrary binding paths, URL bebas, atau code.
- Satu normalized page-order source drives toolbar, wheel, active-page fallback, and launcher; tidak ada array page ganda.
- Runtime tracking uses typed immutable snapshots and event/update-on-change from feature owner VM; lifecycle subscriptions follow window/source enabled state. No global polling.
- Trello remains owned by existing `UnifiedTrelloViewModel`/list VMs, secure credentials and HTTP client. Island asks existing owner to refresh; no duplicate API client, request scheduler or token storage.
- Existing eight pages and widget hidden IDs remain backward compatible. Missing new keys mean current/default behavior; invalid values are safely normalized.
- Avalonia 11/.NET 8/MVVM CommunityToolkit. Use existing theme resources and shared surface preview. No new package, backend service, or DB table required; additive string settings keys through current `IDatabase`.

## Data/privacy policy
- Data minimization: aggregate counts/progress by default.
- Card titles and identifying task details are opt-in and off by default; no file/clipboard content in pill default.
- Credentials remain in platform secure credential store. No secrets/details in debug logs or Island settings.
- Trello MVP is read-only. Never invoke write methods (checklist, move, comment, ACC, create/delete).
- Disabled source does no refresh/subscription; stale snapshots are marked stale and never misrepresented as live.

## Non-goals
- Remove original tabs/features.
- Free-form formula/query/binding editor, custom scripts, arbitrary commands/URLs.
- Trello write actions or background poller.
- Cloud sync/multi-profile presets, marketplace/plugin widgets, replacing Dashboard or Trello.
- New network backend, telemetry, notification noise, or package dependency.

## Technical boundaries and key files
- Dynamic Island: `src/BMachine.UI/Controls/DynamicIslandSurface.axaml(.cs)`, `ViewModels/DynamicIslandViewModel*.cs`, `Services/DynamicIslandService.cs`, `DynamicIslandAppearance.cs`, `IslandWidgets.cs`.
- Navigation owners: `DashboardViewModel.cs`, `Messages/NavigateToPageMessage.cs`, `UnifiedTrelloViewModel.cs`, `BaseTrelloListViewModel.cs`.
- Tracking owners: `TaskMonitorViewModel.cs` nested/associated with Dashboard, `MantraDataViewModel*.cs`, existing `DynamicIslandService.UpdateStats/UpdateProcess`.
- Settings: `SettingsViewModel.DynamicIsland.cs`, `SettingsView.axaml`.
- Tests: `tests/BMachine.UI.RegressionTests/DynamicIslandInteractionTests.cs`, `DynamicIslandTests.cs`, `DynamicIslandDailyToolsTests.cs`; add focused adapter tests there or a dedicated UI test file.

No new constructor service locator or duplicate route state. Define message/snapshot contracts before parallel implementation slices. Keep UI labels Indonesian and `Part_*` automation names stable.

## Success criteria
1. User can pin/unpin/reorder all eight tabs, use “Semua fitur”, and preserve access to every page; wheel, toolbar, and launcher share one ordering.
2. User can pin/open BMachine/Trello shortcuts with no accidental data mutation and no focus stealing by default.
3. Task Monitor and selected aggregate metrics reflect source truth and freshness; empty/unavailable/stale states are clear; disabled data sources do no work.
4. User can select pill source(s), hide them, opt into safe details and reset; old settings are preserved.
5. Trello summary uses the existing authenticated VM/client, on-demand refresh only, no duplicate polling, no writes, and open goes to correct internal tab.
6. Existing widget visibility, media/lyrics, focus, calendar, settings and all page behavior regressions pass.
7. Avalonia focused tests, full regression suite, UI runtime QA in VM at Compact/Normal/Large and 100%/150% DPI pass.
8. LAN update-server publish and exact external manifest/executable hash verification complete; no direct replacement of the user's daily installation.

## Testing strategy
- Unit: config serialization/defaults/migration, catalog route IDs, snapshot mapping/freshness.
- Headless Avalonia: tab ordering/launcher/wheel, settings persistence/reset, pill empty/live/stale states, route dispatch, no side effects.
- Trello tests use fake services/responses, never user's live board or token.
- Full `BMachine.UI.RegressionTests` suite.
- VM runtime/UI screenshot in safe background capture; never use user's physical mouse/keyboard.
- Build, focused tests and end-to-end/VM QA between slices; publish only after all acceptance criteria.

## Commands
```bash
cd '/d/#DATA ABENG/#PROJECT/mono'
dotnet build apps/bmachine/src/BMachine.UI/BMachine.UI.csproj -c Release -p:NuGetAudit=false
dotnet test apps/bmachine/tests/BMachine.UI.RegressionTests/BMachine.UI.RegressionTests.csproj -c Release -p:NuGetAudit=false --filter "FullyQualifiedName~DynamicIsland"
dotnet test apps/bmachine/tests/BMachine.UI.RegressionTests/BMachine.UI.RegressionTests.csproj -c Release -p:NuGetAudit=false
```

After code changes, also follow app `AGENTS.md` runtime requirement: new dev-run in VM using daily DB (do not set `BMACHINE_APPDATA_ROOT`), capture screenshot without physical user input, stop only dev PID. Publish to LAN update server using `mono-publish-guard`, notes file required; do not directly replace daily instance.

## Always / Ask / Never
- Always: preserve existing features/settings, stable known IDs, user control, aggregate-first privacy, event-driven updates, localized Indonesian UI, build/test/runtime/publish verification.
- Ask first: any Trello write action, arbitrary script/command, exposing private details by default, new external service/secret/package, DB schema migration, or direct daily-app replacement.
- Never: leak Trello credentials; poll aggressively; fabricate counts; silently trigger business actions; delete hidden pages; steal focus by default; read personal files/boards just to make preview data.

## Assumptions resolved as implementation calls
- Pinned tab minimum = 1; all others stay in All Features.
- Tab IDs are current stable page keys.
- Default pill priority when no custom source: current existing playback/idle state; tracking is opt-in.
- Trello snapshot stale at 60 seconds; one refresh at most; user navigation/refresh is trigger.
- Shortcut focus behavior defaults non-activating; if OS/Avalonia can't reliably do it, defer activation to explicit user click.
- Card titles and identifying detail hidden by default.
- Each module introduces its own minimal controls; final module consolidates customization.

## Open questions
None blocking. Implementer may choose exact small visual layout and allowed pinned-count cap while satisfying no-clutter and accessibility criteria.

## Approval
Capability map/module order and the full direction were accepted by user (2026-12-26). This document is ready for final user review before planning/implementation; no code has been changed by this spec work.