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

**Last updated:** 2026-12-15

**State:** approved by the owner on 2026-12-15. Checkpoints 1.1 (Who has it?) and 1.2 (the PC panel) are built, tried and approved by the owner, and merged into `main` (not yet released as 0.13.0). Version 2 (Earlier) is built and tested on branch `pc/earlier`, not committed or installed; it waits on the owner's try.

This file reports the present only. The plan is in [Roadmap.md](Roadmap.md), the history in [progress.md](progress.md).

> [!note] Waiting on the owner
> - **Task 0.2.2.3:** ship Version 1 as 0.13.0?
> - **Task 2.2.1.4:** try Earlier: leave Imp Lab running for a while, click the PC tile, then Earlier; pick Today, click a busy moment, and check the apps listed.
> - **Commit** Earlier on `pc/earlier`?
> - **Still to try, when convenient:** End a Notepad with unsaved text (it should ask to save first), and Efficiency mode against Task Manager (Task 1.2.4.1).

## Current State

| Area | State | Note |
|---|---|---|
| Who has it? | Built, not tried live | The In use bubble, the card, and the locked-file job errors. Tests: Core 390, Processing 182, Windows 206 of 207 (the known screen-recording failure). A check takes about 85 ms here. Not yet tried with Word, Explorer's preview pane or a service. |
| The PC panel | Built, not tried live | A click on the PC tile opens it beside the dock: processor, memory and disk; apps by CPU, memory or disk; End, Pause and Resume, Efficiency mode, Open file location. Windows' own processes hidden behind a switch. A reading takes at most about 6 ms. |
| Earlier: what slowed my PC | Built, not tried live | A Now \| Earlier switch on the PC panel: Last hour, Today and 7 days; a chart with busy stretches marked; the busiest apps at the moment picked; Worth knowing. Recorded every 10 seconds, names and numbers only, 7 days kept; switch in Pulse › PC. The PC card mentions a busy stretch of the last three hours. |
| The PC tile | Built, not tried live | Green, amber after about five seconds over 80%. Its card adds Busiest now (top three apps) and any paused app. A click opens the PC panel; Task Manager is in the dock's right-click menu and on the panel. |
| Alerts, agent tools, per-program rules, Explorer right-click | Ideas | Version 3. |

## Next Step

The owner's try of Earlier (Task 2.2.1.4), and a day's bench on the installed build (Task 2.1.1.5). Then the release of Versions 1 and 2 together, if the owner agrees.

Tests on 2026-12-15, with Earlier: Core 411, Windows 214 of 214.
