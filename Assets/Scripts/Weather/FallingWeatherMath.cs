using System;

namespace SimWorldHost
{
    /// <summary>
    /// The arithmetic of falling rain and snow, kept apart from <see cref="FallingWeather"/> so it can be tested
    /// without the Editor: how many drops a rate shows, how fast each falls, how far the wind carries it, how big it
    /// is drawn at a zoom, where the drops must start so they cover the screen, and how a change of weather eases.
    ///
    /// <para/><b>Real life is the reference</b> (the owner's rule when something looks awkward). Rain falls at its
    /// terminal speed, about 5 to 9 m/s for the 1 to 5 mm drops of real rain, and is seen as thin streaks because
    /// the eye (or a camera's shutter) smears a fast drop. Snow falls at about 1 m/s and sways as it goes. Both are
    /// carried sideways by the same air, at the wind's speed; the slant is the angle between that drift and the
    /// fall, so slow snow lies far over in a wind that only tips fast rain. Heavier weather is more drops, not
    /// bigger ones: the size of a drop never depends on the rate.
    ///
    /// <para/>The core gives the rates and the wind (<c>AmbienceView</c>): <c>RainRate</c> and <c>SnowRate</c> 0
    /// to 1 (a downpour or a blizzard is 1, gentle snow 0.5, foggy rain 0.7), <c>WindSpeed</c> with 1 for an
    /// ordinary day (gentle snow 0.8, rain 1.5, a thunderstorm 2.2, hard snow 2.5). It gives no wind direction, so
    /// <see cref="WindDirection"/> picks one per settlement.
    /// </summary>
    public static class FallingWeatherMath
    {
        public enum Kind { Rain = 0, Snow = 1 }

        // ---- What a rate shows ----

        /// <summary>Below this rate nothing falls: the tail of a weather fading out, not weather.</summary>
        public const float VisibleFromRate = 0.02f;

        /// <summary>Rain drops on screen at rate 1, a downpour. A light shower (0.1) shows a tenth of this.</summary>
        public const int RainOnScreenAtFull = 2400;

        /// <summary>Snowflakes on screen at rate 1, a blizzard. Flakes live longer and are larger dots, so fewer
        /// read as the same weight of weather.</summary>
        public const int SnowOnScreenAtFull = 1600;

        /// <summary>The most particles a system may hold, whatever the zoom or the wind asks: the frame-cost cap.</summary>
        public const int RainMaxParticles = 3000;

        public const int SnowMaxParticles = 2000;

        /// <summary>
        /// How many drops (or flakes) should be in view at <paramref name="rate"/>: none below
        /// <see cref="VisibleFromRate"/>, then in proportion to the rate up to the kind's full count at 1. Rates
        /// over 1 and NaN clamp. Proportional because the number of drops in the air is what a rain gauge's rate
        /// counts; the drops do not grow.
        /// </summary>
        public static int OnScreenCount(Kind kind, float rate)
        {
            if (!(rate >= VisibleFromRate)) return 0;   // also catches NaN
            float r = rate >= 1f ? 1f : rate;
            int full = kind == Kind.Rain ? RainOnScreenAtFull : SnowOnScreenAtFull;
            return (int)Math.Round(full * r);
        }

        // ---- How each falls ----

        /// <summary>Slowest and fastest fall in m/s. Rain: drizzle-sized to large drops near terminal speed.
        /// Snow: dry flakes to wet clumps.</summary>
        public static float MinFallSpeed(Kind kind) => kind == Kind.Rain ? 5.5f : 0.8f;

        public static float MaxFallSpeed(Kind kind) => kind == Kind.Rain ? 8.5f : 1.3f;

        /// <summary>m/s of sideways drift for a <c>WindSpeed</c> of 1: a light breeze, the ordinary day.</summary>
        public const float OrdinaryWindMetresPerSecond = 2f;

        /// <summary>
        /// The sideways speed in m/s the air gives a drop or flake: the core's wind times
        /// <see cref="OrdinaryWindMetresPerSecond"/> times the gust. The same for rain and snow (the air carries
        /// both); snow slants more only because it falls slower. Negative or NaN wind is calm.
        /// </summary>
        public static float WindDrift(float windSpeed, float gust)
        {
            if (!(windSpeed > 0f) || !(gust > 0f)) return 0f;
            return windSpeed * OrdinaryWindMetresPerSecond * gust;
        }

        /// <summary>Degrees from the vertical a drop of mean fall speed slants at in <paramref name="windSpeed"/>,
        /// with no gust: the number to compare with life (rain about 25 degrees in the core's Rain, snow nearly
        /// flat in a blizzard).</summary>
        public static float SlantDegrees(Kind kind, float windSpeed)
        {
            float fall = 0.5f * (MinFallSpeed(kind) + MaxFallSpeed(kind));
            return (float)(Math.Atan2(WindDrift(windSpeed, 1f), fall) * (180.0 / Math.PI));
        }

        /// <summary>
        /// The wind's swell and lull, a multiplier on the drift between 0.72 and 1.28, from the real-time clock.
        /// Two slow waves at unrelated rates, so it never beats in a visible rhythm. Not a random draw, so the same
        /// time gives the same gust.
        /// </summary>
        public static float Gust(float seconds) =>
            (float)(1.0 + 0.18 * Math.Sin(seconds * 0.37) + 0.10 * Math.Sin(seconds * 1.13 + 1.7));

        /// <summary>How far the gust may move the drift either way, for a test to hold <see cref="Gust"/> to.</summary>
        public const float GustReach = 0.28f;

        /// <summary>
        /// Which way the wind blows over the settlement on <paramref name="tile"/>, as a unit vector on the ground
        /// (x, z). The core has no wind direction, so each settlement gets a prevailing one from its tile: the same
        /// on every run and machine, and different between settlements. It is kept within
        /// <see cref="WindSpreadDegrees"/> of the screen's left-right axis (the camera's yaw is fixed), so the
        /// slant shows: a wind blowing straight into the screen would only make the rain look faster.
        /// (<paramref name="x"/>, <paramref name="z"/>) rather than a <c>Vector2</c>, so a test can run it outside
        /// the engine.
        /// </summary>
        public static void WindDirection(int tile, float cameraYawDegrees, out float x, out float z)
        {
            uint h = unchecked((uint)tile * 2654435761u);
            h ^= h >> 15;
            h = unchecked(h * 2246822519u);
            h ^= h >> 13;
            float spread = ((h & 0xFFFF) / 65535f * 2f - 1f) * WindSpreadDegrees;
            bool leftward = (h & 0x10000) != 0;
            float deg = cameraYawDegrees + spread + (leftward ? 180f : 0f);
            double rad = deg * (Math.PI / 180.0);
            // Rotating +X by a yaw about +Y (Unity's Quaternion.Euler(0, yaw, 0)) gives (cos, 0, -sin).
            x = (float)Math.Cos(rad);
            z = (float)-Math.Sin(rad);
        }

        /// <summary>How far from the screen's left-right axis the prevailing wind may point.</summary>
        public const float WindSpreadDegrees = 30f;

        // ---- How it is drawn at a zoom ----

        /// <summary>The ViewSize the sizes below are given for: the settlement band.</summary>
        public const float ReferenceViewSize = 12f;

        /// <summary>
        /// Metres per screen pixel grow with the ViewSize, so a drop's drawn size grows with it to stay the same
        /// number of pixels: a rain streak about 2 pixels wide (soft-edged, so it reads thinner) and a flake about 3,
        /// at every zoom (1080p). 1 at
        /// <see cref="ReferenceViewSize"/>.
        /// </summary>
        public static float PixelScale(float viewSize) => Math.Max(0.1f, viewSize) / ReferenceViewSize;

        /// <summary>A rain streak's width in metres at the reference zoom; its length is
        /// <see cref="RainLengthToWidth"/> times this. Wider than a real drop on purpose: a streak under two pixels
        /// wide shimmers as it crosses the pixel grid.</summary>
        public const float RainWidth = 0.045f;

        /// <summary>A streak's length over its width: 0.45 m at the reference zoom, the smear a 1/30 s glance gives
        /// a drop at 7 m/s and about 20 pixels at 1080p.</summary>
        public const float RainLengthToWidth = 10f;

        /// <summary>A snowflake's drawn diameter at the reference zoom.</summary>
        public const float SnowSize = 0.07f;

        /// <summary>Drawn size (rain: width) of a particle of <paramref name="kind"/> at <paramref name="viewSize"/>.</summary>
        public static float DrawnSize(Kind kind, float viewSize) =>
            (kind == Kind.Rain ? RainWidth : SnowSize) * PixelScale(viewSize);

        /// <summary>
        /// The weather's opacity at a zoom: full up to ViewSize 30, then thinning to 0.55 at 120 and beyond. From
        /// far off real rain is a faint haze over the land, not a curtain, and the far map is where the player reads
        /// the land.
        /// </summary>
        public static float ZoomAlpha(float viewSize)
        {
            float t = Clamp01((viewSize - 30f) / 90f);
            return 1f + (0.55f - 1f) * t;
        }

        /// <summary>
        /// How high above the ground the drops start, in metres. It grows with the zoom so a drop crosses a similar
        /// share of the screen at every zoom, and is held between bounds so a drop's life stays short (a change of
        /// weather clears within seconds). Rain 3 to 18 m, snow 2.5 to 9 m.
        /// </summary>
        public static float ColumnHeight(Kind kind, float viewSize) =>
            kind == Kind.Rain
                ? Clamp(0.35f * viewSize, 3f, 18f)
                : Clamp(0.25f * viewSize, 2.5f, 9f);

        /// <summary>Seconds a particle lives: long enough for the slowest to reach the ground. Faster ones pass
        /// under it and the shader hides them there.</summary>
        public static float Lifetime(Kind kind, float viewSize) => ColumnHeight(kind, viewSize) / MinFallSpeed(kind);

        // ---- Where drops start ----

        /// <summary>Extra room round the screen's footprint, so a small pan or a zoom does not show a bare edge.</summary>
        public const float FootprintMargin = 1.15f;

        /// <summary>
        /// The rectangle on the ground, in the camera's ground frame (right, ahead), that drops are emitted over,
        /// and the share of it the screen sees.
        /// </summary>
        public readonly struct SpawnBox
        {
            public SpawnBox(float centerRight, float centerAhead, float sizeRight, float sizeAhead, float screenShare)
            {
                CenterRight = centerRight;
                CenterAhead = centerAhead;
                SizeRight = sizeRight;
                SizeAhead = sizeAhead;
                ScreenShare = screenShare;
            }

            /// <summary>Offset of the box's centre from the camera's pivot, along the screen's right.</summary>
            public float CenterRight { get; }

            /// <summary>Offset along the ground direction the camera looks (up the screen).</summary>
            public float CenterAhead { get; }

            public float SizeRight { get; }

            public float SizeAhead { get; }

            /// <summary>The screen's ground footprint over the box's area, 0 to 1: the share of emitted drops in view.</summary>
            public float ScreenShare { get; }
        }

        /// <summary>
        /// Where to emit so the falling drops cover the screen. Under the orthographic camera at
        /// <paramref name="pitchDegrees"/>, the screen sees a ground rectangle 2·ViewSize·aspect wide and
        /// 2·ViewSize/sin(pitch) deep. A drop at height h shows where the ground h/tan(pitch) further ahead shows, and
        /// falls toward its own ground point, so the box reaches that much nearer the camera. The wind carries a drop
        /// by (<paramref name="driftRight"/>, <paramref name="driftAhead"/>) metres over its life, so the box
        /// reaches that much upwind. All of it with <see cref="FootprintMargin"/> on the screen's part.
        /// </summary>
        public static SpawnBox SpawnArea(float viewSize, float aspect, float pitchDegrees, float columnHeight,
            float driftRight, float driftAhead)
        {
            float v = Math.Max(0.1f, viewSize);
            float a = aspect > 0f ? aspect : 16f / 9f;
            double pitch = Clamp(pitchDegrees, 5f, 90f) * (Math.PI / 180.0);
            float width = 2f * v * a;
            float depth = (float)(2.0 * v / Math.Sin(pitch));
            float rise = (float)(Math.Max(0f, columnHeight) / Math.Tan(pitch));

            float sizeRight = width * FootprintMargin + Math.Abs(driftRight);
            float sizeAhead = depth * FootprintMargin + rise + Math.Abs(driftAhead);
            float centerRight = -0.5f * driftRight;
            float centerAhead = -0.5f * rise - 0.5f * driftAhead;
            float share = Clamp01(width * depth / (sizeRight * sizeAhead));
            return new SpawnBox(centerRight, centerAhead, sizeRight, sizeAhead, share);
        }

        /// <summary>
        /// Particles per second to emit so <paramref name="onScreen"/> are in view on average: the count alive over
        /// the whole box (on screen over <paramref name="screenShare"/>), capped at <paramref name="maxParticles"/>,
        /// renewed once per <paramref name="lifetime"/>. 0 when nothing should show.
        /// </summary>
        public static float EmissionPerSecond(int onScreen, float screenShare, float lifetime, int maxParticles)
        {
            if (onScreen <= 0 || !(lifetime > 0f)) return 0f;
            float share = screenShare > 0.01f ? screenShare : 0.01f;
            float alive = Math.Min(onScreen / share, maxParticles);
            return alive / lifetime;
        }

        // ---- A change of weather ----

        /// <summary>Seconds a rate takes to go from nothing to full (or back) on screen.</summary>
        public static float FadeSeconds(Kind kind) => kind == Kind.Rain ? 3f : 5f;

        /// <summary>
        /// One frame's step of the shown rate toward the core's: at most <paramref name="dt"/> over
        /// <paramref name="fadeSeconds"/> of the full range, so a shower comes on over a few seconds instead of
        /// popping in. Reaches the target exactly; NaN targets read as 0.
        /// </summary>
        public static float Ease(float current, float target, float dt, float fadeSeconds)
        {
            if (!(target >= 0f)) target = 0f;
            if (target > 1f) target = 1f;
            if (!(current >= 0f)) current = 0f;
            if (!(fadeSeconds > 0f)) return target;
            float step = Math.Max(0f, dt) / fadeSeconds;
            if (current < target) return Math.Min(target, current + step);
            return Math.Max(target, current - step);
        }

        // System.Math only: UnityEngine.Mathf will not load outside the engine, and this class is tested outside it.
        private static float Clamp(float v, float lo, float hi) => v < lo ? lo : v > hi ? hi : v;

        private static float Clamp01(float v) => Clamp(v, 0f, 1f);
    }
}
