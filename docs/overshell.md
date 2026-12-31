# Native menu for OverShell

Install the PowerShell module first. In the **separate extension ZIP**, run `./Install.ps1 -WhatIf`, then `./Install.ps1`. This copies the extension under your OverShell configuration directory and adds one entry to `settings.jsonc`, preserving comments and making a backup. Use `-ConfigDirectory` for an isolated installation. Close the UI before replacing a loaded extension DLL.

For manual setup, copy the extension DLL and its `.deps.json` to `extensions/overcomplete` below the configuration directory and add this to the existing `extensions` object:

```json
"overcomplete": {
  "enabled": true,
  "assembly": {
    "path": "{configDir}/extensions/overcomplete/OverComplete.OverShell.dll",
    "type": "OverComplete.OverShell.Extension"
  }
}
```

Type `git ch` in PowerShell. The menu opens beside the caret. Scroll the wheel or use the keyboard to navigate. Click a row to insert, then press Enter separately to run the line. Changing focus dismisses the popup. `Set-OverCompleteOption -NativePopup $false` uses the portable renderer. F7 also pauses native requests. To unload the host extension, set `enabled` to `false`. Remove the entry and extension folder to uninstall it.

The extension targets OverShell 0.18's public `IExtension`, `IShell.FocusedTab` and `IShell.Instances` contracts. The PowerShell side reports cursor cells; the extension maps them to the focused `HwndTerminalClass` viewport using the same UI thread and DPI. A nonactivating WPF window renders a bounded list, rich text, vector glyphs and local pixel previews. Missing, inactive or incompatible hosts fall back to terminal rendering. No OverShell fork, repository edit, underlying renderer update or core dependency is required.

The local pipe is scoped to the current Windows user and tab ID. The UI receives display data and image pixels, not arbitrary paths to open or instructions to execute. Mouse replies carry a revision and row index. The editor checks both and the current input buffer before insertion. Live instance names come from the host inventory. Other same-user software runs in the same trust boundary.

## Developing

```powershell
$api = ./tools/host-api.ps1
./build.ps1 -Pack -OverShellDir $api
```

Alternatively point `-OverShellDir` to the directory containing a matching pair of `OverShell.Core.dll` and `OverShell.Config.dll`. Building the WPF extension requires Windows and the .NET 10 SDK. `pwsh -NoProfile -File ./tests/native.ps1 -OverShell ../OverShell` uses a built OverShell checkout and a disposable Win32 desktop to check the real extension and editor together.
