# Megabonk mods

BepInEx (IL2CPP) mods for Megabonk.

- **BonkDuel** — 1v1 duel: same map and seed for both players, synchronized start, kill race
  (whoever dies locks their kills; the survivor wins by beating that number), duel window in the game's own UI,
  score panel, win/loss stats. Some items (Echo Shard, Shattered Wisdom, Time Bracelet, XP Tome) are banished in duels,
  and leaderboard upload is switched off.
- **ModToggle** — "MODS" tab in the game settings to switch mods on/off.
- **BonkUpdater** — on every game start downloads newer versions of these mods from this repository
  (`manifest.json` lists every file with its SHA-256; files are checked before they are installed).

## Install

1. Install [BepInExPack IL2CPP](https://thunderstore.io/c/megabonk/p/BepInEx/BepInExPack_IL2CPP/) into the game folder.
2. Copy the `BepInEx/plugins` folder of this repository into the game folder.
3. Start the game through Steam. From then on BonkUpdater keeps the mods up to date.

## Publishing a new version

```powershell
.\publish.ps1 "what changed"
```

Builds the three mods, writes `manifest.json`, installs them locally and pushes.
