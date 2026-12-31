using static OverComplete.Menu.Theme;
using static OverComplete.Menu.Paint;

namespace OverComplete.Menu;

internal sealed class Renderer(Appearance appearance, bool media, bool sixel = false, bool showcase = false)
{
    private readonly Theme _t = appearance.Theme;
    internal Appearance Look => appearance;
    internal bool Media => media;
    internal int MaxScroll { get; private set; }
    private readonly Artwork _art = new(appearance.Theme, sixel, showcase);
    private readonly ListViewport _viewport = new();
    private bool Clean => appearance.Style == MenuStyle.Clean;
    private bool Neon => appearance.Style == MenuStyle.Neon;
    private bool Minimal => appearance.Style == MenuStyle.Minimal;
    private bool Compact => appearance.Style == MenuStyle.Compact;
    private bool Dense => Compact || appearance.Density == MenuDensity.Compact;
    internal Task? Pending => _art.Pending;
    internal Sixel? Graphic => _art.Graphic;
    internal int PreferredWidth => Clean ? 94 : Compact ? 78 : Minimal ? 86 : 104;
    internal int PreferredHeight => Dense ? 11 : 15;

    public Renderer(Theme theme, bool media, bool sixel = false) : this(new Appearance(theme, MenuStyle.Luxe, IconSet.Unicode, MenuDensity.Comfortable), media, sixel) { }

    private string Frame => (Minimal ? FrameStyle.None : _t.Border ?? (Neon ? FrameStyle.Heavy : Compact ? FrameStyle.Square : FrameStyle.Rounded)) switch
    {
        FrameStyle.Rounded => "╭╮╰╯─│", FrameStyle.Heavy => "┏┓┗┛━┃", FrameStyle.Square => "┌┐└┘─│",
        FrameStyle.Double => "╔╗╚╝═║", _ => ""
    };

    public string[] Draw(Result result, int selected, int width, int maxRows, string toggle, bool loading, int inspect = -1)
    {
        _art.BeginFrame();
        if (width < 28 || maxRows < 5 || result.Items.Length == 0) return [];
        var item = result.Items[selected];
        if (inspect >= 0) return Inspection(item, width, maxRows, inspect);
        if (Clean) return Grouped(result, selected, width, maxRows);
        string frame = Frame;
        int edge = frame.Length == 0 ? 0 : 1;
        int inside = width - 2 * edge;
        int available = Math.Min(maxRows, PreferredHeight) - 2 * edge - 2;
        bool wide = !Compact && !Minimal && inside >= 70 && available >= 6;
        bool single = wide && result.Items.Length == 1;
        bool visual = media && (item.Image != null || showcase && _t.Art != Scene.None && !Presentation.IsPath(item));
        bool paths = result.Items.Any(Presentation.IsPath);
        bool stacked = wide && result.Items.Length is >= 2 and <= 4 && available >= 2 * result.Items.Length && !Dense;
        int block = !stacked ? 1 : result.Items.Length <= 3 && available >= 3 * result.Items.Length - 1 ? 3 : 2;
        int needed = stacked ? block * (result.Items.Length - 1) + 2 : result.Items.Length;
        int minimum = wide ? 6 : 1;
        if (wide && !Dense && (paths || showcase && result.Items.Length > 2)) minimum = 8;
        int cardHeight = item.Image != null && media ? 7 : paths ? 6 : visual ? 5 : 4;
        int insetRows = wide ? 0 : PathRows(result, inside, available);
        int body = Math.Min(available - insetRows, single ? cardHeight : Math.Max(minimum, needed));
        int list = wide ? (inside - 1) * (single ? 59 : paths ? 52 : 44) / 100 : inside;
        string[]? picture = single && visual ? _art.Paint(item.Image, edge + list + 1, edge + 1, inside - list - 1, body) : null;
        if (single && picture == null) list = inside;
        int right = inside - list - 1;
        int first = _viewport.Start(selected, result.Items.Length, body);
        var rows = new List<string>(body + 4);
        int leftEdge = Neon ? _t.Accent : Mix(_t.Stroke, _t.Accent, .28);
        int rightEdge = Neon ? _t.Highlight : Mix(_t.Stroke, _t.Highlight, .28);
        void Line(string content) => rows.Add(edge == 0 ? content + Reset :
            Bg(_t.Panel) + Fg(leftEdge) + frame[5] + content + Bg(_t.Panel) + Fg(rightEdge) + frame[5] + Reset);
        if (edge > 0) rows.Add(Spectrum(frame[0] + new string(frame[4], inside) + frame[1], _t.Rail, _t.Panel) + Reset);
        Line(Header(result, selected, inside, loading));

        var leftText = single ? Information(item, list, body, _t.Panel, false) : null;
        var info = wide && !single ? Details(item, right, body, edge + list + 1, edge + 1, visual, stacked) : null;
        for (int y = 0; y < body; y++)
        {
            int index = first + y / block;
            string row;
            if (leftText != null) row = leftText[y];
            else if (index >= result.Items.Length || y % block == 2) row = Pad(list, _t.Panel);
            else row = Entry(result.Items[index], index, selected == index, list, result.Filter, !wide, y % block == 1);

            if (right > 0)
            {
                row += Track(first, result.Items.Length, body, y) + Bg(_t.Details) + (picture?[y] ?? info![y]);
            }
            Line(row);
        }
        foreach (string part in PathStrip(item, inside, insetRows)) Line(part);
        Line(Footer(inside, toggle));
        if (edge > 0)
        {
            var stops = _t.Rail.Select(c => Mix(_t.Stroke, c, Neon ? .85 : .32)).ToArray();
            rows.Add(Spectrum(frame[2] + new string(frame[4], inside) + frame[3], stops, _t.Panel) + Reset);
        }
        return rows.ToArray();
    }

    private string Header(Result result, int selected, int width, bool loading)
    {
        int bg = Minimal ? _t.Panel : _t.Surface;
        var counter = Neon ? $" {selected + 1:00}/{result.Items.Length:00} " : $" {selected + 1} / {result.Items.Length} ";
        string name = Minimal ? "" : Neon ? " // OVERCOMPLETE" : width >= 50 && !Compact ? " ◆ OverComplete" : " ◆";
        if (name.Length + counter.Length > width - 7) name = " ◆";
        string command = (name.Length > 4 ? "  /  " : "  ") + Cells.Clean(result.Context) + (loading ? " …" : "");
        return Spectrum(name, _t.Rail, bg, true) + Run(Cells.Fit(command, width - name.Length - counter.Length - 1), _t.Text, bg, true) +
            Run(counter, _t.Highlight, _t.Panel, true) + Pad(1, bg);
    }

    private string Footer(int width, string toggle)
    {
        int bg = Minimal ? _t.Panel : _t.Surface;
        toggle = Cells.Clean(toggle);
        string footer = Pad(1, bg);
        int used = 1;
        void Key(string key, string label, int color)
        {
            int cost = Cells.Width(key) + label.Length + 4;
            if (used + cost > width) return;
            string pill = Minimal ? Run(" " + key + " ", color, bg, true) :
                Run(" " + key + " ", color, Mix(bg, color, Neon ? .22 : .13), true);
            footer += pill + Run(" " + label + " ", _t.Muted, bg);
            used += cost;
        }
        if (width >= 28) Key("↑↓", width >= 58 ? "navigate" : "", _t.Secondary);
        Key("Tab", width >= 36 ? "insert" : "", _t.Accent);
        Key("Esc", width >= 42 ? "close" : "", _t.Text);
        Key("F1", width >= 55 ? "details" : "", _t.Gold);
        int gap = width - used - Cells.Width(toggle) - 10;
        if (gap > 0 && toggle.Length > 0)
        {
            footer += Pad(gap, bg);
            used += gap;
            Key(toggle, "pause", _t.Highlight);
        }
        return footer + Pad(width - used, bg);
    }

    private string Track(int first, int total, int body, int row)
    {
        int size = Math.Max(1, body * body / total);
        int offset = total <= body ? -1 : row - (int)Math.Round(first * (body - size) / (double)(total - body));
        bool thumb = offset >= 0 && offset < size;
        return Bg(_t.Panel) + Fg(thumb ? _t.Accent : _t.Stroke) + (thumb ? "┃" : "│");
    }

    private string Entry(CompletionItem item, int index, bool active, int width, string filter, bool inline, bool caption)
    {
        var (icon, tint) = _t.Mark(item, Minimal ? IconSet.Minimal : appearance.Icons);
        var marker = active ? _t.Indicator ?? (Neon ? "❯" : "▌") : " ";
        string lead = Minimal ? marker + " " : Neon ? $"{marker} {index + 1:00} {icon} " : $"{marker} {icon}  ";
        if (caption) lead = marker + new string(' ', lead.Length - 1);
        int space = width - lead.Length - 1;
        string label = caption ? Cells.Clean(item.Description) : Cells.Label(item.Label);
        string tag = Cells.Clean(inline ? item.Description : item.Tag);
        int tagWidth = !caption && inline && width >= 38 && !Presentation.IsPath(item) ? width / 2 :
            !caption && !inline && tag.Length != 0 && Cells.Width(tag) + Cells.Width(label) < space - 1 ? Cells.Width(tag) : 0;
        string suffix = tagWidth == 0 ? " " : Cells.Fit(tag, tagWidth) + " ";
        string text = lead + (caption ? Cells.Fit(label, space - tagWidth) : ShortLabel(item, space - tagWidth)) + suffix;
        int[] backgrounds = !active || Minimal ? [_t.Panel] : Neon ? [_t.Accent, _t.Secondary] : _t.Selection;
        int main = caption ? _t.Muted : _t.Text;
        return Row(text, backgrounds, main, tint, _t.Muted, caption ? "" : filter, active && !caption, lead.Length, suffix.Length);
    }

    private string[] Details(CompletionItem item, int width, int rows, int x, int y, bool visual, bool stacked)
    {
        int textRows = item.Image != null ? 3 : item.Example.Length != 0 && !stacked && rows >= 9 ? 5 : 4;
        int artRows = visual && rows >= 6 ? Math.Min(rows - 2, Math.Max(3, rows - textRows)) : 0;
        string[] image = artRows == 0 ? [] : _art.Paint(item.Image, x, y, width, artRows) ?? [];
        var info = Information(item, width, rows - image.Length, _t.Details, stacked);
        return [.. image, .. info];
    }

    private string[] Information(CompletionItem item, int width, int rows, int bg, bool stacked)
    {
        var lines = new List<string>(rows);
        int n = width - 4;
        void Add(string text, int color, bool bold = false) => lines.Add(Run("  " + Cells.Fit(text, n) + "  ", color, bg, bold));
        string type = item.Dangerous ? "!  REVIEW  /  " + item.Kind.ToString().ToUpperInvariant() : item.Kind.ToString().ToUpperInvariant();
        string detail = Cells.Clean(item.Kind == CompletionKind.File && _art.Dimensions != null ? _art.Dimensions + " · " + item.Detail : item.Detail);
        string description = Cells.Clean(item.Description);
        string example = Cells.Clean(item.Example);
        int tint = item.Dangerous ? _t.Warning : _t.Highlight;
        bool path = Presentation.IsPath(item);
        if (rows >= 3) Add(type + (detail.Length == 0 || path ? "" : "  ·  " + detail), tint, true);
        var label = Presentation.FullLabel(item);
        var wrapped = Cells.Split(label, n, path).ToArray();
        int budget = Math.Max(1, rows - lines.Count - 1);
        if (path && wrapped.Length > budget) wrapped = Cells.Split(label, n).ToArray();
        if (wrapped.Length > budget) Add(Cells.FitEnd(label, n), _t.Text, true);
        else foreach (var part in wrapped) Add(part, _t.Text, true);
        if (path && detail.Length > 0 && lines.Count < rows)
        {
            foreach (var part in Cells.Wrap(detail, n, Math.Max(1, rows - lines.Count - 1))) Add(part, _t.Secondary);
        }
        int room = rows - lines.Count;
        if (example.Length > 0 && (room >= 2 || stacked)) room -= Math.Min(Cells.Width(example) + 2 > n ? 2 : 1, Math.Max(1, room - 1));
        if (room > 0)
            foreach (string part in Cells.Wrap(description, n, room)) Add(part, _t.Muted);
        if (example.Length > 0 && lines.Count < rows)
        {
            if (lines.Count + 2 < rows) Add("", _t.Text);
            foreach (string part in Cells.Wrap("› " + example, n, rows - lines.Count)) Add(part, _t.Accent);
        }
        while (lines.Count < rows) lines.Add(Pad(width, bg));
        return lines.ToArray();
    }

    private static string ShortLabel(CompletionItem item, int width) => Presentation.IsPath(item)
        ? Cells.FitPath(Cells.Label(item.Label), width) : Cells.Fit(Cells.Label(item.Label), width);

    private static int PathRows(Result result, int width, int available)
    {
        if (available < 3) return 0;
        int longest = result.Items.Where(Presentation.IsPath).Select(i => Cells.Width(Presentation.FullLabel(i))).DefaultIfEmpty().Max();
        return longest == 0 ? 0 : Math.Min(Math.Min(4, available - 1), 1 + (longest + width - 5) / (width - 4));
    }

    private IEnumerable<string> PathStrip(CompletionItem item, int width, int height)
    {
        if (height <= 0) yield break;
        int n = width - 4;
        var path = Presentation.FullLabel(item);
        var lines = Cells.Split(path, n, Presentation.IsPath(item)).ToArray();
        if (lines.Length > height) lines = Cells.Split(path, n).ToArray();
        int count = lines.Length <= height ? lines.Length : 1;
        for (int i = 0; i < height; i++)
        {
            string part = i < count ? lines.Length <= height ? lines[i] : Cells.FitEnd(path, n) :
                i == count ? Cells.Clean(item.Detail.Length > 0 ? item.Detail : item.Description) : "";
            yield return Run("  " + Cells.Fit(part, n) + "  ", i < count ? _t.Text : _t.Muted, _t.Details);
        }
    }

    private string[] Inspection(CompletionItem item, int width, int maxRows, int offset)
    {
        var content = new List<string>();
        content.AddRange(Cells.Split(Presentation.FullLabel(item), width - 4, Presentation.IsPath(item)));
        foreach (var field in new[] { Cells.Clean(item.Detail), Cells.Clean(item.Description), Cells.Clean(item.Example) })
            content.AddRange(Cells.Split(field, width - 4));
        int lines = maxRows - 2;
        MaxScroll = Math.Max(0, content.Count - lines);
        int first = Math.Clamp(offset, 0, MaxScroll);
        string title = (item.Dangerous ? "  ! REVIEW  /  " : "  ") + item.Kind.ToString().ToUpperInvariant() + "  /  DETAILS";
        var output = new List<string> { Run(Cells.Fit(title, width), item.Dangerous ? _t.Warning : _t.Accent, _t.Panel, true) + Reset };
        foreach (string part in content.Skip(first).Take(lines)) output.Add(Run("  " + Cells.Fit(part, width - 4) + "  ", _t.Text, _t.Panel) + Reset);
        output.Add(Run(Cells.Fit("  ↑↓ scroll   Esc back   Tab insert", width), _t.Muted, _t.Panel) + Reset);
        return output.ToArray();
    }

    private string[] Grouped(Result result, int selected, int width, int maxRows)
    {
        var items = result.Items;
        int inset = PathRows(result, width, maxRows - 2);
        int available = maxRows - inset - 1;
        int maxEntries = Math.Min(items.Length, available - 1);
        // Keep a fixed budget for category lines across every page, so the
        // footer stays still when a different group enters the viewport.
        string[] groups = items.Select(Presentation.Category).ToArray();
        int groupCount = Math.Min(Math.Max(1, available / 2), groups.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        int page = Math.Min(maxEntries, available - groupCount);
        int first = _viewport.Start(selected, items.Length, page);
        int column = Math.Clamp(items.Max(i => Cells.Width(Cells.Label(i.Label))), 10, width / 2 - 3);
        bool paths = items.All(Presentation.IsPath);
        if (paths) column = width - 7;
        var output = new List<string>();
        int heads = 0;
        for (int i = first; i < first + page; i++)
        {
            if (heads < groupCount && (i == first || !string.Equals(groups[i], groups[i - 1], StringComparison.OrdinalIgnoreCase)))
            {
                string title = "  " + Cells.Fit(groups[i].ToUpperInvariant(), width - 7).TrimEnd() + "  ";
                output.Add(Reset + "\x1b[90m" + title + new string('─', width - Cells.Width(title) - 1) + " " + Reset);
                heads++;
            }
            var row = items[i];
            string icon = _t.Mark(row, appearance.Icons).Glyph;
            int room = width - 7 - column;
            string label = ShortLabel(row, column);
            string description = Cells.Fit(Cells.Clean(row.Description), room);
            string suffix = "  " + description;
            if (selected == i)
            {
                int bg = Mix(_t.Panel, _t.Highlight, .17);
                output.Add(Run("  " + icon + "  ", row.Dangerous ? _t.Warning : _t.Highlight, bg) + Run(label, _t.Text, bg, true) + Run(suffix, _t.Text, bg) + Reset);
            }
            else
            {
                output.Add(Reset + "  " + (row.Dangerous ? "\x1b[91m" : "\x1b[90m") + icon + Reset + "  \x1b[1m" + label + Reset + "\x1b[2m" + suffix + Reset);
            }
        }
        while (output.Count < page + groupCount) output.Add(Reset + new string(' ', width));
        foreach (var line in PathStrip(items[selected], width, inset)) output.Add(line + Reset);
        var counter = $" {selected + 1}/{items.Length} ";
        output.Add(Reset + "\x1b[90m" + Cells.Fit(width >= 50 ? "  ↑↓ move   Tab insert   F1 details   Esc close" : "  Tab insert  F1 info", width - counter.Length) + counter + Reset);
        return output.ToArray();
    }
}
