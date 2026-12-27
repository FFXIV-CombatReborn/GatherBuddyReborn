using Dalamud.Interface;
using GatherBuddy.AutoGather;
using GatherBuddy.Classes;
using GatherBuddy.Config.Settings;
using GatherBuddy.Localization;
using GatherBuddy.RebornUI.Settings;
using Lumina.Excel.Sheets;
using RebornMaterial;
using System;
using System.Collections.Generic;

namespace GatherBuddy.RebornUI;

internal sealed partial class GatherBuddySettings
{
    private static readonly M3PluginRequirement Lifestream = new("Lifestream");
    private static readonly M3PluginRequirement AllaganTools = new("InventoryTools", "Allagan Tools");
    private static readonly M3PluginRequirement AutoHook = new("AutoHook");
    private static readonly M3PluginRequirement AutoRetainer = new("AutoRetainer");

    private static readonly M3Segment[] AutoHookPresetSegments =
    [
        new(Loc.N("GBR generated"), FontAwesomeIcon.Magic, Loc.N("GBR builds an AutoHook preset for each fish from its bait, hooksets and your config presets.")),
        new("My presets", FontAwesomeIcon.User,
            "Use your own AutoHook presets named after the fish's item ID (for example '46188' for Goldentail); find fish IDs by hovering over fish in the Fish page. "
          + "Fish without a matching preset fall back to a GBR-generated one. Your presets are never deleted; only GBR-generated presets are cleaned up."),
        new("AutoHook global", FontAwesomeIcon.Globe,
            "Clear AutoHook's selected custom preset and let AutoHook use its built-in Global Preset. Bait checks are skipped, since GBR can't know what the Global Preset uses."),
    ];

    internal static readonly M3Segment[] NavigationPluginSegments =
    [
        new(Loc.N("Auto"), FontAwesomeIcon.Magic, Loc.N("Use the first one loaded: NavReborn, MappingTheRealm, then vnavmesh.")),
        new("NavReborn", FontAwesomeIcon.Route),
        new("MappingTheRealm", FontAwesomeIcon.MapMarkedAlt),
        new("vnavmesh", FontAwesomeIcon.ProjectDiagram),
    ];

    private List<(uint Id, string Name)> _mounts = [];
    private Func<int, string>? _mountName;
    private DateTime _mountsRefreshed = DateTime.MinValue;

    private Fish[]? _presetFish;
    private string[] _presetFishNames = [];
    private int _presetFishIndex = -1;
    private string _presetName = string.Empty;

    private M3SettingsPage BuildAutoGatherPage()
        => new(AutoGatherPageId, Loc.N(AutoGatherLabel), FontAwesomeIcon.Robot, Loc.N(AutoGatherDescription),
            new M3SettingsGroup("general", Loc.N("General"), FontAwesomeIcon.Leaf, null,
                Custom(MountSetting, DrawMountSelector),
                Number(() => AutoCfg.MountUpDistance),
                Number(() => AutoCfg.LandingDistance),
                Toggle(() => AutoCfg.MoveWhileMounting),
                Nested(() => AutoCfg.HonkMode, Slider(() => AutoCfg.SoundPlaybackVolume)),
                Toggle(() => AutoCfg.CheckRetainers),
                Nested(() => AutoCfg.TeleportBetweenZones, Toggle(() => AutoCfg.TeleportToNextNode)),
                Toggle(() => AutoCfg.GoHomeWhenDone),
                Toggle(() => AutoCfg.GoHomeWhenIdle),
                Toggle(() => AutoCfg.UseGivingLandOnCooldown),
                Toggle(() => AutoCfg.UseSkillsForFallbackItems),
                Toggle(() => AutoCfg.AbandonNodes),
                Toggle(() => AutoCfg.AlwaysGatherMaps)),
            new M3SettingsGroup("fishing", Loc.N("Fishing"), FontAwesomeIcon.Fish, null,
                Custom(AutoHookModeSetting, DrawAutoHookPresetMode),
                Slider(() => AutoCfg.MaxFishingSpotMinutes),
                Toggle(() => AutoCfg.FishDataCollection),
                Toggle(() => AutoCfg.AutoCollectablesFishing),
                Toggle(() => AutoCfg.DeferRepairDuringFishingBuffs),
                Toggle(() => AutoCfg.DeferReductionDuringFishingBuffs),
                Toggle(() => AutoCfg.DeferMateriaExtractionDuringFishingBuffs),
                Toggle(() => AutoCfg.UseHookTimers),
                Custom("Manual preset generator AutoHook preset generate fish", DrawManualPresetGenerator)),
            new M3SettingsGroup("advanced", Loc.N("Advanced"), FontAwesomeIcon.Wrench, null,
                Nested(() => AutoCfg.DoRepair, Slider(() => AutoCfg.RepairThreshold)),
                Toggle(() => AutoCfg.DoMaterialize),
                Nested(() => AutoCfg.DoReduce, Toggle(() => AutoCfg.AlwaysReduceAllItems)),
                Nested(() => AutoCfg.AutoRetainerMultiMode, Number(() => AutoCfg.AutoRetainerMultiModeThreshold),
                    Toggle(() => AutoCfg.AutoRetainerDelayForTimedNodes)),
                Toggle(() => AutoCfg.DiademAutoAetherCannon),
                Toggle(() => AutoCfg.DiademWindmireJumps),
                Toggle(() => AutoCfg.DiademFarmCloudedNodes),
                Combo(() => AutoCfg.SortingMethod),
                Custom(LifestreamSetting, () => SettingRows.Text(LifestreamSetting, "auto", 100)),
                Number(() => AutoCfg.NavResetCooldown),
                Number(() => AutoCfg.NavResetThreshold),
                Number(() => AutoCfg.TimedNodePrecog),
                Number(() => AutoCfg.ExecutionDelay),
                Toggle(() => AutoCfg.DoGathering),
                Toggle(() => AutoCfg.DisableFlagPathing),
                Nested(() => AutoCfg.UseNavigation, Custom(NavigationPluginSetting, DrawNavigationPlugin)),
                Toggle(() => AutoCfg.ForceWalking),
                Toggle(() => AutoCfg.DisableRandomLandingPositions)));

    private unsafe void RefreshMounts()
    {
        var current = AutoCfg.AutoGatherMountId;
        if (_mounts.Count > 0 && (DateTime.UtcNow - _mountsRefreshed).TotalSeconds < 5 && _mounts.Exists(m => m.Id == current))
        {
            return;
        }

        _mountsRefreshed = DateTime.UtcNow;
        var sheet = Dalamud.GameData.GetExcelSheet<Mount>();
        var playerState = FFXIVClientStructs.FFXIV.Client.Game.UI.PlayerState.Instance();
        var mounts = new List<(uint Id, string Name)>();
        foreach (var mount in sheet)
        {
            if (mount.RowId == 0)
            {
                continue;
            }

            var name = mount.Singular.ToString();
            if (name.Length == 0)
            {
                continue;
            }

            var unlocked = playerState != null && playerState->IsMountUnlocked(mount.RowId);
            if (unlocked || mount.RowId == current)
            {
                mounts.Add((mount.RowId, name.ToProperCase()));
            }
        }

        mounts.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCulture));
        mounts.Insert(0, (0, "Mount Roulette"));
        _mounts = mounts;
    }

    private static ConfigSetting<string> LifestreamSetting
        => field ??= S(() => AutoCfg.LifestreamCommand);

    private static ConfigSetting<uint> MountSetting
        => field ??= S(() => AutoCfg.AutoGatherMountId);

    private static ConfigSetting<AutoHookPresetMode> AutoHookModeSetting
        => field ??= S(() => AutoCfg.AutoHookPresetMode);

    private static ConfigSetting<NavigationPlugin> NavigationPluginSetting
        => field ??= S(() => AutoCfg.NavigationPlugin);

    private static readonly NavigationPlugin[] NavigationPlugins =
        [NavigationPlugin.Auto, NavigationPlugin.NavReborn, NavigationPlugin.MappingTheRealm, NavigationPlugin.VNavmesh];

    private static void DrawNavigationPlugin()
    {
        var setting = NavigationPluginSetting;
        var status = Plugin.Navigation.Enabled
            ? Loc.F("Currently using {0}.", Plugin.Navigation.ActivePluginName)
            : Loc.T("The selected navigation plugin is not loaded.");
        SettingRows.Segmented(setting, NavigationPlugins, NavigationPluginSegments, true, $"{setting.Description} {status}",
            Plugin.Navigation.IsAvailable);
    }

    private static readonly AutoHookPresetMode[] AutoHookPresetModes = [AutoHookPresetMode.Generated, AutoHookPresetMode.Existing, AutoHookPresetMode.Global];

    private static void DrawAutoHookPresetMode()
    {
        var setting = AutoHookModeSetting;
        var available = Plugin.AutoHook.Enabled;
        SettingRows.Segmented(setting, AutoHookPresetModes, AutoHookPresetSegments, available,
            available ? null : $"{setting.Description} {Loc.T("Requires AutoHook.")}");
    }

    private void DrawMountSelector()
    {
        RefreshMounts();
        _mountName ??= i => _mounts[i].Name;
        SettingRows.Row(MountSetting, (Mounts: _mounts, Name: _mountName), static (ConfigSetting<uint> _,
            (List<(uint Id, string Name)> Mounts, Func<int, string> Name) state, string label, string? description, bool enabled, ref uint value) =>
        {
            var mounts = state.Mounts;
            var index = 0;
            for (var i = 0; i < mounts.Count; ++i)
            {
                if (mounts[i].Id == value)
                {
                    index = i;
                    break;
                }
            }

            if (!M3Widgets.RowCombo(label, ref index, mounts.Count, state.Name, description, search: true, enabled: enabled)
             || index < 0 || index >= mounts.Count)
            {
                return false;
            }

            value = mounts[index].Id;
            return true;
        });
    }

    private void DrawManualPresetGenerator()
    {
        M3Widgets.SectionLabel(Loc.T("Manual preset generator"));
        if (_presetFish == null)
        {
            var fishes = new List<Fish>();
            foreach (var candidate in GatherBuddy.GameData.Fishes.Values)
            {
                if (!candidate.IsSpearFish)
                {
                    fishes.Add(candidate);
                }
            }

            fishes.Sort(static (a, b) =>
            {
                var order = string.Compare(a.Name[GatherBuddy.Language], b.Name[GatherBuddy.Language], StringComparison.CurrentCulture);
                return order != 0 ? order : a.ItemId.CompareTo(b.ItemId);
            });
            _presetFish = [.. fishes];
            _presetFishNames = Array.ConvertAll(_presetFish, f => f.Name[GatherBuddy.Language]);
        }

        var index = _presetFishIndex;
        if (M3Widgets.RowCombo("Target fish##preset_fish", ref index, _presetFishNames, "Generate an AutoHook preset for this fish.", search: true)
         && index >= 0 && index < _presetFish.Length && index != _presetFishIndex)
        {
            _presetFishIndex = index;
            _presetName = _presetFish[index].ItemId.ToString();
        }

        if (_presetFishIndex < 0 || _presetFishIndex >= _presetFish.Length)
        {
            return;
        }

        var fish = _presetFish[_presetFishIndex];
        M3Widgets.RowText("Preset name##preset_name", ref _presetName, fish.ItemId.ToString(),
            "The preset name should match the fish's item ID for GBR to use it automatically.", 64);
        if (M3Widgets.RowButton("Generate the preset##preset_generate", "Generate preset", null, M3ButtonStyle.Filled, FontAwesomeIcon.Magic))
        {
            GenerateManualPreset(fish, _presetName);
        }
    }

    private void GenerateManualPreset(Fish fish, string presetName)
    {
        if (string.IsNullOrWhiteSpace(presetName))
        {
            presetName = fish.ItemId.ToString();
        }

        var name = fish.Name[GatherBuddy.Language];
        if (!AutoHookIntegration.AutoHookService.ExportPresetToAutoHook(presetName, [fish], _interface.MatchConfigPreset(fish)))
        {
            Dalamud.Chat.PrintError($"[GatherBuddy] Failed to generate preset for {name}");
            M3Snackbar.Show($"Couldn't generate a preset for {name}.", severity: M3Severity.Error);
            return;
        }

        if (HasOnlyRodPredators(fish))
        {
            Dalamud.Chat.Print($"[GatherBuddy] Generated 2 presets for {name}: '{presetName}_Predators' and '{presetName}_Target'");
            M3Snackbar.Show($"Generated '{presetName}_Predators' and '{presetName}_Target' for {name}.", severity: M3Severity.Success);
        }
        else
        {
            Dalamud.Chat.Print($"[GatherBuddy] Generated preset '{presetName}' for {name}");
            M3Snackbar.Show($"Generated '{presetName}' for {name}.", severity: M3Severity.Success);
        }
    }

    private static bool HasOnlyRodPredators(Fish fish)
    {
        if (fish.Predators.Length == 0)
        {
            return false;
        }

        foreach (var (predator, _) in fish.Predators)
        {
            if (predator.IsSpearFish)
            {
                return false;
            }
        }

        return true;
    }
}
