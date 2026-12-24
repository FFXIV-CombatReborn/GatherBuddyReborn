using GatherBuddy.Enums;
using GatherBuddy.Interfaces;
using GatherBuddy.Utility;
using Lumina.Excel.Sheets;
using System;
using System.Collections.Generic;
using GatheringType = GatherBuddy.Enums.GatheringType;
using Weather = GatherBuddy.Structs.Weather;

namespace GatherBuddy.Classes;

public class Gatherable : IComparable<Gatherable>, IGatherable
{
    public Item ItemData { get; }
    public GatheringItem GatheringData { get; }
    public MultiString Name { get; }
    public List<GatheringNode> NodeList { get; } = [];

    public bool IsInLevelGatheringLog { get; }

    public int InternalLocationId { get; internal set; }

    public IReadOnlyList<ILocation> Locations
        => NodeList;

    public uint ItemId
        => ItemData.RowId;

    public ObjectType Type
        => ObjectType.Gatherable;

    public bool IsCrystal => ItemData.FilterGroup == 11;
    public bool IsTreasureMap => ItemData.FilterGroup == 18;

    public uint GatheringId
        => GatheringData.RowId;

    public NodeType NodeType { get; internal set; } = NodeType.Unknown;
    public GatheringType GatheringType { get; internal set; } = GatheringType.Unknown;

    public uint ExpansionIdx { get; internal set; } = uint.MaxValue;

    public Weather UmbralWeather => NodeList.Count > 0 ? NodeList[0].UmbralWeather : Weather.Invalid;

    public Gatherable(GameData gameData, GatheringItem gatheringData, bool isInLevelGatheringLog)
    {
        IsInLevelGatheringLog = isInLevelGatheringLog;
        GatheringData = gatheringData;
        var itemSheet = gameData.DataManager.GetExcelSheet<Item>();
        ItemData = itemSheet.GetRowOrDefault(gatheringData.Item.RowId) ?? new Item();
        if (ItemData.RowId == 0)
        {
            gameData.Log.Error("Invalid item.");
        }

        var levelData = gatheringData.GatheringItemLevel.ValueNullable;
        _levelStars = levelData == null ? 0 : (levelData.Value.GatheringItemLevel << 3) + levelData.Value.Stars;
        Name = MultiString.FromItem(gameData.DataManager, gatheringData.Item.RowId);
    }

    public int Level
        => _levelStars >> 3;

    public int Stars
        => _levelStars & 0b111;

    public string StarsString()
        => StarsArray[Stars];

    public string LevelString()
        => $"{Level}{StarsString()}";

    public override string ToString()
        => $"{Name} ({Level}{StarsString()})";

    public int CompareTo(Gatherable? rhs)
        => ItemId.CompareTo(rhs?.ItemId ?? 0);

    private readonly int _levelStars;

    private static readonly string[] StarsArray =
    [
        "",
        "*",
        "**",
        "***",
        "****",
    ];
}
