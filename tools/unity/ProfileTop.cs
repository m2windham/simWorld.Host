// Where the main thread's frame goes at a given speed, from the Editor's own profiler, in play mode:
//   unity command run_script --file tools/unity/ProfileTop.cs --entry ProfileTop.Run --args '[4, 300]'
//   then read: unity command eval 'return System.AppDomain.CurrentDomain.GetData("ProfileTop");'
// Unpauses at speed index `speed`, records `frames` frames with the profiler (not deep), pauses, and sums the
// main thread's samples by name over those frames: the mean total ms per frame of every sample at depth 1-8
// whose mean is at least 0.2 ms, deepest first under their parents. Script methods show as
// "<Class>.<Method>() [Invoke]". Editor numbers, contended: relative only.
using System.Collections.Generic;
using System.Linq;
using System.Text;
using SimWorldHost;
using SimWorldHost.UI;
using UnityEditor;
using UnityEditor.Profiling;
using UnityEditorInternal;
using UnityEngine;

public static class ProfileTop
{
    private static int _frames, _left, _first;
    private static SimHarness _harness;

    public static string Run(int speed, int frames)
    {
        _harness = Object.FindAnyObjectByType<SimHarness>();
        var shell = Object.FindAnyObjectByType<UiShell>();
        if (_harness == null || shell == null) return "no harness";
        shell.TimeControls.SetSpeed(speed);
        _harness.Paused = false;
        _frames = frames;
        _left = frames + 60;
        ProfilerDriver.ClearAllFrames();
        ProfilerDriver.profileEditor = false;
        ProfilerDriver.enabled = true;
        _first = -1;
        System.AppDomain.CurrentDomain.SetData("ProfileTop", "running");
        EditorApplication.update -= Tick;
        EditorApplication.update += Tick;
        return "started";
    }

    private static void Tick()
    {
        if (_first < 0 && ProfilerDriver.lastFrameIndex >= 0 && _left <= _frames) _first = ProfilerDriver.lastFrameIndex + 1;
        if (--_left > 0 && (_first < 0 || ProfilerDriver.lastFrameIndex < _first + _frames)) return;
        EditorApplication.update -= Tick;
        ProfilerDriver.enabled = false;
        _harness.Paused = true;
        int last = ProfilerDriver.lastFrameIndex;
        int first = Mathf.Max(ProfilerDriver.firstFrameIndex, last - _frames + 1);
        var totals = new Dictionary<string, double>();
        int n = 0;
        double frameMs = 0;
        for (int f = first; f <= last; f++)
        {
            using (HierarchyFrameDataView view = ProfilerDriver.GetHierarchyFrameDataView(f, 0,
                HierarchyFrameDataView.ViewModes.MergeSamplesWithTheSameName, HierarchyFrameDataView.columnTotalTime, false))
            {
                if (!view.valid) continue;
                n++;
                frameMs += view.frameTimeMs;
                Walk(view, view.GetRootItemID(), 0, "", totals);
            }
        }
        var sb = new StringBuilder();
        sb.Append($"{n} frames, mean frame {frameMs / Mathf.Max(1, n):0.00} ms; mean ms per frame by sample:\n");
        foreach (var kv in totals.Where(kv => kv.Value / n >= 0.2).OrderBy(kv => kv.Key))
        {
            sb.Append($"{kv.Value / n,7:0.00}  {kv.Key}\n");
        }
        System.AppDomain.CurrentDomain.SetData("ProfileTop", sb.ToString());
    }

    private static void Walk(HierarchyFrameDataView view, int id, int depth, string path, Dictionary<string, double> totals)
    {
        if (depth > 7) return;
        var children = new List<int>();
        view.GetItemChildren(id, children);
        foreach (int c in children)
        {
            string name = view.GetItemName(c);
            string key = path.Length == 0 ? name : path + " / " + name;
            totals.TryGetValue(key, out double t);
            totals[key] = t + view.GetItemColumnDataAsDouble(c, HierarchyFrameDataView.columnTotalTime);
            Walk(view, c, depth + 1, key, totals);
        }
    }
}
