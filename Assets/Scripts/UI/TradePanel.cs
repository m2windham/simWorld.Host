using System.Collections.Generic;
using System.Globalization;
using SimWorld.God.View;
using SimWorld.Sim;
using UnityEngine;
using UnityEngine.UI;

namespace SimWorldHost.UI
{
    /// <summary>
    /// The Trade screen of the <see cref="RegisterWindow"/>: every trade caravan standing at a settlement now
    /// (<see cref="GodViewSnapshot.VisitingTraders"/>), who sent it, how long it stays, both purses, and its
    /// goods beside the settlement's own, at the core's unit prices. Each line has Buy and Sell in steps of 1
    /// and 10 (<see cref="GodCommands.BuyFromTrader"/>, <see cref="GodCommands.SellToTrader"/>); the core's
    /// answer is shown verbatim, including every refusal (too few in stock, not enough silver).
    ///
    /// <para/><b>What is offered.</b> Buy only on a line the caravan carries, Sell only on one the settlement
    /// holds: both counts are the seam's, and the core refuses a trade of nothing with "carries no" / "holds
    /// no". Whether the purse covers a deal is not judged here: the core says so, in its own words, when the
    /// player tries. The prices already carry the negotiator's and any treaty's effect (the seam computes
    /// them through the same deal the command executes), so no gain is added on this side.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TradePanel : MonoBehaviour
    {
        private const float RowHeight = 24f;
        private const float GoodWidth = 220f;
        private const float NumberWidth = 76f;
        private const float StepWidth = 64f;

        /// <summary>The quantities a line offers, smallest first.</summary>
        public static readonly int[] Steps = { 1, 10 };

        private readonly List<Block> _blocks = new List<Block>();
        private readonly List<string> _shownRows = new List<string>();
        private readonly List<string> _shownHeaders = new List<string>();
        private RectTransform _list;
        private GameObject _feedbackRow;
        private Text _feedback;
        private Text _empty;

        /// <summary>Lines as drawn: "settlement | good | trader has | settlement holds | buy | sell | controls".</summary>
        public IReadOnlyList<string> ShownRows => _shownRows;

        /// <summary>Each caravan's two header lines, joined by " / ".</summary>
        public IReadOnlyList<string> ShownHeaders => _shownHeaders;

        public string ShownEmpty => _empty != null && _empty.gameObject.activeSelf ? _empty.text : null;

        public string ShownFeedback => _feedbackRow != null && _feedbackRow.activeSelf ? _feedback.text : null;

        public const string NoCaravan = "No trade caravan is at any settlement now. They come and go on their own.";

        // ---- the view model ----

        /// <summary>"Bulk goods trader from Ashfall, at Oakmere" — the seam's labels and names.</summary>
        public static string Title(VisitingTraderView t)
        {
            string from = string.IsNullOrEmpty(t.FactionName) ? "" : " from " + t.FactionName;
            return t.TraderKindLabel + from + ", at " + t.SettlementName;
        }

        /// <summary>"Leaves in 2 d 5 h. Caravan silver 840; Oakmere holds 120. Negotiator: Ada."</summary>
        public static string Details(VisitingTraderView t)
        {
            string text = "Leaves in " + Duration(t.TicksUntilDeparture) + ". Caravan silver " + Count(t.TraderSilver)
                + "; " + t.SettlementName + " holds " + Count(t.SettlementSilver) + ".";
            return string.IsNullOrEmpty(t.NegotiatorName) ? text : text + " Negotiator: " + t.NegotiatorName + ".";
        }

        public static string Duration(int ticks)
        {
            if (ticks < 0) ticks = 0;
            int days = ticks / GenDate.TicksPerDay;
            int hours = ticks % GenDate.TicksPerDay / GenDate.TicksPerHour;
            if (days == 0) return hours.ToString(CultureInfo.InvariantCulture) + " h";
            return days.ToString(CultureInfo.InvariantCulture) + " d " + hours.ToString(CultureInfo.InvariantCulture) + " h";
        }

        public static string Price(float silver) => silver.ToString("0.##", CultureInfo.InvariantCulture);

        private static string Count(int n) => n.ToString(CultureInfo.InvariantCulture);

        /// <summary>The controls a line offers, in order: Buy steps while the caravan carries it, Sell steps
        /// while the settlement holds it.</summary>
        public static List<string> Controls(TradeLineView line)
        {
            var controls = new List<string>();
            if (line.CountTraderHas > 0) foreach (int s in Steps) controls.Add("Buy " + Count(s));
            if (line.CountSettlementHas > 0) foreach (int s in Steps) controls.Add("Sell " + Count(s));
            return controls;
        }

        // ---- the screen ----

        public void Build()
        {
            if (_list != null) return;

            UiStyle.AddVerticalStack(gameObject, 0f, 0f);

            _feedbackRow = UiStyle.CreateRect("FeedbackRow", transform).gameObject;
            UiStyle.AddVerticalStack(_feedbackRow, UiStyle.Padding, 0f);
            _feedback = UiStyle.CreateText("Feedback", _feedbackRow.transform, UiStyle.SmallSize, UiStyle.Ink, FontStyle.Italic);
            _feedbackRow.SetActive(false);

            _list = UiScroll.Create(transform, horizontal: false, padding: UiStyle.Padding, spacing: UiStyle.Spacing * 3f);
            _empty = UiStyle.CreateText("Empty", _list, UiStyle.SmallSize, UiStyle.MutedInk, FontStyle.Italic);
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
            block.Title.text = Title(trader);
            block.Details.text = Details(trader);
            _shownHeaders.Add(block.Title.text + " / " + block.Details.text);

            int count = trader.Goods.Count;
            while (block.Lines.Count < count) block.Lines.Add(CreateLine(block));
            for (int i = 0; i < block.Lines.Count; i++)
            {
                Line line = block.Lines[i];
                line.Root.SetActive(i < count);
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

            for (int s = 0; s < Steps.Length; s++)
            {
                line.BuySteps[s].gameObject.SetActive(good.CountTraderHas > 0);
                line.SellSteps[s].gameObject.SetActive(good.CountSettlementHas > 0);
            }
            _shownRows.Add(trader.SettlementName + " | " + good.Label + " | " + line.TraderHas.text + " | " + line.SettlementHas.text
                + " | " + line.Buy.text + " | " + line.Sell.text + " | " + string.Join(", ", Controls(good)));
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
            block.Title = UiStyle.CreateText("Title", band, UiStyle.BodySize, UiStyle.Plaster, FontStyle.Bold);
            block.Details = UiStyle.CreateText("Details", root, UiStyle.SmallSize, UiStyle.Ink);

            RectTransform columns = Run("Columns", root);
            Cell(columns, "Good", GoodWidth, UiStyle.MutedInk, FontStyle.Bold);
            Cell(columns, "Caravan", NumberWidth, UiStyle.MutedInk, FontStyle.Bold);
            Cell(columns, "Ours", NumberWidth, UiStyle.MutedInk, FontStyle.Bold);
            Cell(columns, "Buy at", NumberWidth, UiStyle.MutedInk, FontStyle.Bold);
            Cell(columns, "Sell at", NumberWidth, UiStyle.MutedInk, FontStyle.Bold);
            return block;
        }

        private Line CreateLine(Block block)
        {
            var line = new Line { Root = Run("Line", block.Root.transform).gameObject };
            line.Good = Cell(line.Root.transform, "", GoodWidth, UiStyle.Ink, FontStyle.Bold);
            line.TraderHas = Cell(line.Root.transform, "", NumberWidth, UiStyle.Ink, FontStyle.Normal);
            line.SettlementHas = Cell(line.Root.transform, "", NumberWidth, UiStyle.Ink, FontStyle.Normal);
            line.Buy = Cell(line.Root.transform, "", NumberWidth, UiStyle.Ink, FontStyle.Normal);
            line.Sell = Cell(line.Root.transform, "", NumberWidth, UiStyle.Ink, FontStyle.Normal);

            line.BuySteps = new Button[Steps.Length];
            line.SellSteps = new Button[Steps.Length];
            for (int s = 0; s < Steps.Length; s++)
            {
                int step = Steps[s];
                line.BuySteps[s] = Step(line, "Buy " + Count(step), UiStyle.Thatch, UiStyle.TimberDark, Lever.BuyFromTrader,
                    () => Show(GodCommands.BuyFromTrader(line.Tile, line.DefName, step)));
            }
            for (int s = 0; s < Steps.Length; s++)
            {
                int step = Steps[s];
                line.SellSteps[s] = Step(line, "Sell " + Count(step), UiStyle.Plank, UiStyle.Plaster, Lever.SellToTrader,
                    () => Show(GodCommands.SellToTrader(line.Tile, line.DefName, step)));
            }
            return line;
        }

        private static Button Step(Line line, string text, Color fill, Color ink, Lever lever, UnityEngine.Events.UnityAction action)
        {
            Button button = UiStyle.CreateButton(text, line.Root.transform, fill, ink, out Text label);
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

        private static Text Cell(Transform parent, string text, float width, Color ink, FontStyle style)
        {
            Text cell = UiStyle.CreateText("Cell", parent, UiStyle.SmallSize, ink, style);
            cell.text = text;
            cell.verticalOverflow = VerticalWrapMode.Truncate;
            UiStyle.Size(cell.gameObject, width, RowHeight);
            return cell;
        }

        private void Show(GodCommandResult result)
        {
            _feedbackRow.SetActive(true);
            _feedback.text = result.Reason;
            _feedback.color = result.Outcome == GodCommandOutcome.Done ? UiStyle.Ink : UiStyle.RefusalInk;
            Render(GodViewSnapshot.Capture().VisitingTraders);
        }

        /// <summary>Clicks "Buy n" or "Sell n" on the line for <paramref name="defName"/> at the caravan on
        /// <paramref name="tile"/>, as a player would. False when that control is not on screen.</summary>
        public bool Click(int tile, string defName, bool buy, int step)
        {
            int s = System.Array.IndexOf(Steps, step);
            if (s < 0) return false;
            foreach (Block block in _blocks)
            {
                if (!block.Root.activeSelf) continue;
                foreach (Line line in block.Lines)
                {
                    if (!line.Root.activeSelf || line.Tile != tile || line.DefName != defName) continue;
                    Button button = buy ? line.BuySteps[s] : line.SellSteps[s];
                    if (!button.gameObject.activeSelf) return false;
                    button.onClick.Invoke();
                    return true;
                }
            }
            return false;
        }

        private sealed class Block
        {
            public GameObject Root;
            public Text Title;
            public Text Details;
            public readonly List<Line> Lines = new List<Line>();
        }

        private sealed class Line
        {
            public GameObject Root;
            public Text Good;
            public Text TraderHas;
            public Text SettlementHas;
            public Text Buy;
            public Text Sell;
            public Button[] BuySteps;
            public Button[] SellSteps;
            public int Tile;
            public string DefName;
        }
    }
}
