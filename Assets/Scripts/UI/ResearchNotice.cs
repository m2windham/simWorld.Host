using System.Collections.Generic;
using SimWorld.God.View;
using UnityEngine;
using UnityEngine.UI;

namespace SimWorldHost.UI
{
    /// <summary>
    /// "Research done: Pottery", for a few seconds, top centre: the core's <c>ResearchFinished</c> letter
    /// (<see cref="LettersPanel.ResearchFinished"/>), shown quietly instead of as a card that interrupts. A
    /// letter that comes while the notice is up joins it ("Research done: Pottery, Weaving"). The first read of
    /// a game (a new game, a load) only learns which letters are already there. A read, not a lever: there is
    /// nothing to click; the letters stay on the Letters screen, folded into one card.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ResearchNotice : MonoBehaviour
    {
        public const float ShowSeconds = 10f;
        public const float Width = 420f;

        private HashSet<string> _known;
        private readonly List<string> _names = new List<string>();
        private Text _text;
        private float _hideAt;

        public string ShownNotice => _text != null && gameObject.activeSelf ? _text.text : null;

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

        public void Build()
        {
            if (_text != null) return;
            RectTransform inner = UiStyle.DecoratePanel(gameObject, UiStyle.PanelFill, fitContent: true);
            UiStyle.AddVerticalStack(inner.gameObject, UiStyle.Padding, 0f);
            _text = UiStyle.CreateText("Text", inner, UiStyle.BodySize, UiStyle.GoodInk, FontStyle.Bold);
            _text.alignment = TextAnchor.MiddleCenter;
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

        /// <summary>Shows any research letter in <paramref name="letters"/> not seen before, added to the
        /// notice while it is up. <paramref name="now"/> is real seconds.</summary>
        public void Render(IReadOnlyList<LetterView> letters, float now)
        {
            Build();
            if (letters != null)
            {
                List<string> fresh = NewlyFinished(ref _known, letters);
                if (fresh.Count > 0)
                {
                    if (!gameObject.activeSelf) _names.Clear();
                    _names.AddRange(fresh);
                    _text.text = NoticeText(_names);
                    _hideAt = now + ShowSeconds;
                    gameObject.SetActive(true);
                }
            }
            if (gameObject.activeSelf && now >= _hideAt) gameObject.SetActive(false);
        }
    }
}
