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

        /// <summary>What a two-state option's button says: "Pause on decisions: on".</summary>
        public static string ToggleText(string name, bool on) => name + ": " + (on ? "on" : "off");
    }
}
