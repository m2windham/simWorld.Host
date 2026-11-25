using System.Diagnostics;
using NUnit.Framework;
using SimWorld.Sim;
using SimWorldHost.UI;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// The host's tick pacing (<see cref="TickPacing"/>, <see cref="TimeControls"/>): the count cap keeps a
    /// long frame from asking for a backlog, the time budget stops ticking once the frame's share is spent so a
    /// slow simulation slows the game and not the frame rate, and speeds 4 and 5 ask for a day a minute and a
    /// day every 20 seconds.
    /// </summary>
    public sealed class TickPacingTests
    {
        [Test]
        public void TheCountCapRisesWithTheSpeedButNeverBelowItsFloor()
        {
            Assert.AreEqual(8, TickPacing.CapFor(30f, 8));
            Assert.AreEqual(150, TickPacing.CapFor(3000f, 8), "3,000 ticks/s still runs at 20 frames a second.");
            Assert.AreEqual(1, TickPacing.CapFor(0f, 0));
        }

        [Test]
        public void PlanTakesWholeTicksAndDropsCreditBeyondOneFrame()
        {
            float credit = 0f;
            Assert.AreEqual(0, TickPacing.Plan(ref credit, 0.01f, 30f, 8), "0.3 of a tick: none yet.");
            Assert.AreEqual(0.3f, credit, 1e-5f);
            Assert.AreEqual(1, TickPacing.Plan(ref credit, 0.03f, 30f, 8));

            credit = 0f;
            Assert.AreEqual(8, TickPacing.Plan(ref credit, 2f, 30f, 8), "A two-second hitch asks for one frame's cap.");
            Assert.LessOrEqual(credit, 8f, "and owes no more than one frame's worth.");
        }

        [Test]
        public void TheBudgetStopsTickingOnceTheFramesShareIsSpent()
        {
            // A fake clock where every tick costs 2 ms: a 10 ms budget runs five of the fifty asked for.
            double now = 0;
            int ran = 0;
            int done = TickPacing.Run(50, 10.0, () => now, () => { ran++; now += 2.0; });
            Assert.AreEqual(5, done);
            Assert.AreEqual(5, ran);
        }

        [Test]
        public void AFastSimulationRunsEveryTickAskedFor()
        {
            double now = 0;
            Assert.AreEqual(50, TickPacing.Run(50, 10.0, () => now, () => now += 0.05));
        }

        [Test]
        public void ASlowTickSlowsTheGameButNeverStopsIt()
        {
            double now = 0;
            Assert.AreEqual(1, TickPacing.Run(50, 10.0, () => now, () => now += 40.0), "One tick even when it alone blows the budget.");
            Assert.AreEqual(0, TickPacing.Run(0, 10.0, () => now, () => now += 1.0));
            Assert.AreEqual(50, TickPacing.Run(50, 0.0, () => now, () => now += 40.0), "No budget, no stop.");
        }

        [TestCase(3, 60f)]
        [TestCase(4, 20f)]
        public void SpeedsFourAndFiveAskForADayAMinuteAndADayInTwentySeconds(int speed, float secondsPerDay)
        {
            float ticksPerSecond = 30f * TimeControls.SpeedMultipliers[speed];
            Assert.AreEqual(secondsPerDay, GenDate.TicksPerDay / ticksPerSecond, 0.01f);
        }

        [Test]
        public void TheLabelSaysWhenTheGameRunsBehind()
        {
            Assert.AreEqual("", TimeControls.BehindText(3000f, 2900f));
            Assert.AreEqual(" (slowed to 50%)", TimeControls.BehindText(3000f, 1500f));
            Assert.AreEqual("", TimeControls.BehindText(3000f, null));
        }

        /// <summary>
        /// Not a check: how many ticks a second a 20-person settlement runs at in this Editor, headless, which
        /// is what speeds 4 and 5 were set from. Run on its own with -testFilter TickRateProbe.
        /// </summary>
        [Test, Explicit("A measurement, minutes of CPU; run on its own.")]
        public void TickRateProbe()
        {
            CoreContentBootstrap.EnsureLoaded();
            var world = new PanelTestWorld();
            try
            {
                world.StartedShell(out _);
                TickManager tm = Find.TickManager;
                for (int i = 0; i < 2000; i++) tm.DoSingleTick(); // warm
                var watch = Stopwatch.StartNew();
                const int ticks = 20000;
                for (int i = 0; i < ticks; i++) tm.DoSingleTick();
                double seconds = watch.Elapsed.TotalSeconds;
                double rate = ticks / seconds;
                string line = $"TickRateProbe: {ticks} ticks in {seconds:0.00} s = {rate:0} ticks/s on a band of {world.Harness.BandSize}; " +
                    $"a game day (60,000 ticks) takes {60000.0 / rate:0.0} s flat out.";
                Debug.Log(line);
                TestContext.Out.WriteLine(line);
                Assert.Greater(rate, 0.0);
            }
            finally
            {
                world.Dispose();
            }
        }
    }
}
