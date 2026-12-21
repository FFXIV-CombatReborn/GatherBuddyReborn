using Dalamud.Interface;
using GatherBuddy.Alarms;
using GatherBuddy.Config;
using GatherBuddy.Config.Settings;
using GatherBuddy.Gui;
using GatherBuddy.Localization;
using GatherBuddy.RebornUI.Settings;
using RebornMaterial;
using GatheringType = GatherBuddy.Enums.GatheringType;

namespace GatherBuddy.RebornUI;

internal sealed partial class GatherBuddySettings
{
    private static readonly string[] PreferredJobLabels = [Loc.N("No Preference"), Loc.N("Miner"), Loc.N("Botanist")];
    private static readonly GatheringType[] PreferredJobs = [GatheringType.Multiple, GatheringType.Miner, GatheringType.Botanist];

    private static readonly AetherytePreference[] AetherytePreferences = [AetherytePreference.Distance, AetherytePreference.Cost];

    private static readonly M3Segment[] AetheryteSegments =
    [
        new(Loc.N("Less travel time"), FontAwesomeIcon.Route, Loc.N("Prefer aetherytes closer to the target.")),
        new(Loc.N("Cheaper"), FontAwesomeIcon.Coins, Loc.N("Prefer aetherytes that are cheaper to teleport to.")),
    ];

    private M3SettingsPage BuildGatheringPage()
        => new(GatheringPageId, Loc.N(GatheringLabel), FontAwesomeIcon.MapMarkedAlt, Loc.N(GatheringDescription),
            new M3SettingsGroup("gather_command", Loc.N("Gather command"), FontAwesomeIcon.Terminal, Loc.N("What happens when you use /gather on an item."),
                Custom(PreferredJobSetting, () => SettingRows.Choice(PreferredJobSetting, PreferredJobs, Loc.T(PreferredJobLabels))),
                Toggle(() => Config.UseGearChange),
                Toggle(() => Config.UseTeleport),
                Toggle(() => Config.UseCoordinates),
                Toggle(() => Config.UseFlag),
                Toggle(() => Config.PlaceCustomWaymarks),
                Custom(AetheryteSetting, () => SettingRows.Segmented(AetheryteSetting, AetherytePreferences, AetheryteSegments)),
                Toggle(() => Config.SkipTeleportIfClose),
                Toggle(() => Config.AddIngameContextMenus),
                Toggle(() => Config.EnableGcSupplyOverlay)),
            new M3SettingsGroup("set_names", Loc.N("Gear sets"), FontAwesomeIcon.Tshirt, Loc.N("Used by gear change. The name or the number of each gear set."),
                Custom(MinerSetSetting, () => SettingRows.Text(MinerSetSetting, "Miner", 15)),
                Custom(BotanistSetSetting, () => SettingRows.Text(BotanistSetSetting, "Botanist", 15)),
                Custom(FisherSetSetting, () => SettingRows.Text(FisherSetSetting, "Fisher", 15))),
            new M3SettingsGroup("alarms", Loc.N("Alarms"), FontAwesomeIcon.Bell, null,
                Toggle(() => Config.AlarmsEnabled),
                Toggle(() => Config.AlarmsInDuty),
                Toggle(() => Config.AlarmsOnlyWhenLoggedIn),
                Custom(WeatherAlarmSetting, () => SettingRows.Choice(WeatherAlarmSetting, Interface.AlarmSoundIds, Interface.AlarmSoundNames)),
                Custom(HourAlarmSetting, () => SettingRows.Choice(HourAlarmSetting, Interface.AlarmSoundIds, Interface.AlarmSoundNames))),
            new M3SettingsGroup("messages", Loc.N("Chat messages"), FontAwesomeIcon.CommentDots, null,
                Combo(() => Config.ChatTypeMessage, true),
                Combo(() => Config.ChatTypeError, true),
                Toggle(() => Config.WriteCoordinates),
                Toggle(() => Config.PrintUptime),
                Toggle(() => Config.PrintClipboardMessages),
                Custom(AlarmFormatSetting, () => SettingRows.FormatText(AlarmFormatSetting)),
                Custom(IdentifiedFormatSetting, () => SettingRows.FormatText(IdentifiedFormatSetting))));

    private static ConfigSetting<GatheringType> PreferredJobSetting
        => field ??= S(() => Config.PreferredGatheringType);

    private static ConfigSetting<AetherytePreference> AetheryteSetting
        => field ??= S(() => Config.AetherytePreference);

    private static ConfigSetting<string> MinerSetSetting
        => field ??= S(() => Config.MinerSetName);

    private static ConfigSetting<string> BotanistSetSetting
        => field ??= S(() => Config.BotanistSetName);

    private static ConfigSetting<string> FisherSetSetting
        => field ??= S(() => Config.FisherSetName);

    private static ConfigSetting<Sounds> WeatherAlarmSetting
        => field ??= S(() => Config.WeatherAlarm);

    private static ConfigSetting<Sounds> HourAlarmSetting
        => field ??= S(() => Config.HourAlarm);

    private static ConfigSetting<string> AlarmFormatSetting
        => field ??= S(() => Config.AlarmFormat);

    private static ConfigSetting<string> IdentifiedFormatSetting
        => field ??= S(() => Config.IdentifiedGatherableFormat);
}
