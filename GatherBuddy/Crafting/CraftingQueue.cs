using Newtonsoft.Json;
using System.Collections.Generic;

namespace GatherBuddy.Crafting;

public class ListItemOptions
{
    public bool Skipping { get; set; } = false;
    public bool NQOnly { get; set; } = false;
}

public enum ConsumableOverrideMode
{
    Inherit,
    None,
    Specific
}

public class ConsumableOverride
{
    public ConsumableOverrideMode Mode { get; set; } = ConsumableOverrideMode.Inherit;
    public uint? ItemId { get; set; }
    public bool HQ { get; set; }

    public ConsumableOverride Clone()
        => new()
        {
            Mode = Mode,
            ItemId = ItemId,
            HQ = HQ,
        };
}

public class CraftingListConsumableSettings
{
    public uint? FoodItemId { get; set; }
    public bool FoodHQ { get; set; }
    public uint? MedicineItemId { get; set; }
    public bool MedicineHQ { get; set; }
    public uint? ManualItemId { get; set; }
    public uint? SquadronManualItemId { get; set; }

    public CraftingListConsumableSettings Clone()
        => new()
        {
            FoodItemId = FoodItemId,
            FoodHQ = FoodHQ,
            MedicineItemId = MedicineItemId,
            MedicineHQ = MedicineHQ,
            ManualItemId = ManualItemId,
            SquadronManualItemId = SquadronManualItemId,
        };
}

public class CraftingListConsumableOverrides
{
    public ConsumableOverride Food { get; set; } = new();
    public ConsumableOverride Medicine { get; set; } = new();
    public ConsumableOverride Manual { get; set; } = new();
    public ConsumableOverride SquadronManual { get; set; } = new();

    public bool HasAnyOverrides()
        => Food.Mode != ConsumableOverrideMode.Inherit
            || Medicine.Mode != ConsumableOverrideMode.Inherit
            || Manual.Mode != ConsumableOverrideMode.Inherit
            || SquadronManual.Mode != ConsumableOverrideMode.Inherit;

    public CraftingListConsumableOverrides Clone()
        => new()
        {
            Food = Food.Clone(),
            Medicine = Medicine.Clone(),
            Manual = Manual.Clone(),
            SquadronManual = SquadronManual.Clone(),
        };
}

public class IngredientPreference
{
    public uint ItemId { get; set; }
    public int DesiredHQ { get; set; }
}

public class CraftingListItem
{
    public uint RecipeId { get; set; }
    public int Quantity { get; set; }
    public ListItemOptions Options { get; set; } = new();
    public Dictionary<uint, int> IngredientPreferences { get; set; } = [];
    public CraftingListConsumableOverrides ConsumableOverrides { get; set; } = new();
    public bool IsOriginalRecipe { get; set; } = false;
    public RecipeCraftSettings? CraftSettings { get; set; }
    [JsonIgnore] public CraftingQualityPolicy? QualityPolicy { get; set; }

    public CraftingListItem(uint recipeId, int quantity)
    {
        RecipeId = recipeId;
        Quantity = quantity;
    }
}

public class CraftingListQueue
{
    public List<CraftingListItem> Recipes { get; set; } = [];
    public List<CraftingListItem> OriginalRecipes { get; set; } = [];
    public List<uint> ExpandedList { get; set; } = [];

    public void BuildExpandedList()
    {
        ExpandedList.Clear();
        foreach (var recipe in Recipes)
        {
            for (var i = 0; i < recipe.Quantity; i++)
            {
                ExpandedList.Add(recipe.RecipeId);
            }
        }
    }

    public void AddRecipe(uint recipeId, int quantity, bool isOriginalRecipe)
    {
        var existing = Recipes.Find(r => r.RecipeId == recipeId && r.IsOriginalRecipe == isOriginalRecipe);
        if (existing != null)
        {
            existing.Quantity += quantity;
        }
        else
        {
            Recipes.Add(new CraftingListItem(recipeId, quantity)
            {
                IsOriginalRecipe = isOriginalRecipe,
            });
        }
    }

    public void AddFromList(IEnumerable<CraftingListItem> items, bool skipIfEnough = false, bool skipFinalIfEnough = false)
    {
        Clear();

        var recipes = new List<CraftingListItem>();
        foreach (var item in items)
        {
            recipes.Add(new CraftingListItem(item.RecipeId, item.Quantity)
            {
                Options = new ListItemOptions
                {
                    Skipping = item.Options.Skipping,
                    NQOnly = item.Options.NQOnly,
                },
            });
        }

        var list = new CraftingListDefinition
        {
            SkipIfEnough = skipIfEnough,
            SkipFinalIfEnough = skipFinalIfEnough,
            Recipes = recipes,
        };

        var plan = list.CreatePlan();
        OriginalRecipes.AddRange(plan.OriginalRecipes.ConvertAll(item => new CraftingListItem(item.RecipeId, item.Quantity)
        {
            IsOriginalRecipe = true,
        }));
        Recipes.AddRange(plan.Recipes.ConvertAll(item => new CraftingListItem(item.RecipeId, item.Quantity)
        {
            IsOriginalRecipe = item.IsOriginalRecipe,
        }));
    }

    public void Clear()
    {
        Recipes.Clear();
        OriginalRecipes.Clear();
        ExpandedList.Clear();
    }
}
