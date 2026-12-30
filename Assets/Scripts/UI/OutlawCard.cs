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
    ///
    /// <para/><b>Closing it.</b> The cross on its header (or Escape over the map) puts it aside until the band's state
    /// changes (<see cref="StateKey"/>): a new band on the roads, the band grown big enough to attack the town, a paid
    /// quiet beginning or running out, a watch posted or called in. The owner's playtest (2026-12-30): "some menus won't
    /// clear, such as outlaws. Its card stays."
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
        private readonly CardAside _aside = new CardAside();
        private string _key;

        public bool Showing => _card != null && _card.activeSelf;
        public string ShownBand => Showing ? _band.text : null;
        public bool PayEnabled => Showing && _pay.interactable;
        public bool PardonEnabled => Showing && _pardon.interactable;
        public bool WatchEnabled => Showing && _watch.interactable;
        public string WatchFace => Showing ? _watchLabel.text : null;
        public string PayTip => Showing ? UiTip.Of(_pay) : null;
        public string PardonTip => Showing ? UiTip.Of(_pardon) : null;
        public string WatchTip => Showing ? UiTip.Of(_watch) : null;

        /// <summary>The key the card was closed on, or null while it is not closed.</summary>
        public string ClosedOn => _aside.Closed;

        /// <summary>
        /// What about the band is news, as one key: the town and its phase. A band's size moving by one is not news (it
        /// would bring the card back every few days); a band appearing, turning on the town, being paid off or broken
        /// (quiet), the quiet running out, or a watch going out or coming in, is.
        /// </summary>
        public static string StateKey(OutlawBandView band)
        {
            if (band == null) return null;
            string phase = band.QuietDaysLeft > 0 ? (band.QuietPaid ? "paid" : "quiet")
                : band.AttacksTown ? "attacks"
                : band.Band > 0 ? "roads"
                : "none";
            return band.TownTile + ":" + phase + (band.WatchPosted ? "+watch" : string.Empty); // not player text: a key
        }

        public void Build(Transform stack)
        {
            if (_card != null) return;
            RectTransform inner = AffairsUi.Card(stack, "Outlaws", out _card);
            _title = AffairsUi.Header(inner, "Outlaws", out _);
            _title.text = Strings.Get("outlaws.title");
            AffairsUi.CloseButton(_title, Lever.HideOutlawCard, Close, UiStyle.Ink);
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
            OutlawBandView live = snapshot != null && snapshot.ContentLoaded ? snapshot.Outlaws : null;
            // The key is read whether or not a page holds the screen: a page open is not the band going away.
            _key = StateKey(live);
            bool shows = _aside.Shows(_key);
            OutlawBandView band = shows && !titleOpen ? live : null;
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

        /// <summary>The cross: puts the card aside until the band's state changes (<see cref="StateKey"/>).</summary>
        public void Close()
        {
            if (_key == null) return;
            _aside.Close(_key);
            AffairsUi.Show(_card, false);
        }

        /// <summary>Another game: nothing is put aside.</summary>
        public void Forget() => _aside.Forget();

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
