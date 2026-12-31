# Discover tools and extend OverComplete

## One-time setup

```powershell
Initialize-OverComplete                        # interactive picker
Find-OverCompleteTool git,gh,rg -NoHistory     # inventory only
Initialize-OverComplete gh,rg -WhatIf          # dry run
Initialize-OverComplete gh,rg -Accept          # download or connect; no help runs
Initialize-OverComplete mytool -Accept -Generate -Offline
Update-OverCompleteSpec -List                  # see which definitions need attention
Update-OverCompleteSpec                        # select refreshes
```

**Type** to filter, **↑↓** to move, **Space** to toggle a tool and **Ctrl+A** to toggle matching downloads and connections. **Esc** cancels, **Enter** applies the selection. Up to twelve frequently used downloads are preselected. No unattended generation happens without both `-Generate` and explicit command names.

| Source | Behavior |
|---|---|
| Bundled / Local | Ready to use. Local definitions overlay the built-ins. |
| Figxit | Download an individual definition at the bundled revision. Each request reveals the selected tool name to GitHub. |
| Carapace | The picker uses `carapace --list` if installed. Connect enables the selected tools' `carapace … export` fallback on explicit requests. |
| Help | Run the selected application with its help flag and parse its output. This is a heuristic; review the resulting JSON. |

`-Offline` skips downloads and Carapace discovery. `-NoHistory` skips ranking the setup list by up to 3,000 in-memory PSReadLine history entries. The picker never sends history to the registry. Per-tool receipts under the configuration root store the source, executable path, size and timestamp, registry revision, generation options and the spec file's SHA-256. Changed executables or a new pinned index can trigger refresh suggestions. Files edited locally are marked **Edited** and excluded from refresh. Use `New-OverCompleteSpec -Force` or `Import-OverCompleteSpec -Force` to replace one deliberately.

## Options and aliases

```powershell
Get-OverCompleteOption
Set-OverCompleteOption -Delay 80 -Manual docker -Disabled ssh
Set-OverCompleteOption -Aliases @{ gco = 'git checkout'; k = 'kubectl' }
Set-OverCompleteOption -AutoOpen $false -SessionOnly
Set-OverCompleteOption -Manual @() -Disabled @() -Aliases @{} -Delay 0
```

Each named option replaces that setting. Delay is in milliseconds (0–1500); input interrupts the delay. Manual tools require Ctrl+Space. Disabled tools are excluded from OverComplete requests. `-HistoryRanking $false` disables the command/flag boosts from PowerShell history. `-NativePopup $false` uses the terminal renderer even inside OverShell. `-Bridge` lists Carapace tools. Settings persist to `options.json` alongside `appearance.json` unless `-SessionOnly` is used. Set `OVERCOMPLETE_HOME` before import to choose a configuration directory.

OverComplete snapshots PowerShell aliases on enable and catalog reload. After defining a new alias, run `Update-OverCompleteCatalog`. The `Aliases` option teaches the engine how to expand wrappers for lookup; it doesn't create shell commands. Expansion is bounded and never evaluates the input. Common launch forms include `dnx`, `dotnet tool exec`, `npx`, `npm exec`, `pnpm dlx`, `bunx`, `uvx`, `uv tool run`, `pipx run`, `env` and `sudo`.

## PowerShell providers

```powershell
Register-OverCompleteProvider visit {
    param($context)
    if ($context.Arguments -contains '--region') {
        @{ Value='West Coast'; Description='California and Oregon'; Kind='Value'; Group='Regions' }
        'North'
    }
}
Get-OverCompletion 'visit --region We'
Unregister-OverCompleteProvider visit
```

Ctrl+Space runs a provider once in the current runspace, then filters its results. A string, an object with `Value` and optional `Description`, `Kind`, `Example`, `Group`, or an `OverComplete.Suggestion` works. `Group` sets a heading in the Clean layout. Return a **literal value**, not a quoted expression. The editor quotes it for PowerShell and rejects control characters. A provider receives `Command`, preceding `Arguments`, `Prefix`, `Directory` and UTF-16 `Cursor`. Keep callbacks fast: they are synchronous and run with your permissions. `-Force` replaces an existing provider. Registration lasts until removal or module unload. Automatic predictions do not execute these callbacks. `Get-OverCompletion -Native` also requests PowerShell's normal completion engine, including registered argument completers.

## .NET SDK

Build [the example](https://github.com/MoaidHathot/OverComplete/tree/main/examples) from a checkout after `./build.ps1`:

```powershell
dotnet build ./examples/Provider.csproj -c Release
Import-Module ./artifacts/OverComplete/OverComplete.psd1
Add-Type -Path ./examples/bin/Release/net8.0/Provider.dll
Register-OverCompleteProvider visit ([RegionProvider]::new())
Get-OverCompletion 'visit --region w'
```

Target .NET 8, reference the module's `lib/OverComplete.dll` without copying it and implement `ICompletionProvider.Complete(ProviderContext)` returning `IEnumerable<Suggestion>`. The first 512 emitted values are considered; at most 256 are displayed.

```csharp
yield return new Suggestion("dev", "Start the stack", CompletionKind.Script) { Group = "Development" };
```

## Project-specific definitions

Put reviewed [JSON specs](specs.md) in `.overcomplete/specs/` under the project root. From that root:

```powershell
Grant-OverCompleteProject . -WhatIf
Grant-OverCompleteProject .
(Get-OverCompleteStatus).TrustedProjects
Revoke-OverCompleteProject .
```

Only an explicit grant installs a local snapshot. It applies within the directory and its descendants; the nearest approved project wins. Editing or checking out another version does not change the snapshot until you grant it again. No project scripts or executable provider definitions are loaded. To share a theme, use `Export-OverCompleteTheme ./Palette.json` separately.
