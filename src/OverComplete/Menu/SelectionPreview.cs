using System.Xml;
using System.Xml.Linq;

namespace OverComplete.Menu;

// Per open menu. Inspect one selected entry at a time, shared by the native
// and VT presenters. Workers return data only, never touch either UI.
internal sealed class SelectionPreview
{
    private readonly Dictionary<string, Info?> _cache = new(StringComparer.Ordinal);
    private string? _key;
    private Task<Info?>? _work;
    internal Task? Pending { get; private set; }
    internal sealed record Info(string Detail, string Description);

    public Result Resolve(Result result, int selected)
    {
        Pending = null;
        var item = result.Items[selected];
        string? path = item.DirectoryPath ?? item.LocalFile;
        if (path == null || !Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal) || path.StartsWith("//", StringComparison.Ordinal)) return result;
        if (_work is { IsCompleted: true })
        {
            _cache[_key!] = _work.IsCompletedSuccessfully ? _work.Result : null;
            _work = null;
        }
        if (!_cache.TryGetValue(path, out var info))
        {
            if (_work == null)
            {
                _key = path;
                _work = Task.Run(() => Inspect(path, item.Kind));
            }
            Pending = _work;
            return result;
        }
        if (info == null) return result;
        var rows = (CompletionItem[])result.Items.Clone();
        rows[selected] = item with { Detail = info.Detail, Description = info.Description };
        return result with { Items = rows };
    }

    internal static Info? Inspect(string path, CompletionKind kind)
    {
        try
        {
            if (kind == CompletionKind.Folder)
                return FileValues.Describe(path) is { } folder ? new(folder.Detail, folder.Contents) : null;
            var file = new FileInfo(path);
            if (!file.Exists || (file.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Offline | FileAttributes.Device)) != 0) return null;
            string size = $"{file.Length:N0} bytes";
            string stamp = $"Modified {file.LastWriteTime:yyyy-MM-dd HH:mm}";
            string extension = file.Extension.TrimStart('.').ToUpperInvariant();
            var fileInfo = new Info(extension.Length == 0 ? size : $"{extension} · {size}", stamp);
            if (file.Length is 0 or > 262144 || file.Extension.ToLowerInvariant() is not (".csproj" or ".fsproj" or ".vbproj" or ".slnx")) return fileInfo;

            // Read literal metadata only. No build, restore, imports or MSBuild evaluation.
            using var stream = file.Open(FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = XmlReader.Create(stream, new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 262144 });
            var root = XDocument.Load(reader).Root;
            string Count(string element, string noun)
            {
                int n = root!.Descendants().Count(p => p.Name.LocalName == element);
                return $"{n} {noun}{(n == 1 ? "" : "s")}";
            }
            if (root?.Name.LocalName == "Solution") return new("Solution", $"{Count("Project", "project")} · {stamp}");
            if (root?.Name.LocalName != "Project") return fileInfo;
            var properties = root.Elements().Where(p => p.Name.LocalName == "PropertyGroup").SelectMany(p => p.Elements()).ToArray();
            string? Property(string name) => properties.FirstOrDefault(p => p.Name.LocalName == name && !p.HasElements)?.Value.Trim();
            string? frameworks = Property("TargetFrameworks") ?? Property("TargetFramework") ?? Property("TargetFrameworkVersion");
            string? output = Property("IsTestProject")?.Equals("true", StringComparison.OrdinalIgnoreCase) == true ? "Test project" : Property("OutputType");
            var sdk = (string?)root.Attribute("Sdk");
            var type = string.Join(" · ", new[] { frameworks, output, sdk }.Where(v => !string.IsNullOrWhiteSpace(v)));
            var summary = Count("ProjectReference", "project reference") + " · " + Count("PackageReference", "package");
            if (Property("Description") is { Length: > 0 } description) summary = description + " · " + summary;
            return new(type.Length == 0 ? "Project" : type, summary);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or XmlException or NotSupportedException) { return null; }
    }
}
