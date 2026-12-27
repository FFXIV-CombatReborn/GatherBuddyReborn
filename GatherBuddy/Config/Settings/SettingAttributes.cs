using System;

namespace GatherBuddy.Config.Settings;

[AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
public sealed class ConfigNodeAttribute(string key) : Attribute
{
    public string Key { get; } = key;
    public int Version { get; init; } = 1;
    public string[] Retired { get; init; } = [];
}

[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field)]
public sealed class NodeAttribute(string key) : Attribute
{
    public string Key { get; } = key;
}

[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field)]
public sealed class SettingAttribute(string label, string description) : Attribute
{
    public string Label { get; } = label;
    public string Description { get; } = description;
    public string? Keywords { get; init; }
    public bool EmptyMeansDefault { get; init; }
    public bool AllowTransparency { get; init; }
}

[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field)]
public sealed class SettingRangeAttribute(double min, double max) : Attribute
{
    public double Min { get; } = min;
    public double Max { get; } = max;
    public double Step { get; init; }
    public string? Unit { get; init; }
    public string? Format { get; init; }
}

[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field)]
public sealed class DependsOnAttribute(string setting) : Attribute
{
    public string Setting { get; } = setting;
}

[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field, AllowMultiple = true)]
public sealed class RequiresPluginAttribute(string internalName, string displayName) : Attribute
{
    public string InternalName { get; } = internalName;
    public string DisplayName { get; } = displayName;
}

[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field)]
public sealed class AnyPluginAttribute : Attribute;

[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field)]
public sealed class FormerKeysAttribute(params string[] keys) : Attribute
{
    public string[] Keys { get; } = keys;
}

[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field)]
public sealed class NotSettingAttribute : Attribute;
