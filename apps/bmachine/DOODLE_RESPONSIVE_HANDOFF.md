# Responsive Doodle handoff

## Outcome

Implemented in the real C# `WidgetDecoration.Render`: Doodle now fills the available middle band across the full widget width (including left/middle), rather than clustering in the right third. Width/height determine grid distribution, count and glyph scale on each render. This is responsive layout, not idle animation.

- Repeated overlapping rings, sparkles, paired hatch strokes and ring/satellite dots.
- Deterministic integer cell phase; no random source, timer, shimmer, animation subscription or cache.
- 3–10 columns and 1–4 rows, two primitives per cell: maximum 80 drawing primitives.
- Top 44 DIP remains clear; actual grid starts at 46 DIP. Full-width bottom `min(height * .4, 100)` remains clear, with an additional 2 DIP gutter. Tests include pen thickness, not just centerlines.
- Small widgets scale down the glyphs; insufficient blank space suppresses decoration instead of colliding with foreground.
- Retains accent binding and local .55/.28 ink weights; no surface fill, border or shadow added by the decoration. Existing StatWidget chrome was deliberately not changed.
- None/Unknown remain empty; Gauge still overrides with exactly two primitives. Dots/Impulse/Seigaiha keep their right-lane contracts.

## Files changed by this worker

1. `src/BMachine.UI/Controls/WidgetDecoration.cs` — only Doodle render branch replaced.
2. `tests/BMachine.UI.RegressionTests/WidgetMotifTests.cs` — revised the obsolete Doodle right-lane contract to all-thirds distribution/full-width text-safe bands; retained sparse-pattern right-lane regression, ink/accent, None and Gauge tests. Added same-control resize/deterministic rerender/bounded-large-size coverage, compact and long-value safe-zone coverage, and too-small suppression coverage.
3. `DOODLE_RESPONSIVE_HANDOFF.md` — this report.

## Executed verification

TDD behavior slice:

- Before production change, revised distribution/safe-zone contract was executed against the old right-lane implementation: **3 failed / 15 passed / 18 total**. All three Doodle sizes (180×120, 240×140, 400×180) failed the new distribution assertion.
- After production change: **18 passed / 0 failed** for WidgetMotifTests.
- Added characterization/regression coverage then rebuilt the actual test project and executed combined focus: **32 passed / 0 failed / 0 skipped** for WidgetMotifTests + SakugaWidgetTests.
- Final no-build focused rerun: **28 passed / 0 failed / 0 skipped** for WidgetMotifTests. This used the test project output just rebuilt above, not a stale UI-only build.

Command from repository root (serial dotnet):

```bash
dotnet test apps/bmachine/tests/BMachine.UI.RegressionTests/BMachine.UI.RegressionTests.csproj --no-restore --filter 'FullyQualifiedName~WidgetMotifTests|FullyQualifiedName~SakugaWidgetTests' -m:1 -v:q
```

Build/test completed successfully with existing unrelated nullable/obsolete API/analyzer warnings; no compilation errors. No warning in the modified decoration/test code was reported.

## Context and boundaries

Read `t_394cf201` from the default Kanban SQLite database in `mode=ro`; no comments, writes, transitions or closure. Card explicitly requests responsive distribution/no perpetual motion and leaves combined visual verification to parent. No credentials, license codes or other profile data read/changed.

Dirty repository preserved; no reset, commit, push, deployment, daily-process termination or app startup. A repository-wide `git diff --check` found pre-existing unrelated whitespace/CRLF issues and exited 2; those were not edited. The chained verification after that check did not execute, so the final focused test was run separately and passed.

## Parent verification still required

Full build/regression suite and real Skia/Sakuga screenshot review remain parent-owned. Geometry tests establish ink-free full-width bottom bands for long Value strings, not visual glyph/font/suffix layout inspection. Review actual StatWidget layouts at compact/desktop and light/dark sizes, including long values and circular mode. No screenshot/visual parity claim is made here.

If desired density needs visual tuning, change cell spacing (48/42) or radius ceiling (9) while retaining safe bands, deterministic phase, and 80-primitive cap. This worker did not change foreground layout or existing widget border preferences.
