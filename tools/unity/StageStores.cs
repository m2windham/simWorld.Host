// The storage ladder and the stuff walls side by side, drawn by the real renderer, in a live Editor in play mode:
//   unity command run_script --file tools/unity/StageStores.cs --entry StageStores.Run --args '["<outDir>","<label>"]'
// Runs the sim to tick 600 and pauses it, finds open dry ground near the pivot (100,0,100), and spawns through the
// core (ThingMaker + GenSpawn, as FrameCostProbe's stuff row does) a row of the eight stores (StorageHut, then the
// seven forms of Buildings_StorageForms.xml) and, in front of them, a run of Wall in each stuff (wood, the three
// stone blocks, steel, iron, bronze, copper, tin), with a Door of the same stuff two cells in front of each.
// Day and night is held off for the run (the hour-14 light, full sun) and put back after.
// With every canvas off it captures ViewSize 6, 12 and 30 into
// <outDir>/<label>_stores_vs<N>.png and writes what was spawned to <label>_stores.txt. Visual only.
// Not compiled into the project: run_script compiles it in memory.
using System.IO;
using System.Linq;
using System.Text;
using SimWorld.Defs;
using SimWorld.Map.View;
using SimWorldHost;
using SimWorldHost.UI;
using UnityEditor;
using UnityEngine;

public static class StageStores
{
    private static readonly float[] ViewSizes = { 6f, 12f, 30f };
    private static readonly string[] Stores =
        { "StorageHut", "Granary", "Storehouse", "Horreum", "TitheBarn", "Warehouse", "DistributionCentre", "AutomatedDepot" };
    private static readonly string[] Stuffs =
        { "WoodLog", "BlocksGranite", "BlocksLimestone", "BlocksSandstone", "Steel", "Iron", "Bronze", "Copper", "Tin" };
    private const int WarmTick = 600;
    private const int PatchW = 16, PatchH = 6;

    private static string _outDir, _label;
    private static IsoCamera _cam;
    private static SimHarness _harness;
    private static Vector3 _centre;
    private static Canvas[] _canvases;
    private static int _step, _frame, _shotFrame;
    private static bool _warm, _dayNight;
    private static readonly StringBuilder Notes = new StringBuilder();

    public static string Run(string outDir, string label)
    {
        if (!Application.isPlaying) return "not in play mode";
        var renderer = Object.FindAnyObjectByType<MapRenderer>();
        _cam = Object.FindAnyObjectByType<IsoCamera>();
        _harness = Object.FindAnyObjectByType<SimHarness>();
        if (renderer == null || !renderer.HasScene || _cam == null || _harness == null) return "no scene yet";
        _outDir = outDir;
        _label = label;
        Directory.CreateDirectory(outDir);
        Notes.Clear();
        _dayNight = HostOptions.DayNight;
        HostOptions.DayNight = false;
        _harness.Paused = false;
        _warm = false;
        ShaderUtil.allowAsyncCompilation = false;
        _step = 0;
        _frame = 0;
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
            Place(snap);
            UiSelection.SelectedCell = null;
            _canvases = Object.FindObjectsByType<Canvas>(FindObjectsInactive.Exclude);
            foreach (Canvas c in _canvases) c.enabled = false;
            Frame();
            return;
        }
        // Rendered frames, not Editor updates: the spawn reaches the renderer through the next delta.
        if (_shotFrame < 0)
        {
            if (Time.frameCount - _frame < 30) return;
            ScreenCapture.CaptureScreenshot(Path.Combine(_outDir, $"{_label}_stores_vs{(int)ViewSizes[_step]}.png"));
            _shotFrame = Time.frameCount;
            return;
        }
        if (Time.frameCount - _shotFrame < 5) return;
        _step++;
        if (_step < ViewSizes.Length) { Frame(); return; }
        Finish();
        File.WriteAllText(Path.Combine(_outDir, $"{_label}_stores.txt"), Notes.ToString());
    }

    private static void Finish()
    {
        EditorApplication.update -= Tick;
        ShaderUtil.allowAsyncCompilation = true;
        HostOptions.DayNight = _dayNight;
        if (_canvases != null) foreach (Canvas c in _canvases) if (c != null) c.enabled = true;
    }

    private static void Frame()
    {
        _cam.Pivot = _centre;
        _cam.ViewSize = ViewSizes[_step];
        _frame = Time.frameCount;
        _shotFrame = -1;
    }

    private static void Place(MapViewSnapshot snap)
    {
        SimWorld.Map.Map map = SimWorld.Sim.Find.God.Attention.FocusedSettlement?.InteriorMap;
        int x0 = 100, z0 = 100;
        float best = float.MaxValue;
        for (int z = 2; z + PatchH < snap.SizeZ - 2; z++)
            for (int x = 2; x + PatchW < snap.SizeX - 2; x++)
            {
                float d = new Vector2(x + PatchW * 0.5f - 100f, z + PatchH * 0.5f - 100f).sqrMagnitude;
                if (d < best && Open(snap, map, x, z)) { best = d; x0 = x; z0 = z; }
            }
        _centre = new Vector3(x0 + PatchW * 0.5f, 0f, z0 + PatchH * 0.5f);
        Notes.AppendLine($"patch ({x0},{z0}) {PatchW}x{PatchH}, centre {_centre}");

        // Clear the grass off the patch so nothing stands in the models' way.
        for (int x = x0; x < x0 + PatchW; x++)
            for (int z = z0; z < z0 + PatchH; z++)
                foreach (SimWorld.Things.Thing t in map.thingGrid.ThingsListAt(new SimWorld.Map.IntVec3(x, 0, z)).ToArray())
                    if (t.def.category == ThingCategory.Plant) t.Destroy();

        for (int i = 0; i < Stores.Length; i++)
        {
            ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(Stores[i]);
            if (def == null) { Notes.AppendLine($"no def {Stores[i]}"); continue; }
            ThingDef stuff = def.MadeFromStuff ? SimWorld.Crafting.GenStuff.DefaultStuffFor(def) : null;
            Spawn(map, def, stuff, x0 + 1 + 2 * i, z0 + 4);
        }
        ThingDef wall = DefDatabase<ThingDef>.GetNamed("Wall");
        ThingDef door = DefDatabase<ThingDef>.GetNamed("Door");
        for (int i = 0; i < Stuffs.Length; i++)
        {
            ThingDef stuff = DefDatabase<ThingDef>.GetNamedSilentFail(Stuffs[i]);
            if (stuff == null) { Notes.AppendLine($"no stuff {Stuffs[i]}"); continue; }
            Spawn(map, wall, stuff, x0 + 3 + i, z0 + 2);
            Spawn(map, door, stuff, x0 + 3 + i, z0);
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
                    if (t.def.category != ThingCategory.Plant || t.def.defName.Contains("Tree")) return false;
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
