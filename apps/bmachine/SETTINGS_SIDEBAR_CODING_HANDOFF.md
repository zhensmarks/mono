# Settings sidebar coding handoff — t_f7085535

## Outcome
- Settings desktop sidebar has an 8-DIP draggable divider and remembered width (64–420 DIP, constrained to leave content room). Below 160 DIP it hides labels, category headers, SETTINGS heading, and search chrome, leaving centered icons with localized tooltip names. Dragging wider restores labels and chrome without rebuilding navigation items or changing selection.
- Existing mobile single-pane navigation is retained. Desktop rail width survives window resizing and a mobile/desktop round trip. Both content background and wrapper move together.
- No publish, push, daily-process stop, desktop launch, mouse movement, or focus manipulation was performed. All input is Avalonia.Headless synthetic input.

## Files changed by this task (relative to mono)
- apps/bmachine/src/BMachine.UI/Views/SettingsView.axaml (preserved existing pending changes; sidebar-only edits and content column placement)
- apps/bmachine/src/BMachine.UI/Views/SettingsView.axaml.cs
- apps/bmachine/tests/BMachine.UI.RegressionTests/SettingsSidebarResizeTests.cs (new)
- apps/bmachine/SETTINGS_SIDEBAR_CODING_HANDOFF.md (this file)

## Verification commands
```text
dotnet build "D:/#DATA ABENG/#PROJECT/mono/apps/bmachine/src/BMachine.App/BMachine.App.csproj" -c Release -p:SelfContained=false
dotnet test "D:/#DATA ABENG/#PROJECT/mono/apps/bmachine/tests/BMachine.UI.RegressionTests/BMachine.UI.RegressionTests.csproj" --filter "FullyQualifiedName~Settings|FullyQualifiedName~CompactSettings" --logger "console;verbosity=normal" --logger "trx;LogFileName=settings-sidebar.trx" --results-directory "C:/Users/bengs/AppData/Local/hermes/cache/scratch/settings-sidebar-results"
dotnet test "D:/#DATA ABENG/#PROJECT/mono/apps/bmachine/tests/BMachine.UI.RegressionTests/BMachine.UI.RegressionTests.csproj" --no-build --logger "console;verbosity=minimal"
```

## Actual output
Build: 223 Warning(s), 0 Error(s), exit 0 (existing C#/Avalonia/Rust warning families).
Relevant tests: Test Run Successful. Total tests: 38. Passed: 38. exit 0.
Full suite: Failed: 1, Passed: 433, Skipped: 0, Total: 434. Failing unrelated test NavigationNoIconsRegressionTests.DashboardAndAdvancedModeNavigationKeepTextTabsAndUserIconProfile, line 197: System.InvalidOperationException: Sequence contains more than one element. Did not alter unrelated dashboard/profile pending edits.
The initial new test failed because SettingsSidebarDivider was absent, then passed after implementation. Second test initially encountered the existing headless Inter ExtraBold font limitation when navigating content pages; test-only logical TextBlock fonts now use FontFamily.Default, matching existing regression-test practice. Production fonts unchanged.

New tests exercise real pointer down/move/up drag, compact and expanded geometry, icon centering for all seven items, hidden labels/category chrome, tooltip text, active selection, navigation clicks in both modes, minimum/maximum resize clamps, content geometry, and mobile round trip.

## Artifacts
- D:/#DATA ABENG/#PROJECT/mono/apps/bmachine/src/BMachine.App/bin/Release/net8.0/BMachine.App.exe
- C:/Users/bengs/AppData/Local/hermes/cache/scratch/settings-sidebar-build.log
- C:/Users/bengs/AppData/Local/hermes/cache/scratch/settings-sidebar-tests.log
- C:/Users/bengs/AppData/Local/hermes/cache/scratch/settings-sidebar-results/settings-sidebar.trx
- C:/Users/bengs/AppData/Local/hermes/cache/scratch/settings-sidebar-full-suite.log

Task remains ready; coordinator verification required before completion.

Kanban comment attempted after reading CLI help, but mutation was refused: `kanban: delegate_task child contexts cannot mutate Kanban tasks via the CLI`. Read-back confirmed no comment was added. Parent must post this handoff as the coding comment; no guard bypass attempted.
