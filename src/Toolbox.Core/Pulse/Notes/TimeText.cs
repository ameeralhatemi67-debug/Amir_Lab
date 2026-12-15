using System.Globalization;
using System.Text.RegularExpressions;

namespace Toolbox.Core.Pulse.Notes;

/// <summary>
/// Dates and times as the owner writes them by hand, read in every variant and written in one form.
/// Writing always uses the invariant culture (Gregorian calendar, Western digits), whatever the
/// app's or Windows' language: an Arabic system must never put Hijri dates into the notes.
/// </summary>
public static partial class TimeText
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    // d/M/yyyy, then an optional time: "8:42 AM", "9:07am", "10:38 am", "11: AM", "14:05".
    [GeneratedRegex(@"^\s*(\d{1,2})/(\d{1,2})/(\d{4})(?:\s+(.*?))?\s*$")]
    private static partial Regex DateLine();

    [GeneratedRegex(@"^(\d{1,2})(?::(\d{0,2}))?\s*([aApP][mM])?$")]
    private static partial Regex LooseTime();

    // A finish stamp at the very end of a done line, after a "|": "| 9:30 AM", "|10:07am", "| 11: AM".
    [GeneratedRegex(@"\s*\|\s*(\d{1,2})(?::(\d{0,2}))?\s?([aApP][mM])(?<tail>\s*\\?\s*)$")]
    private static partial Regex PipeStamp();

    // The same strict time without the pipe ("… 10:35 Am"): shown, never deleted.
    [GeneratedRegex(@"(?<=\s)(\d{1,2})(?::(\d{0,2}))?\s?([aApP][mM])(?<tail>\s*\\?\s*)$")]
    private static partial Regex BareStamp();

    /// <summary>Reads an entry's date line ("21/11/2026 8:42 AM", "14/9/2026"). False for anything else.</summary>
    public static bool TryParseDateLine(string line, out DateOnly date, out TimeOnly? time)
    {
        date = default;
        time = null;
        var m = DateLine().Match(line);
        if (!m.Success) return false;
        int d = int.Parse(m.Groups[1].Value, Inv), mo = int.Parse(m.Groups[2].Value, Inv), y = int.Parse(m.Groups[3].Value, Inv);
        if (mo is < 1 or > 12 || d < 1 || d > DateTime.DaysInMonth(y, mo) || y < 1900) return false;
        date = new DateOnly(y, mo, d);
        if (m.Groups[4].Success && m.Groups[4].Value.Length > 0)
        {
            var t = LooseTime().Match(m.Groups[4].Value.Trim());
            if (t.Success && ToMinutes(t) is { } minutes) time = TimeOnly.FromTimeSpan(TimeSpan.FromMinutes(minutes));
            else if (!t.Success) return false; // "21/11/2026 something" is not a date line
        }
        return true;
    }

    private static int? ToMinutes(Match m)
    {
        int h = int.Parse(m.Groups[1].Value, Inv);
        int min = m.Groups[2].Success && m.Groups[2].Value.Length > 0 ? int.Parse(m.Groups[2].Value, Inv) : 0;
        if (min > 59) return null;
        if (m.Groups[3].Success && m.Groups[3].Value.Length > 0)
        {
            if (h is < 1 or > 12) return null;
            bool pm = char.ToLowerInvariant(m.Groups[3].Value[0]) == 'p';
            h = h % 12 + (pm ? 12 : 0);
        }
        else if (h > 23) return null;
        return h * 60 + min;
    }

    /// <summary>"21/11/2026".</summary>
    public static string Date(DateOnly date) => date.ToString("d/M/yyyy", Inv);

    /// <summary>"21/11".</summary>
    public static string DayMonth(DateOnly date) => date.ToString("d/M", Inv);

    /// <summary>"21/11/2026 8:42 AM" (a tasks entry's header).</summary>
    public static string DateTimeLine(DateTime at) => Date(DateOnly.FromDateTime(at)) + " " + Stamp(TimeOnly.FromDateTime(at));

    /// <summary>"8:42 AM" (finish stamps and headers).</summary>
    public static string Stamp(TimeOnly t) => t.ToString("h:mm tt", Inv);

    public static string Stamp(int minutes) => Stamp(FromMinutes(minutes));

    /// <summary>"11:40pm" (the log's sleep times).</summary>
    public static string Compact(int minutes) => FromMinutes(minutes).ToString("h:mmtt", Inv).ToLowerInvariant();

    /// <summary>"8:15am", or "1pm" on the hour (the log's meal times).</summary>
    public static string Short(int minutes)
    {
        var t = FromMinutes(minutes);
        return (t.Minute == 0 ? t.ToString("htt", Inv) : t.ToString("h:mmtt", Inv)).ToLowerInvariant();
    }

    public static TimeOnly FromMinutes(int minutes) => TimeOnly.FromTimeSpan(TimeSpan.FromMinutes(((minutes % 1440) + 1440) % 1440));

    public static int Minutes(TimeOnly t) => t.Hour * 60 + t.Minute;

    /// <summary>Reads a time written in the notes ("11:40pm", "8:15 AM", "1pm", "23:10"). Null for anything else.</summary>
    public static int? ParseWritten(string text)
    {
        var m = LooseTime().Match(text.Trim());
        return m.Success ? ToMinutes(m) : null;
    }

    /// <summary>The finish stamp of a done line's text, by the strict pattern (§3.2).</summary>
    public static StampMatch? FindStamp(string text)
    {
        var m = PipeStamp().Match(text);
        bool pipe = m.Success;
        if (!pipe) m = BareStamp().Match(text);
        if (!m.Success || ToMinutes(m) is not { } minutes) return null;
        return new StampMatch(minutes, m.Index, m.Length - m.Groups["tail"].Length, m.Groups["tail"].Value, pipe);
    }

    /// <summary>
    /// Reads a typed time (§5.4): the digits give the hour and minutes ("945" is 9:45, "1140" 11:40,
    /// "9" is 9:00); a "p" means PM and an "a" AM; with neither, an hour of 13–23 is 24-hour time and
    /// otherwise the AM/PM of <paramref name="current"/> is kept. Null for "not a time".
    /// </summary>
    public static int? Parse(string text, int? current = null)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var digits = new string(text.Where(char.IsAsciiDigit).ToArray());
        if (digits.Length is < 1 or > 4) return null;
        int h, min;
        if (digits.Length <= 2) { h = int.Parse(digits, Inv); min = 0; }
        else { h = int.Parse(digits[..^2], Inv); min = int.Parse(digits[^2..], Inv); }
        if (min > 59 || h > 23) return null;
        var lower = text.ToLowerInvariant();
        bool p = lower.Contains('p'), a = lower.Contains('a');
        if (p || a)
        {
            if (h > 12) return null;
            if (h == 0) h = 12;
            return (h % 12 + (p ? 12 : 0)) * 60 + min;
        }
        if (h >= 13 || h == 0) return h * 60 + min;
        bool pmNow = current is { } c && ((c % 1440) + 1440) % 1440 >= 720;
        return (h % 12 + (pmNow ? 12 : 0)) * 60 + min;
    }

    /// <summary>"7h 10m", "6h" (no " 0m"), "45m".</summary>
    public static string Duration(int minutes)
    {
        minutes = Math.Max(0, minutes);
        int h = minutes / 60, m = minutes % 60;
        if (h == 0) return m.ToString(Inv) + "m";
        return m == 0 ? h.ToString(Inv) + "h" : FormattableString.Invariant($"{h}h {m}m");
    }

    /// <summary>Reads "7h 10m", "6h", "45m", "6 h 53 m". Null when there is no number.</summary>
    public static int? ParseDuration(string text)
    {
        var m = DurationPattern().Match(text.Trim());
        if (!m.Success || !m.Groups[1].Success && !m.Groups[2].Success) return null;
        int h = m.Groups[1].Success ? int.Parse(m.Groups[1].Value, Inv) : 0;
        int min = m.Groups[2].Success ? int.Parse(m.Groups[2].Value, Inv) : 0;
        return h * 60 + min;
    }

    [GeneratedRegex(@"^(?:(\d+)\s*h)?\s*(?:(\d+)\s*m(?:in)?)?$", RegexOptions.IgnoreCase)]
    private static partial Regex DurationPattern();

    /// <summary>Minutes from <paramref name="from"/> to <paramref name="to"/>, across midnight when needed.</summary>
    public static int Span(int from, int to) => ((to - from) % 1440 + 1440) % 1440;
}

/// <summary>Where a finish stamp sits in a line's text: its time, the stamp's start and length, and what followed it.</summary>
public sealed record StampMatch(int Minutes, int Start, int Length, string Tail, bool Pipe);
