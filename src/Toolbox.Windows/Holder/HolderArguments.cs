namespace Toolbox.Windows.Holder;

/// <summary>
/// The command line the Explorer entry ("Add to Holder") and "Send to" start Imp Lab with:
/// <c>--hold "file" "folder" ...</c>, optionally <c>--set "Travel · London"</c>. A second process only
/// forwards these to the running one through the instance channel.
/// </summary>
internal static class HolderArguments
{
    public const string Flag = "--hold";
    public const string SetFlag = "--set";

    /// <summary>True when <c>--hold</c> is among the arguments; the paths are every argument that is not a flag.</summary>
    public static bool TryParse(IReadOnlyList<string> args, out List<string> paths, out string? setName)
    {
        paths = [];
        setName = null;
        if (!args.Any(a => string.Equals(a, Flag, StringComparison.OrdinalIgnoreCase))) return false;
        for (int i = 0; i < args.Count; i++)
        {
            var a = args[i];
            if (string.Equals(a, SetFlag, StringComparison.OrdinalIgnoreCase))
            {
                if (i + 1 < args.Count) setName = args[++i];
            }
            else if (!a.StartsWith("--", StringComparison.Ordinal) && !string.IsNullOrWhiteSpace(a)) paths.Add(a);
        }
        return true;
    }

    /// <summary>The arguments that ask a running Imp Lab to keep these paths (for scripts and the Explorer entry).</summary>
    public static string[] Build(IEnumerable<string> paths, string? setName = null) =>
        [Flag, .. (setName is { Length: > 0 } ? new[] { SetFlag, setName } : []), .. paths];
}
