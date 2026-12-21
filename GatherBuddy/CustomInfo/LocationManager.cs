using GatherBuddy.Classes;
using GatherBuddy.Config.Settings;
using GatherBuddy.Interfaces;
using GatherBuddy.Structs;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.IO;

namespace GatherBuddy.CustomInfo;

public class LocationManager
{
    public readonly List<ILocation> AllLocations =
    [
        .. GatherBuddy.GameData.GatheringNodes.Values,
        .. GatherBuddy.GameData.FishingSpots.Values,
    ];

    public const string FileName = "custom_locations.json";

    private static readonly ConfigSiblingFile SaveFile = new(FileName, 1);

    private static bool HasCustomization(ILocation loc)
        => !ReferenceEquals(loc.ClosestAetheryte, loc.DefaultAetheryte)
         || loc.IntegralXCoord != loc.DefaultXCoord
         || loc.IntegralYCoord != loc.DefaultYCoord
         || loc.Markers.AnySet
         || loc.Radius != loc.DefaultRadius;

    public IEnumerable<LocationData> CustomLocations
    {
        get
        {
            var result = new List<LocationData>();
            foreach (var l in AllLocations)
            {
                if (HasCustomization(l))
                {
                    result.Add(new LocationData(l));
                }
            }

            return result;
        }
    }

    public void SetMarkers(ILocation loc, in WaymarkSet markers)
    {
        if (loc.SetMarkers(markers))
        {
            Save();
        }
    }

    public void SetXCoord(ILocation loc, int newCoord)
    {
        if (loc.SetXCoord(newCoord))
        {
            Save();
        }
    }

    public void SetYCoord(ILocation loc, int newCoord)
    {
        if (loc.SetYCoord(newCoord))
        {
            Save();
        }
    }

    public void SetAetheryte(ILocation loc, Aetheryte? newAetheryte)
    {
        if (loc.SetAetheryte(newAetheryte))
        {
            Save();
        }
    }

    public void SetRadius(ILocation loc, ushort newRadius)
    {
        if (loc.SetRadius(newRadius))
        {
            Save();
        }
    }

    public void Save()
        => SaveFile.Save(() => JToken.FromObject(CustomLocations));

    public static LocationManager Load()
    {
        LocationManager ret = new();
        var data = SaveFile.Load(static (token, _) => token.ToObject<LocationData[]>() ?? throw new InvalidDataException("The file is empty."),
            "Custom locations");
        if (data == null)
        {
            ret.Save();
            return ret;
        }

        try
        {
            var changes = false;
            foreach (var location in data)
            {
                ILocation? loc = location.Type switch
                {
                    ObjectType.Gatherable => GatherBuddy.GameData.GatheringNodes.GetValueOrDefault(location.Id),
                    ObjectType.Fish => GatherBuddy.GameData.FishingSpots.GetValueOrDefault(location.Id),
                    _ => null,
                };
                if (loc == null)
                {
                    GatherBuddy.Log.Error($"Invalid custom location {location.Id} of type {location.Type}, skipped.");
                    changes = true;
                    continue;
                }


                Aetheryte? aetheryte = null;
                if (location.AetheryteId != -1)
                {
                    if (!GatherBuddy.GameData.Aetherytes.TryGetValue((uint)location.AetheryteId, out aetheryte))
                    {
                        GatherBuddy.Log.Error($"Invalid aetheryte id {location.AetheryteId} in custom location for {loc.Name}.");
                        changes = true;
                        continue;
                    }
                }

                changes |= !loc.SetAetheryte(aetheryte);
                changes |= !loc.SetXCoord(location.XCoord);
                changes |= !loc.SetYCoord(location.YCoord);
                changes |= !loc.SetMarkers(location.Markers);
                changes |= !loc.SetRadius(location.Radius);
            }

            if (changes)
            {
                ret.Save();
            }
        }
        catch (Exception e)
        {
            GatherBuddy.Log.Error($"Error loading custom infos:\n{e}");
        }

        return ret;
    }
}
