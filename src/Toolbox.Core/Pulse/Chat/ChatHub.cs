using Toolbox.Core.Diagnostics;

namespace Toolbox.Core.Pulse.Chat;

/// <summary>
/// Pulse's chats while Imp Lab runs: it takes the user's messages, decides who answers, runs one
/// agent turn at a time per chat, passes hand-offs between the agents (and stops at the chat's
/// limit), turns refused actions into cards the user answers, and saves every chat. Every method
/// is called on the owner's thread; agent events are brought there through <c>post</c>.
/// </summary>
public sealed class ChatHub : IDisposable
{
    /// <summary>The most pictures one turn records (a safety limit, far above a real sequence).</summary>
    internal const int MaxPictures = 2000;

    /// <summary>The most files one reply lists as changed around its turn (the count past it is not kept).</summary>
    internal const int MaxAround = 300;

    private readonly ChatStore _store;
    private readonly IAgentRunner _runner;
    private readonly Func<string, string?> _program;
    private readonly Action<Action> _post;
    private readonly List<ChatFile> _chats;
    private readonly Dictionary<string, Running> _running = [];
    private readonly Dictionary<string, Queue<Job>> _queues = [];
    private readonly HashSet<string> _directorWaiting = [];

    /// <summary>Files a turn's evidence named lately, by full path: which chat's turn, and until when it says so.</summary>
    private readonly Dictionary<string, (string Chat, DateTimeOffset Until)> _named = new(StringComparer.OrdinalIgnoreCase);

    public ChatHub(ChatStore store, IAgentRunner runner, Func<string, string?> program, Action<Action> post)
    {
        _store = store;
        _runner = runner;
        _program = program;
        _post = post;
        _chats = store.LoadAll();
    }

    /// <summary>A chat changed (its id), or the list did ("").</summary>
    public event Action<string>? Changed;

    /// <summary>Claude reported its limits during a turn (five-hour and weekly, 0–100).</summary>
    public event Action<double?, double?>? ClaudeLimits;

    /// <summary>Where Codex saves the pictures it makes, in a folder per session (new ones in its session's folder during its turn belong to it).</summary>
    public string? CodexPictures { get; set; } = Path.Combine(CodexUsageReader.DefaultHome, "generated_images");

    /// <summary>Codex's session logs, followed during its turns for what its stream doesn't say (picture generation). Null to not follow them.</summary>
    public string? CodexSessions { get; set; } = Path.Combine(CodexUsageReader.DefaultHome, "sessions");

    /// <summary>
    /// Folder checks run off the owner's thread and running turns are watched in the background
    /// (true while Imp Lab runs). Tests turn it off so everything happens in order, on their thread.
    /// </summary>
    public bool Background { get; set; } = true;

    public IReadOnlyList<ChatFile> Chats => _chats;

    public ChatStore Store => _store;

    public ChatFile? Get(string id) => _chats.FirstOrDefault(c => c.Info.Id == id);

    /// <summary>The agent working in a chat right now, or null.</summary>
    public string? WorkingIn(string id) => _running.TryGetValue(id, out var r) ? r.Agent : null;

    public bool AnyWorking => _running.Count > 0;

    /// <summary>Chats with a card waiting for the user (something to allow, or the turn limit).</summary>
    public int NeedsYou => _chats.Count(NeedsAnswer);

    public static bool NeedsAnswer(ChatFile chat) => chat.Messages.Any(m => m.Kind is ChatKind.Denied or ChatKind.Limit or ChatKind.Consent && m.State == CardState.Open);

    /// <summary>A director working from its own session is waiting for a reply right now (through Imp Lab's command line or MCP).</summary>
    public bool DirectorWaiting(string id) => _directorWaiting.Contains(id);

    /// <summary>Said by the door when a director starts or stops waiting for a reply.</summary>
    public void MarkDirectorWaiting(string id, bool on)
    {
        if (Get(id) is not { } chat) return;
        bool changed = on ? _directorWaiting.Add(id) : _directorWaiting.Remove(id);
        chat.Info.DirectorSeen = DateTimeOffset.UtcNow;
        if (changed) Changed?.Invoke(id);
    }

    /// <summary>Whether the director's program is still running: true or false when its process is known, else null.</summary>
    public static bool? DirectorAlive(ChatInfo info)
    {
        if (info.DirectorPid is not { } pid || pid <= 0) return null;
        try
        {
            using var p = System.Diagnostics.Process.GetProcessById(pid);
            return !p.HasExited;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    public int UnreadCount => _chats.Count(c => c.Info.Unread);

    // ---- chats -------------------------------------------------------------------------------

    public ChatFile Create(ChatInfo info)
    {
        var now = DateTimeOffset.UtcNow;
        info.Created = now;
        info.Updated = now;
        if (info.Agents.Count == 0) info.Agents.Add(Agent.Claude);
        var chat = new ChatFile { Info = info };
        foreach (var (agent, session) in info.ForkFrom)
        {
            chat.Messages.Add(new ChatMessage
            {
                Author = ChatAuthor.Pulse,
                Kind = ChatKind.Note,
                About = agent,
                At = now,
                Text = $"Continues {Agent.Name(agent)}'s session {session} as a copy, so the original stays as it was.",
            });
        }
        _chats.Insert(0, chat);
        Save(chat);
        Changed?.Invoke("");
        return chat;
    }

    /// <summary>
    /// A chat an agent opened from its own session: it waits for the owner to allow it (the consent
    /// card), and the director's brief is its first message to the guest.
    /// </summary>
    public ChatFile CreateDirected(ChatInfo info, string brief)
    {
        info.Consent = ChatConsent.Open;
        info.Lead = info.Agents.FirstOrDefault() ?? Agent.Other(info.Director);
        var chat = Create(info);
        chat.Messages.Add(new ChatMessage { Author = ChatAuthor.Pulse, Kind = ChatKind.Consent, About = info.Guest, State = CardState.Open, At = DateTimeOffset.UtcNow, Text = info.Permission });
        Direct(info.Id, brief);
        return chat;
    }

    public void Rename(string id, string title)
    {
        if (Get(id) is not { } chat || string.IsNullOrWhiteSpace(title)) return;
        chat.Info.Title = title.Trim();
        Save(chat);
        Changed?.Invoke("");
    }

    public void Delete(string id)
    {
        Stop(id);
        if (Get(id) is { } chat)
        {
            _chats.Remove(chat);
            // The work folder holds only scratch files, in the temp folder: it goes with the chat.
            try
            {
                var work = ChatRules.WorkFolder(chat.Info);
                if (Directory.Exists(work)) Directory.Delete(work, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        _store.Delete(id);
        Changed?.Invoke("");
    }

    public void MarkRead(string id)
    {
        if (Get(id) is not { } chat || !chat.Info.Unread) return;
        chat.Info.Unread = false;
        Save(chat);
        Changed?.Invoke("");
    }

    // ---- messages ----------------------------------------------------------------------------

    /// <summary>The user's message: who answers follows its @ names, else <paramref name="to"/>, else the chat's lead.</summary>
    public void Send(string id, string text, string? to = null)
    {
        if (Get(id) is not { } chat || string.IsNullOrWhiteSpace(text) || chat.Info.Closed) return;
        var info = chat.Info;
        if (info.Title.Length == 0) info.Title = ChatRules.TitleFrom(text);
        // The user is back: the agents get a fresh set of hand-offs, and an open limit card is moot.
        info.Hops = 0;
        info.DirectorTurns = 0;
        info.Held = null;
        foreach (var card in chat.Messages.Where(m => m.Kind == ChatKind.Limit && m.State == CardState.Open)) card.State = CardState.Paused;
        chat.Messages.Add(new ChatMessage { Author = ChatAuthor.User, Text = text.Trim(), At = DateTimeOffset.UtcNow });
        info.Updated = DateTimeOffset.UtcNow;
        foreach (var agent in ChatRules.Targets(info, text, to)) Enqueue(id, new Job(agent, null, null));
        Save(chat);
        Changed?.Invoke(id);
        Pump(id);
    }

    /// <summary>The user approves a picture (or takes the approval back). The agent that made it reads this on its next turn.</summary>
    public void Approve(string id, string path, string maker, bool on)
    {
        if (Get(id) is not { } chat) return;
        var existing = chat.Messages.LastOrDefault(m => m.Kind == ChatKind.Approval && m.Images.Contains(path) && m.State != CardState.Skipped);
        if (on && existing is null)
            chat.Messages.Add(new ChatMessage { Author = ChatAuthor.User, Kind = ChatKind.Approval, About = maker, Images = [path], Text = ChatRules.Relative(chat.Info, path), At = DateTimeOffset.UtcNow });
        else if (!on && existing is not null)
            existing.State = CardState.Skipped;
        else return;
        Save(chat);
        Changed?.Invoke(id);
    }

    public static bool IsApproved(ChatFile chat, string path) =>
        chat.Messages.Any(m => m.Kind == ChatKind.Approval && m.State != CardState.Skipped && m.Images.Contains(path));

    /// <summary>The user answers a card: allowed / always / skipped for a refused action, more / paused for the limit.</summary>
    public void Answer(string id, string messageId, string state)
    {
        if (Get(id) is not { } chat || chat.Messages.FirstOrDefault(m => m.Id == messageId) is not { State: CardState.Open } card) return;
        card.State = state;
        var info = chat.Info;
        if (card.Kind == ChatKind.Denied && card.About is { } agent)
        {
            if (state is CardState.Allowed or CardState.Always)
            {
                if (state == CardState.Always)
                    foreach (var rule in card.Denied.Select(d => d.AlwaysRule).Where(r => r.Length > 0 && !info.AllowedTools.Contains(r))) info.AllowedTools.Add(rule);
                var what = string.Join("; ", card.Denied.Select(d => d.Summary));
                Enqueue(id, new Job(agent, $"The user allowed this: {what}. Go ahead and carry on where you stopped.", state == CardState.Allowed ? card.Denied.Select(d => d.Rule).ToList() : null));
            }
        }
        else if (card.Kind == ChatKind.Limit)
        {
            var held = info.Held;
            info.Held = null;
            if (state == CardState.More && held is not null)
            {
                info.Hops = 0;
                info.DirectorTurns = 0;
                Enqueue(id, new Job(held, null, null));
            }
        }
        else if (card.Kind == ChatKind.Consent)
        {
            if (state is CardState.AllowRead or CardState.AllowEdit)
            {
                info.Permission = state == CardState.AllowEdit ? ChatPermission.Edit : ChatPermission.Read;
                info.Consent = ChatConsent.Allowed;
                // What the director wrote while it waited goes to the guest now.
                if (info.Guest is { } guest && chat.Messages.Skip(info.Seen.GetValueOrDefault(guest)).Any(m => m.Kind == ChatKind.Text && m.Author != guest))
                    Enqueue(id, new Job(guest, null, null));
            }
            else
            {
                info.Consent = ChatConsent.Declined;
                info.Closed = true;
                if (_queues.TryGetValue(id, out var q)) q.Clear();
            }
        }
        Save(chat);
        Changed?.Invoke(id);
        Changed?.Invoke("");
        Pump(id);
    }

    /// <summary>The guest's model, changed on the consent card before the chat starts.</summary>
    public void SetModel(string id, string agent, string model)
    {
        if (Get(id) is not { } chat) return;
        chat.Info.Models[agent] = model;
        Save(chat);
        Changed?.Invoke(id);
    }

    // ---- a chat an agent directs -----------------------------------------------------------------

    /// <summary>
    /// The director (an agent working from its own session) writes to the guest. The guest runs
    /// unless the owner hasn't allowed the chat yet, or the director has used its messages without
    /// the owner (then Pulse shows the limit card and waits for the owner).
    /// </summary>
    public DirectResult Direct(string id, string text)
    {
        if (Get(id) is not { } chat) return DirectResult.NotFound;
        var info = chat.Info;
        if (info.Closed || info.Consent == ChatConsent.Declined) return DirectResult.Closed;
        if (!info.DirectorOutside || info.Guest is not { } guest) return DirectResult.NotDirector;
        if (string.IsNullOrWhiteSpace(text)) return DirectResult.Empty;
        var now = DateTimeOffset.UtcNow;
        chat.Messages.Add(new ChatMessage { Author = info.Director, Text = text.Trim(), To = guest, At = now, ToldDirector = true });
        if (info.Title.Length == 0) info.Title = ChatRules.TitleFrom(text);
        info.Updated = now;
        info.DirectorSeen = now;
        DirectResult result;
        if (info.DirectorTurns >= Math.Max(1, info.DirectorBudget))
        {
            info.Held = guest;
            if (!chat.Messages.Any(m => m.Kind == ChatKind.Limit && m.State == CardState.Open))
                chat.Messages.Add(new ChatMessage { Author = ChatAuthor.Pulse, Kind = ChatKind.Limit, About = guest, State = CardState.Open, At = now, Text = info.DirectorTurns.ToString(System.Globalization.CultureInfo.InvariantCulture) });
            result = DirectResult.WaitingForOwner;
        }
        else
        {
            info.DirectorTurns++;
            Enqueue(id, new Job(guest, null, null));
            result = info.Consent == ChatConsent.Open ? DirectResult.WaitingForOwner : DirectResult.Sent;
        }
        Save(chat);
        Changed?.Invoke(id);
        Changed?.Invoke("");
        Pump(id);
        return result;
    }

    /// <summary>Ends a chat: the guest stops and nothing more runs. The owner can take it over later.</summary>
    public void Close(string id, string? by = null)
    {
        if (Get(id) is not { } chat || chat.Info.Closed) return;
        Stop(id);
        chat.Info.Closed = true;
        var who = Agent.IsAgent(by) ? Agent.Name(by!) : "You";
        Note(chat, by ?? ChatAuthor.User, $"{who} closed this chat.");
        Changed?.Invoke("");
    }

    /// <summary>
    /// The owner directs from now on (the director's session is gone or the owner wants the wheel).
    /// The director's own session can't write here any more. A closed chat opens again.
    /// </summary>
    public bool TakeOver(string id)
    {
        if (Get(id) is not { } chat || !chat.Info.IsDirected) return false;
        var info = chat.Info;
        var was = info.Director;
        info.TakenFrom = was;
        info.Director = ChatDirector.User;
        info.DirectorInPulse = false;
        info.Closed = false;
        info.Held = null;
        info.Consent = ChatConsent.Allowed;
        foreach (var card in chat.Messages.Where(m => m.State == CardState.Open && m.Kind is ChatKind.Consent or ChatKind.Limit)) card.State = CardState.Paused;
        if (info.Guest is null && info.Agents.Count > 0) info.Lead = info.Agents.Count > 1 ? "both" : info.Agents[0];
        _directorWaiting.Remove(id);
        Note(chat, was, $"You took over from {Agent.Name(was)}. Its own session can't write here any more; you direct this chat now.");
        Changed?.Invoke("");
        return true;
    }

    /// <summary>
    /// Pulse carries the director on with a copy of its own session (its window stays as it was),
    /// when that session stopped answering. The same agent still directs; Pulse now runs it, and
    /// every reply of the guest goes back to it.
    /// </summary>
    public bool ResumeDirector(string id)
    {
        if (Get(id) is not { } chat || !chat.Info.DirectorOutside || chat.Info.Consent == ChatConsent.Declined) return false;
        var info = chat.Info;
        var director = info.Director;
        if (_program(director) is null)
        {
            Note(chat, director, $"Pulse can't find {Agent.Name(director)} on this PC, so it can't carry it on.");
            return false;
        }
        info.DirectorInPulse = true;
        info.Agents.Insert(0, director);
        if (info.DirectorSession is { Length: > 0 } session) info.ForkFrom[director] = session;
        info.Lead = director;
        info.Closed = false;
        // Its copy already knows everything it was given before; it gets only what came after.
        int told = chat.Messages.FindLastIndex(m => m.ToldDirector || m.Author == director);
        info.Seen[director] = told + 1;
        _directorWaiting.Remove(id);
        chat.Messages.Add(new ChatMessage
        {
            Author = ChatAuthor.Pulse,
            Kind = ChatKind.Note,
            About = director,
            At = DateTimeOffset.UtcNow,
            Text = $"Pulse carries {Agent.Name(director)} on from a copy of its session, so its own window stays as it was. {Agent.Name(director)} still directs this chat.",
        });
        var guest = info.Agents.FirstOrDefault(a => a != director) ?? Agent.Other(director);
        Enqueue(id, new Job(director, $"The owner asked Pulse to carry you on as this chat's director, because your own session stopped answering. Read what's new and carry on directing. To ask {Agent.Name(guest)} for something, end your reply with @{guest} and your request.", null));
        Save(chat);
        Changed?.Invoke(id);
        Changed?.Invoke("");
        Pump(id);
        return true;
    }

    /// <summary>Stops the agent working in a chat and drops what was waiting.</summary>
    public void Stop(string id)
    {
        if (_queues.TryGetValue(id, out var q)) q.Clear();
        if (_running.TryGetValue(id, out var r))
        {
            r.Stopped = true;
            r.Turn?.Stop();
        }
    }

    /// <summary>The reply being written in a chat right now (its turn record says what it is doing), or null.</summary>
    public ChatMessage? WorkingReply(string id) => _running.TryGetValue(id, out var r) ? r.Reply : null;

    public void Dispose()
    {
        foreach (var r in _running.Values.ToList())
        {
            r.Stopped = true;
            r.Turn?.Stop();
            r.Watch.Cancel();
        }
    }

    // ---- turns -------------------------------------------------------------------------------

    private void Enqueue(string id, Job job)
    {
        if (!_queues.TryGetValue(id, out var q)) _queues[id] = q = new Queue<Job>();
        if (!q.Any(j => j.Agent == job.Agent && j.Extra == job.Extra)) q.Enqueue(job);
    }

    private void Pump(string id)
    {
        if (_running.ContainsKey(id) || !_queues.TryGetValue(id, out var q) || q.Count == 0) return;
        if (Get(id) is not { } chat || chat.Info.Closed)
        {
            q.Clear();
            return;
        }
        // A chat an agent opened waits until the owner allows it.
        if (chat.Info.Consent == ChatConsent.Open) return;
        Run(chat, q.Dequeue());
    }

    private void Run(ChatFile chat, Job job)
    {
        var info = chat.Info;
        var id = info.Id;
        var agent = job.Agent;
        var exe = _program(agent);
        if (exe is null)
        {
            Note(chat, agent, $"Pulse can't find {Agent.Name(agent)} on this PC. Install it (or choose its program in Imp Lab › Pulse), then send the message again.");
            Pump(id);
            return;
        }
        string workDir;
        try
        {
            workDir = _store.WorkFolder(info);
            if (!Directory.Exists(workDir))
            {
                Note(chat, agent, $"The folder {workDir} is not there any more.");
                Pump(id);
                return;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Note(chat, agent, ex.Message);
            Pump(id);
            return;
        }

        var prompt = ChatRules.Digest(info, chat.Messages, agent, job.Extra);
        int from = Math.Clamp(info.Seen.GetValueOrDefault(agent), 0, chat.Messages.Count);
        var answered = chat.Messages.Skip(from).Where(m => m.Author != agent && m.Kind is ChatKind.Text or ChatKind.Approval && !m.Working).Select(m => m.Id).ToList();
        info.Seen[agent] = chat.Messages.Count;
        var now = DateTimeOffset.UtcNow;
        var reply = new ChatMessage
        {
            Author = agent,
            Working = true,
            At = now,
            Turn = new TurnRecord
            {
                Answered = answered,
                Queued = job.Queued,
                Started = now,
                Model = info.ModelOf(agent),
                Activity = new TurnActivity { Kind = "thinking", Since = now, Last = now },
            },
        };
        chat.Messages.Add(reply);
        var launch = AgentCommands.For(agent, exe, info, workDir, prompt, job.AllowOnce);
        // What the agent now knows of the room's rules (a later turn gets only what changed).
        info.RulesGiven[agent] = ChatRules.Preamble(info, agent);
        var work = ChatRules.WorkFolder(info);
        if (info.Permission != ChatPermission.Read)
        {
            try { Directory.CreateDirectory(work); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Warn($"Pulse chat {id}: no work folder ({ex.Message})"); }
        }
        var running = new Running(agent, reply, workDir, TurnFiles.Root(info, workDir), work);
        _running[id] = running;
        Changed?.Invoke(id);
        Log.Info($"Pulse chat {id}: {agent} turn in {workDir}");
        // Looking at the outputs before the turn can take a moment in a big folder: never on the window's thread.
        if (Background)
            Task.Run(() => TurnFiles.Snapshot(running.Root)).ContinueWith(t => _post(() => Launch(chat, running, launch, t.IsCompletedSuccessfully ? t.Result : [])), TaskScheduler.Default);
        else Launch(chat, running, launch, TurnFiles.Snapshot(running.Root));
    }

    private void Launch(ChatFile chat, Running running, AgentLaunch launch, Dictionary<string, FileStamp> before)
    {
        var id = chat.Info.Id;
        running.Before = before;
        var started = DateTimeOffset.UtcNow;
        running.Started = started;
        running.Reply.Turn!.Started = started;
        running.Reply.Turn.Activity = new TurnActivity { Kind = "thinking", Since = started, Last = started };
        if (running.Stopped)
        {
            running.Done = new DoneEvent(null, [], "Stopped.");
            Finish(chat, running);
            return;
        }
        if (running.Agent == Agent.Codex && CodexSessions is { } sessions)
        {
            running.Log = new CodexLog(sessions, started);
            running.SessionId = chat.Info.Sessions.GetValueOrDefault(Agent.Codex);
        }
        try
        {
            running.Turn = _runner.Start(launch, e => _post(() => OnEvent(chat, running, e)));
        }
        catch (Exception ex)
        {
            Log.Error("Pulse chat could not start a turn", ex);
            running.Done = new DoneEvent(null, [], ex.Message);
            Finish(chat, running);
            return;
        }
        running.Turn.Completion.ContinueWith(_ => _post(() => Finish(chat, running)), TaskContinuationOptions.ExecuteSynchronously);
        if (Background) _ = WatchAsync(chat, running);
    }

    /// <summary>
    /// While a turn runs: follows the agent's own log where its stream says nothing (Codex's
    /// pictures), and nudges the window now and then so "for 40 s" and "nothing has happened" stay true.
    /// </summary>
    private async Task WatchAsync(ChatFile chat, Running running)
    {
        var token = running.Watch.Token;
        int beat = 0;
        try
        {
            while (!token.IsCancellationRequested)
            {
                await Task.Delay(TimeSpan.FromSeconds(3), token).ConfigureAwait(false);
                if (running.Log is { } log)
                {
                    List<AgentEvent> events;
                    lock (log) events = log.Read(running.SessionId);
                    foreach (var e in events) _post(() => OnEvent(chat, running, e));
                }
                if (++beat % 5 == 0) _post(() => { if (!token.IsCancellationRequested) Changed?.Invoke(chat.Info.Id); });
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Log.Warn($"Pulse chat {chat.Info.Id}: watching the turn stopped ({ex.Message})"); }
    }

    private void OnEvent(ChatFile chat, Running running, AgentEvent e)
    {
        if (running.Finishing) return;
        var reply = running.Reply;
        var turn = reply.Turn!;
        var now = DateTimeOffset.UtcNow;
        switch (e)
        {
            case SessionEvent s:
                chat.Info.Sessions[running.Agent] = s.SessionId;
                chat.Info.ForkFrom.Remove(running.Agent);
                running.SessionId = s.SessionId;
                return;
            case TextEvent t:
                // Earlier text in the same turn is the agent thinking aloud; it moves into the steps.
                if (reply.Text.Length > 0 && reply.Text != t.Text)
                    AddStep(reply, new ChatStep { Kind = "say", Text = ClaudeStream.Short(reply.Text, 200), At = now });
                reply.Text = t.Text;
                Moment(turn, "thinking", "", now);
                break;
            case StepEvent s:
                s.Step.At ??= now;
                if (s.Step.Path is { Length: > 0 } path)
                {
                    var full = Resolve(running.WorkDir, path);
                    s.Step.Path = full;
                    running.Evidence.Name(full, s.Step.Kind == "image" ? TurnFiles.FromLog : TurnFiles.FromTool);
                    _named[full] = (chat.Info.Id, now.AddHours(2));
                    if (s.Step.Kind == "image") turn.Activity!.Pictures++;
                }
                AddStep(reply, s.Step);
                Moment(turn, ClaudeStream.ActivityOf(s.Step.Kind), What(s.Step), now);
                break;
            case ActivityEvent a:
                Moment(turn, a.Kind, a.Text, now);
                break;
            case UsageEvent u:
                turn.TokensIn = u.In ?? turn.TokensIn;
                turn.TokensOut = u.Out ?? turn.TokensOut;
                return;
            case LimitsEvent l:
                ClaudeLimits?.Invoke(l.FiveHour, l.Week);
                return;
            case DoneEvent d:
                running.Done = d;
                return;
            default:
                return;
        }
        Changed?.Invoke(chat.Info.Id);
    }

    /// <summary>A new moment of the turn (or the same one going on): what it is doing, since when.</summary>
    private static void Moment(TurnRecord turn, string kind, string text, DateTimeOffset now)
    {
        var a = turn.Activity ??= new TurnActivity { Since = now };
        a.Last = now;
        if (a.Kind == kind && a.Text == text && kind is "thinking" or "generating") return;
        a.Kind = kind;
        a.Text = text;
        a.Since = now;
    }

    /// <summary>What a step works on, for the activity line: its command or its file, without the verb.</summary>
    private static string What(ChatStep step)
    {
        if (step.Kind is "say" or "image") return "";
        if (step.Path is { Length: > 0 } path) return Path.GetFileName(path);
        var text = step.Text;
        int space = text.IndexOf(' ');
        return space > 0 && step.Kind is "run" or "read" ? ClaudeStream.Short(text[(space + 1)..], 80) : "";
    }

    private static string Resolve(string workDir, string path)
    {
        try
        {
            if (path.StartsWith("file:///", StringComparison.OrdinalIgnoreCase)) path = Uri.UnescapeDataString(path[8..]);
            return Path.GetFullPath(Path.IsPathFullyQualified(path) ? path : Path.Combine(workDir, path));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) { return path; }
    }

    private static void AddStep(ChatMessage reply, ChatStep step)
    {
        if (reply.Steps.Count < 300) reply.Steps.Add(step);
    }

    /// <summary>
    /// The agent's program ended: the evidence is completed (its reply, the rest of its log, its
    /// session's pictures), the outputs are looked at again off the window's thread, and then the
    /// turn is written up.
    /// </summary>
    private void Finish(ChatFile chat, Running running)
    {
        var info = chat.Info;
        if (!_running.TryGetValue(info.Id, out var current) || current != running || running.Finishing) return;
        running.Finishing = true;
        running.Watch.Cancel();
        running.Ended = DateTimeOffset.UtcNow;
        var done = running.Done ?? new DoneEvent(null, [], running.Stopped ? "Stopped." : $"{Agent.Name(running.Agent)} stopped.");
        running.Done = done;

        // The end of the log the watcher hadn't read yet.
        if (running.Log is { } log)
        {
            List<AgentEvent> events;
            lock (log) events = log.Read(running.SessionId ?? info.Sessions.GetValueOrDefault(running.Agent));
            running.Finishing = false;
            foreach (var e in events.OfType<StepEvent>()) OnEvent(chat, running, e);
            running.Finishing = true;
        }
        var evidence = running.Evidence;
        var text = done.Answer is { Length: > 0 } a ? a : running.Reply.Text;
        var (saved, mentioned) = TurnFiles.NamedInReply(text, running.WorkDir, running.Root == running.WorkDir ? null : running.Root);
        foreach (var p in saved) evidence.Name(p, TurnFiles.FromReply);
        foreach (var p in mentioned) evidence.Name(p, TurnFiles.FromMention);
        // Codex keeps the pictures it generates in a folder for its session: only that session writes there.
        if (running.Agent == Agent.Codex && CodexPictures is { } pictures && (running.SessionId ?? info.Sessions.GetValueOrDefault(Agent.Codex)) is { Length: > 0 } session)
        {
            var mine = Path.Combine(pictures, session);
            try
            {
                if (Directory.Exists(mine))
                    foreach (var f in Directory.EnumerateFiles(mine).Where(TurnFiles.IsImage))
                        if (File.GetLastWriteTimeUtc(f) >= running.Started.UtcDateTime - TurnFiles.Slack) evidence.Name(f, TurnFiles.FromLog);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }

        var now = DateTimeOffset.UtcNow;
        foreach (var stale in _named.Where(n => n.Value.Until < now).Select(n => n.Key).ToList()) _named.Remove(stale);
        var others = _named.Where(n => n.Value.Chat != info.Id).ToDictionary(n => n.Key, n => n.Value.Chat, StringComparer.OrdinalIgnoreCase);
        bool moveWork = info.Outputs is { Length: > 0 } && info.Permission != ChatPermission.Read;
        var before = running.Before ?? [];
        var startedUtc = running.Started.UtcDateTime;
        Outcome Collect()
        {
            var after = TurnFiles.Snapshot(running.Root);
            var result = TurnFiles.Classify(running.Root, before, after, evidence, startedUtc, running.Work, p => others.GetValueOrDefault(p));
            var moved = moveWork ? TurnFiles.MoveToWork(result.NewWorkFilesInOutputs.Where(p => !others.ContainsKey(p)), running.Root, running.Work) : [];
            return new Outcome(result, moved);
        }
        if (Background)
            Task.Run(Collect).ContinueWith(t => _post(() => Complete(chat, running, t.IsCompletedSuccessfully ? t.Result : null)), TaskScheduler.Default);
        else Complete(chat, running, Collect());
    }

    private sealed record Outcome(TurnFiles.Result Files, List<string> Moved);

    private void Complete(ChatFile chat, Running running, Outcome? outcome)
    {
        var info = chat.Info;
        var id = info.Id;
        if (!_running.TryGetValue(id, out var current) || current != running) return;
        _running.Remove(id);
        var reply = running.Reply;
        var turn = reply.Turn!;
        var done = running.Done!;
        reply.Working = false;
        if (done.Answer is { Length: > 0 } answer) reply.Text = answer;
        if (running.Stopped) reply.Error = "Stopped.";
        else if (done.Error is { Length: > 0 } error) reply.Error = error;
        turn.Finished = running.Ended;
        turn.Ended = running.Stopped ? TurnEnd.Stopped : reply.Error is not null ? TurnEnd.Failed : done.Denied.Count > 0 ? TurnEnd.Refused : TurnEnd.Done;
        if (outcome is not null)
        {
            // Its own files in full (a sequence can be hundreds of frames); what changed around it, up to a few hundred.
            var files = outcome.Files.Files;
            turn.Files = [.. files.Where(f => f.By == TurnFile.ByAgent).Take(MaxPictures), .. files.Where(f => f.By != TurnFile.ByAgent).Take(MaxAround)];
            turn.NamedNotChanged = outcome.Files.NamedNotChanged;
            turn.WorkFiles = outcome.Files.WorkFiles;
            turn.MovedToWork = outcome.Moved;
            foreach (var f in turn.Own) _named[f.Path] = (id, DateTimeOffset.UtcNow.AddHours(2));
        }
        // Pictures are the record's own files of the image kind; "saved over" is said only of the agent's own.
        reply.Images = turn.Own.Where(f => f.IsImage && f.Change != "deleted").Select(f => f.Path).Take(MaxPictures).ToList();
        var overwrote = turn.Own.Where(f => f.IsImage && f.Overwrote).Select(f => f.Path).ToList();
        reply.Overwrote = overwrote.Count > 0 ? overwrote : null;
        info.Updated = DateTimeOffset.UtcNow;
        info.Unread = true;

        if (!running.Stopped && done.Denied.Count > 0)
        {
            chat.Messages.Add(new ChatMessage
            {
                Author = ChatAuthor.Pulse,
                Kind = ChatKind.Denied,
                About = running.Agent,
                Denied = done.Denied.ToList(),
                State = CardState.Open,
                At = DateTimeOffset.UtcNow,
            });
        }

        // In a chat an agent directs, the guest always answers the director.
        if (info.IsDirected && running.Agent != info.Director)
            reply.To = info.Director;
        var next = ChatRules.HandoffFrom(info, running.Agent, reply.Text);
        if (info.IsDirected && info.DirectorInPulse && running.Agent != info.Director) next = info.Director;
        if (!running.Stopped && reply.Error is null && next is not null)
        {
            reply.To = next;
            if (ChatRules.MayHandOff(info))
            {
                info.Hops++;
                Enqueue(id, new Job(next, null, null));
            }
            else
            {
                info.Held = next;
                chat.Messages.Add(new ChatMessage { Author = ChatAuthor.Pulse, Kind = ChatKind.Limit, About = next, State = CardState.Open, At = DateTimeOffset.UtcNow, Text = info.Hops.ToString(System.Globalization.CultureInfo.InvariantCulture) });
            }
        }

        Save(chat);
        Changed?.Invoke(id);
        Changed?.Invoke("");
        if (running.Stopped && _queues.TryGetValue(id, out var q)) q.Clear();
        Pump(id);
    }

    private void Note(ChatFile chat, string agent, string text)
    {
        chat.Messages.Add(new ChatMessage { Author = ChatAuthor.Pulse, Kind = ChatKind.Note, About = agent, Text = text, At = DateTimeOffset.UtcNow });
        chat.Info.Updated = DateTimeOffset.UtcNow;
        Save(chat);
        Changed?.Invoke(chat.Info.Id);
    }

    /// <summary>Saves a chat whose messages changed outside the hub (the door marking what the director was given).</summary>
    internal void Persist(ChatFile chat) => Save(chat);

    private void Save(ChatFile chat)
    {
        try { _store.Save(chat); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Pulse could not save the chat {chat.Info.Id}: {ex.Message}");
        }
    }

    private sealed record Job(string Agent, string? Extra, IReadOnlyList<string>? AllowOnce)
    {
        /// <summary>When the request was put in line.</summary>
        public DateTimeOffset Queued { get; init; } = DateTimeOffset.UtcNow;
    }

    private sealed class Running(string agent, ChatMessage reply, string workDir, string root, string work)
    {
        public string Agent { get; } = agent;
        public ChatMessage Reply { get; } = reply;
        public string WorkDir { get; } = workDir;

        /// <summary>The folder compared before and after the turn (the chat's outputs, or its folder).</summary>
        public string Root { get; } = root;

        /// <summary>The chat's work folder.</summary>
        public string Work { get; } = work;

        public DateTimeOffset Started { get; set; } = DateTimeOffset.UtcNow;
        public DateTimeOffset Ended { get; set; }
        public Dictionary<string, FileStamp>? Before { get; set; }
        public TurnFiles.Evidence Evidence { get; } = new();
        public CodexLog? Log { get; set; }
        public volatile string? SessionIdField;
        public string? SessionId { get => SessionIdField; set => SessionIdField = value; }
        public CancellationTokenSource Watch { get; } = new();
        public IAgentTurn? Turn { get; set; }
        public DoneEvent? Done { get; set; }
        public bool Stopped { get; set; }

        /// <summary>The program ended and the turn is being written up: late events are ignored.</summary>
        public bool Finishing { get; set; }
    }
}

/// <summary>What happened to a director's message.</summary>
public enum DirectResult
{
    /// <summary>The guest is working on it (or will, after the turn it is on).</summary>
    Sent,

    /// <summary>Saved, but the guest waits for the owner: to allow the chat, or to let the director go on.</summary>
    WaitingForOwner,

    /// <summary>The chat is closed, or the owner didn't allow it.</summary>
    Closed,

    /// <summary>The caller doesn't direct this chat (any more): the owner took over, or Pulse carries the director on.</summary>
    NotDirector,

    NotFound,

    Empty,
}
