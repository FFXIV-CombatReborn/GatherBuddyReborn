using Newtonsoft.Json;
using System;
using System.Collections.Generic;

namespace GatherBuddy.Crafting;

public enum MacroOverrideMode
{
    Inherit,
    Specific,
}

public enum SolverOverrideMode
{
    Default,
    StandardSolver,
    RaphaelSolver,
    ProgressOnlySolver,
}

public class RecipeCraftSettings
{
    public ConsumableOverrideMode FoodMode { get; set; } = ConsumableOverrideMode.Inherit;
    public uint? FoodItemId { get; set; }
    public bool FoodHQ { get; set; }
    public ConsumableOverrideMode MedicineMode { get; set; } = ConsumableOverrideMode.Inherit;
    public uint? MedicineItemId { get; set; }
    public bool MedicineHQ { get; set; }
    public ConsumableOverrideMode ManualMode { get; set; } = ConsumableOverrideMode.Inherit;
    public uint? ManualItemId { get; set; }
    public ConsumableOverrideMode SquadronManualMode { get; set; } = ConsumableOverrideMode.Inherit;
    public uint? SquadronManualItemId { get; set; }
    public Dictionary<uint, int> IngredientPreferences { get; set; } = [];
    public bool UseAllNQ { get; set; } = false;
    public string? SelectedMacroId { get; set; }
    public MacroOverrideMode MacroMode { get; set; } = MacroOverrideMode.Inherit;
    public SolverOverrideMode SolverOverride { get; set; } = SolverOverrideMode.Default;

    public bool HasAnySettings()
    {
        return FoodMode != ConsumableOverrideMode.Inherit
            || MedicineMode != ConsumableOverrideMode.Inherit
            || ManualMode != ConsumableOverrideMode.Inherit
            || SquadronManualMode != ConsumableOverrideMode.Inherit
            || FoodItemId.HasValue
            || MedicineItemId.HasValue
            || ManualItemId.HasValue
            || SquadronManualItemId.HasValue
            || IngredientPreferences.Count > 0
            || UseAllNQ
            || !string.IsNullOrEmpty(SelectedMacroId)
            || SolverOverride != SolverOverrideMode.Default;
    }

    public RecipeCraftSettings Clone()
    {
        return new RecipeCraftSettings
        {
            FoodMode = FoodMode,
            FoodItemId = FoodItemId,
            FoodHQ = FoodHQ,
            MedicineMode = MedicineMode,
            MedicineItemId = MedicineItemId,
            MedicineHQ = MedicineHQ,
            ManualMode = ManualMode,
            ManualItemId = ManualItemId,
            SquadronManualMode = SquadronManualMode,
            SquadronManualItemId = SquadronManualItemId,
            IngredientPreferences = [with(IngredientPreferences)],
            UseAllNQ = UseAllNQ,
            SelectedMacroId = SelectedMacroId,
            MacroMode = MacroMode,
            SolverOverride = SolverOverride,
        };
    }

    public void Clear()
    {
        FoodMode = ConsumableOverrideMode.Inherit;
        FoodItemId = null;
        FoodHQ = false;
        MedicineMode = ConsumableOverrideMode.Inherit;
        MedicineItemId = null;
        MedicineHQ = false;
        ManualMode = ConsumableOverrideMode.Inherit;
        ManualItemId = null;
        SquadronManualMode = ConsumableOverrideMode.Inherit;
        SquadronManualItemId = null;
        IngredientPreferences.Clear();
        UseAllNQ = false;
        SelectedMacroId = null;
        MacroMode = MacroOverrideMode.Inherit;
        SolverOverride = SolverOverrideMode.Default;
    }
}

public class RecipeBrowserSettings
{
    private Dictionary<uint, RecipeCraftSettings> _settings = [];

    public RecipeCraftSettings GetOrCreate(uint recipeId)
    {
        if (!_settings.TryGetValue(recipeId, out var settings))
        {
            settings = new RecipeCraftSettings();
            _settings[recipeId] = settings;
        }
        return settings;
    }

    public RecipeCraftSettings? Get(uint recipeId)
    {
        return _settings.TryGetValue(recipeId, out var settings) ? settings : null;
    }

    public bool Has(uint recipeId)
    {
        return _settings.TryGetValue(recipeId, out var settings) && settings.HasAnySettings();
    }

    public void Set(uint recipeId, RecipeCraftSettings settings)
    {
        if (settings.HasAnySettings())
        {
            _settings[recipeId] = settings;
        }
        else
        {
            _settings.Remove(recipeId);
        }
    }

    public void Remove(uint recipeId)
    {
        _settings.Remove(recipeId);
    }

    public void Save()
    {
        try
        {
            GatherBuddy.Config.RecipeBrowserSettings = JsonConvert.SerializeObject(_settings);
            GatherBuddy.Config.Save();
            GatherBuddy.Log.Debug($"[RecipeBrowserSettings] Saved {_settings.Count} recipe settings");
        }
        catch (Exception ex)
        {
            GatherBuddy.Log.Error($"[RecipeBrowserSettings] Error saving: {ex.Message}");
        }
    }

    public void Load()
    {
        try
        {
            if (string.IsNullOrEmpty(GatherBuddy.Config.RecipeBrowserSettings))
            {
                _settings = [];
                return;
            }

            _settings = JsonConvert.DeserializeObject<Dictionary<uint, RecipeCraftSettings>>(GatherBuddy.Config.RecipeBrowserSettings) ?? [];

            var toRemove = new List<uint>();
            foreach (var (key, value) in _settings)
            {
                if (!value.HasAnySettings())
                {
                    toRemove.Add(key);
                }
            }

            foreach (var key in toRemove)
            {
                _settings.Remove(key);
            }
        }
        catch (Exception ex)
        {
            GatherBuddy.Log.Error($"[RecipeBrowserSettings] Error loading: {ex.Message}");
            _settings = [];
        }
    }

    public void Clear()
    {
        _settings.Clear();
        Save();
    }
}
