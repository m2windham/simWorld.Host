using System.Collections;
using NUnit.Framework;
using SimWorldHost.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace SimWorldHost.PlayModeTests
{
    /// <summary>
    /// The project's first Play-mode test (release push, 2026-12-27): the shipped scene starts, a new world is made
    /// through the game menu as a player makes one, and the game runs at speed for a few hundred frames. The test
    /// framework fails it on any exception or error logged meanwhile, which is the point: a whole frame loop of the real
    /// game, renderer and shell included, that no EditMode test runs. Run from the Editor's Test Runner (PlayMode tab)
    /// or <c>unity command run_tests --mode PlayMode</c>.
    /// </summary>
    public sealed class NewGameSmokeTest
    {
        private const string ScenePath = "Assets/Scenes/GodView.unity";
        private const int RunFrames = 300;
        private const float StartTimeout = 120f;

        [UnityTest]
        public IEnumerator ANewWorldStartsAndRunsWithoutErrors()
        {
#if UNITY_EDITOR
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
#else
            Assert.Ignore("Loads the scene by path, which only the Editor can.");
            yield break;
#endif
            int faultsBefore = HostFaults.Count;
            UiShell shell = null;
            SimHarness harness = null;
            float until = Time.realtimeSinceStartup + StartTimeout;
            while ((shell == null || harness == null) && Time.realtimeSinceStartup < until)
            {
                yield return null;
                shell = Object.FindAnyObjectByType<UiShell>();
                harness = Object.FindAnyObjectByType<SimHarness>();
            }
            Assert.IsNotNull(shell, "The scene has no shell.");
            Assert.IsNotNull(harness, "The scene has no harness.");
            Assert.IsTrue(harness.Running, "The backdrop world did not start: " + harness.Status);

            // New world as the player makes one: the setup box, then Start (behind the loading card).
            harness.AutosaveOn = false;
            shell.SetMenuOpen(true);
            if (!shell.Menu.SetupOpen) shell.Menu.OpenSetup();
            string before = harness.Seed;
            shell.Menu.NewGame();
            until = Time.realtimeSinceStartup + StartTimeout;
            while ((shell.TitleOpen || shell.Release.Veil.Showing || harness.Seed == before) && Time.realtimeSinceStartup < until)
                yield return null;
            Assert.IsFalse(shell.TitleOpen, "The new world did not close the title.");
            Assert.AreNotEqual(before, harness.Seed, "The setup box's fresh seed was not used.");
            Assert.IsTrue(harness.Running, harness.Status);

            shell.TimeControls.SetSpeed(TimeControls.SpeedMultipliers.Length - 1);
            int ticksBefore = SimWorld.Sim.Find.TickManager.TicksGame;
            for (int i = 0; i < RunFrames; i++) yield return null;
            Assert.Greater(SimWorld.Sim.Find.TickManager.TicksGame, ticksBefore, "The clock did not run.");
            Assert.AreEqual(faultsBefore, HostFaults.Count, "A tick threw: " + HostFaults.Latest.Message);
        }
    }
}
