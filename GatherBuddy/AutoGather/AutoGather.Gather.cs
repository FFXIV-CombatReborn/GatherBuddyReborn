using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Game.Text.SeStringHandling;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using GatherBuddy.AutoGather.AtkReaders;
using GatherBuddy.AutoGather.Extensions;
using GatherBuddy.AutoGather.Helpers;
using GatherBuddy.AutoGather.Lists;
using GatherBuddy.Classes;
using GatherBuddy.Helpers;
using GatherBuddy.Utilities;
using System;
using System.Collections.Generic;
using System.Numerics;

namespace GatherBuddy.AutoGather
{
    public partial class AutoGather
    {
        private unsafe void EnqueueNodeInteraction(IGameObject gameObject, Gatherable targetItem)
        {
            var targetSystem = TargetSystem.Instance();
            Dalamud.ToastGui.ErrorToast -= HandleNodeInteractionErrorToast;
            Dalamud.ToastGui.ErrorToast += HandleNodeInteractionErrorToast;

            if (targetSystem == null)
            {
                return;
            }

            // Delay interaction by one frame after stopping movement to avoid the "Unable to execute command while in flight" error.
            TaskManager.Enqueue(() =>
            {
                _lastNodeInteractionTime = Environment.TickCount64;
                targetSystem->OpenObjectInteraction((FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject*)gameObject.Address);
                GatherBuddy.Log.Debug($"Interacting with node, "
                    + $"distanceXZ: {Vector2.Distance(gameObject.Position.ToVector2(), Player.Position.ToVector2())}, "
                    + $"distanceY: {Player.Position.Y - gameObject.Position.Y}, "
                    + $"Conditions: {string.Join(' ', Dalamud.Conditions.AsReadOnlySet())}.");
            });

            // If flying, it takes up to 600 ms for the Mounted condition to fade and up to 500 ms more for the Gathering condition to appear.

            TaskManager.Enqueue(() =>
            {
                if (Dalamud.Conditions[ConditionFlag.Gathering])
                {
                    GatherBuddy.Log.Debug($"Opening node took {Environment.TickCount64 - _lastNodeInteractionTime} ms.");
                    return true;
                }
                return false;
            }, 1100, "Node interaction");

            TaskManager.Enqueue(() =>
            {
                Dalamud.ToastGui.ErrorToast -= HandleNodeInteractionErrorToast;
                if (!Dalamud.Conditions[ConditionFlag.Gathering] && Dalamud.Conditions[ConditionFlag.Mounted] && Dalamud.Conditions[ConditionFlag.InFlight] && !Dalamud.Conditions[ConditionFlag.Diving])
                {
                    ForceLandAndDismount();
                }
            });
        }

        private unsafe void HandleNodeInteractionErrorToast(ref SeString message, ref bool isHandled)
        {
            // With current navigation, getting 'Unable to execute command while in flight' means we are either too high above the ground
            // or even not above traversable ground, so retrying node interaction is pointless, force dismount instead.
            // In the rare cases of 'Unable to execute command while jumping' we are already dismounted, so just Abort() to retry.

            Dalamud.ToastGui.ErrorToast -= HandleNodeInteractionErrorToast;
            var text = message.TextValue;
            GatherBuddy.Log.Debug($"Node interaction error toast detected: {text}.");
            TaskManager.Abort();
            if (Dalamud.Conditions[ConditionFlag.InFlight])
            {
                ForceLandAndDismount();
            }
            else
            {
                TaskManager.DelayNext(400);
            }
        }

        private void EnqueueSpearfishingNodeInteraction(IGameObject gameObject, Classes.Fish targetFish, FishingSpot expectedSpot)
        {
            if (!gameObject.IsTargetable)
            {
                return;
            }

            if (!TryGetSpearfishingNodeState(gameObject, out var nodeState)
             || nodeState.RemainingCount == 0
             || !MatchesSpearfishingSpot(expectedSpot, nodeState))
            {
                return;
            }

            var gatheringPrerequisites = targetFish.Predators.Length > 0 && !expectedSpot.IsShadowNode;
            var shouldUseCollectorsGlove = !gatheringPrerequisites && targetFish.ItemData.IsCollectable;
            var shouldSetCollectorsGlove = gatheringPrerequisites || expectedSpot.IsShadowNode || shouldUseCollectorsGlove;
            var collectorsGloveActive = false;
            var gloveStatuses = Actions.CollectorsGlove.StatusProvide;
            if (gloveStatuses != null)
            {
                foreach (var status in Player.Status)
                {
                    if (Array.IndexOf(gloveStatuses, status.StatusId) >= 0)
                    {
                        collectorsGloveActive = true;
                        break;
                    }
                }
            }
            if (shouldSetCollectorsGlove && collectorsGloveActive != shouldUseCollectorsGlove)
            {
                TaskManager.Enqueue(() => UseAction(Actions.CollectorsGlove));
                TaskManager.DelayNext(1000);
            }

            TaskManager.Enqueue(() => InteractWithCurrentSpearfishingNode(expectedSpot));
            TaskManager.Enqueue(() => Dalamud.Conditions[ConditionFlag.Gathering], 500);

            TaskManager.Enqueue(() =>
            {
                if (!Dalamud.Conditions[ConditionFlag.Gathering])
                {
                    InteractWithCurrentSpearfishingNode(expectedSpot);
                }
            });
            TaskManager.Enqueue(() => Dalamud.Conditions[ConditionFlag.Gathering], 500);
        }

        private unsafe void InteractWithCurrentSpearfishingNode(FishingSpot expectedSpot)
        {
            IGameObject? gameObject = null;
            var bestDistance = float.MaxValue;
            foreach (var candidate in Dalamud.Objects)
            {
                if (!candidate.IsTargetable
                    || Vector2.Distance(candidate.Position.ToVector2(), Player.Position.ToVector2()) >= 3.5f
                    || Math.Abs(candidate.Position.Y - Player.Position.Y) >= 3
                    || !TryGetSpearfishingNodeState(candidate, out var state)
                    || state.RemainingCount <= 0
                    || !MatchesSpearfishingSpot(expectedSpot, state)
                    || IsVisitedSpearfishingNode(state))
                {
                    continue;
                }

                var distance = Vector3.Distance(Player.Position, candidate.Position);
                if (gameObject == null || distance < bestDistance)
                {
                    gameObject = candidate;
                    bestDistance = distance;
                }
            }
            if (gameObject == null || gameObject.Address == nint.Zero)
            {
                return;
            }

            var targetSystem = TargetSystem.Instance();
            if (targetSystem == null)
            {
                return;
            }

            targetSystem->OpenObjectInteraction((FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject*)gameObject.Address);
        }

        private unsafe void EnqueueGatherItem(ItemSlot slot)
        {
            if (slot.Item.ItemData.IsCollectable)
            {
                // Since it's possible that we are not gathering the top item in the list,
                // we need to remember what we are going to gather inside MasterpieceAddon
                var quantity = GetActiveItemQuantity(slot.Item);
                var useRetainerInventory = _plugin.AutoGatherListsManager.UsesRetainerInventory(slot.Item);
                if (quantity == 0)
                {
                    quantity = GetFallbackItemQuantity(slot.Item);
                    useRetainerInventory = true;
                }

                CurrentCollectableRotation = new CollectableRotation(MatchConfigPreset(slot.Item), slot.Item,
                    quantity, useRetainerInventory);
            }

            EnqueueActionWithDelay(slot.Gather);

            if (slot.Item.IsTreasureMap)
            {
                TaskManager.Enqueue(() => Dalamud.Conditions[ConditionFlag.ExecutingGatheringAction], 1000);
                TaskManager.Enqueue(() => !Dalamud.Conditions[ConditionFlag.ExecutingGatheringAction]);
                TaskManager.Enqueue(DiscipleOfLand.RefreshNextTreasureMapAllowance);
            }
        }

        /// <summary>
        /// Checks if desired item could or should be gathered and may change it to something more suitable
        /// </summary>
        /// <returns>UseSkills: True if the selected item is in the gathering list; false if we gather a collectable or some unneeded junk
        /// Slot: ItemSlot of item to gather</returns>
        private (bool UseSkills, ItemSlot Slot) GetItemSlotToGather(GatherTarget gatherTarget)
        {
            System.Diagnostics.Debug.Assert(gatherTarget == default || gatherTarget.Gatherable != null && gatherTarget.Node != null);

            if (GatheringWindowReader == null)
            {
                throw new InvalidOperationException("GatheringWindowReader is null");
            }

            var available = new List<ItemSlot>();
            foreach (var i in GatheringWindowReader.ItemSlots)
            {
                if (!i.IsEmpty && CheckItemOvercap(i))
                {
                    available.Add(i);
                }
            }

            if (GatherBuddy.Config.AutoGatherConfig.AlwaysGatherMaps && DiscipleOfLand.NextTreasureMapAllowance < GatherBuddy.Time.ServerTime.DateTime
             && available.Find(i => i.Item.IsTreasureMap) is { } treasureMap)
            {
                return (false, treasureMap);
            }

            var target = gatherTarget != default
                ? available.Find(a => gatherTarget.Gatherable?.ItemId == a.Item.ItemId)
                : null;

            //Gather crystals when using The Giving Land
            if (HasGivingLandBuff && (target == null || !target.Item.IsCrystal))
            {
                var crystal = GetAnyCrystalInNode();
                if (crystal != null)
                {
                    return (true, crystal);
                }
            }

            if (target != null && target.Item.GetTotalCount(_plugin.AutoGatherListsManager.UsesRetainerInventory(gatherTarget.Item)) < gatherTarget.Quantity)
            {
                //The target item is found in the node, would not overcap and we need to gather more of it
                return (!target.IsCollectable, target);
            }

            var fallbackSkills = GatherBuddy.Config.AutoGatherConfig.UseSkillsForFallbackItems;

            //If there is any other item that we want in the node, gather it
            var slot = FindFirstListedSlot(available);
            if (slot != null)
            {
                return (!slot.IsCollectable, slot);
            }

            //If there is any fallback item, gather it
            slot = FindFirstFallbackSlot(available);
            if (slot != null)
            {
                return (fallbackSkills && !slot.IsCollectable, slot);
            }

            if (Diadem.IsInside && gatherTarget != default && gatherTarget.Gatherable != null)
            {
                var targetLevel = gatherTarget.Gatherable.Level;

                slot = null;
                foreach (var s in available)
                {
                    if (s.Item != null && s.Item.Level == targetLevel && !s.Item.IsTreasureMap && !s.IsCollectable
                     && (slot == null || s.ItemLevel > slot.ItemLevel))
                    {
                        slot = s;
                    }
                }

                if (slot != null)
                {
                    return (false, slot);
                }
            }

            //Check if we should and can abandon the node
            var targetMissingButNeeded = gatherTarget != default && target == null
             && gatherTarget.Item.GetTotalCount(_plugin.AutoGatherListsManager.UsesRetainerInventory(gatherTarget.Item)) < gatherTarget.Quantity;
            if (GatherBuddy.Config.AutoGatherConfig.AbandonNodes && !targetMissingButNeeded)
            {
                throw new NoGatherableItemsInNodeException();
            }

            if (target != null)
            {
                //Gather unneeded target item as a fallback
                return (false, target);
            }

            //Gather any crystals
            slot = GetAnyCrystalInNode();
            if (slot != null)
            {
                return (false, slot);
            }
            //If there are no crystals, gather anything which is not treasure map nor collectable
            slot = available.Find(s => (!s.Item?.IsTreasureMap ?? false) && !s.IsCollectable);
            if (slot != null)
            {
                return (false, slot);
            }
            //Abort if there are no items we can gather
            throw new NoGatherableItemsInNodeException();
        }

        private bool CheckItemOvercap(ItemSlot s)
        {
            if (s.Item == null)
            {
                return false;
            }
            //If it's a treasure map, we can have only one in the inventory
            if (s.Item.IsTreasureMap && GetInventoryItemCount(s.Item.ItemId) != 0)
            {
                return false;
            }
            //If it's a crystal, we can't have more than 9999
            if (s.Item.IsCrystal && GetInventoryItemCount(s.Item.ItemId) > 9999 - s.Yield)
            {
                return false;
            }

            return true;
        }

        private ItemSlot? GetAnyCrystalInNode()
        {
            if (GatheringWindowReader == null)
            {
                throw new InvalidOperationException("GatheringWindowReader is null");
            }

            ItemSlot? best = null;
            var bestOrder = 0;
            var bestCount = 0;
            foreach (var s in GatheringWindowReader.ItemSlots)
            {
                if (s.IsEmpty || !s.Item.IsCrystal || !CheckItemOvercap(s))
                {
                    continue;
                }

                var order = IsActiveCrystal(s.Item) ? 1 : 0;
                var count = s.Item.GetInventoryCount();
                if (best == null || order < bestOrder || (order == bestOrder && count < bestCount))
                {
                    best = s;
                    bestOrder = order;
                    bestCount = count;
                }
            }

            return best;
        }

        private bool IsActiveCrystal(Gatherable item)
        {
            foreach (var i in _activeItemList)
            {
                if ((i.Gatherable?.IsCrystal ?? false) && i.Item == item)
                {
                    return true;
                }
            }

            return false;
        }

        private uint GetActiveItemQuantity(Gatherable item)
        {
            foreach (var x in _activeItemList)
            {
                if (x.Item == item)
                {
                    return x.Quantity;
                }
            }

            return 0;
        }

        private uint GetFallbackItemQuantity(Gatherable item)
        {
            foreach (var (fallbackItem, quantity) in _plugin.AutoGatherListsManager.FallbackItems)
            {
                if (fallbackItem == item)
                {
                    return quantity;
                }
            }

            return 0;
        }

        private ItemSlot? FindFirstListedSlot(List<ItemSlot> available)
        {
            foreach (var i in ItemsToGather)
            {
                foreach (var s in available)
                {
                    if (i.Item == s.Item)
                    {
                        return s;
                    }
                }
            }

            return null;
        }

        private ItemSlot? FindFirstFallbackSlot(List<ItemSlot> available)
        {
            foreach (var (item, quantity) in _plugin.AutoGatherListsManager.FallbackItems)
            {
                foreach (var s in available)
                {
                    if (item == s.Item && CheckItemOvercap(s) && s.Item.GetTotalCount() < quantity)
                    {
                        return s;
                    }
                }
            }

            return null;
        }
    }
}
