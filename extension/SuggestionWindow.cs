using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using OverComplete.Wire;
using Frame = OverComplete.Wire.Frame;

namespace OverComplete.OverShell;

internal sealed record FramePalette(Brush Text, Brush Muted, Brush Accent, Brush Warning, Brush Selected, Brush Hover);

// The owned HWND and its visual tree live for the extension's lifetime. Moving
// the selection changes the highlight and the details, never the window itself.
internal sealed class SuggestionWindow : Window
{
    private readonly DispatcherTimer _follow = new() { Interval = TimeSpan.FromMilliseconds(60) };
    private readonly Border _card = new() { Padding = new(10, 6, 10, 6), Margin = new(5), BorderThickness = new(1), CornerRadius = new(13) };
    private readonly TextBlock _brand = new() { Text = "◆   OverComplete     /     ", FontWeight = FontWeights.SemiBold };
    private readonly TextBlock _context = new() { TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly DockPanel _head = new() { Height = 30, Margin = new(10, 4, 10, 0) };
    private readonly TextBlock _keys = new() { TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _counter = new() { Margin = new(6, 0, 0, 0) };
    private readonly DockPanel _foot = new() { Height = 24, Margin = new(10, 8, 10, 0) };
    private readonly SuggestionRow[] _slots;
    private readonly StackPanel _list = new() { ClipToBounds = true };
    private readonly SelectionPane _details = new();
    private readonly nint _handle;
    private Frame? _frame;
    private FramePalette _palette = null!;
    private Action<Reply>? _reply;
    private TerminalAnchor? _anchor;
    private (int X, int Y, int W, int H)? _position;
    private int _first;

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
        FontFamily = new FontFamily("Cascadia Mono, Consolas");
        FontSize = 14;
        Title = "OverComplete suggestions";

        var layout = new DockPanel();
        _head.Children.Add(_brand);
        _head.Children.Add(_context);
        _keys.FontSize = _counter.FontSize = 12;
        DockPanel.SetDock(_counter, Dock.Right);
        _foot.Children.Add(_counter);
        _foot.Children.Add(_keys);
        DockPanel.SetDock(_head, Dock.Top);
        DockPanel.SetDock(_foot, Dock.Bottom);
        layout.Children.Add(_head);
        layout.Children.Add(_foot);
        _slots = Enumerable.Range(0, 12).Select(_ => new SuggestionRow(index => Send("accept", index))).ToArray();
        foreach (var slot in _slots) _list.Children.Add(slot);
        layout.Children.Add(_details);
        layout.Children.Add(_list);
        _card.Child = layout;
        Content = _card;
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
        _position = null;
        _first = 0;
        Hide();
        _details.Clear();
        foreach (var slot in _slots) slot.Clear();
    }

    public void Dismiss()
    {
        if (_frame != null) _reply?.Invoke(new(_frame.Revision, "dismiss"));
        HideMenu();
    }

    internal static SolidColorBrush Ink(int rgb, byte alpha = 255) => new(Color.FromArgb(alpha, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));

    private void ApplyColors(Frame f)
    {
        var accent = Ink(f.Accent);
        var gradient = new LinearGradientBrush(accent.Color, Ink(f.Secondary).Color, 16);
        _palette = new(Ink(f.Text), Ink(f.Text, 176), accent, Ink(0xf47788), Ink(f.Accent, 54), Ink(f.Secondary, 38));
        _brand.Foreground = gradient;
        _context.Foreground = _palette.Text;
        _keys.Foreground = _counter.Foreground = _palette.Muted;
        _card.Background = Ink(f.Panel);
        _card.BorderBrush = f.Clean ? Brushes.Transparent : gradient;
        _card.CornerRadius = new(f.Clean ? 6 : 13);
        _details.Background = Ink(f.Secondary, 22);
    }

    public int Present(TerminalAnchor anchor, Frame frame, Action<Reply> reply)
    {
        double cell = (double)anchor.Height / frame.Rows;
        double x = anchor.Left + (double)frame.Left * anchor.Width / frame.Columns;
        double y = anchor.Top + frame.Top * cell;
        double above = y - anchor.Top, below = anchor.Top + anchor.Height - y - cell;
        double scale = anchor.Scale;
        bool cleanList = frame.Clean && !frame.HasPaths;
        double width = Math.Min(cleanList ? 672 : frame.HasPaths ? 922 : 844, anchor.Width / scale - 4);
        double chrome = 56 + (frame.Clean ? 0 : 34);
        bool belowList = !cleanList && width < 585;
        double desired = chrome + frame.Items.Length * SuggestionRow.RowHeight + frame.GroupSlots * SuggestionRow.HeadingHeight;
        if (!cleanList) desired = Math.Max(frame.HasPaths ? 266 : 226, desired + (belowList ? 94 : 0));
        if (frame.Inspect >= 0) desired = Math.Max(226, desired);
        double height = Math.Min(desired, Math.Max(above, below) / scale - 3);
        if (width < 315 || height < chrome + 57) return -1;
        if (_anchor?.Owner != anchor.Owner) new WindowInteropHelper(this).Owner = anchor.Owner;
        if (_frame == null || (_frame.Panel, _frame.Text, _frame.Accent, _frame.Secondary, _frame.Clean) !=
            (frame.Panel, frame.Text, frame.Accent, frame.Secondary, frame.Clean)) ApplyColors(frame);
        _frame = frame;
        _anchor = anchor;
        _reply = reply;
        _head.Visibility = frame.Clean ? Visibility.Collapsed : Visibility.Visible;
        _context.Text = frame.Context;
        _keys.Text = frame.Inspect >= 0 ? "↑↓ scroll   Esc back   Tab insert" : width < 420 ? "Tab insert  F1 info  Esc" : "↑↓ move    Tab insert    F1 details    Esc close";
        _counter.Text = $"{frame.First + frame.Selected + 1}/{Math.Max(frame.Items.Length, frame.Total)}";

        double contentWidth = width - 32;
        double contentHeight = height - chrome;
        bool inspect = frame.Inspect >= 0;
        bool showDetails = inspect || !cleanList && (!belowList || contentHeight >= 144);
        double paneWidth = !inspect && !belowList && showDetails ? Math.Floor(contentWidth * .46) : 0;
        double paneHeight = !inspect && belowList && showDetails ? Math.Min(110, Math.Floor(contentHeight * .48)) : 0;
        _details.Visibility = showDetails ? Visibility.Visible : Visibility.Collapsed;
        DockPanel.SetDock(_details, paneWidth > 0 ? Dock.Right : Dock.Bottom);
        _details.Width = paneWidth > 0 ? paneWidth : double.NaN;
        _details.Height = inspect ? contentHeight : paneHeight > 0 ? paneHeight : double.NaN;
        _details.Margin = new Thickness(paneWidth > 0 ? 8 : 0, 0, 0, 0);
        if (showDetails) _details.Update(frame, _palette);
        _list.Visibility = inspect ? Visibility.Collapsed : Visibility.Visible;
        if (!inspect) UpdateRows(frame, contentWidth - paneWidth - _details.Margin.Left, contentHeight - paneHeight);

        // Set the very first location before revealing the HWND. An unchanged
        // caret and result count should not schedule a move or a layout pass.
        int posX = (int)Math.Clamp(x - 16 * scale, anchor.Left, anchor.Left + anchor.Width - width * scale);
        int posY = (int)(below >= height * scale ? y + cell : y - height * scale);
        var bounds = (posX, posY, (int)Math.Round(width * scale), (int)Math.Round(height * scale));
        if (bounds != _position)
        {
            Width = width;
            Height = height;
            if (!SetWindowPos(_handle, 0, posX, posY, bounds.Item3, bounds.Item4, 0x0014)) return -1;
            _position = bounds;
        }
        if (!IsVisible) Show();
        if (!_follow.IsEnabled) _follow.Start();
        return inspect ? _details.Scroll(frame.Inspect) : 0;
    }

    private void UpdateRows(Frame frame, double width, double height)
    {
        int heads = Math.Min(frame.GroupSlots, (int)(height / (SuggestionRow.RowHeight + SuggestionRow.HeadingHeight)));
        int capacity = Math.Max(1, (int)((height - heads * SuggestionRow.HeadingHeight) / SuggestionRow.RowHeight));
        int count = Math.Min(capacity, frame.Items.Length);
        _first = Math.Clamp(_first, Math.Max(0, frame.Selected - count + 1), Math.Min(frame.Selected, frame.Items.Length - count));
        for (int i = 0; i < _slots.Length; i++)
        {
            if (i >= count) { if (_slots[i].Visibility != Visibility.Collapsed) _slots[i].Clear(); continue; }
            int index = _first + i;
            var row = frame.Items[index];
            bool header = heads > 0 && (i == 0 || !string.Equals(row.Group, frame.Items[index - 1].Group, StringComparison.OrdinalIgnoreCase));
            if (header) heads--;
            _slots[i].Update(row, index, header, width, _palette, index == frame.Selected, frame.Clean, frame.LabelColumns);
        }
    }
}
