using System;
using System.Globalization;
using System.IO;
using System.Text;
using SimWorld.Map.View;
using SimWorldHost.UI;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.UI;

namespace SimWorldHost
{
    /// <summary>
    /// A long run of the shipped game, driven through its own buttons, for the release soak. Inert unless the
    /// player is launched with <c>-soak &lt;outDir&gt; [-soak-minutes N]</c> or <c>-soak-quit</c>. Neither is a
    /// measured run (<see cref="SimHarness.IsMeasuredRun"/>), so the title shows as it does for a player.
    /// <list type="bullet">
    /// <item><c>-soak</c>: on the title it presses New world, then the setup's Start, then the fastest speed
    /// button, and runs N wall-clock minutes (default 30). Each minute it writes a line: frame time, main-thread
    /// CPU and GPU time (median and p90, from FrameTimingManager when the build records it), managed and native
    /// memory, the game tick and the exceptions seen so far. At the end it writes <c>soak.txt</c> with the whole
    /// run's figures and quits through <see cref="Application.Quit"/>.</item>
    /// <item><c>-soak-quit</c>: three seconds after the title is up it presses the title's Quit button.</item>
    /// </list>
    /// A press is the button's own <c>onClick</c>, the code a click runs. Autosave is switched off so a soak never
    /// rotates the player's own autosaves. Per-frame work is histogram increments only: no allocation.
    /// </summary>
    public sealed class SoakDriver : MonoBehaviour
    {
        private const float BinMs = 0.1f;
        private const int Bins = 2500; // 0 to 250 ms; anything slower lands in the last bin.

        private readonly int[] _frameAll = new int[Bins];
        private readonly int[] _frameMinute = new int[Bins];
        private readonly int[] _cpuAll = new int[Bins];
        private readonly int[] _gpuAll = new int[Bins];
        private readonly FrameTiming[] _timing = new FrameTiming[1];

        private string _outDir;
        private bool _quitOnly;
        private float _minutes = 30f;
        private int _stage;
        private float _stageAt;
        private float _runStart;
        private float _nextMinute;
        private int _minute;
        private int _startTick;
        private long _startMono;
        private long _startNative;
        private float _nextCheck;
        private float _fastTps;
        private int _resumes;
        private int _exceptions;
        private int _errors;
        private readonly StringBuilder _firstProblems = new StringBuilder();
        private StreamWriter _log;
        private UiShell _shell;
        private SimHarness _harness;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            string[] args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-soak");
            bool quit = Array.IndexOf(args, "-soak-quit") >= 0;
            if (i < 0 && !quit) return;
            var driver = new GameObject("SoakDriver").AddComponent<SoakDriver>();
            driver._quitOnly = quit && i < 0;
            if (i >= 0 && i + 1 < args.Length) driver._outDir = args[i + 1];
            int m = Array.IndexOf(args, "-soak-minutes");
            if (m >= 0 && m + 1 < args.Length) float.TryParse(args[m + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out driver._minutes);
            DontDestroyOnLoad(driver.gameObject);
        }

        private void OnEnable() => Application.logMessageReceivedThreaded += Seen;
        private void OnDisable() => Application.logMessageReceivedThreaded -= Seen;

        private void Seen(string message, string stack, LogType type)
        {
            if (type != LogType.Exception && type != LogType.Error && type != LogType.Assert) return;
            lock (_firstProblems)
            {
                if (type == LogType.Exception) _exceptions++; else _errors++;
                if (_firstProblems.Length < 4000) _firstProblems.Append(type).Append(": ").AppendLine(message);
            }
        }

        private void Update()
        {
            float now = Time.realtimeSinceStartup;
            switch (_stage)
            {
                case 0: // the title is up
                    if (_shell == null) _shell = FindAnyObjectByType<UiShell>();
                    if (_harness == null) _harness = FindAnyObjectByType<SimHarness>();
                    if (_shell == null || _harness == null || !_shell.TitleOpen) return;
                    _harness.AutosaveOn = false;
                    Debug.Log("[Soak] title up at " + now.ToString("F1", CultureInfo.InvariantCulture) + " s");
                    Next(now);
                    return;
                case 1:
                    if (now - _stageAt < 3f) return;
                    if (_quitOnly)
                    {
                        Debug.Log("[Soak] pressing the title's Quit");
                        Press(_shell.Title.transform, Lever.QuitGame);
                        _stage = 99;
                        return;
                    }
                    Debug.Log("[Soak] pressing New world");
                    Press(_shell.Title.transform, Lever.SetupNewGame);
                    Next(now);
                    return;
                case 2:
                    if (now - _stageAt < 1f) return;
                    Debug.Log("[Soak] pressing Start");
                    Press(_shell.Menu.transform, Lever.NewGame);
                    Next(now);
                    return;
                case 3: // the new world is up and the title gone
                    if (_shell.TitleOpen || now - _stageAt < 2f) return;
                    _harness.AutosaveOn = false;
                    PressFastest();
                    _fastTps = _harness.TicksPerSecond;
                    Begin(now);
                    Next(now);
                    return;
                case 4:
                    Sample();
                    if (now >= _nextCheck) Check(now);
                    if (now >= _nextMinute) Minute(now);
                    if (now - _runStart >= _minutes * 60f) Finish(now);
                    return;
            }
        }

        private void PressFastest()
        {
            string fastest = "Speed" + TimeControls.SpeedMultipliers.Length;
            foreach (Button b in _shell.TimeControls.GetComponentsInChildren<Button>(true))
                if (b.name == fastest) b.onClick.Invoke();
        }

        // Once a second: a decision's pause (the shipped "Pause on decisions") or anything else that stopped or
        // slowed the clock is logged with what was waiting, and the fastest speed pressed again, as a player
        // who leaves the letters for later would.
        private void Check(float now)
        {
            _nextCheck = now + 1f;
            if (!_harness.Paused && _harness.TicksPerSecond >= _fastTps) return;
            _resumes++;
            var waiting = new StringBuilder();
            foreach (SimWorld.God.View.PendingDecisionView d in SimWorld.God.View.GodViewSnapshot.Capture().PendingDecisions)
                waiting.Append(d.Kind).Append(' ');
            Debug.Log($"[Soak] clock {(_harness.Paused ? "paused" : "slowed")} at tick {MapViewSnapshot.Capture().TicksGame}, {_harness.TicksPerSecond:F0} ticks/s asked; waiting: {waiting}; pressing the fastest speed again");
            PressFastest();
        }

        private void Next(float now)
        {
            _stage++;
            _stageAt = now;
        }

        private static void Press(Transform root, Lever lever)
        {
            foreach (UiLever tag in root.GetComponentsInChildren<UiLever>(true))
            {
                if (tag.Lever != lever) continue;
                tag.GetComponent<Button>().onClick.Invoke();
                return;
            }
            Debug.LogError("[Soak] no " + lever + " button under " + root.name);
        }

        private void Begin(float now)
        {
            Directory.CreateDirectory(_outDir);
            _log = new StreamWriter(Path.Combine(_outDir, "soak_minutes.tsv"), false) { AutoFlush = true };
            _log.WriteLine("minute\twall_s\ttick\tframe_med_ms\tframe_p90_ms\tmono_used_mb\tgc_heap_mb\tnative_alloc_mb\treserved_mb\texceptions\terrors\tresumes\tachieved_tps"
                + "\tmono_after_gc_mb\tgameobjects\ttmp_texts\ttextures\tmeshes\tmaterials\tpawns\tthings\tletters");
            _runStart = now;
            _nextMinute = now + 60f;
            _startTick = MapViewSnapshot.Capture().TicksGame;
            _startMono = Profiler.GetMonoUsedSizeLong();
            _startNative = Profiler.GetTotalAllocatedMemoryLong();
            Debug.Log($"[Soak] running {_minutes} min at speed {TimeControls.SpeedMultipliers.Length}; vSyncCount {QualitySettings.vSyncCount}, targetFrameRate {Application.targetFrameRate}, {Screen.width}x{Screen.height} {Screen.fullScreenMode}");
        }

        private void Sample()
        {
            Add(_frameAll, Time.unscaledDeltaTime * 1000f);
            Add(_frameMinute, Time.unscaledDeltaTime * 1000f);
            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, _timing) == 1)
            {
                if (_timing[0].cpuMainThreadFrameTime > 0) Add(_cpuAll, (float)_timing[0].cpuMainThreadFrameTime);
                if (_timing[0].gpuFrameTime > 0) Add(_gpuAll, (float)_timing[0].gpuFrameTime);
            }
        }

        private static void Add(int[] bins, float ms)
        {
            int b = (int)(ms / BinMs);
            bins[b < 0 ? 0 : b >= Bins ? Bins - 1 : b]++;
        }

        private static float Quantile(int[] bins, float q)
        {
            long total = 0;
            for (int i = 0; i < Bins; i++) total += bins[i];
            if (total == 0) return float.NaN;
            long want = (long)Math.Ceiling(total * q), seen = 0;
            for (int i = 0; i < Bins; i++)
            {
                seen += bins[i];
                if (seen >= want) return (i + 0.5f) * BinMs;
            }
            return Bins * BinMs;
        }

        private static long Count(int[] bins)
        {
            long total = 0;
            for (int i = 0; i < Bins; i++) total += bins[i];
            return total;
        }

        private void Minute(float now)
        {
            _minute++;
            _nextMinute += 60f;
            MapViewSnapshot map = MapViewSnapshot.Capture();
            long mono = Profiler.GetMonoUsedSizeLong();
            long gcHeap = GC.GetTotalMemory(false);
            // The leak check (2026-12-07): the heap after a full collection, so garbage not yet collected does not
            // read as growth, beside coarse counts of what the host makes (scene objects, TMP texts, and loaded
            // textures, meshes and materials, which a per-frame `new Texture2D` would swell) and of the world itself.
            // Once a minute: the collection and the scans cost a hitch, which lands in that minute's frame times.
            long afterGc = GC.GetTotalMemory(true);
            int things = 0;
            for (int i = 0; i < map.Chunks.Count; i++) things += map.Chunks[i].Things.Count;
            _log.WriteLine(string.Join("\t",
                _minute, F(now - _runStart), map.TicksGame,
                F(Quantile(_frameMinute, 0.5f)), F(Quantile(_frameMinute, 0.9f)),
                Mb(mono), Mb(gcHeap), Mb(Profiler.GetTotalAllocatedMemoryLong()), Mb(Profiler.GetTotalReservedMemoryLong()),
                _exceptions, _errors, _resumes, F(_harness.AchievedTicksPerSecond),
                Mb(afterGc),
                UnityEngine.Object.FindObjectsByType<GameObject>(FindObjectsInactive.Include).Length,
                UnityEngine.Object.FindObjectsByType<TMPro.TMP_Text>(FindObjectsInactive.Include).Length,
                Resources.FindObjectsOfTypeAll<Texture>().Length,
                Resources.FindObjectsOfTypeAll<Mesh>().Length,
                Resources.FindObjectsOfTypeAll<Material>().Length,
                map.Pawns.Count, things,
                SimWorld.God.View.GodViewSnapshot.Capture().Letters.Count));
            Array.Clear(_frameMinute, 0, Bins);
        }

        private void Finish(float now)
        {
            _stage = 99;
            int ticks = MapViewSnapshot.Capture().TicksGame - _startTick;
            var sb = new StringBuilder();
            sb.AppendLine($"wall minutes: {F((now - _runStart) / 60f)}");
            sb.AppendLine($"game ticks: {ticks} ({F(ticks / 60000f)} game days at 60000 ticks/day; {F(ticks / 2500f)} game hours at 2500/hour)");
            sb.AppendLine($"frames: {Count(_frameAll)}; frame ms median {F(Quantile(_frameAll, 0.5f))}, p90 {F(Quantile(_frameAll, 0.9f))}, p99 {F(Quantile(_frameAll, 0.99f))}");
            sb.AppendLine($"cpu main ms (FrameTimingManager, {Count(_cpuAll)} frames): median {F(Quantile(_cpuAll, 0.5f))}, p90 {F(Quantile(_cpuAll, 0.9f))}");
            sb.AppendLine($"gpu ms ({Count(_gpuAll)} frames): median {F(Quantile(_gpuAll, 0.5f))}, p90 {F(Quantile(_gpuAll, 0.9f))}");
            sb.AppendLine($"clock stopped or slowed and pressed on: {_resumes} times (see [Soak] lines in the log)");
            sb.AppendLine($"mono used MB: {Mb(_startMono)} -> {Mb(Profiler.GetMonoUsedSizeLong())}");
            sb.AppendLine($"native allocated MB: {Mb(_startNative)} -> {Mb(Profiler.GetTotalAllocatedMemoryLong())}");
            sb.AppendLine($"vSyncCount {QualitySettings.vSyncCount}, targetFrameRate {Application.targetFrameRate}, screen {Screen.width}x{Screen.height} {Screen.fullScreenMode}");
            lock (_firstProblems)
            {
                sb.AppendLine($"exceptions: {_exceptions}, errors: {_errors}");
                sb.Append(_firstProblems);
            }
            File.WriteAllText(Path.Combine(_outDir, "soak.txt"), sb.ToString());
            _log.Dispose();
            Debug.Log("[Soak] done; quitting\n" + sb);
            Application.Quit();
        }

        private static string F(float v) => v.ToString("F2", CultureInfo.InvariantCulture);
        private static string Mb(long bytes) => (bytes / (1024f * 1024f)).ToString("F1", CultureInfo.InvariantCulture);
    }
}
