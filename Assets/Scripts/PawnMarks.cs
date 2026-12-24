using System.Collections.Generic;
using SimWorld.God.View;
using UnityEngine;

namespace SimWorldHost
{
    /// <summary>What a pawn's far-zoom marker says about it.</summary>
    public enum PawnMark
    {
        None,
        Citizen,
        Hostile,
        Downed,
        Dead,
    }

    /// <summary>
    /// How a pawn reads from far off (graphics plan, pawn visibility and tunic tint): how much bigger it is
    /// drawn as the camera pulls back and which marker floats over it. Pure
    /// functions of what the seam hands over, so the renderer and the tests ask the same thing.
    ///
    /// <para/>The seam has no "is the player's" or "is hostile" flag on a pawn, only its faction's defName.
    /// The player's faction is <see cref="PlayerFaction"/>; the hostile ones are the civilizations the
    /// diplomacy view reports at war or hostile (<see cref="SetHostile"/>, fed by the shell from the god
    /// snapshot), plus any pawn in a mental state (a berserker, a manhunting animal).
    /// </summary>
    public static class PawnMarks
    {
        public const string PlayerFaction = "PlayerCivilization";

        /// <summary>At and below this ViewSize a pawn is drawn at its own size.</summary>
        public const float NearViewSize = 12f;

        /// <summary>At and above this ViewSize a pawn is drawn <see cref="FarScale"/> times its size.</summary>
        public const float FarViewSize = 60f;

        public const float FarScale = 1.8f;

        /// <summary>Above this ViewSize the markers show (the far-LOD threshold: where a body stops reading).</summary>
        public const float MarkViewSize = 20f;

        /// <summary>A marker's size as a share of ViewSize, so it keeps one size on screen. 0.022 (to 2026-12-24)
        /// made a work crew of six one orange blot; at this size each person keeps a mark of their own.</summary>
        public const float MarkShare = 0.015f;

        /// <summary>How much bigger the dark trim behind a marker is than the marker: a map pin's outline, so a
        /// marker reads against any ground. The settlement register's built things have dark trim; so do its marks.</summary>
        public const float TrimScale = 1.45f;

        private static readonly HashSet<string> Hostile = new HashSet<string>();

        /// <summary>The palette's tunic swatch (palette.toml <c>tunic</c>), which FidelityLitForwardPass.hlsl
        /// recolours per instance. The shader holds the same value; a test keeps the two and the palette agreed.</summary>
        public const string TunicSwatchHex = "#4F6E8C";

        // Top apparel first: the outermost torso layer is the one seen. Armour over coats over robes.
        private static readonly (string defName, string swatch, float shade)[] ApparelTints =
        {
            ("Apparel_PlateArmor", "ore_steel", 1f),
            ("Apparel_ChainShirt", "ore_silver", 1f),
            ("Apparel_FlakVest", "leaf_dry", 1f),
            ("Apparel_HideArmor", "hide", 0.75f),
            ("Apparel_Parka", "wattle", 1f),
            ("Apparel_TribalRobe", "hide", 1f),
        };

        // Another civilization's people wear its colour, so a raid reads as one band.
        private static readonly (string faction, string swatch)[] FactionTints =
        {
            ("TribalCivilization", "copper"),
            ("OutlanderCivilization", "cloth"),
            ("RoughOutlanders", "roof_tile"),
        };

        private static readonly string[] OtherFactionSwatches = { "berry", "moss", "bark" };

        private static readonly Dictionary<(string, float), Vector4> TintCache = new Dictionary<(string, float), Vector4>();

        /// <summary>Takes the civilizations at war with or hostile to the player as the hostile factions.</summary>
        public static void SetHostile(IReadOnlyList<FactionRelationView> civilizations)
        {
            Hostile.Clear();
            if (civilizations == null) return;
            foreach (FactionRelationView c in civilizations)
            {
                if (!c.Defeated && (c.AtWar || c.Standing == DiplomaticStanding.Hostile)) Hostile.Add(c.CivilizationDefName);
            }
        }

        public static bool IsHostile(string faction) => faction != null && Hostile.Contains(faction);

        /// <summary>The marker: dead, then downed, then hostile, then the player's own; nothing for the rest
        /// (wild animals, visitors, traders).</summary>
        public static PawnMark MarkFor(bool dead, bool downed, string mentalState, string faction)
        {
            if (dead) return PawnMark.Dead;
            if (downed) return PawnMark.Downed;
            if (mentalState != null || IsHostile(faction)) return PawnMark.Hostile;
            return faction == PlayerFaction ? PawnMark.Citizen : PawnMark.None;
        }

        /// <summary>
        /// A marker's colour, from the palette: plaster cream for our own, berry red for a threat, copper for the
        /// downed, stone grey for the dead. Our own were thatch (#B7903F) until 2026-12-24, which is within a shade
        /// of the dry grass they stand on (leaf_dry, #A58F3C): the playtest saw "orange blobs" and no people.
        /// Cream is the lightest swatch the settlement has, and with <see cref="TrimColour"/> round it stands out
        /// from grass, soil, sand and snow alike.
        /// </summary>
        public static Color MarkColour(PawnMark mark) => mark switch
        {
            PawnMark.Citizen => Swatch("plaster", new Color(0.910f, 0.863f, 0.761f)),
            PawnMark.Hostile => Swatch("berry", new Color(0.710f, 0.263f, 0.247f)),
            PawnMark.Downed => Swatch("copper", new Color(0.722f, 0.451f, 0.2f)),
            PawnMark.Dead => Swatch("stone_wall", new Color(0.604f, 0.557f, 0.502f)),
            _ => Color.clear,
        };

        /// <summary>The dark trim drawn behind every marker (<see cref="TrimScale"/>): timber dark.</summary>
        public static Color TrimColour => Swatch("timber_dark", new Color(0.243f, 0.165f, 0.102f));

        /// <summary>How much bigger a pawn is drawn at <paramref name="viewSize"/>: 1 up close, rising
        /// linearly to <see cref="FarScale"/> at <see cref="FarViewSize"/>.</summary>
        public static float ZoomScale(float viewSize) =>
            1f + (FarScale - 1f) * Mathf.Clamp01((viewSize - NearViewSize) / (FarViewSize - NearViewSize));

        /// <summary>
        /// The swatch a pawn's tunic is tinted to, or null to keep the tunic as modelled: another faction's
        /// colour for anyone not the player's, else the outermost of the player's own apparel that has one.
        /// </summary>
        public static string TunicSwatch(string faction, IReadOnlyList<string> apparel, out float shade)
        {
            shade = 1f;
            if (faction != null && faction != PlayerFaction)
            {
                foreach ((string f, string swatch) in FactionTints) if (f == faction) return swatch;
                return OtherFactionSwatches[(int)(StableHash(faction) % (uint)OtherFactionSwatches.Length)];
            }
            if (apparel == null) return null;
            foreach ((string def, string swatch, float s) in ApparelTints)
            {
                for (int i = 0; i < apparel.Count; i++)
                {
                    if (apparel[i] != def) continue;
                    shade = s;
                    return swatch;
                }
            }
            return null;
        }

        /// <summary>
        /// The per-instance tint the pawn shader reads (<c>_TunicTint</c>): sRGB, alpha 1 to recolour the
        /// tunic and 0 to leave it. Cached per swatch and shade, so asking every tick allocates nothing.
        /// </summary>
        public static Vector4 TunicTint(string faction, IReadOnlyList<string> apparel)
        {
            string swatch = TunicSwatch(faction, apparel, out float shade);
            if (swatch == null) return Vector4.zero;
            if (TintCache.TryGetValue((swatch, shade), out Vector4 cached)) return cached;
            Vector4 tint = DefColors.TryPalette(swatch, out Color c) ? new Vector4(c.r * shade, c.g * shade, c.b * shade, 1f) : Vector4.zero;
            TintCache[(swatch, shade)] = tint;
            return tint;
        }

        private static readonly string[] OneShell = new string[1];

        /// <summary>
        /// The tint a worn shell of <paramref name="apparelDefName"/> takes (the outfit kit, simWorld.Model
        /// <c>recipes/kit_outfit.py</c>): its faces painted in the tunic swatch become another faction's colour,
        /// or, on the player's own people, that garment's own swatch, whatever else is worn with it. A parka
        /// over a mail shirt is still the parka's colour: it is the outer layer, which the body's own tunic
        /// tint (<see cref="TunicTint"/>, armour first) does not have to agree with. Zero, untinted, for a
        /// garment with no swatch of its own. Read only when the pawn's gear changes.
        /// </summary>
        public static Vector4 ShellTint(string faction, string apparelDefName)
        {
            OneShell[0] = apparelDefName;
            return TunicTint(faction, OneShell);
        }

        // FNV-1a: string.GetHashCode is randomised per process, and a faction must keep its colour.
        private static uint StableHash(string s)
        {
            uint h = 2166136261;
            foreach (char ch in s) h = (h ^ ch) * 16777619;
            return h;
        }

        private static Color Swatch(string name, Color fallback) => DefColors.TryPalette(name, out Color c) ? c : fallback;
    }
}
