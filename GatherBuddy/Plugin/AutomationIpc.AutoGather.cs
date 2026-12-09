using GatherBuddy.AutoGather.Extensions;
using GatherBuddy.AutoGather.Lists;
using GatherBuddy.Interfaces;
using System;
using System.Collections.Generic;

namespace GatherBuddy.Plugin;

public sealed partial class AutomationIpc
{
    private GatherRun? _gatherRun;
    private readonly Dictionary<string, string> _gatherResults = [];
    private readonly List<string> _gatherResultOrder = [];

    /// <summary> Raised once per IPC gather run with the run's result JSON (same shape as <see cref="AutoGatherGetResult"/>). </summary>
    [EzIPCEvent("AutoGather.RunFinished")]
    public Action<string> AutoGatherRunFinished = null!;

    /// <summary> True when GatherBuddy knows how to gather or fish the item. </summary>
    [EzIPC("AutoGather.CanGather")]
    public bool AutoGatherCanGather(uint itemId)
        => !IsDisposed && ResolveGatherable(itemId) != null;

    /// <summary>
    /// Gather until the bag holds at least the requested quantity of each item, using a temporary auto-gather list.
    /// Returns <c>{ok, runId, state, items, rejected}</c>.
    /// </summary>
    [EzIPC("AutoGather.StartList")]
    public string AutoGatherStartList(string requestJson)
        => OnFramework(() => StartGatherRun(requestJson), Error("Could not start the gather list."));

    /// <summary> Status of the IPC gather run, with per-item progress. </summary>
    [EzIPC("AutoGather.GetRunStatus")]
    public string AutoGatherGetRunStatus()
        => OnFramework(() => Serialize(BuildGatherStatus()), Error("Could not read the gather status."));

    /// <summary> Result JSON of a finished IPC gather run. </summary>
    [EzIPC("AutoGather.GetResult")]
    public string AutoGatherGetResult(string runId)
        => OnFramework(() => GetStoredResult(_gatherResults, runId), Error("Could not read the result."));

    /// <summary> Stop the IPC gather run. Returns false when no IPC gather run is active. </summary>
    [EzIPC("AutoGather.Stop")]
    public bool AutoGatherStop()
        => OnFramework(() =>
        {
            var run = _gatherRun;
            if (run == null)
            {
                return false;
            }

            run.StopRequested = true;
            GatherBuddy.AutoGather?.Enabled = false;
            FinishGatherRun(run, "Stopped through IPC.");
            return true;
        }, false);

    private static IGatherable? ResolveGatherable(uint itemId)
    {
        var gameData = GatherBuddy.GameData;
        if (gameData == null)
        {
            return null;
        }

        if (gameData.Gatherables.TryGetValue(itemId, out var gatherable))
        {
            return gatherable;
        }

        if (gameData.Fishes.TryGetValue(itemId, out var fish))
        {
            return fish;
        }

        return null;
    }

    private string StartGatherRun(string requestJson)
    {
        if (!TryParse<GatherListRequest>(requestJson, out var request, out var error))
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

        var accepted = new List<GatherTarget>();
        var rejected = new List<object>();
        foreach (var (itemId, quantity) in MergeTargets(request.Items))
        {
            var item = ResolveGatherable(itemId);
            if (item == null)
            {
                rejected.Add(new { itemId, name = GetItemName(itemId), reason = "Not a gatherable item or fish." });
            }
            else if (quantity == 0)
            {
                rejected.Add(new { itemId, name = GetItemName(itemId), reason = "Quantity was 0." });
            }
            else
            {
                accepted.Add(new GatherTarget(item, quantity));
            }
        }

        if (accepted.Count == 0)
        {
            return Serialize(new { ok = false, error = "None of the items can be gathered.", rejected });
        }

        var run = new GatherRun(NewRunId(), MakeRunName(request.Name, "Gathering"), DateTime.UtcNow, request.CountRetainers, accepted);

        if (AllTargetsMet(run))
        {
            GatherBuddy.Log.Information($"[AutomationIpc] Gather run '{run.Name}' is already satisfied; finishing immediately.");
            FinishGatherRun(run, "The bag already holds every requested quantity.");
            return Serialize(new { ok = true, runId = run.RunId, state = "completed", items = DescribeGatherTargets(run), rejected });
        }

        RemoveStaleOwnedGatherLists();
        var list = new AutoGatherList
        {
            Name = OwnedListPrefix + run.Name,
            Description = OwnedListMarker,
            Enabled = true,
            UsesRetainerInventory = request.CountRetainers,
        };
        foreach (var target in run.Targets)
        {
            list.Add(target.Item, target.Quantity);
        }

        var manager = _plugin.AutoGatherListsManager;
        if (request.Exclusive)
        {
            foreach (var other in new List<AutoGatherList>(manager.Lists))
            {
                if (!other.Enabled || other.Fallback)
                {
                    continue;
                }

                other.Enabled = false;
                run.DisabledLists.Add(other);
            }
        }

        run.List = list;
        manager.AddList(list);
        manager.SetActiveItems();
        manager.Save();

        GatherBuddy.AutoGather.Enabled = true;
        if (!GatherBuddy.AutoGather.Enabled)
        {
            var status = GatherBuddy.AutoGather.AutoStatus;
            CleanUpGatherRun(run);
            return Serialize(new { ok = false, error = $"Auto-gather refused to start: {status}", rejected });
        }

        _gatherRun = run;
        GatherBuddy.Log.Information($"[AutomationIpc] Started gather run '{run.Name}' ({run.RunId}) with {run.Targets.Count} items.");
        return Serialize(new { ok = true, runId = run.RunId, state = "running", items = DescribeGatherTargets(run), rejected });
    }

    private void UpdateGatherRun()
    {
        var run = _gatherRun;
        if (run == null || GatherBuddy.AutoGather == null || GatherBuddy.AutoGather.Enabled)
        {
            return;
        }

        FinishGatherRun(run, GatherBuddy.AutoGather.AutoStatus);
    }

    private void FinishGatherRun(GatherRun run, string? reason)
    {
        if (ReferenceEquals(_gatherRun, run))
        {
            _gatherRun = null;
        }

        CleanUpGatherRun(run);

        var items = DescribeGatherTargets(run);
        var completed = AllTargetsMet(run);
        var state = completed ? "completed" : "stopped";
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

        GatherBuddy.Log.Information($"[AutomationIpc] Gather run '{run.Name}' ({run.RunId}) finished: {state}.");
        StoreResult(_gatherResults, _gatherResultOrder, run.RunId, json);
        QueueEvent(() => AutoGatherRunFinished?.Invoke(json));
    }

    /// <summary> Deletes the run's temporary list and re-enables the lists it switched off. Safe to call twice. </summary>
    private void CleanUpGatherRun(GatherRun run)
    {
        var manager = _plugin.AutoGatherListsManager;
        if (manager == null)
        {
            return;
        }

        if (run.List != null)
        {
            manager.DeleteList(run.List);
            run.List = null;
        }

        if (run.DisabledLists.Count > 0)
        {
            // Only lists that still exist; the user may have deleted one while the run was going.
            var existing = new HashSet<AutoGatherList>(manager.Lists);
            foreach (var list in run.DisabledLists)
            {
                if (existing.Contains(list))
                {
                    list.Enabled = true;
                }
            }

            run.DisabledLists.Clear();
        }

        manager.SetActiveItems();
        manager.Save();
    }

    private void DisposeGatherRun()
    {
        var run = _gatherRun;
        if (run == null)
        {
            return;
        }

        _gatherRun = null;
        if (GatherBuddy.AutoGather?.Enabled == true)
        {
            GatherBuddy.AutoGather.Enabled = false;
        }

        CleanUpGatherRun(run);
    }

    /// <summary> Lists this class created are deleted when their run ends; anything left over is from a crash or reload. </summary>
    private void RemoveStaleOwnedGatherLists()
    {
        var manager = _plugin.AutoGatherListsManager;
        if (manager == null)
        {
            return;
        }

        var stale = new List<AutoGatherList>();
        foreach (var list in manager.Lists)
        {
            if (list.Description == OwnedListMarker && !ReferenceEquals(list, _gatherRun?.List))
            {
                stale.Add(list);
            }
        }

        if (stale.Count == 0)
        {
            return;
        }

        foreach (var list in stale)
        {
            GatherBuddy.Log.Information($"[AutomationIpc] Removing leftover IPC gather list '{list.Name}'.");
            manager.DeleteList(list);
        }
    }

    private static int GetHave(GatherRun run, IGatherable item)
        => item.GetTotalCount(run.CountRetainers);

    private static bool AllTargetsMet(GatherRun run)
    {
        foreach (var target in run.Targets)
        {
            if (GetHave(run, target.Item) < target.Quantity)
            {
                return false;
            }
        }

        return true;
    }

    private static List<object> DescribeGatherTargets(GatherRun run)
    {
        var items = new List<object>(run.Targets.Count);
        foreach (var target in run.Targets)
        {
            var have = GetHave(run, target.Item);
            items.Add(new
            {
                itemId = target.Item.ItemId,
                name = target.Item.Name[GatherBuddy.Language],
                isFish = GatherBuddy.GameData.Fishes.ContainsKey(target.Item.ItemId),
                target = target.Quantity,
                have,
                remaining = Math.Max(0, (int)target.Quantity - have),
            });
        }

        return items;
    }

    private object BuildGatherStatus()
    {
        var run = _gatherRun;
        return new
        {
            active = run != null,
            runId = run?.RunId,
            name = run?.Name,
            autoGatherEnabled = GatherBuddy.AutoGather.Enabled,
            waiting = GatherBuddy.AutoGather.Waiting,
            statusText = GatherBuddy.AutoGather.AutoStatus,
            items = run != null ? DescribeGatherTargets(run) : null,
        };
    }

    private sealed class GatherRun(string runId, string name, DateTime startedUtc, bool countRetainers, List<GatherTarget> targets)
    {
        public string RunId { get; } = runId;
        public string Name { get; } = name;
        public DateTime StartedUtc { get; } = startedUtc;
        public bool CountRetainers { get; } = countRetainers;
        public List<GatherTarget> Targets { get; } = targets;
        public List<AutoGatherList> DisabledLists { get; } = [];
        public AutoGatherList? List { get; set; }
        public bool StopRequested { get; set; }
    }

    private readonly record struct GatherTarget(IGatherable Item, uint Quantity);

    private sealed class GatherListRequest
    {
        public string? Name { get; set; }
        public List<ItemTargetRequest>? Items { get; set; }
        public bool Exclusive { get; set; } = true;
        public bool CountRetainers { get; set; }
    }
}
