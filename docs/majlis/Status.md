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
current_checkpoint: "1.7"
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

**Current checkpoint:** Checkpoint 1.7 (Every turn on the record), **shipped as Imp Lab 0.12.0 on 2026-12-15**: merged to `main`, tagged `v0.12.0`, released on GitHub as the latest release (the website's download link serves it), installed on this PC, and setup run again (both agents have the updated `pulse-group-chat` skill; their MCP entries already pointed at the installed `ftb.exe`). Every agent reply now carries a turn record: when it was asked, started and finished; the files the agent's own evidence names and that really changed, apart from files that changed around it (with the other chat when known); claims that didn't happen; work files; tokens; and, while it runs, what it is doing. A cancelled wait loses nothing, a rule changed mid-chat reaches the guest on its next turn, and every request gets an answer. Checked: Core 371/371 (12 new in `MajlisRecordTests`), Processing 182/182, Windows 203/204 (the chat window draws the new times and "not by" list in all four looks; the one failure is the known screen-recording test, `docs/TESTING.md`); the release zip passed `tools/test-package.ps1`; the installed `ftb mcp` lists the chats through the new Pulse, older chats included. Details in [[projects/ideas/Amir_Lab/docs/majlis/progress|Progress]].

**Before it:** Checkpoint 1.1 (Look before you approve), **installed as Amir Lap 0.9.1** on 2026-11-19 (commits `c7ba1e3` and `1981ec2`, pushed to GitHub). The owner's try and the sweep of the other 17 film frames remain. On 2026-11-19 the owner put image jobs first, because he is going back to the promo film's pictures; the plan was reordered for it (see [[projects/ideas/Amir_Lab/docs/majlis/progress|Progress]]).

**2026-12-15, before 1.7:** nothing in Imp Majlis had changed since 0.9.1. Imp Lab 0.10.0 (3 Dec, File Holder, resize v2) and 0.11.0 (15 Dec, Pulse Notes) carry it as it is, and 0.11.0 is the first release since 0.8.0 on GitHub's download link. The release numbers 0.9.2 and 0.9.3 proposed below for Checkpoints 1.7 and 1.8 are taken by time: they would now ship as 0.12.0 or later (Task 0.5.2.1).

**Added 2026-11-19, after the second real run** (chat `7f98fa1a76cc`, the film's v6 sheets and frames): the director found five bugs, and the logs showed where the time goes. At the owner's word (fix the overall problem, not the one case), they became two general checkpoints that run next, before Checkpoint 1.2: **1.7 Every turn on the record** and **1.8 Faster turns, sharper looks**. This changes the order of Version 1. Nothing of them is built yet.

What 0.9.1 has:
- **The blank window is fixed.** Switching theme or language with a chat open keeps the window working. A test switches four times with a chat selected; it fails without the fix.
- **`look` and `diff`** (`ftb chat look|diff`, MCP `pulse_look|pulse_diff`), working without Amir Lap running. On the real frames, `look` shows the flat dusk picture in `kfA` plainly (part C1), and `diff` found that `kf02-doorway-v3` is one pixel narrower than v2.
- **The skill's review rules:** hunt for faults with an image checklist, open every part, measure every edit, write "Checked / Found" before approving, never hand checking back to the owner, re-check every earlier picture when the owner finds a fault, keep one "Hard rules" section, don't repeat the owner's requests, and sweep approved pictures first when a job is picked up again.
- **The guest's rules:** say "I can't" before using another method, never save over a version, change only the part asked for, and end each delivery with Made from / Changed / Size / Known weaknesses.
- **Replies:** a sequence of pictures is one line with its count; long lists say what they leave out; a picture saved over an earlier version is flagged; the window shows the first 24 pictures and counts the rest.
- **The installer** closes the copies of `ftb.exe` that Claude Code and Codex keep running, which would otherwise make the update fail.
- **Checked:** all three test projects pass (225, 144 and 160 tests; 529 in all).

**System state:** Amir Lap 0.9.1 is installed and running; Pulse answers. Setup ran again: both agents have the new `pulse-group-chat` skill (with the Reviewing section), Codex's `pulse` MCP entry was re-added, and Claude Code's entry (unchanged, same `ftb.exe`) reports connected. The installed MCP server lists `pulse_look` and `pulse_diff`, and both answered on the real frames. Sessions that were open during the install lost their chat tools until reconnected (`/mcp`) or restarted.

This file reports the present only. Planned work lives in [[projects/ideas/Amir_Lab/docs/majlis/Roadmap|Roadmap]], and finished work in [[projects/ideas/Amir_Lab/docs/majlis/progress|Progress]].

> [!note] Waiting on the owner
> - **The owner's try of 1.7** (Task 1.7.7.4): a real job while another session works in the same folder. Sessions open before the install need `/mcp` (or a restart) to get the chat tools back.
> - **Task 0.5.2.9** is now the one decision 1.7 waits on: empty a chat's work folder when it closes? For now it is kept until the chat is deleted.
> - **The owner's try** (Task 1.1.6.5): switch theme with a chat open, and run the next image job from a **new** session (sessions open before the install need `/mcp` to get the chat tools back). The second real run used 0.9.1's `look` and `diff` throughout; the theme switch hasn't been reported.
> - Task 0.5.2.1: how release numbers fit with Imp Studio. 0.9.1 was used for this checkpoint, as proposed; 0.9.2 and 0.9.3 are proposed for Checkpoints 1.7 and 1.8.
> - Tasks 0.5.2.8 (may the director choose the thinking level per request?) and 0.5.2.9 (the work folder when a chat closes).
> - The roadmap as a whole (Task 0.4.2.4), now with Checkpoints 1.7 and 1.8.

## Current Objective

> [!important] Current Objective
> Checkpoint 1.7 (Every turn on the record): one record per turn, for every agent and every kind of job, with who changed which file (from evidence), when it started and finished, what a running turn is doing, delivery that a cancelled wait can't break, a rules version, and a work folder for the guest. Then Checkpoint 1.8 (thinking level per chat and per request, Imp Majlis doing the paste-back and the measuring, sharper looks, several chats at once), then Checkpoint 1.2. The film work goes on with 0.9.1 meanwhile.

## Current State

| Area | State | Note |
|---|---|---|
| The room | Working | Claude and Codex in one chat, @ hand-offs, hop limit, approval cards (0.7.0). The owner hasn't tried a chat run from the Pulse window yet. |
| Directed chats | Working | A Claude or Codex session directs through the CLI, MCP or skill; the owner allows each chat (0.9.0). |
| Window after a theme or language switch | Fixed in 0.9.1 (installed; the owner's try pending) | `ChatWindow.Rebuild()` lets go of the parts it reuses; the theme event calls each window on its own. |
| Looking at pictures | Installed in 0.9.1 | `look` (whole with a grid, six parts at full size) and `diff` (size, change outside a box, heat map). Paths only; pictures inside MCP results wait for research (Checkpoint 1.6). |
| Review of the guest's work | Rules written, not enforced | The skill's review rules and checklist (0.9.1). Enforcement comes with verdicts and evidence (Checkpoint 2.6); the fresh-eyes reviewer and the master gate in Checkpoint 1.5. |
| The guest's honesty | Rules written | Every agent is told to say "I can't" first, never save over a version, and add the delivery footer (0.9.1). |
| Picture lists in replies | Installed in 0.9.1 | Sequences collapsed, nothing cut silently, saved-over versions flagged. |
| Who made a file | Wrong | Any picture changed anywhere in the folder during a turn is credited to the guest, other sessions' too (second run: nine files in five replies, and a saved-over warning about another session's file). Hidden work files count as pictures. Planned in Phase 1.7.2. |
| Turn times | Wrong | A reply is stamped when the turn starts and never gets a finish time, so it shows the same second as its request. The director's own times are right. Planned in Phase 1.7.3. |
| A turn that is running | Silent | `wait` says only "Nothing new yet"; Imp Majlis saw none of the 30 pictures Codex generated in the second run. Planned in Phase 1.7.4. |
| The guest's work files | Left among the outputs | There is no work folder, and Codex's sandbox refused to delete them. Planned in Phase 1.7.6. |
| Speed | Measured | In the second run Codex worked 189 of 207 minutes: about 68% model time (thinking at max, writing its own paste-and-check scripts), 20% running them, 12% generating pictures. The director answered within a minute. Planned in Checkpoint 1.8. |
| Picking a chat up from a new session | Missing | A new session can't direct a chat another session opened; the three film chats are tied to the old session. Planned in Checkpoint 1.2. Until then, a new chat that points at `keyframes/BRIEF.md` works. |
| A record of time away | Weak | A copy that carries on leaves no record, apart from the chat itself. Planned in Checkpoint 1.2. |
| Asking the owner | Missing | Only fixed cards. Planned in Checkpoint 2.4. |
| Thinking level | Not set | Each agent runs at the owner's own setting (Codex at max; every turn of the second run was at max). Planned in Phase 1.8.1, per chat and per request (moved forward from Phase 2.2.1 on 2026-11-19). |
| The board | Not useful | Shows setup, not status. Planned in Checkpoint 3.3. |
| Image preview | Basic | A click opens the file outside the app. Planned in Checkpoint 1.3. |
| Marks and fixes | Missing | Planned in Checkpoint 1.4. |
| Artifacts | Missing | Planned in Version 5. |
| Name and place | Pulse chat, inside Pulse | Renamed Imp Majlis by the owner; the code keeps the old names until Checkpoint 2.1. |
| Tests | Pass | 529 tests in the three projects, plus opt-in live tests with real agents. |

## Known Gaps

- 17 of the 18 approved film frames haven't been swept with `look` yet; `kfA` still shows the flat dusk picture at the top right. That belongs to the film, and is the next image session's first job.
- An MCP tool call that fails with an unexpected kind of error gets no answer at all (the server only turns a few kinds of error into an answer). Not seen in use; now Task 1.7.5.3.
- A cancelled or abandoned `wait` can still mark a reply as given to the director, so the next wait says "Nothing new yet" while the reply sits unread. Found 2026-11-19 in the code, not seen in use. Task 1.7.5.1.
- The guest's rules reach Codex only on a chat's first turn, so a rule changed later doesn't reach a running chat. Task 1.7.5.2.
- The skill says picture work takes 2–4 minutes; in the second run a turn took 4 to 37. Task 1.7.7.2.
- The folder is searched for pictures on the window's thread, six levels deep, twice per turn. Task 1.7.2.5.
- Until Checkpoint 1.7 ships, two chats in one folder would credit each other's pictures.
- Measured afterwards: Codex's kf08 "fix the arm only" edit (v2 → v3) changed 11% of the picture outside the arm, mostly on the right. That edit leak went unnoticed in the session.
- `diff` compares a picture of another size after scaling it, so a one-pixel change in width shows up as change everywhere. It says so in its report.
- The MCP server answers with text and paths, not pictures, so a director still has to open the files it is given.
- Codex's session id is guessed from environment variables.
- The whole chat file is rewritten on every save.

## Next Step

Checkpoint 1.7 can start, with Phase 1.7.1 (the turn record) first, since the other phases write into it. Research Tasks 0.5.1.12 and 0.5.1.14 are needed before Phases 1.7.4 and 1.7.6. The film work goes on with 0.9.1 meanwhile: until 1.7 ships, check which pictures a reply lists, and don't run two chats in one folder.
