# Completion definitions

The simplest starting point is `New-OverCompleteSpec gh`. The command resolves an application on PATH and invokes `gh --help`. Pick a different help convention with `-HelpFlag '-h'`, `'-?'` or `'/?'`. `-Depth 1` or `-Depth 2` follows discovered subcommands, up to 32 invocations total with a five-second deadline per invocation and a 45-second overall budget. CLI help is unstructured: review the result and add missing arguments or examples.

For a CLI launched through a wrapper, supply text and the package name:

```powershell
New-OverCompleteSpec My.Tool -HelpText (Get-Content ./help.txt -Raw)
Get-OverCompletion 'dnx My.Tool -- --'
```

`dnx`, `dotnet dnx` and `dotnet tool exec` switch to the package's spec after a standalone `--`. `My.Tool@1.2.3` resolves to `My.Tool`. Lookup never downloads or launches the package.

## Editing

```powershell
$dir = (Get-OverCompleteStatus).SpecDirectory
Get-ChildItem $dir
Update-OverCompleteCatalog          # reload after editing or removing files
```

The directory is `$env:OVERCOMPLETE_HOME/specs` if set, otherwise `$env:XDG_CONFIG_HOME/overcomplete/specs` or `$HOME/.config/overcomplete/specs`. Set the environment variable before importing the module. Shipped specs load first. A local file can add commands or override descriptions without losing dynamic values supplied by a built-in spec. Generating or importing over an existing local file requires `-Force`.

Here is a complete `orbit.json`:

```json
{
  "name": "orbit",
  "about": "Manage local workspaces",
  "commands": {
    "open, o": {
      "about": "Open a workspace",
      "example": "orbit open . --layout focus",
      "image": "workspace.png",
      "args": [{ "name": "workspace", "values": "folders" }],
      "options": {
        "--layout, -l": {
          "about": "Choose the initial view",
          "args": [{ "name": "layout", "choices": ["focus", { "name": "split", "about": "Two panes" }] }]
        },
        "--preview": { "about": "Preview without opening" }
      }
    }
  },
  "options": { "--help, -h": { "about": "Show usage", "inherited": true } }
}
```

`Import-OverCompleteSpec ./orbit.json` installs the JSON. To add artwork, put `workspace.png` beside the **installed** JSON file. Images are optional; local basenames only, at most 8 MiB and 12 million pixels each. Use `Get-OverCompletion 'orbit open --layout '` to check the values.

## Supported fields

- `commands` and `options` map comma-separated aliases to nested objects. `about`, `example`, `image`, `priority`, `hidden` and `danger` customize the rows. A dangerous entry is highlighted for review and omitted from automatic whole-line predictions.
- Options can have `args`, `equals` (`--flag=`), `repeat` or `inherited`. A used option and all its aliases are hidden unless repeatable. `args` is ordered; `many` repeats the final positional argument.
- An argument can define `choices` and one or more named `values`. For example, `"values": ["branches", "tags"]`. These are built-in providers, not shell snippets.

| Provider | Data |
|---|---|
| `files`, `files:*.json`, `folders` | Local path entries; excludes reparse points |
| `projects` | .NET projects and solutions; bounded search skipping common build folders |
| `tools`, `packages` | .NET tool manifests, NuGet cache and `Tool@version` candidates |
| `branches`, `remotes`, `tags` | Git references, including `git -C` directory selection |
| `scripts`, `dependencies` | Contents of the nearest `package.json` |
| `instances`, `tabs` | OverShell workspace names and accessible terminal targets. `instances` falls back to the local CLI. |
| `containers` | Running containers on explicit request |

`Import-OverCompleteSpec -Figxit gh` reads the [generated definition](https://github.com/en3sis/figxit-specs/tree/main/tools/gh) at the revision pinned in the bundled index. OverComplete reads static data, ignoring executable generators and TypeScript. Platform-specific CLI options can differ. For an unknown CLI, `Enable-OverComplete -Carapace` permits an explicit Ctrl+Space query to a locally installed `carapace` binary.

`Import-OverCompleteSpec ./command.json` also recognizes Fig JSON (`subcommands`, `options`, static `suggestions` and file templates) and Carapace JSON (`commands`, `flags` and `persistentflags`). Select `-Format Fig`, `-Format Carapace` or `-Format OverComplete` to disambiguate. Convert YAML or TypeScript to data-only JSON before importing. See [setup and providers](providers.md) for workspace definitions and code providers.
