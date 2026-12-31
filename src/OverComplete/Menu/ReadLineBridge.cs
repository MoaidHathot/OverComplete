using System.Collections;
using System.Reflection;
using System.Runtime.ExceptionServices;

namespace OverComplete.Menu;

// Keep the version-dependent part in one place. PSReadLine reads ahead, so
// Console.ReadKey would reorder keys during a burst or a paste. Its own menu
// reads through ReadKey and returns unhandled keys to the head of the queue.
// Probe *all* required capabilities before registering any automatic trigger.
internal sealed class ReadLineBridge
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;
    private readonly object _editor, _prediction;
    private readonly MethodInfo _read, _convert, _prepend, _disable, _redraw, _point, _get, _replace;
    private readonly FieldInfo _initialY, _y, _dispatch;
    private readonly FieldInfo? _action;
    private readonly ICollection _queue;
    private readonly Action<ConsoleKeyInfo?, object?> _insert, _delete;
    private readonly Action<ConsoleKeyInfo?, object?> _invokePrompt;

    public ReadLineBridge(Type type)
    {
        if (type.Assembly.GetName().Version?.Major != 2) throw new NotSupportedException("Requires PSReadLine 2.x");
        _editor = type.GetField("_singleton", Static)!.GetValue(null)!;
        _read = type.GetMethod("ReadKey", Static)!;
        _convert = _read.ReturnType.GetMethod("AsConsoleKeyInfo", Private | BindingFlags.Public)!;
        _prepend = type.GetMethod("PrependQueuedKeys", Private)!;
        _queue = (ICollection)type.GetField("_queuedKeys", Private)!.GetValue(_editor)!;
        _dispatch = type.GetField("_dispatchTable", Private)!;
        _action = type.GetNestedType("KeyHandler", BindingFlags.NonPublic)?.GetField("Action", Private | BindingFlags.Public);
        _prediction = type.GetField("_prediction", Private)!.GetValue(_editor)!;
        _disable = _prediction.GetType().GetMethod("DisableScoped", Private)!;
        _initialY = type.GetField("_initialY", Private)!;
        _point = type.GetMethod("ConvertOffsetToPoint", Private)!;
        _y = _point.ReturnType.GetField("Y", Private | BindingFlags.Public)!;
        _redraw = type.GetMethod("ForceRender", Private)!;
        _get = type.GetMethod("GetBufferState", [typeof(string).MakeByRefType(), typeof(int).MakeByRefType()])!;
        _replace = type.GetMethod("Replace")!;
        _insert = type.GetMethod("SelfInsert")!.CreateDelegate<Action<ConsoleKeyInfo?, object?>>();
        _delete = type.GetMethod("BackwardDeleteChar")!.CreateDelegate<Action<ConsoleKeyInfo?, object?>>();
        _invokePrompt = type.GetMethod("InvokePrompt")!.CreateDelegate<Action<ConsoleKeyInfo?, object?>>();
        if (_editor == null || _queue == null || _dispatch == null || _disable == null || _initialY == null || _y == null ||
            _convert == null || _prepend == null || _redraw == null || _get == null || _replace == null ||
            _point.GetParameters().Length is not (1 or 2) || _read.GetParameters().Length != 0 || _replace.GetParameters().Length != 5)
            throw new NotSupportedException("Incompatible PSReadLine editor");
    }

    public (string Line, int Cursor) Buffer()
    {
        object?[] args = [null, 0];
        _get.Invoke(null, args);
        return ((string)args[0]!, (int)args[1]!);
    }

    public void Insert(ConsoleKeyInfo? key, object? arg) => _insert(key, arg);
    public void Backspace(ConsoleKeyInfo key) => _delete(key, null);
    public void Replace(int start, int length, string text) => _replace.Invoke(null, [start, length, text, null, null]);
    public bool KeyWaiting => _queue.Count != 0 || Console.KeyAvailable;
    public void Return(object raw) => _prepend.Invoke(_editor, [raw]);
    public IDisposable HidePredictions() => (IDisposable)_disable.Invoke(_prediction, null)!;
    public void Redraw() => _redraw.Invoke(_editor, null);
    public void RestorePrompt(int row) => _invokePrompt(null, row);

    public (object Raw, ConsoleKeyInfo Key, bool OtherBinding) Read(Action<ConsoleKeyInfo?, object?> trigger)
    {
        try
        {
            var raw = _read.Invoke(null, null)!;
            var binding = ((IDictionary)_dispatch.GetValue(_editor)!)[raw];
            // Keep our own Space/-/@ keys inside the current menu instead of
            // closing the pipe and invoking a new key handler on each one.
            return (raw, (ConsoleKeyInfo)_convert.Invoke(raw, null)!, binding != null && !Equals(_action?.GetValue(binding), trigger));
        }
        catch (TargetInvocationException e) when (e.InnerException != null)
        {
            ExceptionDispatchInfo.Capture(e.InnerException).Throw();
            throw;
        }
    }

    public int EndRow(int length) => (int)_y.GetValue(_point.Invoke(_editor, _point.GetParameters().Length == 1 ? [length] : [length, null]))!;
    public int PromptTop => (int)_initialY.GetValue(_editor)!;
    public void Scrolled(int count) => _initialY.SetValue(_editor, PromptTop - count);
}
