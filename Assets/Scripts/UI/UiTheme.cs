using UnityEngine;

namespace SimWorldHost.UI
{
    /// <summary>How a theme draws the edges of its cards and frames.</summary>
    public enum UiBorder
    {
        /// <summary>A clean line.</summary>
        Solid,

        /// <summary>A broken, uneven line: the stone age's chipped edge.</summary>
        Rough,
    }

    /// <summary>
    /// One era's chrome (B4 "era chrome", approved 2026-12-06): every colour, the two type faces, the corner radii
    /// and the border the shell draws with. <see cref="UiStyle"/> holds the active one and every panel reads its
    /// colours and fonts through it, so a theme change is one call (<see cref="UiStyle.SetTheme"/>).
    ///
    /// <para/><b>Two surfaces.</b> Map cards (the badge, chips, the decision card, the pinned citizen, Needs you,
    /// the dock) are <see cref="Panel"/>: dark, translucent, light ink (<see cref="Ink"/>, <see cref="Muted"/>,
    /// <see cref="Bad"/>, <see cref="Good"/>). Pages (the register's screens, the citizen sheet, build, edicts) sit
    /// in a dark <see cref="Frame"/> with a thin <see cref="Accent"/> edge, and their content is a parchment
    /// <see cref="Page"/> with dark ink. The page and its inks are the same in every theme.
    ///
    /// <para/><b>Contrast</b> (WCAG AA 4.5:1 for every text pairing; card inks measured over the card blended at
    /// its opacity onto a bright map, #D8C8A0, the worst backdrop): Dusk ink 11.0, muted 6.2, bad 4.8, good 6.6,
    /// accent 6.7. Stone ink 10.1, muted 4.9, bad 4.5, good 6.3, accent text 4.9 (#D98B52; the fill #C8743A is
    /// 3.8 and is never ink on a card). Slate ink 9.8, muted 4.7, bad 5.2 (#E8907A; the Dusk red is 4.3 here),
    /// good 5.9, accent 5.4. Page ink 12.8, muted 5.6, bad 5.3, good 6.1 on parchment; page ink on each accent
    /// fill 4.6 (stone) to 7.7 (dusk); parchment on each <see cref="Strong"/> fill 5.2 to 5.3; parchment on the
    /// muted fill 5.6.
    /// </summary>
    public sealed class UiTheme
    {
        public string Name { get; private set; }

        /// <summary>Map cards: dark, at the theme's opacity.</summary>
        public Color Panel { get; private set; }

        /// <summary>A page's frame and header band: the card colour, opaque.</summary>
        public Color Frame { get; private set; }

        /// <summary>Primary buttons, the active speed, the era ring, a frame's thin edge.</summary>
        public Color Accent { get; private set; }

        /// <summary>The accent as text on a card (lighter where the fill would miss AA).</summary>
        public Color AccentInk { get; private set; }

        /// <summary>A deep accent fill that carries parchment ink: the open tab, an edict in force.</summary>
        public Color Strong { get; private set; }

        public Color Ink { get; private set; }
        public Color Muted { get; private set; }
        public Color Bad { get; private set; }
        public Color Good { get; private set; }

        public Color Page { get; private set; }
        public Color PageInk { get; private set; }
        public Color PageMuted { get; private set; }
        public Color PageBad { get; private set; }
        public Color PageGood { get; private set; }

        /// <summary>Dividers and quiet stripes on a page; never text.</summary>
        public Color PageRule { get; private set; }

        /// <summary>Resource names under <c>Resources/UiFonts/</c> of the two TMP font assets.</summary>
        public string DisplayFont { get; private set; }
        public string BodyFont { get; private set; }

        /// <summary>Display type set in capitals (the industrial face).</summary>
        public bool DisplayCaps { get; private set; }

        /// <summary>Corner radii in reference pixels.</summary>
        public int CardRadius { get; private set; }
        public int FrameRadius { get; private set; }

        public UiBorder Border { get; private set; }

        private static readonly Color PageColour = Hex(0xEFE4CE);
        private static readonly Color PageInkColour = Hex(0x2A1F16);
        private static readonly Color PageMutedColour = Hex(0x6B5538);
        private static readonly Color PageBadColour = Hex(0x9C3F2B);
        private static readonly Color PageGoodColour = Hex(0x2F5E22);
        private static readonly Color PageRuleColour = Hex(0xC9B48F);

        private const string Marcellus = "Marcellus SDF";
        private const string SourceSans = "SourceSans3 SDF";
        private const string Barlow = "BarlowCondensed SDF";

        /// <summary>Sticks and stones, agrarian: charcoal and ochre, nearly square, a rough edge.</summary>
        public static readonly UiTheme Stone = Make("Stone", Hex(0x1C1A17), 0.88f, Hex(0xC8743A), Hex(0xD98B52), Hex(0x8E4A22),
            Hex(0xE9DFC9), Hex(0xA89C86), Hex(0xE07A5F), Hex(0x8DBF7A), Marcellus, false, 2, 2, UiBorder.Rough);

        /// <summary>Bronze, classical, medieval: the approved "Dusk" palette.</summary>
        public static readonly UiTheme Dusk = Make("Dusk", Hex(0x16120D), 0.86f, Hex(0xE3A857), Hex(0xE4A958), Hex(0x8A4F1E),
            Hex(0xEDE3D1), Hex(0xB9AA92), Hex(0xE07A5F), Hex(0x8DBF7A), Marcellus, false, 12, 6, UiBorder.Solid);

        /// <summary>Industrial and after: slate and brass, square, condensed capitals.</summary>
        public static readonly UiTheme Slate = Make("Slate", Hex(0x1E2328), 0.90f, Hex(0xC8A64B), Hex(0xC9A74C), Hex(0x6E5A1E),
            Hex(0xDDE4EA), Hex(0x93A0AB), Hex(0xE8907A), Hex(0x8DBF7A), Barlow, true, 0, 0, UiBorder.Solid);

        /// <summary>The first era on the core's ladder drawn in Dusk (Bronze) and the first in Slate (Industrial), by
        /// <c>EraOutlook.CurrentEraOrder</c> (<c>Data/Core/Defs/EraDefs/Eras.xml</c>, order 0-7).</summary>
        public const int DuskFromOrder = 2;
        public const int SlateFromOrder = 5;

        /// <summary>
        /// The theme for the era the core reports, by its place on the ladder (<c>EraOutlook.CurrentEraOrder</c>):
        /// before Bronze is Stone, Bronze to Medieval is Dusk, Industrial and later is Slate. No era loaded (-1)
        /// is Dusk. Banding by order means an era the core adds or renames lands in a band without a host edit.
        /// </summary>
        public static UiTheme ForEra(int eraOrder)
        {
            if (eraOrder < 0) return Dusk;
            if (eraOrder < DuskFromOrder) return Stone;
            return eraOrder < SlateFromOrder ? Dusk : Slate;
        }

        private static UiTheme Make(string name, Color panel, float alpha, Color accent, Color accentInk, Color strong,
            Color ink, Color muted, Color bad, Color good, string display, bool caps, int card, int frame, UiBorder border)
        {
            return new UiTheme
            {
                Name = name,
                Panel = new Color(panel.r, panel.g, panel.b, alpha),
                Frame = panel,
                Accent = accent,
                AccentInk = accentInk,
                Strong = strong,
                Ink = ink,
                Muted = muted,
                Bad = bad,
                Good = good,
                Page = PageColour,
                PageInk = PageInkColour,
                PageMuted = PageMutedColour,
                PageBad = PageBadColour,
                PageGood = PageGoodColour,
                PageRule = PageRuleColour,
                DisplayFont = display,
                BodyFont = SourceSans,
                DisplayCaps = caps,
                CardRadius = card,
                FrameRadius = frame,
                Border = border,
            };
        }

        /// <summary>Every colour the theme owns that differs between themes, in a fixed order, so a live switch can
        /// carry a graphic from one theme's colour to the same role in the next (<see cref="UiStyle.SetTheme"/>).</summary>
        internal Color[] SwappableColours() => new[] { Panel, Frame, Accent, AccentInk, Strong, Ink, Muted, Bad, Good };

        private static Color Hex(int rgb) => new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, 1f);
    }
}
