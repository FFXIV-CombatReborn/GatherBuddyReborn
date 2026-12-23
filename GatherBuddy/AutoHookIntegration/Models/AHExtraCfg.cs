using Newtonsoft.Json;
using System.Collections.Generic;

namespace GatherBuddy.AutoHookIntegration.Models;

public class AHExtraCfg
{
    [JsonProperty("Enabled")]
    public bool Enabled { get; set; }

    [JsonProperty("ForceBaitSwap")]
    public bool ForceBaitSwap { get; set; }

    [JsonProperty("ForcedBaitId")]
    public uint ForcedBaitId { get; set; }

    [JsonProperty("Triggers")]
    public List<AHExtraTrigger> Triggers { get; set; } = [];
}

public class AHExtraTrigger
{
    [JsonProperty("Enabled")]
    public bool Enabled { get; set; } = true;

    [JsonProperty("ConditionSet")]
    public AHConditionSet? ConditionSet { get; set; }

    [JsonProperty("SwapPreset")]
    public bool SwapPreset { get; set; }

    [JsonProperty("PresetToSwap")]
    public string PresetToSwap { get; set; } = "-";

    [JsonProperty("SwapBait")]
    public bool SwapBait { get; set; }

    [JsonProperty("BaitToSwap")]
    public AHBaitFishClass BaitToSwap { get; set; } = new();

    [JsonProperty("ResetFishCaughtCounter")]
    public bool ResetFishCaughtCounter { get; set; }
}
