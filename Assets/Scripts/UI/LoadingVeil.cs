using System;
using System.Collections;
using TMPro;
using UnityEngine;

namespace SimWorldHost.UI
{
    /// <summary>
    /// "Making a new world..." or "Loading Slot 2..." over everything while a world is generated or a save is read.
    /// Both are seconds of main-thread work that freeze the window (a grown town's save is about 7 MB), and a frozen
    /// window with nothing on it reads as a hang. The card is shown, two frames are drawn so it is on screen, and only
    /// then does the work run; the card goes when it is done, whether it worked or not.
    ///
    /// <para/>Outside Play mode (an EditMode test), or when a run is already under way, the work runs at once, as before.
    /// The shell does not route measured runs through this at all, so their tools stay synchronous.
    /// </summary>
    public sealed class LoadingVeil : MonoBehaviour
    {
        public const float Width = 320f;

        private GameObject _card;
        private TextMeshProUGUI _line;
        private bool _busy;

        public bool Showing => _card != null && _card.activeSelf;
        public string ShownLine => Showing ? _line.text : null;

        public static string NewWorldLine => Strings.Get("loading.newWorld");

        /// <summary>"Loading Slot 2...".</summary>
        public static string LoadingLine(string slotName) => Strings.Format("loading.slot", slotName);

        public void Build(Transform parent)
        {
            if (_card != null) return;
            _card = UiModal.Create("Loading", parent, Width, out RectTransform inner, UiModal.SortingOrder + 5, 0.55f);
            _line = UiStyle.CreateText("Line", inner, UiStyle.BodySize, UiStyle.Ink, FontStyles.Bold);
            _line.alignment = TextAlignmentOptions.Center;
        }

        /// <summary>Shows <paramref name="line"/>, lets it draw, then runs <paramref name="work"/>.</summary>
        public void Run(string line, Action work)
        {
            if (work == null) return;
            if (!Application.isPlaying || !isActiveAndEnabled || _busy || _card == null)
            {
                work();
                return;
            }
            StartCoroutine(Go(line, work));
        }

        private IEnumerator Go(string line, Action work)
        {
            _busy = true;
            _line.text = line;
            _card.SetActive(true);
            yield return null;
            yield return null;
            try
            {
                work();
            }
            finally
            {
                _card.SetActive(false);
                _busy = false;
            }
        }
    }
}
