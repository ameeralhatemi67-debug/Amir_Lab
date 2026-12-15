using Toolbox.Core.Pulse.Notes;

namespace Toolbox.Core.Tests;

/// <summary>Pulse Notes' nudges (logic §8.3), rule by rule, on a made-up clock and made-up signals.</summary>
public class NudgePlannerTests
{
    // Sunday 22 November 2026 is a work day; Friday 27th is not.
    private static readonly DateOnly Sunday = new(2026, 11, 22);

    private sealed class Signals : INudgeSignals
    {
        public DateTime Now { get; set; }
        public DateTime LastInput { get; set; }
        public TimeSpan SinceLastInput => Now - LastInput;
        public bool Busy { get; set; }
        public DateTime? LastUnlockOrResume { get; set; }
        public HashSet<string> InUse { get; } = [];
        public bool NoteInUse(string templateId) => InUse.Contains(templateId);
    }

    /// <summary>A day played out in 5-second ticks.</summary>
    private sealed class Day
    {
        public Signals S { get; } = new();
        public NudgePlanner Planner { get; }
        public NudgeRule Rule { get; } = new();
        public List<(DateTime At, NudgeAction Action)> Log { get; } = [];
        public bool TasksDone { get; set; }
        public bool MorningDone { get; set; }
        public bool EveningDone { get; set; }
        public int OpenTasks { get; set; } = 3;
        public bool WithLog { get; set; } = true;

        public Day(DateOnly date, int hour, int minute)
        {
            Planner = new NudgePlanner(() => Rule);
            S.Now = date.ToDateTime(new TimeOnly(hour, minute));
            S.LastInput = S.Now.AddHours(-10); // away overnight
        }

        public IReadOnlyList<NotePartState> Parts()
        {
            var list = new List<NotePartState> { new(NudgeParts.Tasks, TasksDone, OpenTasks) };
            if (WithLog)
            {
                list.Add(new(NudgeParts.Morning, MorningDone));
                list.Add(new(NudgeParts.Evening, EveningDone));
            }
            return list;
        }

        public void Tick()
        {
            foreach (var a in Planner.Tick(S, Parts())) Log.Add((S.Now, a));
        }

        /// <summary>Time passes; <paramref name="typing"/> says whether the user gives input at each moment.</summary>
        public void Run(TimeSpan length, Func<DateTime, bool> typing)
        {
            var end = S.Now + length;
            while (S.Now < end)
            {
                S.Now = S.Now.AddSeconds(5);
                if (typing(S.Now)) S.LastInput = S.Now;
                Tick();
            }
        }

        public void RunUntil(int hour, int minute, Func<DateTime, bool> typing) =>
            Run(S.Now.Date.AddHours(hour).AddMinutes(minute) - S.Now, typing);

        public void Unlock()
        {
            S.LastUnlockOrResume = S.Now;
            S.LastInput = S.Now;
            Tick();
        }

        public List<(DateTime At, NudgeAction Action)> Shown => Log.Where(l => l.Action.Kind != NudgeKind.Clear).ToList();
    }

    /// <summary>Types for 50 seconds of every minute: a pause of 10 s never counts, but the minute's end does after 15 s.</summary>
    private static bool Working(DateTime t) => t.Second < 45;

    private static bool NonStop(DateTime _) => true;

    private static DateTime At(int h, int m, int s = 0) => Sunday.ToDateTime(new TimeOnly(h, m, s));

    [Fact]
    public void R1_nothing_on_a_day_off()
    {
        var day = new Day(new DateOnly(2026, 11, 27), 7, 30);
        day.Unlock();
        day.RunUntil(18, 0, Working);
        Assert.Empty(day.Shown);
    }

    [Fact]
    public void R2_R3_a_late_arrival_gets_the_first_nudge_at_a_pause_3_minutes_in()
    {
        var day = new Day(Sunday, 7, 0);
        day.RunUntil(9, 4, _ => false); // not here
        Assert.Empty(day.Shown);
        day.Unlock();
        day.RunUntil(9, 6, NonStop);
        day.RunUntil(9, 8, _ => false); // a pause from 9:06
        var first = day.Shown.First();
        Assert.Equal(NudgeKind.Toast, first.Action.Kind);
        Assert.Equal([NudgeParts.Tasks, NudgeParts.Morning], first.Action.Parts); // R8: one nudge for both
        Assert.Equal(1, first.Action.Rung);
        Assert.InRange(first.At, At(9, 7), At(9, 7, 5));
    }

    [Fact]
    public void R3_never_mid_keystroke()
    {
        var day = new Day(Sunday, 9, 4);
        day.Unlock();
        day.RunUntil(9, 12, NonStop);
        Assert.Empty(day.Shown);
        day.Run(TimeSpan.FromSeconds(20), _ => false);
        Assert.InRange(day.Shown.Single().At, At(9, 12, 15), At(9, 12, 20));
    }

    [Fact]
    public void R2_no_pile_up_after_time_away()
    {
        var day = new Day(Sunday, 9, 4);
        day.Unlock();
        day.RunUntil(9, 10, Working);
        Assert.Single(day.Shown); // 9:07
        day.RunUntil(11, 0, _ => false); // away 9:10 to 11:00: nothing fires, no time counts
        Assert.Single(day.Shown);
        day.S.LastInput = day.S.Now;
        day.RunUntil(11, 50, Working); // back: only 3 active minutes so far, so the break alone doesn't fire
        Assert.Single(day.Shown);
        day.RunUntil(12, 30, Working);
        Assert.Equal(2, day.Shown.Count); // one nudge after an hour of real work, not a stack
        Assert.True(day.Shown[1].At >= At(11, 55));
    }

    [Fact]
    public void R4_R5_R7_later_nudges_at_a_break_or_after_an_hour_alternating_until_the_work_end()
    {
        var day = new Day(Sunday, 9, 4);
        day.Unlock();
        day.RunUntil(9, 46, Working);
        Assert.Single(day.Shown); // 9:07
        day.RunUntil(9, 52, _ => false); // a 6-minute break
        day.S.LastInput = day.S.Now;
        day.Run(TimeSpan.FromSeconds(10), NonStop);
        Assert.Equal(2, day.Shown.Count);
        Assert.Equal(NudgeKind.Glow, day.Shown[1].Action.Kind);
        Assert.InRange(day.Shown[1].At, At(9, 52), At(9, 52, 10));
        day.RunUntil(12, 0, Working);
        Assert.Equal(NudgeKind.Toast, day.Shown[2].Action.Kind);
        Assert.InRange(day.Shown[2].At, At(10, 52), At(10, 54));
        Assert.Equal(3, day.Shown[2].Action.Rung);
        day.TasksDone = true; day.MorningDone = true; day.EveningDone = true; day.OpenTasks = 0;
        day.RunUntil(18, 0, Working);
        Assert.Equal(4, day.Shown.Count); // the 11:5x glow, then done
    }

    [Fact]
    public void R7_without_end_until_the_work_end_then_nothing()
    {
        var day = new Day(Sunday, 8, 0);
        day.Rule.CloseTheDay = false;
        day.Unlock();
        day.RunUntil(20, 0, Working);
        var times = day.Shown.Select(s => s.At).ToList();
        Assert.InRange(times.Count, 8, 10); // about every hour from 8:03 to 5:00 PM
        Assert.All(times, t => Assert.True(t < At(17, 0)));
        Assert.All(day.Shown.Zip(day.Shown.Skip(1)), p => Assert.NotEqual(p.First.Action.Kind, p.Second.Action.Kind));
    }

    [Fact]
    public void R6_busy_holds_and_it_fires_after()
    {
        var day = new Day(Sunday, 10, 0);
        day.Unlock();
        day.S.Busy = true;
        day.RunUntil(10, 40, Working);
        Assert.Empty(day.Shown);
        day.S.Busy = false;
        day.RunUntil(10, 42, Working);
        Assert.Single(day.Shown);
        Assert.True(day.Shown[0].At >= At(10, 40));
    }

    [Fact]
    public void R9_a_note_in_use_holds_but_a_forgotten_window_does_not()
    {
        var day = new Day(Sunday, 9, 0);
        day.WithLog = false;
        day.Unlock();
        day.S.InUse.Add(NoteTemplate.TasksId);
        day.RunUntil(9, 10, Working);
        Assert.Empty(day.Shown);
        day.S.InUse.Clear(); // untouched for 10 minutes: the window no longer counts as in use
        day.RunUntil(9, 12, Working);
        Assert.Single(day.Shown);
    }

    [Fact]
    public void R10_done_in_Obsidian_stops_it_and_clears_the_notification()
    {
        var day = new Day(Sunday, 9, 4);
        day.Unlock();
        day.RunUntil(10, 0, Working);
        Assert.Single(day.Shown);
        day.TasksDone = true;
        day.MorningDone = true;
        day.Run(TimeSpan.FromSeconds(5), Working);
        var clear = day.Log.Single(l => l.Action.Kind == NudgeKind.Clear);
        Assert.Equal([NudgeParts.Tasks, NudgeParts.Morning], clear.Action.Parts);
        day.RunUntil(16, 0, Working);
        Assert.Single(day.Shown);
    }

    [Fact]
    public void R11_snooze_restarts_the_count_and_not_today_turns_it_off()
    {
        var day = new Day(Sunday, 9, 4);
        day.Unlock();
        day.RunUntil(9, 8, Working);
        var first = day.Shown.Single();
        day.Planner.Snooze(first.Action.Parts, TimeSpan.FromMinutes(30), first.At);
        day.RunUntil(9, 40, Working);
        Assert.Equal(2, day.Shown.Count);
        Assert.True(day.Shown[1].At >= first.At.AddMinutes(30));
        day.Planner.NotToday(day.Shown[1].Action.Parts, day.S.Now);
        day.RunUntil(16, 0, Working);
        Assert.Equal(2, day.Shown.Count);
    }

    [Fact]
    public void R12_close_the_day_at_4_15_repeating_every_20_active_minutes()
    {
        var day = new Day(Sunday, 15, 50);
        day.TasksDone = true;
        day.MorningDone = true;
        day.Unlock();
        day.RunUntil(18, 0, Working);
        var close = day.Shown.Where(s => s.Action.Kind == NudgeKind.CloseTheDay).ToList();
        Assert.Equal(3, close.Count); // ~4:15, ~4:35, ~4:55
        Assert.InRange(close[0].At, At(16, 15), At(16, 16));
        Assert.All(close, c => Assert.True(c.At < At(17, 0)));
        // All ticked and the evening log filled: no Close the day.
        var done = new Day(Sunday, 16, 0) { TasksDone = true, MorningDone = true, EveningDone = true, OpenTasks = 0 };
        done.Unlock();
        done.RunUntil(17, 0, Working);
        Assert.Empty(done.Shown);
    }

    [Fact]
    public void R13_quiet_hours_and_nudges_off_show_nothing()
    {
        var day = new Day(Sunday, 9, 0);
        day.Rule.QuietFrom = "08:30";
        day.Rule.QuietTo = "12:00";
        day.Unlock();
        day.RunUntil(11, 59, Working);
        Assert.Empty(day.Shown);
        var off = new Day(Sunday, 9, 0);
        off.Rule.Enabled = false;
        off.Unlock();
        off.RunUntil(17, 0, Working);
        Assert.Empty(off.Shown);
    }

    [Fact]
    public void The_days_state_survives_a_restart()
    {
        var day = new Day(Sunday, 9, 4);
        day.Unlock();
        day.RunUntil(9, 10, Working);
        Assert.Single(day.Shown);
        var json = System.Text.Json.JsonSerializer.Serialize(day.Planner.State);
        var again = new NudgePlanner(() => day.Rule, System.Text.Json.JsonSerializer.Deserialize<NudgeDay>(json));
        var s = day.S;
        var actions = new List<NudgeAction>();
        for (int i = 0; i < 120; i++)
        {
            s.Now = s.Now.AddSeconds(5);
            if (Working(s.Now)) s.LastInput = s.Now;
            actions.AddRange(again.Tick(s, day.Parts()));
        }
        Assert.DoesNotContain(actions, a => a.Kind != NudgeKind.Clear); // no new nudge straight after the restart
        Assert.Equal(1, again.State.Rung);
    }
}
