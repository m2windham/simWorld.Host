using System;
using System.Collections.Generic;
using System.Globalization;

namespace SimWorldHost.UI
{
    /// <summary>
    /// What makes a caravan's prices better, kept off the <see cref="TradePanel"/> MonoBehaviour so it tests
    /// without a scene. The panel named the negotiator and stopped there, while the core reports how much their
    /// talk and an active trade agreement or alliance each take off a buy and add to a sell (<c>VisitingTraderView.NegotiatorPriceGain</c>,
    /// <c>TreatyPriceGain</c>). A player who can see that a trade agreement is worth 10% on every deal has a reason to sign
    /// one (decisions blueprint: real levers that stay hidden). A good haggler and a standing agreement between
    /// peoples are the two oldest ways to a better price.
    /// </summary>
    public static class TradeTerms
    {
        /// <summary>A 0-1 share as a whole percent, at least 1 when it is above zero.</summary>
        public static int Percent(float share)
        {
            if (share <= 0f) return 0;
            return Math.Max(1, (int)Math.Round(share * 100f));
        }

        /// <summary>"Negotiator: Ada, 8% better prices. Treaty: 5% more." Each part only when it applies; the
        /// negotiator's name alone when their gain rounds to nothing; null when neither applies.</summary>
        public static string Gains(string negotiatorName, float negotiatorGain, float treatyGain)
        {
            var parts = new List<string>();
            int talk = Percent(negotiatorGain), pact = Percent(treatyGain);
            if (!string.IsNullOrEmpty(negotiatorName))
                parts.Add("Negotiator: " + negotiatorName + (talk > 0 ? ", " + talk.ToString(CultureInfo.InvariantCulture) + "% better prices." : "."));
            if (pact > 0)
                parts.Add("Treaty: " + pact.ToString(CultureInfo.InvariantCulture) + (talk > 0 && parts.Count > 0 ? "% more." : "% better prices."));
            return parts.Count == 0 ? null : string.Join(" ", parts);
        }
    }
}
