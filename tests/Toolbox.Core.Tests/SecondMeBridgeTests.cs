using System.Text;
using Toolbox.Core.Pulse.Notes;

namespace Toolbox.Core.Tests;

/// <summary>The Pulse Notes ↔ Second Me bridge (Second Me's docs/Pulse_Notes_Bridge.md), on a made-up vault.</summary>
public class SecondMeBridgeTests : IDisposable
{
    private static readonly DateTime At = new(2026, 12, 16, 13, 52, 10);
    private readonly string _vault = Path.Combine(Path.GetTempPath(), "second-me-" + Guid.NewGuid().ToString("N"));

    public SecondMeBridgeTests() => Directory.CreateDirectory(Path.Combine(_vault, "Second Me"));

    public void Dispose()
    {
        try { Directory.Delete(_vault, true); } catch (IOException) { }
    }

    private string Inbox => Path.Combine(_vault, "Second Me", "inbox");

    [Fact]
    public void Each_kind_writes_its_front_matter_then_the_note()
    {
        Assert.Equal("---\nsend_to: today\n---\nStretch for ten minutes before the call.\n",
            SecondMeBridge.Compose(SecondMeKind.Today, "Stretch for ten minutes before the call.\r\n"));
        Assert.Equal("---\nsend_to: project\n---\nA recipe box\n", SecondMeBridge.Compose(SecondMeKind.Project, "A recipe box"));
        Assert.Equal("---\nsend_to: feature\nproject: Imp Lab\n---\nDark tray icon\n", SecondMeBridge.Compose(SecondMeKind.Feature, "Dark tray icon", "Imp Lab"));
    }

    [Theory]
    [InlineData("  second_me ", "second_me")]
    [InlineData("Imp\nLab", "Imp Lab")]
    [InlineData("Lab #2", "Lab 2")]
    [InlineData("\"Lab\"", "Lab")]
    [InlineData("C#", "C#")]
    public void A_project_name_stays_one_plain_value(string given, string written) =>
        Assert.Equal(written, SecondMeBridge.CleanProject(given));

    [Fact]
    public void Sending_writes_one_md_file_through_a_rename_and_leaves_nothing_else()
    {
        var r = SecondMeBridge.Send(_vault, SecondMeKind.Today, "Stretch for ten minutes", null, At);
        Assert.True(r.Ok);
        Assert.Equal("2026-12-16 1352.md", r.File);
        Assert.Equal(["2026-12-16 1352.md"], Directory.GetFiles(Inbox).Select(Path.GetFileName));
        var bytes = File.ReadAllBytes(Path.Combine(Inbox, r.File!));
        Assert.False(bytes.Length >= 3 && bytes[0] == 0xEF, "no BOM");
        Assert.Equal("---\nsend_to: today\n---\nStretch for ten minutes\n", Encoding.UTF8.GetString(bytes));
    }

    [Fact]
    public void A_name_is_never_used_twice_in_any_case()
    {
        Directory.CreateDirectory(Inbox);
        File.WriteAllText(Path.Combine(Inbox, "2026-12-16 1352.MD"), "earlier");
        var r = SecondMeBridge.Send(_vault, SecondMeKind.Project, "one", null, At, name => name == "2026-12-16 1352 (2).md");
        Assert.Equal("2026-12-16 1352 (3).md", r.File);
        Assert.Equal("earlier", File.ReadAllText(Path.Combine(Inbox, "2026-12-16 1352.MD")));
        Assert.Equal("2026-12-16 1352 (2).md", SecondMeBridge.Send(_vault, SecondMeKind.Project, "two", null, At).File);
    }

    [Fact]
    public void Refuses_what_Second_Me_would_skip()
    {
        Assert.Equal("empty", SecondMeBridge.Send(_vault, SecondMeKind.Today, "  \n ", null, At).Error);
        Assert.Equal("no-project", SecondMeBridge.Send(_vault, SecondMeKind.Feature, "x", " ", At).Error);
        Assert.Equal("too-large", SecondMeBridge.Send(_vault, SecondMeKind.Today, new string('a', 64 * 1024), null, At).Error);
        Assert.False(Directory.Exists(Inbox) && Directory.EnumerateFileSystemEntries(Inbox).Any());
    }

    [Fact]
    public void Needs_the_vault_Second_Me_reads()
    {
        Assert.Equal("no-vault", SecondMeBridge.Problem(null));
        Assert.Equal("no-vault", SecondMeBridge.Problem(Path.Combine(_vault, "missing")));
        Directory.Delete(Path.Combine(_vault, "Second Me"));
        Assert.Equal("no-second-me", SecondMeBridge.Problem(_vault));
        Assert.Equal("no-second-me", SecondMeBridge.Send(_vault, SecondMeKind.Today, "x", null, At).Error);
        Assert.False(Directory.Exists(Path.Combine(_vault, "Second Me")), "Pulse doesn't make Second Me's folder");
    }

    [Fact]
    public void Reads_pulse_json_keyed_by_file_name_in_any_case()
    {
        var state = SecondMeState.Parse("""
            {
              "version": 1,
              "notes": {
                "2026-12-15 1352.md": { "item_id": 12, "state": "on today", "place": "today", "day": "2026-12-15" },
                "2026-12-15 1405.md": { "item_id": 13, "state": "filed", "place": "project", "where": "Lab" },
                "2026-12-15 1400.md": { "item_id": 14, "state": "to sort", "place": "unsorted" }
              },
              "today": { "day": "2026-12-16", "done": 1, "total": 3 },
              "sol_picks": [],
              "nudges": [
                { "id": "inbox-to-sort", "count": 2, "text": "2 notes in Second Me wait to be sorted." },
                { "id": "today-open", "count": 2, "text": "2 of today's 3 tasks still open." },
                { "id": "broken" }
              ],
              "updated": "2026-12-16T09:12:04",
              "something_new": true
            }
            """)!;
        Assert.Equal("on today", state.Note("2026-12-15 1352.md")!.State);
        Assert.Equal("Lab", state.Note("2026-12-15 1405.MD")!.Where);
        Assert.Equal("to sort", state.Note("2026-12-15 1400.md")!.State);
        Assert.Null(state.Note("2026-12-15 1500.md"));
        Assert.Equal(["inbox-to-sort", "today-open"], state.Nudges.Select(n => n.Id));
        Assert.Equal((1, 3), (state.TodayDone, state.TodayTotal));
        Assert.Equal(["Lab"], state.FiledUnder());
        Assert.Null(SecondMeState.Parse("not json"));
        Assert.Null(SecondMeState.Parse("[]"));
    }

    [Fact]
    public void The_sent_log_keeps_thirty_days_and_knows_names_in_any_case()
    {
        var path = Path.Combine(_vault, "sent.json");
        var log = new SecondMeSentLog(path);
        log.Add(new SecondMeSent { File = "2026-11-01 0900.md", Kind = "today", Preview = "old", Sent = new DateTime(2026, 11, 1, 9, 0, 0) }, new DateTime(2026, 11, 1, 9, 0, 0));
        log.Add(new SecondMeSent { File = "2026-12-16 1352.md", Kind = "feature", Project = "Lab", Preview = "new", Sent = At }, At);
        var again = new SecondMeSentLog(path);
        Assert.True(again.Has("2026-12-16 1352.MD"));
        Assert.Equal(["new"], again.Recent(At).Select(s => s.Preview));
        Assert.Equal(["Lab"], again.Projects());
    }

    // ---- nudges ----

    private sealed class Signals : INudgeSignals
    {
        public DateTime Now { get; set; }
        public DateTime LastInput { get; set; }
        public TimeSpan SinceLastInput => Now - LastInput;
        public bool Busy { get; set; }
        public DateTime? LastUnlockOrResume => null;
        public bool NoteInUse(string templateId) => false;
    }

    private static readonly SecondMeNudge ToSort = new("inbox-to-sort", 2, "2 notes in Second Me wait to be sorted.");
    private static readonly SecondMeNudge TodayOpen = new("today-open", 2, "2 of today's 3 tasks still open.");

    /// <summary>Runs 5-second ticks; the user types until <paramref name="pauseAt"/>, then rests.</summary>
    private static List<NudgeAction> Run(SecondMeNudgePlanner p, Signals s, TimeSpan length, IReadOnlyList<SecondMeNudge> nudges, bool hold = false, bool typing = false)
    {
        var log = new List<NudgeAction>();
        var end = s.Now + length;
        while (s.Now < end)
        {
            s.Now = s.Now.AddSeconds(5);
            if (typing) s.LastInput = s.Now;
            log.AddRange(p.Tick(s, nudges, hold));
        }
        return log;
    }

    private static (SecondMeNudgePlanner, Signals) Morning()
    {
        var s = new Signals { Now = new DateTime(2026, 12, 13, 9, 0, 0) }; // a Sunday, a work day
        s.LastInput = s.Now;
        return (new SecondMeNudgePlanner(() => new NudgeRule()), s);
    }

    [Fact]
    public void Nudges_at_a_pause_once_the_user_is_here_never_while_typing()
    {
        var (p, s) = Morning();
        Assert.Empty(Run(p, s, TimeSpan.FromMinutes(10), [ToSort, TodayOpen], typing: true));
        var log = Run(p, s, TimeSpan.FromSeconds(30), [ToSort, TodayOpen]);
        var a = Assert.Single(log);
        Assert.Equal(NudgeKind.Toast, a.Kind);
        Assert.Equal(["inbox-to-sort", "today-open"], a.Parts);
        Assert.Empty(Run(p, s, TimeSpan.FromMinutes(30), [ToSort, TodayOpen]));
    }

    [Fact]
    public void Snooze_and_not_today_are_per_id()
    {
        var (p, s) = Morning();
        Run(p, s, TimeSpan.FromMinutes(4), [ToSort, TodayOpen], typing: true);
        Assert.Single(Run(p, s, TimeSpan.FromSeconds(30), [ToSort, TodayOpen]));
        p.Snooze(["inbox-to-sort"], TimeSpan.FromMinutes(30), s.Now);
        p.NotToday(["today-open"], s.Now);
        Assert.Empty(Run(p, s, TimeSpan.FromMinutes(29), [ToSort, TodayOpen]));
        s.LastInput = s.Now;
        var back = Run(p, s, TimeSpan.FromMinutes(2), [ToSort, TodayOpen]);
        var a = Assert.Single(back);
        Assert.Equal(NudgeKind.Glow, a.Kind); // the second rung is the dock's glow
        Assert.Equal(["inbox-to-sort"], a.Parts);
    }

    [Fact]
    public void Clears_when_Second_Me_drops_it_and_comes_back_when_the_count_grows()
    {
        var (p, s) = Morning();
        Run(p, s, TimeSpan.FromMinutes(4), [ToSort], typing: true);
        Assert.Single(Run(p, s, TimeSpan.FromSeconds(30), [ToSort]));
        var cleared = Run(p, s, TimeSpan.FromSeconds(10), []);
        Assert.Equal(NudgeKind.Clear, Assert.Single(cleared).Kind);
        Assert.Single(Run(p, s, TimeSpan.FromSeconds(10), [ToSort])); // gone then back: shown again
        var more = ToSort with { Count = 3 };
        Assert.Empty(Run(p, s, TimeSpan.FromMinutes(50), [more], typing: true));
        Assert.Empty(Run(p, s, TimeSpan.FromSeconds(30), [more])); // grew, but not before the repeat time (60 min)
        Run(p, s, TimeSpan.FromMinutes(10), [more], typing: true);
        Assert.Single(Run(p, s, TimeSpan.FromSeconds(30), [more]));
    }

    [Fact]
    public void Waits_while_another_nudge_is_up_or_outside_the_work_day()
    {
        var (p, s) = Morning();
        Run(p, s, TimeSpan.FromMinutes(4), [ToSort], typing: true);
        Assert.Empty(Run(p, s, TimeSpan.FromMinutes(1), [ToSort], hold: true));
        Assert.Single(Run(p, s, TimeSpan.FromSeconds(10), [ToSort]));

        var friday = new Signals { Now = new DateTime(2026, 12, 18, 10, 0, 0) };
        friday.LastInput = friday.Now;
        var q = new SecondMeNudgePlanner(() => new NudgeRule());
        Run(q, friday, TimeSpan.FromMinutes(5), [ToSort], typing: true);
        Assert.Empty(Run(q, friday, TimeSpan.FromMinutes(1), [ToSort]));
    }
}
