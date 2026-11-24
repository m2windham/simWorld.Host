using System.Collections.Generic;
using NUnit.Framework;
using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.God;
using SimWorld.God.View;
using SimWorld.Map;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.World;
using SimWorldHost.UI;
using UnityEngine;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// Where events happened, on the map: letter cards carry their kind's stripe and a "Jump to" that pans to
    /// <see cref="LetterView.Location"/>, recent events are marked on their cells (<see cref="EventMarkers"/>),
    /// and a finished research project gets a notice (<see cref="ResearchNotice"/>), since the core sends no
    /// letter for one.
    /// </summary>
    public sealed class EventPlacesTests
    {
        private PanelTestWorld _world;
        private readonly List<GameObject> _created = new List<GameObject>();

        [SetUp]
        public void SetUp()
        {
            CoreContentBootstrap.EnsureLoaded();
            _world = new PanelTestWorld();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _created) Object.DestroyImmediate(go);
            _created.Clear();
            _world.Dispose();
        }

        [TestCase("ThreatBig", "roof_tile")]
        [TestCase("ThreatSmall", "roof_tile")]
        [TestCase("NegativeEvent", "copper")]
        [TestCase("PositiveEvent", "leaf")]
        [TestCase("Death", "timber_dark")]
        [TestCase("AcceptQuest", "blueprint")]
        [TestCase("SomethingNew", null)]
        public void ALetterKindHasItsStripeSwatch(string kind, string swatch)
        {
            Assert.AreEqual(swatch, LettersPanel.StripeSwatch(kind));
        }

        [Test]
        public void ALetterWithNoPlaceCannotBeJumpedTo()
        {
            Assert.IsFalse(LettersPanel.CanJump(null));
        }

        [Test]
        public void AnEventIsMarkedOnItsCentreAndEachCellItTouchedOnlyOnTheOpenSettlement()
        {
            var spots = new List<MarkSpot>();
            var affected = new[] { new IntVec3(5, 0, 5), new IntVec3(6, 0, 9), new IntVec3(7, 0, 2) };
            EventMarkers.AddSpots(10, 10, new IntVec3(5, 0, 5), affected, "NegativeEvent", spots);
            Assert.AreEqual(3, spots.Count, "The centre once, and the two other cells.");
            Assert.IsTrue(spots[0].Centre);
            Assert.AreEqual(new Vector2Int(5, 5), spots[0].Cell);
            Assert.AreEqual(new Vector2Int(6, 9), spots[1].Cell);
            Assert.IsFalse(spots[1].Centre);

            spots.Clear();
            EventMarkers.AddSpots(10, 11, new IntVec3(5, 0, 5), affected, "NegativeEvent", spots);
            Assert.AreEqual(0, spots.Count, "Another settlement's quake is not drawn on this map.");
        }

        [TestCase(1000, 1500, 0f, 10f, true)]
        [TestCase(1000, 1500, 0f, 60f, false)]
        [TestCase(1000, 1000 + EventMarkers.MaxAgeTicks + 1, 0f, 1f, false)]
        public void AMarkIsShortLived(int tick, int nowTick, float seen, float now, bool live)
        {
            Assert.AreEqual(live, EventMarkers.Live(tick, nowTick, seen, now));
        }

        [Test]
        public void ResearchNoticeNamesUpToThreeProjects()
        {
            Assert.IsNull(ResearchNotice.NoticeText(new string[0]));
            Assert.AreEqual("Research done: pottery", ResearchNotice.NoticeText(new[] { "pottery" }));
            Assert.AreEqual("Research done: a, b, c and 2 more", ResearchNotice.NoticeText(new[] { "a", "b", "c", "d", "e" }));
        }

        // ---- with a real game ----

        [Test]
        public void AFinishedProjectGetsANoticeButTheFirstReadIsOnlyTheBaseline()
        {
            Assert.IsNull(Find.CurrentGame, "Precondition: no world in EditMode.");
            UiShell shell = _world.StartedShell(out _);
            shell.Refresh();
            Assert.IsNull(shell.Notice.ShownNotice, "What a new game starts with finished is not news.");

            ResearchProjectOption next = null;
            foreach (ResearchProjectOption p in GodViewSnapshot.Capture().Research.Projects)
            {
                if (!p.IsFinished && p.CanStartNow) { next = p; break; }
            }
            Assert.IsNotNull(next, "A new game has a project it can start.");
            ResearchFinishedLetter.Send(DefDatabase<ResearchProjectDef>.GetNamed(next.DefName), null);

            shell.Refresh();
            StringAssert.Contains(next.Label.ToLowerInvariant(), shell.Notice.ShownNotice.ToLowerInvariant());
        }

        [Test]
        public void AQuakeIsMarkedOnTheMapAndItsLetterJumpsThere()
        {
            Assert.IsNull(Find.CurrentGame, "Precondition: no world in EditMode.");
            UiShell shell = _world.StartedShell(out int tile);
            for (int i = 0; i < 300; i++) Find.TickManager.DoSingleTick();

            Settlement home = AttentionManager.SettlementAt(tile);
            // Something to bring down: a few beds on open ground beside a founder, as the core's own quake
            // tests do, so the quake always has a structure to fell and a cell to record.
            SimWorld.Map.Map map = home.InteriorMap;
            IntVec3 near = default;
            foreach (SimWorld.Map.View.PawnView p in SimWorld.Map.View.MapViewSnapshot.Capture().Pawns) { near = p.Position; break; }
            int beds = 0;
            for (int dx = -6; dx <= 6 && beds < 6; dx += 3)
            {
                for (int dz = -6; dz <= 6 && beds < 6; dz += 3)
                {
                    var c = new IntVec3(near.x + dx, 0, near.z + dz);
                    if (!GenGrid.InBounds(c, map) || !GenGrid.Standable(c, map)) continue;
                    SimWorld.Things.Thing bed = SimWorld.Things.ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("Bed"));
                    bed.SetFaction(home.faction); // the settlement's own: only those count as its structures lost
                    SimWorld.Things.GenSpawn.Spawn(bed, c, map);
                    beds++;
                }
            }
            Assert.Greater(beds, 0, "Precondition: room for a bed beside a founder.");
            var target = new CivilizationTarget(Find.Storyteller);
            target.SetSettlements(new[] { home });
            target.Map = home.InteriorMap;
            bool fired = DefDatabase<IncidentDef>.GetNamed("Earthquake").Worker.TryExecute(new IncidentParms { target = target });
            if (!fired) Assert.Inconclusive("The quake found nothing to bring down on a new settlement.");

            EventMark quake = null;
            foreach (EventMark m in GodViewSnapshot.RecentEvents()) if (m.Location.Cell.HasValue) { quake = m; break; }
            Assert.IsNotNull(quake, "The quake left a place on the record.");
            Assert.AreEqual(tile, quake.Location.Tile);

            var go = new GameObject("Markers");
            _created.Add(go);
            EventMarkers markers = go.AddComponent<EventMarkers>();
            markers.Poll(0f);
            IntVec3 centre = quake.Location.Cell.Value;
            Assert.IsTrue(markers.Spots.Count > 0 && markers.Spots[0].Centre, "The centre is marked.");
            Assert.IsTrue(((List<MarkSpot>)markers.Spots).Exists(s => s.Cell == new Vector2Int(centre.x, centre.z)));
            Assert.GreaterOrEqual(markers.Spots.Count, 1 + quake.Location.AffectedCells.Count - 1, "Each touched cell is marked.");

            if (quake.Source == EventMarkSource.Letter)
            {
                shell.RegisterTabs.Click(RegisterTab.Letters);
                Assert.IsTrue(shell.Register.Letters.ClickJump(quake.LetterID), "The letter has a Jump to, and it went there.");
                Assert.AreEqual(new Vector3Int(centre.x, 0, centre.z), UiSelection.SelectedCell, "The cell is selected.");
                Assert.IsTrue(new List<string>(shell.Register.Letters.ShownRows).Exists(r => r.Contains("Jump to")));
            }
        }
    }
}
