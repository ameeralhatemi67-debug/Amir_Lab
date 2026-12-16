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

**Last updated:** 2026-12-16

**State:** approved by the owner on 2026-12-15. Checkpoints 1.1 (Who has it?) and 1.2 (the PC panel) are built, tried and approved by the owner, and merged into `main` (not yet released as 0.13.0). Version 2 (Earlier) is built, tried by the owner ("everything works") and committed on branch `pc/earlier`, with a 30 days range added after the try; not merged or installed. Version 3 (Flagged) was approved and is built on `pc/earlier`, not committed, waiting on the owner's try.

This file reports the present only. The plan is in [Roadmap.md](Roadmap.md), the history in [progress.md](progress.md).

> [!note] Waiting on the owner
> - **Version 3, Flagged:** try it (a busy app for 5 minutes, the PC tile's dot and card, the Flagged tab), then commit it on `pc/earlier`?
> - **Task 0.2.2.3:** merge Earlier into `main` and ship Versions 1 and 2 as 0.13.0?
> - **Still to try, when convenient:** End a Notepad with unsaved text (it should ask to save first), and Efficiency mode against Task Manager (Task 1.2.4.1).

## Current State

| Area | State | Note |
|---|---|---|
| Who has it? | Built, not tried live | The In use bubble, the card, and the locked-file job errors. Tests: Core 390, Processing 182, Windows 206 of 207 (the known screen-recording failure). A check takes about 85 ms here. Not yet tried with Word, Explorer's preview pane or a service. |
| The PC panel | Built, not tried live | A click on the PC tile opens it beside the dock: processor, memory and disk; apps by CPU, memory or disk; End, Pause and Resume, Efficiency mode, Open file location. Windows' own processes hidden behind a switch. A reading takes at most about 6 ms. |
| Earlier: what slowed my PC | Built, tried by the owner | A Now \| Earlier switch on the PC panel: Last hour, Today, 7 days and 30 days; a chart with busy stretches marked; the busiest apps at the moment picked; Worth knowing. Recorded every 10 seconds, names and numbers only, 31 days kept in `%LOCALAPPDATA%\AmirLap\pc-history`; switch, Delete and Open folder in Pulse › PC. The PC card mentions a busy stretch of the last three hours. |
| The PC tile | Built, not tried live | Green, amber after about five seconds over 80%. Its card adds Busiest now (top three apps) and any paused app. A click opens the PC panel; Task Manager is in the dock's right-click menu and on the panel. |
| Flagged: Pulse says when something does too much | Built, not tried live | The flagger reads each recorded moment: an app over 50% for 5 minutes or a whole core for 15, memory over 90% for 2 minutes, an app growing for 30 minutes, the disk or graphics card over 90% for 5 minutes. A dot on the PC tile; flags on its card with Show, Pause and Don't flag; a note for memory and leaks; the panel's Flagged tab; `pc-history/flagged.jsonl` kept a year. The graphics card is now in the record. |
| Agent tools, per-program rules, Explorer right-click | Ideas | Version 4. |

## Next Step

The owner's try of Flagged (Task 3.3.1.3), then commit it, merge `pc/earlier` and ship 0.13.0. A day's bench of the recorder on the installed build (Task 2.1.1.5) is still open.

Tests on 2026-12-16, with Flagged: Core 424 of 424, Windows 214 of 215 (only the known screen-recording failure, `VideoRecorderTests.Quality_scales_actual_recorded_pixels`, a capture COMException on this PC since the morning, also alone). A recorder tick with the graphics card: 9.7 ms.
