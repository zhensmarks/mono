# Sakuga continuation handoff

## Delivered
- Read-only `hermes kanban context t_fdadf594` confirmed blocked/assignee bmachine and outline-only priority. No Kanban mutations attempted.
- HOME StatWidget main has persistent 1 DIP SeparatorBrush dynamic-resource line, widget Color accent on hover, 2 DIP BorderFocusBrush focus. Main and detach stay transparent/no shadow idle/hover/pressed/focus. Detach now has an actual 2 DIP template focus cue. Existing labels, motifs/gauge, input and separate commands preserved.
- Native automatic reduced-motion adapter uses Windows `SystemParametersInfoW(SPI_GETCLIENTAREAANIMATION)` with out 32-bit BOOL. Explicit reduction always wins; unavailable native API/policy fails safe. Queried on interactions/active scheduler frames only; no idle polling or OS-event subscription. Overlay cancels, toggle settles immediately when reduction/Off takes effect during activity. Explicit stored setting remains independent and unchanged.
- Original vector click SFX variety: primary/Action DON, ordinary buttons PON, native TrelloBoardTab/tabHeader SHUN, explicit `sakugaCopy` marker KACHI. Four-entry allowlisted lazy geometry cache, original shapes, bounded two-reaction/100ms debounce/450ms lifetime and shared scheduler retained. RadioButton.TrelloBoardTab explicitly opted in (base Button selector does not match derived style key). Click feedback is NOT confirmation of asynchronous operation success.

## Real TDD/test results
Each command rebuilt the regression test project; no stale `--no-build` execution.
- Widget contract RED: 4 failures (expected thickness 1, actual 0); GREEN: 4 passed at 650/1200 × Light/Dark. Actual main/detach templates, pointer hover/down/up, Space commands, keyboard focus, live SeparatorBrush replacement, zero alpha/shadows verified. Template transitions disabled in tests only for deterministic settled-state assertions.
- Motion policy: initial missing-type compile rejection, then executable RED 3 failed / 5 passed against minimal explicit-only policy; GREEN 8 passed, including native Windows query and API-unavailable fallback.
- Active overlay reduction RED 1 failed (still scheduled), GREEN combined policy/host 9 passed.
- Active toggle reduction RED 1 failed / 1 passed (frame 42 rather than 0), GREEN 2 passed.
- SFX RED 4 failed (no LastWord); GREEN SFX+bounded state 5 passed. Native RadioButton tab follow-up RED 1 failed / 3 passed (no host), explicit style opt-in passed in final combined run.

Final command:
```text
dotnet test apps/bmachine/tests/BMachine.UI.RegressionTests/BMachine.UI.RegressionTests.csproj --no-restore -v minimal --filter 'FullyQualifiedName~Sakuga|FullyQualifiedName~ApplicationAppearanceTests|FullyQualifiedName~WrappedPanelSeparatorTests|FullyQualifiedName~DashboardNavigationInteractionTests|FullyQualifiedName~SettingsLayoutSmokeTests'
```
**40 passed / 0 failed / 0 skipped**, compiler error lines **0**. Final log contains 220 existing warning lines; not warning-free. `git diff --check` passed for touched tracked XAML files (whole dirty tree not claimed clean).
Logs: `C:/Users/bengs/AppData/Local/hermes/cache/scratch/sakuga-continuation/sakuga-continuation-focused-final.log`; RED/GREEN intermediate logs alongside it. Runtime TMPDIR unexpectedly pointed at Local/Temp; verification logs moved into Hermes scratch before delivery.

## Exact continuation files
Modified (all existing dirty work preserved):
- `src/BMachine.UI/Controls/StatWidget.axaml`
- `src/BMachine.UI/Controls/SakugaFxHost.cs`
- `src/BMachine.UI/Controls/SakugaFxState.cs`
- `src/BMachine.UI/Controls/SakugaInteraction.cs`
- `src/BMachine.UI/Controls/SakugaToggleVisual.cs`
- `src/BMachine.UI/Styles/BMachineDesignSystem.axaml`
- `tests/BMachine.UI.RegressionTests/SakugaWidgetTests.cs`
- `tests/BMachine.UI.RegressionTests/SakugaHostTests.cs`
- `tests/BMachine.UI.RegressionTests/SakugaToggleTests.cs`
Created:
- `src/BMachine.UI/Services/SakugaMotionPolicy.cs`
- `tests/BMachine.UI.RegressionTests/SakugaMotionPolicyTests.cs`
- `tests/BMachine.UI.RegressionTests/SakugaSfxVarietyTests.cs`
- `SAKUGA_CONTINUATION_HANDOFF.md`
Procedural memory: updated default profile's `avalonia-slint-ui-parity/references/sakuga-native-parity.md` for revised outline contract, Windows accessibility policy and real RadioButton style-key pitfall; no other profile touched.

## Parent remaining acceptance
- Parent owns combined full Release build/full suite/render/review and Kanban transition. Worker did not run full suite or inspect screenshots. Actual template assertions are not a screenshot/animation-aesthetics claim.
- Toggle original atlas alignment and HiDPI frame aesthetics remain unchanged/unverified. No atlas-correction claim. Native adapter has executed safely on this Windows host; actual Settings OS toggle experiment and per-platform policy beyond Windows remain parent/native QA work.
- `sakugaCopy` is tested as an explicit opt-in marker but not added to existing real copy controls in this slice. Most ordinary buttons now visibly select PON; primary controls DON; actual native board tabs SHUN. No success-only async completion feedback. Selective copy integration should use explicit classes, never inspect command names/content/secret payloads.
- Other component effects/full 30-component parity, animated two-tone shard motion, CPU/private-byte/frame-p95 benchmarks, floating/popup screenshots remain backlog from prior handoff.
- Premium/legacy validators, input payloads and license material untouched; no secrets printed/rotated. No publish/deploy/daily kill/push/external messages/config writes.

## Parent Kanban comment suggestion
> Continuation delivered SAKUGA_CONTINUATION_HANDOFF.md. Persistent 1 DIP dynamic line/hover accent/focus 2 DIP, transparent main/detach all tested states at 650/1200 light/dark; native Windows automatic reduced-motion + mid-animation cancel/settle; bounded original DON/PON/SHUN/KACHI click selection and actual RadioButton tab opt-in. Final focused serial rebuild/test 40 passed, 0 failed, 0 skipped, no compiler errors, existing warnings. Parent full build/render/review pending. Atlas alignment unchanged; not all 30 effects; no daily deployment or secret changes.
