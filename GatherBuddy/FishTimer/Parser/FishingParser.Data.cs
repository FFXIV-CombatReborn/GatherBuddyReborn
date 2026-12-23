using Dalamud.Game;
using Dalamud.Game.Text.SeStringHandling;
using Lumina.Excel.Sheets;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using FishingSpot = GatherBuddy.Classes.FishingSpot;

namespace GatherBuddy.FishTimer.Parser;

public partial class FishingParser
{
    private const uint OceanFishingIntendedUse = 46;

    public readonly Dictionary<string, FishingSpot> FishingSpotNames;
    public readonly Dictionary<string, FishingSpot> OceanFishingSpotNames;
    private readonly Regexes _regexes = Regexes.FromLanguage(GatherBuddy.Language);

    private static bool IsOceanFishingSpot(FishingSpot spot)
        => spot.Territory.Data.TerritoryIntendedUse.RowId is OceanFishingIntendedUse;

    private static bool IsOnOceanFishingTrip()
        => Dalamud.GameData.GetExcelSheet<TerritoryType>().GetRowOrDefault(Dalamud.ClientState.TerritoryType)?.TerritoryIntendedUse.RowId is OceanFishingIntendedUse;

    private bool TryGetFishingSpot(string lowerName, [NotNullWhen(true)] out FishingSpot? fishingSpot)
    {
        var (preferred, other) = IsOnOceanFishingTrip()
            ? (OceanFishingSpotNames, FishingSpotNames)
            : (FishingSpotNames, OceanFishingSpotNames);
        return preferred.TryGetValue(lowerName, out fishingSpot) || other.TryGetValue(lowerName, out fishingSpot);
    }

    private static Dictionary<string, FishingSpot> SetupFishingSpotNames(bool ocean)
        => GatherBuddy.Language == ClientLanguage.German
            ? SetupFishingSpotNamesGerman(ocean)
            : SetupFishingSpotNamesDefault(ocean);

    private static Dictionary<string, FishingSpot> SetupFishingSpotNamesDefault(bool ocean)
    {
        var ret = new Dictionary<string, FishingSpot>();
        foreach (var fs in GatherBuddy.GameData.FishingSpots.Values)
        {
            if (!fs.Spearfishing && IsOceanFishingSpot(fs) == ocean)
            {
                ret.TryAdd(fs.Name.ToLowerInvariant(), fs);
            }
        }

        return ret;
    }

    // German has some weird rules for fishing spot names, thus special consideration.
    private static Dictionary<string, FishingSpot> SetupFishingSpotNamesGerman(bool ocean)
    {
        var ret = new Dictionary<string, FishingSpot>();
        var placeNameSheet = Dalamud.GameData.GetExcelSheet<PlaceName>(ClientLanguage.German);

        foreach (var fs in GatherBuddy.GameData.FishingSpots.Values)
        {
            if (fs.Spearfishing || IsOceanFishingSpot(fs) != ocean)
            {
                continue;
            }

            var seBytes = placeNameSheet.GetRow(fs.FishingSpotData!.Value.PlaceName.RowId).Unknown0.Data.Span;
            if (seBytes.Length <= 0)
            {
                continue;
            }

            var name1Length = seBytes[6] - 1;
            var name2Start = 9 + name1Length;
            var name2Length = seBytes[name2Start - 1] - 1;
            var name1 = SeString.Parse(seBytes.Slice(7, name1Length)).ToString().ToLowerInvariant();
            var name2 = SeString.Parse(seBytes.Slice(name2Start, name2Length)).ToString().ToLowerInvariant();

            ret[name1] = fs;
            ret[name2] = fs;
            ret[fs.Name] = fs;
        }

        return ret;
    }

    // Some fishing spots obey weird rules.
    private static string FishingSpotNameHacks(string lowerName)
    {
        return lowerName switch
        {
            "flounders' floor" => "the flounders' floor",
            _ => lowerName,
        };
    }
}
