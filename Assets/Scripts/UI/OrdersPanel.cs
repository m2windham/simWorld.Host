using System.Collections.Generic;
using System.Globalization;
using SimWorld.God.View;
using SimWorld.Map;
using SimWorld.Map.View;
using UnityEngine;
using UnityEngine.UI;

namespace SimWorldHost.UI
{
    /// <summary>What an order is done to: a place, or a thing of one kind standing there.</summary>
    public enum OrderTarget
    {
        /// <summary>The clicked cell itself (<see cref="MapCommands.OrderJob(int, string, IntVec3)"/>).</summary>
        Cell,

        /// <summary>A built thing on the cell, rock included (natural rock is a building in content).</summary>
        Building,

        /// <summary>A plant on the cell.</summary>
        Plant,

        /// <summary>Someone on the cell other than the one being ordered.</summary>
        Pawn,
    }

    /// <summary>One order the panel offers: its button label, the <c>JobDef</c> it names, and what it targets.</summary>
    public readonly struct OrderKind
    {
        public OrderKind(string label, string jobDefName, OrderTarget target)
        {
            Label = label;
            JobDefName = jobDefName;
            Target = target;
        }

        public string Label { get; }
        public string JobDefName { get; }
        public OrderTarget Target { get; }
    }

    /// <summary>
    /// "Go and do that, there", for one citizen: shown beside the <see cref="CellInspector"/> when the cell
    /// picked holds a citizen of the open settlement. An order button arms targeting; the next left click on
    /// the map names the target and makes one <see cref="MapCommands.OrderJob(int, string, IntVec3)"/> (or its
    /// Thing overload). "Cancel orders" is <see cref="MapCommands.CancelOrder"/>. Every result's reason is
    /// shown verbatim. Right click or Escape disarms (through <see cref="UiShell"/>, which owns the input).
    ///
    /// <para/><b>Who.</b> Only a citizen on the open settlement's roster (<see cref="GodViewSnapshot.CitizensOf"/>,
    /// matched by <see cref="PawnView.ThingId"/>): a trader, a raider or an animal on the cell is not offered
    /// orders. The core would take some of those (it checks only that an order could ever be carried out), but
    /// a player directs their own people. Once picked, the citizen stays the subject while the same cell stays
    /// selected, even after they walk off it, so the player can watch the order being carried out.
    ///
    /// <para/><b>Which orders.</b> The seam names no list of orderable jobs (REQ-004), so <see cref="Kinds"/> is
    /// a short, fixed set of <c>JobDef</c>s from content whose drivers take one target: Goto (a cell), Mine (a
    /// rock), CutPlant and Harvest (a plant), Hunt and TendPatient (someone). The core never refuses an order
    /// for being unwise, nor for a target of the wrong kind; a job that cannot be done fails in the simulation
    /// and the citizen goes back to work. When the clicked cell has nothing of the kind an order needs, the
    /// panel names no target and asks for another click instead of sending a guess.
    ///
    /// <para/><b>What they are doing</b> is the roster's own <see cref="CitizenLine.ActivityLabel"/>, after their
    /// name in the panel's title, so the player sees an order taken. Whether a job is the player's order is not on the seam (REQ-004), so
    /// "Cancel orders" is always offered and says "no orders to cancel" in the core's words when there are none.
    /// </summary>
    public sealed class OrdersPanel : MonoBehaviour
    {
        private const float ButtonHeight = 24f;

        /// <summary>The orders offered, in button order.</summary>
        public static readonly OrderKind[] Kinds =
        {
            new OrderKind("Go to", "Goto", OrderTarget.Cell),
            new OrderKind("Mine", "Mine", OrderTarget.Building),
            new OrderKind("Cut plant", "CutPlant", OrderTarget.Plant),
            new OrderKind("Harvest", "Harvest", OrderTarget.Plant),
            new OrderKind("Hunt", "Hunt", OrderTarget.Pawn),
            new OrderKind("Tend", "TendPatient", OrderTarget.Pawn),
        };

        private readonly List<(OrderKind kind, Image fill, Text label)> _buttons = new List<(OrderKind, Image, Text)>();

        private Text _title;
        private string _doing;
        private Text _prompt;
        private Text _feedback;
        private int _subject = -1;
        private int _x = int.MinValue;
        private int _z = int.MinValue;
        private int? _armed;

        /// <summary>The citizen being ordered, or -1.</summary>
        public int Subject => gameObject.activeSelf ? _subject : -1;

        /// <summary>True while the next map click names an order's target.</summary>
        public bool Targeting => _armed.HasValue && gameObject.activeInHierarchy;

        /// <summary>The armed order, or null.</summary>
        public OrderKind? Armed => _armed.HasValue ? Kinds[_armed.Value] : (OrderKind?)null;

        /// <summary>The roster's activity for the citizen, as shown after their name, or null.</summary>
        public string ShownDoing => gameObject.activeSelf ? _doing : null;

        public string ShownPrompt => _prompt != null && _prompt.gameObject.activeSelf ? _prompt.text : null;

        /// <summary>The last command's reason as shown, or null when none is.</summary>
        public string ShownFeedback => _feedback != null && _feedback.gameObject.activeSelf ? _feedback.text : null;

        /// <summary>The last command's result, or null before any.</summary>
        public MapCommandResult LastResult { get; private set; }

        public void Build()
        {
            if (_title != null) return;

            // Its own trimmed panel: it stands beside the inspector rather than under it, so a long pawn
            // description plus the orders never runs the inspector up over the left column.
            RectTransform inner = UiStyle.DecoratePanel(gameObject, UiStyle.PanelFill, fitContent: true);
            UiStyle.AddVerticalStack(inner.gameObject, UiStyle.Padding, 2f);
            _title = UiStyle.CreateText("Title", inner, UiStyle.BodySize, UiStyle.Ink, FontStyle.Bold);

            RectTransform grid = UiStyle.CreateRect("Orders", inner);
            var layout = grid.gameObject.AddComponent<GridLayoutGroup>();
            layout.spacing = new Vector2(UiStyle.Spacing, UiStyle.Spacing);
            layout.cellSize = new Vector2((CellInspector.Width - 2f * UiStyle.TrimWidth - 2f * UiStyle.Padding - 2f * UiStyle.Spacing) / 3f, ButtonHeight);
            layout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            layout.constraintCount = 3;
            for (int i = 0; i < Kinds.Length; i++)
            {
                int captured = i;
                Button b = UiStyle.CreateButton("Order " + Kinds[i].JobDefName, grid, UiStyle.Thatch, UiStyle.TimberDark, out Text label);
                label.text = Kinds[i].Label;
                label.fontSize = UiStyle.SmallSize;
                UiLever.Tag(b, Lever.OrderJob);
                b.onClick.AddListener(() => Arm(captured));
                _buttons.Add((Kinds[i], (Image)b.targetGraphic, label));
            }

            Button cancel = UiStyle.CreateButton("CancelOrders", inner, UiStyle.Plank, UiStyle.Plaster, out Text cancelLabel);
            cancelLabel.text = "Cancel orders";
            cancelLabel.fontSize = UiStyle.SmallSize;
            UiStyle.Size(cancel.gameObject, -1f, ButtonHeight);
            UiLever.Tag(cancel, Lever.CancelOrder);
            cancel.onClick.AddListener(() => CancelOrders());

            _prompt = UiStyle.CreateText("Prompt", inner, UiStyle.SmallSize, UiStyle.Ink, FontStyle.Bold);
            _prompt.gameObject.SetActive(false);
            _feedback = UiStyle.CreateText("Feedback", inner, UiStyle.SmallSize, UiStyle.Ink, FontStyle.Italic);
            _feedback.gameObject.SetActive(false);
        }

        /// <summary>
        /// Shows the orders for the citizen picked at (<paramref name="x"/>, <paramref name="z"/>), or hides the
        /// panel. A new cell picks again: a citizen standing on it, or nobody. The same cell keeps the citizen
        /// picked there, wherever they have walked, until they leave the map.
        /// </summary>
        public void Render(MapViewSnapshot snapshot, int x, int z)
        {
            Build();
            bool sameCell = x == _x && z == _z;
            _x = x;
            _z = z;

            SettlementRoster roster = snapshot.HasMap ? GodViewSnapshot.CitizensOf(snapshot.Tile) : null;
            PawnView subject = null;
            if (sameCell && _subject >= 0) subject = FindPawn(snapshot, _subject);
            if (subject == null) subject = CitizenAt(snapshot, roster, x, z);

            if (subject == null)
            {
                Hide();
                return;
            }

            if (subject.ThingId != _subject)
            {
                _feedback.gameObject.SetActive(false);
                Disarm();
            }
            _subject = subject.ThingId;
            gameObject.SetActive(true);

            // One line for who and what they are doing, so the panel stays short under a long pawn description.
            CitizenLine line = FindLine(roster, _subject);
            _doing = line != null && !string.IsNullOrEmpty(line.ActivityLabel) ? line.ActivityLabel : null;
            _title.text = _doing != null ? "Orders: " + subject.Label + ", " + _doing : "Orders: " + subject.Label;
            RenderButtons();
        }

        /// <summary>An order button: arms that order; the same button again disarms it.</summary>
        public void Arm(int kindIndex)
        {
            if (_armed == kindIndex)
            {
                Disarm();
                return;
            }
            _armed = kindIndex;
            _prompt.gameObject.SetActive(true);
            _prompt.text = Kinds[kindIndex].Label + ": click " + TargetWords(Kinds[kindIndex].Target)
                + ". Right click or Esc stops.";
            RenderButtons();
        }

        /// <summary>Leaves targeting. Keeps the last reason, which is still true.</summary>
        public void Disarm()
        {
            _armed = null;
            if (_prompt != null) _prompt.gameObject.SetActive(false);
            RenderButtons();
        }

        /// <summary>
        /// The map click that names the armed order's target. Returns the core's result, or null when the cell
        /// holds nothing of the kind the order needs (the prompt says so and targeting stays on) or when no
        /// order is armed. After a sent order targeting ends, as one order is one act.
        /// </summary>
        public MapCommandResult ClickTarget(MapViewSnapshot snapshot, int x, int z)
        {
            if (!_armed.HasValue) return null;
            OrderKind kind = Kinds[_armed.Value];
            var cell = new IntVec3(x, 0, z);

            MapCommandResult result;
            if (kind.Target == OrderTarget.Cell)
            {
                result = MapCommands.OrderJob(_subject, kind.JobDefName, cell);
            }
            else
            {
                int? target = TargetAt(snapshot, kind.Target, x, z, _subject);
                if (!target.HasValue)
                {
                    _prompt.text = kind.Label + ": nothing to " + kind.Label.ToLowerInvariant() + " at "
                        + x.ToString(CultureInfo.InvariantCulture) + ", " + z.ToString(CultureInfo.InvariantCulture)
                        + ". Click " + TargetWords(kind.Target) + ".";
                    return null;
                }
                result = MapCommands.OrderJob(_subject, kind.JobDefName, target.Value);
            }

            Disarm();
            return Show(result);
        }

        /// <summary><see cref="MapCommands.CancelOrder"/> for the citizen shown, its reason verbatim.</summary>
        public MapCommandResult CancelOrders()
        {
            Disarm();
            return Show(MapCommands.CancelOrder(_subject));
        }

        /// <summary>The id of what an order of <paramref name="target"/> kind would be aimed at on the cell, or
        /// null. Someone other than <paramref name="subject"/> for a pawn order; a plant; or a built thing that
        /// is not a plan.</summary>
        public static int? TargetAt(MapViewSnapshot s, OrderTarget target, int x, int z, int subject)
        {
            if (!s.HasMap) return null;
            if (target == OrderTarget.Pawn)
            {
                foreach (PawnView p in s.Pawns)
                {
                    if (p.ThingId != subject && p.Position.x == x && p.Position.z == z) return p.ThingId;
                }
                return null;
            }

            foreach (ThingView t in s.AllThings())
            {
                if (x < t.OccupiedMin.x || x >= t.OccupiedMin.x + t.OccupiedSize.x
                    || z < t.OccupiedMin.z || z >= t.OccupiedMin.z + t.OccupiedSize.z)
                {
                    continue;
                }
                if (target == OrderTarget.Plant && t.IsPlant) return t.ThingId;
                if (target == OrderTarget.Building && t.Category == SimWorld.Defs.ThingCategory.Building) return t.ThingId;
            }
            return null;
        }

        /// <summary>The roster citizen standing on the cell, or null.</summary>
        public static PawnView CitizenAt(MapViewSnapshot s, SettlementRoster roster, int x, int z)
        {
            if (!s.HasMap || roster == null) return null;
            foreach (PawnView p in s.Pawns)
            {
                if (p.Position.x == x && p.Position.z == z && FindLine(roster, p.ThingId) != null) return p;
            }
            return null;
        }

        private void OnDisable() => _armed = null;

        private void Hide()
        {
            _subject = -1;
            _feedback.gameObject.SetActive(false);
            Disarm();
            gameObject.SetActive(false);
        }

        private MapCommandResult Show(MapCommandResult result)
        {
            LastResult = result;
            _feedback.gameObject.SetActive(true);
            _feedback.text = result.Reason;
            _feedback.color = result.Changed ? UiStyle.Ink : UiStyle.RefusalInk;
            return result;
        }

        private void RenderButtons()
        {
            for (int i = 0; i < _buttons.Count; i++)
            {
                bool on = _armed == i;
                _buttons[i].fill.color = on ? UiStyle.Plank : UiStyle.Thatch;
                _buttons[i].label.color = on ? UiStyle.Plaster : UiStyle.TimberDark;
            }
        }

        private static string TargetWords(OrderTarget target)
        {
            switch (target)
            {
                case OrderTarget.Building: return "the rock or building";
                case OrderTarget.Plant: return "the plant";
                case OrderTarget.Pawn: return "who";
                default: return "where";
            }
        }

        private static PawnView FindPawn(MapViewSnapshot s, int thingId)
        {
            if (!s.HasMap) return null;
            foreach (PawnView p in s.Pawns)
            {
                if (p.ThingId == thingId) return p;
            }
            return null;
        }

        private static CitizenLine FindLine(SettlementRoster roster, int thingId)
        {
            if (roster == null) return null;
            foreach (CitizenLine c in roster.Citizens)
            {
                if (c.ThingId == thingId) return c;
            }
            return null;
        }
    }
}
