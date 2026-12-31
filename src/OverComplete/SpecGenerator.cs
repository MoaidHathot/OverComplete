using System.Management.Automation.Language;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace OverComplete;

public sealed record ToolUsage(string Name, int Count);

public static class SpecGenerator
{
    public static async Task<string[]> ListCarapaceAsync(string executable)
    {
        var json = await ToolProcess.ReadAsync(executable, ["--list"], Path.GetDirectoryName(executable)!, 3000, default, maxChars: 8 * 1024 * 1024).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.EnumerateObject().Select(p => p.Name).Where(Catalog.ValidName).ToArray();
    }

    private static readonly Regex Ansi = new(@"\x1B(?:\[[0-?]*[ -/]*[@-~]|\][^\x07]*\x07)");
    private static readonly Regex Command = new(@"^(?<verb>[\w][\w.-]*)(?:\s*,\s*(?<verb>[\w][\w.-]*))*(?::\s+|\s{2,})(?<description>\S.+)$");
    private static readonly Regex Flag = new(@"^(?<flag>--?[\w?][\w.?:-]*)(?:\s*[,|/]\s*(?<flag>--?[\w?][\w.?:-]*))*(?<tail>.*)$");
    private static readonly Regex Argument = new(@"^(?: |=|\[=)(?<value><[^>]+>|\[[^\]]+\]|\{[^}]+\}|[A-Z][\w-]*|string(?:Array|s)?|int|float|path|file|duration)(?:\])?(?=\s|$)");

    public static ToolUsage[] Frequent(string[] lines, int limit)
    {
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in lines.TakeLast(3000).Where(l => !string.IsNullOrWhiteSpace(l) && l.Length < 4096))
        {
            var ast = Parser.ParseInput(line, out _, out _);
            foreach (var cmd in ast.FindAll(a => a is CommandAst, false).Cast<CommandAst>())
            {
                if (cmd.GetCommandName() is not { } text) continue;
                string name = Input.ToolName(text);
                if (Catalog.ValidName(name)) counts[name] = counts.GetValueOrDefault(name) + 1;
            }
        }
        return counts.OrderByDescending(c => c.Value).Take(limit).Select(c => new ToolUsage(c.Key, c.Value)).ToArray();
    }

    public static string FromHelp(string name, string text)
    {
        CheckName(name);
        var spec = Parse(text);
        spec["name"] = name;
        return Serialize(spec);
    }

    // Only an explicit generation request invokes a tool. Never run instructions
    // from its output. Nested help is opt-in, count-limited and time-limited.
    public static async Task<string> FromToolAsync(string name, string executable, string cwd, string helpFlag, int depth)
    {
        CheckName(name);
        if (!Path.IsPathFullyQualified(executable) || helpFlag is not ("--help" or "-h" or "/?" or "-?") || depth is < 0 or > 2)
            throw new ArgumentException("Use an absolute executable path, a help flag and depth 0, 1 or 2.");
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        int remaining = 32;
        async Task<JsonObject> Generate(string[] path)
        {
            remaining--;
            // git <verb> --help opens the manual in a browser on Windows.
            string flag = path.Length != 0 && name.Equals("git", StringComparison.OrdinalIgnoreCase) ? "-h" : helpFlag;
            string text = await ToolProcess.ReadAsync(executable, [.. path, flag], cwd, 5000, stop.Token, help: true).ConfigureAwait(false);
            var node = Parse(text);
            if (path.Length < depth && node["commands"] is JsonObject commands)
            {
                foreach (var pair in commands.ToArray())
                {
                    if (remaining <= 0 || stop.IsCancellationRequested) break;
                    string verb = pair.Key.Split(',')[0];
                    if (!Catalog.ValidName(verb)) continue;
                    try
                    {
                        var child = await Generate([.. path, verb]).ConfigureAwait(false);
                        child["about"] = pair.Value?["about"]?.GetValue<string>();
                        commands[pair.Key] = child;
                    }
                    catch (Exception ex) when (ex is InvalidDataException or OperationCanceledException) { }
                }
            }
            return node;
        }
        var result = await Generate([]).ConfigureAwait(false);
        result["name"] = name;
        return Serialize(result);
    }

    private static void CheckName(string name)
    {
        if (!Catalog.ValidName(name)) throw new ArgumentException("Invalid command name.");
    }

    private static string Serialize(JsonObject spec) => spec.ToJsonString(new JsonSerializerOptions(JsonSerializerOptions.Default) { WriteIndented = true }) + "\n";

    private static JsonObject Parse(string text)
    {
        var result = new JsonObject();
        JsonObject options = [], commands = [];
        bool inCommands = false;
        JsonObject? continuation = null;
        foreach (var raw in text.Split('\n'))
        {
            if (raw.Length > 4096) continue;
            string line = Ansi.Replace(raw, "").Replace("\t", "    ").TrimEnd();
            string trimmed = line.TrimStart();
            int indent = line.Length - trimmed.Length;
            if (trimmed.Length == 0) { continuation = null; continue; }
            if (indent == 0 && !trimmed.StartsWith('-'))
            {
                inCommands = trimmed.Contains("commands", StringComparison.OrdinalIgnoreCase) ||
                    trimmed.Contains("subcommands", StringComparison.OrdinalIgnoreCase) || trimmed.Contains("git help ", StringComparison.Ordinal);
                continuation = null;
                if (result.Count == 0 && !inCommands && !trimmed.EndsWith(':') && !trimmed.StartsWith("usage", StringComparison.OrdinalIgnoreCase))
                    result["about"] = trimmed;
                continue;
            }
            if (trimmed.StartsWith('-') && Flag.Match(trimmed.Replace("--[no-]", "--")) is { Success: true } match)
            {
                string[] names = match.Groups["flag"].Captures.Select(c => c.Value).ToArray();
                string tail = match.Groups["tail"].Value;
                var option = new JsonObject();
                if (Argument.Match(tail) is { Success: true } arg)
                {
                    string value = arg.Groups["value"].Value;
                    string key = value.Trim('<', '>', '[', ']');
                    var param = new JsonObject { ["name"] = key };
                    if (value.StartsWith('{')) param["choices"] = JsonSerializer.SerializeToNode(value.Trim('{', '}').Split(',', StringSplitOptions.TrimEntries));
                    else if (Regex.IsMatch(key, "^(path|file|filename|configfile)$", RegexOptions.IgnoreCase)) param["values"] = "files";
                    else if (Regex.IsMatch(key, "^(dir|directory|folder)$", RegexOptions.IgnoreCase)) param["values"] = "folders";
                    option["args"] = new JsonArray(param);
                    if (tail.StartsWith('=')) option["equals"] = true;
                    tail = tail[arg.Length..];
                }
                option["about"] = tail.Trim();
                options[string.Join(", ", names)] = option;
                continuation = option;
            }
            else if (inCommands && indent <= 6 && Command.Match(trimmed) is { Success: true } cmd)
            {
                var description = cmd.Groups["description"].Value;
                var aliases = string.Join(", ", cmd.Groups["verb"].Captures.Select(c => c.Value));
                commands[aliases] = continuation = new JsonObject { ["about"] = description };
            }
            else if (continuation != null && indent >= 8)
                continuation["about"] = (continuation["about"]!.GetValue<string>() + " " + trimmed).Trim();
            else if (result.Count == 0 && !inCommands && !trimmed.StartsWith('[')) result["about"] = trimmed;
        }
        if (commands.Count + options.Count == 0) throw new InvalidDataException("No options or commands recognized. Try -HelpFlag -h or supply -HelpText.");
        if (commands.Count > 0) result["commands"] = commands;
        if (options.Count > 0) result["options"] = options;
        return result;
    }
}
