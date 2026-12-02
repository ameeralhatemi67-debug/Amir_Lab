using System.Windows;
using Toolbox.Core.Pulse;

namespace Toolbox.Windows.Tools;

/// <summary>The Holder tile: files kept at hand. Seams only for now; the feature fills these in.</summary>
internal sealed partial class PulseTool
{
    /// <summary>Files dropped on a dock tile: the Toolbox tile opens the palette, the Holder tile keeps them.</summary>
    private void OnFilesDropped(string id, string[] files)
    {
        if (id == PulseTiles.Holder) HolderDropped(files);
        else App.ShowPalette(files);
    }

    private void HolderDropped(string[] files) { }

    private void HolderClicked() { }

    private FrameworkElement? HolderCard() => null;
}
