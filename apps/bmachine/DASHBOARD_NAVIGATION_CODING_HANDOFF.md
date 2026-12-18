# Dashboard navigation sizing — t_2e136c64

## Outcome / root cause

ViewLocator.Build creates a fresh view (Activator.CreateInstance), while MainWindowViewModel retains DashboardViewModel. The new DashboardView initially has zero Bounds and no NavXs/NavSm class. Its SizeChanged handler skipped the first size and all updates while `_isRestoringState` was true (1500ms). Attachment instead applied the breakpoint after 150ms and forced layout after 100ms. Thus the first valid 640px layout used the base 36px profile/tab geometry; later it changed to 26px. Headless RED reproduction showed profile bounds 0,0,30,36 initially versus 0,0,24,26 settled for all three densities.

UiDensityService updates application resources synchronously. The actual nav styles in TrelloNavigation override nav heights, and their relevant transitions do not animate geometry. The same temporal failure occurred across all densities. No palette, global density, or transition redesign was needed.

## Worker-only edits

- `src/BMachine.UI/Views/DashboardView.axaml.cs`: initialize nav classes and LOG maximum width in MeasureOverride from the finite available width before measuring children. Remove delayed 100/150ms attachment layout callbacks and obsolete 1500ms restore/SizeChanged gating. Keep owner/floating lifecycle and persisted VM state unchanged.
- `tests/BMachine.UI.RegressionTests/DashboardNavigationTemporalTests.cs`: 12 headless theory cases, widths 640/800/1000/1400 x Compact/Normal/Comfortable. Each case recreates Settings and Dashboard twice for LOG closed, LOG 280, LOG 500, and floating-hidden BATCH/DOC/TONE states. Sample every valid LayoutUpdated and assert profile, nav-band, all nav-tab bounds and LOG width equal settled bounds after 220ms; assert width cap, persisted preference values and collapsed DOC/TONE columns.
- This handoff file.

All other existing dirty changes were preserved, including earlier edits already present in DashboardView.axaml.cs. No commit/publish/card-close/production instance action.

## Verification

- Before fix: temporal tests 3 failed / 6 passed (640px, all densities); exact bounds mismatch above.
- Initial fixed targeted run: 9 passed / 0 failed / 0 skipped.
- Final standard full Release suite after extended tab/column assertions: **396 passed / 0 failed / 0 skipped** (includes 12 new temporal cases and existing floating/persistence tests).
  `dotnet test tests/BMachine.UI.RegressionTests -c Release -v minimal --logger 'trx;LogFileName=dashboard-navigation-release.trx'`
  Result: `tests/BMachine.UI.RegressionTests/TestResults/dashboard-navigation-release.trx`.
- Standard build: `dotnet build src/BMachine.App/BMachine.App.csproj -c Release -p:SelfContained=false -v minimal`: succeeded, 0 errors, 15 MSBuild warnings; bundled Rust plugin additionally reports 169 compiler warnings. Output `src/BMachine.App/bin/Release/net8.0/BMachine.App.dll`.
- `git diff --check -- apps/bmachine/src/BMachine.UI/Views/DashboardView.axaml.cs` succeeded.

## Limitations / parent verification

HEADLESS ONLY: no GUI, screenshots, focus changes or Photoshop. Tests instantiate real views/styles with transitions intact, but explicitly bypass the DashboardViewModel production constructor (network/timers) and supply minimal state; SettingsView has no production settings VM. Test-only TextBlock fonts use the default font because headless does not register Inter ExtraBold. This proves layout lifecycle, not full startup/database/network or desktop compositor integration. Floating-hidden states are set on shared VM; real detach/redock behavior is covered by the existing passing floating suite, not performed within the new temporal test. Parent remains responsible for independent verification and publishing.
