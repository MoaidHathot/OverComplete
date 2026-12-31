using System.IO.Pipes;
using System.Windows;
using System.Windows.Threading;
using OverComplete.Wire;
using OverShell.Core.Extensibility;

namespace OverComplete.OverShell;

public sealed class Extension : IExtension
{
    public string Id => "overcomplete";
    private IShell _shell = null!;
    private Dispatcher _dispatcher = null!;
    private readonly Dictionary<string, CancellationTokenSource> _listeners = new();
    private SuggestionWindow? _window;
    private object? _client;
    private string? _tab;

    public void Initialize(IShell shell)
    {
        _shell = shell;
        _dispatcher = ((Window)shell.Ui.Host!).Dispatcher;
        shell.TabOpened += Open;
        shell.TabClosed += Close;
        shell.FocusedTabChanged += Focused;
        foreach (var tab in shell.Tabs) Open(tab);
    }

    private void Open(ITab tab)
    {
        if (_listeners.ContainsKey(tab.Id)) return;
        var life = new CancellationTokenSource();
        _listeners.Add(tab.Id, life);
        _ = Task.Run(() => Listen(tab.Id, life.Token));
    }

    private void Close(ITab tab)
    {
        if (_listeners.Remove(tab.Id, out var life)) life.Cancel();
        if (_tab == tab.Id) Dismiss();
    }

    private void Focused(ITab? focused)
    {
        if (focused?.Id != _tab) Dismiss();
    }

    private void Dismiss()
    {
        _window?.Dismiss();
        _client = _tab = null;
    }

    private async Task Listen(string id, CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            try
            {
                var pipe = new NamedPipeServerStream(Protocol.Pipe(id), PipeDirection.InOut, 4, PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                try { await pipe.WaitForConnectionAsync(stop); }
                catch { pipe.Dispose(); throw; }
                _ = Serve(id, pipe, stop);
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // A replacement UI may briefly overlap its predecessor.
                if (stop.IsCancellationRequested) return;
                await Task.Delay(500);
            }
        }
    }

    private async Task Serve(string id, NamedPipeServerStream pipe, CancellationToken stop)
    {
        using var connection = pipe;
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(stop);
        var gate = new SemaphoreSlim(1);
        async Task Send(Reply reply)
        {
            try
            {
                await gate.WaitAsync(lifetime.Token).ConfigureAwait(false);
                try { await Protocol.Write(pipe, reply, lifetime.Token).ConfigureAwait(false); }
                finally { gate.Release(); }
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { /* the editor has already left */ }
        }

        try
        {
            lifetime.CancelAfter(3000);
            while (!stop.IsCancellationRequested)
            {
                var frame = await Protocol.Read<Frame>(pipe, lifetime.Token);
                lifetime.CancelAfter(Timeout.Infinite);
                if (frame.Revision is -1 or -2)
                {
                    lifetime.CancelAfter(680);
                    bool tabs = frame.Revision == -2;
                    var inventory = await _dispatcher.InvokeAsync(() => Inventory(id, tabs, lifetime.Token), DispatcherPriority.Normal, stop).Task.Unwrap();
                    await Send(new(frame.Revision, tabs ? "tabs" : "workspaces", Spaces: inventory));
                    return;
                }
                if (!Valid(frame)) return;
                int limit = await _dispatcher.InvokeAsync(() =>
                {
                    if (stop.IsCancellationRequested || _shell.FocusedTab is not { AcceptsInput: true } tab || tab.Id != id) return -1;
                    var anchor = TerminalAnchor.Focused();
                    if (anchor == null) return -1;
                    if (_client != pipe && _tab != id) Dismiss();
                    _client = pipe;
                    _tab = id;
                    _window ??= new SuggestionWindow();
                    return _window.Present(anchor, frame, reply => _ = Send(reply));
                }, DispatcherPriority.Input, lifetime.Token);
                await Send(new(frame.Revision, limit >= 0 ? "ready" : "fallback", limit));
                if (limit < 0) return;
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (ex is not (OperationCanceledException or IOException or ObjectDisposedException))
                _ = _dispatcher.BeginInvoke(() => _shell.Trace($"overcomplete: {ex.GetType().Name}"));
        }
        finally
        {
            lifetime.Cancel();
            if (!_dispatcher.HasShutdownStarted) _ = _dispatcher.BeginInvoke(() =>
            {
                if (_client != pipe) return;
                _window?.HideMenu();
                _client = _tab = null;
            });
        }
    }

    private static bool Valid(Frame f) => f.Revision > 0 && f.Columns is > 0 and <= 10000 && f.Rows is > 0 and <= 10000 &&
        f.Left >= 0 && f.Left < f.Columns && f.Top >= 0 && f.Top < f.Rows && f.Items is { Length: > 0 and <= 12 } &&
        f.Selected >= 0 && f.Selected < f.Items.Length && f.Items.All(row => row is { Label.Length: <= 768, Kind.Length: <= 40, Tag.Length: <= 768,
            Group.Length: <= 48, Glyph.Length: <= 40, Summary.Length: <= 160 }) &&
        f.FullLabel is { Length: <= 4096 } && f.Inspect is >= -1 and <= 8192 && f.GroupSlots is >= 0 and <= 12 &&
        f.First is >= 0 and <= 256 && f.Total is >= 0 and <= 256 && f.LabelColumns is >= 0 and <= 80 &&
        f.Context is { Length: <= 768 } && f.Detail is { Length: <= 768 } && f.Description is { Length: <= 768 } && f.Example is { Length: <= 768 } &&
        (f.Pixels == null || f.ImageWidth is > 0 and <= 220 && f.ImageHeight is > 0 and <= 88 && f.Pixels.Length == f.ImageWidth * f.ImageHeight * 4);

    private async Task<Space[]?> Inventory(string id, bool tabs, CancellationToken token)
    {
        if (_shell.FocusedTab?.Id != id || _shell.Instances is not { } directory) return null;
        var hosts = await directory.InspectAsync(cancellation: token);
        if (tabs)
            return hosts.SelectMany(h => h.Instances).Where(s => s.Name == directory.CurrentName)
                .SelectMany(s => s.Tabs).Where(tab => !tab.ControlDenied && tab.Address.Id != id).Take(128)
                .Select(tab => new Space(tab.Alias == null ? tab.Address.Id : "alias:" + tab.Alias, 0, tab.AtPrompt == true, tab.Label)).ToArray();
        return hosts.SelectMany(h => h.Instances).Take(256).Select(s => new Space(s.Name, s.Tabs.Count, s.UiPid != null)).ToArray();
    }

    public void Dispose()
    {
        _shell.TabOpened -= Open;
        _shell.TabClosed -= Close;
        _shell.FocusedTabChanged -= Focused;
        foreach (var listener in _listeners.Values) listener.Cancel();
        _listeners.Clear();
        _window?.HideMenu();
        _window?.Close();
        _window = null;
        _client = null;
    }
}
