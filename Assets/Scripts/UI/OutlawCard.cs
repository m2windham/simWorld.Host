using SimWorld.God.View;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SimWorldHost.UI
{
    /// <summary>
    /// The outlaws on the town's roads (<see cref="GodViewSnapshot.Outlaws"/>) and the ways to deal with them short of a
    /// fight: pay them off (<see cref="GodCommands.PayOutlaws"/>, asks twice, since it spends silver and the next toll
    /// rises), offer a pardon (<see cref="GodCommands.PardonOutlaws"/>), or post a watch on the roads
    /// (<see cref="GodCommands.PostRoadWatch"/>, <see cref="GodCommands.EndRoadWatch"/>). Each button is greyed with the
    /// core's reason when it may not be taken, and says on hover what it costs when it may. The core's answer shows
    /// under the buttons for a few seconds.
    /// </summary>
    public sealed class OutlawCard : MonoBehaviour
    {
        private GameObject _card;
        private TextMeshProUGUI _title;
        private TextMeshProUGUI _band;
        private TextMeshProUGUI _line;
        private Button _pay;
        private TextMeshProUGUI _payLabel;
        private UiConfirm _payConfirm;
        private Button _pardon;
        private Button _watch;
        private TextMeshProUGUI _watchLabel;
        private TextMeshProUGUI _answer;
        private float _answerAt = float.NegativeInfinity;
        private int _tile = -1;
        private bool _watchPosted;

        public bool Showing => _card != null && _card.activeSelf;
        public string ShownBand => Showing ? _band.text : null;
        public bool PayEnabled => Showing && _pay.interactable;
        public bool PardonEnabled => Showing && _pardon.interactable;
        public bool WatchEnabled => Showing && _watch.interactable;
        public string WatchFace => Showing ? _watchLabel.text : null;
        public string PayTip => Showing ? UiTip.Of(_pay) : null;
        public string PardonTip => Showing ? UiTip.Of(_pardon) : null;
        public string WatchTip => Showing ? UiTip.Of(_watch) : null;

        public void Build(Transform stack)
        {
            if (_card != null) return;
            RectTransform inner = AffairsUi.Card(stack, "Outlaws", out _card);
            _title = AffairsUi.Header(inner, "Outlaws", out _);
            _title.text = Strings.Get("outlaws.title");
            _band = AffairsUi.Line(inner, "Band", UiStyle.Ink);
            _line = AffairsUi.Line(inner, "Line", UiStyle.MutedInk);
            RectTransform row = AffairsUi.Run(inner, "Choices", AffairsUi.ButtonHeight);
            _pay = AffairsUi.Button(row, "Pay", false, Lever.PayOutlaws, out _payLabel);
            _payConfirm = UiConfirm.Attach(_pay, _payLabel, Pay);
            _pardon = AffairsUi.Button(row, "Pardon", false, Lever.PardonOutlaws, out TextMeshProUGUI pardonLabel);
            pardonLabel.text = Strings.Get("outlaws.pardon");
            _pardon.onClick.AddListener(Pardon);
            RectTransform row2 = AffairsUi.Run(inner, "Watch", AffairsUi.ButtonHeight);
            _watch = AffairsUi.Button(row2, "Watch", false, Lever.PostRoadWatch, out _watchLabel);
            _watch.onClick.AddListener(ToggleWatch);
            _answer = AffairsUi.Line(inner, "Answer", UiStyle.Ink);
            _answer.gameObject.SetActive(false);
        }

        /// <summary>Reads this refresh's outlaw row.</summary>
        public void Render(GodViewSnapshot snapshot, bool titleOpen)
        {
            OutlawBandView band = snapshot != null && snapshot.ContentLoaded && !titleOpen ? snapshot.Outlaws : null;
            AffairsUi.Show(_card, band != null);
            if (_answer.gameObject.activeSelf && UiAnswerLine.Expired(_answerAt, Time.unscaledTime)) _answer.gameObject.SetActive(false);
            if (band == null) return;

            _tile = band.TownTile;
            // Paid off, the roads are quiet whatever the band's size: the core's own line already says for how long,
            // so the head line says nothing rather than "About 5 on the roads" above it (DougPC check of PR 88).
            bool quiet = band.QuietDaysLeft > 0;
            _band.text = quiet ? (string.IsNullOrEmpty(band.Line) ? Strings.Format("outlaws.quiet", band.QuietDaysLeft) : string.Empty)
                : band.Band > 0 ? Strings.Format("outlaws.band", band.Band)
                : band.WatchPosted ? Strings.Format("outlaws.watchOut", band.Watchmen)
                : string.Empty;
            _band.gameObject.SetActive(_band.text.Length > 0);
            _line.text = band.Line;
            _line.gameObject.SetActive(!string.IsNullOrEmpty(band.Line));

            string payFace = Strings.Format("outlaws.payCost", Strings.Number(band.Toll));
            _payConfirm.Describe(nameof(Pay) + band.TownTile + ":" + band.Toll, payFace, UiConfirm.ConfirmText(payFace));
            AffairsUi.Offer(_pay, band.CanPay, band.PayLabel, band.PayReason);
            AffairsUi.Offer(_pardon, band.CanPardon, band.PardonLabel, band.PardonReason);

            _watchPosted = band.WatchPosted;
            UiLever.Tag(_watch, _watchPosted ? Lever.EndRoadWatch : Lever.PostRoadWatch);
            _watchLabel.text = Strings.Get(_watchPosted ? "outlaws.endWatch" : "outlaws.watch");
            if (_watchPosted) AffairsUi.Offer(_watch, band.CanEndWatch, band.EndWatchLabel, band.EndWatchReason);
            else AffairsUi.Offer(_watch, band.CanPostWatch, band.PostWatchLabel, band.PostWatchReason);
        }

        /// <summary>Pay (after its confirm): <see cref="GodCommands.PayOutlaws"/>.</summary>
        public void Pay() => Answer(GodCommands.PayOutlaws(_tile));

        /// <summary>Pardon: <see cref="GodCommands.PardonOutlaws"/>.</summary>
        public void Pardon() => Answer(GodCommands.PardonOutlaws(_tile));

        /// <summary>Watch roads / End watch: <see cref="GodCommands.PostRoadWatch"/> or <see cref="GodCommands.EndRoadWatch"/>.</summary>
        public void ToggleWatch() => Answer(_watchPosted ? GodCommands.EndRoadWatch(_tile) : GodCommands.PostRoadWatch(_tile));

        private void Answer(GodCommandResult result)
        {
            UiCues.Play(result.Changed ? Audio.UiCue.Confirm : Audio.UiCue.Refuse);
            Render(GodViewSnapshot.Capture(), false);
            if (string.IsNullOrEmpty(result.Reason)) return;
            _answer.text = result.Reason;
            _answer.color = result.Changed ? UiStyle.Ink : UiStyle.RefusalInk;
            _answer.gameObject.SetActive(true);
            _answerAt = Time.unscaledTime;
        }
    }
}
