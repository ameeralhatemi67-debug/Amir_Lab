using Toolbox.Core.Holder;

namespace Toolbox.Core.Tests;

/// <summary>The Holder's ways in (Keep), order, notes, colours, dates, reminders and copying out.</summary>
public sealed class HolderExtrasTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "holder-extras-" + Guid.NewGuid().ToString("N"));

    public HolderExtrasTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    private string Make(string name, string text = "hello")
    {
        var path = Path.Combine(_dir, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    private HolderStore Store() => HolderStore.Load(Path.Combine(_dir, "data", "holder.json"), new NoFileIdentity());

    // ---- Keep ------------------------------------------------------------------------------------------

    [Fact]
    public void Keep_without_a_name_uses_the_current_set_and_skips_what_is_kept_or_missing()
    {
        var store = Store();
        var a = Make("a.txt");
        var b = Make("b.txt");
        var first = store.Keep([a, Path.Combine(_dir, "nope.txt")]);
        Assert.Equal("My files", first.Set.Name);
        Assert.Equal(1, first.Added);
        Assert.Equal(1, first.Skipped);
        var second = store.Keep([a, b]);
        Assert.Same(first.Set, second.Set);
        Assert.Equal(1, second.Added);
        Assert.Equal(2, first.Set.Items.Count);
        Assert.Single(store.Sets);
    }

    [Fact]
    public void Keep_with_a_name_finds_it_ignoring_case_or_makes_it_and_makes_it_current()
    {
        var store = Store();
        var plain = store.CreateSet("Plain");
        var a = Make("a.txt");
        var made = store.Keep([a], "Travel · London");
        Assert.Equal("Travel · London", made.Set.Name);
        Assert.Equal(made.Set.Id, store.Data.Current);
        Assert.Empty(plain.Items);

        var again = store.Keep([Make("b.txt")], "  travel · LONDON ");
        Assert.Same(made.Set, again.Set);
        Assert.Equal(2, made.Set.Items.Count);
        Assert.Equal(2, store.Sets.Count);
        Assert.Equal(made.Set.Id, Store().Data.Current);
    }

    // ---- order -----------------------------------------------------------------------------------------

    private (HolderStore Store, HolderSet Set) Five()
    {
        var store = Store();
        var set = store.CreateSet("Five");
        store.Add(set, "abcde".Select(c => Make(c + ".txt")));
        return (store, set);
    }

    private static string Names(HolderSet set) => string.Concat(set.Items.Select(i => Path.GetFileNameWithoutExtension(i.Path)));

    [Fact]
    public void Items_move_before_another_or_to_the_end_and_the_order_is_saved()
    {
        var (store, set) = Five();
        Assert.True(store.MoveBefore(set, [set.Items[3], set.Items[4]], set.Items[1]));
        Assert.Equal("adebc", Names(set));
        Assert.True(store.MoveBefore(set, [set.Items[0]], null));
        Assert.Equal("debca", Names(set));
        Assert.False(store.MoveBefore(set, [set.Items[1]], set.Items[1]), "dropping on itself changes nothing");
        Assert.False(store.MoveBefore(set, [set.Items[0]], set.Items[1]), "already just before it");
        Assert.Equal("debca", Names(Store().Sets[0]));
    }

    [Fact]
    public void Alt_arrows_move_blocks_one_place_and_stop_at_the_edge()
    {
        var (store, set) = Five();
        var c = set.Items[2];
        var d = set.Items[3];
        Assert.True(store.MoveBy(set, [c, d], -1));
        Assert.Equal("acdbe", Names(set));
        Assert.True(store.MoveBy(set, [c, d], -1));
        Assert.Equal("cdabe", Names(set));
        Assert.False(store.MoveBy(set, [c, d], -1), "at the top already");
        Assert.True(store.MoveBy(set, [set.Items[4]], -1));
        Assert.Equal("cdaeb", Names(set));
        Assert.False(store.MoveBy(set, [set.Items[4]], 1));
        Assert.True(store.MoveBy(set, [set.Items[0]], 1));
        Assert.Equal("dcaeb", Names(set));
        Assert.Equal("dcaeb", Names(Store().Sets[0]));
    }

    // ---- note, colours, date ---------------------------------------------------------------------------

    [Fact]
    public void Note_colours_and_expiry_round_trip()
    {
        var (store, set) = Five();
        var a = set.Items[0];
        var b = set.Items[1];
        store.SetNote([a], "  boarding pass  ");
        store.ToggleTag([a, b], "blue");
        store.ToggleTag([a], "red");
        store.SetExpires([a], new DateOnly(2027, 3, 12));
        a.RemindedOn = new DateOnly(2027, 2, 1);
        store.Save();

        var again = Store().Sets[0].Items;
        Assert.Equal("boarding pass", again[0].Note);
        Assert.Equal(["red", "blue"], again[0].Tags);
        Assert.Equal(["blue"], again[1].Tags);
        Assert.Equal(new DateOnly(2027, 3, 12), again[0].Expires);
        Assert.Equal(new DateOnly(2027, 2, 1), again[0].RemindedOn);
        Assert.Null(again[1].Expires);

        store.SetNote([a], "  ");
        store.SetExpires([a], null);
        Assert.Null(Store().Sets[0].Items[0].Note);
        Assert.Null(Store().Sets[0].Items[0].Expires);
        Assert.Null(Store().Sets[0].Items[0].RemindedOn);
    }

    [Fact]
    public void A_colour_toggles_on_for_all_unless_all_have_it()
    {
        var (store, set) = Five();
        var two = new[] { set.Items[0], set.Items[1] };
        store.ToggleTag([set.Items[0]], "green");
        store.ToggleTag(two, "green");
        Assert.All(two, i => Assert.Contains("green", i.Tags));
        store.ToggleTag(two, "green");
        Assert.All(two, i => Assert.Empty(i.Tags));
        store.ToggleTag(two, "not-a-colour");
        Assert.All(two, i => Assert.Empty(i.Tags));
        Assert.Equal(6, HolderTagColours.Keys.Count);
        Assert.All(HolderTagColours.Keys, k => Assert.StartsWith("#", HolderTagColours.Hex(k)));
    }

    // ---- expiry chip and reminders ---------------------------------------------------------------------

    [Theory]
    [InlineData(-1, ExpiryState.Past)]
    [InlineData(0, ExpiryState.Soon)]
    [InlineData(12, ExpiryState.Soon)]
    [InlineData(30, ExpiryState.Soon)]
    [InlineData(31, ExpiryState.Later)]
    public void The_date_chip_is_red_when_past_amber_within_30_days_and_calm_after(int days, ExpiryState expected)
    {
        var today = new DateOnly(2027, 1, 10);
        var info = HolderExpiry.Of(today.AddDays(days), today);
        Assert.Equal(expected, info.State);
        Assert.Equal(days, info.Days);
        Assert.Equal(ExpiryState.None, HolderExpiry.Of(null, today).State);
    }

    [Fact]
    public void Reminders_pick_files_valid_for_30_more_days_once_per_day_soonest_first()
    {
        var (store, set) = Five();
        var today = new DateOnly(2027, 1, 10);
        store.SetExpires([set.Items[0]], today.AddDays(12));
        store.SetExpires([set.Items[1]], today);
        store.SetExpires([set.Items[2]], today.AddDays(31));
        store.SetExpires([set.Items[3]], today.AddDays(-3));
        var due = HolderExpiry.Due(store.Sets, today);
        Assert.Equal(["b", "a"], due.Select(r => Path.GetFileNameWithoutExtension(r.Item.Path)));
        Assert.Equal([0, 12], due.Select(r => r.Days));

        set.Items[1].RemindedOn = today;
        Assert.Equal(["a"], HolderExpiry.Due(store.Sets, today).Select(r => Path.GetFileNameWithoutExtension(r.Item.Path)));
        Assert.Equal(2, HolderExpiry.Due(store.Sets, today.AddDays(1)).Count);

        store.SetExpires([set.Items[1]], today.AddDays(2));
        Assert.Null(set.Items[1].RemindedOn);
    }

    // ---- copy to folder --------------------------------------------------------------------------------

    [Fact]
    public void Copying_into_a_folder_never_overwrites_and_numbers_clashes()
    {
        var a = Make("src/Visa approval.pdf", "one");
        var b = Make("src2/Visa approval.pdf", "two");
        var folder = Path.Combine(_dir, "out");
        var first = HolderCopy.CopyInto(folder, [a, b]);
        Assert.Equal(0, first.Failed);
        Assert.Equal(["Visa approval.pdf", "Visa approval (2).pdf"], first.Copied.Select(Path.GetFileName));
        var second = HolderCopy.CopyInto(folder, [a, Path.Combine(_dir, "gone.pdf")]);
        Assert.Equal(1, second.Failed);
        Assert.Equal(["Visa approval (3).pdf"], second.Copied.Select(Path.GetFileName));
        Assert.Equal("one", File.ReadAllText(Path.Combine(folder, "Visa approval.pdf")));
        Assert.Equal("two", File.ReadAllText(Path.Combine(folder, "Visa approval (2).pdf")));
    }

    [Fact]
    public void Folders_are_copied_with_their_contents_and_not_into_themselves()
    {
        Make("tree/one.txt");
        Make("tree/deep/two.txt");
        var tree = Path.Combine(_dir, "tree");
        var folder = Path.Combine(_dir, "out");
        var copied = HolderCopy.CopyInto(folder, [tree, tree]);
        Assert.Equal(["tree", "tree (2)"], copied.Copied.Select(Path.GetFileName));
        Assert.True(File.Exists(Path.Combine(folder, "tree (2)", "deep", "two.txt")));
        var into = HolderCopy.CopyInto(Path.Combine(tree, "deep"), [tree]);
        Assert.Equal(1, into.Failed);
        Assert.Empty(into.Copied);
    }
}
