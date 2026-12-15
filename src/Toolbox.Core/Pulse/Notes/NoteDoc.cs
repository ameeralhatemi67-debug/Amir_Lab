using System.Text.RegularExpressions;

namespace Toolbox.Core.Pulse.Notes;

/// <summary>
/// A note file read as an optional header (everything before the first <c>---</c> line, plus a YAML
/// front matter block if the file starts with one), then entries separated by <c>---</c> lines,
/// newest first. An entry starts with a date line. Nothing here changes the text.
/// </summary>
public sealed partial class NoteDoc
{
    private NoteDoc(NoteText text, List<NoteEntry> entries, int headerEnd)
    {
        Text = text;
        Entries = entries;
        HeaderEnd = headerEnd;
    }

    public NoteText Text { get; }

    /// <summary>Entries with a date line, in file order (newest first when the file keeps that order).</summary>
    public IReadOnlyList<NoteEntry> Entries { get; }

    /// <summary>The index of the first <c>---</c> line after the header, or the line count when there is none.</summary>
    public int HeaderEnd { get; }

    public bool HasSeparator => HeaderEnd < Text.Count;

    public static bool IsSeparator(string line) => line.Trim() == "---";

    public static NoteDoc Parse(NoteText text)
    {
        int n = text.Count;
        int first = 0;
        // Obsidian front matter ("---" on the first line, closed by another "---") belongs to the header.
        if (n > 0 && IsSeparator(text[0]))
        {
            for (int i = 1; i < n; i++)
            {
                if (!IsSeparator(text[i])) continue;
                bool frontMatter = Enumerable.Range(1, i - 1).All(k => text[k].Length == 0 || FrontMatterLine().IsMatch(text[k]))
                    && !Enumerable.Range(1, i - 1).Any(k => TimeText.TryParseDateLine(text[k], out _, out _));
                if (frontMatter && i > 1) first = i + 1;
                break;
            }
        }
        int headerEnd = n;
        for (int i = first; i < n; i++)
            if (IsSeparator(text[i])) { headerEnd = i; break; }

        var entries = new List<NoteEntry>();
        int sep = headerEnd;
        while (sep < n)
        {
            int end = sep + 1;
            while (end < n && !IsSeparator(text[end])) end++;
            int start = sep + 1;
            int dateAt = start;
            while (dateAt < end && text[dateAt].Trim().Length == 0) dateAt++;
            if (dateAt < end && TimeText.TryParseDateLine(text[dateAt], out var date, out var time))
            {
                int same = entries.Count(e => e.Date == date);
                entries.Add(new NoteEntry(sep, dateAt, end, date, time, same));
            }
            sep = end;
        }
        return new NoteDoc(text, entries, headerEnd);
    }

    [GeneratedRegex(@"^\s*([A-Za-z0-9_\-]+\s*:.*|-\s.*|\s+.*)$")]
    private static partial Regex FrontMatterLine();

    /// <summary>The first entry dated <paramref name="day"/> (today's entry when it is today).</summary>
    public NoteEntry? EntryOn(DateOnly day) => Entries.FirstOrDefault(e => e.Date == day);

    /// <summary>The entry with this date and occurrence (two entries can share a date).</summary>
    public NoteEntry? Find(EntryKey key) => Entries.FirstOrDefault(e => e.Date == key.Date && e.Occurrence == key.Occurrence);

    /// <summary>The lines of an entry after its date line, with their indexes.</summary>
    public IEnumerable<(int Index, string Text)> Body(NoteEntry entry)
    {
        for (int i = entry.DateLine + 1; i < entry.End; i++) yield return (i, Text[i]);
    }

    /// <summary>Finds a line in an entry by its text and its place among identical lines there.</summary>
    public int? Resolve(LineKey key)
    {
        if (Find(key.Entry) is not { } entry) return null;
        int seen = 0;
        foreach (var (i, t) in Body(entry))
        {
            if (t != key.Text) continue;
            if (seen == key.Occurrence) return i;
            seen++;
        }
        return null;
    }

    /// <summary>The identity of the line at <paramref name="index"/> inside <paramref name="entry"/>.</summary>
    public LineKey KeyOf(NoteEntry entry, int index)
    {
        int occurrence = 0;
        for (int i = entry.DateLine + 1; i < index; i++)
            if (Text[i] == Text[index]) occurrence++;
        return new LineKey(entry.Key, Text[index], occurrence);
    }

    /// <summary>Where a line added to the end of an entry goes: after its last line with text.</summary>
    public int EndOfContent(NoteEntry entry)
    {
        int last = entry.DateLine;
        for (int i = entry.DateLine + 1; i < entry.End; i++)
            if (Text[i].Trim().Length > 0) last = i;
        return last + 1;
    }
}

/// <summary>Which entry: its date, and which one when two entries share it (0 for the first).</summary>
public readonly record struct EntryKey(DateOnly Date, int Occurrence);

/// <summary>Which line: its entry, its text as it was read, and its place among identical lines there.</summary>
public readonly record struct LineKey(EntryKey Entry, string Text, int Occurrence);

/// <summary>An entry: the <c>---</c> before it, its date line, where it ends (the next <c>---</c> or the end), its date and time.</summary>
public sealed record NoteEntry(int Separator, int DateLine, int End, DateOnly Date, TimeOnly? Time, int Occurrence)
{
    public EntryKey Key => new(Date, Occurrence);
}
