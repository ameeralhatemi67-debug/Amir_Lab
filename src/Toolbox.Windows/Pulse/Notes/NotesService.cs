using System.IO;
using System.Text.Json;
using System.Windows.Threading;
using Microsoft.Win32;
using Toolbox.Core.Diagnostics;
using Toolbox.Core.Pulse;
using Toolbox.Core.Pulse.Notes;
using Toolbox.Windows.Theme;

namespace Toolbox.Windows.Pulse.Notes;

/// <summary>
/// Pulse Notes on Windows: where the notes are, the safe writer, the watchers that keep the tile
/// current while no window is open, and opening a note in Obsidian (or the default app). All rules
/// live in Toolbox.Core; this only connects them to files, windows and messages.
/// </summary>
internal sealed class NotesService : IDisposable
{
    private readonly Func<PulseNotesSettings> _settings;
    private readonly Action<Action<PulseNotesSettings>> _save;
    private readonly Dispatcher _ui;
    private readonly List<FileSystemWatcher> _watchers = [];
    private readonly DispatcherTimer _debounce;
    private string _watching = "";

    public NotesService(Func<PulseNotesSettings> settings, Action<Action<PulseNotesSettings>> save, Dispatcher ui, Func<DateTime>? clock = null)
    {
        _settings = settings;
        _save = save;
        _ui = ui;
        Clock = clock ?? (() => DateTime.Now);
        Writer = new NoteWriter(BackupFolder, Clock);
        _debounce = new DispatcherTimer(DispatcherPriority.Background, ui) { Interval = TimeSpan.FromMilliseconds(500) };
        _debounce.Tick += (_, _) => { _debounce.Stop(); Changed?.Invoke(); };
    }

    public static string DataFolder => Path.Combine(ClaudeCodeConnection.DefaultDataDir);

    public static string BackupFolder => Path.Combine(DataFolder, "backups");

    public Func<DateTime> Clock { get; }

    public DateTime Now => Clock();

    public DateOnly Today => DateOnly.FromDateTime(Clock());

    public NoteWriter Writer { get; }

    public PulseNotesSettings Settings => _settings();

    public bool Configured => Settings.VaultFolder is { Length: > 0 } v && Directory.Exists(v);

    public FreeNotes Inbox { get; } = new(FreeNotes.DefaultFolder);

    // ---- Second Me -----------------------------------------------------------------------------

    private (DateTime Written, long Length, string Path) _secondMeStamp;

    /// <summary>The notes sent to Second Me (app data), to show their state.</summary>
    public SecondMeSentLog SentToSecondMe { get; } = new(SecondMeSentLog.DefaultPath);

    /// <summary>Second Me's pulse.json as last read (empty until there is one).</summary>
    public SecondMeState SecondMe { get; private set; } = SecondMeState.Empty;

    /// <summary>Why notes can't go to Second Me now, or null.</summary>
    public string? SecondMeProblem => SecondMeBridge.Problem(Settings.VaultFolder);

    /// <summary>Reads pulse.json again when it changed (it is replaced through a rename). True when it did.</summary>
    public bool RefreshSecondMe()
    {
        var path = SecondMeBridge.StatePathOf(Settings.VaultFolder) ?? "";
        try
        {
            var info = path.Length > 0 ? new FileInfo(path) : null;
            if (info is null || !info.Exists)
            {
                bool had = _secondMeStamp.Path is { Length: > 0 } || SecondMe.NoteCount > 0 || SecondMe.Nudges.Count > 0;
                _secondMeStamp = default;
                SecondMe = SecondMeState.Empty;
                return had;
            }
            var stamp = (info.LastWriteTimeUtc, info.Length, path);
            if (stamp == _secondMeStamp) return false;
            if (info.Length > 4 * 1024 * 1024) return false;
            var state = SecondMeState.Parse(File.ReadAllText(path, System.Text.Encoding.UTF8));
            if (state is null) return false; // not JSON: keep what we had, try at the next change
            _secondMeStamp = stamp;
            SecondMe = state;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false; // being replaced right now: the next tick reads it
        }
    }

    /// <summary>Sends a free note to Second Me's inbox and remembers it here.</summary>
    public SecondMeSendResult SendToSecondMe(SecondMeKind kind, string text, string? project)
    {
        var now = Now;
        var result = SecondMeBridge.Send(Settings.VaultFolder, kind, text, project, now,
            name => SentToSecondMe.Has(name) || SecondMe.Note(name) is not null);
        if (result.File is { } file)
        {
            try
            {
                SentToSecondMe.Add(new SecondMeSent { File = file, Kind = SecondMeBridge.Value(kind), Project = kind == SecondMeKind.Feature ? SecondMeBridge.CleanProject(project) : null, Preview = SecondMeBridge.Preview(text), Sent = now }, now);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Log.Warn($"Pulse Notes sent {file} to Second Me but could not remember it: {ex.Message}");
            }
        }
        else Log.Warn($"Pulse Notes could not send a note to Second Me: {result.Error}");
        return result;
    }

    /// <summary>Opens Second Me in the browser, on a tab (today, inbox) when given.</summary>
    public void OpenSecondMe(string? tab = null)
    {
        var url = Settings.SecondMeUrl is { Length: > 0 } u ? u.TrimEnd('/') : "http://127.0.0.1:8000";
        if (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return;
        PulseLaunch.Open(tab is { Length: > 0 } ? url + "/?tab=" + Uri.EscapeDataString(tab) : url);
    }

    /// <summary>A note file changed (written by Pulse, or by Obsidian as seen by the watcher).</summary>
    public event Action? Changed;

    /// <summary>A short message for the user (saved over, locked, changed in Obsidian).</summary>
    public event Action<string>? Message;

    public void Save(Action<PulseNotesSettings> edit) => _save(edit);

    public string? TasksPath => Settings.PathOf(Settings.Tasks.File);

    public string? LogPath => Settings.PathOf(Settings.Log.File);

    public string? PathOf(string relative) => Settings.PathOf(relative);

    public NotesStatus Status() => NotesDay.Read(Settings, Now);

    public NoteDoc? Read(string? path) => path is null ? null : NoteWriter.TryRead(path);

    /// <summary>
    /// Writes one action through the safe writer, says what went wrong if anything did, and checks a
    /// moment later that the change is still there (an editor with unsaved text may save over it).
    /// </summary>
    public WriteResult Write(string path, NoteEdit edit, string? newFile = null, DateOnly? day = null)
    {
        var result = Writer.Write(path, edit, newFile, day);
        switch (result.Status)
        {
            case WriteStatus.Written:
                if (result.Wrote is { Count: > 0 } wrote) CheckLater(path, wrote);
                Changed?.Invoke();
                break;
            case WriteStatus.Changed:
                Message?.Invoke(Lang.T("The note changed in Obsidian. Shown again.", "تغيّرت الملاحظة في Obsidian. عُرضت من جديد."));
                Changed?.Invoke();
                break;
            case WriteStatus.NewDay:
                Message?.Invoke(Lang.T("It's a new day. Shown again for today.", "إنه يوم جديد. عُرضت من جديد لليوم."));
                Changed?.Invoke();
                break;
            case WriteStatus.Locked:
                Message?.Invoke(Lang.T("Couldn't save, the note is in use. Try again.", "تعذّر الحفظ، الملاحظة قيد الاستخدام. حاول مرة أخرى."));
                Changed?.Invoke();
                break;
            case WriteStatus.Failed:
                Log.Warn($"Pulse Notes could not write {Path.GetFileName(path)}: {result.Error}");
                Message?.Invoke(Lang.T("Couldn't save the note: ", "تعذّر حفظ الملاحظة: ") + result.Error);
                Changed?.Invoke();
                break;
        }
        return result;
    }

    private void CheckLater(string path, IReadOnlyList<string> wrote)
    {
        var timer = new DispatcherTimer(DispatcherPriority.Background, _ui) { Interval = TimeSpan.FromSeconds(2) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            if (File.Exists(path) && !NoteWriter.StillThere(path, wrote))
            {
                Message?.Invoke(Lang.T("Obsidian saved over this change. Do it again.", "حفظ Obsidian فوق هذا التغيير. أعد تنفيذه."));
                Changed?.Invoke();
            }
        };
        timer.Start();
    }

    // ---- watching the files --------------------------------------------------------------------

    /// <summary>Watches the folders of the tasks, log and normal notes (500 ms debounce), surviving a file being replaced.</summary>
    public void Watch()
    {
        var s = Settings;
        var files = new[] { s.Tasks.File, s.Log.File }.Concat(s.NormalNotes).Select(s.PathOf).OfType<string>().ToList();
        var key = string.Join("|", files);
        if (key == _watching) return;
        StopWatching();
        _watching = key;
        foreach (var folder in files.Select(Path.GetDirectoryName).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!Directory.Exists(folder)) continue;
            try
            {
                var names = files.Where(f => string.Equals(Path.GetDirectoryName(f), folder, StringComparison.OrdinalIgnoreCase)).Select(Path.GetFileName).ToHashSet(StringComparer.OrdinalIgnoreCase);
                var w = new FileSystemWatcher(folder) { IncludeSubdirectories = false, NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size };
                void Hit(string? name) { if (name is not null && names.Contains(Path.GetFileName(name))) _ui.BeginInvoke(() => { _debounce.Stop(); _debounce.Start(); }); }
                w.Changed += (_, e) => Hit(e.Name);
                w.Created += (_, e) => Hit(e.Name);
                w.Deleted += (_, e) => Hit(e.Name);
                w.Renamed += (_, e) => { Hit(e.Name); Hit(e.OldName); };
                w.Error += (_, _) => _ui.BeginInvoke(() => { _watching = ""; Watch(); });
                w.EnableRaisingEvents = true;
                _watchers.Add(w);
            }
            catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
            {
                Log.Warn($"Pulse Notes could not watch {folder}: {ex.Message}");
            }
        }
    }

    private void StopWatching()
    {
        foreach (var w in _watchers) w.Dispose();
        _watchers.Clear();
        _watching = "";
    }

    public void Dispose()
    {
        StopWatching();
        _debounce.Stop();
    }

    // ---- Obsidian ------------------------------------------------------------------------------

    /// <summary>True when Windows knows the obsidian: links (Obsidian is installed).</summary>
    public static bool HasObsidian
    {
        get
        {
            try
            {
                using var key = Registry.ClassesRoot.OpenSubKey("obsidian");
                return key is not null;
            }
            catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException) { return false; }
        }
    }

    /// <summary>The vault folders Obsidian knows (from %APPDATA%\obsidian\obsidian.json), most recent first.</summary>
    public static IReadOnlyList<string> KnownVaults()
    {
        try
        {
            var file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "obsidian", "obsidian.json");
            if (!File.Exists(file)) return [];
            using var doc = JsonDocument.Parse(File.ReadAllText(file));
            if (!doc.RootElement.TryGetProperty("vaults", out var vaults) || vaults.ValueKind != JsonValueKind.Object) return [];
            var list = new List<(string Path, long Ts)>();
            foreach (var v in vaults.EnumerateObject())
            {
                if (!v.Value.TryGetProperty("path", out var p) || p.GetString() is not { Length: > 0 } path) continue;
                long ts = v.Value.TryGetProperty("ts", out var t) && t.TryGetInt64(out var n) ? n : 0;
                if (Directory.Exists(path)) list.Add((path, ts));
            }
            return list.OrderByDescending(x => x.Ts).Select(x => x.Path).ToList();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException or InvalidOperationException) { return []; }
    }

    /// <summary>"Open in Obsidian" when Obsidian is there, else "Open file".</summary>
    public static string OpenLabel => HasObsidian ? Lang.T("Open in Obsidian", "فتح في Obsidian") : Lang.T("Open file", "فتح الملف");

    /// <summary>Opens a note in Obsidian (obsidian://open?vault=…&amp;file=…), or with the default app.</summary>
    public void Open(string? path)
    {
        if (path is null) return;
        if (!File.Exists(path))
        {
            Message?.Invoke(Lang.T("The note isn't there yet. It is made when you write in it.", "الملاحظة غير موجودة بعد. تُنشأ عندما تكتب فيها."));
            return;
        }
        var vault = Settings.VaultFolder;
        if (HasObsidian && vault is { Length: > 0 })
        {
            var root = Path.GetFullPath(vault).TrimEnd('\\', '/');
            var full = Path.GetFullPath(path);
            if (full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                var relative = full[(root.Length + 1)..].Replace('\\', '/');
                var url = "obsidian://open?vault=" + Uri.EscapeDataString(Path.GetFileName(root)) + "&file=" + Uri.EscapeDataString(relative);
                if (PulseLaunch.Open(url)) return;
            }
        }
        PulseLaunch.Open(path);
    }
}
