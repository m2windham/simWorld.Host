using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace SimWorldHost.UI
{
    /// <summary>What one press of a guarded button did (<see cref="ConfirmState.Press"/>).</summary>
    public enum ConfirmStep
    {
        /// <summary>Too soon after the button changed under the pointer: taken as the tail of a double-click.</summary>
        Ignored,

        /// <summary>The first press of an act that asks twice: the button now says "Confirm: ...".</summary>
        Armed,

        /// <summary>The act goes ahead.</summary>
        Act,
    }

    /// <summary>
    /// Ignores a press that lands within <see cref="Seconds"/> of the button changing what it does. A row that swaps
    /// Issue for Rescind, or Declare war for Make peace, in place under the pointer turns a double-click into one press
    /// of each: the second half lands on a button the player never read. Half a second covers the operating systems'
    /// usual double-click interval (Windows defaults to 500 ms) without making a deliberate second press wait.
    /// Pure: the caller passes the time, so it can be tested without a frame.
    /// </summary>
    public sealed class ClickGuard
    {
        public const float Seconds = 0.5f;

        private float _changedAt = float.NegativeInfinity;

        /// <summary>The button's meaning changed at <paramref name="now"/> (real seconds).</summary>
        public void Changed(float now) => _changedAt = now;

        /// <summary>Forgets the last change: the next press is taken whenever it comes.</summary>
        public void Clear() => _changedAt = float.NegativeInfinity;

        /// <summary>Whether a press at <paramref name="now"/> is a press of its own rather than a double-click's tail.</summary>
        public bool Accepts(float now) => now - _changedAt >= Seconds;
    }

    /// <summary>
    /// The two-press confirm behind <see cref="UiConfirm"/>, apart from anything Unity draws. An act that asks twice
    /// arms on the first press and acts on a second within <see cref="Window"/> real seconds; after that it disarms and
    /// the next press arms again. An act that does not ask twice acts on one press. Either way a press inside the
    /// <see cref="ClickGuard"/> of the last change is ignored, so a double-click arms but never confirms.
    ///
    /// <para/>This asks whether the player meant it, never whether it is wise: the act always goes ahead on the second
    /// press, and the core answers it as it would any other.
    /// </summary>
    public sealed class ConfirmState
    {
        /// <summary>How long the "Confirm" face stands: long enough to read a short line and move the pointer back,
        /// short enough that a confirm left armed is gone before the player comes back to the page for something else.</summary>
        public const float Window = 4f;

        private readonly ClickGuard _guard = new ClickGuard();
        private float _armedAt;

        /// <summary>Whether the act asks twice. Off: one press acts (the guard still applies).</summary>
        public bool AsksTwice { get; set; } = true;

        /// <summary>Whether the first press has been made and the second is awaited.</summary>
        public bool Armed { get; private set; }

        /// <summary>A press at <paramref name="now"/> (real seconds).</summary>
        public ConfirmStep Press(float now)
        {
            if (!_guard.Accepts(now)) return ConfirmStep.Ignored;
            if (AsksTwice && !(Armed && now - _armedAt <= Window))
            {
                Armed = true;
                _armedAt = now;
                _guard.Changed(now);
                return ConfirmStep.Armed;
            }
            Armed = false;
            // Acting changes the button too (the row re-reads the seam), so the guard starts again.
            _guard.Changed(now);
            return ConfirmStep.Act;
        }

        /// <summary>Disarms once <see cref="Window"/> has passed since arming. True exactly when this call disarmed.</summary>
        public bool Expire(float now)
        {
            if (!Armed || now - _armedAt <= Window) return false;
            Armed = false;
            return true;
        }

        /// <summary>Disarms at once (the page closed, or the button now stands for something else).</summary>
        public void Disarm() => Armed = false;

        /// <summary>The button changed what it does at <paramref name="now"/>; see <see cref="ClickGuard"/>.</summary>
        public void Changed(float now) => _guard.Changed(now);

        /// <summary>A deliberate press, past any guard: acts at once when armed or when the act asks once, otherwise
        /// arms. For a driver that stands for a player who read the button (a test, the soak).</summary>
        public ConfirmStep PressDeliberately(float now)
        {
            _guard.Clear();
            return Press(now);
        }
    }

    /// <summary>
    /// A two-press confirm on a <see cref="Button"/> for acts that are hard to undo (declaring war, sending a war
    /// party, a role for everyone, rescinding an edict, the era's path). The first press turns the label into
    /// "Confirm: what it does" on the danger fill for <see cref="ConfirmState.Window"/> real seconds; a second press
    /// within that time acts; otherwise the button returns to its own face. <see cref="Describe"/> with no confirm
    /// text makes it a one-press button that still ignores a double-click's tail (<see cref="ClickGuard"/>).
    ///
    /// <para/>The owning panel keeps setting the button's colours and label on each render and then calls
    /// <see cref="Describe"/>, which keeps the confirm face up while armed. Real seconds, not game time: a paused
    /// game still lets the player confirm, and a fast one does not snatch the confirm away.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class UiConfirm : MonoBehaviour
    {
        private readonly ConfirmState _state = new ConfirmState();
        private Button _button;
        private Image _fill;
        private TextMeshProUGUI _label;
        private UnityAction _act;
        private string _key;
        private string _idle = string.Empty;
        private string _confirm;
        private Color _idleFill;
        private Color _idleInk;
        private FontStyles _idleStyle;

        /// <summary>Real seconds, the clock every guard here reads (unscaled, as the answer lines' is).</summary>
        public static float Now => Time.unscaledTime;

        /// <summary>The confirm face's fill: the page's refusal red, a quarter darker, so it differs from a button that is
        /// red at rest (Declare war, Send) as well as from the accent ones. No danger role exists in <see cref="UiStyle"/>;
        /// this is the nearest, and parchment ink on it keeps the contrast of the red it darkens.</summary>
        public static Color ArmedFill
        {
            get
            {
                Color c = Color.Lerp(UiStyle.RoofTile, Color.black, 0.25f);
                c.a = 1f;
                return c;
            }
        }

        /// <summary>"Confirm: declare war".</summary>
        public static string ConfirmText(string what) => Strings.Format("confirm.prefix", what);

        /// <summary>Whether the first press has been made and the button shows its confirm face.</summary>
        public bool Armed => _state.Armed;

        /// <summary>The label as shown now.</summary>
        public string ShownLabel => _label != null ? _label.text : null;

        /// <summary>
        /// Puts the guard on <paramref name="button"/>, whose label is <paramref name="label"/>: its presses go through
        /// the confirm and <paramref name="act"/> runs when one acts. The button keeps no other listener of its own.
        /// </summary>
        public static UiConfirm Attach(Button button, TextMeshProUGUI label, UnityAction act)
        {
            UiConfirm confirm = button.gameObject.GetComponent<UiConfirm>();
            if (confirm == null) confirm = button.gameObject.AddComponent<UiConfirm>();
            confirm._button = button;
            confirm._fill = button.targetGraphic as Image;
            confirm._label = label;
            confirm._act = act;
            button.onClick.AddListener(confirm.Press);
            return confirm;
        }

        /// <summary>
        /// What the button stands for now. <paramref name="key"/> names its subject (the row's people, edict or
        /// town): a new subject disarms, since the confirm was for the old one. <paramref name="idleLabel"/> is its
        /// face; <paramref name="confirmLabel"/> the face after the first press, or null for an act that asks once.
        /// Call after setting the button's own colours: they are what the confirm face returns to.
        /// </summary>
        public void Describe(string key, string idleLabel, string confirmLabel)
        {
            if (key != _key)
            {
                // A button that now stands for something else (Issue turned Rescind in place) starts the guard; the
                // first description of a fresh button does not, so its first press is never swallowed.
                if (_key != null) _state.Changed(Now);
                _key = key;
                _state.Disarm();
            }
            _idle = idleLabel ?? string.Empty;
            _confirm = confirmLabel;
            _state.AsksTwice = confirmLabel != null;
            if (!_state.AsksTwice) _state.Disarm();
            Capture();
            if (_state.Armed) ShowArmed();
            else _label.text = _idle;
        }

        /// <summary>The button's press: arms, acts or is ignored, by the clock.</summary>
        public void Press() => Apply(_state.Press(Now));

        /// <summary>
        /// A player who has read the button presses it and, where it asks twice, confirms: the act goes ahead.
        /// For a driver (a test, the soak) that stands for that player; the guard against a double-click's tail
        /// does not apply to a deliberate press.
        /// </summary>
        public void PressAndConfirm()
        {
            if (Apply(_state.PressDeliberately(Now)) == ConfirmStep.Armed) Apply(_state.PressDeliberately(Now));
        }

        private ConfirmStep Apply(ConfirmStep step)
        {
            switch (step)
            {
                case ConfirmStep.Armed:
                    Capture();
                    ShowArmed();
                    break;
                case ConfirmStep.Act:
                    ShowIdle();
                    _act?.Invoke();
                    break;
            }
            return step;
        }

        private void Update()
        {
            if (_state.Expire(Now)) ShowIdle();
        }

        // A page closed with a confirm up: it is not up when the page comes back.
        private void OnDisable()
        {
            if (!_state.Armed) return;
            _state.Disarm();
            ShowIdle();
        }

        private void Capture()
        {
            if (_state.Armed) return;
            if (_fill != null) _idleFill = _fill.color;
            if (_label != null)
            {
                _idleInk = _label.color;
                _idleStyle = _label.fontStyle;
            }
        }

        private void ShowArmed()
        {
            if (_fill != null) _fill.color = ArmedFill;
            if (_label == null) return;
            _label.text = _confirm ?? _idle;
            _label.color = UiStyle.Plaster;
            _label.fontStyle = _idleStyle | FontStyles.Bold;
        }

        private void ShowIdle()
        {
            if (_label == null) return;
            if (_fill != null) _fill.color = _idleFill;
            _label.text = _idle;
            _label.color = _idleInk;
            _label.fontStyle = _idleStyle;
        }
    }
}
