# Implementation Plan: Dynamic Island Work Hub

## Overview
Bangun Island yang lebih berguna untuk kerja: tab dan shortcut pilihan, pill Task Monitor/metrik BMachine, ringkasan Trello read-only, dan satu area kustomisasi. Semua halaman lama tetap bisa dicapai. User telah menyetujui arah dan menyerahkan pilihan detail rutin kepada agent; checkpoint berikut adalah quality gate internal, bukan jeda minta izin.

## Spec and capability map
- `docs/superpowers/specs/2026-12-26-dynamic-island-work-hub-map.md`
- `docs/superpowers/specs/2026-12-26-dynamic-island-work-hub-design.md`
- `docs/superpowers/specs/island-navigation.md`
- `docs/superpowers/specs/island-shortcuts.md`
- `docs/superpowers/specs/island-tracking.md`
- `docs/superpowers/specs/island-trello.md`
- `docs/superpowers/specs/island-customization.md`

## Working-tree guard
Repo saat plan dibuat sudah memiliki perubahan/untracked di luar scope Island, termasuk `DashboardViewModel.cs`, `BaseTrelloListViewModel.cs`, `UnifiedTrelloViewModel.cs`, `MantraDataViewModel.cs`, `MantraDataViewModel.Robot.cs`, `SettingsViewModel.DynamicIsland.cs`, dan `SettingsView.axaml`. Sebelum implementasi baca ulang `git status` dan targeted diff; pertahankan baseline yang ada, jangan reset/revert atau stage file itu kecuali diff baru buatan task dan terisolasi. Dynamic Island runtime files yang diperiksa masih bersih.

## Architecture decisions
- Persist stable, validated IDs in additive DB settings via `DynamicIslandService`; no arbitrary bindings/commands/formulas.
- Single page catalog drives tab toolbar, wheel, hidden-page fallback and All Features launcher.
- Pinned pages/shortcuts are user-controlled. Unpinned pages remain reachable. At least one page stays pinned.
- Tracking crosses feature boundaries as typed immutable snapshots, pushed only on source changes; no blanket polling.
- Existing Task Monitor/feature VM owns data/actions. Island only renders summary and opens the owner UI.
- Trello reuses existing VM/client/secure credentials; read-only. Only user navigation/refresh may request a deduped refresh when snapshot is unknown or older than 60 seconds. No startup or background poll.
- Shortcut to inactive Dashboard defaults to non-activating; if OS/Avalonia can't reliably do this, show explicit activate affordance instead of stealing focus.
- Privacy default: aggregate counts/progress only; identifying task/card/file/clipboard details off unless user opts in.
- No new package, backend service, or DB table. Existing widget hidden setting remains untouched by new reset options.

## Task list

### Phase 0: baseline and contracts

#### Task 1: Verify repo baseline and define shared IDs/settings contracts
**Description:** Re-read the current diff in every touched/overlapping file. Define typed page/shortcut/metric IDs, normalizers and versioned config DTOs, with safe defaults; keep old hidden-widget settings independent.
**Acceptance:**
- [ ] Existing user changes are identified and preserved; no broad staging/revert.
- [ ] Invalid/unknown/duplicate IDs normalize safely and preserve reachability.
- [ ] New setting keys are additive and absent keys behave like current default UI.
**Verification:** add pure tests first (RED), run them, implement contract, focused tests.
**Dependencies:** None.
**Files likely touched:** DynamicIslandAppearance.cs, IslandWidgets.cs or new Island catalog/config classes, DynamicIslandTests.cs.
**Estimated scope:** M.

#### Task 2: Unify current page navigation on one catalog
**Description:** Replace separate hard-coded DailyPages and toolbar routes with one typed page catalog without adding user settings yet; preserve all eight pages and current default ordering.
**Acceptance:**
- [ ] Toolbar, wheel, active-page logic and page labels use same stable IDs.
- [ ] Wheel wraparound and all existing navigation tests pass.
- [ ] No page disappears and active page remains valid.
**Verification:** focused DynamicIsland tests + UI build.
**Dependencies:** Task 1.
**Files likely touched:** DynamicIslandSurface.axaml(.cs), DynamicIslandViewModel.DailyTools.cs, catalog file, DynamicIslandInteractionTests.cs.
**Estimated scope:** M.

### Checkpoint: page catalog
- [ ] Focused DynamicIsland tests pass.
- [ ] Existing 8-page UI remains at baseline order.

### Phase 1: configurable navigation

#### Task 3: Persist pinned/ordered tabs and add All Features launcher
**Description:** Add pin/unpin/reorder management and launcher listing unpinned pages. Ensure at least one pinned page; choose deterministic fallback if active page is unpinned.
**Acceptance:**
- [ ] User can pin/unpin/reorder tabs and changes survive service reload/restart.
- [ ] Hidden pages remain openable through All Features.
- [ ] Wheel follows pinned order; wheel/toolbar/launcher never drift apart.
- [ ] Config corruption falls back safely; reset restores default order.
**Verification:** parser/persistence tests and Avalonia interaction/layout tests at Compact/Normal/Large.
**Dependencies:** Task 2.
**Files likely touched:** DynamicIslandViewModel.Widgets.cs or new config partial, DynamicIslandService.cs, DynamicIslandSurface.axaml(.cs), SettingsViewModel.DynamicIsland.cs, SettingsView.axaml, tests.
**Estimated scope:** L; split settings UX into Task 4 if more than five files needed.

#### Task 4: Add tab and widget customization controls
**Description:** Provide accessible settings for pinned tab selection/order, existing widget toggles, and per-category reset without resetting old position/opacity/media preferences.
**Acceptance:**
- [ ] New choices are visible in Settings and preview updates.
- [ ] Reset new navigation/widget settings only when chosen; legacy options unchanged.
- [ ] Keyboard/accessibility labels exist and UI fits existing Settings navigation.
**Verification:** Settings/DynamicIsland persistence tests, focused UI build/tests.
**Dependencies:** Task 3.
**Files likely touched:** SettingsViewModel.DynamicIsland.cs, SettingsView.axaml, DynamicIslandService.cs, tests.
**Estimated scope:** M.

### Phase 2: shortcuts

#### Task 5: Define allowlisted shortcut catalog and navigation messages
**Description:** Enumerate existing valid BMachine and Trello destinations, map to typed IDs and existing navigation receivers; create explicit, documented route contract if existing messages cannot express a destination safely.
**Acceptance:**
- [ ] IDs map only to known pages/routes; unknown routes do nothing and return feedback.
- [ ] Trello Editing/Revision/Late maps to correct UnifiedTrello tab.
- [ ] Opening route cannot trigger write/action commands.
**Verification:** unit tests for every mapping, invalid ID and no-side-effect.
**Dependencies:** Task 2.
**Files likely touched:** new shortcut catalog/message, DashboardViewModel integration (preserve dirty baseline), tests.
**Estimated scope:** M.

#### Task 6: User-pinned shortcuts and no-focus-steal activation
**Description:** Render a bounded set of pinned quick actions plus All Features overflow. Dispatch through navigation contract. If Dashboard is not active, default non-activating; where reliable non-activating open is unsupported, require a second explicit activation.
**Acceptance:**
- [ ] Shortcuts are customizable, persist, and unpinned entries remain discoverable.
- [ ] Existing app retains foreground on default shortcut behavior.
- [ ] Explicit activation opens target, and no action changes Trello/business data.
**Verification:** headless route tests; Windows VM foreground/focus test; capture without physical user's mouse/keyboard.
**Dependencies:** Task 5.
**Files likely touched:** DynamicIslandSurface.axaml(.cs), DynamicIslandService.cs, SettingsViewModel.DynamicIsland.cs, SettingsView.axaml, tests.
**Estimated scope:** L; separate persistence settings from surface if >5 files.

### Checkpoint: navigation + shortcuts
- [ ] All pages remain discoverable.
- [ ] Shortcut targets correct and do not steal focus or mutate data.
- [ ] Focused tests and build pass.

### Phase 3: work tracking

#### Task 7: Add immutable Island activity/metric snapshot contract
**Description:** Define typed snapshot with source ID, label, value, availability/freshness and optional progress. Add publisher/subscriber lifecycle without static service locator or global timer.
**Acceptance:**
- [ ] Unknown/empty/unavailable/stale differ from numeric zero.
- [ ] No identifying data required in snapshot by default.
- [ ] Disabled/unsubscribed source performs no updates.
**Verification:** unit tests for snapshot normalization/lifecycle using fake source.
**Dependencies:** Task 1.
**Files likely touched:** new snapshot/interface, DynamicIslandViewModel partial, DynamicIslandService, tests.
**Estimated scope:** M.

#### Task 8: Surface Task Monitor active status and progress
**Description:** Connect existing `DashboardViewModel.TaskMonitor` state/event to snapshot contract; render compact active task count, safe short status/progress, tap to open Task Monitor.
**Acceptance:**
- [ ] Real task start/progress/finish/failure changes pill state accurately.
- [ ] Empty, indeterminate, stale, and failed states render distinctly.
- [ ] Names/paths are hidden by default; tap opens monitor without cancelling.
**Verification:** deterministic fake task event tests; Avalonia render/interaction tests; focused and full regression suite.
**Dependencies:** Task 7, Task 6 (route to monitor).
**Files likely touched:** DashboardViewModel.TaskMonitor wiring (preserve user edits), DynamicIsland service/VM/surface, tests.
**Estimated scope:** L; split contract wiring/render if >5 files.

#### Task 9: Add selectable BMachine aggregate metrics
**Description:** Publish allowlisted dashboard stats, Mantra Data photo-match counts, and Robot batch summary as opt-in aggregates; never query feature modules periodically.
**Acceptance:**
- [ ] Displayed numbers match their owning view model.
- [ ] User selects a labeled metric; disabled source unsubscribes; unavailable != zero.
- [ ] Robot interaction stays read-only and never arms live dispatch.
**Verification:** source-to-snapshot unit tests for all metrics; disabled-source zero-update test; regression tests.
**Dependencies:** Task 7.
**Files likely touched:** Dashboard/MantraData VM publishers (check dirty diffs first), snapshot contract, DynamicIsland settings/VM/surface, tests.
**Estimated scope:** L; implement Dashboard stats and MantraData/Robot in separate subtask if needed.

### Checkpoint: tracking
- [ ] Task Monitor current state is visible and tap opens owner details.
- [ ] Aggregate metrics are labeled, opt-in and source-correct.
- [ ] No polling or private detail by default.

### Phase 4: Trello read-only

#### Task 10: Add single-owner Trello snapshot/freshness contract
**Description:** Expose safe aggregate summaries and last successful refresh time from existing UnifiedTrello/list VMs. The Island may request refresh when user navigates/presses refresh if snapshot unknown or older than 60s; dedupe while IsRefreshing and retain stale state on error.
**Acceptance:**
- [ ] No credentials/config causes no request and displays Settings guidance.
- [ ] Island reuses existing VM/client, no timer or API client duplicate.
- [ ] Startup does not request Trello; navigation/action only; request deduped and stale/offline labeled.
**Verification:** fake service tests for unknown/fresh/stale/refreshing/offline; no live user board/API.
**Dependencies:** Task 7.
**Files likely touched:** BaseTrelloListViewModel and UnifiedTrelloViewModel (preserve existing dirty work), Trello summary DTO, DynamicIslandService, tests.
**Estimated scope:** L.

#### Task 11: Render Trello counts and route to internal list
**Description:** Add user-selectable Editing/Revision/Late summary and optional user-opted card summaries; default no card title. Tap opens internal Trello list.
**Acceptance:**
- [ ] Counts/due/checklist state match selected source list.
- [ ] Read-only UI; no write APIs invoked.
- [ ] Click opens correct internal tab and preserves user's foreground by default.
- [ ] Offline/stale/empty/config-missing states clear.
**Verification:** mock Trello states, Avalonia interaction tests, focused/full regression.
**Dependencies:** Tasks 5, 6, 10.
**Files likely touched:** snapshot/catalog, DynamicIslandSurface.axaml(.cs), settings VM/view, tests.
**Estimated scope:** L.

### Phase 5: customization, QA and release

#### Task 12: Consolidate user-facing customization and reset/privacy controls
**Description:** Bring tab, shortcut, pill, metric, Trello and privacy source controls into Settings with preview and category-specific reset. This integrates controls introduced earlier rather than duplicate editors.
**Acceptance:**
- [ ] User can turn every source/tab/shortcut off and re-enable it.
- [ ] Sensitive detail remains off unless opted-in.
- [ ] Reset does not touch legacy geometry/media/widget preferences outside the selected category.
- [ ] Missing/corrupt config migrates/falls back without hiding old pages.
**Verification:** Settings persistence, preview, reset, invalid config tests; full regression.
**Dependencies:** Tasks 4, 6, 9, 11.
**Files likely touched:** SettingsViewModel.DynamicIsland.cs, SettingsView.axaml, DynamicIslandService.cs, tests.
**Estimated scope:** L.

#### Task 13: Visual/accessibility/performance QA in VM
**Description:** Verify surface in app across Compact/Normal/Large and 100%/150% DPI, keyboard access, focus rules, offline/stale states, existing media/lyrics and reduce-motion behavior.
**Acceptance:**
- [ ] No clipping/overlap, hidden-only page remains discoverable, labels/accessibility names present.
- [ ] Disabled data sources create no refresh/poll; no UI lag from updates.
- [ ] Screenshots captured from dev PID only; user physical input not used.
**Verification:** run QA harness/tests and capture screenshot report.
**Dependencies:** Tasks 1-12.
**Files likely touched:** regression test files and, only if defects found, corresponding owned feature files.
**Estimated scope:** M.

#### Task 14: Full verification, isolated release and LAN publish
**Description:** Re-check worktree, build/test exact approved source, runtime verify, commit only owned files, bump MINOR version (new user-facing capability), publish to LAN update server and verify exact NAS/local manifest and payload SHA-256. Do not deploy directly to daily instance.
**Acceptance:**
- [ ] UI build and full regression suite pass; relevant AvatarPixel tests pass.
- [ ] VM runtime visual QA passes and app window handle is valid.
- [ ] No unreviewed unrelated dirty runtime files are included; publish uses isolated reviewed source if required by mono-publish-guard.
- [ ] Manifest version matches FileVersion; NAS payload SHA matches locally built exe; changelog contains new notes.
- [ ] Git remote contains intended commit; no CI polling (billing locked).
**Verification:** actual build/test logs; VM capture; PowerShell read-back of manifest/version/file hash; `git ls-remote` equality.
**Dependencies:** Task 13.
**Files likely touched:** owned source/tests, `apps/bmachine/src/BMachine.App/BMachine.App.csproj` via publish script, update notes/manifest/changelog generated artifacts.
**Estimated scope:** L.

## Checkpoints
### Checkpoint A — after Task 4
- [ ] Page catalog, persistent tab choices, All Features and reset work.
- [ ] Existing page/widget tests pass.
### Checkpoint B — after Task 6
- [ ] Shortcut set is useful and can navigate without stealing focus or mutating data.
### Checkpoint C — after Task 9
- [ ] BMachine work status and metrics use real source state, opt-in, no polling.
### Checkpoint D — after Task 11
- [ ] Trello source works read-only, stale/offline aware, no duplicate refresh.
### Checkpoint E — after Tasks 12-14
- [ ] Full customization, accessibility, runtime QA, release/publish verified.

## Risks and mitigation
| Risk | Impact | Mitigation |
|---|---|---|
| Current worktree contains unrelated active changes in Trello/Dashboard/Mantra/Settings | High | Re-read diffs; preserve baseline; isolate release and never stage broad paths. |
| Main shell focus stolen on shortcut | High | Non-activating default; explicit activation fallback; test Windows foreground. |
| Trello refresh races or extra network load | Medium | Existing VM owns refresh, 60s freshness, dedupe, no Island polling/startup request. |
| Private card/task/file details exposed in always-on-top pill | High | Aggregate-first; identifying details opt-in and off by default. |
| Dynamic Island toolbar too crowded | Medium | Pin cap chosen to fit, All Features overflow keeps discoverability. |
| Metrics source VM lifetime differs from Island | Medium | Typed snapshot/event lifecycle; subscribe only while source enabled; test detach/re-attach. |
| Settings migrations reset existing preferences | High | Additive keys; missing new keys default without touching old keys; reset scoped by category. |
| Existing multi-module changes overlap current dirty files | High | Inspect targeted diff before touching; split commits by owned files; never revert sibling work. |

## Open questions
None blocking under the accepted delegation. Exact pinned cap, visual affordance and snapshot DTO fields are implementation choices constrained by usability/privacy criteria.

## Approval
Direction/capability map and module order approved by user. User delegated routine decisions and asked for final working goal, not intermediate design approvals; checkpoint gates are internal verification.