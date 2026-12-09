using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Keys;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;
using GatherBuddy.AutoGather;
using GatherBuddy.AutoGather.Extensions;
using GatherBuddy.AutoGather.Lists;
using GatherBuddy.Classes;
using GatherBuddy.Crafting;
using GatherBuddy.Interfaces;
using GatherBuddy.Plugin;
using GatherBuddy.Time;
using static GatherBuddy.Utility.CollectionExtensions;
using RebornMaterial;
using ImRaii = Dalamud.Interface.Utility.Raii.ImRaii;

namespace GatherBuddy.Gui;

public class VulcanGatherPanel : M3PanelWindow
{
    private static Vector4 AccentGather => M3.Scheme.Success;
    private static Vector4 HeaderDim    => M3.Scheme.OnSurface;
    private static Vector4 DimText      => M3.Scheme.OnSurfaceVariant;
    private static Vector4 WarnOrange   => M3.Scheme.Warning;
    private static Vector4 ErrRed       => M3.Scheme.Error;

    private CraftingListEditor? _editor;
    private float?              _requirementsHeight;
    private string              _searchFilter = string.Empty;

    private readonly List<(IGatherable Item, ILocation Location, TimeInterval Uptime, uint Quantity)> _data = new();

    private int             _deleteSet     = -1;
    private int             _deleteItemIdx = -1;
    private bool            _deleteAutoGather;
    private AutoGatherList? _deleteListObj;

    public VulcanGatherPanel()
        : base("Vulcan Gather###VulcanGatherPanel", "Vulcan Gather", VulcanUiScaling.Scaled(520f, 620f), new WindowSizeConstraints
        {
            MinimumSize = VulcanUiScaling.Scaled(420f, 320f),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue),
        })
    {
        RespectCloseHotkey = true;
    }

    protected override bool BodyScrolls
        => false;

    protected override (string Text, Vector4? Color) Status
    {
        get
        {
            var auto = GatherBuddy.AutoGather;
            if (auto?.Enabled != true)
                return ("Auto-Gather off", null);

            var current = auto.CurrentGatherItem;
            return (current != null ? $"{auto.AutoStatus} ({current.Name[GatherBuddy.Language]})" : auto.AutoStatus, null);
        }
    }

    public bool IsDetailedMode
        => GatherBuddy.Config.AutoGatherConfig.GatherUiMode == GatherUiMode.Detailed;

    public override void PreOpenCheck()
    {
        if (_drawnLastFrame && !IsOpen && GatherBuddy.Config.ShowGatherWindow)
        {
            GatherBuddy.Config.ShowGatherWindow = false;
            GatherBuddy.Config.Save();
        }

        _drawnLastFrame = false;
        IsOpen          = GatherBuddy.Config.ShowGatherWindow;
    }

    private bool _drawnLastFrame;

    protected override void PreDrawFold()
    {
        if (GatherBuddy.Config.LockGatherWindow)
            Flags |= ImGuiWindowFlags.NoMove;
        else
            Flags &= ~ImGuiWindowFlags.NoMove;

    }

    private static bool CheckHoldKey()
    {
        if (!GatherBuddy.Config.OnlyShowGatherWindowHoldingKey || GatherBuddy.Config.GatherWindowHoldKey == VirtualKey.NO_KEY)
            return false;

        return !Dalamud.Keys[GatherBuddy.Config.GatherWindowHoldKey];
    }

    private static bool CheckDuty()
        => GatherBuddy.Config.HideGatherWindowInDuty && Functions.BoundByDuty();

    private bool CheckAvailable()
    {
        _data.Clear();

        var quantities = new Dictionary<IGatherable, long>();
        if (GatherBuddy.GatherListsManager != null)
        {
            foreach (var (item, quantity) in GatherBuddy.GatherListsManager.ActiveItems)
            {
                quantities.TryGetValue(item, out var total);
                quantities[item] = total + quantity;
            }
        }

        if (GatherBuddy.GatherPresetsManager != null)
        {
            foreach (var item in GatherBuddy.GatherPresetsManager.ActiveItems)
                quantities.TryAdd(item, 0);
        }

        foreach (var (item, quantity) in quantities)
        {
            var (loc, time) = GatherBuddy.UptimeManager.BestLocation(item);
            _data.Add((item, loc, time, (uint)quantity));
        }

        if (GatherBuddy.Config.SortGatherWindowByUptime)
            _data.StableSort(static (x, y) => x.Uptime.Compare(y.Uptime));

        return _data.Count == 0
         || (GatherBuddy.Config.ShowGatherWindowOnlyAvailable && _data.TrueForAll(f => f.Uptime.Start > GatherBuddy.Time.ServerTime));
    }

    public override bool DrawConditions()
    {
        if (!IsDetailedMode)
            return false;

        return !(CheckHoldKey() || CheckDuty() || CheckAvailable()) && Dalamud.ClientState.IsLoggedIn;
    }

    public static void StartGatherFromEditor(CraftingListEditor editor)
    {
        if (GatherBuddy.VulcanGatherPanel == null)
            return;

        GatherBuddy.VulcanGatherPanel._editor = editor;
        GatherBuddy.VulcanGatherPanel.SyncAndEnableGatherOnly();
        GatherBuddy.Config.ShowGatherWindow = true;
        GatherBuddy.Config.Save();
    }

    public static void StopGatherFromEditor()
        => GatherBuddy.VulcanGatherPanel?.DisableGatherOnly();

    protected override void DrawContents()
    {
        _drawnLastFrame = true;
        using var theme = VulcanUiStyle.PushTheme();
        DrawHeader();
        ImGui.Spacing();
        DrawRequirementsStrip();
        M3Widgets.Divider(4f);
        DrawBody();
        DeleteItem();
    }

    private static string GetActiveListName()
    {
        var listCount = 0;
        var listName  = string.Empty;
        if (GatherBuddy.GatherListsManager != null)
        {
            foreach (var l in GatherBuddy.GatherListsManager.Lists)
            {
                if (!l.Enabled)
                    continue;

                if (listCount == 0)
                    listName = l.Name;
                listCount++;
            }
        }

        if (listCount == 1)
            return listName;
        if (listCount > 1)
            return $"{listCount} lists active";

        var presetCount = 0;
        var presetName  = string.Empty;
        if (GatherBuddy.GatherPresetsManager != null)
        {
            foreach (var p in GatherBuddy.GatherPresetsManager.Presets)
            {
                if (!p.Enabled)
                    continue;

                if (presetCount == 0)
                    presetName = p.Name;
                presetCount++;
            }
        }

        if (presetCount == 1)
            return presetName;
        if (presetCount > 1)
            return $"{presetCount} presets active";

        return "Auto-Gather";
    }

    private void DrawHeader()
    {
        using (ImRaii.PushFont(M3.TitleMedium))
            ImGui.TextColored(HeaderDim, GetActiveListName());

        DrawQuickSettingsButton();

        ImGui.Spacing();

        var auto = GatherBuddy.AutoGather;
        if (auto == null)
            return;

        var agOn      = auto.Enabled;
        var session   = CraftingGatherBridge.IsGatherOnlySessionActive;
        var gap       = M3.Space1;
        var available = ImGui.GetContentRegionAvail().X;
        var width     = session ? MathF.Floor((available - gap) * 0.5f) : available;

        if (M3Widgets.Button("##vgAgToggle", agOn ? "Pause Auto-Gather" : "Start Auto-Gather",
                agOn ? M3ButtonStyle.Tonal : M3ButtonStyle.Filled, agOn ? FontAwesomeIcon.Pause : FontAwesomeIcon.Play, width,
                tooltip: agOn ? "Pauses gathering. Your list stays as it is." : null))
        {
            if (agOn)
                auto.Enabled = false;
            else
                SyncAndEnableGatherOnly();
        }

        if (!session)
            return;

        ImGui.SameLine(0f, gap);
        if (M3Widgets.Button("##vgStopGather", "Stop & remove list", M3ButtonStyle.Danger, FontAwesomeIcon.Stop, width,
                tooltip: "Ends this Start Gather session and deletes its temporary list.\nLists you disabled for it are turned back on."))
            DisableGatherOnly();
    }

    private void DrawRequirementsStrip()
    {
        var warnings = BuildWarnings();
        if (warnings.Count == 0)
            return;

        var lineH      = ImGui.GetTextLineHeightWithSpacing();
        var fullHeight = lineH * (warnings.Count + 1.2f);
        var minHeight  = lineH * 2.2f;
        var defaultHeight = lineH * 5.2f;
        var height        = Math.Clamp(_requirementsHeight ?? defaultHeight, minHeight, Math.Max(fullHeight, minHeight));

        ImGui.PushStyleColor(ImGuiCol.ChildBg, M3.Alpha(M3.Scheme.WarningContainer, 0.55f));
        if (ImGui.BeginChild("##vg_reqs", new Vector2(-1, height), true))
        {
            ImGui.TextColored(WarnOrange, "Before you enable:");
            foreach (var w in warnings)
                ImGui.TextColored(w.IsError ? ErrRed : WarnOrange, $"  • {w.Text}");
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

    private List<Warning> BuildWarnings()
    {
        var list = new List<Warning>();
        var cfg  = GatherBuddy.Config.AutoGatherConfig;

        if (!cfg.UseNavigation)
            list.Add(new Warning("vnavmesh navigation is off — character will not path automatically.", false));

        var hasFish   = false;
        var baitShown = new HashSet<uint>();
        foreach (var (item, _, _, _) in _data)
        {
            if (item is not Fish fish || fish.IsSpearFish)
                continue;

            hasFish = true;
            var bait = fish.InitialBait;
            if (bait.Id != 0 && baitShown.Add(bait.Id))
                list.Add(new Warning($"Fish needs bait: {bait.Name}", false));
        }

        if (hasFish && !cfg.FishDataCollection)
            list.Add(new Warning("Fishing data collection is off — Auto-Gather will abort on fish.", true));

        if (hasFish && !AutoHook.Enabled)
            list.Add(new Warning("AutoHook is not available — required for fish on the list.", true));

        return list;
    }

    private void DrawQuickSettingsButton()
    {
        var size = new Vector2(M3Widgets.IconButtonSize, 0);
        ImGui.SameLine(Math.Max(ImGui.GetCursorPosX(), ImGui.GetContentRegionMax().X - size.X));

        if (M3Widgets.IconButton("##vgQuickBtn", FontAwesomeIcon.Cog, "Quick settings"))
            ImGui.OpenPopup("##vgQuickPopup");

        DrawQuickSettingsPopup();
    }

    private void DrawQuickSettingsPopup()
    {
        if (!ImGui.BeginPopup("##vgQuickPopup"))
            return;

        var cfg = GatherBuddy.Config.AutoGatherConfig;

        if (AllaganTools.Enabled)
        {
            var countRetainer = cfg.CheckRetainers;
            if (ImGui.Checkbox("Check Retainers##vgCountRetainer", ref countRetainer))
            {
                cfg.CheckRetainers = countRetainer;
                GatherBuddy.Config.Save();
                if (GatherBuddy.AutoGather?.Enabled == true)
                    CraftingGatherBridge.SetGatherOnlyCountRetainers(countRetainer);
            }

            if (ImGui.IsItemHovered())
            {
                ImGui.SetTooltip("Count retainer stock toward completion. Requires Allagan Tools.");
            }
        }

        var useNav = cfg.UseNavigation;
        if (ImGui.Checkbox("Use vnavmesh##vgNav", ref useNav) && useNav != cfg.UseNavigation)
        {
            cfg.UseNavigation = useNav;
            GatherBuddy.Config.Save();
        }

        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Let Auto-Gather move your character with vnavmesh.");

        var highlight = cfg.HighlightNextNode;
        if (ImGui.Checkbox("Highlight next node##vgHlNode", ref highlight) && highlight != cfg.HighlightNextNode)
        {
            cfg.HighlightNextNode = highlight;
            GatherBuddy.Config.Save();
        }

        if (ImGui.IsItemHovered())
        {
            ImGui.SetTooltip("Marks the next node on your list. Visual only.");
        }

        if (cfg.HighlightNextNode)
        {
            ImGui.Indent();

            var line = cfg.HighlightDrawLine;
            if (ImGui.Checkbox("Line to node##vgHlLine", ref line) && line != cfg.HighlightDrawLine)
            {
                cfg.HighlightDrawLine = line;
                GatherBuddy.Config.Save();
            }

            if (ImGui.IsItemHovered())
                ImGui.SetTooltip("Draw a line from your character to the node.");

            ImGui.Unindent();
        }

        var homeDone = cfg.GoHomeWhenDone;
        var homeIdle = cfg.GoHomeWhenIdle;
        if (ImGui.Checkbox("Home when done##vgHomeDone", ref homeDone) && homeDone != cfg.GoHomeWhenDone)
        {
            cfg.GoHomeWhenDone = homeDone;
            GatherBuddy.Config.Save();
        }

        ImGui.SameLine();
        if (ImGui.Checkbox("Home when idle##vgHomeIdle", ref homeIdle) && homeIdle != cfg.GoHomeWhenIdle)
        {
            cfg.GoHomeWhenIdle = homeIdle;
            GatherBuddy.Config.Save();
        }

        var tpNext = cfg.TeleportToNextNode;
        if (ImGui.Checkbox("Teleport to next timed##vgTpNext", ref tpNext) && tpNext != cfg.TeleportToNextNode)
        {
            cfg.TeleportToNextNode = tpNext;
            GatherBuddy.Config.Save();
        }

        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Teleport to the next timed node or fish and wait at the aetheryte.");

        ImGui.EndPopup();
    }

    private void SyncAndEnableGatherOnly()
    {
        if (_editor == null)
        {
            if (GatherBuddy.AutoGather != null)
                GatherBuddy.AutoGather.Enabled = true;

            return;
        }

        try
        {
            var materials = new Dictionary<uint, int>(_editor.GetCachedMaterials());
            if (materials.Count == 0)
                materials = _editor.PlanningList.ListMaterials();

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

    private void DrawBody()
    {
        var showRetainer = AllaganTools.Enabled;

        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint("##vgSearch", "Search items...", ref _searchFilter, 128);

        var filterKeywords = new List<string>();
        foreach (var raw in _searchFilter.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var k = raw.Trim();
            if (k.Length > 0)
                filterKeywords.Add(k);
        }

        var visible = new List<(IGatherable Item, ILocation Location, TimeInterval Uptime, uint Quantity)>();
        foreach (var d in _data)
        {
            var (item, _, uptime, quantity) = d;
            if (GatherBuddy.Config.ShowGatherWindowOnlyAvailable && uptime.Start > GatherBuddy.Time.ServerTime)
                continue;

            if (quantity > 0 && GatherBuddy.Config.HideGatherWindowCompletedItems && item.GetTotalCount(GatherBuddy.GatherListsManager?.UsesRetainerInventory(item) ?? true) >= quantity)
                continue;

            if (filterKeywords.Count > 0)
            {
                var name    = item.Name[GatherBuddy.Language].ToString();
                var matches = true;
                foreach (var k in filterKeywords)
                {
                    if (!name.Contains(k, StringComparison.OrdinalIgnoreCase))
                    {
                        matches = false;
                        break;
                    }
                }

                if (!matches)
                    continue;
            }

            visible.Add(d);
        }

        var activeItemId = GatherBuddy.AutoGather?.Enabled == true
            ? GatherBuddy.AutoGather.CurrentGatherItem?.ItemId
            : null;

        var width  = ImGui.GetContentRegionAvail().X;
        var height = MathF.Max(80f * M3.Scale, ImGui.GetContentRegionAvail().Y);
        var s      = M3.Scheme;
        var accent = s.Success;

        ImGui.BeginGroup();
        var min      = ImGui.GetCursorScreenPos();
        var max      = min + new Vector2(width, height);
        var drawList = ImGui.GetWindowDrawList();
        M3Card.Paint(drawList, min, max, accent, M3CardStyle.Filled, false);

        var innerWidth = MathF.Max(1f, width - M3Card.ContentInset - M3Card.RightInset);
        var x          = min.X + M3Card.ContentInset;
        var y          = min.Y + M3Card.TopPadding;

        const string title = "Gather";
        float titleHeight;
        using (ImRaii.PushFont(M3.TitleMedium))
            titleHeight = ImGui.CalcTextSize(title).Y;

        var iconSize = M3Draw.MeasureIcon(FontAwesomeIcon.Leaf);
        M3Draw.Icon(drawList, FontAwesomeIcon.Leaf, new Vector2(x, y + (titleHeight - iconSize.Y) * 0.5f), accent);
        var titleX = x + iconSize.X + 8f * M3.Scale;

        using (ImRaii.PushFont(M3.TitleMedium))
            drawList.AddText(new Vector2(titleX, y), M3.U32(s.OnSurface), title);

        y += titleHeight + M3.Space2;

        ImGui.SetCursorScreenPos(new Vector2(x, y));
        if (ImGui.BeginChild("##vg_card_list", new Vector2(innerWidth, MathF.Max(1f, max.Y - M3.Space2 - y)), false))
        {
            GatherRouteTable.DrawGatherList(visible, showRetainer, GatherBuddy.Config.AutoGatherConfig.CheckRetainers,
                GatherBuddy.Config.SortGatherWindowByUptime, activeItemId, OnRowActivate, OnRowRightClick);
        }

        ImGui.EndChild();

        ImGui.SetCursorScreenPos(min);
        ImGui.Dummy(new Vector2(width, height));
        ImGui.EndGroup();
    }

    private static void OnRowActivate(GatherRouteTable.RouteRow row)
    {
        var item = row.GatherableRef;
        var exec = GatherBuddy.PluginExecutor;
        if (item == null || exec == null)
            return;

        if (exec.LastItem != item)
            exec.GatherItem(item);
        else if (row.Kind == GatherRouteTable.RowKind.Fish)
            exec.GatherFishByName("next");
        else
            exec.GatherItemByName("next");
    }

    private void OnRowRightClick(GatherRouteTable.RouteRow row)
    {
        var item = row.GatherableRef;
        if (item == null)
            return;

        var quantity = (uint)row.Needed;

        if (Dalamud.Keys[VirtualKey.MENU])
        {
            if (quantity > 0 && GatherBuddy.GatherListsManager != null)
                foreach (var list in GatherBuddy.GatherListsManager.Lists)
                {
                    if (!list.Enabled)
                        continue;

                    var idx = list.Items.IndexOf(item);
                    if (idx < 0)
                        continue;

                    GatherBuddy.GatherListsManager.ChangeEnabled(list, item, false);
                    break;
                }
        }
        else if (Functions.CheckModifier(GatherBuddy.Config.GatherWindowDeleteModifier, false))
        {
            if (quantity > 0 && GatherBuddy.GatherListsManager != null)
                foreach (var list in GatherBuddy.GatherListsManager.Lists)
                {
                    if (!list.Enabled)
                        continue;

                    var idx = list.Items.IndexOf(item);
                    if (idx < 0)
                        continue;

                    _deleteListObj    = list;
                    _deleteItemIdx    = idx;
                    _deleteAutoGather = true;
                    break;
                }
            else if (GatherBuddy.GatherPresetsManager != null)
                for (var i = 0; i < GatherBuddy.GatherPresetsManager.Presets.Count; ++i)
                {
                    var preset = GatherBuddy.GatherPresetsManager.Presets[i];
                    if (!preset.Enabled)
                        continue;

                    var idx = preset.Items.IndexOf(item);
                    if (idx < 0)
                        continue;

                    _deleteSet        = i;
                    _deleteItemIdx    = idx;
                    _deleteAutoGather = false;
                    break;
                }
        }
        else
        {
            Interface.CreateGatherWindowContextMenu(item, true);
        }
    }

    private void DeleteItem()
    {
        if (_deleteItemIdx < 0)
            return;

        if (_deleteAutoGather && _deleteListObj != null && GatherBuddy.GatherListsManager != null)
        {
            GatherBuddy.GatherListsManager.RemoveItem(_deleteListObj, _deleteItemIdx);
            _deleteListObj = null;
        }
        else if (!_deleteAutoGather && _deleteSet >= 0 && GatherBuddy.GatherPresetsManager != null)
        {
            var preset = GatherBuddy.GatherPresetsManager.Presets[_deleteSet];
            GatherBuddy.GatherPresetsManager.RemoveItem(preset, _deleteItemIdx);
            _deleteSet = -1;
        }

        _deleteItemIdx = -1;
    }
}
