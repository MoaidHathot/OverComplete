using System.Management.Automation;
using System.Management.Automation.Subsystem;
using System.Management.Automation.Subsystem.Prediction;

namespace OverComplete;

// A session is created on enable and disposed on pause. No timers, event jobs or
// background readers are needed. PSReadLine owns the actual editing loop.
public sealed class Session : IDisposable
{
    private readonly Sources _sources;
    private readonly Predictor _predictor;
    private volatile Engine _engine;
    private bool _registered;
    private volatile bool _disposed;
    public Catalog Catalog { get; private set; }
    public bool PredictorRegistered => _registered;
    public string? LastError { get; internal set; }
    internal Engine Engine => _engine;
    public ProviderRegistry Providers { get; set; } = new();
    public Behavior Policy => _engine.Policy;
    public void Configure(Behavior policy) => _engine.Policy = policy;
    public void SeedHistory(string[] lines)
    {
        var engine = _engine;
        foreach (string line in lines.TakeLast(300).Where(s => !string.IsNullOrEmpty(s))) engine.Observe(line);
    }

    internal bool Allows(string line, int cursor, bool manual, string directory)
    {
        var raw = Input.Parse(line, cursor);
        if (raw == null) return manual;
        var scoped = Catalog.ForDirectory(directory);
        if (Policy.Resolve(raw, manual, scoped) is not { } input) return false;
        if (manual) return true;
        return Policy.AutoOpen && (scoped.Find(input.Tool) != null || input.Tool == "" && raw.Tool != "");
    }

    public Session(Catalog catalog, bool carapace = false)
    {
        Catalog = catalog;
        _engine = new Engine(catalog);
        _sources = new Sources(carapace);
        _predictor = new(this);
    }

    public void Reload(Catalog catalog)
    {
        Catalog = catalog;
        _engine = new Engine(catalog) { Policy = Policy };
    }

    public void Register()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_registered) return;
        SubsystemManager.RegisterSubsystem(SubsystemKind.CommandPredictor, _predictor);
        _registered = true;
    }

    internal Result Query(string line, int cursor, string directory, bool explicitRequest, List<Task> pending) =>
        _disposed ? Result.Empty : _engine.Query(line, cursor, directory, r => _sources.Get(r, explicitRequest, pending,
            Policy.Bridge.Contains(r.Tool, StringComparer.OrdinalIgnoreCase), Policy.NativePopup), manual: explicitRequest);

    internal CompletionItem[] RequestProviders(string line, int cursor, string directory)
    {
        if (Input.Parse(line, cursor) is not { } raw || Policy.Resolve(raw, true, Catalog.ForDirectory(directory)) is not { } input) return [];
        try { return Providers.Request(input, directory, cursor); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { LastError = ex.GetBaseException().Message; return []; }
    }

    public CompletionItem[] Complete(string line, int cursor, string directory, bool native = false)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        List<Task> pending = [];
        var result = Query(line, cursor, directory, true, pending);
        if (pending.Count > 0)
        {
            Task.WhenAll(pending).Wait(TimeSpan.FromSeconds(2));
            result = Query(line, cursor, directory, true, []);
        }
        if (!Allows(line, cursor, true, directory)) return [];
        if (native && Menu.NativeMatches.Get(line, cursor) is { } matches) result = matches.Merge(result, line, cursor);
        return RequestProviders(line, cursor, directory).Concat(result.Items).DistinctBy(r => r.InsertText).Take(256).ToArray();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _sources.Dispose();
        if (_registered) SubsystemManager.UnregisterSubsystem(SubsystemKind.CommandPredictor, _predictor.Id);
        _registered = false;
    }

    private sealed class Predictor(Session session) : ICommandPredictor
    {
        public Guid Id { get; } = new("dc7200ac-992b-4a04-b1ba-6b41105c054f");
        public string Name => "OverComplete";
        public string Description => "Local command and argument suggestions";
        public SuggestionPackage GetSuggestion(PredictionClient client, PredictionContext context, CancellationToken cancellationToken)
        {
            if (session._disposed || cancellationToken.IsCancellationRequested) return default;
            string line = context.InputAst.Extent.Text;
            if (string.IsNullOrWhiteSpace(line) || line.Any(char.IsControl)) return default;
            try
            {
                string? cwd = client.CurrentLocation?.ProviderPath;
                // Older PSReadLine doesn't report cwd. Avoid resolving anything relative
                // to the process cwd: in pwsh that can be a different directory.
                var result = session._engine.Query(line, line.Length, cwd ?? "",
                    cwd == null ? null : r => session._sources.Get(r, false), context.InputAst, cancellationToken, manual: false);
                if (cancellationToken.IsCancellationRequested) return default;
                var predictions = result.Items.Where(i => !i.Dangerous).Select(i => (Item: i, Text: i.Apply(line)))
                    .Where(x => x.Text != line).Take(12).Select(x => new PredictiveSuggestion(x.Text, Menu.Cells.Clean(x.Item.Description))).ToList();
                return predictions.Count == 0 ? default : new SuggestionPackage(predictions);
            }
            catch (Exception e) when (e is not OutOfMemoryException) { session.LastError = e.Message; return default; }
        }

        public bool CanAcceptFeedback(PredictionClient client, PredictorFeedbackKind feedback) => !session._disposed && session.Policy.HistoryRanking && feedback == PredictorFeedbackKind.CommandLineAccepted;
        public void OnSuggestionDisplayed(PredictionClient client, uint session, int countOrIndex) { }
        public void OnSuggestionAccepted(PredictionClient client, uint session, string acceptedSuggestion) { }
        public void OnCommandLineAccepted(PredictionClient client, IReadOnlyList<string> history)
        {
            if (!session._disposed && history.Count != 0) session.Engine.Observe(history[^1]);
        }
        public void OnCommandLineExecuted(PredictionClient client, string commandLine, bool success) { }
    }
}
