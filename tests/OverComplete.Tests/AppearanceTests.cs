using System.Text.RegularExpressions;
using OverComplete.Menu;

namespace OverComplete.Tests;

public sealed class AppearanceTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("overcomplete-look-").FullName;
    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static readonly Regex Sgr = new("\x1b\\[[0-9;]+m");
    private static void Fits(string[] frame, int width, int height)
    {
        Assert.InRange(frame.Length, 1, height);
        foreach (var row in frame)
        {
            var plain = Sgr.Replace(row, "");
            Assert.DoesNotContain(plain, char.IsControl);
            Assert.Equal(width, Cells.Width(plain));
        }
    }

    [Theory]
    [InlineData(28, 5)]
    [InlineData(41, 8)]
    [InlineData(72, 10)]
    [InlineData(86, 12)]
    [InlineData(104, 15)]
    public void EachStyleFitsSingleAndMultipleResults(int width, int height)
    {
        // A cell spilling onto another line corrupts the prompt on dismissal.
        foreach (MenuStyle style in Enum.GetValues<MenuStyle>())
        foreach (IconSet icons in Enum.GetValues<IconSet>())
        foreach (MenuDensity density in Enum.GetValues<MenuDensity>())
        {
            var appearance = new Appearance(Theme.Get("Afterparty"), style, icons, density);
            var renderer = new Renderer(appearance, true);
            foreach (int n in new[] { 1, 2, 3, 4, 6, 50, 245 })
            {
                var item = new CompletionItem("--launch <项目>", "--launch", "Launch 👩‍💻 an application using a long name and trailing options.",
                    CompletionKind.Option, "git", 0, 0, 0, "git launch --app 'Hello Wörld'", Tag: "測試", Detail: "metadata\u001b[2J");
                var items = new Result("git", "la", Enumerable.Repeat(item, n).ToArray());
                Fits(renderer.Draw(items, n - 1, width, height, "Ctrl+Alt+F8", true), width, height);
            }
        }
    }

    [Fact]
    public void AllPalettesAreReadableAndThePreviewMatchesTheirColors()
    {
        var themes = new ThemeLibrary(_root).Themes;
        Assert.Equal(24, themes.Length);
        foreach (var theme in themes)
        {
            Assert.True(Theme.Contrast(theme.Panel, theme.Text) >= 4.5, theme.Name);
            var look = new Appearance(theme, MenuStyle.Luxe, IconSet.Unicode, MenuDensity.Comfortable);
            var preview = ThemeStudio.Preview(look, 0, 104, true, "F7");
            Fits(preview, 104, 15);
            Assert.Contains(Theme.Fg(theme.Accent), string.Join("", preview));
            Assert.Contains("▀", string.Join("", preview));
            foreach (int bg in theme.Selection.Append(theme.Details).Append(theme.Panel))
            foreach (var fg in new[] { theme.Accent, theme.Muted, theme.Secondary, theme.Highlight, theme.Warning })
                Assert.True(Theme.Contrast(bg, Theme.Legible(fg, bg)) >= 4.5);
        }
    }

    [Theory]
    [InlineData(34, 10)]
    [InlineData(62, 16)]
    [InlineData(104, 18)]
    [InlineData(138, 29)]
    public void GalleryFitsTheAlternateScreen(int width, int height)
    {
        var library = new ThemeLibrary(_root);
        foreach (var style in Enum.GetValues<MenuStyle>())
        {
            var look = library.Startup() with { Style = style };
            var rows = ThemeStudio.Draw(library.Themes, look, 0, 0, 4, width, height, true, "F7");
            Fits(rows, width, height);
            Assert.Equal(height, rows.Length);
        }
    }

    [Fact]
    public void ReferenceInformationDoesNotBecomePartOfTheInsertion()
    {
        var refs = Sources.References(string.Join('\0', "feature/colors", "7dea13a", "3 hours ago", "Maya", "Align the menu ─ add detail", "*"), "branches");
        var engine = new Engine(EngineTests.Specs);
        var row = Assert.Single(engine.Query("git switch feat", 15, "", r => r.Provider == "branches" ? refs : []).Items);
        Assert.Equal("git switch feature/colors", row.Apply("git switch feat"));
        Assert.Equal("current", row.Tag);
        Assert.Contains("Maya", row.Detail);
        Assert.Contains("7dea13a", row.Detail);
        Assert.Contains("Align the menu", row.Description);
    }

    [Fact]
    public void OnlyTheRequestedPanelCarriesAnImage()
    {
        var library = new ThemeLibrary(_root);
        var look = library.Startup();
        string Frame(bool media, int width, MenuStyle style) => string.Join("", ThemeStudio.Preview(look with { Style = style }, 1, width, media, "F7", true));
        Assert.Contains("\u001bP0;1;0q", Frame(true, 102, MenuStyle.Luxe), StringComparison.Ordinal);
        Assert.DoesNotContain("\u001bP", Frame(false, 102, MenuStyle.Luxe), StringComparison.Ordinal);
        Assert.DoesNotContain("\u001bP", Frame(true, 46, MenuStyle.Neon), StringComparison.Ordinal);
        Assert.DoesNotContain("\u001bP", Frame(true, 102, MenuStyle.Compact), StringComparison.Ordinal);
    }

    [Fact]
    public void UserThemesInheritAndPersistWithoutExecutingData()
    {
        var path = Path.Combine(_root, "base.json");
        File.WriteAllText(path, """{"name":"Plum", "extends":"Orchid", "colors":{"accent":"#12FFFF"},"border":{"style":"double"},"selection":{"indicator":"→","gradient":["#111111","#333333"]}}""");
        new ThemeLibrary(_root).Import(path, null, false);
        File.WriteAllText(path, """{"name":"A violet", "extends":"PLUM", "art":"None"}""");
        new ThemeLibrary(_root).Import(path, null, false);
        var library = new ThemeLibrary(_root);
        var look = library.Configure("a Violet", "neon", "minimal", "compact");
        library.Save(look);
        var loaded = new ThemeLibrary(_root).Startup();
        Assert.Equal(0x12ffff, loaded.Theme.Accent);
        Assert.Equal(FrameStyle.Double, loaded.Theme.Border);
        Assert.Equal(Scene.None, loaded.Theme.Art);
        Assert.Equal(MenuStyle.Neon, loaded.Style);
        Assert.Equal(MenuDensity.Compact, loaded.Density);
        Assert.Equal(IconSet.Minimal, loaded.Icons);
        var preview = string.Join("", ThemeStudio.Preview(loaded, 0, 95, true, "F7"));
        Assert.Contains("→", preview);
        Assert.DoesNotContain("▀", preview);
        File.WriteAllText(path, """{"name":"Plum","extends":"A violet"}""");
        Assert.Throws<InvalidDataException>(() => library.Import(path, null, true));
        Assert.Empty(new ThemeLibrary(_root).Errors);
    }

    [Fact]
    public void ImportsOnlyWindowsTerminalColorFields()
    {
        string path = Path.Combine(_root, "settings.json");
        File.WriteAllText(path, """
            { // settings.json can contain comments and trailing commas
              "extra":"unrelated", "schemes":[{"name":"Ice","background":"#0c1011","foreground":"#ffffff","cyan":"#12cdef",}], }
            """);
        var library = new ThemeLibrary(_root);
        library.Import(path, "Ice", false);
        Assert.Equal(0x12cdef, new ThemeLibrary(_root).Find("ice").Accent);
        Assert.DoesNotContain("unrelated", File.ReadAllText(Path.Combine(library.DirectoryPath, "Ice.json")));
    }

    [Fact]
    public void CorruptPreferencesAndUntrustedThemeContentFailClosed()
    {
        string dir = Directory.CreateDirectory(Path.Combine(_root, "themes")).FullName;
        File.WriteAllText(Path.Combine(dir, "bad.json"), """{"name":"bad","extends":"Ember","selection":{"indicator":"\u001b"}}""");
        File.WriteAllText(Path.Combine(dir, "circle.json"), """{"name":"circle","extends":"circle"}""");
        File.WriteAllText(Path.Combine(_root, "appearance.json"), "{bad");
        var library = new ThemeLibrary(_root);
        Assert.Equal("Afterparty", library.Startup().Theme.Name);
        Assert.Equal(3, library.Errors.Length);
    }
}
