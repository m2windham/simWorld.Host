using System.IO;
using NUnit.Framework;
using SimWorld.Sim;
using SimWorldHost.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// The release shell in a built shell (release push, 2026-12-27): the menu's Settings, Title and Quit; leaving asks
    /// to save only with unsaved progress; the town-lost card pauses and lets go; the error notice; Settings applies the
    /// interface scale and text size; the title shows the version and Credits.
    /// </summary>
    public sealed class ReleaseShellTests
    {
        private PanelTestWorld _world;

        [SetUp]
        public void SetUp()
        {
            CoreContentBootstrap.EnsureLoaded();
            HostFaults.Clear();
            _world = new PanelTestWorld();
        }

        [TearDown]
        public void TearDown()
        {
            HostFaults.Clear();
            _world.Dispose();
        }

        private static void Press(Button button) => button.onClick.Invoke();

        [Test]
        public void TheMenuOffersSettingsTitleAndQuitAsRealLevers()
        {
            UiShell shell = _world.NewShell();
            Assert.IsNotNull(shell.Release, "The shell builds the release shell.");
            Assert.AreEqual(Lever.ShowSettings, shell.Menu.SettingsButton.GetComponent<UiLever>().Lever);
            Assert.AreEqual(Lever.ExitToTitle, shell.Menu.TitleButton.GetComponent<UiLever>().Lever);
            Assert.AreEqual(Lever.AskQuit, shell.Menu.QuitButton.GetComponent<UiLever>().Lever);
            Assert.AreEqual(GameMenu.QuitTip, UiTip.Of(shell.Menu.QuitButton));
            Assert.IsNotNull(UiGlyph.Of(shell.Menu.SettingsButton), "The gear shows, not the word.");

            Press(shell.Menu.SettingsButton);
            Assert.IsTrue(shell.Release.Settings.Open);
            foreach (DisplaySetting s in (DisplaySetting[])System.Enum.GetValues(typeof(DisplaySetting)))
                Assert.IsNotEmpty(shell.Release.Settings.ShownValue(s), s + " shows a value.");
            Assert.IsTrue(shell.Release.ModalOpen);
            shell.Escape();
            Assert.IsFalse(shell.Release.Settings.Open, "Escape closes Settings first.");
        }

        [Test]
        public void LeavingWithNothingUnsavedGoesStraightToTheTitle()
        {
            UiShell shell = _world.StartedShell(out int _);
            shell.Bind(_world.Harness);
            Assert.IsFalse(_world.Harness.HasUnsavedProgress, "A world just started has nothing to lose.");
            Press(shell.Menu.TitleButton);
            Assert.IsFalse(shell.Release.Session.Asking);
            Assert.IsTrue(shell.TitleOpen, "Exit to title went straight there.");
            Assert.IsFalse(shell.Release.Session.HasUnsaved, "The title's backdrop is never unsaved.");
        }

        [Test]
        public void LeavingWithUnsavedProgressAsksAndCancelGoesBack()
        {
            UiShell shell = _world.StartedShell(out int _);
            shell.Bind(_world.Harness);
            for (int i = 0; i < 10; i++) Find.TickManager.DoSingleTick();
            Assert.IsTrue(_world.Harness.HasUnsavedProgress, "The clock has run since the start.");

            shell.SetMenuOpen(true);
            Press(shell.Menu.TitleButton);
            SessionFlow session = shell.Release.Session;
            Assert.IsTrue(session.Asking);
            Assert.AreEqual(SessionFlow.Question(SessionFlow.Destination.Title), session.ShownQuestion);
            StringAssert.StartsWith("Saves to Slot", session.ShownSaveLine);
            Assert.IsTrue(shell.TimeControls.Paused, "Nothing moves while it asks.");

            shell.Escape();
            Assert.IsFalse(session.Asking, "Escape is Cancel.");
            Assert.IsFalse(shell.TitleOpen);

            Press(shell.Menu.TitleButton);
            session.LeaveWithoutSaving();
            Assert.IsFalse(session.Asking);
            Assert.IsTrue(shell.TitleOpen, "Don't save leaves.");
        }

        [Test]
        public void ASaveClearsUnsavedProgressAndLeavesOnlyTheSave()
        {
            _world.StartedShell(out int _);
            for (int i = 0; i < 10; i++) Find.TickManager.DoSingleTick();
            Assert.IsTrue(_world.Harness.HasUnsavedProgress);
            string dir = Path.Combine(Path.GetTempPath(), "simworld-release-" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "simworld-save.xml");
            try
            {
                Assert.IsTrue(_world.Harness.SaveGame(path), _world.Harness.Status);
                Assert.IsFalse(_world.Harness.HasUnsavedProgress);
                Find.TickManager.DoSingleTick();
                Assert.IsTrue(_world.Harness.HasUnsavedProgress, "The clock ran again since.");
                Assert.IsTrue(_world.Harness.SaveGame(path), "Over the first: " + _world.Harness.Status);
                CollectionAssert.AreEqual(new[] { path }, Directory.GetFiles(dir), "Nothing but the save is left beside it.");
            }
            finally
            {
                Directory.Delete(dir, recursive: true);
            }
        }

        [Test]
        public void TheTownLostCardPausesAndKeepWatchingLetsGo()
        {
            UiShell shell = _world.NewShell();
            var pacer = new Pacer { TicksPerSecond = 30f };
            shell.Bind(pacer, null);
            TownLostCard card = shell.Release.TownLost;
            card.Show("The last of the river folk is gone.", 214);
            Assert.IsTrue(card.Open);
            Assert.AreEqual("The last of the river folk is gone.", card.ShownLine);
            Assert.AreEqual("Day 214", card.ShownDay);
            Assert.IsTrue(pacer.Paused);
            Assert.AreEqual(TownLostCard.PauseForTownLost, shell.TimeControls.PauseReason);
            shell.Escape();
            Assert.IsFalse(card.Open, "Escape is Keep watching.");
            Assert.IsFalse(pacer.Paused, "The world goes on.");
        }

        [Test]
        public void APageOpenSendsTheChoiceCardsAside()
        {
            // DougPC check of PR 88: the great work and outlaw cards stood over the People page and the citizen sheet.
            UiShell shell = _world.StartedShell(out _);
            Assert.IsFalse(shell.PageOpen, "Precondition: nothing open.");
            shell.OpenTab(RegisterTab.Citizens);
            Assert.IsTrue(shell.PageOpen, "A register page holds the screen.");
            shell.Release.Poll(UiShell.LatestSnapshot);
            Assert.IsFalse(shell.Release.GreatWork.Showing, "The great work card stands down.");
            Assert.IsFalse(shell.Release.Outlaws.Showing, "The outlaw card stands down.");
            shell.Register.Close();
            Assert.IsFalse(shell.PageOpen, "Closed again.");
        }

        [Test]
        public void ATickThatThrewShowsTheNoticeWithTheDetailOnHover()
        {
            UiShell shell = _world.NewShell();
            FaultNotice notice = shell.Release.Faults;
            shell.Release.Poll(null);
            Assert.IsFalse(notice.Showing, "Nothing went wrong yet.");
            HostFaults.Add(120, "Simulation", "NullReferenceException: boom");
            shell.Release.Poll(null);
            Assert.IsTrue(notice.Showing);
            Assert.AreEqual(FaultNotice.PausedLine, notice.ShownLine);
            StringAssert.StartsWith("Simulation: NullReferenceException: boom", notice.ShownDetail);
            notice.Dismiss();
            shell.Release.Poll(null);
            Assert.IsFalse(notice.Showing, "Closed until something new goes wrong.");
        }

        [Test]
        public void TextSizeAndUiScaleApplyToTheShell()
        {
            UiShell shell = _world.NewShell();
            CanvasScaler scaler = shell.GetComponentInChildren<CanvasScaler>(true);
            TextMeshProUGUI label = shell.Release.GetComponentInChildren<TextMeshProUGUI>(true);
            float baseSize = label.fontSize;
            bool hadText = PlayerPrefs.HasKey(DisplayOptions.TextScaleKey);
            bool hadUi = PlayerPrefs.HasKey(DisplayOptions.UiScaleKey);
            float oldText = PlayerPrefs.GetFloat(DisplayOptions.TextScaleKey, 1f);
            float oldUi = PlayerPrefs.GetFloat(DisplayOptions.UiScaleKey, 1f);
            try
            {
                PlayerPrefs.SetFloat(DisplayOptions.TextScaleKey, 1f);
                PlayerPrefs.SetFloat(DisplayOptions.UiScaleKey, 1f);
                shell.Release.ApplyInterface();
                DisplayOptions.Cycle(DisplaySetting.TextSize, 1);
                Assert.AreEqual(1.1f, DisplayOptions.TextScale, 1e-4f);
                Assert.AreEqual(TextScaler.Scaled(baseSize, 1.1f), label.fontSize, 1e-3f, "Every label grows with the setting.");
                DisplayOptions.Cycle(DisplaySetting.UiScale, 1);
                Assert.AreEqual(UiStyle.ReferenceResolution.x / 1.1f, scaler.referenceResolution.x, 0.5f, "The canvas lays out 10% bigger.");
            }
            finally
            {
                if (hadText) PlayerPrefs.SetFloat(DisplayOptions.TextScaleKey, oldText); else PlayerPrefs.DeleteKey(DisplayOptions.TextScaleKey);
                if (hadUi) PlayerPrefs.SetFloat(DisplayOptions.UiScaleKey, oldUi); else PlayerPrefs.DeleteKey(DisplayOptions.UiScaleKey);
                PlayerPrefs.Save();
                shell.Release.ApplyInterface();
            }
            Assert.AreEqual(baseSize, label.fontSize, 1e-3f, "Back to its own size.");
        }

        [Test]
        public void TheTitleShowsTheVersionAndCredits()
        {
            UiShell shell = _world.NewShell();
            Assert.AreEqual(CreditsPanel.VersionText(Application.version), shell.Title.ShownVersion);
            foreach (UiLever tag in shell.Title.GetComponentsInChildren<UiLever>(true))
                if (tag.Lever == Lever.ShowCredits) tag.GetComponent<Button>().onClick.Invoke();
            Assert.IsTrue(shell.Release.Credits.Open);
            shell.Release.Escape();
            Assert.IsFalse(shell.Release.Credits.Open);
        }

        [Test]
        public void TheCreditsNameEveryFontTheGameShips()
        {
            string fonts = Path.Combine(Application.dataPath, "Art", "Fonts");
            string credited = string.Join(" ", System.Array.ConvertAll(CreditsPanel.Entries, e => e.body)).Replace(" ", "");
            foreach (string folder in Directory.GetDirectories(fonts))
            {
                string name = Path.GetFileName(folder);
                if (name == "Resources") continue;
                StringAssert.Contains(name, credited, name + " ships with the game but is not credited.");
            }
        }

        private sealed class Pacer : ITickPacer
        {
            public bool Paused { get; set; }
            public float TicksPerSecond { get; set; }
        }
    }
}
