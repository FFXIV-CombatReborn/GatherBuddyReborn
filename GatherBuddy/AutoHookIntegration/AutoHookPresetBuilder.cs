using FFXIVClientStructs.FFXIV.Client.Game;
using GatherBuddy.AutoGather;
using GatherBuddy.AutoGather.Helpers;
using GatherBuddy.AutoHookIntegration.Models;
using GatherBuddy.Classes;
using GatherBuddy.Enums;
using GatherBuddy.FishTimer;
using GatherBuddy.Models;
using GatherBuddy.Utilities;
using System;
using System.Collections.Generic;

namespace GatherBuddy.AutoHookIntegration;

public class AutoHookPresetBuilder
{
    private enum MultiHookAction
    {
        None,
        Double,
        Triple,
    }

    private readonly record struct MultiHookConfig(MultiHookAction Action, int Threshold, bool ThresholdAbove);

    private const uint VersatileLureId = 29717;
    private const uint AmbitiousLureId = 37594;
    private const uint ModestLureId = 37595;

    private static unsafe int GetInventoryItemCount(uint itemRowId)
    {
        return InventoryManager.Instance()->GetInventoryItemCount(itemRowId < 100000 ? itemRowId : itemRowId - 100000, itemRowId >= 100000);
    }

    private static uint ResolveEffectiveBaitId(uint baitId)
    {
        if (GetInventoryItemCount(baitId) > 0)
        {
            return baitId;
        }

        if (GetInventoryItemCount(VersatileLureId) > 0)
        {
            GatherBuddy.Log.Warning($"[AutoHook] User does not have bait {baitId} in inventory, using Versatile Lure ({VersatileLureId}) instead");
            return VersatileLureId;
        }

        GatherBuddy.Log.Warning($"[AutoHook] User has neither bait {baitId} nor Versatile Lure ({VersatileLureId}) in inventory. AutoHook will not cast until the bait is restocked");
        return baitId;
    }

    private static bool GetFishingToggleConfig(ConfigPreset? gbrPreset, Func<ConfigPreset.FishingActionsRec, ConfigPreset.ToggleConfig> selector,
        bool fallbackEnabled)
        => gbrPreset == null ? fallbackEnabled : selector(gbrPreset.FishingActions).Enabled;

    private static (bool Enabled, int Threshold, bool ThresholdAbove) GetFishingActionConfig(ConfigPreset? gbrPreset,
        Func<ConfigPreset.FishingActionsRec, ConfigPreset.FishingActionConfig> selector, bool fallbackEnabled, int fallbackThreshold,
        bool fallbackThresholdAbove)
    {
        if (gbrPreset == null)
        {
            return (fallbackEnabled, fallbackThreshold, fallbackThresholdAbove);
        }

        var config = selector(gbrPreset.FishingActions);
        return (config.Enabled, config.GpThreshold, config.GpThresholdAbove);
    }

    private static MultiHookConfig GetMultiHookConfig(ConfigPreset gbrPreset, Fish[] fishArray)
    {
        var doubleHook = gbrPreset.FishingActions.DoubleHook;
        var tripleHook = gbrPreset.FishingActions.TripleHook;
        if (doubleHook.Enabled && tripleHook.Enabled)
        {
            GatherBuddy.Log.Warning($"[AutoHook] Preset '{gbrPreset.Name}' enables both Double Hook and Triple Hook; disabling multi-hook generation.");
            return new(MultiHookAction.None, 0, true);
        }

        if (Array.Exists(fishArray, IsMultiHookIneligible))
        {
            return new(MultiHookAction.None, 0, true);
        }

        if (doubleHook.Enabled)
        {
            return new(MultiHookAction.Double, doubleHook.GpThreshold, doubleHook.GpThresholdAbove);
        }

        if (tripleHook.Enabled)
        {
            return new(MultiHookAction.Triple, tripleHook.GpThreshold, tripleHook.GpThresholdAbove);
        }

        return new(MultiHookAction.None, 0, true);
    }

    private static bool IsMultiHookIneligible(Fish fish)
        => fish.Mooches.Length > 0
            || fish.ItemData.IsCollectable
            || Array.Exists(fish.Predators, predator => !predator.Item1.IsSpearFish
                && (predator.Item1.Mooches.Length > 0 || predator.Item1.ItemData.IsCollectable));

    private static bool IsMoochOfAny(HashSet<Fish> allFish, Fish fish)
    {
        foreach (var f in allFish)
        {
            if (Array.IndexOf(f.Mooches, fish) >= 0)
            {
                return true;
            }
        }

        return false;
    }

    private static (int Threshold, bool ThresholdAbove) GetFishingActionThreshold(ConfigPreset? gbrPreset,
        Func<ConfigPreset.FishingActionsRec, ConfigPreset.FishingActionConfig> selector, int fallbackThreshold,
        bool fallbackThresholdAbove)
    {
        if (gbrPreset == null)
        {
            return (fallbackThreshold, fallbackThresholdAbove);
        }

        var config = selector(gbrPreset.FishingActions);
        return (config.GpThreshold, config.GpThresholdAbove);
    }

    private static (bool Enabled, int Threshold, bool ThresholdAbove) GetFishingCordialConfig(ConfigPreset? gbrPreset)
    {
        if (gbrPreset == null)
        {
            var legacy = GatherBuddy.Config.AutoGatherConfig;
            return (legacy.UseCordialForFishing, legacy.CordialForFishingGPThreshold, false);
        }

        var cordial = gbrPreset.Consumables.Cordial;
        if (!cordial.Enabled || cordial.ItemId == 0)
        {
            return (false, 0, false);
        }

        if (cordial.MinGP > 0 && cordial.MaxGP < ConfigPreset.MaxGP)
        {
            GatherBuddy.Log.Debug(
                $"[AutoHook] Preset '{gbrPreset.Name}' uses a cordial GP range ({cordial.MinGP}-{cordial.MaxGP}); AutoHook only supports one threshold, using the upper bound.");
            return (true, cordial.MaxGP, false);
        }

        if (cordial.MinGP > 0)
        {
            return (true, cordial.MinGP, true);
        }

        return (true, cordial.MaxGP, false);
    }
    private static HashSet<Fish> CollectAllFishInMoochChains(Fish[] fishList)
    {
        var allFish = new HashSet<Fish>();

        foreach (var fish in fishList)
        {
            allFish.Add(fish);

            // Add all fish in the mooch chain
            if (fish.Mooches.Length > 0)
            {
                foreach (var moochFish in fish.Mooches)
                {
                    allFish.Add(moochFish);
                }
            }

            // Add predator fish for Fisher's Intuition (skip spearfish predators)
            if (fish.Predators.Length > 0)
            {
                foreach (var (predatorFish, _) in fish.Predators)
                {
                    if (predatorFish.IsSpearFish)
                    {
                        GatherBuddy.Log.Warning($"[AutoHook] Skipping spearfish predator {predatorFish.Name[GatherBuddy.Language]} for {fish.Name[GatherBuddy.Language]}");
                        continue;
                    }

                    GatherBuddy.Log.Debug($"[AutoHook] Adding predator fish {predatorFish.Name[GatherBuddy.Language]} for {fish.Name[GatherBuddy.Language]}");
                    allFish.Add(predatorFish);

                    // Also include predator's mooch chain so we can actually catch them
                    if (predatorFish.Mooches.Length > 0)
                    {
                        foreach (var moochFish in predatorFish.Mooches)
                        {
                            allFish.Add(moochFish);
                        }
                    }
                }
            }
        }

        return allFish;
    }

    private static HashSet<Fish> CollectFishInMoochChainsOnly(Fish[] fishList)
    {
        var allFish = new HashSet<Fish>();

        foreach (var fish in fishList)
        {
            allFish.Add(fish);

            if (fish.Mooches.Length > 0)
            {
                foreach (var moochFish in fish.Mooches)
                {
                    allFish.Add(moochFish);
                }
            }
        }

        return allFish;
    }

    private static HashSet<Fish> CollectFishFromSameFishingSpots(Fish[] targetFish, HashSet<Fish> existingFish)
    {
        var additionalFish = new HashSet<Fish>();

        var targetBiteTypes = new List<BiteType>();
        foreach (var f in targetFish)
        {
            var bt = f.Mooches.Length > 0 ? f.Mooches[0].BiteType : f.BiteType;
            if (bt != BiteType.Unknown && bt != BiteType.None && !targetBiteTypes.Contains(bt))
            {
                targetBiteTypes.Add(bt);
            }
        }

        if (targetBiteTypes.Count == 0)
        {
            GatherBuddy.Log.Debug($"[AutoHook] No valid target bite types found, skipping Surface Slap fish collection");
            return additionalFish;
        }

        var fishingSpots = new List<FishingSpot>();
        var seenSpots = new HashSet<FishingSpot>();
        foreach (var f in targetFish)
        {
            foreach (var spot in f.FishingSpots)
            {
                if (seenSpots.Add(spot))
                {
                    fishingSpots.Add(spot);
                }
            }
        }

        GatherBuddy.Log.Debug($"[AutoHook] Collecting fish from {fishingSpots.Count} fishing spots for Surface Slap (target bite types: {string.Join(", ", targetBiteTypes)})");

        foreach (var spot in fishingSpots)
        {
            var fishAtSpot = new List<Fish>();
            foreach (var f in GatherBuddy.GameData.Fishes.Values)
            {
                if (f.FishingSpots.Contains(spot) && !f.IsSpearFish)
                {
                    fishAtSpot.Add(f);
                }
            }

            GatherBuddy.Log.Debug($"[AutoHook] Found {fishAtSpot.Count} fish at {spot.Name}");

            foreach (var fish in fishAtSpot)
            {
                if (existingFish.Contains(fish))
                {
                    continue;
                }

                if (targetBiteTypes.Contains(fish.BiteType))
                {
                    additionalFish.Add(fish);
                }
            }
        }

        return additionalFish;
    }

    public static List<AHCustomPresetConfig> BuildPresetsFromFish(string presetName, IEnumerable<Fish> fishList, ConfigPreset? gbrPreset = null)
    {
        Fish[] fishArray = [.. fishList];
        var presets = new List<AHCustomPresetConfig>();
        MultiHookConfig? multiHookConfig = gbrPreset == null ? null : GetMultiHookConfig(gbrPreset, fishArray);

        var hasIntuitionFish = Array.Exists(fishArray, f => f.Predators.Length > 0 && Array.TrueForAll(f.Predators, p => !p.Item1.IsSpearFish));

        if (hasIntuitionFish)
        {
            GatherBuddy.Log.Information($"[AutoHook] Detected intuition fish, generating two presets for {presetName}");

            var predatorPresetName = $"{presetName}_Predators";
            var targetPresetName = $"{presetName}_Target";

            MultiHookConfig? targetMultiHookConfig = multiHookConfig == null
                ? null
                : new MultiHookConfig(MultiHookAction.None, 0, true);
            var targetPreset = BuildTargetPreset(targetPresetName, predatorPresetName, fishArray, gbrPreset, targetMultiHookConfig);
            var predatorPreset = BuildPredatorPreset(predatorPresetName, targetPresetName, targetPreset.ExtraCfg?.ForcedBaitId ?? 0, fishArray, gbrPreset, multiHookConfig);
            presets.Add(predatorPreset);
            presets.Add(targetPreset);
        }
        else
        {
            var preset = BuildSinglePreset(presetName, fishArray, gbrPreset, multiHookConfig);
            presets.Add(preset);
        }

        return presets;
    }

    public static AHCustomPresetConfig BuildPresetFromFish(string presetName, IEnumerable<Fish> fishList, ConfigPreset? gbrPreset = null)
    {
        var presets = BuildPresetsFromFish(presetName, fishList, gbrPreset);
        return presets[0];
    }

    private static AHCustomPresetConfig BuildPredatorPreset(string presetName, string targetPresetName, uint targetBaitId, Fish[] targetFish, ConfigPreset? gbrPreset, MultiHookConfig? multiHookConfig)
    {
        var preset = new AHCustomPresetConfig(presetName);

        var predators = new HashSet<Fish>();
        foreach (var fish in targetFish)
        {
            if (fish.Predators.Length == 0)
            {
                continue;
            }

            foreach (var (predatorFish, _) in fish.Predators)
            {
                if (predatorFish.IsSpearFish)
                {
                    continue;
                }

                predators.Add(predatorFish);

                if (predatorFish.Mooches.Length > 0)
                {
                    foreach (var moochFish in predatorFish.Mooches)
                    {
                        predators.Add(moochFish);
                    }
                }
            }
        }

        GatherBuddy.Log.Debug($"[AutoHook] Predator preset '{presetName}': {predators.Count} fish total");

        var fishWithBait = new List<Fish>();
        var fishWithMooch = new List<Fish>();
        foreach (var f in predators)
        {
            (f.Mooches.Length > 0 ? fishWithMooch : fishWithBait).Add(f);
        }

        var effectiveBaitIds = new Dictionary<uint, uint>();

        var baitGroups = fishWithBait.GroupInOrder(f => f.InitialBait.Id);
        foreach (var group in baitGroups)
        {
            var baitId = group.Key;
            if (baitId == 0)
            {
                continue;
            }

            var effectiveBaitId = ResolveEffectiveBaitId(baitId);
            effectiveBaitIds[baitId] = effectiveBaitId;

            var hookConfig = preset.ListOfBaits.Find(config => config.BaitFish.Id == (int)effectiveBaitId);
            if (hookConfig == null)
            {
                hookConfig = new AHHookConfig((int)effectiveBaitId);
                preset.ListOfBaits.Add(hookConfig);
            }

            foreach (var fish in group.Items)
            {
                ConfigureHookForFish(hookConfig, fish, gbrPreset, multiHookConfig);
            }
        }

        var moochGroups = fishWithMooch.GroupInOrder(f => f.Mooches[^1].ItemId);
        foreach (var group in moochGroups)
        {
            var moochFishId = group.Key;
            var hookConfig = new AHHookConfig((int)moochFishId);

            foreach (var fish in group.Items)
            {
                ConfigureHookForFish(hookConfig, fish, gbrPreset, multiHookConfig, configureLures: false);
            }

            preset.ListOfMooch.Add(hookConfig);
        }

        var requiredCatches = new Dictionary<Fish, int>();
        foreach (var target in targetFish)
        {
            if (target.Predators.Length == 0)
            {
                continue;
            }

            foreach (var (predatorFish, count) in target.Predators)
            {
                if (!predatorFish.IsSpearFish)
                {
                    requiredCatches[predatorFish] = Math.Max(count, requiredCatches.GetValueOrDefault(predatorFish));
                }
            }
        }

        foreach (var fish in predators)
        {
            AddFishConfig(preset, fish, [.. requiredCatches.Keys], predators, gbrPreset);
        }

        foreach (var fish in requiredCatches.Keys)
        {
            if (!preset.ListOfFish.Exists(config => config.Fish.Id == (int)fish.ItemId))
            {
                preset.ListOfFish.Add(new AHFishConfig((int)fish.ItemId));
            }
        }

        preset.ExtraCfg = new AHExtraCfg
        {
            Enabled = true,
            Triggers =
            [
                CreateIntuitionTrigger(true, targetPresetName, targetBaitId),
                .. CreatePredatorBaitTriggers(requiredCatches, effectiveBaitIds),
            ],
        };

        ConfigureAutoCasts(preset, [.. predators], gbrPreset);

        return preset;
    }

    private static AHExtraTrigger CreateIntuitionTrigger(bool intuitionActive, string presetToSwap, uint baitId)
        => new()
        {
            ConditionSet = new() { Groups = [new() { Conditions = [CreateIntuitionCondition(intuitionActive)] }] },
            SwapPreset = true,
            PresetToSwap = presetToSwap,
            SwapBait = baitId != 0,
            BaitToSwap = baitId != 0 ? new AHBaitFishClass(baitId) : new AHBaitFishClass(),
            ResetFishCaughtCounter = true,
        };

    private static List<AHExtraTrigger> CreatePredatorBaitTriggers(Dictionary<Fish, int> requiredCatches, Dictionary<uint, uint> effectiveBaitIds)
    {
        var catchable = new List<(uint BaitId, uint FishId, int Count)>();
        foreach (var (fish, count) in requiredCatches)
        {
            if (effectiveBaitIds.TryGetValue(fish.InitialBait.Id, out var baitId))
            {
                catchable.Add((baitId, fish.ItemId, count));
            }
        }

        var stages = catchable.GroupInOrder(entry => entry.BaitId);
        var triggers = new List<AHExtraTrigger>(stages.Count);
        var completed = new List<AHCondition>();
        for (var i = 0; i < stages.Count; ++i)
        {
            var (baitId, catches) = stages[i];
            var conditionSet = new AHConditionSet
            {
                Groups = [new() { Conditions = [CreateIntuitionCondition(false), .. completed] }],
            };

            if (i < stages.Count - 1)
            {
                conditionSet.Groups.Add(new()
                {
                    CombineMode = AHConditionGroup.CombineAny,
                    Conditions = catches.ConvertAll(entry => CreateCatchCountCondition(entry.FishId, entry.Count, "<")),
                });
            }

            triggers.Add(new()
            {
                ConditionSet = conditionSet,
                SwapBait = true,
                BaitToSwap = new AHBaitFishClass(baitId),
            });
            completed.AddRange(catches.ConvertAll(entry => CreateCatchCountCondition(entry.FishId, entry.Count, ">=")));
        }

        return triggers;
    }

    private static AHCondition CreateIntuitionCondition(bool active)
        => new("IntuitionActiveCD", active ? [] : new Dictionary<string, object> { ["inv"] = true });

    private static AHCondition CreateCatchCountCondition(uint fishId, int count, string op)
        => new("FishCountCD", new Dictionary<string, object>
        {
            ["id"] = fishId,
            ["val"] = count,
            ["op"] = op,
        });

    private static AHCustomPresetConfig BuildTargetPreset(string presetName, string predatorPresetName, Fish[] targetFish, ConfigPreset? gbrPreset, MultiHookConfig? multiHookConfig)
    {
        var preset = new AHCustomPresetConfig(presetName);

        var allFishWithMooches = CollectFishInMoochChainsOnly(targetFish);

        if (GetFishingActionConfig(gbrPreset, x => x.SurfaceSlap, GatherBuddy.Config.AutoGatherConfig.EnableSurfaceSlap,
                GatherBuddy.Config.AutoGatherConfig.SurfaceSlapGPThreshold, GatherBuddy.Config.AutoGatherConfig.SurfaceSlapGPAbove).Enabled)
        {
            var additionalFish = CollectFishFromSameFishingSpots(targetFish, allFishWithMooches);
            foreach (var fish in additionalFish)
            {
                allFishWithMooches.Add(fish);
            }
        }

        var moochChainFish = CollectFishInMoochChainsOnly(targetFish);
        var fishWithBait = new List<Fish>();
        var fishWithMooch = new List<Fish>();
        foreach (var f in moochChainFish)
        {
            (f.Mooches.Length > 0 ? fishWithMooch : fishWithBait).Add(f);
        }

        uint? actualBaitId = null;

        var baitGroups = fishWithBait.GroupInOrder(f => f.InitialBait.Id);
        foreach (var group in baitGroups)
        {
            var baitId = group.Key;
            if (baitId == 0)
            {
                continue;
            }

            var effectiveBaitId = ResolveEffectiveBaitId(baitId);

            if (actualBaitId == null)
            {
                actualBaitId = effectiveBaitId;
            }

            var hookConfig = new AHHookConfig((int)effectiveBaitId);

            foreach (var fish in group.Items)
            {
                ConfigureHookForFish(hookConfig, fish, gbrPreset, multiHookConfig);
            }
            preset.ListOfBaits.Add(hookConfig);
        }

        var moochGroups = fishWithMooch.GroupInOrder(f => f.Mooches[^1].ItemId);
        foreach (var group in moochGroups)
        {
            var moochFishId = group.Key;
            var hookConfig = new AHHookConfig((int)moochFishId);

            foreach (var fish in group.Items)
            {
                ConfigureHookForFish(hookConfig, fish, gbrPreset, multiHookConfig, configureLures: false);
            }
            preset.ListOfMooch.Add(hookConfig);
        }

        foreach (var fish in allFishWithMooches)
        {
            AddFishConfig(preset, fish, targetFish, allFishWithMooches, gbrPreset);
        }

        ConfigureExtraCfg(preset, actualBaitId);

        preset.ExtraCfg ??= new AHExtraCfg { Enabled = true };
        preset.ExtraCfg.Triggers.Add(CreateIntuitionTrigger(false, predatorPresetName, 0));

        ConfigureAutoCasts(preset, targetFish, gbrPreset);

        return preset;
    }

    private static AHCustomPresetConfig BuildSinglePreset(string presetName, Fish[] fishArray, ConfigPreset? gbrPreset, MultiHookConfig? multiHookConfig)
    {
        var preset = new AHCustomPresetConfig(presetName);

        var allFishWithMooches = CollectAllFishInMoochChains(fishArray);

        if (GetFishingActionConfig(gbrPreset, x => x.SurfaceSlap, GatherBuddy.Config.AutoGatherConfig.EnableSurfaceSlap,
                GatherBuddy.Config.AutoGatherConfig.SurfaceSlapGPThreshold, GatherBuddy.Config.AutoGatherConfig.SurfaceSlapGPAbove).Enabled)
        {
            var additionalFish = CollectFishFromSameFishingSpots(fishArray, allFishWithMooches);
            foreach (var fish in additionalFish)
            {
                allFishWithMooches.Add(fish);
            }
        }

        var moochChainFish = CollectAllFishInMoochChains(fishArray);
        var fishWithBait = new List<Fish>();
        var fishWithMooch = new List<Fish>();
        foreach (var f in moochChainFish)
        {
            (f.Mooches.Length > 0 ? fishWithMooch : fishWithBait).Add(f);
        }

        uint? actualBaitId = null;

        var baitGroups = fishWithBait.GroupInOrder(f => f.InitialBait.Id);
        foreach (var group in baitGroups)
        {
            var baitId = group.Key;
            if (baitId == 0)
            {
                continue;
            }

            var effectiveBaitId = ResolveEffectiveBaitId(baitId);

            if (actualBaitId == null)
            {
                actualBaitId = effectiveBaitId;
            }

            var hookConfig = new AHHookConfig((int)effectiveBaitId);

            foreach (var fish in group.Items)
            {
                ConfigureHookForFish(hookConfig, fish, gbrPreset, multiHookConfig);
            }

            preset.ListOfBaits.Add(hookConfig);
        }

        var moochGroups = fishWithMooch.GroupInOrder(f => f.Mooches[^1].ItemId);
        foreach (var group in moochGroups)
        {
            var moochFishId = group.Key;
            var hookConfig = new AHHookConfig((int)moochFishId);

            foreach (var fish in group.Items)
            {
                ConfigureHookForFish(hookConfig, fish, gbrPreset, multiHookConfig, configureLures: false);
            }

            preset.ListOfMooch.Add(hookConfig);
        }

        // Add all fish configs
        foreach (var fish in allFishWithMooches)
        {
            AddFishConfig(preset, fish, fishArray, allFishWithMooches, gbrPreset);
        }

        ConfigureExtraCfg(preset, actualBaitId);
        ConfigureAutoCasts(preset, fishArray, gbrPreset);

        return preset;
    }

    public static AHCustomPresetConfig BuildPresetFromRecords(string presetName, IEnumerable<FishRecord> records)
    {
        var preset = new AHCustomPresetConfig(presetName);

        var validRecords = new List<FishRecord>();
        foreach (var r in records)
        {
            if (r.HasBait && r.HasCatch)
            {
                validRecords.Add(r);
            }
        }

        var baitGroups = validRecords.GroupInOrder(r => r.BaitId);

        foreach (var group in baitGroups)
        {
            var baitId = (int)group.Key;
            var hookConfig = new AHHookConfig(baitId);

            foreach (var record in group.Items)
            {
                ConfigureHookFromRecord(hookConfig, record);
            }

            preset.ListOfBaits.Add(hookConfig);
        }

        return preset;
    }

    private static void ConfigureHookForFish(AHHookConfig hookConfig, Fish fish, ConfigPreset? gbrPreset, MultiHookConfig? multiHookConfig, bool configureLures = true)
    {
        var ahBiteType = ConvertBiteType(fish.BiteType);
        var ahHookType = ConvertHookSet(fish.HookSet);

        if (ahBiteType == AHBiteType.Unknown || ahHookType == AHHookType.Unknown)
        {
            GatherBuddy.Log.Warning($"[AutoHook] Unknown bite/hook type for {fish.Name[GatherBuddy.Language]}, skipping");
            return;
        }

        var biteTimers = GatherBuddy.BiteTimerService.GetBiteTimers(fish.ItemId);
        var minTime = biteTimers?.Min ?? 0;
        var maxTime = biteTimers != null ? biteTimers.Max + 1 : 0;

        var requiredLure = fish.Lure != Lure.None ? fish.Lure : (Lure?)null;
        if (configureLures)
        {
            ConfigureLures(hookConfig.NormalHook, fish.HookSet, gbrPreset, requiredLure);
        }
        SetHookConfiguration(hookConfig.NormalHook, ahBiteType, ahHookType, minTime, maxTime, multiHookConfig);

        if (fish.Predators.Length > 0)
        {
            hookConfig.IntuitionHook.UseCustomStatusHook = true;
            if (configureLures)
            {
                ConfigureLures(hookConfig.IntuitionHook, fish.HookSet, gbrPreset, requiredLure);
            }
            SetHookConfiguration(hookConfig.IntuitionHook, ahBiteType, ahHookType, minTime, maxTime, multiHookConfig);
        }
    }

    private static void ConfigureHookFromRecord(AHHookConfig hookConfig, FishRecord record)
    {
        var ahBiteType = ConvertBiteType(record.Tug);
        var ahHookType = ConvertHookSet(record.Hook);

        if (ahBiteType == AHBiteType.Unknown || ahHookType == AHHookType.Unknown)
        {
            return;
        }

        var biteTimeSeconds = record.Bite / 1000.0;
        var minTime = Math.Max(0, biteTimeSeconds - 1.0);
        var maxTime = biteTimeSeconds + 1.0;

        SetHookConfiguration(hookConfig.NormalHook, ahBiteType, ahHookType, minTime, maxTime);

        if (record.Flags.HasFlag(Effects.Intuition))
        {
            hookConfig.IntuitionHook.UseCustomStatusHook = true;
            SetHookConfiguration(hookConfig.IntuitionHook, ahBiteType, ahHookType, minTime, maxTime);
        }
    }

    private static void SetHookConfiguration(
        AHBaseHookset hookset,
        AHBiteType biteType,
        AHHookType hookType,
        double minTime = 0,
        double maxTime = 0,
        MultiHookConfig? multiHookConfig = null)
    {
        var (patienceConfig, doubleConfig, tripleConfig) = biteType switch
        {
            AHBiteType.Weak => (hookset.PatienceWeak, hookset.DoubleWeak, hookset.TripleWeak),
            AHBiteType.Strong => (hookset.PatienceStrong, hookset.DoubleStrong, hookset.TripleStrong),
            AHBiteType.Legendary => (hookset.PatienceLegendary, hookset.DoubleLegendary, hookset.TripleLegendary),
            _ => (null, null, null)
        };

        if (patienceConfig == null)
        {
            return;
        }

        patienceConfig.HooksetEnabled = true;
        patienceConfig.HooksetType = hookType;

        AHBaseBiteConfig? multiHookBiteConfig = null;
        if (multiHookConfig is { } configuredMultiHook)
        {
            hookset.UseDoubleHook = configuredMultiHook.Action == MultiHookAction.Double;
            hookset.UseTripleHook = configuredMultiHook.Action == MultiHookAction.Triple;
            multiHookBiteConfig = configuredMultiHook.Action switch
            {
                MultiHookAction.Double => doubleConfig,
                MultiHookAction.Triple => tripleConfig,
                _ => null,
            };

            if (multiHookBiteConfig != null)
            {
                multiHookBiteConfig.HooksetEnabled = true;
                multiHookBiteConfig.HooksetType = configuredMultiHook.Action == MultiHookAction.Double ? AHHookType.Double : AHHookType.Triple;
                multiHookBiteConfig.ConditionSet = CreateGpConditionSet(configuredMultiHook.Threshold, configuredMultiHook.ThresholdAbove);
            }
        }
        else
        {
            doubleConfig!.HooksetEnabled = true;
            doubleConfig.HooksetType = hookType;
            tripleConfig!.HooksetEnabled = true;
            tripleConfig.HooksetType = hookType;
        }

        if (GatherBuddy.Config.AutoGatherConfig.UseHookTimers && (minTime > 0 || maxTime > 0))
        {
            patienceConfig.HookTimerEnabled = true;
            patienceConfig.MinHookTimer = minTime;
            patienceConfig.MaxHookTimer = maxTime;

            if (multiHookConfig == null)
            {
                doubleConfig!.HookTimerEnabled = true;
                doubleConfig.MinHookTimer = minTime;
                doubleConfig.MaxHookTimer = maxTime;
                tripleConfig!.HookTimerEnabled = true;
                tripleConfig.MinHookTimer = minTime;
                tripleConfig.MaxHookTimer = maxTime;
            }
            else if (multiHookBiteConfig != null)
            {
                multiHookBiteConfig.HookTimerEnabled = true;
                multiHookBiteConfig.MinHookTimer = minTime;
                multiHookBiteConfig.MaxHookTimer = maxTime;
            }
        }
    }

    private static AHConditionSet CreateGpConditionSet(int threshold, bool thresholdAbove)
    {
        return new()
        {
            Groups =
            [
                new()
                {
                    Conditions =
                    [
                        new("GpCD", new Dictionary<string, object>
                        {
                            ["val"] = threshold,
                            ["op"] = thresholdAbove ? ">=" : "<=",
                        }),
                    ],
                },
            ],
        };
    }

    private static AHBiteType ConvertBiteType(BiteType gbBiteType)
    {
        return gbBiteType switch
        {
            BiteType.Weak => AHBiteType.Weak,
            BiteType.Strong => AHBiteType.Strong,
            BiteType.Legendary => AHBiteType.Legendary,
            BiteType.None => AHBiteType.None,
            _ => AHBiteType.Unknown
        };
    }

    private static AHHookType ConvertHookSet(HookSet gbHookSet)
    {
        return gbHookSet switch
        {
            HookSet.Hook => AHHookType.Normal,
            HookSet.Precise => AHHookType.Precision,
            HookSet.Powerful => AHHookType.Powerful,
            HookSet.DoubleHook => AHHookType.Double,
            HookSet.TripleHook => AHHookType.Triple,
            HookSet.Stellar => AHHookType.Stellar,
            HookSet.None => AHHookType.None,
            _ => AHHookType.Unknown
        };
    }

    private static void ConfigureLures(AHBaseHookset hookset, HookSet hookSet, ConfigPreset? gbrPreset, Lure? requiredLure = null)
    {
        var ambitiousConfig = GetFishingActionConfig(gbrPreset, x => x.AmbitiousLure, GatherBuddy.Config.AutoGatherConfig.EnableAmbitiousLure,
            GatherBuddy.Config.AutoGatherConfig.AmbitiousLureGPThreshold, GatherBuddy.Config.AutoGatherConfig.AmbitiousLureGPAbove);
        var modestConfig = GetFishingActionConfig(gbrPreset, x => x.ModestLure, GatherBuddy.Config.AutoGatherConfig.EnableModestLure,
            GatherBuddy.Config.AutoGatherConfig.ModestLureGPThreshold, GatherBuddy.Config.AutoGatherConfig.ModestLureGPAbove);
        uint lureId = 0;
        var gpThreshold = 0;
        var gpThresholdAbove = true;
        var isRequiredLure = false;

        if (requiredLure == Lure.Ambitious)
        {
            lureId = AmbitiousLureId;
            gpThreshold = ambitiousConfig.Threshold;
            gpThresholdAbove = ambitiousConfig.ThresholdAbove;
            isRequiredLure = true;
        }
        else if (requiredLure == Lure.Modest)
        {
            lureId = ModestLureId;
            gpThreshold = modestConfig.Threshold;
            gpThresholdAbove = modestConfig.ThresholdAbove;
            isRequiredLure = true;
        }
        else if (hookSet == HookSet.Powerful && ambitiousConfig.Enabled)
        {
            lureId = AmbitiousLureId;
            gpThreshold = ambitiousConfig.Threshold;
            gpThresholdAbove = ambitiousConfig.ThresholdAbove;
        }
        else if (hookSet == HookSet.Precise && modestConfig.Enabled)
        {
            lureId = ModestLureId;
            gpThreshold = modestConfig.Threshold;
            gpThresholdAbove = modestConfig.ThresholdAbove;
        }

        if (lureId == 0)
        {
            return;
        }

        hookset.CastLures = new AHLuresConfig
        {
            Enabled = true,
            Id = lureId,
            GpThreshold = gpThreshold,
            GpThresholdAbove = gpThresholdAbove,
            LureStacks = 3,
            CancelAttempt = isRequiredLure,
            LureTarget = isRequiredLure ? 1 : 0,
            OnlyWhenActiveSlap = false,
            OnlyWhenNotActiveSlap = false,
            OnlyWhenActiveIdentical = false,
            OnlyWhenNotActiveIdentical = false,
            OnlyCastLarge = false
        };
    }

    private static void AddFishConfig(AHCustomPresetConfig preset, Fish fish, Fish[] targetFishList, HashSet<Fish> allFish, ConfigPreset? gbrPreset)
    {
        var isTargetFish = Array.Exists(targetFishList, f => f.ItemId == fish.ItemId);
        if (targetFishList.Length == 0)
        {
            return;
        }

        var targetFish = targetFishList[0];

        var surfaceSlap = DetermineSurfaceSlap(fish, targetFishList, allFish, gbrPreset);
        var identicalCast = DetermineIdenticalCast(fish, targetFishList, gbrPreset);

        var targetMoochChain = new HashSet<Fish>();
        Fish? lastMoochFish = null;
        var currentFish = targetFish;
        while (currentFish.Mooches.Length > 0)
        {
            var moochFish = currentFish.Mooches[^1];
            if (targetMoochChain.Contains(moochFish))
            {
                break;
            }
            targetMoochChain.Add(moochFish);
            lastMoochFish = moochFish;
            currentFish = moochFish;
        }

        var isPartOfTargetMoochChain = targetMoochChain.Contains(fish);

        var isSourceFish = false;
        if (lastMoochFish != null)
        {
            var sourcefish = lastMoochFish;
            isSourceFish = fish.BiteType == sourcefish.BiteType &&
                          fish.BiteType != BiteType.Unknown &&
                          fish.BiteType != BiteType.None &&
                          !isPartOfTargetMoochChain &&
                          !isTargetFish;
        }

        if (!isPartOfTargetMoochChain && !isSourceFish && !surfaceSlap.Enabled && !identicalCast.Enabled)
        {
            return;
        }

        if (preset.ListOfFish.Exists(config => config.Fish.Id == (int)fish.ItemId))
        {
            return;
        }

        AHAutoMooch? mooch = null;
        if (isPartOfTargetMoochChain)
        {
            mooch = new AHAutoMooch(fish.ItemId);
        }

        var fishConfig = new AHFishConfig((int)fish.ItemId)
        {
            Enabled = true,
            SurfaceSlap = surfaceSlap,
            IdenticalCast = identicalCast,
            Mooch = mooch,
            NeverMooch = false
        };

        preset.ListOfFish.Add(fishConfig);
    }

    private static AHAutoSurfaceSlap DetermineSurfaceSlap(Fish fish, Fish[] targetFishList, HashSet<Fish> allFish, ConfigPreset? gbrPreset)
    {
        var isTargetFish = Array.Exists(targetFishList, f => f.ItemId == fish.ItemId);
        if (isTargetFish)
        {
            return new AHAutoSurfaceSlap(false);
        }

        if (fish.SurfaceSlap != null)
        {
            return new AHAutoSurfaceSlap(true)
            {
                ConditionSet = CreateGpConditionSet(200, true)
            };
        }

        var surfaceSlapConfig = GetFishingActionConfig(gbrPreset, x => x.SurfaceSlap, GatherBuddy.Config.AutoGatherConfig.EnableSurfaceSlap,
            GatherBuddy.Config.AutoGatherConfig.SurfaceSlapGPThreshold, GatherBuddy.Config.AutoGatherConfig.SurfaceSlapGPAbove);
        if (!surfaceSlapConfig.Enabled)
        {
            return new AHAutoSurfaceSlap(false);
        }

        var isMoochFish = IsMoochOfAny(allFish, fish);
        if (isMoochFish)
        {
            return new AHAutoSurfaceSlap(false);
        }

        var fishBiteType = fish.BiteType;
        if (fishBiteType == BiteType.Unknown || fishBiteType == BiteType.None)
        {
            return new AHAutoSurfaceSlap(false);
        }

        var sharesBiteType = Array.Exists(targetFishList, targetFish =>
        {
            var relevantBiteType = targetFish.Mooches.Length > 0 ? targetFish.Mooches[0].BiteType : targetFish.BiteType;
            return fishBiteType == relevantBiteType
                && relevantBiteType != BiteType.Unknown
                && relevantBiteType != BiteType.None;
        });

        if (sharesBiteType)
        {
            return new AHAutoSurfaceSlap(
                enabled: true,
                gpThreshold: surfaceSlapConfig.Threshold,
                gpThresholdAbove: surfaceSlapConfig.ThresholdAbove
            )
            {
                ConditionSet = CreateGpConditionSet(surfaceSlapConfig.Threshold, surfaceSlapConfig.ThresholdAbove)
            };
        }

        return new AHAutoSurfaceSlap(false);
    }

    private static AHAutoIdenticalCast DetermineIdenticalCast(Fish fish, Fish[] targetFishList, ConfigPreset? gbrPreset)
    {
        var identicalCastConfig = GetFishingActionConfig(gbrPreset, x => x.IdenticalCast,
            GatherBuddy.Config.AutoGatherConfig.EnableIdenticalCast, GatherBuddy.Config.AutoGatherConfig.IdenticalCastGPThreshold,
            GatherBuddy.Config.AutoGatherConfig.IdenticalCastGPAbove);
        if (!identicalCastConfig.Enabled)
        {
            return new AHAutoIdenticalCast(false);
        }

        var isTargetFish = Array.Exists(targetFishList, f => f.ItemId == fish.ItemId);
        if (!isTargetFish)
        {
            return new AHAutoIdenticalCast(false);
        }

        return new AHAutoIdenticalCast(
            enabled: true,
            gpThreshold: identicalCastConfig.Threshold,
            gpThresholdAbove: identicalCastConfig.ThresholdAbove
        )
        {
            ConditionSet = CreateGpConditionSet(identicalCastConfig.Threshold, identicalCastConfig.ThresholdAbove)
        };
    }

    private static void ConfigureExtraCfg(AHCustomPresetConfig preset, uint? baitId)
    {
        if (baitId == null)
        {
            GatherBuddy.Log.Warning($"[AutoHook] No bait ID available for ExtraCfg, skipping Force Bait Swap configuration");
            return;
        }

        preset.ExtraCfg = new AHExtraCfg
        {
            Enabled = true,
            ForceBaitSwap = true,
            ForcedBaitId = baitId.Value
        };
    }

    private static void ConfigureAutoCasts(AHCustomPresetConfig preset, Fish[] fishList, ConfigPreset? gbrPreset)
    {
        var hasMooches = Array.Exists(fishList, f => f.Mooches.Length > 0);
        var needsCollect = Array.Exists(fishList, f => f.ItemData.IsCollectable);
        var canBeReduced = Array.Exists(fishList, f => f.ItemData.AetherialReduce != 0);

        GatherBuddy.Log.Debug($"[AutoHook] ConfigureAutoCasts: Fish count={fishList.Length}, needsCollect={needsCollect}");
        foreach (var fish in fishList)
        {
            GatherBuddy.Log.Debug($"[AutoHook]   Fish: {fish.Name[GatherBuddy.Language]} (ID:{fish.ItemId}), IsCollectable={fish.ItemData.IsCollectable}");
        }
        var shouldUsePatience = hasMooches || needsCollect || canBeReduced;
        var needsPatience = shouldUsePatience
            && GetFishingToggleConfig(gbrPreset, x => x.Patience, GatherBuddy.Config.AutoGatherConfig.UsePatience);
        var cordialConfig = GetFishingCordialConfig(gbrPreset);
        var hasSurfaceSlap = Array.Exists(fishList, f => f.SurfaceSlap != null);
        var shouldUsePrizeCatch = hasSurfaceSlap || hasMooches;
        var prizeCatchConfig = GetFishingActionConfig(gbrPreset, x => x.PrizeCatch, GatherBuddy.Config.AutoGatherConfig.UsePrizeCatch,
            GatherBuddy.Config.AutoGatherConfig.PrizeCatchGPThreshold, GatherBuddy.Config.AutoGatherConfig.PrizeCatchGPAbove);
        var chumConfig = GetFishingActionConfig(gbrPreset, x => x.Chum, GatherBuddy.Config.AutoGatherConfig.UseChum,
            GatherBuddy.Config.AutoGatherConfig.ChumGPThreshold, GatherBuddy.Config.AutoGatherConfig.ChumGPAbove);
        var usePrizeCatch = shouldUsePrizeCatch && prizeCatchConfig.Enabled;
        var useChum = chumConfig.Enabled;

        var fisherLevel = DiscipleOfLand.FisherLevel;
        const uint patienceId = 4102;
        const uint patience2Id = 4106;
        var patienceActionId = fisherLevel >= 60 ? patience2Id : patienceId;
        var patienceGpCost = fisherLevel >= 60 ? 560 : 200;

        AHAutoPatience? patienceConfig = null;
        if (needsPatience)
        {
            patienceConfig = new AHAutoPatience
            {
                Enabled = true,
                Id = patienceActionId,
                GpThreshold = patienceGpCost,
                GpThresholdAbove = true
            };
        }

        preset.AutoCastsCfg = new AHAutoCastsConfig
        {
            EnableAll = true,
            DontCancelMooch = true,
            TurnCollectOffWithoutAnimCancel = true,
            CastLine = new AHAutoCastLine
            {
                Enabled = true
            },
            CastMooch = hasMooches ? new AHAutoMoochCast
            {
                Enabled = true
            } : null,
            CastPatience = patienceConfig,
            CastCollect = needsCollect ? new AHAutoCollect
            {
                Enabled = true
            } : null,
            CastCordial = cordialConfig.Enabled ? new AHAutoCordial
            {
                Enabled = true,
                GpThreshold = cordialConfig.Threshold,
                GpThresholdAbove = cordialConfig.ThresholdAbove
            } : null,
            CastPrizeCatch = usePrizeCatch ? new AHAutoPrizeCatch
            {
                Enabled = true,
                UseWhenMoochIIOnCD = false,
                UseOnlyWithIdenticalCast = false,
                UseOnlyWithActiveSlap = hasSurfaceSlap,
                GpThreshold = prizeCatchConfig.Threshold,
                GpThresholdAbove = prizeCatchConfig.ThresholdAbove
            } : null,
            CastChum = useChum ? new AHAutoChum
            {
                Enabled = true,
                GpThreshold = chumConfig.Threshold,
                GpThresholdAbove = chumConfig.ThresholdAbove
            } : null,
            CastThaliaksFavor = new AHAutoThaliaksFavor
            {
                Enabled = true,
                ThaliaksFavorStacks = 3,
                ThaliaksFavorRecover = 150,
                UseWhenCordialCD = cordialConfig.Enabled
            }
        };

        GatherBuddy.Log.Debug($"[AutoHook] CastCollect configured: {(preset.AutoCastsCfg.CastCollect != null ? $"Enabled={preset.AutoCastsCfg.CastCollect.Enabled}" : "null")}");
    }
}
