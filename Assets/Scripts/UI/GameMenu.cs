using System.IO;
using SimWorld.God.View;
using UnityEngine;
using UnityEngine.UI;

namespace SimWorldHost.UI
{
    /// <summary>
    /// New game, save and load, one slot. Each button calls one <see cref="SimHarness"/> method, and the
    /// harness is where the core's own machinery is reached: <c>Game.NewGame</c> for a new game, and
    /// <c>Scribe</c> for persistence, which <c>Game.AutosaveDue</c>'s doc names as the host's job ("writing
    /// files is the host's business, not the core's"). None of them sets a value inside a running
    /// simulation; they replace or record the whole of one.
    ///
    /// <para/>What the harness reports (<see cref="SimHarness.Status"/>) is shown after each call: a
    /// loader's own problem text and a Scribe exception's own message reach the player as written.
    /// Keys: F5 save, F9 load (handled by <see cref="UiShell"/>). New game has no key: it discards the
    /// running world, and a stray key press should not.
    ///
    /// <para/><b>New game keeps the story's teller.</b> The storyteller and difficulty chosen on the Story
    /// screen (<see cref="StorytellerPanel"/>) are read before the old world goes and asked for again in the
    /// new one, through <see cref="GodCommands.SetStoryteller"/> and <see cref="GodCommands.SetDifficulty"/>;
    /// what the core answers is shown after the harness's own report.
    /// </summary>
    public sealed class GameMenu : MonoBehaviour
    {
        private const float ButtonHeight = 28f;

        private SimHarness _harness;
        private Text _feedback;
        private IsoCamera _camera;

        /// <summary>The one save slot, under the player's data folder.</summary>
        public static string SavePath => Path.Combine(Application.persistentDataPath, "simworld-save.xml");

        public string ShownFeedback => _feedback != null ? _feedback.text : null;

        /// <summary>The camera New game and Load put back on the settlers. The scene's own unless one is given.</summary>
        public IsoCamera Camera
        {
            get
            {
                if (_camera == null) _camera = FindAnyObjectByType<IsoCamera>();
                return _camera;
            }
            set { _camera = value; }
        }

        public void Build()
        {
            if (_feedback != null) return;

            RectTransform inner = UiStyle.DecoratePanel(gameObject, UiStyle.PanelFill, fitContent: true);
            UiStyle.AddVerticalStack(inner.gameObject, UiStyle.Padding * 0.5f, UiStyle.Spacing);

            RectTransform buttons = UiStyle.CreateRect("Buttons", inner);
            UiStyle.AddHorizontalRun(buttons.gameObject, UiStyle.Padding * 0.5f, UiStyle.Spacing);

            AddButton(buttons, "New game", 96f, UiStyle.Plank, UiStyle.Plaster, Lever.NewGame, NewGame);
            AddButton(buttons, "Save", 64f, UiStyle.Thatch, UiStyle.TimberDark, Lever.SaveGame, Save);
            AddButton(buttons, "Load", 64f, UiStyle.Thatch, UiStyle.TimberDark, Lever.LoadGame, Load);

            _feedback = UiStyle.CreateText("Feedback", inner, UiStyle.SmallSize, UiStyle.Ink, FontStyle.Italic);
            _feedback.gameObject.SetActive(false);
        }

        /// <summary>Attaches the harness. With none in the scene there is no path, so nothing is offered.</summary>
        public void Bind(SimHarness harness)
        {
            Build();
            _harness = harness;
            gameObject.SetActive(harness != null);
        }

        public void NewGame()
        {
            if (_harness == null) return;
            StorytellerView chosen = GodViewSnapshot.Capture().Storyteller;
            _harness.StartGame();
            if (!_harness.Running)
            {
                Show(false);
                return;
            }
            Reframe();
            Show(true);
            if (chosen.Current != null) Keep(GodCommands.SetStoryteller(chosen.Current.DefName));
            if (chosen.CurrentDifficulty != null) Keep(GodCommands.SetDifficulty(chosen.CurrentDifficulty.DefName));
        }

        /// <summary>Adds the core's answer to a carried-over choice to the feedback; "already" says nothing new.</summary>
        private void Keep(GodCommandResult result)
        {
            if (result.Outcome == GodCommandOutcome.NoChange) return;
            _feedback.text += " " + result.Reason;
            if (result.Outcome != GodCommandOutcome.Done) _feedback.color = UiStyle.RefusalInk;
        }

        public void Save()
        {
            if (_harness == null) return;
            Show(_harness.SaveGame(SavePath));
        }

        public void Load()
        {
            if (_harness == null) return;
            bool ok = _harness.LoadGame(SavePath);
            if (ok) Reframe();
            Show(ok);
        }

        /// <summary>A new or loaded world is not where the camera was looking: put it back on the settlers.</summary>
        private void Reframe()
        {
            IsoCamera camera = Camera;
            if (camera != null) camera.ReframeOnSettlement();
        }

        private void Show(bool ok)
        {
            _feedback.gameObject.SetActive(true);
            _feedback.text = _harness.Status;
            _feedback.color = ok ? UiStyle.Ink : UiStyle.RefusalInk;
        }

        private static void AddButton(Transform parent, string text, float width, Color fill, Color ink, Lever lever,
            UnityEngine.Events.UnityAction action)
        {
            Button button = UiStyle.CreateButton(text, parent, fill, ink, out Text label);
            label.text = text;
            UiStyle.Size(button.gameObject, width, ButtonHeight);
            UiLever.Tag(button, lever);
            button.onClick.AddListener(action);
        }
    }
}
