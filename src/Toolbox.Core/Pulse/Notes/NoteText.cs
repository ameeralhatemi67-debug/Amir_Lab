using System.Text;

namespace Toolbox.Core.Pulse.Notes;

/// <summary>One line of a note file and the line break that ended it ("\r\n", "\n", "\r" or "" for the last line).</summary>
public readonly record struct NoteLine(string Text, string Ending);

/// <summary>
/// A note file as lines, kept exactly as found: UTF-8 with or without a BOM, each line's own line
/// break, and whether the file ends with one. Writing it back with no edits gives the same bytes.
/// New lines take the file's most common line break.
/// </summary>
public sealed class NoteText
{
    private static readonly UTF8Encoding Strict = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public NoteText(IEnumerable<NoteLine> lines, bool bom, string newline)
    {
        Lines = lines.ToList();
        Bom = bom;
        Newline = newline;
    }

    public List<NoteLine> Lines { get; }

    public bool Bom { get; }

    /// <summary>The line break new lines get.</summary>
    public string Newline { get; }

    public int Count => Lines.Count;

    public string this[int index] => Lines[index].Text;

    /// <summary>The file's lines without their breaks.</summary>
    public IReadOnlyList<string> Texts => Lines.Select(l => l.Text).ToList();

    /// <summary>Reads UTF-8 bytes (BOM or not). Throws <see cref="InvalidDataException"/> for bytes that are not UTF-8.</summary>
    public static NoteText Parse(byte[] bytes)
    {
        bool bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
        string text;
        try { text = Strict.GetString(bytes, bom ? 3 : 0, bytes.Length - (bom ? 3 : 0)); }
        catch (DecoderFallbackException ex) { throw new InvalidDataException("The note is not UTF-8 text.", ex); }
        var lines = new List<NoteLine>();
        int start = 0, crlf = 0, lf = 0, cr = 0;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\r')
            {
                bool pair = i + 1 < text.Length && text[i + 1] == '\n';
                lines.Add(new NoteLine(text[start..i], pair ? "\r\n" : "\r"));
                if (pair) { crlf++; i++; } else cr++;
                start = i + 1;
            }
            else if (c == '\n')
            {
                lines.Add(new NoteLine(text[start..i], "\n"));
                lf++;
                start = i + 1;
            }
        }
        // The text after the last break is the last "line", with no break of its own (empty when the
        // file ends with a break), so writing the lines back gives the same bytes.
        lines.Add(new NoteLine(text[start..], ""));
        string newline = crlf > 0 && crlf >= lf && crlf >= cr ? "\r\n" : cr > lf ? "\r" : "\n";
        return new NoteText(lines, bom, newline);
    }

    /// <summary>A new file's text, written with "\n" line breaks and no BOM.</summary>
    public static NoteText FromLines(IEnumerable<string> lines, string newline = "\n")
    {
        var list = lines.Select(l => new NoteLine(l, newline)).ToList();
        list.Add(new NoteLine("", ""));
        return new NoteText(list, false, newline);
    }

    public byte[] ToBytes()
    {
        var sb = new StringBuilder();
        foreach (var line in Lines) sb.Append(line.Text).Append(line.Ending);
        var body = Strict.GetBytes(sb.ToString());
        if (!Bom) return body;
        var all = new byte[body.Length + 3];
        all[0] = 0xEF; all[1] = 0xBB; all[2] = 0xBF;
        body.CopyTo(all, 3);
        return all;
    }

    /// <summary>A copy with the line operations applied (see <see cref="LineOp"/>).</summary>
    public NoteText Apply(IEnumerable<LineOp> ops)
    {
        var lines = Lines.ToList();
        // From the bottom up, so earlier indexes stay right; at one index, the replace comes before the insert.
        foreach (var group in ops.Select((op, order) => (op, order)).GroupBy(x => x.op.Index).OrderByDescending(g => g.Key))
        {
            foreach (var (op, _) in group.Where(x => x.op.Replace is not null).OrderBy(x => x.order))
            {
                if (op.Index < 0 || op.Index >= lines.Count) throw new ArgumentOutOfRangeException(nameof(ops), "A line edit points past the file.");
                lines[op.Index] = lines[op.Index] with { Text = op.Replace! };
            }
            var inserts = group.Where(x => x.op.Insert is not null).OrderBy(x => x.order).SelectMany(x => x.op.Insert!).ToList();
            if (inserts.Count == 0) continue;
            int at = group.Key;
            if (at < 0 || at > lines.Count) throw new ArgumentOutOfRangeException(nameof(ops), "A line insert points past the file.");
            var add = inserts.Select(t => new NoteLine(t, Newline)).ToList();
            // The file's last "line" is the text after the final break (empty when the file ends with one).
            // Inserting at or after it: the new lines go before it, so the file keeps its ending.
            if (at >= lines.Count)
            {
                at = lines.Count;
                if (lines.Count > 0 && lines[^1].Ending == "")
                {
                    var last = lines[^1];
                    if (last.Text.Length == 0) at = lines.Count - 1; // ends with a break: put them before the empty tail
                    else
                    {
                        lines[^1] = last with { Ending = Newline };
                        add[^1] = add[^1] with { Ending = "" };
                    }
                }
            }
            lines.InsertRange(at, add);
        }
        return new NoteText(lines, Bom, Newline);
    }
}

/// <summary>One change to a file's lines: replace the line at <see cref="Index"/>, or insert lines before it.</summary>
public sealed record LineOp(int Index, string? Replace = null, IReadOnlyList<string>? Insert = null)
{
    public static LineOp Set(int index, string text) => new(index, text);

    public static LineOp Before(int index, params string[] lines) => new(index, null, lines);
}
