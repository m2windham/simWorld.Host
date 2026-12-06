using SimWorldHost.Audio;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SimWorldHost.UI
{
    /// <summary>
    /// The UI's sounds, through the audio lane's <see cref="UiSound"/> (docs/audio.md). A plain button's click is held
    /// to the end of its frame (<see cref="Flush"/>, from <see cref="UiShell"/>'s LateUpdate) and dropped when the press
    /// had a more telling sound of its own that frame: a page opening or closing, a tab, a command the core took
    /// (<see cref="Answer"/>, Confirm) or refused with its reason (Refuse). So one press makes one sound.
    /// </summary>
    public static class UiCues
    {
        private static int _clickFrame = -1;
        private static int _cueFrame = -1;

        /// <summary>The last cue the UI played (a click once flushed), for tests.</summary>
        public static UiCue? Last { get; private set; }

        public static void Play(UiCue cue)
        {
            if (cue != UiCue.Hover) _cueFrame = Time.frameCount; // a hover never stands for a press
            Last = cue;
            UiSound.Play(cue);
        }

        /// <summary>A press of a plain button: a click, unless something else sounds this frame.</summary>
        public static void Click() => _clickFrame = Time.frameCount;

        /// <summary>A command's outcome: Confirm when the core did it, Refuse when it said why not.</summary>
        public static void Answer(bool done) => Play(done ? UiCue.Confirm : UiCue.Refuse);

        /// <summary>The end of a frame: the held click sounds unless a cue stood for it. Clears both marks.</summary>
        public static void Flush()
        {
            if (_clickFrame >= 0 && _cueFrame != _clickFrame)
            {
                Last = UiCue.Click;
                UiSound.Play(UiCue.Click);
            }
            _clickFrame = -1;
            _cueFrame = -1;
        }
    }

    /// <summary>
    /// The sound on one button (<see cref="UiStyle.CreateButton"/> adds it): a click on press and a hover tick on
    /// entering while it can be pressed. A call site can make it silent (the speed buttons, which the audio director
    /// already voices; the dock and ledger tabs, whose page change is the sound).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class UiButtonSound : MonoBehaviour, IPointerEnterHandler
    {
        [SerializeField] private bool _silent;
        private Selectable _selectable;

        public bool Silent => _silent;

        public void Silence() => _silent = true;

        private void Awake() => _selectable = GetComponent<Selectable>();

        public void Pressed()
        {
            if (!_silent) UiCues.Click();
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (_silent || (_selectable != null && !_selectable.IsInteractable())) return;
            UiCues.Play(UiCue.Hover);
        }
    }
}
