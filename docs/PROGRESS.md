# Progress

Imp Lab's past, release by release, newest first. The plan is in [ROADMAP.md](ROADMAP.md), the present in [IMPLEMENTATION_STATUS.md](IMPLEMENTATION_STATUS.md). Tools with their own plan keep a detailed history of their own: [Imp Majlis](majlis/progress.md), [Imp Studio](imp-studio/progress.md), [Pulse Notes](pulse-notes/progress.md), [PC tools](pc/progress.md).

Each entry says what shipped and where its details are. How a release was checked is in the tool's own progress file, in `IMPLEMENTATION_STATUS.md` and in `DECISIONS.md`.

_Started 15 Dec 2026, at the owner's request that everything be planned and recorded in three files. Entries before that date are rebuilt from the commits._

## Planned, not built

- **16 Dec 2026 — Flagged built and tried.** Pulse now flags an app doing too much (processor, memory growing, disk, graphics card) with a dot on the PC tile, details on its card, a note when memory runs short and a Flagged tab kept for a year; the graphics card joins the record. Released in 0.13.0. [pc/progress.md](pc/progress.md).
- **16 Dec 2026 — Earlier tried by the owner; 30 days added; Flagged planned.** Earlier now keeps a month and shows 30 days. Next, Version 3 of the PC tools, Flagged: Pulse says when something is doing too much, and keeps a longer log. [pc/progress.md](pc/progress.md).
- **15 Dec 2026 — Earlier: what slowed my PC, built, not released.** The PC panel's new Earlier tab shows the last hour, today or 7 days from a small record kept every ten seconds (app names and numbers only, about 1 MB a day), marks busy stretches and lists the apps busy at any moment. [pc/progress.md](pc/progress.md).
- **15 Dec 2026 — The PC tools reworked after the owner's first try.** The PC card, the PC panel and Who has it? are now Imp Lab's frosted glass; the panel gained a grip, an X, search, six filters and three sizes (compact, standard, and large with graphs of the last three minutes); the In use bubble lost its glowing ring. [pc/progress.md](pc/progress.md).
- **15 Dec 2026 — The PC panel built, not released.** A click on the PC tile opens a panel of apps (not processes) by processor, memory or disk, with End, Pause, Efficiency mode and Open file location; the tile turns amber only after five busy seconds and its card names the busiest apps. On branch `pc/who-has-it`. [pc/progress.md](pc/progress.md).
- **15 Dec 2026 — Who has it? built, not released.** The wheel's amber In use bubble, the card that closes, shows or ends the program holding a file, and locked-file job errors that name the program. On branch `pc/who-has-it`, waiting on live checks and the owner's try. [pc/progress.md](pc/progress.md).
- **15 Dec 2026 — PC tools planned.** "Who has it?" on the file wheel, the PC panel and "Earlier", from research into Argus; designed on the canvas. The owner decided a click on the PC tile opens the panel. [pc/Roadmap.md](pc/Roadmap.md).
- **15 Dec 2026 — Three files for every part.** Every tool with a plan of its own now has a Roadmap, Status and progress file; this file was added for the app as a whole.

## Releases

### 0.14.0 — 16 Dec 2026 (`0dcc6bb`, tag `v0.14.0`)

Pulse Notes: Send to Second Me (Second Me's Task 4.13.3.3). A free note goes to Second Me as Add to today, New project or New feature; the Notes window shows what Second Me did with each, and Second Me's own nudges reach the dock. Installed on this PC and tried live. Latest GitHub release. [pulse-notes/progress.md](pulse-notes/progress.md).

### 0.13.0 — 16 Dec 2026 (tag `v0.13.0`)

The PC tools: Who has it? (the program holding a file), the PC panel (apps by processor, memory or disk, with End, Pause and Efficiency mode), Earlier (what slowed the PC, up to 30 days) and Flagged (Pulse says when an app does too much, kept a year). Latest GitHub release. [pc/progress.md](pc/progress.md).

### 0.12.0 — 15 Dec 2026 (`adfbe2e`, tag `v0.12.0`)

Imp Majlis Checkpoint 1.7, every turn on the record: a turn record on every agent reply (times, files from evidence, what a running turn is doing), delivery a cancelled wait can't break, rules that reach a running chat, and a work folder for the guest. Latest GitHub release. [majlis/progress.md](majlis/progress.md).

### 0.11.0 — 15 Dec 2026 (`21aa7c6`, tag `v0.11.0`)

Pulse Notes Version 1: today's tasks, the daily log, free and normal notes, new templates from a file, and nudges, written safely into the owner's own Obsidian notes. The first GitHub release on the website's link since 0.8.0. [pulse-notes/progress.md](pulse-notes/progress.md).

### 0.10.0 — 3 Dec 2026 (`9e87bb4`, merged `1352ea5`)

The visible rename to **Imp Lab**; File Holder (named sets of files on the dock); File Toolbox Resize v2 (Office, PDF, pictures and audio); Longshot's single Resolution control; a shortcut sheet and settings export and import. Built by a team of agents directed by Claude. `IMPLEMENTATION_STATUS.md`, "Imp Lab 0.10.0"; `DECISIONS.md`, 3 Dec.

### 0.9.1 — 19 Nov 2026 (`c7ba1e3`)

Imp Majlis Checkpoint 1.1, look before you approve: `look` and `diff` for pictures, the review rules in the skill, and no blank chat window after a theme switch. [majlis/progress.md](majlis/progress.md).

### 0.9.0 — 18 Nov 2026 (`ed7eff2`)

Group chats directed from a session: `ftb chat`, the `ftb mcp` server and the `pulse-group-chat` skill, so Claude Code or Codex can open a chat with the other agent. [majlis/progress.md](majlis/progress.md).

### 0.8.0 — 15 Nov 2026 (`1754b3e`, tag `v0.8.0`; package `703e3a5`, 16 Nov)

Imp Studio, tool #4: every app's volume, a Sound tile with a quick mixer, hotkeys for the app in front. The installer gained a double-click launcher, an install log and a mixed-version guard. [imp-studio/progress.md](imp-studio/progress.md).

### 0.7.0 — 15 Nov 2026 (`ab8a7a1`)

Pulse chat: Claude and Codex in one room, hand-offs with @. Now Imp Majlis. [majlis/progress.md](majlis/progress.md).

### 0.6.0 to 0.6.2 — 13–14 Nov 2026

- **0.6.2** (`862f8d7`, tag `v0.6.2`): installing says what happened (steps, a welcome, errors that stay).
- **0.6.1** (`3ef7982`): Longshot's marker is the scroll cursor; no pointer, no lag.
- **0.6.0** (`76b9f91`): video blur with boxes that follow what's under them, and finding personal information.

### 0.5.4 to 0.5.9 — 13 Nov 2026

- **0.5.9** (`0c3ebb4`): Longshot video, any window, region or screen to MP4 (shortcut Alt+Shift+V, `081a14d`).
- **0.5.8** (`eddc4c7`): blur for photos, click text to hide it.
- **0.5.7** (`51d924c`): Preview on the wheel's centre, Tools rings per file type, the PDF viewer and editor.
- **0.5.6** (`1ed7791`): the colour picker's magnifier and window.
- **0.5.5** (`c428465`): polish round, lit-glass wheel, Pulse Tap mode, Pro colour picker.
- **0.5.4** (`12ee177`): Longshot round 2, parts that scroll and targets.

### 0.5.3 — 8 Nov 2026 (`a5e9a94`, tag `v0.5.3`)

The glass redesign, File Toolbox and Longshot revisions, and Pulse as tool #3. Earlier the same day: the Amir Lap shell with File Toolbox as tool #1 (`1f9c605`), Longshot as tool #2 (`96734d2`) and the "Tool tiles" icon (`a280fdf`).

### File Toolbox, M0 to M8 — 20 Oct 2026

The original File Toolbox, built milestone by milestone (`873dfbf` to `5f4ae77`): the native drag-and-drop wheel (M0, M1), local processing and the `ftb` CLI (M2), real jobs from the wheel (M3), Studio (M4), metadata, palette and shell integration (M5), recipes and presets (M6), Arabic and English OCR (M7), and packaging (M8). `ROADMAP.md`, "Windows milestones".
