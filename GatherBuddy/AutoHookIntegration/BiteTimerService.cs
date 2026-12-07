using GatherBuddy.AutoHookIntegration.Models;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace GatherBuddy.AutoHookIntegration;

public class BiteTimerService
{
    private const string FishListFileName = "fish_list.json";

    private readonly Dictionary<uint, BiteTimerData> _biteTimers = [];
    private bool _isLoaded;

    public BiteTimerService(string pluginConfigDirectory)
    {
        LoadBiteTimers(pluginConfigDirectory);
    }

    private void LoadBiteTimers(string pluginConfigDirectory)
    {
        try
        {
            var fishListPath = FindAutoHookFishListFile(pluginConfigDirectory);
            if (fishListPath == null)
            {
                GatherBuddy.Log.Warning($"[BiteTimerService] AutoHook {FishListFileName} not found. Bite timers will not be available for preset generation.");
                return;
            }

            List<BiteTimerData>? fishList;
            using (var stream = new FileStream(fishListPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                fishList = JsonSerializer.Deserialize<List<BiteTimerData>>(stream);
            }

            if (fishList == null)
            {
                GatherBuddy.Log.Error($"[BiteTimerService] Failed to deserialize {fishListPath}");
                return;
            }

            foreach (var fish in fishList)
            {
                if (fish.ItemId == 0 || fish.Max <= 0 || fish.Max < fish.Min)
                {
                    continue;
                }

                _biteTimers[fish.ItemId] = fish;
            }

            _isLoaded = true;
            GatherBuddy.Log.Debug($"[BiteTimerService] Loaded bite timers for {_biteTimers.Count} fish from {fishListPath}");
        }
        catch (Exception ex)
        {
            GatherBuddy.Log.Error($"[BiteTimerService] Error loading bite timers: {ex.Message}");
        }
    }

    private static string? FindAutoHookFishListFile(string pluginConfigDirectory)
    {
        try
        {
            var configDir = new DirectoryInfo(pluginConfigDirectory);
            var xivLauncherRoot = configDir.Parent?.Parent;

            if (xivLauncherRoot == null || !xivLauncherRoot.Exists)
            {
                GatherBuddy.Log.Debug("[BiteTimerService] Could not find XIVLauncher root directory");
                return null;
            }

            var installedPluginsDir = Path.Combine(xivLauncherRoot.FullName, "installedPlugins", "AutoHook");

            if (!Directory.Exists(installedPluginsDir))
            {
                GatherBuddy.Log.Debug("[BiteTimerService] AutoHook plugin directory not found");
                return null;
            }

            var versionDirs = Directory.GetDirectories(installedPluginsDir);
            Array.Sort(versionDirs, CompareVersionDirectoriesDescending);

            foreach (var versionDir in versionDirs)
            {
                var fishListPath = Path.Combine(versionDir, "Data", "FishData", FishListFileName);

                if (File.Exists(fishListPath))
                {
                    return fishListPath;
                }
            }

            GatherBuddy.Log.Debug($"[BiteTimerService] {FishListFileName} not found in any AutoHook version directory");
            return null;
        }
        catch (Exception ex)
        {
            GatherBuddy.Log.Error($"[BiteTimerService] Error finding AutoHook directory: {ex.Message}");
            return null;
        }
    }

    private static int CompareVersionDirectoriesDescending(string lhs, string rhs)
    {
        var lhsParsed = Version.TryParse(Path.GetFileName(lhs), out var lhsVersion);
        var rhsParsed = Version.TryParse(Path.GetFileName(rhs), out var rhsVersion);

        if (lhsParsed && rhsParsed)
        {
            return rhsVersion!.CompareTo(lhsVersion);
        }

        if (lhsParsed != rhsParsed)
        {
            return lhsParsed ? -1 : 1;
        }

        return string.Compare(rhs, lhs, StringComparison.OrdinalIgnoreCase);
    }

    public BiteTimerData? GetBiteTimers(uint fishItemId)
    {
        if (!_isLoaded)
        {
            return null;
        }

        return _biteTimers.GetValueOrDefault(fishItemId);
    }

    public bool IsLoaded => _isLoaded;
}
