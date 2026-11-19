using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

namespace SimWorldHost.Verify
{
    /// <summary>
    /// The release-candidate verify mode. Inert unless the player is launched with
    /// <c>-verify &lt;outDir&gt; [-verify-scenario solo|populated|both] [-verify-days &lt;n&gt;] [-verify-timeout-min &lt;m&gt;]</c>
    /// (defaults: both, 61 days, 240 minutes per scenario). Runs one <see cref="VerifyRunner"/> per scenario in
    /// turn, solo first on the game the scene started, then writes <c>verify_report.json</c> with the
    /// <see cref="VerifyVerdict"/> across them and quits with its exit code: 0 only when every one of the 25 tracker
    /// groups passed in each scenario it applies to.
    ///
    /// <para/>Meant for a Release player launched with <c>-batchmode -nographics</c>. With no graphics device
    /// <see cref="MapRenderer"/> has nothing to draw on (its <c>RenderMeshInstanced</c> throws every frame), so the
    /// session disables it; the runner consumes the map's deltas itself, as the renderer would.
    /// </summary>
    public sealed class VerifySession : MonoBehaviour
    {
        private string _outDir;
        private int _days = 61;
        private double _timeoutMinutes = 240;
        private readonly Queue<string> _pending = new Queue<string>();
        private readonly VerifyVerdict _verdict = new VerifyVerdict();
        private readonly System.Diagnostics.Stopwatch _wall = new System.Diagnostics.Stopwatch();
        private int _started;
        private VerifyRunner _current;
        private bool _advance;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            string[] args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-verify");
            if (i < 0 || i + 1 >= args.Length) return;
            var session = new GameObject("VerifySession").AddComponent<VerifySession>();
            session._outDir = args[i + 1];
            int d = Array.IndexOf(args, "-verify-days");
            if (d >= 0 && d + 1 < args.Length) session._days = int.Parse(args[d + 1], CultureInfo.InvariantCulture);
            int t = Array.IndexOf(args, "-verify-timeout-min");
            if (t >= 0 && t + 1 < args.Length) session._timeoutMinutes = double.Parse(args[t + 1], CultureInfo.InvariantCulture);
            int s = Array.IndexOf(args, "-verify-scenario");
            string which = s >= 0 && s + 1 < args.Length ? args[s + 1] : "both";
            foreach (string scenario in VerifyScenarios.All)
            {
                if (which == "both" || which == scenario) session._pending.Enqueue(scenario);
            }
            if (session._pending.Count == 0) Debug.LogError($"[Verify] Unknown -verify-scenario '{which}'; expected solo, populated or both.");
        }

        private void Start()
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            Directory.CreateDirectory(_outDir);
            _wall.Start();
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                foreach (MapRenderer r in FindObjectsByType<MapRenderer>(FindObjectsSortMode.None)) r.enabled = false;
                Debug.Log("[Verify] No graphics device: MapRenderer disabled; the runner consumes map deltas itself.");
            }
            Debug.Log($"[Verify] Verify mode: scenarios {string.Join(", ", _pending)}, {_days} in-game days each, report to {_outDir}.");
            _advance = true;
        }

        private void Update()
        {
            if (!_advance) return;
            _advance = false;
            if (_current != null) Destroy(_current.gameObject);
            _current = null;

            if (_pending.Count == 0)
            {
                Finish();
                return;
            }

            string scenario = _pending.Dequeue();
            _current = new GameObject("VerifyRunner_" + scenario).AddComponent<VerifyRunner>();
            _current.Configure(scenario, _outDir, _days, _timeoutMinutes, newGame: _started > 0, finished: Done);
            _started++;
        }

        private void Done(VerifyRunner runner)
        {
            _verdict.Add(runner.Scenario, runner.Report);
            _advance = true;
        }

        private void Finish()
        {
            File.WriteAllText(Path.Combine(_outDir, "verify_report.json"), _verdict.ToJson());
            Debug.Log($"[Verify] Verdict after {_wall.Elapsed.TotalSeconds:0} s, exit {_verdict.ExitCode}:\n{_verdict.ToTable()}");
            Application.Quit(_verdict.ExitCode);
            enabled = false;
        }
    }
}
