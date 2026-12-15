using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Toolbox.Core.Processes;
using Toolbox.Windows.Wheel;

namespace Toolbox.Windows.Tests;

/// <summary>
/// "Who has it?": the card with every kind of holder, in the four looks, clicked through with
/// stand-in actions (no real program is touched), and the In use bubble on the wheel.
/// </summary>
public partial class HomeWindowTests
{
    private static readonly DateTime InUseStart = new(2026, 12, 15, 9, 0, 0, DateTimeKind.Utc);

    private static IReadOnlyList<HolderProcess> InUseHolders() =>
    [
        new(101, InUseStart, "Microsoft Word", @"C:\Program Files\Microsoft Office\WINWORD.EXE", HolderKind.App),
        new(102, InUseStart, "Windows Explorer", @"C:\Windows\explorer.exe", HolderKind.Explorer),
        new(103, InUseStart, "Windows Search", @"C:\Windows\System32\SearchIndexer.exe", HolderKind.Service, ServiceName: "WSearch"),
        new(104, InUseStart, "Backup utility", @"C:\Tools\backup.exe", HolderKind.Background),
        new(105, InUseStart, "Admin tool", @"C:\Tools\admin.exe", HolderKind.App, Elevated: true),
        new(106, InUseStart, "Client Server Runtime Process", @"C:\Windows\System32\csrss.exe", HolderKind.Windows),
    ];

    private static void RenderInUseCard(string? snapshots, string theme, string lang)
    {
        var closed = new List<int>();
        var ended = new List<int>();
        var ops = new HolderOps(
            Find: _ => [],
            HasWindow: h => h.Kind is HolderKind.App or HolderKind.Explorer,
            Show: _ => true,
            Close: h => { closed.Add(h.Pid); return true; },
            End: h => { ended.Add(h.Pid); return true; },
            RestartExplorer: _ => Task.FromResult(true),
            OpenServices: () => { },
            Icon: _ => null);
        var card = new InUseCard([@"C:\Users\You\Documents\Report.docx"], InUseHolders(), null, ops);

        string Names(int pid) => string.Join(",", card.ButtonsFor(pid).Select(b => (string)b.Tag));
        void Click(int pid, string name) => card.ButtonsFor(pid).Single(b => (string)b.Tag == name).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

        // Each kind gets its own buttons; Windows itself and administrator programs get none.
        Assert.Equal("Show it,Close it", Names(101));
        Assert.Equal("Show it,Restart Explorer", Names(102));
        Assert.Equal("Open Services", Names(103));
        Assert.Equal("End it", Names(104));
        Assert.Equal("", Names(105));
        Assert.Equal("", Names(106));
        if (lang == "en") Assert.Equal("Report.docx is open in 6 programs", card.Headline);

        var content = (FrameworkElement)card.Content;
        card.Content = null;
        var frame = new Border
        {
            Child = content,
            Background = theme == "dark"
                ? new LinearGradientBrush(Color.FromRgb(0x10, 0x16, 0x2C), Color.FromRgb(0x24, 0x10, 0x22), 30)
                : new LinearGradientBrush(Color.FromRgb(0xD6, 0xE0, 0xF6), Color.FromRgb(0xF4, 0xE4, 0xEC), 30),
        };
        Layout(frame, 430, 900);
        Save(snapshots, frame, 430, 900, $"in-use-{theme}-{lang}");

        // End asks first, and Keep it goes back without ending anything.
        Click(104, "End it");
        Assert.Equal("End now,Keep it", Names(104));
        Click(104, "Keep it");
        Assert.Equal("End it", Names(104));
        Assert.Empty(ended);
        Click(104, "End it");
        Layout(frame, 430, 900);
        Save(snapshots, frame, 430, 900, $"in-use-confirm-{theme}-{lang}");
        Click(104, "End now");
        Assert.Equal([104], ended);

        // Close asks the program; its own row says so while the card waits to look again.
        Click(101, "Close it");
        Assert.Equal([101], closed);
        if (lang == "en") Assert.StartsWith("Asked Microsoft Word to close", card.StatusText);

        // Once nothing holds the file: free now, with Show in folder.
        card.Reload([]);
        Assert.Contains(lang == "en" ? "free now" : "متاح الآن", card.Headline);
        Layout(frame, 430, 900);
        Save(snapshots, frame, 430, 900, $"in-use-free-{theme}-{lang}");

        // After Close was tried, End is offered too.
        card.Reload([InUseHolders()[0]]);
        Assert.Equal("Show it,Close it,End it", Names(101));
        card.Close();

        Assert.Equal(lang == "en" ? "Runs as administrator: close it from its own window." : "يعمل كمسؤول: أغلقه من نافذته.", InUseCard.Note(InUseHolders()[4], hasWindow: true));
    }

    /// <summary>The In use bubble: hidden until a holder is found, then in the top-right corner on every ring.</summary>
    private static void CheckInUseBubble(Wheel.RadialMenu menu, Grid stage, IReadOnlyList<Wheel.WheelRingModel> rings, string? snapshots, string theme)
    {
        menu.SetRing(rings[0], 0, rings.Count, animate: false);
        menu.SetInUse(null);
        Assert.NotEqual(Wheel.RadialMenu.InUseHit, menu.HitTest(menu.InUseCenter));
        Assert.Null(menu.SegmentAt(Wheel.RadialMenu.InUseHit));

        var model = WheelModels.InUse([InUseHolders()[0]]);
        Assert.NotNull(model);
        Assert.Equal("Microsoft Word", model!.Title);
        Assert.Null(WheelModels.InUse([]));
        Assert.Equal("Microsoft Word +1", WheelModels.InUse(InUseHolders().Take(2).ToList())!.Title);

        menu.SetInUse(model);
        // Top-right: above the centre and to its right, mirrored from Share at the bottom-right.
        Assert.True(menu.InUseCenter.X > menu.Center && menu.InUseCenter.Y < menu.Center);
        Assert.Equal(menu.ShareCenter.X, menu.InUseCenter.X, 3);
        for (int ring = 0; ring < rings.Count; ring++)
        {
            menu.SetRing(rings[ring], ring, rings.Count, animate: false);
            Assert.Equal(Wheel.RadialMenu.InUseHit, menu.HitTest(menu.InUseCenter));
            Assert.Equal(WheelModels.InUseActionId, menu.SegmentAt(Wheel.RadialMenu.InUseHit)?.ActionId);
        }
        // The other bubbles and tiles still answer as before.
        Assert.Equal(Wheel.RadialMenu.ShareHit, menu.HitTest(menu.ShareCenter));
        Assert.Equal(Wheel.RadialMenu.ResizeHit, menu.HitTest(menu.ResizeCenter));
        for (int i = 0; i < menu.SegmentCount; i++) Assert.Equal(i, menu.HitTest(menu.SegmentCenter(i)));

        menu.SetRing(rings[0], 0, rings.Count, animate: false);
        menu.SetHover(Wheel.RadialMenu.OutsideHit);
        Layout(stage, 420, 420);
        Save(snapshots, stage, 420, 420, $"wheel-in-use-{theme}");
        menu.SetHover(Wheel.RadialMenu.InUseHit);
        Layout(stage, 420, 420);
        Save(snapshots, stage, 420, 420, $"wheel-in-use-lit-{theme}");
        menu.SetInUse(null);
        Assert.Equal(Wheel.RadialMenu.OutsideHit, menu.HoverIndex);
    }
}
