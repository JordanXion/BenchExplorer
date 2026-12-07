// SPDX-License-Identifier: AGPL-3.0-or-later
// See NOTICE.md.

using ECommons.ExcelServices;

namespace Hyperborea.Gui;

public static class BenchUI
{
    static int selected = 0;

    public static void Draw()
    {
        if (!ImGuiGroup.BeginGroupBox("BenchmarkMaps")) return;
        ImGui.PushID("bench");
        try
        {
            ImGui.SetNextItemWidth(260);
            if (ImGui.InputText("Benchmark folder", ref C.BenchPath, 500)) ECommons.Configuration.EzConfig.Save();
            ImGuiEx.Tooltip("The benchmark's install folder, e.g. D:/EvercoldBench (or its 'game' folder).");
            if (Bench.SqpackDir(C.BenchPath) == null)
            {
                ImGuiEx.TextWrapped(EColor.RedBright, "Benchmark data not found in that folder.");
                return;
            }
            if (BenchLoader.Error != null)
            {
                ImGuiEx.TextWrapped(EColor.RedBright, BenchLoader.Error);
                return;
            }

            selected = Math.Clamp(selected, 0, Bench.Scenes.Length - 1);
            for (var i = 0; i < Bench.Scenes.Length; i++)
            {
                if (ImGui.RadioButton(Bench.Scenes[i].Name, selected == i)) selected = i;
                ImGuiEx.Tooltip(Bench.Scenes[i].Lvb);
            }
            var scene = Bench.Scenes[selected];

            ImGuiEx.Text("Spawn:");
            UI.CoordBlock("X:", ref scene.Spawn.X);
            ImGui.SameLine();
            UI.CoordBlock("Y:", ref scene.Spawn.Y);
            ImGui.SameLine();
            UI.CoordBlock("Z:", ref scene.Spawn.Z);

            var canLoad = Utils.CanUse() && !Bench.Busy && !Bench.Active;
            if (!canLoad) ImGui.BeginDisabled();
            if (ImGui.Button("Load")) Bench.RequestLoad(scene);
            if (!canLoad) ImGui.EndDisabled();
            ImGuiEx.Tooltip(Bench.Active ? "Revert before loading another map." : "The first load of a map unpacks its files from the benchmark, which takes a while.");
            ImGui.SameLine();
            if (!P.Enabled) ImGui.BeginDisabled();
            if (ImGuiEx.IconButtonWithText(FontAwesomeIcon.Undo, "Revert")) Utils.Revert();
            if (!P.Enabled) ImGui.EndDisabled();
            ImGui.SameLine();
            if (ImGuiEx.IconButton(FontAwesomeIcon.Compass)) P.CompassWindow.IsOpen = !P.CompassWindow.IsOpen;
            ImGui.SameLine();
            if (ImGuiEx.IconButton(FontAwesomeIcon.Cog)) P.SettingsWindow.IsOpen = true;

            var donor = (int)C.BenchDonorTerritory;
            ImGui.SetNextItemWidth(100);
            if (ImGui.InputInt("Donor zone", ref donor) && donor > 0)
            {
                C.BenchDonorTerritory = (uint)donor;
                ECommons.Configuration.EzConfig.Save();
            }
            ImGui.SameLine();
            ImGuiEx.Text(ExcelTerritoryHelper.NameExists(C.BenchDonorTerritory) ? ExcelTerritoryHelper.GetName(C.BenchDonorTerritory) : "?");
            ImGuiEx.Tooltip("The retail zone used as a container: its level file is swapped for the benchmark map while one is loaded. Weather and music come from this zone.");

            if (ImGui.CollapsingHeader("Debug"))
            {
                if (ImGui.Checkbox("Log every redirect and disk read", ref C.BenchVerboseLog)) ECommons.Configuration.EzConfig.Save();
                if (ImGui.Checkbox("Load original NPC/event layouts (crashes)", ref C.BenchLoadEvents)) ECommons.Configuration.EzConfig.Save();
                ImGuiEx.Tooltip("By default unknown bench NPCs become a placeholder NPC and unknown event objects become invisible. Applies on next Load.");
                if (ImGui.Checkbox("Hide NPCs and event objects entirely", ref C.BenchHideEvents)) ECommons.Configuration.EzConfig.Save();
                ImGuiEx.Tooltip("Fallback if a map crashes with placeholders. Applies on next Load.");
                var npc = (int)C.BenchPlaceholderNpc;
                ImGui.SetNextItemWidth(120);
                if (ImGui.InputInt("Placeholder NPC (ENpcBase ID)", ref npc) && npc > 0)
                {
                    C.BenchPlaceholderNpc = (uint)npc;
                    ECommons.Configuration.EzConfig.Save();
                }
                ImGui.SetNextItemWidth(260);
                if (ImGui.InputText("Skip layout types", ref C.BenchSkipInstanceTypes, 200)) ECommons.Configuration.EzConfig.Save();
                ImGuiEx.Tooltip("Comma-separated layout instance types removed from the maps. 41 = zone exit, 86 = water range, 90 = culling box, 92 = unknown. Applies on next Load.");
                ImGui.SetNextItemWidth(260);
                if (ImGui.InputText("Skip extensions", ref C.BenchExcludeExtensions, 200)) ECommons.Configuration.EzConfig.Save();
                ImGuiEx.Tooltip("Comma-separated file types to leave out, e.g. shpk,envb,avfx,scd. Applies on next Load.");
                ImGuiEx.Text(BenchLoader.Stats);
            }
            if (!Bench.Status.IsNullOrEmpty())
                ImGuiEx.TextWrapped(Bench.Active ? EColor.GreenBright : ImGuiColors.DalamudGrey, Bench.Status);
        }
        catch (Exception e)
        {
            ImGuiEx.Text(e.ToString());
        }
        finally
        {
            ImGui.PopID();
            ImGuiGroup.EndGroupBox();
        }
    }
}
