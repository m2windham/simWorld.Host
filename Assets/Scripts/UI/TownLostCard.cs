using System;
using System.Globalization;
using SimWorld.God.View;
using TMPro;
using UnityEngine;

namespace SimWorldHost.UI
{
    /// <summary>
    /// When to show the town-lost card: once for each loss. A town that is lost shows it the first time it is seen
    /// lost; a new game or a load of a town still standing re-arms it; a load of another lost town (another day or
    /// line) shows it again. Pure, so a test can step it.
    /// </summary>
    public sealed class TownLostWatch
    {
        private string _shown;

        /// <summary>Whether the card opens now, given this refresh's view.</summary>
        public bool Read(bool lost, int day, string line)
        {
            if (!lost)
            {
                _shown = null;
                return false;
            }
            string key = day.ToString(CultureInfo.InvariantCulture) + "|" + (line ?? string.Empty);
            if (key == _shown) return false;
            _shown = key;
            return true;
        }
    }

    /// <summary>
    /// The end of a town (<see cref="GodViewSnapshot.TownLost"/>): a calm card in the middle of the screen with the
    /// core's own line (<see cref="GodViewSnapshot.TownLostLine"/>) and the day, as RimWorld-likes, Banished and
    /// Frostpunk all end a run with a screen rather than leave an empty map running on. It pauses the clock and offers
    /// three ways on: keep watching the world as it is, load a save, or exit to the title. Shown once per loss
    /// (<see cref="TownLostWatch"/>), never over the title.
    /// </summary>
    public sealed class TownLostCard : MonoBehaviour
    {
        public const float Width = 440f;

        /// <summary>What the clock says while the card is up.</summary>
        public static string PauseForTownLost => Strings.Get("townLost.title");

        private readonly TownLostWatch _watch = new TownLostWatch();
        private GameObject _card;
        private TextMeshProUGUI _line;
        private TextMeshProUGUI _day;
        private TimeControls _time;
        private Action _loadSave;
        private Action _exitToTitle;

        /// <summary>Shows the story recap for a loss instead of this card; returns false when it could not (no recap),
        /// and the card shows as before.</summary>
        public Func<RunRecap, bool> ShowStory;

        public bool Open => _card != null && _card.activeSelf;
        public string ShownLine => Open ? _line.text : null;
        public string ShownDay => Open ? _day.text : null;

        /// <summary>"Day 214".</summary>
        public static string DayText(int day) => Strings.Format("recap.day", day.ToString(CultureInfo.InvariantCulture));

        /// <summary>The core's line, or a plain one if it gave none.</summary>
        public static string LineText(string line) => string.IsNullOrWhiteSpace(line) ? Strings.Get("townLost.noOneLeft") : line;

        public void Build(Transform parent, TimeControls time, Action loadSave, Action exitToTitle)
        {
            if (_card != null) return;
            _time = time;
            _loadSave = loadSave;
            _exitToTitle = exitToTitle;
            _card = UiModal.Create("TownLost", parent, Width, out RectTransform inner, veilAlpha: 0.35f);
            UiModal.Title(inner, Strings.Get("townLost.title"));
            _line = UiModal.Line(inner, "Line", UiStyle.Ink);
            _day = UiModal.Line(inner, "Day", UiStyle.MutedInk, UiStyle.SmallSize);
            RectTransform actions = UiModal.Actions(inner);
            UiModal.TextButton(actions, Strings.Get("recap.keepWatching"), 124f, false, Lever.KeepWatching, KeepWatching, Strings.Get("recap.keepWatchingTip"));
            UiModal.TextButton(actions, Strings.Get("recap.loadSave"), 110f, false, Lever.ShowGameMenu, LoadSave, Strings.Get("recap.loadSaveTip"));
            UiModal.TextButton(actions, Strings.Get("recap.exitToTitle"), 116f, true, Lever.ExitToTitle, ExitToTitle);
        }

        /// <summary>Reads this refresh's view; opens the card on a new loss, unless the title is up.</summary>
        public void Render(GodViewSnapshot snapshot, bool titleOpen)
        {
            if (snapshot == null || !snapshot.ContentLoaded) return;
            if (titleOpen)
            {
                // The backdrop is not the player's town; a loss there is no news. Re-armed for the next game.
                _watch.Read(false, 0, null);
                return;
            }
            if (_watch.Read(snapshot.TownLost, snapshot.TownLostDay, snapshot.TownLostLine))
            {
                // The story recap tells the loss in full where the core has one; this card is the fallback.
                if (ShowStory != null && ShowStory(snapshot.Recap)) return;
                Show(snapshot.TownLostLine, snapshot.TownLostDay);
            }
        }

        /// <summary>Opens the card with <paramref name="line"/> and <paramref name="day"/> and pauses (public for a test).</summary>
        public void Show(string line, int day)
        {
            _line.text = LineText(line);
            _day.text = DayText(day);
            _card.SetActive(true);
            UiCues.Play(Audio.UiCue.Open);
            if (_time != null) _time.Pause(PauseForTownLost);
        }

        /// <summary>Keep watching: closes the card and lets the clock run again (also Escape).</summary>
        public void KeepWatching()
        {
            Close();
            if (_time != null) _time.ResumeFrom(PauseForTownLost);
        }

        private void LoadSave()
        {
            KeepWatching();
            _loadSave?.Invoke();
        }

        private void ExitToTitle()
        {
            Close();
            if (_time != null) _time.ResumeFrom(PauseForTownLost);
            _exitToTitle?.Invoke();
        }

        public void Close()
        {
            if (_card != null && _card.activeSelf) _card.SetActive(false);
        }
    }
}
