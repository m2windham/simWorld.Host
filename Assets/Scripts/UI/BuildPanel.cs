using System.Collections.Generic;
using SimWorld.Health;
using SimWorld.Map;
using SimWorld.Map.View;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace SimWorldHost.UI
{
    /// <summary>What a click on the map does while the build panel is in charge of it.</summary>
    public enum BuildMode
    {
        /// <summary>Clicks select a cell for the inspector, as without the panel.</summary>
        None,

        /// <summary>Each left click is one <see cref="MapCommands.PlaceBlueprint"/>.</summary>
        Place,

        /// <summary>A drag (or two clicks), two corners, one <see cref="MapCommands.MarkStockpile"/>.</summary>
        Stockpile,

        /// <summary>A drag (or two clicks), two corners, one <see cref="MapCommands.MarkGrowingZone"/>.</summary>
        GrowingZone,

        /// <summary>A drag (or two clicks), two corners, one <see cref="MapCommands.UnmarkZone"/>.</summary>
        UnmarkZone,

        /// <summary>Each left click is one <see cref="MapCommands.SetStockpileFilter"/> on the stockpile under
        /// it, with the chosen goods group.</summary>
        StockpileGoods,

        /// <summary>A drag (or two clicks), two corners, one <see cref="MapCommands.SetHomeArea"/>; the entry chooses
        /// whether the cells are added or removed.</summary>
        HomeArea,

        /// <summary>A drag (or two clicks), two corners, one <see cref="MapCommands.SetSnowClearArea"/>; the entry
        /// chooses whether the cells are added or removed.</summary>
        SnowClearArea,

        /// <summary>A drag (or two clicks), two corners, one <see cref="MapCommands.Designate(string, IReadOnlyList{IntVec3})"/>
        /// of the entry's designation.</summary>
        Designate,

        /// <summary>A drag (or two clicks), two corners, one <see cref="MapCommands.RemoveDesignations(string, IReadOnlyList{IntVec3})"/>
        /// of every kind of mark.</summary>
        Undesignate,
    }

    /// <summary>Which of the panel's lists is on screen. Layout only: the simulation never sees it.</summary>
    public enum BuildSection
    {
        /// <summary>Blueprints.</summary>
        Build,

        /// <summary>Stockpiles, fields, unmarking, and what a stockpile keeps.</summary>
        Zones,

        /// <summary>Standing rules over ground: the home area and the snow-clear area.</summary>
        Areas,

        /// <summary>Standing rules: the settlement's medical care and its own initiative for designated work.</summary>
        Care,

        /// <summary>Marks for work: mine, cut, harvest, hunt, tame, slaughter, deconstruct, haul; and cancelling
        /// them.</summary>
        Mark,
    }

    /// <summary>
    /// "Build this here", "store things here", "farm this": the settlement-scale orders, in the settlement
    /// register, bottom right, two to a row. Every one goes through <see cref="MapCommands"/> and nothing else, and every
    /// result's <see cref="MapCommandResult.Reason"/> is shown verbatim, success or refusal.
    ///
    /// <para/><b>The list is the core's catalogue.</b> What may be built is <see cref="MapViewSnapshot.CaptureBuildables()"/>,
    /// read when the Build tab is shown, every <see cref="CatalogueSeconds"/> while it stays shown (research and an
    /// era turn change it; what is held changes all the time), and when the map changes. Each
    /// <see cref="BuildableOption"/> is one button: placeable ones in the settlement's colours, ones still to be
    /// researched greyed (<see cref="BuildableOption.CanPlace"/> false). Choosing a greyed one places nothing: it
    /// shows <see cref="BuildableOption.Reason"/> verbatim and the research it needs, the same sentence
    /// <see cref="MapCommands.PlaceBlueprint"/> would refuse with. The options go under the core's own headings
    /// (<see cref="BuildableOption.CategoryDefName"/>, ordered by <see cref="BuildableOption.CategoryOrder"/>), keeping the
    /// core's order within each; the words on screen are the host's (<see cref="HeadingOf"/>).
    /// The list scrolls in a view no taller than <see cref="ListMaxHeight"/>, so the edicts keep their room.
    ///
    /// <para/><b>Cost and stuff.</b> The option chosen shows its cost against what the town holds
    /// (<see cref="CostText"/>: <see cref="BuildableOption.Cost"/>, plus <see cref="BuildableOption.StuffCount"/> of the
    /// chosen stuff) and, when it is made of stuff, one button per <see cref="BuildableOption.Stuffs"/>, starting at
    /// <see cref="BuildableOption.DefaultStuffDefName"/>. The stuff chosen goes to <see cref="MapCommands.PlaceBlueprint"/>.
    /// A stuff the town holds too little of is drawn muted but still chosen: building with what is not there yet is
    /// the player's call, and the builders wait for it.
    ///
    /// <para/><b>Placement mode.</b> Choosing an entry publishes <see cref="UiSelection.Pending"/> (cell under
    /// the mouse, rotation, defName) for the renderer lane's ghost. R turns it (<see cref="Rot4"/> 0..3).
    /// Left click places; the player stays in placement mode after a success and after a refusal, so a
    /// refused cell is followed by another try rather than by re-opening the panel. Right click, Escape or
    /// choosing the same entry again leaves. Input arrives from <see cref="UiShell"/>, which owns the keys
    /// and the map clicks.
    ///
    /// <para/><b>Zones.</b> Press on one corner, drag, let go on the other: the command is called once, on the
    /// release, with every cell of the rectangle between them (<see cref="RectDrag"/>). A click without a drag
    /// still marks a first corner and the next click finishes the rectangle, as before. Either way the
    /// rectangle under way is published in <see cref="UiSelection.PendingRect"/> for <see cref="RectPreview"/>
    /// and its size is named on the mode line. A rectangle that runs past the map's edge stops at the edge,
    /// whether it was dragged or clicked, so the same rectangle gives the same zone either way, and the preview
    /// and the size on the mode line stop there too while it is drawn; a rectangle
    /// with no cell on the map still goes to the core to be refused in its words. Right click or Escape drops a rectangle in progress and stays in the mode; with none in
    /// progress they leave it. Every two-corner mode below (unmark, areas, marks) draws the same way.
    /// The crop list is the content's cultivated plants; the core refuses a crop it
    /// cannot grow, never one that merely grows slowly.
    ///
    /// <para/><b>Unmark and goods.</b> "Unmark zone" takes two corners like a zone and removes every cell
    /// between them from whatever zone holds it, stockpile or field. A goods entry ("Food") is a mode too:
    /// each click adds that group to the stockpile under the cursor, or takes it out when all of it is kept (<see cref="ToggledGoods"/>)
    /// (<see cref="MapCommands.SetStockpileFilter"/>), and a click off any stockpile is refused in the core's
    /// words. The groups are fixed lists from content (<see cref="GoodsGroups"/>), as the buildables are, and a
    /// test holds them to <see cref="LeverCatalogue.StorableThings"/>. With no mode on, the Zones tab counts the
    /// settlement's stockpiles and fields from <see cref="SettlementLevers.Zones"/>; what one stockpile keeps is
    /// on the <see cref="CellInspector"/> for any of its cells.
    ///
    /// <para/><b>Areas.</b> Under Areas, "Home: add" and "Home: remove" paint the home area by two corners
    /// (<see cref="MapCommands.SetHomeArea"/>): cleaning follows it, and once any cell is painted the
    /// settlement places what it builds for itself inside it and nowhere else. "Snow: clear" and "Snow: leave"
    /// paint the snow-clear area (<see cref="MapCommands.SetSnowClearArea"/>), which cleaners shovel. The core
    /// refuses neither for being unwise. With no mode on, the Areas tab says how many cells each area holds
    /// (<see cref="AreaMask.TrueCount"/>); the inspector says which areas a picked cell is in.
    ///
    /// <para/><b>Medical care.</b> Under Care, one button per <see cref="MedicalCareCategory"/>: how the
    /// settlement tends its wounded from now on (<see cref="MapCommands.SetMedicalCare"/>, read by tending and
    /// by the choice of medicine). The core keeps one setting for the whole settlement, not one per person.
    /// The setting in force (<see cref="SettlementLevers.MedicalCare"/>) is the button shown as on.
    ///
    /// <para/><b>Reads.</b> Counts and the care in force come from <see cref="LeverReads"/>, read again after
    /// every command and whenever the panel redraws. Every name on a button is the content's own label
    /// (<see cref="DefLabels.LabelOf"/>).
    ///
    /// <para/><b>One list at a time.</b> Tabs along the top show Build, Zones, Areas or Care, so the panel stays short and
    /// the edicts above it keep their room. Choosing a tab only changes what is drawn; it leaves any mode in
    /// progress unless that mode belongs to the other list.
    ///
    /// <para/>A footprint bigger than one cell is shown beside the chosen option's name, from
    /// <see cref="BuildableOption.Size"/>.
    /// </summary>
    public sealed class BuildPanel : MonoBehaviour
    {
        public const float Width = 320f;

        private const float ButtonHeight = 26f;

        /// <summary>Two entries to a row, so the panel is half as tall and the edicts above it get the
        /// difference. The width is what the longest label ("Field: Plant Potato") needs at the small size.</summary>
        private const float ButtonWidth = (Width - 2f * UiStyle.TrimWidth - UiStyle.Padding - UiStyle.Spacing) * 0.5f;

        /// <summary>Option buttons are shorter than the other lists' entries, so more of the catalogue is in view.</summary>
        private const float OptionHeight = 24f;

        /// <summary>The most the option list stands before it scrolls: about five rows and a header.</summary>
        public const float ListMaxHeight = 150f;

        /// <summary>How often the catalogue is read again while the Build list is on screen.</summary>
        public const float CatalogueSeconds = 5f;

        /// <summary>The core's build headings the host has its own words for (<c>build.heading.&lt;defName&gt;</c>), by
        /// <see cref="BuildableOption.CategoryDefName"/>. A heading not named here shows the core's own
        /// <see cref="BuildableOption.CategoryLabel"/>.</summary>
        public static readonly HashSet<string> HeadingWords = new HashSet<string>
        {
            "Structure", "Furniture", "Storage", "Production", "Temperature", "Power", "Art", "Misc",
        };

        /// <summary>The heading an option is drawn under: the host's words for its core heading, else the core's label
        /// with a capital.</summary>
        public static string HeadingOf(BuildableOption o)
        {
            if (HeadingWords.Contains(o.CategoryDefName)) return Strings.Get("build.heading." + o.CategoryDefName);
            string label = o.CategoryLabel;
            return string.IsNullOrEmpty(label) ? o.CategoryDefName : char.ToUpperInvariant(label[0]) + label.Substring(1);
        }

        /// <summary>The chosen option's name line: its label, its footprint when bigger than one cell, and its era.</summary>
        public static string TitleText(BuildableOption o)
        {
            string text = o.Size.x * o.Size.z > 1 ? Strings.Format("build.titleSized", o.Label, o.Size.x, o.Size.z) : o.Label;
            return string.IsNullOrEmpty(o.EraLabel) ? text : Strings.Format("build.titleEra", text, o.EraLabel);
        }

        /// <summary>One material against what the town holds: "Wood 25 (have 377)", or "Granite blocks 5 (only 3)"
        /// when it is short.</summary>
        public static string MaterialText(string label, int count, int held)
        {
            return Strings.Format(held >= count ? "build.materialHave" : "build.materialShort", label, count, held);
        }

        /// <summary>What <paramref name="o"/> costs built of <paramref name="stuffDefName"/>: its fixed materials and
        /// <see cref="BuildableOption.StuffCount"/> of the stuff, each against what is held. "Cost: free" when it
        /// takes none.</summary>
        public static string CostText(BuildableOption o, string stuffDefName)
        {
            var parts = new List<string>();
            foreach (MaterialCost m in o.Cost) parts.Add(MaterialText(m.Label, m.Count, m.Held));
            if (o.StuffCount > 0)
            {
                foreach (MaterialCost s in o.Stuffs)
                {
                    if (s.DefName == stuffDefName) parts.Add(MaterialText(s.Label, o.StuffCount, s.Held));
                }
            }
            return Strings.Format("build.cost", parts.Count > 0 ? string.Join(", ", parts) : Strings.Get("build.free"));
        }

        /// <summary>True when the town holds less than <paramref name="o"/> takes of anything, with
        /// <paramref name="stuffDefName"/> as its stuff.</summary>
        public static bool Short(BuildableOption o, string stuffDefName)
        {
            foreach (MaterialCost m in o.Cost) if (m.Held < m.Count) return true;
            foreach (MaterialCost s in o.Stuffs) if (s.DefName == stuffDefName && s.Held < o.StuffCount) return true;
            return false;
        }

        /// <summary>The research a greyed option waits on, "Needs research: Granaries", or null when none.</summary>
        public static string NeedsText(BuildableOption o) =>
            o.ResearchNeeded.Count > 0 ? Strings.Format("build.needsResearch", string.Join(", ", o.ResearchNeeded)) : null;

        /// <summary>The stuff an option starts with: the core's default when it is on offer, else the first on
        /// offer, else null for a thing not made of stuff.</summary>
        public static string DefaultStuff(BuildableOption o)
        {
            if (o == null || o.Stuffs.Count == 0) return null;
            foreach (MaterialCost s in o.Stuffs) if (s.DefName == o.DefaultStuffDefName) return s.DefName;
            return o.Stuffs[0].DefName;
        }

        /// <summary>The field crops in content (<c>Plants_Cultivated.xml</c>), as the core lists them
        /// (<see cref="LeverCatalogue.SowableCrops"/>, field crops by label; trees are planted, not fielded). Cotton and
        /// the medicinal herb were missing though the settlement needs cloth and medicine (review of 2026-12-22); a test
        /// holds this list to the core's. Fixed here because the list must exist before a settlement is open, when the
        /// core's list is empty; whether anyone can sow one yet is read live (<see cref="CropTip"/>).</summary>
        public static readonly string[] Crops = { "Plant_Healroot", "Plant_Cotton", "Plant_Potato", "Plant_Rice" };

        /// <summary>A field button's hover: the core's warning when nobody here can sow the crop yet (the field is still
        /// marked; the core plans it and says who could sow it), or null when someone can.</summary>
        public static string CropTip(string cropDefName, IReadOnlyList<SowableCrop> crops)
        {
            if (crops == null) return null;
            foreach (SowableCrop c in crops)
                if (c.DefName == cropDefName) return c.CanSowNow ? null : c.Reason;
            return null;
        }

        /// <summary>Goods a stockpile can be told to keep, by group, from the item defs in content
        /// (<c>ThingDefs_Items</c>, <c>ThingDefs_Weapons</c>, <c>ThingDefs_Apparel</c>). Corpses are in no group:
        /// the core's own default stockpile keeps them out too. <see cref="AllGoods"/> is every group together.</summary>
        public static readonly (string name, string[] defNames)[] GoodsGroups =
        {
            ("Food", new[]
            {
                "RawPotatoes", "RawRice", "RawBerries", "Meat_Generic", "Milk", "EggAnimalUnfertilized",
                "MealSimple", "MealFine", "MealLavish", "Pemmican", "Beer", "Leftovers",
            }),
            ("Materials", new[]
            {
                "WoodLog", "Steel", "Cloth", "Leather_Plain", "WoolAnimal", "BlocksSandstone", "BlocksGranite",
                "BlocksLimestone", "Plasteel", "Silver", "Gold", "Copper", "Tin", "Jade", "Uranium", "Coal", "Flint", "Salt",
                "Bronze", "Iron", "CopperOre", "IronOre",
            }),
            ("Stone chunks", new[] { "ChunkSandstone", "ChunkGranite", "ChunkLimestone" }), // not player text: a group's handle (GoodsName)
            ("Medicine", new[] { "MedicineHerbal", "MedicineIndustrial", "Flake" }),
            ("Gear", new[]
            {
                "MeleeWeapon_Knife", "MeleeWeapon_Club", "MeleeWeapon_Spear", "MeleeWeapon_LongSword", "Bow_Short", "Bow_Recurve", "Bow_Great",
                "Crossbow", "Gun_Musket", "Gun_BoltActionRifle", "Gun_Revolver", "Gun_AssaultRifle",
                "Apparel_Shirt", "Apparel_Pants", "Apparel_TribalRobe", "Apparel_Parka", "Apparel_HideArmor", "Apparel_ChainShirt",
                "Apparel_PlateArmor", "Apparel_FlakVest", "Apparel_SimpleHelmet", "SimpleProstheticLeg",
            }),
        };

        /// <summary>Every designation the player can place (<see cref="MapCommands.Designate(string, IReadOnlyList{IntVec3})"/>),
        /// in RimWorld's designator order. The seam has no catalogue of them; a test holds this list to content's
        /// <c>DesignationDef</c>s.</summary>
        public static readonly string[] Designations =
        {
            "Mine", "CutPlant", "HarvestPlant", "Hunt", "Tame", "Slaughter", "Deconstruct", "HaulUrgently",
        };

        /// <summary>The kinds of designated work a settlement also does on its own initiative
        /// (<see cref="MapCommands.SetSettlementInitiative"/>), in the order <see cref="DesignationsView.Initiatives"/>
        /// reports them.</summary>
        public static readonly string[] Initiatives = { "Mine", "CutPlant", "Hunt", "Tame" };

        /// <summary>The player's name for a designation: content's label, or its defName with the words spaced
        /// out when content gives none.</summary>
        public static string MarkLabel(string designationDefName) => OrdersPanel.JobLabel(designationDefName);

        /// <summary><see cref="MapCommands.SetSettlementInitiative"/>, its reason verbatim.</summary>
        public MapCommandResult SetInitiative(string designationDefName, bool on) =>
            Show(MapCommands.SetSettlementInitiative(designationDefName, on));

        /// <summary>Enters marking for <paramref name="designationDefName"/>, by two corners.</summary>
        public void BeginDesignate(string designationDefName) => Begin(BuildMode.Designate, designationDefName);

        /// <summary>Enters cancelling every kind of mark, by two corners.</summary>
        public void BeginUndesignate() => Begin(BuildMode.Undesignate, null);

        /// <summary>The <see cref="DefName"/> an area entry carries: whether its cells are added or removed.</summary>
        public const string AreaAdd = "add"; // not player text: an entry's handle

        public const string AreaRemove = "remove"; // not player text: an entry's handle

        /// <summary>Every medical care setting, least care first, as the core orders them.</summary>
        public static readonly MedicalCareCategory[] MedicalCareOptions =
            (MedicalCareCategory[])System.Enum.GetValues(typeof(MedicalCareCategory));

        /// <summary>The label for a setting, in plain words: how far the settlement will go in tending its sick.</summary>
        public static string CareLabel(MedicalCareCategory category)
        {
            switch (category)
            {
                case MedicalCareCategory.NoCare:
                case MedicalCareCategory.NoMeds:
                case MedicalCareCategory.HerbalOrWorse:
                case MedicalCareCategory.NormalOrWorse:
                case MedicalCareCategory.Best:
                    return Strings.Get("build.care." + category);
                default: return System.Text.RegularExpressions.Regex.Replace(category.ToString(), "(?<=[a-z])(?=[A-Z])", " ");
            }
        }

        /// <summary><see cref="MapCommands.SetMedicalCare"/>, its reason verbatim. Leaves any mode as it was.</summary>
        public MapCommandResult SetMedicalCare(MedicalCareCategory category) => Show(MapCommands.SetMedicalCare(category));

        /// <summary>The handle of the entry that is every goods group together (shown as <see cref="GoodsName"/>).</summary>
        public const string AllGoods = "All goods"; // not player text: the entry's handle

        /// <summary>A goods group's words on screen, from its handle in <see cref="GoodsGroups"/> or <see cref="AllGoods"/>:
        /// <c>build.goods.&lt;handle without spaces&gt;</c>.</summary>
        public static string GoodsName(string group) => Strings.Get("build.goods." + group.Replace(" ", string.Empty));

        /// <summary>A goods group's name inside a sentence ("some food", "Store: food"): its own table line, since a
        /// language that capitalises nouns (German) must not have it lower-cased in code.</summary>
        public static string GoodsNameInLine(string group) => Strings.Get("build.goodsInLine." + group.Replace(" ", string.Empty));

        /// <summary>The defNames a goods entry sends: one group's, or every group's for <see cref="AllGoods"/>.</summary>
        public static List<string> GoodsFor(string group)
        {
            var defs = new List<string>();
            foreach ((string name, string[] defNames) in GoodsGroups)
            {
                if (group == AllGoods || group == name) defs.AddRange(defNames);
            }
            return defs;
        }

        /// <summary>
        /// What a stockpile keeps after a click on goods entry <paramref name="group"/>, given what it keeps now
        /// (<paramref name="current"/>, defNames). A click used to replace the filter, so "food and wood here" was
        /// impossible short of keeping everything (review of 2026-12-22; stockpiles elsewhere take ticked groups).
        /// Now a group toggles: added when any of it is missing, taken out when all of it is kept. Two exceptions
        /// keep the old reading where a toggle would surprise: <see cref="AllGoods"/> always means everything, and
        /// on a pile that keeps everything a group means "only this", as before. Order follows the groups.
        /// </summary>
        public static List<string> ToggledGoods(IReadOnlyCollection<string> current, string group)
        {
            List<string> all = GoodsFor(AllGoods);
            List<string> picked = GoodsFor(group);
            if (group == AllGoods || current == null) return picked;
            var kept = new HashSet<string>(current);
            bool keepsAll = all.TrueForAll(kept.Contains);
            if (keepsAll) return picked;
            bool keepsGroup = picked.TrueForAll(kept.Contains);
            if (keepsGroup) kept.ExceptWith(picked);
            else kept.UnionWith(picked);
            return all.FindAll(kept.Contains);
        }

        /// <summary>The filter a goods click on <paramref name="cell"/> sends: <see cref="ToggledGoods"/> against
        /// what the stockpile there keeps now (read afresh), or the group alone off any stockpile, for the core to
        /// refuse in its words.</summary>
        private List<string> FilterAfterClick(Vector3Int cell, string group)
        {
            LeverReads.Invalidate();
            SettlementLevers levers = LeverReads.For(MapViewSnapshot.Capture());
            if (levers.HasMap)
            {
                foreach (ZoneView z in levers.Zones)
                {
                    if (z.Kind != ZoneKind.Stockpile) continue;
                    foreach (IntVec3 c in z.Cells)
                    {
                        if (c.x != cell.x || c.z != cell.z) continue;
                        var current = new List<string>(z.Allowed.Count);
                        foreach (DefOption d in z.Allowed) current.Add(d.DefName);
                        return ToggledGoods(current, group);
                    }
                }
            }
            return GoodsFor(group);
        }

        private readonly List<Entry> _entries = new List<Entry>();
        private readonly List<(string crop, Button button)> _cropButtons = new List<(string, Button)>();
        private float _cropTipsAt = float.NegativeInfinity;

        /// <summary>Each field button's hover says, in the core's words, when nobody here can sow its crop yet. Read at
        /// most every few seconds while the Zones tab shows: whether anyone can sow is about the people, who change.</summary>
        private void RefreshCropTips()
        {
            if (Time.unscaledTime < _cropTipsAt) return;
            _cropTipsAt = Time.unscaledTime + 3f;
            IReadOnlyList<SowableCrop> crops = LeverCatalogue.SowableCrops();
            foreach ((string crop, Button button) in _cropButtons)
            {
                if (button == null) continue;
                string tip = CropTip(crop, crops);
                if (tip != null || UiTip.Of(button) != null) UiTip.Set(button, tip);
            }
        }
        private readonly List<(MedicalCareCategory category, Image fill, TextMeshProUGUI label)> _care =
            new List<(MedicalCareCategory, Image, TextMeshProUGUI)>();
        private readonly List<(string def, Image fill, TextMeshProUGUI label)> _initiatives = new List<(string, Image, TextMeshProUGUI)>();
        private readonly List<(BuildSection section, GameObject root, Image fill, TextMeshProUGUI label)> _tabs =
            new List<(BuildSection, GameObject, Image, TextMeshProUGUI)>();
        private BuildSection _section;

        private readonly List<Entry> _options = new List<Entry>();
        private readonly List<(string def, Button button, TextMeshProUGUI label)> _stuffButtons = new List<(string, Button, TextMeshProUGUI)>();
        private readonly List<string> _shownOptions = new List<string>();
        private BuildCatalogue _catalogue;
        private string _catalogueKey;
        private float _nextCatalogue;
        private RectTransform _optionList;
        private LayoutElement _optionView;
        private TextMeshProUGUI _absence;
        private GameObject _detail;
        private TextMeshProUGUI _detailTitle;
        private TextMeshProUGUI _detailCost;
        private TextMeshProUGUI _detailNeeds;
        private RectTransform _stuffGrid;
        private string _chosen;
        private string _stuff;

        private TextMeshProUGUI _mode;
        private TextMeshProUGUI _feedback;
        private TextMeshProUGUI _whyNot;

        private BuildMode _current;
        private string _defName;
        private int _rot;
        private Vector3Int _hover;
        private readonly RectDrag _drag = new RectDrag();

        // The open map's size, read on each press of a two-corner mode (never per frame), so the preview between
        // that press and the release stops at the edge as the release does; null with no map open.
        private Vector2Int? _mapSize;

        public BuildMode Mode => _current;

        /// <summary>How many stockpiles and fields this panel has marked: the guide's "place a zone" step.</summary>
        public int ZonesMarked { get; private set; }

        /// <summary>Stockpiles, fields and blueprints this panel has placed: the first-days hints' moments.</summary>
        public int StockpilesMarked { get; private set; }
        public int FieldsMarked { get; private set; }
        public int BlueprintsPlaced { get; private set; }

        /// <summary>The list on screen.</summary>
        public BuildSection Section => _section;

        /// <summary>The defName being placed, or the crop being zoned; null otherwise.</summary>
        public string DefName => _defName;

        public int Rotation => _rot;

        /// <summary>The first corner of a zone in progress, or null.</summary>
        public Vector3Int? Corner => _drag.Anchor;

        /// <summary>The rectangle in progress (both corners inclusive), cut to the map's edge as the release
        /// will send it, or null.</summary>
        public (Vector3Int a, Vector3Int b)? PendingRect =>
            _drag.Rect.HasValue ? RectDrag.ClampedToMap(_drag.Rect.Value.a, _drag.Rect.Value.b, _mapSize) : ((Vector3Int, Vector3Int)?)null;

        /// <summary>True while the mouse button that started a rectangle is still down: the shell then owes a
        /// <see cref="ReleaseCell"/> when it comes up, wherever the mouse is.</summary>
        public bool Dragging => _drag.Held;

        /// <summary>The corner the rectangle last followed the mouse to, for a release off the map.</summary>
        public Vector3Int DragCell => _drag.Current;

        /// <summary>True whenever map clicks belong to this panel rather than to the inspector.</summary>
        public bool Active => _current != BuildMode.None;

        public string ShownMode => _mode != null && _mode.gameObject.activeSelf ? _mode.text : null;

        /// <summary>Why the placement under the mouse is refused, the core's words, or null when it is not.</summary>
        public string ShownWhyNot => _whyNot != null && _whyNot.gameObject.activeSelf ? _whyNot.text : null;

        /// <summary>The last command's reason as shown, or null when none is.</summary>
        public string ShownFeedback => _feedback != null && _feedback.gameObject.activeSelf ? _feedback.text : null;

        /// <summary>The label on screen for a defName: the content's own (<see cref="DefLabels.LabelOf"/>).</summary>
        public static string LabelFor(string defName) => DefLabels.LabelOf(defName);

        /// <summary>The catalogue last read, or null before the first read.</summary>
        public BuildCatalogue Catalogue => _catalogue;

        /// <summary>The Build list as drawn, top to bottom: each group's name as "[group]", then its options'
        /// labels, a greyed one marked " (greyed)".</summary>
        public IReadOnlyList<string> ShownOptions => _shownOptions;

        /// <summary>Why there is no list (the catalogue's <see cref="BuildCatalogue.AbsenceReason"/>), or null when there is one.</summary>
        public string ShownAbsence => _absence != null && _absence.gameObject.activeSelf ? _absence.text : null;

        /// <summary>The option whose detail is shown (being placed, or a greyed one asked about), or null.</summary>
        public string Chosen => _chosen;

        /// <summary>The stuff the next blueprint is built of, or null for a thing not made of stuff.</summary>
        public string Stuff => _stuff;

        /// <summary>The chosen option's lines as drawn (name, cost, research needed), or empty.</summary>
        public IReadOnlyList<string> ShownDetail
        {
            get
            {
                var lines = new List<string>(3);
                if (_detail == null || !_detail.activeSelf) return lines;
                lines.Add(_detailTitle.text);
                lines.Add(_detailCost.text);
                if (_detailNeeds.gameObject.activeSelf) lines.Add(_detailNeeds.text);
                return lines;
            }
        }

        /// <summary>The stuff buttons on screen, by label.</summary>
        public IReadOnlyList<string> ShownStuffs
        {
            get
            {
                var labels = new List<string>();
                foreach ((string _, Button button, TextMeshProUGUI label) in _stuffButtons)
                {
                    if (_stuffGrid.gameObject.activeSelf && button.gameObject.activeSelf) labels.Add(label.text);
                }
                return labels;
            }
        }

        /// <summary>Builds the panel inside this GameObject's rect. Idempotent.</summary>
        public void Build()
        {
            if (_feedback != null) return;

            RectTransform inner = UiStyle.DecoratePanel(gameObject, UiStyle.PanelFill, fitContent: true);
            UiStyle.AddVerticalStack(inner.gameObject, 0f, 0f);

            RectTransform tabs = UiStyle.CreateRect("Tabs", inner);
            UiStyle.AddFill(tabs.gameObject, UiStyle.Trim);
            HorizontalLayoutGroup run = UiStyle.AddHorizontalRun(tabs.gameObject, UiStyle.Spacing, UiStyle.Spacing);
            run.childForceExpandWidth = true;
            run.padding = new RectOffset(run.padding.left, run.padding.right, 3, 3);
            UiStyle.Size(tabs.gameObject, -1f, 30f);
            RectTransform buildSection = AddSection(inner, BuildSection.Build, tabs, "build.tab.Build");
            RectTransform zonesSection = AddSection(inner, BuildSection.Zones, tabs, "build.tab.Zones");
            RectTransform areasSection = AddSection(inner, BuildSection.Areas, tabs, "build.tab.Areas");
            RectTransform careSection = AddSection(inner, BuildSection.Care, tabs, "build.tab.Rules");
            RectTransform markSection = AddSection(inner, BuildSection.Mark, tabs, "build.tab.Mark");

            // The catalogue: a capped, scrolling view of grouped options, then the chosen option's detail.
            _optionList = UiScroll.Create(buildSection, horizontal: false, padding: 0f, spacing: 0f);
            _optionList.name = "Buildables";
            _optionView = _optionList.parent.GetComponent<LayoutElement>();
            _optionView.flexibleHeight = 0f;
            _absence = UiStyle.CreateText("Absence", buildSection, UiStyle.SmallSize, UiStyle.MutedInk, FontStyles.Italic);
            _absence.gameObject.SetActive(false);

            RectTransform detail = UiStyle.CreateRect("Detail", buildSection);
            UiStyle.AddFill(detail.gameObject, UiStyle.Daub);
            UiStyle.AddVerticalStack(detail.gameObject, UiStyle.Padding * 0.5f, 1f);
            _detail = detail.gameObject;
            _detailTitle = UiStyle.CreateText("Title", detail, UiStyle.SmallSize, UiStyle.Ink, FontStyles.Bold);
            _detailCost = UiStyle.CreateText("Cost", detail, UiStyle.SmallSize, UiStyle.Ink);
            _detailNeeds = UiStyle.CreateText("Needs", detail, UiStyle.SmallSize, UiStyle.RefusalInk);
            _stuffGrid = UiStyle.CreateRect("Stuffs", detail);
            AddTwoPerRow(_stuffGrid.gameObject, OptionHeight - 2f, ButtonWidth - UiStyle.Padding * 0.5f);
            _detail.SetActive(false);

            RectTransform zones = UiStyle.CreateRect("Zones", zonesSection);
            AddTwoPerRow(zones.gameObject);
            AddEntry(zones, "build.stockpile", BuildMode.Stockpile, null, Lever.MarkStockpile, () => Toggle(BuildMode.Stockpile, null));
            foreach (string crop in Crops)
            {
                string captured = crop;
                AddEntry(zones, Strings.Format("build.field", LabelFor(crop)), BuildMode.GrowingZone, crop, Lever.MarkGrowingZone,
                    () => Toggle(BuildMode.GrowingZone, captured), "Field: " + crop, keyed: false); // not player text: object name
                _cropButtons.Add((crop, zones.GetChild(zones.childCount - 1).GetComponent<Button>()));
            }
            AddEntry(zones, "build.unmarkZone", BuildMode.UnmarkZone, null, Lever.UnmarkZone, () => Toggle(BuildMode.UnmarkZone, null));

            Header(zonesSection, "build.header.keeps");
            RectTransform goods = UiStyle.CreateRect("Goods", zonesSection);
            AddTwoPerRow(goods.gameObject);
            foreach ((string name, string[] _) in GoodsGroups)
            {
                string captured = name;
                AddEntry(goods, GoodsName(name), BuildMode.StockpileGoods, name, Lever.SetStockpileFilter,
                    () => Toggle(BuildMode.StockpileGoods, captured), name, keyed: false);
            }
            AddEntry(goods, GoodsName(AllGoods), BuildMode.StockpileGoods, AllGoods, Lever.SetStockpileFilter,
                () => Toggle(BuildMode.StockpileGoods, AllGoods), AllGoods, keyed: false);

            Header(areasSection, "build.header.areas");
            RectTransform areas = UiStyle.CreateRect("Areas", areasSection);
            AddTwoPerRow(areas.gameObject);
            AddEntry(areas, "build.area.homeAdd", BuildMode.HomeArea, AreaAdd, Lever.SetHomeArea,
                () => Toggle(BuildMode.HomeArea, AreaAdd));
            AddEntry(areas, "build.area.homeRemove", BuildMode.HomeArea, AreaRemove, Lever.SetHomeArea,
                () => Toggle(BuildMode.HomeArea, AreaRemove));
            AddEntry(areas, "build.area.snowAdd", BuildMode.SnowClearArea, AreaAdd, Lever.SetSnowClearArea,
                () => Toggle(BuildMode.SnowClearArea, AreaAdd));
            AddEntry(areas, "build.area.snowRemove", BuildMode.SnowClearArea, AreaRemove, Lever.SetSnowClearArea,
                () => Toggle(BuildMode.SnowClearArea, AreaRemove));

            Header(careSection, "build.header.care");
            RectTransform care = UiStyle.CreateRect("MedicalCare", careSection);
            AddTwoPerRow(care.gameObject);
            foreach (MedicalCareCategory category in MedicalCareOptions)
            {
                MedicalCareCategory captured = category;
                Button button = UiStyle.CreateButton("Care " + category, care, // not player text: object name
                    UiStyle.Thatch, UiStyle.TimberDark, out TextMeshProUGUI label);
                label.text = CareLabel(category);
                label.fontSize = UiStyle.SmallSize;
                UiLever.Tag(button, Lever.SetMedicalCare);
                button.onClick.AddListener(() => SetMedicalCare(captured));
                _care.Add((category, (Image)button.targetGraphic, label));
            }

            Header(careSection, "build.header.initiatives");
            RectTransform initiatives = UiStyle.CreateRect("Initiatives", careSection);
            AddTwoPerRow(initiatives.gameObject);
            foreach (string def in Initiatives)
            {
                string captured = def;
                Button button = UiStyle.CreateButton("Initiative " + def, initiatives, // not player text: object name
                    UiStyle.Thatch, UiStyle.TimberDark, out TextMeshProUGUI label);
                label.text = MarkLabel(def);
                label.fontSize = UiStyle.SmallSize;
                UiLever.Tag(button, Lever.SetSettlementInitiative);
                button.onClick.AddListener(() => SetInitiative(captured, !InitiativeOn(captured)));
                _initiatives.Add((def, (Image)button.targetGraphic, label));
            }

            Header(markSection, "build.header.marks");
            RectTransform marks = UiStyle.CreateRect("Marks", markSection);
            AddTwoPerRow(marks.gameObject);
            foreach (string def in Designations)
            {
                string captured = def;
                AddEntry(marks, MarkLabel(def), BuildMode.Designate, def, Lever.Designate,
                    () => Toggle(BuildMode.Designate, captured), "Mark " + def, keyed: false); // not player text: object name
            }
            AddEntry(marks, "build.cancelMarks", BuildMode.Undesignate, null, Lever.RemoveDesignations,
                () => Toggle(BuildMode.Undesignate, null));

            RectTransform foot = UiStyle.CreateRect("Status", inner);
            UiStyle.AddVerticalStack(foot.gameObject, UiStyle.Padding, 2f);
            _mode = UiStyle.CreateText("Mode", foot, UiStyle.SmallSize, UiStyle.Ink, FontStyles.Bold);
            // Why the thing in hand cannot go where the ghost is: the core's reason, verbatim, in the refusal ink.
            _whyNot = UiStyle.CreateText("WhyNot", foot, UiStyle.SmallSize, UiStyle.RefusalInk, FontStyles.Bold);
            _whyNot.gameObject.SetActive(false);
            _feedback = UiStyle.CreateText("Feedback", foot, UiStyle.SmallSize, UiStyle.Ink, FontStyles.Italic);
            _section = BuildSection.Build;
            RefreshCatalogue();
        }

        /// <summary>Shows one list. A mode from the other list is left first, so the entry that is on is
        /// always on screen.</summary>
        public void ShowSection(BuildSection section)
        {
            if (Active && SectionOf(_current) != section) EndMode();
            bool fresh = section == BuildSection.Build && _section != BuildSection.Build;
            _section = section;
            if (fresh) RefreshCatalogue();
            else Render();
        }

        /// <summary>Reads the catalogue again when <see cref="CatalogueSeconds"/> have passed and the Build list is
        /// on screen. Called by the shell on its refresh.</summary>
        public void TickCatalogue(float now)
        {
            if (now < _nextCatalogue || _section != BuildSection.Build || !gameObject.activeInHierarchy) return;
            RefreshCatalogue();
        }

        /// <summary>Reads <see cref="MapViewSnapshot.CaptureBuildables()"/> and redraws the list: its buttons only when
        /// the options or what may be placed changed, the chosen option's cost every time.</summary>
        public void RefreshCatalogue()
        {
            Build();
            _nextCatalogue = Time.unscaledTime + CatalogueSeconds;
            _catalogue = MapViewSnapshot.CaptureBuildables();
            string key = KeyOf(_catalogue);
            if (key != _catalogueKey)
            {
                _catalogueKey = key;
                RebuildOptions();
            }
            if (_chosen != null && _catalogue.Find(_chosen) == null) _chosen = null;
            Render();
        }

        /// <summary>What the list's buttons depend on: each option's defName and whether it may be placed.</summary>
        private static string KeyOf(BuildCatalogue c)
        {
            if (!c.HasMap) return "absent:" + c.AbsenceReason;
            var sb = new System.Text.StringBuilder();
            foreach (BuildableOption o in c.Options) sb.Append(o.DefName).Append(o.CanPlace ? '+' : '-');
            return sb.ToString();
        }

        /// <summary>The options under their headings (<see cref="HeadingOf"/>), the headings in the core's
        /// <see cref="BuildableOption.CategoryOrder"/> and each heading's options in the catalogue's order.</summary>
        public static List<(string group, List<BuildableOption> options)> Grouped(BuildCatalogue c)
        {
            var byCategory = new Dictionary<string, (int order, List<BuildableOption> options)>();
            var categories = new List<string>();
            foreach (BuildableOption o in c.Options)
            {
                if (!byCategory.TryGetValue(o.CategoryDefName, out var entry))
                {
                    entry = (o.CategoryOrder, new List<BuildableOption>());
                    byCategory[o.CategoryDefName] = entry;
                    categories.Add(o.CategoryDefName);
                }
                entry.options.Add(o);
            }
            // A stable sort: two headings with the same order keep the catalogue's.
            var ordered = new List<string>(categories);
            ordered.Sort((a, b) =>
            {
                int byOrder = byCategory[a].order.CompareTo(byCategory[b].order);
                return byOrder != 0 ? byOrder : categories.IndexOf(a).CompareTo(categories.IndexOf(b));
            });
            var groups = new List<(string, List<BuildableOption>)>(ordered.Count);
            foreach (string category in ordered)
            {
                List<BuildableOption> options = byCategory[category].options;
                groups.Add((HeadingOf(options[0]), options));
            }
            return groups;
        }

        private void RebuildOptions()
        {
            for (int i = _optionList.childCount - 1; i >= 0; i--) DestroyNow(_optionList.GetChild(i).gameObject);
            _options.Clear();
            _shownOptions.Clear();
            _absence.gameObject.SetActive(!_catalogue.HasMap);
            _optionList.parent.gameObject.SetActive(_catalogue.HasMap);
            if (!_catalogue.HasMap)
            {
                _absence.text = _catalogue.AbsenceReason;
                return;
            }

            foreach ((string group, List<BuildableOption> options) in Grouped(_catalogue))
            {
                TextMeshProUGUI header = UiStyle.CreateText(group + "Header", _optionList, UiStyle.SmallSize, UiStyle.MutedInk, FontStyles.Bold);
                header.text = group;
                UiStyle.Size(header.gameObject, -1f, 20f);
                _shownOptions.Add("[" + group + "]");

                RectTransform grid = UiStyle.CreateRect(group, _optionList);
                AddTwoPerRow(grid.gameObject, OptionHeight, ButtonWidth - 5f);
                foreach (BuildableOption o in options)
                {
                    string captured = o.DefName;
                    Button button = UiStyle.CreateButton(o.DefName, grid, UiStyle.Thatch, UiStyle.TimberDark, out TextMeshProUGUI label);
                    label.text = o.Label;
                    label.fontSize = UiStyle.SmallSize;
                    UiLever.Tag(button, Lever.PlaceBlueprint);
                    button.onClick.AddListener(() => ChooseOption(captured));
                    _options.Add(new Entry(BuildMode.Place, o.DefName, (Image)button.targetGraphic, label, !o.CanPlace));
                    _shownOptions.Add(o.Label + (o.CanPlace ? "" : " (greyed)")); // not player text: a test's reading of the list
                }
            }

            // The view is as tall as the list, up to the cap; beyond it the list scrolls.
            LayoutRebuilder.ForceRebuildLayoutImmediate(_optionList);
            float h = Mathf.Min(LayoutUtility.GetPreferredHeight(_optionList), ListMaxHeight);
            _optionView.minHeight = h;
            _optionView.preferredHeight = h;
        }

        private static void DestroyNow(GameObject go)
        {
            if (Application.isPlaying) Destroy(go);
            else DestroyImmediate(go);
            go.transform.SetParent(null, false);
        }

        /// <summary>A click on an option, as a player makes it: a placeable one enters placement (or leaves it, chosen
        /// again); a greyed one places nothing and says why, in the core's words, and what research it needs.</summary>
        public void ChooseOption(string defName)
        {
            BuildableOption o = _catalogue?.Find(defName);
            if (o == null) return;
            if (o.CanPlace)
            {
                // A fresh choice: a refusal left by a greyed option chosen before would read as this one's.
                ShowReason(null, refused: false);
                Toggle(BuildMode.Place, defName);
                return;
            }
            if (Active) EndMode();
            _chosen = defName;
            // Its cost as it would be built once researched: of its default stuff, not one left from another option.
            _stuff = DefaultStuff(o);
            ShowReason(o.Reason, refused: true);
        }

        /// <summary>The stuff the next blueprint of the chosen option is built of. Ignored for one not on offer.</summary>
        public void ChooseStuff(string stuffDefName)
        {
            BuildableOption o = _chosen != null ? _catalogue?.Find(_chosen) : null;
            if (o == null) return;
            foreach (MaterialCost s in o.Stuffs)
            {
                if (s.DefName != stuffDefName) continue;
                _stuff = stuffDefName;
                Render();
                return;
            }
        }

        private void ShowReason(string reason, bool refused)
        {
            _feedback.gameObject.SetActive(!string.IsNullOrEmpty(reason));
            _feedback.text = reason;
            _feedback.color = refused ? UiStyle.RefusalInk : UiStyle.Ink;
            Render();
        }

        /// <summary>The chosen option's detail: name, cost against what is held, research needed, and the stuff
        /// buttons with the chosen one on.</summary>
        private void RenderDetail()
        {
            BuildableOption o = _section == BuildSection.Build && _chosen != null ? _catalogue?.Find(_chosen) : null;
            _detail.SetActive(o != null);
            if (o == null) return;

            _detailTitle.text = TitleText(o);
            _detailCost.text = CostText(o, _stuff);
            _detailCost.color = Short(o, _stuff) ? UiStyle.RefusalInk : UiStyle.Ink;
            string needs = NeedsText(o);
            _detailNeeds.gameObject.SetActive(needs != null);
            _detailNeeds.text = needs;

            bool stuffs = o.CanPlace && o.Stuffs.Count > 0;
            _stuffGrid.gameObject.SetActive(stuffs);
            if (!stuffs) return;
            while (_stuffButtons.Count < o.Stuffs.Count)
            {
                int slot = _stuffButtons.Count;
                Button button = UiStyle.CreateButton("Stuff", _stuffGrid, UiStyle.Thatch, UiStyle.TimberDark, out TextMeshProUGUI label);
                label.fontSize = UiStyle.SmallSize;
                UiLever.Tag(button, Lever.PlaceBlueprint);
                button.onClick.AddListener(() => ChooseStuff(_stuffButtons[slot].def));
                _stuffButtons.Add((null, button, label));
            }
            for (int i = 0; i < _stuffButtons.Count; i++)
            {
                (string _, Button button, TextMeshProUGUI label) = _stuffButtons[i];
                bool used = i < o.Stuffs.Count;
                button.gameObject.SetActive(used);
                if (!used) continue;
                MaterialCost s = o.Stuffs[i];
                _stuffButtons[i] = (s.DefName, button, label);
                label.text = s.Label;
                bool on = s.DefName == _stuff;
                bool enough = s.Held >= o.StuffCount;
                ((Image)button.targetGraphic).color = on ? UiStyle.Plank : enough ? UiStyle.Thatch : UiStyle.Daub;
                label.color = on ? UiStyle.Plaster : enough ? UiStyle.TimberDark : UiStyle.MutedInk;
            }
        }

        /// <summary>The list a mode's entry sits in.</summary>
        public static BuildSection SectionOf(BuildMode mode)
        {
            switch (mode)
            {
                case BuildMode.Stockpile:
                case BuildMode.GrowingZone:
                case BuildMode.UnmarkZone:
                case BuildMode.StockpileGoods:
                    return BuildSection.Zones;
                case BuildMode.HomeArea:
                case BuildMode.SnowClearArea:
                    return BuildSection.Areas;
                case BuildMode.Designate:
                case BuildMode.Undesignate:
                    return BuildSection.Mark;
                default:
                    return BuildSection.Build;
            }
        }

        /// <summary>Enters placement for <paramref name="defName"/>, facing North, at the selected cell until
        /// the mouse moves.</summary>
        public void BeginPlacement(string defName) => Begin(BuildMode.Place, defName);

        public void BeginStockpile() => Begin(BuildMode.Stockpile, null);

        public void BeginGrowingZone(string cropDefName) => Begin(BuildMode.GrowingZone, cropDefName);

        public void BeginUnmarkZone() => Begin(BuildMode.UnmarkZone, null);

        /// <summary>Enters home-area painting; <paramref name="add"/> false removes cells instead.</summary>
        public void BeginHomeArea(bool add) => Begin(BuildMode.HomeArea, add ? AreaAdd : AreaRemove);

        /// <summary>Enters snow-clear painting; <paramref name="add"/> false removes cells instead.</summary>
        public void BeginSnowClearArea(bool add) => Begin(BuildMode.SnowClearArea, add ? AreaAdd : AreaRemove);

        /// <summary>Enters goods mode for one of <see cref="GoodsGroups"/>, or <see cref="AllGoods"/>.</summary>
        public void BeginStockpileGoods(string group) => Begin(BuildMode.StockpileGoods, group);

        /// <summary>Leaves whatever mode is on. Clears <see cref="UiSelection.Pending"/>; keeps the last
        /// reason on screen, since it is still true.</summary>
        public void EndMode()
        {
            _current = BuildMode.None;
            _defName = null;
            _chosen = null;
            _rot = 0;
            _drag.Cancel();
            UiSelection.Pending = null;
            UiSelection.PendingFits = null;
            UiSelection.PendingRect = null;
            Render();
        }

        /// <summary>Right click or Escape: drops a rectangle in progress and stays in the mode, or leaves the
        /// mode when there is none. Returns true if the mode is still on.</summary>
        public bool Back()
        {
            if (IsRectMode(_current) && _drag.Cancel())
            {
                UiSelection.PendingRect = null;
                Render();
                return true;
            }
            EndMode();
            return false;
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
            if (_current == BuildMode.Place)
            {
                if (Publish()) Render();
            }
            else if (IsRectMode(_current) && _drag.Move(cell)) PublishRect();
        }

        /// <summary>A left click on <paramref name="cell"/>: a press and a release in one. Returns the core's
        /// result, or null for a zone's first corner (nothing has been asked of the core yet) and when no mode
        /// is on.</summary>
        public MapCommandResult ClickCell(Vector3Int cell)
        {
            MapCommandResult pressed = PressCell(cell);
            return IsRectMode(_current) ? ReleaseCell(cell) : pressed;
        }

        /// <summary>The left button went down on <paramref name="cell"/>. A placement or a goods entry acts at
        /// once and returns the core's result; a two-corner mode starts (or continues) its rectangle and returns
        /// null, since nothing is asked of the core until the release.</summary>
        public MapCommandResult PressCell(Vector3Int cell)
        {
            Hover(cell);
            switch (_current)
            {
                case BuildMode.Place:
                    MapCommandResult placed = Show(MapCommands.PlaceBlueprint(_defName, ToCore(cell), new Rot4(_rot), _stuff));
                    if (placed.Changed) BlueprintsPlaced++;
                    return placed;

                case BuildMode.StockpileGoods:
                    return Show(MapCommands.SetStockpileFilter(ToCore(cell), FilterAfterClick(cell, _defName)));

                default:
                    if (!IsRectMode(_current)) return null;
                    _mapSize = OpenMapSize();
                    _drag.Press(cell);
                    PublishRect();
                    return null;
            }
        }

        /// <summary>The left button came up over <paramref name="cell"/>. Finishes the rectangle and sends its
        /// one command, unless the release only armed the first corner (a click with no drag), in which case
        /// it returns null and waits for the opposite corner.</summary>
        public MapCommandResult ReleaseCell(Vector3Int cell)
        {
            if (!IsRectMode(_current) || !_drag.Held) return null;
            (Vector3Int a, Vector3Int b)? rect = _drag.Release(cell);
            if (!rect.HasValue)
            {
                PublishRect();
                return null;
            }
            UiSelection.PendingRect = null;
            Vector3Int a = rect.Value.a, b = rect.Value.b;
            ClampToOpenMap(ref a, ref b);
            MapCommandResult result = Show(RectCommand(_current, _defName, CellsBetween(a, b)));
            if (result.Changed && (_current == BuildMode.Stockpile || _current == BuildMode.GrowingZone)) ZonesMarked++;
            if (result.Changed && _current == BuildMode.Stockpile) StockpilesMarked++;
            if (result.Changed && _current == BuildMode.GrowingZone) FieldsMarked++;
            return result;
        }

        /// <summary>Whether <paramref name="mode"/> takes a rectangle of cells rather than one.</summary>
        public static bool IsRectMode(BuildMode mode)
        {
            switch (mode)
            {
                case BuildMode.Stockpile:
                case BuildMode.GrowingZone:
                case BuildMode.UnmarkZone:
                case BuildMode.HomeArea:
                case BuildMode.SnowClearArea:
                case BuildMode.Designate:
                case BuildMode.Undesignate:
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>Whether <paramref name="mode"/>, with its entry's <paramref name="defName"/>, takes cells away
        /// rather than adding them: the preview draws it in the colour of removal.</summary>
        public static bool IsRemoval(BuildMode mode, string defName) =>
            mode == BuildMode.UnmarkZone || mode == BuildMode.Undesignate
            || ((mode == BuildMode.HomeArea || mode == BuildMode.SnowClearArea) && defName == AreaRemove);

        /// <summary>A rectangle that ran past the edge, dragged or clicked, stops at the edge (<see cref="RectDrag.ClampToMap"/>). Reads
        /// the map's size on the release itself, never per frame.</summary>
        private static void ClampToOpenMap(ref Vector3Int a, ref Vector3Int b)
        {
            (a, b) = RectDrag.ClampedToMap(a, b, OpenMapSize());
        }

        /// <summary>The open map's size in cells, or null with none open.</summary>
        private static Vector2Int? OpenMapSize()
        {
            MapViewSnapshot snapshot = MapViewSnapshot.Capture();
            return snapshot.HasMap ? new Vector2Int(snapshot.SizeX, snapshot.SizeZ) : (Vector2Int?)null;
        }

        private void PublishRect()
        {
            (Vector3Int a, Vector3Int b)? rect = PendingRect;
            UiSelection.PendingRect = rect.HasValue
                ? (rect.Value.a, rect.Value.b, IsRemoval(_current, _defName))
                : ((Vector3Int, Vector3Int, bool)?)null;
            if (_mode != null && IsRectMode(_current)) _mode.text = RectModeText(_current, _defName, _drag, _mapSize);
        }

        /// <summary>The mode line for a two-corner mode: how to draw, or the size of what is being drawn, cut to a
        /// map of <paramref name="mapSize"/> as the release will cut it.</summary>
        public static string RectModeText(BuildMode mode, string defName, RectDrag drag, Vector2Int? mapSize = null)
        {
            string what = ModeLabel(mode, defName);
            // The hint a drawing tool gives: the two gestures and the way out, no more (UI round 2, batch 5).
            if (!drag.InProgress) return Strings.Format("build.rect.start", what, CancelHint);
            (Vector3Int from, Vector3Int to) = RectDrag.ClampedToMap(drag.Anchor.Value, drag.Current, mapSize);
            Vector2Int size = RectDrag.SizeOf(from, to);
            string dims = Strings.Format("build.rect.dims", size.x, size.y, Strings.Count("build.count.cell", size.x * size.y));
            if (drag.OneGesture && drag.Current == drag.Anchor.Value)
                return Strings.Format("build.rect.anchored", what, CancelHint);
            return drag.Held
                ? Strings.Format("build.rect.held", what, dims, CancelHint)
                : Strings.Format("build.rect.clicked", what, dims, from.x, from.z, CancelHint);
        }

        /// <summary>The way out of any map tool, at the end of its line.</summary>
        public static string CancelHint => Strings.Get("build.cancelHint");

        /// <summary>The mode line while a goods group waits for a stockpile: "Keep Food: click a stockpile".</summary>
        public static string KeepText(string group)
        {
            string goods = group == AllGoods ? Strings.Get("build.keepAll") : GoodsGroupNames.Contains(group) ? GoodsName(group) : LabelFor(group);
            return Strings.Format("build.keep", goods, CancelHint);
        }

        private static readonly HashSet<string> GoodsGroupNames = GoodsGroupNameSet();

        private static HashSet<string> GoodsGroupNameSet()
        {
            var names = new HashSet<string>();
            foreach ((string name, string[] _) in GoodsGroups) names.Add(name);
            return names;
        }

        /// <summary>The mode line while placing: "Wall (Granite) · North", then the keys.</summary>
        public static string PlacingText(string thing, string stuff, string facing) =>
            Strings.Format("build.placing", stuff != null ? Strings.Format("build.thingOf", thing, stuff) : thing, facing, CancelHint);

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
            LeverReads.Invalidate();
            _feedback.gameObject.SetActive(true);
            _feedback.text = result.Reason;
            _feedback.color = result.Changed ? UiStyle.Ink : UiStyle.RefusalInk;
            // Every act answers at once: a refusal sounds, and so now does a success.
            UiCues.Play(result.Changed ? Audio.UiCue.Confirm : Audio.UiCue.Refuse);
            Render();
            return result;
        }

        /// <summary>The one command a two-corner mode sends with the rectangle's cells.</summary>
        private static MapCommandResult RectCommand(BuildMode mode, string defName, List<IntVec3> cells)
        {
            switch (mode)
            {
                case BuildMode.Stockpile: return MapCommands.MarkStockpile(cells);
                case BuildMode.GrowingZone: return MapCommands.MarkGrowingZone(defName, cells);
                case BuildMode.HomeArea: return MapCommands.SetHomeArea(cells, defName == AreaAdd);
                case BuildMode.SnowClearArea: return MapCommands.SetSnowClearArea(cells, defName == AreaAdd);
                case BuildMode.Designate: return MapCommands.Designate(defName, cells);
                case BuildMode.Undesignate: return MapCommands.RemoveDesignations(null, cells);
                default: return MapCommands.UnmarkZone(cells);
            }
        }

        private static IntVec3 ToCore(Vector3Int cell) => new IntVec3(cell.x, 0, cell.z);

        private void Toggle(BuildMode mode, string defName)
        {
            if (_current == mode && _defName == defName) EndMode();
            else Begin(mode, defName);
        }

        private void Begin(BuildMode mode, string defName)
        {
            _section = SectionOf(mode);
            _current = mode;
            _defName = defName;
            _rot = 0;
            _drag.Cancel();
            UiSelection.PendingRect = null;
            _chosen = mode == BuildMode.Place ? defName : null;
            _stuff = mode == BuildMode.Place ? DefaultStuff(_catalogue?.Find(defName)) : null;
            if (UiSelection.SelectedCell.HasValue) _hover = UiSelection.SelectedCell.Value;
            if (mode == BuildMode.Place) Publish();
            else
            {
                UiSelection.Pending = null;
                UiSelection.PendingFits = null;
            }
            Render();
        }

        /// <summary>Publishes the pending placement and asks whether it fits; true when that answer changed.</summary>
        private bool Publish()
        {
            UiSelection.Pending = (_hover, _rot, _defName);
            BuildableOption option = _catalogue?.Find(_defName);
            UiSelection.PendingSize = option != null ? new Vector2Int(option.Size.x, option.Size.z) : new Vector2Int(1, 1);
            return CheckFit(force: true);
        }

        private string _fitKey;
        private float _fitAt;

        /// <summary>How long a placement answer is trusted before it is asked again: the map moves on under a cursor that
        /// stays still (a citizen walks onto the cell, a blueprint is placed beside it).</summary>
        public const float FitSeconds = 0.5f;

        /// <summary>Asks the core whether the pending placement would be accepted (<see cref="MapCommands.CheckPlacement"/>)
        /// and publishes the answer for the ghost: <see cref="UiSelection.PendingFits"/> and the core's reason when it
        /// would not. Asked again when the cell, facing, thing or material changes, or after <see cref="FitSeconds"/>.</summary>
        private bool CheckFit(bool force)
        {
            bool? wasFit = UiSelection.PendingFits;
            string wasWhy = UiSelection.PendingWhyNot;
            if (_current != BuildMode.Place || string.IsNullOrEmpty(_defName))
            {
                UiSelection.PendingFits = null;
                UiSelection.PendingWhyNot = null;
                _fitKey = null;
                return wasFit != null;
            }
            string key = _hover.x + "," + _hover.z + "," + _rot + "," + _defName + "," + _stuff;
            float now = Time.unscaledTime;
            if (!force && key == _fitKey && now - _fitAt < FitSeconds) return false;
            _fitKey = key;
            _fitAt = now;
            MapCommandResult fit = MapCommands.CheckPlacement(_defName, ToCore(_hover), new Rot4(_rot), _stuff);
            UiSelection.PendingFits = fit.Changed;
            UiSelection.PendingWhyNot = fit.Changed ? null : fit.Reason;
            return wasFit != UiSelection.PendingFits || wasWhy != UiSelection.PendingWhyNot;
        }

        /// <summary>Re-asks the placement answer when it has gone stale; the shell calls this every frame while placing.</summary>
        public void TickFit()
        {
            if (CheckFit(force: false)) Render();
        }

        /// <summary>Another game or map: the last command's answer and the counts belonged to the old one.</summary>
        public void Forget()
        {
            if (_feedback == null) return;
            _feedback.gameObject.SetActive(false);
            LeverReads.Invalidate();
            _chosen = null;
            _stuff = null;
            RefreshCatalogue();
        }

        private void Render()
        {
            if (_mode == null) return;

            foreach ((BuildSection section, GameObject root, Image fill, TextMeshProUGUI label) in _tabs)
            {
                bool shown = section == _section;
                root.SetActive(shown);
                fill.color = shown ? UiStyle.Plaster : UiStyle.Thatch;
                label.color = UiStyle.TimberDark;
            }

            foreach (Entry e in _entries)
            {
                bool on = e.Mode == _current && e.DefName == _defName;
                e.Fill.color = on ? UiStyle.Plank : UiStyle.Thatch;
                e.Label.color = on ? UiStyle.Plaster : UiStyle.TimberDark;
            }
            foreach (Entry e in _options)
            {
                bool on = e.DefName == _chosen;
                e.Fill.color = on ? UiStyle.Plank : e.Greyed ? UiStyle.Daub : UiStyle.Thatch;
                e.Label.color = on ? UiStyle.Plaster : e.Greyed ? UiStyle.MutedInk : UiStyle.TimberDark;
            }
            RenderDetail();
            if (_section == BuildSection.Zones) RefreshCropTips();

            MapViewSnapshot snapshot = MapViewSnapshot.Capture();
            SettlementLevers levers = LeverReads.For(snapshot);
            DesignationsView marks = LeverReads.Marks(snapshot);
            foreach ((string def, Image fill, TextMeshProUGUI label) in _initiatives)
            {
                bool on = InitiativeOn(marks, def);
                fill.color = on ? UiStyle.Plank : UiStyle.Thatch;
                label.color = on ? UiStyle.Plaster : UiStyle.TimberDark;
                label.text = marks.HasMap ? Strings.Format(on ? "build.initiativeOn" : "build.initiativeOff", MarkLabel(def)) : MarkLabel(def);
            }
            foreach ((MedicalCareCategory category, Image fill, TextMeshProUGUI label) in _care)
            {
                bool on = levers.HasMap && levers.MedicalCare == category;
                fill.color = on ? UiStyle.Plank : UiStyle.Thatch;
                label.color = on ? UiStyle.Plaster : UiStyle.TimberDark;
            }

            _mode.gameObject.SetActive(true);
            string whyNot = null;
            switch (_current)
            {
                case BuildMode.Place:
                    CheckFit(force: false);
                    _mode.text = PlacingText(LabelFor(_defName), _stuff != null ? LabelFor(_stuff) : null, new Rot4(_rot).ToString());
                    whyNot = UiSelection.PendingFits == false && !string.IsNullOrEmpty(UiSelection.PendingWhyNot)
                        ? UiSelection.PendingWhyNot : null;
                    break;
                case BuildMode.StockpileGoods:
                    _mode.text = KeepText(_defName);
                    break;
                case BuildMode.Stockpile:
                case BuildMode.GrowingZone:
                case BuildMode.UnmarkZone:
                case BuildMode.HomeArea:
                case BuildMode.SnowClearArea:
                case BuildMode.Designate:
                case BuildMode.Undesignate:
                    _mode.text = RectModeText(_current, _defName, _drag, _mapSize);
                    break;
                default:
                    _mode.text = _section == BuildSection.Mark ? MarkIdleText(marks) : IdleText(_section, levers);
                    break;
            }
            _whyNot.gameObject.SetActive(whyNot != null);
            if (whyNot != null) _whyNot.text = whyNot;
        }

        /// <summary>A tab in <paramref name="tabs"/> and the section root it shows, under <paramref name="inner"/>.</summary>
        private RectTransform AddSection(RectTransform inner, BuildSection section, RectTransform tabs, string key)
        {
            string title = Strings.EnglishOf(key);
            Button tab = UiStyle.CreateButton(title + "Tab", tabs, UiStyle.Thatch, UiStyle.TimberDark, out TextMeshProUGUI label);
            label.text = Strings.Get(key);
            label.fontSize = UiStyle.BodySize;
            UiStyle.Size(tab.gameObject, -1f, 24f).flexibleWidth = 1f;
            UiLever.Tag(tab, Lever.ShowBuildSection);
            tab.onClick.AddListener(() => ShowSection(section));

            RectTransform root = UiStyle.CreateRect(title + "Section", inner);
            UiStyle.AddVerticalStack(root.gameObject, 0f, 0f);
            _tabs.Add((section, root.gameObject, (Image)tab.targetGraphic, label));
            return root;
        }

        /// <summary>The Rules tab's status line opens with this, then the care in force: "Care: Herbal only".</summary>
        public static string CareInForce => Strings.Format("build.careInForce", string.Empty);

        /// <summary>The status line with no mode on: what the list shown is for, and what the settlement has
        /// now, read from <paramref name="levers"/>.</summary>
        public static string IdleText(BuildSection section, SettlementLevers levers)
        {
            switch (section)
            {
                case BuildSection.Zones:
                    if (!levers.HasMap) return Strings.Get("build.idle.zones");
                    int stockpiles = 0, fields = 0;
                    foreach (ZoneView z in levers.Zones)
                    {
                        if (z.Kind == ZoneKind.Stockpile) stockpiles++;
                        else fields++;
                    }
                    return Strings.Format("build.idle.zonesCount", Strings.Count("build.count.stockpile", stockpiles),
                        Strings.Count("build.count.field", fields));
                case BuildSection.Areas:
                    if (!levers.HasMap) return Strings.Get("build.idle.areas");
                    return Strings.Format("build.idle.areasCount", Strings.Count("build.count.cell", levers.Home.TrueCount),
                        Strings.Count("build.count.cell", levers.SnowClear.TrueCount));
                case BuildSection.Care:
                    if (!levers.HasMap) return Strings.Get("build.idle.care");
                    return CareInForce + CareLabel(levers.MedicalCare);
                default: return Strings.Get("build.idle.build");
            }
        }

        /// <summary>The Mark tab's status line with no mode on: how many marks are the player's and how many the
        /// settlement's, from <paramref name="marks"/>.</summary>
        public static string MarkIdleText(DesignationsView marks)
        {
            if (!marks.HasMap) return Strings.Get("build.idle.marks");
            int yours = 0;
            foreach (DesignationView d in marks.Designations)
            {
                if (d.ByPlayer) yours++;
            }
            return Strings.Format("build.idle.marksCount", yours, marks.Designations.Count - yours);
        }

        /// <summary>Whether the settlement's own initiative for <paramref name="def"/> is on, as last read; true
        /// when the read does not name it (the core's default).</summary>
        public static bool InitiativeOn(DesignationsView marks, string def)
        {
            foreach (InitiativeSwitchView s in marks.Initiatives)
            {
                if (s.DesignationDefName == def) return s.On;
            }
            return true;
        }

        private static bool InitiativeOn(string def) => InitiativeOn(MapViewSnapshot.DesignationsOf(), def);

        /// <summary>What a two-corner mode is called in the status line.</summary>
        private static string ModeLabel(BuildMode mode, string defName)
        {
            switch (mode)
            {
                case BuildMode.Stockpile: return Strings.Get("build.stockpile");
                case BuildMode.UnmarkZone: return Strings.Get("build.unmarkZone");
                case BuildMode.HomeArea: return Strings.Get(defName == AreaAdd ? "build.mode.homeAdd" : "build.mode.homeRemove");
                case BuildMode.SnowClearArea: return Strings.Get(defName == AreaAdd ? "build.mode.snowAdd" : "build.mode.snowRemove");
                case BuildMode.Designate: return Strings.Format("build.mode.mark", MarkLabel(defName));
                case BuildMode.Undesignate: return Strings.Get("build.cancelMarks");
                default: return Strings.Format("build.mode.field", LabelFor(defName));
            }
        }

        private static void Header(RectTransform parent, string key)
        {
            string title = Strings.Get(key);
            RectTransform header = UiStyle.CreateRect(Strings.EnglishOf(key) + "Header", parent);
            UiStyle.AddFill(header.gameObject, UiStyle.Trim);
            UiStyle.AddHorizontalRun(header.gameObject, UiStyle.Padding, 0f);
            UiStyle.Size(header.gameObject, -1f, 26f);
            UiStyle.CreateText("Title", header, UiStyle.TitleSize, UiStyle.HeaderInk, FontStyles.Bold).text = title;
        }

        /// <summary>Lays a list's entries out two to a row, in the order added, reading left to right.</summary>
        private static void AddTwoPerRow(GameObject go, float height = ButtonHeight, float width = ButtonWidth)
        {
            var grid = go.AddComponent<GridLayoutGroup>();
            int pad = Mathf.RoundToInt(UiStyle.Padding * 0.5f);
            grid.padding = new RectOffset(pad, pad, pad, pad);
            grid.spacing = new Vector2(UiStyle.Spacing, UiStyle.Spacing);
            grid.cellSize = new Vector2(width, height);
            grid.startCorner = GridLayoutGroup.Corner.UpperLeft;
            grid.startAxis = GridLayoutGroup.Axis.Horizontal;
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 2;
        }

        /// <summary>One entry. <paramref name="text"/> is a table key, its English the object's name, unless
        /// <paramref name="keyed"/> is false: then it is the words already looked up and <paramref name="objectName"/>
        /// names the object.</summary>
        private void AddEntry(RectTransform parent, string text, BuildMode mode, string defName, Lever lever,
            UnityEngine.Events.UnityAction action, string objectName = null, bool keyed = true)
        {
            Button button = UiStyle.CreateButton(objectName ?? (keyed ? Strings.EnglishOf(text) : text), parent, UiStyle.Thatch,
                UiStyle.TimberDark, out TextMeshProUGUI label);
            label.text = keyed ? Strings.Get(text) : text;
            label.fontSize = UiStyle.SmallSize;
            UiLever.Tag(button, lever);
            button.onClick.AddListener(action);
            _entries.Add(new Entry(mode, defName, (Image)button.targetGraphic, label));
        }

        private readonly struct Entry
        {
            public Entry(BuildMode mode, string defName, Image fill, TextMeshProUGUI label, bool greyed = false)
            {
                Mode = mode;
                DefName = defName;
                Fill = fill;
                Label = label;
                Greyed = greyed;
            }

            public BuildMode Mode { get; }
            public string DefName { get; }
            public Image Fill { get; }
            public TextMeshProUGUI Label { get; }

            /// <summary>An option still to be researched: drawn muted, and it places nothing.</summary>
            public bool Greyed { get; }
        }
    }
}
