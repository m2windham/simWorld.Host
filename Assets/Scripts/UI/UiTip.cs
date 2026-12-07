using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SimWorldHost.UI
{
    /// <summary>
    /// A tooltip on a control or a readout (UX plan 1.4): what it is and what it does, in the core's words where the
    /// core has them (a project's description, an edict's) and the host's otherwise. Shown by the one shared
    /// <see cref="UiTips"/> card after a short hover. Set with <see cref="Set"/>; the text can change at any time.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class UiTip : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        [SerializeField] private string _text;

        public string Text
        {
            get => _text;
            set => _text = value;
        }

        /// <summary>Puts <paramref name="text"/> on <paramref name="target"/>'s hover, making a text readout take the
        /// pointer so it can be hovered. Null or empty: no tip.</summary>
        public static UiTip Set(Component target, string text)
        {
            if (target == null) return null;
            UiTip tip = target.GetComponent<UiTip>();
            if (tip == null) tip = target.gameObject.AddComponent<UiTip>();
            tip._text = text;
            // A readout with nothing to hit (a layout cell) gets a clear fill to hover over.
            if (!target.TryGetComponent(out Graphic g)) g = UiStyle.AddFill(target.gameObject, new Color(0f, 0f, 0f, 0f));
            if (!g.raycastTarget) g.raycastTarget = true;
            return tip;
        }

        /// <summary>The tip on <paramref name="target"/>, or null.</summary>
        public static string Of(Component target)
        {
            if (target == null) return null;
            UiTip tip = target.GetComponent<UiTip>();
            return tip != null ? tip._text : null;
        }

        public void OnPointerEnter(PointerEventData eventData) => UiTips.Hover(this);

        public void OnPointerExit(PointerEventData eventData) => UiTips.Leave(this);

        private void OnDisable() => UiTips.Leave(this);
    }

    /// <summary>The one tooltip card, over everything, beside the pointer and held inside the screen.</summary>
    public sealed class UiTips : MonoBehaviour
    {
        public const float MaxWidth = 300f;
        public const float Delay = 0.45f;

        private static UiTips _instance;
        private UiTip _over;
        private float _showAt;
        private bool _pinned;
        private RectTransform _card;
        private RectTransform _canvas;
        private TextMeshProUGUI _text;
        private LayoutElement _width;
        private Image _fill;

        // Nearly opaque: a tip is read over whatever it covers.
        private void Opaque()
        {
            // Destroyed without OnDestroy (an EditMode shell): let go of the theme.
            if (_fill == null) { UiStyle.ThemeChanged -= Opaque; return; }
            _fill.color = UiStyle.CardTint(0.97f);
        }

        private void OnDestroy()
        {
            UiStyle.ThemeChanged -= Opaque;
            if (_instance == this) _instance = null;
        }

        /// <summary>The tip showing, or null.</summary>
        public static string Showing => _instance != null && _instance._card.gameObject.activeSelf ? _instance._text.text : null;

        public void Build(RectTransform canvas)
        {
            if (_card != null) return;
            _instance = this;
            _canvas = canvas;
            var root = (RectTransform)transform;
            UiStyle.Stretch(root, 0f);
            Canvas over = gameObject.AddComponent<Canvas>();
            over.overrideSorting = true;
            over.sortingOrder = 40;
            gameObject.AddComponent<CanvasGroup>().ignoreParentGroups = true;

            _card = UiStyle.CreateRect("Tip", transform);
            _card.anchorMin = _card.anchorMax = Vector2.zero;
            _card.pivot = new Vector2(0f, 1f);
            UiStyle.DecorateCard(_card.gameObject, fitContent: true);
            _card.GetComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            _fill = _card.GetComponent<Image>();
            _fill.raycastTarget = false;
            Opaque();
            UiStyle.ThemeChanged += Opaque;
            _text = UiStyle.CreateText("Text", _card, UiStyle.SmallSize, UiStyle.CardInk);
            _width = UiStyle.Size(_text.gameObject, -1f, -1f);
            _card.gameObject.SetActive(false);
        }

        /// <summary>The pointer is over <paramref name="tip"/>: its text shows after <see cref="Delay"/>.</summary>
        public static void Hover(UiTip tip)
        {
            if (_instance == null || tip == null || string.IsNullOrEmpty(tip.Text)) return;
            _instance._over = tip;
            _instance._pinned = false;
            _instance._showAt = Time.unscaledTime + Delay;
        }

        public static void Leave(UiTip tip)
        {
            if (_instance == null || _instance._over != tip) return;
            _instance._over = null;
            _instance._pinned = false;
            _instance._card.gameObject.SetActive(false);
        }

        /// <summary>Shows <paramref name="tip"/> at once, at <paramref name="screen"/>. For a test, where no pointer moves.</summary>
        public static void ShowNow(UiTip tip, Vector2 screen)
        {
            if (_instance == null) return;
            _instance._over = tip;
            _instance._pinned = true;
            _instance.Place(tip.Text, screen);
        }

        private void Update()
        {
            if (_over == null) return;
            if (!_over.isActiveAndEnabled || string.IsNullOrEmpty(_over.Text)) { Leave(_over); return; }
            if (_pinned || Time.unscaledTime < _showAt) return;
            Place(_over.Text, Input.mousePosition);
        }

        // Beside the pointer, below and right, flipped to stay inside the canvas.
        private void Place(string text, Vector2 screen)
        {
            if (!ReferenceEquals(_text.text, text))
            {
                _text.text = text;
                _width.preferredWidth = Mathf.Min(MaxWidth, _text.GetPreferredValues(text, MaxWidth, 0f).x + 1f);
            }
            if (!_card.gameObject.activeSelf)
            {
                _card.gameObject.SetActive(true);
                LayoutRebuilder.ForceRebuildLayoutImmediate(_card);
            }
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_canvas, screen, null, out Vector2 local);
            Rect area = _canvas.rect;
            Vector2 at = local - area.min + new Vector2(14f, -18f);
            Vector2 size = _card.rect.size;
            if (at.x + size.x > area.width) at.x = local.x - area.xMin - 8f - size.x;
            if (at.y - size.y < 0f) at.y = local.y - area.yMin + 18f + size.y;
            at.x = Mathf.Clamp(at.x, 0f, Mathf.Max(0f, area.width - size.x));
            at.y = Mathf.Clamp(at.y, size.y, area.height);
            _card.anchoredPosition = at;
        }
    }
}
