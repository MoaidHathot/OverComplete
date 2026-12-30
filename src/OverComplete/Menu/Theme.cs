namespace OverComplete.Menu;

public enum MenuStyle { Luxe, Neon, Minimal, Compact }
public enum IconSet { Unicode, Minimal, NerdFont, Brand }
public enum MenuDensity { Comfortable, Compact }
public enum Scene { Skyline, Peaks, Coast, Orbit, None }
public enum FrameStyle { Rounded, Square, Heavy, Double, None }

public sealed record Appearance(Theme Theme, MenuStyle Style, IconSet Icons, MenuDensity Density);

// All RGB values are 0xRRGGBB. Escape sequences are constructed here, never read
// verbatim from theme files. Preserve hue when lifting contrast on a tinted panel.
public sealed record Theme(string Name, string Group, Scene Art, int Panel, int Text, int Muted,
    int Accent, int Secondary, int Highlight, int Gold, int Warning, int Details, int Stroke,
    int[] Rail, int[] Selection, FrameStyle? Border, string? Indicator)
{
    public static Theme Get(string name) => ThemeLibrary.Builtins[name];
    internal bool Light => Luminance(Panel) > 0.45;
    internal int Surface => Mix(Panel, Text, 0.065);
    internal static string Fg(int color) => $"\x1b[38;2;{color >> 16};{(color >> 8) & 255};{color & 255}m";
    internal static string Bg(int color) => $"\x1b[48;2;{color >> 16};{(color >> 8) & 255};{color & 255}m";
    internal static int Mix(int a, int b, double t)
    {
        static int Blend(int x, int y, double t) => (int)Math.Round((x & 255) * (1 - t) + (y & 255) * t);
        return (Blend(a >> 16, b >> 16, t) << 16) | (Blend(a >> 8, b >> 8, t) << 8) | Blend(a, b, t);
    }

    internal static int Gradient(int[] stops, double t)
    {
        if (stops.Length == 1) return stops[0];
        double p = Math.Clamp(t, 0, 1) * (stops.Length - 1);
        int i = Math.Min((int)p, stops.Length - 2);
        return Mix(stops[i], stops[i + 1], p - i);
    }

    private static readonly double[] Linear = Enumerable.Range(0, 256).Select(i => i <= 10 ? i / 3294.6 : Math.Pow((i / 255d + 0.055) / 1.055, 2.4)).ToArray();
    private static double Luminance(int c) => 0.2126 * Linear[c >> 16] + 0.7152 * Linear[(c >> 8) & 255] + 0.0722 * Linear[c & 255];
    internal static double Contrast(int a, int b)
    {
        double x = Luminance(a) + .05, y = Luminance(b) + .05;
        return Math.Max(x, y) / Math.Min(x, y);
    }

    internal static int Legible(int color, int background)
    {
        if (Contrast(color, background) >= 4.5) return color;
        int target = Luminance(background) > 0.179 ? 0 : 0xffffff;
        for (int i = 1; i <= 10; i++)
        {
            var candidate = Mix(color, target, i / 10d);
            if (Contrast(candidate, background) >= 4.5) return candidate;
        }
        return target;
    }

    internal (string Glyph, int Color) Mark(CompletionItem item, IconSet icons)
    {
        if (item.Dangerous) return ("!", Warning);
        var (symbol, nerd, color) = item.Kind switch
        {
            CompletionKind.Tool => ("◆", "\uf120", Highlight), CompletionKind.Command => ("›", "\uf489", Accent),
            CompletionKind.Folder => ("▰", "\uf07b", Gold), CompletionKind.File => ("▪", "\uf15b", Secondary),
            CompletionKind.Script => ("▶", "\uf04b", Accent), CompletionKind.Branch => ("⑂", "\ue725", Secondary),
            CompletionKind.Option => ("⚑", "\uf024", Secondary), CompletionKind.Version => ("@", "\uf02b", Gold),
            CompletionKind.Package => ("◇", "\uf487", Accent), CompletionKind.Project => ("◈", "\uf121", Gold),
            CompletionKind.Container => ("▣", "\uf308", Highlight), CompletionKind.Instance => ("●", "\uf108", Highlight),
            _ => ("·", "\uf111", Highlight)
        };
        if (icons == IconSet.Minimal) return ("·", Muted);
        if (icons == IconSet.Brand)
        {
            var tool = (item.Kind == CompletionKind.Tool ? item.InsertText : item.Source.Split(' ')[0]).ToLowerInvariant();
            return tool switch
            {
                "git" => ("⑂", 0xff785b), "npm" => ("n", 0xff5454), "docker" => ("▣", 0x38b6ff),
                "dotnet" or "dnx" => ("◇", 0xb590ff), "overshell" => ("❯", 0x52edc3),
                "powershell" => ("❯", 0x56b0ff), _ => (symbol, color)
            };
        }
        return (icons == IconSet.NerdFont ? nerd : symbol, color);
    }
}
