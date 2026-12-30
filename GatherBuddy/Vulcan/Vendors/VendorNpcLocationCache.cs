using GatherBuddy.Utility;
using Lumina.Data.Files;
using Lumina.Data.Parsing.Layer;
using Lumina.Excel;
using Lumina.Excel.Sheets;
using LuminaSupplemental.Excel.Model;
using LuminaSupplemental.Excel.Services;
using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;

namespace GatherBuddy.Vulcan.Vendors;

public static class VendorNpcLocationCache
{
    private const string DataShareLocationsTag = "AllaganLib.Data.NpcLevelCache.Locations.1";
    private const uint EulmoreTerritoryId = 820u;
    private const uint LimsaLowerDecksTerritoryId = 129u;
    private const uint OldGridaniaTerritoryId = 133u;
    private const float EulmoreUpperLevelMinY = 60f;
    private const int LgbLayerChunkIdOffset = 12;
    private readonly record struct VendorNpcLocationOverride(uint? TerritoryId = null, uint? MapRowId = null, Vector3? Position = null);
    private static readonly Lock BuildLock = new();
    private static readonly Lock SupplementalNpcPlacesLock = new();
    private static readonly TimeSpan RetryCooldown = TimeSpan.FromSeconds(2);
    private const long DataShareCheckIntervalMs = 5000;
    private static long _lastDataShareCheckTick;
    private static readonly Dictionary<uint, uint> HighestMapIndexMapRowIdsByTerritoryTypeId = [];
    private static readonly Dictionary<uint, VendorNpcLocationOverride> KnownNpcLocationOverrides = new()
    {
        [1003076] = new VendorNpcLocationOverride(OldGridaniaTerritoryId, 3u, new Vector3(143f, 13.6f, -107f)),
        [1003632] = new VendorNpcLocationOverride(LimsaLowerDecksTerritoryId, 12u, new Vector3(-257f, 16f, 38f)),
    };
    private static readonly Dictionary<uint, Dictionary<uint, uint>> MapRowIdsByTerritoryAndLayerIndex = [];
    private static volatile bool _initialized;
    private static volatile bool _initializing;
    private static int _revision;
    private static DateTime _lastBuildAttemptUtc = DateTime.MinValue;
    private static Dictionary<uint, List<VendorNpcLocation>> _locations = [];
    private static HashSet<uint> _lastVendorNpcIds = [];
    private static IReadOnlySet<uint>? _includedShopNpcIds;
    private static HashSet<uint> _lastDataShareCoveredNpcIds = [];
    private static Dictionary<(uint TerritoryTypeId, sbyte MapIndex), uint>? _mapRowIdsByTerritoryAndMapIndex;
    private static Dictionary<uint, int>? _mapRowCountsByTerritoryTypeId;
    private static List<ENpcPlace>? _supplementalNpcPlaces;
    private static bool _supplementalNpcPlacesLoaded;

    public static bool IsInitialized => _initialized;
    public static bool IsInitializing => _initializing;
    public static int Revision => Volatile.Read(ref _revision);
    public static int RequestedNpcCount => _lastVendorNpcIds.Count;
    public static int ResolvedNpcCount => _locations.Count;

    public static void InitializeAsync(IReadOnlySet<uint> vendorNpcIds)
    {
        if (vendorNpcIds.Count == 0)
        {
            return;
        }

        lock (BuildLock)
        {
            var requestedChanged = !ReferenceEquals(vendorNpcIds, _includedShopNpcIds)
                && !_lastVendorNpcIds.IsSupersetOf(vendorNpcIds);
            if (requestedChanged)
            {
                var expanded = new HashSet<uint>(_lastVendorNpcIds);
                expanded.UnionWith(vendorNpcIds);
                _lastVendorNpcIds = expanded;
            }

            if (ReferenceEquals(vendorNpcIds, VendorShopResolver.AllVendorNpcIds))
            {
                _includedShopNpcIds = vendorNpcIds;
            }

            if (_initializing)
            {
                return;
            }

            if (_initialized && !requestedChanged)
            {
                var nowTick = Environment.TickCount64;
                if (_locations.Count >= _lastVendorNpcIds.Count || nowTick - _lastDataShareCheckTick < DataShareCheckIntervalMs)
                {
                    return;
                }

                _lastDataShareCheckTick = nowTick;
                if (_lastDataShareCoveredNpcIds.SetEquals(GetDataShareCoveredNpcIds(_lastVendorNpcIds)))
                {
                    return;
                }

                GatherBuddy.Log.Debug($"[VendorNpcLocationCache] DataShare location coverage changed while vendor NPCs remained unresolved, rebuilding location cache ({_locations.Count}/{_lastVendorNpcIds.Count})");
            }
            else if (!_initialized && DateTime.UtcNow - _lastBuildAttemptUtc < RetryCooldown)
            {
                return;
            }

            StartBuild();
        }
    }

    private static bool TryGetDataShareLocations(out Dictionary<uint, IReadOnlyCollection<Tuple<uint, uint, uint, double, double, bool>>>? dataShare)
        => Dalamud.PluginInterface.TryGetData(DataShareLocationsTag, out dataShare) && dataShare != null;

    private static HashSet<uint> GetDataShareCoveredNpcIds(IReadOnlySet<uint> vendorNpcIds)
    {
        if (!TryGetDataShareLocations(out var dataShare) || dataShare == null)
        {
            return [];
        }

        var covered = new HashSet<uint>();
        foreach (var npcId in vendorNpcIds)
        {
            if (!dataShare.TryGetValue(npcId, out var locations))
            {
                continue;
            }

            foreach (var location in locations)
            {
                if (location.Item3 > 0)
                {
                    covered.Add(npcId);
                    break;
                }
            }
        }

        return covered;
    }

    public static void ReloadAsync()
    {
        lock (BuildLock)
        {
            if (!_initializing && _lastVendorNpcIds.Count > 0)
            {
                StartBuild();
            }
        }
    }

    public static VendorNpcLocation? TryGetFirstLocation(uint npcId)
        => _locations.TryGetValue(npcId, out var list) && list.Count > 0 ? list[0] : null;

    public static IReadOnlyList<VendorNpcLocation> GetLocations(uint npcId)
        => _locations.TryGetValue(npcId, out var list)
            ? list
            : Array.Empty<VendorNpcLocation>();


    private static void StartBuild()
    {
        _initialized = false;
        _initializing = true;
        _lastBuildAttemptUtc = DateTime.UtcNow;
        _lastDataShareCheckTick = Environment.TickCount64;
        var npcIds = _lastVendorNpcIds;
        Task.Run(() => Build(npcIds));
    }

    private static void Build(IReadOnlySet<uint> vendorNpcIds)
    {
        var success = false;
        try
        {
            var residentSheet = Dalamud.GameData.GetExcelSheet<ENpcResident>();
            var mapSheet = Dalamud.GameData.GetExcelSheet<Map>();
            if (residentSheet == null)
            {
                GatherBuddy.Log.Warning("[VendorNpcLocationCache] ENpcResident sheet unavailable; deferring location cache build");
                return;
            }

            if (mapSheet == null)
            {
                GatherBuddy.Log.Warning("[VendorNpcLocationCache] Map sheet unavailable; deferring location cache build");
                return;
            }

            var result = new Dictionary<uint, List<VendorNpcLocation>>();
            var npcNames = new Dictionary<uint, string>();
            var dataShareCoveredNpcIds = GetDataShareCoveredNpcIds(vendorNpcIds);

            foreach (var npc in residentSheet)
            {
                if (!vendorNpcIds.Contains(npc.RowId))
                {
                    continue;
                }

                var name = npc.Singular.ExtractText();
                if (!string.IsNullOrWhiteSpace(name))
                {
                    npcNames[npc.RowId] = name;
                }
            }

            var dataShareFirst = GatherBuddy.Config.VendorNpcLocationsDataShareFirst;

            if (dataShareFirst)
            {
                ResolveFromDataShare(result, vendorNpcIds, npcNames, mapSheet);
                ResolveFromLevelSheet(result, vendorNpcIds, npcNames, mapSheet);
                ResolveFromSupplementalNpcPlaces(result, vendorNpcIds, npcNames, mapSheet);
                ResolveFromLgb(result, vendorNpcIds, npcNames, mapSheet, "planevent.lgb");
            }
            else
            {
                ResolveFromLgb(result, vendorNpcIds, npcNames, mapSheet, "planevent.lgb");
                ResolveFromLevelSheet(result, vendorNpcIds, npcNames, mapSheet);
                ResolveFromSupplementalNpcPlaces(result, vendorNpcIds, npcNames, mapSheet);
                ResolveFromDataShare(result, vendorNpcIds, npcNames, mapSheet);
            }
            ResolveFromLgb(result, GetNpcIdsWithoutHeight(result, vendorNpcIds), npcNames, mapSheet, "planner.lgb");
            ResolveFromKnownNpcOverrides(result, vendorNpcIds, npcNames, mapSheet);

            _locations = result;
            _lastDataShareCoveredNpcIds = dataShareCoveredNpcIds;

            var resolvedCount = CountResolvedNpcIds(result, vendorNpcIds, mapSheet);
            GatherBuddy.Log.Debug($"[VendorNpcLocationCache] Final: {resolvedCount}/{vendorNpcIds.Count} vendor NPCs resolved");
            LogUnresolvedNpcSample(result, vendorNpcIds, npcNames, mapSheet);

            success = true;
        }
        catch (Exception ex)
        {
            GatherBuddy.Log.Warning($"[VendorNpcLocationCache] Build failed: {ex.Message}");
        }
        finally
        {
            lock (BuildLock)
            {
                if (success)
                {
                    Interlocked.Increment(ref _revision);
                }

                if (success && !ReferenceEquals(_lastVendorNpcIds, vendorNpcIds))
                {
                    GatherBuddy.Log.Debug($"[VendorNpcLocationCache] Vendor NPC set changed during build ({vendorNpcIds.Count} -> {_lastVendorNpcIds.Count}), rebuilding location cache");
                    StartBuild();
                }
                else
                {
                    _initialized = success;
                    _initializing = false;
                    if (!success)
                    {
                        GatherBuddy.Log.Debug("[VendorNpcLocationCache] Vendor NPC location cache is still uninitialized and will retry when requested");
                    }
                }
            }
        }
    }

    private static bool ResolveFromDataShare(
        Dictionary<uint, List<VendorNpcLocation>> result,
        IReadOnlySet<uint> vendorNpcIds,
        IReadOnlyDictionary<uint, string> npcNames,
        ExcelSheet<Map> mapSheet)
    {
        if (!TryGetDataShareLocations(out var dataShare) || dataShare == null)
        {
            return false;
        }

        var pendingNpcIds = GetPendingNpcIds(result, vendorNpcIds, npcNames, mapSheet);
        if (pendingNpcIds.Count == 0)
        {
            return true;
        }

        var before = CountResolvedNpcIds(result, vendorNpcIds, mapSheet);

        foreach (var npcId in pendingNpcIds)
        {
            if (!dataShare.TryGetValue(npcId, out var locations))
            {
                continue;
            }

            if (!npcNames.TryGetValue(npcId, out var name))
            {
                continue;
            }

            var orderedLocations = new List<Tuple<uint, uint, uint, double, double, bool>>();
            foreach (var location in locations)
            {
                if (location.Item3 > 0)
                {
                    orderedLocations.Add(location);
                }
            }

            orderedLocations.StableSort(static (a, b) =>
            {
                var cmp = b.Item6.CompareTo(a.Item6);
                if (cmp == 0)
                {
                    cmp = a.Item3.CompareTo(b.Item3);
                }

                if (cmp == 0)
                {
                    cmp = a.Item1.CompareTo(b.Item1);
                }

                if (cmp == 0)
                {
                    cmp = a.Item4.CompareTo(b.Item4);
                }

                return cmp != 0 ? cmp : a.Item5.CompareTo(b.Item5);
            });

            foreach (var location in orderedLocations)
            {
                var vendorLocation = TryCreateDataShareLocation(npcId, name, location, mapSheet);
                if (vendorLocation == null)
                {
                    continue;
                }

                AddLocation(result, vendorLocation, mapSheet);
            }
        }

        GatherBuddy.Log.Debug($"[VendorNpcLocationCache] DataShare pass resolved {CountResolvedNpcIds(result, vendorNpcIds, mapSheet) - before} NPCs");
        return true;
    }

    private static VendorNpcLocation? TryCreateDataShareLocation(
        uint npcId,
        string name,
        Tuple<uint, uint, uint, double, double, bool> location,
        ExcelSheet<Map> mapSheet)
    {
        if (location.Item6)
        {
            return TryCreateConvertedMapLocation(npcId, name, location.Item3, location.Item1, (float)location.Item4, (float)location.Item5, mapSheet, VendorNpcLocationSource.DataShare);
        }

        return new VendorNpcLocation(npcId, name, location.Item3, location.Item1, new Vector3((float)location.Item4, 0f, (float)location.Item5), VendorNpcLocationSource.DataShare);
    }

    private static float ConvertMapCoordToWorldCoord(float mapCoord, uint sizeFactor, int offset)
    {
        const double factor = 0.019999999552965164d;
        return sizeFactor == 0
            ? 0f
            : (float)((mapCoord - 1.0d - factor * offset - 2048.0d / sizeFactor) / factor);
    }

    private static float ConvertWorldCoordToMapCoord(float worldCoord, uint sizeFactor, int offset)
    {
        const double factor = 0.019999999552965164d;
        return sizeFactor == 0
            ? 0f
            : (float)(factor * offset + 2048.0d / sizeFactor + factor * worldCoord + 1.0d);
    }

    private static bool TryGetMapCoordinates(VendorNpcLocation location, ExcelSheet<Map> mapSheet, out Vector2 mapCoordinates)
    {
        if (!mapSheet.TryGetRow(location.MapRowId, out var map))
        {
            mapCoordinates = default;
            return false;
        }

        mapCoordinates = new Vector2(
            ConvertWorldCoordToMapCoord(location.Position.X, map.SizeFactor, map.OffsetX),
            ConvertWorldCoordToMapCoord(location.Position.Z, map.SizeFactor, map.OffsetY));
        return true;
    }

    private static bool IsLikelyValidMapCoordinate(float value)
        => value is >= 0f and <= 50f;

    private static float GetCoordinateOverflow(float value)
        => value < 0f ? -value : value > 50f ? value - 50f : 0f;

    private static bool IsUsableLocation(VendorNpcLocation location, ExcelSheet<Map> mapSheet)
    {
        if (!TryGetMapCoordinates(location, mapSheet, out var mapCoordinates))
        {
            return true;
        }

        return IsLikelyValidMapCoordinate(mapCoordinates.X)
            && IsLikelyValidMapCoordinate(mapCoordinates.Y);
    }

    private static float GetLocationOverflow(VendorNpcLocation location, ExcelSheet<Map> mapSheet)
    {
        if (!TryGetMapCoordinates(location, mapSheet, out var mapCoordinates))
        {
            return 0f;
        }

        return GetCoordinateOverflow(mapCoordinates.X) + GetCoordinateOverflow(mapCoordinates.Y);
    }

    private static bool HasUsableLocation(IReadOnlyCollection<VendorNpcLocation> locations, ExcelSheet<Map> mapSheet)
    {
        foreach (var location in locations)
        {
            if (IsUsableLocation(location, mapSheet))
            {
                return true;
            }
        }

        return false;
    }

    private static void SortLocations(List<VendorNpcLocation> locations, ExcelSheet<Map> mapSheet)
    {
        if (locations.Count <= 1)
        {
            return;
        }

        var keyed = new (VendorNpcLocation Location, int Usable, int Route, int Source, float Overflow, int Index)[locations.Count];
        for (var i = 0; i < keyed.Length; i++)
        {
            var location = locations[i];
            keyed[i] = (location, IsUsableLocation(location, mapSheet) ? 0 : 1, GetLocationRoutePriority(location),
                GetLocationSourcePriority(location, mapSheet), GetLocationOverflow(location, mapSheet), i);
        }

        Array.Sort(keyed, static (a, b) =>
        {
            var cmp = a.Usable.CompareTo(b.Usable);
            if (cmp == 0)
            {
                cmp = a.Route.CompareTo(b.Route);
            }

            if (cmp == 0)
            {
                cmp = a.Source.CompareTo(b.Source);
            }

            if (cmp == 0)
            {
                cmp = a.Overflow.CompareTo(b.Overflow);
            }

            if (cmp == 0)
            {
                cmp = a.Location.TerritoryId.CompareTo(b.Location.TerritoryId);
            }

            if (cmp == 0)
            {
                cmp = GetLocationHeightPriority(a.Location).CompareTo(GetLocationHeightPriority(b.Location));
            }

            if (cmp == 0)
            {
                cmp = a.Location.MapRowId.CompareTo(b.Location.MapRowId);
            }

            return cmp != 0 ? cmp : a.Index.CompareTo(b.Index);
        });

        for (var i = 0; i < keyed.Length; i++)
        {
            locations[i] = keyed[i].Location;
        }
    }

    private static void ResolveFromLevelSheet(
        Dictionary<uint, List<VendorNpcLocation>> result,
        IReadOnlySet<uint> vendorNpcIds,
        IReadOnlyDictionary<uint, string> npcNames,
        ExcelSheet<Map> mapSheet)
    {
        var candidateNpcIds = new HashSet<uint>();
        foreach (var id in vendorNpcIds)
        {
            if (npcNames.ContainsKey(id))
            {
                candidateNpcIds.Add(id);
            }
        }

        if (candidateNpcIds.Count == 0)
        {
            return;
        }

        var levelSheet = Dalamud.GameData.GetExcelSheet<Level>();
        if (levelSheet == null)
        {
            GatherBuddy.Log.Debug("[VendorNpcLocationCache] Level sheet unavailable for fallback location lookup");
            return;
        }

        var before = CountResolvedNpcIds(result, vendorNpcIds, mapSheet);
        foreach (var level in levelSheet)
        {
            var npcId = level.Object.RowId;
            if (npcId is <= 1000000 or >= 11000000)
            {
                continue;
            }

            if (!candidateNpcIds.Contains(npcId))
            {
                continue;
            }

            if (!npcNames.TryGetValue(npcId, out var name))
            {
                continue;
            }

            var territoryId = level.Territory.RowId;
            var mapRowId = level.Map.RowId != 0
                ? level.Map.RowId
                : level.Territory.ValueNullable?.Map.RowId ?? 0;
            if (mapRowId == 0 && territoryId != 0)
            {
                mapRowId = GetMapRowIdByTerritoryTypeAndMapIndex(territoryId, (sbyte)0, mapSheet);
            }

            AddLocation(result, new VendorNpcLocation(npcId, name, territoryId, mapRowId, new Vector3(level.X, level.Y, level.Z), VendorNpcLocationSource.Level), mapSheet);
        }

        GatherBuddy.Log.Debug($"[VendorNpcLocationCache] Level sheet pass resolved {CountResolvedNpcIds(result, vendorNpcIds, mapSheet) - before} NPCs");
    }

    private static void ResolveFromSupplementalNpcPlaces(
        Dictionary<uint, List<VendorNpcLocation>> result,
        IReadOnlySet<uint> vendorNpcIds,
        IReadOnlyDictionary<uint, string> npcNames,
        ExcelSheet<Map> mapSheet)
    {
        var pendingNpcIds = GetPendingNpcIds(result, vendorNpcIds, npcNames, mapSheet);
        if (pendingNpcIds.Count == 0)
        {
            return;
        }

        if (!TryLoadSupplementalNpcPlaces(out var npcPlaces) || npcPlaces.Count == 0)
        {
            GatherBuddy.Log.Debug("[VendorNpcLocationCache] ENpcPlace supplemental data unavailable for fallback lookup");
            return;
        }

        var before = CountResolvedNpcIds(result, vendorNpcIds, mapSheet);
        foreach (var npcPlace in npcPlaces)
        {
            var npcId = npcPlace.ENpcResidentId;
            if (!pendingNpcIds.Contains(npcId))
            {
                continue;
            }

            if (!npcNames.TryGetValue(npcId, out var name))
            {
                continue;
            }

            var territory = npcPlace.TerritoryType.ValueNullable;
            if (territory == null)
            {
                continue;
            }

            var mapRowId = territory.Value.Map.RowId != 0
                ? territory.Value.Map.RowId
                : GetMapRowIdByTerritoryTypeAndMapIndex(territory.Value.RowId, (sbyte)0, mapSheet);
            var vendorLocation = TryCreateConvertedMapLocation(
                npcId,
                name,
                territory.Value.RowId,
                mapRowId,
                npcPlace.Position.X,
                npcPlace.Position.Y,
                mapSheet,
                VendorNpcLocationSource.Supplemental);
            if (vendorLocation == null)
            {
                continue;
            }

            AddLocation(result, vendorLocation, mapSheet);
        }

        GatherBuddy.Log.Debug($"[VendorNpcLocationCache] ENpcPlace supplemental pass resolved {CountResolvedNpcIds(result, vendorNpcIds, mapSheet) - before} NPCs");
    }

    private static void ResolveFromLgb(
        Dictionary<uint, List<VendorNpcLocation>> result,
        IReadOnlySet<uint> vendorNpcIds,
        IReadOnlyDictionary<uint, string> npcNames,
        ExcelSheet<Map> mapSheet,
        string fileName)
    {
        var candidateNpcIds = new HashSet<uint>();
        foreach (var id in vendorNpcIds)
        {
            if (npcNames.ContainsKey(id))
            {
                candidateNpcIds.Add(id);
            }
        }

        if (candidateNpcIds.Count == 0)
        {
            return;
        }

        var territorySheet = Dalamud.GameData.GetExcelSheet<TerritoryType>();
        if (territorySheet == null)
        {
            GatherBuddy.Log.Debug("[VendorNpcLocationCache] TerritoryType sheet unavailable for LGB lookup");
            return;
        }

        var before = CountResolvedNpcIds(result, vendorNpcIds, mapSheet);
        foreach (var territory in territorySheet)
        {
            try
            {
                var bg = territory.Bg.ExtractText();
                if (string.IsNullOrEmpty(bg))
                {
                    continue;
                }

                var levelIdx = bg.IndexOf("/level/", StringComparison.Ordinal);
                if (levelIdx < 0)
                {
                    continue;
                }

                var lgb = LoadLgbFile($"bg/{bg.Substring(0, levelIdx + 1)}level/{fileName}");
                if (lgb == null)
                {
                    continue;
                }

                for (var layerIndex = 0; layerIndex < lgb.Layers.Length; layerIndex++)
                {
                    var layer = lgb.Layers[layerIndex];
                    var layerSetId = layer.LayerSetReferences.Length != 0
                        ? layer.LayerSetReferences[0].LayerSetId
                        : (uint?)null;
                    var mapRowId = GetMapRowIdForLayer(territory, layerSetId, (uint)layerIndex + 1, mapSheet);

                    foreach (var obj in layer.InstanceObjects)
                    {
                        if (obj.AssetType != LayerEntryType.EventNPC)
                        {
                            continue;
                        }

                        var npcId = ((LayerCommon.ENPCInstanceObject)obj.Object).ParentData.ParentData.BaseId;
                        if (!candidateNpcIds.Contains(npcId))
                        {
                            continue;
                        }

                        if (!npcNames.TryGetValue(npcId, out var name))
                        {
                            continue;
                        }

                        var position = new Vector3(
                            obj.Transform.Translation.X,
                            obj.Transform.Translation.Y,
                            obj.Transform.Translation.Z);
                        AddLocation(result, new VendorNpcLocation(npcId, name, territory.RowId, mapRowId, position, VendorNpcLocationSource.Lgb), mapSheet);
                    }
                }
            }
            catch
            {
            }
        }

        GatherBuddy.Log.Debug($"[VendorNpcLocationCache] {fileName} pass resolved {CountResolvedNpcIds(result, vendorNpcIds, mapSheet) - before} NPCs");
    }

    private static LgbFile? LoadLgbFile(string path)
    {
        var file = Dalamud.GameData.GetFile(path);
        return file != null
            && file.Data.Length >= LgbLayerChunkIdOffset + 4
            && file.Data.AsSpan(LgbLayerChunkIdOffset, 4).SequenceEqual("LGP1"u8)
                ? Dalamud.GameData.GetFile<LgbFile>(path)
                : null;
    }

    private static void ResolveFromKnownNpcOverrides(
        Dictionary<uint, List<VendorNpcLocation>> result,
        IReadOnlySet<uint> vendorNpcIds,
        IReadOnlyDictionary<uint, string> npcNames,
        ExcelSheet<Map> mapSheet)
    {
        var pendingNpcIds = GetPendingNpcIds(result, vendorNpcIds, npcNames, mapSheet);
        if (pendingNpcIds.Count == 0)
        {
            return;
        }

        foreach (var npcId in pendingNpcIds)
        {
            var vendorLocation = TryCreateKnownOverrideLocation(npcId, npcNames, mapSheet);
            if (vendorLocation == null)
            {
                continue;
            }

            AddLocation(result, vendorLocation, mapSheet);
        }
    }

    private static HashSet<uint> GetNpcIdsWithoutHeight(IReadOnlyDictionary<uint, List<VendorNpcLocation>> result, IReadOnlySet<uint> vendorNpcIds)
    {
        var npcIds = new HashSet<uint>();
        foreach (var id in vendorNpcIds)
        {
            if (!result.TryGetValue(id, out var locations) || locations.Count == 0 || GetLocationHeightPriority(locations[0]) != 0)
            {
                npcIds.Add(id);
            }
        }

        return npcIds;
    }

    private static HashSet<uint> GetPendingNpcIds(
        IReadOnlyDictionary<uint, List<VendorNpcLocation>> result,
        IReadOnlySet<uint> vendorNpcIds,
        IReadOnlyDictionary<uint, string> npcNames,
        ExcelSheet<Map> mapSheet)
    {
        var pending = new HashSet<uint>();
        foreach (var id in vendorNpcIds)
        {
            if (npcNames.ContainsKey(id)
                && (!result.TryGetValue(id, out var existingLocations) || !HasUsableLocation(existingLocations, mapSheet)))
            {
                pending.Add(id);
            }
        }

        return pending;
    }

    private static int CountResolvedNpcIds(
        IReadOnlyDictionary<uint, List<VendorNpcLocation>> result,
        IEnumerable<uint> vendorNpcIds,
        ExcelSheet<Map> mapSheet)
    {
        var count = 0;
        foreach (var id in vendorNpcIds)
        {
            if (result.TryGetValue(id, out var locations) && HasUsableLocation(locations, mapSheet))
            {
                count++;
            }
        }

        return count;
    }

    private static void LogUnresolvedNpcSample(
        IReadOnlyDictionary<uint, List<VendorNpcLocation>> result,
        IReadOnlySet<uint> vendorNpcIds,
        IReadOnlyDictionary<uint, string> npcNames,
        ExcelSheet<Map> mapSheet)
    {
        var unresolvedNpcIds = new List<uint>();
        foreach (var id in vendorNpcIds)
        {
            if (!result.TryGetValue(id, out var locations) || !HasUsableLocation(locations, mapSheet))
            {
                unresolvedNpcIds.Add(id);
            }
        }

        if (unresolvedNpcIds.Count == 0)
        {
            return;
        }

        var sample = new List<string>(System.Math.Min(10, unresolvedNpcIds.Count));
        for (var i = 0; i < unresolvedNpcIds.Count && i < 10; i++)
        {
            var id = unresolvedNpcIds[i];
            sample.Add(npcNames.TryGetValue(id, out var name) ? $"{name} [{id}]" : id.ToString());
        }

        var suffix = unresolvedNpcIds.Count > sample.Count ? ", ..." : string.Empty;
        GatherBuddy.Log.Debug($"[VendorNpcLocationCache] Unresolved after all passes: {unresolvedNpcIds.Count}/{vendorNpcIds.Count} ({string.Join(", ", sample)}{suffix})");
    }

    private static bool AddLocation(
        Dictionary<uint, List<VendorNpcLocation>> result,
        VendorNpcLocation location,
        ExcelSheet<Map> mapSheet)
    {
        location = ApplyKnownLocationOverrides(location, mapSheet);
        if (!result.TryGetValue(location.NpcId, out var list))
        {
            result[location.NpcId] = list = [];
        }

        for (var i = 0; i < list.Count; i++)
        {
            if (!AreLocationsEquivalent(list[i], location, mapSheet))
            {
                continue;
            }

            if (ShouldReplaceEquivalentLocation(list[i], location, mapSheet))
            {
                list[i] = location;
                SortLocations(list, mapSheet);
                return true;
            }

            return false;
        }

        list.Add(location);
        SortLocations(list, mapSheet);
        return true;
    }

    private static bool AreLocationsEquivalent(
        VendorNpcLocation left,
        VendorNpcLocation right,
        ExcelSheet<Map> mapSheet)
    {
        if (left.NpcId != right.NpcId || left.TerritoryId != right.TerritoryId || left.MapRowId != right.MapRowId)
        {
            return false;
        }

        if (Vector3.DistanceSquared(left.Position, right.Position) <= 0.25f)
        {
            return true;
        }

        if (!TryGetMapCoordinates(left, mapSheet, out var leftMapCoordinates)
         || !TryGetMapCoordinates(right, mapSheet, out var rightMapCoordinates))
        {
            return false;
        }

        return (int)leftMapCoordinates.X == (int)rightMapCoordinates.X
            && (int)leftMapCoordinates.Y == (int)rightMapCoordinates.Y;
    }

    private static VendorNpcLocation? TryCreateConvertedMapLocation(
        uint npcId,
        string name,
        uint territoryId,
        uint mapRowId,
        float mapX,
        float mapY,
        ExcelSheet<Map> mapSheet,
        VendorNpcLocationSource source)
    {
        if (mapRowId == 0 || !mapSheet.TryGetRow(mapRowId, out var map))
        {
            return null;
        }

        return new VendorNpcLocation(
            npcId,
            name,
            territoryId,
            mapRowId,
            new Vector3(
                ConvertMapCoordToWorldCoord(mapX, map.SizeFactor, map.OffsetX),
                0f,
                ConvertMapCoordToWorldCoord(mapY, map.SizeFactor, map.OffsetY)),
            source);
    }

    private static uint GetMapRowIdForLayer(TerritoryType territory, uint? layerSetId, uint fallbackLayerIndex, ExcelSheet<Map> mapSheet)
    {

        var layerIndex = layerSetId ?? fallbackLayerIndex;
        var mapRowId = GetMapRowIdAtLayerIndex(territory.RowId, layerIndex, mapSheet);
        if (mapRowId != 0)
        {
            return mapRowId;
        }

        if (territory.Map.RowId != 0)
        {
            return territory.Map.RowId;
        }

        return GetMapRowIdByTerritoryTypeAndMapIndex(territory.RowId, (sbyte)0, mapSheet);
    }

    private static uint GetMapRowIdAtLayerIndex(uint territoryTypeId, uint layerIndex, ExcelSheet<Map> mapSheet)
    {
        MapRowIdsByTerritoryAndLayerIndex.TryAdd(territoryTypeId, []);
        var cache = MapRowIdsByTerritoryAndLayerIndex[territoryTypeId];
        if (cache.TryGetValue(layerIndex, out var mapRowId))
        {
            return mapRowId;
        }

        mapRowId = GetMapRowIdByTerritoryTypeAndMapIndex(territoryTypeId, (sbyte)layerIndex, mapSheet);
        if (mapRowId == 0 && cache.Count > 0)
        {
            var maxLayer = 0u;
            foreach (var key in cache.Keys)
            {
                if (key > maxLayer)
                {
                    maxLayer = key;
                }
            }

            var actualLayer = (layerIndex - 1) % maxLayer + 1;
            if (cache.TryGetValue(actualLayer, out var existingMapRowId) && existingMapRowId != 0)
            {
                mapRowId = existingMapRowId;
            }
        }

        cache[layerIndex] = mapRowId;
        return mapRowId;
    }

    private static uint GetMapRowIdByTerritoryTypeAndMapIndex(uint territoryTypeId, sbyte mapIndex, ExcelSheet<Map> mapSheet)
    {
        if (_mapRowIdsByTerritoryAndMapIndex == null)
        {
            _mapRowIdsByTerritoryAndMapIndex = [];
            _mapRowCountsByTerritoryTypeId = [];
            foreach (var map in mapSheet)
            {
                _mapRowIdsByTerritoryAndMapIndex.TryAdd((map.TerritoryType.RowId, map.MapIndex), map.RowId);
                _mapRowCountsByTerritoryTypeId.TryAdd(map.TerritoryType.RowId, 0);
                _mapRowCountsByTerritoryTypeId[map.TerritoryType.RowId]++;
            }
        }

        if (_mapRowIdsByTerritoryAndMapIndex.TryGetValue((territoryTypeId, mapIndex), out var mapRowId))
        {
            return mapRowId;
        }

        return _mapRowIdsByTerritoryAndMapIndex.TryGetValue((territoryTypeId, (sbyte)0), out mapRowId)
            ? mapRowId
            : 0;
    }

    private static bool ShouldReplaceEquivalentLocation(VendorNpcLocation existing, VendorNpcLocation candidate, ExcelSheet<Map> mapSheet)
        => CompareLocationQuality(candidate, existing, mapSheet) < 0;

    private static VendorNpcLocation ApplyKnownLocationOverrides(VendorNpcLocation location, ExcelSheet<Map> mapSheet)
        => ApplyKnownTerritoryLocationOverrides(ApplyKnownNpcLocationOverrides(location), mapSheet);

    private static VendorNpcLocation? TryCreateKnownOverrideLocation(
        uint npcId,
        IReadOnlyDictionary<uint, string> npcNames,
        ExcelSheet<Map> mapSheet)
    {
        if (!KnownNpcLocationOverrides.TryGetValue(npcId, out var locationOverride))
        {
            return null;
        }

        if (!npcNames.TryGetValue(npcId, out var name))
        {
            return null;
        }

        var territoryId = locationOverride.TerritoryId ?? 0;
        if (territoryId == 0 || locationOverride.Position == null)
        {
            return null;
        }

        var mapRowId = locationOverride.MapRowId ?? GetMapRowIdByTerritoryTypeAndMapIndex(territoryId, (sbyte)0, mapSheet);
        return new VendorNpcLocation(
            npcId,
            name,
            territoryId,
            mapRowId,
            locationOverride.Position.Value,
            VendorNpcLocationSource.Override);
    }

    private static VendorNpcLocation ApplyKnownNpcLocationOverrides(VendorNpcLocation location)
    {
        if (!KnownNpcLocationOverrides.TryGetValue(location.NpcId, out var locationOverride))
        {
            return location;
        }

        var overriddenLocation = location with
        {
            TerritoryId = locationOverride.TerritoryId ?? location.TerritoryId,
            MapRowId = locationOverride.MapRowId ?? location.MapRowId,
            Position = locationOverride.Position ?? location.Position,
            Source = VendorNpcLocationSource.Override,
        };
        return overriddenLocation;
    }

    private static VendorNpcLocation ApplyKnownTerritoryLocationOverrides(VendorNpcLocation location, ExcelSheet<Map> mapSheet)
        => location.TerritoryId switch
        {
            EulmoreTerritoryId => ApplyEulmoreLocationOverride(location, mapSheet),
            _ => location,
        };

    private static VendorNpcLocation ApplyEulmoreLocationOverride(VendorNpcLocation location, ExcelSheet<Map> mapSheet)
    {
        if (location.Position.Y < EulmoreUpperLevelMinY)
        {
            return location;
        }

        var upperMapRowId = GetHighestMapIndexMapRowId(location.TerritoryId, mapSheet);
        if (upperMapRowId == 0)
        {
            return location;
        }

        var overriddenLocation = location with
        {
            MapRowId = upperMapRowId,
            Source = VendorNpcLocationSource.Override,
        };
        return overriddenLocation;
    }

    private static uint GetHighestMapIndexMapRowId(uint territoryTypeId, ExcelSheet<Map> mapSheet)
    {
        if (HighestMapIndexMapRowIdsByTerritoryTypeId.TryGetValue(territoryTypeId, out var mapRowId))
        {
            return mapRowId;
        }

        mapRowId = 0;
        var bestMapIndex = sbyte.MinValue;
        var found = false;
        foreach (var map in mapSheet)
        {
            if (map.TerritoryType.RowId != territoryTypeId)
            {
                continue;
            }

            if (!found || map.MapIndex > bestMapIndex || (map.MapIndex == bestMapIndex && map.RowId > mapRowId))
            {
                found = true;
                bestMapIndex = map.MapIndex;
                mapRowId = map.RowId;
            }
        }

        HighestMapIndexMapRowIdsByTerritoryTypeId[territoryTypeId] = mapRowId;
        return mapRowId;
    }

    private static int CompareLocationQuality(VendorNpcLocation left, VendorNpcLocation right, ExcelSheet<Map> mapSheet)
    {
        var usabilityComparison = GetLocationUsabilityPriority(left, mapSheet).CompareTo(GetLocationUsabilityPriority(right, mapSheet));
        if (usabilityComparison != 0)
        {
            return usabilityComparison;
        }

        var routeComparison = GetLocationRoutePriority(left).CompareTo(GetLocationRoutePriority(right));
        if (routeComparison != 0)
        {
            return routeComparison;
        }

        var sourceComparison = GetLocationSourcePriority(left, mapSheet).CompareTo(GetLocationSourcePriority(right, mapSheet));
        if (sourceComparison != 0)
        {
            return sourceComparison;
        }

        var heightComparison = GetLocationHeightPriority(left).CompareTo(GetLocationHeightPriority(right));
        if (heightComparison != 0)
        {
            return heightComparison;
        }

        return GetLocationOverflow(left, mapSheet).CompareTo(GetLocationOverflow(right, mapSheet));
    }

    private static int GetLocationUsabilityPriority(VendorNpcLocation location, ExcelSheet<Map> mapSheet)
        => IsUsableLocation(location, mapSheet) ? 0 : 1;
    private static int GetLocationRoutePriority(VendorNpcLocation location)
        => VendorNavigator.GetPrimaryRouteAetheryteId(location.TerritoryId, location.Position) != 0 ? 0 : 1;

    private static int GetLocationHeightPriority(VendorNpcLocation location)
        => MathF.Abs(location.Position.Y) > 0.01f ? 0 : 1;

    private static int GetLocationSourcePriority(VendorNpcLocation location, ExcelSheet<Map> mapSheet)
    {
        if (!HasMultipleMapRows(location.TerritoryId, mapSheet))
        {
            return 0;
        }

        return location.Source switch
        {
            VendorNpcLocationSource.Override => 0,
            VendorNpcLocationSource.Level => 1,
            VendorNpcLocationSource.Lgb => 2,
            VendorNpcLocationSource.DataShare => 3,
            VendorNpcLocationSource.Supplemental => 4,
            _ => 5,
        };
    }

    private static bool HasMultipleMapRows(uint territoryTypeId, ExcelSheet<Map> mapSheet)
    {
        if (_mapRowCountsByTerritoryTypeId == null)
        {
            var counts = new Dictionary<uint, int>();
            foreach (var map in mapSheet)
            {
                var territoryId = map.TerritoryType.RowId;
                counts[territoryId] = counts.TryGetValue(territoryId, out var existing) ? existing + 1 : 1;
            }

            _mapRowCountsByTerritoryTypeId = counts;
        }

        return _mapRowCountsByTerritoryTypeId.TryGetValue(territoryTypeId, out var count) && count > 1;
    }

    private static bool TryLoadSupplementalNpcPlaces(out List<ENpcPlace> npcPlaces)
    {
        lock (SupplementalNpcPlacesLock)
        {
            if (!_supplementalNpcPlacesLoaded)
            {
                _supplementalNpcPlacesLoaded = true;
                try
                {
                    var gameData = Dalamud.GameData.GameData;
                    _supplementalNpcPlaces = CsvLoader.LoadResource<ENpcPlace>(
                        CsvLoader.ENpcPlaceResourceName,
                        true,
                        out var failedLines,
                        out var exceptions,
                        gameData,
                        gameData.Options.DefaultExcelLanguage);

                    if (exceptions.Count != 0)
                    {
                        GatherBuddy.Log.Warning($"[VendorNpcLocationCache] ENpcPlace supplemental load reported {exceptions.Count} parser exceptions");
                    }

                    if (failedLines.Count != 0)
                    {
                        GatherBuddy.Log.Warning($"[VendorNpcLocationCache] ENpcPlace supplemental load failed on {failedLines.Count} lines");
                    }
                }
                catch (Exception ex)
                {
                    _supplementalNpcPlaces = [];
                    GatherBuddy.Log.Warning($"[VendorNpcLocationCache] Failed to load ENpcPlace supplemental data: {ex.Message}");
                }
            }

            npcPlaces = _supplementalNpcPlaces ?? [];
            return npcPlaces.Count > 0;
        }
    }
}
