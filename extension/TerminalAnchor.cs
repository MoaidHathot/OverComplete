using System.Runtime.InteropServices;
using System.Text;

namespace OverComplete.OverShell;

// OverShell 0.18 routes keyboard input to HwndTerminalClass. Its client area
// is the grid (without WPF chrome, padding or scrollbar), even in split panes.
internal sealed record TerminalAnchor(nint Terminal, nint Owner, int Left, int Top, int Width, int Height, double Scale)
{
    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern nint GetFocus();
    [DllImport("user32.dll")] private static extern nint GetAncestor(nint hwnd, uint flags);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint hwnd, out Rect bounds);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassNameW(nint hwnd, StringBuilder name, int size);

    public static TerminalAnchor? Focused()
    {
        nint hwnd = GetFocus();
        var name = new StringBuilder(80);
        if (hwnd == 0 || GetClassNameW(hwnd, name, name.Capacity) == 0 || name.ToString() != "HwndTerminalClass" ||
            !GetWindowRect(hwnd, out var rect)) return null;
        return new(hwnd, GetAncestor(hwnd, 2), rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top,
            Math.Max(GetDpiForWindow(hwnd), 96u) / 96d);
    }
}
