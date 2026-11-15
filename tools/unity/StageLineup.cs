// Staged close-up for the fidelity lane's model comparisons, run in a live Editor in play mode with
//   unity command run_script --file tools/unity/StageLineup.cs --entry StageLineup.Run --args '["<outDir>","<label>"]'
// The sim at tick ~600 has no finished StorageHut and only a few settlers on screen, so a per-class
// comparison needs the models placed by hand. This runs the sim to tick 600 and pauses it, finds the
// open dry ground nearest the pivot (100,0,100) with no trees or buildings on it, and puts a row of
// Resources/Models prefabs there (StorageHut, Human_a..d, Plant_TreePoplar_a..d at full size), each
// with the material its import gave it. Then, with every canvas off, it captures the row at ViewSize
// 6 and 12 into <outDir>/<label>_lineup_vs<N>.png. Visual only: the objects are GameObjects, not
// the renderer's instanced batches, so no frame cost is taken here (that is FrameCostProbe's job).
// Not compiled into the project: run_script compiles it in memory.
using System.Collections.Generic;
using System.IO;
using SimWorld.Map.View;
using SimWorldHost;
using UnityEditor;
using UnityEngine;

public static class StageLineup
{
    private static readonly float[] ViewSizes = { 6f, 12f };
    private const int WarmTick = 600;
    private const int RowW = 14, RowH = 8;

    private static string _outDir, _label;
    private static IsoCamera _cam;
    private static SimHarness _harness;
    private static Vector3 _centre;
    private static readonly List<GameObject> Placed = new List<GameObject>();
    private static Canvas[] _canvases;
    private static int _step, _frame, _shotFrame;
    private static bool _warm;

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
        _harness.Paused = false;
        _warm = false;
        // A material new to this Editor otherwise draws as the cyan placeholder until its variant compiles.
        ShaderUtil.allowAsyncCompilation = false;
        _step = 0;
        _frame = 0;
        EditorApplication.update -= Tick;
        EditorApplication.update += Tick;
        return "started";
    }

    private static void Tick()
    {
        if (!Application.isPlaying) { EditorApplication.update -= Tick; return; }
        if (!_warm)
        {
            if (++_frame % 15 != 0) return;
            MapViewSnapshot snap = MapViewSnapshot.Capture();
            if (snap.TicksGame < WarmTick) return;
            _harness.Paused = true;
            _warm = true;
            Place(snap);
            _canvases = Object.FindObjectsByType<Canvas>(FindObjectsInactive.Exclude);
            foreach (Canvas c in _canvases) c.enabled = false;
            Frame();
            return;
        }
        // Count rendered frames, not Editor updates: an unfocused Editor updates more often than it renders,
        // and a capture is written at the end of the next rendered frame, so the view must hold until then.
        if (_shotFrame < 0)
        {
            if (Time.frameCount - _frame < 20) return;
            ScreenCapture.CaptureScreenshot(Path.Combine(_outDir, $"{_label}_lineup_vs{(int)ViewSizes[_step]}.png"));
            _shotFrame = Time.frameCount;
            return;
        }
        if (Time.frameCount - _shotFrame < 5) return;
        _step++;
        if (_step < ViewSizes.Length) { Frame(); return; }
        EditorApplication.update -= Tick;
        ShaderUtil.allowAsyncCompilation = true;
        foreach (Canvas c in _canvases) c.enabled = true;
        var note = new System.Text.StringBuilder($"row centre {_centre}, {Placed.Count} models\n");
        foreach (GameObject g in Placed)
            foreach (Renderer r in g.GetComponentsInChildren<Renderer>())
                note.AppendLine($"{g.name}/{r.name}: {r.sharedMaterial?.name} {r.bounds.center} size {r.bounds.size}");
        File.WriteAllText(Path.Combine(_outDir, $"{_label}_lineup.txt"), note.ToString());
    }

    private static void Frame()
    {
        _cam.Pivot = _centre;
        _cam.ViewSize = ViewSizes[_step];
        _frame = Time.frameCount;
        _shotFrame = -1;
    }

    // Open ground: the RowW x RowH rectangle nearest the pivot with no tree, building or water in it.
    private static void Place(MapViewSnapshot snap)
    {
        int sx = snap.SizeX, sz = snap.SizeZ;
        var blocked = new bool[sx * sz];
        foreach (MapViewChunk chunk in snap.Chunks)
            foreach (ThingView t in chunk.Things)
            {
                bool tall = t.DefName.StartsWith("Plant_Tree", System.StringComparison.Ordinal)
                            || t.Category == SimWorld.Defs.ThingCategory.Building;
                if (!tall) continue;
                for (int x = 0; x < t.OccupiedSize.x; x++)
                    for (int z = 0; z < t.OccupiedSize.z; z++)
                    {
                        int cx = t.OccupiedMin.x + x, cz = t.OccupiedMin.z + z;
                        if (cx >= 0 && cz >= 0 && cx < sx && cz < sz) blocked[cz * sx + cx] = true;
                    }
            }
        for (int i = 0; i < sx * sz; i++)
        {
            string def = snap.Terrain.Palette[snap.Terrain.Cells[i]];
            if (MapRenderer.TerrainClass(def) == 0 || snap.Roofs.Cells[i] != RoofLayer.Unroofed && snap.Roofs.Palette[snap.Roofs.Cells[i]].IsNatural)
                blocked[i] = true;
        }

        int bestX = 100, bestZ = 100;
        float best = float.MaxValue;
        for (int z0 = 0; z0 + RowH <= sz; z0++)
            for (int x0 = 0; x0 + RowW <= sx; x0++)
            {
                float d = new Vector2(x0 + RowW * 0.5f - 100f, z0 + RowH * 0.5f - 100f).sqrMagnitude;
                if (d >= best) continue;
                bool open = true;
                for (int z = z0; z < z0 + RowH && open; z++)
                    for (int x = x0; x < x0 + RowW && open; x++)
                        open = !blocked[z * sx + x];
                if (!open) continue;
                best = d;
                bestX = x0;
                bestZ = z0;
            }

        foreach (GameObject g in Placed) if (g != null) Object.Destroy(g);
        Placed.Clear();
        _centre = new Vector3(bestX + RowW * 0.5f, 0f, bestZ + RowH * 0.5f);
        // Back row trees, middle the hut, front row settlers; the camera looks from the south-west.
        Put("StorageHut", _centre + new Vector3(0f, 0f, 0f));
        for (int i = 0; i < 4; i++)
        {
            string v = ((char)('a' + i)).ToString();
            Put($"Plant_TreePoplar_{v}", _centre + new Vector3(-2.25f + 1.5f * i, 0f, 2f));
            Put($"Human_{v}", _centre + new Vector3(-3f + 1.2f * i, 0f, -2.5f));
        }
    }

    private static void Put(string model, Vector3 at)
    {
        var prefab = Resources.Load<GameObject>("Models/" + model);
        if (prefab == null) { Debug.LogWarning($"[StageLineup] no Resources/Models/{model}"); return; }
        Placed.Add(Object.Instantiate(prefab, at, prefab.transform.rotation));  // a root mesh carries the FBX axis turn
    }
}
