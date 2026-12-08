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
    /// <para/>Told apart by UV.x (<see cref="Earth"/>, <see cref="PlinthTop"/>, <see cref="PlinthSide"/>,
    /// <see cref="Table"/>). Everything is lit by the same sun and moon as the map, so the table goes dark at
    /// night with the land instead of glowing like a backdrop.
    ///
    /// <para/><b>It costs nothing when it is not in view.</b> The base is cut into eight pieces, one per side of
    /// the map (its earth face, plinth top and plinth side) and the table as four strips round the plinth, with
    /// no table under the map at all. Each piece is drawn only when its box is in the camera's frustum, so close
    /// up, with the edge off screen, nothing is drawn. It draws after the terrain (render queue 2010), so where
    /// a piece is in view but behind the land, the depth test throws its pixels away before they are shaded.
    /// The first version was one mesh with the table running under the whole map: about 0.55 ms a frame at every
    /// zoom, the edge on screen or not (DougPC, 2026-12-08).
    /// </summary>
    public sealed class DioramaBase : IDisposable
    {
        public const string ShaderName = "SimWorld/DioramaBase";

        /// <summary>How deep the earth block is cut, in cells.</summary>
        public const float EarthDepth = 4f;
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

        /// <summary>The pieces the base is cut into, each drawn only when in view: one per side of the map
        /// (west, east, south, north: earth face, plinth top strip, plinth side), then the table's four strips.</summary>
        public const int PieceCount = 8;
        public const int West = 0, East = 1, South = 2, North = 3, TableWest = 4, TableEast = 5, TableSouth = 6, TableNorth = 7;

        /// <summary>Drawn after the opaque terrain (2000), so land in front of the base hides it before shading.</summary>
        public const int RenderQueue = 2010;

        private readonly Mesh[] _pieces = new Mesh[PieceCount];
        private readonly Plane[] _planes = new Plane[6];
        private Material _material;
        private int _sizeX, _sizeZ;

        /// <summary>How many pieces the last <see cref="Draw"/> drew: 0 when the edge is off screen.</summary>
        public int DrawnLastFrame { get; private set; }

        /// <summary>The pieces' meshes, null before a map; for tests.</summary>
        public IReadOnlyList<Mesh> Pieces => _pieces;

        public void SetMap(int sizeX, int sizeZ)
        {
            if (sizeX == _sizeX && sizeZ == _sizeZ && _pieces[0] != null) return;
            DestroyPieces();
            _sizeX = sizeX;
            _sizeZ = sizeZ;
            Mesh[] built = BuildPieces(sizeX, sizeZ);
            for (int i = 0; i < PieceCount; i++) _pieces[i] = built[i];
        }

        public void Clear()
        {
            _sizeX = _sizeZ = 0;
            DestroyPieces();
            DrawnLastFrame = 0;
        }

        /// <summary>Which pieces are in the frustum <paramref name="planes"/>, as a bit per piece.</summary>
        public int VisibleMask(Plane[] planes)
        {
            int mask = 0;
            for (int i = 0; i < PieceCount; i++)
                if (_pieces[i] != null && GeometryUtility.TestPlanesAABB(planes, _pieces[i].bounds)) mask |= 1 << i;
            return mask;
        }

        /// <summary>The pieces in <paramref name="cam"/>'s view, as a bit per piece.</summary>
        public int VisibleMask(Camera cam)
        {
            GeometryUtility.CalculateFrustumPlanes(cam, _planes);
            return VisibleMask(_planes);
        }

        public void Draw(Camera cam)
        {
            DrawnLastFrame = 0;
            if (_pieces[0] == null || cam == null) return;
            int mask = VisibleMask(cam);
            if (mask == 0 || !EnsureMaterial()) return;
            for (int i = 0; i < PieceCount; i++)
            {
                if ((mask & (1 << i)) == 0) continue;
                var rp = new RenderParams(_material)
                {
                    shadowCastingMode = ShadowCastingMode.Off,
                    receiveShadows = true,
                    worldBounds = _pieces[i].bounds,
                };
                Graphics.RenderMesh(rp, _pieces[i], 0, Matrix4x4.identity);
                DrawnLastFrame++;
            }
        }

        private bool EnsureMaterial()
        {
            if (_material != null) return true;
            Shader shader = Shader.Find(ShaderName);
            if (shader == null) return false;
            _material = new Material(shader) { name = "SimWorld/DioramaBase (runtime)", renderQueue = RenderQueue };
            _material.SetVector(ShapeId, new Vector4(EarthDepth, PlinthMargin, PlinthHeight, 0f));
            return true;
        }

        private void DestroyPieces()
        {
            for (int i = 0; i < PieceCount; i++)
            {
                DestroySafely(_pieces[i]);
                _pieces[i] = null;
            }
        }

        private static void DestroySafely(UnityEngine.Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(o);
            else UnityEngine.Object.DestroyImmediate(o);
        }

        /// <summary>The raw quads, for the mesh and for tests: corners A, B along the bottom, C, D above them.</summary>
        public readonly struct Quad
        {
            public Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, float part, int piece = 0)
            {
                A = a; B = b; C = c; D = d; Normal = normal; Part = part; Piece = piece;
            }

            public Quad InPiece(int piece) => new Quad(A, B, C, D, Normal, Part, piece);

            public Vector3 A { get; }
            public Vector3 B { get; }
            public Vector3 C { get; }
            public Vector3 D { get; }
            public Vector3 Normal { get; }
            public float Part { get; }
            /// <summary>Which of the <see cref="PieceCount"/> pieces the quad is drawn in.</summary>
            public int Piece { get; }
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
            quads.Add(SideX(x0, z0, z1, y0, y1, -1f, Earth).InPiece(West));
            quads.Add(SideX(x1, z0, z1, y0, y1, +1f, Earth).InPiece(East));
            quads.Add(SideZ(z0, x0, x1, y0, y1, -1f, Earth).InPiece(South));
            quads.Add(SideZ(z1, x0, x1, y0, y1, +1f, Earth).InPiece(North));

            // The plinth's top: a frame round the earth block, as four strips that meet at the corners.
            quads.Add(Flat(px0, px1, pz0, z0, y1, PlinthTop).InPiece(South));
            quads.Add(Flat(px0, px1, z1, pz1, y1, PlinthTop).InPiece(North));
            quads.Add(Flat(px0, x0, z0, z1, y1, PlinthTop).InPiece(West));
            quads.Add(Flat(x1, px1, z0, z1, y1, PlinthTop).InPiece(East));

            // The plinth's sides.
            quads.Add(SideX(px0, pz0, pz1, y1, y2, -1f, PlinthSide).InPiece(West));
            quads.Add(SideX(px1, pz0, pz1, y1, y2, +1f, PlinthSide).InPiece(East));
            quads.Add(SideZ(pz0, px0, px1, y1, y2, -1f, PlinthSide).InPiece(South));
            quads.Add(SideZ(pz1, px0, px1, y1, y2, +1f, PlinthSide).InPiece(North));

            // The table, round the plinth and out past any view: four strips, none of it under the map, where
            // it would only ever be hidden.
            float r = TableReach + Mathf.Max(sizeX, sizeZ);
            float cx = sizeX * 0.5f, cz = sizeZ * 0.5f;
            float tx0 = cx - r, tx1 = cx + r, tz0 = cz - r, tz1 = cz + r;
            quads.Add(Flat(tx0, px0, tz0, tz1, y2, Table).InPiece(TableWest));
            quads.Add(Flat(px1, tx1, tz0, tz1, y2, Table).InPiece(TableEast));
            quads.Add(Flat(px0, px1, tz0, pz0, y2, Table).InPiece(TableSouth));
            quads.Add(Flat(px0, px1, pz1, tz1, y2, Table).InPiece(TableNorth));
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

        /// <summary>The base as <see cref="PieceCount"/> meshes: each quad two triangles, wound to face its normal.</summary>
        public static Mesh[] BuildPieces(int sizeX, int sizeZ)
        {
            List<Quad> quads = Quads(sizeX, sizeZ);
            var meshes = new Mesh[PieceCount];
            var verts = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            for (int piece = 0; piece < PieceCount; piece++)
            {
                verts.Clear(); normals.Clear(); uvs.Clear(); tris.Clear();
                foreach (Quad quad in quads)
                {
                    if (quad.Piece != piece) continue;
                    int v = verts.Count;
                    verts.Add(quad.A); verts.Add(quad.B); verts.Add(quad.C); verts.Add(quad.D);
                    for (int k = 0; k < 4; k++)
                    {
                        normals.Add(quad.Normal);
                        uvs.Add(new Vector2(quad.Part, 0f));
                    }
                    if (WoundToNormal(quad))
                    {
                        tris.Add(v); tris.Add(v + 2); tris.Add(v + 1);
                        tris.Add(v + 1); tris.Add(v + 2); tris.Add(v + 3);
                    }
                    else
                    {
                        tris.Add(v); tris.Add(v + 1); tris.Add(v + 2);
                        tris.Add(v + 1); tris.Add(v + 3); tris.Add(v + 2);
                    }
                }
                var mesh = new Mesh { name = "SimWorld/DioramaBase " + piece };
                mesh.SetVertices(verts);
                mesh.SetNormals(normals);
                mesh.SetUVs(0, uvs);
                mesh.SetTriangles(tris, 0);
                mesh.RecalculateBounds();
                meshes[piece] = mesh;
            }
            return meshes;
        }

        public void Dispose()
        {
            Clear();
            DestroySafely(_material);
            _material = null;
        }
    }
}
