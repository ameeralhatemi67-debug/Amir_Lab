using System.IO;
using System.Windows;
using System.Windows.Controls;
using Toolbox.Core.Pulse.Notes;
using Toolbox.Windows.Home;
using Toolbox.Windows.Theme;

namespace Toolbox.Windows.Pulse.Notes;

/// <summary>
/// Where the notes live (§9 first run, and "Edit templates…" later): the notes folder (known
/// Obsidian vaults first), the file each template note writes to, the normal notes, and the
/// templates made from files. Nothing is saved until "Save"; no file is made or changed here.
/// </summary>
internal sealed class NotesSetupWindow : NotesPanel
{
    private string? _vault;
    private readonly Dictionary<string, string> _files = [];
    private readonly List<string> _normal;
    private readonly List<NoteTemplate> _custom;
    private readonly HashSet<string> _removed = [];

    public NotesSetupWindow(NotesService notes) : base(notes, 520)
    {
        var s = notes.Settings;
        _vault = s.VaultFolder ?? NotesService.KnownVaults().FirstOrDefault();
        foreach (var t in s.Templates) _files[t.Id] = t.File;
        _normal = [.. s.NormalNotes];
        _custom = s.Templates.Where(t => t.Id is not NoteTemplate.TasksId and not NoteTemplate.LogId).Select(t => t.Copy()).ToList();
        Render();
    }

    /// <summary>Raised after Save (the tile and windows read the new places).</summary>
    public event Action? Saved;

    public Action? NewTemplate { get; set; }

    protected override string Mark => "lap-note";

    protected override string Heading => Notes.Configured ? Lang.T("Note files", "ملفات الملاحظات") : Lang.T("Set up notes", "إعداد الملاحظات");

    protected override string? Subheading => Lang.T("Your notes stay your own files. Imp Lab only adds lines to them.", "تبقى ملاحظاتك ملفاتك أنت. إمب لاب يضيف إليها أسطرًا فقط.");

    // Only the folder and file names live here, so a reload from disk must not wipe what is typed.
    public override void Reload() { }

    protected override void Build(StackPanel body)
    {
        // ---- folder ----
        body.Children.Add(Section(Lang.T("1 · Notes folder", "١ · مجلد الملاحظات")));
        var folder = new StackPanel { Margin = new Thickness(10) };
        folder.Children.Add(Ltr(_vault ?? Lang.T("No folder chosen", "لم يُختر مجلد"), 12.5, _vault is null ? "Brush.Text3" : "Brush.Text").With(t => { t.TextTrimming = TextTrimming.CharacterEllipsis; if (Lang.IsArabic) t.HorizontalAlignment = HorizontalAlignment.Right; }));
        var chips = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        foreach (var v in NotesService.KnownVaults().Take(4))
        {
            var chip = Chip("Obsidian · " + Path.GetFileName(v.TrimEnd('\\', '/')), () => { _vault = v; Render(); }, v);
            if (string.Equals(v, _vault, StringComparison.OrdinalIgnoreCase)) chip.SetResourceReference(BackgroundProperty, "Brush.AccentSoft");
            chips.Children.Add(chip);
        }
        chips.Children.Add(Chip(Lang.T("Choose folder…", "اختر مجلدًا…"), () =>
        {
            using var dialog = new System.Windows.Forms.FolderBrowserDialog { SelectedPath = _vault ?? "", UseDescriptionForTitle = true, Description = Lang.T("The folder your notes are in", "المجلد الذي فيه ملاحظاتك") };
            if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK) { _vault = dialog.SelectedPath; Render(); }
        }));
        folder.Children.Add(chips);
        body.Children.Add(Card(folder));

        // ---- template files ----
        body.Children.Add(Section(Lang.T("2 · Daily notes", "٢ · الملاحظات اليومية")));
        var files = new StackPanel();
        var s = Notes.Settings;
        FileRow(files, NoteTemplate.TasksId, Lang.T("Today's tasks", "مهام اليوم"), s.Tasks.File);
        FileRow(files, NoteTemplate.LogId, Lang.T("Daily log", "السجل اليومي"), s.Log.File);
        foreach (var t in _custom) FileRow(files, t.Id, t.Name, t.File, () => { _custom.Remove(t); _files.Remove(t.Id); _removed.Add(t.Id); Render(); });
        if (NewTemplate is { } make)
            files.Children.Add(new WrapPanel { Margin = new Thickness(10, 0, 10, 8), Children = { Chip(Lang.T("New template from a file…", "قالب جديد من ملف…"), make) } });
        body.Children.Add(Card(files));

        // ---- normal notes ----
        body.Children.Add(Section(Lang.T("3 · Normal notes (optional)", "٣ · ملاحظات عادية (اختياري)")));
        var normal = new StackPanel();
        for (int i = 0; i < _normal.Count; i++)
        {
            int at = i;
            var row = PathRow(_normal[at], v => _normal[at] = v, Lang.T("A note you add to now and then", "ملاحظة تضيف إليها بين حين وآخر"), () => { _normal.RemoveAt(at); Render(); });
            normal.Children.Add(row);
        }
        normal.Children.Add(new WrapPanel { Margin = new Thickness(10, 4, 10, 8), Children = { Chip(Lang.T("+ Add a normal note", "+ أضف ملاحظة عادية"), () => { _normal.Add(""); Render(); }) } });
        body.Children.Add(Card(normal));

        body.Children.Add(Muted(Lang.T("A file that isn't there yet is made the first time something is written to it.", "الملف غير الموجود بعد يُنشأ أول مرة يُكتب فيه شيء."), 11.5).With(m => m.Margin = new Thickness(4, 10, 4, 0)));

        var buttons = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        var save = SettingsPage.Button(Notes.Configured ? Lang.T("Save", "حفظ") : Lang.T("Start using notes", "ابدأ استخدام الملاحظات"), Save, accent: true);
        save.IsEnabled = _vault is { Length: > 0 } v2 && Directory.Exists(v2);
        buttons.Children.Add(save.With(b => b.Margin = new Thickness(0, 0, 8, 0)));
        buttons.Children.Add(SettingsPage.Button(Lang.T("Cancel", "إلغاء"), Close, ghost: true));
        body.Children.Add(buttons);
    }

    private void FileRow(StackPanel parent, string id, string name, string fallback, Action? remove = null)
    {
        parent.Children.Add(new TextBlock { Text = name, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(10, 8, 10, 0) });
        parent.Children.Add(PathRow(_files.GetValueOrDefault(id, fallback), v => _files[id] = v, name, remove));
    }

    /// <summary>A file name (inside the notes folder, or a full path), with "Pick…".</summary>
    private FrameworkElement PathRow(string value, Action<string> changed, string label, Action? remove)
    {
        var row = new DockPanel { Margin = new Thickness(10, 6, 10, 8) };
        var box = SettingsPage.TextBox(value);
        box.Height = 32;
        box.FlowDirection = FlowDirection.LeftToRight;
        System.Windows.Automation.AutomationProperties.SetName(box, label);
        box.TextChanged += (_, _) => changed(box.Text.Trim());
        if (remove is not null)
        {
            var x = SettingsPage.Button(Lang.T("Remove", "إزالة"), remove, ghost: true);
            x.Margin = new Thickness(6, 0, 0, 0);
            DockPanel.SetDock(x, Dock.Right);
            row.Children.Add(x);
        }
        var pick = SettingsPage.Button(Lang.T("Pick…", "اختر…"), () =>
        {
            var dialog = new Microsoft.Win32.OpenFileDialog { Filter = Lang.T("Notes", "الملاحظات") + " (*.md)|*.md", InitialDirectory = _vault ?? "", CheckFileExists = false };
            if (dialog.ShowDialog() != true) return;
            box.Text = Relative(dialog.FileName);
        });
        pick.Margin = new Thickness(6, 0, 0, 0);
        DockPanel.SetDock(pick, Dock.Right);
        row.Children.Add(pick);
        row.Children.Add(box);
        return row;
    }

    private string Relative(string path)
    {
        if (_vault is { Length: > 0 } root)
        {
            var rel = Path.GetRelativePath(root, path);
            if (!rel.StartsWith("..", StringComparison.Ordinal) && !Path.IsPathRooted(rel)) return rel;
        }
        return path;
    }

    private void Save()
    {
        if (_vault is not { Length: > 0 } vault || !Directory.Exists(vault)) return;
        Notes.Save(s =>
        {
            s.VaultFolder = vault;
            foreach (var t in s.Templates)
                if (_files.TryGetValue(t.Id, out var f) && f.Length > 0) t.File = f;
            s.Templates.RemoveAll(t => _removed.Contains(t.Id));
            foreach (var c in _custom)
                if (s.Template(c.Id) is { } kept && _files.TryGetValue(c.Id, out var f2) && f2.Length > 0) kept.File = f2;
            s.NormalNotes = _normal.Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        });
        Saved?.Invoke();
        Close();
    }
}
