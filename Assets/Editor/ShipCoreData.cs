using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace SimWorldHost.EditorTools
{
    /// <summary>
    /// After every player build, copies the core's <c>Data</c> folder (the content XML) into the built game's
    /// <c>StreamingAssets/SimWorldData</c>, where <see cref="CoreContentBootstrap"/> looks first in a player. Until
    /// this existed a built game found its content only on the machine that built it, through the sibling core
    /// repository or <c>SIMWORLD_DATA</c>; on anyone else's PC it started with nothing.
    ///
    /// <para/>The copy goes straight into the build's own folder, not into <c>Assets/StreamingAssets</c>, so the
    /// project never carries a second, stale copy of the core's content and nothing in <c>Assets</c> changes on a
    /// build. Every build path gets it (File > Build, <see cref="VerifyBuild"/>, <c>tools/unity/BuildPlayer.cs</c>),
    /// because Unity calls this for each of them.
    ///
    /// <para/>No content, no build: a source folder without <c>Core/Defs</c> fails the build rather than ship a game
    /// that cannot start.
    /// </summary>
    public sealed class ShipCoreData : IPostprocessBuildWithReport
    {
        public int callbackOrder => 0;

        public void OnPostprocessBuild(BuildReport report)
        {
            if (report.summary.result == BuildResult.Failed || report.summary.result == BuildResult.Cancelled) return;
            string streaming = StreamingAssetsOfBuild(report.summary.platform, report.summary.outputPath);
            if (streaming == null)
            {
                Debug.LogWarning($"[ShipCoreData] No known StreamingAssets folder for {report.summary.platform}: core content not copied.");
                return;
            }

            string source = SourceDataDirectory();
            if (!CoreContentBootstrap.HasCoreDefs(source))
                throw new BuildFailedException($"[ShipCoreData] Core content not found at '{source}'. The build would start with nothing.");

            string target = Path.Combine(streaming, CoreContentBootstrap.ShippedFolder);
            int files = CopyData(source, target);
            Debug.Log($"[ShipCoreData] Copied {files} core content files from '{source}' to '{target}'.");
        }

        /// <summary>The core's data folder the Editor itself loads: <c>SIMWORLD_DATA</c> when set, else the sibling
        /// repository's (the order <see cref="CoreContentBootstrap.ResolveDataDirectory"/> uses in the Editor).</summary>
        public static string SourceDataDirectory() =>
            CoreContentBootstrap.ResolveDataDirectory(
                Environment.GetEnvironmentVariable(SimWorld.Content.CoreContent.DataEnvironmentVariable),
                isEditor: true, streamingAssetsPath: null, dataPath: Application.dataPath)
            ?? SimWorld.Content.CoreContent.DataDirectory;

        /// <summary>
        /// A built player's <c>StreamingAssets</c> folder, from the path the build wrote (<paramref name="outputPath"/>):
        /// <c>&lt;name&gt;_Data/StreamingAssets</c> beside the executable on Windows and Linux, and inside the bundle on
        /// macOS. Null for a target this does not know.
        /// </summary>
        public static string StreamingAssetsOfBuild(BuildTarget target, string outputPath)
        {
            if (string.IsNullOrEmpty(outputPath)) return null;
            switch (target)
            {
                case BuildTarget.StandaloneWindows:
                case BuildTarget.StandaloneWindows64:
                case BuildTarget.StandaloneLinux64:
                    string folder = Path.GetDirectoryName(Path.GetFullPath(outputPath)) ?? "";
                    return Path.Combine(folder, Path.GetFileNameWithoutExtension(outputPath) + "_Data", "StreamingAssets");
                case BuildTarget.StandaloneOSX:
                    return Path.Combine(Path.GetFullPath(outputPath), "Contents", "Resources", "Data", "StreamingAssets");
                default:
                    return null;
            }
        }

        /// <summary>
        /// Replaces <paramref name="target"/> with a copy of <paramref name="source"/>'s files, sub-folders kept,
        /// Unity's <c>.meta</c> files left out. Returns how many files were copied.
        /// </summary>
        public static int CopyData(string source, string target)
        {
            if (Directory.Exists(target)) Directory.Delete(target, recursive: true);
            int copied = 0;
            string root = Path.GetFullPath(source);
            foreach (string file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
            {
                if (file.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)) continue;
                string relative = file.Substring(root.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                string to = Path.Combine(target, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(to));
                File.Copy(file, to, overwrite: true);
                copied++;
            }
            return copied;
        }
    }
}
