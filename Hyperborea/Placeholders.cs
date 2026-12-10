// SPDX-License-Identifier: AGPL-3.0-or-later
// See NOTICE.md.

namespace Hyperborea;

/// <summary>
/// Retail ENpcBase rows used in place of benchmark NPCs and (debug) mobs, which retail has no data for.
/// The benchmark has no appearance or name data for either, so the same benchmark ID always maps to the same placeholder:
/// it shows which placements are the same NPC or mob type, not what they look like.
/// </summary>
public static class Placeholders
{
    /// <summary>
    /// Story characters, every distinct appearance (outfit/look) they have in retail: 454 rows.
    /// Ordered round-robin by character, newest outfit first, so a map with fewer NPCs still gets everyone's latest look.
    /// Each distinct benchmark NPC ID on a map gets the next one (see Bench.LoadNpcs); the largest map has 346.
    /// </summary>
    public static readonly uint[] StoryNpcs =
    [
        1052534, // wandering minstrel
        1040729, // Alphinaud
        1038052, // Alisaie
        1041482, // Y'shtola
        1041481, // Thancred
        1043687, // Urianger
        1044453, // G'raha Tia
        1045169, // Estinien
        1043617, // Tataru
        1050777, // Krile
        1038065, // Zenos yae Galvus
        1041955, // Emet-Selch
        1040231, // Hythlodaeus
        1040218, // Venat
        1038074, // Lyse
        1030663, // Minfilia
        1030676, // Ryne
        1029523, // Gaia
        1018210, // Papalymo
        1018508, // Yda
        1014660, // Haurchefant
        1017833, // Aymeric
        1016769, // Lucia
        1054275, // Wuk Lamat
        1051785, // Koana
        1052404, // Bakool Ja Ja
        1050380, // Gulool Ja Ja
        1051783, // Erenville
        1045836, // Zero
        1054044, // Sphene
        1032766, // Cid
        1058244, // Nero
        1022497, // Raubahn
        1035458, // Merlwyb
        1036958, // Kan-E-Senna
        1043758, // Nanamo Ul Namo
        1021998, // Hien
        1036991, // Yugiri
        1036995, // Gosetsu
        1028865, // Lyna
        1045125, // Varshahn
        1039139, // Fandaniel
        1033587, // Elidibus
        1059570, // Hildibrand
        1045218, // Godbert
        1010827, // Moenbryda
        1029451, // Feo Ul
        1035318, // Matoya
        1038059, // Meteion
        1058245, // Magnai
        1044731, // Sadu
        1042973, // Fordola
        1012125, // Biggs
        1041604, // Wedge
        1032768, // Mikoto
        1040216, // Arenvald
        1025204, // Asahi
        1026167, // Yotsuyu
        1027649, // Gaius
        1033036, // Varis
        1029316, // Ardbert
        1043482, // Lahabrea
        1013223, // Igeyorhm
        1050609, // Otis
        1019565, // Jessie
        1041949, // wandering minstrel (outfit 2)
        1040728, // Alphinaud (outfit 2)
        1038050, // Alisaie (outfit 2)
        1038072, // Y'shtola (outfit 2)
        1040235, // Thancred (outfit 2)
        1041483, // Urianger (outfit 2)
        1044452, // G'raha Tia (outfit 2)
        1042220, // Estinien (outfit 2)
        1035457, // Tataru (outfit 2)
        1045161, // Krile (outfit 2)
        1036301, // Zenos yae Galvus (outfit 2)
        1038061, // Emet-Selch (outfit 2)
        1039136, // Hythlodaeus (outfit 2)
        1040217, // Venat (outfit 2)
        1019712, // Lyse (outfit 2)
        1029425, // Minfilia (outfit 2)
        1030536, // Ryne (outfit 2)
        1015883, // Papalymo (outfit 2)
        1018384, // Yda (outfit 2)
        1012909, // Haurchefant (outfit 2)
        1017696, // Aymeric (outfit 2)
        1015889, // Lucia (outfit 2)
        1051132, // Wuk Lamat (outfit 2)
        1051102, // Koana (outfit 2)
        1047305, // Bakool Ja Ja (outfit 2)
        1049591, // Gulool Ja Ja (outfit 2)
        1046021, // Erenville (outfit 2)
        1045153, // Zero (outfit 2)
        1054043, // Sphene (outfit 2)
        1027086, // Cid (outfit 2)
        1026370, // Nero (outfit 2)
        1022485, // Raubahn (outfit 2)
        1002441, // Merlwyb (outfit 2)
        1003027, // Kan-E-Senna (outfit 2)
        1043690, // Nanamo Ul Namo (outfit 2)
        1019544, // Hien (outfit 2)
        1019713, // Yugiri (outfit 2)
        1036510, // Gosetsu (outfit 2)
        1028109, // Lyna (outfit 2)
        1043611, // Varshahn (outfit 2)
        1038087, // Fandaniel (outfit 2)
        1029544, // Elidibus (outfit 2)
        1058634, // Hildibrand (outfit 2)
        1044624, // Godbert (outfit 2)
        1010131, // Moenbryda (outfit 2)
        1028110, // Feo Ul (outfit 2)
        1011902, // Matoya (outfit 2)
        1038058, // Meteion (outfit 2)
        1018979, // Magnai (outfit 2)
        1038078, // Sadu (outfit 2)
        1036263, // Fordola (outfit 2)
        1007076, // Biggs (outfit 2)
        1041603, // Wedge (outfit 2)
        1027204, // Mikoto (outfit 2)
        1036858, // Arenvald (outfit 2)
        1024696, // Asahi (outfit 2)
        1025229, // Yotsuyu (outfit 2)
        1024692, // Gaius (outfit 2)
        1032679, // Varis (outfit 2)
        1029275, // Ardbert (outfit 2)
        1043481, // Lahabrea (outfit 2)
        1012112, // Igeyorhm (outfit 2)
        1038094, // wandering minstrel (outfit 3)
        1040727, // Alphinaud (outfit 3)
        1036119, // Alisaie (outfit 3)
        1033565, // Y'shtola (outfit 3)
        1033563, // Thancred (outfit 3)
        1040732, // Urianger (outfit 3)
        1041935, // G'raha Tia (outfit 3)
        1041499, // Estinien (outfit 3)
        1033560, // Tataru (outfit 3)
        1045158, // Krile (outfit 3)
        1032619, // Zenos yae Galvus (outfit 3)
        1036933, // Emet-Selch (outfit 3)
        1038062, // Hythlodaeus (outfit 3)
        1039485, // Venat (outfit 3)
        1019559, // Lyse (outfit 3)
        1029346, // Minfilia (outfit 3)
        1029347, // Ryne (outfit 3)
        1010093, // Papalymo (outfit 3)
        1018383, // Yda (outfit 3)
        1007699, // Haurchefant (outfit 3)
        1009751, // Aymeric (outfit 3)
        1012104, // Lucia (outfit 3)
        1050613, // Wuk Lamat (outfit 3)
        1047303, // Koana (outfit 3)
        1036997, // Erenville (outfit 3)
        1043612, // Zero (outfit 3)
        1052536, // Sphene (outfit 3)
        1011900, // Cid (outfit 3)
        1024992, // Nero (outfit 3)
        1019691, // Raubahn (outfit 3)
        1023985, // Nanamo Ul Namo (outfit 3)
        1019096, // Yugiri (outfit 3)
        1025213, // Gosetsu (outfit 3)
        1038053, // Varshahn (outfit 3)
        1035423, // Fandaniel (outfit 3)
        1017303, // Elidibus (outfit 3)
        1057919, // Hildibrand (outfit 3)
        1041606, // Godbert (outfit 3)
        1009780, // Moenbryda (outfit 3)
        1018980, // Sadu (outfit 3)
        1023997, // Fordola (outfit 3)
        1007005, // Biggs (outfit 3)
        1012492, // Wedge (outfit 3)
        1025498, // Mikoto (outfit 3)
        1036299, // Arenvald (outfit 3)
        1024671, // Asahi (outfit 3)
        1025107, // Yotsuyu (outfit 3)
        1032670, // Varis (outfit 3)
        1029152, // Ardbert (outfit 3)
        1013222, // Lahabrea (outfit 3)
        1004762, // Igeyorhm (outfit 3)
        1026491, // wandering minstrel (outfit 4)
        1038051, // Alphinaud (outfit 4)
        1033561, // Alisaie (outfit 4)
        1030675, // Y'shtola (outfit 4)
        1030673, // Thancred (outfit 4)
        1038075, // Urianger (outfit 4)
        1040737, // G'raha Tia (outfit 4)
        1039440, // Estinien (outfit 4)
        1031257, // Tataru (outfit 4)
        1041950, // Krile (outfit 4)
        1021665, // Zenos yae Galvus (outfit 4)
        1036932, // Emet-Selch (outfit 4)
        1036934, // Hythlodaeus (outfit 4)
        1039484, // Venat (outfit 4)
        1018509, // Lyse (outfit 4)
        1028189, // Minfilia (outfit 4)
        1027137, // Ryne (outfit 4)
        1008253, // Papalymo (outfit 4)
        1017827, // Yda (outfit 4)
        1008194, // Aymeric (outfit 4)
        1008193, // Lucia (outfit 4)
        1047346, // Wuk Lamat (outfit 4)
        1043344, // Zero (outfit 4)
        1052535, // Sphene (outfit 4)
        1009453, // Cid (outfit 4)
        1011277, // Nero (outfit 4)
        1015902, // Raubahn (outfit 4)
        1023984, // Nanamo Ul Namo (outfit 4)
        1011896, // Yugiri (outfit 4)
        1025210, // Gosetsu (outfit 4)
        1033586, // Fandaniel (outfit 4)
        1052546, // Hildibrand (outfit 4)
        1041605, // Godbert (outfit 4)
        1023991, // Fordola (outfit 4)
        1003836, // Biggs (outfit 4)
        1006563, // Wedge (outfit 4)
        1019537, // Arenvald (outfit 4)
        1024637, // Asahi (outfit 4)
        1024397, // Yotsuyu (outfit 4)
        1028201, // Ardbert (outfit 4)
        1007804, // Lahabrea (outfit 4)
        1025179, // wandering minstrel (outfit 5)
        1038049, // Alphinaud (outfit 5)
        1028186, // Alisaie (outfit 5)
        1030665, // Y'shtola (outfit 5)
        1028874, // Thancred (outfit 5)
        1033564, // Urianger (outfit 5)
        1040735, // G'raha Tia (outfit 5)
        1036120, // Estinien (outfit 5)
        1025600, // Tataru (outfit 5)
        1040714, // Krile (outfit 5)
        1019764, // Zenos yae Galvus (outfit 5)
        1029306, // Emet-Selch (outfit 5)
        1039483, // Venat (outfit 5)
        1028188, // Minfilia (outfit 5)
        1007083, // Papalymo (outfit 5)
        1016788, // Yda (outfit 5)
        1047302, // Wuk Lamat (outfit 5)
        1042980, // Zero (outfit 5)
        1052410, // Sphene (outfit 5)
        1007004, // Cid (outfit 5)
        1009371, // Nero (outfit 5)
        1013874, // Raubahn (outfit 5)
        1017830, // Nanamo Ul Namo (outfit 5)
        1011670, // Yugiri (outfit 5)
        1024635, // Gosetsu (outfit 5)
        1042518, // Hildibrand (outfit 5)
        1026565, // Godbert (outfit 5)
        1023983, // Fordola (outfit 5)
        1003837, // Wedge (outfit 5)
        1007407, // Arenvald (outfit 5)
        1020428, // Yotsuyu (outfit 5)
        1028107, // Ardbert (outfit 5)
        1007041, // Lahabrea (outfit 5)
        1022494, // wandering minstrel (outfit 6)
        1036118, // Alphinaud (outfit 6)
        1026567, // Alisaie (outfit 6)
        1030537, // Y'shtola (outfit 6)
        1028873, // Thancred (outfit 6)
        1030674, // Urianger (outfit 6)
        1038071, // G'raha Tia (outfit 6)
        1029535, // Estinien (outfit 6)
        1025231, // Tataru (outfit 6)
        1038068, // Krile (outfit 6)
        1019760, // Zenos yae Galvus (outfit 6)
        1029284, // Emet-Selch (outfit 6)
        1039189, // Venat (outfit 6)
        1026572, // Minfilia (outfit 6)
        1003789, // Papalymo (outfit 6)
        1015882, // Yda (outfit 6)
        1045157, // Wuk Lamat (outfit 6)
        1049644, // Sphene (outfit 6)
        1007003, // Cid (outfit 6)
        1011636, // Raubahn (outfit 6)
        1012128, // Nanamo Ul Namo (outfit 6)
        1007097, // Yugiri (outfit 6)
        1024396, // Gosetsu (outfit 6)
        1042477, // Hildibrand (outfit 6)
        1026551, // Godbert (outfit 6)
        1022046, // Fordola (outfit 6)
        1005020, // Arenvald (outfit 6)
        1020184, // Yotsuyu (outfit 6)
        1004760, // Lahabrea (outfit 6)
        1008326, // wandering minstrel (outfit 7)
        1033562, // Alphinaud (outfit 7)
        1022486, // Alisaie (outfit 7)
        1026571, // Y'shtola (outfit 7)
        1026569, // Thancred (outfit 7)
        1030664, // Urianger (outfit 7)
        1036996, // G'raha Tia (outfit 7)
        1029534, // Estinien (outfit 7)
        1019722, // Tataru (outfit 7)
        1016760, // Krile (outfit 7)
        1019698, // Zenos yae Galvus (outfit 7)
        1029273, // Emet-Selch (outfit 7)
        1036937, // Venat (outfit 7)
        1009811, // Minfilia (outfit 7)
        1002276, // Papalymo (outfit 7)
        1010831, // Yda (outfit 7)
        1007002, // Cid (outfit 7)
        1010833, // Raubahn (outfit 7)
        1010828, // Nanamo Ul Namo (outfit 7)
        1021994, // Gosetsu (outfit 7)
        1042476, // Hildibrand (outfit 7)
        1024501, // Godbert (outfit 7)
        1019718, // Fordola (outfit 7)
        1020182, // Yotsuyu (outfit 7)
        1004757, // Lahabrea (outfit 7)
        1008278, // wandering minstrel (outfit 8)
        1030671, // Alphinaud (outfit 8)
        1019541, // Alisaie (outfit 8)
        1019762, // Y'shtola (outfit 8)
        1017826, // Thancred (outfit 8)
        1030538, // Urianger (outfit 8)
        1034502, // G'raha Tia (outfit 8)
        1029468, // Estinien (outfit 8)
        1017832, // Tataru (outfit 8)
        1015833, // Krile (outfit 8)
        1019097, // Zenos yae Galvus (outfit 8)
        1029272, // Emet-Selch (outfit 8)
        1036936, // Venat (outfit 8)
        1003783, // Minfilia (outfit 8)
        1010092, // Yda (outfit 8)
        1007001, // Cid (outfit 8)
        1010832, // Raubahn (outfit 8)
        1002440, // Nanamo Ul Namo (outfit 8)
        1020185, // Gosetsu (outfit 8)
        1026546, // Hildibrand (outfit 8)
        1016756, // Godbert (outfit 8)
        1019098, // Fordola (outfit 8)
        1019707, // Yotsuyu (outfit 8)
        1004756, // Lahabrea (outfit 8)
        1002370, // wandering minstrel (outfit 9)
        1028361, // Alphinaud (outfit 9)
        1017711, // Alisaie (outfit 9)
        1017829, // Y'shtola (outfit 9)
        1017825, // Thancred (outfit 9)
        1028371, // Urianger (outfit 9)
        1034501, // G'raha Tia (outfit 9)
        1028836, // Estinien (outfit 9)
        1012493, // Tataru (outfit 9)
        1018510, // Zenos yae Galvus (outfit 9)
        1028112, // Emet-Selch (outfit 9)
        1036935, // Venat (outfit 9)
        1008252, // Yda (outfit 9)
        1003855, // Cid (outfit 9)
        1008195, // Raubahn (outfit 9)
        1019724, // Gosetsu (outfit 9)
        1026532, // Hildibrand (outfit 9)
        1016755, // Godbert (outfit 9)
        1019099, // Yotsuyu (outfit 9)
        1003840, // Lahabrea (outfit 9)
        1028185, // Alphinaud (outfit 10)
        1017710, // Alisaie (outfit 10)
        1017828, // Y'shtola (outfit 10)
        1015900, // Thancred (outfit 10)
        1026570, // Urianger (outfit 10)
        1034500, // G'raha Tia (outfit 10)
        1019704, // Estinien (outfit 10)
        1012453, // Tataru (outfit 10)
        1018481, // Zenos yae Galvus (outfit 10)
        1003788, // Yda (outfit 10)
        1003787, // Raubahn (outfit 10)
        1019710, // Gosetsu (outfit 10)
        1025670, // Hildibrand (outfit 10)
        1016754, // Godbert (outfit 10)
        1003792, // Lahabrea (outfit 10)
        1026568, // Alphinaud (outfit 11)
        1017687, // Alisaie (outfit 11)
        1016758, // Y'shtola (outfit 11)
        1015899, // Thancred (outfit 11)
        1022006, // Urianger (outfit 11)
        1033918, // G'raha Tia (outfit 11)
        1016782, // Estinien (outfit 11)
        1012207, // Tataru (outfit 11)
        1018053, // Zenos yae Galvus (outfit 11)
        1002275, // Yda (outfit 11)
        1003786, // Raubahn (outfit 11)
        1018487, // Gosetsu (outfit 11)
        1025669, // Hildibrand (outfit 11)
        1015923, // Godbert (outfit 11)
        1017831, // Alphinaud (outfit 12)
        1017686, // Alisaie (outfit 12)
        1012911, // Y'shtola (outfit 12)
        1015842, // Thancred (outfit 12)
        1017685, // Urianger (outfit 12)
        1033917, // G'raha Tia (outfit 12)
        1016781, // Estinien (outfit 12)
        1012189, // Tataru (outfit 12)
        1018375, // Gosetsu (outfit 12)
        1018500, // Hildibrand (outfit 12)
        1015922, // Godbert (outfit 12)
        1017697, // Alphinaud (outfit 13)
        1009805, // Alisaie (outfit 13)
        1012910, // Y'shtola (outfit 13)
        1010127, // Thancred (outfit 13)
        1009020, // Urianger (outfit 13)
        1033916, // G'raha Tia (outfit 13)
        1016761, // Estinien (outfit 13)
        1011890, // Tataru (outfit 13)
        1017712, // Hildibrand (outfit 13)
        1015921, // Godbert (outfit 13)
        1011887, // Alphinaud (outfit 14)
        1009779, // Alisaie (outfit 14)
        1011897, // Y'shtola (outfit 14)
        1008993, // Thancred (outfit 14)
        1007693, // Urianger (outfit 14)
        1032779, // G'raha Tia (outfit 14)
        1015906, // Estinien (outfit 14)
        1011633, // Tataru (outfit 14)
        1011668, // Hildibrand (outfit 14)
        1005513, // Godbert (outfit 14)
        1011886, // Alphinaud (outfit 15)
        1004627, // Alisaie (outfit 15)
        1011889, // Y'shtola (outfit 15)
        1008580, // Thancred (outfit 15)
        1007084, // Urianger (outfit 15)
        1028842, // G'raha Tia (outfit 15)
        1012444, // Estinien (outfit 15)
        1010113, // Tataru (outfit 15)
        1009471, // Hildibrand (outfit 15)
        1009778, // Alphinaud (outfit 16)
        1004146, // Alisaie (outfit 16)
        1011888, // Y'shtola (outfit 16)
        1008255, // Thancred (outfit 16)
        1006579, // Urianger (outfit 16)
        1011644, // G'raha Tia (outfit 16)
        1012111, // Estinien (outfit 16)
        1009686, // Tataru (outfit 16)
        1008968, // Hildibrand (outfit 16)
        1006511, // Alphinaud (outfit 17)
        1003054, // Alisaie (outfit 17)
        1008988, // Y'shtola (outfit 17)
        1007000, // Thancred (outfit 17)
        1005127, // Urianger (outfit 17)
        1005518, // G'raha Tia (outfit 17)
        1012110, // Estinien (outfit 17)
        1007078, // Tataru (outfit 17)
        1008787, // Hildibrand (outfit 17)
        1004626, // Alphinaud (outfit 18)
        1008254, // Y'shtola (outfit 18)
        1004580, // Thancred (outfit 18)
        1005121, // Urianger (outfit 18)
        1005517, // G'raha Tia (outfit 18)
        1007115, // Estinien (outfit 18)
        1008731, // Hildibrand (outfit 18)
        1004145, // Alphinaud (outfit 19)
        1005126, // Y'shtola (outfit 19)
        1003791, // Thancred (outfit 19)
        1003784, // Urianger (outfit 19)
        1008264, // Hildibrand (outfit 19)
        1003053, // Alphinaud (outfit 20)
        1003790, // Y'shtola (outfit 20)
        1003781, // Thancred (outfit 20)
        1005512, // Hildibrand (outfit 20)
        1003782, // Y'shtola (outfit 21)
    ];

    /// <summary>
    /// Monster-model ENpcs whose exact model variant is also used by retail enemies (BNpcBase), so they look like wild mobs,
    /// not mounts or minions: one per species, medium-sized, no nametag of their own. Their nameplate ("Enemy 20177") is set by <see cref="Nameplates"/>; the names here are only for reference.
    /// A map has at most 26 distinct mob IDs (debug v7f1), so every mob type on a map gets its own species.
    /// </summary>
    public static readonly (uint Id, string Name)[] Mobs =
    [
        (1002329, "wild chocobo"),
        (1002335, "coeurl"),
        (1007289, "tonberry"),
        (1002428, "goobbue"),
        (1003237, "direwolf"),
        (1014561, "grizzly"),
        (1002425, "ahriman"),
        (1009910, "griffin"),
        (1018961, "namazu"),
        (1012001, "paissa"),
        (1050156, "kongamato"),
        (1040228, "sanuwa"),
        (1007281, "drake"),
        (1016734, "anzu"),
        (1018596, "striped ray"),
        (1050111, "hound"),
        (1029373, "lightning sprite"),
        (1002330, "imp"),
        (1007276, "porxie"),
        (1002426, "cactuar"),
        (1002556, "dodo"),
        (1037642, "spriggan"),
        (1002733, "rroneek"),
        (1038379, "wild alpaca"),
        (1008436, "korrigan"),
        (1009809, "morbol"),
        (1047324, "funguar"),
        (1002331, "toad"),
        (1008496, "hanuman langur"),
    ];

    /// <summary>
    /// Shown for benchmark event objects retail doesn't have. The client doesn't spawn layout EObjs without the server (neither
    /// sparkle EObj 2001207 nor 2004185 appeared), so these become EventNPCs: this one (the magic bucket) spawns them, then
    /// <see cref="Nameplates"/> swaps their model to <see cref="EventObjectModel"/>, names them "EventObject 2015723" and makes them targetable.
    /// </summary>
    public const uint EventObjectNpc = 1018396;

    /// <summary>
    /// ModelChara of the mimic (monster m0197, the gold coffer). No ENpcBase row uses an enemy-only model, so it's set on the
    /// spawned object at runtime. Found via BNpcName 2566 "mimic" -> BNpcBase 2717 (Penumbra.GameData's BNpc name pairs).
    /// </summary>
    public const int EventObjectModel = 648;

    public static bool IsEventObjectNpc(uint id) => id == EventObjectNpc;

    /// <summary>Behemoth (unnamed ENpc, a model variant retail enemies use), shown at the debug maps' hunt spawn areas.</summary>
    public const uint HuntMob = 1007234;

    /// <summary>Fallback for NPCs not in the map's planevent.lgb: a story NPC chosen from the benchmark ID; stable across loads.</summary>
    public static uint StoryNpcFor(uint benchId) => StoryNpcs[(int)(Mix(benchId) % (uint)StoryNpcs.Length)];

    static uint Mix(uint x)
    {
        x ^= x >> 16; x *= 0x7feb352d;
        x ^= x >> 15; x *= 0x846ca68b;
        return x ^ (x >> 16);
    }
}
