# License and credits

BenchExplorer is a fork of [Hyperborea](https://github.com/kawaii/Hyperborea) that adds loading of FINAL FANTASY XIV benchmark maps.

## License

The project as a whole is distributed under the **GNU Affero General Public License v3.0** (see [LICENSE](LICENSE)),
because it contains code derived from Penumbra, which is AGPL-3.0.

- Code from the original Hyperborea project remains available under its **BSD 3-Clause License**,
  Copyright (c) 2024, Kane Valentine. See [LICENSE-Hyperborea.md](LICENSE-Hyperborea.md).
- `Hyperborea/BenchLoader.cs` is derived from Penumbra and is AGPL-3.0.
- The new benchmark-map code (`Bench.cs`, `BenchLoader.cs`, `Gui/BenchUI.cs`) is AGPL-3.0.

## Credits

- **[Hyperborea](https://github.com/kawaii/Hyperborea)** by kawaii (Kane Valentine) and contributors: zone loading, packet filter,
  noclip and the rest of the plugin this is built on.
- **[Penumbra](https://github.com/xivdev/Penumbra)** by Ottermandias, Nylfae, Adam, Wintermute and contributors:
  the technique and code for making the game load files from disk (`GetResourceSync`/`GetResourceAsync` path replacement,
  the loose-file read in `ReadSqPack`/`ReadFile`), and the handling of the game's RSF check for loose `.mdl`/`.tex`/`.scd` files
  (`RsfService`). Function signatures come from Penumbra.GameData.
- **[FFXIVClientStructs](https://github.com/aers/FFXIVClientStructs)** (MIT, Copyright (c) 2021-2023 aers): structure layouts and signatures.
- **[ECommons](https://github.com/NightmareXIV/ECommons)** and **[Lumina](https://github.com/NotAdam/Lumina)**: libraries used by the plugin.
