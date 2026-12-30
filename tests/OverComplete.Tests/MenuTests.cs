using System.Text.RegularExpressions;
using OverComplete.Menu;

namespace OverComplete.Tests;

public sealed class MenuTests
{
    private static string Plain(string text) => Regex.Replace(text, "\x1b\\[[0-9;]+m", "");

    [Theory]
    [InlineData(28, 5)]
    [InlineData(54, 8)]
    [InlineData(73, 10)]
    [InlineData(96, 13)]
    public void RowWidthIncludesWideGlyphsAndCombiningMarks(int width, int rows)
    {
        var renderer = new Renderer(Theme.Get("Orchid"), false);
        var options = new[] { "--test", "👩‍💻 release", "部署预览", "ábcde", "\x1b]52;a;test\a", new string('x', 180) }
            .Select(name => new CompletionItem(name, "text", "\n\tRun 测试! \x1b[3A", CompletionKind.Script, "test", 0, 1, 0, "npm run test")).ToArray();
        var rendered = renderer.Draw(new("npm run", "", options), 1, width, rows, "F7", false);
        Assert.InRange(rendered.Length, 5, rows);
        Assert.All(rendered.Select(Plain), row =>
        {
            Assert.Equal(width, Cells.Width(row));
            Assert.DoesNotContain(row, char.IsControl);
        });
    }

    [Fact]
    public void SixelEncodesSixRowsPerBandAndTerminatesTheRaster()
    {
        var pixels = Enumerable.Repeat(0xff0000, 24).Concat(Enumerable.Repeat(0x0000ff, 4)).ToArray();
        var vt = Sixel.Encode(new Thumbnail(4, 7, pixels));
        Assert.StartsWith("\u001bP0;1;0q\"1;1;4;7#0;2;100;0;0#1;2;0;0;100", vt);
        Assert.EndsWith("$#0!4~-$#1!4@\u001b\\", vt);
    }

    [Fact]
    public void ImageDecoderProducesColorCellsAndRejectsInvalidFiles()
    {
        var dir = Directory.CreateTempSubdirectory("oc-images-");
        try
        {
            string path = Path.Combine(dir.FullName, "tiny.png");
            File.WriteAllBytes(path, Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVQIW2P4z8DwHwAFAAH/iZk9HQAAAABJRU5ErkJggg=="));
            var thumbnail = Thumbnail.Read(path, 12, 4, 0x102030);
            Assert.NotNull(thumbnail);
            Assert.Equal(8, thumbnail.Width);
            var rows = thumbnail.Render(12, 0x102030).ToArray();
            Assert.Equal(4, rows.Length);
            Assert.All(rows, line => Assert.Equal("  ▀▀▀▀▀▀▀▀  ", Plain(line)));
            Assert.Contains("38;2;255;0;0", rows[0]);
            File.WriteAllText(path, "not a png");
            Assert.Null(Thumbnail.Read(path, 12, 4, 0x102030));
        }
        finally { dir.Delete(true); }
    }
}
