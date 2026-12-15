using GatherBuddy.RebornUI;
using Newtonsoft.Json;
using RebornMaterial;
using System.Collections.Generic;
using System.Numerics;

namespace GatherBuddy.Config;

public partial class Configuration : IM3Settings
{
    public Vector4 UiAccentColor { get; set; } = MaterialUI.DefaultAccent;
    public float UiTextScale { get; set; } = 1f;
    public float UiTextContrast { get; set; } = 0f;
    public float UiElementScale { get; set; } = 1f;
    public float UiPaddingScale { get; set; } = 1f;
    public float UiMotionScale { get; set; } = 1f;
    public bool UiCompactLayout { get; set; } = false;
    public bool UiInlineDescriptions { get; set; } = true;
    public bool UiIconSidebar { get; set; } = false;
    public Dictionary<string, float> WindowOpacities { get; set; } = [];
    public Dictionary<string, float> WindowBlurs { get; set; } = [];

    [JsonIgnore]
    public bool UiDescriptionTooltips
        => !UiInlineDescriptions;
}
