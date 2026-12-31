using System.Text.Json;
using System.Text.Json.Nodes;

namespace OverComplete;

// Deliberately only the JSON data model. Ignore Fig generators/scripts and
// Carapace macros. Code must go through explicit provider registration.
public sealed record DefinitionConverter(string Name, string Json)
{
    public static DefinitionConverter Read(string path, string format)
    {
        if (new FileInfo(path).Length > 8 * 1024 * 1024) throw new InvalidDataException("Spec exceeds 8 MiB.");
        string raw = File.ReadAllText(path);
        var root = JsonNode.Parse(raw, documentOptions: new() { MaxDepth = 40 })?.AsObject() ?? throw new InvalidDataException("Expected JSON object");
        var type = format.ToLowerInvariant();
        if (type == "auto") type = root["subcommands"] != null || root["options"] is JsonArray ? "fig" :
            root["flags"] != null || root["commands"] is JsonArray ? "carapace" : "overcomplete";
        if (type == "overcomplete") return new(Catalog.Validate(path), raw);
        bool fig = type == "fig";
        string name = Names(root).FirstOrDefault() ?? "";
        if (!Catalog.ValidName(name)) throw new InvalidDataException("Invalid command name");
        var converted = ConvertNode(root, fig);
        converted["name"] = name;
        return new(name, converted.ToJsonString(new JsonSerializerOptions(JsonSerializerOptions.Default) { WriteIndented = true }).ReplaceLineEndings("\n") + "\n");
    }

    private static IEnumerable<JsonNode> Items(JsonNode? n) => n switch
    {
        null => [], JsonArray array => array.OfType<JsonNode>(), _ => [n]
    };
    private static IEnumerable<string> Names(JsonNode n) => Items(n["name"]).Select(x => x.GetValue<string>());

    private static JsonObject ConvertNode(JsonNode n, bool fig)
    {
        var result = new JsonObject { ["about"] = n["description"]?.DeepClone() };
        if (n["isDangerous"]?.GetValue<bool>() == true) result["danger"] = true;
        var commands = new JsonObject();
        foreach (var child in Items(n[fig ? "subcommands" : "commands"]))
            commands[string.Join(", ", Names(child).Concat(Items(child["aliases"]).Select(a => a.GetValue<string>())))] = ConvertNode(child, fig);
        if (commands.Count > 0) result["commands"] = commands;
        var options = new JsonObject();
        if (fig)
        {
            foreach (var option in Items(n["options"])) options[string.Join(", ", Names(option))] = ConvertNode(option, true);
            var args = new JsonArray();
            foreach (var arg in Items(n["args"]))
            {
                var entry = new JsonObject { ["name"] = arg["name"]?.DeepClone(), ["many"] = arg["isVariadic"]?.DeepClone() };
                var choices = new JsonArray();
                foreach (var s in Items(arg["suggestions"]))
                {
                    if (s is JsonValue) choices.Add(s.DeepClone());
                    else foreach (var choice in Names(s)) choices.Add(new JsonObject { ["name"] = choice, ["about"] = s["description"]?.DeepClone() });
                }
                if (choices.Count > 0) entry["choices"] = choices;
                foreach (var hint in Items(arg["template"]))
                    if (hint.GetValue<string>() is "folders" or "filepaths") entry["values"] = hint.GetValue<string>() == "folders" ? "folders" : "files";
                args.Add(entry);
            }
            if (args.Count > 0) result["args"] = args;
        }
        else
        {
            var completion = n["completion"];
            JsonObject Arg(JsonNode? definitions)
            {
                var param = new JsonObject { ["name"] = "value" };
                var choices = new JsonArray();
                foreach (var def in Items(definitions).OfType<JsonValue>())
                {
                    if (!def.TryGetValue<string>(out var value)) continue;
                    if (value == "$files") param["values"] = "files";
                    else if (value == "$directories") param["values"] = "folders";
                    else if (!value.StartsWith('$'))
                    {
                        var fields = value.Split('\t');
                        choices.Add(new JsonObject { ["name"] = fields[0], ["about"] = fields.ElementAtOrDefault(1) });
                    }
                }
                if (choices.Count > 0) param["choices"] = choices;
                return param;
            }
            if (completion?["positional"] is JsonArray positional)
                result["args"] = new JsonArray(positional.Select(Arg).ToArray());
            foreach (var key in new[] { "flags", "persistentflags" })
            {
                if (n[key] is not JsonObject flags) continue;
                foreach (var (flag, text) in flags)
                {
                    string name = flag.TrimEnd('=', '*', '?');
                    var option = new JsonObject { ["about"] = text?.DeepClone(), ["inherited"] = key == "persistentflags", ["repeat"] = flag.EndsWith('*') };
                    if (flag.EndsWith('=') || flag.EndsWith('?'))
                        option["args"] = new JsonArray(Arg(completion?["flag"]?[name.Split(',')[^1].Trim().TrimStart('-')]));
                    options[name] = option;
                }
            }
        }
        if (options.Count > 0) result["options"] = options;
        return result;
    }
}
