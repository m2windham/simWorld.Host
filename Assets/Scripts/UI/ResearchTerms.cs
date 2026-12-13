using System.Collections.Generic;
using System.Globalization;
using SimWorld.God.View;

namespace SimWorldHost.UI
{
    /// <summary>
    /// The words of a research row, kept off the <see cref="ResearchPanel"/> MonoBehaviour so they can be tested
    /// without a scene. A row says what a project will take in days at the town's own pace, or before the town has
    /// a pace the points it really pays, never the tree's base cost: the engagement playtest's rusher picked
    /// "cost 250" as the cheapest when the frontier made it more than seven times that (onboarding blueprint F2).
    /// It also marks what the ages wait on, with the reason on the name's hover.
    /// </summary>
    public static class ResearchTerms
    {
        /// <summary>The mark's separator, the same as the chronicle's.</summary>
        public const string Separator = "  ·  ";

        /// <summary>A 0-1 share as "59%", rounded and clamped.</summary>
        public static string Percent(float fraction)
        {
            float clamped = fraction < 0f ? 0f : fraction > 1f ? 1f : fraction;
            return ((int)System.Math.Round(clamped * 100f)).ToString(CultureInfo.InvariantCulture) + "%";
        }

        public static string Points(float points) =>
            ((int)System.Math.Round(points)).ToString(CultureInfo.InvariantCulture);

        /// <summary>Days at the town's pace (<see cref="ResearchProjectOption.DaysLeftText"/>), or "cost N" in the
        /// points the town pays (<see cref="ResearchProjectOption.PricedCost"/>).</summary>
        public static string TakesText(ResearchProjectOption p) =>
            p.DaysLeftText ?? "cost " + Points(p.PricedCost);

        /// <summary>"the age waits on it" for research an unmet condition of this age asks for, "next age" for the
        /// way into the next one, null for the rest and for anything finished.</summary>
        public static string NeedMark(ResearchProjectOption p)
        {
            if (p.IsFinished) return null;
            if (p.AgeWaitsOn) return "the age waits on it";
            if (p.OnWayToNextAge) return "next age";
            return null;
        }

        /// <summary>The hover on a project's name: why it is marked, the points it really costs and the days.
        /// Null for a finished project.</summary>
        public static string NeedTip(ResearchProjectOption p)
        {
            if (p.IsFinished) return null;
            var lines = new List<string>();
            if (p.AgeWaitsOn) lines.Add("The age we are in waits on this: one of its goals needs what it teaches.");
            else if (p.OnWayToNextAge) lines.Add("The way into the next age goes through this.");
            lines.Add("Costs the town " + Points(p.PricedCost) + " points.");
            if (p.DaysLeftText != null) lines.Add("About " + p.DaysLeftText + " at the pace the scholars keep now.");
            return string.Join("\n", lines);
        }

        /// <summary>The state column, by the core's own flags: "studying, 40%, 2 days left", "locked behind X",
        /// "finished", or for one that can start, what it takes; with the age's mark after it.</summary>
        public static string StateText(ResearchProjectOption p)
        {
            if (p.IsCurrent)
                return "studying, " + Percent(p.ProgressPercent) + (p.DaysLeftText != null ? ", " + p.DaysLeftText + " left" : "") + Marked(p);
            if (p.IsFinished) return "finished";
            if (!p.CanStartNow)
                return (p.LockedBehind.Count > 0 ? "locked behind " + string.Join(", ", p.LockedBehind) : "locked") + Marked(p);
            return (p.ProgressPercent > 0f ? Percent(p.ProgressPercent) + " done, " : "") + TakesText(p) + Marked(p);
        }

        /// <summary>
        /// The pick notice's line: "The scholars have begun Pottery, about 4 days; the age waits on it. 5 hours to
        /// change course." The days and the mark come from <paramref name="option"/> (null: the line without them),
        /// so the question can be answered without opening the research screen (onboarding blueprint C6).
        /// </summary>
        public static string PickLine(string label, ResearchProjectOption option, string timeLeft)
        {
            string line = "The scholars have begun " + label;
            if (option != null && option.DaysLeftText != null) line += ", about " + option.DaysLeftText;
            string mark = option == null ? null : NeedMark(option);
            if (mark == "the age waits on it") line += "; the age waits on it";
            else if (mark != null) line += "; it leads to the next age";
            return line + "." + (string.IsNullOrEmpty(timeLeft) ? "" : " " + timeLeft + " to change course.");
        }

        /// <summary>A Study button's face: "Study Fire, about 2 days", and ", toward the next era" on a gate of the
        /// era worked toward. Without a pace (<paramref name="option"/> null or no days) it is the name alone: the
        /// points go on the hover, since a bare number on a button reads as the price to pick it.</summary>
        public static string StudyText(string label, bool isEraGate, ResearchProjectOption option) =>
            "Study " + label
            + (option != null && option.DaysLeftText != null ? ", about " + option.DaysLeftText : "")
            + (isEraGate ? ", toward the next era" : "");

        /// <summary>A Study button's hover: the project's description, then <see cref="NeedTip"/>.</summary>
        public static string StudyTip(string description, ResearchProjectOption option)
        {
            string need = option == null ? null : NeedTip(option);
            if (string.IsNullOrEmpty(description)) return need;
            return need == null ? description : description + "\n\n" + need;
        }

        private static string Marked(ResearchProjectOption p)
        {
            string mark = NeedMark(p);
            return mark == null ? "" : Separator + mark;
        }
    }
}
