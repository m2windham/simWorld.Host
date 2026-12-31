using System.Collections.Generic;
using System.Globalization;
using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Map.View;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace SimWorldHost.UI
{
    /// <summary>
    /// "Make this here, from now on" and "stop making that": the bills of a workbench, shown inside the
    /// <see cref="CellInspector"/> when the selected cell holds a built bench. Two levers, both through
    /// <see cref="MapCommands"/>: <see cref="MapCommands.QueueBill"/> and <see cref="MapCommands.SetBillSuspended"/>,
    /// each result's <see cref="MapCommandResult.Reason"/> shown verbatim.
    ///
    /// <para/>What the bench runs comes from the core: the recipe buttons are <see cref="LeverCatalogue.BillGivers"/>
    /// (one per distinct recipe, shown when the bench offers it), and each bill on the bench is one row from
    /// <see cref="SettlementLevers.Benches"/>, read through <see cref="LeverReads"/> and again after every command.
    /// A row says what the bill makes, how it repeats, and whether it is suspended or paused; clicking it flips
    /// the suspension of that very bill. Nothing is greyed out for research: <c>QueueBill</c> never refuses an
    /// unresearched recipe, so the panel only says so and leaves the call to the player.
    /// </summary>
    public sealed class BenchBillsPanel : MonoBehaviour
    {
        private const float ButtonHeight = 24f;

        private readonly Dictionary<string, Button> _recipeButtons = new Dictionary<string, Button>();
        private const float ToggleWidth = 76f;

        private readonly List<(GameObject row, TextMeshProUGUI text, Button toggle, TextMeshProUGUI verb)> _billRows =
            new List<(GameObject, TextMeshProUGUI, Button, TextMeshProUGUI)>();

        private TextMeshProUGUI _title;
        private TextMeshProUGUI _feedback;
        private TextMeshProUGUI _noBills;
        private RectTransform _bills;
        private BenchView _bench;

        /// <summary>The bench defName shown, or null when the panel is hidden.</summary>
        public string ShownBench => gameObject.activeSelf && _bench != null ? _bench.DefName : null;

        /// <summary>The last command's reason as shown, or null when none is.</summary>
        public string ShownFeedback => _feedback != null && _feedback.gameObject.activeSelf ? _feedback.text : null;

        /// <summary>The last command's result, or null before any.</summary>
        public MapCommandResult LastResult { get; private set; }

        /// <summary>The recipe defNames with a Queue button on screen, in the bench's order.</summary>
        public List<string> ShownRecipes()
        {
            var shown = new List<string>();
            if (_bench == null) return shown;
            foreach (RecipeOption r in _bench.Recipes)
            {
                if (_recipeButtons.TryGetValue(r.DefName, out Button b) && b.gameObject.activeSelf) shown.Add(r.DefName);
            }
            return shown;
        }

        /// <summary>The words of each bill row on screen, in queue order (<see cref="Describe"/>).</summary>
        public List<string> ShownBills()
        {
            var shown = new List<string>();
            foreach (var r in _billRows)
            {
                if (r.row.activeSelf) shown.Add(r.text.text);
            }
            return shown;
        }

        /// <summary>The verb on each bill row's button, "Suspend" or "Resume", in queue order.</summary>
        public List<string> ShownToggles()
        {
            var shown = new List<string>();
            foreach (var r in _billRows)
            {
                if (r.row.activeSelf) shown.Add(r.verb.text);
            }
            return shown;
        }

        /// <summary>Builds the panel inside this GameObject's rect. Idempotent.</summary>
        public void Build()
        {
            if (_title != null) return;

            UiStyle.AddVerticalStack(gameObject, 0f, 2f);
            _title = UiStyle.CreateText("Title", transform, UiStyle.BodySize, UiStyle.Ink, FontStyles.Bold);

            RectTransform queue = UiStyle.CreateRect("Queue", transform);
            UiStyle.AddVerticalStack(queue.gameObject, 0f, 2f);
            UiStyle.CreateText("QueueHeader", queue, UiStyle.SmallSize, UiStyle.MutedInk, FontStyles.Italic).text = Strings.Get("bills.queueHeader");
            foreach (BenchRecipes bench in LeverCatalogue.BillGivers())
            {
                foreach (DefOption recipe in bench.Recipes)
                {
                    if (_recipeButtons.ContainsKey(recipe.DefName)) continue;
                    string captured = recipe.DefName;
                    Button b = UiStyle.CreateButton("Queue " + recipe.DefName, queue, // not player text: a name
                        UiStyle.Thatch, UiStyle.TimberDark, out TextMeshProUGUI label);
                    label.text = recipe.Label;
                    label.fontSize = UiStyle.SmallSize;
                    UiStyle.Size(b.gameObject, -1f, ButtonHeight);
                    UiLever.Tag(b, Lever.QueueBill);
                    b.onClick.AddListener(() => Queue(captured));
                    _recipeButtons.Add(recipe.DefName, b);
                }
            }

            _bills = UiStyle.CreateRect("BillRows", transform);
            UiStyle.AddVerticalStack(_bills.gameObject, 0f, 2f);
            _noBills = UiStyle.CreateText("NoBills", _bills, UiStyle.SmallSize, UiStyle.MutedInk, FontStyles.Italic);
            _noBills.text = Strings.Get("bills.none");

            _feedback = UiStyle.CreateText("Feedback", transform, UiStyle.SmallSize, UiStyle.Ink, FontStyles.Italic);
            _feedback.gameObject.SetActive(false);
        }

        /// <summary>The bench in <paramref name="levers"/> whose footprint covers (<paramref name="x"/>,
        /// <paramref name="z"/>), matched through the snapshot's built thing on that cell, or null.</summary>
        public static BenchView BenchAt(MapViewSnapshot s, SettlementLevers levers, int x, int z)
        {
            if (!s.HasMap || !levers.HasMap || levers.Benches.Count == 0) return null;
            foreach (ThingView t in s.AllThings())
            {
                if (t.Category != ThingCategory.Building
                    || x < t.OccupiedMin.x || x >= t.OccupiedMin.x + t.OccupiedSize.x
                    || z < t.OccupiedMin.z || z >= t.OccupiedMin.z + t.OccupiedSize.z) continue;
                foreach (BenchView b in levers.Benches)
                {
                    if (b.ThingId == t.ThingId) return b;
                }
            }
            return null;
        }

        /// <summary>Shows the bills of the bench on the cell, or hides the panel when there is none. A reason
        /// stays on screen only while the same bench is shown.</summary>
        public void Render(MapViewSnapshot snapshot, int x, int z)
        {
            Build();
            BenchView bench = BenchAt(snapshot, LeverReads.For(snapshot), x, z);
            if (bench == null)
            {
                _bench = null;
                _feedback.gameObject.SetActive(false);
                gameObject.SetActive(false);
                return;
            }

            if (_bench == null || bench.ThingId != _bench.ThingId) _feedback.gameObject.SetActive(false);
            _bench = bench;
            gameObject.SetActive(true);
            _title.text = Strings.Format("bills.title", bench.Label);

            foreach (Button b in _recipeButtons.Values) b.gameObject.SetActive(false);
            foreach (RecipeOption r in bench.Recipes)
            {
                if (!_recipeButtons.TryGetValue(r.DefName, out Button b)) continue;
                b.gameObject.SetActive(true);
                b.GetComponentInChildren<TextMeshProUGUI>().text = r.Researched ? r.Label : Strings.Format("bills.unresearched", r.Label);
            }

            while (_billRows.Count < bench.Bills.Count) AddBillRow();
            for (int i = 0; i < _billRows.Count; i++)
            {
                var r = _billRows[i];
                bool used = i < bench.Bills.Count;
                r.row.SetActive(used);
                if (!used) continue;
                BillView bill = bench.Bills[i];
                r.text.text = Describe(bill);
                r.text.color = bill.Suspended ? UiStyle.MutedInk : UiStyle.Ink;
                r.verb.text = Strings.Get(bill.Suspended ? "bills.resume" : "bills.suspend");
                r.verb.color = bill.Suspended ? UiStyle.TimberDark : UiStyle.Plaster;
                ((Image)r.toggle.targetGraphic).color = bill.Suspended ? UiStyle.Thatch : UiStyle.Plank;
            }
            _noBills.gameObject.SetActive(bench.Bills.Count == 0);
        }

        /// <summary>One bill in words: what it makes, how it repeats, and whether it is held.</summary>
        public static string Describe(BillView bill)
        {
            string text = bill.RecipeLabel;
            switch (bill.RepeatMode)
            {
                case BillRepeatMode.Forever:
                    text = Strings.Format("bills.forever", text);
                    break;
                case BillRepeatMode.RepeatCount:
                    text = Strings.Format("bills.more", text, (bill.RepeatCountLeft ?? 0).ToString(CultureInfo.InvariantCulture));
                    break;
                case BillRepeatMode.TargetCount:
                    text = Strings.Format("bills.until", text, (bill.TargetCount ?? 0).ToString(CultureInfo.InvariantCulture));
                    break;
            }
            if (bill.Suspended) text = Strings.Format("bills.suspended", text);
            if (bill.Paused) text = Strings.Format("bills.paused", text);
            return text;
        }

        /// <summary><see cref="MapCommands.QueueBill"/> at the bench shown, its reason verbatim.</summary>
        public MapCommandResult Queue(string recipeDefName) => Show(MapCommands.QueueBill(_bench.Position, recipeDefName));

        /// <summary><see cref="MapCommands.SetBillSuspended"/> for bill <paramref name="billIndex"/>, its reason
        /// verbatim.</summary>
        public MapCommandResult SetSuspended(int billIndex, bool suspended) =>
            Show(MapCommands.SetBillSuspended(_bench.Position, billIndex, suspended));

        private MapCommandResult Show(MapCommandResult result)
        {
            LastResult = result;
            LeverReads.Invalidate();
            _feedback.gameObject.SetActive(true);
            _feedback.text = result.Reason;
            _feedback.color = result.Changed ? UiStyle.Ink : UiStyle.RefusalInk;
            if (!(result.Changed)) UiCues.Play(Audio.UiCue.Refuse);
            return result;
        }

        /// <summary>A row for the next bill index: the bill in words, and a button that flips that bill's
        /// suspension as last read.</summary>
        private void AddBillRow()
        {
            int index = _billRows.Count;
            string number = index.ToString(CultureInfo.InvariantCulture);
            RectTransform row = UiStyle.CreateRect("BillRow " + number, _bills); // not player text: a name
            UiStyle.AddHorizontalRun(row.gameObject, 0f, UiStyle.Spacing);
            UiStyle.Size(row.gameObject, -1f, ButtonHeight + 4f);

            TextMeshProUGUI text = UiStyle.CreateText("Bill", row, UiStyle.SmallSize, UiStyle.Ink);
            text.alignment = TextAlignmentOptions.Left;
            UiStyle.Size(text.gameObject, -1f, ButtonHeight + 4f).flexibleWidth = 1f;

            Button b = UiStyle.CreateButton("Bill " + number, row, // not player text: a name
                UiStyle.Plank, UiStyle.Plaster, out TextMeshProUGUI verb);
            verb.fontSize = UiStyle.SmallSize;
            UiStyle.Size(b.gameObject, ToggleWidth, ButtonHeight);
            UiLever.Tag(b, Lever.SetBillSuspended);
            b.onClick.AddListener(() =>
            {
                if (_bench == null || index >= _bench.Bills.Count) return;
                SetSuspended(_bench.Bills[index].Index, !_bench.Bills[index].Suspended);
            });
            _billRows.Add((row.gameObject, text, b, verb));
        }
    }
}
