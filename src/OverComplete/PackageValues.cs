using System.Text.Json;
using System.Xml;
using System.Xml.Linq;

namespace OverComplete;

internal static class PackageValues
{
    private static readonly EnumerationOptions Local = new() { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };

    public static Candidate[] Tools(string root, string cwd, CancellationToken stop)
    {
        var items = new List<Candidate>();
        var manifest = FileValues.FindUp(cwd, Path.Combine(".config", "dotnet-tools.json")) ?? FileValues.FindUp(cwd, "dotnet-tools.json");
        if (manifest != null && new FileInfo(manifest).Length < 512 * 1024)
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(manifest));
                if (doc.RootElement.TryGetProperty("tools", out var tools) && tools.ValueKind == JsonValueKind.Object)
                    foreach (var tool in tools.EnumerateObject()) items.Add(new(tool.Name, "Local tool manifest", CompletionKind.Package, Priority: 95));
            }
            catch (JsonException) { }
        }
        if (!Directory.Exists(root)) return items.ToArray();
        foreach (var package in Directory.EnumerateDirectories(root, "*", Local).Take(6000))
        {
            stop.ThrowIfCancellationRequested();
            try
            {
                var version = Directory.EnumerateDirectories(package, "*", Local)
                    .MaxBy(v => Version.TryParse(Path.GetFileName(v).Split('-')[0], out var n) ? n : null);
                // A real tool package contains tools/<tfm>/.../DotnetToolSettings.xml.
                // Skip ordinary packages before opening XML (significant on Windows).
                if (version == null || !Directory.Exists(Path.Combine(version, "tools"))) continue;
                var spec = Directory.EnumerateFiles(version, "*.nuspec", Local).FirstOrDefault();
                if (spec == null || new FileInfo(spec).Length > 256 * 1024) continue;
                using var stream = File.OpenRead(spec);
                using var xml = XmlReader.Create(stream, new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
                var metadata = XDocument.Load(xml);
                if (!metadata.Descendants().Any(x => x.Name.LocalName == "packageType" && string.Equals((string?)x.Attribute("name"), "DotnetTool", StringComparison.OrdinalIgnoreCase))) continue;
                string? Field(string name) => metadata.Descendants().FirstOrDefault(x => x.Name.LocalName == name)?.Value;
                var id = Field("id");
                var icon = Field("icon");
                var image = icon != null && icon.IndexOfAny(['/', '\\', ':']) < 0 && FileValues.IsImage(Path.GetExtension(icon)) ? Path.Combine(version, icon) : null;
                if (id != null)
                {
                    string number = Path.GetFileName(version);
                    var description = Field("description") ?? "Cached .NET tool";
                    items.Add(new(id, description[..Math.Min(description.Length, 600)], CompletionKind.Package, Priority: 65, Image: image,
                        Tag: number, Detail: Field("authors") is { } author ? $"{number}  ·  {author}" : number));
                }
            }
            catch (Exception ex) when (ex is IOException or XmlException or UnauthorizedAccessException) { }
        }
        return items.ToArray();
    }

    public static Candidate[] Packages(string root, CancellationToken stop) => Directory.EnumerateDirectories(root, "*", Local)
        .TakeWhile(_ => !stop.IsCancellationRequested).Take(6000).Select(dir => new Candidate(Path.GetFileName(dir), "NuGet cache", CompletionKind.Package)).ToArray();

    public static Candidate[] Versions(string root, string id)
    {
        if (!Catalog.ValidName(id)) return [];
        return Directory.EnumerateDirectories(Path.Combine(root, id.ToLowerInvariant()), "*", Local)
            .Select(Path.GetFileName).OfType<string>().OrderByDescending(v => Version.TryParse(v.Split('-')[0], out var n) ? n : null)
            .Take(100).Select((v, index) => new Candidate(id + "@" + v, "Cached version", CompletionKind.Version, Priority: 100 - index)).ToArray();
    }
}
