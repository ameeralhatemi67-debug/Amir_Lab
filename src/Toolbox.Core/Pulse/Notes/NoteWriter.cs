using System.Security.Cryptography;

namespace Toolbox.Core.Pulse.Notes;

/// <summary>
/// Plans one action's line operations against the file as it is now. Returns null when a line it
/// needs is gone (then nothing is written), or an empty list when there is nothing to change.
/// </summary>
public delegate IReadOnlyList<LineOp>? NoteEdit(NoteDoc doc, DateTime now);

public enum WriteStatus
{
    /// <summary>The change is on disk.</summary>
    Written,

    /// <summary>Nothing needed changing.</summary>
    Unchanged,

    /// <summary>A line the action needed is gone (changed in Obsidian): nothing was written.</summary>
    Changed,

    /// <summary>The day changed while the window was open: nothing was written into yesterday.</summary>
    NewDay,

    /// <summary>The file stayed in use (locked) through every try.</summary>
    Locked,

    /// <summary>Anything else (no folder, not UTF-8, no rights).</summary>
    Failed,
}

/// <summary>What a write did, the file as it is now, and the lines it wrote (to check they stay).</summary>
public sealed record WriteResult(WriteStatus Status, NoteDoc? Doc, string? Error = null, IReadOnlyList<string>? Wrote = null)
{
    public bool Ok => Status is WriteStatus.Written or WriteStatus.Unchanged;
}

/// <summary>
/// Writes notes safely (§3.5). Pulse holds no copy it trusts over the disk: every action reads the
/// file again just before writing and finds its lines by identity, so a change made in Obsidian
/// meanwhile is kept, or the action is refused. The new text goes to a hidden temporary file in the
/// same folder and replaces the note in one step; the bytes it replaced are kept as one backup,
/// outside the vault.
/// </summary>
public sealed class NoteWriter
{
    private readonly string _backups;
    private readonly Func<DateTime> _clock;

    public NoteWriter(string backupFolder, Func<DateTime>? clock = null)
    {
        _backups = backupFolder;
        _clock = clock ?? (() => DateTime.Now);
    }

    /// <summary>How many times a locked file is tried, and how long apart.</summary>
    public int Tries { get; init; } = 4;

    public TimeSpan Wait { get; init; } = TimeSpan.FromMilliseconds(150);

    /// <summary>Called between reading and writing (tests use it to change the file in that moment).</summary>
    public Action<string>? BeforeWrite { get; set; }

    public DateTime Now => _clock();

    /// <summary>Reads a note, or null when the file is not there. Throws for a file that can't be read.</summary>
    public static NoteDoc? Read(string path)
    {
        var bytes = ReadBytes(path);
        return bytes is null ? null : NoteDoc.Parse(NoteText.Parse(bytes));
    }

    /// <summary>Reads a note, or null when it is missing or can't be read now.</summary>
    public static NoteDoc? TryRead(string path)
    {
        try { return Read(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException) { return null; }
    }

    private static byte[]? ReadBytes(string path)
    {
        if (!File.Exists(path)) return null;
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }

    public static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    /// <summary>
    /// Applies one action, all or nothing. <paramref name="newFile"/> is the text a missing file
    /// starts with (null: a missing file is an error). With <paramref name="day"/>, the action is
    /// refused when today is no longer that day.
    /// </summary>
    public WriteResult Write(string path, NoteEdit edit, string? newFile = null, DateOnly? day = null)
    {
        var now = _clock();
        if (day is { } d && d != DateOnly.FromDateTime(now)) return new WriteResult(WriteStatus.NewDay, TryRead(path));
        var folder = Path.GetDirectoryName(path);
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
            return new WriteResult(WriteStatus.Failed, null, "The notes folder is not there.");
        string? error = null;
        for (int attempt = 0; attempt < Math.Max(1, Tries); attempt++)
        {
            if (attempt > 0) Thread.Sleep(Wait);
            try
            {
                // Plan against the file as it is; if it changes before the write, read and plan again.
                for (int round = 0; round < 5; round++)
                {
                    var bytes = ReadBytes(path);
                    if (bytes is null && newFile is null) return new WriteResult(WriteStatus.Failed, null, "The note is not there.");
                    var text = bytes is null ? NoteText.FromLines(newFile!.Replace("\r\n", "\n").Split('\n')) : NoteText.Parse(bytes);
                    var doc = NoteDoc.Parse(text);
                    var ops = edit(doc, now);
                    if (ops is null) return new WriteResult(WriteStatus.Changed, bytes is null ? null : doc);
                    if (ops.Count == 0) return new WriteResult(WriteStatus.Unchanged, bytes is null ? null : doc);
                    var next = text.Apply(ops);
                    BeforeWrite?.Invoke(path);
                    if (!SameBytes(ReadBytes(path), bytes)) continue;
                    Replace(path, next.ToBytes(), bytes);
                    var wrote = ops.SelectMany(o => o.Insert ?? (o.Replace is { } r ? [r] : [])).ToList();
                    return new WriteResult(WriteStatus.Written, NoteDoc.Parse(next), null, wrote);
                }
                return new WriteResult(WriteStatus.Changed, TryRead(path));
            }
            catch (IOException ex) when (IsLocked(ex))
            {
                error = ex.Message;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                return new WriteResult(WriteStatus.Failed, TryRead(path), ex.Message);
            }
        }
        return new WriteResult(WriteStatus.Locked, TryRead(path), error);
    }

    private static bool SameBytes(byte[]? a, byte[]? b) =>
        a is null ? b is null : b is not null && a.AsSpan().SequenceEqual(b);

    private static bool IsLocked(IOException ex)
    {
        int code = ex.HResult & 0xFFFF;
        return code is 32 or 33 or 1224; // sharing violation, lock violation, user-mapped section
    }

    private void Replace(string path, byte[] output, byte[]? before)
    {
        var folder = Path.GetDirectoryName(path)!;
        var tmp = Path.Combine(folder, "." + Path.GetFileName(path) + ".pulse-tmp");
        try
        {
            File.WriteAllBytes(tmp, output);
            if (before is null) File.Move(tmp, path);
            else
            {
                Backup(path, before);
                File.Replace(tmp, path, null, ignoreMetadataErrors: true);
            }
        }
        finally
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    /// <summary>One backup per note of the bytes last replaced, kept with the app's data (never in the vault).</summary>
    private void Backup(string path, byte[] bytes)
    {
        try
        {
            Directory.CreateDirectory(_backups);
            File.WriteAllBytes(Path.Combine(_backups, Path.GetFileName(path) + ".bak"), bytes);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A backup that can't be written must not stop the note being saved.
        }
    }

    /// <summary>True when every line the write put in is still in the file (an editor may have saved over it).</summary>
    public static bool StillThere(string path, IReadOnlyList<string> wrote)
    {
        var doc = TryRead(path);
        if (doc is null) return false;
        var lines = doc.Text.Texts.GroupBy(t => t).ToDictionary(g => g.Key, g => g.Count());
        foreach (var group in wrote.Where(w => !NoteDoc.IsSeparator(w)).GroupBy(w => w))
            if (!lines.TryGetValue(group.Key, out var n) || n < group.Count()) return false;
        return true;
    }
}
