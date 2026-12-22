using System.Linq;
using NUnit.Framework;
using SimWorld.God.View;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorldHost.UI;
using UnityEngine;
using UnityEngine.UI;
using HostDecisionKind = SimWorldHost.UI.DecisionKind;

namespace SimWorldHost.Tests
{
    /// <summary>The era's civic path (UX 2.5, core C2): the decision card, the path page with one card per path and
    /// the core's answer verbatim, the badge's path line, and the era-change ceremony, against a real game.</summary>
    public sealed class EraPathTests
    {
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
        public void EffectLinesTakeTheirSidesInk()
        {
            Color ink = Color.black, good = Color.green, bad = Color.red;
            string[] lines = { "One more edict can stand at once.", "Research speed -15%.", "Pain shock threshold +10%." };
            string sided = EraPathPage.EffectText(lines, new[] { 1, -1, 0 }, ink, good, bad);
            string[] drawn = sided.Split('\n');
            Assert.AreEqual(3, drawn.Length, "One line each.");
            StringAssert.StartsWith("<color=#00FF00>+  <noparse>One more edict", drawn[0], "A gain in the good ink.");
            StringAssert.StartsWith("<color=#FF0000>−  <noparse>Research speed", drawn[1], "A cost in the bad.");
            StringAssert.StartsWith("<color=#000000>•  <noparse>Pain shock", drawn[2], "Neutral in the ink.");
            StringAssert.Contains("<noparse>Research speed -15%.</noparse></color>", sided, "The core's words, whole and untouched.");

            string plain = EraPathPage.EffectText(lines, null, ink, good, bad);
            Assert.AreEqual(3, plain.Split('\n').Count(l => l.StartsWith("<color=#000000>")), "No sides: all in the ink.");
        }

        [Test]
        public void ThePageAndCardSayItInWords()
        {
            Assert.AreEqual("The Bronze Age", EraPathPage.AgeText("Bronze Age"));
            Assert.AreEqual("The Agrarian", EraPathPage.AgeText("The Agrarian"));
            var d = new Decision(HostDecisionKind.EraPath, "erapath:Bronze", "Choose the path of the bronze age", "3 days");
            Assert.AreEqual("A new era  ·  3 days left", DecisionChip.KickerText(d, 1));
            Assert.AreEqual("Choose the path", DecisionChip.ButtonText(HostDecisionKind.EraPath));
        }

        [TestCase(-1, 2, false, TestName = "A load or a new game is no era reached")]
        [TestCase(2, 2, false, TestName = "The same era is no era reached")]
        [TestCase(2, 3, true, TestName = "A step up within the game is")]
        public void OnlyAStepUpIsCelebrated(int seen, int order, bool celebrates)
        {
            Assert.AreEqual(celebrates, EraCeremony.Celebrates(seen, order));
        }

        [Test]
        public void TheCrossfadeDimsThenComesBack()
        {
            Assert.AreEqual(1f, EraCeremony.FadeAlpha(0f));
            Assert.AreEqual(EraCeremony.DimAlpha, EraCeremony.FadeAlpha(EraCeremony.DimSeconds), 1e-4f);
            Assert.AreEqual(1f, EraCeremony.FadeAlpha(EraCeremony.DimSeconds + EraCeremony.BrightenSeconds), 1e-4f);
            Assert.AreEqual(0f, EraCeremony.Ease(0f));
            Assert.AreEqual(0.5f, EraCeremony.Ease(0.5f), 1e-4f);
            Assert.AreEqual(1f, EraCeremony.Ease(2f));
        }

        // Moves the civilization into the next era and opens its path choice as the turn does. A real turn also waits
        // on the era's conditions (a test start does not meet them), so the research is learned the setup way and the
        // core's own turn handler for paths is called, as the core's EraPathTests do.
        private static EraPathView TurnAnEra()
        {
            // On until the era brings new chrome (out of the stone ages), so the ceremony has a theme to cross to.
            int from = Find.ResearchManager.CurrentEra.order;
            UiTheme start = UiTheme.ForEra(from);
            for (int guard = 0; guard < 8 && UiTheme.ForEra(Find.ResearchManager.CurrentEra.order) == start; guard++)
            {
                int now = Find.ResearchManager.CurrentEra.order;
                foreach (ResearchProjectDef p in SimWorld.Defs.DefDatabase<ResearchProjectDef>.AllDefsListForReading)
                    if (p.era != null && p.era.order <= now) Find.ResearchManager.SetProjectFinishedForSetup(p);
                if (Find.ResearchManager.CurrentEra.order == now) break;
            }
            Assume.That(UiTheme.ForEra(Find.ResearchManager.CurrentEra.order), Is.Not.SameAs(start), "An era with new chrome is entered.");
            Find.God.EraPaths.Notify_EraReached(Find.ResearchManager.CurrentEra);
            EraPathView path = GodViewSnapshot.Capture().Era.Path;
            Assume.That(path, Is.Not.Null, "The next era offers paths.");
            Assume.That(path.AwaitingChoice, "The turn opens the choice.");
            return path;
        }

        [Test]
        public void AnEraTurnOffersItsPathsAndChooseTakesOne()
        {
            UiShell shell = _world.StartedShell(out int _);
            shell.Refresh(); // the game's era, seen once: the baseline an era reached is measured from
            int before = GodViewSnapshot.Capture().Era.CurrentEraOrder;
            EraPathView path = TurnAnEra();
            shell.Refresh();

            // The turn is an era reached: the ceremony runs, and ends with the era's own chrome.
            Assert.IsTrue(shell.Ceremony.Running, "An era reached starts the ceremony.");
            shell.Ceremony.Step(Time.unscaledTime + 10f);
            Assert.IsFalse(shell.Ceremony.Running);
            EraOutlook era = GodViewSnapshot.Capture().Era;
            Assert.Greater(era.CurrentEraOrder, before);
            Assert.AreSame(UiTheme.ForEra(era.CurrentEraOrder), UiStyle.Theme);

            // The badge names the path the town took, with the time to choose.
            Assert.AreEqual(SettlementStatusBar.PathText(path), shell.StatusBar.ShownPath);
            StringAssert.StartsWith("Path: " + path.CurrentPathLabel, shell.StatusBar.ShownPath);

            // Its decision opened the page (or waits on the card for it, behind another decision that came first).
            if (!shell.EraPath.Open)
            {
                Assert.IsTrue(shell.Decisions.Pending.Any(p => p.Kind == HostDecisionKind.EraPath), "The choice waits on the card.");
                shell.OpenEraPath();
            }
            Assert.IsTrue(shell.EraPath.Open);
            Assert.IsFalse(shell.StockCornerShown, "The page stands where the stock card does (1280x720).");
            Assert.IsFalse(shell.Decisions.Pending.Any(p => p.Kind == HostDecisionKind.EraPath), "The page answers it, not the card.");

            // The paths taken so far (REQ_010), on the page and on the badge's tip, the town's own picks marked.
            var history = GodViewSnapshot.Capture().Era.PathHistory;
            Assume.That(history.Count, Is.GreaterThan(0), "The era just reached has a path.");
            string taken = EraPathPage.HistoryText(history);
            Assert.AreEqual("Paths taken: " + taken, shell.EraPath.ShownHistory);
            StringAssert.EndsWith("Paths taken: " + taken, shell.StatusBar.ShownBadgeTip);
            StringAssert.Contains(path.CurrentPathLabel + " (default)", taken, "The town's own pick, not the player's.");
            // Each effect line's side is the core's.
            foreach (EraPathOption o in path.Options)
                CollectionAssert.AreEqual(o.EffectLines.Select(e => (int)e.Side).ToList(), EraPathPage.EffectSides(o).ToList());
            Assert.AreEqual(EraPathPage.AgeText(era.CurrentEraLabel), shell.EraPath.ShownAge);
            Assert.AreEqual(EraPathPage.WindowText(path), shell.EraPath.ShownWindow);
            CollectionAssert.AreEqual(path.Options.Select(o => o.Label).ToList(), shell.EraPath.ShownPaths.ToList());
            Assert.GreaterOrEqual(path.Options.Count, 2, "An era offers a real choice.");
            foreach (Button b in shell.EraPath.ChooseButtons)
                Assert.AreEqual(Lever.ChooseEraPath, b.GetComponent<UiLever>().Lever);

            // Choosing another path takes it at once; the page closes on it.
            int other = path.Options.ToList().FindIndex(o => !o.IsCurrent && o.CanChoose);
            Assume.That(other, Is.GreaterThanOrEqualTo(0), "Another path can be taken.");
            Assert.IsTrue(shell.EraPath.ClickChoose(other), "Choose asks twice; the second press takes the path.");
            EraPathView after = GodViewSnapshot.Capture().Era.Path;
            Assert.AreEqual(path.Options[other].DefName, after.CurrentPathDefName);
            Assert.IsTrue(after.ChosenByPlayer);
            Assert.IsFalse(shell.EraPath.Open, "A path taken closes the page.");

            // Read again from the badge: one pick per era, so every Choose is now the core's refusal, in its words.
            shell.OpenEraPath();
            Assert.IsTrue(shell.EraPath.Open);
            Assert.IsTrue(shell.EraPath.ChooseButtons.All(b => !b.interactable), "Nothing left to choose.");
            string handle = after.Options[0].DefName;
            shell.EraPath.Choose(handle);
            Assert.AreEqual(GodCommands.ChooseEraPath(handle).Reason, shell.EraPath.ShownAnswer);
            Assert.IsNotEmpty(shell.EraPath.ShownAnswer);

            // A register page opened over it takes its place rather than sitting under it.
            shell.OpenTab(RegisterTab.Citizens);
            Assert.IsFalse(shell.EraPath.Open, "Opening a register page closes the path page.");
        }

        [Test]
        public void TheFirstEraHasNoPathLine()
        {
            UiShell shell = _world.StartedShell(out int _);
            Assume.That(GodViewSnapshot.Capture().Era.Path, Is.Null, "The start era offers no path.");
            shell.Refresh();
            Assert.IsNull(shell.StatusBar.ShownPath);
            shell.OpenEraPath();
            Assert.IsFalse(shell.EraPath.Open, "No path, no page.");
        }
    }
}
