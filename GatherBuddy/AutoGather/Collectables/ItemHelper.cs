using Dalamud.Game.Inventory;
using FFXIVClientStructs.FFXIV.Client.Game;
using Lumina.Excel.Sheets;
using System;
using System.Collections.Generic;

namespace GatherBuddy.AutoGather.Collectables;

public static class ItemHelper
{
    private static DateTime _lastInventoryManagerFallbackLogTime = DateTime.MinValue;
    public static List<GameInventoryItem> GetCurrentInventoryItems()
    {
        ReadOnlySpan<GameInventoryType> inventoriesToFetch = [
            GameInventoryType.Inventory1, GameInventoryType.Inventory2,
            GameInventoryType.Inventory3, GameInventoryType.Inventory4
        ];

        var inventoryItems = new List<GameInventoryItem>(140);
        for (var i = 0; i < inventoriesToFetch.Length; i++)
        {
            inventoryItems.AddRange(Dalamud.GameInventory.GetInventoryItems(inventoriesToFetch[i]));
        }
        return inventoryItems;
    }


    public static unsafe int GetInventoryAndArmoryItemCount(uint itemId, bool includeEquipped = false)
    {
        try
        {
            var inventoryManager = InventoryManager.Instance();
            if (inventoryManager != null)
            {
                var nq = inventoryManager->GetInventoryItemCount(itemId, false, includeEquipped, true);
                var hq = inventoryManager->GetInventoryItemCount(itemId, true, includeEquipped, true);
                return Math.Max(0, nq) + Math.Max(0, hq);
            }

            LogInventoryManagerFallback($"[ItemHelper] InventoryManager unavailable while counting item {itemId}, falling back to inventory bags only");
        }
        catch (Exception ex)
        {
            LogInventoryManagerFallback($"[ItemHelper] Failed to count item {itemId} with InventoryManager: {ex.Message}");
        }

        var total = 0;
        foreach (var item in GetCurrentInventoryItems())
        {
            if (item.BaseItemId == itemId)
            {
                total = checked(total + (int)item.Quantity);
            }
        }

        return total;
    }
    public static List<Item> GetLuminaItemsFromInventory()
    {
        var luminaItems = new List<Item>();
        var inventoryItems = GetCurrentInventoryItems();
        var itemSheet = Dalamud.GameData.GetExcelSheet<Item>();

        foreach (var invItem in inventoryItems)
        {
            if (itemSheet.TryGetRow(invItem.BaseItemId, out var luminaItem) && luminaItem.RowId != 0)
            {
                luminaItems.Add(luminaItem);
            }
        }
        return luminaItems;
    }

    private static void LogInventoryManagerFallback(string message)
    {
        if ((DateTime.UtcNow - _lastInventoryManagerFallbackLogTime).TotalSeconds < 5)
        {
            return;
        }

        _lastInventoryManagerFallbackLogTime = DateTime.UtcNow;
        GatherBuddy.Log.Debug(message);
    }
}
