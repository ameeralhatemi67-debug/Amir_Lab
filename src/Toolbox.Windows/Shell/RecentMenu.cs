using Toolbox.Core.History;
using Toolbox.Windows.Theme;

namespace Toolbox.Windows.Shell;

/// <summary>A finished file the tray's "Recent" menu can open.</summary>
internal sealed record RecentOutput(string Path, string Title, DateTimeOffset When);

/// <summary>The tray's "Recent" sub-menu: the last few results, each one click from opening.</summary>
internal static class RecentMenu
{
    public const int Max = 8;
    private const int NameWidth = 42;

    /// <summary>
    /// The newest files first, from the history's finished jobs and any extra files (Longshot
    /// captures are not jobs). Files that are gone are left out, and so is a file listed twice.
    /// </summary>
    public static List<RecentOutput> Gather(IEnumerable<HistoryEntry> history, IEnumerable<RecentOutput>? extra = null, Func<string, bool>? exists = null, int max = Max)
    {
        exists ??= File.Exists;
        var all = new List<RecentOutput>();
        foreach (var entry in history)
            foreach (var output in entry.Items.SelectMany(i => i.Outputs))
                all.Add(new RecentOutput(output.Path, entry.Title, entry.Finished ?? entry.Started));
        if (extra is not null) all.AddRange(extra);
        return all
            .OrderByDescending(o => o.When)
            .Where(o => o.Path.Length > 0 && exists(o.Path))
            .DistinctBy(o => o.Path, StringComparer.OrdinalIgnoreCase)
            .Take(max)
            .ToList();
    }

    /// <summary>
    /// The sub-menu. A click opens the file; Shift-click or right-click shows it in its folder.
    /// "Clear" is added only when the caller can clear (it empties the history, so <paramref name="confirm"/> is asked first).
    /// </summary>
    public static TrayItem Build(IReadOnlyList<RecentOutput> items, Action<string> open, Action<string> showInFolder, Action? clear, DateTimeOffset? now = null, Func<string, bool>? confirm = null)
    {
        var at = now ?? DateTimeOffset.Now;
        var children = new List<TrayItem>();
        foreach (var item in items.Take(Max))
        {
            string path = item.Path;
            children.Add(new TrayItem(Label(path), () => open(path), Shortcut: Lang.Ago(item.When, at))
            {
                AltAction = () => showInFolder(path),
                ToolTip = $"{path}\n{item.Title}\n" + Lang.T("Shift-click or right-click: show in folder", "Shift+نقر أو نقر يمين: إظهار في المجلد"),
            });
        }
        if (children.Count == 0) children.Add(new TrayItem(Lang.T("Nothing yet", "لا شيء بعد")));
        if (clear is not null && items.Count > 0)
        {
            children.Add(TrayItem.Separator);
            children.Add(new TrayItem(Lang.T("Clear recent results", "مسح النتائج الأخيرة"), () =>
            {
                if (confirm is null || confirm(ClearQuestion)) clear();
            }));
        }
        return new TrayItem(Lang.T("Recent", "الأحدث"), Children: children);
    }

    /// <summary>What the tray asks before clearing: the list is the History, so both go.</summary>
    internal static string ClearQuestion => Lang.T("This also clears History. Clear?", "هذا يمسح السجل أيضًا. مسح؟");

    /// <summary>The file name, shortened in the middle when long, with "&amp;" doubled so the menu shows it.</summary>
    internal static string Label(string path)
    {
        var name = System.IO.Path.GetFileName(path);
        if (name.Length > NameWidth)
        {
            var ext = System.IO.Path.GetExtension(name);
            var stem = name[..^ext.Length];
            int keep = Math.Max(8, NameWidth - ext.Length - 1);
            name = stem[..Math.Min(stem.Length, keep)] + "…" + ext;
        }
        return name.Replace("&", "&&");
    }
}
