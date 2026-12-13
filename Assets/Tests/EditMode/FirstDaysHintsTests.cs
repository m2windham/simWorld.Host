using System;
using NUnit.Framework;
using SimWorld.Letters;
using SimWorld.Sim;
using SimWorldHost.UI;
using UnityEngine;

namespace SimWorldHost.Tests
{
    /// <summary>The first-days hints (round 5): each once, at its moment, never pausing, and off from the card or the
    /// menu.</summary>
    public sealed class FirstDaysHintsTests
    {
        private PanelTestWorld _world;
        private int? _hints;
        private int? _seen;

        [SetUp]
        public void SetUp()
        {
            CoreContentBootstrap.EnsureLoaded();
            _world = new PanelTestWorld();
            _hints = PlayerPrefs.HasKey(HostOptions.HintsKey) ? PlayerPrefs.GetInt(HostOptions.HintsKey) : null;
            _seen = PlayerPrefs.HasKey(HostOptions.HintsSeenKey) ? PlayerPrefs.GetInt(HostOptions.HintsSeenKey) : null;
            PlayerPrefs.DeleteKey(HostOptions.HintsKey);
            PlayerPrefs.DeleteKey(HostOptions.HintsSeenKey);
        }

        [TearDown]
        public void TearDown()
        {
            _world.Dispose();
            Restore(HostOptions.HintsKey, _hints);
            Restore(HostOptions.HintsSeenKey, _seen);
            PlayerPrefs.Save();
        }

        private static void Restore(string key, int? value)
        {
            if (value.HasValue) PlayerPrefs.SetInt(key, value.Value);
            else PlayerPrefs.DeleteKey(key);
        }

        [Test]
        public void EachHintIsDueAtItsMomentAndNotOnceSeen()
        {
            var calm = new FirstDaysHints.State { Letters = 3 };
            Assert.IsNull(FirstDaysHints.Due(calm, 0, 3), "Nothing has happened: no hint.");
            Assert.IsNull(FirstDaysHints.Due(calm, 0, -1), "No baseline yet: the letters a save holds are not news.");

            (FirstDaysHints.State state, Hint hint)[] moments =
            {
                (new FirstDaysHints.State { StockpilesMarked = 1, Letters = 3 }, Hint.Stockpile),
                (new FirstDaysHints.State { FieldsMarked = 1, Letters = 3 }, Hint.Field),
                (new FirstDaysHints.State { BlueprintsPlaced = 1, Letters = 3 }, Hint.Build),
                (new FirstDaysHints.State { ResearchPickWaiting = true, Letters = 3 }, Hint.ResearchPick),
                (new FirstDaysHints.State { Letters = 4 }, Hint.Letter),
                (new FirstDaysHints.State { TraderHere = true, Letters = 3 }, Hint.Trader),
            };
            foreach ((FirstDaysHints.State state, Hint hint) in moments)
            {
                Assert.AreEqual(hint, FirstDaysHints.Due(state, 0, 3), hint.ToString());
                Assert.IsNull(FirstDaysHints.Due(state, 1 << (int)hint, 3), hint + " seen: not again.");
                StringAssert.DoesNotContain("<", FirstDaysHints.Text(hint));
                Assert.IsNotEmpty(FirstDaysHints.Text(hint));
            }
        }

        [Test]
        public void TheFirstLetterBringsItsHintOnceAndTheGameKeepsRunning()
        {
            UiShell shell = _world.StartedShell(out int _);
            // A desktop screen, whatever the test runner has: at a headless 640 the stock card rises over the dock and
            // rightly leaves the hint no room (UiShell.StockOverDock).
            ((RectTransform)shell.StatusBar.transform.parent).sizeDelta = new Vector2(1920f, 1080f);
            var pacer = new FakePacer { TicksPerSecond = 30f };
            shell.Bind(pacer, _world.Harness);
            shell.Refresh();
            Assert.IsNull(shell.Hints.Showing, "The letters already there are the baseline.");

            Find.LetterStack.ReceiveLetter(new StandardLetter { def = LetterDefOf.NeutralEvent, label = "News", text = "Something." });
            shell.Refresh();
            Assert.AreEqual(Hint.Letter, shell.Hints.Showing);
            Assert.AreEqual(FirstDaysHints.Text(Hint.Letter), shell.Hints.ShownText);
            Assert.IsFalse(pacer.Paused, "A hint never pauses.");
            Assert.AreNotEqual(0, HostOptions.HintsSeen & (1 << (int)Hint.Letter), "Kept as seen.");

            shell.RegisterTabs.Click(SimWorldHost.UI.RegisterTab.Letters);
            shell.Refresh();
            Assert.IsNull(shell.Hints.Showing, "A page stands where the card does.");
            shell.RegisterTabs.Click(SimWorldHost.UI.RegisterTab.Letters);
            shell.Refresh();
            Assert.AreEqual(Hint.Letter, shell.Hints.Showing, "Back on the map, it is still there.");

            shell.Hints.Dismiss();
            Find.LetterStack.ReceiveLetter(new StandardLetter { def = LetterDefOf.NeutralEvent, label = "More", text = "Again." });
            shell.Refresh();
            Assert.IsNull(shell.Hints.Showing, "Once only.");
        }

        [Test]
        public void HintsOffFromTheCardOrTheMenu()
        {
            UiShell shell = _world.StartedShell(out int _);
            ((RectTransform)shell.StatusBar.transform.parent).sizeDelta = new Vector2(1920f, 1080f); // as above
            shell.Refresh();
            Find.LetterStack.ReceiveLetter(new StandardLetter { def = LetterDefOf.NeutralEvent, label = "News", text = "Something." });
            shell.Refresh();
            Assume.That(shell.Hints.Showing, Is.EqualTo(Hint.Letter));

            shell.Hints.TurnOff();
            Assert.IsFalse(HostOptions.Hints);
            Assert.IsNull(shell.Hints.Showing);
            shell.SetMenuOpen(true);
            Assert.AreEqual(HostOptions.ToggleText(GameMenu.HintsName, false), shell.Menu.ShownHints, "The menu says so.");
            shell.Menu.ToggleHints();
            Assert.IsTrue(HostOptions.Hints);
            Assert.AreEqual("Hints: on", shell.Menu.ShownHints);
        }

        private sealed class FakePacer : ITickPacer
        {
            public bool Paused { get; set; }
            public float TicksPerSecond { get; set; }
        }
    }
}
