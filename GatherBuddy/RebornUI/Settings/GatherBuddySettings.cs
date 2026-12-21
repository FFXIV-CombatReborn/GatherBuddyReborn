using GatherBuddy.AutoGather;
using GatherBuddy.Config;
using GatherBuddy.Config.Settings;
using GatherBuddy.Gui;
using GatherBuddy.RebornUI.Settings;
using RebornMaterial;
using System;
using System.Collections.Generic;
using System.Linq.Expressions;

namespace GatherBuddy.RebornUI;

internal sealed partial class GatherBuddySettings
{
    public const string AutoGatherPageId = "settings_autogather";
    public const string GatheringPageId = "settings_gathering";
    public const string InterfacePageId = "settings_interface";

    private const string AutoGatherLabel = "Auto-Gather settings";
    private const string AutoGatherDescription = "How auto-gather moves, gathers, fishes and looks after your gear";
    private const string GatheringLabel = "Gathering settings";
    private const string GatheringDescription = "What /gather does, gear sets, alarms and chat messages";
    private const string InterfaceLabel = "Interface settings";
    private const string InterfaceDescription = "Theme, windows, overlays and colors";

    private readonly GatherBuddy _plugin;
    private readonly Interface _interface;
    private readonly List<M3SettingsSearchResult> _results = [];

    public GatherBuddySettings(GatherBuddy plugin, Interface ui)
    {
        _plugin = plugin;
        _interface = ui;
        AutoGatherPage = BuildAutoGatherPage();
        GatheringPage = BuildGatheringPage();
        InterfacePage = BuildInterfacePage();
        Pages = [AutoGatherPage, GatheringPage, InterfacePage];
    }

    public M3SettingsPage AutoGatherPage { get; }
    public M3SettingsPage GatheringPage { get; }
    public M3SettingsPage InterfacePage { get; }
    public IReadOnlyList<M3SettingsPage> Pages { get; }

    public static (string Label, string Description) SourceTexts(M3SettingsPage page)
        => page.Id switch
        {
            AutoGatherPageId => (AutoGatherLabel, AutoGatherDescription),
            GatheringPageId => (GatheringLabel, GatheringDescription),
            _ => (InterfaceLabel, InterfaceDescription),
        };

    public int ResultCount
        => _results.Count;

    public void UpdateSearch(string text)
        => M3SettingsSearch.Find(Pages, text, _results);

    public M3SettingsPage? DrawSearch(string text)
        => M3SettingsSearch.Draw(_results, text);

    private static Configuration Config
        => GatherBuddy.Config;

    private static AutoGatherConfig AutoCfg
        => GatherBuddy.Config.AutoGatherConfig;

    private static ConfigSetting<T> S<T>(Expression<Func<T>> member)
        => ConfigSchema.Get(member);

    private static M3SettingsEntry Entry(ConfigSetting setting, Action draw, Func<bool>? visible = null)
        => new(() => SettingRows.SearchText(setting), draw, visible);

    private static M3SettingsEntry Toggle(Expression<Func<bool>> member, Func<bool>? visible = null)
    {
        var setting = S(member);
        return setting.Plugins.Count > 0
            ? Entry(setting, () => SettingRows.PluginSwitch(setting), visible)
            : Entry(setting, () => SettingRows.Switch(setting), visible);
    }

    private static M3SettingsEntry Number(Expression<Func<int>> member)
    {
        var setting = S(member);
        return Entry(setting, () => SettingRows.Number(setting));
    }

    private static M3SettingsEntry Number(Expression<Func<uint>> member)
    {
        var setting = S(member);
        return Entry(setting, () => SettingRows.Number(setting));
    }

    private static M3SettingsEntry Number(Expression<Func<ushort>> member)
    {
        var setting = S(member);
        return Entry(setting, () => SettingRows.Number(setting));
    }

    private static M3SettingsEntry Number(Expression<Func<float>> member)
    {
        var setting = S(member);
        return Entry(setting, () => SettingRows.Number(setting));
    }

    private static M3SettingsEntry Slider(Expression<Func<int>> member)
    {
        var setting = S(member);
        return Entry(setting, () => SettingRows.Slider(setting));
    }

    private static M3SettingsEntry Slider(Expression<Func<byte>> member)
    {
        var setting = S(member);
        return Entry(setting, () => SettingRows.Slider(setting));
    }

    private static M3SettingsEntry Combo<T>(Expression<Func<T>> member, bool search = false) where T : struct, Enum
    {
        var setting = S(member);
        return Entry(setting, () => SettingRows.Combo(setting, search: search));
    }

    private static M3SettingsEntry Nested(Expression<Func<bool>> parent, params M3SettingsEntry[] children)
    {
        var setting = S(parent);
        return new M3SettingsEntry(() =>
        {
            var search = SettingRows.SearchText(setting);
            foreach (var child in children)
            {
                search += $" {child.Search}";
            }

            return search;
        }, () =>
        {
            if (setting.Plugins.Count > 0)
            {
                SettingRows.PluginSwitch(setting);
            }
            else
            {
                SettingRows.Switch(setting);
            }

            using var sub = M3SubGroup.Begin();
            foreach (var child in children)
            {
                child.Draw();
            }
        });
    }

    private static M3SettingsEntry Custom(string search, Action draw, Func<bool>? visible = null)
        => new(search, draw, visible);

    private static M3SettingsEntry Custom(ConfigSetting setting, Action draw, Func<bool>? visible = null)
        => Entry(setting, draw, visible);
}
