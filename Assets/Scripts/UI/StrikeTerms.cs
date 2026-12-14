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
        public const string NoCamp = "No enemy camp is within a war party's march of any of our towns.";
        public const string NoneAway = "No war party is away.";
        public const string Explainer =
            "A war party sets out from one of our towns with its best fighters and food from its granary, fights the band "
            + "at its camp, and the survivors march home. What happened there is told in a letter when they return.";
        /// <summary>The explainer as the panel's line shows it; <see cref="Explainer"/> is on its hover.</summary>
        public const string ExplainerShort = "A war party marches to the camp, fights, and comes home.";
        public const string AwayHeading = "War parties away";
        public const string FewerLabel = "-";
        public const string MoreLabel = "+";
        public const string AllLabel = "All";

        /// <summary>"From Oakmere: Ashen Band at Cinder Hollow".</summary>
        public static string Title(StrikeOptionView o) => "From " + o.FromName + ": " + o.BandName + " at " + o.CampName;

        /// <summary>"2.5 days' march each way. The camp holds 12 people, 7 of them fighting. Oakmere has 5 fit to fight."</summary>
        public static string Details(StrikeOptionView o) =>
            MarchText(o.MarchDays) + ". " + CampText(o.CampPeople, o.FightingMen) + " " + AbleText(o.FromName, o.AbleFighters);

        /// <summary>"2.5 days' march each way", "1 day's march each way"; the core's own rounding.</summary>
        public static string MarchText(float days)
        {
            string n = days.ToString(days < 10f ? "0.#" : "0", CultureInfo.InvariantCulture);
            return n == "1" ? "1 day's march each way" : n + " days' march each way";
        }

        /// <summary>"The camp holds 12 people, 7 of them fighting."</summary>
        public static string CampText(int people, int fighting) =>
            "The camp holds " + Count(people) + (people == 1 ? " person" : " people") + ", " + Count(fighting) + " of them fighting.";

        /// <summary>"Oakmere has 5 fit to fight."</summary>
        public static string AbleText(string town, int able) => town + " has " + Count(able) + " fit to fight.";

        /// <summary>The party size a row may send: between one and <paramref name="able"/>, the most the option
        /// says the town can send; zero when it can send none.</summary>
        public static int ClampFighters(int wanted, int able)
        {
            if (able < 1) return 0;
            if (wanted < 1) return 1;
            return wanted > able ? able : wanted;
        }

        /// <summary>"Send 1 fighter", "Send 4 fighters".</summary>
        public static string SendLabel(int fighters) => "Send " + Count(fighters) + (fighters == 1 ? " fighter" : " fighters");

        /// <summary>"From Oakmere against Ashen Band at Cinder Hollow: 5 set out, 4 alive."</summary>
        public static string PartyTitle(StrikeUnderwayView p) => PartyTitle(p.FromName, p.BandName, p.CampName, p.Sent, p.Living);

        public static string PartyTitle(string from, string band, string camp, int sent, int living)
        {
            string against = string.IsNullOrEmpty(band) ? "" : " against " + band;
            return "From " + from + against + " at " + camp + ": " + Count(sent) + " set out, " + Count(living) + " alive.";
        }

        /// <summary>"Reaches the camp in 1 d 6 h, home in 4 d 2 h." on the way out; "Marching home, back in 2 d 3 h."
        /// on the way back. Times are counted from <paramref name="ticksNow"/>, the snapshot's tick.</summary>
        public static string PartyWhen(StrikeUnderwayView p, int ticksNow) =>
            PartyWhen(p.MarchingHome, p.ArriveTick - ticksNow, p.ReturnTick - ticksNow);

        public static string PartyWhen(bool marchingHome, int ticksToCamp, int ticksToHome) =>
            marchingHome
                ? "Marching home, back in " + Duration(ticksToHome) + "."
                : "Reaches the camp in " + Duration(ticksToCamp) + ", home in " + Duration(ticksToHome) + ".";

        /// <summary>"2 d 5 h", or "5 h" under a day; the Trade screen's form.</summary>
        public static string Duration(int ticks)
        {
            if (ticks < 0) ticks = 0;
            int days = ticks / GenDate.TicksPerDay;
            int hours = ticks % GenDate.TicksPerDay / GenDate.TicksPerHour;
            if (days == 0) return Count(hours) + " h";
            return Count(days) + " d " + Count(hours) + " h";
        }

        private static string Count(int n) => n.ToString(CultureInfo.InvariantCulture);
    }
}
