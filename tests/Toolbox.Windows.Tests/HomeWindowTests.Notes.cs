using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Toolbox.Core.Pulse.Notes;
using Toolbox.Windows.Pulse.Notes;

namespace Toolbox.Windows.Tests;

/// <summary>
/// Pulse Notes' windows, each built in the four looks and rebuilt twice in place (a rebuild must not
/// reuse parts that still have a parent): Before today, Today's tasks, the Daily log, Notes, the
/// setup, a new template from a file and the glow card. Made-up notes in a temporary folder.
/// </summary>
public partial class HomeWindowTests
{
    private static readonly DateTime NotesMonday = new(2026, 11, 23, 9, 5, 0);

    private const string NotesTasks = "Daily tasks: newest on top\n\n---\n19/11/2026 8:40 AM\n- [x] Send the invoice | 9:12 AM\n- [ ] Call the bank about the card\n- [ ] Fix the login bug\n---\n18/11/2026 8:30 AM\n- [ ] Read chapter 3\n- [x] Book the dentist | 4:05 PM\n";

    private const string NotesLog = "> Date: <day/month/year>\n> Fasting: True or false\n\nthe new days are always the top insertions\n\n---\n22/11/2026 9:10 AM\n- Fasting: false\n- sleep: 7h 10m | 11:30pm - 6:40am\n- walk: 3,120\n- food: Breakfast = eggs and toast ~8:15am | Lunch = rice ~1pm\n- screen Time: 5h 40m\n";

    private static void RenderNotes(string? snapshots, string theme, string lang)
    {
        var vault = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "amirlap-notes-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(vault);
        try
        {
            System.IO.File.WriteAllText(System.IO.Path.Combine(vault, "Daily tasks.md"), NotesTasks);
            System.IO.File.WriteAllText(System.IO.Path.Combine(vault, "Daily log.md"), NotesLog);
            System.IO.File.WriteAllText(System.IO.Path.Combine(vault, "To research.md"), "# To research\n\n- [ ] Standing desks\n- [ ] A weekly look-back\n");
            var settings = new PulseNotesSettings { VaultFolder = vault };
            using var notes = new NotesService(() => settings, edit => edit(settings), Dispatcher.CurrentDispatcher, () => NotesMonday);
            notes.Inbox.Save(FreeNotes.NewId(), "Idea: a weekly look-back on Thursdays.");

            // Before today: the last work day's open tasks, and an older one folded away.
            var before = new BeforeTodayWindow(notes);
            NotesSnapshot(snapshots, before, 440, 560, $"notes-before-{theme}-{lang}");
            var plan = CarryOverPlan.For(notes.Read(notes.TasksPath)!, notes.Today);
            Assert.NotNull(plan);
            Assert.Equal(2, plan!.LastDayOpen.Count);
            Assert.Single(plan.Earlier);
            before.Close();

            // Bring one, drop one: today's entry is written at the top, the rest of the file untouched.
            var keep = plan.LastDayOpen[0].Key;
            var drop = plan.LastDayOpen[1].Key;
            var result = notes.Write(notes.TasksPath!, NoteEdits.CarryOver([keep], [drop]));
            Assert.True(result.Ok, result.Error);
            var text = System.IO.File.ReadAllText(notes.TasksPath!);
            Assert.StartsWith("Daily tasks: newest on top\n\n---\n23/11/2026 9:05 AM\n- [ ] Call the bank about the card\n", text);
            Assert.Contains("- [x] Send the invoice | 9:12 AM\n", text);
            Assert.Contains("- [ ] Read chapter 3\n", text);
            var status = notes.Status();
            Assert.True(status.TasksWritten);
            Assert.Equal(1, status.TasksTotal);

            var today = new TodayWindow(notes);
            NotesSnapshot(snapshots, today, 420, 520, $"notes-today-{theme}-{lang}");
            var log = new LogWindow(notes);
            NotesSnapshot(snapshots, log, 440, 820, $"notes-log-{theme}-{lang}");
            var library = new NotesWindow(notes);
            NotesSnapshot(snapshots, library, 520, 900, $"notes-library-{theme}-{lang}");
            var setup = new NotesSetupWindow(notes);
            NotesSnapshot(snapshots, setup, 520, 860, $"notes-setup-{theme}-{lang}");
            var fromFile = new TemplateFromFileWindow(notes);
            NotesSnapshot(snapshots, fromFile, 520, 300, $"notes-template-{theme}-{lang}");
            foreach (var w in new Window[] { today, log, library, setup, fromFile }) w.Close();

            var card = new NudgeCard("Still no list for today", "2 from Thursday are waiting.", () => null, () => { }, () => { }, () => { });
            NotesSnapshot(snapshots, card, 340, 130, $"notes-glow-card-{theme}-{lang}");
            card.Close();
        }
        finally
        {
            try { System.IO.Directory.Delete(vault, recursive: true); } catch (System.IO.IOException) { }
        }
    }

    /// <summary>Rebuilds the window twice in place (as a theme or language switch does), then draws it.</summary>
    private static void NotesSnapshot(string? snapshots, Window window, double width, double height, string name)
    {
        if (window is NotesPanel panel)
        {
            panel.ShowNotice("Saved.");
            panel.Reload();
            panel.ShowNotice("Saved again.");
            Assert.Equal(Theme.Lang.Flow, ((FrameworkElement)window.Content).FlowDirection);
        }
        var content = (FrameworkElement)window.Content;
        window.Content = null;
        var frame = new Border { Child = content };
        frame.SetResourceReference(Border.BackgroundProperty, "Brush.SurfaceSolid");
        Layout(frame, width, height);
        Assert.True(content.ActualHeight > 40, name + " drew nothing");
        Save(snapshots, frame, width, height, name);
        frame.Child = null;
        window.Content = content;
    }
}
