using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Toolbox.Core.Pulse.Notes;
using Toolbox.Windows.Home;
using Toolbox.Windows.Theme;

namespace Toolbox.Windows.Pulse.Notes;

/// <summary>
/// The Notes window (§7): the template notes (open as a one-day form), the normal notes (open as
/// they are, with "Add to top"), and the free note: a place to dump a thought, kept in the app's
/// inbox until it is sent to a folder as a new file or added to a note.
/// </summary>
internal sealed class NotesWindow : NotesPanel
{
    private readonly DispatcherTimer _saveFree = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private string _freeId = FreeNotes.NewId();
    private string _freeText = "";
    private bool _sending;
    private bool _toFolder = true;
    private string _fileName = "";
    private string? _target;

    public NotesWindow(NotesService notes) : base(notes, 520)
    {
        // Start on the newest waiting free note, if any.
        if (notes.Inbox.All().FirstOrDefault() is { } waiting)
        {
            _freeId = waiting.Id;
            _freeText = waiting.Text;
        }
        _saveFree.Tick += (_, _) => { _saveFree.Stop(); SaveFree(); };
        Closed += (_, _) => { _saveFree.Stop(); SaveFree(); };
        Render();
    }

    public Action<string>? OpenTemplate { get; set; }

    public Action? EditTemplates { get; set; }

    public Action? NewTemplate { get; set; }

    protected override string Mark => "lap-note";

    protected override string Heading => Lang.T("Notes", "الملاحظات");

    protected override string? Subheading => Notes.Settings.VaultFolder is { Length: > 0 } v ? Lang.T("Notes folder: ", "مجلد الملاحظات: ") + v : Lang.T("No notes folder yet", "لا مجلد للملاحظات بعد");

    /// <summary>Puts the free note's box in front (from the card's "Free note" row).</summary>
    public bool FocusFree { get; set; }

    private void SaveFree()
    {
        try { Notes.Inbox.Save(_freeId, _freeText); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { ShowNotice(ex.Message); }
    }

    protected override void Build(StackPanel body)
    {
        var s = Notes.Settings;
        var status = Notes.Status();

        // ---- template notes ----
        body.Children.Add(Section(Lang.T("Template notes · the same form every day", "ملاحظات القوالب · النموذج نفسه كل يوم")));
        var templates = new StackPanel();
        foreach (var t in s.Templates.Where(t => t.Kind != NoteTemplate.KindPlain))
        {
            string state = t.Id == NoteTemplate.TasksId
                ? status.TasksEntry ? Lang.T($"{status.TasksDone} of {status.TasksTotal} done", $"أُنجز {status.TasksDone} من {status.TasksTotal}") : Lang.T("Not started", "لم يبدأ")
                : t.Id == NoteTemplate.LogId ? Lang.T($"{status.LogFilled} of {status.LogTotal}", $"{status.LogFilled} من {status.LogTotal}") : "";
            string detail = t.File + (t.Kind == NoteTemplate.KindChecklist && t.OpensWithCarryOver ? Lang.T(" · starts with what's left", " · يبدأ بما تبقى") : t.Kind == NoteTemplate.KindFields ? Lang.T($" · {t.Fields.Count} fields", $" · {t.Fields.Count} حقول") : "");
            var id = t.Id;
            templates.Children.Add(NoteRow(Lang.IsArabic && t.NameAr is { Length: > 0 } ar ? ar : t.Name, detail, state,
                (Lang.T("Open", "فتح"), () => OpenTemplate?.Invoke(id), true),
                (NotesService.HasObsidian ? "Obsidian" : Lang.T("File", "الملف"), () => Notes.Open(Notes.PathOf(t.File)), false)));
        }
        var tools = new WrapPanel { Margin = new Thickness(8, 4, 8, 8) };
        if (EditTemplates is { } edit) tools.Children.Add(Chip(Lang.T("Edit templates…", "تعديل القوالب…"), edit));
        if (NewTemplate is { } make) tools.Children.Add(Chip(Lang.T("New template from a file…", "قالب جديد من ملف…"), make));
        templates.Children.Add(tools);
        body.Children.Add(Card(templates));

        // ---- normal notes ----
        body.Children.Add(Section(Lang.T("Normal notes · open as they are", "ملاحظات عادية · تُفتح كما هي")));
        var normal = new StackPanel();
        foreach (var file in s.NormalNotes)
        {
            var path = Notes.PathOf(file);
            var doc = Notes.Read(path);
            int open = doc?.Text.Texts.Count(l => TaskLine.Parse(l) is { Mark: TaskMark.Open }) ?? 0;
            normal.Children.Add(NoteRow(Path.GetFileNameWithoutExtension(file), file, doc is null ? Lang.T("Not made yet", "لم يُنشأ بعد") : Lang.T($"{open} open", $"{open} مفتوحة"),
                (Lang.T("Open", "فتح"), () => Notes.Open(path), true)));
            var add = new DockPanel { Margin = new Thickness(10, 0, 10, 10) };
            var box = SettingsPage.TextBox("");
            box.Height = 32;
            System.Windows.Automation.AutomationProperties.SetName(box, Lang.T("Add a line to ", "أضف سطرًا إلى ") + Path.GetFileNameWithoutExtension(file));
            box.ToolTip = Lang.T("Add a line to the top, then Enter", "أضف سطرًا في الأعلى ثم Enter");
            void AddTop()
            {
                if (path is null || box.Text.Trim().Length == 0) return;
                var r = Notes.Write(path, NoteEdits.AddToTop(box.Text), "# " + Path.GetFileNameWithoutExtension(file) + "\n");
                if (r.Ok) ShowNotice(Lang.T("Added to the top of ", "أُضيف إلى أعلى ") + Path.GetFileNameWithoutExtension(file) + ".");
            }
            box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; AddTop(); } };
            var button = SettingsPage.Button(Lang.T("Add to top", "إضافة في الأعلى"), AddTop);
            button.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(button, Dock.Right);
            add.Children.Add(button);
            add.Children.Add(box);
            normal.Children.Add(add);
        }
        if (s.NormalNotes.Count == 0) normal.Children.Add(Muted(Lang.T("None yet. Add one in Imp Lab › Pulse › Notes.", "لا شيء بعد. أضف واحدة من إمب لاب › نبض › الملاحظات."), 12).With(t => t.Margin = new Thickness(10)));
        body.Children.Add(Card(normal));

        // ---- free note ----
        var waiting = Notes.Inbox.All().Where(n => n.Id != _freeId).ToList();
        body.Children.Add(Section(Lang.T("Free note", "ملاحظة حرة") + (waiting.Count > 0 ? Lang.T($" · {waiting.Count} not sent yet", $" · {waiting.Count} لم تُرسل بعد") : "")));
        var free = new StackPanel { Margin = new Thickness(10) };
        var text = SettingsPage.TextBox(_freeText);
        text.AcceptsReturn = true;
        text.TextWrapping = TextWrapping.Wrap;
        text.VerticalContentAlignment = VerticalAlignment.Top;
        text.Height = 96;
        text.Padding = new Thickness(10, 8, 10, 8);
        text.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        System.Windows.Automation.AutomationProperties.SetName(text, Lang.T("Free note", "ملاحظة حرة"));
        text.ToolTip = Lang.T("Dump a thought. It is kept on this PC as you type, until you send it.", "دوّن فكرة. تُحفظ على هذا الحاسوب أثناء الكتابة حتى ترسلها.");
        text.TextChanged += (_, _) => { _freeText = text.Text; _saveFree.Stop(); _saveFree.Start(); };
        if (FocusFree) text.Loaded += (_, _) => { FocusFree = false; text.Focus(); text.CaretIndex = text.Text.Length; };
        free.Children.Add(text);
        if (waiting.Count > 0)
        {
            var chips = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            foreach (var n in waiting.Take(5))
            {
                var first = n.Text.Trim().Split('\n')[0];
                chips.Children.Add(Chip(first.Length > 28 ? first[..28] + "…" : first, () => { SaveFree(); _freeId = n.Id; _freeText = n.Text; _sending = false; Render(); }, Lang.T("Waiting since ", "تنتظر منذ ") + n.Changed.ToString("d/M HH:mm", System.Globalization.CultureInfo.InvariantCulture)));
            }
            free.Children.Add(chips);
        }
        if (_sending && _freeText.Trim().Length > 0) free.Children.Add(SendPanel());
        else
        {
            var buttons = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            buttons.Children.Add(SettingsPage.Button(Lang.T("Send to…", "إرسال إلى…"), () =>
            {
                if (_freeText.Trim().Length == 0) return;
                SaveFree();
                _sending = true;
                _fileName = FreeNotes.FileName(_freeText, Notes.Today);
                Render();
            }, accent: true).With(b => b.Margin = new Thickness(0, 0, 8, 0)));
            buttons.Children.Add(SettingsPage.Button(Lang.T("Keep for later", "احتفظ بها لاحقًا"), () =>
            {
                SaveFree();
                _freeId = FreeNotes.NewId();
                _freeText = "";
                Render();
            }, ghost: true));
            free.Children.Add(buttons);
        }
        body.Children.Add(Card(free));
    }

    private FrameworkElement NoteRow(string name, string detail, string state, params (string Label, Action Click, bool Accent)[] actions)
    {
        var row = new DockPanel { Margin = new Thickness(10, 8, 10, 8) };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var (label, click, accent) in actions)
            buttons.Children.Add(SettingsPage.Button(label, click, accent: accent, ghost: !accent).With(b => b.Margin = new Thickness(6, 0, 0, 0)));
        DockPanel.SetDock(buttons, Dock.Right);
        row.Children.Add(buttons);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var top = new WrapPanel();
        top.Children.Add(Text(name, 13.5, FontWeights.SemiBold));
        if (state.Length > 0) top.Children.Add(SettingsPage.Badge(state).With(b => { b.Height = 20; b.Margin = new Thickness(8, 0, 0, 0); }));
        words.Children.Add(top);
        words.Children.Add(Ltr(detail, 11.5, "Brush.Text3").With(t => { t.TextTrimming = TextTrimming.CharacterEllipsis; t.Margin = new Thickness(0, 2, 0, 0); if (Lang.IsArabic) t.TextAlignment = TextAlignment.Right; }));
        row.Children.Add(words);
        return row;
    }

    // ---- send to -------------------------------------------------------------------------------

    private FrameworkElement SendPanel()
    {
        var s = Notes.Settings;
        var panel = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        panel.Children.Add(SettingsPage.Choice(["folder", "note"], _toFolder ? "folder" : "note", v => { _toFolder = v == "folder"; _target = null; Render(); },
            v => v == "folder" ? Lang.T("New file in a folder", "ملف جديد في مجلد") : Lang.T("Add to a note", "إضافة إلى ملاحظة")).With(c => c.HorizontalAlignment = HorizontalAlignment.Left));
        var places = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        string Short(string path) => s.VaultFolder is { Length: > 0 } v && path.StartsWith(v, StringComparison.OrdinalIgnoreCase) ? Path.GetRelativePath(v, path) is "." ? Path.GetFileName(v.TrimEnd('\\')) : Path.GetRelativePath(v, path) : path;
        void Place(string target, string label)
        {
            var chip = Chip(label, () => { _target = target; Render(); });
            chip.FlowDirection = FlowDirection.LeftToRight;
            if (_target == target) chip.SetResourceReference(BackgroundProperty, "Brush.AccentSoft");
            places.Children.Add(chip);
        }
        if (_toFolder)
        {
            var name = SettingsPage.TextBox(_fileName);
            name.Height = 32;
            name.FlowDirection = FlowDirection.LeftToRight;
            System.Windows.Automation.AutomationProperties.SetName(name, Lang.T("File name", "اسم الملف"));
            name.TextChanged += (_, _) => _fileName = name.Text;
            panel.Children.Add(name.With(n => n.Margin = new Thickness(0, 10, 0, 0)));
            var folders = s.RecentTargets.Where(t => t.StartsWith("folder:", StringComparison.Ordinal)).Select(t => t[7..]).Where(Directory.Exists).ToList();
            if (s.VaultFolder is { Length: > 0 } root && Directory.Exists(root) && !folders.Contains(root, StringComparer.OrdinalIgnoreCase)) folders.Add(root);
            foreach (var f in folders) Place("folder:" + f, Short(f));
            places.Children.Add(Chip(Lang.T("Other folder…", "مجلد آخر…"), () =>
            {
                using var dialog = new System.Windows.Forms.FolderBrowserDialog { SelectedPath = s.VaultFolder ?? "", UseDescriptionForTitle = true, Description = Lang.T("Send the note to", "أرسل الملاحظة إلى") };
                if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK) { _target = "folder:" + dialog.SelectedPath; Render(); }
            }));
            if (_target is { } t && t.StartsWith("folder:", StringComparison.Ordinal) && !folders.Contains(t[7..], StringComparer.OrdinalIgnoreCase)) Place(t, Short(t[7..]));
        }
        else
        {
            var notes = s.RecentTargets.Where(t => t.StartsWith("note:", StringComparison.Ordinal)).Select(t => t[5..]).Where(File.Exists).ToList();
            foreach (var n in s.NormalNotes.Select(Notes.PathOf).OfType<string>()) if (!notes.Contains(n, StringComparer.OrdinalIgnoreCase)) notes.Add(n);
            foreach (var n in notes) Place("note:" + n, Path.GetFileNameWithoutExtension(n));
            places.Children.Add(Chip(Lang.T("Other note…", "ملاحظة أخرى…"), () =>
            {
                var dialog = new Microsoft.Win32.OpenFileDialog { Filter = Lang.T("Notes", "الملاحظات") + "|*.md", InitialDirectory = s.VaultFolder ?? "" };
                if (dialog.ShowDialog() == true) { _target = "note:" + dialog.FileName; Render(); }
            }));
            if (_target is { } t && t.StartsWith("note:", StringComparison.Ordinal) && !notes.Contains(t[5..], StringComparer.OrdinalIgnoreCase)) Place(t, Path.GetFileNameWithoutExtension(t[5..]));
            panel.Children.Add(Muted(Lang.T("It goes at the top of the note, under today's date.", "تُضاف أعلى الملاحظة تحت تاريخ اليوم."), 11.5).With(m => m.Margin = new Thickness(2, 8, 0, 0)));
        }
        panel.Children.Add(places);
        panel.Children.Add(Muted(Lang.T("The last three places you used stay one click away.", "آخر ثلاثة أماكن استخدمتها تبقى على بُعد نقرة."), 11).With(m => m.Margin = new Thickness(2, 2, 0, 0)));
        var buttons = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        var send = SettingsPage.Button(Lang.T("Send", "إرسال"), Send, accent: true);
        send.IsEnabled = _target is not null;
        buttons.Children.Add(send.With(b => b.Margin = new Thickness(0, 0, 8, 0)));
        buttons.Children.Add(SettingsPage.Button(Lang.T("Back", "رجوع"), () => { _sending = false; Render(); }, ghost: true));
        panel.Children.Add(buttons);
        return panel;
    }

    private void Send()
    {
        if (_target is not { } target || _freeText.Trim().Length == 0) return;
        try
        {
            string where;
            if (target.StartsWith("folder:", StringComparison.Ordinal))
            {
                var name = _fileName.Trim().Length > 0 ? _fileName : FreeNotes.FileName(_freeText, Notes.Today);
                var path = FreeNotes.SendToFolder(target[7..], name, _freeText);
                where = Path.GetFileName(path);
            }
            else
            {
                var path = target[5..];
                var r = Notes.Write(path, NoteEdits.AddDated(_freeText));
                if (!r.Ok) return;
                where = Path.GetFileNameWithoutExtension(path);
            }
            Notes.Save(s => s.Remember(target));
            Notes.Inbox.Remove(_freeId);
            _freeId = FreeNotes.NewId();
            _freeText = "";
            _sending = false;
            _target = null;
            ShowNotice(Lang.T("Sent to ", "أُرسلت إلى ") + where + ".");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShowNotice(Lang.T("Couldn't send it: ", "تعذّر إرسالها: ") + ex.Message);
        }
    }
}
