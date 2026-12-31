using System.Collections;
using System.Management.Automation;

namespace OverComplete;

public sealed record ProviderContext(string Command, IReadOnlyList<string> Arguments, string Prefix, string Directory, int Cursor);
public sealed record Suggestion(string Value, string Description = "", CompletionKind Kind = CompletionKind.Value, string Example = "")
{
    public string Group { get; init; } = "";
}

/// <summary>Called synchronously once per explicit request on the foreground runspace.</summary>
public interface ICompletionProvider
{
    IEnumerable<Suggestion> Complete(ProviderContext context);
}

public sealed class ProviderRegistry
{
    private readonly Dictionary<string, object> _handlers = new(StringComparer.OrdinalIgnoreCase);
    public string[] Names => _handlers.Keys.Order(StringComparer.OrdinalIgnoreCase).ToArray();

    public void Register(string command, object handler, bool force)
    {
        if (!Catalog.ValidName(command) || handler is not (ScriptBlock or ICompletionProvider))
            throw new ArgumentException("Use a simple CLI name and a script block or ICompletionProvider.");
        if (!force && _handlers.ContainsKey(command)) throw new InvalidOperationException("Provider exists. Use -Force to replace it.");
        _handlers[command] = handler;
    }

    public bool Remove(string command) => _handlers.Remove(command);

    internal CompletionItem[] Request(Input input, string directory, int cursor)
    {
        if (!_handlers.TryGetValue(input.Tool, out var provider)) return [];
        var context = new ProviderContext(input.Tool, input.Before, input.Prefix, directory, cursor);
        var output = provider is ScriptBlock script ? script.Invoke(context).Select(Convert) : ((ICompletionProvider)provider).Complete(context);
        var rows = new List<CompletionItem>();
        foreach (var suggestion in output.Take(512))
        {
            if (suggestion == null || !Input.SafeText(suggestion.Value)) continue;
            int match = Ranking.Match(suggestion.Value, input.Prefix);
            if (match < 0) continue;
            rows.Add(new(suggestion.Value, Input.Literal(suggestion.Value, input.Quote), suggestion.Description, suggestion.Kind,
                input.Tool, input.Start, input.Length, match + 100, suggestion.Example) { Group = suggestion.Group });
        }
        return rows.OrderByDescending(r => r.Score).Take(256).ToArray();
    }

    private static Suggestion? Convert(PSObject obj)
    {
        if (obj?.BaseObject is Suggestion typed) return typed;
        if (obj?.BaseObject is string name) return new(name);
        if (obj == null) return null;
        string Get(string key) => (obj.BaseObject is IDictionary map ? map[key] : obj.Properties[key]?.Value)?.ToString() ?? "";
        return new(Get("Value"), Get("Description"), Enum.TryParse<CompletionKind>(Get("Kind"), true, out var k) ? k : CompletionKind.Value, Get("Example")) { Group = Get("Group") };
    }
}
