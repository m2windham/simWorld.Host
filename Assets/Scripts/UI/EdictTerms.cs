using System;
using System.Collections.Generic;
using System.Globalization;
using SimWorld.God.View;

namespace SimWorldHost.UI
{
    /// <summary>
    /// The words for an edict that stands until rescinded, kept off the <see cref="StyledEdictPanel"/>
    /// MonoBehaviour so they test without a scene. Such an edict had no time line at all, and its mood cost grows
    /// the longer it stands (the core's edict wear: half as much again after a year, double after three), so a
    /// player saw the same row on day 14 and day 600 (feedback blueprint D, decisions C4: an order issued once was
    /// a setting, not a decision). The row now says how long it has stood, and once the cost has grown, by how much.
    /// People bear an emergency measure while it lasts and resent it once it is the way things are: British wartime
    /// rationing was the most resented thing about the peace.
    /// </summary>
    public static class EdictTerms
    {
        public const string Separator = "  ·  ";

        /// <summary>"1 day", "466 days".</summary>
        public static string WholeDays(int days) =>
            days == 1 ? Strings.Get("edict.oneDay") : Strings.Format("edict.days", days.ToString(CultureInfo.InvariantCulture));

        /// <summary>A mood cost as a whole number of points, without its sign.</summary>
        public static string Points(float mood) =>
            ((int)Math.Round(Math.Abs(mood))).ToString(CultureInfo.InvariantCulture);

        /// <summary>
        /// The time line for an edict in force that runs no fixed course: "In force 466 days", with
        /// "mood cost now 9, up from 6" once its cost has grown. Null when the edict is not in force, runs a fixed
        /// course (it has days remaining, which the panel shows), or the core gives no days in force.
        /// </summary>
        /// <param name="inForce">Active or suspended.</param>
        /// <param name="daysRemaining"><see cref="EdictOption.DaysRemaining"/>.</param>
        /// <param name="inForceDays"><see cref="EdictOption.InForceDays"/>.</param>
        /// <param name="moodNow"><see cref="EdictOption.MoodCostNow"/>.</param>
        /// <param name="moodBase">The mood line's own figure (<see cref="EdictEffectKind.Mood"/>), or null.</param>
        public static string StandingText(bool inForce, float? daysRemaining, int? inForceDays, float moodNow, float? moodBase)
        {
            if (!inForce || daysRemaining.HasValue || !inForceDays.HasValue) return null;
            string line = Strings.Format("edict.inForce", WholeDays(inForceDays.Value));
            if (moodNow < 0f && moodBase.HasValue && Math.Abs(moodNow) > Math.Abs(moodBase.Value) + 0.5f)
                line = Strings.Format("edict.inForceCost", line, Points(moodNow), Points(moodBase.Value));
            return line;
        }

        /// <summary>The figure of the edict's mood line, or null when it has none.</summary>
        public static float? MoodBase(IReadOnlyList<EdictEffect> lines)
        {
            if (lines == null) return null;
            for (int i = 0; i < lines.Count; i++)
                if (lines[i].Kind == EdictEffectKind.Mood && lines[i].Value.HasValue) return lines[i].Value;
            return null;
        }

        /// <summary><see cref="StandingText(bool, float?, int?, float, float?)"/> for <paramref name="e"/>.</summary>
        public static string StandingText(EdictOption e) =>
            StandingText(
                e.Availability == EdictAvailability.Active || e.Availability == EdictAvailability.Suspended,
                e.DaysRemaining, e.InForceDays, e.MoodCostNow, MoodBase(e.EffectLines));
    }
}
