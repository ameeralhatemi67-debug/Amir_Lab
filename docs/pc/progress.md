---
type: changelog
project: "[[projects/ideas/Amir_Lab/README|Amir Lap]]"
tags:
  - project/amir-lap
  - project/pc-tools
  - document/progress
created: 2026-12-15
updated: 2026-12-15
status: active
aliases:
  - PC Tools Progress
related:
  - "[[projects/ideas/Amir_Lab/docs/pc/Roadmap|PC Tools Roadmap]]"
  - "[[projects/ideas/Amir_Lab/docs/pc/Status|PC Tools Status]]"
---

# PC Tools Progress

**Last updated:** 2026-12-16

The PC tools' past, newest first. The plan is in [Roadmap.md](Roadmap.md), the present in [Status.md](Status.md).

## Version 3

### 2026-12-16 — Released in Imp Lab 0.13.0

- The owner tried Flagged ("everything works") and asked to merge to `main` and release 0.13.0. `pc/earlier` was merged into `main`, and 0.13.0 ships Who has it?, the PC panel, Earlier and Flagged.

### 2026-12-16 — Flagged built

- The owner said "Yes, start Flagged". Built on `pc/earlier`, not committed.
- **The graphics card** joins the record: `GpuMeter` reads Windows' GPU engine counters, as Task Manager does; an app's figure is its busiest engine. Older record files still read.
- **The rules** (`PcFlagger`): an app over half of the processor for 5 minutes, or a whole core for 15; memory over 90% for 2 minutes; an app growing for half an hour; the disk or graphics card over 90% for 5 minutes. Nine moments in ten must pass, with no gap. The same flag carries on within an hour. Imp Lab is never flagged, nor an app the owner chose.
- **Telling the owner:** a dot on the PC tile, the flags of the last 3 hours on its card (Show, Pause, Don't flag), a note only for memory and leaks and never over a full-screen app, and the PC panel's third tab, Flagged, with See in Earlier.
- **The log:** `pc-history/flagged.jsonl`, kept a year, tidied daily to one line a flag. Delete in Pulse › PC clears it with the record.
- Fixed on the way: a flag was dated 10 seconds before its first busy moment; a disk flag listed apps by processor ("Google Chrome 0 MB/s"); the compact panel's three tabs ran into the size buttons.
- End stays off the card on purpose: one slip of the mouse there would end an app. The panel has End.
- Tests: Core 424, Windows 214 of 215 (the known screen-recording failure). Run over Earlier's made-up month, the flagger finds exactly the expected flags, plus the Teams call as a whole-core flag.

### 2026-12-16 — Flagged planned

- The owner asked for **Flagged**: Pulse says when an app is doing too much, or when something in a stretch of time made the processor, GPU or other parts spike. It gives the details and logs these moments for longer than a month.
- Planned in [Roadmap.md](Roadmap.md) as Version 3, in three checkpoints: what gets flagged (with the GPU added to the record), telling the owner in Pulse, and a log kept for a year.
- It replaces the Gentle alerts idea. The other Argus ideas move to Version 4.
- Waiting on the owner's approval.

## Version 2

### 2026-12-16 — The owner's try, and 30 days

- **The try:** "everything works". The owner asked for a month, and where the record is kept.
- **Changed:**
  - The record is kept 31 days, and Earlier has a **30 days** range.
  - A week or a month is read day by day: stretches come from every moment, and the chart from the busiest moment of each minute or five minutes. A month is never all in memory (`PcHistoryStore.ReadThinned`).
  - Days older than a week are named by date.
  - Pulse › PC shows where the record is kept (`%LOCALAPPDATA%\AmirLap\pc-history`), with Open folder.
- **Fixed:**
  - Arabic times inside a sentence read backwards ("14:40–14:10"); they now read "من 14:10 إلى 14:40".
  - In the compact size the chart's key now hides, so the four ranges fit.
- **Evidence:**
  - Core 413 (+2: a month kept, thinned reading).
  - Windows 213 of 214. `VideoRecorderTests.Quality_scales_actual_recorded_pixels` fails with a COMException from Windows' screen capture; it passed every run the night before, and nothing here touches recording.

### 2026-12-15 — Earlier built (Checkpoints 2.1 and 2.2)

- **The recorder:** `Pulse/PcRecorder.cs` takes a moment every ten seconds while Pulse runs. Its `PcMonitor` waits up to 35 seconds between samples, because the panel's 10-second limit would have refused every one. It keeps the busiest apps by processor, memory and disk.
- **The store:** `Core/Processes/PcHistoryStore.cs` writes one plain-text file a day in `pc-history`, packs earlier days and keeps seven. It holds names and numbers only.
- **Busy stretches** (`PcTimeline`) are found when the record is read, not when a day is written. They are: processor over 80%, memory over 90%, or the disk over 90%, for a minute or more. A gap in the record ends a stretch.
- **The Earlier tab:** a Now | Earlier switch in the panel's header. It has Last hour, Today and 7 days; a chart with the stretches marked; the busiest apps at the moment picked; and Worth knowing.
- **The PC card** names a busy stretch of the last three hours.
- **Settings:** Pulse › PC has "Remember what was busy" and Delete.
- **Evidence:**
  - Tests: Core 411 (+10 `PcHistoryStoreTests`), Windows 214 of 214 (Earlier over a made-up week in four looks, and a recorder tick under 20 ms).
  - The snapshots were checked by eye. One Arabic fault was found and fixed: the time spans read backwards.
  - One run of the snapshot test failed once and passed on every rerun; the cause was not found.
- **Not yet:** the owner's try, and a day's bench on the installed build.

## Version 1

### 2026-12-15 — The owner's first try, and the look reworked (Tasks 1.1.4.5, 1.2.4.4)

- **The try:** Who has it? named Word for an open `.doc`, and Show it and Close it worked. The PC card and panel worked, and their figures matched Task Manager.
- **The owner's notes:**
  - the card, the panel and Who has it? weren't Imp Lab's frosted glass;
  - the panel was hard to move;
  - Close should be an X;
  - the panel needs search and filters, and three sizes;
  - a row's buttons should sit on one line;
  - the In use bubble's amber ring looked "too AI".
- **Changed:**
  - `Theme/FrostedWindow.cs`: the Colour window's glass, now shared by the panel and Who has it?.
  - `Brush.ReadingGlass`: a tint strong enough for small text.
  - Dock cards: frosted, reading the screen behind each card when it opens.
  - PC panel: a grip, and a header that drags anywhere. Before, only the header's bare background dragged, which is why moving it was hard.
  - PC panel: an X, a search box, six filters, three sizes with graphs in the large one, and the buttons on one line with icons.
  - Who has it?: the file under the title, softer rows, and icon buttons.
  - The In use bubble: plain glass with an amber dot.
  - Logic in `Core/Processes/PcView.cs`: filters, search, the compact size and the three-minute history.
- **Trade-off:** like the dock and the wheel, the panel and Who has it? are left out of screenshots, because that is how their glass reads what is behind them. Phone photos still show them.
- **Evidence:**
  - Tests: Core 401 (+4 `PcViewTests`), Windows 213 of 213.
  - Snapshots of the panel at three sizes, the card, Who has it? and the wheel's bubble, in four looks, checked by eye.
  - Two Arabic faults found in them and fixed: the meter figures were on the wrong side, and the graphs' time axis was mirrored.
- **The owner's second try:** "everything works correctly, everything looks nice". Merged into `main` and pushed (not released; 0.13.0 waits on Task 0.2.2.3).

### 2026-12-15 — The PC panel built (Checkpoint 1.2, Tasks 1.2.1.1 to 1.2.3.5)

- **Built:** on branch `pc/who-has-it`, not committed or installed.
  - Reading the processes: `Interop/ProcessSampler.cs`, which reads every process in one call, plus a disk counter that is open only while the panel is.
  - Working out usage: `Core/Processes`, with CPU and disk from two samples, processes grouped into apps, `BusyMeter`, `PcChoices` and `PausedApps`.
  - The actions: `Interop/ProcessControl.cs` pauses, resumes, sets efficiency mode, ends, and refuses critical processes.
  - Shared readings: `Pulse/PcMonitor.cs` feeds both the card and the panel.
  - The panel: `Pulse/PcPanel.cs`.
  - The tile: green, and amber after five busy seconds. Its card shows Busiest now. A click opens the panel, and Task Manager is in the dock's right-click menu.
  - Paused apps are resumed when Imp Lab quits, when it starts after a crash, and when Pulse is turned off.
- **Changed from the plan:**
  - The rows are updated in place rather than kept in a virtualised list.
  - No Now and Earlier tabs until Version 2.
  - Icons and names reuse Imp Studio's code.
  - A Windows-folder program with its own window counts as an app.
  - Task Manager sits in the dock's one right-click menu.
- **Found while building:**
  - A first cost test counted the test runner's other threads and failed now and then.
  - Timing one thread doesn't work either: Windows counts thread time in 15.6 ms steps.
  - The median wall time of a reading is steady: at most about 6.3 ms, 5.2 ms of it Windows' own call. Once a second, that's under 0.65% of one core.
  - The column headings slid out of line when the scroll bar appeared, so they now move with it.
- **Evidence:** Core 397 (+7 `PcPanelLogicTests`), Processing 182, Windows 213 of 213 (+6 `ProcessSamplerTests`, plus the panel and card in the window run). Snapshots of the panel (closed and open row, four looks) and the card checked by eye.
- **Not yet:**
  - the live checks with Notepad, efficiency mode against Task Manager, and Restart Explorer (Task 1.2.4.1);
  - memory, and the cost of drawing the rows, on the installed build;
  - the owner's try.

### 2026-12-15 — Who has it? built (Checkpoint 1.1, Tasks 1.1.1.1 to 1.1.3.1)

- **Built:** on branch `pc/who-has-it`, not committed or installed.
  - `Toolbox.Core/Processes/HolderProcess.cs`: the holder record and `HolderChoices`, which picks each holder's buttons.
  - `Toolbox.Windows/Interop/FileLocks.cs`: `FileLocks.Find` through Restart Manager, plus `HolderControl`, which shows, closes or ends a holder after checking its start time.
  - The amber **In use** bubble at the wheel's top-right (`InUseHit = -5`, icon `lap-lock`). The check runs after the wheel is shown and is cancelled when it closes.
  - `Wheel/InUseCard.cs`, opened from the bubble and from a failed job's **Who has it?** button.
  - Jobs mark a locked input as `InUse`, with "The file is open in another program", including a file too locked to probe.
- **Found while building:**
  - A Restart Manager check takes about 85 ms warm on this PC, not the ~30 ms guessed. It is still inside the 300 ms budget, and it can't slow the wheel's opening.
  - The hub cut long program names short. Its title now wraps to two lines.
  - Imp Lab's own brief reads of the file are left out of the wheel's check.
- **Evidence:** `dotnet build` clean. Tests: Core 390 (+19: `HolderChoicesTests`, 2 job tests), Processing 182, Windows 206 of 207 (+3 `FileLocksTests`, and the card and bubble checks inside the window run). The failure is the known screen-recording test. Snapshots of the card (four looks, End's question, free now) and the wheel (bubble idle and lit) were checked by eye.
- **Not yet:** the live checks with Word, Explorer's preview pane and a service (Task 1.1.4.2); a theme switch while the card is open; the owner's try.

## Version 0

### 2026-12-15 — Roadmap approved; building starts (Task 0.2.2.2)

- **Decided by the owner** on a voice call: build Who has it?, then the PC panel, then Earlier, one at a time, on a clean branch (`pc/who-has-it`, from `main`).

### 2026-12-15 — The PC tile opens the panel (Task 0.2.2.1)

- **Decided by the owner** on a voice call: a click on the PC tile opens the new PC panel instead of Task Manager. Task Manager stays one click away, on a panel button and the tile's right-click menu.

### 2026-12-15 — The plan written as Roadmap, Status and Progress (Task 0.2.1.2)

- **Task reference:** the owner asked that every feature be planned and documented in these three files before it is built.
- **Done:** the earlier `Plan.md` became [Roadmap.md](Roadmap.md) in versions, checkpoints, phases and tasks: Version 1 (Who has it? and the PC panel, proposed 0.13.0), Version 2 (Earlier), Version 3 (later ideas), plus what is left out on purpose and three owner decisions. `Plan.md` was removed; its content is all in the roadmap.

### 2026-12-15 — Designed on the canvas (Task 0.2.1.1)

- **Task reference:** the owner's "plan 1 and 2, and show them in the artifact", then "add option 3".
- **Done:** a "PC tools" section on the "Amir Lap redesign" canvas with five boards: WhoHasIt (interactive: the wheel's In use bubble and the holder card, with four kinds of holder), PcPanel (interactive: the tile, its card and the panel with Now and Earlier tabs), PcStates (edge cases, Arabic, dark), WheelRings (the bubble in the same corner on rings 1, 2 and 3) and PcEarlier (interactive: ranges, chart, busy stretches).
- **Checked:** the boards' markup was parsed for balanced tags and valid holes. They were not opened in a browser.
- **Decided:** "Who has it?" is a corner bubble, not a ring tile: the rings are full, it works for any file, and its appearing at all tells you the file is in use.

### 2026-12-15 — Research: Argus (Task 0.1.1.1)

- **Task reference:** the owner asked what Imp Lab could take from Argus, "a task manager built in Rust, and much faster".
- **Found:** Argus (Ray-lea/Argus) is a Windows Task Manager replacement, AGPL-3.0, about 20.6k stars, v0.8.0 (7 Dec 2026), built on Rust and GPUI Kit. Features: 30-day history, leak alerts, a file-lock finder, taskbar and desktop meters, per-program rules and read-only access for AI tools through MCP. Its speed comes from one `NtQuerySystemInformation` call per sample on a background thread with adaptive intervals, which C# can do equally well.
- **Outcome:** a ranked list for Imp Lab (who has my file, busiest apps on the PC tile, what slowed my PC earlier, alerts, PC tools for the agents, per-program rules) and what to leave out (replacing Task Manager, temperatures and disk health, its Services and Users pages). Ideas only: no AGPL code.
