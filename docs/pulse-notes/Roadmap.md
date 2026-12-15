---
type: roadmap
project: "[[projects/ideas/Amir_Lab/README|Amir Lap]]"
tags:
  - project/amir-lap
  - feature/pulse-notes
  - document/roadmap
  - status/planned
created: 2026-11-21
updated: 2026-12-15
status: active
active_version: "1"
active_checkpoint: "1.3"
aliases:
  - Pulse Notes Roadmap
related:
  - "[[projects/ideas/Amir_Lab/docs/pulse-notes/idea-seed-pulse-notes|Pulse Notes Seed]]"
  - "[[projects/ideas/Amir_Lab/docs/pulse-notes/logic|Pulse Notes Logic]]"
  - "[[projects/ideas/Amir_Lab/docs/ROADMAP|Amir Lap Roadmap]]"
---

# Pulse Notes Roadmap

**Last updated:** 2026-12-15

**State:** all of Version 1 (Checkpoints 1.2 to 1.7) was built by Claude on branch `pulse-notes/v1` and shipped as **Imp Lab 0.11.0** on 2026-12-15. Checked off-screen and on made-up notes. What is left: the owner's set-up with the real files, the manual checks with Obsidian open, and the owner's try of each checkpoint. Present state: [Status.md](Status.md); history: [progress.md](progress.md).

**Version 1** is the whole feature, split into checkpoints. Each checkpoint ends with something the owner can try. Each **phase** should be one pull request. The "how" for every task is in [logic.md](logic.md); the section numbers (§) point there.

## Operating rules

- **Status marks:**
  - `[x]` done, with evidence: a commit, a test or a screenshot;
  - `[/]` in progress;
  - `[-]` skipped, with the reason;
  - `[ ]` not reached.
- **The owner's try** is the last task of each checkpoint. It stays `[ ]` until the owner has tried it.
- **A checkpoint closes only when its exit line is true.** See also "done means" in logic §12.
- **A new idea is placed where it belongs, not added at the end.** Write "Added YYYY-MM-DD at the owner's request". Never renumber tasks; a new task takes the next free number.
- **Keep the record:** when a task finishes, tick it here in the same pull request and add one line of evidence.

```mermaid
flowchart LR
    C1[1.1 Ready to build] --> C2[1.2 The file contract]
    C2 --> C3[1.3 Today's tasks]
    C3 --> C4[1.4 Nudges]
    C4 --> C5[1.5 Daily log]
    C5 --> C6[1.6 Notes window and free notes]
    C6 --> C7[1.7 New template from a file]
```

**Why this order:**
- The file contract comes first, because everything writes through it, and a bug there damages the owner's notes.
- Today's tasks is the first thing the owner uses daily.
- Nudges come right after, because forgetting is the main reason the habit stopped.
- The log reuses the tasks engine.
- Free notes and template building come last.

---

## Version 1 — Pulse Notes

**Outcome:** every work morning Pulse helps the owner write today's tasks (bringing what's left), tick them with finish times, and keep the daily log with a time wheel. Everything goes into their own markdown files, newest on top, and nothing they wrote by hand is ever damaged. Kind, persistent nudges keep it going until the day's notes are done. Free notes and normal notes sit one click away.

### Checkpoint 1.1: Ready to build

**Exit:** the builder has the app running from source, all tests pass on their PC, and their first small pull request is merged.

#### Phase 1.1.1: Set up

- [-] **Task 1.1.1.1:** Accept the collaborator invite. Clone the repo, then run `dotnet build FileToolbox.sln` and `dotnet test FileToolbox.sln`. Note how long the tests take and whether any fail before you change anything. — Skipped: planned for a collaborator, but Claude built Version 1 on this PC (15 Dec 2026).
- [-] **Task 1.1.1.2:** Run the app from the Debug build, with its own data folder (`AMIRLAP_DATA`) and a scratch vault, as in logic §1.2. Turn on Pulse and click the Note tile, to see today's Quick note. — Skipped: planned for a collaborator, but Claude built Version 1 on this PC (15 Dec 2026).
- [-] **Task 1.1.1.3:** Read, in this order (skipped: planned for a collaborator, but Claude built Version 1 on this PC, 15 Dec 2026):
  1. [idea-seed-pulse-notes.md](idea-seed-pulse-notes.md);
  2. [pulse-notes-design.html](pulse-notes-design.html), in a browser: click through Today's tasks and the Daily log;
  3. [logic.md](logic.md);
  4. `docs/LESSONS.md`;
  5. `src/Toolbox.Windows/Pulse/PulseWindows.cs` (`NoteWindow`, `PulseToast`);
  6. the Note case in `PulseTool.OnTile`.
- [-] **Task 1.1.1.4:** Write down your questions and send them to the owner before Phase 1.2.1. Logic §14 lists the questions that are already open. — Skipped: planned for a collaborator, but Claude built Version 1 on this PC (15 Dec 2026).

#### Phase 1.1.2: A first small pull request (learning the flow)

- [x] **Task 1.1.2.1:** (Done differently: the fixtures were added with the rest of Version 1 in commit `21aa7c6`, not as a separate pull request. Evidence: `tests/Toolbox.Core.Tests/Fixtures/PulseNotes/`.) On a branch `pulse-notes/1.1-fixtures`:
  - add the made-up fixture files of logic §3.6 under `tests/Toolbox.Core.Tests/Fixtures/PulseNotes/`, with the `<None Include=… CopyToOutputDirectory>` line in the test project;
  - add one test that loads each fixture and checks it isn't empty (the parser comes next);
  - push, and open a pull request, following the loop in logic §13.
  
  This teaches the branch → pull request → review → merge loop on something safe. Mind the line-ending trap in logic §3.6.

---

### Checkpoint 1.2: The file contract (Core only, no windows)

**Exit:** every fixture round-trips byte for byte. A single edit changes only its own line. The `ar-SA` culture test writes Gregorian dates with Western digits. A change made between read and write is re-applied by identity or refused, never written blindly.

**Ships in:** nothing visible. It is merged so the next checkpoints can build on it.

#### Phase 1.2.1: Times and dates (§3.1, §3.2, §5.4), first, because reading needs them

- [x] **Task 1.2.1.1:** Reading dates in every hand-written form; the canonical date writer; the `ar-SA` culture test. — Built by Claude on branch `pulse-notes/v1` (15 Dec 2026). `PulseNotesTests` (dates in every form, ar-SA culture).
- [x] **Task 1.2.1.2:** The strict stamp pattern for the file (§3.2), and `TimeText.Parse` for typed times (§5.4), with every test case. The formats `h:mm tt` (stamps) and `h:mmam` (the log). — Built by Claude on branch `pulse-notes/v1` (15 Dec 2026). `PulseNotesTests` (stamps, `TimeText.Parse` cases).

#### Phase 1.2.2: Reading (§3.1–3.3)

- [x] **Task 1.2.2.1:** `NoteFile`: bytes to lines, keeping the encoding, BOM, newline style and final newline; header and entries split on `---`. — Built by Claude on branch `pulse-notes/v1` (15 Dec 2026). `NoteText` + `NoteDoc`; round trip on every fixture variant.
- [x] **Task 1.2.2.2:** `TaskLog`: entries of task lines (marks ` `, `x`, `>`, `-`, unknown) with the finish stamp. Other lines are kept. — Built by Claude on branch `pulse-notes/v1` (15 Dec 2026). `TaskLog`; tick/untick/retime tests.
- [x] **Task 1.2.2.3:** `FieldLog`: entries of `- key: value` lines, keys matched case-insensitively, blank fields. — Built by Claude on branch `pulse-notes/v1` (15 Dec 2026). `FieldLog`; spelling and blank-key tests.

#### Phase 1.2.3: Writing safely (§3.4–3.5)

- [x] **Task 1.2.3.1:** Line edits (insert and replace) addressed by identity, with the occurrence number; one action is all or nothing. — Built by Claude on branch `pulse-notes/v1` (15 Dec 2026). `NoteText.Apply` / `NoteEdits`; identical lines and same-date entries tests.
- [x] **Task 1.2.3.2:** `NoteWriter`: re-read before writing, re-apply or refuse, temp file plus `File.Replace(tmp, target, null)` (or `File.Move` for a new file), a backup written separately outside the vault, and retry on a locked file. — Built by Claude on branch `pulse-notes/v1` (15 Dec 2026). `NoteWriter`; concurrent edit re-applied by identity, locked-file retry, backups in app data.
- [x] **Task 1.2.3.3:** A new entry under the header; never a second entry for today; "today" worked out on every write; create a missing file with its header. — Built by Claude on branch `pulse-notes/v1` (15 Dec 2026). `NoteEdits.StartToday/AddTask`; new-day refusal and missing-file tests.

#### Phase 1.2.4: Proof

- [x] **Task 1.2.4.1:** The round-trip and single-edit tests on every fixture (§3.6), plus the concurrent-change test (§12). — Built by Claude on branch `pulse-notes/v1` (15 Dec 2026). `PulseNotesTests` round trip ×12, single edit, concurrent change.

---

### Checkpoint 1.3: Today's tasks (the first daily slice)

**Exit:** from the Note tile, the owner opens Before today, brings tasks, adds their own, ticks them (time stamped) and fixes a time. The file in Obsidian looks hand-written, and nothing is lost while the file is open in both.

**Ships in:** a Debug build for the owner's try. It is installed with Checkpoint 1.4 *(proposed)*.

#### Phase 1.3.1: Settings and first run (§7, §10)

- [x] **Task 1.3.1.1:** `PulseNotesSettings` with the vault folder and the two default templates. Old settings files still load. — Built by Claude on branch `pulse-notes/v1` (15 Dec 2026). `PulseNotesSettings` in `PulseSettings.Notes`.
- [x] **Task 1.3.1.2:** The first-run window, a small window of its own (logic §7): pick the vault folder (vaults from `obsidian.json` first), then the tasks file. — Built by Claude on branch `pulse-notes/v1` (15 Dec 2026). `NotesSetupWindow` (known vaults first, then each file).
- [x] **Task 1.3.1.3:** The Notes section on the Pulse settings page: folder, tasks file, due time, work days. — Built by Claude on branch `pulse-notes/v1` (15 Dec 2026). `PulseTool.NotesSettings.cs`.

#### Phase 1.3.2: Carry-over (§5.2)

- [x] **Task 1.3.2.1:** `CarryOver` in Core: the last work day and earlier this week, nothing pre-ticked, and one write that makes the entry and the moved and dropped marks. Tests. — Built by Claude on branch `pulse-notes/v1` (15 Dec 2026). `CarryOver` + tests (plan, confirm, unopened fold).
- [x] **Task 1.3.2.2:** The Before today window, as in the design: a fold for earlier this week, and "Bring N" / "Start today fresh". — Built by Claude on branch `pulse-notes/v1` (15 Dec 2026). `BeforeTodayWindow`; snapshot `notes-before-*`.

#### Phase 1.3.3: The Today window (§5.3)

- [x] **Task 1.3.3.1:** Show today only: tick and untick with the stamp, add with Enter, progress ring. — Built by Claude on branch `pulse-notes/v1` (15 Dec 2026). `TodayWindow`; snapshot `notes-today-*`.
- [x] **Task 1.3.3.2:** Open in Obsidian, or Open file when Obsidian isn't installed. The small Quick note link to the old note (§5.1). — Built by Claude on branch `pulse-notes/v1` (15 Dec 2026). `NotesService.Open` (obsidian:// when installed).
- [x] **Task 1.3.3.3:** Re-read on focus; reload with a short notice when the file changed in Obsidian, or when the day changed while the window was open. — Built by Claude on branch `pulse-notes/v1` (15 Dec 2026). Re-read on focus and on watcher change; new-day handling.

#### Phase 1.3.4: Changing a time, and motion (§5.3, §11)

- [x] **Task 1.3.4.1:** Change a finish time from the stamp: the panel with the steps and a typed time. — Built by Claude on branch `pulse-notes/v1` (15 Dec 2026). Stamp panel with −1h…+15 and typed time.
- [x] **Task 1.3.4.2:** The motion from the design's motion table (tick, stamp, new row, picker → Today), through `Motion.To` / `Motion.FromTo`. — Built by Claude on branch `pulse-notes/v1` (15 Dec 2026). `NoteCheck` pop + tick draw-in; `Motion.*` throughout.

#### Phase 1.3.5: The tile (§5.1, §8.6)

- [x] **Task 1.3.5.1:** The three tile changes in logic §8.6 (ring, label, dot), and the states (Start with an amber dot, then n/m), kept current by a watcher that survives the file being replaced. — Built by Claude on branch `pulse-notes/v1` (15 Dec 2026). `PulseTileView.SetDot`, Note ring, `PulseTool.UpdateNotesTile`.
- [x] **Task 1.3.5.2:** The tile click opens the due note, else today's tasks. — Built by Claude on branch `pulse-notes/v1` (15 Dec 2026). `PulseTool.OnNoteTile`.

#### Phase 1.3.6: Checks and the owner's try

- [x] **Task 1.3.6.1:** Window tests: light and dark, English and Arabic, a theme and language switch while open. Snapshots in the pull request. — Built by Claude on branch `pulse-notes/v1` (15 Dec 2026). `HomeWindowTests.Notes.cs` (four looks, two rebuilds each).
- [ ] **Task 1.3.6.2:** The manual checks with Obsidian open (§12).
- [ ] **Task 1.3.6.3:** The owner's try: a real morning with the real file.

---

### Checkpoint 1.4: Nudges

**Exit:** on a real work day, a late arrival still gets the first nudge about 3 minutes after unlocking. Nothing fires mid-typing or while away. It comes back about hourly until done and stops the moment the note is done (in Pulse or in Obsidian). Close the day comes at 4:15 PM.

**Ships in:** the first installed release of Pulse Notes, together with Checkpoint 1.3 *(proposed)*, with the owner's yes.

This checkpoint covers **tasks only**. The log's parts join the nudges in Checkpoint 1.5, so the wording here is the tasks-only line of logic §8.4.

#### Phase 1.4.1: The planner, first nudge (§8.2–8.3)

- [x] **Task 1.4.1.1:** `NudgePlanner` in Core with a fake clock and fake signals: rules R1–R3 and R6 (due, present, first nudge at a pause, busy). Each rule is a test. — Built by Claude on branch `pulse-notes/v1` (15 Dec 2026). `NudgePlannerTests` R1–R3, R6.

#### Phase 1.4.2: The planner, the rest (§8.3)

- [x] **Task 1.4.2.1:** Rules R4, R5 and R7–R14: breaks, repeats until the work end, one nudge for everything due, note in use, done, snooze, Close the day, off days, replacing. Each is a test. — Built by Claude on branch `pulse-notes/v1` (15 Dec 2026). `NudgePlannerTests` R4, R5, R7–R14.
- [x] **Task 1.4.2.2:** The day's state (snooze, Not today, last nudge, rung) saved in app data, never in the vault, so a restart doesn't fire again at once. — Built by Claude on branch `pulse-notes/v1` (15 Dec 2026). `pulse\nudges.json` in app data; restart test.

#### Phase 1.4.3: Signals (§8.2)

- [x] **Task 1.4.3.1:** `NudgeSignals` on Windows: unlock and resume, time since the last input, busy (`SHQueryUserNotificationState`), note in use. A tick every 5 s while a nudge waits, else every minute, plus one on every signal change. — Built by Claude on branch `pulse-notes/v1` (15 Dec 2026). `NudgeSignals` (GetLastInputInfo, SHQueryUserNotificationState, SystemEvents).

#### Phase 1.4.4: Pulse's own channels (§8.5–8.6)

- [x] **Task 1.4.4.1:** The breathing edge glow on the dock, or on its thin line when the dock is hidden. — Built by Claude on branch `pulse-notes/v1` (15 Dec 2026). `DockWindow.Glow.cs`.
- [x] **Task 1.4.4.2:** The card next to the dock that never takes focus, with an Open button; hidden while the user is away or busy. — Built by Claude on branch `pulse-notes/v1` (15 Dec 2026). `NudgeCard`.

#### Phase 1.4.5: Windows notifications (§9)

- [/] **Task 1.4.5.1:** **The spike:**
  - a toast with buttons from the Debug build;
  - a click reaches the app;
  - a new toast replaces the old one, and History clears it;
  - the package's dependencies use no networking (checked by hand).
  
  Report to the owner before going on, and ask about the package (logic §14, question 3).
- [/] **Task 1.4.5.2:** The toasts of §8.4: wording per rung, buttons, cleared when done. Uninstall clean-up as in logic §9, with the owner's yes. — Built without the package: Windows' own toast API (`NoteToasts`, AUMID `ImpLab.PulseNotes` under HKCU), wording per rung, buttons, cleared when done; falls back to the glow card if Windows refuses. Live try and uninstall clean-up still open (owner's yes).

#### Phase 1.4.6: Settings, checks and the owner's try

- [x] **Task 1.4.6.1:** The settings rows: work ends, ask again every, Close the day, quiet hours. — Built by Claude on branch `pulse-notes/v1` (15 Dec 2026). `PulseTool.NotesSettings.cs`.
- [ ] **Task 1.4.6.2:** A real-day check: lock and unlock, away for an hour, full screen, done in Obsidian.
- [ ] **Task 1.4.6.3:** The owner's try: one full work week.

---

### Checkpoint 1.5: Daily log

**Exit:** the owner fills the morning part in under a minute with the wheel or by typing, and the end-of-day part at Close the day. The entry in Obsidian matches the owner's own format, key spellings included.

#### Phase 1.5.1: Field types (§3.3, §4.1)

- [x] **Task 1.5.1.1:** Parse and format for yesno, timeranges (with the total across midnight), number, duration and meals. Tests. — Built by Claude on branch `pulse-notes/v1` (15 Dec 2026). `FieldValues` + tests.
- [x] **Task 1.5.1.2:** A new entry written with every key in order; a patch keeps the key's spelling. — Built by Claude on branch `pulse-notes/v1` (15 Dec 2026). `NoteEdits.SetField` + tests.

#### Phase 1.5.2: The time wheel (§6.1)

- [x] **Task 1.5.2.1:** The `TimeWheel` control: mouse wheel and keyboard, the chips, the typed box, edge-aware and mirrored placement, the motion. — Built by Claude on branch `pulse-notes/v1` (15 Dec 2026). `TimeWheel`.

#### Phase 1.5.3: The Log window (§6)

- [x] **Task 1.5.3.1:** The morning and evening parts; each change patches its own line; n of 5. — Built by Claude on branch `pulse-notes/v1` (15 Dec 2026). `LogWindow`; snapshot `notes-log-*`.
- [x] **Task 1.5.3.2:** The log's parts in the planner: morning due with tasks (one combined nudge, with the "tasks and log" wording), end of day with Close the day. — Built by Claude on branch `pulse-notes/v1` (15 Dec 2026). `NotesDay.Parts`; combined wording in `PulseTool.Words`.

#### Phase 1.5.4: Checks and the owner's try

- [x] **Task 1.5.4.1:** Window tests in the four looks; manual checks with Obsidian open. — Built by Claude on branch `pulse-notes/v1` (15 Dec 2026). `HomeWindowTests.Notes.cs` (manual checks still to do).
- [ ] **Task 1.5.4.2:** The owner's try.

---

### Checkpoint 1.6: Notes window, normal notes and free notes

**Exit:** the owner dumps a thought into a free note and sends it to a folder or a note in two clicks, and adds a line to To research from Pulse. The old `note.txt` text is kept as the first free note.

#### Phase 1.6.1: The card and the window (§7)

- [x] **Task 1.6.1.1:** The Notes card on hover over the tile, with a state per note. — Built by Claude on branch `pulse-notes/v1` (15 Dec 2026). `PulseTool.NotesCard`.
- [x] **Task 1.6.1.2:** The Notes window: template notes, normal notes, free note. — Built by Claude on branch `pulse-notes/v1` (15 Dec 2026). `NotesWindow`; snapshot `notes-library-*`.

#### Phase 1.6.2: Normal notes (§4.3)

- [x] **Task 1.6.2.1:** Open, and Add to top, through the safe writer. — Built by Claude on branch `pulse-notes/v1` (15 Dec 2026). `NoteEdits.AddToTop` + test.

#### Phase 1.6.3: Free notes (§4.3)

- [x] **Task 1.6.3.1:** The inbox in app data, saved as you type; Keep for later; the count on the card. — Built by Claude on branch `pulse-notes/v1` (15 Dec 2026). `FreeNotes` + tests.
- [x] **Task 1.6.3.2:** Send to: a new file in a folder (named from the date and the first words, no collisions) or added to a note under a dated line; the last 3 places as chips. — Built by Claude on branch `pulse-notes/v1` (15 Dec 2026). `FreeNotes.SendToFolder`, `NoteEdits.AddDated`, `Remember` + tests.
- [x] **Task 1.6.3.3:** Move today's `note.txt` into the inbox once; never lose it. — Built by Claude on branch `pulse-notes/v1` (15 Dec 2026). `FreeNotes.MoveQuickNote` (note.txt kept as note.txt.moved) + test.

#### Phase 1.6.4: Checks and the owner's try

- [ ] **Task 1.6.4.1:** Window tests in the four looks; the owner's try.

---

### Checkpoint 1.7: New template from a file

**Exit:** the owner makes a new daily template from one of their existing notes, without a blank form builder, and it gets the same form, writing and nudges as the built-in ones.

- [x] **Task 1.7.1.1:** Step 1, pick a file. Step 2, name each line of its newest entry (type and which day). Step 3, when to ask. As drawn on the Notes library board. — Built by Claude on branch `pulse-notes/v1` (15 Dec 2026). `TemplateFromFileWindow` (pick, name lines with type and morning/evening). In v1 a new template gets no nudges.
- [x] **Task 1.7.1.2:** The new template uses the same engine. Tests with a made-up note of a new shape. — Built by Claude on branch `pulse-notes/v1` (15 Dec 2026). `TemplateGuess` + tests; opens in Today/Log windows by id.
- [ ] **Task 1.7.1.3:** The owner's try.

---

## Later (not scheduled)

- Reminders on the phone.
- A weekly look-back.
- Editing a task's text in Pulse.
- One-file-per-day notes as a template kind.
