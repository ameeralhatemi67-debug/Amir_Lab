using System.Windows;
using System.Windows.Media;
using Toolbox.Core.Output;
using Toolbox.Windows.Editors;

namespace Toolbox.Windows.Tests;

/// <summary>The Resize file window: builds off-screen with its quick sizes, and words each outcome honestly.</summary>
public partial class HomeWindowTests
{
    private static void RenderQuickResize(string? snapshots, string theme, string lang)
    {
        var folder = System.IO.Directory.CreateTempSubdirectory("amirlap-quick-resize-");
        try
        {
            var file = System.IO.Path.Combine(folder.FullName, "holiday photo.jpg");
            System.IO.File.WriteAllBytes(file, new byte[3_000_000]);
            var window = new QuickResizeWindow([file], new OutputPolicy(), null);
            Assert.Equal(QuickResizeWindow.PresetSizes.Length, window.PresetButtons.Count);
            Assert.Equal(6, window.PresetButtons.Count);
            Assert.False(window.IsWorking);

            // A quick size sets the amount and the unit.
            window.PresetButtons[1].RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Assert.Equal("1", window.AmountText);
            Assert.Equal("MB", window.UnitText);
            window.PresetButtons[0].RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Assert.Equal("500", window.AmountText);
            Assert.Equal("KB", window.UnitText);

            var content = (FrameworkElement)window.Content;
            window.Content = null;
            var frame = new System.Windows.Controls.Border { Child = content, Background = theme == "dark"
                ? new LinearGradientBrush(Color.FromRgb(0x10, 0x16, 0x2C), Color.FromRgb(0x24, 0x10, 0x22), 30)
                : new LinearGradientBrush(Color.FromRgb(0xD6, 0xE0, 0xF6), Color.FromRgb(0xF4, 0xE4, 0xEC), 30) };
            Layout(frame, 485, 420);
            Assert.True(content.ActualHeight > 200);
            Save(snapshots, frame, 485, 420, $"quick-resize-{theme}-{lang}");
            window.Close();

            var met = QuickResizeWindow.Outcome(new SizeCopyResult("a.jpg", 4_800_000, 1_900_000), 2_000_000);
            Assert.Contains("→", met);
            var over = QuickResizeWindow.Outcome(new SizeCopyResult("a.pdf", 9_000_000, 3_100_000, "Signed PDFs are kept unchanged"), 2_000_000);
            Assert.Contains("→", over);
            if (lang == "en")
            {
                Assert.StartsWith("Target met", met);
                Assert.StartsWith("Smaller, still over target", over);
                Assert.EndsWith("Signed PDFs are kept unchanged", over);
            }
            else
            {
                Assert.Contains("ملفات PDF الموقّعة", over);
            }
        }
        finally { folder.Delete(recursive: true); }
    }
}
