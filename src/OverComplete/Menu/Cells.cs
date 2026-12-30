using System.Globalization;
using System.Text;

namespace OverComplete.Menu;

// Layout is measured in terminal cells. Never let a tooltip, script, filename
// or imported spec supply escape sequences to the terminal.
internal static class Cells
{
    internal static string Clean(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        var text = new StringBuilder(Math.Min(value.Length, 768));
        bool space = false;
        foreach (var rune in value.EnumerateRunes())
        {
            if (text.Length >= 768) break;
            if (Rune.IsWhiteSpace(rune) || Rune.IsControl(rune)) { space = text.Length != 0; continue; }
            if (Rune.GetUnicodeCategory(rune) == UnicodeCategory.Format && rune.Value != 0x200D) continue;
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
