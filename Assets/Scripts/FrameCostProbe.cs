using System.Collections.Generic;
using System.IO;
using System.Text;
using SimWorld.Map.View;
using Unity.Profiling;
using UnityEngine;

namespace SimWorldHost
{
    /// <summary>
    /// The frame-cost measurement of docs/NOW.md ("Fidelity lane") for a standalone player, where the
    /// Editor-side <c>tools/unity/FrameCost.cs</c> cannot run. Inert unless the player is launched with
    /// <c>-framecost &lt;outDir&gt; [-framecost-label &lt;label&gt;]</c>; then it runs the sim to tick
    /// <see cref="WarmTick"/>, pauses it, and for ViewSize 6, 12, 30 and 60 on the pivot (100,0,100) settles
    /// 60 frames, samples 200 (profiler draw calls, SetPass, triangles, main thread
    /// with and without its waits; FrameTimingManager render thread and GPU time; vsync off), writes one capture per ViewSize and a markdown table, then quits. Counters need
    /// a Development build; GPU time needs PlayerSettings.enableFrameTimingStats.
    /// </summary>
    public sealed class FrameCostProbe : MonoBehaviour
    {
        private static readonly float[] ViewSizes = { 6f, 12f, 30f, 60f };
        private const int SettleFrames = 60;
        private const int SampleFrames = 200;
        private const int WarmTick = 600;

        private string _outDir;
        private string _label = "player";
        private IsoCamera _cam;
        private MapRenderer _renderer;
        private SimHarness _harness;
        private bool _warm;
        private int _pausedAtTick;
        private int _step;
        private int _frame;
        private ProfilerRecorder _setPass, _tris, _main;
        // Unity 6.5 has no single draw-call total: standard, instanced and SRP Batcher draws are separate counters.
        private readonly ProfilerRecorder[] _draws = new ProfilerRecorder[3];
        // Time the main thread spends waiting on the frame cap, vsync or the previous present, not working.
        private readonly ProfilerRecorder[] _waits = new ProfilerRecorder[3];
        private readonly FrameTiming[] _timing = new FrameTiming[1];
        private readonly List<double>[] _series = new List<double>[7];
        private readonly StringBuilder _report = new StringBuilder();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            string[] args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, "-framecost");
            if (i < 0 || i + 1 >= args.Length) return;
            var probe = new GameObject("FrameCostProbe").AddComponent<FrameCostProbe>();
            probe._outDir = args[i + 1];
            int l = System.Array.IndexOf(args, "-framecost-label");
            if (l >= 0 && l + 1 < args.Length) probe._label = args[l + 1];
        }

        private void Start()
        {
            // Measure work, not the display: no vsync and no frame cap, or every frame reads 8.3 or 16.7 ms.
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            Directory.CreateDirectory(_outDir);
            for (int i = 0; i < _series.Length; i++) _series[i] = new List<double>(SampleFrames);
            _draws[0] = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Standard Draw Calls Count");
            _draws[1] = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Standard Instanced Draw Calls Count");
            _draws[2] = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SRP Batcher Draw Calls Count");
            _waits[0] = ProfilerRecorder.StartNew(new ProfilerCategory("VSync"), "WaitForTargetFPS");
            _waits[1] = ProfilerRecorder.StartNew(new ProfilerCategory("VSync"), "TimeUpdate.WaitForLastPresentationAndUpdateTime");
            _waits[2] = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Gfx.WaitForPresentOnGfxThread");
            _setPass = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
            _tris = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            _main = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread", 15);
            _report.AppendLine($"# Frame cost: {_label} (player, {Application.version}, {SystemInfo.graphicsDeviceName})");
            _report.AppendLine();
            _report.AppendLine($"Pivot (100,0,100), sim paused at tick ~{WarmTick}, {Screen.width}x{Screen.height}, {SettleFrames} settle + {SampleFrames} sampled frames per ViewSize. Medians (p90).");
            _report.AppendLine();
            _report.AppendLine("| ViewSize | Draw calls | SetPass | Triangles | CPU main ms | CPU main work ms | CPU render ms | GPU ms |");
            _report.AppendLine("| -: | -: | -: | -: | -: | -: | -: | -: |");
        }

        private void LateUpdate()
        {
            if (_renderer == null) _renderer = FindAnyObjectByType<MapRenderer>();
            if (_cam == null) _cam = FindAnyObjectByType<IsoCamera>();
            if (_harness == null) _harness = FindAnyObjectByType<SimHarness>();
            if (_renderer == null || _cam == null || _harness == null || !_renderer.HasScene) return;

            FrameTimingManager.CaptureFrameTimings();
            _frame++;
            if (!_warm)
            {
                if (_frame % 15 != 0) return;
                int tick = MapViewSnapshot.Capture().TicksGame;
                if (tick < WarmTick) return;
                _harness.Paused = true;
                _pausedAtTick = tick;
                _warm = true;
                Begin();
                return;
            }
            if (_frame <= SettleFrames) return;

            uint n = FrameTimingManager.GetLatestTimings(1, _timing);
            long draws = 0, waits = 0;
            foreach (ProfilerRecorder r in _draws) draws += r.LastValue;
            foreach (ProfilerRecorder r in _waits) waits += r.LastValue;
            _series[0].Add(draws);
            _series[1].Add(_setPass.LastValue);
            _series[2].Add(_tris.LastValue);
            _series[3].Add(_main.LastValue * 1e-6);
            // Main-thread time minus its waits: the main thread's own work this frame.
            _series[4].Add((_main.LastValue - waits) * 1e-6);
            _series[6].Add(n > 0 ? _timing[0].cpuRenderThreadFrameTime : double.NaN);
            _series[5].Add(n > 0 ? _timing[0].gpuFrameTime : double.NaN);
            if (_series[0].Count < SampleFrames) return;

            int vs = (int)ViewSizes[_step];
            _report.AppendLine($"| {vs} | {Pct(0, 0.5):0} | {Pct(1, 0.5):0} | {Pct(2, 0.5) / 1e6:0.00}M | {Pct(3, 0.5):0.00} ({Pct(3, 0.9):0.00}) | " +
                               $"{Pct(4, 0.5):0.00} ({Pct(4, 0.9):0.00}) | {Pct(6, 0.5):0.00} ({Pct(6, 0.9):0.00}) | {Pct(5, 0.5):0.00} ({Pct(5, 0.9):0.00}) |");
            ScreenCapture.CaptureScreenshot(Path.Combine(_outDir, $"{_label}_vs{vs}.png"));

            _step++;
            if (_step < ViewSizes.Length) { Begin(); return; }

            _report.AppendLine();
            _report.AppendLine($"Paused at tick {_pausedAtTick}.");
            File.WriteAllText(Path.Combine(_outDir, $"{_label}_frame_cost.md"), _report.ToString());
            Application.Quit();
        }

        private void Begin()
        {
            _cam.Pivot = new Vector3(100f, 0f, 100f);
            _cam.ViewSize = ViewSizes[_step];
            _frame = 0;
            foreach (List<double> s in _series) s.Clear();
        }

        private double Pct(int series, double p)
        {
            var v = new List<double>(_series[series].Count);
            foreach (double x in _series[series]) if (!double.IsNaN(x)) v.Add(x);
            if (v.Count == 0) return double.NaN;
            v.Sort();
            return v[(int)(p * (v.Count - 1))];
        }

        private void OnDestroy()
        {
            foreach (ProfilerRecorder r in _draws) r.Dispose();
            foreach (ProfilerRecorder r in _waits) r.Dispose();
            _setPass.Dispose();
            _tris.Dispose();
            _main.Dispose();
        }
    }
}
