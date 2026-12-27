using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using SimWorldHost.UI;
using UnityEngine;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// The release shell's rules apart from anything drawn (release push, 2026-12-27): who is asked before quitting,
    /// when the town-lost card and the error notice open, what each graphics level changes, the display settings'
    /// stepping and lists, the text scale, the weather line's fit and where the finished-building card stands.
    /// </summary>
    public sealed class ReleaseShellLogicTests
    {
        // ---- leaving ----

        [TestCase(false, new string[0], true)]
        [TestCase(true, new string[0], false)]
        [TestCase(false, new[] { "-verify", "out" }, false)]
        [TestCase(false, new[] { "-framecost-shot" }, false)]
        [TestCase(false, new[] { "-soak", "dir" }, false)]
        [TestCase(false, new[] { "-soak-quit" }, false)]
        [TestCase(false, new[] { "-noTitle" }, true)]
        public void OnlyAPlayerIsAskedBeforeQuitting(bool batch, string[] args, bool expected)
        {
            Assert.AreEqual(expected, SessionFlow.QuitNeedsAsking(batch, args));
        }

        [Test]
        public void TheLeavePromptSaysWhereAndWhatItReplaces()
        {
            Assert.AreEqual("Save before quitting?", SessionFlow.Question(SessionFlow.Destination.Desktop));
            Assert.AreEqual("Save before exiting to title?", SessionFlow.Question(SessionFlow.Destination.Title));
            Assert.AreEqual("Saves to Slot 1.", SessionFlow.SaveLine("Slot 1", null));
            Assert.AreEqual("Saves to Slot 2 (replaces today 14:32).", SessionFlow.SaveLine("Slot 2", "today 14:32"));
            Assert.AreEqual("today 14:32", GameMenu.WhenText(new DateTime(2026, 12, 27, 14, 32, 0), new DateTime(2026, 12, 27, 20, 0, 0)));
            Assert.AreEqual("3 Dec 09:05", GameMenu.WhenText(new DateTime(2026, 12, 3, 9, 5, 0), new DateTime(2026, 12, 27, 20, 0, 0)));
        }

        [Test]
        public void ASaveIsSwappedInWholeOverTheOldOne()
        {
            string dir = Path.Combine(Path.GetTempPath(), "simworld-save-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string slot = Path.Combine(dir, "simworld-save.xml");
                File.WriteAllText(slot + ".tmp", "first");
                SimHarness.ReplaceWith(slot + ".tmp", slot);
                Assert.AreEqual("first", File.ReadAllText(slot));
                Assert.IsFalse(File.Exists(slot + ".tmp"));
                File.WriteAllText(slot + ".tmp", "second");
                SimHarness.ReplaceWith(slot + ".tmp", slot);
                Assert.AreEqual("second", File.ReadAllText(slot), "Over an existing save.");
                Assert.IsFalse(File.Exists(slot + ".tmp"));
            }
            finally
            {
                Directory.Delete(dir, recursive: true);
            }
        }

        // ---- the town lost, and what went wrong ----

        [Test]
        public void TheTownLostCardOpensOncePerLoss()
        {
            var watch = new TownLostWatch();
            Assert.IsFalse(watch.Read(false, 0, null), "A standing town.");
            Assert.IsTrue(watch.Read(true, 214, "The last of them is gone."), "The loss is seen.");
            Assert.IsFalse(watch.Read(true, 214, "The last of them is gone."), "Once.");
            Assert.IsFalse(watch.Read(true, 214, "The last of them is gone."));
            Assert.IsTrue(watch.Read(true, 90, "Another town, another end."), "A load of another lost town shows it again.");
            Assert.IsFalse(watch.Read(false, 0, null), "A new game re-arms it.");
            Assert.IsTrue(watch.Read(true, 214, "The last of them is gone."), "The same loss after a game that stood shows again.");
            Assert.AreEqual("Day 214", TownLostCard.DayText(214));
            Assert.AreEqual("No one is left in the town.", TownLostCard.LineText("  "));
        }

        [Test]
        public void TheErrorNoticeCountsOnlyNewFaults()
        {
            var watch = new FaultWatch();
            Assert.AreEqual(0, watch.Read(0));
            Assert.AreEqual(2, watch.Read(2));
            Assert.AreEqual(0, watch.Read(2));
            Assert.AreEqual(1, watch.Read(3));
            Assert.AreEqual(1, watch.Read(1), "A shorter list is a new game's: it starts over.");
            Assert.AreEqual("Research: index out of range\nDetails: C:/log.txt",
                FaultNotice.DetailText("Research", "index out of range", "C:/log.txt"));
            Assert.AreEqual("Game data is missing", FaultNotice.DetailText(null, "Game data is missing", null));
            Assert.AreEqual("[Fault] tick 1200 Weather: boom", FaultNotice.LogLine(1200, "Weather", "boom"));
        }

        [Test]
        public void HostFaultsKeepTheLastFewAndCountThemAll()
        {
            HostFaults.Clear();
            try
            {
                for (int i = 0; i < HostFaults.Capacity + 5; i++) HostFaults.Add(i, "Simulation", "e" + i);
                Assert.AreEqual(HostFaults.Capacity + 5, HostFaults.Count);
                Assert.AreEqual(HostFaults.Capacity, HostFaults.All.Count);
                Assert.AreEqual("e" + (HostFaults.Capacity + 4), HostFaults.Latest.Message);
            }
            finally
            {
                HostFaults.Clear();
            }
        }

        // ---- settings ----

        [Test]
        public void TheGraphicsLevelsDifferWhereTheFrameCosts()
        {
            QualityPreset high = GraphicsQuality.Preset(GraphicsLevel.High, 1f, 4096);
            QualityPreset medium = GraphicsQuality.Preset(GraphicsLevel.Medium, 1f, 4096);
            QualityPreset low = GraphicsQuality.Preset(GraphicsLevel.Low, 1f, 4096);
            Assert.AreEqual(4096, high.ShadowResolution, "High is the look as authored.");
            Assert.AreEqual(1f, high.RenderScale);
            Assert.IsTrue(high.ContactShadows);
            Assert.Less(medium.ShadowResolution, high.ShadowResolution);
            Assert.IsTrue(medium.ContactShadows);
            Assert.Less(low.ShadowResolution, medium.ShadowResolution);
            Assert.Less(low.RenderScale, 1f);
            Assert.IsFalse(low.ContactShadows);
            Assert.AreEqual(1024, GraphicsQuality.Preset(GraphicsLevel.High, 1f, 1024).ShadowResolution, "Never above the authored map.");
            Assert.AreEqual(512, GraphicsQuality.Preset(GraphicsLevel.Low, 1f, 512).ShadowResolution);
        }

        [Test]
        public void SettingsStepRoundBothWays()
        {
            Assert.AreEqual(1, DisplayOptions.StepIndex(0, 3, 1));
            Assert.AreEqual(0, DisplayOptions.StepIndex(2, 3, 1));
            Assert.AreEqual(2, DisplayOptions.StepIndex(0, 3, -1));
            Assert.AreEqual(-1, DisplayOptions.StepIndex(0, 0, 1));
            Assert.AreEqual(1.1f, DisplayOptions.Nearest(DisplayOptions.TextScales, 1.12f), 1e-4f);
            Assert.AreEqual(2, DisplayOptions.IndexOf(DisplayOptions.UiScales, 1f));
        }

        [Test]
        public void ResolutionsAreOfferedOncePerSizeSmallestFirst()
        {
            var modes = new List<Vector2Int>
            {
                new Vector2Int(1920, 1080), new Vector2Int(1920, 1080), new Vector2Int(800, 600),
                new Vector2Int(1280, 720), new Vector2Int(2560, 1440), new Vector2Int(1600, 900),
            };
            List<Vector2Int> list = DisplayOptions.ResolutionChoices(modes, new Vector2Int(1920, 1080));
            CollectionAssert.AreEqual(new[]
            {
                new Vector2Int(1280, 720), new Vector2Int(1600, 900), new Vector2Int(1920, 1080), new Vector2Int(2560, 1440),
            }, list, "Refresh rates folded, nothing under 1280x720.");
            List<Vector2Int> odd = DisplayOptions.ResolutionChoices(modes, new Vector2Int(1500, 1000));
            Assert.Contains(new Vector2Int(1500, 1000), odd, "A window dragged to its own size is still offered.");
            List<Vector2Int> small = DisplayOptions.ResolutionChoices(new[] { new Vector2Int(1024, 768) }, Vector2Int.zero);
            CollectionAssert.AreEqual(new[] { new Vector2Int(1024, 768) }, small, "A small display still has a choice.");
        }

        [Test]
        public void TheSettingsWordsAreShort()
        {
            Assert.AreEqual("1920 x 1080", DisplayOptions.ResolutionText(new Vector2Int(1920, 1080)));
            Assert.AreEqual("None", DisplayOptions.FrameCapText(0));
            Assert.AreEqual("60 fps", DisplayOptions.FrameCapText(60));
            Assert.AreEqual("110%", DisplayOptions.Percent(1.1f));
            foreach (DisplaySetting setting in (DisplaySetting[])Enum.GetValues(typeof(DisplaySetting)))
            {
                Assert.LessOrEqual(DisplayOptions.Label(setting).Length, 12, setting + "'s name fits its row.");
                Assert.IsNotEmpty(DisplayOptions.Tip(setting), setting + " has a tooltip.");
                Assert.IsNotNull(SettingsPanel.GlyphOf(setting), setting + " has a mark.");
            }
        }

        [Test]
        public void VSyncHoldsTheRateAndACapAppliesOnlyWithout()
        {
            Assert.AreEqual(-1, DisplayOptions.TargetFrameRate(true, 60));
            Assert.AreEqual(60, DisplayOptions.TargetFrameRate(false, 60));
            Assert.AreEqual(-1, DisplayOptions.TargetFrameRate(false, 0));
            foreach (WindowChoice c in (WindowChoice[])Enum.GetValues(typeof(WindowChoice)))
                Assert.AreEqual(c, DisplayOptions.FromMode(DisplayOptions.ToMode(c)));
        }

        [Test]
        public void TextKeepsItsOwnSizeAsItsBase()
        {
            Assert.AreEqual(17.6f, TextScaler.Scaled(16f, 1.1f), 1e-4f);
            Assert.AreEqual(16f, TextScaler.BaseOf(17.6f, 16f, 17.6f), "Still what the scaler drew: the base stands.");
            Assert.AreEqual(18f, TextScaler.BaseOf(18f, 16f, 17.6f), "A panel set 18 since: that is the new base.");
        }

        // ---- small fixes ----

        [Test]
        public void ALongSeasonIsDroppedWholeRatherThanCut()
        {
            Func<string, float> width = t => t.Length * 8f;
            string full = SettlementStatusBar.WeatherLine("Winter", "Rain", -3.6f, true);
            Assert.AreEqual(full, SettlementStatusBar.FitWeatherLine("Winter", "Rain", -3.6f, true, width, 200f));
            Assert.AreEqual("31 °C", SettlementStatusBar.FitWeatherLine("Permanent summer", "Clear", 31f, true, width, 150f),
                "Too long: the air alone, the season in the tip.");
            Assert.AreEqual("31 °C  ·  Clear", SettlementStatusBar.FitWeatherLine("Permanent summer", "Clear", 31f, false, width, 150f));
            Assert.AreEqual(SettlementStatusBar.WeatherLine("Permanent summer", "Clear", 31f, true),
                SettlementStatusBar.FitWeatherLine("Permanent summer", "Clear", 31f, true, width, 0f), "No room measured yet: unchanged.");
        }

        [Test]
        public void TheFinishedCardStandsOverTheHint()
        {
            Assert.AreEqual(50f, UiShell.BuiltCardY(50f, false, 120f));
            Assert.AreEqual(50f + 120f + 8f, UiShell.BuiltCardY(50f, true, 120f));
        }

        [Test]
        public void TheLoadingAndCreditLinesNameWhatTheyAre()
        {
            Assert.AreEqual("Loading Slot 2...", LoadingVeil.LoadingLine("Slot 2"));
            Assert.AreEqual("Version 1.0", CreditsPanel.VersionText("1.0"));
            string fonts = string.Join(" ", Array.ConvertAll(CreditsPanel.Entries, e => e.body));
            foreach (string font in new[] { "Marcellus", "Source Sans 3", "Barlow Condensed", "SIL Open Font License 1.1" })
                StringAssert.Contains(font, fonts);
        }
    }
}
