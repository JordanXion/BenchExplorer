// SPDX-License-Identifier: AGPL-3.0-or-later
// See NOTICE.md.

using ECommons.GameHelpers;
using FFXIVClientStructs.FFXIV.Client.Graphics.Environment;
using Lumina.Data;
using Lumina.Excel.Sheets;
using System.IO;
using System.Text.RegularExpressions;

namespace Hyperborea;

/// <summary>
/// Loads benchmark maps into the retail client.
/// While a map is loaded, any file the game asks for that retail doesn't have is read from the benchmark's sqpack,
/// unpacked to a cache folder and handed to the game by <see cref="BenchLoader"/>; the donor zone's .lvb is swapped
/// for the benchmark map's. Outside that, nothing is changed.
/// </summary>
public static unsafe class Bench
{
    /// <summary>The benchmark maps. Rename freely.</summary>
    public static readonly BenchScene[] Scenes =
    [
        new("Town 1 - Fargarth, Naglfar", "bg/ex6/01_vsl_v7/twn/v7t1/level/v7t1.lvb", new(0, 21, -10)),
        new("Field 1 - Naglfar, Realmship of Water", "bg/ex6/01_vsl_v7/fld/v7f1/level/v7f1.lvb", new(15, 6, 397)),
        new("Field 2 - Yggdrasil / Fourth World Tree", "bg/ex6/02_qts_q7/fld/q7f2/level/q7f2.lvb", new(217, 104, -55)),
        new("Field 3 - Hringhorni, Realmship of Fire", "bg/ex6/01_vsl_v7/fld/v7f3/level/v7f3.lvb", new(-772, 161, -277)),
        // The benchmark also ships older development packs for ex6 (020601/020602.win32.d.index2/.dat0, dated 2026-10-01).
        // These load the same maps from those packs, falling back to the normal packs for anything they don't contain.
        new("[Debug] Town 1 - Fargarth, Naglfar", "bg/ex6/01_vsl_v7/twn/v7t1/level/v7t1.lvb", new(0, 21, -10), true),
        new("[Debug] Field 1 - Naglfar, Realmship of Water", "bg/ex6/01_vsl_v7/fld/v7f1/level/v7f1.lvb", new(15, 6, 397), true),
        new("[Debug] Field 2 - Yggdrasil / Fourth World Tree", "bg/ex6/02_qts_q7/fld/q7f2/level/q7f2.lvb", new(217, 104, -55), true),
        new("[Debug] Field 3 - Hringhorni, Realmship of Fire", "bg/ex6/01_vsl_v7/fld/v7f3/level/v7f3.lvb", new(-772, 161, -277), true),
        // Grids of the benchmark's NPCs, monsters and new animations, in a retail zone (see Showcase).
        new("[Showcase] NPCs", null, Showcase.PlayerSpawn, showcase: ShowcaseKind.Npcs),
        new("[Showcase] Monsters", null, Showcase.PlayerSpawn, showcase: ShowcaseKind.Monsters),
        new("[Showcase] Animations", null, Showcase.PlayerSpawn, showcase: ShowcaseKind.Animations),
    ];

    /// <summary>Retail EObj with no model, no script and Invisibility 7.</summary>
    const uint PlaceholderEObj = 2000000;

    public static bool Active { get; private set; }
    public static string Status = "";
    static string benchIndexDir;
    /// <summary>Whether files are read from the debug (.d) packs first. Set by <see cref="Load"/>.</summary>
    static bool debugPacks;
    static readonly Dictionary<string, Dictionary<uint, (string Dat, long Offset)>> benchIndexes = [];
    static readonly object benchLock = new();
    static HashSet<int> skipTypes = [];
    static long clearRedirectsAt;
    static byte? weatherBeforeLoad;

    // Separate cache per pack set: the game identifies redirected files by their disk path, so the two versions never mix.
    public static string CacheDir => Path.Combine(Svc.PluginInterface.GetPluginConfigDirectory(), debugPacks ? "bench-cache-debug" : "bench-cache");

    public static string SqpackDir(string benchPath)
    {
        if (benchPath.IsNullOrEmpty()) return null;
        foreach (var c in new[] { benchPath, Path.Combine(benchPath, "sqpack"), Path.Combine(benchPath, "game", "sqpack") })
        {
            if (Directory.Exists(Path.Combine(c, "ex6")) && Directory.EnumerateFiles(Path.Combine(c, "ex6"), "*.index2").Any()) return c;
        }
        return null;
    }

    /// <summary>
    /// Reads a file from the benchmark's sqpack. Only the .index2 files are used: Lumina's GameData prefers .index files
    /// and throws on duplicate entries, and TexTools adds .index files to the benchmark that break both.
    /// Same lookup as Lumina otherwise: category and repository from the path, every chunk, first match wins.
    /// With <see cref="debugPacks"/>, the debug .d.index2 files are read before the normal ones, so their entries win.
    /// </summary>
    static byte[] ReadBenchFile(string path)
    {
        var entry = FindBenchFile(path);
        if (entry == null) return null;
        using var stream = new SqPackStream(new FileInfo(entry.Value.Dat));
        return stream.ReadFile<FileResource>(entry.Value.Offset).Data;
    }

    /// <summary>Whether the game can get this file at all: from retail or from the benchmark packs in use.</summary>
    internal static bool FileAvailable(string path)
    {
        if (Svc.Data.FileExists(path)) return true;
        lock (benchLock) return FindBenchFile(path) != null;
    }

    /// <summary>Looks a path up in the benchmark's .index2 files (see <see cref="ReadBenchFile"/>).</summary>
    static (string Dat, long Offset)? FindBenchFile(string path, uint? pathHash = null)
    {
        var dir = SqpackDir(C.BenchPath) ?? throw new InvalidOperationException("Benchmark folder not found. Point it at the benchmark's 'game' folder.");
        if (benchIndexDir != dir) { benchIndexes.Clear(); benchIndexDir = dir; }
        var parts = path.Split('/');
        if (parts.Length < 2 || !Repository.CategoryNameToIdMap.TryGetValue(parts[0], out var cat)) return null;
        var repo = Regex.IsMatch(parts[1], @"^ex\d") ? parts[1] : "ffxiv";
        var prefix = $"{cat:x2}{(repo == "ffxiv" ? 0 : repo[2] - '0'):x2}";
        // Grass always comes from the normal packs. The debug packs hold only part of the grass tiles (v7f1: 1447 of 8440),
        // and mixing their grass_zone_data.gzd with tiles from the normal packs stalls the file loader: the player never
        // appears and nothing else loads (Revert included).
        var useDebug = debugPacks && !path.Contains("/grass/");
        var key = (useDebug ? "d:" : "") + repo + prefix;
        if (!benchIndexes.TryGetValue(key, out var table))
        {
            benchIndexes[key] = table = [];
            var repoDir = Path.Combine(dir, repo);
            if (!Directory.Exists(repoDir)) return null;
            IEnumerable<string> indexes = Directory.EnumerateFiles(repoDir, prefix + "*.win32.index2").Where(f => Regex.IsMatch(Path.GetFileName(f), @"^[0-9a-f]{6}\.win32\.index2$")).Order();
            if (useDebug)
                indexes = Directory.EnumerateFiles(repoDir, prefix + "*.win32.d.index2").Where(f => Regex.IsMatch(Path.GetFileName(f), @"^[0-9a-f]{6}\.win32\.d\.index2$")).Order().Concat(indexes);
            foreach (var index in indexes)
            {
                using var r = new BinaryReader(File.OpenRead(index));
                r.BaseStream.Position = 0x0C;
                r.BaseStream.Position = r.ReadUInt32() + 8; // index header, after its size and version
                var offset = r.ReadUInt32();
                var count = r.ReadUInt32() / 8;
                r.BaseStream.Position = offset;
                for (var k = 0; k < count; k++)
                {
                    var hash = r.ReadUInt32();
                    var data = r.ReadUInt32();
                    if ((data & 1) == 0) table.TryAdd(hash, (index[..^"index2".Length] + "dat" + ((data & 0xE) >> 1), (data & ~0xFu) * 8L));
                }
            }
        }
        if (!table.TryGetValue(pathHash ?? Lumina.Misc.Crc32.Get(path), out var entry) || !File.Exists(entry.Dat)) return null;
        return entry;
    }

    static string DonorLvb()
    {
        var bg = Svc.Data.GetExcelSheet<TerritoryType>().GetRowOrDefault(C.BenchDonorTerritory)?.Bg.ExtractText();
        return bg.IsNullOrEmpty() ? null : $"bg/{bg}.lvb";
    }

    /// <summary>Called every frame.</summary>
    public static void Update()
    {
        if (Active && showcase) Showcase.Update();
        if (clearRedirectsAt != 0 && Environment.TickCount64 >= clearRedirectsAt)
        {
            clearRedirectsAt = 0;
            BenchLoader.ClearRedirects();
        }
    }

    /// <summary>Activates the redirect and loads the bench level through the donor territory.</summary>
    public static void Load(BenchScene scene)
    {
        if (!BenchLoader.Ready) { Status = BenchLoader.Error ?? "File loader not ready."; return; }
        if (scene.Showcase != ShowcaseKind.None) { LoadShowcase(scene); return; }
        var donorLvb = DonorLvb();
        if (donorLvb == null) { Status = $"Donor territory {C.BenchDonorTerritory} has no level."; return; }

        Deactivate();
        showcase = false;
        debugPacks = scene.Debug;
        mobRanks.Clear();
        MobNames.Clear();
        MobModels.Clear();
        HuntMobs.Clear();
        PlacedNpcs.Clear();
        PlacedObjects.Clear();
        Areas.Clear();
        npcAppearance.Clear();
        repeatedNpc = null;
        Nameplates.Reset();
        // Read the map's NPC data up front: the game may reuse layouts it still has in memory, so Serve isn't always called for them.
        try
        {
            var levelDir = scene.Lvb[..scene.Lvb.LastIndexOf('/')];
            if (debugPacks)
            {
                if (C.BenchMobModels) BenchModels.Patch();
                MobRanks(levelDir);
            }
            LoadNpcs(levelDir);
            LoadAreas(levelDir);
        }
        catch (Exception e) { e.Log(); }
        skipTypes = C.BenchSkipInstanceTypes.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(x => int.TryParse(x, out var t) ? t : -1).Where(x => x >= 0).ToHashSet();
        var lvb = Serve(scene.Lvb);
        if (lvb == null) { Status = $"{scene.Lvb} not found in the benchmark."; return; }

        clearRedirectsAt = 0; // a pending clear from an earlier Revert must not wipe this table
        BenchLoader.OnMiss = Serve;
        BenchLoader.SetRedirects(new() { [donorLvb] = lvb }, CacheDir);
        Active = true;

        if (Gui.UI.SavedZoneState == null) weatherBeforeLoad = EnvManager.Instance()->ActiveWeather;
        var l = FFXIVClientStructs.FFXIV.Client.LayoutEngine.LayoutWorld.Instance()->ActiveLayout;
        Gui.UI.SavedZoneState ??= new SavedZoneState(l->TerritoryTypeId, Player.Object.Position);
        Utils.LoadZone(C.BenchDonorTerritory, false, false);
        Player.GameObject->SetPosition(scene.Spawn.X, scene.Spawn.Y, scene.Spawn.Z);
        Status = $"Loaded {scene.Name}";
    }

    /// <summary>
    /// Loads the showcase zone (retail) and serves benchmark files retail doesn't have, for the grid's models and animations.
    /// </summary>
    static void LoadShowcase(BenchScene scene)
    {
        Deactivate();
        debugPacks = false;
        showcase = true;
        mobRanks.Clear();
        MobNames.Clear();
        MobModels.Clear();
        HuntMobs.Clear();
        PlacedNpcs.Clear();
        PlacedObjects.Clear();
        Areas.Clear();
        npcAppearance.Clear();
        repeatedNpc = null;
        Nameplates.Reset();
        BenchModels.Patch();

        // Only the base map: the zone's NPCs, event objects and other placements (plan*.lgb) are replaced with empty layouts.
        var map = new Dictionary<string, string>();
        var bg = Svc.Data.GetExcelSheet<TerritoryType>().GetRowOrDefault(Showcase.Territory)?.Bg.ExtractText();
        if (!bg.IsNullOrEmpty())
        {
            var levelDir = $"bg/{bg[..bg.LastIndexOf('/')]}".ToLowerInvariant();
            foreach (var name in new[] { "planevent", "planlive", "planmap" })
            {
                var path = $"{levelDir}/{name}.lgb";
                var file = Svc.Data.GetFile(path);
                if (file == null) continue;
                var dest = Path.Combine(CacheDir, "showcase", $"{Showcase.Territory}_{name}.lgb");
                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                File.WriteAllBytes(dest, file.Data);
                if (StripLayers(dest) is { } stripped) map[path] = stripped;
            }
        }
        clearRedirectsAt = 0;
        BenchLoader.OnMiss = Serve;
        BenchLoader.SetRedirects(map, CacheDir);
        Active = true;

        if (Gui.UI.SavedZoneState == null) weatherBeforeLoad = EnvManager.Instance()->ActiveWeather;
        var l = FFXIVClientStructs.FFXIV.Client.LayoutEngine.LayoutWorld.Instance()->ActiveLayout;
        Gui.UI.SavedZoneState ??= new SavedZoneState(l->TerritoryTypeId, Player.Object.Position);
        Utils.LoadZone(Showcase.Territory, false, false);
        Player.GameObject->SetPosition(scene.Spawn.X, scene.Spawn.Y, scene.Spawn.Z);
        Showcase.Begin(scene.Showcase);
        Status = $"Loaded {scene.Name}";
    }

    /// <summary>
    /// A file the game asked for that retail doesn't have: unpack it from the benchmark to the cache and return its disk path
    /// (layouts are patched first). Returns null if retail has the file (except for <see cref="PreferBench"/> paths, where the benchmark copy wins) or the benchmark doesn't.
    /// Without this, retail shows "Could not locate data files" and the load hangs.
    /// </summary>
    /// <summary>Unpacks a benchmark file retail lacks to the cache and returns its disk path (null if retail has it or the benchmark doesn't).</summary>
    internal static string ServeFile(string path)
    {
        lock (benchLock) return Serve(path);
    }

    /// <summary>A benchmark file's bytes, retail having it or not (null if the benchmark doesn't).</summary>
    internal static byte[] ReadBenchBytes(string path)
    {
        lock (benchLock)
        {
            try { return ReadBenchFile(path); }
            catch (Exception e) { PluginLog.Warning($"[Bench] {path}: {e.Message}"); return null; }
        }
    }

    /// <summary>
    /// Unpacks a benchmark chara file known only by its index2 path hash (the index has no names; see anim-scan/) to the cache
    /// and returns its disk path, or null if the benchmark doesn't have it.
    /// </summary>
    internal static string ServeHash(uint hash, string extension)
    {
        lock (benchLock)
        {
            try
            {
                var dest = Path.Combine(CacheDir, "showcase", "hash", $"{hash:X8}.{extension}");
                if (File.Exists(dest)) return dest;
                // Any chara path: it only picks the index (category 04, ffxiv); the hash does the lookup.
                var entry = FindBenchFile("chara/x", hash);
                if (entry == null) return null;
                using var stream = new SqPackStream(new FileInfo(entry.Value.Dat));
                var bytes = stream.ReadFile<FileResource>(entry.Value.Offset).Data;
                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                File.WriteAllBytes(dest, bytes);
                return dest;
            }
            catch (Exception e)
            {
                PluginLog.Warning($"[Bench] benchmark file {hash:X8}: {e.Message}");
                return null;
            }
        }
    }

    /// <summary>
    /// A weapon variant file (.imc) the benchmark doesn't ship, for a weapon model it does: the model uses another weapon's
    /// material (bastion's gun-shield w3252 uses its main weapon w3202's), so that weapon's .imc serves. Without an .imc the
    /// weapon never loads, and the character holding it is never drawn.
    /// </summary>
    static byte[] SharedWeaponImc(string path)
    {
        var m = Regex.Match(path, @"^chara/weapon/w(\d{4})/obj/body/b(\d{4})/b\d{4}\.imc$");
        if (!m.Success) return null;
        var model = ReadBenchFile($"chara/weapon/w{m.Groups[1].Value}/obj/body/b{m.Groups[2].Value}/model/w{m.Groups[1].Value}b{m.Groups[2].Value}.mdl");
        if (model == null) return null;
        var mtrl = Regex.Match(Encoding.ASCII.GetString(model), @"/mt_w(\d{4})b(\d{4})_");
        if (!mtrl.Success || mtrl.Groups[1].Value == m.Groups[1].Value) return null;
        var other = $"chara/weapon/w{mtrl.Groups[1].Value}/obj/body/b{mtrl.Groups[2].Value}/b{mtrl.Groups[2].Value}.imc";
        var bytes = ReadBenchFile(other) ?? (Svc.Data.FileExists(other) ? Svc.Data.GetFile(other)?.Data : null);
        if (bytes != null) PluginLog.Information($"[Bench] {path}: not in the benchmark, using {other} (its model's material is that weapon's)");
        return bytes;
    }

    static string Serve(string path)
    {
        try
        {
            // Retail ships placeholders or older versions of some 8.0 sky/cloud files (sky_520.tex is a grey checker); the benchmark has the real ones.
            if (!PreferBench(path) && Svc.Data.FileExists(path)) return null;
            var dest = Path.Combine(CacheDir, path.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(dest))
            {
                byte[] bytes;
                lock (benchLock) bytes = ReadBenchFile(path) ?? SharedWeaponImc(path);
                if (bytes == null) return null;
                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                File.WriteAllBytes(dest, bytes);
            }
            if (!path.EndsWith(".lgb")) return dest;
            var isEventLayout = path.EndsWith("/planevent.lgb") || path.EndsWith("/planlive.lgb");
            if (isEventLayout && C.BenchHideEvents) return StripLayers(dest);
            return PatchLayout(dest, path, isEventLayout) ?? (isEventLayout ? StripLayers(dest) : dest);
        }
        catch (Exception e)
        {
            PluginLog.Warning($"[Bench] could not serve {path}: {e.Message}");
            return null;
        }
    }

    // Attach points on showcase maps: the benchmark's files add points for its new weapons (Roegadyn men: lkm, rkm, rtr,
    // bc2...); with retail's, a bastion's weapons have nowhere to sit. Penumbra rejects .atch redirects and its meta edits
    // can't add points, so the file loader serves them.
    static bool PreferBench(string path) => (!showcase && path.StartsWith("bgcommon/nature/")) || BenchModels.BenchOnlyVariantFiles.Contains(path)
        || showcase && path.StartsWith("chara/xls/attachoffset/");

    /// <summary>A showcase is loaded: the zone is retail's, so only files retail lacks come from the benchmark.</summary>
    static bool showcase;

    /// <summary>
    /// Writes a copy of an .lgb with its layer count set to 0 (an empty but valid layer group).
    /// Used for the NPC/event layouts when "Hide NPCs" is on.
    /// </summary>
    static string StripLayers(string lgb)
    {
        try
        {
            var data = File.ReadAllBytes(lgb);
            // LGB1 header (12 bytes), then the LGP1 chunk: magic, size, id, name offset, layers offset, layer count (byte 32)
            if (!IsLgb(data)) return null;
            BitConverter.TryWriteBytes(data.AsSpan(32, 4), 0);
            var outPath = Path.ChangeExtension(lgb, ".stripped.lgb");
            File.WriteAllBytes(outPath, data);
            return outPath;
        }
        catch (Exception e)
        {
            e.Log();
            return null;
        }
    }

    static bool IsLgb(byte[] d) => d.Length >= 36 && d[0] == 'L' && d[1] == 'G' && d[2] == 'B' && d[12] == 'L' && d[13] == 'G' && d[14] == 'P';

    /// <summary>Size of an EventNPC layout entry (header + NPC fields).</summary>
    const int NpcEntrySize = 88;

    /// <summary>Calls <paramref name="action"/> with the offset of every instance in an .lgb (LGB1/LGP1 layout).</summary>
    static void ForEachInstance(byte[] d, Action<int> action) => ForEachInstance(d, (inst, _) => action(inst));

    /// <summary>Same, with the name of the layer each instance is in.</summary>
    static void ForEachInstance(byte[] d, Action<int, string> action)
    {
        int I32(int o) => BitConverter.ToInt32(d, o);
        var layers = 20 + I32(28);
        for (var i = 0; i < I32(32); i++)
        {
            var layer = layers + I32(layers + 4 * i);
            var nameAt = layer + I32(layer + 4); // layer name, relative to the layer
            var name = Encoding.UTF8.GetString(d, nameAt, Array.IndexOf(d, (byte)0, nameAt) - nameAt);
            var list = layer + I32(layer + 8);
            for (var j = 0; j < I32(layer + 12); j++) action(list + I32(list + 4 * j), name);
        }
    }

    static readonly Dictionary<string, Dictionary<uint, int>> mobRanks = [];
    /// <summary>Placeholder ENpcBase ID -> name to show and the benchmark mob (BNpcBase) ID it stands for, on the loaded map.</summary>
    public static readonly Dictionary<uint, (string Name, uint BenchId)> MobNames = [];
    /// <summary>Debug mobs: placeholder ENpcBase ID -> benchmark monster ModelChara shown instead (see <see cref="BenchModels"/>).</summary>
    public static readonly Dictionary<uint, int> MobModels = [];
    /// <summary>Hunt spawn areas (PopRanges in LVD_mobhunt layers) on the loaded debug map; each shows a behemoth.</summary>
    public record HuntMob(Vector3 Position, uint InstanceId);
    public static readonly List<HuntMob> HuntMobs = [];

    public static HuntMob FindHuntMob(Vector3 position)
    {
        foreach (var h in HuntMobs)
            if (Vector3.DistanceSquared(h.Position, position) < 1f) return h;
        return null;
    }

    static bool IsHuntLayer(string layer) => layer.Contains("mobhunt", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// An unknown-to-retail EventNPC placed in the loaded map's planevent.lgb, with the quest layer (QST_*) it is in, if any.
    /// The benchmark has no Quest rows, so which NPC gives a quest is unknown: <see cref="PlacedNpc.First"/> marks the first NPC
    /// of each quest layer as the likely giver. Main vs side is guessed from the layer name.
    /// </summary>
    public record PlacedNpc(Vector3 Position, uint BenchId, string Quest, bool First, bool Main);
    public static readonly List<PlacedNpc> PlacedNpcs = [];
    /// <summary>Unknown-to-retail EventObjects in the loaded map's planevent.lgb (position, benchmark EObj ID).</summary>
    public static readonly List<(Vector3 Position, uint BenchId)> PlacedObjects = [];

    public static uint? FindPlacedObject(Vector3 position)
    {
        foreach (var o in PlacedObjects)
            if (Vector3.DistanceSquared(o.Position, position) < 0.25f) return o.BenchId;
        return null;
    }
    /// <summary>Benchmark NPC ID -> story-character appearance on the loaded map: each distinct ID gets its own.</summary>
    static readonly Dictionary<uint, uint> npcAppearance = [];
    /// <summary>An NPC ID placed more than once on the loaded map (Field 2: one ID 99 times); it keeps the single placeholder NPC.</summary>
    static uint? repeatedNpc;

    /// <summary>Collects the map's trigger areas and spawn areas for the overlay (see <see cref="Areas"/>).</summary>
    static void LoadAreas(string levelDir)
    {
        foreach (var file in new[] { "planmap", "planevent", "planlive", "bg" })
        {
            byte[] d;
            lock (benchLock) d = ReadBenchFile($"{levelDir}/{file}.lgb");
            if (d == null || !IsLgb(d)) continue;
            float F(int o) => BitConverter.ToSingle(d, o);
            ForEachInstance(d, (inst, layer) =>
            {
                var type = BitConverter.ToInt32(d, inst);
                // bg.lgb: only map edges and position markers (debug maps: zone entries, navmesh and "giant" markers).
                if (file == "bg" && type != 5 && !(type == 57 && layer.Contains("EndOfWorld", StringComparison.OrdinalIgnoreCase))) return;
                var pos = new Vector3(F(inst + 12), F(inst + 16), F(inst + 20));
                var rotY = F(inst + 0x1C);
                var scale = new Vector3(F(inst + 0x24), F(inst + 0x28), F(inst + 0x2C));
                if (type == 65) // ClientPath: control points (offset relative to the instance, count) at +0x30, 16 bytes each, relative to the path
                {
                    var off = BitConverter.ToInt32(d, inst + 0x30);
                    var count = Math.Clamp(BitConverter.ToInt32(d, inst + 0x34), 0, 256);
                    var (sin, cos) = MathF.SinCos(rotY);
                    var pts = new List<Vector3>();
                    for (var k = 0; k < count && inst + off + 16 * k + 12 <= d.Length; k++)
                    {
                        var o = inst + off + 16 * k;
                        var (x, y, z) = (F(o), F(o + 4), F(o + 8));
                        pts.Add(pos + new Vector3(x * cos + z * sin, y, -x * sin + z * cos));
                    }
                    if (pts.Count > 1) Areas.Add(new(Areas.Category.Paths, Areas.Shape.Path, pos, rotY, scale, layer, "ClientPath", [.. pts]));
                    return;
                }
                if (type is 5 or 59 or 68) // PositionMarker, LineVFX, TargetMarker
                {
                    Areas.Add(new(Areas.Category.Markers, Areas.Shape.Point, pos, rotY, scale, layer, type switch { 5 => "PositionMarker", 59 => "LineVFX", _ => "TargetMarker" }, []));
                    return;
                }
                if (type is not (40 or 41 or 49 or 57 or 67)) return; // PopRange, ExitRange, EventRange, CollisionBox, GimmickRange
                var category = file == "bg" ? Areas.Category.Boundaries : Areas.CategoryFor(file, layer);
                var typeName = type switch { 40 => "PopRange", 41 => "ExitRange", 49 => "EventRange", 57 => "CollisionBox", _ => "GimmickRange" };
                if (type == 40)
                {
                    // Spawn offsets: (offset, count) at +0x30 after the pop type, offset relative to +0x30. Stored as (x, z, y)
                    // judging by the values (small third component); unverified.
                    var off = BitConverter.ToInt32(d, inst + 0x34);
                    var count = Math.Clamp(BitConverter.ToInt32(d, inst + 0x38), 0, 64);
                    var points = new List<Vector3>();
                    for (var k = 0; k < count; k++)
                    {
                        var o = inst + 0x30 + off + 12 * k;
                        if (o + 12 > d.Length) break;
                        var p = new Vector3(F(o), F(o + 8), F(o + 4));
                        if (p.LengthSquared() > 1e-6f) points.Add(p);
                    }
                    Areas.Add(new(category, Areas.Shape.Spawn, pos, rotY, scale, layer, typeName, [.. points]));
                }
                else
                {
                    var shape = BitConverter.ToInt32(d, inst + 0x30) == 1 ? Areas.Shape.Box : Areas.Shape.Cylinder; // 1 box, 3 cylinder
                    Areas.Add(new(category, shape, pos, rotY, scale, layer, typeName, []));
                }
            });
        }
        PluginLog.Information($"[Bench] {Areas.List.Count} areas: {string.Join(", ", Areas.CategoryNames.Select((n, i) => $"{n} {Areas.Counts[i]}"))}");
    }

    static void LoadNpcs(string levelDir)
    {
        byte[] d;
        lock (benchLock) d = ReadBenchFile($"{levelDir}/planevent.lgb");
        if (d == null || !IsLgb(d)) return;
        var npcs = Svc.Data.GetExcelSheet<ENpcBase>();
        var seen = new HashSet<string>();
        var eobjs = Svc.Data.GetExcelSheet<EObj>();
        ForEachInstance(d, (inst, layer) =>
        {
            if (BitConverter.ToInt32(d, inst) == 45 && !eobjs.HasRow(BitConverter.ToUInt32(d, inst + 0x30)))
                PlacedObjects.Add((new(BitConverter.ToSingle(d, inst + 12), BitConverter.ToSingle(d, inst + 16), BitConverter.ToSingle(d, inst + 20)), BitConverter.ToUInt32(d, inst + 0x30)));
            if (BitConverter.ToInt32(d, inst) != 8) return;
            var id = BitConverter.ToUInt32(d, inst + 0x30);
            if (npcs.HasRow(id)) return;
            var pos = new Vector3(BitConverter.ToSingle(d, inst + 12), BitConverter.ToSingle(d, inst + 16), BitConverter.ToSingle(d, inst + 20));
            string quest = null;
            if (layer.StartsWith("QST_") && !layer.Contains("_Warp") && !layer.Contains("EvMap") && !layer.Contains("VfxTest") && !layer.Contains("_Common"))
                quest = layer[4..];
            var main = quest != null && (quest.StartsWith("EveRm") || quest.Contains("MAIN"));
            PlacedNpcs.Add(new(pos, id, quest, quest != null && seen.Add(quest), main));
        });
        var counts = PlacedNpcs.GroupBy(n => n.BenchId).ToDictionary(g => g.Key, g => g.Count());
        var top = counts.OrderByDescending(x => x.Value).FirstOrDefault();
        repeatedNpc = top.Value > 1 ? top.Key : null;
        var npcSheet = Svc.Data.GetExcelSheet<ENpcBase>();
        var pool = Placeholders.StoryNpcs.Where(x => npcSheet.HasRow(x)).ToArray();
        var rank = 0;
        foreach (var id in counts.Keys.Where(x => x != repeatedNpc).Order())
            npcAppearance[id] = pool[rank++ % pool.Length];
        PluginLog.Information($"[Bench] {PlacedNpcs.Count} placed NPCs ({counts.Count} distinct, {pool.Length} appearances), {seen.Count} quest layers");
    }

    /// <summary>The placed NPC at this position (layout NPCs spawn exactly where they are placed), or null.</summary>
    public static PlacedNpc FindPlacedNpc(Vector3 position)
    {
        foreach (var n in PlacedNpcs)
            if (Vector3.DistanceSquared(n.Position, position) < 0.25f) return n;
        return null;
    }

    /// <summary>
    /// The distinct BattleNPC base IDs placed on a map (its planmap and planevent layouts), sorted, mapped to their index.
    /// Used to give every mob type on a map its own placeholder species.
    /// </summary>
    static Dictionary<uint, int> MobRanks(string levelDir)
    {
        var key = (debugPacks ? "d:" : "") + levelDir;
        if (mobRanks.TryGetValue(key, out var ranks)) return ranks;
        var ids = new SortedSet<uint>();
        var fate = new HashSet<uint>();
        foreach (var name in new[] { "planmap.lgb", "planevent.lgb" })
        {
            byte[] d;
            lock (benchLock) d = ReadBenchFile($"{levelDir}/{name}");
            if (d == null || !IsLgb(d)) continue;
            ForEachInstance(d, (inst, layer) =>
            {
                if (BitConverter.ToInt32(d, inst) == 40 && IsHuntLayer(layer))
                    HuntMobs.Add(new(new(BitConverter.ToSingle(d, inst + 12), BitConverter.ToSingle(d, inst + 16), BitConverter.ToSingle(d, inst + 20)), BitConverter.ToUInt32(d, inst + 4)));
                if (BitConverter.ToInt32(d, inst) != 9) return;
                var id = BitConverter.ToUInt32(d, inst + 0x30);
                ids.Add(id);
                if (layer.StartsWith("FATE", StringComparison.OrdinalIgnoreCase)) fate.Add(id);
            });
        }
        ranks = ids.Select((id, i) => (id, i)).ToDictionary(x => x.id, x => x.i);
        mobRanks[key] = ranks;
        foreach (var (id, i) in ranks)
        {
            var mob = Placeholders.Mobs[i % Placeholders.Mobs.Length];
            MobNames[mob.Id] = ($"{(fate.Contains(id) ? "FATE Enemy" : "Enemy")} {id:D5}", id);
            if (BenchModels.Patched && i < BenchModels.Models.Length) MobModels[mob.Id] = BenchModels.Models[i];
        }
        return ranks;
    }

    /// <summary>
    /// Rewrites a bench layout (.lgb) so retail can load it:
    /// - removes instances of the types in "Skip layout types" (default 86, water volumes, which crash retail);
    /// - with <paramref name="events"/>: NPCs retail doesn't know become a placeholder NPC (bench NPCs crash StandObjectManager),
    ///   unknown event objects an invisible placeholder;
    /// - debug maps: BattleNPCs become placeholder EventNPCs (or are removed), BgParts with missing files are removed.
    /// Returns the patched copy, the original path if nothing changed, or null if the file can't be parsed.
    /// </summary>
    static string PatchLayout(string lgb, string gamePath, bool events)
    {
        try
        {
            var d = File.ReadAllBytes(lgb);
            if (!IsLgb(d)) return null;
            var npcSheet = Svc.Data.GetExcelSheet<ENpcBase>();
            // With varied placeholders, every distinct NPC ID on the map gets its own story-character appearance (see LoadNpcs);
            // an ID placed many times, and every NPC when varied is off, uses the single placeholder (wandering minstrel).
            uint NpcFor(uint benchId)
            {
                if (!C.BenchVariedNpcs || benchId == repeatedNpc) return C.BenchPlaceholderNpc;
                if (npcAppearance.TryGetValue(benchId, out var look)) return look;
                var id = Placeholders.StoryNpcFor(benchId);
                return npcSheet.HasRow(id) ? id : C.BenchPlaceholderNpc;
            }
            var convertMobs = debugPacks && C.BenchMobPlaceholders && !C.BenchHideEvents;
            var ranks = convertMobs ? MobRanks(gamePath[..gamePath.LastIndexOf('/')]) : null;
            var npcs = npcSheet;
            var eobjs = Svc.Data.GetExcelSheet<EObj>();
            int I32(int o) => BitConverter.ToInt32(d, o);
            string Str(int o) { var e = Array.IndexOf(d, (byte)0, o); return System.Text.Encoding.UTF8.GetString(d, o, e - o); }
            var missing = new HashSet<string>();
            void W32(int o, int v) => BitConverter.TryWriteBytes(d.AsSpan(o, 4), v);
            const int chunkData = 20; // offsets in the LGP1 chunk are relative to here
            var layers = chunkData + I32(28);
            var layerCount = I32(32);
            int npcCount = 0, eobjCount = 0, mobCount = 0, removed = 0;
            var relocated = new List<(int From, int To)>(); // event objects rewritten as NPC entries appended to the file
            for (var i = 0; i < layerCount; i++)
            {
                var layer = layers + I32(layers + 4 * i);
                var layerName = Str(layer + I32(layer + 4));
                var list = layer + I32(layer + 8); // array of instance offsets, relative to the array
                var count = I32(layer + 12);
                var kept = 0;
                for (var j = 0; j < count; j++)
                {
                    var rel = I32(list + 4 * j);
                    var inst = list + rel;
                    var type = I32(inst);
                    var baseId = (uint)I32(inst + 0x30);
                    // The debug packs place some models whose files exist in neither the debug nor the normal packs (nor retail).
                    // A missing collision file near the player leaves them invisible and unable to move, so drop those parts.
                    var missingPart = false;
                    if (debugPacks && type == 1) // BgPart: model and collision path offsets, relative to the instance
                    {
                        foreach (var po in new[] { 0x30, 0x34 })
                        {
                            var asset = Str(inst + I32(inst + po));
                            if (asset.Length > 0 && !FileAvailable(asset)) { missing.Add(asset); missingPart = true; }
                        }
                    }
                    // The debug packs still contain BattleNPC (9) placements (planmap/planevent) that the normal packs had stripped.
                    // The client never spawns BattleNPCs from layouts, and their BNpcBase rows are empty anyway, so they become
                    // EventNPCs (both start with the same NPC fields, base ID at +0x30) showing one monster species per mob ID,
                    // or are removed.
                    var mob = debugPacks && type == 9;
                    if (skipTypes.Contains(type) || (mob && !convertMobs) || missingPart)
                    {
                        removed++;
                        continue;
                    }
                    if (convertMobs && type == 40 && IsHuntLayer(layerName))
                    {
                        // Hunt spawn area (PopRange, 320 bytes: larger than an EventNPC) -> behemoth EventNPC at its centre.
                        W32(inst, 8);
                        W32(inst + 0x30, (int)Placeholders.HuntMob);
                        d.AsSpan(0x34 + inst, 0x30).Clear(); // rest of the NPC fields: no weather/time limits, no AI, no route
                        for (var k = 0; k < 3; k++) BitConverter.TryWriteBytes(d.AsSpan(inst + 0x24 + 4 * k, 4), 1f); // scale 1
                        mobCount++;
                    }
                    else if (mob)
                    {
                        W32(inst, 8);
                        W32(inst + 0x30, (int)Placeholders.Mobs[ranks.GetValueOrDefault(baseId) % Placeholders.Mobs.Length].Id);
                        mobCount++;
                    }
                    else if (events && type == 8 && !npcs.HasRow(baseId)) // EventNPC
                    {
                        W32(inst + 0x30, (int)NpcFor(baseId));
                        npcCount++;
                    }
                    else if (events && type == 45 && !eobjs.HasRow(baseId)) // EventObject
                    {
                        if (C.BenchVisibleObjects)
                        {
                            // The client doesn't spawn these from layouts without the server, so show them as an NPC with a
                            // physical model instead. An EventObject entry (68 bytes) is smaller than an EventNPC entry (88),
                            // so the NPC entry is appended to the file and the layer's list points at it.
                            var to = d.Length + NpcEntrySize * relocated.Count;
                            relocated.Add((inst, to));
                            rel = to - list;
                        }
                        else
                        {
                            // Keep the entry (other layout data can reference it), but point it at an invisible, model-less EObj.
                            W32(inst + 0x30, (int)PlaceholderEObj);
                        }
                        eobjCount++;
                    }
                    W32(list + 4 * kept, rel);
                    kept++;
                }
                W32(layer + 12, kept);
            }
            if (missing.Count > 0) PluginLog.Information($"[Bench] {Path.GetFileName(lgb)}: parts removed, files not found: {string.Join(", ", missing.Order())}");
            if (npcCount + eobjCount + mobCount + removed == 0) return lgb;
            if (relocated.Count > 0)
            {
                var grown = new byte[d.Length + NpcEntrySize * relocated.Count];
                d.CopyTo(grown, 0);
                foreach (var (from, to) in relocated)
                {
                    d.AsSpan(from, 0x30).CopyTo(grown.AsSpan(to)); // common header: type, instance ID, name, transform
                    BitConverter.TryWriteBytes(grown.AsSpan(to, 4), 8); // EventNPC
                    BitConverter.TryWriteBytes(grown.AsSpan(to + 8, 4), from + BitConverter.ToInt32(d, from + 8) - to); // name offset is relative to the entry
                    for (var k = 0; k < 3; k++) BitConverter.TryWriteBytes(grown.AsSpan(to + 0x24 + 4 * k, 4), 1f); // scale 1
                    BitConverter.TryWriteBytes(grown.AsSpan(to + 0x30, 4), Placeholders.EventObjectNpc); // NPC fields after this stay 0
                }
                BitConverter.TryWriteBytes(grown.AsSpan(4, 4), grown.Length); // LGB1 file size
                d = grown;
            }
            var outPath = Path.ChangeExtension(lgb, ".patched.lgb");
            File.WriteAllBytes(outPath, d);
            PluginLog.Information($"[Bench] {Path.GetFileName(lgb)}: {npcCount} NPCs -> placeholder, {mobCount} mobs -> placeholder, {eobjCount} event objects -> {(C.BenchVisibleObjects ? "object NPC" : "invisible")}, {removed} skipped instances removed");
            return outPath;
        }
        catch (Exception e)
        {
            e.Log();
            return null;
        }
    }

    /// <summary>
    /// Stops serving bench files. With <paramref name="delayed"/> (Revert), the redirect stays up for a few seconds so the
    /// bench map can finish unloading; the original zone never asks for bench paths, so this doesn't affect it.
    /// </summary>
    public static void Deactivate(bool delayed = false)
    {
        Showcase.Despawn();
        if (!Active) return;
        Active = false;
        showcase = false;
        // Put the weather back so a benchmark-only weather id doesn't carry over into the next zone.
        var env = EnvManager.Instance();
        if (env != null && weatherBeforeLoad is byte w) env->ActiveWeather = w;
        if (delayed) weatherBeforeLoad = null;
        if (delayed)
        {
            clearRedirectsAt = Environment.TickCount64 + 10_000;
        }
        else
        {
            clearRedirectsAt = 0;
            BenchLoader.ClearRedirects();
        }
    }

    public static void Dispose()
    {
        Deactivate();
        benchIndexes.Clear();
    }
}

public class BenchScene(string name, string lvb, Vector3? spawn = null, bool debug = false, ShowcaseKind showcase = ShowcaseKind.None)
{
    /// <summary>A showcase grid in a retail zone instead of a benchmark map (<see cref="Lvb"/> is null).</summary>
    public ShowcaseKind Showcase = showcase;
    public string Name = name;
    public string Lvb = lvb;
    public Vector3 Spawn = spawn ?? new(0, 50, 0);
    /// <summary>Read from the debug (.d) packs first.</summary>
    public bool Debug = debug;
}
