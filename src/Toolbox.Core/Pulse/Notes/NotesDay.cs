namespace Toolbox.Core.Pulse.Notes;

/// <summary>How today's notes stand, read from the files: for the tile, the card and the nudges.</summary>
public sealed record NotesStatus(
    bool Configured,
    bool TasksEntry,
    int TasksDone,
    int TasksTotal,
    int LeftFromBefore,
    DateOnly? LeftDay,
    bool LogEntry,
    int LogFilled,
    int LogTotal,
    bool MorningDone,
    bool EveningDone,
    int NormalOpen)
{
    public static readonly NotesStatus None = new(false, false, 0, 0, 0, null, false, 0, 0, false, false, 0);

    /// <summary>Tasks count as written once today's entry holds a task (§5.2).</summary>
    public bool TasksWritten => TasksEntry && TasksTotal > 0;

    public int TasksOpen => TasksTotal - TasksDone;
}

public static class NotesDay
{
    /// <summary>Reads the tasks and log files (quietly: a missing or locked file reads as empty).</summary>
    public static NotesStatus Read(PulseNotesSettings s, DateTime now)
    {
        if (s.VaultFolder is not { Length: > 0 }) return NotesStatus.None;
        var today = DateOnly.FromDateTime(now);
        bool tasksEntry = false;
        int done = 0, total = 0, left = 0;
        DateOnly? leftDay = null;
        if (s.PathOf(s.Tasks.File) is { } tasksPath && NoteWriter.TryRead(tasksPath) is { } tasks)
        {
            if (TaskLog.Progress(tasks, today) is { } p)
            {
                tasksEntry = true;
                (done, total) = p;
            }
            else if (CarryOverPlan.For(tasks, today) is { } plan)
            {
                left = plan.LastDayOpen.Count > 0 ? plan.LastDayOpen.Count : plan.Total;
                leftDay = plan.LastDay?.Date;
            }
        }
        var log = s.Log;
        var (entry, filled, morning, evening) = (false, 0, false, false);
        if (s.PathOf(log.File) is { } logPath && NoteWriter.TryRead(logPath) is { } logDoc)
            (entry, filled, morning, evening) = LogProgress(log, logDoc, today);
        int normal = 0;
        if (s.NormalNotes.FirstOrDefault() is { } first && s.PathOf(first) is { } normalPath && NoteWriter.TryRead(normalPath) is { } nd)
            normal = nd.Text.Texts.Count(t => TaskLine.Parse(t) is { Mark: TaskMark.Open });
        return new NotesStatus(true, tasksEntry, done, total, left, leftDay, entry, filled, log.Fields.Count, morning, evening, normal);
    }

    /// <summary>
    /// The log's progress today: whether the entry exists, how many fields are filled (yes/no fields
    /// count once the entry exists), and whether the morning and end-of-day parts are done (§6.2).
    /// </summary>
    public static (bool Entry, int Filled, bool Morning, bool Evening) LogProgress(NoteTemplate log, NoteDoc doc, DateOnly today)
    {
        if (doc.EntryOn(today) is not { } entry) return (false, 0, false, false);
        var fields = FieldLog.Fields(doc, entry);
        bool Filled(NoteField f) => f.Type == FieldValues.YesNo || fields.TryGetValue(FieldLine.Normal(f.Key), out var v) && !v.Line.IsBlank;
        int count = log.Fields.Count(Filled);
        var morning = log.Fields.Where(f => f.Part == NoteField.Morning).ToList();
        var evening = log.Fields.Where(f => f.Part == NoteField.EndOfDay && f.Type != FieldValues.YesNo).ToList();
        return (true, count, morning.All(Filled), evening.Count == 0 || evening.Any(Filled));
    }

    /// <summary>The parts the nudges ask for, and whether each is done.</summary>
    public static IReadOnlyList<NotePartState> Parts(NotesStatus st, PulseNotesSettings s)
    {
        if (!st.Configured) return [];
        var list = new List<NotePartState>();
        if (s.Tasks.Nudges) list.Add(new NotePartState(NudgeParts.Tasks, st.TasksWritten, st.TasksOpen));
        if (s.Log.Nudges && s.Log.Fields.Count > 0)
        {
            if (s.Log.Fields.Any(f => f.Part == NoteField.Morning)) list.Add(new NotePartState(NudgeParts.Morning, st.MorningDone));
            if (s.Log.Fields.Any(f => f.Part == NoteField.EndOfDay)) list.Add(new NotePartState(NudgeParts.Evening, st.EveningDone));
        }
        return list;
    }
}
