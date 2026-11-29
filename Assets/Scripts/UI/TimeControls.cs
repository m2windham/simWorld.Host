using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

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

        /// <summary>Below this share of the asked rate the label shows what the game really runs at.</summary>
        public const float BehindShare = 0.9f;

        private const float ButtonHeight = 28f;

        private ITickPacer _pacer;
        private float _baseRate;

        private Text _pauseLabel;
        private Image[] _speedFills;
        private Text[] _speedLabels;
        private Text _state;

        /// <summary>The state as the status bar shows it.</summary>
        public string StateLabel
        {
            get
            {
                if (_pacer == null) return string.Empty;
                if (_pacer.Paused) return "Paused";
                int speed = CurrentSpeed;
                string label = speed >= 0
                    ? "Speed " + (speed + 1).ToString(CultureInfo.InvariantCulture)
                    : _pacer.TicksPerSecond.ToString("0", CultureInfo.InvariantCulture) + " ticks/s";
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

            RectTransform inner = UiStyle.DecoratePanel(gameObject, UiStyle.PanelFill, fitContent: true);
            HorizontalLayoutGroup run = UiStyle.AddHorizontalRun(inner.gameObject, UiStyle.Padding, UiStyle.Spacing);
            int pad = Mathf.RoundToInt(UiStyle.Padding * 0.5f);
            run.padding = new RectOffset(Mathf.RoundToInt(UiStyle.Padding), Mathf.RoundToInt(UiStyle.Padding), pad, pad);

            Button pause = UiStyle.CreateButton("Pause", inner, UiStyle.Plank, UiStyle.Plaster, out _pauseLabel);
            UiStyle.Size(pause.gameObject, 64f, ButtonHeight);
            UiLever.Tag(pause, Lever.Pause);
            pause.onClick.AddListener(TogglePause);

            _speedFills = new Image[SpeedMultipliers.Length];
            _speedLabels = new Text[SpeedMultipliers.Length];
            for (int i = 0; i < SpeedMultipliers.Length; i++)
            {
                int speed = i; // captured per button
                Button button = UiStyle.CreateButton("Speed" + (i + 1), inner, UiStyle.Thatch, UiStyle.TimberDark, out Text label);
                label.text = (i + 1).ToString(CultureInfo.InvariantCulture);
                UiStyle.Size(button.gameObject, 26f, ButtonHeight);
                UiLever.Tag(button, Lever.TickRate);
                button.onClick.AddListener(() => SetSpeed(speed));
                _speedFills[i] = (Image)button.targetGraphic;
                _speedLabels[i] = label;
            }

            // Small type, one line: at body size "Speed 5" and "Paused" wrapped in this slot and lost their second
            // line ("Speed", "Pause"). The slot cannot grow: the alerts strip starts where this panel ends.
            _state = UiStyle.CreateText("State", inner, UiStyle.SmallSize, UiStyle.Ink, FontStyle.Bold);
            _state.horizontalOverflow = HorizontalWrapMode.Overflow;
            _state.verticalOverflow = VerticalWrapMode.Truncate;
            UiStyle.Size(_state.gameObject, 64f, ButtonHeight);
        }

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

        /// <summary>Pauses a running game (a decision arrived); does nothing when already paused.</summary>
        public void Pause()
        {
            if (_pacer == null || _pacer.Paused) return;
            _pacer.Paused = true;
            Render();
        }

        public void TogglePause()
        {
            if (_pacer == null) return;
            _pacer.Paused = !_pacer.Paused;
            Render();
        }

        /// <summary>Runs at <see cref="SpeedMultipliers"/>[<paramref name="speed"/>], resuming if paused.</summary>
        public void SetSpeed(int speed)
        {
            if (_pacer == null || speed < 0 || speed >= SpeedMultipliers.Length) return;
            _pacer.TicksPerSecond = _baseRate * SpeedMultipliers[speed];
            _pacer.Paused = false;
            Render();
        }

        /// <summary>Re-reads the pacer. Cheap; the shell calls it on each refresh in case the inspector
        /// changed the harness.</summary>
        public void Render()
        {
            if (_pacer == null) return;
            _pauseLabel.text = _pacer.Paused ? "Play" : "Pause";
            int current = _pacer.Paused ? -1 : CurrentSpeed;
            for (int i = 0; i < _speedFills.Length; i++)
            {
                // The running speed is the dark button: plaster on plank is 5.02:1, where timber on copper
                // would be 3.57:1, under AA at this size.
                _speedFills[i].color = i == current ? UiStyle.Plank : UiStyle.Thatch;
                _speedLabels[i].color = i == current ? UiStyle.Plaster : UiStyle.TimberDark;
            }
            // The panel's slot is narrow: the state without "(behind)", which the status bar's own slot carries.
            string state = StateLabel;
            int behind = state.IndexOf(BehindMarker, System.StringComparison.Ordinal);
            _state.text = behind >= 0 ? state.Substring(0, behind) : state;
        }
    }
}
