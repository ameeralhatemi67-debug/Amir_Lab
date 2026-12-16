using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Toolbox.Core.Pulse.Notes;

/// <summary>Where a free note goes in Second Me (front matter <c>send_to</c>).</summary>
public enum SecondMeKind
{
    /// <summary><c>send_to: today</c>: on Second Me's Today list.</summary>
    Today,

    /// <summary><c>send_to: project</c>: a new project idea.</summary>
    Project,

    /// <summary><c>send_to: feature</c> with <c>project:</c>: filed under that project (or waits to be sorted).</summary>
    Feature,
}

/// <summary>How Second Me says a note it read stands (one entry of pulse.json's <c>notes</c>).</summary>
public sealed record SecondMeNoteState(string State, string? Place, string? Where, string? Day, long? ItemId);

/// <summary>One of Second Me's nudges: a stable id, a count and its sentence.</summary>
public sealed record SecondMeNudge(string Id, int Count, string Text);

/// <summary>A project Second Me knows (only when pulse.json lists them).</summary>
public sealed record SecondMeProject(string Id, string Name);

/// <summary>
/// Second Me's <c>pulse.json</c>, read tolerantly: unknown keys are ignored and a missing part is
/// empty. Pulse only reads this file; Second Me rewrites it through a rename.
/// </summary>
public sealed class SecondMeState
{
    public static readonly SecondMeState Empty = new(new Dictionary<string, SecondMeNoteState>(), [], [], null, 0, 0, null);

    private readonly Dictionary<string, SecondMeNoteState> _notes;

    private SecondMeState(Dictionary<string, SecondMeNoteState> notes, IReadOnlyList<SecondMeNudge> nudges, IReadOnlyList<SecondMeProject> projects, string? day, int done, int total, string? updated)
    {
        _notes = notes;
        Nudges = nudges;
        Projects = projects;
        TodayDay = day;
        TodayDone = done;
        TodayTotal = total;
        Updated = updated;
    }

    public IReadOnlyList<SecondMeNudge> Nudges { get; }

    /// <summary>Second Me's projects, when pulse.json carries a <c>projects</c> list (not in version 1 yet).</summary>
    public IReadOnlyList<SecondMeProject> Projects { get; }

    public string? TodayDay { get; }
    public int TodayDone { get; }
    public int TodayTotal { get; }
    public string? Updated { get; }

    public int NoteCount => _notes.Count;

    /// <summary>A sent note's state by its file name (Second Me keys them case-folded, as Windows does).</summary>
    public SecondMeNoteState? Note(string fileName) => _notes.TryGetValue(SecondMeBridge.Key(fileName), out var n) ? n : null;

    /// <summary>The project names Second Me filed notes under ("where" of place project), newest file name first.</summary>
    public IEnumerable<string> FiledUnder() => _notes.OrderByDescending(n => n.Key, StringComparer.Ordinal)
        .Where(n => n.Value.Place == "project" && n.Value.Where is { Length: > 0 }).Select(n => n.Value.Where!);

    /// <summary>Reads pulse.json's text; null when it is not a JSON object.</summary>
    public static SecondMeState? Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;

            var notes = new Dictionary<string, SecondMeNoteState>();
            if (root.TryGetProperty("notes", out var ns) && ns.ValueKind == JsonValueKind.Object)
                foreach (var n in ns.EnumerateObject())
                {
                    if (n.Value.ValueKind != JsonValueKind.Object) continue;
                    var state = Str(n.Value, "state");
                    if (state is null) continue;
                    long? id = n.Value.TryGetProperty("item_id", out var i) && i.TryGetInt64(out var v) ? v : null;
                    notes[SecondMeBridge.Key(n.Name)] = new SecondMeNoteState(state, Str(n.Value, "place"), Str(n.Value, "where"), Str(n.Value, "day"), id);
                }

            var nudges = new List<SecondMeNudge>();
            if (root.TryGetProperty("nudges", out var nu) && nu.ValueKind == JsonValueKind.Array)
                foreach (var n in nu.EnumerateArray())
                {
                    if (n.ValueKind != JsonValueKind.Object || Str(n, "id") is not { Length: > 0 } id || Str(n, "text") is not { Length: > 0 } text) continue;
                    int count = n.TryGetProperty("count", out var c) && c.TryGetInt32(out var k) ? k : 1;
                    if (count <= 0 || nudges.Any(x => x.Id == id)) continue;
                    nudges.Add(new SecondMeNudge(id, count, text));
                }

            var projects = new List<SecondMeProject>();
            if (root.TryGetProperty("projects", out var ps) && ps.ValueKind == JsonValueKind.Array)
                foreach (var p in ps.EnumerateArray())
                {
                    if (p.ValueKind == JsonValueKind.String && p.GetString() is { Length: > 0 } name) projects.Add(new SecondMeProject(name, name));
                    else if (p.ValueKind == JsonValueKind.Object && (Str(p, "name") ?? Str(p, "id")) is { Length: > 0 } pn) projects.Add(new SecondMeProject(Str(p, "id") ?? pn, pn));
                }

            string? day = null;
            int done = 0, total = 0;
            if (root.TryGetProperty("today", out var t) && t.ValueKind == JsonValueKind.Object)
            {
                day = Str(t, "day");
                done = t.TryGetProperty("done", out var d) && d.TryGetInt32(out var dv) ? dv : 0;
                total = t.TryGetProperty("total", out var tt) && tt.TryGetInt32(out var tv) ? tv : 0;
            }
            return new SecondMeState(notes, nudges, projects, day, done, total, Str(root, "updated"));
        }
        catch (JsonException) { return null; }
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}

/// <summary>A note Pulse sent to Second Me, remembered on this PC (app data, never the vault) so its state can be shown.</summary>
public sealed class SecondMeSent
{
    public string File { get; set; } = "";
    public string Kind { get; set; } = "";
    public string? Project { get; set; }
    public string Preview { get; set; } = "";
    public DateTime Sent { get; set; }
}

/// <summary>What happened when a note was sent.</summary>
public sealed record SecondMeSendResult(string? File, string? Error)
{
    public bool Ok => File is not null;
}

/// <summary>
/// The Pulse Notes ↔ Second Me bridge (Second Me's docs/Pulse_Notes_Bridge.md): Pulse writes one
/// Markdown file per note into <c>&lt;vault&gt;\Second Me\inbox\</c> and only reads
/// <c>&lt;vault&gt;\Second Me\pulse.json</c>. A file is written under a temporary name that does not
/// end in .md and then renamed, never over another file, and never written again after that.
/// </summary>
public static class SecondMeBridge
{
    public const string FolderName = "Second Me";
    public const string InboxName = "inbox";
    public const string StateName = "pulse.json";

    /// <summary>Second Me skips a larger file.</summary>
    public const int MaxBytes = 64 * 1024;

    /// <summary>Second Me keeps this many characters of a note's text (it cuts the rest with "…").</summary>
    public const int KeptChars = 4000;

    public static string? FolderOf(string? vault) => vault is { Length: > 0 } ? Path.Combine(vault, FolderName) : null;

    public static string? InboxOf(string? vault) => FolderOf(vault) is { } f ? Path.Combine(f, InboxName) : null;

    public static string? StatePathOf(string? vault) => FolderOf(vault) is { } f ? Path.Combine(f, StateName) : null;

    public static string Value(SecondMeKind kind) => kind switch
    {
        SecondMeKind.Today => "today",
        SecondMeKind.Project => "project",
        _ => "feature",
    };

    public static SecondMeKind? Parse(string? value) => value switch
    {
        "today" => SecondMeKind.Today,
        "project" => SecondMeKind.Project,
        "feature" => SecondMeKind.Feature,
        _ => null,
    };

    /// <summary>How Second Me keys a file name: Unicode NFC, then case-folded (Windows ignores case).</summary>
    public static string Key(string name) => name.Normalize(NormalizationForm.FormC).ToLowerInvariant();

    /// <summary>
    /// Why notes can't be sent to this vault, or null when they can: no vault, no Second Me folder
    /// (Second Me isn't set up for it), or a Second Me or inbox folder that is a link (Second Me refuses those).
    /// </summary>
    public static string? Problem(string? vault)
    {
        if (vault is not { Length: > 0 } || !Directory.Exists(vault)) return "no-vault";
        var folder = FolderOf(vault)!;
        if (!Directory.Exists(folder)) return "no-second-me";
        if (IsLink(folder) || IsLink(InboxOf(vault)!)) return "link";
        return null;
    }

    private static bool IsLink(string path)
    {
        try { return Directory.Exists(path) && new DirectoryInfo(path).Attributes.HasFlag(FileAttributes.ReparsePoint); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return true; }
    }

    /// <summary>A project's name or id as one front matter value: one line, no comment mark, no quotes around it.</summary>
    public static string CleanProject(string? project)
    {
        var line = string.Join(' ', (project ?? "").Split(['\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries)).Trim();
        while (line.Contains(" #", StringComparison.Ordinal)) line = line.Replace(" #", " ", StringComparison.Ordinal);
        line = string.Join(' ', line.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return line.Trim('"', '\'', ' ');
    }

    /// <summary>The file's text: the front matter block, then the note (\n line breaks, one at the end).</summary>
    public static string Compose(SecondMeKind kind, string text, string? project = null)
    {
        var sb = new StringBuilder("---\n");
        sb.Append("send_to: ").Append(Value(kind)).Append('\n');
        if (kind == SecondMeKind.Feature) sb.Append("project: ").Append(CleanProject(project)).Append('\n');
        sb.Append("---\n");
        sb.Append(text.Replace("\r\n", "\n").Replace('\r', '\n').Trim('\n')).Append('\n');
        return sb.ToString();
    }

    /// <summary>The note's first line, for the list of sent notes.</summary>
    public static string Preview(string text)
    {
        var first = text.Replace("\r", "").Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0) ?? "";
        return first.Length > 80 ? first[..79].TrimEnd() + "…" : first;
    }

    /// <summary>The file name for a note sent at this minute: <c>yyyy-MM-dd HHmm.md</c>, then <c>yyyy-MM-dd HHmm (2).md</c>…</summary>
    public static string FileName(DateTime now, int n = 1)
    {
        var stem = now.ToString("yyyy-MM-dd HHmm", CultureInfo.InvariantCulture);
        return n <= 1 ? stem + ".md" : FormattableString.Invariant($"{stem} ({n}).md");
    }

    /// <summary>
    /// Writes the note as a new file in the inbox. <paramref name="taken"/> says which names were
    /// used before (sent earlier, or listed in pulse.json), since Second Me reads each name only once.
    /// </summary>
    public static SecondMeSendResult Send(string? vault, SecondMeKind kind, string text, string? project, DateTime now, Func<string, bool>? taken = null)
    {
        if (Problem(vault) is { } problem) return new(null, problem);
        if (text.Trim().Length == 0) return new(null, "empty");
        if (kind == SecondMeKind.Feature && CleanProject(project).Length == 0) return new(null, "no-project");
        var bytes = new UTF8Encoding(false).GetBytes(Compose(kind, text, project));
        if (bytes.Length > MaxBytes) return new(null, "too-large");

        var inbox = InboxOf(vault)!;
        Directory.CreateDirectory(inbox);
        if (IsLink(inbox)) return new(null, "link");
        for (int n = 1; n <= 500; n++)
        {
            var name = FileName(now, n);
            var path = Path.Combine(inbox, name);
            if (taken?.Invoke(name) == true || File.Exists(path)) continue;
            // A dot name that ends in .part: Second Me reads only *.md, and Obsidian hides dot files.
            var temp = Path.Combine(inbox, "." + name + "." + Guid.NewGuid().ToString("N")[..8] + ".part");
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
                {
                    stream.Write(bytes);
                    stream.Flush(true);
                }
                try
                {
                    File.Move(temp, path, overwrite: false);
                    return new(name, null);
                }
                catch (IOException) when (File.Exists(path))
                {
                    continue; // someone took the name a moment ago: the next one
                }
            }
            finally
            {
                try { if (File.Exists(temp)) File.Delete(temp); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        }
        return new(null, "no-name");
    }
}

/// <summary>
/// The notes sent to Second Me, kept in app data so each one's state can be shown after it has
/// left the free notes. Notes older than 30 days are dropped (pulse.json lists 30 days too).
/// </summary>
public sealed class SecondMeSentLog
{
    public static readonly TimeSpan Keep = TimeSpan.FromDays(30);
    private List<SecondMeSent> _items;

    public SecondMeSentLog(string path)
    {
        FilePath = path;
        _items = Load(path);
    }

    public static string DefaultPath => Path.Combine(AppPaths.DataDir, "pulse", "notes", "second-me-sent.json");

    public string FilePath { get; }

    /// <summary>Newest first, within the last 30 days.</summary>
    public IReadOnlyList<SecondMeSent> Recent(DateTime now) => _items.Where(i => now - i.Sent < Keep).OrderByDescending(i => i.Sent).ToList();

    public bool Has(string fileName) => _items.Any(i => string.Equals(SecondMeBridge.Key(i.File), SecondMeBridge.Key(fileName), StringComparison.Ordinal));

    /// <summary>The project names used before, newest first, without repeats.</summary>
    public IEnumerable<string> Projects() => _items.OrderByDescending(i => i.Sent).Select(i => i.Project).OfType<string>()
        .Where(p => p.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase);

    public void Add(SecondMeSent sent, DateTime now)
    {
        _items.RemoveAll(i => now - i.Sent >= Keep);
        _items.Add(sent);
        if (_items.Count > 300) _items = _items.OrderByDescending(i => i.Sent).Take(300).ToList();
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        var temp = FilePath + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(_items), new UTF8Encoding(false));
        File.Move(temp, FilePath, overwrite: true);
    }

    private static List<SecondMeSent> Load(string path)
    {
        try { return File.Exists(path) ? JsonSerializer.Deserialize<List<SecondMeSent>>(File.ReadAllText(path)) ?? [] : []; }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { return []; }
    }
}

/// <summary>The Second Me nudge state of one day, saved in app data so a restart doesn't ask again at once.</summary>
public sealed class SecondMeNudgeDay
{
    public string Date { get; set; } = "";
    public DateTime? Arrived { get; set; }
    public int Rung { get; set; }
    public DateTime? LastNudge { get; set; }
    /// <summary>The count each id had when it was last shown.</summary>
    public Dictionary<string, int> ShownCount { get; set; } = [];
    public Dictionary<string, DateTime> Snoozed { get; set; } = [];
    public List<string> Off { get; set; } = [];
}

/// <summary>
/// When to pass on Second Me's nudges, the way Pulse Notes nudges: inside the work day and outside
/// quiet time, only while the user is here, at a pause, never while the screen is busy. A Windows
/// notification first, then the dock's glow. An id that was shown comes back only when its snooze
/// ends, or when its count grew and the repeat time has passed; it goes the moment Second Me drops it.
/// Snoozes and "Not today" are kept per id.
/// </summary>
public sealed class SecondMeNudgePlanner
{
    private readonly Func<NudgeRule> _rule;

    public SecondMeNudgePlanner(Func<NudgeRule> rule, SecondMeNudgeDay? saved = null)
    {
        _rule = rule;
        State = saved ?? new SecondMeNudgeDay();
    }

    public SecondMeNudgeDay State { get; private set; }

    public event Action<SecondMeNudgeDay>? Changed;

    /// <summary>
    /// One step: <paramref name="hold"/> is true while a Pulse Notes nudge is on screen (one at a time).
    /// Returns Clear for ids Second Me dropped, and at most one Toast or Glow for the ids due.
    /// </summary>
    public IReadOnlyList<NudgeAction> Tick(INudgeSignals s, IReadOnlyList<SecondMeNudge> nudges, bool hold)
    {
        var rule = _rule();
        var now = s.Now;
        StartDay(now);
        var st = State;
        var actions = new List<NudgeAction>();
        bool changed = false;

        var live = nudges.ToDictionary(n => n.Id);
        var gone = st.ShownCount.Keys.Where(id => !live.ContainsKey(id)).ToList();
        if (gone.Count > 0)
        {
            actions.Add(new NudgeAction(NudgeKind.Clear, gone, 0));
            foreach (var id in gone) st.ShownCount.Remove(id);
            changed = true;
        }

        var idle = s.SinceLastInput;
        bool present = idle < NudgePlanner.PresentWithin;
        int minute = now.Hour * 60 + now.Minute;
        bool open = rule.Enabled && rule.WorkDays.Contains(now.DayOfWeek) && !Quiet(rule, minute)
            && minute >= rule.DueAfterMinutes && minute < rule.WorkEndsMinutes;
        if (open && present && st.Arrived is null)
        {
            st.Arrived = now;
            changed = true;
        }
        if (!open || hold || !present || s.Busy || idle < NudgePlanner.Pause || st.Arrived is not { } arrived || now - arrived < NudgePlanner.FirstAfter)
        {
            Done(changed);
            return actions;
        }
        var repeat = TimeSpan.FromMinutes(Math.Max(5, rule.RepeatMinutes));
        var due = nudges.Where(n => !st.Off.Contains(n.Id)
                && !(st.Snoozed.TryGetValue(n.Id, out var until) && until > now)
                && (!st.ShownCount.TryGetValue(n.Id, out var shown) || n.Count > shown && (st.LastNudge is null || now - st.LastNudge >= repeat)))
            .Select(n => n.Id).ToList();
        if (due.Count > 0)
        {
            st.Rung++;
            st.LastNudge = now;
            foreach (var n in nudges) if (due.Contains(n.Id) || st.ShownCount.ContainsKey(n.Id)) st.ShownCount[n.Id] = n.Count;
            foreach (var id in due) st.Snoozed.Remove(id);
            // The card or notification shows every nudge that is on now, not only the new ones.
            var shownNow = nudges.Where(n => st.ShownCount.ContainsKey(n.Id) && !st.Off.Contains(n.Id)).Select(n => n.Id).ToList();
            actions.Add(new NudgeAction(st.Rung % 2 == 1 ? NudgeKind.Toast : NudgeKind.Glow, shownNow, st.Rung));
            changed = true;
        }
        Done(changed);
        return actions;
    }

    /// <summary>Snooze these ids: they come back when it ends (still at a pause).</summary>
    public void Snooze(IEnumerable<string> ids, TimeSpan length, DateTime now)
    {
        StartDay(now);
        foreach (var id in ids)
        {
            State.Snoozed[id] = now + length;
            State.ShownCount.Remove(id);
        }
        Changed?.Invoke(State);
    }

    /// <summary>These ids were taken off the screen before they were seen (another nudge came first): show them again.</summary>
    public void Forget(IEnumerable<string> ids)
    {
        bool any = false;
        foreach (var id in ids) any |= State.ShownCount.Remove(id);
        if (any) Changed?.Invoke(State);
    }

    /// <summary>Not today: these ids stay quiet until tomorrow.</summary>
    public void NotToday(IEnumerable<string> ids, DateTime now)
    {
        StartDay(now);
        foreach (var id in ids)
        {
            if (!State.Off.Contains(id)) State.Off.Add(id);
            State.ShownCount.Remove(id);
        }
        Changed?.Invoke(State);
    }

    private static bool Quiet(NudgeRule rule, int minute)
    {
        if (rule.QuietFrom is null || rule.QuietTo is null) return false;
        int from = NudgeRule.Minutes(rule.QuietFrom, -1), to = NudgeRule.Minutes(rule.QuietTo, -1);
        if (from < 0 || to < 0 || from == to) return false;
        return from < to ? minute >= from && minute < to : minute >= from || minute < to;
    }

    private void StartDay(DateTime now)
    {
        var day = DateOnly.FromDateTime(now).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (State.Date == day) return;
        State = new SecondMeNudgeDay { Date = day };
        Changed?.Invoke(State);
    }

    private void Done(bool changed)
    {
        if (changed) Changed?.Invoke(State);
    }
}
