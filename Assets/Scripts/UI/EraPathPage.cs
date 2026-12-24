using System.Collections.Generic;
using SimWorld.God.View;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SimWorldHost.UI
{
    /// <summary>
    /// The era's civic path (UX plan 2.5, core C2), on a framed parchment page in the middle of the screen: the age by
    /// name, what the town has taken and how long the player has to choose another, and one card per path the era
    /// offers (<see cref="EraPathView.Options"/>) with its description, what it changes (the core's own lines,
    /// <see cref="EraPathOption.Effects"/>, one per lever) and a Choose button (<see cref="GodCommands.ChooseEraPath"/>).
    /// Naming the path in force confirms it ("Keep"); a path that cannot be taken shows the core's reason in place
    /// of the button's use, and a refused answer is shown verbatim. The core's <see cref="DecisionKind.EraPath"/>
    /// decision opens it; so does the badge's path line, at any time, to read the paths (choosing is then refused
    /// by the core, in its words, once the window has closed). Under the cards, what the age opens
    /// (<see cref="EraOutlook.NewInThisEra"/>), which the new-era card would have shown had this page not replaced it.
    /// <para/>The effect lines are shown as the core words them, without a gain or cost colour: the seam does not say
    /// which way a line cuts, and guessing it here would be a second description that could drift from the core's
    /// (request <c>docs/requests/REQ_era_path_polarity.md</c>).
    /// <para/><b>Choose asks twice</b> (<see cref="UiConfirm"/>): one pick per era, so a slip ends the choosing for the
    /// whole era. Keep asks twice too, for the same reason. Once the path is settled the close button says "Close";
    /// while the choice is open it says "Decide later", since closing then leaves the choice open.
    /// </summary>
    public sealed class EraPathPage : MonoBehaviour
    {
        public const float Width = 820f;
        public const float CardGap = 12f;
        private const float ButtonHeight = 30f;

        private TextMeshProUGUI _kicker;
        private TextMeshProUGUI _age;
        private TextMeshProUGUI _window;
        private RectTransform _cards;
        private TextMeshProUGUI _opens;
        private TextMeshProUGUI _history;

        /// <summary>The "Paths taken" line as drawn, or null while closed or when there is no history.</summary>
        public string ShownHistory => Open && _history.gameObject.activeSelf ? _history.text : null;
        private TextMeshProUGUI _answer;
        private float _answerAt;
        private Button _close;
        private TextMeshProUGUI _closeLabel;
        private readonly List<string> _shownPaths = new List<string>();
        private readonly List<Button> _choose = new List<Button>();
        private readonly List<UiConfirm> _confirms = new List<UiConfirm>();

        public const string DecideLaterLabel = "Decide later";
        public const string CloseLabel = "Close";
        public const string DecideLaterTip = "Close the page. The town's path stands unless you choose another before the time runs out.";
        public const string CloseTip = "Close the page. The path stands for the era.";

        /// <summary>The close button's face: "Decide later" while the era's choice is open, "Close" once it is
        /// settled (closing then decides nothing).</summary>
        public static string CloseText(EraPathView path) => path != null && path.AwaitingChoice ? DecideLaterLabel : CloseLabel;

        /// <summary>The close button as drawn, or null with the page closed.</summary>
        public string ShownClose => Open && _closeLabel != null ? _closeLabel.text : null;

        /// <summary>A card's button face after the first press: "Confirm: take Palace economy", or "Confirm: keep
        /// Palace economy" for the path in force.</summary>
        public static string ConfirmText(EraPathOption o) => UiConfirm.ConfirmText((o.IsCurrent ? "keep " : "take ") + o.Label);

        public bool Open => gameObject.activeSelf;

        /// <summary>The age's name as drawn, or null with the page closed.</summary>
        public string ShownAge => Open ? _age.text : null;

        /// <summary>The line about the path in force and the time left, or null with the page closed.</summary>
        public string ShownWindow => Open ? _window.text : null;

        /// <summary>The paths' labels, one per card, in the core's order.</summary>
        public IReadOnlyList<string> ShownPaths => _shownPaths;

        /// <summary>Each card's Choose button, in the same order as <see cref="ShownPaths"/>.</summary>
        public IReadOnlyList<Button> ChooseButtons => _choose;

        /// <summary>The core's answer to the last Choose, or null.</summary>
        public string ShownAnswer => _answer != null && _answer.gameObject.activeSelf ? _answer.text : null;

        /// <summary>"Bronze Age" as "The Bronze Age": the page's heading.</summary>
        public static string AgeText(string eraLabel) =>
            string.IsNullOrEmpty(eraLabel) ? "A new era" : eraLabel.StartsWith("The ") ? eraLabel : "The " + eraLabel;

        /// <summary>The window line: "The town has taken Palace economy. 2 days to choose another." / "Chosen: ...".</summary>
        public static string WindowText(EraPathView path)
        {
            if (path == null) return string.Empty;
            string current = path.CurrentPathLabel ?? "no path yet";
            if (path.AwaitingChoice)
                return "The town has taken " + current + "." +
                       (string.IsNullOrEmpty(path.ChoiceTimeLeftText) ? "" : " " + path.ChoiceTimeLeftText + " to choose another; then it stands for the era.");
            return (path.ChosenByPlayer ? "You chose " : "The town took ") + current + ". It stands for the era.";
        }

        /// <summary>A card's tag line: whether it is the path in force and whether it is the town's own.</summary>
        public static string TagText(EraPathOption o)
        {
            if (o.IsCurrent && o.IsDefault) return "In force  ·  the town's own choice";
            if (o.IsCurrent) return "In force";
            return o.IsDefault ? "The town's own choice" : string.Empty;
        }

        /// <summary>The button's face: Keep for the path in force, Choose otherwise.</summary>
        public static string ButtonText(EraPathOption o) => o.IsCurrent ? "Keep this path" : "Choose";

        /// <summary>Which way each of <paramref name="o"/>'s effect lines cuts, parallel to
        /// <see cref="EraPathOption.Effects"/>: +1 a gain, -1 a cost, 0 neutral, as the core judges it
        /// (<see cref="EraPathOption.EffectLines"/>, REQ_010).</summary>
        public static IReadOnlyList<int> EffectSides(EraPathOption o)
        {
            var sides = new int[o.EffectLines.Count];
            for (int i = 0; i < sides.Length; i++) sides[i] = (int)o.EffectLines[i].Side;
            return sides;
        }

        /// <summary>The paths of the run so far, oldest first, one per era: "Bronze age · Palace economy (default)",
        /// "(default)" where the town's own pick stood. Empty when there is none.</summary>
        /// <summary>The mark before an effect line: "+" a gain, "−" a cost, a bullet otherwise.</summary>
        public static string EffectMark(int side) => side > 0 ? "+" : side < 0 ? "−" : "•";

        public static string HistoryText(IReadOnlyList<EraPathTaken> history)
        {
            if (history == null || history.Count == 0) return string.Empty;
            var text = new System.Text.StringBuilder();
            for (int i = 0; i < history.Count; i++)
            {
                if (i > 0) text.Append(";  ");
                EraPathTaken t = history[i];
                text.Append(t.EraLabel).Append(" \u00B7 ").Append(t.PathLabel);
                if (!t.ChosenByPlayer) text.Append(" (default)");
            }
            return text.ToString();
        }

        /// <summary>The effect lines as drawn: a gain (<paramref name="sides"/> +1) marked "+" in
        /// <paramref name="good"/>, a cost (-1) marked "−" in <paramref name="bad"/>, anything else (or no sides at all)
        /// with a bullet in <paramref name="ink"/>. The mark says the side as well as the colour, for a player who cannot
        /// tell the two inks apart. The words are the core's. Rich text: the label drawing it needs
        /// <c>richText</c> on.</summary>
        public static string EffectText(IReadOnlyList<string> lines, IReadOnlyList<int> sides, Color ink, Color good, Color bad)
        {
            var text = new System.Text.StringBuilder();
            for (int i = 0; i < lines.Count; i++)
            {
                if (i > 0) text.Append('\n');
                int side = sides != null && i < sides.Count ? sides[i] : 0;
                Color colour = side > 0 ? good : side < 0 ? bad : ink;
                // The core's words inside <noparse>, so nothing in them is read as a tag.
                text.Append("<color=#").Append(ColorUtility.ToHtmlStringRGB(colour)).Append('>').Append(EffectMark(side))
                    .Append("  <noparse>")
                    .Append(lines[i]).Append("</noparse></color>");
            }
            return text.ToString();
        }

        public void Build()
        {
            if (_age != null) return;
            RectTransform inner = UiStyle.DecoratePanel(gameObject, UiStyle.PanelFill, fitContent: true);
            VerticalLayoutGroup stack = UiStyle.AddVerticalStack(inner.gameObject, UiStyle.Padding * 2f, UiStyle.Spacing * 2f);
            stack.childAlignment = TextAnchor.UpperCenter;

            _kicker = UiStyle.CreateText("Kicker", inner, UiStyle.SmallSize, UiStyle.MutedInk, FontStyles.SmallCaps);
            _kicker.alignment = TextAlignmentOptions.Center;
            _kicker.text = "A new era  ·  choose its path";
            _age = UiStyle.CreateText("Age", inner, UiStyle.TitleSize + 10, UiStyle.Ink);
            _age.alignment = TextAlignmentOptions.Center;
            _window = UiStyle.CreateText("Window", inner, UiStyle.BodySize, UiStyle.Ink);
            _window.alignment = TextAlignmentOptions.Center;

            _cards = UiStyle.CreateRect("Paths", inner);
            HorizontalLayoutGroup run = UiStyle.AddHorizontalRun(_cards.gameObject, 0f, CardGap);
            run.childControlWidth = true;
            run.childControlHeight = true;
            run.childForceExpandWidth = true;
            run.childForceExpandHeight = true;

            _answer = UiStyle.CreateText("Answer", inner, UiStyle.SmallSize, UiStyle.RefusalInk);
            _answer.alignment = TextAlignmentOptions.Center;
            _answer.gameObject.SetActive(false);
            _opens = UiStyle.CreateText("Opens", inner, UiStyle.SmallSize, UiStyle.MutedInk);
            _opens.alignment = TextAlignmentOptions.Center;
            _history = UiStyle.CreateText("History", inner, UiStyle.SmallSize, UiStyle.MutedInk);
            _history.alignment = TextAlignmentOptions.Center;

            Button close = UiStyle.CreateButton("Close", inner, UiStyle.Plank, UiStyle.Plaster, out TextMeshProUGUI label);
            label.text = DecideLaterLabel;
            UiStyle.Size(close.gameObject, 180f, ButtonHeight);
            UiLever.Tag(close, Lever.CloseEraPath);
            UiTip.Set(close, DecideLaterTip);
            close.onClick.AddListener(Close);
            _close = close;
            _closeLabel = label;
            gameObject.SetActive(false);
        }

        /// <summary>Opens the page on <paramref name="era"/>'s path. False (and nothing shown) when the era offers none.</summary>
        public bool Show(EraOutlook era)
        {
            Build();
            if (era == null || era.Path == null) return false;
            _answer.gameObject.SetActive(false);
            gameObject.SetActive(true);
            Render(era);
            UiCues.Play(SimWorldHost.Audio.UiCue.Open);
            return true;
        }

        public void Close()
        {
            if (this == null || !gameObject.activeSelf) return;
            gameObject.SetActive(false);
            UiCues.Play(SimWorldHost.Audio.UiCue.Close);
        }

        /// <summary>Redraws an open page from <paramref name="era"/>: the window line every time, the cards when the
        /// paths or what can be chosen changed. Closes it when the era offers no path any more.</summary>
        public void Refresh(EraOutlook era)
        {
            if (!Open) return;
            if (era == null || era.Path == null) { Close(); return; }
            Render(era);
        }

        private string _cardsKey;

        private void Render(EraOutlook era)
        {
            EraPathView path = era.Path;
            _age.text = AgeText(era.CurrentEraLabel);
            _window.text = WindowText(path);
            _kicker.text = path.AwaitingChoice ? "A new era  ·  choose its path" : "The path of the era";
            _closeLabel.text = CloseText(path);
            UiTip.Set(_close, path.AwaitingChoice ? DecideLaterTip : CloseTip);
            string opens = EraBanner.OpensText(era.NewInThisEra);
            _opens.text = opens.Length == 0 ? string.Empty : "This era opens: " + opens.Replace("\n", "  ·  ");
            _opens.gameObject.SetActive(opens.Length > 0);
            string history = HistoryText(era.PathHistory);
            _history.text = history.Length == 0 ? string.Empty : "Paths taken: " + history;
            _history.gameObject.SetActive(history.Length > 0);

            string key = path.CurrentPathDefName + "|" + path.AwaitingChoice;
            foreach (EraPathOption o in path.Options) key += "|" + o.DefName + ":" + o.CanChoose;
            if (key == _cardsKey) return;
            _cardsKey = key;

            for (int i = _cards.childCount - 1; i >= 0; i--)
            {
                GameObject old = _cards.GetChild(i).gameObject;
                if (Application.isPlaying) Destroy(old);
                else DestroyImmediate(old);
            }
            _shownPaths.Clear();
            _choose.Clear();
            _confirms.Clear();
            foreach (EraPathOption o in path.Options) AddCard(o);
        }

        private void AddCard(EraPathOption o)
        {
            RectTransform card = UiStyle.CreateRect("Path_" + o.DefName, _cards);
            Image back = UiStyle.AddFill(card.gameObject, o.IsCurrent
                ? new Color(UiStyle.Accent.r, UiStyle.Accent.g, UiStyle.Accent.b, 0.16f)
                : new Color(UiStyle.Daub.r, UiStyle.Daub.g, UiStyle.Daub.b, 0.35f));
            back.raycastTarget = false;
            VerticalLayoutGroup stack = UiStyle.AddVerticalStack(card.gameObject, UiStyle.Padding, UiStyle.Spacing);
            stack.childAlignment = TextAnchor.UpperLeft;

            TextMeshProUGUI name = UiStyle.CreateText("Label", card, UiStyle.TitleSize + 2, UiStyle.Ink);
            name.text = o.Label;
            string tag = TagText(o);
            if (tag.Length > 0)
            {
                TextMeshProUGUI tagText = UiStyle.CreateText("Tag", card, UiStyle.SmallSize, o.IsCurrent ? UiStyle.Copper : UiStyle.MutedInk, FontStyles.SmallCaps);
                tagText.text = tag;
            }
            if (!string.IsNullOrEmpty(o.Description))
            {
                TextMeshProUGUI about = UiStyle.CreateText("About", card, UiStyle.SmallSize, UiStyle.MutedInk, FontStyles.Italic);
                about.text = o.Description;
            }
            if (o.Effects.Count > 0)
            {
                TextMeshProUGUI head = UiStyle.CreateText("ChangesHead", card, UiStyle.SmallSize, UiStyle.MutedInk, FontStyles.SmallCaps);
                head.text = "What it changes";
                TextMeshProUGUI lines = UiStyle.CreateText("Changes", card, UiStyle.SmallSize, UiStyle.Ink);
                lines.richText = true;
                lines.text = EffectText(o.Effects, EffectSides(o), UiStyle.MutedInk, UiStyle.GoodInk, UiStyle.RefusalInk);
            }

            // Pushes the button to the card's foot, so the buttons line up across cards of different lengths.
            RectTransform spring = UiStyle.CreateRect("Spring", card);
            spring.gameObject.AddComponent<LayoutElement>().flexibleHeight = 1f;

            if (!o.CanChoose && !string.IsNullOrEmpty(o.RefusalReason))
            {
                TextMeshProUGUI why = UiStyle.CreateText("Refusal", card, UiStyle.SmallSize, UiStyle.RefusalInk);
                why.text = o.RefusalReason;
            }
            Button choose = UiStyle.CreateButton("Choose", card, UiStyle.Accent, UiStyle.TimberDark, out TextMeshProUGUI face);
            face.text = ButtonText(o);
            UiStyle.Size(choose.gameObject, -1f, ButtonHeight);
            choose.interactable = o.CanChoose;
            UiLever.Tag(choose, Lever.ChooseEraPath);
            string handle = o.DefName;
            UiConfirm confirm = UiConfirm.Attach(choose, face, () => Choose(handle));
            confirm.Describe(handle, ButtonText(o), ConfirmText(o));
            UiTip.Set(choose, o.IsCurrent
                ? "Confirm the path the town has taken. One choice per era: there is no other after this. Asks twice."
                : "Take this path for the rest of the era. One choice per era: there is no other after this. Asks twice.");
            _shownPaths.Add(o.Label);
            _choose.Add(choose);
            _confirms.Add(confirm);
        }

        /// <summary>Presses the Choose on card <paramref name="index"/> and confirms, as a player who means it would.
        /// False when there is no such card or its button is greyed.</summary>
        public bool ClickChoose(int index)
        {
            if (index < 0 || index >= _confirms.Count || !_choose[index].interactable) return false;
            _confirms[index].PressAndConfirm();
            return true;
        }

        /// <summary>The face of card <paramref name="index"/>'s button as drawn, or null.</summary>
        public string ShownChoose(int index) => index >= 0 && index < _confirms.Count ? _confirms[index].ShownLabel : null;

        // The refusal under the cards goes after a few seconds (UiAnswerLine); the page closing hides it too, since
        // Show starts with it hidden.
        private void Update()
        {
            if (_answer != null && _answer.gameObject.activeSelf && UiAnswerLine.Expired(_answerAt, Time.unscaledTime))
                _answer.gameObject.SetActive(false);
        }

        /// <summary>Asks the core to take <paramref name="defName"/>; a refusal is shown in its words. On success the
        /// page shows the path standing and closes itself.</summary>
        public void Choose(string defName)
        {
            GodCommandResult result = GodCommands.ChooseEraPath(defName);
            bool done = result.Outcome == GodCommandOutcome.Done;
            UiCues.Answer(done);
            _answer.text = done ? string.Empty : result.Reason;
            _answer.gameObject.SetActive(!done && !string.IsNullOrEmpty(result.Reason));
            _answerAt = Time.unscaledTime;
            _cardsKey = null;
            GodViewSnapshot snapshot = GodViewSnapshot.Capture();
            if (snapshot.ContentLoaded) Render(snapshot.Era);
            if (done) gameObject.SetActive(false);
        }
    }
}
