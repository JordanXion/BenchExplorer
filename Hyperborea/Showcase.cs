// SPDX-License-Identifier: AGPL-3.0-or-later
// See NOTICE.md.

using System.Buffers.Binary;
using System.Globalization;
using System.IO;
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
        if (count == all.Count) Status = $"{count} {kind.ToString().ToLowerInvariant()} spawned.";
        if (noAnimations) { loops.Clear(); Status = $"{count} characters spawned, but the animation rows couldn't be added: {timelineError}"; }
        PluginLog.Information($"[Bench] showcase {kind}: {count} of {all.Count} spawned");
    }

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
        if (l.ModelChara == 0)
        {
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

    public static void Despawn()
    {
        pending = ShowcaseKind.None;
        if (Kind != ShowcaseKind.None) Framework.Instance()->ClientTime.IsEorzeaTimeOverridden = false;
        loops.Clear();
        if (spawned.Count == 0) { Kind = ShowcaseKind.None; return; }
        var com = ClientObjectManager.Instance();
        foreach (var idx in spawned)
        {
            if (com->GetObjectByIndex(idx) != null) com->DeleteObjectByIndex(idx, 0);
        }
        spawned.Clear();
        Kind = ShowcaseKind.None;
    }

    // ActionTimeline rows: retail has the row IDs, blank. Rows are 24 bytes; Key is a string, stored as an offset from the
    // end of the row's fixed data, so the keys go in a block allocated above the sheet data.
    static readonly (string Type, int Offset)[] TimelineLayout =
    [
        ("u8", 8), ("u8", 9), ("b0", 20), ("u8", 10), ("u8", 11), ("u8", 12), ("str", 0), ("u8", 13), ("u16", 4), ("u8", 14), ("u8", 15),
        ("u8", 16), ("u16", 6), ("b1", 20), ("b2", 20), ("u8", 17), ("b3", 20), ("b4", 20), ("b5", 20), ("u8", 18), ("u8", 19), ("b6", 20),
    ];
    const int TimelineRowSize = 24;
    const uint KeyColumn = 6;
    const int KeyOffset = 0;
    static nint stringBase = TimelineRowSize;
    static readonly Dictionary<uint, byte[]> timelineOriginals = [];
    static nint keyBlock;
    static readonly Dictionary<uint, (int Offset, byte[] Bytes)> timelineSizes = [];

    static string Hex(byte* p, int n) => Convert.ToHexString(new ReadOnlySpan<byte>(p, n));
    static bool timelinesFailed;
    static string timelineError;

    [DllImport("kernel32.dll")] static extern nint VirtualAlloc(nint address, nuint size, uint type, uint protect);
    [DllImport("kernel32.dll")] static extern bool VirtualFree(nint address, nuint size, uint type);

    static bool PatchTimelines()
    {
        if (timelineOriginals.Count == ShowcaseData.Timelines.Length) return true;
        if (timelinesFailed) return false;
        try
        {
            if (!BenchModels.Patch() || BenchModels.BigEndian is not bool big) throw new Exception("sheet byte order unknown");
            var exd = Framework.Instance()->ExdModule;
            var sheet = exd->GetSheetByName("ActionTimeline");
            if (sheet == null) throw new Exception("ActionTimeline sheet not found");
            uint U32(byte* p) => big ? BinaryPrimitives.ReadUInt32BigEndian(new ReadOnlySpan<byte>(p, 4)) : *(uint*)p;
            // Where strings live: ask the game for row 1's key ("battle/battle_start") and measure it against the stored offset.
            var check = exd->GetRowBySheetAndRowId(sheet, 1);
            if (check == null || check->Data == null) throw new Exception("ActionTimeline row 1 not found");
            var checkData = (byte*)check->Data;
            var column = (byte*)check->GetColumnPtr(KeyColumn);
            var keyPtr = (byte*)check->GetColumnString(KeyColumn).Value;
            var checkKey = keyPtr == null ? null : Marshal.PtrToStringUTF8((nint)keyPtr);
            PluginLog.Information($"[Bench] ActionTimeline row 1: data {(nint)checkData:X}, key column +{column - checkData}, " +
                $"key at +{keyPtr - checkData} '{checkKey}', stored offset {(column == null ? 0 : U32(column))} ({(column == null ? "" : Convert.ToHexString(new ReadOnlySpan<byte>(column, 4)))})");
            if (checkKey != "battle/battle_start") throw new Exception($"row 1 key reads as '{checkKey}'");
            if (column != checkData + KeyOffset) throw new Exception($"key column at +{column - checkData}, expected +{KeyOffset}");
            // String base relative to the row data (Lumina: the end of the fixed-size data).
            stringBase = (nint)(keyPtr - checkData) - (nint)U32(column);
            var debug = new StringBuilder();
            debug.AppendLine($"row 1: data {(nint)checkData:X}, string base +{stringBase}, key at +{keyPtr - checkData}, stored offset {U32(column)}");
            debug.AppendLine($"row 1 [-16, +64): {Hex(checkData - 16, 80)}");
            // In the .exd file each row's data follows a header: u32 data size, u16 sub-row count (big-endian). If the game bounds
            // string offsets by that size, a key outside the row reads as empty: find the size field from row 1 to raise ours.
            var keyEnd = (uint)(keyPtr - checkData) + (uint)Encoding.UTF8.GetByteCount(checkKey) + 1;
            int? sizeAt = null; bool sizeBig = false;
            foreach (var off in new[] { -6, -8, -4 })
            {
                var be = BinaryPrimitives.ReadUInt32BigEndian(new ReadOnlySpan<byte>(checkData + off, 4));
                var le = *(uint*)(checkData + off);
                if (be >= keyEnd && be <= keyEnd + 8) { sizeAt = off; sizeBig = true; break; }
                if (le >= keyEnd && le <= keyEnd + 8) { sizeAt = off; sizeBig = false; break; }
            }
            debug.AppendLine($"row 1 key ends at +{keyEnd}; size field: {(sizeAt is int o ? $"{o} ({(sizeBig ? "big" : "little")}-endian)" : "not found")}");

            var rows = new List<(uint Row, nint Data)>();
            foreach (var t in ShowcaseData.Timelines)
            {
                var row = exd->GetRowBySheetAndRowId(sheet, t.Row);
                if (row == null || row->Data == null) throw new Exception($"ActionTimeline row {t.Row} not found");
                rows.Add((t.Row, (nint)row->Data));
            }
            // The key block has to sit above every row's data, within 4 GB (offsets are unsigned 32-bit).
            var keys = ShowcaseData.Timelines.Select(t => Encoding.UTF8.GetBytes(Key(t.Values) + "\0")).ToArray();
            var size = (nuint)(keys.Sum(k => k.Length) + 0x1000);
            var start = (rows.Max(r => r.Data) + stringBase + 0x10000) & ~0xFFFF;
            for (nint a = start; keyBlock == 0 && a < start + 0x7FFF0000; a += 0x10000)
                keyBlock = VirtualAlloc(a, size, 0x3000 /* commit | reserve */, 0x04 /* read/write */);
            if (keyBlock == 0) throw new Exception("no memory for the timeline keys near the sheet data");

            var at = 0;
            var readBackFailures = 0;
            for (var i = 0; i < ShowcaseData.Timelines.Length; i++)
            {
                var (rowId, data) = rows[i];
                Marshal.Copy(keys[i], 0, keyBlock + at, keys[i].Length);
                var offset = (uint)(keyBlock + at - (data + stringBase));
                at += keys[i].Length;
                var bytes = EncodeTimeline(ShowcaseData.Timelines[i].Values, offset, big);
                if (i == 0) debug.AppendLine($"row {rowId} before [-16, +64): {Hex((byte*)data - 16, 80)}");
                timelineOriginals[rowId] = new Span<byte>((byte*)data, TimelineRowSize).ToArray();
                if (sizeAt is int so)
                {
                    var p = (byte*)data + so;
                    timelineSizes[rowId] = (so, new Span<byte>(p, 4).ToArray());
                    var newSize = new byte[4];
                    var end = (uint)(offset + stringBase + keys[i].Length);
                    if (sizeBig) BinaryPrimitives.WriteUInt32BigEndian(newSize, end); else BinaryPrimitives.WriteUInt32LittleEndian(newSize, end);
                    BenchModels.WriteRow(p, newSize);
                }
                BenchModels.WriteRow((byte*)data, bytes);
                var written = exd->GetRowBySheetAndRowId(sheet, rowId);
                var backPtr = written->GetColumnString(KeyColumn).Value;
                var back = backPtr == null ? null : Marshal.PtrToStringUTF8((nint)backPtr);
                if (i == 0) debug.AppendLine($"row {rowId} after [-16, +64): {Hex((byte*)data - 16, 80)}, offset {offset}, key reads back as '{back}'");
                if (back != Key(ShowcaseData.Timelines[i].Values)) readBackFailures++;
            }
            debug.AppendLine($"{readBackFailures} of {rows.Count} keys don't read back through the game's accessor");
            File.WriteAllText(Path.Combine(Svc.PluginInterface.GetPluginConfigDirectory(), "showcase-debug.txt"), debug.ToString());
            // Not fatal: the game may read keys another way. Playback shows whether it works.
            if (readBackFailures > 0) timelineError = $"{readBackFailures} keys don't read back (see showcase-debug.txt); trying anyway";
            PluginLog.Information($"[Bench] ActionTimeline: {rows.Count} benchmark rows patched");
            return true;
        }
        catch (Exception e)
        {
            timelinesFailed = true;
            timelineError = e.Message;
            PluginLog.Error($"[Bench] ActionTimeline patch failed: {e.Message}");
            RestoreTimelines();
            return false;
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
                    if (timelineSizes.TryGetValue(rowId, out var size)) BenchModels.WriteRow((byte*)row->Data + size.Offset, size.Bytes);
                }
            }
        }
        catch (Exception e) { PluginLog.Error($"[Bench] ActionTimeline restore failed: {e.Message}"); }
        timelineOriginals.Clear();
        timelineSizes.Clear();
        if (keyBlock != 0) { VirtualFree(keyBlock, 0, 0x8000 /* release */); keyBlock = 0; }
    }

    public static void Dispose()
    {
        Despawn();
        RestoreTimelines();
    }
}
