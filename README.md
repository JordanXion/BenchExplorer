![Downloads](https://img.shields.io/github/downloads/JordanXion/BenchExplorer/total)
# BenchExplorer
Repo: `https://raw.githubusercontent.com/JordanXion/BenchExplorer/main/repo.json`

Explore the four Evercold benchmark zones in the real game client - walk around or noclip.
Requires your own copy of the benchmark.

- Town 1 - Fargarth, Naglfar
- Field 1 - Naglfar, Realmship of Water
- Field 2 - Yggdrasil / Fourth World Tree
- Field 3 - Hringhorni, Realmship of Fire

Each zone also has a `[Debug]` version, loaded from the older development data the benchmark ships alongside
the real data. These are earlier builds of the same zones: different lighting and textures, block-outs, missing buildings,
and mob placements that the normal data no longer has.

The benchmark doesn't include NPC or enemy data, so everything you see stands in for it, in its real position:

- NPCs are shown as arbitrary characters, a different appearance for each NPC on a map, named after their ID (`NPC 1060913`).
- NPCs in quest layers get a quest marker and the quest layer name as title (`<Quest EveRmc105>`). Which NPC actually gives
  that quest is unknown.
- On the debug maps, mobs are shown as monsters, one per mob type, named `Enemy 20177` or `FATE Enemy 20687`. They use the
  monster models the benchmark ships, 19 of them new to retail; which monster each mob really is isn't in the data.
  Their hunt spawn areas each show a behemoth (`Hunt Mob 12846460`).
- Quest and FATE event objects are shown as targetable mimics (`EventObject 2015723`).

These can be toggled under "NPCs and mobs".

The "Overlay" section draws the map's areas from its layout data: FATE zones, hunt, gimmick and gathering spawn areas,
quest areas and more, each type toggleable.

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
