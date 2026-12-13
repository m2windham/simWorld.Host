using System.Collections.Generic;
using System.Globalization;
using SimWorld.Map.View;
using UnityEngine;

namespace SimWorldHost.UI
{
    /// <summary>
    /// What a person carries and wears (<see cref="SimWorld.God.View.CitizenView.Gear"/>) in words, for the citizen
    /// panel and the cell inspector alike, so the two never word it differently. Everything is the core's: the label
    /// ("bronze spear", stuff included), the era it belongs to and the hit points left. Nothing is re-derived from a
    /// defName here.
    /// </summary>
    public static class GearText
    {
        /// <summary>Below this share of its hit points a piece is drawn as worn out.</summary>
        public const float WornBelow = 0.5f;

        /// <summary>At or above this a piece reads as whole, and the compact line leaves its condition out.</summary>
        public const float WholeFrom = 0.995f;

        /// <summary>The heading over the gear lines, and what its value column holds.</summary>
        public const string Heading = "Gear";
        public const string HeadingKey = "era · condition";

        /// <summary>The line for a person with nothing in hand or on.</summary>
        public const string Nothing = "Nothing carried or worn.";

        /// <summary>Hit points left as a whole percentage: "40%".</summary>
        public static string Condition(float fraction) =>
            Mathf.RoundToInt(Mathf.Clamp01(fraction) * 100f).ToString(CultureInfo.InvariantCulture) + "%";

        public static bool IsWorn(float fraction) => fraction < WornBelow;

        /// <summary>The name column of a gear line: the core's label, the weapon marked "(in hand)".</summary>
        public static string Name(string label, GearSlot slot) =>
            slot == GearSlot.Weapon ? label + " (in hand)" : label;

        /// <summary>The value column: the era it belongs to, if any, and its condition: "Bronze age · 92%".</summary>
        public static string State(string eraLabel, float fraction) =>
            string.IsNullOrEmpty(eraLabel) ? Condition(fraction) : eraLabel + " · " + Condition(fraction);

        /// <summary>
        /// One piece in a running line, for the inspector: the label with the era when it has one and the condition
        /// only when it is not whole: "recurve bow (Bronze age)", "parka (40%)", "hide coat (Agrarian, 62%)", "shirt".
        /// </summary>
        public static string Compact(string label, string eraLabel, float fraction)
        {
            bool era = !string.IsNullOrEmpty(eraLabel);
            bool wear = fraction < WholeFrom;
            if (!era && !wear) return label;
            if (era && wear) return label + " (" + eraLabel + ", " + Condition(fraction) + ")";
            return label + " (" + (era ? eraLabel : Condition(fraction)) + ")";
        }

        /// <summary>What a person has in hand, for the roster's hover over their name (backlog 11,
        /// <c>CitizenLine.Weapon</c>): "In hand: bronze spear (Bronze age)"; "Nothing in hand." when empty-handed, so a
        /// raid's eve shows who can fight.</summary>
        public static string InHand(GearView weapon) =>
            weapon == null ? "Nothing in hand." : "In hand: " + Compact(weapon.Label, weapon.EraLabel, weapon.HitPointsFraction);

        /// <summary>The worn pieces, in the order worn, as one running line ("parka (40%), shirt"); null for none.</summary>
        public static string WornLine(IReadOnlyList<GearView> gear)
        {
            var pieces = new List<string>();
            foreach (GearView g in gear)
            {
                if (g.Slot == GearSlot.Apparel) pieces.Add(Compact(g.Label, g.EraLabel, g.HitPointsFraction));
            }
            return pieces.Count == 0 ? null : string.Join(", ", pieces);
        }

        /// <summary>The weapons in hand as one running line ("recurve bow (Bronze age)"); null for none.</summary>
        public static string HeldLine(IReadOnlyList<GearView> gear)
        {
            var pieces = new List<string>();
            foreach (GearView g in gear)
            {
                if (g.Slot == GearSlot.Weapon) pieces.Add(Compact(g.Label, g.EraLabel, g.HitPointsFraction));
            }
            return pieces.Count == 0 ? null : string.Join(", ", pieces);
        }
    }
}
