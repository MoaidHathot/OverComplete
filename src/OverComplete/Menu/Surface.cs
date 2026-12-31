using System.Text;

namespace OverComplete.Menu;

// Reserve rows below the *end* of the editable buffer (not a mid-line caret).
// Clear only our own cells. PSReadLine needs the scroll delta for its next edit.
internal sealed class Surface(ReadLineBridge editor, Renderer renderer, string toggle, bool native) : IDisposable
{
    private NativePopup? _popup = native ? NativePopup.Open() : null;
    private readonly SelectionPreview _preview = new();
    private string[]? _previous;
    private Sixel? _lastImage;
    public int MaxScroll => _popup?.MaxScroll ?? renderer.MaxScroll;
    public Wire.Reply? Wait(List<Task> work) => _popup?.Wait(editor, work);
    public void Fallback() { _popup?.Dispose(); _popup = null; }
    private int _top, _left, _width, _height, _room;
    private (int Left, int Top) _caret;
    private (int Width, int Height) _grid;

    public void Reflow()
    {
        if (_height == 0 || _grid == (Console.WindowWidth, Console.WindowHeight)) return;
        // A simultaneous shrink on both axes can reflow the menu itself into
        // many extra rows. ConPTY can then report a cursor on the bottom row
        // even though PSReadLine's initialY still describes the previous grid.
        // Retire the old frame and let PSReadLine establish a new edit origin.
        _height = 0;
        _previous = null;
        _lastImage = null;
        int height = Console.BufferHeight;
        int start = Math.Clamp(Math.Min(editor.PromptTop, Console.CursorTop), 0, height - 1);
        Console.SetCursorPosition(0, start);
        Console.Write("\x1b[0m\x1b[J");
        editor.RestorePrompt(start);
    }

    public bool Show(Result result, int selected, int length, List<Task> work, int inspect)
    {
        bool loading = work.Count > 0;
        result = _preview.Resolve(result, selected);
        if (_preview.Pending is { } details) work.Add(details);
        if (_popup != null)
        {
            if (_popup.Show(result, selected, renderer.Look, renderer.Media, inspect))
            {
                if (_popup.Pending is { } image) work.Add(image);
                return true;
            }
            Fallback();
        }
        Reflow();
        int columns = Console.WindowWidth, height = Console.BufferHeight;
        int width = Math.Min(columns - 2, renderer.PreferredWidth);
        var caret = Console.GetCursorPosition();
        int end = Math.Max(caret.Top, editor.EndRow(length));
        int rows = Math.Min(renderer.PreferredHeight, Math.Min(Console.WindowHeight - 1, height - (end - editor.PromptTop) - 1));
        if (editor.PromptTop < 0 || width < 28 || rows < 5) return false;
        var lines = renderer.Draw(result, selected, width, rows, toggle, loading, inspect);
        if (renderer.Pending is { } picture) work.Add(picture);
        if (lines.Length == 0) return false;
        int left = Math.Clamp(caret.Left - Cells.Width(result.Filter), 0, columns - width - 1);
        int scroll = Math.Max(0, end + lines.Length + 1 - height);
        if (_height != 0 && (scroll > 0 || _left != left || _width != width || _caret.Top != caret.Top || _top != end + 1)) Clear();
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
        _room = columns - caret.Left;
        _grid = (columns, Console.WindowHeight);
        _top = end + 1;
        _left = left;
        _width = width;
        _height = lines.Length;
        Paint(lines);
        return true;
    }

    private void Paint(string[]? lines)
    {
        var output = new StringBuilder();
        int current = _caret.Top;
        var graphic = lines == null ? null : renderer.Graphic;
        bool sameGraphic = _lastImage == graphic, drawImage = !sameGraphic;
        for (int row = 0; row < Math.Max(_height, _previous?.Length ?? 0); row++)
        {
            bool erase = lines == null || row >= lines.Length;
            if (!erase && sameGraphic && _previous != null && row < _previous.Length && _previous[row] == lines![row]) continue;
            output.Append($"\x1b[{_top + row - current}B\x1b[{_left + 1}G");
            current = _top + row;
            if (erase) output.Append($"\x1b[{_width}X");
            else output.Append(lines![row]);
            if (graphic != null && row >= graphic.Row && row < graphic.Row + graphic.Rows) drawImage = true;
        }
        if (drawImage && graphic is { } image)
        {
            output.Append($"\u001b8\u001b7\x1b[{_top - _caret.Top + image.Row}B\x1b[{_left + image.Column + 1}G");
            output.Append(image.Data);
        }
        _lastImage = graphic;
        _previous = lines;
        if (output.Length != 0) Console.Write("\u001b7\x1b[0m" + output + "\x1b[0m\u001b8");
    }

    public void BeforeInsert(bool atEnd)
    {
        // A wrap lets PSReadLine overwrite the old menu's first row. Clear it
        // before that happens, accounting for wide characters and queued keys
        // that SelfInsert can batch without updating the console cursor.
        if (_height != 0 && (!atEnd || (_room -= 2) <= 0)) Clear();
    }

    public void Clear()
    {
        Reflow();
        if (_height == 0) return;
        var caret = Console.GetCursorPosition();
        if (caret.Top < _top && _top + _height <= Console.BufferHeight)
        {
            _caret = caret;
            Paint(null);
        }
        _previous = null;
        _lastImage = null;
        _height = 0;
    }
    public void Dispose() { Fallback(); Clear(); }
}
