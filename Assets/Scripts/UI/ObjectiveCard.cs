using System.Collections.Generic;
using System.Globalization;
using SimWorld.God.View;
using SimWorldHost.Audio;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SimWorldHost.UI
{
    /// <summary>
    /// The pinned objective under the clock: the next era and how far toward it, and the next step, in the core's
    /// own words (<see cref="EraOutlook"/>): "Reach Classical: 2 of 5  ·  Next: Writing". When that step is a gate
    /// the settlement can start now, a Study button asks <see cref="GodCommands.SetResearchProject"/> for it, and a
    /// refusal is shown in the core's words until the next render. Hidden at the last era. Answers the player's
    /// standing question, "what do I do next?"
    /// </summary>
    public sealed class ObjectiveCard : MonoBehaviour
    {
        public const float Width = 250f;
        public const float Height = 56f;
        public const float StudyWidth = 64f;

        private TextMeshProUGUI _goal;
        private TextMeshProUGUI _line;
        private Button _study;
        private string _studyDef;

        /// <summary>Both lines as one: "Reach Classical: 2 of 5  ·  Next: Writing".</summary>
        public string ShownLine => _line == null ? null : _goal.text + "  ·  " + _line.text;

        /// <summary>The hover on the next step: the core's whole line for an unmet condition, else null.</summary>
        public string ShownStepTip => _line == null ? null : UiTip.Of(_line);

        /// <summary>The gate Study would start, or null when the button is hidden.</summary>
        public string StudyTarget => _study != null && _study.gameObject.activeSelf ? _studyDef : null;

        /// <summary>The line: "Reach Classical: 2 of 5  ·  Next: Writing" (no Next part when there is none).</summary>
        public static string ObjectiveText(string nextEra, int done, int total, string next)
        {
            string text = "Reach " + nextEra + ": " + done.ToString(CultureInfo.InvariantCulture) + " of "
                + total.ToString(CultureInfo.InvariantCulture) + " done";
            return string.IsNullOrEmpty(next) ? text : text + "  ·  Next: " + next;
        }

        /// <summary>The next step toward <paramref name="era"/>'s next era: the gate being studied, else the first
        /// that can start now (its handle in <paramref name="study"/>), else the first missing gate and what it
        /// needs, else the first unmet condition's own text. Null when nothing is left.</summary>
        public static string NextStep(EraOutlook era, out string study) => NextStep(era, out study, out _);

        /// <summary>As <see cref="NextStep(EraOutlook, out string)"/>, but an unmet condition is named by its short
        /// label ("Half the people under a roof") and its whole line, in the core's words with what holds it up and
        /// the lever that starts it, comes back in <paramref name="tip"/> for the hover. The card is one line 250
        /// wide: the whole line there ends in an ellipsis before the lever, the one part the player can act on.</summary>
        public static string NextStep(EraOutlook era, out string study, out string tip)
        {
            study = null;
            tip = null;
            IReadOnlyList<EraGateLine> gates = era.MissingGates;
            if (gates != null)
            {
                foreach (EraGateLine g in gates)
                    if (g.IsCurrent) return g.Label + " (studying, " + ResearchPanel.Percent(g.ProgressPercent) + ")";
                foreach (EraGateLine g in gates)
                    if (g.CanStartNow) { study = g.DefName; return g.Label; }
                if (gates.Count > 0)
                {
                    EraGateLine first = gates[0];
                    return first.LockedBehind != null && first.LockedBehind.Count > 0
                        ? first.Label + " (needs " + first.LockedBehind[0] + ")"
                        : first.Label;
                }
            }
            if (era.Conditions != null)
                foreach (EraConditionLine c in era.Conditions)
                    if (!c.IsMet) return ObjectiveStep.Condition(c.Label, c.Text, out tip);
            return null;
        }

        public void Build()
        {
            if (_line != null) return;
            UiStyle.DecorateCard(gameObject, fitContent: false);
            UiStyle.AddVerticalStack(gameObject, UiStyle.Padding * 0.5f, 0f).padding.left = Mathf.RoundToInt(UiStyle.Padding);
            _goal = UiStyle.CreateText("Goal", transform, UiStyle.SmallSize, UiStyle.AccentInk, FontStyles.Bold);
            _goal.textWrappingMode = TextWrappingModes.NoWrap;
            _goal.overflowMode = TextOverflowModes.Ellipsis;
            UiStyle.Size(_goal.gameObject, -1f, 20f);
            RectTransform row = UiStyle.CreateRect("Next", transform);
            HorizontalLayoutGroup run = UiStyle.AddHorizontalRun(row.gameObject, 0f, UiStyle.Spacing);
            run.childAlignment = TextAnchor.MiddleLeft;
            UiStyle.Size(row.gameObject, -1f, Height - 20f - UiStyle.Padding);
            _line = UiStyle.CreateText("Line", row, UiStyle.SmallSize, UiStyle.CardInk);
            _line.textWrappingMode = TextWrappingModes.NoWrap;
            _line.overflowMode = TextOverflowModes.Ellipsis;
            _line.alignment = TextAlignmentOptions.MidlineLeft;
            UiStyle.Size(_line.gameObject, -1f, 24f).flexibleWidth = 1f;
            _study = UiStyle.CreateButton("Study", row, UiStyle.Accent, UiStyle.TimberDark, out TextMeshProUGUI label);
            label.text = "Study";
            label.fontSize = UiStyle.SmallSize;
            UiStyle.Size(_study.gameObject, StudyWidth, 24f);
            UiLever.Tag(_study, Lever.SetResearchProject);
            _study.onClick.AddListener(Study);
            gameObject.SetActive(false);
        }

        /// <summary>Shows the objective for <paramref name="era"/> (null hides it). True when that changed whether
        /// the card shows.</summary>
        public bool Render(EraOutlook era, ResearchOverview research = null)
        {
            Build();
            bool was = gameObject.activeSelf;
            bool show = era != null && era.NextEraLabel != null;
            gameObject.SetActive(show);
            if (!show) return was;

            string next = NextStep(era, out _studyDef, out string tip);
            int done, total;
            // One count, the same as the era panel's: the research it needs and its goals together.
            done = era.GatesFinished;
            total = era.GatesTotal;
            if (era.Conditions != null)
                foreach (EraConditionLine c in era.Conditions) { total++; if (c.IsMet) done++; }
            _goal.text = ObjectiveText(era.NextEraLabel, done, total, null);
            _line.text = next == null ? "Everything it needs is done." : "Next: " + next;
            _line.color = UiStyle.CardInk;
            UiTip.Set(_line, tip);
            _study.gameObject.SetActive(_studyDef != null);
            if (_studyDef != null) UiTip.Set(_study, DescriptionOf(research, _studyDef));
            UiTip.Set(_goal, "The next era, and how many of the things it needs are done: its research and its goals. Click the settlement name at the top left for the whole list.");
            return !was;
        }

        // A project's own description, in the core's words; null when it has none.
        private static string DescriptionOf(ResearchOverview research, string defName)
        {
            if (research == null) return null;
            foreach (ResearchProjectOption o in research.Projects) if (o.DefName == defName) return o.Description;
            return null;
        }

        /// <summary>Study: asks the core to research the step's gate; a refusal shows its reason on the line.</summary>
        public void Study()
        {
            if (_studyDef == null) return;
            GodCommandResult result = GodCommands.SetResearchProject(_studyDef);
            if (result.Outcome == GodCommandOutcome.Done)
            {
                UiCues.Play(UiCue.Confirm);
                _study.gameObject.SetActive(false);
                return;
            }
            UiCues.Play(UiCue.Refuse);
            _line.text = result.Reason;
            _line.color = UiStyle.CardBad;
        }
    }
}
