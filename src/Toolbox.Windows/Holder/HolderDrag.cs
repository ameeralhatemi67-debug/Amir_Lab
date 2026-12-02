using System.Windows;
using Toolbox.Core.Holder;
using Toolbox.Windows.Theme;

namespace Toolbox.Windows.Holder;

/// <summary>What leaves the Holder when picked items are dragged out or copied: the files themselves, only the ones that exist.</summary>
internal sealed record HolderPayload(IReadOnlyList<string> Paths, int Missing)
{
    /// <summary>A copy-only drag object (FileDrop), or null when nothing exists.</summary>
    public DataObject? Data => Paths.Count == 0 ? null : new DataObject(DataFormats.FileDrop, Paths.ToArray());

    /// <summary>Resolves each item first (a moved file is followed), then leaves the missing ones out.</summary>
    public static HolderPayload Of(IEnumerable<HolderItem> items, HolderStore store)
    {
        var paths = new List<string>();
        int missing = 0;
        bool edited = false;
        foreach (var item in items)
        {
            var state = store.Resolver.Resolve(item);
            edited |= state.PathChanged;
            if (state.Status == HolderStatus.Missing) missing++;
            else paths.Add(item.Path);
        }
        if (edited) store.Save();
        return new HolderPayload(paths, missing);
    }

    public string MissingNote() => Lang.T(
        Missing == 1 ? "1 missing file was left out." : $"{Missing} missing files were left out.",
        Missing == 1 ? "تُرك ملف مفقود واحد." : $"تُركت {Missing} ملفات مفقودة.");
}
