using TMPro;
using UnityEngine;

namespace SimWorldHost.UI
{
    /// <summary>
    /// The title's Credits: the version, the engine, and the three fonts the interface ships with and their licence (all
    /// SIL Open Font License 1.1, which asks that the licence travel with the fonts: the build puts the licence texts in
    /// a <c>Licences</c> folder beside the game, <c>Editor/ShipLicences.cs</c>). The game's own name and makers are the
    /// owner's to add.
    /// </summary>
    public sealed class CreditsPanel : MonoBehaviour
    {
        public const float Width = 460f;

        /// <summary>The credited lines, in order: a heading, then what it covers. Read by the panel and by a test.</summary>
        public static (string heading, string body)[] Entries => new[]
        {
            (Strings.Get("credits.engine"), Strings.Get("credits.engineBody")),
            (Strings.Get("credits.fonts"), Strings.Get("credits.fontsBody")),
            (Strings.Get("credits.fontLicence"), Strings.Get("credits.fontLicenceBody")),
        };

        /// <summary>"Version 1.0", from the build's own version (<see cref="Application.version"/>).</summary>
        public static string VersionText(string version) => Strings.Format("credits.version", string.IsNullOrEmpty(version) ? "?" : version);

        private GameObject _card;
        private TextMeshProUGUI _version;

        public bool Open => _card != null && _card.activeSelf;

        public void Build(Transform parent)
        {
            if (_card != null) return;
            _card = UiModal.Create("Credits", parent, Width, out RectTransform inner);
            UiModal.Title(inner, Strings.Get("credits.title"));
            _version = UiModal.Line(inner, "Version", UiStyle.MutedInk, UiStyle.SmallSize);
            foreach ((string heading, string body) in Entries)
            {
                TextMeshProUGUI head = UiStyle.CreateText("Heading", inner, UiStyle.SmallSize, UiStyle.Ink, FontStyles.Bold);
                head.text = heading;
                UiModal.Line(inner, "Body", UiStyle.Ink, UiStyle.SmallSize).text = body;
            }
            RectTransform actions = UiModal.Actions(inner);
            UiModal.TextButton(actions, Strings.Get("settings.close"), 96f, true, Lever.CloseCredits, Close, Strings.Get("settings.closeTip"));
        }

        /// <summary>Opens the credits.</summary>
        public void Show()
        {
            _version.text = VersionText(Application.version);
            _card.SetActive(true);
            UiCues.Play(Audio.UiCue.Open);
        }

        public void Close()
        {
            if (_card == null || !_card.activeSelf) return;
            _card.SetActive(false);
            UiCues.Play(Audio.UiCue.Close);
        }
    }
}
