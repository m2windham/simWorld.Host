using System.Collections.Generic;
using SimWorld.God.View;
using UnityEngine;
using UnityEngine.UI;

namespace SimWorldHost.UI
{
    /// <summary>
    /// "Research finished: Pottery", for a few seconds, top centre. The core sends a letter when an era is
    /// reached (<c>EraReached</c>) but none when a single project finishes, so a project that unlocked a
    /// building passed unseen. The host compares what <see cref="GodViewSnapshot.Research"/> says is finished
    /// with what it said last refresh; the first read of a game (a new game, a load) only sets the baseline.
    /// A read, not a lever: there is nothing to click.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ResearchNotice : MonoBehaviour
    {
        public const float ShowSeconds = 10f;
        public const float Width = 420f;

        private HashSet<string> _known;
        private Text _text;
        private float _hideAt;

        public string ShownNotice => _text != null && gameObject.activeSelf ? _text.text : null;

        /// <summary>
        /// The labels of projects finished in <paramref name="projects"/> that are not in
        /// <paramref name="known"/>, in the seam's order; <paramref name="known"/> is updated to the finished
        /// set. A null <paramref name="known"/> is a first read: it is filled and nothing is new.
        /// </summary>
        public static List<string> NewlyFinished(ref HashSet<string> known, IReadOnlyList<ResearchProjectOption> projects)
        {
            var fresh = new List<string>();
            bool first = known == null;
            known ??= new HashSet<string>();
            foreach (ResearchProjectOption p in projects)
            {
                if (p.IsFinished && known.Add(p.DefName) && !first) fresh.Add(p.Label);
            }
            return fresh;
        }

        /// <summary>The notice for the projects just finished, or null for none.</summary>
        public static string NoticeText(IReadOnlyList<string> labels)
        {
            if (labels == null || labels.Count == 0) return null;
            if (labels.Count <= 3) return "Research finished: " + string.Join(", ", labels);
            return "Research finished: " + string.Join(", ", new List<string>(labels).GetRange(0, 3)) + " and "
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
            Build();
            gameObject.SetActive(false);
        }

        /// <summary>Compares <paramref name="research"/> with the last read; shows any newly finished project.
        /// <paramref name="now"/> is real seconds.</summary>
        public void Render(ResearchOverview research, float now)
        {
            Build();
            if (research != null)
            {
                string notice = NoticeText(NewlyFinished(ref _known, research.Projects));
                if (notice != null)
                {
                    _text.text = notice;
                    _hideAt = now + ShowSeconds;
                    gameObject.SetActive(true);
                }
            }
            if (gameObject.activeSelf && now >= _hideAt) gameObject.SetActive(false);
        }
    }
}
