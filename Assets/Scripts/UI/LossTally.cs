using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using SimWorld.God.View;
using SimWorld.Pawns;

namespace SimWorldHost.UI
{
    /// <summary>
    /// The town's toll so far, as the Chronicle screen shows it above its entries (<see cref="LossSummary"/>, the
    /// core's own ledgers): "Lost so far: 12 people (5 to wounds, 4 to hunger, 3 to cold or heat) · 7 buildings",
    /// with who and what took them on the hover ("Maddened beasts: 3 people", "Earthquake: 5 buildings").
    ///
    /// <para/>A parish's bill of mortality, the weekly count of the dead by cause that London kept from the
    /// plague years: the one place a reader sees what the town has paid and to what, instead of piecing it
    /// together from single letters. Engagement studies, feedback: deaths should be legible, and the sim already
    /// knows the causes. Pure, so the words can be tested without a scene.
    /// </summary>
    public static class LossTally
    {
        public const string Head = "Lost so far: ";

        /// <summary>The line for <paramref name="losses"/>; null when nothing has been lost (or no summary).</summary>
        public static string Line(LossSummary losses)
        {
            if (losses == null) return null;
            var causes = new List<KeyValuePair<DeathCause, int>>();
            foreach (DeathCauseLine c in losses.DeathsByCause) causes.Add(new KeyValuePair<DeathCause, int>(c.Cause, c.Count));
            return Line(losses.TotalDeaths, causes, losses.TotalStructuresDestroyed);
        }

        /// <summary>"Lost so far: 12 people (5 to wounds, 4 to hunger, 3 to cold or heat) · 7 buildings"; the
        /// causes most first, ties in the core's order; a part with nothing in it is left out; null for no loss.</summary>
        public static string Line(int deaths, IReadOnlyList<KeyValuePair<DeathCause, int>> causes, int buildings)
        {
            if (deaths <= 0 && buildings <= 0) return null;
            var b = new StringBuilder(Head, 128);
            if (deaths > 0)
            {
                b.Append(Count(deaths, "person", "people"));
                List<KeyValuePair<DeathCause, int>> ranked = Ranked(causes);
                if (ranked.Count > 0)
                {
                    b.Append(" (");
                    for (int i = 0; i < ranked.Count; i++)
                    {
                        if (i > 0) b.Append(", ");
                        b.Append(ranked[i].Value.ToString(CultureInfo.InvariantCulture)).Append(" to ").Append(CauseWords(ranked[i].Key));
                    }
                    b.Append(')');
                }
            }
            if (buildings > 0)
            {
                if (deaths > 0) b.Append("  ·  ");
                b.Append(Count(buildings, "building", "buildings"));
            }
            return b.ToString();
        }

        /// <summary>The hover: who and what took them, one source to a line, most first ("Maddened beasts: 3
        /// people"), then the buildings ("Earthquake: 5 buildings"). <paramref name="label"/> names a source's
        /// defName in content's words. Null when the core names no source.</summary>
        public static string Tip(LossSummary losses, Func<string, string> label)
        {
            if (losses == null) return null;
            var people = new List<KeyValuePair<string, int>>();
            foreach (DeathSourceLine s in losses.DeathsBySource) people.Add(new KeyValuePair<string, int>(s.Source, s.Count));
            var buildings = new List<KeyValuePair<string, int>>();
            foreach (StructureLossLine s in losses.StructuresDestroyedBySource) buildings.Add(new KeyValuePair<string, int>(s.Source, s.StructuresDestroyed));
            return Tip(people, buildings, label);
        }

        /// <summary>As <see cref="Tip(LossSummary, Func{string, string})"/>, from the counts themselves.</summary>
        public static string Tip(IReadOnlyList<KeyValuePair<string, int>> people, IReadOnlyList<KeyValuePair<string, int>> buildings,
            Func<string, string> label)
        {
            var b = new StringBuilder(128);
            AppendSources(b, people, "person", "people", label);
            AppendSources(b, buildings, "building", "buildings", label);
            return b.Length == 0 ? null : b.ToString();
        }

        /// <summary>A cause in the player's words: the core's enum names are for code, not for the screen.</summary>
        public static string CauseWords(DeathCause cause)
        {
            switch (cause)
            {
                case DeathCause.Age: return "old age";
                case DeathCause.Starvation: return "hunger";
                case DeathCause.Disease: return "sickness";
                case DeathCause.Injury: return "wounds";
                case DeathCause.Exposure: return "cold or heat";
                case DeathCause.Childbirth: return "childbirth";
                default: return "other causes";
            }
        }

        private static void AppendSources(StringBuilder b, IReadOnlyList<KeyValuePair<string, int>> sources, string one, string many,
            Func<string, string> label)
        {
            if (sources == null) return;
            var list = new List<KeyValuePair<string, int>>();
            foreach (KeyValuePair<string, int> s in sources) if (s.Value > 0 && !string.IsNullOrEmpty(s.Key)) list.Add(s);
            // Most first; equal counts keep the core's order (stable).
            list = StableByCountDescending(list);
            foreach (KeyValuePair<string, int> s in list)
            {
                if (b.Length > 0) b.Append('\n');
                string name = label != null ? label(s.Key) : s.Key;
                b.Append(QuestTerms.Sentence(string.IsNullOrEmpty(name) ? s.Key : name)).Append(": ").Append(Count(s.Value, one, many));
            }
        }

        private static List<KeyValuePair<DeathCause, int>> Ranked(IReadOnlyList<KeyValuePair<DeathCause, int>> causes)
        {
            var list = new List<KeyValuePair<DeathCause, int>>();
            if (causes != null) foreach (KeyValuePair<DeathCause, int> c in causes) if (c.Value > 0) list.Add(c);
            return StableByCountDescending(list);
        }

        private static List<KeyValuePair<TKey, int>> StableByCountDescending<TKey>(List<KeyValuePair<TKey, int>> list)
        {
            var indexed = new List<(KeyValuePair<TKey, int> item, int at)>(list.Count);
            for (int i = 0; i < list.Count; i++) indexed.Add((list[i], i));
            indexed.Sort((x, y) => x.item.Value != y.item.Value ? y.item.Value.CompareTo(x.item.Value) : x.at.CompareTo(y.at));
            var sorted = new List<KeyValuePair<TKey, int>>(list.Count);
            foreach (var e in indexed) sorted.Add(e.item);
            return sorted;
        }

        private static string Count(int n, string one, string many) =>
            n.ToString(CultureInfo.InvariantCulture) + " " + (n == 1 ? one : many);
    }
}
