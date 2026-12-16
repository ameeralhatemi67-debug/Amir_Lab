namespace Toolbox.Core.Pulse.Notes;

/// <summary>
/// What a note is: its file, its kind (a checklist of tasks, a set of fields, or a plain note), how
/// its entries' dates are written and, for fields, each field's type and which day it is about.
/// Daily tasks and Daily log are the two built in; more can be made from a file.
/// </summary>
public sealed class NoteTemplate
{
    public const string TasksId = "tasks";
    public const string LogId = "log";
    public const string KindChecklist = "checklist";
    public const string KindFields = "fields";
    public const string KindPlain = "plain";

    public string Id { get; set; } = "";

    public string Name { get; set; } = "";

    public string? NameAr { get; set; }

    /// <summary>checklist, fields or plain.</summary>
    public string Kind { get; set; } = KindChecklist;

    /// <summary>The file, relative to the vault folder.</summary>
    public string File { get; set; } = "";

    /// <summary>"d/M/yyyy h:mm tt" or "d/M/yyyy".</summary>
    public string Header { get; set; } = "d/M/yyyy h:mm tt";

    /// <summary>Version 1 only writes newest on top.</summary>
    public bool NewestOnTop { get; set; } = true;

    /// <summary>A checklist opens with "Before today" (what's left from earlier days).</summary>
    public bool OpensWithCarryOver { get; set; }

    public List<NoteField> Fields { get; set; } = [];

    /// <summary>The text a new file starts with (the log's "&gt;" template block).</summary>
    public string? FileHeader { get; set; }

    /// <summary>Asked about on work days; off for templates that should never nudge.</summary>
    public bool Nudges { get; set; } = true;

    public bool HeaderHasTime => Header.Contains('h', StringComparison.Ordinal);

    public static NoteTemplate DailyTasks() => new()
    {
        Id = TasksId,
        Name = "Daily tasks",
        NameAr = "مهام اليوم",
        Kind = KindChecklist,
        File = "Daily tasks.md",
        Header = "d/M/yyyy h:mm tt",
        OpensWithCarryOver = true,
        FileHeader = "Daily tasks: newest on top",
    };

    public static NoteTemplate DailyLog() => new()
    {
        Id = LogId,
        Name = "Daily log",
        NameAr = "السجل اليومي",
        Kind = KindFields,
        File = "Daily log.md",
        Header = "d/M/yyyy",
        FileHeader = string.Join("\n",
            "> Date: <day/month/year>",
            "> Fasting: True or false",
            "> sleep: Total | First sleep | Second sleep",
            "> walk: Total steps",
            "> Food: Breakfast> ~When | Lunch ~When | Dinner ~When",
            "> Screen Time: Time in h, m",
            "",
            "the new days are always the top insertions"),
        Fields =
        [
            new() { Key = "fasting", Label = "Fasting", LabelAr = "الصيام", Type = FieldValues.YesNo, About = NoteField.Today, Part = NoteField.EndOfDay },
            new() { Key = "sleep", Label = "Sleep", LabelAr = "النوم", Type = FieldValues.TimeRanges, About = NoteField.LastNight, Part = NoteField.Morning },
            new() { Key = "walk", Label = "Walk", LabelAr = "المشي", Type = FieldValues.Number, About = NoteField.Yesterday, Part = NoteField.Morning },
            new() { Key = "food", Label = "Food", LabelAr = "الطعام", Type = FieldValues.Meals, About = NoteField.Today, Part = NoteField.EndOfDay },
            new() { Key = "screen Time", Label = "Screen time", LabelAr = "وقت الشاشة", Type = FieldValues.Duration, About = NoteField.Yesterday, Part = NoteField.Morning },
        ],
    };

    public static List<NoteTemplate> Defaults() => [DailyTasks(), DailyLog()];

    public NoteTemplate Copy() => new()
    {
        Id = Id, Name = Name, NameAr = NameAr, Kind = Kind, File = File, Header = Header, NewestOnTop = NewestOnTop,
        OpensWithCarryOver = OpensWithCarryOver, FileHeader = FileHeader, Nudges = Nudges,
        Fields = Fields.Select(f => new NoteField { Key = f.Key, Label = f.Label, LabelAr = f.LabelAr, Type = f.Type, About = f.About, Part = f.Part }).ToList(),
    };
}

/// <summary>One field of a fields template: its key as written in the file, its type, which day it is about and when it is asked.</summary>
public sealed class NoteField
{
    public const string Today = "today";
    public const string Yesterday = "yesterday";
    public const string LastNight = "lastNight";
    public const string Morning = "morning";
    public const string EndOfDay = "endOfDay";

    public string Key { get; set; } = "";

    public string Label { get; set; } = "";

    public string? LabelAr { get; set; }

    /// <summary>yesno, timeranges, number, duration, meals, time or text.</summary>
    public string Type { get; set; } = FieldValues.Text;

    /// <summary>today, yesterday or lastNight.</summary>
    public string About { get; set; } = Today;

    /// <summary>morning or endOfDay.</summary>
    public string Part { get; set; } = Morning;
}

/// <summary>When Pulse asks for the day's notes.</summary>
public sealed class NudgeRule
{
    public string DueAfter { get; set; } = "08:00";

    public List<DayOfWeek> WorkDays { get; set; } = [DayOfWeek.Sunday, DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday];

    public string WorkEnds { get; set; } = "17:00";

    public int RepeatMinutes { get; set; } = 60;

    public bool CloseTheDay { get; set; } = true;

    /// <summary>Nudges on or off altogether (the tile still shows the state).</summary>
    public bool Enabled { get; set; } = true;

    public string? QuietFrom { get; set; }

    public string? QuietTo { get; set; }

    public static int Minutes(string? hhmm, int fallback)
    {
        if (hhmm is null || hhmm.Split(':') is not [var h, var m]) return fallback;
        return int.TryParse(h, System.Globalization.CultureInfo.InvariantCulture, out var hh) && int.TryParse(m, System.Globalization.CultureInfo.InvariantCulture, out var mm)
            && hh is >= 0 and < 24 && mm is >= 0 and < 60 ? hh * 60 + mm : fallback;
    }

    public static string Text(int minutes) => FormattableString.Invariant($"{minutes / 60:00}:{minutes % 60:00}");

    public int DueAfterMinutes => Minutes(DueAfter, 8 * 60);

    public int WorkEndsMinutes => Minutes(WorkEnds, 17 * 60);
}

/// <summary>Pulse Notes' settings: the vault folder, the templates, the normal notes and the nudges.</summary>
public sealed class PulseNotesSettings
{
    /// <summary>The folder the notes live in (an Obsidian vault's root, or any folder); null until set up.</summary>
    public string? VaultFolder { get; set; }

    public List<NoteTemplate> Templates { get; set; } = NoteTemplate.Defaults();

    /// <summary>Normal notes, relative to the vault folder.</summary>
    public List<string> NormalNotes { get; set; } = ["To research.md"];

    /// <summary>The last three Send-to places: "folder:&lt;path&gt;" or "note:&lt;path&gt;".</summary>
    public List<string> RecentTargets { get; set; } = [];

    public NudgeRule Nudge { get; set; } = new();

    /// <summary>Second Me's address, for "Open Second Me" (the bridge itself is files only).</summary>
    public string SecondMeUrl { get; set; } = "http://127.0.0.1:8000";

    /// <summary>Pass on the nudges Second Me writes to pulse.json.</summary>
    public bool SecondMeNudges { get; set; } = true;

    /// <summary>The old Quick note (note.txt) was moved into the free notes inbox.</summary>
    public bool QuickNoteMoved { get; set; }

    public NoteTemplate? Template(string id) => Templates.FirstOrDefault(t => t.Id == id);

    public NoteTemplate Tasks => Template(NoteTemplate.TasksId) ?? NoteTemplate.DailyTasks();

    public NoteTemplate Log => Template(NoteTemplate.LogId) ?? NoteTemplate.DailyLog();

    /// <summary>A note's full path, or null when no vault folder is set.</summary>
    public string? PathOf(string relative) =>
        VaultFolder is { Length: > 0 } root && relative.Length > 0 ? System.IO.Path.GetFullPath(System.IO.Path.Combine(root, relative)) : null;

    /// <summary>Remembers a Send-to place (the last three, newest first).</summary>
    public void Remember(string target)
    {
        RecentTargets.RemoveAll(t => string.Equals(t, target, StringComparison.OrdinalIgnoreCase));
        RecentTargets.Insert(0, target);
        if (RecentTargets.Count > 3) RecentTargets.RemoveRange(3, RecentTargets.Count - 3);
    }
}
