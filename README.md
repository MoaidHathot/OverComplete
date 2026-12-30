# OverComplete

**Find the next argument without leaving your PowerShell prompt.** Type `git ch`, `npm run ` or `dnx OverShell -- --up` to see matching commands, live values, flags, and examples. Use the arrow keys to explore, Tab to insert, or **F7 to switch it off**.

![Afterparty: Git branch completions beside a neon skyline and commit details](docs/afterparty.png)

**[Explore all 24 themes](docs/collection.webp)** · [Theme Studio and customization](docs/appearance.md) · [Teach it a CLI](docs/specs.md)

OverComplete is a PowerShell module with a .NET engine. It draws directly in the terminal with VT colors and Unicode. There is no background service, account, or required terminal extension. Tested on Windows with PowerShell 7.6 and interactive PSReadLine 2.2.0 and 2.4.5 via ConPTY.

## Try it

Use **PowerShell 7.4+** (`pwsh`), PSReadLine 2.2+ and a true-color terminal such as Windows Terminal or OverShell. From the source checkout, build once with the .NET 8 SDK or later:

```powershell
./build.ps1
Import-Module ./artifacts/OverComplete/OverComplete.psd1
Show-OverCompleteTheme
```

For the prebuilt ZIP, extract the `OverComplete` folder and import `OverComplete/OverComplete.psd1` from there. No SDK is needed for the ZIP. To load on every startup, put the `Import-Module` line with an **absolute path** at the end of `$PROFILE`, after configuring PSReadLine.

Try these at the prompt. The space at the end matters:

| Type | Explore |
|---|---|
| `git ch` | Checkout, cherry-pick and other matches |
| `git switch ` | Local and remote branches in this repository |
| `npm run ` | Scripts from the nearest `package.json` |
| `dotnet build -c ` | Configuration values |
| `dotnet run --project ` | Solutions and projects below the working directory |
| `dnx ` or `dnx OverShell@` | Tools from a local manifest and NuGet cache, or cached versions |
| `dnx OverShell -- --instance ` | `main` and live workspace names when `overshell` is on PATH |
| `Get-ChildItem -Fil` then **Ctrl+Space** | PowerShell's native parameter completions |

![OverComplete showing upgrade options after the DNX separator](docs/menu.png)

## Controls

| Key | Behavior |
|---|---|
| **F7** | Pause or resume in this session, including from an open menu. |
| **Ctrl+Space** | Request suggestions explicitly, including in the middle of a line. |
| **↑ / ↓**, **PgUp / PgDn** | Browse suggestions. Typing filters the list. |
| **Tab** | Insert the selection and continue to the next argument when applicable. |
| **Enter** | After navigating, or in a manually opened menu, insert only. In an automatic menu with no navigation, submit the line exactly as typed. |
| **Esc** | Dismiss the menu and keep the edit. |

Space, `-` and `@` open the menu for recognized commands. Outside the menu, Tab keeps its normal PSReadLine behavior. Whole-line predictions can appear alongside history when plugin prediction is enabled. Existing custom bindings take precedence.

**Pause really detaches.** F7 unregisters the predictor, cancels the session, removes the trigger and menu bindings and restores PSReadLine's previous completion shortcuts. Only the PSReadLine resume binding remains. No polling or keyboard hook is active. Settings are retained for resume; a new shell starts fresh.

```powershell
Get-OverCompleteStatus             # active keys, predictor, specs and diagnostics
Disable-OverComplete               # same as pausing with F7
Disable-OverComplete -Unbind       # remove even the resume key
Enable-OverComplete                # resume
Remove-Module OverComplete         # release every binding and unload the module
```

## Make it yours

**Afterparty** is the default. Run `Show-OverCompleteTheme` for a live preview. Use **↑↓** to pick a palette, **←→** for the layout, **I** for icons, **D** for density and **Space** to change the sample. **Enter** saves; **Esc** cancels.

![Theme Studio: the interactive palette browser using the live menu renderer](docs/studio.png)

```powershell
Get-OverCompleteTheme
Set-OverCompleteTheme 'Miami Vice' -Style Neon
Show-OverCompleteTheme Matcha -Preview -Sample Git
Enable-OverComplete -Theme Orchid -Sixel    # session overrides
Enable-OverComplete -ToggleKey F10 -MenuKey F11
Enable-OverComplete -Manual -NoPredictor   # explicit menu only
Enable-OverComplete -Manual:$false -NoPredictor:$false
```

Mix **Luxe**, **Neon**, **Minimal** or **Compact** with any palette. [Import a Windows Terminal scheme or design a theme](docs/appearance.md). Changing colors while paused keeps the session paused. If F7 is already assigned, select a free key with `-ToggleKey`.

The wide layout shows artwork, local files, NuGet package icons and spec images (PNG, JPEG, GIF first frame, BMP). It uses true-color half blocks by default. On recent Windows Terminal or OverShell builds, run **`Enable-OverComplete -Sixel`** before opening the studio for the high-resolution artwork shown above. Use `-Sixel:$false` for cells or `-NoMedia` for text. Narrow windows switch to a compact layout.

![Orchid theme and an OverShell package icon read from the local NuGet cache](docs/media.png)

## Teach it a CLI

```powershell
Get-OverCompleteTool -Top 12               # application names, counts, HasSpec
New-OverCompleteSpec gh,rg                 # parse the installed tools' --help
New-OverCompleteSpec gh -Depth 1 -Force    # include first-level subcommands
Get-OverCompletion 'gh pr cr'              # inspect results without typing
```

To preview generation for your most-used tools:

```powershell
Get-OverCompleteTool -Top 8 |
    Where-Object { !$_.HasSpec } |
    New-OverCompleteSpec -WhatIf
```

Review the list before removing `-WhatIf`: generation runs the chosen **applications** with a help flag. Discovery reads up to 3,000 in-memory history entries on demand and returns names and counts without storing command lines. To use captured help, pass `-HelpText` instead.

```powershell
Import-OverCompleteSpec -Figxit gh,kubectl    # download generated.json
Import-OverCompleteSpec ./mytool.json         # local data-only spec
Enable-OverComplete -Carapace                 # optional fallback on explicit requests
```

Seven curated starter definitions ship in [specs](specs). Generated or imported files overlay those definitions and reload immediately. See the [spec guide](docs/specs.md) for editing, artwork and providers.

## Behavior and compatibility

- OverComplete uses the PowerShell parser, PSReadLine's editor and a bounded session cache. Accepted items get a ranking boost for that command and directory. Pause clears the cache and ranking. Package discovery reads local metadata, not package feeds.
- Dynamic sources include local `git for-each-ref` and `overshell --instances`. Explicit requests may invoke native PowerShell completers, `docker ps`, or optional Carapace. These tools may use their own configured services. Imported JSON cannot specify arbitrary programs to run.
- The rich menu supports single-line ConsoleHost editing in Windows or Emacs mode. Its version-checked bridge uses PSReadLine internals for queued input and scroll accounting. Unsupported editor versions fall back to the predictor. Vi and screen-reader modes use the predictor only. `Get-OverCompleteStatus` reports conflicts and fallback reasons.
- After rebuilding the binary, start a fresh `pwsh` process to load the new version.

## Build and verify

```powershell
./build.ps1 -Pack
dotnet test ./tests/OverComplete.Tests/OverComplete.Tests.csproj
pwsh -NoProfile -NonInteractive -File ./tests/module.ps1

# Windows ConPTY tests in an isolated Python 3.12 environment
python -m pip install pywinpty==3.0.2 pyte==0.8.2
python ./tests/terminal.py
python ./tests/terminal.py --inbox
```

The terminal tests drive real PowerShell processes. Screenshots replay captured ConPTY output and the preview command's demo data using Cascadia Mono. To generate comparison sheets and PNGs of every palette on Windows, install Pillow and ImageMagick alongside the terminal test dependencies and run `python ./tools/render_gallery.py --studio`. Results go to `artifacts/previews`.

MIT · [License](LICENSE) · [Acknowledgements](docs/credits.md)
