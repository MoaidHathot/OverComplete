using System.Globalization;
using System.Text;
using static OverComplete.Menu.Theme;

namespace OverComplete.Menu;

// Format complete, cell-measured runs. Layout code measures plain strings only;
// control sequences are introduced at this last stage.
internal static class Paint
{
    public const string Reset = "\x1b[0m";
    public static string Run(string text, int foreground, int background, bool bold = false) =>
        Bg(background) + Fg(Legible(foreground, background)) + (bold ? "\x1b[1m" + text + "\x1b[22m" : text);
    public static string Pad(int cells, int background) => Bg(background) + new string(' ', cells);

    public static string Spectrum(string text, int[] colors, int bg, bool bold = false)
    {
        var sb = new StringBuilder(Bg(bg));
        if (bold) sb.Append("\x1b[1m");
        int last = -1;
        for (int i = 0; i < text.Length; i++)
        {
            int color = Gradient(colors, Math.Round(24d * i / Math.Max(1, text.Length - 1)) / 24);
            if (color != last) sb.Append(Fg(bold ? Legible(color, bg) : color));
            last = color;
            sb.Append(text[i]);
        }
        if (bold) sb.Append("\x1b[22m");
        return sb.ToString();
    }

    public static string Row(string text, int[] backgrounds, int fg, int emphasis, int muted, string filter, bool bold, int markerEnd, int tail)
    {
        int match = filter.Length == 0 ? -1 : text.IndexOf(filter, markerEnd, StringComparison.OrdinalIgnoreCase);
        int args = text.IndexOf(" <", markerEnd, StringComparison.Ordinal);
        int previousBg = -1, previousFg = -1;
        var sb = new StringBuilder();
        if (bold) sb.Append("\x1b[1m");
        for (int i = 0; i < text.Length;)
        {
            int bg = backgrounds.Length == 1 ? backgrounds[0] : Gradient(backgrounds, i / (double)Math.Max(1, text.Length - 1));
            if (bg != previousBg) sb.Append(Bg(bg));
            previousBg = bg;
            bool hit = match >= 0 && i >= match && i < match + filter.Length;
            int color = i < markerEnd || hit ? emphasis : (args >= 0 && i >= args || i >= text.Length - tail) ? muted : fg;
            color = Legible(color, bg);
            if (color != previousFg) sb.Append(Fg(color));
            previousFg = color;
            int span = StringInfo.GetNextTextElementLength(text.AsSpan(i));
            sb.Append(text, i, span);
            i += span;
        }
        if (bold) sb.Append("\x1b[22m");
        return sb.ToString();
    }
}
