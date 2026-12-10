using GatherBuddy.Classes;
using GatherBuddy.Config;
using GatherBuddy.Enums;
using GatherBuddy.Interfaces;
using GatherBuddy.SeFunctions;
using GatherBuddy.Time;
using Lumina.Excel.Sheets;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using FishingSpot = GatherBuddy.Classes.FishingSpot;
using GatheringType = GatherBuddy.Enums.GatheringType;

namespace GatherBuddy.Plugin;

public sealed class UptimeCache(UptimeManager manager) : IDisposable
{
    private readonly CancellationTokenSource _cancel = new();
    private readonly Dictionary<int, CacheObject> _cache = [];
    private Task? _updateTask;

    private class CacheObject
    {
        public readonly ConcurrentQueue<TimeInterval> NewUptimes = [];
        public readonly List<TimeInterval> CurrentUptimes = [];
        public bool IsInRequest;
    }

    public IReadOnlyList<TimeInterval> GetUpcomingUptimes(IGatherable item, ushort count)
    {
        if (item.InternalLocationId <= 0)
        {
            return [];
        }

        var now = GatherBuddy.Time.ServerTime;
        if (!_cache.TryGetValue(item.InternalLocationId, out var cache))
        {
            cache = new CacheObject();
            _cache.Add(item.InternalLocationId, cache);
        }

        while (cache.NewUptimes.TryDequeue(out var newInterval))
        {
            cache.CurrentUptimes.Add(newInterval);
        }

        var outdatedIntervalIndex = cache.CurrentUptimes.FindIndex(i => i.End <= now);
        if (outdatedIntervalIndex >= 0)
        {
            cache.CurrentUptimes.RemoveRange(0, outdatedIntervalIndex + 1);
        }

        if (cache.CurrentUptimes.Count < count && !cache.IsInRequest)
        {
            cache.IsInRequest = true;
            var requestCount = count - cache.CurrentUptimes.Count;
            var requestTime = cache.CurrentUptimes.Count > 0 ? cache.CurrentUptimes[^1].End : now;
            lock (this)
            {
                if (_updateTask is null || _updateTask.IsCompleted)
                {
                    _updateTask = Task.Run(
                        () => UpdateCache(cache, item, requestCount, requestTime), _cancel.Token);
                }
                else
                {
                    _updateTask = _updateTask.ContinueWith(_ => UpdateCache(cache, item, requestCount, requestTime), _cancel.Token);
                }
            }
        }

        return cache.CurrentUptimes;
    }

    private void UpdateCache(CacheObject cache, IGatherable item, int count, TimeStamp from)
    {
        try
        {
            while (count-- > 0)
            {
                var (_, time) = manager.NextUptime(item, from);
                if (time.Equals(TimeInterval.Never) || time.Equals(TimeInterval.Always) || time.Equals(TimeInterval.Invalid))
                {
                    break;
                }

                cache.NewUptimes.Enqueue(time);
                from = time.End;
            }
        }
        finally
        {
            cache.IsInRequest = false;
        }
    }

    public void Dispose()
        => _cancel.Cancel();
}

public class UptimeManager : IDisposable
{
    // We only cache the best uptime regarding current server time and corresponding location per item.
    public readonly IGatherable[] TimedGatherables;
    private readonly (ILocation Location, TimeInterval Interval)[] _bestUptime;
    private readonly (ILocation Location, uint Reset)[] _bestLocation;
    private uint _lastReset = 1;
    private uint _currentTerritory;
    private ushort _aetherStreamX;
    private ushort _aetherStreamY;
    private ushort _aetherPlane;
    private UptimeCache _upcomingCache;

    public event Action<IGatherable>? UptimeChange;

    public IReadOnlyList<TimeInterval> GetUpcomingUptimes(IGatherable item, ushort count)
        => _upcomingCache.GetUpcomingUptimes(item, count);

    public UptimeManager(GameData gameData)
    {
        _upcomingCache = new UptimeCache(this);
        // Set an array of available timed gatherables.
        TimedGatherables = new IGatherable[gameData.TimedGatherables];
        foreach (var gatherable in gameData.Gatherables.Values)
        {
            if (gatherable.InternalLocationId > 0)
            {
                TimedGatherables[gatherable.InternalLocationId - 1] = gatherable;
            }
        }

        foreach (var gatherable in gameData.Fishes.Values)
        {
            if (gatherable.InternalLocationId > 0)
            {
                TimedGatherables[gatherable.InternalLocationId - 1] = gatherable;
            }
        }

        // Ensures that any valid interval is better than this for the first update by setting them to Never.
        // +1 due to 0 being unused.
        _bestUptime = new (ILocation, TimeInterval)[gameData.TimedGatherables + 1];
        for (var i = 0; i < _bestUptime.Length; ++i)
        {
            _bestUptime[i] = (null!, TimeInterval.Never);
        }

        // No +1 due to just bit flipping negative values.
        _bestLocation = new (ILocation, uint)[gameData.MultiNodeGatherables];
        for (var i = 0; i < _bestLocation.Length; ++i)
        {
            _bestLocation[i] = (null!, 0);
        }

        SetCurrentTerritory((ushort)Dalamud.ClientState.TerritoryType);
        Dalamud.ClientState.TerritoryChanged += OnTerritoryChange;
    }

    public void ResetLocations()
        => _lastReset++;

    public void ResetModifiedUptimes()
    {
        _upcomingCache.Dispose();
        _upcomingCache = new UptimeCache(this);
        foreach (var gatherable in TimedGatherables)
        {
            if (gatherable is not Fish { HasOverridenData: true } fish)
            {
                continue;
            }

            var stopwatch = Stopwatch.StartNew();
            switch (fish.InternalLocationId)
            {
                case > 0:
                _bestUptime[fish.InternalLocationId] = (null!, TimeInterval.Never);
                break;
                case < 0:
                _bestLocation[~fish.InternalLocationId] = (null!, 0);
                break;
            }
        }
    }

    // Get the best location if nothing has reset locations,
    // otherwise update the best aetheryte and return that.
    private ILocation GetLocation(IGatherable item)
    {
        Debug.Assert(item.InternalLocationId < 0);

        var idx = ~item.InternalLocationId;
        var (loc, reset) = _bestLocation[idx];

        if (reset >= _lastReset)
        {
            return loc;
        }

        ILocation? closest = null;
        foreach (var location in item.Locations)
        {
            if (location is FishingSpot f && (!f.Spearfishing || !f.IsShadowNode)
             || location is GatheringNode n && n.Times.AlwaysUp())
            {
                closest = location;
                break;
            }
        }

        if (closest == null && item is Fish fish && fish.IsSpearFish)
        {
            var shadowSpot = fish.FishingSpots.Find(f => f.IsShadowNode);
            closest = shadowSpot?.ParentNode;
        }

        closest ??= FindClosestAetheryte(item) ?? FirstLocation(item);

        if (closest == null)
        {
            GatherBuddy.Log.Warning($"No valid location found for {item.Name[GatherBuddy.Language]}. Using fallback location.");
            var fallbackNodes = GatherBuddy.GameData.GatheringNodes.Values;
            var fallbackSpots = GatherBuddy.GameData.FishingSpots.Values;
            closest = fallbackNodes.Length > 0 ? fallbackNodes[0] : fallbackSpots.Length > 0 ? fallbackSpots[0] : null!;
        }

        _bestLocation[idx] = (closest, _lastReset);
        return closest;
    }

    private static ILocation? FirstLocation(IGatherable item)
        => item.Locations.Count > 0 ? item.Locations[0] : null;

    private static bool IsExcluded(IReadOnlyList<ILocation>? excludes, ILocation location)
    {
        if (excludes == null)
        {
            return false;
        }

        for (var i = 0; i < excludes.Count; ++i)
        {
            if (Equals(excludes[i], location))
            {
                return true;
            }
        }

        return false;
    }

    private void OnTerritoryChange(uint id)
        => SetCurrentTerritory(id);

    public void Dispose()
    {
        _upcomingCache.Dispose();
        Dalamud.ClientState.TerritoryChanged -= OnTerritoryChange;
        GC.SuppressFinalize(this);
    }

    // The best interval depends on current time. 
    // If both intervals have already started but not ended, choose the interval that ends later.
    // If only one has started, choose that, otherwise choose the earlier interval.
    // If the first interval has already ended, the second is better unchecked because then it does not matter.
    private static bool IntervalBetter(TimeInterval lhs, TimeInterval rhs, TimeStamp now)
    {
        if (lhs.End < now)
        {
            return true;
        }

        if (lhs.Start < now)
        {
            if (rhs.Start < now)
            {
                return rhs.End > lhs.End;
            }
            else
            {
                return false;
            }
        }

        if (rhs.Start < now)
        {
            return true;
        }

        return lhs.Start >= rhs.Start;
    }

    // Obtain the next uptime for a fish from now in a specific territory.
    private static TimeInterval GetUptime(Fish fish, Territory territory, TimeStamp now)
    {
        if (fish.OceanFish)
        {
            // Ocean fish timing is based on the real world time, not server time.
            return OceanUptime.GetOceanUptime(fish, now);
        }

        if (fish.FishRestrictions == FishRestrictions.Time)
        {
            return fish.Interval == RepeatingInterval.Always ? TimeInterval.Invalid : fish.Interval.NextRealUptime(now);
        }

        if (fish.FishRestrictions.HasFlag(FishRestrictions.Time) && fish.Interval == RepeatingInterval.Always)
        {
            return TimeInterval.Invalid;
        }

        if (fish.CurrentWeather.Length == 0 && fish.PreviousWeather.Length == 0)
        {
            return TimeInterval.Invalid;
        }

        if (fish.UmbralWeather.IsUmbral)
        {
            return TimeInterval.Always;
        }

        var wl = GatherBuddy.WeatherManager.RequestForecast(territory, fish.CurrentWeather, fish.PreviousWeather, fish.Interval, now);
        if (wl.Timestamp == TimeStamp.Epoch)
        {
            return TimeInterval.Invalid;
        }

        var end = GatherBuddy.WeatherManager.ExtendedDuration(territory, fish.CurrentWeather, fish.PreviousWeather, wl);
        var overlap = new TimeInterval(wl.Timestamp, end).FirstOverlap(fish.Interval);
        return overlap;
    }

    // Get the best uptime for a set of nodes and a specific time.
    // Can be used to only check Mining or Botanist nodes, too, by restricting the set.
    private static (ILocation?, TimeInterval) GetBestUptime(List<GatheringNode> nodes, TimeStamp now, IReadOnlyList<ILocation>? excludes = null,
        GatheringType? type = null)
    {
        var uptime = TimeInterval.Never;
        GatheringNode? n = null;
        foreach (var node in nodes)
        {
            if (type != null && node.GatheringType.ToGroup() != type || IsExcluded(excludes, node))
            {
                continue;
            }

            Debug.Assert(!node.Times.AlwaysUp());
            var time = node.Times.NextUptime(now);
            if (!IntervalBetter(uptime, time, now))
            {
                continue;
            }

            uptime = time;
            n = node;
        }

        return (n, uptime);
    }

    private static (ILocation?, TimeInterval) GetBestUptime(Fish f, List<FishingSpot> spots, TimeStamp now, IReadOnlyList<ILocation>? excludes = null)
    {
        var uptime = TimeInterval.Never;
        FishingSpot? s = null;
        foreach (var spot in spots)
        {
            if (IsExcluded(excludes, spot))
            {
                continue;
            }

            Debug.Assert(spot.Items.Contains(f));
            var time = GetUptime(f, spot.Territory, now);
            if (!IntervalBetter(uptime, time, now))
            {
                continue;
            }

            uptime = time;
            s = spot;
        }

        return (s, uptime);
    }

    // Check if the best uptime has not ended yet. If it has not, just return it.
    // If it has ended, compute the next best uptime and location and return that.
    private (ILocation, TimeInterval) UpdateUptime(IGatherable item)
    {
        var (loc, bestTime) = _bestUptime[item.InternalLocationId];
        if (loc == null || bestTime != TimeInterval.Invalid && bestTime.End < GatherBuddy.Time.ServerTime)
        {
            var stopwatch = Stopwatch.StartNew();
            switch (item)
            {
                case Gatherable g:
                (loc, bestTime) = GetBestUptime(g.NodeList, GatherBuddy.Time.ServerTime);
                break;
                case Fish f:
                (loc, bestTime) = GetBestUptime(f, f.FishingSpots, GatherBuddy.Time.ServerTime);
                break;
            }
            stopwatch.Stop();

            Debug.Assert(loc != null);
            _bestUptime[item.InternalLocationId] = (loc, bestTime);
            if (item is Fish fish && stopwatch.ElapsedMilliseconds >= 10)
            {
                GatherBuddy.Log.Debug($"[UptimeManager] Recomputed uptime for {fish.Name[GatherBuddy.Language]} in {stopwatch.ElapsedMilliseconds} ms ({fish.FishingSpots.Count} spots, result={bestTime}).");
            }

            UptimeChange?.Invoke(item);
        }

        return (loc, bestTime);
    }

    public (ILocation Location, TimeInterval Interval) BestLocation(IGatherable item)
        => item.InternalLocationId switch
        {
            > 0 => UpdateUptime(item),
            < 0 => (GetLocation(item), TimeInterval.Always),
            _ => (FirstLocation(item) ?? GatherBuddy.GameData.GatheringNodes.Values[0], TimeInterval.Always),
        };

    public static TimeInterval NextUptime(Fish fish, Territory territory, TimeStamp now)
    {
        // Always up
        if (fish.InternalLocationId <= 0)
        {
            return TimeInterval.Always;
        }


        // Some spectral ocean fish have time restrictions (handled specially in GetUptime)
        // and some non-spectral ocean fish have weather restrictions (not handled).
        // Skip all of them here, as they should be considered AlwaysUp instead of Invalid.
        if (!fish.OceanFish)
        {
            // Invalid
            if (fish.FishRestrictions.HasFlag(FishRestrictions.Time) && fish.Interval.AlwaysUp())
            {
                return TimeInterval.Invalid;
            }

            // Unknown
            if (fish.FishRestrictions.HasFlag(FishRestrictions.Weather) && fish.PreviousWeather.Length == 0 && fish.CurrentWeather.Length == 0)
            {
                return TimeInterval.Invalid;
            }
        }

        return GetUptime(fish, territory, now);
    }

    public (ILocation? Location, TimeInterval interval) NextUptime(IGatherable item, TimeStamp now, IReadOnlyList<ILocation>? excludes = null)
    {
        if (item.InternalLocationId == 0)
        {
            return (FirstLocation(item), TimeInterval.Always);
        }

        if (item.InternalLocationId < 0)
        {
            return (FindClosestAetheryte(item, null, excludes), TimeInterval.Always);
        }

        return item switch
        {
            Gatherable g => GetBestUptime(g.NodeList, now, excludes),
            Fish f => GetBestUptime(f, f.FishingSpots, now, excludes),
            _ => throw new ArgumentException(),
        };
    }

    public (ILocation? Location, TimeInterval interval) NextUptime(Gatherable item, GatheringType type, TimeStamp now,
        IReadOnlyList<ILocation>? excludes = null)
    {
        if (item.InternalLocationId == 0)
        {
            return (FirstLocation(item), TimeInterval.Always);
        }

        if (item.InternalLocationId < 0)
        {
            return (FindClosestAetheryte(item, type), TimeInterval.Always);
        }

        return GetBestUptime(item.NodeList, now, excludes, type);
    }


    // Tries to find the aetheryte with the lowest teleport cost that is available for this node.
    private ILocation? FindClosestAetheryteCost(IGatherable item, GatheringType? type = null, IReadOnlyList<ILocation>? excludes = null)
    {
        if (_currentTerritory == 0)
        {
            return FindClosestAetheryteTravel(item, type, excludes);
        }

        ILocation? closest = null;
        var closestDistance = 0;
        foreach (var location in item.Locations)
        {
            if (IsExcluded(excludes, location))
            {
                continue;
            }

            var matchesType = type == null
                ? location is FishingSpot || ((GatheringNode)location).Times.AlwaysUp()
                : location is GatheringNode n && n.GatheringType.ToGroup() == type;
            if (!matchesType
             || location.ClosestAetheryte == null
             || !Teleporter.IsAttuned(location.ClosestAetheryte.Id))
            {
                continue;
            }

            var distance = location.ClosestAetheryte.AetherDistance(_aetherStreamX, _aetherStreamY, _aetherPlane);
            if (closest == null || distance < closestDistance)
            {
                closest = location;
                closestDistance = distance;
            }
        }

        return closest;
    }

    // Tries to find the node with the closest available aetheryte in world distance.
    private static ILocation? FindClosestAetheryteTravel(IGatherable item, GatheringType? type = null,
        IReadOnlyList<ILocation>? excludes = null)
    {
        ILocation? closest = null;
        var closestDistance = 0;
        foreach (var location in item.Locations)
        {
            if (type != null && (location is not GatheringNode n || n.GatheringType.ToGroup() != type)
             || IsExcluded(excludes, location)
             || location.ClosestAetheryte == null
             || !Teleporter.IsAttuned(location.ClosestAetheryte.Id))
            {
                continue;
            }

            var distance = location.AetheryteDistance();
            if (closest == null || distance < closestDistance)
            {
                closest = location;
                closestDistance = distance;
            }
        }

        return closest;
    }

    private ILocation? FindClosestAetheryte(IGatherable item, GatheringType? type = null, IReadOnlyList<ILocation>? excludes = null)
        => GatherBuddy.Config.AetherytePreference switch
        {
            AetherytePreference.Distance => FindClosestAetheryteTravel(item, type, excludes),
            AetherytePreference.Cost => FindClosestAetheryteCost(item, type, excludes),
            _ => throw new ArgumentException(),
        };

    // Get the aetherstream position of the player character, i.e. the aetherstream coordinates of the aetheryte corresponding to the current territory.
    private void SetCurrentTerritory(uint territory)
    {
        if (territory == _currentTerritory)
        {
            return;
        }

        _currentTerritory = territory;
        var rawT = Dalamud.GameData.GetExcelSheet<TerritoryTypeTelepo>().GetRowOrDefault(territory);
        (_aetherStreamX, _aetherStreamY, _aetherPlane) =
            rawT == null ? ((ushort)0, (ushort)0, (ushort)0) : (rawT.Value.X, rawT.Value.Y, (ushort)rawT.Value.Relay.RowId);

        if (GatherBuddy.Config.AetherytePreference == AetherytePreference.Cost)
        {
            ResetLocations();
        }
    }
}
