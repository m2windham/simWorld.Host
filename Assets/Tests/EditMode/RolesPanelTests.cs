using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SimWorld.God.View;
using SimWorld.Sim;
using SimWorldHost.UI;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// The Roles screen (<see cref="RolesPanel"/>): the catalogue in the core's order with office roles marked,
    /// who holds which role from the roster, and Here / Everywhere through
    /// <see cref="GodCommands.ApplyRoleToSettlement"/> and <see cref="GodCommands.ApplyRoleToCivilization"/> with
    /// the core's answer shown verbatim.
    /// </summary>
    public sealed class RolesPanelTests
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
        public void WithNoSettlementOpenThereIsNoHereAndNoRoster()
        {
            UiShell shell = _world.NewShell();
            Assert.IsTrue(shell.RegisterTabs.Click(RegisterTab.Roles));
            Assert.AreEqual("Roles", shell.Register.ShownTitle);
            RolesPanel panel = shell.Register.Roles;
            Assert.AreEqual(RolesPanel.NoSettlement, panel.ShownHolders);
            Assert.AreEqual(RoleCatalogue.Roles().Count + 1, panel.ShownRows.Count);
            foreach (string row in panel.ShownRows)
                Assert.IsTrue(row.EndsWith(" | " + RolesPanel.EverywhereLabel) || row.EndsWith(" | " + RolesPanel.ClearEverywhereLabel),
                    "No tile, no Here: " + row);
            Assert.IsFalse(panel.Click(RoleCatalogue.Roles()[0].DefName, everywhere: false));
        }

        [Test]
        public void TheRowsAreTheCatalogueInItsOrderWithOfficeRolesMarked()
        {
            UiShell shell = _world.StartedShell(out int tile);
            shell.RegisterTabs.Click(RegisterTab.Roles);
            RolesPanel panel = shell.Register.Roles;

            IReadOnlyList<RoleOption> roles = RoleCatalogue.Roles();
            SettlementRoster roster = GodViewSnapshot.CitizensOf(tile);
            Assert.Greater(roles.Count, 0, "Content holds roles, so this test proved nothing.");
            Assert.AreEqual(roles.Count + 1, panel.ShownRows.Count);
            StringAssert.StartsWith(RolesPanel.NoRoleLabel + " | ", panel.ShownRows[0]);
            for (int i = 0; i < roles.Count; i++)
            {
                RoleOption r = roles[i];
                Assert.AreEqual(
                    r.Label + " | " + RolesPanel.OfficeText(r) + " | " + RolesPanel.EmphasisText(r) + " | held by "
                    + RolesPanel.HeldBy(r.DefName, roster) + " here | " + RolesPanel.HereLabel(roster.Citizens.Count, clears: false)
                    + ", " + RolesPanel.EverywhereText(clears: false),
                    panel.ShownRows[i + 1], $"'{r.DefName}' as the catalogue gave it.");
                foreach (string work in r.EmphasizedWorkTypeLabels) StringAssert.Contains(work, panel.ShownRows[i + 1]);
                if (r.OfficeDefName != null)
                {
                    StringAssert.Contains(RolesPanel.OfficeText(r), panel.ShownRows[i + 1], "An office role is marked, not hidden.");
                    StringAssert.Contains("(" + SimWorld.Map.View.DefLabels.LabelOf(r.OfficeDefName) + ")", panel.ShownRows[i + 1],
                        "Marked by the office's name, as content labels it.");
                }
            }
            Assert.AreEqual(RolesPanel.HoldersText(roster, roles), panel.ShownHolders);
        }

        [Test]
        public void HereAppliesToTheOpenSettlementAndTheRosterShowsIt()
        {
            UiShell shell = _world.StartedShell(out int tile);
            shell.RegisterTabs.Click(RegisterTab.Roles);
            RolesPanel panel = shell.Register.Roles;

            RoleOption role = RoleCatalogue.Roles().First(r => r.OfficeDefName == null);
            Assert.IsTrue(panel.Click(role.DefName, everywhere: false));
            StringAssert.StartsWith(role.Label + " applied to ", panel.ShownFeedback, "The core's sentence.");

            SettlementRoster after = GodViewSnapshot.CitizensOf(tile);
            int holders = after.Citizens.Count(c => c.RoleDefName == role.DefName);
            Assert.Greater(holders, 0, "The click went through the core.");
            StringAssert.Contains(" | held by " + holders + " here | ", panel.ShownRows.First(r => r.StartsWith(role.Label + " | ")));
            Assert.AreEqual(RolesPanel.HoldersText(after, RoleCatalogue.Roles()), panel.ShownHolders, "Re-read at once.");
            StringAssert.Contains(": " + role.Label, panel.ShownHolders);

            // No role, everywhere: the core clears it across the civilization.
            Assert.IsTrue(panel.Click(null, everywhere: true));
            StringAssert.StartsWith("No role (cleared) applied to ", panel.ShownFeedback);
            Assert.AreEqual(0, GodViewSnapshot.CitizensOf(tile).Citizens.Count(c => c.RoleDefName == role.DefName));
        }

        [Test]
        public void EverywhereAppliesAcrossTheCivilization()
        {
            UiShell shell = _world.StartedShell(out int tile);
            shell.RegisterTabs.Click(RegisterTab.Roles);
            RolesPanel panel = shell.Register.Roles;

            RoleOption role = RoleCatalogue.Roles().First(r => r.OfficeDefName == null);
            Assert.IsTrue(panel.Click(role.DefName, everywhere: true));
            StringAssert.StartsWith(role.Label + " applied to ", panel.ShownFeedback);
            StringAssert.EndsWith(" citizen(s) across the civilization.", panel.ShownFeedback, "The core's sentence.");
            Assert.Greater(GodViewSnapshot.CitizensOf(tile).Citizens.Count(c => c.RoleDefName == role.DefName), 0);
        }

        [Test]
        public void AnUnknownRoleIsShownAsTheCoreNamedIt()
        {
            var roles = RoleCatalogue.Roles();
            Assert.AreEqual("no role", RolesPanel.RoleLabel(null, roles));
            Assert.AreEqual("NotARole", RolesPanel.RoleLabel("NotARole", roles));
            Assert.AreEqual(roles[0].Label, RolesPanel.RoleLabel(roles[0].DefName, roles));
        }
    }
}
