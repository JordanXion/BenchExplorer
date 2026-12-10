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
                // The showcase maps need Penumbra (animations, gear model entries).
                var needsPenumbra = Showcase.NeedsPenumbra(Bench.Scenes[i].Showcase) && !Showcase.PenumbraLoaded;
                if (needsPenumbra && selected == i) selected = 0;
                if (needsPenumbra) ImGui.BeginDisabled();
                if (ImGui.RadioButton(Bench.Scenes[i].Name, selected == i)) selected = i;
                if (needsPenumbra) ImGui.EndDisabled();
                ImGuiEx.Tooltip(Bench.Scenes[i].Lvb ?? $"Zone {Showcase.Territory}, clear skies at 13:00. A grid of the benchmark's {Bench.Scenes[i].Showcase.ToString().ToLowerInvariant()}.");
                if (needsPenumbra)
                {
                    ImGui.SameLine();
                    ImGuiEx.Text(EColor.RedBright, "Needs Penumbra");
                    ImGuiEx.Tooltip("The showcase maps need Penumbra: it serves the benchmark animations and the gear model entries for new gear.\nInstall and enable Penumbra to use it.");
                }
                // The animation map's grid category and browser, under its entry while it's selected and loaded.
                if (selected == i && Bench.Active && Bench.Scenes[i].Showcase == ShowcaseKind.Animations)
                {
                    ImGui.Indent();
                    Showcase.DrawAnimationControls();
                    ImGui.Unindent();
                }
            }
            var scene = Bench.Scenes[selected];

            var canLoad = Utils.CanUse() && !Bench.Active;
            if (!canLoad) ImGui.BeginDisabled();
            if (ImGui.Button("Load")) Bench.Load(scene);
            if (!canLoad) ImGui.EndDisabled();
            ImGuiEx.Tooltip(Bench.Active ? "Revert before loading another map." : "The first load of a map unpacks its files from the benchmark, so it takes longer.");
            ImGui.SameLine();
            if (!P.Enabled) ImGui.BeginDisabled();
            if (ImGuiEx.IconButtonWithText(FontAwesomeIcon.Undo, "Revert")) Utils.Revert();
            if (!P.Enabled) ImGui.EndDisabled();
            ImGui.SameLine();
            if (ImGuiEx.IconButton(FontAwesomeIcon.Compass)) P.CompassWindow.IsOpen = !P.CompassWindow.IsOpen;
            ImGui.SameLine();
            if (ImGuiEx.IconButton(FontAwesomeIcon.Cog)) P.SettingsWindow.IsOpen = true;

            if (ImGui.CollapsingHeader("Overlay", ImGuiTreeNodeFlags.DefaultOpen))
            {
                if (ImGui.Checkbox("Show overlay", ref C.BenchOverlay)) ECommons.Configuration.EzConfig.Save();
                ImGuiEx.Tooltip("Draws the map's areas from its layout data: FATE zones, spawn areas, quest areas and more.\nThe counts are for the loaded map.");
                var drawing = ImGui.GetFrameCount() - AreaOverlay.LastDrawFrame <= 2;
                ImGuiEx.TextWrapped(ImGuiColors.DalamudGrey, $"{Areas.List.Count} areas on this map, overlay {(drawing ? $"drawing {AreaOverlay.LastDrawn} in range" : "not drawing")}" +
                    (drawing ? "" : $" (map loaded: {Bench.Active}, areas: {Areas.List.Count > 0})"));
                if (!C.BenchOverlay) ImGui.BeginDisabled();
                ImGui.Indent();
                for (var i = 0; i < Areas.CategoryNames.Length; i++)
                {
                    Areas.Enabled((Areas.Category)i);
                    if (ImGui.Checkbox($"{Areas.CategoryNames[i]} ({Areas.Counts[i]})", ref C.BenchOverlayCategories[i])) ECommons.Configuration.EzConfig.Save();
                    ImGuiEx.Tooltip(Areas.CategoryTooltips[i]);
                }
                ImGui.Spacing();
                if (ImGui.Checkbox("Layer names", ref C.BenchOverlayLabels)) ECommons.Configuration.EzConfig.Save();
                ImGui.SameLine();
                if (ImGui.Checkbox("Fill", ref C.BenchOverlayFill)) ECommons.Configuration.EzConfig.Save();
                ImGui.SameLine();
                if (ImGui.Checkbox("Spawn points", ref C.BenchOverlaySpawnPoints)) ECommons.Configuration.EzConfig.Save();
                ImGuiEx.Tooltip("Dots for the individual spawn positions stored in spawn areas.");
                ImGui.SetNextItemWidth(200);
                if (ImGui.SliderFloat("Distance", ref C.BenchOverlayDistance, 20f, 5000f, "%.0f")) ECommons.Configuration.EzConfig.Save();
                ImGui.Unindent();
                if (!C.BenchOverlay) ImGui.EndDisabled();
            }
            if (ImGui.CollapsingHeader("NPCs and mobs"))
            {
                if (ImGui.Checkbox("Varied NPC placeholders", ref C.BenchVariedNpcs)) ECommons.Configuration.EzConfig.Save();
                ImGuiEx.Tooltip("Each unknown NPC shows a story character chosen from its ID (the same ID always gets the same one).\nThe most common NPC on a map, and every NPC when this is off, uses the placeholder NPC set under Debug.\nApplies on next Load.");
                if (ImGui.Checkbox("Show mobs on debug maps", ref C.BenchMobPlaceholders)) ECommons.Configuration.EzConfig.Save();
                ImGuiEx.Tooltip("The debug maps still have their mob placements. Each mob type is shown as its own monster species.\nOff: mobs are removed. Applies on next Load.");
                ImGui.Indent();
                if (ImGui.Checkbox("Mob names", ref C.BenchMobNames)) ECommons.Configuration.EzConfig.Save();
                ImGuiEx.Tooltip("Real nameplates on the mobs, coloured like passive enemies, e.g. \"Enemy 20177\" or \"FATE Enemy 20687\".\nThe number is the benchmark mob (BNpcBase) ID; the benchmark has no names for them.");
                if (ImGui.Checkbox("Benchmark monster models", ref C.BenchMobModels)) ECommons.Configuration.EzConfig.Save();
                ImGuiEx.Tooltip("Shows the monster models the benchmark ships (19 new to retail, then 8 retail ones) on the mobs, one per mob type.\nThe benchmark has no data on which monster each mob really is, so the pairing is arbitrary.\nOff: the placeholder species. Applies on next Load.");
                ImGui.Unindent();
                if (ImGui.Checkbox("NPC and object IDs as names", ref C.BenchNpcIdNames)) ECommons.Configuration.EzConfig.Save();
                ImGuiEx.Tooltip("Names benchmark NPCs \"NPC 1060913\" and event objects \"EventObject 2015723\" (their benchmark IDs).");
                if (ImGui.Checkbox("Show event objects", ref C.BenchVisibleObjects)) ECommons.Configuration.EzConfig.Save();
                ImGuiEx.Tooltip("Quest and FATE objects retail doesn't know show as a targetable mimic.\nOff: invisible. Applies on next Load.");
                ImGui.SetNextItemWidth(160);
                if (ImGui.Combo("Quest markers", ref C.BenchQuestMarkers, ["Off", "All quest NPCs", "One per quest"])) ECommons.Configuration.EzConfig.Save();
                ImGuiEx.Tooltip("The game's quest marker above NPCs placed in quest layers (QST_*).\nThe benchmark has no quest data, so which NPC gives a quest is unknown: \"One per quest\" marks the first NPC of each layer.\nMain vs side marker is guessed from the layer name.");
                ImGui.Indent();
                if (ImGui.Checkbox("Quest names as titles", ref C.BenchQuestTitles)) ECommons.Configuration.EzConfig.Save();
                ImGuiEx.Tooltip("Shows the quest layer name under the NPC's name, e.g. <Quest EveRmc105>.");
                ImGui.Unindent();
            }
            if (ImGui.CollapsingHeader("Debug"))
            {
                if (ImGui.Checkbox("Log every redirect and disk read", ref C.BenchVerboseLog)) ECommons.Configuration.EzConfig.Save();
                if (ImGui.Checkbox("Showcase: no weapons", ref C.BenchShowcaseNoWeapons)) ECommons.Configuration.EzConfig.Save();
                ImGuiEx.Tooltip("Showcase characters spawn without weapons. A test: if a missing character shows up with this on,\nits weapons are what keep it from showing. Applies when characters spawn (Load, or switching the grid).");
                var canAudit = Bench.Active && Showcase.Kind != ShowcaseKind.None && !Showcase.AuditRunning;
                if (!canAudit) ImGui.BeginDisabled();
                if (ImGui.Button($"{(Showcase.Kind == ShowcaseKind.None ? "Animations" : Showcase.Kind.ToString())} Audit###audit")) Showcase.StartAudit();
                if (!canAudit) ImGui.EndDisabled();
                ImGuiEx.Tooltip("Checks every character of the loaded showcase map (Animations: each grid category, about 15 s each) and writes\nwhich fail the checks for a model that won't show to showcase-audit.txt in the plugin's config folder,\nwith the files each failing NPC or monster loaded. Needs a showcase map loaded.");
                if (!Showcase.AuditStatus.IsNullOrEmpty()) ImGuiEx.TextWrapped(ImGuiColors.DalamudGrey, Showcase.AuditStatus);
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
                if (ImGui.Checkbox("Hide NPCs and event objects entirely", ref C.BenchHideEvents)) ECommons.Configuration.EzConfig.Save();
                ImGuiEx.Tooltip("By default, NPCs retail doesn't know become a placeholder NPC and unknown event objects become invisible. Applies on next Load.");
                var npc = (int)C.BenchPlaceholderNpc;
                ImGui.SetNextItemWidth(120);
                if (ImGui.InputInt("Placeholder NPC (ENpcBase ID)", ref npc) && npc > 0)
                {
                    C.BenchPlaceholderNpc = (uint)npc;
                    ECommons.Configuration.EzConfig.Save();
                }
                ImGui.SetNextItemWidth(100);
                var iconMain = (int)C.BenchQuestIconMain;
                if (ImGui.InputInt("Main quest marker icon", ref iconMain) && iconMain > 0) { C.BenchQuestIconMain = (uint)iconMain; ECommons.Configuration.EzConfig.Save(); }
                ImGui.SetNextItemWidth(100);
                var iconSide = (int)C.BenchQuestIconSide;
                if (ImGui.InputInt("Side quest marker icon", ref iconSide) && iconSide > 0) { C.BenchQuestIconSide = (uint)iconSide; ECommons.Configuration.EzConfig.Save(); }
                ImGui.SetNextItemWidth(260);
                if (ImGui.InputText("Skip layout types", ref C.BenchSkipInstanceTypes, 200)) ECommons.Configuration.EzConfig.Save();
                ImGuiEx.Tooltip("Comma-separated layout instance types removed from the maps. 86 (water volumes) crashes the game with benchmark data. Applies on next Load.");
            }
            if (!Bench.Status.IsNullOrEmpty())
                ImGuiEx.TextWrapped(Bench.Active ? EColor.GreenBright : ImGuiColors.DalamudGrey, Bench.Status);
            if (Bench.Active && scene.Showcase != ShowcaseKind.None && !Showcase.Status.IsNullOrEmpty())
                ImGuiEx.TextWrapped(ImGuiColors.DalamudGrey, Showcase.Status);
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
