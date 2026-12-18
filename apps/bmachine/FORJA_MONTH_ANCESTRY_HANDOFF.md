# Coding handoff — t_e7fe6878 (blank BULAN/MARKETING in Folder Reguler table)

## Root cause (exact code that produced the screenshot)
1. `src/BMachine.UI/ViewModels/ForjaRegulerViewModel.cs` `Filter()` — session fallback deliberately erased metadata:
   `result = WorkingSet.Where(...).DistinctBy(...).Select(r => r with { Bulan = "", Marketing = "" }).ToList();`
   It fires whenever the trigram index has no hit (`result.Count == 0`) — i.e. scan still pending, fresh start, or a cache that cannot answer. Month cell empty, `MarketingLabel` renders `–`. That is the reported "month empty / marketing dash" row.
   Same code lives in `src/BMachine.UI/ViewModels/ForjaRegulerViewModel.cs:121-129` region (now replaced).
2. Session/working-set rows were built with no metadata and nothing derived it from the path:
   - `ForjaRegulerViewModel.SynchronizeBatchSource`: `new ForjaSchoolRow("", "", name, root.SourcePath)`
   - `ForjaRegulerViewModel.Workspace.ReadOutputShortcuts`: `new ForjaSchoolRow("", "", stem, full)`
3. Cache path never repaired metadata: `InitializeAsync` used `_inventory = cache.Rows` verbatim. Rows written by earlier builds carry `Marketing = ""` (old NOTE-only rule) while the month fingerprint is unchanged, so incremental startup skipped the month forever. No migration existed.
4. `Filter()` cleared/refilled `Rows` without serialization; the 120 ms debounce thread and scan completions could interleave and duplicate/half-clear the table.

## Fix (root-relative ancestry, pure string math, no storage in query)
- `Services/ForjaRegulerInventory.cs:89-136` — new `Segments`, `IsSchoolInternal`, `Ancestry(root, path)`, `MergeSession(session, inventory, root)`.
  - Boundary-safe, Windows case-insensitive segment compare; UNC (`\\server\share\…`) and `/` separators handled; no `Path.GetFullPath`/`Directory.*` call.
  - `Ancestry` requires the first relative segment to be a month folder (`IsMonthFolder`), drops trailing school-internal segments (`DOC`, `MENTAHAN*`, `PILIHAN*`, PILIHIN/PLIHIN typos) so a chosen PILIHAN resolves to its school, then returns `Bulan`=full month folder name, `Marketing`=parent folder (empty for month→school), `Sekolah`.
  - Outside the root / root itself / unknown first folder → `null`; callers then leave month+marketing empty (nothing fabricated).
  - `MergeSession`: inventory row wins outright; otherwise only missing month/marketing are filled from the path, so non-empty NOTE-derived marketing stays authoritative.
- `Services/ForjaRegulerInventory.cs:13-21` — `ForjaSchoolRow.BulanLabel` (+`MonthLabel`): strips only a two-digit academic ordinal (`06 DESEMBER 2026` → `DESEMBER 2026`). `Bulan` still holds the full folder name, which stays the month-selection identity (`Months`, `SelectedMonth`, `Batch.FolderReguler.Month`).
- `ViewModels/ForjaRegulerViewModel.cs:128` — fallback now maps session rows through `EnrichSession` (inventory→path) and applies the month filter on the derived month; the `Bulan = "", Marketing = ""` wipe is gone.
- `ViewModels/ForjaRegulerViewModel.cs:149-159` — `SetInventory` publishes list + `_inventoryByPath` together; `EnrichSession` is the single merge entry point.
- `ViewModels/ForjaRegulerViewModel.Workspace.cs:32` and `ForjaRegulerViewModel.cs:281,300` — shortcut/AddFolders/OpenSchool working-set rows get ancestry too.
- `Services/ForjaRegulerCache.cs:14-42` — `Migrate(root, months, rows)`: re-derives empty/wrong month and empty marketing from the path, drops rows that cannot be placed in a known month, returns `Complete=false`. VM then refuses that cache (`_cache = null`) so it is rescanned instead of trusted (`ForjaRegulerViewModel.cs:69-76`). Cache format is unchanged, so `Version` stays 2 — no bump needed; distrust is per-cache, not per-version.
- `Services/ForjaRegulerCache.Refresh` also skips blank-`Bulan` rows.
- `ViewModels/ForjaRegulerViewModel.cs:133-145` — `_rowsGate` lock around the `Rows` clear/refill (debounce vs scan race).
- `Services/ForjaRegulerInventory.cs` `Row()` NOTE read now tolerates `DirectoryNotFoundException`/`UnauthorizedAccessException` (a school deleted mid-scan no longer aborts the month); 1 MiB guard unchanged.
- `Views/ForjaRegulerView.axaml:42` — one binding change, `Text="{Binding BulanLabel}"`, tooltip keeps full `Bulan`. No other layout/doc edits.

## Real-path evidence (read-only, bounded, no writes)
Root literal `\\delapanmataair\Editor 5\2. REGULER\#PROJECT SEKOLAH\2026-2027`:
- 11 month folders, natural order, incl. `06 DESEMBER 2026`.
- `06 DESEMBER 2026` → marketing folders incl. `BEKASI (HALED)`.
- `BEKASI (HALED)\9_TKIT INSAN MULIA` → `DOC`, `MENTAHAN`, `PILIHAN`, `#OKE ABENG.lnk` (no NOTE.txt ⇒ marketing must come from the parent folder, which is the rule implemented).
Only directory listings were issued; nothing under the share was created, modified or deleted.

## Tests (new file, 8 cases)
`tests/BMachine.UI.RegressionTests/ForjaMonthAncestryTests.cs`
- exact literal UNC extraction (`\\delapanmataair\…\06 DESEMBER 2026\BEKASI (HALED)\9_TKIT INSAN MULIA` → `06 DESEMBER 2026` / `BEKASI (HALED)` / `9_TKIT INSAN MULIA`, label `DESEMBER 2026`), case/UNC/forward-slash/trailing-separator variants, single-digit month not stripped — pure strings, path never exists on disk.
- PILIHAN/PILIHIN/PLIHIN/DOC/MENTAHAN normalization to the school; outside-root, root-prefix lookalike, unknown first folder → `null` (no fabrication).
- merge precedence: inventory beats session; NOTE marketing preserved; unknown path stays empty.
- local fixture: parent-folder marketing, empty `Marketing:` NOTE keeps parent, `MARKETING: NUNUY` overrides.
- session shortcut row while `ScanMonthAsync` is still pending → month+marketing shown (month filter included), then the real inventory row replaces it after completion.
- cache with blank month+marketing is repaired from the path with zero extra scanner calls (search = no I/O); root switch keeps an out-of-root path unknown (`""`, never invented).
- unplaceable cache row is dropped and forces a full rescan; persisted cache contains only known months.

## Verification (this worker, isolated scratch)
- `dotnet test tests/BMachine.UI.RegressionTests -p:OutputPath=C:/Users/bengs/AppData/Local/hermes/cache/scratch/forja-coding-test/ --logger 'trx;LogFileName=final.trx' --results-directory C:/Users/bengs/AppData/Local/hermes/cache/scratch/forja-results`
  → TRX `C:\Users\bengs\AppData\Local\hermes\cache\scratch\forja-results\final.trx`: **344 total / 344 executed / 344 passed**, 0 failed/skipped/aborted (327 previous + 8 new + 9 from the concurrent worker's suite).
- `dotnet build src/BMachine.App/BMachine.App.csproj -c Release -p:SelfContained=false -p:OutputPath=C:/Users/bengs/AppData/Local/hermes/cache/scratch/forja-month-release/`
  → `Build succeeded`, 0 errors, 0 warnings (WarningLevel=0); `BMachine.App.dll` at `C:\Users\bengs\AppData\Local\hermes\cache\scratch\forja-month-release\BMachine.App.dll`.
- Intermediate runs showed 4–6 failures inside `FooterVisibleInitiallyNoSchoolAndControlsDoNotOverlap`, `BatchContainsProcessingWorkspaceNotRegularInventory`, `BatchSingleFooterTests`, `UpdateDialogPolishTests` while the other worker was writing `DashboardView.axaml` (mtime 09:30) and `UpdateDialog*`; none of those files were touched here and all passed in the final run above.

## Files touched by this worker
- src/BMachine.UI/Services/ForjaRegulerInventory.cs
- src/BMachine.UI/Services/ForjaRegulerCache.cs
- src/BMachine.UI/Services/ForjaRegulerScanner.cs — unchanged
- src/BMachine.UI/ViewModels/ForjaRegulerViewModel.cs
- src/BMachine.UI/ViewModels/ForjaRegulerViewModel.Workspace.cs
- src/BMachine.UI/Views/ForjaRegulerView.axaml (one binding)
- NEW tests/BMachine.UI.RegressionTests/ForjaMonthAncestryTests.cs
- NEW this handoff.

No Rust edits, no publish, no commit, no desktop/GUI actions, no NAS writes. Parent publishes after the other worker finishes.
