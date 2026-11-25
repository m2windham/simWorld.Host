// How fast speed 5 really runs, and where each frame goes, in a live Editor in play mode:
//   unity command run_script --file tools/unity/SpeedProbe.cs --entry SpeedProbe.Run --args '[4, 900]'
//   then read the result: unity command eval 'return System.AppDomain.CurrentDomain.GetData("SpeedProbe");'
// Unpauses the harness at speed index speed (0-based, TimeControls.SpeedMultipliers), lets 120 frames pass,
// then samples the given number of frames from a PostLateUpdate player-loop system: the frame's real time, the ticks the
// harness ran in it and their milliseconds (SimHarness.LastFrameTicks / LastFrameTickMs). Everything else in the
// frame is the host's own work and the Editor's (rendering, UI rebuilds, map deltas). Pauses again at the end.
// Editor numbers, contended: for comparisons within one session only.
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.LowLevel;
using SimWorldHost;
using SimWorldHost.UI;

public static class SpeedProbe
{
    public static string Run(int speed, int frames)
    {
        const int settle = 120;

        var harness = Object.FindAnyObjectByType<SimHarness>();
        var shell = Object.FindAnyObjectByType<UiShell>();
        if (harness == null || shell == null) return "no harness";
        shell.TimeControls.SetSpeed(speed);
        harness.Paused = false;

        var dts = new List<float>();
        var ticks = new List<int>();
        var tickMs = new List<float>();
        int frame = 0;
        int startTick = SimWorld.Map.View.MapViewSnapshot.Capture().TicksGame;
        float t0 = 0f;
        PlayerLoopSystem root = PlayerLoop.GetCurrentPlayerLoop();
        PlayerLoopSystem.UpdateFunction sample = null;
        sample = () =>
        {
            frame++;
            if (frame == settle) t0 = Time.realtimeSinceStartup;
            if (frame <= settle) return;
            dts.Add(Time.unscaledDeltaTime * 1000f);
            ticks.Add(harness.LastFrameTicks);
            tickMs.Add(harness.LastFrameTickMs);
            if (dts.Count < frames) return;
            float wall = Time.realtimeSinceStartup - t0;
            harness.Paused = true;
            PlayerLoopSystem loop = PlayerLoop.GetCurrentPlayerLoop();
            for (int i = 0; i < loop.subSystemList.Length; i++)
            {
                if (loop.subSystemList[i].type != typeof(UnityEngine.PlayerLoop.PostLateUpdate)) continue;
                loop.subSystemList[i].subSystemList = loop.subSystemList[i].subSystemList.Where(s => s.updateDelegate != sample).ToArray();
            }
            PlayerLoop.SetPlayerLoop(loop);
            float Med(List<float> xs) { var o = xs.OrderBy(x => x).ToList(); return o[o.Count / 2]; }
            float P90(List<float> xs) { var o = xs.OrderBy(x => x).ToList(); return o[(int)(o.Count * 0.9f)]; }
            var host = dts.Select((d, i) => d - tickMs[i]).ToList();
            int sum = ticks.Sum();
            string r = $"speed {speed + 1}: target {harness.TicksPerSecond:0} ticks/s, ran {sum} ticks in {wall:0.00} s = {sum / wall:0} ticks/s ({sum / wall / harness.TicksPerSecond * 100f:0}%); "
                + $"frame ms median {Med(dts):0.0} (p90 {P90(dts):0.0}); ticks/frame median {Med(ticks.Select(x => (float)x).ToList()):0}; "
                + $"tick ms/frame median {Med(tickMs):0.0} (p90 {P90(tickMs):0.0}); rest of frame (host+Editor) median {Med(host):0.0} (p90 {P90(host):0.0}); "
                + $"tick share {tickMs.Sum() / dts.Sum() * 100f:0}%; ms per tick {tickMs.Sum() / System.Math.Max(1, sum):0.000}";
            System.AppDomain.CurrentDomain.SetData("SpeedProbe", r);
        };
        var probe = new PlayerLoopSystem { type = typeof(SimHarness), updateDelegate = sample };
        for (int i = 0; i < root.subSystemList.Length; i++)
        {
            if (root.subSystemList[i].type != typeof(UnityEngine.PlayerLoop.PostLateUpdate)) continue;
            var list = root.subSystemList[i].subSystemList.ToList();
            list.Add(probe);
            root.subSystemList[i].subSystemList = list.ToArray();
        }
        PlayerLoop.SetPlayerLoop(root);
        System.AppDomain.CurrentDomain.SetData("SpeedProbe", "running from tick " + startTick);
        return "started";
    }
}
