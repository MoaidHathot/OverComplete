using System.Globalization;
using System.Text.RegularExpressions;
using OverComplete.Menu;

namespace OverComplete.Tests;

public sealed class PresentationTests
{
    private static readonly Regex Sgr = new("\x1b\\[[0-9;]+m");
    private static string Plain(string text) => Sgr.Replace(text, "");
    private static Renderer Menu(MenuStyle style, bool sixel = false) => new(
        new Appearance(Theme.Get("Midnight"), style, IconSet.Unicode, MenuDensity.Comfortable), true, sixel);

    [Fact]
    public void PathsWrapAtSeparatorsAndNeverSplitATextElement()
    {
        const string path = "src/worker\\部署👩‍💻  a\u0301bcdefghijkl.csproj";
        var parts = Cells.Split(path, 11, path: true).ToArray();
        Assert.Equal("src/worker\\", parts[0]);
        Assert.Equal(path, string.Concat(parts));
        var starts = StringInfo.ParseCombiningCharacters(path);
        int pos = 0;
        foreach (var part in parts)
        {
            Assert.Contains(pos, starts);
            Assert.InRange(Cells.Width(part), 1, 11);
            pos += part.Length;
        }
        Assert.Equal("…部署👩‍💻a\u0301", Cells.FitEnd("src/部署👩‍💻a\u0301", 8));
        Assert.Equal("src/…/App.csproj", Cells.FitPath("src/Operations and Reporting/App.csproj", 16));
        Assert.Equal("App.csproj", Cells.FitPath("src/App.csproj", 10));
        Assert.Equal("a  b", Cells.Label("a  b"));
        Assert.Equal(new string('a', 766), Cells.Clean(new string('a', 766) + " \U0001f600"));
    }

    private static readonly Result Projects = new("dotnet run", "src", Enumerable.Range(0, 14).Select(i =>
    {
        string path = $@"src\Features\Operations and Reporting\BackOfficeHost\Northwind.Reporting.Pipeline.Worker{i:00}.csproj";
        return new CompletionItem(path, $"'{path}'", "Processes jobs", CompletionKind.Project, "dotnet run", 21, 3, 0,
            Detail: "net10.0 · Exe · Microsoft.NET.Sdk");
    }).ToArray());

    [Theory]
    [InlineData(MenuStyle.Luxe, 104, 15)]
    [InlineData(MenuStyle.Neon, 104, 15)]
    [InlineData(MenuStyle.Compact, 78, 11)]
    [InlineData(MenuStyle.Minimal, 86, 12)]
    [InlineData(MenuStyle.Clean, 94, 15)]
    [InlineData(MenuStyle.Clean, 32, 7)]
    public void ProjectRowsShowTheDistinctEndAndKeepTheirHeight(MenuStyle style, int width, int height)
    {
        var renderer = Menu(style, sixel: true);
        int? previous = null;
        foreach (int n in new[] { 0, 1, 7, 12, 13, 0 })
        {
            var frame = renderer.Draw(Projects, n, width, height, "F7", false);
            Assert.Equal(previous ?? frame.Length, frame.Length);
            previous = frame.Length;
            Assert.InRange(frame.Length, 1, height);
            Assert.All(frame, row => Assert.Equal(width, Cells.Width(Plain(row))));
            string output = Plain(string.Join('\n', frame));
            Assert.Contains($"Worker{n:00}.csproj", output);
            if (width >= 78)
            {
                Assert.Contains(@"src\Features\Operations and Reporting", output);
                Assert.Contains("net10.0", output);
            }
            Assert.Null(renderer.Graphic);
            Assert.Null(renderer.Pending);
        }
    }

    [Fact]
    public void LiveDocsUseAvailableSpaceAndScrollOnlyAtTheListEdge()
    {
        var renderer = Menu(MenuStyle.Luxe);
        var rows = Enumerable.Range(0, 20).Select(i => new CompletionItem($"row-{i:00}", "x", "A useful description",
            CompletionKind.Command, "cli", 0, 0, 0, "cli --example")).ToArray();
        string Draw(int n) => Plain(string.Join('\n', renderer.Draw(new("cli", "", rows), n, 104, 15, "F7", false)));
        var start = Draw(0);
        Assert.DoesNotContain('▀', start);
        Assert.Contains("cli --example", start);
        Assert.Contains("row-00", Draw(10));
        Assert.DoesNotContain("row-00", Draw(11));
        Assert.DoesNotContain("row-00", Draw(10));
        Assert.Contains("row-00", Draw(0));
    }

    [Fact]
    public void InspectionScrollsToTheEndOfALongNameAndReturnsToTheSamePage()
    {
        var renderer = Menu(MenuStyle.Clean);
        var list = Projects.Items.ToArray();
        string path = "src/" + new string('a', 120) + "/部署/" + new string('b', 120) + ".csproj";
        list[5] = list[5] with { Label = path, Description = "End of description" };
        var result = Projects with { Items = list };
        string[] Draw(int inspect) => renderer.Draw(result, 5, 32, 6, "F7", false, inspect).Select(Plain).ToArray();
        var before = Draw(-1);
        Assert.Contains("src/", Draw(0)[1]);
        Assert.True(renderer.MaxScroll > 0);
        var last = Draw(renderer.MaxScroll);
        Assert.Contains("End of description", last[^2]);
        Assert.Contains(".csproj", string.Concat(last.Select(line => line.Trim())));
        Assert.Equal(before, Draw(-1));
    }

    [Fact]
    public void CleanHeadingsDoNotConsumeIndicesOrChangeTheEdit()
    {
        CompletionItem Target(string name) => new(name, name, "Task summary", CompletionKind.Script, "make", 5, 0, 0);
        var result = new Result("make", "", [Target("deploy"), Target("dev"), Target("test"), Target("dev-down"), Target("lint"), Target("build")]);
        var clean = Presentation.Arrange(result, MenuStyle.Clean);
        Assert.Equal(["dev", "dev-down", "lint", "test", "deploy", "build"], clean.Items.Select(c => c.Label));
        var lines = Menu(MenuStyle.Clean).Draw(clean, 3, 86, 15, "F7", false).Select(Plain).ToArray();
        Assert.Contains("DEVELOPMENT", lines[0]);
        Assert.Contains("TESTS", lines[4]);
        Assert.Contains("RELEASE", lines[6]);
        Assert.Contains("4/6", lines[^1]);
        var tasks = lines.Where(l => l.Contains("Task summary")).ToArray();
        Assert.Equal(6, tasks.Select(t => t.TrimStart()[0]).Distinct().Count());
        Assert.Single(tasks.Select(t => t.IndexOf("Task summary", StringComparison.Ordinal)).Distinct());
        Assert.Equal("make test", clean.Items[3].Apply("make "));
        Assert.Same(result, Presentation.Arrange(result, MenuStyle.Luxe));
        Assert.Equal("deploy", Presentation.Arrange(result with { Filter = "de" }, MenuStyle.Clean).Items[0].Label);
    }
}
