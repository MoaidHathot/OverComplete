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
    private enum Step { Start, Click, Submit, Project, Navigate, Inspect, Back, ChangeTheme, Groups, Select, Single, Expand, Scroll, Return }
    private Step _step;
    private nint _focus;
    private object? _card, _slot;
    private Rect _bounds;
    private double _paneWidth;
    private int _project, _hidden, _overflow;
    private const string Down = "\x1b[B", Esc = "\x1b", F1 = "\x1bOP", Cancel = "\x1b[17~";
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

    private void Capture(Window popup, string name)
    {
        var image = new RenderTargetBitmap((int)popup.Width, (int)popup.Height, 96, 96, PixelFormats.Pbgra32);
        image.Render((Visual)popup.Content);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(image));
        using var file = File.Create(Path.Combine(_root, name));
        png.Save(file);
    }

    private static Rect Bounds(Window popup) => new(popup.Left, popup.Top, popup.Width, popup.Height);
    private static IEnumerable<Border> Rows(Window popup) => All<Border>(popup).Where(b => b.IsVisible && b.Height == 33);

    private void CheckProject(Window popup, TextBlock[] labels)
    {
        var pane = All<ScrollViewer>(popup).Single(s => s.IsVisible);
        if (_project == 0)
        {
            _card = popup.Content;
            _slot = Rows(popup).First();
            _bounds = Bounds(popup);
            _paneWidth = pane.ViewportWidth;
            popup.IsVisibleChanged += (_, _) => { if (_step == Step.Navigate && !popup.IsVisible) _hidden++; };
            Capture(popup, "native-project.png");
        }
        if (pane.ScrollableHeight > 0) _overflow++;
        bool changed = !ReferenceEquals(_card, popup.Content) || !ReferenceEquals(_slot, Rows(popup).First());
        bool moved = Bounds(popup) != _bounds || pane.ViewportWidth != _paneWidth;
        string suffix = $"Worker{_project:00}.csproj";
        bool wrapped = labels.Any(t => t.Text.StartsWith("src") && t.Text.EndsWith(suffix) && t.TextWrapping == TextWrapping.Wrap &&
            t.TextTrimming == TextTrimming.None && t.ActualHeight > 20 && t.TranslatePoint(new Point(0, t.ActualHeight), pane).Y <= pane.ActualHeight);
        bool metadata = labels.Any(t => t.Text.Contains("net10.0")) && labels.Any(t => t.Text.Contains($"queue {_project:00}."));
        File.AppendAllText(Path.Combine(_root, "probe.log"), $"{suffix} wrapped={wrapped} metadata={metadata} rebuilt={changed} hidden={_hidden} moved={moved} overflow={_overflow}\n");
        if (!wrapped || !metadata || changed || moved || _hidden != 0)
            throw new InvalidOperationException("Project paths, selection details or popup geometry changed unexpectedly. See probe.log.");
    }

    private void Tick(DateTimeOffset now)
    {
        try
        {
            var popup = Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w.Title == "OverComplete suggestions" && w.IsVisible);
            var tab = _shell.FocusedTab;
            File.AppendAllText(Path.Combine(_root, "probe.log"), $"{_step} {tab?.Id} focus={GetFocus()} popup={popup != null}\n");
            if (tab == null || !File.Exists(Path.Combine(_root, "ready"))) return;
            if (_step == Step.Start)
            {
                _focus = GetFocus();
                tab.SendText("ocfixture ");
                _step = Step.Click;
                return;
            }
            if (_focus == 0 || GetFocus() != _focus || popup?.IsActive == true) throw new InvalidOperationException("Popup took focus");
            if (popup == null)
            {
                if (_step == Step.Submit)
                {
                    if (File.Exists(Path.Combine(_root, "answer"))) throw new InvalidOperationException("Click executed the command");
                    tab.SendText("\r");
                    _step = Step.Project;
                }
                else if (_step == Step.Project && File.Exists(Path.Combine(_root, "answer")))
                {
                    if (File.ReadAllText(Path.Combine(_root, "answer")) != "release") throw new InvalidOperationException("Wrong insertion");
                    tab.SendText("dotnet run --project src");
                    _step = Step.Navigate;
                }
                else if (_step == Step.ChangeTheme)
                {
                    tab.SendText("Set-OverCompleteTheme Midnight -Style Clean -SessionOnly\rmake ");
                    _step = Step.Groups;
                }
                return;
            }
            if (All<ScrollViewer>(popup).Any(s => s.IsVisible && s.ComputedVerticalScrollBarVisibility == Visibility.Visible))
                throw new InvalidOperationException("Unexpected scrollbar");
            if (All<Image>(popup).Any(i => i.IsVisible && i.Source != null)) throw new InvalidOperationException("Decorative image in a live menu");
            var labels = All<TextBlock>(popup).Where(t => t.IsVisible).ToArray();
            bool Has(string text) => labels.Any(t => t.Text == text);
            switch (_step)
            {
                case Step.Click:
                    Capture(popup, "native.png");
                    var row = Rows(popup).First(b => All<TextBlock>(b).Any(t => t.Text == "release"));
                    row.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 1, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });
                    _step = Step.Submit;
                    break;
                case Step.Navigate when Has($"{_project + 1}/14") && labels.Any(t => t.Text.Contains("net10.0")):
                    CheckProject(popup, labels);
                    if (_project < 12) { _project++; tab.SendText(Down); break; }
                    if (_overflow != 6) throw new InvalidOperationException("Did not exercise alternating overflowing and short documentation");
                    Capture(popup, "native-scrolled.png");
                    tab.SendText(F1);
                    _step = Step.Inspect;
                    break;
                case Step.Inspect when !Rows(popup).Any() && Has("13/14") && labels.Any(t => t.Text.EndsWith("Worker12.csproj")):
                    tab.SendText(Esc);
                    _step = Step.Back;
                    break;
                case Step.Back when Rows(popup).Any() && Has("13/14"):
                    CheckProject(popup, labels);
                    tab.SendText(Cancel);
                    _step = Step.ChangeTheme;
                    break;
                case Step.Groups when Has("1/7"):
                    Capture(popup, "native-clean.png");
                    int icons = All<System.Windows.Shapes.Path>(popup).Where(p => p.IsVisible).Select(p => p.Data.ToString()).Distinct().Count();
                    if (!Has("DEVELOPMENT") || !Has("TESTS") || !Has("RELEASE") || !Has("Start the stack with hot reload") || icons < 6)
                        throw new InvalidOperationException("Missing Clean sections, summaries or action icons");
                    tab.SendText(Down + Down + Down);
                    _step = Step.Select;
                    break;
                case Step.Select when Has("4/7"):
                    tab.SendText(Cancel + "ocfixture test");
                    _step = Step.Single;
                    break;
                case Step.Single when Has("1/1"):
                    tab.SendText(F1);
                    _step = Step.Expand;
                    break;
                case Step.Expand when All<ScrollViewer>(popup).Any(p => p.IsVisible && p.ScrollableHeight > 0):
                    tab.SendText("\x1b[6~");
                    _step = Step.Scroll;
                    break;
                case Step.Scroll when All<ScrollViewer>(popup).Any(p => p.IsVisible && p.VerticalOffset > 0):
                    tab.SendText(Esc);
                    _step = Step.Return;
                    break;
                case Step.Return when Rows(popup).Count() == 1 && Has("test"):
                    tab.SendText(Esc);
                    File.WriteAllText(Path.Combine(_root, "pass"), "ok");
                    Dispose();
                    break;
            }
        }
        catch (Exception e) { File.WriteAllText(Path.Combine(_root, "fail"), e.ToString()); Dispose(); }
    }
}
