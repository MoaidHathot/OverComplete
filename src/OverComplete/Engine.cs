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
    private readonly ConcurrentDictionary<string, int> _history = new(StringComparer.OrdinalIgnoreCase);
    internal volatile Behavior Policy = new();

    // Only boost known grammar. Never learn arbitrary arguments, file paths or
    // previous command lines as completion candidates.
    internal void Observe(string line)
    {
        if (!Policy.HistoryRanking || line.Length is 0 or > 4096 || line.Contains('\n')) return;
        var raw = Input.Parse(line + " ", line.Length + 1);
        if (raw == null || Policy.Resolve(raw, true, catalog) is not { } input || catalog.Find(input.Tool) is not { } node) return;
        void Boost(string key) => _history.AddOrUpdate(key, 1, (_, count) => Math.Min(8, count + 1));
        string context = node.Name;
        Boost("commands " + context);
        foreach (var word in input.Before)
        {
            if (word == "--") break;
            if (word.StartsWith('-'))
            {
                var flag = node.Options.FirstOrDefault(o => o.Matches(word));
                if (flag == null) break;
                Boost(context + " " + flag.Name);
                if (flag.Args.Length > 0) break;
            }
            else if (node.Commands.FirstOrDefault(c => c.Matches(word)) is { } child)
            {
                node = child;
                context += " " + node.Name;
                Boost(context);
            }
            else break;
        }
    }

    internal void Accepted(string directory, CompletionItem item)
    {
        if (_usage.Count > 2048) _usage.Clear();
        _usage.AddOrUpdate((directory, item.Source, item.Label), 1, (_, count) => Math.Min(5, count + 1));
    }

    internal Result Query(string line, int cursor, string directory, Func<ValueRequest, IReadOnlyList<Candidate>>? values = null,
        Ast? ast = null, CancellationToken stop = default, bool manual = true)
    {
        var policy = Policy;
        var scoped = catalog.ForDirectory(directory);
        if (Input.Parse(line, cursor, ast) is not { } raw || policy.Resolve(raw, manual, scoped) is not { } input) return Result.Empty;
        var node = scoped.Find(input.Tool);
        string context = node?.Name ?? input.Tool;
        string filter = input.Prefix, lead = "";
        string[] before = input.Before;
        var rows = new Dictionary<string, CompletionItem>(StringComparer.Ordinal);

        void Add(Candidate value)
        {
            if (!Input.SafeText(value.Value) || stop.IsCancellationRequested) return;
            var label = value.Label ?? value.Value;
            var match = value.Kind == CompletionKind.Project
                ? Ranking.Match(value.Value.Replace('\\', '/'), filter.Replace('\\', '/'))
                : Ranking.Match(value.Value, filter);
            if (match < 0) return;
            int score = match + value.Priority + 20 * _usage.GetValueOrDefault((directory, context, label));
            if (policy.HistoryRanking && value.Kind is CompletionKind.Command or CompletionKind.Tool or CompletionKind.Option)
                score += 8 * _history.GetValueOrDefault(context + " " + value.Value);
            string text = lead + Input.Literal(value.Value, input.Quote);
            if (rows.TryGetValue(text, out var other) && other.Score >= score) return;
            rows[text] = new(label, text, value.Description, value.Kind, context, input.Start, input.Length,
                score, value.Example, value.Image, value.Dangerous, value.AppendSpace, value.Tag, value.Detail, value.DirectoryPath)
            { Group = value.Group, LocalFile = value.LocalFile };
        }
        Result Finish() => new(context, filter, rows.Values.OrderByDescending(i => i.Score)
            .ThenBy(i => i.Label, StringComparer.OrdinalIgnoreCase).Take(256).ToArray());

        if (input.Tool.Length == 0)
        {
            context = "commands";
            foreach (var tool in scoped.Tools)
                if (policy.Allows(tool.Name, manual)) Add(new(tool.Name, tool.About, CompletionKind.Tool, tool.Example, tool.Priority, tool.Image, Group: tool.Group));
            return Finish();
        }

        var used = new HashSet<Spec>();
        var inherited = new List<Spec>();
        bool literal = false;
        int positional = 0;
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
                literal = true;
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
            positional++;
        }

        void Provider(string provider)
        {
            if (values == null || stop.IsCancellationRequested) return;
            foreach (var candidate in values(new(provider, input.Tool, before, filter, directory)))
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
            var aliases = string.Join(", ", item.Names.Where(n => n != name));
            string detail = aliases.Length > 0 ? "Also: " + aliases : "";
            if (item.Repeat) detail = detail.Length == 0 ? "Repeatable" : "Repeatable · " + detail;
            if (item.Args.Any(a => a.Choices.Length > 0))
            {
                var choices = item.Args.SelectMany(a => a.Choices).Select(c => c.Name).Take(13).ToArray();
                detail = "Values: " + string.Join(", ", choices.Take(12)) + (choices.Length > 12 ? " …" : "") + (detail.Length > 0 ? " · " + detail : "");
            }
            Add(new(name + (equals ? "=" : ""), item.About, kind, item.Example, item.Priority + (kind == CompletionKind.Option ? -50 : 40),
                item.Image, item.Dangerous, !equals, name + annotation, aliases, detail, Group: item.Group));
        }
        if (!literal && pending == null)
        {
            if (positional == 0)
                foreach (var command in node.Commands) Include(command, CompletionKind.Command);
            if (filter.StartsWith('-') || !node.Args.Any(a => a.Values.Contains("make-targets")))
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
