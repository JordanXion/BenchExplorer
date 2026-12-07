// SPDX-License-Identifier: AGPL-3.0-or-later
// See NOTICE.md.

using ECommons.GameHelpers;
using Lumina;
using Lumina.Excel.Sheets;
using System.IO;
using System.IO.Compression;
using System.Threading;

namespace Hyperborea;

/// <summary>
/// Loads benchmark maps into the retail client.
/// Bench files are read from the benchmark's sqpack, unpacked to a cache folder and handed to
/// the game by <see cref="BenchLoader"/>. Only paths that do not exist in retail are redirected, plus the
/// donor zone's .lvb, and only while a bench map is loaded. Outside that, nothing is changed.
/// </summary>
public static unsafe class Bench
{
    public static readonly string[] Files = LoadFileList();

    /// <summary>The benchmark maps. Rename freely.</summary>
    public static readonly BenchScene[] Scenes =
    [
        new("Town 1 - Fargarth, Naglfar", "bg/ex6/01_vsl_v7/twn/v7t1/level/v7t1.lvb", new(0, 21, -10)),
        new("Field 1 - Naglfar, Realmship of Water", "bg/ex6/01_vsl_v7/fld/v7f1/level/v7f1.lvb", new(15, 6, 397)),
        new("Field 2 - Yggdrasil / Fourth World Tree", "bg/ex6/02_qts_q7/fld/q7f2/level/q7f2.lvb", new(217, 104, -55)),
        new("Field 3 - Hringhorni, Realmship of Fire", "bg/ex6/01_vsl_v7/fld/v7f3/level/v7f3.lvb", new(-772, 161, -277)),
    ];

    public static bool Active { get; private set; }
    public static string Status = "";
    static volatile bool busy;
    public static bool Busy => busy;
    static string preparedArea;
    static List<string> prepared = [];
    static GameData benchData;
    static string benchDataPath;

    public static string CacheDir => Path.Combine(Svc.PluginInterface.GetPluginConfigDirectory(), "bench-cache");

    static string[] LoadFileList()
    {
        using var s = typeof(Bench).Assembly.GetManifestResourceStream("Hyperborea.benchfiles.txt.gz");
        if (s == null) return [];
        using var gz = new GZipStream(s, CompressionMode.Decompress);
        using var r = new StreamReader(gz);
        return r.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    /// <summary>bg/ex6/01_vsl_v7/fld/v7f1/level/v7f1.lvb -> bg/ex6/01_vsl_v7/</summary>
    static string AreaOf(string lvb)
    {
        var p = lvb.Split('/');
        return p.Length > 3 ? $"{p[0]}/{p[1]}/{p[2]}/" : lvb;
    }

    public static string SqpackDir(string benchPath)
    {
        if (benchPath.IsNullOrEmpty()) return null;
        foreach (var c in new[] { benchPath, Path.Combine(benchPath, "sqpack"), Path.Combine(benchPath, "game", "sqpack") })
        {
            if (Directory.Exists(Path.Combine(c, "ex6")) && Directory.EnumerateFiles(Path.Combine(c, "ex6"), "*.index2").Any()) return c;
        }
        return null;
    }

    static GameData GetBenchData()
    {
        var dir = SqpackDir(C.BenchPath) ?? throw new InvalidOperationException("Benchmark folder not found. Point it at the benchmark's 'game' folder.");
        if (benchData == null || benchDataPath != dir)
        {
            benchData?.Dispose();
            benchData = new GameData(dir, new LuminaOptions { PanicOnSheetChecksumMismatch = false, CacheFileResources = false, LoadMultithreaded = false });
            benchDataPath = dir;
        }
        return benchData;
    }

    static string DonorLvb()
    {
        var bg = Svc.Data.GetExcelSheet<TerritoryType>().GetRowOrDefault(C.BenchDonorTerritory)?.Bg.ExtractText();
        return bg.IsNullOrEmpty() ? null : $"bg/{bg}.lvb";
    }

    public static bool IsPrepared(string lvb) => !busy && preparedArea == AreaOf(lvb) && prepared.Count > 0;

    /// <summary>Unpacks every new bench file needed for the level's area (and all new non-bg files) to the cache. Runs in the background.</summary>
    public static void Prepare(string lvb)
    {
        if (busy) return;
        busy = true;
        var area = AreaOf(lvb);
        Status = "Preparing...";
        new Thread(() =>
        {
            try
            {
                var data = GetBenchData();
                var wanted = Files.Where(x => !x.StartsWith("bg/") || x.StartsWith(area)).ToList();
                var result = new List<string>();
                int done = 0, missing = 0, skippedRetail = 0;
                foreach (var path in wanted)
                {
                    done++;
                    if (done % 250 == 0) Status = $"Unpacking {done}/{wanted.Count}...";
                    if (Svc.Data.FileExists(path)) { skippedRetail++; continue; }
                    var dest = Path.Combine(CacheDir, path.Replace('/', Path.DirectorySeparatorChar));
                    if (!File.Exists(dest) || new FileInfo(dest).Length == 0)
                    {
                        byte[] bytes = null;
                        try { bytes = data.GetFile(path)?.Data; }
                        catch (Exception e) { PluginLog.Warning($"[Bench] failed to read {path}: {e.Message}"); }
                        if (bytes == null) { missing++; continue; }
                        Directory.CreateDirectory(Path.GetDirectoryName(dest));
                        File.WriteAllBytes(dest, bytes);
                    }
                    result.Add(path);
                }
                prepared = result;
                preparedArea = area;
                Status = $"Ready: {result.Count} files ({missing} not found in bench, {skippedRetail} already in retail).";
                PluginLog.Information($"[Bench] {Status}");
            }
            catch (Exception e)
            {
                Status = $"Error: {e.Message}";
                e.Log();
            }
            finally
            {
                busy = false;
            }
        }) { IsBackground = true, Name = "BenchExplorer prepare" }.Start();
    }

    /// <summary>Load button: prepares the scene's files if needed, then loads it on the next frame after that.</summary>
    public static void RequestLoad(BenchScene scene)
    {
        if (!BenchLoader.Ready) { Status = BenchLoader.Error ?? "File loader not ready."; return; }
        pending = scene;
        if (!IsPrepared(scene.Lvb)) Prepare(scene.Lvb);
    }

    static BenchScene pending;

    /// <summary>Called every frame.</summary>
    public static void Update()
    {
        if (clearRedirectsAt != 0 && Environment.TickCount64 >= clearRedirectsAt)
        {
            clearRedirectsAt = 0;
            BenchLoader.ClearRedirects();
        }
        if (pending == null || busy) return;
        var scene = pending;
        pending = null;
        if (IsPrepared(scene.Lvb) && Utils.CanUse()) Load(scene);
    }

    /// <summary>Activates the redirect and loads the bench level through the donor territory.</summary>
    static void Load(BenchScene scene)
    {
        var lvb = scene.Lvb;
        var donorLvb = DonorLvb();
        if (donorLvb == null) { Status = $"Donor territory {C.BenchDonorTerritory} has no level."; return; }

        Deactivate();
        var paths = new Dictionary<string, string>(prepared.Count + 1);
        var excluded = C.BenchExcludeExtensions.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(x => "." + x.TrimStart('.').ToLowerInvariant()).ToHashSet();
        var skipTypes = C.BenchSkipInstanceTypes.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(x => int.TryParse(x, out var t) ? t : -1).Where(x => x >= 0).ToHashSet();
        foreach (var p in prepared)
        {
            if (excluded.Contains(Path.GetExtension(p))) continue;
            var disk = Path.Combine(CacheDir, p.Replace('/', Path.DirectorySeparatorChar));
            var isEventLayout = p.EndsWith("/planevent.lgb") || p.EndsWith("/planlive.lgb");
            if (isEventLayout && !C.BenchLoadEvents && C.BenchHideEvents) disk = StripLayers(disk);
            else if (p.EndsWith(".lgb")) disk = PatchLayout(disk, isEventLayout && !C.BenchLoadEvents, skipTypes) ?? (isEventLayout && !C.BenchLoadEvents ? StripLayers(disk) : disk);
            if (disk != null) paths[p] = disk;
        }
        paths[donorLvb] = Path.Combine(CacheDir, lvb.Replace('/', Path.DirectorySeparatorChar));
        clearRedirectsAt = 0; // a pending clear from an earlier Revert must not wipe this table
        BenchLoader.OnMiss = ServeUnlisted;
        BenchLoader.SetRedirects(paths, CacheDir);
        Active = true;
        var levelDir = lvb[..(lvb.IndexOf("/level/") + 1)];
        // Textures first, then materials: a loose .mdl loads its materials on the file thread and waits for them
        // (and their textures); anything still queued on that thread then deadlocks. Preloaded files are already done.
        bool InScope(string p) => p.StartsWith(levelDir) || p.StartsWith("bgcommon/") || p.StartsWith(AreaOf(lvb) + "common/") || p.StartsWith(AreaOf(lvb) + "shared/");
        BenchLoader.Preload(paths.Keys.Where(p => p.EndsWith(".tex") && InScope(p)).Concat(paths.Keys.Where(p => p.EndsWith(".mtrl") && InScope(p))));

        var l = FFXIVClientStructs.FFXIV.Client.LayoutEngine.LayoutWorld.Instance()->ActiveLayout;
        Gui.UI.SavedZoneState ??= new SavedZoneState(l->TerritoryTypeId, Player.Object.Position);
        Utils.LoadZone(C.BenchDonorTerritory, false, false);
        Player.GameObject->SetPosition(scene.Spawn.X, scene.Spawn.Y, scene.Spawn.Z);
        Status = $"Loaded {scene.Name}";
    }

    /// <summary>
    /// Writes a copy of an .lgb with its layer count set to 0 (an empty but valid layer group).
    /// Used for the NPC/event layouts: bench NPCs that retail does not know crash StandObjectManager.
    /// </summary>
    static string StripLayers(string lgb)
    {
        try
        {
            var data = File.ReadAllBytes(lgb);
            // LGB1 header (12 bytes), then the LGP1 chunk: magic, size, id, name offset, layers offset, layer count (byte 32)
            if (data.Length < 36 || data[0] != 'L' || data[1] != 'G' || data[2] != 'B' || data[12] != 'L' || data[13] != 'G' || data[14] != 'P') return null;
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

    /// <summary>
    /// Rewrites a bench layout (.lgb) so retail can load it:
    /// - removes instances of the types in <paramref name="skipTypes"/> (default: zone exits, which point at blank retail territories);
    /// - with <paramref name="events"/>: NPCs retail doesn't know become a placeholder NPC, unknown event objects an invisible placeholder.
    /// Returns the patched copy, the original path if nothing changed, or null if the file can't be parsed.
    /// </summary>
    static string PatchLayout(string lgb, bool events, HashSet<int> skipTypes)
    {
        try
        {
            var d = File.ReadAllBytes(lgb);
            if (d.Length < 36 || d[0] != 'L' || d[1] != 'G' || d[2] != 'B' || d[12] != 'L' || d[13] != 'G' || d[14] != 'P') return null;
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
            PluginLog.Information($"[Bench] {lgb}: {npcCount} NPCs -> placeholder {C.BenchPlaceholderNpc}, {eobjCount} event objects -> invisible, {removed} instances of skipped types removed");
            return outPath;
        }
        catch (Exception e)
        {
            e.Log();
            return null;
        }
    }

    static readonly object benchLock = new();

    /// <summary>
    /// A file the game asked for that isn't in our list and isn't in retail: take it from the benchmark by that exact path.
    /// Without this, retail shows "Could not locate data files" and the load hangs.
    /// </summary>
    static string ServeUnlisted(string path)
    {
        try
        {
            if (Svc.Data.FileExists(path)) return null;
            byte[] bytes;
            lock (benchLock) bytes = GetBenchData().GetFile(path)?.Data;
            if (bytes == null) return null;
            var dest = Path.Combine(CacheDir, path.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(dest))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                File.WriteAllBytes(dest, bytes);
            }
            return dest;
        }
        catch (Exception e)
        {
            PluginLog.Warning($"[Bench] could not serve {path}: {e.Message}");
            return null;
        }
    }

    /// <summary>Retail EObj with no model, no script and Invisibility 7.</summary>
    const uint PlaceholderEObj = 2000000;

    static long clearRedirectsAt;

    /// <summary>
    /// Stops serving bench files. With <paramref name="delayed"/> (Revert), the redirect stays up for a few seconds so the
    /// bench map can finish unloading; the original zone never asks for bench paths, so this doesn't affect it.
    /// </summary>
    public static void Deactivate(bool delayed = false)
    {
        pending = null;
        if (!Active) return;
        Active = false;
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
        benchData?.Dispose();
        benchData = null;
    }
}

public class BenchScene(string name, string lvb, Vector3? spawn = null)
{
    public string Name = name;
    public string Lvb = lvb;
    public Vector3 Spawn = spawn ?? new(0, 50, 0);
}
