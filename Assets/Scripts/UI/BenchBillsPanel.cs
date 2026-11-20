using System.Collections.Generic;
using System.Globalization;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Map.View;
using UnityEngine;
using UnityEngine.UI;

namespace SimWorldHost.UI
{
    /// <summary>
    /// "Make this here, from now on" and "stop making that": the bills of a workbench, shown inside the
    /// <see cref="CellInspector"/> when the selected cell holds a built bench. Two levers, both through
    /// <see cref="MapCommands"/>: <see cref="MapCommands.QueueBill"/> and <see cref="MapCommands.SetBillSuspended"/>,
    /// each result's <see cref="MapCommandResult.Reason"/> shown verbatim.
    ///
    /// <para/><b>Why the recipe lists are fixed.</b> The seam names no bench's recipes and the host may not walk
    /// the <c>DefDatabase</c> (the same reason <see cref="BuildPanel.Buildables"/> is fixed). So
    /// <see cref="BenchRecipes"/> is the content's own <c>recipeUsers</c>, bench by bench, for every bench that
    /// carries <c>CompProperties_BillGiver</c>; an EditMode test checks each pair against content. Nothing is
    /// greyed out for research or ingredients: <c>QueueBill</c> never refuses those, and a bill for something
    /// nobody can make yet is the player's call.
    ///
    /// <para/><b>Why bills are numbered, not named.</b> <see cref="MapViewSnapshot"/> carries no bill list, so
    /// the panel cannot say which bill is which, nor whether one is suspended (REQ-004 asks for it). The core
    /// numbers a bench's bills from 0 in queue order, and the settlement's own initiatives queue bills too, so
    /// the first bill is often not the player's. The panel offers Suspend and Resume for the first
    /// <see cref="BillSlots"/> numbers and lets the core's reply say what happened, or that there is no such
    /// bill. A blind control, honestly labelled, until the read lands.
    /// </summary>
    public sealed class BenchBillsPanel : MonoBehaviour
    {
        /// <summary>How many bill numbers get a Suspend/Resume pair.</summary>
        public const int BillSlots = 3;

        private const float ButtonHeight = 24f;

        /// <summary>Every bill-giving bench in content and the recipes that name it in <c>recipeUsers</c>.
        /// <c>TableButcher</c> is absent on purpose: it carries no bill-giver comp, so the core refuses any bill
        /// there.</summary>
        public static readonly IReadOnlyDictionary<string, string[]> BenchRecipes = new Dictionary<string, string[]>
        {
            { "FueledStove", new[] { "CookMealSimple", "CookMealFine", "CookMealLavish", "MakePemmican" } },
            { "TableStonecutter", new[] { "Make_Blocks_Sandstone", "Make_Blocks_Granite", "Make_Blocks_Limestone" } },
            { "Smithy", new[] { "Make_MeleeWeapon_Knife" } },
            { "TableTailor", new[] { "Make_Apparel_Shirt" } },
        };

        private readonly Dictionary<string, GameObject> _recipeButtons = new Dictionary<string, GameObject>();

        private Text _title;
        private Text _feedback;
        private string _bench;
        private IntVec3 _benchCell;

        /// <summary>The bench defName shown, or null when the panel is hidden.</summary>
        public string ShownBench => gameObject.activeSelf ? _bench : null;

        /// <summary>The last command's reason as shown, or null when none is.</summary>
        public string ShownFeedback => _feedback != null && _feedback.gameObject.activeSelf ? _feedback.text : null;

        /// <summary>The last command's result, or null before any.</summary>
        public MapCommandResult LastResult { get; private set; }

        /// <summary>The recipe defNames with a Queue button on screen, in order.</summary>
        public List<string> ShownRecipes()
        {
            var shown = new List<string>();
            if (_bench == null || !BenchRecipes.TryGetValue(_bench, out string[] recipes)) return shown;
            foreach (string r in recipes)
            {
                if (_recipeButtons.TryGetValue(r, out GameObject b) && b.activeSelf) shown.Add(r);
            }
            return shown;
        }

        /// <summary>Builds the panel inside this GameObject's rect. Idempotent.</summary>
        public void Build()
        {
            if (_title != null) return;

            UiStyle.AddVerticalStack(gameObject, 0f, 2f);
            _title = UiStyle.CreateText("Title", transform, UiStyle.BodySize, UiStyle.Ink, FontStyle.Bold);

            RectTransform queue = UiStyle.CreateRect("Queue", transform);
            UiStyle.AddVerticalStack(queue.gameObject, 0f, 2f);
            var seen = new HashSet<string>();
            foreach (string[] recipes in BenchRecipes.Values)
            {
                foreach (string recipe in recipes)
                {
                    if (!seen.Add(recipe)) continue;
                    string captured = recipe;
                    Button b = UiStyle.CreateButton("Queue " + recipe, queue, UiStyle.Thatch, UiStyle.TimberDark, out Text label);
                    label.text = "Queue: " + BuildPanel.LabelFor(recipe);
                    label.fontSize = UiStyle.SmallSize;
                    UiStyle.Size(b.gameObject, -1f, ButtonHeight);
                    UiLever.Tag(b, Lever.QueueBill);
                    b.onClick.AddListener(() => Queue(captured));
                    _recipeButtons.Add(recipe, b.gameObject);
                }
            }

            Text note = UiStyle.CreateText("BillsNote", transform, UiStyle.SmallSize, UiStyle.MutedInk, FontStyle.Italic);
            note.text = "Bills are numbered from 0 in queue order; the seam does not list them yet.";

            RectTransform slots = UiStyle.CreateRect("Suspend", transform);
            var grid = slots.gameObject.AddComponent<GridLayoutGroup>();
            grid.spacing = new Vector2(UiStyle.Spacing, UiStyle.Spacing);
            grid.cellSize = new Vector2((CellInspector.Width - 2f * UiStyle.TrimWidth - 2f * UiStyle.Padding - UiStyle.Spacing) * 0.5f, ButtonHeight);
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 2;
            for (int i = 0; i < BillSlots; i++)
            {
                AddSuspendButton(slots, i, true);
                AddSuspendButton(slots, i, false);
            }

            _feedback = UiStyle.CreateText("Feedback", transform, UiStyle.SmallSize, UiStyle.Ink, FontStyle.Italic);
            _feedback.gameObject.SetActive(false);
        }

        /// <summary>The built bill-giving bench whose footprint covers (<paramref name="x"/>, <paramref name="z"/>),
        /// or null. Only a <see cref="ThingCategory.Building"/>: a Blueprint or Frame carries its own defName and
        /// takes no bills.</summary>
        public static bool TryBenchAt(MapViewSnapshot s, int x, int z, out ThingView bench)
        {
            bench = default;
            if (!s.HasMap) return false;
            foreach (ThingView t in s.AllThings())
            {
                if (t.Category == ThingCategory.Building && BenchRecipes.ContainsKey(t.DefName)
                    && x >= t.OccupiedMin.x && x < t.OccupiedMin.x + t.OccupiedSize.x
                    && z >= t.OccupiedMin.z && z < t.OccupiedMin.z + t.OccupiedSize.z)
                {
                    bench = t;
                    return true;
                }
            }
            return false;
        }

        /// <summary>Shows the bills controls for the bench on the cell, or hides the panel when there is none.
        /// A reason stays on screen only while the same bench is shown.</summary>
        public void Render(MapViewSnapshot snapshot, int x, int z)
        {
            Build();
            if (!TryBenchAt(snapshot, x, z, out ThingView bench))
            {
                _bench = null;
                _feedback.gameObject.SetActive(false);
                gameObject.SetActive(false);
                return;
            }

            if (bench.DefName != _bench || bench.Position != _benchCell) _feedback.gameObject.SetActive(false);
            _bench = bench.DefName;
            _benchCell = bench.Position;
            gameObject.SetActive(true);
            _title.text = "Bills: " + BuildPanel.LabelFor(_bench);

            string[] recipes = BenchRecipes[_bench];
            foreach (KeyValuePair<string, GameObject> pair in _recipeButtons)
            {
                pair.Value.SetActive(System.Array.IndexOf(recipes, pair.Key) >= 0);
            }
        }

        /// <summary><see cref="MapCommands.QueueBill"/> at the bench shown, its reason verbatim.</summary>
        public MapCommandResult Queue(string recipeDefName) => Show(MapCommands.QueueBill(_benchCell, recipeDefName));

        /// <summary><see cref="MapCommands.SetBillSuspended"/> for bill <paramref name="billIndex"/>, its reason
        /// verbatim.</summary>
        public MapCommandResult SetSuspended(int billIndex, bool suspended) =>
            Show(MapCommands.SetBillSuspended(_benchCell, billIndex, suspended));

        private MapCommandResult Show(MapCommandResult result)
        {
            LastResult = result;
            _feedback.gameObject.SetActive(true);
            _feedback.text = result.Reason;
            _feedback.color = result.Changed ? UiStyle.Ink : UiStyle.RefusalInk;
            return result;
        }

        private void AddSuspendButton(RectTransform parent, int index, bool suspend)
        {
            string text = (suspend ? "Suspend " : "Resume ") + index.ToString(CultureInfo.InvariantCulture);
            Button b = UiStyle.CreateButton(text, parent, suspend ? UiStyle.Plank : UiStyle.Thatch,
                suspend ? UiStyle.Plaster : UiStyle.TimberDark, out Text label);
            label.text = text;
            label.fontSize = UiStyle.SmallSize;
            UiLever.Tag(b, Lever.SetBillSuspended);
            b.onClick.AddListener(() => SetSuspended(index, suspend));
        }
    }
}
