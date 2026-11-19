using System;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace SimWorldHost.EditorTools
{
    /// <summary>
    /// Builds the Release player the verify mode runs in (<see cref="Verify.VerifyRunner"/>, launched with
    /// <c>-batchmode -nographics -verify &lt;outDir&gt;</c>), from a batchmode Editor with no live bridge:
    /// <code>Unity.exe -batchmode -nographics -quit -projectPath H:\dev\simWorld.Host
    ///   -executeMethod SimWorldHost.EditorTools.VerifyBuild.Run -verifyBuildOut H:\dev\_builds\verify\&lt;name&gt;</code>
    /// The same build as <c>tools/unity/BuildPlayer.cs</c> (which needs a live Editor for <c>run_script</c>):
    /// the GodView scene, StandaloneWindows64, the project's own scripting backend, <see cref="BuildOptions.None"/>.
    /// Release, never Development: a Development player opens a player connection and listens on the network.
    /// Exits the Editor with 0 on success, 1 otherwise.
    /// </summary>
    public static class VerifyBuild
    {
        public static void Run()
        {
            string[] args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-verifyBuildOut");
            if (i < 0 || i + 1 >= args.Length)
            {
                Debug.LogError("[VerifyBuild] -verifyBuildOut <dir> is required.");
                EditorApplication.Exit(1);
                return;
            }

            string outDir = args[i + 1];
            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { "Assets/Scenes/GodView.unity" },
                locationPathName = outDir + "/simWorld.exe",
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None,
            });
            BuildSummary s = report.summary;
            Debug.Log($"[VerifyBuild] {s.result} in {s.totalTime}, {s.totalErrors} errors, {s.totalSize / (1024 * 1024)} MB, " +
                      $"backend {PlayerSettings.GetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Standalone)} -> {outDir}");
            EditorApplication.Exit(s.result == BuildResult.Succeeded ? 0 : 1);
        }
    }
}
