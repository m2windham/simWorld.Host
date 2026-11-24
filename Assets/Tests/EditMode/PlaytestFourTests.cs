using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.God;
using SimWorld.God.View;
using SimWorld.Sim;
using SimWorld.World;
using SimWorldHost.UI;
using UnityEngine;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// The fourth round: a letter's "Jump to" follows its subjects (<see cref="LetterView.LookTargetsNow"/>),
    /// and the host asks the era question through the view's door (<see cref="EraView"/>).
    /// </summary>
    public sealed class PlaytestFourTests
    {
        private PanelTestWorld _world;

        [SetUp]
        public void SetUp()
        {
            CoreContentBootstrap.EnsureLoaded();
            Assert.IsNull(Find.CurrentGame, "Precondition: no world in EditMode.");
            _world = new PanelTestWorld();
        }

        [TearDown]
        public void TearDown() => _world.Dispose();

        // ---- Jump to ----

        [Test]
        public void WithNobodyToFollowJumpGoesWhereItHappened()
        {
            Assert.IsNull(LettersPanel.JumpSpotFor(new List<JumpSpot>(), null));
        }

        [Test]
        public void JumpGoesToTheSubjectNearestTheMiddleOfTheGroup()
        {
            var now = new List<JumpSpot>
            {
                new JumpSpot(7, 0, 0, true),
                new JumpSpot(7, 10, 0, true),
                new JumpSpot(7, 4, 1, true),
                new JumpSpot(9, 50, 50, true), // on another settlement: not part of the first one's group
            };
            JumpSpot? spot = LettersPanel.JumpSpotFor(now, null);
            Assert.IsTrue(spot.HasValue);
            Assert.AreEqual(7, spot.Value.Tile);
            Assert.AreEqual(new Vector2Int(4, 1), new Vector2Int(spot.Value.X, spot.Value.Z));
            Assert.IsTrue(spot.Value.Following);
        }

        [Test]
        public void ALoneSubjectIsJumpedToWhereItStands()
        {
            JumpSpot? spot = LettersPanel.JumpSpotFor(new List<JumpSpot> { new JumpSpot(3, 12, 30, true) }, null);
            Assert.AreEqual(new Vector2Int(12, 30), new Vector2Int(spot.Value.X, spot.Value.Z));
        }

        [TestCase("ThreatBig", false, true)]
        [TestCase("ThreatBig", true, false)]
        [TestCase("NeutralEvent", false, true)]
        [TestCase("Death", false, false)]
        public void ACardSaysWhereJumpGoesOnlyWhenItCannotFollowThem(string kind, bool following, bool note)
        {
            Assert.AreEqual(note, LettersPanel.JumpNote(kind, following) != null);
        }

        [Test]
        public void ARaidLettersJumpGoesWhereARaiderStandsNow()
        {
            UiShell shell = _world.StartedShell(out int tile);
            for (int i = 0; i < 60; i++) Find.TickManager.DoSingleTick();
            Settlement home = AttentionManager.SettlementAt(tile);
            var target = new CivilizationTarget(Find.Storyteller);
            target.SetSettlements(new[] { home });
            target.Map = home.InteriorMap;
            bool fired = DefDatabase<IncidentDef>.GetNamed("RaidEnemy").Worker
                .TryExecute(new IncidentParms { target = target, points = 300f, faction = Raiders() });
            if (!fired) Assert.Inconclusive("No raid could be sent at a new settlement.");

            LetterView raid = GodViewSnapshot.Capture().Letters.LastOrDefault(l => l.LookTargetsNow.Count > 0);
            Assert.IsNotNull(raid, "The raid letter carries its raiders.");
            JumpSpot? spot = LettersPanel.JumpSpotFor(raid);
            Assert.IsTrue(spot.HasValue && spot.Value.Following);
            Assert.IsTrue(raid.LookTargetsNow.Any(t => t.Cell.x == spot.Value.X && t.Cell.z == spot.Value.Z),
                "It goes to a cell a raider stands on.");

            shell.RegisterTabs.Click(RegisterTab.Letters);
            Assert.IsTrue(shell.Register.Letters.ClickJump(raid.LetterID));
            Assert.AreEqual(new Vector3Int(spot.Value.X, 0, spot.Value.Z), UiSelection.SelectedCell);
            string row = shell.Register.Letters.ShownRows.First(r => r.StartsWith(raid.Label));
            StringAssert.Contains("Jump to", row);
        }

        // A new game's own enemies may not raid yet (FactionRaidRules.CanRaidYet); the core's test brings its own.
        private static SimWorld.Factions.Faction Raiders() =>
            new SimWorld.Factions.Faction(DefDatabase<SimWorld.Factions.FactionDef>.GetNamed("RoughOutlanders"), "Rough", "F_Rough");

        // ---- the era question ----

        [Test]
        public void TheKeepListAsksTheEraThroughTheView()
        {
            foreach (string name in new[] { "Bronze", "WoodLog", "NoSuchThing", "" })
            {
                Assert.AreEqual(EraView.IsAvailableInCurrentEra(name), CellInspector.InCurrentEra(name), name);
            }
            string scripts = Path.Combine(Application.dataPath, "Scripts");
            foreach (string file in Directory.GetFiles(scripts, "*.cs", SearchOption.AllDirectories))
            {
                foreach (string line in File.ReadAllLines(file))
                {
                    if (line.TrimStart().StartsWith("//")) continue;
                    StringAssert.DoesNotContain("Research.EraAvailability", line, file);
                }
            }
        }
    }
}
