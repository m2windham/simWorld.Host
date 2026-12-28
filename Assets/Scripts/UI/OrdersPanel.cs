using System.Collections.Generic;
using System.Globalization;
using SimWorld.God.View;
using SimWorld.Map;
using SimWorld.Map.View;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace SimWorldHost.UI
{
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
    /// <para/><b>Which orders.</b> One button per <see cref="LeverCatalogue.OrderableJobs"/>, labelled with the
    /// job's own label. A Cell job takes the clicked cell; a Thing job takes someone other than the subject
    /// standing there, else the first thing covering the cell that is not a plan. The core never refuses an order
    /// for being unwise, nor for a target of the wrong kind; a job that cannot be done fails in the simulation
    /// and the citizen goes back to work. When the cell holds nothing at all, the panel names no target and asks
    /// again with the job's <see cref="OrderableJob.TargetHint"/>.
    ///
    /// <para/><b>What they are doing</b> is the roster's own <see cref="CitizenLine.ActivityLabel"/>, after their
    /// name in the panel's title. Whether that is the player's order, and how many more are queued, is
    /// <see cref="SettlementLevers.Citizens"/> (read through <see cref="LeverReads"/>), on the status line; "Cancel
    /// orders" is offered only while there is something to cancel.
    /// </summary>
    public sealed class OrdersPanel : MonoBehaviour
    {
        private const float ButtonHeight = 24f;

        private readonly List<(OrderableJob job, Image fill, TextMeshProUGUI label)> _buttons = new List<(OrderableJob, Image, TextMeshProUGUI)>();

        private TextMeshProUGUI _title;
        private string _doing;
        private TextMeshProUGUI _status;
        private GameObject _cancel;
        private TextMeshProUGUI _prompt;
        private TextMeshProUGUI _feedback;
        private int _subject = -1;
        private readonly HashSet<string> _allowed = new HashSet<string>();
        private readonly List<GameObject> _roots = new List<GameObject>();
        private int _x = int.MinValue;
        private int _z = int.MinValue;
        private int? _armed;

        /// <summary>The citizen being ordered, or -1.</summary>
        public int Subject => gameObject.activeSelf ? _subject : -1;

        /// <summary>True while the next map click names an order's target.</summary>
        public bool Targeting => _armed.HasValue && gameObject.activeInHierarchy;

        /// <summary>The armed order, or null.</summary>
        public OrderableJob? Armed => _armed.HasValue ? _buttons[_armed.Value].job : (OrderableJob?)null;

        /// <summary>The jobs with an order button, in button order.</summary>
        public IReadOnlyList<OrderableJob> Jobs
        {
            get
            {
                var jobs = new List<OrderableJob>(_buttons.Count);
                foreach (var b in _buttons) jobs.Add(b.job);
                return jobs;
            }
        }

        /// <summary>The jobs whose buttons are shown for the current citizen: the core's
        /// <c>LeverCatalogue.OrderableJobsFor</c>, which offers a baby, the dead, the immobile and work the person
        /// is incapable of nothing.</summary>
        public IReadOnlyList<string> ShownJobs
        {
            get
            {
                var shown = new List<string>();
                for (int i = 0; i < _buttons.Count; i++) if (_roots[i].activeSelf) shown.Add(_buttons[i].job.DefName);
                return shown;
            }
        }

        /// <summary>The status line: whether the citizen is on the player's order and what is queued.</summary>
        public string ShownStatus => gameObject.activeSelf && _status != null ? _status.text : null;

        /// <summary>True when "Cancel orders" is on screen.</summary>
        public bool OffersCancel => _cancel != null && _cancel.activeSelf;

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
            _title = UiStyle.CreateText("Title", inner, UiStyle.BodySize, UiStyle.Ink, FontStyles.Bold);

            RectTransform grid = UiStyle.CreateRect("Orders", inner);
            var layout = grid.gameObject.AddComponent<GridLayoutGroup>();
            layout.spacing = new Vector2(UiStyle.Spacing, UiStyle.Spacing);
            // Two to a row: the catalogue's labels ("Tend patient") are wider than a third of the panel.
            layout.cellSize = new Vector2((CellInspector.Width - 2f * UiStyle.TrimWidth - 2f * UiStyle.Padding - UiStyle.Spacing) / 2f, ButtonHeight);
            layout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            layout.constraintCount = 2;
            IReadOnlyList<OrderableJob> jobs = LeverCatalogue.OrderableJobs();
            for (int i = 0; i < jobs.Count; i++)
            {
                int captured = i;
                Button b = UiStyle.CreateButton("Order " + jobs[i].DefName, grid, // not player text: a name
                    UiStyle.Thatch, UiStyle.TimberDark, out TextMeshProUGUI label);
                label.text = JobLabel(jobs[i].DefName);
                label.fontSize = UiStyle.SmallSize;
                UiLever.Tag(b, Lever.OrderJob);
                b.onClick.AddListener(() => Arm(captured));
                _buttons.Add((jobs[i], (Image)b.targetGraphic, label));
                _roots.Add(b.gameObject);
            }

            _status = UiStyle.CreateText("Status", inner, UiStyle.SmallSize, UiStyle.MutedInk);

            Button cancel = UiStyle.CreateButton("CancelOrders", inner, UiStyle.Plank, UiStyle.Plaster, out TextMeshProUGUI cancelLabel);
            cancelLabel.text = Strings.Get("orders.cancel");
            cancelLabel.fontSize = UiStyle.SmallSize;
            UiStyle.Size(cancel.gameObject, -1f, ButtonHeight);
            UiLever.Tag(cancel, Lever.CancelOrder);
            cancel.onClick.AddListener(() => CancelOrders());
            _cancel = cancel.gameObject;

            _prompt = UiStyle.CreateText("Prompt", inner, UiStyle.SmallSize, UiStyle.Ink, FontStyles.Bold);
            _prompt.gameObject.SetActive(false);
            _feedback = UiStyle.CreateText("Feedback", inner, UiStyle.SmallSize, UiStyle.Ink, FontStyles.Italic);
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
            _title.text = _doing != null ? Strings.Format("orders.titleDoing", subject.Label, _doing) : Strings.Format("orders.title", subject.Label);

            // Only what this person could do: the second playtest offered a baby Mine, Hunt and Tend patient.
            _allowed.Clear();
            foreach (OrderableJob job in LeverCatalogue.OrderableJobsFor(_subject)) _allowed.Add(job.DefName);
            if (_armed.HasValue && !_allowed.Contains(_buttons[_armed.Value].job.DefName)) Disarm();

            CitizenOrdersView state = FindOrders(LeverReads.For(snapshot), _subject);
            _status.text = _allowed.Count == 0 ? NoOrdersText(subject.Label) : StatusOf(state);
            _cancel.SetActive(state != null && state.HasOrders);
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
            _prompt.text = Strings.Format("orders.prompt", JobLabel(_buttons[kindIndex].job.DefName), _buttons[kindIndex].job.TargetHint,
                BuildPanel.CancelHint);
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
            OrderableJob job = _buttons[_armed.Value].job;
            var cell = new IntVec3(x, 0, z);

            MapCommandResult result;
            if (job.Target == OrderTargetKind.Cell)
            {
                result = MapCommands.OrderJob(_subject, job.DefName, cell);
            }
            else
            {
                int? target = TargetAt(snapshot, x, z, _subject);
                if (!target.HasValue)
                {
                    _prompt.text = Strings.Format("orders.nothingThere", JobLabel(job.DefName), x.ToString(CultureInfo.InvariantCulture),
                        z.ToString(CultureInfo.InvariantCulture), job.TargetHint);
                    return null;
                }
                result = MapCommands.OrderJob(_subject, job.DefName, target.Value);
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

        /// <summary>The id of what a Thing order would be aimed at on the cell, or null: someone other than
        /// <paramref name="subject"/> standing there, else the first thing covering the cell that is not a plan
        /// (a Blueprint or Frame).</summary>
        public static int? TargetAt(MapViewSnapshot s, int x, int z, int subject)
        {
            if (!s.HasMap) return null;
            foreach (PawnView p in s.Pawns)
            {
                if (p.ThingId != subject && p.Position.x == x && p.Position.z == z) return p.ThingId;
            }

            foreach (ThingView t in s.AllThings())
            {
                if (x < t.OccupiedMin.x || x >= t.OccupiedMin.x + t.OccupiedSize.x
                    || z < t.OccupiedMin.z || z >= t.OccupiedMin.z + t.OccupiedSize.z
                    || t.Category == SimWorld.Defs.ThingCategory.Blueprint || t.Category == SimWorld.Defs.ThingCategory.Frame)
                {
                    continue;
                }
                return t.ThingId;
            }
            return null;
        }

        /// <summary>A job's name for the player: its content label (<see cref="DefLabels.LabelOf"/>), or, for a
        /// JobDef that carries no label in content (most do not), its defName with its words spaced out
        /// ("TendPatient" reads "Tend patient").</summary>
        public static string JobLabel(string jobDefName)
        {
            string label = DefLabels.LabelOf(jobDefName);
            if (label != jobDefName || string.IsNullOrEmpty(label)) return label;
            var spaced = new System.Text.StringBuilder(label.Length + 4);
            for (int i = 0; i < label.Length; i++)
            {
                char c = label[i];
                if (i > 0 && char.IsUpper(c) && char.IsLower(label[i - 1]))
                {
                    spaced.Append(' ').Append(char.ToLowerInvariant(c));
                }
                else
                {
                    spaced.Append(c);
                }
            }
            return spaced.ToString();
        }

        /// <summary>The status line for one citizen's order state, from <see cref="CitizenOrdersView"/>.</summary>
        public static string StatusOf(CitizenOrdersView state)
        {
            if (state == null || !state.HasOrders) return OwnWork;
            string text = state.OnPlayerOrder
                ? Strings.Format("orders.onYourOrder", JobLabel(state.CurrentJobDefName))
                : Strings.Get("orders.notStarted");
            if (state.QueuedOrders > 0) text = Strings.Format("orders.queued", text, state.QueuedOrders.ToString(CultureInfo.InvariantCulture));
            return text;
        }

        /// <summary>The status line for a citizen with no orders.</summary>
        public static string OwnWork => Strings.Get("orders.ownWork");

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
            LeverReads.Invalidate();
            _feedback.gameObject.SetActive(true);
            _feedback.text = result.Reason;
            _feedback.color = result.Changed ? UiStyle.Ink : UiStyle.RefusalInk;
            if (!(result.Changed)) UiCues.Play(Audio.UiCue.Refuse);
            return result;
        }

        /// <summary>The status line for someone the core offers no order at all (a baby, someone who cannot move).</summary>
        public static string NoOrdersText(string label) => Strings.Format("orders.none", label);

        private void RenderButtons()
        {
            for (int i = 0; i < _buttons.Count; i++)
            {
                _roots[i].SetActive(_subject < 0 || _allowed.Contains(_buttons[i].job.DefName));
                bool on = _armed == i;
                _buttons[i].fill.color = on ? UiStyle.Plank : UiStyle.Thatch;
                _buttons[i].label.color = on ? UiStyle.Plaster : UiStyle.TimberDark;
            }
        }

        private static CitizenOrdersView FindOrders(SettlementLevers levers, int thingId)
        {
            foreach (CitizenOrdersView c in levers.Citizens)
            {
                if (c.ThingId == thingId) return c;
            }
            return null;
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
