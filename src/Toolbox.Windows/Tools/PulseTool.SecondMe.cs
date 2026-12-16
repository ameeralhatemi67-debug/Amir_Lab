using System.IO;
using System.Text.Json;
using Toolbox.Core.Diagnostics;
using Toolbox.Core.Pulse;
using Toolbox.Core.Pulse.Notes;
using Toolbox.Windows.Pulse.Notes;
using Toolbox.Windows.Theme;

namespace Toolbox.Windows.Tools;

/// <summary>
/// Second Me on the dock (its docs/Pulse_Notes_Bridge.md): pulse.json is read again whenever it
/// changes, the Notes window's "Sent to Second Me" list follows it, and Second Me's nudges are
/// passed on the way Pulse Notes nudges: a Windows notification, then the dock's glow and a card.
/// Snoozing and "Not today" are kept per nudge id. Pulse never writes pulse.json.
/// </summary>
internal sealed partial class PulseTool
{
    private const string SecondMeTag = "secondme";
    private SecondMeNudgePlanner? _smPlanner;
    private NudgeCard? _smCard;
    private IReadOnlyList<string> _smCardIds = [];
    private bool _smCardHiddenAway;

    private static string SecondMeNudgesPath => Path.Combine(NotesService.DataFolder, "second-me-nudges.json");

    private void StartSecondMe()
    {
        _smPlanner = new SecondMeNudgePlanner(() => _host.Settings.Current.Pulse.Notes.Nudge, LoadSecondMeDay());
        _smPlanner.Changed += SaveSecondMeDay;
    }

    private void StopSecondMe()
    {
        ClearSecondMeCard();
        _smPlanner = null;
    }

    /// <summary>One step, after Pulse Notes' own: read pulse.json if it changed, then pass on what is due.</summary>
    private void SecondMeTick()
    {
        if (_notes is null || _smPlanner is null || _signals is null) return;
        if (_notes.RefreshSecondMe())
        {
            foreach (var w in _noteWindows.Values.OfType<NotesWindow>()) w.RefreshSecondMe();
            if (_dock?.CardTile == PulseTiles.Note) _dock.RefreshCard();
        }
        IReadOnlyList<SecondMeNudge> nudges = S.Notes.SecondMeNudges && _notes.Configured ? _notes.SecondMe.Nudges : [];
        // One nudge at a time: hold while Pulse Notes' card is up or it nudged in the last two minutes.
        bool hold = _nudgeCard is not null || _planner?.State.LastNudge is { } last && DateTime.Now - last < TimeSpan.FromMinutes(2);
        IReadOnlyList<NudgeAction> actions;
        try { actions = _smPlanner.Tick(_signals, nudges, hold); }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
        {
            Log.Warn($"Second Me nudges: {ex.Message}");
            return;
        }
        foreach (var a in actions) DoSecondMe(a, nudges);
        KeepSecondMeCardInStep(nudges);
    }

    private void DoSecondMe(NudgeAction a, IReadOnlyList<SecondMeNudge> nudges)
    {
        switch (a.Kind)
        {
            case NudgeKind.Clear:
                if (_smPlanner!.State.ShownCount.Count == 0)
                {
                    _toasts.Remove(SecondMeTag);
                    ClearSecondMeCard();
                }
                break;
            case NudgeKind.Toast:
            {
                var body = SecondMeWords(a.Parts, nudges);
                ClearSecondMeCard();
                if (!_toasts.Show(SecondMeTag, "Second Me", body,
                    [(Lang.T("Open", "فتح"), "sm-open"), (Lang.T("Snooze 30 min", "غفوة ٣٠ دقيقة"), "sm-snooze"), (Lang.T("Not today", "ليس اليوم"), "sm-off")], "sm-open"))
                    ShowSecondMeCard(body, a.Parts);
                break;
            }
            case NudgeKind.Glow:
                _toasts.Remove(SecondMeTag);
                ShowSecondMeCard(SecondMeWords(a.Parts, nudges), a.Parts);
                break;
        }
    }

    /// <summary>Second Me's own sentences, one after the other.</summary>
    private static string SecondMeWords(IReadOnlyList<string> ids, IReadOnlyList<SecondMeNudge> nudges) =>
        string.Join(" ", nudges.Where(n => ids.Contains(n.Id)).Select(n => n.Text));

    /// <summary>The tab "Open" goes to: the Inbox when notes wait to be sorted, else Today.</summary>
    private static string? SecondMeTab(IEnumerable<string> ids)
    {
        var list = ids.ToList();
        return list.Contains("inbox-to-sort") ? "inbox" : list.Contains("today-open") ? "today" : null;
    }

    /// <summary>A click on Second Me's notification (arguments starting with sm-).</summary>
    private void OnSecondMeToastClicked(string argument)
    {
        if (_smPlanner is null) return;
        var shown = _smPlanner.State.ShownCount.Keys.ToList();
        var now = DateTime.Now;
        switch (argument)
        {
            case "sm-snooze": _smPlanner.Snooze(shown, TimeSpan.FromMinutes(30), now); break;
            case "sm-off": _smPlanner.NotToday(shown, now); break;
            default: _notes?.OpenSecondMe(SecondMeTab(shown)); break;
        }
        _toasts.Remove(SecondMeTag);
        ClearSecondMeCard();
    }

    private void ShowSecondMeCard(string body, IReadOnlyList<string> ids)
    {
        ClearSecondMeCard();
        if (_nudgeCard is not null)
        {
            _smPlanner?.Forget(ids); // Pulse Notes' card comes first: these come back after it
            return;
        }
        _smCardIds = ids;
        _smCardHiddenAway = false;
        _dock?.SetGlow(true);
        var card = new NudgeCard("Second Me", body, () => _dock?.InnerEdge(),
            open: () => { var tab = SecondMeTab(_smCardIds); ClearSecondMeCard(); _notes?.OpenSecondMe(tab); },
            snooze: () => { var x = _smCardIds; ClearSecondMeCard(); _smPlanner?.Snooze(x, TimeSpan.FromMinutes(30), DateTime.Now); },
            notToday: () => { var x = _smCardIds; ClearSecondMeCard(); _smPlanner?.NotToday(x, DateTime.Now); });
        card.Closed += (_, _) => { if (ReferenceEquals(_smCard, card)) _smCard = null; };
        _smCard = card;
        if (_signals is { } s && (s.Busy || s.SinceLastInput > NudgePlanner.PresentWithin)) _smCardHiddenAway = true;
        else card.Show();
    }

    private void ClearSecondMeCard()
    {
        var card = _smCard;
        _smCard = null;
        _smCardIds = [];
        _smCardHiddenAway = false;
        if (card is not null) _dock?.SetGlow(_nudgeCard is not null);
        card?.Close();
    }

    /// <summary>The card hides while the user is away or busy, and goes when Second Me drops its nudges or Pulse Notes' card comes.</summary>
    private void KeepSecondMeCardInStep(IReadOnlyList<SecondMeNudge> nudges)
    {
        if (_smCard is null || _signals is null) return;
        if (_nudgeCard is not null || !_smCardIds.Any(id => nudges.Any(n => n.Id == id)))
        {
            if (_nudgeCard is not null) _smPlanner?.Forget(_smCardIds);
            ClearSecondMeCard();
            return;
        }
        bool away = _signals.Busy || _signals.SinceLastInput > NudgePlanner.PresentWithin;
        if (away && !_smCardHiddenAway) { _smCardHiddenAway = true; _smCard.Hide(); }
        else if (!away && _smCardHiddenAway) { _smCardHiddenAway = false; _smCard.Show(); _smCard.Place(); }
    }

    private static SecondMeNudgeDay? LoadSecondMeDay()
    {
        try { return File.Exists(SecondMeNudgesPath) ? JsonSerializer.Deserialize<SecondMeNudgeDay>(File.ReadAllText(SecondMeNudgesPath)) : null; }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { return null; }
    }

    private static void SaveSecondMeDay(SecondMeNudgeDay day)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SecondMeNudgesPath)!);
            var tmp = SecondMeNudgesPath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(day));
            File.Move(tmp, SecondMeNudgesPath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Warn($"Pulse could not save Second Me's nudge state: {ex.Message}"); }
    }
}
