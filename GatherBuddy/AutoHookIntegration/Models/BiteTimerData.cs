using System.Text.Json.Serialization;

namespace GatherBuddy.AutoHookIntegration.Models;

public class BiteTimerData
{
    [JsonPropertyName("ItemId")]
    public uint ItemId { get; set; }

    [JsonPropertyName("BiteTimeMin")]
    public double Min { get; set; }

    [JsonPropertyName("BiteTimeMax")]
    public double Max { get; set; }
}
