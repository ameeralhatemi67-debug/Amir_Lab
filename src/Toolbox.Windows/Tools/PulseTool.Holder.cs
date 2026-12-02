using System.Windows;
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
    private HolderStore? _holderStore;
    private HolderPanel? _holderPanel;

    /// <summary>Files dropped on a dock tile: the Toolbox tile opens the palette, the Holder tile keeps them.</summary>
    private void OnFilesDropped(string id, string[] files)
    {
        if (id == PulseTiles.Holder) HolderDropped(files);
        else App.ShowPalette(files);
    }

    private HolderStore Holder() => _holderStore ??= HolderStore.Load(HolderStore.DefaultPath, new WindowsFileIdentity());

    private void HolderDropped(string[] files)
    {
        if (_holderPanel is { IsLoaded: true } panel)
        {
            panel.AddFiles(files);
        }
        else
        {
            var store = Holder();
            store.Add(store.EnsureCurrent(Lang.T("My files", "ملفاتي")), files);
        }
        _dock?.RefreshCard();
    }

    private void HolderClicked()
    {
        if (_holderPanel is not null)
        {
            _holderPanel.Close();
            return;
        }
        var panel = new HolderPanel(Holder());
        _holderPanel = panel;
        panel.Closed += (_, _) => { if (ReferenceEquals(_holderPanel, panel)) _holderPanel = null; };
        if (_dock is { } dock && dock.Tile(PulseTiles.Holder) is { IsLoaded: true } tile && PresentationSource.FromVisual(tile) is { CompositionTarget: { } target })
        {
            var at = tile.PointToScreen(new Point(0, 0));
            var m = target.TransformToDevice;
            panel.PlaceBeside(new PixelRect((int)at.X, (int)at.Y, (int)(tile.ActualWidth * m.M11), (int)(tile.ActualHeight * m.M22)), dock.Edge);
        }
        panel.Show();
        panel.Bring();
    }

    private void CloseHolder()
    {
        _holderPanel?.Close();
        _holderPanel = null;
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
