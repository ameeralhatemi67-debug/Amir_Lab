using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Toolbox.Core.Settings;
using Toolbox.Windows.Longshot;
using Toolbox.Windows.Theme;

namespace Toolbox.Windows.Tests;

/// <summary>The resolution flyout opened from Longshot's Quality button, for pictures and for videos.</summary>
public partial class HomeWindowTests
{
    // Called from BuildAndRender (the one place that owns the app's styles: a process can only have one Application).
    internal static void RenderLongshotResolution(string? snapshots, string theme, string lang)
    {
        Brush Desktop() => theme == "dark"
            ? new LinearGradientBrush(Color.FromRgb(0x10, 0x16, 0x2C), Color.FromRgb(0x24, 0x10, 0x22), 30)
            : new LinearGradientBrush(Color.FromRgb(0xD6, 0xE0, 0xF6), Color.FromRgb(0xF4, 0xE4, 0xEC), 30);
        try
        {
            // A long picture: 1,440 wide, 18,200 tall.
            var settings = new LongshotSettings { ImageWidthPercent = 100, ImageHeightPercent = 0, Format = "png" };
            var picture = new ResolutionPanel(settings, edit => edit(settings), video: false, new ResolutionSource(1440, 18200));
            Assert.StartsWith("1 440 × 18 200 px · ", picture.ReadoutText);
            Assert.Contains(lang == "ar" ? "≈" : "about", picture.ReadoutText);
            Assert.Contains("MB", picture.ReadoutText);
            Assert.NotEqual("", picture.WarningText); // 18,200 is over the 16,384 limit

            picture.Choose(50);
            Assert.Equal(50, settings.ImageWidthPercent);
            Assert.StartsWith("720 × 9 100 px", picture.ReadoutText);
            Assert.Equal("", picture.WarningText);

            picture.ChooseShape(CaptureQuality.ShrinkHeightMore);
            Assert.Equal(CaptureQuality.ShrinkHeightMore, settings.ImageHeightPercent);
            Assert.StartsWith("1 018 × 9 100 px", picture.ReadoutText); // 71% wide, 50% tall
            Assert.Equal(Lang.T("Text gets flatter in this mode", "يصبح النص أكثر تسطحًا في هذا الوضع"), picture.NoteText);

            picture.Choose(150);
            Assert.Equal(Lang.T("Bigger, no extra detail", "أكبر دون تفاصيل إضافية"), picture.NoteText);
            Assert.False(picture.ShapeEnabled);
            Assert.StartsWith("2 160 × 27 300 px", picture.ReadoutText); // proportions kept above 100%
            picture.Choose(75);
            picture.ChooseShape(0);
            Assert.True(picture.ShapeEnabled);

            var content = (FrameworkElement)picture;
            var stage = new Border { Child = content, Background = Desktop() };
            Layout(stage, 480, 560);
            Assert.True(content.ActualHeight > 250, "the flyout lays out its rows");
            Assert.True(content.ActualWidth <= 460, "and fits");
            Save(snapshots, stage, 480, 560, $"longshot-resolution-image-{theme}-{lang}");
            stage.Child = null;

            // A recording of a 2,560 x 1,440 screen, 12 seconds long.
            var video = new LongshotSettings { VideoWidthPercent = 75, VideoHeightPercent = 0 };
            var recording = new ResolutionPanel(video, edit => edit(video), video: true, new ResolutionSource(2560, 1440, null, TimeSpan.FromSeconds(12), 30));
            Assert.StartsWith("1 920 × 1 080 px", recording.ReadoutText);
            recording.Choose(50);
            Assert.StartsWith("1 280 × 720 px", recording.ReadoutText);
            Assert.Equal(50, video.VideoWidthPercent);
            var recordingStage = new Border { Child = (FrameworkElement)recording, Background = Desktop() };
            Layout(recordingStage, 480, 520);
            Save(snapshots, recordingStage, 480, 520, $"longshot-resolution-video-{theme}-{lang}");
            recordingStage.Child = null;

            // Before anything is captured the size isn't known: it says so in percent.
            var early = new ResolutionPanel(new LongshotSettings(), _ => { }, video: false, null);
            Assert.Contains("100%", early.ReadoutText);
            early.Choose(125);
            Assert.Contains("125%", early.ReadoutText);

            // An old two-scale choice is folded into the new shapes.
            var old = new LongshotSettings { ImageWidthPercent = 125, ImageHeightPercent = 50 };
            _ = new ResolutionPanel(old, edit => edit(old), video: false, new ResolutionSource(1000, 1000));
            Assert.Equal(0, old.ImageHeightPercent);

            // The width limit lives in the settings (so it is kept between runs) and the panel writes it back.
            var limited = new LongshotSettings { ImageLimitWidth = 720 };
            var limitPanel = new ResolutionPanel(limited, edit => edit(limited), video: false, new ResolutionSource(1440, 1000));
            Assert.StartsWith("720 × 500", limitPanel.ReadoutText);
        }
        finally { }
    }
}
