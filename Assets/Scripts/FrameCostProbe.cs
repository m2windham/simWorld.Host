using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using SimWorld.Map.View;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.LowLevel;
using UnityEngine.PlayerLoop;

namespace SimWorldHost
{
    /// <summary>
    /// The frame-cost measurement of docs/NOW.md ("Fidelity lane") for a standalone player, where the
    /// Editor-side <c>tools/unity/FrameCost.cs</c> cannot run. Inert unless the player is launched with
    /// <c>-framecost &lt;outDir&gt; [-framecost-label &lt;label&gt;] [-framecost-tick &lt;tick&gt;] [-framecost-pivot &lt;x,z&gt;]
    /// [-framecost-views &lt;vs,vs,...&gt;] [-framecost-burstgap &lt;frames&gt;] [-framecost-yaw &lt;degrees&gt;]</c>;
    /// then it runs the sim to tick <see cref="WarmTick"/> (or the given tick, at the fastest speed so a built
    /// compound is minutes away, not an hour), pauses it, and for ViewSize 6, 12, 30 and 60 (or the given list) on the pivot
    /// (100,0,100, or the given cell) settles
    /// 60 frames, samples 200 (render counters; wall-clock frame time; main-thread work timed in the player
    /// loop; FrameTimingManager render thread and GPU time; vsync off), writes one capture per ViewSize and a markdown table, then
    /// quits. At ViewSize 6 and 12 it also writes <see cref="BurstCaptures"/> more captures, <c>-framecost-burstgap</c> (default 3)
    /// frames apart, after the timed frames, so swaying trees and their shadows can be compared frame to frame. Built as a Release player (tools/unity/BuildPlayer.cs), which opens no player connection: the
    /// timing comes from FrameTimingManager (needs PlayerSettings.enableFrameTimingStats), and a render
    /// counter that is not recorded in this build reads NaN rather than 0.
    /// Launched with <c>-batchmode</c> (never <c>-nographics</c>, which drops the GPU device) the player opens no
    /// window at all: the probe then renders the camera into a <see cref="BatchWidth"/> x <see cref="BatchHeight"/>
    /// RenderTexture, renders it itself every frame (batchmode renders no camera on its own) and reads captures
    /// back from it (ScreenCapture needs a window), so batchmode captures
    /// show the world without the screen-space UI, unless <c>-framecost-ui</c> asks for it: then a UI-only
    /// camera draws the shell's canvas into the same target for each capture (never on a timed frame), and
    /// <c>-framecost-tabs citizens,work,...</c> also opens each register tab in turn, after the ViewSizes,
    /// for one capture each at the first ViewSize. <c>-framecost-populated</c> starts the game again with rival
    /// civilizations at time zero (<see cref="SimHarness.SoloStart"/> false) before anything is measured. <c>-framecost-yaw</c> (batchmode only) orbits the camera about the
    /// pivot to that yaw before each render, so the far side of a building can be seen: 225 looks from the north-east.
    /// <c>-framecost-snow</c> lays a synthetic snow field through <see cref="MapRenderer.SetSnowDepths"/>, only while the
    /// seam's real snow is bare (real snow arriving later replaces it): depth rising west to east across the pivot from
    /// bare to 1, wavering along z, so every snow category is in frame. While it is shown it is handed over again every
    /// frame at the same version, which must not re-upload; the report records how many uploads there were.
    /// <c>-framecost-blizzard</c> makes the sim snow for real while it warms up: the open map's climate is made
    /// <see cref="BlizzardMeanTemperature"/> on average and its weather held at <c>SnowHard</c>, so the snow the
    /// capture shows is the core's own, through the seam. Pair it with a raised <c>-framecost-tick</c>; snow builds over
    /// tens of thousands of ticks. The report records what the seam's snow layer held when the sim paused.
    /// </summary>
    public sealed class FrameCostProbe : MonoBehaviour
    {
        private float[] _viewSizes = { 6f, 12f, 30f, 60f };
        private const int SettleFrames = 60;
        private const int SampleFrames = 200;
        private const int WarmTick = 600;
        private const float BurstMaxViewSize = 12f;
        private const int BurstCaptures = 4;
        private const int BatchWidth = 1176;
        private const int BatchHeight = 591;
        private int _burstGap = 3;
        private float? _yaw;

        private string _outDir;
        private string _label = "player";
        private int _warmTick = WarmTick;
        private Vector3 _pivot = new Vector3(100f, 0f, 100f);
        private bool _sped;
        private string _placed = "";
        private IsoCamera _cam;
        private MapRenderer _renderer;
        private SimHarness _harness;
        private bool _warm;
        private int _pausedAtTick;
        private int _step;
        private int _frame;
        private int _burst;      // captures taken in the current burst; 0 when none is running
        private int _burstFrame;
        // ScreenCapture.CaptureScreenshot renders at the end of the frame it is called in, so the camera may only
        // move to the next ViewSize on a later frame; moving it in the same frame captured the next zoom.
        private bool _captured;
        private RenderTexture _target;   // batchmode only: the camera's render target, read back for captures
        private Texture2D _readback;
        private Camera _view;
        private bool _withUi;
        private bool _snow;
        private float[] _snowDepths;
        private bool _snowLaid;
        private bool _blizzard;
        private bool _populated;   // -framecost-populated: restart once with rivals at time zero, as verify's populated scenario
        private bool _caravan;     // -framecost-caravan: land one rival caravan at the focused settlement, for a Trade capture
        private string _dwelling;  // -framecost-dwelling House_X: finish that rung's research and warm fast, for a capture of houses
        private bool _war;         // -framecost-war: with -framecost-caravan, then declare war on the caravan's civilization
        private const int SyntheticSnowVersion = int.MinValue;   // never a version the core hands out
        private const float BlizzardMeanTemperature = -30f;
        private string _snowAtPause = "";
        private Camera _uiCam;
        private Canvas _uiCanvas;
        private RenderTexture _uiTarget;
        private Texture2D _uiReadback;
        private UI.RegisterTab[] _tabs = System.Array.Empty<UI.RegisterTab>();
        private int _tabStep = -1;
        private bool _tabClicked;
        private const int TabFrames = 10;
        private bool _inspectHouse;  // -framecost-inspect-house: after the ViewSizes, select a house's cell and capture the inspector
        private int _houseStep = -1; // -1 not started, 0 selected and waiting, 1 done
        private bool _houseCaptured;
        private const float HouseViewSize = 12f;
        private bool _showCitizen;   // -framecost-citizen: after the ViewSizes, open a settler's detail and the era gates, capture both
        private int _citizenStep = -1; // -1 not started, 0 opened and waiting, 1 done
        private bool _playtest2;      // -framecost-playtest2: after the citizen, one capture per second-playtest fix (Scenes)
        private bool _wiring;         // -framecost-wiring: the same scene runner over WiringScenes (era wiring, 2026-11-25)
        private int _sceneStep = -1;  // index into Scenes while running, -1 not started
        private bool _sceneSet;
        private ProfilerRecorder _setPass, _tris;
        // Unity 6.5 has no single draw-call total: standard, instanced and SRP Batcher draws are separate counters.
        private readonly ProfilerRecorder[] _draws = new ProfilerRecorder[3];
        private readonly FrameTiming[] _timing = new FrameTiming[1];
        private readonly List<double>[] _series = new List<double>[7];
        private readonly StringBuilder _report = new StringBuilder();

        // Main-thread work: from the start of Initialization to the end of FinishFrameRendering, timed by two
        // systems spliced into the player loop. That skips TimeUpdate (where the frame cap and the wait for
        // the last present sit) and PresentAfterDraw; it keeps scripts, culling and render submission, and
        // any wait for a render thread that is behind. FrameTimingManager's cpuMainThreadFrameTime minus
        // cpuMainThreadPresentWaitTime came out negative in this player, and profiler markers are not
        // recorded in a Release build.
        private static readonly System.Diagnostics.Stopwatch WorkClock = new System.Diagnostics.Stopwatch();
        private static double _lastWorkMs = double.NaN;
        private struct WorkStart { }
        private struct WorkEnd { }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            string[] args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, "-framecost");
            if (i < 0 || i + 1 >= args.Length) return;
            PlayerLoopSystem loop = PlayerLoop.GetCurrentPlayerLoop();
            for (int s = 0; s < loop.subSystemList.Length; s++)
            {
                ref PlayerLoopSystem phase = ref loop.subSystemList[s];
                if (phase.type == typeof(Initialization))
                    phase.subSystemList = Splice(phase.subSystemList, 0, new PlayerLoopSystem { type = typeof(WorkStart), updateDelegate = WorkClock.Restart });
                else if (phase.type == typeof(PostLateUpdate))
                {
                    int at = System.Array.FindIndex(phase.subSystemList, x => x.type == typeof(PostLateUpdate.FinishFrameRendering)) + 1;
                    phase.subSystemList = Splice(phase.subSystemList, at, new PlayerLoopSystem
                    {
                        type = typeof(WorkEnd),
                        updateDelegate = () => _lastWorkMs = WorkClock.Elapsed.TotalMilliseconds,
                    });
                }
            }
            PlayerLoop.SetPlayerLoop(loop);
            var probe = new GameObject("FrameCostProbe").AddComponent<FrameCostProbe>();
            probe._outDir = args[i + 1];
            int l = System.Array.IndexOf(args, "-framecost-label");
            if (l >= 0 && l + 1 < args.Length) probe._label = args[l + 1];
            int t = System.Array.IndexOf(args, "-framecost-tick");
            if (t >= 0 && t + 1 < args.Length) probe._warmTick = int.Parse(args[t + 1], CultureInfo.InvariantCulture);
            int v = System.Array.IndexOf(args, "-framecost-views");
            if (v >= 0 && v + 1 < args.Length)
                probe._viewSizes = System.Array.ConvertAll(args[v + 1].Split(','), x => float.Parse(x, CultureInfo.InvariantCulture));
            int g = System.Array.IndexOf(args, "-framecost-burstgap");
            if (g >= 0 && g + 1 < args.Length) probe._burstGap = int.Parse(args[g + 1], CultureInfo.InvariantCulture);
            int y = System.Array.IndexOf(args, "-framecost-yaw");
            if (y >= 0 && y + 1 < args.Length) probe._yaw = float.Parse(args[y + 1], CultureInfo.InvariantCulture);
            probe._withUi = System.Array.IndexOf(args, "-framecost-ui") >= 0;
            probe._snow = System.Array.IndexOf(args, "-framecost-snow") >= 0;
            probe._blizzard = System.Array.IndexOf(args, "-framecost-blizzard") >= 0;
            probe._populated = System.Array.IndexOf(args, "-framecost-populated") >= 0;
            probe._caravan = System.Array.IndexOf(args, "-framecost-caravan") >= 0;
            probe._war = System.Array.IndexOf(args, "-framecost-war") >= 0;
            probe._inspectHouse = System.Array.IndexOf(args, "-framecost-inspect-house") >= 0;
            probe._showCitizen = System.Array.IndexOf(args, "-framecost-citizen") >= 0;
            probe._playtest2 = System.Array.IndexOf(args, "-framecost-playtest2") >= 0;
            probe._wiring = System.Array.IndexOf(args, "-framecost-wiring") >= 0;
            if (probe._wiring) probe._playtest2 = true;
            if (probe._playtest2) probe._withUi = true;
            int dw = System.Array.IndexOf(args, "-framecost-dwelling");
            if (dw >= 0 && dw + 1 < args.Length) probe._dwelling = args[dw + 1];
            int tb = System.Array.IndexOf(args, "-framecost-tabs");
            if (tb >= 0 && tb + 1 < args.Length)
            {
                probe._tabs = System.Array.ConvertAll(args[tb + 1].Split(','), x => (UI.RegisterTab)System.Enum.Parse(typeof(UI.RegisterTab), x, true));
                probe._withUi = true;
            }
            int p = System.Array.IndexOf(args, "-framecost-pivot");
            if (p >= 0 && p + 1 < args.Length)
            {
                string[] xz = args[p + 1].Split(',');
                probe._pivot = new Vector3(float.Parse(xz[0], CultureInfo.InvariantCulture), 0f, float.Parse(xz[1], CultureInfo.InvariantCulture));
            }
        }

        private static PlayerLoopSystem[] Splice(PlayerLoopSystem[] systems, int at, PlayerLoopSystem added)
        {
            var list = new List<PlayerLoopSystem>(systems);
            list.Insert(at, added);
            return list.ToArray();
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
            _setPass = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
            _tris = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            string kind = Application.isBatchMode ? "batchmode player" : "player";
            _report.AppendLine($"# Frame cost: {_label} ({kind}, {Application.version}, {SystemInfo.graphicsDeviceName})");
            _report.AppendLine();
            _report.AppendLine($"Pivot ({_pivot.x},0,{_pivot.z}), sim paused at tick ~{_warmTick}, {(Application.isBatchMode ? $"{BatchWidth}x{BatchHeight} RenderTexture, no UI" : $"{Screen.width}x{Screen.height}")}, {SettleFrames} settle + {SampleFrames} sampled frames per ViewSize. Medians (p90).");
            _report.AppendLine();
            _report.AppendLine("| ViewSize | Draw calls | SetPass | Triangles | Frame ms | CPU main work ms | CPU render ms | GPU ms |");
            _report.AppendLine("| -: | -: | -: | -: | -: | -: | -: | -: |");
        }

        /// <summary>Probe only, never a game path: lands one caravan of the first civilization that is not ours
        /// at the focused settlement through <c>Economy.TraderArrival.Land</c>, as the Trade tests do, so a capture
        /// can show a caravan at tick zero (none arrive on their own that early).</summary>
        private void LandCaravan()
        {
            int? tile = SimWorld.God.View.GodViewSnapshot.Capture().FocusedSettlementTile;
            if (!tile.HasValue) return;
            _caravan = false;
            SimWorld.World.Settlement host = SimWorld.God.AttentionManager.SettlementAt(tile.Value);
            SimWorld.Factions.Faction player = SimWorld.Sim.Find.FactionManager.OfPlayer;
            SimWorld.Factions.Faction rival = null;
            foreach (SimWorld.Factions.Faction f in SimWorld.Sim.Find.FactionManager.AllFactionsListForReading)
            {
                if (f != player && !f.defeated && !f.def.permanentEnemy) { rival = f; break; }
            }
            var stock = new List<(SimWorld.Defs.ThingDef, int)>
            {
                (SimWorld.Defs.DefDatabase<SimWorld.Defs.ThingDef>.GetNamed("WoodLog"), 40),
                (SimWorld.Defs.DefDatabase<SimWorld.Defs.ThingDef>.GetNamed("Silver"), 600),
            };
            var caravan = SimWorld.Economy.TraderArrival.Land(host,
                SimWorld.Defs.DefDatabase<SimWorld.Economy.TraderKindDef>.GetNamed("Caravan_Tribal_BulkGoods"), rival, stock,
                new SimWorld.Sim.RandomStream(4242));
            Debug.Log("FrameCostProbe: landed a caravan of " + (rival?.name ?? "no civilization") + " at " + host?.name + ": " + (caravan != null));
            if (_war && rival != null)
                Debug.Log("FrameCostProbe: " + SimWorld.God.View.GodCommands.DeclareWar(rival.loadID).Reason);
        }

        /// <summary>Probe only, never a game path: finishes the research a dwelling rung needs (and what that needs)
        /// through the core's <c>ResearchManager.FinishProject</c>, so a capture can show houses going up and roofed
        /// without a run long enough to research them. The settlement then plans and raises them itself.</summary>
        private void FinishDwellingResearch()
        {
            var rung = SimWorld.Defs.DefDatabase<SimWorld.Building.DwellingDef>.GetNamed(_dwelling);
            var todo = new Stack<SimWorld.Research.ResearchProjectDef>(rung.researchPrerequisites);
            while (todo.Count > 0)
            {
                SimWorld.Research.ResearchProjectDef r = todo.Pop();
                if (r.IsFinished) continue;
                if (r.prerequisites != null) foreach (var pre in r.prerequisites) todo.Push(pre);
                if (r.hiddenPrerequisites != null) foreach (var pre in r.hiddenPrerequisites) todo.Push(pre);
                SimWorld.Sim.Find.ResearchManager.FinishProject(r);
            }
            Debug.Log($"FrameCostProbe: research for {_dwelling} finished; preferred rung now {SimWorld.Building.DwellingUtility.PreferredDwellingDef()?.defName}");
            _dwellingResearched = true;
        }

        private bool _dwellingResearched;

        private void LateUpdate()
        {
            if (_renderer == null) _renderer = FindAnyObjectByType<MapRenderer>();
            if (_cam == null) _cam = FindAnyObjectByType<IsoCamera>();
            if (_harness == null) _harness = FindAnyObjectByType<SimHarness>();
            if (_populated && _harness != null)
            {
                _populated = false;
                _harness.SoloStart = false;
                _harness.StartGame();
            }
            if (_caravan && _harness != null && !_populated) LandCaravan();
            if (_dwelling != null && !_dwellingResearched && _harness != null && !_populated && _renderer != null && _renderer.HasScene) FinishDwellingResearch();
            if (_dwelling != null && !_warm && _harness != null)
            {
                // Houses take days to raise; warm as fast as verify does, then the capture runs at the normal pace.
                _harness.TicksPerSecond = 4000f;
                _harness.MaxTicksPerFrame = 60;
            }
            if (_renderer == null || _cam == null || _harness == null || !_renderer.HasScene) return;
            if (_snow)
            {
                // Laid once, and only on bare ground; then re-handed while it is still what the overlay shows.
                if (!_snowLaid)
                {
                    _snowLaid = true;
                    if (!_renderer.Snow.HasSnow)
                    {
                        _snowDepths = SnowField(MapViewSnapshot.Capture().Terrain, _pivot);
                        _renderer.SetSnowDepths(SyntheticSnowVersion, _snowDepths);
                    }
                }
                else if (_snowDepths != null && _renderer.Snow.Version == SyntheticSnowVersion)
                {
                    _renderer.SetSnowDepths(SyntheticSnowVersion, _snowDepths);
                }
            }
            if (_blizzard && !_warm && _frame % 15 == 0) HoldBlizzard();
            if (Application.isBatchMode && _target == null)
            {
                _target = new RenderTexture(BatchWidth, BatchHeight, 24);
                _readback = new Texture2D(BatchWidth, BatchHeight, TextureFormat.RGB24, false);
                _view = _cam.GetComponent<Camera>();
                _view.targetTexture = _target;
                if (_withUi) AttachUi();
            }
            // A batchmode player renders no camera by itself; render this one here, inside the timed main-thread work.
            if (_view != null)
            {
                // IsoCamera writes its own yaw every frame; turned here, right before the render, so the render sees it.
                if (_yaw.HasValue)
                {
                    float distance = Vector3.Distance(_view.transform.position, _cam.Pivot);
                    _view.transform.rotation = Quaternion.Euler(IsoCamera.Pitch, _yaw.Value, 0f);
                    _view.transform.position = _cam.Pivot - _view.transform.forward * distance;
                }
                _view.Render();
            }

            FrameTimingManager.CaptureFrameTimings();
            _frame++;
            if (_houseStep == 0)
            {
                HouseStep();
                return;
            }
            if (_citizenStep == 0)
            {
                CitizenStep();
                return;
            }
            if (_sceneStep >= 0)
            {
                SceneStep();
                return;
            }
            if (_tabStep >= 0)
            {
                TabStep();
                return;
            }
            if (!_warm)
            {
                // Only a raised tick changes the speed, so the default run stays exactly as it was measured.
                if (!_sped && _warmTick > WarmTick)
                {
                    UI.UiShell shell = FindAnyObjectByType<UI.UiShell>();
                    if (shell != null) { shell.TimeControls.SetSpeed(2); _sped = true; }
                }
                if (_frame % 15 != 0) return;
                MapViewSnapshot snapshot = MapViewSnapshot.Capture();
                int tick = snapshot.TicksGame;
                if (tick < _warmTick) return;
                _placed = Placed(snapshot);
                _snowAtPause = SnowSummary(snapshot.Snow);
                _harness.Paused = true;
                _pausedAtTick = tick;
                _warm = true;
                Begin();
                return;
            }
            if (_frame <= SettleFrames) return;

            if (_captured)
            {
                _captured = false;
                NextStep();
                return;
            }

            if (_burst > 0)
            {
                if (_frame - _burstFrame < _burstGap) return;
                _burstFrame = _frame;
                Capture(Path.Combine(_outDir, $"{_label}_vs{(int)_viewSizes[_step]}_b{_burst}.png"));
                if (++_burst <= BurstCaptures) return;
                _burst = 0;
                _captured = true;
                return;
            }

            uint n = FrameTimingManager.GetLatestTimings(1, _timing);
            long draws = 0;
            foreach (ProfilerRecorder r in _draws) draws += r.LastValue;
            _series[0].Add(_draws[0].Valid ? draws : double.NaN);
            _series[1].Add(_setPass.Valid ? _setPass.LastValue : double.NaN);
            _series[2].Add(_tris.Valid ? _tris.LastValue : double.NaN);
            _series[3].Add(Time.unscaledDeltaTime * 1000.0);
            _series[4].Add(_lastWorkMs);  // the previous frame's, complete; this one's is still running
            // A batchmode player presents nothing and FrameTimingManager reports 0 for both; NaN keeps that out of the table.
            bool timed = n > 0 && _target == null;
            _series[6].Add(timed ? _timing[0].cpuRenderThreadFrameTime : double.NaN);
            _series[5].Add(timed ? _timing[0].gpuFrameTime : double.NaN);
            if (_series[0].Count < SampleFrames) return;

            int vs = (int)_viewSizes[_step];
            _report.AppendLine($"| {vs} | {Pct(0, 0.5):0} | {Pct(1, 0.5):0} | {Pct(2, 0.5) / 1e6:0.00}M | {Pct(3, 0.5):0.00} ({Pct(3, 0.9):0.00}) | " +
                               $"{Pct(4, 0.5):0.00} ({Pct(4, 0.9):0.00}) | {Pct(6, 0.5):0.00} ({Pct(6, 0.9):0.00}) | {Pct(5, 0.5):0.00} ({Pct(5, 0.9):0.00}) |");
            Capture(Path.Combine(_outDir, $"{_label}_vs{vs}.png"));
            if (_viewSizes[_step] <= BurstMaxViewSize)
            {
                _burst = 1;
                _burstFrame = _frame;
                return;
            }
            _captured = true;
        }

        // In batchmode the target holds this frame's render, made above in LateUpdate.
        private void Capture(string path)
        {
            if (_target == null) { ScreenCapture.CaptureScreenshot(path); return; }
            RenderTexture.active = _target;
            _readback.ReadPixels(new Rect(0, 0, BatchWidth, BatchHeight), 0, 0);
            RenderTexture.active = null;
            if (_uiCam != null) DrawUiOver();
            File.WriteAllBytes(path, _readback.EncodeToPNG());
        }

        // Each door and bed on the map, any stage, as defName (x,z) rotation; once, so not per frame. Then each block
        // of built roof (RoofBlocks, as MapRenderer draws it), then each dwelling plot (REQ 007) with its state.
        private static string Placed(MapViewSnapshot snapshot)
        {
            var sb = new StringBuilder();
            foreach (ThingView t in snapshot.AllThings())
            {
                if (t.DefName.EndsWith("Door") || t.DefName.EndsWith("Bed"))
                    sb.Append($"{t.DefName} ({t.Position.x},{t.Position.z}) {t.Rotation}; ");
            }
            if (sb.Length == 0) sb.Append("none");

            RoofLayer roofs = snapshot.Roofs;
            var natural = new bool[roofs.Palette.Count];
            for (int i = 0; i < natural.Length; i++) natural[i] = roofs.Palette[i].IsNatural;
            List<RoofBlocks.Block> blocks = RoofBlocks.Find(roofs.SizeX, roofs.SizeZ, roofs.Cells, natural);
            sb.Append($"\n\nBuilt roof blocks: {blocks.Count}\n\n");
            if (blocks.Count > 0) sb.Append("| Roof | Cells x | Cells z | Cells | Shape |\n| :- | :- | :- | -: | :- |\n");
            foreach (RoofBlocks.Block b in blocks)
            {
                sb.Append($"| {roofs.Palette[b.PaletteIndex].DefName} | {b.MinX}..{b.MaxX} | {b.MinZ}..{b.MaxZ} | {b.Cells.Count} | " +
                          $"{(b.IsRectangle ? "pitched" : "flat slab")} |\n");
            }
            sb.Append($"\n\nDwelling plots: {snapshot.Dwellings.Count}, outdoor air {snapshot.OutdoorTemperature:0.0} C\n\n");
            if (snapshot.Dwellings.Count > 0) sb.Append("| Rung | Min | Size | Facing | Complete | Beds | Household | Indoor C |\n| :- | :- | :- | :- | :- | :- | :- | -: |\n");
            foreach (DwellingView d in snapshot.Dwellings)
            {
                sb.Append($"| {d.DefName} | ({d.OccupiedMin.x},{d.OccupiedMin.z}) | {d.OccupiedSize.x}x{d.OccupiedSize.z} | {d.Rotation} | {d.IsComplete} | " +
                          $"{d.BedsStanding}/{d.BedsPlanned} | {d.HouseholdName ?? "vacant"} | {(d.IndoorTemperature.HasValue ? d.IndoorTemperature.Value.ToString("0.0", CultureInfo.InvariantCulture) : "-")} |\n");
            }
            return sb.ToString();
        }

        // The UI drawn into its own transparent target and laid over the world capture here, on the CPU: a second
        // URP camera into the world's target clears it whatever its clear flags say. UI blending onto transparent
        // black leaves colour premultiplied by alpha and alpha squared, so the world shows through by 1 - sqrt(a).
        private void DrawUiOver()
        {
            // Rows the shell made since the last capture start on the default layer; the UI camera sees one.
            foreach (Transform t in _uiCanvas.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = _uiCam.gameObject.layer;
            _uiCam.Render();
            RenderTexture.active = _uiTarget;
            _uiReadback.ReadPixels(new Rect(0, 0, BatchWidth, BatchHeight), 0, 0);
            RenderTexture.active = null;

            Color32[] world = _readback.GetPixels32();
            Color32[] ui = _uiReadback.GetPixels32();
            for (int i = 0; i < world.Length; i++)
            {
                float keep = 1f - Mathf.Sqrt(ui[i].a / 255f);
                world[i].r = (byte)Mathf.Min(255f, ui[i].r + world[i].r * keep);
                world[i].g = (byte)Mathf.Min(255f, ui[i].g + world[i].g * keep);
                world[i].b = (byte)Mathf.Min(255f, ui[i].b + world[i].b * keep);
            }
            _readback.SetPixels32(world);
        }

        // The shell's overlay canvas is never drawn in batchmode; it gets a camera of its own, with no
        // post-processing (the tilt-shift would blur the panels), drawn only when a capture is taken.
        private void AttachUi()
        {
            UI.UiShell shell = FindAnyObjectByType<UI.UiShell>();
            if (shell == null) return;
            _uiCanvas = shell.GetComponentInChildren<Canvas>();
            int layer = LayerMask.NameToLayer("UI");
            var go = new GameObject("FrameCostUiCamera") { layer = layer };
            _uiCam = go.AddComponent<Camera>();
            _uiCam.enabled = false;
            _uiCam.clearFlags = CameraClearFlags.SolidColor;
            _uiCam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            _uiCam.cullingMask = 1 << layer;
            _uiTarget = new RenderTexture(BatchWidth, BatchHeight, 24, RenderTextureFormat.ARGB32);
            _uiReadback = new Texture2D(BatchWidth, BatchHeight, TextureFormat.RGBA32, false);
            _uiCam.targetTexture = _uiTarget;
            _uiCanvas.renderMode = RenderMode.ScreenSpaceCamera;
            _uiCanvas.worldCamera = _uiCam;
            _uiCanvas.planeDistance = 1f;
        }

        // After the ViewSizes: each requested register tab, opened as a click would, captured TabFrames later.
        private void TabStep()
        {
            if (_frame % TabFrames != 0) return;
            UI.UiShell shell = FindAnyObjectByType<UI.UiShell>();
            if (_tabClicked)
            {
                Capture(Path.Combine(_outDir, $"{_label}_tab_{_tabs[_tabStep].ToString().ToLowerInvariant()}.png"));
                _tabClicked = false;
                if (++_tabStep >= _tabs.Length) Finish();
                return;
            }
            shell.RegisterTabs.Click(_tabs[_tabStep]);
            _tabClicked = true;
        }

        // After the ViewSizes: the camera on a house (a finished one with a household if there is one), its middle
        // cell selected as a click would, and the inspector captured TabFrames later with its lines in the report.
        private bool SelectHouse()
        {
            MapViewSnapshot s = MapViewSnapshot.Capture();
            DwellingView pick = null;
            foreach (DwellingView d in s.Dwellings)
            {
                if (pick == null || (d.IsComplete && d.HouseholdName != null && !(pick.IsComplete && pick.HouseholdName != null))) pick = d;
            }
            UI.UiShell shell = FindAnyObjectByType<UI.UiShell>();
            if (pick == null || shell == null)
            {
                _report.AppendLine().AppendLine("Inspect house: no dwelling on the map" + (shell == null ? " or no UI shell" : "") + ".");
                return false;
            }
            int x = pick.OccupiedMin.x + pick.OccupiedSize.x / 2, z = pick.OccupiedMin.z + pick.OccupiedSize.z / 2;
            _cam.Pivot = new Vector3(x + 0.5f, 0f, z + 0.5f);
            _cam.ViewSize = HouseViewSize;
            UI.UiSelection.SelectedCell = new Vector3Int(x, 0, z);
            shell.RefreshInspector();
            return true;
        }

        private void HouseStep()
        {
            if (_frame % TabFrames != 0) return;
            if (_houseCaptured)
            {
                // A windowed capture is written at the end of its frame; quit no sooner than a round later.
                _houseStep = 1;
                _frame = 0;
                NextStep();
                return;
            }
            UI.UiShell shell = FindAnyObjectByType<UI.UiShell>();
            shell.RefreshInspector();
            Capture(Path.Combine(_outDir, $"{_label}_inspect_house.png"));
            _report.AppendLine().AppendLine($"Inspect house, cell {UI.UiSelection.SelectedCell}: " + shell.Inspector.ShownTitle);
            foreach (UI.InspectorLine line in shell.Inspector.ShownLines) _report.AppendLine("- " + line.Text);
            _houseCaptured = true;
        }

        // After the ViewSizes: the camera on the first settler, their detail open as a click on them would, and
        // the era gates dropped down, captured TabFrames later with the panel's lines in the report.
        private bool OpenCitizen()
        {
            UI.UiShell shell = FindAnyObjectByType<UI.UiShell>();
            int? tile = SimWorld.God.View.GodViewSnapshot.Capture().FocusedSettlementTile;
            if (shell == null || !tile.HasValue) return false;
            SimWorld.God.View.SettlementRoster roster = SimWorld.God.View.GodViewSnapshot.CitizensOf(tile.Value);
            if (roster == null || roster.Citizens.Count == 0) return false;
            int id = roster.Citizens[0].ThingId;
            foreach (PawnView p in MapViewSnapshot.Capture().Pawns)
            {
                if (p.ThingId != id) continue;
                _cam.Pivot = new Vector3(p.Position.x + 0.5f, 0f, p.Position.z + 0.5f);
                UI.UiSelection.SelectedCell = new Vector3Int(p.Position.x, 0, p.Position.z);
            }
            _cam.ViewSize = HouseViewSize;
            shell.ShowCitizen(id);
            if (!shell.StatusBar.GatesOpen) shell.StatusBar.ToggleGates();
            return true;
        }

        private void CitizenStep()
        {
            if (_frame % TabFrames != 0) return;
            if (_citizenStep == 0 && _frame > TabFrames)
            {
                _citizenStep = 1;
                _frame = 0;
                FindAnyObjectByType<UI.UiShell>().StatusBar.ToggleGates();
                NextStep();
                return;
            }
            UI.UiShell shell = FindAnyObjectByType<UI.UiShell>();
            shell.Refresh();
            Capture(Path.Combine(_outDir, $"{_label}_citizen.png"));
            _report.AppendLine().AppendLine("Citizen: " + shell.Citizen.ShownTitle);
            foreach (UI.DetailLine line in shell.Citizen.ShownLines) _report.AppendLine("- " + line);
            _report.AppendLine().AppendLine("Era: " + shell.StatusBar.ShownEra);
            foreach (string g in shell.StatusBar.ShownGates) _report.AppendLine("- " + g);
        }

        // ---- -framecost-playtest2: one capture per fix of the second playtest ----

        private static readonly string[] Scenes =
            { "topbar", "inspector", "confirm", "work", "research", "zones", "letters", "corpse", "era", "recenter",
              "recentered", "save", "baby", "zonesbefore", "newgame", "zonesafter", "raid", "raidjump" };

        private string _killed = "nobody killed";
        private readonly StringBuilder _inBeds = new StringBuilder();

        private void SceneStep()
        {
            if (_frame % TabFrames != 0) return;
            UI.UiShell shell = FindAnyObjectByType<UI.UiShell>();
            string[] scenes = _wiring ? WiringScenes : Scenes;
            string scene = scenes[_sceneStep];
            if (!_sceneSet)
            {
                if (_wiring) SetWiringScene(shell, scene);
                else SetScene(shell, scene);
                _sceneSet = true;
                return;
            }
            shell.Refresh();
            if (scene == "work")
            {
                // Sideways to the end, as the playtest scrolled it: the cells pass under the names. Through the
                // scroll itself, so the rows only go as far as they can (a raw -400 ran past the content).
                var view = shell.Register.Work.transform.Find("RowsView");
                var scroll = view != null ? view.GetComponent<UnityEngine.UI.ScrollRect>() : null;
                if (scroll != null) scroll.horizontalNormalizedPosition = 1f;
                shell.Register.Work.FollowScroll();
            }
            Capture(Path.Combine(_outDir, $"{_label}_{(_wiring ? "wiring" : "pt2")}_{scene}.png"));
            if (_wiring) ReportWiringScene(shell, scene);
            else ReportScene(shell, scene);
            _sceneSet = false;
            if (++_sceneStep >= scenes.Length)
            {
                _sceneStep = int.MinValue;
                _frame = 0;
                NextStep();
            }
        }

        private void SetScene(UI.UiShell shell, string scene)
        {
            shell.ClearSelection();
            shell.Menu.CancelAsk();
            shell.Register.Show(UI.RegisterTab.None);
            shell.RegisterTabs.ShowOpen();
            _cam.ViewSize = HouseViewSize;
            switch (scene)
            {
                case "topbar":
                    // Fastest speed, unpaused: when it falls behind, the label grows "(slowed to N%)".
                    shell.TimeControls.SetSpeed(4);   // 0-based: the "5" button
                    if (_harness != null) _harness.Paused = false;
                    break;
                case "inspector":
                    if (_harness != null) _harness.Paused = true;
                    if (!SelectHouse()) SelectSomeone(shell);
                    break;
                case "confirm":
                    shell.Menu.AskLoad();
                    break;
                case "work":
                    shell.RegisterTabs.Click(UI.RegisterTab.Work);
                    break;
                case "research":
                    shell.RegisterTabs.Click(UI.RegisterTab.Research);
                    if (!shell.StatusBar.GatesOpen) shell.StatusBar.ToggleGates();
                    break;
                case "zones":
                    if (shell.StatusBar.GatesOpen) shell.StatusBar.ToggleGates();
                    foreach (ZoneView z in MapViewSnapshot.CaptureLevers().Zones)
                    {
                        if (z.Cells.Count == 0) continue;
                        _cam.Pivot = new Vector3(z.AnyCell.x + 0.5f, 0f, z.AnyCell.z + 0.5f);
                        break;
                    }
                    break;
                case "letters":
                    shell.RegisterTabs.Click(UI.RegisterTab.Letters);
                    break;
                case "corpse":
                    KillSomeoneInBed();
                    shell.RefreshInspector();
                    break;
                case "era":
                    if (_harness != null) _harness.Paused = true;
                    FinishFrontierEra();
                    break;
                case "recenter":
                    _cam.Pivot = new Vector3(5f, 0f, 5f);
                    break;
                case "recentered":
                    // What Home, C and the button all call; no key can be pressed in a probe run.
                    _cam.Pivot = new Vector3(5f, 0f, 5f);
                    shell.Recenter();
                    break;
                case "save":
                    shell.Menu.AskSave();
                    break;
                case "baby":
                    SelectBaby(shell);
                    break;
                case "zonesbefore":
                    shell.BuildPanel.ShowSection(UI.BuildSection.Zones);
                    _placeBefore = shell.StatusBar.ShownPlace;
                    break;
                case "newgame":
                    shell.Menu.OpenSetup();
                    break;
                case "zonesafter":
                    // Start with the box as it opened: the fresh seed it offers, as a player pressing Start would.
                    shell.Menu.NewGame();
                    shell.BuildPanel.ShowSection(UI.BuildSection.Zones);
                    break;
                case "raid":
                    // A raid on the open settlement, then time runs so the raiders walk in from the edge.
                    SendRaid();
                    shell.TimeControls.SetSpeed(2);
                    if (_harness != null) _harness.Paused = false;
                    shell.RegisterTabs.Click(UI.RegisterTab.Letters);
                    break;
                case "raidjump":
                    if (_harness != null) _harness.Paused = true;
                    shell.RegisterTabs.Click(UI.RegisterTab.Letters);
                    JumpToRaid(shell);
                    shell.Register.Show(UI.RegisterTab.None); // the map and the inspector, not the card
                    break;
            }
        }

        // ---- -framecost-wiring: one capture per era-wiring item (edicts, era, houses, roofs, stuff, fire, gear) ----

        private static readonly string[] WiringScenes =
        {
            "topbar", "edicts", "erapanel", "house", "heritage", "stuff", "fire", "gear", "gearclose",
            "roof1", "roof2", "roof3", "roof4", "roof5", "roof6", "roof7", "roofs30", "roofcut", "roofselected",
            "notice", "letters", "work", "eracard", "eratop",
        };

        private Vector2Int _anchor = new Vector2Int(100, 100);   // a spot by the house, where the stuff and fire go
        private Vector3 _gearAt;
        private readonly StringBuilder _wiringNotes = new StringBuilder();

        private void SetWiringScene(UI.UiShell shell, string scene)
        {
            shell.ClearSelection();
            shell.Menu.CancelAsk();
            shell.Register.Show(UI.RegisterTab.None);
            shell.RegisterTabs.ShowOpen();
            if (shell.StatusBar.GatesOpen && scene != "erapanel") shell.StatusBar.ToggleGates();
            if (_harness != null && scene != "topbar") _harness.Paused = true;
            _cam.ViewSize = HouseViewSize;
            _wiringNotes.Clear();
            MapRenderer.ProbeRoofStyle = null;
            // The finished-research notice of the run's first days would cover the middle of every capture.
            if (scene != "notice") shell.Notice.gameObject.SetActive(false);
            switch (scene)
            {
                case "topbar":
                    // The longest the bar gets: two conditions up, the fastest speed falling behind.
                    StartConditions("Drought", "HeatWave");
                    shell.TimeControls.SetSpeed(4);
                    if (_harness != null) _harness.Paused = false;
                    break;
                case "edicts":
                    shell.Edicts.SetOpen(true);
                    shell.Edicts.ShowOtherEras(true);
                    break;
                case "erapanel":
                    if (!shell.StatusBar.GatesOpen) shell.StatusBar.ToggleGates();
                    break;
                case "house":
                    shell.Edicts.SetOpen(false);
                    if (SelectHouse())
                    {
                        Vector3Int c = UI.UiSelection.SelectedCell.Value;
                        _anchor = ClearPatchNear(c.x, c.z, 10, 6);
                        _wiringNotes.Append("clear patch at ").Append(_anchor);
                    }
                    break;
                case "heritage":
                    SelectHouse();
                    shell.RefreshInspector();
                    SimWorld.God.View.GodCommandResult r = shell.Inspector.ToggleHeritage();
                    _wiringNotes.Append("heritage: ").Append(r == null ? "no house" : r.Outcome + " '" + r.Reason + "'");
                    break;
                case "stuff":
                    SpawnStuffRow();
                    _cam.Pivot = new Vector3(_anchor.x + 5f, 0f, _anchor.y + 1f);
                    _cam.ViewSize = 7f;
                    break;
                case "fire":
                    SpawnFires();
                    _cam.Pivot = new Vector3(_anchor.x + 5f, 0f, _anchor.y + 1f);
                    _cam.ViewSize = 7f;
                    break;
                case "gear":
                    _gearAt = ArmSettlers();
                    _cam.Pivot = _gearAt;
                    _cam.ViewSize = 8f;
                    break;
                case "gearclose":
                    _cam.Pivot = _gearAt;
                    _cam.ViewSize = 6f;
                    break;
                case "roof1": case "roof2": case "roof3": case "roof4": case "roof5": case "roof6": case "roof7":
                    // Probe only: every house on the map in one rung's roof style, to see each style in place.
                    MapRenderer.ProbeRoofStyle = scene[4] - '0';
                    _renderer.RebuildRoofsNow();
                    SelectHouse();
                    shell.ClearSelection();
                    _cam.ViewSize = 14f;
                    _wiringNotes.Append("style ").Append(RoofBlocks.Styles[scene[4] - '0'].Dwelling);
                    break;
                case "roofs30":
                    MapRenderer.ProbeRoofStyle = RoofBlocks.StyleFor("House_Medieval");
                    _renderer.RebuildRoofsNow();
                    SelectHouse();
                    shell.ClearSelection();
                    _cam.ViewSize = 30f;
                    break;
                case "roofcut":
                    // The play zoom with nothing selected: the roofs cut away at and below MapRenderer.RoofHideViewSize.
                    _renderer.RebuildRoofsNow();
                    SelectHouse();
                    shell.ClearSelection();
                    _cam.ViewSize = 12f;
                    break;
                case "roofselected":
                    // Pulled back, the selected house's own roof is lifted and its neighbours' stay.
                    SelectHouse();
                    _cam.ViewSize = 20f;
                    break;
                case "notice":
                    // A register screen open as a project finishes: the notice goes to the foot of the left column.
                    shell.RegisterTabs.Click(UI.RegisterTab.Citizens);
                    foreach (var project in SimWorld.Defs.DefDatabase<SimWorld.Research.ResearchProjectDef>.AllDefs)
                    {
                        SimWorld.Research.ResearchFinishedLetter.Send(project, null);
                        _wiringNotes.Append("sent ").Append(project.defName);
                        break;
                    }
                    break;
                case "letters":
                    for (int i = 0; i < 6; i++)
                        SimWorld.Sim.Find.LetterStack.ReceiveLetter("Maddened beasts", "A beast has gone mad and attacks anyone near.", SimWorld.Letters.LetterDefOf.NegativeEvent);
                    shell.RegisterTabs.Click(UI.RegisterTab.Letters);
                    break;
                case "work":
                    shell.RegisterTabs.Click(UI.RegisterTab.Work);
                    break;
                case "eracard":
                    FinishFrontierEra();
                    break;
                case "eratop":
                    if (!shell.StatusBar.GatesOpen) shell.StatusBar.ToggleGates();
                    break;
            }
            if (!scene.StartsWith("roof", System.StringComparison.Ordinal)) _renderer.RebuildRoofsNow();
        }

        private void ReportWiringScene(UI.UiShell shell, string scene)
        {
            _report.AppendLine().Append("Scene ").Append(scene).AppendLine(":");
            if (_wiringNotes.Length > 0) _report.AppendLine("- " + _wiringNotes);
            switch (scene)
            {
                case "topbar":
                    _report.AppendLine("- place: " + shell.StatusBar.ShownPlace);
                    _report.AppendLine("- needs: " + shell.StatusBar.ShownNeeds);
                    _report.AppendLine("- era: " + shell.StatusBar.ShownEra);
                    _report.AppendLine("- date: " + shell.StatusBar.ShownDate);
                    _report.AppendLine("- time: " + shell.StatusBar.ShownTime);
                    _report.AppendLine("- tightness: " + shell.StatusBar.Tightness);
                    _report.AppendLine("- strip: " + string.Join(" | ", shell.Alerts.ShownChips));
                    break;
                case "edicts":
                    _report.AppendLine("- " + shell.Edicts.ShownTitle + " news " + shell.Edicts.ShownNews + " fold " + shell.Edicts.ShownFold);
                    foreach (SimWorld.God.View.EdictOption e in SimWorld.God.View.GodViewSnapshot.Capture().Edicts)
                        _report.AppendLine($"  - {e.DefName} {e.Availability}: reason '{shell.Edicts.ShownReason(e.DefName)}' time '{shell.Edicts.ShownTime(e.DefName)}' effects '{shell.Edicts.ShownEffects(e.DefName)?.Replace('\n', '|')}'");
                    break;
                case "erapanel":
                case "eratop":
                    _report.AppendLine("- bar: " + shell.StatusBar.ShownEra);
                    _report.AppendLine("- panel: " + shell.StatusBar.EraPanel.ShownTitle + " / " + shell.StatusBar.EraPanel.ShownProgress);
                    foreach (string c in shell.StatusBar.EraPanel.ShownConditions) _report.AppendLine("  - " + c);
                    _report.AppendLine("- opened: " + shell.StatusBar.EraPanel.ShownOpened?.Replace('\n', '|'));
                    _report.AppendLine("- renewal: " + shell.StatusBar.EraPanel.ShownRenewal?.Replace('\n', '|'));
                    _report.AppendLine("- rivals: " + shell.StatusBar.EraPanel.ShownRivals);
                    break;
                case "house":
                case "heritage":
                    _report.AppendLine("- title: " + shell.Inspector.ShownTitle + "; heritage control: " + shell.Inspector.ShownHeritage);
                    foreach (UI.InspectorLine line in shell.Inspector.ShownLines) _report.AppendLine("  - " + line.Text);
                    break;
                case "letters":
                    foreach (string row in shell.Register.Letters.ShownRows) _report.AppendLine("  - " + row);
                    break;
                case "notice":
                    _report.AppendLine("- notice: " + shell.Notice.ShownNotice);
                    break;
                case "eracard":
                    _report.AppendLine("- card: " + shell.EraBanner.ShownTitle + " / " + shell.EraBanner.ShownOpens?.Replace('\n', '|') + " / " + shell.EraBanner.ShownNext);
                    _report.AppendLine("- bar: " + shell.StatusBar.ShownEra);
                    break;
            }
        }

        // Probe only: the nearest corner (x, z - 2) of a w-by-h patch with nothing but plants on it, so the stuff
        // row and the fires stand in the open rather than through a house.
        private static Vector2Int ClearPatchNear(int cx, int cz, int w, int h)
        {
            SimWorld.Map.Map map = OpenMap();
            if (map == null) return new Vector2Int(cx, cz);
            for (int r = 4; r < 40; r++)
            {
                for (int dx = -r; dx <= r; dx++)
                {
                    for (int dz = -r; dz <= r; dz++)
                    {
                        if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dz)) != r) continue;
                        if (IsClear(map, cx + dx, cz + dz - 2, w, h)) return new Vector2Int(cx + dx, cz + dz);
                    }
                }
            }
            return new Vector2Int(cx, cz);
        }

        private static bool IsClear(SimWorld.Map.Map map, int x0, int z0, int w, int h)
        {
            for (int x = x0; x < x0 + w; x++)
            {
                for (int z = z0; z < z0 + h; z++)
                {
                    var c = new SimWorld.Map.IntVec3(x, 0, z);
                    if (!SimWorld.Map.GenGrid.InBounds(c, map)) return false;
                    foreach (SimWorld.Things.Thing t in map.thingGrid.ThingsListAt(c))
                    {
                        if (t.def.category != SimWorld.Defs.ThingCategory.Plant) return false;
                    }
                }
            }
            return true;
        }

        private static SimWorld.Map.Map OpenMap() => SimWorld.Sim.Find.God.Attention.FocusedSettlement?.InteriorMap;

        // Probe only: conditions started on the open map as the incidents would start them.
        private void StartConditions(params string[] defNames)
        {
            SimWorld.World.World world = SimWorld.Sim.Find.World;
            if (world == null) return;
            foreach (string d in defNames)
            {
                var def = SimWorld.Defs.DefDatabase<SimWorld.Conditions.GameConditionDef>.GetNamedSilentFail(d);
                if (def == null) { _wiringNotes.Append("no condition ").Append(d).Append("; "); continue; }
                world.gameConditionManager.RegisterCondition(SimWorld.Conditions.GameConditionMaker.MakeConditionForDays(def, 12.6f));
            }
        }

        // Probe only: a wall of each stuff and a door of three, in a row south of the house, to see them side by side.
        private void SpawnStuffRow()
        {
            SimWorld.Map.Map map = OpenMap();
            if (map == null) return;
            string[] stuffs = { "WoodLog", "BlocksGranite", "BlocksLimestone", "BlocksSandstone", "Steel", "Iron", "Bronze", "Copper", "Tin" };
            var wall = SimWorld.Defs.DefDatabase<SimWorld.Defs.ThingDef>.GetNamed("Wall");
            var door = SimWorld.Defs.DefDatabase<SimWorld.Defs.ThingDef>.GetNamed("Door");
            for (int i = 0; i < stuffs.Length; i++)
            {
                var stuff = SimWorld.Defs.DefDatabase<SimWorld.Defs.ThingDef>.GetNamedSilentFail(stuffs[i]);
                if (stuff == null) { _wiringNotes.Append("no stuff ").Append(stuffs[i]).Append("; "); continue; }
                Spawn(map, wall, stuff, _anchor.x + i, _anchor.y + 2);
                if (i == 0 || i == 1 || i == 4) Spawn(map, door, stuff, _anchor.x + i, _anchor.y);
            }
        }

        private void Spawn(SimWorld.Map.Map map, SimWorld.Defs.ThingDef def, SimWorld.Defs.ThingDef stuff, int x, int z)
        {
            try
            {
                SimWorld.Things.GenSpawn.Spawn(SimWorld.Things.ThingMaker.MakeThing(def, stuff), new SimWorld.Map.IntVec3(x, 0, z), map);
            }
            catch (System.Exception e)
            {
                _wiringNotes.Append($"{def.defName}/{stuff.defName} at ({x},{z}) refused: {e.Message}; ");
            }
        }

        // Probe only: four fires on bare cells beside the stuff row.
        private void SpawnFires()
        {
            SimWorld.Map.Map map = OpenMap();
            if (map == null) return;
            int lit = 0;
            var def = SimWorld.Defs.DefDatabase<SimWorld.Defs.ThingDef>.GetNamed("Fire");
            for (int i = 0; i < 4; i++)
            {
                // Spawned outright: TryStartFireIn refuses a cell with nothing to burn, and this is about the look.
                var fire = (SimWorld.Things.Fire)SimWorld.Things.ThingMaker.MakeThing(def);
                fire.fireSize = 0.4f + 0.3f * i;
                SimWorld.Things.GenSpawn.Spawn(fire, new SimWorld.Map.IntVec3(_anchor.x + 2 * i, 0, _anchor.y - 2), map);
                lit++;
            }
            _wiringNotes.Append(lit).Append(" fires lit");
        }

        // Probe only: settlers given each held weapon and each armour shell, so every gear model is on someone.
        private Vector3 ArmSettlers()
        {
            SimWorld.Map.Map map = OpenMap();
            if (map == null) return _cam.Pivot;
            string[] weapons = { "Gun_Musket", "Bow_Recurve", "MeleeWeapon_LongSword", "Crossbow", "Gun_BoltActionRifle", "MeleeWeapon_Spear", "Bow_Great", "MeleeWeapon_Knife" };
            string[] armour = { "Apparel_PlateArmor", "Apparel_ChainShirt", "Apparel_HideArmor", "Apparel_FlakVest" };
            int n = 0;
            Vector3 first = _cam.Pivot;
            var standing = new List<SimWorld.Pawns.Pawn>();
            foreach (SimWorld.Pawns.Pawn pawn in map.mapPawns.AllPawnsSpawned)
                if (!pawn.Dead && SimWorld.Pawns.PawnUtility.IsColonist(pawn)) standing.Add(pawn);
            // The settlers nearest the house, so one frame shows most of them (the probe cannot move a pawn).
            standing.Sort((a, b) => (Mathf.Abs(a.Position.x - _anchor.x) + Mathf.Abs(a.Position.z - _anchor.y))
                .CompareTo(Mathf.Abs(b.Position.x - _anchor.x) + Mathf.Abs(b.Position.z - _anchor.y)));
            foreach (SimWorld.Pawns.Pawn pawn in standing)
            {
                if (n >= weapons.Length) break;
                var weapon = SimWorld.Defs.DefDatabase<SimWorld.Defs.ThingDef>.GetNamedSilentFail(weapons[n]);
                var shell = SimWorld.Defs.DefDatabase<SimWorld.Defs.ThingDef>.GetNamedSilentFail(armour[n % armour.Length]);
                var helmet = SimWorld.Defs.DefDatabase<SimWorld.Defs.ThingDef>.GetNamedSilentFail("Apparel_SimpleHelmet");
                try
                {
                    foreach (SimWorld.Things.ThingWithComps held in new List<SimWorld.Things.ThingWithComps>(pawn.equipment.AllEquipmentListForReading))
                        pawn.equipment.RemoveEquipment(held);
                    if (weapon != null) pawn.equipment.AddEquipment((SimWorld.Things.ThingWithComps)SimWorld.Things.ThingMaker.MakeThing(weapon, weapon.MadeFromStuff ? SimWorld.Crafting.GenStuff.DefaultStuffFor(weapon) : null));
                    if (shell != null) pawn.apparel.Wear((SimWorld.Things.ThingWithComps)SimWorld.Things.ThingMaker.MakeThing(shell, shell.MadeFromStuff ? SimWorld.Crafting.GenStuff.DefaultStuffFor(shell) : null));
                    if (helmet != null && n % 2 == 0) pawn.apparel.Wear((SimWorld.Things.ThingWithComps)SimWorld.Things.ThingMaker.MakeThing(helmet, helmet.MadeFromStuff ? SimWorld.Crafting.GenStuff.DefaultStuffFor(helmet) : null));
                    _wiringNotes.Append(pawn.Label).Append(": ").Append(weapons[n]).Append(" + ").Append(armour[n % armour.Length]).Append("; ");
                }
                catch (System.Exception e)
                {
                    _wiringNotes.Append(pawn.Label).Append(" refused: ").Append(e.Message).Append("; ");
                }
                if (n == 0) first = new Vector3(pawn.Position.x + 0.5f, 0f, pawn.Position.z + 0.5f);
                n++;
            }
            return first;
        }

        private string _placeBefore;
        private string _babyLine = "no baby on the map";
        private string _raidLine = "no raid";
        private string _jumpLine = "no jump";

        private void SendRaid()
        {
            int? tile = SimWorld.God.View.GodViewSnapshot.Capture().FocusedSettlementTile;
            SimWorld.World.Settlement home = tile.HasValue ? SimWorld.God.AttentionManager.SettlementAt(tile.Value) : null;
            if (home == null)
            {
                _raidLine = "no open settlement";
                return;
            }
            var target = new SimWorld.Director.CivilizationTarget(SimWorld.Sim.Find.Storyteller);
            target.SetSettlements(new[] { home });
            target.Map = home.InteriorMap;
            bool fired = SimWorld.Defs.DefDatabase<SimWorld.Director.IncidentDef>.GetNamed("RaidEnemy").Worker
                .TryExecute(new SimWorld.Director.IncidentParms
                {
                    target = target,
                    points = 300f,
                    // A young game's own enemies may not raid yet; bring one, as the core's raid test does.
                    faction = new SimWorld.Factions.Faction(
                        SimWorld.Defs.DefDatabase<SimWorld.Factions.FactionDef>.GetNamed("RoughOutlanders"), "Rough", "F_Rough"),
                });
            _raidLine = fired ? "raid sent on " + home.name : "the raid was refused";
        }

        private void JumpToRaid(UI.UiShell shell)
        {
            SimWorld.God.View.LetterView raid = null;
            foreach (SimWorld.God.View.LetterView l in SimWorld.God.View.GodViewSnapshot.Capture().Letters)
            {
                if (l.LookTargetsNow.Count > 0) raid = l;
            }
            if (raid == null)
            {
                _jumpLine = "no letter with subjects on a map";
                return;
            }
            UI.JumpSpot? spot = UI.LettersPanel.JumpSpotFor(raid);
            var cells = new StringBuilder();
            foreach (SimWorld.God.View.LookTargetNow t in raid.LookTargetsNow) cells.Append(" (").Append(t.Cell.x).Append(',').Append(t.Cell.z).Append(')');
            bool jumped = shell.Register.Letters.ClickJump(raid.LetterID);
            string arrived = raid.Location != null && raid.Location.Cell.HasValue
                ? $"({raid.Location.Cell.Value.x},{raid.Location.Cell.Value.z})" : "none";
            _jumpLine = $"'{raid.Label}': arrived at {arrived}; now at{cells}; jump to ({spot?.X},{spot?.Z}) following={spot?.Following}; clicked={jumped}; selected={UI.UiSelection.SelectedCell}";
        }

        // A baby of the settlement, its cell selected so the inspector and its Orders panel show.
        private void SelectBaby(UI.UiShell shell)
        {
            foreach (SimWorld.Map.Map map in SimWorld.Sim.Find.CurrentGame.Maps)
            {
                foreach (SimWorld.Pawns.Pawn p in map.mapPawns.AllPawnsSpawned)
                {
                    if (p.Dead || !SimWorld.Pawns.PawnUtility.IsColonist(p)) continue;
                    if (p.ageTracker?.CurLifeStage?.developmentalStage != SimWorld.Pawns.DevelopmentalStage.Baby) continue;
                    _babyLine = $"{p.Label} at ({p.Position.x},{p.Position.z})";
                    _cam.Pivot = new Vector3(p.Position.x + 0.5f, 0f, p.Position.z + 0.5f);
                    UI.UiSelection.SelectedCell = new Vector3Int(p.Position.x, 0, p.Position.z);
                    shell.RefreshInspector();
                    return;
                }
            }
        }

        private void ReportScene(UI.UiShell shell, string scene)
        {
            _report.AppendLine().Append("Scene ").Append(scene).AppendLine(":");
            switch (scene)
            {
                case "topbar":
                    _report.AppendLine("- time: " + shell.StatusBar.ShownTime);
                    // What stands under the dark patch east of the river in these frames (screen fractions).
                    foreach (Vector2 f in new[] { new Vector2(0.62f, 0.45f), new Vector2(0.66f, 0.55f), new Vector2(0.6f, 0.4f) })
                        _report.AppendLine("- under " + f + ": " + WhatIsAt(Camera.main.ScreenPointToRay(new Vector3(f.x * Screen.width, f.y * Screen.height, 0f))));
                    break;
                case "inspector":
                    _report.AppendLine("- title: '" + shell.Inspector.ShownTitle + "'; body " + shell.Inspector.ShownBodyHeight + " of max " + shell.Inspector.MaxHeight);
                    break;
                case "confirm":
                    _report.AppendLine("- " + shell.Menu.ShownQuestion);
                    break;
                case "work":
                    _report.AppendLine("- pinned names: " + string.Join(", ", shell.Register.Work.ShownPinnedNames));
                    break;
                case "research":
                    foreach (string g in shell.StatusBar.ShownGates) _report.AppendLine("- gate: " + g);
                    foreach (string r in shell.Register.Research.ShownRows) _report.AppendLine("- panel: " + r);
                    break;
                case "letters":
                    foreach (string r in shell.Register.Letters.ShownRows) _report.AppendLine("- " + r);
                    break;
                case "corpse":
                    _report.AppendLine("- " + _killed);
                    _report.AppendLine("- in beds before:" + _inBeds);
                    foreach (UI.InspectorLine line in shell.Inspector.ShownLines) _report.AppendLine("  - " + line.Text);
                    break;
                case "era":
                    _report.AppendLine("- banner: " + shell.EraBanner.ShownTitle + " / " + shell.EraBanner.ShownNext);
                    break;
                case "recenter":
                    _report.AppendLine("- button: " + shell.ShownRecenter);
                    break;
                case "recentered":
                    _report.AppendLine("- pivot after Recenter: " + _cam.Pivot);
                    break;
                case "save":
                    _report.AppendLine("- " + shell.Menu.ShownQuestion);
                    break;
                case "baby":
                    _report.AppendLine("- " + _babyLine + "; orders shown: [" + string.Join(", ", shell.Inspector.Orders.ShownJobs)
                        + "]; status: " + shell.Inspector.Orders.ShownStatus);
                    break;
                case "zonesbefore":
                    _report.AppendLine("- " + _placeBefore + ": " + shell.BuildPanel.ShownMode);
                    break;
                case "newgame":
                    _report.AppendLine("- seed offered: " + shell.Menu.ShownSeed + " (running: " + _harness?.Seed + ")");
                    break;
                case "zonesafter":
                    _report.AppendLine("- " + shell.StatusBar.ShownPlace + ": " + shell.BuildPanel.ShownMode + "; harness: " + _harness?.Status);
                    break;
                case "raid":
                    _report.AppendLine("- " + _raidLine);
                    foreach (string r in shell.Register.Letters.ShownRows) _report.AppendLine("  - " + r);
                    break;
                case "raidjump":
                    _report.AppendLine("- " + _jumpLine);
                    _report.AppendLine("- inspector: " + shell.Inspector.ShownTitle);
                    _report.AppendLine("- notice: " + shell.Notice.ShownNotice);
                    break;
            }
        }

        // No house yet: the cell of the first pawn on the map, which has the most lines to show.
        private void SelectSomeone(UI.UiShell shell)
        {
            foreach (PawnView p in MapViewSnapshot.Capture().Pawns)
            {
                _cam.Pivot = new Vector3(p.Position.x + 0.5f, 0f, p.Position.z + 0.5f);
                UI.UiSelection.SelectedCell = new Vector3Int(p.Position.x, 0, p.Position.z);
                shell.RefreshInspector();
                return;
            }
        }

        private static string WhatIsAt(Ray ray)
        {
            if (!UI.CellInspector.TryCellAt(ray, out Vector2Int cell)) return "no cell";
            MapViewSnapshot snap = MapViewSnapshot.Capture();
            SimWorld.Map.View.TerrainLayer t = snap.Terrain;
            var sb = new StringBuilder($"cell ({cell.x},{cell.y}) terrain {t.Palette[t.Cells[cell.y * t.SizeX + cell.x]]}");
            foreach (ThingView th in snap.AllThings())
                if (th.Position.x == cell.x && th.Position.z == cell.y) sb.Append(", ").Append(th.DefName);
            int roof = snap.Roofs.Cells[cell.y * snap.Roofs.SizeX + cell.x];
            if (roof != SimWorld.Map.View.RoofLayer.Unroofed) sb.Append(", roof ").Append(snap.Roofs.Palette[roof].DefName);
            return sb.ToString();
        }

        // Probe only: a body in a bed, as the playtest's "Death" letter found one. Someone lying in a bed if anyone
        // is, else the first settler; the camera on the body.
        private void KillSomeoneInBed()
        {
            SimWorld.Pawns.Pawn pick = null;
            bool inBed = false;
            foreach (SimWorld.Map.Map map in SimWorld.Sim.Find.CurrentGame.Maps)
            {
                foreach (SimWorld.Pawns.Pawn p in map.mapPawns.AllPawnsSpawned)
                {
                    if (p.Dead) continue;
                    bool bed = SimWorld.AI.RestUtility.CurrentBed(p) != null;
                    if (bed) _inBeds.Append($" {p.Label} ({p.Position.x},{p.Position.z}){(p.Lying ? " lying" : "")};");
                    // In a bed, the one farthest back (highest z): the iso camera looks north, so a bed against
                    // the south wall is behind that wall from here.
                    bool better = pick == null || (bed && !inBed) || (bed && inBed && p.Position.z > pick.Position.z)
                        || (!inBed && !bed && SimWorld.Pawns.PawnUtility.IsColonist(p) && !SimWorld.Pawns.PawnUtility.IsColonist(pick));
                    if (!better) continue;
                    pick = p;
                    inBed = bed;
                }
            }
            if (pick == null) return;
            SimWorld.Map.IntVec3 at = pick.Position;
            _killed = $"killed {pick.Label} at ({at.x},{at.z}), {(inBed ? "in a bed" : "not in a bed")}";
            pick.health.Kill(null, null);
            _cam.Pivot = new Vector3(at.x + 0.5f, 0f, at.z + 0.5f);
            _cam.ViewSize = 6f;
            UI.UiSelection.SelectedCell = new Vector3Int(at.x, 0, at.z);
        }

        // Probe only: finishes the frontier era's gating projects (and what they stand on), so the era is reached
        // the way research would reach it and the banner shows on the next read.
        private static void FinishFrontierEra()
        {
            SimWorld.God.View.EraOutlook era = SimWorld.God.View.GodViewSnapshot.Capture().Era;
            if (era == null) return;
            var todo = new Stack<SimWorld.Research.ResearchProjectDef>();
            foreach (SimWorld.God.View.EraGateLine g in era.MissingGates)
                todo.Push(SimWorld.Defs.DefDatabase<SimWorld.Research.ResearchProjectDef>.GetNamed(g.DefName));
            while (todo.Count > 0)
            {
                SimWorld.Research.ResearchProjectDef r = todo.Pop();
                if (r.IsFinished) continue;
                if (r.prerequisites != null) foreach (var pre in r.prerequisites) todo.Push(pre);
                if (r.hiddenPrerequisites != null) foreach (var pre in r.hiddenPrerequisites) todo.Push(pre);
                SimWorld.Sim.Find.ResearchManager.FinishProject(r);
            }
        }

        private void NextStep()
        {
            _step++;
            if (_step < _viewSizes.Length) { Begin(); return; }
            if (_inspectHouse && _houseStep < 0)
            {
                _frame = 0;
                if (SelectHouse()) { _houseStep = 0; return; }
                _houseStep = 1;
            }
            if (_showCitizen && _citizenStep < 0)
            {
                _frame = 0;
                if (OpenCitizen()) { _citizenStep = 0; return; }
                _citizenStep = 1;
            }
            if (_playtest2 && _sceneStep == -1)
            {
                _frame = 0;
                _sceneStep = 0;
                _sceneSet = false;
                return;
            }
            if (_tabs.Length > 0 && _tabStep < 0)
            {
                _cam.ViewSize = _viewSizes[0];
                _tabStep = 0;
                _frame = 0;
                return;
            }
            Finish();
        }

        private void Finish()
        {
            _report.AppendLine();
            _report.AppendLine($"Paused at tick {_pausedAtTick}.");
            _report.AppendLine();
            _report.AppendLine();
            _report.AppendLine($"Snow from the seam at pause: {_snowAtPause}. Overlay: {_renderer.Snow.UploadCount} texture upload(s) for the whole run, " +
                               $"{(_renderer.Snow.Version == SyntheticSnowVersion ? "showing the synthetic field (-framecost-snow), re-handed every frame" : "showing the seam's snow")}" +
                               $"{(_blizzard ? "; -framecost-blizzard held SnowHard and a cold climate while warming" : "")}.");
            _report.AppendLine();
            _report.AppendLine("Doors and beds (any stage) and built roofs, to choose a pivot: " + _placed);
            File.WriteAllText(Path.Combine(_outDir, $"{_label}_frame_cost.md"), _report.ToString());
            enabled = false;
            // -framecost-hold: stay open, so the window can be closed from outside as a player would.
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-framecost-hold") < 0) Application.Quit();
        }

        private static string SnowSummary(SnowLayer snow)
        {
            int dusted = 0, deep = 0;
            float max = 0f;
            for (int i = 0; i < snow.Depths.Count; i++)
            {
                float d = snow.Depths[i];
                if (d >= SnowOverlay.VisibleFromDepth) dusted++;
                if (d >= 0.5f) deep++;
                if (d > max) max = d;
            }
            return $"version {snow.Version}, {dusted} of {snow.Depths.Count} cells at depth >= {SnowOverlay.VisibleFromDepth}, {deep} at >= 0.5, max {max:0.00}";
        }

        // A test bench, not a lever: the seam has no weather command, so this reaches the open map the way
        // SimHarness bootstraps a game. A climate is settable by design ("so a host or a test can hand a map a
        // climate"); the weather is forced through the same TransitionTo the core's decider uses, again whenever the
        // decider moves on.
        private static void HoldBlizzard()
        {
            SimWorld.Map.Map map = SimWorld.Sim.Find.God.Attention.FocusedSettlement?.InteriorMap;
            if (map == null) return;
            SimWorld.Weather.WeatherManager weather = map.weatherManager;
            SimWorld.Weather.MapClimate climate = weather.Climate;
            if (climate == null) map.outdoorTemperature = BlizzardMeanTemperature;
            else if (climate.averageTemperature > BlizzardMeanTemperature)
                weather.Climate = new SimWorld.Weather.MapClimate
                {
                    biome = climate.biome,
                    averageTemperature = BlizzardMeanTemperature,
                    rainfall = climate.rainfall,
                    latitude = climate.latitude,
                    longitude = climate.longitude,
                };
            if (weather.CurWeather?.defName != "SnowHard")
                weather.TransitionTo(SimWorld.Defs.DefDatabase.Global.GetNamed<SimWorld.Weather.WeatherDef>("SnowHard"));
        }

        // Bare 30 cells west of the pivot, depth 1 by 30 cells east, the edge wavering a few cells along z. None on
        // water, as the core's SnowGrid keeps it off terrain that does not hold snow.
        private static float[] SnowField(SimWorld.Map.View.TerrainLayer terrain, Vector3 pivot)
        {
            int sizeX = terrain.SizeX, sizeZ = terrain.SizeZ;
            var depths = new float[sizeX * sizeZ];
            for (int z = 0; z < sizeZ; z++)
                for (int x = 0; x < sizeX; x++)
                    depths[z * sizeX + x] = MapRenderer.IsWaterTerrain(terrain.Palette[terrain.Cells[z * sizeX + x]]) ? 0f : Mathf.Clamp01((x - pivot.x + 30f) / 60f + 0.08f * Mathf.Sin(z * 0.21f) + 0.05f * Mathf.Sin((x + z) * 0.13f));
            return depths;
        }

        private void Begin()
        {
            _cam.Pivot = _pivot;
            _cam.ViewSize = _viewSizes[_step];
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
            _setPass.Dispose();
            _tris.Dispose();
            if (_target != null) _target.Release();
            if (_uiTarget != null) _uiTarget.Release();
        }
    }
}
