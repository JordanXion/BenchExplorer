// SPDX-License-Identifier: AGPL-3.0-or-later
// See NOTICE.md.

namespace Hyperborea;

/// <summary>
/// Areas from the loaded map's planning layouts (planmap, planevent, planlive), drawn by <see cref="Gui.AreaOverlay"/>.
/// Trigger areas (EventRange, ExitRange, CollisionBox, GimmickRange) store their shape: cylinder (radius scale.X, height
/// scale.Y) or box (half extents = scale). Spawn areas (PopRange) have no shape: a centre, a scale and up to 20 spawn offsets.
/// </summary>
public static class Areas
{
    public enum Category { Fate, Hunt, Gimmick, Gathering, MobArea, Quest, Misc }
    public enum Shape { Cylinder, Box, Spawn }

    public static readonly string[] CategoryNames = ["FATEs", "Hunts", "Gimmicks", "Gathering", "Mob areas", "Quest areas", "Other"];
    public static readonly string[] CategoryTooltips =
    [
        "FATE zones (FATE_* layers) and, on debug maps, their spawn areas.",
        "Debug maps: hunt spawn areas (LVD_mobhunt); a behemoth stands at each.",
        "Debug Field 3: gimmick spawn points (LVD_Gimmick01-11) and range.",
        "Gathering spawn areas (debug Field 3: logging/mining) and fishing spots.",
        "Areas in the LVD_Bnpc layers, likely mob territories (a guess).",
        "Areas and blockers in quest layers (QST_*).",
        "Everything else: LVD_etc / LVD_BASE ranges, zone exits, lifts.",
    ];

    public record Area(Category Category, Shape Shape, Vector3 Position, float RotationY, Vector3 Scale, string Layer, string Type, Vector3[] SpawnPoints);

    public static readonly List<Area> List = [];
    public static readonly int[] Counts = new int[CategoryNames.Length];

    public static void Clear()
    {
        List.Clear();
        Array.Clear(Counts);
    }

    public static void Add(Area a)
    {
        List.Add(a);
        Counts[(int)a.Category]++;
    }

    public static Category CategoryFor(string file, string layer)
    {
        if (layer.StartsWith("FATE", StringComparison.OrdinalIgnoreCase)) return Category.Fate;
        if (layer.Contains("mobhunt", StringComparison.OrdinalIgnoreCase)) return Category.Hunt;
        if (layer.Contains("Gimmick", StringComparison.OrdinalIgnoreCase)) return Category.Gimmick;
        if (file == "planlive") return Category.Gathering;
        if (layer.StartsWith("QST_")) return Category.Quest;
        if (layer.StartsWith("LVD_Bnpc", StringComparison.OrdinalIgnoreCase)) return Category.MobArea;
        return Category.Misc;
    }
}
