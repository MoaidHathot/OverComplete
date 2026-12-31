# Theme Studio

```powershell
Enable-OverComplete -Sixel      # for terminals with Sixel support
Show-OverCompleteTheme
```

![Interactive theme browser](studio.png)

The picker uses the completion renderer with four local examples. It never runs the displayed commands. A wide terminal shows a scrollable palette list alongside the live example. A narrow pane gives the preview the full width.

| Key | Action |
|---|---|
| ↑ ↓, PgUp PgDn, Home End | Browse themes |
| ← → | Switch layout |
| I | Cycle Unicode, Minimal, NerdFont and Brand glyphs |
| D | Switch between Comfortable and Compact density |
| Space | Switch between Git, OverShell options, npm and a single package |
| Tab | Move the selected preview row |
| Enter | Apply and save, or just apply when started with `-SessionOnly` |
| Esc | Return to the previous appearance |

## Four layouts, 24 palettes

**Luxe** pairs a soft selection gradient and keyboard hints with the selected command's documentation. Wide cards can show the latest branch commit, version and author of a cached .NET package, an image, directory contents, or container information. Previews are bounded and folder inspection only runs for the selected entry.

![Miami Vice with a coastal sunset](miami-vice.png)

**Neon** uses a bright selection, line numbers and heavier framing. **Minimal** keeps a borderless list of descriptions. **Compact** fits a shorter menu in small splits. `-Density Compact` also reduces the height of other layouts.

![Neon style in Afterparty](afterparty-neon.png)

```powershell
Get-OverCompleteTheme
Set-OverCompleteTheme Afterparty -Style Luxe -Density Comfortable -Icons Unicode
Set-OverCompleteTheme 'Tokyo Nights' -Style Neon -SessionOnly
Show-OverCompleteTheme Supernova -Preview -Sample Git
Show-OverCompleteTheme Sakura -Preview -Style Compact -Width 55
```

![Supernova's orbital illustration](supernova.png)

The four original scenes are rendered from each palette: Skyline, Peaks, Orbit and Coast. Local thumbnails take precedence. Portable rendering uses two color samples per cell; Sixel uses 10 × 20 logical pixels per cell. `-Icons NerdFont` needs a patched font. `Brand` uses tool-specific marks and colors with Unicode fallbacks.

![Daylight palette Matcha](matcha.png)

**[Compare all 24 themes at full size](collection.webp)**

## Saving and importing

`Set-OverCompleteTheme` and Enter in the studio save the palette, style, icon set and density to `appearance.json` in the OverComplete configuration directory. `-SessionOnly` applies them until the session ends. `Enable-OverComplete` changes only specified options for this session. Use `-Sixel`, `-NoMedia` and key settings in your profile when appropriate for that host.

```powershell
Import-OverCompleteTheme ./my-theme.json -Apply
Import-OverCompleteTheme ./settings.json -Scheme 'One Half Dark' -Apply
Import-OverCompleteTheme ./terminal-scheme.json
Export-OverCompleteTheme ./MyPalette.json -Name 'Miami Vice'
Get-OverCompleteStatus | Format-List Theme*,Style,Icons,Density,Media
```

Export writes a self-contained JSON theme, resolving inheritance. Its new name defaults to the filename without the extension. Share it with a friend who can run `Import-OverCompleteTheme ./MyPalette.json -Apply`.

Import accepts a single Windows Terminal color scheme or a `settings.json` file with a named entry under `schemes`. Only palette colors and the name are copied from Terminal settings. For custom themes, start with a built-in and override the fields you want:

```json
{
  "name": "Electric Peach",
  "extends": "Afterparty",
  "art": "Coast",
  "colors": {
    "background": "#200F22",
    "foreground": "#FFF8FB",
    "accent": "#FF9870",
    "secondary": "#FA68AA",
    "highlight": "#78FDE1"
  },
  "selection": { "indicator": "▌", "gradient": ["#64264C", "#321E41"] },
  "border": { "style": "Rounded", "gradient": ["#FF9870", "#FA68AA", "#78FDE1"] }
}
```

Colors are `#RRGGBB`; optional roles include `muted`, `surface`, `selection`, `border`, `gold` and `danger`. Normal text must have at least 4.5:1 contrast against the background. A border may be `Rounded`, `Square`, `Heavy`, `Double` or `None`. `"art": "None"` hides scenery while preserving real image previews. Gradient lists take one to eight colors. A selection marker must fit one terminal cell.

Custom files live in `(Get-OverCompleteStatus).ThemeDirectory` under `OVERCOMPLETE_HOME`, or the same configuration root as your [specs](specs.md). Use `-Force` to replace an imported file. Invalid files are skipped and reported in `ThemeErrors`. The module falls back to Afterparty if the saved selection cannot be loaded.
