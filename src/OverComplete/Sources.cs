using System.Text.Json;
using System.Text.RegularExpressions;

namespace OverComplete;

// One session, one cache. Coalesce requests while typing. All disk/process work
// runs outside the prediction callback; the synchronous API is for explicit queries.
internal sealed class Sources(bool carapace, string? packagesPath = null) : IDisposable
{
    private readonly record struct Key(string Provider, string Directory, string Context);
    private sealed class Entry(Task<IReadOnlyList<Candidate>> task, int ttl)
    {
        public Task<IReadOnlyList<Candidate>> Task { get; } = task;
        private long _expires;
        public bool Expired(long now)
        {
            if (!Task.IsCompleted) return false;
            if (_expires == 0) _expires = now + ttl;
            return now >= _expires;
        }
    }
    private readonly Dictionary<Key, Entry> _cache = [];
    private readonly CancellationTokenSource _stop = new();
    private readonly SemaphoreSlim _slots = new(3);
    private readonly string _packages = packagesPath ?? Environment.GetEnvironmentVariable("NUGET_PACKAGES") ??
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages");

    public void Dispose()
    {
        _stop.Cancel();
        lock (_cache) _cache.Clear();
    }

    public IReadOnlyList<Candidate> Get(ValueRequest request, bool interactive, List<Task>? pending = null, bool connected = false, bool native = false)
    {
        string provider = request.Provider;
        if (provider == "instances" && native) provider = "host-instances";
        if (provider == "tabs" && (!native || request.Arguments.Contains("--instance") || request.Arguments.Contains("--host"))) return [];
        bool external = provider == "external";
        if (external && (!interactive || !(carapace || connected) || !Catalog.ValidName(request.Tool))) return [];
        if (provider == "containers" && !interactive) return [];
        if (provider == "tools" && request.Prefix.Contains('@')) provider = "versions";
        var context = provider switch
        {
            "versions" => request.Prefix.Split('@')[0],
            "external" => string.Join('\0', [request.Tool, .. request.Arguments, request.Prefix]),
            "folders" or "files" => FileValues.DirectoryPrefix(request.Prefix),
            "make-targets" => string.Join('\0', request.Arguments),
            "branches" or "tags" or "remotes" => GitDirectory(request.Arguments),
            _ when provider.StartsWith("files:", StringComparison.Ordinal) => FileValues.DirectoryPrefix(request.Prefix),
            _ => ""
        };
        var key = new Key(provider, request.Directory, context);
        Entry? entry;
        lock (_cache)
        {
            if (_stop.IsCancellationRequested) return [];
            long now = Environment.TickCount64;
            if (!_cache.TryGetValue(key, out entry) || entry.Expired(now))
            {
                if (_cache.Count >= 96)
                {
                    var inactive = _cache.FirstOrDefault(pair => pair.Value.Task.IsCompleted);
                    if (inactive.Value == null) return [];
                    _cache.Remove(inactive.Key);
                }
                var ttl = provider is "tools" or "packages" or "versions" ? 30000 : 1500;
                entry = new(Task.Run(() => Load(key, request)), ttl);
                _cache[key] = entry;
            }
        }
        if (entry.Task.IsCompletedSuccessfully) return entry.Task.Result;
        pending?.Add(entry.Task);
        return [];
    }

    private async Task<IReadOnlyList<Candidate>> Load(Key key, ValueRequest request)
    {
        var token = _stop.Token;
        try
        {
            await _slots.WaitAsync(token).ConfigureAwait(false);
            try
            {
                token.ThrowIfCancellationRequested();
                var dir = key.Directory;
                var prefix = key.Context;
                switch (key.Provider)
                {
                    case "tools": return PackageValues.Tools(_packages, dir, token);
                    case "packages": return PackageValues.Packages(_packages, token);
                    case "versions": return PackageValues.Versions(_packages, prefix);
                    case "projects": return FileValues.Projects(dir, token);
                    case "folders": case "files": return FileValues.Files(dir, prefix, key.Provider == "folders", "*", token);
                    case "scripts": case "dependencies": return FileValues.Scripts(dir, key.Provider);
                    case "make-targets": return MakeTargets.Read(dir, request.Arguments, token);
                    case "branches": case "tags": case "remotes":
                        var refs = key.Provider switch { "tags" => "refs/tags", "remotes" => "refs/remotes", _ => "refs/heads" };
                        if (prefix.Length > 0) dir = Path.GetFullPath(prefix, dir);
                        var names = await Run("git", dir, ["--no-optional-locks", "for-each-ref", "--count=1500", "--sort=-committerdate",
                            "--format=%(refname:lstrip=2)%00%(objectname:short)%00%(authordate:relative)%00%(authorname)%00%(subject)%00%(HEAD)", refs], token);
                        return References(names, key.Provider);
                    case "tabs":
                        var tabs = await Menu.NativePopup.Inventory(true, token);
                        return tabs?.Select(tab => new Candidate(tab.Name, tab.Label ?? "Terminal", CompletionKind.Instance,
                            Priority: 70, Tag: tab.Connected ? "prompt" : "tab")).ToArray() ?? [];
                    case "host-instances":
                        if (await Menu.NativePopup.Inventory(false, token) is { } spaces)
                            return spaces.Select(space => new Candidate(space.Name, space.Connected ? "Connected" : "Disconnected", CompletionKind.Instance,
                                Priority: 60, Tag: $"{space.Tabs} tabs", Detail: $"{space.Tabs} tabs")).ToArray();
                        goto case "instances";
                    case "instances": return Instances(await Run("overshell", dir, ["--instances"], token));
                    case "containers":
                        var containers = await Run("docker", dir, ["ps", "--format", "{{.Names}}\t{{.Image}}\t{{.Status}}\t{{.Ports}}"], token);
                        return Lines(containers).Select(c => c.Split('\t')).Where(parts => parts.Length == 4)
                            .Select(parts => new Candidate(parts[0], parts[1] + (parts[3] == "" ? "" : "  ·  " + parts[3]),
                                CompletionKind.Container, Tag: parts[2], Detail: parts[2])).ToArray();
                    case "external":
                        string json = await Run("carapace", dir, [request.Tool, "export", request.Tool, .. request.Arguments, request.Prefix], token);
                        return Carapace(json);
                    default:
                        return key.Provider.StartsWith("files:", StringComparison.Ordinal)
                            ? FileValues.Files(dir, prefix, false, key.Provider[6..], token) : [];
                }
            }
            finally { _slots.Release(); }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return []; } // Optional sources may be offline or missing.
    }

    private static Task<string> Run(string tool, string directory, string[] args, CancellationToken token) =>
        ToolProcess.Find(tool) is { } path ? ToolProcess.ReadAsync(path, args, directory, 1200, token) : Task.FromResult("");

    private static string GitDirectory(string[] args)
    {
        int index = Array.IndexOf(args, "-C");
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : "";
    }

    private static string[] Lines(string text) => text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);

    internal static Candidate[] References(string text, string provider)
    {
        string kind = provider switch { "tags" => "Tag", "remotes" => "Remote branch", _ => "Local branch" };
        return Lines(text).Select(s => s.Split('\0')).Where(f => f.Length == 6 && !f[0].EndsWith("/HEAD", StringComparison.Ordinal))
            .Select(f => new Candidate(f[0], f[4] == "" ? kind : f[4], CompletionKind.Branch, Priority: provider == "branches" ? 25 : 0,
                Tag: f[5] == "*" ? "current" : f[2], Detail: f[3] == "" ? kind + "  ·  " + f[1] : f[3] + "  ·  " + f[1])).ToArray();
    }

    internal static Candidate[] Instances(string output) => Lines(output)
        .Select(line => Regex.Match(line, @"^(?<name>\S.*?)  (?<state>UI .*?\(PID \d+\)|disconnected)  (?<n>\d+) tabs\b"))
        .Where(m => m.Success).Select(m => new Candidate(m.Groups["name"].Value, m.Groups["state"].Value,
            CompletionKind.Instance, Priority: 60, Tag: $"{m.Groups["n"].Value} tabs", Detail: $"{m.Groups["n"].Value} tabs")).ToArray();

    internal static Candidate[] Carapace(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        using var document = JsonDocument.Parse(json);
        return document.RootElement.GetProperty("values").EnumerateArray().Take(2000)
            .Select(el => new Candidate(el.GetProperty("value").GetString()!,
                el.TryGetProperty("description", out var d) ? d.GetString() ?? "" : "", CompletionKind.Value)).ToArray();
    }
}
