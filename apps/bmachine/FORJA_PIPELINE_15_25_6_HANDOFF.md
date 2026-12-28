# Forja pipeline correction after 15.25.6 — t_b06a21fb

## Proven root cause

Daily `Roaming/BMachine/BMachine.db`, opened sqlite `mode=ro`, has the same active root as PathSettings: `\\delapanmataair\Editor 5\2. REGULER\#PROJECT SEKOLAH\2026-2027\`. The trailing separator is not the ancestry bug. The school exists under `06 DESEMBER 2026/BEKASI (HALED)/9_TKIT INSAN MULIA` with DOC, MENTAHAN and PILIHAN directories.

The real `E:\#GAWENA-SSD\9_TKIT INSAN MULIA.lnk` points to **local output** `E:\#GAWENA-SSD\06 DESEMBER 2026\BEKASI (HALED)\9_TKIT INSAN MULIA`, not the NAS school. Its PILIHAN.lnk resolves to the authoritative NAS school's PILIHAN child. Previous helper tests passed NAS school paths into WorkingSet, bypassing this real pipeline. EnrichSession checked output paths against the NAS root and kept blank month/marketing. CSharp cache currently contains only one August row and December fingerprint zero; the older Rust cache has 2966 rows but no December INSAN MULIA. Therefore inventory cannot repair this session row. Existing search also only consulted WorkingSet if **no** inventory hit existed; an unrelated `insan` hit hid the school entirely.

## Changes

- Map only valid month-relative mirrors under configured LocalOutput into NAS metadata identity, boundary-safe and no I/O in Filter; preserve actual shortcut target Path for activation. Unknown/outside paths remain unknown.
- Merge inventory hits and working rows by canonical source identity, inventory first, instead of fallback only on zero hits.
- Marshal initialization/root messages onto dispatcher; worker filters queue current-state publication with scan-version guard.
- Search/month/refresh use one star-sized constrained row with tooltips at 180/280/600 widths.
- Scripts-only wheel tunnel converts ordinary wheel to horizontal Offset; no global interception. Non-hit-test gradient edge cues track Offset/Extent/Viewport and stop at school-picker boundary.

## Evidence

Headless Release suite **352 passed, 0 failed, 0 skipped**, including opt-in diagnostic integration reading an allowlisted four-key SQLite snapshot (read-only), real output shortcut resolution and actual Forja TextBlock bindings during pending async scan. Red tests reproduced blank labels and stacked row; another red assertion caught missing working school when unrelated inventory matched. Wheel test drives headless ordinary mouse wheel, asserts Offset advances, left/right cues at start/middle/end and hidden for no overflow. Existing footer geometry tests adapted to cue wrapper without weakening boundary assertions.

Command from apps/bmachine:

`FORJA_DIAGNOSTIC_DB='C:/Users/bengs/AppData/Local/hermes/cache/scratch/forja-diagnostic.db' dotnet test tests/BMachine.UI.RegressionTests/BMachine.UI.RegressionTests.csproj -c Release --artifacts-path 'C:/Users/bengs/AppData/Local/hermes/cache/scratch/forja-tests' --logger 'trx;LogFileName=forja-full.trx' --results-directory 'C:/Users/bengs/AppData/Local/hermes/cache/scratch/forja-results' -p:WarningLevel=0`

TRX: `C:/Users/bengs/AppData/Local/hermes/cache/scratch/forja-results/forja-full.trx`.
Snapshot contains only Batch.FolderReguler.Active, Month, Cache.CSharp, Configs.Master.LocalOutput; no credentials. Daily database not changed by diagnostics. NAS/output directories read-only; bounded enumeration. No publish, commit, app close, desktop UI/focus/screenshot or Photoshop. Existing dirty changes and Rust untouched.

## Files touched by this task

- src/BMachine.UI/Services/ForjaRegulerInventory.cs
- src/BMachine.UI/ViewModels/ForjaRegulerViewModel.cs
- src/BMachine.UI/Views/ForjaRegulerView.axaml
- src/BMachine.UI/Views/DashboardView.axaml
- src/BMachine.UI/Views/DashboardView.axaml.cs
- tests/BMachine.UI.RegressionTests/ForjaPipelineTests.cs (new)
- tests/BMachine.UI.RegressionTests/ForjaFooterScrollTests.cs (new)
- tests/BMachine.UI.RegressionTests/ForjaAcademicScanTests.cs
- this handoff

## Limits

No pixel-render artifact: headless tests verify real control binding, geometry and input routing, not desktop/native rendering. Month/marketing expected display remains `DESEMBER 2026` / `BEKASI (HALED)` (existing typography retains spaces), underlying month `06 DESEMBER 2026`. Full inventory scans can still time out on SMB; this fix makes working-school labels independent of completion, not a promise that all months finish. The opt-in diagnostic test returns without storage access unless FORJA_DIAGNOSTIC_DB is set; this run set it and exercised its assertions. Parent owns publish/version/live validation.
