using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace SimWorldHost.UI
{
    /// <summary>One letter as the fold sees it: what kind of news it is, when it came, its title.</summary>
    public readonly struct FoldItem
    {
        public FoldItem(string kind, int tick, int season, string label)
        {
            Kind = kind;
            Tick = tick;
            Season = season;
            Label = label ?? "";
        }

        /// <summary>The core's grouping key (<c>LetterView.FoldKind</c>): the title before its colon, or null for
        /// a letter that stands alone (a decision, a threat, a death, an era turn, a report, a raid's account).</summary>
        public string Kind { get; }

        /// <summary>When it came, in game ticks.</summary>
        public int Tick { get; }

        /// <summary>Which season of the calendar it came in (a running count of quadrums, the calendar the card's
        /// date is read on).</summary>
        public int Season { get; }

        public string Label { get; }
    }

    /// <summary>
    /// Backlog 80: letters of one kind that come in one season share one card on the Letters page ("Caravan: Red
    /// Tribe ×2, Ashfell"), so a long game's page reads as what happened rather than as a list of repeats. In the
    /// Dec 11 playtest "Research finished" was 164 of 383 letters in one hands-off run, and nine letters in ten
    /// repeated one already read (engagement blueprint, Boredom and Onboarding F1).
    ///
    /// <para/><b>Real-life analogue:</b> a clerk's in-tray. Routine notes of one kind, caravans in, a newcomer
    /// settled, a find in the workshop, go in one folder for the quarter, with the newest on top and the rest
    /// listed on its cover; a casualty notice, a summons or the quarter's report is put on top by itself. Which
    /// letters stand alone is the core's call (<c>LetterView.FoldKind</c> is null for them), the same rule the
    /// core's own burst fold uses, so the page never hides what the core keeps apart.
    ///
    /// <para/><b>The window</b> is the calendar's season (15 days), the span the season's dispatch already
    /// reports on; a run that crosses the turn of a season keeps together while each letter follows the one before
    /// it within <see cref="WindowTicks"/>, as the earlier repeat fold did ("Maddened beasts ×6"), up to one
    /// season's length (<see cref="SpanTicks"/>).
    ///
    /// <para/>Pure: no Unity types, so it is tested outside the editor too.
    /// </summary>
    public static class LetterFold
    {
        /// <summary>How close, in ticks, a letter must follow the card's oldest to join it across a season's
        /// turn: two days.</summary>
        public const int WindowTicks = 2 * 60000;

        /// <summary>The longest a card covers, newest to oldest: one season (15 days). A run that crosses a
        /// season's turn stops here, so letters that come every day or two never gather a whole game on one card.</summary>
        public const int SpanTicks = 15 * 60000;

        /// <summary>Titles named on a card's face before the rest are counted ("and 2 more").</summary>
        public const int NamesShown = 3;

        /// <summary>Lines in a folded card's tooltip before the rest are counted.</summary>
        public const int TipLines = 12;

        /// <summary>
        /// Groups <paramref name="newestFirst"/> into cards, newest card first: each card is a list of indices into
        /// <paramref name="newestFirst"/>, oldest first within it. A letter joins the open card of its kind when it
        /// came in the season of that card's newest letter, or within <see cref="WindowTicks"/> before the card's
        /// oldest and within <see cref="SpanTicks"/> of its newest. A letter with no kind always has a card of its own.
        /// </summary>
        public static List<List<int>> Group(IReadOnlyList<FoldItem> newestFirst)
        {
            var cards = new List<List<int>>();
            var open = new Dictionary<string, List<int>>();
            for (int i = 0; i < newestFirst.Count; i++)
            {
                FoldItem item = newestFirst[i];
                if (string.IsNullOrEmpty(item.Kind))
                {
                    cards.Add(new List<int> { i });
                    continue;
                }
                if (open.TryGetValue(item.Kind, out List<int> card))
                {
                    FoldItem newest = newestFirst[card[card.Count - 1]];
                    FoldItem oldest = newestFirst[card[0]];
                    if (item.Season == newest.Season
                        || (oldest.Tick - item.Tick <= WindowTicks && newest.Tick - item.Tick < SpanTicks))
                    {
                        card.Insert(0, i);
                        continue;
                    }
                }
                card = new List<int> { i };
                open[item.Kind] = card;
                cards.Add(card);
            }
            return cards;
        }

        /// <summary>What a title says after its kind: "Caravan: Red Tribe" of kind "Caravan" is "Red Tribe".
        /// Empty when the title is the kind alone.</summary>
        public static string Subject(string label, string kind)
        {
            if (string.IsNullOrEmpty(label)) return "";
            if (!string.IsNullOrEmpty(kind) && label.StartsWith(kind, System.StringComparison.Ordinal))
            {
                string rest = label.Substring(kind.Length).TrimStart();
                if (rest.StartsWith(":", System.StringComparison.Ordinal)) return rest.Substring(1).Trim();
                return rest.Length == 0 ? "" : label;
            }
            int colon = label.IndexOf(':');
            return colon < 0 ? "" : label.Substring(colon + 1).Trim();
        }

        /// <summary>
        /// A folded card's title from its letters' titles, oldest first. One letter: its title. The same title
        /// again: "Maddened beasts ×6". One kind, different subjects: the kind and the subjects, each with its
        /// count where it came more than once, the first <see cref="NamesShown"/> named: "A wanderer joins: Ottilie,
        /// Winterbourne", "Caravan: Red Tribe ×2, Ashfell", "Caravan: A, B, C and 2 more".
        /// </summary>
        public static string CardLabel(IReadOnlyList<string> labelsOldestFirst, string kind)
        {
            if (labelsOldestFirst == null || labelsOldestFirst.Count == 0) return "";
            string first = labelsOldestFirst[0] ?? "";
            if (labelsOldestFirst.Count == 1) return first;
            bool same = true;
            foreach (string l in labelsOldestFirst) same &= l == first;
            if (same || string.IsNullOrEmpty(kind)) return Times(first, labelsOldestFirst.Count);

            var subjects = new List<string>();
            var counts = new Dictionary<string, int>();
            foreach (string l in labelsOldestFirst)
            {
                string s = Subject(l, kind);
                if (s.Length == 0) continue;
                if (counts.TryGetValue(s, out int n)) counts[s] = n + 1;
                else
                {
                    counts[s] = 1;
                    subjects.Add(s);
                }
            }
            if (subjects.Count == 0) return Times(kind, labelsOldestFirst.Count);
            var named = new List<string>(subjects.Count);
            foreach (string s in subjects) named.Add(Times(s, counts[s]));
            return kind + ": " + ListOf(named);
        }

        /// <summary>"A, B, C" up to <see cref="NamesShown"/>, then "A, B, C and 2 more".</summary>
        public static string ListOf(IReadOnlyList<string> names)
        {
            if (names == null || names.Count == 0) return "";
            if (names.Count <= NamesShown) return Strings.List(names);
            var shown = new List<string>(NamesShown);
            for (int i = 0; i < NamesShown; i++) shown.Add(names[i]);
            return Strings.Format("fold.more", Strings.List(shown), (names.Count - NamesShown).ToString(CultureInfo.InvariantCulture));
        }

        /// <summary>"Maddened beasts ×6"; a count of one is the text alone.</summary>
        public static string Times(string text, int count) =>
            count > 1 ? Strings.Format("fold.times", text, count.ToString(CultureInfo.InvariantCulture)) : text;

        /// <summary>
        /// A folded card's tooltip: each letter's title and date, newest first, the first <see cref="TipLines"/>
        /// of them, then how many more. Null for a card of one letter, whose title says it all.
        /// </summary>
        public static string Tip(IReadOnlyList<string> labelsOldestFirst, IReadOnlyList<string> datesOldestFirst)
        {
            if (labelsOldestFirst == null || labelsOldestFirst.Count < 2) return null;
            var tip = new StringBuilder();
            int lines = 0;
            for (int i = labelsOldestFirst.Count - 1; i >= 0; i--)
            {
                if (lines == TipLines)
                {
                    tip.Append('\n').Append(Strings.Format("fold.earlier", (i + 1).ToString(CultureInfo.InvariantCulture)));
                    break;
                }
                if (lines > 0) tip.Append('\n');
                tip.Append(labelsOldestFirst[i]);
                string date = datesOldestFirst != null && i < datesOldestFirst.Count ? datesOldestFirst[i] : null;
                if (!string.IsNullOrEmpty(date)) tip.Append(", ").Append(date);
                lines++;
            }
            return tip.ToString();
        }
    }
}
