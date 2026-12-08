using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SimWorldHost
{
    /// <summary>
    /// The map's edge as a model maker would finish it: the land cut clean as a block of earth (turf, topsoil,
    /// subsoil with stones, bedrock), water cut as clear resin, the block sitting on a wooden plinth, the plinth
    /// on a table. Before this the map stopped at a flat dark colour, which read as the world ending; a
    /// diorama's edge reads as the edge of the model, which is what the god view is.
    ///
    /// <para/>Three pieces in one mesh, told apart by UV.x (<see cref="Earth"/>, <see cref="PlinthTop"/>,
    /// <see cref="PlinthSide"/>, <see cref="Table"/>), drawn in one call. Everything is lit by the same sun and
    /// moon as the map, so the table goes dark at night with the land instead of glowing like a backdrop.
    /// </summary>
    public sealed class DioramaBase : IDisposable
    {
        public const string ShaderName = "SimWorld/DioramaBase";

        /// <summary>How deep the earth block is cut, in cells.</summary>
        public const float EarthDepth = 2.6f;
        /// <summary>How far the plinth stands out past the earth on every side.</summary>
        public const float PlinthMargin = 1.4f;
        /// <summary>How tall the plinth is.</summary>
        public const float PlinthHeight = 0.9f;
        /// <summary>How far the table runs past the plinth, beyond any view the camera allows.</summary>
        public const float TableReach = 900f;

        private static readonly int ShapeId = Shader.PropertyToID("_Shape");

        public const float Earth = 0f, PlinthTop = 1f, PlinthSide = 2f, Table = 3f;

        /// <summary>The table's height: the plinth's foot.</summary>
        public static float TableY => -(EarthDepth + PlinthHeight);

        private Mesh _mesh;
        private Material _material;
        private int _sizeX, _sizeZ;

        public void SetMap(int sizeX, int sizeZ)
        {
            if (sizeX == _sizeX && sizeZ == _sizeZ && _mesh != null) return;
            _sizeX = sizeX;
            _sizeZ = sizeZ;
            if (_mesh != null) UnityEngine.Object.Destroy(_mesh);
            _mesh = BuildMesh(sizeX, sizeZ);
        }

        public void Clear()
        {
            _sizeX = _sizeZ = 0;
            if (_mesh != null) UnityEngine.Object.Destroy(_mesh);
            _mesh = null;
        }

        public void Draw()
        {
            if (_mesh == null || !EnsureMaterial()) return;
            var rp = new RenderParams(_material)
            {
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = true,
                worldBounds = _mesh.bounds,
            };
            Graphics.RenderMesh(rp, _mesh, 0, Matrix4x4.identity);
        }

        private bool EnsureMaterial()
        {
            if (_material != null) return true;
            Shader shader = Shader.Find(ShaderName);
            if (shader == null) return false;
            _material = new Material(shader) { name = "SimWorld/DioramaBase (runtime)" };
            _material.SetVector(ShapeId, new Vector4(EarthDepth, PlinthMargin, PlinthHeight, 0f));
            return true;
        }

        /// <summary>The raw quads, for the mesh and for tests: corners A, B along the bottom, C, D above them.</summary>
        public readonly struct Quad
        {
            public Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, float part)
            {
                A = a; B = b; C = c; D = d; Normal = normal; Part = part;
            }

            public Vector3 A { get; }
            public Vector3 B { get; }
            public Vector3 C { get; }
            public Vector3 D { get; }
            public Vector3 Normal { get; }
            public float Part { get; }
        }

        /// <summary>
        /// The quads of the base round a map <paramref name="sizeX"/> by <paramref name="sizeZ"/> cells whose
        /// ground lies at y = 0 over [0, sizeX] by [0, sizeZ].
        /// </summary>
        public static List<Quad> Quads(int sizeX, int sizeZ)
        {
            var quads = new List<Quad>(16);
            float x0 = 0f, x1 = sizeX, z0 = 0f, z1 = sizeZ;
            float y0 = 0f, y1 = -EarthDepth, y2 = TableY;
            float m = PlinthMargin;
            float px0 = x0 - m, px1 = x1 + m, pz0 = z0 - m, pz1 = z1 + m;

            // The earth block's four faces, each from the ground down to the plinth.
            quads.Add(SideX(x0, z0, z1, y0, y1, -1f, Earth));
            quads.Add(SideX(x1, z0, z1, y0, y1, +1f, Earth));
            quads.Add(SideZ(z0, x0, x1, y0, y1, -1f, Earth));
            quads.Add(SideZ(z1, x0, x1, y0, y1, +1f, Earth));

            // The plinth's top: a frame round the earth block, as four strips that meet at the corners.
            quads.Add(Flat(px0, x1 + m, pz0, z0, y1, PlinthTop));
            quads.Add(Flat(px0, x1 + m, z1, pz1, y1, PlinthTop));
            quads.Add(Flat(px0, x0, z0, z1, y1, PlinthTop));
            quads.Add(Flat(x1, px1, z0, z1, y1, PlinthTop));

            // The plinth's sides.
            quads.Add(SideX(px0, pz0, pz1, y1, y2, -1f, PlinthSide));
            quads.Add(SideX(px1, pz0, pz1, y1, y2, +1f, PlinthSide));
            quads.Add(SideZ(pz0, px0, px1, y1, y2, -1f, PlinthSide));
            quads.Add(SideZ(pz1, px0, px1, y1, y2, +1f, PlinthSide));

            // The table, under everything, out past any view.
            float r = TableReach + Mathf.Max(sizeX, sizeZ);
            float cx = sizeX * 0.5f, cz = sizeZ * 0.5f;
            quads.Add(Flat(cx - r, cx + r, cz - r, cz + r, y2, Table));
            return quads;
        }

        private static Quad SideX(float x, float za, float zb, float yTop, float yBottom, float facing, float part)
        {
            var n = new Vector3(facing, 0f, 0f);
            var a = new Vector3(x, yBottom, za);
            var b = new Vector3(x, yBottom, zb);
            var c = new Vector3(x, yTop, za);
            var d = new Vector3(x, yTop, zb);
            return new Quad(a, b, c, d, n, part);
        }

        private static Quad SideZ(float z, float xa, float xb, float yTop, float yBottom, float facing, float part)
        {
            var n = new Vector3(0f, 0f, facing);
            var a = new Vector3(xa, yBottom, z);
            var b = new Vector3(xb, yBottom, z);
            var c = new Vector3(xa, yTop, z);
            var d = new Vector3(xb, yTop, z);
            return new Quad(a, b, c, d, n, part);
        }

        private static Quad Flat(float xa, float xb, float za, float zb, float y, float part) =>
            new Quad(new Vector3(xa, y, za), new Vector3(xb, y, za), new Vector3(xa, y, zb), new Vector3(xb, y, zb),
                Vector3.up, part);

        /// <summary>
        /// Whether triangle (A, C, B) faces the quad's normal, by Unity's rule that triangle (v0, v1, v2) faces
        /// Cross(v1 - v0, v2 - v0). If not, the mesh winds the quad the other way.
        /// </summary>
        public static bool WoundToNormal(in Quad q) =>
            Vector3.Dot(Vector3.Cross(q.C - q.A, q.B - q.A), q.Normal) > 0f;

        /// <summary>The base as one mesh: each quad two triangles, wound to face its normal.</summary>
        public static Mesh BuildMesh(int sizeX, int sizeZ)
        {
            List<Quad> quads = Quads(sizeX, sizeZ);
            var verts = new Vector3[quads.Count * 4];
            var normals = new Vector3[verts.Length];
            var uvs = new Vector2[verts.Length];
            var tris = new int[quads.Count * 6];
            for (int q = 0; q < quads.Count; q++)
            {
                Quad quad = quads[q];
                int v = q * 4;
                verts[v] = quad.A; verts[v + 1] = quad.B; verts[v + 2] = quad.C; verts[v + 3] = quad.D;
                for (int k = 0; k < 4; k++)
                {
                    normals[v + k] = quad.Normal;
                    uvs[v + k] = new Vector2(quad.Part, 0f);
                }
                int t = q * 6;
                if (WoundToNormal(quad))
                {
                    tris[t] = v; tris[t + 1] = v + 2; tris[t + 2] = v + 1;
                    tris[t + 3] = v + 1; tris[t + 4] = v + 2; tris[t + 5] = v + 3;
                }
                else
                {
                    tris[t] = v; tris[t + 1] = v + 1; tris[t + 2] = v + 2;
                    tris[t + 3] = v + 1; tris[t + 4] = v + 3; tris[t + 5] = v + 2;
                }
            }
            var mesh = new Mesh { name = "SimWorld/DioramaBase" };
            mesh.vertices = verts;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateBounds();
            return mesh;
        }

        public void Dispose()
        {
            Clear();
            if (_material != null) UnityEngine.Object.Destroy(_material);
            _material = null;
        }
    }
}
