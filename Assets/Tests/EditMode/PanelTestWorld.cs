using System.Collections.Generic;
using NUnit.Framework;
using SimWorld.God.View;
using SimWorldHost.UI;
using UnityEngine;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// What the civilization-panel tests share: a shell on a bare GameObject, and a real game behind it, as
    /// <see cref="RegisterTests"/> starts one. Every GameObject made is destroyed by <see cref="Dispose"/>,
    /// and the core's running game is dropped (<see cref="SimWorld.Sim.Find.Reset"/>).
    /// </summary>
    internal sealed class PanelTestWorld
    {
        private readonly List<GameObject> _created = new List<GameObject>();

        /// <summary>The harness <see cref="StartedShell"/> started the game with.</summary>
        public SimHarness Harness { get; private set; }

        public UiShell NewShell()
        {
            var go = new GameObject("PanelTest", typeof(RectTransform));
            _created.Add(go);
            UiShell shell = go.AddComponent<UiShell>();
            shell.Build();
            return shell;
        }

        /// <summary>A real game with a settlement open, and a shell drawn from it. <paramref name="solo"/>
        /// false starts with rival civilizations, as the verify mode's populated scenario does.</summary>
        public UiShell StartedShell(out int tile, bool solo = true)
        {
            var harnessGo = new GameObject("PanelTest.Harness");
            _created.Add(harnessGo);
            SimHarness harness = harnessGo.AddComponent<SimHarness>();
            harness.SoloStart = solo;
            Harness = harness;
            harness.StartGame();
            Assert.IsTrue(harness.Running, harness.Status);

            UiShell shell = NewShell();
            shell.Bind(null, null);
            shell.Refresh();

            GodViewSnapshot snapshot = GodViewSnapshot.Capture();
            Assert.IsTrue(snapshot.FocusedSettlementTile.HasValue, "Precondition: the harness opened a settlement.");
            tile = snapshot.FocusedSettlementTile.Value;
            return shell;
        }

        public void Dispose()
        {
            foreach (GameObject go in _created) Object.DestroyImmediate(go);
            _created.Clear();
            SimWorld.Sim.Find.Reset();
        }
    }
}
