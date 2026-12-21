using Dalamud.Interface.ImGuiNotification;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.UI;
using GatherBuddy.Classes;
using GatherBuddy.Config.Settings;
using GatherBuddy.Interfaces;
using GatherBuddy.Time;
using GatherBuddy.Utility;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.IO;
using Functions = GatherBuddy.Plugin.Functions;

namespace GatherBuddy.Alarms;

public partial class AlarmManager : IDisposable
{
    private const string FileName = "alarms.json";

    private static readonly ConfigSiblingFile SaveFile = new(FileName, 1);

    public List<AlarmGroup> Alarms { get; init; } = [];
    internal List<(Alarm, TimeStamp)> ActiveAlarms { get; init; } = [];
    public (Alarm, ILocation, TimeInterval)? LastItemAlarm { get; private set; }
    public (Alarm, ILocation, TimeInterval)? LastFishAlarm { get; private set; }

    internal bool Dirty = true;

    public event Action? ActiveAlarmsChanged;

    private void SortActiveAlarms()
    {
        if (!Dirty)
        {
            return;
        }

        ActiveAlarms.StableSort((a, b) => a.Item2.CompareTo(b.Item2));
        Dirty = false;
    }

    private bool _running;
    private bool _weatherHooked;
    private bool _hourHooked;

    public static void SetWeatherAlarm(Sounds sound)
        => GatherBuddy.ConfigStore.Set(ConfigSchema.Get(() => GatherBuddy.Config.WeatherAlarm), sound);

    public static void SetHourAlarm(Sounds sound)
        => GatherBuddy.ConfigStore.Set(ConfigSchema.Get(() => GatherBuddy.Config.HourAlarm), sound);

    public void ApplySoundAlarms()
    {
        var weather = GatherBuddy.Config.WeatherAlarm != Sounds.None;
        if (weather != _weatherHooked)
        {
            _weatherHooked = weather;
            if (weather)
            {
                GatherBuddy.Time.WeatherChanged += TriggerWeatherAlarm;
            }
            else
            {
                GatherBuddy.Time.WeatherChanged -= TriggerWeatherAlarm;
            }
        }

        var hour = GatherBuddy.Config.HourAlarm != Sounds.None;
        if (hour != _hourHooked)
        {
            _hourHooked = hour;
            if (hour)
            {
                GatherBuddy.Time.HourChanged += TriggerHourAlarm;
            }
            else
            {
                GatherBuddy.Time.HourChanged -= TriggerHourAlarm;
            }
        }
    }

    private static void TriggerWeatherAlarm()
        => UIGlobals.PlayChatSoundEffect((uint)GatherBuddy.Config.WeatherAlarm.ToIdx());

    private static void TriggerHourAlarm()
        => UIGlobals.PlayChatSoundEffect((uint)GatherBuddy.Config.HourAlarm.ToIdx());

    public static void PreviewAlarm(Sounds id)
        => UIGlobals.PlayChatSoundEffect((uint)id.ToIdx());


    public void AddActiveAlarm(Alarm alarm, bool trigger = true)
    {
        var idx = ActiveAlarms.FindIndex(a => ReferenceEquals(a.Item1, alarm));
        if (idx >= 0)
        {
            return;
        }

        var (_, uptime) = GetUptime(alarm);
        var start = uptime.Start.AddSeconds(-alarm.SecondOffset);
        ActiveAlarms.Add((alarm, start));
        Dirty = true;
        if (trigger)
        {
            ActiveAlarmsChanged?.Invoke();
        }
    }

    public void RemoveActiveAlarm(Alarm alarm)
    {
        if (ReferenceEquals(alarm, LastFishAlarm?.Item1))
        {
            LastFishAlarm = null;
        }

        if (ReferenceEquals(alarm, LastItemAlarm?.Item1))
        {
            LastItemAlarm = null;
        }

        var idx = ActiveAlarms.FindIndex(a => ReferenceEquals(a.Item1, alarm));
        if (idx < 0)
        {
            return;
        }

        ActiveAlarms.RemoveAt(idx);
        ActiveAlarmsChanged?.Invoke();
    }

    public AlarmManager()
        => ApplySoundAlarms();

    public void Enable()
    {
        GatherBuddy.ConfigStore.Set(ConfigSchema.Get(() => GatherBuddy.Config.AlarmsEnabled), true);
        ApplyEnabled();
    }

    internal void ForceEnable()
        => ApplyEnabled(true);

    public void Disable()
    {
        GatherBuddy.ConfigStore.Set(ConfigSchema.Get(() => GatherBuddy.Config.AlarmsEnabled), false);
        ApplyEnabled();
    }

    public void ApplyEnabled(bool startup = false)
    {
        var enabled = GatherBuddy.Config.AlarmsEnabled;
        if (enabled == _running)
        {
            return;
        }

        _running = enabled;
        if (enabled)
        {
            SetActiveAlarms();
            Dalamud.Framework.Update += OnUpdate;
            if (!startup)
            {
                Dalamud.ClientState.Login += OnLogin;
            }

            return;
        }

        Dalamud.Framework.Update -= OnUpdate;
        Dalamud.ClientState.Login -= OnLogin;
        SetActiveAlarms();
        LastItemAlarm = null;
        LastFishAlarm = null;
    }

    public void SetDirty()
        => Dirty = true;

    public void Dispose()
    {
        if (_running)
        {
            _running = false;
            Dalamud.Framework.Update -= OnUpdate;
            Dalamud.ClientState.Login -= OnLogin;
        }

        if (_weatherHooked)
        {
            _weatherHooked = false;
            GatherBuddy.Time.WeatherChanged -= TriggerWeatherAlarm;
        }

        if (_hourHooked)
        {
            _hourHooked = false;
            GatherBuddy.Time.HourChanged -= TriggerHourAlarm;
        }

        GC.SuppressFinalize(this);
    }

    private void SetActiveAlarms()
    {
        ActiveAlarms.Clear();
        if (!GatherBuddy.Config.AlarmsEnabled)
        {
            ActiveAlarmsChanged?.Invoke();
            return;
        }

        foreach (var group in Alarms)
        {
            if (!group.Enabled)
            {
                continue;
            }

            foreach (var alarm in group.Alarms)
            {
                if (alarm.Enabled)
                {
                    AddActiveAlarm(alarm);
                }
            }
        }

        ActiveAlarmsChanged?.Invoke();
    }

    private void OnLogin()
        => SetActiveAlarms();

    public static (ILocation, TimeInterval) GetUptime(Alarm alarm)
    {
        if (alarm.PreferLocation == null)
        {
            return GatherBuddy.UptimeManager.BestLocation(alarm.Item);
        }

        return alarm.PreferLocation switch
        {
            GatheringNode node => (node, node.Times.NextUptime(GatherBuddy.Time.ServerTime)),
            FishingSpot spot when alarm.Item is Fish fish => (spot,
                Plugin.UptimeManager.NextUptime(fish, spot.Territory, GatherBuddy.Time.ServerTime)),
            _ => (alarm.PreferLocation, TimeInterval.Never),
        };
    }

    public static (ILocation?, TimeInterval) GetUptime(Alarm alarm, TimeStamp now)
    {
        if (alarm.PreferLocation == null)
        {
            return GatherBuddy.UptimeManager.NextUptime(alarm.Item, now);
        }

        return alarm.PreferLocation switch
        {
            GatheringNode node => (node, node.Times.NextUptime(now)),
            FishingSpot spot when alarm.Item is Fish fish => (spot, Plugin.UptimeManager.NextUptime(fish, spot.Territory, now)),
            _ => (alarm.PreferLocation, TimeInterval.Never),
        };
    }

    public unsafe void OnUpdate(IFramework _)
    {
        var st = GatherBuddy.Time.ServerTime;
        if (LastFishAlarm != null && LastFishAlarm.Value.Item3.End < st)
        {
            LastFishAlarm = null;
        }

        if (LastItemAlarm != null && LastItemAlarm.Value.Item3.End < st)
        {
            LastItemAlarm = null;
        }

        if (ActiveAlarms.Count == 0)
        {
            return;
        }

        if (Functions.BetweenAreas())
        {
            return;
        }

        if (GatherBuddy.Config.AlarmsOnlyWhenLoggedIn && !Dalamud.ClientState.IsLoggedIn)
        {
            return;
        }

        if (!GatherBuddy.Config.AlarmsInDuty && Functions.BoundByDuty())
        {
            return;
        }

        SortActiveAlarms();
        var (alarm, timeStamp) = ActiveAlarms[0];

        if (timeStamp >= st)
        {
            return;
        }

        var (location, uptime) = GetUptime(alarm);

        if (alarm.Item.Type == ObjectType.Fish)
        {
            LastFishAlarm = (alarm, location, uptime);
        }
        else if (alarm.Item.Type == ObjectType.Gatherable)
        {
            LastItemAlarm = (alarm, location, uptime);
        }

        if (alarm.SoundId > Sounds.Unknown)
        {
            UIGlobals.PlayChatSoundEffect((uint)alarm.SoundId.ToIdx());
        }

        // Some lax rounding for display.
        var newUptime = uptime;
        uptime = uptime.Extend(500);
        alarm.SendMessage(location, uptime);

        var newStart = TimeStamp.MinValue;
        while (newStart <= st)
        {
            (var _, newUptime) = GetUptime(alarm, newUptime.End + 1);
            newStart = newUptime.Start.AddSeconds(-alarm.SecondOffset);
        }

        ActiveAlarms[0] = (alarm, newStart);
        Dirty = true;
    }

    public void Save()
        => SaveFile.Save(() => JToken.FromObject(Alarms.ConvertAll(a => new AlarmGroup.Config(a))));

    public static AlarmManager Load()
    {
        var manager = new AlarmManager();
        var data = SaveFile.Load(static (token, _) => token.ToObject<AlarmGroup.Config[]>() ?? throw new InvalidDataException("The file is empty."), "Alarms");
        if (data == null)
        {
            manager.Save();
            return manager;
        }

        try
        {
            var changes = false;
            foreach (var alarmGroup in data)
            {
                var group = new AlarmGroup()
                {
                    Name = alarmGroup.Name,
                    Description = alarmGroup.Description,
                    Enabled = alarmGroup.Enabled,
                };
                foreach (var item in alarmGroup.Alarms)
                {
                    if (!Alarm.FromConfig(item, out var alarm))
                    {
                        GatherBuddy.Log.Error($"Could not add alarm to {group.Name}.");
                        changes = true;
                        continue;
                    }

                    group.Alarms.Add(alarm!);
                }

                manager.Alarms.Add(group);
            }

            if (changes)
            {
                Dalamud.Notifications.AddNotification(new Notification()
                {
                    Title = "GatherBuddy Error",
                    Content =
                        "Failed to load some Alarm groups. See the plugin log for more details. The file is not rewritten automatically. If this keeps happening, change any alarm group by hand to force a save.",
                    MinimizedText = "Failed to load Alarm groups.",
                    Type = NotificationType.Error,
                });
            }
        }
        catch (Exception e)
        {
            GatherBuddy.Log.Error($"Error loading alarms:\n{e}");
        }

        return manager;
    }
}
