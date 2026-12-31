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
        Automatic = Trigger;
        Open = (_, _) => Start(true, false);
    }

    private void Trigger(ConsoleKeyInfo? key, object? argument)
    {
        // SelfInsert normally paints PSReadLine ListView. Suppress that *before*
        // inserting a trigger with matches, rather than flashing a second menu.
        IDisposable? hidden = null;
        try
        {
            var (line, cursor) = _reader.Buffer();
            var path = _environment.SessionState.Path.CurrentLocation;
            if (key.HasValue && argument == null && cursor == line.Length && !line.Contains('\n') && path.Provider.Name == "FileSystem")
            {
                string after = line + key.Value.KeyChar;
                if (_session.Allows(after, after.Length, false, path.ProviderPath))
                {
                    var tasks = new List<Task>();
                    var result = _session.Query(after, after.Length, path.ProviderPath, false, tasks);
                    if (result.Items.Length > 0 || tasks.Count > 0) hidden = _reader.HidePredictions();
                }
            }
        }
        catch (Exception e) when (e is not OutOfMemoryException) { _session.LastError = e.GetBaseException().Message; }
        using (hidden)
        {
            _reader.Insert(key, argument);
            if (hidden != null) Start(false, true);
        }
    }

    private void Start(bool manual, bool alreadyHidden)
    {
        if (Console.IsInputRedirected || Console.IsOutputRedirected) return;
        try
        {
            var buffer = _reader.Buffer();
            if (buffer.Line.Contains('\n')) return;
            var path = _environment.SessionState.Path.CurrentLocation;
            if (path.Provider.Name != "FileSystem") return;
            if (!manual && buffer.Cursor != buffer.Line.Length || !_session.Allows(buffer.Line, buffer.Cursor, manual, path.ProviderPath)) return;
            using var hidden = alreadyHidden ? null : _reader.HidePredictions();
            if (!alreadyHidden) _reader.Redraw();
            using var surface = new Surface(_reader, _renderer, _toggle, _session.Policy.NativePopup);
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
        NativeMatches? providers = null;
        bool initial = true;
        int inspect = -1;
        Result? snapshot = null;
        var sources = new List<Task>();
        long showAfter = Environment.TickCount64 + (manual ? 0 : _session.Policy.Delay);
        while (true)
        {
            var (line, cursor) = _reader.Buffer();
            // Freeze the ranked list for navigation. In particular, a short
            // provider TTL must not clear rows while browsing a long result.
            if (snapshot == null || sources.Any(task => task.IsCompleted))
            {
                sources.Clear();
                var fresh = _session.Query(line, cursor, cwd, manual, sources);
                if (manual && initial)
                {
                    initial = false;
                    var custom = _session.RequestProviders(line, cursor, cwd);
                    if (custom.Length != 0)
                    {
                        var first = custom[0];
                        providers = new(first.ReplacementStart, first.ReplacementLength, cursor, line[..first.ReplacementStart], custom);
                    }
                    try { native = NativeMatches.Get(line, cursor); }
                    catch (RuntimeException e) { _session.LastError = e.Message; }
                }
                if (native != null) fresh = native.Merge(fresh, line, cursor);
                if (providers != null) fresh = providers.Merge(fresh, line, cursor, custom: true);
                snapshot = Presentation.Arrange(fresh, _renderer.Look.Style);
            }
            var result = snapshot;
            var pending = new List<Task>(sources);
            if (result.Items.Length == 0 && pending.Count == 0) return;
            if (keep != null && Array.FindIndex(result.Items, c => c.InsertText == keep) is int index && index >= 0) selected = index;
            selected = Math.Clamp(selected, 0, Math.Max(0, result.Items.Length - 1));
            bool clicked = false;
            if (result.Items.Length > 0)
            {
                while (Environment.TickCount64 < showAfter && !_reader.KeyWaiting) Thread.Sleep(4);
                if (!_reader.KeyWaiting)
                {
                    if (!surface.Show(result, selected, line.Length, pending, inspect)) return;
                    if (surface.Wait(pending) is { } mouse)
                    {
                        if (mouse.Event == "fallback") { surface.Fallback(); continue; }
                        if (mouse.Event == "dismiss" || _reader.Buffer() != (line, cursor)) return;
                        if (inspect >= 0 && mouse.Event is "up" or "down")
                        {
                            inspect = Math.Clamp(inspect + (mouse.Event == "up" ? -1 : 1), 0, surface.MaxScroll);
                            continue;
                        }
                        selected = mouse.Event switch
                        {
                            "down" => Math.Min(selected + 1, result.Items.Length - 1),
                            "up" => Math.Max(selected - 1, 0),
                            _ => mouse.Index
                        };
                        keep = result.Items[selected].InsertText;
                        moved = true;
                        if (mouse.Event != "accept") continue;
                        clicked = true;
                    }
                }
                if (moved) keep = result.Items[selected].InsertText;
            }
            // Only wait in short slices while a source is still loading. Once
            // settled, the normal blocking PSReadLine reader handles idle input.
            if (!clicked && pending.Count != 0 && !_reader.KeyWaiting)
            {
                var ready = Task.WhenAny(pending);
                while (!ready.IsCompleted && !_reader.KeyWaiting) ready.Wait(10);
                if (ready.IsCompleted) continue;
            }
            var (raw, key, bound) = clicked ? (new object(), new ConsoleKeyInfo('\t', ConsoleKey.Tab, false, false, false), false) : _reader.Read(Automatic);
            surface.Reflow();
            if (_reader.Buffer() != (line, cursor)) { if (!clicked) _reader.Return(raw); return; }
            bool plain = key.Modifiers == 0;
            if (plain && key.Key == ConsoleKey.Escape && inspect < 0) return;
            if (result.Items.Length > 0 && plain)
            {
                if (key.Key is ConsoleKey.F1 or ConsoleKey.Escape)
                {
                    inspect = inspect < 0 ? 0 : -1;
                    keep = result.Items[selected].InsertText;
                    continue;
                }
                int delta = key.Key switch { ConsoleKey.UpArrow => -1, ConsoleKey.DownArrow => 1,
                    ConsoleKey.PageUp => -8, ConsoleKey.PageDown => 8, _ => 0 };
                if (delta != 0)
                {
                    if (inspect >= 0)
                    {
                        inspect = Math.Clamp(inspect + delta, 0, surface.MaxScroll);
                        continue;
                    }
                    selected = Math.Abs(delta) == 1 ? (selected + delta + result.Items.Length) % result.Items.Length :
                        Math.Clamp(selected + delta, 0, result.Items.Length - 1);
                    keep = result.Items[selected].InsertText;
                    moved = true;
                    continue;
                }
                if (key.Key == ConsoleKey.Tab || (key.Key == ConsoleKey.Enter && (manual || moved || inspect >= 0)))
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
                        native = null;
                        providers = null;
                        inspect = -1;
                        snapshot = null;
                        continue;
                    }
                    return;
                }
            }
            if (!bound && !char.IsControl(key.KeyChar) && (key.Modifiers & (ConsoleModifiers.Control | ConsoleModifiers.Alt)) == 0)
            {
                surface.BeforeInsert(cursor == line.Length);
                _reader.Insert(key, null);
                if (key.KeyChar == ' ') { native = null; providers = null; }
            }
            else if (plain && key.Key == ConsoleKey.Backspace && cursor > 0 && result.Filter.Length > 0)
                _reader.Backspace(key);
            else
            {
                // Includes the user's custom shortcuts, the pause key, cursor
                // movement, paste, Ctrl+C and unselected Enter in automatic mode.
                _reader.Return(raw);
                return;
            }
            inspect = -1;
            snapshot = null;
            selected = 0;
            if (!manual) showAfter = Environment.TickCount64 + _session.Policy.Delay;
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
                DirectoryPath: local && kind == CompletionKind.Folder ? m.ToolTip : null)
            { LocalFile = local && kind == CompletionKind.File ? m.ToolTip : null };
        }).ToArray();
        return new(result.ReplacementIndex, result.ReplacementLength, cursor, line[..result.ReplacementIndex], items);
    }

    public Result Merge(Result result, string line, int cursor, bool custom = false)
    {
        if (cursor < Cursor || !line.StartsWith(Head, StringComparison.Ordinal)) return result;
        var filter = line[Start..cursor];
        var rows = Items.Where(item => Cursor == cursor || Ranking.Match(item.InsertText, filter) >= 0)
            .Select(item => item with { ReplacementLength = Length + cursor - Cursor }).ToArray();
        if (custom) return new(Items[0].Source, filter, rows.Concat(result.Items.Where(i => i.Kind is not (CompletionKind.Folder or CompletionKind.File)))
            .DistinctBy(i => i.InsertText).Take(256).ToArray());
        if (result.Items.Length == 0) return new("PowerShell", filter, rows);
        return result with { Items = result.Items.Concat(rows.Where(r => r.Kind is not (CompletionKind.Folder or CompletionKind.File)))
            .DistinctBy(r => r.InsertText.TrimEnd(), StringComparer.Ordinal).Take(256).ToArray() };
    }
}
