using System.Collections.Generic;
using NUnit.Framework;
using SimWorldHost.Audio;
using SimWorldHost.UI;
using UnityEngine;
using UnityEngine.UI;

namespace SimWorldHost.Tests
{
    /// <summary>The UI's cues (UiCues, docs/audio.md): one sound a press, the page's own sound over a plain click, and
    /// silence on the speed controls, which the audio director voices itself. No director runs in EditMode, so these
    /// read what the UI asked for (<see cref="UiCues.Last"/>), not what played.</summary>
    public sealed class UiSoundTests
    {
        private readonly List<GameObject> _created = new List<GameObject>();

        [SetUp]
        public void SetUp() => CoreContentBootstrap.EnsureLoaded();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _created) Object.DestroyImmediate(go);
            _created.Clear();
        }

        [Test]
        public void APlainPressClicksAndAPressWithItsOwnSoundDoesNot()
        {
            UiCues.Flush(); // a frame ends: whatever an earlier test played no longer stands for a press
            UiCues.Play(UiCue.Hover);
            UiCues.Click();
            UiCues.Flush();
            Assert.AreEqual(UiCue.Click, UiCues.Last, "A plain press is a click.");

            UiCues.Click();
            UiCues.Answer(false);
            UiCues.Flush();
            Assert.AreEqual(UiCue.Refuse, UiCues.Last, "A refused command's sound stands for the press.");
        }

        [Test]
        public void PagesOpenTurnAndCloseWithTheirOwnSounds()
        {
            var go = new GameObject("UiSoundTests.Shell");
            _created.Add(go);
            UiShell shell = go.AddComponent<UiShell>();
            shell.Build();

            Assert.IsTrue(shell.RegisterTabs.ClickDock("People"));
            UiCues.Flush();
            Assert.AreEqual(UiCue.Open, UiCues.Last, "The dock opens a page.");
            Assert.IsTrue(shell.Register.ClickLedger(RegisterTab.Roles));
            UiCues.Flush();
            Assert.AreEqual(UiCue.Tab, UiCues.Last, "A ledger tab turns the page.");
            Assert.IsTrue(shell.RegisterTabs.ClickDock("People"));
            UiCues.Flush();
            Assert.AreEqual(UiCue.Close, UiCues.Last, "The dock closes its page.");

            shell.SetBuildOpen(true);
            Assert.AreEqual(UiCue.Open, UiCues.Last, "The build column opens like a page.");
            shell.SetBuildOpen(false);
            Assert.AreEqual(UiCue.Close, UiCues.Last);
        }

        [Test]
        public void TheSpeedControlsAreSilentAndOtherButtonsAreNot()
        {
            var go = new GameObject("UiSoundTests.Shell");
            _created.Add(go);
            UiShell shell = go.AddComponent<UiShell>();
            shell.Build();

            int silent = 0;
            foreach (UiButtonSound sound in shell.TimeControls.GetComponentsInChildren<UiButtonSound>(true))
            {
                Assert.IsTrue(sound.Silent, $"'{sound.name}' is voiced by the audio director, not the UI.");
                silent++;
            }
            Assert.AreEqual(1 + TimeControls.SpeedMultipliers.Length, silent, "Pause and every speed.");

            foreach (Button button in shell.GetComponentsInChildren<Button>(true))
            {
                if (button.transform.IsChildOf(shell.TimeControls.transform)) continue;
                UiButtonSound sound = button.GetComponent<UiButtonSound>();
                Assert.IsNotNull(sound, $"'{button.name}' makes no sound.");
                Assert.IsFalse(sound.Silent, $"'{button.name}' is silent.");
            }
        }

        [Test]
        public void TheMenuHasAVolumeForEachGroupAndSetsIt()
        {
            var go = new GameObject("UiSoundTests.Menu", typeof(RectTransform));
            _created.Add(go);
            GameMenu menu = go.AddComponent<GameMenu>();
            menu.Build();

            Slider[] sliders = go.GetComponentsInChildren<Slider>(true);
            Assert.AreEqual(AudioVolumes.BusCount, sliders.Length, "Master, Music, Ambience, World, UI.");
            foreach (Slider slider in sliders)
                Assert.AreEqual(Lever.SetVolume, slider.GetComponent<UiLever>().Lever, $"'{slider.transform.parent.name}' is untagged.");

            float before = AudioVolumes.Get(AudioBus.Music);
            try
            {
                menu.SetVolume(AudioBus.Music, 0.25f);
                Assert.AreEqual(0.25f, AudioVolumes.Get(AudioBus.Music), 1e-4f);
                Assert.AreEqual("25%", menu.ShownVolume(AudioBus.Music));
            }
            finally
            {
                AudioVolumes.Set(AudioBus.Music, before);
            }
        }
    }
}
