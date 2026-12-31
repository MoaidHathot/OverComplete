using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using OverComplete.Wire;
using Frame = OverComplete.Wire.Frame;
using Path = System.Windows.Shapes.Path;

namespace OverComplete.OverShell;

// An owned, nonactivating HWND avoids HwndHost airspace. PSReadLine remains
// the only editor; even a mouse click sends back just an index + revision.
internal sealed class SuggestionWindow : Window
{
    private readonly DispatcherTimer _follow = new() { Interval = TimeSpan.FromMilliseconds(60) };
    private Frame? _frame;
    private Action<Reply>? _reply;
    private TerminalAnchor? _anchor;
    private readonly nint _handle;
    [DllImport("user32.dll")] private static extern nint GetWindowLongPtrW(nint hwnd, int index);
    [DllImport("user32.dll")] private static extern nint SetWindowLongPtrW(nint hwnd, int index, nint value);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint hwnd, nint insert, int x, int y, int cx, int cy, uint flags);

    public SuggestionWindow()
    {
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = Focusable = false;
        UseLayoutRounding = true;
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        Title = "OverComplete suggestions";
        _handle = new WindowInteropHelper(this).EnsureHandle();
        SetWindowLongPtrW(_handle, -20, GetWindowLongPtrW(_handle, -20) | 0x08000080); // NOACTIVATE | TOOLWINDOW
        HwndSource.FromHwnd(_handle)!.AddHook(NoActivate);
        _follow.Tick += (_, _) => { if (_anchor != TerminalAnchor.Focused()) Dismiss(); };
        PreviewMouseWheel += (_, e) => { Send(e.Delta > 0 ? "up" : "down"); e.Handled = true; };
    }

    private static nint NoActivate(nint hwnd, int message, nint w, nint l, ref bool handled)
    {
        if (message != 0x21) return 0; // WM_MOUSEACTIVATE
        handled = true;
        return 3; // MA_NOACTIVATE, do deliver the mouse event
    }

    private void Send(string action, int index = -1)
    {
        if (_frame != null && _anchor == TerminalAnchor.Focused()) _reply?.Invoke(new(_frame.Revision, action, index));
    }

    public void HideMenu()
    {
        _follow.Stop();
        _frame = null;
        _reply = null;
        _anchor = null;
        Hide();
        Content = null;
    }

    public void Dismiss()
    {
        if (_frame != null) _reply?.Invoke(new(_frame.Revision, "dismiss"));
        HideMenu();
    }

    public bool Present(TerminalAnchor anchor, Frame frame, Action<Reply> reply)
    {
        double cell = (double)anchor.Height / frame.Rows;
        double x = anchor.Left + (double)frame.Left * anchor.Width / frame.Columns;
        double y = anchor.Top + frame.Top * cell;
        double above = y - anchor.Top, below = anchor.Top + anchor.Height - y - cell;
        double scale = anchor.Scale;
        double width = Math.Min(724, anchor.Width / scale - 4);
        double height = Math.Min(Math.Max(236, 86 + frame.Items.Length * 33), Math.Max(above, below) / scale - 3);
        if (width < 315 || height < 150) return false;
        if (_anchor?.Owner != anchor.Owner) new WindowInteropHelper(this).Owner = anchor.Owner;
        _frame = frame;
        _anchor = anchor;
        _reply = reply;
        Width = width;
        Height = height;
        Content = Card(frame, width, height);
        var posX = (int)Math.Clamp(x - 16 * scale, anchor.Left, anchor.Left + anchor.Width - width * scale);
        var posY = (int)(below >= height * scale ? y + cell : y - height * scale);
        bool opening = !IsVisible;
        if (opening) Show();
        if (!SetWindowPos(_handle, 0, posX, posY, (int)(width * scale), (int)(height * scale), 0x0014)) { HideMenu(); return false; }
        if (opening && SystemParameters.ClientAreaAnimation)
            BeginAnimation(OpacityProperty, new DoubleAnimation(.55, 1, TimeSpan.FromMilliseconds(85)));
        _follow.Start();
        return true;
    }

    private static SolidColorBrush Ink(int rgb, byte alpha = 255) => new(Color.FromArgb(alpha, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));

    private static TextBlock Text(string text, Brush ink, double size, bool bold = false) => new()
    {
        Text = text, Foreground = ink, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
        FontSize = size, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis
    };

    private static TextBlock Markdown(string text, Brush ink, Brush accent)
    {
        // Inline code and emphasis only: no HTML, remote images, links or actions.
        var block = Text("", ink, 13);
        block.TextWrapping = TextWrapping.Wrap;
        block.Margin = new Thickness(0, 4, 0, 0);
        var segments = text.Split('`');
        for (int i = 0; i < segments.Length; i++)
        {
            if (i % 2 == 1) block.Inlines.Add(new Run(segments[i]) { Foreground = accent, FontFamily = new FontFamily("Cascadia Mono, Consolas") });
            else
            {
                string[] runs = segments[i].Split("**");
                for (int j = 0; j < runs.Length; j++) block.Inlines.Add(new Run(runs[j]) { FontWeight = j % 2 == 0 ? FontWeights.Normal : FontWeights.Bold });
            }
        }
        return block;
    }

    private Border Card(Frame f, double width, double height)
    {
        var fg = Ink(f.Text);
        var accent = Ink(f.Accent);
        var gradient = new LinearGradientBrush(accent.Color, Ink(f.Secondary).Color, 16);
        var main = new DockPanel();
        var head = new DockPanel { Margin = new Thickness(11, 4, 10, 9) };
        var brand = Text("◆   OverComplete     /     ", gradient, 14, true);
        head.Children.Add(brand);
        head.Children.Add(Text(f.Context, fg, 14, true));
        DockPanel.SetDock(head, Dock.Top);
        main.Children.Add(head);
        var foot = Text("↑↓   Navigate       Tab   Insert       Esc   Close", Ink(f.Text, 190), 12);
        foot.Margin = new Thickness(11, 8, 0, 2);
        DockPanel.SetDock(foot, Dock.Bottom);
        main.Children.Add(foot);
        var selected = f.Items[f.Selected];
        if (width > 520)
        {
            var content = new StackPanel();
            if (f.Pixels != null && height > 195)
            {
                var bitmap = BitmapSource.Create(f.ImageWidth, f.ImageHeight, 96, 96, PixelFormats.Bgr32, null, f.Pixels, f.ImageWidth * 4);
                content.Children.Add(new Image { Source = bitmap, Height = Math.Min(100, height * .25), Stretch = Stretch.Uniform, Margin = new Thickness(0, 0, 0, 6) });
            }
            content.Children.Add(Text(selected.Kind.ToUpperInvariant() + (f.Detail.Length > 0 ? "  ·  " + f.Detail : ""), accent, 11, true));
            content.Children.Add(Text(selected.Label, fg, 16, true));
            content.Children.Add(Markdown(f.Description, Ink(f.Text, 215), accent));
            if (f.Example.Length > 0) content.Children.Add(Markdown("`" + f.Example + "`", fg, accent));
            var panel = new Border { Width = width * .45, CornerRadius = new(10), Background = Ink(f.Secondary, 24), Padding = new(12),
                Child = new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false } };
            DockPanel.SetDock(panel, Dock.Right);
            main.Children.Add(panel);
        }
        var list = new StackPanel();
        int count = Math.Min(f.Items.Length, Math.Max(1, (int)((height - 82) / 33)));
        int first = Math.Clamp(f.Selected - count / 2, 0, f.Items.Length - count);
        for (int i = first; i < first + count; i++)
        {
            int index = i;
            var row = f.Items[i];
            var line = new DockPanel { Margin = new Thickness(10, 0, 10, 0) };
            var glyph = new Path { Data = Geometry.Parse(row.Dangerous ? "M6,0 L12,11 L0,11 Z" : row.Kind switch
            {
                "Branch" => "M2,1 V11 M2,8 C9,8 10,5 10,1 M0,2 H4 M8,2 H12",
                "Option" => "M2,12 V1 H11 L8,4 L11,7 H2", "Folder" => "M0,2 H5 L7,4 H12 V11 H0 Z",
                _ => "M2,1 L7,6 L2,11 M7,11 H12"
            }), Stroke = Ink(row.Color), StrokeThickness = 1.5, Width = 16, Margin = new(0, 0, 9, 0), VerticalAlignment = VerticalAlignment.Center };
            line.Children.Add(glyph);
            var tag = Text(row.Tag, Ink(f.Text, 180), 11);
            tag.MaxWidth = 92;
            DockPanel.SetDock(tag, Dock.Right);
            line.Children.Add(tag);
            var label = Text(row.Label, fg, 14, i == f.Selected);
            label.FontFamily = new FontFamily("Cascadia Mono, Consolas");
            line.Children.Add(label);
            Brush normal = index == f.Selected ? Ink(f.Accent, 60) : Brushes.Transparent;
            var hit = new Border { Height = 33, Child = line, Background = normal, CornerRadius = new(8), Margin = new(0, 0, 7, 0) };
            hit.MouseEnter += (_, _) => hit.Background = Ink(f.Secondary, 60);
            hit.MouseLeave += (_, _) => hit.Background = normal;
            hit.MouseLeftButtonUp += (_, e) => { if (_frame == f) Send("accept", index); e.Handled = true; };
            list.Children.Add(hit);
        }
        main.Children.Add(list);
        return new Border { Child = main, CornerRadius = new(16), BorderBrush = gradient, BorderThickness = new(1.5),
            Margin = new(8), Padding = new(9), Background = Ink(f.Panel, 251),
            Effect = new DropShadowEffect { BlurRadius = 13, ShadowDepth = 2, Opacity = .4 } };
    }
}
