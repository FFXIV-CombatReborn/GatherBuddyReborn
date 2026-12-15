using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using GatherBuddy.Crafting;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;
using System;
using System.Collections.Generic;
using System.Threading;
using Item = Lumina.Excel.Sheets.Item;

namespace GatherBuddy.Plugin;

/// <summary>
/// IPC for plugins that drive GatherBuddy Reborn as one step of a larger automation:
/// run a Vulcan crafting list, run an auto-gather list, or buy items from NPC vendors, and get told when each run ends.
/// <para>
/// Run-management gates take at most one argument. Structured requests and replies are JSON strings (camelCase):
/// failures come back as <c>{"ok":false,"error":"..."}</c>. Runs are tracked by a <c>runId</c>; each subsystem runs one
/// IPC run at a time and announces its end through its <c>RunFinished</c> event, raised on the framework thread after
/// GatherBuddy has finished tearing the run down. See docs/AutomationIPC.md for the full contract.
/// </para>
/// </summary>
public sealed partial class AutomationIpc : IDisposable
{
    public const int ApiVersionNumber = 1;

    /// <summary> Description given to every list this class creates, so stale lists can be recognised and cleaned up. </summary>
    internal const string OwnedListMarker = "Created by the GatherBuddy Reborn automation IPC. Safe to delete.";

    internal const string OwnedListPrefix = "[IPC] ";

    private const int MaxStoredResults = 20;

    private static readonly JsonSerializerSettings JsonSettings = new()
    {
        ContractResolver = new CamelCasePropertyNamesContractResolver(),
        NullValueHandling = NullValueHandling.Ignore,
        Formatting = Formatting.None,
    };

    private readonly GatherBuddy _plugin;
    private readonly EzIPCDisposalToken[] _ipcTokens;
    private readonly Lock _pendingEventsLock = new();
    private readonly List<Action> _pendingEvents = [];
    private int _pendingEventCount;
    private int _disposed;

    private bool IsDisposed
        => Volatile.Read(ref _disposed) != 0;

    public AutomationIpc(GatherBuddy plugin)
    {
        _plugin = plugin;
        _ipcTokens = EzIPC.Init(this, GatherBuddy.InternalName);
        CraftingGatherBridge.QueueEnding += OnCraftingQueueEnding;
        Dalamud.Framework.Update += OnFrameworkUpdate;
        RemoveStaleOwnedGatherLists();
        RemoveStaleOwnedVendorLists();
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        foreach (var token in _ipcTokens)
        {
            try
            {
                token.Dispose();
            }
            catch (Exception ex)
            {
                GatherBuddy.Log?.Error($"[AutomationIpc] Error while unregistering IPC provider: {ex}");
            }
        }

        Dalamud.Framework.Update -= OnFrameworkUpdate;
        CraftingGatherBridge.QueueEnding -= OnCraftingQueueEnding;
        lock (_pendingEventsLock)
        {
            _pendingEvents.Clear();
        }

        VulcanRunFinished = null!;
        AutoGatherRunFinished = null!;
        VendorRunFinished = null!;

        try
        {
            DisposeVulcanRun();
            DisposeGatherRun();
            DisposeVendorRun();
        }
        catch (Exception ex)
        {
            GatherBuddy.Log?.Error($"[AutomationIpc] Error while cleaning up on dispose: {ex}");
        }
    }

#pragma warning disable CA1822 // Mark members as static

    /// <summary> Version of the automation IPC surface. Bumped on breaking changes. </summary>
    [EzIPC("Automation.ApiVersion")]
    public int AutomationApiVersion()
        => ApiVersionNumber;

    /// <summary> True when GatherBuddy is doing anything that an automation run would collide with. </summary>
    [EzIPC("Automation.IsBusy")]
    public bool AutomationIsBusy()
        => OnFramework(() => GetBusyReason() != null, true);

    /// <summary> JSON snapshot of all three subsystems: <c>{busy, busyReason, vulcan, autoGather, vendor}</c>. </summary>
    [EzIPC("Automation.GetState")]
    public string AutomationGetState()
        => OnFramework(() => Serialize(new
        {
            ok = true,
            apiVersion = ApiVersionNumber,
            loggedIn = IsLoggedIn(),
            busy = GetBusyReason() != null,
            busyReason = GetBusyReason(),
            vulcan = BuildVulcanStatus(),
            autoGather = BuildGatherStatus(),
            vendor = BuildVendorStatus(),
        }), Error("Could not read state."));

#pragma warning restore CA1822

    private void OnFrameworkUpdate(IFramework framework)
    {
        if (IsDisposed)
        {
            return;
        }

        try
        {
            UpdateVulcanRun();
            UpdateGatherRun();
            UpdateVendorRun();
        }
        catch (Exception ex)
        {
            GatherBuddy.Log.Error($"[AutomationIpc] Error while tracking runs: {ex}");
        }

        FlushPendingEvents();
    }

    /// <summary>
    /// Events are raised from the framework update that follows the end of a run, so subscribers never run inside
    /// GatherBuddy's own teardown and may immediately start the next run.
    /// </summary>
    private void QueueEvent(Action raise)
    {
        if (IsDisposed)
        {
            return;
        }

        lock (_pendingEventsLock)
        {
            if (!IsDisposed)
            {
                _pendingEvents.Add(raise);
                _pendingEventCount++;
            }
        }
    }

    private void FlushPendingEvents()
    {
        if (IsDisposed || Volatile.Read(ref _pendingEventCount) == 0)
        {
            return;
        }

        Action[] events;
        lock (_pendingEventsLock)
        {
            if (_pendingEvents.Count == 0)
            {
                _pendingEventCount = 0;
                return;
            }

            events = [.. _pendingEvents];
            _pendingEvents.Clear();
            _pendingEventCount = 0;
        }

        foreach (var raise in events)
        {
            if (IsDisposed)
            {
                return;
            }

            try
            {
                raise();
            }
            catch (Exception ex)
            {
                GatherBuddy.Log.Error($"[AutomationIpc] An IPC subscriber threw while handling a RunFinished event: {ex}");
            }
        }
    }

    /// <summary> Runs <paramref name="func"/> on the framework thread, so callers on other threads stay safe. </summary>
    private T OnFramework<T>(Func<T> func, T fallback)
    {
        if (IsDisposed)
        {
            return fallback;
        }

        try
        {
            T Guarded()
                => IsDisposed ? fallback : func();

            if (Dalamud.Framework.IsInFrameworkUpdateThread)
            {
                return Guarded();
            }

            return Dalamud.Framework.RunOnFrameworkThread(Guarded).GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            if (!IsDisposed)
            {
                GatherBuddy.Log?.Error($"[AutomationIpc] IPC call failed: {ex}");
            }
            return fallback;
        }
    }

    /// <summary> Returns why a new run cannot start right now, or null when GatherBuddy is idle. </summary>
    private static string? GetBusyReason()
    {
        if (CraftingGatherBridge.IsQueueActive)
        {
            return "A Vulcan crafting list is running.";
        }

        if (GatherBuddy.AutoGather?.Enabled == true)
        {
            return "Auto-gather is running.";
        }

        if (GatherBuddy.VendorBuyListManager?.IsBusy == true)
        {
            return "A vendor buy list is running.";
        }

        if (GatherBuddy.VendorPurchaseManager?.IsRunning == true)
        {
            return "A vendor purchase is running.";
        }

        if (GatherBuddy.CollectableManager?.IsRunning == true)
        {
            return "Collectable turn-ins are running.";
        }

        return null;
    }

    private static bool IsLoggedIn()
        => Dalamud.ClientState.IsLoggedIn && Dalamud.Objects.LocalPlayer != null;

    private static string? GetStartBlocker()
    {
        if (!IsLoggedIn())
        {
            return "No character is logged in.";
        }

        return GetBusyReason();
    }

    internal static string Serialize(object value)
        => JsonConvert.SerializeObject(value, JsonSettings);

    internal static string Error(string message)
        => Serialize(new { ok = false, error = message });

    private static bool TryParse<T>(string? json, out T request, out string error) where T : class, new()
    {
        request = new T();
        error = string.Empty;
        if (string.IsNullOrWhiteSpace(json))
        {
            error = "Request JSON was empty.";
            return false;
        }

        try
        {
            var parsed = JsonConvert.DeserializeObject<T>(json, JsonSettings);
            if (parsed == null)
            {
                error = "Request JSON was null.";
                return false;
            }

            request = parsed;
            return true;
        }
        catch (Exception ex)
        {
            error = $"Invalid request JSON: {ex.Message}";
            return false;
        }
    }

    private static string NewRunId()
        => Guid.NewGuid().ToString("N");

    private static string MakeRunName(string? name, string fallback)
    {
        var trimmed = string.IsNullOrWhiteSpace(name) ? fallback : name.Trim();
        return trimmed.Length > 60 ? trimmed[..60] : trimmed;
    }

    private static void StoreResult(Dictionary<string, string> store, List<string> order, string runId, string json)
    {
        store[runId] = json;
        order.Add(runId);
        while (order.Count > MaxStoredResults)
        {
            store.Remove(order[0]);
            order.RemoveAt(0);
        }
    }

    private static string GetStoredResult(Dictionary<string, string> store, string? runId)
    {
        if (string.IsNullOrWhiteSpace(runId))
        {
            return Error("runId was empty.");
        }

        return store.TryGetValue(runId, out var json)
            ? json
            : Error($"No finished run with id '{runId}'. Runs still in progress have no result yet, and only the last {MaxStoredResults} results are kept.");
    }

    internal static string GetItemName(uint itemId)
    {
        var sheet = Dalamud.GameData.GetExcelSheet<Item>();
        return sheet != null && sheet.TryGetRow(itemId, out var item)
            ? item.Name.ExtractText()
            : $"Item {itemId}";
    }

    internal static bool IsMarketable(uint itemId)
    {
        var sheet = Dalamud.GameData.GetExcelSheet<Item>();
        return sheet != null && sheet.TryGetRow(itemId, out var item) && item.ItemSearchCategory.RowId != 0;
    }

    /// <summary> Bag and crystal counts split by quality; the armoury chest and equipped gear are not counted. </summary>
    internal static unsafe (int NQ, int HQ) GetBagCounts(uint itemId)
    {
        var inventory = InventoryManager.Instance();
        if (inventory == null || itemId == 0)
        {
            return (0, 0);
        }

        var nq = inventory->GetInventoryItemCount(itemId, false, false, false);
        var hq = inventory->GetInventoryItemCount(itemId, true, false, false);
        return (nq, hq);
    }

    internal static int GetBagCount(uint itemId)
    {
        var (nq, hq) = GetBagCounts(itemId);
        return nq + hq;
    }

    private static double SecondsSince(DateTime startedUtc)
        => Math.Round((DateTime.UtcNow - startedUtc).TotalSeconds, 1);

    /// <summary> Drops item id 0 and merges repeated ids, keeping the largest quantity and the order ids first appear in. </summary>
    private static List<(uint ItemId, uint Quantity)> MergeTargets(List<ItemTargetRequest> items)
    {
        var merged = new List<(uint ItemId, uint Quantity)>(items.Count);
        var index = new Dictionary<uint, int>(items.Count);
        foreach (var item in items)
        {
            if (item == null || item.ItemId == 0)
            {
                continue;
            }

            if (index.TryGetValue(item.ItemId, out var at))
            {
                if (item.Quantity > merged[at].Quantity)
                {
                    merged[at] = (item.ItemId, item.Quantity);
                }
            }
            else
            {
                index[item.ItemId] = merged.Count;
                merged.Add((item.ItemId, item.Quantity));
            }
        }

        return merged;
    }

    /// <summary> Shared shape of an item target in gather and vendor requests: have at least <c>quantity</c> in the bag. </summary>
    private sealed class ItemTargetRequest
    {
        public uint ItemId { get; set; }
        public uint Quantity { get; set; }
    }
}
