using Dalamud.Interface.ImGuiNotification;
using GatherBuddy.Alarms;
using GatherBuddy.Config.Settings;
using GatherBuddy.Interfaces;
using GatherBuddy.Utility;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.IO;

namespace GatherBuddy.GatherHelper;

public partial class GatherWindowManager : IDisposable
{
    public const string FileName = "gather_window.json";

    private static readonly ConfigSiblingFile SaveFile = new(FileName, 1);

    public List<GatherWindowPreset> Presets = [];

    public List<IGatherable> ActiveItems = [];
    internal int ActiveItemsRevision { get; private set; }
    public List<IGatherable> SortedItems = [];

    private readonly AlarmManager _alarms;
    private bool _sortDirty = true;

    public GatherWindowManager(AlarmManager alarms)
    {
        _alarms = alarms;
        GatherBuddy.UptimeManager.UptimeChange += OnUptimeChange;
        SetShowGatherWindowAlarms(GatherBuddy.Config.ShowGatherWindowAlarms);
    }

    public void SetShowGatherWindowAlarms(bool value)
    {
        _alarms.ActiveAlarmsChanged -= OnActiveAlarmsChange;
        if (value)
        {
            _alarms.ActiveAlarmsChanged += OnActiveAlarmsChange;
        }

        SetActiveItems();
    }

    public void Dispose()
    {
        GatherBuddy.UptimeManager.UptimeChange -= OnUptimeChange;
        GC.SuppressFinalize(this);
    }

    private void OnUptimeChange(IGatherable item)
        => _sortDirty = true;

    private void OnActiveAlarmsChange()
        => SetActiveItems();

    public void SetActiveItems()
    {
        ActiveItems.Clear();
        foreach (var preset in Presets)
        {
            if (!preset.Enabled)
            {
                continue;
            }

            foreach (var item in preset.Items)
            {
                if (!ActiveItems.Contains(item))
                {
                    ActiveItems.Add(item);
                }
            }
        }

        if (GatherBuddy.Config.ShowGatherWindowAlarms && GatherBuddy.Config.AlarmsEnabled)
        {
            foreach (var (alarm, _) in _alarms.ActiveAlarms)
            {
                if (!ActiveItems.Contains(alarm.Item))
                {
                    ActiveItems.Add(alarm.Item);
                }
            }
        }

        SortedItems.Clear();
        SortedItems.InsertRange(0, ActiveItems);
        ActiveItemsRevision++;
        _sortDirty = true;
    }

    public IList<IGatherable> GetList()
    {
        if (!GatherBuddy.Config.SortGatherWindowByUptime)
        {
            return ActiveItems;
        }

        if (_sortDirty)
        {
            SortedItems.StableSort((lhs, rhs)
                => GatherBuddy.UptimeManager.BestLocation(lhs).Interval.Compare(GatherBuddy.UptimeManager.BestLocation(rhs).Interval));
        }

        return SortedItems;
    }

    public void Save()
        => SaveFile.Save(() => JToken.FromObject(Presets.ConvertAll(p => new GatherWindowPreset.Config(p))));

    public static GatherWindowManager Load(AlarmManager alarms)
    {
        var ret = new GatherWindowManager(alarms);
        var data = SaveFile.Load(static (token, _) => token.ToObject<GatherWindowPreset.Config[]>() ?? throw new InvalidDataException("The file is empty."),
            "Gather window presets");
        if (data == null)
        {
            ret.Save();
            return ret;
        }

        try
        {
            ret.Presets.Capacity = data.Length;
            var change = false;
            foreach (var cfg in data)
            {
                change |= GatherWindowPreset.FromConfig(cfg, out var preset);
                ret.Presets.Add(preset);
            }

            if (change)
            {
                Dalamud.Notifications.AddNotification(new Notification()
                {
                    Title = "GatherBuddy Error",
                    Content =
                        "Failed to load some gather window presets. See the plugin log for more details. The file is not rewritten automatically. If this keeps happening, change any preset by hand to force a save.",
                    MinimizedText = "Failed to load gather window presets.",
                    Type = NotificationType.Error,
                });
            }
        }
        catch (Exception e)
        {
            GatherBuddy.Log.Error($"Error deserializing gather window data:\n{e}");
        }

        ret.SetActiveItems();
        return ret;
    }
}
