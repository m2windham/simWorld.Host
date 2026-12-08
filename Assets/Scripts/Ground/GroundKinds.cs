using System.Collections.Generic;

namespace SimWorldHost
{
    /// <summary>
    /// What a terrain looks like up close, as one of a handful of surface kinds, each with its own detail
    /// texture (<see cref="GroundDetailTextures"/>). The cell colour still comes from the palette; the kind
    /// only says what the surface is made of: grass, sand, gravel, mud, paving.
    ///
    /// <para/>By defName, as the palette and <see cref="MapRenderer.TerrainClass"/> already map terrain. A
    /// terrain this list does not know falls back by class, so a new terrain in the core draws as plain
    /// ground or grass rather than as nothing.
    /// </summary>
    public enum GroundKind : byte
    {
        Water = 0,
        Grass = 1,
        LushGrass = 2,
        Sand = 3,
        Gravel = 4,
        Mud = 5,
        Marsh = 6,
        Ice = 7,
        Dirt = 8,
        Paving = 9,
        Asphalt = 10,
    }

    public static class GroundKinds
    {
        /// <summary>Layers in the detail texture array: one per <see cref="GroundKind"/>.</summary>
        public const int Count = 11;

        /// <summary>The surface a terrain defName is made of.</summary>
        public static GroundKind KindOf(string defName)
        {
            if (string.IsNullOrEmpty(defName)) return GroundKind.Dirt;
            if (defName.StartsWith("Water", System.StringComparison.Ordinal)) return GroundKind.Water;
            switch (defName)
            {
                case "Soil": return GroundKind.Grass;
                case "SoilRich": return GroundKind.LushGrass;
                case "Sand": return GroundKind.Sand;
                case "Gravel": return GroundKind.Gravel;
                case "Mud": return GroundKind.Mud;
                case "Marsh":
                case "MarshyTerrain": return GroundKind.Marsh;
                case "Ice": return GroundKind.Ice;
                case "StreetDirtPath":
                case "StreetDirtRoad": return GroundKind.Dirt;
                case "StreetStoneRoad": return GroundKind.Paving;
                case "StreetAncientAsphalt": return GroundKind.Asphalt;
            }
            if (defName.StartsWith("Soil", System.StringComparison.Ordinal)) return GroundKind.Grass;
            if (defName.StartsWith("Marsh", System.StringComparison.Ordinal)) return GroundKind.Marsh;
            return GroundKind.Dirt;
        }

        /// <summary>
        /// Set on a cell's code where ground that would grow grass is under a roof. Nothing grows under a roof:
        /// a hall built on a meadow has a floor of trodden earth, so the code's kind becomes
        /// <see cref="GroundKind.Dirt"/> and the shader browns the cell's colour. The low seven bits stay a kind.
        /// </summary>
        public const byte IndoorBit = 0x80;

        /// <summary>The kind in a cell's code, without <see cref="IndoorBit"/>.</summary>
        public static GroundKind KindOfCode(byte code) => (GroundKind)(code & 0x7F);

        /// <summary>Whether a cell's code marks a roofed floor that would otherwise grow grass.</summary>
        public static bool IsIndoor(byte code) => (code & IndoorBit) != 0;

        /// <summary>
        /// The codes the ground is drawn with: <paramref name="kinds"/>, with every growing cell that
        /// <paramref name="roofed"/> covers turned to trodden earth and marked <see cref="IndoorBit"/>. With no
        /// roofs (null, or the wrong size) the kinds pass through. Written into <paramref name="into"/> when it is
        /// the right size.
        /// </summary>
        public static byte[] Compose(byte[] kinds, bool[] roofed, byte[] into = null)
        {
            byte[] result = into != null && into.Length == kinds.Length ? into : new byte[kinds.Length];
            bool any = roofed != null && roofed.Length == kinds.Length;
            for (int i = 0; i < kinds.Length; i++)
            {
                byte k = kinds[i];
                result[i] = any && roofed[i] && Grows((GroundKind)k) ? (byte)((byte)GroundKind.Dirt | IndoorBit) : k;
            }
            return result;
        }

        /// <summary>Whether grass tufts grow on this kind of ground: the grasses and the marsh's reeds.</summary>
        public static bool Grows(GroundKind kind) =>
            kind == GroundKind.Grass || kind == GroundKind.LushGrass || kind == GroundKind.Marsh;

        /// <summary>
        /// One kind per cell, row-major (cell (x, z) at <c>z * sizeX + x</c>, the layer's own order), from the
        /// terrain layer's palette and cells. Written into <paramref name="into"/> when it is the right size, so
        /// a terrain change does not allocate.
        /// </summary>
        public static byte[] CellKinds(IReadOnlyList<string> palette, IReadOnlyList<int> cells, byte[] into = null)
        {
            var kinds = new byte[palette.Count];
            for (int i = 0; i < kinds.Length; i++) kinds[i] = (byte)KindOf(palette[i]);
            byte[] result = into != null && into.Length == cells.Count ? into : new byte[cells.Count];
            for (int i = 0; i < result.Length; i++) result[i] = kinds[cells[i]];
            return result;
        }
    }
}
