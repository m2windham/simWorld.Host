using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SimWorld.AI;
using SimWorld.Defs;
using SimWorld.God.View;
using SimWorld.Map;
using SimWorld.Map.View;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorldHost.UI;
using UnityEngine;
using Object = UnityEngine.Object;
using TMPro;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// Direct orders in the inspector: each order names a JobDef in content, every control names a
    /// <see cref="MapCommands"/> member, and on a real map picking a citizen, arming "Go to" and clicking the map
    /// through the shell starts that citizen on the player's own Goto job, which "Cancel orders" then ends.
    /// </summary>
    public sealed class UiOrdersTests
    {
        private const string ButtonTypeName = "UnityEngine.UI.Button";

        private readonly List<GameObject> _created = new List<GameObject>();

        [SetUp]
        public void SetUp()
        {
            CoreContentBootstrap.EnsureLoaded();
            UiSelection.SelectedCell = null;
        }

        [TearDown]
        public void TearDown()
        {
            UiSelection.SelectedCell = null;
            foreach (GameObject go in _created) Object.DestroyImmediate(go);
            _created.Clear();
        }

        [Test]
        public void TheOrderButtonsAreTheCataloguesJobsWithTheirLabels()
        {
            OrdersPanel panel = NewComponent<OrdersPanel>();
            panel.Build();
            IReadOnlyList<OrderableJob> jobs = LeverCatalogue.OrderableJobs();
            Assert.IsNotEmpty(jobs, "Precondition: content has orderable jobs.");
            CollectionAssert.AreEqual(jobs.Select(j => j.DefName).ToList(), panel.Jobs.Select(j => j.DefName).ToList());
            foreach (OrderableJob job in jobs)
            {
                UiLever tag = panel.GetComponentsInChildren<UiLever>(true).First(t => t.name == "Order " + job.DefName);
                Assert.AreEqual(OrdersPanel.JobLabel(job.DefName), tag.GetComponentInChildren<TMPro.TextMeshProUGUI>(true).text);
                Assert.IsTrue(job.Label == job.DefName || OrdersPanel.JobLabel(job.DefName) == job.Label,
                    "A labelled job shows its content label.");
            }
        }

        [TestCase("TendPatient", "Tend patient")]
        [TestCase("Goto", "Goto")]
        public void AJobWithNoLabelHasItsWordsSpacedOut(string defName, string shown)
        {
            Assert.AreEqual(DefLabels.LabelOf(defName) == defName ? shown : DefLabels.LabelOf(defName), OrdersPanel.JobLabel(defName));
        }

        [Test]
        public void EveryOrdersButtonNamesAMapCommandsMember()
        {
            OrdersPanel panel = NewComponent<OrdersPanel>();
            panel.Build();
            UiLever[] tags = panel.GetComponentsInChildren<UiLever>(true);
            int jobs = LeverCatalogue.OrderableJobs().Count;
            Assert.AreEqual(jobs, tags.Count(t => t.Lever == Lever.OrderJob));
            Assert.AreEqual(1, tags.Count(t => t.Lever == Lever.CancelOrder));
            Assert.AreEqual(jobs + 1, tags.Length, "No untagged extras.");
            Assert.AreEqual((typeof(MapCommands), nameof(MapCommands.OrderJob)), UiLever.Target(Lever.OrderJob));
            Assert.AreEqual((typeof(MapCommands), nameof(MapCommands.CancelOrder)), UiLever.Target(Lever.CancelOrder));
        }

        [Test]
        public void WithNoMapNobodyIsOfferedOrders()
        {
            CellInspector inspector = NewComponent<CellInspector>();
            inspector.Render(MapViewSnapshot.Capture(), 2, 2);
            Assert.IsFalse(inspector.Orders.gameObject.activeSelf);
            Assert.IsFalse(inspector.Orders.Targeting);
        }

        [Test]
        public void GoToThroughTheShellStartsThePlayersJobAndCancelEndsIt()
        {
            Assert.IsNull(Find.CurrentGame, "Precondition: no world in EditMode.");
            try
            {
                var harnessGo = new GameObject("OrdersTest.Harness");
                _created.Add(harnessGo);
                SimHarness harness = harnessGo.AddComponent<SimHarness>();
                harness.StartGame();
                Assert.IsTrue(harness.Running, harness.Status);
                LeverReads.Invalidate();
                SimWorld.Map.Map map = Find.God.Attention.FocusedSettlement.InteriorMap;

                MapViewSnapshot snapshot = MapViewSnapshot.Capture();
                SettlementRoster roster = GodViewSnapshot.CitizensOf(snapshot.Tile);
                PawnView citizen = snapshot.Pawns.First(p => roster.Citizens.Any(c => c.ThingId == p.ThingId));
                var pawn = (Pawn)map.listerThings.AllThings.First(t => t.thingIDNumber == citizen.ThingId);

                UiShell shell = NewComponent<UiShell>();
                shell.Build();
                shell.ClickMap(RayAt(citizen.Position.x, citizen.Position.z));
                Assert.AreEqual(citizen.ThingId, shell.CitizenCard.CitizenId, "Picking a citizen pins their card.");
                Canvas.ForceUpdateCanvases();
                foreach (string button in new[] { "Order", "FullSheet", "Close" })
                {
                    var face = (RectTransform)shell.CitizenCard.transform.Find($"Actions/{button}/Fill");
                    Assert.GreaterOrEqual(face.rect.height, 20f, $"The card's {button} button is drawn, not only its label.");
                }
                Assert.IsNotNull(UiGlyph.Of(shell.CitizenCard.transform.Find("Actions/Close").GetComponent<UnityEngine.UI.Button>()),
                    "Close is a cross, with the word on hover (UI round 2).");
                Assert.IsTrue(shell.OrderCitizen(), "The card's Order selects where they stand.");
                OrdersPanel orders = shell.Inspector.Orders;
                Assert.IsTrue(orders.gameObject.activeInHierarchy, "The card's Order offers their orders.");
                Assert.AreEqual(citizen.ThingId, orders.Subject);
                Assert.AreEqual("On their own work.", orders.ShownStatus, "Nothing ordered yet, read from the core.");
                Assert.IsFalse(orders.OffersCancel, "Nothing to cancel, so no Cancel.");
                Canvas.ForceUpdateCanvases();
                var inspectorCorners = new Vector3[4];
                var ordersCorners = new Vector3[4];
                ((RectTransform)shell.Inspector.transform).GetWorldCorners(inspectorCorners);
                ((RectTransform)orders.transform).GetWorldCorners(ordersCorners);
                Assert.Greater(ordersCorners[2].y - ordersCorners[0].y, 0f, "The orders panel has a height.");
                Assert.GreaterOrEqual(ordersCorners[0].x, inspectorCorners[2].x, "Orders stand beside the inspector, not over it.");
                Assert.AreEqual(inspectorCorners[0].y, ordersCorners[0].y, 0.5f, "Both sit on the bottom margin.");

                // An order that needs someone, aimed at a cell with nobody: no target named, nothing sent.
                IntVec3 empty = EmptyCellNear(snapshot, citizen.Position);
                Click(orders, "Order TendPatient");
                Assert.IsTrue(orders.Targeting);
                shell.ClickMap(RayAt(empty.x, empty.z));
                Assert.IsTrue(orders.Targeting, "Still waiting for a target.");
                StringAssert.Contains("nothing there", orders.ShownPrompt);
                StringAssert.Contains(LeverCatalogue.OrderableJobs().First(j => j.DefName == "TendPatient").TargetHint, orders.ShownPrompt);
                Assert.IsNull(orders.LastResult, "Nothing was asked of the core.");
                shell.Escape();
                Assert.IsFalse(orders.Targeting, "Escape disarms before it clears the selection.");
                Assert.IsTrue(orders.gameObject.activeInHierarchy);

                Click(orders, "Order Goto");
                shell.ClickMap(RayAt(empty.x, empty.z));
                MapCommandResult went = orders.LastResult;
                Assert.IsNotNull(went);
                Assert.AreEqual(MapCommandOutcome.Done, went.Outcome, went.Reason);
                Assert.AreEqual(went.Reason, orders.ShownFeedback, "The core's words, verbatim.");
                Assert.IsFalse(orders.Targeting, "One order is one act.");
                Assert.AreEqual("Goto", pawn.jobs.curJob.def.defName);
                Assert.IsTrue(pawn.jobs.curJob.playerForced);
                Assert.AreEqual(empty, pawn.jobs.curJob.GetTarget(TargetIndex.A).Cell);
                shell.RefreshInspector();
                Assert.AreEqual(citizen.ThingId, orders.Subject, "The citizen stays picked after walking off the cell.");
                Assert.IsNotEmpty(orders.ShownDoing, "What they are doing, from the roster, is on screen.");
                Assert.AreEqual("On your order: " + OrdersPanel.JobLabel("Goto") + ".", orders.ShownStatus,
                    "The core says the job is the player's order.");
                Assert.IsTrue(orders.OffersCancel);

                Click(orders, "CancelOrders");
                Assert.AreEqual(MapCommandOutcome.Done, orders.LastResult.Outcome, orders.LastResult.Reason);
                Assert.AreEqual(orders.LastResult.Reason, orders.ShownFeedback);
                Assert.IsFalse(pawn.jobs.curJob != null && pawn.jobs.curJob.playerForced, "Back on their own work.");

                shell.RefreshInspector();
                Assert.IsFalse(orders.OffersCancel, "Nothing left to cancel, so Cancel goes away.");
                Assert.AreEqual("On their own work.", orders.ShownStatus);
                Assert.AreEqual(MapCommandOutcome.NoChange, orders.CancelOrders().Outcome, "The core agrees.");
            }
            finally
            {
                Find.Reset();
            }
        }

        private static Ray RayAt(int x, int z) => new Ray(new Vector3(x + 0.5f, 10f, z + 0.5f), Vector3.down);

        /// <summary>A cell within a few steps of <paramref name="from"/> with no pawn and no thing on it.</summary>
        private static IntVec3 EmptyCellNear(MapViewSnapshot s, IntVec3 from)
        {
            for (int r = 1; r < 10; r++)
            {
                for (int dx = -r; dx <= r; dx++)
                {
                    for (int dz = -r; dz <= r; dz++)
                    {
                        int x = from.x + dx, z = from.z + dz;
                        if (x < 0 || z < 0 || x >= s.SizeX || z >= s.SizeZ) continue;
                        if (s.Pawns.Any(p => p.Position.x == x && p.Position.z == z)) continue;
                        if (s.AllThings().Any(t => x >= t.OccupiedMin.x && x < t.OccupiedMin.x + t.OccupiedSize.x
                            && z >= t.OccupiedMin.z && z < t.OccupiedMin.z + t.OccupiedSize.z)) continue;
                        return new IntVec3(x, 0, z);
                    }
                }
            }
            Assert.Fail("No empty cell near " + from);
            return default;
        }

        private static void Click(OrdersPanel panel, string name)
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
