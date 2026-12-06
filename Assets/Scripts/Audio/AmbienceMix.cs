using UnityEngine;

namespace SimWorldHost.Audio
{
    /// <summary>How loud each bed should be, 0 to 1, before the player's volumes.</summary>
    public struct AmbienceLevels
    {
        public float Day;
        public float Night;
        public float Wind;
        public float Cold;
        public float Rain;
        public float Music;

        public float Get(LoopBed bed)
        {
            switch (bed)
            {
                case LoopBed.Day: return Day;
                case LoopBed.Night: return Night;
                case LoopBed.Wind: return Wind;
                case LoopBed.Cold: return Cold;
                case LoopBed.Rain: return Rain;
                default: return Music;
            }
        }
    }

    /// <summary>
    /// Chooses the ambience from what the player can see: the hour the light shows (birds by day, crickets on a
    /// warm night), the outdoor air (a hollow winter wind below freezing, no insects), the camera's height (wind
    /// rises and the ground-level life fades as the view pulls back), a storm, and rain when the core exposes
    /// weather (the director passes <c>GodViewSnapshot.AmbienceAt(tile).RainRate</c>, read every few seconds). Pure.
    /// </summary>
    public static class AmbienceMix
    {
        /// <summary>ViewSize at which the wind starts to rise, and at which it is full.</summary>
        public const float WindFromViewSize = 12f;
        public const float WindFullViewSize = 60f;

        /// <param name="loaded">A game is running; with none, only the music plays.</param>
        /// <param name="hour">The hour the light shows, 0 to 24.</param>
        /// <param name="outdoorCelsius">The open settlement's outdoor air, or NaN when unknown.</param>
        /// <param name="viewSize">The camera's ViewSize.</param>
        /// <param name="rain">How hard it is raining, 0 to 1.</param>
        /// <param name="storm">A storm condition is on (a flashstorm).</param>
        public static AmbienceLevels Compute(bool loaded, float hour, float outdoorCelsius, float viewSize, float rain,
            bool storm)
        {
            var levels = new AmbienceLevels { Music = loaded ? 1f : 0.6f };
            if (!loaded) return levels;

            float night = NightAmount(hour);
            bool known = !float.IsNaN(outdoorCelsius);
            float cold = known ? Mathf.Clamp01((5f - outdoorCelsius) / 10f) : 0f;
            float insects = known ? Mathf.Clamp01((outdoorCelsius - 4f) / 8f) : 1f;
            float height = Mathf.Clamp01((viewSize - WindFromViewSize) / (WindFullViewSize - WindFromViewSize));
            rain = Mathf.Clamp01(rain);
            float ground = 1f - 0.6f * height;

            levels.Day = (1f - night) * (1f - cold) * ground * (1f - 0.7f * rain) * 0.9f;
            levels.Night = night * insects * (1f - cold) * ground * (1f - 0.8f * rain);
            levels.Cold = cold * 0.8f;
            levels.Wind = Mathf.Clamp01(0.15f + 0.75f * height + (storm ? 0.4f : 0f)) * (1f - 0.5f * cold);
            levels.Rain = rain * (1f - 0.3f * height);
            return levels;
        }

        /// <summary>1 through the night (21h to 4h), 0 through the day (7h to 18h), eased across dawn and dusk.</summary>
        public static float NightAmount(float hour)
        {
            hour = Mathf.Repeat(hour, 24f);
            if (hour >= 7f && hour <= 18f) return 0f;
            if (hour >= 21f || hour <= 4f) return 1f;
            return hour < 7f ? Mathf.SmoothStep(1f, 0f, (hour - 4f) / 3f) : Mathf.SmoothStep(0f, 1f, (hour - 18f) / 3f);
        }
    }
}
