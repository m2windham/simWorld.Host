using System;
using System.Collections.Generic;

namespace SimWorldHost.UI
{
    /// <summary>
    /// The Build list's headings, from the core's categories (backlog 11): one heading per category, in the core's
    /// order, each with its options in the order given. Pure, so it is tested outside the editor.
    /// </summary>
    public static class BuildHeadings
    {
        /// <summary>The heading a category label reads as: its first letter raised ("storage" reads "Storage").</summary>
        public static string HeadingOf(string label)
        {
            if (string.IsNullOrEmpty(label)) return "Other";
            return char.ToUpperInvariant(label[0]) + label.Substring(1);
        }

        /// <summary><paramref name="items"/> under their headings: by <paramref name="order"/>, then by first
        /// appearance for two categories of one order; a category's items keep their order in
        /// <paramref name="items"/>. <paramref name="key"/> tells categories apart, <paramref name="label"/> names them.</summary>
        public static List<(string group, List<T> options)> Group<T>(
            IReadOnlyList<T> items, Func<T, int> order, Func<T, string> key, Func<T, string> label)
        {
            var byKey = new Dictionary<string, (int order, int first, string heading, List<T> list)>();
            for (int i = 0; i < items.Count; i++)
            {
                T item = items[i];
                string k = key(item) ?? string.Empty;
                if (!byKey.TryGetValue(k, out var entry))
                {
                    entry = (order(item), i, HeadingOf(label(item)), new List<T>());
                    byKey[k] = entry;
                }
                entry.list.Add(item);
            }
            var sorted = new List<(int order, int first, string heading, List<T> list)>(byKey.Values);
            sorted.Sort((a, b) => a.order != b.order ? a.order.CompareTo(b.order) : a.first.CompareTo(b.first));
            var groups = new List<(string, List<T>)>(sorted.Count);
            foreach (var g in sorted) groups.Add((g.heading, g.list));
            return groups;
        }
    }
}
