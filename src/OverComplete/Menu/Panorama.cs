namespace OverComplete.Menu;

// Original pixel panoramas. The same geometry is sampled at 1x2 pixels per
// cell for portable VT and at 10x20 for a Sixel terminal. All colors follow
// the active theme; no I/O, timers, or random changes between keystrokes.
internal static class Panorama
{
    private static int Noise(int x, int y)
    {
        uint n = (uint)(x * 314159 + y * 271829 + 17);
        n = (n ^ n >> 13) * 0x85ebca6b;
        return (int)((n ^ n >> 16) % 1000);
    }

    public static Thumbnail Create(Theme theme, int columns, int rows, int scale)
    {
        int w = columns * scale, h = rows * 2 * scale;
        var rgb = new int[w * h];
        int ink = theme.Light ? theme.Text : Theme.Mix(theme.Panel, 0x020419, .36);
        int sky = theme.Light ? Theme.Mix(theme.Secondary, theme.Panel, .26) : Theme.Mix(ink, theme.Secondary, .20);
        int horizon = theme.Light ? theme.Panel : Theme.Mix(theme.Accent, theme.Gold, .28);
        int sun = theme.Light ? 0xfff9d5 : Theme.Mix(theme.Gold, 0xffffff, .38);
        int sunset = theme.Light ? 0xffce83 : theme.Gold;
        var skyStops = theme.Light ? new[] { sky, Theme.Mix(sky, theme.Panel, .41), Theme.Mix(theme.Accent, theme.Panel, .75), horizon }
            : [sky, Theme.Mix(sky, theme.Secondary, .70), theme.Accent, horizon];
        var planet = new[] { theme.Highlight, theme.Secondary, theme.Accent, ink };
        double cx = w * (theme.Art switch { Scene.Orbit => .61, Scene.Peaks => .54, _ => .65 });
        double cy = theme.Art == Scene.Peaks ? .37 : .54;
        int unit = Math.Max(1, scale / 3);

        for (int row = 0; row < h; row++)
        {
            double y = (row + .5) / h;
            int air = Theme.Gradient(skyStops, y * 1.4);
            for (int col = 0; col < w; col++)
            {
                double x = (col + .5) / w;
                double dx = (col + .5 - cx) / h;
                double distance = Math.Sqrt(dx * dx + (y - cy) * (y - cy));
                int pixel = Theme.Mix(air, sun, .23 * Math.Max(0, 1 - distance));
                int star = Noise(col / unit, row / unit);
                if (y < .38 && star > 982) pixel = Theme.Mix(pixel, 0xffffff, .25 + (star - 982) * .035);
                if (distance < (theme.Art == Scene.Peaks ? .25 : .35) && (y < .47 || scale == 1 || row % (unit * 3) != 0)) pixel = Theme.Mix(sun, sunset, y);

                switch (theme.Art)
                {
                    case Scene.Skyline:
                        for (int layer = 0; layer < 2; layer++)
                        {
                            int building = scale * (layer + 2);
                            int column = col / building;
                            int seed = Noise(column, layer + 2);
                            double setback = Math.Max(0, 1 - Math.Abs((column + .5) * building - cx) * 1.65 / h);
                            double top = .72 + .16 * layer - .001 * (seed % 385) + .32 * setback;
                            if (scale > 1 && seed % 3 == 0 && col % (scale * (layer + 2)) == scale && y < top && y > top - .12)
                                pixel = y < top - .09 ? theme.Highlight : ink;
                            if (y < top) continue;
                            pixel = Theme.Mix(ink, theme.Secondary, layer == 0 ? .34 : .07);
                            if (y > top + .06 && star > (scale == 1 ? 879 : 560) && (scale == 1 || (row / unit % 2 == 0 && col / unit % 2 == 0)))
                                pixel = Theme.Mix(pixel, seed % 2 == 0 ? theme.Highlight : theme.Accent, .66);
                        }
                        break;
                    case Scene.Peaks:
                        for (int layer = 0; layer < 3; layer++)
                        {
                            double ridge = .36 + .19 * layer + .20 * Math.Abs(Math.Sin(x * (10 - layer) + layer * 4.7))
                                + .08 * Math.Sin(x * 26 + layer) + .04 * Math.Sin(47 * x) + .025 * Math.Cos(x * 138);
                            if (y > ridge) pixel = Theme.Mix(ink, theme.Secondary, .62 - layer * .285);
                            else if (layer == 0 && y > ridge - .035) pixel = Theme.Mix(sun, theme.Highlight, .35);
                        }
                        break;
                    case Scene.Coast:
                        if (y > .60)
                        {
                            // Thin horizontal ripples rather than per-pixel noise.
                            int shimmer = Noise((col + row * unit) / (unit * 5), row);
                            double depth = (y - .6) / .4;
                            pixel = Theme.Mix(theme.Accent, ink, Math.Clamp(.26 + depth * .65 + (shimmer - 500) * .00024, 0, 1));
                            if (Math.Abs(dx + Math.Sin(row * 3) * .08) < .30 - depth * .18 + (shimmer - 500) * .00034 && shimmer > depth * 400)
                                pixel = Theme.Mix(sun, sunset, depth);
                        }
                        double shore = Math.Min(x, 1 - x) * 1.2 + .025 * Math.Sin(36 * x) + .014 * Math.Cos(99 * x);
                        if (y > .39 + shore && y < .69) pixel = Theme.Mix(ink, theme.Secondary, .29);
                        if (y > .55 + shore && y < .79) pixel = ink;
                        break;
                    case Scene.Orbit:
                        pixel = Theme.Mix(ink, sky, .18 + .58 * Math.Abs(Math.Sin(x * 3 + y * .7)));
                        if (star > 986) pixel = Theme.Mix(pixel, sun, .45 + (star - 986) * .04);
                        if (distance < .425) pixel = Theme.Gradient(planet, y + .12 * dx + .03 * Math.Sin(32 * y));
                        double band = y - cy + dx * .21;
                        double radius = Math.Sqrt(dx * dx + band * band * 42);
                        if ((band > 0 || distance >= .425) && radius is > .76 and < 1.25)
                            pixel = radius is > .88 and < .98 ? sun : Theme.Mix(theme.Highlight, sun, band > 0 ? .55 : .14);
                        break;
                }
                rgb[row * w + col] = pixel;
            }
        }
        return new(w, h, rgb);
    }
}
