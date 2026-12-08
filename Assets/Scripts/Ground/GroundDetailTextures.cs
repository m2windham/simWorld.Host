using System;

namespace SimWorldHost
{
    /// <summary>
    /// The ground's close-up surface, one tiling layer per <see cref="GroundKind"/>, made here in code from
    /// seeded hashes: no image file, nothing taken from anywhere, the same bytes on every machine.
    ///
    /// <para/><b>What a layer holds.</b> RGBA32, <see cref="Size"/> texels square, tiling across
    /// <see cref="TileCells"/> cells (64 texels a cell). R is value, 128 neutral: FidelityTerrain multiplies
    /// the palette colour by it, so the colour still comes from the palette (AGENTS.md §3) and the texture
    /// adds only light and dark: blades, pebbles, ripples, the joints between flagstones. G is wetness, 0 dry:
    /// the shader turns it into a little gloss, puddles on mud and marsh, a sheen on ice. B and A are unused.
    ///
    /// <para/><b>Real ground as the blueprint.</b> Each pattern is the thing seen from a few metres up, at the
    /// scale it really has on a one-metre cell: grass is clumps of short blades leaning every way with dark
    /// gaps between; sand is low wind ripples a hand apart; gravel is rounded stones a few centimetres across,
    /// each its own shade, with shadow in the gaps; mud is lumpy with drying cracks and standing water in the
    /// hollows; a stone road is flagstones half a metre deep laid in running bond. Cavities are dark and tops
    /// are light, which is ambient occlusion, not a light direction, so it stays right as the sun moves.
    ///
    /// <para/>Pure C#: building a layer needs no Unity object, so it runs on a worker thread
    /// (<see cref="GroundDressing"/>) and the tests can call it directly.
    /// </summary>
    public static class GroundDetailTextures
    {
        /// <summary>Texels along a layer's side.</summary>
        public const int Size = 256;

        /// <summary>Cells one tile of a layer spans.</summary>
        public const int TileCells = 4;

        /// <summary>One layer's bytes, RGBA32, row-major, <see cref="Size"/> x <see cref="Size"/>.</summary>
        public static byte[] BuildLayer(GroundKind kind)
        {
            var bytes = new byte[Size * Size * 4];
            int seed = 1 + (int)kind * 7919;
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    Sample(kind, x + 0.5f, y + 0.5f, seed, out float value, out float wet);
                    int i = (y * Size + x) * 4;
                    bytes[i] = ToByte(0.5f + value);
                    bytes[i + 1] = ToByte(wet);
                    bytes[i + 2] = 128;
                    bytes[i + 3] = 255;
                }
            return bytes;
        }

        private static byte ToByte(float v) => (byte)(Math.Max(0f, Math.Min(1f, v)) * 255f + 0.5f);

        /// <summary>The value offset (about -0.3..0.3) and wetness (0..1) at texel (x, y) of a kind's layer.</summary>
        public static void Sample(GroundKind kind, float x, float y, int seed, out float value, out float wet)
        {
            wet = 0f;
            float fbm = Fbm(x, y, 16, seed);              // 16 lattice cells a tile: patches a quarter-cell across
            switch (kind)
            {
                case GroundKind.Water:
                    value = 0f;
                    return;

                case GroundKind.Grass:
                    value = Blades(x, y, 40, seed, 0.6f) * 0.32f + (fbm - 0.5f) * 0.12f - 0.06f;
                    return;

                case GroundKind.LushGrass:
                    // Denser and deeper: more blades, darker hollows between them.
                    value = Blades(x, y, 56, seed, 0.75f) * 0.36f + (fbm - 0.5f) * 0.10f - 0.10f;
                    return;

                case GroundKind.Sand:
                {
                    // Wind ripples: about seven a cell, wavering, gentle on the windward face and steep on the
                    // lee, over a fine grain.
                    float warp = (Fbm(x, y, 8, seed + 3) - 0.5f) * 18f;
                    float phase = (y + warp + x * 0.25f) / Size * 28f;   // 28 ripples a tile, whole, so it wraps
                    float f = phase - (float)Math.Floor(phase);
                    float ripple = f < 0.7f ? f / 0.7f : (1f - f) / 0.3f;
                    value = (ripple - 0.5f) * 0.10f + (Hash01(Wrap((int)x), Wrap((int)y), seed) - 0.5f) * 0.08f + (fbm - 0.5f) * 0.08f;
                    return;
                }

                case GroundKind.Gravel:
                    value = Stones(x, y, 52, seed, 0.30f, 0.9f) + (fbm - 0.5f) * 0.06f;
                    return;

                case GroundKind.Dirt:
                {
                    // Trodden earth: smooth, with the odd small stone and a fine crumb.
                    float stones = Stones(x, y, 36, seed + 5, 0.22f, 0.3f);
                    float crumb = (Hash01(Wrap((int)x), Wrap((int)y), seed + 9) - 0.5f) * 0.06f;
                    value = stones + crumb + (fbm - 0.5f) * 0.16f;
                    return;
                }

                case GroundKind.Mud:
                {
                    // Lumps, drying cracks round them, and standing water in the low places.
                    Worley(x, y, 12, seed + 11, out float f1, out float f2, out _);
                    float crack = 1f - Smooth(0.0f, 0.06f, f2 - f1);
                    float lumps = Fbm(x, y, 8, seed + 13);
                    wet = Smooth(0.42f, 0.30f, lumps);
                    value = (lumps - 0.5f) * 0.24f - crack * 0.18f * (1f - wet) - wet * 0.08f;
                    return;
                }

                case GroundKind.Marsh:
                {
                    // Sparser, taller reeds over wet ground, with open pools.
                    float pools = Fbm(x, y, 8, seed + 17);
                    wet = Smooth(0.45f, 0.32f, pools);
                    float blades = Blades(x, y, 30, seed, 0.5f) * (1f - wet);
                    value = blades * 0.30f + (fbm - 0.5f) * 0.10f - wet * 0.12f - 0.04f;
                    return;
                }

                case GroundKind.Ice:
                {
                    // Pale crack lines through a smooth, glossy sheet.
                    Worley(x, y, 6, seed + 19, out float f1, out float f2, out _);
                    float crack = 1f - Smooth(0.0f, 0.025f, f2 - f1);
                    Worley(x, y, 20, seed + 23, out float g1, out float g2, out _);
                    float fine = 1f - Smooth(0.0f, 0.03f, g2 - g1);
                    wet = 0.85f - crack * 0.5f;
                    value = crack * 0.20f + fine * 0.06f + (fbm - 0.5f) * 0.08f;
                    return;
                }

                case GroundKind.Paving:
                    value = Flagstones(x, y, seed) + (fbm - 0.5f) * 0.06f;
                    return;

                case GroundKind.Asphalt:
                {
                    Worley(x, y, 5, seed + 29, out float f1, out float f2, out _);
                    float crack = 1f - Smooth(0.0f, 0.015f, f2 - f1);
                    float grain = (Hash01(Wrap((int)x), Wrap((int)y), seed + 31) - 0.5f) * 0.10f;
                    value = grain - crack * 0.16f + (fbm - 0.5f) * 0.10f;
                    return;
                }

                default:
                    value = (fbm - 0.5f) * 0.12f;
                    return;
            }
        }

        // ------------------------------------------------------------------ the patterns

        /// <summary>
        /// Clumps of short blades leaning every which way: around each of <paramref name="density"/>² scattered
        /// points per tile, a thin stroke in its own direction, light along the blade and dark in the gaps. In
        /// about -0.5..0.5. <paramref name="cover"/> is how much of the ground the blades hide.
        /// </summary>
        private static float Blades(float x, float y, int density, int seed, float cover)
        {
            float cellSize = (float)Size / density;
            int cx = (int)Math.Floor(x / cellSize), cy = (int)Math.Floor(y / cellSize);
            float best = 0f;
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int ix = cx + dx, iy = cy + dy;
                    int hx = Mod(ix, density), hy = Mod(iy, density);
                    float px = (ix + Hash01(hx, hy, seed)) * cellSize;
                    float py = (iy + Hash01(hx, hy, seed + 1)) * cellSize;
                    float angle = Hash01(hx, hy, seed + 2) * (float)Math.PI;
                    float ca = (float)Math.Cos(angle), sa = (float)Math.Sin(angle);
                    float rx = x - px, ry = y - py;
                    float along = (rx * ca + ry * sa) / (cellSize * 0.9f);
                    float across = (-rx * sa + ry * ca) / (cellSize * 0.16f);
                    float blade = (float)Math.Exp(-(along * along + across * across));
                    blade *= 0.6f + 0.4f * Hash01(hx, hy, seed + 3);
                    if (blade > best) best = blade;
                }
            return (best - (1f - cover)) * 0.8f;
        }

        /// <summary>
        /// Rounded stones packed together, about <paramref name="density"/> to a tile edge: each a shade of its
        /// own, lighter on its crown, with shadow in the joints. <paramref name="spread"/> is how far each
        /// stone's shade varies; <paramref name="packing"/> 1 is stones everywhere, less leaves bare ground.
        /// </summary>
        private static float Stones(float x, float y, int density, int seed, float spread, float packing)
        {
            Worley(x, y, density, seed, out float f1, out float f2, out int id);
            float present = Hash01(id, 7, seed) < packing ? 1f : 0f;
            float shade = (Hash01(id, 3, seed) - 0.5f) * spread;
            float crown = 1f - Smooth(0f, 0.55f, f1);                  // lighter toward the middle
            float joint = Smooth(0.0f, 0.10f, f2 - f1);                // 0 in the gap between two stones
            float stone = shade + crown * 0.12f - (1f - joint) * 0.22f;
            return stone * present;
        }

        /// <summary>Flagstones half a cell deep and a cell long in running bond, each its own shade, with a
        /// dark joint round it and a slight bevel.</summary>
        private static float Flagstones(float x, float y, int seed)
        {
            const int rowTexels = 32;                                  // half a cell
            const int stoneTexels = 64;                                // a cell
            int row = (int)Math.Floor(y / rowTexels);
            float shift = (row & 1) == 0 ? 0f : stoneTexels * 0.5f;
            float sx = x + shift;
            int col = (int)Math.Floor(sx / stoneTexels);
            float fx = sx - col * stoneTexels, fy = y - row * rowTexels;
            float edge = Math.Min(Math.Min(fx, stoneTexels - fx), Math.Min(fy, rowTexels - fy));
            int id = Mod(row, Size / rowTexels) * 131 + Mod(col, Size / stoneTexels);
            float shade = (Hash01(id, 5, seed) - 0.5f) * 0.18f;
            float joint = Smooth(1.0f, 2.5f, edge);                    // texels from the joint
            float bevel = Smooth(2.5f, 7f, edge);
            return shade - (1f - joint) * 0.30f + bevel * 0.05f - 0.03f;
        }

        // ------------------------------------------------------------------ noise, all periodic over a tile

        /// <summary>
        /// Worley (cellular) noise: distances, in lattice cells, to the nearest and second-nearest of one
        /// jittered point per lattice cell, <paramref name="density"/> cells to a tile edge, and the nearest
        /// point's id. Periodic over the tile.
        /// </summary>
        public static void Worley(float x, float y, int density, int seed, out float f1, out float f2, out int id)
        {
            float cellSize = (float)Size / density;
            float u = x / cellSize, v = y / cellSize;
            int cx = (int)Math.Floor(u), cy = (int)Math.Floor(v);
            f1 = 9f; f2 = 9f; id = 0;
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int ix = cx + dx, iy = cy + dy;
                    int hx = Mod(ix, density), hy = Mod(iy, density);
                    float px = ix + 0.1f + 0.8f * Hash01(hx, hy, seed);
                    float py = iy + 0.1f + 0.8f * Hash01(hx, hy, seed + 1);
                    float d = (float)Math.Sqrt((u - px) * (u - px) + (v - py) * (v - py));
                    if (d < f1) { f2 = f1; f1 = d; id = hy * density + hx; }
                    else if (d < f2) f2 = d;
                }
        }

        /// <summary>Three octaves of value noise in 0..1, <paramref name="period"/> lattice cells to a tile
        /// edge at the first octave. Periodic over the tile.</summary>
        public static float Fbm(float x, float y, int period, int seed)
        {
            float u = x / Size * period, v = y / Size * period;
            return ValueNoise(u, v, period, seed) * 0.57f
                   + ValueNoise(u * 2f, v * 2f, period * 2, seed + 1) * 0.29f
                   + ValueNoise(u * 4f, v * 4f, period * 4, seed + 2) * 0.14f;
        }

        private static float ValueNoise(float u, float v, int period, int seed)
        {
            int ix = (int)Math.Floor(u), iy = (int)Math.Floor(v);
            float fx = u - ix, fy = v - iy;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);
            float a = Hash01(Mod(ix, period), Mod(iy, period), seed);
            float b = Hash01(Mod(ix + 1, period), Mod(iy, period), seed);
            float c = Hash01(Mod(ix, period), Mod(iy + 1, period), seed);
            float d = Hash01(Mod(ix + 1, period), Mod(iy + 1, period), seed);
            float top = a + (b - a) * fx, bottom = c + (d - c) * fx;
            return top + (bottom - top) * fy;
        }

        /// <summary>A hash of three integers in [0, 1).</summary>
        public static float Hash01(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)x * 0x8da6b343u ^ (uint)y * 0xd8163841u ^ (uint)seed * 0xcb1ab31fu;
                h ^= h >> 13;
                h *= 0x5bd1e995u;
                h ^= h >> 15;
                return (h & 0xffffff) / 16777216f;
            }
        }

        private static float Smooth(float edge0, float edge1, float x)
        {
            float t = (x - edge0) / (edge1 - edge0);
            t = t < 0f ? 0f : t > 1f ? 1f : t;
            return t * t * (3f - 2f * t);
        }

        private static int Mod(int a, int n) => ((a % n) + n) % n;

        private static int Wrap(int texel) => Mod(texel, Size);
    }
}
