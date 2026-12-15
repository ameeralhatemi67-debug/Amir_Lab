using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Toolbox.Core.Pulse.Notes;
using Toolbox.Windows.Home;
using Toolbox.Windows.Theme;

namespace Toolbox.Windows.Pulse.Notes;

/// <summary>
/// The daily log (§6) for any fields template: today only, the morning part (what is asked now)
/// and the end-of-day part, each field labelled with the day it is about. Every change patches its
/// own line at once (text 600 ms after typing stops, times when the wheel's Done is pressed).
/// </summary>
internal sealed class LogWindow : NotesPanel
{
    private readonly string _templateId;
    private readonly List<DispatcherTimer> _pending = [];
    private DateOnly _day;
    private NoteDoc? _doc;
    private string _seen = "";
    private bool _secondSleep;

    public LogWindow(NotesService notes, string templateId = NoteTemplate.LogId) : base(notes, 440)
    {
        _templateId = templateId;
        _day = notes.Today;
        Closed += (_, _) => FlushPending();
        Reload();
    }

    private NoteTemplate Form => Notes.Settings.Template(_templateId) ?? Notes.Settings.Log;

    private string? FilePath => Notes.PathOf(Form.File);

    protected override string Mark => "lap-note";

    protected override string Heading => Lang.IsArabic && Form.NameAr is { Length: > 0 } ar ? ar : Form.Name;

    protected override string? Subheading => NoteDays.Long(_day);

    public override void Reload()
    {
        var today = Notes.Today;
        if (today != _day)
        {
            _day = today;
            _seen = "";
            ShowNotice(Lang.T("It's a new day. Shown again for today.", "إنه يوم جديد. عُرضت من جديد لليوم."));
            return;
        }
        // The window's own writes (and Obsidian saving the same text) don't rebuild it, so typing keeps its place.
        var doc = Notes.Read(FilePath);
        var hash = doc is null ? "" : NoteWriter.Hash(doc.Text.ToBytes());
        if (hash == _seen && _seen.Length > 0) return;
        _seen = hash;
        Render();
    }

    private Dictionary<string, (int Index, FieldLine Line)> Today(out Dictionary<string, (int Index, FieldLine Line)> previous)
    {
        _doc = Notes.Read(FilePath);
        previous = [];
        if (_doc is null) return [];
        var before = _doc.Entries.FirstOrDefault(e => e.Date < _day);
        if (before is not null) previous = FieldLog.Fields(_doc, before);
        return _doc.EntryOn(_day) is { } entry ? FieldLog.Fields(_doc, entry) : [];
    }

    protected override FrameworkElement? HeaderTrailing()
    {
        var doc = Notes.Read(FilePath);
        var (_, filled, _, _) = doc is null ? (false, 0, false, false) : NotesDay.LogProgress(Form, doc, _day);
        var ring = Ring(filled, Form.Fields.Count);
        ring.ToolTip = Lang.T($"{filled} of {Form.Fields.Count}", $"{filled} من {Form.Fields.Count}");
        return ring;
    }

    protected override void Build(StackPanel body)
    {
        var today = Today(out var previous);
        string? Value(NoteField f) => today.TryGetValue(FieldLine.Normal(f.Key), out var v) ? v.Line.Value : null;
        string? Before(NoteField f) => previous.TryGetValue(FieldLine.Normal(f.Key), out var v) ? v.Line.Value : null;
        var ends = Notes.Settings.Nudge.WorkEndsMinutes - NudgePlanner.CloseBefore;
        foreach (var (part, title) in new[]
        {
            (NoteField.Morning, Lang.T("This morning", "هذا الصباح")),
            (NoteField.EndOfDay, Lang.T($"This evening · asked at {TimeText.Stamp(ends)} with Close the day", $"هذا المساء · يُسأل عنه الساعة {TimeText.Stamp(ends)} مع «اختم اليوم»")),
        })
        {
            var fields = Form.Fields.Where(f => f.Part == part).ToList();
            if (fields.Count == 0) continue;
            body.Children.Add(Section(title));
            var list = new StackPanel();
            for (int i = 0; i < fields.Count; i++)
            {
                var row = FieldRow(fields[i], Value(fields[i]), Before(fields[i]), today.Count > 0);
                if (i > 0) row.Margin = new Thickness(0, 2, 0, 0);
                list.Children.Add(row);
            }
            body.Children.Add(Card(list, new Thickness(12, 8, 12, 10)));
        }
        var foot = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        foot.Children.Add(SettingsPage.Button(NotesService.OpenLabel, () => Notes.Open(FilePath), ghost: true));
        body.Children.Add(foot);
        body.Children.Add(Muted(Lang.T("Each change is written to the note straight away. A field you skip stays a blank key.", "يُكتب كل تغيير في الملاحظة فورًا. الحقل الذي تتخطاه يبقى مفتاحًا فارغًا."), 11).With(t => t.Margin = new Thickness(4, 8, 4, 0)));
    }

    private static string AboutText(NoteField f) => f.About switch
    {
        NoteField.LastNight => Lang.T("last night", "الليلة الماضية"),
        NoteField.Yesterday => Lang.T("yesterday", "أمس"),
        _ => Lang.T("today", "اليوم"),
    };

    private string Label(NoteField f) => Lang.IsArabic && f.LabelAr is { Length: > 0 } ar ? ar : f.Label;

    private FrameworkElement FieldRow(NoteField field, string? value, string? before, bool entryExists)
    {
        var stack = new StackPanel { Margin = new Thickness(0, 6, 0, 6) };
        var head = new DockPanel();
        var label = Text(Label(field), 13.5, FontWeights.SemiBold);
        var about = Muted(" · " + AboutText(field) + (field.Type == FieldValues.Number && field.About == NoteField.Yesterday ? Lang.T(", from the phone", "، من الهاتف") : field.Type == FieldValues.Duration && field.About == NoteField.Yesterday ? Lang.T(", from the phone", "، من الهاتف") : ""), 12);
        about.VerticalAlignment = VerticalAlignment.Bottom;
        var title = new StackPanel { Orientation = Orientation.Horizontal };
        title.Children.Add(label);
        title.Children.Add(about);
        bool filled = field.Type == FieldValues.YesNo ? entryExists : !string.IsNullOrWhiteSpace(value);
        var dot = new System.Windows.Shapes.Ellipse { Width = 7, Height = 7, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0), Fill = new System.Windows.Media.SolidColorBrush(filled ? PulseTileView.Green : System.Windows.Media.Color.FromArgb(0x55, 0x99, 0x99, 0x99)), ToolTip = filled ? Lang.T("Filled", "مُعبّأ") : Lang.T("Not filled yet", "غير مُعبّأ بعد") };
        DockPanel.SetDock(dot, Dock.Right);
        head.Children.Add(dot);
        head.Children.Add(title);
        stack.Children.Add(head);
        var control = field.Type switch
        {
            FieldValues.YesNo => YesNo(field, value),
            FieldValues.TimeRanges => Sleep(field, value, before),
            FieldValues.Number => NumberBox(field, value),
            FieldValues.Duration => DurationBox(field, value),
            FieldValues.Meals => Meals(field, value, before),
            FieldValues.Time => TimeOnlyButton(field, value, before),
            _ => TextField(field, value),
        };
        control.Margin = new Thickness(0, 6, 0, 0);
        stack.Children.Add(control);
        return stack;
    }

    // ---- writing ---------------------------------------------------------------------------------

    private void Write(NoteField field, string? value)
    {
        if (FilePath is not { } path) return;
        var result = Notes.Write(path, NoteEdits.SetField(Form, field.Key, value), Form.FileHeader, _day);
        if (result.Doc is { } doc && result.Ok) _seen = NoteWriter.Hash(doc.Text.ToBytes());
        else _seen = "";
        // The ring and the dots follow; the boxes keep their text and focus.
        Dispatcher.BeginInvoke(() => { if (System.Windows.Input.Keyboard.FocusedElement is not TextBox || result.Status != WriteStatus.Written) { _seen = ""; Reload(); } }, DispatcherPriority.Background);
    }

    /// <summary>Writes 600 ms after typing stops.</summary>
    private void Later(Func<string?> value, NoteField field)
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600), Tag = (value, field) };
        timer.Tick += (_, _) => { timer.Stop(); _pending.Remove(timer); Write(field, value()); };
        foreach (var old in _pending.Where(t => t.Tag is ValueTuple<Func<string?>, NoteField> tag && tag.Item2 == field).ToList()) { old.Stop(); _pending.Remove(old); }
        _pending.Add(timer);
        timer.Start();
    }

    private void FlushPending()
    {
        foreach (var t in _pending.ToList())
        {
            t.Stop();
            if (t.Tag is ValueTuple<Func<string?>, NoteField> tag) Write(tag.Item2, tag.Item1());
        }
        _pending.Clear();
    }

    // ---- controls by type ------------------------------------------------------------------------

    private FrameworkElement YesNo(NoteField field, string? value)
    {
        bool yes = FieldValues.ParseYesNo(value) ?? false;
        return SettingsPage.Choice(["no", "yes"], yes ? "yes" : "no", v => Write(field, FieldValues.FormatYesNo(v == "yes")), v => v == "yes" ? Lang.T("Yes", "نعم") : Lang.T("No", "لا"));
    }

    private Button TimeButton(int? minutes, string empty, Action<Button> click)
    {
        var b = new Button { Style = SettingsPage.Res("Lap.Chip"), Height = 32, MinWidth = 92, Content = minutes is { } m ? TimeText.Stamp(m) : empty, FlowDirection = FlowDirection.LeftToRight, Margin = new Thickness(0, 0, 6, 0), FontSize = 12.5 };
        if (minutes is null) b.SetResourceReference(ForegroundProperty, "Brush.Text3");
        b.Click += (_, _) => click(b);
        return b;
    }

    private FrameworkElement Sleep(NoteField field, string? value, string? before)
    {
        var ranges = FieldValues.ParseSleep(value);
        var like = FieldValues.ParseSleep(before);
        var stack = new StackPanel();
        int pairs = Math.Max(1, Math.Min(2, Math.Max(ranges.Count, _secondSleep ? 2 : 1)));
        var slots = new int?[pairs * 2];
        for (int i = 0; i < ranges.Count && i < pairs; i++) { slots[i * 2] = ranges[i].From; slots[i * 2 + 1] = ranges[i].To; }
        void Commit()
        {
            var full = new List<TimeRange>();
            for (int i = 0; i < pairs; i++)
                if (slots[i * 2] is { } a && slots[i * 2 + 1] is { } b) full.Add(new TimeRange(a, b));
            if (full.Count > 0 && full.Count == Enumerable.Range(0, pairs).Count(i => slots[i * 2] is not null || slots[i * 2 + 1] is not null))
                Write(field, FieldValues.FormatSleep(full));
            else Render();
        }
        for (int p = 0; p < pairs; p++)
        {
            int at = p;
            var row = new WrapPanel();
            int?[] likes = like.Count > at ? [like[at].From, like[at].To] : [null, null];
            row.Children.Add(TimeButton(slots[at * 2], Lang.T("Slept…", "نمت…"), b => TimeWheel.Open(b, slots[at * 2] ?? (at == 0 ? 23 * 60 : 14 * 60), likes[0], Lang.T("Like last night", "مثل الليلة السابقة"), m => { slots[at * 2] = m; Commit(); })));
            row.Children.Add(Ltr("→", 13).With(t => { t.VerticalAlignment = VerticalAlignment.Center; t.Margin = new Thickness(0, 0, 6, 0); }));
            row.Children.Add(TimeButton(slots[at * 2 + 1], Lang.T("Woke…", "استيقظت…"), b => TimeWheel.Open(b, slots[at * 2 + 1] ?? (at == 0 ? 7 * 60 : 15 * 60), likes[1], Lang.T("Like last night", "مثل الليلة السابقة"), m => { slots[at * 2 + 1] = m; Commit(); })));
            if (slots[at * 2] is { } f && slots[at * 2 + 1] is { } t)
                row.Children.Add(Ltr(TimeText.Duration(TimeText.Span(f, t)), 12.5, "Brush.Text2").With(x => x.VerticalAlignment = VerticalAlignment.Center));
            if (p > 0) row.Margin = new Thickness(0, 6, 0, 0);
            stack.Children.Add(row);
        }
        if (ranges.Count > 0 || pairs > 1)
        {
            int total = ranges.Sum(r => r.Minutes);
            if (ranges.Count > 1) stack.Children.Add(Muted(Lang.T("Total ", "المجموع ") + TimeText.Duration(total), 12, "Brush.Text2").With(t => t.Margin = new Thickness(2, 4, 0, 0)));
        }
        if (pairs < 2)
            stack.Children.Add(new Button { Style = SettingsPage.Res("Lap.Button.Ghost"), Content = Lang.T("+ Add a second sleep", "+ إضافة نوم ثانٍ"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 0, 0) }
                .With(b => b.Click += (_, _) => { _secondSleep = true; Render(); }));
        return stack;
    }

    private FrameworkElement NumberBox(NoteField field, string? value)
    {
        var box = SettingsPage.TextBox(FieldValues.ParseNumber(value) is { } n ? FieldValues.FormatNumber(n) : "", 160);
        box.Height = 32;
        box.FlowDirection = FlowDirection.LeftToRight;
        box.HorizontalAlignment = HorizontalAlignment.Left;
        System.Windows.Automation.AutomationProperties.SetName(box, Label(field));
        box.TextChanged += (_, _) => Later(() => FieldValues.ParseNumber(box.Text) is { } v ? FieldValues.FormatNumber(v) : null, field);
        return box;
    }

    private FrameworkElement DurationBox(NoteField field, string? value)
    {
        var minutes = FieldValues.ParseDuration(value);
        var row = new StackPanel { Orientation = Orientation.Horizontal, FlowDirection = FlowDirection.LeftToRight, HorizontalAlignment = Lang.IsArabic ? HorizontalAlignment.Right : HorizontalAlignment.Left };
        var hours = SettingsPage.TextBox(minutes is { } m ? (m / 60).ToString(CultureInfo.InvariantCulture) : "", 60);
        var mins = SettingsPage.TextBox(minutes is { } m2 ? (m2 % 60).ToString(CultureInfo.InvariantCulture) : "", 60);
        hours.Height = mins.Height = 32;
        System.Windows.Automation.AutomationProperties.SetName(hours, Label(field) + Lang.T(" hours", " ساعات"));
        System.Windows.Automation.AutomationProperties.SetName(mins, Label(field) + Lang.T(" minutes", " دقائق"));
        string? Value()
        {
            bool hasH = int.TryParse(hours.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var h);
            bool hasM = int.TryParse(mins.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var mm);
            if (!hasH && !hasM) return null;
            return FieldValues.FormatDuration((hasH ? h : 0) * 60 + (hasM ? mm : 0));
        }
        hours.TextChanged += (_, _) => Later(Value, field);
        mins.TextChanged += (_, _) => Later(Value, field);
        row.Children.Add(hours);
        row.Children.Add(Ltr("h", 13).With(t => { t.Margin = new Thickness(6, 0, 12, 0); t.VerticalAlignment = VerticalAlignment.Center; }));
        row.Children.Add(mins);
        row.Children.Add(Ltr("m", 13).With(t => { t.Margin = new Thickness(6, 0, 0, 0); t.VerticalAlignment = VerticalAlignment.Center; }));
        return row;
    }

    private FrameworkElement Meals(NoteField field, string? value, string? before)
    {
        var meals = FieldValues.ParseMeals(value);
        var likes = FieldValues.ParseMeals(before);
        var names = FieldValues.MealNames.Concat(meals.Select(m => m.Name).Where(n => !FieldValues.MealNames.Contains(n, StringComparer.OrdinalIgnoreCase))).ToList();
        var texts = new Dictionary<string, TextBox>();
        var times = names.ToDictionary(n => n, n => FieldValues.MealNamed(meals, n)?.At, StringComparer.OrdinalIgnoreCase);
        string? Value()
        {
            var list = names.Select(n => new Meal(FieldValues.MealNamed(meals, n)?.Name ?? n, texts[n].Text, times[n])).ToList();
            var text = FieldValues.FormatMeals(list);
            return text.Length == 0 ? null : text;
        }
        var stack = new StackPanel();
        foreach (var name in names)
        {
            var meal = FieldValues.MealNamed(meals, name);
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            var label = Muted(MealLabel(name), 12.5, "Brush.Text2");
            label.Width = 74;
            label.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(label, Dock.Left);
            row.Children.Add(label);
            var at = TimeButton(meal?.At, "~" + Lang.T("time", "الوقت"), b => TimeWheel.Open(b, times[name] ?? DefaultMeal(name), FieldValues.MealNamed(likes, name)?.At, Lang.T("Like yesterday", "مثل أمس"), m => { times[name] = m; Write(field, Value()); }));
            at.MinWidth = 82;
            at.Margin = new Thickness(6, 0, 0, 0);
            if (meal?.At is { } a) at.Content = "~" + TimeText.Stamp(a);
            DockPanel.SetDock(at, Dock.Right);
            row.Children.Add(at);
            var box = SettingsPage.TextBox(meal?.Text ?? "");
            box.Height = 32;
            System.Windows.Automation.AutomationProperties.SetName(box, MealLabel(name));
            texts[name] = box;
            box.TextChanged += (_, _) => Later(Value, field);
            row.Children.Add(box);
            stack.Children.Add(row);
        }
        return stack;
    }

    private static int DefaultMeal(string name) => name.ToLowerInvariant() switch { "breakfast" => 8 * 60, "lunch" => 13 * 60, "dinner" => 20 * 60, _ => 12 * 60 };

    private static string MealLabel(string name) => name.ToLowerInvariant() switch
    {
        "breakfast" => Lang.T("Breakfast", "الفطور"),
        "lunch" => Lang.T("Lunch", "الغداء"),
        "dinner" => Lang.T("Dinner", "العشاء"),
        _ => name,
    };

    private FrameworkElement TimeOnlyButton(NoteField field, string? value, string? before)
    {
        var at = FieldValues.ParseTime(value);
        return TimeButton(at, Lang.T("Set a time…", "حدّد وقتًا…"), b => TimeWheel.Open(b, at ?? 9 * 60, FieldValues.ParseTime(before), Lang.T("Like yesterday", "مثل أمس"), m => Write(field, FieldValues.FormatTime(m))))
            .With(b => b.HorizontalAlignment = HorizontalAlignment.Left);
    }

    private FrameworkElement TextField(NoteField field, string? value)
    {
        var box = SettingsPage.TextBox(value ?? "");
        box.Height = 32;
        System.Windows.Automation.AutomationProperties.SetName(box, Label(field));
        box.TextChanged += (_, _) => Later(() => string.IsNullOrWhiteSpace(box.Text) ? null : box.Text.Trim(), field);
        return box;
    }
}
