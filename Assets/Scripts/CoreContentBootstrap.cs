using System;
using System.IO;
using System.Linq;
using SimWorld.Content;
using SimWorld.Defs;
using SimWorld.God;
using UnityEngine;

namespace SimWorldHost
{
    /// <summary>
    /// Loads the shipped core content into <see cref="DefDatabase.Global"/> once. Without this,
    /// <c>GodViewSnapshot.Capture()</c> is not wrong, just empty — <c>BuildEdictOptions</c> iterates an
    /// empty <see cref="DefDatabase"/>, which reads as "no edicts" indistinguishably from "content never
    /// loaded". Mirrors <c>tools/bench/SimWorld.Bench/Bootstrap.cs</c> on the core side.
    ///
    /// <para/><b>Where the content is</b> (<see cref="ResolveDataDirectory"/>), first match wins:
    /// <list type="number">
    /// <item><c>SIMWORLD_DATA</c>, when whoever launches the game sets it (the verify and soak scripts do).</item>
    /// <item>In a built game, <c>StreamingAssets/SimWorldData</c>. The build carries the core's <c>Data</c> folder
    /// there (<c>Editor/ShipCoreData.cs</c>, after every player build), so a copy on a player's PC finds its own
    /// content with no repository beside it. Before 2026-12-27 nothing copied it, and a built game started empty.</item>
    /// <item>The sibling core repository, <c>../../simWorld/src/SimWorld.Core/Data</c> from the project: the Editor's
    /// path. The core's own walk up from its assembly finds the content when the core is a subdirectory of the host,
    /// not when the two are siblings, which is this layout.</item>
    /// <item>Nothing found: the core's own search (<see cref="CoreContent.DataDirectory"/>), which also reads the
    /// package manifest.</item>
    /// </list>
    /// What was found is handed to <see cref="CoreContent.Load"/> directly and also put in <c>SIMWORLD_DATA</c> when
    /// that was empty, so the core's other readers of its data folder agree.
    ///
    /// <para/><b>Called from each consumer's own <c>Awake</c> rather than
    /// <c>[RuntimeInitializeOnLoadMethod(BeforeSceneLoad)]</c>.</b> That attribute fired too early in
    /// this Editor's Play-mode startup: <see cref="CoreContent.Load"/> returned success with zero defs —
    /// no exception, no error, just an empty database indistinguishable from "nothing wrong" until you
    /// count. Calling this from <c>Awake</c> (which runs after Unity's own scene/subsystem init, not
    /// before it) is a timing this session verified working live rather than a guess. The def-count
    /// check below exists specifically so that failure mode cannot go quiet again.
    ///
    /// <para/>A load that fails no longer throws out of <c>Awake</c>: it is logged, and <see cref="LastError"/>
    /// says so in the player's words for the error notice (<c>UI/FaultNotice.cs</c>).
    /// </summary>
    public static class CoreContentBootstrap
    {
        /// <summary>The folder under <c>StreamingAssets</c> a build carries the core's <c>Data</c> folder in.</summary>
        public const string ShippedFolder = "SimWorldData";

        /// <summary>What the player is told when the game's data cannot be loaded.</summary>
        public static string MissingDataLine => UI.Strings.Get("fault.missingData");

        /// <summary>Null when the content loaded, else <see cref="MissingDataLine"/>.</summary>
        public static string LastError { get; private set; }

        /// <summary>The data folder the content was last loaded from, for the log and a bug report.</summary>
        public static string LoadedFrom { get; private set; }

        /// <summary>Whether <paramref name="dataDirectory"/> holds the core's content: a <c>Core/Defs</c> folder.</summary>
        public static bool HasCoreDefs(string dataDirectory) =>
            !string.IsNullOrEmpty(dataDirectory)
            && Directory.Exists(Path.Combine(dataDirectory, CoreContent.PackName, "Defs"));

        /// <summary>The sibling core repository's data folder, seen from <paramref name="dataPath"/> (the project's
        /// <c>Assets</c> folder).</summary>
        public static string SiblingDataDirectory(string dataPath) =>
            Path.GetFullPath(Path.Combine(dataPath, "..", "..", "simWorld", "src", "SimWorld.Core", "Data"));

        /// <summary>
        /// Where the core's data folder is, by the order in the class summary, or null to leave it to the core's own
        /// search. Pure: every input is a parameter, so a test can stand up each case with folders of its own.
        /// </summary>
        /// <param name="fromEnvironment"><c>SIMWORLD_DATA</c>'s value, null or empty when unset.</param>
        /// <param name="isEditor">Whether this is the Editor: a built game looks at its own copy first.</param>
        /// <param name="streamingAssetsPath"><see cref="Application.streamingAssetsPath"/>.</param>
        /// <param name="dataPath"><see cref="Application.dataPath"/>.</param>
        /// <param name="hasDefs">Whether a folder holds the content; <see cref="HasCoreDefs"/> unless a test gives its own.</param>
        public static string ResolveDataDirectory(string fromEnvironment, bool isEditor, string streamingAssetsPath,
            string dataPath, Func<string, bool> hasDefs = null)
        {
            if (!string.IsNullOrEmpty(fromEnvironment)) return fromEnvironment;
            hasDefs ??= HasCoreDefs;
            string shipped = string.IsNullOrEmpty(streamingAssetsPath) ? null : Path.Combine(streamingAssetsPath, ShippedFolder);
            string sibling = string.IsNullOrEmpty(dataPath) ? null : SiblingDataDirectory(dataPath);
            if (!isEditor && shipped != null && hasDefs(shipped)) return shipped;
            if (sibling != null && hasDefs(sibling)) return sibling;
            if (shipped != null && hasDefs(shipped)) return shipped;
            return null;
        }

        public static void EnsureLoaded()
        {
            if (DefDatabase.Global != null && DefDatabase<EdictDef>.DefCount > 0) return;

            string fromEnvironment = Environment.GetEnvironmentVariable(CoreContent.DataEnvironmentVariable);
            string dataDir = ResolveDataDirectory(fromEnvironment, Application.isEditor, Application.streamingAssetsPath,
                Application.dataPath);
            if (dataDir != null && string.IsNullOrEmpty(fromEnvironment))
                Environment.SetEnvironmentVariable(CoreContent.DataEnvironmentVariable, dataDir);

            var database = new DefDatabase();
            DefLoadResult result;
            try
            {
                result = CoreContent.Load(database, new DefTypeResolver(), new DefLoadOptions { BindDefOfs = true }, dataDir);
            }
            catch (DirectoryNotFoundException e)
            {
                Fail($"[CoreContentBootstrap] Core content not found (tried '{dataDir ?? "the core's own search"}'): {e.Message}"); // not player text: a log line
                return;
            }

            if (!result.Success)
            {
                string details = string.Join("\n", result.Errors.Select(e => "  - " + e));
                Fail($"[CoreContentBootstrap] Core content failed to load from '{dataDir}':\n{details}"); // not player text: a log line
                return;
            }

            int edictCount = database.For<EdictDef>().AllDefsListForReading.Count;
            if (edictCount == 0)
            {
                Fail($"[CoreContentBootstrap] Load reported success but found 0 EdictDefs from '{dataDir}'. " + // not player text: a log line
                    "Treating as a failure rather than an empty-but-fine content set."); // not player text: a log line
                return;
            }

            DefDatabase.Global = database;
            LastError = null;
            LoadedFrom = dataDir ?? CoreContent.DataDirectory;
            Debug.Log($"[CoreContentBootstrap] Loaded core content from '{LoadedFrom}' ({edictCount} edicts)."); // not player text: a log line
        }

        private static void Fail(string log)
        {
            LastError = MissingDataLine;
            Debug.LogError(log);
        }
    }
}
