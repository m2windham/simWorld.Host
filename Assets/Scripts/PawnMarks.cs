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
    /// How a pawn reads from far off (graphics plan, pawn visibility): how much bigger it is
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

        /// <summary>A marker's size as a share of ViewSize, so it keeps one size on screen.</summary>
        public const float MarkShare = 0.022f;

        private static readonly HashSet<string> Hostile = new HashSet<string>();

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

        /// <summary>A marker's colour, from the palette: the settlement's thatch for our own, berry red for a
        /// threat, copper for the downed, stone grey for the dead.</summary>
        public static Color MarkColour(PawnMark mark) => mark switch
        {
            PawnMark.Citizen => Swatch("thatch", new Color(0.718f, 0.565f, 0.247f)),
            PawnMark.Hostile => Swatch("berry", new Color(0.710f, 0.263f, 0.247f)),
            PawnMark.Downed => Swatch("copper", new Color(0.722f, 0.451f, 0.2f)),
            PawnMark.Dead => Swatch("stone_wall", new Color(0.604f, 0.557f, 0.502f)),
            _ => Color.clear,
        };

        /// <summary>How much bigger a pawn is drawn at <paramref name="viewSize"/>: 1 up close, rising
        /// linearly to <see cref="FarScale"/> at <see cref="FarViewSize"/>.</summary>
        public static float ZoomScale(float viewSize) =>
            1f + (FarScale - 1f) * Mathf.Clamp01((viewSize - NearViewSize) / (FarViewSize - NearViewSize));

        private static Color Swatch(string name, Color fallback) => DefColors.TryPalette(name, out Color c) ? c : fallback;
    }
}
