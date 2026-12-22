using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using SimWorld.God.View;
using SimWorld.Map.View;
using SimWorldHost.UI;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// Acts that are hard to undo ask twice (<see cref="ConfirmState"/>, <see cref="UiConfirm"/>), a double-click's
    /// tail is ignored (<see cref="ClickGuard"/>), and the words around them: the order of the peoples on the
    /// diplomacy page, what declaring war costs, a war party's odds and its starting size, whom a role button reaches,
    /// an office by its label, and a caravan's time spelled out. All pure: no world, no frame; the clock is passed in.
    /// </summary>
    public sealed class ConfirmAndTradeTests
    {
        // ---- the double-click guard ----

        [Test]
        public void TheGuardIgnoresAPressWithinHalfASecondOfAChangeAndTakesOneAfter()
        {
            var guard = new ClickGuard();
            Assert.IsTrue(guard.Accepts(0f), "Nothing changed yet: any press counts.");
            guard.Changed(10f);
            Assert.IsFalse(guard.Accepts(10.2f), "The tail of a double-click.");
            Assert.IsFalse(guard.Accepts(10f + ClickGuard.Seconds - 0.01f));
            Assert.IsTrue(guard.Accepts(10f + ClickGuard.Seconds), "A deliberate second press.");
            guard.Changed(20f);
            guard.Clear();
            Assert.IsTrue(guard.Accepts(20.1f), "Cleared: the next press counts.");
        }

        // ---- the two-press confirm ----

        [Test]
        public void TheFirstPressArmsAndASecondWithinTheWindowActs()
        {
            var state = new ConfirmState();
            Assert.AreEqual(ConfirmStep.Armed, state.Press(1f));
            Assert.IsTrue(state.Armed);
            Assert.AreEqual(ConfirmStep.Act, state.Press(2.5f));
            Assert.IsFalse(state.Armed, "Acting disarms.");
        }

        [Test]
        public void ADoubleClickArmsButNeverConfirms()
        {
            var state = new ConfirmState();
            Assert.AreEqual(ConfirmStep.Armed, state.Press(1f));
            Assert.AreEqual(ConfirmStep.Ignored, state.Press(1.15f), "The second half of a double-click lands on the confirm face.");
            Assert.IsTrue(state.Armed, "Still waiting for a press of its own.");
            Assert.AreEqual(ConfirmStep.Act, state.Press(1.8f));
        }

        [Test]
        public void TheConfirmLapsesAfterItsWindowAndTheNextPressArmsAgain()
        {
            var state = new ConfirmState();
            state.Press(1f);
            Assert.IsFalse(state.Expire(1f + ConfirmState.Window), "Still within the window.");
            Assert.IsTrue(state.Expire(1f + ConfirmState.Window + 0.1f), "Lapsed: the button goes back to its own face.");
            Assert.IsFalse(state.Armed);
            Assert.IsFalse(state.Expire(9f), "Nothing to lapse twice.");
            Assert.AreEqual(ConfirmStep.Armed, state.Press(10f), "A late second press starts over rather than acting.");
        }

        [Test]
        public void ALatePressWithoutAnExpireCheckStillArmsRatherThanActs()
        {
            var state = new ConfirmState();
            state.Press(1f);
            Assert.AreEqual(ConfirmStep.Armed, state.Press(1f + ConfirmState.Window + 1f),
                "No frame ran Expire (a paused editor): the window is still the press's own test.");
        }

        [Test]
        public void AnActThatAsksOnceActsOnOnePressAndStillIgnoresTheTailOfADoubleClick()
        {
            var state = new ConfirmState { AsksTwice = false };
            Assert.AreEqual(ConfirmStep.Act, state.Press(1f));
            Assert.AreEqual(ConfirmStep.Ignored, state.Press(1.2f), "Issue turned Rescind under the pointer: not pressed.");
            Assert.AreEqual(ConfirmStep.Act, state.Press(1.6f));
        }

        [Test]
        public void AChangeOfSubjectStartsTheGuardAndDisarmingDropsTheConfirm()
        {
            var state = new ConfirmState();
            state.Press(1f);
            state.Disarm();
            state.Changed(3f);
            Assert.IsFalse(state.Armed);
            Assert.AreEqual(ConfirmStep.Ignored, state.Press(3.1f));
            Assert.AreEqual(ConfirmStep.Armed, state.Press(3.6f), "A disarmed confirm asks again.");
        }

        [Test]
        public void ADeliberatePressIsNotTakenForADoubleClick()
        {
            var state = new ConfirmState();
            Assert.AreEqual(ConfirmStep.Armed, state.PressDeliberately(5f));
            Assert.AreEqual(ConfirmStep.Act, state.PressDeliberately(5f), "A driver that read the button confirms at once.");
        }

        [Test]
        public void TheConfirmFaceSaysWhatItDoes()
        {
            Assert.AreEqual("Confirm: declare war", UiConfirm.ConfirmText("declare war"));
            Assert.AreEqual("Confirm: declare war", DiplomacyPanel.DeclareWarConfirm);
            Assert.AreEqual("Confirm: rescind", StyledEdictPanel.RescindConfirm);
            Assert.AreEqual(1f, UiConfirm.ArmedFill.a, "The confirm face is opaque.");
        }

        // ---- diplomacy ----

        [Test]
        public void PeoplesAtWarComeFirstThenAlliesThenTheRestAndTheWipedOutLast()
        {
            Assert.AreEqual(0, DiplomacyPanel.Rank(true, DiplomaticStanding.Hostile, false));
            Assert.AreEqual(1, DiplomacyPanel.Rank(false, DiplomaticStanding.Ally, false));
            Assert.AreEqual(2, DiplomacyPanel.Rank(false, DiplomaticStanding.Neutral, false));
            Assert.AreEqual(2, DiplomacyPanel.Rank(false, DiplomaticStanding.Hostile, false), "Hostile without a war is not a war.");
            Assert.AreEqual(3, DiplomacyPanel.Rank(true, DiplomaticStanding.Hostile, true), "A people that is gone goes last.");

            var seam = new[]
            {
                Civ("a", false, DiplomaticStanding.Neutral),
                Civ("b", false, DiplomaticStanding.Ally),
                Civ("c", true, DiplomaticStanding.Hostile, defeated: true),
                Civ("d", true, DiplomaticStanding.Hostile),
                Civ("e", false, DiplomaticStanding.Hostile),
                Civ("f", true, DiplomaticStanding.Hostile),
                Civ("g", false, DiplomaticStanding.Ally),
            };
            CollectionAssert.AreEqual(new[] { "d", "f", "b", "g", "a", "e", "c" },
                DiplomacyPanel.Ordered(seam).Select(c => c.CivilizationId).ToArray(), "The seam's order kept within a rank.");
        }

        [Test]
        public void DeclareWarsHoverSaysWhatItCostsAndNamesTheTreatiesInForce()
        {
            var treaties = new[] { Treaty("Trade agreement", active: true), Treaty("Old pact", active: false) };
            CollectionAssert.AreEqual(new[] { "Trade agreement" }, DiplomacyPanel.ActiveTreatyLabels(treaties), "Lapsed ones are history.");

            string tip = DiplomacyPanel.DeclareWarTip("Ashfall", DiplomacyPanel.ActiveTreatyLabels(treaties));
            StringAssert.StartsWith("Declares war on Ashfall.", tip);
            StringAssert.Contains("will not trade", tip);
            StringAssert.Contains("Trade agreement", tip);
            StringAssert.DoesNotContain("Old pact", tip);
            StringAssert.DoesNotContain("Trade agreement", DiplomacyPanel.DeclareWarTip("Ashfall", Array.Empty<string>()));
        }

        // ---- strikes ----

        [Test]
        public void AWarPartyStartsAtTheCampsFightersWithinWhatTheTownCanSend()
        {
            Assert.AreEqual(7, StrikePanel.DefaultFighters(9, 7), "Even numbers.");
            Assert.AreEqual(5, StrikePanel.DefaultFighters(5, 7), "No more than the town can send.");
            Assert.AreEqual(1, StrikePanel.DefaultFighters(5, 0), "An empty camp: one goes to look.");
            Assert.AreEqual(0, StrikePanel.DefaultFighters(0, 7), "A town with nobody fit sends nobody.");
        }

        [Test]
        public void SendsConfirmSaysTheOdds()
        {
            Assert.AreEqual("Confirm: 5 against 7 fighters", StrikePanel.ConfirmLabel(5, 7));
            Assert.AreEqual("Confirm: 1 against 1 fighter", StrikePanel.ConfirmLabel(1, 1));
            Assert.AreEqual("Confirm: send 3", StrikePanel.ConfirmLabel(3, -1), "Without the camp's count, the party alone.");
        }

        // ---- roles ----

        [Test]
        public void TheRoleButtonsSayWhomTheyReach()
        {
            Assert.AreEqual("Give to all 12 here", RolesPanel.HereLabel(12, clears: false));
            Assert.AreEqual("Clear for all 12 here", RolesPanel.HereLabel(12, clears: true));
            Assert.AreEqual("Give to all in every settlement", RolesPanel.EverywhereText(false));
            Assert.AreEqual("Clear for all in every settlement", RolesPanel.EverywhereText(true));
            Assert.AreEqual("Confirm: all 12 here", RolesPanel.HereConfirm(12));
            Assert.AreEqual("Confirm: every settlement", RolesPanel.EverywhereConfirm);
            StringAssert.Contains("Office holders keep theirs", RolesPanel.HereTip("Hunter", false));
        }

        [Test]
        public void AnOfficeRoleNamesItsOfficeByLabelNeverByDefName()
        {
            CoreContentBootstrap.EnsureLoaded();
            RoleOption office = RoleCatalogue.Roles().FirstOrDefault(r => r.OfficeDefName != null);
            if (office == null) Assert.Inconclusive("Content holds no office role.");
            string label = DefLabels.LabelOf(office.OfficeDefName);
            Assert.AreEqual("office role (" + label + ")", RolesPanel.OfficeText(office));
            if (label != office.OfficeDefName) StringAssert.DoesNotContain(office.OfficeDefName, RolesPanel.OfficeText(office));
            RoleOption plain = RoleCatalogue.Roles().FirstOrDefault(r => r.OfficeDefName == null);
            if (plain != null) Assert.AreEqual(string.Empty, RolesPanel.OfficeText(plain));
        }

        // ---- edicts and the era's path ----

        [Test]
        public void RescindsHoverSaysItStartsTheRest()
        {
            Assert.AreEqual("Ends it now. It then rests 3 days before it can be issued again. Asks twice.", StyledEdictPanel.RescindTip(3f));
            Assert.AreEqual("Ends it now. Asks twice.", StyledEdictPanel.RescindTip(0f));
        }

        [Test]
        public void TheEraPathsCloseButtonSaysCloseOnceNothingIsLeftToDecide()
        {
            Assert.AreEqual(EraPathPage.CloseLabel, EraPathPage.CloseText(null));
        }

        // ---- trade ----

        [TestCase(0, "under an hour")]
        [TestCase(2500, "1 hour")]
        [TestCase(2500 * 5, "5 hours")]
        [TestCase(60000, "1 day")]
        [TestCase(60000 * 2, "2 days")]
        [TestCase(60000 * 2 + 2500 * 5, "2 days 5 hours")]
        [TestCase(60000 + 2500, "1 day 1 hour")]
        [TestCase(-100, "under an hour")]
        public void ACaravansTimeIsSpelledOut(int ticks, string expected)
        {
            Assert.AreEqual(expected, TradePanel.Duration(ticks));
        }

        // ---- views as the core builds them (constructors are internal) ----

        private static FactionRelationView Civ(string id, bool atWar, DiplomaticStanding standing, bool defeated = false) =>
            (FactionRelationView)Activator.CreateInstance(typeof(FactionRelationView), BindingFlags.NonPublic | BindingFlags.Instance, null,
                new object[]
                {
                    id, "People " + id, "Kind", "Kind", defeated, 0, standing, atWar,
                    (IReadOnlyList<TreatyView>)new List<TreatyView>(), true, "Ready to sign.",
                    (IReadOnlyList<TreatyOfferView>)new List<TreatyOfferView>(),
                },
                CultureInfo.InvariantCulture);

        private static TreatyView Treaty(string label, bool active) =>
            (TreatyView)Activator.CreateInstance(typeof(TreatyView), BindingFlags.NonPublic | BindingFlags.Instance, null,
                new object[] { label.Replace(" ", ""), label, false, true, active, (int?)null },
                CultureInfo.InvariantCulture);
    }
}
