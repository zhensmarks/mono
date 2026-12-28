# Sakuga implementation handoff — fallback worker

## Implemented and verified
- Native Sakuga application style in existing global resource layering, dark/light independent; manual custom colors retain precedence. Default/Ink remain intact.
- Legacy Crockford SHA256/HMAC buyer/admin validation with original compatibility material, ASCII machine normalization, Windows MachineGuid then C: volume serial fallback. No generator shipped. Offline symmetric verifier remains casual deterrence, not strong DRM.
- Central ThemeService selection/startup gate revalidates saved proof even when active style is non-premium. Flag-only, mismatched machine, missing code and unknown kind cannot unlock. Temporary missing identity preserves storage but disables premium until readable.
- Activation Settings input is masked, cleared before async submit, saved code never redisplayed; Machine ID read-only/copyable. Persistence writes disabled marker, code/kind, then enabled marker; reads back and verifies before grant. This is commit-marker protection, not a multi-key SQL transaction.
- Full/Lite/Off + reduced-motion persisted separately from entitlement/color. Lite defaults, primary clicks only; Full native buttons; Off keeps skin without FX.
- Native per-AdornerLayer/TopLevel hit-test-transparent overlay, max 2 reactions and 100ms debounce, shrink exit with original DON vector. One shared on-demand 30fps scheduler for overlay and toggle; cancel on switch/detach/minimize, no idle timer.
- Original 38 SVGs, original/reduced toggle atlases and MIT notice embedded via existing asset wildcard. SVG runtime currently lazy parses only DON; other 37 preserved but not yet reaction-selected. Painted toggle uses shared lazy reduced atlas and original above 2x DPI; native ToggleSwitch input/binding/automation retained.
- StatWidget card fill/border/shadow removed idle/hover/pressed, including detach button pressed surface. Sparse motifs and Gauge retained; old Glass/Gradient/Outline preferences no longer draw full-card rectangles. Main pointer/Space command and separate detach pointer command verified at 650/1200 widths.

## Actual focused test execution
Serial `dotnet test apps/bmachine/tests/BMachine.UI.RegressionTests/BMachine.UI.RegressionTests.csproj --no-restore -v normal --filter 'FullyQualifiedName~Sakuga|FullyQualifiedName~ApplicationAppearanceTests|FullyQualifiedName~SettingsLayoutSmokeTests|FullyQualifiedName~SettingsRailPersistenceTests|FullyQualifiedName~WrappedPanelSeparatorTests|FullyQualifiedName~DashboardNavigationInteractionTests'`

Final output: **34 passed / 0 failed / 0 skipped, 0 Error(s)**. Existing compiler/XAML/analyzer warnings remain; not a warning-free tree. Latest log named `sakuga-focused-final.log` in tool scratch/TMPDIR. Test project was rebuilt by each test command, never stale --no-build.

TDD vertical cycles observed: widget (2 failures then pass), legacy validator missing then pass, entitlement missing then pass, ThemeService constructor/gate missing (2) then pass, Settings input missing (2) then pass, bounded FX missing then pass, native host missing then pass, global button host missing then pass, painted toggle missing then pass. Additional regressions: detach pressed alpha 255 failure -> alpha 0 pass; overlay actual width 0 failure -> adorned TopLevel width pass. Persistence failure/missing-ID test added as extra regression to already passing behavior, not claimed as a new RED cycle.

## Remaining acceptance / parent review required
- Parent reserves combined full Release build, full suite, independent review and screenshots. Worker did not run app against daily DB, publish/deploy, kill daily processes, send Telegram/external messages or close task.
- No claim of all 30 component animation parity. Checkbox/radio/input/slider/progress/tab/toast/dialog-specific motion, SFX diversity, source brush two-tone shard motion and success-only feedback integration remain staged. Click feedback currently represents click, NOT async business success.
- Popup/floating inherit global tokens; actual separate-popup frame screenshots/lifecycle coverage still needed. Overlay is created on button click in native adorner layer, not preinstalled in every popup without buttons.
- Atlas native frame aesthetics/alignment need visual inspection: uses existing switch knob parent when present and fallback track rectangle otherwise. HiDPI selection >2x is initial policy, not measured optimization. No benchmark CPU/private bytes/frame p95 performed.
- Reduced-motion is an explicit setting; automatic Windows OS reduced-motion detection still needs adapter. Settings search/compact viewport existing regressions pass, but activation rows on-screen screenshot still needed.
- SQL transaction adapter (atomic three-key writes) not yet implemented; commit-last/readback fails closed and is tested.

## Render/probe instructions (parent harness)
Use isolated scratch DB/in-memory fake and TEST SECRET fixtures only; never capture a real/admin activation value. Construct `SakugaEntitlementService(fakeDb, ()=>testMachine, testSecret)` and `ThemeService(fakeDb, entitlement)`, activate public test buyer vector from SakugaLicenseTests, await `SetApplicationStyleAsync("Sakuga", false)`. SetTheme Light/Dark, clear manual overrides if testing baseline tokens. Load global BMachineDesignSystem as in HeadlessTestApp. Show real Dashboard/Settings/floating views at 650 and 1200; activation text stays masked and clears. Capture widget idle/hover/down/focus and native toggle 0/10/21/42 with Full; compare Off/reduced-motion instant terminal frame. A Button click should create SakugaFxHost in AdornerLayer with adorned TopLevel; capture at ~0/100/250/450ms. TickForTest cancels deterministically on style switch. Build harness against latest UI assembly, not stale test output.

## Exact worker changes
### Modified existing files (dirty changes preserved)
- `src/BMachine.UI/Controls/StatWidget.axaml`
- `src/BMachine.UI/Controls/WidgetDecoration.cs`
- `src/BMachine.UI/Services/ApplicationAppearance.cs`
- `src/BMachine.UI/Services/AppearancePaletteService.cs`
- `src/BMachine.UI/Services/ThemeService.cs`
- `src/BMachine.UI/ViewModels/SettingsViewModel.cs`
- `src/BMachine.UI/Views/SettingsView.axaml`
- `src/BMachine.UI/Styles/BMachineDesignSystem.axaml`

### Created source/tests
- `src/BMachine.UI/Controls/SakugaFxHost.cs`
- `src/BMachine.UI/Controls/SakugaFxState.cs`
- `src/BMachine.UI/Controls/SakugaInteraction.cs`
- `src/BMachine.UI/Controls/SakugaScheduler.cs`
- `src/BMachine.UI/Controls/SakugaToggleVisual.cs`
- `src/BMachine.UI/Services/SakugaEntitlementService.cs`
- `src/BMachine.UI/Services/SakugaLegacyKey.cs`
- `src/BMachine.UI/Services/SakugaLicenseValidator.cs`
- `src/BMachine.UI/Services/SakugaMachineIdentity.cs`
- `src/BMachine.UI/ViewModels/SettingsViewModel.Sakuga.cs`
- `tests/BMachine.UI.RegressionTests/SakugaEntitlementTests.cs`
- `tests/BMachine.UI.RegressionTests/SakugaFxTests.cs`
- `tests/BMachine.UI.RegressionTests/SakugaHostTests.cs`
- `tests/BMachine.UI.RegressionTests/SakugaIntegrationTests.cs`
- `tests/BMachine.UI.RegressionTests/SakugaLicenseTests.cs`
- `tests/BMachine.UI.RegressionTests/SakugaPersistenceTests.cs`
- `tests/BMachine.UI.RegressionTests/SakugaSettingsTests.cs`
- `tests/BMachine.UI.RegressionTests/SakugaThemeTests.cs`
- `tests/BMachine.UI.RegressionTests/SakugaToggleTests.cs`
- `tests/BMachine.UI.RegressionTests/SakugaWidgetTests.cs`

### Copied original runtime assets (41 files)
- `src/BMachine.UI/Assets/Sakuga/LICENSE-SAKUGA.txt`
- `src/BMachine.UI/Assets/Sakuga/sfx/bachi.svg`
- `src/BMachine.UI/Assets/Sakuga/sfx/basa.svg`
- `src/BMachine.UI/Assets/Sakuga/sfx/basha.svg`
- `src/BMachine.UI/Assets/Sakuga/sfx/bashi.svg`
- `src/BMachine.UI/Assets/Sakuga/sfx/bon.svg`
- `src/BMachine.UI/Assets/Sakuga/sfx/buon.svg`
- `src/BMachine.UI/Assets/Sakuga/sfx/byun.svg`
- `src/BMachine.UI/Assets/Sakuga/sfx/dododo.svg`
- `src/BMachine.UI/Assets/Sakuga/sfx/dogon.svg`
- `src/BMachine.UI/Assets/Sakuga/sfx/don.svg`
- `src/BMachine.UI/Assets/Sakuga/sfx/doon.svg`
- `src/BMachine.UI/Assets/Sakuga/sfx/fuwa.svg`
- `src/BMachine.UI/Assets/Sakuga/sfx/gachan.svg`
- `src/BMachine.UI/Assets/Sakuga/sfx/gigigi.svg`
- `src/BMachine.UI/Assets/Sakuga/sfx/gogo.svg`
- `src/BMachine.UI/Assets/Sakuga/sfx/hyun.svg`
- `src/BMachine.UI/Assets/Sakuga/sfx/hyururu.svg`
- `src/BMachine.UI/Assets/Sakuga/sfx/ka.svg`
- `src/BMachine.UI/Assets/Sakuga/sfx/kacha.svg`
- `src/BMachine.UI/Assets/Sakuga/sfx/kachi.svg`
- `src/BMachine.UI/Assets/Sakuga/sfx/kasha.svg`
- `src/BMachine.UI/Assets/Sakuga/sfx/katakata.svg`
- `src/BMachine.UI/Assets/Sakuga/sfx/kira.svg`
- `src/BMachine.UI/Assets/Sakuga/sfx/kiraan.svg`
- `src/BMachine.UI/Assets/Sakuga/sfx/kyu.svg`
- `src/BMachine.UI/Assets/Sakuga/sfx/pachin.svg`
- `src/BMachine.UI/Assets/Sakuga/sfx/patapata.svg`
- `src/BMachine.UI/Assets/Sakuga/sfx/pon.svg`
- `src/BMachine.UI/Assets/Sakuga/sfx/shakin.svg`
- `src/BMachine.UI/Assets/Sakuga/sfx/shu.svg`
- `src/BMachine.UI/Assets/Sakuga/sfx/shubaba.svg`
- `src/BMachine.UI/Assets/Sakuga/sfx/shun.svg`
- `src/BMachine.UI/Assets/Sakuga/sfx/shupa.svg`
- `src/BMachine.UI/Assets/Sakuga/sfx/shururu.svg`
- `src/BMachine.UI/Assets/Sakuga/sfx/supa.svg`
- `src/BMachine.UI/Assets/Sakuga/sfx/zubaan.svg`
- `src/BMachine.UI/Assets/Sakuga/sfx/zudon.svg`
- `src/BMachine.UI/Assets/Sakuga/sfx/zuza.svg`
- `src/BMachine.UI/Assets/Sakuga/toggle/frames-150px.webp`
- `src/BMachine.UI/Assets/Sakuga/toggle/frames-original.webp`

### This handoff
- `SAKUGA_IMPLEMENTATION_HANDOFF.md`

## Kanban comment delivery blocker
Attempted `hermes kanban comment t_6bd78e09 --author default ...` but runtime rejected: `delegate_task child contexts cannot mutate Kanban tasks via the CLI`. Did not bypass child-context controls. Parent must post this exact result and read back:

> Fallback delivered SAKUGA_IMPLEMENTATION_HANDOFF.md: native Sakuga dark/light global layer, preserved legacy verifier, fail-closed startup/selection proof gate, masked activation/Machine ID, independent persisted Full/Lite/Off/reduced-motion, bounded native DON overlay and shared on-demand scheduler, lazy painted toggle atlas, fully transparent StatWidget main/detach states. Serial focused regression build/test: 34 passed, 0 failed, 0 skipped, 0 Error(s), existing warnings remain. Original 41 runtime assets and MIT notice copied. Dirty changes preserved. Parent still owns combined Release/full suite/review/screenshots and task transition; no claim all 30 effects. No publish/deploy/daily kill/external send/profile config changes. Remaining gaps are in handoff. Keep task blocked assignee bmachine until parent verification.

## Issues
- Original primary worker failed before writing due provider HTTP403; fallback source implementation succeeded. No profile/token changes.
- Tool workdir rejects # characters: serial commands use approved simple C:/Users/bengs workdir then quoted cd into real repo.
- Sensitive-source read filtering was initially incomplete for a multiline legacy constant. Do not copy/forward raw earlier tool output; compatibility material remains private source and is omitted from this handoff/tests/results. Key was not rotated.
