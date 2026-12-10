// SPDX-License-Identifier: AGPL-3.0-or-later
// See NOTICE.md.

using System.Buffers.Binary;
using System.Globalization;
using Dalamud.Memory;
using FFXIVClientStructs.FFXIV.Client.System.Framework;

namespace Hyperborea;

/// <summary>
/// Monster models the benchmark ships (it loads them at runtime, probably for its cutscene), shown on the debug maps' mobs.
/// The mobs' own BNpcBase rows are blank in retail and in the benchmark, so which monster a mob really is stays unknown:
/// each mob type just gets the next model here (see <see cref="Bench"/> mob ranks).
///
/// The first 19 are ModelChara rows that are new in the benchmark (m1006, a huge giant, is patched too but only shown in the showcase). Retail has those row IDs, but blank, so the client's
/// copy of the sheet is patched in memory with the benchmark's values; their model files are retail-missing and get served
/// from the benchmark like map files. The last 8 are retail rows of other monsters the benchmark loads.
/// </summary>
public static unsafe class BenchModels
{
    /// <summary>Benchmark ModelChara rows (columns in sheet order, as in the benchmark's ModelChara).</summary>
    static readonly (uint Row, string Values)[] NewRows =
    [
        (5029, "3,296,8,1,13675,3,false,false,0,0,false,false,false,false,false,100,false,100,0,6,4.50042,50,4"), // m0296 b0008 v1
        (5030, "3,62,2,1,13674,2,false,false,0,0,false,false,false,false,false,100,false,100,0,0,2.63244,80,2.5"), // m0062 b0002 v1
        (5031, "3,603,2,1,13679,1,false,false,0,11,false,false,false,false,false,100,false,0,0,0,3.23056,0,0"), // m0603 b0002 v1
        (5037, "3,177,10,1,3178,1,false,false,0,0,false,false,false,false,false,100,false,0,0,0,3.63019,60,1"), // m0177 b0010 v1
        (5045, "3,417,3,1,13677,1,false,false,0,0,false,false,false,false,false,100,false,100,0,0,5.87394,0,0"), // m0417 b0003 v1
        (5054, "3,416,5,1,13676,3,false,false,0,-20,false,false,false,false,false,100,false,100,0,0,6.28051,100,0"), // m0416 b0005 v1
        (5055, "3,420,9,1,13678,1,false,false,0,0,false,false,false,false,false,100,false,100,0,0,10.0907,0,0"), // m0420 b0009 v1
        (5082, "3,8540,1,1,13001,1,false,false,0,0,false,false,false,false,false,100,false,100,0,0,0.542459,100,0"), // m8540 b0001 v1
        (5084, "3,8542,1,1,13001,1,false,false,0,0,false,false,false,false,false,100,false,100,0,0,0.368285,100,0"), // m8542 b0001 v1
        (5086, "3,8544,1,1,3449,1,false,false,0,0,false,false,false,false,false,100,false,100,0,0,0.652348,100,0"), // m8544 b0001 v1
        (5087, "3,8545,1,1,3449,1,false,false,0,0,false,false,false,false,false,100,false,100,0,0,0.745678,100,0"), // m8545 b0001 v1
        (4819, "3,1006,1,1,13001,1,false,false,0,0,false,false,false,false,false,100,false,100,0,0,4279.65,0,0"), // m1006 b0001 v1 (giant: showcase only)
        (5145, "3,392,1,4,3760,1,false,false,0,0,false,false,false,false,false,100,false,100,0,0,4.15934,100,0"), // m0392 b0001 v4
        (5163, "3,989,1,5,13581,1,false,false,0,0,false,false,false,false,false,100,false,100,0,0,1.89506,100,0"), // m0989 b0001 v5
        (5164, "3,989,1,6,13581,1,false,false,0,0,false,false,false,false,false,100,false,100,0,0,1.89506,100,0"), // m0989 b0001 v6
        (5165, "3,1013,1,2,13681,1,false,false,0,0,false,false,false,false,false,100,false,100,0,0,2.56461,100,0"), // m1013 b0001 v2
        (5194, "3,1027,1,2,13001,1,false,false,0,0,false,false,false,false,false,100,false,100,0,0,3.64831,100,0"), // m1027 b0001 v2
        (5196, "3,989,2,1,13581,1,false,false,0,0,false,false,false,false,false,100,false,100,0,0,1.89506,100,0"), // m0989 b0002 v1
        (5197, "3,989,3,1,13581,1,false,false,0,0,false,false,false,false,false,100,false,100,0,0,1.89506,100,0"), // m0989 b0003 v1
        (5198, "3,989,4,1,13581,1,false,false,0,0,false,false,false,false,false,100,false,100,0,0,1.89506,100,0"), // m0989 b0004 v1
    ];

    /// <summary>Retail ModelChara rows for the other monsters the benchmark loads (m0195, m0987, m0989, m7102, m8002, m8026, m9992, m9994).</summary>
    static readonly int[] RetailRows = [646, 4727, 4729, 1930, 423, 451, 4473, 476];

    /// <summary>
    /// Variant tables (.imc) of bodies retail has but the benchmark added variants to (m0392 b1 v4, m0989 b1 v5/v6): retail's copy
    /// doesn't list them, so those mobs were invisible. The benchmark's copy is served instead (see Bench.PreferBench).
    /// </summary>
    public static readonly HashSet<string> BenchOnlyVariantFiles =
    [
        "chara/monster/m0392/obj/body/b0001/b0001.imc",
        "chara/monster/m0989/obj/body/b0001/b0001.imc",
    ];

    /// <summary>ModelChara per mob rank: the benchmark's new models first, then the retail ones.</summary>
    public static readonly int[] Models = [.. NewRows.Select(x => (int)x.Row).Where(x => x != Giant), .. RetailRows];

    /// <summary>m1006, a huge giant: not used for mobs, shown on its own in the monster showcase.</summary>
    public const int Giant = 4819;

    /// <summary>ModelChara layout (identical in retail and the benchmark, 28-byte rows): per column, type and offset. Packed bools are bit n of byte 26.</summary>
    static readonly (string Type, int Offset)[] Layout =
    [
        ("u8", 16), ("u16", 12), ("u8", 17), ("u8", 18), ("u16", 14), ("u8", 19), ("b0", 26), ("b1", 26), ("u8", 20), ("i8", 25),
        ("b2", 26), ("b3", 26), ("b4", 26), ("b5", 26), ("b6", 26), ("u8", 21), ("b7", 26), ("u8", 22), ("u8", 23), ("f32", 0),
        ("f32", 4), ("u8", 24), ("f32", 8),
    ];
    const int RowSize = 28;

    static readonly Dictionary<uint, byte[]> originals = [];
    static bool failed;

    /// <summary>Byte order of the client's sheet data, found by <see cref="Patch"/> (null until then).</summary>
    public static bool? BigEndian { get; private set; }

    /// <summary>Overwrites sheet row data in the client's memory.</summary>
    internal static void WriteRow(byte* data, ReadOnlySpan<byte> bytes)
    {
        MemoryHelper.ChangePermission((nint)data, bytes.Length, MemoryProtection.ReadWrite, out var old);
        bytes.CopyTo(new Span<byte>(data, bytes.Length));
        MemoryHelper.ChangePermission((nint)data, bytes.Length, old);
    }

    /// <summary>Whether the new rows are in the client's sheet (patched once per session; restored on <see cref="Restore"/>).</summary>
    public static bool Patched => originals.Count == NewRows.Length;

    public static bool Patch()
    {
        if (Patched) return true;
        if (failed) return false;
        try
        {
            var exd = Framework.Instance()->ExdModule;
            var sheet = exd->GetSheetByName("ModelChara");
            if (sheet == null) throw new Exception("ModelChara sheet not found");
            // The mimic row (648: m0197 b1 v1) tells where row data starts and its byte order.
            var check = exd->GetRowBySheetAndRowId(sheet, 648);
            if (check == null || check->Data == null) throw new Exception("ModelChara row 648 not found");
            var model = *(ushort*)((byte*)check->Data + 12);
            bool bigEndian;
            if (model == 197) bigEndian = false;
            else if (BinaryPrimitives.ReverseEndianness(model) == 197) bigEndian = true;
            else throw new Exception($"ModelChara row layout not as expected (row 648 model {model})");
            BigEndian = bigEndian;

            foreach (var (rowId, values) in NewRows)
            {
                var row = exd->GetRowBySheetAndRowId(sheet, rowId);
                if (row == null || row->Data == null) throw new Exception($"ModelChara row {rowId} not found");
                var data = (byte*)row->Data;
                var bytes = Encode(values, bigEndian);
                originals[rowId] = new Span<byte>(data, RowSize).ToArray();
                WriteRow(data, bytes);
            }
            PluginLog.Information($"[Bench] ModelChara: {NewRows.Length} benchmark monster rows patched ({(bigEndian ? "big" : "little")}-endian)");
            return true;
        }
        catch (Exception e)
        {
            failed = true;
            PluginLog.Error($"[Bench] ModelChara patch failed, mobs keep the placeholder look: {e.Message}");
            Restore();
            return false;
        }
    }

    public static void Restore()
    {
        if (originals.Count == 0) return;
        try
        {
            var exd = Framework.Instance()->ExdModule;
            var sheet = exd->GetSheetByName("ModelChara");
            foreach (var (rowId, bytes) in originals)
            {
                var row = exd->GetRowBySheetAndRowId(sheet, rowId);
                if (row == null || row->Data == null) continue;
                WriteRow((byte*)row->Data, bytes);
            }
        }
        catch (Exception e)
        {
            PluginLog.Error($"[Bench] ModelChara restore failed: {e.Message}");
        }
        originals.Clear();
    }

    /// <summary>"m0296 b0008 v1" for one of the benchmark's new rows (retail's copy of the sheet has them blank).</summary>
    public static string Describe(int modelChara)
    {
        var row = NewRows.FirstOrDefault(x => x.Row == modelChara);
        if (row.Values == null) return null;
        var v = row.Values.Split(',');
        return $"m{int.Parse(v[1]):D4} b{int.Parse(v[2]):D4} v{v[3]}";
    }

    static byte[] Encode(string values, bool bigEndian)
    {
        var v = values.Split(',');
        if (v.Length != Layout.Length) throw new Exception($"expected {Layout.Length} columns, got {v.Length}");
        var b = new byte[RowSize];
        for (var i = 0; i < v.Length; i++)
        {
            var (type, at) = Layout[i];
            var s = b.AsSpan(at);
            switch (type)
            {
                case "u8": b[at] = byte.Parse(v[i], CultureInfo.InvariantCulture); break;
                case "i8": b[at] = (byte)sbyte.Parse(v[i], CultureInfo.InvariantCulture); break;
                case "u16":
                    var u = ushort.Parse(v[i], CultureInfo.InvariantCulture);
                    if (bigEndian) BinaryPrimitives.WriteUInt16BigEndian(s, u); else BinaryPrimitives.WriteUInt16LittleEndian(s, u);
                    break;
                case "f32":
                    var f = float.Parse(v[i], CultureInfo.InvariantCulture);
                    if (bigEndian) BinaryPrimitives.WriteSingleBigEndian(s, f); else BinaryPrimitives.WriteSingleLittleEndian(s, f);
                    break;
                default: // packed bool bN
                    if (bool.Parse(v[i])) b[at] |= (byte)(1 << (type[1] - '0'));
                    break;
            }
        }
        return b;
    }
}
