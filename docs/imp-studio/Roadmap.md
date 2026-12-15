---
type: roadmap
project: "[[projects/ideas/Amir_Lab/README|Amir Lap]]"
tags:
  - project/amir-lap
  - project/imp-studio
  - document/roadmap
  - status/active
created: 2026-12-15
updated: 2026-12-15
status: active
active_version: "1"
active_checkpoint: "1.2"
aliases:
  - Imp Studio Roadmap
related:
  - "[[projects/ideas/Amir_Lab/docs/imp-studio/Status|Imp Studio Status]]"
  - "[[projects/ideas/Amir_Lab/docs/imp-studio/progress|Imp Studio Progress]]"
  - "[[projects/ideas/Amir_Lab/docs/DECISIONS|Amir Lap Decisions]]"
---

# Imp Studio Roadmap

**Last updated:** 2026-12-15

**Active version:** Version 1 (The mixer, no driver). Checkpoint 1.1 shipped as Amir Lap 0.8.0 on 2026-11-15; Checkpoint 1.2 is next and not started.

**Planning state:** the owner's plan of 14–15 Nov 2026 ("four phases"), recorded in `docs/DECISIONS.md` (Imp Studio, 15 Nov) and written here as versions, checkpoints and tasks on 2026-12-15. The later checkpoints are outlines; each is split into tasks when it becomes the active one.

> [!abstract] Project Map
> - **Present state:** [Status.md](Status.md)
> - **Verified history:** [progress.md](progress.md)
> - **Design choices:** `docs/DECISIONS.md`, "Imp Studio: every app's sound, phase 1 begins"
> - **Designs:** the "Amir Lap redesign" canvas, "Imp Studio: every app's sound, your way"; [now-playing.html](now-playing.html)
> - **Code:** `src/Toolbox.Core/Sound`, `src/Toolbox.Windows.Audio`, `src/Toolbox.Windows/Sound` (called `Sound`, because `Studio` is the image editor)

## Product Purpose

Imp Studio is tool #4 of Imp Lab: every app's sound, your way. A volume for each program (the game lower, a call louder), like Windows' mixer but quicker to reach and remembered, and later rules, an output per app, helpers and effects, the way FxSound does them. While it is on, one thread listens to Windows' sound system; off, nothing runs.

## Order of Work

```mermaid
flowchart LR
    V1[Version 1: The mixer, no driver] --> V2[Version 2: Sound in Longshot videos]
    V2 --> V3[Version 3: Effects, after a test]
    V3 --> V4[Version 4: Our own driver, only if it earns it]
```

## Operating Rules

The same as the other tools' roadmaps ([majlis/Roadmap.md](../majlis/Roadmap.md), Operating Rules): `[x]` done with evidence, `[/]` in progress, `[-]` skipped with the reason, `[ ]` not reached; this file is the plan, [Status.md](Status.md) the present, [progress.md](progress.md) the past; a new idea is placed where it belongs, never renumbering; nothing is built that isn't here first; the owner's try is the last task of each checkpoint; nothing is committed, pushed or installed without the owner's yes.

---

## Version 1 — The mixer, no driver

Windows' Core Audio API only, the same one Windows' own mixer uses. Four releases.

### Checkpoint 1.1: Engine, mixer, Sound tile and hotkeys (Amir Lap 0.8.0)

- [x] **Task 1.1.1.1:** `SoundEngine`: one COM thread owns every Core Audio object; callbacks only queue work; nothing polled except level meters while shown; who a sound belongs to from the session's identifier; our own changes marked; a lost output rebinds. Evidence: commit `1754b3e`; `SoundEngineTests`; the opt-in live test (`AMIRLAP_LIVE_SOUND=1`).
- [x] **Task 1.1.1.2:** `SoundMemory`: each app's level and mute per output, put back when the app plays again. Evidence: `SoundTests`.
- [x] **Task 1.1.1.3:** Switching the main output (`IPolicyConfig`), hidden when Windows doesn't allow it. Evidence: `1754b3e`; available on the owner's PC.
- [x] **Task 1.1.1.4:** The mixer window: main output, Playing now, Quiet right now, remembered apps, updates in place, Arabic. Evidence: `HomeWindowTests` with a stand-in engine.
- [x] **Task 1.1.1.5:** Hotkeys for the app in front (Alt+Shift+Up, Down, M) and the level bar. Evidence: `1754b3e`.
- [x] **Task 1.1.1.6:** Pulse's Sound tile and its quick mixer card (the first card on the dock that can be used). Evidence: `1754b3e`; `HomeWindowTests`.
- [x] **Task 1.1.1.7:** `ftb sound`, a read-only sound check. Evidence: run on the owner's PC (Realtek speaker, FxSound's output).
- [ ] **Task 1.1.2.1:** Live checks: the hotkeys in a real game, the level bar over a full-screen game, the dock card with the real mouse, switching the main output.
- [ ] **Task 1.1.2.2:** The owner's try.

### Checkpoint 1.2: Rules, profiles and auto-duck

**Exit (outline):** an app can have a rule (always at 40%, always muted), a profile switches several levels at once, and another app's sound dips while a call is on, then comes back.

- [ ] **Task 1.2.1.1:** Rules per app. To be split into tasks when this checkpoint starts.
- [ ] **Task 1.2.1.2:** Profiles.
- [ ] **Task 1.2.1.3:** Auto-duck, using the event-context marks from Task 1.1.1.1 to tell our changes from others'.
- [ ] **Task 1.2.1.4:** The owner's try.

### Checkpoint 1.3: An output per app

- [ ] **Task 1.3.1.1:** Send one app's sound to another output (the game to the headset, music to the speaker). To be split into tasks when this checkpoint starts.
- [ ] **Task 1.3.1.2:** The owner's try.

### Checkpoint 1.4: Helpers

- [ ] **Task 1.4.1.1:** Mic in use, focus timer, late night, loud jumps, and who made that sound. To be split into tasks when this checkpoint starts.
- [ ] **Task 1.4.1.2:** The owner's try.

---

## Version 2 — Sound in Longshot videos

- [ ] **Task 2.1.1.1:** Record one app's sound with Longshot video, through Windows' process loopback. Outline.

## Version 3 — Effects, after a test

- [ ] **Task 3.1.1.1:** A test on the owner's PC first (FxSound is installed there). Only then effects. Outline.

## Version 4 — Our own driver, only if it earns it

- [ ] **Task 4.1.1.1:** A clean mic and a driver of our own, only if Versions 1–3 show they are worth it. Outline.
