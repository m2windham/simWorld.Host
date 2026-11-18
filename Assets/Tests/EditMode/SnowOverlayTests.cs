using NUnit.Framework;

using UnityEngine;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// The snow overlay's two promises: opacity follows depth the way the core's snow categories read, and the
    /// texture is re-uploaded only when the snow actually changed (RimWorld's <c>CheckVisualOrPathCostChange</c>
    /// dirtying the snow section layer). No scene, camera or game needed.
    /// </summary>
    public sealed class SnowOverlayTests
    {
        private SnowOverlay _snow;

        [SetUp] public void SetUp() => _snow = new SnowOverlay();
        [TearDown] public void TearDown() => _snow.Clear();

        // ---------------------------------------------------------------- depth to opacity

        [TestCase(0f, 0f)]
        [TestCase(0.029f, 0f)]                 // SnowCategory.None in the core: under 0.03
        [TestCase(-1f, 0f)]
        [TestCase(float.NaN, 0f)]
        [TestCase(0.03f, SnowOverlay.MinAlpha)]
        [TestCase(1f, SnowOverlay.MaxAlpha)]
        [TestCase(5f, SnowOverlay.MaxAlpha)]
        public void AlphaForPinsTheEnds(float depth, float expected) =>
            Assert.AreEqual(expected, SnowOverlay.AlphaFor(depth), 1e-6f);

        [Test]
        public void DeeperSnowIsNeverThinner()
        {
            float last = -1f;
            for (int i = 0; i <= 1000; i++)
            {
                float a = SnowOverlay.AlphaFor(i / 1000f);
                Assert.GreaterOrEqual(a, last, $"depth {i / 1000f}");
                last = a;
            }
        }

        [Test]
        public void EachCoreCategoryReadsDistinctly()
        {
            // Mid-band depths of the core's dusting, thin, medium and thick (SnowUtility.GetSnowCategory).
            float[] bands = { 0.14f, 0.375f, 0.625f, 0.875f };
            for (int i = 1; i < bands.Length; i++)
                Assert.Greater(SnowOverlay.AlphaFor(bands[i]) - SnowOverlay.AlphaFor(bands[i - 1]), 0.1f);
        }

        // ---------------------------------------------------------------- redraw only on change

        [Test]
        public void FirstApplyUploadsAndMapsEveryCell()
        {
            float[] depths = { 0f, 0.02f, 0.5f, 1f, 0.3f, 0f };
            Assert.IsTrue(_snow.Apply(1, 3, 2, depths));
            Assert.AreEqual(1, _snow.UploadCount);
            Assert.IsTrue(_snow.HasSnow);
            for (int z = 0; z < 2; z++)
                for (int x = 0; x < 3; x++)
                    Assert.AreEqual(SnowOverlay.AlphaByteFor(depths[z * 3 + x]), _snow.AlphaAt(x, z), $"cell ({x},{z})");
            Assert.AreEqual(3, _snow.Texture.width);
            Assert.AreEqual(2, _snow.Texture.height);
        }

        [Test]
        public void SameVersionIsSkippedUnread()
        {
            var depths = new float[] { 0.5f, 0.5f, 0.5f, 0.5f };
            _snow.Apply(7, 2, 2, depths);
            depths[0] = 1f;   // a changed array under an unchanged version is not read
            Assert.IsFalse(_snow.Apply(7, 2, 2, depths));
            Assert.AreEqual(1, _snow.UploadCount);
            Assert.AreEqual(SnowOverlay.AlphaByteFor(0.5f), _snow.AlphaAt(0, 0));
        }

        [Test]
        public void NewVersionWithNoVisibleChangeDoesNotUpload()
        {
            _snow.Apply(1, 2, 2, new[] { 0.5f, 0.5f, 0f, 0f });
            // Snow creeping by far less than one opacity step, and a cell staying under the visible threshold.
            Assert.IsFalse(_snow.Apply(2, 2, 2, new[] { 0.5001f, 0.5f, 0.01f, 0f }));
            Assert.AreEqual(1, _snow.UploadCount);
        }

        [Test]
        public void NewVersionWithAChangedCellUploads()
        {
            _snow.Apply(1, 2, 2, new[] { 0.5f, 0.5f, 0f, 0f });
            Assert.IsTrue(_snow.Apply(2, 2, 2, new[] { 0.5f, 0.5f, 0f, 0.9f }));
            Assert.AreEqual(2, _snow.UploadCount);
            Assert.AreEqual(SnowOverlay.AlphaByteFor(0.9f), _snow.AlphaAt(1, 1));
        }

        [Test]
        public void BareMapIsNotDrawn()
        {
            _snow.Apply(1, 2, 2, new[] { 0.5f, 0f, 0f, 0f });
            Assert.IsTrue(_snow.HasSnow);
            _snow.Apply(2, 2, 2, new[] { 0f, 0.01f, 0f, 0f });   // melted, or cleared by hand
            Assert.IsFalse(_snow.HasSnow);
        }

        [Test]
        public void ClearForgetsTheMap()
        {
            _snow.Apply(1, 2, 2, new[] { 1f, 1f, 1f, 1f });
            _snow.Clear();
            Assert.IsFalse(_snow.HasSnow);
            Assert.AreEqual(0, _snow.AlphaAt(0, 0));
            // The same version after a clear is a new map, so it is taken again.
            Assert.IsTrue(_snow.Apply(1, 2, 2, new[] { 1f, 1f, 1f, 1f }));
        }

        [Test]
        public void ShaderIsFoundByName() =>
            Assert.IsNotNull(Shader.Find(SnowOverlay.ShaderName), "Resources/Shaders/SnowOverlay.shader must compile and be findable.");
    }
}
