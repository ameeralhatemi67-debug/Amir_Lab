using System.Text.Json;

namespace Toolbox.Core.Processes;

public enum PcAction { End, EndNow, Pause, Resume, EfficiencyOn, EfficiencyOff, RestartExplorer, OpenLocation }

/// <summary>What is known about an app when its row is opened in the PC panel.</summary>
public sealed record PcAppState(
    bool IsWindows = false,
    bool IsCritical = false,
    bool IsElevated = false,
    bool IsExplorer = false,
    bool IsImpLab = false,
    bool IsPaused = false,
    bool IsEfficient = false,
    bool CloseAsked = false,
    bool HasPath = true);

public static class PcChoices
{
    /// <summary>
    /// The buttons an app's row gets. Windows' own processes and Windows itself get none (only
    /// Open file location); an app running as administrator gets none (Imp Lab can't act on it);
    /// Explorer gets Restart; a paused app gets Resume. Otherwise End (a polite close first, then
    /// End now), Pause, Efficiency mode and Open file location.
    /// </summary>
    public static IReadOnlyList<PcAction> For(PcAppState app)
    {
        var location = app.HasPath ? new[] { PcAction.OpenLocation } : [];
        if (app.IsCritical || app.IsWindows || app.IsImpLab) return location;
        if (app.IsElevated) return location;
        if (app.IsExplorer) return [PcAction.RestartExplorer, .. location];
        if (app.IsPaused) return [PcAction.Resume, .. location];
        return
        [
            app.CloseAsked ? PcAction.EndNow : PcAction.End,
            PcAction.Pause,
            app.IsEfficient ? PcAction.EfficiencyOff : PcAction.EfficiencyOn,
            .. location,
        ];
    }
}

/// <summary>One paused process, named by PID and start time so a reused PID is never resumed by mistake.</summary>
public sealed record PausedProcess(int Pid, DateTime CreatedUtc, string Name);

/// <summary>
/// The processes Imp Lab paused, kept in a file so they are resumed even after Imp Lab crashed (a
/// paused program doesn't respond, so one must never be left behind).
/// </summary>
public sealed class PausedApps(string path)
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private readonly object _gate = new();

    public string FilePath => path;

    public IReadOnlyList<PausedProcess> All
    {
        get { lock (_gate) return Read(); }
    }

    public bool Contains(int pid, DateTime created)
    {
        lock (_gate) return Read().Any(p => p.Pid == pid && p.CreatedUtc == created);
    }

    public void Add(IEnumerable<PausedProcess> processes)
    {
        lock (_gate)
        {
            var list = Read().ToList();
            foreach (var p in processes)
                if (!list.Any(x => x.Pid == p.Pid && x.CreatedUtc == p.CreatedUtc)) list.Add(p);
            Write(list);
        }
    }

    public void Remove(IEnumerable<(int Pid, DateTime CreatedUtc)> processes)
    {
        lock (_gate)
        {
            var gone = processes.ToHashSet();
            Write(Read().Where(p => !gone.Contains((p.Pid, p.CreatedUtc))).ToList());
        }
    }

    /// <summary>Empties the list and returns what was in it (to resume).</summary>
    public IReadOnlyList<PausedProcess> TakeAll()
    {
        lock (_gate)
        {
            var list = Read();
            if (list.Count > 0) Write([]);
            return list;
        }
    }

    private IReadOnlyList<PausedProcess> Read()
    {
        try
        {
            if (!File.Exists(path)) return [];
            return JsonSerializer.Deserialize<List<PausedProcess>>(File.ReadAllText(path)) ?? [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return [];
        }
    }

    private void Write(IReadOnlyList<PausedProcess> list)
    {
        if (list.Count == 0)
        {
            try { File.Delete(path); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            return;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(list, Json));
        File.Move(temp, path, overwrite: true);
    }
}
