using System.Globalization;
using System.Text.RegularExpressions;

namespace Toolbox.Core.Pulse.Notes;

/// <summary>A field line, <c>- key: value</c>, or a blank one (<c>- walk</c>).</summary>
public sealed partial record FieldLine(string Prefix, string Key, string? Value)
{
    [GeneratedRegex(@"^(\s*[-*]\s+)([^:\[\]]+?)\s*(?::\s?(.*))?$")]
    private static partial Regex Pattern();

    public bool IsBlank => string.IsNullOrWhiteSpace(Value);

    public static FieldLine? Parse(string line)
    {
        var m = Pattern().Match(line);
        if (!m.Success) return null;
        return new FieldLine(m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Success ? m.Groups[3].Value : null);
    }

    /// <summary>Keys match whatever their case and spaces: "screen Time" is "screentime".</summary>
    public static string Normal(string key) => new string(key.Where(c => !char.IsWhiteSpace(c)).ToArray()).ToLowerInvariant();

    public bool Is(string key) => Normal(Key) == Normal(key);

    /// <summary>The line with a new value, keeping the key exactly as it is spelled (and "- key" when the value is empty).</summary>
    public string With(string? value) => string.IsNullOrWhiteSpace(value) ? Prefix + Key : Prefix + Key + ": " + value;
}

/// <summary>Reading the log file's fields.</summary>
public static class FieldLog
{
    /// <summary>The field lines of an entry, by normalised key (the first one wins).</summary>
    public static Dictionary<string, (int Index, FieldLine Line)> Fields(NoteDoc doc, NoteEntry entry)
    {
        var map = new Dictionary<string, (int, FieldLine)>();
        foreach (var (i, text) in doc.Body(entry))
            if (FieldLine.Parse(text) is { } f) map.TryAdd(FieldLine.Normal(f.Key), (i, f));
        return map;
    }

    /// <summary>How the newest entry spells a key ("screen Time"), or null.</summary>
    public static string? Spelling(NoteDoc doc, string key)
    {
        foreach (var entry in doc.Entries)
            if (Fields(doc, entry).TryGetValue(FieldLine.Normal(key), out var f)) return f.Line.Key;
        return null;
    }
}

/// <summary>A sleep (or nap): from and to, in minutes since midnight.</summary>
public readonly record struct TimeRange(int From, int To)
{
    public int Minutes => TimeText.Span(From, To);

    public override string ToString() => TimeText.Compact(From) + " - " + TimeText.Compact(To);
}

/// <summary>A meal: its name, what was eaten, and about when.</summary>
public sealed record Meal(string Name, string Text, int? At);

/// <summary>Reading and writing each field type's value, in the owner's own style (§3.3).</summary>
public static partial class FieldValues
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public const string YesNo = "yesno";
    public const string TimeRanges = "timeranges";
    public const string Number = "number";
    public const string Duration = "duration";
    public const string Meals = "meals";
    public const string Time = "time";
    public const string Text = "text";

    public static readonly string[] Types = [YesNo, TimeRanges, Number, Duration, Meals, Time, Text];

    public static readonly string[] MealNames = ["Breakfast", "Lunch", "Dinner"];

    // ---- yes / no ----

    public static string FormatYesNo(bool value) => value ? "true" : "false";

    public static bool? ParseYesNo(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "true" or "yes" or "y" => true,
        "false" or "no" or "n" => false,
        _ => null,
    };

    // ---- sleep ----

    /// <summary>"7h 10m | 11:30pm - 6:40am", plus "| 2:00pm - 3:00pm" for a second sleep; the total adds both.</summary>
    public static string FormatSleep(IReadOnlyList<TimeRange> ranges)
    {
        if (ranges.Count == 0) return "";
        int total = ranges.Sum(r => r.Minutes);
        return TimeText.Duration(total) + " | " + string.Join(" | ", ranges.Select(r => r.ToString()));
    }

    [GeneratedRegex(@"^\s*(.+?)\s*[-–]\s*(.+?)\s*$")]
    private static partial Regex RangePattern();

    public static List<TimeRange> ParseSleep(string? value)
    {
        var list = new List<TimeRange>();
        if (string.IsNullOrWhiteSpace(value)) return list;
        foreach (var part in value.Split('|'))
        {
            var m = RangePattern().Match(part);
            if (!m.Success) continue;
            if (TimeText.ParseWritten(m.Groups[1].Value) is { } a && TimeText.ParseWritten(m.Groups[2].Value) is { } b)
                list.Add(new TimeRange(a, b));
        }
        return list;
    }

    // ---- number ----

    /// <summary>"2,450".</summary>
    public static string FormatNumber(long value) => value.ToString("N0", Inv);

    public static long? ParseNumber(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var digits = new string(value.Where(char.IsAsciiDigit).ToArray());
        return digits.Length is > 0 and < 16 ? long.Parse(digits, Inv) : null;
    }

    // ---- duration ----

    public static string FormatDuration(int minutes) => TimeText.Duration(minutes);

    public static int? ParseDuration(string? value) => string.IsNullOrWhiteSpace(value) ? null : TimeText.ParseDuration(value);

    // ---- meals ----

    /// <summary>"Breakfast = eggs and toast ~8:15am | Lunch = rice ~1pm"; meals without text are left out.</summary>
    public static string FormatMeals(IEnumerable<Meal> meals) =>
        string.Join(" | ", meals.Where(m => !string.IsNullOrWhiteSpace(m.Text))
            .Select(m => m.Name + " = " + m.Text.Trim() + (m.At is { } at ? " ~" + TimeText.Short(at) : "")));

    [GeneratedRegex(@"^\s*([^=~]+?)\s*=\s*(.*?)\s*(?:~\s*([0-9:apmAPM ]+))?\s*$")]
    private static partial Regex MealPattern();

    public static List<Meal> ParseMeals(string? value)
    {
        var list = new List<Meal>();
        if (string.IsNullOrWhiteSpace(value)) return list;
        foreach (var part in value.Split('|'))
        {
            var m = MealPattern().Match(part);
            if (!m.Success) continue;
            int? at = m.Groups[3].Success ? TimeText.ParseWritten(m.Groups[3].Value) : null;
            list.Add(new Meal(m.Groups[1].Value.Trim(), m.Groups[2].Value.Trim(), at));
        }
        return list;
    }

    /// <summary>The meal with this name (Breakfast, Lunch, Dinner), case aside.</summary>
    public static Meal? MealNamed(IEnumerable<Meal> meals, string name) =>
        meals.FirstOrDefault(m => string.Equals(m.Name, name, StringComparison.OrdinalIgnoreCase));

    // ---- time ----

    public static string FormatTime(int minutes) => TimeText.Compact(minutes);

    public static int? ParseTime(string? value) => string.IsNullOrWhiteSpace(value) ? null : TimeText.ParseWritten(value);
}
