# Spec: island-navigation

## Objective
Beri user kendali atas tab Dynamic Island yang tampil dan urutannya. Halaman yang dilepas dari baris tab harus tetap bisa dibuka lewat “Semua fitur”. Sasaran sukses: pengguna dapat menaruh halaman kerja yang sering dipakai di depan tanpa kehilangan akses halaman bawaan.

## Fakta baseline
`DynamicIslandSurface.axaml` menuliskan delapan tab tetap. `DynamicIslandSurface.axaml.cs` memiliki array `DailyPages` terpisah untuk wheel. `DynamicIslandViewModel.DailyTools.cs` menyimpan `DailyPage`. `IslandWidgets` sudah mendefinisikan 12 widget di lima halaman dan `DynamicIslandService` menyimpan hidden widget sebagai DB setting. Tidak ada persistensi urutan tab saat ini.

## Scope
- Pin/atur urutan halaman: Beranda (`""`), Meja (`desk`), File (`files`), Musik (`media`), Kalender (`calendar`), Catatan (`conversation`), Notifikasi (`notifs`), Pengaturan (`settings`).
- Tab yang tidak dipin tidak muncul sebagai tombol utama, namun selalu tercantum di daftar Semua fitur.
- Klik dan wheel berpindah berdasarkan daftar tab yang terlihat. Halaman aktif yang disembunyikan user berpindah ke tab tersedia terdekat secara deterministik.
- Pengaturan punya tombol pulihkan default. Pilihan lama/missing key dinormalisasi ke urutan default yang kompatibel.
- Minimum satu tab harus selalu dipin. Semua halaman tetap bisa dicapai.
- Visibilitas widget per halaman tetap terpisah dan backward-compatible.

## Non-goals
Shortcut eksternal, daftar Trello, pill statistik, profil multi-layout, drag/drop bebas di toolbar, dan penghapusan halaman.

## Tech and boundaries
Avalonia 11, C# 12/.NET 8, MVVM CommunityToolkit. Pakai key DB baru di `DynamicIslandAppearance`/`DynamicIslandService`, nilai terserialisasi terversi atau daftar ID tervalidasi. Jangan menyimpan nama halaman arbitrary; gunakan ID dikenal saja. XAML toolbar, navigasi wheel dan settings harus membaca satu sumber urutan.

## Commands and project structure
- UI: `apps/bmachine/src/BMachine.UI/Controls/DynamicIslandSurface.axaml(.cs)`; state/normalisasi: `ViewModels/DynamicIslandViewModel*.cs`; definitions/settings: `Services/DynamicIslandAppearance.cs`, `DynamicIslandService.cs`, `IslandWidgets.cs`.
- Tests: `apps/bmachine/tests/BMachine.UI.RegressionTests/DynamicIslandInteractionTests.cs` dan `DynamicIslandTests.cs`.
- Build: `dotnet build apps/bmachine/src/BMachine.UI/BMachine.UI.csproj -c Release -p:NuGetAudit=false`
- Focused: `dotnet test apps/bmachine/tests/BMachine.UI.RegressionTests/BMachine.UI.RegressionTests.csproj -c Release -p:NuGetAudit=false --filter "FullyQualifiedName~DynamicIsland"`
- Full: `dotnet test apps/bmachine/tests/BMachine.UI.RegressionTests/BMachine.UI.RegressionTests.csproj -c Release -p:NuGetAudit=false`

## Code style
Follow C# 12, CommunityToolkit.Mvvm partial view models, Avalonia `.axaml`, `Part_*` named controls, dynamic theme resources, Indonesian UI, test existing surface with `[AvaloniaFact]`. Keep known page IDs in one typed catalog; never derive routes from labels.

## Testing strategy
Unit tests for config parsing/serialization/defaults; Avalonia headless interaction tests for toolbar/wheel/launcher/layout; run full regression tests. Verify visual states on the real app in VM at Compact/Normal/Large and 100%/150% scaling before publish.

## Boundaries
Always preserve all eight pages and existing widget settings; validate IDs; use defaults for corrupted data. Ask before schema migration or adding dependencies. Never delete feature pages because hidden. No implementasi sampai modul ini punya plan sesudah spesifikasi disetujui.

## Open questions
None; tab cap and exact visual treatment are implementation choices constrained by no clutter and complete discoverability.

## Success criteria additions
- Add a criterion that the same normalized ordered tab IDs drive toolbar rendering, wheel navigation, active-page fallback, and launcher content; no duplicate hard-coded page arrays remain.
- Test migration and corruption against the existing hidden-widget setting to prove the new settings do not reset old widget preferences.

## Always / Ask / Never
- Always: keep IDs stable and preserve feature reachability.
- Ask first: change DB storage format or add dependency.
- Never: silently discard unknown page settings without a safe fallback.

## Commands listed above are full executable invocations, not aliases.

## Project paths are relative to mono root.

## No implementation before approved spec and plan.

## No commit or publish as part of this design phase.

## Final acceptance
An existing installation with no new tab setting behaves exactly as today until user customizes tabs.
## Success criteria
- Pengguna dapat pin/unpin dan mengurutkan delapan tab; pilihan bertahan setelah restart.
- Hidden page dapat dibuka dari Semua fitur, termasuk saat hanya satu tab pinned.
- Wheel mengikuti urutan yang sama dengan toolbar dan tidak terjebak halaman tersembunyi.
- Config kosong, rusak, duplikat, ID tak dikenal, atau version lama fallback tanpa crash; reset pulihkan defaults.
- Semua widget visibility dan pengaturan Dynamic Island lama tetap dipertahankan.
- Regression tests meliputi defaults, serialize/parse, migration/fallback, navigasi, wheel wraparound, active-hidden, one-pinned, dan reset.

## Commands
Build: `dotnet build apps/bmachine/src/BMachine.UI/BMachine.UI.csproj -c Release -p:NuGetAudit=false`
Focused tests: `dotnet test apps/bmachine/tests/BMachine.UI.RegressionTests/BMachine.UI.RegressionTests.csproj -c Release -p:NuGetAudit=false --filter "FullyQualifiedName~DynamicIsland"`
Full tests: same project without filter.

## Boundaries
Always preserve all eight pages and existing widget settings; validate IDs; use defaults for corrupted data. Ask before schema migration or adding dependencies. Never delete feature pages because hidden. No implementasi sampai modul ini punya plan sesudah spesifikasi disetujui.