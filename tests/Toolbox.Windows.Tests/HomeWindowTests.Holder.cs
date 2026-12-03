using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Toolbox.Core.Holder;
using Toolbox.Windows.Holder;
using Toolbox.Windows.Theme;

namespace Toolbox.Windows.Tests;

// The File Holder's panel, built off-screen (never shown; no input sent).
public partial class HomeWindowTests
{
    private static string HolderFolder()
    {
        var dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "holder-ui-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(System.IO.Path.Combine(dir, "docs"));
        System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "alpha.txt"), "alpha");
        System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "beta.txt"), "beta");
        System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "gamma.txt"), "gamma");
        return dir;
    }

    private static IEnumerable<string> HolderFiles(string dir) => new[] { "alpha.txt", "beta.txt", "gamma.txt", "docs" }.Select(n => System.IO.Path.Combine(dir, n));

    /// <summary>The panel with a full set, a missing file and a changed one, in light and dark, English and Arabic.</summary>
    private static void RenderHolder(string? snapshots, string theme, string lang)
    {
        var dir = HolderFolder();
        try
        {
            var store = new HolderStore(System.IO.Path.Combine(dir, "data", "holder.json"), new WindowsFileIdentity());
            var panel = new HolderPanel(store);
            var travel = store.CreateSet(Lang.T("Travel · London", "سفر · لندن"));
            store.Add(travel, HolderFiles(dir));
            var today = HolderService.Today();
            travel.Items[0].Note = Lang.T("Boarding pass, gate opens at 9", "بطاقة الصعود، تفتح البوابة 9");
            travel.Items[0].Tags = ["blue", "red"];
            travel.Items[0].Expires = today.AddDays(12);
            travel.Items[1].Expires = today.AddDays(-3);
            travel.Items[2].Expires = today.AddDays(200);
            travel.Items[2].Tags = ["green"];
            store.CreateSet(Lang.T("Research · Sleep", "بحث · النوم"));
            store.SetCurrent(travel);
            HolderRetry(() => System.IO.File.Delete(System.IO.Path.Combine(dir, "beta.txt")));
            HolderRetry(() => System.IO.File.AppendAllText(System.IO.Path.Combine(dir, "gamma.txt"), " and a lot more"));
            panel.Refresh();
            panel.List.SelectedIndex = 0;

            Assert.Equal(4, panel.List.Items.Count);
            Assert.Equal(Lang.IsArabic ? "تم اختيار 1" : "1 file picked", panel.PickedText);
            // The extras show: tag dots, the note, and a date chip on each dated row.
            var first = (ListBoxItem)panel.List.Items[0];
            Assert.Equal(2, Descendants<System.Windows.Shapes.Ellipse>(first).Count());
            Assert.Contains(Descendants<TextBlock>(first), t => t.Text == travel.Items[0].Note);
            for (int i = 0; i < 3; i++)
            {
                var date = travel.Items[i].Expires!.Value;
                var chip = HolderText.ExpiryChip(HolderExpiry.Of(date, today), date);
                Assert.Contains(Descendants<TextBlock>((ListBoxItem)panel.List.Items[i]), t => t.Text == chip);
            }
            Assert.Equal(3, panel.List.Items.Cast<ListBoxItem>().Count(r => ((HolderItem)r.Tag).Expires is not null));
            Assert.Equal(8, panel.FooterButtons.Count);
            Assert.All(panel.FooterButtons, b => Assert.True(b.IsEnabled));
            var content = (FrameworkElement)panel.Content;
            panel.Content = null;
            var frame = new Border
            {
                Child = content,
                Background = theme == "dark"
                    ? new LinearGradientBrush(Color.FromRgb(0x10, 0x16, 0x2C), Color.FromRgb(0x24, 0x10, 0x22), 30)
                    : new LinearGradientBrush(Color.FromRgb(0xD6, 0xE0, 0xF6), Color.FromRgb(0xF4, 0xE4, 0xEC), 30),
                FlowDirection = Lang.Flow,
            };
            Layout(frame, 470, 560);
            Assert.True(content.ActualHeight > 300, "the panel should lay out its tabs, list and buttons");
            Assert.Equal(Lang.IsArabic ? FlowDirection.RightToLeft : FlowDirection.LeftToRight, panel.FlowDirection);
            Save(snapshots, frame, 470, 560, $"holder-{theme}-{lang}");
            panel.Close();
        }
        finally
        {
            try { System.IO.Directory.Delete(dir, recursive: true); } catch (System.IO.IOException) { }
        }
    }

    /// <summary>The panel's behaviour with a real store: picking, search, take out, sets, drag data, drops, find it.</summary>
    private static void CheckHolderFlow()
    {
        Lang.Set("en");
        var dir = HolderFolder();
        try
        {
            var store = new HolderStore(System.IO.Path.Combine(dir, "data", "holder.json"), new WindowsFileIdentity());
            var panel = new HolderPanel(store);
            Assert.Equal(1, panel.AddFiles(HolderFiles(dir).Take(1))); // the first drop makes "My files"
            Assert.Equal("My files", store.Current!.Name);
            Assert.Equal(0, panel.AddFiles(HolderFiles(dir).Take(1)));
            Assert.Equal("Already kept here.", panel.NoteText);
            Assert.Equal(3, panel.AddFiles(HolderFiles(dir)));
            panel.Refresh();
            Assert.Equal(4, panel.List.Items.Count);
            Assert.Equal("0 files picked", panel.PickedText);

            // Picking: select all, then a drag carries the existing ones only, as copies.
            panel.List.SelectAll();
            Assert.Equal(4, panel.Picked.Count);
            Assert.Equal("4 files picked", panel.PickedText);
            HolderRetry(() => System.IO.File.Delete(System.IO.Path.Combine(dir, "beta.txt")));
            var payload = HolderPayload.Of(panel.Picked, store);
            Assert.Equal(1, payload.Missing);
            Assert.Equal(3, ((string[])payload.Data!.GetData(DataFormats.FileDrop)!).Length);
            Assert.DoesNotContain(payload.Paths, p => p.EndsWith("beta.txt"));

            // Copy puts the same three files on the clipboard (retried: other tests share it).
            string[]? copied = null;
            for (int attempt = 0; attempt < 8 && copied is null; attempt++)
            {
                panel.CopyPicked();
                try { copied = Clipboard.ContainsFileDropList() ? Clipboard.GetFileDropList().Cast<string>().ToArray() : null; }
                catch (System.Runtime.InteropServices.ExternalException) { }
                if (copied is null) Thread.Sleep(80);
            }
            if (copied is not null) Assert.Equal(3, copied.Length);

            // Search filters by name.
            panel.Refresh();
            panel.Search.Text = "mm";
            Assert.Single(panel.List.Items);
            panel.Search.Text = "";
            Assert.Equal(4, panel.List.Items.Count);

            // Take out removes the reference only.
            panel.List.SelectedItems.Clear();
            ((ListBoxItem)panel.List.Items[0]).IsSelected = true;
            var first = panel.Picked[0].Path;
            panel.TakeOut();
            Assert.Equal(3, store.Current.Items.Count);
            Assert.True(System.IO.File.Exists(first));

            // Find it: the missing file turns up in its old folder tree (same name and size).
            var beta = store.Current.Items.First(i => i.Path.EndsWith("beta.txt"));
            panel.Refresh();
            var lost = beta.Path;
            System.IO.Directory.CreateDirectory(System.IO.Path.Combine(dir, "docs", "old"));
            var elsewhere = System.IO.Path.Combine(dir, "docs", "old", "beta.txt");
            System.IO.File.WriteAllText(elsewhere, "beta");
            var find = panel.FindIt(beta);
            Pump(() => find.IsCompleted, "Find it");
            find.GetAwaiter().GetResult();
            Assert.Equal(elsewhere, beta.Path);
            Assert.NotEqual(lost, beta.Path);

            // Sets: rename and delete from the strip.
            panel.BeginRename();
            Assert.True(panel.StripOpen);
            var name = Descendants<TextBox>(panel.Strip).First();
            name.Text = "Travel · London";
            Descendants<Button>(panel.Strip).First(b => b.Content as string == "Rename").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.False(panel.StripOpen);
            Assert.Equal("Travel · London", store.Current.Name);

            panel.BeginNewSet();
            Descendants<Button>(panel.Strip).First(b => b.Content as string == "Make").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.Equal(2, store.Sets.Count);
            Assert.Empty(store.Current.Items);

            panel.BeginDeleteSet();
            Assert.True(panel.StripOpen);
            Descendants<Button>(panel.Strip).First(b => b.Content as string == "Keep it").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.Equal(2, store.Sets.Count);
            panel.BeginDeleteSet();
            Descendants<Button>(panel.Strip).First(b => b.Content as string == "Delete set").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.Single(store.Sets);
            Assert.Equal("Travel · London", store.Current!.Name);
            Assert.True(System.IO.File.Exists(elsewhere), "deleting a set never touches the files");
            panel.Close();
        }
        finally
        {
            try { System.IO.Directory.Delete(dir, recursive: true); } catch (System.IO.IOException) { }
        }
    }

    /// <summary>The row icons are read on a background thread and can hold a file for a moment: try again briefly.</summary>
    private static void HolderRetry(Action action)
    {
        for (int attempt = 0; ; attempt++)
        {
            try { action(); return; }
            catch (System.IO.IOException) when (attempt < 40) { Thread.Sleep(50); }
        }
    }

    private static ListBoxItem HolderRow(HolderPanel panel, string name) =>
        panel.List.Items.Cast<ListBoxItem>().First(i => ((HolderItem)i.Tag).Path.EndsWith(name, StringComparison.OrdinalIgnoreCase));

    private static void HolderPick(HolderPanel panel, params string[] names)
    {
        panel.List.SelectedItems.Clear();
        foreach (var name in names) HolderRow(panel, name).IsSelected = true;
    }

    private static string HolderOrder(HolderStore store) => string.Join(",", store.Current!.Items.Select(i => System.IO.Path.GetFileNameWithoutExtension(i.Path)));

    private static void ClickButton(DependencyObject root, string text) =>
        Descendants<Button>(root).First(b => b.Content as string == text).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    /// <summary>
    /// The panel's extras with a real store and fake outside actions: right-click menu, colours, note, date
    /// picker and chips, order (Alt+arrows and drops), footer actions, copy to folder, print asking, and the
    /// search inside PDFs (found with its page, replaced by a newer search).
    /// </summary>
    private static void CheckHolderExtras()
    {
        Lang.Set("en");
        var today = new DateOnly(2027, 1, 10);
        HolderService.Today = () => today;
        var dir = HolderFolder();
        try
        {
            for (int i = 1; i <= 6; i++) System.IO.File.WriteAllText(System.IO.Path.Combine(dir, $"p{i}.txt"), "p" + i);
            var dataFile = System.IO.Path.Combine(dir, "data", "holder.json");
            var store = new HolderStore(dataFile, new WindowsFileIdentity());
            var panel = new HolderPanel(store);
            List<string> shared = [], onePdf = [], fit = [], printed = [];
            var folder = System.IO.Path.Combine(dir, "out folder");
            panel.Actions = new HolderActions
            {
                Share = p => shared.AddRange(p),
                OnePdf = p => { onePdf.AddRange(p); return new OnePdfOutcome("joined"); },
                FitSize = p => fit.AddRange(p),
                Print = printed.Add,
                PickFolder = () => folder,
            };
            panel.AddFiles(HolderFiles(dir));
            panel.Refresh();
            Assert.Equal("alpha,beta,gamma,docs", HolderOrder(store));
            Assert.All(panel.FooterButtons, b => Assert.False(b.IsEnabled)); // nothing picked

            // Right-click menu: note, tags (six colours), expiry, show, take out.
            HolderPick(panel, "alpha.txt");
            var menu = panel.BuildMenu();
            var headers = menu.Items.OfType<MenuItem>().Select(m => (string)m.Header).ToList();
            Assert.Equal(["Open", "Note…", "Tags", "Expiry…", "Show in folder", "Take out"], headers);
            var tagMenu = menu.Items.OfType<MenuItem>().First(m => (string)m.Header == "Tags");
            Assert.Equal(6, tagMenu.Items.Count);
            tagMenu.Items.OfType<MenuItem>().First(m => (string)m.Header == "Blue").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Assert.Equal(["blue"], store.Current!.Items[0].Tags);
            Assert.Single(Descendants<System.Windows.Shapes.Ellipse>(HolderRow(panel, "alpha.txt")));
            Assert.True(panel.BuildMenu().Items.OfType<MenuItem>().First(m => (string)m.Header == "Tags").Items.OfType<MenuItem>().First(m => (string)m.Header == "Blue").IsChecked);
            panel.ToggleTag("blue");
            Assert.Empty(store.Current.Items[0].Tags);

            // Note: shown on the row, found by the name search, cleared by saving nothing.
            panel.BeginNote();
            Assert.True(panel.StripOpen);
            Descendants<TextBox>(panel.Strip).First().Text = "renew before the trip";
            ClickButton(panel.Strip, "Save");
            Assert.False(panel.StripOpen);
            Assert.Equal("renew before the trip", store.Current.Items[0].Note);
            Assert.Contains(Descendants<TextBlock>(HolderRow(panel, "alpha.txt")), t => t.Text == "renew before the trip");
            panel.Search.Text = "the trip";
            Assert.Single(panel.List.Items);
            panel.Search.Text = "";
            Assert.Equal(4, panel.List.Items.Count);

            // Date picker: a day sets "Valid to"; the chip is amber within 30 days and red once past.
            HolderPick(panel, "alpha.txt");
            panel.BeginExpiry();
            var picker = Descendants<HolderDatePicker>(panel.Strip).First();
            Assert.Equal(new DateOnly(2027, 1, 1), picker.Shown);
            picker.ShowMonth(1);
            Assert.Equal(new DateOnly(2027, 2, 1), picker.Shown);
            picker.Pick(today.AddDays(12));
            Assert.False(panel.StripOpen);
            Assert.Equal(today.AddDays(12), store.Current.Items[0].Expires);
            Border ChipOf(string name) => Descendants<Border>(HolderRow(panel, name)).First(b => b.Child is TextBlock t && (t.Text.StartsWith("Expire") || t.Text.StartsWith("Valid")));
            Assert.Equal("Expires in 12 days", ((TextBlock)ChipOf("alpha.txt").Child).Text);
            Assert.Same(Application.Current.Resources["Brush.Warning"], ChipOf("alpha.txt").BorderBrush);
            HolderPick(panel, "beta.txt");
            panel.BeginExpiry();
            Descendants<HolderDatePicker>(panel.Strip).First().Pick(today.AddDays(-3));
            Assert.Equal("Expired 3 days ago", ((TextBlock)ChipOf("beta.txt").Child).Text);
            Assert.Same(Application.Current.Resources["Brush.Danger"], ChipOf("beta.txt").BorderBrush);
            HolderPick(panel, "gamma.txt");
            panel.BeginExpiry();
            Descendants<HolderDatePicker>(panel.Strip).First().Pick(today.AddDays(200));
            Assert.StartsWith("Valid to ", ((TextBlock)ChipOf("gamma.txt").Child).Text);
            HolderPick(panel, "gamma.txt");
            panel.BeginExpiry();
            ClickButton(panel.Strip, "No date");
            Assert.Null(store.Current.Items[2].Expires);

            // Order: Alt+Up/Down and drops move the picked files; the order is saved.
            HolderPick(panel, "gamma.txt");
            panel.MovePicked(-1);
            Assert.Equal("alpha,gamma,beta,docs", HolderOrder(store));
            Assert.Equal("gamma", System.IO.Path.GetFileNameWithoutExtension(panel.Picked.Single().Path)); // still picked
            panel.MovePicked(1);
            panel.MovePicked(1);
            Assert.Equal("alpha,beta,docs,gamma", HolderOrder(store));
            panel.MovePicked(1);
            Assert.Equal("alpha,beta,docs,gamma", HolderOrder(store));
            HolderPick(panel, "docs");
            Assert.True(panel.MoveBefore(store.Current.Items[0]));
            Assert.Equal("docs,alpha,beta,gamma", HolderOrder(store));
            Assert.Equal("docs,alpha,beta,gamma", string.Join(",", HolderStore.Load(dataFile, new WindowsFileIdentity()).Current!.Items.Select(i => System.IO.Path.GetFileNameWithoutExtension(i.Path))));
            Assert.Equal(["docs", "alpha", "beta", "gamma"], panel.List.Items.Cast<ListBoxItem>().Select(r => System.IO.Path.GetFileNameWithoutExtension(((HolderItem)r.Tag).Path)));
            panel.Search.Text = "a";
            HolderPick(panel, "alpha.txt");
            panel.MovePicked(1);
            Assert.False(panel.CanReorder, "no reordering while a search hides part of the list");
            Assert.Equal("docs,alpha,beta,gamma", HolderOrder(store));
            panel.Search.Text = "";

            // Footer actions get the picked files, in list order.
            HolderPick(panel, "gamma.txt", "alpha.txt");
            panel.SendPicked();
            panel.MakeOnePdf();
            Assert.Equal("joined", panel.NoteText);
            panel.FitSize();
            Assert.Equal(["alpha.txt", "gamma.txt"], shared.Select(System.IO.Path.GetFileName));
            Assert.Equal(["alpha.txt", "gamma.txt"], onePdf.Select(System.IO.Path.GetFileName));
            Assert.Equal(onePdf, fit);

            // Copy to folder: nothing is overwritten.
            panel.CopyToFolder();
            Assert.Equal("Copied 2 files to out folder.", panel.NoteText);
            panel.CopyToFolder();
            Assert.Equal(["alpha (2).txt", "alpha.txt", "gamma (2).txt", "gamma.txt"], System.IO.Directory.GetFiles(folder).Select(System.IO.Path.GetFileName).Order(StringComparer.Ordinal).ToArray());
            Assert.Equal("alpha", System.IO.File.ReadAllText(System.IO.Path.Combine(folder, "alpha (2).txt")));

            // Print: up to five at once, more asks first.
            panel.PrintPicked();
            Assert.Equal(2, printed.Count);
            panel.AddFiles(Enumerable.Range(1, 6).Select(i => System.IO.Path.Combine(dir, $"p{i}.txt")));
            panel.Refresh();
            panel.List.SelectAll();
            panel.PrintPicked();
            Assert.Equal(2, printed.Count);
            Assert.True(panel.StripOpen);
            ClickButton(panel.Strip, "Print them");
            Assert.False(panel.StripOpen);
            Assert.Equal(2 + 9, printed.Count); // the folder is not printed
            Assert.DoesNotContain(printed, p => System.IO.Directory.Exists(p));

            // Search inside PDFs: found with its page; a newer search replaces the older one.
            var contract = HolderTestSupport.Pdf(System.IO.Path.Combine(dir, "Contract.pdf"), "Introduction and parties", "Termination notice: thirty days in writing.");
            panel.AddFiles([contract]);
            panel.SetMode(true);
            Assert.True(panel.InsidePdfs);
            Assert.Equal(Visibility.Collapsed, panel.List.Visibility);
            Assert.Equal(Visibility.Visible, panel.Hits.Visibility);
            panel.Search.Text = "termination";
            var search = panel.SearchInsideNow();
            Pump(() => search.IsCompleted, "the search inside PDFs");
            DoEvents();
            Assert.Single(panel.Hits.Items);
            var hit = (PdfHit)((ListBoxItem)panel.Hits.Items[0]).Tag;
            Assert.Equal(2, hit.Page);
            Assert.Equal(contract, hit.Path);
            (string Path, int Page)? opened = null;
            panel.Actions.OpenAtPage = (path, page) => opened = (path, page);
            panel.OpenHit(hit);
            Assert.Equal((contract, 2), opened); // the viewer is told the page
            Assert.Contains(Descendants<TextBlock>((ListBoxItem)panel.Hits.Items[0]), t => t.Text.StartsWith("p. 2: ") && t.Text.Contains("Termination notice"));
            panel.Search.Text = "introduction";
            var first = panel.SearchInsideNow();
            panel.Search.Text = "writing";
            var second = panel.SearchInsideNow();
            Pump(() => first.IsCompleted && second.IsCompleted, "the newer search");
            DoEvents();
            Assert.Single(panel.Hits.Items);
            Assert.Equal(2, ((PdfHit)((ListBoxItem)panel.Hits.Items[0]).Tag).Page);
            panel.Search.Text = "zebra";
            var none = panel.SearchInsideNow();
            Pump(() => none.IsCompleted, "a search with no match");
            DoEvents();
            Assert.Empty(panel.Hits.Items);
            panel.SetMode(false);
            Assert.False(panel.InsidePdfs);
            Assert.Equal(Visibility.Visible, panel.List.Visibility);

            // One PDF for real: PDFs and pictures join beside the first file, then it can be shown or kept.
            panel.Search.Text = "";
            panel.Actions.OnePdf = HolderActions.OnePdfDefault;
            HolderPick(panel, "Contract.pdf");
            panel.MakeOnePdf();
            var joined = System.IO.Path.Combine(dir, "Contract Joined.pdf");
            Assert.True(System.IO.File.Exists(joined), panel.NoteText);
            Assert.Equal(joined, panel.JoinedPath);
            Assert.True(panel.StripOpen);
            Assert.DoesNotContain(store.Current!.Items, i => i.Path == joined);
            panel.KeepJoined();
            Assert.False(panel.StripOpen);
            Assert.Contains(store.Current!.Items, i => i.Path == joined);
            HolderPick(panel, "Contract.pdf");
            panel.MakeOnePdf();
            Assert.True(System.IO.File.Exists(System.IO.Path.Combine(dir, "Contract Joined (2).pdf"))); // never over the first
            panel.Close();
        }
        finally
        {
            HolderService.Reset();
            try { System.IO.Directory.Delete(dir, recursive: true); } catch (System.IO.IOException) { }
        }
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            if (child is T match) yield return match;
            foreach (var inner in Descendants<T>(child)) yield return inner;
        }
    }
}
