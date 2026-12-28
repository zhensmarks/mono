# Dynamic Island: desktop dock and daily tools

## What changes

- Keep a floating pill, not a notch. A hidden line in a top position uses the monitor work area's top edge, not the pill's larger inset. A top-docked taskbar therefore owns the space above the line. If no top area is reserved, use the top of the monitor. Keep explicit left/center/right placement. Keep Bottom Center as an intentional option. Follow changes to monitor work area without stealing focus or polling the mouse. A shell that temporarily overlays the work area (such as an auto-hidden taskbar opening) needs its own native geometry test before claiming support.
- Keep three exclusive states: line, pill, expanded. Pill shows one item at a time: a due reminder, a running focus timer, then playback, then idle time. Expanded replaces pill content rather than repeating it. One scrolling tab strip keeps navigation at the same height for all modules. Text and control size must work at compact width and common Windows scale factors; honor reduced motion and the existing Dark/Light and Sakuga palettes.

## Modules

- **Media:** display title, artist, playback state and position from the active Windows media session, with previous/play-pause/next only when that session supports them. Controls act on the user's already open player; the Island does not download, generate, or embed audio. Start the provider only when needed, accept unsupported/unavailable sessions, and unsubscribe on disable. [Windows media session API](https://learn.microsoft.com/en-us/uwp/api/windows.media.control.globalsystemmediatransportcontrolssession).
- **Lyrics:** optional user-imported local `.lrc`; match it to a track explicitly, select the active timestamp using the Windows timeline, and show a missing-file state instead of fetching or inventing lyrics. No external lyrics service or credential in the first build.
- **Minum:** opt-in schedule, configurable interval and quiet hours, persistent next reminder, snooze, and one-click acknowledgement. A due reminder is visible even while the panel is closed without opening or taking focus. Default configuration can be edited; don't start reminders before consent. No medical hydration recommendations.
- **Fokus:** configurable work/break blocks, start, pause, resume, reset, and completion notice. Count down from a deadline so closing a tab or waking from sleep doesn't stretch a session. Leave OS Do Not Disturb unchanged in the first build.
- Keep current Ringkasan/Statistik/Aktivitas content available, and don't add weather/clipboard/download providers until their behavior is specified. Avoid placeholder tabs in production.

## Acceptance gates

1. Real top taskbar and no-top-taskbar tests; then negative monitor coordinates, 125/150% scaling, and Shell taskbar relocation/auto-hide. Read geometry from the tested Windows window and capture without the user's mouse.
2. Hover enter/exit, idle line reveal, stable tabs, dark/light/Sakuga and compact cases. Capture exact package and check no clipped labels, duplicated text, or blocked neighboring controls.
3. Soundless tests use mock media metadata only; native integration test on an authorized, already open source. Local lyric parser fixtures use invented text only. Assert no lyric fetch.
4. Use a controlled clock for timer and reminder scheduling, test quiet hours, pause/resume, snooze, sleep and restart. Confirm no unnecessary timer or provider work when inactive.
5. Daily-only EXE replacement with backup after verification. NAS and PixaCompact are out of scope; do not force restart.
