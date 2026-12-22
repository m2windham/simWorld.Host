using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using NUnit.Framework;
using SimWorld.God.View;
using SimWorldHost.UI;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// The era wiring of 2026-11-24: the edicts as a drawer (effects, time left, rest, why locked, news), the era
    /// panel and the new-era card in words, a wall's stuff and a fire on the map.
    /// </summary>
    public sealed class EraWiringTests
    {
        private PanelTestWorld _world;

        [SetUp]
        public void SetUp()
        {
            CoreContentBootstrap.EnsureLoaded();
            _world = new PanelTestWorld();
        }

        [TearDown]
        public void TearDown() => _world.Dispose();

        /// <summary>An <see cref="EdictOption"/> as the core would hand it; its constructor is internal.</summary>
        private static EdictOption Edict(string defName, EdictAvailability availability, string reason = "",
            float duration = 0f, float cooldown = 0f, float? remaining = null, float cooldownLeft = 0f, string[] effects = null) =>
            (EdictOption)System.Activator.CreateInstance(typeof(EdictOption), BindingFlags.NonPublic | BindingFlags.Instance, null,
                new object[]
                {
                    defName, defName.ToLowerInvariant(), "What it does.",
                    availability == EdictAvailability.Active || availability == EdictAvailability.Suspended,
                    availability, reason, null, null, duration, cooldown, remaining, cooldownLeft, (IReadOnlyList<string>)(effects ?? new string[0]),
                }, CultureInfo.InvariantCulture);

        // ---- edicts ----

        [TestCase(EdictAvailability.RequiresLaterEra, EdictAvailability.Available, true, TestName = "An era opening an edict is news")]
        [TestCase(EdictAvailability.Cooldown, EdictAvailability.Available, true, TestName = "A rest running out is news")]
        [TestCase(EdictAvailability.Active, EdictAvailability.Cooldown, true, TestName = "An edict lapsing is news")]
        [TestCase(EdictAvailability.Available, EdictAvailability.Active, false, TestName = "Issuing is the player's own doing")]
        [TestCase(EdictAvailability.Available, EdictAvailability.NoSlotFree, false, TestName = "A slot filling is no decision")]
        [TestCase(EdictAvailability.Active, EdictAvailability.Active, false, TestName = "Nothing changed is not news")]
        public void OnlyAChangeThePlayerDidNotMakeIsNews(EdictAvailability before, EdictAvailability now, bool news)
        {
            Assert.AreEqual(news, StyledEdictPanel.IsNews(before, now));
        }

        [TestCase(1f, "1 day")]
        [TestCase(4.5f, "4.5 days")]
        [TestCase(0.01f, "0.1 days")]
        [TestCase(2.04f, "2.1 days")]
        public void DaysRoundUpToATenth(float days, string expected)
        {
            Assert.AreEqual(expected, StyledEdictPanel.Days(days));
        }

        [Test]
        public void AnEdictSaysItsTimeInForceOrItsRest()
        {
            EdictOption active = Edict("HarvestFeast", EdictAvailability.Active, duration: 5f, remaining: 2f);
            Assert.AreEqual("2 of 5 days left", StyledEdictPanel.TimeText(active));
            Assert.AreEqual(0.4f, StyledEdictPanel.TimeFraction(active), 1e-4f);

            EdictOption resting = Edict("HarvestFeast", EdictAvailability.Cooldown, "Can be issued again in 6 days.",
                duration: 5f, cooldown: 10f, cooldownLeft: 6f);
            Assert.AreEqual("Resting, 6 of 10 days left", StyledEdictPanel.TimeText(resting));
            Assert.AreEqual(0.6f, StyledEdictPanel.TimeFraction(resting), 1e-4f);
            Assert.AreEqual(EdictControl.None, StyledEdictPanel.ControlFor(EdictAvailability.Cooldown));

            EdictOption standing = Edict("LeanRations", EdictAvailability.Active);
            Assert.IsNull(StyledEdictPanel.TimeText(standing), "An edict in force until rescinded has no clock.");
            Assert.AreEqual(-1f, StyledEdictPanel.TimeFraction(standing));
        }

        [Test]
        public void TheFoldSaysWhichErasItHolds()
        {
            Assert.IsNull(StyledEdictPanel.FoldText(0, 0, false));
            Assert.AreEqual("Later eras (3)", StyledEdictPanel.FoldText(3, 0, false));
            Assert.AreEqual("Left behind (2)", StyledEdictPanel.FoldText(0, 2, true));
            Assert.AreEqual("Other eras (5)", StyledEdictPanel.FoldText(3, 2, false));
            // Open or shut is the chevron's to say, and what a click does is the hover's (UI round 2, batch 4).
            Assert.AreEqual("Expand", StyledEdictPanel.FoldGlyph(false));
            Assert.AreEqual("Collapse", StyledEdictPanel.FoldGlyph(true));
            StringAssert.StartsWith("Show", StyledEdictPanel.FoldTip(3, 0, false));
            StringAssert.StartsWith("Fold", StyledEdictPanel.FoldTip(3, 0, true));
            Assert.IsNull(StyledEdictPanel.FoldTip(0, 0, false));
            Assert.AreEqual("- Food eaten -20%\n- Mood -5", StyledEdictPanel.EffectsText(new[] { "Food eaten -20%", "Mood -5" }));
        }

        [Test]
        public void TheDrawerOpensOnNewsAndShowsEffectsTimeAndWhyLocked()
        {
            UiShell shell = _world.NewShell();
            StyledEdictPanel panel = shell.Edicts;
            panel.Forget();

            var before = new List<EdictOption>
            {
                Edict("RaiseTheRoofs", EdictAvailability.RequiresLaterEra, "Needs the Agrarian era.", effects: new[] { "Roofs go up faster" }),
                Edict("LeanRations", EdictAvailability.Active, duration: 8f, remaining: 3f, effects: new[] { "Food eaten -20%" }),
                Edict("HarvestFeast", EdictAvailability.Cooldown, "Can be issued again in 6 days.", 5f, 10f, null, 6f, new[] { "Mood +10" }),
            };
            panel.Render(before);
            Assert.IsFalse(panel.IsOpen, "The first read of a game is only the baseline.");
            Assert.IsTrue(panel.IsFolded("RaiseTheRoofs"), "An edict of a later era folds away.");
            Assert.AreEqual("Later eras (1)", panel.ShownFold);
            Assert.AreEqual(StyledEdictPanel.FoldTip(1, 0, false), panel.ShownFoldTip);
            Assert.AreEqual("Expand", panel.ShownFoldGlyph);
            panel.ShowOtherEras(true);
            Assert.AreEqual("Collapse", panel.ShownFoldGlyph);
            panel.ShowOtherEras(false);

            panel.SetOpen(true);
            Assert.AreEqual("- Food eaten -20%", panel.ShownEffects("LeanRations"));
            Assert.AreEqual("3 of 8 days left", panel.ShownTime("LeanRations"));
            Assert.AreEqual("Can be issued again in 6 days.", panel.ShownReason("HarvestFeast"), "The core's reason, verbatim.");
            Assert.AreEqual("Resting, 6 of 10 days left", panel.ShownTime("HarvestFeast"));
            Assert.AreEqual(0.6f, panel.ShownBar("HarvestFeast"), 1e-4f);
            panel.SetOpen(false);

            var after = new List<EdictOption>
            {
                Edict("RaiseTheRoofs", EdictAvailability.Available, effects: new[] { "Roofs go up faster" }),
                before[1],
                before[2],
            };
            panel.Render(after);
            Assert.IsTrue(panel.IsOpen, "An era opening an edict opens the drawer.");
            Assert.IsFalse(panel.IsFolded("RaiseTheRoofs"));
            Assert.IsNull(panel.ShownFold, "Nothing left in other eras.");
        }

        // ---- the era panel and the new-era card ----

        [TestCase(0.434f, "43%")]
        [TestCase(1.2f, "100%")]
        [TestCase(-0.1f, "0%")]
        public void APercentIsWholeAndClamped(float fraction, string expected)
        {
            Assert.AreEqual(expected, EraPanel.Percent(fraction));
        }

        [Test]
        public void TheProgressLineSaysWhatTheShareIsMadeOf()
        {
            Assert.AreEqual("Toward Agrarian: 43%  (3 of 7 research done, its one goal still to meet)",
                EraPanel.ProgressText("Agrarian", 0.434f, 3, 7, 0, 1));
            Assert.AreEqual("Toward Agrarian: 100%  (7 of 7 research done, its one goal met)",
                EraPanel.ProgressText("Agrarian", 1f, 7, 7, 1, 1));
            Assert.AreEqual("Toward Iron: 50%  (4 of 8 research done, 1 of 3 goals met)", EraPanel.ProgressText("Iron", 0.5f, 4, 8, 1, 3));
            Assert.AreEqual("Toward Bronze: 10%  (1 of 9 research done)", EraPanel.ProgressText("Bronze", 0.1f, 1, 9, 0, 0));
            StringAssert.StartsWith("This is the last era", EraPanel.ProgressText(null, 1f, 0, 0, 0, 0));
        }

        [Test]
        public void AConditionIsTheCoresLineMarkedDoneOrNot()
        {
            // The core's words whole, and a tick or an empty ring before them, as a checklist has (UI round 2, batch 4).
            Assert.AreEqual("Food in store for 10 days: 8.5 days' worth held",
                EraPanel.ConditionText("Food in store for 10 days: 8.5 days' worth held", false));
            Assert.AreEqual("Food in store for 10 days: 95 days' worth held",
                EraPanel.ConditionText("Food in store for 10 days: 95 days' worth held", true),
                "A reading past its target is said as it is, never as \"(95 of 10)\".");
            Assert.AreEqual("Check", EraPanel.ConditionMark(true));
            Assert.AreEqual("Pending", EraPanel.ConditionMark(false));
            Assert.AreNotEqual(EraPanel.ConditionTip(true), EraPanel.ConditionTip(false));
        }

        [Test]
        public void RenewalAndRivalsAreSaidPlainly()
        {
            Assert.AreEqual("Homes: 3 of 8 in a recent form, 2 being rebuilt", EraPanel.RenewalLine("Homes", 8, 3, 2));
            Assert.AreEqual("Walls: 40 of 40 in a recent form", EraPanel.RenewalLine("Walls", 40, 40, 0));
            Assert.AreEqual("Rivals are in the Bronze age era, 1 era ahead. Their raiders are armed as in the Agrarian era.",
                EraPanel.RivalText("Bronze age", 1, "Agrarian"));
            Assert.AreEqual("Rivals are in the Agrarian era, level with you.", EraPanel.RivalText("Agrarian", 0, null));
            Assert.AreEqual("Rivals are in the Sticks and stones era, 2 eras behind.", EraPanel.RivalText("Sticks and stones", -2, null));
            Assert.IsNull(EraPanel.RivalText(null, 0, null));
        }

        [Test]
        public void AnEdictTheEraOpenedIsNamedAndMarkedWhenInForce()
        {
            var edicts = new List<EdictOption> { Edict("LeanRations", EdictAvailability.Active), Edict("HarvestFeast", EdictAvailability.Available) };
            Assert.AreEqual("leanrations (in force)", EraPanel.EdictLabel("LeanRations", edicts));
            Assert.AreEqual("harvestfeast", EraPanel.EdictLabel("HarvestFeast", edicts));
        }

        [Test]
        public void TheNewEraCardListsWhatTheEraOpens()
        {
            Assert.AreEqual("New edicts: harvest feast.\nHouses to learn: longhouse.",
                EraBanner.OpensText(new[] { "New edicts: harvest feast.", "Houses to learn: longhouse." }));
            Assert.AreEqual(string.Empty, EraBanner.OpensText(null));
            StringAssert.StartsWith("Next: Bronze age.", EraBanner.NextText("Bronze age"));
        }

        // ---- stuff and fire on the map ----

        [Test]
        public void AStoneWallWearsTheStoneWallAndOtherStuffTintsIt()
        {
            Assert.AreEqual("WallGranite", MapRenderer.StuffModelFor("Wall", "BlocksGranite"));
            Assert.AreEqual("WallSandstone", MapRenderer.StuffModelFor("Wall", "BlocksSandstone"));
            Assert.IsNull(MapRenderer.StuffModelFor("Wall", "Steel"));
            Assert.IsNull(MapRenderer.StuffModelFor("Door", "BlocksGranite"), "There is no stone door model.");
            Assert.IsNull(MapRenderer.StuffModelFor("WallGranite", "BlocksGranite"));

            Assert.IsTrue(MapRenderer.IsStuffBuilt("Wall") && MapRenderer.IsStuffBuilt("Door"));
            Assert.IsFalse(MapRenderer.IsStuffBuilt("WallGranite"), "A stone wall def is its stone already.");

            Assert.AreEqual(Vector4.zero, MapRenderer.StuffTintFor("WoodLog"), "The models are plank already.");
            Assert.AreEqual(Vector4.zero, MapRenderer.StuffTintFor(null));
            foreach (string stuff in new[] { "Steel", "Iron", "Bronze", "Copper", "Tin", "BlocksGranite", "BlocksLimestone", "BlocksSandstone" })
            {
                Vector4 tint = MapRenderer.StuffTintFor(stuff);
                Assert.AreEqual(1f, tint.w, stuff + " tints");
                Assert.IsTrue(DefColors.TryPalette(MapRenderer.StuffSwatchFor(stuff), out _), stuff + "'s swatch is in the palette");
            }

            // Relative to the plank the models are painted in: a stuff of plank's own colour is no change.
            Assert.IsTrue(DefColors.TryPalette("plank", out Color plank));
            Assert.IsTrue(DefColors.TryPalette("ore_steel", out Color steel));
            Vector4 t = MapRenderer.StuffTintFor("Steel");
            Color pl = plank.linear;
            float lum = 0.2126f * pl.r + 0.7152f * pl.g + 0.0722f * pl.b;
            Color toned = MapRenderer.StuffTone(steel.linear);
            Assert.AreEqual(toned.r / lum, t.x, 1e-4f);
            Assert.AreEqual(toned.b / lum, t.z, 1e-4f);
        }

        [Test]
        public void TheShaderTakesAStuffTintPerInstanceAfterTheVertexColour()
        {
            string pass = System.IO.File.ReadAllText("Assets/Shaders/FidelityLitForwardPass.hlsl");
            StringAssert.Contains("UNITY_DEFINE_INSTANCED_PROP(float4, _StuffTint)", pass);
            int vertexColour = pass.IndexOf("surfaceData.albedo *= input.color.rgb", System.StringComparison.Ordinal);
            int stuff = pass.IndexOf("ApplyStuffTint(surfaceData.albedo)", System.StringComparison.Ordinal);
            Assert.Greater(vertexColour, 0);
            Assert.Greater(stuff, vertexColour, "The stuff's hue goes over the painted shading, not under it.");
        }

        [Test]
        public void AFlameFlickersWithinItsRangeAndNeighboursDoNotMoveTogether()
        {
            float min = float.MaxValue, max = float.MinValue;
            int differ = 0;
            for (int i = 0; i < 400; i++)
            {
                float time = i * 0.031f;
                float a = MapRenderer.FlameFlicker(time, 10, 12);
                float b = MapRenderer.FlameFlicker(time, 11, 12);
                min = Mathf.Min(min, a);
                max = Mathf.Max(max, a);
                if (Mathf.Abs(a - b) > 0.05f) differ++;
            }
            Assert.GreaterOrEqual(min, 0.7f - 1e-4f);
            Assert.LessOrEqual(max, 1.15f + 1e-4f);
            Assert.Greater(max - min, 0.2f, "It flickers.");
            Assert.Greater(differ, 100, "Two flames side by side are out of step.");
            Assert.AreEqual(MapRenderer.FlameFlicker(3.2f, 4, 5), MapRenderer.FlameFlicker(3.2f, 4, 5), "A pure function of time and cell.");
        }

        [Test]
        public void AFlameStandsOnItsBaseOneUnitTall()
        {
            Mesh flame = MapRenderer.BuildFlameMesh();
            try
            {
                Assert.AreEqual(0f, flame.bounds.min.y, 1e-5f);
                Assert.AreEqual(1f, flame.bounds.max.y, 1e-5f);
                Assert.AreEqual(0f, flame.bounds.size.z, 1e-5f, "A flat tongue, turned to the camera when drawn.");
                Assert.Greater(flame.triangles.Length, 0);
            }
            finally
            {
                Object.DestroyImmediate(flame);
            }
        }
    }
}
