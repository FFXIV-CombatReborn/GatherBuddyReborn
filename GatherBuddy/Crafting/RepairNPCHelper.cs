using Lumina.Data.Files;
using Lumina.Data.Parsing.Layer;
using Lumina.Excel.Sheets;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;

namespace GatherBuddy.Crafting;

public class RepairNPCData
{
    public uint DataId { get; set; }
    public string Name { get; set; } = string.Empty;
    public uint TerritoryType { get; set; }
    public Vector3 Position { get; set; }
    public int RepairIndex { get; set; }
}

public static class RepairNPCHelper
{
    public static List<RepairNPCData> RepairNPCs { get; } = [];

    public static void PopulateRepairNPCs()
    {
        try
        {
            var territorySheet = Dalamud.GameData.GetExcelSheet<TerritoryType>();
            var eNpcResidentSheet = Dalamud.GameData.GetExcelSheet<ENpcResident>();
            var eNpcBaseSheet = Dalamud.GameData.GetExcelSheet<ENpcBase>();

            if (territorySheet == null || eNpcResidentSheet == null || eNpcBaseSheet == null)
            {
                GatherBuddy.Log.Error("[RepairNPCHelper] Could not get required Excel sheets");
                return;
            }

            var excludedTerritories = new HashSet<uint> { 1237, 1291, 573, 574, 575, 654, 985 };
            var cityAreaTerritories = new List<TerritoryType>();
            var territoriesToProcess = new List<TerritoryType>();
            foreach (var t in territorySheet)
            {
                if (t.TerritoryIntendedUse.RowId == 0)
                {
                    cityAreaTerritories.Add(t);
                }

                if (!excludedTerritories.Contains(t.RowId))
                {
                    territoriesToProcess.Add(t);
                }
            }

            var allNpcInstances = new List<(uint DataId, uint TerritoryId, Vector3 Position)>();
            BuildNPCInstancesFromLgbFiles(territoriesToProcess, allNpcInstances);

            var repairNPCsByDataId = new Dictionary<uint, (string Name, int RepairIndex)>();

            foreach (var eNpcResident in eNpcResidentSheet)
            {
                if (eNpcResident.RowId == 0)
                {
                    continue;
                }

                if (!eNpcBaseSheet.TryGetRow(eNpcResident.RowId, out var eNpcBase))
                {
                    continue;
                }

                var repairIndex = -1;
                for (var i = 0; i < eNpcBase.ENpcData.Count; i++)
                {
                    if (eNpcBase.ENpcData[i].RowId == 720915)
                    {
                        repairIndex = i;
                        break;
                    }
                }

                if (repairIndex < 0)
                {
                    continue;
                }

                var name = ToTitleCase(eNpcResident.Singular.ExtractText());
                if (string.IsNullOrWhiteSpace(name))
                {
                    continue;
                }

                repairNPCsByDataId[eNpcResident.RowId] = (name, repairIndex);
            }

            var addedDataIds = new HashSet<uint>();

            foreach (var instance in allNpcInstances)
            {
                if (!repairNPCsByDataId.TryGetValue(instance.DataId, out var npcData))
                {
                    continue;
                }

                if (addedDataIds.Contains(instance.DataId))
                {
                    continue;
                }

                addedDataIds.Add(instance.DataId);
                RepairNPCs.Add(new RepairNPCData
                {
                    DataId = instance.DataId,
                    Name = npcData.Name,
                    Position = instance.Position,
                    TerritoryType = instance.TerritoryId,
                    RepairIndex = npcData.RepairIndex
                });
            }

            RepairNPCs.Sort((first, second) =>
            {
                var cityFirst = cityAreaTerritories.FindIndex(t => t.RowId == first.TerritoryType);
                var citySecond = cityAreaTerritories.FindIndex(t => t.RowId == second.TerritoryType);

                var scoreFirst = (cityFirst < 0 ? 5000 : cityFirst) + first.TerritoryType;
                var scoreSecond = (citySecond < 0 ? 5000 : citySecond) + second.TerritoryType;

                return scoreFirst.CompareTo(scoreSecond);
            });

            RestorePreferredNPC();
        }
        catch (Exception ex)
        {
            GatherBuddy.Log.Error($"[RepairNPCHelper] Error populating repair NPCs: {ex.Message}");
        }
    }

    public static void RestorePreferredNPC()
    {
        var config = GatherBuddy.Config.VulcanRepairConfig;
        if (config.PreferredRepairNPCDataId != 0)
        {
            config.PreferredRepairNPC = RepairNPCs.Find(npc => npc.DataId == config.PreferredRepairNPCDataId);
            if (config.PreferredRepairNPC != null)
            {
                GatherBuddy.Log.Information($"[RepairNPCHelper] Restored preferred repair NPC: {config.PreferredRepairNPC.Name}");
            }
            else
            {
                GatherBuddy.Log.Warning($"[RepairNPCHelper] Could not find preferred repair NPC with DataId {config.PreferredRepairNPCDataId}");
            }
        }
    }

    private static void BuildNPCInstancesFromLgbFiles(List<TerritoryType> territoryTypes, List<(uint DataId, uint TerritoryId, Vector3 Position)> instances)
    {
        foreach (var territoryType in territoryTypes)
        {
            try
            {
                var lgbFile = GetLgbFile(territoryType, "planevent.lgb");
                if (lgbFile == null)
                {
                    continue;
                }

                foreach (var layer in lgbFile.Layers)
                {
                    foreach (var instanceObject in layer.InstanceObjects)
                    {
                        if (instanceObject.AssetType != LayerEntryType.EventNPC)
                        {
                            continue;
                        }

                        var eNPCInstanceObject = (LayerCommon.ENPCInstanceObject)instanceObject.Object;
                        var eNpcResidentDataId = eNPCInstanceObject.ParentData.ParentData.BaseId;

                        if (eNpcResidentDataId == 0)
                        {
                            continue;
                        }

                        var position = new Vector3(
                            instanceObject.Transform.Translation.X,
                            instanceObject.Transform.Translation.Y,
                            instanceObject.Transform.Translation.Z);

                        instances.Add((eNpcResidentDataId, territoryType.RowId, position));
                    }
                }
            }
            catch
            {
            }
        }
    }

    private static LgbFile? GetLgbFile(TerritoryType territoryType, string lgbFileName)
    {
        try
        {
            var bgPath = territoryType.Bg.ExtractText();
            if (string.IsNullOrEmpty(bgPath))
            {
                return null;
            }

            var levelIndex = bgPath.IndexOf("/level/", StringComparison.Ordinal);
            if (levelIndex < 0)
            {
                return null;
            }

            var path = $"bg/{bgPath.Substring(0, levelIndex + 1)}level/{lgbFileName}";
            return Dalamud.GameData.GetFile<LgbFile>(path);
        }
        catch
        {
            return null;
        }
    }

    private static string ToTitleCase(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return text;
        }

        var textInfo = CultureInfo.InvariantCulture.TextInfo;
        return textInfo.ToTitleCase(text.ToLowerInvariant());
    }
}
