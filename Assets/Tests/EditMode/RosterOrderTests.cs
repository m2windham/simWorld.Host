using System.Collections.Generic;
using NUnit.Framework;
using SimWorld.God.View;
using SimWorldHost.UI;

namespace SimWorldHost.Tests
{
    /// <summary>The People page's order and bars: lowest mood first by default, a column head orders by it and a second
    /// click turns it, the untracked and the dead last.</summary>
    public sealed class RosterOrderTests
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

        [TestCase(RosterSort.Mood, RosterSort.Mood, false, "Mood  ↑")]
        [TestCase(RosterSort.Mood, RosterSort.Mood, true, "Mood  ↓")]
        [TestCase(RosterSort.Name, RosterSort.Mood, false, "Name")]
        public void TheHeadInForceCarriesAnArrow(RosterSort column, RosterSort sort, bool descending, string expected)
        {
            Assert.AreEqual(expected, RosterPanel.HeadText(column, sort, descending));
        }

        [Test]
        public void LowestMoodComesFirstAndAHeadReordersAndTurns()
        {
            UiShell shell = _world.StartedShell(out int tile);
            SettlementRoster roster = GodViewSnapshot.CitizensOf(tile);
            Assume.That(roster.Citizens.Count, Is.GreaterThan(1));
            RosterPanel panel = shell.Register.Roster;
            panel.Render(roster);
            Assert.AreEqual(RosterSort.Mood, panel.Sort, "Mood by default.");
            Assert.IsFalse(panel.Descending, "Lowest first.");

            var order = new List<int>();
            RosterPanel.Order(roster.Citizens, RosterSort.Mood, false, order);
            float? last = null;
            foreach (int i in order)
            {
                CitizenLine c = roster.Citizens[i];
                if (c.Dead || !c.MoodLevel.HasValue || c.MoodFidelity == CitizenFidelity.NotTracked) continue;
                if (last.HasValue) Assert.GreaterOrEqual(c.MoodLevel.Value, last.Value, "Lowest mood first.");
                last = c.MoodLevel;
            }
            StringAssert.StartsWith(roster.Citizens[order[0]].Name + " |", panel.ShownRows[0], "The page draws that order.");

            panel.SortBy(RosterSort.Name);
            RosterPanel.Order(roster.Citizens, RosterSort.Name, false, order);
            StringAssert.StartsWith(roster.Citizens[order[0]].Name + " |", panel.ShownRows[0]);
            panel.SortBy(RosterSort.Name);
            Assert.IsTrue(panel.Descending, "A second click turns it.");
            RosterPanel.Order(roster.Citizens, RosterSort.Name, true, order);
            StringAssert.StartsWith(roster.Citizens[order[0]].Name + " |", panel.ShownRows[0]);
            Assert.AreEqual(roster.Citizens.Count, panel.ShownRows.Count, "Everyone is still listed.");
        }
    }
}
