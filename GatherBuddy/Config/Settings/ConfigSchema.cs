using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Reflection;

namespace GatherBuddy.Config.Settings;

public sealed class ConfigNodeInfo
{
    private readonly Dictionary<string, ConfigSetting> _byKey = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ConfigSetting> _byFormerKey = new(StringComparer.Ordinal);
    private readonly List<ConfigSetting> _settings = [];

    internal ConfigNodeInfo(string key, int version, IEnumerable<string> retired, Func<Configuration, object> owner)
    {
        Key = key;
        Version = version;
        Retired = new HashSet<string>(retired, StringComparer.Ordinal);
        Owner = owner;
    }

    public string Key { get; }
    public int Version { get; }
    public IReadOnlySet<string> Retired { get; }
    public Func<Configuration, object> Owner { get; }

    public IReadOnlyList<ConfigSetting> Settings
        => _settings;

    public IReadOnlyList<Func<JObject, JObject>> Migrations { get; internal set; } = [];

    public ConfigSetting? Find(string key)
        => _byKey.GetValueOrDefault(key);

    public ConfigSetting? FindFormer(string key)
        => _byFormerKey.GetValueOrDefault(key);

    internal void Add(ConfigSetting setting)
    {
        if (Retired.Contains(setting.Key))
        {
            throw new InvalidOperationException($"Config setting {setting.Path} reuses a retired key.");
        }

        if (!_byKey.TryAdd(setting.Key, setting))
        {
            throw new InvalidOperationException($"Config setting {setting.Path} is defined twice.");
        }

        foreach (var former in setting.FormerKeys)
        {
            if (Retired.Contains(former) || !_byFormerKey.TryAdd(former, setting))
            {
                throw new InvalidOperationException($"Former key {Key}.{former} of {setting.Path} is retired or used twice.");
            }
        }

        _settings.Add(setting);
    }

    internal void Seal()
    {
        _settings.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));
        foreach (var former in _byFormerKey.Keys)
        {
            if (_byKey.ContainsKey(former))
            {
                throw new InvalidOperationException($"Former key {Key}.{former} is also a current key.");
            }
        }
    }
}

public static class ConfigSchema
{
    private static readonly Dictionary<string, ConfigNodeInfo> NodesByKey = new(StringComparer.Ordinal);
    private static readonly Dictionary<(Type, string), ConfigSetting> ByMember = [];
    private static readonly Dictionary<string, ConfigSetting> ByPath = new(StringComparer.OrdinalIgnoreCase);
    private static readonly List<ConfigNodeInfo> NodeList = [];

    public static IReadOnlyList<ConfigNodeInfo> Nodes
        => NodeList;

    public static bool IsBuilt
        => NodeList.Count > 0;

    public static ConfigNodeInfo? FindNode(string key)
        => NodesByKey.GetValueOrDefault(key);

    public static ConfigSetting? FindPath(string? path)
    {
        if (path == null)
        {
            return null;
        }

        if (ByPath.TryGetValue(path, out var found))
        {
            return found;
        }

        var dot = path.LastIndexOf('.');
        if (dot <= 0)
        {
            return null;
        }

        var node = NodeList.Find(n => n.Key.Equals(path[..dot], StringComparison.OrdinalIgnoreCase));
        if (node == null)
        {
            return null;
        }

        var key = path[(dot + 1)..];
        foreach (var setting in node.Settings)
        {
            foreach (var former in setting.FormerKeys)
            {
                if (former.Equals(key, StringComparison.OrdinalIgnoreCase))
                {
                    return setting;
                }
            }
        }

        return null;
    }

    public static ConfigSetting<T> Get<T>(Expression<Func<T>> member)
    {
        if (member.Body is not MemberExpression { Member: var info })
        {
            throw new ArgumentException($"{member} does not select a config setting.");
        }

        if (info.DeclaringType is not { } declaring || !ByMember.TryGetValue((declaring, info.Name), out var setting))
        {
            throw new ArgumentException($"{info.DeclaringType?.Name}.{info.Name} is not a config setting.");
        }

        return setting as ConfigSetting<T> ?? throw new ArgumentException($"{setting.Path} is a {setting.ValueType.Name}, not a {typeof(T).Name}.");
    }

    public static IEnumerable<ConfigSetting> AllSettings
    {
        get
        {
            foreach (var node in NodeList)
            {
                foreach (var setting in node.Settings)
                {
                    yield return setting;
                }
            }
        }
    }

    public static void Build()
    {
        if (IsBuilt)
        {
            return;
        }

        var rootType = typeof(Configuration);
        foreach (var attribute in rootType.GetCustomAttributes<ConfigNodeAttribute>())
        {
            AddNode(new ConfigNodeInfo(attribute.Key, attribute.Version, attribute.Retired, static root => root));
        }

        var unassigned = new List<string>();
        foreach (var member in SettingMembers(rootType))
        {
            var memberType = MemberType(member);
            if (memberType.GetCustomAttribute<ConfigNodeAttribute>() is { } nested)
            {
                if (member is not PropertyInfo ownerProperty)
                {
                    throw new InvalidOperationException($"Config node {nested.Key} must be held by a property.");
                }

                var getter = (Func<Configuration, object>)ownerProperty.GetMethod!.CreateDelegate(typeof(Func<,>).MakeGenericType(typeof(Configuration), memberType));
                var node = new ConfigNodeInfo(nested.Key, nested.Version, nested.Retired, getter);
                AddNode(node);
                foreach (var inner in SettingMembers(memberType))
                {
                    AddSetting(node, inner, ownerProperty);
                }

                continue;
            }

            if (member.GetCustomAttribute<NodeAttribute>() is not { } assigned)
            {
                unassigned.Add(member.Name);
                continue;
            }

            if (!NodesByKey.TryGetValue(assigned.Key, out var rootNode))
            {
                throw new InvalidOperationException($"Config member {member.Name} names the unknown node '{assigned.Key}'.");
            }

            AddSetting(rootNode, member, null);
        }

        if (unassigned.Count > 0)
        {
            throw new InvalidOperationException($"Config members without a node: {string.Join(", ", unassigned)}.");
        }

        foreach (var node in NodeList)
        {
            node.Seal();
            node.Migrations = ConfigMigrations.For(node.Key);
            if (node.Migrations.Count != node.Version - 1)
            {
                throw new InvalidOperationException($"Config node {node.Key} is version {node.Version} but has {node.Migrations.Count} migration steps.");
            }

            foreach (var setting in node.Settings)
            {
                if (setting.DependsOnKey == null)
                {
                    continue;
                }

                var dependency = node.Find(setting.DependsOnKey);
                if (dependency is not { ValueType: var type } || type != typeof(bool))
                {
                    throw new InvalidOperationException($"{setting.Path} depends on {node.Key}.{setting.DependsOnKey}, which is not a switch in the same node.");
                }

                setting.DependsOn = dependency;
            }
        }

        NodeList.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));
        var defaults = new Configuration();
        defaults.Normalize();
        foreach (var setting in ByMember.Values)
        {
            setting.DefaultToken = ConfigJson.ToToken(setting.GetBoxed(defaults));
        }
    }

    private static void AddNode(ConfigNodeInfo node)
    {
        if (!NodesByKey.TryAdd(node.Key, node))
        {
            throw new InvalidOperationException($"Config node {node.Key} is defined twice.");
        }

        if (node.Key != node.Key.ToLowerInvariant() || node.Key.Contains(' '))
        {
            throw new InvalidOperationException($"Config node key '{node.Key}' must be lowercase.");
        }

        NodeList.Add(node);
    }

    private static void AddSetting(ConfigNodeInfo node, MemberInfo member, PropertyInfo? owner)
    {
        var setting = ConfigSetting.Create(node, member, owner);
        node.Add(setting);
        ByMember.Add((member.DeclaringType!, member.Name), setting);
        ByPath.Add(setting.Path, setting);
    }

    private static Type MemberType(MemberInfo member)
        => member switch
        {
            PropertyInfo p => p.PropertyType,
            FieldInfo f => f.FieldType,
            _ => throw new InvalidOperationException(),
        };

    private static IEnumerable<MemberInfo> SettingMembers(Type type)
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly;
        for (var current = type; current != null && current != typeof(object); current = current.BaseType)
        {
            foreach (var property in current.GetProperties(flags))
            {
                if (property.GetIndexParameters().Length == 0 && property is { CanRead: true, CanWrite: true, SetMethod.IsPublic: true }
                 && !Excluded(property))
                {
                    yield return property;
                }
            }

            foreach (var field in current.GetFields(flags))
            {
                if (!field.IsInitOnly && !field.IsLiteral && !Excluded(field))
                {
                    yield return field;
                }
            }
        }
    }

    private static bool Excluded(MemberInfo member)
        => member.IsDefined(typeof(JsonIgnoreAttribute)) || member.IsDefined(typeof(NotSettingAttribute));
}
