# P5R Full Character Names v1.0.0

Displays identified characters' full English names in dialogue speaker nameplates, with existing titles, codenames, and story-dependent speaker labels preserved. The phone IM sender names remain intact so portraits continue to work.

## Installation

1. Install Reloaded-II and add Persona 5 Royal (Steam) to it.
2. Use the GameBanana Reloaded-II 1-Click Install button, or drag the release archive onto Reloaded-II. Enable P5R Full Character Names.
3. Launch through Reloaded-II. The mod reads your installed game archives and prepares the nameplate overrides automatically during startup.

CRI FileSystem V2 Hook is the sole external Reloaded-II mod dependency. Its download metadata is included. No Python, Build-Mod.cmd, Persona Essentials, or Ryo Framework is required by Full Character Names. Ryo Framework is needed separately if you use Voiced Party and NPCs.

If you used an earlier local-generator version, replace its old Full Character Names folder with this release. The mod automatically handles Voiced Party and other supported dialogue mods by patching the effective script, preserving spoken lines and voice triggers.

All script changes are generated on your PC from your existing English Steam assets. No game scripts or voice assets are included. The first bind generates 3,003 vanilla redirects when no other dialogue mod supplies them. This adds a few seconds to startup. If a source cannot be safely processed, the mod preserves that source and logs the failed validation.

## Validation

The managed runtime generated every standalone redirect byte-for-byte against the verified v0.5.1 build using the installed EN.CPK and BASE.CPK. With Voiced Party and NPCs v1.0.0, it produced all 2,075 merged scripts and preserved the remaining 1,461 external paths, for a total of 4,464 bound routes. The same output was verified with an older local baseline present. All source files were preserved.

The v0.5.0 dynamic bind passed live startup tests with and without Voiced Party. Live verification of the new automatic baseline generator remains pending.

## Credits and references

- Reloaded-II: https://github.com/Reloaded-Project/Reloaded-II
- CRI FileSystem V2 Hook: https://github.com/Sewer56/CriFs.V2.Hook.ReloadedII
- Atlus Script Tools: https://github.com/tge-was-taken/Atlus-Script-Tools
