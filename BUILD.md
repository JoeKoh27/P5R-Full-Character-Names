# Building P5R Full Character Names v1.0.0

The C# files and JSON inputs come from the v1.0.0 player archive. The build script is a portable version of the original Roslyn compiler invocation. It uses checked arithmetic and optimizations. No game installation is needed to compile.

## Windows build

1. Install the x64 [.NET 9 runtime](https://dotnet.microsoft.com/en-us/download/dotnet/9.0). Install [Reloaded-II](https://github.com/Reloaded-Project/Reloaded-II) with [CRI FileSystem V2 Hook](https://github.com/Sewer56/CriFs.V2.Hook.ReloadedII) v2.6.1.
2. Download the NuGet packages [Microsoft.Net.Compilers.Toolset 4.14.0](https://www.nuget.org/api/v2/package/Microsoft.Net.Compilers.Toolset/4.14.0) and [Microsoft.NETCore.App.Ref 9.0.0](https://www.nuget.org/api/v2/package/Microsoft.NETCore.App.Ref/9.0.0). Extract each as a ZIP into its own folder. The example uses `.tools\compiler` and `.tools\ref` inside the repository.
3. Run this from the repository root in PowerShell, substituting your Reloaded-II installation path.

```powershell
.\build.ps1 -ReloadedRoot 'C:\Reloaded-II' -CompilerPackage '.\.tools\compiler' -ReferencePackage '.\.tools\ref'
```

The output is `build\p5r.joe.fullnames`. The build reads Reloaded.Mod.Interfaces (assembly 2.5.0.0) from the x64 loader and CriFs.V2.Hook.Interfaces and CriFsV2Lib.Definitions (both assembly 1.1.0.0) from the hook. The loader provides these at runtime. Keep the DLL and all four JSON files together.

## Reviewing the release

- `Source/Mod.cs` registers the CRI bind callback and handles file overrides from other mods.
- `Source/GameBaseline.cs` reads the player's local game archives using the hook's extraction library.
- `Source/SpeakerPatcher.cs` applies the name rules, skips IM scripts, and validates the patched formats.
- `name_map.json` and `context_map.json` contain the general and path-specific replacements. `baseline_paths.json` lists virtual game paths. These files can reveal story details.

SHA-256 of the original v1.0.0 files for download verification:

```text
DC63817686EDF2F96940FBC6A7A6D2964AF729AB38B8F4EEF1088F68CB38F61D  p5r-full-names-1_0_0.7z
E7A1A0EF6C5BBD20D99D069816F39ED760FFF97154FA3D6FDBA0FC45BEA3375F  FullNames.Dynamic.dll
```

The original compiler invocation did not request deterministic output. A rebuild can have a different PE timestamp and module ID. The hashes above identify the published files.

## Tooling and attribution

JoeKoh27 specified the nameplate rules and compatibility requirements, tested startup with and without Voiced Party, and reported the IM portrait regression. [OpenAI Codex](https://openai.com/codex/) and [ChatGPT](https://chatgpt.com/) generated the mod implementation and assisted with debugging, mapping, verification and packaging. [Faz's video description](https://www.youtube.com/watch?v=L-Xpwb8w8qY) explains the IM name lookup and fallback icon. See the README for framework and format references.
