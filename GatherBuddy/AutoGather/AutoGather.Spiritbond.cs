using Dalamud.Game.ClientState.Conditions;
using FFXIVClientStructs.FFXIV.Client.Game;
using GatherBuddy.Automation;
using GatherBuddy.Plugin;

namespace GatherBuddy.AutoGather;

public partial class AutoGather
{

    private unsafe int SpiritbondMax
    {
        get
        {
            if (!GatherBuddy.Config.AutoGatherConfig.DoMaterialize)
            {
                return 0;
            }

            var inventory = InventoryManager.Instance()->GetInventoryContainer(InventoryType.EquippedItems);
            var result = 0;
            for (var slot = 0; slot < inventory->Size; slot++)
            {
                var inventoryItem = inventory->GetInventorySlot(slot);
                if (inventoryItem == null || inventoryItem->ItemId <= 0)
                {
                    continue;
                }

                //GatherBuddy.Log.Debug("Slot " + slot + " has " + inventoryItem->Spiritbond + " Spiritbond");
                if (inventoryItem->SpiritbondOrCollectability == 10000)
                {
                    result++;
                }
            }

            return result;
        }
    }

    private unsafe void DoMateriaExtraction()
    {
        if (!QuestManager.IsQuestComplete(66174))
        {
            GatherBuddy.Config.AutoGatherConfig.DoMaterialize = false;
            Communicator.PrintError("[GatherBuddy Reborn] Materia extraction is enabled, but the relevant quest has not been completed yet. The feature has been disabled.");
            return;
        }
        if (MaterializeAddon == null)
        {
            StopNavigation();
            EnqueueActionWithDelay(() => ActionManager.Instance()->UseAction(ActionType.GeneralAction, 14));
            TaskManager.Enqueue(() => MaterializeAddon != null, "MaterializeAddon != null");
            return;
        }

        EnqueueActionWithDelay(() => { if (MaterializeAddon is var addon and not null) { Callback.Fire(&addon->AtkUnitBase, true, 2, 0); } });
        TaskManager.Enqueue(() => !Dalamud.Conditions[ConditionFlag.Occupied39], "!Dalamud.Conditions[ConditionFlag.Occupied39]");
        EnqueueActionWithDelay(() => { });

        if (SpiritbondMax == 1)
        {
            EnqueueActionWithDelay(() => { if (MaterializeAddon is var addon and not null) { Callback.Fire(&addon->AtkUnitBase, true, -1); } });
        }
    }
}
