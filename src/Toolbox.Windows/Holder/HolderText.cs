using System.Globalization;
using Toolbox.Core.Holder;
using Toolbox.Windows.Theme;

namespace Toolbox.Windows.Holder;

/// <summary>The short sentences of the Holder's extras, in the app's language.</summary>
internal static class HolderText
{
    public static string TagName(string key) => key switch
    {
        "red" => Lang.T("Red", "أحمر"),
        "orange" => Lang.T("Orange", "برتقالي"),
        "yellow" => Lang.T("Yellow", "أصفر"),
        "green" => Lang.T("Green", "أخضر"),
        "blue" => Lang.T("Blue", "أزرق"),
        "purple" => Lang.T("Purple", "بنفسجي"),
        _ => key,
    };

    /// <summary>The words on a row's date chip: "Expires in 12 days", "Expires today", "Expired 3 days ago", "Valid to 12 Mar 2027".</summary>
    public static string ExpiryChip(ExpiryInfo info, DateOnly date)
    {
        int d = info.Days;
        return info.State switch
        {
            ExpiryState.Past => d == -1
                ? Lang.T("Expired yesterday", "انتهى أمس")
                : Lang.T($"Expired {-d} days ago", $"انتهى قبل {-d} يومًا"),
            ExpiryState.Soon => d == 0
                ? Lang.T("Expires today", "ينتهي اليوم")
                : d == 1
                    ? Lang.T("Expires tomorrow", "ينتهي غدًا")
                    : Lang.T($"Expires in {d} days", $"ينتهي بعد {d} يومًا"),
            _ => Lang.T("Valid to ", "صالح حتى ") + Long(date),
        };
    }

    public static string Long(DateOnly date) => date.ToString("d MMM yyyy", CultureInfo.GetCultureInfo(Lang.IsArabic ? "ar" : "en-GB"));

    /// <summary>The reminder: "Visa approval.pdf expires in 12 days".</summary>
    public static string Reminder(string name, int days) => days switch
    {
        0 => Lang.T($"{name} expires today", $"{name} ينتهي اليوم"),
        1 => Lang.T($"{name} expires tomorrow", $"{name} ينتهي غدًا"),
        _ => Lang.T($"{name} expires in {days} days", $"{name} ينتهي بعد {days} يومًا"),
    };

    /// <summary>"Kept 3 files in Travel · London".</summary>
    public static string Kept(int added, string setName) => added switch
    {
        0 => Lang.T($"Already in {setName}", $"موجود بالفعل في {setName}"),
        1 => Lang.T($"Kept 1 file in {setName}", $"حُفظ ملف واحد في {setName}"),
        _ => Lang.T($"Kept {added} files in {setName}", $"حُفظت {added} ملفات في {setName}"),
    };
}
