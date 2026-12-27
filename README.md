# P5R Full Character Names v1.0.0

Displays identified characters' full English names in dialogue speaker nameplates, with existing titles, codenames, and story-dependent speaker labels preserved. The phone IM sender names remain intact so portraits continue to work.

## Installation

1. Install Reloaded-II and add Persona 5 Royal (Steam) to it.
2. Use the GameBanana Reloaded-II 1-Click Install button, or drag the release archive onto Reloaded-II. Enable P5R Full Character Names.
3. Launch through Reloaded-II. The mod reads your installed game archives and prepares the nameplate overrides automatically during startup.

CRI FileSystem V2 Hook is the sole external Reloaded-II mod dependency. Its download metadata is included.

All script changes are generated on your PC from your existing English Steam assets. No game scripts or voice assets are included. The first bind generates 3,003 vanilla redirects when no other dialogue mod supplies them. This adds a few seconds to startup. If a source cannot be safely processed, the mod preserves that source and logs the failed validation.

## Validation

In-game testing confirmed that v1.0.0 generates nameplate overrides at launch and displays full character names in dialogue.

Using EN.CPK and BASE.CPK, the automatic generator reproduced all 3,003 standalone overrides from v0.5.1 byte for byte.

In a compatibility test with Voiced Party and NPCs v1.0.0, the mod handled 4,464 file paths:

- 2,075 scripts combined full character names with Voiced Party's changes.
- 928 files matched the standalone Full Character Names output byte for byte.
- 1,461 files supplied by Voiced Party passed through unchanged.

The test produced the same results with files from an older local build present. All original files were preserved.

## Credits and references

- Reloaded-II: https://github.com/Reloaded-Project/Reloaded-II
- CRI FileSystem V2 Hook: https://github.com/Sewer56/CriFs.V2.Hook.ReloadedII
- Atlus Script Tools: https://github.com/tge-was-taken/Atlus-Script-Tools
