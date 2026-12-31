using System;
using System.Collections.Generic;

namespace SimWorldHost.UI
{
    /// <summary>
    /// The creed line on the Diplomacy screen, kept off the panel MonoBehaviour so it tests without a scene.
    /// It read "Our creed: Name. Memes: A, B. Precepts: C, D.", and "memes" and "precepts" are another game's words
    /// (DougPC's check flagged the line on Dec 11; nothing on screen may come from RimWorld). A creed holds tenets,
    /// what its people believe, and keeps customs, how they live by it. The line now names the tenets, and the
    /// customs go to its hover (text cleanup), leaving out any custom that only repeats a tenet's name.
    /// </summary>
    public static class CreedTerms
    {
        public static string NoneFormed => Strings.Get("creed.none");

        /// <summary>"Our creed: the Hearthway. Tenets: communal, ancestor reverence." or <see cref="NoneFormed"/>
        /// with no name.</summary>
        public static string Line(string name, IReadOnlyList<string> tenets)
        {
            if (string.IsNullOrWhiteSpace(name)) return NoneFormed;
            return tenets != null && tenets.Count > 0
                ? Strings.Format("creed.lineTenets", name.Trim(), Strings.List(tenets))
                : Strings.Format("creed.line", name.Trim());
        }

        /// <summary>"Customs: kindness celebrated, modesty required." for the line's hover, without any custom
        /// whose words are already a tenet ("elders lead" in both); null with none left.</summary>
        public static string Tip(IReadOnlyList<string> tenets, IReadOnlyList<string> customs)
        {
            if (customs == null || customs.Count == 0) return null;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (tenets != null) foreach (string t in tenets) if (t != null) seen.Add(t.Trim());
            var kept = new List<string>();
            foreach (string c in customs)
            {
                if (string.IsNullOrWhiteSpace(c) || seen.Contains(c.Trim())) continue;
                seen.Add(c.Trim());
                kept.Add(c.Trim());
            }
            return kept.Count == 0 ? null : Strings.Format("creed.customs", Strings.List(kept));
        }
    }
}
