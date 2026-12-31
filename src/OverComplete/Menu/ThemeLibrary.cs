using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using static OverComplete.Menu.Theme;

namespace OverComplete.Menu;

public sealed class ThemeLibrary
{
    private static readonly JsonDocumentOptions Json = new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip, MaxDepth = 24 };
    private static readonly JsonSerializerOptions Pretty = new(JsonSerializerOptions.Default) { WriteIndented = true };
    private static readonly Dictionary<string, JsonObject> Originals = LoadOriginals();
    internal static readonly IReadOnlyDictionary<string, Theme> Builtins = Originals.ToDictionary(p => p.Key,
        p => Parse(p.Value, false), StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Theme> _themes = new(Builtins, StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, JsonObject> _files = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _errors = [];
    public string DirectoryPath { get; }
    public string SettingsPath { get; }
    public Theme[] Themes => _themes.Values.ToArray();
    public string[] Errors => _errors.ToArray();

    public ThemeLibrary(string root)
    {
        DirectoryPath = Path.Combine(root, "themes");
        SettingsPath = Path.Combine(root, "appearance.json");
        if (!Directory.Exists(DirectoryPath)) return;
        try
        {
            foreach (var path in Directory.EnumerateFiles(DirectoryPath, "*.json").Order(StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    var doc = Read(path);
                    string name = NameOf(doc);
                    if (Builtins.ContainsKey(name) || !_files.TryAdd(name, doc)) throw new InvalidDataException($"Duplicate theme: {name}");
                }
                catch (Exception e) when (IsDataError(e)) { _errors.Add($"{Path.GetFileName(path)}: {e.Message}"); }
            }
        }
        catch (Exception e) when (IsDataError(e)) { _errors.Add(e.Message); }
        foreach (var (name, file) in _files)
        {
            try { _themes[name] = Parse(Resolve(file, []), true); }
            catch (Exception e) when (IsDataError(e)) { _errors.Add($"{name}: {e.Message}"); }
        }
    }

    private static bool IsDataError(Exception e) => e is InvalidDataException or JsonException or InvalidOperationException or IOException or UnauthorizedAccessException;

    private static Dictionary<string, JsonObject> LoadOriginals()
    {
        using var stream = typeof(ThemeLibrary).Assembly.GetManifestResourceStream("OverComplete.themes.json")!;
        return JsonNode.Parse(stream)!.AsArray().Select(t => t!.AsObject()).ToDictionary(NameOf, StringComparer.OrdinalIgnoreCase);
    }

    private static JsonObject Read(string path)
    {
        if (new FileInfo(path).Length > 2 * 1024 * 1024) throw new InvalidDataException("Theme file exceeds 2 MiB.");
        return JsonNode.Parse(File.ReadAllText(path), documentOptions: Json) as JsonObject ?? throw new InvalidDataException("Expected a JSON object.");
    }

    private static string NameOf(JsonObject obj)
    {
        string name = obj["name"]?.GetValue<string>() ?? "";
        if (name.Length is < 1 or > 48 || !Catalog.ValidName(name.Replace(' ', '_')) || name.Trim() != name)
            throw new InvalidDataException("Use a theme name of up to 48 letters, digits, spaces, dots, dashes or underscores.");
        return name;
    }

    public Theme Find(string name) => _themes.TryGetValue(name, out var theme) ? theme :
        throw new InvalidDataException($"Unknown theme '{name}'. Use Get-OverCompleteTheme to list themes.");

    private JsonObject Resolve(JsonObject obj, HashSet<string> ancestors)
    {
        if (obj["extends"] is not { } parent) return obj;
        if (!ancestors.Add(NameOf(obj).ToUpperInvariant()) || ancestors.Count > 12) throw new InvalidDataException("Cyclic or excessively deep theme inheritance.");
        var key = parent.GetValue<string>();
        var source = Originals.GetValueOrDefault(key) ?? _files.GetValueOrDefault(key) ?? throw new InvalidDataException($"Unknown base theme '{key}'.");
        var merged = Resolve(source, ancestors).DeepClone().AsObject();
        foreach (var (field, value) in obj)
        {
            if (merged[field] is JsonObject map && value is JsonObject additions)
                foreach (var (k, v) in additions) map[k] = v?.DeepClone();
            else merged[field] = value?.DeepClone();
        }
        return merged;
    }

    private static int Rgb(JsonNode node)
    {
        var text = node.GetValue<string>();
        if (text.Length == 7 && text[0] == '#' && int.TryParse(text.AsSpan(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int color)) return color;
        throw new InvalidDataException("Expected a #RRGGBB color.");
    }
    private static int[] Stops(JsonNode? node, params int[] fallback)
    {
        if (node == null) return fallback;
        if (node is not JsonArray a || a.Count is < 1 or > 8) throw new InvalidDataException("A gradient needs one to eight colors.");
        return a.Select(n => Rgb(n ?? throw new InvalidDataException("Missing gradient color."))).ToArray();
    }

    private static T Choice<T>(string name) where T : struct, Enum => Enum.GetNames<T>().Contains(name, StringComparer.OrdinalIgnoreCase) ?
        Enum.Parse<T>(name, true) : throw new InvalidDataException($"Invalid {typeof(T).Name}: {name}.");

    private static Theme Parse(JsonObject doc, bool custom)
    {
        var colors = doc["colors"]?.AsObject() ?? throw new InvalidDataException("Missing 'colors' or 'extends'.");
        int Color(string key, int? fallback = null) => colors[key] is { } c ? Rgb(c) : fallback ?? throw new InvalidDataException($"Missing {key}.");
        int bg = Color("background"), fg = Color("foreground"), accent = Color("accent");
        if (Contrast(fg, bg) < 4.5) throw new InvalidDataException("Background and foreground need at least 4.5:1 contrast.");
        bool light = Contrast(bg, 0) > Contrast(bg, 0xffffff);
        int secondary = Color("secondary", accent), highlight = Color("highlight", secondary);
        string? marker = doc["selection"]?["indicator"]?.GetValue<string>();
        if (marker != null && (marker.Length != 1 || Cells.Clean(marker) != marker || Cells.Width(marker) != 1 || char.IsSurrogate(marker[0])))
            throw new InvalidDataException("The selection indicator must be one printable cell.");
        var edge = doc["border"]?["style"];
        return new(NameOf(doc), custom ? "Custom" : doc["group"]!.GetValue<string>(), Choice<Scene>(doc["art"]?.GetValue<string>() ?? "Peaks"),
            bg, fg, Color("muted", Mix(bg, fg, .71)), accent, secondary, highlight, Color("gold", light ? 0x835006 : 0xffcf87),
            Color("danger", light ? 0xab183e : 0xff7892), Color("surface", Mix(bg, secondary, light ? .07 : .08)),
            Color("border", Mix(bg, secondary, .35)), Stops(doc["border"]?["gradient"], accent, secondary, highlight),
            Stops(doc["selection"]?["gradient"], Color("selection", Mix(bg, accent, light ? .21 : .31)), Mix(bg, secondary, .17)),
            edge == null ? null : Choice<FrameStyle>(edge.GetValue<string>()), marker);
    }

    public Appearance Configure(string name, string style, string icons, string density) =>
        new(Find(name), Choice<MenuStyle>(style), Choice<IconSet>(icons), Choice<MenuDensity>(density));

    public Appearance Startup()
    {
        if (File.Exists(SettingsPath))
        {
            try
            {
                var saved = Read(SettingsPath);
                string Get(string key, string fallback) => saved[key]?.GetValue<string>() ?? fallback;
                return Configure(Get("theme", "Afterparty"), Get("style", "Luxe"), Get("icons", "Unicode"), Get("density", "Comfortable"));
            }
            catch (Exception e) when (IsDataError(e)) { _errors.Add($"appearance.json: {e.Message}"); }
        }
        return new(Find("Afterparty"), MenuStyle.Luxe, IconSet.Unicode, MenuDensity.Comfortable);
    }

    public void Save(Appearance settings) => Write(SettingsPath, new JsonObject
    {
        ["theme"] = settings.Theme.Name, ["style"] = settings.Style.ToString(), ["icons"] = settings.Icons.ToString(), ["density"] = settings.Density.ToString()
    }, true);

    // Flatten inheritance for sharing. Only colors and UI settings leave the
    // machine, never file paths or the user's original Terminal settings.
    public void Export(string name, string asName, string path, bool force)
    {
        var t = Find(name);
        static string Hex(int rgb) => $"#{rgb:X6}";
        var doc = new JsonObject
        {
            ["name"] = asName, ["art"] = t.Art.ToString(),
            ["colors"] = new JsonObject
            {
                ["background"] = Hex(t.Panel), ["foreground"] = Hex(t.Text), ["muted"] = Hex(t.Muted),
                ["accent"] = Hex(t.Accent), ["secondary"] = Hex(t.Secondary), ["highlight"] = Hex(t.Highlight),
                ["gold"] = Hex(t.Gold), ["danger"] = Hex(t.Warning), ["surface"] = Hex(t.Details), ["border"] = Hex(t.Stroke)
            },
            ["selection"] = new JsonObject { ["indicator"] = t.Indicator, ["gradient"] = JsonSerializer.SerializeToNode(t.Selection.Select(Hex)) },
            ["border"] = new JsonObject { ["style"] = t.Border?.ToString(), ["gradient"] = JsonSerializer.SerializeToNode(t.Rail.Select(Hex)) }
        };
        _ = Parse(doc, true);
        Write(path, doc, force);
    }

    public string Import(string path, string? scheme, bool force)
    {
        var doc = Read(path);
        if (!string.IsNullOrEmpty(scheme))
        {
            doc = doc["schemes"]?.AsArray().OfType<JsonObject>().FirstOrDefault(s => string.Equals(s["name"]?.GetValue<string>(), scheme, StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidDataException($"Scheme '{scheme}' not found.");
        }
        var name = NameOf(doc);
        if (Builtins.ContainsKey(name)) throw new InvalidDataException("Choose a different name from the built-in themes.");
        if (doc["background"] != null && doc["foreground"] != null)
        {
            // Only copy color data from Windows Terminal, never the rest of settings.json.
            var colors = new JsonObject();
            foreach (var (from, to) in new[] { ("background", "background"), ("foreground", "foreground"), ("cyan", "accent"),
                     ("purple", "secondary"), ("blue", "highlight"), ("yellow", "gold"), ("red", "danger"), ("selectionBackground", "selection") })
                if ((doc[from] ?? (from == "cyan" ? doc["brightCyan"] ?? doc["blue"] : null)) is { } value) colors[to] = value.DeepClone();
            doc = new JsonObject { ["name"] = name, ["colors"] = colors };
        }
        if (!force && _files.ContainsKey(name)) throw new IOException($"Theme '{name}' exists. Use -Force to replace it.");
        _ = Parse(Resolve(doc, []), true);
        Write(Path.Combine(DirectoryPath, name + ".json"), doc, force);
        return name;
    }

    private static void Write(string path, JsonObject data, bool replace)
    {
        var dir = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = Path.Combine(dir.FullName, Path.GetRandomFileName());
        try
        {
            File.WriteAllText(temp, data.ToJsonString(Pretty).ReplaceLineEndings("\n") + "\n");
            File.Move(temp, path, replace);
        }
        finally { File.Delete(temp); }
    }
}
