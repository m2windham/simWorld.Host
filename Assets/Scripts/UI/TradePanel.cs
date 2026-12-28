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
    /// The Trade screen of the <see cref="RegisterWindow"/>: every trade caravan standing at one of our
    /// settlements now (<see cref="GodViewSnapshot.VisitingTraders"/>), who sent it, how long it stays, both
    /// purses, how far its civilization trusts us and what that does to prices, and its goods beside the
    /// settlement's own at the core's unit prices. Each line has Buy and Sell in steps of 1 and 10
    /// (<see cref="GodCommands.BuyFromTrader"/>, <see cref="GodCommands.SellToTrader"/>) and Gift 1 and 10
    /// (<see cref="GodCommands.GiftToTrader"/>), with the goodwill giving all of it would win; silver is given
    /// from its own line. The core's answer is shown verbatim, including every refusal.
    ///
    /// <para/><b>Trust.</b> Goodwill is trust (<see cref="VisitingTraderView.FactionGoodwill"/>,
    /// <see cref="VisitingTraderView.TrustTier"/>). The unit prices already carry the tier's factor, so the
    /// factor is only put into words here, never applied again. When the tier refuses trade
    /// (<see cref="VisitingTraderView.TrustAllowsTrade"/> false) there is no Buy or Sell, and the caravan shows
    /// the core's own refusal, <see cref="VisitingTraderView.TrustReason"/>, verbatim (REQ_006); Gift stays.
    ///
    /// <para/><b>What is offered.</b> Buy only on a line the caravan carries, Sell and Gift only on one the
    /// settlement holds, Gift only to a caravan of some civilization (one of none has nobody's goodwill to win):
    /// all seam facts. Whether a purse covers a deal is the core's to say, when the player tries.
    ///
    /// <para/><b>Gifts stand apart.</b> Gift 1 used to sit beside Sell 10 on the same line, in the same size and
    /// shape, so a slip on Sell gave the goods away for nothing. Giving is its own section under the market, headed
    /// "Gift", one line per good we hold with the goodwill giving all of it would win, and the silver gift with it.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TradePanel : MonoBehaviour
    {
        private const float RowHeight = 24f;
        private const float GoodWidth = 180f;
        private const float NumberWidth = 64f;
        private const float StepWidth = 60f;

        /// <summary>The quantities a line offers, smallest first.</summary>
        public static readonly int[] Steps = { 1, 10 };

        /// <summary>The silver a gift of silver offers, smallest first.</summary>
        public static readonly int[] SilverSteps = { 10, 100 };

        public const string SilverDefName = "Silver";

        private readonly List<Block> _blocks = new List<Block>();
        private readonly List<string> _shownRows = new List<string>();
        private readonly List<string> _shownHeaders = new List<string>();
        private RectTransform _list;
        private GameObject _feedbackRow;
        private TextMeshProUGUI _feedback;
        private float _answerAt;
        private TextMeshProUGUI _empty;

        /// <summary>Lines as drawn: "settlement | good | trader has | settlement holds | buy | sell | gift all | controls".</summary>
        public IReadOnlyList<string> ShownRows => _shownRows;

        /// <summary>Each caravan's header lines (title, details, trust, the no-trade line when there is one,
        /// the silver gift line when there is one), joined by " / ".</summary>
        public IReadOnlyList<string> ShownHeaders => _shownHeaders;

        /// <summary>The hover on the first caravan's trust line, or null with none shown.</summary>
        public string ShownTrustTip => _blocks.Count > 0 && _blocks[0].Root.activeSelf ? UiTip.Of(_blocks[0].Trust) : null;

        public string ShownEmpty => _empty != null && _empty.gameObject.activeSelf ? _empty.text : null;

        public string ShownFeedback => _feedbackRow != null && _feedbackRow.activeSelf ? _feedback.text : null;

        public static string NoCaravan => Strings.Get("trade.noCaravan");

        // ---- the view model ----

        /// <summary>"Bulk goods trader from Ashfall, at Oakmere" — the seam's labels and names.</summary>
        public static string Title(VisitingTraderView t)
        {
            return string.IsNullOrEmpty(t.FactionName)
                ? Strings.Format("trade.title", t.TraderKindLabel, t.SettlementName)
                : Strings.Format("trade.titleFrom", t.TraderKindLabel, t.FactionName, t.SettlementName);
        }

        /// <summary>"Leaves in 2 days 5 hours. Caravan silver 840; Oakmere holds 120. Negotiator: Ada, 8% better prices.
        /// Treaty: 5% more." What the prices gain and from whom (<see cref="TradeTerms.Gains"/>).</summary>
        public static string Details(VisitingTraderView t)
        {
            // A market stall's two facts, short: when it packs up and the silver on each side (UI round 2, batch 5).
            string text = Strings.Format("trade.details", Duration(t.TicksUntilDeparture), Count(t.TraderSilver),
                Count(t.SettlementSilver));
            string gains = TradeTerms.Gains(t.NegotiatorName, t.NegotiatorPriceGain, t.TreatyPriceGain);
            return gains == null ? text : text + " " + gains;
        }

        /// <summary>"Trust: Wary, goodwill -20" — the tier, the
        /// goodwill and the two factors the prices already carry, in words.</summary>
        public static string TrustText(VisitingTraderView t)
        {
            string goodwill = t.FactionGoodwill.HasValue ? Strings.Format("trade.goodwill", Count(t.FactionGoodwill.Value))
                : Strings.Get("trade.noCivilization");
            // What trust does to prices is already in the Buy at and Sell at columns; the words for it are on the
            // line's hover (TrustTip), as a shop's price tag shows the price and the reason sits behind it.
            return Strings.Format("trade.trust", t.TrustTier, goodwill);
        }

        /// <summary>The hover on the trust line: what the tier does to the prices shown.</summary>
        public static string TrustTip(VisitingTraderView t) =>
            Strings.Format("trade.trustTip", PriceEffect(t.TrustBuyPriceFactor, t.TrustSellPriceFactor));

        /// <summary>The hover on the Gift all column.</summary>
        public static string GiftAllTip => Strings.Get("trade.giftAllTip");

        /// <summary>The Gift section's heading and its hover.</summary>
        public static string GiftHeading => Strings.Get("trade.giftHeading");
        public static string GiftTip => Strings.Get("trade.giftTip");

        /// <summary>Whether a line belongs in the Gift section: something we hold, to a caravan of some civilization.</summary>
        public static bool Giftable(VisitingTraderView t, TradeLineView line) => t.FactionGoodwill.HasValue && line.CountSettlementHas > 0;

        /// <summary>"Buy +15%, sell -13%" or "Normal prices" from the two factors.</summary>
        public static string PriceEffect(float buyFactor, float sellFactor)
        {
            int buy = Mathf.RoundToInt((buyFactor - 1f) * 100f);
            int sell = Mathf.RoundToInt((sellFactor - 1f) * 100f);
            if (buy == 0 && sell == 0) return Strings.Get("trade.normalPrices");
            return Strings.Format("trade.priceEffect", Signed(buy), Signed(sell));
        }

        private static string Signed(int delta) =>
            delta == 0 ? Strings.Get("trade.normal") : (delta > 0 ? "+" : "-") + Count(Mathf.Abs(delta)) + "%";

        /// <summary>The line in place of Buy and Sell when the tier refuses trade: the core's refusal,
        /// <see cref="VisitingTraderView.TrustReason"/>, verbatim. Null while trade is allowed.</summary>
        public static string NoTradeText(VisitingTraderView t) => t.TrustAllowsTrade ? null : t.TrustReason;

        /// <summary>"Our silver: 120. All of it would win 4 goodwill." Null when there is none to give or nobody to give it to.</summary>
        public static string SilverGiftText(VisitingTraderView t)
        {
            if (!t.FactionGoodwill.HasValue || t.SettlementSilver <= 0) return null;
            return Strings.Format("trade.silverGift", Count(t.SettlementSilver), Count(t.GoodwillIfAllSilverGifted));
        }

        /// <summary>"+3": the goodwill giving all of a line would win; a dash when there is nothing to give.</summary>
        public static string GiftAllText(VisitingTraderView t, TradeLineView line) =>
            t.FactionGoodwill.HasValue && line.CountSettlementHas > 0 ? "+" + Count(line.GoodwillIfAllGifted) : "—";

        /// <summary>"2 days 5 hours", "1 day", "3 hours", "under an hour": whole days and hours, spelled out. "2 d 5 h"
        /// read as a code to be learnt; a market's "leaves in 2 days 5 hours" reads at a glance. Never negative.</summary>
        public static string Duration(int ticks)
        {
            if (ticks < 0) ticks = 0;
            int days = ticks / GenDate.TicksPerDay;
            int hours = ticks % GenDate.TicksPerDay / GenDate.TicksPerHour;
            if (days == 0 && hours == 0) return Strings.Get("trade.underAnHour");
            if (days == 0) return Strings.Count("trade.hours", hours);
            if (hours == 0) return Strings.Count("trade.days", days);
            return Strings.Format("trade.daysHours", Strings.Count("trade.days", days), Strings.Count("trade.hours", hours));
        }

        public static string Price(float silver) => silver.ToString("0.##", CultureInfo.InvariantCulture);

        private static string Count(int n) => n.ToString(CultureInfo.InvariantCulture);

        /// <summary>The controls a line offers, in order: Buy steps while trade is allowed and the caravan
        /// carries it, Sell steps while trade is allowed and the settlement holds it, Gift steps while the
        /// settlement holds it and the caravan has a civilization (drawn in the Gift section, not beside Sell).</summary>
        public static List<string> Controls(VisitingTraderView t, TradeLineView line)
        {
            var controls = new List<string>();
            if (t.TrustAllowsTrade && line.CountTraderHas > 0) foreach (int s in Steps) controls.Add(Strings.Format("trade.buyStep", Count(s)));
            if (t.TrustAllowsTrade && line.CountSettlementHas > 0) foreach (int s in Steps) controls.Add(Strings.Format("trade.sellStep", Count(s)));
            if (t.FactionGoodwill.HasValue && line.CountSettlementHas > 0) foreach (int s in Steps) controls.Add(Strings.Format("trade.giftStep", Count(s)));
            return controls;
        }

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
            _empty.text = NoCaravan;
        }

        public void Render(IReadOnlyList<VisitingTraderView> traders)
        {
            Build();
            _shownRows.Clear();
            _shownHeaders.Clear();

            _empty.gameObject.SetActive(traders.Count == 0);
            while (_blocks.Count < traders.Count) _blocks.Add(CreateBlock());
            for (int i = 0; i < _blocks.Count; i++)
            {
                Block block = _blocks[i];
                block.Root.SetActive(i < traders.Count);
                if (i < traders.Count) Apply(block, traders[i]);
            }
        }

        private void Apply(Block block, VisitingTraderView trader)
        {
            block.Tile = trader.SettlementTile;
            block.Title.text = Title(trader);
            block.Details.text = Details(trader);
            block.Trust.text = TrustText(trader);
            UiTip.Set(block.Trust, TrustTip(trader));

            string noTrade = NoTradeText(trader);
            block.NoTrade.gameObject.SetActive(noTrade != null);
            block.NoTrade.text = noTrade ?? "";

            string silver = SilverGiftText(trader);
            block.SilverRun.SetActive(silver != null);
            block.SilverText.text = silver ?? "";
            bool anyGift = silver != null;
            foreach (TradeLineView g in trader.Goods) anyGift |= Giftable(trader, g);
            block.GiftSection.SetActive(anyGift);

            var header = new List<string> { block.Title.text, block.Details.text, block.Trust.text };
            if (noTrade != null) header.Add(noTrade);
            if (silver != null) header.Add(silver);
            _shownHeaders.Add(string.Join(" / ", header));

            int count = trader.Goods.Count;
            while (block.Lines.Count < count) block.Lines.Add(CreateLine(block));
            for (int i = 0; i < block.Lines.Count; i++)
            {
                Line line = block.Lines[i];
                line.Root.SetActive(i < count);
                if (i >= count) line.GiftRoot.SetActive(false);
                if (i < count) ApplyLine(line, trader, trader.Goods[i]);
            }
        }

        private void ApplyLine(Line line, VisitingTraderView trader, TradeLineView good)
        {
            line.Tile = trader.SettlementTile;
            line.DefName = good.DefName;
            line.Good.text = good.Label;
            line.TraderHas.text = Count(good.CountTraderHas);
            line.SettlementHas.text = Count(good.CountSettlementHas);
            line.Buy.text = Price(good.UnitBuyPrice);
            line.Sell.text = Price(good.UnitSellPrice);
            line.GiftAll.text = GiftAllText(trader, good);
            bool giftable = Giftable(trader, good);
            line.GiftRoot.SetActive(giftable);
            line.GiftGood.text = good.Label;
            line.GiftHas.text = line.SettlementHas.text;

            for (int s = 0; s < Steps.Length; s++)
            {
                line.BuySteps[s].gameObject.SetActive(trader.TrustAllowsTrade && good.CountTraderHas > 0);
                line.SellSteps[s].gameObject.SetActive(trader.TrustAllowsTrade && good.CountSettlementHas > 0);
                line.GiftSteps[s].gameObject.SetActive(giftable);
            }
            _shownRows.Add(trader.SettlementName + " | " + good.Label + " | " + line.TraderHas.text + " | " + line.SettlementHas.text
                + " | " + line.Buy.text + " | " + line.Sell.text + " | " + line.GiftAll.text + " | "
                + string.Join(", ", Controls(trader, good)));
        }

        private Block CreateBlock()
        {
            var block = new Block();
            RectTransform root = UiStyle.CreateRect("Caravan", _list);
            UiStyle.AddVerticalStack(root.gameObject, 0f, 2f);
            block.Root = root.gameObject;

            RectTransform band = UiStyle.CreateRect("Header", root);
            UiStyle.AddFill(band.gameObject, UiStyle.Copper).raycastTarget = false;
            UiStyle.AddVerticalStack(band.gameObject, UiStyle.Padding * 0.5f, 0f);
            block.Title = UiStyle.CreateText("Title", band, UiStyle.BodySize, UiStyle.Plaster, FontStyles.Bold);
            block.Details = UiStyle.CreateText("Details", root, UiStyle.SmallSize, UiStyle.Ink);
            block.Trust = UiStyle.CreateText("Trust", root, UiStyle.SmallSize, UiStyle.Ink, FontStyles.Bold);
            block.NoTrade = UiStyle.CreateText("NoTrade", root, UiStyle.SmallSize, UiStyle.RefusalInk);

            // The market: what the caravan carries against what we hold, Buy and Sell.
            RectTransform columns = Run("Columns", root);
            Cell(columns, Strings.Get("trade.col.good"), GoodWidth, UiStyle.MutedInk, FontStyles.Bold);
            Cell(columns, Strings.Get("trade.col.caravan"), NumberWidth, UiStyle.MutedInk, FontStyles.Bold);
            Cell(columns, Strings.Get("trade.col.ours"), NumberWidth, UiStyle.MutedInk, FontStyles.Bold);
            Cell(columns, Strings.Get("trade.col.buyAt"), NumberWidth, UiStyle.MutedInk, FontStyles.Bold);
            Cell(columns, Strings.Get("trade.col.sellAt"), NumberWidth, UiStyle.MutedInk, FontStyles.Bold);
            block.Market = UiStyle.CreateRect("Market", root);
            UiStyle.AddVerticalStack(block.Market.gameObject, 0f, 2f);

            // Giving, apart from the market and under its own heading, so a slip on Sell cannot give goods away.
            RectTransform gifts = UiStyle.CreateRect("Gifts", root);
            UiStyle.AddVerticalStack(gifts.gameObject, 0f, 2f);
            block.GiftSection = gifts.gameObject;
            RectTransform rule = UiStyle.CreateRect("Rule", gifts);
            UiStyle.AddFill(rule.gameObject, UiStyle.Daub).raycastTarget = false;
            UiStyle.Size(rule.gameObject, -1f, 1f);
            TextMeshProUGUI heading = UiStyle.CreateText("GiftHeading", gifts, UiStyle.BodySize, UiStyle.Ink, FontStyles.Bold);
            heading.text = GiftHeading;
            UiTip.Set(heading, GiftTip);

            block.SilverRun = Run("SilverGift", gifts).gameObject;
            block.SilverText = UiStyle.CreateText("Silver", block.SilverRun.transform, UiStyle.SmallSize, UiStyle.Ink);
            UiStyle.Size(block.SilverText.gameObject, -1f, RowHeight).flexibleWidth = 1f;
            foreach (int step in SilverSteps)
            {
                Button gift = Step(block.SilverRun.transform, Strings.Format("trade.giftStep", Count(step)), UiStyle.Copper, UiStyle.Plaster, Lever.GiftToTrader,
                    () => Show(GodCommands.GiftToTrader(block.Tile, SilverDefName, step)));
                UiStyle.Size(gift.gameObject, StepWidth * 1.5f, RowHeight);
                block.SilverSteps.Add(gift);
            }

            RectTransform giftColumns = Run("GiftColumns", gifts);
            Cell(giftColumns, Strings.Get("trade.col.good"), GoodWidth, UiStyle.MutedInk, FontStyles.Bold);
            Cell(giftColumns, Strings.Get("trade.col.ours"), NumberWidth, UiStyle.MutedInk, FontStyles.Bold);
            UiTip.Set(Cell(giftColumns, Strings.Get("trade.col.giftAll"), NumberWidth, UiStyle.MutedInk, FontStyles.Bold), GiftAllTip);
            block.GiftList = UiStyle.CreateRect("GiftLines", gifts);
            UiStyle.AddVerticalStack(block.GiftList.gameObject, 0f, 2f);
            return block;
        }

        private Line CreateLine(Block block)
        {
            var line = new Line { Root = Run("Line", block.Market).gameObject };
            line.Good = Cell(line.Root.transform, "", GoodWidth, UiStyle.Ink, FontStyles.Bold);
            line.TraderHas = Cell(line.Root.transform, "", NumberWidth, UiStyle.Ink, FontStyles.Normal);
            line.SettlementHas = Cell(line.Root.transform, "", NumberWidth, UiStyle.Ink, FontStyles.Normal);
            line.Buy = Cell(line.Root.transform, "", NumberWidth, UiStyle.Ink, FontStyles.Normal);
            line.Sell = Cell(line.Root.transform, "", NumberWidth, UiStyle.Ink, FontStyles.Normal);

            // The same good's line in the Gift section.
            line.GiftRoot = Run("GiftLine", block.GiftList).gameObject;
            line.GiftGood = Cell(line.GiftRoot.transform, "", GoodWidth, UiStyle.Ink, FontStyles.Bold);
            line.GiftHas = Cell(line.GiftRoot.transform, "", NumberWidth, UiStyle.Ink, FontStyles.Normal);
            line.GiftAll = Cell(line.GiftRoot.transform, "", NumberWidth, UiStyle.Ink, FontStyles.Normal);

            line.BuySteps = new Button[Steps.Length];
            line.SellSteps = new Button[Steps.Length];
            line.GiftSteps = new Button[Steps.Length];
            for (int s = 0; s < Steps.Length; s++)
            {
                int step = Steps[s];
                line.BuySteps[s] = Step(line.Root.transform, Strings.Format("trade.buyStep", Count(step)), UiStyle.Thatch, UiStyle.TimberDark, Lever.BuyFromTrader,
                    () => Show(GodCommands.BuyFromTrader(line.Tile, line.DefName, step)));
            }
            for (int s = 0; s < Steps.Length; s++)
            {
                int step = Steps[s];
                line.SellSteps[s] = Step(line.Root.transform, Strings.Format("trade.sellStep", Count(step)), UiStyle.Plank, UiStyle.Plaster, Lever.SellToTrader,
                    () => Show(GodCommands.SellToTrader(line.Tile, line.DefName, step)));
            }
            for (int s = 0; s < Steps.Length; s++)
            {
                int step = Steps[s];
                line.GiftSteps[s] = Step(line.GiftRoot.transform, Strings.Format("trade.giftStep", Count(step)), UiStyle.Copper, UiStyle.Plaster, Lever.GiftToTrader,
                    () => Show(GodCommands.GiftToTrader(line.Tile, line.DefName, step)));
            }
            return line;
        }

        private static Button Step(Transform parent, string text, Color fill, Color ink, Lever lever, UnityEngine.Events.UnityAction action)
        {
            Button button = UiStyle.CreateButton(text, parent, fill, ink, out TextMeshProUGUI label);
            label.text = text;
            label.fontSize = UiStyle.SmallSize;
            UiStyle.Size(button.gameObject, StepWidth, RowHeight);
            UiLever.Tag(button, lever);
            button.onClick.AddListener(action);
            return button;
        }

        private static RectTransform Run(string name, Transform parent)
        {
            RectTransform run = UiStyle.CreateRect(name, parent);
            UiStyle.AddHorizontalRun(run.gameObject, 0f, UiStyle.Spacing);
            UiStyle.Size(run.gameObject, -1f, RowHeight);
            return run;
        }

        private static TextMeshProUGUI Cell(Transform parent, string text, float width, Color ink, FontStyles style)
        {
            TextMeshProUGUI cell = UiStyle.CreateText("Cell", parent, UiStyle.SmallSize, ink, style);
            cell.text = text;
            cell.overflowMode = TextOverflowModes.Truncate;
            UiStyle.Size(cell.gameObject, width, RowHeight);
            return cell;
        }

        private void Show(GodCommandResult result)
        {
            _feedbackRow.SetActive(true);
            _feedback.text = result.Reason;
            _feedback.color = result.Outcome == GodCommandOutcome.Done ? UiStyle.Ink : UiStyle.RefusalInk;
            _answerAt = Time.unscaledTime;
            UiCues.Answer(result.Outcome == GodCommandOutcome.Done);
            Render(GodViewSnapshot.Capture().VisitingTraders);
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

        public enum Move
        {
            Buy,
            Sell,
            Gift,
        }

        /// <summary>Clicks "Buy n", "Sell n" or "Gift n" on the line for <paramref name="defName"/> at the
        /// caravan on <paramref name="tile"/>, as a player would. False when that control is not on screen.</summary>
        public bool Click(int tile, string defName, Move action, int step)
        {
            int s = System.Array.IndexOf(Steps, step);
            if (s < 0) return false;
            foreach (Block block in _blocks)
            {
                if (!block.Root.activeSelf) continue;
                foreach (Line line in block.Lines)
                {
                    if (!line.Root.activeSelf || line.Tile != tile || line.DefName != defName) continue;
                    Button button = action == Move.Buy ? line.BuySteps[s] : action == Move.Sell ? line.SellSteps[s] : line.GiftSteps[s];
                    if (!button.gameObject.activeSelf) return false;
                    button.onClick.Invoke();
                    return true;
                }
            }
            return false;
        }

        /// <summary>Back-compatible form of <see cref="Click(int, string, Move, int)"/> for Buy and Sell.</summary>
        public bool Click(int tile, string defName, bool buy, int step) => Click(tile, defName, buy ? Move.Buy : Move.Sell, step);

        /// <summary>Clicks "Gift n" on the silver line of the caravan on <paramref name="tile"/>. False when not on screen.</summary>
        public bool ClickGiftSilver(int tile, int step)
        {
            int s = System.Array.IndexOf(SilverSteps, step);
            if (s < 0) return false;
            foreach (Block block in _blocks)
            {
                if (!block.Root.activeSelf || block.Tile != tile || !block.SilverRun.activeSelf) continue;
                block.SilverSteps[s].onClick.Invoke();
                return true;
            }
            return false;
        }

        private sealed class Block
        {
            public GameObject Root;
            public int Tile;
            public TextMeshProUGUI Title;
            public TextMeshProUGUI Details;
            public TextMeshProUGUI Trust;
            public TextMeshProUGUI NoTrade;
            public GameObject SilverRun;
            public TextMeshProUGUI SilverText;
            public RectTransform Market;
            public GameObject GiftSection;
            public RectTransform GiftList;
            public readonly List<Button> SilverSteps = new List<Button>();
            public readonly List<Line> Lines = new List<Line>();
        }

        private sealed class Line
        {
            public GameObject Root;
            public TextMeshProUGUI Good;
            public TextMeshProUGUI TraderHas;
            public TextMeshProUGUI SettlementHas;
            public TextMeshProUGUI Buy;
            public TextMeshProUGUI Sell;
            public GameObject GiftRoot;
            public TextMeshProUGUI GiftGood;
            public TextMeshProUGUI GiftHas;
            public TextMeshProUGUI GiftAll;
            public Button[] BuySteps;
            public Button[] SellSteps;
            public Button[] GiftSteps;
            public int Tile;
            public string DefName;
        }
    }
}
