using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Keys;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;
using GatherBuddy.AutoGather.Extensions;
using GatherBuddy.AutoGather.Lists;
using GatherBuddy.Classes;
using GatherBuddy.Config;
using GatherBuddy.Enums;
using GatherBuddy.Gui;
using GatherBuddy.Interfaces;
using GatherBuddy.RebornUI;
using GatherBuddy.Time;
using GatherBuddy.Utility;
using RebornMaterial;
using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text;
using Functions = GatherBuddy.Plugin.Functions;
using ImRaii = Dalamud.Interface.Utility.Raii.ImRaii;

namespace GatherBuddy.GatherHelper;

public class GatherWindow : M3PanelWindow
{
    private static readonly Vector2 DefaultSize = new(300f, 340f);

    private new static readonly WindowSizeConstraints DefaultConstraints = new()
    {
        MinimumSize = new Vector2(180f, 100f),
        MaximumSize = new Vector2(1200f, 1200f),
    };

    private static readonly M3WindowAction[] UnlockedActions =
    [
        new("##gw_open_ui", FontAwesomeIcon.ExternalLinkAlt, "Open GatherBuddy window"),
        new("##gw_lock_win", FontAwesomeIcon.LockOpen, "Lock window position"),
    ];

    private static readonly M3WindowAction[] LockedActions =
    [
        new("##gw_open_ui", FontAwesomeIcon.ExternalLinkAlt, "Open GatherBuddy window"),
        new("##gw_lock_win", FontAwesomeIcon.Lock, "Unlock window position"),
    ];

    private readonly GatherBuddy _plugin;
    private readonly GatherWindowContent _content;
    private TimeStamp _earliestKeyboardToggle = TimeStamp.Epoch;

    public GatherWindow(GatherBuddy plugin)
        : base("Gather Window###GatherHelperReborn", "GBR - Gather Window", DefaultSize, DefaultConstraints)
    {
        _plugin = plugin;
        _content = new GatherWindowContent(plugin);
        IsOpen = GatherBuddy.Config.ShowGatherWindow;
        RespectCloseHotkey = false;
        AllowPinning = false;
        AllowClickthrough = false;
        Namespace = "GatherHelperReborn";
        DisableWindowSounds = true;
    }

    protected override string Title
        => "Gather Window";

    protected override M3WindowAction[] WindowActions
        => GatherBuddy.Config.LockGatherWindow ? LockedActions : UnlockedActions;

    protected override (string Text, Vector4? Color) Status
        => (GatherBuddy.AutoGather.AutoStatus, GatherBuddy.AutoGather.Enabled ? M3.Scheme.Success : null);

    protected override ImGuiWindowFlags ExtraFlags
        => ImGuiWindowFlags.NoFocusOnAppearing
          | ImGuiWindowFlags.NoNavFocus
          | (GatherBuddy.Config.LockGatherWindow ? ImGuiWindowFlags.NoMove : ImGuiWindowFlags.None);

    protected override bool AutoSizeToContent
        => GatherBuddy.Config.AutoSizeGatherWindow;

    protected override void OnWindowAction(int index)
    {
        switch (index)
        {
            case 0:
            _plugin.Interface.Toggle();
            break;
            case 1:
            GatherBuddy.Config.LockGatherWindow = !GatherBuddy.Config.LockGatherWindow;
            GatherBuddy.Config.Save();
            break;
        }
    }

    public override void OnClose()
    {
        GatherBuddy.Config.ShowGatherWindow = false;
        GatherBuddy.Config.Save();
    }

    internal static void DrawTime(ILocation? loc, TimeInterval time, bool uptimeDependency)
    {
        if (!GatherBuddy.Config.ShowGatherWindowTimers || !ImGui.TableNextColumn())
        {
            return;
        }

        if (time.Equals(TimeInterval.Always))
        {
            return;
        }

        var active = time.Start <= GatherBuddy.Time.ServerTime;
        var colorU32 = (active, uptimeDependency) switch
        {
            (true, true) => ColorId.DependentAvailableFish.Value(),
            (true, false) => ColorId.AvailableItem.Value(),
            (false, true) => ColorId.DependentUpcomingFish.Value(),
            (false, false) => ColorId.UpcomingItem.Value(),
        };

        using var color = ImRaii.PushColor(ImGuiCol.Text, Ui.TextColor(colorU32));
        ImGui.TextUnformatted(TimeInterval.DurationString(active ? time.End : time.Start, GatherBuddy.Time.ServerTime, false));
        color.Pop();

        CreateTooltip(null, loc, time);
    }

    private static string TooltipText(ILocation? loc, TimeInterval time)
    {
        var sb = new StringBuilder();
        sb.Append(loc == null
            ? "Unknown Location\nUnknown Territory\nUnknown Aetheryte\n"
            : $"{loc.Name}\n{loc.Territory.Name}\n{loc.ClosestAetheryte?.Name ?? "No Aetheryte"}\n");

        sb.Append(time.Equals(TimeInterval.Always)
            ? "Always Up"
            : $"{time.Start}\n{time.End}\n{time.DurationString()}\n{TimeInterval.DurationString(time.Start > GatherBuddy.Time.ServerTime ? time.Start : time.End, GatherBuddy.Time.ServerTime, false)}");

        return sb.ToString();
    }

    internal static void CreateTooltip(IGatherable? item, ILocation? loc, TimeInterval time)
    {
        if (!ImGui.IsItemHovered())
        {
            return;
        }

        if (item is not Fish fish)
        {
            ImGui.SetTooltip(TooltipText(loc, time));
            return;
        }

        var extendedFish = Interface.FindExtendedFish(fish);
        if (extendedFish == null)
        {
            ImGui.SetTooltip(TooltipText(loc, time));
            return;
        }

        using var tt = ImRaii.Tooltip();

        ImGui.Text(TooltipText(loc, time));
        ImGui.NewLine();
        extendedFish.SetTooltip(loc?.Territory ?? Territory.Invalid, ImGuiHelpers.ScaledVector2(40, 40), ImGuiHelpers.ScaledVector2(20, 20),
            ImGuiHelpers.ScaledVector2(30, 30),
            false);
    }

    internal static bool HasPredatorTimerIssue(IGatherable item)
    {
        if (item is not Fish fish || fish.Predators.Length == 0)
        {
            return false;
        }

        foreach (var (predatorFish, _) in fish.Predators)
        {
            if (CheckRestrictions(predatorFish, fish))
            {
                return true;
            }
        }

        return false;

        static bool CheckRestrictions(Fish predator, Fish target)
        {
            if (predator.FishRestrictions.HasFlag(FishRestrictions.Time))
            {
                if (!target.FishRestrictions.HasFlag(FishRestrictions.Time))
                {
                    return true;
                }

                if (!predator.Interval.Contains(target.Interval))
                {
                    return true;
                }
            }

            if (predator.FishRestrictions.HasFlag(FishRestrictions.Weather))
            {
                if (!target.FishRestrictions.HasFlag(FishRestrictions.Weather))
                {
                    return true;
                }

                if (predator.CurrentWeather.Length > 0 && HasWeatherOutside(target.CurrentWeather, predator.CurrentWeather))
                {
                    return true;
                }

                if (predator.PreviousWeather.Length > 0 && HasWeatherOutside(target.PreviousWeather, predator.PreviousWeather))
                {
                    return true;
                }
            }

            return false;
        }
    }

    private static bool HasWeatherOutside(Structs.Weather[] weathers, Structs.Weather[] allowed)
    {
        foreach (var weather in weathers)
        {
            if (Array.IndexOf(allowed, weather) < 0)
            {
                return true;
            }
        }

        return false;
    }

    private void CheckHotkeys()
    {
        if (_earliestKeyboardToggle > GatherBuddy.Time.ServerTime || !Functions.CheckKeyState(GatherBuddy.Config.GatherWindowHotkey, false))
        {
            return;
        }

        _earliestKeyboardToggle = GatherBuddy.Time.ServerTime.AddMilliseconds(500);
        GatherBuddy.Config.ShowGatherWindow = !GatherBuddy.Config.ShowGatherWindow;
        GatherBuddy.Config.Save();
    }

    public override void PreOpenCheck()
    {
        CheckHotkeys();
        IsOpen = GatherBuddy.Config.ShowGatherWindow;
    }

    public override bool DrawConditions()
        => GatherBuddy.Config.GatherWindowMode == GatherWindowDisplayMode.Full
          && _content.ShouldDraw();

    internal static Vector4 GatherWindowBgColor(float alpha)
    {
        var value = ColorId.GatherWindowBackground.Value();
        if (value == ColorId.GatherWindowBackground.Data().DefaultColor)
        {
            return M3.Alpha(M3.Scheme.SurfaceContainerLowest, alpha);
        }

        var custom = ImGui.ColorConvertU32ToFloat4(value);
        return custom with { W = custom.W * alpha };
    }

    protected override void DrawBackdrop(float rounding)
    {
        var alpha = System.Math.Clamp(1f - (GatherBuddy.Config.GatherWindowTransparencyPercent / 100f), 0f, 1f);
        if (alpha <= 0f)
        {
            return;
        }

        var min = ImGui.GetWindowPos();
        var max = min + ImGui.GetWindowSize();
        var drawList = ImGui.GetWindowDrawList();
        var s = M3.Scheme;
        drawList.AddRectFilled(min, max, ImGui.ColorConvertFloat4ToU32(GatherWindowBgColor(alpha)), rounding);
        drawList.AddRect(min, max, M3.U32(s.OutlineVariant, alpha * 0.75f), rounding, ImDrawFlags.None, 1f * M3.Scale);
    }

    protected override void DrawContents()
    {
        var contentW = _content.DrawBody(includeHeaderButtons: false, autoSizeWidth: GatherBuddy.Config.AutoSizeGatherWindow);
        SetAutoSizeContentWidth(contentW);
        _content.DeleteItem();
    }
}

public sealed class GatherWindowMinimal : M3Window
{
    private readonly GatherWindowContent _content;
    private int _pushedColors;
    private int _pushedVars;

    public GatherWindowMinimal(GatherBuddy plugin)
        : base("##GatherHelperRebornMinimal",
            ImGuiWindowFlags.NoTitleBar
          | ImGuiWindowFlags.NoCollapse
          | ImGuiWindowFlags.NoFocusOnAppearing
          | ImGuiWindowFlags.NoNavFocus)
    {
        _content = new GatherWindowContent(plugin);
        IsOpen = GatherBuddy.Config.ShowGatherWindow;
        RespectCloseHotkey = false;
        Namespace = "GatherHelperReborn";
        DisableWindowSounds = true;
        Size = new Vector2(280f, 220f);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(180f, 80f),
            MaximumSize = new Vector2(1200f, 1200f),
        };
    }

    public override void PreOpenCheck()
        => IsOpen = GatherBuddy.Config.ShowGatherWindow;

    public override bool DrawConditions()
        => GatherBuddy.Config.GatherWindowMode == GatherWindowDisplayMode.Minimal
          && _content.ShouldDraw();

    protected override void PreDrawThemed()
    {
        Flags = ImGuiWindowFlags.NoTitleBar
              | ImGuiWindowFlags.NoCollapse
              | ImGuiWindowFlags.NoFocusOnAppearing
              | ImGuiWindowFlags.NoNavFocus
              | (GatherBuddy.Config.LockGatherWindow ? ImGuiWindowFlags.NoMove : ImGuiWindowFlags.None)
              | (GatherBuddy.Config.AutoSizeGatherWindow
                    ? ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoScrollbar
                    : ImGuiWindowFlags.None);

        var alpha = System.Math.Clamp(1f - (GatherBuddy.Config.GatherWindowTransparencyPercent / 100f), 0f, 1f);
        var s = M3.Scheme;
        ImGui.PushStyleColor(ImGuiCol.WindowBg, GatherWindow.GatherWindowBgColor(alpha));
        ImGui.PushStyleColor(ImGuiCol.Border, M3.Alpha(s.OutlineVariant, alpha * 0.75f));
        ImGui.PushStyleColor(ImGuiCol.PopupBg, s.SurfaceContainer);
        ImGui.PushStyleColor(ImGuiCol.Separator, M3.Alpha(s.OutlineVariant, 0.55f));
        _pushedColors = 4;

        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, M3.ShapeMedium);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, alpha > 0f ? 1f : 0f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(M3.Space2, M3.Space2));
        _pushedVars = 3;
    }

    protected override void PostDrawThemed()
    {
        if (_pushedVars > 0)
        {
            ImGui.PopStyleVar(_pushedVars);
            _pushedVars = 0;
        }

        if (_pushedColors > 0)
        {
            ImGui.PopStyleColor(_pushedColors);
            _pushedColors = 0;
        }
    }

    public override void Draw()
    {
        _content.DrawBody(includeHeaderButtons: true, autoSizeWidth: GatherBuddy.Config.AutoSizeGatherWindow);
        _content.DeleteItem();
    }
}

internal sealed class GatherWindowContent(GatherBuddy plugin)
{
    private readonly List<(IGatherable Item, ILocation Location, TimeInterval Uptime, uint Quantity)> _data = [];
    private readonly Dictionary<IGatherable, long> _quantities = [];
    private readonly List<int?> _inventoryCounts = [];
    private readonly Dictionary<uint, (TimeInterval Uptime, long Travel)> _regions = [];
    private readonly HashSet<uint> _collapsedRegions = [];
    private int _autoGatherRevision = -1;
    private int _presetRevision = -1;
    private TimeStamp _lastRefreshTime;
    private long _lastRefreshTick;
    private bool _lastSortByUptime;
    private bool _lastSortByRegion;
    private uint _lastTerritory;
    private int _deleteSet = -1;
    private int _deleteItemIdx = -1;
    private bool _deleteAutoGather;
    private AutoGatherList? _deleteListObj;

    public bool ShouldDraw()
        => !(CheckHoldKey() || CheckDuty() || CheckAvailable()) && Dalamud.ClientState.IsLoggedIn;

    public float DrawBody(bool includeHeaderButtons, bool autoSizeWidth)
    {
        var autoGatherOn = GatherBuddy.AutoGather.Enabled;
        var chipLabel = $"Auto-Gather: {GatherBuddy.AutoGather.AutoStatus}";
        var chipIcon = autoGatherOn ? FontAwesomeIcon.Stop : FontAwesomeIcon.Play;
        var contentW = M3Widgets.ChipWidth(chipLabel, chipIcon);

        if (includeHeaderButtons)
        {
            var headerRow = new M3Layout.Row(M3Widgets.ChipHeight);
            headerRow.Place(M3Widgets.ChipHeight);
            if (M3Widgets.Chip("##ag_toggle", chipLabel, autoGatherOn, chipIcon,
                    "Click to start/stop Auto-Gather.\nRight-click to open GatherBuddy."))
            {
                GatherBuddy.AutoGather.Enabled = !autoGatherOn;
            }

            if (ImGui.IsItemClicked(ImGuiMouseButton.Right))
            {
                plugin.Interface.Toggle();
            }

            headerRow.Next(M3Widgets.ChipHeight, M3.Space1);
            if (M3Widgets.IconButton("##open_ui", FontAwesomeIcon.ExternalLinkAlt, "Open GatherBuddy window", diameter: M3Widgets.ChipHeight))
            {
                plugin.Interface.Toggle();
            }

            headerRow.Next(M3Widgets.ChipHeight, M3.Space1);
            var locked = GatherBuddy.Config.LockGatherWindow;
            if (M3Widgets.IconButton("##lock_win", locked ? FontAwesomeIcon.Lock : FontAwesomeIcon.LockOpen,
                    locked ? "Unlock window position" : "Lock window position", diameter: M3Widgets.ChipHeight))
            {
                GatherBuddy.Config.LockGatherWindow = !locked;
                GatherBuddy.Config.Save();
            }

            contentW += (M3Widgets.ChipHeight * 2f) + (M3.Space1 * 2f);
        }
        else
        {
            if (M3Widgets.Chip("##ag_toggle", chipLabel, autoGatherOn, chipIcon,
                    "Click to start/stop Auto-Gather.\nRight-click to open GatherBuddy."))
            {
                GatherBuddy.AutoGather.Enabled = !autoGatherOn;
            }

            if (ImGui.IsItemClicked(ImGuiMouseButton.Right))
            {
                plugin.Interface.Toggle();
            }
        }

        if (GatherBuddy.AutoGather.CurrentRequestedTarget is { } target)
        {
            using (ImRaii.PushFont(UiBuilder.IconFont))
            {
                ImGui.TextColored(M3.TextColor(M3.Scheme.Primary), FontAwesomeIcon.Crosshairs.ToIconString());
            }

            ImGui.SameLine(0, M3.Space1);
            var targetName = target.Name[GatherBuddy.Language];
            ImGui.TextColored(M3.TextColor(M3.Scheme.Primary), targetName);
            contentW = MathF.Max(contentW,
                M3Draw.MeasureIcon(FontAwesomeIcon.Crosshairs).X + M3.Space1 + ImGui.CalcTextSize(targetName).X);
        }

        ImGui.Separator();

        var showTimers = GatherBuddy.Config.ShowGatherWindowTimers;
        var maxItemW = 0f;
        var maxTimerW = 0f;
        var maxRegionW = 0f;
        var cellPadX = M3.Space2;
        var lineH = ImGui.GetTextLineHeight();
        var now = GatherBuddy.Time.ServerTime;
        _inventoryCounts.Clear();
        foreach (var (item, loc, time, quantity) in _data)
        {
            var visibleCount = VisibleInventoryCount(item, time, quantity);
            _inventoryCounts.Add(visibleCount);
            if (!autoSizeWidth || visibleCount is not { } invCount)
            {
                continue;
            }

            if (_lastSortByRegion)
            {
                var territory = RegionOf(loc);
                maxRegionW = MathF.Max(maxRegionW, lineH + M3.Space1 + ImGui.CalcTextSize(RegionName(territory)).X + 4f * M3.Scale);
                if (_collapsedRegions.Contains(territory.Id))
                {
                    continue;
                }
            }

            var qtyText = quantity > 0 ? $" ({invCount}/{quantity})" : string.Empty;
            var label = $"{item.Name[GatherBuddy.Language]}{qtyText}";
            maxItemW = MathF.Max(maxItemW, lineH + M3.Space1 + ImGui.CalcTextSize(label).X + 4f * M3.Scale);
            if (showTimers && !time.Equals(TimeInterval.Always))
            {
                var timerText = TimeInterval.DurationString(time.Start <= now ? time.End : time.Start, now, false);
                maxTimerW = MathF.Max(maxTimerW, ImGui.CalcTextSize(timerText).X + 4f * M3.Scale);
            }
        }

        maxItemW = MathF.Max(maxItemW, maxRegionW - (maxTimerW > 0f ? maxTimerW + (cellPadX * 2f) : 0f));

        using var tableStyle = M3Table.PushStyle();
        using var cellPad = ImRaii.PushStyle(ImGuiStyleVar.CellPadding, new Vector2(cellPadX, M3.Space1 * 0.5f));
        using var table = ImRaii.Table("##table", showTimers ? 2 : 1,
            ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.RowBg | ImGuiTableFlags.NoSavedSettings);
        if (table)
        {
            if (autoSizeWidth)
            {
                ImGui.TableSetupColumn("##item", ImGuiTableColumnFlags.WidthFixed, MathF.Ceiling(maxItemW));
                if (showTimers)
                {
                    ImGui.TableSetupColumn("##time", ImGuiTableColumnFlags.WidthFixed, MathF.Ceiling(maxTimerW));
                }
            }
            else
            {
                ImGui.TableSetupColumn("##item", ImGuiTableColumnFlags.WidthStretch);
                if (showTimers)
                {
                    ImGui.TableSetupColumn("##time", ImGuiTableColumnFlags.WidthFixed);
                }
            }

            uint? region = null;
            for (var i = 0; i < _data.Count; i++)
            {
                if (_inventoryCounts[i] is not { } inventoryCount)
                {
                    continue;
                }

                var (item, loc, time, quantity) = _data[i];
                if (_lastSortByRegion)
                {
                    var territory = RegionOf(loc);
                    if (region != territory.Id)
                    {
                        region = territory.Id;
                        DrawRegionHeader(territory);
                    }

                    if (_collapsedRegions.Contains(territory.Id))
                    {
                        continue;
                    }
                }

                DrawItem(item, loc, time, quantity, inventoryCount);
            }
        }

        var tableW = maxItemW + (cellPadX * 2f) + (showTimers && maxTimerW > 0f ? maxTimerW + (cellPadX * 2f) : 0f);
        return MathF.Max(contentW, tableW);
    }

    public void DeleteItem()
    {
        if (_deleteItemIdx < 0)
        {
            return;
        }

        if (_deleteAutoGather && _deleteListObj != null)
        {
            plugin.AutoGatherListsManager.RemoveItem(_deleteListObj, _deleteItemIdx);
            _deleteListObj = null;
        }
        else if (!_deleteAutoGather && _deleteSet >= 0)
        {
            var preset = plugin.GatherWindowManager.Presets[_deleteSet];
            plugin.GatherWindowManager.RemoveItem(preset, _deleteItemIdx);
            _deleteSet = -1;
        }

        _deleteItemIdx = -1;
    }

    private static bool CheckHoldKey()
    {
        if (!GatherBuddy.Config.OnlyShowGatherWindowHoldingKey || GatherBuddy.Config.GatherWindowHoldKey == VirtualKey.NO_KEY)
        {
            return false;
        }

        return !Dalamud.Keys[GatherBuddy.Config.GatherWindowHoldKey];
    }

    private static bool CheckDuty()
        => GatherBuddy.Config.HideGatherWindowInDuty && Functions.BoundByDuty();

    private bool CheckAvailable()
    {
        var agRevision = plugin.AutoGatherListsManager.ActiveItemsRevision;
        var presetRevision = plugin.GatherWindowManager.ActiveItemsRevision;
        var listsChanged = agRevision != _autoGatherRevision || presetRevision != _presetRevision;
        if (listsChanged)
        {
            _quantities.Clear();
            foreach (var (item, quantity) in plugin.AutoGatherListsManager.ActiveItems)
            {
                _quantities.TryGetValue(item, out var total);
                _quantities[item] = total + quantity;
            }

            foreach (var item in plugin.GatherWindowManager.ActiveItems)
            {
                _quantities.TryAdd(item, 0);
            }
        }

        var now = GatherBuddy.Time.ServerTime;
        var sortByUptime = GatherBuddy.Config.SortGatherWindowByUptime;
        var sortByRegion = GatherBuddy.Config.SortGatherWindowByRegion;
        var territory = Dalamud.ClientState.TerritoryType;
        var nowTick = Environment.TickCount64;
        if (listsChanged || now != _lastRefreshTime || nowTick - _lastRefreshTick >= 250
         || sortByUptime != _lastSortByUptime || sortByRegion != _lastSortByRegion || territory != _lastTerritory)
        {
            _data.Clear();
            var targetLocations = sortByRegion ? GatherableSources.TargetLocations() : null;
            foreach (var (item, quantity) in _quantities)
            {
                var (loc, time) = targetLocations != null && quantity > 0
                    ? GatherableSources.PlannedLocation(item, plugin.AutoGatherListsManager.GetPreferredLocation(item), targetLocations)
                    : GatherBuddy.UptimeManager.BestLocation(item);
                _data.Add((item, loc, time, (uint)quantity));
            }

            if (sortByUptime)
            {
                _data.StableSort(static (x, y) => x.Uptime.Compare(y.Uptime));
            }

            if (sortByRegion)
            {
                SortDataByRegion(sortByUptime);
            }

            _autoGatherRevision = agRevision;
            _presetRevision = presetRevision;
            _lastRefreshTime = now;
            _lastRefreshTick = nowTick;
            _lastSortByUptime = sortByUptime;
            _lastSortByRegion = sortByRegion;
            _lastTerritory = territory;
        }

        if (_data.Count == 0)
        {
            return true;
        }

        if (!GatherBuddy.Config.ShowGatherWindowOnlyAvailable)
        {
            return false;
        }

        for (var i = 0; i < _data.Count; i++)
        {
            if (_data[i].Uptime.Start <= now)
            {
                return false;
            }
        }

        return true;
    }

    private void SortDataByRegion(bool sortByUptime)
    {
        var (streamX, streamY, plane) = GatherRouteTable.GetPlayerAetherStream();
        _regions.Clear();
        foreach (var (item, loc, time, quantity) in _data)
        {
            var territory = RegionOf(loc).Id;
            var travel = GatherRouteTable.TravelSortKey(loc?.ClosestAetheryte, territory, streamX, streamY, plane);
            var uptime = sortByUptime && VisibleInventoryCount(item, time, quantity) != null ? time : TimeInterval.Always;
            if (_regions.TryGetValue(territory, out var region))
            {
                uptime = uptime.Compare(region.Uptime) < 0 ? uptime : region.Uptime;
                travel = System.Math.Min(travel, region.Travel);
            }

            _regions[territory] = (uptime, travel);
        }

        _data.StableSort((x, y) =>
        {
            var lhs = RegionOf(x.Location);
            var rhs = RegionOf(y.Location);
            if (lhs.Id == rhs.Id)
            {
                return 0;
            }

            var (lhsUptime, lhsTravel) = _regions[lhs.Id];
            var (rhsUptime, rhsTravel) = _regions[rhs.Id];
            var c = lhsUptime.Compare(rhsUptime);
            if (c != 0)
            {
                return c;
            }

            c = lhsTravel.CompareTo(rhsTravel);
            if (c != 0)
            {
                return c;
            }

            c = StringComparer.OrdinalIgnoreCase.Compare(lhs.Name, rhs.Name);
            return c != 0 ? c : lhs.Id.CompareTo(rhs.Id);
        });
    }

    private int? VisibleInventoryCount(IGatherable item, TimeInterval time, uint quantity)
    {
        if (GatherBuddy.Config.ShowGatherWindowOnlyAvailable && time.Start > GatherBuddy.Time.ServerTime)
        {
            return null;
        }

        var inventoryCount = item.GetTotalCount(plugin.AutoGatherListsManager.UsesRetainerInventory(item));
        return quantity > 0 && inventoryCount >= quantity && GatherBuddy.Config.HideGatherWindowCompletedItems ? null : inventoryCount;
    }

    private static Territory RegionOf(ILocation? location)
        => location?.Territory ?? Territory.Invalid;

    private static string RegionName(Territory territory)
        => territory.Name.Length > 0 ? territory.Name : "Unknown region";

    private void DrawRegionHeader(Territory territory)
    {
        ImGui.TableNextRow();
        ImGui.TableSetBgColor(ImGuiTableBgTarget.RowBg0, 0);
        if (!ImGui.TableNextColumn())
        {
            return;
        }

        using var style = ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, new Vector2(M3.Space1, 0f));
        var pos = ImGui.GetCursorScreenPos();
        var lineH = ImGui.GetTextLineHeight();
        if (ImGui.Selectable($"##gw_region_{territory.Id}", false, ImGuiSelectableFlags.SpanAllColumns)
         && !_collapsedRegions.Remove(territory.Id))
        {
            _collapsedRegions.Add(territory.Id);
        }

        var right = ImGui.GetItemRectMax().X;
        var textX = pos.X + lineH + M3.Space1;
        var fullName = RegionName(territory);
        var name = M3Navigation.Truncate(fullName, MathF.Max(1f, right - M3.Space2 - textX));
        if (!ReferenceEquals(name, fullName))
        {
            M3Tooltip.Hovered(fullName);
        }

        var drawList = ImGui.GetWindowDrawList();
        var clipMax = drawList.GetClipRectMax();
        drawList.PushClipRect(drawList.GetClipRectMin(), clipMax with { X = MathF.Max(clipMax.X, right) }, false);
        M3Draw.Chevron(drawList, pos + new Vector2(lineH * 0.5f), _collapsedRegions.Contains(territory.Id) ? 0f : 1f, M3.Scheme.Primary);
        drawList.AddText(new Vector2(textX, pos.Y), M3.TextU32(M3.Scheme.Primary), name);
        drawList.PopClipRect();
    }

    private void DrawItem(IGatherable item, ILocation loc, TimeInterval time, uint quantity, int inventoryCount)
    {
        var hasPredatorIssue = GatherWindow.HasPredatorTimerIssue(item);

        ImGui.TableNextRow();
        if (ImGui.TableNextColumn())
        {
            using var style = ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, new Vector2(M3.Space1, 0f));
            var lineH = ImGui.GetTextLineHeight();
            if (Icons.DefaultStorage.TryLoadIcon(item.ItemData.Icon, out var icon))
            {
                Ui.HoverIcon(icon, new Vector2(lineH));
            }
            else
            {
                ImGui.Dummy(new Vector2(lineH));
            }

            ImGui.SameLine(0, M3.Space1);

            var colorU32 = ResolveItemTextColor(time, quantity > 0 && inventoryCount >= quantity);
            using var color = ImRaii.PushColor(ImGuiCol.Text, Ui.TextColor(colorU32));
            var quantityText = quantity > 0 ? $" ({inventoryCount}/{quantity})" : "";
            if (ImGui.Selectable($"{item.Name[GatherBuddy.Language]}{quantityText}##gw_item_{item.ItemId}", false,
                    ImGuiSelectableFlags.SpanAllColumns | ImGuiSelectableFlags.AllowItemOverlap))
            {
                if (plugin.Executor.LastItem != item)
                {
                    plugin.Executor.GatherItem(item);
                }
                else if (item is Gatherable)
                {
                    plugin.Executor.GatherItemByName("next");
                }
                else
                {
                    plugin.Executor.GatherFishByName("next");
                }
            }

            var clicked = ImGui.IsItemClicked(ImGuiMouseButton.Right);
            color.Pop();
            GatherWindow.CreateTooltip(item, loc, time);

            if (clicked && Dalamud.Keys[VirtualKey.MENU])
            {
                if (quantity > 0)
                {
                    foreach (var list in plugin.AutoGatherListsManager.Lists)
                    {
                        if (!list.Enabled)
                        {
                            continue;
                        }

                        var idx = list.Items.IndexOf(item);
                        if (idx < 0)
                        {
                            continue;
                        }

                        plugin.AutoGatherListsManager.ChangeEnabled(list, item, false);
                        break;
                    }
                }
            }
            else if (clicked && Functions.CheckModifier(GatherBuddy.Config.GatherWindowDeleteModifier, false))
            {
                if (quantity > 0)
                {
                    foreach (var list in plugin.AutoGatherListsManager.Lists)
                    {
                        if (!list.Enabled)
                        {
                            continue;
                        }

                        var idx = list.Items.IndexOf(item);
                        if (idx < 0)
                        {
                            continue;
                        }

                        _deleteListObj = list;
                        _deleteItemIdx = idx;
                        _deleteAutoGather = true;
                        break;
                    }
                }
                else
                {
                    for (var i = 0; i < plugin.GatherWindowManager.Presets.Count; ++i)
                    {
                        var preset = plugin.GatherWindowManager.Presets[i];
                        if (!preset.Enabled)
                        {
                            continue;
                        }

                        var idx = preset.Items.IndexOf(item);
                        if (idx < 0)
                        {
                            continue;
                        }

                        _deleteSet = i;
                        _deleteItemIdx = idx;
                        _deleteAutoGather = false;
                        break;
                    }
                }
            }
            else
            {
                Interface.CreateGatherWindowContextMenu(item, clicked);
            }
        }

        GatherWindow.DrawTime(loc, time, hasPredatorIssue);
    }

    private static uint ResolveItemTextColor(TimeInterval time, bool completed)
    {
        if (completed)
        {
            var disabled = ColorId.DisabledText.Value();
            return disabled == ColorId.DisabledText.Data().DefaultColor
                ? ImGui.ColorConvertFloat4ToU32(M3Text.ColorOf(M3TextStyle.Faint))
                : disabled;
        }

        if (time == TimeInterval.Always)
        {
            var text = ColorId.GatherWindowText.Value();
            if (text == ColorId.GatherWindowText.Data().DefaultColor
             && ColorId.GatherWindowBackground.Value() == ColorId.GatherWindowBackground.Data().DefaultColor)
            {
                return M3.U32(M3.Scheme.OnSurface);
            }

            return text;
        }

        return (time.Start > GatherBuddy.Time.ServerTime
            ? ColorId.GatherWindowUpcoming
            : ColorId.GatherWindowAvailable).Value();
    }
}
