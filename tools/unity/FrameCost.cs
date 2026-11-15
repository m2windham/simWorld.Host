// Frame-cost probe for the fidelity lane, run in a live Editor in play mode with
//   unity command run_script --file tools/unity/FrameCost.cs --entry FrameCost.Run --args '["<outDir>","<label>"]'
// It runs the simulation to tick 600 and pauses it there, puts the IsoCamera on the usual pivot (100,0,100) and, for each of
// ViewSize 6, 12, 30 and 60: settles 60 frames, samples 200 frames (draw calls, SetPass, triangles,
// main-thread CPU, GPU frame time, frame-to-frame stopwatch) and saves a game-view capture.
// Results land in <outDir>/<label>_frame_cost.md, <label>_vs<N>.png (with UI) and
// <label>_vs<N>_world.png (canvases off). Same method as
// docs/lane-1-closeout.md (a 200-frame stopwatch sample), extended with the profiler counters.
// Not compiled into the project: run_script compiles it in memory, so it ships no runtime code.
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using SimWorldHost;
using Unity.Profiling;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class FrameCost
{
    private static readonly float[] ViewSizes = { 6f, 12f, 30f, 60f };
    private const int SettleFrames = 60;
    private const int SampleFrames = 200;
    private const int WarmTick = 600;
    private static readonly Vector3 PivotPoint = new Vector3(100f, 0f, 100f);

    private sealed class Sample
    {
        public double DrawCalls, SetPass, Tris, MainMs, GpuMs, CpuFrameMs, IntervalMs;
    }

    private static string _outDir, _label;
    private static int _step, _frame, _capturePhase;
    private static Canvas[] _canvases;
    private static List<Sample> _samples;
    private static readonly StringBuilder Report = new StringBuilder();
    private static readonly Stopwatch Clock = new Stopwatch();
    private static ProfilerRecorder _main;
    private static readonly FrameTiming[] Timing = new FrameTiming[1];
    private static IsoCamera _cam;
    private static MapRenderer _renderer;
    private static SimHarness _harness;
    private static bool _warm;
    private static int _pausedAtTick;

    public static string Run(string outDir, string label)
    {
        if (!Application.isPlaying) return "not in play mode";
        _renderer = Object.FindAnyObjectByType<MapRenderer>();
        _cam = Object.FindAnyObjectByType<IsoCamera>();
        if (_renderer == null || !_renderer.HasScene) return "no scene yet";
        _harness = Object.FindAnyObjectByType<SimHarness>();
        if (_harness == null) return "no SimHarness";
        _harness.Paused = false;
        _warm = false;

        _outDir = outDir;
        _label = label;
        Directory.CreateDirectory(outDir);
        _step = 0;
        _frame = 0;
        _capturePhase = 0;
        Report.Clear();
        Report.AppendLine($"# Frame cost: {label}");
        Report.AppendLine();
        Report.AppendLine($"Pivot (100,0,100), sim paused at tick ~{WarmTick}, {Screen.width}x{Screen.height} game view, {SettleFrames} settle + {SampleFrames} sampled frames per ViewSize. Medians (p90 in brackets).");
        Report.AppendLine();
        Report.AppendLine("| ViewSize | Draw calls | SetPass | Triangles | CPU main ms | GPU ms | Frame interval ms | Visible chunks | Thing batches |");
        Report.AppendLine("| -: | -: | -: | -: | -: | -: | -: | -: | -: |");

        _main = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread");

        Apply();
        RenderPipelineManager.endCameraRendering -= OnCamera;
        RenderPipelineManager.endCameraRendering += OnCamera;
        return $"started: {Screen.width}x{Screen.height}";
    }

    private static void Apply()
    {
        _cam.Pivot = PivotPoint;
        _cam.ViewSize = ViewSizes[_step];
        _samples = new List<Sample>(SampleFrames);
        Clock.Restart();
    }

    private static void OnCamera(ScriptableRenderContext ctx, Camera camera)
    {
        if (camera != Camera.main) return;
        if (!Application.isPlaying) { Stop(); return; }

        double interval = Clock.Elapsed.TotalMilliseconds;
        Clock.Restart();
        FrameTimingManager.CaptureFrameTimings();
        _frame++;
        if (!_warm)
        {
            // Every run measures the same moment: the sim runs to WarmTick (settlers have placed their
            // first blueprints by then) and is paused there, a few ticks either side at most.
            if (_frame % 15 != 0) return;
            int tick = SimWorld.Map.View.MapViewSnapshot.Capture().TicksGame;
            if (tick < WarmTick) return;
            _harness.Paused = true;
            _pausedAtTick = tick;
            _warm = true;
            _frame = 0;
            return;
        }
        if (_frame <= SettleFrames) return;
        if (_capturePhase > 0) { CaptureStep(); return; }

        uint n = FrameTimingManager.GetLatestTimings(1, Timing);
        _samples.Add(new Sample
        {
            // UnityStats, the Game view Stats overlay's own numbers (the counters NOW.md quotes); the
            // profiler's "Draw Calls Count" recorder read 0 in play mode here.
            DrawCalls = UnityStats.drawCalls,
            SetPass = UnityStats.setPassCalls,
            Tris = UnityStats.triangles,
            MainMs = _main.LastValue * 1e-6,
            GpuMs = n > 0 ? Timing[0].gpuFrameTime : double.NaN,
            CpuFrameMs = n > 0 ? Timing[0].cpuFrameTime : double.NaN,
            IntervalMs = interval,
        });
        if (_samples.Count < SampleFrames) return;

        int vs = (int)ViewSizes[_step];
        Report.AppendLine($"| {vs} | {Med(s => s.DrawCalls):0} | {Med(s => s.SetPass):0} | {Med(s => s.Tris) / 1e6:0.00}M | " +
                          $"{Med(s => s.MainMs):0.00} ({P90(s => s.MainMs):0.00}) | {Med(s => s.GpuMs):0.00} ({P90(s => s.GpuMs):0.00}) | " +
                          $"{Med(s => s.IntervalMs):0.00} ({P90(s => s.IntervalMs):0.00}) | {_renderer.VisibleChunkCount}/{_renderer.ChunkCount} | {_renderer.ThingBatchCount} |");
        ScreenCapture.CaptureScreenshot(Path.Combine(_outDir, $"{_label}_vs{vs}.png"));
        _capturePhase = 1;
    }

    // After the sampled frames: the frame with UI was captured above; now one frame with every canvas
    // off for the world-only capture (what the art comparison is judged on), then the next ViewSize.
    private static void CaptureStep()
    {
        int vs = (int)ViewSizes[_step];
        switch (_capturePhase++)
        {
            case 1:
                _canvases = Object.FindObjectsByType<Canvas>(FindObjectsInactive.Exclude);
                foreach (Canvas c in _canvases) c.enabled = false;
                return;
            case 2:
                ScreenCapture.CaptureScreenshot(Path.Combine(_outDir, $"{_label}_vs{vs}_world.png"));
                return;
        }
        foreach (Canvas c in _canvases) c.enabled = true;
        _capturePhase = 0;
        _step++;
        _frame = 0;
        if (_step < ViewSizes.Length) { Apply(); return; }

        Report.AppendLine();
        Report.AppendLine($"Paused at tick {_pausedAtTick}.");
        File.WriteAllText(Path.Combine(_outDir, $"{_label}_frame_cost.md"), Report.ToString());
        Stop();
    }

    private static void Stop()
    {
        RenderPipelineManager.endCameraRendering -= OnCamera;
        _main.Dispose();
    }

    private static double Med(System.Func<Sample, double> f) => Pct(f, 0.5);
    private static double P90(System.Func<Sample, double> f) => Pct(f, 0.9);

    private static double Pct(System.Func<Sample, double> f, double p)
    {
        double[] v = _samples.Select(f).Where(x => !double.IsNaN(x)).OrderBy(x => x).ToArray();
        return v.Length == 0 ? double.NaN : v[(int)(p * (v.Length - 1))];
    }
}
