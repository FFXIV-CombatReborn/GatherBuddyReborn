using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
using GatherBuddy.Enums;
using GatherBuddy.Vulcan.Vendors;
using Lumina.Excel.Sheets;
using System.Collections.Generic;
using System.Numerics;
using GatheringType = GatherBuddy.Enums.GatheringType;

namespace GatherBuddy.Gui;

internal static class CraftingRowIcons
{
    internal readonly record struct RowIcon(uint IconId, string Tooltip);

    private static readonly Dictionary<(uint ItemId, bool IsPrecraft), IReadOnlyList<RowIcon>> _materialIconCache = [];
    private static readonly Dictionary<(uint ItemId, bool IsPrecraft, uint ClassJobId), IReadOnlyList<RowIcon>> _sourceIconCache = [];
    private static readonly Dictionary<uint, RowIcon> _crafterIconCache = [];
    private static readonly Dictionary<uint, ushort> _currencyIconCache = [];
    private static readonly Dictionary<uint, string> _currencyNameCache = [];
    private static readonly Dictionary<uint, string> _classJobNameCache = [];

    private static Dictionary<uint, uint> _currencyByItemId = [];
    private static IReadOnlyList<VendorShopEntry>? _cachedSpecialShopEntries;
    private static IReadOnlyList<VendorShopEntry>? _cachedGcShopEntries;
    private static IReadOnlyList<VendorShopEntry>? _cachedGilShopEntries;

    private const uint MinerClassJobId = 16;
    private const uint BotanistClassJobId = 17;
    private const uint FisherClassJobId = 18;

    public static bool IsElementalCrystal(uint itemId)
        => itemId is >= 2 and <= 19;

    private static IReadOnlyList<RowIcon> GetCrystalIcons()
    {
        var preferredJobId = GatherBuddy.Config.PreferredGatheringType.ToGroup() switch
        {
            GatheringType.Miner => MinerClassJobId,
            GatheringType.Botanist => BotanistClassJobId,
            _ => 0u,
        };
        if (preferredJobId == 0)
        {
            return [];
        }

        return [new(GetClassJobIconId(preferredJobId), GetClassJobName(preferredJobId))];
    }

    public static IReadOnlyList<RowIcon> GetMaterialIcons(uint itemId, bool isPrecraft)
    {
        if (IsElementalCrystal(itemId))
        {
            return GetCrystalIcons();
        }

        var key = (itemId, isPrecraft);
        if (_materialIconCache.TryGetValue(key, out var cached))
        {
            return cached;
        }

        var icons = new List<RowIcon>();

        // 1. Gather class icon (Miner / Botanist / Fisher)
        if (TryGetGatherClassJobId(itemId, out var classJobId))
        {
            icons.Add(new RowIcon(GetClassJobIconId(classJobId), GetClassJobName(classJobId)));
        }

        // 2. Currency icon
        if (TryResolveCurrencyItemId(itemId, out var currencyItemId))
        {
            var currencyIcon = GetCurrencyIconId(currencyItemId);
            if (currencyIcon != 0)
            {
                icons.Add(new RowIcon(currencyIcon, GetCurrencyName(currencyItemId)));
            }
        }

        // 3. Crafter class icon (only on precraft material rows)
        if (isPrecraft && TryGetCrafterClassJobIdForItem(itemId, out var crafterClassJobId))
        {
            icons.Add(new RowIcon(GetClassJobIconId(crafterClassJobId), GetClassJobName(crafterClassJobId)));
        }

        IReadOnlyList<RowIcon> result = icons;
        _materialIconCache[key] = result;
        return result;
    }

    public static IReadOnlyList<RowIcon> GetMaterialIcons(uint itemId, bool isPrecraft, GatheringType gatherJob)
    {
        var classJobId = gatherJob.ToGroup() switch
        {
            GatheringType.Miner => MinerClassJobId,
            GatheringType.Botanist => BotanistClassJobId,
            GatheringType.Fisher => FisherClassJobId,
            _ => 0u,
        };
        if (classJobId == 0)
        {
            return GetMaterialIcons(itemId, isPrecraft);
        }

        var key = (itemId, isPrecraft, classJobId);
        if (_sourceIconCache.TryGetValue(key, out var cached))
        {
            return cached;
        }

        var icons = GetMaterialIcons(itemId, isPrecraft);
        var skip = IsElementalCrystal(itemId) ? icons.Count : TryGetGatherClassJobId(itemId, out _) ? 1 : 0;
        var result = new List<RowIcon>(icons.Count + 1 - skip) { new(GetClassJobIconId(classJobId), GetClassJobName(classJobId)) };
        for (var i = skip; i < icons.Count; i++)
        {
            result.Add(icons[i]);
        }

        _sourceIconCache[key] = result;
        return result;
    }

    public static RowIcon GetCrafterIcon(Recipe recipe)
    {
        var craftType = recipe.CraftType.RowId;
        if (_crafterIconCache.TryGetValue(craftType, out var cached))
        {
            return cached;
        }

        var classJobId = craftType + 8;
        var icon = new RowIcon(GetClassJobIconId(classJobId), GetClassJobName(classJobId));
        _crafterIconCache[craftType] = icon;
        return icon;
    }

    public static void DrawIconsRightAligned(IReadOnlyList<RowIcon> icons, float iconSize = -1f, float spacing = -1f)
    {
        if (icons.Count == 0)
        {
            return;
        }

        if (iconSize <= 0f)
        {
            iconSize = VulcanUiScaling.Scaled(16f);
        }

        if (spacing < 0f)
        {
            spacing = VulcanUiScaling.Scaled(4f);
        }

        var size = new Vector2(iconSize, iconSize);
        for (var i = 0; i < icons.Count; i++)
        {
            if (i > 0)
            {
                ImGui.SameLine(0, spacing);
            }

            DrawIcon(icons[i], size);
        }
    }

    private static void DrawIcon(RowIcon icon, Vector2 size)
    {
        var texture = Icons.DefaultStorage.TextureProvider.GetFromGameIcon(new GameIconLookup(icon.IconId));
        if (texture.TryGetWrap(out var wrap, out _))
        {
            RebornUI.Ui.GameIcon(wrap, size);
        }
        else
        {
            ImGui.Dummy(size);
        }

        if (!string.IsNullOrEmpty(icon.Tooltip) && ImGui.IsItemHovered())
        {
            ImGui.SetTooltip(icon.Tooltip);
        }
    }

    private static bool TryGetGatherClassJobId(uint itemId, out uint classJobId)
    {
        if (GatherBuddy.GameData.Gatherables.TryGetValue(itemId, out var gatherable))
        {
            var group = gatherable.GatheringType.ToGroup();
            classJobId = group switch
            {
                GatheringType.Miner => MinerClassJobId,
                GatheringType.Botanist => BotanistClassJobId,
                GatheringType.Fisher => FisherClassJobId,
                _ => 0,
            };
            if (classJobId != 0)
            {
                return true;
            }
        }

        if (GatherBuddy.GameData.Fishes.ContainsKey(itemId))
        {
            classJobId = FisherClassJobId;
            return true;
        }

        classJobId = 0;
        return false;
    }

    private static bool TryGetCrafterClassJobIdForItem(uint itemId, out uint classJobId)
    {
        var sheet = Dalamud.GameData.GetExcelSheet<Recipe>();
        if (sheet != null)
        {
            foreach (var recipe in sheet)
            {
                if (recipe.ItemResult.RowId == itemId)
                {
                    classJobId = recipe.CraftType.RowId + 8;
                    return true;
                }
            }
        }

        classJobId = 0;
        return false;
    }

    private static bool TryResolveCurrencyItemId(uint itemId, out uint currencyItemId)
    {
        VendorShopResolver.InitializeAsync();
        var specialEntries = VendorShopResolver.SpecialShopEntries;
        var gcEntries = VendorShopResolver.GcShopEntries;
        var gilEntries = VendorShopResolver.GilShopEntries;

        if (!ReferenceEquals(_cachedSpecialShopEntries, specialEntries)
         || !ReferenceEquals(_cachedGcShopEntries, gcEntries)
         || !ReferenceEquals(_cachedGilShopEntries, gilEntries))
        {
            var map = new Dictionary<uint, uint>();

            foreach (var entry in gilEntries)
            {
                map.TryAdd(entry.ItemId, VendorShopResolver.GilCurrencyItemId);
            }

            foreach (var entry in gcEntries)
            {
                if (entry.CurrencyItemId != 0)
                {
                    map[entry.ItemId] = entry.CurrencyItemId;
                }
            }

            var bestCosts = new Dictionary<uint, uint>();
            foreach (var entry in specialEntries)
            {
                if (entry.Cost == 0 || entry.CurrencyItemId == 0)
                {
                    continue;
                }

                if (!bestCosts.TryGetValue(entry.ItemId, out var bestCost) || entry.Cost < bestCost)
                {
                    bestCosts[entry.ItemId] = entry.Cost;
                    map[entry.ItemId] = entry.CurrencyItemId;
                }
            }

            _currencyByItemId = map;
            _cachedSpecialShopEntries = specialEntries;
            _cachedGcShopEntries = gcEntries;
            _cachedGilShopEntries = gilEntries;
        }

        return _currencyByItemId.TryGetValue(itemId, out currencyItemId);
    }

    private static uint GetClassJobIconId(uint classJobId)
        => classJobId == 0 ? 0u : 62100u + classJobId;

    private static ushort GetCurrencyIconId(uint currencyItemId)
    {
        if (_currencyIconCache.TryGetValue(currencyItemId, out var cached))
        {
            return cached;
        }

        var sheet = Dalamud.GameData.GetExcelSheet<Item>();
        var iconId = sheet != null && sheet.TryGetRow(currencyItemId, out var item)
            ? (ushort)item.Icon
            : (ushort)0;
        _currencyIconCache[currencyItemId] = iconId;
        return iconId;
    }

    private static string GetCurrencyName(uint currencyItemId)
    {
        if (_currencyNameCache.TryGetValue(currencyItemId, out var cached))
        {
            return cached;
        }

        var sheet = Dalamud.GameData.GetExcelSheet<Item>();
        var name = sheet != null && sheet.TryGetRow(currencyItemId, out var item)
            ? item.Name.ExtractText()
            : string.Empty;
        _currencyNameCache[currencyItemId] = name;
        return name;
    }

    private static string GetClassJobName(uint classJobId)
    {
        if (_classJobNameCache.TryGetValue(classJobId, out var cached))
        {
            return cached;
        }

        var sheet = Dalamud.GameData.GetExcelSheet<ClassJob>();
        var name = sheet != null && sheet.TryGetRow(classJobId, out var job)
            ? job.Name.ExtractText()
            : string.Empty;
        _classJobNameCache[classJobId] = name;
        return name;
    }
}
