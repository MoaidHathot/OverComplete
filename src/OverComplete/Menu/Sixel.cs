using System.Text;

namespace OverComplete.Menu;

// Windows Terminal and OverShell use 10x20 logical pixels per sixel cell.
// The caller places the raster last so that drawing text cannot erase it.
internal sealed record Sixel(int Column, int Row, int Rows, string Data)
{
    public static string Encode(Thumbnail image)
    {
        var (width, height, pixels) = image;
        // Retain exact colors for flat artwork. For photos, average a 3:3:2
        // histogram rather than rounding dark colors to the bottom of a cube.
        var colors = pixels.Distinct().Take(257).ToArray();
        var indexes = new byte[pixels.Length];
        if (colors.Length <= 256)
        {
            var lookup = colors.Select((rgb, i) => (rgb, i)).ToDictionary(x => x.rgb, x => (byte)x.i);
            for (int i = 0; i < pixels.Length; i++) indexes[i] = lookup[pixels[i]];
        }
        else
        {
            colors = new int[256];
            var bins = new (int R, int G, int B, int Count)[256];
            for (int i = 0; i < pixels.Length; i++)
            {
                int r = pixels[i] >> 16, g = (pixels[i] >> 8) & 255, b = pixels[i] & 255;
                indexes[i] = (byte)((r & 224) | ((g >> 3) & 28) | (b >> 6));
                ref var bin = ref bins[indexes[i]];
                bin.R += r;
                bin.G += g;
                bin.B += b;
                bin.Count++;
            }
            for (int i = 0; i < bins.Length; i++)
            {
                var (r, g, b, n) = bins[i];
                colors[i] = n == 0 ? -1 : ((r / n) << 16) | ((g / n) << 8) | (b / n);
            }
        }

        static int Percent(int channel) => (channel * 100 + 127) / 255;
        var vt = new StringBuilder($"\u001bP0;1;0q\"1;1;{width};{height}");
        for (int i = 0; i < colors.Length; i++)
        {
            int rgb = colors[i];
            if (rgb >= 0) vt.Append($"#{i};2;{Percent(rgb >> 16)};{Percent((rgb >> 8) & 255)};{Percent(rgb & 255)}");
        }
        var masks = new byte[colors.Length * width];
        var ends = new int[colors.Length];
        for (int y = 0; y < height; y += 6)
        {
            if (y > 0) vt.Append('-');
            Array.Clear(ends);
            Array.Clear(masks);
            for (int bit = 0; bit < 6 && y + bit < height; bit++)
            for (int x = 0; x < width; x++)
            {
                int color = indexes[(y + bit) * width + x];
                masks[color * width + x] |= (byte)(1 << bit);
                ends[color] = Math.Max(ends[color], x + 1);
            }
            for (int c = 0; c < colors.Length; c++)
            {
                if (ends[c] == 0) continue;
                vt.Append("$#").Append(c);
                var strip = masks.AsSpan(c * width, ends[c]);
                while (!strip.IsEmpty)
                {
                    int length = strip.IndexOfAnyExcept(strip[0]);
                    if (length < 0) length = strip.Length;
                    char ch = (char)(63 + strip[0]);
                    if (length > 3) vt.Append('!').Append(length).Append(ch);
                    else vt.Append(ch, length);
                    strip = strip[length..];
                }
            }
        }
        return vt.Append("\u001b\\").ToString();
    }
}
