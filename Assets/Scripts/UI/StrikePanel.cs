using System.Collections.Generic;
using System.Globalization;
using SimWorld.God.View;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace SimWorldHost.UI
{
    /// <summary>
    /// The Strike screen of the <see cref="RegisterWindow"/>: every enemy camp within a war party's march of one of
    /// our towns (<see cref="GodViewSnapshot.StrikeOptions"/>), one row per town and camp, and every war party away
    /// now (<see cref="GodViewSnapshot.StrikesUnderway"/>).
    ///
    /// <para/><b>What a row offers is what the seam offers.</b> When <see cref="StrikeOptionView.CanStrike"/> holds,
    /// the row has a party size picker bounded by one and <see cref="StrikeOptionView.AbleFighters"/> (the option's
    /// own word for the most the command accepts) and a Send button that calls <see cref="GodCommands.StrikeCamp"/>
    /// with the row's two tiles and that number. When it does not, the row has no controls and shows
    /// <see cref="StrikeOptionView.Reason"/>, verbatim. The command's answer, done or refused, is shown verbatim on
    /// the feedback line; a row drawn before the world moved on can still be refused, and the refusal is the core's.
    ///
    /// <para/><b>The lever test.</b> The town's own fighters muster, its granary provisions them, they march and
    /// fight in the simulation, and the dead are real. Nothing here sets a value; the picked party size is host
    /// state until Send hands it to the command. A small party against a large band is not refused here or there.
    ///
    /// <para/><b>Send asks twice</b> (<see cref="UiConfirm"/>): the dead are real and cannot be called back. The confirm
    /// face says the odds, "Confirm: 5 against 7 fighters", from the camp's own count. A new row starts at the camp's
    /// fighters (<see cref="DefaultFighters"/>), not at one: a party of one against a band is a death, and the
    /// player who wants fewer can still pick fewer.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class StrikePanel : MonoBehaviour
    {
        private const float ButtonHeight = 26f;
        private const float StepWidth = 30f;
        private const float AllWidth = 48f;
        private const float CountWidth = 32f;
        private const float SendWidth = 240f;
        private const float StripeWidth = 4f;

        private readonly List<Row> _rows = new List<Row>();
        private readonly List<TextMeshProUGUI> _parties = new List<TextMeshProUGUI>();
        private readonly List<string> _shown = new List<string>();
        private readonly List<string> _shownParties = new List<string>();
        private readonly Dictionary<long, int> _picked = new Dictionary<long, int>();
        private RectTransform _list;
        private RectTransform _rule;
        private RectTransform _away;
        private GameObject _feedbackRow;
        private TextMeshProUGUI _feedback;
        private float _answerAt;
        private TextMeshProUGUI _empty;
        private TextMeshProUGUI _noneAway;
        private TextMeshProUGUI _explainer;

        /// <summary>Rows as drawn: "title | details | controls", the last "-, 3, +, All, Send 3 fighters" when the
        /// strike can go, the core's reason when it cannot.</summary>
        public IReadOnlyList<string> ShownRows => _shown;

        /// <summary>Parties away as drawn: "title when".</summary>
        public IReadOnlyList<string> ShownParties => _shownParties;

        public string ShownEmpty => _empty != null && _empty.gameObject.activeSelf ? _empty.text : null;

        public string ShownNoneAway => _noneAway != null && _noneAway.gameObject.activeSelf ? _noneAway.text : null;

        /// <summary>The explainer line as shown, and the whole explainer on its hover.</summary>
        public string ShownExplainer => _explainer != null ? _explainer.text : null;

        public string ShownExplainerTip => UiHelpLine.TipOf(_explainer);

        public string ShownFeedback => _feedbackRow != null && _feedbackRow.activeSelf ? _feedback.text : null;

        private static long Key(int fromTile, int campTile) => ((long)fromTile << 32) | (uint)campTile;

        /// <summary>The party size picked for the town on <paramref name="fromTile"/> against the camp on
        /// <paramref name="campTile"/>, bounded by what the row's option allows. Host state: nothing reaches the
        /// simulation until Send. Returns the size now picked; zero when there is no such row or it cannot go.</summary>
        public int SetFighters(int fromTile, int campTile, int fighters)
        {
            Row row = Find(fromTile, campTile);
            if (row == null || !row.CanStrike) return 0;
            int n = StrikeTerms.ClampFighters(fighters, row.Able);
            _picked[Key(fromTile, campTile)] = n;
            ShowPicked(row, n);
            return n;
        }

        /// <summary>The size the row would send now; zero when there is no such row or it cannot go.</summary>
        public int PickedFighters(int fromTile, int campTile)
        {
            Row row = Find(fromTile, campTile);
            return row == null || !row.CanStrike ? 0 : row.Picked;
        }

        /// <summary>
        /// The party size a new row starts at: as many as the camp has fighting, within what the town can send. Even
        /// numbers is the least a war party sets out with; armies of every age have wanted more than the defender
        /// has, not fewer, and a smaller party is the player's call to make, not the screen's. At least one, so the
        /// row always has a party to send; zero when the town can send nobody.
        /// </summary>
        public static int DefaultFighters(int able, int campFighters) =>
            StrikeTerms.ClampFighters(campFighters < 1 ? 1 : campFighters, able);

        /// <summary>The Send button's face after the first press: "Confirm: 5 against 7 fighters", the party against
        /// the camp's fighters; without the camp's count, "Confirm: send 5".</summary>
        public static string ConfirmLabel(int sent, int campFighters) =>
            campFighters >= 0
                ? UiConfirm.ConfirmText(Count(sent) + " against " + Count(campFighters) + (campFighters == 1 ? " fighter" : " fighters"))
                : UiConfirm.ConfirmText("send " + Count(sent));

        /// <summary>Send's hover: what the button does and what it risks.</summary>
        public static string SendTip(StrikeOptionView o, int sent) =>
            "Sends " + Count(sent) + " of " + o.FromName + "'s fighters with food from its granary to fight " + Count(o.FightingMen)
            + " at " + o.CampName + ". Those who fall do not come back. Asks twice.";

        private static string Count(int n) => n.ToString(CultureInfo.InvariantCulture);

        // ---- the screen ----

        public void Build()
        {
            if (_list != null) return;

            UiStyle.AddVerticalStack(gameObject, 0f, 0f);

            RectTransform top = UiStyle.CreateRect("Notes", transform);
            UiStyle.AddVerticalStack(top.gameObject, UiStyle.Padding, 2f);
            _explainer = UiHelpLine.Create("Explainer", top, StrikeTerms.ExplainerShort, StrikeTerms.Explainer, UiStyle.MutedInk);
            _feedbackRow = UiStyle.CreateText("Feedback", top, UiStyle.SmallSize, UiStyle.Ink, FontStyles.Italic).gameObject;
            _feedback = _feedbackRow.GetComponent<TextMeshProUGUI>();
            _feedbackRow.SetActive(false);

            _list = UiScroll.Create(transform, horizontal: false, padding: UiStyle.Padding, spacing: UiStyle.Spacing * 2f);
            _empty = UiStyle.CreateText("Empty", _list, UiStyle.SmallSize, UiStyle.MutedInk, FontStyles.Italic);
            _empty.text = StrikeTerms.NoCamp;

            // Parties away sit under the camps, in the same scroll, behind a trim rule.
            _rule = UiStyle.CreateRect("Rule", _list);
            UiStyle.AddFill(_rule.gameObject, UiStyle.Trim).raycastTarget = false;
            UiStyle.Size(_rule.gameObject, -1f, 2f);
            _away = UiStyle.CreateRect("Away", _list);
            UiStyle.AddVerticalStack(_away.gameObject, 0f, 2f);
            UiStyle.CreateText("AwayHeading", _away, UiStyle.BodySize, UiStyle.Ink, FontStyles.Bold).text = StrikeTerms.AwayHeading;
            _noneAway = UiStyle.CreateText("NoneAway", _away, UiStyle.SmallSize, UiStyle.MutedInk, FontStyles.Italic);
            _noneAway.text = StrikeTerms.NoneAway;
        }

        /// <summary>Draws <paramref name="options"/> and <paramref name="underway"/> as the seam gave them, times
        /// counted from <paramref name="ticksNow"/>, the same snapshot's tick.</summary>
        public void Render(IReadOnlyList<StrikeOptionView> options, IReadOnlyList<StrikeUnderwayView> underway, int ticksNow)
        {
            Build();
            _shown.Clear();
            _shownParties.Clear();

            _empty.gameObject.SetActive(options.Count == 0);
            while (_rows.Count < options.Count) _rows.Add(CreateRow());
            for (int i = 0; i < _rows.Count; i++)
            {
                Row row = _rows[i];
                row.Root.SetActive(i < options.Count);
                if (i < options.Count) Apply(row, options[i]);
            }
            // The rule and the parties stay below every row the list has grown.
            _rule.SetAsLastSibling();
            _away.SetAsLastSibling();

            _noneAway.gameObject.SetActive(underway.Count == 0);
            while (_parties.Count < underway.Count)
                _parties.Add(UiStyle.CreateText("Party", _away, UiStyle.SmallSize, UiStyle.Ink));
            for (int i = 0; i < _parties.Count; i++)
            {
                TextMeshProUGUI line = _parties[i];
                line.gameObject.SetActive(i < underway.Count);
                if (i >= underway.Count) continue;
                StrikeUnderwayView p = underway[i];
                line.text = StrikeTerms.PartyTitle(p) + " " + StrikeTerms.PartyWhen(p, ticksNow);
                _shownParties.Add(line.text);
            }
        }

        private void Apply(Row row, StrikeOptionView o)
        {
            row.FromTile = o.FromTile;
            row.CampTile = o.CampTile;
            row.CanStrike = o.CanStrike;
            row.Able = o.AbleFighters;
            row.CampFighters = o.FightingMen;
            row.Option = o;
            row.Title.text = StrikeTerms.Title(o);
            row.Details.text = StrikeTerms.Details(o);
            row.Stripe.color = o.CanStrike ? UiStyle.RoofTile : UiStyle.Daub;

            row.Controls.gameObject.SetActive(o.CanStrike);
            row.Reason.gameObject.SetActive(!o.CanStrike);
            row.Reason.text = o.CanStrike ? "" : o.Reason;

            string controls;
            if (o.CanStrike)
            {
                // A size picked before keeps, within what the town can send now; a new row starts at the camp's
                // fighters (DefaultFighters).
                if (!_picked.TryGetValue(Key(o.FromTile, o.CampTile), out int wanted)) wanted = DefaultFighters(o.AbleFighters, o.FightingMen);
                int n = StrikeTerms.ClampFighters(wanted, o.AbleFighters);
                _picked[Key(o.FromTile, o.CampTile)] = n;
                ShowPicked(row, n);
                controls = StrikeTerms.FewerLabel + ", " + row.Count.text + ", " + StrikeTerms.MoreLabel + ", "
                    + StrikeTerms.AllLabel + ", " + row.SendLabel.text;
            }
            else
            {
                row.Picked = 0;
                controls = o.Reason;
            }
            _shown.Add(row.Title.text + " | " + row.Details.text + " | " + controls);
        }

        private static void ShowPicked(Row row, int n)
        {
            row.Picked = n;
            row.Count.text = n.ToString(CultureInfo.InvariantCulture);
            row.SendLabel.text = StrikeTerms.SendLabel(n);
            // The subject is the town, the camp and the size: a confirm armed for five does not send six.
            row.Confirm.Describe(row.FromTile + ">" + row.CampTile + ":" + n, row.SendLabel.text, ConfirmLabel(n, row.CampFighters));
            if (row.Option != null) UiTip.Set(row.Send, SendTip(row.Option, n));
        }

        private Row CreateRow()
        {
            var row = new Row();
            RectTransform root = UiStyle.CreateRect("Camp", _list);
            UiStyle.AddHorizontalRun(root.gameObject, 0f, UiStyle.Padding);
            row.Root = root.gameObject;

            RectTransform stripe = UiStyle.CreateRect("Stripe", root);
            row.Stripe = UiStyle.AddFill(stripe.gameObject, UiStyle.RoofTile);
            row.Stripe.raycastTarget = false;
            UiStyle.Size(stripe.gameObject, StripeWidth, -1f).flexibleHeight = 1f;

            RectTransform body = UiStyle.CreateRect("Body", root);
            UiStyle.AddVerticalStack(body.gameObject, 0f, 2f);
            UiStyle.Size(body.gameObject, -1f, -1f).flexibleWidth = 1f;

            row.Title = UiStyle.CreateText("Title", body, UiStyle.BodySize, UiStyle.Ink, FontStyles.Bold);
            row.Details = UiStyle.CreateText("Details", body, UiStyle.SmallSize, UiStyle.MutedInk);

            RectTransform run = UiStyle.CreateRect("Controls", body);
            UiStyle.AddHorizontalRun(run.gameObject, 0f, UiStyle.Spacing);
            row.Controls = run;

            Step(row, run, "Fewer", StrikeTerms.FewerLabel, StepWidth, () => row.Picked - 1);
            row.Count = UiStyle.CreateText("Count", run, UiStyle.BodySize, UiStyle.Ink, FontStyles.Bold);
            row.Count.alignment = TextAlignmentOptions.Center;
            UiStyle.Size(row.Count.gameObject, CountWidth, ButtonHeight);
            Step(row, run, "More", StrikeTerms.MoreLabel, StepWidth, () => row.Picked + 1);
            Step(row, run, "All", StrikeTerms.AllLabel, AllWidth, () => row.Able);

            row.Send = UiStyle.CreateButton("Send", run, UiStyle.RoofTile, UiStyle.Plaster, out row.SendLabel);
            row.SendLabel.fontSize = UiStyle.SmallSize;
            UiStyle.Size(row.Send.gameObject, SendWidth, ButtonHeight);
            UiLever.Tag(row.Send, Lever.StrikeCamp);
            // One confirm for the row's lifetime; it reads the row's tiles and size as drawn now.
            row.Confirm = UiConfirm.Attach(row.Send, row.SendLabel, () => Show(GodCommands.StrikeCamp(row.FromTile, row.CampTile, row.Picked)));

            row.Reason = UiStyle.CreateText("Reason", body, UiStyle.SmallSize, UiStyle.RefusalInk);
            return row;
        }

        private void Step(Row row, Transform run, string name, string label, float width, System.Func<int> to)
        {
            Button button = UiStyle.CreateButton(name, run, UiStyle.Thatch, UiStyle.TimberDark, out TextMeshProUGUI text);
            text.fontSize = UiStyle.SmallSize;
            text.text = label;
            UiStyle.Size(button.gameObject, width, ButtonHeight);
            UiLever.Tag(button, Lever.ChooseStrikeFighters);
            button.onClick.AddListener(() => SetFighters(row.FromTile, row.CampTile, to()));
        }

        private void Show(GodCommandResult result)
        {
            _feedbackRow.SetActive(true);
            _feedback.text = result.Reason;
            _feedback.color = result.Outcome == GodCommandOutcome.Done ? UiStyle.Ink : UiStyle.RefusalInk;
            _answerAt = Time.unscaledTime;
            GodViewSnapshot after = GodViewSnapshot.Capture();
            Render(after.StrikeOptions, after.StrikesUnderway, after.TicksGame);
        }

        private Row Find(int fromTile, int campTile)
        {
            foreach (Row row in _rows)
                if (row.Root.activeSelf && row.FromTile == fromTile && row.CampTile == campTile) return row;
            return null;
        }

        // The answer to the last press goes after a few seconds and when the page is hidden (UiAnswerLine).
        private void Update()
        {
            if (_feedbackRow != null && _feedbackRow.activeSelf && UiAnswerLine.Expired(_answerAt, Time.unscaledTime))
                _feedbackRow.SetActive(false);
        }

        private void OnDisable()
        {
            if (_feedbackRow != null) _feedbackRow.SetActive(false);
        }

        /// <summary>Clicks Send on the row for <paramref name="fromTile"/> and <paramref name="campTile"/>, and
        /// confirms, as a player who means it would. False when that button is not on screen.</summary>
        public bool ClickSend(int fromTile, int campTile)
        {
            Row row = Find(fromTile, campTile);
            if (row == null || !row.Controls.gameObject.activeSelf) return false;
            row.Confirm.PressAndConfirm();
            return true;
        }

        /// <summary>One press of Send, as the EventSystem would make it: it arms the confirm. Returns the label it
        /// shows after; null when that button is not on screen.</summary>
        public string PressSendOnce(int fromTile, int campTile)
        {
            Row row = Find(fromTile, campTile);
            if (row == null || !row.Controls.gameObject.activeSelf) return null;
            row.Send.onClick.Invoke();
            return row.SendLabel.text;
        }

        /// <summary>Clicks the row's "-", "+" or "All", as a player would. False when it is not on screen.</summary>
        public bool ClickStep(int fromTile, int campTile, string label)
        {
            Row row = Find(fromTile, campTile);
            if (row == null || !row.Controls.gameObject.activeSelf) return false;
            foreach (UiLever tag in row.Controls.GetComponentsInChildren<UiLever>(false))
            {
                if (tag.Lever != Lever.ChooseStrikeFighters) continue;
                TextMeshProUGUI text = tag.GetComponentInChildren<TextMeshProUGUI>();
                if (text == null || text.text != label) continue;
                tag.GetComponent<Button>().onClick.Invoke();
                return true;
            }
            return false;
        }

        /// <summary>The refusal line under the row, verbatim, or null while the strike can go.</summary>
        public string ShownReason(int fromTile, int campTile)
        {
            Row row = Find(fromTile, campTile);
            return row != null && row.Reason.gameObject.activeSelf ? row.Reason.text : null;
        }

        private sealed class Row
        {
            public GameObject Root;
            public Image Stripe;
            public TextMeshProUGUI Title;
            public TextMeshProUGUI Details;
            public RectTransform Controls;
            public TextMeshProUGUI Count;
            public Button Send;
            public TextMeshProUGUI SendLabel;
            public UiConfirm Confirm;
            public StrikeOptionView Option;
            public int CampFighters = -1;
            public TextMeshProUGUI Reason;
            public int FromTile;
            public int CampTile;
            public bool CanStrike;
            public int Able;
            public int Picked;
        }
    }
}
