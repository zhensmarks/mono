# t_41fd850b — update modal + single-row BATCH footer

## Verified outcomes
- Full headless regression suite: **344 passed, 0 failed, 0 skipped** (`tests/BMachine.UI.RegressionTests/TestResults/update-polish-verified.trx`).
- Release isolated build succeeded (SelfContained=false): `C:/Users/bengs/AppData/Local/hermes/cache/scratch/bmachine-update-polish-release/BMachine.App.dll`. TargetPath read with msbuild using identical properties. Build logs: scratch/bmachine-update-polish-build-final.log.
- No commit, publish, desktop window, desktop capture/input/focus, or Photoshop action. Existing dirty edits preserved. Parent independently verifies/publishes.

## Concrete fixes
1. Update X: prior headless target was `(297,-11,28,28)` at width340, partially outside window. Screenshot glyph itself is intact; do not claim a clipped glyph. Replaced negative-margin unclassified button with canonical WindowClose in its own reserved 32px header column, no local size/padding/foreground; tooltip and accessibility label retained. Headless tests prove containment, 32x32/Padding0 in all densities, title separation, glyph containment and close click behavior.
2. Save-work warning replaces unproven “Pekerjaanmu tetap aman”: app may close/reopen; explicitly asks user to save before updating.
3. Update actions use density font/height/padding and wrapping footer rather than forced local font12.5/padding16,8. At Comfortable width340 the old action layout overflowed right to355. WrapPanel keeps all action bounds inside window. Existing equal button/border/content-height tests still pass.
4. Disabled update action remains disabled while preparing but uses scoped updateAction semantic secondary surface/foreground and opacity0.8 instead of faint primary surface. Headless checks settled label/icon foreground and composited contrast >=4.5 in Midnight dark across all three densities. Global disabled styles unchanged.
5. Progress/status horizontal StackPanel measured long status at width2990; replaced with Auto,* Grid so status wraps inside note scroll viewport. Long note fixture wraps, extent exceeds viewport, scrolling to bottom exposes full status and actions remain reachable. No claim that published ellipsis was UI clipping.
6. BATCH footer is ONE row: scripts remain horizontally scrollable at left; entire school picker + own refresh/remove occupies old utility slot at right. Removed Refresh Source & Output and Clear All from footer, removed separate school/status second row; WorkspaceNotice moves to picker tooltip. Tests measure actual BATCH workspace initially empty at640x480/1200x800 plus footer at380px; picker/control/tree geometry and ancestry contract verified.

## Modified/created files
- src/BMachine.UI/Views/Dialogs/UpdateDialogWindow.axaml
- src/BMachine.UI/Styles/BMachineDesignSystem.axaml (scoped updateAction modifier)
- src/BMachine.UI/Views/DashboardView.axaml (footer region only; pre-existing dirty edits retained)
- DESIGN_SYSTEM.md (density/action guidance)
- tests/BMachine.UI.RegressionTests/UpdateDialogPolishTests.cs (new)
- tests/BMachine.UI.RegressionTests/BatchSingleFooterTests.cs (new)
- tests/BMachine.UI.RegressionTests/UpdateBannerTests.cs (density contract)
- tests/BMachine.UI.RegressionTests/ForjaBatchWorkspaceTests.cs (single-row ancestry)
- tests/BMachine.UI.RegressionTests/ForjaAcademicScanTests.cs (same-row geometry)
- this handoff

## Limits / audit findings
- Publisher source `mono/updates/publish-update.ps1` lines67-69 truncates notes >90 chars to87+"..." (not160 in this source). No per-note character truncation in UpdateInfo.BuildNoteItems. Publisher outside worker scope left untouched. Parent should use short separate release-note bullets or explicitly fix publisher if full notes are wanted.
- Audited canonical WindowClose/iconBtn and nearby dialogs, did not redesign other dialogs without demonstrated geometry failures.
- Tests use existing Fluent HeadlessTestApp (production uses Semi); no real interactive/offscreen screenshot produced and no claim of pixel parity with production theme. Native restart/installer integration not exercised.
- Concurrent build locked shared Debug PDB once; resolved with relative per-project IntermediateOutputPath=obj/update-polish/ and OutputPath=bin/update-polish/. Release IntermediateOutputPath=obj/update-polish-release/ plus scratch OutputPath. No other process killed.
- Existing compiler/Avalonia warnings remain (initial isolated Release223 warnings;0 errors). Diff check for worker-only clean files passes with core.whitespace=cr-at-eol; repository-wide whitespace findings belong to pre-existing dirty changes and were not normalized.

## Repeat verification
```
dotnet test "D:/#DATA ABENG/#PROJECT/mono/apps/bmachine/tests/BMachine.UI.RegressionTests" --logger "trx;LogFileName=update-polish-verified.trx" -p:IntermediateOutputPath=obj/update-polish/ -p:OutputPath=bin/update-polish/
dotnet build "D:/#DATA ABENG/#PROJECT/mono/apps/bmachine/src/BMachine.App/BMachine.App.csproj" -c Release -p:SelfContained=false -p:IntermediateOutputPath=obj/update-polish-release/ -p:OutputPath="C:/Users/bengs/AppData/Local/hermes/cache/scratch/bmachine-update-polish-release/"
```
