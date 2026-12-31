using System.IO.Pipes;
using OverComplete.Wire;

namespace OverComplete.Menu;

internal sealed class NativePopup(NamedPipeClientStream pipe) : IDisposable
{
    private readonly CancellationTokenSource _stop = new();
    private Task<Reply>? _next;
    private int _revision, _first, _count;
    private long _deadline;
    private bool _ready;
    private string? _path;
    private Task<Thumbnail?>? _image;
    private Thumbnail? _art;
    public Task? Pending { get; private set; }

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

    public bool Show(Result result, int selected, Appearance look, bool media)
    {
        try
        {
            var theme = look.Theme;
            var cursor = Console.GetCursorPosition();
            int limit = look.Density == MenuDensity.Compact || look.Style == MenuStyle.Compact ? 6 : 9;
            _first = Math.Clamp(selected - limit / 2, 0, Math.Max(0, result.Items.Length - limit));
            var rows = result.Items.Skip(_first).Take(limit).Select(i => new Row(Cells.Clean(i.Label), i.Kind.ToString(),
                Cells.Clean(i.Tag), theme.Mark(i, look.Icons).Color, i.Dangerous)).ToArray();
            _count = rows.Length;
            var item = result.Items[selected];
            Pending = null;
            Thumbnail? thumb = null;
            if (media && look.Style is not (MenuStyle.Minimal or MenuStyle.Compact))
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
                if (theme.Art != Scene.None) thumb ??= _art ??= Panorama.Create(theme, 55, 9, 4);
            }
            byte[]? pixels = null;
            if (thumb != null)
            {
                pixels = new byte[thumb.Pixels.Length * sizeof(int)];
                Buffer.BlockCopy(thumb.Pixels, 0, pixels, 0, pixels.Length);
            }
            var frame = new Frame(++_revision, cursor.Left, cursor.Top - Console.WindowTop, Console.WindowWidth, Console.WindowHeight,
                selected - _first, Cells.Clean(result.Context), Cells.Clean(item.Description), Cells.Clean(item.Detail), Cells.Clean(item.Example),
                rows, theme.Panel, theme.Text, theme.Accent, theme.Secondary, thumb?.Width ?? 0, thumb?.Height ?? 0, pixels);
            using var timeout = new CancellationTokenSource(60);
            Protocol.Write(pipe, frame, timeout.Token).GetAwaiter().GetResult();
            if (_next == null)
            {
                _deadline = Environment.TickCount64 + 550;
                _next = Protocol.Read<Reply>(pipe, _stop.Token);
            }
            return true;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return false; }
    }

    // Called only while the editor is showing this menu. Never wait for a
    // mouse event at the expense of a queued key, including the pause key.
    public Reply? Wait(ReadLineBridge editor, List<Task> work)
    {
        try
        {
            while (_next != null && !editor.KeyWaiting && !work.Any(t => t.IsCompleted))
            {
                if (!_ready && Environment.TickCount64 > _deadline) return new(0, "fallback");
                if (!_next.Wait(10)) continue;
                var reply = _next.GetAwaiter().GetResult();
                _next = Protocol.Read<Reply>(pipe, _stop.Token);
                if (reply.Event == "fallback") return reply;
                if (reply.Revision != _revision) continue;
                if (reply.Event == "ready") _ready = true;
                if (reply.Event == "dismiss") return reply;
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
