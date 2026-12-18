# Coding handoff — t_3760bae2

## Outcome
- BATCH school picker removed from top toolbar and moved into always-visible bottom footer, below scripts/utilities in independent grid rows. Broad stretch picker + refresh/remove keep docTool style; source/output star widths unchanged. Horizontal script scrolling enabled. Initial empty-school/drop workspace retains footer.
- Academic month names preserved literally and natural-sorted; prefix is never interpreted as calendar month. Existing permissive Rust-compatible month parser retained intentionally (Rust also accepts arbitrary alphanumeric middle token).
- Root metadata published before school scans; empty months stay selectable. Cached rows searchable before incremental scan completes. Per-month snapshots published progressively, NOTE marketing overrides parent marketing.
- Immutable trigram index built off-thread, no storage access on query, results capped at 200 while complete inventory stays cached.
- Scanner has max two actual I/O workers across instances; 8-second wait deadline per operation, 30-second total scan cancellation, version/root stale-result rejection. Timed-out native SMB calls retain worker slots until actual completion. Failed/unfinished months keep fingerprint zero and cached rows; failed metadata does not overwrite cache.
- Explicit refresh rescans all months, incremental startup only changed/version-old months. Directory month mtime cannot detect every deep child/NOTE edit: explicit refresh remains necessary.

## Files touched by this worker (other dirty edits preserved)
- src/BMachine.UI/Views/DashboardView.axaml
- src/BMachine.UI/Services/ForjaRegulerInventory.cs
- src/BMachine.UI/Services/ForjaRegulerCache.cs
- src/BMachine.UI/ViewModels/ForjaRegulerViewModel.cs
- NEW src/BMachine.UI/Services/ForjaRegulerScanner.cs
- NEW src/BMachine.UI/Services/ForjaSchoolIndex.cs
- tests/BMachine.UI.RegressionTests/ForjaBatchWorkspaceTests.cs
- NEW tests/BMachine.UI.RegressionTests/ForjaAcademicScanTests.cs
- NEW this handoff.
No Rust edits, commit, publish, GUI launch/focus/input/screenshot, or Photoshop actions.

## Verified real outputs
Final combined command exit 0:
`dotnet test tests/BMachine.UI.RegressionTests -p:OutputPath=C:/Users/bengs/AppData/Local/hermes/cache/scratch/forja-coding-test/ --logger 'trx;LogFileName=forja.trx' --results-directory C:/Users/bengs/AppData/Local/hermes/cache/scratch/forja-results -v:q`
TRX counters parsed: 327 total/executed/passed; 0 failed/skipped/aborted/timeouts.
`dotnet build src/BMachine.App/BMachine.App.csproj -c Release -p:SelfContained=false -p:OutputPath=C:/Users/bengs/AppData/Local/hermes/cache/scratch/forja-release/ -v:q`
Final build: 222 warnings, 0 errors, elapsed 12.36 s (incremental). Previous full Release build 223 warnings, 0 errors, elapsed 25.69 s.
MSBuild TargetPath: C:\Users\bengs\AppData\Local\hermes\cache\scratch\forja-release\BMachine.App.dll
Final full log: C:\Users\bengs\AppData\Local\hermes\cache\terminal-output\out-1797386970-14528-5ba0.log
TRX: C:\Users\bengs\AppData\Local\hermes\cache\scratch\forja-results\forja.trx

100,000-row synthetic index, actual final execution: build 437.021 ms; 1,000 queries median 0.0223 ms, p95 0.0336 ms, max 13.3953 ms. This measures in-memory index only, not NAS/UI end-to-end latency. No zero-lag claim.
Real READ-ONLY bounded NAS root enumeration succeeded exit 0 in 0.550 s; exact 11 folders:
01 JULI 2026; 02 AGUSTUS 2026; 03 SEPTEMBER 2026; 04 OKTOBER 2026; 05 NOVEMBER 2026; 06 DESEMBER 2026; 07 JANUARI 2027; 08 FEBRUARI 2027; 09 MARET 2027; 10 APRIL 2027; 11 MEI 2027.
Root used literally: \\delapanmataair\Editor 5\2. REGULER\#PROJECT SEKOLAH\2026-2027\
No recursive real NAS scan or file writes there.

## Test coverage / limitations
- New all11 synthetic month fixture + marketing schools + NOTE precedence, root mismatch and missing-root failure.
- Deliberately slow/cancellation-ignoring fake scanner: all12 dropdown entries (Semua +11) visible while school scan pending; search call counts unchanged; root switch rejects late old result.
- Scan failure retains cached rows, fingerprint zero; metadata failure retains rows/months/cache; unchanged cache skips all month scans.
- Actual BATCH subtree measured headless at 640x480 and 1200x800: footer initial/no school, script/school row separation, picker/refresh/remove geometry, bounds, unchanged star widths. Not full-dashboard screenshots; unrelated navbar Inter ExtraBold headless font failure encountered and avoided by testing extracted actual BATCH subtree.
- Existing output shortcut / school activation tree tests pass.
- Initial scratch test runs failed source-contract discovery (66 then62 failures). Fixed harness environment only: scratch/WORKSPACES.md copied from repo and scratch/apps/bmachine junction to real app source. Final327 pass. Parent using a different scratch output must provide same source-discovery context or keep output beneath repo ancestor.
- git diff --check flags pre-existing CRLF/trailing-whitespace dirty changes across other files; our newly added BatchFooter trailing space removed. Do not clean unrelated dirty files.
- Native SMB calls cannot be forcibly cancelled; timeout prevents UI Memindai indefinite state but blocked workers may retain slots. Scanner NOTE traversal bounded to256 directories,128 note files,1MiB per note, with explicit failure/cache retention if exceeded. No end-to-end production NAS scan timing asserted.
- PathSettings root validation still uses pre-existing Task.Run IsRoot; this worker changed inventory/VM/scanner path, not broader settings implementation.
- Parent independently verify/build/publish. Nothing published.
