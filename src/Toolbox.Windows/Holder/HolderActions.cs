using System.Diagnostics;
using Toolbox.Core.Actions;
using Toolbox.Core.Diagnostics;
using Toolbox.Core.Inputs;
using Toolbox.Windows.Shell;
using Toolbox.Windows.Theme;

namespace Toolbox.Windows.Holder;

/// <summary>
/// What the panel's footer hands the picked files to. Each one is a plain delegate so the real thing
/// (Windows' share sheet, File Toolbox, the print verb) can be swapped in a test.
/// </summary>
internal sealed class HolderActions
{
    /// <summary>Send or share: Quick Share when it is installed, otherwise Windows' share sheet.</summary>
    public Action<IReadOnlyList<string>> Share { get; set; } = paths =>
        ShareService.Share(paths, null, (title, message) => HolderService.Notify(title, message, 0));

    /// <summary>One PDF from the files, in the order given. Returns a line to show, or null.</summary>
    public Func<IReadOnlyList<string>, string?> OnePdf { get; set; } = OnePdfDefault;

    /// <summary>"Fit a size": File Toolbox's quick resize window for the files.</summary>
    public Action<IReadOnlyList<string>> FitSize { get; set; } = paths =>
        App.Actions?.Dispatch(CapabilityMap.Ids.ResizeFile, paths, null);

    /// <summary>Prints one file with its program's own "print" command.</summary>
    public Action<string> Print { get; set; } = PrintDefault;

    /// <summary>Asks for a folder; null when cancelled.</summary>
    public Func<string?> PickFolder { get; set; } = PickFolderDefault;

    private static string? OnePdfDefault(IReadOnlyList<string> paths)
    {
        var probed = FileProbe.ProbeAll(paths);
        var images = CapabilityMap.Get(CapabilityMap.Ids.ImagesToPdf);
        if (probed.All(p => p.IsUsable && images.Inputs.Contains(p.Kind)))
        {
            // Pictures: File Toolbox makes the PDF itself, in the list order.
            App.Actions?.Dispatch(CapabilityMap.Ids.ImagesToPdf, paths, null, new ActionOptions { ["order"] = "given" });
            return null;
        }
        // File Toolbox cannot join PDFs or mixed files yet: put them in its window to pick what to do.
        App.ShowPalette(paths, CapabilityMap.Ids.ImagesToPdf);
        return Lang.T("File Toolbox can only join pictures into one PDF for now. Its window has the files, in this order.",
                      "يستطيع File Toolbox ضمّ الصور فقط في ملف PDF واحد حاليًا. نافذته تحوي الملفات بهذا الترتيب.");
    }

    private static void PrintDefault(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo(path) { Verb = "print", UseShellExecute = true, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden })?.Dispose();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Log.Warn($"Holder: could not print {IOPath.GetFileName(path)}: {ex.Message}");
            HolderService.Notify(Lang.T("Could not print", "تعذّرت الطباعة"), IOPath.GetFileName(path), 0);
        }
    }

    private static string? PickFolderDefault()
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = Lang.T("Copy to which folder?", "النسخ إلى أي مجلد؟") };
        return dialog.ShowDialog() == true ? dialog.FolderName : null;
    }
}
