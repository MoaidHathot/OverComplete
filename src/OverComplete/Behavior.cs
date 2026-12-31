using System.Text.Json;

namespace OverComplete;

// Snapshot aliases on the editor thread. Never evaluate user input or call
// a runspace from PowerShell's predictor thread.
public sealed class Behavior
{
    public int Delay { get; init; }
    public bool AutoOpen { get; init; } = true;
    public bool HistoryRanking { get; init; } = true;
    public bool NativePopup { get; init; } = true;
    public string[] Disabled { get; init; } = [];
    public string[] Manual { get; init; } = [];
    public string[] Bridge { get; init; } = [];
    public Dictionary<string, string> Aliases { get; init; } = new();
    private readonly Dictionary<string, string[]> _aliases = new(StringComparer.OrdinalIgnoreCase);

    public static Behavior Parse(string json, string[] shellAliases)
    {
        var value = JsonSerializer.Deserialize<Behavior>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? throw new InvalidDataException("Invalid behavior settings");
        if (value.Delay is < 0 or > 1500 || value.Disabled == null || value.Manual == null || value.Bridge == null || value.Aliases == null)
            throw new InvalidDataException("Invalid completion options");
        foreach (var pair in shellAliases)
        {
            int split = pair.IndexOf('=');
            if (split > 0) value._aliases[pair[..split]] = [Input.ToolName(pair[(split + 1)..])];
        }
        foreach (var (key, text) in value.Aliases)
        {
            var parts = text?.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (!Catalog.ValidName(key) || parts == null || parts.Length is 0 or > 16 || !Catalog.ValidName(parts[0]) || parts.Any(p => !Input.SafeText(p)))
                throw new InvalidDataException("An alias needs a name and a command with literal arguments.");
            value._aliases[key] = parts;
        }
        return value;
    }

    internal bool Allows(string tool, bool manual) => !Disabled.Contains(tool, StringComparer.OrdinalIgnoreCase) &&
        (manual || !Manual.Contains(tool, StringComparer.OrdinalIgnoreCase));

    internal Input? Resolve(Input input, bool manual, Catalog catalog)
    {
        for (int depth = 0; depth < 8; depth++)
        {
            if (!Allows(input.Tool, manual)) return null;
            if (_aliases.TryGetValue(input.Tool, out var alias))
            {
                input = input with { Tool = alias[0], Before = [.. alias.Skip(1), .. input.Before] };
                continue;
            }
            string[] args = input.Before;
            string root = input.Tool.ToLowerInvariant();
            if (root == "dotnet" && args is ["dnx", ..] or ["tool", "exec" or "execute", ..])
            {
                input = input with { Tool = "dnx", Before = args[(args[0] == "dnx" ? 1 : 2)..] };
                continue;
            }
            if (root == "dnx" && catalog.Find("dnx") is { } dnx)
            {
                string? package = null;
                int i = 0;
                for (; i < args.Length; i++)
                {
                    var word = args[i];
                    if (word == "--") break;
                    if (word.StartsWith('-'))
                    {
                        if (!word.Contains('=')) i += dnx.Options.FirstOrDefault(o => o.Matches(word))?.Args.Length ?? 0;
                    }
                    else package ??= word.Split('@')[0];
                }
                if (i >= args.Length || package == null) return input;
                if (!Catalog.ValidName(package)) return null;
                input = input with { Tool = package, Before = args[(i + 1)..] };
                continue;
            }
            int first = (root, args) switch
            {
                ("npx" or "bunx" or "uvx" or "sudo" or "env", _) => 0,
                ("npm" or "pnpm" or "yarn", ["exec" or "dlx", ..]) => 1,
                ("bun", ["x", ..]) or ("pipx", ["run", ..]) => 1,
                ("uv", ["tool", "run", ..]) => 2,
                _ => -1
            };
            if (first < 0) return input;
            while (first < args.Length)
            {
                string a = args[first];
                if (a == "--") { first++; break; }
                if (root == "env" && a.Contains('=')) { first++; continue; }
                if (!a.StartsWith('-')) break;
                if (a is "-c" or "--call" or "--command") return null;
                first += a is "--package" or "-p" or "--from" or "--spec" or "--python" or "--with" or "--user" or "-u" or "-C" or "--cwd" or "--registry" ? 2 : 1;
            }
            if (first > args.Length) return null;
            if (first == args.Length) return input.Prefix.StartsWith('-') ? input : input with { Tool = "", Before = [] };
            string tool = Input.ToolName(args[first]);
            int version = tool.IndexOf('@');
            if (version > 0) tool = tool[..version];
            if (!Catalog.ValidName(tool)) return null;
            input = input with { Tool = tool, Before = args[(first + 1)..] };
        }
        return null;
    }
}
