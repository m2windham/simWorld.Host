using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SimWorldHost.UI
{
    /// <summary>
    /// Leaving a game: Exit to title and Quit from the game menu, and closing the window (Alt+F4, the window's X). With
    /// unsaved progress (<see cref="SimHarness.HasUnsavedProgress"/>) it asks first, as every game of the kind does:
    /// Save, Don't save, Cancel. Save writes to <see cref="GameMenu.LeaveSaveSlot"/> through the menu's own Save; a save
    /// that fails says so and leaves nothing.
    ///
    /// <para/><b>Closing the window</b> goes through <see cref="Application.wantsToQuit"/>: with unsaved progress the
    /// close is refused and the same question shown. Refusing happens before <see cref="Application.quitting"/>, which is
    /// where <see cref="QuitCrashWorkaround"/> does its work, so a quit that goes ahead still takes the workaround's path
    /// unchanged. A batch, verify, frame-cost or soak run is never asked (<see cref="QuitNeedsAsking"/>): those quit on
    /// their own, with nobody to answer.
    ///
    /// <para/>On the title there is nothing unsaved by definition: the world behind it is the backdrop.
    /// </summary>
    public sealed class SessionFlow : MonoBehaviour
    {
        public enum Destination
        {
            None,
            Title,
            Desktop,
        }

        /// <summary>What the clock says while the question is up.</summary>
        public static string PauseForLeave => Strings.Get("leave.pauseReason");

        public const float Width = 420f;

        private UiShell _shell;
        private GameObject _prompt;
        private TextMeshProUGUI _title;
        private TextMeshProUGUI _line;
        private TextMeshProUGUI _error;
        private Destination _pending;
        private bool _approved;
        private bool _hooked;

        /// <summary>Whether the question is up.</summary>
        public bool Asking => _prompt != null && _prompt.activeSelf;

        /// <summary>Where the player was going when asked.</summary>
        public Destination Pending => _pending;

        public string ShownQuestion => Asking ? _title.text : null;
        public string ShownSaveLine => Asking ? _line.text : null;
        public string ShownError => Asking && _error.gameObject.activeSelf ? _error.text : null;

        // ---- words ----

        public static string Question(Destination to) =>
            Strings.Get(to == Destination.Title ? "leave.askTitle" : "leave.askQuit");

        /// <summary>Where Save writes: "Saves to Slot 2." or, over a save, "Saves to Slot 2 (replaces today 14:32).".</summary>
        public static string SaveLine(string slotName, string savedWhen) =>
            string.IsNullOrEmpty(savedWhen) ? Strings.Format("leave.savesTo", slotName) : Strings.Format("leave.savesOver", slotName, savedWhen);

        /// <summary>
        /// Whether a quit in this process may stop to ask: never in batch mode, a measured run (<c>-verify</c>,
        /// <c>-framecost</c>) or a soak (<c>-soak</c>), which all quit on their own with nobody to answer.
        /// </summary>
        public static bool QuitNeedsAsking(bool batch, string[] args)
        {
            if (batch || SimHarness.IsMeasuredRun(args)) return false;
            if (args != null) foreach (string a in args) if (a == "-soak" || a == "-soak-quit") return false;
            return true;
        }

        // ---- building ----

        public void Build(UiShell shell, Transform parent)
        {
            if (_prompt != null) return;
            _shell = shell;
            _prompt = UiModal.Create("LeavePrompt", parent, Width, out RectTransform inner);
            _title = UiModal.Title(inner, Question(Destination.Desktop));
            _line = UiModal.Line(inner, "SaveTo", UiStyle.MutedInk, UiStyle.SmallSize);
            _error = UiModal.Line(inner, "Error", UiStyle.RefusalInk, UiStyle.SmallSize);
            _error.gameObject.SetActive(false);
            RectTransform actions = UiModal.Actions(inner);
            UiModal.TextButton(actions, Strings.Get("menu.save"), 96f, true, Lever.SaveAndLeave, SaveAndLeave);
            UiModal.TextButton(actions, Strings.Get("leave.dontSave"), 110f, false, Lever.LeaveWithoutSaving, LeaveWithoutSaving,
                Strings.Get("leave.dontSaveTip"));
            UiModal.TextButton(actions, Strings.Get("menu.cancel"), 90f, false, Lever.CancelLeave, CancelLeave, Strings.Get("leave.cancelTip"));
        }

        private void Start()
        {
            if (!Application.isPlaying || _hooked) return;
            Application.wantsToQuit += WantsToQuit;
            _hooked = true;
        }

        private void OnDestroy()
        {
            if (_hooked) Application.wantsToQuit -= WantsToQuit;
            _hooked = false;
        }

        private SimHarness Harness => _shell != null && _shell.Menu != null ? _shell.Menu.Harness : null;

        /// <summary>Whether leaving now would lose something: a game is running, it is not the title's backdrop, and its
        /// clock has run since it was last saved, loaded or started.</summary>
        public bool HasUnsaved
        {
            get
            {
                SimHarness harness = Harness;
                return harness != null && _shell != null && !_shell.TitleOpen && harness.HasUnsavedProgress;
            }
        }

        // ---- leaving ----

        /// <summary>Exit to title (the game menu's button, the town-lost card's): asks first when there is unsaved progress.</summary>
        public void ExitToTitle() => Leave(Destination.Title);

        /// <summary>Quit (the game menu's button): asks first when there is unsaved progress.</summary>
        public void Quit() => Leave(Destination.Desktop);

        private void Leave(Destination to)
        {
            if (!HasUnsaved)
            {
                Go(to);
                return;
            }
            _pending = to;
            Ask();
        }

        private void Ask()
        {
            GameMenu menu = _shell.Menu;
            int slot = menu.LeaveSaveSlot();
            _title.text = Question(_pending);
            _line.text = SaveLine(GameMenu.SlotName(slot), menu.SavedWhen(slot));
            _error.gameObject.SetActive(false);
            if (!_prompt.activeSelf)
            {
                _prompt.SetActive(true);
                UiCues.Play(Audio.UiCue.Open);
            }
            if (_shell.TimeControls != null) _shell.TimeControls.Pause(PauseForLeave);
        }

        /// <summary>Save: writes the game to <see cref="GameMenu.LeaveSaveSlot"/>, then leaves. A failed save stays here
        /// and says why.</summary>
        public void SaveAndLeave()
        {
            if (_pending == Destination.None || _shell == null) return;
            GameMenu menu = _shell.Menu;
            SimHarness harness = Harness;
            menu.ChooseSlot(menu.LeaveSaveSlot());
            menu.Save();
            if (harness == null || harness.HasUnsavedProgress)
            {
                _error.text = harness != null ? harness.Status : Strings.Get("leave.saveFailed");
                _error.gameObject.SetActive(true);
                return;
            }
            Go(_pending);
        }

        /// <summary>Don't save: leaves; progress since the last save is lost.</summary>
        public void LeaveWithoutSaving()
        {
            if (_pending == Destination.None) return;
            Go(_pending);
        }

        /// <summary>Cancel (and Escape): back to the game as it was.</summary>
        public void CancelLeave()
        {
            _pending = Destination.None;
            Hide();
            if (_shell != null && _shell.TimeControls != null) _shell.TimeControls.ResumeFrom(PauseForLeave);
        }

        private void Hide()
        {
            if (_prompt != null && _prompt.activeSelf)
            {
                _prompt.SetActive(false);
                UiCues.Play(Audio.UiCue.Close);
            }
        }

        private void Go(Destination to)
        {
            _pending = Destination.None;
            Hide();
            if (_shell != null && _shell.TimeControls != null) _shell.TimeControls.ResumeFrom(PauseForLeave);
            if (to == Destination.Title)
            {
                _shell.SetMenuOpen(false);
                _shell.ShowTitle();
                return;
            }
            _approved = true;
            TitleScreen.Quit();
        }

        // The window's close button, Alt+F4, or Application.Quit from anywhere.
        private bool WantsToQuit()
        {
            if (_approved || !QuitNeedsAsking(Application.isBatchMode, Environment.GetCommandLineArgs()) || !HasUnsaved) return true;
            if (_shell != null) _shell.SetMenuOpen(false);
            _pending = Destination.Desktop;
            Ask();
            return false;
        }
    }
}
