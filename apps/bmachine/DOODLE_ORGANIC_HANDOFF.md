# Organic manga doodle handoff

## Outcome / scope
- Read-only `hermes kanban context t_8c6091b6` confirmed blocked / assignee bmachine and the explicit rejection of the old grid. No Kanban mutation.
- Replaced only Doodle rendering in `src/BMachine.UI/Controls/WidgetDecoration.cs`; all other pattern/Gauge branches and business/license code untouched. Existing dirty workspace preserved.
- Removed columns, rows, cell size, and modulo phase entirely. A curated normalized composition uses eight primary gestures plus four/eight secondary gestures for roomy desktop bands (8 / 12 / 16 gestures).
- Unequal scales, individual tilts, three/four stroke weights and varied local opacity. Open asymmetric curls, unequal pointed manga bursts, bowed motion streaks with echoes, S-shaped scribbles, and small seven-sample irregular halftone patches. No global dot texture or tile repeat.
- Header >=44 and full-width value/suffix band remain ink-free; local rotated geometry is capped to the safe middle band. Intentional whitespace and bounded size instead of stretching marks across a giant card.
- Deterministic bounds-only layout, no Random, timer, shimmer or perpetual render invalidation. Maximum geometry draws: 16 gestures + 3 patches * 7 samples = 37, below 80.
- `StatWidget.axaml` untouched: transparent/no-shadow/1px resting outline and existing keyboard focus cue retained.

## Tests / real execution
- Added organic composition contract first in `tests/BMachine.UI.RegressionTests/WidgetMotifTests.cs` and executed RED before changing production: 3 failed / 0 passed (240x140, 180x120, 480x220), old renderer has no freeform paths.
- Avalonia DrawingGroup freezes paths into a representation other than StreamGeometry; revised test to identify stroked gestures rather than require the concrete runtime geometry type. Contract checks 8–16 authored strokes, >=6 distinct vertical centers, >=2x size variation, >=3 pen weights, no intersections between separate gesture bounds, and <=80 total draws.
- Added 800x300 and 4096x2160 coverage. Existing all-thirds, deterministic resize/back-resize, tiny-space, long-number full-width exclusion, None/unknown/Gauge and other motif tests retained unchanged.
- Rebuilt test project while testing (not UI-only build) and got 33/33 WidgetMotifTests passing.
- Final focused serial execution:
  `dotnet test tests/BMachine.UI.RegressionTests/BMachine.UI.RegressionTests.csproj --no-build --no-restore --filter 'FullyQualifiedName~WidgetMotifTests|FullyQualifiedName~SakugaWidgetTests' --verbosity quiet -m:1`
  Result: 37 passed, 0 failed, 0 skipped; includes 4 light/dark outline/pointer/keyboard/detach widget tests.
- Existing unrelated compiler/analyzer warnings appeared during rebuild; no compilation errors. Whole-repo `git diff --check` reports pre-existing whitespace issues in unrelated dirty files; no cleanup attempted.

## Parent reserved verification
- Full tests/Release app build, actual Skia/native render inspection at compact/desktop light/dark sizes, long values and suffixes. Child makes no visual screenshot claim.
- No publish/deploy, daily instance termination, pushes, profile/secret writes or business/license edits.

## Changed files
1. `src/BMachine.UI/Controls/WidgetDecoration.cs`
2. `tests/BMachine.UI.RegressionTests/WidgetMotifTests.cs`
3. `DOODLE_ORGANIC_HANDOFF.md`

## Environment issue
Terminal's workdir validator rejects '#' in a workdir argument; commands succeeded using workdir `C:/Users/bengs` and a quoted `cd 'D:/#DATA ABENG/#PROJECT/mono/apps/bmachine'` within bash. No path alias or repository relocation needed.
