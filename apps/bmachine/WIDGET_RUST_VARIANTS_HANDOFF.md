# Rust widget variations handoff

## Outcome
Actual native rendering variants implemented; accepted organic Doodle composition is unchanged. Kanban `t_6b1022e7` read through read-only SQLite connection, never mutated. Existing dirty changes preserved; no reset, push, deployment, daily-process kill, license/premium edits or profile writes.

## Reference and mappings
Read Rust `ui/design.slint` StatWidget (2204–2702), `ui/settings.slint` widget bindings, `src/main.rs` gauge ratio/arc helpers, `src/theme.rs` defaults/validation; C# Settings controls/ViewModel, Dashboard statistics bindings and WidgetDecoration.

Motif options now: **Doodle / Rust Doodle / Dots / Impulse / Seigaiha / None**.
- Doodle = latest accepted asymmetric organic composition; untouched.
- Rust Doodle = distinct optional plus/circle/dot composition from Rust; does not replace saved Doodle.
- Dots = twelve samples at each of two edges (24), distributed across width.
- Impulse = Rust fourteen-point waveform distributed across width.
- Seigaiha = three concentric lower-right quarter waves plus two smaller upper-left companions.
- None = no motif; Gauge still works independently.
- Explicit exception to literal Rust motif positions: header/open-window zone and full-width bottom value band remain clear. Rust edge/corner compositions are adapted into the remaining ink band, not drawn over the text.

Surface options: **Solid / Gradient / Glass / Outline / Gauge**.
- Missing/invalid stored surface defaults to Outline, not Rust's Solid. Thin outline, transparent background, no shadows remain the default.
- Solid explicitly paints CardBackgroundBrush; Glass explicitly paints SurfaceElevatedBrush; Gradient explicitly paints accent-to-transparent wash. Prior global suppression no longer makes named options ineffective.
- No shadows are restored, including explicit surfaces. Existing widget outline/hover/focus and separate window action remain.
- Gauge: wide upper semiellipse with a separate partial-progress stroke; no full circle/needle and no surface fill/shadow. Relative ratio is value/max(Editing,Revision,Late,Points), all zero => zero. Values 2/4/6/8 => .25/.5/.75/1; changing Points to16 => .125/.25/.375/1. Existing circular-mode percentage targets retained separately.
- Gauge values center and shrink to 62% of ordinary bar size, suffix ratio 25%, live when selecting Gauge.

## Persistence/bootstrap
Settings ComboBoxes explicitly TwoWay. Selection updates Application.Resources immediately and persists Settings.Widget.Pattern / Settings.Widget.Surface. Startup calls SettingsPreloadService.LoadWidgetAppearanceAsync before the dashboard opens, sharing normalized values with Settings loading. Stored valid choices are retained; absence/invalid values normalize without blanket resets.

Important prior-guarantee conflict: older handoff/tests said HOME widgets never paint even with saved Solid. This request explicitly requires effective surface choices and respecting saved choice; valid saved Solid/Gradient/Glass now paint. The default is Outline and no profile was migrated or rewritten. Parent should explain this narrowly if prior blanket transparency guarantee is mentioned.

## Files touched by this child
- src/BMachine.UI/Controls/WidgetDecoration.cs
- src/BMachine.UI/Controls/StatWidget.axaml
- src/BMachine.UI/Controls/StatWidget.axaml.cs
- src/BMachine.UI/ViewModels/DashboardViewModel.cs
- src/BMachine.UI/ViewModels/SettingsViewModel.cs
- src/BMachine.UI/Views/DashboardView.axaml
- src/BMachine.UI/Views/SettingsView.axaml
- src/BMachine.UI/Services/SettingsPreloadService.cs
- src/BMachine.App/App.axaml.cs (only widget startup resource lines)
- tests/BMachine.UI.RegressionTests/WidgetMotifTests.cs
- tests/BMachine.UI.RegressionTests/WidgetRustVariantsTests.cs (new)
- WIDGET_RUST_VARIANTS_HANDOFF.md (new)

## Executed TDD and focused verification
Initial RED: 3 failed (circle/needle dimensions and Solid defaults).
Second RED: surface paint/left-side motif failures; ratio test fixture initially hit existing broken design-time constructor, replaced by uninitialized ViewModel fixture to test real generated setters without startup/network side effects. Ratio RED then failed expected .25 vs missing property (-1).
GREEN stage: 36 passed.
Further RED: upper curve bounds were flat because headless native ArcTo yielded a chord in recorded geometry; fixed using bounded deterministic sampled ellipse paths (64 gauge segments / 24 quarter-wave segments). Not an idle animation.
Persistence RED: missing shared bootstrap loader; then GREEN.
Typography RED: Gauge selection did not shrink value; then GREEN. One compile attempt failed because SetResourceReference is not an Avalonia API here; corrected to native XAML DynamicResource on custom WidgetSurface property.
Final executed command (serial focused scope only):

    dotnet test apps/bmachine/tests/BMachine.UI.RegressionTests/BMachine.UI.RegressionTests.csproj -c Release --filter 'FullyQualifiedName~WidgetRustVariantsTests|FullyQualifiedName~WidgetMotifTests|FullyQualifiedName~SakugaWidgetTests' --logger 'console;verbosity=minimal'

Final output: **Failed 0 / Passed 55 / Skipped 0 / Total 55**, 2s test duration. Test project rebuilt in this command. Existing unrelated warnings remain; no compile errors in final execution. Full output: C:/Users/bengs/AppData/Local/hermes/cache/scratch/widget-verified.log.

Coverage: actual StatWidget DynamicResource selection, persisted keys/readback, shared bootstrap restoration, isolated real SQLite store reopened through a fresh DatabaseService, None and zero track, partial gauge endpoint ratios, 650/1200 gauge bounds, organic repeatability and text exclusion, responsive motifs, explicit surface paint, gauge typography, Sakuga widget regressions.

## Parent-owned verification / gaps
- Full combined suite, app Release build, screenshot/render inspection and app-new-process bootstrap verification are reserved to parent. This child did NOT run a real new process app bootstrap; SQLite fresh-service reopen is verified, not equivalent to a process restart.
- No visual screenshot claim. Geometry/native-control tests pass, but parent must inspect light/dark compact/desktop application renders, particularly Gauge value/arc spacing.
- Gauge is intentionally transparent/no glow/shadows. Rust glow layers, endpoint dot and caption are not ported; this is a functional/data/shape parity adaptation, not pixel-identical Rust template.
- Invalid values are normalized at startup/loading; public generated Settings properties still allow invalid assignment but refuse persistence/resource writes. Normal UI choices cannot produce invalid options.
- Motif selection test drives the ViewModel directly, not dropdown pointer navigation; ComboBox binding is explicitly TwoWay.
- WidgetDecoration resolves theme brushes at render time; parent should inspect live palette switch for explicit Solid/Glass.
- No skills edited because the task prohibits profile writes.
