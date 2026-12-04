# ItemStats

See what happened to the valuables in every level: how much you extracted, what broke, what you never found, and who is to blame.

## Features

- **Summary after every level.** It shows up in the truck or shop. Every valuable lands in exactly one category:
  - **Extracted** – sold at an extraction point
  - **Destroyed** – broke apart
  - **Found, not extracted** – somebody picked it up, but it was not sold
  - **Not found** – nobody ever picked it up
- **Damage.** The exact $ lost to damage, broken down by cause: players, monsters, traps and the environment.
- **Per-player statistics.** How many valuables each player found, and the $ they extracted and lost to damage.
- **Level start info.** How many valuables the level has and their total value.
- **Live panel during the level** (F8). It is updated after every extraction.
- **Row explanations** (F7) while the panel is open.
- Monster orbs and contents carried over from the previous level are listed separately and do not distort the totals.
- Translated into every language the game supports, plus Czech.

## Screenshots

**Summary after a level**

![Summary after a level](https://raw.githubusercontent.com/GreatMrBrody/ItemStats/main/screenshots/after-level.jpg)

**Panel during a level (F8), updated after every extraction**

![Panel during a level](https://raw.githubusercontent.com/GreatMrBrody/ItemStats/main/screenshots/during-level.jpg)

**Level start info**

![Level start info](https://raw.githubusercontent.com/GreatMrBrody/ItemStats/main/screenshots/level-start.jpg)

## Keys

| Key | Action |
|---|---|
| F8 | Show or hide the panel (level summary, or the current level during play) |
| F7 | Show or hide explanations of the rows (while the panel is open) |
| F9 | Write the current statistics to the log (debug) |

All keys can be changed in the config.

## Multiplayer

**The host must have the mod.** The host tracks everything and sends the statistics to the other players.

- Clients with the mod see the same summary as the host.
- Clients without the mod are not affected.
- If the host does not have the mod, it does nothing for the clients.

## Config

`BepInEx/config/ItemStats.cfg`

| Section | Setting | Default | Meaning |
|---|---|---|---|
| General | Language | Auto | Overlay language; `Auto` follows the game |
| Overlay | ToggleKey | F8 | Show or hide the panel |
| Overlay | ExplainKey | F7 | Show or hide row explanations |
| Overlay | AutoShow | true | Show the summary automatically after a level |
| Overlay | ShowDamageCauses | true | Break the damage down by cause |
| Overlay | ShowPlayers | true | Show the per-player section |
| Overlay | Scale | 1 | Panel size (0.5–2) |
| Overlay | UpdateAfterExtraction | true | Update the panel during the level after every extraction |
| LevelStart | Enabled | true | Show the level start info |
| LevelStart | DurationSeconds | 8 | How long the level start info stays on screen |
| Debug | DumpKey | F9 | Write the statistics to the log |
| Debug | LogEvents | false | Log every tracked event |

## Known limitations

- The $ amounts are exact. **The cause of damage is a best guess**: the game does not record who or what damaged an item,
  so ItemStats works it out from who held or threw the item and what hit it. Chain reactions (a thrown item knocks another
  one off a shelf) can be attributed to the wrong cause.
- Mods that change the value of valuables in unusual ways can make the totals differ from the game's own.
- Some multiplayer cases (players disconnecting, host migration) have not been fully tested yet. Please report problems.

## Source code

[github.com/GreatMrBrody/ItemStats](https://github.com/GreatMrBrody/ItemStats) (MIT license)
