namespace OverComplete;

// Only literal targets. Never run make or interpret recipes, includes, variables
// or $(shell ...) during completion. Read a bounded local file only.
internal static class MakeTargets
{
    public static Candidate[] Read(string directory, string[] args, CancellationToken stop)
    {
        if (directory.StartsWith(@"\\", StringComparison.Ordinal) || directory.StartsWith("//", StringComparison.Ordinal) ||
            args.Any(a => a is "--file" or "--directory" or "--makefile" || a.StartsWith("-C", StringComparison.Ordinal) ||
                a.StartsWith("-f", StringComparison.Ordinal) || a.StartsWith("--file=", StringComparison.Ordinal) ||
                a.StartsWith("--makefile=", StringComparison.Ordinal) || a.StartsWith("--directory=", StringComparison.Ordinal))) return [];
        var file = new[] { "GNUmakefile", "makefile", "Makefile" }.Select(name => new FileInfo(Path.Combine(directory, name))).FirstOrDefault(f => f.Exists);
        if (file == null || file.Length > 512 * 1024 || (file.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Offline)) != 0) return [];
        var targets = new List<Candidate>();
        string group = "", help = "";
        bool continued = false;
        int definition = 0;
        foreach (string raw in File.ReadLines(file.FullName))
        {
            stop.ThrowIfCancellationRequested();
            bool skip = continued || raw.StartsWith('\t');
            continued = raw.EndsWith('\\');
            if (skip) continue;
            var line = raw.Trim();
            if (line.StartsWith("define ", StringComparison.Ordinal)) definition++;
            if (definition != 0)
            {
                if (line == "endef") definition--;
                help = "";
                continue;
            }
            if (line.StartsWith("##@", StringComparison.Ordinal)) { group = line[3..].Trim(); help = ""; continue; }
            if (line.StartsWith("##", StringComparison.Ordinal)) { help = line[2..].Trim(); continue; }
            var previous = help;
            help = "";
            int colon = line.IndexOf(':');
            if (colon <= 0 || line.StartsWith('#') || line.AsSpan(colon).TrimStart(':').StartsWith("=")) continue;
            var names = line[..colon].Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            if (names.Any(name => !Catalog.ValidName(name))) continue;
            int comment = line.IndexOf("##", colon, StringComparison.Ordinal);
            string about = comment < 0 ? previous : line[(comment + 2)..].Trim();
            foreach (var target in names)
            {
                if (args.Contains(target, StringComparer.Ordinal)) continue;
                targets.Add(new(target, about, CompletionKind.Script, Priority: 35, Detail: file.Name, Group: group));
                if (targets.Count == 512) return targets.ToArray();
            }
        }
        return targets.ToArray();
    }
}
