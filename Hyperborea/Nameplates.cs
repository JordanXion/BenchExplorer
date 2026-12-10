// SPDX-License-Identifier: AGPL-3.0-or-later
// See NOTICE.md.

using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.Gui.NamePlate;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using ObjectTargetableFlags = FFXIVClientStructs.FFXIV.Client.Game.Object.ObjectTargetableFlags;
using GameObjectStruct = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;
using CharacterStruct = FFXIVClientStructs.FFXIV.Client.Game.Character.Character;

namespace Hyperborea;

/// <summary>
/// Real in-game nameplates:
/// - debug mob placeholders (EventNPCs showing a monster species, see <see cref="Placeholders.Mobs"/>): those ENpcBase rows have
///   no name, so the client object's own name is set ("Enemy 20177"), they're made targetable, and the nameplate
///   is coloured like a hostile enemy's (FATE enemies orange); hunt spawn areas show a behemoth ("Hunt Mob 12345678");
/// - benchmark NPCs: named "NPC 1060913"; in quest layers, the game's own quest marker and "&lt;Quest EveRmc105&gt;" as title.
/// </summary>
public static unsafe class Nameplates
{
    // Nameplate colours are packed 0xAABBGGRR.
    const uint EnemyText = 0xFF8080FF; // hostile red (approximation of the game's)
    const uint EnemyEdge = 0xFF000050;
    const uint FateText = 0xFF2EA8FF;  // orange
    const uint FateEdge = 0xFF002A5A;

    /// <summary>Placed NPC per spawned object (matched by position once), and each renamed NPC's original name.</summary>
    static readonly Dictionary<ulong, Bench.PlacedNpc> matched = [];
    static readonly Dictionary<ulong, string> originalNames = [];

    // OnDataUpdate gets every nameplate on every update; OnNamePlateUpdate only the ones the game flags, so the game's own
    // values showed in between (quest markers flickered).
    public static void Init() => Svc.NamePlates.OnDataUpdate += OnDataUpdate;

    public static void Dispose() => Svc.NamePlates.OnDataUpdate -= OnDataUpdate;

    /// <summary>Forget matches from the previous map (called on Load).</summary>
    public static void Reset()
    {
        matched.Clear();
        matchedObjects.Clear();
        redrawing.Clear();
        originalNames.Clear();
    }

    static Bench.PlacedNpc Placed(Dalamud.Game.ClientState.Objects.Types.IGameObject obj)
    {
        if (Bench.PlacedNpcs.Count == 0) return null;
        if (!matched.TryGetValue(obj.GameObjectId, out var n)) matched[obj.GameObjectId] = n = Bench.FindPlacedNpc(obj.Position);
        return n;
    }

    static uint QuestIcon(Bench.PlacedNpc n)
    {
        if (n?.Quest == null || C.BenchQuestMarkers == 0 || (C.BenchQuestMarkers == 2 && !n.First)) return 0;
        return n.Main ? C.BenchQuestIconMain : C.BenchQuestIconSide;
    }

    static void SetName(GameObjectStruct* go, string name)
    {
        var bytes = Encoding.UTF8.GetBytes(name + "\0");
        fixed (byte* p = bytes) go->SetName(p);
    }

    /// <summary>Called every frame: names, targetability and quest markers on the client objects.</summary>
    public static void Update()
    {
        if (!Bench.Active) return;
        foreach (var obj in Svc.Objects)
        {
            if (obj.ObjectKind != ObjectKind.EventNpc) continue;
            var go = (GameObjectStruct*)obj.Address;
            string mobName = null;
            if (Bench.MobNames.TryGetValue(obj.BaseId, out var mob)) mobName = mob.Name;
            else if (obj.BaseId == Placeholders.HuntMob && Bench.FindHuntMob(obj.Position) is { } hunt) mobName = $"Hunt Mob {hunt.InstanceId}";
            if (mobName != null)
            {
                var want = C.BenchMobNames ? mobName : "";
                if (obj.Name.TextValue != want) SetName(go, want);
                if (!go->TargetableStatus.HasFlag(ObjectTargetableFlags.IsTargetable)) go->TargetableStatus |= ObjectTargetableFlags.IsTargetable;
                if (C.BenchMobModels && Bench.MobModels.TryGetValue(obj.BaseId, out var model)) SwapModel(obj.GameObjectId, (CharacterStruct*)go, model);
                continue;
            }
            if (Placeholders.IsEventObjectNpc(obj.BaseId)) continue; // event objects, below
            var n = Placed(obj);
            if (n == null) continue;
            Rename(obj, go, $"NPC {n.BenchId}");
            var icon = QuestIcon(n);
            if (go->NamePlateIconId != icon) go->NamePlateIconId = icon;
        }
        foreach (var obj in Svc.Objects)
        {
            if (obj.ObjectKind != ObjectKind.EventNpc || !Placeholders.IsEventObjectNpc(obj.BaseId)) continue;
            if (!matchedObjects.TryGetValue(obj.GameObjectId, out var id)) matchedObjects[obj.GameObjectId] = id = Bench.FindPlacedObject(obj.Position);
            if (id is not uint benchId) continue;
            var go = (GameObjectStruct*)obj.Address;
            Rename(obj, go, $"EventObject {benchId}");
            if (!go->TargetableStatus.HasFlag(ObjectTargetableFlags.IsTargetable)) go->TargetableStatus |= ObjectTargetableFlags.IsTargetable;
            SwapModel(obj.GameObjectId, (CharacterStruct*)go, Placeholders.EventObjectModel);
        }
    }

    static readonly Dictionary<ulong, uint?> matchedObjects = [];
    static readonly HashSet<ulong> redrawing = [];

    /// <summary>Sets a model no ENpcBase row has (like Brio does): change ModelCharaId, hide, show again once the game is ready.</summary>
    static void SwapModel(ulong id, CharacterStruct* chara, int modelChara)
    {
        var go = (GameObjectStruct*)chara;
        if (redrawing.Contains(id))
        {
            if (go->IsReadyToDraw())
            {
                go->EnableDraw();
                redrawing.Remove(id);
            }
            return;
        }
        if (chara->ModelContainer.ModelCharaId == modelChara) return;
        chara->ModelContainer.ModelCharaId = modelChara;
        go->DisableDraw();
        redrawing.Add(id);
    }

    /// <summary>Gives a placeholder its benchmark-ID name, or back its own name with the option off.</summary>
    static void Rename(Dalamud.Game.ClientState.Objects.Types.IGameObject obj, GameObjectStruct* go, string idName)
    {
        var current = obj.Name.TextValue;
        if (!originalNames.ContainsKey(obj.GameObjectId)) originalNames[obj.GameObjectId] = current;
        var name = C.BenchNpcIdNames ? idName : originalNames[obj.GameObjectId];
        if (current != name) SetName(go, name);
    }

    static void OnDataUpdate(INamePlateUpdateContext context, IReadOnlyList<INamePlateUpdateHandler> handlers)
    {
        if (!Bench.Active) return;
        foreach (var h in handlers)
        {
            var obj = h.GameObject;
            if (obj == null) continue;
            // Showcase characters: the game keeps a slot's old nameplate text when the browser puts a new character in it.
            if (Showcase.NameOf(obj.ObjectIndex) is { } shown)
            {
                if (h.Name.TextValue != shown) h.Name = new SeString(new TextPayload(shown));
                continue;
            }
            if (obj.ObjectKind != ObjectKind.EventNpc) continue;
            var isMob = Bench.MobNames.TryGetValue(obj.BaseId, out var mob);
            if (isMob || (obj.BaseId == Placeholders.HuntMob && Bench.HuntMobs.Count > 0))
            {
                if (!C.BenchMobNames) continue;
                var fate = isMob && mob.Name.StartsWith("FATE");
                h.TextColor = fate ? FateText : EnemyText;
                h.EdgeColor = fate ? FateEdge : EnemyEdge;
                continue;
            }
            var n = Placed(obj);
            var icon = QuestIcon(n);
            if (icon == 0) continue;
            h.MarkerIconId = (int)icon;
            if (C.BenchQuestTitles)
            {
                h.TitleParts.LeftQuote = new SeString(new TextPayload("<"));
                h.TitleParts.RightQuote = new SeString(new TextPayload(">"));
                h.TitleParts.Text = new SeString(new TextPayload($"Quest {n.Quest}"));
                h.IsPrefixTitle = false;
                h.DisplayTitle = true;
            }
        }
    }
}
