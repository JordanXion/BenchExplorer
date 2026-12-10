// SPDX-License-Identifier: AGPL-3.0-or-later
// See NOTICE.md.

using System.Buffers.Binary;
using System.Globalization;
using System.IO;
using Dalamud.Memory;
using System.Runtime.InteropServices;
using ECommons.GameHelpers;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.System.Framework;
using ClientObjectManager = FFXIVClientStructs.FFXIV.Client.Game.Object.ClientObjectManager;
using GameObjectStruct = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;
using ObjectTargetableFlags = FFXIVClientStructs.FFXIV.Client.Game.Object.ObjectTargetableFlags;

namespace Hyperborea;

public enum ShowcaseKind { None, Npcs, Monsters, Animations }

/// <summary>
/// Grids of what the benchmark ships, spawned as client-side characters (like Brio's) in a retail zone, with clear weather at 13:00:
/// - NPCs: the 163 ENpcBase rows only the benchmark has (looks and gear from its sheets; names aren't in the data);
/// - Monsters: <see cref="BenchModels.Models"/>;
/// - Animations: the 60 new ActionTimeline rows, each looping on the benchmark character of that job.
/// Benchmark files retail lacks are served while a showcase is loaded, like for the benchmark maps.
/// </summary>
public static unsafe class Showcase
{
    /// <summary>The showcase zone (a retail field with a large open spot).</summary>
    public const uint Territory = 1319;
    /// <summary>Grid centre; the player stands south of it, facing north.</summary>
    public static readonly Vector3 Center = new(291, 205.5f, 371);
    public static readonly Vector3 PlayerSpawn = new(285, 205.5f, 445);
    /// <summary>How far behind (north of) the monster grid, and how far up, the giant (m1006) stands.</summary>
    const float GiantDistance = 100, GiantHeight = 100;
    /// <summary>Clear Skies, 13:00 Eorzea time.</summary>
    const byte Weather = 1;
    const int Hour = 13;

    public static ShowcaseKind Kind { get; private set; }
    public static string Status = "";

    record Look(uint Id, int ModelChara, float Scale, byte[] Customize, ulong MainHand, byte MainDye, byte MainDye2,
        ulong OffHand, byte OffDye, byte OffDye2, (uint Model, byte Dye, byte Dye2)[] Gear, ushort Glasses0, ushort Glasses1);

    record Entry(Look Look, string Name, uint Timeline);

    static readonly List<ushort> spawned = [];
    static readonly Dictionary<ushort, uint> loops = [];
    static readonly Dictionary<ushort, string> names = [];
    static ShowcaseKind pending;
    static bool loggedState;
    static long pendingSince;
    static long nextLoop;

    static Look Parse(string s)
    {
        var p = s.Split('|');
        static (ulong, byte, byte) W(string x) { var q = x.Split(':'); return (ulong.Parse(q[0]), byte.Parse(q[1]), byte.Parse(q[2])); }
        var (mh, md, md2) = W(p[4]);
        var (oh, od, od2) = W(p[5]);
        var gear = p[6].Split(' ').Select(x => { var q = x.Split(':'); return (uint.Parse(q[0]), byte.Parse(q[1]), byte.Parse(q[2])); }).ToArray();
        var gl = p[7].Split(':');
        return new(uint.Parse(p[0]), int.Parse(p[1]), float.Parse(p[2], CultureInfo.InvariantCulture), p[3].Split(' ').Select(byte.Parse).ToArray(),
            mh, md, md2, oh, od, od2, gear, ushort.Parse(gl[0]), ushort.Parse(gl[1]));
    }

    static List<Entry> Entries(ShowcaseKind kind)
    {
        var npcs = ShowcaseData.Npcs.Select(Parse).ToList();
        switch (kind)
        {
            case ShowcaseKind.Npcs:
                return npcs.Select(x => new Entry(x, $"NPC {x.Id}", 0)).ToList();
            case ShowcaseKind.Monsters:
                return BenchModels.Models.Select(m => new Entry(new Look(0, m, 1, new byte[26], 0, 0, 0, 0, 0, 0, new (uint, byte, byte)[10], 0, 0), ModelName(m), 0)).ToList();
            case ShowcaseKind.Animations:
                var byId = npcs.ToDictionary(x => x.Id);
                byId[1059570] = Parse(ShowcaseData.Reaper);
                byId[0] = Parse(ShowcaseData.D1090);
                byId[1059565] = Parse(ShowcaseData.Visna);
                // Controls first (front left): retail animations on the reaper stand-in. If these play and the benchmark ones
                // don't, the new rows or their files are the problem; if these don't play either, the playback is.
                return [new Entry(byId[1059570], "CONTROL emote/dance", 700), new Entry(byId[1059570], "CONTROL ability/2km_reaper/abl001", 8350),
                    .. ShowcaseData.Timelines.Select(t => new Entry(byId[t.Actor], Key(t.Values), t.Row))];
        }
        return [];
    }

    static string Key(string values) => values.Split(',')[6];

    /// <summary>A timeline's key as the game reads it from its own copy of the sheet.</summary>
    static string ClientKey(uint rowId)
    {
        var exd = Framework.Instance()->ExdModule;
        var sheet = exd->GetSheetByName("ActionTimeline");
        var row = sheet == null ? null : exd->GetRowBySheetAndRowId(sheet, rowId);
        if (row == null || row->Data == null) return "(no row)";
        var p = row->GetColumnString(KeyColumn).Value;
        return p == null ? "(null)" : Marshal.PtrToStringUTF8((nint)p);
    }

    static string ModelName(int modelChara)
    {
        var row = Svc.Data.GetExcelSheet<Lumina.Excel.Sheets.ModelChara>().GetRowOrDefault((uint)modelChara);
        // The benchmark-only rows are blank in retail's copy Lumina reads; BenchModels has their values.
        return row is { Model: > 0 } r ? $"m{r.Model:D4} b{r.Base:D4} v{r.Variant}" : BenchModels.Describe(modelChara) ?? $"ModelChara {modelChara}";
    }

    /// <summary>Called by <see cref="Bench.Load"/> after the zone load was started: spawns once the zone is up.</summary>
    public static void Begin(ShowcaseKind kind)
    {
        loggedState = false;
        Despawn();
        Kind = kind;
        pending = kind;
        pendingSince = Environment.TickCount64;
        Status = "Waiting for the zone to load...";
    }

    /// <summary>Called every frame.</summary>
    public static void Update()
    {
        if (pending != ShowcaseKind.None)
        {
            var layout = FFXIVClientStructs.FFXIV.Client.LayoutEngine.LayoutWorld.Instance()->ActiveLayout;
            if (Environment.TickCount64 - pendingSince < 3000 || layout == null || layout->TerritoryTypeId != Territory || !Player.Available) return;
            var kind = pending;
            pending = ShowcaseKind.None;
            try { Spawn(kind); }
            catch (Exception e) { e.Log(); Status = $"Spawning failed: {e.Message}"; }
            return;
        }
        if (traceUntil != 0 && Environment.TickCount64 > traceUntil) DumpTrace();
        if (loops.Count == 0 || Environment.TickCount64 < nextLoop) return;
        nextLoop = Environment.TickCount64 + 4000;
        var com = ClientObjectManager.Instance();
        int drawn = 0, playing = 0;
        foreach (var (idx, timeline) in loops)
        {
            var chara = (Character*)com->GetObjectByIndex(idx);
            if (chara == null || chara->GameObject.DrawObject == null) continue;
            drawn++;
            if (chara->Mode != CharacterModes.AnimLock) chara->SetMode(CharacterModes.AnimLock, 0);
            if (chara->Timeline.BaseOverride != timeline) chara->Timeline.BaseOverride = (ushort)timeline;
            var seq = &chara->Timeline.TimelineSequencer;
            var active = false;
            foreach (var id in seq->TimelineIds) if (id == timeline) active = true;
            if (active) playing++;
            seq->PlayTimeline((ushort)timeline);
            if (!loggedState && drawn <= 4)
            {
                PluginLog.Information($"[Bench] showcase anim {timeline}: mode {chara->Mode}, base override {chara->Timeline.BaseOverride}, " +
                    $"slots [{string.Join(",", seq->TimelineIds.ToArray())}], key '{ClientKey(timeline)}'");
            }
        }
        loggedState |= drawn > 0;
        if (Kind == ShowcaseKind.Animations) Status = $"{loops.Count} animations: {playing} of {drawn} drawn characters are playing theirs." + (timelineError == null ? "" : $" ({timelineError})");
    }

    static void Spawn(ShowcaseKind kind)
    {
        var noAnimations = kind == ShowcaseKind.Animations && !PatchTimelines();
        string modError = null;
        if (kind == ShowcaseKind.Animations && !noAnimations) modError = PenumbraLoaded ? AddAnimationMod() : "Penumbra isn't loaded";
        if (kind is ShowcaseKind.Monsters or ShowcaseKind.Animations && !BenchModels.Patch()) Status = "The benchmark monster rows couldn't be added (see the log).";
        var all = Entries(kind);
        // Huge ones stand on their own: offset from the grid centre (x east, y up, z south; BehindGrid adds half the grid's depth
        // northwards) and turn (0 faces south, PI/2 east).
        (Vector3 Offset, bool BehindGrid, float Turn)? Special(Entry e) => kind switch
        {
            ShowcaseKind.Npcs when e.Look.ModelChara == BenchModels.Giant => (new(-2500, 500, 0), false, MathF.PI / 2),
            ShowcaseKind.Animations when e.Name == "mon_sp/m7102/mon_sp006_bm" => (new(0, 0, -20), true, 0),
            _ => null,
        };
        var entries = all.Where(e => Special(e) == null).ToList();
        var specials = all.Where(e => Special(e) != null).ToList();
        var spacing = kind switch { ShowcaseKind.Monsters => 28f, ShowcaseKind.Animations => 14f, _ => 10f };
        var columns = (int)Math.Ceiling(Math.Sqrt(entries.Count * (kind == ShowcaseKind.Animations ? 1.5 : 1)));
        var rows = (int)Math.Ceiling(entries.Count / (double)columns);
        var width = (columns - 1) * spacing;
        var depth = (rows - 1) * spacing;
        var com = ClientObjectManager.Instance();
        var count = 0;
        for (var i = 0; i < entries.Count + specials.Count; i++)
        {
            var e = i < entries.Count ? entries[i] : specials[i - entries.Count];
            var idx = com->CreateBattleCharacter();
            if (idx == 0xFFFFFFFF) { Status = $"Out of character slots after {count} of {all.Count}."; break; }
            var chara = (Character*)com->GetObjectByIndex((ushort)idx);
            if (chara == null) continue;
            spawned.Add((ushort)idx);
            count++;
            var special = Special(e);
            var pos = special is var (offset, behind, _)
                ? Center + offset - (behind ? new Vector3(0, 0, depth / 2) : Vector3.Zero)
                : new Vector3(Center.X - width / 2 + i % columns * spacing, Center.Y, Center.Z + depth / 2 - i / columns * spacing);
            Setup(chara, e, pos, kind == ShowcaseKind.Animations, special?.Turn ?? 0);
            names[(ushort)idx] = e.Name;
            if (e.Timeline != 0)
            {
                loops[(ushort)idx] = e.Timeline;
                // As Brio's "base override": the timeline becomes the character's base animation, so it keeps playing.
                chara->SetMode(CharacterModes.AnimLock, 0);
                chara->Timeline.BaseOverride = (ushort)e.Timeline;
            }
        }
        if (kind == ShowcaseKind.Monsters && BenchModels.Patched)
        {
            // m1006 is a giant: on its own, well behind the grid.
            var idx = com->CreateBattleCharacter();
            var chara = idx == 0xFFFFFFFF ? null : (Character*)com->GetObjectByIndex((ushort)idx);
            if (chara != null)
            {
                spawned.Add((ushort)idx);
                var giant = new Look(0, BenchModels.Giant, 1, new byte[26], 0, 0, 0, 0, 0, 0, new (uint, byte, byte)[10], 0, 0);
                Setup(chara, new Entry(giant, ModelName(BenchModels.Giant), 0), new Vector3(Center.X, Center.Y + GiantHeight, Center.Z - depth / 2 - GiantDistance), false);
            }
        }
        // Stand south of the grid, facing it (north).
        Player.GameObject->SetPosition(PlayerSpawn.X, PlayerSpawn.Y, PlayerSpawn.Z);
        Player.GameObject->SetRotation(MathF.PI);
        var env = FFXIVClientStructs.FFXIV.Client.Graphics.Environment.EnvManager.Instance();
        if (env != null) { env->ActiveWeather = Weather; env->TransitionTime = 0.5f; }
        var time = &Framework.Instance()->ClientTime;
        time->EorzeaTimeOverride = Hour * 3600;
        time->IsEorzeaTimeOverridden = true;
        nextLoop = Environment.TickCount64 + 2000;
        if (kind == ShowcaseKind.Animations) StartTrace();
        if (count == all.Count) Status = $"{count} {kind.ToString().ToLowerInvariant()} spawned.";
        if (noAnimations) { loops.Clear(); Status = $"{count} characters spawned, but the animation rows couldn't be added: {timelineError}"; }
        else if (modError != null) timelineError = modError;
        PluginLog.Information($"[Bench] showcase {kind}: {count} of {all.Count} spawned");
    }

    /// <summary>ModelChara 0, or a special human model (type 1, e.g. Visna's 4928): customize data and gear apply.</summary>
    static bool IsHuman(int modelChara)
        => modelChara == 0 || Svc.Data.GetExcelSheet<Lumina.Excel.Sheets.ModelChara>().GetRowOrDefault((uint)modelChara)?.Type == 1;

    static void Setup(Character* chara, Entry e, Vector3 pos, bool weaponDrawn, float turn = 0)
    {
        var go = (GameObjectStruct*)chara;
        // Start from a valid character (Brio does the same), then put the benchmark look on it.
        chara->CharacterSetup.CopyFromCharacter(Player.Character, CharacterSetupContainer.CopyFlags.None);
        // Copy it onto itself too (as Brio does): Penumbra/Glamourer link a copy to its source, and would otherwise treat these
        // characters as the player (their looks ended up on the player).
        chara->CharacterSetup.CopyFromCharacter(chara, CharacterSetupContainer.CopyFlags.None);
        var l = e.Look;
        chara->ModelContainer.ModelCharaId = l.ModelChara;
        var dd = &chara->DrawData;
        if (IsHuman(l.ModelChara))
        {
            // As an NPC, not a player: the game only renders NPC-only faces (e.g. Hildibrand's and Visna's, 200+) on NPCs.
            go->ObjectKind = FFXIVClientStructs.FFXIV.Client.Game.Object.ObjectKind.BattleNpc;
            for (var i = 0; i < 26; i++) dd->CustomizeData.Data[i] = l.Customize[i];
            for (var s = 0; s < 10; s++)
            {
                var (model, dye, dye2) = l.Gear[s];
                dd->EquipmentModelIds[s] = new EquipmentModelId { Id = (ushort)model, Variant = (byte)(model >> 16), Stain0 = dye, Stain1 = dye2 };
            }
            dd->Weapon(DrawDataContainer.WeaponSlot.MainHand).ModelId = new WeaponModelId { Value = l.MainHand & 0xFFFFFFFFFFFF, Stain0 = l.MainDye, Stain1 = l.MainDye2 };
            dd->Weapon(DrawDataContainer.WeaponSlot.OffHand).ModelId = new WeaponModelId { Value = l.OffHand & 0xFFFFFFFFFFFF, Stain0 = l.OffDye, Stain1 = l.OffDye2 };
            dd->GlassesIds[0] = l.Glasses0;
            dd->GlassesIds[1] = l.Glasses1;
            if (weaponDrawn) chara->Timeline.Flags3 |= 1 << 6;
        }
        else
        {
            for (var s = 0; s < 10; s++) dd->EquipmentModelIds[s] = default;
            dd->Weapon(DrawDataContainer.WeaponSlot.MainHand).ModelId = default;
            dd->Weapon(DrawDataContainer.WeaponSlot.OffHand).ModelId = default;
        }
        if (l.Scale > 0 && l.Scale != 1) go->Scale = l.Scale;
        go->SetPosition(pos.X, pos.Y, pos.Z);
        go->SetRotation(turn); // 0: face south, towards the player; positive turns counter-clockwise (seen from above)
        var bytes = Encoding.UTF8.GetBytes(e.Name + "\0");
        fixed (byte* p = bytes) go->SetName(p);
        go->TargetableStatus |= ObjectTargetableFlags.IsTargetable;
        go->EnableDraw();
    }

    static long traceUntil;
    /// <summary>Human bodies (adults, and children where they exist).</summary>
    static readonly string[] Races = ["0101", "0104", "0201", "0204", "0301", "0401", "0501", "0504", "0601", "0604", "0701", "0704", "0801", "0804", "0901", "1001", "1101", "1104", "1201", "1204", "1301", "1304", "1401", "1404", "1501", "1601", "1701", "1801"];

    /// <summary>Records for 20 s which animation files the game checks for and requests (see showcase-debug.txt).</summary>
    static void StartTrace()
    {
        while (BenchLoader.Trace.TryDequeue(out _)) { }
        BenchLoader.TraceCrc.Clear();
        foreach (var t in ShowcaseData.Timelines)
        {
            var key = Key(t.Values);
            var parts = key.Split('/');
            // ws/bt_2km_emp/ws_s14_bm -> a0001/bt_2km_emp/ws/bt_2km_emp/ws_s14_bm.pap; others -> a0001/bt_common/<key>.pap
            var folder = parts.Length >= 3 && parts[0] == "ws" ? parts[1] : "bt_common";
            BenchLoader.TraceCrc[BenchLoader.Crc64($"chara/action/{key}.tmb")] = $"chara/action/{key}.tmb";
            foreach (var r in Races)
            {
                var pap = $"chara/human/c{r}/animation/a0001/{folder}/{key}.pap";
                BenchLoader.TraceCrc[BenchLoader.Crc64(pap)] = pap;
            }
        }
        BenchLoader.TraceFilter = k => k.EndsWith(".pap") || k.EndsWith(".tmb") || k.Contains("_bm");
        traceUntil = Environment.TickCount64 + 20000;
    }

    static void DumpTrace()
    {
        traceUntil = 0;
        BenchLoader.TraceFilter = null;
        var lines = BenchLoader.Trace.ToList();
        // What Penumbra says the bastion and zephyr characters have loaded (game path <- file), drawn or not.
        try
        {
            if (PenumbraLoaded)
            {
                var com = ClientObjectManager.Instance();
                var picks = loops.Where(x => names.TryGetValue(x.Key, out var n) && (n.Contains("mko") || n.Contains("zephyr") || n.Contains("zph"))).ToList();
                var indexes = new List<ushort>();
                foreach (var (idx, _) in picks)
                {
                    var go = (GameObjectStruct*)com->GetObjectByIndex(idx);
                    if (go == null) continue;
                    indexes.Add(go->ObjectIndex);
                    lines.Add($"character {names[idx]}: object {go->ObjectIndex}, draw object {(go->DrawObject == null ? "none" : "yes")}, ready to draw {go->IsReadyToDraw()}");
                }
                var result = Svc.PluginInterface.GetIpcSubscriber<ushort[], Dictionary<string, HashSet<string>>?[]>("Penumbra.GetGameObjectResourcePaths")
                    .InvokeFunc([.. indexes]);
                for (var i = 0; i < indexes.Count && i < result.Length; i++)
                {
                    lines.Add($"--- object {indexes[i]} resources ---");
                    if (result[i] == null) { lines.Add("  (none)"); continue; }
                    foreach (var (file, gamePaths) in result[i])
                        lines.Add($"  {string.Join(", ", gamePaths)} <- {file}");
                }
            }
        }
        catch (Exception e) { lines.Add($"Penumbra resource query failed: {e.Message}"); }
        try
        {
            File.AppendAllText(Path.Combine(Svc.PluginInterface.GetPluginConfigDirectory(), "showcase-debug.txt"),
                $"\n--- 20 s trace: {lines.Count} entries ---\n" + string.Join("\n", lines.Distinct()) + "\n");
        }
        catch { }
    }

    public static void Despawn()
    {
        RemoveAnimationMod();
        if (traceUntil != 0) DumpTrace();
        pending = ShowcaseKind.None;
        if (Kind != ShowcaseKind.None) Framework.Instance()->ClientTime.IsEorzeaTimeOverridden = false;
        loops.Clear();
        names.Clear();
        if (spawned.Count == 0) { Kind = ShowcaseKind.None; return; }
        var com = ClientObjectManager.Instance();
        foreach (var idx in spawned)
        {
            if (com->GetObjectByIndex(idx) != null) com->DeleteObjectByIndex(idx, 0);
        }
        spawned.Clear();
        Kind = ShowcaseKind.None;
    }

    // ActionTimeline rows: retail has the row IDs, blank. Rows are 24 bytes; the non-string columns are written in place. The key
    // (a string) can't be: the game keeps strings next to their row and only reaches 16 MB from it, and there's no room there.
    // Instead the game's string readers are hooked to return our keys for our rows; the rows keep their own (empty) key field.
    static readonly (string Type, int Offset)[] TimelineLayout =
    [
        ("u8", 8), ("u8", 9), ("b0", 20), ("u8", 10), ("u8", 11), ("u8", 12), ("str", 0), ("u8", 13), ("u16", 4), ("u8", 14), ("u8", 15),
        ("u8", 16), ("u16", 6), ("b1", 20), ("b2", 20), ("u8", 17), ("b3", 20), ("b4", 20), ("b5", 20), ("u8", 18), ("u8", 19), ("b6", 20),
    ];
    const int TimelineRowSize = 24;
    const uint KeyColumn = 6;
    const int KeyOffset = 0;
    static readonly Dictionary<uint, byte[]> timelineOriginals = [];
    static bool timelinesFailed;
    static string timelineError;
    /// <summary>Key column address of each patched row -> our copy of its key.</summary>
    static readonly System.Collections.Concurrent.ConcurrentDictionary<nint, nint> keyStrings = new();

    delegate nint ResolveStringDelegate(nint columnPtr);
    delegate nint GetColumnStringDelegate(nint row, uint column);
    static Dalamud.Hooking.Hook<ResolveStringDelegate> resolveStringHook;
    static Dalamud.Hooking.Hook<GetColumnStringDelegate> getColumnStringHook;

    static nint ResolveStringDetour(nint columnPtr)
        => keyStrings.TryGetValue(columnPtr, out var key) ? key : resolveStringHook.Original(columnPtr);

    static nint GetColumnStringDetour(nint row, uint column)
    {
        if (column == KeyColumn && row != 0 && keyStrings.TryGetValue((nint)((FFXIVClientStructs.FFXIV.Component.Excel.ExcelRow*)row)->Data + KeyOffset, out var key)) return key;
        return getColumnStringHook.Original(row, column);
    }

    static string Hex(byte* p, int n) => Convert.ToHexString(new ReadOnlySpan<byte>(p, n));

    static bool PatchTimelines()
    {
        if (timelineOriginals.Count == ShowcaseData.Timelines.Length) return true;
        if (timelinesFailed) return false;
        var debug = new StringBuilder();
        try
        {
            if (!BenchModels.Patch()) throw new Exception("sheet byte order unknown");
            var exd = Framework.Instance()->ExdModule;
            var sheet = exd->GetSheetByName("ActionTimeline");
            if (sheet == null) throw new Exception("ActionTimeline sheet not found");
            resolveStringHook ??= Svc.Hook.HookFromAddress<ResolveStringDelegate>((nint)FFXIVClientStructs.FFXIV.Component.Excel.ExcelRow.Addresses.ResolveStringColumnIndirection.Value, ResolveStringDetour);
            getColumnStringHook ??= Svc.Hook.HookFromAddress<GetColumnStringDelegate>((nint)FFXIVClientStructs.FFXIV.Component.Excel.ExcelRow.Addresses.GetColumnString.Value, GetColumnStringDetour);
            resolveStringHook.Enable();
            getColumnStringHook.Enable();

            var failures = 0;
            foreach (var t in ShowcaseData.Timelines)
            {
                var row = exd->GetRowBySheetAndRowId(sheet, t.Row);
                if (row == null || row->Data == null) throw new Exception($"ActionTimeline row {t.Row} not found");
                var data = (byte*)row->Data;
                var original = new Span<byte>(data, TimelineRowSize).ToArray();
                timelineOriginals[t.Row] = original;
                var key = Key(t.Values);
                var bytes = Encoding.UTF8.GetBytes(key + "\0");
                var copy = Marshal.AllocHGlobal(bytes.Length); // kept for the session: the game may hold on to it
                Marshal.Copy(bytes, 0, copy, bytes.Length);
                keyStrings[(nint)data + KeyOffset] = copy;
                // Same row, own key field kept (it points at the row's empty string).
                BenchModels.WriteRow(data, EncodeTimeline(t.Values, BitConverter.ToUInt32(original, KeyOffset), big: false));
                var back = row->GetColumnString(KeyColumn).Value;
                var backText = back == null ? null : Marshal.PtrToStringUTF8((nint)back);
                if (backText != key) failures++;
                if (t.Row == ShowcaseData.Timelines[0].Row) debug.AppendLine($"row {t.Row}: [-16, +64) {Hex(data - 16, 80)}, key reads back as '{backText}'");
            }
            debug.AppendLine($"{ShowcaseData.Timelines.Length - failures} of {ShowcaseData.Timelines.Length} keys read back through the game's accessor");
            PluginLog.Information($"[Bench] ActionTimeline: {ShowcaseData.Timelines.Length} benchmark rows patched, {failures} keys don't read back");
            if (failures > 0) timelineError = $"{failures} keys don't read back (see showcase-debug.txt)";
            return true;
        }
        catch (Exception e)
        {
            timelinesFailed = true;
            timelineError = e.Message;
            debug.AppendLine($"failed: {e.Message}");
            PluginLog.Error($"[Bench] ActionTimeline patch failed: {e.Message}");
            RestoreTimelines();
            return false;
        }
        finally
        {
            try { File.WriteAllText(Path.Combine(Svc.PluginInterface.GetPluginConfigDirectory(), "showcase-debug.txt"), debug.ToString()); } catch { }
        }
    }

    static byte[] EncodeTimeline(string values, uint keyOffset, bool big)
    {
        var v = values.Split(',');
        if (v.Length != TimelineLayout.Length) throw new Exception($"expected {TimelineLayout.Length} columns, got {v.Length}");
        var b = new byte[TimelineRowSize];
        for (var i = 0; i < v.Length; i++)
        {
            var (type, at) = TimelineLayout[i];
            var s = b.AsSpan(at);
            switch (type)
            {
                case "u8": b[at] = byte.Parse(v[i], CultureInfo.InvariantCulture); break;
                case "u16":
                    var u = ushort.Parse(v[i], CultureInfo.InvariantCulture);
                    if (big) BinaryPrimitives.WriteUInt16BigEndian(s, u); else BinaryPrimitives.WriteUInt16LittleEndian(s, u);
                    break;
                case "str":
                    if (big) BinaryPrimitives.WriteUInt32BigEndian(s, keyOffset); else BinaryPrimitives.WriteUInt32LittleEndian(s, keyOffset);
                    break;
                default:
                    if (bool.Parse(v[i])) b[at] |= (byte)(1 << (type[1] - '0'));
                    break;
            }
        }
        return b;
    }

    static void RestoreTimelines()
    {
        try
        {
            if (timelineOriginals.Count > 0)
            {
                var exd = Framework.Instance()->ExdModule;
                var sheet = exd->GetSheetByName("ActionTimeline");
                foreach (var (rowId, bytes) in timelineOriginals)
                {
                    var row = exd->GetRowBySheetAndRowId(sheet, rowId);
                    if (row == null || row->Data == null) continue;
                    BenchModels.WriteRow((byte*)row->Data, bytes);
                }
            }
        }
        catch (Exception e) { PluginLog.Error($"[Bench] ActionTimeline restore failed: {e.Message}"); }
        timelineOriginals.Clear();
        keyStrings.Clear(); // the copies themselves stay allocated (tiny; the game may still point at them)
        resolveStringHook?.Dispose();
        resolveStringHook = null;
        getColumnStringHook?.Dispose();
        getColumnStringHook = null;
    }

    // Body animations (.pap) are loaded by game code that requests the files inline, past the file hooks used for everything
    // else; Penumbra rewrites that code. So they're given to Penumbra as a temporary mod while the animation grid is loaded.
    const string PenumbraTag = "BenchExplorer showcase";
    const int PenumbraPriority = 99;
    static bool penumbraModActive;

    public static bool PenumbraLoaded => Svc.PluginInterface.InstalledPlugins.Any(p => p.InternalName == "Penumbra" && p.IsLoaded);

    static string AddAnimationMod()
    {
        var map = new Dictionary<string, string>();
        foreach (var path in ShowcaseAnimationFiles.Paths)
        {
            if (Svc.Data.FileExists(path)) continue;
            var disk = Bench.ServeFile(path);
            if (disk == null) continue;
            map[path] = disk;
        }
        // The benchmark has most of these for one body only (mostly c0101; bastion's stances only for c0901), and every body
        // the grid uses needs them: give each body that lacks one the c0101 version, or else any other body's.
        var byRest = new Dictionary<string, string>();
        foreach (var (path, disk) in map.OrderBy(x => x.Key.StartsWith("chara/human/c0101/") ? 0 : 1))
        {
            if (!path.StartsWith("chara/human/c") || path.Length < 18) continue;
            byRest.TryAdd(path[17..], disk); // after "chara/human/cXXXX"
        }
        foreach (var (rest, disk) in byRest)
        {
            foreach (var r in Races)
            {
                var other = $"chara/human/c{r}{rest}";
                if (!map.ContainsKey(other) && !Svc.Data.FileExists(other)) map[other] = disk;
            }
        }
        try
        {
            var ec = Svc.PluginInterface.GetIpcSubscriber<string, Dictionary<string, string>, string, int, int>("Penumbra.AddTemporaryModAll.V5")
                .InvokeFunc(PenumbraTag, map, "", PenumbraPriority);
            penumbraModActive = ec == 0;
            PluginLog.Information($"[Bench] Penumbra temporary mod: {map.Count} animation files, result {ec}");
            return ec == 0 ? null : $"Penumbra refused the animation files (error {ec})";
        }
        catch (Exception e)
        {
            return $"Penumbra call failed: {e.Message}";
        }
    }

    static void RemoveAnimationMod()
    {
        if (!penumbraModActive) return;
        penumbraModActive = false;
        try { Svc.PluginInterface.GetIpcSubscriber<string, int, int>("Penumbra.RemoveTemporaryModAll.V5").InvokeFunc(PenumbraTag, PenumbraPriority); }
        catch (Exception e) { PluginLog.Warning($"[Bench] removing the Penumbra temporary mod failed: {e.Message}"); }
    }

    public static void Dispose()
    {
        Despawn();
        RestoreTimelines();
    }
}
