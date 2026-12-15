using System.Text.Json;
using System.Text.Json.Nodes;
using Toolbox.Core.Pulse.Chat;
using Xunit;

namespace Toolbox.Core.Tests;

/// <summary>
/// Imp Majlis Checkpoint 1.7, every turn on the record: who changed what (from evidence), times,
/// what a running turn is doing, delivery that a cancelled wait can't lose, rules that reach a
/// running chat, and the guest's work files. Stand-in agents only; nothing here runs a real one.
/// </summary>
public sealed class MajlisRecordTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "majlis-record-" + Guid.NewGuid().ToString("N")[..8]);

    public MajlisRecordTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private sealed class Turn(AgentLaunch launch, Action<AgentEvent> onEvent) : IAgentTurn
    {
        private readonly TaskCompletionSource _done = new();
        public AgentLaunch Launch { get; } = launch;
        public Task Completion => _done.Task;
        public void Stop() => _done.TrySetResult();
        public void Event(AgentEvent e) => onEvent(e);
        public void Step(string kind, string text, string? path = null) => onEvent(new StepEvent(new ChatStep { Kind = kind, Text = text, Path = path }));

        public void Reply(string text, string session = "s-1")
        {
            onEvent(new SessionEvent(session));
            onEvent(new TextEvent(text));
            onEvent(new DoneEvent(text, [], null));
            _done.TrySetResult();
        }
    }

    private sealed class Runner : IAgentRunner
    {
        public List<Turn> Turns { get; } = [];
        public IAgentTurn Start(AgentLaunch launch, Action<AgentEvent> onEvent)
        {
            var t = new Turn(launch, onEvent);
            lock (Turns) Turns.Add(t);
            return t;
        }
    }

    private (ChatHub Hub, Runner Runner, string Folder) Hub(string name = "project")
    {
        var runner = new Runner();
        var hub = new ChatHub(new ChatStore(Path.Combine(_dir, "chats-" + name)), runner, a => a + ".exe", a => a()) { CodexPictures = null, CodexSessions = null, Background = false };
        var folder = Path.Combine(_dir, name);
        Directory.CreateDirectory(Path.Combine(folder, "out"));
        return (hub, runner, folder);
    }

    private static ChatFile Chat(ChatHub hub, string folder, string agent = Agent.Codex) =>
        hub.Create(new ChatInfo { Folder = folder, Agents = [agent], Outputs = "out", Permission = ChatPermission.Edit });

    private static void Write(string path, string text = "x")
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    // ---- who changed what --------------------------------------------------------------------------

    [Theory]
    [InlineData("out/hero-v2.png", true)]
    [InlineData("out/src/Gallery.cs", false)]
    public void TwoChatsInOneFolderWhileAnotherProgramSavesFilesEachReplyListsOnlyItsOwn(string mine, bool picture)
    {
        var (hub, runner, folder) = Hub(picture ? "images" : "code");
        var a = Chat(hub, folder);
        var b = Chat(hub, folder, Agent.Claude);
        hub.Send(a.Info.Id, "make it");
        hub.Send(b.Info.Id, "and you the other one");
        Assert.Equal(2, runner.Turns.Count);

        // Chat B's agent writes its own file (its edit names it) while chat A works.
        var theirs = picture ? Path.Combine(folder, "out", "villain.png") : Path.Combine(folder, "out", "src", "Other.cs");
        runner.Turns[1].Step("edit", "Wrote " + theirs, theirs);
        Write(theirs);
        // Another program saves a file in the same folder.
        var stray = Path.Combine(folder, "out", picture ? "screenshot.png" : "build.log");
        Write(stray);
        // Chat A's agent saves its file with a script and names it in its reply.
        var own = Path.Combine(folder, mine.Replace('/', Path.DirectorySeparatorChar));
        Write(own);
        runner.Turns[0].Step("run", "Ran python make.py");
        runner.Turns[0].Reply($"Done.\nSaved: {mine}");

        var reply = a.Messages.Last(m => m.Author == Agent.Codex);
        var turn = reply.Turn!;
        Assert.Equal([own], turn.Own.Select(f => f.Path));
        Assert.Equal(picture ? [own] : [], reply.Images);
        Assert.Contains(turn.Own.Single().Evidence, e => e == TurnFiles.FromReply);
        var around = turn.Around.ToDictionary(f => f.Path, f => f.OtherChat, StringComparer.OrdinalIgnoreCase);
        Assert.Equal(2, around.Count);
        Assert.Equal(b.Info.Id, around[theirs]);
        Assert.Null(around[stray]);
        Assert.Null(reply.Overwrote);
        Assert.Equal(TurnEnd.Done, turn.Ended);

        // The other chat, finishing after, doesn't take chat A's file either.
        runner.Turns[1].Reply("Mine is in.");
        var other = b.Messages.Last(m => m.Author == Agent.Claude).Turn!;
        Assert.Equal([theirs], other.Own.Select(f => f.Path));
        Assert.Contains(other.Around, f => f.Path.Equals(own, StringComparison.OrdinalIgnoreCase) && f.OtherChat == a.Info.Id);
    }

    [Fact]
    public void SavedOverIsSaidOnlyOfTheAgentsOwnFilesAndAClaimThatDidntHappenIsFlagged()
    {
        var (hub, runner, folder) = Hub();
        var chat = Chat(hub, folder);
        var mine = Path.Combine(folder, "out", "front.png");
        var notMine = Path.Combine(folder, "out", "approved.png");
        Write(mine, "old");
        Write(notMine, "old");
        File.SetLastWriteTimeUtc(mine, DateTime.UtcNow.AddMinutes(-10));
        File.SetLastWriteTimeUtc(notMine, DateTime.UtcNow.AddMinutes(-10));
        hub.Send(chat.Info.Id, "fix the front");
        Write(mine, "new");
        Write(notMine, "new by someone else");
        runner.Turns[0].Reply("Fixed.\nSaved: out/front.png\nSaved: out/back.png\nMade from: out/approved.png");

        var reply = chat.Messages.Last(m => m.Author == Agent.Codex);
        Assert.Equal([mine], reply.Overwrote!);
        Assert.Equal([Path.Combine(folder, "out", "back.png")], reply.Turn!.NamedNotChanged);
        Assert.Equal([notMine], reply.Turn.Around.Select(f => f.Path));

        var text = new ChatDoorProbe(hub).Describe(chat, reply);
        Assert.Contains("Saved over an earlier version (not a new one): out/front.png", text);
        Assert.Contains("Named, but not changed this turn: out/back.png", text);
        Assert.Contains("Not by Codex: 1 file", text);
        Assert.Contains("Don't credit Codex with these.", text);
    }

    [Fact]
    public void TheRepliesNamesAreFoundAndInputsAndWebAddressesAreNot()
    {
        var folder = Path.Combine(_dir, "names");
        var outputs = Path.Combine(folder, "out");
        Write(Path.Combine(outputs, "sheet.png"));
        var (saved, mentioned) = TurnFiles.NamedInReply(
            "Here it is.\n" +
            "- **Saved:** sheet.png, frames/frame_0001.png\n" +
            "Made from: refs/blockout.png\n" +
            "Also tweaked `src/app.ts` and see https://example.com/a/b.png.\n" +
            $"Saved: file:///{folder.Replace('\\', '/')}/notes/plan.md\n",
            folder, outputs);
        string[] expected = [Path.Combine(outputs, "sheet.png"), Path.Combine(folder, "frames", "frame_0001.png"), Path.Combine(folder, "notes", "plan.md")];
        Assert.Equal(string.Join("|", expected.Order(StringComparer.OrdinalIgnoreCase)), string.Join("|", saved.Order(StringComparer.OrdinalIgnoreCase)));
        Assert.Equal([Path.Combine(folder, "src", "app.ts")], mentioned);
    }

    [Fact]
    public void WorkFilesAreCountedNotShownAndMovedOutOfTheOutputs()
    {
        var (hub, runner, folder) = Hub();
        var chat = Chat(hub, folder);
        hub.Send(chat.Info.Id, "make it");
        var work = Path.Combine(folder, "out", ".tmp-crop.png");
        var deliverable = Path.Combine(folder, "out", "final.png");
        Write(work);
        Write(deliverable);
        runner.Turns[0].Reply("Saved: out/final.png");

        var reply = chat.Messages.Last(m => m.Author == Agent.Codex);
        Assert.Equal([deliverable], reply.Images);
        Assert.Single(reply.Turn!.MovedToWork);
        Assert.False(File.Exists(work));
        Assert.True(File.Exists(reply.Turn.MovedToWork[0]));
        Assert.StartsWith(ChatRules.WorkFolder(chat.Info), reply.Turn.MovedToWork[0]);
        Assert.Contains("work folder", ChatRules.Preamble(chat.Info, Agent.Codex));
        Assert.Contains(ChatRules.WorkFolder(chat.Info), ChatRules.Preamble(chat.Info, Agent.Codex));
        Assert.Contains("Saved: <the file's path", ChatRules.Preamble(new ChatInfo { Folder = folder, Agents = [Agent.Codex], Director = Agent.Claude, Permission = ChatPermission.Edit }, Agent.Codex));

        // Deleting the chat takes its work folder with it.
        hub.Delete(chat.Info.Id);
        Assert.False(Directory.Exists(ChatRules.WorkFolder(chat.Info)));
    }

    // ---- times and activity ----------------------------------------------------------------------------

    [Fact]
    public void EveryTurnSaysWhenItStartedAndFinishedAndARequestInLineKeepsItsTime()
    {
        var (hub, runner, folder) = Hub();
        var chat = Chat(hub, folder);
        hub.Send(chat.Info.Id, "first");
        Thread.Sleep(30);
        hub.Send(chat.Info.Id, "second, while the first runs");
        var second = chat.Messages.Last(m => m.Author == ChatAuthor.User);
        Assert.Single(runner.Turns);
        Thread.Sleep(30);
        runner.Turns[0].Reply("one");
        var t1 = chat.Messages.First(m => m.Author == Agent.Codex).Turn!;
        Assert.NotNull(t1.Finished);
        Assert.True(t1.Finished >= t1.Started);
        Assert.Contains(chat.Messages.First(m => m.Author == ChatAuthor.User).Id, t1.Answered);

        Assert.Equal(2, runner.Turns.Count);
        var t2 = chat.Messages.Last(m => m.Author == Agent.Codex).Turn!;
        Assert.True(t2.Queued < t2.Started, "it waited in line");
        Assert.True(t2.Waited > TimeSpan.Zero);
        Assert.Contains(second.Id, t2.Answered);
        Assert.True(second.At < t2.Started, "the request keeps the time it was sent");
        runner.Turns[1].Reply("two");

        var line = ChatRules.TimesOf(new TurnRecord { Queued = DateTimeOffset.Parse("2026-12-15T10:19:00Z"), Started = DateTimeOffset.Parse("2026-12-15T10:21:00Z"), Finished = DateTimeOffset.Parse("2026-12-15T10:44:30Z") }, DateTimeOffset.UtcNow);
        Assert.Contains(" → ", line);
        Assert.Contains("· 23 min", line);
        Assert.Contains("waited 2 min in line", line);
        Assert.Equal("1 h 5 min", ChatRules.Span(TimeSpan.FromMinutes(65)));
    }

    [Fact]
    public void ARunningTurnSaysWhatItIsDoingAndALongSilenceSaysItMayBeStuck()
    {
        var (hub, runner, folder) = Hub();
        var chat = Chat(hub, folder);
        hub.Send(chat.Info.Id, "draw");
        var turn = runner.Turns[0];
        turn.Event(new ActivityEvent("running", "npm test"));
        var reply = hub.WorkingReply(chat.Info.Id)!;
        var now = DateTimeOffset.UtcNow;
        Assert.Contains("Codex: working", ChatRules.ActivityLine(Agent.Codex, reply, now));
        Assert.Contains("running npm test for", ChatRules.ActivityLine(Agent.Codex, reply, now));

        var picture = Path.Combine(_dir, "gen", "exec-1.png");
        turn.Event(new ActivityEvent("generating", "a picture"));
        turn.Step("image", "Made a picture: exec-1.png", picture);
        turn.Event(new ActivityEvent("generating", "a picture"));
        Assert.Equal(1, reply.Turn!.Activity!.Pictures);
        var line = ChatRules.ActivityLine(Agent.Codex, reply, DateTimeOffset.UtcNow);
        Assert.Contains("1 step", line);
        Assert.Contains("generating a picture for", line);
        Assert.Contains("1 picture so far", line);
        Assert.DoesNotContain("stuck", line);

        reply.Turn.Activity.Last = DateTimeOffset.UtcNow - TimeSpan.FromMinutes(20);
        Assert.Contains("nothing has happened for 20 min: it may be stuck", ChatRules.ActivityLine(Agent.Codex, reply, DateTimeOffset.UtcNow));
        turn.Reply("done");
        Assert.Null(hub.WorkingReply(chat.Info.Id));
    }

    [Fact]
    public void TheStreamsSayWhatIsStartingAndHowManyTokensATurnUsed()
    {
        var codex = new CodexStream();
        var started = codex.Parse("""{"type":"item.started","item":{"id":"1","type":"command_execution","command":"powershell -Command npm test","status":"in_progress"}}""").Single();
        Assert.Equal(new ActivityEvent("running", "npm test"), started);
        var usage = codex.Parse("""{"type":"turn.completed","usage":{"input_tokens":1200,"cached_input_tokens":800,"output_tokens":90}}""").ToList();
        Assert.Equal(new UsageEvent(1200, 90), usage[0]);
        Assert.IsType<DoneEvent>(usage[1]);
        var edit = codex.Parse("""{"type":"item.completed","item":{"id":"2","type":"file_change","changes":[{"path":"D:\\w\\a.cs","kind":"update"}]}}""").OfType<StepEvent>().Single();
        Assert.Equal(@"D:\w\a.cs", edit.Step.Path);

        var claude = ClaudeStream.Parse("""{"type":"result","subtype":"success","result":"ok","usage":{"input_tokens":10,"cache_read_input_tokens":500,"output_tokens":40}}""").ToList();
        Assert.Equal(new UsageEvent(510, 40), claude[0]);
        var write = ClaudeStream.Parse("""{"type":"assistant","message":{"content":[{"type":"thinking","thinking":"..."},{"type":"tool_use","name":"Write","input":{"file_path":"D:\\w\\b.md"}}]}}""").ToList();
        Assert.Equal(new ActivityEvent("thinking", ""), write[0]);
        Assert.Equal(@"D:\w\b.md", ((StepEvent)write[1]).Step.Path);
    }

    [Fact]
    public void CodexsLogGivesThePicturesItGeneratesReadOnlyAsItGrows()
    {
        var sessions = Path.Combine(_dir, "sessions");
        var day = DateTimeOffset.Now;
        var folder = Path.Combine(sessions, day.ToString("yyyy"), day.ToString("MM"), day.ToString("dd"));
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, "rollout-2026-12-15T10-00-00-thread-9.jsonl");
        string Stamp(DateTimeOffset t) => t.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffZ");
        var old = JsonSerializer.Serialize(new { timestamp = Stamp(DateTimeOffset.UtcNow.AddHours(-1)), type = "response_item", payload = new { type = "custom_tool_call", input = "tools.image_gen__imagegen({})" } });
        File.WriteAllText(file, old + "\n");
        File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddHours(-1));

        var log = new CodexLog(sessions, DateTimeOffset.UtcNow);
        Assert.Empty(log.Read("thread-9")); // what was there before the turn is skipped
        var call = JsonSerializer.Serialize(new { timestamp = Stamp(DateTimeOffset.UtcNow), type = "response_item", payload = new { type = "custom_tool_call", name = "exec", input = "const r = await tools.image_gen__imagegen({prompt:'a'});" } });
        var saved = @"C:\Users\x\.codex\generated_images\thread-9\exec-1.png";
        var done = JsonSerializer.Serialize(new { timestamp = Stamp(DateTimeOffset.UtcNow), type = "event_msg", payload = new { type = "item_completed", item = new { type = "Extension", kind = "image_gen.generation", status = "completed", result = new string('A', 5000), savedPath = saved, failure = (string?)null } } });
        File.AppendAllText(file, call + "\n" + done[..2000]);
        var first = log.Read("thread-9");
        Assert.Equal([new ActivityEvent("generating", "a picture")], first);
        Assert.True(log.Generating);
        File.AppendAllText(file, done[2000..] + "\n");
        var second = log.Read("thread-9");
        var step = Assert.IsType<StepEvent>(Assert.Single(second));
        Assert.Equal(saved, step.Step.Path);
        Assert.Equal("image", step.Step.Kind);
        Assert.False(log.Generating);
        Assert.Empty(log.Read("thread-9"));
    }

    // ---- delivery and rules ------------------------------------------------------------------------------

    [Fact]
    public async Task ACancelledWaitLosesNothingAndAWaitWhileWorkingSaysWhatIsGoingOn()
    {
        var (hub, runner, folder) = Hub("door");
        var door = new ChatDoor(hub, a => a(), a => a + ".exe", claudeHome: Path.Combine(_dir, "no"), codexHome: Path.Combine(_dir, "no"));
        async Task<JsonObject> Ask(object req, CancellationToken token = default)
        {
            var reply = await door.RespondAsync(JsonSerializer.Serialize(req), token);
            if (reply.Delivered is { } d) await d();
            return (JsonObject)JsonNode.Parse(reply.Json)!;
        }
        var open = await Ask(new { op = "open", @as = "claude", folder, brief = "Draw.", outputs = "out", permission = "edit" });
        var id = open["chat"]!.GetValue<string>();
        var chat = hub.Get(id)!;
        await Ask(new { op = "wait", chat = id, @as = "claude", timeout = 1 });
        hub.Answer(id, chat.Messages.First(m => m.Kind == ChatKind.Consent).Id, CardState.AllowEdit);

        // While the guest works, a wait that times out says what it is doing.
        runner.Turns[0].Event(new ActivityEvent("generating", "a picture"));
        var working = await Ask(new { op = "wait", chat = id, @as = "claude", timeout = 1 });
        Assert.Equal("working", working["state"]!.GetValue<string>());
        Assert.Contains("Codex: working", working["text"]!.GetValue<string>());
        Assert.Contains("generating a picture for", working["text"]!.GetValue<string>());
        Assert.False(working["working"]!["maybe_stuck"]!.GetValue<bool>());

        // A request sent while the guest is busy says it waits in line.
        var queued = await Ask(new { op = "say", chat = id, @as = "claude", text = "Then the back." });
        Assert.Equal("queued", queued["state"]!.GetValue<string>());

        Write(Path.Combine(folder, "out", "front.png"));
        runner.Turns[0].Reply("Front done.\nSaved: out/front.png");

        // The answer is built, but it never reaches the director (its wait was cancelled): nothing is given away.
        var lost = await door.RespondAsync(JsonSerializer.Serialize(new { op = "wait", chat = id, @as = "claude", timeout = 1 }));
        Assert.Contains("Front done.", lost.Json);
        Assert.NotNull(lost.Delivered);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        var abandoned = await door.RespondAsync(JsonSerializer.Serialize(new { op = "wait", chat = id, @as = "claude", timeout = 1 }), cancelled.Token);
        Assert.Null(abandoned.Delivered);
        Assert.False(chat.Messages.Single(m => m.Text.StartsWith("Front done.", StringComparison.Ordinal)).ToldDirector);

        var again = await Ask(new { op = "wait", chat = id, @as = "claude", timeout = 1 });
        var text = again["text"]!.GetValue<string>();
        Assert.Contains("Codex: Front done.", text);
        Assert.Contains("Took: ", text);
        Assert.Contains("Pictures: out/front.png", text);
        var item = again["items"]!.AsArray().Select(n => n!.AsObject()).Single(o => o["author"]!.GetValue<string>() == "codex");
        Assert.True(item.ContainsKey("took_seconds"));
        Assert.Equal("done", item["ended"]!.GetValue<string>());
        Assert.Equal("out/front.png".Replace('/', Path.DirectorySeparatorChar), Path.GetRelativePath(folder, item["files"]![0]!["path"]!.GetValue<string>()));
        Assert.True(chat.Messages.Single(m => m.Text.StartsWith("Front done.", StringComparison.Ordinal)).ToldDirector);

        // Told once: the next wait doesn't repeat it.
        var quiet = await Ask(new { op = "wait", chat = id, @as = "claude", timeout = 1 });
        Assert.DoesNotContain("Front done.", quiet["text"]!.GetValue<string>());
    }

    [Fact]
    public void ARuleChangedMidChatReachesTheGuestOnItsNextTurn()
    {
        var (hub, runner, folder) = Hub();
        var chat = hub.Create(new ChatInfo { Folder = folder, Agents = [Agent.Codex], Permission = ChatPermission.Edit });
        hub.Send(chat.Info.Id, "one");
        Assert.StartsWith("You are Codex", runner.Turns[0].Launch.Input);
        runner.Turns[0].Reply("ok", session: "codex-1");

        hub.Send(chat.Info.Id, "two");
        Assert.Equal("two", runner.Turns[1].Launch.Input);
        runner.Turns[1].Reply("ok", session: "codex-1");

        chat.Info.Outputs = "out";
        chat.Info.Director = Agent.Claude;
        hub.Send(chat.Info.Id, "three");
        var input = runner.Turns[2].Launch.Input;
        Assert.StartsWith("[The room's rules changed since your last turn.]", input);
        Assert.Contains("Save what you make in out/", input);
        Assert.Contains("three", input[input.IndexOf("---", StringComparison.Ordinal)..]);
        Assert.Equal(ChatRules.Preamble(chat.Info, Agent.Codex), chat.Info.RulesGiven[Agent.Codex]);
    }

    [Fact]
    public async Task InTheBackgroundTheFolderIsLookedAtOffTheOwnersThread()
    {
        var runner = new Runner();
        var gate = new object();
        var hub = new ChatHub(new ChatStore(Path.Combine(_dir, "chats-bg")), runner, a => a + ".exe", a => { lock (gate) a(); }) { CodexPictures = null, CodexSessions = null };
        var folder = Path.Combine(_dir, "bg");
        Directory.CreateDirectory(Path.Combine(folder, "out"));
        ChatFile chat;
        lock (gate)
        {
            chat = Chat(hub, folder);
            hub.Send(chat.Info.Id, "draw");
        }
        for (int i = 0; i < 200 && runner.Turns.Count == 0; i++) await Task.Delay(20);
        Assert.Single(runner.Turns);
        Write(Path.Combine(folder, "out", "a.png"));
        runner.Turns[0].Reply("Saved: out/a.png");
        for (int i = 0; i < 200; i++)
        {
            lock (gate) if (hub.WorkingIn(chat.Info.Id) is null) break;
            await Task.Delay(20);
        }
        lock (gate)
        {
            var reply = chat.Messages.Last(m => m.Author == Agent.Codex);
            Assert.False(reply.Working);
            Assert.Equal([Path.Combine(folder, "out", "a.png")], reply.Images);
        }
        hub.Dispose();
    }

    /// <summary>Reads one message the way the director's <c>read</c> describes it.</summary>
    private sealed class ChatDoorProbe(ChatHub hub)
    {
        public string Describe(ChatFile chat, ChatMessage m)
        {
            var door = new ChatDoor(hub, a => a(), a => a + ".exe");
            chat.Info.Director = Agent.Claude;
            var json = door.HandleAsync(JsonSerializer.Serialize(new { op = "read", chat = chat.Info.Id, @as = "claude" })).GetAwaiter().GetResult();
            return JsonNode.Parse(json)!["text"]!.GetValue<string>();
        }
    }
}
