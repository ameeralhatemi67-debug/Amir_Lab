---
type: status
project: "[[projects/ideas/Amir_Lab/README|Amir Lap]]"
tags:
  - project/amir-lap
  - project/imp-studio
  - document/status
created: 2026-12-15
updated: 2026-12-15
status: active
current_version: "1"
current_checkpoint: "1.2"
aliases:
  - Imp Studio Status
related:
  - "[[projects/ideas/Amir_Lab/docs/imp-studio/Roadmap|Imp Studio Roadmap]]"
  - "[[projects/ideas/Amir_Lab/docs/imp-studio/progress|Imp Studio Progress]]"
---

# Imp Studio Status

**Last updated:** 2026-12-15

**Last shipped:** Checkpoint 1.1 (engine, mixer, Sound tile and hotkeys), Amir Lap **0.8.0**, 2026-11-15. Unchanged since, and carried by every release up to Imp Lab 0.12.0.

**Next checkpoint:** 1.2 (rules, profiles and auto-duck). Not started.

This file reports the present only. The plan is in [Roadmap.md](Roadmap.md), the history in [progress.md](progress.md). Capability by capability, with evidence: `docs/IMPLEMENTATION_STATUS.md`, "Imp Studio (0.8.0)".

> [!note] Waiting on the owner
> - **The owner's try of 0.8.0** (Task 1.1.2.2), with the hotkeys in a real game.
> - **Go-ahead for Checkpoint 1.2.**

## Current State

| Area | State | Note |
|---|---|---|
| Engine, remembered levels | Working | `SoundEngineTests`, `SoundTests`, the opt-in live test. |
| Mixer window, quick mixer card, Imp Studio page | Working | Off-screen window tests. |
| Hotkeys for the app in front, level bar | Partial | Built; not tried in a real game. |
| The dock card with the real mouse | Partial | Built; needs a live try. |
| Switching the main output | Partial | Available on this PC; not switched in a test, so the owner's set-up stays as it is. |
| Rules, profiles, auto-duck, output per app, helpers | Not started | Checkpoints 1.2 to 1.4. |
| Sound in Longshot videos, effects, a driver | Not started | Versions 2 to 4. |

## Next Step

The owner tries 0.8.0's mixer and hotkeys; then Checkpoint 1.2 is split into tasks and started.
