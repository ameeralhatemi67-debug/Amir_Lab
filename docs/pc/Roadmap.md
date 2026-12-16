---
type: roadmap
project: "[[projects/ideas/Amir_Lab/README|Amir Lap]]"
tags:
  - project/amir-lap
  - project/pc-tools
  - document/roadmap
  - status/planned
created: 2026-12-15
updated: 2026-12-15
status: active
active_version: "1"
active_checkpoint: "1.1"
aliases:
  - PC Tools Roadmap
related:
  - "[[projects/ideas/Amir_Lab/docs/pc/Status|PC Tools Status]]"
  - "[[projects/ideas/Amir_Lab/docs/pc/progress|PC Tools Progress]]"
  - "[[projects/ideas/Amir_Lab/docs/ROADMAP|Imp Lab Roadmap]]"
---

# PC Tools Roadmap

**Last updated:** 2026-12-15

**Active version:** Version 1 (Who has it? and the PC panel). Checkpoints 1.1 (Who has it?) and 1.2 (the PC panel) built on branch `pc/who-has-it` (2026-12-15); waiting on the live checks and the owner's try.

**Planning state:** Draft, 2026-12-15. Written after the owner asked what Imp Lab could take from [Argus](https://github.com/Ray-lea/Argus), a Rust replacement for Windows Task Manager, and designed on the "Amir Lap redesign" canvas, section "PC tools: who has my file, and what's slowing my PC". Approved by the owner on 2026-12-15 (Task 0.2.2.2): build 1, 2 and 3 one at a time.

> [!abstract] Project Map
> - **Present state:** [Status.md](Status.md)
> - **Verified history:** [progress.md](progress.md)
> - **Designs:** https://claude.ai/artifact/9Efgo3NR87B6EHjQq5GFru (boards WhoHasIt, WheelRings, PcPanel, PcEarlier, PcStates)
> - **Code it builds on:** `src/Toolbox.Windows/Wheel/` (the wheel and its corner bubbles), `src/Toolbox.Windows/Tools/PulseTool.cs` (the PC status tile), `src/Toolbox.Windows/Pulse/` (`PulseCards`, `HolderPanel`)

> [!warning] Ideas only, no code
> Argus is AGPL-3.0. Imp Lab takes **ideas only**: everything here uses documented Windows APIs, written from scratch.

## Product Purpose

People open Task Manager to answer one question: "what is slowing my PC, or holding my file, and how do I stop it?" The PC tools answer it where Imp Lab already lives, the file wheel and the Pulse dock, in English and Arabic, without admin rights, and without anything running while idle.

## Order of Work

```mermaid
flowchart LR
    V0[Version 0: Research and design] --> V1[Version 1: Who has it? and the PC panel]
    V1 --> V2[Version 2: Earlier, what slowed my PC]
    V2 --> V3[Version 3: Flagged]
    V3 --> V4[Version 4: Later]
```

- **Version 1** ships as one Imp Lab release (proposal: **0.13.0**). Checkpoint 1.1 can ship alone if the panel takes longer.
- **Version 2** is the first PC feature that records while the panel is closed, so it comes only after Version 1 is measured.
- **Version 3**, Flagged, asked for on 2026-12-16: Pulse says when something is doing too much, and keeps a log of it.
- **Version 4** holds the rest of the Argus ideas until the owner picks them.

## Operating Rules

The same rules as Imp Majlis ([majlis/Roadmap.md](../majlis/Roadmap.md), Operating Rules), in short:

- **Status marks:** `[x]` done with evidence, `[/]` in progress, `[-]` skipped with the reason, `[ ]` not reached.
- **Three files, three jobs:** this file is the plan, [Status.md](Status.md) the present, [progress.md](progress.md) the past.
- **A new idea is placed where it belongs,** with "Added YYYY-MM-DD at the owner's request". Tasks are never renumbered; a new one takes the next free number.
- **Nothing is built that isn't in this file first.**
- **Done means:** English and Arabic, light and dark, survives a theme or language switch while open; tests come with the work; the bench is run; a dated entry in `progress.md` and `Status.md` updated in the same change.
- **The owner's try** is the last task of each checkpoint and stays `[ ]` until the owner has tried it.
- **Nothing is committed, pushed or installed without the owner's yes.**

## Left Out on Purpose

- **Replacing Task Manager** (taking over Ctrl+Shift+Esc). Imp Lab opens Task Manager from the panel instead.
- **Temperatures and disk health.** They need admin rights or a kernel driver; Imp Lab installs per user with no admin.
- **Task Manager's Services, Users and Startup pages.** Copying them adds weight without answering the question above.

---

## Version 0 — Research and Design

### Checkpoint 0.1: Research

- [x] **Task 0.1.1.1:** What Argus is and what Imp Lab could take from it: a ranked list (who has my file; busiest apps on the PC tile; what slowed my PC earlier; gentle alerts; read-only PC tools for the agents; per-program rules) and what to leave out. Where its speed comes from: one `NtQuerySystemInformation` call per sample on a background thread, not Rust itself. Evidence: the owner's conversation, 2026-12-15; [progress.md](progress.md).

### Checkpoint 0.2: Design and Plan

- [x] **Task 0.2.1.1:** Boards on the canvas: Who has it? (interactive), the PC panel (interactive), states and edge cases, where the bubble sits on each ring, and Earlier (interactive). Evidence: canvas version `1797342603-c96e`.
- [x] **Task 0.2.1.2:** The plan, written as this roadmap. Evidence: this file.

#### Phase 0.2.2: The owner's decisions

- [x] **Task 0.2.2.1:** A click on the PC tile opens the new PC panel instead of Task Manager; Task Manager moves to a button in the panel and to the tile's right-click menu. Decided 2026-12-15: yes (the owner, on a voice call: "if we're building the new task manager that we offer, then yeah").
- [x] **Task 0.2.2.2:** The owner approves this roadmap as a whole. Approved 2026-12-15 on a voice call: "implement number one, two and three… one at a time", in the order Who has it?, the PC panel, Earlier.
- [x] **Task 0.2.2.3:** The release number. Proposal: Version 1 ships as 0.13.0, the next free Imp Lab number. Needed before Task 1.3.1.3.
  - Done 2026-12-16: Versions 1, 2 and 3 shipped together as 0.13.0, on the owner's "merge to main and release 0.13.0".

---

## Version 1 — Who has it? and the PC panel

### Checkpoint 1.1: Who has it? (File Toolbox)

**Exit:** a `.docx` open in Word, dragged with Shift tapped, shows the amber **In use** bubble naming Word on every ring; dropping on it and choosing Close makes Word offer to save; afterwards the card says "Free now". A file in Explorer's preview pane is freed by Restart Explorer. Opening the wheel stays about 30 ms warm.

**How it works for the user:**
- **On the wheel:** when the wheel opens, Imp Lab checks in the background whether any dragged file is open somewhere (at most 20 files, 300 ms). If one is, an amber **In use** bubble appears in the top-right corner, and pointing at it names the program. It stays hidden when nothing holds the file.
- **Not a ring option:** a corner bubble like Share (bottom-right) and Resize (bottom-left). Tapping Shift through Convert, Tools and Recipes leaves it where it is. The rings stay full and unchanged, it works for files no ring can convert (.xlsx, .zip, .exe), and it never needs hunting for.
- **Drop on the bubble:** a glass card by the pointer, "Report.docx is open in Microsoft Word". Each holder gets a row with up to three buttons: **Show it** (brings its window forward), **Close it** (as if you clicked its X, so it can offer to save), **End it** (forces it to quit; only after Close, or at once for a program with no window, and asks first).
- **Special holders:** Explorer gets "Restart Explorer"; a Windows service is named, with "can't stop a service without administrator rights" and an Open Services button; Windows itself (critical processes) is named only; a program running as administrator says "close it from its own window".
- **Afterwards:** the card checks again: "Free now" with Show in folder, or the card stays.

#### Phase 1.1.1: Finding the holders

- [x] **Task 1.1.1.1:** `FileLocks.Find(paths)` in `src/Toolbox.Windows/Interop/FileLocks.cs`, with Windows' Restart Manager (`RmStartSession`, `RmRegisterResources`, `RmGetList`, `RmEndSession`), the API Explorer uses for "in use by…". It returns each holder's PID, start time, name and kind (`RmMainWindow`, `RmOtherWindow`, `RmService`, `RmExplorer`, `RmConsole`, `RmCritical`). *Done 2026-12-15: also the image path, elevation (a refused token means administrator) and Imp Lab itself as its own kind; at most 20 files; folders and missing files left out. The process actions live beside it in `HolderControl`. About 85 ms a check on this PC, warm.*
- [x] **Task 1.1.1.2:** A `HolderProcess` record in `src/Toolbox.Core/Processes/` (PID, start time, display name, image path, kind, elevated), with no Windows types, so it can be tested and reused by the PC panel. *Done 2026-12-15, with `HolderChoices`, which decides each holder's buttons (`HolderChoicesTests`, 19 cases).*
- [x] **Task 1.1.1.3:** Tests: a temp file opened with `FileShare.None` returns the test's own process, and nothing once closed; a holder whose start time no longer matches (PID reuse) is refused. *Done 2026-12-15 (`FileLocksTests`): this process is found and named, and is gone once the file is closed; a reused PID is neither closed nor ended, Windows and Imp Lab are never ended, and the right child process is.*

#### Phase 1.1.2: The bubble and the card

- [x] **Task 1.1.2.1:** A third corner `Bubble` in `Wheel/RadialMenu.cs` (`InUseHit = -5`), at the top-right, mirrored from Share. Hidden unless the check finds something; it fades in when the result arrives, so the wheel never waits. *Done 2026-12-15: amber rim and lock icon (new `lap-lock`), frosted like the others; the hub names the program ("Microsoft Word", "Word +1") and "Drop to free it". The hub's title may now wrap to two lines, so long names are read whole (titles that fit are unchanged).*
- [x] **Task 1.1.2.2:** The check in `Wheel/WheelOverlayWindow.cs`, off the UI thread when the payload is probed; cancelled if the drag ends; dropped without a message if it runs over budget. *Done 2026-12-15, in `Drag/DragActivationService.cs` (where the wheel is opened and closed) rather than the overlay window. Restart Manager is loaded in `WarmUp`. Imp Lab's own brief reads of the file are left out.*
- [x] **Task 1.1.2.3:** `Wheel/InUseCard.cs`, a `GlassWindow` in the result-card style: Show it (`EnumWindows` by PID), Close it (`WM_CLOSE`), End it (`TerminateProcess` after the start-time check), the special holders, and the re-check after each action. English and Arabic through `Lang.T`, right-to-left layout. *Done 2026-12-15: End asks inline ("Unsaved work in … will be lost", End now or Keep it); Close waits 3 s and looks again, then offers End; "Check again"; the actions are passed in, so tests click through with stand-ins. Opened by `ActionDispatcher` for `file.who-has-it`.*

#### Phase 1.1.3: Locked-file errors

- [x] **Task 1.1.3.1:** When an Imp Lab job fails on a locked file (`IOException` with HResult `0x80070020`), `Jobs/` runs `FileLocks.Find` on its input; the error line names the program and offers **Who has it?**, which opens the same card. *Done 2026-12-15: also the lock violation (`0x80070021`) and a wrapped failure. A file locked so hard that it can't even be probed fails the same way instead of being skipped. `JobItem.InUse`; `JobRunnerTests` (2 new).*

#### Phase 1.1.4: Checks and the owner's try

- [/] **Task 1.1.4.1:** Window tests for the bubble and the card in the four looks (light and dark, English and Arabic), with a theme switch while open. *2026-12-15: done for the four looks, every kind of holder, End's question, "free now", and the bubble on every ring (hit test and snapshots). The theme switch while open is not tested yet (the card uses theme resources, so it should follow).*
- [ ] **Task 1.1.4.2:** Live checks: a `.docx` in Word (Close offers to save); Explorer's preview pane (Restart Explorer frees it); a file held by a service (named, no button).
- [/] **Task 1.1.4.3:** Bench: wheel open to visible stays about 30 ms warm. *2026-12-15: the check starts only after the wheel is shown, so it can't slow the opening; the check itself takes about 85 ms warm here (inside the 300 ms budget). The wheel-open time itself is still to measure on the installed build.*
- [x] **Task 1.1.4.4:** The owner's try. *2026-12-15, second try after Task 1.1.4.5: "everything works correctly, everything looks nice". First try: a `.doc` open in Word showed the In use bubble and named Microsoft Word; Show it and Close it worked. Notes: the bubble's amber ring looked "too AI", and the card should be frosted glass with an X and a cleaner layout (Task 1.1.4.5).*
- [x] **Task 1.1.4.5:** The owner's notes on the look. *Done 2026-12-15: the In use bubble has the same glass and rim as Resize and Share, with a small amber dot instead of the glowing ring. The card is frosted glass (`Theme/FrostedWindow.cs`, the look of the Colour window) with an X, the file name under the title, rows on a faint wash instead of boxes, and buttons with icons. Approved by the owner.*

### Checkpoint 1.2: The PC panel (Pulse)

**Exit:** the PC tile turns amber after five seconds over 80%; its card names the three busiest apps; a click opens the panel, where Chrome's processes are one row, rows hold still under the pointer, and a Notepad can be paused, resumed and ended (with a save prompt first). With the panel closed, Imp Lab's idle cost is unchanged; with it open, under 1% of one core and under 15 MB more memory.

**How it works for the user:**
- **Tile:** unchanged ("CPU 34%"), except amber when the processor has been over 80% for about five seconds.
- **Hover card:** as today plus **Busiest now**, the top three apps by CPU with a small bar; "Click for all apps" replaces "Click to open Task Manager".
- **The panel** (a glass window beside the dock, like File Holder): three meters (Processor, Memory, Disk) in Pulse's green, amber and red; sort chips CPU · Memory · Disk; **apps, not processes** ("Google Chrome · 14"); Windows' own processes hidden behind a switch; rows hold still while you point ("Paused while you point"); Now and Earlier tabs (Earlier arrives in Version 2).
- **Actions on a row:** End (a polite close, then "End now" after three seconds), Pause and Resume, Efficiency mode (Windows' own), Open file location. Footer: Open Task Manager, and how many apps and background processes run.
- **Safety:** critical processes get no End or Pause (Explorer gets Restart); an app running as administrator says so with no buttons; every action checks the PID's start time; **paused apps are resumed when Imp Lab quits, and on its next start after a crash** (the list is saved).

#### Phase 1.2.1: Sampling

- [x] **Task 1.2.1.1:** `ProcessSampler` in `src/Toolbox.Windows/Interop/ProcessSampler.cs`: **one** `NtQuerySystemInformation(SystemProcessInformation)` call per sample (PID, parent, CPU times, private working set, I/O bytes); CPU% and disk bytes/s from two samples. No `Process.GetProcesses()`. *Done 2026-12-15: about 450 processes in one call; a reading takes at most about 6 ms here (5 ms of it Windows' own call). Checked against .NET's view of the test process (start time, session, processor time, memory).*
- [x] **Task 1.2.1.2:** It samples only while the panel is open (every second) or the hover card shows (every two seconds). Nothing extra runs when both are closed, keeping the "nothing polls while idle" rule in `docs/PERFORMANCE.md`. The tile keeps `GetSystemTimes`. *Done 2026-12-15 (`Pulse/PcMonitor.cs`): the panel asks every second, the card every two seconds; with both closed nothing samples. The disk counter is open only while the panel is.*
- [x] **Task 1.2.1.3:** `AppGrouper` in `src/Toolbox.Core/Processes/`: group by executable path (packaged apps by package); names from the file description and icons from `SHGetFileInfo`, cached by path; processes under `C:\Windows\` and in session 0 count as Windows'. Reuse Imp Studio's app naming where it fits. *Done 2026-12-15, with two changes: names come from Imp Studio's `SoundApps.NameFrom` and icons from its `SoundViews.AppIcon` (not `SHGetFileInfo`); a program in the Windows folder that has a window of its own (Paint, the old Notepad) counts as an app, and File Explorer always does.*
- [x] **Task 1.2.1.4:** Tests: CPU% from two samples, including a process that started or ended between them; grouping; Windows processes hidden. *Done 2026-12-15 (`PcPanelLogicTests`, `ProcessSamplerTests`).*

#### Phase 1.2.2: The tile and its card

- [x] **Task 1.2.2.1:** The amber busy state after about five seconds over 80%. *Done 2026-12-15 (`BusyMeter`): green otherwise, so a short spike no longer turns the tile red; it clears below 70%.*
- [x] **Task 1.2.2.2:** "Busiest now" on the PC tile's hover card (`PulseTool.cs`, `case PulseTiles.System`), built from `PulseCards`. *Done 2026-12-15 (`PulseTool.Pc.cs`), plus a "Paused: …" line when Imp Lab has paused an app.*

#### Phase 1.2.3: The panel and its actions

- [x] **Task 1.2.3.1:** `ProcessControl` in `src/Toolbox.Windows/Interop/ProcessControl.cs`: End (`WM_CLOSE`, then `TerminateProcess`), Pause and Resume (`NtSuspendProcess`, `NtResumeProcess`), Efficiency mode (`SetProcessInformation(ProcessPowerThrottling)` plus `IDLE_PRIORITY_CLASS`; off restores both). Critical processes refused (`IsProcessCritical` plus System, Registry, smss, csrss, wininit, winlogon, services, lsass, MemCompression, dwm). *Done 2026-12-15. Imp Lab itself is refused too; End goes through `HolderControl` (the start-time check).*
- [x] **Task 1.2.3.2:** The paused list saved in app data; resumed on quit and on the next start after a crash. *Done 2026-12-15 (`PausedApps`, `pc-paused.json`): also resumed when Pulse is turned off, since nothing would be left to resume them from.*
- [x] **Task 1.2.3.3:** `src/Toolbox.Windows/Pulse/PcPanel.cs`, a `GlassWindow` built like `HolderPanel`: a virtualised list, order frozen on `MouseEnter` and re-sorted on `MouseLeave`, tabular figures, English and Arabic. *Done 2026-12-15, with two changes: the rows are kept and updated in place rather than a virtualised list (about 120 apps here), and the Now and Earlier tabs wait for Version 2, so there is no empty tab now. Imp Lab, Explorer, an administrator program and Windows' own each say why their buttons differ.*
- [x] **Task 1.2.3.4:** The tile's click opens the panel; Task Manager on a panel button and the tile's right-click menu (decided in Task 0.2.2.1). *Done 2026-12-15. The dock has one right-click menu (not one per tile), so Open Task Manager is in it whenever the PC tile is on the dock.*
- [x] **Task 1.2.3.5:** Tests: the critical list is refused; the paused list is saved and resumed; window tests in the four looks. *Done 2026-12-15: the critical list and Imp Lab refused, pause, resume, a crash's leftovers resumed, efficiency mode on and off, a reused PID left alone (on a child `ping`); the panel and card in the four looks, every kind of app's buttons, sorting, Windows' processes switch, rows holding still.*

#### Phase 1.2.4: Checks and the owner's try

- [ ] **Task 1.2.4.1:** Live checks: pause and resume a Notepad; end a Notepad with unsaved text (it asks to save first); Efficiency mode matches Task Manager; Restart Explorer.
- [/] **Task 1.2.4.2:** Bench (`tools/Bench`): panel open under 1% of one core and under 15 MB more; closed, no change from today. *2026-12-15: a reading takes at most about 6.3 ms (median wall time, `ProcessSamplerTests`), so under 0.65% of one core once a second, before drawing the rows. Closed: nothing samples, by design. Memory and the drawing are still to measure on the installed build.*
- [x] **Task 1.2.4.3:** The owner's try. *2026-12-15, second try after Task 1.2.4.4: "everything works correctly, everything looks nice". First try: the card and the panel work and match Task Manager's figures. Notes: the card and the panel should be frosted glass like the rest of Imp Lab; the panel was hard to move; Close should be an X; search and more filters; three sizes (compact with only what's busy, the list, and large with graphs over time); a row's four buttons on one line with icons (Task 1.2.4.4).*
- [x] **Task 1.2.4.4:** The owner's notes on the panel. *Done 2026-12-15:*
  - *Glass: the dock's cards are frosted like the dock (each card reads the screen behind it when it opens), and the panel is a `FrostedWindow`. A new tint, `Brush.ReadingGlass`, keeps small text readable. Both are left out of screenshots, like the dock and the wheel, so they show on phone photos only.*
  - *Moving: a grip on top, and the whole header drags (before, only its bare background did, not the title or icon: the reason it was hard). The panel reopens where it was dragged to, while Imp Lab runs.*
  - *An X; a search box (name or program file; it also finds Windows' own processes); filters: All apps, Busy, With a window, Background, Paused, Windows (in place of the Windows processes switch); clicking a column heading sorts by it.*
  - *Three sizes from the header: compact (380 wide: five rows, then only busy apps, one figure, icon-only buttons), standard, and large (900 wide: graphs of the processor, memory and disk for the last three minutes, and of the app picked or the top one; kept only while the panel is open). The last size chosen is kept while Imp Lab runs.*
  - *A row's buttons on one line, each with an icon (End ×, Pause ‖, a leaf for Efficiency mode, a folder).*
  - *Tests: `PcViewTests` (filters, search, compact, history), and the window run (search, every filter, one line of buttons, compact and large in four looks).*

### Checkpoint 1.3: Release

- [ ] **Task 1.3.1.1:** Docs: `IMPLEMENTATION_STATUS.md`, `DECISIONS.md`, `PROGRESS.md`, the README's table, and this file's ticks.
- [ ] **Task 1.3.1.2:** All test projects pass; `tools/test-package.ps1` passes on the zip.
- [x] **Task 1.3.1.3:** Version, merge, tag, GitHub release, install (each with the owner's yes).
  - Done 2026-12-16: tag `v0.13.0`, GitHub release marked Latest, so the website's download link serves it.

---

## Version 2 — Earlier: what slowed my PC?

Designed on the canvas (board PcEarlier). Built 2026-12-15 on branch `pc/earlier`. The owner tried it on 2026-12-16 ("everything works") and asked for a month: added as **30 days**, with the record kept for 31 days.

### Checkpoint 2.1: The recorder

**Exit:** a week of recording costs under 0.2% of one core and about 1 MB a day, keeps 7 days, and holds app names and numbers only.

- [x] **Task 2.1.1.1:** Reuse `ProcessSampler`: every 10 seconds, totals plus the top 5 apps by CPU, memory and disk, into one compact file per day in Imp Lab's data folder; 7 days kept. *Done 2026-12-15: `Pulse/PcRecorder.cs` (its own `PcMonitor` on a thread-pool timer) and `Core/Processes/PcHistoryStore.cs`. It keeps the five busiest apps by processor, the three biggest by memory and the three busiest on the disk, in `pc-history/2026-12-15.pclog`, one line a moment. Earlier days are packed (`.gz`).*
- [x] **Task 2.1.1.2:** App names and numbers only: no window titles, command lines or file names. *Done: a line holds an app's number, processor, memory and disk; each name is written once per file.*
- [x] **Task 2.1.1.3:** A switch in Pulse › PC to turn it off. *Done: "Remember what was busy" (on by default), and Delete for what was remembered.*
- [x] **Task 2.1.1.4:** Busy stretches found when a day file is written: processor over 80% or memory over 90% for at least a minute; short spikes ignored. *Done with two changes: stretches are found when the record is read (the Earlier tab; the card every two minutes over the last three hours), as that is cheap and needs no second file; and the disk over 90% counts too, as the design shows. A gap in the record (sleep, Imp Lab closed) ends a stretch. `PcTimeline` in the same file.*
- [/] **Task 2.1.1.5:** Bench over a day: under 0.2% of one core. *2026-12-15: a moment takes under 20 ms on this PC (the window test `A_recorder_tick_writes_a_moment_and_stays_cheap`), so under 0.2% of one core every ten seconds. A made-up day of eight apps a moment is 1.1 MB, packed 0.4 MB. A day on the installed build is still to measure.*

### Checkpoint 2.2: The Earlier tab

**Exit:** the owner opens Earlier, picks Today, clicks the worst moment and sees which apps were busy then.

- [x] **Task 2.2.1.1:** Ranges Last hour, Today and 7 days; a chart of processor and memory; clicking a moment lists the five busiest apps then. *Done: `Pulse/PcEarlierView.cs`, a Now | Earlier switch in the panel's header. Click or drag on the chart; a click on a slice picks its busiest moment. Today starts at the first hour recorded. It follows the panel's three sizes (one column in compact).*
- [x] **Task 2.2.1.2:** "Worth knowing": busy stretches, amber for the processor, red for memory, grey for the disk; clicking one moves the chart to it. *Done: each says when, how long and which app ("Google Chrome kept the processor over 80% for 30 minutes."); the newest is picked when the tab opens.*
- [x] **Task 2.2.1.3:** The PC tile's hover card mentions a recent busy stretch. *Done: the latest of the last three hours, under Busiest now.*
- [x] **Task 2.2.1.4:** Window tests in the four looks; the owner's try. *Tried 2026-12-16: "everything works".*
- [x] **Task 2.2.1.5:** The owner's note: a month. *Done 2026-12-16: a 30 days range (the record is kept 31 days). A week or a month is read day by day: the stretches from every moment, the chart from the busiest moment of each minute (7 days) or five minutes (30 days), so a month is never all in memory. Days older than a week are named by date ("1/12, 10:00"). Pulse › PC shows where the record is kept, with Open folder.* *2026-12-15: tests done over a made-up week (Today, the last hour and 7 days, at three sizes, the card, nothing recorded, recording off), in four looks. The Arabic time spans read left to right. The owner's try is next.*

---

## Version 3 — Flagged: Pulse tells you when something is doing too much

Asked for by the owner on 2026-12-16, after trying Earlier: Pulse itself says when an app is doing too much, or when something in a stretch of time made the processor, memory, disk or graphics spike. It gives the details and keeps a log of these moments for longer than a month. It grows out of the Gentle alerts idea below. **Approved 2026-12-16 ("Yes, start Flagged"), built, tried by the owner ("everything works") and released in 0.13.0 the same day.**

### Checkpoint 3.1: What gets flagged

**Exit:** with a made-up record, each kind of moment is flagged once, with the app behind it, and nothing is flagged on a calm day.

- [x] **Task 3.1.1.1:** Rules over the recorder's moments, checked each minute:
  - an app keeping the processor over 50% of the PC for 5 minutes or more, or one core's worth in the background for 15 minutes;
  - memory over 90% for 2 minutes, naming the biggest app;
  - an app whose memory keeps growing for 30 minutes (a leak);
  - the disk busy over 90% for 5 minutes;
  - the graphics card busy over 90% for 5 minutes (new: the recorder starts measuring the GPU).
  - Done: `PcFlagger` in `Toolbox.Core/Processes/PcFlags.cs`. It reads every 10-second moment as it is recorded. "For 5 minutes" means 9 moments in 10 over those minutes with no gap; a leak means each 5 minutes bigger than the last for half an hour, and up by half or 500 MB. A flag is dated from its first busy moment.
- [x] **Task 3.1.1.2:** The GPU, per app and in total, from Windows' GPU counters (the ones Task Manager uses), added to the record.
  - Done: `GpuMeter` in `Interop/ProcessSampler.cs` reads `\GPU Engine(*)\Utilization Percentage`. Like Task Manager, an app's figure is its busiest engine. The record adds `g<tenths>` and a fifth app field, so older files still read. On the owner's PC the tick is 9.7 ms with it.
- [x] **Task 3.1.1.3:** No repeats: the same app and kind is flagged again only after an hour, and never for Imp Lab's own short work.
  - Done: the same kind for the same app within an hour carries on the same flag; Imp Lab is never flagged; the whole-core flag is skipped for an app already flagged for the processor. The "Don't flag this app" list is kept in Pulse settings (`FlagIgnore`).

### Checkpoint 3.2: Telling the owner

**Exit:** a busy Chrome turns the PC tile amber with a small flag; its card says what and since when, with Show and Pause; the owner can say "don't flag this app".

- [x] **Task 3.2.1.1:** In Pulse: the PC tile shows a flag, and its card says what happened ("Google Chrome has kept the processor over 50% for 12 minutes"), with Show in the panel, Pause or End, and Don't flag this app.
  - Done: a dot on the PC tile (red for memory, amber otherwise) while a flag goes on or until its card is seen. The card shows the flags of the last 3 hours with Show, Pause (while the app is still at it) and Don't flag. End was left out of the card, where one slip of the mouse would end an app: the panel has it.
- [x] **Task 3.2.1.2:** A Windows notification only for the serious kinds (memory running out, a leak), with a switch in Pulse › PC; off during full-screen apps.
  - Done: `PulseToast` for memory running short and leaks, switch "Tell me when memory runs short", skipped while a full-screen app is in front.
- [x] **Task 3.2.1.3:** A Flagged list in the PC panel (beside Now and Earlier): newest first, each opening Earlier at that moment.
  - Done: the panel's third tab, by day, with the busiest apps at the worst moment; See in Earlier opens the right range (today, 7 days or 30) at the flag.

### Checkpoint 3.3: The log

**Exit:** flagged moments from a year ago are still listed; the whole log stays under about 1 MB.

- [x] **Task 3.3.1.1:** `pc-history/flagged.jsonl`: each flagged moment with its kind, start, end, peak, the apps behind it and their numbers. Kept for a year (a few hundred bytes each). Names and numbers only, like the record.
  - Done: `PcFlagLog`. One line when a flag begins, every 5 minutes while it goes on, and when it ends; the last line of an id wins. Tidied once a day to one line a flag, dropping those over a year old.
- [x] **Task 3.3.1.2:** Delete and the folder in Pulse › PC cover it too.
  - Done: Delete clears the record and the flags; the folder is the same.
- [x] **Task 3.3.1.3:** Window tests in the four looks; the owner's try.
  - Tests done: 11 Core tests for the rules and the log, and the window test runs the flagger over Earlier's made-up month (exactly the 7 expected flags, plus the Teams call as a whole-core flag) in the four looks and three sizes. The owner tried it on 2026-12-16: "everything works".

## Version 4 — Later (not scheduled)

The owner picks from these; each gets checkpoints when it is chosen.

- **Who has it? from Explorer:** a right-click entry for files and folders (a folder checks the files inside it, capped), registered the way Add to Holder is.
- **PC tools for the agents:** read-only `ftb` and MCP tools so Claude and Codex in a chat can see the busiest apps and who holds a file. Never End or Pause.
- **Per-program rules:** for example, always run an app in Efficiency mode, or pause it while a game is in front.
