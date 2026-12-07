using Dalamud.Game;
using Dalamud.Game.Text.SeStringHandling;
using Lumina.Excel.Sheets;
using System.Collections.Generic;
using FishingSpot = GatherBuddy.Classes.FishingSpot;

namespace GatherBuddy.FishTimer.Parser;

public partial class FishingParser
{
    public readonly Dictionary<string, FishingSpot> FishingSpotNames;
    private readonly Regexes _regexes = Regexes.FromLanguage(GatherBuddy.Language);

    private static Dictionary<string, FishingSpot> SetupFishingSpotNames()
        => GatherBuddy.Language == ClientLanguage.German
            ? SetupFishingSpotNamesGerman()
            : SetupFishingSpotNamesDefault();

    private static Dictionary<string, FishingSpot> SetupFishingSpotNamesDefault()
    {
        var ret = new Dictionary<string, FishingSpot>();
        foreach (var fs in GatherBuddy.GameData.FishingSpots.Values)
        {
            if (!fs.Spearfishing)
            {
                ret.TryAdd(fs.Name.ToLowerInvariant(), fs);
            }
        }

        return ret;
    }

    // German has some weird rules for fishing spot names, thus special consideration.
    private static Dictionary<string, FishingSpot> SetupFishingSpotNamesGerman()
    {
        var ret = new Dictionary<string, FishingSpot>();
        var placeNameSheet = Dalamud.GameData.GetExcelSheet<PlaceName>(ClientLanguage.German);

        foreach (var fs in GatherBuddy.GameData.FishingSpots.Values)
        {
            if (fs.Spearfishing)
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
