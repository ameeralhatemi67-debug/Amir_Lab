using System.Text.RegularExpressions;

namespace Toolbox.Windows.Editors;

/// <summary>
/// Arabic for the notes and reasons the size reducers write. The Processing layer has no language, so
/// it writes fixed English sentences (some with a number or a system message inside); this table
/// matches each one and gives its Arabic form. A part with no entry is shown as written.
/// </summary>
internal static class ReductionNotes
{
    private const RegexOptions Options = RegexOptions.CultureInvariant | RegexOptions.Singleline;

    /// <summary>Pattern (matched against one part of a note) and its Arabic form; $1 and so on are the captures.</summary>
    internal static readonly (string Pattern, string Arabic)[] Table =
    [
        // FileSizeCopy
        (@"^Already under the limit.*$", "الملف ضمن الحد أصلًا فنُسخ كما هو"),
        (@"^Saved as ZIP.*$", "حُفظ بصيغة ZIP مع بقاء المحتوى كما هو"),
        (@"^The original size was kept$", "بقي الحجم الأصلي"),
        (@"^It was already about as small as this type can be.*$", "هو أصلًا بأصغر ما يمكن لهذا النوع فبقي الحجم الأصلي"),
        (@"^This file can't be made smaller in its own format$", "لا يمكن تصغير هذا الملف بصيغته الأصلية"),
        (@"^Saved as MP4$", "حُفظ بصيغة MP4"),
        (@"^sound kept$", "بقي الصوت"),
        (@"^no sound in the original$", "لا صوت في الأصل"),
        (@"^(\d+) × (\d+) → (\d+) × (\d+) px$", "$1 × $2 ← $3 × $4 بكسل"),
        (@"^Windows can't decode this video here\.?$", "لا يستطيع ويندوز فك ترميز هذا الفيديو هنا"),
        (@"^Windows couldn't encode a video at this size$", "تعذّر على ويندوز ترميز فيديو بهذا الحجم"),
        (@"^Windows couldn't make a smaller copy of this video$", "تعذّر على ويندوز إنشاء نسخة أصغر من هذا الفيديو"),
        (@"^Windows couldn't read or encode this media file here$", "تعذّر على ويندوز قراءة هذا الملف أو ترميزه هنا"),
        (@"^The file couldn't be read or written \((.*)\)$", "تعذّرت قراءة الملف أو كتابته ($1)"),
        (@"^It couldn't be made smaller \((.*)\)$", "تعذّر تصغيره ($1)"),

        // AudioFiles
        (@"^Saved as (M4A|MP3) at (\d+) kbps, the lowest quality allowed$", "حُفظ بصيغة $1 بمعدل $2 كيلوبت/ث وهو أدنى جودة مسموحة"),
        (@"^Saved as (M4A|MP3) at (\d+) kbps$", "حُفظ بصيغة $1 بمعدل $2 كيلوبت/ث"),
        (@"^Windows can't decode this audio here\.?$", "لا يستطيع ويندوز فك ترميز هذا الصوت هنا"),
        (@"^Windows couldn't make a smaller copy of this audio here\.?$", "تعذّر على ويندوز إنشاء نسخة أصغر من هذا الصوت هنا"),
        (@"^Windows can't read how long this audio is here, so it can't be sized\.?$", "لا يستطيع ويندوز قراءة مدة هذا الصوت هنا فلا يمكن ضبط حجمه"),

        // FileReduction
        (@"^This file type can't be reduced in place\.?$", "لا يمكن تصغير هذا النوع بصيغته الأصلية"),
        (@"^The picture couldn't be processed \((.*)\)\.?$", "تعذّرت معالجة الصورة ($1)"),

        // ImageReducer
        (@"^Saved as PNG.*$", "حُفظ بصيغة PNG لأنها أصغر بكثير من BMP"),
        (@"^Saved as JPG: HEIC.*$", "حُفظ بصيغة JPG لأن HEIC لا يمكن كتابته هنا"),
        (@"^Windows can't open this HEIC picture here.*$", "لا يستطيع ويندوز فتح صورة HEIC هذه هنا فلا يمكن تصغيرها. جرّب ZIP بدلًا من ذلك"),
        (@"^The BMP picture could not be read\..*$", "تعذّرت قراءة صورة BMP. قد تكون تالفة أو بصيغة غير مدعومة"),
        (@"^The (?:picture|image) could not be read \((.*)\)\..*$", "تعذّرت قراءة الصورة ($1). قد تكون تالفة أو بصيغة غير مدعومة"),
        (@"^HEIC images cannot be decoded on this computer\.?$", "لا يمكن فك ترميز صور HEIC على هذا الحاسوب"),
        (@"^Quality (\d+), resized to (\d+) × (\d+) px$", "الجودة $1، غُيّر الحجم إلى $2 × $3 بكسل"),
        (@"^Quality (\d+)$", "الجودة $1"),
        (@"^Resized to (\d+) × (\d+) px$", "غُيّر الحجم إلى $1 × $2 بكسل"),
        (@"^Colours reduced a lot$", "خُفّضت الألوان كثيرًا"),
        (@"^Colours reduced$", "خُفّضت الألوان"),
        (@"^Maximum PNG compression$", "أقصى ضغط لـ PNG"),
        (@"^Deflate compression$", "ضغط Deflate"),
        (@"^JPEG inside the TIFF \(quality (\d+)\)$", "ضغط JPEG داخل TIFF (الجودة $1)"),
        (@"^Re-saved with tighter GIF compression$", "أُعيد حفظه بضغط GIF أشد"),
        (@"^Frames compared and trimmed$", "قُورنت الإطارات وقُصّت"),
        (@"^Fewer colours$", "ألوان أقل"),
        (@"^Far fewer colours$", "ألوان أقل بكثير"),
        (@"^Very few colours$", "ألوان قليلة جدًا"),
        (@"^animation kept$", "بقيت الحركة"),
        (@"^this is as small as it gets without ruining the picture$", "هذا أصغر ما يمكن دون إفساد الصورة"),

        // OfficeReducer
        (@"^This file isn't a readable zip-based document.*$", "هذا الملف ليس مستندًا مضغوطًا يمكن قراءته (قد يكون تالفًا أو محميًا بكلمة مرور)"),
        (@"^The file couldn't be read: (.*)$", "تعذّرت قراءة الملف: $1"),
        (@"^The document couldn't be repacked: (.*)$", "تعذّرت إعادة تعبئة المستند: $1"),
        (@"^The document couldn't be repacked\.?$", "تعذّرت إعادة تعبئة المستند"),

        // PdfReducer
        (@"^Signed PDFs are kept unchanged\.?$", "ملفات PDF الموقّعة تبقى دون تغيير"),
        (@"^This PDF can't be opened here.*$", "لا يمكن فتح ملف PDF هذا هنا (قد يكون محميًا بكلمة مرور أو تالفًا)"),
        (@"^The PDF couldn't be rewritten without risking its pages\.?$", "تعذّرت إعادة كتابة PDF دون المخاطرة بصفحاته"),
        (@"^The PDF couldn't be rewritten: (.*)$", "تعذّرت إعادة كتابة PDF: $1"),
    ];

    /// <summary>The note or reason in Arabic, part by part (parts are joined with " · "); a part with no entry stays as written.</summary>
    internal static string Arabic(string note) => string.Join(" · ", note.Split(" · ").Select(Part));

    /// <summary>True when this one part has an Arabic entry.</summary>
    internal static bool HasArabic(string part) => Table.Any(t => Regex.IsMatch(part, t.Pattern, Options));

    private static string Part(string part)
    {
        foreach (var (pattern, arabic) in Table)
        {
            var match = Regex.Match(part, pattern, Options);
            if (match.Success) return match.Result(arabic);
        }
        return part;
    }
}
