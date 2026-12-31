using System;
using System.Collections.Generic;
using System.Globalization;
using SimWorld.God.View;

namespace SimWorldHost.UI
{
    /// <summary>
    /// The citizen panel's story section: what the town's chronicle records of this person
    /// (<see cref="CitizenView.History"/>), oldest first, each with its date. The core calls this "the half that makes
    /// the drill-down worth building": the rest of the panel says how they are, this says what happened to them.
    /// Kept off the <see cref="CitizenPanel"/> MonoBehaviour so it can be tested without a scene.
    ///
    /// <para/>Why: the stories blueprint found that people are names that come and go; a reader should be able to
    /// open one and see the raid they survived and the child they buried, the way a parish register or a family
    /// Bible keeps a life in a few dated lines.
    /// </summary>
    public static class StoryTerms
    {
        public static string Heading => Strings.Get("story.heading");
        public static string NoneYet => Strings.Get("story.none");

        /// <summary>The most entries the panel draws; older ones are counted, and the Chronicle tab holds them all.</summary>
        public const int MaxShown = 8;

        /// <summary>The section: its heading, then the latest <see cref="MaxShown"/> entries oldest first, each one
        /// whole-row line "Day 140: Holt died of infection.", with a muted count of any older ones above them.
        /// <paramref name="when"/> turns a tick into the date the rest of the game shows.</summary>
        public static List<DetailLine> Lines(IReadOnlyList<ChronicleLine> history, Func<int, string> when)
        {
            var lines = new List<DetailLine> { new DetailLine(Heading, null, DetailTone.Heading) };
            if (history == null || history.Count == 0)
            {
                lines.Add(new DetailLine(NoneYet, null, DetailTone.Muted));
                return lines;
            }
            int skipped = Math.Max(0, history.Count - MaxShown);
            if (skipped > 0) lines.Add(new DetailLine(EarlierText(skipped), null, DetailTone.Muted));
            for (int i = skipped; i < history.Count; i++)
            {
                ChronicleLine h = history[i];
                string date = when?.Invoke(h.Tick);
                lines.Add(new DetailLine(string.IsNullOrEmpty(date) ? h.Text : Strings.Format("story.dated", date, h.Text), null,
                    h.Kind == ChronicleKind.Death ? DetailTone.Bad : DetailTone.Neutral));
            }
            return lines;
        }

        /// <summary>"1 earlier entry is in the Chronicle." / "5 earlier entries are in the Chronicle."</summary>
        public static string EarlierText(int count) =>
            count == 1
                ? Strings.Format("story.earlier.one", count)
                : Strings.Format("story.earlier.many", count.ToString(CultureInfo.InvariantCulture));
    }
}
