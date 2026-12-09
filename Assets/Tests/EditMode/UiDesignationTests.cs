using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SimWorld.Defs;
using SimWorld.Designations;
using SimWorld.Map;
using SimWorld.Map.View;
using SimWorld.Sim;
using SimWorld.Things;
using SimWorldHost.UI;
using UnityEngine;
using Object = UnityEngine.Object;
using TMPro;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// The build panel's Mark list and the settlement's own-work switches: every mark is a designation in
    /// content, every control names a <see cref="MapCommands"/> member, and on a real map a dragged mark lands,
    /// reads back as the player's, shows in the inspector and is cancelled again; a switch flips the core's own
    /// initiative and the button reads the state back. Every reason shown is the core's.
    /// </summary>
    public sealed class UiDesignationTests
    {
        private const string ButtonTypeName = "UnityEngine.UI.Button";

        private readonly List<GameObject> _created = new List<GameObject>();

        [SetUp]
        public void SetUp()
        {
            CoreContentBootstrap.EnsureLoaded();
            LeverReads.Invalidate();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _created) Object.DestroyImmediate(go);
            _created.Clear();
        }

        [Test]
        public void EveryMarkAndSwitchIsADesignationInContent()
        {
            foreach (string def in BuildPanel.Designations.Concat(BuildPanel.Initiatives))
            {
                Assert.IsNotNull(DefDatabase<DesignationDef>.GetNamedSilentFail(def), $"'{def}' is not a DesignationDef in content.");
            }
            CollectionAssert.IsSubsetOf(BuildPanel.Initiatives, BuildPanel.Designations);
        }

        [Test]
        public void EveryMarkControlNamesAMapCommandsMember()
        {
            BuildPanel panel = NewComponent<BuildPanel>();
            panel.Build();
            UiLever[] tags = panel.GetComponentsInChildren<UiLever>(true);
            Assert.AreEqual(BuildPanel.Designations.Length, tags.Count(t => t.Lever == Lever.Designate));
            Assert.AreEqual(1, tags.Count(t => t.Lever == Lever.RemoveDesignations));
            Assert.AreEqual(BuildPanel.Initiatives.Length, tags.Count(t => t.Lever == Lever.SetSettlementInitiative));
            Assert.AreEqual((typeof(MapCommands), nameof(MapCommands.Designate)), UiLever.Target(Lever.Designate));
            Assert.AreEqual((typeof(MapCommands), nameof(MapCommands.RemoveDesignations)), UiLever.Target(Lever.RemoveDesignations));
            Assert.AreEqual((typeof(MapCommands), nameof(MapCommands.SetSettlementInitiative)), UiLever.Target(Lever.SetSettlementInitiative));
        }

        [TestCase("CutPlant", "Cut plant")]
        [TestCase("HaulUrgently", "Haul urgently")]
        public void AMarkWithNoLabelHasItsWordsSpacedOut(string defName, string spaced)
        {
            string label = DefLabels.LabelOf(defName);
            Assert.AreEqual(label == defName ? spaced : label, BuildPanel.MarkLabel(defName));
        }

        [Test]
        public void WithNoMapAMarkIsRefusedInTheCoresWords()
        {
            BuildPanel panel = NewComponent<BuildPanel>();
            panel.Build();
            panel.BeginDesignate("Mine");
            Assert.AreEqual(BuildSection.Mark, panel.Section, "A mark mode shows the list its entry is in.");
            Assert.IsNull(panel.ClickCell(new Vector3Int(1, 0, 1)), "The first corner asks nothing of the core.");
            MapCommandResult result = panel.ClickCell(new Vector3Int(2, 0, 2));
            Assert.AreEqual(MapCommandOutcome.NoMap, result.Outcome);
            Assert.AreEqual(result.Reason, panel.ShownFeedback);
        }

        [Test]
        public void ADraggedMarkLandsReadsBackAndIsCancelled()
        {
            Assert.IsNull(Find.CurrentGame, "Precondition: no world in EditMode.");
            try
            {
                var harnessGo = new GameObject("DesignationTest.Harness");
                _created.Add(harnessGo);
                SimHarness harness = harnessGo.AddComponent<SimHarness>();
                harness.StartGame();
                Assert.IsTrue(harness.Running, harness.Status);
                LeverReads.Invalidate();
                SimWorld.Map.Map map = Find.God.Attention.FocusedSettlement.InteriorMap;

                Thing rock = map.listerThings.AllThings.FirstOrDefault(t => t.def.mineable && t.Spawned
                    && !MapViewSnapshot.DesignationsOf().Designations.Any(d => d.Cell == t.Position));
                Assert.IsNotNull(rock, "Precondition: the map has unmarked rock.");
                IntVec3 c = rock.Position;
                var cell = new Vector3Int(c.x, 0, c.z);

                BuildPanel panel = NewComponent<BuildPanel>();
                panel.Build();
                panel.BeginDesignate("Mine");
                panel.ClickCell(cell);
                MapCommandResult mined = panel.ClickCell(cell);
                Assert.AreEqual(MapCommandOutcome.Done, mined.Outcome, mined.Reason);
                Assert.AreEqual(mined.Reason, panel.ShownFeedback, "The core's words, verbatim.");

                DesignationView mark = MapViewSnapshot.DesignationsOf().Designations.Single(d => d.Cell == c && d.DefName == "Mine");
                Assert.IsTrue(mark.ByPlayer, "The mark reads back as the player's.");

                var player = new List<Matrix4x4>();
                var settlement = new List<Matrix4x4>();
                DesignationOverlay.Fill(MapViewSnapshot.DesignationsOf(), player, settlement);
                Assert.IsTrue(player.Any(m => Mathf.Approximately(m.m03, c.x + 0.5f) && Mathf.Approximately(m.m23, c.z + 0.5f)),
                    "The overlay puts a player marker over the marked cell.");

                var lines = new List<InspectorLine>();
                CellInspector.DescribeMarks(MapViewSnapshot.DesignationsOf(), MapViewSnapshot.Capture(), c.x, c.z, lines);
                Assert.AreEqual(1, lines.Count);
                Assert.AreEqual("Marked: " + BuildPanel.MarkLabel("Mine") + " (yours)", lines[0].Text);

                panel.EndMode();
                panel.ShowSection(BuildSection.Mark);
                StringAssert.Contains("yours", panel.ShownMode, "The Mark tab counts the player's marks.");

                panel.BeginUndesignate();
                panel.ClickCell(cell);
                MapCommandResult cancelled = panel.ClickCell(cell);
                Assert.AreEqual(MapCommandOutcome.Done, cancelled.Outcome, cancelled.Reason);
                Assert.AreEqual(cancelled.Reason, panel.ShownFeedback);
                Assert.IsFalse(MapViewSnapshot.DesignationsOf().Designations.Any(d => d.Cell == c && d.DefName == "Mine" && d.ByPlayer));
            }
            finally
            {
                Find.Reset();
            }
        }

        [Test]
        public void ASwitchFlipsTheSettlementsOwnInitiativeAndReadsItBack()
        {
            Assert.IsNull(Find.CurrentGame, "Precondition: no world in EditMode.");
            try
            {
                var harnessGo = new GameObject("InitiativeTest.Harness");
                _created.Add(harnessGo);
                SimHarness harness = harnessGo.AddComponent<SimHarness>();
                harness.StartGame();
                Assert.IsTrue(harness.Running, harness.Status);
                LeverReads.Invalidate();

                BuildPanel panel = NewComponent<BuildPanel>();
                panel.Build();
                panel.ShowSection(BuildSection.Care);
                bool before = BuildPanel.InitiativeOn(MapViewSnapshot.DesignationsOf(), "Hunt");
                Assert.IsTrue(before, "Precondition: a settlement hunts on its own initiative.");

                Click(panel, "Initiative Hunt");
                Assert.IsFalse(BuildPanel.InitiativeOn(MapViewSnapshot.DesignationsOf(), "Hunt"), "The switch reached the core.");
                Assert.AreEqual(BuildPanel.MarkLabel("Hunt") + ": off", LabelOf(panel, "Initiative Hunt"), "The button reads the state back.");
                StringAssert.Contains("hunt", panel.ShownFeedback.ToLowerInvariant(), "The core's reason names the work, by its label.");

                Click(panel, "Initiative Hunt");
                Assert.IsTrue(BuildPanel.InitiativeOn(MapViewSnapshot.DesignationsOf(), "Hunt"));
                Assert.AreEqual(BuildPanel.MarkLabel("Hunt") + ": on", LabelOf(panel, "Initiative Hunt"));
            }
            finally
            {
                Find.Reset();
            }
        }

        private static string LabelOf(BuildPanel panel, string name) =>
            panel.GetComponentsInChildren<UiLever>(true).First(t => t.name == name)
                .GetComponentInChildren<TMPro.TextMeshProUGUI>(true).text;

        private static void Click(BuildPanel panel, string name)
        {
            UiLever tag = panel.GetComponentsInChildren<UiLever>(true).FirstOrDefault(t => t.gameObject.name == name);
            Assert.IsTrue(tag != null, $"No button named '{name}'.");
            Assert.IsTrue(tag.gameObject.activeInHierarchy, $"'{name}' is not on screen.");
            Component button = Array.Find(tag.GetComponents<Component>(), c => c.GetType().FullName == ButtonTypeName);
            object onClick = button.GetType().GetProperty("onClick").GetValue(button);
            onClick.GetType().GetMethod("Invoke", Type.EmptyTypes).Invoke(onClick, null);
        }

        private T NewComponent<T>() where T : Component
        {
            var go = new GameObject(typeof(T).Name + "Test", typeof(RectTransform));
            _created.Add(go);
            return go.AddComponent<T>();
        }
    }
}
