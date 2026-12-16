using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Toolbox.Core.Diagnostics;
using Toolbox.Core.Pulse;
using Toolbox.Core.Pulse.Notes;
using Toolbox.Windows.Home;
using Toolbox.Windows.Pulse;
using Toolbox.Windows.Pulse.Notes;
using Toolbox.Windows.Shell;
using Toolbox.Windows.Theme;

namespace Toolbox.Windows.Tools;

/// <summary>
/// Pulse Notes on the dock: the Note tile shows how today's notes stand ("Start" with an amber dot,
/// "2/5" on a ring, "Log 3/5", green "5/5"), its card lists them, a click opens the note that is due
/// (Before today first when tasks are left), and the nudges ask at the right moments: a Windows
/// notification, then the dock's breathing edge with a small card, then a notification again.
/// </summary>
internal sealed partial class PulseTool
{
    private NotesService? _notes;
    private NudgePlanner? _planner;
    private NudgeSignals? _signals;
    private readonly NoteToasts _toasts = new();
    private readonly DispatcherTimer _nudgeTimer = new() { Interval = TimeSpan.FromSeconds(5) };
    private NudgeCard? _nudgeCard;
    private IReadOnlyList<string> _cardParts = [];
    private bool _cardHiddenAway;
    private NotesStatus _notesStatus = NotesStatus.None;
    private DateTime _statusAt;
    private readonly Dictionary<string, NotesPanel> _noteWindows = [];

    private static string NudgesPath => Path.Combine(NotesService.DataFolder, "nudges.json");

    internal NotesService? NotesView => _notes;

    private void StartNotes()
    {
        // 1.x brings Pulse Notes: the Note tile goes into the Work set once.
        if (!S.NotesTileAdded) Save(p => p.AddNotesTileOnce());
        _notes = new NotesService(() => _host.Settings.Current.Pulse.Notes, edit => Save(p => edit(p.Notes)), Application.Current.Dispatcher);
        // The old Quick note's text becomes the first free note, once; note.txt is kept as note.txt.moved.
        if (!S.Notes.QuickNoteMoved)
        {
            _notes.Inbox.MoveQuickNote(NotePath);
            Save(p => p.Notes.QuickNoteMoved = true);
        }
        _notes.Changed += OnNotesChanged;
        _notes.Watch();
        _signals = new NudgeSignals(() => DateTime.Now, NoteInUse);
        _planner = new NudgePlanner(() => _host.Settings.Current.Pulse.Notes.Nudge, LoadNudgeDay());
        _planner.Changed += SaveNudgeDay;
        _toasts.Clicked += (argument, _) => ToolboxHost.OnUi(() => OnToastClicked(argument));
        StartSecondMe();
        _nudgeTimer.Tick += (_, _) => NudgeTick();
        _nudgeTimer.Start();
        OnNotesChanged();
    }

    private void StopNotes()
    {
        _nudgeTimer.Stop();
        foreach (var w in _noteWindows.Values.ToList()) w.Close();
        _noteWindows.Clear();
        _nudgeCard?.Close();
        _nudgeCard = null;
        StopSecondMe();
        _signals?.Dispose();
        _signals = null;
        if (_notes is not null)
        {
            _notes.Changed -= OnNotesChanged;
            _notes.Dispose();
            _notes = null;
        }
        _planner = null;
    }

    private void OnNotesSettingsChanged()
    {
        _notes?.Watch();
        OnNotesChanged();
    }

    // ---- the day's state ----------------------------------------------------------------------

    private void OnNotesChanged()
    {
        if (_notes is null) return;
        _notesStatus = _notes.Status();
        _statusAt = DateTime.Now;
        UpdateNotesTile();
        if (_dock?.CardTile == PulseTiles.Note) _dock.RefreshCard();
        NudgeTick();
    }

    private bool NotesDue(DateTime now)
    {
        var rule = S.Notes.Nudge;
        int minute = now.Hour * 60 + now.Minute;
        return _notesStatus.Configured && rule.WorkDays.Contains(now.DayOfWeek) && minute >= rule.DueAfterMinutes;
    }

    private void UpdateNotesTile()
    {
        if (_dock?.Tile(PulseTiles.Note) is not { } tile) return;
        var st = _notesStatus;
        if (!st.Configured)
        {
            tile.SetUsage(0);
            tile.SetDot(null);
            tile.SetLabel(ShortName(PulseTiles.Note));
            return;
        }
        var now = DateTime.Now;
        bool due = NotesDue(now);
        if (!st.TasksWritten)
        {
            tile.SetUsage(0);
            tile.SetDot(due ? PulseTileView.Amber : null);
            tile.SetLabel(due ? Lang.T("Start", "ابدأ") : ShortName(PulseTiles.Note), due ? "Brush.Text" : "Brush.Text2");
            return;
        }
        tile.SetDot(null);
        bool tasksDone = st.TasksOpen == 0;
        bool logOpen = st.LogTotal > 0 && st.LogFilled < st.LogTotal;
        if (tasksDone && !logOpen)
        {
            tile.SetUsage(100, PulseTileView.Green);
            tile.SetLabel(FormattableString.Invariant($"{st.TasksDone}/{st.TasksTotal}"), "Brush.Text");
            return;
        }
        tile.SetUsage(100.0 * st.TasksDone / Math.Max(1, st.TasksTotal), tasksDone ? PulseTileView.Green : ThemeResources.Lap.Accent);
        bool morningLog = due && st.LogTotal > 0 && !st.MorningDone && now.Hour < 12;
        tile.SetLabel(morningLog || tasksDone
            ? Lang.T(FormattableString.Invariant($"Log {st.LogFilled}/{st.LogTotal}"), FormattableString.Invariant($"السجل {st.LogFilled}/{st.LogTotal}"))
            : FormattableString.Invariant($"{st.TasksDone}/{st.TasksTotal}"));
    }

    // ---- opening the notes --------------------------------------------------------------------

    /// <summary>The tile's click: setup first; then Before today or Today while tasks are due; the log in the morning; else the Notes window.</summary>
    private void OnNoteTile()
    {
        if (_notes is null) return;
        if (!_notes.Configured) { OpenNotesSetup(); return; }
        var st = _notesStatus = _notes.Status();
        if (!st.TasksWritten) { OpenTasks(); return; }
        if (st.LogTotal > 0 && !st.MorningDone && DateTime.Now.Hour < 12) { OpenNoteTemplate(NoteTemplate.LogId); return; }
        if (st.TasksOpen > 0) { OpenTasks(); return; }
        OpenNotesWindow();
    }

    private T ShowNote<T>(string key, Func<T> make) where T : NotesPanel
    {
        if (_noteWindows.TryGetValue(key, out var open) && open is T existing)
        {
            if (existing.WindowState == WindowState.Minimized) existing.WindowState = WindowState.Normal;
            Foreground.Activate(existing);
            return existing;
        }
        var w = make();
        w.Beside = () => _dock?.InnerEdge();
        _noteWindows[key] = w;
        w.Closed += (_, _) =>
        {
            if (_noteWindows.TryGetValue(key, out var x) && ReferenceEquals(x, w)) _noteWindows.Remove(key);
            NudgeTick();
        };
        w.Show();
        Foreground.Activate(w);
        ClearNudgeCard();
        return w;
    }

    /// <summary>Today's tasks: Before today first when the last days left open tasks and today has no entry.</summary>
    private void OpenTasks(string templateId = NoteTemplate.TasksId)
    {
        if (_notes is null) return;
        var template = S.Notes.Template(templateId) ?? S.Notes.Tasks;
        var doc = _notes.Read(_notes.PathOf(template.File));
        if (template.OpensWithCarryOver && doc is not null && CarryOverPlan.For(doc, _notes.Today) is not null && !_noteWindows.ContainsKey("today:" + templateId))
        {
            var before = ShowNote("before:" + templateId, () => new BeforeTodayWindow(_notes, templateId));
            before.Done -= OnBeforeDone;
            before.Done += OnBeforeDone;
            return;
        }
        if (_noteWindows.TryGetValue("before:" + templateId, out var pending)) { Foreground.Activate(pending); return; }
        ShowNote("today:" + templateId, () => new TodayWindow(_notes, templateId)
        {
            OpenLog = () => OpenNoteTemplate(NoteTemplate.LogId),
            OpenQuickNote = () => OpenNotesWindow(focusFree: true),
        });

        void OnBeforeDone() => Application.Current.Dispatcher.BeginInvoke(() => OpenTasks(templateId), DispatcherPriority.Background);
    }

    /// <summary>A template note by id: a checklist opens like Today's tasks, a form like the Daily log.</summary>
    private void OpenNoteTemplate(string id)
    {
        if (_notes is null) return;
        if (!_notes.Configured) { OpenNotesSetup(); return; }
        var t = S.Notes.Template(id);
        if (t is null) return;
        if (t.Kind == NoteTemplate.KindChecklist) OpenTasks(id);
        else if (t.Kind == NoteTemplate.KindFields) ShowNote("log:" + id, () => new LogWindow(_notes, id));
        else _notes.Open(_notes.PathOf(t.File));
    }

    private void OpenNotesWindow(bool focusFree = false)
    {
        if (_notes is null) return;
        var w = ShowNote("notes", () => new NotesWindow(_notes)
        {
            OpenTemplate = OpenNoteTemplate,
            EditTemplates = OpenNotesSetup,
            NewTemplate = OpenTemplateFromFile,
            FocusFree = focusFree,
        });
        if (focusFree && !w.FocusFree) { w.FocusFree = true; w.Reload(); }
    }

    private void OpenNotesSetup()
    {
        if (_notes is null) return;
        var w = ShowNote("setup", () => new NotesSetupWindow(_notes) { NewTemplate = OpenTemplateFromFile });
        w.Saved -= OnNotesSetupSaved;
        w.Saved += OnNotesSetupSaved;
    }

    private void OnNotesSetupSaved() => Application.Current.Dispatcher.BeginInvoke(() =>
    {
        OnNotesSettingsChanged();
        if (_notes?.Configured == true && !_noteWindows.ContainsKey("notes")) OpenNotesWindow();
    }, DispatcherPriority.Background);

    private void OpenTemplateFromFile()
    {
        if (_notes is null) return;
        if (!_notes.Configured) { OpenNotesSetup(); return; }
        var w = ShowNote("from-file", () => new TemplateFromFileWindow(_notes));
        w.Added -= OnTemplateAdded;
        w.Added += OnTemplateAdded;
    }

    private void OnTemplateAdded(NoteTemplate t) => Application.Current.Dispatcher.BeginInvoke(() =>
    {
        OnNotesSettingsChanged();
        foreach (var w in _noteWindows.Values.ToList()) w.Reload();
    }, DispatcherPriority.Background);

    // ---- the tile's card ----------------------------------------------------------------------

    private FrameworkElement NotesCard()
    {
        if (_notes is null || !_notes.Configured)
            return PulseCards.Card(PulseCards.Head("lap-note", Lang.T("Notes", "الملاحظات")),
                PulseCards.Body(Lang.T("Today's tasks, a daily log and quick notes, written into your own notes folder (Obsidian or any folder). Click to set it up.", "مهام اليوم وسجل يومي وملاحظات سريعة، تُكتب في مجلد ملاحظاتك (Obsidian أو أي مجلد). انقر لإعدادها.")));
        var st = _notesStatus;
        var s = S.Notes;
        var rows = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
        string tasks = !st.TasksWritten
            ? st.LeftFromBefore > 0 && st.LeftDay is { } day
                ? Lang.T($"Not started · {st.LeftFromBefore} left from {NoteDays.Name(day)}", $"لم يبدأ · {st.LeftFromBefore} متبقية من {NoteDays.Name(day)}")
                : Lang.T("Not started", "لم يبدأ")
            : Lang.T($"{st.TasksDone} of {st.TasksTotal} done", $"أُنجز {st.TasksDone} من {st.TasksTotal}");
        rows.Children.Add(CardRow(Lang.T("Today's tasks", "مهام اليوم"), tasks, !st.TasksWritten && NotesDue(DateTime.Now) ? PulseTileView.Amber : st.TasksWritten && st.TasksOpen == 0 ? PulseTileView.Green : null, () => OpenTasks()));
        if (s.Log.Fields.Count > 0)
            rows.Children.Add(CardRow(Lang.T("Daily log", "السجل اليومي"), Lang.T($"{st.LogFilled} of {st.LogTotal}", $"{st.LogFilled} من {st.LogTotal}"), st.LogTotal > 0 && st.LogFilled == st.LogTotal ? PulseTileView.Green : null, () => OpenNoteTemplate(NoteTemplate.LogId)));
        if (s.NormalNotes.Count > 0)
        {
            var first = s.NormalNotes[0];
            rows.Children.Add(CardRow(Path.GetFileNameWithoutExtension(first), Lang.T($"{st.NormalOpen} open", $"{st.NormalOpen} مفتوحة"), null, () => _notes.Open(_notes.PathOf(first))));
        }
        int waiting = _notes.Inbox.Count;
        rows.Children.Add(CardRow(Lang.T("Free note", "ملاحظة حرة"), waiting > 0 ? Lang.T($"{waiting} waiting", $"{waiting} تنتظر") : Lang.T("Write one", "اكتب واحدة"), null, () => OpenNotesWindow(focusFree: true)));
        var sent = _notes.SentToSecondMe.Recent(DateTime.Now);
        if (sent.Count > 0)
        {
            int toSort = sent.Count(n => _notes.SecondMe.Note(n.File)?.State == "to sort");
            rows.Children.Add(CardRow("Second Me", toSort > 0 ? Lang.T($"{toSort} to sort", $"{toSort} للفرز") : Lang.T($"{sent.Count} sent", $"{sent.Count} أُرسلت"), toSort > 0 ? PulseTileView.Amber : null, () => OpenNotesWindow()));
        }
        var card = PulseCards.Card(PulseCards.Head("lap-note", Lang.T("Notes", "الملاحظات"), NoteDays.Short(_notes.Today)), rows,
            PulseCards.Note(Lang.T("Click a line to open it, or the tile for what's due.", "انقر سطرًا لفتحه، أو المربع لما حان وقته.")));
        DockWindow.MarkInteractive(card);
        return card;
    }

    private static FrameworkElement CardRow(string name, string state, Color? dot, Action click)
    {
        var row = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(8, 6, 8, 6), Margin = new Thickness(-8, 0, -8, 0), Background = Brushes.Transparent, Cursor = Cursors.Hand };
        var dock = new DockPanel();
        var right = new TextBlock { Text = state, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
        right.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text2");
        DockPanel.SetDock(right, Dock.Right);
        dock.Children.Add(right);
        var mark = new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(4), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        if (dot is { } c) mark.Background = new SolidColorBrush(c);
        else mark.SetResourceReference(Border.BackgroundProperty, "Brush.Line");
        DockPanel.SetDock(mark, Dock.Left);
        dock.Children.Add(mark);
        dock.Children.Add(new TextBlock { Text = name, FontSize = 13, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
        row.Child = dock;
        row.MouseEnter += (_, _) => row.SetResourceReference(Border.BackgroundProperty, "Brush.Line");
        row.MouseLeave += (_, _) => row.Background = Brushes.Transparent;
        row.MouseLeftButtonUp += (_, e) => { e.Handled = true; click(); };
        System.Windows.Automation.AutomationProperties.SetName(row, name + ", " + state);
        return row;
    }

    // ---- nudges -------------------------------------------------------------------------------

    private bool NoteInUse(string templateId)
    {
        foreach (var (key, w) in _noteWindows)
        {
            bool match = templateId == NoteTemplate.TasksId ? key is "today:tasks" or "before:tasks" : key == "log:" + templateId;
            if (match && w.IsVisible && DateTime.Now - w.LastUsed < TimeSpan.FromMinutes(10)) return true;
        }
        return false;
    }

    private void NudgeTick()
    {
        if (_planner is null || _signals is null || _notes is null) return;
        // Read the files again each minute too (a new day, a file changed while unwatched).
        if (DateTime.Now - _statusAt > TimeSpan.FromMinutes(1) || DateTime.Now.Date != _statusAt.Date)
        {
            _notesStatus = _notes.Status();
            _statusAt = DateTime.Now;
            if (_dock?.CardTile == PulseTiles.Note) _dock.RefreshCard();
        }
        var parts = NotesDay.Parts(_notesStatus, S.Notes);
        IReadOnlyList<NudgeAction> actions;
        try { actions = _planner.Tick(_signals, parts); }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
        {
            Log.Warn($"Pulse Notes nudges: {ex.Message}");
            return;
        }
        foreach (var a in actions) Do(a);
        KeepCardInStep();
        UpdateNotesTile();
        SecondMeTick();
    }

    private void Do(NudgeAction a)
    {
        switch (a.Kind)
        {
            case NudgeKind.Clear:
                foreach (var id in a.Parts) _toasts.Remove(Tag(id));
                if (!_planner!.State.Shown.Any(id => id != NudgeParts.Close)) ClearNudgeCard();
                break;
            case NudgeKind.Toast:
            {
                var (title, body) = Words(a);
                ClearNudgeCard();
                if (!_toasts.Show(Tag(a.Parts[0]), title, body,
                    [(Lang.T("Open", "فتح"), "open"), (Lang.T("Snooze 30 min", "غفوة ٣٠ دقيقة"), "snooze"), (Lang.T("Not today", "ليس اليوم"), "off")]))
                    ShowNudgeCard(title, body, a.Parts); // Windows refused: Pulse's own card carries it
                break;
            }
            case NudgeKind.Glow:
            {
                var (title, body) = Words(a);
                foreach (var id in a.Parts) _toasts.Remove(Tag(id));
                ShowNudgeCard(title, body, a.Parts);
                break;
            }
            case NudgeKind.CloseTheDay:
            {
                var (title, body) = Words(a);
                if (!_toasts.Show(Tag(NudgeParts.Close), title, body, [(Lang.T("Close the day", "أغلق اليوم"), "close"), (Lang.T("In 20 min", "بعد ٢٠ دقيقة"), "later")], "close"))
                    ShowNudgeCard(title, body, a.Parts);
                break;
            }
        }
    }

    private static string Tag(string part) => part == NudgeParts.Close ? "close" : "morning";

    /// <summary>The words for a rung (§8.4): counts, never guilt.</summary>
    private (string Title, string Body) Words(NudgeAction a)
    {
        var st = _notesStatus;
        string left = st.LeftDay is { } day && st.LeftFromBefore > 0 ? NoteDays.Name(day) : "";
        bool tasks = a.Parts.Contains(NudgeParts.Tasks), log = a.Parts.Contains(NudgeParts.Morning);
        if (a.Kind == NudgeKind.CloseTheDay)
            return st.TasksOpen > 0
                ? (Lang.T($"Close the day: {st.TasksOpen} tasks not ticked", $"أغلق اليوم: {st.TasksOpen} مهام لم تُؤشَّر"), Lang.T("Tick what you did, and add today's fasting and food.", "أشّر على ما أنجزته، وأضف صيام اليوم وطعامه."))
                : (Lang.T("Close the day", "أغلق اليوم"), Lang.T("Add today's fasting and food.", "أضف صيام اليوم وطعامه."));
        if (a.Rung >= 3 && tasks)
        {
            var now = DateTime.Now;
            int next = (now.Hour * 60 + now.Minute + 29) / 30 * 30;
            return (Lang.T($"It's almost {TimeText.Short(next)}, no list yet", $"الساعة تقارب {TimeText.Short(next)}، ولا قائمة بعد"), Lang.T("Pick, add, go.", "اختر، أضف، انطلق."));
        }
        if (a.Rung == 2)
            return tasks
                ? (Lang.T("Still no list for today", "لا قائمة لليوم بعد"), left.Length > 0 ? Lang.T($"{st.LeftFromBefore} from {left} are waiting.", $"{st.LeftFromBefore} من {left} بانتظارك.") : Lang.T("A minute is enough.", "دقيقة تكفي."))
                : (Lang.T("This morning's log is still open", "سجل هذا الصباح ما زال مفتوحًا"), Lang.T("Last night's sleep, steps and screen time.", "نوم الليلة الماضية والخطوات ووقت الشاشة."));
        if (tasks && log)
            return (Lang.T("Start your day: tasks and log", "ابدأ يومك: المهام والسجل"),
                left.Length > 0 ? Lang.T($"{st.LeftFromBefore} tasks left from {left}, and last night's sleep. About a minute.", $"{st.LeftFromBefore} مهام متبقية من {left}، ونوم الليلة الماضية. دقيقة تقريبًا.") : Lang.T("Today's tasks and last night's sleep. About a minute.", "مهام اليوم ونوم الليلة الماضية. دقيقة تقريبًا."));
        if (tasks)
            return (Lang.T("Write today's tasks", "اكتب مهام اليوم"), left.Length > 0 ? Lang.T($"{st.LeftFromBefore} left from {left}. About a minute.", $"{st.LeftFromBefore} متبقية من {left}. دقيقة تقريبًا.") : Lang.T("About a minute.", "دقيقة تقريبًا."));
        return (Lang.T("Fill in this morning's log", "املأ سجل هذا الصباح"), Lang.T("Last night's sleep, steps and screen time. About a minute.", "نوم الليلة الماضية والخطوات ووقت الشاشة. دقيقة تقريبًا."));
    }

    private void OnToastClicked(string argument)
    {
        if (argument.StartsWith("sm-", StringComparison.Ordinal))
        {
            OnSecondMeToastClicked(argument);
            return;
        }
        if (_planner is null) return;
        var now = DateTime.Now;
        var shown = _planner.State.Shown.Where(id => id != NudgeParts.Close).ToList();
        switch (argument)
        {
            case "snooze": _planner.Snooze(shown, TimeSpan.FromMinutes(30), now); _toasts.Remove("morning"); break;
            case "off": _planner.NotToday(shown, now); _toasts.Remove("morning"); break;
            case "later": _planner.Snooze([NudgeParts.Close], TimeSpan.FromMinutes(20), now); _toasts.Remove("close"); break;
            case "close": OpenTasks(); break;
            default: OpenDueNote(); break;
        }
        NudgeTick();
    }

    /// <summary>"Open" on a nudge: the tasks when they are due, else the log.</summary>
    private void OpenDueNote()
    {
        if (_notes is null) return;
        _notesStatus = _notes.Status();
        if (!_notesStatus.TasksWritten) OpenTasks();
        else OpenNoteTemplate(NoteTemplate.LogId);
    }

    private void ShowNudgeCard(string title, string body, IReadOnlyList<string> parts)
    {
        ClearNudgeCard();
        if (_smCard is not null)
        {
            // Pulse Notes' own nudge comes first; Second Me's comes back after it.
            _smPlanner?.Forget(_smCardIds);
            ClearSecondMeCard();
        }
        _cardParts = parts;
        _cardHiddenAway = false;
        _dock?.SetGlow(true);
        _nudgeCard = new NudgeCard(title, body, () => _dock?.InnerEdge(),
            open: () => { ClearNudgeCard(); OpenDueNote(); },
            snooze: () => { ClearNudgeCard(); _planner?.Snooze(parts, TimeSpan.FromMinutes(30), DateTime.Now); },
            notToday: () => { ClearNudgeCard(); _planner?.NotToday(parts, DateTime.Now); NudgeTick(); });
        _nudgeCard.Closed += (_, _) => _nudgeCard = null;
        if (_signals is { } s && (s.Busy || s.SinceLastInput > NudgePlanner.PresentWithin)) _cardHiddenAway = true;
        else _nudgeCard.Show();
    }

    private void ClearNudgeCard()
    {
        _dock?.SetGlow(_smCard is not null);
        _cardParts = [];
        _cardHiddenAway = false;
        var card = _nudgeCard;
        _nudgeCard = null;
        card?.Close();
    }

    /// <summary>The card hides while the user is away or busy and comes back when they return; it goes when its parts are done or a note opens.</summary>
    private void KeepCardInStep()
    {
        if (_nudgeCard is null || _signals is null) return;
        var parts = NotesDay.Parts(_notesStatus, S.Notes).ToDictionary(p => p.Id);
        if (_cardParts.All(id => parts.TryGetValue(id, out var p) && p.Done) || _cardParts.Any(id => NoteInUse(NudgeParts.TemplateOf(id))))
        {
            ClearNudgeCard();
            return;
        }
        bool away = _signals.Busy || _signals.SinceLastInput > NudgePlanner.PresentWithin;
        if (away && !_cardHiddenAway) { _cardHiddenAway = true; _nudgeCard.Hide(); }
        else if (!away && _cardHiddenAway) { _cardHiddenAway = false; _nudgeCard.Show(); _nudgeCard.Place(); }
    }

    private static NudgeDay? LoadNudgeDay()
    {
        try { return File.Exists(NudgesPath) ? JsonSerializer.Deserialize<NudgeDay>(File.ReadAllText(NudgesPath)) : null; }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { return null; }
    }

    private static void SaveNudgeDay(NudgeDay day)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(NudgesPath)!);
            var tmp = NudgesPath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(day));
            File.Move(tmp, NudgesPath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Warn($"Pulse Notes could not save the nudge state: {ex.Message}"); }
    }
}
