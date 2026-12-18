using System.Diagnostics;

namespace SimWorldHost
{
    /// <summary>
    /// Where a frame's time goes, in a release player, without the Profiler: a stopwatch started before every
    /// other script's Update (<see cref="FrameSectionsFirst"/>) and read after the last (<see cref="FrameSectionsLast"/>),
    /// and the same around LateUpdate. Unity's own ProfilerMarkers record only in a development player, so the
    /// release soak could say a frame took 250 ms but not whether scripts, ticking or drawing took it.
    ///
    /// <para/>Script time includes the harness's ticking (<see cref="SimHarness.LastFrameTickMs"/>), so a reader takes
    /// that off to get the host's own work. What is left of the frame after both is the engine: canvas layout and
    /// rebuilds, culling, render submission, and waiting on the GPU or the display. Installed only by the soak
    /// (<see cref="Install"/>), so a player's game carries none of it.
    /// </summary>
    public static class FrameSections
    {
        private static readonly Stopwatch Clock = Stopwatch.StartNew();
        private static double _updateStart = -1, _lateStart = -1;

        /// <summary>Milliseconds every script's Update took in the last frame whose Update finished.</summary>
        public static float UpdateMs { get; private set; }

        /// <summary>Milliseconds every script's LateUpdate took in the last frame whose LateUpdate finished.</summary>
        public static float LateUpdateMs { get; private set; }

        public static bool Installed { get; private set; }

        /// <summary>Adds the two bracketing components to <paramref name="host"/>, once.</summary>
        public static void Install(UnityEngine.GameObject host)
        {
            if (Installed || host == null) return;
            host.AddComponent<FrameSectionsFirst>();
            host.AddComponent<FrameSectionsLast>();
            Installed = true;
        }

        internal static void BeginUpdate() => _updateStart = Clock.Elapsed.TotalMilliseconds;
        internal static void BeginLateUpdate() => _lateStart = Clock.Elapsed.TotalMilliseconds;

        internal static void EndUpdate()
        {
            if (_updateStart >= 0) UpdateMs = (float)(Clock.Elapsed.TotalMilliseconds - _updateStart);
        }

        internal static void EndLateUpdate()
        {
            if (_lateStart >= 0) LateUpdateMs = (float)(Clock.Elapsed.TotalMilliseconds - _lateStart);
        }

        /// <summary>The host's own script time: Update and LateUpdate less the ticks the harness ran inside them.
        /// Never below zero.</summary>
        public static float HostScriptMs(float updateMs, float lateUpdateMs, float tickMs)
        {
            float ms = updateMs + lateUpdateMs - tickMs;
            return ms > 0f ? ms : 0f;
        }

        /// <summary>The rest of a frame: what neither scripts nor ticking took. Never below zero.</summary>
        public static float EngineMs(float frameMs, float updateMs, float lateUpdateMs)
        {
            float ms = frameMs - updateMs - lateUpdateMs;
            return ms > 0f ? ms : 0f;
        }
    }
}
