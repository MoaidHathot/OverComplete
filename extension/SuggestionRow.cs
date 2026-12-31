using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using OverComplete.Menu;
using OverComplete.Wire;
using Path = System.Windows.Shapes.Path;

namespace OverComplete.OverShell;

// A reusable slot. Its optional heading never participates in keyboard indexing.
internal sealed class SuggestionRow : StackPanel
{
    internal const int RowHeight = 33, HeadingHeight = 24;
    private readonly TextBlock _heading = new() { FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 12, 0) };
    private readonly Border _rule = new() { Height = 1, Opacity = .32 };
    private readonly DockPanel _section = new() { Height = HeadingHeight, Margin = new(12, 0, 12, 0) };
    private readonly Border _hit = new() { Height = RowHeight, CornerRadius = new(7), Cursor = Cursors.Hand };
    private readonly Path _glyph = new() { StrokeThickness = 1.55, Width = 17, Height = 17, Stretch = Stretch.Uniform,
        StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
    private readonly TextBlock _label = Label(), _summary = Label(), _tag = Label();
    private readonly ColumnDefinition _nameColumn = new();
    private Brush _normal = Brushes.Transparent, _hover = Brushes.Transparent;
    private int _index;
    private string? _symbol;

    private static TextBlock Label() => new()
    {
        VerticalAlignment = VerticalAlignment.Center, FontSize = 14, TextTrimming = TextTrimming.CharacterEllipsis,
        FontFamily = new FontFamily("Cascadia Mono, Consolas"), Margin = new(6, 0, 6, 0)
    };

    public SuggestionRow(Action<int> choose)
    {
        _section.Children.Add(_heading);
        _section.Children.Add(_rule);
        Children.Add(_section);
        var grid = new Grid { Margin = new(6, 0, 6, 0) };
        grid.ColumnDefinitions.Add(new() { Width = new GridLength(31) });
        grid.ColumnDefinitions.Add(_nameColumn);
        grid.ColumnDefinitions.Add(new());
        grid.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        _tag.FontSize = 11;
        _tag.MaxWidth = 90;
        foreach (var text in new[] { _label, _summary, _tag }) Grid.SetColumn(text, text == _label ? 1 : text == _summary ? 2 : 3);
        grid.Children.Add(_glyph);
        grid.Children.Add(_label);
        grid.Children.Add(_summary);
        grid.Children.Add(_tag);
        _hit.Child = grid;
        _hit.MouseEnter += (_, _) => _hit.Background = _hover;
        _hit.MouseLeave += (_, _) => _hit.Background = _normal;
        _hit.MouseLeftButtonUp += (_, e) => { choose(_index); e.Handled = true; };
        Children.Add(_hit);
    }

    public void Update(Row row, int index, bool heading, double width, FramePalette colors, bool active, bool clean, int labelColumns)
    {
        Visibility = Visibility.Visible;
        _index = index;
        _section.Visibility = heading ? Visibility.Visible : Visibility.Collapsed;
        if (heading)
        {
            _heading.Text = Cells.Fit(row.Group.ToUpperInvariant(), Math.Max(8, (int)(width / 9) - 10)).TrimEnd();
            _heading.Foreground = _rule.Background = colors.Muted;
        }
        bool path = row.Kind is "Project" or "File" or "Folder";
        bool summary = clean && !path;
        _normal = active ? colors.Selected : Brushes.Transparent;
        _hover = active ? colors.Selected : colors.Hover;
        _hit.Background = _hit.IsMouseOver ? _hover : _normal;
        _glyph.Stroke = row.Dangerous ? colors.Warning : active ? colors.Accent : clean ? colors.Muted : SuggestionWindow.Ink(row.Color);
        string symbol = row.Glyph.Length > 0 ? row.Glyph : row.Kind.ToLowerInvariant();
        if (symbol != _symbol)
        {
            _symbol = symbol;
            _glyph.Data = Symbol(symbol);
        }
        _tag.Visibility = !clean && !path && row.Tag.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        _tag.Foreground = colors.Muted;
        _tag.Text = row.Tag;
        _summary.Visibility = summary ? Visibility.Visible : Visibility.Collapsed;
        _summary.Text = summary ? row.Summary : "";
        _summary.Foreground = active ? colors.Text : colors.Muted;
        _nameColumn.Width = summary ? new GridLength(Math.Min(width * .44, labelColumns * 8.7 + 20)) : new GridLength(1, GridUnitType.Star);
        Grid.SetColumnSpan(_label, summary ? 1 : 2);
        _label.FontWeight = active || clean ? FontWeights.SemiBold : FontWeights.Normal;
        _label.Foreground = colors.Text;
        // A fixed-width label cell keeps the distinguishing end in view. The
        // unabridged path is always in the wrapping detail pane as well.
        _label.Text = path ? Cells.FitPath(row.Label, Math.Max(6, (int)((width - 59) / 9))).TrimEnd() : row.Label;
        _label.ToolTip = _label.Text == row.Label ? null : row.Label;
    }

    public void Clear()
    {
        Visibility = Visibility.Collapsed;
        _label.Text = _heading.Text = _tag.Text = _summary.Text = "";
        _label.ToolTip = null;
    }

    private static Geometry Symbol(string name)
    {
        var data = Geometry.Parse(name switch
        {
            "start" => "M3,1 L15,8 L3,15 Z",
            "stop" => "M8,0 V7 M4,3 A7,7 0 1 0 12,3",
            "lint" => "M9,0 L2,9 H7 L6,16 L14,6 H9 Z",
            "test" => "M5,1 H11 M6,1 V7 L1,14 Q1,15 2,15 H14 Q15,15 15,14 L10,7 V1 M4,10 H12",
            "deploy" => "M4,9 Q7,1 15,1 Q15,9 7,12 Z M5,6 L1,7 V10 L4,9 M7,12 L6,15 H9 L10,11 M4,12 L1,15 M10,5 A1,1 0 1 0 12,5 A1,1 0 1 0 10,5",
            "build" or "package" => "M8,0 L15,4 V12 L8,16 L1,12 V4 Z M1,4 L8,8 L15,4 M8,8 V16 M4,2 L11,6",
            "clean" => "M1,3 H15 M6,1 H10 M3,3 L4,15 H12 L13,3 M6,6 V12 M10,6 V12",
            "project" => "M5,3 L0,8 L5,13 M11,3 L16,8 L11,13 M9,1 L7,15",
            "branch" => "M3,4 V12 M3,10 C12,10 13,9 13,4 M1,2 A2,2 0 1 0 5,2 A2,2 0 1 0 1,2 M11,2 A2,2 0 1 0 15,2 A2,2 0 1 0 11,2 M1,14 A2,2 0 1 0 5,14 A2,2 0 1 0 1,14",
            "option" => "M2,16 V1 H14 L11,5 L14,9 H2",
            "folder" => "M1,3 H6 L8,5 H15 V14 H1 Z M1,7 H15",
            "file" => "M3,1 H10 L14,5 V15 H3 Z M10,1 V5 H14 M6,9 H11 M6,12 H10",
            "version" => "M1,1 H8 L15,8 L8,15 L1,8 Z M4,5 A1,1 0 1 0 6,5 A1,1 0 1 0 4,5",
            _ => "M2,2 L8,8 L2,14 M8,14 H15"
        });
        data.Freeze();
        return data;
    }
}
