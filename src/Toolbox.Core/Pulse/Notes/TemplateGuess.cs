using System.Text.RegularExpressions;

namespace Toolbox.Core.Pulse.Notes;

/// <summary>
/// "New template from a file" (§4.1, 1.7): reads a note the owner already keeps by date and guesses
/// the template it follows from its newest entry: a checklist when it holds tasks, a form when it
/// holds "- key: value" lines, plain otherwise; each field's type from its value. The owner then
/// names the lines and fixes what was guessed wrong; nothing is written to the note.
/// </summary>
public static partial class TemplateGuess
{
    public static NoteTemplate From(NoteDoc doc, string relativeFile, string name)
    {
        var t = new NoteTemplate
        {
            Id = "t-" + Guid.NewGuid().ToString("N")[..8],
            Name = name,
            File = relativeFile,
            Kind = NoteTemplate.KindPlain,
            Nudges = false,
        };
        if (doc.Entries.Count == 0) return t;
        var newest = doc.Entries.OrderByDescending(e => e.Date).ThenByDescending(e => e.Time ?? TimeOnly.MinValue).First();
        t.Header = newest.Time is null ? "d/M/yyyy" : "d/M/yyyy h:mm tt";
        t.NewestOnTop = doc.Entries.Count < 2 || doc.Entries[0].Date >= doc.Entries[^1].Date;
        if (doc.HeaderEnd > 0 && doc.Text[0].Trim().Length > 0 && !NoteDoc.IsSeparator(doc.Text[0])) t.FileHeader = doc.Text[0];

        var body = doc.Body(newest).Select(l => l.Text).ToList();
        int tasks = body.Count(l => TaskLine.Parse(l) is not null);
        var fields = body.Select(FieldLine.Parse).OfType<FieldLine>().ToList();
        if (tasks > 0 && tasks >= fields.Count)
        {
            t.Kind = NoteTemplate.KindChecklist;
            t.OpensWithCarryOver = true;
            return t;
        }
        if (fields.Count == 0) return t;
        t.Kind = NoteTemplate.KindFields;
        foreach (var f in fields)
        {
            if (t.Fields.Any(x => FieldLine.Normal(x.Key) == FieldLine.Normal(f.Key))) continue;
            var type = TypeOf(f.Key, f.Value);
            t.Fields.Add(new NoteField
            {
                Key = f.Key,
                Label = Label(f.Key),
                Type = type,
                About = type == FieldValues.TimeRanges ? NoteField.LastNight : NoteField.Today,
                Part = type == FieldValues.TimeRanges ? NoteField.Morning : NoteField.EndOfDay,
            });
        }
        return t;
    }

    /// <summary>Guesses a field's type from its key and value.</summary>
    public static string TypeOf(string key, string? value)
    {
        var v = value?.Trim() ?? "";
        var k = FieldLine.Normal(key);
        if (FieldValues.ParseYesNo(v) is not null) return FieldValues.YesNo;
        if (v.Length == 0)
            return k.Contains("sleep") ? FieldValues.TimeRanges : k.Contains("food") || k.Contains("meal") ? FieldValues.Meals : k.Contains("time") ? FieldValues.Duration : FieldValues.Text;
        if (v.Contains('=') && FieldValues.ParseMeals(v).Count > 0) return FieldValues.Meals;
        if (FieldValues.ParseSleep(v).Count > 0) return FieldValues.TimeRanges;
        if (DurationRx().IsMatch(v)) return FieldValues.Duration;
        if (NumberRx().IsMatch(v)) return FieldValues.Number;
        if (TimeText.ParseWritten(v) is not null && v.Length <= 8) return FieldValues.Time;
        return FieldValues.Text;
    }

    /// <summary>"screen Time" → "Screen time".</summary>
    public static string Label(string key)
    {
        var words = key.Trim().Replace('_', ' ').Replace('-', ' ').ToLowerInvariant();
        return words.Length == 0 ? key : char.ToUpperInvariant(words[0]) + words[1..];
    }

    [GeneratedRegex(@"^\s*\d+\s*h(\s*\d+\s*m)?\s*$|^\s*\d+\s*m\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex DurationRx();

    [GeneratedRegex(@"^\s*\d[\d,]*(\.\d+)?\s*$")]
    private static partial Regex NumberRx();
}
