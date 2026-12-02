using Toolbox.Core.Holder;

namespace Toolbox.Core.Tests;

/// <summary>The Holder's saved sets and how a kept file is followed (path only here; real file IDs are tested in the Windows tests).</summary>
public sealed class HolderStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "holder-core-" + Guid.NewGuid().ToString("N"));

    public HolderStoreTests() => Directory.CreateDirectory(_dir);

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

    private HolderStore Store(IFileIdentity? identity = null) => HolderStore.Load(Path.Combine(_dir, "data", "holder.json"), identity ?? new NoFileIdentity());

    [Fact]
    public void Sets_and_items_survive_a_save_and_load()
    {
        var a = Make("a.txt");
        var folder = Path.Combine(_dir, "docs");
        Directory.CreateDirectory(folder);
        var store = Store();
        var set = store.CreateSet("Travel · London");
        store.Add(set, [a, folder]);
        set.Items[0].Note = "boarding pass";
        set.Items[0].Tags = ["trip", "pdf"];
        set.Items[0].Expires = new DateOnly(2027, 1, 31);
        store.Save();
        store.CreateSet("Research · Sleep");

        var again = Store();
        Assert.Equal(["Travel · London", "Research · Sleep"], again.Sets.Select(s => s.Name));
        Assert.Equal(again.Sets[1].Id, again.Data.Current);
        var items = again.Sets[0].Items;
        Assert.Equal(2, items.Count);
        Assert.Equal(a, items[0].Path);
        Assert.Equal(5, items[0].SizeAtAdd);
        Assert.Equal("boarding pass", items[0].Note);
        Assert.Equal(["trip", "pdf"], items[0].Tags);
        Assert.Equal(new DateOnly(2027, 1, 31), items[0].Expires);
        Assert.True(items[1].IsFolder);
        Assert.Equal(1, again.Data.V);
        Assert.False(File.Exists(Path.Combine(_dir, "data", "holder.json.tmp")), "the temp file is gone after a save");
    }

    [Fact]
    public void A_broken_file_is_kept_aside_and_the_holder_starts_empty()
    {
        var path = Path.Combine(_dir, "data", "holder.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "{ this is not json");
        var store = Store();
        Assert.True(store.RecoveredFromCorruption);
        Assert.Empty(store.Sets);
        Assert.Null(store.Current);
        Assert.Equal("{ this is not json", File.ReadAllText(path + ".bad"));

        // It still works afterwards, and the next load is clean.
        store.Add(store.EnsureCurrent(), [Make("a.txt")]);
        var next = Store();
        Assert.False(next.RecoveredFromCorruption);
        Assert.Equal("My files", next.Current!.Name);
        Assert.Single(next.Current.Items);
    }

    [Fact]
    public void Adding_the_same_file_twice_keeps_one_reference()
    {
        var a = Make("a.txt");
        var store = Store();
        var set = store.EnsureCurrent();
        Assert.Equal(1, store.Add(set, [a]));
        Assert.Equal(0, store.Add(set, [a, a.ToUpperInvariant()]));
        Assert.Single(set.Items);
        Assert.Equal(0, store.Add(set, [Path.Combine(_dir, "nope.txt")])); // not there: nothing kept
    }

    [Fact]
    public void Take_out_removes_the_reference_and_leaves_the_file()
    {
        var a = Make("a.txt");
        var b = Make("b.txt");
        var store = Store();
        var set = store.EnsureCurrent();
        store.Add(set, [a, b]);
        Assert.Equal(1, store.TakeOut(set, [set.Items[0]]));
        Assert.Equal([b], set.Items.Select(i => i.Path));
        Assert.True(File.Exists(a));
    }

    [Fact]
    public void Renaming_and_deleting_sets_moves_the_current_one()
    {
        var store = Store();
        var one = store.CreateSet("One");
        var two = store.CreateSet("Two");
        store.RenameSet(two, "  Second  ");
        Assert.Equal("Second", two.Name);
        store.DeleteSet(two);
        Assert.Equal(one.Id, store.Data.Current);
        store.DeleteSet(one);
        Assert.Null(store.Current);
        Assert.Equal("New set", store.CreateSet("   ").Name);
    }

    [Fact]
    public void A_file_saved_through_a_temp_file_is_still_found_by_its_path()
    {
        var a = Make("report.docx", "first");
        var store = Store();
        var set = store.EnsureCurrent();
        store.Add(set, [a]);

        // What Word and many editors do: write a new file, delete the old, rename into place.
        var temp = Make("~report.tmp", "second, longer version");
        File.Delete(a);
        File.Move(temp, a);

        var state = store.ResolveAll(set).Single().Value;
        Assert.Equal(HolderStatus.Changed, state.Status);
        Assert.Equal(a, set.Items[0].Path);
    }

    [Fact]
    public void A_deleted_file_is_missing_and_a_rewritten_one_is_changed()
    {
        var a = Make("a.txt");
        var b = Make("b.txt");
        var c = Make("c.txt");
        var store = Store();
        var set = store.EnsureCurrent();
        store.Add(set, [a, b, c]);
        File.Delete(a);
        File.WriteAllText(b, "a different size");
        File.SetLastWriteTimeUtc(b, DateTime.UtcNow.AddHours(1));

        var states = store.ResolveAll(set);
        Assert.Equal(HolderStatus.Missing, states[set.Items[0]].Status);
        Assert.Equal(HolderStatus.Changed, states[set.Items[1]].Status);
        Assert.Equal(HolderStatus.Ok, states[set.Items[2]].Status);
    }

    [Fact]
    public void A_file_is_followed_by_its_identity_when_the_path_is_gone()
    {
        var a = Make("a.txt");
        var ids = new FakeIdentity();
        var store = Store(ids);
        var set = store.EnsureCurrent();
        ids.Assign(a, "1");
        store.Add(set, [a]);
        Assert.Equal("1", set.Items[0].FileId);

        var moved = Path.Combine(_dir, "elsewhere", "renamed.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(moved)!);
        File.Move(a, moved);
        ids.Assign(moved, "1");
        ids.Forget(a);

        var state = store.ResolveAll(set).Single().Value;
        Assert.Equal(HolderStatus.Ok, state.Status);
        Assert.Equal(moved, set.Items[0].Path);
        Assert.Equal(moved, Store(ids).Sets[0].Items[0].Path); // and it was saved
    }

    [Fact]
    public void Find_it_matches_name_and_size_in_the_old_folder_tree()
    {
        var a = Make(Path.Combine("trip", "ticket.pdf"), "12345");
        var store = Store();
        var set = store.EnsureCurrent();
        store.Add(set, [a]);
        var item = set.Items[0];
        File.Delete(a);
        Make(Path.Combine("trip", "old", "ticket.pdf"), "123"); // same name, wrong size
        Assert.Null(HolderFinder.Find(item, HolderFinder.DefaultRoots(item)));
        var right = Make(Path.Combine("trip", "old", "deeper", "ticket.pdf"), "12345");
        Assert.Equal(right, HolderFinder.Find(item, HolderFinder.DefaultRoots(item)));
        Assert.Null(HolderFinder.Find(item, [Path.Combine(_dir, "trip")], new CancellationToken(true)));
        Assert.Equal(Path.Combine(_dir, "trip"), HolderFinder.DefaultRoots(item)[0]);

        store.Resolver.Relink(item, right);
        Assert.Equal(right, item.Path);
        Assert.NotEqual(HolderStatus.Missing, store.Resolver.Resolve(item).Status);
    }

    /// <summary>A made-up file system: ids by path, and a lookup from id to path.</summary>
    private sealed class FakeIdentity : IFileIdentity
    {
        private readonly Dictionary<string, string> _byPath = new(StringComparer.OrdinalIgnoreCase);

        public void Assign(string path, string id) => _byPath[path] = id;

        public void Forget(string path) => _byPath.Remove(path);

        public FileIdentity? Read(string path) => _byPath.TryGetValue(path, out var id) ? new FileIdentity("V", id) : null;

        public string? PathFor(FileIdentity id, string hintPath) => _byPath.FirstOrDefault(p => p.Value == id.FileId && File.Exists(p.Key)).Key;
    }
}
