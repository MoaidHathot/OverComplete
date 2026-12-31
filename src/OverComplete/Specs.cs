using System.Text.Json;
using System.Text.RegularExpressions;

namespace OverComplete;

// The data-only subset of figxit-specs' generated.json. A spec can select a
// provider by name, never define a command to execute or a script to evaluate.
internal sealed record Spec(string[] Names, string About, string Example, Argument[] Args,
    Spec[] Commands, Spec[] Options, bool Repeat, bool Inherited, bool EqualsValue,
    bool Dangerous, int Priority, string? Image)
{
    public string Name => Names[0];
    public string Group { get; init; } = "";
    public bool Matches(string name) => Names.Contains(name, StringComparer.Ordinal);

    // Help output normally knows flag names but not e.g. that checkout takes
    // branches. Overlay it on shipped knowledge without discarding providers.
    public Spec Overlay(Spec extra)
    {
        static Spec[] Merge(Spec[] shipped, Spec[] added)
        {
            if (shipped.Length == 0) return added;
            var result = shipped.ToList();
            var aliases = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < shipped.Length; i++)
                foreach (var name in shipped[i].Names) aliases[name] = i;
            foreach (var child in added)
            {
                int index = child.Names.Select(n => aliases.GetValueOrDefault(n, -1)).FirstOrDefault(i => i >= 0, -1);
                if (index < 0) result.Add(child);
                else result[index] = result[index].Overlay(child);
            }
            return result.ToArray();
        }
        return extra with
        {
            Names = Names.Union(extra.Names).ToArray(),
            About = extra.About.Length == 0 ? About : extra.About,
            Example = extra.Example.Length == 0 ? Example : extra.Example,
            Group = extra.Group.Length == 0 ? Group : extra.Group,
            Priority = extra.Priority == 0 ? Priority : extra.Priority,
            Args = extra.Args.Length == 0 || Args.Length > 0 && extra.Args.All(a => a.Choices.Length + a.Values.Length == 0) ? Args : extra.Args,
            Image = extra.Image ?? Image, Dangerous = Dangerous || extra.Dangerous,
            Inherited = Inherited || extra.Inherited, Repeat = Repeat || extra.Repeat,
            Commands = Merge(Commands, extra.Commands), Options = Merge(Options, extra.Options)
        };
    }
}

internal sealed record Argument(string Name, bool Many, string[] Values, Choice[] Choices);
internal sealed record Choice(string Name, string About);

public sealed class Catalog
{
    private readonly Dictionary<string, Spec> _tools = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _errors = [];
    private readonly Dictionary<string, Catalog> _projects = new(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
    public string[] Projects => _projects.Keys.ToArray();

    internal Catalog ForDirectory(string directory)
    {
        if (_projects.Count == 0 || !Path.IsPathFullyQualified(directory)) return this;
        string? current = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
        while (current != null)
        {
            if (_projects.TryGetValue(current, out var catalog)) return catalog;
            current = Path.GetDirectoryName(current);
        }
        return this;
    }

    // Load approved snapshots only. No traversal or code evaluation in the
    // checkout, including on directory changes and on prediction threads.
    public void LoadProjects(string directory)
    {
        if (!Directory.Exists(directory)) return;
        foreach (var file in Directory.EnumerateFiles(directory, "*.json"))
        {
            try
            {
                if (new FileInfo(file).Length > 16 * 1024 * 1024) throw new InvalidDataException("Project snapshot is too large.");
                using var doc = JsonDocument.Parse(File.ReadAllText(file));
                var root = doc.RootElement.GetProperty("Root").GetString()!;
                if (!Path.IsPathFullyQualified(root)) throw new InvalidDataException("Invalid project path");
                var local = new Catalog();
                foreach (var pair in _tools) local._tools.Add(pair.Key, pair.Value);
                foreach (var spec in doc.RootElement.GetProperty("Specs").EnumerateArray())
                {
                    using var json = JsonDocument.Parse(spec.GetString()!, new() { MaxDepth = 40 });
                    var name = Text(json.RootElement, "name");
                    if (!ValidName(name)) throw new InvalidDataException("Invalid project tool");
                    var parsed = Parse(json.RootElement, [name], directory);
                    local._tools[name] = local.Find(name)?.Overlay(parsed) ?? parsed;
                }
                _projects[Path.TrimEndingDirectorySeparator(Path.GetFullPath(root))] = local;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException or ArgumentException or KeyNotFoundException or InvalidOperationException)
            { _errors.Add($"{Path.GetFileName(file)}: {ex.Message}"); }
        }
    }
    public IReadOnlyList<string> Errors => _errors;
    public string[] Names => _tools.Keys.Order(StringComparer.OrdinalIgnoreCase).ToArray();
    internal IEnumerable<Spec> Tools => _tools.Values;
    internal Spec? Find(string name) => _tools.GetValueOrDefault(name);

    public static Catalog Load(params string[] directories)
    {
        var catalog = new Catalog();
        foreach (var dir in directories.Where(Directory.Exists))
        {
            foreach (var file in Directory.EnumerateFiles(dir, "*.json").Order(StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    var spec = Read(file);
                    catalog._tools[spec.Name] = catalog.Find(spec.Name)?.Overlay(spec) ?? spec;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException or ArgumentException)
                {
                    catalog._errors.Add($"{Path.GetFileName(file)}: {ex.Message}");
                }
            }
        }
        return catalog;
    }

    public static string Validate(string path) => Read(path).Name;

    private static Spec Read(string file)
    {
        if (new FileInfo(file).Length > 8 * 1024 * 1024) throw new InvalidDataException("Spec exceeds 8 MiB.");
        using var doc = JsonDocument.Parse(File.ReadAllText(file), new() { MaxDepth = 40 });
        var root = doc.RootElement;
        var name = Text(root, "name");
        if (!ValidName(name)) throw new InvalidDataException("Missing or invalid tool name.");
        return Parse(root, [name], Path.GetDirectoryName(Path.GetFullPath(file))!);
    }

    public static bool ValidName(string name) => Regex.IsMatch(name, @"\A[\p{L}\p{N}_][\p{L}\p{N}_.+-]{0,99}\z") &&
        !name.EndsWith('.') && !Regex.IsMatch(name, @"^(con|aux|prn|nul|com\d|lpt\d)(\.|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static Spec Parse(JsonElement element, string[] names, string directory)
    {
        if (element.ValueKind != JsonValueKind.Object) throw new InvalidDataException($"Expected object for {names[0]}.");
        Spec[] Children(string field)
        {
            if (!element.TryGetProperty(field, out var map)) return [];
            if (map.ValueKind != JsonValueKind.Object) throw new InvalidDataException($"Expected object for {field}.");
            var result = new List<Spec>();
            foreach (var item in map.EnumerateObject())
            {
                var aliases = item.Name.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (aliases.Length > 0 && !Flag(item.Value, "hidden")) result.Add(Parse(item.Value, aliases, directory));
            }
            return result.ToArray();
        }
        var args = Array(element, "args").Select(arg => new Argument(Text(arg, "name"), Flag(arg, "many"),
            Array(arg, "values").Where(v => v.ValueKind == JsonValueKind.String).Select(v => v.GetString()!).ToArray(),
            Array(arg, "choices").Select(v => v.ValueKind == JsonValueKind.String ? new Choice(v.GetString()!, "") :
                new Choice(Text(v, "name"), Text(v, "about"))).Where(c => c.Name.Length != 0).ToArray())).ToArray();
        var image = Text(element, "image");
        // Only sibling files installed alongside the spec are eligible for preview.
        string? path = Regex.IsMatch(image, @"\A[\w.-]+\.(png|jpe?g|gif|bmp)\z", RegexOptions.IgnoreCase) ? Path.Combine(directory, image) : null;
        int rank = element.TryGetProperty("priority", out var p) && p.ValueKind == JsonValueKind.Number && p.TryGetInt32(out int i) ? Math.Clamp(i, -100, 100) : 0;
        return new(names, Text(element, "about"), Text(element, "example"), args, Children("commands"), Children("options"),
            Flag(element, "repeat"), Flag(element, "inherited"), Flag(element, "equals"), Flag(element, "danger"), rank, path)
        { Group = Text(element, "group") };
    }

    private static IEnumerable<JsonElement> Array(JsonElement el, string name)
    {
        if (el.ValueKind != JsonValueKind.Object || !el.TryGetProperty(name, out var value)) return [];
        return value.ValueKind == JsonValueKind.Array ? value.EnumerateArray() : [value];
    }
    private static bool Flag(JsonElement el, string key) => el.ValueKind == JsonValueKind.Object && el.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.True;
    private static string Text(JsonElement el, string key) => el.ValueKind == JsonValueKind.Object && el.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
}
