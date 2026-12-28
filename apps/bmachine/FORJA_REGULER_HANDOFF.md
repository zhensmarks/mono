# Forja Reguler coding handoff — t_b125dc5d

## Scope and ownership
Only apps/bmachine was edited. Existing dirty Rust and C# changes were retained. No commit, publish or Kanban closure. Full original OutputExplorerView/ViewModel/ExplorerWindow were not modified or removed. Sidebar now hosts ForjaRegulerView; EXPLORER ↗ launches original independent multi-tab Explorer. LOG/MASTER/DOC/TONE navigation and legacy Settings.Dash.Explorer visibility remain intact.

## Source read / exact behavior ported
Read Rust ui/batch.slint 1400–1816, main.rs RegulerScanState/search/display/apply_root and callbacks 21375–21787, batch.rs scan/month/marketing/PILIHAN/cache/predict_output/working_set/add_folder_named, mc_scan.rs kind and NOTE extraction, db.rs serialization/storage.

- Root must exist and contain direct DD WORD YYYY month directory; invalid/empty settings drafts restore prior root. Settings → Paths Browse or Enter/Save is the visible root configuration route. Retains Batch.FolderReguler.Active and Month keys.
- Read-only inventory: naturally ordered months, month → school or month → marketing/category → school; a folder with direct files or DOC/MENTAHAN*/PILIHAN/typo children is itself school. NOTE.txt MARKETING:/Marketing: overrides parent marketing.
- Search initially empty, trimmed lower-case query over school/marketing/kind/NOTE codes with field separator; 120ms debounce; month filter remains applicable, query/month/refresh reset selected row. Virtualizing ListBox, compact 28px rows; only school cell double-tap opens school, ordinary selection only highlights.
- Kind detection and TIPE/WSD/MSK/b ersama NOTE code search ported. School opening resolves closest PILIHAN name (Levenshtein <=2), .lnk resolution reuses existing C# shortcut resolver, falls back to school itself. PredictOutput handles typo PILIHAN and month-inclusive relative output.
- BATCH owns one Regular VM; sidebar and BATCH initial list bind same instance. Opening sets actual BatchVM.SourceFolders and SelectedBatchItem, reuses existing source/output trees/watchers/script processing. BATCH AddFolders feeds Regular session workspace. DAFTAR clears source only, not files. KELOLA opens most recent session school; working set prepend/path-dedup/max20, remove affects list only, no persisted history. Tree selections bind shared Batch.SelectedBatchItem.
- Inventory cache separate CSharp cache key; startup cache plus changed/removed-month fingerprint diff/merge, force refresh full scan. No external Rust database opened or written.

## Explicit omissions / limitations
Not full Rust feature parity: no output-root .lnk periodic sync into working-set dropdown, no periodic inventory polling, no TUGAS/LEPAS controls, no master PSD matching/enrichment, no per-extension recursive file-count cache. Existing BATCH scripts/manage operations remain available in center BATCH view, not replicated as action bars in narrow sidebar tree. Cache format is C#-specific, not an import of Rust RegulerCache. Startup month-mtime strategy inherits Rust limitation that deep changes may require full Refresh.

Month cells intentionally elide; tooltip exposes full month. At 180px school text has little space. Automated layout tests cover 180/280/600; real screenshot captured at sidebar width430. Real Settings screen and school double-tap/manage UI not visually verified: computer_use double_click wrapper refused unexpected button argument. Shared workspace behavior is covered automatically.

## Verification
Initial sidebar regression observed failing before replacement. Final full run:
`dotnet test tests/BMachine.UI.RegressionTests -v quiet -p:WarningLevel=0 --logger 'trx;LogFileName=forja-full.trx'`: 318 passed, 0 failed, 0 skipped.
`dotnet build src/BMachine.App/BMachine.App.csproj -c Release -p:SelfContained=false -p:OutputPath='C:/Users/bengs/AppData/Local/hermes/cache/scratch/forja-build-final/' -p:WarningLevel=0 -v quiet`: succeeded, 0 errors, 3 existing AVLN3001 constructor warnings.
Default Release output failed because pre-existing BMachine.App PID18268 locked UI.dll; did not kill that instance. Used isolated OutputPath instead.
TargetPath read from msbuild: C:/Users/bengs/AppData/Local/hermes/cache/scratch/forja-build-final/BMachine.App.dll.

## Actual executable evidence
BMACHINE_APPDATA_ROOT=C:/Users/bengs/AppData/Local/hermes/cache/scratch/forja-evidence/appdata; DB is under appdata/BMachine, fixture root is forja-evidence/FIXTURE-regular. Verified final screenshot process PID34764 HWND727942 executable forja-build-final/BMachine.App.exe; closed only own test instances after capture.
- Final changed sidebar search results, eight real fixture school directories: C:/Users/bengs/AppData/Local/hermes/cache/images/computer_use_09a24e718df14d299d58ca3d57c44cb7.png (vision inspected).
- Original Explorer opened by actual sidebar EXPLORER button from earlier same implementation build, PID4792 HWND11933538: C:/Users/bengs/AppData/Local/hermes/cache/images/computer_use_2c44658fed5647cb98db0944489204d4.png. Local Output intentionally unset in isolated fixture, so window shows its original settings-needed state.
- Last two source edits after final screenshot only correct same-root settings notification and remove redundant self-notification; tests/build rerun successfully, UI XAML unchanged.

## Files authored
New: Services/ForjaRegulerInventory.cs, Services/ForjaRegulerCache.cs, ViewModels/ForjaRegulerViewModel.cs, ViewModels/BatchViewModel.Forja.cs, Views/ForjaRegulerView.axaml(.cs), tests/BMachine.UI.RegressionTests/ForjaRegulerTests.cs.
Modified: ViewModels/BatchViewModel.cs, ViewModels/PathSettingsViewModel.cs, Views/PathSettingsView.axaml, Views/LogPanelSidebar.axaml, Views/DashboardView.axaml. Last two already dirty; patches preserve existing changes.
