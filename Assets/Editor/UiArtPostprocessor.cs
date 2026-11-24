using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace SimWorldHost.EditorTools
{
    /// <summary>
    /// Import settings for the generated 2D art (<c>tools/art2d/</c>), so a PNG dropped in the right folder
    /// arrives ready to use and nobody edits a <c>.meta</c> by hand:
    /// <list type="bullet">
    /// <item><c>Assets/Art/UI/</c>: single sprites, uncompressed, no mips, at the pixels-per-unit and with the
    /// 9-slice borders <c>Assets/Art/UI/slices.json</c> gives (the generator writes it; the art is authored at 2x,
    /// so 200 ppu draws it at reference size).</item>
    /// <item><c>Assets/Art/Icons/</c>: single sprites, uncompressed, mipmapped so a 64 px icon shown at 32 stays
    /// clean.</item>
    /// <item><c>Assets/Art/Terrain/</c>: <c>GroundSplotch</c> is data (linear, repeat); decals sRGB and clamped;
    /// overlays sRGB and repeating.</item>
    /// </list>
    /// After editing <c>slices.json</c>, reimport <c>Assets/Art/UI</c> so the borders follow.
    /// </summary>
    public sealed class UiArtPostprocessor : AssetPostprocessor
    {
        public const string UiRoot = "Assets/Art/UI/Resources/UI/";
        public const string IconRoot = "Assets/Art/Icons/";
        public const string TerrainRoot = "Assets/Art/Terrain/";
        public const string SlicesPath = "Assets/Art/UI/slices.json";

        [Serializable]
        private sealed class SliceTable
        {
            public int pixelsPerUnit = 200;
            public SliceItem[] items = Array.Empty<SliceItem>();
        }

        [Serializable]
        private sealed class SliceItem
        {
            public string name;
            public int left, top, right, bottom;
        }

        private void OnPreprocessTexture()
        {
            var importer = (TextureImporter)assetImporter;
            string path = assetPath.Replace('\\', '/');

            if (path.StartsWith(UiRoot, StringComparison.Ordinal))
            {
                SliceTable table = ReadSlices();
                Sprite(importer, table.pixelsPerUnit, mips: false);
                string key = Path.ChangeExtension(path.Substring(UiRoot.Length), null);
                if (Borders(table).TryGetValue(key, out Vector4 border)) importer.spriteBorder = border;
            }
            else if (path.StartsWith(IconRoot, StringComparison.Ordinal))
            {
                Sprite(importer, 100f, mips: true);
            }
            else if (path.StartsWith(TerrainRoot, StringComparison.Ordinal))
            {
                bool data = Path.GetFileNameWithoutExtension(path) == "GroundSplotch";
                importer.textureType = TextureImporterType.Default;
                importer.sRGBTexture = !data;
                importer.alphaIsTransparency = !data;
                importer.alphaSource = TextureImporterAlphaSource.FromInput;
                importer.mipmapEnabled = true;
                importer.wrapMode = path.Contains("/Decals/") ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
                importer.filterMode = FilterMode.Trilinear;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.npotScale = TextureImporterNPOTScale.None;
            }
        }

        private static void Sprite(TextureImporter importer, float pixelsPerUnit, bool mips)
        {
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = pixelsPerUnit;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = mips;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Bilinear;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.npotScale = TextureImporterNPOTScale.None;
        }

        private static SliceTable ReadSlices()
        {
            if (!File.Exists(SlicesPath)) return new SliceTable();
            return JsonUtility.FromJson<SliceTable>(File.ReadAllText(SlicesPath)) ?? new SliceTable();
        }

        /// <summary>The table as Unity's sprite borders: (left, bottom, right, top), in source pixels.</summary>
        private static Dictionary<string, Vector4> Borders(SliceTable table)
        {
            var borders = new Dictionary<string, Vector4>(StringComparer.Ordinal);
            foreach (SliceItem item in table.items)
                borders[item.name] = new Vector4(item.left, item.bottom, item.right, item.top);
            return borders;
        }
    }
}
