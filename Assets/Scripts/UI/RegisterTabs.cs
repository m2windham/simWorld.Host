using System;
using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SimWorldHost.UI
{
    /// <summary>
    /// The dock at the foot of the map (B3 "Nightwatch", 2026-12-06): icon-and-label buttons, in this order,
    /// People, Build, Work, Research, Letters (with the count of cards waiting), Realm, Chronicle. Each opens its
    /// page in the <see cref="RegisterWindow"/>, Build its panel; clicking the open one again closes it. The open
    /// one is filled with the accent.
    ///
    /// <para/>Three buttons open a group of screens, whose siblings are ledger tabs on the window's frame
    /// (<see cref="GroupOf"/>): People is the citizens and their roles, Realm is diplomacy and trade, Chronicle is
    /// the chronicle and the storyteller. So every register screen is reachable from here, through
    /// <see cref="Click"/>, as it was from the old tab block. Each button names the seam read its screen makes
    /// (<see cref="UiLever"/>).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RegisterTabs : MonoBehaviour
    {
        public const float ButtonWidth = 66f;
        public const float ButtonHeight = 50f;
        private const float IconSize = 22f;
        private const int LabelSize = 14;

        /// <summary>The letters count's size: no smaller than the labels under it (UX review, 2026-12-22: at 12 px
        /// the one number on the dock that changes was its smallest text).</summary>
        public const int CountSize = 14;

        /// <summary>A dock button's tooltip: what it opens, then the key that opens it (<see cref="DockKeys"/>).</summary>
        public static string TooltipFor(string label) => DockKeys.WithKey(TipFor(label), label);

        /// <summary>The dock's buttons, in order: their label, the screen they open (None for Build), the lever.</summary>
        public static readonly (string label, RegisterTab tab, Lever lever)[] Items =
        {
            ("People", RegisterTab.Citizens, Lever.ViewRoster),
            ("Build", RegisterTab.None, Lever.ShowBuild),
            ("Work", RegisterTab.Work, Lever.ViewWorkPriorities),
            ("Research", RegisterTab.Research, Lever.ViewResearch),
            ("Letters", RegisterTab.Letters, Lever.ViewLetters),
            ("Realm", RegisterTab.Diplomacy, Lever.ViewDiplomacy),
            ("Chronicle", RegisterTab.Chronicle, Lever.ViewChronicle),
        };

        /// <summary>What a dock button's tooltip says it opens.</summary>
        public static string TipFor(string label) => label switch
        {
            "People" => "Your people: who they are, what they do and how they feel. Their roles are on the same page.",
            "Build" => "What you can raise, mark and order on the map, with the edicts above it.",
            "Work" => "Who does which work first: each person's priorities.",
            "Research" => "What your people research, and what each finished research opens.",
            "Letters" => "News and questions from your realm and beyond; some ask you to choose.",
            "Realm" => "The other peoples: treaties, tribute, the traders who visit and the strikes you send against enemy camps.",
            "Chronicle" => "Your settlement's history as it happened.",
            _ => null,
        };

        /// <summary>The screens a dock button's page holds, its first the one the button opens.</summary>
        public static RegisterTab[] GroupOf(RegisterTab tab)
        {
            switch (tab)
            {
                case RegisterTab.Citizens:
                case RegisterTab.Roles:
                    return new[] { RegisterTab.Citizens, RegisterTab.Roles };
                case RegisterTab.Diplomacy:
                case RegisterTab.Trade:
                case RegisterTab.Strike:
                    return new[] { RegisterTab.Diplomacy, RegisterTab.Trade, RegisterTab.Strike };
                case RegisterTab.Chronicle:
                case RegisterTab.Story:
                    return new[] { RegisterTab.Chronicle, RegisterTab.Story };
                default:
                    return new[] { tab };
            }
        }

        /// <summary>The dock button whose page holds <paramref name="tab"/>: its group's first screen.</summary>
        public static RegisterTab DockTabFor(RegisterTab tab)
        {
            switch (tab)
            {
                case RegisterTab.Roles: return RegisterTab.Citizens;
                case RegisterTab.Trade: return RegisterTab.Diplomacy;
                case RegisterTab.Strike: return RegisterTab.Diplomacy;
                case RegisterTab.Story: return RegisterTab.Chronicle;
                default: return tab;
            }
        }

        private readonly List<Tab> _tabs = new List<Tab>();
        private RegisterWindow _window;
        private Action _changed;
        private Action _build;
        private Func<bool> _buildOpen;

        /// <summary>The dock's labels, in order, as drawn: the Letters button with its count ("Letters 3").</summary>
        public IEnumerable<string> ShownTabs
        {
            get
            {
                foreach (Tab tab in _tabs)
                {
                    yield return tab.Count > 0 ? tab.Label.text + " " + tab.Count.ToString(CultureInfo.InvariantCulture) : tab.Label.text;
                }
            }
        }

        /// <summary>The dock's width for its buttons.</summary>
        public static float Width => Items.Length * ButtonWidth + (Items.Length + 1) * UiStyle.Spacing;

        public void Build()
        {
            if (_tabs.Count > 0) return;

            UiStyle.DecorateCard(gameObject, fitContent: false);
            HorizontalLayoutGroup run = UiStyle.AddHorizontalRun(gameObject, UiStyle.Spacing, UiStyle.Spacing);
            run.childAlignment = TextAnchor.MiddleCenter;
            foreach ((string label, RegisterTab tab, Lever lever) in Items) Add(label, tab, lever);
        }

        private void Add(string text, RegisterTab tab, Lever lever)
        {
            RectTransform root = UiStyle.CreateRect("Tab_" + text, transform);
            UiStyle.Size(root.gameObject, ButtonWidth, ButtonHeight);
            Image hit = UiStyle.AddFill(root.gameObject, new Color(0f, 0f, 0f, 0f));
            UiTip.Set(root, TooltipFor(text));
            RectTransform face = UiStyle.CreateRect("Fill", root);
            UiStyle.Stretch(face, 0f);
            Image fill = UiStyle.AddFill(face.gameObject, Quiet);
            fill.sprite = UiSprites.Fill(Mathf.Min(UiStyle.Theme.CardRadius, 8), UiBorder.Solid);
            fill.type = Image.Type.Sliced;
            fill.raycastTarget = false;

            // The icon, or until the art arrives (docs/requests/ui-dusk-icons.md) its initial in a disc.
            RectTransform iconRect = UiStyle.CreateRect("Icon", face);
            iconRect.anchorMin = iconRect.anchorMax = new Vector2(0.5f, 1f);
            iconRect.pivot = new Vector2(0.5f, 1f);
            iconRect.anchoredPosition = new Vector2(0f, -5f);
            iconRect.sizeDelta = new Vector2(IconSize, IconSize);
            Image icon = iconRect.gameObject.AddComponent<Image>();
            icon.raycastTarget = false;
            icon.preserveAspect = true;
            Sprite art = UiArt.Icon(UiArt.Dock, text);
            TextMeshProUGUI glyph = null;
            if (art != null)
            {
                icon.sprite = art;
                icon.color = UiStyle.CardInk; // a white glyph, inked as the label is (ShowOpen)
            }
            else
            {
                icon.sprite = UiSprites.Disc((int)IconSize);
                icon.color = new Color(1f, 1f, 1f, 0.16f);
                glyph = UiStyle.CreateText("Glyph", iconRect, UiStyle.SmallSize, UiStyle.CardInk, FontStyles.Bold);
                glyph.text = text.Substring(0, 1);
                glyph.alignment = TextAlignmentOptions.Center;
                UiStyle.Stretch((RectTransform)glyph.transform, 0f);
            }

            // 14 px under a 22 px icon: the dock is the one place the shell goes below SmallSize, because its labels
            // name an icon rather than carry information of their own, and seven of them must fit 480 px.
            TextMeshProUGUI label = UiStyle.CreateText("Label", face, UiStyle.SmallSize, UiStyle.CardInk);
            label.fontSize = LabelSize;
            label.text = text;
            label.alignment = TextAlignmentOptions.Bottom;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            // Never cut: "Chronicle" and "Research" take nearly the whole 66 px, so the label may run to the button's
            // edge rather than lose a letter.
            label.overflowMode = TextOverflowModes.Overflow;
            var labelRect = (RectTransform)label.transform;
            labelRect.anchorMin = new Vector2(0f, 0f);
            labelRect.anchorMax = new Vector2(1f, 0f);
            labelRect.pivot = new Vector2(0.5f, 0f);
            labelRect.offsetMin = new Vector2(0f, 3f);
            labelRect.offsetMax = new Vector2(0f, 21f);

            // The count of letter cards, a small accent pill at the icon's shoulder.
            GameObject badge = null;
            TextMeshProUGUI badgeText = null;
            if (tab == RegisterTab.Letters)
            {
                RectTransform pill = UiStyle.CreateRect("Count", face);
                pill.anchorMin = pill.anchorMax = new Vector2(0.5f, 1f);
                pill.pivot = new Vector2(0f, 1f);
                // 30 by 18 holds "99+" at CountSize; starting just right of centre keeps it inside the button.
                pill.anchoredPosition = new Vector2(2f, -1f);
                pill.sizeDelta = new Vector2(30f, 18f);
                Image pillFill = UiStyle.AddFill(pill.gameObject, UiStyle.Accent);
                pillFill.sprite = UiSprites.Fill(8, UiBorder.Solid);
                pillFill.type = Image.Type.Sliced;
                pillFill.raycastTarget = false;
                badgeText = UiStyle.CreateText("Text", pill, UiStyle.SmallSize, UiStyle.TimberDark, FontStyles.Bold);
                badgeText.fontSize = CountSize;
                badgeText.alignment = TextAlignmentOptions.Center;
                badgeText.textWrappingMode = TextWrappingModes.NoWrap;
                UiStyle.Stretch((RectTransform)badgeText.transform, 0f);
                badge = pill.gameObject;
                badge.SetActive(false);
            }

            Button button = root.gameObject.AddComponent<Button>();
            UiStyle.Voice(button); // a click for Build; a page's Open, Close or Tab replaces it for the others
            button.targetGraphic = fill;
            ColorBlock colours = ColorBlock.defaultColorBlock;
            colours.highlightedColor = new Color(0.85f, 0.85f, 0.85f, 1f);
            colours.pressedColor = new Color(0.7f, 0.7f, 0.7f, 1f);
            colours.fadeDuration = 0f;
            button.colors = colours;
            hit.raycastTarget = true;
            UiLever.Tag(button, lever);
            if (tab == RegisterTab.None) button.onClick.AddListener(() => _build?.Invoke());
            else button.onClick.AddListener(() => ClickDockTab(tab));
            _tabs.Add(new Tab { Which = tab, Fill = fill, Label = label, Glyph = glyph, Icon = art != null ? icon : null, Button = button, Badge = badge, BadgeText = badgeText });
        }

        /// <summary>An unselected dock button: a faint lift of the card.</summary>
        private static readonly Color Quiet = new Color(1f, 1f, 1f, 0.06f);

        /// <summary>Hands the dock its window and what to do once a tab has changed it (the shell redraws and makes
        /// room), and what Build does and whether its panel is open.</summary>
        public void Bind(RegisterWindow window, Action changed, Action build = null, Func<bool> buildOpen = null)
        {
            _window = window;
            _changed = changed;
            _build = build;
            _buildOpen = buildOpen;
            ShowOpen();
        }

        /// <summary>Opens <paramref name="tab"/>'s screen (or closes it when it is the one open), as a click on its dock
        /// button or its ledger tab would. False if there is no window.</summary>
        public bool Click(RegisterTab tab)
        {
            if (_window == null) return false;
            _window.Toggle(tab);
            ShowOpen();
            _changed?.Invoke();
            return true;
        }

        /// <summary>A dock button: opens its page, or closes the window when its page (any screen of its group) is
        /// the one open.</summary>
        public bool ClickDockTab(RegisterTab tab)
        {
            if (_window == null) return false;
            if (_window.Open != RegisterTab.None && DockTabFor(_window.Open) == tab) return Click(_window.Open);
            return Click(tab);
        }

        /// <summary>Clicks the dock button labelled <paramref name="label"/>, as a player would. False if none.</summary>
        public bool ClickDock(string label)
        {
            foreach (Tab tab in _tabs)
            {
                if (tab.Label.text != label) continue;
                tab.Button.onClick.Invoke();
                return true;
            }
            return false;
        }

        /// <summary>Puts the number of letter cards on the Letters button, so news is seen with the window closed.</summary>
        public void ShowLetterCount(int count)
        {
            foreach (Tab tab in _tabs)
            {
                if (tab.Which != RegisterTab.Letters || tab.Count == count) continue;
                tab.Count = count;
                tab.Badge.SetActive(count > 0);
                tab.BadgeText.text = count > 99 ? "99+" : count.ToString(CultureInfo.InvariantCulture);
            }
        }

        /// <summary>Recolours the dock for the window's open page, or Build while its panel is open.</summary>
        public void ShowOpen()
        {
            RegisterTab open = _window != null && _window.Open != RegisterTab.None ? DockTabFor(_window.Open) : RegisterTab.None;
            bool build = _buildOpen != null && _buildOpen();
            foreach (Tab tab in _tabs)
            {
                bool on = tab.Which == RegisterTab.None ? build && open == RegisterTab.None : tab.Which == open;
                tab.Fill.color = on ? UiStyle.Accent : Quiet;
                tab.Label.color = on ? UiStyle.TimberDark : UiStyle.CardInk;
                if (tab.Glyph != null) tab.Glyph.color = on ? UiStyle.TimberDark : UiStyle.CardInk;
                if (tab.Icon != null) tab.Icon.color = on ? UiStyle.TimberDark : UiStyle.CardInk;
            }
        }

        private sealed class Tab
        {
            public RegisterTab Which;
            public Image Fill;
            public TextMeshProUGUI Label;
            public TextMeshProUGUI Glyph;
            public Image Icon;
            public Button Button;
            public GameObject Badge;
            public TextMeshProUGUI BadgeText;
            public int Count;
        }
    }
}
