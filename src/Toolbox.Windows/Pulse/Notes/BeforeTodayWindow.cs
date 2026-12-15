using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Toolbox.Core.Pulse.Notes;
using Toolbox.Windows.Home;
using Toolbox.Windows.Theme;

namespace Toolbox.Windows.Pulse.Notes;

/// <summary>
/// "Before today" (§5.2): what the last work day left open, and, folded, the rest of the week.
/// Nothing is ticked for the user. Confirming brings the ticked tasks into today's new entry, marks
/// them moved where they were, and marks dropped the ones the user saw and left; all in one write.
/// Closing without confirming writes nothing.
/// </summary>
internal sealed class BeforeTodayWindow : NotesPanel
{
    private readonly HashSet<LineKey> _picked = [];
    private CarryOverPlan? _plan;
    private readonly string _templateId;
    private DateOnly _day;
    private bool _foldOpen;
    private Button? _go;

    public BeforeTodayWindow(NotesService notes, string templateId = NoteTemplate.TasksId) : base(notes, 440)
    {
        _templateId = templateId;
        _day = notes.Today;
        Reload();
    }

    /// <summary>Today's entry was written (or appeared in Obsidian): the Today window comes next.</summary>
    public event Action? Done;

    private NoteTemplate Form => Notes.Settings.Template(_templateId) ?? Notes.Settings.Tasks;

    private string? FilePath => Notes.PathOf(Form.File);

    protected override string Mark => "lap-history";

    protected override string Heading => Lang.T("Before today", "قبل اليوم");

    protected override string? Subheading => Lang.T("Pick what to bring to today. Nothing is picked for you.", "اختر ما تنقله إلى اليوم. لا يُختار شيء نيابةً عنك.");

    public override void Reload()
    {
        _day = Notes.Today;
        var doc = Notes.Read(FilePath);
        _plan = doc is null ? null : CarryOverPlan.For(doc, _day);
        if (_plan is null)
        {
            // Today's entry exists now (written in Obsidian) or nothing is left: go straight to Today.
            Dispatcher.BeginInvoke(() => { if (IsLoaded || IsVisible) { Done?.Invoke(); Close(); } });
            return;
        }
        // Keep only picks that are still offered.
        var offered = _plan.LastDayOpen.Concat(_plan.Earlier).Select(t => t.Key).ToHashSet();
        _picked.IntersectWith(offered);
        Render();
    }

    protected override void Build(StackPanel body)
    {
        if (_plan is not { } plan) return;
        if (plan.LastDayOpen.Count > 0 && plan.LastDay is { } last)
        {
            body.Children.Add(Section(Lang.T("Not done on ", "لم يُنجز يوم ") + NoteDays.Long(last.Date)));
            var list = new StackPanel();
            foreach (var t in plan.LastDayOpen) list.Children.Add(Row(t, null));
            body.Children.Add(Card(list));
        }
        if (plan.Earlier.Count > 0)
        {
            var toggle = new Button { Style = SettingsPage.Res("Lap.Chip"), Height = 30, Margin = new Thickness(0, 12, 0, 6), HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left };
            var head = new DockPanel();
            head.Children.Add(SettingsPage.Glyph(_foldOpen ? "lap-chev-up" : "lap-chev-down", 14).With(g => { g.Margin = new Thickness(0, 0, 8, 0); DockPanel.SetDock(g, Dock.Left); }));
            head.Children.Add(new TextBlock { Text = Lang.T($"Earlier this week · {plan.Earlier.Count} not done", $"في وقت سابق هذا الأسبوع · {plan.Earlier.Count} لم يُنجز"), VerticalAlignment = VerticalAlignment.Center });
            toggle.Content = head;
            toggle.Click += (_, _) => { _foldOpen = !_foldOpen; Render(); };
            body.Children.Add(toggle);
            if (_foldOpen)
            {
                var list = new StackPanel();
                foreach (var t in plan.Earlier) list.Children.Add(Row(t, t.Entry.Date));
                var card = Card(list);
                Motion.FromTo(card, OpacityProperty, 0, 1, 180);
                body.Children.Add(card);
            }
        }
        int n = _picked.Count;
        var footer = new DockPanel { Margin = new Thickness(0, 14, 0, 0), LastChildFill = false };
        var go = _go = SettingsPage.Button(GoText(n), Confirm, accent: true);
        DockPanel.SetDock(go, Dock.Right);
        footer.Children.Add(go);
        footer.Children.Add(SettingsPage.Button(NotesService.OpenLabel, () => Notes.Open(FilePath), ghost: true));
        body.Children.Add(footer);
        body.Children.Add(Muted(Lang.T("What you don't pick is marked dropped in the note; the rest of the file stays as you wrote it.", "ما لا تختاره يُعلَّم «متروكًا» في الملاحظة؛ ويبقى باقي الملف كما كتبته."), 11).With(t => t.Margin = new Thickness(4, 8, 4, 0)));
    }

    private FrameworkElement Row(TaskItem task, DateOnly? day)
    {
        var row = new DockPanel { Margin = new Thickness(6, 3, 8, 3), MinHeight = 32, Background = System.Windows.Media.Brushes.Transparent, Cursor = Cursors.Hand };
        var check = new NoteCheck(_picked.Contains(task.Key)) { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 8, 0) };
        System.Windows.Automation.AutomationProperties.SetName(check, task.Line.Text);
        check.Click += (_, _) => Pick(task.Key, check.IsChecked == true);
        DockPanel.SetDock(check, Dock.Left);
        row.Children.Add(check);
        if (day is { } d)
        {
            var when = Ltr(NoteDays.Short(d), 11.5, "Brush.Text3");
            when.FlowDirection = Lang.Flow;
            when.VerticalAlignment = VerticalAlignment.Center;
            when.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(when, Dock.Right);
            row.Children.Add(when);
        }
        row.Children.Add(Text(task.Line.Text, 13.5).With(t => t.VerticalAlignment = VerticalAlignment.Center));
        row.MouseLeftButtonUp += (_, e) =>
        {
            if (e.OriginalSource is DependencyObject o && IsInside(o, check)) return;
            check.IsChecked = check.IsChecked != true;
            Pick(task.Key, check.IsChecked == true);
        };
        return row;
    }

    private static bool IsInside(DependencyObject o, DependencyObject container)
    {
        for (var p = o; p is not null; p = System.Windows.Media.VisualTreeHelper.GetParent(p))
            if (p == container) return true;
        return false;
    }

    private static string GoText(int n) => n == 0 ? Lang.T("Start today fresh", "ابدأ اليوم من جديد") : Lang.T($"Bring {n} to today", $"انقل {n} إلى اليوم");

    private void Pick(LineKey key, bool on)
    {
        if (on) _picked.Add(key); else _picked.Remove(key);
        if (_go is not null) _go.Content = GoText(_picked.Count); // no re-render, so the tick's motion plays
    }

    private void Confirm()
    {
        if (_plan is not { } plan || FilePath is not { } path) return;
        var template = Form;
        // In the order shown: the last work day, then the week.
        var picked = plan.LastDayOpen.Concat(plan.Earlier).Where(t => _picked.Contains(t.Key)).Select(t => t.Key).ToList();
        var result = Notes.Write(path, plan.Confirm(picked, _foldOpen, template.HeaderHasTime), template.FileHeader, _day);
        if (result.Status == WriteStatus.Written || result.Status == WriteStatus.Unchanged)
        {
            Done?.Invoke();
            Close();
        }
    }
}
