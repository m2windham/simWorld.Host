using System.Collections.Generic;

using UnityEngine;
using UnityEngine.Rendering;

namespace SimWorldHost
{
    /// <summary>
    /// Snow lying on the ground: one quad over the whole map, drawn just above the terrain by
    /// <see cref="MapRenderer"/>, whose opacity follows each cell's snow depth (RimWorld:
    /// <c>SectionLayer_Snow</c>, which tints a section's vertices by <c>SnowGrid.GetDepth</c>).
    ///
    /// <para/><b>Redrawn only when the snow changes.</b> RimWorld dirties the snow section layer from
    /// <c>SnowGrid.CheckVisualOrPathCostChange</c>; here the trigger is a version number, the way the
    /// terrain and roof layers arrive (<c>MapViewVersions</c>). <see cref="Apply"/> with the version it already
    /// holds returns at once without reading a cell; a new version re-maps every cell into a reused byte
    /// array and uploads the texture only if some cell's opacity byte actually moved, so snow creeping by less
    /// than one 255th costs a compare and no upload. Per frame the overlay costs one draw, or nothing while
    /// no cell holds snow. Nothing here allocates after the first <see cref="Apply"/> on a map of a given size.
    ///
    /// <para/><b>Where the depths come from.</b> The map seam's <c>SnowLayer</c>: <c>MapViewSnapshot.Snow</c> on
    /// first open and <c>MapViewDelta.Snow</c> whenever <c>MapViewTracker.SnowVersion</c> moved (a cell crossed
    /// one of the core's fixed depth steps or a snow category), handed in by <see cref="MapRenderer.SetSnowDepths"/>.
    /// </summary>
    public sealed class SnowOverlay
    {
        /// <summary>Shader the overlay draws with; lives under <c>Resources/Shaders</c> so a player build keeps it.</summary>
        public const string ShaderName = "SimWorld/SnowOverlay";

        /// <summary>
        /// Below this depth nothing is drawn: the core's <c>SnowUtility.GetSnowCategory</c> calls it no snow
        /// (under 0.03), so the overlay agrees with the inspector and the path cost about where snow lies.
        /// </summary>
        public const float VisibleFromDepth = 0.03f;

        /// <summary>Opacity of the thinnest snow drawn: a dusting the eye can find, not a full coat.</summary>
        public const float MinAlpha = 0.25f;

        /// <summary>Opacity of the deepest snow: the ground's colour still shows faintly through it.</summary>
        public const float MaxAlpha = 0.92f;

        /// <summary>Height above the ground: over the water glint, under filth and roofs.</summary>
        public const float Height = 0.015f;

        private static readonly int SnowTexId = Shader.PropertyToID("_SnowTex");
        private static readonly int NoiseTexId = Shader.PropertyToID("_NoiseTex");
        private static readonly int MapSizeId = Shader.PropertyToID("_MapSize");

        private Texture2D _tex;
        private byte[] _alpha;
        private Material _mat;
        private Texture _noise;
        private bool _shaderMissing;
        private int _version;
        private bool _hasVersion;
        private int _sizeX;
        private int _sizeZ;

        /// <summary>Whether any cell holds visible snow; while false the overlay is not drawn at all.</summary>
        public bool HasSnow { get; private set; }

        /// <summary>The version last applied; meaningless while nothing has been.</summary>
        public int Version => _version;

        /// <summary>Times the texture has been uploaded. Public so a test can see a redraw happen or not.</summary>
        public int UploadCount { get; private set; }

        /// <summary>The opacity byte of one cell as last applied (0 when nothing has been applied).</summary>
        public byte AlphaAt(int x, int z) =>
            _alpha == null || x < 0 || z < 0 || x >= _sizeX || z >= _sizeZ ? (byte)0 : _alpha[z * _sizeX + x];

        /// <summary>The texture the overlay samples, one texel per cell (R = opacity); null before any snow.</summary>
        public Texture2D Texture => _tex;

        /// <summary>
        /// Opacity for a depth of snow, 0..1: nothing below <see cref="VisibleFromDepth"/>, then rising linearly
        /// from <see cref="MinAlpha"/> to <see cref="MaxAlpha"/> at depth 1. Out-of-range and NaN depths clamp.
        /// </summary>
        public static float AlphaFor(float depth)
        {
            if (!(depth >= VisibleFromDepth)) return 0f;   // also catches NaN
            if (depth >= 1f) return MaxAlpha;
            float t = (depth - VisibleFromDepth) / (1f - VisibleFromDepth);
            return MinAlpha + (MaxAlpha - MinAlpha) * t;
        }

        /// <summary><see cref="AlphaFor"/> as the byte the texture stores.</summary>
        public static byte AlphaByteFor(float depth) => (byte)Mathf.RoundToInt(AlphaFor(depth) * 255f);

        /// <summary>
        /// Takes the snow at <paramref name="version"/>: <paramref name="depths"/> holds one depth per cell, row
        /// by row from (0,0) (the core's cell index order). Returns whether the texture was uploaded. The same
        /// version on a map of the same size is skipped unread; a changed version re-maps the cells and uploads
        /// only if an opacity byte moved.
        /// </summary>
        public bool Apply(int version, int sizeX, int sizeZ, IReadOnlyList<float> depths)
        {
            bool resized = _alpha == null || sizeX != _sizeX || sizeZ != _sizeZ;
            if (!resized && _hasVersion && version == _version) return false;
            _version = version;
            _hasVersion = true;

            int n = sizeX * sizeZ;
            if (resized)
            {
                _sizeX = sizeX;
                _sizeZ = sizeZ;
                _alpha = new byte[n];
            }

            bool changed = resized;
            bool any = false;
            for (int i = 0; i < n; i++)
            {
                byte a = AlphaByteFor(depths[i]);
                if (a != _alpha[i]) { _alpha[i] = a; changed = true; }
                any |= a != 0;
            }
            HasSnow = any;
            if (!changed) return false;

            Upload();
            return true;
        }

        /// <summary>Gives the overlay the ground's baked noise, which warps the snow's edge so it is not a grid.</summary>
        public void SetNoise(Texture noise)
        {
            if (_mat != null && noise != null) _mat.SetTexture(NoiseTexId, noise);
            _noise = noise;
        }

        private void Upload()
        {
            if (_tex == null || _tex.width != _sizeX || _tex.height != _sizeZ)
            {
                DestroyObject(_tex);
                // Bilinear on purpose: snow is land register (AGENTS.md section 3), so its edge is soft.
                _tex = new Texture2D(_sizeX, _sizeZ, TextureFormat.R8, false)
                {
                    name = "SimWorld/Snow",
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                };
            }
            _tex.SetPixelData(_alpha, 0);
            _tex.Apply(false);
            UploadCount++;

            if (_mat == null && !_shaderMissing)
            {
                // Found by name like the water glint: a missing shader costs the snow, never the map.
                Shader shader = Shader.Find(ShaderName);
                if (shader == null) _shaderMissing = true;
                // One queue under the roof overlay: both cover the whole map with the same bounds, so distance
                // sorting cannot order them, and roofs must lie over the snow they keep off.
                else _mat = new Material(shader) { name = "SimWorld/SnowMat", renderQueue = (int)RenderQueue.Transparent - 1 };
            }
            if (_mat != null)
            {
                _mat.SetTexture(SnowTexId, _tex);
                _mat.SetVector(MapSizeId, new Vector4(_sizeX, _sizeZ, 0f, 0f));
                if (_noise != null) _mat.SetTexture(NoiseTexId, _noise);
            }
        }

        /// <summary>One draw over the map, or none while no cell holds snow.</summary>
        public void Draw(Mesh groundQuad, Bounds bounds)
        {
            if (!HasSnow || _mat == null) return;
            Graphics.RenderMesh(
                new RenderParams(_mat) { worldBounds = bounds, shadowCastingMode = ShadowCastingMode.Off },
                groundQuad, 0,
                Matrix4x4.TRS(new Vector3(0f, Height, 0f), Quaternion.identity, new Vector3(_sizeX, 1f, _sizeZ)));
        }

        /// <summary>Forgets the map: the next <see cref="Apply"/> starts from bare ground.</summary>
        public void Clear()
        {
            DestroyObject(_tex);
            _tex = null;
            _alpha = null;
            _hasVersion = false;
            _sizeX = 0;
            _sizeZ = 0;
            HasSnow = false;
        }

        private static void DestroyObject(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Object.Destroy(o);
            else Object.DestroyImmediate(o);
        }
    }
}
