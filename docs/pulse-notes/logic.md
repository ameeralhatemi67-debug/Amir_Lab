---
type: logic
project: "[[projects/ideas/Amir_Lab/README|Amir Lap]]"
tags:
  - project/amir-lap
  - feature/pulse-notes
  - document/logic
created: 2026-11-21
updated: 2026-11-21
status: active
aliases:
  - Pulse Notes Logic
related:
  - "[[projects/ideas/Amir_Lab/docs/pulse-notes/idea-seed-pulse-notes|Pulse Notes Seed]]"
  - "[[projects/ideas/Amir_Lab/docs/pulse-notes/Roadmap|Pulse Notes Roadmap]]"
  - "[[projects/ideas/Amir_Lab/docs/LESSONS|Amir Lap Lessons]]"
---

# Pulse Notes — Logic

How Pulse Notes works and how to build it inside Amir Lap. Read the [idea seed](idea-seed-pulse-notes.md) first (what and why), and keep the [design file](pulse-notes-design.html) open in a browser while you read (how it looks and moves). Where this file and the design disagree, ask; don't guess.

**Words used in this file:**
- **should** is a strong default;
- **must** is required;
- **(proposed)** marks a choice we made that the owner hasn't confirmed yet. Those are listed again in §14.

---

## 1. Orientation: where this lives in Amir Lap

Amir Lap is a Windows tray app (WPF, .NET 9). Pulse is one of its tools: the dock on the edge of the screen with tiles. Pulse Notes grows the existing **Note** tile.

### 1.1 The parts of the repo you will touch

| Path | What it is | What you'll do there |
|---|---|---|
| `src/Toolbox.Core/` | Pure logic, no WPF (`net9.0`). Tested in `tests/Toolbox.Core.Tests`. | **Almost all the logic goes here:** parsing and writing the files, carry-over, the template model, the nudge rules. |
| `src/Toolbox.Core/Pulse/PulseSettings.cs` | Pulse's settings, plus the `PulseTiles` ids (`PulseTiles.Note = "note"`). | Add the Notes settings (§10). |
| `src/Toolbox.Windows/` | The WPF app, `AmirLap.exe` (`net9.0-windows10.0.19041.0`). | Windows, the toast plumbing, the Windows signals. |
| `src/Toolbox.Windows/Tools/PulseTool.cs` (+ `.Settings.cs`, `.Chats.cs`, `.Sound.cs`) | The Pulse tool:<br>• `OnTile(id)` handles tile clicks, and the Note case opens `NoteWindow`.<br>• `CardFor(id)` builds the hover card of each tile.<br>• `Update(...)` refreshes the tiles and **resets the label of every tile not on a fixed list** (see §8.6).<br>• Settings change through `Save(Action<PulseSettings> edit)`. | Add `PulseTool.Notes.cs` (a new partial), like `PulseTool.Sound.cs`. |
| `src/Toolbox.Windows/Pulse/PulseMonitor.cs` | Pulse's existing file watchers (`FileSystemWatcher` with a debounce). | The pattern to copy for watching the note files. |
| `src/Toolbox.Windows/Pulse/PulseWindows.cs` | `PulseToast` (the 7-second top toast) and `NoteWindow` (today's Quick note, saved to `note.txt`). | Read both: `NoteWindow` is the pattern to grow from. |
| `src/Toolbox.Windows/Pulse/PulseTileView.cs` | One tile on the dock: `SetLabel`, `SetUsage` (ring), `SetStatus` (badge). | The tile states (§8.6). |
| `src/Toolbox.Windows/Pulse/DockWindow.cs` | The dock window itself. It already knows full-screen apps (`FullScreenAppIn`). | The edge glow (§8.5). |
| `src/Toolbox.Windows/Theme/` | `GlassWindow` (frame, backdrop, `PlaceNear`, `MakeDragHandle`, `NoActivate`), `ThemeResources` (brushes), `Lang` (`Lang.T(en, ar)`, `Lang.Flow`), `Motion` (`Motion.FromTo`). | Build every window on these. |
| `src/Toolbox.Windows/Home/SettingsPage.cs` | UI helpers: `Glyph`, `Button`, `TextBox`, toggles. | Settings rows for Notes. |
| `tests/` | xUnit: `Toolbox.Core.Tests`, `Toolbox.Processing.Tests`, `Toolbox.Windows.Tests`. `HomeWindowTests` builds every window off-screen and can save snapshots. `HomeWindowTests.Chat.cs` shows how to test a theme and language switch while a window is open. | Your tests (§12). |
| `docs/LESSONS.md` | Bugs that came back, with their rules. | **Read before building any window.** |

### 1.2 Build, test, look

```powershell
dotnet build FileToolbox.sln
dotnet test FileToolbox.sln
# Window snapshots, saved as PNG files:
$env:AMIRLAP_SNAPSHOT_DIR = "C:\temp\snaps"; dotnet test tests/Toolbox.Windows.Tests --filter HomeWindowTests
```

**Running your Debug build safely:**
- The Debug app is `src\Toolbox.Windows\bin\Debug\net9.0-windows10.0.19041.0\AmirLap.exe`.
- Amir Lap runs **one copy per user**. If an installed Amir Lap is running, quit it from the tray first, or the Debug copy won't start.
- **Give the Debug copy its own data folder**, so it never touches real settings. Set `AMIRLAP_DATA` (read by `AppPaths`) before starting it:
  ```powershell
  $env:AMIRLAP_DATA = "C:\temp\amirlap-dev"; & ".\src\Toolbox.Windows\bin\Debug\net9.0-windows10.0.19041.0\AmirLap.exe"
  ```
- **Use a scratch vault**: a folder with made-up copies of the note files. Never point a Debug build at real notes.
- Don't run the installer over an installed copy. `docs/TESTING.md` has the rest.

The app keeps its data in `%LOCALAPPDATA%\AmirLap\` (or in `AMIRLAP_DATA` when it is set). Pulse's own files are in its `pulse\` subfolder (`ClaudeCodeConnection.DefaultDataDir`); today's `note.txt` lives there.

### 1.3 House rules that apply to every change

- **Every string has English and Arabic:** `Lang.T("Today's tasks", "مهام اليوم")`. Layout follows `Lang.Flow`, which mirrors the window for Arabic. If you can't write the Arabic, put your best attempt and list it in the pull request; the owner will fix it.
- **Every window works in light and dark, English and Arabic, and survives a theme or language switch while it is open.** See the LESSONS entry "A window that rebuilds must let go of the parts it reuses".
- **No networking in product code.** `ArchitectureTests` (in `Toolbox.Core.Tests`) fails otherwise. It only inspects Amir Lap's own assemblies, so check any new package's dependencies by hand.
- **Logic in Core, Windows code thin.** Anything with a rule in it (parsing, dates, carry-over, when to nudge) goes in `Toolbox.Core` with unit tests. The WPF side only draws and wires events.
- **No new NuGet package without asking the owner.** The one expected exception is the toast library, which gets its own spike first (§9).

---

## 2. The model in one picture

```
            ┌───────────── Toolbox.Core (pure, tested) ──────────────┐
 vault .md ─┤ NoteFile (read bytes → lines, encoding, newline)      │
 files      │   ├─ TaskLog   (entries of tasks)      ← Daily tasks   │
            │   └─ FieldLog  (entries of key: value)  ← Daily log    │
            │ NoteWriter (patch lines, re-check, atomic replace)    │
            │ CarryOver  (what's left, moved/dropped marks)         │
            │ NoteTemplate (what a note is: file, fields, nudge)    │
            │ TimeText   (parse "945", "2:10p"; format 9:45 AM)     │
            │ NudgePlanner (state machine, fake clock in tests)     │
            └──────────────────────────────┬────────────────────────┘
                                           │
            ┌──────── Toolbox.Windows (WPF, thin) ───────────────────┐
            │ PulseTool.Notes   (tile click, card, glow, toasts)    │
            │ BeforeTodayWindow · TodayWindow · LogWindow ·         │
            │ NotesWindow · TimeWheel (control)                     │
            │ NudgeSignals  (unlock, idle, busy → NudgePlanner)     │
            │ Toasts        (Windows notifications, §9)             │
            └────────────────────────────────────────────────────────┘
```

The names are suggestions. Keep them if you have no better ones, so the owner and Claude can find things.

---

## 3. The file contract (the most important section)

The user writes these files by hand too. Pulse **reads tolerantly** and **writes exactly**: it accepts every variant a human writes, writes one clean canonical form, and never touches lines it didn't mean to change.

### 3.1 What every note file shares

- **Encoding:** read UTF-8 with or without a BOM. Write back the way it was found: BOM or no BOM, `\r\n` or `\n`, and with or without a final newline.
- **Shape:** an optional **header** (everything before the first separator line), then **entries**, newest first. Entries are separated by a line that is exactly `---` after trimming spaces.
- **An entry starts with a date line.** Accept `d/M/yyyy` with 1 or 2 digits for day and month, optionally followed by a time. These are all valid:
  ```
  21/11/2026 8:42 AM
  3/9/2026 9:07am
  14/9/2026
  16/9/2026 10:38 am
  ```
- **Write dates and times in one canonical form,** always with `CultureInfo.InvariantCulture` and the Gregorian calendar:
  - date: `d/M/yyyy`
  - time: `h:mm tt`, for example `8:42 AM`
  - Never use the current culture: on an Arabic system it gives Hijri years and Arabic-Indic digits. Write one test for this with `CultureInfo.CurrentCulture = new CultureInfo("ar-SA")`.
- **"Today"** is the local calendar date, with the day starting at midnight in version 1. Work it out again **on every write**, not once when the window opens. If the date changed while a window was open overnight, show a short "It's a new day" bar and reload, instead of writing into yesterday.

### 3.2 The tasks file (Daily tasks)

Example, made up (the real file has the same shape):

```markdown
my daily logs

---
21/11/2026 8:42 AM
- [x] Fix the login form validation | 9:30 AM
- [ ] Write the release notes
---
19/11/2026 9:05 AM
- [x] Set up the test project | 11:20 AM
- [>] Remove the placeholder texts on the settings page | moved 21/11
- [-] Finish the onboarding mockup
---
```

**Task line grammar:** `- [c] text` with an optional `| stamp` at the end.

| Mark `c` | Meaning | Written by Pulse |
|---|---|---|
| ` ` (space) | open | when a task is added, or a tick is undone |
| `x` or `X` | done | `- [x] text \| h:mm tt` (the finish time) |
| `>` | moved to a later day | `- [>] text \| moved d/M` |
| `-` | dropped | `- [-] text` |
| anything else | unknown | read as-is; never rewritten |

**Reading the finish stamp: use a strict pattern, not the typed-time parser.**
- Only look for a stamp on **done** lines (`[x]` or `[X]`).
- A stamp is a time **at the very end** of the line, after a `|`. It must match a strict pattern: hour, optional `:mm`, optional space, then `am` or `pm` in any case. These all count: `| 9:30 AM`, `| 10:07am`, `| 11: AM` (read as 11:00 AM).
- **The no-pipe form** (`… 10:35 Am`) is shown as the finish time when it matches the same strict pattern, but Pulse never deletes it.
- Anything else stays part of the task's text, so `Compare A | B 2` and `Meeting at 3:00 PM about X` are never mistaken for stamps. Test both.
- Task text can hold `[[wikilinks]]`, `|`, Arabic and English. Keep it exactly as written.
- Lines in an entry that aren't tasks (notes, blank lines) are kept and never moved.

**Writing:**
- Ticking writes ` | 9:30 AM`.
- Changing the time rewrites only that stamp. A no-pipe stamp becomes the canonical ` | h:mm tt`, because the user asked for the change.
- Unticking removes a trailing ` | time` stamp, and nothing else.

### 3.3 The log file (Daily log)

Example, made up:

```markdown
> Date: <day/month/year>
> Fasting: True or false
> sleep: Total | First sleep | Second sleep
> walk: Total steps
> Food: Breakfast> ~When | Lunch ~When | Dinner ~When
> Screen Time: Time in h, m

the new days are always the top insertions

---
21/11/2026
- fasting: false
- sleep: 7h 10m | 11:30pm - 6:40am
- walk: 3,120
- food: Breakfast = eggs and toast ~8:15am | Lunch = rice and grilled chicken ~1pm
- screen Time: 5h 40m
---
20/11/2026
- fasting: true
- sleep: 6h | 1:00am - 7:00am
- walk
- food
- screen Time
---
```

- **Field line:** `- key: value`. The key matches case-insensitively and ignores spaces around it (`Fasting`, `fasting`, `screen Time` and `screen time` are the same key). A line with a key and no value (`- walk`) is a **blank field**.
- **When patching a field, keep the key exactly as the line already spells it.** For a new entry, use the spelling of the most recent entry; if there is none, use the template's.

**Value formats Pulse writes** (the owner's own style):

| Field | Value Pulse writes |
|---|---|
| fasting | `true` / `false` |
| sleep | `Xh Ym \| a - b`, plus `\| c - d` for a second sleep. Times are lowercase with no space: `11:40pm`. The total adds both sleeps across midnight. Drop ` 0m`: `6h`, not `6h 0m`. |
| walk | a number with a thousands comma: `2,450` |
| food | `Breakfast = text ~8:15am \| Lunch = text ~1pm \| Dinner = text ~9pm`. Leave out meals with no text. |
| screen time | `6h 53m` |

**A new log entry** is created the first time any field is filled. It is written at the top with **every key of the template in the template's order**: `fasting: false`, then filled values, with unfilled keys as blank lines. This is how the owner writes it by hand. Opening and closing the log without filling anything writes nothing.

### 3.4 Where a new entry goes

- Insert it **right after the header**: before the first `---` line, as `---` + the new entry. If the file has no `---` yet, add one after the header.
- If the file doesn't exist, create it with the template's header (for the log, the `>` template block), then the entry.
- Look for today's entry first, so there is never a second one. Today's entry is the first entry whose date is today.

### 3.5 Writing safely: patch, re-check, replace

This is the rule that protects the user's writing. **Pulse holds no copy of the file it trusts over the disk.**

1. **Read** the file's bytes. Remember its hash.
2. **Compute the edit** as line operations: insert these lines at index *i*, or replace line *j* with this text.
   - Each edit names its target by **identity**, not by index alone. The identity is: which entry (its date, plus which one if two entries share a date), the line's original text, and its occurrence number among identical lines in that entry. Two identical task lines in one day are normal.
3. **Just before writing, read the file again.**
   - If the hash still matches, apply the edit.
   - If it changed (the user typed in Obsidian), parse again and re-apply **every** edit by identity.
   - **One action is all or nothing.** Carry-over, for example, touches many lines; if any target is missing, write nothing. Reload the view and show "The note changed in Obsidian. Shown again."
4. **Write the result:**
   - Write the new text to a temporary file in the same folder. Give it a name that starts with a dot, so Obsidian ignores it: `.daily_loged_tasks.md.pulse-tmp`.
   - Swap it in with `File.Replace(tmp, target, null)`. When the file doesn't exist yet, use `File.Move(tmp, target)` instead, because `File.Replace` throws.
   - Keep one backup of the **bytes you read in step 3**, written separately to `%LOCALAPPDATA%\AmirLap\pulse\backups\<file>.bak`. Don't pass the backup path to `File.Replace`: the vault may be on another drive, and .NET deletes a backup that sits on a different volume.
5. **Reload the view from the file** after writing. The screen always shows what is on disk.

Also:
- **Read on open and on window activation.** If the file changed since the last read, re-render.
- A `FileSystemWatcher` (500 ms debounce, like `PulseMonitor`) keeps the **tile state** current while the window is closed. It must survive the file being replaced, which looks like a delete plus a create.
- **After each write, when the watcher fires, read once more** and check that your line is still there. An editor holding unsaved text could save over Pulse's change a moment later. If the line is gone, show "Obsidian saved over this change. Tick it again." This is a manual test in §12.
- **If the file is locked,** retry 3 times about 150 ms apart. Then show "Couldn't save, the note is in use. Try again." and re-render from disk. Don't keep the change in memory: the disk stays the only truth.

### 3.6 The round-trip test that proves it

Fixtures in `tests/Toolbox.Core.Tests/Fixtures/PulseNotes/` must be made up, but must contain every quirk listed above:
- dates with and without a time;
- `10:38am`, `11: AM`, `10:35 Am` with no pipe;
- a trailing `\`;
- the `>` template block;
- mixed key case;
- blank keys;
- `\r\n` and `\n` files;
- a BOM file;
- Arabic task text.

**Parse, then write with no edits: the bytes must be identical.** Then do one edit, and check that every other line is identical byte for byte.

**Two setup traps:**
- **Git rewrites line endings.** The repo's `.gitattributes` has `* text=auto`, so a committed `\r\n` fixture comes back as `\n` on another PC and the test fails. Either:
  - keep the fixtures as `\n` and build the `\r\n`, BOM and no-final-newline variants in test code from the same text (simplest); or
  - add `tests/**/Fixtures/** -text` to `.gitattributes`.
- **Fixtures must be copied next to the tests.** `Toolbox.Core.Tests.csproj` copies nothing today. Add:
  ```xml
  <ItemGroup>
    <None Include="Fixtures\**\*" CopyToOutputDirectory="PreserveNewest" />
  </ItemGroup>
  ```
  Then load a fixture with `Path.Combine(AppContext.BaseDirectory, "Fixtures", "PulseNotes", name)`.

> The owner's real files must not be committed: this repo is public. To check against real files, write an opt-in test that only reads. It runs only when a new environment variable, `AMIRLAP_NOTES_LIVE`, holds the path of a folder of real notes. This is like the `=1` flags of the live chat tests, but holds a path.

---

## 4. Templates: one engine for every note kind

### 4.1 What a template is

A template describes a note. Daily tasks and Daily log are the first two templates, built in. Later the user can make more (§4.4). Stored in settings (§10):

```csharp
public sealed class NoteTemplate
{
    public string Id { get; set; } = "";              // "tasks", "log", or a new id
    public string Name { get; set; } = "";            // shown; Arabic via NameAr
    public string? NameAr { get; set; }
    public string Kind { get; set; } = "checklist";   // checklist | fields | plain
    public string File { get; set; } = "";            // path relative to the vault folder
    public string Header { get; set; } = "d/M/yyyy h:mm tt"; // or "d/M/yyyy"
    public bool NewestOnTop { get; set; } = true;     // version 1 only supports true
    public bool OpensWithCarryOver { get; set; }      // checklist only
    public List<NoteField> Fields { get; set; } = []; // fields only
    public NudgeRule? Nudge { get; set; }
}

public sealed class NoteField
{
    public string Key { get; set; } = "";       // as written in the file: "sleep"
    public string Label { get; set; } = "";     // "Sleep"
    public string Type { get; set; } = "text";  // yesno | timeranges | number | duration | meals | time | text  ("meals" is shown as "Text + time" in the builder)
    public string About { get; set; } = "today";// today | yesterday | lastNight  (shown under the label)
    public string Part { get; set; } = "morning";// morning | endOfDay  (when it is asked)
}
```

Each field type has a `Parse(string value)` and a `Format(value)` in Core, with tests. **One field per line, written back the same way.**

### 4.2 The two built-in templates

| Template | Kind | Default file | Header | Opening step | Fields |
|---|---|---|---|---|---|
| Daily tasks | checklist | `Daily tasks.md` | `d/M/yyyy h:mm tt` | carry-over | (tasks) |
| Daily log | fields | `Daily log.md` | `d/M/yyyy` | none | fasting · yesno · today · endOfDay; sleep · timeranges · lastNight · morning; walk · number · yesterday · morning; food · meals · today · endOfDay; screen Time · duration · yesterday · morning |

- **The defaults are neutral names** inside the folder the user picks. Pulse creates the files when they don't exist.
- **The owner's own setup** points at existing files instead:
  - vault root: their Obsidian vault;
  - tasks file: `personal_logs/daily_loged_tasks.md`;
  - log file: `personal_logs/daily_logs_lifestyle.md`;
  - normal note: `personal_logs/to_research.md`.
  
  The owner sets these in settings. They are not code defaults.
- **The vault folder** is the folder Obsidian opens as the vault (its root). Note paths are relative to it, so `obsidian://` links work.

### 4.3 Normal notes and free notes

- **Normal note** (`Kind = "plain"`, e.g. `To research.md`):
  - **Open** opens it in Obsidian, or with the default app.
  - **Add to top** inserts `- [ ] text` after the header (the first non-empty block). It uses the same safe write.
- **Free notes** live in the app until sent: `%LOCALAPPDATA%\AmirLap\pulse\notes\inbox\<id>.md`, saved as you type, like `NoteWindow` does today. **Send to…** offers two choices:
  - **New file in a folder:**
    - named `yyyy-MM-dd <title>.md`. The title is the first sentence or the first six words, whichever is shorter, with characters Windows forbids removed. `Idea: a weekly look-back. Every Sunday…` becomes `2026-11-22 Idea a weekly look-back.md`;
    - the name can be edited before sending;
    - if the name is taken, add ` (2)`, ` (3)` and so on.
  - **Add to a note:** a dated line `d/M/yyyy` and the text go at the top of the target note, under its header.
  - The last 3 places used stay as one-click chips.
  - Once a free note is sent, it leaves the inbox.
  - **"Keep for later"** leaves it in the inbox, and the card counts it ("2 waiting").
- **Migration:** today's `note.txt` becomes the first free note on first run, if it has text. Never lose it.

### 4.4 New template from a file (a later checkpoint)

There is no blank form builder. The flow has three steps:
1. The user picks an existing `.md` file.
2. Pulse reads its newest entry and lists each line. The user picks the line's type and which day it is about. Step 2 of the design shows this.
3. When to ask: the due time, work days and opening step.

Build it only after the two built-in templates work, because it reuses their parser and field types.

---

## 5. Daily tasks: the flow

### 5.1 Clicking the Note tile

- If a template note is **due and not done**, the click opens it. The order is tasks, then the log.
- Otherwise the click opens the **Notes window** (§7).
- Hovering the tile shows the **Notes card**: Today's tasks, Daily log, To research, Free note, each with its state. Build it in `PulseTool.CardFor`, the same way the Sound tile's card is built (`DockWindow` cards, `MarkInteractive`).
- **Before the Notes window exists** (until Roadmap Checkpoint 1.6):
  - the click opens the due note, otherwise today's tasks;
  - the Today window has a small **Quick note** link that opens the old `NoteWindow`, so nothing the owner uses today disappears.

### 5.2 "Before today" (carry-over)

Shown only when today's tasks entry **does not exist yet**. Only entries from **the last 7 days** count *(proposed)*.

- **Last work day:** the most recent entry before today, if it is within the 7 days. List its open tasks (`[ ]`).
- **Earlier this week:** open tasks from older entries within the 7 days, folded, with a count. Each one shows its day ("Tue 17/11").
- **If no entry in the last 7 days has an open task** (after a holiday, say), skip this window and open Today directly.
- **Nothing is pre-ticked.** The button reads "Bring N to today", or "Start today fresh" when nothing is ticked.
- **Never touched:**
  - open tasks older than 7 days;
  - the tasks under a fold the user never opened.

**On confirm, one all-or-nothing safe write (§3.5) does all of this:**
1. Insert today's entry at the top: the header `d/M/yyyy h:mm tt` with the time of the click, then each brought task as `- [ ] text`, in the order shown.
2. In the old entries, mark each brought task `- [>] text | moved d/M`, where `d/M` is today.
3. Mark each task the user **saw** but didn't pick `- [-] text`. That means the last work day's list, plus the folded list only if it was opened.

Closing the window without confirming writes nothing; it opens again next time.

**When are today's tasks "done" for the nudges?** When today's entry exists and holds at least one task. "Start today fresh" creates the entry; the nudges stop once the first task is added.

### 5.3 The Today window

It shows **only today's entry**, plus:
- progress: "2 of 5" and a ring;
- the **Add** box (Enter adds);
- **Open in Obsidian**.

What each action does:
- **Tick:** writes `- [x] text | <now>`. The tick animates and the stamp fades in (see the motion table in the design file).
- **Untick:** writes `- [ ] text`, without the stamp.
- **Click the stamp** to change the time. A panel opens under the task with the time in large print, steps of −1 h, −15, −5, +5 and +15 minutes, and a typed box (§5.4).
  - **Save** rewrites that line.
  - **Cancel** leaves it.
  - Esc closes the panel.
- **Add:** appends `- [ ] text` at the end of today's entry, before the next `---`. Empty text adds nothing.
- **"Ticked late? Click a time to set when you really finished."** shows once anything is ticked.
- Editing or deleting a task's text happens **in Obsidian** in version 1. Pulse re-reads on focus.
- **Open in Obsidian:**
  - opens `obsidian://open?vault=<vault name>&file=<path relative to the vault, URL-encoded>`. Today's entry is at the top of the file, so opening the file shows it; there is no jumping to a line;
  - the vault name is the vault folder's name, as listed in `%APPDATA%\obsidian\obsidian.json`;
  - if there is no `obsidian:` handler in the registry (`HKEY_CLASSES_ROOT\obsidian`), the button says **Open file** and opens the `.md` file with the default app (`UseShellExecute = true`).

### 5.4 Typed times: one parser for every time box

`TimeText.Parse(text, current)` in Core, used by the task stamp and by the log's wheel:

1. Keep the digits. Reject fewer than 1 or more than 4.
2. Read the hour and minutes:
   - 1 or 2 digits are the hour, with minutes 0;
   - 3 or 4 digits: the last two are the minutes. `945` is 9:45 and `1140` is 11:40.
3. Reject minutes over 59 or an hour over 23.
4. Set AM or PM:
   - a `p` anywhere means PM and an `a` means AM: `2:10p`, `930a`;
   - with neither letter, keep the AM/PM of the current value. So while editing 9:30 AM, `1145` is 11:45 AM;
   - an hour of 13–23 is read as 24-hour time.
5. Return the minutes since midnight, or null for "not a time". A null keeps the old value.

**Tests:** `945`, `0945`, `1140p`, `2:10p`, `12a` (which is 0:00), `12p` (12:00), `2359`, `2400` (rejected), `9:75` (rejected). Arabic-Indic digits (`٩٤٥`) are for later.

This parser is for what the user **types**. Reading stamps from the file uses the strict pattern in §3.2.

---

## 6. Daily log: the flow

The window opens straight on today (there is no carry-over step). It has two parts, with a header chip for each:
- **This morning (now):** sleep, steps and screen time.
- **This evening:** fasting and food, *asked at 4:15 PM with Close the day*.

**The fields:**

| Field | Control | Written |
|---|---|---|
| Sleep | two time buttons, *slept* → *woke*, with the total next to them; "+ Add a second sleep" adds a second pair | when the wheel's Done is pressed |
| Walk (yesterday's steps) | a number box | 600 ms after typing stops |
| Screen time (yesterday, from the phone) | an hours box and a minutes box | 600 ms after typing stops |
| Fasting (today) | No / Yes, No by default | at once |
| Food (today, about when) | Breakfast, Lunch and Dinner rows, each with a text box and a `~time` button that opens the wheel | text 600 ms after typing stops; time on Done |

- **Progress** is "n of 5". Fasting counts as filled once the entry exists, because it defaults to `false`.
- **Each change patches its own line** (§3.5). Nothing waits for a Save button.
- **"Like last night"** reads the same field from the previous entry. If there isn't one, the chip is hidden.

### 6.1 The time wheel (a reusable WPF control)

- It has three columns: **hour** (1–12), **minutes** (steps of 5) and **AM/PM**. The middle row is the value, inside a highlighted band.
- The **mouse wheel** turns the column under the pointer.
- **Up and Down** change the focused column. **Left and Right** move between columns. **Enter** is Done, and **Esc** cancels.
- **Arrows** above and below each column do the same as Up and Down, for mouse users.
- **Chips:**
  - **Now** (the current time, rounded to 5 minutes);
  - **−15 min**;
  - **Like last night** (or "Like yesterday" for meals).
- **The typed box** uses `TimeText.Parse`. Typing sets any minute, not only fives.
- **Motion:** numbers slide a little in the direction of change, and the popover opens with a short fade and scale. The motion table at the end of the design file has the numbers. Use `Motion.To` / `Motion.FromTo`: they already do nothing when the app's reduced-motion switch (`Motion.IsReduced`) is on.
- The −15 min chip, "Like last night" and the typed box are as drawn. Simplify them if they fight you, and say so in the pull request.
- It opens as a small glass popover beside the field. It must stay on screen, mirrored for Arabic. The colour picker's `ColourWindow.Spot` already does edge-aware placement.

### 6.2 When each part is done

- **The morning part** is done when sleep, walk and screen time are filled.
- **The end-of-day part** is done when the entry exists and at least one meal has text. Fasting always has a value.

---

## 7. The Notes window and the Notes card

- **The card** (on hover over the Note tile) has rows for Today's tasks (state), Daily log (n of 5), To research (open count) and Free note (n waiting). Clicking a row opens that note.
- **The Notes window** has three sections:
  - **Template notes:** each with Open, Edit template and Open in Obsidian, plus "New template from a file" (a later checkpoint).
  - **Normal notes:** each with Open and an "Add to top" box.
  - **Free note:** a capture box, **Send to…**, "Keep for later" and the inbox count.
  - A header line shows the vault folder.
- **First run** (no vault folder set): a small window of its own, built in Roadmap Checkpoint 1.3, before the Notes window exists.
  1. "Pick the folder where your notes live" opens a folder picker. Pulse reads `%APPDATA%\obsidian\obsidian.json` and offers the known vaults first.
  2. Pulse offers the files: the tasks file, then the log and the normal note, each with its neutral default name or an existing file the user picks. The owner picks their existing files here.

### 7.1 Send to Second Me (Second Me's Task 4.13.3.3)

Second Me's side of the contract is `second_me/docs/Pulse_Notes_Bridge.md`; Pulse builds against it and never changes it. Files only, inside the notes vault:

- **Pulse writes** one Markdown file per note into `<vault>\Second Me\inbox\` (making `inbox` if it is missing, never `Second Me` itself: without that folder Second Me isn't reading this vault, and Send to says so). **Pulse only reads** `<vault>\Second Me\pulse.json` and never changes, moves or deletes anything else there.
- **Send to › Second Me** has three choices: *Add to today* (`send_to: today`), *New project* (`send_to: project`) and *New feature* (`send_to: feature` plus `project: <name or id>`; a name Second Me doesn't know waits on its Inbox page to be sorted). The project box offers names from pulse.json's optional `projects` list, the projects used before, and the projects Second Me filed notes under.
- **The file:** front matter, then the note; UTF-8 without BOM, `\n` line breaks, at most 64 KB. Named `yyyy-MM-dd HHmm.md`, then `yyyy-MM-dd HHmm (2).md`… A name is skipped when it is in the inbox (in any case), in the sent list, or in pulse.json's `notes`, since Second Me reads each name once, ever. It is written under `.<name>.<random>.part` (a dot name, so Obsidian hides it, not ending in `.md`, so Second Me ignores it) and then renamed without overwriting. It is never written again.
- **States:** the sent notes are remembered in app data (`pulse\notes\second-me-sent.json`: file name, kind, project, first line, time; 30 days). The Notes window's *Sent to Second Me* list shows each with pulse.json's state (to sort, filed · where, on today, done, removed from today, cleared) or *Sent* until Second Me has read it. pulse.json is read again whenever its time or size changes; only that list is redrawn, so typing isn't disturbed. The Note tile's card adds a Second Me row (n to sort / n sent).
- **Nudges:** `SecondMeNudgePlanner` (Core) passes on pulse.json's `nudges` the way §8 nudges: inside the work day, outside quiet time, while the user is here, at a pause, never while busy, a notification first and the glow card next. One at a time: it holds while Pulse Notes' card is up or nudged in the last two minutes. Snooze (30 min) and Not today are kept per nudge id (`second-me-nudges.json` in app data). An id comes back when its snooze ends, or when its count grew and the repeat time passed; it goes when Second Me drops it. *Open* opens Second Me (`pulse.notes.secondMeUrl`, `?tab=inbox` or `?tab=today`); `pulse.notes.secondMeNudges` turns them off.

---

## 8. Nudges

### 8.1 The idea

A note has a **due window**, not a ring time. Pulse starts asking when the user is actually at the laptop, waits for a natural break, and comes back about every hour. It takes turns between a **Windows notification** and **Pulse's own glow and card**, and keeps going until the note is done, snoozed or set to "Not today". It never builds up while the user is away. The tile always shows the state, so the quiet signal never stops even when notifications are hidden.

### 8.2 `NudgePlanner`: pure logic in Core

Put all the rules in one class with an injectable clock and signals, so every rule is a unit test. The Windows layer only feeds it signals and carries out what it decides.

The code below is a **sketch**: shape the interface as you like, but keep the rules in §8.3 testable.
- `Busy` comes from `SHQueryUserNotificationState`. Busy is any of busy, full-screen D3D, presentation mode or quiet time. `DockWindow.FullScreenAppIn` is private and only looks at the dock's own screen.
- **Tick the planner every 5 seconds while a nudge is waiting to fire** (so a 15-second pause in typing can be seen), otherwise once a minute, and on every signal change. `GetLastInputInfo` is cheap.
- **Save the planner's state for the day** (last nudge time, rung, active minutes, snoozes) in `nudges.json`, so restarting the app doesn't fire again at once.

```csharp
public interface INudgeSignals
{
    DateTime Now { get; }                    // local time
    TimeSpan SinceLastInput { get; }         // from GetLastInputInfo
    bool Busy { get; }                       // full screen, presenting, quiet time (SHQueryUserNotificationState)
    DateTime? LastUnlockOrResume { get; }    // SystemEvents.SessionSwitch / PowerModeChanged
    bool IsNoteOpen(string templateId);      // the note's window is open
}

public enum NudgeKind { Toast, Glow, CloseTheDay, ClearToast }

public sealed record NudgeAction(NudgeKind Kind, IReadOnlyList<string> TemplateParts, int Rung);

// Called once a minute, and whenever a signal changes (unlock, file change, window closed).
public IReadOnlyList<NudgeAction> Tick(INudgeSignals s, IReadOnlyList<NotePartState> parts);
```

**States per note part** (Daily tasks; the log's morning part; the log's end-of-day part):

```
NotDue ──due time on a work day──▶ Due ──first nudge──▶ Nudged(rung n) ──▶ … ──▶ Done
                                     │                        │
                                     └── Snoozed(until) ◀──────┘   Off (Not today / day off)
```

- **Done** comes from the **file** (§5.2, §6.2), so a note written in Obsidian counts.
- Snooze and "Not today" are saved in app data (`%LOCALAPPDATA%\AmirLap\pulse\nudges.json`, keyed by date), **never in the vault**.

### 8.3 The rules, as tests

All times are the defaults. Every one is a setting (§10).

| # | Rule | Test case |
|---|---|---|
| R1 | **Due** after 8:00 AM on work days (Sunday to Thursday by default). | Friday → nothing all day. |
| R2 | **Present** means input within the last 2 minutes. Nothing fires and no time counts while the user is away. | Away 9:00–11:00 → no nudges then, and no pile-up when they return. |
| R3 | **First nudge:** it becomes possible 3 minutes after the first present moment in the due window, counted from arrival. It fires at the first **pause** after that: no input for 15 seconds. It never fires mid-keystroke. | Unlock at 9:04, a pause at 9:07 → toast at 9:07. Typing nonstop until 9:12 → toast at the 9:12 pause. |
| R4 | **Later nudges, at a natural break:** an unlock, a resume, or input coming back after 5 or more idle minutes. At one of these, fire if at least **30 active minutes** have passed since the last nudge. | Toast at 9:07, a 6-minute break, back at 9:52 → glow at 9:52. |
| R5 | **Later nudges, without a break:** once **60 active minutes** (the "ask again" setting) have passed since the last nudge, fire at the next 15-second pause. | No break after 9:52 → toast at the first pause after about 10:52. |
| R6 | **Busy:** full screen, presenting or a game holds the nudge, and it fires after. Holding doesn't count as a nudge. | Presenting 10:00–10:40 → the 10:07 nudge fires at 10:40 or later. |
| R7 | **No limit until the work end.** The channel alternates: rung 1 toast, rung 2 glow and card, rung 3 toast with new words, and so on. After the work end, nothing more that day; Close the day (R12) covers the end. | Never done → a nudge about every hour of real work, then nothing after 5:00 PM. |
| R8 | **One nudge for everything due.** When tasks and the morning log are both due, one nudge asks for both. | Both due at 9:07 → one toast, "Start your day: tasks and log". |
| R9 | **The note is in use:** no nudge for it while its window is open **and** was used in the last 10 minutes. A window left open and forgotten doesn't silence the nudges all day. | Today window open since 9:00 and untouched → nudges continue from 9:10. |
| R10 | **Done:** nudges stop for that part. Any toast about it is removed from the notification centre (`ClearToast`). | Done in Obsidian at 11:00 → nothing after 11:00. |
| R11 | **Snooze** for 30 minutes or 2 hours restarts the count from the end of the snooze. **Not today** turns the part off for the day. | Snooze 30 at 9:07 → next nudge no sooner than 9:37 (and still only when present and at a break). |
| R12 | **Close the day** comes 45 minutes before the work end (5:00 PM by default) if tasks are unticked or the end-of-day log isn't done. It repeats every 20 active minutes until the work end. | 4:15 PM → "Close the day: 3 tasks not ticked". |
| R13 | **Off days and quiet hours:** no toasts and no glow. The tile still shows the state, and opening the note still works. | Saturday → the tile can show "Start" if the user opens Pulse; no pop-ups. |
| R14 | **Each toast replaces the previous one** for the same parts (same tag and group). The notification centre never holds more than one per part. | Three rungs → one notification in the centre. |

### 8.4 Wording

Each rung needs its own text. Keep it short, kind and specific, and give every line an Arabic version. Toasts state counts, never guilt. Draft:

| Rung | Title | Body |
|---|---|---|
| 1, tasks only (before the log exists, Roadmap Checkpoint 1.4) | Write today's tasks | {n} left from {day}. About a minute. |
| 1, tasks and log (from Roadmap Checkpoint 1.5) | Start your day: tasks and log | {n} tasks left from {day}, and last night's sleep. About a minute. |
| 2 (glow card) | Still no list for today | {n} from {day} are waiting. |
| 3 | It's almost {time}, no list yet | Pick, add, go. |
| Close the day | Close the day: {n} tasks not ticked | Tick what you did, and add today's fasting and food. |

**The toast buttons:**
- **Open** opens the due note.
- **Snooze 30 min** (with a 2-hour choice if the toast layout allows it).
- **Not today.**
- Close the day has **Close the day** and **In 20 min**.

### 8.5 The glow and the card

- **The glow:** `DockWindow` draws a 4 px amber line on its inner edge (the side facing the screen's middle). It breathes, with opacity 0.45 → 1 → 0.45 over 2.4 s. It stops when the note opens or the part is done. With animations off it is steady.
- **The card:** a small card next to the dock ("Still no list for today", with an **Open** button). It must not take focus (`NoActivate`, like `PulseToast`).
  - It stays until it is clicked, the note opens, or the next rung comes.
  - It hides while the user is away or busy, and comes back when they return.
- **If the dock is hidden** (slide or tap mode): the thin line that stays on screen glows instead.

### 8.6 Tile states (always on)

| State | The tile shows |
|---|---|
| Due, not started | amber dot, label "Start" |
| Tasks in progress | ring (done ÷ total), label "2/5" |
| Log open | label "Log 3/5" |
| Day closed | green ring, label "5/5" |

**Three small code changes are needed. Today the Note tile can't show any of this:**
1. **The ring:** `PulseTileView` builds a ring only for tiles with usage, plus Timer and Sound (the condition in its constructor), so `SetUsage` does nothing on the Note tile. Add `PulseTiles.Note` to that condition.
2. **The label:** `PulseTool.Update` resets the label of every tile that isn't Claude, Codex, System, Timer or Sound on each refresh, so "Start" or "2/5" would be overwritten. Add `PulseTiles.Note` to that list.
3. **The amber dot:** `SetStatus` is made for Claude's states (an amber "!" badge, a green tick). Add a small `SetDot(Color?)` for the plain amber dot drawn in the design. `PulseTileView.Amber` and `Green` already exist.

---

## 9. Windows notifications (the toast spike comes first)

The app is unpackaged (no MSIX), and today nothing in it shows Windows notifications; the tray balloon is the only system notice. Do a **spike** before building the nudges:

1. **Candidate:** the `Microsoft.Toolkit.Uwp.Notifications` NuGet package (`ToastNotificationManagerCompat` and `ToastContentBuilder`). For apps without package identity it registers an AppUserModelID for the current user (`HKCU\Software\Classes\AppUserModelId\…`). It handles button clicks through `ToastNotificationManagerCompat.OnActivated`, both when the app is running and when the click starts it. Check the package's current version and status when you add it.
2. **The spike proves these, on the owner's Windows 11:**
   - a toast with three buttons shows from the Debug build;
   - each button click reaches the running app (**Open** opens the note);
   - a click works when the app was closed, or is handled safely;
   - `Tag` and `Group` replace the previous toast;
   - `History.Remove` clears it;
   - the name and icon show as "Amir Lap";
   - the package and its dependencies use no networking. Check this by hand: `ArchitectureTests` only looks at Amir Lap's own assemblies.
3. **Uninstall:** `tools/uninstall.ps1` can't call the toolkit's `Uninstall()` directly. Do one of these, with the owner's yes:
   - give `AmirLap.exe` a switch (`--remove-notifications`) that calls it, and run that from the script;
   - or have the script delete the toolkit's registration: the `HKCU\Software\Classes\AppUserModelId\<id>` key and its folder under `%LOCALAPPDATA%\ToastNotificationManagerCompat\Apps\`.
4. **If the spike fails, or the owner says no to the package,** version 1 still works with the tile, the glow and the card (§8.5, §8.6), which are the guaranteed channels anyway. Write down what failed in `docs/LESSONS.md` or the pull request.

**Focus and Do Not Disturb hide toasts.** That is correct: don't fight it, and don't try to detect it. The tile and the glow still show.

---

## 10. Settings

Add a `Notes` object to `PulseSettings`. JSON through the existing settings save; old settings files must still load.

```csharp
public sealed class PulseNotesSettings
{
    public string? VaultFolder { get; set; }                 // null: not set up yet
    public List<NoteTemplate> Templates { get; set; } = NoteTemplate.Defaults();
    public List<string> NormalNotes { get; set; } = ["To research.md"];
    public List<string> RecentTargets { get; set; } = [];    // last 3 Send-to places
    public NudgeRule Nudge { get; set; } = new();            // shared defaults
}

public sealed class NudgeRule
{
    public string DueAfter { get; set; } = "08:00";
    public List<DayOfWeek> WorkDays { get; set; } = [DayOfWeek.Sunday, DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday];
    public string WorkEnds { get; set; } = "17:00";
    public int RepeatMinutes { get; set; } = 60;
    public bool CloseTheDay { get; set; } = true;
    public string? QuietFrom { get; set; }                   // e.g. "22:00"
    public string? QuietTo { get; set; }
}
```

- The **Pulse settings page** (`PulseTool.Settings.cs`) gets a Notes section: the vault folder, each template's file, due time, work days, work end, ask-again interval and Close the day. Build it with the page's existing rows, like the other Pulse settings.
- **The Note tile is in the "study" set by default, but not in "work".** *(Proposed: add it once to the "work" set after Chats, with an `AddNotesTileOnce()` like `AddChatsTileOnce()`. Ask the owner first.)*

---

## 11. Look and motion

- Windows are `GlassWindow`s.
  - Working windows (Today, Log, Notes) use the acrylic backdrop and `FollowsGlassSetting = true`.
  - Cards and the glow card are `NoActivate` and never take focus.
  - Place them near the dock with `PlaceNear`.
- **Keep Amir Lap's look exactly as it is today:** the same glass frame, card (`Brush.Card`) and text brushes as the other windows. Don't make anything more see-through; the owner decided to keep the current glass level.
- **The motion table is at the end of the design file:** durations, easing and WPF hints. Use `Motion.To` / `Motion.FromTo`, which already respect the app's reduced-motion switch (`Motion.IsReduced`). The design's numbers are a guide, not a contract.
- Keyboard:
  - every control is reachable with Tab;
  - Enter adds a task;
  - Esc closes the time panel or the window;
  - a nudge never moves focus.
- Arabic: mirror the layout with `Lang.Flow`. Times and dates stay in Western digits, laid out left to right inside the right-to-left text.

---

## 12. Tests and "done means"

**Core tests** (`tests/Toolbox.Core.Tests/PulseNotesTests.cs` and neighbours):
- round trip on every fixture (§3.6);
- reading every date and stamp variant;
- canonical writing under an `ar-SA` culture;
- carry-over: brought, dropped and untouched over 7 days; nothing pre-ticked; one write;
- carry-over: the folded list is untouched when it was never opened; nothing older than 7 days; the window is skipped when nothing is open; one missing target → nothing written;
- strict stamps: `Compare A | B 2` and `Meeting at 3:00 PM about X` are not stamps; unticking keeps a no-pipe time;
- identity: two identical task lines in one entry; two entries with the same date;
- the day changes while a window is open → no write into yesterday;
- tick, untick and edit a stamp; add a task; no second entry for today;
- a new log entry with every key in order; patching one field keeps the key's spelling; sleep totals across midnight with two sleeps; food formatting;
- `TimeText.Parse` cases (§5.4);
- `NudgePlanner` rules R1–R14 with a fake clock and fake signals;
- a concurrent edit: the file changes between read and write → the edit is re-applied by identity, or aborted and the view reloaded, and never written blindly.

**Windows tests** (`HomeWindowTests` style):
- each new window builds off-screen in light and dark, English and Arabic;
- it survives a theme and a language switch while open;
- snapshots can be saved with `AMIRLAP_SNAPSHOT_DIR`.

**By hand, with Obsidian open on the same file**:
- tick in Pulse → Obsidian shows it;
- tick in Obsidian → Pulse shows it on focus;
- type in Obsidian while ticking in Pulse → nothing lost;
- tick in Pulse while Obsidian has unsaved typing in the same file → either the tick survives, or Pulse says "Obsidian saved over this change";
- Arabic UI → Gregorian dates in the file;
- lock and unlock → a nudge about 3 minutes later;
- present full screen → it holds.

**A checkpoint is done when:**
- its tests pass (all three test projects);
- its windows work in the four looks;
- the pull request says what was tested by hand;
- the owner has tried it.

---

## 13. Working agreement for pull requests

**The loop, every time:**
1. Update `main`: `git switch main`, then `git pull`.
2. Make a branch for one phase: `git switch -c pulse-notes/1.2-times`.
3. Work, run the tests, then commit in small steps: `git add …`, then `git commit -m "Read note dates in every hand-written form"`.
4. Push the branch: `git push -u origin pulse-notes/1.2-times`.
5. On GitHub, open a pull request from your branch into `main`. Fill in the description (below).
6. The owner reviews it, with Claude's help. Answer the comments with new commits **on the same branch**; the pull request updates by itself.
7. **The owner merges.** Then you delete the branch, go back to step 1, and start the next phase from the fresh `main`.

**The rules:**
- **One branch and one pull request per phase**, named like `pulse-notes/1.2-times`. Small pull requests are reviewed faster.
- **Never push to `main` directly.** All work arrives through pull requests.
- **The pull request description says:**
  - what changed;
  - how you tested it (commands and the manual checks above);
  - screenshots of new windows, light and dark, English and Arabic;
  - anything you changed from this file, and why.
- **Don't commit:**
  - real personal notes;
  - files under `bin/` and `obj/`;
  - anything from `%LOCALAPPDATA%`.
- When a bug comes back, or a fix teaches a rule, add an entry to `docs/LESSONS.md`: where, cause, fix, rule, and the test that guards it.
- **Ask before:**
  - adding a NuGet package;
  - changing the installer or uninstaller;
  - changing settings that existing users already have.

---

## 14. Open questions for the owner

These are marked *(proposed)* above. The builder may start with the proposal; the owner confirms or changes it.

1. **Carry-over window:** is "earlier this week" the last 7 days, or since the start of the work week (Sunday)?
2. **The Note tile in the "work" set:** add it once automatically?
3. **The toast package:** may we add `Microsoft.Toolkit.Uwp.Notifications`, if the spike works?
4. **Close the day:** how long should it keep asking? Until the work end, as drawn, or a bit after?
5. **Later, not now:** should a day start at 4:00 AM instead of midnight, so a task ticked at 1 AM belongs to the evening before? Should typed times accept Arabic-Indic digits?
