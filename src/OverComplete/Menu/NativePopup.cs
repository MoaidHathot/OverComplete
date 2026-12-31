using System.IO.Pipes;
using OverComplete.Wire;

namespace OverComplete.Menu;

internal sealed class NativePopup(NamedPipeClientStream pipe) : IDisposable
{
    private readonly CancellationTokenSource _stop = new();
    private Task<Reply>? _next;
    private Task _write = Task.CompletedTask;
    private Frame? _queued;
    private int _inFlight;
    private int _revision, _first, _count;
    private long _deadline;
    private string? _path;
    private Task<Thumbnail?>? _image;
    private readonly ListViewport _viewport = new();
    public Task? Pending { get; private set; }
    public int MaxScroll { get; private set; }

    private static NamedPipeClientStream? Connect()
    {
        var tab = Environment.GetEnvironmentVariable("OVERSHELL_TAB_ID");
        if (!OperatingSystem.IsWindows() || tab is not { Length: 8 } || !tab.All(char.IsAsciiHexDigit)) return null;
        var stream = new NamedPipeClientStream(".", Protocol.Pipe(tab), PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        try { stream.Connect(1); return stream; }
        catch (Exception ex) when (ex is TimeoutException or IOException or UnauthorizedAccessException) { stream.Dispose(); return null; }
    }

    public static NativePopup? Open() => Connect() is { } channel ? new NativePopup(channel) : null;

    public static async Task<Space[]?> Inventory(bool tabs, CancellationToken stop)
    {
        using var stream = Connect();
        if (stream == null) return null;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop);
        timeout.CancelAfter(750);
        try
        {
            await Protocol.Write(stream, new Frame(tabs ? -2 : -1, 0, 0, 0, 0, 0, "", "", "", "", [], 0, 0, 0, 0, 0, 0, null), timeout.Token).ConfigureAwait(false);
            var response = await Protocol.Read<Reply>(stream, timeout.Token).ConfigureAwait(false);
            return response.Event == (tabs ? "tabs" : "workspaces") ? response.Spaces : null;
        }
        catch (Exception e) when (e is not OutOfMemoryException) { return null; }
    }

    public bool Show(Result result, int selected, Appearance look, bool media, int inspect)
    {
        try
        {
            var theme = look.Theme;
            var cursor = Console.GetCursorPosition();
            int limit = look.Density == MenuDensity.Compact || look.Style == MenuStyle.Compact ? 6 : 9;
            bool clean = look.Style == MenuStyle.Clean;
            int groupSlots = clean ? Math.Min(limit, result.Items.Select(Presentation.Category).Distinct(StringComparer.OrdinalIgnoreCase).Count()) : 0;
            int labelColumns = clean ? Math.Clamp(result.Items.Max(i => Cells.Width(Cells.Label(i.Label))), 10, 42) : 0;
            _first = _viewport.Start(selected, result.Items.Length, limit);
            var rows = result.Items.Skip(_first).Take(limit).Select(i => new Row(
                Presentation.IsPath(i) ? Cells.FitEnd(Cells.Label(i.Label), 256).TrimEnd() : Cells.Clean(i.Label), i.Kind.ToString(),
                Cells.Clean(i.Tag), theme.Mark(i, look.Icons).Color, i.Dangerous, clean ? Cells.Clean(Presentation.Category(i), 48) : "",
                Presentation.Action(i), clean ? Cells.Clean(i.Description, 160) : "")).ToArray();
            _count = rows.Length;
            var item = result.Items[selected];
            Pending = null;
            Thumbnail? thumb = null;
            if (media && look.Style is not (MenuStyle.Minimal or MenuStyle.Compact or MenuStyle.Clean))
            {
                if (item.Image is { } path)
                {
                    if (_path != path && _image is not { IsCompleted: false })
                    {
                        _path = path;
                        _image = Task.Run(() => Thumbnail.Read(path, 220, 44, theme.Details));
                    }
                    if (_path != path || _image is { IsCompleted: false }) Pending = _image;
                    else if (_image is { IsCompletedSuccessfully: true }) thumb = _image.Result;
                }
            }
            byte[]? pixels = null;
            if (thumb != null)
            {
                pixels = new byte[thumb.Pixels.Length * sizeof(int)];
                Buffer.BlockCopy(thumb.Pixels, 0, pixels, 0, pixels.Length);
            }
            int anchor = Math.Max(0, cursor.Left - Cells.Width(result.Filter));
            var detail = thumb?.Dimensions is { } dimensions && item.Kind == CompletionKind.File ? dimensions + " · " + item.Detail : item.Detail;
            var frame = new Frame(++_revision, anchor, cursor.Top - Console.WindowTop, Console.WindowWidth, Console.WindowHeight,
                selected - _first, Cells.Clean(result.Context), Cells.Clean(item.Description), Cells.Clean(detail), Cells.Clean(item.Example),
                rows, theme.Panel, theme.Text, theme.Accent, theme.Secondary, thumb?.Width ?? 0, thumb?.Height ?? 0, pixels,
                clean, _first, result.Items.Length, Presentation.FullLabel(item), inspect, groupSlots, result.Items.Any(Presentation.IsPath), labelColumns);
            // The extension reads one message, paints, then acknowledges. A
            // second write during paint can block in a full pipe. Retain only
            // the latest selection until the previous revision is acknowledged.
            if (_inFlight == 0) Dispatch(frame);
            else _queued = frame;
            return true;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return false; }
    }

    private void Dispatch(Frame frame)
    {
        _inFlight = frame.Revision;
        _deadline = Environment.TickCount64 + 1000;
        _write = Protocol.Write(pipe, frame, _stop.Token);
        _next ??= Protocol.Read<Reply>(pipe, _stop.Token);
    }

    // Called only while the editor is showing this menu. Never wait for a
    // mouse event at the expense of a queued key, including the pause key.
    public Reply? Wait(ReadLineBridge editor, List<Task> work)
    {
        try
        {
            while (_next != null && !editor.KeyWaiting && !work.Any(t => t.IsCompleted))
            {
                if (_write.IsCompleted) _write.GetAwaiter().GetResult();
                if (!_next.Wait(10))
                {
                    if (_inFlight != 0 && Environment.TickCount64 > _deadline) return new(0, "fallback");
                    continue;
                }
                var reply = _next.GetAwaiter().GetResult();
                _next = Protocol.Read<Reply>(pipe, _stop.Token);
                if (reply.Event is "fallback" or "dismiss") return reply;
                if (reply.Event == "ready" && reply.Revision == _inFlight)
                {
                    _inFlight = 0;
                    if (_queued is { } latest)
                    {
                        _queued = null;
                        Dispatch(latest);
                    }
                    else MaxScroll = Math.Clamp(reply.Index, 0, 8192);
                    continue;
                }
                if (reply.Revision != _revision) continue;
                if (reply.Event is "select" or "accept" && reply.Index >= 0 && reply.Index < _count)
                    return reply with { Index = reply.Index + _first };
                if (reply.Event is "up" or "down") return reply;
            }
            return null;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return new(0, "fallback"); }
    }

    public void Dispose()
    {
        _stop.Cancel();
        pipe.Dispose();
        _stop.Dispose();
    }
}
