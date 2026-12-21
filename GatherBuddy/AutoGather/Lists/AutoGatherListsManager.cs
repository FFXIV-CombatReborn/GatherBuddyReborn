using GatherBuddy.Config.Settings;
using GatherBuddy.Interfaces;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Runtime.InteropServices;

namespace GatherBuddy.AutoGather.Lists;

public class ManualOrderSortMode : ISortMode<AutoGatherList>
{
    public IEnumerable<FileSystem<AutoGatherList>.IPath> GetChildren(FileSystem<AutoGatherList>.Folder folder)
    {
        var leaves = new List<FileSystem<AutoGatherList>.Leaf>(folder.GetLeaves());
        leaves.Sort(static (lhs, rhs) =>
        {
            var order = lhs.Value.Order.CompareTo(rhs.Value.Order);
            return order != 0 ? order : StringComparer.OrdinalIgnoreCase.Compare(lhs.Name, rhs.Name);
        });
        var children = new List<FileSystem<AutoGatherList>.IPath>(folder.GetSubFolders());
        children.AddRange(leaves);
        return children;
    }
}

public partial class AutoGatherListsManager : IDisposable
{
    public event Action? ActiveItemsChanged;
    internal int ActiveItemsRevision { get; private set; }

    private const string FileName = "auto_gather_lists.json";
    private const string FileNameFallback = "gather_window.json";

    private static readonly ConfigSiblingFile SaveFile = new(FileName, 1);

    private readonly FileSystem<AutoGatherList> _fileSystem;
    private readonly List<(IGatherable Item, uint Quantity)> _activeItems = [];
    private readonly List<(IGatherable Item, uint Quantity)> _fallbackItems = [];
    private readonly HashSet<IGatherable> _localInventoryActiveItems = [];
    public static ManualOrderSortMode SortMode { get; } = new();

    public FileSystem<AutoGatherList> FileSystem
        => _fileSystem;

    public IEnumerable<AutoGatherList> Lists
        => _fileSystem.Values;

    public ReadOnlyCollection<(IGatherable Item, uint Quantity)> ActiveItems
        => _activeItems.AsReadOnly();

    public ReadOnlyCollection<(IGatherable Item, uint Quantity)> FallbackItems
        => _fallbackItems.AsReadOnly();

    internal bool UsesRetainerInventory(IGatherable item)
        => !_localInventoryActiveItems.Contains(GatherableSources.Canonical(item));

    public AutoGatherListsManager()
    {
        _fileSystem = new FileSystem<AutoGatherList>();
        _fileSystem.Changed += OnFileSystemChanged;
    }

    private AutoGatherListsManager(AutoGatherList.Config[] configs)
    {
        _fileSystem = new FileSystem<AutoGatherList>();
        var change = false;

        foreach (var cfg in configs)
        {
            change |= AutoGatherList.FromConfig(cfg, out var list);

            var folderPath = string.IsNullOrEmpty(list.FolderPath) ? string.Empty : list.FolderPath;

            if (folderPath == list.Name)
            {
                folderPath = string.Empty;
                change = true;
            }

            var folderNames = folderPath.Split('/', StringSplitOptions.RemoveEmptyEntries);

            var folder = _fileSystem.Root;
            foreach (var folderName in folderNames)
            {
                (folder, _) = _fileSystem.FindOrCreateFolder(folder, folderName);
            }

            try
            {
                _fileSystem.CreateLeaf(folder, list.Name, list);
            }
            catch
            {
                _fileSystem.CreateDuplicateLeaf(folder, list.Name, list);
                change = true;
            }
        }

        if (change)
        {
            Save();
        }

        _fileSystem.Changed += OnFileSystemChanged;
        SetActiveItems();
    }

    private void OnFileSystemChanged(FileSystemChangeType type, FileSystem<AutoGatherList>.IPath changedObject, FileSystem<AutoGatherList>.IPath? previousParent, FileSystem<AutoGatherList>.IPath? newParent)
    {
        // Not renumbering the source folder on ObjectRemoved or ObjectMoved makes the numbering sparse, but it's fine for ordering.
        if (type is FileSystemChangeType.ObjectMoved or FileSystemChangeType.LeafAdded && changedObject is FileSystem<AutoGatherList>.Leaf newLeaf)
        {
            int? maxOrder = null;
            foreach (var leaf in newLeaf.Parent.GetLeaves())
            {
                if (leaf != newLeaf && (maxOrder == null || leaf.Value.Order > maxOrder.Value))
                {
                    maxOrder = leaf.Value.Order;
                }
            }

            newLeaf.Value.Order = (maxOrder ?? 0) + 1;
            Save();
        }
    }

    public void Dispose()
    {
        GC.SuppressFinalize(this);
    }

    public void SetActiveItems(bool removeCompletedItems = false)
    {
        RefreshActiveItems();
        if (removeCompletedItems && RemoveCompletedItemsFromEnabledLists(null))
        {
            Save();
            RefreshActiveItems();
        }

        ActiveItemsRevision++;
        ActiveItemsChanged?.Invoke();
    }

    private void RefreshActiveItems()
    {
        _activeItems.Clear();
        _fallbackItems.Clear();
        _localInventoryActiveItems.Clear();

        var totals = new Dictionary<(IGatherable Item, bool Fallback), (long Quantity, bool UsesRetainerInventory)>();
        foreach (var path in _fileSystem.Root.GetAllDescendants(SortMode))
        {
            if (path is not FileSystem<AutoGatherList>.Leaf { Value: { Enabled: true } list })
            {
                continue;
            }

            foreach (var listItem in list.Items)
            {
                var listQuantity = list.Quantities[listItem];
                if (!list.EnabledItems[listItem])
                {
                    continue;
                }

                ref var total = ref CollectionsMarshal.GetValueRefOrAddDefault(totals, (listItem, list.Fallback), out var exists);
                total = exists
                    ? (total.Quantity + listQuantity, total.UsesRetainerInventory && list.UsesRetainerInventory)
                    : (listQuantity, list.UsesRetainerInventory);
            }
        }

        foreach (var ((item, fallback), (totalQuantity, usesRetainerInventory)) in totals)
        {
            var quantity = (uint)Math.Min(totalQuantity, uint.MaxValue);
            if (fallback)
            {
                _fallbackItems.Add((item, quantity));
            }
            else
            {
                if (!usesRetainerInventory)
                {
                    _localInventoryActiveItems.Add(item);
                }

                _activeItems.Add((item, quantity));
            }
        }
    }

    public void Save()
        => SaveFile.Save(() =>
        {
            List<AutoGatherList> allLists = [.. _fileSystem.Values];
            foreach (var list in allLists)
            {
                if (_fileSystem.TryGetValue(list, out var leaf))
                {
                    list.FolderPath = leaf.Parent.IsRoot ? string.Empty : leaf.Parent.FullName();
                }
            }

            return JToken.FromObject(allLists.ConvertAll(p => new AutoGatherList.Config(p)));
        });

    public static AutoGatherListsManager Load()
    {
        static AutoGatherList.Config[] Parse(JToken token, int _)
            => token.ToObject<AutoGatherList.Config[]>() ?? throw new InvalidDataException("The file is empty.");

        var configs = SaveFile.Load(Parse, "Auto-gather lists");
        if (configs == null && !SaveFile.Exists)
        {
            configs = new ConfigSiblingFile(FileNameFallback, 1).Load(Parse, "Auto-gather lists from the gather window", false);
        }

        return configs != null ? new AutoGatherListsManager(configs) : new AutoGatherListsManager();
    }
}
