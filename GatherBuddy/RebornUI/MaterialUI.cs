using Dalamud.Interface;
using Dalamud.Plugin;
using RebornMaterial;
using System;
using System.Numerics;

namespace GatherBuddy.RebornUI;

internal static class MaterialUI
{
    public const string ProductName = "GatherBuddy Reborn";

    private const string LogoResource = "GatherBuddy.RebornUI.Images.Logo.png";

    private const float LogoCornerFraction = 0.047f;

    public static readonly Vector4 DefaultAccent = M3ColorMath.FromRgb(0x117C1E);

    public static readonly M3ColorChoice[] AccentPresets = M3Appearance.AccentPresets("Green", DefaultAccent);

    private static bool _frameFailed;

    public static void Initialize(IDalamudPluginInterface pluginInterface, IM3Settings settings)
    {
        M3.ElementBaseline = M3Appearance.StandardElementBaseline;
        M3.Initialize(pluginInterface, settings);

        M3Brand.Name = ProductName;
        M3Brand.Version = GatherBuddy.Version;
        M3Brand.FallbackIcon = FontAwesomeIcon.Seedling;
        M3Brand.LogoCornerFraction = LogoCornerFraction;
        M3Brand.SetLogoResource(typeof(MaterialUI).Assembly, LogoResource);
    }

    public static void BeginFrame()
    {
        if (_frameFailed || !M3.IsInitialized)
        {
            return;
        }

        try
        {
            M3Appearance.ApplyDensity();
            M3.BeginFrame();
        }
        catch (Exception ex)
        {
            _frameFailed = true;
            GatherBuddy.Log.Error($"[RebornUI] Per-frame update failed; it stays off until the plugin reloads.\n{ex}");
        }
    }

    public static void Dispose()
    {
        if (!M3.IsInitialized)
        {
            return;
        }

        try
        {
            M3.Dispose();
        }
        catch (Exception ex)
        {
            GatherBuddy.Log.Error($"[RebornUI] Cleanup failed.\n{ex}");
        }
    }
}
