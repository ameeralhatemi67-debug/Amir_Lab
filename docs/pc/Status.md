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

**State:** approved by the owner on 2026-12-15. Checkpoint 1.1 (Who has it?) is built and tested on branch `pc/who-has-it`, not committed or installed; it waits on the live checks and the owner's try. The PC panel and Earlier follow, one at a time.

This file reports the present only. The plan is in [Roadmap.md](Roadmap.md), the history in [progress.md](progress.md).

> [!note] Waiting on the owner
> - **Task 0.2.2.3:** ship Version 1 as 0.13.0?
> - **Commit** the Who has it? work on `pc/who-has-it`?
> - **Task 1.1.4.4:** try it: drag a `.docx` that is open in Word with Shift tapped, drop it on the amber In use bubble, and press Close it.

## Current State

| Area | State | Note |
|---|---|---|
| Who has it? | Built, not tried live | The In use bubble, the card, and the locked-file job errors. Tests: Core 390, Processing 182, Windows 206 of 207 (the known screen-recording failure). A check takes about 85 ms here. Not yet tried with Word, Explorer's preview pane or a service. |
| The PC panel | Designed | Board PcPanel. Checkpoint 1.2. |
| Earlier: what slowed my PC | Designed, outlined | Board PcEarlier. Version 2. |
| The PC tile today | Working | Shows processor use; its card shows processor, memory and battery; a click opens Task Manager. |
| Alerts, agent tools, per-program rules, Explorer right-click | Ideas | Version 3. |

## Next Step

The live checks of Checkpoint 1.1 (Task 1.1.4.2) and the owner's try, then Checkpoint 1.2 (the PC panel; a click on the PC tile opens it, Task 0.2.2.1), then Version 2 (Earlier).
