using SimWorld.God.View;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace SimWorldHost.UI
{
    /// <summary>
    /// The moment an era is entered: a card in the middle of the screen with the era's icon
    /// (<c>Icons/Eras/&lt;defName&gt;</c>), "A new era: X", what the era opens (the core's own lines,
    /// <see cref="EraOutlook.NewInThisEra"/>: its edicts, houses, buildings and what it asks before it is left)
    /// and what comes next, until the player closes it. It never closes itself: reaching an era is the biggest
    /// moment of a run, and a card that left after twenty seconds was missed by a player who had looked away or
    /// paused to read it (UX review, 2026-12-22). The playtest found reaching an era looked like nothing
    /// happened; the core's own letter is still in the register. It compares
    /// <see cref="EraOutlook.CurrentEraDefName"/> (the era the civilization is in, whose edicts and houses are
    /// now open) with the last one it saw; the first read of a game only sets the baseline, so a load or a new
    /// game is not announced. Presentation only; its one button closes it.
    /// </summary>
    public sealed class EraBanner : MonoBehaviour
    {
        public const float Width = 480f;

        private Image _icon;
        private TextMeshProUGUI _title;
        private TextMeshProUGUI _next;
        private TextMeshProUGUI _opens;
        private bool _seen;
        private string _known;

        public string ShownTitle => _title != null && gameObject.activeSelf ? _title.text : null;

        public string ShownNext => _next != null && gameObject.activeSelf ? _next.text : null;

        /// <summary>What the era opens, as shown (the core's lines, one per line), or null with the card closed.</summary>
        public string ShownOpens => _opens != null && gameObject.activeSelf && _opens.gameObject.activeSelf ? _opens.text : null;

        /// <summary>Whether <paramref name="reached"/> is an era just reached, given the last one seen
        /// (<paramref name="known"/>) and whether anything was seen yet this game.</summary>
        public static bool IsNewEra(bool seen, string known, string reached) =>
            seen && reached != null && reached != known;

        public static string TitleText(string label) => Strings.Format("banner.title", label);

        public static string NextText(string next) =>
            next == null ? Strings.Get("banner.final") : Strings.Format("banner.next", next);

        /// <summary>The core's lines about the era, one per line.</summary>
        public static string OpensText(System.Collections.Generic.IReadOnlyList<string> lines) =>
            lines == null || lines.Count == 0 ? string.Empty : string.Join("\n", lines);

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

            _title = UiStyle.CreateText("Title", inner, UiStyle.TitleSize + 4, UiStyle.Ink, FontStyles.Bold);
            _title.alignment = TextAlignmentOptions.Center;
            _opens = UiStyle.CreateText("Opens", inner, UiStyle.SmallSize, UiStyle.Ink);
            _opens.alignment = TextAlignmentOptions.TopLeft;
            _next = UiStyle.CreateText("Next", inner, UiStyle.BodySize, UiStyle.MutedInk);
            _next.alignment = TextAlignmentOptions.Center;

            Button close = UiStyle.CreateButton("Close", inner, UiStyle.Plank, UiStyle.Plaster, out TextMeshProUGUI label);
            label.text = Strings.Get("banner.onward");
            // A tick, with the word on hover; the word where there is no art.
            UiGlyph.Set(close, label, UiArt.Icon(UiArt.Actions, "Check"), UiStyle.Plaster, 5f);
            UiTip.Set(close, Strings.Get("banner.onward"));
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

        /// <summary>Reads <paramref name="era"/> (null with no content): shows the card on a new era. It stays
        /// until the player closes it; <paramref name="now"/> (unscaled seconds) no longer times it out and is
        /// kept only so the shell's call stands.</summary>
        public void Render(EraOutlook era, float now)
        {
            Build();
            if (era == null) return;
            if (IsNewEra(_seen, _known, era.CurrentEraDefName)) Show(era);
            _seen = true;
            _known = era.CurrentEraDefName;
        }

        private void Show(EraOutlook era)
        {
            Sprite icon = UiArt.Icon(UiArt.Eras, era.CurrentEraDefName, true);
            _icon.sprite = icon;
            // The Dusk glyph is white, drawn in the era's accent; a parchment icon (no glyph yet) in its own colours.
            _icon.color = icon != null && icon != UiArt.Icon(UiArt.Eras, era.CurrentEraDefName) ? UiStyle.Accent : Color.white;
            _icon.gameObject.SetActive(icon != null);
            _title.text = TitleText(era.CurrentEraLabel ?? era.CurrentEraDefName);
            string opens = OpensText(era.NewInThisEra);
            _opens.text = opens;
            _opens.gameObject.SetActive(opens.Length > 0);
            _next.text = NextText(era.NextEraLabel);
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
        }
    }
}
