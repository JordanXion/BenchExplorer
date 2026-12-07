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
    ];

    /// <summary>Retail EObj with no model, no script and Invisibility 7.</summary>
    const uint PlaceholderEObj = 2000000;

    public static bool Active { get; private set; }
    public static string Status = "";
    static string benchIndexDir;
    static readonly Dictionary<string, Dictionary<uint, (string Dat, long Offset)>> benchIndexes = [];
    static readonly object benchLock = new();
    static HashSet<int> skipTypes = [];
    static long clearRedirectsAt;
    static byte? weatherBeforeLoad;

    public static string CacheDir => Path.Combine(Svc.PluginInterface.GetPluginConfigDirectory(), "bench-cache");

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
    /// </summary>
    static byte[] ReadBenchFile(string path)
    {
        var dir = SqpackDir(C.BenchPath) ?? throw new InvalidOperationException("Benchmark folder not found. Point it at the benchmark's 'game' folder.");
        if (benchIndexDir != dir) { benchIndexes.Clear(); benchIndexDir = dir; }
        var parts = path.Split('/');
        if (parts.Length < 2 || !Repository.CategoryNameToIdMap.TryGetValue(parts[0], out var cat)) return null;
        var repo = Regex.IsMatch(parts[1], @"^ex\d") ? parts[1] : "ffxiv";
        var prefix = $"{cat:x2}{(repo == "ffxiv" ? 0 : repo[2] - '0'):x2}";
        if (!benchIndexes.TryGetValue(repo + prefix, out var table))
        {
            benchIndexes[repo + prefix] = table = [];
            var repoDir = Path.Combine(dir, repo);
            if (!Directory.Exists(repoDir)) return null;
            foreach (var index in Directory.EnumerateFiles(repoDir, prefix + "*.win32.index2").Where(f => Regex.IsMatch(Path.GetFileName(f), @"^[0-9a-f]{6}\.win32\.index2$")).Order())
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
        if (!table.TryGetValue(Lumina.Misc.Crc32.Get(path), out var entry) || !File.Exists(entry.Dat)) return null;
        using var stream = new SqPackStream(new FileInfo(entry.Dat));
        return stream.ReadFile<FileResource>(entry.Offset).Data;
    }

    static string DonorLvb()
    {
        var bg = Svc.Data.GetExcelSheet<TerritoryType>().GetRowOrDefault(C.BenchDonorTerritory)?.Bg.ExtractText();
        return bg.IsNullOrEmpty() ? null : $"bg/{bg}.lvb";
    }

    /// <summary>Called every frame.</summary>
    public static void Update()
    {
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
        var donorLvb = DonorLvb();
        if (donorLvb == null) { Status = $"Donor territory {C.BenchDonorTerritory} has no level."; return; }

        Deactivate();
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
    /// A file the game asked for that retail doesn't have: unpack it from the benchmark to the cache and return its disk path
    /// (layouts are patched first). Returns null if retail has the file (except for <see cref="PreferBench"/> paths, where the benchmark copy wins) or the benchmark doesn't.
    /// Without this, retail shows "Could not locate data files" and the load hangs.
    /// </summary>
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
                lock (benchLock) bytes = ReadBenchFile(path);
                if (bytes == null) return null;
                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                File.WriteAllBytes(dest, bytes);
            }
            if (!path.EndsWith(".lgb")) return dest;
            var isEventLayout = path.EndsWith("/planevent.lgb") || path.EndsWith("/planlive.lgb");
            if (isEventLayout && C.BenchHideEvents) return StripLayers(dest);
            return PatchLayout(dest, isEventLayout) ?? (isEventLayout ? StripLayers(dest) : dest);
        }
        catch (Exception e)
        {
            PluginLog.Warning($"[Bench] could not serve {path}: {e.Message}");
            return null;
        }
    }

    static bool PreferBench(string path) => path.StartsWith("bgcommon/nature/");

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

    /// <summary>
    /// Rewrites a bench layout (.lgb) so retail can load it:
    /// - removes instances of the types in "Skip layout types" (default 86, water volumes, which crash retail);
    /// - with <paramref name="events"/>: NPCs retail doesn't know become a placeholder NPC (bench NPCs crash StandObjectManager),
    ///   unknown event objects an invisible placeholder.
    /// Returns the patched copy, the original path if nothing changed, or null if the file can't be parsed.
    /// </summary>
    static string PatchLayout(string lgb, bool events)
    {
        try
        {
            var d = File.ReadAllBytes(lgb);
            if (!IsLgb(d)) return null;
            var npcs = Svc.Data.GetExcelSheet<ENpcBase>();
            var eobjs = Svc.Data.GetExcelSheet<EObj>();
            int I32(int o) => BitConverter.ToInt32(d, o);
            void W32(int o, int v) => BitConverter.TryWriteBytes(d.AsSpan(o, 4), v);
            const int chunkData = 20; // offsets in the LGP1 chunk are relative to here
            var layers = chunkData + I32(28);
            var layerCount = I32(32);
            int npcCount = 0, eobjCount = 0, removed = 0;
            for (var i = 0; i < layerCount; i++)
            {
                var layer = layers + I32(layers + 4 * i);
                var list = layer + I32(layer + 8); // array of instance offsets, relative to the array
                var count = I32(layer + 12);
                var kept = 0;
                for (var j = 0; j < count; j++)
                {
                    var rel = I32(list + 4 * j);
                    var inst = list + rel;
                    var type = I32(inst);
                    var baseId = (uint)I32(inst + 0x30);
                    if (skipTypes.Contains(type))
                    {
                        removed++;
                        continue;
                    }
                    if (events && type == 8 && !npcs.HasRow(baseId)) // EventNPC
                    {
                        W32(inst + 0x30, (int)C.BenchPlaceholderNpc);
                        npcCount++;
                    }
                    else if (events && type == 45 && !eobjs.HasRow(baseId)) // EventObject
                    {
                        // Keep the entry (other layout data can reference it), but point it at an invisible, model-less EObj.
                        W32(inst + 0x30, (int)PlaceholderEObj);
                        eobjCount++;
                    }
                    W32(list + 4 * kept, rel);
                    kept++;
                }
                W32(layer + 12, kept);
            }
            if (npcCount + eobjCount + removed == 0) return lgb;
            var outPath = Path.ChangeExtension(lgb, ".patched.lgb");
            File.WriteAllBytes(outPath, d);
            PluginLog.Information($"[Bench] {Path.GetFileName(lgb)}: {npcCount} NPCs -> placeholder, {eobjCount} event objects -> invisible, {removed} skipped instances removed");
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
        if (!Active) return;
        Active = false;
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

public class BenchScene(string name, string lvb, Vector3? spawn = null)
{
    public string Name = name;
    public string Lvb = lvb;
    public Vector3 Spawn = spawn ?? new(0, 50, 0);
}
