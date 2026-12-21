using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Globalization;

namespace GatherBuddy.Config.Settings;

public static class ConfigJson
{
    public static readonly JsonSerializerSettings Settings = new()
    {
        TypeNameHandling = TypeNameHandling.Auto,
        TypeNameAssemblyFormatHandling = TypeNameAssemblyFormatHandling.Simple,
        ObjectCreationHandling = ObjectCreationHandling.Replace,
        NullValueHandling = NullValueHandling.Include,
        Culture = CultureInfo.InvariantCulture,
    };

    public static readonly JsonSerializer Serializer = JsonSerializer.Create(Settings);

    public static JToken ToToken(object? value)
        => value == null ? JValue.CreateNull() : JToken.FromObject(value, Serializer);

    public static object? ToValue(JToken token, Type type)
        => token.Type == JTokenType.Null ? null : token.ToObject(type, Serializer);

    public static string Write(JToken token, bool indented)
        => token.ToString(indented ? Formatting.Indented : Formatting.None);

    public static JObject Sorted(JObject source)
    {
        var properties = new List<JProperty>(source.Properties());
        properties.Sort(static (a, b) => string.CompareOrdinal(a.Name, b.Name));
        var result = new JObject();
        foreach (var property in properties)
        {
            result.Add(property.Name, property.Value.DeepClone());
        }

        return result;
    }

    public static string Format(object? value)
        => value switch
        {
            null => "null",
            bool b => b ? "true" : "false",
            string s => s,
            Enum e => e.ToString(),
            IFormattable f when value.GetType().IsPrimitive => f.ToString(null, CultureInfo.InvariantCulture),
            _ => Write(ToToken(value), false),
        };

    public static bool TryParse(ConfigSetting setting, string text, out object? value, out string error)
    {
        value = null;
        error = string.Empty;
        var type = Nullable.GetUnderlyingType(setting.ValueType) ?? setting.ValueType;
        var trimmed = text.Trim();
        try
        {
            if (setting.AllowsNull && trimmed.Equals("null", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (type == typeof(bool))
            {
                switch (trimmed.ToLowerInvariant())
                {
                    case "true" or "on" or "1" or "yes":
                    value = true;
                    return true;
                    case "false" or "off" or "0" or "no":
                    value = false;
                    return true;
                    default:
                    error = $"'{text}' is not true, false, on or off.";
                    return false;
                }
            }

            if (type == typeof(string))
            {
                value = text;
                return true;
            }

            if (type.IsEnum)
            {
                if (Enum.TryParse(type, trimmed, true, out var parsed))
                {
                    value = parsed;
                    return true;
                }

                error = $"'{text}' is not one of: {string.Join(", ", Enum.GetNames(type))}.";
                return false;
            }

            if (type.IsPrimitive || type == typeof(decimal))
            {
                value = Convert.ChangeType(trimmed, type, CultureInfo.InvariantCulture);
                return true;
            }

            value = ToValue(JToken.Parse(trimmed), setting.ValueType);
            return true;
        }
        catch (Exception e)
        {
            error = $"'{text}' can't be read as {type.Name}: {e.Message}";
            return false;
        }
    }
}
