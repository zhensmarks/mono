# Sakuga HOME polish handoff

## Applied (local source only)

- Read Kanban `t_e6295f42` directly through SQLite `mode=ro`; no Kanban mutation.
- `Controls/StatWidget.axaml`: replace the bar value/suffix Viewbox with `StatValuePanel`. The suffix remains 11–18 DIP instead of scaling with long numbers; its real physical gap is 6 DIP. Use live TextSecondaryBrush for suffix and label, TextPrimaryBrush for value. Bold number, SemiBold label/suffix, restrained tracking.
- `Controls/StatWidget.axaml.cs`: preferred value size bounded at 72 DIP; label 11–16, suffix 11–18. Preserve Gauge's .62 reduction and center the complete number/unit group. Preserve all properties/commands.
- New `Controls/StatValuePanel.cs`: measures the actual TextBlocks, fits only the number against available width, then arranges number and unit on their real font baselines. No negative margins, whole-group scaling, clipping masks, timers, or animations. Empty suffix consumes no gap.
- Header fixed at 28 DIP, dot and label centered; detach action enlarged 20→28 DIP, inset 17 DIP to match the content's 16 DIP padding plus 1 DIP idle outline. Explicit accessible action name. Long labels ellipsize instead of shrinking into unreadable text.
- No Dashboard, WidgetDecoration, motif geometry/alpha, Business, license, palette/service, daily instance, deployment, git stage/commit/push or profile changes. Existing transparent idle/hover/pressed chrome, accent hover, 2 DIP keyboard focus, main/detach commands and full-background rounded clipping retained.

## TDD and execution

New `tests/BMachine.UI.RegressionTests/SakugaPolishTests.cs`:

1. Four actual-template typography tests RED before production edits: baseline mismatch was -32.8/-35.19 DIP, expected ±1. GREEN after the native layout panel.
2. Two actual-template header tests RED before header edit: expected 28 DIP action, actual 20. GREEN after header correction.
3. Six cases cover 650/1200 viewport, light/dark resource sets, 24 and 12-digit values, same-control resize to 240×120 and back to 360×180, real 4–8 DIP gap, baseline ±1 DIP, readable font bounds, text layout width inside arranged bounds, bottom/right insets, live brush updates and suffix removal.
4. Updated existing `WidgetRustVariantsTests.GaugeSelectionCentersAndScalesTheNativeValue` from a Viewbox-type assertion to actual centered number+unit geometry and real gap (old control-type assertion failed after the intended replacement).

Last real focused test invocation (rebuilds regression project and dependencies; not stale `--no-build`):

```bash
dotnet test 'D:/#DATA ABENG/#PROJECT/mono/apps/bmachine/tests/BMachine.UI.RegressionTests/BMachine.UI.RegressionTests.csproj' --filter 'FullyQualifiedName~SakugaPolishTests|FullyQualifiedName~SakugaWidgetTests|FullyQualifiedName~WidgetMotifTests|FullyQualifiedName~WidgetRustVariantsTests' --no-restore -v quiet -p:WarningLevel=0 --logger 'console;verbosity=minimal'
```

Result: **82 passed, 0 failed, 0 skipped**, duration 2 seconds. Includes the existing main/detach pointer+Space keyboard, transparent/no-shadow/outline/focus, accepted motif/Seigaiha and Gauge/variant regressions. Six of these cases are newly added polish tests. No compilation errors; initial unfiltered build emitted existing repository warnings. WarningLevel=0 keeps focused execution output manageable; three existing AVLN3001 constructor warnings appeared when UI XAML rebuilt.

## Issues / parent-owned acceptance

- Tool rejects `workdir` containing `#`; use C:/Users/bengs as workdir and quoted absolute native project paths.
- `git diff --check` against already-dirty StatWidget.axaml.cs reports CRLF as trailing whitespace on pre-existing and edited additions. No line-ending normalization was performed to avoid broad dirty-file churn.
- Full Release build/full-suite and real Skia compact/desktop light/dark screenshots remain parent-owned. No screenshot or visual acceptance claimed here; layout tests are not a substitute for inspecting the complete four-widget HOME composition.
- Twelve digits are verified readable at the tested compact dimensions. Arbitrarily longer values may shrink below 16 DIP to preserve every digit; no unlimited-string readability guarantee.
- Keep exact accepted five Seigaiha circles, alpha and uniform `min(w,h)/180` unchanged during any subsequent visual pass. Do not treat this typography work as permission to redesign motifs or remove premium gates.
