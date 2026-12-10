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
/// - Animations: every new animation, in categories (<see cref="Categories"/>), one category's grid at a time (switched in the
///   window without reloading): the 60 new ActionTimeline rows, each looping on the benchmark character of that job; the body
///   animations of the benchmark's cutscenes; and the other new body animations (<see cref="ShowcaseData.NewAnimations"/>).
///   A browser plays any of them, one at a time, on a character in front of the player.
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

    /// <summary>A character and the timeline it loops; with <paramref name="Timelines"/>, it cycles through those instead, each for its Ms.</summary>
    record Entry(Look Look, string Name, uint Timeline, uint[] Timelines = null, int[] Ms = null, bool Drawn = false);

    /// <summary>What a character loops: timeline <c>T[I]</c>, replayed (or, with several, the next one played) every <c>Ms[I]</c> ms.</summary>
    class Loop(uint[] t, int[] ms)
    {
        public readonly uint[] T = t;
        public readonly int[] Ms = ms;
        public int I;
        public long Next;
        public uint Current => T[I];
    }

    static readonly List<ushort> spawned = [];
    static readonly Dictionary<ushort, Loop> loops = [];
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

    /// <summary>
    /// Every showcase needs Penumbra (see <see cref="AddAnimationMod"/>): the animations' files, and for all of them the
    /// benchmark's gear model entries (<see cref="GearMeta"/>), without which new gear made for one body goes missing.
    /// </summary>
    public static bool NeedsPenumbra(ShowcaseKind kind) => kind is ShowcaseKind.Npcs or ShowcaseKind.Monsters or ShowcaseKind.Animations;

    static List<Entry> Entries(ShowcaseKind kind)
    {
        var npcs = ShowcaseData.Npcs.Select(Parse).ToList();
        switch (kind)
        {
            case ShowcaseKind.Npcs:
                return npcs.Select(x => new Entry(x, $"NPC {x.Id}", 0)).ToList();
            case ShowcaseKind.Monsters:
                return BenchModels.Models.Select(m => new Entry(new Look(0, m, 1, new byte[26], 0, 0, 0, 0, 0, 0, new (uint, byte, byte)[10], 0, 0), ModelName(m), 0)).ToList();
        }
        return [];
    }

    /// <summary>The 60 new ActionTimeline rows on the benchmark characters of their jobs (two retail controls first).</summary>
    static List<Entry> ActionEntries(List<Look> npcs)
    {
        {
                var byId = npcs.ToDictionary(x => x.Id);
                byId[1059570] = Parse(ShowcaseData.Reaper);
                byId[0] = Parse(ShowcaseData.D1090);
                byId[1059565] = Parse(ShowcaseData.Visna);
                // Controls first (front left): retail animations on the reaper stand-in. If these play and the benchmark ones
                // don't, the new rows or their files are the problem; if these don't play either, the playback is.
                PlanLimitBreak();
                var plainVisna = byId[1059565] with { ModelChara = 0 };
                return [new Entry(byId[1059570], "CONTROL emote/dance", 700), new Entry(byId[1059570], "CONTROL ability/2km_reaper/abl001", 8350),
                    .. ShowcaseData.Timelines.Select(t => limitBreak.TryGetValue(Key(t.Values), out var lb)
                        ? new Entry(plainVisna, $"{Key(t.Values)} = {lb.Shot}", t.Row, Ms: [lb.Ms])
                        : new Entry(byId[t.Actor], Key(t.Values), t.Row))];
        }
    }

    /// <summary>The animation map's categories, each a grid of its own; "Job actions" first.</summary>
    static readonly List<(string Name, List<Entry> Entries)> Categories = [];
    const string JobActions = "Job actions";
    public static int Category { get; private set; }

    /// <summary>Category of a new animation (by its name; sets by their first one's).</summary>
    static string CategoryOf(string name)
    {
        string[] abilities = ["cbbm_abl", "cbbm_mgc", "cbbm_ws", "cbbm_pvp", "cbbp_", "cbnm_mgc"];
        if (name.StartsWith("cbem_") || name.StartsWith("cbep_")) return "Emotes";
        if (abilities.Any(name.StartsWith)) return "Abilities & spells";
        if (name.StartsWith("cbbm_human_sp") || name.StartsWith("cbbm_pc_cnt")
            || name.StartsWith("cbfm_") && !name.StartsWith("cbfm_cut_pc") && !name.StartsWith("cbfm_move") && !name.StartsWith("cbfm_swo"))
            return "NPC poses & idles";
        return "Other";
    }

    /// <summary>Fills <see cref="Categories"/> (and the rows and files of the animations that get keys of their own).</summary>
    static void BuildCategories()
    {
        var npcs = ShowcaseData.Npcs.Select(Parse).ToList();
        Categories.Clear();
        Categories.Add((JobActions, ActionEntries(npcs)));
        Categories.Add(("Cutscenes", CutsceneEntries(npcs)));
        foreach (var g in NewEntries(npcs).GroupBy(e => CategoryOf(e.Name)).OrderBy(g => g.Key == "Other" ? 1 : 0))
            Categories.Add((g.Key, g.ToList()));
    }

    static string Key(string values) => values.Split(',')[6];

    /// <summary>
    /// The animation grid's rows. Bastion's (mko) lose their weapon timeline (column 8): with one, the bastion turned invisible
    /// (tests: its offhand gun-shield with a weapon timeline hides it).
    /// </summary>
    static List<(uint Row, string Values)> AnimationRows() => ShowcaseData.Timelines.Select(t =>
    {
        if (limitBreak.TryGetValue(Key(t.Values), out var lb))
        {
            var c = PlainTemplate();
            c[6] = lb.Key;
            return (t.Row, string.Join(",", c));
        }
        if (!Key(t.Values).Contains("mko")) return (t.Row, t.Values);
        var v = t.Values.Split(',');
        v[8] = "0";
        return (t.Row, string.Join(",", v));
    }).ToList();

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
        AuditTick();
        var now = Environment.TickCount64;
        if (loops.Count == 0 || now < nextLoop) return;
        nextLoop = now + 250;
        var com = ClientObjectManager.Instance();
        int drawn = 0, playing = 0;
        foreach (var (idx, loop) in loops)
        {
            var chara = (Character*)com->GetObjectByIndex(idx);
            if (chara == null || chara->GameObject.DrawObject == null) continue;
            drawn++;
            var replay = now >= loop.Next;
            if (replay && loop.Next != 0 && loop.T.Length > 1) loop.I = (loop.I + 1) % loop.T.Length;
            var timeline = loop.Current;
            if (chara->Mode != CharacterModes.AnimLock) chara->SetMode(CharacterModes.AnimLock, 0);
            if (chara->Timeline.BaseOverride != timeline) chara->Timeline.BaseOverride = (ushort)timeline;
            var seq = &chara->Timeline.TimelineSequencer;
            var active = false;
            foreach (var id in seq->TimelineIds) if (id == timeline) active = true;
            if (active) playing++;
            if (!replay) continue;
            seq->PlayTimeline((ushort)timeline);
            loop.Next = now + loop.Ms[loop.I];
            if (!loggedState && drawn <= 4)
            {
                PluginLog.Information($"[Bench] showcase anim {timeline}: mode {chara->Mode}, base override {chara->Timeline.BaseOverride}, " +
                    $"slots [{string.Join(",", seq->TimelineIds.ToArray())}], key '{ClientKey(timeline)}'");
            }
        }
        loggedState |= drawn > 0;
        if (NeedsPenumbra(Kind) && timelineError != null) Status = timelineError;
    }

    static void Spawn(ShowcaseKind kind)
    {
        if (kind != ShowcaseKind.Npcs && !BenchModels.Patch()) Status = "The benchmark monster rows couldn't be added (see the log).";
        cutsceneRows.Clear();
        cutsceneFiles.Clear();
        browser.Clear();
        Categories.Clear();
        noAnimations = false;
        string modError = null;
        if (kind == ShowcaseKind.Animations)
        {
            // Everything is set up now (rows, files), so grids and the browser switch without a reload.
            freeRows = FreeRows();
            BuildCategories();
            foreach (var (name, list) in Categories)
                foreach (var e in list)
                    if (!e.Name.StartsWith("CONTROL")) browser.Add((name, e));
            noAnimations = !PatchTimelines([.. AnimationRows(), .. cutsceneRows]);
            if (!noAnimations) modError = PenumbraLoaded ? AddAnimationMod(cutsceneFiles) : "Penumbra isn't loaded";
            StartTrace();
            ShowAllEffects();
        }
        // The other maps need the benchmark's resident animations too: without its new weapons' idle animations (w3202/w3252),
        // a bastion isn't drawn at all.
        else modError = PenumbraLoaded ? AddAnimationMod(null) : "Penumbra isn't loaded";
        Category = 0;
        SpawnGrid(kind == ShowcaseKind.Animations ? Categories[0].Entries : Entries(kind), kind, kind == ShowcaseKind.Animations ? JobActions : null);
        // Stand south of the grid, facing it (north).
        Player.GameObject->SetPosition(PlayerSpawn.X, PlayerSpawn.Y, PlayerSpawn.Z);
        Player.GameObject->SetRotation(MathF.PI);
        var env = FFXIVClientStructs.FFXIV.Client.Graphics.Environment.EnvManager.Instance();
        if (env != null) { env->ActiveWeather = Weather; env->TransitionTime = 0.5f; }
        var time = &Framework.Instance()->ClientTime;
        time->EorzeaTimeOverride = Hour * 3600;
        time->IsEorzeaTimeOverridden = true;
        if (modError != null) { timelineError = modError; Status = modError; }
    }

    static bool noAnimations;

    /// <summary>Swaps the animation map's grid for category <paramref name="c"/> (the browser's character stays).</summary>
    public static void ShowCategory(int c)
    {
        if (Kind != ShowcaseKind.Animations || c < 0 || c >= Categories.Count) return;
        if (AuditRunning && c != auditCategory) return; // the audit steps through them itself
        var com = ClientObjectManager.Instance();
        foreach (var idx in spawned.Where(i => i != browserSlot).ToList())
        {
            if (com->GetObjectByIndex(idx) != null) com->DeleteObjectByIndex(idx, 0);
            spawned.Remove(idx);
            loops.Remove(idx);
            names.Remove(idx);
        }
        Category = c;
        SpawnGrid(Categories[c].Entries, Kind, Categories[c].Name);
    }

    static void SpawnGrid(List<Entry> all, ShowcaseKind kind, string category)
    {
        // Huge ones stand on their own: offset from the grid centre (x east, y up, z south; BehindGrid adds half the grid's depth
        // northwards) and turn (0 faces south, PI/2 east).
        (Vector3 Offset, bool BehindGrid, float Turn)? Special(Entry e) =>
            e.Look.ModelChara == BenchModels.Giant && kind != ShowcaseKind.Monsters ? (new(-2500, 500, 0), false, MathF.PI / 2)
            : e.Name == "mon_sp/m7102/mon_sp006_bm" ? (new(0, 0, -20), true, 0)
            : null;
        var entries = all.Where(e => Special(e) == null).ToList();
        var specials = all.Where(e => Special(e) != null).ToList();
        var spacing = kind switch { ShowcaseKind.Monsters => 28f, ShowcaseKind.Animations => 14f, _ => 10f };
        var columns = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(entries.Count * (kind == ShowcaseKind.Animations ? 1.5 : 1))));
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
            Setup(chara, e, pos, category == JobActions || e.Drawn, special?.Turn ?? 0);
            names[(ushort)idx] = e.Name;
            if (e.Timeline != 0 && !noAnimations)
            {
                loops[(ushort)idx] = new Loop(e.Timelines ?? [e.Timeline], e.Ms ?? [4000]);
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
        nextLoop = Environment.TickCount64 + 2000;
        if (count == all.Count) Status = kind == ShowcaseKind.Animations ? "" : $"{count} {kind.ToString().ToLowerInvariant()} spawned.";
        if (noAnimations) Status = $"{count} characters spawned, but the animation rows couldn't be added: {timelineError}";
        PluginLog.Information($"[Bench] showcase {kind} {category}: {count} of {all.Count} spawned");
    }

    /// <summary>
    /// The weapon (model id: set, body, variant) if its model exists in retail or the benchmark, else the same weapon's lowest
    /// body that does (variant 1), else 0. A missing .imc is made up from the weapon whose material the model uses
    /// (Bench.SharedWeaponImc).
    /// </summary>
    static ulong ExistingWeapon(ulong model)
    {
        var id = (ushort)model;
        var body = (ushort)(model >> 16);
        if (id == 0) return 0;
        static bool Has(ushort id, ushort body) => Bench.FileAvailable($"chara/weapon/w{id:D4}/obj/body/b{body:D4}/model/w{id:D4}b{body:D4}.mdl");
        if (Has(id, body)) return model;
        for (ushort b = 1; b < 1000; b++)
        {
            if (b == body || !Has(id, b)) continue;
            PluginLog.Information($"[Bench] showcase: weapon w{id:D4} b{body:D4} exists nowhere, showing b{b:D4} in its place");
            return id | (ulong)b << 16 | 1ul << 32;
        }
        PluginLog.Information($"[Bench] showcase: weapon w{id:D4} b{body:D4} exists nowhere, left off");
        return 0;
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
        // As an NPC, not a player (the copy made it one): the game only renders NPC-only faces (e.g. Hildibrand's and Visna's,
        // 200+) on NPCs, and the battle effects setting for other players would filter their action effects.
        go->ObjectKind = FFXIVClientStructs.FFXIV.Client.Game.Object.ObjectKind.BattleNpc;
        // Everything the copy of the player brought is cleared, then the look's own parts are written: humans their gear,
        // weapons and glasses; demihumans (ModelChara type 2) the parts their body is built from (d1090: e0001 v1, from the
        // row's Base and Variant); monsters nothing (their body is the ModelChara).
        for (var s = 0; s < 10; s++) dd->EquipmentModelIds[s] = default;
        dd->Weapon(DrawDataContainer.WeaponSlot.MainHand).ModelId = default;
        dd->Weapon(DrawDataContainer.WeaponSlot.OffHand).ModelId = default;
        dd->GlassesIds[0] = 0;
        dd->GlassesIds[1] = 0;
        if (IsHuman(l.ModelChara))
        {
            for (var i = 0; i < 26; i++) dd->CustomizeData.Data[i] = l.Customize[i];
            for (var s = 0; s < 10; s++)
            {
                var (model, dye, dye2) = l.Gear[s];
                dd->EquipmentModelIds[s] = new EquipmentModelId { Id = (ushort)model, Variant = (byte)(model >> 16), Stain0 = dye, Stain1 = dye2 };
            }
            // A weapon whose model exists nowhere keeps the whole character from being drawn: it's swapped for the lowest body
            // of the same weapon that exists (NPC 1059149's bow w0634 b0001, shipped nowhere: b0002, Vanguard Composite Bow).
            if (!C.BenchShowcaseNoWeapons)
            {
                if (ExistingWeapon(l.MainHand) is var main and not 0)
                    dd->Weapon(DrawDataContainer.WeaponSlot.MainHand).ModelId = new WeaponModelId { Value = main & 0xFFFFFFFFFFFF, Stain0 = l.MainDye, Stain1 = l.MainDye2 };
                if (ExistingWeapon(l.OffHand) is var off and not 0)
                    dd->Weapon(DrawDataContainer.WeaponSlot.OffHand).ModelId = new WeaponModelId { Value = off & 0xFFFFFFFFFFFF, Stain0 = l.OffDye, Stain1 = l.OffDye2 };
            }
            dd->GlassesIds[0] = l.Glasses0;
            dd->GlassesIds[1] = l.Glasses1;
            if (weaponDrawn) chara->Timeline.Flags3 |= 1 << 6;
        }
        else if (Svc.Data.GetExcelSheet<Lumina.Excel.Sheets.ModelChara>().GetRowOrDefault((uint)l.ModelChara) is { Type: 2 } demi)
        {
            // Its own gear if the NPC data has any (NPC 1059768, d1006: a body piece only), else the row's parts in every slot.
            if (l.Gear.Any(g => g.Model != 0))
                for (var s = 0; s < 10; s++)
                {
                    var (model, dye, dye2) = l.Gear[s];
                    dd->EquipmentModelIds[s] = new EquipmentModelId { Id = (ushort)model, Variant = (byte)(model >> 16), Stain0 = dye, Stain1 = dye2 };
                }
            else
                for (var s = 0; s < 5; s++) dd->EquipmentModelIds[s] = new EquipmentModelId { Id = demi.Base, Variant = demi.Variant };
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
        // Penumbra reports every file it resolves for a game object, the inline animation loads included.
        while (resolved.TryDequeue(out _)) { }
        try
        {
            resolvedEvent ??= Svc.PluginInterface.GetIpcSubscriber<nint, string, string, object>("Penumbra.GameObjectResourcePathResolved");
            resolvedEvent.Subscribe(OnResolved);
        }
        catch (Exception e) { PluginLog.Warning($"[Bench] Penumbra resolve event: {e.Message}"); }
    }

    static Dalamud.Plugin.Ipc.ICallGateSubscriber<nint, string, string, object> resolvedEvent;
    static readonly System.Collections.Concurrent.ConcurrentQueue<(nint Object, string Game, string Full)> resolved = new();

    static void OnResolved(nint obj, string gamePath, string fullPath)
    {
        if (resolved.Count < 50000) resolved.Enqueue((obj, gamePath, fullPath));
    }

    static void DumpTrace()
    {
        traceUntil = 0;
        BenchLoader.TraceFilter = null;
        try { resolvedEvent?.Unsubscribe(OnResolved); } catch { }
        var lines = BenchLoader.Trace.Distinct().ToList();
        // What Penumbra says the bastion and zephyr characters have loaded (game path <- file), drawn or not.
        try
        {
            if (PenumbraLoaded)
            {
                var com = ClientObjectManager.Instance();
                var picks = loops.Where(x => names.TryGetValue(x.Key, out var n) && (n.Contains("benchm") || n.Contains("mko") || n.Contains("zephyr") || n.Contains("zph"))).ToList();
                var indexes = new List<ushort>();
                foreach (var (idx, _) in picks)
                {
                    var go = (GameObjectStruct*)com->GetObjectByIndex(idx);
                    if (go == null) continue;
                    indexes.Add(go->ObjectIndex);
                    var files = resolved.Where(r => r.Object == (nint)go).Select(r => r.Game == r.Full ? $"    {r.Game}" : $"    {r.Game} <- {r.Full}").Distinct().ToList();
                    lines.Add($"  {files.Count} files Penumbra resolved for it:");
                    lines.AddRange(files.Where(f => !f.Contains(".tex") && !f.Contains(".mtrl")));
                    lines.Add($"character {names[idx]}: object {go->ObjectIndex}, draw object {(go->DrawObject == null ? "none" : "yes")}, ready to draw {go->IsReadyToDraw()}");
                    if (go->DrawObject != null) lines.Add("  " + PoseInfo((FFXIVClientStructs.FFXIV.Client.Graphics.Scene.CharacterBase*)go->DrawObject));
                }
                var result = Svc.PluginInterface.GetIpcSubscriber<ushort[], Dictionary<string, HashSet<string>>?[]>("Penumbra.GetGameObjectResourcePaths.V5")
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
        catch (Exception e) { lines.Add($"Penumbra resource query failed: {(e.InnerException ?? e).GetType().Name}: {(e.InnerException ?? e).Message}"); }
        try
        {
            File.AppendAllText(Path.Combine(Svc.PluginInterface.GetPluginConfigDirectory(), "showcase-debug.txt"),
                $"\n--- 20 s trace: {lines.Count} entries ---\n" + string.Join("\n", lines) + "\n");
        }
        catch { }
    }

    /// <summary>Draw object position and visibility, and the skeleton pose: bad (NaN/huge) bones hide the model and its nameplate.</summary>
    static string PoseInfo(FFXIVClientStructs.FFXIV.Client.Graphics.Scene.CharacterBase* cb)
    {
        var o = &cb->DrawObject;
        var text = $"draw position {o->Object.Position}, visible {o->IsVisible}";
        var sk = cb->Skeleton;
        if (sk == null) return text + ", no skeleton";
        text += $", {sk->PartialSkeletonCount} partial skeletons";
        for (var i = 0; i < sk->PartialSkeletonCount && i < 4; i++)
        {
            var pose = sk->PartialSkeletons[i].GetHavokPose(0);
            if (pose == null) { text += $"; [{i}] no pose"; continue; }
            int bad = 0, zeroScale = 0;
            var far = 0f;
            for (var b = 0; b < pose->ModelPose.Length; b++)
            {
                var t = pose->ModelPose.Data[b];
                var v = new Vector3(t.Translation.X, t.Translation.Y, t.Translation.Z);
                if (float.IsNaN(v.X + v.Y + v.Z) || float.IsInfinity(v.X + v.Y + v.Z)) bad++;
                else far = Math.Max(far, v.Length());
                if (Math.Abs(t.Scale.X) < 1e-4f) zeroScale++;
            }
            text += $"; [{i}] {pose->ModelPose.Length} bones, {bad} NaN, {zeroScale} zero-scale, farthest {far:0.##}";
        }
        return text;
    }

    // The game's "Battle effects: others" setting hides these characters' action effects unless it's "Show all": it's set to that
    // while an animation map is loaded, and restored after (the old value is kept in the config, so a crash doesn't lose it).
    static void ShowAllEffects()
    {
        try
        {
            if (!Svc.GameConfig.TryGet(Dalamud.Game.Config.UiConfigOption.BattleEffectOther, out uint value) || value == 0) return;
            if (C.BenchSavedBattleEffectOther < 0) { C.BenchSavedBattleEffectOther = (int)value; ECommons.Configuration.EzConfig.Save(); }
            Svc.GameConfig.Set(Dalamud.Game.Config.UiConfigOption.BattleEffectOther, 0u);
        }
        catch (Exception e) { PluginLog.Warning($"[Bench] battle effects setting: {e.Message}"); }
    }

    /// <summary>Puts the "Battle effects: others" setting back if a showcase changed it.</summary>
    public static void RestoreEffects()
    {
        if (C.BenchSavedBattleEffectOther < 0) return;
        try { Svc.GameConfig.Set(Dalamud.Game.Config.UiConfigOption.BattleEffectOther, (uint)C.BenchSavedBattleEffectOther); }
        catch (Exception e) { PluginLog.Warning($"[Bench] battle effects setting: {e.Message}"); return; }
        C.BenchSavedBattleEffectOther = -1;
        ECommons.Configuration.EzConfig.Save();
    }

    public static void Despawn()
    {
        RestoreEffects();
        RemoveAnimationMod();
        if (traceUntil != 0) DumpTrace();
        pending = ShowcaseKind.None;
        if (Kind != ShowcaseKind.None) Framework.Instance()->ClientTime.IsEorzeaTimeOverridden = false;
        loops.Clear();
        names.Clear();
        browserSlot = null;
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

    /// <summary>Writes the rows (the benchmark's new row IDs; the cutscene scene reuses them with its own keys) and serves their keys.</summary>
    static bool PatchTimelines(IReadOnlyList<(uint Row, string Values)> rows)
    {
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
            foreach (var t in rows)
            {
                var row = exd->GetRowBySheetAndRowId(sheet, t.Row);
                if (row == null || row->Data == null) throw new Exception($"ActionTimeline row {t.Row} not found");
                var data = (byte*)row->Data;
                if (!timelineOriginals.TryGetValue(t.Row, out var original))
                    timelineOriginals[t.Row] = original = new Span<byte>(data, TimelineRowSize).ToArray();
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
                if (t.Row == rows[0].Row) debug.AppendLine($"row {t.Row}: [-16, +64) {Hex(data - 16, 80)}, key reads back as '{backText}'");
            }
            debug.AppendLine($"{rows.Count - failures} of {rows.Count} keys read back through the game's accessor");
            PluginLog.Information($"[Bench] ActionTimeline: {rows.Count} benchmark rows patched, {failures} keys don't read back");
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

    /// <param name="extra">Further game path -> disk file redirects (the cutscene scene's).</param>
    static string AddAnimationMod(Dictionary<string, string> extra)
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
        if (extra != null) foreach (var (path, disk) in extra) map[path] = disk;
        try
        {
            var ec = Svc.PluginInterface.GetIpcSubscriber<string, Dictionary<string, string>, string, int, int>("Penumbra.AddTemporaryModAll.V5")
                .InvokeFunc(PenumbraTag, map, GearMeta(out var gearEntries), PenumbraPriority);
            penumbraModActive = ec == 0;
            PluginLog.Information($"[Bench] Penumbra temporary mod: {map.Count} animation files, {gearEntries} gear model entries, result {ec}");
            return ec == 0 ? null : $"Penumbra refused the animation files (error {ec})";
        }
        catch (Exception e)
        {
            return $"Penumbra call failed: {e.Message}";
        }
    }

    /// <summary>
    /// The benchmark's gear model table entries (EQDP: which body has its own model of a gear piece) that retail lacks, as
    /// Penumbra meta manipulations. Without them, new gear made for one body only (e0933: Hyur women) isn't looked for on that
    /// body: the game falls back to the base body's model, which doesn't exist, and the piece is missing (body and legs gone).
    /// Format: Penumbra's version 1 (gzip: 1, "META0001", then per kind a count and raw identifier/value pairs).
    /// </summary>
    static string GearMeta(out int count)
    {
        count = 0;
        var entries = new List<(ushort Set, byte Slot, ushort Race, ushort Value)>();
        byte[] slots = [3, 4, 5, 7, 8]; // head, body, hands, legs, feet (Penumbra's EquipSlot)
        foreach (var race in Races)
        {
            var path = $"chara/xls/charadb/equipmentdeformerparameter/c{race}.eqdp";
            var bench = Bench.ReadBenchBytes(path);
            var retail = Svc.Data.GetFile(path)?.Data;
            if (bench == null || retail == null) continue;
            var sets = EqdpSetCount(bench);
            for (var set = 0; set < sets; set++)
            {
                var b = EqdpEntry(bench, set);
                var r = EqdpEntry(retail, set);
                for (var i = 0; i < 5; i++)
                {
                    var mask = (ushort)(3 << (2 * i));
                    if ((b & mask) != 0 && (b & mask) != (r & mask)) entries.Add(((ushort)set, slots[i], ushort.Parse(race), (ushort)(b & mask)));
                }
            }
        }
        count = entries.Count;
        if (count == 0) return "";
        using var raw = new MemoryStream();
        using (var w = new BinaryWriter(raw, Encoding.ASCII, true))
        {
            w.Write((byte)1);
            w.Write("META0001"u8);
            w.Write(0); // imc
            w.Write(0); // eqp
            w.Write(entries.Count);
            foreach (var (set, slot, race, value) in entries)
            {
                // EqdpIdentifier (SetId u16, Slot u8, pad, GenderRace u16), then EqdpEntry (u16)
                w.Write(set); w.Write(slot); w.Write((byte)0); w.Write(race); w.Write(value);
            }
            for (var k = 0; k < 7; k++) w.Write(0); // est, rsp, gmp, global eqp, atch, shp, atr
        }
        using var zipped = new MemoryStream();
        using (var gz = new System.IO.Compression.GZipStream(zipped, System.IO.Compression.CompressionLevel.Optimal, true))
            gz.Write(raw.GetBuffer(), 0, (int)raw.Length);
        return Convert.ToBase64String(zipped.ToArray());
    }

    // EQDP file: u16 identifier, u16 block size, u16 block count, u16 per block (entry offset of its data, 0xFFFF if empty),
    // then u16 entries.
    static int EqdpSetCount(byte[] d) => BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(2)) * BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(4));

    static ushort EqdpEntry(byte[] d, int set)
    {
        int blockSize = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(2)), blocks = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(4));
        var block = set / blockSize;
        if (block >= blocks) return 0;
        var offset = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(6 + block * 2));
        if (offset == 0xFFFF) return 0;
        var at = 6 + blocks * 2 + (offset + set % blockSize) * 2;
        return at + 2 <= d.Length ? BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(at)) : (ushort)0;
    }

    static void RemoveAnimationMod()
    {
        if (!penumbraModActive) return;
        penumbraModActive = false;
        try { Svc.PluginInterface.GetIpcSubscriber<string, int, int>("Penumbra.RemoveTemporaryModAll.V5").InvokeFunc(PenumbraTag, PenumbraPriority); }
        catch (Exception e) { PluginLog.Warning($"[Bench] removing the Penumbra temporary mod failed: {e.Message}"); }
    }

    // Cutscene scene: the body animations of the benchmark's cutscenes (cut/ffxiv/benchm/*). The game only plays animations
    // through timelines, so each gets one: one of the benchmark's ActionTimeline rows, given a key of its own, whose .tmb
    // (made here) plays that animation by name; the cutscene's .pap is served at the path that key leads to.

    /// <summary>Cutscene, body folder and model of each cutscene animation file (face and weapon ones are left out).</summary>
    static readonly string[] CutscenePaps =
    [
        "benchm00810 human c0501", "benchm00810 human c0504", "benchm00810 monster m0987", "benchm00810 monster m0989",
        "benchm00815 demihuman d1090",
        "benchm00820 human c0301", "benchm00820 human c0401", "benchm00820 human c0901", "benchm00820 human c1601", "benchm00820 monster m0062",
        "benchm00830 demihuman d1090", "benchm00830 human c0701", "benchm00830 human c0801",
        "benchm00840 demihuman d1090", "benchm00840 human c0601", "benchm00840 human c0801", "benchm00840 monster m1006", "benchm00840 monster m1027",
    ];

    /// <summary>ModelChara rows for the cutscenes' monsters (m1006 is the giant: one character cycles through its animations).</summary>
    static readonly Dictionary<string, int> CutsceneModels = new()
    {
        ["m0987"] = 4727, ["m0989"] = 4729, ["m0062"] = 5030, ["m1006"] = BenchModels.Giant, ["m1027"] = 5194,
    };

    static readonly List<(uint Row, string Values)> cutsceneRows = [];
    static readonly Dictionary<string, string> cutsceneFiles = [];

    /// <summary>
    /// A minimal timeline (a benchmark limit break's, 5 entries) whose one animation entry (C010) plays <paramref name="name"/>
    /// from the .pap for <paramref name="frames"/> frames (30 per second).
    /// </summary>
    static byte[] MakeTmb(string name, int frames)
    {
        var head = Convert.FromHexString(
            "544D4C429F00000005000000544D444810000000010000001E000300544D414C100000006400000001000000544D41431C000000020000000000000000000000" +
            "5600000001000000544D545218000000030000003C00000001000000000000004330313028000000040000001E0000000000000000000000000000000000F041" +
            "2600000000000000020003000400");
        var b = new byte[head.Length + name.Length + 1];
        head.CopyTo(b, 0);
        Encoding.ASCII.GetBytes(name).CopyTo(b, head.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(0x04), (uint)b.Length); // file size
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(0x18), (ushort)frames); // timeline length
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(0x6C), (uint)frames); // C010 duration
        BinaryPrimitives.WriteSingleLittleEndian(b.AsSpan(0x7C), frames); // C010 animation end
        return b;
    }

    /// <summary>Animation names in a .pap and their lengths in frames (from each one's own timeline).</summary>
    static List<(string Name, int Frames)> ReadPap(byte[] d)
    {
        var list = new List<(string, int)>();
        int count = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(8));
        var info = (int)BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(0x0E));
        var timelines = (int)BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(0x16));
        var at = timelines;
        for (var i = 0; i < count; i++)
        {
            var raw = d.AsSpan(info + i * 0x28, 32);
            var end = raw.IndexOf((byte)0);
            var name = Encoding.ASCII.GetString(end < 0 ? raw : raw[..end]);
            var frames = 150;
            at = at < 0 ? -1 : d.AsSpan(at).IndexOf("TMLB"u8) is var off and >= 0 ? at + off : -1;
            if (at >= 0 && at + 0x1A <= d.Length)
            {
                frames = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(at + 0x18));
                at += (int)BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(at + 4));
            }
            list.Add((name, Math.Max(frames, 1)));
        }
        return list;
    }

    /// <summary>Body folder of a human's customize data: c0801 for a Miqo'te woman, c0504 for an Elezen boy.</summary>
    static string Body(byte[] c)
    {
        var code = c[0] switch { 1 => c[4] == 2 ? 3 : 1, 2 => 5, 3 => 11, 4 => 7, 5 => 9, 6 => 13, 7 => 15, 8 => 17, _ => 1 } + c[1];
        return $"c{code:D2}{(c[2] == 4 ? "04" : "01")}";
    }

    /// <summary>Someone with the body: a benchmark NPC if one has it, else Hildibrand's outfit on a plain face of that body.</summary>
    static Look LookFor(string folder, string model, List<Look> npcs)
    {
        if (folder == "demihuman") return Parse(ShowcaseData.D1090);
        if (folder == "monster") return new Look(0, CutsceneModels[model], 1, new byte[26], 0, 0, 0, 0, 0, 0, new (uint, byte, byte)[10], 0, 0);
        // Visna as a plain human: her own ModelChara (4928) has animation variant 161, so the game would look for the animations elsewhere.
        if (model == "c0801") return Parse(ShowcaseData.Visna) with { ModelChara = 0 };
        var npc = npcs.FirstOrDefault(n => n.ModelChara == 0 && Body(n.Customize) == model);
        if (npc != null) return npc;
        var look = Parse(ShowcaseData.Reaper);
        var c = (byte[])look.Customize.Clone();
        var number = int.Parse(model[1..3]);
        var gender = (number + 1) % 2; // odd: male, even: female
        var race = (number - gender) switch { 1 or 3 => 1, 5 => 2, 7 => 4, 9 => 5, 11 => 3, 13 => 6, 15 => 7, _ => 8 };
        c[0] = (byte)race;
        c[1] = (byte)gender;
        c[2] = (byte)(model.EndsWith("04") ? 4 : 1);
        c[4] = (byte)(number - gender == 3 ? 2 : race * 2 - 1);
        c[5] = 1; // face
        c[6] = 1; // hairstyle
        return look with { Customize = c };
    }

    /// <summary>
    /// Zephyr's limit break: the benchmark has its timelines but not their animations (cbbm_lbk_rcb_*), which only exist baked
    /// into the zephyr cutscene (benchm00840) on Visna's body. Its slots play candidate shots instead, so the right one can be found.
    /// </summary>
    static readonly (string Key, string Shot)[] LimitBreakShots =
    [
        ("limitbreak/lbk_zephyr_start_bm", "b_benchm00840_05a"),
        ("limitbreak/lbk_zephyr_loop_bm", "b_benchm00840_33a"),
        ("limitbreak/lbk_zephyr_lv3_bm", "b_benchm00840_10a"),
    ];

    /// <summary>Timeline key -> the stand-in timeline key, its loop time and the shot (filled by <see cref="PlanLimitBreak"/>).</summary>
    static readonly Dictionary<string, (string Key, int Ms, string Shot)> limitBreak = [];

    static string[] PlainTemplate() => ShowcaseData.Timelines.First(t => Key(t.Values) == "mon_sp/m7102/mon_sp006_bm").Values.Split(',');

    static void PlanLimitBreak()
    {
        limitBreak.Clear();
        foreach (var (key, shot) in LimitBreakShots)
            if (AddCutsceneShot("benchm00840", "human", "c0801", shot) is var (standIn, ms)) limitBreak[key] = (standIn, ms, shot);
    }

    /// <summary>Serves one cutscene animation under a timeline key of its own (tmb and pap, in <see cref="cutsceneFiles"/>).</summary>
    static (string Key, int Ms)? AddCutsceneShot(string cut, string folder, string model, string shot)
    {
        var disk = Bench.ServeFile($"cut/ffxiv/benchm/{cut}/animation/{folder}/{model}/pap/{cut}_{model}.pap");
        if (disk == null) return null;
        var anim = ReadPap(File.ReadAllBytes(disk)).FirstOrDefault(a => a.Name == shot);
        if (anim.Name == null) return null;
        var key = $"cutscene_bm/{shot}_{model}";
        var tmbDir = Path.Combine(Bench.CacheDir, "showcase", "tmb");
        Directory.CreateDirectory(tmbDir);
        var tmb = Path.Combine(tmbDir, $"{shot}_{model}.tmb");
        File.WriteAllBytes(tmb, MakeTmb(shot, anim.Frames));
        cutsceneFiles[$"chara/action/{key}.tmb"] = tmb;
        cutsceneFiles[$"chara/{folder}/{model}/animation/a0001/bt_common/{key}.pap"] = disk;
        return (key, anim.Frames * 1000 / 30 + 1000);
    }

    /// <summary>One character per cutscene animation; fills <see cref="cutsceneRows"/> and <see cref="cutsceneFiles"/>.</summary>
    static List<Entry> CutsceneEntries(List<Look> npcs)
    {
        var entries = new List<Entry>();
        // Each row gets the values of a benchmark row that plays a plain body animation (mon_sp006_bm), with its own key.
        var template = ShowcaseData.Timelines.First(t => Key(t.Values) == "mon_sp/m7102/mon_sp006_bm").Values.Split(',');
        var free = freeRows;
        var tmbDir = Path.Combine(Bench.CacheDir, "showcase", "tmb");
        Directory.CreateDirectory(tmbDir);
        foreach (var spec in CutscenePaps)
        {
            var (cut, folder, model) = spec.Split(' ') is var p ? (p[0], p[1], p[2]) : default;
            var pap = $"cut/ffxiv/benchm/{cut}/animation/{folder}/{model}/pap/{cut}_{model}.pap";
            var disk = Bench.ServeFile(pap);
            if (disk == null) { PluginLog.Warning($"[Bench] cutscene showcase: {pap} not in the benchmark"); continue; }
            var look = LookFor(folder, model, npcs);
            var cycle = new List<(uint Row, int Ms, string Name)>();
            foreach (var (name, frames) in ReadPap(File.ReadAllBytes(disk)))
            {
                if (free.Count == 0) break;
                var row = free.Dequeue();
                var key = $"cutscene_bm/{name}_{model}";
                var values = (string[])template.Clone();
                values[6] = key;
                cutsceneRows.Add((row, string.Join(",", values)));
                var tmb = Path.Combine(tmbDir, $"{name}_{model}.tmb");
                File.WriteAllBytes(tmb, MakeTmb(name, frames));
                cutsceneFiles[$"chara/action/{key}.tmb"] = tmb;
                cutsceneFiles[$"chara/{folder}/{model}/animation/a0001/bt_common/{key}.pap"] = disk;
                var ms = frames * 1000 / 30 + 1000; // the whole animation, then a second's pause
                if (model == "m1006") cycle.Add((row, ms, name));
                else entries.Add(new Entry(look, $"{name} ({model})", row, Ms: [ms]));
            }
            if (cycle.Count > 0)
                entries.Add(new Entry(look, $"{model}: {cycle.Count} cutscene animations in turn", cycle[0].Row, [.. cycle.Select(x => x.Row)], [.. cycle.Select(x => x.Ms)]));
        }
        return entries;
    }

    /// <summary>
    /// Rows for the animations that get keys of their own (cutscene, new): ActionTimeline rows retail leaves blank (no key),
    /// from 20000 up, so they're nothing the game plays.
    /// </summary>
    static Queue<uint> freeRows = new();

    /// <summary>Job folder (as in timeline keys) -> ClassJob abbreviation, for the jobs without a benchmark character.</summary>
    static readonly Dictionary<string, string> JobAbbreviations = new()
    {
        ["2ax_warrior"] = "WAR", ["2bw_bard"] = "BRD", ["2gb_bgb"] = "GNB", ["2gl_astro"] = "AST", ["2gn_machin"] = "MCH",
        ["2kt_samrai"] = "SAM", ["2rp_redmage"] = "RDM", ["2sw_dark"] = "DRK", ["bld_blademaster"] = "VPR", ["brs_pictomancer"] = "PCT",
        ["chk_rdc"] = "DNC", ["clw_monk"] = "MNK", ["cnj_white"] = "WHM", ["dgr_ninja"] = "NIN", ["swd_knight"] = "PLD",
        ["swl_summon"] = "SMN", ["swl_summon_sch"] = "SCH", ["thm_black"] = "BLM", ["2ff_sage"] = "SGE", ["2km_reaper"] = "RPR",
        ["2sp_dragoon"] = "DRG",
    };

    /// <summary>
    /// Someone of the job (folder <paramref name="job"/>), weapon in hand: the benchmark's character of that job if it has one
    /// (zephyr: Visna as a plain human), else the reaper stand-in holding the job's newest retail weapon. Null for no job.
    /// </summary>
    static Look JobLook(string job, List<Look> npcs)
    {
        if (string.IsNullOrEmpty(job) || job == "pvp_common") return null;
        if (jobLooks.TryGetValue(job, out var known)) return known;
        return jobLooks[job] = FindJobLook(job, npcs);
    }

    static readonly Dictionary<string, Look> jobLooks = [];

    static Look FindJobLook(string job, List<Look> npcs)
    {
        if (job == "2cb_zephyr") return Parse(ShowcaseData.Visna) with { ModelChara = 0 };
        var actor = ShowcaseData.Timelines.Where(t => Key(t.Values).Contains($"/{job}/")).Select(t => t.Actor).FirstOrDefault();
        if (actor == 1059570) return Parse(ShowcaseData.Reaper);
        if (actor != 0 && npcs.FirstOrDefault(n => n.Id == actor) is { } npc) return npc;
        if (!JobAbbreviations.TryGetValue(job, out var abbreviation)) return null;
        var classJob = Svc.Data.GetExcelSheet<Lumina.Excel.Sheets.ClassJob>().FirstOrDefault(c => c.Abbreviation.ExtractText() == abbreviation);
        if (classJob.RowId == 0) return null;
        var weapon = Svc.Data.GetExcelSheet<Lumina.Excel.Sheets.Item>()
            .Where(i => i.ClassJobUse.RowId == classJob.RowId && i.ModelMain != 0 && i.EquipSlotCategory.Value.MainHand != 0)
            .OrderByDescending(i => i.LevelItem.RowId).FirstOrDefault();
        if (weapon.RowId == 0) return null;
        // Shields and the like come with the weapon's job, as their own item: the newest offhand the job can use.
        var offhand = Svc.Data.GetExcelSheet<Lumina.Excel.Sheets.Item>()
            .Where(i => i.ModelMain != 0 && i.EquipSlotCategory.Value.OffHand != 0 && i.EquipSlotCategory.Value.MainHand == 0
                && i.ClassJobCategory.Value.Name.ExtractText().Split(' ').Contains(abbreviation))
            .OrderByDescending(i => i.LevelItem.RowId).FirstOrDefault();
        return Parse(ShowcaseData.Reaper) with { MainHand = weapon.ModelMain, MainDye = 0, MainDye2 = 0, OffHand = offhand.RowId != 0 ? offhand.ModelMain : weapon.ModelSub, OffDye = 0, OffDye2 = 0 };
    }

    static Queue<uint> FreeRows() => new(Svc.Data.GetExcelSheet<Lumina.Excel.Sheets.ActionTimeline>()
        .Where(r => r.RowId >= 20000 && r.Key.ExtractText().Length == 0).Select(r => r.RowId));

    /// <summary>
    /// One character per new animation; start/loop/end sets (name_1, name_2lp, name_3) share one, which plays them in turn.
    /// Each gets a row and key (bm_new/name), its .pap served at that key's path for the body, and the benchmark's timeline
    /// for it if there is one (effects, sounds), else a made one. Fills <see cref="cutsceneRows"/> and <see cref="cutsceneFiles"/>.
    /// </summary>
    static List<Entry> NewEntries(List<Look> npcs)
    {
        var entries = new List<Entry>();
        var template = PlainTemplate();
        var tmbDir = Path.Combine(Bench.CacheDir, "showcase", "tmb");
        Directory.CreateDirectory(tmbDir);
        var papCache = new Dictionary<uint, (string Disk, List<(string Name, int Frames)> Anims)>();
        var groups = ShowcaseData.NewAnimations.GroupBy(a => System.Text.RegularExpressions.Regex.Replace(a.Name, "_(1|2lp|3[a-z]?)$", "") + " " + a.Model);
        foreach (var group in groups)
        {
            var cycle = new List<(uint Row, int Ms)>();
            var model = group.First().Model;
            var folder = model[0] switch { 'm' => "monster", 'd' => "demihuman", _ => "human" };
            var jobLook = folder == "human" ? JobLook(group.First().Job, npcs) : null;
            var look = jobLook ?? LookFor(folder, model, npcs);
            foreach (var a in group)
            {
                if (freeRows.Count == 0) break;
                if (!papCache.TryGetValue(a.Pap, out var pap))
                {
                    var disk = Bench.ServeHash(a.Pap, "pap");
                    papCache[a.Pap] = pap = (disk, disk == null ? [] : ReadPap(File.ReadAllBytes(disk)));
                }
                var anim = pap.Anims.FirstOrDefault(x => x.Name == a.Name);
                if (pap.Disk == null || anim.Name == null) { PluginLog.Warning($"[Bench] new animation {a.Name}: not in benchmark file {a.Pap:X8}"); continue; }
                var row = freeRows.Dequeue();
                var key = $"bm_new/{a.Name}";
                var values = (string[])template.Clone();
                values[6] = key;
                cutsceneRows.Add((row, string.Join(",", values)));
                var tmb = a.Tmb != 0 ? Bench.ServeHash(a.Tmb, "tmb") : null;
                if (tmb == null)
                {
                    tmb = Path.Combine(tmbDir, $"{a.Name}.tmb");
                    File.WriteAllBytes(tmb, MakeTmb(a.Name, anim.Frames));
                }
                cutsceneFiles[$"chara/action/{key}.tmb"] = tmb;
                cutsceneFiles[$"chara/{folder}/{model}/animation/a0001/bt_common/{key}.pap"] = pap.Disk;
                // A job's character may have another body: the game would take c0101's for a body without one, but these
                // only reach the game through Penumbra, so each body gets it.
                if (jobLook != null)
                    foreach (var r in Races)
                        cutsceneFiles.TryAdd($"chara/human/c{r}/animation/a0001/bt_common/{key}.pap", pap.Disk);
                var ms = anim.Frames * 1000 / 30 * (a.Name.EndsWith("lp") ? 2 : 1) + 1000; // loops twice, then a second's pause
                cycle.Add((row, ms));
            }
            if (cycle.Count == 0) continue;
            var name = group.Count() == 1 ? group.First().Name : string.Join(" > ", group.Select(a => a.Name));
            if (name.Length > 60) name = $"{group.Key.Split(' ')[0]} ({group.Count()} in turn)";
            entries.Add(new Entry(look, name, cycle[0].Row, [.. cycle.Select(x => x.Row)], [.. cycle.Select(x => x.Ms)], jobLook != null));
        }
        return entries;
    }

    // Browser: every animation of the three animation maps, one at a time, on a character in front of the player.
    static readonly List<(string Source, Entry Entry)> browser = [];
    static int browserIndex;
    static ushort? browserSlot;
    static string browserSearch = "";

    /// <summary>Puts browser entry <paramref name="i"/> on a fresh character in front of the player.</summary>
    static void BrowserShow(int i)
    {
        if (browser.Count == 0 || !Player.Available) return;
        browserIndex = (i % browser.Count + browser.Count) % browser.Count;
        var com = ClientObjectManager.Instance();
        if (browserSlot is { } old)
        {
            if (com->GetObjectByIndex(old) != null) com->DeleteObjectByIndex(old, 0);
            spawned.Remove(old);
            loops.Remove(old);
            names.Remove(old);
            browserSlot = null;
        }
        var e = browser[browserIndex].Entry;
        var idx = com->CreateBattleCharacter();
        if (idx == 0xFFFFFFFF) { Status = "Browser: out of character slots."; return; }
        var chara = (Character*)com->GetObjectByIndex((ushort)idx);
        if (chara == null) return;
        var slot = (ushort)idx;
        spawned.Add(slot);
        browserSlot = slot;
        var me = Player.GameObject;
        var r = me->Rotation;
        var giant = e.Look.ModelChara == BenchModels.Giant;
        var pos = giant ? Center + new Vector3(-2500, 500, 0) : (Vector3)me->Position + new Vector3(MathF.Sin(r), 0, MathF.Cos(r)) * 5;
        Setup(chara, e, pos, browser[browserIndex].Source == JobActions || e.Drawn, giant ? MathF.PI / 2 : r + MathF.PI);
        names[slot] = e.Name;
        loops[slot] = new Loop(e.Timelines ?? [e.Timeline], e.Ms ?? [4000]);
        chara->SetMode(CharacterModes.AnimLock, 0);
        chara->Timeline.BaseOverride = (ushort)(e.Timelines?[0] ?? e.Timeline);
    }

    /// <summary>The animation map's controls (in the benchmark window): the grid's category and the browser.</summary>
    public static void DrawAnimationControls()
    {
        if (Kind != ShowcaseKind.Animations || browser.Count == 0) return;
        ImGui.SetNextItemWidth(220);
        if (ImGui.BeginCombo("##grid", $"{Categories[Category].Name} ({Categories[Category].Entries.Count})"))
        {
            for (var c = 0; c < Categories.Count; c++)
                if (ImGui.Selectable($"{Categories[c].Name} ({Categories[c].Entries.Count})", c == Category)) ShowCategory(c);
            ImGui.EndCombo();
        }
        ImGui.SameLine();
        if (ImGui.ArrowButton("##gridprev", ImGuiDir.Left)) ShowCategory((Category - 1 + Categories.Count) % Categories.Count);
        ImGui.SameLine();
        if (ImGui.ArrowButton("##gridnext", ImGuiDir.Right)) ShowCategory((Category + 1) % Categories.Count);
        ImGui.SameLine();
        ImGui.TextUnformatted("Grid");
        ImGui.SetNextItemWidth(220);
        var current = browserSlot == null ? $"Browse {browser.Count} animations" : Label(browserIndex);
        if (ImGui.BeginCombo("##browser", current, ImGuiComboFlags.HeightLarge))
        {
            if (ImGui.IsWindowAppearing()) ImGui.SetKeyboardFocusHere();
            ImGui.SetNextItemWidth(-1);
            ImGui.InputTextWithHint("##search", "Search", ref browserSearch, 100);
            for (var i = 0; i < browser.Count; i++)
            {
                var label = Label(i);
                if (browserSearch.Length > 0 && !label.Contains(browserSearch, StringComparison.OrdinalIgnoreCase)) continue;
                if (ImGui.Selectable(label, browserSlot != null && i == browserIndex)) BrowserShow(i);
            }
            ImGui.EndCombo();
        }
        ImGui.SameLine();
        if (ImGui.ArrowButton("##prev", ImGuiDir.Left)) BrowserShow(browserSlot == null ? browser.Count - 1 : browserIndex - 1);
        ImGui.SameLine();
        if (ImGui.ArrowButton("##next", ImGuiDir.Right)) BrowserShow(browserSlot == null ? 0 : browserIndex + 1);
        ImGui.SameLine();
        ImGui.TextUnformatted("Single");
        static string Label(int i) => $"[{browser[i].Source}] {browser[i].Entry.Name}##{i}";
    }

    // Animations audit: steps through every grid category, samples each character a few times, and writes which ones fail
    // the checks for a model that won't show (showcase-audit.txt). It can't see the screen: passing doesn't mean it looks right.
    public static bool AuditRunning => auditCategory >= 0;
    public static string AuditStatus = "";
    static int auditCategory = -1, auditReturnTo;
    static long auditSince;
    static int auditSamples;
    const int AuditWaitMs = 9000, AuditSampleMs = 3000, AuditSampleCount = 3;

    class AuditResult
    {
        public string Category, Name;
        public int Samples, Drawn, Models, Playing, Nan, Collapsed;
        public float Farthest;
        public HashSet<string> Keys = [];
        public HashSet<string> MissingParts = [];
        public bool Giant;
        public nint Address;
    }

    static readonly Dictionary<(int, ushort), AuditResult> audit = [];
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte> auditResolved = new();

    /// <summary>Model, skeleton and animation files Penumbra resolved per character (game path, and where it came from).</summary>
    static readonly System.Collections.Concurrent.ConcurrentDictionary<nint, System.Collections.Concurrent.ConcurrentDictionary<string, byte>> auditFiles = new();

    static void OnAuditResolved(nint obj, string gamePath, string fullPath)
    {
        if (gamePath.EndsWith(".pap") || gamePath.EndsWith(".tmb")) auditResolved.TryAdd(gamePath, 0);
        if (gamePath.EndsWith(".mdl") || gamePath.EndsWith(".sklb") || gamePath.EndsWith(".pap") || gamePath.EndsWith(".atch") || gamePath.EndsWith(".imc"))
            auditFiles.GetOrAdd(obj, _ => new()).TryAdd(gamePath == fullPath ? gamePath : $"{gamePath} <- {fullPath}", 0);
    }

    public static void StartAudit()
    {
        if (Kind == ShowcaseKind.None || Kind == ShowcaseKind.Animations && Categories.Count == 0 || AuditRunning) return;
        audit.Clear();
        auditResolved.Clear();
        auditFiles.Clear();
        try
        {
            // Its own handler: the load trace unsubscribes its one 20 s after the map loads.
            resolvedEvent ??= Svc.PluginInterface.GetIpcSubscriber<nint, string, string, object>("Penumbra.GameObjectResourcePathResolved");
            resolvedEvent.Subscribe(OnAuditResolved);
        }
        catch (Exception e) { PluginLog.Warning($"[Bench] Penumbra resolve event: {e.Message}"); }
        auditReturnTo = Category;
        auditCategory = 0;
        AuditShow(0);
        auditSince = Environment.TickCount64;
        auditSamples = 0;
    }

    static void AuditTick()
    {
        if (!AuditRunning) return;
        if (Kind == ShowcaseKind.None) { auditCategory = -1; AuditStatus = "Audit stopped: the map was unloaded."; return; }
        var elapsed = Environment.TickCount64 - auditSince;
        AuditStatus = $"Auditing {AuditName(auditCategory)} ({auditCategory + 1} of {AuditCount})...";
        if (elapsed < AuditWaitMs + auditSamples * AuditSampleMs) return;
        AuditSample();
        if (++auditSamples < AuditSampleCount) return;
        if (++auditCategory < AuditCount)
        {
            AuditShow(auditCategory);
            auditSince = Environment.TickCount64;
            auditSamples = 0;
            return;
        }
        auditCategory = -1;
        try { resolvedEvent?.Unsubscribe(OnAuditResolved); } catch { }
        WriteAudit();
        if (Kind == ShowcaseKind.Animations) ShowCategory(auditReturnTo);
    }

    // The animation map is audited category by category; the others as their one grid (respawned, so their loads are seen).
    static int AuditCount => Kind == ShowcaseKind.Animations ? Categories.Count : 1;
    static string AuditName(int c) => Kind == ShowcaseKind.Animations ? Categories[c].Name : Kind.ToString();

    static void AuditShow(int c)
    {
        if (Kind == ShowcaseKind.Animations) { ShowCategory(c); return; }
        var com = ClientObjectManager.Instance();
        foreach (var idx in spawned)
            if (com->GetObjectByIndex(idx) != null) com->DeleteObjectByIndex(idx, 0);
        spawned.Clear();
        loops.Clear();
        names.Clear();
        SpawnGrid(Entries(Kind), Kind, null);
    }

    static void AuditSample()
    {
        var com = ClientObjectManager.Instance();
        foreach (var idx in spawned)
        {
            if (idx == browserSlot) continue;
            loops.TryGetValue(idx, out var loop);
            if (!audit.TryGetValue((auditCategory, idx), out var r))
            {
                audit[(auditCategory, idx)] = r = new AuditResult { Category = AuditName(auditCategory), Name = names.GetValueOrDefault(idx, "?") };
                if (loop != null) foreach (var t in loop.T) r.Keys.Add(ClientKey(t));
            }
            r.Samples++;
            var chara = (Character*)com->GetObjectByIndex(idx);
            if (chara == null) continue;
            r.Address = (nint)chara;
            if (chara->GameObject.DrawObject == null) continue;
            r.Drawn++;
            // Gear and weapons the character should have but whose model isn't there.
            var dd = &chara->DrawData;
            var cbase = (FFXIVClientStructs.FFXIV.Client.Graphics.Scene.CharacterBase*)chara->GameObject.DrawObject;
            string[] slotNames = ["head", "body", "hands", "legs", "feet"];
            for (var s = 0; s < 5 && s < cbase->SlotCount; s++)
                if (dd->EquipmentModelIds[s].Id != 0 && cbase->Models[s] == null) r.MissingParts.Add(slotNames[s]);
            if (dd->Weapon(DrawDataContainer.WeaponSlot.MainHand).ModelId.Id != 0 && dd->Weapon(DrawDataContainer.WeaponSlot.MainHand).DrawData.DrawObject == null) r.MissingParts.Add("main weapon");
            if (dd->Weapon(DrawDataContainer.WeaponSlot.OffHand).ModelId.Id != 0 && dd->Weapon(DrawDataContainer.WeaponSlot.OffHand).DrawData.DrawObject == null) r.MissingParts.Add("offhand");
            r.Giant = chara->ModelContainer.ModelCharaId == BenchModels.Giant;
            var cb = (FFXIVClientStructs.FFXIV.Client.Graphics.Scene.CharacterBase*)chara->GameObject.DrawObject;
            var models = 0;
            for (var i = 0; i < cb->SlotCount; i++) if (cb->Models[i] != null) models++;
            if (models > 0 || cb->HasModelInSlotLoaded != 0) r.Models++;
            if (loop != null)
                foreach (var id in chara->Timeline.TimelineSequencer.TimelineIds)
                    if (id != 0 && loop.T.Contains(id)) { r.Playing++; break; }
            var sk = cb->Skeleton;
            if (sk == null || sk->PartialSkeletonCount == 0) continue;
            var pose = sk->PartialSkeletons[0].GetHavokPose(0);
            if (pose == null) continue;
            int nan = 0, zero = 0;
            for (var b = 0; b < pose->ModelPose.Length; b++)
            {
                var t = pose->ModelPose.Data[b];
                var v = new Vector3(t.Translation.X, t.Translation.Y, t.Translation.Z);
                if (!float.IsFinite(v.X + v.Y + v.Z)) nan++;
                else r.Farthest = Math.Max(r.Farthest, v.Length());
                if (Math.Abs(t.Scale.X) < 1e-4f) zero++;
            }
            if (nan > 0) r.Nan++;
            if (pose->ModelPose.Length > 0 && zero * 2 > pose->ModelPose.Length) r.Collapsed++;
        }
    }

    static void WriteAudit()
    {
        // Files Penumbra resolved for any character: a key's timeline (.tmb) and a body animation (.pap) under its name.
        var paths = auditResolved.Keys.ToList();
        var lines = new List<(bool Fail, string Text)>();
        foreach (var r in audit.Values)
        {
            var problems = new List<string>();
            if (r.Drawn == 0) problems.Add("no model (no draw object)");
            else if (r.Models == 0) problems.Add("no model parts loaded");
            if (r.Drawn > 0 && r.Keys.Count > 0 && r.Playing == 0) problems.Add("animation never playing");
            if (r.MissingParts.Count > 0) problems.Add("no model for " + string.Join(", ", r.MissingParts));
            if (r.Nan > 0) problems.Add("broken bones (NaN)");
            if (r.Collapsed > 0) problems.Add("collapsed pose (zero-size bones)");
            if (!r.Giant && r.Farthest > 10) problems.Add($"body moves {r.Farthest:0} yalms away");
            foreach (var key in r.Keys)
            {
                if (key.StartsWith('(')) { problems.Add($"row has no key {key}"); continue; }
                if (!paths.Contains($"chara/action/{key}.tmb")) problems.Add($"{key}.tmb not loaded");
                var file = key[(key.LastIndexOf('/') + 1)..];
                if (!paths.Any(p => p.EndsWith(".pap") && p.Contains(file))) problems.Add($"{file}.pap not loaded");
            }
            var line = $"{(problems.Count > 0 ? "FAIL" : "ok  ")}  [{r.Category}] {r.Name}" + (problems.Count > 0 ? ": " + string.Join("; ", problems) : "");
            // For the failures, what the character did load (no files at all: it never got as far as loading).
            if (problems.Count > 0 && Kind != ShowcaseKind.Animations)
                line += auditFiles.TryGetValue(r.Address, out var files) && !files.IsEmpty
                    ? "\n" + string.Join("\n", files.Keys.Order().Select(f => "        " + f))
                    : "\n        (no files resolved for it)";
            lines.Add((problems.Count > 0, line));
        }
        var fails = lines.Count(l => l.Fail);
        var text = $"{Kind} audit, {DateTime.Now:yyyy-MM-dd HH:mm}: {fails} of {lines.Count} characters fail.\n" +
            "Checks: model created, animation playing, its .tmb/.pap loaded (Penumbra), no broken or collapsed bones, body stays near its spot.\n" +
            "Passing doesn't prove it shows: a missing weapon or material wouldn't be caught.\n\n" +
            string.Join("\n", lines.OrderByDescending(l => l.Fail).ThenBy(l => l.Text).Select(l => l.Text)) + "\n";
        var path = Path.Combine(Svc.PluginInterface.GetPluginConfigDirectory(), "showcase-audit.txt");
        try { File.WriteAllText(path, text); AuditStatus = $"Audit done: {fails} of {lines.Count} fail. Written to {path}"; }
        catch (Exception e) { AuditStatus = $"Audit done, but writing {path} failed: {e.Message}"; }
    }

    public static void Dispose()
    {
        Despawn();
        RestoreTimelines();
    }
}
