# ItemStats

A [BepInEx](https://github.com/BepInEx/BepInEx) mod for **R.E.P.O.** that shows what happened to the valuables in every level:
how much was extracted, what broke, what was never found, and who caused the damage.

The player-facing description (features, keys, config, multiplayer) is in [thunderstore/README.md](thunderstore/README.md).

## Screenshots

**Summary after a level**

![Summary after a level](screenshots/after-level.jpg)

**Panel during a level (F8), updated after every extraction**

![Panel during a level](screenshots/during-level.jpg)

**Level start info**

![Level start info](screenshots/level-start.jpg)

## Building

Requirements: a recent .NET SDK, R.E.P.O. installed, and a Thunderstore Mod Manager profile with BepInExPack.

1. Check the paths at the top of `ItemStats.csproj`:
   - `GamePath` – the game folder (default Steam locations are tried),
   - `ProfilePath` – the Mod Manager profile that provides the BepInEx DLLs. The built DLL is also copied there.
2. Build: `dotnet build -c Release`
3. Thunderstore package: `.\build.ps1` → `dist\ItemStats-<version>.zip`

Any path can be overridden on the command line, e.g. `dotnet build -p:GamePath="D:\Games\REPO"`.

## Project layout

| Folder | Contents |
|---|---|
| `src/Tracking` | Per-level tracking of valuables and the finished statistics |
| `src/Patches` | Harmony patches (spawn, grab, damage, extraction, boxes, level end) |
| `src/Network` | Sending the statistics from the host to the clients (Photon events) |
| `src/UI` | IMGUI overlay and translations |
| `thunderstore` | Package manifest, icon, README and changelog |

The statistics are computed only on the host. Clients with the mod receive them over Photon events 176 and 177.

## For mod authors

ItemStats exposes a read-only API in `ItemStats.Api.ItemStatsApi` (`Version = 1`), host side only:

- `IsTracking`, `GetValuables()` returns snapshots (`ValuableInfo`) of all tracked valuables.
- Events: `LevelStarted`, `LevelEnded`, `Found`, `Damaged`, `Extracted`, `Destroyed`.
- Subscriber exceptions are caught and logged. Reference `ItemStats.dll` and add a BepInEx dependency on ItemStats.

## License

[MIT](LICENSE)
