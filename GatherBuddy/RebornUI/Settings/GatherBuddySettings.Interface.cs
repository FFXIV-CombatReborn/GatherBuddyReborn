using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Keys;
using Dalamud.Interface;
using GatherBuddy.Config;
using GatherBuddy.Config.Settings;
using GatherBuddy.Localization;
using GatherBuddy.RebornUI.Settings;
using RebornMaterial;
using System;
using System.Collections.Generic;
using System.Numerics;
using FishRecord = GatherBuddy.FishTimer.FishRecord;

namespace GatherBuddy.RebornUI;

internal sealed partial class GatherBuddySettings
{
    private M3SettingsPage BuildInterfacePage()
        => new(InterfacePageId, Loc.N(InterfaceLabel), FontAwesomeIcon.Palette, Loc.N(InterfaceDescription),
            new M3SettingsGroup("theme", Loc.N("Theme"), FontAwesomeIcon.Palette, Loc.N("Applies to every GatherBuddy Reborn and Vulcan window."),
                Custom(AccentSetting, DrawAccentColor),
                Custom(TextScaleSetting, () => SettingRows.Slider(TextScaleSetting)),
                Custom(TextContrastSetting, () => SettingRows.Slider(TextContrastSetting, 100f, "%.0f%%")),
                Custom(ElementScaleSetting, () => SettingRows.Slider(ElementScaleSetting)),
                Custom(PaddingScaleSetting, () => SettingRows.Slider(PaddingScaleSetting)),
                Custom(MotionScaleSetting, DrawAnimationLength),
                Toggle(() => Config.UiCompactLayout),
                Toggle(() => Config.UiInlineDescriptions),
                Toggle(() => Config.UiIconSidebar),
                Custom(LanguageSetting, () => SettingRows.Choice(LanguageSetting, Loc.Languages, Loc.LanguageLabels)),
                Custom("Reset sizes", DrawResetSizes)),
            new M3SettingsGroup("window", Loc.N("Window"), FontAwesomeIcon.WindowMaximize, Loc.N("Also available from the window options menu in the top-right bar."),
                Custom("Pin window pin lock", () =>
                {
                    var pinned = _interface.IsPinned;
                    if (M3Widgets.RowSwitch(Loc.T("Pin window"), ref pinned, Loc.T("Locks the window in place and keeps Escape from closing it.")))
                    {
                        _interface.IsPinned = pinned;
                    }
                }),
                Custom("Clickthrough", () =>
                {
                    var clickthrough = _interface.IsClickthrough;
                    if (M3Widgets.RowSwitch(Loc.T("Clickthrough"), ref clickthrough,
                            Loc.T("Lets clicks pass through the window. Use the top-right toggle to turn it back off.")))
                    {
                        _interface.IsClickthrough = clickthrough;
                    }
                }),
                Custom("Window opacity", () =>
                {
                    var opacity = (_interface.WindowOpacity ?? 1f) * 100f;
                    if (M3Widgets.RowDragFloat(Loc.T("Window opacity"), ref opacity, 10f, 100f, "%.0f%%",
                        Loc.T("Fades the window and its controls. Text stays solid so it remains readable."), step: 5f))
                    {
                        var normalized = MathF.Round(opacity) / 100f;
                        _interface.WindowOpacity = normalized >= 0.995f ? null : normalized;
                    }
                }),
                Custom("Background blur", () =>
                {
                    var blur = (_interface.BackgroundBlur ?? 0f) * 100f;
                    if (M3Widgets.RowDragFloat(Loc.T("Background blur"), ref blur, 0f, 100f, "%.0f%%",
                        Loc.T("Blurs the game world behind the window."), step: 5f))
                    {
                        var normalized = MathF.Round(blur) / 100f;
                        _interface.BackgroundBlur = normalized <= 0.005f ? null : normalized;
                    }
                }),
                Custom("Reset window", DrawResetWindow)),
            new M3SettingsGroup("main_window", Loc.N("Main window"), FontAwesomeIcon.WindowMaximize, null,
                Toggle(() => Config.OpenOnStart),
                Toggle(() => Config.MainWindowLockResize),
                Custom(MainHotkeySetting, () => SettingRows.Hotkey(MainHotkeySetting)),
                Toggle(() => Config.ShowWeatherNames),
                Toggle(() => Config.ShowStatusLine),
                Toggle(() => Config.HideClippy),
                Number(() => Config.UpcomingUptimesCount)),
            new M3SettingsGroup("fish_timer", Loc.N("Fish timer"), FontAwesomeIcon.Stopwatch, null,
                Toggle(() => Config.StoreFishRecords),
                Toggle(() => Config.UseUnixTimeFishRecords),
                Toggle(() => Config.ShowFishTimer),
                Toggle(() => Config.FishTimerEdit),
                Toggle(() => Config.FishTimerClickthrough),
                Toggle(() => Config.HideUncaughtFish),
                Toggle(() => Config.HideUnavailableFish),
                Toggle(() => Config.ShowFishTimerUptimes),
                Custom(BiteTimeScaleSetting, DrawBiteTimeScale),
                Slider(() => Config.ShowSecondIntervals),
                Slider(() => Config.SecondIntervalsRounding),
                Toggle(() => Config.HideFishSizePopup),
                Toggle(() => Config.ShowCollectableHints),
                Toggle(() => Config.ShowMultiHookHints)),
            new M3SettingsGroup("fish_stats", Loc.N("Fish stats"), FontAwesomeIcon.ChartBar, null,
                Toggle(() => Config.EnableFishStats),
                Toggle(() => Config.EnableReportTime),
                Toggle(() => Config.EnableReportSize),
                Toggle(() => Config.EnableReportMulti),
                Toggle(() => Config.EnableFishStatsGraphs)),
            new M3SettingsGroup("gather_window", Loc.N("Gather window"), FontAwesomeIcon.ListUl, Loc.N("The small window with your pinned items and their uptimes."),
                Toggle(() => Config.ShowGatherWindow),
                Custom(GatherWindowModeSetting, () => SettingRows.Segmented(GatherWindowModeSetting, GatherWindowModes, GatherWindowModeSegments)),
                Slider(() => Config.GatherWindowTransparencyPercent),
                Toggle(() => Config.AutoSizeGatherWindow),
                Toggle(() => Config.ShowGatherWindowTimers),
                Toggle(() => Config.ShowGatherWindowAlarms),
                Toggle(() => Config.SortGatherWindowByUptime),
                Toggle(() => Config.SortGatherWindowByRegion),
                Toggle(() => Config.ShowGatherWindowOnlyAvailable),
                Toggle(() => Config.HideGatherWindowCompletedItems),
                Toggle(() => Config.HideGatherWindowInDuty),
                Nested(() => Config.OnlyShowGatherWindowHoldingKey,
                    Custom(HoldKeySetting, () => SettingRows.HoldKey(HoldKeySetting, Configuration.ValidKeys))),
                Toggle(() => Config.LockGatherWindow),
                Custom(GatherWindowHotkeySetting, () => SettingRows.Hotkey(GatherWindowHotkeySetting)),
                Custom(DeleteModifierSetting, () => SettingRows.Modifier(DeleteModifierSetting))),
            new M3SettingsGroup("node_markers", Loc.N("Node markers"), FontAwesomeIcon.MapMarkerAlt,
                Loc.N("Shows a marker on the next node. Visual only, it never moves your character."),
                Nested(() => AutoCfg.HighlightNextNode, Toggle(() => AutoCfg.HighlightDrawLine)),
                Slider(() => AutoCfg.NodeMarkerIconSizePercent),
                Slider(() => AutoCfg.NodeMarkerOpacityPercent),
                Slider(() => AutoCfg.NodeMarkerFadeDistance)),
            new M3SettingsGroup("spearfishing", Loc.N("Spearfishing"), FontAwesomeIcon.Water, null,
                Toggle(() => Config.ShowSpearfishHelper),
                Toggle(() => Config.ShowSpearfishNames),
                Toggle(() => Config.ShowSpearfishSpeed),
                Toggle(() => Config.ShowAvailableSpearfish),
                Toggle(() => Config.ShowSpearfishListIconsAsText),
                Toggle(() => Config.ShowSpearfishCenterLine),
                Nested(() => Config.FixNamesOnPosition, Slider(() => Config.FixNamesPercentage))),
            new M3SettingsGroup("colors", Loc.N("Colors"), FontAwesomeIcon.PaintBrush, Loc.N("Colors used in tables, the gather window and chat messages."),
                Custom($"Colors colors {string.Join(' ', Array.ConvertAll(ColorIds, c => c.Data().Name))}", DrawColors),
                Custom("Names in chat commands in chat arguments in chat alarm message in chat palette", DrawChatColors)));

    private static ConfigSetting<Vector4> AccentSetting
        => field ??= S(() => Config.UiAccentColor);

    private static ConfigSetting<M3Language> LanguageSetting
        => field ??= S(() => Config.UiLanguage);

    private static ConfigSetting<float> TextScaleSetting
        => field ??= S(() => Config.UiTextScale);

    private static ConfigSetting<float> TextContrastSetting
        => field ??= S(() => Config.UiTextContrast);

    private static ConfigSetting<float> ElementScaleSetting
        => field ??= S(() => Config.UiElementScale);

    private static ConfigSetting<float> PaddingScaleSetting
        => field ??= S(() => Config.UiPaddingScale);

    private static ConfigSetting<float> MotionScaleSetting
        => field ??= S(() => Config.UiMotionScale);

    private static ConfigSetting<ModifiableHotkey> MainHotkeySetting
        => field ??= S(() => Config.MainInterfaceHotkey);

    private static ConfigSetting<ushort> BiteTimeScaleSetting
        => field ??= S(() => Config.FishTimerScale);

    private static ConfigSetting<GatherWindowDisplayMode> GatherWindowModeSetting
        => field ??= S(() => Config.GatherWindowMode);

    private static ConfigSetting<VirtualKey> HoldKeySetting
        => field ??= S(() => Config.GatherWindowHoldKey);

    private static ConfigSetting<ModifiableHotkey> GatherWindowHotkeySetting
        => field ??= S(() => Config.GatherWindowHotkey);

    private static ConfigSetting<ModifierHotkey> DeleteModifierSetting
        => field ??= S(() => Config.GatherWindowDeleteModifier);

    private static ConfigSetting<Dictionary<ColorId, uint>> ColorsSetting
        => field ??= S(() => Config.Colors);

    private static ConfigSetting<int>[] ChatColorSettings
        => field ??=
        [
            S(() => Config.SeColorNames),
            S(() => Config.SeColorCommands),
            S(() => Config.SeColorArguments),
            S(() => Config.SeColorAlarm),
        ];

    private static void DrawAccentColor()
        => SettingRows.Row(AccentSetting, static (string label, string? description, bool enabled, ref Vector4 value) =>
        {
            if (!M3Widgets.RowColorChoices(label, ref value, MaterialUI.AccentPresets, description, enabled: enabled))
            {
                return false;
            }

            value = value with { W = 1f };
            return true;
        });

    private static void DrawResetSizes()
    {
        var store = GatherBuddy.ConfigStore;
        ConfigSetting[] sizes = [TextScaleSetting, ElementScaleSetting, PaddingScaleSetting, MotionScaleSetting];
        var isDefault = true;
        foreach (var size in sizes)
        {
            isDefault &= size.IsDefaultValue(size.GetBoxed(Config));
        }

        if (!M3Widgets.Button("##theme_reset_sizes", Loc.T("Reset sizes"), M3ButtonStyle.Text, FontAwesomeIcon.Undo, enabled: !isDefault))
        {
            return;
        }

        foreach (var size in sizes)
        {
            store.Reset(size);
        }
    }

    private static void DrawAnimationLength()
    {
        var reducedMotion = Dalamud.PluginInterface.UiBuilder.ShouldUseReducedMotion;
        SettingRows.Slider(MotionScaleSetting, 100f, "%.0f%%",
            reducedMotion ? Loc.T("Dalamud's Reduced Motion setting is active, so animations are currently off.") : null, !reducedMotion);
    }

    private void DrawResetWindow()
    {
        var hasWindowOverrides = _interface.IsPinned
            || _interface.IsClickthrough
            || _interface.IsTopMost
            || _interface.BgAlpha.HasValue
            || _interface.WindowOpacity.HasValue
            || _interface.BackgroundBlur.HasValue;
        if (!M3Widgets.Button("##appearance_reset_window", Loc.T("Reset window"), M3ButtonStyle.Text, FontAwesomeIcon.Undo, enabled: hasWindowOverrides))
        {
            return;
        }

        _interface.IsPinned = false;
        _interface.IsClickthrough = false;
        _interface.IsTopMost = false;
        _interface.BgAlpha = null;
        _interface.WindowOpacity = null;
        _interface.BackgroundBlur = null;
    }

    private static void DrawBiteTimeScale()
        => SettingRows.Row(BiteTimeScaleSetting, static (string label, string? description, bool enabled, ref ushort value) =>
        {
            var seconds = value / 1000f;
            if (!M3Widgets.RowNumber(label, ref seconds, 0.5f, FishRecord.MinBiteTime * 2 / 1000f, FishRecord.MaxBiteTime / 1000f, "%.1f", "s",
                    description, enabled))
            {
                return false;
            }

            value = (ushort)Math.Clamp((int)(seconds * 1000f + 0.9f), FishRecord.MinBiteTime * 2, FishRecord.MaxBiteTime);
            return true;
        });

    private static readonly M3Segment[] GatherWindowModeSegments = [new(Loc.N("Minimal")), new(Loc.N("Full"))];

    private static readonly GatherWindowDisplayMode[] GatherWindowModes = [GatherWindowDisplayMode.Minimal, GatherWindowDisplayMode.Full];

    private static readonly ColorId[] ColorIds = Enum.GetValues<ColorId>();

    private static readonly string[] ColorLabels = Array.ConvertAll(ColorIds, c => $"{c.Data().Name}##color_{c}");

    private static void DrawColors()
    {
        var store = GatherBuddy.ConfigStore;
        for (var i = 0; i < ColorIds.Length; ++i)
        {
            var color = ColorIds[i];
            var (defaultColor, _, description) = color.Data();
            var current = Config.Colors.TryGetValue(color, out var packed) ? packed : defaultColor;
            var value = ImGui.ColorConvertU32ToFloat4(current);
            if (!M3Widgets.RowColor(ColorLabels[i], ref value, ImGui.ColorConvertU32ToFloat4(defaultColor), description))
            {
                continue;
            }

            var updated = ImGui.ColorConvertFloat4ToU32(value);
            if (updated != current)
            {
                var colors = new Dictionary<ColorId, uint>(Config.Colors) { [color] = updated };
                store.Set(ColorsSetting, colors);
            }
        }
    }

    private static void DrawChatColors()
    {
        M3Widgets.SectionLabel(Loc.T("Chat colors"));
        foreach (var setting in ChatColorSettings)
        {
            SettingRows.Row(setting, DrawPaletteColor);
        }
    }

    private static bool DrawPaletteColor(string label, string? description, bool enabled, ref int current)
    {
        var colors = Configuration.ForegroundColors;
        var swatch = M3Widgets.ColorSwatchSize;
        var scale = M3.Scale;
        var row = M3SettingRow.Begin(label[..Math.Max(0, label.IndexOf("##", StringComparison.Ordinal))], description, new Vector2(swatch));
        var origin = row.ControlPosition;
        var popupId = $"##palette_{label}";
        var changed = false;

        ImGui.SetCursorScreenPos(origin);
        var hasColor = colors.TryGetValue(current, out var packed);
        if (ImGui.InvisibleButton($"##swatch_{label}", new Vector2(swatch)) && enabled)
        {
            ImGui.OpenPopup(popupId);
        }

        var hovered = ImGui.IsItemHovered();
        var min = ImGui.GetItemRectMin();
        var max = ImGui.GetItemRectMax();
        var drawList = ImGui.GetWindowDrawList();
        var s = M3.Scheme;
        if (hasColor)
        {
            drawList.AddRectFilled(min, max, packed, M3.ShapeSmall);
        }
        else
        {
            drawList.AddRectFilled(min, max, M3.U32(s.SurfaceContainerHighest), M3.ShapeSmall);
            drawList.AddLine(new Vector2(min.X + 4f * scale, max.Y - 4f * scale), new Vector2(max.X - 4f * scale, min.Y + 4f * scale),
                M3.U32(s.Error, 0.8f), 1.5f * scale);
        }

        drawList.AddRect(min, max, M3.U32(hovered ? s.OnSurface : s.Outline, hovered ? 0.9f : 0.6f), M3.ShapeSmall, ImDrawFlags.None, 1f * scale);
        if (hovered)
        {
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            M3Tooltip.Show(hasColor ? $"Color {current}" : "No color");
        }

        if (enabled && ImGui.IsItemClicked(ImGuiMouseButton.Right) && current != -1)
        {
            current = -1;
            changed = true;
        }

        M3SettingRow.End(row);
        if (DrawPalettePopup(popupId, colors, current, out var picked))
        {
            current = picked;
            changed = true;
        }

        return changed;
    }

    private static bool DrawPalettePopup(string popupId, IDictionary<int, uint> colors, int current, out int picked)
    {
        picked = current;
        if (!ImGui.BeginPopup(popupId))
        {
            return false;
        }

        var scale = M3.Scale;
        var box = 22f * scale;
        var gap = 4f * scale;
        const int perLine = 10;
        var counter = 0;
        var changed = false;
        foreach (var (index, value) in colors)
        {
            if (counter++ % perLine != 0)
            {
                ImGui.SameLine(0f, gap);
            }

            if (ImGui.InvisibleButton($"##palette_entry_{index}", new Vector2(box)))
            {
                picked = index;
                changed = true;
                ImGui.CloseCurrentPopup();
            }

            var min = ImGui.GetItemRectMin();
            var max = ImGui.GetItemRectMax();
            var drawList = ImGui.GetWindowDrawList();
            drawList.AddRectFilled(min, max, value, M3.ShapeExtraSmall);
            if (index == current)
            {
                drawList.AddRect(min - new Vector2(2f * scale), max + new Vector2(2f * scale), M3.U32(M3.Scheme.Primary), M3.ShapeExtraSmall,
                    ImDrawFlags.None, 2f * scale);
            }

            if (ImGui.IsItemHovered())
            {
                M3Tooltip.Show($"Color {index}");
            }
        }

        ImGui.EndPopup();
        return changed;
    }
}
