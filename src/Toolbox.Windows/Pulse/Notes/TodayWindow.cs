using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Toolbox.Core.Pulse.Notes;
using Toolbox.Windows.Home;
using Toolbox.Windows.Theme;

namespace Toolbox.Windows.Pulse.Notes;

/// <summary>Day names for the notes windows (Western digits stay in the dates).</summary>
internal static class NoteDays
{
    private static readonly string[] En = ["Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat"];
    private static readonly string[] Ar = ["الأحد", "الاثنين", "الثلاثاء", "الأربعاء", "الخميس", "الجمعة", "السبت"];
    private static readonly string[] EnLong = ["Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday"];

    public static string Short(DateOnly d) => (Lang.IsArabic ? Ar : En)[(int)d.DayOfWeek] + " " + TimeText.DayMonth(d);

    /// <summary>"Thursday" or "الخميس" (for the nudges' words).</summary>
    public static string Name(DateOnly d) => (Lang.IsArabic ? Ar : EnLong)[(int)d.DayOfWeek];

    /// <summary>"Monday 23/11".</summary>
    public static string Long(DateOnly d) => Name(d) + " " + TimeText.DayMonth(d);
}

/// <summary>
/// Today's tasks (§5.3): only today's entry, a ring with how many are done, tick (the finish time is
/// written), untick, click a time to change it, and add a task with Enter. Every action writes the
/// file at once through the safe writer; the window always shows what is on disk.
/// </summary>
internal sealed class TodayWindow : NotesPanel
{
    private readonly string _templateId;
    private DateOnly _day;
    private NoteDoc? _doc;
    private LineKey? _editing;
    private int _editMinutes;
    private int? _animateTick;
    private string? _animateNew;
    private bool _focusAdd = true;
    private string _draft = "";

    public TodayWindow(NotesService notes, string templateId = NoteTemplate.TasksId) : base(notes, 420)
    {
        _templateId = templateId;
        _day = notes.Today;
        Reload();
    }

    /// <summary>The small link to the old Quick note (until the Notes window takes it over).</summary>
    public Action? OpenQuickNote { get; set; }

    /// <summary>Opens the daily log.</summary>
    public Action? OpenLog { get; set; }

    protected override string Mark => "lap-check";

    protected override string Heading => _templateId == NoteTemplate.TasksId ? Lang.T("Today's tasks", "مهام اليوم") : Lang.IsArabic && Form.NameAr is { Length: > 0 } ar ? ar : Form.Name;

    protected override string? Subheading => NoteDays.Long(_day);

    private NoteTemplate Form => Notes.Settings.Template(_templateId) ?? Notes.Settings.Tasks;

    private string? FilePath => Notes.PathOf(Form.File);

    public override void Reload()
    {
        var today = Notes.Today;
        if (today != _day)
        {
            _day = today;
            _editing = null;
            ShowNotice(Lang.T("It's a new day. Shown again for today.", "إنه يوم جديد. عُرضت من جديد لليوم."));
            return;
        }
        Render();
    }

    private List<TaskItem> Tasks()
    {
        _doc = Notes.Read(FilePath);
        if (_doc?.EntryOn(_day) is not { } entry) return [];
        return TaskLog.Tasks(_doc, entry).ToList();
    }

    protected override FrameworkElement? HeaderTrailing()
    {
        var tasks = Tasks().Where(t => t.Line.Mark is TaskMark.Open or TaskMark.Done).ToList();
        if (tasks.Count == 0) return null;
        var ring = Ring(tasks.Count(t => t.Line.Mark == TaskMark.Done), tasks.Count);
        ring.ToolTip = Lang.T($"{tasks.Count(t => t.Line.Mark == TaskMark.Done)} of {tasks.Count} done", $"أُنجز {tasks.Count(t => t.Line.Mark == TaskMark.Done)} من {tasks.Count}");
        return ring;
    }

    protected override void Build(StackPanel body)
    {
        var tasks = Tasks();
        var list = new StackPanel();
        int row = 0;
        foreach (var task in tasks)
        {
            list.Children.Add(TaskRow(task, row));
            if (_editing is { } k && k == task.Key && task.Line.Finished is not null) list.Children.Add(TimePanel(task));
            row++;
        }
        if (tasks.Count == 0)
            list.Children.Add(Muted(_doc?.EntryOn(_day) is null
                ? Lang.T("No list for today yet. Add the first task below; the date and time are written for you.", "لا قائمة لليوم بعد. أضف أول مهمة أدناه؛ يُكتب التاريخ والوقت تلقائيًا.")
                : Lang.T("Today's list is empty. Add a task below.", "قائمة اليوم فارغة. أضف مهمة أدناه."), 12.5).With(t => t.Margin = new Thickness(10, 8, 10, 8)));
        body.Children.Add(Card(list));

        if (tasks.Any(t => t.Line.Mark == TaskMark.Done))
            body.Children.Add(Muted(Lang.T("Ticked late? Click a time to set when you really finished.", "علّمتها متأخرًا؟ انقر على الوقت لتحديد متى أنهيتها فعلًا."), 11.5).With(t => t.Margin = new Thickness(4, 8, 4, 0)));

        // Add a task: Enter adds, and the box keeps the focus for the next one.
        var add = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };
        var box = SettingsPage.TextBox(_draft);
        box.Height = 36;
        box.Tag = Lang.T("Add a task…", "أضف مهمة…");
        System.Windows.Automation.AutomationProperties.SetName(box, Lang.T("Add a task", "إضافة مهمة"));
        var button = SettingsPage.Button(Lang.T("Add", "إضافة"), () => Add(box.Text), accent: true);
        button.Margin = new Thickness(8, 0, 0, 0);
        DockPanel.SetDock(button, Dock.Right);
        add.Children.Add(button);
        add.Children.Add(box);
        box.TextChanged += (_, _) => _draft = box.Text;
        box.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            Add(box.Text);
        };
        if (_focusAdd) box.Loaded += (_, _) => { if (IsActive || !IsLoaded) { box.Focus(); box.CaretIndex = box.Text.Length; } };
        body.Children.Add(add);
        body.Children.Add(Muted(Lang.T("Editing or deleting a task's words happens in the note itself.", "تعديل نص المهمة أو حذفها يتم في الملاحظة نفسها."), 11).With(t => t.Margin = new Thickness(4, 6, 4, 0)));

        // Footer: open the file, the daily log, the old quick note.
        var foot = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        foot.Children.Add(SettingsPage.Button(NotesService.OpenLabel, () => Notes.Open(FilePath), ghost: true).With(b => b.Margin = new Thickness(0, 0, 8, 0)));
        if (OpenLog is { } log) foot.Children.Add(SettingsPage.Button(Lang.T("Daily log", "السجل اليومي"), log, ghost: true).With(b => b.Margin = new Thickness(0, 0, 8, 0)));
        if (OpenQuickNote is { } quick) foot.Children.Add(SettingsPage.Button(Lang.T("Quick note", "ملاحظة سريعة"), quick, ghost: true));
        body.Children.Add(foot);
        _animateTick = null;
        _animateNew = null;
    }

    private FrameworkElement TaskRow(TaskItem task, int row)
    {
        var line = task.Line;
        bool done = line.Mark == TaskMark.Done;
        var grid = new DockPanel { Margin = new Thickness(6, 3, 8, 3), MinHeight = 34 };
        bool animate = _animateTick == row;
        if (line.Mark is TaskMark.Open or TaskMark.Done)
        {
            var check = new NoteCheck(done && !animate) { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 8, 0) };
            System.Windows.Automation.AutomationProperties.SetName(check, line.Title);
            check.Click += (_, _) => Toggle(task, row);
            if (animate && done) check.Loaded += (_, _) => check.IsChecked = true;
            DockPanel.SetDock(check, Dock.Left);
            grid.Children.Add(check);
        }
        else
        {
            var mark = Ltr(line.Mark switch { TaskMark.Moved => "→", TaskMark.Dropped => "–", _ => "[" + line.MarkChar + "]" }, 13, "Brush.Text3");
            mark.Width = 26;
            mark.Margin = new Thickness(2, 0, 8, 0);
            mark.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(mark, Dock.Left);
            grid.Children.Add(mark);
        }
        if (line.Finished is { } finished)
        {
            var stamp = new Button { Style = SettingsPage.Res("Lap.Chip"), Height = 26, Padding = new Thickness(8, 0, 8, 0), Content = TimeText.Stamp(finished), FlowDirection = FlowDirection.LeftToRight, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, ToolTip = Lang.T("Change when it was finished", "تغيير وقت الإنهاء") };
            stamp.Click += (_, _) =>
            {
                _editing = _editing == task.Key ? null : task.Key;
                _editMinutes = finished;
                _focusAdd = false;
                Render();
            };
            DockPanel.SetDock(stamp, Dock.Right);
            grid.Children.Add(stamp);
            if (animate)
            {
                var move = new TranslateTransform(4, 0);
                stamp.RenderTransform = move;
                stamp.Opacity = 0;
                stamp.Loaded += (_, _) => { Motion.FromTo(stamp, OpacityProperty, 0, 1, 160); Motion.To(move, TranslateTransform.XProperty, 0, 160); };
            }
        }
        var text = Text(line.Title.Length == 0 ? " " : line.Title, 13.5);
        text.VerticalAlignment = VerticalAlignment.Center;
        if (done || line.Mark is TaskMark.Moved or TaskMark.Dropped)
        {
            text.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text3");
            if (done) text.TextDecorations = TextDecorations.Strikethrough;
        }
        grid.Children.Add(text);
        if (_animateNew is { } added && line.Title == added && row == CountTasks() - 1)
        {
            var move = new TranslateTransform(0, 6);
            grid.RenderTransform = move;
            grid.Loaded += (_, _) => { Motion.FromTo(grid, OpacityProperty, 0, 1, 180); Motion.To(move, TranslateTransform.YProperty, 0, 180); };
        }
        return grid;
    }

    private int CountTasks() => _doc?.EntryOn(_day) is { } e ? TaskLog.Tasks(_doc, e).Count : 0;

    /// <summary>The panel under a task to change its finish time: the time in large print, steps, and a typed time.</summary>
    private FrameworkElement TimePanel(TaskItem task)
    {
        var panel = new StackPanel { Margin = new Thickness(40, 2, 10, 10) };
        var big = new TextBlock { Text = TimeText.Stamp(_editMinutes), FontSize = 26, FontWeight = FontWeights.SemiBold, FlowDirection = FlowDirection.LeftToRight, HorizontalAlignment = Lang.IsArabic ? HorizontalAlignment.Right : HorizontalAlignment.Left };
        big.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text");
        panel.Children.Add(big);
        var steps = new WrapPanel { Margin = new Thickness(0, 6, 0, 0), FlowDirection = FlowDirection.LeftToRight };
        foreach (var (label, by) in new[] { ("−1 h", -60), ("−15", -15), ("−5", -5), ("+5", 5), ("+15", 15) })
            steps.Children.Add(Chip(label, () => { _editMinutes = ((_editMinutes + by) % 1440 + 1440) % 1440; big.Text = TimeText.Stamp(_editMinutes); }));
        panel.Children.Add(steps);
        var row = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
        var typed = SettingsPage.TextBox("", 110);
        typed.Height = 32;
        typed.FlowDirection = FlowDirection.LeftToRight;
        typed.ToolTip = Lang.T("Type a time: 945, 2:10p", "اكتب وقتًا: 945، 2:10p");
        System.Windows.Automation.AutomationProperties.SetName(typed, Lang.T("Type a time", "اكتب وقتًا"));
        void FromTyped()
        {
            if (TimeText.Parse(typed.Text, _editMinutes) is { } m) { _editMinutes = m; big.Text = TimeText.Stamp(m); }
        }
        typed.TextChanged += (_, _) => FromTyped();
        typed.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; FromTyped(); Save(task); } };
        DockPanel.SetDock(typed, Dock.Left);
        row.Children.Add(typed);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(SettingsPage.Button(Lang.T("Cancel", "إلغاء"), () => { _editing = null; Render(); }, ghost: true).With(b => b.Margin = new Thickness(0, 0, 6, 0)));
        buttons.Children.Add(SettingsPage.Button(Lang.T("Save", "حفظ"), () => Save(task), accent: true));
        row.Children.Add(buttons);
        panel.Children.Add(row);
        Motion.FromTo(panel, OpacityProperty, 0, 1, 160);
        return panel;
    }

    protected override void OnEscape()
    {
        if (_editing is not null)
        {
            _editing = null;
            Render();
            return;
        }
        base.OnEscape();
    }

    private void Save(TaskItem task)
    {
        _editing = null;
        if (FilePath is { } path) Notes.Write(path, NoteEdits.Retime(task.Key, _editMinutes), Form.FileHeader, _day);
        Render();
    }

    private void Toggle(TaskItem task, int row)
    {
        if (FilePath is not { } path) return;
        _focusAdd = false;
        if (task.Line.Mark == TaskMark.Done)
            Notes.Write(path, NoteEdits.Untick(task.Key), Form.FileHeader, _day);
        else
        {
            _animateTick = row;
            var now = Notes.Now;
            Notes.Write(path, NoteEdits.Tick(task.Key, now.Hour * 60 + now.Minute), Form.FileHeader, _day);
        }
        Render();
    }

    private void Add(string text)
    {
        var words = text.Trim();
        if (words.Length == 0 || FilePath is not { } path) return;
        var result = Notes.Write(path, NoteEdits.AddTask(words, Form.HeaderHasTime), Form.FileHeader, _day);
        if (result.Ok)
        {
            _draft = "";
            _animateNew = TaskLine.Parse(TaskLine.New(words))!.Title;
        }
        _focusAdd = true;
        Render();
    }
}
