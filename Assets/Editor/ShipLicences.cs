using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace SimWorldHost.EditorTools
{
    /// <summary>
    /// After every Windows or Linux player build, puts the licence of each font the game ships beside the executable in a
    /// <c>Licences</c> folder (<c>Marcellus.txt</c>, <c>SourceSans3.txt</c>, <c>BarlowCondensed.txt</c>). The fonts are
    /// under the SIL Open Font License 1.1, which asks that the licence go with every copy of the font; the Credits page
    /// says where to find them.
    /// </summary>
    public sealed class ShipLicences : IPostprocessBuildWithReport
    {
        public const string FolderName = "Licences";

        public int callbackOrder => 1;

        public void OnPostprocessBuild(BuildReport report)
        {
            if (report.summary.result == BuildResult.Failed || report.summary.result == BuildResult.Cancelled) return;
            BuildTarget target = report.summary.platform;
            if (target != BuildTarget.StandaloneWindows && target != BuildTarget.StandaloneWindows64 && target != BuildTarget.StandaloneLinux64)
                return;
            string outDir = Path.GetDirectoryName(Path.GetFullPath(report.summary.outputPath));
            int copied = Copy(Path.Combine(Application.dataPath, "Art", "Fonts"), Path.Combine(outDir, FolderName));
            Debug.Log($"[ShipLicences] {copied} font licences in {Path.Combine(outDir, FolderName)}.");
        }

        /// <summary>Copies each font folder's licence (<c>OFL.txt</c> or <c>LICENSE.md</c>) under
        /// <paramref name="fontsDir"/> to <paramref name="target"/> as <c>&lt;Folder&gt;.txt</c>. Returns how many.</summary>
        public static int Copy(string fontsDir, string target)
        {
            if (!Directory.Exists(fontsDir)) return 0;
            int copied = 0;
            foreach (string folder in Directory.GetDirectories(fontsDir))
            {
                foreach (string name in new[] { "OFL.txt", "LICENSE.md", "LICENSE.txt" })
                {
                    string licence = Path.Combine(folder, name);
                    if (!File.Exists(licence)) continue;
                    Directory.CreateDirectory(target);
                    File.Copy(licence, Path.Combine(target, Path.GetFileName(folder) + ".txt"), overwrite: true);
                    copied++;
                    break;
                }
            }
            return copied;
        }
    }
}
