using Microsoft.Win32;
using Toolbox.Core.Holder;
using Toolbox.Windows.Holder;
using Toolbox.Windows.Shell;
using Toolbox.Windows.Theme;

namespace Toolbox.Windows.Tests;

/// <summary>Small helpers the Holder's tests share.</summary>
internal static class HolderTestSupport
{
    /// <summary>A PDF with real text, one string per page (Skia).</summary>
    public static string Pdf(string path, params string[] pages)
    {
        System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        using var stream = new SkiaSharp.SKFileWStream(path);
        using var doc = SkiaSharp.SKDocument.CreatePdf(stream);
        using var typeface = SkiaSharp.SKTypeface.FromFamilyName("Segoe UI") ?? SkiaSharp.SKTypeface.Default;
        using var font = new SkiaSharp.SKFont(typeface, 14);
        using var ink = new SkiaSharp.SKPaint { Color = SkiaSharp.SKColors.Black, IsAntialias = true };
        foreach (var text in pages)
        {
            var canvas = doc.BeginPage(595, 842);
            canvas.DrawText(text, 60, 120, SkiaSharp.SKTextAlign.Left, font, ink);
            doc.EndPage();
        }
        doc.Close();
        return path;
    }
}

/// <summary>The command line the Explorer entry starts the app with.</summary>
public class HolderArgumentsTests
{
    [Fact]
    public void Hold_takes_every_path_after_it_and_an_optional_set_name()
    {
        Assert.True(HolderArguments.TryParse(["--hold", @"C:\a b\one.pdf", @"C:\two", "--set", "Travel · London"], out var paths, out var set));
        Assert.Equal([@"C:\a b\one.pdf", @"C:\two"], paths);
        Assert.Equal("Travel · London", set);

        Assert.True(HolderArguments.TryParse([@"C:\x.txt", "--HOLD"], out var sendTo, out var none));
        Assert.Equal([@"C:\x.txt"], sendTo);
        Assert.Null(none);

        Assert.True(HolderArguments.TryParse(["--hold"], out var empty, out _));
        Assert.Empty(empty);
    }

    [Fact]
    public void Other_command_lines_are_not_hold_and_build_round_trips()
    {
        Assert.False(HolderArguments.TryParse(["--open", @"C:\x.pdf"], out _, out _));
        Assert.False(HolderArguments.TryParse([], out _, out _));
        var built = HolderArguments.Build([@"C:\a.pdf", @"C:\b"], "Research PDFs");
        Assert.Equal(["--hold", "--set", "Research PDFs", @"C:\a.pdf", @"C:\b"], built);
        Assert.True(HolderArguments.TryParse(built, out var paths, out var set));
        Assert.Equal([@"C:\a.pdf", @"C:\b"], paths);
        Assert.Equal("Research PDFs", set);
    }
}

/// <summary>"Add to Holder" in Explorer's menu and "Send to", written under a test registry root and a temp folder.</summary>
public class HolderShellTests : IDisposable
{
    private readonly string _root = $@"Software\FileToolboxTests\{Guid.NewGuid():N}\Classes";
    private readonly string _sendTo = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "holder-sendto-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        Registry.CurrentUser.DeleteSubKeyTree(_root.Split(@"\Classes")[0], throwOnMissingSubKey: false);
        try { System.IO.Directory.Delete(_sendTo, recursive: true); } catch (System.IO.IOException) { }
    }

    [Fact]
    public void The_verb_is_one_flat_entry_for_files_and_folders_and_comes_off_cleanly()
    {
        Assert.False(ShellIntegration.IsHolderMenuRegistered(_root));
        ShellIntegration.SetHolderMenu(true, _root);
        Assert.True(ShellIntegration.IsHolderMenuRegistered(_root));
        foreach (var where in new[] { "*", "Directory" })
        {
            using var key = Registry.CurrentUser.OpenSubKey($@"{_root}\{where}\shell\{ShellIntegration.HolderVerbKey}");
            Assert.NotNull(key);
            Assert.Equal("Player", key!.GetValue("MultiSelectModel"));
            Assert.False(string.IsNullOrWhiteSpace((string?)key.GetValue("")));
            using var command = key.OpenSubKey("command");
            Assert.Contains("--hold \"%1\"", (string)command!.GetValue("")!);
        }
        ShellIntegration.SetHolderMenu(false, _root);
        Assert.False(ShellIntegration.IsHolderMenuRegistered(_root));
        Assert.Null(Registry.CurrentUser.OpenSubKey($@"{_root}\*\shell\{ShellIntegration.HolderVerbKey}"));
        Assert.Null(Registry.CurrentUser.OpenSubKey($@"{_root}\Directory\shell\{ShellIntegration.HolderVerbKey}"));
        ShellIntegration.SetHolderMenu(false, _root); // already off: no error
    }

    [Fact]
    public void The_file_toolbox_entry_is_left_alone()
    {
        ShellIntegration.SetContextMenu(true, _root);
        ShellIntegration.SetHolderMenu(true, _root);
        ShellIntegration.SetHolderMenu(false, _root);
        Assert.True(ShellIntegration.IsContextMenuRegistered(_root));
    }

    [Fact]
    public void Send_to_makes_and_removes_its_own_shortcut_in_the_folder_given()
    {
        System.IO.Directory.CreateDirectory(_sendTo);
        Assert.False(ShellIntegration.IsSendToHolderRegistered(_sendTo));
        ShellIntegration.SetSendToHolder(true, _sendTo);
        Assert.True(ShellIntegration.IsSendToHolderRegistered(_sendTo));
        Assert.EndsWith("Imp Lab Holder.lnk", ShellIntegration.SendToHolderShortcutPath(_sendTo));
        ShellIntegration.SetSendToHolder(false, _sendTo);
        Assert.False(ShellIntegration.IsSendToHolderRegistered(_sendTo));
    }
}

/// <summary>Search inside kept PDFs: real text in generated PDFs, page numbers, snippets and cancelling.</summary>
public sealed class HolderPdfSearchTests : IDisposable
{
    private readonly string _dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "holder-pdf-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { System.IO.Directory.Delete(_dir, recursive: true); } catch (System.IO.IOException) { }
    }

    private string Pdf(string name, params string[] pages) => HolderTestSupport.Pdf(System.IO.Path.Combine(_dir, name), pages);

    [Fact]
    public void A_word_is_found_with_its_page_number_and_the_words_around_it()
    {
        var report = Pdf("Report.pdf", "Cover page with nothing special", "Second page: the quarterly figures were strong this year.", "Third page");
        var other = Pdf("Other.pdf", "Unrelated text only");
        var hits = HolderPdfSearch.Search([report, other], "QUARTERLY", CancellationToken.None);
        var hit = Assert.Single(hits);
        Assert.Equal(report, hit.Path);
        Assert.Equal(2, hit.Page);
        Assert.Contains("quarterly figures", hit.Snippet);
        Assert.Empty(HolderPdfSearch.Search([report], "zebra", CancellationToken.None));
        Assert.Empty(HolderPdfSearch.Search([report], "   ", CancellationToken.None));
    }

    [Fact]
    public void Each_page_is_reported_once_and_a_broken_file_is_skipped()
    {
        var path = Pdf("Many.pdf", "visa one", "visa two", "no match", "visa four");
        var broken = System.IO.Path.Combine(_dir, "Broken.pdf");
        System.IO.File.WriteAllText(broken, "this is not a pdf");
        var hits = HolderPdfSearch.Search([broken, path], "visa", CancellationToken.None);
        Assert.Equal([1, 2, 4], hits.Select(h => h.Page));
    }

    [Fact]
    public void A_search_can_be_cancelled_between_pages()
    {
        var path = Pdf("Cancel.pdf", "visa 1", "visa 2", "visa 3", "visa 4");
        using var cts = new CancellationTokenSource();
        int seen = 0;
        Assert.Throws<OperationCanceledException>(() => HolderPdfSearch.Search([path], "visa", cts.Token, _ => { seen++; cts.Cancel(); }));
        Assert.Equal(1, seen);
        Assert.Throws<OperationCanceledException>(() => HolderPdfSearch.Search([path], "visa", cts.Token));
    }

    [Fact]
    public void Snippets_are_one_line_and_marked_where_they_were_cut()
    {
        var text = new string('x', 100) + "\r\n needle \r\n" + new string('y', 100);
        var snippet = HolderPdfSearch.Snippet(text, text.IndexOf("needle", StringComparison.Ordinal), 6);
        Assert.StartsWith("…", snippet);
        Assert.EndsWith("…", snippet);
        Assert.DoesNotContain("\n", snippet);
        Assert.Contains("needle", snippet);
        Assert.Equal("short needle text", HolderPdfSearch.Snippet("short needle text", 6, 6));
        Assert.True(HolderPdfSearch.IsPdf(@"C:\x\A.PDF"));
        Assert.False(HolderPdfSearch.IsPdf(@"C:\x\A.docx"));
    }
}

/// <summary>The service other code calls: Keep, the toast text, the reminders (a store in a temp folder, nothing shown).</summary>
[Collection(AppLanguageCollection.Name)]
public sealed class HolderServiceTests : IDisposable
{
    private readonly string _dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "holder-svc-" + Guid.NewGuid().ToString("N"));
    private readonly List<(string Title, string Text, int Stacked)> _toasts = [];

    public HolderServiceTests()
    {
        System.IO.Directory.CreateDirectory(_dir);
        Lang.Set("en");
        HolderService.UseStore(HolderStore.Load(System.IO.Path.Combine(_dir, "data", "holder.json"), new NoFileIdentity()));
        HolderService.Notify = (title, text, stacked) => _toasts.Add((title, text, stacked));
    }

    public void Dispose()
    {
        HolderService.Reset();
        try { System.IO.Directory.Delete(_dir, recursive: true); } catch (System.IO.IOException) { }
    }

    private string Make(string name)
    {
        var path = System.IO.Path.Combine(_dir, name);
        System.IO.File.WriteAllText(path, name);
        return path;
    }

    [Fact]
    public void Keep_adds_dedupes_targets_named_sets_and_says_what_it_did()
    {
        int kept = 0;
        void OnKept() => kept++;
        HolderService.Kept += OnKept;
        try
        {
            var a = Make("a.txt");
            var b = Make("b.txt");
            var c = Make("c.txt");
            var first = HolderService.Keep([a, b, c], "Travel · London");
            Assert.Equal(3, first.Added);
            Assert.Equal("Kept 3 files in Travel · London", Assert.Single(_toasts).Text);
            Assert.Equal(1, kept);

            var again = HolderService.Keep([a, Make("d.txt")], "travel · london");
            Assert.Equal(1, again.Added);
            Assert.Equal(1, again.Skipped);
            Assert.Equal("Kept 1 file in Travel · London", _toasts[^1].Text);
            Assert.Equal(4, HolderService.Store.FindSet("Travel · London")!.Items.Count);

            var none = HolderService.Keep([a], null);
            Assert.Equal(0, none.Added);
            Assert.Equal("Already in Travel · London", _toasts[^1].Text);

            HolderService.Keep([Make("e.txt")], "Research PDFs", notify: false);
            Assert.Equal(3, _toasts.Count);
            Assert.Equal("Research PDFs", HolderService.Store.Current!.Name);
            Assert.Equal(2, HolderService.Store.Sets.Count);
            Assert.Equal(4, kept);
        }
        finally { HolderService.Kept -= OnKept; }
    }

    [Fact]
    public void Keep_in_arabic_names_the_set()
    {
        Lang.Set("ar");
        try
        {
            HolderService.Keep([Make("a.txt"), Make("b.txt")], "سفر");
            Assert.Equal("حُفظت 2 ملفات في سفر", _toasts[^1].Text);
        }
        finally { Lang.Set("en"); }
    }

    [Fact]
    public void Reminders_say_the_file_and_the_days_once_per_file_per_day()
    {
        var today = new DateOnly(2027, 1, 10);
        HolderService.Today = () => today;
        var visa = Make("Visa approval.pdf");
        var lease = Make("Lease.pdf");
        var passport = Make("Passport.pdf");
        var later = Make("Later.pdf");
        HolderService.Keep([visa, lease, passport, later], null, notify: false);
        var items = HolderService.Store.Current!.Items;
        HolderService.Store.SetExpires([items[0]], today.AddDays(12));
        HolderService.Store.SetExpires([items[1]], today);
        HolderService.Store.SetExpires([items[2]], today.AddDays(1));
        HolderService.Store.SetExpires([items[3]], today.AddDays(90));

        Assert.Equal(3, HolderService.RemindExpiring());
        Assert.Equal(["Lease.pdf expires today", "Passport.pdf expires tomorrow", "Visa approval.pdf expires in 12 days"], _toasts.Select(t => t.Text));
        Assert.Equal([0, 1, 2], _toasts.Select(t => t.Stacked));

        Assert.Equal(0, HolderService.RemindExpiring());
        Assert.Equal(3, _toasts.Count);
        Assert.Equal(new DateOnly(2027, 1, 10), HolderService.Store.Current.Items[0].RemindedOn);

        HolderService.Today = () => today.AddDays(1);
        Assert.Equal(2, HolderService.RemindExpiring()); // the one that ended today is past now: no reminder
    }

    [Fact]
    public void More_than_three_reminders_end_with_one_summary()
    {
        var today = new DateOnly(2027, 1, 10);
        HolderService.Today = () => today;
        HolderService.Keep(Enumerable.Range(1, 5).Select(i => Make($"f{i}.txt")), null, notify: false);
        HolderService.Store.SetExpires(HolderService.Store.Current!.Items, today.AddDays(5));
        Assert.Equal(5, HolderService.RemindExpiring());
        Assert.Equal(4, _toasts.Count);
        Assert.Contains("2 more files expire within 30 days", _toasts[^1].Text);
    }

    [Fact]
    public void The_sentences_of_the_date_chip()
    {
        var d = new DateOnly(2027, 3, 12);
        Assert.Equal("Expired 3 days ago", HolderText.ExpiryChip(new ExpiryInfo(ExpiryState.Past, -3), d));
        Assert.Equal("Expired yesterday", HolderText.ExpiryChip(new ExpiryInfo(ExpiryState.Past, -1), d));
        Assert.Equal("Expires today", HolderText.ExpiryChip(new ExpiryInfo(ExpiryState.Soon, 0), d));
        Assert.Equal("Expires in 12 days", HolderText.ExpiryChip(new ExpiryInfo(ExpiryState.Soon, 12), d));
        Assert.Equal("Valid to 12 Mar 2027", HolderText.ExpiryChip(new ExpiryInfo(ExpiryState.Later, 90), d));
    }

    [Fact]
    public void The_explorer_selection_of_no_window_is_empty()
    {
        Assert.Empty(ExplorerSelection.Of(IntPtr.Zero));
    }
}
