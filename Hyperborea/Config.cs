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
    /// <summary>Load the bench maps' NPC/event layouts. Off by default: bench NPCs missing from retail crash the game.</summary>
    public bool BenchLoadEvents = false;
    /// <summary>ENpcBase row shown in place of bench NPCs that retail doesn't have (default: a wandering minstrel).</summary>
    public uint BenchPlaceholderNpc = 1000533;
    /// <summary>Blank the NPC/event layouts entirely instead of using placeholders.</summary>
    public bool BenchHideEvents = false;
    /// <summary>Layout instance types removed from every bench .lgb. 86 = WaterRange (crashes retail on Field 1).</summary>
    public string BenchSkipInstanceTypes = "86";
    /// <summary>File extensions never redirected (for narrowing down problems), e.g. "shpk,envb,avfx".</summary>
    public string BenchExcludeExtensions = "";
}
