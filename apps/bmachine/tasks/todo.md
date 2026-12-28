# Dynamic Island Work Hub — Task List

Implementation tasks in `plan.md`; checkboxes are not yet completed. User delegated routine choices through completion; keep checkpoints internal and continue without repeated approval unless scope/privacy/destructive/external-side-effect decision exceeds accepted design.

## Phase 0: Baseline and contracts
- [x] Task 1: Verify repo baseline and define shared IDs/settings contracts. Verify defaults/invalid config tests.
- [x] Task 2: Unify current page navigation on one catalog. Verify 8 pages and wheel wraparound.

### Checkpoint A — foundation
- [ ] Focused DynamicIsland tests pass.
- [ ] Existing 8-page UI remains in current order.

## Phase 1: Configurable navigation
- [ ] Task 3: Persist pinned/ordered tabs and add All Features launcher.
- [ ] Task 4: Add tab/widget customization controls and scoped reset.

### Checkpoint B — navigation
- [ ] All pages remain reachable; persistence/reset work; widget settings unaffected.

## Phase 2: Shortcuts
- [ ] Task 5: Define allowlisted shortcut catalog and navigation messages.
- [ ] Task 6: User-pinned shortcuts and no-focus-steal activation.

### Checkpoint C — shortcuts
- [ ] Correct routes; explicit activation; no data mutation/focus stealing.

## Phase 3: Work tracking
- [ ] Task 7: Add immutable Island activity/metric snapshot contract.
- [ ] Task 8: Surface Task Monitor active status and progress.
- [ ] Task 9: Add selectable BMachine aggregate metrics.

### Checkpoint D — tracking
- [ ] Real source state, opt-in, labeled, fresh/stale states, no polling.

## Phase 4: Trello read-only
- [ ] Task 10: Add single-owner Trello snapshot/freshness contract.
- [ ] Task 11: Render Trello counts and route to internal list.

### Checkpoint E — Trello
- [ ] Existing auth/client reused, read-only, stale/offline aware, deduped refresh.

## Phase 5: Customization and shipping
- [ ] Task 12: Consolidate customization, privacy, preview and reset.
- [ ] Task 13: Visual/accessibility/performance QA in VM.
- [ ] Task 14: Full verification, isolated release and LAN publish.

### Final checkpoint
- [ ] Build, full regression suite and target visual tests pass.
- [ ] VM runtime capture and focus/accessibility QA pass.
- [ ] Only owned/reviewed work included in commit/publish.
- [ ] GitHub push verified; LAN manifest/changelog/exe hash read back and match.
- [ ] User-facing report includes version, updated artifact location, and how to opt into features.

## Safety gates
- Do not replace/kill the user's daily BMachine instance.
- Never stage unrelated dirty changes or use `git add -A`.
- Trello MVP remains read-only. Any write action requires a new user decision.
- User data details are opt-in; previews use synthetic examples only.
- If new findings require private data, destructive action, or larger scope than approved, pause and ask once.
