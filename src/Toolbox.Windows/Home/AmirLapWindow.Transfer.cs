using System.Windows;
using Toolbox.Core;
using Toolbox.Core.Settings;
using Toolbox.Windows.Theme;

namespace Toolbox.Windows.Home;

/// <summary>How an import ended (for the tests, and for the message the user sees).</summary>
internal enum ImportOutcome
{
    Applied,
    Cancelled,
    NothingToChange,
    Refused,
}

/// <summary>Export and import of settings from the General page.</summary>
internal sealed partial class AmirLapWindow
{
    private const string FileFilter = "Imp Lab settings (*.json)|*.json";

    private void ExportSettings()
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = Lang.T("Export settings", "تصدير الإعدادات"),
            FileName = $"imp-lab-settings-{DateTime.Now:yyyy-MM-dd}.json",
            Filter = FileFilter,
            DefaultExt = ".json",
            OverwritePrompt = true,
        };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            SettingsTransfer.ExportToFile(dialog.FileName, _host.Settings.Current, AppPaths.RecipesDir, AppPaths.PresetsDir);
            Inform(Lang.T("Your settings were exported.", "تم تصدير إعداداتك."), MessageBoxImage.Information);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Inform(Lang.T("The file could not be saved: ", "تعذّر حفظ الملف: ") + ex.Message, MessageBoxImage.Warning);
        }
    }

    private void ImportSettings()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = Lang.T("Import settings", "استيراد الإعدادات"), Filter = FileFilter, CheckFileExists = true };
        if (dialog.ShowDialog(this) != true) return;
        ImportFile(dialog.FileName, preview => MessageBox.Show(this, ConfirmText(preview), Lang.T("Import settings", "استيراد الإعدادات"),
            MessageBoxButton.OKCancel, MessageBoxImage.Question, MessageBoxResult.Cancel, Options()) == MessageBoxResult.OK);
    }

    /// <summary>
    /// Reads the file, shows what would change (<paramref name="confirm"/>), and only on a yes backs up
    /// the current settings and applies it. Anything wrong with the file is said plainly and nothing is touched.
    /// </summary>
    internal ImportOutcome ImportFile(string path, Func<TransferPreview, bool> confirm)
    {
        TransferPackage package;
        try
        {
            package = SettingsTransfer.Read(File.ReadAllText(path));
        }
        catch (SettingsTransferException ex)
        {
            Inform(ProblemText(ex), MessageBoxImage.Warning);
            return ImportOutcome.Refused;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Inform(Lang.T("The file could not be read: ", "تعذّرت قراءة الملف: ") + ex.Message, MessageBoxImage.Warning);
            return ImportOutcome.Refused;
        }

        var preview = SettingsTransfer.Preview(package, _host.Settings.Current, AppPaths.RecipesDir, AppPaths.PresetsDir);
        if (preview.IsEmpty)
        {
            Inform(Lang.T("Nothing in this file differs from your settings now.", "لا شيء في هذا الملف يختلف عن إعداداتك الحالية."), MessageBoxImage.Information);
            return ImportOutcome.NothingToChange;
        }
        if (!confirm(preview)) return ImportOutcome.Cancelled;

        string backup;
        try
        {
            backup = SettingsTransfer.Apply(package, _host.Settings, AppPaths.RecipesDir, AppPaths.PresetsDir);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Inform(Lang.T("Nothing was imported: ", "لم يتم استيراد شيء: ") + ex.Message, MessageBoxImage.Warning);
            return ImportOutcome.Refused;
        }
        Dispatcher.BeginInvoke(() => Rebuild(), System.Windows.Threading.DispatcherPriority.Background);
        Inform(Lang.T("Settings imported. Your old ones are kept in:\n", "تم استيراد الإعدادات. إعداداتك القديمة محفوظة في:\n") + backup, MessageBoxImage.Information);
        return ImportOutcome.Applied;
    }

    /// <summary>What the confirmation says: counts per area, and where the backup goes.</summary>
    internal static string ConfirmText(TransferPreview p)
    {
        var lines = new List<string> { Lang.T("Import these settings?", "استيراد هذه الإعدادات؟"), "" };
        if (p.SettingsChanged > 0)
            lines.Add(Lang.T($"•  {p.SettingsChanged} setting(s) will change", $"•  سيتغيّر {p.SettingsChanged} من الإعدادات"));
        if (p.Recipes > 0)
            lines.Add(Lang.T($"•  {p.Recipes} recipe file(s): {p.RecipesNew} new, {p.RecipesReplaced} replaced", $"•  {p.Recipes} من ملفات الوصفات: {p.RecipesNew} جديد، {p.RecipesReplaced} يُستبدل"));
        if (p.BrandStyles > 0)
            lines.Add(Lang.T($"•  {p.BrandStyles} brand style(s): {p.BrandStylesNew} new, {p.BrandStylesReplaced} replaced", $"•  {p.BrandStyles} من أنماط العلامة: {p.BrandStylesNew} جديد، {p.BrandStylesReplaced} يُستبدل"));
        lines.Add("");
        lines.Add(Lang.T("Your current settings are saved next to them first, so you can go back.", "تُحفظ إعداداتك الحالية بجانبها أولًا، فيمكنك الرجوع إليها."));
        return string.Join("\n", lines);
    }

    internal static string ProblemText(SettingsTransferException ex) => ex.Problem switch
    {
        TransferProblem.TooNew => Lang.T(ex.Message, "هذا الملف من إصدار أحدث من إمب لاب. حدّث إمب لاب لاستيراده."),
        TransferProblem.NotOurs => Lang.T(ex.Message, "هذا ليس ملفًا مُصدَّرًا من إمب لاب."),
        _ => Lang.T(ex.Message, "هذا الملف تالف أو ليس ملف إعدادات."),
    };

    /// <summary>Messages appear on the language's side of the screen (right-to-left in Arabic).</summary>
    private static MessageBoxOptions Options() => Lang.IsArabic ? MessageBoxOptions.RightAlign | MessageBoxOptions.RtlReading : MessageBoxOptions.None;

    /// <summary>Shown to the user; the tests replace it to read what was said.</summary>
    internal Action<string, MessageBoxImage>? Informer { get; set; }

    private void Inform(string text, MessageBoxImage image)
    {
        if (Informer is not null) Informer(text, image);
        else MessageBox.Show(this, text, Lang.T("Imp Lab", "إمب لاب"), MessageBoxButton.OK, image, MessageBoxResult.OK, Options());
    }
}
