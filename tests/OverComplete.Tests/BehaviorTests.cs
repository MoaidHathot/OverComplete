namespace OverComplete.Tests;

public sealed class BehaviorTests
{
    [Theory]
    [InlineData("npx --yes git@2 sw")]
    [InlineData("npm exec -- git sw")]
    [InlineData("pnpm dlx git sw")]
    [InlineData("uv tool run --from helper git sw")]
    [InlineData("pipx run --spec helper git sw")]
    [InlineData("env LANG=en bunx git sw")]
    [InlineData("g sw")]
    [InlineData("alias-g sw")]
    public void NestedCommandsKeepTheirOriginalSpelling(string line)
    {
        var engine = new Engine(EngineTests.Specs) { Policy = Behavior.Parse("""{"Aliases":{"alias-g":"g"}}""", ["g=git.exe"]) };
        var found = engine.Query(line, line.Length, "").Items;
        Assert.Equal(line + "itch", found[0].Apply(line));
    }

    [Fact]
    public void SuppressionAppliesToAliasTargetsAndInnerCommands()
    {
        using var s = new Session(EngineTests.Specs);
        s.Configure(Behavior.Parse("""{"Disabled":["git"],"Manual":["dotnet"],"Aliases":{"gs":"git switch","loop":"loop"}}""", []));
        foreach (var line in new[] { "git ", "gs ", "npm exec -- git ", "loop ", "dnx git@1.0 -- ", "dotnet tool exec --source local git -- " })
        {
            Assert.False(s.Allows(line, line.Length, false, ""));
            Assert.Empty(s.Complete(line, line.Length, ""));
        }
        Assert.False(s.Allows("dotnet ", 7, false, ""));
        Assert.NotEmpty(s.Complete("dotnet ", 7, ""));
    }

    [Fact]
    public void CustomProviderSeesTheEmbeddedCliAndEditsOnlyItsValue()
    {
        using var session = new Session(EngineTests.Specs);
        session.Providers.Register("visit", new Regions(), false);
        const string line = "dotnet dnx visit@1.1 -- --region W";
        var match = Assert.Single(session.Complete(line, line.Length, ""));
        Assert.Equal("Regions", match.Group);
        Assert.Equal(line[..^1] + "'West Coast'", match.Apply(line));
    }

    private sealed class Regions : ICompletionProvider
    {
        public IEnumerable<Suggestion> Complete(ProviderContext context) => context.Arguments is ["--region"] ? [new("West Coast") { Group = "Regions" }] : [];
    }

    [Fact]
    public void HistoryScoresOnlyDeclaredNames()
    {
        var e = new Engine(EngineTests.Specs);
        for (int i = 0; i < 6; i++) e.Observe("git checkout never-save-this-argument");
        Assert.Equal("checkout", e.Query("git ", 4, "").Items[0].InsertText);
        Assert.DoesNotContain(e.Query("git checkout ", 13, "").Items, item => item.Label.Contains("never-save"));
        e.Policy = new() { HistoryRanking = false };
        Assert.Equal("status", e.Query("git ", 4, "").Items[0].InsertText);
    }
}
