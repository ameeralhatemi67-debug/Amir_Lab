using System.Windows;
using System.Windows.Threading;
using Toolbox.Core.Diagnostics;
using Toolbox.Core.Holder;
using Toolbox.Core.Pulse;
using Toolbox.Windows.Holder;
using Toolbox.Windows.Longshot;
using Toolbox.Windows.Pulse;
using Toolbox.Windows.Theme;

namespace Toolbox.Windows.Tools;

/// <summary>
/// The Holder tile: sets of references to files that stay in their own folders. Drop files on the tile
/// to keep them in the current set; click it to open the panel (its own window, beside the dock).
/// </summary>
internal sealed partial class PulseTool
{
    private DispatcherTimer? _holderReminder;

    /// <summary>Files dropped on a dock tile: the Toolbox tile opens the palette, the Holder tile keeps them.</summary>
    private void OnFilesDropped(string id, string[] files)
    {
        if (id == PulseTiles.Holder) HolderDropped(files);
        else App.ShowPalette(files);
    }

    private static HolderStore Holder() => HolderService.Store;

    private void HolderDropped(string[] files)
    {
        HolderService.Keep(files, null, notify: false);
        _dock?.RefreshCard();
    }

    private void StartHolder()
    {
        HolderService.Placement = TilePlacement;
        HolderService.Kept += OnHolderKept;
        // A few seconds after Pulse starts: say which kept files stop being valid soon (once a day each).
        _holderReminder = new DispatcherTimer(TimeSpan.FromSeconds(6), DispatcherPriority.Background, (_, _) =>
        {
            _holderReminder?.Stop();
            try { HolderService.RemindExpiring(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Warn($"Holder: expiry reminders failed: {ex.Message}"); }
        }, Dispatcher.CurrentDispatcher);
        _holderReminder.Start();
    }

    private void StopHolder()
    {
        _holderReminder?.Stop();
        _holderReminder = null;
        HolderService.Kept -= OnHolderKept;
        HolderService.Placement = null;
        HolderService.ClosePanel();
    }

    private void OnHolderKept() => _dock?.RefreshCard();

    /// <summary>Where the Holder tile is on screen (physical pixels) and which edge the dock is on; null when there is no dock.</summary>
    private (PixelRect Tile, string Edge)? TilePlacement() => TilePlacement(PulseTiles.Holder);

    /// <summary>Where a dock tile is on screen (physical pixels) and which edge the dock is on, to place a panel beside it.</summary>
    private (PixelRect Tile, string Edge)? TilePlacement(string id)
    {
        if (_dock is { } dock && dock.Tile(id) is { IsLoaded: true } tile && PresentationSource.FromVisual(tile) is { CompositionTarget: { } target })
        {
            var at = tile.PointToScreen(new Point(0, 0));
            var m = target.TransformToDevice;
            return (new PixelRect((int)at.X, (int)at.Y, (int)(tile.ActualWidth * m.M11), (int)(tile.ActualHeight * m.M22)), dock.Edge);
        }
        return null;
    }

    private void HolderClicked()
    {
        var placed = TilePlacement();
        HolderService.TogglePanel(placed?.Tile, placed?.Edge ?? "right");
    }

    /// <summary>Hover card: the current set, how many files it keeps, how many are missing.</summary>
    private FrameworkElement? HolderCard()
    {
        var store = Holder();
        if (store.Current is not { } set) return null;
        var states = store.ResolveAll(set);
        int missing = states.Values.Count(s => s.Status == HolderStatus.Missing);
        int n = set.Items.Count;
        var count = Lang.T(n == 1 ? "1 file" : $"{n} files", n == 1 ? "ملف واحد" : $"{n} ملفًا");
        var parts = new List<UIElement>
        {
            PulseCards.Head("lap-holder", TileName(PulseTiles.Holder), chip: store.Sets.Count > 1 ? Lang.T($"{store.Sets.Count} sets", $"{store.Sets.Count} مجموعات") : null),
            PulseCards.Body(set.Name + " · " + count),
        };
        if (missing > 0) parts.Add(PulseCards.Note(Lang.T(missing == 1 ? "1 is missing. Open the Holder to find it." : $"{missing} are missing. Open the Holder to find them.", missing == 1 ? "واحد مفقود. افتح الحافظة للبحث عنه." : $"{missing} مفقودة. افتح الحافظة للبحث عنها.")));
        parts.Add(PulseCards.DropBox(Lang.T("Drop files here to keep them", "أسقِط ملفات هنا لحفظها")));
        return PulseCards.Card([.. parts]);
    }
}
