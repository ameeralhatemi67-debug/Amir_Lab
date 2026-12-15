namespace Toolbox.Core.Pulse.Notes;

/// <summary>
/// What "Before today" offers (§5.2): the open tasks of the last work day, and, folded, the open
/// tasks of earlier days in the last week. Nothing is picked for the user.
/// </summary>
public sealed record CarryOverPlan(NoteEntry? LastDay, IReadOnlyList<TaskItem> LastDayOpen, IReadOnlyList<TaskItem> Earlier)
{
    public int Total => LastDayOpen.Count + Earlier.Count;

    /// <summary>How far back "earlier this week" looks (proposed: the last 7 days).</summary>
    public const int Days = 7;

    /// <summary>
    /// The offer, or null when today's entry exists already or no entry of the last 7 days has an
    /// open task (then Today opens straight away).
    /// </summary>
    public static CarryOverPlan? For(NoteDoc doc, DateOnly today)
    {
        if (doc.EntryOn(today) is not null) return null;
        var from = today.AddDays(-Days);
        var recent = doc.Entries.Where(e => e.Date < today && e.Date >= from)
            .OrderByDescending(e => e.Date).ThenBy(e => e.Separator).ToList();
        if (recent.Count == 0) return null;
        var last = recent[0];
        var lastOpen = TaskLog.Tasks(doc, last).Where(t => t.Line.Mark == TaskMark.Open && t.Line.Text.Trim().Length > 0).ToList();
        var earlier = recent.Skip(1).SelectMany(e => TaskLog.Tasks(doc, e)).Where(t => t.Line.Mark == TaskMark.Open && t.Line.Text.Trim().Length > 0).ToList();
        if (lastOpen.Count + earlier.Count == 0) return null;
        return new CarryOverPlan(last, lastOpen, earlier);
    }

    /// <summary>
    /// The one write for the user's answer: <paramref name="picked"/> are brought (in the order
    /// shown), every other task the user saw is dropped. The folded list counts as seen only when
    /// it was opened; tasks under a fold never opened stay as they are.
    /// </summary>
    public NoteEdit Confirm(IReadOnlyCollection<LineKey> picked, bool earlierOpened, bool headerHasTime = true)
    {
        var shown = LastDayOpen.Concat(earlierOpened ? Earlier : []).ToList();
        var brought = LastDayOpen.Concat(Earlier).Where(t => picked.Contains(t.Key)).Select(t => t.Key).ToList();
        var dropped = shown.Where(t => !picked.Contains(t.Key)).Select(t => t.Key).ToList();
        return NoteEdits.CarryOver(brought, dropped, headerHasTime);
    }
}
