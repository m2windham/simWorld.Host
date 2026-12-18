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

        /// <summary>
        /// As <see cref="Line(LossSummary)"/>, with the food the land was kept from yielding
        /// (<see cref="LossSummary.TotalNutritionDenied"/>: drought, blight, raiders) counted in days of the town's
        /// own eating (<paramref name="nutritionPerDay"/>, <see cref="SettlementSummary.NutritionPerDay"/>): "· food
        /// for 40 days". Famine read as noise in the engagement playtests; a harvest lost is told in what it would
        /// have fed, the way a chronicler counts a failed year in hungry months, not in bushels.
        /// </summary>
        public static string Line(LossSummary losses, float nutritionPerDay)
        {
            if (losses == null) return null;
            var causes = new List<KeyValuePair<DeathCause, int>>();
            foreach (DeathCauseLine c in losses.DeathsByCause) causes.Add(new KeyValuePair<DeathCause, int>(c.Cause, c.Count));
            return Line(losses.TotalDeaths, causes, losses.TotalStructuresDestroyed, FoodDays(losses.TotalNutritionDenied, nutritionPerDay));
        }

        /// <summary>Whole days of eating that <paramref name="nutrition"/> stands for at <paramref name="perDay"/>;
        /// 0 under one day or with nobody to feed, where a count of days means nothing.</summary>
        public static int FoodDays(float nutrition, float perDay)
        {
            if (perDay <= 0f || nutrition <= 0f) return 0;
            return (int)System.Math.Round(nutrition / perDay);
        }

        /// <summary>"Lost so far: 12 people (5 to wounds, 4 to hunger, 3 to cold or heat) · 7 buildings"; the
        /// causes most first, ties in the core's order; a part with nothing in it is left out; null for no loss.</summary>
        public static string Line(int deaths, IReadOnlyList<KeyValuePair<DeathCause, int>> causes, int buildings) =>
            Line(deaths, causes, buildings, 0);

        /// <summary>As <see cref="Line(int, IReadOnlyList{KeyValuePair{DeathCause, int}}, int)"/>, ending with "food
        /// for N days" when <paramref name="foodDays"/> is above 0.</summary>
        public static string Line(int deaths, IReadOnlyList<KeyValuePair<DeathCause, int>> causes, int buildings, int foodDays)
        {
            if (deaths <= 0 && buildings <= 0 && foodDays <= 0) return null;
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
            if (foodDays > 0)
            {
                if (deaths > 0 || buildings > 0) b.Append("  ·  ");
                b.Append(FoodText(foodDays));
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
            return Tip(people, losses.UnattributedDeaths, buildings, label);
        }

        /// <summary>As <see cref="Tip(LossSummary, Func{string, string})"/>, then the food each source cost in days of
        /// the town's eating ("Drought: food for 30 days"), most first; a source under a day is left out.</summary>
        public static string Tip(LossSummary losses, Func<string, string> label, float nutritionPerDay)
        {
            if (losses == null) return null;
            string tip = Tip(losses, label);
            var food = new List<KeyValuePair<string, int>>();
            foreach (NutritionLossLine n in losses.NutritionDeniedBySource)
                food.Add(new KeyValuePair<string, int>(n.Source, FoodDays(n.NutritionDenied, nutritionPerDay)));
            string foodTip = FoodTip(food, label);
            if (foodTip == null) return tip;
            return tip == null ? foodTip : tip + "\n" + foodTip;
        }

        /// <summary>One line per source of lost food, most days first: "Drought: food for 30 days".</summary>
        public static string FoodTip(IReadOnlyList<KeyValuePair<string, int>> daysBySource, Func<string, string> label)
        {
            var list = new List<KeyValuePair<string, int>>();
            if (daysBySource != null) foreach (KeyValuePair<string, int> s in daysBySource) if (s.Value > 0 && !string.IsNullOrEmpty(s.Key)) list.Add(s);
            if (list.Count == 0) return null;
            list = StableByCountDescending(list);
            var b = new StringBuilder(64);
            foreach (KeyValuePair<string, int> s in list)
            {
                if (b.Length > 0) b.Append('\n');
                string name = label != null ? label(s.Key) : s.Key;
                b.Append(QuestTerms.Sentence(string.IsNullOrEmpty(name) ? s.Key : name)).Append(": ").Append(FoodText(s.Value));
            }
            return b.ToString();
        }

        /// <summary>"food for 1 day", "food for 40 days".</summary>
        public static string FoodText(int days) => "food for " + Count(days, "day", "days");

        /// <summary>As <see cref="Tip(LossSummary, Func{string, string})"/>, from the counts themselves.</summary>
        public static string Tip(IReadOnlyList<KeyValuePair<string, int>> people, IReadOnlyList<KeyValuePair<string, int>> buildings,
            Func<string, string> label) => Tip(people, 0, buildings, label);

        /// <summary>
        /// As above, with the deaths no event is blamed for (old age, hunger, an illness or wound nothing brought) after
        /// the named sources as "Other causes: 2 people", so the hover accounts for every death the line counts (release
        /// verify, Dec 18: three dead on the line, one on the hover). What each died of is on the line itself.
        /// </summary>
        public static string Tip(IReadOnlyList<KeyValuePair<string, int>> people, int unattributedDeaths,
            IReadOnlyList<KeyValuePair<string, int>> buildings, Func<string, string> label)
        {
            var b = new StringBuilder(128);
            AppendSources(b, people, "person", "people", label);
            if (unattributedDeaths > 0)
            {
                if (b.Length > 0) b.Append('\n');
                b.Append("Other causes: ").Append(Count(unattributedDeaths, "person", "people"));
            }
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
