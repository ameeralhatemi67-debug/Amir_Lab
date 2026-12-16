---
type: status
project: "[[projects/ideas/Amir_Lab/README|Amir Lap]]"
tags:
  - project/amir-lap
  - project/pulse-notes
  - document/status
created: 2026-12-15
updated: 2026-12-16
status: active
current_version: "1"
aliases:
  - Pulse Notes Status
related:
  - "[[projects/ideas/Amir_Lab/docs/pulse-notes/Roadmap|Pulse Notes Roadmap]]"
  - "[[projects/ideas/Amir_Lab/docs/pulse-notes/progress|Pulse Notes Progress]]"
  - "[[projects/ideas/Amir_Lab/docs/pulse-notes/logic|Pulse Notes Logic]]"
---

# Pulse Notes Status

**Last updated:** 2026-12-16

**Current version:** Version 1, all built (Checkpoints 1.2 to 1.7), shipped in **Imp Lab 0.11.0** on 2026-12-15 and still in 0.12.0.

**State:** built and tested, **not yet used by the owner**. Windows were checked off-screen through snapshots, and the file engine on made-up notes. Nothing has touched the owner's real Obsidian files yet.

This file reports the present only. The plan is in [Roadmap.md](Roadmap.md), how it works in [logic.md](logic.md), and what was done in [progress.md](progress.md).

> [!note] Waiting on the owner
> - **Set-up with the real files:** pick the vault and the tasks file in the first-run window.
> - **The owner's tries:** a real morning (Task 1.3.6.3), one full work week of nudges (Task 1.4.6.3), the daily log (Task 1.5.4.2), the Notes window (Task 1.6.4.1) and a new template from a file (Task 1.7.1.3).
> - **Open questions** (logic §14): what "earlier this week" means for carry-over; how long Close the day keeps asking; later, a day that starts at 4:00 AM and Arabic-Indic digits in typed times. Questions 2 and 3 were settled by building: the Note tile is added once to the Work set, and toasts use Windows' own API, so no new package was needed.
> - **Uninstall clean-up:** removing the notification key `HKCU\Software\Classes\AppUserModelId\ImpLab.PulseNotes` on uninstall needs the owner's yes.

## Current State

| Area | State | Note |
|---|---|---|
| File contract (byte-exact round trip, edits by identity, safe writer, backups) | Working | `PulseNotesTests`. |
| Today's tasks, Before today, finish stamps | Working, not tried live | Needs a real morning with Obsidian open. |
| Daily log with the time wheel | Working, not tried live | |
| Notes window: template, normal and free notes, Send to | Working, not tried live | |
| New template from a file | Working, not tried live | Templates made this way open from Notes but get no nudges in Version 1. |
| Nudge planner (R1–R14) | Working | `NudgePlannerTests`. |
| Signals, dock glow, glow card, Note tile | Partial | They act on the real screen and input; need a live try. |
| Windows notifications | Partial | Windows' own toast API; a click works while the app runs. The spike (Task 1.4.5.1) was not reported as its own step. |
| Manual checks with Obsidian open (logic §12) | Not done | Tasks 1.3.6.2 and 1.4.6.2. |
| Send to Second Me, sent states, Second Me's nudges (logic §7.1) | Working, not tried live in the window | `SecondMeBridgeTests`; three real notes reached Second Me through the bridge code on 2026-12-16. The vault folder is now set to the Amir Ob vault. |

## Next Step

The owner sets up Pulse Notes with the real vault and uses it for a work week. Anything found goes into [Roadmap.md](Roadmap.md) as a new task before it is fixed.
