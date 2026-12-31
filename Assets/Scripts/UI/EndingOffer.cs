using System;
using SimWorld.God.View;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SimWorldHost.UI
{
    /// <summary>
    /// Whether the ending notice shows: while the core offers an ending, unless the player put it aside with Later. Put
    /// aside, it stays away until the offer changes (another kind of ending) or goes and comes back. Pure.
    /// </summary>
    public sealed class EndingOfferWatch
    {
        private RecapEnding _hidden = RecapEnding.None;

        public bool Shows(bool available, RecapEnding kind)
        {
            if (!available)
            {
                _hidden = RecapEnding.None;
                return false;
            }
            return kind != _hidden;
        }

        public void Hide(RecapEnding kind) => _hidden = kind;
    }

    /// <summary>
    /// The choice to close the town's story (<see cref="GodViewSnapshot.Ending"/>, <see cref="GodCommands.EndStory"/>):
    /// a small card while an ending is on offer, with the core's label and line, and a prompt before it acts, because
    /// it ends the story for good. After it, the story recap (<see cref="StoryRecapCard"/>). The world keeps running and
    /// the player may play on, as a city builder's "continue playing" after its victory screen.
    /// </summary>
    public sealed class EndingOffer : MonoBehaviour
    {
        private readonly EndingOfferWatch _watch = new EndingOfferWatch();
        private GameObject _card;
        private TextMeshProUGUI _line;
        private Button _ask;
        private TextMeshProUGUI _askLabel;
        private GameObject _confirm;
        private Func<RunRecap, bool> _showRecap;
        private RecapEnding _kind;

        public bool Showing => _card != null && _card.activeSelf;
        public bool Asking => _confirm != null && _confirm.activeSelf;
        public string ShownLabel => Showing ? _askLabel.text : null;
        public string ShownLine => Showing ? _line.text : null;

        /// <summary>The end-story button, for a test to measure against its label.</summary>
        public Button AskButton => _ask;

        public void Build(Transform stack, Transform modalParent, Func<RunRecap, bool> showRecap)
        {
            if (_card != null) return;
            _showRecap = showRecap;
            RectTransform inner = AffairsUi.Card(stack, "EndingOffer", out _card);
            // The head: the mark, the core's line beside it, and Later at its end, where every card's close stands.
            RectTransform head = AffairsUi.Run(inner, "Head", 0f);
            head.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.UpperLeft;
            RectTransform slot = UiStyle.CreateRect("Icon", head);
            Image mark = slot.gameObject.AddComponent<Image>();
            mark.preserveAspect = true;
            mark.raycastTarget = false;
            AffairsUi.SetIcon(mark, "End", UiStyle.Ink);
            UiStyle.Size(slot.gameObject, AffairsUi.IconSize, AffairsUi.IconSize);
            _line = AffairsUi.Line(head, "Line", UiStyle.MutedInk);
            _line.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
            UiModal.GlyphButton(head, "Dismiss", Strings.Get("ending.later"), AffairsUi.CloseSize,
                Lever.HideEndingOffer, Hide, Strings.Get("ending.laterTip"));
            // The choice on a row of its own, the card's whole width, as tall as its words need: beside the mark and
            // Later, "End this town's story" ran past both ends of its button (DougPC check of PR 88).
            RectTransform row = AffairsUi.Run(inner, "Choice", 0f);
            _ask = AffairsUi.Button(row, "EndStory", true, Lever.AskEndStory, out _askLabel);
            AffairsUi.FitToLabel(_ask, _askLabel);
            _ask.onClick.AddListener(Ask);

            _confirm = UiModal.Create("EndStoryConfirm", modalParent, 440f, out RectTransform box);
            UiModal.Title(box, Strings.Get("ending.confirmTitle"));
            UiModal.Line(box, "Line", UiStyle.Ink).text = Strings.Get("ending.confirmLine");
            RectTransform actions = UiModal.Actions(box);
            UiModal.TextButton(actions, Strings.Get("ending.cancel"), 100f, false, Lever.CancelEndStory, Cancel, Strings.Get("ending.cancelTip"));
            UiModal.TextButton(actions, Strings.Get("ending.confirm"), 130f, true, Lever.EndStory, Confirm);
        }

        /// <summary>Reads this refresh's offer.</summary>
        public void Render(GodViewSnapshot snapshot, bool titleOpen)
        {
            EndingOption offer = snapshot != null && snapshot.ContentLoaded && !titleOpen ? snapshot.Ending : null;
            bool show = offer != null && _watch.Shows(offer.Available, offer.Kind);
            if (show)
            {
                _kind = offer.Kind;
                _askLabel.text = offer.Label;
                _line.text = offer.Reason;
                UiTip.Set(_ask, offer.Reason);
            }
            AffairsUi.Show(_card, show);
            if (!show && Asking) _confirm.SetActive(false);
        }

        /// <summary>The notice's button: asks before ending the story.</summary>
        public void Ask()
        {
            if (_confirm == null) return;
            _confirm.SetActive(true);
            UiCues.Play(Audio.UiCue.Open);
        }

        /// <summary>The prompt's Not yet (also Escape).</summary>
        public void Cancel()
        {
            if (Asking) _confirm.SetActive(false);
        }

        /// <summary>Later: puts this offer aside until it changes.</summary>
        public void Hide()
        {
            _watch.Hide(_kind);
            AffairsUi.Show(_card, false);
        }

        /// <summary>The prompt's End the story: <see cref="GodCommands.EndStory"/>, then the recap. A refusal is shown
        /// on the card in the core's words.</summary>
        public void Confirm()
        {
            Cancel();
            GodCommandResult result = GodCommands.EndStory();
            if (!result.Changed)
            {
                _line.text = result.Reason;
                UiCues.Play(Audio.UiCue.Refuse);
                return;
            }
            UiCues.Play(Audio.UiCue.Confirm);
            AffairsUi.Show(_card, false);
            GodViewSnapshot after = GodViewSnapshot.Capture();
            _showRecap?.Invoke(after.Recap);
        }
    }
}
