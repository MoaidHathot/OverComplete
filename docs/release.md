## OverComplete 1.0 preview 1

PowerShell 7.4+ · PSReadLine 2.2+ · Windows

Download **OverComplete-1.0.0-preview1.zip**, extract it, and run this in a fresh `pwsh` from the extraction directory:

```powershell
Import-Module ./OverComplete/OverComplete.psd1
Initialize-OverComplete
```

Try `git ch`, `dotnet build -c ` or `dnx OverShell -- --up`. Use **Ctrl+Space** for explicit suggestions, **Tab** to insert, **F7** to pause or resume. Run `Show-OverCompleteTheme` to explore all 24 palettes.

The optional **OverComplete.OverShell** ZIP adds a nonactivating graphical popup to OverShell 0.18. Extract it separately and run its `Install.ps1` after reviewing `-WhatIf`. The `.nupkg` contains the same PowerShell module as the first ZIP.

[Setup and providers](https://github.com/MoaidHathot/OverComplete/blob/main/docs/providers.md) · [Native menu](https://github.com/MoaidHathot/OverComplete/blob/main/docs/overshell.md) · [Gallery and videos](https://moaidhathot.github.io/OverComplete/)

Preview limits: single-line editing in Windows and Emacs modes, prediction only in Vi and supported screen reader modes. High-resolution Sixel graphics require a compatible terminal. Custom script and .NET providers run on explicit requests; review tools before generating definitions from help.
