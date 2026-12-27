using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Keys;
using Dalamud.Interface;
using GatherBuddy.AutoGather;
using GatherBuddy.AutoGather.Lists;
using GatherBuddy.Classes;
using GatherBuddy.Crafting;
using GatherBuddy.Interfaces;
using GatherBuddy.Localization;
using GatherBuddy.Plugin;
using GatherBuddy.RebornUI;
using GatherBuddy.RebornUI.Settings;
using GatherBuddy.Time;
using RebornMaterial;
using System;
using System.Collections.Generic;
using System.Numerics;
using ImRaii = Dalamud.Interface.Utility.Raii.ImRaii;

namespace GatherBuddy.Gui;

public class VulcanGatherPanel
{
    private static Vector4 HeaderDim => M3.Scheme.OnSurface;
    private static Vector4 WarnOrange => M3.Scheme.Warning;
    private static Vector4 ErrRed => M3.Scheme.Error;

    private CraftingListEditor? _editor;
    private float? _requirementsHeight;

    private int _deleteItemIdx = -1;
    private AutoGatherList? _deleteListObj;
    private int _moveFromIdx = -1;
    private int _moveToIdx = -1;
    private AutoGatherList? _moveListObj;

    private static readonly TimeSpan CacheTtl = TimeSpan.FromMilliseconds(500);

    private GatherRouteTable.PreparedRouteGroups? _cachedGroups;
    private AutoGatherList? _cachedList;
    private int _cachedListCount = -1;
    private string _cachedFilter = string.Empty;
    private bool _cachedShowRetainer;
    private bool _cachedUsesRetainer;
    private bool _cachedSortByUptime;
    private AutoGatherConfig.AutoGatherListSortMode _cachedSortMode;
    private uint _cachedTerritoryId;
    private DateTime _cachedGroupsAt = DateTime.MinValue;

    private List<Warning>? _cachedWarnings;
    private IReadOnlyList<IGatherable>? _cachedWarningItems;
    private int _cachedWarningCount = -1;
    private bool _cachedWarnUseNav;
    private bool _cachedWarnFishData;
    private bool _cachedWarnAutoHook;
    private DateTime _cachedWarningsAt = DateTime.MinValue;

    public void InvalidateCache()
    {
        _cachedGroups = null;
        _cachedWarnings = null;
    }

    public static void StartGatherFromEditor(CraftingListEditor editor)
    {
        if (GatherBuddy.VulcanGatherPanel == null)
        {
            return;
        }

        GatherBuddy.VulcanGatherPanel._editor = editor;
        GatherBuddy.VulcanGatherPanel.SyncAndEnableGatherOnly();

        var expectedName = $"{editor.PlanningList.Name}...VulcanGather";
        AutoGatherList? created = null;
        if (GatherBuddy.GatherListsManager != null)
        {
            foreach (var list in GatherBuddy.GatherListsManager.Lists)
            {
                if (list.Name == expectedName)
                {
                    created = list;
                    break;
                }
            }
        }

        if (created != null)
        {
            GatherBuddy.MainInterface?.SelectAutoGatherList(created);
        }

        GatherBuddy.MainInterface?.Open(Interface.AutoGatherPageId);
    }

    public static void StopGatherFromEditor()
        => GatherBuddy.VulcanGatherPanel?.DisableGatherOnly();

    public void DrawAutoGatherControls()
    {
        var auto = GatherBuddy.AutoGather;
        if (auto == null)
        {
            return;
        }

        var agOn = auto.Enabled;
        var session = CraftingGatherBridge.IsGatherOnlySessionActive;
        var label = agOn ? "Pause Auto-Gather" : "Start Auto-Gather";
        var row = new Ui.Row(M3Widgets.ButtonHeight);
        row.Place(M3Widgets.ButtonHeight);
        if (M3Widgets.Button("##vgAgToggle", label,
                agOn ? M3ButtonStyle.Tonal : M3ButtonStyle.Filled, agOn ? FontAwesomeIcon.Pause : FontAwesomeIcon.Play,
                tooltip: agOn ? "Pauses gathering. Your list stays as it is." : null))
        {
            if (agOn)
            {
                auto.Enabled = false;
            }
            else
            {
                SyncAndEnableGatherOnly();
            }
        }

        if (session)
        {
            row.Next(M3Widgets.ButtonHeight, M3.Space1);
            if (M3Widgets.Button("##vgStopGather", "Stop & remove list", M3ButtonStyle.Danger, FontAwesomeIcon.Stop,
                    tooltip: "Ends this Start Gather session and deletes its temporary list.\nLists you disabled for it are turned back on."))
            {
                DisableGatherOnly();
            }
        }

        var current = auto.CurrentGatherItem;
        var statusText = agOn && current != null
            ? $"Status: {auto.AutoStatus} ({current.Name[GatherBuddy.Language]})"
            : $"Status: {auto.AutoStatus}";
        row.NextText(statusText, M3TextStyle.Muted, M3.Space2);
        ImGui.Dummy(new Vector2(0, M3.Space1));
    }

    public void DrawRequirementsStrip(IReadOnlyList<IGatherable> items)
    {
        var warnings = GetCachedWarnings(items);
        if (warnings.Count == 0)
        {
            return;
        }

        var lineH = ImGui.GetTextLineHeightWithSpacing();
        var fullHeight = lineH * (warnings.Count + 1.2f);
        var minHeight = lineH * 2.2f;
        var defaultHeight = lineH * 5.2f;
        var height = Math.Clamp(_requirementsHeight ?? defaultHeight, minHeight, Math.Max(fullHeight, minHeight));

        ImGui.PushStyleColor(ImGuiCol.ChildBg, M3.Alpha(M3.Scheme.WarningContainer, 0.55f));
        if (ImGui.BeginChild("##vg_reqs", new Vector2(-1, height), true))
        {
            ImGui.TextColored(M3.TextColor(WarnOrange), "Before you enable:");
            foreach (var w in warnings)
            {
                ImGui.TextColored(M3.TextColor(w.IsError ? ErrRed : WarnOrange), $"  • {w.Text}");
            }
        }

        ImGui.EndChild();
        ImGui.PopStyleColor();

        // Only worth a resize handle when there's actually more content than fits.
        if (fullHeight > height + 1f || _requirementsHeight != null)
        {
            ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(1f, 1f, 1f, 0.05f));
            ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new Vector4(1f, 1f, 1f, 0.15f));
            ImGui.PushStyleColor(ImGuiCol.ButtonActive, new Vector4(1f, 1f, 1f, 0.25f));
            ImGui.Button("##vg_reqs_resize", new Vector2(-1, VulcanUiScaling.Scaled(5f)));
            if (ImGui.IsItemActive())
            {
                var delta = ImGui.GetIO().MouseDelta.Y;
                _requirementsHeight = Math.Clamp(height + delta, minHeight, Math.Max(fullHeight, minHeight));
            }

            ImGui.PopStyleColor(3);
        }

        ImGui.Spacing();
    }

    private readonly record struct Warning(string Text, bool IsError);

    private List<Warning> GetCachedWarnings(IReadOnlyList<IGatherable> items)
    {
        var cfg = GatherBuddy.Config.AutoGatherConfig;
        var useNav = cfg.UseNavigation && Navigation.Enabled;
        var fishData = cfg.FishDataCollection;
        var autoHook = AutoHook.Enabled;
        var nowUtc = DateTime.UtcNow;

        if (_cachedWarnings != null
         && ReferenceEquals(_cachedWarningItems, items)
         && _cachedWarningCount == items.Count
         && _cachedWarnUseNav == useNav
         && _cachedWarnFishData == fishData
         && _cachedWarnAutoHook == autoHook
         && nowUtc - _cachedWarningsAt < CacheTtl)
        {
            return _cachedWarnings;
        }

        _cachedWarnings = BuildWarnings(items);
        _cachedWarningItems = items;
        _cachedWarningCount = items.Count;
        _cachedWarnUseNav = useNav;
        _cachedWarnFishData = fishData;
        _cachedWarnAutoHook = autoHook;
        _cachedWarningsAt = nowUtc;
        return _cachedWarnings;
    }

    private static List<Warning> BuildWarnings(IReadOnlyList<IGatherable> items)
    {
        var list = new List<Warning>();
        var cfg = GatherBuddy.Config.AutoGatherConfig;

        if (!cfg.UseNavigation)
        {
            list.Add(new Warning("Navigation plugins are turned off, so your character will not move automatically.", false));
        }
        else if (!Navigation.Enabled)
        {
            list.Add(new Warning("The selected navigation plugin is not loaded — character will not path automatically.", false));
        }

        var hasFish = false;
        var baitShown = new HashSet<uint>();
        foreach (var item in items)
        {
            if (item is not Fish fish || fish.IsSpearFish)
            {
                continue;
            }

            hasFish = true;
            var bait = fish.InitialBait;
            if (bait.Id != 0 && baitShown.Add(bait.Id))
            {
                list.Add(new Warning($"Fish needs bait: {bait.Name}", false));
            }
        }

        if (hasFish && !cfg.FishDataCollection)
        {
            list.Add(new Warning("Fishing data collection is off — Auto-Gather will abort on fish.", true));
        }

        if (hasFish && !AutoHook.Enabled)
        {
            list.Add(new Warning("AutoHook is not available — required for fish on the list.", true));
        }

        return list;
    }

    public void DrawQuickSettingsButton()
    {
        var size = new Vector2(M3Widgets.IconButtonSize, 0);
        ImGui.SameLine(Math.Max(ImGui.GetCursorPosX(), ImGui.GetContentRegionMax().X - size.X));

        if (M3Widgets.IconButton("##vgQuickBtn", FontAwesomeIcon.Cog, "Quick settings"))
        {
            ImGui.OpenPopup("##vgQuickPopup");
        }

        DrawQuickSettingsPopup();
    }

    private void DrawQuickSettingsPopup()
    {
        if (!ImGui.BeginPopup("##vgQuickPopup"))
        {
            return;
        }

        var cfg = GatherBuddy.Config.AutoGatherConfig;

        if (AllaganTools.Enabled)
        {
            var countRetainer = cfg.CheckRetainers;
            if (M3Widgets.LabeledCheckbox("Check Retainers##vgCountRetainer", ref countRetainer, tooltip: "Count retainer stock toward completion. Requires Allagan Tools."))
            {
                if (CraftingGatherBridge.IsGatherOnlySessionActive)
                {
                    CraftingGatherBridge.SetGatherOnlyCountRetainers(countRetainer);
                }
                else
                {
                    cfg.CheckRetainers = countRetainer;
                    GatherBuddy.Config.Save();
                    GatherBuddy.GatherListsManager?.SetActiveItems();
                }

                InvalidateCache();
            }
        }

        var useNavigation = cfg.UseNavigation;
        if (M3Widgets.LabeledCheckbox($"{Loc.T("Use navigation plugins to move")}##vgUseNav", ref useNavigation) && useNavigation != cfg.UseNavigation)
        {
            cfg.UseNavigation = useNavigation;
            GatherBuddy.Config.Save();
            InvalidateCache();
        }

        if (cfg.UseNavigation)
        {
            ImGui.Indent();

            var navigationPlugin = (int)cfg.NavigationPlugin;
            var navigationSegments = Loc.T(GatherBuddySettings.NavigationPluginSegments);
            ImGui.TextUnformatted(Loc.T("Navigation plugin"));
            var pickedPlugin = SettingRows.SegmentedButtons("##vgNav", navigationSegments, navigationPlugin, M3Widgets.SegmentedWidth(navigationSegments),
                [
                    Navigation.IsAvailable(NavigationPlugin.Auto),
                    Navigation.IsAvailable(NavigationPlugin.NavReborn),
                    Navigation.IsAvailable(NavigationPlugin.MappingTheRealm),
                    Navigation.IsAvailable(NavigationPlugin.VNavmesh),
                ]);
            if (pickedPlugin >= 0 && pickedPlugin != navigationPlugin)
            {
                cfg.NavigationPlugin = (NavigationPlugin)pickedPlugin;
                GatherBuddy.Config.Save();
                InvalidateCache();
            }

            ImGui.Unindent();
        }

        var highlight = cfg.HighlightNextNode;
        if (M3Widgets.LabeledCheckbox("Highlight next node##vgHlNode", ref highlight, tooltip: "Marks the next node on your list. Visual only.") && highlight != cfg.HighlightNextNode)
        {
            cfg.HighlightNextNode = highlight;
            GatherBuddy.Config.Save();
        }

        if (cfg.HighlightNextNode)
        {
            ImGui.Indent();

            var line = cfg.HighlightDrawLine;
            if (M3Widgets.LabeledCheckbox("Line to node##vgHlLine", ref line, tooltip: "Draw a line from your character to the node.") && line != cfg.HighlightDrawLine)
            {
                cfg.HighlightDrawLine = line;
                GatherBuddy.Config.Save();
            }

            ImGui.Unindent();
        }

        var homeDone = cfg.GoHomeWhenDone;
        var homeIdle = cfg.GoHomeWhenIdle;
        if (M3Widgets.LabeledCheckbox("Home when done##vgHomeDone", ref homeDone) && homeDone != cfg.GoHomeWhenDone)
        {
            cfg.GoHomeWhenDone = homeDone;
            GatherBuddy.Config.Save();
        }

        ImGui.SameLine();
        if (M3Widgets.LabeledCheckbox("Home when idle##vgHomeIdle", ref homeIdle) && homeIdle != cfg.GoHomeWhenIdle)
        {
            cfg.GoHomeWhenIdle = homeIdle;
            GatherBuddy.Config.Save();
        }

        var tpNext = cfg.TeleportToNextNode;
        var tpNextTooltip = cfg.TeleportBetweenZones
            ? "Teleport to the next timed node or fish and wait at the aetheryte."
            : Loc.F("Turn on '{0}' to change this.", Loc.T("Teleport between zones"));
        if (M3Widgets.LabeledCheckbox("Teleport to next timed##vgTpNext", ref tpNext, cfg.TeleportBetweenZones, tooltip: tpNextTooltip) && tpNext != cfg.TeleportToNextNode)
        {
            cfg.TeleportToNextNode = tpNext;
            GatherBuddy.Config.Save();
        }

        ImGui.EndPopup();
    }

    private void SyncAndEnableGatherOnly()
    {
        if (_editor == null)
        {
            GatherBuddy.AutoGather?.Enabled = true;

            return;
        }

        try
        {
            var materials = new Dictionary<uint, int>(_editor.GetCachedMaterials());
            if (materials.Count == 0)
            {
                materials = _editor.PlanningList.ListMaterials();
            }

            if (materials.Count == 0)
            {
                GatherBuddy.Log.Warning("[VulcanGatherPanel] No materials to sync.");
                return;
            }

            var name = $"{_editor.PlanningList.Name}...VulcanGather";
            CraftingGatherBridge.CreateAndEnableGatherListOnly(name, materials, GatherBuddy.Config.AutoGatherConfig.CheckRetainers);
        }
        catch (Exception ex)
        {
            GatherBuddy.Log.Error($"[VulcanGatherPanel] Sync failed: {ex.Message}");
        }
    }

    private void DisableGatherOnly()
    {
        CraftingGatherBridge.DisableGatherOnly();

        _editor = null;
    }

    public void DrawDetailedItemTable(AutoGatherList list, IReadOnlyList<int> visibleItemIndices, string filterText, bool isFiltering = false,
        IReadOnlyList<IGatherable>? changeItemCandidates = null)
    {
        var showRetainer = AllaganTools.Enabled;
        var usesRetainer = list.UsesRetainerInventory && GatherBuddy.Config.AutoGatherConfig.CheckRetainers;
        var sortByUptime = GatherBuddy.Config.SortGatherWindowByUptime;
        var sortMode = GatherBuddy.Config.AutoGatherConfig.AutoGatherListSort;
        var territoryId = Dalamud.ClientState.TerritoryType;
        var nowUtc = DateTime.UtcNow;

        var prepared = _cachedGroups;
        if (prepared == null
         || !ReferenceEquals(_cachedList, list)
         || _cachedListCount != list.Items.Count
         || !string.Equals(_cachedFilter, filterText, StringComparison.Ordinal)
         || _cachedShowRetainer != showRetainer
         || _cachedUsesRetainer != usesRetainer
         || _cachedSortByUptime != sortByUptime
         || _cachedSortMode != sortMode
         || _cachedTerritoryId != territoryId
         || nowUtc - _cachedGroupsAt >= CacheTtl)
        {
            var now = GatherBuddy.Time.ServerTime;
            var data = new List<(IGatherable Item, ILocation Location, TimeInterval Uptime, uint Quantity, int ListIndex, bool Enabled, ILocation? PreferredLocation)>(visibleItemIndices.Count);

            foreach (var idx in visibleItemIndices)
            {
                var item = list.Items[idx];
                var prefLoc = list.PreferredLocations.GetValueOrDefault(item);
                var (bestLoc, bestTime) = GatherBuddy.UptimeManager.BestLocation(item);
                var loc = prefLoc ?? GatherableSources.PredictLocation(item) ?? bestLoc;
                var uptime = loc == bestLoc
                    ? bestTime
                    : GatherableSources.Uptime(item, loc, now);
                var quantity = list.Quantities.TryGetValue(item, out var q) ? q : 1u;
                var enabled = list.EnabledItems[item];

                data.Add((item, loc, uptime, quantity, idx, enabled, prefLoc));
            }

            prepared = GatherRouteTable.BuildEditableAutoGatherGroups(data, showRetainer, usesRetainer, sortByUptime, sortMode);
            _cachedGroups = prepared;
            _cachedList = list;
            _cachedListCount = list.Items.Count;
            _cachedFilter = filterText;
            _cachedShowRetainer = showRetainer;
            _cachedUsesRetainer = usesRetainer;
            _cachedSortByUptime = sortByUptime;
            _cachedSortMode = sortMode;
            _cachedTerritoryId = territoryId;
            _cachedGroupsAt = nowUtc;
        }

        var activeItemId = GatherBuddy.AutoGather?.Enabled == true
            ? GatherBuddy.AutoGather.CurrentGatherItem?.ItemId
            : null;

        var width = ImGui.GetContentRegionAvail().X;
        var height = MathF.Max(220f * M3.Scale, ImGui.GetContentRegionAvail().Y);
        var s = M3.Scheme;
        var accent = s.Success;

        ImGui.BeginGroup();
        var min = ImGui.GetCursorScreenPos();
        var max = min + new Vector2(width, height);
        var drawList = ImGui.GetWindowDrawList();
        M3Card.Paint(drawList, min, max, accent, M3CardStyle.Filled, false);

        var innerWidth = MathF.Max(1f, width - M3Card.ContentInset - M3Card.RightInset);
        var x = min.X + M3Card.ContentInset;
        var y = min.Y + M3Card.TopPadding;

        const string title = "Gather";
        float titleHeight;
        using (ImRaii.PushFont(M3.TitleMedium))
        {
            titleHeight = ImGui.CalcTextSize(title).Y;
        }

        var iconSize = M3Draw.MeasureIcon(FontAwesomeIcon.Leaf);
        M3Draw.Icon(drawList, FontAwesomeIcon.Leaf, new Vector2(x, y + (titleHeight - iconSize.Y) * 0.5f), accent);
        var titleX = x + iconSize.X + 8f * M3.Scale;

        using (ImRaii.PushFont(M3.TitleMedium))
        {
            drawList.AddText(new Vector2(titleX, y), M3.TextU32(s.OnSurface), title);
        }

        y += titleHeight + M3.Space2;

        var callbacks = new GatherRouteTable.ListEditCallbacks
        {
            AllowReorder = sortMode == AutoGatherConfig.AutoGatherListSortMode.Default,
            IsFiltering = isFiltering,
            List = list,
            OnToggleEnabled = (item, enabled) =>
            {
                GatherBuddy.GatherListsManager?.ChangeEnabled(list, item, enabled);
                InvalidateCache();
            },
            OnChangeQuantity = (item, qty) =>
            {
                GatherBuddy.GatherListsManager?.ChangeQuantity(list, item, qty);
                InvalidateCache();
            },
            OnChangePreferredLocation = (item, loc) =>
            {
                GatherBuddy.GatherListsManager?.ChangePreferredLocation(list, item, loc);
                InvalidateCache();
            },
            OnDelete = listIndex =>
            {
                _deleteListObj = list;
                _deleteItemIdx = listIndex;
                InvalidateCache();
            },
            OnMoveItem = (srcList, fromIdx, toIdx) =>
            {
                _moveListObj = srcList;
                _moveFromIdx = fromIdx;
                _moveToIdx = toIdx;
                InvalidateCache();
            },
            ChangeItemCandidates = changeItemCandidates,
            OnChangeItem = changeItemCandidates == null
                ? null
                : (listIndex, newItem) =>
                {
                    GatherBuddy.GatherListsManager?.ChangeItem(list, newItem, listIndex);
                    InvalidateCache();
                },
        };

        ImGui.SetCursorScreenPos(new Vector2(x, y));
        if (ImGui.BeginChild("##vg_card_list", new Vector2(innerWidth, MathF.Max(1f, max.Y - M3.Space2 - y)), false))
        {
            GatherRouteTable.DrawPreparedAutoGatherGroups(prepared, showRetainer, activeItemId, OnRowActivate,
                row => OnRowRightClick(list, row), callbacks);
        }

        ImGui.EndChild();

        ImGui.SetCursorScreenPos(min);
        ImGui.Dummy(new Vector2(width, height));
        ImGui.EndGroup();

        MoveItem();
        DeleteItem();
    }

    private static void OnRowActivate(GatherRouteTable.RouteRow row)
    {
        var item = row.GatherableRef;
        var exec = GatherBuddy.PluginExecutor;
        if (item == null || exec == null)
        {
            return;
        }

        if (exec.LastItem != item)
        {
            exec.GatherItem(item);
        }
        else if (row.Kind == GatherRouteTable.RowKind.Fish)
        {
            exec.GatherFishByName("next");
        }
        else
        {
            exec.GatherItemByName("next");
        }
    }

    private void OnRowRightClick(AutoGatherList list, GatherRouteTable.RouteRow row)
    {
        var item = row.GatherableRef;
        if (item == null)
        {
            return;
        }

        if (Dalamud.Keys[VirtualKey.MENU])
        {
            GatherBuddy.GatherListsManager?.ChangeEnabled(list, item, false);
            InvalidateCache();
        }
        else if (Functions.CheckModifier(GatherBuddy.Config.GatherWindowDeleteModifier, false))
        {
            if (row.ListIndex >= 0)
            {
                _deleteListObj = list;
                _deleteItemIdx = row.ListIndex;
            }
        }
        else if (GatherRouteTable.CanChangeItem(row))
        {
            GatherRouteTable.RequestChangeItem(row);
        }
        else
        {
            Interface.CreateGatherWindowContextMenu(item, true);
        }
    }

    private void MoveItem()
    {
        if (_moveFromIdx < 0 || _moveToIdx < 0)
        {
            return;
        }

        if (_moveListObj != null && GatherBuddy.GatherListsManager != null)
        {
            GatherBuddy.GatherListsManager.MoveItem(_moveListObj, _moveFromIdx, _moveToIdx);
            _moveListObj = null;
            InvalidateCache();
        }

        _moveFromIdx = -1;
        _moveToIdx = -1;
    }

    private void DeleteItem()
    {
        if (_deleteItemIdx < 0)
        {
            return;
        }

        if (_deleteListObj != null && GatherBuddy.GatherListsManager != null)
        {
            GatherBuddy.GatherListsManager.RemoveItem(_deleteListObj, _deleteItemIdx);
            _deleteListObj = null;
            InvalidateCache();
        }

        _deleteItemIdx = -1;
    }
}
