using NUnit.Framework;
using SimWorldHost.UI;
using UnityEngine;

namespace SimWorldHost.Tests
{
    /// <summary>Tooltips (UX plan 1.4): on every dock button, figure and time control, and the shared card shows one
    /// inside the screen.</summary>
    public sealed class UiTipTests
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

        private static void HasTip(Component c, string what)
        {
            Assert.IsNotNull(c, what + " is there.");
            Assert.IsNotEmpty(UiTip.Of(c) ?? "", what + " has a tooltip.");
        }

        [Test]
        public void TheHudsControlsAndFiguresSayWhatTheyAre()
        {
            UiShell shell = _world.StartedShell(out int _);

            foreach ((string label, RegisterTab _, Lever _) in RegisterTabs.Items)
                HasTip(shell.RegisterTabs.transform.Find("Tab_" + label), "Dock " + label);

            foreach (string stat in new[] { "People", "Food", "Mood", "Health" })
                HasTip(shell.StatusBar.transform.Find("Stats/" + stat), "Figure " + stat);
            HasTip(shell.StatusBar.transform.Find("Badge"), "The badge");
            HasTip(shell.StatusBar.transform.Find("Clock/Weather"), "The weather line");
            HasTip(shell.StatusBar.transform.Find("TopButtons/Edicts"), "Edicts");
            HasTip(shell.StatusBar.transform.Find("TopButtons/Menu"), "Menu");

            HasTip(shell.TimeControls.transform.Find("Pause"), "Pause");
            for (int i = 1; i <= TimeControls.SpeedMultipliers.Length; i++)
                HasTip(shell.TimeControls.transform.Find("Speed" + i), "Speed " + i);
            StringAssert.Contains("[3]", TimeControls.SpeedTip(2));
            StringAssert.Contains("x6", TimeControls.SpeedTip(2));
        }

        [Test]
        public void TheCardShowsInsideTheScreen()
        {
            UiShell shell = _world.StartedShell(out int _);
            var canvas = (RectTransform)shell.StatusBar.transform.parent;
            canvas.sizeDelta = new Vector2(1280f, 720f);
            UiTip tip = UiTip.Set(shell.StatusBar.transform.Find("Stats/Food"), SettlementStatusBar.StatTips[1]);
            UiTips.ShowNow(tip, new Vector2(1275f, 5f));
            Assert.AreEqual(SettlementStatusBar.StatTips[1], UiTips.Showing);

            UiTips.Leave(tip);
            Assert.IsNull(UiTips.Showing, "Leaving hides it.");
        }
    }
}
