using System.Diagnostics;
using System.IO;
using Toolbox.Core.Processes;
using Toolbox.Windows.Interop;
using Xunit.Abstractions;

namespace Toolbox.Windows.Tests;

/// <summary>
/// "Who has it?" on this PC's real Restart Manager: a file this test holds is found, with this
/// process named; once let go, nothing holds it. Ending a holder refuses a PID whose start time no
/// longer matches. Only a throwaway child process is ever ended.
/// </summary>
public class FileLocksTests(ITestOutputHelper output) : IDisposable
{
    private readonly DirectoryInfo _dir = Directory.CreateTempSubdirectory("implab-locks-");

    public void Dispose() => _dir.Delete(recursive: true);

    [Fact]
    public void A_file_held_by_this_process_names_it_and_is_free_once_let_go()
    {
        var file = Path.Combine(_dir.FullName, "Report.docx");
        File.WriteAllText(file, "report");
        FileLocks.WarmUp();

        IReadOnlyList<HolderProcess> held;
        var clock = Stopwatch.StartNew();
        using (new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            clock.Restart();
            held = FileLocks.Find([file]);
            clock.Stop();
            var runs = new List<double>();
            for (int i = 0; i < 5; i++)
            {
                var again = Stopwatch.StartNew();
                FileLocks.Find([file]);
                runs.Add(again.Elapsed.TotalMilliseconds);
            }
            output.WriteLine($"Find took {clock.Elapsed.TotalMilliseconds:F1} ms first, then {string.Join(", ", runs.Select(r => r.ToString("F1")))} ms.");
        }

        var me = Assert.Single(held);
        Assert.Equal(Environment.ProcessId, me.Pid);
        Assert.Equal(HolderKind.ImpLab, me.Kind);
        Assert.NotEqual(default, me.StartedUtc);
        Assert.True(HolderControl.IsSame(me));
        Assert.Equal(Process.GetCurrentProcess().MainModule!.FileName, me.ImagePath, ignoreCase: true);
        Assert.Empty(HolderChoices.For(me, hasWindow: true, closeTried: true));
        // A warm check fits easily inside the wheel's budget.
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(1), $"{clock.Elapsed.TotalMilliseconds} ms");

        Assert.Empty(FileLocks.Find([file]));
    }

    [Fact]
    public void Folders_missing_files_and_nothing_give_nothing()
    {
        Assert.Empty(FileLocks.Find([]));
        Assert.Empty(FileLocks.Find([_dir.FullName]));
        Assert.Empty(FileLocks.Find([Path.Combine(_dir.FullName, "gone.txt")]));
    }

    [Fact]
    public void Ending_refuses_a_reused_PID_and_ends_the_right_one()
    {
        using var child = Process.Start(new ProcessStartInfo("ping.exe", "-n 30 127.0.0.1") { CreateNoWindow = true, UseShellExecute = false })!;
        try
        {
            var started = HolderControl.StartedUtc(child.Id);
            Assert.NotNull(started);
            var real = new HolderProcess(child.Id, started!.Value, "Ping", HolderControl.ImagePath(child.Id), HolderKind.Console);
            Assert.True(HolderControl.IsSame(real));

            // The same PID with another start time is another process as far as Imp Lab knows.
            var reused = real with { StartedUtc = real.StartedUtc.AddSeconds(-5) };
            Assert.False(HolderControl.IsSame(reused));
            Assert.False(HolderControl.End(reused));
            Assert.False(HolderControl.Close(reused));
            Assert.False(child.HasExited);

            // Windows' critical list and Imp Lab itself are never ended, whatever the PID.
            Assert.False(HolderControl.End(real with { Kind = HolderKind.Windows }));
            Assert.False(HolderControl.End(real with { Kind = HolderKind.ImpLab }));
            Assert.False(child.HasExited);

            Assert.True(HolderControl.End(real));
            Assert.True(child.WaitForExit(5000));
        }
        finally
        {
            if (!child.HasExited) child.Kill();
        }
    }
}
