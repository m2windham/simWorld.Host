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
        public static string NoWar => Strings.Get("treaty.noWar");
        public static string EndsWar => Strings.Get("treaty.endsWar");
        public static string BetterTrade => Strings.Get("treaty.betterTrade");
        public static string NoLapse => Strings.Get("treaty.noLapse");

        /// <summary>The hover for <paramref name="treaty"/>, offered to a people we are or are not at war with.</summary>
        public static string Tip(TreatyOption treaty, bool atWar) =>
            treaty == null ? null : Tip(treaty.Description, treaty.NonAggression, treaty.TradeAccess, treaty.DurationDays, atWar);

        /// <summary>The description, then one line a fact: no war (and that it ends a war now), better prices,
        /// and how long it binds.</summary>
        public static string Tip(string description, bool nonAggression, bool tradeAccess, int durationDays, bool atWar)
        {
            var lines = new List<string>();
            if (!string.IsNullOrWhiteSpace(description)) lines.Add(description.Trim());
            // A fact the description already states is not said twice: the pact's own words say "neither side
            // will declare war", and saying it again in other words reads as a different promise.
            bool saysNoWar = Says(description, "declare war", "aggression"); // not player text: matched in the core's description
            if (nonAggression)
            {
                if (atWar) lines.Add(saysNoWar ? EndsWar : Strings.Format("treaty.endsWarNoWar", EndsWar, NoWar));
                else if (!saysNoWar) lines.Add(NoWar);
            }
            if (tradeAccess && !Says(description, "better price")) lines.Add(BetterTrade); // not player text: matched in the core's description
            lines.Add(LastsText(durationDays));
            return string.Join("\n", lines);
        }

        static bool Says(string description, params string[] words)
        {
            if (string.IsNullOrEmpty(description)) return false;
            foreach (string w in words)
                if (description.IndexOf(w, System.StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        /// <summary>"Lasts 60 days once signed.", "Lasts 1 day once signed.", or that it never lapses.</summary>
        public static string LastsText(int durationDays)
        {
            if (durationDays <= 0) return NoLapse;
            return Strings.Format(durationDays == 1 ? "treaty.lasts.one" : "treaty.lasts.many", durationDays.ToString(CultureInfo.InvariantCulture));
        }
    }
}
