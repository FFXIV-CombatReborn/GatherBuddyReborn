using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Textures;
using GatherBuddy.AutoGather;
using GatherBuddy.AutoGather.Extensions;
using GatherBuddy.AutoGather.Lists;
using GatherBuddy.Classes;
using GatherBuddy.Config;
using GatherBuddy.Crafting;
using GatherBuddy.Interfaces;
using GatherBuddy.RebornUI;
using GatherBuddy.Structs;
using GatherBuddy.Time;
using Lumina.Excel.Sheets;
using RebornMaterial;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using static GatherBuddy.Utility.CollectionExtensions;
using ClassicGatherWindow = GatherBuddy.GatherHelper.GatherWindow;
using GbrAetheryte = GatherBuddy.Classes.Aetheryte;
using ImRaii = Dalamud.Interface.Utility.Raii.ImRaii;

namespace GatherBuddy.Gui;

public static class GatherRouteTable
{
    private static readonly Vector4 AccentGather = new(0.45f, 1.00f, 0.45f, 1f);
    private static readonly Vector4 YellowRetainer = new(0.95f, 0.85f, 0.30f, 1f);
    private static readonly Vector4 SatisfiedGreen = new(0.35f, 0.85f, 0.40f, 1f);
    private static readonly Vector4 UptimeActive = new(0.40f, 0.90f, 0.45f, 1f);

    internal enum RowKind
    {
        Gather,
        Fish,
    }

    public const string DragDropPayloadLabel = "AutoGatherListItem";

    internal static (AutoGatherList List, IGatherable Item, int ItemIdx)? ActiveDragDropItem { get; set; }

    internal sealed class ListEditCallbacks
    {
        public bool AllowReorder { get; init; }
        public bool IsFiltering { get; init; }
        public AutoGatherList? List { get; init; }
        public required Action<IGatherable, bool> OnToggleEnabled { get; init; }
        public required Action<IGatherable, uint> OnChangeQuantity { get; init; }
        public required Action<IGatherable, ILocation?> OnChangePreferredLocation { get; init; }
        public required Action<int> OnDelete { get; init; }
        public Action<AutoGatherList, int, int>? OnMoveItem { get; init; }
        public IReadOnlyList<IGatherable>? ChangeItemCandidates { get; init; }
        public Action<int, IGatherable>? OnChangeItem { get; init; }
    }

    private const string ChangeItemPopupId = "##route_change_item";
    private static int _changeItemListIndex = -1;
    private static string _changeItemName = string.Empty;
    private static bool _changeItemOpenRequested;
    private static string _changeItemFilter = string.Empty;
    private static string? _changeItemAppliedFilter;
    private static IReadOnlyList<IGatherable>? _changeItemFilteredSource;
    private static readonly List<IGatherable> ChangeItemFiltered = [];

    internal static bool CanChangeItem(RouteRow row)
        => row.ListIndex >= 0 && _gatherEditCallbacks is { OnChangeItem: not null, ChangeItemCandidates: not null };

    internal static void RequestChangeItem(RouteRow row)
    {
        if (!CanChangeItem(row))
        {
            return;
        }

        _changeItemListIndex = row.ListIndex;
        _changeItemName = row.Name;
        _changeItemFilter = string.Empty;
        _changeItemAppliedFilter = null;
        _changeItemOpenRequested = true;
    }

    private static void DrawChangeItemPopup()
    {
        var callbacks = _gatherEditCallbacks;
        if (callbacks?.OnChangeItem == null || callbacks.ChangeItemCandidates == null)
        {
            return;
        }

        if (_changeItemOpenRequested)
        {
            _changeItemOpenRequested = false;
            ImGui.OpenPopup(ChangeItemPopupId);
        }

        var scale = M3.Scale;
        var width = 320f * scale;
        ImGui.SetNextWindowPos(ImGui.GetMousePos(), ImGuiCond.Appearing);
        ImGui.SetNextWindowSizeConstraints(new Vector2(width, 0f), new Vector2(width, 440f * scale));
        using var menu = M3Menu.Begin(ChangeItemPopupId);
        if (!menu.IsOpen)
        {
            return;
        }

        M3Text.Draw($"Replace {_changeItemName}", M3TextStyle.Muted);
        if (ImGui.IsWindowAppearing())
        {
            ImGui.SetKeyboardFocusHere();
        }

        M3Widgets.SearchField("##change_item_search", "Search items", ref _changeItemFilter, ImGui.GetContentRegionAvail().X);
        UpdateChangeItemFilter(callbacks.ChangeItemCandidates);
        ImGui.Dummy(new Vector2(0f, M3.Space1));
        if (ChangeItemFiltered.Count == 0)
        {
            M3Text.Draw("No items match.", M3TextStyle.Muted);
            return;
        }

        var rowHeight = M3Widgets.MenuItemHeight;
        var listHeight = MathF.Min(ChangeItemFiltered.Count * rowHeight, 360f * scale);
        using var list = ImRaii.Child("##change_item_results", new Vector2(0f, listHeight), false);
        if (!list)
        {
            return;
        }

        var clipper = ImGui.ImGuiListClipper();
        clipper.Begin(ChangeItemFiltered.Count, rowHeight);
        while (clipper.Step())
        {
            for (var i = clipper.DisplayStart; i < clipper.DisplayEnd; i++)
            {
                var candidate = ChangeItemFiltered[i];
                if (M3Widgets.MenuItem($"##change_item_{candidate.ItemId}_{i}", candidate.Name[GatherBuddy.Language], false,
                        texture: M3ActionIcon.GameIcon(candidate.ItemData.Icon)))
                {
                    callbacks.OnChangeItem(_changeItemListIndex, candidate);
                    _changeItemListIndex = -1;
                    ImGui.CloseCurrentPopup();
                }
            }
        }

        clipper.End();
        clipper.Destroy();
    }

    private static void UpdateChangeItemFilter(IReadOnlyList<IGatherable> candidates)
    {
        if (ReferenceEquals(_changeItemFilteredSource, candidates) && _changeItemAppliedFilter == _changeItemFilter)
        {
            return;
        }

        _changeItemFilteredSource = candidates;
        _changeItemAppliedFilter = _changeItemFilter;
        ChangeItemFiltered.Clear();
        var keywords = _changeItemFilter.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var candidate in candidates)
        {
            var name = candidate.Name[GatherBuddy.Language];
            var matches = true;
            foreach (var keyword in keywords)
            {
                if (!name.Contains(keyword, StringComparison.OrdinalIgnoreCase))
                {
                    matches = false;
                    break;
                }
            }

            if (matches)
            {
                ChangeItemFiltered.Add(candidate);
            }
        }
    }

    internal readonly record struct RouteRow(
        uint ItemId,
        string Name,
        ushort IconId,
        int Have,
        int Retainer,
        int Needed,
        int Effective,
        bool Satisfied,
        RowKind Kind,
        ILocation? Location,
        GbrAetheryte? Aetheryte,
        uint TerritoryId,
        string ZoneLabel,
        TimeInterval Uptime,
        Bait Bait,
        bool HasTarget = true,
        IGatherable? GatherableRef = null,
        int ListIndex = -1,
        bool IsEnabled = true,
        ILocation? PreferredLocation = null);

    internal readonly record struct ZoneGroup(uint TerritoryId, string ZoneLabel, RowKind Kind, List<RouteRow> Rows, int MaxNeeded);

    internal sealed class PreparedRouteGroups(
        List<ZoneGroup> upcomingGroups,
        List<ZoneGroup> incompleteGroups,
        List<ZoneGroup> completeGroups,
        int totalRowCount,
        List<RouteRow>? flatRows = null,
        int flatMaxNeeded = 0)
    {
        public readonly List<ZoneGroup> UpcomingGroups = upcomingGroups;
        public readonly List<ZoneGroup> IncompleteGroups = incompleteGroups;
        public readonly List<ZoneGroup> CompleteGroups = completeGroups;
        public readonly int TotalRowCount = totalRowCount;
        public readonly List<RouteRow>? FlatRows = flatRows;
        public readonly int FlatMaxNeeded = flatMaxNeeded;
    }

    internal static void DrawGatherList(
        IReadOnlyList<(IGatherable Item, ILocation Location, TimeInterval Uptime, uint Quantity)> data,
        bool showRetainer,
        bool countRetainers,
        bool sortByUptime,
        uint? activeItemId,
        Action<RouteRow> onActivate,
        Action<RouteRow> onRightClick)
    {
        if (data.Count == 0)
        {
            ImGui.TextDisabled("Nothing active — enable a list or preset to see items here.");
            return;
        }

        var rows = BuildGatherRows(data, showRetainer, countRetainers);
        var prepared = BuildPreparedGroups(rows, sortByUptime, treatDisabledAsIncomplete: false);
        DrawPreparedGroupsInternal(prepared, showRetainer, activeItemId, onActivate, onRightClick, null);
    }

    internal static PreparedRouteGroups BuildEditableAutoGatherGroups(
        IReadOnlyList<(IGatherable Item, ILocation Location, TimeInterval Uptime, uint Quantity, int ListIndex, bool Enabled, ILocation? PreferredLocation)> data,
        bool showRetainer,
        bool countRetainers,
        bool sortByUptime,
        AutoGatherConfig.AutoGatherListSortMode sortMode = AutoGatherConfig.AutoGatherListSortMode.Default)
    {
        if (data.Count == 0)
        {
            return new PreparedRouteGroups([], [], [], 0);
        }

        var rows = BuildEditableGatherRows(data, showRetainer, countRetainers);
        switch (sortMode)
        {
            case AutoGatherConfig.AutoGatherListSortMode.Region:
            return BuildPreparedGroups(rows, sortByUptime, treatDisabledAsIncomplete: true);
            case AutoGatherConfig.AutoGatherListSortMode.Uptime:
            rows.StableSort(static (x, y) =>
            {
                var c = x.Uptime.Compare(y.Uptime);
                return c != 0 ? c : StringComparer.OrdinalIgnoreCase.Compare(x.Name, y.Name);
            });
            return new PreparedRouteGroups([], [], [], rows.Count, rows, ComputeMaxNeeded(rows));
            default:
            return new PreparedRouteGroups([], [], [], rows.Count, rows, ComputeMaxNeeded(rows));
        }
    }

    internal static void DrawPreparedAutoGatherGroups(
        PreparedRouteGroups prepared,
        bool showRetainer,
        uint? activeItemId,
        Action<RouteRow> onActivate,
        Action<RouteRow> onRightClick,
        ListEditCallbacks editCallbacks)
    {
        if (prepared.TotalRowCount == 0)
        {
            ImGui.TextDisabled("No items match — add an item above or clear the search.");
            return;
        }

        DrawPreparedGroupsInternal(prepared, showRetainer, activeItemId, onActivate, onRightClick, editCallbacks);
    }

    private static PreparedRouteGroups BuildPreparedGroups(List<RouteRow> rows, bool sortByUptime, bool treatDisabledAsIncomplete)
    {
        var incomplete = Partition(rows, satisfied: false, treatDisabledAsIncomplete);
        var complete = Partition(rows, satisfied: true, treatDisabledAsIncomplete);

        var (streamX, streamY, plane) = GetPlayerAetherStream();

        List<RouteRow> timedIncomplete;
        List<RouteRow> restIncomplete;
        if (sortByUptime)
        {
            timedIncomplete = [];
            restIncomplete = [];
            foreach (var row in incomplete)
            {
                if (row.Uptime != TimeInterval.Always)
                {
                    timedIncomplete.Add(row);
                }
                else
                {
                    restIncomplete.Add(row);
                }
            }
        }
        else
        {
            timedIncomplete = [];
            restIncomplete = incomplete;
        }

        var upcomingGroups = BuildZoneGroups(timedIncomplete, streamX, streamY, plane, sortByUptime: true);
        var incompleteGroups = BuildZoneGroups(restIncomplete, streamX, streamY, plane, sortByUptime);
        var completeGroups = BuildZoneGroups(complete, streamX, streamY, plane, sortByUptime);

        return new PreparedRouteGroups(upcomingGroups, incompleteGroups, completeGroups, rows.Count);
    }

    private static void DrawPreparedGroupsInternal(
        PreparedRouteGroups prepared,
        bool showRetainer,
        uint? activeItemId,
        Action<RouteRow> onActivate,
        Action<RouteRow> onRightClick,
        ListEditCallbacks? editCallbacks)
    {
        _gatherOnActivate = onActivate;
        _gatherOnRightClick = onRightClick;
        _gatherActiveItemId = activeItemId;
        _gatherEditCallbacks = editCallbacks;

        try
        {
            using (VulcanUiStyle.PushTheme())
            {
                if (ImGui.BeginChild("##gather_route_scroll", ImGui.GetContentRegionAvail(), false, ImGuiWindowFlags.HorizontalScrollbar))
                {
                    var availWidth = ImGui.GetContentRegionAvail().X;
                    var clipMinY = ImGui.GetWindowPos().Y;
                    var clipMaxY = clipMinY + ImGui.GetWindowHeight();

                    if (prepared.FlatRows != null)
                    {
                        DrawRowsTable("##route_tbl_flat", prepared.FlatRows, prepared.FlatMaxNeeded, showRetainer, clipMinY, clipMaxY);
                    }
                    else
                    {
                        if (prepared.UpcomingGroups.Count > 0)
                        {
                            ImGui.TextColored(M3.TextColor(UptimeActive), "Upcoming");
                            DrawZoneGroupsResponsive(prepared.UpcomingGroups, "upcoming", defaultOpen: true, showRetainer, availWidth, clipMinY, clipMaxY);
                            ImGui.Spacing();
                        }

                        DrawZoneGroupsResponsive(prepared.IncompleteGroups, "incomplete", defaultOpen: true, showRetainer, availWidth, clipMinY, clipMaxY);
                        if (prepared.CompleteGroups.Count > 0)
                        {
                            ImGui.Spacing();
                            ImGui.TextColored(M3.TextColor(SatisfiedGreen), "Completed");
                            DrawZoneGroupsResponsive(prepared.CompleteGroups, "complete", defaultOpen: false, showRetainer, availWidth, clipMinY, clipMaxY);
                        }
                    }
                }

                ImGui.EndChild();
                DrawChangeItemPopup();
            }
        }
        finally
        {
            _gatherOnActivate = null;
            _gatherOnRightClick = null;
            _gatherActiveItemId = null;
            _gatherEditCallbacks = null;
        }
    }

    private static volatile Dictionary<uint, int> _gatherRetainerTotals = [];
    private static uint[] _gatherRetainerIds = [];
    private static DateTime _gatherRetainerRefreshedAt = DateTime.MinValue;
    private static int _gatherRetainerQueryInFlight;
    private const double GatherRetainerRefreshSeconds = 2.0;

    private static Dictionary<uint, int> GetGatherRetainerTotals(IEnumerable<uint> itemIds)
    {
        if (!RetainerItemQuery.IsReady)
        {
            return [];
        }

        var idSet = new HashSet<uint>();
        foreach (var id in itemIds)
        {
            if (id > 0)
            {
                idSet.Add(id);
            }
        }

        if (idSet.Count == 0)
        {
            return [];
        }

        var ids = new uint[idSet.Count];
        idSet.CopyTo(ids);
        Array.Sort(ids);

        var idsChanged = !_gatherRetainerIds.AsSpan().SequenceEqual(ids);
        var expired = (DateTime.UtcNow - _gatherRetainerRefreshedAt).TotalSeconds >= GatherRetainerRefreshSeconds;
        if ((idsChanged || expired) && Interlocked.CompareExchange(ref _gatherRetainerQueryInFlight, 1, 0) == 0)
        {
            _gatherRetainerIds = ids;
            _ = Task.Run(() =>
            {
                try
                {
                    var next = new Dictionary<uint, int>(ids.Length);
                    foreach (var id in ids)
                    {
                        if (GatherBuddy.VulcanGatherPanel == null)
                        {
                            return;
                        }

                        next[id] = RetainerItemQuery.GetTotalCount(id);
                    }

                    _gatherRetainerTotals = next;
                    _gatherRetainerRefreshedAt = DateTime.UtcNow;
                }
                finally
                {
                    Volatile.Write(ref _gatherRetainerQueryInFlight, 0);
                    GatherBuddy.VulcanGatherPanel?.InvalidateCache();
                }
            });
        }

        return _gatherRetainerTotals;
    }

    private static List<RouteRow> BuildGatherRows(
        IReadOnlyList<(IGatherable Item, ILocation Location, TimeInterval Uptime, uint Quantity)> data,
        bool showRetainer, bool countRetainers)
    {
        var result = new List<RouteRow>(data.Count);
        var retainerTotals = showRetainer
            ? GetGatherRetainerTotals(CollectItemIds(data))
            : [];

        foreach (var (item, loc, uptime, quantity) in data)
        {
            var itemId = item.ItemId;
            var have = item.GetInventoryCount();
            var ret = showRetainer ? retainerTotals.GetValueOrDefault(itemId) : 0;
            var hasTarget = quantity > 0;
            var countThis = countRetainers && (GatherBuddy.GatherListsManager?.UsesRetainerInventory(item) ?? true);
            var effective = countThis ? have + ret : have;
            var satisfied = hasTarget && effective >= quantity;

            var source = loc == null ? item : GatherableSources.Source(item, loc);
            var kind = source.Type == ObjectType.Fish ? RowKind.Fish : RowKind.Gather;

            var territoryId = loc?.Territory.Id ?? loc?.ClosestAetheryte?.Territory.Id ?? 0u;
            var zoneLabel = loc == null
                ? string.Empty
                : loc.ClosestAetheryte != null
                    ? $"{loc.Territory.Name} · {loc.ClosestAetheryte.Name}"
                    : loc.Territory.Name;

            var bait = Bait.Unknown;
            if (kind == RowKind.Fish && source is Fish fish && !fish.IsSpearFish)
            {
                bait = fish.InitialBait;
            }

            result.Add(new RouteRow(
                itemId, item.Name[GatherBuddy.Language], item.ItemData.Icon,
                have, ret, (int)quantity, effective, satisfied,
                kind, loc, loc?.ClosestAetheryte, territoryId, zoneLabel,
                uptime, bait,
                HasTarget: hasTarget, GatherableRef: item));
        }

        return result;
    }

    private static List<RouteRow> BuildEditableGatherRows(
        IReadOnlyList<(IGatherable Item, ILocation Location, TimeInterval Uptime, uint Quantity, int ListIndex, bool Enabled, ILocation? PreferredLocation)> data,
        bool showRetainer, bool countRetainers)
    {
        var result = new List<RouteRow>(data.Count);
        var ids = new List<uint>(data.Count);
        foreach (var d in data)
        {
            ids.Add(d.Item.ItemId);
        }

        var retainerTotals = showRetainer
            ? GetGatherRetainerTotals(ids)
            : [];

        foreach (var (item, loc, uptime, quantity, listIndex, enabled, preferredLocation) in data)
        {
            var itemId = item.ItemId;
            var have = item.GetInventoryCount();
            var ret = showRetainer ? retainerTotals.GetValueOrDefault(itemId) : 0;
            var hasTarget = quantity > 0;
            var countThis = countRetainers && (GatherBuddy.GatherListsManager?.UsesRetainerInventory(item) ?? true);
            var effective = countThis ? have + ret : have;
            var satisfied = hasTarget && effective >= quantity;

            var source = loc == null ? item : GatherableSources.Source(item, loc);
            var kind = source.Type == ObjectType.Fish ? RowKind.Fish : RowKind.Gather;

            var territoryId = loc?.Territory.Id ?? loc?.ClosestAetheryte?.Territory.Id ?? 0u;
            var zoneLabel = loc == null
                ? string.Empty
                : loc.ClosestAetheryte != null
                    ? $"{loc.Territory.Name} · {loc.ClosestAetheryte.Name}"
                    : loc.Territory.Name;

            var bait = Bait.Unknown;
            if (kind == RowKind.Fish && source is Fish fish && !fish.IsSpearFish)
            {
                bait = fish.InitialBait;
            }

            result.Add(new RouteRow(
                itemId, item.Name[GatherBuddy.Language], item.ItemData.Icon,
                have, ret, (int)quantity, effective, satisfied,
                kind, loc, loc?.ClosestAetheryte, territoryId, zoneLabel,
                uptime, bait,
                HasTarget: hasTarget, GatherableRef: item,
                ListIndex: listIndex, IsEnabled: enabled, PreferredLocation: preferredLocation));
        }

        return result;
    }

    private const float MinZoneColumnWidth = 380f;
    private const float MinEditZoneColumnWidth = 740f;
    private const int MaxZoneColumns = 3;

    private static void DrawZoneGroupsResponsive(List<ZoneGroup> groups, string sectionId, bool defaultOpen, bool showRetainer, float availWidth, float clipMinY, float clipMaxY)
    {
        if (groups.Count == 0)
        {
            return;
        }

        var minColWidth = VulcanUiScaling.Scaled(_gatherEditCallbacks != null ? MinEditZoneColumnWidth : MinZoneColumnWidth);
        var numColumns = Math.Clamp((int)(availWidth / minColWidth), 1, Math.Min(MaxZoneColumns, groups.Count));

        if (numColumns <= 1)
        {
            DrawZonePanels(groups, sectionId, defaultOpen, showRetainer, clipMinY, clipMaxY);
            return;
        }

        var buckets = new List<ZoneGroup>[numColumns];
        var weights = new int[numColumns];
        for (var i = 0; i < numColumns; i++)
        {
            buckets[i] = [];
        }

        foreach (var group in groups)
        {
            var target = 0;
            for (var i = 1; i < numColumns; i++)
            {
                if (weights[i] < weights[target])
                {
                    target = i;
                }
            }

            buckets[target].Add(group);
            weights[target] += group.Rows.Count + 3; // +3 ~= header/spacing overhead per zone
        }

        if (!ImGui.BeginTable($"##route_cols_{sectionId}", numColumns, ImGuiTableFlags.None))
        {
            return;
        }

        for (var i = 0; i < numColumns; i++)
        {
            ImGui.TableSetupColumn($"##route_col_{i}", ImGuiTableColumnFlags.WidthStretch);
        }

        ImGui.TableNextRow();
        for (var i = 0; i < numColumns; i++)
        {
            ImGui.TableSetColumnIndex(i);
            DrawZonePanels(buckets[i], sectionId, defaultOpen, showRetainer, clipMinY, clipMaxY);
        }

        ImGui.EndTable();
    }

    private static int ComputeMaxNeeded(List<RouteRow> rows)
    {
        var max = 0;
        foreach (var row in rows)
        {
            if (row.HasTarget && row.Needed > max)
            {
                max = row.Needed;
            }
        }

        return max;
    }

    private static List<ZoneGroup> BuildZoneGroups(List<RouteRow> rows, ushort streamX, ushort streamY, ushort plane, bool sortByUptime = true)
    {
        var buckets = GroupRows(rows);
        foreach (var b in buckets)
        {
            var keyed = new List<(RouteRow Row, long Travel)>(b.Rows.Count);
            foreach (var row in b.Rows)
            {
                keyed.Add((row, TravelSortKey(row, streamX, streamY, plane)));
            }

            keyed.StableSort((x, y) =>
            {
                int c;
                if (sortByUptime)
                {
                    c = x.Row.Uptime.Compare(y.Row.Uptime);
                    if (c != 0)
                    {
                        return c;
                    }
                }

                c = x.Travel.CompareTo(y.Travel);
                if (c != 0)
                {
                    return c;
                }

                return StringComparer.OrdinalIgnoreCase.Compare(x.Row.Name, y.Row.Name);
            });

            b.FirstTravelKey = keyed[0].Travel;
            b.FirstKind = keyed[0].Row.Kind;
            b.Rows.Clear();
            foreach (var k in keyed)
            {
                b.Rows.Add(k.Row);
            }
        }

        buckets.StableSort((x, y) =>
        {
            var c = (x.TerritoryId == 0 ? 1 : 0).CompareTo(y.TerritoryId == 0 ? 1 : 0);
            if (c != 0)
            {
                return c;
            }

            if (sortByUptime)
            {
                c = x.Rows[0].Uptime.Compare(y.Rows[0].Uptime);
                if (c != 0)
                {
                    return c;
                }
            }

            c = x.FirstTravelKey.CompareTo(y.FirstTravelKey);
            if (c != 0)
            {
                return c;
            }

            return StringComparer.OrdinalIgnoreCase.Compare(x.ZoneLabel, y.ZoneLabel);
        });

        var result = new List<ZoneGroup>(buckets.Count);
        foreach (var b in buckets)
        {
            result.Add(new ZoneGroup(b.TerritoryId, b.ZoneLabel, b.FirstKind, b.Rows, ComputeMaxNeeded(b.Rows)));
        }

        return result;
    }

    private sealed class ZoneBucket(uint territoryId, string zoneLabel)
    {
        public readonly uint TerritoryId = territoryId;
        public readonly string ZoneLabel = zoneLabel;
        public readonly List<RouteRow> Rows = [];
        public long FirstTravelKey;
        public RowKind FirstKind;
    }

    // Groups by (territory, zone label) keeping first-occurrence order.
    private static List<ZoneBucket> GroupRows(List<RouteRow> rows)
    {
        var buckets = new List<ZoneBucket>();
        var lookup = new Dictionary<(uint, string), ZoneBucket>();
        foreach (var row in rows)
        {
            var key = (row.TerritoryId, row.ZoneLabel);
            if (!lookup.TryGetValue(key, out var bucket))
            {
                bucket = new ZoneBucket(row.TerritoryId, row.ZoneLabel);
                lookup[key] = bucket;
                buckets.Add(bucket);
            }

            bucket.Rows.Add(row);
        }

        return buckets;
    }

    private static List<RouteRow> Partition(List<RouteRow> rows, bool satisfied, bool treatDisabledAsIncomplete = false)
    {
        var result = new List<RouteRow>();
        foreach (var row in rows)
        {
            var isSatisfied = row.Satisfied && !(treatDisabledAsIncomplete && !row.IsEnabled);
            if (isSatisfied == satisfied)
            {
                result.Add(row);
            }
        }

        return result;
    }

    private static List<uint> CollectItemIds(IReadOnlyList<(IGatherable Item, ILocation Location, TimeInterval Uptime, uint Quantity)> data)
    {
        var ids = new List<uint>(data.Count);
        foreach (var d in data)
        {
            ids.Add(d.Item.ItemId);
        }

        return ids;
    }

    private static void DrawZonePanels(List<ZoneGroup> groups, string sectionId, bool defaultOpen, bool showRetainer, float clipMinY, float clipMaxY)
    {
        foreach (var group in groups)
        {
            var title = string.IsNullOrEmpty(group.ZoneLabel)
                ? "Unknown zone"
                : group.ZoneLabel;

            using var node = M3Tree.Node($"##route_zone_{group.TerritoryId}_{group.Kind}_{sectionId}_{title}", title,
                icon: FontAwesomeIcon.MapMarkerAlt, color: AccentGather, defaultOpen: defaultOpen);
            if (!node.Open)
            {
                continue;
            }

            DrawRowsTable($"##route_tbl_{group.TerritoryId}_{group.Kind}_{sectionId}_{title}", group.Rows, group.MaxNeeded, showRetainer, clipMinY, clipMaxY);
            ImGui.Spacing();
        }
    }

    private static void DrawRowsTable(string tableId, List<RouteRow> rows, int maxNeeded, bool showRetainer, float clipMinY, float clipMaxY)
    {
        var editing = _gatherEditCallbacks != null;
        var reorder = editing && _gatherEditCallbacks!.AllowReorder;
        var iconColW = VulcanUiScaling.Scaled(28f);
        var lineH = ImGui.GetTextLineHeight();
        var rowHeight = editing ? M3Widgets.NumberFieldHeight : lineH;
        var pad = 12f * M3.Scale;

        float playIconW;
        using (ImRaii.PushFont(UiBuilder.IconFont))
        {
            playIconW = ImGui.CalcTextSize(FontAwesomeIcon.Play.ToIconString()).X + 4f;
        }

        var onColW = MathF.Max(iconColW, ImGui.CalcTextSize("On").X + pad);
        var materialW = ImGui.CalcTextSize("Material").X + pad;
        var haveW = MathF.Max(ImGui.CalcTextSize("Have").X + pad, ImGui.CalcTextSize("9999").X + pad);
        var retW = MathF.Max(ImGui.CalcTextSize("Ret").X + pad, ImGui.CalcTextSize("9999").X + pad);
        var barW = MathF.Max(ImGui.CalcTextSize("%").X + pad, ImGui.CalcTextSize("100%").X + 14f * M3.Scale);
        var uptimeW = MathF.Max(ImGui.CalcTextSize("Uptime").X + pad, ImGui.CalcTextSize("Always").X + pad);
        var locW = MathF.Max(ImGui.CalcTextSize("Location").X + pad, Interface.LocationInputWidth);
        var now = GatherBuddy.Time.ServerTime;

        foreach (var row in rows)
        {
            var iconCount = GetRowSourceIcons(row).Count;
            if (row.Kind == RowKind.Fish && row.Bait.Id != 0)
            {
                iconCount++;
            }

            var iconsW = iconCount > 0 ? 4f + iconCount * (lineH + 2f) : 0f;
            var nameW = 4f + lineH + 6f + playIconW + ImGui.CalcTextSize(row.Name).X + iconsW + pad;
            if (nameW > materialW)
            {
                materialW = nameW;
            }

            if (row.Have > 9999)
            {
                haveW = MathF.Max(haveW, ImGui.CalcTextSize(row.Have.ToString()).X + pad);
            }

            if (showRetainer && row.Retainer > 9999)
            {
                retW = MathF.Max(retW, ImGui.CalcTextSize(row.Retainer.ToString()).X + pad);
            }

            if (row.Uptime != TimeInterval.Invalid && row.Uptime != TimeInterval.Never && row.Uptime != TimeInterval.Always)
            {
                row.Uptime.ToTimeString(now, shortString: true, out var timeStr);
                uptimeW = MathF.Max(uptimeW, ImGui.CalcTextSize(timeStr).X + pad);
            }

            if (editing && row.GatherableRef is { } item && GatherableSources.Locations(item) is { Count: > 0 } itemLocations)
            {
                var locLabel = row.PreferredLocation?.Name
                    ?? (itemLocations.Count == 1 ? itemLocations[0].Name : "No preferred location");
                locW = MathF.Max(locW, ImGui.CalcTextSize(locLabel).X + 38f * M3.Scale);
            }
        }

        var needW = MathF.Max(ImGui.CalcTextSize("Need").X + pad, ImGui.CalcTextSize("9999").X + pad);
        if (editing)
        {
            needW = MathF.Max(MathF.Ceiling(ImGui.CalcTextSize("Need").X + pad), M3Widgets.NumberFieldWidth(true));
            if (maxNeeded > 0)
            {
                needW = MathF.Max(needW, M3Widgets.NumberFieldWidth(maxNeeded.ToString(CultureInfo.InvariantCulture), true));
            }

            needW = MathF.Ceiling(Ui.ActiveNumberFieldWidth(ref _activeQuantityInputId, needW, true));
        }

        const string colTableKey = "AutoGatherRoute";
        var colOn = editing && TableColumnVisibility.IsVisible(colTableKey, "On");
        var colHave = TableColumnVisibility.IsVisible(colTableKey, "Have");
        var colRet = showRetainer && TableColumnVisibility.IsVisible(colTableKey, "Ret");
        var colNeed = TableColumnVisibility.IsVisible(colTableKey, "Need");
        var colPct = TableColumnVisibility.IsVisible(colTableKey, "%");
        var colUptime = TableColumnVisibility.IsVisible(colTableKey, "Uptime");
        var colLoc = editing && TableColumnVisibility.IsVisible(colTableKey, "Location");
        var colVis = new RouteColumnVis(colOn, colHave, colRet, colNeed, colPct, colUptime, colLoc);

        var tableFlags = ImGuiTableFlags.BordersInnerH
                       | ImGuiTableFlags.RowBg
                       | ImGuiTableFlags.SizingFixedFit
                       | ImGuiTableFlags.PadOuterX
                       | ImGuiTableFlags.NoSavedSettings;

        var colCount = 1
                     + (reorder ? 1 : 0)
                     + (editing ? 1 : 0)
                     + (colOn ? 1 : 0)
                     + (colHave ? 1 : 0)
                     + (colRet ? 1 : 0)
                     + (colNeed ? 1 : 0)
                     + (colPct ? 1 : 0)
                     + (colUptime ? 1 : 0)
                     + (colLoc ? 1 : 0);
        var tableMinX = ImGui.GetCursorScreenPos().X;
        var tableMaxX = tableMinX + ImGui.GetContentRegionAvail().X;
        // Same table look as the Materials window (M3 header/row styling).
        using var tableColors = M3Table.PushStyle();
        if (!ImGui.BeginTable(tableId, colCount, tableFlags))
        {
            return;
        }

        if (reorder)
        {
            ImGui.TableSetupColumn("##drag", ImGuiTableColumnFlags.WidthFixed, iconColW);
        }

        if (editing)
        {
            ImGui.TableSetupColumn("##del", ImGuiTableColumnFlags.WidthFixed, iconColW);
        }

        if (colOn)
        {
            ImGui.TableSetupColumn("On", ImGuiTableColumnFlags.WidthFixed, onColW);
        }

        ImGui.TableSetupColumn("Material", ImGuiTableColumnFlags.WidthFixed, materialW);
        if (colHave)
        {
            ImGui.TableSetupColumn("Have", ImGuiTableColumnFlags.WidthFixed, haveW);
        }

        if (colRet)
        {
            ImGui.TableSetupColumn("Ret", ImGuiTableColumnFlags.WidthFixed, retW);
        }

        if (colNeed)
        {
            ImGui.TableSetupColumn("Need", ImGuiTableColumnFlags.WidthFixed, needW);
        }

        if (colPct)
        {
            ImGui.TableSetupColumn("%", ImGuiTableColumnFlags.WidthFixed, barW);
        }

        if (colUptime)
        {
            ImGui.TableSetupColumn("Uptime", ImGuiTableColumnFlags.WidthFixed, uptimeW);
        }

        if (colLoc)
        {
            ImGui.TableSetupColumn("Location", ImGuiTableColumnFlags.WidthFixed, locW);
        }

        var headerMinY = ImGui.GetCursorScreenPos().Y;
        ImGui.TableHeadersRow();
        var headerMaxY = MathF.Max(ImGui.GetCursorScreenPos().Y, headerMinY + ImGui.GetFrameHeight());
        TableColumnVisibility.CheckHeaderRightClick(tableMinX, tableMaxX, headerMinY, headerMaxY);

        if (editing)
        {
            for (var i = 0; i < rows.Count; i++)
            {
                var rowY = ImGui.GetCursorScreenPos().Y;
                if (rowY + rowHeight + 32f < clipMinY || rowY - 32f > clipMaxY)
                {
                    ImGui.TableNextRow(ImGuiTableRowFlags.None, rowHeight);
                    continue;
                }

                DrawRow(rows[i], lineH, rowHeight, needW, locW, colVis, true, reorder);
            }
        }
        else
        {
            var clipper = ImGui.ImGuiListClipper();
            clipper.Begin(rows.Count);
            while (clipper.Step())
            {
                for (var i = clipper.DisplayStart; i < clipper.DisplayEnd; i++)
                {
                    DrawRow(rows[i], lineH, rowHeight, needW, locW, colVis, false, false);
                }
            }
            clipper.End();
            clipper.Destroy();
        }

        var menuCols = new List<(string Key, string Label)>(7);
        if (editing)
        {
            menuCols.Add(("On", "On"));
        }

        menuCols.Add(("Have", "Have"));
        if (showRetainer)
        {
            menuCols.Add(("Ret", "Ret"));
        }

        menuCols.Add(("Need", "Need"));
        menuCols.Add(("%", "%"));
        menuCols.Add(("Uptime", "Uptime"));
        if (editing)
        {
            menuCols.Add(("Location", "Location"));
        }

        TableColumnVisibility.DrawPopup(colTableKey, System.Runtime.InteropServices.CollectionsMarshal.AsSpan(menuCols));

        ImGui.EndTable();
    }

    private readonly record struct RouteColumnVis(bool On, bool Have, bool Ret, bool Need, bool Pct, bool Uptime, bool Location);

    private static void DrawRow(RouteRow row, float lineH, float rowHeight, float needW, float locW, RouteColumnVis vis, bool editing, bool reorder)
    {
        using var rowId = ImRaii.PushId(row.ListIndex >= 0 ? row.ListIndex : (int)row.ItemId);
        ImGui.TableNextRow();

        var isActiveNow = _gatherActiveItemId.HasValue && row.ItemId == _gatherActiveItemId.Value;

        Vector4 rowColor;
        if (isActiveNow)
        {
            rowColor = new Vector4(0.30f, 0.80f, 0.35f, 0.45f);
        }
        else if (editing && !row.IsEnabled)
        {
            rowColor = new Vector4(0.20f, 0.20f, 0.20f, 0.20f);
        }
        else if (row.HasTarget)
        {
            rowColor = row.Satisfied
                ? new Vector4(0.15f, 0.50f, 0.15f, 0.25f)
                : new Vector4(0.50f, 0.15f, 0.15f, 0.25f);
        }
        else
        {
            var isUp = row.Uptime == TimeInterval.Always || row.Uptime.InRange(GatherBuddy.Time.ServerTime);
            rowColor = isUp
                ? new Vector4(0.15f, 0.35f, 0.50f, 0.20f)
                : new Vector4(0.35f, 0.35f, 0.15f, 0.15f);
        }
        ImGui.TableSetBgColor(ImGuiTableBgTarget.RowBg1, ImGui.ColorConvertFloat4ToU32(rowColor));

        if (reorder)
        {
            ImGui.TableNextColumn();
            DrawReorderHandle(row, rowHeight);
        }

        if (editing)
        {
            ImGui.TableNextColumn();
            Ui.CenterInRow(rowHeight, ImGui.GetFrameHeight());
            if (M3Widgets.IconButton("##del", FontAwesomeIcon.Trash, "Remove this item from the list", diameter: ImGui.GetFrameHeight())
             && row.ListIndex >= 0)
            {
                _gatherEditCallbacks?.OnDelete(row.ListIndex);
            }
        }

        if (vis.On)
        {
            ImGui.TableNextColumn();
            Ui.CenterInRow(rowHeight, M3Widgets.CheckboxHitSize().Y);
            var enabled = row.IsEnabled;
            if (M3Widgets.Checkbox("##en", ref enabled) && row.GatherableRef != null)
            {
                _gatherEditCallbacks?.OnToggleEnabled(row.GatherableRef, enabled);
            }
        }

        ImGui.TableNextColumn();
        if (editing)
        {
            Ui.CenterInRow(rowHeight, lineH);
        }

        ImGui.Dummy(new Vector2(4f, 0f));
        ImGui.SameLine(0, 0);
        var icon = Icons.DefaultStorage.TextureProvider.GetFromGameIcon(new GameIconLookup(row.IconId));
        if (icon.TryGetWrap(out var wrap, out _))
        {
            RebornUI.Ui.GameIcon(wrap, new Vector2(lineH, lineH));
        }
        else
        {
            ImGui.Dummy(new Vector2(lineH, lineH));
        }

        ImGui.SameLine(0, 6);
        var nameColor = isActiveNow ? new Vector4(0.65f, 1f, 0.65f, 1f) : row.HasTarget && row.Satisfied ? SatisfiedGreen : Vector4.One;
        if (isActiveNow)
        {
            using (ImRaii.PushFont(UiBuilder.IconFont))
            {
                ImGui.TextColored(M3.TextColor(nameColor), FontAwesomeIcon.Play.ToIconString());
            }

            ImGui.SameLine(0, 4);
        }
        var displayName = row.Name;
        var nameColorU32 = isActiveNow
            ? ImGui.ColorConvertFloat4ToU32(nameColor)
            : editing && !row.IsEnabled
                ? ImGui.GetColorU32(ImGuiCol.TextDisabled)
                : (row.HasTarget && row.Satisfied) || row.GatherableRef == null
                    ? ImGui.ColorConvertFloat4ToU32(nameColor)
                    : ItemNameColor(row.Uptime);
        ImGui.PushStyleColor(ImGuiCol.Text, nameColorU32);
        if (ImGui.Selectable($"{displayName}##route_name_{row.ItemId}_{row.Kind}", false, ImGuiSelectableFlags.AllowItemOverlap))
        {
            OnRowClicked(row);
        }

        ImGui.PopStyleColor();

        if (ImGui.IsItemHovered())
        {
            ImGui.SetTooltip(CanChangeItem(row)
                ? "Left-click to gather / fish (Executor path).\nRight-click to change this item."
                : "Click to gather / fish (Executor path).");
        }

        if (row.GatherableRef != null && ImGui.IsItemClicked(ImGuiMouseButton.Right))
        {
            _gatherOnRightClick?.Invoke(row);
        }

        ImGui.SameLine(0, 4);
        var sourceIcons = GetRowSourceIcons(row);
        var icons = sourceIcons;

        if (row.Kind == RowKind.Fish && row.Bait.Id != 0)
        {
            var withBait = new List<CraftingRowIcons.RowIcon>(sourceIcons)
            {
                new(row.Bait.Icon, $"Bait: {row.Bait.Name}"),
            };
            icons = withBait;
        }

        if (icons.Count > 0)
        {
            CraftingRowIcons.DrawIconsRightAligned(icons, lineH, 2f);
        }

        if (vis.Have)
        {
            ImGui.TableNextColumn();
            if (editing)
            {
                Ui.CenterInRow(rowHeight, lineH);
            }

            CenterNum(row.Have, Vector4.One);
        }

        if (vis.Ret)
        {
            ImGui.TableNextColumn();
            if (editing)
            {
                Ui.CenterInRow(rowHeight, lineH);
            }

            if (row.Retainer > 0)
            {
                CenterNum(row.Retainer, YellowRetainer);
            }
            else
            {
                CenterDash();
            }
        }

        if (vis.Need)
        {
            ImGui.TableNextColumn();
            if (editing && row.HasTarget && row.GatherableRef != null)
            {
                var qty = row.Needed;
                var prevActiveId = ImGuiP.GetActiveID();
                if (M3Widgets.NumberField("##quantity", ref qty, needW, 1, 1, int.MaxValue))
                {
                    _gatherEditCallbacks?.OnChangeQuantity(row.GatherableRef, (uint)Math.Max(1, qty));
                }

                Ui.TrackActiveInput(ref _activeQuantityInputId, prevActiveId);
            }
            else if (row.HasTarget)
            {
                if (editing)
                {
                    Ui.CenterInRow(rowHeight, lineH);
                }

                CenterNum(row.Needed, Vector4.One);
            }
            else
            {
                if (editing)
                {
                    Ui.CenterInRow(rowHeight, lineH);
                }

                CenterDash();
            }
        }

        if (vis.Pct)
        {
            ImGui.TableNextColumn();
            if (editing)
            {
                Ui.CenterInRow(rowHeight, lineH);
            }

            if (row.HasTarget)
            {
                DrawProgress(row, lineH);
            }
            else
            {
                CenterDash();
            }
        }

        if (vis.Uptime)
        {
            ImGui.TableNextColumn();
            if (editing)
            {
                Ui.CenterInRow(rowHeight, lineH);
            }

            DrawInfoCell(row);
        }

        if (vis.Location)
        {
            ImGui.TableNextColumn();
            Ui.CenterInRow(rowHeight, M3Widgets.ComboHeight);
            DrawLocationCell(row, locW);
        }
    }

    private static void DrawReorderHandle(RouteRow row, float rowHeight)
    {
        var callbacks = _gatherEditCallbacks;
        var filtering = callbacks?.IsFiltering == true;
        var size = new Vector2(M3Draw.MeasureIcon(FontAwesomeIcon.GripVertical).X + M3.Space2, rowHeight);
        var min = ImGui.GetCursorScreenPos();
        ImGui.InvisibleButton("##handle", size);
        var hovered = ImGui.IsItemHovered();
        M3Draw.IconCentered(ImGui.GetWindowDrawList(), FontAwesomeIcon.GripVertical, min, min + size,
            filtering ? M3Text.ColorOf(M3TextStyle.Faint) : hovered ? M3.Scheme.OnSurface : M3.Scheme.OnSurfaceVariant);
        if (filtering)
        {
            M3Tooltip.Hovered("Clear the search to reorder items.");
            return;
        }

        if (hovered)
        {
            ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeNs);
        }

        if (callbacks?.List == null || row.GatherableRef == null || row.ListIndex < 0)
        {
            return;
        }

        using (var source = ImRaii.DragDropSource())
        {
            if (source.Success)
            {
                ActiveDragDropItem = (callbacks.List, row.GatherableRef, row.ListIndex);
                ImGui.SetDragDropPayload(DragDropPayloadLabel, []);
                ImGui.TextUnformatted(row.Name);
            }
        }

        using var target = ImRaii.DragDropTarget();
        var dragDropData = ActiveDragDropItem;
        if (target.Success && !ImGui.AcceptDragDropPayload(DragDropPayloadLabel).IsNull && dragDropData is { } data)
        {
            callbacks.OnMoveItem?.Invoke(data.List, data.ItemIdx, row.ListIndex);
            ActiveDragDropItem = null;
        }
    }

    private static IReadOnlyList<CraftingRowIcons.RowIcon> GetRowSourceIcons(RouteRow row)
        => row.Location is { } location
            ? CraftingRowIcons.GetMaterialIcons(row.ItemId, false, location.GatheringType)
            : CraftingRowIcons.GetMaterialIcons(row.ItemId, false);

    private static void DrawLocationCell(RouteRow row, float locW)
    {
        var item = row.GatherableRef;
        if (item == null)
        {
            CenterDash();
            return;
        }

        if (Interface.DrawLocationInput(GatherableSources.Locations(item), row.PreferredLocation, out var newLoc, locW))
        {
            _gatherEditCallbacks?.OnChangePreferredLocation(item, newLoc);
        }
    }

    private static void DrawProgress(RouteRow row, float lineH)
    {
        var ratio = row.Needed > 0 ? (float)row.Effective / row.Needed : 1f;
        var progress = Math.Clamp(ratio, 0f, 1f);
        RebornMaterial.M3Table.Progress(progress, $"{progress * 100f:F0}%",
            row.Satisfied ? RebornMaterial.M3.Scheme.Success : RebornMaterial.M3.Scheme.Error, lineH);
    }

    private static void CenterCursorForText(string text)
    {
        var off = (ImGui.GetContentRegionAvail().X - ImGui.CalcTextSize(text).X) * 0.5f;
        if (off > 0f)
        {
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + off);
        }
    }

    private static uint TimerColor(bool active, bool dependsOnPredator)
        => (active, dependsOnPredator) switch
        {
            (true, true) => ColorId.DependentAvailableFish.Value(),
            (true, false) => ColorId.AvailableItem.Value(),
            (false, true) => ColorId.DependentUpcomingFish.Value(),
            (false, false) => ColorId.UpcomingItem.Value(),
        };

    private static uint ItemNameColor(TimeInterval time)
        => (time == TimeInterval.Always ? ColorId.GatherWindowText
            : time.Start > GatherBuddy.Time.ServerTime ? ColorId.GatherWindowUpcoming
                                                         : ColorId.GatherWindowAvailable).Value();

    private static bool HasPredatorTimerIssue(IGatherable? item)
        => item != null && ClassicGatherWindow.HasPredatorTimerIssue(item);

    private static void DrawTimerText(string text, uint color)
    {
        ImGui.PushStyleColor(ImGuiCol.Text, Ui.TextColor(color));
        ImGui.Text(text);
        ImGui.PopStyleColor();
    }

    private static void DrawInfoCell(RouteRow row)
    {
        var uptime = row.Uptime;
        if (uptime == TimeInterval.Invalid || uptime == TimeInterval.Never)
        {
            CenterCursorForText("—");
            ImGui.TextDisabled("—");
            return;
        }

        if (uptime == TimeInterval.Always)
        {
            CenterCursorForText("Always");
            DrawTimerText("Always", TimerColor(true, false));
            return;
        }

        var now = GatherBuddy.Time.ServerTime;
        var active = uptime.ToTimeString(now, shortString: true, out var timeString);
        CenterCursorForText(timeString);
        DrawTimerText(timeString, TimerColor(active, HasPredatorTimerIssue(row.GatherableRef)));
        if (ImGui.IsItemHovered())
        {
            var startEt = uptime.Start.ConvertToEorzea();
            var endEt = uptime.End.ConvertToEorzea();
            var startStr = $"{startEt.CurrentEorzeaHour():D2}:{startEt.CurrentEorzeaMinute():D2} ET";
            var endStr = $"{endEt.CurrentEorzeaHour():D2}:{endEt.CurrentEorzeaMinute():D2} ET";
            var dur = uptime.DurationString(shortString: false);
            ImGui.SetTooltip($"{startStr} – {endStr}\n{dur}");
        }
    }

    private static Action<RouteRow>? _gatherOnActivate;
    private static Action<RouteRow>? _gatherOnRightClick;
    private static ListEditCallbacks? _gatherEditCallbacks;
    private static uint _activeQuantityInputId;

    private static uint? _gatherActiveItemId;

    private static void OnRowClicked(RouteRow row)
    {
        if (row.GatherableRef != null)
        {
            _gatherOnActivate?.Invoke(row);
        }
    }

    private static void CenterNum(int value, Vector4 color)
    {
        var text = value > 9999 ? "9999" : value.ToString();
        var off = (ImGui.GetContentRegionAvail().X - ImGui.CalcTextSize(text).X) * 0.5f;
        if (off > 0f)
        {
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + off);
        }

        ImGui.TextColored(M3.TextColor(color), text);
        if (value > 9999 && ImGui.IsItemHovered())
        {
            ImGui.SetTooltip(value.ToString());
        }
    }

    private static void CenterDash()
    {
        var off = (ImGui.GetContentRegionAvail().X - ImGui.CalcTextSize("-").X) * 0.5f;
        if (off > 0f)
        {
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + off);
        }

        ImGui.TextDisabled("-");
    }

    private static long TravelSortKey(RouteRow row, ushort streamX, ushort streamY, ushort plane)
        => TravelSortKey(row.Aetheryte ?? row.Location?.ClosestAetheryte, row.TerritoryId, streamX, streamY, plane);

    internal static long TravelSortKey(GbrAetheryte? ae, uint territoryId, ushort streamX, ushort streamY, ushort plane)
    {
        if (ae == null && territoryId != 0
            && GatherBuddy.GameData.Territories.TryGetValue(territoryId, out var territory)
            && territory.Aetherytes.Count > 0)
        {
            var bestDistance = long.MaxValue;
            foreach (var a in territory.Aetherytes)
            {
                var dist = (long)a.AetherDistance(streamX, streamY, plane);
                if (dist < bestDistance)
                {
                    bestDistance = dist;
                    ae = a;
                }
            }
        }

        if (ae == null)
        {
            return long.MaxValue - 1;
        }

        return ae.AetherDistance(streamX, streamY, plane);
    }

    internal static (ushort X, ushort Y, ushort Plane) GetPlayerAetherStream()
    {
        try
        {
            var territoryId = Dalamud.ClientState.TerritoryType;
            var sheet = Dalamud.GameData.GetExcelSheet<TerritoryTypeTelepo>();
            var row = sheet?.GetRowOrDefault(territoryId);
            if (row == null)
            {
                return (0, 0, 0);
            }

            return (row.Value.X, row.Value.Y, (ushort)row.Value.Relay.RowId);
        }
        catch
        {
            return (0, 0, 0);
        }
    }
}
