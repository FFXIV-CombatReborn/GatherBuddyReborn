using GatherBuddy.Config.Settings;
using GatherBuddy.Crafting;
using GatherBuddy.Localization;
using System;
using System.Collections.Generic;

namespace GatherBuddy;

public partial class GatherBuddy
{
    private Dictionary<ConfigSetting, Action>? _configReactions;

    private void OnConfigChanged(ConfigSetting setting)
    {
        _configReactions ??= BuildConfigReactions();
        if (_configReactions.TryGetValue(setting, out var reaction))
        {
            reaction();
        }
    }

    private Dictionary<ConfigSetting, Action> BuildConfigReactions()
        => new()
        {
            [ConfigSchema.Get(() => Config.AddIngameContextMenus)] = () =>
            {
                if (Config.AddIngameContextMenus)
                {
                    ContextMenu.Enable();
                }
                else
                {
                    ContextMenu.Disable();
                }
            },
            [ConfigSchema.Get(() => Config.EnableGcSupplyOverlay)] = () => GcSupplyOverlay?.SetEnabled(Config.EnableGcSupplyOverlay),
            [ConfigSchema.Get(() => Config.AlarmsEnabled)] = () => AlarmManager.ApplyEnabled(),
            [ConfigSchema.Get(() => Config.WeatherAlarm)] = () => AlarmManager.ApplySoundAlarms(),
            [ConfigSchema.Get(() => Config.HourAlarm)] = () => AlarmManager.ApplySoundAlarms(),
            [ConfigSchema.Get(() => Config.ShowGatherWindowAlarms)] = () => GatherWindowManager.SetShowGatherWindowAlarms(Config.ShowGatherWindowAlarms),
            [ConfigSchema.Get(() => Config.AetherytePreference)] = () => UptimeManager.ResetLocations(),
            [ConfigSchema.Get(() => Config.UiLanguage)] = () => Loc.Update(Dalamud.PluginInterface, Config.UiLanguage),
            [ConfigSchema.Get(() => Config.RaphaelSolverConfig.SolverMode)] = CraftingGameInterop.ReloadSolvers,
            [ConfigSchema.Get(() => Config.RaphaelSolverConfig.RaphaelBackloadProgress)] = () => RaphaelSolveCoordinator.Clear(),
            [ConfigSchema.Get(() => Config.RaphaelSolverConfig.RaphaelAllowSpecialistActions)] = () => RaphaelSolveCoordinator.Clear(),
            [ConfigSchema.Get(() => Config.CollectableConfig.AutoTurnInCollectables)] = OnAutoTurnInChanged,
            [ConfigSchema.Get(() => Config.VulcanRepairConfig.PreferredRepairNPCDataId)] = () =>
            {
                var repair = Config.VulcanRepairConfig;
                repair.PreferredRepairNPC = repair.PreferredRepairNPCDataId == 0
                    ? null
                    : RepairNPCHelper.RepairNPCs.Find(n => n.DataId == repair.PreferredRepairNPCDataId);
            },
        };

    private static void OnAutoTurnInChanged()
    {
        var config = Config.CollectableConfig;
        if (!config.AutoTurnInCollectables || string.IsNullOrEmpty(config.AutoTurnInHardFailReason))
        {
            return;
        }

        var reason = config.AutoTurnInHardFailReason;
        config.AutoTurnInHardFailReason = string.Empty;
        Config.Save();
        if (!CollectableManager.IsRunning && string.Equals(CollectableManager.StatusText, reason, StringComparison.Ordinal))
        {
            CollectableManager.ClearStatus();
        }
    }
}
