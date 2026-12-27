using GatherBuddy.Localization;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Reflection;

namespace GatherBuddy.Config.Settings;

public abstract class ConfigSetting
{
    private static readonly NullabilityInfoContext Nullability = new();

    private protected ConfigSetting(ConfigNodeInfo node, MemberInfo member, Type valueType)
    {
        Node = node;
        Member = member;
        Key = member.Name;
        ValueType = valueType;
        Path = $"{node.Key}.{Key}";
        Display = member.GetCustomAttribute<SettingAttribute>();
        Range = member.GetCustomAttribute<SettingRangeAttribute>();
        DependsOnKey = member.GetCustomAttribute<DependsOnAttribute>()?.Setting;
        Plugins = [.. member.GetCustomAttributes<RequiresPluginAttribute>()];
        AnyPlugin = member.IsDefined(typeof(AnyPluginAttribute));
        FormerKeys = member.GetCustomAttribute<FormerKeysAttribute>()?.Keys ?? [];
        AllowsNull = ComputeAllowsNull(member, valueType);
    }

    public ConfigNodeInfo Node { get; }
    public MemberInfo Member { get; }
    public string Key { get; }
    public string Path { get; }
    public Type ValueType { get; }
    public SettingAttribute? Display { get; }
    public SettingRangeAttribute? Range { get; }
    public string? DependsOnKey { get; }
    public ConfigSetting? DependsOn { get; internal set; }
    public IReadOnlyList<RequiresPluginAttribute> Plugins { get; }
    public bool AnyPlugin { get; }
    public IReadOnlyList<string> FormerKeys { get; }
    public bool AllowsNull { get; }
    public JToken DefaultToken { get; internal set; } = JValue.CreateNull();

    public string Label
        => Display == null ? Key : Loc.T(Display.Label);

    public string Description
        => Display == null ? string.Empty : Loc.T(Display.Description);

    public abstract object? GetBoxed(Configuration root);
    public abstract void SetBoxed(Configuration root, object? value);

    public object? CreateDefault()
        => ConfigJson.ToValue(DefaultToken, ValueType);

    public string DefaultText
        => field ??= ConfigJson.Format(CreateDefault());

    public string RowLabel
    {
        get
        {
            SyncLocalization();
            return _rowLabel ??= $"{Label}##{Path}";
        }
    }

    public string ResetId
        => field ??= $"##reset_{Path}";

    public string OverrideId
        => field ??= $"##override_{Path}";

    public string FieldId
        => field ??= $"##field_{Path}";

    public string ResetTooltip
    {
        get
        {
            SyncLocalization();
            return _resetTooltip ??= Loc.F("Changed from the default. Click to reset it to {0}.", DefaultText);
        }
    }

    public abstract bool IsDefaultIn(Configuration root);

    public string DisabledDescription
    {
        get
        {
            SyncLocalization();
            return _disabledDescription ??= DependsOn == null ? Description
                : Description.Length == 0 ? Loc.F("Turn on '{0}' to change this.", DependsOn.Label)
                : $"{Description} {Loc.F("Turn on '{0}' to change this.", DependsOn.Label)}";
        }
    }

    private int _locVersion = -1;
    private string? _rowLabel;
    private string? _resetTooltip;
    private string? _disabledDescription;

    private void SyncLocalization()
    {
        if (_locVersion != Loc.Version)
        {
            _locVersion = Loc.Version;
            _rowLabel = null;
            _resetTooltip = null;
            _disabledDescription = null;
        }
    }

    public abstract bool IsDefaultValue(object? value);

    public override string ToString()
        => Path;

    internal static ConfigSetting Create(ConfigNodeInfo node, MemberInfo member, PropertyInfo? owner)
    {
        var valueType = member switch
        {
            PropertyInfo p => p.PropertyType,
            FieldInfo f => f.FieldType,
            _ => throw new InvalidOperationException($"Unsupported config member {member}."),
        };
        var type = typeof(ConfigSetting<>).MakeGenericType(valueType);
        return (ConfigSetting)Activator.CreateInstance(type, BindingFlags.NonPublic | BindingFlags.Instance, null, [node, member, owner], null)!;
    }

    private static bool ComputeAllowsNull(MemberInfo member, Type valueType)
    {
        if (valueType.IsValueType)
        {
            return Nullable.GetUnderlyingType(valueType) != null;
        }

        var info = member switch
        {
            PropertyInfo p => Nullability.Create(p),
            FieldInfo f => Nullability.Create(f),
            _ => null,
        };
        return info?.WriteState is NullabilityState.Nullable;
    }
}

public sealed class ConfigSetting<T> : ConfigSetting
{
    private readonly Func<Configuration, T> _getter;
    private readonly Action<Configuration, T> _setter;

    private ConfigSetting(ConfigNodeInfo node, MemberInfo member, PropertyInfo? owner)
        : base(node, member, typeof(T))
    {
        if (member is PropertyInfo property)
        {
            if (owner == null)
            {
                _getter = property.GetMethod!.CreateDelegate<Func<Configuration, T>>();
                _setter = property.SetMethod!.CreateDelegate<Action<Configuration, T>>();
            }
            else
            {
                var bind = typeof(ConfigSetting<T>).GetMethod(nameof(BindNested), BindingFlags.NonPublic | BindingFlags.Static)!.MakeGenericMethod(owner.PropertyType);
                (_getter, _setter) = ((Func<Configuration, T>, Action<Configuration, T>))bind.Invoke(null, [owner, property])!;
            }

            return;
        }

        var root = Expression.Parameter(typeof(Configuration), "root");
        var value = Expression.Parameter(typeof(T), "value");
        Expression target = owner == null ? root : Expression.Property(root, owner);
        var access = Expression.MakeMemberAccess(target, member);
        _getter = Expression.Lambda<Func<Configuration, T>>(access, root).Compile();
        _setter = Expression.Lambda<Action<Configuration, T>>(Expression.Assign(access, value), root, value).Compile();
    }

    private static (Func<Configuration, T>, Action<Configuration, T>) BindNested<TOwner>(PropertyInfo owner, PropertyInfo property) where TOwner : class
    {
        var getOwner = owner.GetMethod!.CreateDelegate<Func<Configuration, TOwner>>();
        var get = property.GetMethod!.CreateDelegate<Func<TOwner, T>>();
        var set = property.SetMethod!.CreateDelegate<Action<TOwner, T>>();
        return (root => get(getOwner(root)), (root, value) => set(getOwner(root), value));
    }

    public T Get(Configuration root)
        => _getter(root);

    public void Set(Configuration root, T value)
        => _setter(root, value);

    private static readonly bool SimpleType = typeof(T).IsPrimitive || typeof(T).IsEnum || typeof(T) == typeof(string)
     || typeof(T).IsValueType && typeof(IEquatable<T>).IsAssignableFrom(typeof(T))
     || Nullable.GetUnderlyingType(typeof(T)) is { IsPrimitive: true } or { IsEnum: true };

    private bool _hasDefault;
    private T? _default;

    public T DefaultValue
    {
        get
        {
            if (!_hasDefault)
            {
                _default = (T?)CreateDefault();
                _hasDefault = true;
            }

            return _default!;
        }
    }

    public override bool IsDefaultIn(Configuration root)
        => SimpleType
            ? EqualityComparer<T>.Default.Equals(_getter(root), DefaultValue)
            : JToken.DeepEquals(ConfigJson.ToToken(_getter(root)), DefaultToken);

    public override bool IsDefaultValue(object? value)
        => SimpleType
            ? EqualityComparer<T>.Default.Equals((T?)value, DefaultValue)
            : JToken.DeepEquals(ConfigJson.ToToken(value), DefaultToken);

    public override object? GetBoxed(Configuration root)
        => _getter(root);

    public override void SetBoxed(Configuration root, object? value)
        => _setter(root, (T)value!);
}
