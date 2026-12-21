using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;

namespace GatherBuddy.Config.Settings;

public static class ConfigMigrations
{
    private static readonly Dictionary<string, Func<JObject, JObject>[]> Steps = new(StringComparer.Ordinal);

    public static IReadOnlyList<Func<JObject, JObject>> For(string node)
        => Steps.GetValueOrDefault(node) ?? [];
}
