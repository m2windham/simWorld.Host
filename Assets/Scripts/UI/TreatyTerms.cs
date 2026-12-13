using System.Collections.Generic;
using System.Globalization;
using SimWorld.God.View;

namespace SimWorldHost.UI
{
    /// <summary>
    /// What signing a treaty commits us to, on the Sign button's hover in the Diplomacy screen
    /// (<see cref="TreatyOption"/>): the core's own description, then the plain facts a ruler would ask an envoy
    /// before putting a seal to it. Does it stop the fighting? Does it open the markets? How long does it bind us?
    ///
    /// <para/>Before this the button said only "Sign alliance", and the duty to send fighters when an ally is
    /// attacked was nowhere on screen until the call came. Every fact here is one of the catalogue's own fields;
    /// nothing is worked out or guessed. Pure, so the words are tested without the editor.
    /// </summary>
    public static class TreatyTerms
    {
        public const string NoWar = "While it holds, neither side may declare war on the other.";
        public const string EndsWar = "Signed now, it ends the war.";
        public const string BetterTrade = "While it holds, trade between us goes at a better price.";
        public const string NoLapse = "It does not lapse on its own.";

        /// <summary>The hover for <paramref name="treaty"/>, offered to a people we are or are not at war with.</summary>
        public static string Tip(TreatyOption treaty, bool atWar) =>
            treaty == null ? null : Tip(treaty.Description, treaty.NonAggression, treaty.TradeAccess, treaty.DurationDays, atWar);

        /// <summary>The description, then one line a fact: no war (and that it ends a war now), better prices,
        /// and how long it binds.</summary>
        public static string Tip(string description, bool nonAggression, bool tradeAccess, int durationDays, bool atWar)
        {
            var lines = new List<string>();
            if (!string.IsNullOrWhiteSpace(description)) lines.Add(description.Trim());
            if (nonAggression) lines.Add(atWar ? EndsWar + " " + NoWar : NoWar);
            if (tradeAccess) lines.Add(BetterTrade);
            lines.Add(LastsText(durationDays));
            return string.Join("\n", lines);
        }

        /// <summary>"Lasts 60 days once signed.", "Lasts 1 day once signed.", or that it never lapses.</summary>
        public static string LastsText(int durationDays)
        {
            if (durationDays <= 0) return NoLapse;
            return "Lasts " + durationDays.ToString(CultureInfo.InvariantCulture) + (durationDays == 1 ? " day" : " days") + " once signed.";
        }
    }
}
