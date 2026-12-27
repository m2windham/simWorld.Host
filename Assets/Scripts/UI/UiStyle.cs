using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SimWorldHost.UI
{
    /// <summary>
    /// One place for every colour, face and size the shell draws with. The colours and faces come from the active
    /// <see cref="UiTheme"/> (one per era, B4 "era chrome", 2026-12-06), so nothing in a panel names a colour value:
    /// it names a role here, and <see cref="SetTheme"/> carries the whole canvas to the next era's chrome live.
    ///
    /// <para/><b>Two surfaces</b> (B2 "Hearth", B3 "Nightwatch"). Pages (every register screen, the citizen sheet,
    /// build, edicts) are a parchment <see cref="PanelFill"/> with dark ink, framed in the theme's dark
    /// <see cref="Trim"/> with a thin accent edge, header bands in the frame colour with <see cref="HeaderInk"/>.
    /// Map cards are <see cref="CardFill"/>: dark, translucent, with <see cref="CardInk"/>. The old settlement-register
    /// swatch names (<see cref="Plaster"/>, <see cref="TimberDark"/>, <see cref="Thatch"/> ...) are kept as the roles
    /// they always played on a page, so every panel moved with the theme without a line of its own changing.
    ///
    /// <para/><b>Type</b> is TextMeshPro (<see cref="CreateText"/>): the theme's body face (Source Sans 3) and, from
    /// <see cref="TitleSize"/> up, its display face (Marcellus; Barlow Condensed in capitals from the industrial age).
    /// Rich text stays off: core strings are shown verbatim, never interpreted as markup. Every text pairing clears
    /// WCAG AA (4.5:1); <see cref="UiTheme"/> lists the measurements.
    ///
    /// <para/><b>Sizes are in reference pixels</b> of <see cref="ReferenceResolution"/>, scaled with the screen.
    /// <see cref="SmallSize"/> is the smallest type the shell ships; nothing draws below it. The shell's scaler
    /// matches width and height at 0.5, so the scale is the geometric mean of the two ratios: 1920x1080 gives 1.5.
    /// </summary>
    public static class UiStyle
    {
        private static UiTheme _theme = UiTheme.Dusk;

        /// <summary>The chrome every panel reads. Set through <see cref="SetTheme"/>.</summary>
        public static UiTheme Theme => _theme;

        /// <summary>Raised after <see cref="SetTheme"/> has recoloured the canvas, for a panel that keeps a colour
        /// of its own to re-read.</summary>
        public static event Action ThemeChanged;

        // ---- page roles (the old swatch names, as they were used on the plaster panels) ----

        /// <summary>The page: parchment.</summary>
        public static Color Plaster => _theme.Page;

        /// <summary>Dark ink on the page, and ink on an accent button.</summary>
        public static Color TimberDark => _theme.PageInk;

        /// <summary>Muted ink on the page, and the quiet dark button (parchment ink on it).</summary>
        public static Color Plank => _theme.PageMuted;

        /// <summary>The accent fill: primary and ordinary buttons (dark ink on it).</summary>
        public static Color Thatch => _theme.Accent;

        /// <summary>Refusals and standing conditions on the page.</summary>
        public static Color RoofTile => _theme.PageBad;

        /// <summary>The deep accent fill, parchment ink on it: the open tab, an edict in force.</summary>
        public static Color Copper => _theme.Strong;

        /// <summary>Dividers and quiet stripes on the page.</summary>
        public static Color Daub => _theme.PageRule;

        public static Color PanelFill => _theme.Page;
        public static Color Trim => _theme.Frame;
        public static Color Ink => _theme.PageInk;
        public static Color MutedInk => _theme.PageMuted;
        public static Color RefusalInk => _theme.PageBad;

        /// <summary>Ink for something good on the page: a mood reason that lifts, a need well met.</summary>
        public static Color GoodInk => _theme.PageGood;

        /// <summary>Light ink on a header band or the frame.</summary>
        public static Color HeaderInk => _theme.Ink;

        // ---- card roles (map cards: dark, translucent) ----

        public static Color CardFill => _theme.Panel;
        public static Color CardInk => _theme.Ink;
        public static Color CardMuted => _theme.Muted;
        public static Color CardBad => _theme.Bad;
        public static Color CardGood => _theme.Good;
        public static Color Accent => _theme.Accent;
        public static Color AccentInk => _theme.AccentInk;

        public static readonly Vector2 ReferenceResolution = new Vector2(1280f, 720f);

        public const int SmallSize = 16;
        public const int BodySize = 18;
        public const int TitleSize = 20;

        /// <summary>Dark trim width around every page, in reference pixels.</summary>
        public const float TrimWidth = 2f;

        public const float Padding = 8f;
        public const float Spacing = 4f;

        // ---- text size ----

        /// <summary>
        /// The text-size setting in force (1 = 100%), set by <see cref="TextScaler"/>. Every size above is the size at
        /// 100%; a box sized to hold text at 100% holds it at this scale only if it grows by it too, so the fixed chrome
        /// (the top cards, the objective, the menu) reads this and lays itself out again on <see cref="TextScaleChanged"/>,
        /// and a box pinned with <see cref="SizeWithText"/> grows on its own.
        /// </summary>
        public static float TextScale { get; private set; } = 1f;

        /// <summary>Raised after <see cref="TextScale"/> changes, for the chrome that lays itself out by it.</summary>
        public static event Action TextScaleChanged;

        /// <summary>Sets <see cref="TextScale"/> (only <see cref="TextScaler"/> does) and tells the chrome.</summary>
        public static void SetTextScale(float scale)
        {
            if (Mathf.Approximately(scale, TextScale)) return;
            TextScale = scale;
            TextScaleChanged?.Invoke();
        }

        /// <summary><paramref name="size"/> reference pixels at the text size in force: a box that holds text.</summary>
        public static float WithText(float size) => size * TextScale;

        /// <summary>
        /// The height one line of <paramref name="font"/> takes at <paramref name="fontSize"/>, ascender to descender:
        /// what a box must give a label for it to draw at all. A label that cuts what does not fit (an ellipsis or
        /// truncate label) draws nothing when even its first line is taller than its box.
        /// </summary>
        public static float LineHeight(TMP_FontAsset font, float fontSize) => fontSize * LineRatio(font);

        /// <summary>One line's height per point of <paramref name="font"/> (about 1.2); 1.25 when it cannot be read.</summary>
        public static float LineRatio(TMP_FontAsset font)
        {
            if (font == null) return 1.25f;
            UnityEngine.TextCore.FaceInfo face = font.faceInfo;
            if (face.pointSize <= 0f || face.ascentLine - face.descentLine <= 0f) return 1.25f;
            return (face.ascentLine - face.descentLine) / face.pointSize;
        }

        /// <summary>
        /// <see cref="Size"/> for a box that holds text (a label, a button, a row of them): pinned at 100% and grown by
        /// <see cref="TextScale"/> above it (<see cref="TextBox"/>), so the text-size setting never draws text bigger
        /// than its box. Its parent must have room to grow too, or lay itself out by <see cref="TextScale"/>.
        /// </summary>
        public static LayoutElement SizeWithText(GameObject go, float width, float height)
        {
            LayoutElement element = Size(go, width, height);
            if (go.GetComponent<TextBox>() == null) go.AddComponent<TextBox>();
            return element;
        }

        // ---- faces ----

        private static readonly Dictionary<string, TMP_FontAsset> Fonts = new Dictionary<string, TMP_FontAsset>();

        /// <summary>The theme's body face (TMP's default face if the asset is missing, never null while TMP's
        /// essentials are in the project).</summary>
        public static TMP_FontAsset BodyFont => LoadFont(_theme.BodyFont);

        /// <summary>The theme's display face, for names and titles.</summary>
        public static TMP_FontAsset DisplayFont => LoadFont(_theme.DisplayFont);

        private static TMP_FontAsset LoadFont(string name)
        {
            if (!Fonts.TryGetValue(name, out TMP_FontAsset font) || font == null)
            {
                font = Resources.Load<TMP_FontAsset>("UiFonts/" + name);
                if (font == null) font = TMP_Settings.defaultFontAsset;
                Fonts[name] = font;
            }
            return font;
        }

        // ---- the theme, live ----

        /// <summary>
        /// Makes <paramref name="next"/> the active theme and carries every graphic under <paramref name="root"/>
        /// to it: a colour that is one of the old theme's roles becomes the same role in the new one (alpha kept
        /// for a role drawn faded), a face that was the old display face becomes the new one, and a corner sprite
        /// becomes the new theme's shape. Page colours are the same in every theme and are left as they are. Does
        /// nothing when <paramref name="next"/> is already active. Not per frame: on an era change.
        /// </summary>
        public static void SetTheme(UiTheme next, Transform root)
        {
            if (next == null || next == _theme) return;
            UiTheme old = _theme;
            _theme = next;
            if (root != null) Retheme(root, old, next);
            ThemeChanged?.Invoke();
        }

        private static void Retheme(Transform root, UiTheme old, UiTheme next)
        {
            Color[] from = old.SwappableColours();
            Color[] to = next.SwappableColours();
            var sprites = new Dictionary<Sprite, Sprite>
            {
                [CardSprite(old)] = CardSprite(next),
                [FrameSprite(old)] = FrameSprite(next),
                [ButtonSprite(old)] = ButtonSprite(next),
                [EdgeSprite(old)] = EdgeSprite(next),
            };
            Sprite oldArt = CardArt(old), newArt = CardArt(next);
            TMP_FontAsset oldDisplay = LoadFont(old.DisplayFont), newDisplay = LoadFont(next.DisplayFont);
            foreach (Graphic g in root.GetComponentsInChildren<Graphic>(true))
            {
                int role = RoleOf(g.color, from);
                if (role >= 0) g.color = new Color(to[role].r, to[role].g, to[role].b, g.color.a);
                if (g is Image image && image.sprite != null && sprites.TryGetValue(image.sprite, out Sprite swap))
                {
                    // A card moving onto or off the art: the art is drawn white over its own colours, a shape in the fill.
                    bool wasArt = oldArt != null && image.sprite == oldArt;
                    float a = image.color.a;
                    image.sprite = swap;
                    if (newArt != null && swap == newArt) image.color = new Color(1f, 1f, 1f, wasArt ? a : next.Panel.a);
                    else if (wasArt) image.color = next.Panel;
                }
                if (g is TMP_Text text && text.font == oldDisplay)
                {
                    text.font = newDisplay;
                    text.fontStyle = next.DisplayCaps ? text.fontStyle | FontStyles.UpperCase : text.fontStyle & ~FontStyles.UpperCase;
                }
            }
        }

        // An exact role match on colour (rgb), allowing a role drawn at partial alpha; -1 for none.
        private static int RoleOf(Color c, Color[] roles)
        {
            for (int i = 0; i < roles.Length; i++)
            {
                Color r = roles[i];
                if (Mathf.Abs(c.r - r.r) < 0.002f && Mathf.Abs(c.g - r.g) < 0.002f && Mathf.Abs(c.b - r.b) < 0.002f
                    && (c.a <= r.a + 0.002f)) return i;
            }
            return -1;
        }

        private static Sprite CardSprite(UiTheme t) => CardArt(t) ?? UiSprites.Fill(t.CardRadius, t.Border);

        private static readonly Dictionary<string, Sprite> CardArts = new Dictionary<string, Sprite>();

        /// <summary>The art pass's card for <paramref name="t"/> (Assets/Art/UI, Resources UI/Themes): Stone's chamfered
        /// card with its ochre rim and Slate's riveted brass one, which read better than a plain shape; null for Dusk,
        /// whose drawn card is the same rounded rectangle as the code's. Drawn in its own colours, not tinted.</summary>
        public static Sprite CardArt(UiTheme t)
        {
            string folder = t.Name == "Stone" ? "Stone" : t.Name == "Slate" ? "Industrial" : null;
            if (folder == null) return null;
            if (!CardArts.TryGetValue(folder, out Sprite art) || art == null)
            {
                art = Resources.Load<Sprite>("UI/Themes/" + folder + "/Card");
                CardArts[folder] = art;
            }
            return art;
        }

        /// <summary>What a card's image is tinted: white at the theme's panel alpha over the art's own colours, the
        /// theme's card fill over a plain shape. <paramref name="alpha"/> overrides the alpha (a tooltip is opaque).</summary>
        public static Color CardTint(float alpha = -1f)
        {
            Color c = CardArt(_theme) != null ? Color.white : CardFill;
            return new Color(c.r, c.g, c.b, alpha >= 0f ? alpha : _theme.Panel.a);
        }
        private static Sprite FrameSprite(UiTheme t) => UiSprites.Fill(t.FrameRadius, t.Border);
        private static Sprite ButtonSprite(UiTheme t) => UiSprites.Fill(Mathf.Min(t.CardRadius, 4), UiBorder.Solid);
        private static Sprite EdgeSprite(UiTheme t) => UiSprites.Ring(t.FrameRadius, 1, t.Border);

        // ---- building ----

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

        /// <summary>A solid, sprite-less rectangle.</summary>
        public static Image AddFill(GameObject go, Color colour)
        {
            Image image = go.AddComponent<Image>();
            image.sprite = null;
            image.color = colour;
            return image;
        }

        /// <summary>
        /// A framed page: an outer rect in the theme's <see cref="Trim"/> (its frame radius), a thin accent edge,
        /// and an inner "Fill" rect inset by <see cref="TrimWidth"/> in <paramref name="fill"/>. Returns the inner
        /// rect, which is where content goes.
        /// </summary>
        public static RectTransform CreatePanel(string name, Transform parent, Color fill, out RectTransform outer)
        {
            outer = CreateRect(name, parent);
            return DecoratePanel(outer.gameObject, fill, fitContent: false);
        }

        /// <summary>
        /// Turns an existing rect into a framed page and returns its inner "Fill" rect.
        ///
        /// <para/>With <paramref name="fitContent"/> the panel's height follows whatever the inner rect's own
        /// layout group asks for: the outer gets a one-child vertical layout padded by the trim width plus a
        /// <c>ContentSizeFitter</c>, so a list that grows grows its panel. Without it the inner rect simply
        /// stretches to the outer's fixed size.
        /// </summary>
        public static RectTransform DecoratePanel(GameObject go, Color fill, bool fitContent)
        {
            Image frame = AddFill(go, Trim);
            Sliced(frame, FrameSprite(_theme));

            RectTransform inner = CreateRect("Fill", go.transform);
            Image innerImage = AddFill(inner.gameObject, fill);
            innerImage.raycastTarget = false;
            Sliced(innerImage, UiSprites.Fill(Mathf.Max(0, _theme.FrameRadius - 2), UiBorder.Solid));

            // The thin accent edge, over the frame's rim only, outside every layout.
            RectTransform edge = CreateRect("Edge", go.transform);
            Stretch(edge, 0f);
            edge.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            Image edgeImage = AddFill(edge.gameObject, new Color(_theme.Accent.r, _theme.Accent.g, _theme.Accent.b, 0.55f));
            edgeImage.raycastTarget = false;
            Sliced(edgeImage, EdgeSprite(_theme));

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
        /// Turns an existing rect into a map card: one dark translucent image in the theme's card radius, with a
        /// vertical stack padded by <see cref="Padding"/> when <paramref name="fitContent"/> (its height follows its
        /// content). Content goes straight into it, with <see cref="CardInk"/>.
        /// </summary>
        public static Image DecorateCard(GameObject go, bool fitContent)
        {
            Image card = AddFill(go, CardTint());
            Sliced(card, CardSprite(_theme));
            if (!fitContent) return card;
            AddVerticalStack(go, Padding, Spacing);
            var fitter = go.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            return card;
        }

        private static void Sliced(Image image, Sprite sprite)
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

        /// <summary>
        /// A TextMeshPro label: the theme's body face, or its display face from <see cref="TitleSize"/> up (a name, a
        /// title). Wraps, left and vertically centred, no rich text, not a raycast target.
        /// </summary>
        public static TextMeshProUGUI CreateText(string name, Transform parent, int size, Color colour, FontStyles style = FontStyles.Normal)
        {
            RectTransform rect = CreateRect(name, parent);
            TextMeshProUGUI text = rect.gameObject.AddComponent<TextMeshProUGUI>();
            bool display = size >= TitleSize;
            text.font = display ? DisplayFont : BodyFont;
            // The display faces have one weight; a bold title is the face itself, not a smeared synthetic bold.
            if (display) style &= ~FontStyles.Bold;
            if (display && _theme.DisplayCaps) style |= FontStyles.UpperCase;
            text.fontSize = size;
            text.fontStyle = style;
            text.color = colour;
            text.alignment = TextAlignmentOptions.Left;
            text.textWrappingMode = TextWrappingModes.Normal;
            text.overflowMode = TextOverflowModes.Overflow;
            text.raycastTarget = false;
            text.richText = false; // core strings are shown verbatim, never interpreted as markup
            text.parseCtrlCharacters = false;
            return text;
        }

        /// <summary>
        /// A flat button: one rounded fill in <paramref name="fill"/>, one label. Colour states are flattened to the
        /// same fill darkened (the fill's sprite is a white shape, tinted). Kept as an outer rect and its inner
        /// "Fill", the target graphic, as before; the outer draws nothing.
        /// </summary>
        /// <summary>
        /// A horizontal 0-1 slider in the theme: a muted track, an accent fill and a round handle, built in code like
        /// every other control. <paramref name="width"/> and <paramref name="height"/> are its layout size.
        /// </summary>
        public static Slider CreateSlider(string name, Transform parent, float width, float height)
        {
            RectTransform root = CreateRect(name, parent);
            Size(root.gameObject, width, height);

            RectTransform track = CreateRect("Track", root);
            track.anchorMin = new Vector2(0f, 0.5f);
            track.anchorMax = new Vector2(1f, 0.5f);
            track.sizeDelta = new Vector2(-height, 4f);
            AddFill(track.gameObject, new Color(1f, 1f, 1f, 0.18f)).raycastTarget = false;

            RectTransform fillArea = CreateRect("FillArea", root);
            fillArea.anchorMin = new Vector2(0f, 0.5f);
            fillArea.anchorMax = new Vector2(1f, 0.5f);
            fillArea.sizeDelta = new Vector2(-height, 4f);
            RectTransform fill = CreateRect("Fill", fillArea);
            Stretch(fill, 0f);
            Image fillImage = AddFill(fill.gameObject, Accent);
            fillImage.raycastTarget = false;

            RectTransform handleArea = CreateRect("HandleArea", root);
            Stretch(handleArea, 0f);
            handleArea.offsetMin = new Vector2(height * 0.5f, 0f);
            handleArea.offsetMax = new Vector2(-height * 0.5f, 0f);
            RectTransform handle = CreateRect("Handle", handleArea);
            handle.sizeDelta = new Vector2(height, 0f);
            Image knob = handle.gameObject.AddComponent<Image>();
            knob.sprite = UiSprites.Disc(32);
            knob.color = Accent;

            // A hit area over the whole control, so a click anywhere on the track moves it.
            Image hit = AddFill(root.gameObject, new Color(0f, 0f, 0f, 0f));
            hit.raycastTarget = true;

            Slider slider = root.gameObject.AddComponent<Slider>();
            slider.fillRect = fill;
            slider.handleRect = handle;
            slider.targetGraphic = knob;
            slider.direction = Slider.Direction.LeftToRight;
            slider.minValue = 0f;
            slider.maxValue = 1f;
            return slider;
        }

        /// <summary>Gives <paramref name="button"/> the UI's click and hover sounds (<see cref="UiButtonSound"/>);
        /// <see cref="CreateButton"/> does this for every button it makes.</summary>
        public static UiButtonSound Voice(Button button)
        {
            UiButtonSound sound = button.gameObject.AddComponent<UiButtonSound>();
            button.onClick.AddListener(sound.Pressed);
            return sound;
        }

        /// <summary>
        /// Hover and press feedback on a control that is not one of <see cref="CreateButton"/>'s (a badge, a row, a
        /// header): <paramref name="target"/> dims a little under the pointer and more while pressed, and does not stay
        /// dimmed once clicked (polish 2026-12-07: these had no feedback at all).
        /// </summary>
        public static void HoverTint(Selectable control, Graphic target, float hover = 0.9f, float pressed = 0.78f)
        {
            control.targetGraphic = target;
            control.transition = Selectable.Transition.ColorTint;
            ColorBlock colours = ColorBlock.defaultColorBlock;
            colours.normalColor = Color.white;
            colours.highlightedColor = new Color(hover, hover, hover, 1f);
            colours.pressedColor = new Color(pressed, pressed, pressed, 1f);
            colours.selectedColor = Color.white;
            colours.fadeDuration = 0f;
            control.colors = colours;
        }

        public static Button CreateButton(string name, Transform parent, Color fill, Color ink, out TextMeshProUGUI label)
        {
            RectTransform outer = CreateRect(name, parent);
            Image hit = AddFill(outer.gameObject, new Color(0f, 0f, 0f, 0f));
            RectTransform inner = CreateRect("Fill", outer);
            Stretch(inner, 0f);
            Image face = AddFill(inner.gameObject, fill);
            Sliced(face, ButtonSprite(_theme));
            face.raycastTarget = false;
            hit.raycastTarget = true;

            Button button = outer.gameObject.AddComponent<Button>();
            HoverTint(button, face);
            ColorBlock colours = ColorBlock.defaultColorBlock;
            colours.normalColor = Color.white;
            colours.highlightedColor = new Color(0.90f, 0.90f, 0.90f, 1f);
            colours.pressedColor = new Color(0.78f, 0.78f, 0.78f, 1f);
            colours.selectedColor = Color.white;
            colours.fadeDuration = 0f;
            button.colors = colours;
            Voice(button);

            label = CreateText("Text", inner, BodySize, ink, FontStyles.Bold);
            label.alignment = TextAlignmentOptions.Center;
            Stretch((RectTransform)label.transform, 2f);
            return button;
        }
    }
}
