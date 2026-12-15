using Dalamud.Bindings.ImGui;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Interface;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Excel.Sheets;
using RebornMaterial;
using System;
using System.Collections.Generic;
using System.Numerics;

namespace GatherBuddy.Gui;

public sealed class GcSupplyOverlay : IDisposable
{
    private const string NpcAddon = "GrandCompanySupplyList";
    private const string TimersAddon = "ContentsInfoDetail";

    private enum Layout { Npc, Timers }

    private bool _enabled;
    private bool _listenersRegistered;
    private bool _npcAddonOpen;
    private bool _timersAddonOpen;
    private string _statusMessage = string.Empty;
    private Vector4 _statusColor = new(0.7f, 0.7f, 0.7f, 1f);
    private DateTime _statusUntil = DateTime.MinValue;

    public void Enable()
    {
        _enabled = true;
        if (!_listenersRegistered)
        {
            Dalamud.AddonLifecycle.RegisterListener(AddonEvent.PostSetup, NpcAddon, OnNpcAddonSetup);
            Dalamud.AddonLifecycle.RegisterListener(AddonEvent.PreFinalize, NpcAddon, OnNpcAddonFinalize);
            Dalamud.AddonLifecycle.RegisterListener(AddonEvent.PostSetup, TimersAddon, OnTimersAddonSetup);
            Dalamud.AddonLifecycle.RegisterListener(AddonEvent.PreFinalize, TimersAddon, OnTimersAddonFinalize);
            _listenersRegistered = true;
            _npcAddonOpen = true;
            _timersAddonOpen = true;
        }
    }

    public void Disable()
    {
        _enabled = false;
        _npcAddonOpen = false;
        _timersAddonOpen = false;
        if (_listenersRegistered)
        {
            Dalamud.AddonLifecycle.UnregisterListener(AddonEvent.PostSetup, NpcAddon, OnNpcAddonSetup);
            Dalamud.AddonLifecycle.UnregisterListener(AddonEvent.PreFinalize, NpcAddon, OnNpcAddonFinalize);
            Dalamud.AddonLifecycle.UnregisterListener(AddonEvent.PostSetup, TimersAddon, OnTimersAddonSetup);
            Dalamud.AddonLifecycle.UnregisterListener(AddonEvent.PreFinalize, TimersAddon, OnTimersAddonFinalize);
            _listenersRegistered = false;
        }
    }

    private void OnNpcAddonSetup(AddonEvent _, AddonArgs __)
        => _npcAddonOpen = true;

    private void OnNpcAddonFinalize(AddonEvent _, AddonArgs __)
        => _npcAddonOpen = false;

    private void OnTimersAddonSetup(AddonEvent _, AddonArgs __)
        => _timersAddonOpen = true;

    private void OnTimersAddonFinalize(AddonEvent _, AddonArgs __)
        => _timersAddonOpen = false;

    public void SetEnabled(bool enabled)
    {
        if (enabled)
        {
            Enable();
        }
        else
        {
            Disable();
        }
    }

    public void Dispose() => Disable();

    public void Draw()
    {
        if (!_enabled || !GatherBuddy.Config.EnableGcSupplyOverlay || (!_npcAddonOpen && !_timersAddonOpen))
        {
            return;
        }

        try
        {
            if (_npcAddonOpen && TryDraw(NpcAddon, Layout.Npc))
            {
                return;
            }

            if (_timersAddonOpen)
            {
                TryDraw(TimersAddon, Layout.Timers);
            }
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
        {
            if (layout == Layout.Npc)
            {
                _npcAddonOpen = false;
            }
            else
            {
                _timersAddonOpen = false;
            }

            return false;
        }

        var unit = (AtkUnitBase*)addon.Address;
        if (unit == null || !unit->IsVisible || unit->RootNode == null)
        {
            return false;
        }

        // Timers: only when supply-mission values are loaded.
        if (layout == Layout.Timers)
        {
            if (unit->AtkValues == null || unit->AtkValuesCount <= 233)
            {
                return false;
            }

            if (!TryReadAtkUInt(in unit->AtkValues[233], out _))
            {
                return false;
            }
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
        {
            return false;
        }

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
                if (M3Widgets.Button("##gc_supply_create", "Create Vulcan list from supply", M3ButtonStyle.Tonal, FontAwesomeIcon.Hammer,
                        Math.Max(160f, width - 16f), tooltip: "Create a crafting list from these items."))
                {
                    // Snapshot pointer only for this click; re-validate in TryCreateList.
                    TryCreateList(name, layout);
                }

                if (DateTime.UtcNow < _statusUntil && _statusMessage.Length > 0)
                {
                    ImGui.PushTextWrapPos(0f);
                    ImGui.TextColored(M3.TextColor(_statusColor), _statusMessage);
                    ImGui.PopTextWrapPos();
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
        {
            GatherBuddy.Log.Warning($"[GcSupplyOverlay] {message}");
        }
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
            {
                listName = $"{baseName} ({++n})";
            }

            var list = manager.CreateNewList(listName);
            var added = 0;
            foreach (var (recipeId, qty) in commitments)
            {
                if (recipeId == 0 || qty <= 0)
                {
                    continue;
                }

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
            try
            { GatherBuddy.VulcanWindow?.OpenCraftingListFromExternal(list); }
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
        {
            return results;
        }

        var recipeSheet = Dalamud.GameData.GetExcelSheet<Recipe>();
        if (recipeSheet == null)
        {
            return results;
        }

        var recipesByItem = new Dictionary<uint, List<(uint RecipeId, uint CraftJobId, int Yield)>>();
        foreach (var recipe in recipeSheet)
        {
            var resultId = recipe.ItemResult.RowId;
            if (resultId == 0)
            {
                continue;
            }

            if (!recipesByItem.TryGetValue(resultId, out var list))
            {
                list = [];
                recipesByItem[resultId] = list;
            }

            list.Add((recipe.RowId, recipe.CraftType.RowId + 8, Math.Max(1, (int)recipe.AmountResult)));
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
            {
                continue;
            }

            try
            {
                if (!TryReadAtkUInt(in values[idx], out var itemId) || itemId == 0)
                {
                    continue;
                }

                if (!recipesByItem.TryGetValue(itemId, out var candidates) || candidates.Count == 0)
                {
                    continue;
                }

                var qty = 0;
                foreach (var off in qtyOffs)
                {
                    var qIdx = idx + off;
                    if (qIdx < 0 || qIdx >= valueCount)
                    {
                        continue;
                    }

                    if (qIdx >= itemBase && qIdx < itemBase + rowCount)
                    {
                        continue;
                    }

                    if (!TryReadAtkUInt(in values[qIdx], out var q))
                    {
                        continue;
                    }

                    if (q > qty && q is > 0 and < 100)
                    {
                        qty = (int)q;
                    }
                }

                if (qty <= 0)
                {
                    qty = 1;
                }

                var jobIdx = idx + jobOff;
                uint preferredJob = 0;
                if (jobIdx >= 0 && jobIdx < valueCount && TryReadAtkUInt(in values[jobIdx], out var texId))
                {
                    preferredJob = TextureIdToJob((int)texId);
                }

                var chosen = candidates[0];
                if (preferredJob != 0)
                {
                    foreach (var candidate in candidates)
                    {
                        if (candidate.CraftJobId == preferredJob)
                        {
                            chosen = candidate;
                            break;
                        }
                    }
                }

                var crafts = Math.Max(1, (int)Math.Ceiling(qty / (double)chosen.Yield));
                results.Add((chosen.RecipeId, crafts));
            }
            catch
            {
                break;
            }
        }

        return results;
    }

    private static bool TryReadAtkUInt(in AtkValue val, out uint result)
    {
        switch (val.Type)
        {
            case AtkValueType.UInt:
            result = val.UInt;
            return true;
            case AtkValueType.Int when val.Int >= 0:
            result = (uint)val.Int;
            return true;
            default:
            result = 0;
            return false;
        }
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
