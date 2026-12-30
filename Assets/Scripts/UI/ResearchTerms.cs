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
        /// <summary>A 0-1 share as "59%", rounded and clamped.</summary>
        public static string Percent(float fraction)
        {
            float clamped = fraction < 0f ? 0f : fraction > 1f ? 1f : fraction;
            return Strings.Format("percent", ((int)System.Math.Round(clamped * 100f)).ToString(CultureInfo.InvariantCulture));
        }

        public static string Points(float points) =>
            ((int)System.Math.Round(points)).ToString(CultureInfo.InvariantCulture);

        /// <summary>Days at the town's pace (<see cref="ResearchProjectOption.DaysLeftText"/>), or "cost N" in the
        /// points the town pays (<see cref="ResearchProjectOption.PricedCost"/>).</summary>
        public static string TakesText(ResearchProjectOption p) =>
            p.DaysLeftText ?? Strings.Format("research.cost", Points(p.PricedCost));

        /// <summary>"era goal" for research an unmet condition of this era asks for, "next era" for the way into
        /// the next one, null for the rest and for anything finished.</summary>
        public static string NeedMark(ResearchProjectOption p)
        {
            if (p.IsFinished) return null;
            if (p.AgeWaitsOn) return EraGoalMark;
            if (p.OnWayToNextAge) return NextEraMark;
            return null;
        }

        /// <summary>The mark on research one of this era's goals needs.</summary>
        public static string EraGoalMark => Strings.Get("research.mark.eraGoal");

        /// <summary>The mark on research the next era needs.</summary>
        public static string NextEraMark => Strings.Get("research.mark.nextEra");

        /// <summary>The hover on a project's name: why it is marked, the points it really costs and the days.
        /// Null for a finished project.</summary>
        public static string NeedTip(ResearchProjectOption p)
        {
            if (p.IsFinished) return null;
            var lines = new List<string>();
            if (p.AgeWaitsOn) lines.Add(Strings.Get("research.tip.eraGoal"));
            else if (p.OnWayToNextAge) lines.Add(Strings.Get("research.tip.nextEra"));
            lines.Add(Strings.Format("research.tip.cost", Points(p.PricedCost)));
            if (p.DaysLeftText != null) lines.Add(Strings.Format("research.tip.pace", p.DaysLeftText));
            return string.Join("\n", lines);
        }

        /// <summary>The state column, by the core's own flags: "studying, 40%, 2 days left", "needs X",
        /// "finished", or for one that can start, what it takes; with the age's mark after it.</summary>
        public static string StateText(ResearchProjectOption p) => p.IsFinished ? StateCore(p) : Marked(StateCore(p), p);

        /// <summary><see cref="StateText"/> without the age's mark, for a page that shows the mark in a column of its own.</summary>
        public static string StateCore(ResearchProjectOption p)
        {
            if (p.IsCurrent)
                return p.DaysLeftText != null
                    ? Strings.Format("research.state.studyingLeft", Percent(p.ProgressPercent), p.DaysLeftText)
                    : Strings.Format("research.state.studying", Percent(p.ProgressPercent));
            if (p.IsFinished) return Strings.Get("research.state.finished");
            if (!p.CanStartNow)
                return p.LockedBehind.Count > 0 ? Strings.Format("research.state.needs", Strings.List(p.LockedBehind)) : Strings.Get("research.state.locked");
            return p.ProgressPercent > 0f ? Strings.Format("research.state.partDone", Percent(p.ProgressPercent), TakesText(p)) : TakesText(p);
        }

        /// <summary>The hover on the age's mark: why the project is marked; null when it is not.</summary>
        public static string MarkTip(ResearchProjectOption p)
        {
            if (p.IsFinished) return null;
            if (p.AgeWaitsOn) return Strings.Get("research.tip.eraGoal");
            if (p.OnWayToNextAge) return Strings.Get("research.tip.nextEra");
            return null;
        }

        /// <summary>
        /// The pick notice's line: "Researching Pottery, ~4 days  ·  era goal  ·  5 hours to change". The days and
        /// the mark come from <paramref name="option"/> (null: the line without them),
        /// so the question can be answered without opening the research screen (onboarding blueprint C6).
        /// </summary>
        public static string PickLine(string label, ResearchProjectOption option, string timeLeft)
        {
            string line = Strings.Format("research.pick", label);
            if (option != null && option.DaysLeftText != null) line = Strings.Format("research.withDays", line, option.DaysLeftText);
            string mark = option == null ? null : NeedMark(option);
            if (mark != null) line = Strings.Format("research.marked", line, mark);
            return string.IsNullOrEmpty(timeLeft) ? line : Strings.Format("research.marked", line, Strings.Format("research.toChange", timeLeft));
        }

        /// <summary>The pick notice's line opens with this, then the project the scholars began (<c>research.pick</c>
        /// with nothing in its slot).</summary>
        public static string PickHead => Strings.Format("research.pick", string.Empty);

        /// <summary>A Study button's face: "Study Fire, ~2 days", and "  ·  next era" on a gate of the
        /// era worked toward. Without a pace (<paramref name="option"/> null or no days) it is the name alone: the
        /// points go on the hover, since a bare number on a button reads as the price to pick it.</summary>
        public static string StudyText(string label, bool isEraGate, ResearchProjectOption option)
        {
            string text = Strings.Format("research.studyText", label);
            if (option != null && option.DaysLeftText != null) text = Strings.Format("research.withDays", text, option.DaysLeftText);
            return isEraGate ? Strings.Format("research.marked", text, NextEraMark) : text;
        }

        /// <summary>A Study button's hover: the project's description, then <see cref="NeedTip"/>.</summary>
        public static string StudyTip(string description, ResearchProjectOption option)
        {
            string need = option == null ? null : NeedTip(option);
            if (string.IsNullOrEmpty(description)) return need;
            return need == null ? description : description + "\n\n" + need;
        }

        private static string Marked(string text, ResearchProjectOption p)
        {
            string mark = NeedMark(p);
            return mark == null ? text : Strings.Format("research.marked", text, mark);
        }
    }
}
