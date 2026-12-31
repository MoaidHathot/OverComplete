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

## Browsing suggestions on `main`

`Set-OverCompleteTheme Midnight -Style Clean` gives the popup grouped rows with vector icons and inline summaries. Try `make ` in a directory with a documented [Makefile](specs.md#makefile-targets), or `npm run ` in a JavaScript project.

![Native Clean layout with seven Makefile tasks in three sections](native-clean.png)

For `dotnet run --project src`, the list keeps the end of each filename visible. The selected path wraps alongside project information. Press **F1** to expand the details. The wheel, arrows and page keys scroll the inspector; **Esc** returns to the selection. **Tab** inserts the full value in either view.

![OverShell listing projects with a shared path prefix](native.png)

The extension targets OverShell 0.18's public `IExtension`, `IShell.FocusedTab` and `IShell.Instances` contracts. The PowerShell side reports cursor cells; the extension maps them to the focused `HwndTerminalClass` viewport using the same UI thread and DPI. A nonactivating WPF window renders a bounded list, rich text, vector glyphs and local pixel previews. Missing, inactive or incompatible hosts fall back to terminal rendering. No OverShell fork, repository edit, underlying renderer update or core dependency is required.

The local pipe is scoped to the current Windows user and tab ID. The UI receives display data and image pixels, not arbitrary paths to open or instructions to execute. While the popup draws a frame, the editor keeps just the latest pending update. The window reuses its row controls and keeps the details width fixed even for overflowing text. Mouse replies carry a revision and row index. The editor checks both and the current input buffer before insertion. Live instance names come from the host inventory. Other same-user software runs in the same trust boundary.

## Developing

For the menu updates above, build both parts from the same checkout. Close the running OverShell UI before installing the new DLL. From the repo root in a separate PowerShell window:

```powershell
$api = ./tools/host-api.ps1
./build.ps1 -Pack -OverShellDir $api
./artifacts/OverComplete.OverShell/Install.ps1
```

Reopen OverShell and import `./artifacts/OverComplete/OverComplete.psd1` from the checkout in a fresh session. If your profile imports an older build, update its import path first.

Alternatively point `-OverShellDir` to the directory containing a matching pair of `OverShell.Core.dll` and `OverShell.Config.dll`. Building the WPF extension requires Windows and the .NET 10 SDK. `pwsh -NoProfile -File ./tests/native.ps1 -OverShell ../OverShell` uses a built OverShell checkout and a disposable Win32 desktop to check the real extension and editor together.
