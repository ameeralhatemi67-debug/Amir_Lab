---
type: changelog
project: "[[projects/ideas/Amir_Lab/README|Amir Lap]]"
tags:
  - project/amir-lap
  - project/imp-studio
  - document/progress
created: 2026-12-15
updated: 2026-12-15
status: active
aliases:
  - Imp Studio Progress
related:
  - "[[projects/ideas/Amir_Lab/docs/imp-studio/Roadmap|Imp Studio Roadmap]]"
  - "[[projects/ideas/Amir_Lab/docs/imp-studio/Status|Imp Studio Status]]"
---

# Imp Studio Progress

**Last updated:** 2026-12-15

Imp Studio's past, newest first. The plan is in [Roadmap.md](Roadmap.md), the present in [Status.md](Status.md).

## Version 1

### 2026-12-15 — Roadmap, Status and Progress written

- **Task reference:** the owner asked that every part of Imp Lab have these three files, so nothing is built or lost without being written down first.
- **Done:** the four-phase plan from `docs/DECISIONS.md` (15 Nov) written as four versions; Version 1's four releases as Checkpoints 1.1 to 1.4, with 1.1 ticked from its evidence. Nothing in the code changed.

### 2026-11-15 — Checkpoint 1.1 shipped as Amir Lap 0.8.0

- **Task reference:** the owner's "Start 0.8.0". Commit `1754b3e`, tag `v0.8.0`; the installer package followed on 2026-11-16 (`703e3a5`).
- **Built:** the sound engine (`SoundEngine`, one COM thread, Windows' notifications), remembered levels per app and output, switching the main output, the mixer window, hotkeys for the app in front with a level bar, Pulse's Sound tile with a quick mixer card, and `ftb sound`.
- **Checked:** `SoundEngineTests` (reads this PC, changes nothing), `SoundTests`, `HomeWindowTests` with a stand-in engine, and the opt-in live test: a quiet tone found through Windows' notification, set to 50% and read back by a second engine, muted, unmuted, put back.
- **Not done:** hotkeys in a real game, the level bar over a full-screen game, the dock card with the real mouse, the owner's try.

## Version 0

### 2026-11-14 — Researched, designed and planned

- **Done:** the owner's idea (a tool like FxSound plus a volume per program) researched, designed on the canvas ("Imp Studio: every app's sound, your way") and planned in four phases. Recorded in `docs/DECISIONS.md`.
