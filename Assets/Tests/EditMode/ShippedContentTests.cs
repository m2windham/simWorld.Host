using System;
using System.IO;
using NUnit.Framework;
using SimWorldHost.EditorTools;
using UnityEditor;
using UnityEngine;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// A built game finds its own content (release blocker, 2026-12-27): the build carries the core's <c>Data</c>
    /// folder in <c>StreamingAssets/SimWorldData</c> (<see cref="ShipCoreData"/>), and the bootstrap looks there first
    /// in a player and at the sibling repository first in the Editor (<see cref="CoreContentBootstrap.ResolveDataDirectory"/>).
    /// </summary>
    public sealed class ShippedContentTests
    {
        private string _root;
        private int _layouts;

        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(), "simworld-content-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_root);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
        }

        // A project at <root>/simWorld.Host/Assets with its sibling core at <root>/simWorld, and a built game's
        // StreamingAssets at <root>/game_Data/StreamingAssets; either content folder only when asked for.
        // Each layout in a folder of its own, so two in one test never share a content folder.
        private (string dataPath, string streaming, string sibling, string shipped) Layout(bool withSibling, bool withShipped)
        {
            string root = Path.Combine(_root, "layout" + (++_layouts));
            string dataPath = Path.Combine(root, "simWorld.Host", "Assets");
            string streaming = Path.Combine(root, "game_Data", "StreamingAssets");
            string sibling = Path.Combine(root, "simWorld", "src", "SimWorld.Core", "Data");
            string shipped = Path.Combine(streaming, CoreContentBootstrap.ShippedFolder);
            Directory.CreateDirectory(dataPath);
            Directory.CreateDirectory(streaming);
            if (withSibling) Directory.CreateDirectory(Path.Combine(sibling, "Core", "Defs"));
            if (withShipped) Directory.CreateDirectory(Path.Combine(shipped, "Core", "Defs"));
            return (dataPath, streaming, Path.GetFullPath(sibling), shipped);
        }

        [Test]
        public void TheEnvironmentVariableWinsEverywhere()
        {
            var l = Layout(withSibling: true, withShipped: true);
            Assert.AreEqual("X:/elsewhere", CoreContentBootstrap.ResolveDataDirectory("X:/elsewhere", false, l.streaming, l.dataPath));
            Assert.AreEqual("X:/elsewhere", CoreContentBootstrap.ResolveDataDirectory("X:/elsewhere", true, l.streaming, l.dataPath));
        }

        [Test]
        public void ABuiltGameReadsItsOwnCopyBeforeAnyRepository()
        {
            var l = Layout(withSibling: true, withShipped: true);
            Assert.AreEqual(l.shipped, CoreContentBootstrap.ResolveDataDirectory(null, false, l.streaming, l.dataPath));
            Assert.AreEqual(l.shipped, CoreContentBootstrap.ResolveDataDirectory("", false, l.streaming, l.dataPath));
        }

        [Test]
        public void ABuiltGameOnAPlayersPcHasOnlyItsOwnCopy()
        {
            var l = Layout(withSibling: false, withShipped: true);
            Assert.AreEqual(l.shipped, CoreContentBootstrap.ResolveDataDirectory(null, false, l.streaming, l.dataPath));
            Assert.AreEqual(l.shipped, CoreContentBootstrap.ResolveDataDirectory(null, true, l.streaming, l.dataPath),
                "With no sibling repository even the Editor takes a shipped copy over nothing.");
        }

        [Test]
        public void TheEditorReadsTheSiblingRepository()
        {
            var l = Layout(withSibling: true, withShipped: true);
            Assert.AreEqual(l.sibling, CoreContentBootstrap.ResolveDataDirectory(null, true, l.streaming, l.dataPath));
            var noCopy = Layout(withSibling: true, withShipped: false);
            Assert.AreEqual(noCopy.sibling, CoreContentBootstrap.ResolveDataDirectory(null, false, noCopy.streaming, noCopy.dataPath),
                "A build run beside the repositories (no copy) still finds the sibling.");
        }

        [Test]
        public void NothingFoundIsLeftToTheCoresOwnSearch()
        {
            var l = Layout(withSibling: false, withShipped: false);
            Assert.IsNull(CoreContentBootstrap.ResolveDataDirectory(null, false, l.streaming, l.dataPath));
            Assert.IsNull(CoreContentBootstrap.ResolveDataDirectory(null, true, null, null));
        }

        [Test]
        public void TheProjectFindsTheRealCoreContent()
        {
            string found = CoreContentBootstrap.ResolveDataDirectory(null, true, Application.streamingAssetsPath, Application.dataPath);
            Assert.IsTrue(CoreContentBootstrap.HasCoreDefs(found), "The Editor resolves no core content: " + found);
            Assert.IsTrue(CoreContentBootstrap.HasCoreDefs(ShipCoreData.SourceDataDirectory()), "The build step has nothing to copy.");
        }

        [Test]
        public void TheBuildsStreamingAssetsFolderIsBesideTheExecutable()
        {
            string exe = Path.Combine(_root, "out", "simWorld.exe");
            Assert.AreEqual(Path.Combine(_root, "out", "simWorld_Data", "StreamingAssets"),
                ShipCoreData.StreamingAssetsOfBuild(BuildTarget.StandaloneWindows64, exe));
            Assert.AreEqual(Path.Combine(_root, "out", "simWorld_Data", "StreamingAssets"),
                ShipCoreData.StreamingAssetsOfBuild(BuildTarget.StandaloneLinux64, Path.Combine(_root, "out", "simWorld.x86_64")));
            Assert.AreEqual(Path.Combine(_root, "simWorld.app", "Contents", "Resources", "Data", "StreamingAssets"),
                ShipCoreData.StreamingAssetsOfBuild(BuildTarget.StandaloneOSX, Path.Combine(_root, "simWorld.app")));
            Assert.IsNull(ShipCoreData.StreamingAssetsOfBuild(BuildTarget.StandaloneWindows64, ""));
        }

        [Test]
        public void TheCopyCarriesEveryContentFileAndNoMetaOrStaleFile()
        {
            string source = Path.Combine(_root, "Data");
            Directory.CreateDirectory(Path.Combine(source, "Core", "Defs", "ThingDefs"));
            File.WriteAllText(Path.Combine(source, "Core", "Defs", "ThingDefs", "Walls.xml"), "<Defs/>");
            File.WriteAllText(Path.Combine(source, "Core", "Defs", "ThingDefs", "Walls.xml.meta"), "guid");
            File.WriteAllText(Path.Combine(source, "Core", "About.xml"), "<About/>");
            string target = Path.Combine(_root, "game_Data", "StreamingAssets", CoreContentBootstrap.ShippedFolder);
            Directory.CreateDirectory(target);
            File.WriteAllText(Path.Combine(target, "Stale.xml"), "<old/>");

            int copied = ShipCoreData.CopyData(source, target);

            Assert.AreEqual(2, copied);
            Assert.IsTrue(File.Exists(Path.Combine(target, "Core", "Defs", "ThingDefs", "Walls.xml")));
            Assert.IsTrue(File.Exists(Path.Combine(target, "Core", "About.xml")));
            Assert.IsFalse(File.Exists(Path.Combine(target, "Core", "Defs", "ThingDefs", "Walls.xml.meta")));
            Assert.IsFalse(File.Exists(Path.Combine(target, "Stale.xml")), "A file the core no longer ships stays behind.");
            Assert.IsTrue(CoreContentBootstrap.HasCoreDefs(target), "The copy is what the bootstrap looks for.");
        }
    }
}
