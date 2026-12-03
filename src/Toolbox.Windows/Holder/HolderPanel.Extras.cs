using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Toolbox.Core.Holder;
using Toolbox.Windows.Home;
using Toolbox.Windows.Shell;
using Toolbox.Windows.Theme;

namespace Toolbox.Windows.Holder;

// The panel's ways to change what is kept: notes, colours, dates, order, the footer actions, and the search inside PDFs.
internal sealed partial class HolderPanel
{
    // ---- notes, colours, dates -----------------------------------------------------------------------

    private void OnRowMenu(object sender, ContextMenuEventArgs e)
    {
        if (sender is not ListBoxItem row) return;
        if (!row.IsSelected)
        {
            _list.SelectedItems.Clear();
            row.IsSelected = true;
        }
        row.ContextMenu = BuildMenu();
    }

    /// <summary>The right-click menu for the picked files: Note, Tags, Expiry, Show in folder, Take out.</summary>
    internal ContextMenu BuildMenu()
    {
        var picked = Picked;
        var menu = new ContextMenu { FlowDirection = Lang.Flow };
        menu.Items.Add(MenuEntry(Lang.T("Open", "فتح"), OpenAll));
        menu.Items.Add(new Separator());
        menu.Items.Add(MenuEntry(Lang.T("Note…", "ملاحظة…"), BeginNote));
        var tags = new MenuItem { Header = Lang.T("Tags", "الوسوم") };
        foreach (var key in HolderTagColours.Keys)
        {
            var entry = new MenuItem { Header = HolderText.TagName(key), Icon = TagDot(key), IsChecked = picked.Count > 0 && picked.All(i => i.Tags.Contains(key)), Tag = key };
            entry.Click += (_, _) => ToggleTag(key);
            tags.Items.Add(entry);
        }
        menu.Items.Add(tags);
        menu.Items.Add(MenuEntry(Lang.T("Expiry…", "تاريخ الانتهاء…"), BeginExpiry));
        menu.Items.Add(new Separator());
        menu.Items.Add(MenuEntry(Lang.T("Show in folder", "إظهار في المجلد"), ShowInFolder));
        menu.Items.Add(MenuEntry(Lang.T("Take out", "إخراج"), TakeOut));
        return menu;
    }

    private static MenuItem MenuEntry(string header, Action click)
    {
        var item = new MenuItem { Header = header };
        item.Click += (_, _) => click();
        return item;
    }

    /// <summary>Adds the colour to the picked files (or takes it off when they all have it).</summary>
    internal void ToggleTag(string colour)
    {
        var picked = Picked;
        if (picked.Count == 0) return;
        _store.ToggleTag(picked, colour);
        Refresh();
    }

    /// <summary>Opens the note line for the picked files (empty clears it).</summary>
    internal void BeginNote()
    {
        var picked = Picked;
        if (picked.Count == 0) return;
        var name = IOPath.GetFileName(picked[0].Path.TrimEnd('\\', '/'));
        EditName(picked[0].Note ?? "", Lang.T("Save", "حفظ"), text =>
        {
            _store.SetNote(picked, text);
            Refresh();
        }, maxLength: 160, label: Lang.T($"Note for {name}", $"ملاحظة على {name}") + (picked.Count > 1 ? Lang.T($" and {picked.Count - 1} more", $" و{picked.Count - 1} أخرى") : ""));
    }

    /// <summary>Opens the date picker for "Valid to" on the picked files.</summary>
    internal void BeginExpiry()
    {
        var picked = Picked;
        if (picked.Count == 0) return;
        var picker = new HolderDatePicker(picked[0].Expires, HolderService.Today);
        void Apply(DateOnly? date)
        {
            CloseStrip();
            _store.SetExpires(picked, date);
            Refresh();
            _list.Focus();
        }
        picker.Picked += day => Apply(day);
        var clear = SettingsPage.Button(Lang.T("No date", "بلا تاريخ"), () => Apply(null), ghost: true);
        var cancel = SettingsPage.Button(Lang.T("Cancel", "إلغاء"), OnStripEscape, ghost: true);
        foreach (var b in new[] { clear, cancel }) { b.Height = 30; b.Padding = new Thickness(12, 0, 12, 0); b.FontSize = 12.5; b.Margin = new Thickness(6, 0, 0, 0); }
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0), Children = { clear, cancel } };
        var title = new TextBlock { Text = Lang.T("Valid to (the day it stops being valid)", "صالح حتى (يوم انتهاء صلاحيته)"), FontSize = 12, Margin = new Thickness(0, 0, 0, 6), TextWrapping = TextWrapping.Wrap }
            .With(t => t.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text2"));
        picker.HorizontalAlignment = HorizontalAlignment.Center;
        OpenStrip(new StackPanel { Children = { title, picker, buttons } });
    }

    // ---- order ---------------------------------------------------------------------------------------

    /// <summary>Order can only be changed while the whole list shows.</summary>
    internal bool CanReorder => !_insidePdfMode && _search.Text.Trim().Length == 0 && _store.Current is not null;

    /// <summary>Alt+Up / Alt+Down: the picked files move one place; the order is saved.</summary>
    internal void MovePicked(int delta)
    {
        if (!CanReorder || _store.Current is not { } set) return;
        var picked = Picked;
        if (picked.Count == 0) return;
        if (_store.MoveBy(set, picked, delta)) Refresh();
        _list.Focus();
    }

    /// <summary>Puts the picked files just before this one (null: at the end) and saves.</summary>
    internal bool MoveBefore(HolderItem? before)
    {
        if (!CanReorder || _store.Current is not { } set) return false;
        bool moved = _store.MoveBefore(set, Picked, before);
        if (moved) Refresh();
        return moved;
    }

    /// <summary>A drag that started here ended over the list at this point (relative to the list).</summary>
    private void DropOnList(Point position)
    {
        if (!CanReorder) return;
        if (_list.InputHitTest(position) is DependencyObject hit && ItemsControl.ContainerFromElement(_list, hit) is ListBoxItem row)
        {
            int index = _list.Items.IndexOf(row);
            bool upper = _list.TranslatePoint(position, row).Y < row.ActualHeight / 2;
            HolderItem? before = upper ? (HolderItem)row.Tag : index + 1 < _list.Items.Count ? (HolderItem)((ListBoxItem)_list.Items[index + 1]).Tag : null;
            MoveBefore(before);
        }
        else if (position.Y >= 0 && position.Y <= _list.ActualHeight) MoveBefore(null);
    }

    // ---- actions on the picked files ------------------------------------------------------------------

    internal void SendPicked()
    {
        var payload = HolderPayload.Of(Picked, _store);
        if (payload.Paths.Count == 0) { Say(payload.Missing > 0 ? payload.MissingNote() : ""); return; }
        Actions.Share(payload.Paths);
        Say(payload.Missing > 0 ? payload.MissingNote() : "");
    }

    internal void CopyToFolder()
    {
        var payload = HolderPayload.Of(Picked, _store);
        if (payload.Paths.Count == 0) { Say(payload.Missing > 0 ? payload.MissingNote() : ""); return; }
        var folder = Actions.PickFolder();
        if (string.IsNullOrWhiteSpace(folder)) return;
        var outcome = HolderCopy.CopyInto(folder, payload.Paths);
        int n = outcome.Copied.Count;
        var where = IOPath.GetFileName(folder.TrimEnd('\\', '/')) is { Length: > 0 } leaf ? leaf : folder;
        Say((n == 0
                ? Lang.T("Nothing was copied.", "لم يُنسخ شيء.")
                : Lang.T(n == 1 ? $"Copied 1 file to {where}." : $"Copied {n} files to {where}.", n == 1 ? $"نُسخ ملف واحد إلى {where}." : $"نُسخت {n} ملفات إلى {where}."))
            + (outcome.Failed > 0 ? " " + Lang.T($"{outcome.Failed} could not be copied.", $"تعذّر نسخ {outcome.Failed}.") : "")
            + (payload.Missing > 0 ? " " + payload.MissingNote() : ""));
    }

    private IReadOnlyList<string> PickedFiles(out HolderPayload payload)
    {
        payload = HolderPayload.Of(Picked, _store);
        return payload.Paths.Where(File.Exists).ToList();
    }

    internal void MakeOnePdf()
    {
        var files = PickedFiles(out var payload);
        if (files.Count == 0) { Say(payload.Missing > 0 ? payload.MissingNote() : Lang.T("Pick some files first.", "اختر ملفات أولًا.")); return; }
        var outcome = Actions.OnePdf(files);
        Say(outcome.Line + (payload.Missing > 0 ? " " + payload.MissingNote() : ""));
        if (outcome.Path is { } made) OfferJoined(made);
    }

    /// <summary>After "One PDF": the new file can be shown in its folder or kept in the Holder.</summary>
    private void OfferJoined(string path)
    {
        Button Small(string text, Action click)
        {
            var b = SettingsPage.Button(text, click, ghost: true);
            b.Height = 30;
            b.Padding = new Thickness(12, 0, 12, 0);
            b.FontSize = 12.5;
            b.Margin = new Thickness(6, 0, 0, 0);
            return b;
        }
        var keep = Small(Lang.T("Keep in Holder", "حفظ في الحافظة"), KeepJoined);
        var show = Small(Lang.T("Show in folder", "إظهار في المجلد"), () => ShellActions.Reveal([path]));
        var close = Small(Lang.T("Done", "تم"), OnStripEscape);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0), Children = { close, keep, show } };
        var text = new TextBlock { Text = IOPath.GetFileName(path), TextWrapping = TextWrapping.Wrap, FontSize = 12.5, ToolTip = path };
        text.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text");
        OpenStrip(new StackPanel { Children = { text, buttons } });
        JoinedPath = path;
    }

    /// <summary>The file "One PDF" made last (for the strip's buttons and tests).</summary>
    internal string? JoinedPath { get; private set; }

    /// <summary>Keeps the joined PDF in the Holder (the strip's Keep button).</summary>
    internal void KeepJoined()
    {
        if (JoinedPath is { } path) { AddFiles([path]); CloseStrip(); }
    }

    internal void FitSize()
    {
        var files = PickedFiles(out var payload);
        if (files.Count == 0) { Say(payload.Missing > 0 ? payload.MissingNote() : Lang.T("Pick some files first.", "اختر ملفات أولًا.")); return; }
        Actions.FitSize(files);
        Say(payload.Missing > 0 ? payload.MissingNote() : "");
    }

    /// <summary>Above this many files, printing asks first.</summary>
    internal const int PrintAsk = 5;

    internal void PrintPicked()
    {
        var files = PickedFiles(out var payload);
        if (files.Count == 0) { Say(payload.Missing > 0 ? payload.MissingNote() : Lang.T("Pick some files first.", "اختر ملفات أولًا.")); return; }
        if (files.Count > PrintAsk)
            Confirm(Lang.T($"Print {files.Count} files?", $"طباعة {files.Count} ملفًا؟"), Lang.T("Print them", "اطبعها"), () => PrintAll(files), danger: false);
        else PrintAll(files);
    }

    private void PrintAll(IReadOnlyList<string> files)
    {
        foreach (var file in files) Actions.Print(file);
        Say(Lang.T(files.Count == 1 ? "Sent 1 file to the printer." : $"Sent {files.Count} files to the printer.", files.Count == 1 ? "أُرسل ملف واحد إلى الطابعة." : $"أُرسلت {files.Count} ملفات إلى الطابعة."));
    }

    // ---- search: names or inside PDFs ----------------------------------------------------------------

    private enum InsideState { Idle, NoPdfs, Running, Done }

    private InsideState _insideState;

    private Button Mode(string text, bool inside)
    {
        var b = new Button { Style = SettingsPage.Res("Lap.Button.Ghost"), Height = 26, Padding = new Thickness(11, 0, 11, 0), FontSize = 12, Margin = new Thickness(0, 0, 6, 0), Content = text };
        b.Click += (_, _) => SetMode(inside);
        return b;
    }

    private void RestyleMode()
    {
        foreach (var (button, on) in new[] { (_byName, !_insidePdfMode), (_insidePdfs, _insidePdfMode) })
        {
            if (on)
            {
                button.SetResourceReference(BackgroundProperty, "Brush.AccentSoft");
                button.SetResourceReference(BorderBrushProperty, "Brush.Accent");
            }
            else
            {
                button.ClearValue(BackgroundProperty);
                button.ClearValue(BorderBrushProperty);
            }
        }
    }

    /// <summary>Switches the search between file names (and notes) and the text inside the set's PDFs.</summary>
    internal void SetMode(bool insidePdfs)
    {
        if (_insidePdfMode == insidePdfs) return;
        _insidePdfMode = insidePdfs;
        _inside?.Cancel();
        _debounce.Stop();
        _hits.Items.Clear();
        _insideState = InsideState.Idle;
        RestyleMode();
        _searchHint.Text = insidePdfs ? Lang.T("Search inside PDFs", "ابحث داخل ملفات PDF") : Lang.T("Search by name or note", "ابحث بالاسم أو الملاحظة");
        _list.Visibility = insidePdfs ? Visibility.Collapsed : Visibility.Visible;
        _hits.Visibility = insidePdfs ? Visibility.Visible : Visibility.Collapsed;
        Say("");
        BuildRows();
        if (insidePdfs && _search.Text.Trim().Length > 0) _ = SearchInsideNow();
    }

    /// <summary>The words changed: the running search is dropped and a new one starts once typing pauses.</summary>
    private void QueryChangedInside()
    {
        _debounce.Stop();
        _inside?.Cancel();
        _hits.Items.Clear();
        _insideQuery = null;
        bool any = _search.Text.Trim().Length > 0;
        _insideState = any ? InsideState.Running : InsideState.Idle;
        if (any) _debounce.Start();
        ShowInsideState();
    }

    private void ShowInsideState()
    {
        if (!_insidePdfMode) return;
        _empty.Visibility = _hits.Items.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
        _empty.Text = _insideState switch
        {
            InsideState.Running => Lang.T("Looking inside the PDFs…", "جارٍ البحث داخل ملفات PDF…"),
            InsideState.NoPdfs => Lang.T("There are no PDFs in this set.", "لا توجد ملفات PDF في هذه المجموعة."),
            InsideState.Done => Lang.T("Nothing found. Scanned PDFs have no text to search.", "لا شيء. ملفات PDF الممسوحة لا تحوي نصًا للبحث."),
            _ => Lang.T("Type a word to look for it inside the PDFs of this set.", "اكتب كلمة للبحث عنها داخل ملفات PDF في هذه المجموعة."),
        };
    }

    /// <summary>
    /// Looks for the search words inside the set's PDFs now (on a background thread, page by page; a newer
    /// search or closing the panel cancels it). Hits show as "p. 4: …snippet…"; a click opens the PDF.
    /// </summary>
    internal Task SearchInsideNow(bool again = true)
    {
        var query = _search.Text.Trim();
        // The pause after typing fires this too: a search for these words that already runs or ran stands.
        if (!again && query == _insideQuery && _insideState is InsideState.Running or InsideState.Done) return _insideTask;
        _inside?.Cancel();
        _hits.Items.Clear();
        _insideQuery = query;
        if (!_insidePdfMode || query.Length == 0 || _store.Current is not { } set)
        {
            _insideState = InsideState.Idle;
            ShowInsideState();
            return _insideTask = Task.CompletedTask;
        }
        var pdfs = set.Items
            .Where(i => !i.IsFolder && HolderPdfSearch.IsPdf(i.Path) && File.Exists(i.Path) && !(_states.TryGetValue(i, out var st) && st.Status == HolderStatus.Missing))
            .Select(i => i.Path).ToList();
        if (pdfs.Count == 0)
        {
            _insideState = InsideState.NoPdfs;
            ShowInsideState();
            return _insideTask = Task.CompletedTask;
        }
        var cts = _inside = new CancellationTokenSource();
        _insideState = InsideState.Running;
        ShowInsideState();
        Say(Lang.T($"Looking inside {pdfs.Count} PDF{(pdfs.Count == 1 ? "" : "s")}…", $"جارٍ البحث داخل {pdfs.Count} من ملفات PDF…"));
        return _insideTask = RunInside(pdfs, query, cts);
    }

    /// <summary>For tests: the search that is running or last ran.</summary>
    internal Task InsideTask => _insideTask;

    private async Task RunInside(List<string> pdfs, string query, CancellationTokenSource cts)
    {
        var token = cts.Token;
        IReadOnlyList<PdfHit> all;
        try
        {
            all = await Task.Run(() => HolderPdfSearch.Search(pdfs, query, token, hit => Dispatcher.BeginInvoke(() => { if (!token.IsCancellationRequested) AddHit(hit); })), token);
        }
        catch (OperationCanceledException) { return; }
        if (token.IsCancellationRequested) return;
        _insideState = InsideState.Done;
        ShowInsideState();
        int files = all.Select(h => h.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        Say(all.Count == 0 ? "" : Lang.T(all.Count == 1 ? "Found it in 1 PDF." : $"Found {all.Count} places in {files} PDF{(files == 1 ? "" : "s")}.", all.Count == 1 ? "وُجدت في ملف PDF واحد." : $"وُجد {all.Count} موضعًا في {files} من ملفات PDF."));
    }

    private void AddHit(PdfHit hit)
    {
        var name = IOPath.GetFileName(hit.Path);
        var stack = new StackPanel { Margin = new Thickness(2, 1, 2, 1) };
        stack.Children.Add(new TextBlock { Text = name, FontSize = 13.5, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, FlowDirection = FlowDirection.LeftToRight, HorizontalAlignment = HorizontalAlignment.Left }
            .With(t => t.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text")));
        stack.Children.Add(new TextBlock { Text = Lang.T($"p. {hit.Page}: ", $"ص {hit.Page}: ") + hit.Snippet, FontSize = 12, TextWrapping = TextWrapping.Wrap, MaxHeight = 34, TextTrimming = TextTrimming.CharacterEllipsis }
            .With(t => t.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text2")));
        var row = new ListBoxItem { Content = stack, Tag = hit, ToolTip = hit.Path + "  ·  " + Lang.T($"page {hit.Page}", $"صفحة {hit.Page}"), Cursor = Cursors.Hand };
        row.MouseLeftButtonUp += (_, _) => OpenHit(hit);
        row.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; OpenHit(hit); } };
        _hits.Items.Add(row);
        _empty.Visibility = Visibility.Collapsed;
    }

    /// <summary>Opens the PDF in the viewer at the page where the words were found.</summary>
    internal void OpenHit(PdfHit hit)
    {
        if (!File.Exists(hit.Path)) { Say(Lang.T("That file is not there any more.", "هذا الملف لم يعد موجودًا.")); return; }
        Actions.OpenAtPage(hit.Path, hit.Page);
    }
}
