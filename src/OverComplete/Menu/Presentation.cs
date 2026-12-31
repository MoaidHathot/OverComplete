namespace OverComplete.Menu;

// Group and annotate only at the presentation boundary. The same ordered
// result drives keyboard navigation, mouse indices and both renderers.
internal static class Presentation
{
    internal static bool IsPath(CompletionItem item) => item.Kind is CompletionKind.File or CompletionKind.Folder or CompletionKind.Project;

    internal static string FullLabel(CompletionItem item) => Cells.Label(IsPath(item) && item.Source == "PowerShell"
        ? item.LocalFile ?? item.DirectoryPath ?? item.Label : item.Label);

    internal static string Category(CompletionItem item)
    {
        if (Cells.Clean(item.Group) is { Length: > 0 } group) return group;
        return item.Kind switch
        {
            CompletionKind.Script => Action(item) switch
            {
                "start" or "stop" or "lint" => "Development",
                "test" => "Tests", "deploy" or "build" => "Release", _ => "Tasks"
            },
            CompletionKind.Tool or CompletionKind.Command => "Commands",
            CompletionKind.Option => "Options", CompletionKind.Folder => "Directories",
            CompletionKind.Project => "Projects", CompletionKind.File => "Files",
            CompletionKind.Branch => "References", CompletionKind.Package => "Packages",
            CompletionKind.Instance => "Workspaces", CompletionKind.Version => "Versions",
            CompletionKind.Host => "Hosts", CompletionKind.Container => "Containers", _ => "Values"
        };
    }

    internal static string Action(CompletionItem item)
    {
        if (item.Kind is not (CompletionKind.Command or CompletionKind.Script)) return item.Kind.ToString().ToLowerInvariant();
        var words = item.Label.Split(['-', ':', '_', ' '], StringSplitOptions.RemoveEmptyEntries);
        var first = words.FirstOrDefault()?.ToLowerInvariant();
        if (words.Any(s => s.Equals("down", StringComparison.OrdinalIgnoreCase) || s.Equals("stop", StringComparison.OrdinalIgnoreCase))) return "stop";
        return first switch
        {
            "dev" or "serve" or "start" or "run" or "preview" or "watch" or "up" => "start",
            "lint" or "format" or "fmt" or "check" => "lint",
            "test" or "tests" or "e2e" or "spec" or "coverage" => "test",
            "publish" or "release" or "ship" or "deploy" => "deploy",
            "pack" or "package" or "build" or "compile" => "build",
            "clean" or "remove" or "delete" => "clean",
            _ => item.Kind == CompletionKind.Script ? "script" : "command"
        };
    }

    public static Result Arrange(Result result, MenuStyle style)
    {
        if (style != MenuStyle.Clean || result.Items.Length < 2) return result;
        var groups = result.Items.GroupBy(Category, StringComparer.OrdinalIgnoreCase);
        // Keep the best match first when filtering. Otherwise use a familiar
        // task order, retaining rank and aliases inside each group.
        if (result.Filter.Length == 0 && result.Items.Any(i => i.Kind == CompletionKind.Script))
            return result with { Items = groups.OrderBy(g => g.Key.ToLowerInvariant() switch
            {
                "development" => 0, "tests" => 1, "release" => 2, "options" => 4, _ => 3
            }).SelectMany(g => g).ToArray() };
        return result with { Items = groups.SelectMany(g => g).ToArray() };
    }

    internal static (string Icon, string Nerd) Glyph(CompletionItem item) => Action(item) switch
    {
        "start" => ("▷", "\uf04b"), "stop" => ("○", "\uf011"), "lint" => ("✓", "\uf0e7"),
        "test" => ("Δ", "\uf0c3"), "build" => ("⬡", "\uf487"), "deploy" => ("↗", "\uf135"),
        "clean" => ("×", "\uf1f8"), "script" => ("›", "\uf120"),
        "file" when item.Image != null => ("▧", "\uf03e"),
        "project" => ("◈", "\uf121"), "file" => ("▪", "\uf15b"), "folder" => ("▰", "\uf07b"),
        "option" => ("⚑", "\uf024"), "branch" => ("⑂", "\ue725"), "tool" => ("◆", "\uf120"),
        "version" => ("@", "\uf02b"), "package" => ("◇", "\uf487"), "instance" => ("●", "\uf108"),
        "container" => ("▣", "\uf308"), "command" => ("›", "\uf489"), _ => ("·", "\uf111")
    };
}

// Unlike centering on every key, scroll only when the highlight leaves the
// visible range. The viewport is local to this edit, never shared across tabs.
internal sealed class ListViewport
{
    private int _first;
    public int Start(int index, int total, int page)
    {
        _first = Math.Clamp(_first, Math.Max(0, index - page + 1), Math.Min(index, Math.Max(0, total - page)));
        return _first;
    }
}
