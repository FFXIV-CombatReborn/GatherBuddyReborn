using GatherBuddy.Vulcan.Vendors;
using System;
using System.Collections.Generic;

namespace GatherBuddy.Plugin;

public sealed partial class AutomationIpc
{
    private const uint GilItemId = 1;

    private VendorRun? _vendorRun;
    private readonly Dictionary<string, string> _vendorResults = [];
    private readonly List<string> _vendorResultOrder = [];

    /// <summary> Raised once per IPC vendor run with the run's result JSON (same shape as <see cref="VendorGetResult"/>). </summary>
    [EzIPCEvent("Vendor.RunFinished")]
    public Action<string> VendorRunFinished = null!;

    /// <summary> True when Vulcan's vendor automation can buy the item from an NPC (any currency). </summary>
    [EzIPC("Vendor.CanBuy")]
    public bool VendorCanBuy(uint itemId)
        => OnFramework(() => GatherBuddy.VendorBuyListManager != null && VendorBuyListManager.CanAddSupportedItem(itemId), false);

    /// <summary>
    /// Buy from NPC vendors until the bag holds at least the requested quantity of each item, using a temporary vendor
    /// buy list. Returns <c>{ok, runId, state, items, rejected}</c>.
    /// </summary>
    [EzIPC("Vendor.StartList")]
    public string VendorStartList(string requestJson)
        => OnFramework(() => StartVendorRun(requestJson), Error("Could not start the vendor list."));

    /// <summary> Status of the IPC vendor run, with per-item progress. </summary>
    [EzIPC("Vendor.GetRunStatus")]
    public string VendorGetRunStatus()
        => OnFramework(() => Serialize(BuildVendorStatus()), Error("Could not read the vendor status."));

    /// <summary> Result JSON of a finished IPC vendor run. </summary>
    [EzIPC("Vendor.GetResult")]
    public string VendorGetResult(string runId)
        => OnFramework(() => GetStoredResult(_vendorResults, runId), Error("Could not read the result."));

    /// <summary> Stop the IPC vendor run. The run reports its result once the shop window has closed. </summary>
    [EzIPC("Vendor.Stop")]
    public bool VendorStop()
        => OnFramework(() =>
        {
            var run = _vendorRun;
            if (run == null)
            {
                return false;
            }

            run.StopRequested = true;
            GatherBuddy.VendorBuyListManager?.Stop();
            return true;
        }, false);

    private string StartVendorRun(string requestJson)
    {
        if (!TryParse<VendorListRequest>(requestJson, out var request, out var error))
        {
            return Error(error);
        }

        if (request.Items == null || request.Items.Count == 0)
        {
            return Error("Request had no items.");
        }

        var blocker = GetStartBlocker();
        if (blocker != null)
        {
            return Error(blocker);
        }

        if (!VendorAutomationRequirements.IsAvailable)
        {
            return Error(VendorAutomationRequirements.UnavailableStatusText);
        }

        // VendorBuyListManager.Update keeps these caches loading in the background.
        if (!VendorShopResolver.IsInitialized || !VendorNpcLocationCache.IsInitialized)
        {
            return Error("Vendor data is still loading. Try again in a few seconds.");
        }

        var manager = GatherBuddy.VendorBuyListManager;
        if (manager == null)
        {
            return Error("Vendor manager is unavailable.");
        }

        var targets = new List<VendorBuyListManager.VendorTargetRequest>();
        var rejected = new List<object>();
        var rejectedIds = new HashSet<uint>();

        void Reject(uint itemId, string itemName, string reason)
        {
            rejectedIds.Add(itemId);
            rejected.Add(new { itemId, name = itemName, reason });
        }

        foreach (var (itemId, quantity) in MergeTargets(request.Items))
        {
            if (quantity == 0)
            {
                Reject(itemId, GetItemName(itemId), "Quantity was 0.");
            }
            else if (!VendorBuyListManager.CanAddSupportedItem(itemId))
            {
                Reject(itemId, GetItemName(itemId), "No supported NPC vendor sells this item.");
            }
            else
            {
                targets.Add(new VendorBuyListManager.VendorTargetRequest(itemId, quantity));
            }
        }

        if (targets.Count == 0)
        {
            return Serialize(new { ok = false, error = "None of the items can be bought from a supported NPC vendor.", rejected });
        }

        var name = MakeRunName(request.Name, "Vendor");
        var list = manager.CreateList(OwnedListPrefix + name, setActive: false);
        manager.TrySetTargets(list.Id, targets, selectList: false, openWindow: false, announce: false);

        if (request.GilOnly)
        {
            var notGil = new List<VendorBuyListEntry>();
            foreach (var entry in list.Entries)
            {
                if (entry.CurrencyItemId != GilItemId)
                {
                    notGil.Add(entry);
                }
            }

            foreach (var entry in notGil)
            {
                Reject(entry.ItemId, entry.ItemName, $"Only sold for {entry.CurrencyName}, and the request asked for gil vendors only.");
                manager.RemoveEntry(entry.Id);
            }
        }

        foreach (var target in targets)
        {
            if (!rejectedIds.Contains(target.ItemId) && !HasEntryFor(list, target.ItemId))
            {
                Reject(target.ItemId, GetItemName(target.ItemId), "Could not add the item to a vendor list.");
            }
        }

        var run = new VendorRun(NewRunId(), name, DateTime.UtcNow, list.Id);
        if (list.Entries.Count == 0)
        {
            manager.DeleteList(list.Id);
            return Serialize(new { ok = false, error = "None of the items can be bought from a supported NPC vendor.", rejected });
        }

        if (NothingLeftToBuy(list))
        {
            GatherBuddy.Log.Information($"[AutomationIpc] Vendor run '{run.Name}' is already satisfied; finishing immediately.");
            FinishVendorRun(run, "The bag already holds every requested quantity.");
            return Serialize(new { ok = true, runId = run.RunId, state = "completed", rejected });
        }

        var result = manager.Start(list.Id);
        if (result is not (VendorBuyListManager.StartResult.Started or VendorBuyListManager.StartResult.WaitingForPreviousInteraction))
        {
            var status = manager.StatusText;
            manager.DeleteList(list.Id);
            return Serialize(new { ok = false, error = $"Vendor automation did not start ({result}): {status}", rejected });
        }

        _vendorRun = run;
        GatherBuddy.Log.Information($"[AutomationIpc] Started vendor run '{run.Name}' ({run.RunId}) with {list.Entries.Count} items.");
        return Serialize(new { ok = true, runId = run.RunId, state = "running", items = DescribeVendorEntries(run), rejected });
    }

    private void UpdateVendorRun()
    {
        var run = _vendorRun;
        if (run == null || GatherBuddy.VendorBuyListManager == null || GatherBuddy.VendorBuyListManager.IsBusy)
        {
            return;
        }

        FinishVendorRun(run, GatherBuddy.VendorBuyListManager.StatusText);
    }

    private void FinishVendorRun(VendorRun run, string? reason)
    {
        if (ReferenceEquals(_vendorRun, run))
        {
            _vendorRun = null;
        }

        var items = DescribeVendorEntries(run);
        var list = GetVendorList(run);
        var completed = list != null && NothingLeftToBuy(list);
        var state = completed ? "completed" : "stopped";
        CleanUpVendorRun(run);

        var json = Serialize(new
        {
            ok = true,
            runId = run.RunId,
            name = run.Name,
            state,
            reason = completed ? null : reason,
            stoppedByCaller = run.StopRequested,
            durationSeconds = SecondsSince(run.StartedUtc),
            items,
        });

        GatherBuddy.Log.Information($"[AutomationIpc] Vendor run '{run.Name}' ({run.RunId}) finished: {state}.");
        StoreResult(_vendorResults, _vendorResultOrder, run.RunId, json);
        QueueEvent(() => VendorRunFinished?.Invoke(json));
    }

    private static VendorBuyListDefinition? GetVendorList(VendorRun run)
        => VendorBuyListManager.GetList(run.ListId);

    private static bool HasEntryFor(VendorBuyListDefinition list, uint itemId)
    {
        foreach (var entry in list.Entries)
        {
            if (entry.ItemId == itemId)
            {
                return true;
            }
        }

        return false;
    }

    private static bool NothingLeftToBuy(VendorBuyListDefinition list)
    {
        foreach (var entry in list.Entries)
        {
            if (VendorBuyListManager.GetRemainingQuantity(entry) != 0)
            {
                return false;
            }
        }

        return true;
    }

    private static void CleanUpVendorRun(VendorRun run)
    {
        var manager = GatherBuddy.VendorBuyListManager;
        if (manager == null || manager.IsBusy || GetVendorList(run) == null)
        {
            return;
        }

        manager.DeleteList(run.ListId);
    }

    /// <summary> Vendor lists this class created are deleted when their run ends; anything left over is from a crash or reload. </summary>
    private static void RemoveStaleOwnedVendorLists()
    {
        var manager = GatherBuddy.VendorBuyListManager;
        if (manager == null || manager.IsBusy)
        {
            return;
        }

        var stale = new List<VendorBuyListDefinition>();
        foreach (var list in VendorBuyListManager.Lists)
        {
            if (list.Name.StartsWith(OwnedListPrefix, StringComparison.Ordinal))
            {
                stale.Add(list);
            }
        }

        foreach (var list in stale)
        {
            GatherBuddy.Log.Information($"[AutomationIpc] Removing leftover IPC vendor list '{list.Name}'.");
            manager.DeleteList(list.Id);
        }
    }

    private void DisposeVendorRun()
    {
        var run = _vendorRun;
        if (run == null)
        {
            return;
        }

        _vendorRun = null;
        GatherBuddy.VendorBuyListManager?.Stop();
    }

    private static List<object> DescribeVendorEntries(VendorRun run)
    {
        var manager = GatherBuddy.VendorBuyListManager;
        var list = GetVendorList(run);
        if (manager == null || list == null)
        {
            return [];
        }

        var items = new List<object>(list.Entries.Count);
        foreach (var entry in list.Entries)
        {
            items.Add(new
            {
                itemId = entry.ItemId,
                name = entry.ItemName,
                target = entry.TargetQuantity,
                have = Math.Max(0, VendorBuyListManager.GetCurrentInventoryAndArmoryCount(entry.ItemId)),
                remaining = VendorBuyListManager.GetRemainingQuantity(entry),
                unitCost = entry.Cost,
                currency = entry.CurrencyName,
                vendor = entry.VendorNpcName,
            });
        }

        return items;
    }

    private object BuildVendorStatus()
    {
        var run = _vendorRun;
        var manager = GatherBuddy.VendorBuyListManager;
        return new
        {
            active = run != null,
            runId = run?.RunId,
            name = run?.Name,
            busy = manager?.IsBusy ?? false,
            statusText = manager?.StatusText,
            items = run != null ? DescribeVendorEntries(run) : null,
        };
    }

    private sealed class VendorRun(string runId, string name, DateTime startedUtc, Guid listId)
    {
        public string RunId { get; } = runId;
        public string Name { get; } = name;
        public DateTime StartedUtc { get; } = startedUtc;
        public Guid ListId { get; } = listId;
        public bool StopRequested { get; set; }
    }

    private sealed class VendorListRequest
    {
        public string? Name { get; set; }
        public List<ItemTargetRequest>? Items { get; set; }
        public bool GilOnly { get; set; } = true;
    }
}
