using System.Windows;
using Toolbox.Core.Holder;
using Toolbox.Windows.Holder;

namespace Toolbox.Windows.Tests;

/// <summary>The Holder following real files on this PC by their file ID (real temp files, no network).</summary>
[Collection(AppLanguageCollection.Name)]
public sealed class HolderIdentityTests : IDisposable
{
    private readonly string _dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "holder-win-" + Guid.NewGuid().ToString("N"));
    private readonly WindowsFileIdentity _identity = new();

    public HolderIdentityTests() => System.IO.Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { System.IO.Directory.Delete(_dir, recursive: true); } catch (System.IO.IOException) { }
    }

    private string Make(string relative, string text = "hello")
    {
        var path = System.IO.Path.Combine(_dir, relative);
        System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        System.IO.File.WriteAllText(path, text);
        return path;
    }

    private HolderStore Store() => HolderStore.Load(System.IO.Path.Combine(_dir, "data", "holder.json"), _identity);

    [Fact]
    public void A_real_file_has_an_identity_that_leads_back_to_it()
    {
        var a = Make("a.txt");
        var id = _identity.Read(a);
        if (id is null) return; // this temp folder's file system has no file IDs; nothing to check
        Assert.Equal(32, id.Value.FileId.Length);
        Assert.Equal(id, _identity.Read(a));
        Assert.Equal(a, _identity.PathFor(id.Value, a), ignoreCase: true);
        Assert.NotEqual(id, _identity.Read(Make("b.txt")));
        Assert.Null(_identity.Read(System.IO.Path.Combine(_dir, "nope.txt")));
    }

    [Fact]
    public void A_renamed_and_moved_file_is_followed_to_its_new_place()
    {
        var a = Make("a.txt", "content that stays");
        var store = Store();
        var set = store.EnsureCurrent();
        store.Add(set, [a]);
        if (!set.Items[0].HasIdentity) return;

        var renamed = System.IO.Path.Combine(_dir, "b.txt");
        System.IO.File.Move(a, renamed);
        var state = store.ResolveAll(set).Single().Value;
        Assert.Equal(HolderStatus.Ok, state.Status);
        Assert.Equal(renamed, set.Items[0].Path, ignoreCase: true);

        var moved = System.IO.Path.Combine(_dir, "deep", "er", "c.txt");
        System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(moved)!);
        System.IO.File.Move(renamed, moved);
        Assert.Equal(HolderStatus.Ok, store.ResolveAll(set).Single().Value.Status);
        Assert.Equal(moved, set.Items[0].Path, ignoreCase: true);
        Assert.Equal(moved, Store().Sets[0].Items[0].Path, ignoreCase: true); // saved
    }

    [Fact]
    public void A_moved_folder_is_followed_too()
    {
        var folder = System.IO.Path.Combine(_dir, "photos");
        System.IO.Directory.CreateDirectory(folder);
        var store = Store();
        var set = store.EnsureCurrent();
        store.Add(set, [folder]);
        if (!set.Items[0].HasIdentity) return;
        var moved = System.IO.Path.Combine(_dir, "pictures");
        System.IO.Directory.Move(folder, moved);
        Assert.Equal(HolderStatus.Ok, store.ResolveAll(set).Single().Value.Status);
        Assert.Equal(moved, set.Items[0].Path, ignoreCase: true);
    }

    [Fact]
    public void Saving_through_a_temp_file_keeps_the_reference_and_takes_the_new_identity()
    {
        var a = Make("doc.txt", "one");
        var store = Store();
        var set = store.EnsureCurrent();
        store.Add(set, [a]);
        var before = set.Items[0].FileId;

        var temp = Make("doc.tmp", "two, and a bit longer");
        System.IO.File.Delete(a);
        System.IO.File.Move(temp, a);

        var state = store.ResolveAll(set).Single().Value;
        Assert.Equal(HolderStatus.Changed, state.Status);
        Assert.Equal(a, set.Items[0].Path);
        if (before.Length > 0) Assert.NotEqual(before, set.Items[0].FileId); // follows the new file from now on
    }

    [Fact]
    public void A_deleted_file_is_missing_and_stays_missing()
    {
        var a = Make("gone.txt");
        var store = Store();
        var set = store.EnsureCurrent();
        store.Add(set, [a]);
        System.IO.File.Delete(a);
        Assert.Equal(HolderStatus.Missing, store.ResolveAll(set).Single().Value.Status);
        Assert.Equal(a, set.Items[0].Path);
    }

    [Fact]
    public void A_changed_file_says_so()
    {
        var a = Make("edit.txt");
        var store = Store();
        var set = store.EnsureCurrent();
        store.Add(set, [a]);
        Assert.Equal(HolderStatus.Ok, store.ResolveAll(set).Single().Value.Status);
        System.IO.File.AppendAllText(a, " and more");
        var state = store.ResolveAll(set).Single().Value;
        Assert.Equal(HolderStatus.Changed, state.Status);
        Assert.Equal(new System.IO.FileInfo(a).Length, state.Size);
    }

    [Fact]
    public void A_drag_carries_only_the_files_that_exist()
    {
        var a = Make("a.txt");
        var b = Make("b.txt");
        var folder = System.IO.Path.Combine(_dir, "docs");
        System.IO.Directory.CreateDirectory(folder);
        var store = Store();
        var set = store.EnsureCurrent();
        store.Add(set, [a, b, folder]);
        System.IO.File.Delete(b);

        var payload = HolderPayload.Of(set.Items, store);
        Assert.Equal(1, payload.Missing);
        Assert.Equal([a, folder], payload.Paths);
        var data = payload.Data!;
        Assert.True(data.GetDataPresent(DataFormats.FileDrop));
        Assert.Equal([a, folder], (string[])data.GetData(DataFormats.FileDrop)!);
        Assert.Contains("missing", payload.MissingNote());

        System.IO.File.Delete(a);
        System.IO.Directory.Delete(folder);
        Assert.Null(HolderPayload.Of(set.Items, store).Data);
    }
}
