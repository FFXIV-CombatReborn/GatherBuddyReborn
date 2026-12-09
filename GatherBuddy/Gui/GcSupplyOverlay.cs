using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using FFXIVClientStructs.FFXIV.Component.GUI;
using GatherBuddy.Crafting;
using Lumina.Excel.Sheets;

namespace GatherBuddy.Gui;

public sealed class GcSupplyOverlay : IDisposable
{
    private const string NpcAddon    = "GrandCompanySupplyList";
    private const string TimersAddon = "ContentsInfoDetail";

    private enum Layout { Npc, Timers }

    private bool _enabled;
    private string _statusMessage = string.Empty;
    private Vector4 _statusColor = new(0.7f, 0.7f, 0.7f, 1f);
    private DateTime _statusUntil = DateTime.MinValue;

    public void Enable() => _enabled = true;

    public void Disable() => _enabled = false;

    public void SetEnabled(bool enabled) => _enabled = enabled;

    public void Dispose() => Disable();

    public void Draw()
    {
        if (!_enabled || !GatherBuddy.Config.EnableGcSupplyOverlay)
            return;

        try
        {
            if (TryDraw(NpcAddon, Layout.Npc))
                return;
            TryDraw(TimersAddon, Layout.Timers);
        }
        catch (Exception ex)
        {
            // Never let overlay faults take down the plugin draw loop.
            GatherBuddy.Log.Debug($"[GcSupplyOverlay] Draw skipped: {ex.Message}");
        }
    }

    private unsafe bool TryDraw(string name, Layout layout)
    {
        var addon = Dalamud.GameGui.GetAddonByName(name, 1);
        if (addon.Address == nint.Zero)
            return false;

        var unit = (AtkUnitBase*)addon.Address;
        if (unit == null || !unit->IsVisible || unit->RootNode == null)
            return false;

        // Timers: only when supply-mission values are loaded.
        if (layout == Layout.Timers)
        {
            if (unit->AtkValues == null || unit->AtkValuesCount <= 233)
                return false;
            if ((byte)unit->AtkValues[233].Type != 3)
                return false;
        }

        float width;
        try
        {
            width = Math.Max(280f, unit->RootNode->Width * unit->RootNode->ScaleX * unit->Scale);
        }
        catch
        {
            width = 320f;
        }

        var posX = unit->X;
        var posY = Math.Max(0f, unit->Y - 34f);
        if (float.IsNaN(posX) || float.IsNaN(posY) || float.IsInfinity(posX) || float.IsInfinity(posY))
            return false;

        ImGui.SetNextWindowPos(new Vector2(posX, posY), ImGuiCond.Always);
        ImGui.SetNextWindowSize(new Vector2(width, 0), ImGuiCond.Always);

        const ImGuiWindowFlags drawFlags =
            ImGuiWindowFlags.NoDecoration
            | ImGuiWindowFlags.NoMove
            | ImGuiWindowFlags.AlwaysAutoResize
            | ImGuiWindowFlags.NoSavedSettings
            | ImGuiWindowFlags.NoFocusOnAppearing
            | ImGuiWindowFlags.NoNav;

        var winId = layout == Layout.Npc ? "###GcSupplyNpc" : "###GcSupplyTimers";
        if (!ImGui.Begin(winId, drawFlags))
        {
            ImGui.End();
            return true;
        }

        try
        {
            using (VulcanUiStyle.PushTheme())
            {
                if (ImGui.Button("Create Vulcan list from supply", new Vector2(Math.Max(160f, width - 16f), 0)))
                {
                    // Snapshot pointer only for this click; re-validate in TryCreateList.
                    TryCreateList(name, layout);
                }

                if (ImGui.IsItemHovered())
                    ImGui.SetTooltip("Create a crafting list from these items.");

                if (DateTime.UtcNow < _statusUntil && _statusMessage.Length > 0)
                {
                    ImGui.SameLine();
                    ImGui.TextColored(_statusColor, _statusMessage);
                }
            }
        }
        finally
        {
            ImGui.End();
        }

        return true;
    }

    private void SetStatus(string message, bool ok)
    {
        _statusMessage = message;
        _statusColor = ok
            ? new Vector4(0.45f, 1.00f, 0.45f, 1f)
            : new Vector4(1.00f, 0.55f, 0.45f, 1f);
        _statusUntil = DateTime.UtcNow.AddSeconds(8);
        if (!ok)
            GatherBuddy.Log.Warning($"[GcSupplyOverlay] {message}");
    }

    private unsafe void TryCreateList(string addonName, Layout layout)
    {
        try
        {
            var addon = Dalamud.GameGui.GetAddonByName(addonName, 1);
            if (addon.Address == nint.Zero)
            {
                SetStatus("Supply window closed.", false);
                return;
            }

            var unit = (AtkUnitBase*)addon.Address;
            if (unit == null || !unit->IsVisible)
            {
                SetStatus("Supply window closed.", false);
                return;
            }

            var commitments = ReadCommitments(unit, layout);
            if (commitments.Count == 0)
            {
                SetStatus("No craftable supply items found.", false);
                return;
            }

            var manager = GatherBuddy.CraftingListManager;
            if (manager == null)
            {
                SetStatus("Crafting list manager unavailable.", false);
                return;
            }

            var listName = $"GC Supply {DateTime.Now:yyyy-MM-dd HH:mm}";
            var baseName = listName;
            var n = 1;
            while (!manager.IsNameUnique(listName))
                listName = $"{baseName} ({++n})";

            var list = manager.CreateNewList(listName);
            var added = 0;
            foreach (var (recipeId, qty) in commitments)
            {
                if (recipeId == 0 || qty <= 0)
                    continue;
                list.AddRecipe(recipeId, qty);
                added++;
            }

            if (added == 0)
            {
                manager.DeleteList(list.ID);
                SetStatus("No matching recipes for supply items.", false);
                return;
            }

            manager.SaveList(list);
            SetStatus($"Created \"{list.Name}\" ({added} recipes).", true);
            try { GatherBuddy.VulcanWindow?.OpenCraftingListFromExternal(list); }
            catch { /* list is saved; open is best-effort */ }
        }
        catch (Exception ex)
        {
            SetStatus($"Failed: {ex.Message}", false);
        }
    }

    private unsafe List<(uint RecipeId, int Quantity)> ReadCommitments(AtkUnitBase* unit, Layout layout)
    {
        var results = new List<(uint RecipeId, int Quantity)>();
        if (unit == null || unit->AtkValues == null)
            return results;

        var recipeSheet = Dalamud.GameData.GetExcelSheet<Recipe>();
        if (recipeSheet == null)
            return results;

        var itemToRecipe = new Dictionary<uint, uint>();
        foreach (var recipe in recipeSheet)
        {
            var resultId = recipe.ItemResult.RowId;
            if (resultId == 0)
                continue;
            itemToRecipe.TryAdd(resultId, recipe.RowId);
        }

        int itemBase;
        int jobOff;
        int[] qtyOffs;
        if (layout == Layout.Timers)
        {
            itemBase = 233;
            jobOff = 8;
            qtyOffs = [1, 2, 6, 8, 11, 16];
        }
        else
        {
            itemBase = 425;
            jobOff = -360;
            qtyOffs = [1, 2, 7, 13, 16, -16];
        }

        const int rowCount = 8;
        var values = unit->AtkValues;
        var valueCount = unit->AtkValuesCount;

        for (var i = 0; i < rowCount; i++)
        {
            var idx = itemBase + i;
            if (idx < 0 || idx >= valueCount)
                continue;

            try
            {
                ref var itemVal = ref values[idx];
                if ((byte)itemVal.Type == 0)
                    continue;

                var itemId = (uint)itemVal.Int;
                if (itemId == 0)
                    continue;

                var qty = 0;
                foreach (var off in qtyOffs)
                {
                    var qIdx = idx + off;
                    if (qIdx < 0 || qIdx >= valueCount)
                        continue;
                    var q = values[qIdx].Int;
                    if (q > qty && q is > 0 and < 1000)
                        qty = q;
                }

                if (qty <= 0)
                    qty = 1;

                if (!itemToRecipe.TryGetValue(itemId, out var recipeId))
                    continue;

                var jobIdx = idx + jobOff;
                uint preferredJob = 0;
                if (jobIdx >= 0 && jobIdx < valueCount)
                    preferredJob = TextureIdToJob(values[jobIdx].Int);

                if (preferredJob != 0)
                {
                    foreach (var recipe in recipeSheet)
                    {
                        if (recipe.ItemResult.RowId != itemId)
                            continue;
                        if (recipe.CraftType.RowId + 8 == preferredJob)
                        {
                            recipeId = recipe.RowId;
                            break;
                        }
                    }
                }

                var yield = 1;
                if (recipeSheet.TryGetRow(recipeId, out var rec))
                    yield = Math.Max(1, (int)rec.AmountResult);

                var crafts = Math.Max(1, (int)Math.Ceiling(qty / (double)yield));
                results.Add((recipeId, crafts));
            }
            catch
            {
                break;
            }
        }

        return results;
    }

    private static uint TextureIdToJob(int textureId)
        => textureId switch
        {
            62008 => 8,
            62009 => 9,
            62010 => 10,
            62011 => 11,
            62012 => 12,
            62013 => 13,
            62014 => 14,
            62015 => 15,
            _ => 0,
        };
}
