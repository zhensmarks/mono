# Widget full-background correction — t_8b6d5891

## Delivered source/dev outcome
- Read `hermes kanban context t_8b6d5891` successfully, read-only. Task still blocked; no mutation/closure.
- Removed WidgetDecoration's internal rectangular PushClip and all decorative top44/top48/bottom40% exclusion lanes. Decoration uses the full widget bounds; long values do not punch blank stripes into it.
- Organic Doodle retains its authored loops, bursts, curved streaks, squiggles and irregular halftone samples (8–16 gestures, no tile grid). Full-area normalized anchors now reach the top and bottom; four primary Y anchors adjusted for balanced edge coverage. Radius responds to full card width/height, not a protected middle band. Deterministic, no scheduler/idle animation.
- Rust Doodle crosses/circles/dots use full-card normalized positions. Dots retain 24 samples across full-width top/bottom edges. Impulse retains 14 samples across full width and height. These choices intentionally retain sparse reference compositions, not solid wallpaper or grid density.
- Seigaiha restored to THREE nested upper semicircular ARCHES, with shared center/baseline and 2 DIP unfilled strokes. Gone: lower-right quarter waves and upper-left companions. Independent X/Y scaling fits the approved upper-half form to wide rectangles (technically semielliptical when aspect ratio is not square), with outer arch naturally continuing beyond the left/right widget edges. Three deterministic 64-segment native StreamGeometry paths; no hard crop to fake a semicircle.
- Low continuous background ink (0.22) replaces geometric foreground exclusions, with the existing per-mark/per-pattern weights retained. Effective primary Doodle opacity 0.121; Seigaiha 0.11; Dots/Impulse 0.0836; Rust Doodle 0.0484. Foreground text itself remains unchanged. Parent must judge actual visual contrast/density, not claim geometric no-overlap.
- Explicit Solid/Glass/Gradient surface paint remains outside motif attenuation and still uses full bounds. Outline remains transparent, no shadow. None/unknown remains empty; Gauge continues to override pattern, with its existing data/max-of-four ratios and typography unchanged. Gauge surface geometry is intentionally not rewritten as a decorative motif.

## Clip ownership and exact native finding
The native hierarchy regression exposed TWO ClipToBounds owners: rounded PART_Border and square StatBtn. Added explicit `Button.StatBtn ClipToBounds=False`; retained PART_Border ClipToBounds=True and corner radius. Actual headless control tests now verify decoration fills the rounded border's complete inner size, has no local Clip or ClipToBounds, and exactly one clipping ancestor before StatWidget. ContentPresenter padding remains; the decoration is not padded/inset into a lane. Existing thin single-border/hover/keyboard cues and independent detach action still pass.

## Exact files changed by this worker
1. `src/BMachine.UI/Controls/WidgetDecoration.cs` — full bounds, no internal clip/bands; organic anchors; full-area motifs; three upper arches; low continuous motif ink.
2. `src/BMachine.UI/Controls/StatWidget.axaml` — only added scoped StatBtn ClipToBounds=False and explanatory comment.
3. `tests/BMachine.UI.RegressionTests/WidgetMotifTests.cs` — replaced obsolete header/value safe-zone and small-readable-lane assumptions with full-area/outer-clip/low-ink contracts; retained organic diversity, boundedness, repeatability, accent, None/Gauge; added Seigaiha nested-arch and native clip-owner tests.
4. `WIDGET_FULL_BACKGROUND_HANDOFF.md` — new handoff.

No other production files modified by this worker. WidgetDecoration and WidgetMotifTests were already untracked; StatWidget was already dirty. All unrelated dirty source preserved. No project/package/version edits, deploy/publish, daily-process kill, push, license/profile/secret writes or skills/profile writes.

## Real serial TDD execution
All commands rebuilt the regression project in Release (never stale --no-build).
1. Revised full-background tests BEFORE production: RED **22 failed / 14 passed / 36 total**. Failures explicitly found obsolete top44/bottom40% exclusions and missing low background ink. `widget-full-red.log`.
2. Full-area correction: GREEN **36 passed / 0 failed**. `widget-full-green1.log`.
3. Added three-nested-upper-arch test BEFORE Seigaiha replacement: RED **4 failed / 0 passed** (expected 3 shapes, actual 5 quarter-wave shapes). `widget-full-red2.log`.
4. Replaced Seigaiha; combined focused GREEN **62 passed / 0 failed**. `widget-full-final.log`.
5. Added native outer-only-clip regression: RED **2 failed / 65 passed / 67 total** (rounded Border plus square Button both clipped). `widget-full-final2.log`.
6. Explicitly disabled square StatBtn clip: final GREEN **67 passed / 0 failed / 0 skipped / 67 total**, 2s duration, **0 compiler error lines**. Final build emitted **221 warning lines** across existing source/test projects; not warning-free. New analyzer warning from test's filtered Assert.Single was corrected. `widget-full-verified.log`.

Command from quoted repository-root cd:

```text
dotnet test apps/bmachine/tests/BMachine.UI.RegressionTests/BMachine.UI.RegressionTests.csproj -c Release --no-restore --filter 'FullyQualifiedName~WidgetMotifTests|FullyQualifiedName~WidgetRustVariantsTests|FullyQualifiedName~SakugaWidgetTests' --logger 'console;verbosity=minimal'
```

Logs: `C:/Users/bengs/AppData/Local/hermes/cache/scratch/`.
Focused coverage includes full-area motif drawing at compact/desktop dimensions, organic 180–4096 sizing, repeatability, 24/14/3 fixed motif budgets at 4096×2160, native clip hierarchy at 180×120 and 650×240, three nested shared-baseline arches through 1200×240, explicit surfaces, max-four Gauge ratios, live/persisted bootstrap choices, None, Gauge endpoints/typography, and actual main/detach pointer+keyboard tests in light/dark.

## Parent-reserved remaining acceptance
- Combined full app Release build/full suite and ACTUAL UI screenshot inspection reserved to parent. This worker did not render/capture screenshots or claim visual acceptance. Do not crop screenshots to conceal edges or internal discontinuities.
- Inspect all four widgets at compact/desktop sizes in light/dark and representative accent palettes, with long values/suffixes. Full-area background means geometric text overlap is allowed; prove legibility through actual visual contrast/composition instead of reinstating blank bands.
- Check Seigaiha's broad three-arch composition and natural off-edge continuation at the real Dashboard widget aspect ratios. This is the approved upper-half form adapted to full rectangular bounds, not pixel-identical restoration of the old small right-side safe-lane placement.
- Check Rust Doodle remains sufficiently visible at its intentionally quiet effective opacity; do not infer aesthetics from geometry-count tests.
- Existing warnings are unrelated to this focused correction. Initial direct terminal workdir with `#` was tool-blocked; quoted cd from user home worked. A speculative localhost API read failed connection; actual Hermes Kanban CLI succeeded. No runtime blocker remains.
