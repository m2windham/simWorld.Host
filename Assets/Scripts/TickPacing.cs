using System;
using UnityEngine;

namespace SimWorldHost
{
    /// <summary>
    /// How many ticks the host runs in one frame: the pure arithmetic behind <see cref="SimHarness"/>'s loop,
    /// apart from Unity so a test can drive it with a fake clock.
    ///
    /// <para/><b>Two caps.</b> A count cap (<see cref="Plan"/>) keeps a long frame from asking for a backlog
    /// it can never pay, and a time budget (<see cref="Run"/>) stops ticking once the frame has spent its
    /// share on the simulation. When the simulation cannot keep up with the speed asked for, the budget is
    /// what gives: the game runs slower than asked, the frame rate and the UI stay where they were. Ticks the
    /// budget cut are dropped, not owed, so the game never lurches to catch up.
    ///
    /// <para/><b>The fast speeds get a bigger budget</b> (<see cref="BudgetFor"/>): at 12 ms a frame of about 20 ms
    /// spent 60% of the time ticking and speed 5 ran at about half its rate (playtest 4: 46-88%). Fast-forward is
    /// for watching the town move, not for clicking, so there the frame may stretch toward 30 a second while the
    /// ticks take most of it.
    /// </summary>
    public static class TickPacing
    {
        /// <summary>The slowest frame rate the count cap still lets a high speed keep its rate at:
        /// below it, a frame asks for no more than this many seconds' worth of ticks.</summary>
        public const float MinFramesPerSecond = 20f;

        /// <summary>The speed from which a frame gets <see cref="FastBudgetMs"/> to tick in (speeds 4 and 5).</summary>
        public const float FastTicksPerSecond = 1000f;

        /// <summary>Real milliseconds a frame may tick for at the fast speeds: with the host's own few
        /// milliseconds on top, a frame of about 30 ms.</summary>
        public const float FastBudgetMs = 24f;

        /// <summary>The time budget for a frame at <paramref name="ticksPerSecond"/>: <paramref name="baseBudgetMs"/>,
        /// or <see cref="FastBudgetMs"/> at the fast speeds when that is more. 0 (no budget) stays 0.</summary>
        public static float BudgetFor(float ticksPerSecond, float baseBudgetMs)
        {
            if (baseBudgetMs <= 0f) return 0f;
            return ticksPerSecond >= FastTicksPerSecond ? Mathf.Max(baseBudgetMs, FastBudgetMs) : baseBudgetMs;
        }

        /// <summary>The per-frame count cap for <paramref name="ticksPerSecond"/>: at least
        /// <paramref name="floor"/>, raised so a high speed is not capped below its rate at
        /// <see cref="MinFramesPerSecond"/>.</summary>
        public static int CapFor(float ticksPerSecond, int floor)
        {
            int forRate = Mathf.CeilToInt(Mathf.Max(0f, ticksPerSecond) / MinFramesPerSecond);
            return Mathf.Max(1, Mathf.Max(floor, forRate));
        }

        /// <summary>
        /// Adds <paramref name="dt"/> seconds at <paramref name="ticksPerSecond"/> to <paramref name="credit"/>
        /// and takes out the whole ticks this frame may run, at most <paramref name="cap"/>. Credit left beyond
        /// one frame's cap is dropped: carrying it would queue a debt the loop can never pay back.
        /// </summary>
        public static int Plan(ref float credit, float dt, float ticksPerSecond, int cap)
        {
            credit += dt * ticksPerSecond;
            int ticks = Mathf.Min(cap, Mathf.FloorToInt(credit));
            if (ticks <= 0) return 0;
            credit -= ticks;
            if (credit > cap) credit = cap;
            return ticks;
        }

        /// <summary>
        /// Runs up to <paramref name="ticks"/> calls of <paramref name="tick"/>, stopping early once
        /// <paramref name="nowMs"/> says <paramref name="budgetMs"/> has passed since the first (no budget at 0 or
        /// below). Always runs at least one when asked for any, so a slow tick slows the game but never stops it.
        /// Returns how many ran.
        /// </summary>
        public static int Run(int ticks, double budgetMs, Func<double> nowMs, Action tick)
        {
            if (ticks <= 0) return 0;
            double start = nowMs();
            int done = 0;
            while (done < ticks)
            {
                tick();
                done++;
                if (budgetMs > 0 && nowMs() - start >= budgetMs) break;
            }
            return done;
        }
    }
}
