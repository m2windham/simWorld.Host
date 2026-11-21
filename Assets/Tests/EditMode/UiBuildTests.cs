using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Map.View;
using SimWorldHost.UI;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// Build mode's promises: it lists only defs the core has, every control names a <see cref="MapCommands"/>
    /// member, placement mode publishes and clears <see cref="UiSelection.Pending"/>, and what the core says
    /// is what the player reads. EditMode has no open settlement, so every real command here comes back
    /// <see cref="MapCommandOutcome.NoMap"/>; that is a real result with a real reason, which is the point.
    /// This assembly does not reference UnityEngine.UI, so buttons are clicked by reflection.
    /// </summary>
    public sealed class UiBuildTests
    {
        private const string ButtonTypeName = "UnityEngine.UI.Button";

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

        // ---- the list is the core's content ----

        [Test]
        public void EveryBuildableIsACoreThingDefWithABlueprintAuthored()
        {
            Assert.IsNotEmpty(BuildPanel.Buildables);
            foreach (string defName in BuildPanel.Buildables)
            {
                ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(defName);
                Assert.IsNotNull(def, $"'{defName}' is not a ThingDef in the core's content.");
                Assert.IsNotNull(GenConstruct.BlueprintDefFor(def), $"'{defName}' has no Blueprint_ authored, so the core would refuse it.");
            }
        }

        [Test]
        public void EveryCropIsACoreThingDefThatCanBeGrown()
        {
            Assert.IsNotEmpty(BuildPanel.Crops);
            foreach (string defName in BuildPanel.Crops)
            {
                ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(defName);
                Assert.IsNotNull(def, $"'{defName}' is not a ThingDef in the core's content.");
                Assert.IsNotNull(def.plant, $"'{defName}' has no plant properties, so MarkGrowingZone would refuse it.");
            }
        }

        [Test]
        public void EveryBuildAndCropLabelIsTheContentsOwn()
        {
            foreach (string defName in BuildPanel.Buildables)
            {
                Assert.IsTrue(DefLabels.IsKnown(defName), defName);
                Assert.AreEqual(DefLabels.LabelOf(defName), BuildPanel.LabelFor(defName));
            }
            foreach (string defName in BuildPanel.Crops)
            {
                Assert.IsTrue(DefLabels.IsKnown(defName), defName);
                Assert.AreEqual(DefLabels.LabelOf(defName), BuildPanel.LabelFor(defName));
            }
            Assert.AreNotEqual("WallGranite", BuildPanel.LabelFor("WallGranite"), "A player name, not the defName.");
        }

        // ---- the lever test ----

        [Test]
        public void EveryButtonInTheBuildPanelNamesAMapCommandsMember()
        {
            BuildPanel panel = NewComponent<BuildPanel>();
            panel.Build();

            int buttons = 0;
            int tabs = 0;
            foreach (Component c in panel.GetComponentsInChildren<Component>(true))
            {
                if (c == null || c.GetType().FullName != ButtonTypeName) continue;
                buttons++;

                UiLever tag = c.GetComponent<UiLever>();
                Assert.IsTrue(tag != null, $"Button '{c.name}' carries no lever.");
                if (tag.Lever == Lever.ShowBuildSection)
                {
                    tabs++; // a tab only chooses which list is drawn; it is not one of the entries
                    buttons--;
                    continue;
                }
                (Type type, string member) = UiLever.Target(tag.Lever);
                Assert.AreEqual(typeof(MapCommands), type, $"Button '{c.name}' reaches {type.Name}, not MapCommands.");
                Assert.IsNotEmpty(type.GetMember(member, BindingFlags.Public | BindingFlags.Static), $"MapCommands.{member} does not exist.");
            }
            Assert.AreEqual(BuildPanel.Buildables.Length + 1 + BuildPanel.Crops.Length + 1 + BuildPanel.GoodsGroups.Length + 1 + 4 + BuildPanel.MedicalCareOptions.Length
                + BuildPanel.Initiatives.Length + BuildPanel.Designations.Length + 1, buttons);
            Assert.AreEqual(Enum.GetValues(typeof(BuildSection)).Length, tabs, "One tab per list.");
        }

        [Test]
        public void TheInspectorsCancelIsTaggedAndHiddenWithNoBlueprint()
        {
            CellInspector inspector = NewComponent<CellInspector>();
            inspector.Render(MapViewSnapshot.Capture(), 2, 2);

            UiLever tag = Array.Find(inspector.GetComponentsInChildren<UiLever>(true), t => t.Lever == Lever.CancelDesignation);
            Assert.IsTrue(tag != null, "No Cancel control tagged CancelDesignation.");
            Assert.AreEqual((typeof(MapCommands), nameof(MapCommands.CancelDesignation)), UiLever.Target(tag.Lever));
            Assert.IsFalse(inspector.OffersCancel, "No map, so no blueprint, so nothing to cancel.");
        }

        [Test]
        public void CancelShowsTheCoresReasonVerbatim()
        {
            CellInspector inspector = NewComponent<CellInspector>();
            inspector.Render(MapViewSnapshot.Capture(), 2, 2);

            MapCommandResult result = inspector.CancelHere();
            Assert.AreEqual(MapCommandOutcome.NoMap, result.Outcome, "Precondition: no open settlement in EditMode.");
            Assert.AreEqual(result.Reason, inspector.ShownFeedback);
        }

        // ---- placement mode ----

        [Test]
        public void ChoosingAnEntryEntersPlacementAndPublishesPending()
        {
            BuildPanel panel = NewComponent<BuildPanel>();
            panel.Build();

            for (int i = 0; i < BuildPanel.Buildables.Length; i++)
            {
                if (panel.Active) panel.EndMode();
                Click(panel.gameObject, Lever.PlaceBlueprint, i);

                Assert.AreEqual(BuildMode.Place, panel.Mode);
                Assert.IsTrue(UiSelection.Pending.HasValue);
                Assert.AreEqual(BuildPanel.Buildables[i], UiSelection.Pending.Value.defName);
                Assert.AreEqual(0, UiSelection.Pending.Value.rot, "Placement starts facing North.");
            }
        }

        [Test]
        public void ChoosingTheSameEntryAgainLeavesPlacement()
        {
            BuildPanel panel = NewComponent<BuildPanel>();
            panel.Build();

            Click(panel.gameObject, Lever.PlaceBlueprint, 0);
            Click(panel.gameObject, Lever.PlaceBlueprint, 0);

            Assert.IsFalse(panel.Active);
            Assert.IsFalse(UiSelection.Pending.HasValue);
        }

        [Test]
        public void RotationCyclesNorthEastSouthWest()
        {
            BuildPanel panel = NewComponent<BuildPanel>();
            panel.Build();
            panel.BeginPlacement("Bed");

            foreach (int expected in new[] { 1, 2, 3, 0, 1 })
            {
                panel.Rotate();
                Assert.AreEqual(expected, panel.Rotation);
                Assert.AreEqual(expected, UiSelection.Pending.Value.rot);
            }
            StringAssert.Contains(new Rot4(1).ToString(), panel.ShownMode, "The facing is named in the core's own words.");
        }

        [Test]
        public void HoverMovesThePendingCell()
        {
            BuildPanel panel = NewComponent<BuildPanel>();
            panel.Build();
            panel.BeginPlacement("Wall");

            panel.Hover(new Vector3Int(7, 0, 9));
            Assert.AreEqual(new Vector3Int(7, 0, 9), UiSelection.Pending.Value.cell);
        }

        [Test]
        public void EscapeLeavesBuildModeBeforeItClearsTheSelection()
        {
            UiShell shell = NewComponent<UiShell>();
            shell.Build();
            UiSelection.SelectedCell = new Vector3Int(1, 0, 1);
            shell.BuildPanel.BeginPlacement("Bed");
            Assert.IsTrue(UiSelection.Pending.HasValue);

            shell.Escape();
            Assert.IsFalse(shell.BuildPanel.Active);
            Assert.IsFalse(UiSelection.Pending.HasValue, "Escape clears Pending.");
            Assert.IsTrue(UiSelection.SelectedCell.HasValue, "The first Escape is build mode's, not the selection's.");

            shell.Escape();
            Assert.IsFalse(UiSelection.SelectedCell.HasValue);
        }

        [Test]
        public void ARefusalIsShownVerbatimAndPlacementContinues()
        {
            BuildPanel panel = NewComponent<BuildPanel>();
            panel.Build();
            panel.BeginPlacement("Bed");

            MapCommandResult result = panel.ClickCell(new Vector3Int(3, 0, 4));

            Assert.IsNotNull(result);
            Assert.IsFalse(result.Changed, "Precondition: no open settlement in EditMode.");
            Assert.AreEqual(result.Reason, panel.ShownFeedback, "The core's sentence, character for character.");
            Assert.AreEqual(BuildMode.Place, panel.Mode, "A refusal leaves the player placing, to try another cell.");
            Assert.AreEqual(("Bed", new Vector3Int(3, 0, 4)), (UiSelection.Pending.Value.defName, UiSelection.Pending.Value.cell));
        }

        [Test]
        public void AnyResultTheCoreCanReturnIsShownAsWritten()
        {
            // MapCommandResult's constructor is internal; build the one a footprint on bad ground returns.
            const string reason = "terrain lacks the Heavy affordance";
            var result = (MapCommandResult)Activator.CreateInstance(typeof(MapCommandResult),
                BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { MapCommandOutcome.Occupied, reason }, null);

            BuildPanel panel = NewComponent<BuildPanel>();
            panel.Build();
            panel.Show(result);
            Assert.AreEqual(reason, panel.ShownFeedback);
        }

        // ---- zones ----

        [Test]
        public void AZoneIsTwoClicksAndOneCommand()
        {
            BuildPanel panel = NewComponent<BuildPanel>();
            panel.Build();
            panel.BeginGrowingZone("Plant_Potato");
            Assert.IsFalse(UiSelection.Pending.HasValue, "Pending is for a blueprint ghost only.");

            Assert.IsNull(panel.ClickCell(new Vector3Int(5, 0, 5)), "The first corner asks nothing of the core.");
            Assert.AreEqual(new Vector3Int(5, 0, 5), panel.Corner);

            MapCommandResult result = panel.ClickCell(new Vector3Int(2, 0, 8));
            Assert.IsNotNull(result);
            Assert.AreEqual(result.Reason, panel.ShownFeedback);
            Assert.IsNull(panel.Corner, "Each rectangle starts from a fresh first corner.");
            Assert.AreEqual(BuildMode.GrowingZone, panel.Mode);
        }

        [TestCase(0, 0, 0, 0, 1)]
        [TestCase(2, 3, 4, 5, 9)]
        [TestCase(4, 5, 2, 3, 9)]
        [TestCase(0, 0, 9, 0, 10)]
        public void ARectangleCoversEveryCellBetweenItsCornersInclusive(int ax, int az, int bx, int bz, int count)
        {
            List<IntVec3> cells = BuildPanel.CellsBetween(new Vector3Int(ax, 0, az), new Vector3Int(bx, 0, bz));
            Assert.AreEqual(count, cells.Count);
            Assert.AreEqual(count, new HashSet<IntVec3>(cells).Count, "No cell twice.");
            Assert.IsTrue(cells.TrueForAll(c => c.y == 0));
        }

        // ---- helpers ----

        private T NewComponent<T>() where T : Component
        {
            var go = new GameObject(typeof(T).Name + "Test", typeof(RectTransform));
            _created.Add(go);
            return go.AddComponent<T>();
        }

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
    }
}
