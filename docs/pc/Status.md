---
type: status
project: "[[projects/ideas/Amir_Lab/README|Amir Lap]]"
tags:
  - project/amir-lap
  - project/pc-tools
  - document/status
created: 2026-12-15
updated: 2026-12-15
status: active
current_version: "1"
current_checkpoint: "1.1"
aliases:
  - PC Tools Status
related:
  - "[[projects/ideas/Amir_Lab/docs/pc/Roadmap|PC Tools Roadmap]]"
  - "[[projects/ideas/Amir_Lab/docs/pc/progress|PC Tools Progress]]"
---

# PC Tools Status

**Last updated:** 2026-12-16 (0.13.0 released)

**State:** Versions 1 (Who has it? and the PC panel), 2 (Earlier) and 3 (Flagged) are built, tried by the owner ("everything works") and released in **Imp Lab 0.13.0** on 2026-12-16, merged into `main`. Version 4 holds ideas only.

This file reports the present only. The plan is in [Roadmap.md](Roadmap.md), the history in [progress.md](progress.md).

> [!note] Waiting on the owner
> - **Still to try, when convenient:** End a Notepad with unsaved text (it should ask to save first), and Efficiency mode against Task Manager (Task 1.2.4.1).

## Current State

| Area | State | Note |
|---|---|---|
| Who has it? | Released in 0.13.0 | The In use bubble, the card, and the locked-file job errors. Tests: Core 390, Processing 182, Windows 206 of 207 (the known screen-recording failure). A check takes about 85 ms here. Not yet tried with Word, Explorer's preview pane or a service. |
| The PC panel | Released in 0.13.0 | A click on the PC tile opens it beside the dock: processor, memory and disk; apps by CPU, memory or disk; End, Pause and Resume, Efficiency mode, Open file location. Windows' own processes hidden behind a switch. A reading takes at most about 6 ms. |
| Earlier: what slowed my PC | Released in 0.13.0 | A Now \| Earlier switch on the PC panel: Last hour, Today, 7 days and 30 days; a chart with busy stretches marked; the busiest apps at the moment picked; Worth knowing. Recorded every 10 seconds, names and numbers only, 31 days kept in `%LOCALAPPDATA%\AmirLap\pc-history`; switch, Delete and Open folder in Pulse › PC. The PC card mentions a busy stretch of the last three hours. |
| The PC tile | Released in 0.13.0 | Green, amber after about five seconds over 80%. Its card adds Busiest now (top three apps) and any paused app. A click opens the PC panel; Task Manager is in the dock's right-click menu and on the panel. |
| Flagged: Pulse says when something does too much | Released in 0.13.0 | The flagger reads each recorded moment: an app over 50% for 5 minutes or a whole core for 15, memory over 90% for 2 minutes, an app growing for 30 minutes, the disk or graphics card over 90% for 5 minutes. A dot on the PC tile; flags on its card with Show, Pause and Don't flag; a note for memory and leaks; the panel's Flagged tab; `pc-history/flagged.jsonl` kept a year. The graphics card is now in the record. |
| Agent tools, per-program rules, Explorer right-click | Ideas | Version 4. |

## Next Step

Nothing scheduled: Version 4 is ideas only, waiting on the owner. A day's bench of the recorder on the installed build (Task 2.1.1.5) is still open.

Tests on 2026-12-16, with Flagged: Core 424 of 424, Windows 214 of 215 (only the known screen-recording failure, `VideoRecorderTests.Quality_scales_actual_recorded_pixels`, a capture COMException on this PC since the morning, also alone). A recorder tick with the graphics card: 9.7 ms.
