# Roadmap

Milestones for the Windows build (from the approved plan). Every item from the seed's planned improvements (§8) and future candidates (§12) is kept here, even when it is not scheduled yet. Current state is tracked in [IMPLEMENTATION_STATUS.md](IMPLEMENTATION_STATUS.md).

## Three files, and plan first

The owner's rule (15 Dec 2026): nothing is added or lost without being written down first.

- **Three files for the app:** this file is the plan (the future), [IMPLEMENTATION_STATUS.md](IMPLEMENTATION_STATUS.md) is the present, and [PROGRESS.md](PROGRESS.md) is the past, release by release.
- **Three files for each tool with a plan of its own**, under `docs/<tool>/`: `Roadmap.md`, `Status.md` and `progress.md`, in versions, checkpoints, phases and tasks.

  | Tool | Roadmap | Status | Progress |
  |---|---|---|---|
  | Imp Majlis | [majlis/Roadmap.md](majlis/Roadmap.md) | [majlis/Status.md](majlis/Status.md) | [majlis/progress.md](majlis/progress.md) |
  | Imp Studio | [imp-studio/Roadmap.md](imp-studio/Roadmap.md) | [imp-studio/Status.md](imp-studio/Status.md) | [imp-studio/progress.md](imp-studio/progress.md) |
  | Pulse Notes | [pulse-notes/Roadmap.md](pulse-notes/Roadmap.md) | [pulse-notes/Status.md](pulse-notes/Status.md) | [pulse-notes/progress.md](pulse-notes/progress.md) |
  | PC tools | [pc/Roadmap.md](pc/Roadmap.md) | [pc/Status.md](pc/Status.md) | [pc/progress.md](pc/progress.md) |

  File Toolbox, Longshot, Pulse's dock and File Holder are planned in this file and tracked in the app's status and progress files. One of them gets its own three files when its next round of work is bigger than a row here.
- **Plan first:** a new feature or idea goes into a roadmap before any code is written: this file, or the tool's own roadmap, placed where it belongs (not just added at the end). Building starts from a task there.
- **Record as you go:** when a task finishes, it is ticked with its evidence, a dated entry goes into the progress file, and the status file is updated in the same change. A release adds an entry to [PROGRESS.md](PROGRESS.md).

## Windows milestones

| # | Milestone | Scope |
|---|---|---|
| M0 | Scaffold | Repo, solution, docs, architecture guard against network code. |
| M1 | Native drag-and-drop spike (gate) | Keyboard hook → invisible probe → real OLE `DragEnter` with `CF_HDROP` → wheel. Copy-only drops. Real-Explorer harness. |
| M2 | Processing core + CLI | Capability map; PDF render/text/DOCX; image conversions; image→PDF/DOCX; verified, collision-safe outputs; job runner; tests. |
| M3 | Wheel, toasts, batches | Polished rings, page picker, progress toast with Open / Show in Explorer / Remove output / Repeat, job panel, retry. |
| M4 | Studio editors | Crop, Adjust/Resize, Background, Compress (target size), Export panel; non-destructive multi-step session from the original-quality source. |
| M5 | Remaining tools & access | Metadata, Annotate, raster Redact, drop zone, command palette, clipboard, tray, settings, history, Explorer context menu (opt-in), single-instance forwarding. |
| M6 | Recipes & presets | Saved multi-step actions with a preview of what they will produce, result-oriented presets (email/web/portal), brand presets, export packs. |
| M7 | Arabic/English OCR | Windows' built-in recogniser (instead of the planned Tesseract sidecar); image/scanned PDF → text, → searchable PDF; generated evaluation corpus with CER/WER; claims limited to measured cases. **Done.** Follow-ups below. |
| M8 | Hardening & packaging | Performance measurements, temp cleanup, permission/disk-space handling, multi-monitor maths tests, self-contained publish, per-user installer. **Done.** Follow-ups below. |

## Amir Lap, now Imp Lab (owner decision, 8 Nov 2026; renamed 3 Dec 2026)

File Toolbox becomes tool #1 of **Amir Lap**, a multi-tool tray app ([DECISIONS.md](DECISIONS.md#amir-lap-shell-phase-1--8-nov-2026)).

| Phase | Scope | State |
|---|---|---|
| 1. Shell | Rename and data migration; tool modules with on/off switches; configurable global shortcuts with conflict checks; sidebar window (Dashboard, tool pages, General); tray menu per tool; installer that replaces File Toolbox. | Done |
| 2. Longshot | Rewrite the Python prototype (`tools/LongshotPrototype`) in C#: stitching engine with its pixel-exact tests, box selection, Extend / Auto / Follow / Undo panel kept out of captures, result window, Longshot page and shortcuts. Later on 8 Nov: starts on the window in front with a movable, resizable frame, glass panel with a live preview, default Alt+Shift+S. | Done (live use by the owner pending) |
| Design | Glass redesign of the window (white/black, Liquid Glass style, light/dark switch, English/Arabic, motion), real minimize/maximize/resize with snap layouts, new "Glass tiles" logo. Features unchanged. | Done (live check by the owner pending) |
| Pulse | Tool #3: the edge dock with Claude and Codex usage and shortcuts, designed on the canvas, then built (local only; the Claude Code connection only on request). | Done (live use by the owner pending) |
| Pulse chat | The owner's idea (14 Nov): chats with Claude, Codex or both, designed on the canvas, then built as 0.7.0. Agents run as the user's own Claude Code and Codex, hand work over with @ up to a limit, and ask through cards. Checked live with a real Claude → Codex hand-off. | Done (the owner's live try pending) |
| Group chats from a session | The owner's idea (18 Nov): the chat as a general feature. Claude, Codex or the owner directs (fixed per chat); Claude Code or Codex opens a chat from its own session through `ftb chat`, `ftb mcp` and one shared skill; the guest works in the director's folder with a copy of its conversation; the owner allows each chat and picks the models. Built as 0.9.0; checked live with the real ftb and Codex. | Done (setup for both agents and the owner's live try pending) |
| Imp Majlis | The owner's notes after the first real job (19 Nov): Pulse chat is renamed **Imp Majlis** and becomes its own tool. Its own plan, in versions, checkpoints, phases and tasks: [majlis/Roadmap.md](majlis/Roadmap.md), with [majlis/Status.md](majlis/Status.md) (now) and [majlis/progress.md](majlis/progress.md) (done). Image jobs first (the owner's call), then trust for every job, its own home, pointing and artifacts. After the second real job (19 Nov), every turn goes on the record and turns get faster first (Checkpoints 1.7 and 1.8, general for every kind of job). | Checkpoint 1.1 installed as 0.9.1 (the owner's try pending); Checkpoint 1.7 (every turn on the record) shipped as 0.12.0 on 15 Dec 2026 (the owner's try pending); next 1.8, then 1.2 |
| Imp Studio | The owner's idea (14 Nov): every app's sound, like FxSound plus a volume per program. Its own plan: [imp-studio/Roadmap.md](imp-studio/Roadmap.md). Designed on the canvas and planned in four phases (mixer with no driver, sound in Longshot videos, effects after a test, a driver only if worth it). 0.8.0 builds the engine, mixer, Sound tile and hotkeys; checked live on this PC's sound system. | Phase 1 started (0.8.0; rules, auto-duck, an output per app and helpers next) |
| Longshot, round 2 | After the owner's report (13 Nov): parts that scroll on their own are found and captured (chats, lists, panels beside fixed sidebars); a round scroll marker; Window / Scroll area / Region targets with hover picking; starts on what's under the pointer; dimmed surroundings, clearer frame and panel; the shortcut again saves. Checked live in Edge. | Done (the owner's live try pending) |
| Imp Lab, step 1 | The owner's decision (3 Dec): visible names become **Imp Lab** (window, tray, Start Menu, Installed apps, installer, welcome; English and Arabic). Program file, data folder and other internal names wait for step 2. | Done in 0.10.0 (3 Dec): checked off-screen; the owner's install and live look pending |
| File Toolbox resize v2 | The owner's report (3 Dec): Resize doesn't work, and not for every type. Per type, each with a fixture: pictures inside DOCX/PPTX/XLSX recompressed (today only re-zipped); PDF pictures beyond colour JPEG (Flate, grayscale, CMYK, scans) recompressed and downsampled; PNG via palette/quantize before scaling; GIF, TIFF, HEIC, audio and non-MP4 video handled or clearly refused. | Done in 0.10.0 (3 Dec) for Office, PDF, pictures and audio, on generated files; the owner's own failing files still to be tried. Video is not resized here |
| Longshot, round 3 | The owner's idea (3 Dec): one resolution control in place of separate width/height menus. Lowering it shrinks height more than width. Open: the squash this causes to text, and that upscaling adds no detail (real density means capturing at a higher zoom/DPI). | Done in 0.10.0 (3 Dec): one Resolution flyout, proportional by default with the owner's "Shrink height more" as an option; the owner's live try pending. Capturing at a higher zoom or DPI stays an idea below |
| File Holder (Pulse) | The owner's idea (3 Dec): a Holder tile with named sets of files (Travel, Research) that stay in their own folders; pick with Ctrl/Shift, drag out to any app or copy and paste; add from the tile, Explorer's right-click or a shortcut; follows moved files, flags missing ones. Then actions with File Toolbox (fit a size, one PDF, send, copy to folder), then dates and reminders, search inside a set, "Pick from Holder" in Open windows. Replaces the earlier "File Shelf" idea. Designed on the "Amir Lap redesign" canvas. | Built in 0.10.0 (3 Dec): sets, panel, ways in, actions, notes, tags, expiry and reminders, search inside PDFs. Checked off-screen and on real files; not used live by the owner. "Pick from Holder" in Open windows is not built; One PDF and Keep in Holder on Longshot results are built |
| Pulse Notes | The owner's idea (Nov 2026): Today's tasks and a daily log kept in the owner's own Obsidian notes, written safely by Pulse (only the lines it means to change; every other byte left as it was), with yesterday's open tasks offered each morning, nudges at the right moment (a Windows notification, then the dock's breathing edge and a card, then Close the day), a Notes window for normal and free notes, and new templates made from an existing note. Its own plan: [pulse-notes/Roadmap.md](pulse-notes/Roadmap.md), with [Status](pulse-notes/Status.md) and [progress](pulse-notes/progress.md); contract in [pulse-notes/logic.md](pulse-notes/logic.md). | Built as 0.11.0 (15 Dec 2026), all of Version 1 (Checkpoints 1.2–1.7); checked off-screen and on made-up notes. The owner's set-up with the real files and a real work week pending |
| PC tools | The owner's question (15 Dec): what can Imp Lab take from Argus, a fast Rust replacement for Task Manager? Ideas only (Argus is AGPL). **Who has it?**: an In use bubble on the file wheel names the program holding a file, with Close, Show and End. **The PC panel**: the busiest apps on the PC tile's card, and a click opens a panel of apps by CPU, memory or disk with End, Pause and Efficiency mode. **Earlier**: what slowed the PC in the last 7 days. Its own plan: [pc/Roadmap.md](pc/Roadmap.md), with [Status](pc/Status.md) and [progress](pc/progress.md). Designed on the "Amir Lap redesign" canvas. | Planned, not built. The owner decided a click on the PC tile opens the panel (15 Dec); the roadmap's approval pending. Version 1 proposed as 0.13.0 |
| 3. Finish | Live check of both tools, installer and uninstaller for both tools, idle-cost measurement, 100/125/150% scaling and mixed-DPI monitors, docs. Next design passes: File Toolbox's own windows and the Longshot panel in the glass style, File Toolbox fixes from the owner's video. | Next |

Ideas kept for later, owner to choose:

- **Longshot:** open the result in Studio (crop, redact, annotate); copy text from the capture with the existing OCR, or save as a searchable PDF; split into A4 PDF pages or image parts for messengers; sideways scrolling; "pin to screen"; capture history. (Picking a window or scroll area by hovering, regions, the delay timer and "capture the same area again" are done.)
- **File Toolbox:** PDF compression (unblocks "PDF under 2 MB"); batch rename with a live preview using the naming tokens. PDF merge/split/reorder and watched folders are already listed under future candidates below.
- **Amir Lap:** a quick-launcher flyout on tray click; a shortcut cheat sheet while holding Ctrl+Alt (a shortcut sheet and export and import of settings were built in 0.10.0). (Its own icon, "Tool tiles", was added on 8 Nov 2026.) New tools should build on what is unique here (Arabic/English OCR, the file wheel, scroll capture) rather than repeat PowerToys.

Ideas kept for later, from the 0.10.0 work (owner to choose):

- **File Holder:** "Pick from Holder" beside Windows' Open windows, to choose a held file where a program asks for one; a private set.
- **Longshot:** capture at a higher zoom or DPI, so a bigger picture has real detail (enlarging only adds pixels); non-uniform scaling for video beyond the owner's "shrink height more" mode.
- **File Toolbox:** write HEIC (today HEIC is read, and Resize saves it as JPG).
- **Imp Lab, step 2:** rename the program file (`AmirLap.exe`), the install and data folders, the Run value, the mutex and pipe, `AMIRLAP_*` variables and registry keys, with a one-time move of the user's data and re-pointing of Explorer, Send to and start-with-Windows entries. It needs its own install test.

## Road to selling (owner's plan, 17 Dec 2026)

The owner's goal for 2027 is that Imp Lab becomes software someone outside their circle pays for. The owner set these stages in the 17 Dec planning session. The same steps are the goal "Imp Lab becomes software you can sell" in Second Me. Each stage is an outcome; the tasks that reach it go in this file or in the tool's own roadmap before any code is written.

| Stage | Outcome | State |
|---|---|---|
| 1. Finish File Toolbox | Everything planned for the tool is built, checked live and documented. "Finished" is defined in this file first. | Not started |
| 2. Finish Longshot | The same for Longshot. | Not started |
| 3. Finish Pulse | The same for Pulse (dock, Notes, File Holder, PC tools). | Not started |
| 4. Finish Imp Studio | The same, per [imp-studio/Roadmap.md](imp-studio/Roadmap.md). The first work, from 17 Dec: sound louder than 100% (a short trial to pick the method first, a limiter, and no echo from a call back into the mic), then better sound management, then maybe effects. | Next (week of 20 Dec) |
| 5. Finish Imp Majlis | The agents' chat room as the fifth tool, per [majlis/Roadmap.md](majlis/Roadmap.md). | Not started (final check on `majlis/final-check`, not merged) |
| 6. Design pass | One simple design pass so the five tools look like one product. | Not started |
| 7. Publish for reviews | A public build that people outside the owner's circle can install, with a landing page (download and what's new). Before it goes out, three things Claude suggested on 17 Dec: finish **Imp Lab, step 2** (the rename of `AmirLap.exe` and its folders, above); **code signing** (see After M8), so SmartScreen doesn't warn; and a way for testers to send feedback and crash reports. | Not started |
| 8. Version 1.0 | Built from the testers' reviews, audits and tweaks. | Not started |
| 9. Sell | Decide what is free and what is paid, take payments, the first paying user. Until this stage the "Commercial release" boundary below stands. | Not started |

## Planned improvements preserved from the seed (§8)

- Saved multi-step actions (recipes): define, inspect, name, save, edit, duplicate, reuse. Deterministic, no LLM. → M6
- Result-oriented presets: prepare for email or a website, presentation graphic, make text searchable, export selected pages, fit an upload limit, with verified met/unmet conditions. → M4/M6/M7
- Arabic and English handling: OCR, mixed text, searchable PDFs, RTL behaviour, Arabic-safe filenames and sorting. → M2 (filenames, sorting), M7 (OCR)
- Brand presets and export packs with per-variant preview and cut-off warnings. → M6
- Clear quality and output information before export (dimensions, estimated vs actual size, transparency, metadata, destination), zoom and before/after view. → M4
- Useful batch processing: per-file states, partial success, retry, cancellation that keeps finished outputs, bounded concurrency. → M2/M3
- Local history and repeat actions, with clear-history and retention controls; precisely scoped "remove output". → M3/M5
- Clipboard and naming workflows: paste an image, repeat the last action, naming tokens, destination per recipe, drag an output onward. → M5/M6
- Metadata and sharing preparation, explaining what changed. → M5

## Future candidates (seed §12) — not scheduled

| Candidate | Boundary kept |
|---|---|
| PDF merge, split, reorder | Validate page order and output integrity (PDFsharp 6.2 or PDFium import APIs). |
| More image formats (HEIC output, JPEG XL, …) | Add codec paths deliberately and record their licences. |
| Shared recipe files | Local import/export before any sync. |
| Watched folders | Opt-in; never reprocess the app's own outputs. |
| Video/audio processing | Separate codec, performance and FFmpeg licensing work. |
| Collages, QR reading | When real use justifies them. |
| Archives (ZIP/TAR/GZIP, RAR input) | Own file-handling scope and validation. |
| Broader Office/EPUB/subtitle support | Every transformation a defined capability. |
| Subject background removal | Separate from decorative backgrounds. |
| Sensitive-content suggestions | Review required; no promise of perfect detection. |
| Natural-language action selection | Optional; execution stays deterministic and local. |
| Filename suggestions | User keeps control. |
| Extension system | After the action model is stable. |
| PDF redaction (true content removal) | Needs an engine and extraction-based verification. |
| Editable document reconstruction (PDF → layout-faithful DOCX) | Document-specific validation; never promise perfection. |
| Windows 11 modern context-menu entry | Needs package identity (MSIX / sparse package). |
| macOS application | Reuse Core and Processing; native drag destination and permissions. |
| Commercial release | No payments, accounts, quotas or licence activation until the owner decides. |

## OCR follow-ups (after M7)

- Measure the owner's real Arabic/English scans (`tools/OcrEval --samples`) and revise the claims in OCR_EVALUATION.md.
- OCR → Word (editable paragraphs, RTL), and recognised text straight to the clipboard.
- Embed a glyphless font program in searchable PDFs for PDF/A-style consumers.
- Deskew and orientation detection for photos rotated by more than a few degrees.
- Table and multi-column reading order.
- A second engine behind `IOcrEngine` (Tesseract or PaddleOCR sidecar) if real samples need more languages, layout analysis or better accuracy; Apple Vision for the macOS adapter.

## After M8

- Code signing (the build is unsigned, so SmartScreen may warn), and MSIX or a signed installer when there is a distribution channel.
- Load libvips and the Windows SDK projection lazily, using cached feature checks, to cut idle memory.
- Faster WebP for very large images (lower effort above about 24 MP), or a warning before starting.
- Test on Windows 10, other display scalings, real multiple monitors, and ARM64 (no ARM64 build yet).
- Crash isolation: run heavy jobs in `ftb` as an out-of-process worker, so a native crash cannot take the tray app down.
