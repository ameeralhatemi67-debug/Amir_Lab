using Toolbox.Core.Processes;

namespace Toolbox.Core.Tests;

/// <summary>"Who has it?": which buttons each kind of holder gets, and how Windows' kinds map.</summary>
public class HolderChoicesTests
{
    private static HolderProcess Holder(HolderKind kind, string exe = "WINWORD", bool elevated = false) =>
        new(4242, new DateTime(2026, 12, 15, 9, 0, 0, DateTimeKind.Utc), "Microsoft Word", $@"C:\Program Files\Office\{exe}.exe", kind, elevated);

    [Fact]
    public void An_app_with_a_window_gets_Show_and_Close_then_End_once_Close_was_tried()
    {
        Assert.Equal([HolderAction.Show, HolderAction.Close], HolderChoices.For(Holder(HolderKind.App), hasWindow: true, closeTried: false));
        Assert.Equal([HolderAction.Show, HolderAction.Close, HolderAction.End], HolderChoices.For(Holder(HolderKind.App), hasWindow: true, closeTried: true));
    }

    [Fact]
    public void A_program_with_no_window_gets_End_at_once()
    {
        Assert.Equal([HolderAction.End], HolderChoices.For(Holder(HolderKind.Background), hasWindow: false, closeTried: false));
        Assert.Equal([HolderAction.End], HolderChoices.For(Holder(HolderKind.Console), hasWindow: false, closeTried: false));
    }

    [Fact]
    public void Explorer_is_restarted_not_ended()
    {
        Assert.Equal([HolderAction.Show, HolderAction.RestartExplorer], HolderChoices.For(Holder(HolderKind.Explorer, "explorer"), hasWindow: true, closeTried: true));
        Assert.Equal([HolderAction.RestartExplorer], HolderChoices.For(Holder(HolderKind.Explorer, "prevhost"), hasWindow: false, closeTried: false));
    }

    [Fact]
    public void A_service_only_opens_Services()
    {
        Assert.Equal([HolderAction.OpenServices], HolderChoices.For(Holder(HolderKind.Service, "svchost"), hasWindow: false, closeTried: false));
        Assert.Equal([HolderAction.OpenServices], HolderChoices.For(Holder(HolderKind.Service, "svchost", elevated: true), hasWindow: false, closeTried: false));
    }

    [Fact]
    public void Windows_itself_Imp_Lab_and_administrator_programs_get_no_buttons()
    {
        Assert.Empty(HolderChoices.For(Holder(HolderKind.Windows, "csrss"), hasWindow: true, closeTried: true));
        Assert.Empty(HolderChoices.For(Holder(HolderKind.ImpLab, "AmirLap"), hasWindow: true, closeTried: true));
        Assert.Empty(HolderChoices.For(Holder(HolderKind.App, elevated: true), hasWindow: true, closeTried: true));
    }

    [Theory]
    [InlineData("lsass")]
    [InlineData("CSRSS")]
    [InlineData("dwm")]
    [InlineData("MemCompression")]
    public void The_critical_list_is_refused_whatever_Windows_called_it(string exe)
    {
        var holder = Holder(HolderKind.App, exe);
        Assert.True(holder.IsCritical);
        Assert.Empty(HolderChoices.For(holder, hasWindow: true, closeTried: true));
    }

    [Theory]
    [InlineData(0, HolderKind.Background)]
    [InlineData(1, HolderKind.App)]
    [InlineData(2, HolderKind.App)]
    [InlineData(3, HolderKind.Service)]
    [InlineData(4, HolderKind.Explorer)]
    [InlineData(5, HolderKind.Console)]
    [InlineData(1000, HolderKind.Windows)]
    public void Restart_Manager_kinds_map(int type, HolderKind kind) => Assert.Equal(kind, HolderProcess.KindFrom(type));

    [Fact]
    public void The_exe_name_falls_back_to_the_display_name()
    {
        Assert.Equal("WINWORD", Holder(HolderKind.App).ExeName);
        Assert.Equal("Backup utility", new HolderProcess(1, default, "Backup utility", null, HolderKind.Background).ExeName);
    }
}
