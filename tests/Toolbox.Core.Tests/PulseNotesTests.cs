using System.Globalization;
using System.Text;
using Toolbox.Core.Pulse.Notes;

namespace Toolbox.Core.Tests;

/// <summary>Pulse Notes' file contract (logic §3): read tolerantly, write exactly, never damage the user's writing.</summary>
public class PulseNotesTests : IDisposable
{
    private static readonly DateTime Monday = new(2026, 11, 23, 8, 50, 0);
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "pulse-notes-" + Guid.NewGuid().ToString("N"));

    public PulseNotesTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private static string Fixture(string name) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "PulseNotes", name)).Replace("\r\n", "\n");

    /// <summary>The fixture as \n, \r\n, with a BOM, and without its final line break.</summary>
    public static IEnumerable<object[]> Variants()
    {
        foreach (var name in new[] { "tasks.md", "log.md", "research.md" })
            foreach (var variant in new[] { "lf", "crlf", "bom", "nofinal" })
                yield return [name, variant];
    }

    private static byte[] Bytes(string name, string variant)
    {
        var text = Fixture(name);
        if (variant == "crlf") text = text.Replace("\n", "\r\n");
        if (variant == "nofinal") text = text.TrimEnd('\n');
        var bytes = Encoding.UTF8.GetBytes(text);
        return variant == "bom" ? [0xEF, 0xBB, 0xBF, .. bytes] : bytes;
    }

    private string Put(string name, string variant)
    {
        var path = Path.Combine(_dir, name);
        File.WriteAllBytes(path, Bytes(name, variant));
        return path;
    }

    private NoteWriter Writer(DateTime now) => new(Path.Combine(_dir, "backups"), () => now) { Wait = TimeSpan.FromMilliseconds(5) };

    [Fact]
    public void Fixtures_are_there_and_not_empty()
    {
        foreach (var name in new[] { "tasks.md", "log.md", "research.md" })
            Assert.False(string.IsNullOrWhiteSpace(Fixture(name)));
    }

    [Theory]
    [MemberData(nameof(Variants))]
    public void Every_fixture_round_trips_byte_for_byte(string name, string variant)
    {
        var bytes = Bytes(name, variant);
        var text = NoteText.Parse(bytes);
        Assert.Equal(bytes, text.ToBytes());
        Assert.Equal(bytes, text.Apply([]).ToBytes());
        Assert.Equal(variant == "bom", text.Bom);
        Assert.Equal(variant == "crlf" ? "\r\n" : "\n", text.Newline);
    }

    [Theory]
    [MemberData(nameof(Variants))]
    public void One_edit_changes_only_its_own_line(string name, string variant)
    {
        var path = Put(name, variant);
        var before = NoteText.Parse(File.ReadAllBytes(path));
        var doc = NoteDoc.Parse(before);
        int target = Enumerable.Range(0, before.Count).First(i => TaskLine.Parse(before[i]) is { Mark: TaskMark.Open } || FieldLine.Parse(before[i]) is not null && name == "log.md");
        var entry = doc.Entries.FirstOrDefault(e => target > e.DateLine && target < e.End);
        NoteEdit edit = entry is null
            ? (_, _) => [LineOp.Set(target, before[target] + " changed")]
            : (_, _) => [LineOp.Set(target, before[target] + " changed")];
        var result = Writer(Monday).Write(path, edit);
        Assert.Equal(WriteStatus.Written, result.Status);
        var after = NoteText.Parse(File.ReadAllBytes(path));
        Assert.Equal(before.Count, after.Count);
        for (int i = 0; i < before.Count; i++)
        {
            if (i == target) Assert.Equal(before[i] + " changed", after[i]);
            else Assert.Equal(before.Lines[i], after.Lines[i]);
        }
        Assert.Equal(before.Bom, after.Bom);
        // The bytes it replaced are kept outside the vault, and no temporary file is left behind.
        Assert.True(File.Exists(Path.Combine(_dir, "backups", name + ".bak")));
        Assert.Empty(Directory.GetFiles(_dir, "*.pulse-tmp"));
    }

    [Theory]
    [InlineData("21/11/2026 8:42 AM", 2026, 11, 21, 8, 42)]
    [InlineData("3/9/2026 9:07am", 2026, 9, 3, 9, 7)]
    [InlineData("14/9/2026", 2026, 9, 14, -1, -1)]
    [InlineData("16/9/2026 10:38 am", 2026, 9, 16, 10, 38)]
    [InlineData("  1/1/2027 12:05 PM ", 2027, 1, 1, 12, 5)]
    [InlineData("5/5/2026 14:10", 2026, 5, 5, 14, 10)]
    public void Reads_every_hand_written_date(string line, int y, int m, int d, int h, int min)
    {
        Assert.True(TimeText.TryParseDateLine(line, out var date, out var time));
        Assert.Equal(new DateOnly(y, m, d), date);
        if (h < 0) Assert.Null(time);
        else Assert.Equal(new TimeOnly(h, min), time);
    }

    [Theory]
    [InlineData("31/2/2026")]
    [InlineData("- [ ] 21/11/2026")]
    [InlineData("21/11/2026 something else")]
    [InlineData("21/11/26")]
    public void Rejects_what_is_not_a_date_line(string line) => Assert.False(TimeText.TryParseDateLine(line, out _, out _));

    [Fact]
    public void Writes_Gregorian_dates_with_Western_digits_under_an_Arabic_culture()
    {
        var culture = CultureInfo.CurrentCulture;
        var ui = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("ar-SA");
            CultureInfo.CurrentUICulture = new CultureInfo("ar-SA");
            Assert.Equal("21/11/2026 8:42 AM", TimeText.DateTimeLine(new DateTime(2026, 11, 21, 8, 42, 0)));
            Assert.Equal("9:30 PM", TimeText.Stamp(21 * 60 + 30));
            Assert.Equal("11:40pm", TimeText.Compact(23 * 60 + 40));
            Assert.Equal("1pm", TimeText.Short(13 * 60));
            Assert.Equal("2,450", FieldValues.FormatNumber(2450));
            var path = Put("tasks.md", "lf");
            Writer(Monday).Write(path, NoteEdits.AddTask("اختبار"));
            var lines = File.ReadAllText(path).Split('\n');
            Assert.Equal("23/11/2026 8:50 AM", lines[3]);
            Assert.Equal("- [ ] اختبار", lines[4]);
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = ui;
        }
    }

    [Theory]
    [InlineData("Fix it | 9:30 AM", 9 * 60 + 30, true)]
    [InlineData("Fix it|10:07am", 10 * 60 + 7, true)]
    [InlineData("Fix it | 11: AM", 11 * 60, true)]
    [InlineData("Fix it 10:35 Am", 10 * 60 + 35, false)]
    [InlineData("Fix it | 12:15 pm\\", 12 * 60 + 15, true)]
    public void Reads_finish_stamps_by_the_strict_pattern(string text, int minutes, bool pipe)
    {
        var stamp = TimeText.FindStamp(text);
        Assert.NotNull(stamp);
        Assert.Equal(minutes, stamp.Minutes);
        Assert.Equal(pipe, stamp.Pipe);
        Assert.Equal("Fix it", TaskLine.Parse("- [x] " + text)!.Title);
    }

    [Theory]
    [InlineData("Compare A | B 2")]
    [InlineData("Meeting at 3:00 PM about X")]
    [InlineData("Read pages | 13 to 20")]
    public void Text_that_only_looks_like_a_stamp_stays_text(string text)
    {
        Assert.Null(TimeText.FindStamp(text));
        var line = TaskLine.Parse("- [x] " + text)!;
        Assert.Equal(text, line.Title);
        Assert.Null(line.Finished);
    }

    [Fact]
    public void Ticking_unticking_and_retiming_write_the_owners_form()
    {
        var open = TaskLine.Parse("- [ ] Write [[Release notes|notes]] | v2")!;
        Assert.Equal("- [x] Write [[Release notes|notes]] | v2 | 9:30 AM", open.Ticked(9 * 60 + 30));
        var done = TaskLine.Parse(open.Ticked(9 * 60 + 30))!;
        Assert.Equal(9 * 60 + 30, done.Finished);
        Assert.Equal("- [ ] Write [[Release notes|notes]] | v2", done.Unticked());
        Assert.Equal("- [x] Write [[Release notes|notes]] | v2 | 10:05 AM", done.Retimed(10 * 60 + 5));
        // A no-pipe time is kept by an untick, and becomes the canonical stamp when the time is changed.
        var bare = TaskLine.Parse("- [x] Call the bank 10:35 Am")!;
        Assert.Equal("- [ ] Call the bank 10:35 Am", bare.Unticked());
        Assert.Equal("- [x] Call the bank | 11:00 AM", bare.Retimed(11 * 60));
        Assert.Equal("- [>] Call | moved 23/11", TaskLine.Parse("- [ ] Call")!.MovedTo(new DateOnly(2026, 11, 23)));
        Assert.Equal(TaskMark.Unknown, TaskLine.Parse("- [?] a mark nobody knows")!.Mark);
    }

    [Theory]
    [InlineData("945", null, 9 * 60 + 45)]
    [InlineData("0945", null, 9 * 60 + 45)]
    [InlineData("1140p", null, 23 * 60 + 40)]
    [InlineData("2:10p", null, 14 * 60 + 10)]
    [InlineData("930a", null, 9 * 60 + 30)]
    [InlineData("12a", null, 0)]
    [InlineData("12p", null, 12 * 60)]
    [InlineData("2359", null, 23 * 60 + 59)]
    [InlineData("1145", 21 * 60 + 30, 23 * 60 + 45)]
    [InlineData("1145", 9 * 60 + 30, 11 * 60 + 45)]
    [InlineData("9", null, 9 * 60)]
    public void Reads_typed_times(string typed, int? current, int expected) => Assert.Equal(expected, TimeText.Parse(typed, current));

    [Theory]
    [InlineData("2400")]
    [InlineData("9:75")]
    [InlineData("")]
    [InlineData("12345")]
    [InlineData("now")]
    public void Rejects_typed_times_that_are_not_times(string typed) => Assert.Null(TimeText.Parse(typed));

    [Fact]
    public void Before_today_offers_the_last_work_day_and_the_week_with_nothing_older()
    {
        var doc = NoteDoc.Parse(NoteText.Parse(Bytes("tasks.md", "lf")));
        var plan = CarryOverPlan.For(doc, new DateOnly(2026, 11, 23))!;
        Assert.Equal(new DateOnly(2026, 11, 21), plan.LastDay!.Date);
        Assert.Equal(["Write the release notes"], plan.LastDayOpen.Select(t => t.Line.Text));
        Assert.Equal(["Compare A | B 2", "Meeting at 3:00 PM about X", "مراجعة ملف التصميم", "Reply to Sara\\", "Reply to Sara\\"], plan.Earlier.Select(t => t.Line.Text));
        Assert.DoesNotContain(plan.Earlier, t => t.Line.Text == "An old open task");
        // Two identical lines in one day are two tasks.
        Assert.Equal([0, 1], plan.Earlier.Where(t => t.Line.Text.StartsWith("Reply", StringComparison.Ordinal)).Select(t => t.Key.Occurrence));
        // Today's entry exists already, or nothing is open: no window.
        Assert.Null(CarryOverPlan.For(doc, new DateOnly(2026, 11, 21)));
        Assert.Null(CarryOverPlan.For(doc, new DateOnly(2026, 12, 20)));
    }

    [Fact]
    public void Confirming_brings_drops_and_leaves_the_unopened_fold_alone_in_one_write()
    {
        var path = Put("tasks.md", "crlf");
        var doc = NoteWriter.Read(path)!;
        var plan = CarryOverPlan.For(doc, DateOnly.FromDateTime(Monday))!;
        var arabic = plan.Earlier.Single(t => t.Line.Text.StartsWith('م'));
        // Picked: the Arabic task from the fold (opened). Not picked: the rest the user saw.
        var result = Writer(Monday).Write(path, plan.Confirm([arabic.Key], earlierOpened: true));
        Assert.Equal(WriteStatus.Written, result.Status);
        var lines = File.ReadAllText(path).Split("\r\n");
        Assert.Equal(["my daily logs", "", "---", "23/11/2026 8:50 AM", "- [ ] مراجعة ملف التصميم", "---", "21/11/2026 8:42 AM"], lines[..7]);
        Assert.Contains("- [-] Write the release notes", lines);
        Assert.Contains("- [>] مراجعة ملف التصميم | moved 23/11", lines);
        Assert.Contains("- [-] Compare A | B 2", lines);
        Assert.Equal(2, lines.Count(l => l == "- [-] Reply to Sara\\"));
        Assert.Contains("- [ ] An old open task", lines); // older than 7 days: untouched

        // The fold never opened: its tasks stay as they are.
        path = Put("tasks.md", "lf");
        doc = NoteWriter.Read(path)!;
        plan = CarryOverPlan.For(doc, DateOnly.FromDateTime(Monday))!;
        Writer(Monday).Write(path, plan.Confirm([], earlierOpened: false));
        lines = File.ReadAllText(path).Split('\n');
        Assert.Equal(["23/11/2026 8:50 AM", "---"], lines[3..5]); // "Start today fresh"
        Assert.Contains("- [-] Write the release notes", lines);
        Assert.Contains("- [ ] Compare A | B 2", lines);
        Assert.Equal(2, lines.Count(l => l == "- [ ] Reply to Sara\\"));
    }

    [Fact]
    public void One_missing_target_writes_nothing()
    {
        var path = Put("tasks.md", "lf");
        var before = File.ReadAllBytes(path);
        var plan = CarryOverPlan.For(NoteWriter.Read(path)!, DateOnly.FromDateTime(Monday))!;
        var writer = Writer(Monday);
        // The user deletes a task in Obsidian between the read and the write.
        writer.BeforeWrite = p => File.WriteAllText(p, File.ReadAllText(p).Replace("- [ ] Compare A | B 2\n", ""));
        bool once = false;
        writer.BeforeWrite = p => { if (!once) { once = true; File.WriteAllText(p, File.ReadAllText(p).Replace("- [ ] Compare A | B 2\n", "")); } };
        var result = writer.Write(path, plan.Confirm(plan.LastDayOpen.Concat(plan.Earlier).Select(t => t.Key).ToList(), true));
        Assert.Equal(WriteStatus.Changed, result.Status);
        Assert.Equal(Encoding.UTF8.GetString(before).Replace("- [ ] Compare A | B 2\n", ""), File.ReadAllText(path));
    }

    [Fact]
    public void A_change_made_between_read_and_write_is_kept_and_the_edit_reapplied_by_identity()
    {
        var path = Put("tasks.md", "lf");
        var doc = NoteWriter.Read(path)!;
        var task = TaskLog.Tasks(doc, doc.EntryOn(new DateOnly(2026, 11, 21))!).Single(t => t.Line.Mark == TaskMark.Open);
        var writer = Writer(new DateTime(2026, 11, 21, 10, 0, 0));
        bool once = false;
        // Obsidian adds a line above the task just before Pulse writes.
        writer.BeforeWrite = p => { if (!once) { once = true; File.WriteAllText(p, File.ReadAllText(p).Replace("8:42 AM\n", "8:42 AM\n- [ ] Typed in Obsidian\n")); } };
        var result = writer.Write(path, NoteEdits.Tick(task.Key, 10 * 60), day: new DateOnly(2026, 11, 21));
        Assert.Equal(WriteStatus.Written, result.Status);
        var lines = File.ReadAllText(path).Split('\n');
        Assert.Equal(["21/11/2026 8:42 AM", "- [ ] Typed in Obsidian", "- [x] Fix the login form validation | 9:30 AM", "- [x] Write the release notes | 10:00 AM"], lines[3..7]);
        Assert.True(NoteWriter.StillThere(path, result.Wrote!));
    }

    [Fact]
    public void Two_identical_lines_and_two_entries_with_one_date_are_told_apart()
    {
        var text = "---\n20/11/2026 9:00 AM\n- [ ] Same\n- [ ] Same\n---\n20/11/2026 2:00 PM\n- [ ] Same\n---\n";
        var path = Path.Combine(_dir, "same.md");
        File.WriteAllText(path, text);
        var doc = NoteWriter.Read(path)!;
        Assert.Equal([0, 1], doc.Entries.Select(e => e.Occurrence));
        var second = TaskLog.Tasks(doc, doc.Entries[0])[1];
        Assert.Equal(1, second.Key.Occurrence);
        var other = TaskLog.Tasks(doc, doc.Entries[1])[0];
        var writer = Writer(new DateTime(2026, 11, 20, 15, 0, 0));
        writer.Write(path, NoteEdits.Tick(second.Key, 15 * 60));
        writer.Write(path, NoteEdits.Tick(other.Key, 15 * 60 + 5));
        Assert.Equal("---\n20/11/2026 9:00 AM\n- [ ] Same\n- [x] Same | 3:00 PM\n---\n20/11/2026 2:00 PM\n- [x] Same | 3:05 PM\n---\n", File.ReadAllText(path));
    }

    [Fact]
    public void A_window_left_open_overnight_never_writes_into_yesterday()
    {
        var path = Put("tasks.md", "lf");
        var before = File.ReadAllBytes(path);
        var doc = NoteWriter.Read(path)!;
        var task = TaskLog.Tasks(doc, doc.Entries[0]).Single(t => t.Line.Mark == TaskMark.Open);
        var result = Writer(new DateTime(2026, 11, 22, 0, 5, 0)).Write(path, NoteEdits.Tick(task.Key, 5), day: new DateOnly(2026, 11, 21));
        Assert.Equal(WriteStatus.NewDay, result.Status);
        Assert.Equal(before, File.ReadAllBytes(path));
    }

    [Fact]
    public void Adding_tasks_makes_one_entry_for_today_and_appends_after_that()
    {
        var path = Put("tasks.md", "lf");
        var writer = Writer(Monday);
        Assert.Equal(WriteStatus.Unchanged, writer.Write(path, NoteEdits.AddTask("   ")).Status);
        writer.Write(path, NoteEdits.AddTask("First"));
        writer.Write(path, NoteEdits.AddTask("Second"));
        var doc = NoteWriter.Read(path)!;
        Assert.Single(doc.Entries, e => e.Date == DateOnly.FromDateTime(Monday));
        Assert.Equal(["23/11/2026 8:50 AM", "- [ ] First", "- [ ] Second", "---", "21/11/2026 8:42 AM"], File.ReadAllText(path).Split('\n')[3..8]);
        Assert.Equal((0, 2), TaskLog.Progress(doc, DateOnly.FromDateTime(Monday)));
    }

    [Fact]
    public void A_missing_file_is_made_with_its_header()
    {
        var path = Path.Combine(_dir, "Daily tasks.md");
        var tasks = NoteTemplate.DailyTasks();
        Writer(Monday).Write(path, NoteEdits.AddTask("Hello"), tasks.FileHeader);
        Assert.Equal("Daily tasks: newest on top\n\n---\n23/11/2026 8:50 AM\n- [ ] Hello\n---\n", File.ReadAllText(path));
        var log = NoteTemplate.DailyLog();
        var logPath = Path.Combine(_dir, "Daily log.md");
        Assert.Equal(WriteStatus.Unchanged, Writer(Monday).Write(logPath, NoteEdits.SetField(log, "walk", null), log.FileHeader).Status);
        Assert.False(File.Exists(logPath)); // opening and closing the log without filling anything writes nothing
        Writer(Monday).Write(logPath, NoteEdits.SetField(log, "walk", "2,450"), log.FileHeader);
        Assert.EndsWith("the new days are always the top insertions\n\n---\n23/11/2026\n- fasting: false\n- sleep\n- walk: 2,450\n- food\n- screen Time\n---\n", File.ReadAllText(logPath));
    }

    [Fact]
    public void A_new_log_entry_has_every_key_in_order_spelled_like_the_last_entry()
    {
        var path = Put("log.md", "lf");
        var log = NoteTemplate.DailyLog();
        var sleep = FieldValues.FormatSleep([new TimeRange(23 * 60 + 40, 6 * 60 + 30), new TimeRange(14 * 60, 14 * 60 + 40)]);
        Assert.Equal("7h 30m | 11:40pm - 6:30am | 2:00pm - 2:40pm", sleep);
        var writer = Writer(Monday);
        writer.Write(path, NoteEdits.SetField(log, "sleep", sleep));
        var lines = File.ReadAllText(path).Split('\n');
        int at = Array.IndexOf(lines, "23/11/2026");
        Assert.Equal(["23/11/2026", "- Fasting: false", "- sleep: " + sleep, "- walk", "- food", "- screen Time", "---", "16/9/2026 10:38 am"], lines[at..(at + 8)]);
        // A patch keeps the key as the line spells it.
        writer.Write(path, NoteEdits.SetField(log, "FASTING", "true"));
        writer.Write(path, NoteEdits.SetField(log, "screen time", "6h 53m"));
        writer.Write(path, NoteEdits.SetField(log, "food", FieldValues.FormatMeals([new Meal("Breakfast", "eggs", 8 * 60 + 15), new Meal("Lunch", "", 13 * 60), new Meal("Dinner", "soup", 21 * 60)])));
        lines = File.ReadAllText(path).Split('\n');
        Assert.Equal(["- Fasting: true", "- sleep: " + sleep, "- walk", "- food: Breakfast = eggs ~8:15am | Dinner = soup ~9pm", "- screen Time: 6h 53m"], lines[(at + 1)..(at + 6)]);
        var doc = NoteWriter.Read(path)!;
        var (entry, filled, morning, evening) = NotesDay.LogProgress(log, doc, DateOnly.FromDateTime(Monday));
        Assert.True(entry);
        Assert.Equal(4, filled);
        Assert.False(morning); // walk is still blank
        Assert.True(evening);
    }

    [Fact]
    public void Field_values_read_back_what_they_write()
    {
        Assert.Equal("6h", FieldValues.FormatSleep([new TimeRange(60, 7 * 60)]).Split(' ')[0]);
        var ranges = FieldValues.ParseSleep("7h 10m | 11:30pm - 6:40am");
        Assert.Equal([new TimeRange(23 * 60 + 30, 6 * 60 + 40)], ranges);
        Assert.Equal(430, ranges[0].Minutes);
        Assert.Equal(2450, FieldValues.ParseNumber("2,450"));
        Assert.Equal(6 * 60 + 53, FieldValues.ParseDuration("6h 53m"));
        Assert.Equal(45, FieldValues.ParseDuration("45m"));
        var meals = FieldValues.ParseMeals("Breakfast = eggs and toast ~8:15am | Lunch = rice and grilled chicken ~1pm");
        Assert.Equal(new Meal("Breakfast", "eggs and toast", 8 * 60 + 15), meals[0]);
        Assert.Equal(13 * 60, meals[1].At);
        Assert.Equal(false, FieldValues.ParseYesNo("False"));
        var blank = FieldLine.Parse("- walk")!;
        Assert.True(blank.IsBlank);
        Assert.Equal("- walk: 3,120", blank.With("3,120"));
        Assert.Null(FieldLine.Parse("- [ ] a task"));
    }

    [Fact]
    public void Normal_notes_and_free_notes_go_at_the_top_under_the_header()
    {
        var path = Put("research.md", "lf");
        Writer(Monday).Write(path, NoteEdits.AddToTop("Look up FileSystemWatcher"));
        Assert.Equal("# To research\n\n- [ ] Look up FileSystemWatcher\n- [ ] How Obsidian saves files\n- [x] Which toast library\n", File.ReadAllText(path));
        Writer(Monday).Write(path, NoteEdits.AddDated("An idea\nwith two lines"));
        Assert.StartsWith("# To research\n\n23/11/2026\nAn idea\nwith two lines\n\n- [ ] Look up", File.ReadAllText(path));
        var tasks = Put("tasks.md", "lf");
        Writer(Monday).Write(tasks, NoteEdits.AddDated("A thought"));
        Assert.StartsWith("my daily logs\n\n---\n23/11/2026\nA thought\n---\n21/11/2026", File.ReadAllText(tasks));
    }

    [Fact]
    public void Free_notes_are_named_from_the_date_and_their_first_words()
    {
        Assert.Equal("2026-11-22 Idea a weekly look-back.md", FreeNotes.FileName("Idea: a weekly look-back. Every Sunday, count…", new DateOnly(2026, 11, 22)));
        Assert.Equal("2026-11-22 one two three four five six.md", FreeNotes.FileName("one two three four five six seven eight", new DateOnly(2026, 11, 22)));
        Assert.Equal("2026-11-22 Note.md", FreeNotes.FileName("???", new DateOnly(2026, 11, 22)));
        var first = FreeNotes.SendToFolder(_dir, "2026-11-22 Same.md", "a");
        var second = FreeNotes.SendToFolder(_dir, "2026-11-22 Same.md", "b");
        Assert.EndsWith("2026-11-22 Same (2).md", second);
        Assert.Equal("a\n", File.ReadAllText(first));

        var inbox = new FreeNotes(Path.Combine(_dir, "inbox"));
        var quick = Path.Combine(_dir, "note.txt");
        File.WriteAllText(quick, "from the old note");
        Assert.True(inbox.MoveQuickNote(quick));
        Assert.Equal("from the old note", inbox.All().Single().Text);
        Assert.True(File.Exists(quick + ".moved"));

        var s = new PulseNotesSettings();
        foreach (var t in new[] { "a", "b", "c", "a", "d" }) s.Remember(t);
        Assert.Equal(["d", "a", "c"], s.RecentTargets);
    }

    /// <summary>Read-only check against real notes, only when AMIRLAP_NOTES_LIVE points at a folder of them.</summary>
    [Fact]
    public void Real_notes_round_trip_when_asked()
    {
        var folder = Environment.GetEnvironmentVariable("AMIRLAP_NOTES_LIVE");
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) return;
        foreach (var file in Directory.EnumerateFiles(folder, "*.md", SearchOption.AllDirectories))
        {
            var bytes = File.ReadAllBytes(file);
            NoteText text;
            try { text = NoteText.Parse(bytes); }
            catch (InvalidDataException) { continue; }
            Assert.Equal(bytes, text.ToBytes());
            NoteDoc.Parse(text);
        }
    }

    // ---- new template from a file (1.7) ----

    [Fact]
    public void Template_guessed_from_a_log_file_names_its_fields_and_types()
    {
        var doc = NoteDoc.Parse(NoteText.Parse(Bytes("log.md", "lf")));
        var t = TemplateGuess.From(doc, "Daily log.md", "My log");
        Assert.Equal(NoteTemplate.KindFields, t.Kind);
        Assert.Equal(["Fasting", "sleep", "walk", "food", "screen Time"], t.Fields.Select(f => f.Key));
        Assert.Equal([FieldValues.YesNo, FieldValues.TimeRanges, FieldValues.Number, FieldValues.Meals, FieldValues.Duration], t.Fields.Select(f => f.Type));
        Assert.True(t.NewestOnTop);
        Assert.True(t.HeaderHasTime);
        Assert.False(t.Nudges);
    }

    [Fact]
    public void Template_guessed_from_a_task_file_is_a_checklist()
    {
        var doc = NoteDoc.Parse(NoteText.Parse(Bytes("tasks.md", "lf")));
        var t = TemplateGuess.From(doc, "tasks.md", "Work");
        Assert.Equal(NoteTemplate.KindChecklist, t.Kind);
        Assert.True(t.OpensWithCarryOver);
    }

    [Theory]
    [InlineData("water", "8", "number")]
    [InlineData("reading", "45m", "duration")]
    [InlineData("woke", "6:30am", "time")]
    [InlineData("mood", "calm and steady", "text")]
    [InlineData("gym", "yes", "yesno")]
    public void Field_types_are_guessed_from_values(string key, string value, string type) =>
        Assert.Equal(type, TemplateGuess.TypeOf(key, value));
}
