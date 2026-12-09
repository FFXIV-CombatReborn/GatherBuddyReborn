using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using MapType = FFXIVClientStructs.FFXIV.Client.UI.Agent.MapType;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using Dalamud.Interface;
using Dalamud.Interface.Textures;
using GatherBuddy.AutoGather.Extensions;
using GatherBuddy.Classes;
using GatherBuddy.Config;
using GatherBuddy.Crafting;
using GatherBuddy.Interfaces;
using GatherBuddy.Plugin;
using GatherBuddy.Structs;
using GatherBuddy.Time;
using static GatherBuddy.Utility.CollectionExtensions;
using GatherBuddy.Vulcan.Vendors;
using Lumina.Excel.Sheets;
using ClassicGatherWindow = GatherBuddy.GatherHelper.GatherWindow;
using GbrAetheryte = GatherBuddy.Classes.Aetheryte;
using ImRaii = Dalamud.Interface.Utility.Raii.ImRaii;

namespace GatherBuddy.Gui;

public static class GatherRouteTable
{
    private static readonly Vector4 AccentGather   = new(0.45f, 1.00f, 0.45f, 1f);
    private static readonly Vector4 AccentVendor   = new(0.95f, 0.80f, 0.35f, 1f);
    private static readonly Vector4 AccentDrop     = new(1.00f, 0.55f, 0.45f, 1f);
    private static readonly Vector4 HeaderDim      = new(0.65f, 0.70f, 0.75f, 1f);
    private static readonly Vector4 YellowRetainer = new(0.95f, 0.85f, 0.30f, 1f);
    private static readonly Vector4 SatisfiedGreen = new(0.35f, 0.85f, 0.40f, 1f);
    private static readonly Vector4 UptimeActive   = new(0.40f, 0.90f, 0.45f, 1f);

    internal enum RowKind
    {
        Gather,
        Fish,
        Drop,
        Vendor,
    }

    internal readonly record struct VendorOffer(
        string NpcName,
        uint NpcId,
        uint Cost,
        uint CurrencyItemId,
        string CurrencyName,
        uint TerritoryId,
        string ZoneLabel,
        VendorNpcLocation? Location);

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
        MobDropItemInfo DropInfo,
        TimeInterval Uptime,
        VendorOffer? Vendor,
        Bait Bait,
        bool HasTarget = true,
        IGatherable? GatherableRef = null);

    private readonly record struct ZoneGroup(uint TerritoryId, string ZoneLabel, RowKind Kind, List<RouteRow> Rows);

    private static CraftingListEditor? _cachedRowsEditor;
    private static long                _cachedRowsVersion = -1;
    private static bool                _cachedRowsShowRetainer;
    private static bool                _cachedRowsCountRetainers;
    private static bool                _cachedRowsPreferVendors;
    private static bool                _cachedRowsMobDropInitialized;
    private static List<RouteRow>      _cachedIncomplete = [];
    private static List<RouteRow>      _cachedComplete   = [];
    private static bool                _rowCacheValid;

    private static bool           _groupCacheValid;
    private static ushort         _cachedStreamX, _cachedStreamY, _cachedStreamPlane;
    private static List<ZoneGroup> _cachedIncompleteGroups = [];
    private static List<ZoneGroup> _cachedCompleteGroups   = [];

    public static void Draw(CraftingListEditor editor, bool preferVendors, bool showRetainer, bool countRetainerTowardCompletion)
    {
        MobDropInfoCache.EnsureInitializeStarted();
        VendorShopResolver.InitializeAsync();

        ImGui.TextColored(preferVendors ? AccentVendor : HeaderDim,
            preferVendors ? "Prefer Vendors on — buyable items routed by vendor" : "Prefer Vendors off — gather / drop route");

        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Toggle Prefer Vendors above. When on, shop items sort by vendor location and show price.");

        if (!_rowCacheValid
         || !ReferenceEquals(_cachedRowsEditor, editor)
         || _cachedRowsVersion != editor.MaterialCacheVersion
         || _cachedRowsShowRetainer != showRetainer
         || _cachedRowsCountRetainers != countRetainerTowardCompletion
         || _cachedRowsPreferVendors != preferVendors
         || _cachedRowsMobDropInitialized != MobDropInfoCache.IsInitialized)
        {
            var rows = BuildRows(editor, showRetainer, countRetainerTowardCompletion, preferVendors);
            _cachedIncomplete = Partition(rows, satisfied: false);
            _cachedComplete   = Partition(rows, satisfied: true);

            _cachedRowsEditor             = editor;
            _cachedRowsVersion            = editor.MaterialCacheVersion;
            _cachedRowsShowRetainer       = showRetainer;
            _cachedRowsCountRetainers     = countRetainerTowardCompletion;
            _cachedRowsPreferVendors      = preferVendors;
            _cachedRowsMobDropInitialized = MobDropInfoCache.IsInitialized;
            _rowCacheValid                = true;
            _groupCacheValid              = false; // rows changed, groups are stale too
        }

        var totalCount = _cachedIncomplete.Count + _cachedComplete.Count;
        if (totalCount == 0)
        {
            ImGui.TextDisabled("No gather, fish, drop, or vendor materials on this list.");
            return;
        }

        ImGui.TextColored(AccentGather, _cachedIncomplete.Count > 0
            ? $"Route · {_cachedIncomplete.Count} remaining · {totalCount} total"
            : "Route · all covered");

        var (streamX, streamY, plane) = GetPlayerAetherStream();
        if (!_groupCacheValid || streamX != _cachedStreamX || streamY != _cachedStreamY || plane != _cachedStreamPlane)
        {
            _cachedIncompleteGroups = BuildZoneGroups(_cachedIncomplete, streamX, streamY, plane);
            _cachedCompleteGroups   = BuildZoneGroups(_cachedComplete, streamX, streamY, plane);
            _cachedStreamX     = streamX;
            _cachedStreamY     = streamY;
            _cachedStreamPlane = plane;
            _groupCacheValid   = true;
        }

        using (VulcanUiStyle.PushTheme())
        {
            ImGui.BeginChild("##route_scroll", ImGui.GetContentRegionAvail(), true);

            var availWidth = ImGui.GetContentRegionAvail().X;
            DrawZoneGroupsResponsive(_cachedIncompleteGroups, "incomplete", defaultOpen: true, showRetainer, availWidth);
            if (_cachedCompleteGroups.Count > 0)
            {
                ImGui.Spacing();
                ImGui.TextColored(SatisfiedGreen, "Completed");
                DrawZoneGroupsResponsive(_cachedCompleteGroups, "complete", defaultOpen: false, showRetainer, availWidth);
            }

            ImGui.EndChild();
        }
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

        var rows       = BuildGatherRows(data, showRetainer, countRetainers);
        var incomplete = Partition(rows, satisfied: false);
        var complete   = Partition(rows, satisfied: true);

        var (streamX, streamY, plane) = GetPlayerAetherStream();

        List<RouteRow> timedIncomplete;
        List<RouteRow> restIncomplete;
        if (sortByUptime)
        {
            timedIncomplete = [];
            restIncomplete  = [];
            foreach (var row in incomplete)
            {
                if (row.Uptime != TimeInterval.Always)
                    timedIncomplete.Add(row);
                else
                    restIncomplete.Add(row);
            }
        }
        else
        {
            timedIncomplete = [];
            restIncomplete  = incomplete;
        }

        var upcomingGroups   = BuildZoneGroups(timedIncomplete, streamX, streamY, plane, sortByUptime: true);
        var incompleteGroups = BuildZoneGroups(restIncomplete, streamX, streamY, plane, sortByUptime);
        var completeGroups   = BuildZoneGroups(complete, streamX, streamY, plane, sortByUptime);

        _gatherOnActivate   = onActivate;
        _gatherOnRightClick = onRightClick;
        _gatherActiveItemId = activeItemId;

        using (VulcanUiStyle.PushTheme())
        {
            ImGui.BeginChild("##gather_route_scroll", ImGui.GetContentRegionAvail(), false);

            var availWidth = ImGui.GetContentRegionAvail().X;

            if (upcomingGroups.Count > 0)
            {
                ImGui.TextColored(UptimeActive, "Upcoming");
                DrawZoneGroupsResponsive(upcomingGroups, "upcoming", defaultOpen: true, showRetainer, availWidth);
                ImGui.Spacing();
            }

            DrawZoneGroupsResponsive(incompleteGroups, "incomplete", defaultOpen: true, showRetainer, availWidth);
            if (completeGroups.Count > 0)
            {
                ImGui.Spacing();
                ImGui.TextColored(SatisfiedGreen, "Completed");
                DrawZoneGroupsResponsive(completeGroups, "complete", defaultOpen: false, showRetainer, availWidth);
            }

            ImGui.EndChild();
        }

        _gatherOnActivate   = null;
        _gatherOnRightClick = null;
        _gatherActiveItemId = null;
    }

    private static RetainerItemSnapshot? _gatherRetainerSnapshot;
    private static uint[]                _gatherRetainerSnapshotIds = [];
    private static DateTime              _gatherRetainerSnapshotAt  = DateTime.MinValue;
    private const double GatherRetainerRetrySeconds = 1.0;

    private static RetainerItemSnapshot GetGatherRetainerSnapshot(IEnumerable<uint> itemIds)
    {
        if (!AllaganTools.Enabled)
            return RetainerItemSnapshot.Empty;

        var idSet = new HashSet<uint>();
        foreach (var id in itemIds)
        {
            if (id > 0)
                idSet.Add(id);
        }

        var ids = new uint[idSet.Count];
        idSet.CopyTo(ids);
        Array.Sort(ids);
        if (ids.Length == 0)
            return RetainerItemSnapshot.Empty;

        if (_gatherRetainerSnapshot != null
         && _gatherRetainerSnapshotIds.AsSpan().SequenceEqual(ids)
         && (_gatherRetainerSnapshot.IsComplete
          || (DateTime.Now - _gatherRetainerSnapshotAt).TotalSeconds < GatherRetainerRetrySeconds))
            return _gatherRetainerSnapshot;

        _gatherRetainerSnapshot   = RetainerItemQuery.CreateSnapshot(ids);
        _gatherRetainerSnapshotIds = ids;
        _gatherRetainerSnapshotAt  = DateTime.Now;
        return _gatherRetainerSnapshot;
    }

    private static List<RouteRow> BuildGatherRows(
        IReadOnlyList<(IGatherable Item, ILocation Location, TimeInterval Uptime, uint Quantity)> data,
        bool showRetainer, bool countRetainers)
    {
        var result = new List<RouteRow>(data.Count);
        var retainerSnapshot = showRetainer
            ? GetGatherRetainerSnapshot(CollectItemIds(data))
            : RetainerItemSnapshot.Empty;

        foreach (var (item, loc, uptime, quantity) in data)
        {
            var itemId    = item.ItemId;
            var have      = item.GetInventoryCount();
            var ret       = showRetainer
                ? retainerSnapshot.GetCountNQ(itemId) + retainerSnapshot.GetCountHQ(itemId)
                : 0;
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
                bait = fish.InitialBait;

            result.Add(new RouteRow(
                itemId, item.Name[GatherBuddy.Language], item.ItemData.Icon,
                have, ret, (int)quantity, effective, satisfied,
                kind, loc, loc?.ClosestAetheryte, territoryId, zoneLabel,
                MobDropItemInfo.Empty, uptime, null, bait,
                HasTarget: hasTarget, GatherableRef: item));
        }

        return result;
    }

    private const float MinZoneColumnWidth = 380f;
    private const int   MaxZoneColumns     = 3;

    private static void DrawZoneGroupsResponsive(List<ZoneGroup> groups, string sectionId, bool defaultOpen, bool showRetainer, float availWidth)
    {
        if (groups.Count == 0)
            return;

        var minColWidth = VulcanUiScaling.Scaled(MinZoneColumnWidth);
        var numColumns  = Math.Clamp((int)(availWidth / minColWidth), 1, Math.Min(MaxZoneColumns, groups.Count));

        if (numColumns <= 1)
        {
            DrawZonePanels(groups, sectionId, defaultOpen, showRetainer);
            return;
        }

        var buckets = new List<ZoneGroup>[numColumns];
        var weights = new int[numColumns];
        for (var i = 0; i < numColumns; i++)
            buckets[i] = [];

        foreach (var group in groups)
        {
            var target = 0;
            for (var i = 1; i < numColumns; i++)
                if (weights[i] < weights[target])
                    target = i;

            buckets[target].Add(group);
            weights[target] += group.Rows.Count + 3; // +3 ~= header/spacing overhead per zone
        }

        if (!ImGui.BeginTable($"##route_cols_{sectionId}", numColumns, ImGuiTableFlags.None))
            return;

        for (var i = 0; i < numColumns; i++)
            ImGui.TableSetupColumn($"##route_col_{i}", ImGuiTableColumnFlags.WidthStretch);

        ImGui.TableNextRow();
        for (var i = 0; i < numColumns; i++)
        {
            ImGui.TableSetColumnIndex(i);
            DrawZonePanels(buckets[i], sectionId, defaultOpen, showRetainer);
        }

        ImGui.EndTable();
    }

    private static List<ZoneGroup> BuildZoneGroups(List<RouteRow> rows, ushort streamX, ushort streamY, ushort plane, bool sortByUptime = true)
    {
        if (!sortByUptime)
        {
            var plain = GroupRows(rows);
            var plainResult = new List<ZoneGroup>(plain.Count);
            foreach (var b in plain)
                plainResult.Add(new ZoneGroup(b.TerritoryId, b.ZoneLabel, b.Rows[0].Kind, b.Rows));
            return plainResult;
        }

        var buckets = GroupRows(rows);
        foreach (var b in buckets)
        {
            b.FirstTravelKey = TravelSortKey(b.Rows[0], streamX, streamY, plane);
            var keyed = new List<(RouteRow Row, long Travel)>(b.Rows.Count);
            foreach (var row in b.Rows)
                keyed.Add((row, TravelSortKey(row, streamX, streamY, plane)));

            keyed.StableSort((x, y) =>
            {
                var c = x.Row.Uptime.Compare(y.Row.Uptime);
                if (c != 0)
                    return c;
                c = x.Travel.CompareTo(y.Travel);
                if (c != 0)
                    return c;
                return StringComparer.OrdinalIgnoreCase.Compare(x.Row.Name, y.Row.Name);
            });

            b.FirstKind = b.Rows[0].Kind;
            b.Rows.Clear();
            foreach (var k in keyed)
                b.Rows.Add(k.Row);
        }

        buckets.StableSort((x, y) =>
        {
            var c = (x.TerritoryId == 0 ? 1 : 0).CompareTo(y.TerritoryId == 0 ? 1 : 0);
            if (c != 0)
                return c;
            c = x.Rows[0].Uptime.Compare(y.Rows[0].Uptime);
            if (c != 0)
                return c;
            c = x.FirstTravelKey.CompareTo(y.FirstTravelKey);
            if (c != 0)
                return c;
            return StringComparer.OrdinalIgnoreCase.Compare(x.ZoneLabel, y.ZoneLabel);
        });

        var result = new List<ZoneGroup>(buckets.Count);
        foreach (var b in buckets)
            result.Add(new ZoneGroup(b.TerritoryId, b.ZoneLabel, b.FirstKind, b.Rows));
        return result;
    }

    private sealed class ZoneBucket(uint territoryId, string zoneLabel, bool isVendor)
    {
        public readonly uint          TerritoryId = territoryId;
        public readonly string        ZoneLabel   = zoneLabel;
        public readonly bool          IsVendor    = isVendor;
        public readonly List<RouteRow> Rows       = [];
        public          long          FirstTravelKey;
        public          RowKind       FirstKind;
    }

    // Groups by (territory, zone label, vendor?) keeping first-occurrence order.
    private static List<ZoneBucket> GroupRows(List<RouteRow> rows)
    {
        var buckets = new List<ZoneBucket>();
        var lookup  = new Dictionary<(uint, string, bool), ZoneBucket>();
        foreach (var row in rows)
        {
            var isVendor = row.Kind == RowKind.Vendor;
            var key      = (row.TerritoryId, row.ZoneLabel, isVendor);
            if (!lookup.TryGetValue(key, out var bucket))
            {
                bucket = new ZoneBucket(row.TerritoryId, row.ZoneLabel, isVendor);
                lookup[key] = bucket;
                buckets.Add(bucket);
            }

            bucket.Rows.Add(row);
        }

        return buckets;
    }

    private static List<RouteRow> Partition(List<RouteRow> rows, bool satisfied)
    {
        var result = new List<RouteRow>();
        foreach (var row in rows)
        {
            if (row.Satisfied == satisfied)
                result.Add(row);
        }

        return result;
    }

    private static List<uint> CollectItemIds(IReadOnlyList<(IGatherable Item, ILocation Location, TimeInterval Uptime, uint Quantity)> data)
    {
        var ids = new List<uint>(data.Count);
        foreach (var d in data)
            ids.Add(d.Item.ItemId);
        return ids;
    }

    private static void DrawZonePanels(List<ZoneGroup> groups, string sectionId, bool defaultOpen, bool showRetainer)
    {
        var numW    = VulcanUiScaling.Scaled(36f);
        var barW    = VulcanUiScaling.Scaled(46f);
        var uptimeW = VulcanUiScaling.Scaled(88f);
        var lineH   = ImGui.GetTextLineHeight();

        foreach (var group in groups)
        {
            var accent = group.Kind switch
            {
                RowKind.Vendor => AccentVendor,
                RowKind.Drop   => AccentDrop,
                _              => AccentGather,
            };
            var title = string.IsNullOrEmpty(group.ZoneLabel)
                ? (group.Kind == RowKind.Vendor ? "Vendor" : "Unknown zone")
                : group.ZoneLabel;

            ImGui.PushStyleColor(ImGuiCol.Text, accent);
            var open = ImGui.CollapsingHeader(
                $"{title}##route_zone_{group.TerritoryId}_{group.Kind}_{sectionId}_{title}",
                defaultOpen ? ImGuiTreeNodeFlags.DefaultOpen : ImGuiTreeNodeFlags.None);
            ImGui.PopStyleColor();

            if (!open)
                continue;

            var tableFlags = ImGuiTableFlags.RowBg
                           | ImGuiTableFlags.SizingFixedFit
                           | ImGuiTableFlags.PadOuterX
                           | ImGuiTableFlags.NoSavedSettings;

            // Always 6 columns when Allagan Tools is on (showRetainer); 5 when off.
            var colCount = showRetainer ? 6 : 5;
            // Same table look as the Materials window (M3 header/row styling).
            using var tableColors = RebornMaterial.M3Table.PushStyle();
            if (!ImGui.BeginTable($"##route_tbl_{group.TerritoryId}_{group.Kind}_{sectionId}", colCount, tableFlags))
                continue;

            ImGui.TableSetupColumn("Material", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableSetupColumn("Have", ImGuiTableColumnFlags.WidthFixed, numW);
            if (showRetainer)
                ImGui.TableSetupColumn("Ret", ImGuiTableColumnFlags.WidthFixed, numW);
            ImGui.TableSetupColumn("Need", ImGuiTableColumnFlags.WidthFixed, numW);
            ImGui.TableSetupColumn("%", ImGuiTableColumnFlags.WidthFixed, barW);
            ImGui.TableSetupColumn("Info", ImGuiTableColumnFlags.WidthFixed, uptimeW);

            ImGui.TableNextRow(ImGuiTableRowFlags.Headers);
            ImGui.TableNextColumn();
            RebornMaterial.M3Table.Header("Material", center: false);
            ImGui.TableNextColumn();
            RebornMaterial.M3Table.Header("Have", "In your inventory");
            if (showRetainer)
            {
                ImGui.TableNextColumn();
                RebornMaterial.M3Table.Header("Ret", "Retainer total (via Allagan Tools)");
            }

            ImGui.TableNextColumn();
            RebornMaterial.M3Table.Header("Need");
            ImGui.TableNextColumn();
            RebornMaterial.M3Table.Header("%", "How much of the need you already have");
            ImGui.TableNextColumn();
            RebornMaterial.M3Table.Header(group.Kind == RowKind.Vendor ? "Cost" : "Uptime");

            var rows = group.Rows;
            var clipper = ImGui.ImGuiListClipper();
            clipper.Begin(rows.Count);
            while (clipper.Step())
            {
                for (var i = clipper.DisplayStart; i < clipper.DisplayEnd; i++)
                    DrawRow(rows[i], lineH, showRetainer);
            }
            clipper.End();
            clipper.Destroy();

            ImGui.EndTable();
            ImGui.Spacing();
        }
    }

    private static void CenterHeader(int column, string text)
    {
        ImGui.TableSetColumnIndex(column);
        var width = ImGui.GetContentRegionAvail().X;
        var size  = ImGui.CalcTextSize(text);
        var off   = (width - size.X) * 0.5f;
        if (off > 0f)
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + off);
        ImGui.TableHeader(text);
    }

    private static void DrawRow(RouteRow row, float lineH, bool showRetainer)
    {
        ImGui.TableNextRow();

        var isActiveNow = _gatherActiveItemId.HasValue && row.ItemId == _gatherActiveItemId.Value;

        Vector4 rowColor;
        if (isActiveNow)
        {
            rowColor = new Vector4(0.30f, 0.80f, 0.35f, 0.45f);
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

        ImGui.TableNextColumn();
        ImGui.Dummy(new Vector2(4f, 0f));
        ImGui.SameLine(0, 0);
        var icon = Icons.DefaultStorage.TextureProvider.GetFromGameIcon(new GameIconLookup(row.IconId));
        if (icon.TryGetWrap(out var wrap, out _))
            ImGui.Image(wrap.Handle, new Vector2(lineH, lineH));
        else
            ImGui.Dummy(new Vector2(lineH, lineH));

        ImGui.SameLine(0, 6);
        var nameColor  = isActiveNow ? new Vector4(0.65f, 1f, 0.65f, 1f) : row.HasTarget && row.Satisfied ? SatisfiedGreen : Vector4.One;
        if (isActiveNow)
        {
            using (ImRaii.PushFont(UiBuilder.IconFont))
                ImGui.TextColored(nameColor, FontAwesomeIcon.Play.ToIconString());
            ImGui.SameLine(0, 4);
        }
        var displayName = row.Name;
        var nameColorU32 = isActiveNow || (row.HasTarget && row.Satisfied) || row.GatherableRef == null
            ? ImGui.ColorConvertFloat4ToU32(nameColor)
            : ItemNameColor(row.Uptime);
        ImGui.PushStyleColor(ImGuiCol.Text, nameColorU32);
        if (ImGui.Selectable($"{displayName}##route_name_{row.ItemId}_{row.Kind}", false, ImGuiSelectableFlags.AllowItemOverlap))
            OnRowClicked(row);
        ImGui.PopStyleColor();

        if (ImGui.IsItemHovered())
        {
            ImGui.SetTooltip(row.Kind switch
            {
                RowKind.Drop   => "Click to open map on a drop area.",
                RowKind.Vendor => "Click to flag / open the vendor on the map.",
                _              => "Click to gather / fish (Executor path).",
            });
        }

        if (row.GatherableRef != null && ImGui.IsItemClicked(ImGuiMouseButton.Right))
            _gatherOnRightClick?.Invoke(row);

        ImGui.SameLine(0, 4);
        if (row.Kind is RowKind.Gather or RowKind.Fish)
        {
            var sourceIcons = CraftingRowIcons.GetMaterialIcons(row.ItemId, isPrecraft: false);
            IReadOnlyList<CraftingRowIcons.RowIcon> icons = sourceIcons;

            if (row.Kind == RowKind.Fish && row.Bait.Id != 0)
            {
                var withBait = new List<CraftingRowIcons.RowIcon>(sourceIcons)
                {
                    new(row.Bait.Icon, $"Bait: {row.Bait.Name}"),
                };
                icons = withBait;
            }

            if (icons.Count > 0)
                CraftingRowIcons.DrawIconsRightAligned(icons, lineH, 2f);
        }
        else if (row.Kind == RowKind.Drop && row.DropInfo.HasData)
        {
            // Drop marker uses same icon id as Classic Materials mob-drop
            DrawDropIcon(row, lineH);
        }

        ImGui.TableNextColumn();
        CenterNum(row.Have, Vector4.One);

        if (showRetainer)
        {
            ImGui.TableNextColumn();
            if (row.Retainer > 0)
                CenterNum(row.Retainer, YellowRetainer);
            else
                CenterDash();
        }

        ImGui.TableNextColumn();
        if (row.HasTarget)
            CenterNum(row.Needed, Vector4.One);
        else
            CenterDash();

        ImGui.TableNextColumn();
        if (row.HasTarget)
            DrawProgress(row, lineH);
        else
            CenterDash();

        ImGui.TableNextColumn();
        DrawInfoCell(row);
    }

    private static void DrawProgress(RouteRow row, float lineH)
    {
        var ratio    = row.Needed > 0 ? (float)row.Effective / row.Needed : 1f;
        var progress = Math.Clamp(ratio, 0f, 1f);
        RebornMaterial.M3Table.Progress(progress, $"{progress * 100f:F0}%",
            row.Satisfied ? RebornMaterial.M3.Scheme.Success : RebornMaterial.M3.Scheme.Error, lineH);
    }

    private static void CenterCursorForText(string text)
    {
        var off = (ImGui.GetContentRegionAvail().X - ImGui.CalcTextSize(text).X) * 0.5f;
        if (off > 0f)
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + off);
    }

    private static uint TimerColor(bool active, bool dependsOnPredator)
        => (active, dependsOnPredator) switch
        {
            (true, true)   => ColorId.DependentAvailableFish.Value(),
            (true, false)  => ColorId.AvailableItem.Value(),
            (false, true)  => ColorId.DependentUpcomingFish.Value(),
            (false, false) => ColorId.UpcomingItem.Value(),
        };

    private static uint ItemNameColor(TimeInterval time)
        => (time == TimeInterval.Always                  ? ColorId.GatherWindowText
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
        if (row.Kind == RowKind.Vendor && row.Vendor is { } offer)
        {
            var costText = FormatCost(offer);
            CenterCursorForText(costText);
            ImGui.TextColored(AccentVendor, costText);
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip($"{offer.NpcName}\n{costText}");
            return;
        }

        if (row.Kind is RowKind.Gather or RowKind.Fish)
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

            var now    = GatherBuddy.Time.ServerTime;
            var active = uptime.ToTimeString(now, shortString: true, out var timeString);
            CenterCursorForText(timeString);
            DrawTimerText(timeString, TimerColor(active, HasPredatorTimerIssue(row.GatherableRef)));
            if (ImGui.IsItemHovered())
            {
                var startEt  = uptime.Start.ConvertToEorzea();
                var endEt    = uptime.End.ConvertToEorzea();
                var startStr = $"{startEt.CurrentEorzeaHour():D2}:{startEt.CurrentEorzeaMinute():D2} ET";
                var endStr   = $"{endEt.CurrentEorzeaHour():D2}:{endEt.CurrentEorzeaMinute():D2} ET";
                var dur      = uptime.DurationString(shortString: false);
                ImGui.SetTooltip($"{startStr} – {endStr}\n{dur}");
            }
            return;
        }

        CenterCursorForText("—");
        ImGui.TextDisabled("—");
    }

    private static string FormatCost(VendorOffer offer)
    {
        if (offer.CurrencyItemId == VendorShopResolver.GilCurrencyItemId || offer.CurrencyName.Equals("Gil", StringComparison.OrdinalIgnoreCase))
            return $"{offer.Cost.ToString("N0", CultureInfo.InvariantCulture)} gil";
        return $"{offer.Cost.ToString("N0", CultureInfo.InvariantCulture)} {offer.CurrencyName}";
    }

    private static Action<RouteRow>? _gatherOnActivate;
    private static Action<RouteRow>? _gatherOnRightClick;

    private static uint? _gatherActiveItemId;

    private static void OnRowClicked(RouteRow row)
    {
        if (row.GatherableRef != null)
        {
            _gatherOnActivate?.Invoke(row);
            return;
        }

        try
        {
            switch (row.Kind)
            {
                case RowKind.Drop:
                {
                    MobDropClusterInfo cluster = default;
                    foreach (var mobEntry in row.DropInfo.Mobs)
                    {
                        foreach (var zoneEntry in mobEntry.Zones)
                        {
                            foreach (var clusterEntry in zoneEntry.Clusters)
                            {
                                if (clusterEntry.HasCoordinates)
                                {
                                    cluster = clusterEntry;
                                    goto clusterFound;
                                }
                            }
                        }
                    }

                    clusterFound:
                    if (cluster.HasCoordinates)
                    {
                        var payload = new MapLinkPayload(
                            cluster.TerritoryTypeId, cluster.MapRowId, cluster.MapX, cluster.MapY);
                        Dalamud.GameGui.OpenMapWithMapLink(payload);
                    }

                    break;
                }
                case RowKind.Vendor:
                {
                    OpenVendorOnMap(row.Vendor);
                    break;
                }
                case RowKind.Gather:
                {
                    var exec = GatherBuddy.PluginExecutor;
                    if (exec != null
                        && GatherBuddy.GameData.Gatherables.TryGetValue(row.ItemId, out var gatherable))
                        exec.GatherItem(gatherable);
                    break;
                }
                case RowKind.Fish:
                {
                    var exec = GatherBuddy.PluginExecutor;
                    if (exec != null
                        && GatherBuddy.GameData.Fishes.TryGetValue(row.ItemId, out var fish))
                        exec.GatherItem(fish);
                    break;
                }
            }
        }
        catch (Exception ex)
        {
            GatherBuddy.Log.Debug($"[MaterialsRoute] Row click failed: {ex.Message}");
        }
    }

    private static unsafe void OpenVendorOnMap(VendorOffer? offer)
    {
        if (offer == null)
            return;

        var loc = offer.Value.Location;
        if (loc == null)
        {
            GatherBuddy.Log.Debug($"[MaterialsRoute] No location for vendor {offer.Value.NpcName}");
            return;
        }

        try
        {
            // Same path as VendorNavigator.PlaceMapFlag — world coords + flag marker.
            var agentMap = AgentMap.Instance();
            if (agentMap == null)
                return;

            var mapRowId = loc.MapRowId;
            if (mapRowId == 0)
            {
                var territorySheet = Dalamud.GameData.GetExcelSheet<Lumina.Excel.Sheets.TerritoryType>();
                if (territorySheet != null && territorySheet.TryGetRow(loc.TerritoryId, out var territory))
                    mapRowId = territory.Map.RowId;
            }

            if (mapRowId == 0)
                return;

            agentMap->FlagMarkerCount = 0;
            agentMap->SetFlagMapMarker(loc.TerritoryId, mapRowId, loc.Position.X, loc.Position.Z, 60561U);
            agentMap->OpenMap(mapRowId, loc.TerritoryId, offer.Value.NpcName, MapType.FlagMarker);
        }
        catch (Exception ex)
        {
            GatherBuddy.Log.Debug($"[MaterialsRoute] Vendor map failed: {ex.Message}");
        }
    }

    private static void CenterNum(int value, Vector4 color)
    {
        var text = value > 9999 ? "9999" : value.ToString();
        var off  = (ImGui.GetContentRegionAvail().X - ImGui.CalcTextSize(text).X) * 0.5f;
        if (off > 0f)
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + off);
        ImGui.TextColored(color, text);
        if (value > 9999 && ImGui.IsItemHovered())
            ImGui.SetTooltip(value.ToString());
    }

    private static void CenterDash()
    {
        var off = (ImGui.GetContentRegionAvail().X - ImGui.CalcTextSize("-").X) * 0.5f;
        if (off > 0f)
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + off);
        ImGui.TextDisabled("-");
    }

    private static List<RouteRow> BuildRows(CraftingListEditor editor, bool showRetainer, bool countRetainers, bool preferVendors)
    {
        var result = new List<RouteRow>();
        try
        {
            var materials = editor.GetDisplayMaterials();
            if (materials.Count == 0)
                return result;

            var itemSheet = Dalamud.GameData.GetExcelSheet<Lumina.Excel.Sheets.Item>();

            var retainerSnapshot = showRetainer
                ? editor.GetRetainerSnapshot(materials.Keys)
                : RetainerItemSnapshot.Empty;

            foreach (var (itemId, needed) in materials)
            {
                if (needed <= 0 || CraftingRowIcons.IsElementalCrystal(itemId))
                    continue;

                var isGather = GatherBuddy.GameData.Gatherables.ContainsKey(itemId);
                var isFish   = GatherBuddy.GameData.Fishes.ContainsKey(itemId);
                var dropInfo = MobDropInfoCache.GetDropInfoForItem(itemId);
                var vendorOffer = TryResolveVendorOffer(itemId);

                if (!isGather && !isFish && !dropInfo.HasData && vendorOffer == null)
                    continue;

                var have = editor.GetInventoryCount(itemId);
                var ret  = showRetainer
                    ? retainerSnapshot.GetCountNQ(itemId) + retainerSnapshot.GetCountHQ(itemId)
                    : 0;

                var effective = countRetainers ? have + ret : have;
                var satisfied = effective >= needed;

                var name = $"Item#{itemId}";
                ushort iconId = 0;
                if (itemSheet != null && itemSheet.TryGetRow(itemId, out var itemRow))
                {
                    name   = itemRow.Name.ExtractText();
                    iconId = itemRow.Icon;
                }

                var asVendor = vendorOffer != null && (preferVendors || (!isGather && !isFish && !dropInfo.HasData));
                if (asVendor)
                {
                    result.Add(new RouteRow(
                        itemId, name, iconId, have, ret, needed, effective, satisfied,
                        RowKind.Vendor, null, null,
                        vendorOffer!.Value.TerritoryId, vendorOffer.Value.ZoneLabel,
                        MobDropItemInfo.Empty, TimeInterval.Always, vendorOffer, Bait.Unknown));
                    continue;
                }

                RowKind kind;
                ILocation? loc = null;
                GbrAetheryte? ae = null;
                uint territoryId = 0;
                var zoneLabel = string.Empty;
                var uptime = TimeInterval.Always;
                var bait = Bait.Unknown;

                if (isGather || isFish)
                {
                    kind = isGather ? RowKind.Gather : RowKind.Fish;
                    (loc, ae, uptime) = ResolveBestLocationAndUptime(itemId);
                    territoryId = loc?.Territory.Id ?? ae?.Territory.Id ?? 0u;
                    zoneLabel = ae != null
                        ? $"{loc?.Territory.Name ?? ae.Territory.Name} · {ae.Name}"
                        : loc?.Territory.Name ?? string.Empty;

                    if (isFish
                        && GatherBuddy.GameData.Fishes.TryGetValue(itemId, out var fishForBait)
                        && !fishForBait.IsSpearFish)
                        bait = fishForBait.InitialBait;
                }
                else
                {
                    kind = RowKind.Drop;
                    string? bestZoneName = null;
                    foreach (var mobEntry in dropInfo.Mobs)
                    {
                        foreach (var zoneEntry in mobEntry.Zones)
                        {
                            if (bestZoneName == null || string.Compare(zoneEntry.ZoneName, bestZoneName, StringComparison.CurrentCulture) < 0)
                            {
                                bestZoneName = zoneEntry.ZoneName;
                                territoryId  = zoneEntry.TerritoryTypeId;
                            }
                        }
                    }

                    if (bestZoneName != null)
                        zoneLabel = bestZoneName;
                }

                result.Add(new RouteRow(
                    itemId, name, iconId, have, ret, needed, effective, satisfied,
                    kind, loc, ae, territoryId, zoneLabel, dropInfo, uptime, null, bait));
            }
        }
        catch (Exception ex)
        {
            GatherBuddy.Log.Warning($"[MaterialsRoute] BuildRows failed: {ex.Message}");
        }

        var incomplete = OrderByRoute(Partition(result, satisfied: false));
        var complete   = OrderByRoute(Partition(result, satisfied: true));
        result.Clear();
        result.AddRange(incomplete);
        result.AddRange(complete);
        return result;
    }

    private static List<RouteRow> OrderByRoute(List<RouteRow> rows)
    {
        var (streamX, streamY, plane) = GetPlayerAetherStream();
        var now = GatherBuddy.Time.ServerTime;
        var keyed = new List<(RouteRow Row, long Travel, int Active)>(rows.Count);
        foreach (var row in rows)
            keyed.Add((row, TravelSortKey(row, streamX, streamY, plane), row.Uptime.InRange(now) ? 0 : 1));

        keyed.StableSort((x, y) =>
        {
            var c = (x.Row.TerritoryId == 0 ? 1 : 0).CompareTo(y.Row.TerritoryId == 0 ? 1 : 0);
            if (c != 0)
                return c;
            c = x.Active.CompareTo(y.Active);
            if (c != 0)
                return c;
            c = x.Travel.CompareTo(y.Travel);
            if (c != 0)
                return c;
            c = x.Row.Kind.CompareTo(y.Row.Kind);
            if (c != 0)
                return c;
            return StringComparer.OrdinalIgnoreCase.Compare(x.Row.Name, y.Row.Name);
        });

        var ordered = new List<RouteRow>(keyed.Count);
        foreach (var k in keyed)
            ordered.Add(k.Row);
        return ordered;
    }

    private static long TravelSortKey(RouteRow row, ushort streamX, ushort streamY, ushort plane)
    {
        var ae = row.Aetheryte;
        if (ae == null && row.Location?.ClosestAetheryte != null)
            ae = row.Location.ClosestAetheryte;

        if (ae == null && row.TerritoryId != 0
            && GatherBuddy.GameData.Territories.TryGetValue(row.TerritoryId, out var territory)
            && territory.Aetherytes.Count > 0)
        {
            long bestDistance = long.MaxValue;
            foreach (var a in territory.Aetherytes)
            {
                var dist = (long)a.AetherDistance(streamX, streamY, plane);
                if (dist < bestDistance)
                {
                    bestDistance = dist;
                    ae           = a;
                }
            }
        }

        if (ae == null)
            return long.MaxValue - 1;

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
                return (0, 0, 0);
            return (row.Value.X, row.Value.Y, (ushort)row.Value.Relay.RowId);
        }
        catch
        {
            return (0, 0, 0);
        }
    }

    private static (ILocation? Loc, GbrAetheryte? Ae, TimeInterval Uptime) ResolveBestLocationAndUptime(uint itemId)
    {
        try
        {
            if (GatherBuddy.GameData.Gatherables.TryGetValue(itemId, out var gatherable))
            {
                var (loc, interval) = GatherBuddy.UptimeManager.BestLocation(gatherable);
                return (loc, loc?.ClosestAetheryte, interval);
            }

            if (GatherBuddy.GameData.Fishes.TryGetValue(itemId, out var fish))
            {
                var (loc, interval) = GatherBuddy.UptimeManager.BestLocation(fish);
                return (loc, loc?.ClosestAetheryte, interval);
            }
        }
        catch (Exception ex)
        {
            GatherBuddy.Log.Debug($"[MaterialsRoute] ResolveBestLocation {itemId}: {ex.Message}");
        }

        return (null, null, TimeInterval.Invalid);
    }

    private static VendorOffer? TryResolveVendorOffer(uint itemId)
    {
        try
        {
            // Prefer cheapest gil offer; fall back to any special-currency entry.
            VendorShopEntry? best = null;
            foreach (var entry in VendorShopResolver.GilShopEntries)
            {
                if (entry.ItemId != itemId || entry.Npcs.Count == 0)
                    continue;
                if (best == null || entry.Cost < best.Cost)
                    best = entry;
            }

            if (best == null)
            {
                foreach (var entry in VendorShopResolver.SpecialShopEntries)
                {
                    if (entry.ItemId != itemId || entry.Npcs.Count == 0)
                        continue;
                    if (best == null || entry.Cost < best.Cost)
                        best = entry;
                }
            }

            if (best == null)
                return null;

            // Prefer an NPC with a known world location.
            VendorNpcLocation? loc = null;
            VendorNpc? chosenNpc = null;
            foreach (var npc in best.Npcs)
            {
                var candidate = VendorNpcLocationCache.TryGetFirstLocation(npc.NpcId);
                if (candidate == null)
                    continue;
                loc = candidate;
                chosenNpc = npc;
                break;
            }

            chosenNpc ??= best.Npcs[0];
            var territoryId = loc?.TerritoryId ?? 0u;
            var zoneLabel = loc != null
                ? $"{ResolveTerritoryName(loc.TerritoryId)} · {chosenNpc.Name}"
                : chosenNpc.Name;

            return new VendorOffer(
                chosenNpc.Name,
                chosenNpc.NpcId,
                best.Cost,
                best.CurrencyItemId,
                best.CurrencyName,
                territoryId,
                zoneLabel,
                loc);
        }
        catch (Exception ex)
        {
            GatherBuddy.Log.Debug($"[MaterialsRoute] Vendor resolve {itemId}: {ex.Message}");
            return null;
        }
    }

    private static void DrawDropIcon(RouteRow row, float lineH)
    {
        if (!row.DropInfo.HasData)
            return;

        const uint MobDropIconId = 60041u;
        var size = new Vector2(lineH, lineH);
        var popupId = $"##route_mobdrops_{row.ItemId}";

        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, Vector2.Zero);
        ImGui.PushStyleColor(ImGuiCol.Button, Vector4.Zero);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new Vector4(1f, 1f, 1f, 0.15f));
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, new Vector4(1f, 1f, 1f, 0.30f));
        ImGui.PushID(popupId);

        var clicked = false;
        var icon = Icons.DefaultStorage.TextureProvider.GetFromGameIcon(new GameIconLookup(MobDropIconId));
        if (icon.TryGetWrap(out var wrap, out _))
            clicked = ImGui.ImageButton(wrap.Handle, size);
        else
            ImGui.Dummy(size);

        ImGui.PopID();
        ImGui.PopStyleColor(3);
        ImGui.PopStyleVar();

        if (ImGui.IsItemHovered() && !ImGui.IsPopupOpen(popupId))
            ImGui.SetTooltip("Drop locations — click for map flag.");

        if (clicked)
            ImGui.OpenPopup(popupId);

        if (!ImGui.BeginPopup(popupId))
            return;

        foreach (var mob in row.DropInfo.Mobs)
        {
            ImGui.TextUnformatted(mob.MobName);
            foreach (var zone in mob.Zones)
            {
                foreach (var cluster in zone.Clusters)
                {
                    if (!cluster.HasCoordinates)
                        continue;

                    ImGui.Indent();
                    if (ImGui.Selectable($"{zone.ZoneName} ({cluster.MapX:F1}, {cluster.MapY:F1})##c{cluster.AreaIndex}"))
                    {
                        try
                        {
                            var payload = new MapLinkPayload(
                                cluster.TerritoryTypeId, cluster.MapRowId, cluster.MapX, cluster.MapY);
                            Dalamud.GameGui.OpenMapWithMapLink(payload);
                        }
                        catch
                        {
                            // best-effort
                        }
                    }

                    ImGui.Unindent();
                }
            }
        }

        ImGui.EndPopup();
    }

    private static string ResolveTerritoryName(uint territoryId)
    {
        try
        {
            if (GatherBuddy.GameData.Territories.TryGetValue(territoryId, out var t))
                return t.Name;
            var sheet = Dalamud.GameData.GetExcelSheet<Lumina.Excel.Sheets.TerritoryType>();
            if (sheet != null && sheet.TryGetRow(territoryId, out var row))
                return row.PlaceName.ValueNullable?.Name.ExtractText() ?? $"Territory {territoryId}";
        }
        catch
        {
            // ignore
        }

        return $"Territory {territoryId}";
    }
}
