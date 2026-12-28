# t_02879f4b — Ink application style + avatar/name gap

## Implemented (source only; no publish/version edit)
- Original avatar Button/Border/Image unchanged and same parents. Removed identity StackPanel's extra 12 DIP margin. Header text reservation uses visible frame right edge + 10 DIP, measured against actual header origin. LayoutUpdated recomputes because native Semi template adds an inset after Dashboard ArrangeOverride (initial native gap was 24, then 22 DIP; now native 10 DIP).
- Independent Settings Application Style selector Default/Ink at top of Appearance page. Key `Settings.Appearance.ApplicationStyle`. ThemeService validates, persists, initializes before first main-window creation. Bootstrapper owns ThemeService and passes same instance into MainWindowViewModel -> SettingsViewModel. No menu-style or color-mode coupling; no automatic Ink selection.
- ApplicationAppearance shared Ink surface/text/border/hover/radius/outline/shadow tokens. Existing AppearancePaletteService layers palette < Ink < manual custom colors, restoring originals when Default selected. ConditionalWeakTable state remains app-owned, not a new process-global selection. Dashboard StatWidget card outlines and shared design-system cards use token thickness; shared radius references are now DynamicResource.

## Source files changed by this task
`src/BMachine.UI/Services/ApplicationAppearance.cs` (new)
`src/BMachine.UI/Services/AppearancePaletteService.cs`
`src/BMachine.UI/Services/ThemeService.cs`
`src/BMachine.UI/Services/Bootstrapper.cs`
`src/BMachine.UI/Services/SettingsPreloadService.cs`
`src/BMachine.UI/Styles/BMachineDesignSystem.axaml`
`src/BMachine.UI/Controls/StatWidget.axaml`
`src/BMachine.UI/Views/DashboardView.axaml`
`src/BMachine.UI/Views/DashboardView.axaml.cs`
`src/BMachine.UI/Views/SettingsView.axaml`
`src/BMachine.UI/ViewModels/SettingsViewModel.cs`
`src/BMachine.App/ViewModels/MainWindowViewModel.cs`
`src/BMachine.App/App.axaml.cs`
`tests/BMachine.UI.RegressionTests/ApplicationAppearanceTests.cs` (new)
`tests/BMachine.UI.RegressionTests/DashboardProfileAvatarTests.cs`
No csproj/version changes made by this task. Repository already contained many unrelated changes.

## Executed verification
All evidence under `C:/Users/bengs/AppData/Local/hermes/cache/scratch/`:
- `ink-targeted.log`: 17 passed, 0 failed (appearance and profile tests).
- `ink-full.log`: 494 passed, 0 failed.
- `ink-pixel.log`: 13 passed, 0 failed.
- `ink-app-build.log`: Release app build succeeded, 0 errors.
IMPORTANT: those suite runs preceded final native-derived LayoutUpdated geometry fix and moving selector to top. Latest source was rebuilt successfully by native probe (`ink-native-build.log`) and exercised, but final full suite must be rerun by coordinator after urgent shortcut thread hotfix. STOPPED further shared builds as instructed.

## Native production-theme proof
Scratch harness `ink-native/InkNative.csproj`, `Program.cs`, `isolated.py` references production App and inherits its Initialize (actual Semi.Avalonia + app resources). Isolated CreateDesktopW + CreateProcessW, ShowActivated=false, never SwitchDesktop/SetForegroundWindow/cursor movement. Synthetic Win32 messages go only to harness HWND. No daily process/profile modifications.
- `ink-native/results.txt`: widths 520/640/880/1200, heights 340/700: 10.00 DIP actual frame-right to TextBlock-left gap, 20 native toggles each, original objects/parents/bounds/visibility preserved.
- `ink-native/reload-results.txt`: new process loaded persisted Ink before creating any window, plus UI ComboBox selection/DB reads passed.
- Screenshot pairs: `ink-native/gap_<width>_<height>_closed.png` / `_open.png`.
- Dashboard/Settings both Default and Ink, both Light and Dark: `ink-native/{Default|Ink}_{Light|Dark}_{Dashboard|Settings}.png` (1200x800 Dashboard; 1200x1000 Settings).
- Production screenshots have real production resources/windows, but minimal Dashboard fixture VM, not full network/login bootstrap. No daily installation proof.
- PIL comparison confirmed broad visual differences beyond menus: Light Dashboard changed bbox (8,8,1200,792), Light Settings (30,20,1180,980), Dark Dashboard full frame, Dark Settings (30,20,1180,980).
- Vision inspected compact 520x340 menu: ~10px gap, no clipped menu text/card. Initial Ink Dashboard + Settings inspected; latest Settings image inspection hit vision 429 capacity limit. Screenshot contains style selector at top after final move.
- Native bitmap avatar crop is NOT byte-identical closed/open (hover/compositor state affects pixels; original object and geometry unchanged). Do not claim native pixel equality. AvatarPixel suite passed earlier real Skia tests but must rerun after latest fix.

## Parent action / limitations
Urgent coordinator steering: stop edits to App.axaml.cs, SettingsViewModel.cs, SettingsView.axaml.cs and stop shared builds/publish while coordinator fixes SharpHook worker-thread recording crash. This task made no further edits to these files after steering. SettingsView.axaml.cs was never edited by this task.
After guard hotfix, rerun full RegressionTests + AvatarPixelTests + Release App build from final combined source. Inspect screenshots and theme diff before publish. System color mode remains separate existing implementation; no new System control added. Hardcoded corners/shadows in individual legacy views are not exhaustively replaced; shared surfaces/tokens cover Dashboard, Settings/sidebar, log, dialogs/menu/control resources but comprehensive per-dialog runtime screenshot testing is not done.
