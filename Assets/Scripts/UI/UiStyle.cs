using UnityEngine;
using UnityEngine.UI;

namespace SimWorldHost.UI
{
    /// <summary>
    /// The settlement register, for the UI: flat panels, dark trim, warm accents, no gradients. One place for
    /// every colour and size the shell draws with, so a palette change is one edit. Panels and buttons take
    /// two white 9-slice sprites from <see cref="UiArt"/> (cut corners, a bottom lip) and are coloured by
    /// <c>Image.color</c> exactly as before; without the art they are the old flat rectangles.
    ///
    /// <para/><b>Every colour is a swatch from <c>simWorld.Model/palette/palette.toml</c></b>, settlement
    /// register only, so a panel reads as one of the built things rather than as the land. The base swatch
    /// is used as-is (the atlas spreads each swatch +/-0.04 in value; the UI takes the centre cell):
    /// <list type="bullet">
    /// <item><c>plaster</c> #E8DCC2: panel fill.</item>
    /// <item><c>timber_dark</c> #3E2A1A: trim, header band, body ink (9.96:1 on plaster).</item>
    /// <item><c>plank</c> #7A5230: secondary ink on plaster (5.02:1), and the Rescind button fill.</item>
    /// <item><c>thatch</c> #B7903F: the Issue button fill, timber_dark ink on it (4.56:1).</item>
    /// <item><c>roof_tile</c> #9C3F2B: refusal reasons and standing conditions (4.89:1 on plaster).</item>
    /// <item><c>copper</c> #B87333: the accent stripe on an edict in force.</item>
    /// <item><c>daub</c> #B49A72: the stripe on an edict that cannot be issued, and row dividers.</item>
    /// </list>
    /// Every text pairing clears WCAG AA (4.5:1), because the smallest size below is small.
    ///
    /// <para/><b>Sizes are in reference pixels</b> of <see cref="ReferenceResolution"/>, scaled with the
    /// screen. <see cref="SmallSize"/> is the smallest type the shell ships; nothing draws below it.
    /// The shell's scaler matches width and height at 0.5, so the scale is the geometric mean of the two
    /// ratios: a 1176x591 Game view gives sqrt(1176/1280 * 591/720) = 0.868, the small size about 14 px
    /// on screen; 1920x1080 gives 1.5, about 24 px. The old 1600x900 reference with 14 px came out near
    /// 10 px on that Game view, below legible.
    /// </summary>
    public static class UiStyle
    {
        public static readonly Color Plaster = Hex(0xE8, 0xDC, 0xC2);
        public static readonly Color TimberDark = Hex(0x3E, 0x2A, 0x1A);
        public static readonly Color Plank = Hex(0x7A, 0x52, 0x30);
        public static readonly Color Thatch = Hex(0xB7, 0x90, 0x3F);
        public static readonly Color RoofTile = Hex(0x9C, 0x3F, 0x2B);
        public static readonly Color Copper = Hex(0xB8, 0x73, 0x33);
        public static readonly Color Daub = Hex(0xB4, 0x9A, 0x72);

        public static Color PanelFill => Plaster;
        public static Color Trim => TimberDark;
        public static Color Ink => TimberDark;
        public static Color MutedInk => Plank;
        public static Color RefusalInk => RoofTile;

        /// <summary>Ink for something good: a mood reason that lifts, a need well met. A dark leaf, 5.6:1 on
        /// plaster, so it passes AA beside <see cref="RefusalInk"/>.</summary>
        public static readonly Color GoodInk = Hex(0x2F, 0x5E, 0x22);
        public static Color HeaderInk => Plaster;

        public static readonly Vector2 ReferenceResolution = new Vector2(1280f, 720f);

        public const int SmallSize = 16;
        public const int BodySize = 18;
        public const int TitleSize = 20;

        /// <summary>Dark trim width around every panel, in reference pixels.</summary>
        public const float TrimWidth = 2f;

        public const float Padding = 8f;
        public const float Spacing = 4f;

        private static Font _font;

        /// <summary>
        /// Unity's built-in runtime font, the one the scene's legacy <c>Text</c> components already use.
        /// <c>Arial.ttf</c> was retired as a built-in in 2022.2; <c>LegacyRuntime.ttf</c> is its name since.
        /// </summary>
        public static Font Font
        {
            get
            {
                if (_font == null) _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                return _font;
            }
        }

        /// <summary>A child RectTransform with a name, nothing else on it.</summary>
        public static RectTransform CreateRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            return rect;
        }

        /// <summary>Stretches a rect to fill its parent, inset by <paramref name="inset"/> on every side.</summary>
        public static void Stretch(RectTransform rect, float inset)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(inset, inset);
            rect.offsetMax = new Vector2(-inset, -inset);
        }

        /// <summary>A solid, sprite-less rectangle. No gradient, no rounded corners: the settlement is
        /// angular.</summary>
        public static Image AddFill(GameObject go, Color colour)
        {
            Image image = go.AddComponent<Image>();
            image.sprite = null;
            image.color = colour;
            return image;
        }

        /// <summary>
        /// A trimmed panel: an outer rect filled with <see cref="Trim"/>, and an inner "Fill" rect inset by
        /// <see cref="TrimWidth"/> in <paramref name="fill"/>. Returns the inner rect, which is where content
        /// goes. Two plain images rather than an <c>Outline</c> effect, so the trim is a hard edge at any scale.
        /// </summary>
        public static RectTransform CreatePanel(string name, Transform parent, Color fill, out RectTransform outer)
        {
            outer = CreateRect(name, parent);
            return DecoratePanel(outer.gameObject, fill, fitContent: false);
        }

        /// <summary>
        /// Turns an existing rect into a trimmed panel and returns its inner "Fill" rect.
        ///
        /// <para/>With <paramref name="fitContent"/> the panel's height follows whatever the inner rect's own
        /// layout group asks for: the outer gets a one-child vertical layout padded by the trim width plus a
        /// <c>ContentSizeFitter</c>, so a list that grows grows its panel. Without it the inner rect simply
        /// stretches to the outer's fixed size.
        /// </summary>
        public static RectTransform DecoratePanel(GameObject go, Color fill, bool fitContent)
        {
            Slice(AddFill(go, Trim), UiArt.TintTrim);

            RectTransform inner = CreateRect("Fill", go.transform);
            Image innerImage = AddFill(inner.gameObject, fill);
            innerImage.raycastTarget = false;
            Slice(innerImage, UiArt.TintFill);

            if (!fitContent)
            {
                Stretch(inner, TrimWidth);
                return inner;
            }

            var layout = go.AddComponent<VerticalLayoutGroup>();
            int trim = Mathf.RoundToInt(TrimWidth);
            layout.padding = new RectOffset(trim, trim, trim, trim);
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            var fitter = go.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            return inner;
        }

        /// <summary>
        /// Gives a fill image a white 9-slice sprite (<see cref="UiArt.TintTrim"/>, <see cref="UiArt.TintFill"/>):
        /// cut corners and a bottom lip, while <c>Image.color</c> still sets the colour, so every panel that
        /// recolours its fill keeps working. Without the art the image stays a flat rectangle, as before.
        /// </summary>
        private static void Slice(Image image, Sprite sprite)
        {
            if (sprite == null) return;
            image.sprite = sprite;
            image.type = Image.Type.Sliced;
        }

        /// <summary>A vertical stack: children take the full width and their own preferred height.</summary>
        public static VerticalLayoutGroup AddVerticalStack(GameObject go, float padding, float spacing)
        {
            var layout = go.AddComponent<VerticalLayoutGroup>();
            int pad = Mathf.RoundToInt(padding);
            layout.padding = new RectOffset(pad, pad, pad, pad);
            layout.spacing = spacing;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            return layout;
        }

        /// <summary>A horizontal run: children take their own preferred width, centred vertically.</summary>
        public static HorizontalLayoutGroup AddHorizontalRun(GameObject go, float padding, float spacing)
        {
            var layout = go.AddComponent<HorizontalLayoutGroup>();
            int pad = Mathf.RoundToInt(padding);
            layout.padding = new RectOffset(pad, pad, 0, 0);
            layout.spacing = spacing;
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;
            return layout;
        }

        /// <summary>Pins a layout child's size. Pass a negative value to leave that axis to the layout.</summary>
        public static LayoutElement Size(GameObject go, float width, float height)
        {
            LayoutElement element = go.GetComponent<LayoutElement>();
            if (element == null) element = go.AddComponent<LayoutElement>();
            if (width >= 0f) { element.minWidth = width; element.preferredWidth = width; }
            if (height >= 0f) { element.minHeight = height; element.preferredHeight = height; }
            return element;
        }

        public static Text CreateText(string name, Transform parent, int size, Color colour, FontStyle style = FontStyle.Normal)
        {
            RectTransform rect = CreateRect(name, parent);
            Text text = rect.gameObject.AddComponent<Text>();
            text.font = Font;
            text.fontSize = size;
            text.fontStyle = style;
            text.color = colour;
            text.alignment = TextAnchor.MiddleLeft;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            text.supportRichText = false; // core strings are shown verbatim, never interpreted as markup
            return text;
        }

        /// <summary>
        /// A flat button: trim outline, solid fill, one label. Colour states are flattened to the same fill
        /// darkened, never a gradient or a sprite swap (the fill's sprite is the shared tint sprite).
        /// </summary>
        public static Button CreateButton(string name, Transform parent, Color fill, Color ink, out Text label)
        {
            RectTransform inner = CreatePanel(name, parent, fill, out RectTransform outer);
            Button button = outer.gameObject.AddComponent<Button>();
            button.targetGraphic = inner.GetComponent<Image>();
            ColorBlock colours = ColorBlock.defaultColorBlock;
            colours.normalColor = Color.white;
            colours.highlightedColor = new Color(0.92f, 0.92f, 0.92f, 1f);
            colours.pressedColor = new Color(0.80f, 0.80f, 0.80f, 1f);
            colours.selectedColor = Color.white;
            colours.fadeDuration = 0f;
            button.colors = colours;

            label = CreateText("Text", inner, BodySize, ink, FontStyle.Bold);
            label.alignment = TextAnchor.MiddleCenter;
            Stretch((RectTransform)label.transform, 0f);
            return button;
        }

        private static Color Hex(int r, int g, int b) => new Color(r / 255f, g / 255f, b / 255f, 1f);
    }
}
