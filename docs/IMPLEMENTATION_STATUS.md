# Implementation status

States: **Working** (implemented and verified, with the evidence named), **Partial** (some of it works; the gaps are listed), **Blocked** (cannot proceed without something), **Future** (not started).
A capability listed in the seed or the capability map is not working until this table says so.

_Last updated: 16 Dec 2026 — Imp Lab 0.14.0: Pulse Notes' Send to Second Me (see "Pulse Notes" below). 0.13.0 (16 Dec) added the PC tools. 0.12.0 (15 Dec) added Imp Majlis Checkpoint 1.7. 0.11.0 (15 Dec) added Pulse Notes; 0.10.0 (3 Dec) the visible rename to Imp Lab, File Holder, Resize v2 and Longshot resolution. Earlier sections keep their original dates and the name Amir Lap they were written under. M8 measurements: [PERFORMANCE.md](PERFORMANCE.md) (not yet re-measured for the shell)._

This is the **status** file of the three that track Imp Lab: [ROADMAP.md](ROADMAP.md) is the plan, this file is the present, and [PROGRESS.md](PROGRESS.md) is the history, release by release. Imp Majlis, Imp Studio, Pulse Notes and the PC tools each have their own three under `docs/<tool>/`, linked from the roadmap._

## Amir Lap shell (phase 1)

| Capability | State | Evidence / notes |
|---|---|---|
| Tool switch: off stops the tool (keyboard hook, wheel window, shortcut released) | **Working** | `ToolRegistryTests`; the published app starts and quits with File Toolbox on (`publish.ps1`, `test-install.ps1`). Not yet clicked through by the owner. |
| Configurable global shortcuts, conflict checks, pause while recording | **Working** | `KeyChordTests`, `ToolRegistryTests`, `VirtualKeyTests` (every allowed key). The recorder control itself has not been driven by a real key press yet. |
| Amir Lap window: Dashboard, File Toolbox page, General | **Working** | `HomeWindowTests` builds every page in light and dark off-screen; snapshots reviewed. Not yet used live by the owner. |
| Glass redesign: light/dark, accent, glass, English/Arabic, motion, About page, new logo | **Working** | `HomeWindowTests` renders all five pages in light and dark, English and Arabic, and rebuilds in place; snapshots reviewed. Settings round-trip in `AmirLapSettingsTests`. Not yet used live by the owner. |
| Window frame: minimize, maximize, resize from every edge, snap layouts | **Partial** | `HomeWindowTests` shows the real window off-screen and checks Windows' hit-test answers (maximize button, drag area, resize edges, no system buttons). Maximizing and the snap flyout are not exercised automatically (that would put a window on the screen); needs a live try. |
| File Toolbox wheel in glass (frosted backdrop, texture, edge light, blue backlight, motion) | **Working** | `HomeWindowTests` renders it idle, with a lit tile, on the tools ring and with Share lit, in light and dark over a busy background, and checks hit testing of tiles, hub and Share bubble. The real screen capture behind it and the motion are not exercised automatically; needs a live try. |
| Share from the wheel (Quick Share, else Windows' share sheet) | **Partial** | Built; the bubble's hit testing is tested. Starting Quick Share and the share sheet have not been tried live (they open other apps' windows). |
| File Toolbox without a keyboard shortcut | **Working** | The Dashboard and tray show "Shift · tap" instead; `HomeWindowTests` builds the pages. |
| Free-shortcut offer when another program holds one | **Working** | `ToolRegistryTests`: a second registry holds the chord; the alternative is offered and works. |
| Tray menu with a sub-menu per tool | **Partial** | Built and compiled; not yet exercised by a real click. |
| First-start copy of File Toolbox data | **Working** | `LegacyDataMigrationTests` (copy once, never overwrite, old folder untouched, logs not carried over). |
| Installer replaces File Toolbox; integrations carried over | **Working** | `test-install.ps1`: 26 checks, including old folder, shortcut and uninstall entry removed and the startup entry moved to `AmirLap`. |

## Longshot (phase 2)

| Capability | State | Evidence / notes |
|---|---|---|
| Stitching engine (shift finding, sticky bars, soft edges, look-alike rows) | **Working** | `ScrollStitcherTests` (16): pixel-identical results with sticky bars, hand scrolling, noise, Undo, soft footer edges, blank stretches, look-alike rows in and out of range. The same algorithm passed live tests in Chrome as the Python prototype. |
| Capture loop: Extend, Auto, Follow, Undo, end detection, smaller-step retry | **Working** | `CaptureSessionTests` (7) on a simulated page and scroller: pixel-identical to the page. |
| Reading the screen (GDI) | **Working** | `ScreenCaptureTests`: reads a real screen rectangle (read-only). |
| Glass panel with live whole-image preview, movable/resizable frame, result window, Longshot page, tray entries | **Working** | `HomeWindowTests` builds every window off-screen in light and dark; snapshots reviewed. `ScrollStitcherTests` checks the growing overview (appends, trims). The panel's frosted backdrop, dragging the frame and staying on top need a live try. |
| Growing the frame's bottom edge keeps the capture; Refresh scrolls back to the start; step size kept across smaller steps and restarts | **Working** | `ScrollStitcherTests` (grow down), `CaptureSessionTests` (Refresh returns to the start and keeps the step size), `HomeWindowTests` (the whole flow, through the real panel and controller, on a simulated page). Needs a live try on real pages. |
| Only part of the window scrolls (a chat beside a sidebar, a scroll box in a still page, content beside its scrollbar thumb): found, narrowed to, captured | **Working** | `ScrollPartTests` (11): the exact part on sidebar, box-in-page, scrollbar, small-list and dark screens, pixel-identical results; a caret, an animation and a video inside are refused. `CaptureSessionTests` (6 more): Auto, Follow, Undo and a moved scroll point on a simulated window whose page stays put. Live in Edge at 125% (`LiveLongshotTests`, opt-in): a chat in a page that can't scroll and a docs page beside a fixed sidebar, every row once, in order. |
| Scroll point (round marker), other spots tried when nothing moves, wheel kept off Amir Lap's own windows | **Working** | `CaptureSessionTests` (spots tried, marker moved, nothing anywhere). Dragging the marker by hand needs a live try. |
| Targets: Window, Scroll area (hover to pick), Region (drag); starting on the scroll area under the pointer | **Working** (picking: **Partial**) | `HomeWindowTests` drives the real controller and panel on a simulated window: it glides onto the scroll area found under the pointer, Auto runs to the end, Window goes back and narrows by itself, the shortcut again saves. UI Automation finds Edge's scrolling `<div>` (live). Hover-picking with the real mouse hooks needs a live try. |
| Dim layer, frame label, breathing glow, wheel ring, rows-just-added glow, Done highlighted at the end | **Working** | Snapshots (`HomeWindowTests`, light and dark, English and Arabic, and a whole scene) reviewed. On a real screen: needs the owner's look. |
| Starting on the window in front (no area-drawing step) | **Working** | Live in Edge: the window's visible frame inside the work area; its scrollbar strip is trimmed and its header kept. |
| Real wheel scrolling of other apps and live use end to end | **Partial** | Live in Edge through the capture session (`LiveLongshotTests`); the whole app (panel, picker, hooks) still needs a live try by the owner. |
| Monitors with different scalings | **Partial** | One window spans the virtual screen; untested on mixed-DPI setups. 125% on one monitor checked live. |

## Installing (14 Nov 2026)

| Capability | State | Evidence / notes |
|---|---|---|
| Installer run from Explorer: steps shown, Amir Lap started with its welcome, countdown, errors kept on screen | **Working** | Run for real from the extracted 0.6.2 zip (files marked as downloaded), as "Run with PowerShell" does; seen on screen. `tools/test-install.ps1` (quiet mode) still passes. |
| Welcome window (installed or updated, where it lives, what to try, start with Windows), light/dark, English/Arabic | **Working** | `HomeWindowTests` builds it off-screen; snapshots reviewed. |

## Longshot: the marker is the scroll cursor (14 Nov 2026)

| Capability | State | Evidence / notes |
|---|---|---|
| A section scrolled by itself (no pointer, no wheel): exact result, end known, page around kept still or put back, Undo and Refresh by percent, wheel fallback when an app only says it scrolled | **Working** | `CaptureSessionTests` (4 more) on a simulated window. |
| The marker as scroll cursor: starts on the section under the pointer; dropped on the page, the page is captured whole and the section left as it was | **Working** | `HomeWindowTests.CheckLongshotNested` through the real controller, panel and frame, on a simulated page whose wheel behaves like a browser's (it must never be used). |
| Live in Edge: a page that scrolls with two sections that scroll inside it; each section and the page captured whole, every row once; the page and pointer untouched while a section is captured | **Working** | `LiveLongshotTests` (opt-in), with the three earlier live cases still passing. |
| Frame and pick highlight without layering: holes where the app should get clicks, the band, pills and marker clickable | **Working** | Checked live on this PC (hit tests at the middle, marker centre, ring, band and pills). The dragging lag needs the owner's live try. |
| Highlight of the section under the marker while dragging | **Partial** | Built; needs a live try. |
| Apps that don't answer UI Automation's scroll pattern | **Partial** | They fall back to the wheel, now guarded (no text selection). Not tried on such an app live. |

## Preview, PDF viewer and PDF editor (13 Nov 2026)

| Capability | State | Evidence / notes |
|---|---|---|
| PDF engine: dark copy (photos kept or inverted, also in form XObjects, still searchable), editor Save (order, turns, merge, cover, ink, pictures, text incl. Arabic as text, rotated pages), picture boxes, page maps, search, outline, links | **Working** | `PdfEditTests` (Processing, 10): generated PDFs, results rendered with PDFium and checked pixel by pixel. |
| Preview window: PDF viewer (render, search, dark theme), editor (additions, undo/redo, pages panel, plan saved), light/dark, English/Arabic | **Working** | `HomeWindowTests` opens the real window off-screen on a generated PDF; snapshots reviewed. |
| Wheel centre = Preview (armed only after leaving the hub or 0.65 s); per-type Tools ring | **Working** (real drag: **Partial**) | `HomeWindowTests` (hub armed or not, PDF ring), `WindowsAdapterTests`. Dropping on the hub in a real Explorer drag needs a live try (the drag harness moves the real mouse). |
| Pictures, text, video/audio and other files in Preview; Edit to the image editor, Word, the text editor | **Partial** | Built; needs a live try with real files (codecs and Office installs vary). |
| Peek at links, split, overview, present, full screen, page colours with "keep photos", remembered place | **Partial** | Built; peek and present need a live try with real PDFs. |

## Blur for photos (13 Nov 2026)

| Capability | State | Evidence / notes |
|---|---|---|
| Stronger blur and pixelate (no letters left) | **Working** | `StudioTests` (contrast below 1/12 of the original on letter-like strokes). |
| Find personal info (e-mail, phone, card, IBAN, IP, keys and passwords; Arabic digits) | **Working** | `SensitiveTextTests` (19). Accuracy on real screenshots depends on Windows OCR reading them; needs the owner's live try. |
| Click a word, Shift for the line, drag snaps to words; the Blur step panel; hide all found in one step | **Working** (real OCR and mouse: **Partial**) | `BlurToolTests`, `HomeWindowTests` (the real editor window off-screen with given words; snapshots reviewed). |
| Long screenshots read in strips | **Partial** | Built (`OcrService.RecognizeTall`); not yet measured on a real long capture. |
| Entry points: wheel Blur tile, Longshot result (Blur…, Hide personal info), image Preview | **Working** | Built; the buttons open the same editor step. Live try pending. |

## Longshot video (13 Nov 2026)

| Capability | State | Evidence / notes |
|---|---|---|
| Recording engine: MP4 (H.264) from raw frames, upright, in time, pause, drops instead of drift, even sizes | **Working** | `VideoRecorderTests`: 1.3 s at 20 fps of made-up frames, read back by Windows (frame count, length, colours top and bottom, the change at 0.6 s). |
| Trimmed copy (MP4) and GIF | **Working** | `VideoRecorderTests`: the trimmed part's length and first frame; the GIF's width and total playing time. |
| Video panel, Screenshot / Video switch, recording pill, result window with trim bar; light/dark, English/Arabic | **Working** | `HomeWindowTests` builds them off-screen; snapshots reviewed. |
| The whole flow: window → region → Window, countdown and Discard back, record, pause, resume, Stop; the shortcut alone; Discard deletes; switching modes keeps the area | **Working** | `HomeWindowTests.CheckVideoFlow` through the real controller, panel, frame, pill and recorder on made-up frames, every window off-screen. |
| Recording the real screen (pointer, click rings, speed at 30/60 fps), Region picking, the dimming, playback in the result window | **Partial** | Built. They need the real screen, mouse and media player: a live try by the owner. |
| Sound | **Not started** | Deferred; the panel says no sound is recorded. |

## Video blur (13 Nov 2026)

| Capability | State | Evidence / notes |
|---|---|---|
| Boxes as keys (straight between keys, held outside them), thinning followed keys, hiding a box in a frame (Blur, Pixelate, Solid; no letter shapes left) | **Working** | `VideoBlurTests` (Processing). |
| Following a box: scrolling text, a dragged window, sliding off the edge, sliding under a fixed header, changed content (box stays), plain boxes | **Working** | `VideoBlurTests` on made-up frames; `VideoBlurPipelineTests` follows text through the decoded frames of a real MP4 (compression noise included). |
| Frame reader: exact frames, upright, decoder padding cropped, frame rate, length, seeking | **Working** | `VideoBlurPipelineTests` on MP4s made by the recorder. |
| Saving the blurred copy (only while a box is on; the rest unchanged; cancelling leaves nothing) | **Working** | `VideoBlurPipelineTests` reads the copy back frame by frame. |
| The editor: draw, follow, move (keys), find personal info over the whole video (forward and back), undo, save; light/dark | **Working** | `HomeWindowTests.CheckVideoBlur` shows the real window off-screen on a real recording, with stand-in text recognition; snapshots reviewed. |
| Real OCR on video frames, real mouse use, long or 4K videos, videos with sound | **Partial** | Built. They need the owner's live try (recognition accuracy and speed vary). |
| Sound in the blurred copy | **Not started** | The editor says when the copy will have no sound. |

## Pulse (tool #3)

| Capability | State | Evidence / notes |
|---|---|---|
| Codex limits from its session logs | **Working** | `PulseTests` on lines in Codex's real format and on a folder of logs; the format was checked against this PC's Codex logs. |
| Claude limits and session states from the status line and hooks; shared state file | **Working** | `PulseTests` (status line, hook sequence, most urgent session, 12 hooks at once). The real `AmirLap.exe --pulse-status / --pulse-event` was run from Git Bash and PowerShell: about 0.2 s, and it finds the session's window. |
| Connecting and removing Claude Code (keeps other settings and an earlier status line, backup, broken file left alone) | **Working** | `PulseTests` on temporary settings files. Not run on the owner's real Claude Code settings: connecting is the owner's choice on the Pulse page. |
| Alerts (limit warnings once per window, used up, long task finished) | **Working** | `PulseTests`. |
| Dock on all four edges with every tile and state, cards, preview, Pulse page and Dashboard card, light/dark, English/Arabic | **Working** | `HomeWindowTests` builds them off-screen; snapshots reviewed. |
| The dock window keeps its size, lets clicks through its empty side, answers tile clicks, opens its menu above everything | **Working** | `HomeWindowTests` shows the real window far off-screen (0.5.0 grew without end; fixed in 0.5.1). |
| Moving (dots) and resizing (inner edge), slide away, fade, full-screen hiding, frosted glass, file drops | **Partial** | Built. They act on the real screen, pointer and other apps, so they need a live try by the owner. |
| Tap (slides away; only a click on the line brings it back; a file held over it opens it) | **Working** (hover and drag: **Partial**) | `HomeWindowTests` on the real dock window off-screen: it slides away, the line and the 12 px beside it take clicks (`WindowFromPoint`), a click brings it back. The peek on hover and opening while dragging a file need a live try. |
| Colour picker: magnifier, Basic / Pro, colour window (codes, steps, contrast, saved, recent), placement beside the pick | **Working** (live picking: **Partial**) | `ColourTests` (maths, history, settings), `ColourPlacementTests` (edges and corners), `HomeWindowTests` (the window and the magnifier off-screen, light/dark, English/Arabic; snapshots reviewed). Picking on the real screen with the real mouse needs a live try. |
| Chats (0.7.0): one-to-one and group chats with Claude Code and Codex; @ names, hand-offs with a limit, cards to allow refused commands, pictures to approve, folder chats that continue earlier sessions as a copy, quick chats | **Working** (in the app: **Partial**) | `PulseChatTests` (rules, digest, command lines, both agents' output on real lines, earlier sessions, the room with stand-in agents), `LiveChatTests` (a real Claude → Codex hand-off on this PC, opt-in), `HomeWindowTests` (the window, its states and New chat off-screen, light/dark, English/Arabic; snapshots reviewed). Not yet used by the owner in the installed app. |
| Chats directed from a session (0.9.0): Claude Code or Codex opens a chat with the other agent from its own session (`ftb chat`, `ftb mcp`, the pulse-group-chat skill), the owner allows it on a card, the guest works in the director's folder with a copy of its conversation, a budget for the director, Resume director / Take over; each agent's model in New chat and on the card | **Working** (in the app: **Partial**) | `PulseDirectorTests` (room, door, pipe, models, conversation copy), `LiveDirectorTests` (the real ftb CLI and MCP against a stand-in Pulse, the real Codex reading the director's folder, opt-in), `HomeWindowTests` (consent card, a directed chat, New chat with models; light/dark, English/Arabic; snapshots reviewed). Not yet run inside the installed Amir Lap; `ftb chat setup` (skill and MCP for both agents) is the owner's step. |

## Imp Majlis 1.7 (0.12.0, 15 Dec 2026)

Built by Claude on branch `majlis/1.7` from [majlis/Roadmap.md](majlis/Roadmap.md) Checkpoint 1.7; its present state is in [majlis/Status.md](majlis/Status.md). Installed and set up on this PC. **Checked with stand-in agents; not yet used in a real job by the owner.**

| Capability | State | Evidence / notes |
|---|---|---|
| A turn record on every agent reply (answered messages, queued/started/finished, how it ended, timed steps, files, tokens) | **Working** | `TurnRecord` on `ChatMessage.Turn`; `MajlisRecordTests` (12). The thinking level is stored as empty until Checkpoint 1.8. |
| Who changed which file, from evidence; files changed around the turn listed apart, with the other chat when known; false "saved" claims flagged | **Working** (real Codex: **Partial**) | `MajlisRecordTests.TwoChatsInOneFolder…` as an image job and a code job. A live run with real Codex is still to come. |
| Times in `wait`, `read`, MCP and the window, English and Arabic; a queued request says so | **Working** | `MajlisRecordTests.EveryTurnSays…`; the chat window drew the new times in all four looks (`HomeWindowTests`). |
| What a running turn is doing; "may be stuck" after 15 minutes of silence | **Partial** | `MajlisRecordTests.ARunningTurnSays…` on recorded lines; Codex's exact live `item.started` lines not yet seen. |
| A cancelled wait loses nothing; every request gets an answer | **Working** | `MajlisRecordTests.ACancelledWaitLosesNothing…`; the built `ftb mcp` answered an unknown tool, a missing chat and a cancel notice. |
| Rules changed mid-chat reach the guest on its next turn | **Working** | `MajlisRecordTests.ARuleChangedMidChat…`. |
| A work folder per chat; hidden work files moved out of the outputs | **Partial** | Built; whether real Codex's sandbox writes there is not yet checked. Emptying it when a chat closes waits on the owner (Task 0.5.2.9). |

## Pulse Notes (0.11.0, 15 Dec 2026)

Built by Claude on branch `pulse-notes/v1` from [docs/pulse-notes](pulse-notes/Roadmap.md). **Not yet used live by the owner.** Windows were checked off-screen through snapshots; the file engine on made-up notes.

| Capability | State | Evidence / notes |
|---|---|---|
| File contract: byte-exact round trip (BOM, line endings, final newline), edits by identity, re-read before writing, temp file + `File.Replace`, backups in app data, locked-file retry | **Working** | `PulseNotesTests` (round trip ×12 variants, concurrent edit, identical lines, new-day refusal, missing file). |
| Today's tasks, Before today (carry-over, nothing pre-ticked), finish stamps and changing them | **Working** (live: **Partial**) | `PulseNotesTests`, `HomeWindowTests.Notes.cs` (four looks, rebuilds). Needs the owner's real morning with Obsidian open. |
| Daily log (yes/no, sleep ranges, steps, screen time, meals with the time wheel) | **Working** (live: **Partial**) | `PulseNotesTests` (field values, spelling kept), `HomeWindowTests.Notes.cs`. |
| Notes window: template notes, normal notes (Add to top), free notes (inbox in app data, Send to a folder or a note, last 3 places), old Quick note moved in once | **Working** (live: **Partial**) | `PulseNotesTests`, `HomeWindowTests.Notes.cs`. |
| New template from a file | **Working** (live: **Partial**) | `TemplateGuess` tests. Templates made this way open from Notes but get no nudges in v1. |
| Nudge planner (R1–R14, saved day state) | **Working** | `NudgePlannerTests`. |
| Signals, dock glow, glow card, Note tile states and card | **Partial** | Built; act on the real screen and input, so they need a live try. |
| Send to Second Me (0.14.0): Add to today, New project, New feature; the sent states from Second Me's pulse.json; Second Me's nudges | **Working** (nudges: **Partial**) | `SecondMeBridgeTests`; tried live on 16 Dec with the installed 0.14.0 (one note of each kind, filed by Second Me within a minute, states shown in the Notes window). See [pulse-notes/progress.md](pulse-notes/progress.md). |
| Windows notifications (Open, Snooze 30 min, Not today; Close the day / In 20 min) | **Partial** | Windows' own toast API, no new package; registers `HKCU\Software\Classes\AppUserModelId\ImpLab.PulseNotes`. A click works while the app runs. Falls back to the glow card. Uninstall does not remove the key yet (needs the owner's yes). |

## Imp Studio (0.8.0)

| Capability | State | Evidence / notes |
|---|---|---|
| Engine: outputs, main output's volume and mute, every app's sessions with level, mute and live meter, kept up to date by Windows' notifications | **Working** | `SoundEngineTests` (reads this PC; changes nothing) and the opt-in live test (`AMIRLAP_LIVE_SOUND=1`): a new sound found through Windows' notification, its level read, set to 50% and confirmed by a second engine, muted, unmuted, put back. `ftb sound` on the owner's PC lists the Realtek speaker and FxSound's output. |
| Who a sound belongs to, grouping, names, steps, remembered levels per app and output | **Working** | `SoundTests` (identifiers from real formats, version folders, Windows' sounds, grouping, steps, memory saved and reloaded, a broken file, the Sound tile added once). |
| Mixer window, Pulse's quick mixer card, level bar, Imp Studio page and Dashboard card, light/dark, English/Arabic | **Working** | `HomeWindowTests` with a stand-in engine (rows in the right groups, a slider and the mute ask the engine, meters only while shown); snapshots reviewed. |
| Hotkeys for the app in front, level bar on screen | **Partial** | Built; the foreground lookup and the bar need a live try (in a game too). |
| The dock card that can be used (stays under the pointer, sliders work), wheel over the Sound tile | **Partial** | Built; needs a live try with the real mouse. |
| Switching the main output | **Partial** | Available on this PC (`ftb sound`); not switched in a test, so the owner's setup stays as it is. |

## PC tools (Imp Lab 0.13.0, 16 Dec 2026)

Planned in [pc/Roadmap.md](pc/Roadmap.md) and designed on the canvas. Who has it?, the PC panel, Earlier and Flagged are released in 0.13.0; the owner tried each.

| Capability | State | Evidence / notes |
|---|---|---|
| Who has it? (an In use bubble on the wheel names the program holding a file; close, show or end it) | **Built, not tried live** | `FileLocksTests` (real Restart Manager: this process found, then free; a reused PID refused), `HolderChoicesTests`, `JobRunnerTests` (a locked input fails as in use), and the window run (the card in four looks, the bubble on every ring). Live checks with Word, Explorer and a service are still open. |
| The PC panel (busiest apps on the PC tile's card; a panel of apps by CPU, memory or disk with End, Pause and Efficiency mode) | **Built, not tried live** | `ProcessSamplerTests` (the reading matches .NET's view of the test process; pause, resume, efficiency mode and end on a child process; critical processes and Imp Lab refused; a reading at most about 6 ms), `PcPanelLogicTests`, `PcViewTests` (filters, search, compact size, history), and the window run (the panel at three sizes and the card in four looks). Frosted glass, search, filters and graphs added after the owner's first try. Live checks with Notepad still open. |
| Earlier: what slowed my PC (the PC panel's Earlier tab; a record every ten seconds, 31 days kept) | **Released (0.13.0), tried by the owner** | `PcHistoryStoreTests` (day files, packing, a month kept, thinned reading for long ranges, a broken line, busy stretches, gaps, about 1 MB a day), and the window run (Earlier over a made-up month in four looks, at three sizes; nothing recorded; recording off; a recorder tick under 20 ms). |
| Flagged: Pulse says when something does too much (tile dot, card, a note for memory, the Flagged tab; kept a year; the graphics card in the record) | **Released (0.13.0), tried by the owner** | `PcFlagsTests` (a calm hour, each rule once, short spikes, repeats within the hour, Imp Lab and chosen apps left alone, a gap starts over, the year-long log, the graphics card in the record), and the window run (the flagger over Earlier's made-up month, the Flagged tab and the card in four looks, See in Earlier, Don't flag, Pause; a tick 9.7 ms with the graphics card). |

## Imp Lab 0.10.0 (3 Dec 2026)

Built on branch `imp-lab/team` by a team of Sonnet agents directed by Claude, with Fable 5.2 advising ([DECISIONS.md](DECISIONS.md#how-imp-lab-0100-was-built-3-dec-2026)). **None of this has been used live by the owner yet.** Windows were checked off-screen through snapshots, and the engines on generated files. Tests are listed in [TESTING.md](TESTING.md).

### The name

| Capability | State | Evidence / notes |
|---|---|---|
| Visible name "Imp Lab" / "إمب لاب": window, tray, welcome, installer window, Start Menu shortcut `Imp Lab.lnk` (the old `Amir Lap.lnk` is removed), Installed apps name and publisher, the agents' prompts in chat rules and the MCP server | **Working** (checked off-screen) | `Brand` constant in Toolbox.Core; `HomeWindowTests` snapshots. Not installed over the owner's real copy yet. |
| Installer launcher renamed `tools/Install Imp Lab.cmd` | **Working** | Renamed in the repo and the zip layout. Run from an extracted zip by the owner: not yet. |
| Program file, data folder, Run value, mutex and pipe, `AMIRLAP_*` variables, registry key names, namespaces | Unchanged on purpose | Renaming them is "Imp Lab, step 2" in the [roadmap](ROADMAP.md). |

### File Toolbox: Resize v2

| Capability | State | Evidence / notes |
|---|---|---|
| Resize split into one reducer per kind of file (Office, PDF, pictures) behind one result type that says what was produced or why not | **Working** | `OfficeReducerTests`, `PdfReducerTests`, `ImageReducerTests`, `FileSizeCopyTests`. |
| Word, PowerPoint, Excel, OpenDocument and EPUB: lossless repack, then pictures re-encoded as JPEG (quality 82 down to 42), then the long edge cut (2400 down to 1000), stopping at the first copy that fits, otherwise the smallest. Names, extensions and order are kept; `mimetype` stays first and stored | **Working** | `OfficeReducerTests` on generated files (docx, pptx, odt, epub, a zip without pictures, a damaged file). Not tried on the owner's real documents. |
| PDF: JPEG (RGB, grey, ICC with 1 or 3 channels) and Flate 8-bit RGB or grey pictures (including PNG predictors) re-encoded as JPEG when they look like photos; the page count is checked | **Working** | `PdfReducerTests` (19 tests across the Office and PDF reducers). Not tried on the owner's real PDFs. |
| PDF pictures left alone: 1-bit, indexed, CMYK, JPX, image masks, colour-key masks, Decode arrays, soft masks | **Working** (by design) | `PdfReducerTests`: they stay as they were. A picture that only has a soft mask is not converted, but the file around it still is. |
| Signed PDFs | Refused, with a reason | `PdfReducerTests`: resizing would break the signature. |
| PNG: better compression, then a palette (dithered, transparency kept), then smaller size. BMP becomes PNG. Animated GIF and WebP keep their frames. TIFF: deflate, then JPEG inside TIFF, then smaller size. HEIC becomes JPG, with a note | **Working** | `ImageReducerTests`. HEIC needs Windows' codecs; without them it is refused with a reason. |
| Audio (mp3, m4a, aac, wav, wma, flac, ogg, oga, opus) becomes M4A or MP3 at a bitrate that fits (32 to 320 kbps) | **Partial** | `FileSizeCopyTests` makes a WAV smaller when Windows can encode it. It uses Windows' own transcoder, so it depends on this PC's codecs. The other formats are not tried in a test. |
| Video | Reasons only | The window says why a video is not resized here. Videos are resized in Longshot's own flyout. |
| Every failure is a plain reason, never an exception on screen | **Working** | `FileSizeCopyTests`, `ImageReducerTests` (corrupt picture, damaged file). The notes and reasons, with their detail text, show in Arabic too (`ReductionNotesTests`). |
| Resize window: presets 500 KB to 25 MB, progress, Cancel, lines like "Target met · 4.8 MB → 1.9 MB" with reasons, Show in folder, Show all | **Working** (checked off-screen) | `HomeWindowTests.QuickResize` renders it in light, dark, English and Arabic; snapshots reviewed. |

### Longshot: resolution

| Capability | State | Evidence / notes |
|---|---|---|
| Quality opens one Resolution flyout (from the capture panel, the video panel and the screenshot result) in place of separate width and height menus | **Working** (checked off-screen) | `HomeWindowTests.LongshotResolution`: snapshots for pictures and videos in light, dark, English and Arabic. |
| Pictures 25 to 200%; Shape: **Keep proportions** (default) or **Shrink height more** (width follows the square root of the height scale; note "Text gets flatter"); above 100% always proportional with the note "Bigger, no extra detail"; **Limit width** | **Working** | `LongshotQualityTests` (the proportional and square-root maths, no stretching above 100%, a width limit never enlarges). |
| Warning above 16 384 px tall; live read-out such as "1 440 × 18 200 px · about 4.2 MB" | **Working** | `LongshotQualityTests` (output clamped to what the encoders take; the estimate stays within a sane band of the real file). |
| Smooth resizing (Lanczos3) | **Working** | `LongshotQualityTests`: exact size, colours kept. |
| Video: Original, 1080p, 720p, 480p and a percent; sizes kept even | **Working** (checked off-screen) | `LongshotQualityTests` (even sizes inside limits), `HomeWindowTests.LongshotResolution`, and the Video resize window's presets. A real recording resized live: not yet. |
| Result window strings in Arabic | **Working** (checked off-screen) | Snapshots in Arabic. |
| **Limit width** is saved for pictures and recordings and travels with settings export and import. Cancelling a video fit-a-size copy stops encoding at once and deletes the partial file | **Working** | Built and merged with tests; not tried live. |
| **Keep in Holder** button on image and video result windows | **Working** (checked off-screen) | Not used live. |
| BMP works in every tool (decoded in the shared image loader), not only the resizer | **Working** | Built and merged with tests. |

### Imp Lab window and tray: quality of life

| Capability | State | Evidence / notes |
|---|---|---|
| Shortcut sheet: tray **Shortcuts…**, a keyboard button in the title bar, an optional shortcut of its own (General) that cannot clash with a tool's shortcut, either way; grouped by tool, tools that are off are greyed, a click goes to that tool's page | **Working** (checked off-screen) | `HomeWindowTests.QualityOfLife` (`Shortcut_sheet_settings_import_and_recent_menu_work_in_every_look`), snapshots in all four looks. Opening it with the real shortcut: not yet. |
| Settings export and import in General, **Back up and move**: settings, recipes and brand styles; not history, chats or the Holder. A preview of what changes, a confirmation, then a backup `settings.backup-<stamp>.json` first (the last 5 are kept); a newer or damaged file is refused | **Working** | `SettingsTransferTests` (round trip, what is never exported, newer file refused, the same import changes nothing, backups kept and pruned, file names that could escape the folder ignored). The file pickers on the real screen: not yet. |
| Tray **Recent** submenu: the last 8 outputs; a click opens, Shift or right-click shows in the folder; **Clear recent** | **Working** (checked off-screen) | `HomeWindowTests.QualityOfLife`. **Clear recent results** asks first, because it also clears History. |
| Tray tooltip names the tools that are on | **Working** | `HomeWindowTests.QualityOfLife`. |
| The window remembers its size, place, maximized state and last page | **Working** | `HomeWindowTests.QualityOfLife` (window place). Not tried across a real restart on a second monitor. |

### File Holder (Pulse tile)

| Capability | State | Evidence / notes |
|---|---|---|
| Named sets of file references in `holder.json` (app data folder): versioned, written atomically; a damaged file is kept as `.bad` and the Holder starts empty. Nothing is copied or moved | **Working** | `HolderStoreTests`. |
| Finding a file again: by path, then by its NTFS file ID on the same volume (moves, renames and folder moves are followed; a save through a temporary file is found by its path) | **Working** | `HolderIdentityTests` on real files and folders; `HolderStoreTests`. Other volumes and network drives are not followed by ID. |
| **Missing** and **Find it** (the old folder tree, Documents, Downloads, Desktop, by name and size, then a picker); a **Changed** note by size and time | **Working** | `HolderStoreTests` (missing, changed, find by name and size), `HolderIdentityTests`. There is no folder watcher: a file is checked when the panel shows it. |
| Panel beside the dock: set tabs (new, rename, delete), search by name and note, **Inside PDFs** with hits such as "p. 4: …" (cancellable, a broken PDF skipped), Ctrl/Shift multi-select, drag out (copy only), Ctrl+C, Delete takes a file out of the set, reorder by drag or Alt+Up/Down | **Working** (checked off-screen) | `HomeWindowTests.Holder` (`CheckHolderFlow`, `CheckHolderExtras`) with a real store, snapshots reviewed; `HolderServiceTests` (PDF search), `HolderExtrasTests` (order). Dragging out into another real app: not yet. |
| Actions: Show in folder, Open all, Take out, Send or share, Copy to folder (never overwrites; clashes are numbered; folders are copied whole, not into themselves), One PDF, Fit a size (opens Resize), Print | **Partial** | Copy to folder and the rest are tested with fake outside actions (`HolderExtrasTests`, `HomeWindowTests.Holder`). **One PDF** joins PDFs and pictures in list order into "<first name> Joined.pdf" beside the first file, and checks it after saving (`PdfJoinTests`); password-protected and signed PDFs are left out with a note. Known limit: the join runs on the UI thread, so a very large join briefly freezes the panel. Clicking an **Inside PDFs** hit opens the viewer at that page. Print, Send or share and Open all were not used on a real printer, share sheet or many windows. |
| Right-click: Note, colour Tags (a colour toggles on for all selected unless all have it), Expiry (the chip is amber within 30 days, red past) and a daily Pulse toast reminder (once per file per day; more than three end in one summary; English and Arabic) | **Working** (toast: **Partial**) | `HolderExtrasTests`, `HolderServiceTests` (reminder wording). The toast on the real screen: not yet. |
| Ways in: drop on the tile or panel; Explorer **Add to Holder** and Send to > **Imp Lab Holder** (one switch in Pulse > File Holder); `--hold <files>` (forwarded to the running app); an optional global shortcut that adds the files selected in Explorer; **Keep in Holder** on File Toolbox's result toast | **Working** (live: **Partial**) | `HolderServiceTests` (the command line, the Explorer entry added and removed cleanly, the File Toolbox entry left alone, the Send to shortcut in a given folder, "keep" naming the set, the empty Explorer selection). The real Explorer menu, Send to and shortcut: not yet. |

## Desktop interaction

| Capability | State | Evidence / notes |
|---|---|---|
| Real Explorer file drag → wheel on Shift tap | **Working** | DragHarness `pdf-to-jpg`, `image-to-webp-arabic-name`: the OLE payload equals the dragged paths. |
| Real Desktop drag → wheel | **Working** | DragHarness `desktop-source` (`--desktop`). |
| Multi-file drag | **Working** | DragHarness `two-images-to-pdf` (2 files). |
| Copy-only drop (source never moved) | **Working** | Every scenario: the effect answered is `Copy`; source SHA-256 is unchanged; no files are moved. |
| Ring switch on second Shift tap | **Working** | DragHarness `image-tools-ring`. |
| Text recognition from the Tools ring (8th segment) | **Working** | DragHarness `ocr-scan-to-text`: a real drag of an Arabic-named scan onto Text (OCR); the `.txt` holds both lines in reading order. |
| Escape cancels | **Working** | DragHarness `escape-cancels`. |
| Leaving the wheel closes it, so the drag continues elsewhere | **Working** | DragHarness `leave-wheel-closes`. |
| No wheel without a file drag | **Working** | DragHarness `no-wheel-without-file-drag` (rubber-band selection + Shift). |
| Wheel stays inside the monitor's work area | Partial | The clamping code is in place; the screen-edge case is not exercised by the harness yet. |
| Display scaling | Partial | Tested at 125% (the dev machine). Other scales are untested. |
| Multiple monitors | Partial | Placement maths tested on simulated layouts: negative coordinates, mixed scaling, offset monitors, side taskbars, gaps (`MultiMonitorTests`). **Real multi-monitor use is untested** (only one display is available). |
| Reveal latency ≤ 200 ms | **Working** | Measured 27–129 ms (see DECISIONS.md). |
| Drop on a segment runs the real conversion | **Working** | DragHarness `--expect-outputs`: `Report 001.jpg`, an Arabic-named `.webp` and a 2-page PDF were produced from real Explorer drags and verified. |
| Multi-page PDF asks which pages (never silently page 1) | **Working** | DragHarness `multipage-pdf-asks-for-pages`: the picker appears with PDFium thumbnails; confirming exported all 3 pages. |
| Progress toast with cancel, then Open / Show (multi-select) / Remove (Recycle Bin, only if unchanged) / Details | **Working** | Screenshots in harness runs; Remove compares size and timestamp before recycling. |
| Drag a finished output onward from the toast | **Working** (manual) | The toast's file chip starts a real file drag (Copy). Tapping Shift during it opens the wheel again, so you can chain the next step. |
| Job details window (per-file state, outputs, notes, retry failed) | **Working** (manual) | `JobDetailsWindow`. |
| HEIC input | **Working** on computers with Microsoft's HEIF + HEVC extensions | DragHarness `heic-to-jpg-via-windows-codec`, using a real HEIC encoded by Windows. Elsewhere the input is disabled with an explanation. |
| Studio: Crop / Adjust / Background / Annotate / Redact / Export in one non-destructive session | **Working** | DragHarness `studio-crop-background-save`: a real drag onto Crop, 1:1, background and a real-mouse arrow saved `… Cropped Annotated With Background.png` at the exact expected 1040×1040. `StudioTests` (16) cover geometry, framing, the preview matching the export, redaction, annotations and naming. |
| Crop editor (8 handles, shaded outside, Free/Original/1:1/16:9/9:16/4:3/3:4, W/H px fields, rotate/flip, arrow-key nudge) | **Working** | Screenshot QA plus the harness. |
| Background (10 original gradients, 10 solids + custom colour, picture background with blur, padding/corners/shadow, Auto/1:1/16:9/4:5/9:16) | **Working** | `Background_*` tests and screenshot QA. |
| Compress (format, quality, max edge, target size with met/not-met report) | **Working** | `Compress_with_target_reports_the_outcome`, `Target_size_*`. Opened from the Tools ring as a compact Export-only editor. |
| Annotate (arrow, box, ellipse, line, pen, highlight, text with Arabic shaping, numbered steps) | **Working** | `Annotations_draw_into_the_pixels` (includes Arabic text). Marks can be removed (last or all) but not moved after placing. |
| Redact (image) — solid boxes flattened into the pixels; pixelate/blur labelled "obscure, not secure" | **Working** | `Solid_redaction_replaces_the_pixels`. PDF redaction remains out of scope; a PDF page is redacted as an image. |
| Undo/redo, hold-to-compare, unsaved-changes guard, PDF page switcher | **Working** (manual) | |
| Edit a PDF page (render → crop → background) without intermediate files | **Working** | `Pdf_page_can_be_edited_and_saved_as_an_image`. |
| Tray presence (open, repeat last action, history, settings, quit) | **Working** (manual) | Left click opens the File Toolbox window. |
| Keyboard palette + drop zone (drop, Browse, Ctrl+V files or image, type to filter, Enter to run) | **Working** | DragHarness `palette-from-second-launch` (search "webp", Enter, output verified). |
| Single instance; Explorer menu / Send to / second launch hand files to the running app | **Working** | `InstanceChannelTests`, harness `palette-from-second-launch`. Explorer's one-process-per-file launches are batched within 450 ms. |
| Explorer context menu (opt-in, HKCU, supported types only) | **Working** (registration) | `ShellIntegrationTests` against a throwaway registry root. Not enabled on this PC by the build; switch it on in Settings. Windows 11 shows it under "Show more options". |
| "Send to" entry and start with Windows (opt-in) | Partial | Implemented; switching them on and off has not been tested automatically. |
| Global shortcut Ctrl+Alt+F for the palette | **Working** (manual) | Reported in Settings if another program owns it. |
| Settings (activation key, wheel size, theme, motion, destination, naming pattern with preview, quality defaults, PDF DPI, history retention, integrations, privacy) | **Working** (manual) | Saved immediately to `settings.json`. A wheel size change needs a restart. |
| History (recent jobs, show results, run again, clear) | **Working** (manual) | JSON lines, retention by days and count (`HistoryStore`). |

## Processing (engines + `ftb` CLI)

| Capability | State | Evidence / notes |
|---|---|---|
| Capability map with stated meanings and limitations | **Working** | `CapabilityMap.cs`; generated [CAPABILITIES.md](CAPABILITIES.md). |
| Content sniffing by magic bytes | **Working** | `FileProbeTests` (JPEG named .png, AVIF vs HEIC brands, RIFF/WAVE vs WebP, PDF after junk). |
| Collision-safe, verified, temp-then-rename outputs | **Working** | `OutputManagerTests`, `Repeated_conversion_never_overwrites`, `Corrupt_input_fails_clearly_and_leaves_nothing_behind`. Every output is re-decoded by an independent verifier before it gets its final name. |
| Read-only destination → fallback folder, reported | **Working** | `Read_only_destination_falls_back_and_says_so` (real ACL deny). |
| Crash-orphaned temp cleanup | **Working** | `Journal_cleanup_removes_orphaned_temp_files_only`. On exit, running jobs are cancelled (finished outputs kept) and leftover temp/staging files are removed (`CancelAll_stops_running_jobs_…`). |
| Exit and `--quit` | **Working** | `FileToolbox.exe --quit` closes the running copy like the tray's Quit (used by the installer and uninstaller; Bench measured 0.6 s to exit). |
| Nearly full drive | **Working** | Under 32 MB free, results go to the fallback folder with the reason in the note; if that drive is also full, the job fails early naming the drive (`Nearly_full_drive_falls_back_…`, `Full_drives_fail_early_…`). |
| Batch: per-file states, skipped-with-reason, cancel keeps finished outputs | **Working** | `Mixed_batch_reports_skipped_files`, `Cancelled_batch_keeps_finished_outputs_and_cleans_up`. |
| PDF → JPG / PNG (selected pages, 300 DPI default, page-numbered names) | **Working** | `PdfTests` (order, numbering, all pages by default, invalid selection message). Pages above 60 MP are rendered at a lower, reported DPI. |
| PDF → TXT (existing text layer) | **Working** | `Digital_pdf_text_is_extracted_with_page_separators`. Scans fail with an explanation (`Scanned_pdf_without_text_layer_is_explained_not_faked`). |
| PDF → DOCX (text only, RTL paragraphs) | **Working** | `Pdf_text_to_docx_contains_text_and_is_labelled_text_only`. Not layout-preserving, as stated. |
| Image → JPG / PNG / WebP / AVIF / TIFF / BMP | **Working** | `Converts_to_every_supported_format_with_verified_output`, transparency flattening, EXIF orientation, an 8000×6000 image, Arabic and `[bracketed]` names. |
| Images → one PDF (natural order, auto orientation, JPEG pass-through) | **Working** | `Images_become_one_pdf_in_natural_name_order`. |
| Images → DOCX (pictures, no OCR) | **Working** | `Images_to_docx_embeds_pictures`. |
| Password-protected PDFs | Blocked | Rejected with a clear message; supporting them needs a password prompt (future). |
| HEIC input | **Working** (desktop app) | The WIC decoder is registered by the Windows adapter; the CLI has no HEIC. |
| No networking in product code | **Working** | `ArchitectureTests` scan the product assemblies' references, and their WinRT type references for `Windows.Web*` / `Windows.Networking*`. |
| Metadata: inspect (location, camera, dates, author, thumbnail, XMP, IPTC, comments, colour profile) | **Working** | `Inspector_groups_sensitive_metadata`; window with plain-language groups and sensitive items flagged. |
| Metadata removal — JPEG, lossless (compressed picture data byte-identical) | **Working** | `Removing_location_erases_gps_bytes_…` (GPS bytes erased, not just unlinked; camera kept), `Removing_camera_details_erases_serial_numbers`, `Removing_everything_keeps_orientation_…`. Embedded thumbnails and trailing extra images are dropped together with location. |
| Metadata removal — PNG/TIFF (lossless), WebP/AVIF (re-encoded at quality 95, stated) | **Working** | `Png_location_can_be_removed_losslessly`. |
| PDF document-information removal | **Working** | `Pdf_document_information_is_removed`. Attachments, form data and annotations are not touched (stated). |
| Recipes: saved multi-step actions (create, inspect, edit, duplicate, delete, pin to the wheel, import/export JSON) | **Working** | `RecipeTests` (store, import/export, pins); Recipes window screenshot QA. |
| Recipe execution: consecutive image steps fused into one render; staging folder removed; only final results saved | **Working** | `Consecutive_image_steps_fuse_into_one_render`, `Chain_with_combine_makes_one_pdf_and_no_intermediate_files`. |
| "Will produce" summary before running | **Working** | `Will_produce_explains_the_plan_before_running`; shown in the palette and the recipe editor. |
| Result-oriented presets: website images, email (under 2 MB), report graphic, document pages, presentation screenshot, remove location/camera | **Working** | `Website_images_recipe_…`, `Share_pages_recipe_…`; DragHarness `recipe-ring-website-images` (third ring, real drag). |
| Requirements check (size, format, dimensions) reported as met or not met | **Working** | `Email_recipe_reports_when_the_size_cannot_be_met`: the best effort is saved and flagged "✗ Requirement not met". |
| Interactive recipes (editor opens with the recipe's framing and export applied) | **Working** (manual) | Report graphic, presentation screenshot. |
| Brand styles (background, spacing, logo/watermark position, size and opacity, caption with Arabic shaping, font) | **Working** | `Branding_draws_logo_and_caption`; brand editor with live preview (screenshot QA). Used from Studio → Background → Brand style and from the recipe step "Frame". |
| Export packs: 1:1 / 4:5 / 9:16 / 16:9 versions from one session, each previewed, framed so nothing is cut off | **Working** | `Export_pack_frames_every_ratio_without_cutting`; Studio Export → "Also save versions" with mini-previews. |
| "Portal attachment: PDF under 2 MB" | Blocked | PDF compression is not implemented, so a PDF size target cannot be met yet. Image size targets work. |
| OCR engine: Windows built-in (Arabic, English), languages detected at startup, missing ones explained | **Working** | `WindowsOcrTests` (real recogniser, English and Arabic); `Registering_reports_language_availability`; `ftb features`. |
| Image → text in reading order (Arabic right-to-left, Latin/number runs kept, split lines joined) | **Working** | `OcrTests` (bidi, fragments, mixed merge); DragHarness `ocr-scan-to-text`. |
| Scanned PDF → text (selected pages; pages with a text layer reuse it) | **Working** | `Text_from_a_pdf_recognises_scans_and_reuses_existing_text`. |
| Searchable PDF from images or scanned PDFs (original pages kept, text pages copied, rotated pages aligned, read back before saving) | **Working** | `Searchable_pdf_from_an_image_…`, `Searchable_pdf_keeps_original_pages_…` (rendering unchanged, page 2 not re-recognised), `Text_layer_lines_up_on_a_rotated_page`; CLI round trip (searchable PDF → PDF → TXT). |
| OCR accuracy claims | Partial | Measured on a 75-page generated corpus only ([OCR_EVALUATION.md](OCR_EVALUATION.md)): about 0–1% CER for Arabic and English, 0–5% for mixed lines. **Real scans not yet measured** (waiting on the owner's samples). |
| Copying text from a searchable PDF in Chromium-based viewers | Partial | PDFium's own bidi reorders letter-and-digit codes inside Arabic lines (`AB1234` → `1234AB`) and swaps the Arabic words of Latin-heavy lines. A reader limitation; the TXT output is exact. |
| Handwriting, tables, multi-column order, other languages | Future | See ROADMAP "OCR follow-ups". |

## Packaging and resources

| Capability | State | Evidence / notes |
|---|---|---|
| Self-contained win-x64 build (no .NET install needed), ReadyToRun, licences and notices included | **Working** | `tools/publish.ps1`: 235 MB folder, 93 MB zip. The script itself runs `ftb features` and starts and quits the published app. The published CLI made DOCX and searchable PDF files. |
| Per-user install (no admin): Start Menu, Installed apps entry, update in place, existing integrations re-pointed | **Working** | `tools/test-install.ps1` (sandboxed; 21 checks pass). The real `%LOCALAPPDATA%\Programs` install has not been run on this PC; that is the owner's step. |
| Uninstall: integrations, shortcut, entry and folder removed; user data kept unless `-RemoveUserData`; outputs never touched; only File Toolbox's own entries removed | **Working** | `tools/test-install.ps1`. |
| Program icon | **Working** | `app.ico` generated by `tools/IconGen` (classic bitmaps up to 128 px, PNG at 256 px). |
| Idle cost | **Working** | 0.08% of one core in steady state; 112 MB private, flat ([PERFORMANCE.md](PERFORMANCE.md)). libvips and the Windows SDK projection load at start-up for the feature checks; PDFium and Skia load on first use. |
| Large inputs (48 MP images, 60-page PDFs, 24 MP Studio sessions) | **Working** | Bench; peak 770 MB for 48 MP → WebP (61.9 s, worst-case noisy image), about 200 MB for a 60-page PDF export. |
| Code signing | Future | The build is unsigned; SmartScreen may warn on first run. |
| Compatibility beyond the dev PC (Windows 10, other DPI, multiple monitors, ARM64) | Partial | Built for 10.0.17763+ x64; only tested on Windows 11 build 26300 at 125% on one monitor. |
