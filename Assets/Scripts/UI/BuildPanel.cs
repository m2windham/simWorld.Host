using System.Collections.Generic;
using SimWorld.Map;
using SimWorld.Map.View;
using UnityEngine;
using UnityEngine.UI;

namespace SimWorldHost.UI
{
    /// <summary>What a click on the map does while the build panel is in charge of it.</summary>
    public enum BuildMode
    {
        /// <summary>Clicks select a cell for the inspector, as without the panel.</summary>
        None,

        /// <summary>Each left click is one <see cref="MapCommands.PlaceBlueprint"/>.</summary>
        Place,

        /// <summary>Two left clicks, two corners, one <see cref="MapCommands.MarkStockpile"/>.</summary>
        Stockpile,

        /// <summary>Two left clicks, two corners, one <see cref="MapCommands.MarkGrowingZone"/>.</summary>
        GrowingZone,
    }

    /// <summary>
    /// "Build this here", "store things here", "farm this": the settlement-scale orders, in the settlement
    /// register, bottom right, two to a row. Every one goes through <see cref="MapCommands"/> and nothing else, and every
    /// result's <see cref="MapCommandResult.Reason"/> is shown verbatim, success or refusal.
    ///
    /// <para/><b>Why the list is fixed, and why it is not filtered.</b> The seam carries no list of what can
    /// be built: <see cref="MapViewSnapshot"/> and <c>GodViewSnapshot</c> name no buildable or researched defs,
    /// and the host may not walk the <c>DefDatabase</c> itself. So the list is the first era's own content,
    /// the defs <c>SettlementConstructionInitiative</c> plans (Bed, the Wall it falls back to, the three stone
    /// walls <c>StoneWallMaterials</c> chooses between, StorageHut) plus Door, each with a <c>Blueprint_</c>
    /// authored in content. Nothing is hidden or greyed client-side: whatever the core refuses, it refuses
    /// in its own words when the player clicks. <c>PlaceBlueprint</c> does not check research, so nothing here
    /// is refused for that; it refuses an unknown def, no open map, a cell off the map, a footprint cell
    /// whose terrain lacks the affordance or that already holds a plan or a building, and a def with no
    /// blueprint authored.
    ///
    /// <para/><b>Placement mode.</b> Choosing an entry publishes <see cref="UiSelection.Pending"/> (cell under
    /// the mouse, rotation, defName) for the renderer lane's ghost. R turns it (<see cref="Rot4"/> 0..3).
    /// Left click places; the player stays in placement mode after a success and after a refusal, so a
    /// refused cell is followed by another try rather than by re-opening the panel. Right click, Escape or
    /// choosing the same entry again leaves. Input arrives from <see cref="UiShell"/>, which owns the keys
    /// and the map clicks.
    ///
    /// <para/><b>Zones.</b> One click marks a corner, the second calls the command once with every cell of the
    /// rectangle between them. The crop list is the content's cultivated plants; the core refuses a crop it
    /// cannot grow, never one that merely grows slowly.
    ///
    /// <para/>No footprint size is shown: the views carry a size only for a Thing already on the map
    /// (<see cref="ThingView.OccupiedSize"/>), and writing one here would be a second copy of content.
    /// </summary>
    public sealed class BuildPanel : MonoBehaviour
    {
        public const float Width = 320f;

        private const float ButtonHeight = 26f;

        /// <summary>Two entries to a row, so the panel is half as tall and the edicts above it get the
        /// difference. The width is what the longest label ("Field: Plant Potato") needs at the small size.</summary>
        private const float ButtonWidth = (Width - 2f * UiStyle.TrimWidth - UiStyle.Padding - UiStyle.Spacing) * 0.5f;

        /// <summary>The first era's buildable defNames, from the core's own content. See the class doc.</summary>
        public static readonly string[] Buildables =
        {
            "Bed", "Wall", "WallGranite", "WallLimestone", "WallSandstone", "Door", "StorageHut",
        };

        /// <summary>The cultivated plants in content (<c>Plants_Cultivated.xml</c>).</summary>
        public static readonly string[] Crops = { "Plant_Potato", "Plant_Rice" };

        private readonly List<Entry> _entries = new List<Entry>();

        private Text _mode;
        private Text _feedback;

        private BuildMode _current;
        private string _defName;
        private int _rot;
        private Vector3Int _hover;
        private Vector3Int? _corner;

        public BuildMode Mode => _current;

        /// <summary>The defName being placed, or the crop being zoned; null otherwise.</summary>
        public string DefName => _defName;

        public int Rotation => _rot;

        /// <summary>The first corner of a zone in progress, or null.</summary>
        public Vector3Int? Corner => _corner;

        /// <summary>True whenever map clicks belong to this panel rather than to the inspector.</summary>
        public bool Active => _current != BuildMode.None;

        public string ShownMode => _mode != null && _mode.gameObject.activeSelf ? _mode.text : null;

        /// <summary>The last command's reason as shown, or null when none is.</summary>
        public string ShownFeedback => _feedback != null && _feedback.gameObject.activeSelf ? _feedback.text : null;

        /// <summary>The label on screen for a defName: underscores become spaces, nothing else.</summary>
        public static string LabelFor(string defName) => defName.Replace('_', ' ');

        /// <summary>Builds the panel inside this GameObject's rect. Idempotent.</summary>
        public void Build()
        {
            if (_feedback != null) return;

            RectTransform inner = UiStyle.DecoratePanel(gameObject, UiStyle.PanelFill, fitContent: true);
            UiStyle.AddVerticalStack(inner.gameObject, 0f, 0f);

            Header(inner, "Build");
            RectTransform list = UiStyle.CreateRect("Buildables", inner);
            AddTwoPerRow(list.gameObject);
            foreach (string defName in Buildables)
            {
                string captured = defName;
                AddEntry(list, LabelFor(defName), BuildMode.Place, defName, Lever.PlaceBlueprint, () => Toggle(BuildMode.Place, captured));
            }

            Header(inner, "Zones");
            RectTransform zones = UiStyle.CreateRect("Zones", inner);
            AddTwoPerRow(zones.gameObject);
            AddEntry(zones, "Stockpile", BuildMode.Stockpile, null, Lever.MarkStockpile, () => Toggle(BuildMode.Stockpile, null));
            foreach (string crop in Crops)
            {
                string captured = crop;
                AddEntry(zones, "Field: " + LabelFor(crop), BuildMode.GrowingZone, crop, Lever.MarkGrowingZone,
                    () => Toggle(BuildMode.GrowingZone, captured));
            }

            RectTransform foot = UiStyle.CreateRect("Status", inner);
            UiStyle.AddVerticalStack(foot.gameObject, UiStyle.Padding, 2f);
            _mode = UiStyle.CreateText("Mode", foot, UiStyle.SmallSize, UiStyle.Ink, FontStyle.Bold);
            _feedback = UiStyle.CreateText("Feedback", foot, UiStyle.SmallSize, UiStyle.Ink, FontStyle.Italic);
            Render();
        }

        /// <summary>Enters placement for <paramref name="defName"/>, facing North, at the selected cell until
        /// the mouse moves.</summary>
        public void BeginPlacement(string defName) => Begin(BuildMode.Place, defName);

        public void BeginStockpile() => Begin(BuildMode.Stockpile, null);

        public void BeginGrowingZone(string cropDefName) => Begin(BuildMode.GrowingZone, cropDefName);

        /// <summary>Leaves whatever mode is on. Clears <see cref="UiSelection.Pending"/>; keeps the last
        /// reason on screen, since it is still true.</summary>
        public void EndMode()
        {
            _current = BuildMode.None;
            _defName = null;
            _rot = 0;
            _corner = null;
            UiSelection.Pending = null;
            Render();
        }

        /// <summary>R: the next of the four facings.</summary>
        public void Rotate()
        {
            if (_current != BuildMode.Place) return;
            _rot = (_rot + 1) % 4;
            Publish();
            Render();
        }

        /// <summary>The cell under the mouse, every frame the shell has one. Cheap when nothing changed.</summary>
        public void Hover(Vector3Int cell)
        {
            if (cell == _hover) return;
            _hover = cell;
            if (_current == BuildMode.Place) Publish();
        }

        /// <summary>A left click on <paramref name="cell"/>. Returns the core's result, or null for a zone's
        /// first corner (nothing has been asked of the core yet) and when no mode is on.</summary>
        public MapCommandResult ClickCell(Vector3Int cell)
        {
            Hover(cell);
            switch (_current)
            {
                case BuildMode.Place:
                    return Show(MapCommands.PlaceBlueprint(_defName, ToCore(cell), new Rot4(_rot)));

                case BuildMode.Stockpile:
                case BuildMode.GrowingZone:
                    if (!_corner.HasValue)
                    {
                        _corner = cell;
                        Render();
                        return null;
                    }
                    List<IntVec3> cells = CellsBetween(_corner.Value, cell);
                    _corner = null;
                    MapCommandResult result = _current == BuildMode.Stockpile
                        ? MapCommands.MarkStockpile(cells)
                        : MapCommands.MarkGrowingZone(_defName, cells);
                    return Show(result);

                default:
                    return null;
            }
        }

        /// <summary>Every cell from one corner to the other, both inclusive, in either order.</summary>
        public static List<IntVec3> CellsBetween(Vector3Int a, Vector3Int b)
        {
            int minX = Mathf.Min(a.x, b.x), maxX = Mathf.Max(a.x, b.x);
            int minZ = Mathf.Min(a.z, b.z), maxZ = Mathf.Max(a.z, b.z);
            var cells = new List<IntVec3>((maxX - minX + 1) * (maxZ - minZ + 1));
            for (int z = minZ; z <= maxZ; z++)
            {
                for (int x = minX; x <= maxX; x++) cells.Add(new IntVec3(x, 0, z));
            }
            return cells;
        }

        /// <summary>Shows <paramref name="result"/>'s reason as the core wrote it, and returns it.</summary>
        public MapCommandResult Show(MapCommandResult result)
        {
            _feedback.gameObject.SetActive(true);
            _feedback.text = result.Reason;
            _feedback.color = result.Changed ? UiStyle.Ink : UiStyle.RefusalInk;
            Render();
            return result;
        }

        private static IntVec3 ToCore(Vector3Int cell) => new IntVec3(cell.x, 0, cell.z);

        private void Toggle(BuildMode mode, string defName)
        {
            if (_current == mode && _defName == defName) EndMode();
            else Begin(mode, defName);
        }

        private void Begin(BuildMode mode, string defName)
        {
            _current = mode;
            _defName = defName;
            _rot = 0;
            _corner = null;
            if (UiSelection.SelectedCell.HasValue) _hover = UiSelection.SelectedCell.Value;
            if (mode == BuildMode.Place) Publish();
            else UiSelection.Pending = null;
            Render();
        }

        private void Publish() => UiSelection.Pending = (_hover, _rot, _defName);

        private void Render()
        {
            if (_mode == null) return;

            foreach (Entry e in _entries)
            {
                bool on = e.Mode == _current && e.DefName == _defName;
                e.Fill.color = on ? UiStyle.Plank : UiStyle.Thatch;
                e.Label.color = on ? UiStyle.Plaster : UiStyle.TimberDark;
            }

            _mode.gameObject.SetActive(true);
            switch (_current)
            {
                case BuildMode.Place:
                    _mode.text = "Placing " + LabelFor(_defName) + ", facing " + new Rot4(_rot)
                        + ". R turns; right click or Esc stops.";
                    break;
                case BuildMode.Stockpile:
                case BuildMode.GrowingZone:
                    string what = _current == BuildMode.Stockpile ? "Stockpile" : "Field of " + LabelFor(_defName);
                    _mode.text = _corner.HasValue
                        ? what + ": first corner " + _corner.Value.x + ", " + _corner.Value.z + ". Click the opposite corner."
                        : what + ": click one corner, then the opposite one. Right click or Esc stops.";
                    break;
                default:
                    _mode.text = "Choose something to build or a zone to mark.";
                    break;
            }
        }

        private static void Header(RectTransform parent, string title)
        {
            RectTransform header = UiStyle.CreateRect(title + "Header", parent);
            UiStyle.AddFill(header.gameObject, UiStyle.Trim);
            UiStyle.AddHorizontalRun(header.gameObject, UiStyle.Padding, 0f);
            UiStyle.Size(header.gameObject, -1f, 26f);
            UiStyle.CreateText("Title", header, UiStyle.TitleSize, UiStyle.HeaderInk, FontStyle.Bold).text = title;
        }

        /// <summary>Lays a list's entries out two to a row, in the order added, reading left to right.</summary>
        private static void AddTwoPerRow(GameObject go)
        {
            var grid = go.AddComponent<GridLayoutGroup>();
            int pad = Mathf.RoundToInt(UiStyle.Padding * 0.5f);
            grid.padding = new RectOffset(pad, pad, pad, pad);
            grid.spacing = new Vector2(UiStyle.Spacing, UiStyle.Spacing);
            grid.cellSize = new Vector2(ButtonWidth, ButtonHeight);
            grid.startCorner = GridLayoutGroup.Corner.UpperLeft;
            grid.startAxis = GridLayoutGroup.Axis.Horizontal;
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 2;
        }

        private void AddEntry(RectTransform parent, string text, BuildMode mode, string defName, Lever lever,
            UnityEngine.Events.UnityAction action)
        {
            Button button = UiStyle.CreateButton(text, parent, UiStyle.Thatch, UiStyle.TimberDark, out Text label);
            label.text = text;
            label.fontSize = UiStyle.SmallSize;
            UiLever.Tag(button, lever);
            button.onClick.AddListener(action);
            _entries.Add(new Entry(mode, defName, (Image)button.targetGraphic, label));
        }

        private readonly struct Entry
        {
            public Entry(BuildMode mode, string defName, Image fill, Text label)
            {
                Mode = mode;
                DefName = defName;
                Fill = fill;
                Label = label;
            }

            public BuildMode Mode { get; }
            public string DefName { get; }
            public Image Fill { get; }
            public Text Label { get; }
        }
    }
}
