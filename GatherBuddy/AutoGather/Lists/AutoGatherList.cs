using GatherBuddy.Alarms;
using GatherBuddy.Classes;
using GatherBuddy.GatherGroup;
using GatherBuddy.Interfaces;
using GatherBuddy.Plugin;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace GatherBuddy.AutoGather.Lists;

public class AutoGatherList
{
    public ReadOnlyCollection<IGatherable> Items
        => items.AsReadOnly();

    public ReadOnlyDictionary<IGatherable, uint> Quantities
        => quantities.AsReadOnly();

    public ReadOnlyDictionary<IGatherable, ILocation> PreferredLocations
        => preferredLocations.AsReadOnly();

    public ReadOnlyDictionary<IGatherable, bool> EnabledItems
        => enabledItems.AsReadOnly();

    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string FolderPath { get; set; } = string.Empty;
    public int Order { get; set; } = 0;
    public bool Enabled { get; set; } = false;
    public bool Fallback { get; set; } = false;
    public bool RemoveCompletedItems { get; set; } = false;
    internal bool UsesRetainerInventory { get; set; } = true;
    internal bool CreatedByCraftingIpc { get; init; }

    private List<IGatherable> items = [];
    private Dictionary<IGatherable, uint> quantities = [];
    private Dictionary<IGatherable, ILocation> preferredLocations = [];
    private Dictionary<IGatherable, bool> enabledItems = [];

    public AutoGatherList Clone()
        => new()
        {
            items = [with(items)],
            quantities = [with(quantities)],
            preferredLocations = [with(preferredLocations)],
            enabledItems = [with(enabledItems)],
            Name = Name,
            Description = Description,
            FolderPath = FolderPath,
            Order = Order,
            Enabled = false,
            Fallback = Fallback,
            RemoveCompletedItems = RemoveCompletedItems,
            UsesRetainerInventory = UsesRetainerInventory
        };

    public bool Add(IGatherable item, uint quantity = 1)
    {
        item = GatherableSources.Canonical(item);
        if (quantities.ContainsKey(item))
        {
            return false;
        }

        items.Add(item);
        quantities[item] = NormalizeQuantity(item, quantity);
        enabledItems[item] = true;
        return true;
    }

    public void RemoveAt(int index)
    {
        var item = items[index];
        enabledItems.Remove(item);
        quantities.Remove(item);
        preferredLocations.Remove(item);
        items.RemoveAt(index);
    }

    public bool Replace(int index, IGatherable item)
    {
        item = GatherableSources.Canonical(item);
        if (quantities.ContainsKey(item))
        {
            return false;
        }

        var old = items[index];
        quantities.Remove(old, out var quantity);
        enabledItems.Remove(old, out var enabled);
        preferredLocations.Remove(old);

        items[index] = item;
        quantities[item] = NormalizeQuantity(item, quantity);
        enabledItems[item] = enabled;

        return true;
    }

    public bool Move(int from, int to)
    {
        return Functions.Move(items, from, to);
    }

    public bool SetQuantity(IGatherable item, uint quantity)
    {
        item = GatherableSources.Canonical(item);
        if (quantities.TryGetValue(item, out var old))
        {
            quantity = NormalizeQuantity(item, quantity);

            if (old != quantity)
            {
                quantities[item] = quantity;
                return true;
            }
        }

        return false;
    }

    public bool SetEnabled(IGatherable item, bool enabled)
    {
        item = GatherableSources.Canonical(item);
        if (enabledItems.TryGetValue(item, out var old))
        {
            if (old != enabled)
            {
                enabledItems[item] = enabled;
                return true;
            }
        }

        return false;
    }

    private static uint NormalizeQuantity(IGatherable item, uint quantity)
    {
        if (quantity < 1)
        {
            quantity = 1;
        }

        if (quantity > 999999)
        {
            quantity = 999999;
        }

        return quantity;
    }

    public bool SetPreferredLocation(IGatherable item, ILocation? location)
    {
        item = GatherableSources.Canonical(item);
        if (quantities.ContainsKey(item))
        {
            var old = preferredLocations.GetValueOrDefault(item);
            if (old != location)
            {
                if (location == null)
                {
                    preferredLocations.Remove(item);
                }
                else
                {
                    preferredLocations[item] = location;
                }

                return true;
            }
        }

        return false;
    }

    public bool HasItems()
        => Enabled && Items.Count > 0;

    public struct Config(AutoGatherList list)
    {
        public const byte CurrentVersion = 6;

        public uint[] ItemIds = ToItemIds(list.Items);
        public Dictionary<uint, uint> Quantities = ToItemIdDictionary(list.Quantities);
        public Dictionary<uint, uint> PrefferedLocations = ToLocationIdDictionary(list.PreferredLocations);
        public Dictionary<uint, bool> EnabledItems = ToItemIdDictionary(list.EnabledItems);
        public string Name = list.Name;
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public bool CreatedByCraftingIpc = list.CreatedByCraftingIpc;
        public string Description = list.Description;
        public string FolderPath = list.FolderPath;
        public int Order = list.Order;
        public bool Enabled = list.Enabled;
        public bool Fallback = list.Fallback;
        public bool RemoveCompletedItems = list.RemoveCompletedItems;

        private static uint[] ToItemIds(ReadOnlyCollection<IGatherable> items)
        {
            var ids = new uint[items.Count];
            for (var i = 0; i < ids.Length; i++)
            {
                ids[i] = items[i].ItemId;
            }

            return ids;
        }

        private static Dictionary<uint, T> ToItemIdDictionary<T>(ReadOnlyDictionary<IGatherable, T> source)
        {
            var result = new Dictionary<uint, T>(source.Count);
            foreach (var (key, value) in source)
            {
                result.TryAdd(key.ItemId, value);
            }

            return result;
        }

        private static Dictionary<uint, uint> ToLocationIdDictionary(ReadOnlyDictionary<IGatherable, ILocation> source)
        {
            var result = new Dictionary<uint, uint>(source.Count);
            foreach (var (key, value) in source)
            {
                result.TryAdd(key.ItemId, GatherableSources.ToLocationKey(key, value));
            }

            return result;
        }

        internal readonly string ToBase64()
        {
            var json = JsonConvert.SerializeObject(this);
            byte[] bytes = [CurrentVersion, .. Encoding.UTF8.GetBytes(json)];
            return Functions.CompressedBase64(bytes);
        }

        [SuppressMessage("ReSharper", "ConditionIsAlwaysTrueOrFalse")]
        internal static bool FromBase64(string data, out Config cfg)
        {
            cfg = default;
            try
            {
                var bytes = Functions.DecompressedBase64(data);
                if (bytes.Length == 0 || bytes[0] != CurrentVersion && bytes[0] != 5 && bytes[0] != 4)
                {
                    return false;
                }

                var json = Encoding.UTF8.GetString(bytes.AsSpan()[1..]);
                cfg = JsonConvert.DeserializeObject<Config>(json);
                if (cfg.ItemIds == null
                 || cfg.Name == null
                 || cfg.Description == null
                 || cfg.Quantities == null
                 || cfg.PrefferedLocations == null)
                {
                    return false;
                }

                cfg.FolderPath ??= string.Empty;
                cfg.CreatedByCraftingIpc = false;
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }

    public static bool FromConfig(Config cfg, out AutoGatherList list)
    {
        cfg.ItemIds ??= [];
        cfg.Quantities ??= [];
        cfg.PrefferedLocations ??= [];
        cfg.Name ??= string.Empty;
        cfg.Description ??= string.Empty;

        //Migrate Individual Enabled
        if (cfg.EnabledItems == null || cfg.EnabledItems.Count == 0)
        {
            cfg.EnabledItems = [with(cfg.ItemIds.Length)];
            foreach (var item in cfg.ItemIds)
            {
                cfg.EnabledItems[item] = true;
            }
        }

        list = new AutoGatherList()
        {
            Name = cfg.Name,
            CreatedByCraftingIpc = cfg.CreatedByCraftingIpc,
            Description = cfg.Description,
            FolderPath = cfg.FolderPath ?? string.Empty,
            Order = cfg.Order,
            Enabled = cfg.Enabled,
            Fallback = cfg.Fallback,
            RemoveCompletedItems = cfg.RemoveCompletedItems,
            items = [with(cfg.ItemIds.Length)],
            quantities = [with(cfg.ItemIds.Length)],
            preferredLocations = [with(cfg.PrefferedLocations.Count)],
            enabledItems = [with(cfg.EnabledItems.Count)],
        };
        var changes = false;
        foreach (var itemId in cfg.ItemIds)
        {
            uint quantity;
            IGatherable? item;

            if (GatherBuddy.GameData.Gatherables.TryGetValue(itemId, out var gatherable))
            {
                item = gatherable;
            }
            else if (GatherBuddy.GameData.Fishes.TryGetValue(itemId, out var fish))
            {
                item = fish;
            }
            else
            {
                continue;
            }

            if (list.Add(item, quantity = cfg.Quantities.GetValueOrDefault(item.ItemId)))
            {
                changes |= list.quantities[item] != quantity;
                if (cfg.PrefferedLocations.TryGetValue(itemId, out var locId))
                {
                    var loc = GatherableSources.FromLocationKey(item, locId);
                    if (loc != null)
                    {
                        list.SetPreferredLocation(item, loc);
                    }
                    else
                    {
                        changes = true;
                    }
                }

                if (cfg.EnabledItems.TryGetValue(itemId, out var enabled))
                {
                    list.SetEnabled(item, enabled);
                }
            }
        }

        return changes;
    }

    public AutoGatherList()
    { }


    public AutoGatherList(TimedGroup group)
    {
        Name = group.Name;
        Description = group.Description;
        foreach (var n in group.Nodes)
        {
            if (n.Item is Gatherable item)
            {
                Add(item);
            }
        }
    }

    public AutoGatherList(AlarmGroup group)
    {
        Name = group.Name;
        Description = group.Description;
        foreach (var n in group.Alarms)
        {
            if (n.Item is Gatherable item)
            {
                Add(item);
            }
        }
    }
}
