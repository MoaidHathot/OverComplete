using System.Text;
using static OverComplete.Menu.Paint;
using static OverComplete.Menu.Theme;

namespace OverComplete.Menu;

// All preview data is local and deterministic. No providers, shell history,
// user repository, or interactive PSReadLine hooks are needed by the studio.
public static class ThemeStudio
{
    private const int Base = 0x0d101a, Card = 0x151927, Muted = 0xa0abc5, White = 0xf7f8fe;
    private static CompletionItem Sample(string label, string description, string tag = "", string detail = "",
        string example = "", CompletionKind kind = CompletionKind.Branch, bool danger = false) =>
        new(label, label, description, kind, "", 0, 0, 0, example, Dangerous: danger, Tag: tag, Detail: detail);

    private static readonly Result[] Examples =
    [
        new("git switch", "", [
            Sample("main", "Ship the new release notes", "current", "Maya  ·  f0b61cd"),
            Sample("develop", "Make log output more readable", "4m ago", "Alex  ·  f2a3c45"),
            Sample("feature/afterparty", "Paint the skyline in the active palette", "12m ago", "Moaid  ·  8e34af2", "git switch feature/afterparty"),
            Sample("feature/live-preview", "Render theme previews in the terminal", "31m ago", "Olivia  ·  50f16eb"),
            Sample("fix/line-wrap", "Clamp long commands to the viewport", "2h ago", "Noah  ·  2c29e0f"),
            Sample("release/0.2", "Update bundled themes", "5h ago", "Maya  ·  f0b61cd"),
            Sample("docs/quickstart", "Add setup instructions", "1d ago", "Alex  ·  e53d821"),
            Sample("perf/warm-cache", "Coalesce provider requests", "2d ago", "Noah  ·  ed918ed"),
            Sample("origin/main", "Update project description", "remote"),
            Sample("origin/develop", "Refine theme studio", "remote"),
            Sample("origin/release", "Prepare distribution", "remote"),
            Sample("--create <name>", "Create a new branch", "-c", kind: CompletionKind.Option)
        ]),
        new("OverShell", "--up", [
            Sample("--upgrade", "Replace the UI while keeping the live session", example: "dnx OverShell -- --upgrade --instance main", kind: CompletionKind.Option),
            Sample("--upgrade-all", "Upgrade all attached interfaces", kind: CompletionKind.Option),
            Sample("--upgrade-host", "Review a session host restart", kind: CompletionKind.Option, danger: true)
        ]),
        new("npm run", "", new[] { "dev", "build", "preview", "lint", "test", "test:watch", "docs", "format", "storybook", "release" }
            .Select((name, i) => Sample(name, new[] { "vite --host localhost", "tsc -b && vite build", "vite preview --port 4173", "eslint src", "vitest run", "vitest", "vitepress dev", "prettier --write src", "storybook dev", "npm publish" }[i],
                detail: "package.json", example: "npm run " + name, kind: CompletionKind.Script, danger: name == "release")).ToArray()),
        new("dnx", "OverSh", [Sample("OverShell", "Programmable terminal and local multiplexer for Windows", "0.18.0", "Moaid Hathot", "dnx OverShell -- --demo", CompletionKind.Package)]),
        new("make", "", [
            Sample("dev", "Start the stack with hot reload", kind: CompletionKind.Script),
            Sample("dev-down", "Stop the stack", kind: CompletionKind.Script),
            Sample("lint", "Run the linters", kind: CompletionKind.Script),
            Sample("test", "Run the unit tests", kind: CompletionKind.Script),
            Sample("test-e2e", "Run end-to-end tests", kind: CompletionKind.Script),
            Sample("deploy", "Deploy to production", kind: CompletionKind.Script),
            Sample("build", "Build the production image", kind: CompletionKind.Script)
        ]),
        new("dotnet run", "src", new[] { "Gateway", "Inventory", "Orders", "Reporting", "Shipping" }
            .Select(n => Sample($@"src\Northwind.Commerce\Services\{n}\Northwind.Commerce.{n}.Api.csproj", "3 project references · 5 packages",
                detail: "net10.0 · Exe · Microsoft.NET.Sdk.Web", kind: CompletionKind.Project)).ToArray())
    ];

    private static readonly string[] Prompts = ["git switch ", "dnx OverShell -- --up", "npm run ", "dnx OverSh", "make ", "dotnet run --project src"];
    private static readonly int[] Initial = [2, 0, 2, 0, 0, 2];

    public static string[] Preview(Appearance appearance, int sample, int width, bool media, string toggle, bool sixel = false)
    {
        var renderer = new Renderer(appearance, media, sixel, showcase: true);
        return Render(renderer, sample, Initial[sample], Math.Clamp(width, 28, renderer.PreferredWidth), renderer.PreferredHeight, toggle);
    }

    private static string[] Render(Renderer renderer, int sample, int selected, int width, int height, string toggle)
    {
        var rows = renderer.Draw(Presentation.Arrange(Examples[sample], renderer.Look.Style), selected, width, height, toggle, false);
        // The cursor is just past the last cell of the menu. Use relative moves
        // so this works both in the studio's inset panel and a standalone preview.
        if (renderer.Graphic is { } image)
            rows[^1] += $"\u001b7\x1b[{width - image.Column}D\x1b[{rows.Length - 1 - image.Row}A{image.Data}\u001b8";
        return rows;
    }

    public static Appearance? Choose(ThemeLibrary library, Appearance current, bool media, string toggle, int sample, bool sixel)
    {
        if (Console.IsInputRedirected || Console.IsOutputRedirected) throw new InvalidOperationException("Use -Preview for non-interactive output.");
        var themes = library.Themes;
        int index = Array.FindIndex(themes, t => t.Name == current.Theme.Name);
        if (index < 0) index = 0;
        int selected = Initial[sample];
        bool ctrlC = Console.TreatControlCAsInput;
        // ConsoleHost can revert to the OEM code page between PSReadLine calls.
        var encoding = Console.OutputEncoding;
        try
        {
            Console.OutputEncoding = new UTF8Encoding(false);
            Console.TreatControlCAsInput = true;
            Console.Write("\x1b[?1049h\x1b[?25l\x1b[2J");
            while (true)
            {
                current = current with { Theme = themes[index] };
                int width = Math.Min(Console.WindowWidth - 1, 138), height = Math.Min(Console.WindowHeight, 29);
                if (width < 34 || height < 10) throw new InvalidOperationException("Theme Studio needs a 35 × 10 terminal or larger.");
                var rows = Draw(themes, current, index, sample, selected, width, height, media, toggle, sixel);
                int left = 1 + (Console.WindowWidth - width) / 2, top = 1 + (Console.WindowHeight - height) / 2;
                var output = new StringBuilder();
                for (int i = 0; i < rows.Length; i++) output.Append($"\x1b[{top + i};{left}H").Append(rows[i]).Append(Reset);
                Console.Write(output.ToString());
                var key = Console.ReadKey(true);
                if (key.KeyChar == 3 || key.Key == ConsoleKey.Escape) return null;
                switch (key.Key)
                {
                    case ConsoleKey.Enter: return current;
                    case ConsoleKey.UpArrow: index = (index + themes.Length - 1) % themes.Length; break;
                    case ConsoleKey.DownArrow: index = (index + 1) % themes.Length; break;
                    case ConsoleKey.PageUp: index = Math.Max(0, index - 8); break;
                    case ConsoleKey.PageDown: index = Math.Min(themes.Length - 1, index + 8); break;
                    case ConsoleKey.Home: index = 0; break;
                    case ConsoleKey.End: index = themes.Length - 1; break;
                    case ConsoleKey.LeftArrow: current = current with { Style = Cycle(current.Style, -1) }; break;
                    case ConsoleKey.RightArrow: current = current with { Style = Cycle(current.Style) }; break;
                    case ConsoleKey.I: current = current with { Icons = Cycle(current.Icons) }; break;
                    case ConsoleKey.D: current = current with { Density = Cycle(current.Density) }; break;
                    case ConsoleKey.Tab: selected = (selected + 1) % Examples[sample].Items.Length; break;
                    case ConsoleKey.Spacebar: sample = (sample + 1) % Examples.Length; selected = Initial[sample]; break;
                }
            }
        }
        finally
        {
            try { Console.Write(Reset + "\x1b[?25h\x1b[?1049l"); }
            finally
            {
                Console.TreatControlCAsInput = ctrlC;
                Console.OutputEncoding = encoding;
            }
        }
    }

    private static T Cycle<T>(T value, int delta = 1) where T : struct, Enum
    {
        var options = Enum.GetValues<T>();
        return options[(Array.IndexOf(options, value) + options.Length + delta) % options.Length];
    }

    internal static string[] Draw(Theme[] themes, Appearance current, int index, int sample, int selected,
        int width, int height, bool media, string toggle, bool sixel = false)
    {
        var t = current.Theme;
        int rail = width >= 104 ? 28 : 0;
        int body = height - 4, available = width - rail;
        var renderer = new Renderer(current, media, sixel, showcase: true);
        int panelWidth = Math.Min(renderer.PreferredWidth, available - 4);
        bool caption = body >= 11;
        var items = Render(renderer, sample, selected, panelWidth, body - (caption ? 4 : 1), toggle);
        int panelTop = Math.Max(1, (body - items.Length) / 2);
        int inset = (available - panelWidth) / 2;
        int first = Math.Clamp(index - body / 2, 0, Math.Max(0, themes.Length - body));
        string Head(string text) => Run(Cells.Fit(text, available), White, Base, true);
        var rows = new List<string> { Spectrum(new string('━', width), t.Rail, Base) };
        string title = width < 63 ? " ◆ Theme Studio" : "  ◆ OverComplete   /   Theme Studio";
        string status = $"{index + 1:00} / {themes.Length:00}  ";
        rows.Add(Spectrum(title, t.Rail, Card, true) + Run(Cells.Fit("", width - status.Length - title.Length), Muted, Card) + Run(status, White, Card));
        for (int y = 0; y < body; y++)
        {
            string side = "";
            if (rail > 0)
            {
                int i = first + y;
                if (i < themes.Length)
                {
                    var option = themes[i];
                    int bg = i == index ? Mix(Card, option.Accent, .25) : Card;
                    side = Run(i == index ? " ▌ " : "   ", option.Accent, bg, true) + Run(Cells.Fit(option.Name, rail - 11), i == index ? White : Muted, bg, i == index) +
                        Spectrum("██████", option.Rail, bg) + Pad(2, bg);
                }
                else side = Pad(rail, Card);
            }
            string row;
            if (y == 0)
            {
                string label = $"  {t.Name}   /   {current.Style}";
                string more = available >= 70 ? $"{current.Icons}   ·   {current.Density}   " : "";
                row = Run(Cells.Fit(label, available - more.Length), t.Accent, Base, true) + Run(more, Muted, Base);
            }
            else if (caption && y == panelTop - 1) row = Head(new string(' ', inset) + "❯ " + Prompts[sample]);
            else if (y >= panelTop && y < panelTop + items.Length) row = Pad(inset, Base) + items[y - panelTop] + Pad(available - inset - panelWidth, Base);
            else if (y == body - 1 && available >= 52)
            {
                const int count = 6;
                row = Run(Cells.Fit($"  {t.Group}  /  {t.Art}", available - count * 4 - 2), Muted, Base);
                foreach (var color in new[] { t.Accent, t.Secondary, t.Highlight, t.Gold, t.Warning, t.Text }) row += Pad(3, color) + Pad(1, Base);
                row += Pad(2, Base);
            }
            else row = Pad(available, Base);
            rows.Add(side + row + Reset);
        }
        rows.Add(Spectrum(new string('─', width), t.Rail, Base));
        string help = width >= 102 ? "  ↑↓ Theme    ←→ Style    I Icons    D Density    Space Sample    Tab Row    Enter Save    Esc Cancel" :
            width >= 66 ? " ↑↓ Theme   ←→ Style   Space Sample   Enter Save   Esc Cancel" : " ↑↓ ←→   Enter Save   Esc Cancel";
        rows.Add(Run(Cells.Fit(help, width), White, Card, true));
        return rows.ToArray();
    }
}
