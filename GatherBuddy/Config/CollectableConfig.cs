using GatherBuddy.AutoGather.Collectables.Data;
using GatherBuddy.Config.Settings;
using System;

namespace GatherBuddy.Config;

[ConfigNode("collectables")]
public class CollectableConfig
{
    [Setting("Auto turn in collectables", "Lets Auto-Gather and Vulcan queues run collectable turn-ins automatically.")]
    [RequiresPlugin("InventoryTools", "Allagan Tools")]
    [RequiresPlugin("AllaganItemSearch", "Allagan Item Search")]
    [AnyPlugin]
    public bool AutoTurnInCollectables { get; set; } = false;
    public string AutoTurnInHardFailReason { get; set; } = string.Empty;
    [Setting("Run vendor purchase list after turn-in", "Runs the selected buy list after turn-ins, or during scrip-cap recovery if space must be cleared.")]
    [RequiresPlugin("InventoryTools", "Allagan Tools")]
    [RequiresPlugin("AllaganItemSearch", "Allagan Item Search")]
    [AnyPlugin]
    public bool BuyAfterEachCollect { get; set; } = false;
    [Setting("Reserve scrips", "Keep at least this many of each scrip when buy lists spend scrips.")]
    [SettingRange(0, 4000, Step = 50)]
    public int ReserveScripAmount { get; set; } = 0;
    [Setting("Use inventory-full threshold", "Turn in when your inventory fills up, instead of after carrying a number of collectables.")]
    public bool UseInventoryFullThreshold { get; set; } = false;
    [Setting("Collectable threshold", "Turn in once you are carrying this many collectables.")]
    [SettingRange(1, 140)]
    public int CollectableInventoryThreshold { get; set; } = 100;
    [Setting("Inventory threshold", "Turn in once this many inventory slots are used.")]
    [SettingRange(1, 140, Unit = "slots")]
    public int InventoryFullThreshold { get; set; } = 140;
    public Guid GatheringPurchaseListId { get; set; } = Guid.Empty;
    public Guid CraftingPurchaseListId { get; set; } = Guid.Empty;
    [Setting("Preferred turn-in route", "Where collectables runs turn in.")]
    public CollectableTurnInRoute? PreferredTurnInRoute { get; set; }
}
