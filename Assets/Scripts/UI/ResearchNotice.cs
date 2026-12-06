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
            if (labels.Count <= 3) return "Research done: " + string.Join(", ", labels);
            return "Research done: " + string.Join(", ", new List<string>(labels).GetRange(0, 3)) + " and "
                + (labels.Count - 3).ToString(System.Globalization.CultureInfo.InvariantCulture) + " more";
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

        /// <summary>A Study button's face: "Study Fire", and "Study Fire, toward the next era" on a gate of the
        /// era worked toward.</summary>
        public static string PickText(ResearchPick pick) => "Study " + pick.Label + (pick.IsEraGate ? ", toward the next era" : "");

        public void Build()
        {
            if (_text != null) return;
            RectTransform inner = UiStyle.DecoratePanel(gameObject, UiStyle.PanelFill, fitContent: true);
            UiStyle.AddVerticalStack(inner.gameObject, UiStyle.Padding, UiStyle.Spacing);
            _text = UiStyle.CreateText("Text", inner, UiStyle.BodySize, UiStyle.GoodInk, FontStyles.Bold);
            _text.alignment = TextAlignmentOptions.Center;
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

        /// <summary>Forgets the finished set: the next read is a new game's baseline.</summary>
        public void Forget()
        {
            _known = null;
            _names.Clear();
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
            if (gameObject.activeSelf && now >= _hideAt) gameObject.SetActive(false);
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
                string text = PickText(picks[i]);
                _buttons[i].GetComponentInChildren<TextMeshProUGUI>(true).text = text;
                _shownPicks.Add(text);
            }
        }

        /// <summary>Clicks the <paramref name="index"/>th Study button, as a player would.</summary>
        public void Study(int index)
        {
            if (index < 0 || index >= _pickDefs.Count) return;
            GodCommandResult result = GodCommands.SetResearchProject(_pickDefs[index]);
            _answer.text = result.Reason;
            _answer.color = result.Outcome == GodCommandOutcome.Done ? UiStyle.Ink : UiStyle.RefusalInk;
            _answer.gameObject.SetActive(true);
            ShowPicks(GodViewSnapshot.Capture());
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
