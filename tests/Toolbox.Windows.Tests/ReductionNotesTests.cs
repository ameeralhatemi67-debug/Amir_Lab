using System.IO;
using System.Text.RegularExpressions;
using Toolbox.Windows.Editors;

namespace Toolbox.Windows.Tests;

public sealed class ReductionNotesTests
{
    /// <summary>The sentences that carry a number or a system message, as the reducers write them.</summary>
    private static readonly string[] Dynamic =
    [
        "Quality 80",
        "Quality 80, resized to 1200 × 800 px",
        "Resized to 1200 × 800 px",
        "JPEG inside the TIFF (quality 70)",
        "Saved as M4A at 96 kbps",
        "Saved as MP3 at 32 kbps, the lowest quality allowed",
        "1920 × 1080 → 1280 × 720 px",
        "The file couldn't be read: sharing violation",
        "The document couldn't be repacked: bad entry",
        "The PDF couldn't be rewritten: bad xref",
        "The picture couldn't be processed (corrupt header).",
        "The picture could not be read (bad data). It may be damaged or use an unsupported variant.",
        "The file couldn't be read or written (access denied)",
        "It couldn't be made smaller (something odd)",
        "This file can't be made smaller in its own format",
        "Windows can't decode this audio here.",
        "Windows couldn't make a smaller copy of this audio here.",
        "Windows couldn't encode a video at this size",
        "Windows couldn't make a smaller copy of this video",
        "Windows couldn't read or encode this media file here",
    ];

    [Fact]
    public void Every_fixed_reason_in_the_reducers_has_an_Arabic_entry()
    {
        var found = FixedReasons().Distinct().ToList();
        Assert.True(found.Count >= 20, $"expected to find the reducers' sentences, found {found.Count}");
        var missing = found.Where(s => s.Split(" · ").Any(part => !ReductionNotes.HasArabic(part))).ToList();
        Assert.True(missing.Count == 0, "No Arabic entry for: " + string.Join(" | ", missing));
    }

    [Fact]
    public void Sentences_with_numbers_and_messages_are_translated_with_their_details()
    {
        foreach (var text in Dynamic)
            Assert.True(ReductionNotes.HasArabic(text), "No Arabic entry for: " + text);
        Assert.Equal("الجودة 80، غُيّر الحجم إلى 1200 × 800 بكسل", ReductionNotes.Arabic("Quality 80, resized to 1200 × 800 px"));
        Assert.Equal("حُفظ بصيغة M4A بمعدل 96 كيلوبت/ث · بقي الصوت", ReductionNotes.Arabic("Saved as M4A at 96 kbps · sound kept"));
    }

    [Fact]
    public void A_sentence_with_no_entry_is_shown_as_written()
        => Assert.Equal("Something new", ReductionNotes.Arabic("Something new"));

    /// <summary>Reads the reducers' source and returns every fixed (no placeholders) reason or note they write.</summary>
    private static IEnumerable<string> FixedReasons()
    {
        var root = AppContext.BaseDirectory;
        while (root is not null && !File.Exists(Path.Combine(root, "FileToolbox.sln"))) root = Path.GetDirectoryName(root);
        Assert.NotNull(root);
        var files = new[]
        {
            "src/Toolbox.Processing/Files/OfficeReducer.cs", "src/Toolbox.Processing/Files/PdfReducer.cs",
            "src/Toolbox.Processing/Files/ImageReducer.cs", "src/Toolbox.Processing/Files/FileReduction.cs",
            "src/Toolbox.Windows/Editors/FileSizeCopy.cs", "src/Toolbox.Windows/Editors/AudioFiles.cs",
        };
        var call = new Regex("""(?:ReductionResult\.None|notes\.Add|AudioException|ProcessingException)\(\s*"((?:[^"\\]|\\.)*)"|\.Offer\([^;]*?,\s*"((?:[^"\\]|\\.)*)"\)|\(\d+,\s*\d+,\s*"((?:[^"\\]|\\.)*)"\)""");
        foreach (var file in files)
        {
            foreach (Match m in call.Matches(File.ReadAllText(Path.Combine(root!, file))))
            {
                var text = m.Groups.Cast<Group>().Skip(1).First(g => g.Success).Value.Replace("\\'", "'");
                if (!text.Contains('{')) yield return text;
            }
        }
    }
}
