using System.Collections.Generic;
using SimWorld.Map;
using SimWorld.Map.View;
using UnityEngine;
using UnityEngine.Rendering;

namespace SimWorldHost.UI
{
    /// <summary>
    /// Stockpiles and fields drawn on the ground (the playtest's "zones invisible"): every zone cell gets the
    /// 2D lane's tiling overlay, <c>Zone_Hatch</c> for a stockpile and <c>Field_Furrows</c> for a field, and
    /// every side of a zone whose neighbour is outside it gets a strip of <c>Zone_Edge</c>, so two zones side
    /// by side still read as two. Tinted by kind (stockpile <c>blueprint</c>, field <c>leaf_dry</c>).
    ///
    /// <para/>Read from <see cref="SettlementLevers.Zones"/> (<see cref="MapViewSnapshot.CaptureLevers()"/>)
    /// every <see cref="PollSeconds"/>, and the meshes are rebuilt only when the cells changed. Built like
    /// <see cref="DesignationOverlay"/>: a component of its own, installed after scene load and not on a
    /// device-less player, drawing URP Unlit (transparent) meshes beside <c>MapRenderer</c> without touching it.
    /// </summary>
    public sealed class ZoneOverlay : MonoBehaviour
    {
        public const float Height = 0.035f;
        public const float EdgeWidth = 0.2f;
        public const float PollSeconds = 1f;

        /// <summary>World units per repeat of the hatch and furrow textures.</summary>
        public const float TileCells = 2f;

        private Mesh _stockFill;
        private Mesh _fieldFill;
        private Material _stockMat;
        private Material _fieldMat;
        private Material _stockEdgeMat;
        private Material _fieldEdgeMat;
        private Mesh _stockEdges;
        private Mesh _fieldEdges;
        private float _nextPoll;
        private int _signature;

        /// <summary>Cells and edges drawn now, by kind, for tests.</summary>
        public int StockpileCells { get; private set; }
        public int FieldCells { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            if (FindAnyObjectByType<ZoneOverlay>() != null) return;
            new GameObject("ZoneOverlay").AddComponent<ZoneOverlay>();
        }

        /// <summary>One side of a zone cell on the zone's border: the cell and which side (0 north, +z; 1 east,
        /// +x; 2 south, -z; 3 west, -x).</summary>
        public readonly struct Edge
        {
            public Edge(Vector2Int cell, int side)
            {
                Cell = cell;
                Side = side;
            }

            public Vector2Int Cell { get; }
            public int Side { get; }
        }

        private static readonly Vector2Int[] Sides = { new Vector2Int(0, 1), new Vector2Int(1, 0), new Vector2Int(0, -1), new Vector2Int(-1, 0) };

        /// <summary>The border of a zone: each side of each cell whose neighbour on that side is not in the zone.</summary>
        public static List<Edge> EdgesOf(IReadOnlyList<IntVec3> cells)
        {
            var set = new HashSet<Vector2Int>();
            foreach (IntVec3 c in cells) set.Add(new Vector2Int(c.x, c.z));
            var edges = new List<Edge>();
            foreach (IntVec3 c in cells)
            {
                var cell = new Vector2Int(c.x, c.z);
                for (int side = 0; side < 4; side++)
                {
                    if (!set.Contains(cell + Sides[side])) edges.Add(new Edge(cell, side));
                }
            }
            return edges;
        }

        /// <summary>A cheap fingerprint of the zones, so the meshes are rebuilt only when a cell changed.</summary>
        public static int Signature(IReadOnlyList<ZoneView> zones)
        {
            unchecked
            {
                int h = 17;
                foreach (ZoneView z in zones)
                {
                    h = h * 31 + (int)z.Kind;
                    h = h * 31 + z.Cells.Count;
                    foreach (IntVec3 c in z.Cells) h = h * 31 + (c.x * 7919 + c.z);
                }
                return h;
            }
        }

        /// <summary>Re-reads the zones and rebuilds the meshes when they changed. Public so a test can step it.</summary>
        public void Poll()
        {
            SettlementLevers levers = MapViewSnapshot.CaptureLevers();
            IReadOnlyList<ZoneView> zones = levers.HasMap ? levers.Zones : System.Array.Empty<ZoneView>();
            int signature = Signature(zones);
            if (signature == _signature && _stockFill != null) return;
            _signature = signature;
            Rebuild(zones);
        }

        private void Rebuild(IReadOnlyList<ZoneView> zones)
        {
            var stockCells = new List<IntVec3>();
            var fieldCells = new List<IntVec3>();
            var stockEdges = new List<Edge>();
            var fieldEdges = new List<Edge>();
            foreach (ZoneView z in zones)
            {
                bool stock = z.Kind == ZoneKind.Stockpile;
                (stock ? stockCells : fieldCells).AddRange(z.Cells);
                (stock ? stockEdges : fieldEdges).AddRange(EdgesOf(z.Cells));
            }
            StockpileCells = stockCells.Count;
            FieldCells = fieldCells.Count;

            _stockFill = FillMesh(_stockFill, "ZoneStockFill", stockCells);
            _fieldFill = FillMesh(_fieldFill, "ZoneFieldFill", fieldCells);
            _stockEdges = EdgeMesh(_stockEdges, "ZoneStockEdges", stockEdges);
            _fieldEdges = EdgeMesh(_fieldEdges, "ZoneFieldEdges", fieldEdges);
        }

        private static Mesh FillMesh(Mesh mesh, string name, List<IntVec3> cells)
        {
            if (mesh == null) mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            mesh.Clear();
            var v = new List<Vector3>(cells.Count * 4);
            var uv = new List<Vector2>(cells.Count * 4);
            var tri = new List<int>(cells.Count * 6);
            foreach (IntVec3 c in cells)
            {
                int i = v.Count;
                v.Add(new Vector3(c.x, Height, c.z));
                v.Add(new Vector3(c.x, Height, c.z + 1));
                v.Add(new Vector3(c.x + 1, Height, c.z + 1));
                v.Add(new Vector3(c.x + 1, Height, c.z));
                // World-space UVs: the pattern runs on across cells instead of restarting in each.
                uv.Add(new Vector2(c.x, c.z) / TileCells);
                uv.Add(new Vector2(c.x, c.z + 1) / TileCells);
                uv.Add(new Vector2(c.x + 1, c.z + 1) / TileCells);
                uv.Add(new Vector2(c.x + 1, c.z) / TileCells);
                tri.Add(i); tri.Add(i + 1); tri.Add(i + 2);
                tri.Add(i); tri.Add(i + 2); tri.Add(i + 3);
            }
            mesh.SetVertices(v);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(tri, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh EdgeMesh(Mesh mesh, string name, List<Edge> edges)
        {
            if (mesh == null) mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            mesh.Clear();
            var v = new List<Vector3>(edges.Count * 4);
            var uv = new List<Vector2>(edges.Count * 4);
            var tri = new List<int>(edges.Count * 6);
            float y = Height + 0.005f;
            foreach (Edge e in edges)
            {
                // Corners of the strip inside the cell along that side: outer edge first (v = 0), inner (v = 1).
                float x0 = e.Cell.x, z0 = e.Cell.y, x1 = x0 + 1f, z1 = z0 + 1f, w = EdgeWidth;
                Vector3 a, b, c, d;
                switch (e.Side)
                {
                    case 0: a = new Vector3(x0, y, z1); b = new Vector3(x1, y, z1); c = new Vector3(x1, y, z1 - w); d = new Vector3(x0, y, z1 - w); break;
                    case 1: a = new Vector3(x1, y, z1); b = new Vector3(x1, y, z0); c = new Vector3(x1 - w, y, z0); d = new Vector3(x1 - w, y, z1); break;
                    case 2: a = new Vector3(x1, y, z0); b = new Vector3(x0, y, z0); c = new Vector3(x0, y, z0 + w); d = new Vector3(x1, y, z0 + w); break;
                    default: a = new Vector3(x0, y, z0); b = new Vector3(x0, y, z1); c = new Vector3(x0 + w, y, z1); d = new Vector3(x0 + w, y, z0); break;
                }
                int i = v.Count;
                v.Add(a); v.Add(b); v.Add(c); v.Add(d);
                uv.Add(new Vector2(0f, 0f)); uv.Add(new Vector2(1f, 0f)); uv.Add(new Vector2(1f, 1f)); uv.Add(new Vector2(0f, 1f));
                // Clockwise seen from above, like the fill, for every side (each case is the north one turned).
                tri.Add(i); tri.Add(i + 1); tri.Add(i + 2);
                tri.Add(i); tri.Add(i + 2); tri.Add(i + 3);
            }
            mesh.SetVertices(v);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(tri, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        private void Update()
        {
            float now = Time.unscaledTime;
            if (now >= _nextPoll)
            {
                _nextPoll = now + PollSeconds;
                Poll();
            }
            if (MapOverlays.Hidden || (StockpileCells == 0 && FieldCells == 0)) return;
            if (_stockMat == null && !CreateMaterials()) return;

            Draw(_stockFill, _stockMat, StockpileCells);
            Draw(_fieldFill, _fieldMat, FieldCells);
            Draw(_stockEdges, _stockEdgeMat, StockpileCells);
            Draw(_fieldEdges, _fieldEdgeMat, FieldCells);
        }

        private static void Draw(Mesh mesh, Material material, int count)
        {
            if (count == 0 || mesh == null || material == null) return;
            var rp = new RenderParams(material) { shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false };
            Graphics.RenderMesh(rp, mesh, 0, Matrix4x4.identity);
        }

        private bool CreateMaterials()
        {
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit"); // not player text: a shader name or log line
            if (unlit == null)
            {
                Debug.LogWarning("ZoneOverlay: no 'Universal Render Pipeline/Unlit' shader in this build; zones are not drawn."); // not player text: a shader name or log line
                enabled = false;
                return false;
            }
            Color stock = DefColors.TryPalette("blueprint", out Color s) ? s : new Color(0.35f, 0.56f, 0.71f);
            Color field = DefColors.TryPalette("leaf_dry", out Color f) ? f : new Color(0.62f, 0.60f, 0.30f);
            _stockMat = Make(unlit, "Zone_Hatch", stock, 0.9f, 3001);   // playtest 2: 0.55 read as faint
            _fieldMat = Make(unlit, "Field_Furrows", field, 0.9f, 3001);
            _stockEdgeMat = Make(unlit, "Zone_Edge", stock, 1f, 3002);
            _fieldEdgeMat = Make(unlit, "Zone_Edge", field, 1f, 3002);
            return true;
        }

        /// <summary>A transparent URP Unlit material over <c>Terrain/Overlays/&lt;texture&gt;</c>, tinted.</summary>
        private static Material Make(Shader unlit, string texture, Color tint, float alpha, int queue)
        {
            var m = new Material(unlit) { name = "SimWorld/Zone_" + texture };
            Texture2D tex = Resources.Load<Texture2D>("Terrain/Overlays/" + texture);
            if (tex != null && m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
            tint.a = alpha;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", tint);
            // URP Unlit as transparent, alpha-blended, no depth write: the ground shows through the hatch.
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = queue;
            return m;
        }

        private void OnDestroy()
        {
            foreach (Object o in new Object[] { _stockFill, _fieldFill, _stockEdges, _fieldEdges, _stockMat, _fieldMat, _stockEdgeMat, _fieldEdgeMat })
            {
                if (o != null) Destroy(o);
            }
        }
    }
}
