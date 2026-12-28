# Spec: island-customization

## Objective
Satukan pilihan user untuk tab, shortcut, pill, sumber tracking dan privasi dalam Settings Dynamic Island—pilih fitur yang diperlukan, matikan yang tidak. Berikan reset yang aman. Sukses berarti konfigurasi sederhana dan konsisten, tanpa editor bebas yang membingungkan.

## Fakta baseline
Settings Dynamic Island sudah menyimpan enabled/position/size/content/auto-hide/interaction/opacity. `IslandWidgets.SettingKey` menyimpan widget hidden IDs. Widget dan tab merupakan konfigurasi berbeda; belum ada konfigurasi shortcuts/pill sources.

## Scope
- Satu area “Kustomisasi” di Settings Dynamic Island dengan bagian Tab, Pintasan, Pill & tracking, Trello, Privasi.
- Toggle/picker berbasis katalog ID allowlist; tampilan langsung memperbarui Island. Tidak ada formula editor, binding path arbitrary, atau plugin user code.
- Persist pilihan lintas restart di DB settings; versioned serialization, default yang migratable, normalisasi data rusak, backup-free reset ke defaults.
- Reset bertahap: reset satu kategori atau reset semua opsi baru tanpa mereset posisi/opacity/lyrics/widget lama kecuali user memilih kategori itu secara eksplisit.
- Preview memakai DynamicIslandSurface yang sama dan synthetic data; tidak membaca detail pribadi selama preview.
- Feature source bisa opt-out kapan pun; jika off, berhenti subscribe/refresh data.

## Non-goals
Profil multipel (Kerja/Media), sync konfigurasi cloud, custom formulas, marketplace widgets, arbitrary URLs/commands, per-app privacy rules lanjutan.

## Tech and boundaries
Re-use `IDatabase`, `DynamicIslandService`, SettingsViewModel pattern, resource tokens dan existing preview. Prefer additive new settings keys and schema version. Persist stable IDs only. Never persist runtime objects or credentials in custom config.

## Commands and project structure
- Settings: `SettingsViewModel.DynamicIsland.cs`, `SettingsView.axaml`, `DynamicIslandService`, `DynamicIslandAppearance`, shared `DynamicIslandSurface` preview.
- Build: `dotnet build apps/bmachine/src/BMachine.UI/BMachine.UI.csproj -c Release -p:NuGetAudit=false`
- Tests: `dotnet test apps/bmachine/tests/BMachine.UI.RegressionTests/BMachine.UI.RegressionTests.csproj -c Release -p:NuGetAudit=false --filter "FullyQualifiedName~DynamicIsland"`

## Code style and testing strategy
Use the existing setting persistence/message pattern, typed catalog IDs and dynamic theme resources. Headless UI tests cover setting selection, reload, preview, reset, invalid data and keyboard/accessibility labels; full suite protects old Settings navigation.

## Boundaries
Always keep customization optional and resettable. Ask before cloud sync, new credentials, storage migration or package addition. Never silently enable a sensitive source or reset existing island settings when a new key is missing.

## Success criteria
- User mengatur tab, shortcut, pill source, dan privasi dari satu tempat; preview mencerminkan pilihan.
- Save/load/restart menghasilkan konfigurasi yang sama; reset kategori/all sesuai definisi tanpa merusak pengaturan lama.
- Unknown IDs/version/corrupt values fallback ke safe defaults tanpa crash atau menghapus fitur lama.
- Disabled source tidak mengumpulkan data atau polling; sensitive fields hidden by default.
- Accessibility labels dan keyboard navigation; layout tetap usable pada ukuran island Compact dan scaling Windows.
- Settings tests mencakup all controls, persistence, reset, migration, preview.

## Commands
Build plus focused settings/DynamicIsland tests; full regression suite; QA visual runtime di VM pada Compact/Normal/Large dan scaling 100/150%.

## Boundaries
Always allow user to turn features off and restore defaults. Ask before cross-device sync, new secrets, arbitrary command, or new package. No automatic Trello mutations.