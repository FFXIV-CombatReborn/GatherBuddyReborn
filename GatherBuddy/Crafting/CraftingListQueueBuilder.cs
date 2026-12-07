using GatherBuddy.Utilities;
using Lumina.Excel.Sheets;
using System.Collections.Generic;

namespace GatherBuddy.Crafting;

public static class CraftingListQueueBuilder
{
    public static List<CraftingListItem> CreateExpandedQueue(CraftingListDefinition list, bool useRetainerCraftableAvailability = false)
        => CreateExpandedQueue(list, list.CreatePlan(useRetainerCraftableAvailability));
    public static List<CraftingListItem> CreateGroupedQueue(CraftingListPlan plan)
        => GetRecipesInDependencyOrder(plan.Recipes, plan.OriginalRecipes)
            .ConvertAll(item => new CraftingListItem(item.RecipeId, item.Quantity)
            {
                IsOriginalRecipe = item.IsOriginalRecipe,
            });

    public static List<CraftingListItem> CreateExpandedQueue(CraftingListDefinition list, CraftingListPlan plan)
    {
        var sortedRecipes = CreateGroupedQueue(plan);
        var expandedQueue = new List<CraftingListItem>();

        foreach (var recipeItem in sortedRecipes)
        {
            var isOriginal = recipeItem.IsOriginalRecipe;
            var originalItem = isOriginal ? list.Recipes.Find(r => r.RecipeId == recipeItem.RecipeId) : null;
            var recipeOptions = list.GetRecipeOptions(recipeItem.RecipeId, isOriginal);
            var recipeData = RecipeManager.GetRecipe(recipeItem.RecipeId);
            if (!recipeData.HasValue)
            {
                continue;
            }

            var forceQuickSynth = list.ShouldForceQuickSynth(recipeData.Value, isOriginal);
            var qualityOverrideMode = list.GetQualityOverrideMode(recipeData.Value, isOriginal);
            var forcePreferNQNoQuickSynth = !recipeData.Value.CanQuickSynth && list.ShouldForcePreferNQ(isOriginal);

            for (var i = 0; i < recipeItem.Quantity; i++)
            {
                var queueItem = new CraftingListItem(recipeItem.RecipeId, 1)
                {
                    IsOriginalRecipe = isOriginal,
                };

                queueItem.Options.NQOnly = recipeOptions.NQOnly || forceQuickSynth;
                queueItem.Options.Skipping = recipeOptions.Skipping;

                if (isOriginal && originalItem != null)
                {
                    queueItem.ConsumableOverrides = originalItem.ConsumableOverrides.Clone();
                }

                var craftSettings = isOriginal
                    ? originalItem?.CraftSettings
                    : list.PrecraftCraftSettings.GetValueOrDefault(recipeItem.RecipeId);
                var (effectiveMacroId, effectiveSolverOverride) = ResolveEffectiveMacroSelection(craftSettings, !isOriginal, list);
                queueItem.CraftSettings = BuildEffectiveQueueCraftSettings(
                    recipeData.Value,
                    craftSettings,
                    effectiveMacroId,
                    effectiveSolverOverride,
                    list.UseAllHQ,
                    forcePreferNQNoQuickSynth);
                queueItem.QualityPolicy = CraftingQualityPolicyResolver.Resolve(recipeData.Value, queueItem.CraftSettings, qualityOverrideMode);
                queueItem.IngredientPreferences = queueItem.QualityPolicy.BuildGuaranteedHQPreferences();

                expandedQueue.Add(queueItem);
            }
        }

        return expandedQueue;
    }

    internal static RecipeCraftSettings? BuildEffectiveQueueCraftSettings(
        Recipe recipe,
        RecipeCraftSettings? sourceSettings,
        string? effectiveMacroId,
        SolverOverrideMode effectiveSolverOverride,
        bool useAllHQByDefault,
        bool forcePreferNQ)
    {
        var settings = CraftingQualityPolicyResolver.BuildEffectiveSettings(recipe, sourceSettings, useAllHQByDefault, forcePreferNQ);
        if (settings == null && (effectiveMacroId != null || effectiveSolverOverride != SolverOverrideMode.Default))
        {
            settings = new RecipeCraftSettings();
        }

        if (settings == null)
        {
            return null;
        }

        settings.SelectedMacroId = effectiveMacroId;
        settings.SolverOverride = effectiveSolverOverride;

        return settings;
    }

    internal static (string? MacroId, SolverOverrideMode SolverOverride) ResolveEffectiveMacroSelection(RecipeCraftSettings? settings, bool isPrecraft, CraftingListDefinition list)
    {
        var isSpecific = settings != null
            && (settings.MacroMode == MacroOverrideMode.Specific
                || settings.MacroMode == MacroOverrideMode.Inherit
                    && (!string.IsNullOrEmpty(settings.SelectedMacroId) || settings.SolverOverride != SolverOverrideMode.Default));
        if (isSpecific)
        {
            return (settings?.SelectedMacroId, settings?.SolverOverride ?? SolverOverrideMode.Default);
        }

        return isPrecraft
            ? (list.DefaultPrecraftMacroId, list.DefaultPrecraftSolverOverride)
            : (list.DefaultFinalMacroId, list.DefaultFinalSolverOverride);
    }

    private static List<CraftingListItem> GetRecipesInDependencyOrder(List<CraftingListItem> recipes, List<CraftingListItem> originalRecipesList)
    {
        var precrafts = recipes.FindAll(recipe => !recipe.IsOriginalRecipe);
        var finalProducts = new List<CraftingListItem>(originalRecipesList);
        var sortedPrecrafts = new List<CraftingListItem>();
        var processed = new HashSet<uint>();

        var precraftsByJob = GroupByCraftType(precrafts);

        foreach (var jobGroup in precraftsByJob)
        {
            foreach (var recipeItem in jobGroup.Items)
            {
                ProcessRecipeWithDependencies(recipeItem, precrafts, processed, sortedPrecrafts);
            }
        }

        var result = new List<CraftingListItem>();
        var attachedFinalRecipeIds = new HashSet<uint>();
        var finalProductsByRecipeId = new Dictionary<uint, CraftingListItem>(finalProducts.Count);
        foreach (var recipe in finalProducts)
        {
            finalProductsByRecipeId.Add(recipe.RecipeId, recipe);
        }

        foreach (var precraft in sortedPrecrafts)
        {
            result.Add(precraft);
            if (!finalProductsByRecipeId.TryGetValue(precraft.RecipeId, out var finalProduct))
            {
                continue;
            }

            result.Add(finalProduct);
            attachedFinalRecipeIds.Add(precraft.RecipeId);
        }

        foreach (var group in GroupByCraftType(finalProducts.FindAll(recipe => !attachedFinalRecipeIds.Contains(recipe.RecipeId))))
        {
            result.AddRange(group.Items);
        }

        return result;
    }

    private static List<(uint Key, List<CraftingListItem> Items)> GroupByCraftType(List<CraftingListItem> recipes)
    {
        var groups = recipes.GroupInOrder(r => RecipeManager.GetRecipe(r.RecipeId)?.CraftType.RowId ?? uint.MaxValue);
        groups.Sort(static (a, b) => a.Key.CompareTo(b.Key));
        return groups;
    }

    private static void ProcessRecipeWithDependencies(
        CraftingListItem recipeItem,
        List<CraftingListItem> allRecipes,
        HashSet<uint> processed,
        List<CraftingListItem> result)
    {
        if (processed.Contains(recipeItem.RecipeId))
        {
            return;
        }

        var recipe = RecipeManager.GetRecipe(recipeItem.RecipeId);
        if (!recipe.HasValue)
        {
            return;
        }

        foreach (var (itemId, _) in RecipeManager.GetIngredients(recipe.Value))
        {
            var depRecipe = RecipeManager.GetRecipeForItem(itemId);
            if (!depRecipe.HasValue)
            {
                continue;
            }

            var depItem = allRecipes.Find(r => r.RecipeId == depRecipe.Value.RowId && !r.IsOriginalRecipe);
            if (depItem != null)
            {
                ProcessRecipeWithDependencies(depItem, allRecipes, processed, result);
            }
        }

        processed.Add(recipeItem.RecipeId);
        result.Add(recipeItem);
    }
}
