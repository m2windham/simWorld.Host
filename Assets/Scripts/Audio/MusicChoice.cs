using System;

namespace SimWorldHost.Audio
{
    /// <summary>The music the game can play, one generated loop each (see <see cref="MusicTracks"/>).</summary>
    public enum MusicTrack
    {
        /// <summary>No game running: the menu. The old placeholder pad.</summary>
        Title = 0,

        /// <summary>A calm day, first voice: D major, plucked string and kalimba.</summary>
        DayA = 1,

        /// <summary>A calm day, second voice: a G major waltz with flute, so the ear does not tire of one.</summary>
        DayB = 2,

        /// <summary>Night, as the light shows it.</summary>
        Night = 3,

        /// <summary>Winter and hard times: hard frost, a cold snap or a drought, people starving, the town lost.</summary>
        HardTimes = 4,

        /// <summary>Danger near: a raid or a beast pack just in, a war party sighted, fire in the town.</summary>
        Tension = 5,

        /// <summary>An age reached, the great work raised.</summary>
        Celebration = 6,
    }

    /// <summary>How one track plays: its clip under <c>Resources/SimWorldAudio</c> and its level on the Music group.</summary>
    public readonly struct MusicTrackSpec
    {
        public MusicTrackSpec(string clip, float gain)
        {
            Clip = clip;
            Gain = gain;
        }

        public string Clip { get; }

        /// <summary>Linear gain on top of the clip's own level. The generated loops are made at matched loudness
        /// (tools/audio/generate_music.py) and imported without Normalize; the title pad is a Normalize import
        /// about 4 dB hotter, so it is turned down to sit with them.</summary>
        public float Gain { get; }
    }

    /// <summary>The track table, in <see cref="MusicTrack"/> order.</summary>
    public static class MusicTracks
    {
        private static readonly MusicTrackSpec[] Specs =
        {
            new MusicTrackSpec("music_pad", 0.5f),
            new MusicTrackSpec("music_day_a", 0.85f),
            new MusicTrackSpec("music_day_b", 0.85f),
            new MusicTrackSpec("music_night", 0.85f),
            new MusicTrackSpec("music_winter", 0.85f),
            new MusicTrackSpec("music_tension", 0.85f),
            new MusicTrackSpec("music_celebration", 0.85f),
        };

        public static int Count => Specs.Length;

        public static MusicTrackSpec For(MusicTrack track) => Specs[(int)track];
    }

    /// <summary>What the music is chosen from, at one look. Filled by <see cref="MusicDirector"/> from the god
    /// snapshot the UI shell already took (through <see cref="MusicFacts"/>) and from the hour the light shows; by
    /// hand in a test.</summary>
    public struct MusicSituation
    {
        /// <summary>A game is running. Without one, the title music plays.</summary>
        public bool Loaded;

        /// <summary>The town has no one left (<c>GodViewSnapshot.TownLost</c>).</summary>
        public bool TownLost;

        /// <summary>How much night the light shows, 0 by day to 1 at night (<see cref="AmbienceMix.NightAmount"/>
        /// of the light's hour, so with day and night turned off it stays day, as the ambience does).</summary>
        public float Night;

        /// <summary>The open settlement's outdoor air in Celsius, or NaN at civilization scope.</summary>
        public float OutdoorCelsius;

        /// <summary>Hard times the god view names: a cold snap or a drought over the land, people starving.</summary>
        public bool Hardship;

        /// <summary>Danger near right now (<see cref="MusicFacts.Danger"/>).</summary>
        public bool Danger;

        /// <summary>Something worth a celebration happened since the last look (<see cref="MusicFacts.Celebrates"/>).
        /// An edge, not a level: true on one look only.</summary>
        public bool Celebrate;
    }

    /// <summary>
    /// Which track should play, as a small state machine with hysteresis so the music follows the game without
    /// flapping. Pure: no Unity, the clock passed in, so it is tested step by step.
    ///
    /// <para/><b>The order.</b> No game: the title. The town lost: hard times. Danger: tension. A celebration
    /// for <see cref="CelebrationSeconds"/> after an age or the great work. Then hard times (below freezing
    /// outdoors, a cold snap, a drought, starving), night, and day, alternating its two voices.
    ///
    /// <para/><b>Holding.</b> A calm change (day to night, winter's end, the danger over) waits until the
    /// playing track has had <see cref="MinHoldSeconds"/>, and night and frost each have a band rather than a line
    /// (<see cref="NightOn"/>/<see cref="NightOff"/>, <see cref="FrostOnCelsius"/>/<see cref="FrostOffCelsius"/>), so
    /// dusk or a thermometer at zero does not toggle it. Danger and celebration cut in once the playing track has had
    /// <see cref="UrgentGapSeconds"/>, because a raid that waits 45 s for its music has missed it. Tension holds until
    /// the danger has been gone <see cref="DangerReleaseSeconds"/>: a raid read between two looks as there, gone,
    /// there must not drop the drums. None of these numbers is sourced; they are a first ear's guess, pinned by tests
    /// as bands rather than values, for the owner to tune by listening.
    /// </summary>
    public sealed class MusicChoice
    {
        public const float MinHoldSeconds = 45f;
        public const float UrgentGapSeconds = 6f;
        public const float DangerReleaseSeconds = 20f;
        public const float CelebrationSeconds = 64f;

        /// <summary>A day voice plays this long (about two passes of its loop) before the other takes over.</summary>
        public const float DayVoiceSeconds = 140f;

        public const float NightOn = 0.65f;
        public const float NightOff = 0.35f;
        public const float FrostOnCelsius = 0f;
        public const float FrostOffCelsius = 4f;

        private bool _night;
        private bool _frost;
        private float _lastDanger = float.NegativeInfinity;
        private float _celebrateUntil = float.NegativeInfinity;
        private MusicTrack _nextDay = MusicTrack.DayA;

        /// <summary>The track playing now. Starts at the title.</summary>
        public MusicTrack Current { get; private set; } = MusicTrack.Title;

        /// <summary>When <see cref="Current"/> started, on the clock passed to <see cref="Step"/>.</summary>
        public float StartedAt { get; private set; }

        /// <summary>The track before <see cref="Current"/>, for the crossfade's length.</summary>
        public MusicTrack Previous { get; private set; } = MusicTrack.Title;

        /// <summary>Reads one look and returns the track that should be playing; true in <paramref name="changed"/>
        /// when that is a change from the last step.</summary>
        public MusicTrack Step(in MusicSituation s, float now, out bool changed)
        {
            MusicTrack mood = Mood(s, now);
            changed = false;
            float held = now - StartedAt;

            if (mood == Current)
            {
                if (IsDay(Current) && held >= DayVoiceSeconds) return Switch(Other(Current), now, out changed);
                return Current;
            }

            bool urgent = mood == MusicTrack.Title || Current == MusicTrack.Title || mood == MusicTrack.Tension
                || mood == MusicTrack.Celebration || (mood == MusicTrack.HardTimes && s.TownLost);
            float needed = Current == MusicTrack.Title || mood == MusicTrack.Title ? 0f : urgent ? UrgentGapSeconds : MinHoldSeconds;
            if (held < needed) return Current;
            if (IsDay(mood)) mood = _nextDay;
            return Switch(mood, now, out changed);
        }

        /// <summary>The track this look asks for, before any holding; updates the latches.</summary>
        private MusicTrack Mood(in MusicSituation s, float now)
        {
            if (!s.Loaded)
            {
                _celebrateUntil = float.NegativeInfinity;
                _lastDanger = float.NegativeInfinity;
                return MusicTrack.Title;
            }

            if (s.Night >= NightOn) _night = true;
            else if (s.Night <= NightOff) _night = false;

            if (float.IsNaN(s.OutdoorCelsius)) _frost = false;
            else if (s.OutdoorCelsius <= FrostOnCelsius) _frost = true;
            else if (s.OutdoorCelsius >= FrostOffCelsius) _frost = false;

            if (s.Danger) _lastDanger = now;
            if (s.Celebrate) _celebrateUntil = now + CelebrationSeconds;

            if (s.TownLost) return MusicTrack.HardTimes;
            bool dangerHeld = now - _lastDanger < DangerReleaseSeconds;
            if (s.Danger || dangerHeld) return MusicTrack.Tension;
            if (now < _celebrateUntil) return MusicTrack.Celebration;
            if (_frost || s.Hardship) return MusicTrack.HardTimes;
            if (_night) return MusicTrack.Night;
            return IsDay(Current) ? Current : _nextDay;
        }

        private MusicTrack Switch(MusicTrack to, float now, out bool changed)
        {
            changed = to != Current;
            if (!changed) return Current;
            Previous = Current;
            Current = to;
            StartedAt = now;
            if (IsDay(to)) _nextDay = Other(to);
            return to;
        }

        public static bool IsDay(MusicTrack track) => track == MusicTrack.DayA || track == MusicTrack.DayB;

        private static MusicTrack Other(MusicTrack day) => day == MusicTrack.DayA ? MusicTrack.DayB : MusicTrack.DayA;

        /// <summary>How long the crossfade into <paramref name="to"/> takes: quick into danger, slow between calm
        /// moods, a medium fade to and from the menu.</summary>
        public static float FadeSeconds(MusicTrack from, MusicTrack to)
        {
            if (to == MusicTrack.Tension) return 2f;
            if (to == MusicTrack.Celebration) return 2.5f;
            if (from == MusicTrack.Title || to == MusicTrack.Title) return 3f;
            return 6f;
        }

        /// <summary>The two levels of an equal-power crossfade at progress <paramref name="t"/> (0 to 1): the
        /// outgoing track's and the incoming one's. Their squares sum to 1, so the loudness holds through the fade.</summary>
        public static void CrossfadeLevels(float t, out float outgoing, out float incoming)
        {
            t = Math.Max(0f, Math.Min(1f, t));
            outgoing = (float)Math.Cos(t * Math.PI * 0.5);
            incoming = (float)Math.Sin(t * Math.PI * 0.5);
        }
    }
}
