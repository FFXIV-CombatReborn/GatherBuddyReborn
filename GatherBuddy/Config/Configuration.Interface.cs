using GatherBuddy.Config.Settings;
using GatherBuddy.RebornUI;
using Newtonsoft.Json;
using RebornMaterial;
using System.Collections.Generic;
using System.Numerics;

namespace GatherBuddy.Config;

public partial class Configuration : IM3Settings
{
    [Node("interface")]
    [Setting("Accent color", "The whole color scheme is built from this one color. Pick a preset, or the last swatch for your own color.", Keywords = "color theme scheme")]
    public Vector4 UiAccentColor { get; set; } = MaterialUI.DefaultAccent;
    [Node("interface")]
    [Setting("Text size", "Scales the text, on top of Dalamud's own font size.", Keywords = "scale font")]
    [SettingRange(0.75, 2, Step = 0.05, Format = "%.2fx")]
    public float UiTextScale { get; set; } = 1f;
    [Node("interface")]
    [Setting("Text contrast", "Brightens text and descriptions against the background. 0% is the standard look.", Keywords = "brightness readability")]
    [SettingRange(0, 1, Step = 0.05)]
    public float UiTextContrast { get; set; } = 0f;
    [Node("interface")]
    [Setting("Control size", "Scales buttons, switches, fields and the other controls.", Keywords = "element scale buttons switches")]
    [SettingRange(0.75, 2, Step = 0.05, Format = "%.2fx")]
    public float UiElementScale { get; set; } = 1f;
    [Node("interface")]
    [Setting("Spacing", "Scales the space around and between things, without resizing them.", Keywords = "padding scale")]
    [SettingRange(0.5, 2, Step = 0.05, Format = "%.2fx")]
    public float UiPaddingScale { get; set; } = 1f;
    [Node("interface")]
    [Setting("Animation length", "How long animations take, such as folding a window or opening a card. 0% turns them off.", Keywords = "motion")]
    [SettingRange(0, 2, Step = 0.05)]
    public float UiMotionScale { get; set; } = 1f;
    [Node("interface")]
    [Setting("Compact layout", "Tighter padding and shorter rows, so more fits on screen.", Keywords = "density dense tight")]
    public bool UiCompactLayout { get; set; } = false;
    [Node("interface")]
    [Setting("Inline descriptions", "Show each setting's description under its name. Turn it off to show descriptions on hover instead.", Keywords = "tooltips supporting text")]
    public bool UiInlineDescriptions { get; set; } = true;
    [Node("interface")]
    [Setting("Icons-only sidebar", "Turn the sidebar into a narrow strip of icons. Hover an icon to see its name.", Keywords = "navigation narrow collapse strip")]
    public bool UiIconSidebar { get; set; } = false;
    [Node("interface")]
    [Setting("Language", "The language of GatherBuddy Reborn's windows. Translations come from the community on Crowdin.", Keywords = "translation locale chinese japanese korean french german")]
    public M3Language UiLanguage { get; set; } = M3Language.Auto;
    [Node("interface")]
    public Dictionary<string, float> WindowOpacities { get; set; } = [];
    [Node("interface")]
    public Dictionary<string, float> WindowBlurs { get; set; } = [];

    [JsonIgnore]
    public bool UiDescriptionTooltips
        => !UiInlineDescriptions;
}
