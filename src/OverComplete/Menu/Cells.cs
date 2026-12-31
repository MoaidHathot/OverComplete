using System.Globalization;
using System.Text;

namespace OverComplete.Menu;

// Layout is measured in terminal cells. Never let a tooltip, script, filename
// or imported spec supply escape sequences to the terminal.
internal static class Cells
{
    // Paths and names can contain consecutive spaces. Preserve them, but never
    // allow embedded terminal control sequences (including in native labels).
    public static string Label(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        var text = new StringBuilder(Math.Min(value.Length, 4096));
        foreach (var rune in value.EnumerateRunes())
        {
            if (text.Length + rune.Utf16SequenceLength > 4096) break;
            if (Rune.IsControl(rune) || rune.Value is 0x2028 or 0x2029) text.Append(' ');
            else if (Rune.GetUnicodeCategory(rune) != UnicodeCategory.Format || rune.Value == 0x200D) text.Append(rune);
        }
        return text.ToString();
    }

    public static string FitEnd(string value, int columns)
    {
        if (columns < 2 || Width(value) <= columns) return Fit(value, columns);
        var offsets = StringInfo.ParseCombiningCharacters(value);
        int used = 1, start = value.Length;
        for (int i = offsets.Length - 1; i >= 0; i--)
        {
            int cells = Columns(value.AsSpan(offsets[i], start - offsets[i]));
            if (used + cells > columns) break;
            start = offsets[i];
            used += cells;
        }
        return "…" + value[start..] + new string(' ', columns - used);
    }

    // Prefer whole components: src/…/Service.csproj instead of …rce/Service.csproj.
    // If even the leaf is too wide, keep its distinctive end and extension.
    public static string FitPath(string value, int columns)
    {
        if (Width(value) <= columns) return Fit(value, columns);
        int start = value.AsSpan().TrimEnd("/\\").LastIndexOfAny('/', '\\');
        if (start < 0) return FitEnd(value, columns);
        if (Width(value.AsSpan(start + 1)) == columns) return value[(start + 1)..];
        if (Width(value.AsSpan(start)) >= columns) return FitEnd(value, columns);
        int room = columns - 1 - Width(value.AsSpan(start));
        while (start > 0)
        {
            int prior = value.AsSpan(0, start).LastIndexOfAny('/', '\\');
            if (prior < 0) break;
            int size = Width(value.AsSpan(prior, start - prior));
            if (size > room) break;
            room -= size;
            start = prior;
        }
        int prefix = value.AsSpan(0, start).IndexOfAny('/', '\\') + 1;
        if (Width(value.AsSpan(0, prefix)) > room) prefix = 0;
        return Fit(value[..prefix] + "…" + value[start..], columns);
    }

    // No word-based ellipsis here: a single filename can be much longer than
    // the available width. Preserve every grapheme, including path separators.
    public static IEnumerable<string> Split(string text, int columns, bool path = false)
    {
        if (columns < 2) throw new ArgumentOutOfRangeException(nameof(columns));
        int start = 0, used = 0, boundary = 0;
        for (int pos = 0; pos < text.Length;)
        {
            int count = StringInfo.GetNextTextElementLength(text.AsSpan(pos));
            int cells = Columns(text.AsSpan(pos, count));
            if (used + cells > columns)
            {
                int end = boundary > start ? boundary : pos;
                yield return text[start..end];
                start = pos = end;
                used = 0;
                continue;
            }
            if (path && text[pos] is '/' or '\\') boundary = pos + count;
            pos += count;
            used += cells;
        }
        if (start < text.Length) yield return text[start..];
    }

    internal static string Clean(string? value, int limit = 768)
    {
        if (string.IsNullOrEmpty(value)) return "";
        var text = new StringBuilder(Math.Min(value.Length, limit));
        bool space = false;
        foreach (var rune in value.EnumerateRunes())
        {
            if (Rune.IsWhiteSpace(rune) || Rune.IsControl(rune)) { space = text.Length != 0; continue; }
            if (Rune.GetUnicodeCategory(rune) == UnicodeCategory.Format && rune.Value != 0x200D) continue;
            if (text.Length + (space ? 1 : 0) + rune.Utf16SequenceLength > limit) break;
            if (space) text.Append(' ');
            space = false;
            text.Append(rune);
        }
        return text.ToString();
    }

    private static int Columns(ReadOnlySpan<char> element)
    {
        Rune.DecodeFromUtf16(element, out var rune, out _);
        if (Rune.GetUnicodeCategory(rune) is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark or UnicodeCategory.Format) return 0;
        return rune.Value is >= 0x1100 and <= 0x115f or >= 0x2e80 and <= 0xa4cf or >= 0xac00 and <= 0xd7a3
            or >= 0xf900 and <= 0xfaff or >= 0xfe10 and <= 0xfe6f or >= 0xff01 and <= 0xff60 or >= 0xffe0 and <= 0xffe6
            or >= 0x1f300 and <= 0x1faff or >= 0x20000 and <= 0x3fffd || element.Contains('\uFE0F') ? 2 : 1;
    }

    public static int Width(ReadOnlySpan<char> text)
    {
        int width = 0;
        while (!text.IsEmpty)
        {
            int count = StringInfo.GetNextTextElementLength(text);
            width += Columns(text[..count]);
            text = text[count..];
        }
        return width;
    }

    public static string Fit(string value, int columns)
    {
        if (columns <= 0) return "";
        int width = Width(value);
        if (width <= columns) return value + new string(' ', columns - width);
        int pos = 0, used = 0;
        while (pos < value.Length)
        {
            int count = StringInfo.GetNextTextElementLength(value.AsSpan(pos));
            int size = Columns(value.AsSpan(pos, count));
            if (used + size >= columns) break;
            pos += count;
            used += size;
        }
        return value[..pos] + "…" + new string(' ', columns - used - 1);
    }

    public static IEnumerable<string> Wrap(string text, int width, int rows)
    {
        string current = "";
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (current != "" && Width(current) + Width(word) + 1 > width && rows > 1)
            {
                yield return Fit(current, width);
                rows--;
                current = "";
            }
            current = current.Length == 0 ? word : current + " " + word;
        }
        if (rows > 0 && current.Length > 0) yield return Fit(current, width);
    }
}
