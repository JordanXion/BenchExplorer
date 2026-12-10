using ECommons.Configuration;

namespace Hyperborea;
public class Config : IEzConfig
{
    public bool DisableInnCheck = false;
    public uint CurrentMount = 0;
    public bool FastTeleport = false;
    public float NoclipSpeed = 0.25f;
    public bool ForcedFlight = false;
    public string GameVersion = "";
    public uint[] OpcodesZoneDown = [];
    public uint[] OpcodesZoneUp = [];
    public bool ManualOpcodeManagement = false;
    public bool DisableZoneUpAutoDetect = false;
    public string BenchPath = "";
    public uint BenchDonorTerritory = 1190;
    public bool BenchVerboseLog = false;
    /// <summary>ENpcBase row shown in place of bench NPCs that retail doesn't have (default: a wandering minstrel).</summary>
    public uint BenchPlaceholderNpc = 1000533;
    /// <summary>Area overlay master toggle, per-category toggles (see <see cref="Areas.Category"/>) and options.</summary>
    public bool BenchOverlay = true;
    public bool[] BenchOverlayCategories = [true, true, true, false, true, true, true, true, true, false]; // gathering and map boundaries off
    public float BenchOverlayDistance = 1000f;
    public bool BenchOverlayLabels = true;
    public bool BenchOverlayFill = true;
    public bool BenchOverlaySpawnPoints = true;
    /// <summary>Give each unknown NPC a story character chosen from its ID instead of all using <see cref="BenchPlaceholderNpc"/>.</summary>
    public bool BenchVariedNpcs = true;
    /// <summary>Debug maps: show mob placements as monster placeholders (one species per mob ID) instead of removing them.</summary>
    public bool BenchMobPlaceholders = true;
    /// <summary>Debug mobs: show the monster models the benchmark ships instead of the placeholder NPCs' look (see <see cref="BenchModels"/>).</summary>
    public bool BenchMobModels = true;
    /// <summary>Draw enemy-style name labels above the debug mob placeholders.</summary>
    public bool BenchMobNames = true;
    /// <summary>Quest markers above NPCs in quest layers: 0 off, 1 every quest NPC, 2 one per quest (first NPC of the layer).</summary>
    public int BenchQuestMarkers = 1;
    /// <summary>Show the quest layer name (e.g. EveRmc105) as the NPC's nameplate title.</summary>
    public bool BenchQuestTitles = true;
    /// <summary>Show benchmark event objects as a visible, targetable mimic instead of an invisible placeholder.</summary>
    public bool BenchVisibleObjects = true;
    /// <summary>Name benchmark NPCs "NPC 1060913" (their benchmark ENpcBase ID) instead of the placeholder's own name.</summary>
    public bool BenchNpcIdNames = true;
    /// <summary>Nameplate marker icons for main-story-looking and other quest layers.</summary>
    public uint BenchQuestIconMain = 71201;
    public uint BenchQuestIconSide = 71341;
    /// <summary>Blank the NPC/event layouts entirely instead of using placeholders.</summary>
    public bool BenchHideEvents = false;
    /// <summary>Layout instance types removed from every bench .lgb. 86 = WaterRange (crashes retail on Field 1).</summary>
    public string BenchSkipInstanceTypes = "86";
    /// <summary>The game's "Battle effects: others" value while an animation showcase has it on "Show all" (-1: not changed).</summary>
    public int BenchSavedBattleEffectOther = -1;
    /// <summary>Debug: showcase characters spawn without weapons (to test whether a weapon keeps one from showing).</summary>
    public bool BenchShowcaseNoWeapons = false;
}
