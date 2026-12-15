---
type: research
project: "[[projects/ideas/Amir_Lab/README|Amir Lap]]"
tags:
  - project/amir-lap
  - project/imp-majlis
  - document/research
created: 2026-11-19
updated: 2026-12-15
related:
  - "[[projects/ideas/Amir_Lab/docs/majlis/Roadmap|Imp Majlis Roadmap]]"
---

# Imp Majlis Research

Answers to the research questions in [[projects/ideas/Amir_Lab/docs/majlis/Roadmap|Roadmap]] Checkpoint 0.5, newest first. Each answer names its task, the date, how it was found, and what it changed.

## Baseline for Task 0.5.1.13 — where a picture turn's time goes (2026-11-19)

From chat `7f98fa1a76cc` and Codex's session log (`~/.codex/sessions/2026/11/19/rollout-…-01a1f2b8-bdf3-7101-8c89-426e2979ca2a.jsonl`), with Codex gpt-6.2-sol at max. The split is approximate: picture generation is the gap before each finished generation, commands run from a call to its output, and the rest is the model (thinking, writing scripts, looking at pictures).

| Work | Codex time |
|---|---|
| Asset sheets, new or fixed (6 turns) | 3.5 to 11.6 min |
| Interior master v1 (new) | 37.3 min |
| Interior master v2 (2 fixes), v3 (11 fixes) | 15.7 and 23.0 min |
| Exterior v1 (new), v2 and v3 (fixes) | 19.5, 10.1 and 8.7 min |
| Presenters v1 (new), v2 (fix) | 23.6 and 11.0 min |

- All 16 finished turns: 189 minutes. About 22 of them generating pictures (12%), 39 running commands (20%), and 128 model time (68%).
- The director's next request came 0.3 to 3.4 minutes after each reply (median 0.8, 17 minutes in all). Codex was working for 189 of the 207 minutes between the first and the last request.
- The director's own table ("~33 min" for interior v2, "~19 min" for presenters v2) counted its review as Codex's time, because a reply shows only when its turn started.

**What changed:** Checkpoint 1.8 (thinking level per request, Imp Majlis doing the paste-back and the measuring) and its exit bar.

## Task 0.5.1.14 — Where Codex may write and delete (2026-11-19, partly answered)

- Every guest turn in chat `7f98fa1a76cc` ran with sandbox `workspace-write`, no network, the temp folder not excluded (`exclude_tmpdir_env_var: false`) and approvals `never`. So the guest may write in the chat's folder and in the temp folder.
- Deleting its two work files failed twice: Codex refused the script ("Rejected", its rule for deleting commands with approvals off), and a plain `Remove-Item` then got "Access … is denied" from the Windows sandbox.
- `codex exec` in the Codex app 26.1111 has no `--add-dir`. Its config may take extra writable folders (`sandbox_workspace_write.writable_roots`); not yet tried.
- Claude with `acceptEdits`: not yet checked.

**What changed:** Phase 1.7.6 (a work folder, and Imp Majlis removing the guest's own work files).

## Task 0.5.1.12 — What Codex reports while it works (2026-11-19, partly answered)

- In chat `7f98fa1a76cc` Imp Majlis recorded 119 commands and 58 lines of text as steps, but none of the 30 pictures Codex generated. `AgentStreams` reads only finished items from `codex exec --json`, and no picture generation arrived as one (it would have shown as "Made a picture").
- Codex's own session log does record each generation (an `image_gen.generation` item with its prompt and saved path), and the pictures land in `~/.codex/generated_images/<session id>/`. The log is large (292 MB for this chat), so it would have to be read as it grows, never reread.
- Added 2026-12-15, from the same log: a generation starts with a `response_item` of type `custom_tool_call` whose `input` calls `tools.image_gen__imagegen(…)`, and ends with an `event_msg` `item_completed` whose item is `{"type":"Extension","kind":"image_gen.generation","savedPath":…,"failure":…,"result":<the picture in base64>}` (so one line holds a whole picture, a few megabytes), with `started_at_ms` and `completed_at_ms`. In that run a generation took about 28 s. Checkpoint 1.7's `CodexLog` reads these two lines only.
- Not yet checked live: the `item.started` lines of the installed `codex exec --json` (1.7 reads them as the open-source Codex writes them), and the longest normal silence (1.7 uses 15 minutes until this is measured).

**What changed:** Phase 1.7.4 (an activity reader that uses each agent's own log where its stream says nothing).

## Task 0.5.1.11 — Can the installer replace `ftb.exe` while `ftb mcp` runs? (2026-11-19)

**Answer: no.**
- Once `ftb chat setup --mcp` has run, Claude Code and Codex start `ftb.exe mcp` from the install folder and keep it running for as long as their session lives. On 2026-11-19 two copies were running from `%LOCALAPPDATA%\Programs\AmirLap\ftb.exe` (started 08:57 and 09:45).
- `ftb` is not a single file: a running copy holds `ftb.exe`, `ftb.dll`, the `Toolbox.*.dll` files and the native engines it loaded. Windows refuses to overwrite a file in use, so the installer's `robocopy /MIR` would fail ("Copying failed … is a file open?").
- 0.9.0 installed cleanly only because the MCP server was set up after it.

**What changed:** `tools/install.ps1` now closes copies of `ftb.exe` from the install folder (and only those), right after Amir Lap itself, and tells the owner to reconnect the chat tools in open sessions (Claude Code: `/mcp`) or start a new session (Roadmap Task 1.1.6.3).

**Checked (2026-11-19):** the real install of 0.9.1 closed the two running copies, copied the app, and Amir Lap 0.9.1 started. Claude Code reported its `pulse` server connected again afterwards.

## Task 0.5.1.8 — Thinking-level flags (2026-11-19, partly answered)

- Claude Code 2.1.321: `claude --effort <level>`, with low, medium, high, xhigh and max (from `claude --help`).
- Codex: `model_reasoning_effort` (set with `-c model_reasoning_effort="…"`), with each model's levels listed in `~/.codex/models_cache.json` (low to ultra for gpt-6.2-sol). Seen by the advisor; not yet run.
- Added 2026-11-19: `codex exec resume --help` (Codex app 26.1111) lists `-c`, so the level can go on every resumed turn. The owner's `~/.codex/config.toml` sets `model_reasoning_effort = "max"`, and every guest turn in chat `7f98fa1a76cc` ran at max. gpt-6.2-sol's levels: low, medium, high, xhigh, max and ultra.
