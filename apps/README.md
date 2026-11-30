# AmberIndex editor apps

A minimal standalone token editor built with [Gum](https://github.com/vchelaru/Gum) on KNI (Phase 04). It has its
own solution, `AmberIndex.Editor.slnx`, and its own `Directory.Packages.props`, so the core library's build, tests
and dependency list never see KNI or Gum.

| Project | What it is |
|---|---|
| `AmberIndex.Editor` | Shared UI: the Gum project (`Content/GumProject/GumProject.gumj`), its generated code and `EditorGame` |
| `AmberIndex.Editor.Desktop` | KNI DesktopGL head (Windows, Linux, macOS), scaffolded with `gumcli new -p kni` |
| `AmberIndex.Editor.Web` | KNI BlazorGL head (browser), adapted from Gum's `Samples/KniGumFromFile/KniGumFromFile.BlazorGL` |

## Commands

Run from the repository root. `gumcli` is a local tool pinned in `.config/dotnet-tools.json`.

```bash
dotnet tool restore
dotnet build apps/AmberIndex.Editor.slnx
dotnet run --project apps/AmberIndex.Editor.Desktop/AmberIndex.Editor.Desktop.csproj
dotnet run --project apps/AmberIndex.Editor.Web/AmberIndex.Editor.Web.csproj
dotnet gumcli check apps/AmberIndex.Editor/Content/GumProject/GumProject.gumj --json
```

CI: `.github/workflows/editor.yml` runs `gumcli check`, builds the solution, and publishes the desktop head with
Native AOT on win-x64 and linux-x64, reporting trim and AOT warnings without failing on them yet.

## Generated code is committed

The `*.Generated.cs` files under `AmberIndex.Editor/Screens/` and `AmberIndex.Editor/Components/` (and
`StandardElements.Generated.cs`) are produced by `gumcli codegen` and **committed**, so a clean clone builds with
plain `dotnet build` and no gumcli. After changing the Gum project, regenerate and commit the result:

```bash
dotnet gumcli codegen apps/AmberIndex.Editor/Content/GumProject/GumProject.gumj --prune
dotnet gumcli check apps/AmberIndex.Editor/Content/GumProject/GumProject.gumj
```

Keep the `Gum.KNI` version in `Directory.Packages.props` equal to the gumcli version, since codegen output follows
the Gum version. The non-generated `*.cs` partials next to them are ours to edit.
