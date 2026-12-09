using RebornMaterial;
using System;

namespace GatherBuddy.Gui;

internal static class TableColumnVisibility
{
    private static M3TableColumnVisibility? _visibility;
    private static Config.Configuration? _config;

    private static M3TableColumnVisibility Visibility
    {
        get
        {
            var config = GatherBuddy.Config;
            if (_visibility == null || !ReferenceEquals(_config, config))
            {
                _config = config;
                _visibility = new M3TableColumnVisibility(config.HiddenTableColumns, () => config.Save());
            }

            return _visibility;
        }
    }

    public static bool IsVisible(string tableKey, string columnKey)
        => Visibility.IsVisible(tableKey, columnKey);

    public static void CheckHeaderRightClick(float tableMinX, float tableMaxX, float headerMinY, float headerMaxY)
        => M3Table.CheckHeaderRightClick(tableMinX, tableMaxX, headerMinY, headerMaxY);

    public static void DrawPopup(string tableKey, ReadOnlySpan<(string Key, string Label)> columns)
        => M3Table.DrawColumnVisibilityPopup(tableKey, columns, Visibility);
}
