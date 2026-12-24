using Dalamud.Interface.Textures;
using FFXIVClientStructs.FFXIV.Client.Game;
using GatherBuddy.Classes;
using GatherBuddy.Enums;
using GatherBuddy.Interfaces;
using GatherBuddy.Time;
using System;
using System.Collections.Generic;

namespace GatherBuddy.Gui;

public partial class Interface
{
    public class ExtendedGatherable
    {
        public enum LogState
        {
            Unknown,
            NotTracked,
            Ungathered,
            Gathered,
        }
        public Gatherable Data;
        public ISharedImmediateTexture Icon;
        public string Territories;
        public string Uptimes;
        public string Folklore;
        public string Level;
        public string NodeNames;
        public string Expansion;
        public string Aetherytes;
        public LogState GatheredState;
        public bool Leveling;
        public bool NotTrackedByGatheringLog;

        private bool _gatheredStatusFailureLogged;

        public (ILocation, TimeInterval) Uptime
            => GatherBuddy.UptimeManager.BestLocation(Data);

        private static void AddDistinct(List<string> values, string value)
        {
            if (!values.Contains(value))
            {
                values.Add(value);
            }
        }

        private static BitfieldUptime CombineUptimes(List<GatheringNode> nodes)
        {
            var times = nodes[0].Times;
            for (var i = 1; i < nodes.Count; i++)
            {
                times = BitfieldUptime.Combine(times, nodes[i].Times);
            }

            return times;
        }

        public ExtendedGatherable(Gatherable data)
        {
            Data = data;
            Icon = Icons.DefaultStorage.TextureProvider.GetFromGameIcon(new GameIconLookup(data.ItemData.Icon));

            var territories = new List<string>();
            var nodeNames = new List<string>();
            var aetherytes = new List<string>();
            var hasEmptyFolklore = false;
            var hasLeveling = false;
            var hasNonLeveling = false;
            foreach (var n in data.NodeList)
            {
                AddDistinct(territories, n.Territory.Name);
                AddDistinct(nodeNames, n.Name);
                if (n.ClosestAetheryte != null)
                {
                    AddDistinct(aetherytes, n.ClosestAetheryte.Name);
                }

                hasEmptyFolklore |= n.Folklore.Length == 0;
                hasLeveling |= n.IsLeveling;
                hasNonLeveling |= !n.IsLeveling;
            }

            Territories = string.Join("\n", territories);
            if (!Territories.Contains('\n'))
            {
                Territories = '\0' + Territories;
            }

            Folklore = data.NodeList.Count == 0 || hasEmptyFolklore
                ? string.Empty
                : data.NodeList[0].Folklore;
            Uptimes = data.NodeType switch
            {
                NodeType.Regular => "Always",
                NodeType.Unknown => "Unknown",
                _ => CombineUptimes(data.NodeList).PrintHours(true),
            };
            Level = Data.LevelString();
            NodeNames = string.Join("\n", nodeNames);
            if (!NodeNames.Contains('\n'))
            {
                NodeNames = '\0' + NodeNames;
            }

            Expansion = data.ExpansionIdx switch
            {
                0 => "ARR",
                1 => "HW",
                2 => "SB",
                3 => "ShB",
                4 => "EW",
                5 => "DT",
                _ => "Unk",
            };
            Aetherytes = string.Join("\n", aetherytes);
            if (!Aetherytes.Contains('\n'))
            {
                Aetherytes = '\0' + Aetherytes;
            }

            Leveling = hasLeveling;
            if (hasLeveling && hasNonLeveling)
            {
                GatherBuddy.Log.Debug($"[GatherablesTab] Gatherable {Data.ItemId} has mixed leveling classification across nodes.");
            }

            NotTrackedByGatheringLog = !Data.IsInLevelGatheringLog
             && (Data.ItemData.IsCollectable
                 || Data.ItemData.AlwaysCollectable
                 || Data.IsTreasureMap
                 || Data.ItemData.ItemSearchCategory.RowId == 0);

            UpdateGatheredStatus();
        }

        public void UpdateGatheredStatus()
        {
            if (NotTrackedByGatheringLog)
            {
                GatheredState = LogState.NotTracked;
                _gatheredStatusFailureLogged = false;
                return;
            }
            if (Data.GatheringId == 0 || Data.GatheringId > ushort.MaxValue)
            {
                if (!_gatheredStatusFailureLogged)
                {
                    GatherBuddy.Log.Debug(
                        $"[GatherablesTab] Unable to check gathered status for item {Data.ItemId}: invalid gathering item id {Data.GatheringId}.");
                    _gatheredStatusFailureLogged = true;
                }
                GatheredState = LogState.Unknown;
                return;
            }

            try
            {
                GatheredState = QuestManager.IsGatheringItemGathered((ushort)Data.GatheringId)
                    ? LogState.Gathered
                    : LogState.Ungathered;
                _gatheredStatusFailureLogged = false;
            }
            catch (Exception ex)
            {
                if (!_gatheredStatusFailureLogged)
                {
                    GatherBuddy.Log.Debug(
                        $"[GatherablesTab] Failed to check gathered status for item {Data.ItemId} / gathering item {Data.GatheringId}: {ex.Message}");
                    _gatheredStatusFailureLogged = true;
                }
                GatheredState = LogState.Unknown;
            }
        }
    }
}
