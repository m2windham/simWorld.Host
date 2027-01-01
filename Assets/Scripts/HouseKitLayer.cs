using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SimWorldHost
{
    /// <summary>
    /// Draws the <see cref="HouseKit"/> pieces over the map's houses: built once per roof rebuild from the blocks on
    /// show and the dwelling plots, drawn instanced every frame, one batch per piece. A piece with no art in
    /// <c>Resources/Kits/House</c> is skipped, so the roof under it still draws as it did before the kit.
    /// </summary>
    public sealed class HouseKitLayer
    {
        private sealed class Art
        {
            public Mesh Mesh;
            public Material Material;
            public Matrix4x4 Child;
        }

        private readonly Dictionary<string, Art> _art = new Dictionary<string, Art>();
        private readonly Dictionary<string, List<Matrix4x4>> _batches = new Dictionary<string, List<Matrix4x4>>();
        private readonly List<HouseKit.Placed> _placed = new List<HouseKit.Placed>();
        private readonly Matrix4x4[] _scratch = new Matrix4x4[1023];
        private bool _loaded;

        /// <summary>How many pieces were placed by the last rebuild, art or not. For a test.</summary>
        public int Placed => _placed.Count;

        public void Clear()
        {
            _placed.Clear();
            foreach (List<Matrix4x4> list in _batches.Values) list.Clear();
        }

        /// <summary>Lays the kit over <paramref name="shown"/> (the roof blocks on show; a lifted roof is not one,
        /// so its house shows bare walls) and the walls of every plot under one of them.</summary>
        public void Rebuild(IReadOnlyList<RoofBlocks.Block> shown, IReadOnlyList<bool> earthenByPalette, IReadOnlyList<RoofBlocks.Plot> plots)
        {
            Clear();
            if (shown == null) return;
            for (int i = 0; i < shown.Count; i++)
            {
                RoofBlocks.Block b = shown[i];
                bool earthen = b.PaletteIndex < earthenByPalette.Count && earthenByPalette[b.PaletteIndex];
                bool over = RoofBlocks.PlotOver(b, plots, out RoofBlocks.Plot plot);
                int style = earthen || !b.IsRectangle || !over ? 0 : plot.Style;
                HouseKit.PlaceRoof(b, RoofBlocks.FormOf(b, earthen, plots), style, earthen, _placed, over && plot.IsPublic);
            }
            if (plots != null)
            {
                for (int p = 0; p < plots.Count; p++)
                {
                    for (int i = 0; i < shown.Count; i++)
                    {
                        if (!plots[p].Overlaps(shown[i])) continue;
                        HouseKit.PlaceWalls(plots[p], _placed, HouseKit.SharesSide(plots[p], plots, true),
                            HouseKit.SharesSide(plots[p], plots, false));
                        break;
                    }
                }
            }

            for (int i = 0; i < _placed.Count; i++)
            {
                HouseKit.Placed pl = _placed[i];
                Art art = ArtFor(pl.Key);
                if (art == null) continue;
                if (!_batches.TryGetValue(pl.Key, out List<Matrix4x4> list)) _batches[pl.Key] = list = new List<Matrix4x4>();
                list.Add(pl.Matrix * art.Child);
            }
        }

        /// <summary>Draws every piece. Wall dressing is left out past <see cref="HouseKit.WallDressingMaxViewSize"/>,
        /// and comes down with the walls the cutaway lowers in front of <paramref name="focus"/> when
        /// <paramref name="cutting"/>.</summary>
        public void Draw(Bounds bounds, float viewSize, bool cutting, Vector2Int focus)
        {
            bool dressing = viewSize <= HouseKit.WallDressingMaxViewSize;
            Matrix4x4 squash = Matrix4x4.Scale(new Vector3(1f, MapRenderer.CutawayHeight, 1f));
            foreach (KeyValuePair<string, List<Matrix4x4>> kv in _batches)
            {
                List<Matrix4x4> list = kv.Value;
                if (list.Count == 0) continue;
                bool wall = HouseKit.IsWallDressing(kv.Key);
                if (wall && !dressing) continue;
                Art art = _art[kv.Key];
                var rp = new RenderParams(art.Material)
                {
                    worldBounds = bounds,
                    shadowCastingMode = ShadowCastingMode.On,
                    receiveShadows = true,
                    lightProbeUsage = LightProbeUsage.Off,
                };
                for (int start = 0; start < list.Count; start += _scratch.Length)
                {
                    int n = Mathf.Min(_scratch.Length, list.Count - start);
                    list.CopyTo(start, _scratch, 0, n);
                    if (wall && cutting)
                    {
                        for (int i = 0; i < n; i++)
                            _scratch[i] = Storeys.Cut(_scratch[i], focus, squash, MapRenderer.CutawayDepth, MapRenderer.CutawayHalfWidth);
                    }
                    Graphics.RenderMeshInstanced(rp, art.Mesh, 0, _scratch, n);
                }
            }
        }

        /// <summary>A piece's mesh, material and the model's own child transform (the exporter's scale and turn),
        /// as <see cref="MapRenderer"/> takes them for a thing; null when the piece has no art.</summary>
        private Art ArtFor(string key)
        {
            if (!_loaded)
            {
                _loaded = true;
                foreach (string piece in HouseKit.Pieces) _art[piece] = Load(piece);
            }
            return _art.TryGetValue(key, out Art a) ? a : null;
        }

        private static Art Load(string piece)
        {
            var prefab = Resources.Load<GameObject>(HouseKit.Folder + "/" + piece);
            if (prefab == null) return null;
            foreach (MeshRenderer r in prefab.GetComponentsInChildren<MeshRenderer>(true))
            {
                MeshFilter f = r.GetComponent<MeshFilter>();
                if (f == null || f.sharedMesh == null || r.sharedMaterial == null) continue;
                return new Art { Mesh = f.sharedMesh, Material = r.sharedMaterial, Child = r.transform.localToWorldMatrix };
            }
            return null;
        }
    }
}
