---
type: seed
project: "[[projects/ideas/Amir_Lab/README|Amir Lap]]"
tags:
  - project/amir-lap
  - feature/pulse-notes
  - document/seed
created: 2026-11-21
updated: 2026-11-21
status: active
aliases:
  - Pulse Notes Seed
related:
  - "[[projects/ideas/Amir_Lab/docs/pulse-notes/logic|Pulse Notes Logic]]"
  - "[[projects/ideas/Amir_Lab/docs/pulse-notes/Roadmap|Pulse Notes Roadmap]]"
  - "[[projects/ideas/Amir_Lab/sead_idea|Amir Lap Seed]]"
---

# Pulse Notes — Idea Seed

**File:** idea-seed-pulse-notes.md
**Document version:** 1.0
**Created:** 21 November 2026
**Status:** The canonical idea for this feature. Nothing of it is built yet.
**Working name:** Pulse Notes
**Companion files:** [pulse-notes-design.html](pulse-notes-design.html) (how it looks and moves), [logic.md](logic.md) (how it works and how to build it), [Roadmap.md](Roadmap.md) (the order of work)

> Read this file first, then open the design file in a browser, then read the logic file. This file says **what** we are building and **why**. The logic file says **how**.

## 1. Purpose and authority

This document keeps the owner's idea and decisions for Pulse Notes in one place, so the work stays aligned with what the owner asked for. Use it as the stable reference when you plan, build, test or propose changes.

| Label | Meaning |
|---|---|
| **Owner decision** | An explicit instruction from the owner. It governs the feature. |
| **Core requirement** | A quality the feature must have, whatever the details. |
| **Future candidate** | An idea kept for later. Not part of the first version. |

Later instructions from the owner take precedence over this seed. Convenience while building must not quietly change a decision here. If something here turns out to be impossible or a bad idea, say so in your pull request and ask; don't work around it silently.

## 2. The idea in one paragraph

Amir Lap's Pulse dock already has a **Note** tile that opens one small text note. Pulse Notes turns that tile into a daily companion that writes into the owner's own markdown notes (an Obsidian vault). Every work morning Pulse helps the owner write **today's tasks**: it first offers what was left undone last week, then lets them add today's own tasks, and ticks them off through the day with the finish time stamped automatically. It also keeps a short **daily log** (sleep, fasting, steps, food, screen time) through a small form with a time wheel instead of free typing. Everything is saved straight into the existing markdown files, newest entry on top, in the owner's own format, so the notes still read naturally in Obsidian. Pulse **nudges** the owner, kindly but persistently, until the day's notes are written. It also offers **free notes**: a place to dump a thought and send it to the right folder.

## 3. Why we are building it

The owner kept two daily notes by hand in Obsidian, and both stopped. The owner gave three reasons:

1. Obsidian could no longer load the vault, because it held too many files. This has since been fixed.
2. **Forgetting.** The owner opens the laptop meaning to log, starts a task, and suddenly it is the last hour of work. Nothing reminds them.
3. **Friction.** Entries were often incomplete, because typing times and details by hand is fiddly and easy to skip.

So the feature succeeds only if it **removes the typing** (dates, times, layout) and **reminds persistently** without becoming noise. A prettier editor would not fix it.

## 4. Who it is for

- **First, the owner:** works on the laptop Sunday to Thursday, keeps notes in an Obsidian vault, and writes in English and Arabic.
- **Then anyone with a folder of markdown files.** Obsidian is not required. Without it, the same feature works on plain `.md` files in a folder the user picks, and "Open in Obsidian" becomes "Open file".

## 5. What it is: three kinds of notes

| Kind | What it is | Example |
|---|---|---|
| **Template note** | A note with a fixed shape that the user returns to every day. Pulse opens it as a small form for **one day only**, and writes a new dated entry at the top of the file. | *Daily tasks*, *Daily log* |
| **Normal note** | An ordinary file. Pulse opens it as it is, and can add a line to its top. | *To research* (a checklist of things to look up) |
| **Free note** | A scratch note for dumping a thought. When ready, it is sent to a folder as a new file, or added to an existing note. | "An idea for a weekly look-back…" |

## 6. Owner decisions

### 6.1 The files are the truth (Owner decision)

- Notes are saved straight into the user's own markdown files, in the format the owner already writes by hand. Pulse never invents a new format or a private database for the notes.
- New entries go **at the top** of the file, under its header. Scrolling down the file is going back in time.
- The user also edits these files by hand in Obsidian. Pulse must never damage, reorder or "tidy" lines it didn't change.

### 6.2 Focus: one day at a time (Owner decision)

- The Pulse window for a template note shows **only today's entry**. There is no history inside Pulse.
- To see last week, the user clicks **Open in Obsidian**, which opens the file itself. Without Obsidian the button says **Open file** and opens the `.md` file.

### 6.3 Daily tasks (Owner decision)

1. When the day's tasks are opened for the first time, a small window comes first: **"Before today"**.
   - It lists the tasks **not done on the last work day**.
   - Under them, folded, it lists **the earlier tasks of this week** that were not done.
   - **Nothing is ticked for you.** The user ticks what to bring to today.
2. After the user confirms:
   - a brought task is marked **moved** in its old entry, and starts again today;
   - a task the user didn't pick is marked **dropped**.
3. Then the day's note opens.
   - The user adds their own tasks, without ever typing the date: Pulse writes the date and the start time itself.
   - Ticking a task writes the **finish time** next to it, the way the owner already does by hand.
4. **The finish time can be changed.** The user may tick late, so clicking the time lets them set when they really finished. This was asked for in the design review.

### 6.4 Daily log (Owner decision)

- The log has five fields, in the order of the owner's existing template: fasting, sleep, walk (steps), food, screen time.
- **Each field knows which day it is about:**
  - sleep is **last night**, with an optional second sleep;
  - steps and screen time are **yesterday's**, read from the phone;
  - fasting and food are **today's**.
- **Times are picked from a time wheel, or typed.** It must be quicker and more pleasant than typing numbers.
- The morning part (sleep, steps, screen time) is asked in the morning. The end-of-day part (fasting, food) is asked near the end of the work day.

### 6.5 Normal notes stay normal (Owner decision)

*To research* is not a daily note. It opens as it is, and Pulse only offers a quick "add a line to the top".

### 6.6 Free notes (Owner decision)

A free note is a place to dump anything. **Send to…** then either:
- saves it as a new file in a chosen folder, or
- adds it to an existing note.

### 6.7 Nudges (Owner decision)

- Reminders appear on the **laptop**, as Windows notifications plus Pulse's own signals (the dock's glow and a small card). The phone may come later.
- They must be **smart and persistent**, not "ring once at 8:00":
  - If the owner arrives late, the nudge still comes, counted from when they arrive.
  - If the notes are still not written later on, it asks again, and keeps asking until they are done.
  - It waits for a natural break instead of interrupting work. It never piles up while the owner is away.
  - It stops the moment the note is done, including when it was written in Obsidian.
- Near the end of the work day, **Close the day** asks the owner to tick what they did and fill the end-of-day log.

### 6.8 Works without Obsidian (Owner decision)

It is all markdown, so a user without Obsidian picks a folder and gets the same feature.

### 6.9 Look (Owner decision)

- It uses Amir Lap's glass style exactly as it is today (version 0.9.1): glass frames, cards for text, the blue accent, light and dark, English and Arabic.
- Don't change how glassy or see-through the app is. The owner looked at a glassier version and decided to keep today's look.

### 6.10 Order (Owner decision, 21 November 2026)

Pulse Notes is built **before** Imp Majlis's next checkpoint ("Majlis 1.7, Every turn on the record", a different plan with its own numbers), as a thin first slice that the owner uses daily. The rest follows in the order of the Pulse Notes [roadmap](Roadmap.md).

## 7. Core requirements

- **Never lose or damage the user's writing.** A file the user is editing in Obsidian at the same moment must not lose an edit. Untouched lines stay byte-for-byte the same.
- **Local only.** No network, no accounts, no analytics. Amir Lap's architecture tests forbid networking in the product.
- **English and Arabic, light and dark.** Every window works in all four combinations and survives a theme or language switch while open.
- **Dates are always Gregorian and use Western digits**, as in `21/11/2026 8:42 AM`, whatever the app's language. An Arabic Windows setting must not produce Hijri dates in the file.
- **Never steal focus.** A nudge never takes the keyboard away from what the user is typing.
- **Quiet when it should be:** away from the laptop, full screen or presenting, days off, Do Not Disturb.

## 8. Future candidates (not in the first version)

- Reminders on the phone (possibly through the owner's own planning app).
- A weekly look-back: tasks finished and average sleep, every Sunday.
- Filling fields automatically (for example, screen time), where that can be done honestly.
- Editing or deleting a task's text inside Pulse. In version 1 that happens in Obsidian.
- One-file-per-day notes (Obsidian "daily notes") as another kind of template.

## 9. How we will know it works

- The owner fills tasks and the log on **five work days in a row** without forcing it.
- No edit is ever lost while a file is open in both Obsidian and Pulse.
- The owner says the nudges help and don't nag.
- An entry written by Pulse looks exactly like one the owner would have written by hand.
