using SimWorld.God.View;
using UnityEngine;
using UnityEngine.UI;

namespace SimWorldHost.UI
{
    /// <summary>
    /// The moment an era is reached: a card in the middle of the screen with the era's icon
    /// (<c>Icons/Eras/&lt;defName&gt;</c>), "A new era: X", and what comes next, until the player closes it or
    /// <see cref="ShowSeconds"/> pass. The playtest found reaching an era looked like nothing happened; the
    /// core's own letter is still in the register. It compares <see cref="EraOutlook.ReachedEraDefName"/> with
    /// the last one it saw; the first read of a game only sets the baseline, so a load or a new game is not
    /// announced. Presentation only; its one button closes it.
    /// </summary>
    public sealed class EraBanner : MonoBehaviour
    {
        public const float ShowSeconds = 12f;
        public const float Width = 440f;

        private Image _icon;
        private Text _title;
        private Text _next;
        private bool _seen;
        private string _known;
        private float _until;

        public string ShownTitle => _title != null && gameObject.activeSelf ? _title.text : null;

        public string ShownNext => _next != null && gameObject.activeSelf ? _next.text : null;

        /// <summary>Whether <paramref name="reached"/> is an era just reached, given the last one seen
        /// (<paramref name="known"/>) and whether anything was seen yet this game.</summary>
        public static bool IsNewEra(bool seen, string known, string reached) =>
            seen && reached != null && reached != known;

        public static string TitleText(string label) => "A new era: " + label;

        public static string NextText(string frontier) =>
            frontier == null ? "Every era of the ladder is reached." : "Next: " + frontier + ". Its gating projects are in the Research register.";

        public void Build()
        {
            if (_title != null) return;
            RectTransform inner = UiStyle.DecoratePanel(gameObject, UiStyle.PanelFill, fitContent: true);
            UiStyle.AddVerticalStack(inner.gameObject, UiStyle.Padding * 2f, UiStyle.Spacing * 2f).childAlignment = TextAnchor.UpperCenter;

            RectTransform icon = UiStyle.CreateRect("Icon", inner);
            _icon = icon.gameObject.AddComponent<Image>();
            _icon.preserveAspect = true;
            _icon.raycastTarget = false;
            UiStyle.Size(icon.gameObject, 96f, 96f);

            _title = UiStyle.CreateText("Title", inner, UiStyle.TitleSize + 4, UiStyle.Ink, FontStyle.Bold);
            _title.alignment = TextAnchor.MiddleCenter;
            _next = UiStyle.CreateText("Next", inner, UiStyle.BodySize, UiStyle.MutedInk);
            _next.alignment = TextAnchor.MiddleCenter;

            Button close = UiStyle.CreateButton("Close", inner, UiStyle.Plank, UiStyle.Plaster, out Text label);
            label.text = "Onward";
            UiStyle.Size(close.gameObject, -1f, 30f);
            UiLever.Tag(close, Lever.CloseEraBanner);
            close.onClick.AddListener(Close);
            gameObject.SetActive(false);
        }

        /// <summary>A new game or a load: the next read sets the baseline again.</summary>
        public void Forget()
        {
            _seen = false;
            _known = null;
            Close();
        }

        public void Close()
        {
            if (gameObject != null) gameObject.SetActive(false);
        }

        /// <summary>Reads <paramref name="era"/> (null with no content) at <paramref name="now"/> (unscaled
        /// seconds): shows the card on a new era, hides it once its time is up.</summary>
        public void Render(EraOutlook era, float now)
        {
            Build();
            if (era == null) return;
            if (IsNewEra(_seen, _known, era.ReachedEraDefName)) Show(era, now);
            _seen = true;
            _known = era.ReachedEraDefName;
            if (gameObject.activeSelf && now >= _until) Close();
        }

        private void Show(EraOutlook era, float now)
        {
            Sprite icon = UiArt.Icon(UiArt.Eras, era.ReachedEraDefName);
            _icon.sprite = icon;
            _icon.gameObject.SetActive(icon != null);
            _title.text = TitleText(era.ReachedEraLabel ?? era.ReachedEraDefName);
            _next.text = NextText(era.FrontierEraLabel);
            _until = now + ShowSeconds;
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
        }
    }
}
