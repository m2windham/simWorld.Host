using System;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace SimWorldHost.UI
{
    /// <summary>
    /// The guide for a player's first minutes (UX plan 1.3), top centre under the decision card: one step at a time,
    /// each with the button that does it, and each ticked off when the player has done it their own way (the shell
    /// reads that, <see cref="State"/>): select a citizen, open Build, mark a zone, pick research, set the speed. "Skip
    /// step" moves on; "Skip guide" closes it. Where it got to is kept per user (<see cref="HostOptions.GuideStep"/>),
    /// and once finished or skipped it is not shown again (<see cref="HostOptions.FirstStepsDone"/>). Every button is a
    /// lever the HUD already has.
    /// </summary>
    public sealed class FirstSteps : MonoBehaviour
    {
        public const float Width = 460f;
        private const float ButtonWidth = 104f;
        private const float ButtonHeight = 26f;

        /// <summary>What the player has done so far, as the shell sees it at each refresh.</summary>
        public struct State
        {
            public bool CitizenSelected;
            public bool BuildOpen;
            public int ZonesMarked;
            public string ResearchProject;
            public bool Running;
        }

        /// <summary>The steps, in order: what to do, the button that does it, and its lever.</summary>
        public static readonly (string text, string button, Lever lever)[] Steps =
        {
            ("Click one of your people on the map to see who they are and how they feel.", "Show me", Lever.FocusCitizen),
            ("Open Build: what you can raise, mark and order. Edicts sit above it.", "Build", Lever.ShowBuild),
            ("Mark a stockpile: choose Stockpile, then drag a rectangle on open ground.", "Stockpile", Lever.MarkStockpile),
            ("Choose what your people research next. The card under the clock names what the next era still needs.", "Research", Lever.ViewResearch),
            ("Press Play, or keys 1–5, to set the pace. Space pauses.", "Play", Lever.TickRate),
        };

        private TextMeshProUGUI _kicker;
        private TextMeshProUGUI _text;
        private Button _act;
        private TextMeshProUGUI _actLabel;
        private Action[] _actions;
        private int _step = -1;
        private int _zonesAtStep;
        private string _researchAtStep;

        /// <summary>The step showing, 0-based.</summary>
        public int Step => _step < 0 ? HostOptions.GuideStep : _step;

        /// <summary>The step's line as shown.</summary>
        public string ShownLine => _text != null ? _text.text : null;

        /// <summary>The small-capitals line: "First steps · 2 of 5".</summary>
        public static string KickerText(int step) => "First steps  ·  " + (step + 1) + " of " + Steps.Length;

        /// <summary>Whether the card belongs on screen: the open settlement's map in view (no register screen over
        /// it), the player not <paramref name="reading"/> the inspector or a citizen's panel (it sat over them), and
        /// the guide not finished or skipped.</summary>
        public static bool ShowsFor(bool mapInView, bool done, bool reading = false) => mapInView && !done && !reading;

        /// <summary>Whether <paramref name="state"/> has done step <paramref name="step"/>, against what stood when
        /// the step began (<paramref name="zonesAtStep"/>, <paramref name="researchAtStep"/>).</summary>
        public static bool IsDone(int step, State state, int zonesAtStep, string researchAtStep) => step switch
        {
            0 => state.CitizenSelected,
            1 => state.BuildOpen,
            2 => state.ZonesMarked > zonesAtStep,
            3 => state.ResearchProject != null && state.ResearchProject != researchAtStep,
            4 => state.Running,
            _ => true,
        };

        /// <summary>Builds the card inside this GameObject's rect. Idempotent.</summary>
        public void Build()
        {
            if (_text != null) return;
            UiStyle.DecorateCard(gameObject, fitContent: true);
            var stack = GetComponent<VerticalLayoutGroup>();
            int pad = Mathf.RoundToInt(UiStyle.Padding * 1.5f);
            stack.padding = new RectOffset(pad, pad, Mathf.RoundToInt(UiStyle.Padding), Mathf.RoundToInt(UiStyle.Padding));

            _kicker = UiStyle.CreateText("Kicker", transform, UiStyle.SmallSize, UiStyle.AccentInk, FontStyles.Bold | FontStyles.UpperCase);
            _kicker.characterSpacing = 4f;
            _text = UiStyle.CreateText("Text", transform, UiStyle.SmallSize, UiStyle.CardInk);

            RectTransform row = UiStyle.CreateRect("Actions", transform);
            HorizontalLayoutGroup run = UiStyle.AddHorizontalRun(row.gameObject, 0f, UiStyle.Spacing);
            run.childForceExpandWidth = false;
            run.childAlignment = TextAnchor.MiddleLeft;
            UiStyle.Size(row.gameObject, -1f, ButtonHeight);
            _act = UiStyle.CreateButton("Act", row, UiStyle.Accent, UiStyle.TimberDark, out _actLabel);
            _actLabel.fontSize = UiStyle.SmallSize;
            UiStyle.Size(_act.gameObject, ButtonWidth, ButtonHeight);
            UiLever.Tag(_act, Steps[0].lever);
            _act.onClick.AddListener(() => Click(Step));
            UiStyle.Size(UiStyle.CreateRect("Gap", row).gameObject, -1f, -1f).flexibleWidth = 1f;
            Button next = UiStyle.CreateButton("Next", row, new Color(1f, 1f, 1f, 0.10f), UiStyle.CardInk, out TextMeshProUGUI nextLabel);
            nextLabel.text = "Skip step";
            nextLabel.fontSize = UiStyle.SmallSize;
            UiStyle.Size(next.gameObject, 84f, ButtonHeight);
            UiLever.Tag(next, Lever.CloseFirstSteps);
            next.onClick.AddListener(SkipStep);
            Button close = UiStyle.CreateButton("Close", row, new Color(1f, 1f, 1f, 0.10f), UiStyle.CardInk, out TextMeshProUGUI closeLabel);
            closeLabel.text = "Skip guide";
            closeLabel.fontSize = UiStyle.SmallSize;
            UiStyle.Size(close.gameObject, 88f, ButtonHeight);
            UiLever.Tag(close, Lever.CloseFirstSteps);
            close.onClick.AddListener(Close);
            Show(HostOptions.GuideStep, default);
        }

        /// <summary>Hands the card what each step's button does, in <see cref="Steps"/> order.</summary>
        public void Bind(params Action[] actions) => _actions = actions;

        /// <summary>Presses step <paramref name="step"/>'s button, as a player would.</summary>
        public void Click(int step)
        {
            if (_actions != null && step >= 0 && step < _actions.Length) _actions[step]?.Invoke();
        }

        /// <summary>Ticks off the step showing if <paramref name="state"/> has done it, moving on (and closing after the
        /// last). True when that moved the guide.</summary>
        public bool Follow(State state)
        {
            Build();
            if (HostOptions.FirstStepsDone) return false;
            if (_step < 0) Show(HostOptions.GuideStep, state);
            _last = state;
            if (!IsDone(_step, state, _zonesAtStep, _researchAtStep)) return false;
            Advance(state);
            return true;
        }

        /// <summary>Skip step: on to the next, as if it were done.</summary>
        public void SkipStep() => Advance(_last);

        private State _last;

        private void Advance(State state)
        {
            int next = Step + 1;
            if (next >= Steps.Length) { Close(); return; }
            HostOptions.GuideStep = next;
            Show(next, state);
        }

        private void Show(int step, State state)
        {
            _step = Mathf.Clamp(step, 0, Steps.Length - 1);
            _last = state;
            _zonesAtStep = state.ZonesMarked;
            _researchAtStep = state.ResearchProject;
            _kicker.text = KickerText(_step);
            _text.text = Steps[_step].text;
            _actLabel.text = Steps[_step].button;
            UiLever.Tag(_act, Steps[_step].lever);
        }

        /// <summary>Closes the guide for good.</summary>
        public void Close()
        {
            HostOptions.FirstStepsDone = true;
            gameObject.SetActive(false);
        }
    }
}
