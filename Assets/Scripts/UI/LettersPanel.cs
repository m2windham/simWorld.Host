using System.Collections.Generic;
using System.Globalization;
using SimWorld.God.View;
using SimWorld.Sim;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace SimWorldHost.UI
{
    /// <summary>
    /// The Letters screen of the <see cref="RegisterWindow"/>: every letter on the stack
    /// (<see cref="GodViewSnapshot.Letters"/>), with its label, the day it came and the core's text: the letters
    /// waiting on an answer first, under "Needs your answer", then the news under "News", each group newest first
    /// (<see cref="Cards"/>). "Dismiss all news" beside the News heading puts every news letter away at once, one
    /// <see cref="GodCommands.DismissLetter"/> each, and never a question. A letter that is only news has a Dismiss (<see cref="GodCommands.DismissLetter"/>); a letter that
    /// asks a question has no Dismiss, because the core refuses to drop a decision unmade, and offers its
    /// choices instead (<see cref="GodCommands.ResolveLetterChoice"/>, labels from
    /// <see cref="GodViewSnapshot.PendingLetters"/>). The core's answer to either is shown verbatim.
    ///
    /// <para/><b>Cards.</b> Each letter is drawn on the 2D lane's <c>LetterCard</c>, with its kind's stripe
    /// (<see cref="StripeSwatch"/>) and icon (<c>Icons/Letters/&lt;LetterDef&gt;</c>) in the card's well. A
    /// letter that happened somewhere has "Jump to", which pans the camera there, opening that settlement
    /// first if another is open: to where its subjects stand now (<see cref="LetterView.LookTargetsNow"/>,
    /// <see cref="JumpSpotFor(LetterView)"/>), or, with none left on a map, to where it happened
    /// (<see cref="LetterView.Location"/>). Without the art the card is
    /// a flat plaster row with a thin stripe, as before.
    ///
    /// <para/><b>One card per kind per season</b> (backlog 80, <see cref="LetterFold"/>). Letters of one kind
    /// (the core's <see cref="LetterView.FoldKind"/>: "Caravan", "A wanderer joins", "Research finished") that came
    /// in one season of the calendar share a card: "Caravan: Red Tribe ×2, Ashfell", "Maddened beasts ×6", with the
    /// newest one's text, place and date, each letter's title and date in the title's tooltip, and one Dismiss for
    /// them all. A letter the core says stands alone (a decision, a threat, a death, an era turn, a report, a raid's
    /// account) always has its own card. Playtest 3 ended with 151 unread letters, most of them the same beasts;
    /// the Dec 11 playtest had 164 research letters in 383.
    ///
    /// <para/><b>Research.</b> A <c>ResearchFinished</c> letter is news, not an event: its card is the quiet line
    /// "Research done: Pottery, Weaving and 2 more" (<see cref="ResearchNotice.NoticeText"/>), with no text.
    ///
    /// <para/><b>Quest offers.</b> A letter offering a quest (<see cref="PendingLetterView.Quest"/>) is the screen a
    /// paused game opens on, so its card is laid out for the decision: the offer in a sentence, then its terms one
    /// to a line (<see cref="QuestTerms"/>): who sends it, what it asks, whether the treasury can meet it now, what
    /// it pays, the risk, what refusing does and the time left. The terms are read every render, so the treasury
    /// and the time left are as they stand now, not as they stood when the letter came.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LettersPanel : MonoBehaviour
    {
        private IReadOnlyList<FactionRelationView> _civilizations;
        private const float ButtonHeight = 26f;
        private const float DismissWidth = 92f;
        private const float StripeWidth = 4f;
        private const float JumpWidth = 84f;
        private const float TermLabelWidth = 112f;

        /// <summary>An answer button's narrowest width, so a short "Yes" is still a comfortable target.</summary>
        public const float ChoiceMinWidth = 92f;

        /// <summary>An answer button's widest: past this its label wraps instead, so one long answer does not push
        /// the rest off the card.</summary>
        public const float ChoiceMaxWidth = 260f;

        /// <summary>Room left and right of an answer's label, inside its button.</summary>
        public const float ChoicePad = 10f;

        // The card's icon well and text start, in reference pixels from its top left (docs/2d-asset-audit §5).
        private const float SlotX = 9f;
        private const float SlotY = 5f;
        private const float SlotSize = 28f;
        private const float TextStart = 41f;

        private readonly List<Row> _rows = new List<Row>();
        private readonly List<string> _shown = new List<string>();
        private readonly List<string> _shownTerms = new List<string>();
        private RectTransform _list;
        private GameObject _feedbackRow;
        private TextMeshProUGUI _feedback;
        private TextMeshProUGUI _empty;
        private System.Func<JumpSpot, bool> _jump;

        /// <summary>What "Jump to" does: the shell opens the place and pans the camera to it.</summary>
        public void Bind(System.Func<JumpSpot, bool> jump) => _jump = jump;

        /// <summary>Rows as drawn: "label | when | controls", controls "Dismiss" or the choice labels.</summary>
        public IReadOnlyList<string> ShownRows => _shown;

        /// <summary>The quest terms as drawn, one "Label: value" per line, for every card that shows them.</summary>
        public IReadOnlyList<string> ShownTerms => _shownTerms;

        public string ShownFeedback => _feedbackRow != null && _feedbackRow.activeSelf ? _feedback.text : null;

        /// <summary>The first shown answer labelled <paramref name="choiceLabel"/> on the card for
        /// <paramref name="letterID"/>: whether it can be pressed, and its hover (the core's reason when it cannot).
        /// False and null when no such answer is shown.</summary>
        public bool ShownChoice(string letterID, string choiceLabel, out string tip)
        {
            tip = null;
            foreach (Row row in _rows)
            {
                if (!row.Root.activeSelf || row.LetterID != letterID) continue;
                foreach (Choice c in row.Choices)
                {
                    if (!c.Button.gameObject.activeSelf || c.Label.text != choiceLabel) continue;
                    tip = UiTip.Of(c.Button);
                    return c.Button.interactable;
                }
            }
            return false;
        }

        // ---- the view model ----

        /// <summary>When <paramref name="tick"/> (a TicksGame value) was, in the status bar's short calendar form,
        /// "1 Seedtide, 9h" (<see cref="SimHarness.DateShortLabelAt"/>); with no game to date it against,
        /// <see cref="DayText"/>. The text-cleanup pass (2026-12-12) took the year off the card: every letter on
        /// the page wore "Day 1 of Seedtide, 5500, 9h", and the year is the same on nearly all of them. The long
        /// form is the date's tooltip (<see cref="WhenFullText"/>).</summary>
        public static string WhenText(int tick) => SimHarness.DateShortLabelAt(tick) ?? DayText(tick);

        /// <summary>The date's tooltip: the long form, "Day 1 of Seedtide, 5500, 9h"
        /// (<see cref="SimHarness.DateTimeLabelAt"/>), or <see cref="DayText"/> with no game.</summary>
        public static string WhenFullText(int tick) => SimHarness.DateTimeLabelAt(tick) ?? DayText(tick);

        /// <summary>The mark beside the date of news that reached the player late: it happened at a settlement they
        /// were not watching (<see cref="LetterView.ReportedLate"/>), as a paper marks a delayed dispatch.</summary>
        public static string LateMark => Strings.Get("letters.late");

        /// <summary>What the late mark's hover says.</summary>
        public static string LateTip => Strings.Get("letters.lateTip");

        /// <summary>A card's date: the short date, and <see cref="LateMark"/> for late news.</summary>
        public static string WhenText(LetterView letter) =>
            letter.ReportedLate ? WhenText(letter.ArrivalTick) + " · " + LateMark : WhenText(letter.ArrivalTick);

        /// <summary>The date's hover: the long date, and <see cref="LateTip"/> for late news.</summary>
        public static string WhenFullText(LetterView letter) =>
            letter.ReportedLate ? WhenFullText(letter.ArrivalTick) + "\n" + LateTip : WhenFullText(letter.ArrivalTick);

        /// <summary>
        /// The text on a card's face: the letter's one-line <see cref="LetterView.Headline"/> where it has one ("7
        /// raiders from the Ashfell"), otherwise what happened (<see cref="LetterView.Body"/>, without "Word reaches
        /// you late:", which the date's mark says, and without the closing reason, which is a hover away).
        /// </summary>
        public static string FaceText(LetterView letter) =>
            !string.IsNullOrEmpty(letter.Headline) ? letter.Headline : letter.Body;

        /// <summary>The text's hover: the full account under a headline, and the reason (<see cref="LetterView.Cause"/>)
        /// where the letter gives one. Null when the face already says it all.</summary>
        public static string FaceTip(LetterView letter)
        {
            bool headline = !string.IsNullOrEmpty(letter.Headline);
            bool cause = !string.IsNullOrEmpty(letter.Cause);
            if (headline && cause) return letter.Body + "\n\n" + letter.Cause;
            if (headline) return letter.Body;
            return cause ? letter.Cause : null;
        }

        /// <summary>"Day 3, 14h": the game day counted from the start, and the hour.</summary>
        public static string DayText(int tick)
        {
            if (tick < 0) tick = 0;
            int day = tick / GenDate.TicksPerDay + 1;
            int hour = tick % GenDate.TicksPerDay / GenDate.TicksPerHour;
            return Strings.Format("letters.dayHour", day.ToString(CultureInfo.InvariantCulture), hour.ToString(CultureInfo.InvariantCulture));
        }

        /// <summary>The letters newest first: the feed is oldest first, and the newest is what the player came for.</summary>
        public static List<LetterView> NewestFirst(IReadOnlyList<LetterView> letters)
        {
            var list = new List<LetterView>(letters);
            list.Reverse();
            return list;
        }

        /// <summary>The kind of letter the core sends when research work completes a project.</summary>
        public const string ResearchFinished = "ResearchFinished";

        /// <summary>The project a <see cref="ResearchFinished"/> letter names: its label less the core's
        /// "Research finished: ".</summary>
        public static string ResearchName(LetterView letter)
        {
            const string prefix = "Research finished: "; // not player text: the core's own label, matched
            return letter.Label != null && letter.Label.StartsWith(prefix, System.StringComparison.Ordinal)
                ? letter.Label.Substring(prefix.Length)
                : letter.Label;
        }

        /// <summary>
        /// The cards drawn for <paramref name="letters"/>: first every letter that waits on an answer
        /// (<see cref="NeedsAnswer"/>), newest first, then the news, newest first; each card oldest first within it.
        /// Letters of one kind that came in one season share a card (<see cref="LetterFold.Group"/>), a letter that
        /// stands alone has its own. Questions come first because they are the only letters the game waits on: a
        /// quest offer that came before three raids sat under them, and a page of beasts could push it to the second
        /// page entirely (UX review, 2026-12-22), as a mail client keeps the ones needing a reply apart.
        /// </summary>
        public static List<List<LetterView>> Cards(IReadOnlyList<LetterView> letters)
        {
            List<List<LetterView>> byDate = CardsByDate(letters);
            var cards = new List<List<LetterView>>(byDate.Count);
            foreach (List<LetterView> card in byDate) if (NeedsAnswer(card)) cards.Add(card);
            foreach (List<LetterView> card in byDate) if (!NeedsAnswer(card)) cards.Add(card);
            return cards;
        }

        /// <summary>Whether a card waits on the player's answer: its letter asks a question. A question always has a
        /// card of its own (<see cref="LetterView.FoldKind"/>), so its newest letter speaks for it.</summary>
        public static bool NeedsAnswer(List<LetterView> card) => card.Count > 0 && card[card.Count - 1].IsChoice;

        /// <summary>How many of <paramref name="cards"/> (as <see cref="Cards"/> orders them) wait on an answer: they
        /// are the first ones.</summary>
        public static int AnswerCount(List<List<LetterView>> cards)
        {
            int n = 0;
            while (n < cards.Count && NeedsAnswer(cards[n])) n++;
            return n;
        }

        /// <summary>The heading over the letters that wait on an answer.</summary>
        public static string AnswerHeading => Strings.Get("letters.awaitingAnswer");

        /// <summary>The heading over the rest.</summary>
        public static string NewsHeading => Strings.Get("letters.news");

        /// <summary>The ids "Dismiss all news" puts away: every letter that is only news, on every page, and never a
        /// question, which the core refuses to drop unanswered (<see cref="GodCommands.DismissLetter"/>).</summary>
        public static List<string> NewsIDs(IReadOnlyList<LetterView> letters)
        {
            var ids = new List<string>();
            if (letters == null) return ids;
            foreach (LetterView l in letters) if (!l.IsChoice) ids.Add(l.LetterID);
            return ids;
        }

        /// <summary>The line shown after "Dismiss all news": how many went, or the core's refusal where one was refused.</summary>
        public static string DismissAllText(int dismissed, string refusal)
        {
            if (refusal != null) return dismissed > 0 ? DismissAllText(dismissed, null) + " " + refusal : refusal;
            if (dismissed == 0) return Strings.Get("letters.noNewsToClear");
            return dismissed == 1 ? Strings.Get("letters.clearedOne") : Strings.Format("letters.clearedMany", dismissed.ToString(CultureInfo.InvariantCulture));
        }

        /// <summary>The "Dismiss all news" button's hover.</summary>
        public static string DismissAllTip => Strings.Get("letters.clearNewsTip");

        /// <summary>The cards newest first, questions and news together, as the fold makes them.</summary>
        private static List<List<LetterView>> CardsByDate(IReadOnlyList<LetterView> letters)
        {
            List<LetterView> newest = NewestFirst(letters);
            var items = new List<FoldItem>(newest.Count);
            foreach (LetterView l in newest) items.Add(new FoldItem(l.FoldKind, l.ArrivalTick, SeasonOf(l.ArrivalTick), l.Label));
            var cards = new List<List<LetterView>>();
            foreach (List<int> card in LetterFold.Group(items))
            {
                var views = new List<LetterView>(card.Count);
                foreach (int i in card) views.Add(newest[i]);
                cards.Add(views);
            }
            return cards;
        }

        /// <summary>Which season of the calendar <paramref name="tick"/> (a TicksGame value) falls in, counted from
        /// the calendar's start, as the card's date reads it (<see cref="SimHarness.SeasonIndexAt"/>); with no game
        /// to date it against, counted from the game's start.</summary>
        public static int SeasonOf(int tick) => SimHarness.SeasonIndexAt(tick) ?? System.Math.Max(0, tick) / GenDate.TicksPerQuadrum;

        /// <summary>How close, in ticks, a repeat must follow the one before it to join its card across a season's
        /// turn: two days (<see cref="LetterFold.WindowTicks"/>).</summary>
        public const int FoldWindowTicks = LetterFold.WindowTicks;

        /// <summary>A card's label: the letter's own, with "×N" for a folded run of repeats.</summary>
        public static string FoldedLabel(string label, int count) => LetterFold.Times(label, count);

        /// <summary>A card's title: for research, "Research done: Pottery, Weaving"; otherwise the letter's own
        /// title, or the kind and its subjects for a folded card (<see cref="LetterFold.CardLabel"/>).</summary>
        public static string CardLabel(List<LetterView> card)
        {
            LetterView newest = card[card.Count - 1];
            if (newest.DefName == ResearchFinished)
            {
                var names = new List<string>(card.Count);
                foreach (LetterView l in card) names.Add(ResearchName(l));
                return ResearchNotice.NoticeText(names);
            }
            var labels = new List<string>(card.Count);
            foreach (LetterView l in card) labels.Add(l.Label);
            return LetterFold.CardLabel(labels, newest.FoldKind);
        }

        /// <summary>A folded card's title tooltip: each letter's title and short date, newest first; null for one
        /// letter.</summary>
        public static string CardTip(List<LetterView> card)
        {
            if (card.Count < 2) return null;
            var labels = new List<string>(card.Count);
            var dates = new List<string>(card.Count);
            foreach (LetterView l in card)
            {
                labels.Add(l.Label);
                dates.Add(WhenText(l.ArrivalTick));
            }
            return LetterFold.Tip(labels, dates);
        }

        /// <summary>How many cards <paramref name="letters"/> make: the Letters tab's count.</summary>
        public static int CardCount(IReadOnlyList<LetterView> letters) => Cards(letters).Count;

        /// <summary>The choices on offer for <paramref name="letterID"/>, or none.</summary>
        public static IReadOnlyList<PendingLetterChoiceView> ChoicesFor(string letterID, IReadOnlyList<PendingLetterView> pending)
        {
            PendingLetterView p = PendingFor(letterID, pending);
            return p != null ? p.Choices : System.Array.Empty<PendingLetterChoiceView>();
        }

        /// <summary>The pending question <paramref name="letterID"/> is, or null when it asks nothing.</summary>
        public static PendingLetterView PendingFor(string letterID, IReadOnlyList<PendingLetterView> pending)
        {
            if (pending == null) return null;
            foreach (PendingLetterView p in pending) if (p.LetterID == letterID) return p;
            return null;
        }

        /// <summary>The palette swatch of a letter kind's stripe (docs/2d-asset-audit §5), or null for a kind
        /// with none, which keeps the thatch stripe.</summary>
        public static string StripeSwatch(string letterDefName)
        {
            switch (letterDefName)
            {
                case "ThreatBig":
                case "ThreatSmall": return "roof_tile";
                case "NegativeEvent": return "copper";
                case "NeutralEvent": return "daub";
                case "PositiveEvent": return "leaf";
                case "Death": return "timber_dark";
                case "EraReached": return "thatch";
                case "AcceptQuest": return "blueprint";
                case "EndlessAgeOpened": return "tunic";
                default: return null;
            }
        }

        /// <summary>The stripe colour for a letter kind: its palette swatch, or the panel's own fallbacks.</summary>
        /// <summary>
        /// What "Jump to" shows, said on its hover where it is not the obvious: for a threat or a visitor whose
        /// subjects are no longer on a map (dead, gone), the place is where they arrived. Null when it follows
        /// them (<paramref name="following"/>), and where the place is the event itself (a quake, a death).
        /// </summary>
        public static string JumpNote(string letterDefName, bool following)
        {
            if (following) return null;
            switch (letterDefName)
            {
                case "ThreatBig":
                case "ThreatSmall":
                case "NeutralEvent":
                case "PositiveEvent":
                    return Strings.Get("letters.whereArrived");
                default:
                    return null;
            }
        }

        /// <summary>The "Jump to" button's hover: what it does, then <see cref="JumpNote"/> where there is one.</summary>
        public static string JumpTip(string note) => note == null ? JumpTipText : JumpTipText + " " + note;

        /// <summary>The "Jump to" button's hover where it needs no note.</summary>
        public static string JumpTipText => Strings.Get("letters.jumpTip");

        /// <summary>The "Dismiss" button's hover.</summary>
        public static string DismissTip => Strings.Get("letters.dismiss");

        /// <summary>Where "Jump to" goes for <paramref name="letter"/>: see
        /// <see cref="JumpSpotFor(IReadOnlyList{JumpSpot}, EventLocationView)"/>. Null when it has nowhere.</summary>
        public static JumpSpot? JumpSpotFor(LetterView letter)
        {
            var now = new List<JumpSpot>(letter.LookTargetsNow.Count);
            foreach (LookTargetNow t in letter.LookTargetsNow) now.Add(new JumpSpot(t.Tile, t.Cell.x, t.Cell.z, true));
            return JumpSpotFor(now, letter.Location);
        }

        /// <summary>
        /// Where "Jump to" goes: with subjects on a map now (<paramref name="now"/>, the letter's
        /// <see cref="LetterView.LookTargetsNow"/>), the one of them nearest the middle of those on the first
        /// one's settlement, so a raid is looked at in the thick of it and the cell selected has someone on it;
        /// with none, where it happened (<paramref name="where"/>); null when that has no cell either.
        /// </summary>
        public static JumpSpot? JumpSpotFor(IReadOnlyList<JumpSpot> now, EventLocationView where)
        {
            if (now != null && now.Count > 0)
            {
                int tile = now[0].Tile;
                float sx = 0f, sz = 0f;
                int n = 0;
                foreach (JumpSpot s in now)
                {
                    if (s.Tile != tile) continue;
                    sx += s.X;
                    sz += s.Z;
                    n++;
                }
                float cx = sx / n, cz = sz / n;
                JumpSpot best = now[0];
                float bestD = float.MaxValue;
                foreach (JumpSpot s in now)
                {
                    if (s.Tile != tile) continue;
                    float d = (s.X - cx) * (s.X - cx) + (s.Z - cz) * (s.Z - cz);
                    if (d < bestD)
                    {
                        bestD = d;
                        best = s;
                    }
                }
                return new JumpSpot(tile, best.X, best.Z, true);
            }
            if (!CanJump(where)) return null;
            return new JumpSpot(where.Tile, where.Cell.Value.x, where.Cell.Value.z, false);
        }

        public static Color StripeColour(string letterDefName, bool isChoice)
        {
            string swatch = StripeSwatch(letterDefName);
            if (swatch != null && DefColors.TryPalette(swatch, out Color c)) return c;
            if (letterDefName == "ThreatBig" || letterDefName == "ThreatSmall") return UiStyle.RoofTile;
            return isChoice ? UiStyle.Copper : UiStyle.Thatch;
        }

        /// <summary>Whether a letter can be jumped to: it names a cell somewhere.</summary>
        public static bool CanJump(EventLocationView where) => where != null && where.Cell.HasValue;

        // ---- the screen ----

        public void Build()
        {
            if (_list != null) return;

            UiStyle.AddVerticalStack(gameObject, 0f, 0f);

            _feedbackRow = UiStyle.CreateRect("FeedbackRow", transform).gameObject;
            UiStyle.AddVerticalStack(_feedbackRow, UiStyle.Padding, 0f);
            _feedback = UiStyle.CreateText("Feedback", _feedbackRow.transform, UiStyle.SmallSize, UiStyle.Ink, FontStyles.Italic);
            _feedbackRow.SetActive(false);

            _list = UiScroll.Create(transform, horizontal: false, padding: UiStyle.Padding, spacing: UiStyle.Spacing * 3f);
            _empty = UiStyle.CreateText("Empty", _list, UiStyle.SmallSize, UiStyle.MutedInk, FontStyles.Italic);
            _empty.text = Strings.Get("letters.none");

            _answerHeading = Heading("AnswerHeading", _list, AnswerHeading);
            RectTransform news = UiStyle.CreateRect("NewsHeading", _list);
            UiStyle.AddHorizontalRun(news.gameObject, 0f, UiStyle.Padding);
            _newsHeading = news.gameObject;
            TextMeshProUGUI newsText = Heading("Text", news, NewsHeading);
            UiStyle.Size(newsText.gameObject, -1f, -1f).flexibleWidth = 1f;
            _dismissAll = UiStyle.CreateButton("DismissAll", news, UiStyle.Plank, UiStyle.Plaster, out TextMeshProUGUI all);
            all.text = Strings.Get("letters.clearNews");
            all.fontSize = UiStyle.SmallSize;
            all.textWrappingMode = TextWrappingModes.NoWrap;
            UiStyle.Size(_dismissAll.gameObject, 150f, ButtonHeight);
            UiTip.Set(_dismissAll, DismissAllTip);
            UiLever.Tag(_dismissAll, Lever.DismissLetter);
            _dismissAll.onClick.AddListener(DismissAllNews);
            _answerHeading.gameObject.SetActive(false);
            _newsHeading.SetActive(false);

            _older = UiStyle.CreateButton("Older", _list, UiStyle.Daub, UiStyle.TimberDark, out _olderLabel);
            _olderLabel.fontSize = UiStyle.SmallSize;
            UiStyle.Size(_older.gameObject, 240f, 26f);
            UiLever.Tag(_older, Lever.ShowOlderLetters);
            UiTip.Set(_older, Strings.Get("letters.olderTip"));
            _older.onClick.AddListener(ShowOlder);
            _older.gameObject.SetActive(false);
        }

        private TextMeshProUGUI _answerHeading;
        private GameObject _newsHeading;
        private Button _dismissAll;
        private readonly List<string> _shownHeadings = new List<string>();
        private float _answerAt;

        /// <summary>The group headings as drawn, top to bottom.</summary>
        public IReadOnlyList<string> ShownHeadings => _shownHeadings;

        /// <summary>Whether "Dismiss all news" is on the page.</summary>
        public bool ShownDismissAll => _dismissAll != null && _dismissAll.gameObject.activeInHierarchy;

        private static TextMeshProUGUI Heading(string name, Transform parent, string text)
        {
            // The same heading as every page (UiPage): small ruled-ledger capitals.
            TextMeshProUGUI heading = UiPage.Heading(UiStyle.CreateText(name, parent, UiStyle.SmallSize, UiStyle.MutedInk));
            heading.text = text;
            return heading;
        }

        /// <summary>
        /// Cards drawn at once, newest first: the letter stack keeps every letter until it is dismissed, so a long game
        /// would otherwise build a row for each (soak 2026-12-07: the page's rows grew with the letters). The rest
        /// stay a click away (<see cref="ShowOlder"/>); the page starts at one page again each time it opens.
        /// </summary>
        public const int PageSize = 40;

        private int _limit = PageSize;
        private Button _older;
        private TextMeshProUGUI _olderLabel;
        private int _olderShown = -1;

        /// <summary>How many cards the page draws now.</summary>
        public int Limit => _limit;

        /// <summary>The older-letters button's face, or null when every card is drawn.</summary>
        public string ShownOlder => _older != null && _older.gameObject.activeSelf ? _olderLabel.text : null;

        /// <summary>The button's face: "Older letters (12 more)".</summary>
        public static string OlderText(int more) => Strings.Format("letters.older", more.ToString(System.Globalization.CultureInfo.InvariantCulture));

        /// <summary>Draws the next page of older letters at the next render, as the button under the cards does.</summary>
        public void ShowOlder()
        {
            _limit += PageSize;
            _olderShown = -1;
        }

        /// <summary>Back to one page: the window does this when the page is left.</summary>
        public void FirstPage() => _limit = PageSize;

        public void Render(IReadOnlyList<LetterView> letters, IReadOnlyList<PendingLetterView> pending) =>
            Render(letters, pending, null);

        /// <summary>As <see cref="Render(IReadOnlyList{LetterView}, IReadOnlyList{PendingLetterView})"/>, with the
        /// civilizations a quest offer's sender is looked up in for what they hold against us.</summary>
        public void Render(IReadOnlyList<LetterView> letters, IReadOnlyList<PendingLetterView> pending,
            IReadOnlyList<FactionRelationView> civilizations)
        {
            Build();
            _civilizations = civilizations;
            _shown.Clear();
            _shownTerms.Clear();

            List<List<LetterView>> cards = Cards(letters);
            _empty.gameObject.SetActive(cards.Count == 0);
            int shown = Mathf.Min(cards.Count, _limit);
            while (_rows.Count < shown) _rows.Add(CreateRow());

            for (int i = 0; i < _rows.Count; i++)
            {
                Row row = _rows[i];
                row.Root.SetActive(i < shown);
                if (i < shown) Apply(row, cards[i], PendingFor(cards[i][cards[i].Count - 1].LetterID, pending));
            }

            // Questions under their heading, then the news under its own, with the button that clears it.
            int answers = Mathf.Min(AnswerCount(cards), shown);
            bool anyNews = cards.Count > AnswerCount(cards);
            _shownHeadings.Clear();
            _answerHeading.gameObject.SetActive(answers > 0);
            _newsHeading.SetActive(anyNews);
            if (answers > 0) _shownHeadings.Add(AnswerHeading);
            if (anyNews) _shownHeadings.Add(NewsHeading);
            int at = 0;
            Place(_empty.transform, ref at);
            Place(_answerHeading.transform, ref at);
            for (int i = 0; i < answers; i++) Place(_rows[i].Root.transform, ref at);
            Place(_newsHeading.transform, ref at);
            for (int i = answers; i < shown; i++) Place(_rows[i].Root.transform, ref at);

            int more = cards.Count - shown;
            if (_older.gameObject.activeSelf != more > 0) _older.gameObject.SetActive(more > 0);
            if (more > 0 && more != _olderShown)
            {
                _olderShown = more;
                _olderLabel.text = OlderText(more);
            }
            // Under the cards, which are added after it as the page grows.
            if (more > 0 && _older.transform.GetSiblingIndex() != _older.transform.parent.childCount - 1)
                _older.transform.SetAsLastSibling();
        }

        private static void Place(Transform t, ref int at)
        {
            if (t.GetSiblingIndex() != at) t.SetSiblingIndex(at);
            at++;
        }

        private void DismissAllNews()
        {
            int done = 0;
            string refusal = null;
            foreach (string id in NewsIDs(GodViewSnapshot.Capture().Letters))
            {
                GodCommandResult result = GodCommands.DismissLetter(id);
                if (result.Outcome == GodCommandOutcome.Done) done++;
                else if (refusal == null) refusal = result.Reason;
            }
            ShowAnswer(DismissAllText(done, refusal), refusal == null);
            GodViewSnapshot after = GodViewSnapshot.Capture();
            Render(after.Letters, after.PendingLetters, after.Civilizations);
        }

        /// <summary>Clicks "Dismiss all news", as a player would. False when it is not on the page.</summary>
        public bool ClickDismissAll()
        {
            if (!ShownDismissAll) return false;
            _dismissAll.onClick.Invoke();
            return true;
        }

        private void Apply(Row row, List<LetterView> card, PendingLetterView asking)
        {
            IReadOnlyList<PendingLetterChoiceView> choices = asking != null ? asking.Choices : System.Array.Empty<PendingLetterChoiceView>();
            LetterView letter = card[card.Count - 1];
            QuestOfferView offer = letter.IsChoice ? asking?.Quest : null;
            bool research = letter.DefName == ResearchFinished;
            row.LetterID = letter.LetterID;
            row.LetterIDs.Clear();
            foreach (LetterView l in card) row.LetterIDs.Add(l.LetterID);
            string label = CardLabel(card);
            row.Label.text = label;
            // Each letter on a folded card, with its date, in the title's hover: the face says what, the tip says when.
            string tip = CardTip(card);
            if (tip != null || UiTip.Of(row.Label) != null) UiTip.Set(row.Label, tip);
            row.When.text = WhenText(letter);
            UiTip.Set(row.When, WhenFullText(letter));
            // The date keeps its whole width; a long title wraps instead of pushing it into the buttons.
            FitWhen(row.When);
            JumpSpot? spot = research ? null : JumpSpotFor(letter);
            string note = spot.HasValue ? JumpNote(letter.DefName, spot.Value.Following) : null;
            // A quest offer opens on its sentence; its terms follow one to a line instead of the letter's block.
            // Round 2 of the text cleanup: what happened on the face, the full account and its reason a hover away.
            string body = offer != null ? offer.Description : FaceText(letter);
            // Where "Jump to" goes is a hover on the button, not a line on every card (UI round 2).
            row.Text.text = body;
            string bodyTip = offer != null ? null : FaceTip(letter);
            if (bodyTip != null || UiTip.Of(row.Text) != null) UiTip.Set(row.Text, bodyTip);
            row.Text.gameObject.SetActive(!research);
            ApplyTerms(row, offer, letter.IsChoice ? asking?.TimeLeftText : null);
            row.Stripe.color = StripeColour(letter.DefName, letter.IsChoice);
            // What it is about where there is a picture for it (the disease, the animal, the raiders), else its kind.
            Sprite icon = UiArt.Icon(UiArt.Subjects, letter.SubjectDefName) ?? UiArt.Icon(UiArt.Letters, letter.DefName);
            row.Icon.sprite = icon;
            row.Icon.gameObject.SetActive(icon != null);

            row.Spot = spot;
            bool jump = spot.HasValue;
            row.Jump.gameObject.SetActive(jump);
            if (jump) UiTip.Set(row.Jump, JumpTip(note));
            row.Dismiss.gameObject.SetActive(!letter.IsChoice);
            string controls = jump ? Strings.Get("letters.jumpTo") : "";
            if (!letter.IsChoice) controls += (controls.Length > 0 ? ", " : "") + Strings.Get("letters.dismiss");

            int count = letter.IsChoice ? choices.Count : 0;
            while (row.Choices.Count < count) row.Choices.Add(CreateChoice(row));
            for (int c = 0; c < row.Choices.Count; c++)
            {
                Choice choice = row.Choices[c];
                choice.Button.gameObject.SetActive(c < count);
                if (c >= count) continue;
                choice.Index = choices[c].Index;
                choice.Label.text = choices[c].Label;
                FitChoice(choice);
                // An answer the core would refuse now stays on the card, greyed, with the core's reason on hover:
                // the player sees the option exists and why it is shut, instead of pressing it to find out.
                bool open = choices[c].CanChooseNow;
                choice.Button.interactable = open;
                choice.Label.color = open ? UiStyle.TimberDark : UiStyle.MutedInk;
                UiTip.Set(choice.Button, QuestTerms.ClosedTip(choices[c].Refusal));
                controls += (controls.Length > 0 ? ", " : "") + (open ? choices[c].Label : Strings.Format("letters.closedChoice", choices[c].Label));
            }
            row.ChoiceRun.SetActive(count > 0);
            _shown.Add(label + " | " + row.When.text + " | " + controls);
        }

        private void ApplyTerms(Row row, QuestOfferView offer, string letterTimeLeft)
        {
            List<TermLine> lines = QuestTerms.Lines(offer, letterTimeLeft, _civilizations);
            row.Terms.SetActive(lines.Count > 0);
            while (row.TermRows.Count < lines.Count) row.TermRows.Add(CreateTerm(row));
            for (int t = 0; t < row.TermRows.Count; t++)
            {
                Term term = row.TermRows[t];
                term.Root.SetActive(t < lines.Count);
                if (t >= lines.Count) continue;
                TermLine line = lines[t];
                term.Label.text = line.ShownLabel;
                term.Value.text = line.Value;
                term.Value.color = line.Tone == TermTone.Bad ? UiStyle.RefusalInk : line.Tone == TermTone.Good ? UiStyle.GoodInk : UiStyle.Ink;
                _shownTerms.Add(line.ToString());
            }
        }

        private Term CreateTerm(Row row)
        {
            var term = new Term();
            RectTransform line = UiStyle.CreateRect("Term", row.Terms.transform);
            // Top-aligned: a value that wraps to two lines keeps its label beside its first.
            UiStyle.AddHorizontalRun(line.gameObject, 0f, UiStyle.Spacing).childAlignment = TextAnchor.UpperLeft;
            term.Root = line.gameObject;
            term.Label = UiStyle.CreateText("Label", line, UiStyle.SmallSize, UiStyle.MutedInk, FontStyles.Bold);
            term.Label.alignment = TextAlignmentOptions.TopLeft;
            UiStyle.Size(term.Label.gameObject, TermLabelWidth, -1f);
            term.Value = UiStyle.CreateText("Value", line, UiStyle.SmallSize, UiStyle.Ink);
            term.Value.alignment = TextAlignmentOptions.TopLeft;
            UiStyle.Size(term.Value.gameObject, -1f, -1f).flexibleWidth = 1f;
            return term;
        }

        private Row CreateRow()
        {
            var row = new Row();
            RectTransform root = UiStyle.CreateRect("Letter", _list);
            VerticalLayoutGroup stack = UiStyle.AddVerticalStack(root.gameObject, 0f, 2f);
            row.Root = root.gameObject;

            // The card: the frame under everything, its kind stripe over it, the icon in the well.
            Sprite card = UiArt.Frame("LetterCard");
            Sprite stripeArt = UiArt.Frame("LetterCard_Stripe");
            Image back = UiStyle.AddFill(root.gameObject, card != null ? Color.white : UiStyle.PanelFill);
            back.raycastTarget = false;
            RectTransform stripe = UiStyle.CreateRect("Stripe", root);
            stripe.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            row.Stripe = UiStyle.AddFill(stripe.gameObject, UiStyle.Thatch);
            row.Stripe.raycastTarget = false;
            if (card != null && stripeArt != null)
            {
                back.sprite = card;
                back.type = Image.Type.Sliced;
                row.Stripe.sprite = stripeArt;
                row.Stripe.type = Image.Type.Sliced;
                UiStyle.Stretch(stripe, 0f);
            }
            else
            {
                stripe.anchorMin = Vector2.zero;
                stripe.anchorMax = new Vector2(0f, 1f);
                stripe.pivot = new Vector2(0f, 0.5f);
                stripe.sizeDelta = new Vector2(StripeWidth, 0f);
                stripe.anchoredPosition = Vector2.zero;
            }
            RectTransform slot = UiStyle.CreateRect("Icon", root);
            slot.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            slot.anchorMin = slot.anchorMax = new Vector2(0f, 1f);
            slot.pivot = new Vector2(0f, 1f);
            slot.anchoredPosition = new Vector2(SlotX, -SlotY);
            slot.sizeDelta = new Vector2(SlotSize, SlotSize);
            row.Icon = slot.gameObject.AddComponent<Image>();
            row.Icon.raycastTarget = false;
            row.Icon.preserveAspect = true;
            int pad = Mathf.RoundToInt(UiStyle.Padding);
            stack.padding = new RectOffset(Mathf.RoundToInt(TextStart), pad, Mathf.RoundToInt(SlotY), pad);

            RectTransform top = UiStyle.CreateRect("Top", root);
            UiStyle.AddHorizontalRun(top.gameObject, 0f, UiStyle.Padding);

            row.Label = UiStyle.CreateText("Label", top, UiStyle.BodySize, UiStyle.Ink, FontStyles.Bold);
            UiStyle.Size(row.Label.gameObject, -1f, -1f).flexibleWidth = 1f;
            row.When = UiStyle.CreateText("When", top, UiStyle.SmallSize, UiStyle.MutedInk);
            row.When.textWrappingMode = TextWrappingModes.NoWrap;
            UiStyle.Size(row.When.gameObject, -1f, -1f);

            row.Dismiss = UiStyle.CreateButton("Dismiss", top, UiStyle.Plank, UiStyle.Plaster, out TextMeshProUGUI dismiss);
            dismiss.text = Strings.Get("letters.dismiss");
            dismiss.fontSize = UiStyle.SmallSize;
            // A cross, as on any notification you can clear, with the word on hover; the word where there is no art.
            Sprite cross = UiArt.Icon(UiArt.Actions, "Dismiss");
            UiGlyph.Set(row.Dismiss, dismiss, cross, UiStyle.Plaster);
            UiTip.Set(row.Dismiss, DismissTip);
            UiStyle.Size(row.Dismiss.gameObject, cross != null ? ButtonHeight : DismissWidth, ButtonHeight);
            UiLever.Tag(row.Dismiss, Lever.DismissLetter);
            row.Dismiss.onClick.AddListener(() =>
            {
                GodCommandResult result = null;
                foreach (string id in new List<string>(row.LetterIDs)) result = GodCommands.DismissLetter(id);
                if (result != null) Show(result);
            });

            row.Jump = UiStyle.CreateButton("JumpTo", top, UiStyle.Thatch, UiStyle.TimberDark, out TextMeshProUGUI jump);
            jump.text = Strings.Get("letters.jumpTo");
            jump.fontSize = UiStyle.SmallSize;
            // A locate mark, as a map app's "show me" button, with what it shows on hover.
            Sprite locate = UiArt.Icon(UiArt.Actions, "JumpTo");
            UiGlyph.Set(row.Jump, jump, locate, UiStyle.TimberDark);
            UiTip.Set(row.Jump, JumpTipText);
            UiStyle.Size(row.Jump.gameObject, locate != null ? ButtonHeight : JumpWidth, ButtonHeight);
            UiLever.Tag(row.Jump, Lever.JumpToEvent);
            row.Jump.onClick.AddListener(() =>
            {
                if (row.Spot.HasValue) _jump?.Invoke(row.Spot.Value);
            });
            row.Jump.transform.SetSiblingIndex(row.Dismiss.transform.GetSiblingIndex());

            row.Text = UiStyle.CreateText("Text", root, UiStyle.SmallSize, UiStyle.Ink);

            RectTransform terms = UiStyle.CreateRect("Terms", root);
            UiStyle.AddVerticalStack(terms.gameObject, 0f, 1f);
            row.Terms = terms.gameObject;
            row.Terms.SetActive(false);

            RectTransform run = UiStyle.CreateRect("Choices", root);
            // Top-aligned: a wrapped answer stands two lines tall beside its one-line neighbours.
            UiStyle.AddHorizontalRun(run.gameObject, 0f, UiStyle.Spacing).childAlignment = TextAnchor.UpperLeft;
            row.ChoiceRun = run.gameObject;
            return row;
        }

        private Choice CreateChoice(Row row)
        {
            var choice = new Choice();
            choice.Button = UiStyle.CreateButton("Choice", row.ChoiceRun.transform, UiStyle.Thatch, UiStyle.TimberDark, out choice.Label);
            choice.Label.fontSize = UiStyle.SmallSize;
            choice.Label.textWrappingMode = TextWrappingModes.NoWrap;
            // Sized to its label on each render (FitChoice).
            UiStyle.Size(choice.Button.gameObject, ChoiceMinWidth, ButtonHeight);
            UiLever.Tag(choice.Button, Lever.ResolveLetterChoice);
            choice.Button.onClick.AddListener(() => Show(GodCommands.ResolveLetterChoice(row.LetterID, choice.Index)));
            return choice;
        }

        private void Show(GodCommandResult result)
        {
            ShowAnswer(result.Reason, result.Outcome == GodCommandOutcome.Done);
            GodViewSnapshot after = GodViewSnapshot.Capture();
            Render(after.Letters, after.PendingLetters, after.Civilizations);
        }

        private void ShowAnswer(string text, bool done)
        {
            _feedbackRow.SetActive(true);
            _feedback.text = text;
            _feedback.color = done ? UiStyle.Ink : UiStyle.RefusalInk;
            _answerAt = Time.unscaledTime;
            UiCues.Answer(done);
        }

        // The answer to the last press goes after a few seconds and when the page is hidden (UiAnswerLine).
        private void Update()
        {
            if (_feedbackRow != null && _feedbackRow.activeSelf && UiAnswerLine.Expired(_answerAt, Time.unscaledTime))
                _feedbackRow.SetActive(false);
        }

        private void OnDisable() => ClearAnswer();

        /// <summary>Takes the answer to the last press off the page: the window does this when the page is left, as
        /// edit mode runs no <c>OnDisable</c>.</summary>
        public void ClearAnswer()
        {
            if (_feedbackRow != null && _feedbackRow.activeSelf) _feedbackRow.SetActive(false);
        }

        /// <summary>
        /// An answer button's size for a label <paramref name="textWidth"/> wide on one line, and
        /// <paramref name="wrappedHeight"/> tall when wrapped at the widest button: the label's own width with room
        /// either side, at least <see cref="ChoiceMinWidth"/>; past <see cref="ChoiceMaxWidth"/> the widest, and tall
        /// enough for the wrapped lines. A fixed 150 pixels cut "Accept, and send the caravan" off into the next
        /// button (UX review, 2026-12-22).
        /// </summary>
        public static Vector2 ChoiceSize(float textWidth, float wrappedHeight)
        {
            float w = Mathf.Ceil(textWidth) + 2f * ChoicePad;
            if (w <= ChoiceMaxWidth) return new Vector2(Mathf.Max(ChoiceMinWidth, w), ButtonHeight);
            return new Vector2(ChoiceMaxWidth, Mathf.Max(ButtonHeight, Mathf.Ceil(wrappedHeight) + 6f));
        }

        /// <summary>Whether a label <paramref name="textWidth"/> wide wraps on its button (<see cref="ChoiceSize"/>).</summary>
        public static bool ChoiceWraps(float textWidth) => Mathf.Ceil(textWidth) + 2f * ChoicePad > ChoiceMaxWidth;

        private static void FitChoice(Choice choice)
        {
            TextMeshProUGUI label = choice.Label;
            Vector2 oneLine = label.GetPreferredValues(label.text);
            bool wraps = ChoiceWraps(oneLine.x);
            label.textWrappingMode = wraps ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
            float wrapped = wraps ? label.GetPreferredValues(label.text, ChoiceMaxWidth - 2f * ChoicePad, 0f).y : 0f;
            Vector2 size = ChoiceSize(oneLine.x, wrapped);
            UiStyle.Size(choice.Button.gameObject, size.x, size.y);
        }

        /// <summary>The first shown answer button's size for <paramref name="letterID"/>, for a test; zero for none.</summary>
        public Vector2 ShownChoiceSize(string letterID)
        {
            foreach (Row row in _rows)
            {
                if (!row.Root.activeSelf || row.LetterID != letterID) continue;
                foreach (Choice c in row.Choices)
                {
                    if (!c.Button.gameObject.activeSelf) continue;
                    LayoutElement e = c.Button.GetComponent<LayoutElement>();
                    return new Vector2(e.preferredWidth, e.preferredHeight);
                }
            }
            return Vector2.zero;
        }

        /// <summary>Holds the date at the width of its text, so the row's layout shrinks the title (which wraps) and
        /// never the date. Public for an EditMode test.</summary>
        public static void FitWhen(TextMeshProUGUI when)
        {
            LayoutElement size = when.GetComponent<LayoutElement>();
            float w = Mathf.Ceil(when.preferredWidth);
            size.minWidth = w;
            size.preferredWidth = w;
        }

        /// <summary>Clicks Dismiss on the letter <paramref name="letterID"/>, as a player would. False when
        /// that letter has no Dismiss on screen.</summary>
        public bool ClickDismiss(string letterID)
        {
            foreach (Row row in _rows)
            {
                if (row.Root.activeSelf && row.LetterID == letterID && row.Dismiss.gameObject.activeSelf)
                {
                    row.Dismiss.onClick.Invoke();
                    return true;
                }
            }
            return false;
        }

        /// <summary>Clicks "Jump to" on the letter <paramref name="letterID"/>, as a player would. False when
        /// that letter has none on screen or the jump went nowhere.</summary>
        public bool ClickJump(string letterID)
        {
            foreach (Row row in _rows)
            {
                if (row.Root.activeSelf && row.LetterID == letterID && row.Jump.gameObject.activeSelf)
                {
                    return _jump != null && row.Spot.HasValue && _jump(row.Spot.Value);
                }
            }
            return false;
        }

        private sealed class Row
        {
            public GameObject Root;
            public Image Stripe;
            public Image Icon;
            public Button Jump;
            public JumpSpot? Spot;
            public TextMeshProUGUI Label;
            public TextMeshProUGUI When;
            public TextMeshProUGUI Text;
            public Button Dismiss;
            public GameObject Terms;
            public readonly List<Term> TermRows = new List<Term>();
            public GameObject ChoiceRun;
            public readonly List<Choice> Choices = new List<Choice>();
            public string LetterID;
            public readonly List<string> LetterIDs = new List<string>();
        }

        private sealed class Term
        {
            public GameObject Root;
            public TextMeshProUGUI Label;
            public TextMeshProUGUI Value;
        }

        private sealed class Choice
        {
            public Button Button;
            public TextMeshProUGUI Label;
            public int Index;
        }
    }

    /// <summary>Where a letter's "Jump to" goes: a settlement's tile and a cell on it. <see cref="Following"/>
    /// when it is where the letter's subjects stand now rather than where it happened.</summary>
    public readonly struct JumpSpot
    {
        public JumpSpot(int tile, int x, int z, bool following)
        {
            Tile = tile;
            X = x;
            Z = z;
            Following = following;
        }

        public int Tile { get; }
        public int X { get; }
        public int Z { get; }
        public bool Following { get; }
    }
}
