# LOG sidebar navigation containment

## Focused change

`LogPanelSidebar.axaml` removes the dashboard-only 44/48/52-DIP width cap from sidebar text tabs, reserves identical 5-DIP horizontal ink gutters, and keeps a downward-only Viewbox as a defensive fallback. MASTER's doubled indentation is cleaned locally.

`PanelNavigationLayout.cs` adds `PanelNavigationGrid`, a Grid-derived layout used only by this sidebar. It measures actual production label widths before distributing spare width. When a single row cannot fit, it chooses a balanced contiguous two-row split, keeping Explorer and its divider together. Thus the supported 180-DIP minimum does not shrink MASTER into unreadable text. At ordinary widths the navigation remains one row. Cumulative-edge rounding avoids a one-pixel last-control escape.

No click handlers, commands, group names, active/focus/hover/pressed selectors, or floating-window behavior were changed. Existing six-column visibility metadata remains compatible with the code-behind and floating policy. Default/Ink retain their shared typography and native states. Navigation tabs have no component-specific SFX word in the upstream contract; none was invented or added.

## Verified execution

New production Skia coverage: `tests/BMachine.UI.CompactPixelTests/LogPanelNavigationContainmentTests.cs`.

- Compiled production sidebar and actual `TrelloNavigation.axaml` template; explicitly registered `SakugaControls.axaml` and embedded production Inter font.
- Default, Ink, Sakuga; light and dark; normal/NavSm/NavXs density.
- All 16 Explorer/MASTER/DOC/TONE visibility combinations.
- Resize the same view through 180, 220, 240, 290, 420, 600, then 180 DIP.
- Native headless pointer idle, hover, pressed, checked states; actual radio selection verified.
- Transformed glyph-outline geometry expanded by 2 DIP, owner/root/band containment, complete typographic line, and visible/hidden-label Skia pixel differentials at 180 and 220 DIP.
- 20,160 recorded glyph-bound checks; all recorded label scales are exactly 1.0. No supported matrix case relies on shrinking a label.
- 120 PNGs in the final evidence directory. Zoomed review confirms MASTER's final R and chromatic fringe have visible clearance at 180 DIP.

Results:

- Full CompactPixelTests: **81 passed, 0 failed** (includes the six new theme/style cases).
- Focused navigation/layout/floating/detach/state regression set: **31 passed, 0 failed**.
- Integrated self-contained win-x64 scratch publish succeeded.
- Focused CR-at-EOL-aware `git diff --check` passed.

## Artifacts

Scratch root:
`C:/Users/bengs/AppData/Local/hermes/profiles/bmachine/cache/scratch/log-nav-qa/`

- `evidence-final/`: authoritative final PNGs and six bounds JSON files. Earlier `evidence/` contains superseded experiments; do not use it.
- `results/compact-integrated.trx`, `results/log-nav-behavior.trx`, `results/log-nav.trx`.
- `publish/BMachine.App.exe`: 165072602 bytes; SHA-256 `40cde89226f075452b719a3196273048e2286161f9f5b9e372226396e395c39d`.
- Build logs are adjacent to this root: `log-nav-build.log`, `log-nav-integrated.log`, `log-nav-regression.log`, `log-nav-publish.log`.
- Unique build configurations: `LogNavQA` and `LogNavRegression`; scratch artifacts paths avoid the concurrent toolbar worker's output.

## Integrated regression follow-up

The parent's four integrated failures were reproduced with detailed output:

- Three Dashboard temporal cases asserted sidebar widths of 44/48/52 DIP. Actual widths were 138/58/57 DIP, as expected from measured readable label sizing. Replaced only the obsolete shared-width contract: dashboard chip widths remain pinned, while both surfaces still assert equal font size and control height. Sidebar checks now require complete unscaled labels, band containment, first-row top alignment, and valid balanced-row positioning.
- Settings resize failure was a real 1-DIP icon shift after keyboard selection/focus. PART_Root changed border thickness between zero and one, moving its content. Its template now permanently reserves a transparent 1-DIP frame; only keyboard focus paints it. Selected presenter paint stays transparent with zero thickness. Stronger icon-position assertions cover selection while collapsed and after restoring labels. The Semi/Skia fixture also rejects painting the focus frame without focus.

Final integrated reruns: RegressionTests **938/938**, AvatarPixelTests **160/160**, CompactPixelTests **81/81**, SettingsSelectionPixelTests **6/6**. Total **1,185 passed, zero failed**. Settings evidence confirms a transparent resting frame, complete focused frame, separate 14-DIP accent rail, and zero presenter border. Focused whitespace validation passed. No staging or deployment.

Follow-up root: `C:/Users/bengs/AppData/Local/hermes/profiles/bmachine/cache/scratch/log-nav-followup/`. Final TRX files are under `results/` (`regression-integrated.trx`, `avatar-integrated.trx`, `compact-integrated.trx`, `settings-integrated.trx`). `settings-evidence/` contains the updated four-state light/dark Default/Ink/Sakuga renders and geometry logs. Settings runs explicitly supplied isolated `BMACHINE_SETTINGS_TEST_ROOT` and `BMACHINE_SETTINGS_EVIDENCE`. Detailed before/after and full-suite logs are adjacent to this root, prefixed `log-nav-followup-`. The earlier scratch publish above predates the Settings follow-up; the parent owns the final publish.

## Limits and issues

Tests use isolated synthetic data and headless input only. No host GUI/input, Photoshop, live Trello, staging, or deployment was used. A wider native/monitor-DPI validation is not claimed. Unrelated existing compiler warnings remain. One intermediate build saw transient invalid XAML compilation in unrelated concurrently edited views and a stale precompiled resource; cleaning only this worker's scratch artifacts and rebuilding resolved it. Production publish was rerun after the final sidebar changes.
