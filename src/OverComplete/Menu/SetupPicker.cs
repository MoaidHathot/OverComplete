using System.Text;
using static OverComplete.Menu.Paint;
using static OverComplete.Menu.Theme;

namespace OverComplete.Menu;

public sealed record ToolPlan(string Name, string Source, string Action, int Uses, string? Executable, string? Stamp, bool Modified)
{
    public bool CanApply => Action is "Download" or "Generate" or "Connect" or "Refresh";
}

// Explicit setup command, not a hook on the prompt. Selection is staged until
// Enter; the caller still owns ShouldProcess and the actual writes.
public static class SetupPicker
{
    public static ToolPlan[] Choose(ToolPlan[] tools, Theme theme)
    {
        if (Console.IsInputRedirected || Console.IsOutputRedirected) throw new InvalidOperationException("Use -List or -Accept for non-interactive setup.");
        if (tools.Length == 0) return [];
        var chosen = new HashSet<ToolPlan>(tools.Where(t => t.Action == "Download" && t.Uses > 0).Take(12));
        int cursor = 0;
        string filter = "";
        var encoding = Console.OutputEncoding;
        bool ctrlC = Console.TreatControlCAsInput;
        try
        {
            Console.OutputEncoding = new UTF8Encoding(false);
            Console.TreatControlCAsInput = true;
            Console.Write("\x1b[?1049h\x1b[?25l\x1b[2J");
            while (true)
            {
                var visible = tools.Where(t => t.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)).ToArray();
                int width = Math.Min(Console.WindowWidth - 1, 106), height = Math.Min(Console.WindowHeight, 28);
                if (width < 42 || height < 9) throw new InvalidOperationException("Use -List or enlarge the console to at least 43 × 9.");
                int rows = height - 6;
                cursor = Math.Clamp(cursor, 0, Math.Max(0, visible.Length - 1));
                int start = Math.Clamp(cursor - rows / 2, 0, Math.Max(0, visible.Length - rows));
                var frame = new StringBuilder();
                int y = 1 + (Console.WindowHeight - height) / 2, x = 1 + (Console.WindowWidth - width) / 2;
                void Row(string text, int fg, int bg, bool bold = false) => frame.Append($"\x1b[{y++};{x}H").Append(Run(Cells.Fit(text, width), fg, bg, bold)).Append(Reset);
                Row($" ◆ OverComplete  /  Setup    {chosen.Count} selected", theme.Accent, theme.Details, true);
                Row($"   {visible.Length} tools   ·   Filter: {filter}▏", theme.Text, theme.Panel);
                Row("   Download = Figxit JSON    Generate = run --help    Connect = Carapace on request", theme.Gold, theme.Panel);
                for (int row = 0; row < rows; row++)
                {
                    int i = start + row;
                    if (i >= visible.Length) { Row("", theme.Text, theme.Panel); continue; }
                    var item = visible[i];
                    bool active = cursor == i;
                    string check = chosen.Contains(item) ? "✓" : item.CanApply ? "○" : "·";
                    var action = Cells.Fit(item.Action, 10);
                    var line = $" {(active ? "❯" : " ")} {check}  {Cells.Fit(item.Name, Math.Min(34, width - 28))} {action} {item.Source}";
                    if (item.Uses > 0) line += $"   ×{item.Uses}";
                    Row(line, chosen.Contains(item) ? theme.Accent : item.CanApply ? theme.Text : theme.Muted,
                        active ? theme.Selection[0] : theme.Panel, active);
                }
                Row(visible.Length == 0 ? " No matches" : " " + Cells.Clean(visible[cursor].Executable ?? visible[cursor].Name), theme.Muted, theme.Panel);
                Row($" {chosen.Count(t => t.Action == "Generate")} applications will run --help. Select only trusted tools.", theme.Warning, theme.Panel);
                Row(width < 66 ? " ↑↓   Space toggle   Enter apply   Esc" : " ↑↓ Browse   Space Select   Ctrl+A All safe   Enter Configure   Esc Cancel", theme.Text, theme.Details, true);
                Console.Write(frame.ToString());
                var key = Console.ReadKey(true);
                if (key.KeyChar == 3 || key.Key == ConsoleKey.Escape) return [];
                switch (key.Key)
                {
                    case ConsoleKey.Enter: return tools.Where(chosen.Contains).ToArray();
                    case ConsoleKey.UpArrow: cursor--; break;
                    case ConsoleKey.DownArrow: cursor++; break;
                    case ConsoleKey.PageUp: cursor -= rows; break;
                    case ConsoleKey.PageDown: cursor += rows; break;
                    case ConsoleKey.Spacebar:
                        if (visible.Length > 0 && visible[cursor].CanApply && !chosen.Add(visible[cursor])) chosen.Remove(visible[cursor]);
                        break;
                    case ConsoleKey.A when key.Modifiers.HasFlag(ConsoleModifiers.Control):
                        var safe = visible.Where(t => t.CanApply && t.Action != "Generate").ToArray();
                        if (safe.All(chosen.Contains)) chosen.ExceptWith(safe); else chosen.UnionWith(safe);
                        break;
                    case ConsoleKey.Backspace: if (filter.Length > 0) filter = filter[..^1]; cursor = 0; break;
                    default: if (!char.IsControl(key.KeyChar) && filter.Length < 80) { filter += key.KeyChar; cursor = 0; } break;
                }
            }
        }
        finally
        {
            try { Console.Write(Reset + "\x1b[?25h\x1b[?1049l"); }
            finally { Console.TreatControlCAsInput = ctrlC; Console.OutputEncoding = encoding; }
        }
    }
}
