# Seigaiha uniform responsive scaling handoff

## Outcome

Implemented only the requested responsive scale adaptation of the accepted exact Rust five-circle Seigaiha. The old fixed-scale caveat in `SEIGAIHA_EXACT_RUST_HANDOFF.md` is superseded by this handoff.

- Shared scalar: `Math.Min(Bounds.Width, Bounds.Height) / 180`, with reference widget 240x180.
- Both ellipse radii and the 1.5 DIP reference stroke use that same scalar; no independent X/Y scale, width-only ratio, or arbitrary maximum cap.
- Lower-right anchor stays at actual `(w,h)`, radii 28/52/76 multiplied by scale; opacities .22/.20/.18 unchanged.
- Upper-left anchor stays at actual `(0,0)`, radii 20/40 multiplied by scale; opacities .18/.15 unchanged.
- Exactly five unfilled native `DrawEllipse` calls. Source alpha is applied once, before the general background-ink multiplier. Current Accent preserved.
- Existing rounded outer border remains the only clipping owner. No tile, wallpaper, central arch, internal crop band, new fill, or shadow.
- Doodle, Rust Doodle, Dots, Impulse, None, Gauge, explicit surfaces and widget XAML untouched by this task. Existing width/height <4 guard retained.

## Read-only source/context

Read Rust `apps/bmachine-rs/ui/design.slint:2397-2415`, current WidgetDecoration, WidgetMotifTests and exact-Rust handoff before editing. Read default `C:/Users/bengs/AppData/Local/hermes/kanban.db` with SQLite URI `mode=ro`: task `t_e0481d00`, title `Seigaiha Rust uniform responsive scaling`, status blocked at read; no comments. Body confirms the shared min-dimension scale and parent build/Skia reservation. No Kanban writes.

The loaded parity skill's obsolete tiled-Seigaiha instruction is overridden by this explicit task and accepted source geometry. No profile/skill writes were made.

## TDD and verification

1. Replaced the obsolete fixed-scale test with the uniform-scale contract BEFORE production edits. Kept ordered native bounds, round circles, no brush fill, accent, scaled stroke, effective source alpha and no internal clipping assertions.
2. RED: 6 failed / 3 passed / 0 skipped / 9 total. Expected failures were radius/bounds differences from the still-fixed scale=1 renderer; no compiler errors.
3. Production change: only Seigaiha scale initialization and its explanatory comment.
4. GREEN: 9 passed / 0 failed / 0 skipped.
5. Added coverage for same-control resize/back and repeatability, tiny guard, and an actual headless StatWidget/window using finite native decoration Bounds through resize. These exercise the same implemented contract without additional production changes.
6. Final combined focused Release run: **72 passed / 0 failed / 0 skipped**, rebuilding the test project and dependencies; **0 compiler errors**. Final log has 14 unrelated existing warning lines (not warning-free).

Explicit size cases: reference 240x180 => 1; doubled 480x360 => 2; wide 1200x180 => 1; tall 240x900 => 240/180; legacy 180x120, 240x140, 400x180, 1200x240 with updated scale expectations; 4x4 => 4/180 with finite geometry/stroke. Below-4/zero sizes draw nothing.

Executed serial focused command (no stale `--no-build`):

```bash
export TMPDIR='C:/Users/bengs/AppData/Local/hermes/cache/scratch'
export TEMP="$TMPDIR" TMP="$TMPDIR"
dotnet test 'D:/#DATA ABENG/#PROJECT/mono/apps/bmachine/tests/BMachine.UI.RegressionTests/BMachine.UI.RegressionTests.csproj' -c Release --filter 'FullyQualifiedName~WidgetMotifTests|FullyQualifiedName~WidgetRustVariantsTests' --no-restore -m:1 -v minimal
```

Logs in `C:/Users/bengs/AppData/Local/hermes/cache/scratch/`:
- `seigaiha-uniform-red.log`
- `seigaiha-uniform-green.log`
- `seigaiha-uniform-final.log`

## Files changed by this task

- `src/BMachine.UI/Controls/WidgetDecoration.cs`
- `tests/BMachine.UI.RegressionTests/WidgetMotifTests.cs`
- `SEIGAIHA_UNIFORM_HANDOFF.md` (new)

## Parent reservations / limitations

Full app build, full regression suite, actual Skia/native renders and visual inspection remain reserved for parent. Drawing-contract tests and headless native layout do not establish pixel/screenshot parity. No deployment, publish, push, daily-process kill, secret/license/profile change or unrelated dirty-worktree cleanup. The workspace was already extensively dirty; preserved other work.
