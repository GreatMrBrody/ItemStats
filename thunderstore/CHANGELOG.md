# Changelog

## 1.1.0

- Public read-only API (`ItemStats.Api.ItemStatsApi`) for other mods. No change for players.

## 1.0.0

First public release.

- Summary after every level: valuables in the level, extracted, destroyed, found but not extracted, not found, with counts and $.
- Damage: exact $ lost, broken down by cause (players, monsters, traps, environment).
- Per-player statistics: valuables found, $ extracted, $ lost to damage.
- Level start info (number and total value of valuables) and a live panel during the level (F8), updated after every extraction.
- Explanations of the rows (F7).
- Monster orbs and items carried over from the previous level are shown separately.
- Multiplayer: the host computes the statistics and sends them to every player who has the mod.
- All game languages plus Czech; `Auto` follows the game's language.
