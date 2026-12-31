using UnityEngine;

namespace SimWorldHost.UI
{
    /// <summary>
    /// The player's own settings, kept per user in <c>PlayerPrefs</c>. Host presentation only: none of them is
    /// simulation state, and none is written into a save.
    /// </summary>
    /// <summary>The kinds of news that can pause the game, each its own option (<see cref="HostOptions.PauseOn"/>).</summary>
    public enum PauseKind
    {
        /// <summary>A raid or other threat arriving (a <c>ThreatBig</c> or <c>ThreatSmall</c> letter).</summary>
        Raid,

        /// <summary>A question letter: a quest, a tribute demand, any other choice.</summary>
        Letter,

        Trader,
        Treaty,

        /// <summary>A research pick (the scholars choose for themselves within a day).</summary>
        Research,

        EraPath,
    }

    public static class HostOptions
    {
        /// <summary>The single "Pause on decisions" setting before 2026-12-07. Still read: a player who saved it keeps
        /// what it meant (see <see cref="PauseOn"/>).</summary>
        public const string PauseOnDecisionsKey = "simworld.pauseOnDecisions";

        /// <summary>Per kind: <c>simworld.pauseOn.Raid</c>, <c>simworld.pauseOn.Research</c>, ...</summary>
        public const string PauseOnKeyPrefix = "simworld.pauseOn.";

        public static string PauseKey(PauseKind kind) => PauseOnKeyPrefix + kind;

        /// <summary>What a kind does with no setting at all: everything pauses but a research pick, which the scholars
        /// make themselves within a day if the player does not (core C3); its card waits on the map instead.</summary>
        public static bool DefaultPause(PauseKind kind) => kind != PauseKind.Research;

        /// <summary>
        /// Whether a new decision of <paramref name="kind"/> pauses the game. The player's setting for that kind when
        /// there is one; otherwise the old single setting when the player saved one (it covered every kind, research
        /// picks included, so "on" still pauses for all of them and "off" for none); otherwise
        /// <see cref="DefaultPause"/>.
        /// </summary>
        public static bool PauseOn(PauseKind kind)
        {
            string key = PauseKey(kind);
            if (PlayerPrefs.HasKey(key)) return PlayerPrefs.GetInt(key) != 0;
            if (PlayerPrefs.HasKey(PauseOnDecisionsKey)) return PlayerPrefs.GetInt(PauseOnDecisionsKey) != 0;
            return DefaultPause(kind);
        }

        public static void SetPauseOn(PauseKind kind, bool on)
        {
            PlayerPrefs.SetInt(PauseKey(kind), on ? 1 : 0);
            PlayerPrefs.Save();
        }

        public const string FirstStepsDoneKey = "simworld.firstStepsDone";
        public const string GuideStepKey = "simworld.guideStep";

        /// <summary>The first-steps guide's step, 0-based (<see cref="FirstSteps"/>), so a player picks it up where they
        /// left it.</summary>
        public static int GuideStep
        {
            get => PlayerPrefs.GetInt(GuideStepKey, 0);
            set
            {
                PlayerPrefs.SetInt(GuideStepKey, value);
                PlayerPrefs.Save();
            }
        }

        /// <summary>The player closed the first-steps card (<see cref="FirstSteps"/>); it is not shown again.</summary>
        public static bool FirstStepsDone
        {
            get => PlayerPrefs.GetInt(FirstStepsDoneKey, 0) != 0;
            set
            {
                PlayerPrefs.SetInt(FirstStepsDoneKey, value ? 1 : 0);
                PlayerPrefs.Save();
            }
        }

        public const string HintsKey = "simworld.hints";
        public const string HintsSeenKey = "simworld.hintsSeen";

        /// <summary>The first-days hints (<see cref="FirstDaysHints"/>). On unless the player turned them off.</summary>
        public static bool Hints
        {
            get => PlayerPrefs.GetInt(HintsKey, 1) != 0;
            set
            {
                PlayerPrefs.SetInt(HintsKey, value ? 1 : 0);
                PlayerPrefs.Save();
            }
        }

        /// <summary>The hints already shown, one bit per <see cref="Hint"/>.</summary>
        public static int HintsSeen
        {
            get => PlayerPrefs.GetInt(HintsSeenKey, 0);
            set
            {
                PlayerPrefs.SetInt(HintsSeenKey, value);
                PlayerPrefs.Save();
            }
        }

        public const string DayNightKey = "simworld.dayNight";

        private static bool? _dayNight;

        /// <summary>Light follows the game's hour: dawn, day, dusk and a moonlit night (decided 2026-11-24).
        /// On unless the player turned it off; off is the fixed hour-14 daylight. Read every frame by
        /// <see cref="SimWorldHost.TimeOfDay"/>, so it is cached rather than asked of PlayerPrefs each time.</summary>
        public static bool DayNight
        {
            get => _dayNight ??= PlayerPrefs.GetInt(DayNightKey, 1) != 0;
            set
            {
                _dayNight = value;
                PlayerPrefs.SetInt(DayNightKey, value ? 1 : 0);
                PlayerPrefs.Save();
            }
        }

        /// <summary>What a two-state option's button says: "Pause on decisions: on".</summary>
        public static string ToggleText(string name, bool on) => Strings.Format(on ? "option.on" : "option.off", name);
    }
}
