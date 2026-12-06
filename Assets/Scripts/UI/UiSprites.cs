using System.Collections.Generic;
using UnityEngine;

namespace SimWorldHost.UI
{
    /// <summary>
    /// White 9-slice sprites made in code for the themes' corners and edges (<see cref="UiTheme.CardRadius"/>,
    /// <see cref="UiTheme.FrameRadius"/>, <see cref="UiTheme.Border"/>), tinted by <c>Image.color</c> like every
    /// other fill. Made once per shape and kept; no asset to keep in step with a theme. A sprite is 1 texel per
    /// reference pixel (100 ppu against the canvas's 100 reference ppu), so a radius of 12 is 12 reference pixels.
    /// </summary>
    public static class UiSprites
    {
        private const float PixelsPerUnit = 100f;
        private static readonly Dictionary<int, Sprite> Cache = new Dictionary<int, Sprite>();

        /// <summary>A filled rounded rectangle; radius 0 is a plain square fill. A rough border chips the corners.</summary>
        public static Sprite Fill(int radius, UiBorder border) => Get(radius, 0, border);

        /// <summary>Only the edge of a rounded rectangle, <paramref name="width"/> texels wide; a rough border breaks it
        /// into uneven dashes.</summary>
        public static Sprite Ring(int radius, int width, UiBorder border) => Get(radius, Mathf.Max(1, width), border);

        /// <summary>A filled circle (dots, the era ring's track) at <paramref name="size"/> texels.</summary>
        public static Sprite Disc(int size) => Get(size / 2, -1, UiBorder.Solid);

        private static Sprite Get(int radius, int ring, UiBorder border)
        {
            radius = Mathf.Clamp(radius, 0, 32);
            int key = radius * 10000 + (ring + 1) * 10 + (int)border;
            if (Cache.TryGetValue(key, out Sprite cached) && cached != null) return cached;

            bool disc = ring < 0;
            // Room for the corner on each side plus a stretchable middle; the rough edge's dashes need a run of
            // texels along the edge to show, so it gets a longer one.
            int edge = Mathf.Max(radius, 2) + 2;
            int middle = border == UiBorder.Rough ? 16 : 4;
            int size = disc ? Mathf.Max(2, radius * 2) : edge * 2 + middle;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "UiSprite" + key,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave,
            };
            var pixels = new Color32[size * size];
            float r = disc ? size * 0.5f : radius;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float a = disc ? DiscAlpha(x, y, size) : Alpha(x, y, size, r, ring, border);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(Mathf.Clamp01(a) * 255f));
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);

            float b = disc ? 0f : edge;
            Sprite sprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), PixelsPerUnit, 0,
                SpriteMeshType.FullRect, new Vector4(b, b, b, b));
            sprite.name = texture.name;
            sprite.hideFlags = HideFlags.DontSave;
            Cache[key] = sprite;
            return sprite;
        }

        private static float DiscAlpha(int x, int y, int size)
        {
            float c = size * 0.5f;
            float d = Mathf.Sqrt((x + 0.5f - c) * (x + 0.5f - c) + (y + 0.5f - c) * (y + 0.5f - c));
            return c - d + 0.5f;
        }

        // Coverage of texel (x, y) by the rounded rect, antialiased over one texel; for a ring, minus the rect inset
        // by the ring's width.
        private static float Alpha(int x, int y, int size, float radius, int ring, UiBorder border)
        {
            float outer = Inside(x, y, size, radius, 0f);
            if (border == UiBorder.Rough)
            {
                // Chipped corners: the corner texels nearest the diagonal are knocked back.
                int cx = Mathf.Min(x, size - 1 - x), cy = Mathf.Min(y, size - 1 - y);
                if (cx + cy < 2) outer *= 0.25f;
            }
            if (ring == 0) return outer;
            float inner = Inside(x, y, size, Mathf.Max(0f, radius - ring), ring);
            float a = outer * (1f - inner);
            if (border == UiBorder.Rough)
            {
                // Uneven dashes along the straight runs: 5 on, 2 off, offset per side, so the slice's middle shows
                // a broken line wherever it is stretched or tiled.
                int along = (x < ring || x >= size - ring) ? y : x;
                if ((along + (x < ring ? 1 : 3)) % 7 >= 5) a *= 0.2f;
            }
            return a;
        }

        private static float Inside(int x, int y, int size, float radius, float inset)
        {
            float px = x + 0.5f, py = y + 0.5f;
            float min = inset, max = size - inset;
            if (px < min || py < min || px > max || py > max) return 0f;
            if (radius <= 0f) return Mathf.Clamp01(Mathf.Min(Mathf.Min(px - min, max - px), Mathf.Min(py - min, max - py)) + 0.5f);
            float qx = Mathf.Max(Mathf.Max(min + radius - px, px - (max - radius)), 0f);
            float qy = Mathf.Max(Mathf.Max(min + radius - py, py - (max - radius)), 0f);
            float d = Mathf.Sqrt(qx * qx + qy * qy);
            float edgeDist = qx > 0f && qy > 0f ? radius - d : Mathf.Min(Mathf.Min(px - min, max - px), Mathf.Min(py - min, max - py));
            return Mathf.Clamp01(edgeDist + 0.5f);
        }
    }
}
