using UnityEngine;

namespace SimWorldHost.Audio
{
    /// <summary>The five groups every sound is routed through. Master scales the other four.</summary>
    public enum AudioBus
    {
        Master = 0,
        Music = 1,
        Ambience = 2,
        World = 3,
        UI = 4,
    }

    /// <summary>
    /// The player's volume per group, kept per user in <c>PlayerPrefs</c> in the style of
    /// <see cref="SimWorldHost.UI.HostOptions"/>: host presentation only, never in a save. Read every frame by
    /// <see cref="AudioDirector"/>, so each value is cached after its first read rather than asked of PlayerPrefs.
    /// </summary>
    public static class AudioVolumes
    {
        public const int BusCount = 5;

        private static readonly string[] Keys =
        {
            "simworld.volume.master",
            "simworld.volume.music",
            "simworld.volume.ambience",
            "simworld.volume.world",
            "simworld.volume.ui",
        };

        /// <summary>Where each group starts for a player who never moved a slider. Music sits lowest: the pad
        /// is a placeholder bed, not a score.</summary>
        private static readonly float[] Defaults = { 0.8f, 0.35f, 0.7f, 0.85f, 0.7f };

        private static readonly float[] Cache = { float.NaN, float.NaN, float.NaN, float.NaN, float.NaN };

        public static string KeyFor(AudioBus bus) => Keys[(int)bus];

        public static float DefaultFor(AudioBus bus) => Defaults[(int)bus];

        /// <summary>The group's own setting, 0 to 1.</summary>
        public static float Get(AudioBus bus)
        {
            int i = (int)bus;
            if (float.IsNaN(Cache[i])) Cache[i] = Mathf.Clamp01(PlayerPrefs.GetFloat(Keys[i], Defaults[i]));
            return Cache[i];
        }

        /// <summary>Sets and saves the group's setting, clamped to 0 to 1.</summary>
        public static void Set(AudioBus bus, float value)
        {
            int i = (int)bus;
            Cache[i] = Mathf.Clamp01(value);
            PlayerPrefs.SetFloat(Keys[i], Cache[i]);
            PlayerPrefs.Save();
        }

        /// <summary>What a sound on <paramref name="bus"/> is scaled by: its group times Master (Master alone
        /// for Master).</summary>
        public static float Effective(AudioBus bus) =>
            bus == AudioBus.Master ? Get(AudioBus.Master) : Get(AudioBus.Master) * Get(bus);

        /// <summary>Forgets the cached values so the next read goes back to PlayerPrefs. For a test that writes
        /// the prefs behind the cache's back.</summary>
        public static void ForgetCache()
        {
            for (int i = 0; i < Cache.Length; i++) Cache[i] = float.NaN;
        }
    }
}
