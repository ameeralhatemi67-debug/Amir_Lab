namespace Toolbox.Core.Pulse.Notes;

/// <summary>What the planner needs to know about the user and the PC, right now.</summary>
public interface INudgeSignals
{
    /// <summary>Local time.</summary>
    DateTime Now { get; }

    /// <summary>Time since the last key or mouse input (GetLastInputInfo).</summary>
    TimeSpan SinceLastInput { get; }

    /// <summary>Full screen, presenting, a game or quiet time (SHQueryUserNotificationState).</summary>
    bool Busy { get; }

    /// <summary>The last unlock or resume from sleep.</summary>
    DateTime? LastUnlockOrResume { get; }

    /// <summary>The note's window is open and was used in the last 10 minutes.</summary>
    bool NoteInUse(string templateId);
}

/// <summary>The parts of the day's notes that are asked for.</summary>
public static class NudgeParts
{
    /// <summary>Today's tasks: done when today's entry exists and holds a task.</summary>
    public const string Tasks = "tasks";

    /// <summary>The log's morning part (sleep, steps, screen time).</summary>
    public const string Morning = "log.morning";

    /// <summary>The log's end-of-day part (fasting, food), asked with Close the day.</summary>
    public const string Evening = "log.evening";

    /// <summary>Close the day itself (its toast).</summary>
    public const string Close = "close";

    public static string TemplateOf(string part) => part == Tasks ? NoteTemplate.TasksId : NoteTemplate.LogId;
}

/// <summary>How a part stands, read from the files (so a note written in Obsidian counts).</summary>
public sealed record NotePartState(string Id, bool Done, int OpenTasks = 0)
{
    public string TemplateId => NudgeParts.TemplateOf(Id);
}

public enum NudgeKind
{
    /// <summary>A Windows notification.</summary>
    Toast,

    /// <summary>Pulse's own signal: the dock's edge breathes amber and a card asks.</summary>
    Glow,

    /// <summary>Close the day (a notification, near the end of the work day).</summary>
    CloseTheDay,

    /// <summary>The parts are done (or off): remove their notification, glow and card.</summary>
    Clear,
}

/// <summary>One thing to show (or clear), for these parts, at this rung (1, 2, 3…).</summary>
public sealed record NudgeAction(NudgeKind Kind, IReadOnlyList<string> Parts, int Rung);

/// <summary>The day's nudge state, saved in app data (never in the vault) so a restart doesn't ask again at once.</summary>
public sealed class NudgeDay
{
    public string Date { get; set; } = "";
    public DateTime? Arrived { get; set; }
    public DateTime? LastNudge { get; set; }
    public double ActiveMinutes { get; set; }
    public int Rung { get; set; }
    public DateTime? EarliestNext { get; set; }
    public DateTime? BreakAt { get; set; }
    public bool Away { get; set; }
    public DateTime? SeenUnlock { get; set; }
    public DateTime? LastTick { get; set; }
    public Dictionary<string, DateTime> Snoozed { get; set; } = [];
    public List<string> Off { get; set; } = [];
    public List<string> Shown { get; set; } = [];
    public int CloseRung { get; set; }
    public double CloseActiveMinutes { get; set; }
    public DateTime? CloseSnoozed { get; set; }
}

/// <summary>
/// When to ask for the day's notes (§8): a due window, not a ring time. It starts counting when the
/// user is actually at the laptop, fires at a pause and never mid-typing, comes back at a natural
/// break or after about an hour of real work, holds while the screen is busy, and stops the moment
/// a part is done. Time away doesn't count, so nothing piles up. All pure: the clock and the
/// signals come in, the actions go out.
/// </summary>
public sealed class NudgePlanner
{
    public static readonly TimeSpan PresentWithin = TimeSpan.FromMinutes(2);
    public static readonly TimeSpan Pause = TimeSpan.FromSeconds(15);
    public static readonly TimeSpan FirstAfter = TimeSpan.FromMinutes(3);
    public static readonly TimeSpan BreakIdle = TimeSpan.FromMinutes(5);
    public const double BreakActiveMinutes = 30;
    public const int CloseBefore = 45;
    public const double CloseRepeatMinutes = 20;

    private readonly Func<NudgeRule> _rule;

    public NudgePlanner(Func<NudgeRule> rule, NudgeDay? saved = null)
    {
        _rule = rule;
        State = saved ?? new NudgeDay();
    }

    public NudgeDay State { get; private set; }

    /// <summary>Raised when the saved state changed (to write nudges.json).</summary>
    public event Action<NudgeDay>? Changed;

    public IReadOnlyList<NudgeAction> Tick(INudgeSignals s, IReadOnlyList<NotePartState> parts)
    {
        var rule = _rule();
        var now = s.Now;
        var actions = new List<NudgeAction>();
        StartDay(now);
        var st = State;
        bool changed = false;

        // Active time: only while the user is here (input within 2 minutes).
        var idle = s.SinceLastInput;
        bool present = idle < PresentWithin;
        double elapsed = st.LastTick is { } last ? Math.Clamp((now - last).TotalMinutes, 0, 5) : 0;
        st.LastTick = now;
        if (present && elapsed > 0)
        {
            st.ActiveMinutes += elapsed;
            st.CloseActiveMinutes += elapsed;
        }

        // Natural breaks: an unlock or resume, or input coming back after 5 idle minutes.
        if (s.LastUnlockOrResume is { } u && (st.SeenUnlock is null || u > st.SeenUnlock) && DateOnly.FromDateTime(u) == DateOnly.FromDateTime(now))
        {
            st.SeenUnlock = u;
            st.BreakAt = u;
            changed = true;
        }
        if (idle >= BreakIdle) st.Away = true;
        else if (st.Away && present)
        {
            st.Away = false;
            st.BreakAt = now - idle;
            changed = true;
        }

        // Done (or off): clear what was shown for it.
        var state = parts.ToDictionary(p => p.Id);
        var cleared = st.Shown.Where(id => id == NudgeParts.Close
                ? CloseDone(state) || st.Off.Contains(NudgeParts.Close)
                : state.TryGetValue(id, out var p) && p.Done || st.Off.Contains(id))
            .ToList();
        if (cleared.Count > 0)
        {
            actions.Add(new NudgeAction(NudgeKind.Clear, cleared, 0));
            st.Shown.RemoveAll(cleared.Contains);
            changed = true;
        }

        int minute = now.Hour * 60 + now.Minute;
        bool workDay = rule.WorkDays.Contains(now.DayOfWeek);
        if (!rule.Enabled || !workDay || InQuiet(rule, minute))
        {
            Done(changed, actions);
            return actions;
        }
        int dueAfter = rule.DueAfterMinutes, ends = rule.WorkEndsMinutes;
        bool inWindow = minute >= dueAfter && minute < ends;
        if (present && inWindow && st.Arrived is null)
        {
            st.Arrived = now;
            st.EarliestNext ??= now + FirstAfter;
            changed = true;
        }
        bool pause = present && idle >= Pause;

        // Close the day, 45 minutes before the work end, while tasks are unticked or the evening log isn't done.
        if (rule.CloseTheDay && minute >= ends - CloseBefore && minute < ends && !CloseDone(state)
            && !st.Off.Contains(NudgeParts.Close) && !(st.CloseSnoozed > now) && present && !s.Busy
            && !s.NoteInUse(NoteTemplate.TasksId) && !s.NoteInUse(NoteTemplate.LogId))
        {
            bool fire = st.CloseRung == 0 ? pause : pause && st.CloseActiveMinutes >= CloseRepeatMinutes;
            if (fire)
            {
                st.CloseRung++;
                st.CloseActiveMinutes = 0;
                if (!st.Shown.Contains(NudgeParts.Close)) st.Shown.Add(NudgeParts.Close);
                actions.Add(new NudgeAction(NudgeKind.CloseTheDay, [NudgeParts.Close], st.CloseRung));
                Done(true, actions);
                return actions;
            }
        }

        // The morning parts: one nudge for everything due.
        var due = parts.Where(p => p.Id != NudgeParts.Evening && !p.Done && !st.Off.Contains(p.Id)
                && !(st.Snoozed.TryGetValue(p.Id, out var until) && until > now) && !s.NoteInUse(p.TemplateId))
            .Select(p => p.Id).ToList();
        if (inWindow && due.Count > 0 && present && !s.Busy)
        {
            bool fire;
            if (st.Rung == 0 || st.EarliestNext is not null)
                fire = st.EarliestNext is { } e && now >= e && pause;
            else if (st.BreakAt is { } b && now - b < BreakIdle && st.ActiveMinutes >= BreakActiveMinutes)
                fire = true; // just back from a break: no need to wait for a pause
            else
                fire = st.ActiveMinutes >= Math.Max(5, rule.RepeatMinutes) && pause;
            if (fire)
            {
                st.Rung++;
                st.LastNudge = now;
                st.ActiveMinutes = 0;
                st.EarliestNext = null;
                st.BreakAt = null;
                foreach (var id in due) if (!st.Shown.Contains(id)) st.Shown.Add(id);
                actions.Add(new NudgeAction(st.Rung % 2 == 1 ? NudgeKind.Toast : NudgeKind.Glow, due, st.Rung));
                changed = true;
            }
        }
        Done(changed, actions);
        return actions;
    }

    private static bool CloseDone(Dictionary<string, NotePartState> state) =>
        (!state.TryGetValue(NudgeParts.Tasks, out var t) || t.OpenTasks == 0)
        && (!state.TryGetValue(NudgeParts.Evening, out var e) || e.Done);

    private static bool InQuiet(NudgeRule rule, int minute)
    {
        if (rule.QuietFrom is null || rule.QuietTo is null) return false;
        int from = NudgeRule.Minutes(rule.QuietFrom, -1), to = NudgeRule.Minutes(rule.QuietTo, -1);
        if (from < 0 || to < 0 || from == to) return false;
        return from < to ? minute >= from && minute < to : minute >= from || minute < to;
    }

    private void StartDay(DateTime now)
    {
        var day = DateOnly.FromDateTime(now).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        if (State.Date == day) return;
        State = new NudgeDay { Date = day };
        Changed?.Invoke(State);
    }

    private void Done(bool changed, List<NudgeAction> actions)
    {
        if (changed || actions.Count > 0) Changed?.Invoke(State);
    }

    /// <summary>Snooze (30 minutes, 2 hours): the count starts again when it ends, and still waits for a pause.</summary>
    public void Snooze(IEnumerable<string> parts, TimeSpan length, DateTime now)
    {
        StartDay(now);
        var until = now + length;
        foreach (var id in parts)
        {
            if (id == NudgeParts.Close) State.CloseSnoozed = until;
            else State.Snoozed[id] = until;
        }
        State.EarliestNext = State.EarliestNext is { } e && e > until ? e : until;
        State.ActiveMinutes = 0;
        Changed?.Invoke(State);
    }

    /// <summary>Not today: the parts are off until tomorrow.</summary>
    public void NotToday(IEnumerable<string> parts, DateTime now)
    {
        StartDay(now);
        foreach (var id in parts) if (!State.Off.Contains(id)) State.Off.Add(id);
        Changed?.Invoke(State);
    }
}
