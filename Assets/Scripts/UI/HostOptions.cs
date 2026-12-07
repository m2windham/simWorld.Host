using UnityEngine;

namespace SimWorldHost.UI
{
    /// <summary>
    /// The player's own settings, kept per user in <c>PlayerPrefs</c>. Host presentation only: none of them is
    /// simulation state, and none is written into a save.
    /// </summary>
    public static class HostOptions
    {
        public const string PauseOnDecisionsKey = "simworld.pauseOnDecisions";

        /// <summary>Pause when a decision arrives (a question letter, a trader, a treaty that can now be
        /// signed). On unless the player turned it off.</summary>
        public static bool PauseOnDecisions
        {
            get => PlayerPrefs.GetInt(PauseOnDecisionsKey, 1) != 0;
            set
            {
                PlayerPrefs.SetInt(PauseOnDecisionsKey, value ? 1 : 0);
                PlayerPrefs.Save();
            }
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
        public static string ToggleText(string name, bool on) => name + ": " + (on ? "on" : "off");
    }
}
