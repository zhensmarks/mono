# Seigaiha exact Rust geometry handoff

## Outcome

Replaced the tiled-wave interpretation with the five border-only corner circles from `apps/bmachine-rs/ui/design.slint:2397-2415`.

At scale 1:
- Lower-right center `(Bounds.Width, Bounds.Height)`: radii 28 / 52 / 76 DIP, opacities 0.22 / 0.20 / 0.18.
- Upper-left center `(0, 0)`: radii 20 / 40 DIP, opacities 0.18 / 0.15.
- All five are native `DrawEllipse(null, pen, center, radius, radius)` calls, with current Accent and 1.5 DIP pen thickness.
- Dedicated Seigaiha path runs after Gauge override and explicit surface rendering, BEFORE the general 0.22 background-ink multiplier. No double opacity.
- Removed the old Seigaiha tiled-wave branch completely. Doodle, Rust Doodle, Dots, Impulse, None, Gauge and explicit surfaces otherwise unchanged.
- No new clip, text exclusions, fill, shadow, internal stripe or giant central arches. Existing rounded StatWidget outer border remains the only clip owner; Outline remains transparent.

## Scale caveat (do not overclaim)

Rust declares an explicit `scale: 1` input at design.slint:2271, supplied by AppWindow/card-scale. Inspection of C# StatWidget, WidgetDecoration and UI bindings found no existing CardScale/density-scale property or binding. This patch therefore intentionally uses Rust's default scale 1 and fixed DIP radii independent of Bounds. Avalonia handles display DPI normally; this is not Rust's fluid AppWindow card-scale. No width-ratio scale was invented. Exact parity is established for the requested scale-1 geometry/alpha contract; non-unit Rust fluid scaling is not implemented or claimed.

## Read-only Kanban context

Read `t_59ad95b6` from default `kanban.db` through SQLite URI `mode=ro`. Title: `Restore Seigaiha exact Rust corner circles`; status at read: blocked. Task/body confirmed five circles, source alpha, outer-only clip, RED/GREEN, parent render/build reservation and local-only scope. No Kanban writes.

## TDD and actual execution

1. Replaced ONLY the obsolete Seigaiha repeated-tile assertion in WidgetMotifTests with exact five-draw bounds, circle dimensions, unfilled brush, 1.5 pen, accent, cumulative opacity and no internal clipping assertions at 180x120 / 240x140 / 400x180 / 1200x240.
2. RED: focused exact contract failed **4 / 4**, expected five shapes but actual tiled renderer emitted 35 / 35 / 42 / 70 (size-dependent). Production patch followed this observed failure.
3. First combined run: **58 passed / 4 failed** solely because DrawingContext records DrawEllipse as PlatformGeometry rather than retaining EllipseGeometry public wrapper type. Corrected the test's wrapper-type assumption to equal width/height; exact ordered bounds and all other requirements retained.
4. Final Release focused serial run: **62 passed / 0 failed / 0 skipped**, rebuilding test project and dependencies (no --no-build). No compiler errors; unrelated existing nullable/obsolete/analyzer warnings remain.

Executed command:

```bash
export TMPDIR='C:/Users/bengs/AppData/Local/hermes/cache/scratch'
export TEMP="$TMPDIR" TMP="$TMPDIR"
dotnet test 'D:/#DATA ABENG/#PROJECT/mono/apps/bmachine/tests/BMachine.UI.RegressionTests/BMachine.UI.RegressionTests.csproj' -c Release --filter 'FullyQualifiedName~WidgetMotifTests|FullyQualifiedName~WidgetRustVariantsTests' --no-restore -m:1 -v minimal
```

Logs under `C:/Users/bengs/AppData/Local/hermes/cache/scratch/`:
- `seigaiha-exact-red.log`
- `seigaiha-exact-green.log` (intermediate wrapper-type failure)
- `seigaiha-exact-final.log` (62 passing)

Shell initially supplied `/tmp` instead of documented scratch TMPDIR, so the first RED log landed in local Temp; moved it to documented scratch and explicitly pinned TMPDIR/TEMP/TMP for subsequent runs. No temporary probe remains under system Temp from this log.

## Files changed by this task

- `src/BMachine.UI/Controls/WidgetDecoration.cs`
- `tests/BMachine.UI.RegressionTests/WidgetMotifTests.cs`
- `SEIGAIHA_EXACT_RUST_HANDOFF.md` (new)

## Parent verification / limitations

- Full app build, full regression suite and actual Skia/native visual inspection are reserved for parent, not performed here. Passing drawing-contract tests do not claim screenshot/pixel parity, including possible cross-renderer stroke-edge differences.
- Workspace was extensively dirty before edits; preserved unrelated changes. Global `git diff --check` returned existing whitespace/CRLF problems in unrelated files; did not fix them.
- No deployment/publish/push, daily-process kill, secret/license change, or profile/skill write.
- Loaded parity skill contains an obsolete instruction to use tiled Seigaiha; explicit task and actual Rust source override it. Did not modify profile skills because this task forbids profile writes. Parent should avoid reintroducing that stale interpretation.
