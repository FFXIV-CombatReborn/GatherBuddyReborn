using Dalamud.Configuration;
using Dalamud.Game.ClientState.Keys;
using Dalamud.Game.Text;
using GatherBuddy.Alarms;
using GatherBuddy.AutoGather;
using GatherBuddy.Config.Settings;
using GatherBuddy.Crafting;
using GatherBuddy.Enums;
using GatherBuddy.Vulcan.Vendors;
using Newtonsoft.Json;
using RebornMaterial;
using System;
using System.Collections.Generic;

namespace GatherBuddy.Config;

public enum GatherWindowDisplayMode
{
    Minimal = 0,
    Full = 1,
}

[ConfigNode("general")]
[ConfigNode("interface")]
[ConfigNode("filters")]
[ConfigNode("colors")]
[ConfigNode("alarms")]
[ConfigNode("fishtimer")]
[ConfigNode("fishstats")]
[ConfigNode("spearfishing")]
[ConfigNode("gatherwindow")]
[ConfigNode("vulcan")]
[ConfigNode("vendors")]
public partial class Configuration : IPluginConfiguration
{
    [NotSetting]
    public int Version { get; set; } = 18;

    // Set Names
    [Node("general")]
    [Setting("Botanist set", "The name of your botanist set, or its number.")]
    public string BotanistSetName { get; set; } = "Botanist";
    [Node("general")]
    [Setting("Miner set", "The name of your miner set, or its number.")]
    public string MinerSetName { get; set; } = "Miner";
    [Node("general")]
    [Setting("Fisher set", "The name of your fisher set, or its number.")]
    public string FisherSetName { get; set; } = "Fisher";

    // formats
    [Node("general")]
    [Setting("Identified gatherable chat format", "Leave empty for no chat message. {Input} is the text you searched for and {Item} the item link.")]
    public string IdentifiedGatherableFormat { get; set; } = DefaultIdentifiedGatherableFormat;
    [Node("general")]
    [Setting("Alarm chat format", "Leave empty for no chat message. {Alarm} is the alarm name in brackets, {Item} the item link, {Offset} the alarm offset in seconds, {DurationString} says how long it will be up or is up for, and {Location} is the map flag link and location name.")]
    public string AlarmFormat { get; set; } = DefaultAlarmFormat;


    // Interface
    [Node("general")]
    [Setting("Aetheryte preference", "When an item isn't timed and has several sources, prefer aetherytes closer to the target or cheaper teleports.", Keywords = "prefer cheaper aetherytes prefer less travel time")]
    public AetherytePreference AetherytePreference { get; set; } = AetherytePreference.Distance;
    [Node("filters")]
    public ItemFilter ShowItems { get; set; } = ItemFilter.All;
    [Node("filters")]
    public GatheredFilter ShowGatheredItems { get; set; } = GatheredFilter.All;
    [Node("filters")]
    public LevelingFilter ShowLevelingItems { get; set; } = LevelingFilter.All;
    [Node("filters")]
    public List<int> HiddenGatherableLevelFilters { get; set; } = [];
    [Node("filters")]
    public List<uint> HiddenGatherableFolkloreFilters { get; set; } = [];
    [Node("filters")]
    public FishFilter ShowFish { get; set; } = FishFilter.All;
    [Node("filters")]
    public PatchFlag HideFishPatch { get; set; } = 0;
    [Node("filters")]
    public JobFlags LocationFilter { get; set; } = (JobFlags)0x3F;


    // General Config
    [Node("interface")]
    [Setting("Open on start", "Show the GatherBuddy window when you start the game.", Keywords = "open config ui on start")]
    public bool OpenOnStart { get; set; } = false;
    [Node("interface")]
    [Setting("Lock window size", "Stop the main window from being resized.", Keywords = "lock config ui size")]
    public bool MainWindowLockResize { get; set; } = false;
    [Node("general")]
    [Setting("Enable gear change", "Automatically switch to the correct job gear for a node, using the miner, botanist and fisher sets below.")]
    public bool UseGearChange { get; set; } = true;
    [Node("general")]
    [Setting("Enable teleport", "Automatically teleport to the chosen node.")]
    public bool UseTeleport { get; set; } = true;
    [Node("general")]
    [Setting("Open map with location", "Automatically open the map of the node's territory with its gathering location highlighted.")]
    public bool UseCoordinates { get; set; } = true;
    [Node("general")]
    [Setting("Place flag marker on map", "Automatically set a red flag marker on the approximate location of the chosen node, without opening the map.")]
    public bool UseFlag { get; set; } = true;
    [Node("general")]
    [Setting("Print map location", "Write a map link to the approximate location of the chosen node to chat.")]
    public bool WriteCoordinates { get; set; } = true;
    [Node("general")]
    [Setting("Print node uptimes on gather", "Print the uptimes of nodes you /gather to chat, if they are not always up.")]
    public bool PrintUptime { get; set; } = true;
    [Node("general")]
    [Setting("Skip nearby teleports", "Skip teleporting if you are in the same map and already closer to the target than the selected aetheryte.")]
    public bool SkipTeleportIfClose { get; set; } = true;
    [Node("general")]
    [Setting("Chat type for messages", "The chat type used for GatherBuddy's regular messages. The message only goes to your own chat log, whatever the channel; nobody else sees it.", Keywords = "channel")]
    public XivChatType ChatTypeMessage { get; set; } = XivChatType.Echo;
    [Node("general")]
    [Setting("Chat type for errors", "The chat type used for GatherBuddy's error messages. The message only goes to your own chat log, whatever the channel; nobody else sees it.", Keywords = "channel")]
    public XivChatType ChatTypeError { get; set; } = XivChatType.ErrorMessage;
    [Node("general")]
    [Setting("Add in-game context menus", "Add a 'Gather' entry to in-game right-click menus for gatherable items.", Keywords = "right-click")]
    public bool AddIngameContextMenus { get; set; } = true;
    [Node("fishtimer")]
    [Setting("Keep fish records", "Store fish records on your computer. The fish timer needs these for bite timings.")]
    public bool StoreFishRecords { get; set; } = true;
    [Node("fishtimer")]
    [Setting("Use local time in records", "Show timestamps on the Fish Records page in local time instead of Unix time.")]
    public bool UseUnixTimeFishRecords { get; set; } = true;
    [Node("general")]
    [Setting("Print clipboard information", "Print to chat whenever you copy something to the clipboard. Failures are always printed.")]
    public bool PrintClipboardMessages { get; set; } = true;
    [Node("interface")]
    [Setting("Hide GatherClippy button", "Permanently hide the GatherClippy button on the Gatherables and Fish pages.")]
    public bool HideClippy { get; set; } = false;
    [Node("interface")]
    [Setting("Show status line", "Show a status line below the gatherables and fish tables.")]
    public bool ShowStatusLine { get; set; } = true;
    [Node("interface")]
    [Setting("Upcoming windows uptime count", "How many gathering windows the upcoming uptimes tooltip lists.")]
    [SettingRange(1, 100)]
    public ushort UpcomingUptimesCount { get; set; } = 10;
    [Node("interface")]
    [Setting("Hotkey to open the main window", "Opens or closes the main GatherBuddy window.")]
    public ModifiableHotkey MainInterfaceHotkey { get; set; } = new();
    [Node("general")]
    [Setting("Place custom waymarks", "Place the custom waymarks you have set up for certain locations.")]
    public bool PlaceCustomWaymarks { get; set; } = true;
    [Node("general")]
    [Setting("Preferred job", "For items both miners and botanists can gather, turn /gather into /gathermin or /gatherbtn. The other job is ignored even on later tries.", Keywords = "no preference miner botanist")]
    public GatheringType PreferredGatheringType { get; set; } = GatheringType.Multiple;

    // AutoGather Config
    public AutoGatherConfig AutoGatherConfig { get; set; } = new();
    [Node("interface")]
    public float AutoGatherListSelectorWidth { get; set; } = 225f;
    [Node("interface")]
    public Dictionary<string, HashSet<string>> HiddenTableColumns { get; set; } = new(StringComparer.Ordinal);

    // Collectable Config
    public CollectableConfig CollectableConfig { get; set; } = new();

    // Vulcan Configs
    public RaphaelSolveCoordinatorConfig RaphaelSolverConfig { get; set; } = new();
    public Vulcan.StandardSolverConfig StandardSolverConfig { get; set; } = new();
    public VulcanRepairConfig VulcanRepairConfig { get; set; } = new();
    public VulcanMateriaConfig VulcanMateriaConfig { get; set; } = new();
    public VulcanRetainerBellConfig VulcanRetainerBellConfig { get; set; } = new();
    [Node("vulcan")]
    [Setting("Action delay", "Delay in milliseconds between crafting actions. 0 is instant, 1000 the most.")]
    [SettingRange(0, 1000, Unit = "ms")]
    public int VulcanExecutionDelayMs { get; set; } = 300;
    [Node("vulcan")]
    [Setting("Context menu entries", "Show Vulcan entries (Open in Vulcan, Add to Crafting List, Add to Vendor Buy List) in the in-game right-click menu.")]
    public bool VulcanContextMenuEntries { get; set; } = true;
    [Node("vulcan")]
    [Setting("Add Vulcan overlay to GC supply window", "Adds a button to the Grand Company supply window that creates a crafting list from its items.", Keywords = "grand company supply provisioning")]
    public bool EnableGcSupplyOverlay { get; set; } = false;
    [Node("vulcan")]
    [Setting("Show recipe browser item tooltips", "Show the game's item tooltip when hovering recipe results on the Recipes page.")]
    public bool ShowRecipeBrowserTooltips { get; set; } = true;
    [Node("vulcan")]
    [Setting("Hotkey to open recipes", "Opens Vulcan straight to the Recipes page.")]
    public ModifiableHotkey VulcanRecipesTabHotkey { get; set; } = new();
    [Node("vulcan")]
    public string CraftingLists { get; set; } = string.Empty;
    [Node("vulcan")]
    public List<string> CraftingFolders { get; set; } = [];
    [Node("vulcan")]
    public int MaxRecentCraftingListsInContextMenu { get; set; } = 10;
    [Node("vulcan")]
    public string RecipeBrowserSettings { get; set; } = string.Empty;
    [Node("vulcan")]
    public string UserMacros { get; set; } = string.Empty;
    [Node("vulcan")]
    public bool SkipMacroStepIfUnable { get; set; } = true;
    [Node("vulcan")]
    public bool MacroFallbackEnabled { get; set; } = true;
    [Node("vendors")]
    public Dictionary<string, uint> VendorNpcPreferences { get; set; } = [];
    [Node("vendors")]
    public Dictionary<string, string> VendorRoutePreferences { get; set; } = [];
    [JsonProperty("VendorBuyListEntries", NullValueHandling = NullValueHandling.Ignore)]
    [NotSetting]
    public List<VendorBuyListEntry>? LegacyVendorBuyListEntries { get; set; }
    [Node("vendors")]
    public List<VendorBuyListDefinition> VendorBuyLists { get; set; } = [];
    [Node("vendors")]
    public Guid ActiveVendorBuyListId { get; set; } = Guid.Empty;
    [Node("vendors")]
    public bool VendorNpcLocationsDataShareFirst { get; set; } = true;

    // Weather tab
    [Node("interface")]
    [Setting("Show names in weather page", "Write the weather names in the weather table, instead of only the icons with names on hover.", Keywords = "weather tab")]
    public bool ShowWeatherNames { get; set; } = true;

    // Alarms
    [Node("alarms")]
    [Setting("Enable alarms", "Turn all alarms on or off.")]
    public bool AlarmsEnabled { get; set; } = false;
    [Node("alarms")]
    [Setting("Enable alarms in duty", "Let alarms trigger while you are bound by a duty.")]
    public bool AlarmsInDuty { get; set; } = true;
    [Node("alarms")]
    [Setting("Enable alarms only in-game", "Only let alarms trigger while you are logged in to a character.")]
    public bool AlarmsOnlyWhenLoggedIn { get; set; } = false;
    [Node("alarms")]
    [Setting("Weather change alarm", "A sound played every 8 Eorzea hours, on regular weather changes.")]
    public Sounds WeatherAlarm { get; set; } = Sounds.None;
    [Node("alarms")]
    [Setting("Eorzea hour change alarm", "A sound played every time the Eorzea hour changes.")]
    public Sounds HourAlarm { get; set; } = Sounds.None;

    // Colors
    [Node("colors")]
    [Setting("Colors", "Colors used in tables, the gather window and chat messages.")]
    public Dictionary<ColorId, uint> Colors { get; set; }
        = CreateDefaultColors();

    private static Dictionary<ColorId, uint> CreateDefaultColors()
    {
        var colors = new Dictionary<ColorId, uint>();
        foreach (var color in Enum.GetValues<ColorId>())
        {
            colors.Add(color, color.Data().DefaultColor);
        }

        return colors;
    }

    [Node("colors")]
    [Setting("Names in chat", "Click the swatch to pick a color, right-click it to clear.")]
    public int SeColorNames = DefaultSeColorNames;
    [Node("colors")]
    [Setting("Commands in chat", "Click the swatch to pick a color, right-click it to clear.")]
    public int SeColorCommands = DefaultSeColorCommands;
    [Node("colors")]
    [Setting("Arguments in chat", "Click the swatch to pick a color, right-click it to clear.")]
    public int SeColorArguments = DefaultSeColorArguments;
    [Node("colors")]
    [Setting("Alarm message in chat", "Click the swatch to pick a color, right-click it to clear.")]
    public int SeColorAlarm = DefaultSeColorAlarm;

    // Fish Timer
    [Node("fishtimer")]
    [Setting("Show fish timer", "Show the fish timer window while fishing.")]
    public bool ShowFishTimer { get; set; } = true;
    [Node("fishtimer")]
    [Setting("Edit fish timer", "Let the fish timer window be moved and resized.")]
    public bool FishTimerEdit { get; set; } = true;
    [Node("fishtimer")]
    [Setting("Enable fish timer clickthrough", "Let clicks go through the fish timer, which also turns off its context menus.")]
    public bool FishTimerClickthrough { get; set; } = false;
    [Node("fishtimer")]
    [Setting("Hide uncaught fish in fish timer", "Hide fish that have never been recorded with your current combination of snagging and bait.")]
    public bool HideUncaughtFish { get; set; } = false;
    [Node("fishtimer")]
    [Setting("Hide unavailable fish in fish timer", "Hide fish with known requirements you don't meet, like Fisher's Intuition or snagging.")]
    public bool HideUnavailableFish { get; set; } = false;
    [Node("fishtimer")]
    [Setting("Show uptimes in fish timer", "Show the uptimes of restricted fish in the fish timer window.")]
    public bool ShowFishTimerUptimes { get; set; } = true;
    [Node("fishtimer")]
    [Setting("Hide catch popup", "Don't show the popup with your caught fish and its size, amount and quality.")]
    public bool HideFishSizePopup { get; set; } = false;
    [Node("fishtimer")]
    [Setting("Fish timer bite time scale", "The fish timer's bite times are scaled to this. Bites longer than this don't show their progress bar and bite windows. Keep it as high as your longest bite window and otherwise as low as possible; about 40 seconds is usually enough.", Keywords = "seconds")]
    [SettingRange(FishTimer.FishRecord.MinBiteTime * 2, FishTimer.FishRecord.MaxBiteTime, Unit = "ms")]
    public ushort FishTimerScale { get; set; } = 40000;
    [Node("fishtimer")]
    [Setting("Fish timer interval separators", "How many interval lines, with their seconds, the timer shows. 0 turns them off.")]
    [SettingRange(0, 16)]
    public byte ShowSecondIntervals { get; set; } = 7;
    [Node("fishtimer")]
    [Setting("Fish timer interval rounding", "Round the interval seconds to this many digits after the decimal point. 0 shows whole numbers.", Keywords = "digits")]
    [SettingRange(0, 3)]
    public int SecondIntervalsRounding { get; set; } = 1;
    [Node("fishtimer")]
    [Setting("Show collectable hints", "Show whether a fish is collectable in the fish timer window.")]
    public bool ShowCollectableHints { get; set; } = true;
    [Node("fishtimer")]
    [Setting("Show multi hook hints", "Show whether a fish can be double or triple hooked in Cosmic Exploration and Ocean Fishing.")]
    public bool ShowMultiHookHints { get; set; } = true;
    [Node("fishtimer")]
    public bool ShowOceanTypeHints { get; set; } = true;

    // Fish Stats Tab
    [Node("fishstats")]
    [Setting("Enable fish stats", "Adds a page that collects and reports fish stats from your local records. Currently in testing.")]
    public bool EnableFishStats { get; set; } = false;
    [Node("fishstats")]
    [Setting("Copy time stats when reporting", "Add the minimum and maximum times when copying a report.")]
    public bool EnableReportTime { get; set; } = true;
    [Node("fishstats")]
    [Setting("Copy size stats when reporting", "Add the minimum and maximum sizes when copying a report.")]
    public bool EnableReportSize { get; set; } = true;
    [Node("fishstats")]
    [Setting("Copy multi hook stats when reporting", "Add stats about multi-hook yields when copying a report.")]
    public bool EnableReportMulti { get; set; } = true;
    [Node("fishstats")]
    [Setting("Enable graphs", "Visualise the report data when viewing a fishing spot. Very experimental.")]
    public bool EnableFishStatsGraphs { get; set; } = false;
    [Node("fishstats")]
    public int FishStatsSelectedIdx { get; set; }

    // Spearfish Helper
    [Node("spearfishing")]
    [Setting("Show spearfishing helper", "Show the spearfishing helper while spearfishing.")]
    public bool ShowSpearfishHelper { get; set; } = true;
    [Node("spearfishing")]
    [Setting("Show fish name overlay", "Show the names of identified fish in the spearfishing window.")]
    public bool ShowSpearfishNames { get; set; } = true;
    [Node("spearfishing")]
    [Setting("Show list of available fish", "List the fish available at your current spearfishing spot beside the spearfishing window.")]
    public bool ShowAvailableSpearfish { get; set; } = true;
    [Node("spearfishing")]
    [Setting("Show speed of fish in overlay", "Show the speed of fish in the spearfishing window, next to their names.")]
    public bool ShowSpearfishSpeed { get; set; } = false;
    [Node("spearfishing")]
    [Setting("Show center line", "Show a straight line up from the center of the gig in the spearfishing window.")]
    public bool ShowSpearfishCenterLine { get; set; } = true;
    [Node("spearfishing")]
    [Setting("Show speed and size as text", "Show the speed and size of available fish as text instead of icons.")]
    public bool ShowSpearfishListIconsAsText { get; set; } = false;
    [Node("spearfishing")]
    [Setting("Show fish names in fixed position", "Show the names of identified fish at a fixed height instead of on the moving fish.")]
    public bool FixNamesOnPosition { get; set; } = false;
    [Node("spearfishing")]
    [Setting("Fish name position", "How far up the spearfishing window the names sit.")]
    [SettingRange(0, 100, Unit = "%")]
    [DependsOn(nameof(FixNamesOnPosition))]
    public byte FixNamesPercentage { get; set; } = 55;


    // Gather Window
    [Node("gatherwindow")]
    [Setting("Show gather window", "Show a small window with pinned gatherables and their uptimes.")]
    public bool ShowGatherWindow { get; set; } = true;
    [Node("gatherwindow")]
    [Setting("Show gather window timers", "Show the uptimes of the items in the gather window.")]
    public bool ShowGatherWindowTimers { get; set; } = true;
    [Node("gatherwindow")]
    [Setting("Show active alarms in gather window", "Also show active alarms as a last preset in the gather window, following the window's usual rules.")]
    public bool ShowGatherWindowAlarms { get; set; } = true;
    [Node("gatherwindow")]
    [Setting("Sort gather window by uptime", "Sort the items in the gather window by their uptimes.")]
    public bool SortGatherWindowByUptime { get; set; } = false;
    [Node("gatherwindow")]
    [Setting("Sort gather window by region", "Group the items in the gather window under a header for each region. Click a header to fold it. Also works together with sorting by uptime.", Keywords = "zone group location")]
    public bool SortGatherWindowByRegion { get; set; } = false;
    [Node("gatherwindow")]
    [Setting("Show only available items", "Only show the items from your gather window setup that are available right now.")]
    public bool ShowGatherWindowOnlyAvailable { get; set; } = false;
    [Node("gatherwindow")]
    [Setting("Hide completed items", "Hide items you already have the required amount of in your inventory.")]
    public bool HideGatherWindowCompletedItems { get; set; } = false;
    [Node("gatherwindow")]
    [Setting("Hide gather window in duty", "Hide the gather window while you are bound by any duty.")]
    public bool HideGatherWindowInDuty { get; set; } = true;
    [Node("gatherwindow")]
    [Setting("Only show gather window while holding a key", "The gather window only shows while you hold the key below.")]
    public bool OnlyShowGatherWindowHoldingKey { get; set; } = false;
    [Node("gatherwindow")]
    [Setting("Lock gather window position", "Stop the gather window from being dragged around.")]
    public bool LockGatherWindow { get; set; } = false;
    [Node("gatherwindow")]
    [Setting("Auto-size gather window", "Automatically adjust the unfolded window size to fit its items and disable manual resizing.")]
    public bool AutoSizeGatherWindow { get; set; } = false;
    [Node("gatherwindow")]
    [Setting("Gather window style", "Minimal hides the title bar and fold widget, placing controls next to the Auto-Gather button.", Keywords = "minimal full")]
    public GatherWindowDisplayMode GatherWindowMode { get; set; } = GatherWindowDisplayMode.Minimal;
    [Node("gatherwindow")]
    [Setting("Gather window transparency", "0% is opaque, 100% is fully transparent.", Keywords = "opacity background")]
    [SettingRange(0, 100, Unit = "%")]
    public int GatherWindowTransparencyPercent { get; set; } = 6;
    [Node("gatherwindow")]
    [Setting("Hotkey to open the gather window", "Opens or closes the gather window.")]
    public ModifiableHotkey GatherWindowHotkey { get; set; } = new(VirtualKey.G, VirtualKey.CONTROL);
    [Node("gatherwindow")]
    [Setting("Modifier to delete items on right-click", "Hold this while right-clicking an item in the gather window to remove it.")]
    public ModifierHotkey GatherWindowDeleteModifier { get; set; } = VirtualKey.CONTROL;
    [Node("gatherwindow")]
    [Setting("Key to hold", "Hold this key to keep the gather window visible. Click, then press it; Alt, Ctrl and Shift work on their own.")]
    [DependsOn(nameof(OnlyShowGatherWindowHoldingKey))]
    public VirtualKey GatherWindowHoldKey { get; set; } = VirtualKey.MENU;

    public void Save()
        => ConfigStore.Instance?.MarkChanged();

    public static bool ShouldSerializeLegacyVendorBuyListEntries()
        => false;


    private bool AddColors()
    {
        Colors ??= [];
        var added = false;
        foreach (var color in Enum.GetValues<ColorId>())
        {
            added |= Colors.TryAdd(color, color.Data().DefaultColor);
        }

        return added;
    }

    public bool Normalize()
    {
        var changed = AddColors();
        changed |= HiddenGatherableLevelFilters == null;
        HiddenGatherableLevelFilters ??= [];
        changed |= HiddenGatherableFolkloreFilters == null;
        HiddenGatherableFolkloreFilters ??= [];
        changed |= VendorNpcPreferences == null;
        VendorNpcPreferences ??= [];
        changed |= VendorRoutePreferences == null;
        VendorRoutePreferences ??= [];
        changed |= VendorBuyLists == null;
        VendorBuyLists ??= [];
        changed |= CraftingFolders == null;
        CraftingFolders ??= [];
        WindowOpacities = M3WindowAppearanceStore.NormalizeOpacities(WindowOpacities);
        WindowBlurs = M3WindowAppearanceStore.NormalizeBlurs(WindowBlurs);
        changed |= EnsureVendorBuyListState();
        return changed;
    }

    public void RunLegacyMigrations()
    {
        Migrate4To5();
        Migrate5To6();
        Migrate6To7();
        Migrate7To8();
        Migrate8To9();
        Migrate9To10();
        Migrate10To11();
        Migrate11To12();
        Migrate12To13();
        Migrate13To14();
        Migrate14To15();
        Migrate15To16();
        Migrate16To17();
        Migrate17To18();
    }

    public void Migrate4To5()
    {
        if (Version >= 5)
        {
            return;
        }

        ShowFish |= FishFilter.Collectible | FishFilter.NotCollectible;
        Version = 5;
        Save();
    }

    public void Migrate5To6()
    {
        if (Version >= 6)
        {
            return;
        }

        ShowItems |= ItemFilter.Dawntrail;
        Version = 6;
        Save();
    }

    public void Migrate6To7()
    {
        if (Version >= 7)
        {
            return;
        }

        if (AutoGatherConfig == null)
        {
            AutoGatherConfig = new();
        }

        Version = 7;
        Save();
    }

    public void Migrate7To8()
    {
        if (Version >= 8)
        {
            return;
        }

        if (CollectableConfig == null)
        {
            CollectableConfig = new();
        }

        Version = 8;
        Save();
    }

    public void Migrate8To9()
    {
        if (Version >= 9)
        {
            return;
        }

        Version = 9;
        Save();
    }

    public void Migrate9To10()
    {
        if (Version >= 10)
        {
            return;
        }

        Version = 10;
        Save();
    }

    public void Migrate10To11()
    {
        if (Version >= 11)
        {
            return;
        }

        VendorNpcPreferences ??= [];
        LegacyVendorBuyListEntries ??= [];
        Version = 11;
        Save();
    }

    public void Migrate11To12()
    {
        if (Version >= 12)
        {
            return;
        }

        VendorNpcPreferences ??= [];
        VendorRoutePreferences ??= [];
        LegacyVendorBuyListEntries ??= [];
        VendorBuyLists ??= [];
        EnsureVendorBuyListState();
        Version = 12;
        Save();
    }
    public void Migrate12To13()
    {
        if (Version >= 13)
        {
            return;
        }

        EnsureVendorBuyListState();
        Version = 13;
        Save();
    }

    public void Migrate13To14()
    {
        if (Version >= 14)
        {
            return;
        }

        EnsureVendorBuyListState();
        if (LegacyVendorBuyListEntries != null)
        {
            foreach (var entry in LegacyVendorBuyListEntries)
            {
                entry.Enabled = true;
            }
        }

        foreach (var list in VendorBuyLists)
        {
            foreach (var entry in list.Entries)
            {
                entry.Enabled = true;
            }
        }

        Version = 14;
        Save();
    }

    public void Migrate14To15()
    {
        if (Version >= 15)
        {
            return;
        }

        ShowItems |= ItemFilter.AlreadyGathered | ItemFilter.Ungathered | ItemFilter.UnknownLogState;
        Version = 15;
        Save();
    }

    public void Migrate15To16()
    {
        if (Version >= 16)
        {
            return;
        }

        ShowRecipeBrowserTooltips = true;
        Version = 16;
        Save();
    }

    public void Migrate16To17()
    {
        if (Version >= 17)
        {
            return;
        }

        Version = 17;
        Save();
    }

    public void Migrate17To18()
    {
        if (Version >= 18)
        {
            return;
        }

        AutoGatherConfig.MigrateAutoHookPresetMode();
        Version = 18;
        Save();
    }


    public bool EnsureVendorBuyListState()
    {
        VendorNpcPreferences ??= [];
        VendorRoutePreferences ??= [];
        VendorBuyLists ??= [];
        var legacyVendorBuyListEntries = LegacyVendorBuyListEntries ?? [];

        var changed = false;
        if (VendorBuyLists.Count == 0)
        {
            VendorBuyLists.Add(new VendorBuyListDefinition
            {
                Name = "Default",
                Entries = [with(legacyVendorBuyListEntries)],
            });
            changed = true;
        }

        if (LegacyVendorBuyListEntries != null)
        {
            LegacyVendorBuyListEntries = null;
            changed = true;
        }

        if (VendorBuyLists.Count > 0 && (ActiveVendorBuyListId == Guid.Empty || !VendorBuyLists.Exists(list => list.Id == ActiveVendorBuyListId)))
        {
            ActiveVendorBuyListId = VendorBuyLists[0].Id;
            changed = true;
        }

        return changed;
    }
}

[ConfigNode("vulcan.materia")]
public class VulcanMateriaConfig
{
    [Setting("Enable materia extraction", "Extract materia from fully spiritbonded gear between crafts.")]
    public bool Enabled { get; set; } = false;
}

[ConfigNode("vulcan.retainerbell")]
public class VulcanRetainerBellConfig
{
    [Setting("Auto-navigate to retainer bell", "Walk to the nearest retainer bell when starting a retainer restock.")]
    [RequiresPlugin("NavReborn", "NavReborn")]
    [RequiresPlugin("MappingTheRealm", "MappingTheRealm")]
    [RequiresPlugin("vnavmesh", "vnavmesh")]
    [AnyPlugin]
    public bool AutoNavigateToRetainerBell { get; set; } = true;
}

[ConfigNode("vulcan.repair")]
public class VulcanRepairConfig
{
    [Setting("Enable repair", "Repair your gear between crafts when needed.")]
    public bool Enabled { get; set; } = true;
    [Setting("Repair threshold", "Repair when the lowest gear condition drops below this percentage.")]
    [SettingRange(0, 99, Unit = "%")]
    [DependsOn(nameof(Enabled))]
    public int RepairThreshold { get; set; } = 10;
    [Setting("Prioritize NPC repair", "Use an NPC mender when one is available and you have enough gil; otherwise repair yourself.")]
    [DependsOn(nameof(Enabled))]
    [RequiresPlugin("NavReborn", "NavReborn")]
    [RequiresPlugin("MappingTheRealm", "MappingTheRealm")]
    [RequiresPlugin("vnavmesh", "vnavmesh")]
    [AnyPlugin]
    public bool PrioritizeNPCRepair { get; set; } = true;

    [JsonIgnore]
    public RepairNPCData? PreferredRepairNPC { get; set; } = null;

    [Setting("Preferred repair NPC", "The mender to travel to when repairs are needed. Current Zone NPCs uses any mender nearby.")]
    [DependsOn(nameof(PrioritizeNPCRepair))]
    public uint PreferredRepairNPCDataId { get; set; } = 0;
}
