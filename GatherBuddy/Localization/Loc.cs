using Dalamud.Plugin;
using RebornMaterial;

namespace GatherBuddy.Localization;

internal static class Loc
{
    private const string ResourcePrefix = "GatherBuddy.Localization.";

    public static M3Language[] Languages
        => M3Localization.Languages;

    public static string[] LanguageLabels
        => M3Localization.LanguageLabels;

    public static int Version
        => M3Localization.Version;

    public static string N(string text)
        => text;

    public static string T(string text)
        => M3Localization.T(text);

    public static string? TOrNull(string? text)
        => M3Localization.TOrNull(text);

    public static string F(string format, params object?[] args)
        => M3Localization.F(format, args);

    public static string[] T(string[] texts)
        => M3Localization.T(texts);

    public static M3Segment[] T(M3Segment[] segments)
        => M3Localization.T(segments);

    public static void Update(IDalamudPluginInterface dalamud, M3Language setting)
        => M3Localization.Load(typeof(Loc).Assembly, ResourcePrefix, setting, dalamud.UiLanguage);

    public static void Reset()
        => M3Localization.Reset();
}
