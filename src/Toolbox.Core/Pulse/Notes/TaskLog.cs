using System.Text.RegularExpressions;

namespace Toolbox.Core.Pulse.Notes;

/// <summary>The state of a task line's box.</summary>
public enum TaskMark
{
    Open,
    Done,
    Moved,
    Dropped,
    Unknown,
}

/// <summary>
/// A task line, <c>- [c] text</c> with an optional finish stamp, read without changing it. The
/// text keeps wikilinks, pipes, Arabic and English exactly as written.
/// </summary>
public sealed partial record TaskLine(string Indent, char MarkChar, string Text, StampMatch? Stamp)
{
    [GeneratedRegex(@"^(\s*)[-*] \[(.)\](?: (.*))?$")]
    private static partial Regex Pattern();

    public TaskMark Mark => MarkChar switch
    {
        ' ' => TaskMark.Open,
        'x' or 'X' => TaskMark.Done,
        '>' => TaskMark.Moved,
        '-' => TaskMark.Dropped,
        _ => TaskMark.Unknown,
    };

    /// <summary>The task's words without a finish stamp (what is shown).</summary>
    public string Title => Stamp is { } s ? Text[..s.Start].TrimEnd() : Text;

    /// <summary>The finish time in minutes since midnight, for done lines with a stamp.</summary>
    public int? Finished => Mark == TaskMark.Done ? Stamp?.Minutes : null;

    public static TaskLine? Parse(string line)
    {
        var m = Pattern().Match(line);
        if (!m.Success) return null;
        char mark = m.Groups[2].Value[0];
        string text = m.Groups[3].Success ? m.Groups[3].Value : "";
        var stamp = mark is 'x' or 'X' ? TimeText.FindStamp(text) : null;
        return new TaskLine(m.Groups[1].Value, mark, text, stamp);
    }

    /// <summary>The words of a task, for a new line or a carried one: no stamp, nothing after a "moved" note.</summary>
    public static string CleanTitle(string text) => text.Trim();

    /// <summary>The line as Pulse writes it after a tick: <c>- [x] text | 9:30 AM</c> (any old stamp replaced).</summary>
    public string Ticked(int minutes) => Indent + "- [x] " + Title + " | " + TimeText.Stamp(minutes) + Tail;

    /// <summary>The line with its finish time changed; a no-pipe stamp becomes the canonical one.</summary>
    public string Retimed(int minutes) => Ticked(minutes);

    /// <summary>The line after an untick: <c>- [ ] text</c>, removing only a trailing <c>| time</c> stamp.</summary>
    public string Unticked() => Indent + "- [ ] " + (Stamp is { Pipe: true } ? Title + Tail : Text);

    /// <summary><c>- [&gt;] text | moved d/M</c>.</summary>
    public string MovedTo(DateOnly day) => Indent + "- [>] " + Text.TrimEnd() + " | moved " + TimeText.DayMonth(day);

    /// <summary><c>- [-] text</c>.</summary>
    public string DroppedLine() => Indent + "- [-] " + Text;

    private string Tail => Stamp is { } s ? s.Tail : "";

    public static string New(string text) => "- [ ] " + text.Trim();
}

/// <summary>A task in an entry: where it is, who it is, and what it says.</summary>
public sealed record TaskItem(NoteEntry Entry, int Index, LineKey Key, TaskLine Line);

/// <summary>Reading the tasks file: the tasks of an entry, and today's.</summary>
public static class TaskLog
{
    public static IReadOnlyList<TaskItem> Tasks(NoteDoc doc, NoteEntry entry)
    {
        var list = new List<TaskItem>();
        foreach (var (i, text) in doc.Body(entry))
            if (TaskLine.Parse(text) is { } line) list.Add(new TaskItem(entry, i, doc.KeyOf(entry, i), line));
        return list;
    }

    /// <summary>How today's tasks stand: (done, total), or null when there is no entry for today.</summary>
    public static (int Done, int Total)? Progress(NoteDoc doc, DateOnly today)
    {
        if (doc.EntryOn(today) is not { } entry) return null;
        var tasks = Tasks(doc, entry).Where(t => t.Line.Mark is TaskMark.Open or TaskMark.Done).ToList();
        return (tasks.Count(t => t.Line.Mark == TaskMark.Done), tasks.Count);
    }
}
