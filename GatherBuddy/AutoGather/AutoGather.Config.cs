using GatherBuddy.Config.Settings;
using Newtonsoft.Json;
using System.Collections.Generic;
using System.Numerics;

namespace GatherBuddy.AutoGather
{
    [ConfigNode("autogather")]
    public class AutoGatherConfig
    {
        [Setting("Mount up distance", "The distance at which you will mount up to move to a node.")]
        [SettingRange(0.1, 100, Step = 0.5, Unit = "y")]
        public float MountUpDistance { get; set; } = 15.0f;
        [Setting("Landing distance", "The fixed distance from the node at which you will try to land. Used when random landing positions are disabled, or when no collected data is available. Low values make it harder to dismount; high values may produce odd paths. Reasonable values are between 4 and 8 yalms.")]
        [SettingRange(0, 50, Step = 0.5, Unit = "y")]
        public float LandingDistance { get; set; } = 6.0f;
        [Setting("Mount", "The mount auto-gather summons.", Keywords = "mount roulette")]
        public uint AutoGatherMountId { get; set; } = 1;
        [Setting("Move while mounting up", "Begin pathfinding to the next node while summoning a mount.")]
        public bool MoveWhileMounting { get; set; } = false;
        public Dictionary<uint, List<Vector3>> BlacklistedNodesByTerritoryId { get; set; } = [];

        [Setting("Gather any crystals when The Giving Land is off cooldown", "Gather random crystals on any regular node when The Giving Land is available, regardless of the current target item.")]
        public bool UseGivingLandOnCooldown { get; set; } = false;

        [Setting("Timed node precognition", "How many seconds before a node is actually up GBR should consider it up.", Keywords = "seconds")]
        [SettingRange(0, 600, Step = 5, Unit = "s")]
        public int TimedNodePrecog { get; set; } = 20;
        [Setting("Enable gathering window interaction", "Automatically gather items. Disable this for navigation-only mode; disabling it is unsupported.", Keywords = "nav only mode")]
        public bool DoGathering { get; set; } = true;
        [Setting("Wait for AutoRetainer multi-mode", "Pause GBR automatically when AutoRetainer has retainers to process during multi-mode.")]
        [RequiresPlugin("AutoRetainer", "AutoRetainer")]
        public bool AutoRetainerMultiMode { get; set; } = false;
        [Setting("AutoRetainer threshold", "How many seconds before a retainer venture completes GBR should pause and wait for multi-mode.", Keywords = "seconds delay")]
        [SettingRange(0, 3600, Step = 10, Unit = "s")]
        [DependsOn(nameof(AutoRetainerMultiMode))]
        public int AutoRetainerMultiModeThreshold { get; set; } = 300;
        [Setting("Delay AutoRetainer for timed nodes", "Wait to process retainers until after active and upcoming timed nodes are gathered.")]
        [DependsOn(nameof(AutoRetainerMultiMode))]
        public bool AutoRetainerDelayForTimedNodes { get; set; } = true;
        [Setting("Anti-stuck cooldown", "The time in seconds before the navigation system resets if you are stuck.")]
        [SettingRange(0.1, 10, Step = 0.1, Unit = "s")]
        public float NavResetCooldown { get; set; } = 3.0f;
        [Setting("Stuck threshold", "The time in seconds before the navigation system considers you stuck.")]
        [SettingRange(0.1, 10, Step = 0.1, Unit = "s")]
        public float NavResetThreshold { get; set; } = 2.0f;
        [Setting("Force walking", "Force walking to nodes instead of using mounts.")]
        public bool ForceWalking { get; set; } = false;
        public float FarNodeFilterDistance { get; set; } = 50.0f;
        [Setting("Disable map marker navigation", "Whether or not to navigate using map markers (timed nodes only).", Keywords = "flag")]
        public bool DisableFlagPathing { get; set; } = false;
        [Setting("Enable materia extraction", "Automatically extract materia from items with a complete spiritbond.")]
        public bool DoMaterialize { get; set; } = false;
        [Setting("Enable aetherial reduction", "Automatically perform aetherial reduction when idling, or if the number of free inventory slots drops below 20.")]
        public bool DoReduce { get; set; } = false;
        [Setting("Always reduce all items", "When free inventory slots drop below 20 while gathering, emergency reduction is performed for all items at once instead of only one item type.")]
        [DependsOn(nameof(DoReduce))]
        public bool AlwaysReduceAllItems { get; set; } = false;
        [Setting("Repair gear when needed", "Repair gear when it is almost broken.")]
        public bool DoRepair { get; set; } = false;
        [Setting("Repair threshold", "The percentage of durability at which you will repair your gear.", Keywords = "durability")]
        [SettingRange(1, 100, Unit = "%")]
        [DependsOn(nameof(DoRepair))]
        public int RepairThreshold { get; set; } = 50;
        [Setting("Play a sound when done gathering", "Play a sound when auto-gathering shuts down because your list is complete.", Keywords = "honk")]
        public bool HonkMode { get; set; } = true;
        [Setting("Item sorting method", "What method to use when sorting items internally.", Keywords = "location none")]
        public SortingType SortingMethod { get; set; } = SortingType.Location;
        [Setting("Teleport between zones", "Let auto-gather travel to other zones by teleport, aethernet and Lifestream. When off, auto-gather waits until you travel there yourself. Going home has its own settings, and /gather uses 'Enable teleport' instead.", Keywords = "aetheryte housing firmament")]
        public bool TeleportBetweenZones { get; set; } = true;
        [Setting("Teleport to next timed item", "Teleport to an upcoming timed node or fishing spot and wait at the aetheryte when there is nothing else to gather. This option has priority over going home when idle.")]
        [DependsOn(nameof(TeleportBetweenZones))]
        public bool TeleportToNextNode { get; set; } = false;
        [Setting("Go home when idle", "Uses the '/li auto' command to take you home when waiting for timed nodes.")]
        [RequiresPlugin("Lifestream", "Lifestream")]
        public bool GoHomeWhenIdle { get; set; } = true;
        [Setting("Go home when done", "Uses the '/li auto' command to take you home when done gathering.")]
        [RequiresPlugin("Lifestream", "Lifestream")]
        public bool GoHomeWhenDone { get; set; } = true;
        [Setting("Use skills for fallback items", "Use skills when gathering items from fallback presets.")]
        public bool UseSkillsForFallbackItems { get; set; } = false;
        [Setting("Abandon nodes without needed items", "Stop gathering and abandon the node when you have gathered enough items, or if the node didn't have any needed items in the first place.")]
        public bool AbandonNodes { get; set; } = false;
        [Setting("Execution delay", "Delay executing each action by this amount.", Keywords = "milliseconds")]
        [SettingRange(0, 10000, Step = 50, Unit = "ms")]
        public uint ExecutionDelay { get; set; } = 0;
        [Setting("Check retainer inventories", "Use Allagan Tools to check retainer inventories when doing inventory calculations.")]
        [RequiresPlugin("InventoryTools", "Allagan Tools")]
        public bool CheckRetainers { get; set; } = false;
        [Setting("Lifestream command", "The command used when idling or done gathering. Do not include '/li'. Be careful when changing this; GBR does not validate it.", Keywords = "auto", EmptyMeansDefault = true)]
        [RequiresPlugin("Lifestream", "Lifestream")]
        public string LifestreamCommand { get; set; } = "auto";
        [Setting("Playback volume", "How loud the sound is when auto-gathering is done.", Keywords = "honk volume")]
        [SettingRange(0, 100, Unit = "%")]
        [DependsOn(nameof(HonkMode))]
        public int SoundPlaybackVolume { get; set; } = 100;
        [Setting("Opt in to fishing data collection", "Whenever you catch a fish, the data for that fish is uploaded to a remote server, to make a usable auto-fishing feature possible. No personal information about you or your character is collected, only data relevant to the caught fish. You can opt out again at any time.", Keywords = "share")]
        public bool FishDataCollection { get; set; } = false;
        [Setting("Always gather maps when available", "GBR always gathers a map first when a node has one.")]
        public bool AlwaysGatherMaps { get; set; } = false;
        [Setting("Max fishing spot minutes", "The maximum number of minutes you will fish at a fishing spot. 0 has no limit.")]
        [SettingRange(0, 40, Unit = "min")]
        public int MaxFishingSpotMinutes { get; set; } = 0;
        [Setting("Use navigation plugins to move", "Let auto-gather move your character with a navigation plugin. When off, auto-gather doesn't move or teleport you to items.", Keywords = "navmesh navigation pathfinding NavReborn MappingTheRealm vnavmesh")]
        [RequiresPlugin("NavReborn", "NavReborn")]
        [RequiresPlugin("MappingTheRealm", "MappingTheRealm")]
        [RequiresPlugin("vnavmesh", "vnavmesh")]
        [AnyPlugin]
        public bool UseNavigation { get; set; } = true;
        [Setting("Navigation plugin", "Which plugin moves your character. Auto uses the first one loaded, in this order: NavReborn, MappingTheRealm, vnavmesh.", Keywords = "navmesh pathfinding")]
        [DependsOn(nameof(UseNavigation))]
        public NavigationPlugin NavigationPlugin { get; set; } = NavigationPlugin.Auto;
        public bool UseAutoHook { get; set; } = true;
        public bool DisableAutoHookOnStop { get; set; } = false;
        [Setting("AutoHook preset", "Which AutoHook preset rod fishing uses. Spearfishing always uses GBR-generated AutoGig presets.", Keywords = "GBR generated my presets existing global preset fish ID")]
        [RequiresPlugin("AutoHook", "AutoHook")]
        public AutoHookPresetMode AutoHookPresetMode { get; set; } = AutoHookPresetMode.Generated;
        [JsonProperty("UseAutoHookGlobalPreset", NullValueHandling = NullValueHandling.Ignore)]
        [NotSetting]
        public bool? LegacyUseAutoHookGlobalPreset { get; set; }
        [JsonProperty("UseExistingAutoHookPresets", NullValueHandling = NullValueHandling.Ignore)]
        [NotSetting]
        public bool? LegacyUseExistingAutoHookPresets { get; set; }
        public bool EnableSurfaceSlap { get; set; } = false;
        public int SurfaceSlapGPThreshold { get; set; } = 200;
        public bool SurfaceSlapGPAbove { get; set; } = true;
        public bool EnableIdenticalCast { get; set; } = false;
        public int IdenticalCastGPThreshold { get; set; } = 350;
        public bool IdenticalCastGPAbove { get; set; } = true;
        public bool EnableAmbitiousLure { get; set; } = false;
        public int AmbitiousLureGPThreshold { get; set; } = 200;
        public bool AmbitiousLureGPAbove { get; set; } = true;
        public bool EnableModestLure { get; set; } = false;
        public int ModestLureGPThreshold { get; set; } = 200;
        public bool ModestLureGPAbove { get; set; } = false;
        [Setting("Use hook timers in AutoHook presets", "Enable bite timer windows in generated AutoHook presets.")]
        [RequiresPlugin("AutoHook", "AutoHook")]
        public bool UseHookTimers { get; set; } = false;
        [Setting("Auto collectables", "Auto accept or decline collectable fish based on minimum collectability.")]
        public bool AutoCollectablesFishing { get; set; } = true;
        [Setting("Diadem auto-aethercannon", "Automatically target and fire the aethercannon at nearby enemies when the gauge is ready (200 or more). Only fires while not pathing, with a 2 second cooldown between uses.")]
        public bool DiademAutoAetherCannon { get; set; } = false;
        [Setting("Diadem windmire jumps", "Use windmires to jump between islands in the Diadem when they save a significant distance over normal movement.")]
        public bool DiademWindmireJumps { get; set; } = false;
        [Setting("Re-enter the Diadem to reset clouded nodes", "After gathering umbral items from a clouded node, re-enter the instance to make the node reappear.")]
        public bool DiademFarmCloudedNodes { get; set; } = true;
        [Setting("Defer repairs during fishing buffs", "Prevents GBR from stopping fishing for repairs while you have active fishing buffs, like Patience, Surface Slap, Identical Cast or Prize Catch.")]
        public bool DeferRepairDuringFishingBuffs { get; set; } = true;
        [Setting("Defer aetherial reduction during fishing buffs", "Prevents GBR from stopping fishing for aetherial reduction while you have active fishing buffs.")]
        public bool DeferReductionDuringFishingBuffs { get; set; } = true;
        [Setting("Defer materia extraction during fishing buffs", "Prevents GBR from stopping fishing for materia extraction while you have active fishing buffs.")]
        public bool DeferMateriaExtractionDuringFishingBuffs { get; set; } = true;
        public bool UseFood { get; set; } = false;
        public uint FoodItemId { get; set; } = 0;
        public bool UseMedicine { get; set; } = false;
        public uint MedicineItemId { get; set; } = 0;
        public bool UseCordialForFishing { get; set; } = false;
        public int CordialForFishingGPThreshold { get; set; } = 0;
        public bool UsePatience { get; set; } = true;
        public bool UsePrizeCatch { get; set; } = false;
        public int PrizeCatchGPThreshold { get; set; } = 200;
        public bool PrizeCatchGPAbove { get; set; } = true;
        public bool UseChum { get; set; } = false;
        public int ChumGPThreshold { get; set; } = 100;
        public bool ChumGPAbove { get; set; } = true;
        [Setting("Disable random landing positions", "GBR collects the positions where players were seen gathering and lands at one of them at random. Turn this on to use the fixed landing distance instead.", Keywords = "offsets")]
        public bool DisableRandomLandingPositions { get; set; } = false;

        public AutoGatherListSortMode AutoGatherListSort { get; set; } = AutoGatherListSortMode.Default;

        public enum AutoGatherListSortMode
        {
            Default = 0,
            Region = 1,
            Uptime = 2,
        }

        [Setting("Highlight next node", "Marks the next node while Auto-Gather is running. Works without a navigation plugin.", Keywords = "marker overlay")]
        public bool HighlightNextNode { get; set; } = false;

        [Setting("Line from character", "Draws a line from your character to the node.", Keywords = "marker overlay")]
        [DependsOn(nameof(HighlightNextNode))]
        public bool HighlightDrawLine { get; set; } = true;

        [Setting("Marker size", "Size of the marker.", Keywords = "marker overlay percent")]
        [SettingRange(50, 200, Unit = "%")]
        public int NodeMarkerIconSizePercent { get; set; } = 100;

        [Setting("Marker opacity", "How see-through the marker is.", Keywords = "marker overlay percent")]
        [SettingRange(10, 100, Unit = "%")]
        public int NodeMarkerOpacityPercent { get; set; } = 100;

        [Setting("Fade out distance", "Fades the marker as you get close, so it doesn't cover the node. 0 never fades.", Keywords = "marker overlay yalms")]
        [SettingRange(0, 100, Unit = "y")]
        public int NodeMarkerFadeDistance { get; set; } = 30;

        public enum SortingType
        {
            None = 0,
            Location = 1,
        }

        public bool MigrateAutoHookPresetMode()
        {
            if (LegacyUseAutoHookGlobalPreset == null && LegacyUseExistingAutoHookPresets == null)
            {
                return false;
            }

            AutoHookPresetMode = LegacyUseAutoHookGlobalPreset == true ? AutoHookPresetMode.Global
                : LegacyUseExistingAutoHookPresets == true ? AutoHookPresetMode.Existing
                : AutoHookPresetMode.Generated;
            LegacyUseAutoHookGlobalPreset = null;
            LegacyUseExistingAutoHookPresets = null;
            return true;
        }
    }

    public enum NavigationPlugin
    {
        Auto = 0,
        NavReborn = 1,
        MappingTheRealm = 2,
        VNavmesh = 3,
    }

    public enum AutoHookPresetMode
    {
        Generated = 0,
        Existing = 1,
        Global = 2,
    }
}
