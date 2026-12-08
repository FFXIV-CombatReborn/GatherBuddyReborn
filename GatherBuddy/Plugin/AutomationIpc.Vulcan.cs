using System;
using System.Collections.Generic;
using GatherBuddy.Crafting;
using GatherBuddy.Vulcan.Vendors;
using Lumina.Excel.Sheets;

namespace GatherBuddy.Plugin;

public sealed partial class AutomationIpc
{
    private VulcanRun? _vulcanRun;
    private readonly Dictionary<string, string> _vulcanResults     = new();
    private readonly List<string>               _vulcanResultOrder = new();

    /// <summary> Raised once per IPC crafting run with the run's result JSON (same shape as <see cref="VulcanGetResult"/>). </summary>
    [EzIPCEvent("Vulcan.RunFinished")]
    public Action<string> VulcanRunFinished = null!;

#pragma warning disable CA1822 // Mark members as static

    /// <summary>
    /// Dry run: resolve a crafting request into final crafts, precrafts and raw materials with bag counts and where each
    /// material can come from, without starting anything. Use it to buy what Vulcan cannot gather before calling StartList.
    /// </summary>
    [EzIPC("Vulcan.GetPlan")]
    public string VulcanGetPlan(string requestJson)
        => OnFramework(() =>
        {
            if (!TryBuildCraftingList(requestJson, out var list, out var finals, out var error))
                return Error(error);

            var plan = list.CreatePlan();

            var finalItems = new List<object>(finals.Count);
            foreach (var final in finals)
                finalItems.Add(DescribeFinal(final, plan));

            var precrafts = new List<object>();
            foreach (var recipe in plan.Recipes)
            {
                if (!recipe.IsOriginalRecipe)
                    precrafts.Add(DescribePrecraft(recipe));
            }

            var materialIds = new List<uint>(plan.Materials.Keys);
            materialIds.Sort();
            var materials = new List<object>(materialIds.Count);
            foreach (var itemId in materialIds)
                materials.Add(DescribeMaterial(itemId, plan.Materials[itemId]));

            return Serialize(new
            {
                ok     = true,
                finals = finalItems,
                precrafts,
                materials,
            });
        }, Error("Could not build the plan."));

    /// <summary> Start a Vulcan crafting list built from the request. Returns <c>{ok, runId, crafts}</c>. </summary>
    [EzIPC("Vulcan.StartList")]
    public string VulcanStartList(string requestJson)
        => OnFramework(() => StartVulcanRun(requestJson), Error("Could not start the crafting list."));

    /// <summary> Status of the crafting list that is running now, whether an IPC caller or the user started it. </summary>
    [EzIPC("Vulcan.GetStatus")]
    public string VulcanGetStatus()
        => OnFramework(() => Serialize(BuildVulcanStatus()), Error("Could not read the crafting status."));

    /// <summary> Result JSON of a finished IPC crafting run. </summary>
    [EzIPC("Vulcan.GetResult")]
    public string VulcanGetResult(string runId)
        => OnFramework(() => GetStoredResult(_vulcanResults, runId), Error("Could not read the result."));

    /// <summary> Pause the IPC crafting run. Returns false when no IPC run is active or it is already paused. </summary>
    [EzIPC("Vulcan.Pause")]
    public bool VulcanPause()
        => OnFramework(() =>
        {
            var processor = GetOwnedQueueProcessor();
            if (processor == null || processor.Paused)
                return false;

            CraftingGatherBridge.PauseQueue("Paused through IPC.");
            return processor.Paused;
        }, false);

    /// <summary> Resume the IPC crafting run. Returns false when no IPC run is paused. </summary>
    [EzIPC("Vulcan.Resume")]
    public bool VulcanResume()
        => OnFramework(() =>
        {
            var processor = GetOwnedQueueProcessor();
            if (processor == null || !processor.Paused)
                return false;

            processor.Resume();
            return !processor.Paused;
        }, false);

    /// <summary> Stop the IPC crafting run. Lists the user started themselves are never stopped through IPC. </summary>
    [EzIPC("Vulcan.Stop")]
    public bool VulcanStop()
        => OnFramework(() =>
        {
            if (GetOwnedQueueProcessor() == null)
                return false;

            CraftingGatherBridge.StopQueue();
            return true;
        }, false);

#pragma warning restore CA1822

    private string StartVulcanRun(string requestJson)
    {
        if (!TryBuildCraftingList(requestJson, out var list, out var finals, out var error))
            return Error(error);

        var blocker = GetStartBlocker();
        if (blocker != null)
            return Error(blocker);

        var run = new VulcanRun(NewRunId(), list.Name, DateTime.UtcNow, list.SkipIfEnough && list.SkipFinalIfEnough);
        foreach (var final in finals)
        {
            var (nq, hq) = GetBagCounts(final.ItemId);
            run.Finals.Add(final with { BaselineNQ = nq, BaselineHQ = hq });
        }

        var executionPlan = CraftingExecutionPlan.Create(list);
        if (executionPlan.QueueView.Count == 0)
        {
            GatherBuddy.Log.Information($"[AutomationIpc] Crafting run '{run.Name}' has nothing to craft; finishing immediately.");
            FinishVulcanRun(run, null, "completed", "Nothing to craft: the bag already covers the request.");
            return Serialize(new { ok = true, runId = run.RunId, crafts = 0, state = "completed" });
        }

        GatherBuddy.Log.Information($"[AutomationIpc] Starting crafting run '{run.Name}' ({run.RunId}) with {executionPlan.QueueView.Count} crafts.");
        CraftingGatherBridge.StartQueueCraftAndGather(executionPlan, list.Consumables);
        run.Processor = CraftingGatherBridge.ActiveQueueProcessor;
        if (run.Processor == null)
            return Error("Vulcan did not start the crafting list.");

        _vulcanRun = run;
        return Serialize(new { ok = true, runId = run.RunId, crafts = executionPlan.QueueView.Count, state = "running" });
    }

    private CraftingQueueProcessor? GetOwnedQueueProcessor()
    {
        if (_vulcanRun?.Processor == null)
            return null;

        return ReferenceEquals(CraftingGatherBridge.ActiveQueueProcessor, _vulcanRun.Processor)
            ? _vulcanRun.Processor
            : null;
    }

    private void OnCraftingQueueEnding(CraftingQueueProcessor processor, bool stopped)
    {
        var run = _vulcanRun;
        if (run == null || !ReferenceEquals(processor, run.Processor))
            return;

        FinishVulcanRun(run, processor, stopped ? "stopped" : "completed", stopped ? "The crafting list was stopped." : null);
    }

    /// <summary> Catches runs that ended without the bridge announcing it, e.g. when another list replaced ours. </summary>
    private void UpdateVulcanRun()
    {
        var run = _vulcanRun;
        if (run == null)
            return;

        if (ReferenceEquals(CraftingGatherBridge.ActiveQueueProcessor, run.Processor))
            return;

        FinishVulcanRun(run, null, "stopped", "The crafting list ended without completing (it was replaced or torn down).");
    }

    private void FinishVulcanRun(VulcanRun run, CraftingQueueProcessor? processor, string state, string? reason)
    {
        if (ReferenceEquals(_vulcanRun, run))
            _vulcanRun = null;

        var skippedRecipeIds = new HashSet<uint>();
        if (processor != null)
        {
            foreach (var item in processor.Queue)
            {
                if (item.Options.Skipping)
                    skippedRecipeIds.Add(item.RecipeId);
            }
        }

        var items        = new List<object>(run.Finals.Count);
        var allSucceeded = true;
        foreach (var final in run.Finals)
        {
            var (nq, hq)    = GetBagCounts(final.ItemId);
            var gainedNQ    = Math.Max(0, nq - final.BaselineNQ);
            var gainedHQ    = Math.Max(0, hq - final.BaselineHQ);
            var shortfall   = run.CountsBagTowardsFinals
                ? Math.Max(0, final.RequestedItems - (nq + hq))
                : Math.Max(0, final.RequestedItems - (gainedNQ + gainedHQ));
            allSucceeded &= shortfall == 0;
            items.Add(new
            {
                recipeId       = final.RecipeId,
                itemId         = final.ItemId,
                name           = final.Name,
                requestedItems = final.RequestedItems,
                gainedNq       = gainedNQ,
                gainedHq       = gainedHQ,
                inBagNq        = nq,
                inBagHq        = hq,
                shortfall,
                skipped = skippedRecipeIds.Contains(final.RecipeId),
            });
        }

        var json = Serialize(new
        {
            ok              = true,
            runId           = run.RunId,
            name            = run.Name,
            state,
            reason,
            allSucceeded,
            durationSeconds = SecondsSince(run.StartedUtc),
            items,
        });

        GatherBuddy.Log.Information($"[AutomationIpc] Crafting run '{run.Name}' ({run.RunId}) finished: {state}.");
        StoreResult(_vulcanResults, _vulcanResultOrder, run.RunId, json);
        QueueEvent(() => VulcanRunFinished?.Invoke(json));
    }

    private object BuildVulcanStatus()
    {
        var processor = CraftingGatherBridge.ActiveQueueProcessor;
        if (processor == null)
            return new { active = false };

        var owned   = GetOwnedQueueProcessor() != null;
        var current = processor.CurrentRecipeItem;
        var recipe  = current != null ? RecipeManager.GetRecipe(current.RecipeId) : null;
        return new
        {
            active          = true,
            owner           = owned ? "ipc" : "user",
            runId           = owned ? _vulcanRun?.RunId : null,
            name            = owned ? _vulcanRun?.Name : null,
            state           = processor.CurrentState.ToString(),
            paused          = processor.Paused,
            pauseReason     = string.IsNullOrEmpty(processor.PauseReason) ? null : processor.PauseReason,
            queueIndex      = processor.CurrentQueueIndex,
            queueCount      = processor.QueueCount,
            currentRecipeId = current?.RecipeId,
            currentItemName = recipe?.ItemResult.Value.Name.ExtractText(),
            autoGatherStatus = processor.CurrentState == CraftingQueueProcessor.QueueState.WaitingForGather
                ? GatherBuddy.AutoGather.AutoStatus
                : null,
        };
    }

    private static bool TryBuildCraftingList(string requestJson, out CraftingListDefinition list, out List<FinalTarget> finals,
        out string error)
    {
        list   = new CraftingListDefinition();
        finals = new List<FinalTarget>();
        if (!TryParse<CraftListRequest>(requestJson, out var request, out error))
            return false;

        if (request.Recipes == null || request.Recipes.Count == 0)
        {
            error = "Request had no recipes.";
            return false;
        }

        list = new CraftingListDefinition
        {
            ID                = -1,
            Name              = OwnedListPrefix + MakeRunName(request.Name, "Crafting"),
            SkipIfEnough      = request.SkipIfEnough,
            SkipFinalIfEnough = request.SkipFinalIfEnough,
            UseAllHQ          = request.UseAllHq,
            RetainerRestock   = request.RetainerRestock,
            Repair            = request.Repair,
            RepairPercent     = Math.Clamp(request.RepairPercent, 0, 99),
            Materia           = request.ExtractMateria,
        };

        foreach (var entry in request.Recipes)
        {
            if (!TryResolveRecipe(entry, out var recipe, out error))
                return false;

            var amountResult = Math.Max(1, (int)recipe.AmountResult);
            var crafts = entry.Crafts > 0
                ? entry.Crafts
                : entry.Items > 0
                    ? (int)Math.Ceiling((double)entry.Items / amountResult)
                    : 0;
            if (crafts <= 0)
            {
                error = $"Recipe {recipe.RowId} needs a positive 'crafts' or 'items' count.";
                return false;
            }

            var existing = list.Recipes.Find(r => r.RecipeId == recipe.RowId);
            if (existing != null)
            {
                existing.Quantity      += crafts;
                existing.Options.NQOnly |= entry.QuickSynth;
            }
            else
            {
                var item = new CraftingListItem(recipe.RowId, crafts);
                item.Options.NQOnly = entry.QuickSynth;
                list.Recipes.Add(item);
            }

            var resultItemId = recipe.ItemResult.RowId;
            var finalIndex   = finals.FindIndex(f => f.RecipeId == recipe.RowId);
            if (finalIndex >= 0)
                finals[finalIndex] = finals[finalIndex] with { RequestedItems = finals[finalIndex].RequestedItems + crafts * amountResult };
            else
                finals.Add(new FinalTarget(recipe.RowId, resultItemId, GetItemName(resultItemId), GetJobAbbreviation(recipe),
                    crafts * amountResult, 0, 0));
        }

        return true;
    }

    private static bool TryResolveRecipe(CraftRecipeRequest entry, out Recipe recipe, out string error)
    {
        recipe = default;
        error  = string.Empty;
        if (entry.RecipeId != 0)
        {
            var byId = RecipeManager.GetRecipe(entry.RecipeId);
            if (byId == null || byId.Value.ItemResult.RowId == 0)
            {
                error = $"No recipe with id {entry.RecipeId}.";
                return false;
            }

            recipe = byId.Value;
            return true;
        }

        if (entry.ItemId == 0)
        {
            error = "Each recipe entry needs a 'recipeId' or an 'itemId'.";
            return false;
        }

        foreach (var candidate in RecipeManager.GetRecipesForItem(entry.ItemId))
        {
            if (string.IsNullOrWhiteSpace(entry.Job) || JobMatches(candidate, entry.Job))
            {
                recipe = candidate;
                return true;
            }
        }

        error = string.IsNullOrWhiteSpace(entry.Job)
            ? $"Item {entry.ItemId} has no crafting recipe."
            : $"Item {entry.ItemId} has no recipe for job '{entry.Job}'.";
        return false;
    }

    private static bool JobMatches(Recipe recipe, string job)
    {
        var classJobId = recipe.CraftType.RowId + 8;
        if (uint.TryParse(job, out var numeric))
            return numeric == classJobId;

        var sheet = Dalamud.GameData.GetExcelSheet<ClassJob>();
        if (sheet == null || !sheet.TryGetRow(classJobId, out var classJob))
            return false;

        return string.Equals(classJob.Abbreviation.ExtractText(), job, StringComparison.OrdinalIgnoreCase)
         || string.Equals(classJob.Name.ExtractText(), job, StringComparison.OrdinalIgnoreCase)
         || string.Equals(classJob.NameEnglish.ExtractText(), job, StringComparison.OrdinalIgnoreCase);
    }

    private static string GetJobAbbreviation(Recipe recipe)
    {
        var sheet = Dalamud.GameData.GetExcelSheet<ClassJob>();
        return sheet != null && sheet.TryGetRow(recipe.CraftType.RowId + 8, out var classJob)
            ? classJob.Abbreviation.ExtractText()
            : string.Empty;
    }

    private static object DescribeFinal(FinalTarget final, CraftingListPlan plan)
    {
        var planned = plan.OriginalRecipes.Find(r => r.RecipeId == final.RecipeId);
        var (nq, hq) = GetBagCounts(final.ItemId);
        return new
        {
            recipeId       = final.RecipeId,
            itemId         = final.ItemId,
            name           = final.Name,
            job            = final.Job,
            requestedItems = final.RequestedItems,
            plannedCrafts  = planned?.Quantity ?? 0,
            inBagNq        = nq,
            inBagHq        = hq,
        };
    }

    private static object DescribePrecraft(CraftingListItem item)
    {
        var recipe       = RecipeManager.GetRecipe(item.RecipeId);
        var resultItemId = recipe?.ItemResult.RowId ?? 0;
        return new
        {
            recipeId = item.RecipeId,
            itemId   = resultItemId,
            name     = GetItemName(resultItemId),
            job      = recipe != null ? GetJobAbbreviation(recipe.Value) : string.Empty,
            crafts   = item.Quantity,
            inBag    = GetBagCount(resultItemId),
        };
    }

    private static object DescribeMaterial(uint itemId, int required)
    {
        var inBag  = GetBagCount(itemId);
        var source = MaterialSourceClassifier.Classify(itemId);
        var gatherable = GatherBuddy.GameData.Gatherables.ContainsKey(itemId) || GatherBuddy.GameData.Fishes.ContainsKey(itemId);
        return new
        {
            itemId,
            name           = GetItemName(itemId),
            required,
            inBag,
            missing        = Math.Max(0, required - inBag),
            source         = source.ToString(),
            vulcanGathers  = gatherable,
            vendorBuyable  = GatherBuddy.VendorBuyListManager != null && VendorBuyListManager.CanAddSupportedItem(itemId),
            marketable     = IsMarketable(itemId),
        };
    }

    private sealed class VulcanRun(string runId, string name, DateTime startedUtc, bool countsBagTowardsFinals)
    {
        public string                  RunId                  { get; } = runId;
        public string                  Name                   { get; } = name;
        public DateTime                StartedUtc             { get; } = startedUtc;
        public bool                    CountsBagTowardsFinals { get; } = countsBagTowardsFinals;
        public List<FinalTarget>       Finals                 { get; } = new();
        public CraftingQueueProcessor? Processor              { get; set; }
    }

    private readonly record struct FinalTarget(
        uint RecipeId,
        uint ItemId,
        string Name,
        string Job,
        int RequestedItems,
        int BaselineNQ,
        int BaselineHQ);

    private sealed class CraftListRequest
    {
        public string?                   Name              { get; set; }
        public List<CraftRecipeRequest>? Recipes           { get; set; }
        public bool                      SkipIfEnough      { get; set; }
        public bool                      SkipFinalIfEnough { get; set; }
        public bool                      UseAllHq          { get; set; }
        public bool                      RetainerRestock   { get; set; }
        public bool                      Repair            { get; set; }
        public int                       RepairPercent     { get; set; } = 50;
        public bool                      ExtractMateria    { get; set; }
    }

    private sealed class CraftRecipeRequest
    {
        public uint    RecipeId   { get; set; }
        public uint    ItemId     { get; set; }
        public string? Job        { get; set; }
        public int     Crafts     { get; set; }
        public int     Items      { get; set; }
        public bool    QuickSynth { get; set; }
    }
}
