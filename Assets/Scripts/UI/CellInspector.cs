using System.Collections.Generic;
using System.Globalization;
using SimWorld.Defs;
using SimWorld.God.View;
using SimWorld.Map;
using SimWorld.Map.View;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace SimWorldHost.UI
{
    /// <summary>One line of the inspector: a label, the value as drawn, and the view property it came from.</summary>
    public readonly struct InspectorLine
    {
        public InspectorLine(string label, string value, string source, bool heading = false)
        {
            Label = label;
            Value = value;
            Source = source;
            Heading = heading;
        }

        public string Label { get; }
        public string Value { get; }

        /// <summary>The public property of <see cref="MapViewSnapshot"/>, <see cref="ThingView"/> or
        /// <see cref="PawnView"/> this line reads. <c>UiShellTests</c> checks every line has one, so the panel
        /// cannot show a number the seam does not carry.</summary>
        public string Source { get; }

        public bool Heading { get; }

        /// <summary>The label as the player reads it: <see cref="Label"/> is the English handle code and tests match on,
        /// shown through <c>insp.label.&lt;Label without spaces&gt;</c>.</summary>
        public string ShownLabel => string.IsNullOrEmpty(Label) ? Label : LabelWords(Label);

        public string Text => string.IsNullOrEmpty(Label) ? Value : Strings.Format("insp.line", ShownLabel, Value);

        /// <summary>The table's words for a line label, or the label itself where the table has none.</summary>
        public static string LabelWords(string label)
        {
            string key = "insp.label." + label.Replace(" ", string.Empty);
            return Strings.Has(key) ? Strings.Get(key) : label;
        }
    }

    /// <summary>
    /// What stands on one cell, read-only, from a fresh <see cref="MapViewSnapshot"/>. It answers the
    /// player's "what is that, and is it all right?" before they decide what to do about it.
    ///
    /// <para/><b>Only what the views carry.</b> Every line names its source property. There are no needs,
    /// mood, skills or names for things here, because <see cref="PawnView"/> and <see cref="ThingView"/> do
    /// not carry them (<see cref="PawnView"/>'s own doc: "what is missing is the point"); asking for a
    /// named citizen's inner life is a request to the core, not a field to make up here. Things are shown
    /// by defName because the view carries no label. The one exception is a citizen's gear: what they hold and
    /// wear comes from <see cref="CitizenView.Gear"/> (label, era, condition), read for the person on the
    /// selected cell only.
    ///
    /// <para/>A cell maps to the world as the renderer draws it: cell (x, z) spans world x..x+1, z..z+1 at
    /// y = 0. <see cref="TryCellAt"/> picks against the heights of what stands there (<see cref="CellPicker"/>).
    ///
    /// <para/><b>One lever: Cancel.</b> When a Blueprint or a Frame covers the cell the panel offers
    /// <see cref="MapCommands.CancelDesignation"/> and shows its reason verbatim. On a Frame it reads "Stop building":
    /// the core now stops a site under construction and puts its materials back on the ground (it once left Frames
    /// alone, and the player had no way at all to stop a build they had started).
    ///
    /// <para/><b>Bills.</b> When a built workbench covers the cell, <see cref="BenchBillsPanel"/> under the
    /// lines offers its bills (<see cref="MapCommands.QueueBill"/>, <see cref="MapCommands.SetBillSuspended"/>).
    ///
    /// <para/><b>Orders.</b> When a citizen of the open settlement stands on the cell, <see cref="OrdersPanel"/>,
    /// beside the inspector, offers direct orders for them (<see cref="MapCommands.OrderJob(int, string, IntVec3)"/>,
    /// <see cref="MapCommands.CancelOrder"/>).
    /// </summary>
    public sealed class CellInspector : MonoBehaviour
    {
        public const float Width = 300f;

        private readonly List<InspectorLine> _lines = new List<InspectorLine>();
        private readonly List<TextMeshProUGUI> _texts = new List<TextMeshProUGUI>();

        private TextMeshProUGUI _title;
        private RectTransform _body;
        private GameObject _cancel;
        private TextMeshProUGUI _cancelLabel;
        private Button _cancelButton;
        private GameObject _heritage;
        private TextMeshProUGUI _heritageLabel;
        private int? _heritageThing;
        private bool _heritageKeep;
        private TextMeshProUGUI _feedback;
        private BenchBillsPanel _bills;
        private BuildingCard _building;
        private OrdersPanel _orders;
        private int _x = int.MinValue;
        private int _z = int.MinValue;

        /// <summary>The lines last drawn, for tests.</summary>
        public IReadOnlyList<InspectorLine> ShownLines => _lines;

        public string ShownTitle => _title != null ? _title.text : null;

        /// <summary>The cell last drawn, for code that needs to know which (the title names it in words).</summary>
        public Vector2Int ShownCell => new Vector2Int(_x, _z);

        /// <summary>
        /// What the header calls the cell, in the player's words: the first thing described on it (a pawn, a
        /// building, a plant), or else its ground; empty when there is nothing to say. Never coordinates or a
        /// tick, which were a developer's readout.
        /// </summary>
        public static string PlaceTitle(IReadOnlyList<InspectorLine> lines)
        {
            string ground = null;
            foreach (InspectorLine line in lines)
            {
                if (line.Heading && !string.IsNullOrEmpty(line.Text)) return Capitalised(line.Text);
                if (ground == null && line.Label == "Ground") ground = line.Value;
            }
            return ground != null ? Capitalised(ground) : string.Empty;
        }

        /// <summary>True when the Cancel control is on screen.</summary>
        public bool OffersCancel => _cancel != null && _cancel.activeSelf;

        /// <summary>The heritage control's label ("Keep as heritage" or "Let it be rebuilt"), or null when the cell
        /// holds no house to keep.</summary>
        public string ShownHeritage => _heritage != null && _heritage.activeSelf ? _heritageLabel.text : null;

        /// <summary>The last Cancel's reason as shown, or null when none is.</summary>
        public string ShownFeedback => _feedback != null && _feedback.gameObject.activeSelf ? _feedback.text : null;

        /// <summary>The bills controls, on screen only while a built bench covers the cell.</summary>
        public BenchBillsPanel Bills => _bills;

        /// <summary>The direct orders, on screen only while a citizen was picked on the cell.</summary>
        public OrdersPanel Orders => _orders;

        /// <summary>The cell a ray meets on the open map, against what stands there
        /// (<see cref="CellPicker.TryCellAt"/>): a click on a wall top, a tree or a roof picks that cell, not
        /// the ground behind it. False when the ray never comes down. Bounds are the caller's to check.</summary>
        public static bool TryCellAt(Ray ray, out Vector2Int cell) => CellPicker.TryCellAt(ray, Camera.main, out cell);

        /// <summary><see cref="TryCellAt(Ray, out Vector2Int)"/> with the caller's cached camera, for a pick
        /// every frame (build-mode hover), where <c>Camera.main</c> is a scene search.</summary>
        public static bool TryCellAt(Ray ray, Camera camera, out Vector2Int cell) => CellPicker.TryCellAt(ray, camera, out cell);

        /// <summary>The cell a ray meets on the flat y = 0 ground plane, floor of x and z: where a ray lands
        /// with nothing standing in its way.</summary>
        public static bool TryGroundCellAt(Ray ray, out Vector2Int cell)
        {
            var ground = new Plane(Vector3.up, Vector3.zero);
            if (!ground.Raycast(ray, out float distance))
            {
                cell = default;
                return false;
            }

            Vector3 hit = ray.GetPoint(distance);
            cell = new Vector2Int(Mathf.FloorToInt(hit.x), Mathf.FloorToInt(hit.z));
            return true;
        }

        /// <summary>Builds the panel inside this GameObject's rect. Idempotent.</summary>
        public void Build()
        {
            if (_body != null) return;

            RectTransform inner = UiStyle.DecoratePanel(gameObject, UiStyle.PanelFill, fitContent: true);
            UiStyle.AddVerticalStack(inner.gameObject, 0f, 0f);

            RectTransform header = UiStyle.CreateRect("Header", inner);
            UiStyle.AddFill(header.gameObject, UiStyle.Trim);
            UiStyle.AddHorizontalRun(header.gameObject, UiStyle.Padding, 0f);
            UiStyle.Size(header.gameObject, -1f, 30f);
            _title = UiStyle.CreateText("Title", header, UiStyle.TitleSize, UiStyle.HeaderInk, FontStyles.Bold);
            _building = UiStyle.CreateRect("Building", inner).gameObject.AddComponent<BuildingCard>(); // a public building's card
            _building.Build();
            _building.gameObject.SetActive(false);

            // The lines scroll inside a view whose height is capped (MaxHeight), so a tall cell never runs the
            // panel up over the left column's Register buttons.
            RectTransform view = UiStyle.CreateRect("LinesView", inner);
            UiStyle.AddFill(view.gameObject, UiStyle.PanelFill);
            view.gameObject.AddComponent<RectMask2D>();
            _bodyView = UiStyle.Size(view.gameObject, -1f, 0f);
            _body = UiStyle.CreateRect("Lines", view);
            _body.anchorMin = new Vector2(0f, 1f);
            _body.anchorMax = Vector2.one;
            _body.pivot = new Vector2(0.5f, 1f);
            _body.sizeDelta = Vector2.zero;
            UiStyle.AddVerticalStack(_body.gameObject, UiStyle.Padding, 2f);
            _body.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            ScrollRect scroll = view.gameObject.AddComponent<ScrollRect>();
            scroll.content = _body;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 32f;

            RectTransform actions = UiStyle.CreateRect("Actions", inner);
            _actions = actions;
            UiStyle.AddVerticalStack(actions.gameObject, UiStyle.Padding, 2f);
            Button cancel = UiStyle.CreateButton("Cancel", actions, UiStyle.Plank, UiStyle.Plaster, out TextMeshProUGUI label);
            label.text = CancelPlanLabel;
            _cancelLabel = label;
            _cancelButton = cancel;
            UiTip.Set(cancel, CancelPlanTip);
            UiStyle.Size(cancel.gameObject, -1f, 28f);
            UiLever.Tag(cancel, Lever.CancelDesignation);
            cancel.onClick.AddListener(() => CancelHere());
            _cancel = cancel.gameObject;
            _cancel.SetActive(false);
            Button heritage = UiStyle.CreateButton("Heritage", actions, UiStyle.Thatch, UiStyle.TimberDark, out _heritageLabel);
            UiStyle.Size(heritage.gameObject, -1f, 28f);
            UiLever.Tag(heritage, Lever.SetHeritage);
            UiTip.Set(heritage, HeritageTip);
            heritage.onClick.AddListener(() => ToggleHeritage());
            _heritage = heritage.gameObject;
            _heritage.SetActive(false);
            _feedback = UiStyle.CreateText("Feedback", actions, UiStyle.SmallSize, UiStyle.Ink, FontStyles.Italic);
            _feedback.gameObject.SetActive(false);

            _bills = UiStyle.CreateRect("Bills", actions).gameObject.AddComponent<BenchBillsPanel>();
            _bills.Build();
            _bills.gameObject.SetActive(false);

            // Beside the inspector, bottom-aligned, outside its layout: under it, a citizen's lines plus the
            // orders would run the inspector up over the left column.
            RectTransform orders = UiStyle.CreateRect("Orders", transform);
            orders.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            orders.anchorMin = new Vector2(1f, 0f);
            orders.anchorMax = new Vector2(1f, 0f);
            orders.pivot = Vector2.zero;
            orders.anchoredPosition = new Vector2(UiStyle.Padding, 0f);
            orders.sizeDelta = new Vector2(Width, 0f);
            _orders = orders.gameObject.AddComponent<OrdersPanel>();
            _orders.Build();
            _orders.gameObject.SetActive(false);
        }

        /// <summary><see cref="MapCommands.CancelDesignation"/> on the cell shown, its reason verbatim, then a
        /// fresh read so the cancelled plan leaves the panel at once.</summary>
        public MapCommandResult CancelHere()
        {
            MapCommandResult result = MapCommands.CancelDesignation(new IntVec3(_x, 0, _z));
            _feedback.gameObject.SetActive(true);
            _feedback.text = result.Reason;
            _feedback.color = result.Changed ? UiStyle.Ink : UiStyle.RefusalInk;
            Render(MapViewSnapshot.Capture(), _x, _z);
            return result;
        }

        /// <summary>
        /// <see cref="GodCommands.SetHeritage"/> for the house shown: keep it as it is, or let renewal rebuild it.
        /// The core keeps or frees the whole house from any wall, door or bed of it; its reason is shown verbatim
        /// (it refuses a house already being replaced, and a town that keeps too much already). Null when the cell
        /// holds no house to act on.
        /// </summary>
        public GodCommandResult ToggleHeritage()
        {
            if (!_heritageThing.HasValue) return null;
            GodCommandResult result = GodCommands.SetHeritage(_heritageThing.Value, _heritageKeep);
            Render(MapViewSnapshot.Capture(), _x, _z);
            _feedback.gameObject.SetActive(true);
            _feedback.text = result.Reason;
            _feedback.color = result.Outcome == GodCommandOutcome.Refused ? UiStyle.RefusalInk : UiStyle.Ink;
            return result;
        }

        /// <summary>The thing id <see cref="GodCommands.SetHeritage"/> is handed for <paramref name="house"/>: a
        /// finished wall, door or bed standing on its plot (any of them keeps the whole house), or null when none
        /// stands yet.</summary>
        public static int? HouseThingId(MapViewSnapshot s, DwellingView house)
        {
            if (house == null || !s.HasMap) return null;
            foreach (ThingView t in s.AllThings())
            {
                if (t.Category != ThingCategory.Building || t.BuildProgress < 1f) continue;
                if (t.Position.x < house.OccupiedMin.x || t.Position.x >= house.OccupiedMin.x + house.OccupiedSize.x
                    || t.Position.z < house.OccupiedMin.z || t.Position.z >= house.OccupiedMin.z + house.OccupiedSize.z)
                {
                    continue;
                }
                if (t.DefName == "Bed" || t.DefName == "Door" || t.DefName.StartsWith("Wall", System.StringComparison.Ordinal)) return t.ThingId;
            }
            return null;
        }

        /// <summary>The heritage control's label for a house that is (<paramref name="isHeritage"/>) or is not kept.</summary>
        public static string HeritageLabel(bool isHeritage) => Strings.Get(isHeritage ? "insp.allowRebuild" : "insp.keepHeritage");

        /// <summary>The heritage control's hover: what keeping a house does.</summary>
        public static string HeritageTip => Strings.Get("insp.heritageTip");

        /// <summary>The line on a house of an older form, which the town replaces in time.</summary>
        public static string ObsoleteText => Strings.Get("insp.obsolete");

        /// <summary>True when a Blueprint's footprint covers (<paramref name="x"/>, <paramref name="z"/>).</summary>
        public static bool BlueprintAt(MapViewSnapshot s, int x, int z) => SiteAt(s, x, z) == ThingCategory.Blueprint;

        /// <summary>The cancel button's face and hover on a plan (a Blueprint) and on a site under construction
        /// (a Frame).</summary>
        public static string CancelPlanLabel => Strings.Get("insp.cancelPlan");
        public static string CancelPlanTip => Strings.Get("insp.cancelPlanTip");
        public static string StopBuildingLabel => Strings.Get("insp.stopBuilding");
        public static string StopBuildingTip => Strings.Get("insp.stopBuildingTip");

        /// <summary>Blueprint or Frame when one's footprint covers (<paramref name="x"/>, <paramref name="z"/>), the
        /// Blueprint first as the core cancels it first; null when neither does.</summary>
        public static ThingCategory? SiteAt(MapViewSnapshot s, int x, int z)
        {
            if (!s.HasMap) return null;
            bool frame = false;
            foreach (ThingView t in s.AllThings())
            {
                if (t.Category != ThingCategory.Blueprint && t.Category != ThingCategory.Frame) continue;
                if (x < t.OccupiedMin.x || x >= t.OccupiedMin.x + t.OccupiedSize.x
                    || z < t.OccupiedMin.z || z >= t.OccupiedMin.z + t.OccupiedSize.z) continue;
                if (t.Category == ThingCategory.Blueprint) return ThingCategory.Blueprint;
                frame = true;
            }
            return frame ? ThingCategory.Frame : (ThingCategory?)null;
        }

        /// <summary>Draws what <paramref name="snapshot"/> says stands on (<paramref name="x"/>,
        /// <paramref name="z"/>).</summary>
        public void Render(MapViewSnapshot snapshot, int x, int z)
        {
            Build();
            if (x != _x || z != _z) _feedback.gameObject.SetActive(false); // a reason belongs to its cell
            _x = x;
            _z = z;
            ThingCategory? site = SiteAt(snapshot, x, z);
            _cancel.SetActive(site.HasValue);
            if (site.HasValue)
            {
                bool frame = site.Value == ThingCategory.Frame;
                _cancelLabel.text = frame ? StopBuildingLabel : CancelPlanLabel;
                UiTip.Set(_cancelButton, frame ? StopBuildingTip : CancelPlanTip);
            }
            DwellingView house = snapshot.HasMap ? DwellingAt(snapshot, x, z) : null;
            _heritageThing = HouseThingId(snapshot, house);
            _heritage.SetActive(_heritageThing.HasValue);
            if (_heritageThing.HasValue)
            {
                _heritageKeep = !house.IsHeritage;
                _heritageLabel.text = HeritageLabel(house.IsHeritage);
            }
            _bills.Render(snapshot, x, z);
            _orders.Render(snapshot, x, z);
            _lines.Clear();
            bool inBounds = snapshot.HasMap && x >= 0 && z >= 0 && x < snapshot.SizeX && z < snapshot.SizeZ;
            CellTemperatureView temperature = inBounds ? MapViewSnapshot.TemperatureAt(snapshot.Tile, new IntVec3(x, 0, z)) : null;
            SettlementRoster roster = snapshot.HasMap ? GodViewSnapshot.CitizensOf(snapshot.Tile) : null;
            // A slow-clock read, as the core asks: on a click and on the inspector's own refresh, never per frame.
            SettlementBuildings buildings = inBounds ? MapViewSnapshot.CaptureBuildings(snapshot.Tile) : null;
            _building.Render(buildings, x, z);
            Describe(snapshot, x, z, _lines, temperature, id => GearOf(roster, id), buildings);
            if (snapshot.HasMap) DescribeHouseholds(snapshot, roster, x, z, _lines);
            if (snapshot.HasMap)
            {
                DescribeLevers(LeverReads.For(snapshot), x, z, _lines);
                DescribeMarks(LeverReads.Marks(snapshot), snapshot, x, z, _lines);
            }

            while (_texts.Count < _lines.Count)
            {
                _texts.Add(UiStyle.CreateText("Line", _body, UiStyle.SmallSize, UiStyle.Ink));
            }
            for (int i = 0; i < _texts.Count; i++)
            {
                TextMeshProUGUI text = _texts[i];
                bool used = i < _lines.Count;
                text.gameObject.SetActive(used);
                if (!used) continue;

                InspectorLine line = _lines[i];
                text.text = line.Text;
                text.fontStyle = line.Heading ? FontStyles.Bold : FontStyles.Normal;
                text.fontSize = line.Heading ? UiStyle.BodySize : UiStyle.SmallSize;
                text.color = line.Heading ? UiStyle.Ink : UiStyle.MutedInk;
            }
            _title.text = PlaceTitle(_lines);
            FitHeight();
        }

        private LayoutElement _bodyView;
        private RectTransform _actions;
        private const float HeaderHeight = 30f;

        /// <summary>The most the whole panel may stand, in canvas units; 0 or less for no cap. Set by the shell
        /// from the room under the left column.</summary>
        public float MaxHeight { get; set; }

        /// <summary>The height the lines' view was given: all of them, or what the cap leaves, scrolling.</summary>
        public float ShownBodyHeight => _bodyView != null ? _bodyView.preferredHeight : 0f;

        /// <summary>The lines' view height: their own, or less when <paramref name="max"/> (the panel's cap)
        /// leaves less once the header and the actions are taken. Never below a few lines.</summary>
        public static float BodyHeight(float natural, float max, float header, float actions)
        {
            if (max <= 0f) return natural;
            return Mathf.Clamp(max - header - actions, Mathf.Min(natural, 60f), natural);
        }

        private void FitHeight()
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(_body);
            float natural = LayoutUtility.GetPreferredHeight(_body);
            float actions = _actions != null ? LayoutUtility.GetPreferredHeight(_actions) : 0f;
            float card = 0f;
            if (_building != null && _building.gameObject.activeSelf)
            {
                // The building card stands between the header and the lines, so the cap leaves the lines less.
                LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)_building.transform);
                card = LayoutUtility.GetPreferredHeight((RectTransform)_building.transform);
            }
            float h = BodyHeight(natural, MaxHeight, HeaderHeight + 2f * UiStyle.TrimWidth + card, actions);
            _bodyView.minHeight = h;
            _bodyView.preferredHeight = h;
        }

        /// <summary>Every line for one cell: the absence reason verbatim when there is no map; otherwise the building
        /// that holds the cell (<paramref name="buildings"/>' <see cref="SettlementBuildings.BuildingAt"/>: a house by its
        /// <see cref="DwellingView"/>, any other by its role, size and whether it is finished), then the ground and the
        /// roof (neither inside natural rock), the room's air outside a house, each pawn on the cell, then each Thing
        /// whose footprint covers it: the interior, which the renderer shows by lifting the selected building's roof.
        /// <paramref name="buildings"/> null (no click-time read) leaves the building out, and a house is still
        /// found by its plot. <paramref name="temperature"/> is the click-time read for the cell
        /// (<see cref="MapViewSnapshot.TemperatureAt(int, IntVec3)"/>), or null. <paramref name="gearOf"/> gives a pawn's
        /// gear by thing id when it is a citizen (<see cref="CitizenView.Gear"/>), else null, and the pawn is described
        /// from the map view's defNames.</summary>
        public static void Describe(MapViewSnapshot s, int x, int z, List<InspectorLine> into, CellTemperatureView temperature = null,
            System.Func<int, IReadOnlyList<GearView>> gearOf = null, SettlementBuildings buildings = null)
        {
            if (!s.HasMap)
            {
                into.Add(new InspectorLine(null, s.AbsenceReason, nameof(MapViewSnapshot.AbsenceReason)));
                return;
            }
            if (x < 0 || z < 0 || x >= s.SizeX || z >= s.SizeZ) return;

            BuildingView building = buildings != null && buildings.HasMap ? buildings.BuildingAt(new IntVec3(x, 0, z)) : null;
            DwellingView house = building != null
                ? (building.Role == BuildingRole.House ? DwellingById(s, building.DwellingId) : null)
                : DwellingAt(s, x, z);
            if (house != null)
            {
                DescribeDwelling(house, s.OutdoorTemperature, into, s.Dwellings);
                if (building != null) into.Add(new InspectorLine("Size", SizeText(building), nameof(BuildingView.BoundsSize)));
            }
            else if (building != null)
            {
                DescribeBuilding(s, building, into);
            }

            // Natural rock is the rock, not ground: the terrain the core keeps under it means nothing ("shallow water"
            // under a cliff, playtest 4), and neither does a cave ceiling over solid rock.
            bool rock = NaturalRockAt(s, x, z);
            if (!rock)
            {
                into.Add(new InspectorLine("Ground", DefLabels.LabelOf(s.Terrain.TerrainAt(x, z)), nameof(MapViewSnapshot.Terrain)));
                string roof = s.Roofs.RoofAt(x, z);
                if (roof != null) into.Add(new InspectorLine("Overhead", DefLabels.LabelOf(roof), nameof(MapViewSnapshot.Roofs)));
            }
            if (house == null) DescribeRoomAir(temperature, into);

            IReadOnlyList<PawnView> pawns = s.Pawns;
            for (int i = 0; i < pawns.Count; i++)
            {
                if (pawns[i].Position.x == x && pawns[i].Position.z == z) DescribePawn(pawns[i], into, gearOf?.Invoke(pawns[i].ThingId));
            }

            foreach (ThingView t in s.AllThings())
            {
                // A building standing on its own was described as the building, its own lines with it.
                if (building != null && building.ThingId == t.ThingId) continue;
                if (x >= t.OccupiedMin.x && x < t.OccupiedMin.x + t.OccupiedSize.x
                    && z >= t.OccupiedMin.z && z < t.OccupiedMin.z + t.OccupiedSize.z)
                {
                    DescribeThing(t, into);
                }
            }
        }

        /// <summary>True when natural rock (<see cref="ThingView.IsNaturalRock"/>: the mountain or an ore vein in it)
        /// covers (<paramref name="x"/>, <paramref name="z"/>).</summary>
        public static bool NaturalRockAt(MapViewSnapshot s, int x, int z)
        {
            foreach (ThingView t in s.AllThings())
            {
                if (!t.IsNaturalRock) continue;
                if (x >= t.OccupiedMin.x && x < t.OccupiedMin.x + t.OccupiedSize.x
                    && z >= t.OccupiedMin.z && z < t.OccupiedMin.z + t.OccupiedSize.z) return true;
            }
            return false;
        }

        private static DwellingView DwellingById(MapViewSnapshot s, int? id)
        {
            if (!id.HasValue) return null;
            foreach (DwellingView d in s.Dwellings) if (d.DwellingId == id.Value) return d;
            return null;
        }

        /// <summary>"12 x 10 cells", or "1 cell".</summary>
        public static string SizeText(BuildingView b) =>
            b.BoundsSize.x * b.BoundsSize.z == 1 ? Strings.Count("build.count.cell", 1)
                : Strings.Format("insp.sizeCells", b.BoundsSize.x, b.BoundsSize.z);

        /// <summary>
        /// A building that is no house (<see cref="SettlementBuildings.BuildingAt"/>), named as the core names it: its
        /// label as the heading ("Communal hall", "Smithy"), its role where the label does not already say it
        /// ("Kind: workbench"), its size, whether it is finished, and for a hall or a room the beds and doors in it, which
        /// say whether it sleeps everyone and is closed. A building standing on its own carries its thing's own lines
        /// (what it is made of, its condition) under its name.
        /// </summary>
        public static void DescribeBuilding(MapViewSnapshot s, BuildingView b, List<InspectorLine> into)
        {
            into.Add(new InspectorLine(null, Capitalised(b.Label), nameof(BuildingView.Label), heading: true));
            if (b.Role == BuildingRole.Public)
            {
                // BuildingCard shows its kind, age and whether it is finished as icons; the lines keep its size and roof.
                into.Add(new InspectorLine("Size", SizeText(b), nameof(BuildingView.BoundsSize)));
                if (b.IsComplete && !b.Roofed) into.Add(new InspectorLine(null, Strings.Get("insp.notRoofed"), nameof(BuildingView.Roofed)));
                return;
            }
            if (!string.Equals(b.RoleLabel, b.Label, System.StringComparison.OrdinalIgnoreCase))
            {
                into.Add(new InspectorLine("Kind", b.RoleLabel, nameof(BuildingView.RoleLabel)));
            }
            into.Add(new InspectorLine("Size", SizeText(b), nameof(BuildingView.BoundsSize)));
            into.Add(new InspectorLine(null, Strings.Get(b.IsComplete ? "insp.finished" : "insp.underConstruction"), nameof(BuildingView.IsComplete)));

            if (b.ThingId.HasValue)
            {
                foreach (ThingView t in s.AllThings())
                {
                    if (t.ThingId == b.ThingId.Value) DescribeThing(t, into, heading: false);
                }
                return;
            }

            int beds = 0, doors = 0;
            foreach (ThingView t in s.AllThings())
            {
                if (t.BuildProgress < 1f) continue;
                if (t.DefName == "Bed" && b.Contains(t.Position)) beds++;
                else if (t.DefName == "Door" && NextTo(b, t.Position)) doors++;
            }
            into.Add(new InspectorLine("Inside", Strings.Count("insp.count.bed", beds) + ", " + Strings.Count("insp.count.door", doors), nameof(BuildingView.Cells)));
            if (!b.Roofed) into.Add(new InspectorLine(null, Strings.Get("insp.notRoofed"), nameof(BuildingView.Roofed)));
        }

        /// <summary>Within the building's bounds or one cell outside them: where its doors stand (a hall's in its ring, a
        /// room's in the walls round its cells).</summary>
        private static bool NextTo(BuildingView b, IntVec3 c) =>
            c.x >= b.BoundsMin.x - 1 && c.x <= b.BoundsMin.x + b.BoundsSize.x
            && c.z >= b.BoundsMin.z - 1 && c.z <= b.BoundsMin.z + b.BoundsSize.z;

        /// <summary>The house whose plot holds (<paramref name="x"/>, <paramref name="z"/>), or null.</summary>
        public static DwellingView DwellingAt(MapViewSnapshot s, int x, int z)
        {
            IReadOnlyList<DwellingView> houses = s.Dwellings;
            for (int i = 0; i < houses.Count; i++)
            {
                DwellingView d = houses[i];
                if (x >= d.OccupiedMin.x && x < d.OccupiedMin.x + d.OccupiedSize.x
                    && z >= d.OccupiedMin.z && z < d.OccupiedMin.z + d.OccupiedSize.z)
                {
                    return d;
                }
            }
            return null;
        }

        /// <summary>
        /// A house (REQ 007): its rung, whose it is, whether it is still going up, its beds, and the air inside
        /// against the air outside. Each answers a player's question: which rung is this and who lives here (or is
        /// it free for a new household); is it finished or still waiting on builders; does it sleep everyone; and
        /// is it doing its job, keeping a heat wave or a frost out. A finished house with no indoor air is open to
        /// the outdoors (a door or a roof cell missing), which is worth seeing too. A house still going up has
        /// no air of its own yet and gets no temperature line.
        /// </summary>
        public static void DescribeDwelling(DwellingView d, float outdoorTemperature, List<InspectorLine> into,
            IReadOnlyList<DwellingView> all = null)
        {
            into.Add(new InspectorLine(null, Capitalised(d.Label), nameof(DwellingView.Label), heading: true));
            into.Add(new InspectorLine("Household", d.HouseholdName ?? Strings.Get("insp.vacant"), nameof(DwellingView.HouseholdName)));
            if (!d.IsComplete) into.Add(new InspectorLine(null, Strings.Get("insp.underConstruction"), nameof(DwellingView.IsComplete)));
            into.Add(new InspectorLine("Beds", Strings.Format("insp.bedsBuilt", d.BedsStanding, d.BedsPlanned), nameof(DwellingView.BedsStanding)));
            if (d.IndoorTemperature != null)
            {
                into.Add(new InspectorLine("Air", InsideOutside(d.IndoorTemperature.Value, outdoorTemperature), nameof(DwellingView.IndoorTemperature)));
            }
            else if (d.IsComplete)
            {
                into.Add(new InspectorLine("Air", Strings.Format("insp.openAir", Degrees(outdoorTemperature)), nameof(DwellingView.IndoorTemperature)));
            }
            DescribeRenewal(d, all, into);
        }

        /// <summary>
        /// Where a house stands in the town's renewal (era-progression 7.8): the era of its form, its age and the
        /// state of its walls, whether it is behind the era (so renewal will rebuild it in time) or kept as heritage,
        /// and what renewal is doing to it now, with the house that replaces it or that it replaces. Each answers the
        /// question the heritage control is the decision for: is this old house going to go, and when.
        /// </summary>
        public static void DescribeRenewal(DwellingView d, IReadOnlyList<DwellingView> all, List<InspectorLine> into)
        {
            if (!string.IsNullOrEmpty(d.EraDefName))
            {
                into.Add(new InspectorLine("Era", DefLabels.LabelOf(d.EraDefName), nameof(DwellingView.EraDefName)));
            }
            if (d.BuiltTick >= 0)
            {
                into.Add(new InspectorLine("Age", AgeText(d.AgeYears), nameof(DwellingView.AgeYears)));
                into.Add(new InspectorLine("Walls", Percent(d.Condition), nameof(DwellingView.Condition)));
            }
            if (d.IsHeritage)
            {
                into.Add(new InspectorLine(null, HeritageTip, nameof(DwellingView.IsHeritage)));
            }
            else if (d.IsObsolete)
            {
                into.Add(new InspectorLine(null, ObsoleteText, nameof(DwellingView.IsObsolete)));
            }

            string stage = RenewalText(d.Renewal, LabelOfDwelling(all, d.ReplacedByDwellingId));
            if (stage != null) into.Add(new InspectorLine("Renewal", stage, nameof(DwellingView.Renewal)));
            if (d.ReplacesDwellingId.HasValue)
            {
                string old = LabelOfDwelling(all, d.ReplacesDwellingId);
                into.Add(new InspectorLine("Replaces", old != null ? Strings.Format("insp.theOld", old) : Strings.Get("insp.anOlderHouse"), nameof(DwellingView.ReplacesDwellingId)));
            }
        }

        /// <summary>"under a year", "1 year", "3 years" (whole years, rounded down: a house is as old as its
        /// last birthday).</summary>
        public static string AgeText(float years)
        {
            int whole = Mathf.FloorToInt(Mathf.Max(0f, years));
            return whole == 0 ? Strings.Get("insp.underAYear") : Strings.Count("insp.count.year", whole);
        }

        /// <summary>The renewal stage in words, naming the replacement where it is known; null for <c>None</c>.</summary>
        public static string RenewalText(string stage, string replacementLabel)
        {
            string by = replacementLabel ?? Strings.Get("insp.newHouse");
            switch (stage)
            {
                case "Planned": return Strings.Format("insp.renewal.Planned", by);
                case "Underway": return Strings.Format("insp.renewal.Underway", by);
                case "Replaced": return Strings.Format("insp.renewal.Replaced", by);
                default: return null;
            }
        }

        private static string LabelOfDwelling(IReadOnlyList<DwellingView> all, int? id)
        {
            if (all == null || !id.HasValue) return null;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].DwellingId == id.Value) return all[i].Label;
            }
            return null;
        }

        /// <summary>Indoors but in no house (a dormitory, a workshop): the room's air against the outdoor air. Under
        /// the open sky nothing: the outdoor air alone is no decision about this cell.</summary>
        public static void DescribeRoomAir(CellTemperatureView t, List<InspectorLine> into)
        {
            if (t == null || !t.HasMap || t.RoomTemperature == null) return;
            into.Add(new InspectorLine("Room", InsideOutside(t.RoomTemperature.Value, t.OutdoorTemperature)
                + ", " + Strings.Count("build.count.cell", t.RoomCellCount), nameof(CellTemperatureView.RoomTemperature)));
        }

        public static string InsideOutside(float inside, float outside) => Strings.Format("insp.insideOutside", Degrees(inside), Degrees(outside));

        public static string Degrees(float celsius) => Strings.Format("insp.degrees", Mathf.RoundToInt(celsius));

        private static string Capitalised(string s) =>
            Strings.Capitalise(s);

        /// <summary>Each citizen standing on the cell's household, from the settlement roster
        /// (<see cref="CitizenLine.HouseholdName"/>).</summary>
        public static void DescribeHouseholds(MapViewSnapshot s, SettlementRoster roster, int x, int z, List<InspectorLine> into)
        {
            if (roster == null) return;
            foreach (PawnView p in s.Pawns)
            {
                if (p.Position.x != x || p.Position.z != z) continue;
                foreach (CitizenLine c in roster.Citizens)
                {
                    if (c.ThingId != p.ThingId) continue;
                    into.Add(new InspectorLine("Household", c.HouseholdName ?? Strings.Get("insp.none"), nameof(CitizenLine.HouseholdName)));
                    break;
                }
            }
        }


        /// <summary>The standing rules on the cell, from <see cref="SettlementLevers"/>: the zone that holds it
        /// (what a stockpile keeps, what a field sows) and the areas it is painted into.</summary>
        public static void DescribeLevers(SettlementLevers levers, int x, int z, List<InspectorLine> into)
        {
            if (!levers.HasMap) return;
            foreach (ZoneView zone in levers.Zones)
            {
                if (!ZoneHolds(zone, x, z)) continue;
                into.Add(new InspectorLine("Zone", zone.Label + ", " + Strings.Count("build.count.cell", zone.Cells.Count), nameof(SettlementLevers.Zones)));
                if (zone.Kind == ZoneKind.Stockpile)
                {
                    into.Add(new InspectorLine("Keeps", KeepsText(zone.Allowed), nameof(SettlementLevers.Zones)));
                }
                else
                {
                    into.Add(new InspectorLine("Sows", ZoneLabels.WithSowing(DefLabels.LabelOf(zone.PlantDefToGrow), zone.AllowSow),
                        nameof(SettlementLevers.Zones)));
                }
                break;
            }

            var areas = new List<string>(2);
            if (InArea(levers.Home, x, z)) areas.Add(Strings.Get("insp.townBounds"));
            if (InArea(levers.SnowClear, x, z)) areas.Add(Strings.Get("insp.snowClearing"));
            if (areas.Count > 0) into.Add(new InspectorLine("Areas", string.Join(", ", areas), nameof(SettlementLevers.Home)));
        }

        /// <summary>Whether <paramref name="defName"/> belongs to an era the civilization has reached or is
        /// working through, asked through the view's door (<see cref="EraView.IsAvailableInCurrentEra(string)"/>).
        /// With no game running there is no era to judge by, so everything is shown.</summary>
        public static bool InCurrentEra(string defName) => EraView.IsAvailableInCurrentEra(defName);

        /// <summary><paramref name="allowed"/> less what <paramref name="available"/> says the era cannot have
        /// yet. <see cref="ZoneView.Allowed"/> is the filter as the simulation holds it, deliberately unfiltered;
        /// a Stone Age granary that "keeps" bronze and beer reads as a promise the era cannot keep.</summary>
        public static List<DefOption> InEra(IReadOnlyList<DefOption> allowed, System.Func<string, bool> available)
        {
            var kept = new List<DefOption>(allowed.Count);
            foreach (DefOption d in allowed) if (available(d.DefName)) kept.Add(d);
            return kept;
        }

        /// <summary>What a stockpile keeps, in the build panel's goods groups: a group named whole when every
        /// one of its goods is allowed, "some" of it when only part is, then anything outside the groups by label.
        /// "Nothing" when the filter allows nothing. Only goods of the current era count, in the filter and in
        /// the groups (<see cref="InCurrentEra"/>).</summary>
        public static string KeepsText(IReadOnlyList<DefOption> allowed) => KeepsText(allowed, InCurrentEra);

        public static string KeepsText(IReadOnlyList<DefOption> allowed, System.Func<string, bool> available)
        {
            allowed = InEra(allowed, available);
            if (allowed.Count == 0) return Strings.Get("insp.keepsNothing");
            var names = new HashSet<string>();
            foreach (DefOption d in allowed) names.Add(d.DefName);

            var parts = new List<string>();
            var grouped = new HashSet<string>();
            foreach ((string group, string[] defNames) in BuildPanel.GoodsGroups)
            {
                int kept = 0;
                int inEra = 0;
                foreach (string d in defNames)
                {
                    grouped.Add(d);
                    if (!available(d)) continue;
                    inEra++;
                    if (names.Contains(d)) kept++;
                }
                if (inEra > 0 && kept == inEra) parts.Add(BuildPanel.GoodsName(group));
                else if (kept > 0) parts.Add(Strings.Format("insp.keepsSome", BuildPanel.GoodsNameInLine(group)));
            }
            foreach (DefOption d in allowed)
            {
                if (!grouped.Contains(d.DefName)) parts.Add(d.Label);
            }
            return string.Join(", ", parts);
        }

        /// <summary>The designations on the cell or on anything standing on it, each with whose it is: one line,
        /// "Mine (yours), Hunt (settlement's)". Nothing when there are none.</summary>
        public static void DescribeMarks(DesignationsView marks, MapViewSnapshot s, int x, int z, List<InspectorLine> into)
        {
            if (!marks.HasMap || marks.Designations.Count == 0) return;
            List<string> parts = null;
            foreach (DesignationView d in marks.Designations)
            {
                if (!MarkIsOn(d, s, x, z)) continue;
                parts ??= new List<string>(2);
                parts.Add(Strings.Format(d.ByPlayer ? "insp.markYours" : "insp.markTowns", BuildPanel.MarkLabel(d.DefName)));
            }
            if (parts != null) into.Add(new InspectorLine("Marked", string.Join(", ", parts), nameof(DesignationsView.Designations)));
        }

        /// <summary>True when <paramref name="d"/> is on cell (<paramref name="x"/>, <paramref name="z"/>): a cell
        /// mark there, or a thing mark on a pawn now standing there or on a thing whose footprint covers it.</summary>
        public static bool MarkIsOn(DesignationView d, MapViewSnapshot s, int x, int z)
        {
            if (!d.TargetsThing) return d.Cell.x == x && d.Cell.z == z;
            foreach (PawnView p in s.Pawns)
            {
                if (p.ThingId == d.ThingId) return p.Position.x == x && p.Position.z == z;
            }
            foreach (ThingView t in s.AllThings())
            {
                if (t.ThingId != d.ThingId) continue;
                return x >= t.OccupiedMin.x && x < t.OccupiedMin.x + t.OccupiedSize.x
                    && z >= t.OccupiedMin.z && z < t.OccupiedMin.z + t.OccupiedSize.z;
            }
            return d.Cell.x == x && d.Cell.z == z;
        }

        private static bool ZoneHolds(ZoneView zone, int x, int z)
        {
            IReadOnlyList<IntVec3> cells = zone.Cells;
            for (int i = 0; i < cells.Count; i++)
            {
                if (cells[i].x == x && cells[i].z == z) return true;
            }
            return false;
        }

        private static bool InArea(AreaMask area, int x, int z) =>
            x >= 0 && z >= 0 && x < area.SizeX && z < area.SizeZ && area.Contains(x, z);

        /// <summary>A citizen's gear (<see cref="GodViewSnapshot.Citizen"/>, read for the one person on the selected
        /// cell, never looped over the roster); null for anyone who is not a citizen of <paramref name="roster"/>.</summary>
        public static IReadOnlyList<GearView> GearOf(SettlementRoster roster, int thingId)
        {
            if (roster == null) return null;
            foreach (CitizenLine c in roster.Citizens)
            {
                if (c.ThingId == thingId) return GodViewSnapshot.Citizen(thingId)?.Gear;
            }
            return null;
        }

        /// <summary>A citizen's gear as the inspector's two running lines, "Holding" and "Wearing", each piece with its
        /// era and, when it is not whole, its condition (<see cref="GearText.Compact"/>); one line when they have none.</summary>
        public static void DescribeGear(IReadOnlyList<GearView> gear, List<InspectorLine> into)
        {
            string held = GearText.HeldLine(gear);
            string worn = GearText.WornLine(gear);
            if (held != null) into.Add(new InspectorLine("Holding", held, nameof(CitizenView.Gear)));
            if (worn != null) into.Add(new InspectorLine("Wearing", worn, nameof(CitizenView.Gear)));
            if (held == null && worn == null) into.Add(new InspectorLine(null, GearText.Nothing, nameof(CitizenView.Gear)));
        }

        /// <summary>One pawn on the cell. With <paramref name="gear"/> (a citizen's, from <see cref="CitizenView.Gear"/>)
        /// what they hold and wear is the core's own words with era and wear; without it, the map view's defNames.</summary>
        public static void DescribePawn(PawnView p, List<InspectorLine> into, IReadOnlyList<GearView> gear = null)
        {
            into.Add(new InspectorLine(null, p.Label, nameof(PawnView.Label), heading: true));
            into.Add(new InspectorLine("Race", DefLabels.LabelOf(p.DefName), nameof(PawnView.DefName)));
            AddIfAny(into, "Kind", DefLabels.LabelOf(p.KindDefName), nameof(PawnView.KindDefName));
            into.Add(new InspectorLine("Gender", Strings.Get("insp.gender." + p.Gender), nameof(PawnView.Gender)));
            AddIfAny(into, "Life stage", DefLabels.LabelOf(p.LifeStageDefName), nameof(PawnView.LifeStageDefName)); // not player text: a line's handle (insp.label.*)
            AddIfAny(into, "Faction", DefLabels.LabelOf(p.FactionDefName), nameof(PawnView.FactionDefName));
            into.Add(new InspectorLine("Health", Percent(p.HealthFraction), nameof(PawnView.HealthFraction)));
            if (p.Dead) into.Add(new InspectorLine(null, Strings.Get("insp.dead"), nameof(PawnView.Dead)));
            if (p.Downed) into.Add(new InspectorLine(null, Strings.Get("insp.downed"), nameof(PawnView.Downed)));
            if (p.Asleep) into.Add(new InspectorLine(null, Strings.Get("insp.asleep"), nameof(PawnView.Asleep)));
            if (p.Moving)
            {
                into.Add(new InspectorLine("Walking to", // not player text: a line's handle (insp.label.*)
                    p.Destination.x.ToString(CultureInfo.InvariantCulture) + ", " + p.Destination.z.ToString(CultureInfo.InvariantCulture),
                    nameof(PawnView.Destination)));
            }
            AddIfAny(into, "State of mind", DefLabels.LabelOf(p.MentalStateDefName), nameof(PawnView.MentalStateDefName)); // not player text: a line's handle (insp.label.*)
            if (gear != null)
            {
                DescribeGear(gear, into);
                return;
            }
            AddIfAny(into, "Holding", DefLabels.LabelOf(p.PrimaryEquipmentDefName), nameof(PawnView.PrimaryEquipmentDefName));
            if (p.ApparelDefNames != null && p.ApparelDefNames.Count > 0)
            {
                var worn = new List<string>(p.ApparelDefNames.Count);
                foreach (string a in p.ApparelDefNames) worn.Add(DefLabels.LabelOf(a));
                into.Add(new InspectorLine("Wearing", string.Join(", ", worn), nameof(PawnView.ApparelDefNames)));
            }
        }

        /// <summary>The label of a building site's stage line: "Planned" or "Under construction, 40%".</summary>
        public const string StageLabel = "Stage";

        /// <summary>The label of a building site's line saying what is happening to it or holding it up, in the core's words.</summary>
        public const string NowLabel = "Now";

        /// <summary>The label of a blueprint's stuff line: what the planned thing will be made of.</summary>
        public const string BlueprintStuffLabel = "Material";

        /// <summary>One thing on the cell: its name as a heading (left out with <paramref name="heading"/> false, when it
        /// is described as a building above), natural rock said as such, then what it is made of, its stack, condition,
        /// growth, build progress, switch and fuel.</summary>
        public static void DescribeThing(in ThingView t, List<InspectorLine> into, bool heading = true)
        {
            if (heading) into.Add(new InspectorLine(null, DefLabels.LabelOf(t.DefName), nameof(ThingView.DefName), heading: true));
            if (t.IsNaturalRock) into.Add(new InspectorLine(null, Strings.Get("insp.naturalRock"), nameof(ThingView.IsNaturalRock)));
            // A blueprint carries the stuff the player chose for it (core backlog 11): say it as a plan.
            AddIfAny(into, t.Category == ThingCategory.Blueprint ? BlueprintStuffLabel : "Made of", DefLabels.LabelOf(t.StuffDefName), // not player text: a line's handle (insp.label.*)
                nameof(ThingView.StuffDefName));
            if (t.StackCount > 1)
            {
                into.Add(new InspectorLine("Stack", t.StackCount.ToString(CultureInfo.InvariantCulture), nameof(ThingView.StackCount)));
            }
            if (t.HealthFraction < 1f) into.Add(new InspectorLine("Condition", Percent(t.HealthFraction), nameof(ThingView.HealthFraction)));
            if (t.IsPlant) into.Add(new InspectorLine("Growth", Percent(t.PlantGrowth), nameof(ThingView.PlantGrowth)));
            // A site reads in the builder's words: planned, then under construction with its share done, then (in the
            // core's own sentence) what it is waiting on, the answer to "I placed it and nothing is happening".
            if (t.Category == ThingCategory.Blueprint) into.Add(new InspectorLine(StageLabel, Strings.Get("insp.planned"), nameof(ThingView.Category)));
            else if (t.Category == ThingCategory.Frame)
            {
                into.Add(new InspectorLine(StageLabel, Strings.Format("insp.underConstructionAt", Percent(t.BuildProgress)), nameof(ThingView.BuildProgress)));
            }
            else if (t.BuildProgress < 1f) into.Add(new InspectorLine("Built", Percent(t.BuildProgress), nameof(ThingView.BuildProgress)));
            if (t.Category == ThingCategory.Blueprint || t.Category == ThingCategory.Frame)
            {
                ConstructionHoldView hold = MapViewSnapshot.WhyNotBuilt(t.ThingId);
                if (hold.Found && !string.IsNullOrEmpty(hold.Text)) into.Add(new InspectorLine(NowLabel, hold.Text, nameof(ConstructionHoldView)));
            }
            // A campfire or a cooler: is it running, and will it keep running? The switch as it stands (a pawn has
            // to walk over to flip it), and the fuel against a full load; a cold hearth reads "out".
            if (t.SwitchedOn != null) into.Add(new InspectorLine("Switched", Strings.Get(t.SwitchedOn.Value ? "insp.on" : "insp.off"), nameof(ThingView.SwitchedOn)));
            if (t.BurnsFuel) into.Add(new InspectorLine("Fuel", t.FuelFraction <= 0f ? Strings.Get("insp.fuelOut") : Percent(t.FuelFraction), nameof(ThingView.FuelFraction)));
        }

        private static void AddIfAny(List<InspectorLine> into, string label, string value, string source)
        {
            if (!string.IsNullOrEmpty(value)) into.Add(new InspectorLine(label, value, source));
        }

        private static string Percent(float fraction) =>
            Mathf.RoundToInt(Mathf.Clamp01(fraction) * 100f).ToString(CultureInfo.InvariantCulture) + "%";
    }
}
