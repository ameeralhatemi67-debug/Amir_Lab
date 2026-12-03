using System.Diagnostics;
using Toolbox.Core.Actions;
using Toolbox.Core.Diagnostics;
using Toolbox.Core;
using Toolbox.Core.Inputs;
using Toolbox.Core.Output;
using Toolbox.Processing.Pdf;
using Toolbox.Windows.Shell;
using Toolbox.Windows.Theme;

namespace Toolbox.Windows.Holder;

/// <summary>What "One PDF" made: a line to show, and the file when one was made.</summary>
internal sealed record OnePdfOutcome(string Line, string? Path = null);

/// <summary>
/// What the panel's footer hands the picked files to. Each one is a plain delegate so the real thing
/// (Windows' share sheet, File Toolbox, the print verb) can be swapped in a test.
/// </summary>
internal sealed class HolderActions
{
    /// <summary>Send or share: Quick Share when it is installed, otherwise Windows' share sheet.</summary>
    public Action<IReadOnlyList<string>> Share { get; set; } = paths =>
        ShareService.Share(paths, null, (title, message) => HolderService.Notify(title, message, 0));

    /// <summary>One PDF from the files (PDFs and pictures), in the order given. Returns what to say, and the new file when there is one.</summary>
    public Func<IReadOnlyList<string>, OnePdfOutcome> OnePdf { get; set; } = OnePdfDefault;

    /// <summary>Opens a PDF at a page (1-based): the viewer, scrolled there.</summary>
    public Action<string, int> OpenAtPage { get; set; } = (path, page) =>
        Viewer.ViewerWindow.Open([path], Viewer.ViewerStart.Preview, App.Actions, null, page);

    /// <summary>"Fit a size": File Toolbox's quick resize window for the files.</summary>
    public Action<IReadOnlyList<string>> FitSize { get; set; } = paths =>
        App.Actions?.Dispatch(CapabilityMap.Ids.ResizeFile, paths, null);

    /// <summary>Prints one file with its program's own "print" command.</summary>
    public Action<string> Print { get; set; } = PrintDefault;

    /// <summary>Asks for a folder; null when cancelled.</summary>
    public Func<string?> PickFolder { get; set; } = PickFolderDefault;

    /// <summary>
    /// Joins PDFs and pictures into one verified PDF beside the first file (the fallback folder when that one can't be written to),
    /// named "&lt;first name&gt; Joined.pdf" and never over another file.
    /// </summary>
    internal static OnePdfOutcome OnePdfDefault(IReadOnlyList<string> paths)
    {
        string name = OutputNamer.Compose("{name}{suffix}", new NameParts(IOPath.GetFileNameWithoutExtension(paths[0]), " Joined", ".pdf"));
        string folder = IOPath.GetDirectoryName(paths[0]) ?? "";
        try
        {
            return Done(JoinInto(paths, folder, name));
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            try { return Done(JoinInto(paths, new OutputPolicy().FallbackFolder, name)); }
            catch (Exception inner) when (inner is UnauthorizedAccessException or IOException)
            {
                return new OnePdfOutcome(Lang.T($"Could not save the PDF: {inner.Message}", $"تعذّر حفظ ملف PDF: {inner.Message}"));
            }
            catch (ProcessingException inner) { return new OnePdfOutcome(inner.Message); }
        }
        catch (ProcessingException ex)
        {
            return new OnePdfOutcome(ex.Message);
        }

        static OnePdfOutcome Done(PdfJoinResult result)
        {
            var line = Lang.T(result.Pages == 1 ? $"Made {IOPath.GetFileName(result.Path)} (1 page)." : $"Made {IOPath.GetFileName(result.Path)} ({result.Pages} pages).",
                result.Pages == 1 ? $"أُنشئ {IOPath.GetFileName(result.Path)} (صفحة واحدة)." : $"أُنشئ {IOPath.GetFileName(result.Path)} ({result.Pages} صفحات).");
            if (result.Skipped.Count > 0)
                line += " " + Lang.T($"Left out: {string.Join("; ", result.Skipped)}.", $"تُركت: {string.Join("؛ ", result.Skipped)}.");
            return new OnePdfOutcome(line, result.Path);
        }
    }

    /// <summary>Joins into <paramref name="folder"/> under <paramref name="name"/>, or "name (2)", "name (3)"... when taken.</summary>
    private static PdfJoinResult JoinInto(IReadOnlyList<string> paths, string folder, string name)
    {
        Directory.CreateDirectory(folder);
        for (int i = 1; ; i++)
        {
            string output = IOPath.Combine(folder, OutputNamer.WithCollisionIndex(name, i));
            if (File.Exists(output)) continue;
            try { return PdfJoin.Join(paths, output); }
            catch (IOException) when (File.Exists(output)) { } // taken a moment ago: the next name
        }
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
