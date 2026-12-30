using System.Management.Automation;

namespace OverComplete.Menu;

public sealed class Editor
{
    private readonly Session _session;
    private readonly ReadLineBridge _reader;
    private readonly EngineIntrinsics _environment;
    private Renderer _renderer;
    private readonly bool _media, _sixel;
    private readonly string _toggle;
    public Action<ConsoleKeyInfo?, object?> Automatic { get; }
    public Action<ConsoleKeyInfo?, object?> Open { get; }

    public void Apply(Appearance appearance) => _renderer = new(appearance, _media, _sixel);

    public Editor(Session session, Type readLine, EngineIntrinsics environment, Appearance appearance, bool media, bool sixel, string toggle)
    {
        _session = session;
        _environment = environment;
        _reader = new(readLine);
        _media = media;
        _sixel = sixel;
        _renderer = new(appearance, media, sixel);
        _toggle = toggle;
        Automatic = (key, argument) =>
        {
            // Always perform the edit, even if there are no matches or the menu fails.
            _reader.Insert(key, argument);
            Start(false);
        };
        Open = (_, _) => Start(true);
    }

    private void Start(bool manual)
    {
        if (Console.IsInputRedirected || Console.IsOutputRedirected) return;
        try
        {
            var buffer = _reader.Buffer();
            if (buffer.Line.Contains('\n')) return;
            if (!manual && (buffer.Cursor != buffer.Line.Length || Input.Parse(buffer.Line, buffer.Cursor) is not { } input ||
                _session.Catalog.Find(input.Tool) == null)) return;
            var path = _environment.SessionState.Path.CurrentLocation;
            if (path.Provider.Name != "FileSystem") return;
            if (!manual)
            {
                var loading = new List<Task>();
                var first = _session.Query(buffer.Line, buffer.Cursor, path.ProviderPath, false, loading);
                if (first.Items.Length == 0 && loading.Count == 0) return;
            }
            using var hidden = _reader.HidePredictions();
            _reader.Redraw();
            using var surface = new Surface(_reader, _renderer, _toggle);
            Run(path.ProviderPath, manual, surface);
        }
        catch (Exception ex) when (ex is not (OperationCanceledException or OutOfMemoryException))
        {
            _session.LastError = ex.GetBaseException().Message;
        }
    }

    private void Run(string cwd, bool manual, Surface surface)
    {
        int selected = 0;
        bool moved = false;
        string? keep = null;
        NativeMatches? native = null;
        bool initial = true;
        while (true)
        {
            var (line, cursor) = _reader.Buffer();
            var pending = new List<Task>();
            var result = _session.Query(line, cursor, cwd, manual, pending);
            if (result.Items.Length == 0 && pending.Count == 0 && manual)
            {
                // Only an explicit request can call runspace-specific completers.
                if (initial) native = NativeMatches.Get(line, cursor);
                if (native != null) result = native.Filter(line, cursor);
            }
            if (result.Items.Length == 0 && pending.Count == 0) return;
            if (keep != null && Array.FindIndex(result.Items, c => c.InsertText == keep) is int index && index >= 0) selected = index;
            selected = Math.Clamp(selected, 0, Math.Max(0, result.Items.Length - 1));
            if (result.Items.Length > 0)
            {
                initial = false;
                if (!_reader.KeyWaiting)
                {
                    if (!surface.Show(result, selected, line.Length, pending.Count > 0)) return;
                    if (_renderer.Pending is { } image) pending.Add(image);
                }
                if (moved) keep = result.Items[selected].InsertText;
            }
            // Only wait in short slices while a source is still loading. Once
            // settled, the normal blocking PSReadLine reader handles idle input.
            if (pending.Count != 0 && !_reader.KeyWaiting)
            {
                var ready = Task.WhenAny(pending);
                while (!ready.IsCompleted && !_reader.KeyWaiting) ready.Wait(10);
                if (ready.IsCompleted) continue;
            }
            var (raw, key, bound) = _reader.Read();
            if (_reader.Buffer() != (line, cursor)) { _reader.Return(raw); return; }
            bool plain = key.Modifiers == 0;
            if (plain && key.Key == ConsoleKey.Escape) return;
            if (result.Items.Length > 0 && plain)
            {
                int delta = key.Key switch { ConsoleKey.UpArrow => -1, ConsoleKey.DownArrow => 1,
                    ConsoleKey.PageUp => -8, ConsoleKey.PageDown => 8, _ => 0 };
                if (delta != 0)
                {
                    selected = Math.Abs(delta) == 1 ? (selected + delta + result.Items.Length) % result.Items.Length :
                        Math.Clamp(selected + delta, 0, result.Items.Length - 1);
                    keep = result.Items[selected].InsertText;
                    moved = true;
                    continue;
                }
                if (key.Key == ConsoleKey.Tab || (key.Key == ConsoleKey.Enter && (manual || moved)))
                {
                    surface.Clear();
                    var item = result.Items[selected];
                    var insertion = item.InsertText;
                    if (item.AppendSpace && item.ReplacementStart + item.ReplacementLength == line.Length && !insertion.EndsWith(' ')) insertion += " ";
                    _reader.Replace(item.ReplacementStart, item.ReplacementLength, insertion);
                    _session.Engine.Accepted(cwd, item);
                    if (key.Key == ConsoleKey.Tab && item.Source != "PowerShell" && cursor == line.Length &&
                        (item.Kind is CompletionKind.Tool or CompletionKind.Package or CompletionKind.Command or CompletionKind.Version or CompletionKind.Folder ||
                         item.Kind == CompletionKind.Option && (item.InsertText == "--" || item.Label.Contains(" <", StringComparison.Ordinal))))
                    {
                        selected = 0;
                        moved = false;
                        keep = null;
                        continue;
                    }
                    return;
                }
            }
            surface.Clear();
            if (!bound && !char.IsControl(key.KeyChar) && (key.Modifiers & (ConsoleModifiers.Control | ConsoleModifiers.Alt)) == 0)
                _reader.Insert(key, null);
            else if (plain && key.Key == ConsoleKey.Backspace && cursor > 0 && result.Filter.Length > 0)
                _reader.Backspace(key);
            else
            {
                // Includes the user's custom shortcuts, the pause key, cursor
                // movement, paste, Ctrl+C and unselected Enter in automatic mode.
                _reader.Return(raw);
                return;
            }
            selected = 0;
            moved = false;
            keep = null;
        }
    }
}

internal sealed record NativeMatches(int Start, int Length, int Cursor, string Head, CompletionItem[] Items)
{
    public static NativeMatches? Get(string line, int cursor)
    {
        using var ps = PowerShell.Create(RunspaceMode.CurrentRunspace);
        var result = CommandCompletion.CompleteInput(line, cursor, null, ps);
        if (result == null || result.ReplacementIndex < 0 || result.ReplacementIndex > cursor || result.ReplacementLength < 0 ||
            result.ReplacementIndex + result.ReplacementLength > line.Length) return null;
        var items = result.CompletionMatches.Where(m => Input.SafeText(m.CompletionText)).Take(256).Select(m =>
        {
            var kind = m.ResultType switch
            {
                CompletionResultType.Command => CompletionKind.Command, CompletionResultType.ParameterName => CompletionKind.Option,
                CompletionResultType.ProviderContainer => CompletionKind.Folder, CompletionResultType.ProviderItem => CompletionKind.File,
                _ => CompletionKind.Value
            };
            bool local = Path.IsPathFullyQualified(m.ToolTip) && !m.ToolTip.StartsWith(@"\\", StringComparison.Ordinal) && !m.ToolTip.StartsWith("//", StringComparison.Ordinal);
            var path = kind == CompletionKind.File && local && FileValues.IsImage(Path.GetExtension(m.ToolTip)) ? m.ToolTip : null;
            return new CompletionItem(m.ListItemText, m.CompletionText, m.ToolTip, kind, "PowerShell", result.ReplacementIndex,
                result.ReplacementLength, 0, Image: path, AppendSpace: kind != CompletionKind.Folder,
                DirectoryPath: local && kind == CompletionKind.Folder ? m.ToolTip : null);
        }).ToArray();
        return new(result.ReplacementIndex, result.ReplacementLength, cursor, line[..result.ReplacementIndex], items);
    }

    public Result Filter(string line, int cursor)
    {
        if (cursor < Cursor || !line.StartsWith(Head, StringComparison.Ordinal)) return Result.Empty;
        var filter = line[Start..cursor];
        var rows = Items.Where(item => Cursor == cursor || Ranking.Match(item.InsertText, filter) >= 0)
            .Select(item => item with { ReplacementLength = Length + cursor - Cursor }).ToArray();
        return new("PowerShell", filter, rows);
    }
}
