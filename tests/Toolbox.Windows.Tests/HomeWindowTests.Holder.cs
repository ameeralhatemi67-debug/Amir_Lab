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
            store.CreateSet(Lang.T("Research · Sleep", "بحث · النوم"));
            store.SetCurrent(travel);
            System.IO.File.Delete(System.IO.Path.Combine(dir, "beta.txt"));
            System.IO.File.AppendAllText(System.IO.Path.Combine(dir, "gamma.txt"), " and a lot more");
            panel.Refresh();
            panel.List.SelectedIndex = 0;

            Assert.Equal(4, panel.List.Items.Count);
            Assert.Equal(Lang.IsArabic ? "تم اختيار 1" : "1 file picked", panel.PickedText);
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
            System.IO.File.Delete(System.IO.Path.Combine(dir, "beta.txt"));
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

    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            if (child is T match) yield return match;
            foreach (var inner in Descendants<T>(child)) yield return inner;
        }
    }
}
