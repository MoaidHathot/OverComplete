using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using OverShell.Core.Extensibility;

// Loaded only in the disposable private-desktop fixture by tests/native.ps1.
public sealed class Probe : IExtension
{
    public string Id => "oc.fixture";
    private IShell _shell = null!;
    private string _root = "";
    private int _step;
    private nint _focus;
    [DllImport("user32.dll")] private static extern nint GetFocus();

    public void Initialize(IShell shell)
    {
        _root = Environment.GetEnvironmentVariable("OC_FIXTURE") ?? throw new InvalidOperationException();
        _shell = shell;
        File.WriteAllText(Path.Combine(_root, "probe.log"), "initialized\n");
        _shell.Heartbeat += Tick;
    }
    public void Dispose() => _shell.Heartbeat -= Tick;

    private static IEnumerable<T> All<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match) yield return match;
            foreach (var nested in All<T>(child)) yield return nested;
        }
    }

    private void Tick(DateTimeOffset now)
    {
        try
        {
            var popup = Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w.Title == "OverComplete suggestions" && w.IsVisible);
            var tab = _shell.FocusedTab;
            File.AppendAllText(Path.Combine(_root, "probe.log"), $"{_step} {tab?.Id} focus={GetFocus()} popup={popup != null}\n");
            if (tab == null || !File.Exists(Path.Combine(_root, "ready"))) return;
            if (_step == 0)
            {
                _focus = GetFocus();
                tab.SendText("ocfixture ");
                _step++;
            }
            else if (_step == 1 && popup != null)
            {
                if (popup.IsActive || _focus == 0 || GetFocus() != _focus) throw new InvalidOperationException("Popup took focus");
                var image = new RenderTargetBitmap((int)popup.Width, (int)popup.Height, 96, 96, PixelFormats.Pbgra32);
                image.Render((Visual)popup.Content);
                var png = new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(image));
                using (var file = File.Create(Path.Combine(_root, "native.png"))) png.Save(file);
                var row = All<Border>(popup).First(b => b.Height == 33 && All<TextBlock>(b).Any(t => t.Text == "release"));
                row.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 1, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });
                _step++;
            }
            else if (_step == 2 && popup == null)
            {
                if (GetFocus() != _focus || File.Exists(Path.Combine(_root, "answer"))) throw new InvalidOperationException("Unexpected execution or focus change");
                tab.SendText("\r");
                _step++;
            }
            else if (_step == 3 && File.Exists(Path.Combine(_root, "answer")))
            {
                if (File.ReadAllText(Path.Combine(_root, "answer")) != "release") throw new InvalidOperationException("Wrong insertion");
                File.WriteAllText(Path.Combine(_root, "pass"), "ok");
                Dispose();
            }
        }
        catch (Exception e) { File.WriteAllText(Path.Combine(_root, "fail"), e.ToString()); Dispose(); }
    }
}
