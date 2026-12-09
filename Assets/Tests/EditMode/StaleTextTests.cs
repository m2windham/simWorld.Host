using System.Linq;
using NUnit.Framework;
using SimWorld.God.View;
using SimWorld.Sim;
using SimWorldHost.UI;
using UnityEngine;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// What the playtest found left on screen after it stopped being true: a research-focus answer after the
    /// project moved on, an edict answer after the edict lapsed; and the work grid's column names, which
    /// scrolled away with the citizens.
    /// </summary>
    public sealed class StaleTextTests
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

        [Test]
        public void TheResearchAnswerGoesOnceTheFocusMovesOn()
        {
            UiShell shell = _world.StartedShell(out int _);
            shell.RegisterTabs.Click(RegisterTab.Research);
            ResearchPanel panel = shell.Register.Research;

            ResearchProjectOption[] open = GodViewSnapshot.Capture().Research.Projects
                .Where(p => p.CanStartNow && !p.IsFinished && !p.IsCurrent).ToArray();
            if (open.Length < 2) Assert.Inconclusive("Fewer than two startable projects.");
            Assert.IsTrue(panel.ClickStudy(open[0].DefName));
            Assert.IsNotNull(panel.ShownFeedback);

            panel.Render(GodViewSnapshot.Capture().Research);
            Assert.IsNotNull(panel.ShownFeedback, "Still true: it stays.");

            Assert.AreEqual(GodCommandOutcome.Done, GodCommands.SetResearchProject(open[1].DefName).Outcome);
            panel.Render(GodViewSnapshot.Capture().Research);
            Assert.IsNull(panel.ShownFeedback, "The focus it named is no longer the focus.");
        }

        [Test]
        public void TheEdictAnswerGoesOnceTheEdictIsNoLongerAsItSaid()
        {
            UiShell shell = _world.StartedShell(out int _);
            StyledEdictPanel panel = shell.Edicts;
            EdictOption pick = GodViewSnapshot.Capture().Edicts.FirstOrDefault(e => e.Availability == EdictAvailability.Available);
            if (pick == null) Assert.Inconclusive("No edict can be issued at the start.");

            shell.ToggleEdicts();   // the Edicts button: the build column, its drawer open
            Assert.IsTrue(panel.Click(pick.DefName));
            Assert.IsNotNull(panel.ShownFeedback);
            panel.Render(GodViewSnapshot.Capture().Edicts);
            Assert.IsNotNull(panel.ShownFeedback, "Still in force: the answer stays.");

            GodCommands.RescindEdict(pick.DefName);
            panel.Render(GodViewSnapshot.Capture().Edicts);
            Assert.IsNull(panel.ShownFeedback, "Rescinded since: \"issued\" is no longer so.");
        }

        [Test]
        public void TheWorkGridsColumnNamesStayWhileTheRowsScroll()
        {
            UiShell shell = _world.StartedShell(out int _);
            shell.RegisterTabs.Click(RegisterTab.Work);
            WorkPrioritiesPanel work = shell.Register.Work;
            Assert.IsTrue(work.HeadersFrozen, "The names are outside the scrolling rows.");
            Assert.Greater(work.ShownColumns.Count(), 0);

            var rows = (RectTransform)work.transform.Find("RowsView/Rows");
            Assert.IsNotNull(rows);
            rows.anchoredPosition = new Vector2(-120f, 300f);   // scrolled right and down
            work.FollowScroll();
            Assert.AreEqual(UiStyle.Padding - 120f, work.HeaderOffset, 1e-3f, "Sideways, the names keep their columns.");
        }
    }
}
