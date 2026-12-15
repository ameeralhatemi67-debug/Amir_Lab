using System.Text;

namespace Toolbox.Core.Pulse.Notes;

/// <summary>A free note waiting in the inbox: its id (file name), text and when it was last changed.</summary>
public sealed record FreeNote(string Id, string Text, DateTime Changed);

/// <summary>
/// Free notes (§4.3): thoughts dumped in the app's own inbox (never the vault) until they are sent
/// to a folder as a new file, or added to a note. Saved as you type.
/// </summary>
public sealed class FreeNotes
{
    public FreeNotes(string folder) => Folder = folder;

    public string Folder { get; }

    public static string DefaultFolder => Path.Combine(AppPaths.DataDir, "pulse", "notes", "inbox");

    public IReadOnlyList<FreeNote> All()
    {
        try
        {
            if (!Directory.Exists(Folder)) return [];
            return Directory.EnumerateFiles(Folder, "*.md")
                .Select(f => new FreeNote(Path.GetFileNameWithoutExtension(f), ReadText(f), File.GetLastWriteTime(f)))
                .Where(n => n.Text.Trim().Length > 0)
                .OrderByDescending(n => n.Changed)
                .ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return []; }
    }

    public int Count => All().Count;

    private static string ReadText(string path)
    {
        try { return File.ReadAllText(path, Encoding.UTF8); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return ""; }
    }

    public static string NewId() => DateTime.Now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N")[..6];

    /// <summary>Saves a note's text (an empty one is removed).</summary>
    public void Save(string id, string text)
    {
        var path = PathOf(id);
        if (text.Trim().Length == 0)
        {
            Remove(id);
            return;
        }
        Directory.CreateDirectory(Folder);
        File.WriteAllText(path, text, new UTF8Encoding(false));
    }

    public string Read(string id) => File.Exists(PathOf(id)) ? ReadText(PathOf(id)) : "";

    public void Remove(string id)
    {
        try { if (File.Exists(PathOf(id))) File.Delete(PathOf(id)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private string PathOf(string id) => Path.Combine(Folder, id + ".md");

    /// <summary>
    /// Moves the old Quick note (note.txt) in as the first free note, once, when it has text. The old
    /// file is kept (renamed to note.txt.moved) so nothing is ever lost.
    /// </summary>
    public bool MoveQuickNote(string notePath)
    {
        try
        {
            if (!File.Exists(notePath)) return false;
            var text = File.ReadAllText(notePath);
            if (text.Trim().Length == 0) return false;
            Save(NewId(), text);
            File.Move(notePath, notePath + ".moved", overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>
    /// A new file's name for a note: <c>yyyy-MM-dd title.md</c>, the title being the first sentence or
    /// the first six words, whichever is shorter, without the characters Windows forbids.
    /// </summary>
    public static string FileName(string text, DateOnly day)
    {
        var first = text.Replace("\r", "").Split('\n').Select(l => l.Trim().TrimStart('#', '-', '*', ' ')).FirstOrDefault(l => l.Length > 0) ?? "";
        int stop = first.IndexOfAny(['.', '!', '?', '؟']);
        var sentence = stop > 0 ? first[..stop] : first;
        var words = first.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(6);
        var six = string.Join(' ', words);
        var title = sentence.Length > 0 && sentence.Length <= six.Length ? sentence : six;
        title = Clean(title);
        if (title.Length == 0) title = "Note";
        if (title.Length > 80) title = title[..80].TrimEnd();
        return day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) + " " + title + ".md";
    }

    /// <summary>Removes what Windows forbids in a file name (and the characters that break links).</summary>
    public static string Clean(string name)
    {
        var bad = Path.GetInvalidFileNameChars().Concat(['#', '^', '[', ']', '|', ':', '/', '\\']).ToHashSet();
        var sb = new StringBuilder();
        foreach (var c in name) if (!bad.Contains(c)) sb.Append(c);
        return string.Join(' ', sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries)).Trim('.', ' ');
    }

    /// <summary>A free path in the folder: the name, or "name (2).md", "name (3).md"…</summary>
    public static string FreePath(string folder, string fileName)
    {
        var path = Path.Combine(folder, fileName);
        var stem = Path.GetFileNameWithoutExtension(fileName);
        var ext = Path.GetExtension(fileName);
        for (int n = 2; File.Exists(path); n++) path = Path.Combine(folder, $"{stem} ({n}){ext}");
        return path;
    }

    /// <summary>Writes the note as a new file in a folder; returns its path.</summary>
    public static string SendToFolder(string folder, string fileName, string text)
    {
        Directory.CreateDirectory(folder);
        var name = Clean(Path.GetFileNameWithoutExtension(fileName));
        if (name.Length == 0) name = "Note";
        var path = FreePath(folder, name + ".md");
        using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
        {
            var bytes = new UTF8Encoding(false).GetBytes(text.Replace("\r\n", "\n").TrimEnd('\n') + "\n");
            stream.Write(bytes);
        }
        return path;
    }
}
