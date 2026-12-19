using System.Collections.Generic;
using NUnit.Framework;
using SimWorld.God.View;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorldHost.UI;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// The Chronicle screen keeps the town's toll in view above its entries (<see cref="LossTally"/>, from the core's
    /// <see cref="LossSummary"/>): how many died and of what, how many buildings were lost, and who and what took
    /// them on the hover. Engagement studies, feedback: deaths should be legible; the core already counts the causes.
    /// </summary>
    public sealed class LossTallyTests
    {
        private static KeyValuePair<DeathCause, int> C(DeathCause cause, int n) => new KeyValuePair<DeathCause, int>(cause, n);
        private static KeyValuePair<string, int> S(string source, int n) => new KeyValuePair<string, int>(source, n);

        // ---- the words (pure) ----

        [Test]
        public void NothingLostShowsNoTally()
        {
            Assert.IsNull(LossTally.Line(null));
            Assert.IsNull(LossTally.Line(0, new List<KeyValuePair<DeathCause, int>>(), 0));
        }

        [Test]
        public void TheDeadAreCountedByCauseMostFirstThenTheBuildings()
        {
            string line = LossTally.Line(12, new[] { C(DeathCause.Starvation, 4), C(DeathCause.Injury, 5), C(DeathCause.Exposure, 3) }, 7);
            Assert.AreEqual(LossTally.Head + "12 people (5 to wounds, 4 to hunger, 3 to cold or heat)  ·  7 buildings", line);
        }

        [Test]
        public void OnePersonAndOneBuildingReadInTheSingular()
        {
            Assert.AreEqual(LossTally.Head + "1 person (1 to old age)", LossTally.Line(1, new[] { C(DeathCause.Age, 1) }, 0));
            Assert.AreEqual(LossTally.Head + "1 building", LossTally.Line(0, null, 1));
        }

        [Test]
        public void EveryCauseHasPlayerWords()
        {
            foreach (DeathCause cause in System.Enum.GetValues(typeof(DeathCause)))
            {
                string words = LossTally.CauseWords(cause);
                Assert.IsFalse(string.IsNullOrEmpty(words));
                Assert.AreNotEqual(cause.ToString(), words, "The enum's code name never reaches the screen.");
            }
        }

        [Test]
        public void TheHoverNamesWhoAndWhatTookThemMostFirst()
        {
            string tip = LossTally.Tip(new[] { S("ManhunterPack", 3), S("RaidEnemy", 5) }, new[] { S("Earthquake", 2) },
                d => d == "ManhunterPack" ? "maddened beasts" : d == "RaidEnemy" ? "raid" : "earthquake");
            Assert.AreEqual("Raid: 5 people\nMaddened beasts: 3 people\nEarthquake: 2 buildings", tip);
            Assert.IsNull(LossTally.Tip(new KeyValuePair<string, int>[0], null, d => d));
        }

        [Test]
        public void TheHoverAccountsForEveryDeathWithTheUnblamedAsOtherCauses()
        {
            // Release verify, Dec 18: three dead on the line, a hover naming only the earthquake.
            string tip = LossTally.Tip(new[] { S("Earthquake", 1) }, 2, new KeyValuePair<string, int>[0], d => "earthquake");
            Assert.AreEqual("Earthquake: 1 person\nOther causes: 2 people", tip);
            Assert.AreEqual("Other causes: 1 person", LossTally.Tip(new KeyValuePair<string, int>[0], 1, null, d => d));
        }

        // ---- the screen ----

        private PanelTestWorld _world;

        [SetUp]
        public void SetUp()
        {
            CoreContentBootstrap.EnsureLoaded();
            _world = new PanelTestWorld();
        }

        [TearDown]
        public void TearDown() => _world.Dispose();

        [Test]
        public void TheChronicleShowsTheCoresTollAboveItsEntries()
        {
            UiShell shell = _world.StartedShell(out _);
            shell.RegisterTabs.Click(RegisterTab.Chronicle);
            shell.Register.Render(GodViewSnapshot.Capture());
            Assert.IsNull(shell.Register.Chronicle.ShownLosses, "A new town has lost nothing, and says nothing.");

            Find.Storyteller.deaths.Record(DeathCause.Injury);
            Find.Storyteller.deaths.RecordAttributed("ManhunterPack");
            GodViewSnapshot snap = GodViewSnapshot.Capture();
            shell.Register.Render(snap);

            Assert.AreEqual(LossTally.Line(snap.Losses, SettlementStatusBar.FindFocused(snap)?.NutritionPerDay ?? 0f),
                shell.Register.Chronicle.ShownLosses);
            StringAssert.Contains("1 to wounds", shell.Register.Chronicle.ShownLosses);
            StringAssert.Contains(": 1 person", shell.Register.Chronicle.ShownLossesTip);
            StringAssert.DoesNotContain("ManhunterPack", shell.Register.Chronicle.ShownLossesTip, "The source is named in content's words.");
        }
    }
}
