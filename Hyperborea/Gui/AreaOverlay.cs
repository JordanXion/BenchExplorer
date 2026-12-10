// SPDX-License-Identifier: AGPL-3.0-or-later
// See NOTICE.md.

using ECommons.GameHelpers;
using ECommons.SimpleGui;

namespace Hyperborea.Gui;

/// <summary>Draws <see cref="Areas"/> over the game: cylinders as rings, boxes as rotated rectangles, spawn areas as markers.</summary>
public class AreaOverlay : Window
{
    const int Segments = 48;
    const float LabelDistance = 60f;

    static readonly Vector4[] Colors =
    [
        new(1f, 0.8f, 0.2f, 1f),   // FATE: gold
        new(1f, 0.3f, 0.25f, 1f),  // hunt: red
        new(0.75f, 0.45f, 1f, 1f), // gimmick: purple
        new(0.4f, 1f, 0.45f, 1f),  // gathering: green
        new(1f, 0.55f, 0.2f, 1f),  // mob area: orange
        new(0.35f, 0.7f, 1f, 1f),  // quest: blue
        new(0.75f, 0.75f, 0.75f, 1f), // other: grey
        new(0.3f, 1f, 0.95f, 1f),  // paths: cyan
        new(1f, 0.45f, 0.85f, 1f), // markers: pink
        new(1f, 0.15f, 0.15f, 1f), // boundaries: bright red
    ];

    public AreaOverlay() : base("BenchExplorer Areas", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoInputs | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoBringToFrontOnFocus, true)
    {
        Position = Vector2.Zero;
        PositionCondition = ImGuiCond.Always;
        Size = ImGuiHelpers.MainViewport.Size;
        SizeCondition = ImGuiCond.Always;
        EzConfigGui.WindowSystem.AddWindow(this);
        IsOpen = true;
        RespectCloseHotkey = false;
    }

    public override void PreDraw() => ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
    public override void PostDraw() => ImGui.PopStyleVar();

    public override bool DrawConditions() => Bench.Active && C.BenchOverlay && Areas.List.Count > 0 && Player.Available;

    /// <summary>Diagnostics shown in the Overlay settings: frame of the last draw and how many areas it drew.</summary>
    public static long LastDrawFrame;
    public static int LastDrawn;

    /// <summary>World to screen; false if the point is behind the camera.</summary>
    static bool Project(Vector3 world, out Vector2 screen) => Svc.GameGui.WorldToScreen(world, out screen, out _);

    public override void Draw()
    {
        var list = ImGui.GetWindowDrawList();
        var me = Player.Object.Position;
        LastDrawFrame = ImGui.GetFrameCount();
        LastDrawn = 0;
        foreach (var a in Areas.List)
        {
            if (!Areas.Enabled(a.Category)) continue;
            var reach = a.Shape switch { Areas.Shape.Spawn or Areas.Shape.Point => 0, Areas.Shape.Path => 200, _ => MathF.Max(a.Scale.X, a.Scale.Z) };
            var dist = Vector3.Distance(me, a.Position);
            if (dist - reach > C.BenchOverlayDistance) continue;
            LastDrawn++;
            var col = Colors[(int)a.Category];
            var line = ImGui.ColorConvertFloat4ToU32(col);
            var fill = ImGui.ColorConvertFloat4ToU32(col with { W = 0.12f });
            switch (a.Shape)
            {
                case Areas.Shape.Cylinder:
                    Polygon(list, Ring(a.Position, a.Scale.X), line, fill);
                    break;
                case Areas.Shape.Box:
                    Polygon(list, Rect(a.Position, a.RotationY, a.Scale.X, a.Scale.Z), line, fill);
                    break;
                case Areas.Shape.Path:
                    for (var i = 0; i < a.SpawnPoints.Length; i++)
                    {
                        var ok = Project(a.SpawnPoints[i], out var sp);
                        if (ok) list.AddCircleFilled(sp, 3f, line);
                        if (i + 1 < a.SpawnPoints.Length && ok && Project(a.SpawnPoints[i + 1], out var sn)) list.AddLine(sp, sn, line, 2f);
                    }
                    break;
                case Areas.Shape.Point:
                    if (Project(a.Position, out var pt))
                    {
                        list.AddCircle(pt, 7f, line, 12, 2f);
                        list.AddCircleFilled(pt, 2.5f, line);
                    }
                    break;
                case Areas.Shape.Spawn:
                    if (a.Scale.X > 1.5f && a.Category is Areas.Category.Fate or Areas.Category.Hunt)
                        Polygon(list, Ring(a.Position, a.Scale.X), line, fill);
                    if (Project(a.Position, out var c))
                    {
                        list.AddQuadFilled(c + new Vector2(0, -6), c + new Vector2(6, 0), c + new Vector2(0, 6), c + new Vector2(-6, 0), line);
                    }
                    if (C.BenchOverlaySpawnPoints)
                        foreach (var p in a.SpawnPoints)
                            if (Project(a.Position + p, out var s)) list.AddCircleFilled(s, 2.5f, line);
                    break;
            }
            if (C.BenchOverlayLabels && dist < LabelDistance && Project(a.Position + new Vector3(0, 1f, 0), out var lp))
            {
                var text = a.Shape == Areas.Shape.Point ? $"{a.Type} ({a.Layer})" : a.Layer;
                var size = ImGui.CalcTextSize(text);
                var at = lp - size / 2;
                list.AddText(at + new Vector2(1, 1), 0xC0000000, text);
                list.AddText(at, line, text);
            }
        }
    }

    static Vector3[] Ring(Vector3 center, float radius)
    {
        var pts = new Vector3[Segments];
        for (var i = 0; i < Segments; i++)
        {
            var t = MathF.Tau * i / Segments;
            pts[i] = center + new Vector3(radius * MathF.Sin(t), 0, radius * MathF.Cos(t));
        }
        return pts;
    }

    /// <summary>
    /// A rotated rectangle, each side split into short pieces: an edge is only drawn when both its ends project onto the screen,
    /// so with just the 4 corners a box vanished whenever a corner was off-screen or behind the camera.
    /// </summary>
    static Vector3[] Rect(Vector3 center, float rotY, float hx, float hz)
    {
        var (sin, cos) = MathF.SinCos(rotY);
        Vector3 P(float x, float z) => center + new Vector3(x * cos + z * sin, 0, -x * sin + z * cos);
        Vector3[] corners = [P(-hx, -hz), P(hx, -hz), P(hx, hz), P(-hx, hz)];
        const int perSide = Segments / 4;
        var pts = new Vector3[4 * perSide];
        for (var c = 0; c < 4; c++)
            for (var k = 0; k < perSide; k++)
                pts[c * perSide + k] = Vector3.Lerp(corners[c], corners[(c + 1) % 4], (float)k / perSide);
        return pts;
    }

    /// <summary>Outline plus faint fill. Edges with an end behind the camera are skipped; the fill only when all of it is in front.</summary>
    static void Polygon(ImDrawListPtr list, Vector3[] world, uint line, uint fill)
    {
        var screen = new Vector2[world.Length];
        var front = new bool[world.Length];
        var all = true;
        for (var i = 0; i < world.Length; i++)
        {
            front[i] = Project(world[i], out screen[i]);
            all &= front[i];
        }
        if (all && C.BenchOverlayFill)
        {
            list.PathClear();
            foreach (var s in screen) list.PathLineTo(s);
            list.PathFillConvex(fill);
        }
        for (var i = 0; i < world.Length; i++)
        {
            var j = (i + 1) % world.Length;
            if (front[i] && front[j]) list.AddLine(screen[i], screen[j], line, 2f);
        }
    }
}
