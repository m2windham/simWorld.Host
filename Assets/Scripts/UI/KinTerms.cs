using System.Collections.Generic;
using SimWorld.God.View;

namespace SimWorldHost.UI
{
    /// <summary>
    /// The citizen panel's kin section: who this person is bound to and how (<see cref="CitizenView.Relationships"/>),
    /// one name to a line with the core's own word for the tie ("spouse", "child", "rival"). Kept off the
    /// <see cref="CitizenPanel"/> MonoBehaviour so it can be tested without a scene.
    ///
    /// <para/>Why: a death or a wedding means little when the player cannot see who it leaves behind or binds
    /// (stories blueprint, "deaths and births are one-line tags"; "relationships never become events"). A parish
    /// register lists a person beside their family before anything else about them.
    /// </summary>
    public static class KinTerms
    {
        public static string Heading => Strings.Get("kin.heading");
        public static string NoneHere => Strings.Get("kin.none");

        /// <summary>The name drawn for someone the core has no live record of: dead, gone, or never met.</summary>
        public static string Gone => Strings.Get("kin.gone");

        // Closest ties first, the way a family is named: household, then blood, then the rest.
        private static readonly string[] Order = { "Spouse", "Lover", "Parent", "Child", "Sibling", "ExSpouse", "Friend", "Rival" };

        /// <summary>The section: its heading, then one line per tie, closest first (spouse, lover, parent, child,
        /// sibling, former spouse, friend, rival; anything else last, in the core's order). A rival is drawn as a
        /// burden. With no ties, one muted line says so rather than the section vanishing, since a lone person is
        /// itself part of their story.</summary>
        public static List<DetailLine> Lines(IReadOnlyList<RelationshipLine> relationships)
        {
            var lines = new List<DetailLine> { new DetailLine(Heading, null, DetailTone.Heading) };
            if (relationships == null || relationships.Count == 0)
            {
                lines.Add(new DetailLine(NoneHere, null, DetailTone.Muted));
                return lines;
            }
            var sorted = new List<(RelationshipLine line, int index)>(relationships.Count);
            for (int i = 0; i < relationships.Count; i++) sorted.Add((relationships[i], i));
            sorted.Sort((a, b) =>
            {
                int ra = Rank(a.line.RelationDefName), rb = Rank(b.line.RelationDefName);
                return ra != rb ? ra.CompareTo(rb) : a.index.CompareTo(b.index);
            });
            foreach ((RelationshipLine r, int _) in sorted)
            {
                lines.Add(new DetailLine(string.IsNullOrEmpty(r.OtherName) ? Gone : r.OtherName, r.RelationLabel,
                    r.RelationDefName == "Rival" ? DetailTone.Bad : DetailTone.Neutral));
            }
            return lines;
        }

        private static int Rank(string defName)
        {
            int i = System.Array.IndexOf(Order, defName);
            return i < 0 ? Order.Length : i;
        }
    }
}
