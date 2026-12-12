using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using NUnit.Framework;
using SimWorld.Defs;
using SimWorld.God.View;
using SimWorld.Map;
using SimWorld.Map.View;
using SimWorld.Things;
using SimWorld.Sim;
using SimWorldHost.UI;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// The playable layer's promises: the inspector shows only what the map views carry, the time controls
    /// touch nothing but the pacer, and every button in the shell names a real seam call (§9's lever test).
    /// The inspector is on screen only while a cell is selected and is re-read every two seconds, and the
    /// right column stacks Edicts over Build without either covering the other.
    /// EditMode has no world, so <see cref="MapViewSnapshot.Capture()"/> is absent here; the field check
    /// runs on blank views instead. This assembly does not reference UnityEngine.UI, so buttons are found
    /// and clicked by reflection.
    /// </summary>
    public sealed class UiPlayableTests
    {
        private const string ButtonTypeName = "UnityEngine.UI.Button";

        /// <summary>Reference pixels of edict rows that must stay in view beside Build at its tallest, on the
        /// smaller reference screen: about five refused rows. One column of Build buttons left 145. 225 since the
        /// dusk round (2026-12-06): the top cards are 20 px taller than the old bar, and the build column (with the
        /// edicts drawer) is opened on demand from the dock rather than standing over the map all the time; about
        /// four and a half rows.</summary>
        private const float MinimumEdictRowsHeight = 225f;

        private readonly List<GameObject> _created = new List<GameObject>();

        [SetUp]
        public void SetUp()
        {
            CoreContentBootstrap.EnsureLoaded();
            UiSelection.SelectedCell = null;
            UiSelection.Pending = null;
        }

        [TearDown]
        public void TearDown()
        {
            UiSelection.SelectedCell = null;
            UiSelection.Pending = null;
            foreach (GameObject go in _created) Object.DestroyImmediate(go);
            _created.Clear();
        }

        // ---- cell picking ----

        [TestCase(3.5f, 7.2f, 3, 7)]
        [TestCase(0.01f, 0.99f, 0, 0)]
        [TestCase(199.9f, 0.5f, 199, 0)]
        [TestCase(-0.5f, 4f, -1, 4)]
        public void AStraightDownRayPicksTheCellItLandsIn(float x, float z, int cellX, int cellZ)
        {
            var ray = new Ray(new Vector3(x, 50f, z), Vector3.down);
            Assert.IsTrue(CellInspector.TryCellAt(ray, out Vector2Int cell));
            Assert.AreEqual(new Vector2Int(cellX, cellZ), cell);
        }

        [Test]
        public void TheIsoCameraRayThroughAGroundPointPicksThatPointsCell()
        {
            // The camera's own framing (IsoCamera.Apply): rotation fixed, position back along the view axis.
            Quaternion rotation = Quaternion.Euler(IsoCamera.Pitch, IsoCamera.Yaw, 0f);
            var ground = new Vector3(12.3f, 0f, 40.9f);
            Vector3 forward = rotation * Vector3.forward;
            var ray = new Ray(ground - forward * IsoCamera.CameraDistance, forward);

            Assert.IsTrue(CellInspector.TryCellAt(ray, out Vector2Int cell));
            Assert.AreEqual(new Vector2Int(12, 40), cell);
        }

        [Test]
        public void ARayThatNeverReachesTheGroundPicksNothing()
        {
            Assert.IsFalse(CellInspector.TryCellAt(new Ray(new Vector3(5f, 10f, 5f), Vector3.up), out _));
            Assert.IsFalse(CellInspector.TryCellAt(new Ray(new Vector3(5f, 10f, 5f), Vector3.right), out _));
        }

        // ---- the inspector shows only what the snapshot carries ----

        [Test]
        public void WithNoMapTheInspectorShowsTheAbsenceReasonVerbatimAndNothingElse()
        {
            MapViewSnapshot snapshot = MapViewSnapshot.Capture();
            Assert.IsFalse(snapshot.HasMap, "Precondition: no world in EditMode.");

            CellInspector inspector = NewComponent<CellInspector>();
            inspector.Render(snapshot, 4, 5);

            Assert.AreEqual(1, inspector.ShownLines.Count);
            Assert.AreEqual(snapshot.AbsenceReason, inspector.ShownLines[0].Text,
                "The core's sentence, character for character.");
        }

        [Test]
        public void EveryThingLineIsReadFromAThingViewProperty()
        {
            var lines = new List<InspectorLine>();
            CellInspector.DescribeThing(default(ThingView), lines);

            Assert.IsNotEmpty(lines);
            AssertSourcedFrom(typeof(ThingView), lines);
        }

        [Test]
        public void EveryPawnLineIsReadFromAPawnViewProperty()
        {
            // PawnView's constructor is internal; a blank instance is enough to walk the formatting.
            var blank = (PawnView)FormatterServices.GetUninitializedObject(typeof(PawnView));
            var lines = new List<InspectorLine>();
            CellInspector.DescribePawn(blank, lines);

            Assert.IsNotEmpty(lines);
            AssertSourcedFrom(typeof(PawnView), lines);
        }

        // ---- houses, room air, hearths and coolers (REQ 007) ----

        /// <summary>A <see cref="DwellingView"/> as the core would hand it; its constructor is internal.</summary>
        private static DwellingView House(string label, bool complete, int bedsStanding, int bedsPlanned, string household,
            float? indoor) =>
            House(label, complete, bedsStanding, bedsPlanned, household, indoor, 1, null, -1, 0f, 1f, false, false, "None", null, null);

        private static DwellingView House(string label, bool complete, int bedsStanding, int bedsPlanned, string household,
            float? indoor, int id, string era, int builtTick, float ageYears, float condition, bool obsolete, bool heritage,
            string renewal, int? replacedBy, int? replaces) =>
            (DwellingView)Activator.CreateInstance(typeof(DwellingView), BindingFlags.NonPublic | BindingFlags.Instance, null,
                new object[]
                {
                    "House_Meso", label, 1, new IntVec3(10, 0, 20), new IntVec2(5, 4), Rot4.North, complete, bedsStanding,
                    bedsPlanned, household == null ? (int?)null : 7, household, indoor, "RoofEarth",
                    id, era, builtTick, ageYears, condition, obsolete, heritage, renewal, replacedBy, replaces,
                }, CultureInfo.InvariantCulture);

        private static ThingView Thing(string defName, bool? switchedOn, float fuel) =>
            (ThingView)Activator.CreateInstance(typeof(ThingView), BindingFlags.NonPublic | BindingFlags.Instance, null,
                new object[]
                {
                    1, defName, null, new IntVec3(3, 0, 3), Rot4.North, new IntVec3(3, 0, 3), new IntVec2(1, 1), 1,
                    ThingCategory.Building, AltitudeLayer.Building, 1f, 0f, 1f, switchedOn, fuel, false,
                }, CultureInfo.InvariantCulture);

        [Test]
        public void AFinishedHouseShowsItsRungHouseholdBedsAndTheAirInsideAgainstOutside()
        {
            var lines = new List<InspectorLine>();
            CellInspector.DescribeDwelling(House("pit house", true, 3, 3, "Ash household", 18.4f), 34.2f, lines);

            CollectionAssert.AreEqual(
                new[] { "Pit house", "Household: Ash household", "Beds: 3 of 3 built", "Air: 18 \u00B0C inside, 34 \u00B0C outside" },
                lines.ConvertAll(l => l.Text));
            Assert.IsTrue(lines[0].Heading);
            AssertSourcedFrom(typeof(DwellingView), lines);
        }

        [Test]
        public void AHouseGoingUpIsVacantUnderConstructionAndHasNoAirOfItsOwn()
        {
            var lines = new List<InspectorLine>();
            CellInspector.DescribeDwelling(House("windbreak hut", false, 1, 4, null, null), 30f, lines);

            CollectionAssert.AreEqual(
                new[] { "Windbreak hut", "Household: vacant", "Under construction", "Beds: 1 of 4 built" },
                lines.ConvertAll(l => l.Text));
            AssertSourcedFrom(typeof(DwellingView), lines);
        }

        [Test]
        public void AFinishedHouseOpenToTheOutdoorsSaysSo()
        {
            var lines = new List<InspectorLine>();
            CellInspector.DescribeDwelling(House("longhouse", true, 6, 6, "Birch household", null), -3.6f, lines);
            Assert.AreEqual("Air: open to the outdoors, -4 \u00B0C", lines[lines.Count - 1].Text);
        }

        [Test]
        public void AnOldHouseSaysItsEraAgeWallsAndWhatIsReplacingIt()
        {
            DwellingView old = House("pit house", true, 3, 3, "Ash household", 18f, 4, "SticksAndStones", 1200, 2.7f, 0.634f,
                obsolete: true, heritage: false, renewal: "Underway", replacedBy: 9, replaces: null);
            DwellingView next = House("longhouse", false, 0, 6, null, null, 9, "Agrarian", -1, 0f, 1f,
                obsolete: false, heritage: false, renewal: "None", replacedBy: null, replaces: 4);
            var all = new List<DwellingView> { old, next };

            var lines = new List<InspectorLine>();
            CellInspector.DescribeRenewal(old, all, lines);
            CollectionAssert.AreEqual(
                new[]
                {
                    "Era: " + DefLabels.LabelOf("SticksAndStones"),
                    "Age: 2 years",
                    "Walls: 63%",
                    "An older form: the town will rebuild it in time",
                    "Renewal: a longhouse is going up to replace it; the household stays until it is done",
                },
                lines.ConvertAll(l => l.Text));
            AssertSourcedFrom(typeof(DwellingView), lines);

            lines.Clear();
            CellInspector.DescribeRenewal(next, all, lines);
            CollectionAssert.AreEqual(
                new[] { "Era: " + DefLabels.LabelOf("Agrarian"), "Replaces: the old pit house" },
                lines.ConvertAll(l => l.Text),
                "A house going up has no age or walls yet.");
        }

        [Test]
        public void AHeritageHouseSaysItIsKeptNotThatItIsOld()
        {
            DwellingView kept = House("pit house", true, 3, 3, "Ash household", 18f, 4, "SticksAndStones", 1200, 1.2f, 0.9f,
                obsolete: true, heritage: true, renewal: "None", replacedBy: null, replaces: null);
            var lines = new List<InspectorLine>();
            CellInspector.DescribeRenewal(kept, null, lines);
            CollectionAssert.Contains(lines.ConvertAll(l => l.Text), "Kept as heritage: repaired as it is, never rebuilt");
            CollectionAssert.DoesNotContain(lines.ConvertAll(l => l.Text), "An older form: the town will rebuild it in time");
            Assert.AreEqual("Let it be rebuilt", CellInspector.HeritageLabel(true));
            Assert.AreEqual("Keep as heritage", CellInspector.HeritageLabel(false));
        }

        [TestCase(0f, "under a year")]
        [TestCase(0.99f, "under a year")]
        [TestCase(1.5f, "1 year")]
        [TestCase(7.2f, "7 years")]
        public void AHousesAgeIsInWholeYears(float years, string expected)
        {
            Assert.AreEqual(expected, CellInspector.AgeText(years));
        }

        [TestCase("None", "longhouse", null)]
        [TestCase("Planned", "longhouse", "a longhouse is planned to replace it")]
        [TestCase("Underway", null, "a new house is going up to replace it; the household stays until it is done")]
        [TestCase("Replaced", "town house", "replaced by a town house; it is coming down")]
        public void TheRenewalStageIsSaidInWords(string stage, string replacement, string expected)
        {
            Assert.AreEqual(expected, CellInspector.RenewalText(stage, replacement));
        }

        [Test]
        public void TheHeritageControlNeedsAHouseToAct()
        {
            Assert.IsNull(CellInspector.HouseThingId(MapViewSnapshot.Capture(), null));
            var shell = NewShell();
            Assert.IsTrue(shell.Inspector.GetComponentsInChildren<UiLever>(true).Any(l => l.Lever == Lever.SetHeritage),
                "The heritage control is tagged with its lever.");
            Assert.IsNull(shell.Inspector.ShownHeritage, "No house selected, no heritage control.");
        }

        [Test]
        public void RoomAirIsShownIndoorsOnly()
        {
            var lines = new List<InspectorLine>();
            CellInspector.DescribeRoomAir(Temperature(21f, 30, 35f), lines);
            CellInspector.DescribeRoomAir(Temperature(null, 0, 35f), lines);
            CellInspector.DescribeRoomAir(null, lines);

            Assert.AreEqual(1, lines.Count, "under the open sky the outdoor air alone decides nothing about the cell");
            Assert.AreEqual("Room air: 21 \u00B0C inside, 35 \u00B0C outside, 30 cells", lines[0].Text);
            AssertSourcedFrom(typeof(CellTemperatureView), lines);
        }

        private static CellTemperatureView Temperature(float? room, int cells, float outdoor) =>
            (CellTemperatureView)Activator.CreateInstance(typeof(CellTemperatureView), BindingFlags.NonPublic | BindingFlags.Instance, null,
                new object[] { true, null, new IntVec3(1, 0, 1), room, cells, outdoor }, CultureInfo.InvariantCulture);

        [TestCase(true, 0.42f, "on", "42%")]
        [TestCase(false, 0f, "off", "out")]
        public void AHearthOrCoolerShowsItsSwitchAndFuel(bool on, float fuel, string switched, string fuelText)
        {
            var lines = new List<InspectorLine>();
            CellInspector.DescribeThing(Thing("Campfire", on, fuel), lines);

            Assert.AreEqual(1, lines.FindAll(l => l.Text == "Switched: " + switched).Count);
            Assert.AreEqual(1, lines.FindAll(l => l.Text == "Fuel: " + fuelText).Count);
            AssertSourcedFrom(typeof(ThingView), lines);
        }

        [Test]
        public void AThingWithNoSwitchAndNoFuelShowsNeither()
        {
            var lines = new List<InspectorLine>();
            CellInspector.DescribeThing(Thing("Wall", null, -1f), lines);
            Assert.IsFalse(lines.Exists(l => l.Label == "Switched" || l.Label == "Fuel"));
        }

        private static void AssertSourcedFrom(Type view, List<InspectorLine> lines)
        {
            foreach (InspectorLine line in lines)
            {
                Assert.IsNotEmpty(line.Source, $"'{line.Text}' names no source.");
                Assert.IsNotNull(view.GetProperty(line.Source, BindingFlags.Public | BindingFlags.Instance),
                    $"'{line.Text}' claims {view.Name}.{line.Source}, which the seam does not carry.");
            }
        }

        // ---- the inspector follows the selection ----

        [Test]
        public void WithNothingSelectedTheInspectorIsNotOnScreen()
        {
            UiShell shell = NewShell();
            shell.Bind(null, null);
            shell.Refresh();
            Assert.IsFalse(shell.Inspector.gameObject.activeSelf, "Nothing is selected at the start: no empty box.");

            UiSelection.SelectedCell = new Vector3Int(4, 0, 5);
            shell.RefreshInspector();
            Assert.IsTrue(shell.Inspector.gameObject.activeSelf, "A selected cell is shown.");

            // Cleared behind the shell's back, as another lane could: the next refresh takes the box away.
            UiSelection.SelectedCell = null;
            shell.Refresh();
            Assert.IsFalse(shell.Inspector.gameObject.activeSelf, "A null selection must leave no box on screen.");

            UiSelection.SelectedCell = new Vector3Int(4, 0, 5);
            shell.RefreshInspector();
            shell.ClearSelection();
            Assert.IsFalse(shell.Inspector.gameObject.activeSelf, "Escape or a click off the map hides it at once.");
        }

        [Test]
        public void ASelectedCellIsReReadEveryTwoSeconds()
        {
            UiShell shell = NewShell();
            shell.Bind(null, null);
            Assert.AreEqual(2f, shell.InspectorRefreshSeconds);

            UiSelection.SelectedCell = new Vector3Int(4, 0, 5);
            float read = Time.unscaledTime;
            shell.RefreshInspector();
            Assert.AreEqual(new Vector2Int(4, 5), shell.Inspector.ShownCell);

            // EditMode has no world to move on, so the selection moves instead, without a render: the panel
            // is now stale, and must stay so until the interval is up and not a moment longer.
            UiSelection.SelectedCell = new Vector3Int(6, 0, 7);
            shell.Tick(read + shell.InspectorRefreshSeconds - 0.1f);
            Assert.AreEqual(new Vector2Int(4, 5), shell.Inspector.ShownCell, "Re-read before it was due.");

            shell.Tick(read + shell.InspectorRefreshSeconds);
            Assert.AreEqual(new Vector2Int(6, 7), shell.Inspector.ShownCell, "Not re-read when it was due.");
        }

        [Test]
        public void AChangeOfMapClearsTheSelectionAndAnyPlacement()
        {
            UiShell shell = NewShell();
            shell.Bind(null, null);

            // EditMode has no world, so the session under the shell starts as 0, "no map".
            UiSelection.SelectedCell = new Vector3Int(4, 0, 5);
            shell.RefreshInspector();
            shell.BuildPanel.BeginPlacement("Bed");
            Assert.IsTrue(shell.Inspector.gameObject.activeSelf && UiSelection.Pending.HasValue,
                "Precondition: a cell is inspected and a placement is under way.");

            shell.FollowMap(0L);
            Assert.IsTrue(UiSelection.SelectedCell.HasValue && UiSelection.Pending.HasValue,
                "The same map again: nothing is disturbed.");

            // New game, Load or another settlement opened: the seam reports a session the shell has not seen.
            shell.FollowMap(7L);
            Assert.IsFalse(UiSelection.SelectedCell.HasValue, "A cell picked on the old map is not a selection on the new one.");
            Assert.IsFalse(shell.Inspector.gameObject.activeSelf, "And its inspector goes with it.");
            Assert.IsFalse(UiSelection.Pending.HasValue, "Nor is a placement begun on the old map.");
            Assert.IsFalse(shell.BuildPanel.Active);

            // Refresh is what asks the seam. Here it answers "no map" (0), which is not session 7 either.
            UiSelection.SelectedCell = new Vector3Int(1, 0, 1);
            shell.Inspector.gameObject.SetActive(true);
            shell.Refresh();
            Assert.IsFalse(UiSelection.SelectedCell.HasValue, "Refresh did not follow the map the seam reports.");
            Assert.IsFalse(shell.Inspector.gameObject.activeSelf);
        }

        // ---- the right column: Edicts above, Build below, never one over the other ----

        [TestCase(1280f, 720f)]
        [TestCase(1176f, 591f)]
        public void EdictsSitAboveBuildWithoutOverlapAndTheRowsScroll(float screenWidth, float screenHeight)
        {
            UiShell shell = NewShell();
            RectTransform canvas = CanvasFor(shell, screenWidth, screenHeight);
            shell.SetBuildOpen(true); // the dock's Build

            // As in play with a settlement open: both panels shown, the edicts the content's own list.
            shell.Edicts.Render(GodViewSnapshot.Capture().Edicts);
            // The drawer open, every era's edicts listed: the panel at its tallest.
            shell.Edicts.SetOpen(true);
            shell.Edicts.ShowOtherEras(true);
            Assert.IsTrue(shell.Edicts.gameObject.activeInHierarchy && shell.BuildPanel.gameObject.activeInHierarchy,
                "Precondition: both panels are on screen.");
            AssertRightColumn(shell, canvas);

            // Build at its tallest: a placement under way and a refusal on screen. Edicts gives way.
            shell.BuildPanel.BeginPlacement("WallSandstone");
            shell.BuildPanel.ClickCell(new Vector3Int(1, 0, 1));
            Assert.IsNotEmpty(shell.BuildPanel.ShownFeedback, "Precondition: with no map the core refuses, in words.");
            AssertRightColumn(shell, canvas);
        }

        private static void AssertRightColumn(UiShell shell, RectTransform canvas)
        {
            Canvas.ForceUpdateCanvases();

            Rect edicts = RectIn(canvas, shell.Edicts.transform);
            Rect build = RectIn(canvas, shell.BuildPanel.transform);
            Rect statusBar = RectIn(canvas, shell.StatusBar.transform);

            Assert.Greater(build.height, 0f, "Build has no height: the layout did not run.");
            Assert.IsFalse(edicts.Overlaps(build), $"Edicts {edicts} and Build {build} overlap.");
            Assert.GreaterOrEqual(edicts.yMin, build.yMax, "Edicts is above Build.");
            Assert.LessOrEqual(edicts.yMax, statusBar.yMin, "Edicts starts under the status bar.");
            Assert.GreaterOrEqual(build.yMin, canvas.rect.yMin, "Build ends on the screen.");
            Assert.AreEqual(edicts.xMax, build.xMax, 0.01f, "One column: both against the same right edge.");

            // The rows do not fit what Build leaves, so they scroll inside the panel instead of growing it.
            var view = (RectTransform)shell.Edicts.transform.Find("Fill/RowsView");
            var rows = (RectTransform)view.Find("Rows");
            Rect viewRect = RectIn(canvas, view);
            Assert.Greater(viewRect.height, 0f, "No room left for a single row.");
            Assert.GreaterOrEqual(viewRect.yMin, edicts.yMin, "The rows' view stays inside the panel.");
            Assert.Greater(rows.rect.height, viewRect.height, "Precondition: the content's edicts do not all fit.");

            Component scroll = view.GetComponent("ScrollRect");
            Assert.IsTrue(scroll != null, "Rows that do not fit must scroll.");
            scroll.GetType().GetProperty("verticalNormalizedPosition").SetValue(scroll, 0f);
            Assert.AreEqual(viewRect.yMin, RectIn(canvas, rows).yMin, 0.5f, "Scrolled to the end, the last row is in view.");
            scroll.GetType().GetProperty("verticalNormalizedPosition").SetValue(scroll, 1f);
            Assert.AreEqual(viewRect.yMax, RectIn(canvas, rows).yMax, 0.5f, "Scrolled back, the first row is in view.");

            // Clipped rows say so: a bar down the right edge, its handle shorter than its track, clear of the rows.
            Transform bar = view.Find("Scrollbar");
            Assert.IsTrue(bar != null && bar.gameObject.activeInHierarchy, "Rows are clipped and nothing on screen says so.");
            Rect track = RectIn(canvas, bar);
            Rect handle = RectIn(canvas, bar.Find("Handle"));
            Assert.AreEqual(viewRect.height, track.height, 0.5f, "The bar runs the height of the rows' view.");
            Assert.Less(handle.height, track.height, "The handle is the share of the rows in view, so less than the track.");
            Assert.Greater(handle.height, 0f);
            Assert.LessOrEqual(RectIn(canvas, rows).xMax, track.xMin, "The rows run under the bar.");

            // Build's options are two to a row in each group, in the catalogue's order, so Edicts has the room.
            Transform options = shell.BuildPanel.transform.Find("Fill/BuildSection/RowsView/Buildables");
            if (options.gameObject.activeInHierarchy)
            {
                for (int i = 1; i < options.childCount; i += 2) AssertTwoPerRow(canvas, options.GetChild(i), options.GetChild(i).childCount);
            }
            Transform tabs = shell.BuildPanel.transform.Find("Fill/Tabs");
            Assert.AreEqual(Enum.GetValues(typeof(BuildSection)).Length, tabs.childCount);
            for (int i = 0; i < tabs.childCount; i++)
            {
                Rect tab = RectIn(canvas, tabs.GetChild(i));
                Assert.Greater(tab.height, 10f, $"Tab '{tabs.GetChild(i).name}' has no height, so it is not on screen.");
                Assert.Greater(tab.width, 40f, $"Tab '{tabs.GetChild(i).name}' has no width.");
                if (i > 0) Assert.GreaterOrEqual(tab.xMin, RectIn(canvas, tabs.GetChild(i - 1)).xMax, "Tabs sit side by side.");
            }
            Assert.GreaterOrEqual(viewRect.height, MinimumEdictRowsHeight,
                $"Edicts shows {viewRect.height} of rows beside a Build {build.height} tall.");

            // Each other list, shown in Build's place, is two to a row and leaves Edicts the same room.
            BuildSection was = shell.BuildPanel.Section;
            shell.BuildPanel.ShowSection(BuildSection.Zones);
            Canvas.ForceUpdateCanvases();
            AssertTwoPerRow(canvas, shell.BuildPanel.transform.Find("Fill/ZonesSection/Zones"), 1 + BuildPanel.Crops.Length + 1);
            AssertTwoPerRow(canvas, shell.BuildPanel.transform.Find("Fill/ZonesSection/Goods"), BuildPanel.GoodsGroups.Length + 1);
            float zonesView = RectIn(canvas, view).height;
            Assert.GreaterOrEqual(zonesView, MinimumEdictRowsHeight,
                $"Edicts shows {zonesView} of rows beside the Zones list, {RectIn(canvas, shell.BuildPanel.transform).height} tall.");

            foreach ((BuildSection section, string list, int count) in new[]
            {
                (BuildSection.Areas, "Fill/AreasSection/Areas", 4),
                (BuildSection.Care, "Fill/RulesSection/MedicalCare", BuildPanel.MedicalCareOptions.Length),
                (BuildSection.Care, "Fill/RulesSection/Initiatives", BuildPanel.Initiatives.Length),
                (BuildSection.Mark, "Fill/MarkSection/Marks", BuildPanel.Designations.Length + 1),
            })
            {
                shell.BuildPanel.ShowSection(section);
                Canvas.ForceUpdateCanvases();
                AssertTwoPerRow(canvas, shell.BuildPanel.transform.Find(list), count);
                float shown = RectIn(canvas, view).height;
                Assert.GreaterOrEqual(shown, MinimumEdictRowsHeight,
                    $"Edicts shows {shown} of rows beside the {section} list, {RectIn(canvas, shell.BuildPanel.transform).height} tall.");
            }
            shell.BuildPanel.ShowSection(was);
        }

        private static void AssertTwoPerRow(RectTransform canvas, Transform list, int expected)
        {
            Assert.AreEqual(expected, list.childCount);
            Rect panel = RectIn(canvas, list);
            for (int i = 0; i < list.childCount; i++)
            {
                Rect entry = RectIn(canvas, list.GetChild(i));
                Assert.IsTrue(entry.xMin >= panel.xMin && entry.xMax <= panel.xMax, $"'{list.GetChild(i).name}' runs off the panel.");
                if (i % 2 == 0) continue;

                Rect left = RectIn(canvas, list.GetChild(i - 1));
                Assert.AreEqual(left.yMin, entry.yMin, 0.01f, $"'{list.GetChild(i).name}' is not beside the entry before it.");
                Assert.Greater(entry.xMin, left.xMax, $"'{list.GetChild(i).name}' is not to the right of the entry before it.");
            }
            if (list.childCount > 2)
                Assert.Less(RectIn(canvas, list.GetChild(2)).yMax, RectIn(canvas, list.GetChild(0)).yMin, "The third entry starts a new row.");
        }

        /// <summary>The shell's canvas, sized as its scaler sizes it on a screen of that many pixels. EditMode
        /// cannot resize the Game view, so the canvas is taken off the screen and given the size directly:
        /// the scaler matches width and height at 0.5, the geometric mean of the two ratios.</summary>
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

        /// <summary><paramref name="panel"/>'s rect in <paramref name="space"/>'s own coordinates.</summary>
        private static Rect RectIn(RectTransform space, Transform panel)
        {
            var corners = new Vector3[4];
            ((RectTransform)panel).GetWorldCorners(corners);
            Vector3 min = space.InverseTransformPoint(corners[0]);
            Vector3 max = space.InverseTransformPoint(corners[2]);
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        // ---- time controls touch only the pacer ----

        [Test]
        public void TimeControlsChangeOnlyThePacer()
        {
            var pacer = new FakePacer { TicksPerSecond = 30f };
            TimeControls time = NewComponent<TimeControls>();
            time.Bind(pacer);

            int ticksBefore = GodViewSnapshot.Capture().TicksGame;
            TimeSpeed speedBefore = Find.TickManager.CurTimeSpeed;

            Click(time.gameObject, Lever.TickRate, index: 2);
            Assert.AreEqual(180f, pacer.TicksPerSecond, 1e-4f, "Speed 3 is six times the base rate.");
            Assert.IsFalse(pacer.Paused);
            Assert.AreEqual("Speed 3", time.ShownState);

            Click(time.gameObject, Lever.Pause, index: 0);
            Assert.IsTrue(pacer.Paused);
            Assert.AreEqual("Paused", time.ShownState);

            Click(time.gameObject, Lever.TickRate, index: 0);
            Assert.AreEqual(30f, pacer.TicksPerSecond, 1e-4f);
            Assert.IsFalse(pacer.Paused, "Choosing a speed resumes.");
            Assert.AreEqual("Speed 1", time.StateLabel);

            Assert.AreEqual(ticksBefore, GodViewSnapshot.Capture().TicksGame, "No tick may run from the UI.");
            Assert.AreEqual(speedBefore, Find.TickManager.CurTimeSpeed, "The core's own clock speed is not touched.");
            Assert.Greater(pacer.Writes, 0);
        }

        [Test]
        public void TimeControlsHoldNothingButThePacerAndUi()
        {
            // Structural: a field of any simulation type would be a second route into the core.
            foreach (FieldInfo field in typeof(TimeControls).GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public))
            {
                Type type = field.FieldType.IsArray ? field.FieldType.GetElementType() : field.FieldType;
                bool allowed = type == typeof(ITickPacer)
                    || type.IsPrimitive
                    || (type.Namespace != null && (type.Namespace.StartsWith("UnityEngine", StringComparison.Ordinal) || type.Namespace == "TMPro"));
                Assert.IsTrue(allowed, $"TimeControls.{field.Name} is a {type.FullName}; only the pacer and UI may be held.");
            }
        }

        [Test]
        public void WithNoHarnessTheHarnessControlsAreNotOffered()
        {
            UiShell shell = NewShell();
            shell.Bind(null, null);
            Assert.IsFalse(shell.TimeControls.gameObject.activeSelf);
            Assert.IsFalse(shell.Menu.gameObject.activeSelf);
        }

        // ---- the god-view seam's fields, printed as given ----

        [Test]
        public void WithNoWorldThereIsNoStockPanelAndTheEdictSlotsAreStillShown()
        {
            UiShell shell = NewShell();
            shell.Bind(null, null);
            shell.Refresh();

            GodViewSnapshot snapshot = GodViewSnapshot.Capture();
            Assert.AreEqual(0, snapshot.Settlements.Count, "Precondition: no world in EditMode.");
            Assert.IsFalse(shell.Stock.gameObject.activeSelf, "No settlement, so no stock: nothing rather than an empty box.");
            Assert.IsEmpty(shell.Stock.ShownLines);
            Assert.AreEqual($"Edicts {snapshot.EdictSlotsUsed}/{snapshot.EdictSlotLimit}", shell.Edicts.ShownTitle);
        }

        /// <summary>
        /// A real game, because the fields are empty without one: the bar shows the focused settlement's
        /// own means and the date with its hour, the stock panel prints the seam's lines in the seam's
        /// order with the nutrition figure, and nothing is added up or re-ranked on the way.
        /// </summary>
        [Test]
        public void ASettlementsMeansDateAndStockAreShownAsTheSeamGivesThem()
        {
            Assert.IsNull(Find.CurrentGame, "Precondition: no world in EditMode.");
            try
            {
                var harnessGo = new GameObject("SeamFieldsTest.Harness");
                _created.Add(harnessGo);
                SimHarness harness = harnessGo.AddComponent<SimHarness>();
                harness.StartGame();
                Assert.IsTrue(harness.Running, harness.Status);

                UiShell shell = NewShell();
                shell.Bind(null, null);
                shell.Refresh();

                GodViewSnapshot snapshot = GodViewSnapshot.Capture();
                SettlementSummary town = SettlementStatusBar.FindFocused(snapshot);
                Assert.IsNotNull(town, "Precondition: the harness opened a settlement.");
                Assert.Greater(town.TotalPopulation, 0);

                var culture = System.Globalization.CultureInfo.InvariantCulture;
                string Percent(float f) => Mathf.RoundToInt(Mathf.Clamp01(f) * 100f).ToString(culture) + "%";
                Assert.AreEqual(
                    $"People {town.TotalPopulation}   Food {SettlementStatusBar.FoodStat(town.FoodDays, town.MeanFoodNeed)}   Mood {Percent(town.MeanMood)}   Health {Percent(town.MeanHealth)}",
                    shell.StatusBar.ShownNeeds, "The focused settlement's own means.");
                Assert.AreEqual(snapshot.DateShortLabel, shell.StatusBar.ShownDate);
                StringAssert.EndsWith("h", shell.StatusBar.ShownDate, "The hour is on the date.");

                Assert.Greater(town.Stock.Count, 0, "The founders brought nothing, so this test proved nothing about stock.");
                Assert.IsTrue(shell.Stock.gameObject.activeSelf);

                var expected = new List<string> { StockReadout.FoodLabel + " " + StockReadout.FoodText(town.FoodDays, town.StoredNutrition) };
                int listed = Mathf.Min(StockReadout.MaxLines, town.Stock.Count);
                for (int i = 0; i < listed; i++) expected.Add(town.Stock[i].Label + " " + town.Stock[i].Count.ToString(culture));
                CollectionAssert.AreEqual(expected, shell.Stock.ShownLines, "The seam's lines, in the seam's order.");

                if (town.Stock.Count > listed)
                    Assert.AreEqual(StockReadout.RestText(town.Stock.Count - listed), shell.Stock.ShownRest);
                else
                    Assert.IsNull(shell.Stock.ShownRest);
            }
            finally
            {
                Find.Reset();
            }
        }

        // ---- New game is the same game every time ----

        /// <summary>
        /// Two new games in one process are one game: the same map id (it seeds the wild spawners) and the
        /// same <see cref="SimDigest.Line"/> after the same ticks. Map ids are process-wide and nothing in the
        /// core rewinds them between games, so the harness must.
        /// </summary>
        [Test]
        public void TwoNewGamesInOneProcessAreTheSameGame()
        {
            Assert.IsNull(Find.CurrentGame, "Precondition: no world in EditMode.");
            const int Ticks = 2000;
            try
            {
                var harnessGo = new GameObject("SameGameTest.Harness");
                _created.Add(harnessGo);
                SimHarness harness = harnessGo.AddComponent<SimHarness>();

                var ids = new int[2];
                var digests = new string[2];
                for (int run = 0; run < 2; run++)
                {
                    harness.StartGame();
                    Assert.IsTrue(harness.Running, harness.Status);
                    SimWorld.Map.Map map = OpenMap(harness.OpenTile);
                    for (int i = 0; i < Ticks; i++) Find.TickManager.DoSingleTick();
                    ids[run] = map.uniqueID;
                    digests[run] = SimDigest.Line(map);
                }

                Assert.AreEqual(0, ids[0], "A new game's map is the first map.");
                Assert.AreEqual(ids[0], ids[1], "The second new game's map id.");
                Assert.AreEqual(digests[0], digests[1], "The second new game's digest after " + Ticks + " ticks.");
            }
            finally
            {
                Find.Reset();
            }
        }

        private static SimWorld.Map.Map OpenMap(int tile)
        {
            foreach (SimWorld.World.WorldObject o in Find.World.worldObjects)
                if (o is SimWorld.World.Settlement s && s.tile == tile) return s.InteriorMap;
            Assert.Fail("No settlement on tile " + tile + ".");
            return null;
        }

        // ---- New game puts the camera back on the settlers ----

        /// <summary>
        /// New game replaces the world under a camera the player may have panned anywhere. Like Load, it
        /// puts the camera back on the settlers at the Region band. A real game, twice: the first is the
        /// one being played (the renderer holds its map, as it does in play when the button is pressed),
        /// the second comes from the menu's own button.
        /// </summary>
        [Test]
        public void NewGameReframesTheCameraOnTheSettlers()
        {
            Assert.IsNull(Find.CurrentGame, "Precondition: no world in EditMode.");
            try
            {
                var harnessGo = new GameObject("NewGameTest.Harness");
                _created.Add(harnessGo);
                SimHarness harness = harnessGo.AddComponent<SimHarness>();
                harness.StartGame();
                Assert.IsTrue(harness.Running, harness.Status);

                var rendererGo = new GameObject("NewGameTest.Renderer");
                _created.Add(rendererGo);
                MapRenderer renderer = rendererGo.AddComponent<MapRenderer>();
                CallPrivate(renderer, "Awake");
                CallPrivate(renderer, "Pump");
                Assert.IsTrue(renderer.HasScene, renderer.Status);

                var cameraGo = new GameObject("NewGameTest.Camera", typeof(Camera), typeof(IsoCamera));
                _created.Add(cameraGo);
                IsoCamera camera = cameraGo.GetComponent<IsoCamera>();
                typeof(IsoCamera).GetField("_renderer", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(camera, renderer);

                GameMenu menu = NewComponent<GameMenu>();
                menu.Bind(harness);
                menu.Camera = camera;

                // The player has wandered off to a corner of the map, zoomed in.
                camera.Pivot = new Vector3(5f, 0f, 5f);
                camera.ViewSize = 12f;

                Click(menu.gameObject, Lever.NewGame, 0);
                Assert.IsTrue(harness.Running, harness.Status);

                Vector3 sum = Vector3.zero;
                int settlers = 0;
                foreach (PawnView pawn in MapViewSnapshot.Capture().Pawns)
                {
                    if (pawn.DefName != "Human" || pawn.Dead || pawn.FactionDefName == null) continue;
                    sum += new Vector3(pawn.Position.x + 0.5f, 0f, pawn.Position.z + 0.5f);
                    settlers++;
                }
                Assert.Greater(settlers, 0, "The new game founded nobody, so this test proved nothing.");

                Vector3 centre = sum / settlers;
                Assert.AreEqual(centre.x, camera.Pivot.x, 1e-3f, "Not centred on the settlers.");
                Assert.AreEqual(centre.z, camera.Pivot.z, 1e-3f, "Not centred on the settlers.");
                Assert.AreEqual(60f, camera.ViewSize, 1e-4f, "The Region band, as after a load.");
            }
            finally
            {
                // What the harness does when play ends; EditMode sends it no OnDestroy.
                Find.Reset();
            }
        }

        private static void CallPrivate(object target, string method)
        {
            target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(target, null);
        }

        // ---- the lever test ----

        [Test]
        public void EveryLeverNamesAPublicMemberOfTheSeam()
        {
            foreach (Lever lever in (Lever[])Enum.GetValues(typeof(Lever)))
            {
                (Type type, string member) = UiLever.Target(lever);
                MemberInfo[] found = type.GetMember(member, BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance);
                Assert.IsNotEmpty(found, $"{lever} -> {type.Name}.{member} does not exist.");
            }
        }

        [Test]
        public void EveryButtonInTheShellPassesTheLeverTest()
        {
            UiShell shell = NewShell();
            shell.Bind(new FakePacer { TicksPerSecond = 30f }, null);
            shell.Refresh();

            var seen = new HashSet<Lever>();
            int buttons = 0;
            foreach (Component c in shell.GetComponentsInChildren<Component>(true))
            {
                if (c == null || c.GetType().FullName != ButtonTypeName) continue;
                buttons++;

                UiLever tag = c.GetComponent<UiLever>();
                Assert.IsTrue(tag != null, $"Button '{c.name}' carries no lever: it would be a control with no named path.");
                Assert.DoesNotThrow(() => UiLever.Target(tag.Lever));
                seen.Add(tag.Lever);
            }

            Assert.Greater(buttons, 0, "The shell built no buttons, so this test proved nothing.");
            foreach (Lever expected in new[] { Lever.Pause, Lever.TickRate, Lever.NewGame, Lever.SaveGame, Lever.LoadGame })
            {
                Assert.IsTrue(seen.Contains(expected), $"No button for {expected}.");
            }
        }

        // ---- helpers ----

        private T NewComponent<T>() where T : Component
        {
            var go = new GameObject(typeof(T).Name + "Test", typeof(RectTransform));
            _created.Add(go);
            return go.AddComponent<T>();
        }

        private UiShell NewShell()
        {
            UiShell shell = NewComponent<UiShell>();
            shell.Build();
            return shell;
        }

        /// <summary>Clicks the <paramref name="index"/>th button tagged <paramref name="lever"/> under
        /// <paramref name="root"/>, through <c>Button.onClick.Invoke()</c> exactly as the EventSystem would.</summary>
        private static void Click(GameObject root, Lever lever, int index)
        {
            int n = 0;
            foreach (UiLever tag in root.GetComponentsInChildren<UiLever>(true))
            {
                if (tag.Lever != lever || n++ != index) continue;

                Component button = Array.Find(tag.GetComponents<Component>(), c => c.GetType().FullName == ButtonTypeName);
                object onClick = button.GetType().GetProperty("onClick").GetValue(button);
                onClick.GetType().GetMethod("Invoke", Type.EmptyTypes).Invoke(onClick, null);
                return;
            }
            Assert.Fail($"No button #{index} for {lever}.");
        }

        private sealed class FakePacer : ITickPacer
        {
            private bool _paused;
            private float _rate;

            public int Writes { get; private set; }

            public bool Paused
            {
                get => _paused;
                set { _paused = value; Writes++; }
            }

            public float TicksPerSecond
            {
                get => _rate;
                set { _rate = value; Writes++; }
            }
        }
    }
}
