using System;
using System.Collections.Generic;
using SimWorld.Defs;
using SimWorld.Map.View;
using UnityEngine;
using UnityEngine.Rendering;

namespace SimWorldHost
{
    /// <summary>One tuft on a cell: where it stands (world xz), its turn, and its size in cells.</summary>
    public readonly struct TuftSpot
    {
        public TuftSpot(float x, float z, float yaw, float height, float width)
        {
            X = x; Z = z; Yaw = yaw; Height = height; Width = width;
        }

        public float X { get; }
        public float Z { get; }
        /// <summary>Degrees about the vertical.</summary>
        public float Yaw { get; }
        public float Height { get; }
        public float Width { get; }
    }

    /// <summary>
    /// Where tufts of grass stand: a pure function of the cell and its kind of ground, so the same meadow has
    /// the same tufts across frames, saves and machines (no random roll, as VisualRegistry picks variants).
    ///
    /// <para/>Real grass grows in clumps, not on a grid, so the count per cell follows a smooth noise a few cells
    /// across: a meadow has thick patches and thin ones. Marsh grows reeds, taller and fewer.
    /// </summary>
    public static class TuftPlacement
    {
        /// <summary>Most tufts one cell can hold.</summary>
        public const int MaxPerCell = 4;

        /// <summary>Smooth noise in [0,1], about five cells across: where the grass is thick.</summary>
        public static float Clump(int x, int z)
        {
            const float scale = 1f / 5f;
            float fx = x * scale, fz = z * scale;
            int ix = (int)Math.Floor(fx), iz = (int)Math.Floor(fz);
            float tx = Smooth(fx - ix), tz = Smooth(fz - iz);
            float a = GroundDetailTextures.Hash01(ix, iz, 4111);
            float b = GroundDetailTextures.Hash01(ix + 1, iz, 4111);
            float c = GroundDetailTextures.Hash01(ix, iz + 1, 4111);
            float d = GroundDetailTextures.Hash01(ix + 1, iz + 1, 4111);
            float top = a + (b - a) * tx, bottom = c + (d - c) * tx;
            return top + (bottom - top) * tz;
        }

        private static float Smooth(float t) => t * t * (3f - 2f * t);

        /// <summary>How many tufts cell (x, z) of <paramref name="kind"/> grows: 0 on ground where nothing grows.</summary>
        public static int CountFor(int x, int z, GroundKind kind)
        {
            float clump = Clump(x, z);
            float jitter = GroundDetailTextures.Hash01(x, z, 977) * 0.6f - 0.3f;
            float f = Math.Max(0f, Math.Min(0.999f, clump + jitter));
            switch (kind)
            {
                case GroundKind.Grass: return (int)(f * 4f);          // 0..3
                case GroundKind.LushGrass: return 1 + (int)(f * 4f);  // 1..4
                case GroundKind.Marsh: return (int)(f * 2.5f);        // 0..2 reeds
                default: return 0;
            }
        }

        /// <summary>Adds cell (x, z)'s tufts to <paramref name="into"/>; returns how many.</summary>
        public static int Place(int x, int z, GroundKind kind, List<TuftSpot> into)
        {
            int n = CountFor(x, z, kind);
            bool reeds = kind == GroundKind.Marsh;
            for (int i = 0; i < n; i++)
            {
                int seed = 31 + i * 101;
                float px = x + 0.12f + 0.76f * GroundDetailTextures.Hash01(x, z, seed);
                float pz = z + 0.12f + 0.76f * GroundDetailTextures.Hash01(x, z, seed + 1);
                float yaw = 360f * GroundDetailTextures.Hash01(x, z, seed + 2);
                float s = GroundDetailTextures.Hash01(x, z, seed + 3);
                // A tussock of meadow grass stands about knee high to a third of a metre, reeds near waist high.
                float height = reeds ? 0.5f + 0.2f * s : (kind == GroundKind.LushGrass ? 0.33f : 0.28f) + 0.1f * s;
                float width = reeds ? 0.3f + 0.08f * s : 0.48f + 0.16f * s;
                into.Add(new TuftSpot(px, pz, yaw, height, width));
            }
            return n;
        }
    }

    /// <summary>
    /// Tufts of grass on meadow and marsh at the close zooms (ViewSize up to <see cref="FadeEndViewSize"/>),
    /// drawn instanced, in blocks of 16 by 16 cells, culled to the view. A tuft takes the colour of the ground
    /// it grows from (the same palette texel FidelityTerrain draws), darker at the root and lighter at the tip,
    /// and sways a little. None grows where something stands (buildings, plants, blueprints, frames), nor
    /// under snow. They cast no shadow: at this height a shadow is a few pixels and costs a whole pass.
    /// </summary>
    public sealed class GrassTufts : IDisposable
    {
        public const int Block = 16;
        /// <summary>Below this ViewSize the tufts are full height.</summary>
        public const float FadeStartViewSize = 18f;
        /// <summary>At and above this ViewSize there are none.</summary>
        public const float FadeEndViewSize = 26f;
        public const string ShaderName = "SimWorld/GrassTuft";

        public static readonly int FadeId = Shader.PropertyToID("_SimTuftFade");

        private int _sizeX, _sizeZ, _blocksX, _blocksZ;
        private byte[] _kinds;
        private int[] _blockedCount;
        private readonly Dictionary<int, List<RectInt>> _chunkRects = new Dictionary<int, List<RectInt>>();
        private Matrix4x4[][] _blockMatrices;
        private int[] _blockCounts;
        private bool[] _blockDirty;
        private Bounds[] _blockBounds;
        private int _snowVersion = -1;

        private readonly List<TuftSpot> _spots = new List<TuftSpot>();
        private readonly Plane[] _frustum = new Plane[6];
        private Mesh _mesh;
        private Material _material;

        /// <summary>0 at or above <see cref="FadeEndViewSize"/>, 1 at or below <see cref="FadeStartViewSize"/>.</summary>
        public static float FadeAt(float viewSize) =>
            Mathf.Clamp01((FadeEndViewSize - viewSize) / (FadeEndViewSize - FadeStartViewSize));

        /// <summary>Whether a thing in this category keeps grass off the cells it stands on.</summary>
        public static bool Blocks(ThingCategory category) =>
            category == ThingCategory.Building || category == ThingCategory.Plant ||
            category == ThingCategory.Blueprint || category == ThingCategory.Frame;

        public void SetTerrain(int sizeX, int sizeZ, byte[] kinds)
        {
            bool resized = sizeX != _sizeX || sizeZ != _sizeZ || _blockedCount == null;
            _sizeX = sizeX;
            _sizeZ = sizeZ;
            _kinds = kinds;
            if (resized)
            {
                _blockedCount = new int[sizeX * sizeZ];
                _chunkRects.Clear();
                _blocksX = (sizeX + Block - 1) / Block;
                _blocksZ = (sizeZ + Block - 1) / Block;
                int n = _blocksX * _blocksZ;
                _blockMatrices = new Matrix4x4[n][];
                _blockCounts = new int[n];
                _blockDirty = new bool[n];
                _blockBounds = new Bounds[n];
                for (int bz = 0; bz < _blocksZ; bz++)
                    for (int bx = 0; bx < _blocksX; bx++)
                    {
                        float w = Mathf.Min(Block, sizeX - bx * Block), h = Mathf.Min(Block, sizeZ - bz * Block);
                        _blockBounds[bz * _blocksX + bx] = new Bounds(
                            new Vector3(bx * Block + w * 0.5f, 0.35f, bz * Block + h * 0.5f), new Vector3(w + 1f, 0.9f, h + 1f));
                    }
            }
            MarkAllDirty();
        }

        /// <summary>A chunk's things changed: take its old footprints off the blocked grid, put the new ones on.</summary>
        public void ChunkChanged(MapViewChunk chunk)
        {
            if (_blockedCount == null) return;
            if (_chunkRects.TryGetValue(chunk.Index, out List<RectInt> old))
            {
                foreach (RectInt r in old) Stamp(r, -1);
                old.Clear();
            }
            else
            {
                old = new List<RectInt>();
                _chunkRects[chunk.Index] = old;
            }
            IReadOnlyList<ThingView> things = chunk.Things;
            for (int i = 0; i < things.Count; i++)
            {
                ThingView t = things[i];
                if (!Blocks(t.Category)) continue;
                var r = new RectInt(t.OccupiedMin.x, t.OccupiedMin.z, Math.Max(1, t.OccupiedSize.x), Math.Max(1, t.OccupiedSize.z));
                old.Add(r);
                Stamp(r, +1);
            }
        }

        private void Stamp(RectInt r, int delta)
        {
            int x0 = Math.Max(0, r.xMin), z0 = Math.Max(0, r.yMin);
            int x1 = Math.Min(_sizeX, r.xMax), z1 = Math.Min(_sizeZ, r.yMax);
            if (x0 >= x1 || z0 >= z1) return;
            for (int z = z0; z < z1; z++)
                for (int x = x0; x < x1; x++)
                    _blockedCount[z * _sizeX + x] += delta;
            for (int bz = z0 / Block; bz <= (z1 - 1) / Block; bz++)
                for (int bx = x0 / Block; bx <= (x1 - 1) / Block; bx++)
                    _blockDirty[bz * _blocksX + bx] = true;
        }

        private void MarkAllDirty()
        {
            if (_blockDirty == null) return;
            for (int i = 0; i < _blockDirty.Length; i++) _blockDirty[i] = true;
        }

        public void Clear()
        {
            _sizeX = _sizeZ = 0;
            _kinds = null;
            _blockedCount = null;
            _chunkRects.Clear();
            _blockMatrices = null;
            _blockCounts = null;
            _blockDirty = null;
            _blockBounds = null;
            _snowVersion = -1;
        }

        /// <summary>Draws the tufts in view. Cheap when zoomed out: nothing is drawn or built past the fade.</summary>
        public void Draw(Camera cam, SnowOverlay snow)
        {
            if (_kinds == null || _blockDirty == null) return;
            float fade = FadeAt(cam.orthographic ? cam.orthographicSize : FadeEndViewSize);
            Shader.SetGlobalFloat(FadeId, fade);
            if (fade <= 0f) return;
            if (!EnsureResources()) return;

            int snowVersion = snow != null && snow.HasSnow ? snow.Version : 0;
            if (snowVersion != _snowVersion)
            {
                _snowVersion = snowVersion;
                MarkAllDirty();
            }

            GeometryUtility.CalculateFrustumPlanes(cam, _frustum);
            var rp = new RenderParams(_material)
            {
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = true,
            };
            for (int b = 0; b < _blockBounds.Length; b++)
            {
                if (!GeometryUtility.TestPlanesAABB(_frustum, _blockBounds[b])) continue;
                if (_blockDirty[b]) RebuildBlock(b, snow);
                int n = _blockCounts[b];
                if (n == 0) continue;
                rp.worldBounds = _blockBounds[b];
                Graphics.RenderMeshInstanced(rp, _mesh, 0, _blockMatrices[b], n);
            }
        }

        private void RebuildBlock(int b, SnowOverlay snow)
        {
            _blockDirty[b] = false;
            int bx = b % _blocksX, bz = b / _blocksX;
            int x0 = bx * Block, z0 = bz * Block;
            int x1 = Math.Min(_sizeX, x0 + Block), z1 = Math.Min(_sizeZ, z0 + Block);
            bool snowy = snow != null && snow.HasSnow;
            _spots.Clear();
            for (int z = z0; z < z1; z++)
                for (int x = x0; x < x1; x++)
                {
                    int i = z * _sizeX + x;
                    var kind = (GroundKind)_kinds[i];
                    if (!GroundKinds.Grows(kind) || _blockedCount[i] > 0) continue;
                    if (snowy && snow.AlphaAt(x, z) > 115) continue;
                    TuftPlacement.Place(x, z, kind, _spots);
                }

            Matrix4x4[] m = _blockMatrices[b];
            if (m == null || m.Length < _spots.Count) m = _blockMatrices[b] = new Matrix4x4[Math.Max(_spots.Count, 64)];
            for (int s = 0; s < _spots.Count; s++)
            {
                TuftSpot t = _spots[s];
                m[s] = Matrix4x4.TRS(new Vector3(t.X, 0f, t.Z), Quaternion.Euler(0f, t.Yaw, 0f), new Vector3(t.Width, t.Height, t.Width));
            }
            _blockCounts[b] = _spots.Count;
        }

        private bool EnsureResources()
        {
            if (_material != null && _mesh != null) return true;
            Shader shader = Shader.Find(ShaderName);
            if (shader == null) return false;
            _material = new Material(shader) { name = "SimWorld/GrassTuft (runtime)", enableInstancing = true };
            _mesh = BuildTuftMesh();
            return true;
        }

        /// <summary>
        /// A tuft of seven blades, one unit tall and about one across before its instance scale: each blade a
        /// thin tapering triangle leaning out from the root, the way a tussock fans. UV.y is height up the blade
        /// (0 root, 1 tip), which the shader uses for the colour ramp and the sway.
        /// </summary>
        public static Mesh BuildTuftMesh()
        {
            const int blades = 7;
            var verts = new Vector3[blades * 3];
            var uvs = new Vector2[blades * 3];
            var normals = new Vector3[blades * 3];
            var tris = new int[blades * 3];
            for (int b = 0; b < blades; b++)
            {
                float a = (b / (float)blades + 0.13f * (b % 2)) * Mathf.PI * 2f;
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                var side = new Vector3(-dir.z, 0f, dir.x);
                float root = 0.06f + 0.05f * (b % 3);
                float lean = 0.28f + 0.1f * ((b * 7) % 3);
                float tall = 0.75f + 0.25f * ((b * 3) % 4) / 3f;
                Vector3 basePos = dir * root;
                int v = b * 3;
                verts[v] = basePos - side * 0.13f;
                verts[v + 1] = basePos + side * 0.13f;
                verts[v + 2] = basePos + dir * lean + Vector3.up * tall;
                uvs[v] = new Vector2(0f, 0f);
                uvs[v + 1] = new Vector2(1f, 0f);
                uvs[v + 2] = new Vector2(0.5f, 1f);
                normals[v] = normals[v + 1] = normals[v + 2] = Vector3.up;
                tris[v] = v; tris[v + 1] = v + 2; tris[v + 2] = v + 1;
            }
            var mesh = new Mesh { name = "SimWorld/GrassTuft" };
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.normals = normals;
            mesh.triangles = tris;
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);
            return mesh;
        }

        public void Dispose()
        {
            if (_material != null) UnityEngine.Object.Destroy(_material);
            if (_mesh != null) UnityEngine.Object.Destroy(_mesh);
            _material = null;
            _mesh = null;
        }
    }
}
