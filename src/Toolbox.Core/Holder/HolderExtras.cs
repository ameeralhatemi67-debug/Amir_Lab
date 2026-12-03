using Toolbox.Core.Output;

namespace Toolbox.Core.Holder;

/// <summary>The six fixed tag colours (keys are what holder.json stores).</summary>
public static class HolderTagColours
{
    public static readonly IReadOnlyList<string> Keys = ["red", "orange", "yellow", "green", "blue", "purple"];

    private static readonly Dictionary<string, string> Hexes = new()
    {
        ["red"] = "#E5484D",
        ["orange"] = "#F76B15",
        ["yellow"] = "#E5B800",
        ["green"] = "#30A46C",
        ["blue"] = "#3E63DD",
        ["purple"] = "#8E4EC6",
    };

    public static string Hex(string key) => Hexes.TryGetValue(key, out var hex) ? hex : "#888888";

    public static bool IsKnown(string key) => Hexes.ContainsKey(key);
}

public enum ExpiryState
{
    /// <summary>No date set.</summary>
    None,

    /// <summary>More than 30 days away.</summary>
    Later,

    /// <summary>Today or within the next 30 days (amber).</summary>
    Soon,

    /// <summary>Already past (red).</summary>
    Past,
}

/// <summary>How far an expiry date is: <see cref="Days"/> is days until it (negative once past).</summary>
public readonly record struct ExpiryInfo(ExpiryState State, int Days);

public sealed record ExpiryReminder(HolderSet Set, HolderItem Item, int Days);

public static class HolderExpiry
{
    public const int SoonDays = 30;

    public static ExpiryInfo Of(DateOnly? expires, DateOnly today)
    {
        if (expires is not { } date) return new ExpiryInfo(ExpiryState.None, 0);
        int days = date.DayNumber - today.DayNumber;
        return new ExpiryInfo(days < 0 ? ExpiryState.Past : days <= SoonDays ? ExpiryState.Soon : ExpiryState.Later, days);
    }

    /// <summary>
    /// The files to remind about today: valid to a day within the next 30 days (today included) and not
    /// reminded yet today. Soonest first.
    /// </summary>
    public static IReadOnlyList<ExpiryReminder> Due(IEnumerable<HolderSet> sets, DateOnly today)
    {
        var due = new List<ExpiryReminder>();
        foreach (var set in sets)
            foreach (var item in set.Items)
            {
                var info = Of(item.Expires, today);
                if (info.State == ExpiryState.Soon && item.RemindedOn != today) due.Add(new ExpiryReminder(set, item, info.Days));
            }
        return due.OrderBy(r => r.Days).ToList();
    }
}

/// <summary>Copying kept files into a folder without overwriting anything.</summary>
public static class HolderCopy
{
    public readonly record struct Outcome(IReadOnlyList<string> Copied, int Failed);

    /// <summary>
    /// Copies files (and folders, with what is inside) into <paramref name="folder"/>. A name already there
    /// gets "(2)", "(3)" and so on; nothing is overwritten. Paths that do not exist are counted as failed.
    /// </summary>
    public static Outcome CopyInto(string folder, IEnumerable<string> paths)
    {
        var copied = new List<string>();
        int failed = 0;
        Directory.CreateDirectory(folder);
        foreach (var path in paths)
        {
            try
            {
                if (File.Exists(path))
                {
                    var target = Free(folder, Path.GetFileName(path), isFolder: false);
                    File.Copy(path, target);
                    copied.Add(target);
                }
                else if (Directory.Exists(path))
                {
                    var source = Path.GetFullPath(path).TrimEnd('\\', '/');
                    var full = Path.GetFullPath(folder).TrimEnd('\\', '/');
                    if (full.Equals(source, StringComparison.OrdinalIgnoreCase) || full.StartsWith(source + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    {
                        failed++; // into itself
                        continue;
                    }
                    var target = Free(folder, Path.GetFileName(source), isFolder: true);
                    CopyTree(source, target);
                    copied.Add(target);
                }
                else failed++;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                failed++;
            }
        }
        return new Outcome(copied, failed);
    }

    /// <summary>The first name in the folder that is not taken: "A.pdf", "A (2).pdf", "A (3).pdf".</summary>
    public static string Free(string folder, string name, bool isFolder)
    {
        for (int i = 1; ; i++)
        {
            var candidate = isFolder ? (i == 1 ? name : $"{name} ({i})") : OutputNamer.WithCollisionIndex(name, i);
            var full = Path.Combine(folder, candidate);
            if (!File.Exists(full) && !Directory.Exists(full)) return full;
        }
    }

    private static void CopyTree(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var file in Directory.EnumerateFiles(from)) File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
        foreach (var dir in Directory.EnumerateDirectories(from)) CopyTree(dir, Path.Combine(to, Path.GetFileName(dir)));
    }
}
