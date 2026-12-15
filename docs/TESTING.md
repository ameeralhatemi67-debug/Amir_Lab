# Testing

## Automated

```bash
dotnet test FileToolbox.sln
```

Unit and integration tests cover the Core rules (probing, naming, collisions, outputs, jobs) and the Processing engines against generated fixtures.

Amir Lap's shell is covered by these tests:

- `KeyChordTests`, `ToolSettingsTests` and `LegacyDataMigrationTests` (Core): parsing shortcuts, per-tool settings, and the one-time copy of File Toolbox data.
- `ToolRegistryTests` (Windows): tools start and stop with their switch, shortcuts are released while a tool is off, clashes are reported, and changes, switch-offs and resets work. They register throwaway Ctrl+Alt+Shift+F22/F23 shortcuts for a moment.
- `ScrollStitcherTests` (Processing): Longshot's stitching on generated pages. The results are pixel-identical with sticky bars, hand scrolling, noise, soft footer edges and Undo, and blank stretches and look-alike rows are handled safely.
- `ScrollPartTests` (Processing): screens where only part scrolls (a panel beside a fixed sidebar, a scroll box in a still page, content beside its scrollbar thumb, a small list, dark mode). The exact part must be found and the result must be pixel-identical to its content. A caret, an animation in place and a video inside the content must not be taken for a part.
- `CaptureSessionTests` (Windows) runs Longshot's whole capture loop (Extend, Auto, Follow, Undo, end detection, the smaller-step retry) against a simulated page and scroller. Its second half uses a simulated window whose page stays put and whose box scrolls only when the wheel turns over it: the capture narrows to the box, other spots are tried when nothing moves, and the scroll point can be moved. The real mouse and screen are never touched. It shares a test collection with `HomeWindowTests`, which switches the app to Arabic for its snapshots, because the session's messages follow the app language.
- `CaptureSessionTests` also runs a section scrolled by itself (as through UI Automation): it must give the exact result without the wheel, keep the page around still (or put it back and stop), Undo and Refresh by percent, and fall back to the wheel when an app only says it scrolled.
- `HomeWindowTests.CheckLongshotNested` is the owner's page simulated. The page scrolls with a section in it that scrolls too, and its wheel behaves like a browser's. Started over the section, just the section is captured and the page never moves. With the marker dropped on the page, the page is captured whole. The wheel must never be used.
- `ScreenCaptureTests` reads a 64×64 corner of the real screen (read-only) and checks where the panel goes.
- `LiveLongshotTests` (Windows, **off unless `AMIRLAP_LIVE_LONGSHOT=1`**) runs Longshot on the real screen with the real wheel. It opens Microsoft Edge in a throwaway profile on test pages: a chat in a page that can't scroll, a docs page beside a fixed sidebar, and a plain long page. Every row carries a barcode of its number, and the result must show each row once, in order. It opens Edge InPrivate: otherwise Edge signs the throwaway profile in with the Windows account and covers the page with a "now syncing" prompt. The window is kept on top while it runs. The cases where the wheel is used move the pointer for a moment at each step, so keep hands off the mouse. The nested-page case (a page that scrolls, with two sections that scroll in it) scrolls each part by itself and must leave the page and the pointer untouched. It stops unless Edge is the window under every point it scrolls. Run it on its own, so the test process can be per-monitor DPI aware as Amir Lap is; set `AMIRLAP_SNAPSHOT_DIR` to keep the captures:

```bash
set AMIRLAP_LIVE_LONGSHOT=1 && dotnet test tests/Toolbox.Windows.Tests --filter LiveLongshotTests
```
- `PulseTests` (Core): reading Codex's logs, Claude's status line and hooks, the most urgent session, the shared state file under concurrent writes, the bridge's output, alerts, connecting and removing Claude Code on temporary settings files, and Pulse's settings (also the Chats tile added once).
- `PulseChatTests` (Core): Pulse chat's room with stand-in agents. It covers:
  - who answers (@ names, the To switch, the lead) and hand-offs (the other agent named with @, not inside code);
  - what each agent is told: its rules and only what is new;
  - the command lines for Claude Code and Codex (resume, continue as a copy, sandbox, allowed and refused rules);
  - both agents' output, read from real lines;
  - earlier sessions found by folder;
  - the hand-off limit and Keep going;
  - Allow once and Always;
  - Stop;
  - pictures made in a turn and their approvals;
  - a missing program.
- `LiveChatTests` (Core, **off unless `AMIRLAP_LIVE_CHAT=1`**) runs a real group chat with the Claude Code and Codex on this PC: Claude answers and hands over with @codex, and Codex replies "pong". It uses a little of the user's own limits:

```bash
set AMIRLAP_LIVE_CHAT=1 && dotnet test tests/Toolbox.Core.Tests --filter LiveChatTests
```
- `PulseDirectorTests` (Core): chats an agent opens and directs from its own session, with stand-in agents. It covers:
  - Codex's models from its cache and its default from `config.toml`;
  - each agent's `--model` / `-c model=`;
  - the chat id every agent carries;
  - what the guest is told (who directs, the shared folder, where outputs go, the owner first);
  - the consent card (nothing runs before it);
  - only the guest running;
  - the director's budget and its card;
  - the owner's words reaching the guest;
  - Don't allow, Close and Take over;
  - Resume director (a copy of its session, replies going back to it);
  - the door (open, wait, say, read, list, close, models, and every refusal);
  - the pipe (round trip, several at once, Arabic text);
  - the copy of the director's conversation from real Claude Code and Codex lines.
- `LiveDirectorTests` (Core, **off unless `AMIRLAP_LIVE_CHAT=1`**, needs `Toolbox.Cli` built in Debug) runs a stand-in Pulse under a test pipe name. The real `ftb.exe chat open/wait/close` and `ftb mcp` are the director's command line and MCP server, and the Codex on this PC is the guest. It must read a file in the director's folder and answer with what's in it. It uses one short Codex turn:

```bash
set AMIRLAP_LIVE_CHAT=1 && dotnet test tests/Toolbox.Core.Tests --filter LiveDirectorTests
```
- `HomeWindowTests` also draws Pulse chat's window, off-screen and without running any agent, in light/dark and English/Arabic. It shows the owner's gallery example: a hand-off, pictures to approve, a card to allow a command and the limit card. It also draws the window while an agent works after Allow once, a one-to-one chat, the empty window and New chat.
- `ColourTests` (Core): the colour picker's codes (all eight, also on an Arabic system), reading HEX, WCAG contrast and grades, OKLCH both ways, the nine steps, the nearest CSS name, the history (newest first, each colour once, 10–30) and the settings it keeps.
- `PdfEditTests` (Processing): the viewer's and editor's PDF engine on generated files, rendered back with PDFium and checked pixel by pixel. It covers the dark copy with photos kept or inverted (also a picture inside a form XObject) and still searchable; the editor's Save (reorder, turn, merge, cover, ink, picture, text, on plain and rotated pages, Arabic kept as text, never overwriting); picture boxes; page maps under rotation; search with and without case; outline; page and web links.
- `SensitiveTextTests` (Processing): finding personal info in recognised lines. It covers e-mails (also with spaces round @), phone numbers in five shapes (Arabic digits included), dates, amounts, order numbers and versions that must not count, Luhn-checked cards, checksum-checked IBANs, keys, tokens, labelled passwords (English and Arabic), IP addresses, one hit per thing, boxes trimmed to the characters, and dotted-out text.
- `BlurToolTests` (Windows): a drag across text snaps to the words, one area per line; a brushed edge is not taken; a drag away from text stays as drawn.
- `StudioTests` also checks that Blur and Pixelate leave no letter shapes (contrast between columns falls below 1/12).
- `HomeWindowTests` also opens the image editor's Blur step on a generated chat screenshot. It finds the five pieces of personal info, hides them in one step and saves snapshots before and after.
- `VideoRecorderTests` (Windows): Longshot video's recorder on made-up frames (no screen). It writes an MP4 that Windows reads back with the right frame count, length, orientation and timing; a trimmed copy and a GIF come out right; names never overwrite; click rings are drawn.
- `HomeWindowTests.CheckVideoFlow` runs a whole video through the real controller, panel, frame, pill and recorder on made-up frames, every window off-screen. It covers choosing the area, the countdown and Discard, pause and resume, Stop, the shortcut alone, Discard deleting the file, and switching between Screenshot and Video on the same area.
- `VideoBlurTests` (Processing): video blur's pieces on made-up frames. It checks boxes moving between keys, followed keys thinned, and the blur leaving no letter shapes. The follower must keep a box on scrolling text, a dragged window, text leaving the top and text sliding under a fixed header, and must keep the box in place when the content changes.
- `VideoBlurPipelineTests` (Windows) runs on real MP4s made by the recorder. The frame reader must read frames upright, cropped and in order, and seek. A box must follow text through the compressed frames. The blurred copy must hide the box only while it is on, and a cancelled save must leave no file.
- `HomeWindowTests.CheckVideoBlur` opens the video blur editor far off-screen on a real recording. It draws a box and follows it, moves it, finds an e-mail with stand-in text recognition, and saves, with snapshots in light and dark.
- `ColourPlacementTests` (Windows): where the Pro colour window and the magnifier go for picks in the middle, near each edge and in the corners (never covering the picked point).
- `HomeWindowTests` also opens the Preview window far off-screen on a generated PDF. It renders, searches ("1 / 3"), turns dark, becomes the editor (additions drawn, undo and redo, the pages panel) and saves the plan. It also checks the wheel's Preview hub (no drops until armed) and the PDF Tools ring (its own tools, shared seats).
- `HomeWindowTests` builds every page of the Amir Lap window (Pulse's included, and its dock on all four edges with its cards; it also shows the real dock window far off-screen and checks that it keeps its size, lets clicks through its empty side, and answers clicks and its menu). It creates the app only for its styles (`AMIRLAP_STYLES_ONLY=1`), so start-up never runs in the test and never talks to an installed Amir Lap that is running; plus File Toolbox's wheel and Longshot's panel, frame and result window, off-screen in light and dark (and the window in Arabic), without showing anything or starting a tool. To look at them, set `AMIRLAP_SNAPSHOT_DIR` to a folder; each one is saved there as a PNG:

```bash
set AMIRLAP_SNAPSHOT_DIR=%TEMP%\amirlap-pages
dotnet test tests/Toolbox.Windows.Tests --filter HomeWindowTests
```

- **Imp Lab 0.10.0 tests** (3 Dec 2026). None of them uses the real screen except where said.
  - `HolderStoreTests` (Core): sets and items survive a save and load; a damaged `holder.json` is kept aside and the Holder starts empty; the same file added twice stays one reference; Take out leaves the file; renaming and deleting sets; a file saved through a temporary file is still found by its path; deleted means Missing and rewritten means Changed; a file is followed by its identity when the path is gone; **Find it** matches name and size in the old folder tree.
  - `HolderExtrasTests` (Core): Keep with or without a set name (current set, case-insensitive, new sets); reordering (before another, to the end, Alt+arrows stop at the edge); note, colours and expiry round trip; a colour toggles on for all unless all have it; reminders (files due within 30 days, once per day, soonest first); Copy to folder never overwrites and numbers clashes; folders are copied with their contents and never into themselves.
  - `HolderIdentityTests` (Windows, real files and folders on disk): a file's identity leads back to it; a renamed and moved file, and a moved folder, are followed; a save through a temporary file keeps the reference; a deleted file stays missing; a changed file says so; a drag carries only files that exist.
  - `HolderServiceTests` (Windows): the `--hold` command line and its round trip; the Explorer verb is one flat entry for files and folders and comes off cleanly, and File Toolbox's own entry is left alone (a throwaway registry branch); the Send to shortcut in a folder given by the test; search inside PDFs (a word with its page number and the words around it, one report per page, a broken file skipped, cancelling between pages, one-line snippets); Keep (adds, dedupes, targets named sets, says what it did, in Arabic too); reminder sentences and the summary after three; the Explorer selection with no window is empty.
  - `HomeWindowTests.Holder` (Windows, off-screen): `CheckHolderFlow` (the panel with a real store: picking, search, take out, sets, drag data, drops, Find it) and `CheckHolderExtras` (right-click menu, colours, note, date picker and chips, order, footer actions, Copy to folder, Print asking, search inside PDFs), with snapshots in light, dark, English and Arabic.
  - `HomeWindowTests.QuickResize` and `FileSizeCopyTests` (Windows): the Resize window off-screen in all four looks; then the copies it makes: text and unrecognised files, pictures that get smaller and say what was done, a failure that becomes a reason, and a WAV that becomes a smaller M4A or MP3 when Windows can encode it.
  - `OfficeReducerTests` (Processing): a DOCX with two photos shrinks and keeps every name; a PNG with transparency stays a PNG; PPTX pictures under `ppt/media`; ODT keeps `mimetype` first and stored; EPUB images shrink; an easy target stops at the lossless repack; a middle target is met with less damage than the smallest possible; a hopeless target returns the smallest and caps the edge; a zip without pictures is only repacked and a damaged file gets a reason.
  - `PdfReducerTests` (Processing): RGB and grey JPEGs and Flate pictures shrink and the pages stay; 1-bit, indexed, CMYK, masks and Decode arrays are left untouched; a soft-mask picture is not converted but its owner is; a signed PDF is refused with a reason; a garbage file gets a reason, not an exception; easy targets keep the pictures and hard ones go down the ladder; a large photo is downsampled on the last steps; PNG predictor reversal round-trips every filter type.
  - `ImageReducerTests` (Processing): JPEG by quality; PNG photos still decode; PNG transparency kept; BMP becomes PNG and says so; an animated GIF keeps every frame; TIFF gets smaller; HEIC is refused with a reason when it cannot be read, and saved as JPG when it can; a corrupt picture gives a reason.
  - `LongshotQualityTests` (Windows): full-size resize and the JPEG quality asked for; keep proportions; the square-root width for **Shrink height more**; no stretching above 100%; a width limit only scales down; video sizes are even and inside limits; huge outputs are clamped to what the encoders take; the size estimate stays within a sane band of the real file; Lanczos gives the exact size and keeps colours; the read-outs use plain units. `HomeWindowTests.LongshotResolution` draws the flyout for pictures and videos in light, dark, English and Arabic.
  - `SettingsTransferTests` (Core): settings, recipes and brand styles round-trip; history, chats, logs and the window's place are never exported; a newer file is refused; the preview counts what changes by area; importing the same file changes nothing; applying backs up first; only the last few backups are kept; file names that could escape the folder are ignored; a readable file is written.
  - `HomeWindowTests.QualityOfLife` (Windows, off-screen): the shortcut sheet, the settings import, the tray's Recent menu and the window's remembered place, in every look.

  - Also from the follow-up pass: `ReductionNotesTests` (resizer notes and reasons in Arabic) and `PdfJoinTests` (One PDF).
  - `CAPABILITIES.md` ends with a hand-written resize table. `ftb caps --markdown` would drop it, so regenerate with care and keep that section.

- **Pulse Notes tests** (0.11.0, 15 Dec 2026). None uses the real screen or the owner's notes.
  - `PulseNotesTests` (Core, made-up notes in `Fixtures/PulseNotes`): byte-exact round trip of every fixture as LF, CRLF, with a BOM and without the final line break; one edit changes only its line; dates in every hand-written form and under the `ar-SA` culture; finish stamps; tick, untick and changing a time; typed times; carry-over (plan, confirm, the unopened fold); an edit re-applied by identity after Obsidian changed the file; identical lines and two entries on one date; refusing to write yesterday's entry after midnight; a missing file made with its header; log fields in order and with the key's own spelling; field values; Add to top and dated notes; free notes (naming, Send to, the old Quick note moved once, the last three places); new templates guessed from a file. An opt-in read-only test (`AMIRLAP_NOTES_LIVE`) reads a real vault.
  - `NudgePlannerTests` (Core, fake clock and signals): rules R1–R14 and a restart that must not nudge again at once.
  - `HomeWindowTests.Notes` (Windows, off-screen): Before today, Today, the Daily log, Notes, the setup, a template from a file and the glow card, in light, dark, English and Arabic, each rebuilt twice in place; plus a real carry-over write checked line by line.

- **Imp Majlis Checkpoint 1.7 tests** (15 Dec 2026, stand-in agents only). `MajlisRecordTests` (Core): two chats in one folder while another program saves files, as an image job and as a code job (each reply lists only its own files, the rest apart with the other chat); "saved over" only of the agent's own files, and a `Saved:` line that didn't happen; the paths a reply names (not its inputs, not web addresses); work files moved out of the outputs, and the work folder going with a deleted chat; times and a request waiting in line; what a running turn is doing and a long silence; the streams' activity and token events; Codex's session log read only as it grows; a cancelled wait that loses nothing; a rule changed mid-chat; the folder looked at off the owner's thread. `PulseChatTests` and `PulseDirectorTests` now name the files their stand-ins save.

### Known flaky tests

Both are known to fail now and then. Run the failing one again by itself before looking for a cause.

- `CaptureSessionTests.Virtual_screen_covers_the_primary_monitor` depends on the screen the PC has at that moment (monitors, scaling, a remote session). It can fail in another environment without any code change.
- `Records_upright_in_time_then_trims_and_makes_a_gif` (in `VideoRecorderTests`) is timing-based. A busy machine, for example while other tests run, can push it over its limit.
- `Quality_scales_actual_recorded_pixels` (in `VideoRecorderTests`) records the real screen. On 15 Dec 2026 Windows refused to start the capture (a `COMException` in `ScreenRecorder.StartAsync`), alone and in the full run, while Imp Lab was running; Longshot's video code was not changed that day.

### Real-drag harness

The harness moves the **real mouse and keyboard** for a few seconds per scenario, so keep hands off while it runs.

```bash
dotnet build FileToolbox.sln
```

```bash
tools/DragHarness/bin/Debug/net9.0-windows/DragHarness.exe --expect-outputs
```

Options:

- `--only a,b` runs the named scenarios.
- `--desktop` adds the Desktop-source scenario, which shows the desktop with Win+D and uses a temporary file that it deletes afterwards.
- `--expect-outputs` also requires real output files (from M3 on).

It starts the app with an isolated data folder (`FILETOOLBOX_DATA`) and diagnostics on. It creates fixtures with Arabic and English names, opens a real File Explorer window, performs the drags with `SendInput`, and checks:

- the payload the app received equals the dragged files;
- the drop was answered with **Copy**;
- every source still exists with the same SHA-256, and no unexpected files appeared.

Results and screenshots go to `%TEMP%\ftb-harness\<timestamp>\`.

Scenarios: `pdf-to-jpg`, `image-tools-ring`, `image-to-webp-arabic-name`, `two-images-to-pdf`, `multipage-pdf-asks-for-pages`, `heic-to-jpg-via-windows-codec` (when the HEIF/HEVC extensions are installed), `studio-crop-background-save`, `palette-from-second-launch`, `recipe-ring-website-images`, `ocr-scan-to-text`, `escape-cancels`, `leave-wheel-closes`, `no-wheel-without-file-drag`, plus `desktop-source` (`--desktop`) and `qa-windows` (`--qa`, screenshots only).

### OCR evaluation

```bash
dotnet run --project tools/OcrEval -- --out artifacts/ocr-eval
```

It renders the generated Arabic/English/mixed corpus, runs the app's OCR pipeline with several strategies and writes `results.md`. Add `--samples <folder>` to include real scans; each image needs a same-named `.txt` holding its exact text. See [OCR_EVALUATION.md](OCR_EVALUATION.md).

### Packaging

```bash
powershell -ExecutionPolicy Bypass -File tools/publish.ps1
```

This builds the self-contained folder and zip in `artifacts/publish`. It checks the result by running `ftb features`, then starting the published `FileToolbox.exe` and quitting it.

```bash
powershell -ExecutionPolicy Bypass -File tools/test-install.ps1
```

This runs install, update, uninstall and uninstall with `-RemoveUserData` against a sandbox: a temp folder and a throwaway `HKCU\Software\FileToolboxTests` branch. It checks:

- the Start Menu shortcut and the Installed apps entry;
- that Explorer menu, Send to and startup entries left by another copy are re-pointed;
- that unrelated entries are left alone;
- that the installed app starts and quits;
- what is removed and what is kept on uninstall.

The real Start Menu and registry are not touched.

### Measurements

```bash
tools/Bench/bin/Release/net9.0-windows10.0.19041.0/Bench.exe --out artifacts/bench
```

This generates large fixtures and runs each heavy operation in its own process (time and peak memory). It also measures the idle desktop app, so quit File Toolbox first. Results go to `artifacts/bench/results.md`; see [PERFORMANCE.md](PERFORMANCE.md).

## Manual checklist (owner)

Install by right-clicking `artifacts/publish/install.ps1` > Run with PowerShell (as people do from the zip): a window shows four steps, Imp Lab opens its welcome, and the window closes after a countdown. Scripts use `install.ps1 -Quiet -Launch`. Or run the Debug build. The app sits in the notification area. Then:

0. **Installing from the zip:** extract the release zip, right-click install.ps1 > Run with PowerShell. You should see the steps with "done", then the welcome (installed or updated, where it lives, what to try). Run it with a file in use to see an error stay on screen.
1. Drag a PDF from File Explorer, tap **Shift** mid-drag → the wheel appears at the pointer. Drop on **JPG**.
2. Same from the **Desktop**.
3. Drag an image, tap Shift twice → the **Tools** ring.
4. Drag several files → the centre shows the count and total size.
5. Press **Esc** during a drag with the wheel open → the wheel closes and nothing changes.
6. Open the wheel, then move away from it and drop somewhere else → normal Explorer behaviour resumes.
7. Hold Shift for a whole Explorer drag *without* the wheel → Explorer's usual "Move" behaviour, which is not ours.
8. Try at another display scaling and on a second monitor if you have one, and note any misplacement.
9. Drag a scan or a photo of an Arabic letter, tap Shift twice, drop on **Text (OCR)** → a `.txt` beside it; open it and check names and numbers.
10. Drag a scanned PDF onto **Searchable** (Tools ring) → `… Searchable.pdf`; open it, search for an Arabic word and an English word, and copy a line.
11. **Pulse:** the dock appears on the right edge. Hover each tile (cards), drag its dots along the edge and onto the top edge, drag its inner edge to resize it (it snaps to Small/Medium/Large), right-click it to switch sets, and set Show to Slide away. Start a full-screen video: the dock hides.
12. **Pulse and Codex:** use Codex once, then hover Codex's tile: the 5-hour and weekly numbers match Codex's own.
13. **Pulse and Claude Code:** on the Pulse page press **See what changes**, then **Connect**. In Claude Code, send a prompt (the ring's light circles), make it ask for permission (amber, "!"), click Claude's tile (its terminal comes forward), and let it finish a task that takes over a minute (a note at the top). Press **Remove**: `~/.claude/settings.json` is back as before.
14. **Longshot video:** point at a window and press **Alt+Shift+V**: the frame and the Video panel appear. Try **Region** and **Screen**, then **Record**. After 3, 2, 1, click around and type in the window: the pill and the red frame must not be in the video, and the pointer and click rings must be. Pause, resume, then **Stop**. In the result window, drag the trim handles, **Save trimmed copy** and **Save as GIF**, and paste the copied file into a chat. Try once at 60 fps on a large area and say if it stutters.
15. **Longshot on a page with sections that scroll:** open a page like the Salla order editor. Point at the product list and press Alt+Shift+S: the frame fits the list, and Auto captures the whole list while the page stays still. Drag the marker onto the page (not on a list): the page lights up as "Page", and dropping it captures the whole page. Click around on the panel while Auto runs: no text on the page gets highlighted. Drag and resize the frame: it follows smoothly.
16. **Video blur:** record a video that scrolls past an e-mail address (a mail or chat page). In the result window press **Hide personal info**: the address gets a box from the frame it appears, and the box follows it. Then pause elsewhere, drag a box over something, press **Follow it**, play it through, and **Save blurred copy**. Open the copy and check nothing private shows.
17. **Pulse chat:**
    1. Click the **Chats** tile, then **New chat**, and choose Claude and Codex, Builder + Artist, and a test folder.
    2. Write "@claude make a one-page gallery for 3 garments and ask Codex for a front picture of each".
    3. Check that Claude answers and hands over (the "to Codex" chip), and that Codex works next.
    4. Check that the pictures show with Approve and Redo.
    5. Allow a command Claude asks for.
    6. After 4 hand-offs, press **Keep going**.
    7. Press **Stop** while one of them works.
    8. On the board, press the terminal button: the same session opens in Claude Code.
18. Uninstall from Settings > Apps > Installed apps → the shortcut, the folder and any Explorer entries are gone; your results are still where they were saved.
19. **Imp Lab name and install (0.10.0):** extract the zip and double-click **Install Imp Lab**. The window, the welcome, the tray and the Start Menu shortcut say Imp Lab (and إمب لاب in Arabic), Installed apps shows Imp Lab, and the old "Amir Lap" shortcut is gone. Your settings and history are still there.
20. **Resize:** from File Toolbox, resize a real Word or PowerPoint file with pictures, a scanned PDF and a photo PDF, a PNG screenshot, a few MP3 or M4A files, and a HEIC photo, each to 1 MB or less. Check each line ("Target met · 4.8 MB → 1.9 MB" or the reason), open every result and look for damage, and check the original is unchanged. Try Cancel on a big file.
21. **Longshot resolution:** take a long screenshot, press **Quality** and try the Resolution flyout at 50%, with **Shrink height more**, above 100% and with **Limit width**. Check the read-out against the saved file. Do the same for a video (720p, 480p).
22. **File Holder:** make a set, add files by dropping on the tile, from Explorer's right-click **Add to Holder** and from Send to. Drag two files out into an email or a chat. Rename a file and move another to a different folder on the same drive: both should still be found. Delete one: it says Missing, and **Find it** looks for it. Try search (also **Inside PDFs**), a note, a colour tag, an expiry date a few days away (a reminder should appear the next day), Open all, Copy to folder, Send or share, Fit a size and Print. Say what feels wrong. **One PDF** does not join PDFs yet.
23. **Shortcuts sheet:** tray **Shortcuts…** and the keyboard button in the title bar. A tool that is switched off should be grey, and a click should go to its page.
24. **Back up and move:** in General, export your settings, change one, import the file back (read the preview first), and look for the `settings.backup-…` file.
25. **Tray:** point at the icon (the tooltip names the tools that are on); make a file with File Toolbox and look in **Recent**; click it, then Shift-click another. Close and open the window: it should come back where it was, on the same page.
