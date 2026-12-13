using System;
using NUnit.Framework;

using Kind = SimWorldHost.FallingWeatherMath.Kind;
using M = SimWorldHost.FallingWeatherMath;

namespace SimWorldHost.Tests
{
    /// <summary>Falling rain and snow follow the core's rates and wind the way real weather does.</summary>
    public sealed class FallingWeatherTests
    {
        [Test]
        public void HeavierWeatherIsMoreDropsNotBiggerOnes()
        {
            Assert.AreEqual(0, M.OnScreenCount(Kind.Rain, 0f));
            Assert.AreEqual(0, M.OnScreenCount(Kind.Rain, 0.01f), "the tail of a passing shower shows nothing");
            Assert.AreEqual(0, M.OnScreenCount(Kind.Snow, float.NaN));
            Assert.AreEqual(M.RainOnScreenAtFull, M.OnScreenCount(Kind.Rain, 1f));
            Assert.AreEqual(M.RainOnScreenAtFull, M.OnScreenCount(Kind.Rain, 3f), "over 1 clamps");
            Assert.AreEqual(M.SnowOnScreenAtFull / 2, M.OnScreenCount(Kind.Snow, 0.5f), "gentle snow is half a blizzard");
            Assert.Less(M.OnScreenCount(Kind.Rain, 0.1f), M.OnScreenCount(Kind.Rain, 0.7f));

            // The size of a drop depends on the zoom only, never on the rate: there is no rate in its signature,
            // and at the reference zoom it is the real-life-sized constant.
            Assert.AreEqual(M.RainWidth, M.DrawnSize(Kind.Rain, M.ReferenceViewSize), 1e-6f);
            Assert.AreEqual(M.SnowSize, M.DrawnSize(Kind.Snow, M.ReferenceViewSize), 1e-6f);
        }

        [Test]
        public void RainFallsFastAndSnowDriftsSlowly()
        {
            Assert.GreaterOrEqual(M.MinFallSpeed(Kind.Rain), 4f, "rain falls several metres a second");
            Assert.LessOrEqual(M.MaxFallSpeed(Kind.Rain), 10f, "no faster than a large drop's terminal speed");
            Assert.That(M.MinFallSpeed(Kind.Snow), Is.InRange(0.5f, 1f));
            Assert.That(M.MaxFallSpeed(Kind.Snow), Is.InRange(1f, 1.5f), "snow falls about a metre a second");
            Assert.Greater(M.MinFallSpeed(Kind.Rain), 4f * M.MaxFallSpeed(Kind.Snow));
        }

        [Test]
        public void TheWindSlantsSnowFarMoreThanRain()
        {
            Assert.AreEqual(0f, M.SlantDegrees(Kind.Rain, 0f), 1e-4f, "no wind, straight down");
            Assert.AreEqual(0f, M.WindDrift(-1f, 1f));
            Assert.AreEqual(0f, M.WindDrift(float.NaN, 1f));

            // The same air carries both, so the drift is the same; the slant differs by the fall speed alone.
            Assert.AreEqual(M.WindDrift(1.5f, 1f), 1.5f * M.OrdinaryWindMetresPerSecond, 1e-5f);

            float rain = M.SlantDegrees(Kind.Rain, 1.5f);        // the core's Rain
            float storm = M.SlantDegrees(Kind.Rain, 2.2f);       // RainyThunderstorm
            float gentle = M.SlantDegrees(Kind.Snow, 0.8f);      // SnowGentle
            float blizzard = M.SlantDegrees(Kind.Snow, 2.5f);    // SnowHard
            Assert.That(rain, Is.InRange(15f, 35f), "rain in a breeze leans, it does not lie down");
            Assert.Greater(storm, rain);
            Assert.Greater(gentle, rain, "gentle snow in a lighter wind still slants more than rain");
            Assert.That(blizzard, Is.InRange(65f, 85f), "a blizzard drives snow nearly sideways");
        }

        [Test]
        public void GustsSwellAndLullWithinBounds()
        {
            float lo = float.MaxValue, hi = float.MinValue;
            for (float t = 0f; t < 600f; t += 0.25f)
            {
                float g = M.Gust(t);
                lo = Math.Min(lo, g);
                hi = Math.Max(hi, g);
            }
            Assert.GreaterOrEqual(lo, 1f - M.GustReach - 1e-4f);
            Assert.LessOrEqual(hi, 1f + M.GustReach + 1e-4f);
            Assert.Greater(hi - lo, 0.3f, "the wind does change");
            Assert.AreEqual(M.Gust(42.5f), M.Gust(42.5f), "the same time, the same gust");
        }

        [Test]
        public void EachSettlementHasItsOwnWindAcrossTheScreen()
        {
            const float yaw = 45f;
            double yawRad = yaw * Math.PI / 180.0;
            float rightX = (float)Math.Cos(yawRad), rightZ = (float)-Math.Sin(yawRad);
            float minAcross = (float)Math.Cos(M.WindSpreadDegrees * Math.PI / 180.0);
            bool left = false, right = false;
            for (int tile = 0; tile < 200; tile++)
            {
                M.WindDirection(tile, yaw, out float x, out float z);
                Assert.AreEqual(1.0, Math.Sqrt(x * x + z * z), 1e-4);
                M.WindDirection(tile, yaw, out float x2, out float z2);
                Assert.IsTrue(x == x2 && z == z2, "the same tile, the same wind");
                float across = x * rightX + z * rightZ;
                Assert.GreaterOrEqual(Math.Abs(across), minAcross - 1e-4f,
                    "the wind blows across the screen, so the slant shows");
                if (across > 0f) right = true; else left = true;
            }
            Assert.IsTrue(left && right, "some settlements see the weather come from the left, some from the right");
        }

        [Test]
        public void DropsKeepTheirSizeOnScreenAndThinOutFarOff()
        {
            Assert.AreEqual(1f, M.PixelScale(M.ReferenceViewSize), 1e-6f);
            Assert.AreEqual(5f, M.PixelScale(60f), 1e-5f);
            Assert.AreEqual(1f, M.ZoomAlpha(12f));
            Assert.AreEqual(1f, M.ZoomAlpha(30f));
            Assert.AreEqual(0.55f, M.ZoomAlpha(200f), 1e-5f);
            Assert.Less(M.ZoomAlpha(80f), 1f);

            // Short lives, so a change of weather clears within seconds at every zoom.
            foreach (float v in new[] { 6f, 12f, 30f, 60f, 260f })
            {
                Assert.That(M.Lifetime(Kind.Rain, v), Is.InRange(0.4f, 4f));
                Assert.That(M.Lifetime(Kind.Snow, v), Is.InRange(2f, 12f));
                Assert.GreaterOrEqual(M.Lifetime(Kind.Rain, v) * M.MinFallSpeed(Kind.Rain), M.ColumnHeight(Kind.Rain, v) - 1e-4f,
                    "the slowest drop reaches the ground");
            }
        }

        [Test]
        public void TheSpawnAreaCoversTheScreenAndReachesUpwind()
        {
            const float v = 12f, aspect = 16f / 9f, pitch = 30f;
            M.SpawnBox calm = M.SpawnArea(v, aspect, pitch, 4f, 0f, 0f);
            float width = 2f * v * aspect, depth = (float)(2.0 * v / Math.Sin(pitch * Math.PI / 180.0));
            Assert.GreaterOrEqual(calm.SizeRight, width);
            Assert.GreaterOrEqual(calm.SizeAhead, depth);
            Assert.AreEqual(0f, calm.CenterRight, 1e-5f);
            Assert.Less(calm.CenterAhead, 0f, "drops high up show further up the screen, so the box reaches nearer");
            Assert.That(calm.ScreenShare, Is.InRange(0.3f, 1f));

            // A wind to the right over the drop's life: start that far upwind (left), and cover more ground.
            M.SpawnBox windy = M.SpawnArea(v, aspect, pitch, 4f, 20f, 0f);
            Assert.AreEqual(-10f, windy.CenterRight, 1e-4f);
            Assert.AreEqual(calm.SizeRight + 20f, windy.SizeRight, 1e-3f);
            Assert.Less(windy.ScreenShare, calm.ScreenShare);
            M.SpawnBox windyLeft = M.SpawnArea(v, aspect, pitch, 4f, -20f, 0f);
            Assert.AreEqual(10f, windyLeft.CenterRight, 1e-4f);

            // Twice the zoom covers twice as far each way.
            M.SpawnBox wide = M.SpawnArea(2f * v, aspect, pitch, 0f, 0f, 0f);
            M.SpawnBox close = M.SpawnArea(v, aspect, pitch, 0f, 0f, 0f);
            Assert.AreEqual(2f * close.SizeRight, wide.SizeRight, 1e-3f);
            Assert.AreEqual(2f * close.SizeAhead, wide.SizeAhead, 1e-3f);
        }

        [Test]
        public void EmissionKeepsTheCountOnScreenWithinTheBudget()
        {
            Assert.AreEqual(0f, M.EmissionPerSecond(0, 0.5f, 1f, 3000));
            Assert.AreEqual(0f, M.EmissionPerSecond(100, 0.5f, 0f, 3000));
            // 1200 in view of a box the screen sees half of: 2400 alive, renewed every 2 s.
            Assert.AreEqual(1200f, M.EmissionPerSecond(1200, 0.5f, 2f, 3000), 1e-3f);
            // The budget holds however little of the box is in view.
            Assert.AreEqual(3000f / 2f, M.EmissionPerSecond(2400, 0.1f, 2f, 3000), 1e-3f);
            Assert.AreEqual(M.RainMaxParticles / 1f, M.EmissionPerSecond(M.RainOnScreenAtFull, 0f, 1f, M.RainMaxParticles), 1e-3f);
        }

        [Test]
        public void AChangeOfWeatherFadesInAndOut()
        {
            float fade = M.FadeSeconds(Kind.Rain);
            Assert.That(fade, Is.InRange(1f, 10f));
            float shown = 0f;
            shown = M.Ease(shown, 1f, 0.1f, fade);
            Assert.That(shown, Is.GreaterThan(0f).And.LessThan(0.1f), "no pop: one frame shows only a little of it");
            for (int i = 0; i < 1000; i++) shown = M.Ease(shown, 1f, 0.1f, fade);
            Assert.AreEqual(1f, shown, "and it arrives exactly");

            float half = M.Ease(1f, 0f, fade * 0.5f, fade);
            Assert.AreEqual(0.5f, half, 1e-5f, "it passes at the same pace");
            Assert.AreEqual(0f, M.Ease(0.01f, 0f, 1f, fade));
            Assert.AreEqual(0f, M.Ease(0.3f, float.NaN, 100f, fade), "a NaN rate reads as none");
            Assert.AreEqual(1f, M.Ease(0.3f, 5f, 100f, fade), "over 1 clamps");
            Assert.AreEqual(0.7f, M.Ease(0.2f, 0.7f, 0.1f, 0f), "no fade time jumps");
            Assert.Greater(M.FadeSeconds(Kind.Snow), M.FadeSeconds(Kind.Rain), "snow drifts in more slowly");
        }
    }

    /// <summary>Editor-only: needs the engine's shader lookup, so it sits apart from the pure tests above.</summary>
    public sealed class FallingWeatherShaderTests
    {
        [Test]
        public void ShaderIsFoundByName() =>
            Assert.IsNotNull(UnityEngine.Shader.Find(FallingWeather.ShaderName),
                "Resources/Shaders/FallingWeather.shader must compile and be findable.");
    }
}
