![Downloads](https://img.shields.io/github/downloads/JordanXion/BenchExplorer/total)
# BenchExplorer
Repo: `https://raw.githubusercontent.com/JordanXion/BenchExplorer/main/repo.json`

Explore the four Evercold benchmark zones in the real game client - walk around or noclip.
Requires your own copy of the benchmark.

- Town 1 - Fargarth, Naglfar
- Field 1 - Naglfar, Realmship of Water
- Field 2 - Yggdrasil / Fourth World Tree
- Field 3 - Hringhorni, Realmship of Fire

Each zone also has a `[Debug]` version, loaded from the included dev data in the benchmark files.

Different data is exclusive to each version, so you'll want to check both.

## Notes
The benchmark doesn't include most NPC/enemy data, most appearances are placeholders:
- NPCs appearances are arbitrary retail NPCs
- NPCs in quest layers get quest marker and layer name as title. Actual questgiver is unknown.
- Enemy appearances are arbitrary benchmark enemy models
- Hunt enemies shown as behemoths
- Quest and FATE event objects are shown as mimics.

The "Overlay" section draws the map's areas from its layout data: FATE zones, hunt, gimmick and gathering spawn areas,
quest areas and more

Three "[Showcase]" entries load retail zone 1319 (clear skies, 13:00) and fill an open spot with grids of what the benchmark
ships: its 163 new NPCs (looks and gear from its sheets), its monster models, and its new animations. The animation map
shows one category at a time, picked in the plugin window without a reload: the 60 new job actions (each on the benchmark
character of that job; the player character's look isn't in the data, so its reaper animations play on Hildibrand in the
benchmark player's outfit), the zephyr limit break (only in the zephyr cutscene: its start, loop and end and the bird,
each with its cutscene effect, and the whole of it in turn), the body animations of the benchmark's cutscenes (each on a character of its body type; they move
in the cutscene's space, so some drift off their spot), and 250 more new body animations no retail animation file has (found by
scanning the benchmark's files by content, as its index has no file names), split into abilities & spells, emotes, NPC poses
& idles and other. A browser in the same window plays any of them on a character in front of you, picked from a searchable
list or stepped through with the arrows. The showcase maps need Penumbra: while one is loaded, a temporary mod gives it the
benchmark's body animations and its gear model entries (without them, new gear made for one body type goes missing).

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
- Expect crashes or softlocks (use `/xlrestart` if softlocked).
- It is suggested to restart your game after use.
- Layout type 86 (a new water volume type) will cause issues if not excluded - leave it in "skip layout types" (default)
- Attempting to walk through a zone loading border will softlock your game and require a restart.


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
