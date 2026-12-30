using SimWorld.God.View;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SimWorldHost.UI
{
    /// <summary>
    /// When the great work's celebration shows: when a work seen under way in this game is next seen finished. A load
    /// of a save where it already stands, or a new game, is no news. Pure.
    /// </summary>
    public sealed class GreatWorkWatch
    {
        private int _startedDay = -1;
        private bool _seenUnfinished;

        public bool Read(bool present, int startedDay, bool finished)
        {
            if (!present || startedDay <= 0)
            {
                _startedDay = -1;
                _seenUnfinished = false;
                return false;
            }
            if (startedDay != _startedDay)
            {
                // Another work, or another game: start over from what it is now.
                _startedDay = startedDay;
                _seenUnfinished = !finished;
                return false;
            }
            if (!finished)
            {
                _seenUnfinished = true;
                return false;
            }
            bool news = _seenUnfinished;
            _seenUnfinished = false;
            return news;
        }
    }

    /// <summary>
    /// The town's great work (<see cref="GodViewSnapshot.GreatWork"/>, <see cref="GodCommands.StartGreatWork"/>): a small
    /// card with its name and a Start button (greyed with the core's reason until it may be begun), then the stage under
    /// way, a bar for the whole work and what holds it up. When it is raised, a celebration card. A wonder in a city
    /// builder, a cathedral raised over generations: a long project the town lives alongside, and an ending of its own.
    /// </summary>
    public sealed class GreatWorkCard : MonoBehaviour
    {
        private readonly GreatWorkWatch _watch = new GreatWorkWatch();
        private GameObject _card;
        private TextMeshProUGUI _title;
        private Button _start;
        private GameObject _startRow;
        private TextMeshProUGUI _startLabel;
        private TextMeshProUGUI _stage;
        private RectTransform _barRoot;
        private RectTransform _bar;
        private TextMeshProUGUI _percent;
        private TextMeshProUGUI _waiting;
        private GameObject _party;
        private TextMeshProUGUI _partyTitle;
        private TextMeshProUGUI _partyLine;

        public bool Showing => _card != null && _card.activeSelf;
        public bool Celebrating => _party != null && _party.activeSelf;
        public bool StartOffered => Showing && _start.gameObject.activeSelf;
        public bool StartEnabled => StartOffered && _start.interactable;
        public string ShownStage => Showing && _stage.gameObject.activeSelf ? _stage.text : null;
        public string ShownWaiting => Showing && _waiting.gameObject.activeSelf ? _waiting.text : null;
        public string ShownCelebration => Celebrating ? _partyTitle.text : null;

        public void Build(Transform stack)
        {
            if (_card != null) return;
            RectTransform party = AffairsUi.Card(stack, "GreatWorkDone", out _party);
            _partyTitle = AffairsUi.Header(party, "GreatWork", out Image partyMark);
            partyMark.color = UiStyle.GoodInk;
            _partyLine = AffairsUi.Line(party, "Line", UiStyle.MutedInk);
            RectTransform partyRow = AffairsUi.Run(party, "Actions", AffairsUi.ButtonHeight);
            Button close = AffairsUi.Button(partyRow, "Close", false, Lever.DismissGreatWorkNotice, out TextMeshProUGUI closeLabel);
            closeLabel.text = Strings.Get("greatwork.close");
            close.onClick.AddListener(DismissCelebration);

            RectTransform inner = AffairsUi.Card(stack, "GreatWork", out _card);
            _title = AffairsUi.Header(inner, "GreatWork", out _);
            _stage = AffairsUi.Line(inner, "Stage", UiStyle.Ink);
            RectTransform barRow = AffairsUi.Run(inner, "Progress", 14f);
            _barRoot = barRow;
            RectTransform barHolder = UiStyle.CreateRect("BarHolder", barRow);
            UiStyle.Size(barHolder.gameObject, -1f, 8f).flexibleWidth = 1f;
            barHolder.gameObject.AddComponent<VerticalLayoutGroup>().childForceExpandHeight = true;
            _bar = AffairsUi.Bar(barHolder, "Bar");
            _percent = UiStyle.CreateText("Percent", barRow, UiStyle.SmallSize, UiStyle.MutedInk);
            _percent.textWrappingMode = TextWrappingModes.NoWrap;
            UiStyle.Size(_percent.gameObject, 40f, -1f);
            _waiting = AffairsUi.Line(inner, "Waiting", UiStyle.MutedInk);
            RectTransform row = AffairsUi.Run(inner, "Actions", AffairsUi.ButtonHeight);
            _startRow = row.gameObject;
            _start = AffairsUi.Button(row, "Start", true, Lever.StartGreatWork, out _startLabel);
            _startLabel.text = Strings.Get("greatwork.start");
            _start.onClick.AddListener(Begin);
        }

        /// <summary>Reads this refresh's great work.</summary>
        public void Render(GodViewSnapshot snapshot, bool titleOpen)
        {
            GreatWorkView work = snapshot != null && snapshot.ContentLoaded && !titleOpen ? snapshot.GreatWork : null;
            bool finished = work != null && work.Status == GreatWorkStatus.Finished;
            if (_watch.Read(work != null, work != null ? work.StartedDay : 0, finished)) Celebrate(work);
            AffairsUi.Show(_card, work != null);
            if (work == null)
            {
                AffairsUi.Show(_party, false);
                return;
            }

            _title.text = work.Label;
            bool before = work.Status == GreatWorkStatus.NotStarted;
            _start.gameObject.SetActive(before);
            // The whole row goes once the work has begun, so no empty strip is left where Start stood.
            _startRow.SetActive(before);
            if (before) AffairsUi.Offer(_start, work.CanStart, work.StartReason, work.StartReason);
            _stage.gameObject.SetActive(!before);
            _barRoot.gameObject.SetActive(!before);
            if (!before)
            {
                _stage.text = finished
                    ? Strings.Get("greatwork.doneShort")
                    : Strings.Format("greatwork.stage", work.Stage, work.StageCount, work.StageLabel);
                AffairsUi.SetBar(_bar, work.Percent);
                _percent.text = Strings.Format("greatwork.percent", AffairsUi.Percent(work.Percent));
            }
            // Before it starts, the core's line says what it needs (or invites); under way, what holds it up.
            string waiting = before ? work.StartReason : finished ? string.Empty : work.WaitingOn;
            _waiting.gameObject.SetActive(!string.IsNullOrEmpty(waiting));
            _waiting.text = waiting ?? string.Empty;
            _waiting.color = work.Status == GreatWorkStatus.Waiting ? UiStyle.RefusalInk : UiStyle.MutedInk;
        }

        /// <summary>Start: <see cref="GodCommands.StartGreatWork"/>; the core's answer shows under it.</summary>
        public void Begin()
        {
            GodCommandResult result = GodCommands.StartGreatWork();
            UiCues.Play(result.Changed ? Audio.UiCue.Confirm : Audio.UiCue.Refuse);
            Render(GodViewSnapshot.Capture(), false);
            if (!result.Changed && !string.IsNullOrEmpty(result.Reason))
            {
                _waiting.gameObject.SetActive(true);
                _waiting.text = result.Reason;
            }
        }

        /// <summary>Opens the celebration card for <paramref name="work"/> (public for a test).</summary>
        public void Celebrate(GreatWorkView work)
        {
            _partyTitle.text = Strings.Format("greatwork.doneTitle", work.Label);
            _partyLine.text = Strings.Format("greatwork.doneLine", work.FinishedDay);
            AffairsUi.Show(_party, true);
            UiCues.Play(Audio.UiCue.Confirm);
        }

        /// <summary>Closes the celebration card.</summary>
        public void DismissCelebration() => AffairsUi.Show(_party, false);
    }
}
