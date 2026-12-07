![Downloads](https://img.shields.io/github/downloads/JordanXion/BenchExplorer/total)
# BenchExplorer
Repo: `https://raw.githubusercontent.com/JordanXion/BenchExplorer/main/repo.json`

Explore the four Evercold benchmark zones in the real game client - walk around or noclip.
Requires your own copy of the benchmark.

- Town 1 - Fargarth, Naglfar
- Field 1 - Naglfar, Realmship of Water
- Field 2 - Yggdrasil / Fourth World Tree
- Field 3 - Hringhorni, Realmship of Fire

As most NPC data is not included in the benchmark, all NPCs you see are placeholders in their known positions.

Based on Hyperborea.

## Usage
1. Visit an inn room
2. Open the plugin interface with `/benchexplorer`
3. Input the path to your evercold benchmark folder
4. Check `Enable BenchExplorer`
5. Choose a zone
6. Click Load

## Download & Install

1. Open the Dalamud Settings menu, this can be done through the button at the bottom of the plugin installer or by typing `/xlsettings` in the chat.
2. Under Custom Plugin Repositories (in the Experimental tab), enter `https://raw.githubusercontent.com/JordanXion/BenchExplorer/main/repo.json` into one of the empty input fields.
3. Click the `+` button.
4. Save and close the settings menu.
5. Search for `BenchExplorer` in the `All Plugins` section of the Plugin Installer.

## Warnings

- It is suggested to restart your game after use
- Layout type 86 (a new water volume type) will cause issues if not excluded - leave it in "skip layout types" (default)
- Attempting to walk through a zone loading border (i.e. the string of blue orbs seen in city states that take you from one zone to the next) will softlock your game and require a restart.


## Credits

- [Hyperborea](https://github.com/kawaii/Hyperborea) by kawaii (Kane Valentine) and contributors: this plugin is a fork of it.
  Zone loading, the packet filter, noclip and the rest of the base plugin are theirs.
- [Penumbra](https://github.com/xivdev/Penumbra) by Ottermandias, Nylfae, Adam, Wintermute and contributors: the code for
  loading game files from disk is derived from theirs.
- [FFXIVClientStructs](https://github.com/aers/FFXIVClientStructs), [ECommons](https://github.com/NightmareXIV/ECommons)
  and [Lumina](https://github.com/NotAdam/Lumina).

Full details are in [NOTICE.md](NOTICE.md).

## License

GNU AGPL v3.0 (see [LICENSE](LICENSE)), because this fork includes code derived from Penumbra.
The original Hyperborea code is also available under the BSD 3-Clause License (see [LICENSE-Hyperborea.md](LICENSE-Hyperborea.md)).
