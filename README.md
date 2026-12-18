# Imp Lab

*Imp Lab was called Amir Lap until 3 Dec 2026. Everything a person sees says Imp Lab. The program file (`AmirLap.exe`), the install and data folders (`AmirLap`), the start-with-Windows entry, the `AMIRLAP_*` settings and the code's names still say Amir Lap on purpose: renaming them would move the user's data and break installs and Explorer entries that point at them. That is a later step (see the roadmap).*

Your desktop tools in one place: a local Windows tray app, in the spirit of PowerToys, with one window where each tool can be switched on or off, given its own keyboard shortcuts and set up. Everything runs on this computer. There are no accounts, no uploads and no subscriptions.

| Tool | What it does | Shortcut |
|---|---|---|
| **File Toolbox** | Convert, edit, prepare and share files right from where you work: drag a file in Explorer or on the desktop, tap **Shift**, and drop it onto a wheel of actions, or onto its centre to preview it (a full PDF viewer and editor: search, outline, page colours, split, present; text, pen, highlighter, signatures, pages, dark copy). **Resize** fits a file to a size you choose (pictures, PDF, Word/PowerPoint/Excel/OpenDocument/EPUB, audio). | Shift while dragging a file |
| **Longshot** | Scrolling screenshots of a whole page, a part that scrolls on its own (a chat, a list, a side panel) or any area you draw. It starts on what's under the pointer; press Auto (or Extend, or Follow while you scroll). Saved to Pictures\Screenshots and copied to the clipboard; then choose its resolution under **Quality**, and **Blur…** or **Hide personal info** (e-mails, phone and card numbers, keys…) before you share it. **Video** records any window, region or screen to MP4 (pointer and clicks shown, pause, trim, save as GIF), and **Blur…** hides parts of a video with boxes that follow what's under them; **Hide personal info** finds e-mails, numbers and keys in the whole video. | Alt+Shift+S (again to save), or Ctrl+Alt+Shift+S after a delay; Alt+Shift+V for video (again to record, again to stop) |
| **Pulse** | A glass dock on any edge of the screen: how much of Claude's and Codex's limits is used (read from their own files on this PC), what Claude Code is doing, **Chats** with Claude, Codex or both in one room (they hand work to each other with @, you steer with @claude / @codex, approve pictures and commands, a chat can continue the sessions already in a project folder, and since 0.12.0 every reply says when it started and finished, which files that agent really made (and which changed around it, not by it), and what a working turn is doing), and your shortcuts (ChatGPT, Longshot, File Toolbox, a focus timer, a note, a colour picker with a magnifier and a Pro window of codes, steps, contrast and history, a folder, an app or website, PC status). **Notes** (0.11.0): today's tasks and a daily log written into your own notes folder (an Obsidian vault or any folder), with yesterday's open tasks offered each morning, a daily log form, free notes you send to a folder or a note, and gentle reminders (a Windows notification, then a glow on the dock). **File Holder** is a tile too: named sets of files (Travel, Research) that stay in their own folders; pick, drag out, send, copy to a folder or fit a size. It can stay, slide away, fade, or wait as a thin line you click (Tap). | None by default ("Show or hide the dock" can be given one) |
| **Imp Studio** | Every app's sound, your way. A volume and a mute for each program (the game lower, a call louder), remembered per app and output; switch the main output; a quick mixer card on the dock's Sound tile and a level bar. Next (planned for the week of 20 Dec): sound louder than 100%, with a limiter and no echo from a call back into the mic. | Alt+Shift+Up / Down / M for the app in front |
| **Imp Majlis** | The room where you, Claude Code and Codex work together on this PC: one agent directs, the other is the guest, you allow each chat and have the last word. It is today's Chats room on the Pulse dock, growing into a tool of its own (image jobs you can trust, every turn on the record). | Opened from the Pulse dock |

- Product direction: [`sead_idea.md`](sead_idea.md) (the seed: owner decisions and feature reference). The move to Amir Lap (renamed Imp Lab on 3 Dec 2026) is recorded in [`docs/DECISIONS.md`](docs/DECISIONS.md).
- What works today: [`docs/IMPLEMENTATION_STATUS.md`](docs/IMPLEMENTATION_STATUS.md)
- Engineering decisions and the drag-and-drop mechanism: [`docs/DECISIONS.md`](docs/DECISIONS.md)
- Milestones, the Amir Lap phases, the Imp Lab steps and preserved future ideas: [`docs/ROADMAP.md`](docs/ROADMAP.md)
- What shipped, release by release: [`docs/PROGRESS.md`](docs/PROGRESS.md). Each tool with its own plan (Imp Majlis, Imp Studio, Pulse Notes, PC tools) has a Roadmap, Status and progress file under `docs/<tool>/`, listed in the roadmap.
- Pulse Notes (tasks, daily log, free notes): [`docs/pulse-notes/Roadmap.md`](docs/pulse-notes/Roadmap.md) and its [file contract](docs/pulse-notes/logic.md)
- Imp Majlis (Claude and Codex in one room): [`docs/majlis/Roadmap.md`](docs/majlis/Roadmap.md), [status](docs/majlis/Status.md)
- How to test: [`docs/TESTING.md`](docs/TESTING.md)
- Arabic/English text recognition, measured: [`docs/OCR_EVALUATION.md`](docs/OCR_EVALUATION.md)
- Speed, memory and package size: [`docs/PERFORMANCE.md`](docs/PERFORMANCE.md)

## Install (current user, no administrator rights)

Build the package, then install it:

```bash
powershell -ExecutionPolicy Bypass -File tools/publish.ps1
```

```bash
powershell -ExecutionPolicy Bypass -File artifacts/publish/install.ps1 -Quiet -Launch
```

From the release zip: right-click it > Extract All, then double-click **Install Imp Lab** in the new folder (`START HERE.txt` says the same in four lines). A window shows the steps, then Imp Lab opens a welcome (installed or updated, where it lives, what to try) and the window closes by itself. Everything the window showed is also saved in `%TEMP%\AmirLap-install-log.txt`, for anyone who needs help. `tools/test-package.ps1 -Zip <zip>` tests this path: a downloaded, extracted zip, the launcher, an unblocked install, all four tools starting, and uninstall.

Why a `.cmd` and not just `install.ps1`: double-clicking a `.ps1` opens it in Notepad, Windows 11 hides "Run with PowerShell" under "Show more options", and a script-policy error closes the window before anyone can read it. The launcher runs the script with the policy bypassed for that one run and waits for a key if anything fails.

- **Where it goes:** Imp Lab installs to `%LOCALAPPDATA%\Programs\AmirLap`, with a Start Menu shortcut ("Imp Lab"; the old "Amir Lap" one is removed) and an entry in Settings > Apps > Installed apps.
- **Coming from File Toolbox:** the installer replaces it: the old program folder, shortcut and Installed apps entry are removed. Your settings, history, recipes and brand styles are copied into Imp Lab the first time it starts, and the old data folder is left untouched. Explorer menu, Send to and start-with-Windows carry over if you had them on.
- **Uninstalling:** remove it from Installed apps, or run `uninstall.ps1` in the install folder.
  - Uninstalling also removes the Explorer menu, Send to and start-with-Windows entries if you switched them on.
  - It keeps your settings and history unless you pass `-RemoveUserData`.
  - It never touches the files the tools produced.
- **Using it:** the app sits in the notification area. Click its icon for the Imp Lab window (Dashboard, a page per tool, General, About); right-click for each tool's menu. The window is white or black with glass panels, can be resized, maximized and snapped like any Windows window, and switches between English and Arabic (right-to-left) from its title bar or General.
- **File Toolbox:** drag a file and tap Shift: a frosted-glass wheel opens around the pointer (tap Shift again for the next ring). Drop the file on an option, or on **Share** (bottom-right) to send it with Quick Share, or Windows' share sheet if Quick Share isn't installed. File Toolbox has no keyboard shortcut; its window opens from the tray or the Dashboard.
  - **File Toolbox:** drag a file in Explorer or on the desktop and tap **Shift** for the wheel, or press **Ctrl+Alt+F** for its keyboard palette.
  - **Longshot:** point at what you want and press **Alt+Shift+S**: the rest of the screen dims, a frame appears on the part that scrolls under the pointer (or the whole window) and the panel beside it. **Auto** scrolls to the end, **Extend** adds one part, **Follow** adds as you scroll, and **Done** (or Alt+Shift+S again) saves and copies; the panel shows the whole capture growing.
    - **Window / Scroll area / Region** at the top of the panel choose what to capture: the whole window, a part that scrolls (point at it and click; it lights up as you hover), or any area you drag out. Esc goes back.
    - When only part of the window scrolls (a chat beside a sidebar, a list in a page that stays put), Longshot finds that part by itself and the frame glides onto it.
    - **Video:** press **Alt+Shift+V** (or choose **Video** at the top of the panel): the frame sits on the window in front; move or resize it, or choose **Window / Region / Screen**, then **Record** (or the shortcut again). A small pill outside the area has Pause, Discard and Stop; neither it nor the frame is in the video. Afterwards, trim, save as MP4 or GIF, or copy the file. No sound yet.
    - **Blur a video** (from the result window, or Preview's video toolbar): pause, drag a box over what to hide, press **Follow it** and it stays on it as it scrolls; **Find personal info** does this for every e-mail, phone or card number and key in the video. **Save blurred copy** writes a new MP4.
    - **Pages with sections that scroll on their own** (a list inside a page, say): the round marker decides. Over a section, just that section is captured and the page around stays still. Over the page, the page is captured. Drag the marker and what it is over lights up. Longshot scrolls the section itself, without moving your mouse pointer.
    - The round marker in the frame is where the wheel turns: drag it onto another part to scroll that instead. Drag the frame's corners to resize it, or its Move grip to move it. Esc stops Auto and Follow.
- **Pulse:** the dock sits on the right edge at first. Drag its dots to slide it along the edge or onto another edge, and its inner edge to make it bigger or smaller. Hover a tile for its card, click to open, right-click the dock to switch tile sets. Codex's limits show by themselves once you have used Codex; for Claude, press **Connect** on the Pulse page (it adds a status line and hooks to Claude Code's settings; **Remove** takes them out again).
- **File Holder (Pulse tile):** a place for the files you are working with, in named sets (Travel, Research). Nothing is copied or moved: a set holds references, and the files stay in their own folders. If a file is moved or renamed on the same drive, the Holder follows it; if it is gone it says **Missing** and **Find it** searches for it. Add files by dropping them on the tile or panel, from Explorer's right-click **Add to Holder** or Send to > **Imp Lab Holder** (both can be switched off in Pulse > File Holder), with an optional shortcut that adds what is selected in Explorer, or **Keep in Holder** on File Toolbox's result. In the panel: search (names and notes, or inside PDFs), Ctrl/Shift to pick several, drag out to any app (it copies), Show in folder, Open all, Send or share, Copy to folder, One PDF, Fit a size, Print; a note, colour tags and an expiry date per file, with a daily reminder.
- **Resize (File Toolbox):** drop a file on Resize or open it from the window, choose a size (500 KB to 25 MB, or your own) and get a copy that fits, with a line saying what was done or why it could not be. What each type can do is in [`docs/CAPABILITIES.md`](docs/CAPABILITIES.md).
- **Longshot resolution:** **Quality** opens one Resolution flyout (images 25-200%, video Original / 1080p / 720p / 480p) with a live read-out of the size in pixels and the file.
- **Everyday:** a shortcut sheet (tray **Shortcuts...** or the keyboard button in the title bar); **Back up and move** in General exports and imports settings, recipes and brand styles; the tray's **Recent** submenu opens the last eight outputs; the window remembers its size, place and page.
- **Text recognition:** this uses Windows' own OCR. Arabic needs the Arabic language with "Optical character recognition" installed (Settings > Time & language > Language & region).
- **Requirements:** Windows 10 1809 or later, x64. Tested on Windows 11 only.

## Layout

| Path | Role |
|---|---|
| `src/Toolbox.Core` | Platform-neutral model: capability map, probing, outputs, jobs, settings (including per-tool switches and shortcuts), history |
| `src/Toolbox.Processing` | Local engines: libvips, PDFium, Skia, PDFsharp, OpenXML, and Longshot's stitching (`Capture/`) |
| `src/Toolbox.Cli` | `ftb`, File Toolbox's command-line runner (tests, scripting, future out-of-process worker) |
| `src/Toolbox.Windows` | Windows app (`AmirLap.exe`): the Imp Lab window and tool registry (`Home/`, `Tools/`), shortcuts, tray, File Toolbox's keyboard hook, OLE drop target, wheel and editors, and Longshot's capture windows and session (`Longshot/`) |
| `src/Toolbox.Windows.Ocr` | Windows' built-in OCR (`Windows.Media.Ocr`) behind the portable `IOcrEngine` |
| `tests/` | xUnit tests |
| `tools/DragHarness` | Automated real-Explorer drag test |
| `tools/OcrEval` | Arabic/English OCR evaluation (generated corpus + your samples, CER/WER) |
| `tools/Bench` | Idle cost, preview latency, time and peak memory of heavy operations |
| `tools/IconGen` | Regenerates `app.ico` from the glyph the app draws |
| `tools/LongshotPrototype` | The Python prototype Longshot was ported from, with its live-test tools (reference only, not shipped) |
| `tools/publish.ps1`, `install.ps1`, `uninstall.ps1`, `test-install.ps1` | Packaging, per-user install and its sandboxed end-to-end test |

## Build

Requires the .NET 9 SDK on Windows 10/11 x64.

```bash
dotnet build FileToolbox.sln
```

```bash
src/Toolbox.Windows/bin/Debug/net9.0-windows10.0.19041.0/AmirLap.exe
```

`AmirLap.exe --quit` closes a running copy (as the tray's Quit does), `--background` starts it quietly in the tray, and `--palette` opens File Toolbox's window directly. `ftb` (in `src/Toolbox.Cli/bin/...` or the installed folder) runs the same conversions from the command line; `ftb help` lists the commands.
