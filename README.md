# OverComplete

**Find the next argument without leaving your PowerShell prompt.** Type `git ch`, `npm run ` or `dnx OverShell -- --up` to see matching commands, live values, flags, and examples. Use the arrow keys to explore, Tab to insert, or **F7 to switch it off**.

![Clean layout in PowerShell: Makefile targets grouped under Development, Tests and Release](docs/clean.png)

**[Download preview](https://github.com/MoaidHathot/OverComplete/releases/tag/v1.0.0-preview1)** · [Watch it work](https://moaidhathot.github.io/OverComplete/#demo) · [Try the theme gallery](https://moaidhathot.github.io/OverComplete/#themes) · [Setup and providers](docs/providers.md) · [OverShell extension](docs/overshell.md)

OverComplete is a PowerShell module with a .NET engine. It draws directly in the terminal with VT colors and Unicode. There is no background service, account, or required terminal extension. Tested on Windows with PowerShell 7.6 and interactive PSReadLine 2.2.0 and 2.4.5 via ConPTY.

## Try it

**On `main`:** The Clean layout, F1 inspector, Makefile targets and updated OverShell popup are newer than the preview 1 ZIP. From a source checkout, run `./build.ps1` and, in a fresh `pwsh`, try:

```powershell
Import-Module ./artifacts/OverComplete/OverComplete.psd1
Show-OverCompleteTheme Midnight -Style Clean -Sample Make -Preview
Set-OverCompleteTheme Midnight -Style Clean -SessionOnly
```

Omit `-SessionOnly` to save your choice. For the floating popup, [build and install the matching extension](docs/overshell.md#developing).

### Released preview

Use **PowerShell 7.4+** (`pwsh`), PSReadLine 2.2+ and a true-color terminal such as Windows Terminal or OverShell. Extract the [module ZIP](https://github.com/MoaidHathot/OverComplete/releases/download/v1.0.0-preview1/OverComplete-1.0.0-preview1.zip). In a fresh PowerShell session, from the directory containing the extracted `OverComplete` folder:

```powershell
Import-Module ./OverComplete/OverComplete.psd1
Initialize-OverComplete
Show-OverCompleteTheme
```

Setup is optional. It matches installed tools to a pinned index of over 900 Figxit definitions, bundled providers and local Carapace completions. Type to filter, Space to select, Enter to configure. Only select **Generate** for tools whose help command you trust. `Initialize-OverComplete -List -NoHistory` inspects coverage without changing anything.

No SDK is needed for the ZIP. To load on every startup, put just the `Import-Module` line with an **absolute path** at the end of `$PROFILE`, after configuring PSReadLine. For an update, close sessions using the old binary and replace the extracted folder. To uninstall, remove the import and delete that folder.

## At the prompt

Try these at the prompt. The space at the end matters:

| Type | Explore |
|---|---|
| `git ch` | Checkout, cherry-pick and other matches |
| `git switch ` | Local and remote branches in this repository |
| `npm run ` | Scripts from the nearest `package.json` |
| `make ` | Local Makefile targets, `##` help and `##@` sections |
| `dotnet build -c ` | Configuration values |
| `dotnet run --project src` | Project paths, frameworks, SDK and reference counts |
| `dnx ` or `dnx OverShell@` | Tools from a local manifest and NuGet cache, or cached versions |
| `dnx OverShell -- --instance ` | `main` and live workspace names from the extension or the local CLI |
| `overshell wait ` | Other accessible terminals in this workspace, with the extension |
| `npm exec -- git sw` | Git's own suggestions through nested commands |
| `Get-ChildItem -Fil` then **Ctrl+Space** | PowerShell's native parameter completions |

![OverComplete showing upgrade options after the DNX separator](docs/menu.png)

Long paths keep the filename visible in the list. The details pane wraps the selected path and shows local information such as the project's target frameworks or a directory's Git branch, entry count and contents. Press **F1** to read a long entry at full menu width, even in a small split.

## A native popup in OverShell

![The OverShell popup showing distinct project filenames, a wrapped path and .NET metadata](docs/native.png)

The [optional OverShell extension](docs/overshell.md) adds a floating, mouse-enabled popup beside the caret. Click to insert, scroll to browse, and keep typing in the terminal. Install it separately with the extension ZIP's `Install.ps1`. The PowerShell module automatically uses the terminal renderer when the extension is unavailable.

## Controls

| Key | Behavior |
|---|---|
| **F7** | Pause or resume in this session, including from an open menu. |
| **Ctrl+Space** | Request suggestions explicitly, including in the middle of a line. |
| **↑ / ↓**, **PgUp / PgDn** | Browse suggestions. Typing filters the list. |
| **F1** | Inspect the selected entry. Arrows and page keys scroll the details. F1 or Esc returns to the same selection. |
| **Tab** | Insert the selection and continue to the next argument when applicable. |
| **Enter** | After navigating, in the inspector, or in a manually opened menu, insert only. In an automatic list with no navigation, submit the line exactly as typed. |
| **Esc** | Return from details, or dismiss the list and keep the edit. |

Space, `-` and `@` open the menu for recognized commands. Outside the menu, Tab keeps its normal PSReadLine behavior. Whole-line predictions can appear alongside history when plugin prediction is enabled. Existing custom bindings take precedence.

**Pause really detaches.** F7 unregisters the predictor, cancels the session, removes the trigger and menu bindings and restores PSReadLine's previous completion shortcuts. Only the PSReadLine resume binding remains. No polling or keyboard hook is active. Settings are retained for resume; a new shell starts fresh.

```powershell
Get-OverCompleteStatus             # active keys, predictor, specs and diagnostics
Set-OverCompleteOption -Delay 80 -Manual docker -Disabled ssh
Get-OverCompleteOption             # persisted behavior and completion aliases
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

Mix **Luxe**, **Neon**, **Minimal**, **Compact** or **Clean** with any palette. [Import a Windows Terminal scheme or design a theme](docs/appearance.md). Changing colors while paused keeps the session paused. If F7 is already assigned, select a free key with `-ToggleKey`.

Live menus show an image only when it belongs to the selection: a local image, NuGet package icon or an image attached to that entry in a spec. The illustrated landscapes are for Theme Studio and gallery previews. Wide terminal menus use true-color half blocks by default. Use `Enable-OverComplete -Sixel` for higher resolution in supported terminals or `-NoMedia` for text. Folder and project information works in text mode too.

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

Eight curated starter definitions ship in [specs](specs). Generated or imported files overlay those definitions and reload immediately. `Update-OverCompleteSpec -List` shows refresh candidates. Read the [spec guide](docs/specs.md) and [provider SDK](docs/providers.md) to add PowerShell, compiled .NET, or project-specific completions.

## Behavior and compatibility

- OverComplete uses PowerShell's parser, PSReadLine's editor and a bounded session cache. Accepted items get a ranking boost for that command and directory. With history ranking enabled, known commands and flags from the current session also receive a boost. OverComplete does not save command lines. Package discovery reads local metadata, not package feeds.
- Dynamic sources include local `git for-each-ref` and `overshell --instances`. Explicit requests may invoke native PowerShell completers, `docker ps`, or optional Carapace. These tools may use their own configured services. Imported JSON cannot specify arbitrary programs to run.
- The rich menu supports single-line ConsoleHost editing in Windows or Emacs mode. Its version-checked bridge uses PSReadLine internals for queued input and scroll accounting. Unsupported editor versions fall back to the predictor. Vi and screen-reader modes use the predictor only. `Get-OverCompleteStatus` reports conflicts and fallback reasons.
- After rebuilding the binary, start a fresh `pwsh` process to load the new version.

## Build and verify

Use .NET SDK 8+ for the module and .NET SDK 10 on Windows for the optional WPF extension. Packaging requires `Compress-PSResource` from Microsoft.PowerShell.PSResourceGet. [Build and release details](docs/maintainers.md).

```powershell
./build.ps1 -Pack
dotnet build examples/Provider.csproj -c Release
dotnet test ./tests/OverComplete.Tests/OverComplete.Tests.csproj
pwsh -NoProfile -NonInteractive -File ./tests/module.ps1
pwsh -NoProfile -NonInteractive -File ./tests/package.ps1
pwsh -NoProfile -NonInteractive -File ./tools/benchmark.ps1

# Windows ConPTY tests in an isolated Python 3.12 environment
python -m pip install pywinpty==3.0.2 pyte==0.8.2
python ./tests/terminal.py
python ./tests/terminal.py --inbox
```

The terminal tests drive real PowerShell processes. Screenshots replay captured ConPTY output and the preview command's demo data using Cascadia Mono. To capture the menus, studio and palette comparison sheets on Windows, install Pillow and ImageMagick alongside the terminal test dependencies and run `python ./tools/render_gallery.py --menus --studio`. Results go to `artifacts/previews`.

MIT · [License](LICENSE) · [Acknowledgements](docs/credits.md)
