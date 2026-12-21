// Every piece that changes look with the ages, drawn by the real renderer in each of the eight ages, in a live
// Editor in play mode:
//   unity command run_script --file tools/unity/StageAges.cs --entry StageAges.Run --args '["<outDir>","<label>"]'
// Runs the sim to tick 600 and pauses it, finds open dry ground, and spawns through the core (ThingMaker +
// GenSpawn, as StageStores does) one of every building that has an age look (any ThingDef with art for
// <defName>_<Era>, walls and doors aside, which wear the age they were built in, and the things that join their
// neighbours as runs, which are laid as runs instead), in rows. In front of them go a small fence fold in wood,
// granite and steel, so the ends, corners, tees and each material's look all show, and a small network of irrigation
// channel and one of power conduit (a run with a crossing, a tee, a corner and ends), as FenceLinks joins them.
// Then, for each age in turn, it sets the civilization's age, lets the renderer redraw, and captures the pieces,
// the folds and the runs with every canvas off and day and night held at the hour-14 light:
//   <outDir>/<label>_ages_<NN>_<Era>_pieces.png, _fences.png and _runs.png
// Each shot is the camera's own render, made in the player loop and written as a PNG, so it does not depend on the
// Editor redrawing its Game view (a background Editor does not). It writes what was spawned and anything the core
// refused to <label>_ages.txt. The town's own age, the light
// setting and the canvases are put back at the end. Visual only: this is a screenshot pass, not a lever.
// Not compiled into the project: run_script compiles it in memory.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using SimWorld.Defs;
using SimWorld.Map.View;
using SimWorld.Research;
using SimWorldHost;
using SimWorldHost.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.LowLevel;
using UnityEngine.PlayerLoop;

public static class StageAges
{
    private const int WarmTick = 600;
    private const int RowWidth = 26;
    private const int PatchW = RowWidth + 2, PatchH = 30;
    // The fence folds take the front three rows and the runs the five behind them; the pieces start behind those.
    private const int FrontDepth = 11;
    private const int RedrawTimeoutFrames = 900;
    private static readonly string[] FenceStuffs = { "WoodLog", "BlocksGranite", "Steel" };

    private static string _outDir, _label;
    private static IsoCamera _cam;
    private static SimHarness _harness;
    private static UiShell _shell;
    private static MapRenderer _renderer;
    private static FieldInfo _eraField, _drawnEraField, _seenField;
    private static Vector3 _shotPivot;
    private static float _shotViewSize;
    private static object _research, _savedEra;
    // Footprints of what was spawned, in cells (x, z, width, depth), for framing each shot on what is there.
    private static readonly List<RectInt> PieceCells = new List<RectInt>(), FenceCells = new List<RectInt>(), RunCells = new List<RectInt>();
    private static readonly string[] Shots = { "pieces", "fences", "runs" };

    /// <summary>The run each joining thing is laid in: a line with a crossing, a tee, a corner and ends, seven cells
    /// by five, the same network the model previews show.</summary>
    private static readonly Vector2Int[] Network =
    {
        new Vector2Int(0, 2), new Vector2Int(1, 2), new Vector2Int(2, 2), new Vector2Int(3, 2), new Vector2Int(4, 2), new Vector2Int(5, 2), new Vector2Int(6, 2),
        new Vector2Int(3, 1), new Vector2Int(3, 3), new Vector2Int(5, 3), new Vector2Int(5, 4), new Vector2Int(6, 1), new Vector2Int(6, 0),
    };
    private const float PieceHeight = 2.5f, FenceHeight = 1.2f, RunHeight = 0.4f, FrameMargin = 1.2f;
    private static Canvas[] _canvases;
    private static int _age, _shot, _frame, _captured = -1;
    private const int CaptureQueued = -2;
    private static string _pendingShot;
    private static bool _warm, _dayNight, _waitingRedraw;
    private static readonly StringBuilder Notes = new StringBuilder();

    public static string Run(string outDir, string label)
    {
        if (!Application.isPlaying) return "not in play mode";
        _renderer = Object.FindAnyObjectByType<MapRenderer>();
        _cam = Object.FindAnyObjectByType<IsoCamera>();
        _harness = Object.FindAnyObjectByType<SimHarness>();
        _shell = Object.FindAnyObjectByType<UiShell>();
        if (_renderer == null || !_renderer.HasScene || _cam == null || _harness == null || _shell == null)
            return "no scene yet";
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        _eraField = typeof(ResearchManager).GetField("currentEra", Private);
        _drawnEraField = typeof(MapRenderer).GetField("_drawnEra", Private);
        _seenField = typeof(UiShell).GetField("_eraOrderSeen", Private);
        if (_eraField == null || _drawnEraField == null || _seenField == null)
            return "a field this pass reads has been renamed: ResearchManager.currentEra, MapRenderer._drawnEra or UiShell._eraOrderSeen";
        _outDir = outDir;
        _label = label;
        Directory.CreateDirectory(outDir);
        Notes.Clear();
        PieceCells.Clear();
        FenceCells.Clear();
        RunCells.Clear();
        _dayNight = HostOptions.DayNight;
        HostOptions.DayNight = false;
        _harness.Paused = false;
        _warm = false;
        ShaderUtil.allowAsyncCompilation = false;
        _age = 0;
        _shot = 0;
        _frame = 0;
        _captured = -1;
        _waitingRedraw = false;
        _pendingShot = null;
        HookCapture();
        EditorApplication.update -= Tick;
        EditorApplication.update += Tick;
        return "started";
    }

    private static void Tick()
    {
        if (!Application.isPlaying) { Finish(); return; }
        if (!_warm)
        {
            if (++_frame % 15 != 0) return;
            MapViewSnapshot snap = MapViewSnapshot.Capture();
            if (snap.TicksGame < WarmTick) return;
            _harness.Paused = true;
            _warm = true;
            _research = SimWorld.Sim.Find.ResearchManager;
            _savedEra = _eraField.GetValue(_research);
            Notes.AppendLine($"town age before the pass: {((EraDef)_savedEra)?.defName ?? "(not yet read)"}");
            if (!Place(snap)) { Finish(); WriteNotes(); return; }
            UiSelection.SelectedCell = null;
            _canvases = Object.FindObjectsByType<Canvas>(FindObjectsInactive.Exclude);
            foreach (Canvas c in _canvases) c.enabled = false;
            SetAge(EraLooks.Ladder[_age]);
            return;
        }
        if (_waitingRedraw)
        {
            string drawn = (string)_drawnEraField.GetValue(_renderer);
            int pending = _renderer.PendingChunkCount;
            bool done = drawn == EraLooks.Ladder[_age] && pending == 0;
            if (!done && Time.frameCount - _frame < RedrawTimeoutFrames) return;
            if (!done) Notes.AppendLine($"{EraLooks.Ladder[_age]}: redraw not seen after {RedrawTimeoutFrames} frames (drawn {drawn}, {pending} chunks waiting); captured anyway");
            _waitingRedraw = false;
            Frame();
            return;
        }
        if (_captured == CaptureQueued) return;
        if (_captured >= 0)
        {
            // A few rendered frames for the capture to land before the camera moves.
            if (Time.frameCount - _captured < 5) return;
            _captured = -1;
            _shot++;
            if (_shot < Shots.Length) { Frame(); return; }
            _shot = 0;
            _age++;
            if (_age < EraLooks.Ladder.Length) { SetAge(EraLooks.Ladder[_age]); return; }
            Finish();
            WriteNotes();
            return;
        }
        if (Time.frameCount - _frame < 20) return;
        string what = Shots[_shot];
        // Taken from the camera's own render in the player loop (Capture), not copied from the Game view, which an
        // Editor in the background does not redraw: the copy showed an older frame than the one framed here.
        _pendingShot = Path.Combine(_outDir, $"{_label}_ages_{_age:00}_{EraLooks.Ladder[_age]}_{what}.png");
        _captured = CaptureQueued;
    }

    /// <summary>
    /// Runs once a frame in the player loop, at the start of PostLateUpdate: after every Update has queued its draws
    /// (MapRenderer draws with Graphics.RenderMeshInstanced in its Update, which holds for every camera rendered this
    /// frame) and after LateUpdate has placed the camera. A queued shot is rendered here into a texture the size of
    /// the camera's view and written as a PNG, as FrameCostProbe does in a batchmode player.
    /// </summary>
    private static void Capture()
    {
        if (_pendingShot == null || !Application.isPlaying) return;
        string path = _pendingShot;
        _pendingShot = null;
        Camera camera = _cam != null ? _cam.GetComponent<Camera>() : null;
        if (camera == null) { Notes.AppendLine($"no camera for {Path.GetFileName(path)}"); _captured = Time.frameCount; return; }
        // The frame again, right before the render: nothing that moved the camera since Frame() reaches the shot.
        _cam.Pivot = _shotPivot;
        _cam.ViewSize = _shotViewSize;
        NoteWhereTheShotLands(Path.GetFileNameWithoutExtension(path));
        int w = camera.pixelWidth > 0 ? camera.pixelWidth : 1280, h = camera.pixelHeight > 0 ? camera.pixelHeight : 720;
        var target = new RenderTexture(w, h, 24);
        var readback = new Texture2D(w, h, TextureFormat.RGB24, false);
        RenderTexture before = camera.targetTexture;
        try
        {
            camera.targetTexture = target;
            camera.Render();
            RenderTexture.active = target;
            readback.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            readback.Apply(false);
            File.WriteAllBytes(path, readback.EncodeToPNG());
        }
        finally
        {
            RenderTexture.active = null;
            camera.targetTexture = before;
            Object.DestroyImmediate(target);
            Object.DestroyImmediate(readback);
        }
        _captured = Time.frameCount;
    }

    private static void HookCapture()
    {
        UnhookCapture();
        PlayerLoopSystem loop = PlayerLoop.GetCurrentPlayerLoop();
        for (int i = 0; i < loop.subSystemList.Length; i++)
        {
            if (loop.subSystemList[i].type != typeof(PostLateUpdate)) continue;
            var systems = new List<PlayerLoopSystem>(loop.subSystemList[i].subSystemList ?? new PlayerLoopSystem[0]);
            systems.Insert(0, new PlayerLoopSystem { type = typeof(StageAges), updateDelegate = Capture });
            loop.subSystemList[i].subSystemList = systems.ToArray();
        }
        PlayerLoop.SetPlayerLoop(loop);
    }

    private static void UnhookCapture()
    {
        PlayerLoopSystem loop = PlayerLoop.GetCurrentPlayerLoop();
        bool changed = false;
        for (int i = 0; i < loop.subSystemList.Length; i++)
        {
            PlayerLoopSystem[] systems = loop.subSystemList[i].subSystemList;
            if (systems == null || !systems.Any(x => x.type == typeof(StageAges))) continue;
            loop.subSystemList[i].subSystemList = systems.Where(x => x.type != typeof(StageAges)).ToArray();
            changed = true;
        }
        if (changed) PlayerLoop.SetPlayerLoop(loop);
    }

    /// <summary>Where the middle of what this shot frames lands on screen as it is taken (0.5, 0.5 is the centre), and
    /// where the camera's pivot is: if the two disagree with the frame asked for, something moved the camera.</summary>
    private static void NoteWhereTheShotLands(string what)
    {
        Camera camera = _cam.GetComponent<Camera>();
        if (camera == null) return;
        List<RectInt> cells = ShotCells(out _);
        if (cells.Count == 0) return;
        float x = 0f, z = 0f;
        foreach (RectInt r in cells) { x += r.x + r.width * 0.5f; z += r.y + r.height * 0.5f; }
        x /= cells.Count;
        z /= cells.Count;
        Vector3 at = new Vector3(x, _renderer.RestAt(Mathf.FloorToInt(x), Mathf.FloorToInt(z)), z);
        Vector3 v = camera.WorldToViewportPoint(at);
        Notes.AppendLine($"{what} shot: their middle {at} lands at viewport ({v.x:0.00}, {v.y:0.00}); pivot {_cam.Pivot}, view size {_cam.ViewSize:0.0}, screen {Screen.width}x{Screen.height}, camera aspect {camera.aspect:0.00}");
    }

    private static void SetAge(string eraDefName)
    {
        EraDef era = DefDatabase<EraDef>.GetNamedSilentFail(eraDefName);
        if (era == null) Notes.AppendLine($"no EraDef {eraDefName}");
        _eraField.SetValue(_research, era);
        QuietRefresh();
        _frame = Time.frameCount;
        _waitingRedraw = true;
    }

    /// <summary>
    /// Refreshes the god view for the age just set without the era-reached ceremony, which would ease the camera
    /// back to the settlement while the shots are framed: a staged age is not one the town reached. The shell
    /// celebrates only an era later than one it has already seen, so it is told it has seen none, and any ceremony
    /// still running is ended at once (that puts the camera at the settlement; Frame and Capture set it again).
    /// </summary>
    private static void QuietRefresh()
    {
        _seenField.SetValue(_shell, -1);
        if (_shell.Ceremony != null && _shell.Ceremony.Running) _shell.Ceremony.Finish();
        _shell.Refresh();
        if (_shell.Ceremony != null && _shell.Ceremony.Running)
        {
            _shell.Ceremony.Finish();
            Notes.AppendLine("an era ceremony started during the pass and was ended");
        }
    }

    private static void Frame()
    {
        FrameOn(ShotCells(out float height), height, out Vector3 pivot, out float viewSize);
        _shotPivot = pivot;
        _shotViewSize = viewSize;
        _cam.Pivot = pivot;
        _cam.ViewSize = viewSize;
        _frame = Time.frameCount;
        Notes.AppendLine($"{EraLooks.Ladder[_age]} {Shots[_shot]} frame: pivot asked {pivot}, held {_cam.Pivot}; view size asked {viewSize:0.0}, held {_cam.ViewSize:0.0}");
    }

    private static List<RectInt> ShotCells(out float height)
    {
        switch (_shot)
        {
            case 0: height = PieceHeight; return PieceCells;
            case 1: height = FenceHeight; return FenceCells;
            default: height = RunHeight; return RunCells;
        }
    }

    /// <summary>
    /// The pivot and view size that put <paramref name="cells"/> in the middle of the screen with a margin,
    /// measured where they are drawn: each footprint's corners at the ground they rest on and at
    /// <paramref name="height"/> above it, put into the camera's own frame, so a raised patch or a long row on
    /// the diagonal still lands in the centre. The pivot is taken back down to the ground plane along the view,
    /// which leaves the picture the same under an orthographic camera.
    /// </summary>
    private static void FrameOn(List<RectInt> cells, float height, out Vector3 pivot, out float viewSize)
    {
        Quaternion rotation = Quaternion.Euler(IsoCamera.Pitch, IsoCamera.Yaw, 0f);
        Quaternion toCamera = Quaternion.Inverse(rotation);
        float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
        foreach (RectInt r in cells)
            for (int i = 0; i < 8; i++)
            {
                int cx = r.x + ((i & 1) == 0 ? 0 : r.width), cz = r.y + ((i & 2) == 0 ? 0 : r.height);
                float ground = _renderer.RestAt(Mathf.Clamp(cx, r.x, r.x + r.width - 1), Mathf.Clamp(cz, r.y, r.y + r.height - 1));
                Vector3 c = toCamera * new Vector3(cx, ground + ((i & 4) == 0 ? 0f : height), cz);
                minX = Mathf.Min(minX, c.x); maxX = Mathf.Max(maxX, c.x);
                minY = Mathf.Min(minY, c.y); maxY = Mathf.Max(maxY, c.y);
            }
        if (cells.Count == 0) { pivot = _cam.Pivot; viewSize = _cam.ViewSize; return; }
        Vector3 forward = rotation * Vector3.forward;
        pivot = rotation * new Vector3((minX + maxX) * 0.5f, (minY + maxY) * 0.5f, 0f);
        pivot -= forward * (pivot.y / forward.y);
        pivot.y = 0f;
        Camera camera = _cam.GetComponent<Camera>();
        float aspect = camera != null && camera.aspect > 0f ? camera.aspect : 16f / 9f;
        viewSize = Mathf.Max((maxY - minY) * 0.5f, (maxX - minX) * 0.5f / aspect) * FrameMargin;
    }

    private static void Finish()
    {
        EditorApplication.update -= Tick;
        UnhookCapture();
        _pendingShot = null;
        ShaderUtil.allowAsyncCompilation = true;
        HostOptions.DayNight = _dayNight;
        if (_research != null && _eraField != null)
        {
            _eraField.SetValue(_research, _savedEra);
            if (_shell != null && _seenField != null) QuietRefresh();
        }
        if (_canvases != null) foreach (Canvas c in _canvases) if (c != null) c.enabled = true;
    }

    private static void WriteNotes() => File.WriteAllText(Path.Combine(_outDir, $"{_label}_ages.txt"), Notes.ToString());

    /// <summary>Every building with art for at least one age look, by defName, in defName order.</summary>
    private static List<ThingDef> AgedPieces()
    {
        var pieces = new List<ThingDef>();
        foreach (ThingDef def in DefDatabase<ThingDef>.AllDefs.OrderBy(d => d.defName, System.StringComparer.Ordinal))
        {
            if (def.category != ThingCategory.Building || WallLooks.Handles(def.defName)) continue;
            if (FenceLinks.Links(def.defName) || def.defName == "IrrigationChannel" || def.defName == "PowerConduit") continue;   // laid as folds and runs below
            if (EraLooks.Ladder.Any(e => VisualRegistry.Has(def.defName + "_" + e))) pieces.Add(def);
        }
        return pieces;
    }

    private static bool Place(MapViewSnapshot snap)
    {
        SimWorld.Map.Map map = SimWorld.Sim.Find.God.Attention.FocusedSettlement?.InteriorMap;
        if (map == null) { Notes.AppendLine("no focused settlement map"); return false; }
        int x0 = -1, z0 = -1;
        float best = float.MaxValue;
        for (int z = 2; z + PatchH < snap.SizeZ - 2; z++)
            for (int x = 2; x + PatchW < snap.SizeX - 2; x++)
            {
                float d = Mathf.Abs(x + PatchW * 0.5f - snap.SizeX * 0.5f) + Mathf.Abs(z + PatchH * 0.5f - snap.SizeZ * 0.5f);
                if (d < best && Open(snap, map, x, z)) { best = d; x0 = x; z0 = z; }
            }
        if (x0 < 0) { Notes.AppendLine($"no open {PatchW}x{PatchH} patch on this map"); return false; }
        Notes.AppendLine($"patch ({x0},{z0}) {PatchW}x{PatchH}");

        // Clear every plant off the patch, trees included, so nothing stands in the models' way.
        for (int x = x0; x < x0 + PatchW; x++)
            for (int z = z0; z < z0 + PatchH; z++)
                foreach (SimWorld.Things.Thing t in map.thingGrid.ThingsListAt(new SimWorld.Map.IntVec3(x, 0, z)).ToArray())
                    if (t.def.category == ThingCategory.Plant) t.Destroy();

        // The fence folds along the front (low z, nearest the camera), the pieces in rows behind them.
        int fx = x0 + 1, fz = z0 + 1;
        for (int i = 0; i < FenceStuffs.Length; i++) Fold(map, FenceStuffs[i], fx + i * 6, fz);
        LayRun(map, "IrrigationChannel", x0 + 1, z0 + 5);
        LayRun(map, "PowerConduit", x0 + 10, z0 + 5);

        int cx = x0 + 1, cz = z0 + FrontDepth + 1, rowDepth = 0;
        foreach (ThingDef def in AgedPieces())
        {
            int w = Mathf.Max(1, def.size.x), d = Mathf.Max(1, def.size.z);
            if (cx + w > x0 + 1 + RowWidth) { cx = x0 + 1; cz += rowDepth + 1; rowDepth = 0; }
            if (cz + d > z0 + PatchH - 1) { Notes.AppendLine($"{def.defName}: no room left on the patch"); continue; }
            ThingDef stuff = def.MadeFromStuff ? SimWorld.Crafting.GenStuff.DefaultStuffFor(def) : null;
            if (Spawn(map, def, stuff, cx + (w - 1) / 2, cz + (d - 1) / 2)) PieceCells.Add(new RectInt(cx, cz, w, d));
            cx += w + 1;
            rowDepth = Mathf.Max(rowDepth, d);
        }
        return true;
    }

    /// <summary>A 4x3 ring with one gap in its front and a spur inside, in one stuff: the gap gives two ends, the
    /// ring its corners and straights, the spur a tee where it meets the back.</summary>
    private static void Fold(SimWorld.Map.Map map, string stuffName, int x0, int z0)
    {
        ThingDef fence = DefDatabase<ThingDef>.GetNamedSilentFail("Fence");
        ThingDef stuff = DefDatabase<ThingDef>.GetNamedSilentFail(stuffName);
        if (fence == null || stuff == null) { Notes.AppendLine($"no def Fence/{stuffName}"); return; }
        for (int x = 0; x < 4; x++)
            for (int z = 0; z < 3; z++)
            {
                bool ring = x == 0 || x == 3 || z == 0 || z == 2;
                bool gap = x == 2 && z == 0;
                bool spur = x == 1 && z == 1;
                if (((ring && !gap) || spur) && Spawn(map, fence, stuff, x0 + x, z0 + z)) FenceCells.Add(new RectInt(x0 + x, z0 + z, 1, 1));
            }
    }

    /// <summary>One <see cref="Network"/> of <paramref name="defName"/> with its corner at (x0, z0).</summary>
    // Not named Run: run_script refuses an entry point with two overloads.
    private static void LayRun(SimWorld.Map.Map map, string defName, int x0, int z0)
    {
        ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(defName);
        if (def == null) { Notes.AppendLine($"no def {defName}"); return; }
        ThingDef stuff = def.MadeFromStuff ? SimWorld.Crafting.GenStuff.DefaultStuffFor(def) : null;
        foreach (Vector2Int c in Network)
            if (Spawn(map, def, stuff, x0 + c.x, z0 + c.y)) RunCells.Add(new RectInt(x0 + c.x, z0 + c.y, 1, 1));
    }

    private static bool Open(MapViewSnapshot snap, SimWorld.Map.Map map, int x0, int z0)
    {
        for (int x = x0; x < x0 + PatchW; x++)
            for (int z = z0; z < z0 + PatchH; z++)
            {
                int i = z * snap.SizeX + x;
                if (MapRenderer.TerrainClass(snap.Terrain.Palette[snap.Terrain.Cells[i]]) == 0) return false;
                if (snap.Roofs.Cells[i] != RoofLayer.Unroofed) return false;
                foreach (SimWorld.Things.Thing t in map.thingGrid.ThingsListAt(new SimWorld.Map.IntVec3(x, 0, z)))
                    if (t.def.category != ThingCategory.Plant) return false;
            }
        return true;
    }

    private static bool Spawn(SimWorld.Map.Map map, ThingDef def, ThingDef stuff, int x, int z)
    {
        try
        {
            SimWorld.Things.GenSpawn.Spawn(SimWorld.Things.ThingMaker.MakeThing(def, stuff), new SimWorld.Map.IntVec3(x, 0, z), map);
            Notes.AppendLine($"{def.defName}/{stuff?.defName} at ({x},{z})");
            return true;
        }
        catch (System.Exception e)
        {
            Notes.AppendLine($"{def.defName}/{stuff?.defName} at ({x},{z}) refused: {e.Message}");
            return false;
        }
    }
}
