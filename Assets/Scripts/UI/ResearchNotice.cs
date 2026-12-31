using System.Collections.Generic;
using SimWorld.God.View;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace SimWorldHost.UI
{
    /// <summary>
    /// "Research done: Pottery", for a few seconds, top centre: the core's <c>ResearchFinished</c> letter
    /// (<see cref="LettersPanel.ResearchFinished"/>), shown quietly instead of as a card that interrupts. A
    /// letter that comes while the notice is up joins it ("Research done: Pottery, Weaving"). The first read of
    /// a game (a new game, a load) only learns which letters are already there. The letters stay on the Letters
    /// screen, folded into one card.
    ///
    /// <para/><b>What next.</b> Under the line, up to <see cref="MaxPicks"/> projects that can start now
    /// (<see cref="ResearchProjectOption.CanStartNow"/>), the next era's gates first and marked, each with a
    /// Study button (<see cref="GodCommands.SetResearchProject"/>, the core's answer shown verbatim). Ignoring
    /// the notice keeps whatever the core is researching.
    ///
    /// <para/><b>The pick</b> (UX 2.2, core C3). When a project finishes the scholars start the core's own choice at
    /// once, and for a while the player may change it (<see cref="ResearchOverview.AwaitingResearchPick"/>). The core
    /// lists that as a decision; its card opens this notice in pick mode (<see cref="ShowPick"/>): the scholars'
    /// choice and the time left, Keep (which confirms it), and the alternatives under it. Both answer through
    /// <see cref="GodCommands.SetResearchProject"/>. It stays up until the choice is made, the window closes, or the
    /// player closes it with its cross or Escape (<see cref="Close"/>): the scholars' choice then stands, as ignoring it
    /// would, and the next finished research brings the notice back.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ResearchNotice : MonoBehaviour
    {
        public const float ShowSeconds = 15f;
        public const float Width = 420f;
        public const int MaxPicks = 3;
        private const float ButtonHeight = 26f;

        private HashSet<string> _known;
        private readonly List<string> _names = new List<string>();
        private TextMeshProUGUI _text;
        private TextMeshProUGUI _answer;
        private float _hideAt;
        private readonly List<Button> _buttons = new List<Button>();
        private readonly List<string> _pickDefs = new List<string>();
        private readonly List<string> _shownPicks = new List<string>();
        private TextMeshProUGUI _window;
        private Button _keep;
        private string _suggested;
        private bool _pickMode;

        /// <summary>Whether the notice is up asking for the next research.</summary>
        public bool PickOpen => gameObject.activeSelf && _pickMode;

        /// <summary>The line about the scholars' choice and the time left, or null outside pick mode.</summary>
        public string ShownWindow => PickOpen ? _window.text : null;

        /// <summary>The Keep button's face, or null outside pick mode.</summary>
        public string ShownKeep => PickOpen ? _keep.GetComponentInChildren<TextMeshProUGUI>(true).text : null;

        /// <summary>The pick line without a project's days or mark: "The scholars have begun Pottery. 5 hours to change
        /// course." The notice itself draws <see cref="ResearchTerms.PickLine"/> with them.</summary>
        public static string WindowText(string suggested, string timeLeft) => ResearchTerms.PickLine(suggested, null, timeLeft);

        public string ShownNotice => _text != null && gameObject.activeSelf ? _text.text : null;

        /// <summary>The Study buttons as drawn.</summary>
        public IReadOnlyList<string> ShownPicks => _shownPicks;

        public string ShownAnswer => _answer != null && _answer.gameObject.activeSelf ? _answer.text : null;

        /// <summary>
        /// The projects named by <see cref="LettersPanel.ResearchFinished"/> letters in
        /// <paramref name="letters"/> whose ids are not in <paramref name="known"/>, oldest first;
        /// <paramref name="known"/> takes their ids. A null <paramref name="known"/> is a first read: it is
        /// filled and nothing is new.
        /// </summary>
        public static List<string> NewlyFinished(ref HashSet<string> known, IReadOnlyList<LetterView> letters)
        {
            var fresh = new List<string>();
            bool first = known == null;
            known ??= new HashSet<string>();
            foreach (LetterView l in letters)
            {
                if (l.DefName == LettersPanel.ResearchFinished && known.Add(l.LetterID) && !first) fresh.Add(LettersPanel.ResearchName(l));
            }
            return fresh;
        }

        /// <summary>The notice for the projects just finished, or null for none.</summary>
        public static string NoticeText(IReadOnlyList<string> labels)
        {
            if (labels == null || labels.Count == 0) return null;
            if (labels.Count <= 3) return Strings.Format("rnotice.done", Strings.List(labels));
            return Strings.Format("rnotice.doneMore", Strings.List(new List<string>(labels).GetRange(0, 3)),
                (labels.Count - 3).ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        /// <summary>
        /// What to study next: projects that can start now, the frontier era's gates first (in
        /// <paramref name="gates"/>' order) and then the rest in <paramref name="projects"/>' order, finished
        /// and current ones left out, at most <paramref name="max"/>.
        /// </summary>
        public static List<ResearchPick> Picks(IReadOnlyList<ResearchProjectOption> projects, IReadOnlyList<EraGateLine> gates, int max)
        {
            var picks = new List<ResearchPick>(max);
            if (gates != null)
            {
                foreach (EraGateLine g in gates)
                {
                    if (picks.Count >= max) return picks;
                    if (g.CanStartNow && !g.IsCurrent) picks.Add(new ResearchPick(g.DefName, g.Label, true));
                }
            }
            if (projects == null) return picks;
            foreach (ResearchProjectOption o in projects)
            {
                if (picks.Count >= max) break;
                if (!o.CanStartNow || o.IsFinished || o.IsCurrent || Contains(picks, o.DefName)) continue;
                picks.Add(new ResearchPick(o.DefName, o.Label, false));
            }
            return picks;
        }

        private static bool Contains(List<ResearchPick> picks, string defName)
        {
            foreach (ResearchPick p in picks) if (p.DefName == defName) return true;
            return false;
        }

        /// <summary>A Study button's face without days: "Study Fire", and "Study Fire, toward the next era" on a gate
        /// of the era worked toward. The notice draws <see cref="ResearchTerms.StudyText"/> with the days.</summary>
        public static string PickText(ResearchPick pick) => ResearchTerms.StudyText(pick.Label, pick.IsEraGate, null);

        public void Build()
        {
            if (_text != null) return;
            RectTransform inner = UiStyle.DecoratePanel(gameObject, UiStyle.PanelFill, fitContent: true);
            VerticalLayoutGroup stack = UiStyle.AddVerticalStack(inner.gameObject, UiStyle.Padding, UiStyle.Spacing);
            // Room either side for the close cross, so the centred line never runs under it.
            stack.padding.left = stack.padding.right = Mathf.RoundToInt(UiStyle.Padding + AffairsUi.CloseSize);
            UiTip.Set(AffairsUi.CornerClose(inner, Lever.CloseResearchNotice, Close, UiStyle.Ink), Strings.Get("rnotice.closeTip"));
            _text = UiStyle.CreateText("Text", inner, UiStyle.BodySize, UiStyle.GoodInk, FontStyles.Bold);
            _text.alignment = TextAlignmentOptions.Center;
            _window = UiStyle.CreateText("Window", inner, UiStyle.SmallSize, UiStyle.MutedInk);
            _window.alignment = TextAlignmentOptions.Center;
            _window.gameObject.SetActive(false);
            _keep = UiStyle.CreateButton("Keep", inner, UiStyle.Plank, UiStyle.Plaster, out TextMeshProUGUI keepLabel);
            keepLabel.fontSize = UiStyle.SmallSize;
            UiStyle.Size(_keep.gameObject, -1f, ButtonHeight);
            UiLever.Tag(_keep, Lever.SetResearchProject);
            _keep.onClick.AddListener(Keep);
            _keep.gameObject.SetActive(false);
            for (int i = 0; i < MaxPicks; i++)
            {
                int index = i; // captured per button
                Button button = UiStyle.CreateButton("Study", inner, UiStyle.Thatch, UiStyle.TimberDark, out TextMeshProUGUI label);
                label.fontSize = UiStyle.SmallSize;
                UiStyle.Size(button.gameObject, -1f, ButtonHeight);
                UiLever.Tag(button, Lever.SetResearchProject);
                button.onClick.AddListener(() => Study(index));
                button.gameObject.SetActive(false);
                _buttons.Add(button);
            }
            _answer = UiStyle.CreateText("Answer", inner, UiStyle.SmallSize, UiStyle.Ink, FontStyles.Italic);
            _answer.alignment = TextAlignmentOptions.Center;
            _answer.gameObject.SetActive(false);
            gameObject.SetActive(false);
        }

        /// <summary>Whether the notice is up (a finished research, or the pick).</summary>
        public bool Showing => gameObject.activeSelf;

        /// <summary>The cross (and Escape): closes the notice. In pick mode the scholars' choice stands; the next
        /// finished research brings the notice back.</summary>
        public void Close()
        {
            _pickMode = false;
            _names.Clear();
            // The pick's line and its Keep button go with it, or the next finished research would show them stale and a
            // press would switch the study to the old suggestion.
            if (_window != null) _window.gameObject.SetActive(false);
            if (_keep != null) _keep.gameObject.SetActive(false);
            gameObject.SetActive(false);
        }

        /// <summary>Whether the pick's Keep button is switched on (for a test: it never outlives the pick).</summary>
        public bool KeepButtonOn => _keep != null && _keep.gameObject.activeSelf;

        /// <summary>Forgets the finished set: the next read is a new game's baseline.</summary>
        public void Forget()
        {
            _known = null;
            _names.Clear();
            _pickMode = false;
            Build();
            gameObject.SetActive(false);
        }

        /// <summary>Shows any research letter in <paramref name="snapshot"/> (null: no content) not seen
        /// before, added to the notice while it is up, with what can be studied next. <paramref name="now"/> is
        /// real seconds.</summary>
        public void Render(GodViewSnapshot snapshot, float now)
        {
            Build();
            if (snapshot != null)
            {
                List<string> fresh = NewlyFinished(ref _known, snapshot.Letters);
                if (fresh.Count > 0)
                {
                    if (!gameObject.activeSelf) _names.Clear();
                    _names.AddRange(fresh);
                    _text.text = NoticeText(_names);
                    _hideAt = now + ShowSeconds;
                    _answer.gameObject.SetActive(false);
                    ShowPicks(snapshot);
                    gameObject.SetActive(true);
                }
            }
            FollowPick(snapshot, now);
            if (gameObject.activeSelf && !_pickMode && now >= _hideAt) gameObject.SetActive(false);
        }

        // The pick ends when the player has chosen or the window has closed; the answer stays a few seconds.
        private void FollowPick(GodViewSnapshot snapshot, float now)
        {
            if (!_pickMode) return;
            ResearchOverview research = snapshot?.Research;
            if (research != null && research.AwaitingResearchPick && !research.ChosenByPlayer)
            {
                _window.text = ResearchTerms.PickLine(Label(research, _suggested), Option(research, _suggested), research.ResearchPickTimeLeftText);
                return;
            }
            _pickMode = false;
            _window.gameObject.SetActive(false);
            _keep.gameObject.SetActive(false);
            foreach (Button b in _buttons) b.gameObject.SetActive(false);
            _hideAt = now + 4f;
        }

        /// <summary>Opens the notice in pick mode when the core awaits a pick: the scholars' choice under Keep and the
        /// alternatives (era gates first). False when no pick is awaited.</summary>
        public bool ShowPick(GodViewSnapshot snapshot, float now)
        {
            Build();
            ResearchOverview research = snapshot?.Research;
            if (research == null || !research.AwaitingResearchPick || research.ChosenByPlayer) return false;
            _known ??= KnownNow(snapshot);
            _pickMode = true;
            _suggested = research.SuggestedProjectDefName;
            string label = Label(research, _suggested);
            if (!gameObject.activeSelf) _names.Clear();
            _text.text = NoticeText(_names) ?? Strings.Get("rnotice.pick");
            _window.text = ResearchTerms.PickLine(label, Option(research, _suggested), research.ResearchPickTimeLeftText);
            _window.gameObject.SetActive(true);
            _keep.GetComponentInChildren<TextMeshProUGUI>(true).text = Strings.Format("rnotice.keep", label);
            _keep.gameObject.SetActive(_suggested != null);
            _answer.gameObject.SetActive(false);
            ShowPicks(snapshot);
            _hideAt = now + ShowSeconds;
            gameObject.SetActive(true);
            return true;
        }

        private static HashSet<string> KnownNow(GodViewSnapshot snapshot)
        {
            HashSet<string> known = null;
            NewlyFinished(ref known, snapshot.Letters);
            return known;
        }

        private static ResearchProjectOption Option(ResearchOverview research, string defName)
        {
            if (defName == null) return null;
            foreach (ResearchProjectOption o in research.Projects) if (o.DefName == defName) return o;
            return null;
        }

        private static string Label(ResearchOverview research, string defName)
        {
            if (defName == null) return Strings.Get("rnotice.nothing");
            foreach (ResearchProjectOption o in research.Projects) if (o.DefName == defName) return o.Label;
            return defName;
        }

        /// <summary>Keep: confirms the scholars' choice (the core answers Done and the pick ends).</summary>
        public void Keep()
        {
            if (_suggested == null) return;
            Answer(GodCommands.SetResearchProject(_suggested));
        }

        private void Answer(GodCommandResult result)
        {
            UiCues.Answer(result.Outcome == GodCommandOutcome.Done);
            _answer.text = result.Reason;
            _answer.color = result.Outcome == GodCommandOutcome.Done ? UiStyle.Ink : UiStyle.RefusalInk;
            _answer.gameObject.SetActive(true);
            GodViewSnapshot now = GodViewSnapshot.Capture();
            if (_pickMode) FollowPick(now, Time.unscaledTime);
            else ShowPicks(now);
        }

        private void ShowPicks(GodViewSnapshot snapshot)
        {
            List<ResearchPick> picks = Picks(snapshot.Research.Projects, snapshot.Era.MissingGates, MaxPicks);
            _pickDefs.Clear();
            _shownPicks.Clear();
            for (int i = 0; i < _buttons.Count; i++)
            {
                bool on = i < picks.Count;
                _buttons[i].gameObject.SetActive(on);
                if (!on) continue;
                _pickDefs.Add(picks[i].DefName);
                ResearchProjectOption option = Option(snapshot.Research, picks[i].DefName);
                string text = ResearchTerms.StudyText(picks[i].Label, picks[i].IsEraGate, option);
                _buttons[i].GetComponentInChildren<TextMeshProUGUI>(true).text = text;
                UiTip.Set(_buttons[i], ResearchTerms.StudyTip(option?.Description, option));
                _shownPicks.Add(text);
            }
        }

        /// <summary>Clicks the <paramref name="index"/>th Study button, as a player would.</summary>
        public void Study(int index)
        {
            if (index < 0 || index >= _pickDefs.Count) return;
            Answer(GodCommands.SetResearchProject(_pickDefs[index]));
        }
    }

    /// <summary>One project the research notice offers: its handle, its name, and whether it gates the next era.</summary>
    public readonly struct ResearchPick
    {
        public ResearchPick(string defName, string label, bool isEraGate)
        {
            DefName = defName;
            Label = label;
            IsEraGate = isEraGate;
        }

        public string DefName { get; }
        public string Label { get; }
        public bool IsEraGate { get; }
    }
}
