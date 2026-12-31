using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Frame = OverComplete.Wire.Frame;

namespace OverComplete.OverShell;

// Always allocate the same width. F1 expands the text and makes all of it
// scrollable without an Auto scrollbar stealing space from long filenames.
internal sealed class SelectionPane : Border
{
    private readonly ScrollViewer _scroll = new()
    {
        Focusable = false, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, CanContentScroll = false
    };
    private readonly TextBlock _kind = Paragraph(12, true);
    private readonly TextBlock _title = Paragraph(15, true);
    private readonly TextBlock _metadata = Paragraph(13);
    private readonly TextBlock _about = Paragraph(14);
    private readonly TextBlock _example = Paragraph(13);
    private readonly Image _image = new() { Width = 64, Height = 52, Stretch = Stretch.Uniform, Margin = new(8, 3, 0, 0) };
    private byte[]? _pixels;
    private string _description = "";

    public SelectionPane()
    {
        Padding = new(14, 8, 14, 10);
        CornerRadius = new(10);
        // A real thumbnail belongs beside the name, not below a long description
        // where a small popup could clip the entire image.
        var heading = new DockPanel();
        DockPanel.SetDock(_image, Dock.Right);
        heading.Children.Add(_image);
        heading.Children.Add(new StackPanel { Children = { _kind, _title } });
        var body = new StackPanel();
        body.Children.Add(heading);
        body.Children.Add(_metadata);
        body.Children.Add(_about);
        body.Children.Add(_example);
        _scroll.Content = body;
        Child = _scroll;
    }

    private static TextBlock Paragraph(int size, bool bold = false) => new()
    {
        FontSize = size, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.None,
        Margin = new Thickness(0, 5, 0, 0), FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal
    };

    public void Clear()
    {
        _kind.Text = _title.Text = _metadata.Text = _example.Text = _description = "";
        _about.Inlines.Clear();
        _image.Source = null;
        _pixels = null;
    }

    public void Update(Frame f, FramePalette colors)
    {
        var row = f.Items[f.Selected];
        _kind.Text = (row.Dangerous ? "REVIEW   /   " : "") + row.Kind.ToUpperInvariant();
        _kind.Foreground = row.Dangerous ? colors.Warning : colors.Accent;
        _title.FontSize = row.Kind is "Project" or "File" or "Folder" ? 14 : 15;
        _title.Text = f.FullLabel.Length > 0 ? f.FullLabel : row.Label;
        _title.Foreground = colors.Text;
        _metadata.Text = f.Detail;
        _metadata.Foreground = colors.Muted;
        _metadata.Visibility = f.Detail.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        _about.Foreground = colors.Text;
        _about.Visibility = f.Description.Length == 0 || f.Description == _title.Text ? Visibility.Collapsed : Visibility.Visible;
        if (_description != f.Description)
        {
            _description = f.Description;
            _about.Inlines.Clear();
            var segments = f.Description.Split('`');
            for (int i = 0; i < segments.Length; i++)
            {
                if (i % 2 == 1) _about.Inlines.Add(new Run(segments[i]) { Foreground = colors.Accent });
                else
                {
                    var spans = segments[i].Split("**");
                    for (int j = 0; j < spans.Length; j++) _about.Inlines.Add(new Run(spans[j]) { FontWeight = j % 2 == 0 ? FontWeights.Normal : FontWeights.Bold });
                }
            }
        }
        _example.Text = f.Example;
        _example.Foreground = colors.Accent;
        _example.Visibility = f.Example.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (f.Pixels == null) _image.Source = null;
        else if (_image.Source is not BitmapSource raster || raster.PixelWidth != f.ImageWidth || raster.PixelHeight != f.ImageHeight ||
                 !_pixels.AsSpan().SequenceEqual(f.Pixels))
            _image.Source = BitmapSource.Create(f.ImageWidth, f.ImageHeight, 96, 96, PixelFormats.Bgr32, null, f.Pixels, f.ImageWidth * 4);
        _pixels = f.Pixels;
        _image.Visibility = _image.Source == null ? Visibility.Collapsed : Visibility.Visible;
        if (f.Inspect < 0 && _scroll.VerticalOffset > 0) _scroll.ScrollToTop();
    }

    public int Scroll(int offset)
    {
        UpdateLayout();
        _scroll.ScrollToVerticalOffset(offset * 20d);
        return (int)Math.Ceiling(_scroll.ScrollableHeight / 20);
    }
}
