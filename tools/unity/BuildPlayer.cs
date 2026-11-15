// Builds the standalone Windows Release player the fidelity lane measures frame cost in
// (Assets/Scripts/FrameCostProbe.cs, launched with -framecost <outDir>). Run in the fidelity Editor:
//   unity command --project-path H:\dev\simWorld.Host.Fidelity --timeout 1800 run_script
//     --file tools/unity/BuildPlayer.cs --entry BuildPlayer.Run --args '["H:/dev/_builds/fidelity/<name>"]'
// Release, never Development: a Development player opens a player connection (it listens on the
// network and Windows raises a firewall prompt), and nothing in a fidelity build may listen or raise a
// dialog. So no profiler connection, autoconnect or script debugging either. Output goes outside every repository. Frame timing stats are switched on for the build only (GPU time
// needs them) and the setting is put back afterwards, so ProjectSettings is left as it was.
using UnityEditor;
using UnityEditor.Build.Reporting;

public static class BuildPlayer
{
    public static string Run(string outDir)
    {
        bool timing = PlayerSettings.enableFrameTimingStats;
        PlayerSettings.enableFrameTimingStats = true;
        try
        {
            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { "Assets/Scenes/GodView.unity" },
                locationPathName = outDir + "/simWorld.exe",
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None,
            });
            return $"{report.summary.result} in {report.summary.totalTime}, {report.summary.totalErrors} errors, {report.summary.totalSize / (1024 * 1024)} MB";
        }
        finally
        {
            PlayerSettings.enableFrameTimingStats = timing;
            AssetDatabase.SaveAssets();
        }
    }
}
