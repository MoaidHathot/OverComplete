using System.Text.Json;

namespace OverComplete.Tests;

public sealed class SourceTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("oc-fixture-").FullName;
    public void Dispose() => Directory.Delete(_root, true);

    [Fact]
    public void ProjectValuesRespectCwdAndDoNotEvaluateScripts()
    {
        Directory.CreateDirectory(Path.Combine(_root, "a"));
        File.WriteAllText(Path.Combine(_root, "package.json"), """{"scripts":{"dev:api":"dotnet run", "dev:web":"npm start"}}""");
        using var session = new Session(EngineTests.Specs);
        var result = session.Complete("npm run de", 10, Path.Combine(_root, "a"));
        Assert.Equal(2, result.Length);
        Assert.Equal("dev:api", result[0].InsertText);
        Assert.Equal("dotnet run", result[0].Description);
    }

    [Fact]
    public void ToolsAreNotOrdinaryPackagesAndVersionsAreNumeric()
    {
        var root = Path.Combine(_root, "nuget");
        foreach (var version in new[] { "0.9.0", "0.10.0" })
        {
            var dir = Directory.CreateDirectory(Path.Combine(root, "overshell", version));
            dir.CreateSubdirectory("tools");
            File.WriteAllText(Path.Combine(dir.FullName, "overshell.nuspec"), """<package xmlns="urn:nuget"><metadata><id>OverShell</id><packageTypes><packageType name="DotnetTool"/></packageTypes></metadata></package>""");
        }
        Directory.CreateDirectory(Path.Combine(root, "newtonsoft.json", "1.0.0"));
        var cfg = Directory.CreateDirectory(Path.Combine(_root, ".config"));
        File.WriteAllText(Path.Combine(cfg.FullName, "dotnet-tools.json"), """{"tools":{"local-tool":{"version":"1.0.0"}}}""");
        var tools = PackageValues.Tools(root, _root, default);
        Assert.Equal(["local-tool", "OverShell"], tools.Select(t => t.Value));
        Assert.Equal("OverShell@0.10.0", PackageValues.Versions(root, "OverShell")[0].Value);
        Assert.Empty(PackageValues.Versions(root, ".."));
    }

    [Fact]
    public void FolderPreviewSummarizesOnlyTheSelectedLevel()
    {
        var dir = Directory.CreateDirectory(Path.Combine(_root, "src"));
        File.WriteAllText(Path.Combine(dir.FullName, "child.txt"), "");
        File.WriteAllText(Path.Combine(_root, "tools.csproj"), "");
        var info = FileValues.Describe(_root);
        Assert.NotNull(info);
        Assert.Contains(".NET", info.Value.Detail);
        Assert.Contains("src/", info.Value.Contents);
        Assert.DoesNotContain("child.txt", info.Value.Contents);
    }

    [Fact]
    public void MatchesProjectsWithoutEnteringBuildArtifacts()
    {
        foreach (var name in new[] { "obj", "src", "node_modules" })
        {
            string dir = Directory.CreateDirectory(Path.Combine(_root, name)).FullName;
            File.WriteAllText(Path.Combine(dir, "New App.csproj"), "");
        }
        var candidate = Assert.Single(FileValues.Projects(_root, default));
        Assert.Equal(Path.Combine("src", "New App.csproj"), candidate.Value);
    }

    [Fact]
    public void RecognizesBothConnectedAndParkedInstancesOnly()
    {
        var result = Sources.Instances("Session host 0.18.0 (PID 12)\nmain  UI 0.18.0 (PID 156)  4 tabs\n  tab1  PID 888  active  title\ndev  disconnected  1 tabs  isolated\n");
        Assert.Equal(["main", "dev"], result.Select(i => i.Value));
    }

    [Fact]
    public void HelpGenerationRoundTripsAliasesFlagsChoicesAndWrappedDescriptions()
    {
        const string help = """
            Commands:
              copy, cp     Copy an item
            Options:
              -c|--configuration <NAME>   Build configuration
              --color={always,never}      Set color
              --no-prompt
                           Don't ask for confirmation
            """;
        string data = SpecGenerator.FromHelp("sample", help);
        File.WriteAllText(Path.Combine(_root, "sample.json"), data);
        var catalog = Catalog.Load(_root);
        Assert.Empty(catalog.Errors);
        using var session = new Session(catalog);
        CompletionItem[] Complete(string line) => session.Complete(line, line.Length, _root);
        Assert.Equal("cp", Complete("sample cp")[0].InsertText);
        Assert.Equal("--color=always", Complete("sample --color=a")[0].InsertText);
        Assert.Equal("Don't ask for confirmation", Complete("sample --no")[0].Description);
        Assert.Empty(Complete("sample -c "));
    }

    [Fact]
    public void ImportsGeneratedFigxitDataAndIgnoresExecutableFields()
    {
        File.WriteAllText(Path.Combine(_root, "generated.json"), """{"name":"fizz","commands":{"list, ls":{"options":{"--scope, -s":{"args":[{"choices":["test",{"name":"prod","about":"Live"}]}]}}}},"run":["invalid"],"image":"../outside.png"}""");
        File.WriteAllText(Path.Combine(_root, "broken.json"), "{invalid");
        var catalog = Catalog.Load(_root);
        Assert.Single(catalog.Errors);
        using var session = new Session(catalog);
        var match = Assert.Single(session.Complete("fizz ls -s pr", 13, _root));
        Assert.Equal("Live", match.Description);
        Assert.Null(match.Image);
    }

    [Fact]
    public void GeneratedSpecsPreserveCuratedOptionsAndDynamicArguments()
    {
        File.WriteAllText(Path.Combine(_root, "dotnet.json"), SpecGenerator.FromHelp("dotnet", "Commands:\n  build    Rebuild a project\n  custom    Extra command"));
        var catalog = Catalog.Load(Path.Combine(AppContext.BaseDirectory, "specs"), _root);
        using var session = new Session(catalog);
        Assert.Equal("Release", session.Complete("dotnet build -c R", 17, _root)[0].InsertText);
        Assert.Equal("custom", session.Complete("dotnet cu", 9, _root)[0].InsertText);
    }

    [Fact]
    public void AlternateFormatsKeepStaticValuesButDropGenerators()
    {
        var file = Path.Combine(_root, "test.source");
        foreach (var source in new[]
        {
            """{"name":"demo","subcommands":[{"name":"run","options":[{"name":["-r","--region"],"args":{"suggestions":[{"name":"west","description":"Western"}],"generators":{"script":"do-not-run"}}}]}]}""",
            """{"name":"demo","commands":[{"name":"run","flags":{"-r, --region=":"Region"},"completion":{"flag":{"region":["west\tWestern","$do-not-run"]}}}]}"""
        })
        {
            File.WriteAllText(file, source);
            var data = DefinitionConverter.Read(file, "Auto");
            Assert.DoesNotContain("do-not-run", data.Json);
            File.WriteAllText(Path.Combine(_root, "demo.json"), data.Json);
            using var session = new Session(Catalog.Load(_root));
            var row = Assert.Single(session.Complete("demo run -r ", 12, _root));
            Assert.Equal("west", row.InsertText);
            Assert.Equal("Western", row.Description);
        }
    }

    [Fact]
    public void HistoryDiscoveryOnlyReturnsNamesAndCounts()
    {
        var events = SpecGenerator.Frequent(["gh pr list", "git.exe status", "git branch | Sort-Object", "#ignore me", "& $dynamic secret"], 1);
        Assert.Equal(new ToolUsage("git", 2), Assert.Single(events));
    }

    [Theory]
    [InlineData("../sample")]
    [InlineData("nul")]
    [InlineData("bad;command")]
    public void HelpOutputNamesMustBeSimpleFileNames(string name) => Assert.Throws<ArgumentException>(() => SpecGenerator.FromHelp(name, "--good"));

    [Fact]
    public void AHelpScreenWithoutOptionsIsNotSaved() => Assert.Throws<InvalidDataException>(() => SpecGenerator.FromHelp("sample", "Not a command"));

    [Fact]
    public async Task ReadsActualDotnetHelp()
    {
        var path = ToolProcess.Find("dotnet")!;
        var json = await SpecGenerator.FromToolAsync("dotnet", path, _root, "--help", 0);
        using var document = JsonDocument.Parse(json);
        Assert.True(document.RootElement.GetProperty("commands").TryGetProperty("build", out _));
        Assert.True(document.RootElement.GetProperty("options").TryGetProperty("--version", out _));
    }
}
