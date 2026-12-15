using System.IO;
using System.Windows;
using System.Windows.Controls;
using Toolbox.Core.Pulse.Notes;
using Toolbox.Windows.Home;
using Toolbox.Windows.Theme;

namespace Toolbox.Windows.Pulse.Notes;

/// <summary>
/// "New template from a file" (1.7): pick a note you already keep by date; Imp Lab reads its newest
/// entry and guesses the form (a checklist, or named lines with types). You name the lines, fix the
/// types and say when each is asked, then add it. The note itself is only read.
/// </summary>
internal sealed class TemplateFromFileWindow : NotesPanel
{
    private NoteTemplate? _template;
    private string? _error;

    public TemplateFromFileWindow(NotesService notes) : base(notes, 520) => Render();

    /// <summary>Raised with the new template after it is added.</summary>
    public event Action<NoteTemplate>? Added;

    protected override string Mark => "lap-note";

    protected override string Heading => Lang.T("New template from a file", "قالب جديد من ملف");

    protected override string? Subheading => Lang.T("Uses the newest entry of a note you keep by date.", "يستخدم أحدث مدخل في ملاحظة تكتبها بالتاريخ.");

    public override void Reload() { }

    private static string TypeName(string type) => type switch
    {
        FieldValues.YesNo => Lang.T("Yes / no", "نعم / لا"),
        FieldValues.TimeRanges => Lang.T("Sleep times", "أوقات النوم"),
        FieldValues.Number => Lang.T("Number", "رقم"),
        FieldValues.Duration => Lang.T("Hours and minutes", "ساعات ودقائق"),
        FieldValues.Meals => Lang.T("Meals", "وجبات"),
        FieldValues.Time => Lang.T("A time", "وقت"),
        _ => Lang.T("Text", "نص"),
    };

    private void Pick()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = Lang.T("Notes", "الملاحظات") + " (*.md)|*.md", InitialDirectory = Notes.Settings.VaultFolder ?? "" };
        if (dialog.ShowDialog() != true) return;
        var doc = Notes.Read(dialog.FileName);
        if (doc is null) { _error = Lang.T("Couldn't read that file.", "تعذّرت قراءة الملف."); _template = null; Render(); return; }
        if (doc.Entries.Count == 0) { _error = Lang.T("That note has no dated entries (a line like 21/11/2026).", "لا مدخلات مؤرخة في هذه الملاحظة (سطر مثل 21/11/2026)."); _template = null; Render(); return; }
        string file = dialog.FileName;
        if (Notes.Settings.VaultFolder is { Length: > 0 } root)
        {
            var rel = Path.GetRelativePath(root, file);
            if (!rel.StartsWith("..", StringComparison.Ordinal) && !Path.IsPathRooted(rel)) file = rel;
        }
        _template = TemplateGuess.From(doc, file, Path.GetFileNameWithoutExtension(dialog.FileName));
        _error = null;
        Render();
    }

    protected override void Build(StackPanel body)
    {
        var top = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
        top.Children.Add(SettingsPage.Button(_template is null ? Lang.T("Pick a note…", "اختر ملاحظة…") : Lang.T("Pick another…", "اختر غيرها…"), Pick, accent: _template is null));
        body.Children.Add(top);
        if (_error is { } error) body.Children.Add(Muted(error, 12.5, "Brush.Text2").With(m => m.Margin = new Thickness(2, 8, 0, 0)));
        if (_template is not { } t) return;

        body.Children.Add(Section(Lang.T("Name", "الاسم")));
        var name = SettingsPage.TextBox(t.Name);
        name.Height = 32;
        System.Windows.Automation.AutomationProperties.SetName(name, Lang.T("Template name", "اسم القالب"));
        name.TextChanged += (_, _) => t.Name = name.Text.Trim();
        body.Children.Add(name);
        body.Children.Add(Ltr(t.File + " · " + (t.HeaderHasTime ? "21/11/2026 8:42 AM" : "21/11/2026") + " · " + (t.NewestOnTop ? Lang.T("newest on top", "الأحدث أولًا") : Lang.T("newest at the end", "الأحدث في الآخر")), 11.5, "Brush.Text3").With(m => m.Margin = new Thickness(2, 6, 0, 0)));

        if (t.Kind == NoteTemplate.KindChecklist)
        {
            body.Children.Add(Section(Lang.T("A checklist", "قائمة مهام")));
            body.Children.Add(Card(Muted(Lang.T("Its newest entry is a list of tasks. It opens like Today's tasks: tick, add, and what's left is offered the next day.", "أحدث مدخل فيها قائمة مهام. تُفتح مثل مهام اليوم: أشّر وأضف، وما تبقى يُعرض في اليوم التالي."), 12.5, "Brush.Text2"), new Thickness(12)));
        }
        else if (t.Kind == NoteTemplate.KindFields)
        {
            body.Children.Add(Section(Lang.T($"{t.Fields.Count} lines · name them and say when each is asked", $"{t.Fields.Count} أسطر · سمّها وحدّد متى يُسأل كل منها")));
            var rows = new StackPanel();
            foreach (var f in t.Fields)
            {
                var row = new StackPanel { Margin = new Thickness(10, 8, 10, 8) };
                var head = new DockPanel();
                var key = Ltr("- " + f.Key + ":", 12, "Brush.Text3");
                key.VerticalAlignment = VerticalAlignment.Center;
                key.Margin = new Thickness(8, 0, 0, 0);
                DockPanel.SetDock(key, Dock.Right);
                head.Children.Add(key);
                var label = SettingsPage.TextBox(f.Label);
                label.Height = 30;
                System.Windows.Automation.AutomationProperties.SetName(label, Lang.T("Name for ", "اسم لـ ") + f.Key);
                label.TextChanged += (_, _) => f.Label = label.Text.Trim().Length > 0 ? label.Text.Trim() : f.Key;
                head.Children.Add(label);
                row.Children.Add(head);
                var opts = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
                var field = f;
                Button? typeChip = null;
                typeChip = Chip(TypeName(f.Type), () =>
                {
                    int i = Array.IndexOf(FieldValues.Types, field.Type);
                    field.Type = FieldValues.Types[(i + 1) % FieldValues.Types.Length];
                    typeChip!.Content = TypeName(field.Type);
                }, Lang.T("Click to change the kind of value", "انقر لتغيير نوع القيمة"));
                opts.Children.Add(typeChip);
                opts.Children.Add(SettingsPage.Choice([NoteField.Morning, NoteField.EndOfDay], f.Part, v => field.Part = v,
                    v => v == NoteField.Morning ? Lang.T("Asked in the morning", "يُسأل صباحًا") : Lang.T("Asked in the evening", "يُسأل مساءً")).With(c => c.Margin = new Thickness(0, 0, 0, 6)));
                row.Children.Add(opts);
                rows.Children.Add(row);
            }
            body.Children.Add(Card(rows));
        }
        else
        {
            body.Children.Add(Section(Lang.T("A plain note", "ملاحظة عادية")));
            body.Children.Add(Card(Muted(Lang.T("Its newest entry has neither tasks nor named lines. It will be listed with the normal notes instead.", "أحدث مدخل فيها بلا مهام ولا أسطر مسماة. ستُضاف مع الملاحظات العادية بدلًا من ذلك."), 12.5, "Brush.Text2"), new Thickness(12)));
        }

        body.Children.Add(Muted(Lang.T("Templates you add don't nudge you in this version; open them from Notes.", "القوالب التي تضيفها لا تذكّرك في هذا الإصدار؛ افتحها من الملاحظات."), 11.5).With(m => m.Margin = new Thickness(4, 10, 4, 0)));
        var buttons = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        buttons.Children.Add(SettingsPage.Button(Lang.T("Add template", "إضافة القالب"), Add, accent: true).With(b => b.Margin = new Thickness(0, 0, 8, 0)));
        buttons.Children.Add(SettingsPage.Button(Lang.T("Cancel", "إلغاء"), Close, ghost: true));
        body.Children.Add(buttons);
    }

    private void Add()
    {
        if (_template is not { } t) return;
        if (t.Name.Length == 0) t.Name = Path.GetFileNameWithoutExtension(t.File);
        if (t.Kind == NoteTemplate.KindPlain)
            Notes.Save(s => { if (!s.NormalNotes.Contains(t.File, StringComparer.OrdinalIgnoreCase)) s.NormalNotes.Add(t.File); });
        else
            Notes.Save(s => s.Templates.Add(t.Copy()));
        Added?.Invoke(t);
        Close();
    }
}
