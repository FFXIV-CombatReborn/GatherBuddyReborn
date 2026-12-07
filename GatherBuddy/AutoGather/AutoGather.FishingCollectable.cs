using GatherBuddy.AutoGather.Collectables;
using GatherBuddy.Automation;
using Lumina.Excel.Sheets;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace GatherBuddy.AutoGather
{
    public partial class AutoGather
    {
        private static readonly List<string> CollectablePatterns =
        [
            "collectability of",
            "収集価値",
            "收藏价值",
            "收藏價值",
            "Sammlerwert",
            "Valeur de collection"
        ];

        private unsafe bool HandleFishingCollectable()
        {
            if (!GatherBuddy.Config.AutoGatherConfig.AutoCollectablesFishing)
            {
                return false;
            }

            var addon = SelectYesnoAddon;
            if (addon == null || !addon->IsReady)
            {
                return false;
            }

            var master = new AddonMaster.SelectYesno(addon);
            var text = master.TextLegacy;

            if (!CollectablePatterns.Exists(text.Contains))
            {
                GatherBuddy.Log.Debug($"[AutoCollectable] SelectYesno prompt did not match collectable patterns: {text}");
                return false;
            }

            GatherBuddy.Log.Debug($"[AutoCollectable] Detected collectable dialog with text: {text}");

            if (addon->AtkValuesCount < 15)
            {
                GatherBuddy.Log.Debug($"[AutoCollectable] Not enough AtkValues ({addon->AtkValuesCount}), cannot read item ID");
                return false;
            }

            var itemIdEncoded = addon->AtkValues[14].UInt;
            if (itemIdEncoded < 500000)
            {
                GatherBuddy.Log.Debug($"[AutoCollectable] Invalid encoded item ID: {itemIdEncoded}");
                return false;
            }

            var itemId = itemIdEncoded - 500000;
            GatherBuddy.Log.Debug($"[AutoCollectable] Extracted item ID: {itemId} (from encoded value {itemIdEncoded})");

            var itemSheet = Dalamud.GameData.GetExcelSheet<Item>();
            var item = itemSheet.GetRowOrDefault(itemId);

            if (item == null || item.Value.RowId == 0)
            {
                GatherBuddy.Log.Debug($"[AutoCollectable] Failed to find item with ID {itemId}");
                return false;
            }

            var itemValue = item.Value;
            if (!itemValue.IsCollectable)
            {
                GatherBuddy.Log.Debug($"[AutoCollectable] Item [{itemValue.RowId}] {itemValue.Name} is not a collectable");
                return false;
            }

            GatherBuddy.Log.Debug($"[AutoCollectable] Detected item [{itemValue.RowId}] {itemValue.Name}");

            var score = Regex.Match(text, @"\d+(?:[,. '’\u00a0\u202f]\d{3})*").Value;
            if (!int.TryParse(Regex.Replace(score, @"\D", string.Empty), out var value))
            {
                GatherBuddy.Log.Debug($"[AutoCollectable] Failed to parse collectability value from text");
                return false;
            }

            if (CollectableInventoryHelper.GetMinimumShopCollectability(itemId) is not { } minimum)
            {
                return false;
            }

            var accept = value >= minimum;
            var button = accept ? addon->YesButton : addon->NoButton;
            if (button == null || !button->IsEnabled)
            {
                return false;
            }

            GatherBuddy.Log.Debug($"[AutoCollectable] {itemValue.Name}: collectability {value}, minimum {minimum}, accept={accept}");
            Callback.Fire(&addon->AtkUnitBase, true, accept ? 0 : 1);
            return true;
        }
    }
}
