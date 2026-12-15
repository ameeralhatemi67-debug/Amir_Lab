---
type: status
project: "[[projects/ideas/Amir_Lab/README|Amir Lap]]"
tags:
  - project/amir-lap
  - project/imp-majlis
  - document/status
  - status/in-progress
created: 2026-11-19
updated: 2026-12-15
status: active
current_version: "1"
current_checkpoint: "1.8"
aliases:
  - Imp Majlis Status
related:
  - "[[projects/ideas/Amir_Lab/docs/majlis/Roadmap|Imp Majlis Roadmap]]"
  - "[[projects/ideas/Amir_Lab/docs/majlis/progress|Imp Majlis Progress]]"
  - "[[projects/ideas/Amir_Lab/docs/majlis/RESEARCH|Imp Majlis Research]]"
  - "[[projects/ideas/Amir_Lab/docs/LESSONS|Amir Lap Lessons]]"
---

# Imp Majlis Status

**Last updated:** 2026-12-15

**Current version:** Version 1 (Image jobs you can trust)

**Last shipped:** Checkpoint 1.7 (Every turn on the record), **Imp Lab 0.12.0, 2026-12-15**: merged to `main`, tagged `v0.12.0`, the latest GitHub release (the website's download link serves it), installed on this PC, and setup run again (both agents have the updated `pulse-group-chat` skill). Details in [[projects/ideas/Amir_Lab/docs/majlis/progress|Progress]].

**Next checkpoint:** Checkpoint 1.8 (Faster turns, sharper looks). Not started. Then Checkpoint 1.2.

**Before 1.7:** Checkpoint 1.1 (Look before you approve), installed as Amir Lap 0.9.1 on 2026-11-19. Imp Lab 0.10.0 and 0.11.0 carried Imp Majlis unchanged.

**System state:** Imp Lab 0.12.0 (`0.12.0+adfbe2e`) is installed and running; all four tools started. The installed `ftb mcp` lists the chats through the new Pulse, older chats included. Sessions that were open during the install need `/mcp` (or a restart) to get the chat tools back.

This file reports the present only. Planned work lives in [[projects/ideas/Amir_Lab/docs/majlis/Roadmap|Roadmap]], and finished work in [[projects/ideas/Amir_Lab/docs/majlis/progress|Progress]].

> [!note] Paused (2026-12-15)
> The owner confirmed that Imp Majlis stays inside Imp Lab as it is (it is the Claude and Codex chat, formerly Pulse chat, not the WhatsApp invite project, which became Diyafa), and that work on it is paused while the PC tools are built.

> [!note] Waiting on the owner
> - **The owner's try of 1.7** (Task 1.7.7.4): a real job while another session works in the same folder.
> - **The owner's try of 1.1** (Task 1.1.6.5): switch theme with a chat open, and run an image job from a new session.
> - **Task 0.5.2.9:** empty a chat's work folder when it closes? For now it is kept until the chat is deleted.
> - **Task 0.5.2.8:** may the director choose the thinking level per request? Needed before Task 1.8.1.4.
> - **Task 0.5.2.3:** the default thinking level for a new chat. Needed before Phase 1.8.1.
> - **Task 0.5.2.1:** how release numbers are given. In practice a checkpoint takes the next free Imp Lab number when it ships (1.7 became 0.12.0); the owner hasn't confirmed this as the rule.
> - **Task 0.4.2.4:** the roadmap as a whole.

## Current Objective

> [!important] Current Objective
> Checkpoint 1.8 (Faster turns, sharper looks): a thinking level per chat and per request, Imp Majlis measuring what changed outside a request's scope and pasting picture patches back, closer looks, and several chats at once. Research Task 0.5.1.13 (the same fix at high, xhigh and max) sets its bar. Then Checkpoint 1.2 (pick up where you left off).

## Current State

| Area | State | Note |
|---|---|---|
| The room | Working | Claude and Codex in one chat, @ hand-offs, hop limit, approval cards (0.7.0). The owner hasn't tried a chat run from the Pulse window yet (Task 0.2.3.2). |
| Directed chats | Working | A Claude or Codex session directs through the CLI, MCP or skill; the owner allows each chat (0.9.0). |
| Window after a theme or language switch | Fixed in 0.9.1 | The owner's try pending. |
| Looking at pictures | Working (0.9.1) | `look` and `diff`. Paths only; pictures inside MCP results wait for research (Checkpoint 1.6). |
| Turn record | Working (0.12.0) | Every agent reply carries a `TurnRecord`: what it answered, when it was queued, started and finished, how it ended, its steps, files and tokens. Checked with stand-in agents (`MajlisRecordTests`); not yet in a real job. |
| Who made a file | Working (0.12.0) | Files come from evidence (the agent's edits, `Saved:` lines, its session log), checked against the outputs. Files that changed around the turn are listed apart, with the other chat when known. |
| Turn times | Working (0.12.0) | Asked, started, finished and waited, in `wait`, `read`, MCP and the window, English and Arabic. |
| A turn that is running | Working, partly checked live | One activity line; "may be stuck" after 15 minutes of silence. The exact lines real Codex sends are not yet seen in a live run (Task 1.7.4.1). |
| Delivery | Working (0.12.0) | A cancelled or abandoned wait gives nothing away; unexpected failures answer with an error. |
| Rules reaching a running chat | Working (0.12.0) | Codex gets changed rule lines on its next turn. |
| The guest's work files | Partial | A work folder per chat (`%TEMP%\ImpMajlis\<chat>`), deleted with the chat; hidden work files are moved there. Whether real Codex's sandbox writes there is not yet checked (Task 1.7.6.1). |
| Review of the guest's work | Rules written, not enforced | Enforcement comes with verdicts and evidence (Checkpoint 2.6); the reviewer and the master gate in Checkpoint 1.5. |
| Speed | Measured, not improved | Second run: Codex worked 189 of 207 minutes, about 68% model time at max thinking. Checkpoint 1.8. |
| Thinking level | Not set | Each agent runs at the owner's own setting; the turn record stores it as empty. Phase 1.8.1. |
| Picking a chat up from a new session | Missing | Checkpoint 1.2. A new chat that points at the job's brief works meanwhile. |
| Asking the owner | Missing | Only fixed cards. Checkpoint 2.4. |
| The board | Not useful | Shows setup, not status. Checkpoint 3.3. |
| Image preview | Basic | A click opens the file outside the app. Checkpoint 1.3. |
| Marks and fixes | Missing | Checkpoint 1.4. |
| Artifacts | Missing | Version 5. |
| Name and place | Pulse chat, inside Pulse | Renamed Imp Majlis by the owner; the code keeps the old names until Checkpoint 2.1. |
| Tests | Pass | 0.12.0: Core 371, Processing 182, Windows 203 of 204 (the one failure is the known screen-recording test, `docs/TESTING.md`). Opt-in live tests with real agents are separate. |

## Known Gaps

- 17 of the 18 approved film frames haven't been swept with `look` yet; `kfA` still shows the flat dusk picture at the top right. That belongs to the film, and is the next image session's first job.
- 1.7 was checked with stand-in agents. A live run with real Codex is still needed to confirm its `item.started` lines and that its sandbox writes to the work folder.
- A refused delete in the guest's steps is not noticed yet (Task 1.7.6.2).
- `diff` compares a picture of another size after scaling it, so a one-pixel change in width shows up as change everywhere. It says so in its report.
- The MCP server answers with text and paths, not pictures, so a director still has to open the files it is given.
- Codex's session id is guessed from environment variables (Task 0.5.1.9).
- The whole chat file is rewritten on every save (Task 0.5.1.10).
- Measured on 2026-11-19: Codex's kf08 "fix the arm only" edit changed 11% of the picture outside the arm. Checkpoint 1.8's scope measure is meant to catch this.

## Next Step

Checkpoint 1.8 can start once the owner answers Tasks 0.5.2.3 and 0.5.2.8, or with Phase 1.8.2 (the scope measure and the paste), which needs neither. Research Task 0.5.1.13 should run before Task 1.8.1.4.
