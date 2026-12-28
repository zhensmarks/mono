# Widget motif handoff — t_2a5de2cc

## Delivered (source only)
- Read-only `hermes kanban context t_2a5de2cc` confirmed blocked / assignee bmachine and outline-only static native motif scope. No task mutation/closure.
- Improved `WidgetDecoration` Doodle: two overlapping unfilled accent rings, a small plus, four manga speed strokes, and 20-dot edge halftone. Primary strokes use 2.2 DIP / local 0.55 opacity; halftone local 0.28. Colors inherit current widget Accent (no hardcoded white that disappears in light mode). No blanket global texture-opacity increase.
- Dots now a bounded 4×6 right-side halftone patch; Impulse keeps the original 14-sample wave in the right lane; Seigaiha now three nested upper semicircular accent strokes (2 DIP / 0.50), not giant clipped corner rings. Variant names/preferences unchanged; no forced selection.
- Decorations reserve the left ~two-thirds for values and the top 44 DIP for labels/detach. Motifs start at 48 DIP, stay inset from right/bottom, and scale from Bounds; undersized motif lanes omit decoration. Maximum Doodle 28 draw primitives, Dots 24, Impulse 14, Seigaiha 3. No scheduler, timers, invalidation loop, layout change, or unbounded cache added. Geometry is created only when Render is requested; Seigaiha creates three small geometries per render, not per idle frame.
- None/unknown patterns still paint nothing. Gauge still overrides pattern using existing radius/value/needle and existing 0.22 opacity, deliberately unchanged.
- Transparent/no full-surface fill/no shadow kept; StatWidget XAML, business commands, licenses, settings and palettes untouched.

## Exact changed files
- Modified existing untracked source: `src/BMachine.UI/Controls/WidgetDecoration.cs`.
- Created: `tests/BMachine.UI.RegressionTests/WidgetMotifTests.cs`.
- Created: `WIDGET_MOTIF_HANDOFF.md`.
- All unrelated dirty source preserved. No project/package/version changes.

## Actual TDD / focused execution
Commands rebuilt the regression test project; no stale `--no-build` tests.
1. New Doodle drawing-contract tests first: RED **3 failed / 0 passed** (existing seven sparse primitives failed required readable-cluster count). GREEN **3 passed** after Doodle change.
2. Other variant safe-lane contract: RED **3 failed / 8 passed** (Dots, Impulse, Seigaiha entered text/header or exceeded bounds). GREEN combined motif + existing actual widget interaction tests **15 passed**.
3. Expanded same geometry contract across widget sizes 180×120, 240×140, 400×180; asserted local two-weight drawing groups and current Accent/no stroke fill. Final focused run **22 passed / 0 failed / 0 skipped**, **0 compiler error lines**, **13 existing warning lines** (not warning-free).

Final command from repository root:
```text
dotnet test apps/bmachine/tests/BMachine.UI.RegressionTests/BMachine.UI.RegressionTests.csproj --no-restore -v quiet --filter 'FullyQualifiedName~WidgetMotifTests|FullyQualifiedName~SakugaWidgetTests'
```
Final coverage: 18 real DrawingGroup/geometry contracts, plus 4 existing StatWidget template/input contracts at window widths 650/1200 × light/dark (persistent outline, hover/down/up/Space commands, detach independence, transparent/no shadow, keyboard cue, live SeparatorBrush).
Logs in `C:/Users/bengs/AppData/Local/hermes/cache/scratch/`: `widget-motif-red.log`, `widget-motif-green1.log`, `widget-motif-red2.log`, `widget-motif-green2.log`, `widget-motif-final.log`.

## Parent acceptance / limitations
- Parent reserved combined Release/full-suite and production Skia screenshot review at 650/1200 × light/dark. Worker did not run these or claim rendered aesthetics/pixel contrast verified. DrawingGroup tests exercise actual native drawing calls, not screenshots.
- Check actual accent palettes and smallest Dashboard widget sizing, long values/suffixes and circular-mode text against right cluster; safe lane is geometric, not text-measured. No per-frame label measurement introduced. Gauge remains intentionally unchanged, including its existing value-lane overlap policy.
- Three ring arcs are a compact Seigaiha cue, not a tiled traditional multi-row wave atlas. Doodle uses the same current accent in two ink weights, rather than a fixed lavender/white palette that conflicts with widget accent or light mode.
- Existing production outlines/focus and independent main/detach controls preserved by unchanged XAML and passing actual interaction tests.
- No publish/deploy, daily process kill, push, profile/secret writes, external messages or Kanban mutation. Initial terminal workdir containing `#` was tool-blocked; quoted `cd` from user home worked. No task closure.
