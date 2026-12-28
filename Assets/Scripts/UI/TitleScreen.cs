using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SimWorldHost.UI
{
    /// <summary>
    /// The title: the game's name and six buttons in a card at the left (Continue, New world, Load, Options, Credits, Quit)
    /// over the world the harness generated at start, which the camera circles slowly while it waits. Shown once, at
    /// the start of play; the shell hides its own furniture under it and pauses the world. Every button is one of the
    /// game menu's own levers (the menu's Load, its setup box, the menu window), so the title adds no path of its own
    /// beyond Credits and Quit. The build's version shows in the lower left. The shell closes it when a world is started
    /// or loaded.
    /// </summary>
    public sealed class TitleScreen : MonoBehaviour
    {
        public const float CardWidth = 300f;
        public const float ButtonHeight = 34f;

        /// <summary>How far the camera drifts from where it started, in cells, and how long one circle takes.</summary>
        public const float OrbitRadius = 12f;
        public const float OrbitSeconds = 150f;

        /// <summary>The title looks at the settlement this close: the houses and people read, and the far
        /// map's pawn markers (above <see cref="PawnMarks.MarkViewSize"/>) stay off.</summary>
        public const float BackdropViewSize = 16f;

        private Button _continue;
        private TextMeshProUGUI _continueInfo;
        private Action _onContinue, _onNewWorld, _onLoad, _onOptions, _onCredits;
        private TextMeshProUGUI _version;
        private IsoCamera _camera;
        private float _orbitStart;
        private Vector3 _orbitLast;

        public bool Open => gameObject.activeSelf;

        /// <summary>Whether there is a save to continue (the button is offered).</summary>
        public bool CanContinue => _continue != null && _continue.interactable;

        /// <summary>What the line under Continue says: which save, and when.</summary>
        public string ShownContinue => _continueInfo != null ? _continueInfo.text : null;

        /// <summary>The camera's drift from where it started at <paramref name="seconds"/> into the title: a circle of
        /// <see cref="OrbitRadius"/> starting at zero.</summary>
        public static Vector3 OrbitOffset(float seconds)
        {
            float a = seconds / OrbitSeconds * 2f * Mathf.PI;
            return new Vector3(Mathf.Cos(a) - 1f, 0f, Mathf.Sin(a)) * OrbitRadius;
        }

        public void Build()
        {
            if (_continue != null) return;
            var rect = (RectTransform)transform;
            UiStyle.Stretch(rect, 0f);

            // A light veil over the world, so the card reads and the world still shows; it also takes the map's clicks.
            RectTransform veil = UiStyle.CreateRect("Veil", transform);
            UiStyle.Stretch(veil, 0f);
            Color shade = UiStyle.CardFill;
            UiStyle.AddFill(veil.gameObject, new Color(shade.r, shade.g, shade.b, 0.3f)).raycastTarget = true;

            RectTransform card = UiStyle.CreateRect("Card", transform);
            card.anchorMin = card.anchorMax = new Vector2(0f, 0.5f);
            card.pivot = new Vector2(0f, 0.5f);
            card.anchoredPosition = new Vector2(64f, 0f);
            card.sizeDelta = new Vector2(CardWidth, 0f);
            UiStyle.DecorateCard(card.gameObject, fitContent: true);
            var stack = card.GetComponent<VerticalLayoutGroup>();
            int pad = Mathf.RoundToInt(UiStyle.Padding * 2f);
            stack.padding = new RectOffset(pad, pad, pad, pad);
            stack.spacing = UiStyle.Padding;

            TextMeshProUGUI name = UiStyle.CreateText("Name", card, 44, UiStyle.CardInk);
            name.text = Strings.Get("title.gameName");
            TextMeshProUGUI line = UiStyle.CreateText("Tagline", card, UiStyle.SmallSize, UiStyle.CardMuted, FontStyles.Italic);
            line.text = Strings.Get("title.tagline");
            UiStyle.Size(UiStyle.CreateRect("Gap", card).gameObject, -1f, UiStyle.Padding);

            _continue = AddButton(card, "title.continue", true, Lever.LoadGame, () => _onContinue?.Invoke());
            _continueInfo = UiStyle.CreateText("ContinueInfo", card, UiStyle.SmallSize, UiStyle.CardMuted);
            AddButton(card, "title.newWorld", false, Lever.SetupNewGame, () => _onNewWorld?.Invoke());
            AddButton(card, "title.load", false, Lever.ShowGameMenu, () => _onLoad?.Invoke());
            AddButton(card, "title.options", false, Lever.ShowGameMenu, () => _onOptions?.Invoke());
            AddButton(card, "title.credits", false, Lever.ShowCredits, () => _onCredits?.Invoke());
            AddButton(card, "title.quit", false, Lever.QuitGame, Quit);

            // The build's version, small in the corner, as players quote it in a bug report.
            _version = UiStyle.CreateText("Version", transform, UiStyle.SmallSize, UiStyle.CardMuted);
            var version = (RectTransform)_version.transform;
            version.anchorMin = version.anchorMax = new Vector2(0f, 0f);
            version.pivot = new Vector2(0f, 0f);
            version.anchoredPosition = new Vector2(UiStyle.Padding * 2f, UiStyle.Padding * 2f);
            version.sizeDelta = new Vector2(CardWidth, 24f);
            _version.textWrappingMode = TextWrappingModes.NoWrap;
            _version.text = CreditsPanel.VersionText(Application.version);
            gameObject.SetActive(false);
        }

        private static Button AddButton(Transform parent, string key, bool primary, Lever lever, UnityEngine.Events.UnityAction act)
        {
            string text = Strings.Get(key);
            Button button = UiStyle.CreateButton(text, parent,
                primary ? UiStyle.Accent : new Color(1f, 1f, 1f, 0.10f),
                primary ? UiStyle.TimberDark : UiStyle.CardInk, out TextMeshProUGUI label);
            label.text = text;
            label.fontSize = UiStyle.BodySize;
            UiStyle.Size(button.gameObject, -1f, ButtonHeight);
            UiLever.Tag(button, lever);
            button.onClick.AddListener(act);
            return button;
        }

        /// <summary>What the buttons do: the shell's ways into the game menu's own levers.</summary>
        public void Bind(Action onContinue, Action onNewWorld, Action onLoad, Action onOptions)
        {
            _onContinue = onContinue;
            _onNewWorld = onNewWorld;
            _onLoad = onLoad;
            _onOptions = onOptions;
        }

        /// <summary>What Credits does: the shell's credits page.</summary>
        public void BindCredits(Action onCredits) => _onCredits = onCredits;

        /// <summary>The version line in the corner.</summary>
        public string ShownVersion => _version != null ? _version.text : null;

        /// <summary>The newest save, named, or null for none: Continue is offered only with one.</summary>
        public void ShowContinue(string info)
        {
            Build();
            _continue.interactable = info != null;
            _continueInfo.text = info ?? Strings.Get("title.noSave");
        }

        /// <summary>Shows the title and starts the camera's drift.</summary>
        public void Show(IsoCamera camera)
        {
            Build();
            _camera = camera;
            _orbitStart = Time.unscaledTime;
            _orbitLast = Vector3.zero;
            if (camera != null)
            {
                camera.ReframeOnSettlement();
                camera.ViewSize = BackdropViewSize;
            }
            gameObject.SetActive(true);
        }

        public void Close() => gameObject.SetActive(false);

        public static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#endif
            Application.Quit();
        }

        // The drift: the step since the last frame added to wherever the camera is, so its own first framing
        // (and the edge hold) still have their say.
        private void Update()
        {
            if (_camera == null) return;
            Vector3 now = OrbitOffset(Time.unscaledTime - _orbitStart);
            _camera.Pivot += now - _orbitLast;
            _orbitLast = now;
        }
    }
}
