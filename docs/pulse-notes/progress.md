---
type: changelog
project: "[[projects/ideas/Amir_Lab/README|Amir Lap]]"
tags:
  - project/amir-lap
  - project/pulse-notes
  - document/progress
created: 2026-12-15
updated: 2026-12-16
status: active
aliases:
  - Pulse Notes Progress
related:
  - "[[projects/ideas/Amir_Lab/docs/pulse-notes/Roadmap|Pulse Notes Roadmap]]"
  - "[[projects/ideas/Amir_Lab/docs/pulse-notes/Status|Pulse Notes Status]]"
---

# Pulse Notes Progress

**Last updated:** 2026-12-16

This is Pulse Notes' past, newest first. The plan is in [Roadmap.md](Roadmap.md), the present in [Status.md](Status.md).

## Version 1

### 2026-12-16 — Send to Second Me shipped in Imp Lab 0.14.0 and tried live

- **Task reference:** Second Me's Task 4.13.3.3, finished at the owner's request ("Finish Imp Lab"). Feature commit `ff85bdb`.
- **Checked before shipping:** Core tests 440/440; Windows tests 214/215. The one failure, `VideoRecorderTests.Quality_scales_actual_recorded_pixels`, fails the same way on 0.13.0, so it is not from this work. `tools/test-package.ps1` passed on the 0.14.0 zip.
- **Installed:** 0.14.0 on this PC with `install.ps1 -Quiet -Launch`.
- **Live test (14:39–14:41):** one note of each kind from the real Notes window, with Second Me running (`launch.py status`: online, reading the inbox):
  - New feature, project second_me → `2026-12-16 1439.md`, filed under second_me.
  - New project → `2026-12-16 1440.md`, filed as an idea.
  - Add to today → `2026-12-16 1440 (2).md` (same minute, so the second name gets " (2)"), on today.
  - Second Me read all three within a minute (imported 6 in all, none skipped), its Inbox listed them with source *pulse*, and the Notes window's *Sent to Second Me* list showed *Filed · second_me*, *Filed* and *On today*. No `.part` file was left behind.
- **How the window was driven:** Claude's own window sat over part of the Notes window and is hidden from Claude's screenshots, so mouse clicks there reached Claude instead. The window's buttons were pressed through Windows UI Automation (the same buttons and code, not the mouse).
- **Nudge:** Second Me's nudge went from 1 to 2 open tasks today, but Pulse showed no new nudge during the test, because Windows reported the session as busy (notification state 2). Pulse holds every nudge while that is so, by design. The first one was shown at 13:03 by the dev build. Seeing it again needs the owner's normal day.

### 2026-12-16 — Send to Second Me (Second Me's Task 4.13.3.3)

- **Task reference:** connect Pulse Notes to Second Me through files, built in Imp Lab only (logic §7.1).
- **Built:** `SecondMe.cs` in Core (the file, safe naming and writing, reading pulse.json, the sent list, the nudge planner) and, in Windows, Send to › Second Me with its three choices, the *Sent to Second Me* list, a Second Me row on the Note card, and Second Me's nudges (`PulseTool.SecondMe.cs`).
- **Checked:** `SecondMeBridgeTests` (12). On the real setup, with the owner's yes, `pulse.notes.vaultFolder` was set to the Amir Ob vault and one note of each kind went through the bridge code: Second Me read all three within a minute and pulse.json gave *on today*, *filed* (idea) and *filed · second_me*.
- **Not done:** sending from the Notes window itself in the running app (the installed Imp Lab is 0.13.0, without this).

### 2026-12-15 — Status and progress files added

- **Task reference:** the owner asked that every part of Imp Lab have a roadmap, a status and a progress file, so nothing is built or lost without being written down first.
- **Done:** this file and [Status.md](Status.md); the roadmap's header brought up to 0.11.0, and Checkpoint 1.1's set-up tasks for a collaborator marked skipped, since Claude built Version 1.

### 2026-12-15 — Version 1 shipped as Imp Lab 0.11.0 (Checkpoints 1.2 to 1.7)

- **Task reference:** all of Version 1, built by Claude on branch `pulse-notes/v1`. Commit `21aa7c6`, tag `v0.11.0`; the first GitHub release since 0.8.0 on the website's download link.
- **Built:**
  - **Core:** a byte-exact note file model (BOM, line endings, final newline), edits by identity, a safe writer (re-read, re-plan, temp file and `File.Replace`, backups in app data, locked-file retry), tasks, log fields, carry-over, free notes, templates guessed from a file, and the nudge planner (R1–R14) with its saved day state.
  - **Windows:** Before today, Today's tasks, the Daily log with a time wheel, the Notes window (template, normal and free notes, Send to), first-run set-up, new template from a file, the Note tile's states and card, the dock's breathing amber edge and glow card, Windows notifications through Windows' own toast API (no new package), and a Notes section in Pulse settings. The Note tile is added once to the Work set; the old Quick note text moves in as the first free note.
- **Checked:** `PulseNotesTests`, `NudgePlannerTests`, and `HomeWindowTests.Notes` (four looks, rebuilt twice); fixtures in `tests/Toolbox.Core.Tests/Fixtures/PulseNotes/`.
- **Not done:** the manual checks with Obsidian open, the owner's set-up with the real files, and every owner's try.

## Version 0

### 2026-11-21 — Planned

- **Done:** the idea seed, the design ([pulse-notes-design.html](pulse-notes-design.html)), the contract ([logic.md](logic.md)) and the [roadmap](Roadmap.md), written for a collaborator to build, and committed on 2026-12-03 (`9a1399a`). Nothing was built.
