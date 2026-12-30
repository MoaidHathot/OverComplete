using System.Text;
using StbImageSharp;
using static OverComplete.Menu.Theme;

namespace OverComplete.Menu;

// Two pixels per cell, using independent foreground and background. Unlike
// terminal-specific image protocols this also works through ConPTY and tmux.
internal sealed record Thumbnail(int Width, int Height, int[] Pixels)
{
    public string? Dimensions { get; init; }

    public static Thumbnail? Read(string path, int columns, int rows, int background)
    {
        try
        {
            if (!FileValues.IsImage(Path.GetExtension(path)) || columns < 1 || rows < 1) return null;
            var info = new FileInfo(path);
            if (!info.Exists || info.Length is 0 or > 8_388_608 || info.Attributes.HasFlag(FileAttributes.ReparsePoint)) return null;
            using var file = info.OpenRead();
            if (ImageInfo.FromStream(file) is not { } size || size.Width < 1 || size.Height < 1 || (long)size.Width * size.Height > 12_000_000) return null;
            file.Position = 0;
            var image = ImageResult.FromStream(file, ColorComponents.RedGreenBlueAlpha);
            double scale = Math.Min((double)columns / image.Width, 2d * rows / image.Height);
            int w = Math.Max(1, (int)Math.Round(image.Width * scale));
            int h = Math.Max(1, (int)Math.Round(image.Height * scale));
            int[] pixels = new int[w * h];
            // Average each destination pixel's footprint, compositing transparency
            // onto the actual panel color rather than a black matte.
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                long r = 0, g = 0, b = 0, n = 0;
                int y0 = y * image.Height / h, x0 = x * image.Width / w;
                for (int iy = y0; iy < Math.Max(y0 + 1, (y + 1) * image.Height / h); iy++)
                for (int ix = x0; ix < Math.Max(x0 + 1, (x + 1) * image.Width / w); ix++)
                {
                    int i = (iy * image.Width + ix) * 4;
                    int a = image.Data[i + 3];
                    r += image.Data[i] * a + (background >> 16) * (255 - a);
                    g += image.Data[i + 1] * a + ((background >> 8) & 255) * (255 - a);
                    b += image.Data[i + 2] * a + (background & 255) * (255 - a);
                    n += 255;
                }
                pixels[y * w + x] = (int)((r / n << 16) | (g / n << 8) | (b / n));
            }
            return new(w, h, pixels) { Dimensions = $"{image.Width} × {image.Height}" };
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return null; }
    }

    public IEnumerable<string> Render(int columns, int background)
    {
        int indent = (columns - Width) / 2;
        for (int y = 0; y < Height; y += 2)
        {
            var row = new StringBuilder(new string(' ', indent));
            for (int x = 0; x < Width; x++)
            {
                int top = Pixels[y * Width + x];
                int bottom = y + 1 < Height ? Pixels[(y + 1) * Width + x] : background;
                row.Append(Fg(top)).Append(Bg(bottom)).Append('▀');
            }
            yield return row.Append(Bg(background)).Append(' ', columns - Width - indent).ToString();
        }
    }
}
