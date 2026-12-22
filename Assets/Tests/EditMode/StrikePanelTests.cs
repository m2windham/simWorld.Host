using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using SimWorld.God.View;
using SimWorld.Sim;
using SimWorldHost.UI;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// The Strike screen (<see cref="StrikePanel"/>, <see cref="StrikeTerms"/>): a row per option the seam lists
    /// (<see cref="GodViewSnapshot.StrikeOptions"/>), a party size bounded by the option's
    /// <see cref="StrikeOptionView.AbleFighters"/>, Send through <see cref="GodCommands.StrikeCamp"/> with the core's
    /// answer shown verbatim, a refused option's own reason in place of the controls, and the parties away
    /// (<see cref="GodViewSnapshot.StrikesUnderway"/>).
    ///
    /// <para/>The tests under "the words" need no world (views are built as the core builds them; their
    /// constructors are internal). The rest start a populated game, as <see cref="DiplomacyPanelTests"/> does.
    /// </summary>
    public sealed class StrikePanelTests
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

        private static StrikeOptionView Option(
            int able = 5, int people = 12, int fighting = 7, float days = 2.5f, bool can = true, string reason = "") =>
            (StrikeOptionView)Activator.CreateInstance(typeof(StrikeOptionView), BindingFlags.NonPublic | BindingFlags.Instance, null,
                new object[] { 101, "Oakmere", able, 202, "Cinder Hollow", "Ashen Band", "F_Ash", people, fighting, days, can, reason },
                CultureInfo.InvariantCulture);

        private static StrikeUnderwayView Party(bool home, int depart = 0, int arrive = 90000, int back = 180000) =>
            (StrikeUnderwayView)Activator.CreateInstance(typeof(StrikeUnderwayView), BindingFlags.NonPublic | BindingFlags.Instance, null,
                new object[] { 101, "Oakmere", 202, "Cinder Hollow", "Ashen Band", 5, 4, depart, arrive, back, home },
                CultureInfo.InvariantCulture);

        // ---- the words ----

        [Test]
        public void ARowNamesTheTownTheBandTheCampTheMarchTheCampsStrengthAndTheTownsFighters()
        {
            StrikeOptionView o = Option();
            Assert.AreEqual("From Oakmere: Ashen Band at Cinder Hollow", StrikeTerms.Title(o));
            Assert.AreEqual("2.5 days' march each way. The camp holds 12 people, 7 of them fighting. Oakmere has 5 fit to fight.",
                StrikeTerms.Details(o));
            Assert.AreEqual("1 day's march each way", StrikeTerms.MarchText(1f));
            Assert.AreEqual("12 days' march each way", StrikeTerms.MarchText(12.4f), "Whole days from ten up, as the core rounds.");
            Assert.AreEqual("The camp holds 1 person, 1 of them fighting.", StrikeTerms.CampText(1, 1));
        }

        [Test]
        public void ThePartySizeStaysBetweenOneAndWhatTheOptionSaysTheTownCanSend()
        {
            Assert.AreEqual(1, StrikeTerms.ClampFighters(0, 5));
            Assert.AreEqual(1, StrikeTerms.ClampFighters(-3, 5));
            Assert.AreEqual(3, StrikeTerms.ClampFighters(3, 5));
            Assert.AreEqual(5, StrikeTerms.ClampFighters(9, 5));
            Assert.AreEqual(0, StrikeTerms.ClampFighters(3, 0), "A town with nobody fit sends nobody.");
            Assert.AreEqual("Send 1 fighter", StrikeTerms.SendLabel(1));
            Assert.AreEqual("Send 4 fighters", StrikeTerms.SendLabel(4));
        }

        [Test]
        public void APartyAwaySaysWhereFromAndWhenItReachesTheCampAndIsHome()
        {
            int hour = GenDate.TicksPerHour, day = GenDate.TicksPerDay;
            StrikeUnderwayView outbound = Party(home: false, arrive: day + 6 * hour, back: 4 * day + 2 * hour);
            Assert.AreEqual("From Oakmere against Ashen Band at Cinder Hollow: 5 set out, 4 alive.", StrikeTerms.PartyTitle(outbound));
            Assert.AreEqual("Reaches the camp in 1 day 6 hours, home in 4 days 2 hours.", StrikeTerms.PartyWhen(outbound, 0));
            StrikeUnderwayView homeward = Party(home: true, arrive: day, back: 3 * day);
            Assert.AreEqual("Marching home, back in 2 days.", StrikeTerms.PartyWhen(homeward, day));
            Assert.AreEqual("Marching home, back in under an hour.", StrikeTerms.PartyWhen(homeward, 4 * day), "Never a negative time.");
            Assert.AreEqual("From Oakmere at Cinder Hollow: 2 set out, 0 alive.", StrikeTerms.PartyTitle("Oakmere", "", "Cinder Hollow", 2, 0));
        }

        // ---- the screen, without a world ----

        [Test]
        public void ARefusedOptionShowsTheCoresReasonVerbatimAndNoControls()
        {
            const string reason = "Fighters from Oakmere are already away, marching on Cinder Hollow.";
            StrikePanel panel = _world.NewShell().Register.Strike;
            panel.Render(new[] { Option(can: false, reason: reason) }, Array.Empty<StrikeUnderwayView>(), 0);

            Assert.AreEqual(reason, panel.ShownReason(101, 202));
            StringAssert.EndsWith(" | " + reason, panel.ShownRows.Single());
            Assert.IsFalse(panel.ClickSend(101, 202), "No Send on a refused option.");
            Assert.IsFalse(panel.ClickStep(101, 202, StrikeTerms.MoreLabel));
            Assert.AreEqual(0, panel.SetFighters(101, 202, 3));
            Assert.AreEqual(StrikeTerms.NoneAway, panel.ShownNoneAway);
        }

        [Test]
        public void ThePickerStepsWithinOneAndTheTownsFightersAndKeepsItsPickAcrossARender()
        {
            StrikePanel panel = _world.NewShell().Register.Strike;
            StrikeOptionView[] options = { Option(able: 3) };
            panel.Render(options, Array.Empty<StrikeUnderwayView>(), 0);

            Assert.AreEqual(StrikePanel.DefaultFighters(3, 7), panel.PickedFighters(101, 202),
                "A new row starts at the camp's fighters, capped at what the town can send.");
            Assert.AreEqual(3, panel.PickedFighters(101, 202));
            panel.ClickStep(101, 202, StrikeTerms.FewerLabel);
            panel.ClickStep(101, 202, StrikeTerms.FewerLabel);
            Assert.IsNull(panel.ShownReason(101, 202));
            Assert.IsTrue(panel.ClickStep(101, 202, StrikeTerms.FewerLabel));
            Assert.AreEqual(1, panel.PickedFighters(101, 202), "Never below one.");
            panel.ClickStep(101, 202, StrikeTerms.MoreLabel);
            panel.ClickStep(101, 202, StrikeTerms.MoreLabel);
            panel.ClickStep(101, 202, StrikeTerms.MoreLabel);
            Assert.AreEqual(3, panel.PickedFighters(101, 202), "Never above what the option says the town can send.");
            panel.ClickStep(101, 202, StrikeTerms.FewerLabel);
            Assert.AreEqual(2, panel.PickedFighters(101, 202));

            panel.Render(options, Array.Empty<StrikeUnderwayView>(), 0);
            Assert.AreEqual(2, panel.PickedFighters(101, 202), "The pick survives a refresh.");
            StringAssert.EndsWith(" | -, 2, +, All, Send 2 fighters", panel.ShownRows.Single());

            panel.Render(new[] { Option(able: 1) }, Array.Empty<StrikeUnderwayView>(), 0);
            Assert.AreEqual(1, panel.PickedFighters(101, 202), "Fewer fit now: the pick falls to what the town can send.");
            panel.ClickStep(101, 202, StrikeTerms.AllLabel);
            Assert.AreEqual(1, panel.PickedFighters(101, 202));
        }

        // ---- the screen, on a running world ----

        /// <summary>A populated start, a war declared on a rival if none is hostile yet, and the Strike tab open.</summary>
        private StrikePanel OpenOnWar(out UiShell shell)
        {
            shell = _world.StartedShell(out int _, solo: false);
            if (GodViewSnapshot.Capture().StrikeOptions.Count == 0)
            {
                FactionRelationView rival = GodViewSnapshot.Capture().Civilizations.FirstOrDefault(c => !c.AtWar && !c.Defeated);
                if (rival != null) GodCommands.DeclareWar(rival.CivilizationId);
            }
            Assert.IsTrue(shell.RegisterTabs.Click(RegisterTab.Strike));
            Assert.AreEqual("Strikes", shell.Register.ShownTitle);
            shell.Refresh();
            return shell.Register.Strike;
        }

        [Test]
        public void TheRowsAreTheSeamsOptionsAndARefusedOneShowsItsReason()
        {
            StrikePanel panel = OpenOnWar(out UiShell _);
            GodViewSnapshot snapshot = GodViewSnapshot.Capture();
            IReadOnlyList<StrikeOptionView> options = snapshot.StrikeOptions;
            if (options.Count == 0) Assert.Inconclusive("No enemy camp was within march of the start; the rows were not exercised.");

            Assert.IsNull(panel.ShownEmpty);
            Assert.AreEqual(options.Count, panel.ShownRows.Count);
            for (int i = 0; i < options.Count; i++)
            {
                StrikeOptionView o = options[i];
                StringAssert.StartsWith(StrikeTerms.Title(o) + " | " + StrikeTerms.Details(o) + " | ", panel.ShownRows[i]);
                if (o.CanStrike) Assert.IsNull(panel.ShownReason(o.FromTile, o.CampTile));
                else
                {
                    Assert.AreEqual(o.Reason, panel.ShownReason(o.FromTile, o.CampTile), "The core's own reason.");
                    Assert.IsFalse(panel.ClickSend(o.FromTile, o.CampTile));
                }
            }
        }

        [Test]
        public void SendGoesThroughTheCoreAndTheStaleRowsRefusalIsTheCoresVerbatim()
        {
            StrikePanel panel = OpenOnWar(out UiShell shell);
            StrikeOptionView o = GodViewSnapshot.Capture().StrikeOptions.FirstOrDefault(x => x.CanStrike);
            if (o == null) Assert.Inconclusive("No strike could go from the start; Send was not exercised.");
            Assert.AreEqual(StrikeTerms.NoneAway, panel.ShownNoneAway);

            int want = Math.Min(2, o.AbleFighters);
            Assert.AreEqual(want, panel.SetFighters(o.FromTile, o.CampTile, want));
            Assert.IsTrue(panel.ClickSend(o.FromTile, o.CampTile));
            StringAssert.StartsWith(want + (want == 1 ? " fighter" : " fighters") + " left " + o.FromName, panel.ShownFeedback,
                "The core's answer, verbatim.");

            GodViewSnapshot after = GodViewSnapshot.Capture();
            StrikeUnderwayView party = after.StrikesUnderway.Single(p => p.FromTile == o.FromTile);
            Assert.AreEqual(want, party.Sent);
            Assert.AreEqual(StrikeTerms.PartyTitle(party) + " " + StrikeTerms.PartyWhen(party, after.TicksGame), panel.ShownParties.Single());
            Assert.IsNull(panel.ShownNoneAway);
            StrikeOptionView now = after.StrikeOptions.Single(x => x.FromTile == o.FromTile && x.CampTile == o.CampTile);
            Assert.IsFalse(now.CanStrike, "Precondition: the core refuses a second party from the same town.");
            Assert.AreEqual(now.Reason, panel.ShownReason(o.FromTile, o.CampTile), "The re-read row shows the core's reason.");

            // A row drawn before the party left still offers Send; the core refuses it, in its words.
            panel.Render(new[] { o }, Array.Empty<StrikeUnderwayView>(), after.TicksGame);
            GodCommandResult expected = GodCommands.StrikeCamp(o.FromTile, o.CampTile, 1);
            Assert.AreEqual(GodCommandOutcome.Refused, expected.Outcome);
            Assert.IsTrue(panel.ClickSend(o.FromTile, o.CampTile), "The stale row still offers it.");
            Assert.AreEqual(expected.Reason, panel.ShownFeedback);
        }
    }
}
