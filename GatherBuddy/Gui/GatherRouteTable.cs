using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Textures;
using GatherBuddy.AutoGather.Extensions;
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

    internal sealed class ListEditCallbacks
    {
        public required Action<IGatherable, bool> OnToggleEnabled { get; init; }
        public required Action<IGatherable, uint> OnChangeQuantity { get; init; }
        public required Action<IGatherable, ILocation?> OnChangePreferredLocation { get; init; }
        public required Action<int> OnDelete { get; init; }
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
        bool groupByRegion = true)
    {
        if (data.Count == 0)
        {
            return new PreparedRouteGroups([], [], [], 0);
        }

        var rows = BuildEditableGatherRows(data, showRetainer, countRetainers);
        if (!groupByRegion)
        {
            return new PreparedRouteGroups([], [], [], rows.Count, rows, ComputeMaxNeeded(rows));
        }

        return BuildPreparedGroups(rows, sortByUptime, treatDisabledAsIncomplete: true);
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
                            ImGui.TextColored(UptimeActive, "Upcoming");
                            DrawZoneGroupsResponsive(prepared.UpcomingGroups, "upcoming", defaultOpen: true, showRetainer, availWidth, clipMinY, clipMaxY);
                            ImGui.Spacing();
                        }

                        DrawZoneGroupsResponsive(prepared.IncompleteGroups, "incomplete", defaultOpen: true, showRetainer, availWidth, clipMinY, clipMaxY);
                        if (prepared.CompleteGroups.Count > 0)
                        {
                            ImGui.Spacing();
                            ImGui.TextColored(SatisfiedGreen, "Completed");
                            DrawZoneGroupsResponsive(prepared.CompleteGroups, "complete", defaultOpen: false, showRetainer, availWidth, clipMinY, clipMaxY);
                        }
                    }
                }

                ImGui.EndChild();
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

            var kind = item.Type == ObjectType.Fish ? RowKind.Fish : RowKind.Gather;

            var territoryId = loc?.Territory.Id ?? loc?.ClosestAetheryte?.Territory.Id ?? 0u;
            var zoneLabel = loc == null
                ? string.Empty
                : loc.ClosestAetheryte != null
                    ? $"{loc.Territory.Name} · {loc.ClosestAetheryte.Name}"
                    : loc.Territory.Name;

            var bait = Bait.Unknown;
            if (kind == RowKind.Fish && item is Fish fish && !fish.IsSpearFish)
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

            var kind = item.Type == ObjectType.Fish ? RowKind.Fish : RowKind.Gather;

            var territoryId = loc?.Territory.Id ?? loc?.ClosestAetheryte?.Territory.Id ?? 0u;
            var zoneLabel = loc == null
                ? string.Empty
                : loc.ClosestAetheryte != null
                    ? $"{loc.Territory.Name} · {loc.ClosestAetheryte.Name}"
                    : loc.Territory.Name;

            var bait = Bait.Unknown;
            if (kind == RowKind.Fish && item is Fish fish && !fish.IsSpearFish)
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
        if (!sortByUptime)
        {
            var plain = GroupRows(rows);
            var plainResult = new List<ZoneGroup>(plain.Count);
            foreach (var b in plain)
            {
                plainResult.Add(new ZoneGroup(b.TerritoryId, b.ZoneLabel, b.Rows[0].Kind, b.Rows, ComputeMaxNeeded(b.Rows)));
            }

            return plainResult;
        }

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
                var c = x.Row.Uptime.Compare(y.Row.Uptime);
                if (c != 0)
                {
                    return c;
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

            c = x.Rows[0].Uptime.Compare(y.Rows[0].Uptime);
            if (c != 0)
            {
                return c;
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

            ImGui.PushStyleColor(ImGuiCol.Text, AccentGather);
            var open = ImGui.CollapsingHeader(
                $"{title}##route_zone_{group.TerritoryId}_{group.Kind}_{sectionId}_{title}",
                defaultOpen ? ImGuiTreeNodeFlags.DefaultOpen : ImGuiTreeNodeFlags.None);
            ImGui.PopStyleColor();

            if (!open)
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
        var numW = VulcanUiScaling.Scaled(36f);
        var barW = VulcanUiScaling.Scaled(46f);
        var uptimeW = VulcanUiScaling.Scaled(88f);
        var iconColW = VulcanUiScaling.Scaled(28f);
        var locW = Interface.LocationInputWidth;
        var lineH = ImGui.GetTextLineHeight();
        var rowHeight = editing ? M3Widgets.NumberFieldHeight : lineH;

        var needW = numW;
        if (editing)
        {
            needW = MathF.Max(MathF.Ceiling(M3Text.Measure("Need", M3TextStyle.Label).X), M3Widgets.NumberFieldWidth(true));
            if (maxNeeded > 0)
            {
                needW = MathF.Max(needW, M3Widgets.NumberFieldWidth(maxNeeded.ToString(CultureInfo.InvariantCulture), true));
            }

            needW = MathF.Ceiling(Ui.ActiveNumberFieldWidth(ref _activeQuantityInputId, needW, true));
        }

        var tableFlags = ImGuiTableFlags.RowBg
                       | ImGuiTableFlags.SizingFixedFit
                       | ImGuiTableFlags.PadOuterX
                       | ImGuiTableFlags.NoSavedSettings;

        // Always 6 columns when Allagan Tools is on (showRetainer); 5 when off, +3 when editing.
        var colCount = (showRetainer ? 6 : 5) + (editing ? 3 : 0);
        // Same table look as the Materials window (M3 header/row styling).
        using var tableColors = M3Table.PushStyle();
        if (!ImGui.BeginTable(tableId, colCount, tableFlags))
        {
            return;
        }

        if (editing)
        {
            ImGui.TableSetupColumn("##del", ImGuiTableColumnFlags.WidthFixed, iconColW);
            ImGui.TableSetupColumn("On", ImGuiTableColumnFlags.WidthFixed, iconColW);
        }
        ImGui.TableSetupColumn("Material", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn("Have", ImGuiTableColumnFlags.WidthFixed, numW);
        if (showRetainer)
        {
            ImGui.TableSetupColumn("Ret", ImGuiTableColumnFlags.WidthFixed, numW);
        }

        ImGui.TableSetupColumn("Need", ImGuiTableColumnFlags.WidthFixed, needW);
        ImGui.TableSetupColumn("%", ImGuiTableColumnFlags.WidthFixed, barW);
        ImGui.TableSetupColumn("Info", ImGuiTableColumnFlags.WidthFixed, uptimeW);
        if (editing)
        {
            ImGui.TableSetupColumn("Location", ImGuiTableColumnFlags.WidthFixed, locW);
        }

        ImGui.TableNextRow(ImGuiTableRowFlags.Headers);
        if (editing)
        {
            ImGui.TableNextColumn();
            ImGui.TableNextColumn();
            M3Table.Header("On", "Enable or disable this item");
        }
        ImGui.TableNextColumn();
        M3Table.Header("Material", center: false);
        ImGui.TableNextColumn();
        M3Table.Header("Have", "In your inventory");
        if (showRetainer)
        {
            ImGui.TableNextColumn();
            M3Table.Header("Ret", "Retainer total (via Allagan Tools)");
        }

        ImGui.TableNextColumn();
        M3Table.Header("Need");
        ImGui.TableNextColumn();
        M3Table.Header("%", "How much of the need you already have");
        ImGui.TableNextColumn();
        M3Table.Header("Uptime");
        if (editing)
        {
            ImGui.TableNextColumn();
            M3Table.Header("Location", "Preferred location");
        }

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

                DrawRow(rows[i], lineH, rowHeight, needW, showRetainer, true);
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
                    DrawRow(rows[i], lineH, rowHeight, needW, showRetainer, false);
                }
            }
            clipper.End();
            clipper.Destroy();
        }

        ImGui.EndTable();
    }

    private static void DrawRow(RouteRow row, float lineH, float rowHeight, float needW, bool showRetainer, bool editing)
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

        if (editing)
        {
            ImGui.TableNextColumn();
            Ui.CenterInRow(rowHeight, ImGui.GetFrameHeight());
            if (M3Widgets.IconButton("##del", FontAwesomeIcon.Trash, "Remove this item from the list", diameter: ImGui.GetFrameHeight())
             && row.ListIndex >= 0)
            {
                _gatherEditCallbacks?.OnDelete(row.ListIndex);
            }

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
            ImGui.Image(wrap.Handle, new Vector2(lineH, lineH));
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
                ImGui.TextColored(nameColor, FontAwesomeIcon.Play.ToIconString());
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
            ImGui.SetTooltip("Click to gather / fish (Executor path).");
        }

        if (row.GatherableRef != null && ImGui.IsItemClicked(ImGuiMouseButton.Right))
        {
            _gatherOnRightClick?.Invoke(row);
        }

        ImGui.SameLine(0, 4);
        var sourceIcons = CraftingRowIcons.GetMaterialIcons(row.ItemId, isPrecraft: false);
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

        ImGui.TableNextColumn();
        if (editing)
        {
            Ui.CenterInRow(rowHeight, lineH);
        }

        CenterNum(row.Have, Vector4.One);

        if (showRetainer)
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

        ImGui.TableNextColumn();
        if (editing)
        {
            Ui.CenterInRow(rowHeight, lineH);
        }

        DrawInfoCell(row);

        if (editing)
        {
            ImGui.TableNextColumn();
            Ui.CenterInRow(rowHeight, M3Widgets.ComboHeight);
            DrawLocationCell(row);
        }
    }

    private static void DrawLocationCell(RouteRow row)
    {
        var item = row.GatherableRef;
        if (item == null)
        {
            CenterDash();
            return;
        }

        if (Interface.DrawLocationInput(item, row.PreferredLocation, out var newLoc))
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
        ImGui.PushStyleColor(ImGuiCol.Text, color);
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

        ImGui.TextColored(color, text);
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
    {
        var ae = row.Aetheryte;
        if (ae == null && row.Location?.ClosestAetheryte != null)
        {
            ae = row.Location.ClosestAetheryte;
        }

        if (ae == null && row.TerritoryId != 0
            && GatherBuddy.GameData.Territories.TryGetValue(row.TerritoryId, out var territory)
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

    private static (ushort X, ushort Y, ushort Plane) GetPlayerAetherStream()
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
