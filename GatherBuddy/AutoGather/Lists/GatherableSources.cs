using GatherBuddy.AutoGather.Helpers;
using GatherBuddy.Classes;
using GatherBuddy.Enums;
using GatherBuddy.Helpers;
using GatherBuddy.Interfaces;
using GatherBuddy.Plugin;
using GatherBuddy.Time;
using System.Collections.Generic;

namespace GatherBuddy.AutoGather.Lists;

public static class GatherableSources
{
    private const uint CompanionLocationFlag = 0x40000000u;

    private static readonly Dictionary<IGatherable, IReadOnlyList<ILocation>> CombinedLocations = [with(ReferenceEqualityComparer.Instance)];

    public static IGatherable Canonical(IGatherable item)
    {
        if (item is Fish && GatherBuddy.GameData.Gatherables.TryGetValue(item.ItemId, out var gatherable))
        {
            return gatherable;
        }

        return item;
    }

    public static IGatherable? Companion(IGatherable item)
        => item switch
        {
            Gatherable => GatherBuddy.GameData.Fishes.GetValueOrDefault(item.ItemId),
            Fish => GatherBuddy.GameData.Gatherables.GetValueOrDefault(item.ItemId),
            _ => null,
        };

    public static IReadOnlyList<ILocation> Locations(IGatherable item)
    {
        if (CombinedLocations.TryGetValue(item, out var cached))
        {
            return cached;
        }

        var companion = Companion(item);
        IReadOnlyList<ILocation> result;
        if (companion == null || companion.Locations.Count == 0)
        {
            result = item.Locations;
        }
        else
        {
            var combined = new List<ILocation>(item.Locations.Count + companion.Locations.Count);
            combined.AddRange(item.Locations);
            combined.AddRange(companion.Locations);
            result = combined.AsReadOnly();
        }

        CombinedLocations[item] = result;
        return result;
    }

    public static IGatherable Source(IGatherable item, ILocation location)
    {
        if (IsNative(item, location))
        {
            return item;
        }

        return Companion(item) ?? item;
    }

    public static TimeInterval Uptime(IGatherable item, ILocation location, TimeStamp now)
        => location switch
        {
            GatheringNode node => node.Times.NextUptime(now),
            FishingSpot spot when Source(item, location) is Fish fish => UptimeManager.NextUptime(fish, spot.Territory, now),
            _ => TimeInterval.Invalid,
        };

    public static Dictionary<uint, ILocation> TargetLocations()
    {
        var targets = new Dictionary<uint, ILocation>();
        if (GatherBuddy.AutoGather is { } autoGather)
        {
            foreach (var target in autoGather.ItemsToGather)
            {
                targets.TryAdd(target.Item.ItemId, target.Location);
            }
        }

        return targets;
    }

    public static (ILocation Location, TimeInterval Uptime) PlannedLocation(IGatherable item, ILocation? preferredLocation,
        Dictionary<uint, ILocation> targetLocations)
    {
        var (bestLocation, bestUptime) = GatherBuddy.UptimeManager.BestLocation(item);
        var location = preferredLocation ?? targetLocations.GetValueOrDefault(item.ItemId) ?? PredictLocation(item) ?? bestLocation;
        return (location, location == bestLocation ? bestUptime : Uptime(item, location, GatherBuddy.Time.ServerTime));
    }

    private static ILocation? PredictLocation(IGatherable item)
    {
        var locations = Locations(item);
        if (locations.Count == 0)
        {
            return null;
        }

        var now = GatherBuddy.Time.ServerTime;
        var currentJob = Player.Job switch
        {
            16 => GatheringType.Miner,
            17 => GatheringType.Botanist,
            18 => GatheringType.Fisher,
            _ => GatheringType.Unknown,
        };
        var minerLevel = (DiscipleOfLand.MinerLevel + 5) / 5 * 5;
        var botanistLevel = (DiscipleOfLand.BotanistLevel + 5) / 5 * 5;

        ILocation? best = null;
        var bestScore = int.MaxValue;
        foreach (var location in locations)
        {
            var group = location.GatheringType.ToGroup();
            if (location is GatheringNode node
             && (group == GatheringType.Miner && node.Level > minerLevel || group == GatheringType.Botanist && node.Level > botanistLevel))
            {
                continue;
            }

            var score = group == currentJob ? 1
                : group == GatherBuddy.Config.PreferredGatheringType ? 2
                : 3;
            if (!Uptime(item, location, now).InRange(now))
            {
                score += 4;
            }

            if (score < bestScore)
            {
                best = location;
                bestScore = score;
            }
        }

        return best ?? locations[0];
    }

    public static bool SameLocation(ILocation lhs, ILocation rhs)
        => lhs.Id == rhs.Id && lhs.GetType() == rhs.GetType();

    public static uint ToLocationKey(IGatherable item, ILocation location)
        => IsNative(item, location) ? location.Id : location.Id | CompanionLocationFlag;

    public static ILocation? FromLocationKey(IGatherable item, uint key)
    {
        var source = (key & CompanionLocationFlag) == 0 ? item : Companion(item);
        if (source == null)
        {
            return null;
        }

        var id = key & ~CompanionLocationFlag;
        foreach (var location in source.Locations)
        {
            if (location.Id == id)
            {
                return location;
            }
        }

        return null;
    }

    private static bool IsNative(IGatherable item, ILocation location)
        => item switch
        {
            Gatherable => location is GatheringNode,
            Fish => location is FishingSpot,
            _ => true,
        };
}
