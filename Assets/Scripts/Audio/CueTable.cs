namespace SimWorldHost.Audio
{
    /// <summary>The seven sounds the UI asks for, through <see cref="UiSound.Play"/>.</summary>
    public enum UiCue
    {
        Click = 0,
        Hover = 1,
        Open = 2,
        Close = 3,
        Confirm = 4,
        Refuse = 5,
        Tab = 6,
    }

    /// <summary>Every one-shot the game plays. The first seven are the <see cref="UiCue"/>s, in the same order,
    /// so a UI cue converts by a cast.</summary>
    public enum SoundCue
    {
        UiClick = 0,
        UiHover = 1,
        UiOpen = 2,
        UiClose = 3,
        UiConfirm = 4,
        UiRefuse = 5,
        UiTab = 6,

        LetterInfo,
        LetterChoice,
        LetterThreat,
        Raid,
        Death,
        Birth,
        EraReached,
        ResearchDone,
        Trader,
        Fire,
        BuildingDone,

        TimeFaster,
        TimeSlower,
        TimePause,
        TimeResume,
    }

    /// <summary>The ambience and music beds, each a seamless loop that always plays and is faded by level.</summary>
    public enum LoopBed
    {
        Day = 0,
        Night = 1,
        Wind = 2,
        Cold = 3,
        Rain = 4,
        Music = 5,
    }

    /// <summary>How one cue plays.</summary>
    public readonly struct CueSpec
    {
        public CueSpec(string clip, AudioBus bus, float gain, float minInterval, int priority, float pitchJitter = 0f,
            float duck = 1f)
        {
            Clip = clip;
            Bus = bus;
            Gain = gain;
            MinInterval = minInterval;
            Priority = priority;
            PitchJitter = pitchJitter;
            Duck = duck;
        }

        /// <summary>The clip's name under <c>Resources/SimWorldAudio</c>.</summary>
        public string Clip { get; }

        public AudioBus Bus { get; }

        /// <summary>Linear gain on top of the level the generator baked in.</summary>
        public float Gain { get; }

        /// <summary>Real seconds before the same cue may sound again; a repeat inside it is dropped.</summary>
        public float MinInterval { get; }

        /// <summary>Which cue wins when several arrive together or the voices run out. Higher wins.</summary>
        public int Priority { get; }

        /// <summary>A random pitch spread (± fraction) so a repeated click does not sound machined.</summary>
        public float PitchJitter { get; }

        /// <summary>What everything else (music, ambience, the other world sounds) is scaled to while this plays:
        /// 1 for no duck, 0.35 under the era fanfare.</summary>
        public float Duck { get; }
    }

    /// <summary>
    /// The one table of every cue and loop: clip, group, level, rate limit, priority. To add a cue, add it to
    /// <see cref="SoundCue"/>, give it a row here (the order must follow the enum; a test checks every row and
    /// every clip), and add its generator to <c>tools/audio/generate_sounds.py</c>.
    /// </summary>
    public static class CueTable
    {
        public const string ResourceFolder = "SimWorldAudio/";

        private static readonly CueSpec[] Cues =
        {
            new CueSpec("ui_click", AudioBus.UI, 1f, 0.04f, 5, 0.04f),
            new CueSpec("ui_hover", AudioBus.UI, 1f, 0.05f, 1, 0.06f),
            new CueSpec("ui_open", AudioBus.UI, 1f, 0.08f, 6, 0.02f),
            new CueSpec("ui_close", AudioBus.UI, 1f, 0.08f, 6, 0.02f),
            new CueSpec("ui_confirm", AudioBus.UI, 1f, 0.1f, 7),
            new CueSpec("ui_refuse", AudioBus.UI, 1f, 0.15f, 7),
            new CueSpec("ui_tab", AudioBus.UI, 1f, 0.06f, 5, 0.03f),

            new CueSpec("letter_info", AudioBus.World, 0.8f, 1.5f, 20),
            new CueSpec("letter_choice", AudioBus.World, 0.9f, 1f, 60),
            new CueSpec("letter_threat", AudioBus.World, 1f, 3f, 80, duck: 0.7f),
            new CueSpec("event_raid", AudioBus.World, 1f, 8f, 90, duck: 0.55f),
            new CueSpec("event_death", AudioBus.World, 0.9f, 2.5f, 70, duck: 0.75f),
            new CueSpec("event_birth", AudioBus.World, 0.85f, 2f, 40),
            new CueSpec("event_era", AudioBus.World, 1f, 10f, 100, duck: 0.35f),
            new CueSpec("event_research", AudioBus.World, 0.85f, 2f, 40),
            new CueSpec("event_trader", AudioBus.World, 0.85f, 6f, 45),
            new CueSpec("event_fire", AudioBus.World, 1f, 15f, 75, duck: 0.75f),
            new CueSpec("event_built", AudioBus.World, 0.8f, 3f, 30, 0.02f),

            new CueSpec("time_faster", AudioBus.UI, 1f, 0.05f, 4),
            new CueSpec("time_slower", AudioBus.UI, 1f, 0.05f, 4),
            new CueSpec("time_pause", AudioBus.UI, 1f, 0.05f, 4),
            new CueSpec("time_resume", AudioBus.UI, 1f, 0.05f, 4),
        };

        private static readonly CueSpec[] Loops =
        {
            new CueSpec("amb_day", AudioBus.Ambience, 1f, 0f, 0),
            new CueSpec("amb_night", AudioBus.Ambience, 1f, 0f, 0),
            new CueSpec("amb_wind", AudioBus.Ambience, 1f, 0f, 0),
            new CueSpec("amb_cold", AudioBus.Ambience, 1f, 0f, 0),
            new CueSpec("amb_rain", AudioBus.Ambience, 1f, 0f, 0),
            new CueSpec("music_pad", AudioBus.Music, 0.8f, 0f, 0),
        };

        public static int CueCount => Cues.Length;

        public static int LoopCount => Loops.Length;

        public static CueSpec For(SoundCue cue) => Cues[(int)cue];

        public static CueSpec For(LoopBed bed) => Loops[(int)bed];

        public static SoundCue Of(UiCue cue) => (SoundCue)(int)cue;

        /// <summary>The <c>Resources.Load</c> path of a clip name.</summary>
        public static string ResourcePath(string clip) => ResourceFolder + clip;
    }
}
