# Forja BATCH correction — t_9b5aeafc

## Delivered
- BATCH initial surface is restored drag/drop workspace, not Reguler inventory. Output school selector is an independent full-width toolbar row above the unchanged split source/output trees; script footer moved to its own bottom row.
- Sidebar remains discovery/search/month/table only: no KELOLA button, no duplicate manage trees, no FORJA REGULER heading, no labelled Explorer row, no duplicate footer status. Refresh reuses canonical docTool/IconRefresh; global input density untouched. Original Explorer classes remain unchanged; New Window action is in search/month toolbar context menu.
- Reguler open uses shared BatchVM.AddFolders and watchers/selection/script state; activation event switches Dashboard to BATCH. Drag PILIHIN and other Levenshtein<=2 variants now use school-relative output prediction too.
- New output shortcut working-set sync snapshots direct output-root .lnk files, validates absolute existing directory targets, orders creation UTC then natural name, dedups paths and caps 20. Refresh on startup, toolbar Refresh and dropdown opening. Session manual entries remain. Selection restored by path (safer than Rust name identity for duplicate school names). Complete scan errors retain prior working set and active trees, with WorkspaceNotice.
- Dropdown switching resolves folder or PILIHAN/typo child .lnk to actual source, retains actual shortcut target as output (avoids mirrored source/output or re-predicting a wrong output path), and uses existing source/output roots. No disk deletion or output recreation in refresh/select. COM shortcut resolver avoids spawning cscript on each dropdown scan and does not interpolate paths into scripts.

## Files changed by this worker (all under apps/bmachine)
- src/BMachine.UI/ViewModels/BatchViewModel.cs (typo matching + output-path fallback/startup refresh)
- src/BMachine.UI/ViewModels/BatchViewModel.Forja.cs
- src/BMachine.UI/ViewModels/ForjaRegulerViewModel.cs
- NEW src/BMachine.UI/ViewModels/ForjaRegulerViewModel.Workspace.cs
- src/BMachine.UI/ViewModels/DashboardViewModel.cs (activation event)
- src/BMachine.UI/Views/DashboardView.axaml and .cs
- src/BMachine.UI/Views/ForjaRegulerView.axaml
- NEW tests/BMachine.UI.RegressionTests/ForjaBatchWorkspaceTests.cs
- tests/BMachine.UI.RegressionTests/ForjaRegulerTests.cs (Explorer action moved to context menu)
- NEW this handoff.
All pre-existing dirty edits preserved; Rust read-only; no commit/publish; Kanban not touched/closed.

## Verification
Final all-headless regression run: 321 passed, 0 failed, 0 skipped. TRX: tests/BMachine.UI.RegressionTests/TestResults/forja-correction-headless-final.trx.
One prior full run had unrelated GranularUpdateTests.OnlyChangedFilesAreCopied_AndAtomicComponentCopiesWholeFolder fail; isolated 4-test rerun passed and full suite rerun then passed. No unrelated test/implementation altered.
Release build succeeded, 0 errors and 3 existing AVLN3001 warnings. OutputPath: C:/Users/bengs/AppData/Local/hermes/cache/scratch/forja-correction-build/. msbuild resolved TargetPath to BMachine.App.dll in that directory.
Tests cover two actual Windows .lnk output schools with creation ordering, switching real source/output, source PILIHIN .lnk, selected-path preservation, failed root retains state, shortcut deletion removes list only, typo drag parity, no BATCH inventory, separate selector row, minimal sidebar/no KELOLA/heading/trees, original Explorer headless independent window. Existing sidebar headless layout tests cover 180/280/600 widths.

## Evidence / limitations / deviations
Latest user directive superseded all desktop screenshots with HEADLESS ONLY. Desktop interactions and own isolated GUI tests were stopped immediately; only owned test process was terminated, daily BMachine untouched. No final GUI/screen screenshot claimed or delivered. Earlier exploratory screenshots are stale and are NOT final evidence. No offscreen render artifact generated.
No Photoshop/master scripts executed against real work. Existing script pipeline reused, but automated tests do not establish external Photoshop execution.
Not full Rust parity: no periodic shortcut polling (refresh on open/manual/startup only), periodic inventory poll, TUGAS/LEPAS, PSD enrichment or recursive count cache. Original Explorer action moved to sidebar toolbar context menu rather than folder tab itself. Actual daily UI and final narrow BATCH split-tree rendering not visually verified; sidebar narrow layout headless tests pass. Final all-headless suite/build, not full parity or publish, is the outcome.
