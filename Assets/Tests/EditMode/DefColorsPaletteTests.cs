using System.IO;

using NUnit.Framework;

using UnityEngine;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// Covers palette.json as the first answer to "what colour is this defName", with the hashed family
    /// colour as the fallback. Every test injects its own JSON, and TearDown puts back whatever the
    /// project really ships, so the order these run in cannot leak into <see cref="MapRendererTests"/>.
    /// </summary>
    public sealed class DefColorsPaletteTests
    {
        // The shape the pipeline delivers: version, swatch name -> hex, terrain defName -> swatch name.
        private const string Fixture = @"{
            ""version"": 1,
            ""swatches"": { ""sandstone"": ""#C8A070"", ""soil"": ""#6B5A3E"" },
            ""terrain"": { ""Soil"": ""soil"", ""Sand"": ""sandstone"" }
        }";

        private const float OneStep = 1f / 255f + 1e-5f;

        [SetUp]
        public void SetUp() => DefColors.LoadPaletteJson(Fixture);

        [TearDown]
        public void TearDown() => DefColors.ReloadPalette();

        [Test]
        public void FixtureLoads()
        {
            Assert.IsTrue(DefColors.PaletteLoaded);
            Assert.AreEqual(1, DefColors.PaletteVersion);
        }

        [TestCase("Soil", 0x6B, 0x5A, 0x3E)]        // terrain defName, through its swatch
        [TestCase("Sand", 0xC8, 0xA0, 0x70)]
        [TestCase("sandstone", 0xC8, 0xA0, 0x70)]   // swatch name directly
        [TestCase("SOIL", 0x6B, 0x5A, 0x3E)]        // case-insensitive fallback
        public void TryPaletteResolvesToTheHex(string name, int r, int g, int b)
        {
            Assert.IsTrue(DefColors.TryPalette(name, out Color c), $"'{name}' should be in the palette.");
            AssertColour(new Color(r / 255f, g / 255f, b / 255f), c);
        }

        [Test]
        public void ANameInNeitherMapIsNotInThePalette()
        {
            Assert.IsFalse(DefColors.TryPalette("Zzyzx", out _));
            Assert.IsFalse(DefColors.TryPalette(null, out _));
        }

        [Test]
        public void ThePaletteWinsOverTheHash()
        {
            DefColors.TryPalette("Soil", out Color palette);
            AssertColour(palette, DefColors.Family("Soil", 0.5f, 0.5f, 0.5f));
            AssertColour(palette, DefColors.For("Soil"));
        }

        [TestCase(null)]
        [TestCase("")]
        public void NoPaletteFallsBackToTheHash(string json)
        {
            DefColors.TryPalette("Soil", out Color palette);
            DefColors.LoadPaletteJson(json);

            Assert.IsFalse(DefColors.PaletteLoaded);
            Assert.AreEqual(0, DefColors.PaletteVersion);
            Assert.IsFalse(DefColors.TryPalette("Soil", out _));

            Color hashed = DefColors.For("Soil");
            Assert.AreNotEqual(DefColors.Missing, hashed);
            Assert.IsFalse(Near(palette, hashed), "With no palette, Soil must come from the hash.");
        }

        [TestCase("{ \"version\": 1, \"swatches\": { \"soil\": ")]
        [TestCase("not json at all")]
        [TestCase("{ \"version\": 1, \"swatches\": { \"soil\" \"#6B5A3E\" } }")]
        [TestCase("[1, 2, 3]")]
        public void MalformedJsonDoesNotThrowAndLoadsNothing(string json)
        {
            // LoadPaletteJson logs a warning here; warnings do not fail an EditMode test.
            Assert.DoesNotThrow(() => DefColors.LoadPaletteJson(json));
            Assert.IsFalse(DefColors.PaletteLoaded);
            Assert.IsFalse(DefColors.TryPalette("Soil", out _));
        }

        /// <summary>
        /// The file the pipeline actually delivers, not the fixture: it carries fields this side does not
        /// read (<c>registers</c>), and every core terrain defName has to resolve through it. Looks at the
        /// runtime location first, then where the first drop landed; ignored when neither exists.
        /// </summary>
        [Test]
        public void TheDeliveredPaletteParsesAndCoversEveryTerrain()
        {
            string path = Application.dataPath + "/Resources/Palette/palette.json";
            if (!File.Exists(path)) path = Application.dataPath + "/Art/Palette/palette.json";
            if (!File.Exists(path)) Assert.Ignore("No palette.json delivered yet.");

            DefColors.LoadPaletteJson(File.ReadAllText(path));

            Assert.IsTrue(DefColors.PaletteLoaded, $"{path} did not parse.");
            Assert.AreEqual(1, DefColors.PaletteVersion);
            foreach (string terrain in CoreTerrain)
            {
                Assert.IsTrue(DefColors.TryPalette(terrain, out _), $"Terrain '{terrain}' has no swatch in {path}.");
            }
        }

        private static readonly string[] CoreTerrain =
        {
            "Soil", "SoilRich", "Sand", "Gravel", "Mud", "Marsh", "MarshyTerrain", "Ice",
            "WaterShallow", "WaterDeep", "WaterMovingShallow", "WaterMovingChestDeep",
            "StreetDirtPath", "StreetDirtRoad", "StreetStoneRoad", "StreetAncientAsphalt",
        };

        private static bool Near(Color a, Color b)
        {
            return Mathf.Abs(a.r - b.r) <= OneStep && Mathf.Abs(a.g - b.g) <= OneStep && Mathf.Abs(a.b - b.b) <= OneStep;
        }

        private static void AssertColour(Color expected, Color actual)
        {
            Assert.IsTrue(Near(expected, actual), $"Expected {expected}, got {actual}.");
        }
    }
}
