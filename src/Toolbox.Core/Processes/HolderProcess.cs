namespace Toolbox.Core.Processes;

/// <summary>What kind of program holds a file, as Windows' Restart Manager reports it.</summary>
public enum HolderKind
{
    /// <summary>An ordinary program with a window (Word, Acrobat Reader).</summary>
    App,

    /// <summary>A program with no window of its own (a background helper, a sync client).</summary>
    Background,

    /// <summary>A Windows service. Stopping one needs administrator rights.</summary>
    Service,

    /// <summary>File Explorer, often through its preview pane.</summary>
    Explorer,

    /// <summary>A console program (a command prompt, a script).</summary>
    Console,

    /// <summary>Part of Windows itself: never closed or ended from here.</summary>
    Windows,

    /// <summary>Imp Lab itself.</summary>
    ImpLab,
}

/// <summary>What the "Who has it?" card can offer for one holder.</summary>
public enum HolderAction
{
    /// <summary>Bring the program's window to the front.</summary>
    Show,

    /// <summary>Ask it to close, as if its X was clicked, so it can offer to save.</summary>
    Close,

    /// <summary>Force it to quit (after asking the user).</summary>
    End,

    /// <summary>Restart File Explorer (its preview pane often holds a file).</summary>
    RestartExplorer,

    /// <summary>Open Windows' Services list.</summary>
    OpenServices,
}

/// <summary>
/// A program that has a file open. The PID and the moment it started name the process together,
/// so a PID that Windows has reused for another program is never acted on. No Windows types, so
/// the File Toolbox card and the PC panel can share it and it can be tested anywhere.
/// </summary>
public sealed record HolderProcess(
    int Pid,
    DateTime StartedUtc,
    string Name,
    string? ImagePath,
    HolderKind Kind,
    bool Elevated = false,
    string? ServiceName = null)
{
    /// <summary>Processes Windows can't run without. Never closed, paused or ended from Imp Lab.</summary>
    public static readonly IReadOnlySet<string> CriticalNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "System", "Registry", "smss", "csrss", "wininit", "winlogon", "services", "lsass", "MemCompression", "dwm",
    };

    /// <summary>The program file's name without ".exe" ("WINWORD"), or the display name when the path is unknown.</summary>
    public string ExeName => ImagePath is { Length: > 0 } path ? Path.GetFileNameWithoutExtension(path) : Name;

    /// <summary>Part of Windows itself: by Windows' own word, or by the fixed list.</summary>
    public bool IsCritical => Kind == HolderKind.Windows || CriticalNames.Contains(ExeName);

    /// <summary>
    /// Maps Restart Manager's <c>RM_APP_TYPE</c> to a kind: 1 main window and 2 other window are
    /// apps, 3 a service, 4 Explorer, 5 a console, 1000 critical; 0 (unknown) has no window.
    /// </summary>
    public static HolderKind KindFrom(int restartManagerType) => restartManagerType switch
    {
        1 or 2 => HolderKind.App,
        3 => HolderKind.Service,
        4 => HolderKind.Explorer,
        5 => HolderKind.Console,
        1000 => HolderKind.Windows,
        _ => HolderKind.Background,
    };
}

/// <summary>Which buttons a holder gets on the card. Plain rules, kept here so they are tested once.</summary>
public static class HolderChoices
{
    /// <summary>
    /// Windows itself and Imp Lab get none. A program running as administrator gets none (Imp Lab
    /// runs without admin rights, so the user closes it from its own window). A service gets Open
    /// Services. Explorer gets Show and Restart Explorer. Any other program with a window gets Show
    /// and Close, and End only once Close has been tried; one with no window gets End at once.
    /// </summary>
    public static IReadOnlyList<HolderAction> For(HolderProcess holder, bool hasWindow, bool closeTried)
    {
        if (holder.IsCritical || holder.Kind == HolderKind.ImpLab) return [];
        if (holder.Kind == HolderKind.Service) return [HolderAction.OpenServices];
        if (holder.Elevated) return [];
        if (holder.Kind == HolderKind.Explorer)
            return hasWindow ? [HolderAction.Show, HolderAction.RestartExplorer] : [HolderAction.RestartExplorer];
        if (!hasWindow) return [HolderAction.End];
        return closeTried ? [HolderAction.Show, HolderAction.Close, HolderAction.End] : [HolderAction.Show, HolderAction.Close];
    }
}
