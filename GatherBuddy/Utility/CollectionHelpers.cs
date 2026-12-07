using System;
using System.Collections.Generic;

namespace GatherBuddy.Utilities;

public static class CollectionHelpers
{
    public static List<(TKey Key, List<T> Items)> GroupInOrder<T, TKey>(this IEnumerable<T> source, Func<T, TKey> keySelector)
        where TKey : notnull
    {
        var groups = new List<(TKey Key, List<T> Items)>();
        var indices = new Dictionary<TKey, int>();
        foreach (var item in source)
        {
            var key = keySelector(item);
            if (!indices.TryGetValue(key, out var index))
            {
                index = groups.Count;
                indices.Add(key, index);
                groups.Add((key, []));
            }

            groups[index].Items.Add(item);
        }

        return groups;
    }
}
