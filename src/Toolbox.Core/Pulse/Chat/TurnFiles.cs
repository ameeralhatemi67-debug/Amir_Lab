using System.Text.RegularExpressions;

namespace Toolbox.Core.Pulse.Chat;

/// <summary>A file's state in a snapshot: when it was last written and its size.</summary>
public readonly record struct FileStamp(DateTime Written, long Length);

/// <summary>
/// Who changed what during a turn, from evidence rather than from the folder alone. The evidence is
/// the agent's own tool events (edits and writes), the paths its reply names (the delivery footer's
/// <c>Saved:</c> lines), its own session log (Codex keeps the pictures it generates in a folder per
/// session), and the chat's outputs before and after the turn. A file is the agent's when the
/// evidence names it and it really changed; a file that changed in the outputs with no evidence is
/// listed apart; a file the reply says it saved that didn't change is flagged.
/// </summary>
public static partial class TurnFiles
{
    public const string FromTool = "tool";
    public const string FromReply = "reply";
    public const string FromMention = "mention";
    public const string FromLog = "log";

    private static readonly string[] ImageExtensions = [".png", ".jpg", ".jpeg", ".webp", ".gif", ".bmp", ".tif", ".tiff", ".avif", ".heic"];

    private static readonly HashSet<string> HeavyFolders = new(StringComparer.OrdinalIgnoreCase) { "node_modules", ".git", "bin", "obj", "dist", ".next", ".venv", "__pycache__", ".majlis" };

    /// <summary>Most files one snapshot keeps (a safety limit; a real outputs folder holds far fewer).</summary>
    public const int MaxFiles = 20_000;

    /// <summary>A file written this long before the turn began still counts as written during it (clocks and file systems round).</summary>
    public static readonly TimeSpan Slack = TimeSpan.FromSeconds(2);

    public static bool IsImage(string path) => ImageExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    /// <summary>A work file: a hidden name (starting with a dot), or anything inside the chat's work folder.</summary>
    public static bool IsWork(string path, string? workFolder)
    {
        if (Path.GetFileName(path).StartsWith('.')) return true;
        return workFolder is { Length: > 0 } && Inside(path, workFolder);
    }

    /// <summary>True when <paramref name="path"/> is <paramref name="folder"/> or inside it.</summary>
    public static bool Inside(string path, string folder)
    {
        try
        {
            var rel = Path.GetRelativePath(folder, path);
            return rel == "." || (!rel.StartsWith("..", StringComparison.Ordinal) && !Path.IsPathRooted(rel));
        }
        catch (ArgumentException) { return false; }
    }

    /// <summary>
    /// Where a turn's files are watched: the chat's outputs folder when it has one, else its folder.
    /// Only these are compared before and after; anything else counts only when the evidence names it.
    /// </summary>
    public static string Root(ChatInfo chat, string workDir) =>
        chat.Outputs is { Length: > 0 } outputs && chat.Folder is { } folder ? Path.GetFullPath(Path.Combine(folder, outputs)) : workDir;

    /// <summary>The files under a folder, six levels deep, skipping heavy and hidden folders (hidden files are kept: they are work files).</summary>
    public static Dictionary<string, FileStamp> Snapshot(string root)
    {
        var found = new Dictionary<string, FileStamp>(StringComparer.OrdinalIgnoreCase);
        if (!Directory.Exists(root)) return found;
        var stack = new Stack<(string Dir, int Depth)>();
        stack.Push((root, 0));
        while (stack.Count > 0 && found.Count < MaxFiles)
        {
            var (dir, depth) = stack.Pop();
            try
            {
                foreach (var f in new DirectoryInfo(dir).EnumerateFiles())
                {
                    try { found[f.FullName] = new FileStamp(f.LastWriteTimeUtc, f.Length); }
                    catch (IOException) { }
                    if (found.Count >= MaxFiles) break;
                }
                if (depth >= 6) continue;
                foreach (var d in Directory.EnumerateDirectories(dir))
                {
                    var name = Path.GetFileName(d);
                    if (HeavyFolders.Contains(name) || name.StartsWith('.')) continue;
                    stack.Push((d, depth + 1));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        return found;
    }

    [GeneratedRegex(@"^\s*(?:[-*•]\s*)?(?:\*\*)?(?:Saved|Wrote|Created|Output|Outputs|File|Files)(?:\*\*)?\s*:\s*(?<list>.+)$", RegexOptions.IgnoreCase | RegexOptions.Multiline)]
    private static partial Regex SavedLine();

    [GeneratedRegex(@"(?:file:///)?(?<p>(?:[A-Za-z]:[\\/]|\.{0,2}[\\/])?(?:[^\s""'`<>|*?:,;()\[\]]+[\\/])+[^\s""'`<>|*?:,;()\[\]\\/]+\.[A-Za-z0-9]{1,5})")]
    private static partial Regex PathLike();

    [GeneratedRegex(@"[^\s""'`<>|*?:,;()\[\]\\/]+\.[A-Za-z0-9]{1,5}")]
    private static partial Regex BareName();

    [GeneratedRegex(@"\b(?!file:)[a-z][a-z0-9+.\-]*://\S+", RegexOptions.IgnoreCase)]
    private static partial Regex WebAddress();

    [GeneratedRegex(@"^\s*(?:[-*•]\s*)?(?:\*\*)?(?:Made from|Source|Reference|Based on)(?:\*\*)?\s*:.*$", RegexOptions.IgnoreCase | RegexOptions.Multiline)]
    private static partial Regex InputLine();

    /// <summary>
    /// The files a reply names, as full paths. <c>Saved</c>: what it says it saved (a <c>Saved:</c>
    /// line, where bare file names count too, looked for in the outputs, then the folder).
    /// <c>Mentioned</c>: every other path with a folder in it. Inputs (<c>Made from:</c> lines) and
    /// web addresses are neither.
    /// </summary>
    public static (List<string> Saved, List<string> Mentioned) NamedInReply(string text, string folder, string? outputs)
    {
        var saved = new List<string>();
        var mentioned = new List<string>();
        if (string.IsNullOrWhiteSpace(text)) return (saved, mentioned);
        string? Full(string raw)
        {
            var p = raw.Trim().TrimEnd('.', ',', ';', ':', ')', ']', '*', '`').Trim('`', '*', '"', '\'');
            if (p.StartsWith("file:///", StringComparison.OrdinalIgnoreCase)) p = Uri.UnescapeDataString(p[8..]);
            if (p.Length < 3) return null;
            try
            {
                if (Path.IsPathFullyQualified(p)) return Path.GetFullPath(p);
                var inFolder = Path.GetFullPath(Path.Combine(folder, p));
                if (outputs is not { Length: > 0 } || File.Exists(inFolder)) return inFolder;
                var inOutputs = Path.GetFullPath(Path.Combine(outputs, p));
                return File.Exists(inOutputs) || (!p.Contains('/') && !p.Contains('\\')) ? inOutputs : inFolder;
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) { return null; }
        }
        static void Add(List<string> list, string? full)
        {
            if (full is not null && !list.Contains(full, StringComparer.OrdinalIgnoreCase)) list.Add(full);
        }
        var plain = InputLine().Replace(WebAddress().Replace(text, " "), " ");
        foreach (Match line in SavedLine().Matches(plain))
        {
            var list = line.Groups["list"].Value;
            foreach (Match m in PathLike().Matches(list)) Add(saved, Full(m.Groups["p"].Value));
            foreach (Match m in BareName().Matches(PathLike().Replace(list, " "))) Add(saved, Full(m.Value));
        }
        foreach (Match m in PathLike().Matches(SavedLine().Replace(plain, " ")))
        {
            var full = Full(m.Groups["p"].Value);
            if (full is not null && !saved.Contains(full, StringComparer.OrdinalIgnoreCase)) Add(mentioned, full);
        }
        return (saved, mentioned);
    }

    /// <summary>What a turn's evidence says, collected while it ran.</summary>
    public sealed class Evidence
    {
        private readonly Dictionary<string, HashSet<string>> _named = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Records that <paramref name="source"/> (tool, reply, log) names a file.</summary>
        public void Name(string path, string source)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            string full;
            try { full = Path.GetFullPath(path); }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) { return; }
            if (!_named.TryGetValue(full, out var set)) _named[full] = set = new HashSet<string>(StringComparer.Ordinal);
            set.Add(source);
        }

        public IReadOnlyDictionary<string, HashSet<string>> Named => _named;

        public bool Names(string path) => _named.ContainsKey(path);
    }

    /// <summary>What <see cref="Classify"/> found.</summary>
    public sealed record Result(List<TurnFile> Files, List<string> NamedNotChanged, int WorkFiles, List<string> NewWorkFilesInOutputs);

    /// <summary>
    /// Sorts a turn's files. <paramref name="before"/> and <paramref name="after"/> are snapshots of
    /// <paramref name="root"/>; <paramref name="started"/> is when the turn began (UTC).
    /// <paramref name="otherChat"/> says which other chat's turn named a path, when one did.
    /// </summary>
    public static Result Classify(
        string root,
        IReadOnlyDictionary<string, FileStamp> before,
        IReadOnlyDictionary<string, FileStamp> after,
        Evidence evidence,
        DateTime started,
        string? workFolder,
        Func<string, string?>? otherChat = null)
    {
        var files = new List<TurnFile>();
        var notChanged = new List<string>();
        var newWork = new List<string>();
        int work = 0;
        var since = started - Slack;

        // Everything that changed in the watched folder.
        var changed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (path, stamp) in after)
        {
            if (!before.TryGetValue(path, out var was)) changed[path] = "created";
            else if (was != stamp) changed[path] = "changed";
        }
        foreach (var path in before.Keys)
            if (!after.ContainsKey(path)) changed[path] = "deleted";

        // The agent's own: named by the evidence, and really changed.
        foreach (var (path, sources) in evidence.Named)
        {
            string? change = changed.GetValueOrDefault(path);
            bool existedBefore = before.ContainsKey(path);
            if (change is null && !Inside(path, root))
            {
                // Outside the watched folder there is no "before": the file's own times say it.
                try
                {
                    var info = new FileInfo(path);
                    if (info.Exists && info.LastWriteTimeUtc >= since)
                    {
                        bool newOne = info.CreationTimeUtc >= since;
                        change = newOne ? "created" : "changed";
                        existedBefore = !newOne;
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { }
            }
            if (change is null)
            {
                if (sources.Contains(FromReply) && !Directory.Exists(path)) notChanged.Add(path);
                continue;
            }
            changed.Remove(path);
            if (IsWork(path, workFolder))
            {
                work++;
                if (change == "created" && Inside(path, root) && (workFolder is null || !Inside(path, workFolder))) newWork.Add(path);
                continue;
            }
            files.Add(new TurnFile
            {
                Path = path,
                Kind = IsImage(path) ? "image" : "file",
                Change = change,
                By = TurnFile.ByAgent,
                Evidence = [.. sources.OrderBy(s => s, StringComparer.Ordinal)],
                Overwrote = change == "changed" && existedBefore,
            });
        }

        // The rest changed around the turn: no evidence names them.
        foreach (var (path, change) in changed.OrderBy(c => after.TryGetValue(c.Key, out var s) ? s.Written : DateTime.MaxValue))
        {
            if (IsWork(path, workFolder))
            {
                work++;
                if (change == "created") newWork.Add(path);
                continue;
            }
            files.Add(new TurnFile
            {
                Path = path,
                Kind = IsImage(path) ? "image" : "file",
                Change = change,
                By = TurnFile.ByAround,
                OtherChat = otherChat?.Invoke(path),
            });
        }
        return new Result(files, notChanged, work, newWork);
    }

    /// <summary>
    /// Moves work files a turn left among the outputs into the chat's work folder, keeping their
    /// folders below the outputs (so nothing is deleted and nothing is lost). Returns the new paths.
    /// </summary>
    public static List<string> MoveToWork(IEnumerable<string> paths, string root, string workFolder)
    {
        var moved = new List<string>();
        foreach (var path in paths)
        {
            try
            {
                if (!File.Exists(path)) continue;
                var target = Path.Combine(workFolder, "from-outputs", Path.GetRelativePath(root, path));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                if (File.Exists(target)) target = Path.Combine(Path.GetDirectoryName(target)!, Path.GetFileNameWithoutExtension(target) + "-" + Guid.NewGuid().ToString("N")[..6] + Path.GetExtension(target));
                File.Move(path, target);
                moved.Add(target);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { }
        }
        return moved;
    }
}
