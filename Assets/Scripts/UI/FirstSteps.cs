using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace SimWorldHost.UI
{
    /// <summary>
    /// A short card for a player's first minutes, top centre under the alerts: the three levers that steer a
    /// settlement, each with the button that opens it (the edict drawer, the Research screen, the era panel and
    /// its gates). Playtest 4's new player found none of them on their own. Closed for good with Close
    /// (<see cref="HostOptions.FirstStepsDone"/>); while it shows, the research notice sits under it.
    /// </summary>
    public sealed class FirstSteps : MonoBehaviour
    {
        public const float Width = 460f;
        private const float ButtonWidth = 96f;
        private const float ButtonHeight = 26f;

        /// <summary>The card's lines, top to bottom, each with its button's label and lever.</summary>
        public static readonly (string text, string button, Lever lever)[] Steps =
        {
            ("Issue an edict: it sets what everyone works at for days.", "Edicts", Lever.ShowEdicts),
            ("Choose what your people study next.", "Research", Lever.ViewResearch),
            ("The era on the top bar lists what the next age still needs.", "Next era", Lever.ViewEra),
        };

        private readonly List<Button> _buttons = new List<Button>();
        private readonly List<string> _lines = new List<string>();
        private Action[] _actions;

        /// <summary>The lines on the card, top to bottom.</summary>
        public IReadOnlyList<string> ShownLines => _lines;

        /// <summary>Whether the card belongs on screen: the open settlement's map in view (no register screen over
        /// it), the player not <paramref name="reading"/> the inspector or a citizen's panel (it sat over them), and
        /// the card not closed before.</summary>
        public static bool ShowsFor(bool mapInView, bool done, bool reading = false) => mapInView && !done && !reading;

        /// <summary>Builds the card inside this GameObject's rect. Idempotent.</summary>
        public void Build()
        {
            if (_buttons.Count > 0) return;
            RectTransform inner = UiStyle.DecoratePanel(gameObject, UiStyle.PanelFill, fitContent: true);
            UiStyle.AddVerticalStack(inner.gameObject, 0f, 0f);

            RectTransform header = UiStyle.CreateRect("Header", inner);
            UiStyle.AddFill(header.gameObject, UiStyle.Trim);
            HorizontalLayoutGroup run = UiStyle.AddHorizontalRun(header.gameObject, UiStyle.Padding, UiStyle.Padding);
            run.childForceExpandWidth = false;
            UiStyle.Size(header.gameObject, -1f, 26f);
            TextMeshProUGUI title = UiStyle.CreateText("Title", header, UiStyle.TitleSize, UiStyle.HeaderInk, FontStyles.Bold);
            title.text = "First steps";
            UiStyle.Size(title.gameObject, -1f, -1f).flexibleWidth = 1f;
            Button close = UiStyle.CreateButton("Close", header, UiStyle.Daub, UiStyle.Ink, out TextMeshProUGUI closeLabel);
            closeLabel.text = "Got it";
            closeLabel.fontSize = UiStyle.SmallSize;
            UiStyle.Size(close.gameObject, 72f, 22f);
            UiLever.Tag(close, Lever.CloseFirstSteps);
            close.onClick.AddListener(Close);

            RectTransform body = UiStyle.CreateRect("Body", inner);
            UiStyle.AddVerticalStack(body.gameObject, UiStyle.Padding, UiStyle.Spacing);
            for (int i = 0; i < Steps.Length; i++)
            {
                RectTransform row = UiStyle.CreateRect("Step" + i, body);
                HorizontalLayoutGroup line = UiStyle.AddHorizontalRun(row.gameObject, 0f, UiStyle.Padding);
                line.childForceExpandWidth = false;
                line.childAlignment = TextAnchor.MiddleLeft;
                TextMeshProUGUI text = UiStyle.CreateText("Text", row, UiStyle.SmallSize, UiStyle.Ink);
                text.text = Steps[i].text;
                UiStyle.Size(text.gameObject, -1f, -1f).flexibleWidth = 1f;
                _lines.Add(Steps[i].text);
                Button button = UiStyle.CreateButton("Open", row, UiStyle.Thatch, UiStyle.TimberDark, out TextMeshProUGUI label);
                label.text = Steps[i].button;
                label.fontSize = UiStyle.SmallSize;
                UiStyle.Size(button.gameObject, ButtonWidth, ButtonHeight);
                UiLever.Tag(button, Steps[i].lever);
                int step = i;
                button.onClick.AddListener(() => Click(step));
                _buttons.Add(button);
            }
        }

        /// <summary>Hands the card what each step's button does, in <see cref="Steps"/> order.</summary>
        public void Bind(params Action[] actions) => _actions = actions;

        /// <summary>Presses step <paramref name="step"/>'s button, as a player would.</summary>
        public void Click(int step)
        {
            if (_actions != null && step >= 0 && step < _actions.Length) _actions[step]?.Invoke();
        }

        /// <summary>Closes the card for good.</summary>
        public void Close()
        {
            HostOptions.FirstStepsDone = true;
            gameObject.SetActive(false);
        }
    }
}
