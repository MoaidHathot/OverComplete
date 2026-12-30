using System.Collections.Concurrent;
using System.Management.Automation.Language;

namespace OverComplete;

internal sealed record ValueRequest(string Provider, string Tool, string[] Arguments, string Prefix, string Directory);
internal sealed record Result(string Context, string Filter, CompletionItem[] Items)
{
    internal static readonly Result Empty = new("", "", []);
}

// Parsing and ranking are independent of the editor. The caller decides whether
// dynamic values may wait for I/O, use the cache, or be omitted altogether.
internal sealed class Engine(Catalog catalog)
{
    private readonly ConcurrentDictionary<(string Directory, string Source, string Label), int> _usage = new();

    internal void Accepted(string directory, CompletionItem item)
    {
        if (_usage.Count > 2048) _usage.Clear();
        _usage.AddOrUpdate((directory, item.Source, item.Label), 1, (_, count) => Math.Min(5, count + 1));
    }

    internal Result Query(string line, int cursor, string directory, Func<ValueRequest, IReadOnlyList<Candidate>>? values = null,
        Ast? ast = null, CancellationToken stop = default)
    {
        var input = Input.Parse(line, cursor, ast);
        if (input is null) return Result.Empty;
        var node = catalog.Find(input.Tool);
        string context = node?.Name ?? input.Tool;
        string filter = input.Prefix, lead = "";
        string[] before = input.Before;
        var rows = new Dictionary<string, CompletionItem>(StringComparer.Ordinal);

        void Add(Candidate value)
        {
            if (!Input.SafeText(value.Value) || stop.IsCancellationRequested) return;
            var label = value.Label ?? value.Value;
            var match = Ranking.Match(value.Value, filter);
            if (match < 0) return;
            int score = match + value.Priority + 20 * _usage.GetValueOrDefault((directory, context, label));
            string text = lead + Input.Literal(value.Value, input.Quote);
            if (rows.TryGetValue(text, out var other) && other.Score >= score) return;
            rows[text] = new(label, text, value.Description, value.Kind, context, input.Start, input.Length,
                score, value.Example, value.Image ?? node?.Image, value.Dangerous, value.AppendSpace, value.Tag, value.Detail, value.DirectoryPath);
        }
        Result Finish() => new(context, filter, rows.Values.OrderByDescending(i => i.Score)
            .ThenBy(i => i.Label, StringComparer.OrdinalIgnoreCase).Take(256).ToArray());

        if (input.Tool.Length == 0)
        {
            context = "commands";
            foreach (var tool in catalog.Tools)
                Add(new(tool.Name, tool.About, CompletionKind.Tool, tool.Example, tool.Priority, tool.Image));
            return Finish();
        }

        // The three launch forms have the same option grammar. An explicit --
        // transfers ownership to the package's CLI, including versioned packages.
        if (input.Tool.Equals("dotnet", StringComparison.OrdinalIgnoreCase) &&
            before is ["dnx", ..] or ["tool", "exec" or "execute", ..])
        {
            before = before[(before[0] == "dnx" ? 1 : 2)..];
            node = catalog.Find("dnx");
            context = "dnx";
        }
        var used = new HashSet<Spec>();
        var inherited = new List<Spec>();
        bool literal = false;
        int positional = 0;
        string? package = null;
        Spec? pending = null;
        int argIndex = 0;
        Spec? Option(string name) => node?.Options.FirstOrDefault(o => o.Matches(name)) ?? inherited.FirstOrDefault(o => o.Matches(name));

        for (int i = 0; node != null && i < before.Length; i++)
        {
            var word = before[i];
            if (pending != null)
            {
                if (++argIndex == pending.Args.Length) pending = null;
                continue;
            }
            if (!literal && word == "--")
            {
                if (node.Name == "dnx" && package != null)
                {
                    node = catalog.Find(package);
                    context = node?.Name ?? package;
                    before = before[(i + 1)..];
                    i = -1;
                    package = null;
                    positional = 0;
                    used.Clear();
                    inherited.Clear();
                }
                else literal = true;
                continue;
            }
            if (!literal && word.StartsWith('-'))
            {
                int eq = word.IndexOf('=');
                if (Option(eq < 0 ? word : word[..eq]) is { } option)
                {
                    used.Add(option);
                    if (eq < 0 && option.Args.Length > 0) { pending = option; argIndex = 0; }
                }
                continue;
            }
            if (!literal && positional == 0 && node.Commands.FirstOrDefault(c => c.Matches(word)) is { } child)
            {
                context += " " + child.Name;
                inherited.AddRange(node.Options.Where(o => o.Inherited));
                node = child;
                continue;
            }
            if (node.Name == "dnx" && positional == 0) package = word.Split('@')[0];
            positional++;
        }

        void Provider(string provider)
        {
            if (values == null || stop.IsCancellationRequested) return;
            foreach (var candidate in values(new(provider, node?.Name == "dnx" ? "dnx" : context.Split(' ')[0], before, filter, directory)))
                Add(candidate);
        }
        if (node == null) { Provider("external"); return Finish(); }
        if (!literal && pending == null && filter.StartsWith('-') && filter.IndexOf('=') is int sep && sep > 0 &&
            Option(filter[..sep]) is { Args.Length: > 0 } joined)
        {
            pending = joined;
            argIndex = 0;
            lead = filter[..(sep + 1)];
            filter = filter[(sep + 1)..];
        }

        void Include(Spec item, CompletionKind kind)
        {
            // Prefer the descriptive long form until a short alias is a better match.
            var name = item.Names.MaxBy(n => Ranking.Match(n, filter) * 10 + (n.StartsWith("--", StringComparison.Ordinal) ? 1 : 0))!;
            var annotation = item.Args.Length == 0 ? "" : " " + string.Join(' ', item.Args.Select(a => $"<{a.Name}>"));
            var equals = item.EqualsValue && item.Args.Length > 0;
            Add(new(name + (equals ? "=" : ""), item.About, kind, item.Example, item.Priority + (kind == CompletionKind.Option ? -50 : 40),
                item.Image, item.Dangerous, !equals, name + annotation, string.Join(", ", item.Names.Where(n => n != name))));
        }
        if (!literal && pending == null)
        {
            if (positional == 0)
                foreach (var command in node.Commands) Include(command, CompletionKind.Command);
            foreach (var option in node.Options.Concat(inherited))
                if (option.Repeat || !used.Contains(option)) Include(option, CompletionKind.Option);
        }
        var arg = pending != null ? pending.Args[argIndex] : positional < node.Args.Length ? node.Args[positional] :
            node.Args.LastOrDefault() is { Many: true } last ? last : null;
        if (literal && context.StartsWith("git ", StringComparison.Ordinal)) Provider("files");
        else if (arg != null && (pending != null || literal || !filter.StartsWith('-')))
        {
            foreach (var choice in arg.Choices) Add(new(choice.Name, choice.About, CompletionKind.Value, Priority: 30));
            foreach (var source in arg.Values) Provider(source);
        }
        else if (literal && node.Name != "dnx" && arg == null) Provider("files");
        return Finish();
    }
}
