using System.Management.Automation.Language;

namespace OverComplete.Tests;

public sealed class EngineTests
{
    internal static readonly Catalog Specs = Catalog.Load(Path.Combine(AppContext.BaseDirectory, "specs"));
    private readonly Engine _engine = new(Specs);
    private CompletionItem[] Query(string line) => _engine.Query(line, line.Length, "work").Items;

    [Fact]
    public void ShippedSpecsAreValid() => Assert.Empty(Specs.Errors);

    [Fact]
    public void OptionMetadataDescribesChoicesAndAliasesWithoutInsertingThem()
    {
        const string line = "dotnet run --conf";
        var choice = Assert.Single(Query(line));
        Assert.Contains("Debug, Release", choice.Detail);
        Assert.Contains("-c", choice.Detail);
        Assert.Equal("dotnet run --configuration", choice.Apply(line));
    }

    [Theory]
    [InlineData("dnx OverShell -- --upg")]
    [InlineData("dnx --source $feed OverShell@0.10.0 --no-http-cache -- --upg")]
    [InlineData("dotnet dnx overshell -- --upg")]
    [InlineData("dotnet tool exec --source 'D:\\My Tools' OverShell -- --upg")]
    [InlineData("Write-Host x; & 'C:\\Tools\\dnx.cmd' OverShell -- --upg")]
    [InlineData("Get-Item a | OverShell.exe --upg")]
    public void SelectsTheInnerCommand(string line)
    {
        var first = Query(line).First();
        Assert.Equal("--upgrade", first.InsertText);
        Assert.Equal(line + "rade", first.Apply(line));
    }

    [Fact]
    public void FlagsRespectScopeAndRepetition()
    {
        var options = Query("dnx OverShell --no-http-cache --source local --");
        Assert.Contains(options, c => c.InsertText == "--source");
        Assert.DoesNotContain(options, c => c.InsertText is "--upgrade" or "--no-http-cache");
        Assert.DoesNotContain(Query("dnx OverShell -- --upgrade --"), c => c.InsertText is "--upgrade" or "--source");
        Assert.Empty(Query("dnx Unknown -- --upg"));
    }

    [Theory]
    [InlineData("dotnet build --configuration=Re", "dotnet build --configuration=Release")]
    [InlineData("dotnet build -c R", "dotnet build -c Release")]
    [InlineData("dotnet build --configuration 'Re", "dotnet build --configuration 'Release'")]
    [InlineData("dotnet build --configuration \"Re", "dotnet build --configuration \"Release\"")]
    public void CompletesAnOptionValue(string line, string expected) => Assert.Equal(expected, Query(line).First().Apply(line));

    [Fact]
    public void TheInnermostStillActiveCommandWins()
    {
        const string line = "git switch $(git branch --show-current) --d";
        Assert.Equal("--detach", Query(line)[0].InsertText);
        int cursor = line.IndexOf("anch", StringComparison.Ordinal);
        var branch = _engine.Query(line, cursor, "work").Items[0];
        Assert.Equal("branch", branch.InsertText);
        Assert.Equal(line, branch.Apply(line));
        Assert.Equal("switch", Query("Write-Output $(git sw")[0].InsertText);
    }

    [Fact]
    public void PreservesTextOnBothSidesOfTheEditedToken()
    {
        const string line = "'🌙'; dotnet bujunk --no-restore | Out-Host";
        var item = _engine.Query(line, line.IndexOf("junk", StringComparison.Ordinal), "").Items.First();
        Assert.Equal("'🌙'; dotnet build --no-restore | Out-Host", item.Apply(line));
    }

    [Theory]
    [InlineData("dotnet build # notes ")]
    [InlineData("dotnet; ")]
    [InlineData("dotnet | ")]
    [InlineData("dotnet > ")]
    [InlineData("$dynamic x")]
    public void NoCommandLeakAcrossBoundaries(string line) => Assert.Empty(Query(line));

    [Fact]
    public void UsageIsScopedToTheCurrentDirectoryAndCommand()
    {
        const string line = "dotnet ";
        var top = Query(line)[0];
        var target = Query(line).First(c => c.InsertText == "test");
        _engine.Accepted("work", target);
        Assert.Equal("test", Query(line)[0].InsertText);
        Assert.Equal(top.Label, _engine.Query(line, line.Length, "other").Items[0].Label);
    }

    [Theory]
    [InlineData("my folder; Write-Output hi")]
    [InlineData("a'file")]
    [InlineData("one’file")]
    [InlineData("$($name)`x")]
    public void DataIsInsertedAsOneLiteral(string value)
    {
        string text = "dnx " + Input.Literal(value, '\0');
        var parsed = Parser.ParseInput(text, out _, out var errors);
        Assert.Empty(errors);
        var command = Assert.IsType<CommandAst>(Assert.Single(Assert.IsType<PipelineAst>(Assert.Single(parsed.EndBlock.Statements)).PipelineElements));
        Assert.Equal(value, Assert.IsType<StringConstantExpressionAst>(command.CommandElements[1]).Value);
    }
}
