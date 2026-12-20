// Every piece that changes look with the ages, drawn by the real renderer in each of the eight ages, in a live
// Editor in play mode:
//   unity command run_script --file tools/unity/StageAges.cs --entry StageAges.Run --args '["<outDir>","<label>"]'
// Runs the sim to tick 600 and pauses it, finds open dry ground, and spawns through the core (ThingMaker +
// GenSpawn, as StageStores does) one of every building that has an age look (any ThingDef with art for
// <defName>_<Era>, walls and doors aside, which wear the age they were built in), in rows, and in front of them a
// small fence fold in wood, granite and steel, so the ends, corners, tees and each material's look all show.
// Then, for each age in turn, it sets the civilization's age, lets the renderer redraw, and captures the pieces
// and the folds with every canvas off and day and night held at the hour-14 light:
//   <outDir>/<label>_ages_<NN>_<Era>_pieces.png and <label>_ages_<NN>_<Era>_fences.png
// and writes what was spawned and anything the core refused to <label>_ages.txt. The town's own age, the light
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

public static class StageAges
{
    private const int WarmTick = 600;
    private const int RowWidth = 26;
    private const int PatchW = RowWidth + 2, PatchH = 26;
    private const int FenceDepth = 5;
    private const float FenceViewSize = 7f;
    private const int RedrawTimeoutFrames = 900;
    private static readonly string[] FenceStuffs = { "WoodLog", "BlocksGranite", "Steel" };

    private static string _outDir, _label;
    private static IsoCamera _cam;
    private static SimHarness _harness;
    private static UiShell _shell;
    private static MapRenderer _renderer;
    private static FieldInfo _eraField, _drawnEraField;
    private static object _research, _savedEra;
    private static Vector3 _piecesCentre, _fencesCentre;
    private static float _piecesViewSize;
    private static Canvas[] _canvases;
    private static int _age, _shot, _frame, _captured = -1;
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
        if (_eraField == null || _drawnEraField == null)
            return "a field this pass reads has been renamed: ResearchManager.currentEra or MapRenderer._drawnEra";
        _outDir = outDir;
        _label = label;
        Directory.CreateDirectory(outDir);
        Notes.Clear();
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
        if (_captured >= 0)
        {
            // A few rendered frames for the capture to land before the camera moves.
            if (Time.frameCount - _captured < 5) return;
            _captured = -1;
            _shot++;
            if (_shot < 2) { Frame(); return; }
            _shot = 0;
            _age++;
            if (_age < EraLooks.Ladder.Length) { SetAge(EraLooks.Ladder[_age]); return; }
            Finish();
            WriteNotes();
            return;
        }
        if (Time.frameCount - _frame < 20) return;
        string what = _shot == 0 ? "pieces" : "fences";
        ScreenCapture.CaptureScreenshot(Path.Combine(_outDir, $"{_label}_ages_{_age:00}_{EraLooks.Ladder[_age]}_{what}.png"));
        _captured = Time.frameCount;
    }

    private static void SetAge(string eraDefName)
    {
        EraDef era = DefDatabase<EraDef>.GetNamedSilentFail(eraDefName);
        if (era == null) Notes.AppendLine($"no EraDef {eraDefName}");
        _eraField.SetValue(_research, era);
        _shell.Refresh();
        _frame = Time.frameCount;
        _waitingRedraw = true;
    }

    private static void Frame()
    {
        bool pieces = _shot == 0;
        _cam.Pivot = pieces ? _piecesCentre : _fencesCentre;
        _cam.ViewSize = pieces ? _piecesViewSize : FenceViewSize;
        _frame = Time.frameCount;
    }

    private static void Finish()
    {
        EditorApplication.update -= Tick;
        ShaderUtil.allowAsyncCompilation = true;
        HostOptions.DayNight = _dayNight;
        if (_research != null && _eraField != null)
        {
            _eraField.SetValue(_research, _savedEra);
            if (_shell != null) _shell.Refresh();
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
            if (def.defName == "Fence") continue;   // drawn in its own folds below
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
        _fencesCentre = new Vector3(fx + FenceStuffs.Length * 3f - 1f, 0f, fz + 1.5f);

        int cx = x0 + 1, cz = z0 + FenceDepth + 1, rowDepth = 0, maxZ = cz;
        foreach (ThingDef def in AgedPieces())
        {
            int w = Mathf.Max(1, def.size.x), d = Mathf.Max(1, def.size.z);
            if (cx + w > x0 + 1 + RowWidth) { cx = x0 + 1; cz += rowDepth + 1; rowDepth = 0; }
            if (cz + d > z0 + PatchH - 1) { Notes.AppendLine($"{def.defName}: no room left on the patch"); continue; }
            ThingDef stuff = def.MadeFromStuff ? SimWorld.Crafting.GenStuff.DefaultStuffFor(def) : null;
            Spawn(map, def, stuff, cx + (w - 1) / 2, cz + (d - 1) / 2);
            cx += w + 1;
            rowDepth = Mathf.Max(rowDepth, d);
            maxZ = Mathf.Max(maxZ, cz + d);
        }
        float depth = maxZ - (z0 + FenceDepth + 1);
        _piecesCentre = new Vector3(x0 + 1 + RowWidth * 0.5f, 0f, z0 + FenceDepth + 1 + depth * 0.5f);
        _piecesViewSize = Mathf.Clamp(Mathf.Max(RowWidth, depth) * 0.55f, 8f, 20f);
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
                if ((ring && !gap) || spur) Spawn(map, fence, stuff, x0 + x, z0 + z);
            }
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

    private static void Spawn(SimWorld.Map.Map map, ThingDef def, ThingDef stuff, int x, int z)
    {
        try
        {
            SimWorld.Things.GenSpawn.Spawn(SimWorld.Things.ThingMaker.MakeThing(def, stuff), new SimWorld.Map.IntVec3(x, 0, z), map);
            Notes.AppendLine($"{def.defName}/{stuff?.defName} at ({x},{z})");
        }
        catch (System.Exception e)
        {
            Notes.AppendLine($"{def.defName}/{stuff?.defName} at ({x},{z}) refused: {e.Message}");
        }
    }
}
