using GatherBuddy.GatherGroup;
using GatherBuddy.GatherHelper;
using GatherBuddy.Plugin;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace GatherBuddy.Alarms;

public class AlarmGroup
{
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;

    public List<Alarm> Alarms { get; set; } = [];

    public bool Enabled { get; set; }

    public AlarmGroup()
    { }

    public AlarmGroup Clone()
        => new()
        {
            Name = Name,
            Description = Description,
            Alarms = Alarms.ConvertAll(a => a.Clone()),
            Enabled = false,
        };

    public AlarmGroup(TimedGroup group)
    {
        Name = group.Name;
        Description = group.Description;
        Alarms = [with(group.Nodes.Count)];
        foreach (var node in group.Nodes)
        {
            if (node.Item.InternalLocationId <= 0
             || Alarms.Exists(a => a.Item.ItemId == node.Item.ItemId && a.PreferLocation == node.PreferLocation))
            {
                continue;
            }

            Alarms.Add(new Alarm(node.Item)
            {
                Enabled = true,
                Name = node.Annotation,
                PreferLocation = node.PreferLocation,
                PrintMessage = true,
            });
        }
    }

    public AlarmGroup(GatherWindowPreset preset)
    {
        Name = preset.Name;
        Description = preset.Description;
        Alarms = [];
        foreach (var i in preset.Items)
        {
            if (i.InternalLocationId > 0)
            {
                Alarms.Add(new Alarm(i)
                {
                    Enabled = true,
                    Name = string.Empty,
                    PrintMessage = true,
                });
            }
        }
    }

    internal struct Config
    {
        public const byte CurrentVersion = 1;
        public string Name { get; set; }
        public string Description { get; set; }
        public IEnumerable<Alarm.Config> Alarms { get; set; }
        public bool Enabled { get; set; }

        public Config(AlarmGroup group)
        {
            Name = group.Name;
            Description = group.Description;
            Enabled = group.Enabled;
            Alarms = group.Alarms.ConvertAll(a => new Alarm.Config(a));
        }

        internal string ToBase64()
        {
            var json = JsonConvert.SerializeObject(this);
            byte[] bytes = [CurrentVersion, .. Encoding.UTF8.GetBytes(json)];
            return Functions.CompressedBase64(bytes);
        }

        [SuppressMessage("ReSharper", "ConditionIsAlwaysTrueOrFalse")]
        internal static bool FromBase64(string data, out Config cfg)
        {
            cfg = default;
            try
            {
                var bytes = Functions.DecompressedBase64(data);
                if (bytes.Length == 0 || bytes[0] != CurrentVersion)
                {
                    return false;
                }

                var json = Encoding.UTF8.GetString(bytes.AsSpan()[1..]);
                cfg = JsonConvert.DeserializeObject<Config>(json);
                if (cfg.Alarms == null || cfg.Name == null || cfg.Description == null)
                {
                    return false;
                }

                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}
