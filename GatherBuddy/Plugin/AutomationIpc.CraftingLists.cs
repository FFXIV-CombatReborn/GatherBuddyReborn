using GatherBuddy.AutoGather.Lists;
using GatherBuddy.Crafting;
using GatherBuddy.Interfaces;
using System;
using System.Collections.Generic;

namespace GatherBuddy.Plugin;

public sealed partial class AutomationIpc
{
    /// <summary>Merge material targets, or replace the contents of a crafting IPC list. Returns its entry count, or zero on failure.</summary>
    [EzIPC("Crafting.AddMaterialsToList")]
    public int AddMaterialsToList(string listName, Dictionary<uint, int> materials, bool replace = false)
        => OnFramework(() =>
        {
            if (materials == null || materials.Count == 0)
            {
                return 0;
            }

            var targets = new Dictionary<IGatherable, uint>();
            foreach (var (itemId, quantity) in materials)
            {
                var needed = CraftingGatherBridge.GetCraftingGatherTargetQuantity(itemId, quantity, out var gatherId);
                if (needed > 0 && ResolveGatherable(gatherId) is { } item)
                {
                    targets[item] = AddQuantities(targets.GetValueOrDefault(item), (uint)needed);
                }
            }
            return UpdateCraftingList(listName, targets, replace);
        }, 0);

    /// <summary>Add a raw gatherable or fish quantity. Returns the resulting entry count, or zero on failure.</summary>
    [EzIPC("Crafting.AddItemToList")]
    public int AddItemToList(string listName, uint itemId, uint quantity)
        => OnFramework(() => quantity > 0 && ResolveGatherable(itemId) is { } item
            ? UpdateCraftingList(listName, new Dictionary<IGatherable, uint> { [item] = quantity }, false)
            : 0, 0);

    [EzIPC("Crafting.DeleteList")]
    public bool DeleteList(string listName)
        => OnFramework(() =>
        {
            if (!TryFindCraftingList(listName, out var list) || list is not { CreatedByCraftingIpc: true, Fallback: false })
            {
                return false;
            }

            _plugin.AutoGatherListsManager.DeleteList(list);
            return true;
        }, false);

    /// <summary>Count all entries, including disabled entries. Missing or ambiguous names return -1.</summary>
    [EzIPC("Crafting.GetListCount")]
    public int GetListCount(string listName)
        => OnFramework(() => TryFindCraftingList(listName, out var list) ? list?.Items.Count ?? -1 : -1, -1);

    private bool TryFindCraftingList(string name, out AutoGatherList? match)
    {
        match = null;
        if (string.IsNullOrWhiteSpace(name))
        {
            return false;
        }

        foreach (var list in _plugin.AutoGatherListsManager.Lists)
        {
            if (!string.Equals(name, list.Name, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (match != null)
            {
                return false;
            }

            match = list;
        }
        return true;
    }

    private int UpdateCraftingList(string name, Dictionary<IGatherable, uint> targets, bool replace)
    {
        if (targets.Count == 0 || !TryFindCraftingList(name, out var existing)
            || existing is { CreatedByCraftingIpc: false } or { Fallback: true })
        {
            return 0;
        }

        var list = existing ?? new AutoGatherList { Name = name, CreatedByCraftingIpc = true };
        var items = list.Items;
        var changed = false;
        if (replace)
        {
            for (var i = items.Count - 1; i >= 0; --i)
            {
                if (!targets.ContainsKey(items[i]))
                {
                    list.RemoveAt(i);
                    changed = true;
                }
            }
        }

        var quantities = list.Quantities;
        foreach (var (item, quantity) in targets)
        {
            changed |= quantities.TryGetValue(item, out var current)
                ? list.SetQuantity(item, replace ? quantity : AddQuantities(current, quantity))
                : list.Add(item, quantity);
        }

        var manager = _plugin.AutoGatherListsManager;
        if (existing == null)
        {
            manager.AddList(list);
        }
        else if (changed)
        {
            manager.Save();
            if (list.Enabled)
            {
                manager.SetActiveItems();
            }
        }
        return items.Count;
    }

    private static uint AddQuantities(uint current, uint additional)
        => (uint)Math.Min((ulong)current + additional, uint.MaxValue);
}
