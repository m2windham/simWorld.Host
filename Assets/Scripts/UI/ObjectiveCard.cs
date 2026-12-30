using System.Collections.Generic;
using SimWorld.God.View;
using SimWorldHost.Audio;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SimWorldHost.UI
{
    /// <summary>
    /// The pinned objective under the clock: the next era and how far toward it, and the next step, in the core's
    /// own words (<see cref="EraOutlook"/>): "Toward Classical: 43%  ·  Next: Writing". When that step is a gate
    /// the settlement can start now, a Study button asks <see cref="GodCommands.SetResearchProject"/> for it, and a
    /// refusal is shown in the core's words for <see cref="RefusalSeconds"/> or until the next click. Hidden at the
    /// last era. Answers the player's standing question, "what do I do next?"
    ///
    /// <para/><b>One reading of progress.</b> The card's head is the era panel's own head, "Toward Classical: 43%",
    /// from the same <see cref="EraOutlook.Progress"/> the ring at the top left fills by, and its hover is the era
    /// panel's whole line (<see cref="EraPanel.ProgressText"/>). Until the UX review of 2026-12-22 it counted
    /// "3 of 8 done" by itself beside a ring reading 43%, and the two seemed to disagree.
    ///
    /// <para/><b>Click it for the whole list.</b> A click on the card (not on Study) raises <see cref="Opened"/>,
    /// which the shell answers by opening the era panel, the same one the badge at the top left opens.
    ///
    /// <para/><b>Closing it.</b> Its cross puts it aside until the next step changes (<see cref="StepKey"/>): another
    /// era worked toward, another gate or goal named. A gate's percent going up is not a new step.
    /// </summary>
    public sealed class ObjectiveCard : MonoBehaviour
    {
        public const float Width = 250f;

        /// <summary>The card's height at 100% text.</summary>
        public const float BaseHeight = 56f;

        /// <summary>The card's height at the text size in force: its two lines grow with the text
        /// (<see cref="UiStyle.TextScale"/>), and so does the card, or the head goes blank (DougPC, PR 87).</summary>
        public static float Height => HeightAt(UiStyle.TextScale);

        /// <summary>The card's height at text scale <paramref name="scale"/>, never below its 100% height.</summary>
        public static float HeightAt(float scale) => Mathf.Round(BaseHeight * Mathf.Max(1f, scale));
        public const float StudyWidth = 64f;

        /// <summary>How long a refusal of Study stays on the card, in real seconds, unless the card is clicked first.
        /// The card redraws twice a second; before, the refusal was gone before it could be read.</summary>
        public const float RefusalSeconds = 4f;

        /// <summary>The card's hover after the era panel's line: what a click does.</summary>
        public static string ClickHint => Strings.Get("objective.clickHint");

        /// <summary>The card's step line when nothing is left for the next era.</summary>
        public static string DoneText => Strings.Get("objective.done");

        /// <summary>A click on the card's body: the shell opens the era panel.</summary>
        public event System.Action Opened;

        /// <summary>The clock refusals are held by: real seconds. A test sets its own.</summary>
        public System.Func<float> Clock = () => Time.unscaledTime;

        private string _refusal;
        private float _refusedAt = float.NegativeInfinity;
        private UiTip _cardTip;

        private readonly CardAside _aside = new CardAside();
        private string _key;

        /// <summary>The key the card was closed on, or null while it is not closed.</summary>
        public string ClosedOn => _aside.Closed;

        private TextMeshProUGUI _goal;
        private TextMeshProUGUI _line;
        private Button _study;
        private string _studyDef;

        /// <summary>Both lines as one: "Toward Classical: 43%  ·  Next: Writing".</summary>
        public string ShownLine => _line == null ? null : _goal.text + "  ·  " + _line.text;

        /// <summary>The hover on the next step: the core's whole line for an unmet condition, else null.</summary>
        public string ShownStepTip => _line == null ? null : UiTip.Of(_line);

        /// <summary>The gate Study would start, or null when the button is hidden.</summary>
        public string StudyTarget => _study != null && _study.gameObject.activeSelf ? _studyDef : null;

        /// <summary>The card's hover: the era panel's progress line, word for word, then what a click does.</summary>
        public string ShownTip => _cardTip != null ? _cardTip.Text : null;

        /// <summary>The line: "Next era: Classical 43%  ·  Next: Writing" (no Next part when there is none). Its head is
        /// the era panel's (<see cref="EraPanel.ProgressText"/> begins with it) and its percent the ring's.</summary>
        public static string ObjectiveText(string nextEra, float progress, string next)
        {
            string text = EraPanel.NextEraText(nextEra, progress);
            return string.IsNullOrEmpty(next) ? text : Strings.Format("objective.withNext", text, next);
        }

        /// <summary>The card's hover for <paramref name="era"/>: the era panel's own progress line, research and goals
        /// counted as it counts them, then <see cref="ClickHint"/>.</summary>
        public static string ProgressTip(EraOutlook era)
        {
            int met = 0, goals = 0;
            if (era.Conditions != null)
                foreach (EraConditionLine c in era.Conditions) { goals++; if (c.IsMet) met++; }
            return EraPanel.ProgressText(era.NextEraLabel, era.Progress, era.GatesFinished, era.GatesTotal, met, goals)
                + "\n" + ClickHint;
        }

        /// <summary>Whether a refusal shown at <paramref name="refusedAt"/> is still up at <paramref name="now"/>.</summary>
        public static bool HoldsRefusal(float refusedAt, float now) => now - refusedAt < RefusalSeconds;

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
                    if (g.IsCurrent) return g.Label + " (" + ResearchPanel.Percent(g.ProgressPercent) + ")";
                foreach (EraGateLine g in gates)
                    if (g.CanStartNow) { study = g.DefName; return g.Label; }
                if (gates.Count > 0)
                {
                    EraGateLine first = gates[0];
                    return first.LockedBehind != null && first.LockedBehind.Count > 0
                        ? Strings.Format("objective.needs", first.Label, first.LockedBehind[0])
                        : first.Label;
                }
            }
            if (era.Conditions != null)
                foreach (EraConditionLine c in era.Conditions)
                    if (!c.IsMet) return ObjectiveStep.Condition(c.Label, c.Text, out tip);
            return null;
        }

        /// <summary>What the card names, as one key: the era worked toward and the gate or goal of its next step.</summary>
        public static string StepKey(EraOutlook era)
        {
            if (era == null || era.NextEraLabel == null) return null;
            string step = string.Empty;
            IReadOnlyList<EraGateLine> gates = era.MissingGates;
            if (gates != null)
            {
                foreach (EraGateLine g in gates) if (g.IsCurrent) { step = "study:" + g.DefName; break; }
                if (step.Length == 0) foreach (EraGateLine g in gates) if (g.CanStartNow) { step = "ready:" + g.DefName; break; }
                if (step.Length == 0 && gates.Count > 0) step = "gate:" + gates[0].DefName;
            }
            if (step.Length == 0 && era.Conditions != null)
                foreach (EraConditionLine c in era.Conditions) if (!c.IsMet) { step = "goal:" + c.Label; break; }
            return era.NextEraLabel + "|" + step;
        }

        /// <summary>The cross: puts the card aside until the next step changes.</summary>
        public void Close()
        {
            if (_key == null) return;
            _aside.Close(_key);
            gameObject.SetActive(false);
        }

        /// <summary>Another game: nothing is put aside.</summary>
        public void Forget() => _aside.Forget();

        public void Build()
        {
            if (_line != null) return;
            UiStyle.DecorateCard(gameObject, fitContent: false);
            // The card's body is a button to the era panel; Study, inside it, takes its own clicks.
            Button body = gameObject.AddComponent<Button>();
            UiStyle.Voice(body);
            body.transition = Selectable.Transition.None;
            UiLever.Tag(body, Lever.ViewEra);
            body.onClick.AddListener(Open);
            _cardTip = UiTip.Set(this, null);
            VerticalLayoutGroup stack = UiStyle.AddVerticalStack(gameObject, UiStyle.Padding * 0.5f, 0f);
            stack.padding.left = Mathf.RoundToInt(UiStyle.Padding);
            // The cross sits in the top right corner, beside the goal line, which stops short of it.
            stack.padding.right = Mathf.RoundToInt(UiStyle.Padding * 0.5f + AffairsUi.CloseSize);
            UiTip.Set(AffairsUi.CornerClose(transform, Lever.HideObjective, Close, UiStyle.CardInk, 2f), Strings.Get("objective.closeTip"));
            _goal = UiStyle.CreateText("Goal", transform, UiStyle.SmallSize, UiStyle.AccentInk, FontStyles.Bold);
            _goal.textWrappingMode = TextWrappingModes.NoWrap;
            _goal.overflowMode = TextOverflowModes.Ellipsis;
            UiStyle.SizeWithText(_goal.gameObject, -1f, 20f);
            RectTransform row = UiStyle.CreateRect("Next", transform);
            HorizontalLayoutGroup run = UiStyle.AddHorizontalRun(row.gameObject, 0f, UiStyle.Spacing);
            run.childAlignment = TextAnchor.MiddleLeft;
            UiStyle.SizeWithText(row.gameObject, -1f, BaseHeight - 20f - UiStyle.Padding);
            _line = UiStyle.CreateText("Line", row, UiStyle.SmallSize, UiStyle.CardInk);
            _line.textWrappingMode = TextWrappingModes.NoWrap;
            _line.overflowMode = TextOverflowModes.Ellipsis;
            _line.alignment = TextAlignmentOptions.MidlineLeft;
            UiStyle.SizeWithText(_line.gameObject, -1f, 24f).flexibleWidth = 1f;
            _study = UiStyle.CreateButton("Study", row, UiStyle.Accent, UiStyle.TimberDark, out TextMeshProUGUI label);
            label.text = Strings.Get("objective.study");
            label.fontSize = UiStyle.SmallSize;
            UiStyle.SizeWithText(_study.gameObject, StudyWidth, 24f);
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
            // Read only with an era in hand: a page over the map hides the card with a null era, and that is not the
            // step going away.
            if (show)
            {
                _key = StepKey(era);
                show = _aside.Shows(_key);
            }
            gameObject.SetActive(show);
            if (!show) return was;

            string next = NextStep(era, out _studyDef, out string tip);
            _goal.text = ObjectiveText(era.NextEraLabel, era.Progress, null);
            // The head has no hover of its own: the card's, the era panel's line and what a click does, covers it.
            _cardTip.Text = ProgressTip(era);
            if (_refusal != null && HoldsRefusal(_refusedAt, Clock()))
            {
                // A refusal stays up to be read; the step under it is the same one Study was refused for.
                _line.text = _refusal;
                _line.color = UiStyle.CardBad;
                UiTip.Set(_line, _refusal);
            }
            else
            {
                _refusal = null;
                _line.text = next == null ? DoneText : Strings.Format("objective.next", next);
                _line.color = UiStyle.CardInk;
                UiTip.Set(_line, tip);
            }
            _study.gameObject.SetActive(_studyDef != null);
            if (_studyDef != null) UiTip.Set(_study, DescriptionOf(research, _studyDef));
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
            ShowRefusal(result.Reason);
        }

        /// <summary>Puts a refusal on the line, in the core's words, for <see cref="RefusalSeconds"/>.</summary>
        public void ShowRefusal(string reason)
        {
            Build();
            _refusal = reason;
            _refusedAt = Clock();
            _line.text = reason;
            _line.color = UiStyle.CardBad;
            UiTip.Set(_line, reason);
        }

        /// <summary>A click on the card: clears a refusal and asks the shell for the era panel (<see cref="Opened"/>).</summary>
        public void Open()
        {
            _refusal = null;
            Opened?.Invoke();
        }
    }
}
