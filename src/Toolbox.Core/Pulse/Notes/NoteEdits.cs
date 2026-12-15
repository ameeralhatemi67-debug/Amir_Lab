namespace Toolbox.Core.Pulse.Notes;

/// <summary>
/// Every change Pulse makes to a note, as an <see cref="NoteEdit"/>: each one finds its lines by
/// identity in the file as it is at write time, and returns null (nothing written) when one is gone.
/// </summary>
public static class NoteEdits
{
    // ---- tasks ----

    /// <summary>Ticks a task: <c>- [x] text | 9:30 AM</c>.</summary>
    public static NoteEdit Tick(LineKey key, int minutes) => Line(key, t => t.Ticked(minutes));

    /// <summary>Unticks a task, removing only a trailing <c>| time</c> stamp.</summary>
    public static NoteEdit Untick(LineKey key) => Line(key, t => t.Unticked());

    /// <summary>Changes a done task's finish time.</summary>
    public static NoteEdit Retime(LineKey key, int minutes) => Line(key, t => t.Mark == TaskMark.Done ? t.Retimed(minutes) : null);

    private static NoteEdit Line(LineKey key, Func<TaskLine, string?> change) => (doc, _) =>
    {
        if (doc.Resolve(key) is not { } i || TaskLine.Parse(doc.Text[i]) is not { } task) return null;
        var next = change(task);
        if (next is null) return null;
        return next == doc.Text[i] ? [] : [LineOp.Set(i, next)];
    };

    /// <summary>
    /// Adds a task at the end of today's entry; with no entry for today yet, makes one at the top
    /// (the date and the time now). Empty text adds nothing.
    /// </summary>
    public static NoteEdit AddTask(string text, bool headerHasTime = true) => (doc, now) =>
    {
        var words = text.Trim();
        if (words.Length == 0) return [];
        var today = DateOnly.FromDateTime(now);
        if (doc.EntryOn(today) is { } entry) return [LineOp.Before(doc.EndOfContent(entry), TaskLine.New(words))];
        return NewEntry(doc, Header(now, headerHasTime), [TaskLine.New(words)]);
    };

    /// <summary>Today's entry with no tasks ("Start today fresh"), unless there is one already.</summary>
    public static NoteEdit StartToday(bool headerHasTime = true) => (doc, now) =>
        doc.EntryOn(DateOnly.FromDateTime(now)) is not null ? [] : NewEntry(doc, Header(now, headerHasTime), []);

    /// <summary>
    /// "Before today" confirmed (§5.2), in one write: today's entry at the top with each brought task,
    /// each brought task marked <c>[&gt;] … | moved d/M</c> where it was, and each task seen but not
    /// picked marked <c>[-]</c>. Refused when today's entry appeared meanwhile or a task is gone.
    /// </summary>
    public static NoteEdit CarryOver(IReadOnlyList<LineKey> brought, IReadOnlyList<LineKey> dropped, bool headerHasTime = true) => (doc, now) =>
    {
        var today = DateOnly.FromDateTime(now);
        if (doc.EntryOn(today) is not null) return null;
        var ops = new List<LineOp>();
        var titles = new List<string>();
        foreach (var key in brought)
        {
            if (doc.Resolve(key) is not { } i || TaskLine.Parse(doc.Text[i]) is not { Mark: TaskMark.Open } task) return null;
            ops.Add(LineOp.Set(i, task.MovedTo(today)));
            titles.Add(TaskLine.New(task.Text));
        }
        foreach (var key in dropped)
        {
            if (doc.Resolve(key) is not { } i || TaskLine.Parse(doc.Text[i]) is not { Mark: TaskMark.Open } task) return null;
            ops.Add(LineOp.Set(i, task.DroppedLine()));
        }
        ops.AddRange(NewEntry(doc, Header(now, headerHasTime), titles));
        return ops;
    };

    private static string Header(DateTime now, bool withTime) =>
        withTime ? TimeText.DateTimeLine(now) : TimeText.Date(DateOnly.FromDateTime(now));

    /// <summary>
    /// A new entry right under the header (before the first <c>---</c>'s entry). A file with no
    /// <c>---</c> yet gets one after its header, with a blank line so the header stays plain text.
    /// </summary>
    public static IReadOnlyList<LineOp> NewEntry(NoteDoc doc, string dateLine, IReadOnlyList<string> body)
    {
        var lines = new List<string> { dateLine };
        lines.AddRange(body);
        lines.Add("---");
        if (doc.HasSeparator) return [new LineOp(doc.HeaderEnd + 1, null, lines)];
        int at = LastTextLine(doc.Text, doc.Text.Count) + 1;
        var first = new List<string>();
        if (at > 0) first.Add("");
        first.Add("---");
        first.AddRange(lines);
        return [new LineOp(at, null, first)];
    }

    private static int LastTextLine(NoteText text, int before)
    {
        for (int i = Math.Min(before, text.Count) - 1; i >= 0; i--)
            if (text[i].Trim().Length > 0) return i;
        return -1;
    }

    // ---- fields (the log) ----

    /// <summary>
    /// Sets one field of today's entry, keeping the key as the line spells it. With no entry for today,
    /// the first filled field makes one at the top with every key of the template in its order
    /// (yes/no fields "false", the others blank until filled). An empty value on no entry writes nothing.
    /// </summary>
    public static NoteEdit SetField(NoteTemplate template, string key, string? value) => (doc, now) =>
    {
        var today = DateOnly.FromDateTime(now);
        var norm = FieldLine.Normal(key);
        if (doc.EntryOn(today) is { } entry)
        {
            var fields = FieldLog.Fields(doc, entry);
            if (fields.TryGetValue(norm, out var f))
            {
                var line = f.Line.With(value);
                return line == doc.Text[f.Index] ? [] : [LineOp.Set(f.Index, line)];
            }
            if (string.IsNullOrWhiteSpace(value)) return [];
            var spelled = FieldLog.Spelling(doc, key) ?? key;
            return [LineOp.Before(doc.EndOfContent(entry), "- " + spelled + ": " + value)];
        }
        if (string.IsNullOrWhiteSpace(value)) return [];
        var body = new List<string>();
        bool placed = false;
        foreach (var field in template.Fields)
        {
            var spelled = FieldLog.Spelling(doc, field.Key) ?? field.Key;
            string? v = FieldLine.Normal(field.Key) == norm ? value : field.Type == FieldValues.YesNo ? "false" : null;
            if (FieldLine.Normal(field.Key) == norm) placed = true;
            body.Add(string.IsNullOrWhiteSpace(v) ? "- " + spelled : "- " + spelled + ": " + v);
        }
        if (!placed) body.Add("- " + key + ": " + value);
        return NewEntry(doc, Header(now, template.HeaderHasTime), body);
    };

    // ---- normal notes and free notes ----

    /// <summary>
    /// "Add to top" of a normal note: <c>- [ ] text</c> before its first list line, or after its
    /// first block of text when it has none.
    /// </summary>
    public static NoteEdit AddToTop(string text) => (doc, _) =>
    {
        var words = text.Trim();
        if (words.Length == 0) return [];
        return [LineOp.Before(TopOf(doc), TaskLine.New(words))];
    };

    /// <summary>
    /// A free note added to a note: a dated line and the text at the top, under the header (as a new
    /// entry in a note made of entries).
    /// </summary>
    public static NoteEdit AddDated(string text) => (doc, now) =>
    {
        var lines = text.Replace("\r\n", "\n").Trim('\n').Split('\n');
        if (lines.All(l => l.Trim().Length == 0)) return [];
        var date = TimeText.Date(DateOnly.FromDateTime(now));
        if (doc.HasSeparator && doc.Entries.Count > 0) return NewEntry(doc, date, lines);
        var block = new List<string> { date };
        block.AddRange(lines);
        int at = TopOf(doc);
        if (at < doc.Text.Count && doc.Text[at].Trim().Length > 0) block.Add("");
        return [new LineOp(at, null, block)];
    };

    /// <summary>Where "the top, under the header" is in a plain note.</summary>
    private static int TopOf(NoteDoc doc)
    {
        var t = doc.Text;
        int n = t.Count;
        for (int i = 0; i < n; i++)
            if (IsListLine(t[i])) return i;
        // No list: after the first block of text (a heading and its paragraph), past one blank line.
        int start = 0;
        while (start < n && t[start].Trim().Length == 0) start++;
        if (start >= n || (start == n - 1 && t[start].Length == 0)) return LastTextLine(t, n) + 1;
        int end = start;
        while (end < n && t[end].Trim().Length > 0) end++;
        return end < n - 1 ? end + 1 : n;
    }

    private static bool IsListLine(string line)
    {
        var s = line.TrimStart();
        return s.StartsWith("- ", StringComparison.Ordinal) || s.StartsWith("* ", StringComparison.Ordinal) || s == "-";
    }
}
