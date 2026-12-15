using System.Windows;
using System.Windows.Controls;
using Toolbox.Core.Pulse;
using Toolbox.Core.Pulse.Notes;
using Toolbox.Windows.Home;
using Toolbox.Windows.Theme;

namespace Toolbox.Windows.Tools;

/// <summary>Pulse settings › Notes (§10): where the notes live and when Pulse asks for them.</summary>
internal sealed partial class PulseTool
{
    private void BuildNotesSettings(SettingsPage page, Action<Action<PulseSettings>> edit)
    {
        var n = S.Notes;
        var rule = n.Nudge;
        void Rule(Action<NudgeRule> change) => edit(p => change(p.Notes.Nudge));

        page.Section(Lang.T("Notes", "الملاحظات"));
        page.Card();
        var where = new StackPanel();
        where.Children.Add(SettingsPage.Ltr(new TextBlock
        {
            Text = n.VaultFolder ?? Lang.T("Not set up yet", "لم تُعدّ بعد"),
            Style = SettingsPage.Res("Lap.Help"),
            TextTrimming = TextTrimming.CharacterEllipsis,
        }));
        var files = n.VaultFolder is null ? "" : string.Join(" · ", new[] { n.Tasks.File, n.Log.File }.Concat(n.NormalNotes).Concat(n.Templates.Where(t => t.Id is not NoteTemplate.TasksId and not NoteTemplate.LogId).Select(t => t.File)));
        if (files.Length > 0) where.Children.Add(SettingsPage.Ltr(new TextBlock { Text = files, Style = SettingsPage.Res("Lap.Help"), TextWrapping = TextWrapping.Wrap }));
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        buttons.Children.Add(SettingsPage.Button(n.VaultFolder is null ? Lang.T("Set up notes…", "إعداد الملاحظات…") : Lang.T("Note files…", "ملفات الملاحظات…"), OpenNotesSetup, accent: n.VaultFolder is null));
        if (n.VaultFolder is not null)
        {
            buttons.Children.Add(SettingsPage.Button(Lang.T("Open Notes", "فتح الملاحظات"), () => OpenNotesWindow(), ghost: true).With(b => b.Margin = new Thickness(8, 0, 0, 0)));
            buttons.Children.Add(SettingsPage.Button(Lang.T("New template from a file…", "قالب جديد من ملف…"), OpenTemplateFromFile, ghost: true).With(b => b.Margin = new Thickness(8, 0, 0, 0)));
        }
        where.Children.Add(buttons);
        page.Stacked(Lang.T("Notes folder", "مجلد الملاحظات"), where,
            Lang.T("Today's tasks and the daily log are written into your own files (an Obsidian vault or any folder). Imp Lab only adds and ticks lines; everything else stays as you wrote it.",
                   "تُكتب مهام اليوم والسجل اليومي في ملفاتك أنت (خزنة Obsidian أو أي مجلد). يضيف إمب لاب الأسطر ويؤشّر عليها فقط؛ ويبقى كل شيء آخر كما كتبته."));

        page.Toggle(Lang.T("Ask me to write them", "ذكّرني بكتابتها"), rule.Enabled, on => Rule(r => r.Enabled = on),
            Lang.T("A Windows notification, then a soft glow on the dock's edge. Never while you present, play or are away.", "إشعار من ويندوز، ثم توهّج هادئ على حافة الشريط. ولا يحدث أثناء العرض أو اللعب أو غيابك."));
        page.Row(Lang.T("Due after", "تُطلب بعد"), SettingsPage.Choice(["07:00", "08:00", "09:00", "10:00"], rule.DueAfter, v => Rule(r => r.DueAfter = v), Clock),
            Lang.T("The first nudge comes a few minutes after you sit down, from this time.", "يأتي أول تذكير بعد دقائق من جلوسك، ابتداءً من هذا الوقت."));
        page.Row(Lang.T("Work days", "أيام العمل"), SettingsPage.Choice(["sun", "mon", "all"], DaysKey(rule.WorkDays), v => Rule(r => r.WorkDays = Days(v)),
            v => v switch { "sun" => Lang.T("Sun–Thu", "الأحد–الخميس"), "mon" => Lang.T("Mon–Fri", "الإثنين–الجمعة"), _ => Lang.T("Every day", "كل يوم") }));
        page.Row(Lang.T("Work ends", "ينتهي العمل"), SettingsPage.Choice(["15:00", "16:00", "17:00", "18:00"], rule.WorkEnds, v => Rule(r => r.WorkEnds = v), Clock),
            Lang.T("No morning nudges after this.", "لا تذكيرات صباحية بعد هذا الوقت."));
        page.Row(Lang.T("Ask again after", "اسأل مجددًا بعد"), SettingsPage.Choice(["30", "60", "90"], rule.RepeatMinutes.ToString(System.Globalization.CultureInfo.InvariantCulture),
                v => Rule(r => r.RepeatMinutes = int.Parse(v, System.Globalization.CultureInfo.InvariantCulture)), v => Lang.T(v + " min", v + " د")),
            Lang.T("Minutes you are actually at the PC; time away doesn't count.", "دقائق وجودك الفعلي على الحاسوب؛ لا يُحتسب وقت الغياب."));
        page.Toggle(Lang.T("Close the day", "أغلق اليوم"), rule.CloseTheDay, on => Rule(r => r.CloseTheDay = on),
            Lang.T("45 minutes before work ends: tick what you did and add the evening part of the log.", "قبل نهاية العمل بـ٤٥ دقيقة: أشّر على ما أنجزته وأضف الجزء المسائي من السجل."));
        page.Row(Lang.T("Quiet hours", "ساعات الهدوء"), SettingsPage.Choice(["off", "22-07", "21-08"], rule.QuietFrom is null ? "off" : rule.QuietFrom[..2] + "-" + (rule.QuietTo ?? "07")[..2],
            v => Rule(r =>
            {
                if (v == "off") { r.QuietFrom = null; r.QuietTo = null; }
                else { r.QuietFrom = v[..2] + ":00"; r.QuietTo = v[3..] + ":00"; }
            }),
            v => v == "off" ? Lang.T("Off", "إيقاف") : TimeText.Short(int.Parse(v[..2], System.Globalization.CultureInfo.InvariantCulture) * 60) + "–" + TimeText.Short(int.Parse(v[3..], System.Globalization.CultureInfo.InvariantCulture) * 60)));
    }

    private static string Clock(string hhmm) => TimeText.Short(NudgeRule.Minutes(hhmm, 0));

    private static string DaysKey(List<DayOfWeek> days) =>
        days.Count == 7 ? "all" : days.Contains(DayOfWeek.Sunday) && !days.Contains(DayOfWeek.Friday) ? "sun" : "mon";

    private static List<DayOfWeek> Days(string key) => key switch
    {
        "all" => [.. Enum.GetValues<DayOfWeek>()],
        "mon" => [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday],
        _ => [DayOfWeek.Sunday, DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday],
    };
}
