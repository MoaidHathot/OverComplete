using System.Text;

namespace OverComplete.Menu;

// Reserve rows below the *end* of the editable buffer (not a mid-line caret).
// Clear only our own cells. PSReadLine needs the scroll delta for its next edit.
internal sealed class Surface(ReadLineBridge editor, Renderer renderer, string toggle) : IDisposable
{
    private int _top, _left, _width, _height;
    private (int Left, int Top) _caret;

    public bool Show(Result result, int selected, int length, bool loading)
    {
        int columns = Console.WindowWidth, height = Console.BufferHeight;
        int width = Math.Min(columns - 2, renderer.PreferredWidth);
        var caret = Console.GetCursorPosition();
        int end = Math.Max(caret.Top, editor.EndRow(length));
        int rows = Math.Min(renderer.PreferredHeight, Math.Min(Console.WindowHeight - 1, height - (end - editor.PromptTop) - 1));
        if (editor.PromptTop < 0 || width < 28 || rows < 5) return false;
        var lines = renderer.Draw(result, selected, width, rows, toggle, loading);
        if (lines.Length == 0) return false;
        int left = Math.Clamp(caret.Left - Cells.Width(result.Filter), 0, columns - width - 1);
        if (_height != 0 && (_height != lines.Length || _left != left || _width != width || _caret != caret)) Clear();
        int scroll = Math.Max(0, end + lines.Length + 1 - height);
        if (scroll > 0)
        {
            Console.SetCursorPosition(0, height - 1);
            Console.Write(new string('\n', scroll));
            editor.Scrolled(scroll);
            caret.Top -= scroll;
            end -= scroll;
            Console.SetCursorPosition(caret.Left, caret.Top);
        }
        _caret = caret;
        _top = end + 1;
        _left = left;
        _width = width;
        _height = lines.Length;
        Paint(lines);
        return true;
    }

    private void Paint(string[]? lines)
    {
        var output = new StringBuilder("\u001b7\x1b[?25l\x1b[0m");
        output.Append($"\x1b[{_top - _caret.Top}B");
        for (int row = 0; row < _height; row++)
        {
            if (row > 0) output.Append("\x1b[B");
            output.Append($"\x1b[{_left + 1}G");
            if (lines == null) output.Append($"\x1b[{_width}X");
            else output.Append(lines[row]);
        }
        if (lines != null && renderer.Graphic is { } image)
        {
            output.Append($"\u001b8\u001b7\x1b[{_top - _caret.Top + image.Row}B\x1b[{_left + image.Column + 1}G");
            output.Append(image.Data);
        }
        Console.Write(output.Append("\x1b[0m\u001b8\x1b[?25h").ToString());
    }

    public void Clear()
    {
        if (_height == 0) return;
        if (Console.GetCursorPosition() == _caret && _top + _height <= Console.BufferHeight) Paint(null);
        _height = 0;
    }
    public void Dispose() => Clear();
}
