using System.Collections.Generic;
using NUnit.Framework;
using SimWorld.God.View;
using SimWorld.Sim;
using SimWorldHost.UI;
using UnityEngine.UI;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// Cards the player can close (the owner's playtest, 2026-12-30: "some menus won't clear, such as outlaws. Its card
    /// stays."): each card over the map has a close cross; a closed card stays closed while what it says is the same
    /// and comes back when something about it changes; Escape closes the cards before it opens the menu.
    /// </summary>
    public sealed class CardCloseTests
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
        public void AClosedCardStaysClosedUntilItsKeyChanges()
        {
            var aside = new CardAside();
            Assert.IsTrue(aside.Shows("band:roads"), "Nothing closed: it shows.");
            aside.Close("band:roads");
            Assert.IsFalse(aside.Shows("band:roads"), "Closed on this state: it stays away.");
            Assert.IsFalse(aside.Shows("band:roads"), "And on the next poll.");
            Assert.IsTrue(aside.Shows("band:paid"), "Something new about it brings it back.");
            Assert.IsTrue(aside.Shows("band:roads"), "Back is back: the old state is not closed any more.");
            aside.Close("band:roads");
            Assert.IsFalse(aside.Shows(null), "Nothing to show.");
            Assert.IsTrue(aside.Shows("band:roads"), "The same thing gone and come back is news.");
            aside.Close("x");
            aside.Forget();
            Assert.IsTrue(aside.Shows("x"), "Another game: nothing is closed.");
        }

        [Test]
        public void EveryCardOverTheMapHasACloseCrossWithItsHover()
        {
            UiShell shell = _world.NewShell();
            var levers = new[] { Lever.HideOutlawCard, Lever.HideGreatWorkCard, Lever.PutDecisionAside, Lever.CloseResearchNotice, Lever.HideObjective };
            var found = new HashSet<Lever>();
            foreach (UiLever tag in shell.GetComponentsInChildren<UiLever>(true))
            {
                if (System.Array.IndexOf(levers, tag.Lever) < 0) continue;
                found.Add(tag.Lever);
                Button button = tag.GetComponent<Button>();
                Assert.IsNotNull(UiGlyph.Of(button), tag.Lever + " shows the cross, not a word.");
                Assert.IsNotEmpty(UiTip.Of(button), tag.Lever + " says what closing does.");
            }
            CollectionAssert.AreEquivalent(levers, found, "Each card has its cross.");
        }

        [Test]
        public void TheOutlawCardClosesAndComesBackWhenTheBandsStateChanges()
        {
            UiShell shell = _world.StartedShell(out int tile);
            OutlawCard card = shell.Release.Outlaws;
            Find.Storyteller.raidAftermath.Outlaws.Notify_Robbed(4, tile);
            shell.Release.Poll(GodViewSnapshot.Capture());
            Assert.IsTrue(card.Showing, "A band on the roads: the card shows.");
            string roads = OutlawCard.StateKey(GodViewSnapshot.Capture().Outlaws);
            StringAssert.Contains("roads", roads);

            card.Close();
            shell.Release.Poll(GodViewSnapshot.Capture());
            Assert.IsFalse(card.Showing, "Closed.");
            Assert.AreEqual(roads, card.ClosedOn);

            Find.Storyteller.raidAftermath.Outlaws.Notify_Robbed(5, tile);
            shell.Release.Poll(GodViewSnapshot.Capture());
            Assert.IsFalse(card.Showing, "The band a little bigger is not news.");

            shell.OpenTab(RegisterTab.Citizens);
            shell.Release.Poll(GodViewSnapshot.Capture());
            shell.Register.Close();
            shell.Release.Poll(GodViewSnapshot.Capture());
            Assert.IsFalse(card.Showing, "A page opened and closed does not bring it back.");

            Find.Storyteller.raidAftermath.Outlaws.Notify_Paid(Find.TickManager.TicksGame + 5 * 60000);
            shell.Release.Poll(GodViewSnapshot.Capture());
            Assert.IsTrue(card.Showing, "Paid off: the roads go quiet, which is news.");
            Assert.IsNull(card.ClosedOn);
        }

        [Test]
        public void TheGreatWorkCardClosesAndAnotherGameBringsItBack()
        {
            UiShell shell = _world.StartedShell(out _);
            GreatWorkCard card = shell.Release.GreatWork;
            GreatWorkView work = GodViewSnapshot.Capture().GreatWork;
            Assume.That(work, Is.Not.Null, "This content ships a great work.");
            shell.Release.Poll(GodViewSnapshot.Capture());
            Assert.IsTrue(card.Showing, "Before it may begin, the card says what it needs.");

            card.Close();
            shell.Release.Poll(GodViewSnapshot.Capture());
            Assert.IsFalse(card.Showing);
            Assert.AreEqual(GreatWorkCard.StateKey(work), card.ClosedOn);
            for (int i = 0; i < 5; i++) Find.TickManager.DoSingleTick();
            shell.Release.Poll(GodViewSnapshot.Capture());
            Assert.IsFalse(card.Showing, "Time passing is not news.");

            shell.Release.Forget();
            shell.Release.Poll(GodViewSnapshot.Capture());
            Assert.IsTrue(card.Showing, "Another game: back.");
        }

        [Test]
        public void TheGreatWorksKeyMovesWithItsPhaseAndStageNotItsHoldUps()
        {
            UiShell shell = _world.StartedShell(out _);
            GreatWorkView work = GodViewSnapshot.Capture().GreatWork;
            Assume.That(work, Is.Not.Null);
            string key = GreatWorkCard.StateKey(work);
            StringAssert.StartsWith(work.DefName + ":", key);
            StringAssert.EndsWith(work.CanStart ? "ready" : "locked", key);
            Assert.IsNull(GreatWorkCard.StateKey(null));
            Assert.IsNull(OutlawCard.StateKey(null));
            Assert.IsNotNull(shell);
        }

        [Test]
        public void EscapeClosesTheCardsBeforeItOpensTheMenu()
        {
            UiShell shell = _world.StartedShell(out int tile);
            Find.Storyteller.raidAftermath.Outlaws.Notify_Robbed(4, tile);
            shell.Release.Poll(GodViewSnapshot.Capture());
            Assume.That(shell.Release.GreatWork.Showing && shell.Release.Outlaws.Showing, "Both cards up.");
            // Nothing else that Escape answers first.
            if (shell.EraBanner.gameObject.activeSelf) shell.EraBanner.Close();
            shell.ClearSelection();

            shell.Notice.gameObject.SetActive(true);
            shell.Escape();
            Assert.IsFalse(shell.Notice.Showing, "The research notice first.");
            Assert.IsFalse(shell.MenuOpen);

            shell.Escape();
            Assert.IsFalse(shell.Release.GreatWork.Showing, "Then the top card of the stack.");
            Assert.IsTrue(shell.Release.Outlaws.Showing);
            Assert.IsFalse(shell.MenuOpen);

            shell.Escape();
            Assert.IsFalse(shell.Release.Outlaws.Showing, "Then the next.");
            Assert.IsFalse(shell.MenuOpen);

            shell.Escape();
            Assert.IsTrue(shell.MenuOpen, "With nothing left, Escape opens the menu as before.");
            shell.Release.Forget();
            shell.Release.Poll(GodViewSnapshot.Capture());
            Assert.IsFalse(shell.Release.Outlaws.Showing, "The menu stands over that corner: the cards wait.");
            shell.SetMenuOpen(false);
            shell.Release.Poll(GodViewSnapshot.Capture());
            Assert.IsTrue(shell.Release.Outlaws.Showing, "Back once the menu closes.");
        }

        [Test]
        public void TheObjectiveClosesUntilTheNextStepChanges()
        {
            UiShell shell = _world.StartedShell(out _);
            ObjectiveCard card = shell.Objective;
            EraOutlook era = GodViewSnapshot.Capture().Era;
            Assume.That(era != null && era.NextEraLabel != null, "An era to work toward.");
            shell.Refresh();
            Assert.IsTrue(card.gameObject.activeSelf, "Precondition: the objective shows.");

            card.Close();
            shell.Refresh();
            Assert.IsFalse(card.gameObject.activeSelf, "Closed.");
            Assert.AreEqual(ObjectiveCard.StepKey(era), card.ClosedOn);

            shell.OpenTab(RegisterTab.Citizens);
            shell.Refresh();
            shell.Register.Close();
            shell.Refresh();
            Assert.IsFalse(card.gameObject.activeSelf, "A page in between is not a new step.");

            card.Forget();
            shell.Refresh();
            Assert.IsTrue(card.gameObject.activeSelf, "Another game: back.");
        }

        [Test]
        public void ADecisionPutAsideLeavesTheCardUntilAnotherArrives()
        {
            var watch = new DecisionWatch();
            var arrived = new List<Decision>();
            var first = new Decision(SimWorldHost.UI.DecisionKind.Letter, "letter:1", "A wedding");
            watch.Read(new List<Decision>(), arrived);
            watch.Read(new List<Decision> { first }, arrived);
            Assert.AreEqual(1, watch.Pending.Count);

            watch.PutAside(first.Key);
            Assert.AreEqual(0, watch.Pending.Count, "Put aside: the card goes.");
            watch.Read(new List<Decision> { first }, arrived);
            Assert.AreEqual(0, watch.Pending.Count, "It does not come back by itself.");

            var second = new Decision(SimWorldHost.UI.DecisionKind.Trader, "trader:7", "A caravan");
            watch.Read(new List<Decision> { first, second }, arrived);
            Assert.AreEqual(1, watch.Pending.Count, "A new one arrives.");
            Assert.AreEqual(second.Key, watch.Pending[0].Key);
        }
    }
}
