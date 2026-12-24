using System.Globalization;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace SimWorldHost.UI
{
    /// <summary>
    /// Pause and five speeds. The whole of what this touches is one <see cref="ITickPacer"/>, which
    /// <see cref="SimHarness"/> implements: whether the host asks for ticks, and how many per second.
    /// Neither is simulation state, so the lever test is passed by construction. The core's own
    /// <c>TickManager.CurTimeSpeed</c> is deliberately not used: the harness drives
    /// <c>DoSingleTick</c> itself and never reads it, so setting it would change nothing the player sees.
    ///
    /// <para/>Speeds are multiples of the harness's own rate at bind time (30 ticks/s). The first three are
    /// the core's own ratio (<c>TickManager.TickRateMultiplier</c>: 1, 3, 6), but at 30 ticks/s speed 3 is a
    /// game day (60,000 ticks) every five and a half real minutes, far too slow for a god game. Speeds 4 and 5
    /// aim at a day a minute and a day every 20 seconds (1,000 and 3,000 ticks/s); a 20-person map ticks
    /// faster than that headless (see <c>TickRateProbe</c>), and when a frame cannot fit them the harness's
    /// frame budget slows the game, not the frame rate, and the state label shows the rate really reached.
    /// Choosing a speed while paused resumes, as RimWorld does. Keys: Space, 1-5 (handled by
    /// <see cref="UiShell"/>).
    /// </summary>
    public sealed class TimeControls : MonoBehaviour
    {
        public static readonly float[] SpeedMultipliers = { 1f, 3f, 6f, 1000f / 30f, 3000f / 30f };

        /// <summary>A speed button's tooltip: its key and how fast, against the first.</summary>
        public static string SpeedTip(int speed)
        {
            string key = "Speed " + (speed + 1).ToString(CultureInfo.InvariantCulture) + " (key " + (speed + 1).ToString(CultureInfo.InvariantCulture) + ")";
            return speed == 0 ? key + ": the normal pace." : key + ": about " + Mathf.RoundToInt(SpeedMultipliers[speed]).ToString(CultureInfo.InvariantCulture) + " times the normal pace.";
        }

        /// <summary>Below this share of the asked rate the label shows what the game really runs at.</summary>
        public const float BehindShare = 0.9f;

        private const float ButtonHeight = 24f;

        private ITickPacer _pacer;
        private float _baseRate;

        private TextMeshProUGUI _pauseLabel;
        private Image[] _speedFills;
        private TextMeshProUGUI[] _speedLabels;
        private TextMeshProUGUI _state;

        /// <summary>The state as the status bar shows it.</summary>
        public string StateLabel
        {
            get
            {
                if (_pacer == null) return string.Empty;
                if (_pacer.Paused) return PausedText(PauseReason);
                int speed = CurrentSpeed;
                string label = speed >= 0
                    ? "Speed " + (speed + 1).ToString(CultureInfo.InvariantCulture)
                    : "Fast";
                return label + BehindText(_pacer.TicksPerSecond, (_pacer as SimHarness)?.AchievedTicksPerSecond);
            }
        }

        /// <summary>The index into <see cref="SpeedMultipliers"/> the pacer is running at, or -1 for a rate
        /// set elsewhere (the inspector).</summary>
        public int CurrentSpeed
        {
            get
            {
                if (_pacer == null) return -1;
                for (int i = 0; i < SpeedMultipliers.Length; i++)
                {
                    if (Mathf.Approximately(_pacer.TicksPerSecond, _baseRate * SpeedMultipliers[i])) return i;
                }
                return -1;
            }
        }

        /// <summary>
        /// What is added to the label when the simulation is running behind the speed asked for: " (behind)".
        /// Empty while it keeps up, or with no reading. Words, not the share it reaches: a playtest read
        /// "Speed 5 (at 47%)" as developer text, and the bar has no room for a sentence about it.
        /// </summary>
        public static string BehindText(float asked, float? achieved)
        {
            if (!achieved.HasValue || asked <= 0f || achieved.Value <= 0f) return string.Empty;
            float share = achieved.Value / asked;
            if (share >= BehindShare) return string.Empty;
            return BehindMarker + "behind)";
        }

        /// <summary>How <see cref="BehindText"/> begins, so the narrow panel can cut it back off.</summary>
        public const string BehindMarker = " (";

        /// <summary>Read-back of the drawn state label, for tests.</summary>
        public string ShownState => _state != null ? _state.text : null;

        /// <summary>Builds the row inside this GameObject's rect. Idempotent.</summary>
        public void Build()
        {
            if (_state != null) return;

            // A run of small buttons in the clock card (SettlementStatusBar.ClockSlot): pause, then the five speeds.
            // The one in effect is filled with the accent; the rest are quiet on the dark card.
            Transform inner = transform;
            HorizontalLayoutGroup run = UiStyle.AddHorizontalRun(gameObject, 0f, UiStyle.Spacing);
            run.childAlignment = TextAnchor.MiddleRight;
            run.childForceExpandHeight = false;

            Button pause = UiStyle.CreateButton("Pause", inner, Quiet, UiStyle.CardInk, out _pauseLabel);
            _pauseLabel.fontSize = UiStyle.SmallSize;
            // A play or pause mark, as on any media player, where the art exists; the word otherwise.
            UiStyle.Size(pause.gameObject, UiArt.Icon(UiArt.Speed, "Pause", true) != null ? 30f : 64f, ButtonHeight);
            _pause = pause;
            UiLever.Tag(pause, Lever.Pause);
            pause.GetComponent<UiButtonSound>().Silence(); // the audio director voices pause and speed changes
            pause.onClick.AddListener(TogglePause);
            UiTip.Set(pause, PauseTip(false));
            _pauseFill = (Image)pause.targetGraphic;

            _speedFills = new Image[SpeedMultipliers.Length];
            _speedLabels = new TextMeshProUGUI[SpeedMultipliers.Length];
            for (int i = 0; i < SpeedMultipliers.Length; i++)
            {
                int speed = i; // captured per button
                Button button = UiStyle.CreateButton("Speed" + (i + 1), inner, Quiet, UiStyle.CardInk, out TextMeshProUGUI label);
                label.text = (i + 1).ToString(CultureInfo.InvariantCulture);
                label.fontSize = UiStyle.SmallSize;
                UiStyle.Size(button.gameObject, 26f, ButtonHeight);
                UiLever.Tag(button, Lever.TickRate);
                button.GetComponent<UiButtonSound>().Silence();
                button.onClick.AddListener(() => SetSpeed(speed));
                UiTip.Set(button, SpeedTip(i));
                _speedFills[i] = (Image)button.targetGraphic;
                _speedLabels[i] = label;
            }

            // The state is drawn by the clock beside the date (SettlementStatusBar.ShowTime); kept here, hidden, as
            // the read-back of the narrow form.
            _state = UiStyle.CreateText("State", inner, UiStyle.SmallSize, UiStyle.CardInk, FontStyles.Bold);
            _state.textWrappingMode = TextWrappingModes.NoWrap;
            _state.gameObject.SetActive(false);
        }

        /// <summary>An unselected button on a dark card: a faint lift of whatever the card is.</summary>
        private static readonly Color Quiet = new Color(1f, 1f, 1f, 0.10f);

        private Image _pauseFill;
        private Button _pause;

        /// <summary>The pause button's hover: what pressing it does now.</summary>
        public static string PauseTip(bool paused) => paused ? "Run the world (Space)." : "Pause the world (Space).";

        /// <summary>Attaches the pacer. Its current rate becomes speed 1.</summary>
        public void Bind(ITickPacer pacer)
        {
            Build();
            _pacer = pacer;
            _baseRate = pacer != null ? pacer.TicksPerSecond : 0f;
            gameObject.SetActive(pacer != null); // no pacer, no path: offer nothing
            Render();
        }

        /// <summary>Whether the pacer is paused; false with none.</summary>
        public bool Paused => _pacer != null && _pacer.Paused;

        /// <summary>Why the game paused itself ("a raid", "a decision waits", "the menu is open"), or null when the
        /// player paused it or it runs. A pause the game makes on its own was easy to miss and never said why (the
        /// review of 2026-12-22): Anno names its pause, and the clock here now does too.</summary>
        public string PauseReason
        {
            get => _pauseReason >= 0 && _pauseReason < Reasons.Count ? Reasons[_pauseReason] : null;
            private set
            {
                if (value == null) { _pauseReason = -1; return; }
                int i = Reasons.IndexOf(value);
                if (i < 0) { Reasons.Add(value); i = Reasons.Count - 1; }
                _pauseReason = i;
            }
        }

        // Held as an index, not a string: this component holds nothing but the pacer, UI and plain values (a test walks
        // its fields). The reasons are the shell's few constants.
        private int _pauseReason = -1;
        private static readonly System.Collections.Generic.List<string> Reasons = new System.Collections.Generic.List<string>();

        /// <summary>"Paused", or "Paused (a raid)". The bracket is the same marker the narrow slot cuts at
        /// (<see cref="BehindMarker"/>), so the time panel keeps "Paused" and the status bar carries the reason.</summary>
        public static string PausedText(string reason) =>
            string.IsNullOrEmpty(reason) ? "Paused" : "Paused" + BehindMarker + reason + ")";

        /// <summary>Pauses a running game (a decision arrived); does nothing when already paused.
        /// <paramref name="reason"/> is what the clock says the pause is for.</summary>
        public void Pause(string reason = null)
        {
            if (_pacer == null || _pacer.Paused) return;
            _pacer.Paused = true;
            PauseReason = reason;
            Render();
        }

        /// <summary>Resumes a game paused for <paramref name="reason"/>, and only that: a pause the player made
        /// since, or one for something else, stands. True when it resumed.</summary>
        public bool ResumeFrom(string reason)
        {
            if (_pacer == null || !_pacer.Paused || PauseReason != reason) return false;
            _pacer.Paused = false;
            PauseReason = null;
            Render();
            return true;
        }

        public void TogglePause()
        {
            if (_pacer == null) return;
            _pacer.Paused = !_pacer.Paused;
            PauseReason = null;
            Render();
        }

        /// <summary>Runs at <see cref="SpeedMultipliers"/>[<paramref name="speed"/>], resuming if paused.</summary>
        public void SetSpeed(int speed)
        {
            if (_pacer == null || speed < 0 || speed >= SpeedMultipliers.Length) return;
            _pacer.TicksPerSecond = _baseRate * SpeedMultipliers[speed];
            _pacer.Paused = false;
            PauseReason = null;
            Render();
        }

        /// <summary>Re-reads the pacer. Cheap; the shell calls it on each refresh in case the inspector
        /// changed the harness.</summary>
        public void Render()
        {
            if (_pacer == null) return;
            _pauseLabel.text = _pacer.Paused ? "Play" : "Pause";
            int current = _pacer.Paused ? -1 : CurrentSpeed;
            _pauseFill.color = _pacer.Paused ? UiStyle.Accent : Quiet;
            _pauseLabel.color = _pacer.Paused ? UiStyle.TimberDark : UiStyle.CardInk;
            // Paused, the button offers play (the clock beside it already says "Paused"); running, it offers pause.
            UiGlyph.Set(_pause, _pauseLabel, UiArt.Icon(UiArt.Speed, _pacer.Paused ? "Speed1" : "Pause", true), _pauseLabel.color);
            UiTip.Set(_pause, PauseTip(_pacer.Paused));
            for (int i = 0; i < _speedFills.Length; i++)
            {
                // The running speed is filled with the accent, dark ink on it (4.6:1 stone to 7.7:1 dusk).
                _speedFills[i].color = i == current ? UiStyle.Accent : Quiet;
                _speedLabels[i].color = i == current ? UiStyle.TimberDark : UiStyle.CardInk;
            }
            // The panel's slot is narrow: the state without "(behind)", which the status bar's own slot carries.
            string state = StateLabel;
            int behind = state.IndexOf(BehindMarker, System.StringComparison.Ordinal);
            _state.text = behind >= 0 ? state.Substring(0, behind) : state;
        }
    }
}
