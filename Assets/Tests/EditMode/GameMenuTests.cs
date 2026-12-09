using System;
using System.Linq;
using NUnit.Framework;
using SimWorld.God.View;
using SimWorld.Sim;
using SimWorldHost.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// The game menu (<see cref="GameMenu"/>): several save slots, a report line that names the slot and keeps
    /// the menu's height (the path is on the hover), and a new-game box that asks first and carries a seed,
    /// a storyteller and a difficulty into the new world.
    /// </summary>
    public sealed class GameMenuTests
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
        public void EverySlotHasItsOwnFileAndTheFirstIsTheOldOne()
        {
            var paths = Enumerable.Range(0, GameMenu.SlotCount).Select(GameMenu.SlotPath).ToList();
            CollectionAssert.AllItemsAreUnique(paths);
            StringAssert.EndsWith("simworld-save.xml", paths[0], "An old one-slot save still loads from slot 1.");
            Assert.AreEqual("Slot 2", GameMenu.SlotName(1));
        }

        [Test]
        public void TheReportNamesTheSlotWhereTheHarnessWroteThePath()
        {
            Assert.AreEqual("Saved to Slot 2.", GameMenu.ShortReport("Saved to C:/x/simworld-save-2.xml.", "C:/x/simworld-save-2.xml", "Slot 2"));
            Assert.AreEqual("Load failed: bad", GameMenu.ShortReport("Load failed: bad", "C:/x/a.xml", "Slot 1"));
            Assert.AreEqual("", GameMenu.ShortReport(null, "C:/x/a.xml", "Slot 1"));
        }

        [Test]
        public void TheSlotRowSaysWhenTheSlotWasWritten()
        {
            var now = new DateTime(2026, 11, 23, 21, 0, 0);
            Assert.AreEqual("Slot 1  ·  empty", GameMenu.SlotInfoText("Slot 1", null, now));
            Assert.AreEqual("Slot 1  ·  saved today 20:15", GameMenu.SlotInfoText("Slot 1", now.AddMinutes(-45), now));
            Assert.AreEqual("Slot 3  ·  saved 20 Nov 09:05", GameMenu.SlotInfoText("Slot 3", new DateTime(2026, 11, 20, 9, 5, 0), now));
        }

        [Test]
        public void ChoosingCyclesAndWraps()
        {
            string[] handles = { "a", "b", "c" };
            Assert.AreEqual(1, GameMenu.NextIndex("a", handles));
            Assert.AreEqual(0, GameMenu.NextIndex("c", handles));
            Assert.AreEqual(0, GameMenu.NextIndex(null, handles));
            Assert.AreEqual(-1, GameMenu.NextIndex("a", new string[0]));
        }

        [Test]
        public void ALongReportKeepsTheMenusHeightAndPutsThePathOnTheHover()
        {
            UiShell shell = _world.NewShell();
            GameMenu menu = shell.Menu;
            menu.ChooseSlot(1);
            var rect = (RectTransform)menu.transform;
            LayoutRebuilder.ForceRebuildLayoutImmediate(rect);
            float before = LayoutUtility.GetPreferredHeight(rect);

            string path = menu.SavePath;
            string status = "Saved to " + path + ". " + new string('x', 300);
            menu.ShowReport(status, true);
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(rect);
            Assert.AreEqual(before, LayoutUtility.GetPreferredHeight(rect), 0.5f, "The menu did not grow, so nothing under it moved.");
            StringAssert.StartsWith("Saved to Slot 2.", menu.ShownFeedback);
            Assert.AreEqual(status, menu.FeedbackDetail, "The whole report, path included, on the hover.");

            UiHover hover = menu.GetComponentInChildren<UiHover>(true);
            hover.Enter();
            Assert.IsTrue(hover.Showing);
            hover.Exit();
            Assert.IsFalse(hover.Showing);
            hover.Enter();
            // The line went away under the pointer. EditMode sends no OnDisable, so it is called as Unity would.
            typeof(UiHover).GetMethod("OnDisable", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .Invoke(hover, null);
            Assert.IsFalse(hover.Showing, "A hover never outlives its line.");
        }

        [Test]
        public void SlotsSwitchWhichFileSaveAndLoadUse()
        {
            UiShell shell = _world.NewShell();
            GameMenu menu = shell.Menu;
            menu.ChooseSlot(2);
            Assert.AreEqual(GameMenu.SlotPath(2), menu.SavePath);
            StringAssert.StartsWith("Slot 3", menu.ShownSlotInfo);
            menu.ChooseSlot(99);
            Assert.AreEqual(GameMenu.SlotCount - 1, menu.Slot, "Clamped to the slots there are.");
        }

        [Test]
        public void NewGameAsksFirstThenStartsWithTheSeedAndTellerChosen()
        {
            UiShell shell = _world.StartedShell(out int _);
            GameMenu menu = shell.Menu;
            menu.Bind(_world.Harness);
            menu.Camera = null;
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)menu.transform);
            float before = LayoutUtility.GetPreferredHeight((RectTransform)menu.transform);

            menu.OpenSetup();
            Assert.IsTrue(menu.SetupOpen, "New game opens the box; it does not end the world.");
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)menu.transform);
            Assert.AreEqual(before, LayoutUtility.GetPreferredHeight((RectTransform)menu.transform), 0.5f, "The box moves nothing.");
            Assert.AreNotEqual(_world.Harness.Seed, menu.ShownSeed, "A fresh seed, so Start makes a new world, not the same one again.");
            Assert.IsFalse(string.IsNullOrWhiteSpace(menu.ShownSeed));

            StorytellerView story = GodViewSnapshot.Capture().Storyteller;
            Assert.AreEqual(story.Current.Label, menu.ShownTeller);
            menu.NextTeller();
            StorytellerOption chosen = story.Storytellers.First(o => o.Label == menu.ShownTeller);
            Assert.AreNotEqual(story.Current.DefName, chosen.DefName);

            menu.CancelNewGame();
            Assert.IsFalse(menu.SetupOpen);
            menu.OpenSetup();
            menu.NextTeller();
            menu.GetComponentInChildren<TMP_InputField>(true).text = "playtest-seed-7";
            menu.NewGame();

            Assert.IsTrue(_world.Harness.Running, _world.Harness.Status);
            Assert.IsFalse(menu.SetupOpen);
            Assert.AreEqual("playtest-seed-7", _world.Harness.Seed, "The seed Game.NewGame was given.");
            Assert.AreEqual(chosen.DefName, GodViewSnapshot.Capture().Storyteller.Current.DefName, "Told by the storyteller chosen.");
        }
    }
}
