using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using SimWorld.Defs;
using SimWorld.God.View;
using SimWorld.Map;
using SimWorld.Map.View;
using SimWorld.Building;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.Things;
using SimWorldHost.UI;
using UnityEngine;
using Object = UnityEngine.Object;
using TMPro;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// The core-views round (core <c>6345600</c>): the Build tab drawn from <see cref="MapViewSnapshot.CaptureBuildables()"/>,
    /// a click resolved to its building through <see cref="SettlementBuildings.BuildingAt"/>, natural rock by
    /// <see cref="ThingView.IsNaturalRock"/>, food in days from <see cref="SettlementSummary.FoodDays"/>, and the older
    /// layout faults fixed alongside (the roster's Doing column, a letter's date, the alert chips, the recenter
    /// button over the orders, the first-steps card over the inspector). Most run on a real game, since every one
    /// of those views is empty without one.
    /// </summary>
    public sealed class CoreViewsTests
    {
        private PanelTestWorld _world;
        private readonly List<GameObject> _created = new List<GameObject>();

        [SetUp]
        public void SetUp()
        {
            CoreContentBootstrap.EnsureLoaded();
            Assert.IsNull(Find.CurrentGame, "Precondition: no world in EditMode.");
            UiSelection.SelectedCell = null;
            UiSelection.Pending = null;
            _world = new PanelTestWorld();
        }

        [TearDown]
        public void TearDown()
        {
            UiSelection.SelectedCell = null;
            UiSelection.Pending = null;
            foreach (GameObject go in _created) Object.DestroyImmediate(go);
            _created.Clear();
            _world.Dispose();
        }

        // ---- the Build tab is the core's catalogue ----

        [Test]
        public void TheBuildListIsTheCoresCatalogueGreyedWhereItCannotBePlaced()
        {
            UiShell shell = _world.StartedShell(out int _);
            BuildPanel panel = shell.BuildPanel;
            panel.RefreshCatalogue();
            BuildCatalogue catalogue = MapViewSnapshot.CaptureBuildables();
            Assert.IsTrue(catalogue.HasMap && catalogue.Options.Count > 0, "Precondition: a settlement with something to build.");

            List<string> shown = panel.ShownOptions.Where(l => !l.StartsWith("[", StringComparison.Ordinal)).ToList();
            CollectionAssert.AreEquivalent(
                catalogue.Options.Select(o => o.Label + (o.CanPlace ? "" : " (greyed)")), shown,
                "Every option the core offers, and nothing else, greyed exactly where it cannot be placed.");
            Assert.AreEqual(catalogue.Options.Count, panel.transform.GetComponentsInChildren<UiLever>(true)
                .Count(t => t.Lever == Lever.PlaceBlueprint && catalogue.Find(t.name) != null), "One button per option.");
        }

        [Test]
        public void TheOptionsAreGroupedAndKeepTheCatalogueOrderWithinEachGroup()
        {
            UiShell shell = _world.StartedShell(out int _);
            BuildPanel panel = shell.BuildPanel;
            panel.RefreshCatalogue();
            BuildCatalogue catalogue = panel.Catalogue;

            string group = null;
            var seen = new List<string>();
            var byGroup = new Dictionary<string, List<string>>();
            foreach (string line in panel.ShownOptions)
            {
                if (line.StartsWith("[", StringComparison.Ordinal))
                {
                    group = line.Trim('[', ']');
                    CollectionAssert.DoesNotContain(seen, group, "A group is drawn once.");
                    seen.Add(group);
                    byGroup[group] = new List<string>();
                    continue;
                }
                Assert.IsNotNull(group, "An option before any group's name.");
                byGroup[group].Add(line.Replace(" (greyed)", ""));
            }
            var headings = new List<string>();
            var orders = new List<int>();
            foreach (BuildableOption o in catalogue.Options)
            {
                string heading = BuildPanel.HeadingOf(o);
                if (headings.Contains(heading)) continue;
                headings.Add(heading);
                orders.Add(o.CategoryOrder);
            }
            CollectionAssert.AreEquivalent(headings, seen, "Every heading the catalogue has, once.");
            List<int> drawnOrders = seen.Select(h => orders[headings.IndexOf(h)]).ToList();
            CollectionAssert.IsOrdered(drawnOrders, "Headings in the core's order.");
            foreach (KeyValuePair<string, List<string>> g in byGroup)
            {
                List<string> inCore = catalogue.Options.Where(o => BuildPanel.HeadingOf(o) == g.Key).Select(o => o.Label).ToList();
                CollectionAssert.AreEqual(inCore, g.Value, $"'{g.Key}' keeps the catalogue's order.");
            }
        }

        [TestCase("Wall", "Walls and doors")]
        [TestCase("Door", "Walls and doors")]
        [TestCase("Bed", "Beds and furniture")]
        [TestCase("StorageHut", "Storage")]
        [TestCase("Campfire", "Heat and cold")]
        public void EachOptionGoesUnderTheCoresHeadingInTheHostsWords(string defName, string heading)
        {
            UiShell shell = _world.StartedShell(out int _);
            BuildPanel panel = shell.BuildPanel;
            panel.RefreshCatalogue();
            BuildableOption o = panel.Catalogue.Find(defName);
            Assert.IsNotNull(o, $"Precondition: a new game's catalogue lists {defName}.");
            Assert.AreEqual(heading, BuildPanel.HeadingOf(o), $"Under the core's '{o.CategoryDefName}'.");
        }

        [Test]
        public void ChoosingAnOptionEntersPlacementWithItsDefaultStuffAndShowsItsCost()
        {
            UiShell shell = _world.StartedShell(out int _);
            BuildPanel panel = shell.BuildPanel;
            panel.RefreshCatalogue();
            BuildableOption bed = panel.Catalogue.Find("Bed");
            Assert.IsNotNull(bed, "Precondition: a bed may be built.");
            Assert.IsTrue(bed.CanPlace && bed.StuffCount > 0 && bed.Stuffs.Count > 0, "Precondition: a bed is placeable and made of stuff.");

            ClickOption(panel, "Bed");
            Assert.AreEqual(BuildMode.Place, panel.Mode);
            Assert.AreEqual("Bed", UiSelection.Pending.Value.defName);
            Assert.AreEqual(0, UiSelection.Pending.Value.rot, "Placement starts facing North.");
            Assert.AreEqual(BuildPanel.DefaultStuff(bed), panel.Stuff);
            CollectionAssert.AreEqual(bed.Stuffs.Select(s => s.Label), panel.ShownStuffs, "One button per stuff on offer.");
            Assert.AreEqual(BuildPanel.TitleText(bed), panel.ShownDetail[0]);
            Assert.AreEqual(BuildPanel.CostText(bed, panel.Stuff), panel.ShownDetail[1]);
            Assert.IsTrue(panel.ShownDetail[1].Contains(" (have ") || panel.ShownDetail[1].Contains(" (only "), "The cost is against what is held.");

            ClickOption(panel, "Bed");
            Assert.IsFalse(panel.Active, "Chosen again, it leaves placement.");
            Assert.IsFalse(UiSelection.Pending.HasValue);
            Assert.IsEmpty(panel.ShownDetail);
        }

        [Test]
        public void TheStuffChosenIsWhatTheBlueprintIsBuiltOf()
        {
            UiShell shell = _world.StartedShell(out int _);
            BuildPanel panel = shell.BuildPanel;
            panel.RefreshCatalogue();
            // Stone held on the map puts its blocks on offer (the core offers a stuff of this age or one held).
            SimWorld.Map.Map map = Find.God.Attention.FocusedSettlement.InteriorMap;
            Thing blocks = ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("BlocksGranite"));
            blocks.stackCount = 30;
            ThingDef wallDef = DefDatabase<ThingDef>.GetNamed("Wall");
            GenSpawn.Spawn(blocks, FreeCell(map, c => GenConstruct.CanPlaceBlueprintAt(wallDef, c, map, out _)), map);
            panel.RefreshCatalogue();
            BuildableOption wall = panel.Catalogue.Options.FirstOrDefault(o => o.CanPlace && o.Stuffs.Count > 1 && o.Size.x == 1 && o.Size.z == 1);
            Assert.IsNotNull(wall, "Precondition: a one-cell option with a choice of stuff: "
                + string.Join(", ", panel.Catalogue.Options.Select(o => o.DefName + "/" + o.Stuffs.Count + (o.CanPlace ? "" : "x"))));
            MaterialCost other = wall.Stuffs.First(s => s.DefName != BuildPanel.DefaultStuff(wall));

            ClickOption(panel, wall.DefName);
            panel.ChooseStuff(other.DefName);
            Assert.AreEqual(other.DefName, panel.Stuff);
            StringAssert.Contains(other.Label, panel.ShownDetail[1], "The cost names the stuff chosen.");

            MapViewSnapshot s = MapViewSnapshot.Capture();
            MapCommandResult placed = null;
            Vector3Int at = default;
            for (int z = s.SizeZ / 2; z < s.SizeZ && (placed == null || !placed.Changed); z++)
            {
                for (int x = s.SizeX / 2; x < s.SizeX && (placed == null || !placed.Changed); x++)
                {
                    at = new Vector3Int(x, 0, z);
                    placed = panel.ClickCell(at);
                }
            }
            Assert.IsTrue(placed != null && placed.Changed, "No cell would take a wall: " + placed?.Reason);
            // The map view does not carry a blueprint's stuff (a core request), so the blueprint itself is read.
            SimWorld.Map.Map interior = Find.God.Attention.FocusedSettlement.InteriorMap;
            Blueprint blueprint = interior.thingGrid.ThingsListAt(new IntVec3(at.x, 0, at.z)).OfType<Blueprint>().Single();
            Assert.AreEqual(other.DefName, blueprint.stuffToUse?.defName, "PlaceBlueprint was handed the stuff on screen.");
        }

        [Test]
        public void AGreyedOptionPlacesNothingAndSaysTheCoresReasonAndResearch()
        {
            UiShell shell = _world.StartedShell(out int _);
            BuildPanel panel = shell.BuildPanel;
            panel.RefreshCatalogue();
            BuildableOption locked = panel.Catalogue.Options.FirstOrDefault(o => !o.CanPlace);
            if (locked == null) Assert.Inconclusive("Every option of this era is researched already.");

            ClickOption(panel, locked.DefName);
            Assert.IsFalse(panel.Active, "Nothing is placed for an option still to be researched.");
            Assert.IsFalse(UiSelection.Pending.HasValue);
            Assert.AreEqual(locked.Reason, panel.ShownFeedback, "The core's sentence, verbatim.");
            Assert.AreEqual(BuildPanel.NeedsText(locked), panel.ShownDetail.Last());
            Assert.AreEqual(BuildPanel.CostText(locked, BuildPanel.DefaultStuff(locked)), panel.ShownDetail[1], "Its cost, of its default stuff.");
            Assert.IsEmpty(panel.ShownStuffs, "No stuff to choose for what cannot be placed.");
            StringAssert.Contains(locked.ResearchNeeded[0], panel.ShownDetail.Last());

            MapCommandResult refused = MapCommands.PlaceBlueprint(locked.DefName, new IntVec3(1, 0, 1));
            Assert.AreEqual(locked.Reason, refused.Reason, "The same reason the command refuses with.");

            BuildableOption open = panel.Catalogue.Options.First(o => o.CanPlace);
            ClickOption(panel, open.DefName);
            Assert.AreEqual(BuildMode.Place, panel.Mode);
            Assert.IsNull(panel.ShownFeedback, "The greyed option's refusal does not stay under the next choice.");
        }

        [Test]
        public void ACostSaysWhatIsShort()
        {
            Assert.AreEqual("Wood 25 (have 377)", BuildPanel.MaterialText("Wood", 25, 377));
            Assert.AreEqual("Granite blocks 5 (only 3)", BuildPanel.MaterialText("Granite blocks", 5, 3));

            BuildableOption hut = Option("StorageHut", "Storage hut", 1, 1, null, true, null, new string[0],
                new[] { Cost("WoodLog", "Wood", 25, 10) }, 0, new MaterialCost[0], null);
            Assert.AreEqual("Cost: Wood 25 (only 10)", BuildPanel.CostText(hut, null));
            Assert.IsTrue(BuildPanel.Short(hut, null));

            BuildableOption bed = Option("Bed", "Bed", 1, 2, "BronzeAge", true, null, new string[0], new MaterialCost[0], 8,
                new[] { Cost("WoodLog", "Wood", 8, 377), Cost("Bronze", "Bronze", 8, 0) }, "WoodLog");
            Assert.AreEqual("Bed, 1 x 2  ·  Bronze age", BuildPanel.TitleText(bed));
            Assert.AreEqual("Cost: Wood 8 (have 377)", BuildPanel.CostText(bed, "WoodLog"));
            Assert.AreEqual("Cost: Bronze 8 (only 0)", BuildPanel.CostText(bed, "Bronze"));
            Assert.IsFalse(BuildPanel.Short(bed, "WoodLog"));
            Assert.AreEqual("WoodLog", BuildPanel.DefaultStuff(bed));
        }

        // ---- a click resolves to its building ----

        [Test]
        public void AClickInsideABuildingNamesItsRoleSizeAndWhetherItIsFinished()
        {
            UiShell shell = _world.StartedShell(out int _);
            Settle();
            SettlementBuildings buildings = MapViewSnapshot.CaptureBuildings();
            BuildingView b = buildings.Buildings.First(v => v.Role == BuildingRole.Hall);
            IntVec3 c = b.Cells[b.Cells.Count / 2];
            Assert.AreSame(b, buildings.BuildingAt(c), "Precondition: the core resolves the cell to it.");

            UiSelection.SelectedCell = new Vector3Int(c.x, 0, c.z);
            shell.RefreshInspector();

            string title = char.ToUpperInvariant(b.Label[0]) + b.Label.Substring(1);
            Assert.AreEqual(title, shell.Inspector.ShownTitle, "Titled by the building, not by what stands on the cell.");
            List<string> lines = shell.Inspector.ShownLines.Select(l => l.Text).ToList();
            CollectionAssert.Contains(lines, "Size: " + CellInspector.SizeText(b));
            CollectionAssert.Contains(lines, b.IsComplete ? "Finished" : "Under construction");
            if (!string.Equals(b.RoleLabel, b.Label, StringComparison.OrdinalIgnoreCase)) CollectionAssert.Contains(lines, "Kind: " + b.RoleLabel);
            Assert.AreEqual(1, shell.Inspector.ShownLines.Count(l => l.Heading && l.Text == title), "Named once.");
        }

        [Test]
        public void TheHallIsNamedByTheCoreFromAnyCellOfItWithItsBedsInside()
        {
            _world.StartedShell(out int _);
            Settle();
            SettlementBuildings buildings = MapViewSnapshot.CaptureBuildings();
            BuildingView hall = buildings.Buildings.Single(v => v.Role == BuildingRole.Hall);
            MapViewSnapshot s = MapViewSnapshot.Capture();

            // A corner of its ring (a wall, not a floor cell) and a floor cell both resolve to it.
            foreach (IntVec3 c in new[] { hall.BoundsMin, hall.Cells[hall.Cells.Count / 2] })
            {
                var lines = new List<InspectorLine>();
                CellInspector.Describe(s, c.x, c.z, lines, null, null, buildings);
                Assert.AreEqual("Communal hall", CellInspector.PlaceTitle(lines), $"At {c.x},{c.z}: " + string.Join(" | ", lines.Select(l => l.Text)));
                Assert.IsTrue(lines.Any(l => l.Label == "Inside" && l.Value.StartsWith("1 bed", StringComparison.Ordinal)), "Whether it sleeps everyone.");
                Assert.IsTrue(lines.Any(l => l.Text == "Under construction"), "Its ring is only planned.");
                Assert.IsFalse(lines.Any(l => l.Value == "Sleeping hall" || l.Label == "Under this roof"), "The host's own guess is retired.");
            }
        }

        [Test]
        public void ABuildingStandingAloneIsNamedOnceWithItsThingsLines()
        {
            _world.StartedShell(out int _);
            Thing bench = Settle();
            SettlementBuildings buildings = MapViewSnapshot.CaptureBuildings();
            BuildingView b = buildings.Buildings.Single(v => v.ThingId == bench.thingIDNumber);
            Assert.AreEqual(BuildingRole.Bench, b.Role);
            MapViewSnapshot s = MapViewSnapshot.Capture();
            ThingView thing = s.AllThings().First(t => t.ThingId == b.ThingId.Value);

            var lines = new List<InspectorLine>();
            CellInspector.Describe(s, b.BoundsMin.x, b.BoundsMin.z, lines, null, null, buildings);
            Assert.AreEqual(1, lines.Count(l => l.Heading), "The building is the thing: one heading. " + string.Join(" | ", lines.Select(l => l.Text)));
            Assert.AreEqual(char.ToUpperInvariant(b.Label[0]) + b.Label.Substring(1), CellInspector.PlaceTitle(lines), "Named by its own label.");
            Assert.IsTrue(lines.Any(l => l.Label == "Kind" && l.Value == "workbench"));
            if (!string.IsNullOrEmpty(thing.StuffDefName)) Assert.IsTrue(lines.Any(l => l.Label == "Made of"));
        }

        [Test]
        public void ABlueprintSaysWhatItWillBeMadeOf()
        {
            UiShell shell = _world.StartedShell(out int _);
            BuildPanel panel = shell.BuildPanel;
            panel.RefreshCatalogue();
            BuildableOption wall = panel.Catalogue.Options.FirstOrDefault(o => o.CanPlace && o.Stuffs.Count > 0);
            Assert.IsNotNull(wall, "Precondition: something made of stuff may be built.");
            string stuff = wall.Stuffs[wall.Stuffs.Count - 1].DefName;

            MapViewSnapshot before = MapViewSnapshot.Capture();
            IntVec3 placed = IntVec3.Invalid;
            for (int r = 4; r < 40 && placed == IntVec3.Invalid; r++)
            {
                var cell = new IntVec3(before.SizeX / 2 + r, 0, before.SizeZ / 2 + r);
                if (MapCommands.PlaceBlueprint(wall.DefName, cell, default, stuff).Changed) placed = cell;
            }
            Assert.AreNotEqual(IntVec3.Invalid, placed, "Precondition: a blueprint was placed.");

            ThingView blueprint = MapViewSnapshot.Capture().AllThings()
                .First(t => t.Category == ThingCategory.Blueprint && t.Position == placed);
            Assert.AreEqual(stuff, blueprint.StuffDefName, "The core carries the stuff chosen.");
            var lines = new List<InspectorLine>();
            CellInspector.DescribeThing(blueprint, lines);
            Assert.IsTrue(lines.Any(l => l.Label == CellInspector.BlueprintStuffLabel && l.Value == DefLabels.LabelOf(stuff)),
                string.Join(" | ", lines.Select(l => l.Text)));
        }

        [Test]
        public void EachRosterRowSaysWhatWeaponItsCitizenHolds()
        {
            UiShell shell = _world.StartedShell(out int _);
            shell.OpenTab(RegisterTab.Citizens);
            shell.Refresh();
            SettlementRoster roster = GodViewSnapshot.CitizensOf(MapViewSnapshot.Capture().Tile);
            foreach (CitizenLine c in roster.Citizens)
            {
                string expected = c.Weapon == null ? "—" : string.IsNullOrEmpty(c.Weapon.Label) ? c.Weapon.DefName : c.Weapon.Label;
                Assert.AreEqual(expected, RosterPanel.Describe(c).Weapon, c.Name);
            }
            Transform head = shell.Register.Roster.transform.Find("Columns");
            Assert.AreEqual(RosterPanel.WeaponHead, head.Find("Weapon").GetComponent<TextMeshProUGUI>().text);
        }

        [Test]
        public void WithoutTheBuildingsReadAHouseIsStillFoundByItsPlot()
        {
            _world.StartedShell(out int _);
            Settle();
            MapViewSnapshot s = MapViewSnapshot.Capture();
            Assert.Greater(s.Dwellings.Count, 0, "Precondition: a house is planned.");
            DwellingView d = s.Dwellings[0];
            var without = new List<InspectorLine>();
            CellInspector.Describe(s, d.OccupiedMin.x, d.OccupiedMin.z, without);
            var with = new List<InspectorLine>();
            SettlementBuildings buildings = MapViewSnapshot.CaptureBuildings();
            CellInspector.Describe(s, d.OccupiedMin.x, d.OccupiedMin.z, with, null, null, buildings);
            Assert.AreEqual(CellInspector.PlaceTitle(with), CellInspector.PlaceTitle(without), "The same house either way.");
            BuildingView house = buildings.BuildingAt(new IntVec3(d.OccupiedMin.x, 0, d.OccupiedMin.z));
            Assert.AreEqual(BuildingRole.House, house.Role);
            Assert.IsTrue(with.Any(l => l.Label == "Size" && l.Value == CellInspector.SizeText(house)), "A house carries its size too.");
        }

        // ---- natural rock ----

        [Test]
        public void NaturalRockIsShownAsRockWithNoGroundOrCeiling()
        {
            _world.StartedShell(out int _);
            MapViewSnapshot s = MapViewSnapshot.Capture();
            ThingView rock = s.AllThings().FirstOrDefault(t => t.IsNaturalRock);
            if (rock.DefName == null) Assert.Inconclusive("No natural rock on this map.");

            var lines = new List<InspectorLine>();
            CellInspector.Describe(s, rock.Position.x, rock.Position.z, lines, null, null, MapViewSnapshot.CaptureBuildings());
            string all = string.Join(" | ", lines.Select(l => l.Text));
            Assert.IsFalse(lines.Any(l => l.Label == "Ground"), "Under rock the terrain kept under it means nothing: " + all);
            Assert.IsFalse(lines.Any(l => l.Label == "Overhead"), "Nor a ceiling over solid rock: " + all);
            Assert.IsTrue(lines.Any(l => l.Text == "Natural rock" && l.Source == nameof(ThingView.IsNaturalRock)), all);
            Assert.AreEqual(char.ToUpperInvariant(DefLabels.LabelOf(rock.DefName)[0]) + DefLabels.LabelOf(rock.DefName).Substring(1),
                CellInspector.PlaceTitle(lines));
        }

        [Test]
        public void OpenGroundStillSaysItsGround()
        {
            _world.StartedShell(out int _);
            MapViewSnapshot s = MapViewSnapshot.Capture();
            for (int z = 0; z < s.SizeZ; z++)
            {
                for (int x = 0; x < s.SizeX; x++)
                {
                    if (CellInspector.NaturalRockAt(s, x, z)) continue;
                    var lines = new List<InspectorLine>();
                    CellInspector.Describe(s, x, z, lines);
                    Assert.IsTrue(lines.Any(l => l.Label == "Ground"));
                    return;
                }
            }
            Assert.Inconclusive("Rock everywhere.");
        }

        // ---- food in days ----

        [TestCase(34.7f, "34 days")]
        [TestCase(1.2f, "1 day")]
        [TestCase(0.4f, "under a day")]
        [TestCase(0f, "under a day")]
        public void FoodIsCountedInWholeDays(float days, string text)
        {
            Assert.AreEqual(text, StockReadout.DaysText(days));
            Assert.AreEqual(text, StockReadout.FoodText(days, 999f));
        }

        [Test]
        public void WithNobodyToFeedTheFoodLineFallsBackToTheStore()
        {
            Assert.AreEqual("2303", StockReadout.FoodText(null, 2302.8f));
        }

        [Test]
        public void TheStockShowsTheCoresFoodDays()
        {
            UiShell shell = _world.StartedShell(out int _);
            SettlementSummary town = SettlementStatusBar.FindFocused(GodViewSnapshot.Capture());
            Assert.IsTrue(town.FoodDays.HasValue, "Precondition: the founders eat.");
            Assert.AreEqual(StockReadout.FoodLabel + " " + StockReadout.DaysText(town.FoodDays.Value), shell.Stock.ShownLines[0]);
            StringAssert.EndsWith(town.FoodDays.Value >= 2f ? "days" : town.FoodDays.Value >= 1f ? "day" : "a day", shell.Stock.ShownLines[0]);
        }

        // ---- the older layout faults ----

        [Test]
        public void TheDoingColumnKeepsItsRoomBesideTheCitizenPanelAt1280()
        {
            UiShell shell = _world.StartedShell(out int _);
            RectTransform canvas = CanvasFor(shell, 1280f, 720f);
            shell.OpenTab(RegisterTab.Citizens);
            SettlementRoster roster = GodViewSnapshot.CitizensOf(MapViewSnapshot.Capture().Tile);
            shell.ShowCitizen(roster.Citizens[0].ThingId);
            shell.MakeRoomForCitizen();
            shell.Refresh();
            Canvas.ForceUpdateCanvases();

            Transform head = shell.Register.Roster.transform.Find("Columns");
            Rect job = RectIn(canvas, head.Find("Job"));
            Rect health = RectIn(canvas, head.Find("HealthCell"));
            Rect window = RectIn(canvas, shell.Register.transform);
            Assert.GreaterOrEqual(job.width, RosterPanel.MinJobWidth - 0.5f, "Doing is squeezed out.");
            Assert.LessOrEqual(health.xMax, window.xMax + 0.5f, "The last column runs off the window.");
            Assert.IsFalse(window.Overlaps(RectIn(canvas, shell.Citizen.transform)), "The citizen panel is over the window.");
        }

        [Test]
        public void ALongResearchLetterKeepsItsDateClearOfDismiss()
        {
            UiShell shell = _world.StartedShell(out int _);
            RectTransform canvas = CanvasFor(shell, 1280f, 720f);
            int sent = 0;
            foreach (SimWorld.Research.ResearchProjectDef p in DefDatabase<SimWorld.Research.ResearchProjectDef>.AllDefsListForReading)
            {
                if (p.label == null || p.label.Length < 10) continue;
                SimWorld.Research.ResearchFinishedLetter.Send(p, null);
                if (++sent == 5) break;
            }
            shell.OpenTab(RegisterTab.Letters);
            shell.Refresh();
            Canvas.ForceUpdateCanvases();

            Transform rows = shell.Register.Letters.transform.Find("RowsView/Rows");
            Assert.IsNotNull(rows, "Precondition: the letters list.");
            Transform card = rows.Cast<Transform>().FirstOrDefault(t => t.name == "Letter" && t.gameObject.activeSelf);
            Assert.IsNotNull(card, "Precondition: a letter card.");
            Transform top = card.Find("Top");
            Assert.IsNotNull(top, "Precondition: a card's top line.");
            Rect label = RectIn(canvas, top.Find("Label"));
            Rect when = RectIn(canvas, top.Find("When"));
            Rect dismiss = RectIn(canvas, top.Find("Dismiss"));
            Assert.LessOrEqual(label.xMax, when.xMin + 0.5f, "The title runs into the date.");
            Assert.LessOrEqual(when.xMax, dismiss.xMin + 0.5f, "The date runs into Dismiss.");
            Assert.GreaterOrEqual(when.width, TextWidth(top.Find("When")) - 0.5f, "The date is cut.");
        }

        [Test]
        public void AnAlertChipShowsItsWholeLabel()
        {
            UiShell shell = _world.StartedShell(out int _);
            CanvasFor(shell, 1280f, 720f);
            Component chip = ChipLabel(shell);
            if (chip == null) Assert.Inconclusive("No alert up in a new settlement.");
            // A label too long for the chip steps down to MinLabelSize, then wraps to two lines on a taller chip, rather
            // than losing its end ('Citizen needs' twice) or shrinking past legibility (it went to 11 px before).
            Assert.IsFalse((bool)chip.GetType().GetProperty("enableAutoSizing").GetValue(chip), "The strip sizes its labels itself.");
            Assert.GreaterOrEqual(AlertsStrip.MinLabelSize, 14);
            Assert.GreaterOrEqual((float)chip.GetType().GetProperty("fontSize").GetValue(chip), AlertsStrip.MinLabelSize - 0.01f);
        }

        [Test]
        public void TheRecenterButtonStandsClearOfACitizensOrders()
        {
            UiShell shell = _world.StartedShell(out int _);
            RectTransform canvas = CanvasFor(shell, 1280f, 720f);
            MapViewSnapshot s = MapViewSnapshot.Capture();
            SettlementRoster roster = GodViewSnapshot.CitizensOf(s.Tile);
            PawnView citizen = s.Pawns.First(p => roster.Citizens.Any(c => c.ThingId == p.ThingId));
            UiSelection.SelectedCell = new Vector3Int(citizen.Position.x, 0, citizen.Position.z);
            shell.RefreshInspector();
            Assert.IsTrue(shell.Inspector.Orders.gameObject.activeInHierarchy, "Precondition: the orders beside the inspector.");
            Canvas.ForceUpdateCanvases();

            Rect orders = RectIn(canvas, shell.Inspector.Orders.transform);
            Rect recenter = RectIn(canvas, canvas.Find("BottomRight/Recenter"));
            Assert.IsFalse(orders.Overlaps(recenter), $"Back to settlement {recenter} is over the orders {orders}.");
        }

        [TestCase(true, false, false, true)]
        [TestCase(true, false, true, false)]
        [TestCase(true, true, false, false)]
        [TestCase(false, false, false, false)]
        public void TheFirstStepsCardStandsAsideWhileThePlayerReads(bool mapInView, bool done, bool reading, bool shows)
        {
            Assert.AreEqual(shows, FirstSteps.ShowsFor(mapInView, done, reading));
        }

        [Test]
        public void TheFirstStepsCardIsNotOverTheInspector()
        {
            UiShell shell = _world.StartedShell(out int _);
            MapViewSnapshot s = MapViewSnapshot.Capture();
            UiSelection.SelectedCell = new Vector3Int(s.SizeX / 2, 0, s.SizeZ / 2);
            shell.RefreshInspector();
            shell.Refresh();
            Assert.IsTrue(shell.Inspector.gameObject.activeSelf, "Precondition: the inspector is open.");
            Assert.IsFalse(shell.FirstSteps.gameObject.activeSelf, "The card came back over the inspector.");
        }

        // ---- helpers ----

        /// <summary>The settlement a few days on, as the core would have it: its compound planned (the communal hall, its
        /// ring still to build) with one bed in the hall, a house planned on its street, and a butcher's table standing
        /// alone. Returns the table.</summary>
        private static Thing Settle()
        {
            SimWorld.World.Settlement settlement = Find.God.Attention.FocusedSettlement;
            SimWorld.Map.Map map = settlement.InteriorMap;
            if (map.settlementCompound == null) map.settlementCompound = SettlementCompound.TryPlan(map, 6, 40);
            Assert.IsNotNull(map.settlementCompound, "Precondition: a compound fits.");
            // The first rung of houses learned, so the planner lays one on the street (a founding band has none).
            foreach (ResearchProjectDef r in DwellingUtility.Ladder[0].researchPrerequisites)
            {
                if (!r.IsFinished) Find.ResearchManager.FinishProject(r);
            }
            DwellingPlanner.Plan(settlement, map, true);

            ThingDef bedDef = DefDatabase<ThingDef>.GetNamed("Bed");
            ThingDef wood = DefDatabase<ThingDef>.GetNamed("WoodLog");
            IntVec3 bedCell = map.settlementCompound.Interior.Cells.First(c => map.thingGrid.ThingsListAt(c).Count == 0
                && GenConstruct.CanPlaceBlueprintAt(bedDef, c, map, out _));
            Thing bed = ThingMaker.MakeThing(bedDef, bedDef.MadeFromStuff ? wood : null);
            bed.SetFaction(settlement.faction);
            GenSpawn.Spawn(bed, bedCell, map);

            ThingDef tableDef = DefDatabase<ThingDef>.GetNamed("TableButcher");
            CellRect clear = map.settlementCompound.Ring.ExpandedBy(2);
            IntVec3 cell = FreeCell(map, c => map.roofGrid.RoofAt(c) == null && !clear.Contains(c)
                && DwellingUtility.DwellingAt(map, c) == null && GenConstruct.CanPlaceBlueprintAt(tableDef, c, map, out _));
            Thing table = ThingMaker.MakeThing(tableDef, tableDef.MadeFromStuff ? wood : null);
            table.SetFaction(settlement.faction);
            GenSpawn.Spawn(table, cell, map);
            return table;
        }

        /// <summary>The first empty cell, from the map's middle outward along rows, that <paramref name="ok"/> takes.</summary>
        private static IntVec3 FreeCell(SimWorld.Map.Map map, Func<IntVec3, bool> ok)
        {
            for (int z = map.Size.z / 2; z < map.Size.z; z++)
            {
                for (int x = map.Size.x / 2; x < map.Size.x; x++)
                {
                    var c = new IntVec3(x, 0, z);
                    if (map.thingGrid.ThingsListAt(c).Count == 0 && ok(c)) return c;
                }
            }
            Assert.Fail("No free cell.");
            return default;
        }

        private static void ClickOption(BuildPanel panel, string defName)
        {
            UiLever tag = panel.GetComponentsInChildren<UiLever>(true).First(t => t.Lever == Lever.PlaceBlueprint && t.name == defName);
            Component button = tag.GetComponents<Component>().First(c => c.GetType().FullName == "UnityEngine.UI.Button");
            object onClick = button.GetType().GetProperty("onClick").GetValue(button);
            onClick.GetType().GetMethod("Invoke", Type.EmptyTypes).Invoke(onClick, null);
        }

        /// <summary>The first alert chip's label, as a Component (this assembly does not reference UnityEngine.UI).</summary>
        private static Component ChipLabel(UiShell shell)
        {
            if (!shell.Alerts.gameObject.activeSelf) return null;
            foreach (UiLever tag in shell.Alerts.GetComponentsInChildren<UiLever>(false))
            {
                if (tag.Lever != Lever.ViewAlerts || tag.name != "Alert") continue;
                foreach (Component c in tag.GetComponentsInChildren<Component>(true))
                {
                    if (c.GetType().FullName == "TMPro.TextMeshProUGUI") return c;
                }
            }
            return null;
        }

        private static float TextWidth(Transform text)
        {
            Component c = text.GetComponents<Component>().First(x => x.GetType().FullName == "TMPro.TextMeshProUGUI");
            return (float)c.GetType().GetProperty("preferredWidth").GetValue(c);
        }

        private static MaterialCost Cost(string defName, string label, int count, int held) =>
            (MaterialCost)Activator.CreateInstance(typeof(MaterialCost), BindingFlags.Instance | BindingFlags.NonPublic, null,
                new object[] { defName, label, count, held }, null);

        private static BuildableOption Option(string defName, string label, int x, int z, string era, bool canPlace, string reason,
            string[] research, MaterialCost[] cost, int stuffCount, MaterialCost[] stuffs, string defaultStuff) =>
            (BuildableOption)Activator.CreateInstance(typeof(BuildableOption), BindingFlags.Instance | BindingFlags.NonPublic, null,
                new object[]
                {
                    defName, label, null, new IntVec2(x, z), era, era != null ? "Bronze age" : null, canPlace, reason,
                    research, cost, stuffCount, stuffs, defaultStuff,
                }, null);

        /// <summary>The shell's canvas at a screen size, as <c>UiPlayableTests</c> sizes it.</summary>
        private static RectTransform CanvasFor(UiShell shell, float screenWidth, float screenHeight)
        {
            Canvas canvas = shell.GetComponentInChildren<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            Vector2 reference = UiStyle.ReferenceResolution;
            float scale = Mathf.Sqrt(screenWidth / reference.x * (screenHeight / reference.y));
            var rect = (RectTransform)canvas.transform;
            rect.sizeDelta = new Vector2(screenWidth, screenHeight) / scale;
            return rect;
        }

        private static Rect RectIn(RectTransform space, Transform panel)
        {
            var corners = new Vector3[4];
            ((RectTransform)panel).GetWorldCorners(corners);
            Vector3 min = space.InverseTransformPoint(corners[0]);
            Vector3 max = space.InverseTransformPoint(corners[2]);
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }
    }
}
