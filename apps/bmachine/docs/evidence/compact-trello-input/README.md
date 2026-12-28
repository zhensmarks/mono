# Compact Trello interaction evidence

Skia-backed Avalonia headless renders of compiled controls using synthetic data; not desktop or monitor-DPI screenshots. `CompactTrelloInputTests` isolates application data before constructing windows or view models. No Trello credentials, clipboard actions, sign-out, restart or publish.

| Case | Reproduction and result |
|---|---|
| Editing, Revision, Late separators | Resize from 720×450 to 288×216 with 1.5× layout scale (192×144 logical viewport). Before, the long separator label's right edge was at x=7,537.5 in all three. After, it stays inside the window, ellipsizes and retains the full string in the tooltip. Compare `before-editing-separator.png` with `Editing-separator.png`, `Revision-separator.png`, `Late-separator.png`. |
| All three lists, commit and Escape | Pointer press/move actually swaps two cards in memory; release commits the local position. Escape before release restores order and position. Both clear the ghost/drop line and return keyboard focus to the card. Previously focus was lost in all six cases. `editing-reorder-preview.png` is before release. |
| Compact comment window | Space opens the composer, text input enters a long draft, 220→540→220 height preserves draft and focus; Enter triggers exactly one launch click and clears the local draft. `compact-composer.png`. No assertion of remote delivery. |
| Nested popup and dialogs | Right-click opens the compiled Explorer context menu on an isolated anchor; Right/Down/Enter activate the Date leaf once, close both levels and restore focus. F4 opens the icon pack in a real modal picker; Escape closes only the popup, then a second Escape closes the dialog and restores owner focus. `icon-pack-dialog.png` renders the dialog surface, not a separate popup window. A pointer click on Done closes the real Explorer settings modal at its minimum bounds. |

Full `BMachine.UI.CompactPixelTests` project: **39 passed, 0 failed, 0 skipped** (13 new cases). Native Avalonia controls received headless pointer/keyboard events; none of the interaction results relies solely on a command binding or a manually raised click. The menu test does not run an Explorer filesystem session.

Re-run from `apps/bmachine` with an empty `BMACHINE_APPDATA_ROOT` and a unique `--artifacts-path`. Set `BMACHINE_VIEW_EVIDENCE` to a separate directory to emit current PNGs. The `before-` capture is intentionally not regenerated.
