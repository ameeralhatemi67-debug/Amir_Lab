using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Toolbox.Core.Pulse.Chat;

/// <summary>
/// Follows Codex's own session log while a turn runs, for what <c>codex exec --json</c> doesn't say:
/// picture generation. The log (<c>~/.codex/sessions/YYYY/MM/DD/rollout-…-&lt;thread id&gt;.jsonl</c>)
/// records a call to its image tool when a generation starts, and an <c>image_gen.generation</c>
/// item with the saved path when it is done. The log can be hundreds of megabytes, so it is read
/// only as it grows, from where the turn began, and only lines that can matter are parsed.
/// </summary>
public sealed class CodexLog
{
    private readonly string _sessions;
    private readonly DateTimeOffset _since;
    private readonly List<byte> _partial = [];
    private string? _file;
    private long _offset;
    private bool _generating;
    private DateTimeOffset _lastSearch = DateTimeOffset.MinValue;

    /// <param name="sessionsFolder">Codex's sessions folder (<c>~/.codex/sessions</c>).</param>
    /// <param name="since">When the turn began: earlier entries (an older turn in the same log) are skipped.</param>
    public CodexLog(string sessionsFolder, DateTimeOffset since)
    {
        _sessions = sessionsFolder;
        _since = since - TimeSpan.FromSeconds(2);
    }

    public string? File => _file;

    /// <summary>The newest log of a thread, looking in the last few days' folders.</summary>
    public static string? Find(string sessionsFolder, string threadId, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(threadId) || !Directory.Exists(sessionsFolder)) return null;
        for (int back = 0; back < 4; back++)
        {
            var day = now.ToLocalTime().AddDays(-back);
            var dir = Path.Combine(sessionsFolder, day.ToString("yyyy", CultureInfo.InvariantCulture), day.ToString("MM", CultureInfo.InvariantCulture), day.ToString("dd", CultureInfo.InvariantCulture));
            if (!Directory.Exists(dir)) continue;
            try
            {
                var hit = Directory.EnumerateFiles(dir, "rollout-*" + threadId + ".jsonl").OrderByDescending(System.IO.File.GetLastWriteTimeUtc).FirstOrDefault();
                if (hit is not null) return hit;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        // A thread resumed days later keeps writing to its first log.
        try
        {
            return Directory.EnumerateFiles(sessionsFolder, "rollout-*" + threadId + ".jsonl", SearchOption.AllDirectories).OrderByDescending(System.IO.File.GetLastWriteTimeUtc).FirstOrDefault();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>
    /// Reads what the log gained since the last call and returns it as agent events: a picture
    /// generation starting (an activity) and each picture saved (a step with its path).
    /// </summary>
    public List<AgentEvent> Read(string? threadId)
    {
        var events = new List<AgentEvent>();
        if (_file is null)
        {
            // Looking for the log walks folders: not more often than every 20 seconds.
            if (threadId is null || DateTimeOffset.UtcNow - _lastSearch < TimeSpan.FromSeconds(20)) return events;
            _lastSearch = DateTimeOffset.UtcNow;
            if (Find(_sessions, threadId, DateTimeOffset.Now) is not { } found) return events;
            _file = found;
            // A log that was already there holds earlier turns: start where it ended when this turn began.
            try
            {
                var info = new FileInfo(found);
                _offset = info.LastWriteTimeUtc < _since.UtcDateTime ? info.Length : 0;
            }
            catch (IOException) { _offset = 0; }
        }
        byte[] fresh;
        try
        {
            using var stream = new FileStream(_file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (stream.Length < _offset) _offset = 0;
            if (stream.Length == _offset) return events;
            stream.Position = _offset;
            fresh = new byte[Math.Min(stream.Length - _offset, 64L * 1024 * 1024)];
            int read = 0;
            while (read < fresh.Length)
            {
                int n = stream.Read(fresh, read, fresh.Length - read);
                if (n == 0) break;
                read += n;
            }
            _offset += read;
            if (read < fresh.Length) Array.Resize(ref fresh, read);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return events; }

        int start = 0;
        for (int i = 0; i < fresh.Length; i++)
        {
            if (fresh[i] != (byte)'\n') continue;
            if (_partial.Count > 0)
            {
                _partial.AddRange(fresh.AsSpan(start, i - start).ToArray());
                Line(_partial.ToArray(), events);
                _partial.Clear();
            }
            else Line(fresh.AsSpan(start, i - start).ToArray(), events);
            start = i + 1;
        }
        // A line still being written: keep it for the next read (a picture line holds the whole picture, a few megabytes).
        if (start < fresh.Length && _partial.Count < 128 * 1024 * 1024) _partial.AddRange(fresh.AsSpan(start).ToArray());
        return events;
    }

    private static readonly byte[] GenerationMark = Encoding.UTF8.GetBytes("\"image_gen.generation\"");
    private static readonly byte[] ToolCallMark = Encoding.UTF8.GetBytes("\"custom_tool_call\"");
    private static readonly byte[] ImageToolMark = Encoding.UTF8.GetBytes("tools.image_gen");

    private void Line(byte[] line, List<AgentEvent> events)
    {
        var span = line.AsSpan();
        bool generation = span.IndexOf(GenerationMark) >= 0;
        bool call = !generation && span.IndexOf(ToolCallMark) >= 0 && span.IndexOf(ImageToolMark) >= 0;
        if (!generation && !call) return;
        try
        {
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;
            if (ClaudeStream.Str(root, "timestamp") is { } stamp && DateTimeOffset.TryParse(stamp, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at) && at < _since) return;
            if (call)
            {
                _generating = true;
                events.Add(new ActivityEvent("generating", "a picture"));
                return;
            }
            if (!root.TryGetProperty("payload", out var payload) || !payload.TryGetProperty("item", out var item)) return;
            _generating = false;
            var saved = ClaudeStream.Str(item, "savedPath");
            var failed = item.TryGetProperty("failure", out var f) && f.ValueKind is not JsonValueKind.Null and not JsonValueKind.Undefined;
            if (saved is { Length: > 0 } && !failed)
                events.Add(new StepEvent(new ChatStep { Kind = "image", Text = "Made a picture: " + Path.GetFileName(saved), Path = saved }));
            else
                events.Add(new StepEvent(new ChatStep { Kind = "image", Text = "A picture didn't come out" + (failed ? ": " + ClaudeStream.Short(f.ToString(), 120) : "") }));
        }
        catch (JsonException) { }
    }

    /// <summary>A generation started and hasn't been reported done yet.</summary>
    public bool Generating => _generating;
}
