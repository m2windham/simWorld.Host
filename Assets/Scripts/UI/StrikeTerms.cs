using System.Globalization;
using SimWorld.God.View;
using SimWorld.Sim;

namespace SimWorldHost.UI
{
    /// <summary>
    /// The words of the Strike screen (<see cref="StrikePanel"/>), apart from anything Unity draws, so they can be
    /// checked without a world. Every name and number is the seam's (<see cref="StrikeOptionView"/>,
    /// <see cref="StrikeUnderwayView"/>); the one thing composed here is how they sit in a sentence. Whether a strike
    /// may go is never decided here: a refused option is drawn with <see cref="StrikeOptionView.Reason"/>, verbatim.
    /// </summary>
    public static class StrikeTerms
    {
        public static string NoCamp => Strings.Get("strike.noCamp");
        public static string NoneAway => Strings.Get("strike.noneAway");
        public static string Explainer => Strings.Get("strike.explainer");
        /// <summary>The explainer as the panel's line shows it; <see cref="Explainer"/> is on its hover.</summary>
        public static string ExplainerShort => Strings.Get("strike.explainerShort");
        public static string AwayHeading => Strings.Get("strike.awayHeading");
        public const string FewerLabel = "-";
        public const string MoreLabel = "+";
        public static string AllLabel => Strings.Get("strike.all");

        /// <summary>"From Oakmere: Ashen Band at Cinder Hollow".</summary>
        public static string Title(StrikeOptionView o) => Strings.Format("strike.title", o.FromName, o.BandName, o.CampName);

        /// <summary>"2.5 days' march each way. The camp holds 12 people, 7 of them fighting. Oakmere has 5 fit to fight."</summary>
        public static string Details(StrikeOptionView o) =>
            Strings.Format("strike.details", MarchText(o.MarchDays), CampText(o.CampPeople, o.FightingMen), AbleText(o.FromName, o.AbleFighters));

        /// <summary>"2.5 days' march each way", "1 day's march each way"; the core's own rounding.</summary>
        public static string MarchText(float days)
        {
            string n = days.ToString(days < 10f ? "0.#" : "0", CultureInfo.InvariantCulture);
            return Strings.Format(n == "1" ? "strike.march.one" : "strike.march.many", n);
        }

        /// <summary>"The camp holds 12 people, 7 of them fighting."</summary>
        public static string CampText(int people, int fighting) =>
            Strings.Format(people == 1 ? "strike.camp.one" : "strike.camp.many", Count(people), Count(fighting));

        /// <summary>"Oakmere has 5 fit to fight."</summary>
        public static string AbleText(string town, int able) => Strings.Format("strike.able", town, Count(able));

        /// <summary>The party size a row may send: between one and <paramref name="able"/>, the most the option
        /// says the town can send; zero when it can send none.</summary>
        public static int ClampFighters(int wanted, int able)
        {
            if (able < 1) return 0;
            if (wanted < 1) return 1;
            return wanted > able ? able : wanted;
        }

        /// <summary>"Send 1 fighter", "Send 4 fighters".</summary>
        public static string SendLabel(int fighters) => Strings.Count("strike.send", fighters);

        /// <summary>"From Oakmere against Ashen Band at Cinder Hollow: 5 set out, 4 alive."</summary>
        public static string PartyTitle(StrikeUnderwayView p) => PartyTitle(p.FromName, p.BandName, p.CampName, p.Sent, p.Living);

        public static string PartyTitle(string from, string band, string camp, int sent, int living)
        {
            return string.IsNullOrEmpty(band)
                ? Strings.Format("strike.partyNoBand", from, camp, Count(sent), Count(living))
                : Strings.Format("strike.party", from, band, camp, Count(sent), Count(living));
        }

        /// <summary>"Reaches the camp in 1 d 6 h, home in 4 d 2 h." on the way out; "Marching home, back in 2 d 3 h."
        /// on the way back. Times are counted from <paramref name="ticksNow"/>, the snapshot's tick.</summary>
        public static string PartyWhen(StrikeUnderwayView p, int ticksNow) =>
            PartyWhen(p.MarchingHome, p.ArriveTick - ticksNow, p.ReturnTick - ticksNow);

        public static string PartyWhen(bool marchingHome, int ticksToCamp, int ticksToHome) =>
            marchingHome
                ? Strings.Format("strike.marchingHome", Duration(ticksToHome))
                : Strings.Format("strike.reaching", Duration(ticksToCamp), Duration(ticksToHome));

        /// <summary>"2 days 5 hours", "5 hours", "1 day": the Trade screen's form, spelled out as every player-facing
        /// span is (<see cref="TradePanel.Duration"/>).</summary>
        public static string Duration(int ticks) => TradePanel.Duration(ticks);

        private static string Count(int n) => n.ToString(CultureInfo.InvariantCulture);
    }
}
