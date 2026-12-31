using System.Text.Json;

namespace OverComplete;

internal static class FileValues
{
    internal static string DirectoryPrefix(string prefix) => prefix[..(prefix.LastIndexOfAny(['/', '\\']) + 1)];
    private static readonly EnumerationOptions Local = new() { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System };

    public static Candidate[] Files(string cwd, string prefix, bool folders, string mask, CancellationToken stop)
    {
        if (prefix.StartsWith(@"\\", StringComparison.Ordinal) || prefix.StartsWith("//", StringComparison.Ordinal) || mask.IndexOfAny(['/', '\\']) >= 0) return [];
        string expanded = prefix.StartsWith("~/", StringComparison.Ordinal) || prefix.StartsWith(@"~\", StringComparison.Ordinal)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), prefix[2..]) : prefix;
        var root = new DirectoryInfo(Path.GetFullPath(expanded.Length == 0 ? "." : expanded, cwd));
        var items = new List<Candidate>();
        foreach (var entry in root.EnumerateFileSystemInfos("*", Local).Take(4096))
        {
            stop.ThrowIfCancellationRequested();
            if (entry is DirectoryInfo)
                items.Add(new(prefix + entry.Name + Path.DirectorySeparatorChar, "Directory", CompletionKind.Folder, AppendSpace: false, DirectoryPath: entry.FullName));
            else if (!folders && System.IO.Enumeration.FileSystemName.MatchesSimpleExpression(mask, entry.Name, OperatingSystem.IsWindows()))
                items.Add(new(prefix + entry.Name, $"{((FileInfo)entry).Length:N0} bytes", CompletionKind.File,
                    Image: IsImage(entry.Extension) ? entry.FullName : null, LocalFile: entry.FullName));
        }
        return items.ToArray();
    }

    // Called only for the selected folder, never for every result in the list.
    internal static (string Detail, string Contents)? Describe(string path)
    {
        try
        {
            var directory = new DirectoryInfo(path);
            if (!directory.Exists || directory.Attributes.HasFlag(FileAttributes.ReparsePoint)) return null;
            var entries = directory.EnumerateFileSystemInfos("*", Local).Where(f => f.Name != ".git").Take(33).ToArray();
            string count = entries.Length switch { 0 => "Empty", 1 => "1 entry", 33 => "32+ entries", _ => $"{entries.Length} entries" };
            string? project = entries.Any(f => f is FileInfo && f.Extension.ToLowerInvariant() is ".csproj" or ".fsproj" or ".vbproj" or ".slnx" or ".sln") ? ".NET" :
                entries.Any(f => f.Name == "package.json") ? "Node.js" : entries.Any(f => f.Name == "Cargo.toml") ? "Rust" :
                entries.Any(f => f.Name == "pyproject.toml") ? "Python" : entries.Any(f => f.Name == "go.mod") ? "Go" : null;
            string? git = GitHead(directory.FullName);
            var names = entries.OrderByDescending(f => f is DirectoryInfo).ThenBy(f => f.Name, StringComparer.OrdinalIgnoreCase)
                .Take(9).Select(f => f is DirectoryInfo ? f.Name + "/" : f.Name).ToArray();
            return (string.Join("  ·  ", new[] { git, project, count }.OfType<string>()),
                string.Join("  ·  ", names.Take(8)) + (names.Length > 8 ? " …" : ""));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }

    // Read one local ref, never invoke git or follow worktree pointers for a preview.
    private static string? GitHead(string directory)
    {
        var git = new DirectoryInfo(Path.Combine(directory, ".git"));
        if (!git.Exists) return File.Exists(git.FullName) ? "Git worktree" : null;
        try
        {
            if (!git.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                var head = new FileInfo(Path.Combine(git.FullName, "HEAD"));
                if (head.Exists && !head.Attributes.HasFlag(FileAttributes.ReparsePoint) && head.Length <= 1024)
                {
                    using var input = head.OpenText();
                    Span<char> data = stackalloc char[1024];
                    var value = data[..input.ReadBlock(data)].Trim().ToString();
                    const string prefix = "ref: refs/heads/";
                    if (value.StartsWith(prefix, StringComparison.Ordinal)) return "Git · " + value[prefix.Length..];
                    if (value.Length is 40 or 64 && value.All(char.IsAsciiHexDigit)) return "Git · detached " + value[..8];
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return "Git repository";
    }

    internal static bool IsImage(string extension) => extension.ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".bmp" or ".gif";

    public static Candidate[] Projects(string cwd, CancellationToken stop)
    {
        var result = new List<Candidate>();
        var queue = new Queue<(DirectoryInfo Root, int Depth)>();
        queue.Enqueue((new(cwd), 0));
        int scanned = 0;
        while (queue.TryDequeue(out var item) && scanned++ < 300)
        {
            foreach (var info in item.Root.EnumerateFileSystemInfos("*", Local).Take(2000))
            {
                stop.ThrowIfCancellationRequested();
                if (info is DirectoryInfo d)
                {
                    if (item.Depth < 5 && !d.Name.StartsWith('.') && d.Name is not ("bin" or "obj" or "artifacts" or "node_modules" or "packages"))
                        queue.Enqueue((d, item.Depth + 1));
                }
                else if (info.Extension.ToLowerInvariant() is ".sln" or ".slnx" or ".csproj" or ".fsproj" or ".vbproj")
                    result.Add(new(Path.GetRelativePath(cwd, info.FullName), info.Extension.StartsWith(".sln", StringComparison.OrdinalIgnoreCase) ? "Solution" : "Project",
                        CompletionKind.Project, LocalFile: info.FullName));
            }
        }
        return result.ToArray();
    }

    public static string? FindUp(string cwd, string leaf)
    {
        for (var dir = new DirectoryInfo(cwd); dir != null; dir = dir.Parent)
        {
            var path = Path.Combine(dir.FullName, leaf);
            if (File.Exists(path)) return path;
            if (Directory.Exists(Path.Combine(dir.FullName, ".git"))) break;
        }
        return null;
    }

    public static Candidate[] Scripts(string cwd, string field)
    {
        if (FindUp(cwd, "package.json") is not { } path || new FileInfo(path).Length > 1024 * 1024) return [];
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var result = new List<Candidate>();
        foreach (string group in field == "scripts" ? new[] { field } : [field, "devDependencies", "optionalDependencies"])
            if (doc.RootElement.TryGetProperty(group, out var map) && map.ValueKind == JsonValueKind.Object)
                foreach (var item in map.EnumerateObject().Where(p => p.Value.ValueKind == JsonValueKind.String))
                    result.Add(new(item.Name, item.Value.GetString()!, field == "scripts" ? CompletionKind.Script : CompletionKind.Package));
        return result.ToArray();
    }
}
