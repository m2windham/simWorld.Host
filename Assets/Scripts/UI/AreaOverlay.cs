using System.Collections.Generic;
using SimWorld.Map;
using SimWorld.Map.View;
using UnityEngine;
using UnityEngine.Rendering;

namespace SimWorldHost.UI
{
    /// <summary>
    /// The town bounds and the snow clearing area drawn on the ground while the Build panel's Areas tab is open.
    /// Before this, both were painted with a rectangle and then never drawn at all: the player could not see what
    /// they had painted. Shown with the tool, as Cities: Skylines turns on the matching info view when a tool is
    /// picked and Farthest Frontier shows its overlays during placement, so the map stays clear the rest of the time.
    ///
    /// <para/>Read from <see cref="SettlementLevers.Home"/> and <see cref="SettlementLevers.SnowClear"/>
    /// (<see cref="MapViewSnapshot.CaptureLevers()"/>) every <see cref="PollSeconds"/> while shown; the meshes are
    /// rebuilt only when the cells changed. Built like <see cref="ZoneOverlay"/>: a component of its own, installed
    /// after scene load and not on a device-less player, drawing beside <c>MapRenderer</c> without touching it.
    /// </summary>
    public sealed class AreaOverlay : MonoBehaviour
    {
        /// <summary>Just over the zones, so an area over a stockpile still reads.</summary>
        public const float Height = 0.045f;

        public const float EdgeWidth = 0.14f;

        public const float PollSeconds = 1f;

        /// <summary>The town bounds' colour: a warm straw, unlike any zone.</summary>
        public static readonly Color BoundsColor = new Color(0.86f, 0.70f, 0.32f);

        /// <summary>The snow clearing area's colour: snow white with a little blue.</summary>
        public static readonly Color SnowColor = new Color(0.86f, 0.93f, 1f);

        private Mesh _boundsFill, _boundsEdges, _snowFill, _snowEdges;
        private Material _boundsFillMat, _boundsEdgeMat, _snowFillMat, _snowEdgeMat;
        private float _nextPoll;
        private int _signature;
        private BuildPanel _panel;

        /// <summary>Cells drawn now, by area, for tests.</summary>
        public int BoundsCells { get; private set; }
        public int SnowCells { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            if (FindAnyObjectByType<AreaOverlay>() != null) return;
            new GameObject("AreaOverlay").AddComponent<AreaOverlay>();
        }

        /// <summary>Whether the areas are drawn now: only while the Build panel is open on its Areas tab.</summary>
        public static bool ShouldShow(BuildPanel panel) =>
            panel != null && panel.isActiveAndEnabled && panel.gameObject.activeInHierarchy && panel.Section == BuildSection.Areas;

        /// <summary>The cells of <paramref name="mask"/> that are in it, as (x, 0, z).</summary>
        public static List<IntVec3> CellsOf(AreaMask mask)
        {
            var cells = new List<IntVec3>(mask == null ? 0 : mask.TrueCount);
            if (mask == null || mask.TrueCount == 0) return cells;
            for (int z = 0; z < mask.SizeZ; z++)
            {
                for (int x = 0; x < mask.SizeX; x++)
                {
                    if (mask.Contains(x, z)) cells.Add(new IntVec3(x, 0, z));
                }
            }
            return cells;
        }

        /// <summary>Re-reads the areas and rebuilds the meshes when they changed. Public so a test can step it.</summary>
        public void Poll()
        {
            SettlementLevers levers = MapViewSnapshot.CaptureLevers();
            List<IntVec3> bounds = levers.HasMap ? CellsOf(levers.Home) : new List<IntVec3>();
            List<IntVec3> snow = levers.HasMap ? CellsOf(levers.SnowClear) : new List<IntVec3>();
            int signature = Signature(bounds, snow);
            if (signature == _signature && _boundsFill != null) return;
            _signature = signature;
            BoundsCells = bounds.Count;
            SnowCells = snow.Count;
            _boundsFill = FillMesh(_boundsFill, "AreaBoundsFill", bounds);
            _snowFill = FillMesh(_snowFill, "AreaSnowFill", snow);
            _boundsEdges = EdgeMesh(_boundsEdges, "AreaBoundsEdges", ZoneOverlay.EdgesOf(bounds));
            _snowEdges = EdgeMesh(_snowEdges, "AreaSnowEdges", ZoneOverlay.EdgesOf(snow));
        }

        private static int Signature(List<IntVec3> bounds, List<IntVec3> snow)
        {
            unchecked
            {
                int h = 17;
                h = h * 31 + bounds.Count;
                foreach (IntVec3 c in bounds) h = h * 31 + (c.x * 7919 + c.z);
                h = h * 31 + snow.Count;
                foreach (IntVec3 c in snow) h = h * 31 + (c.x * 7919 + c.z);
                return h;
            }
        }

        private static Mesh FillMesh(Mesh mesh, string name, List<IntVec3> cells)
        {
            if (mesh == null) mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            mesh.Clear();
            var v = new List<Vector3>(cells.Count * 4);
            var tri = new List<int>(cells.Count * 6);
            foreach (IntVec3 c in cells)
            {
                int i = v.Count;
                v.Add(new Vector3(c.x, Height, c.z));
                v.Add(new Vector3(c.x, Height, c.z + 1));
                v.Add(new Vector3(c.x + 1, Height, c.z + 1));
                v.Add(new Vector3(c.x + 1, Height, c.z));
                tri.Add(i); tri.Add(i + 1); tri.Add(i + 2);
                tri.Add(i); tri.Add(i + 2); tri.Add(i + 3);
            }
            mesh.SetVertices(v);
            mesh.SetTriangles(tri, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh EdgeMesh(Mesh mesh, string name, List<ZoneOverlay.Edge> edges)
        {
            if (mesh == null) mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            mesh.Clear();
            var v = new List<Vector3>(edges.Count * 4);
            var tri = new List<int>(edges.Count * 6);
            float y = Height + 0.005f;
            foreach (ZoneOverlay.Edge e in edges)
            {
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
                tri.Add(i); tri.Add(i + 1); tri.Add(i + 2);
                tri.Add(i); tri.Add(i + 2); tri.Add(i + 3);
            }
            mesh.SetVertices(v);
            mesh.SetTriangles(tri, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        private void Update()
        {
            if (_panel == null) _panel = FindAnyObjectByType<BuildPanel>();
            if (MapOverlays.Hidden || !ShouldShow(_panel)) return;

            float now = Time.unscaledTime;
            if (now >= _nextPoll)
            {
                _nextPoll = now + PollSeconds;
                Poll();
            }
            if (BoundsCells == 0 && SnowCells == 0) return;
            if (_boundsFillMat == null && !CreateMaterials()) return;

            Draw(_boundsFill, _boundsFillMat, BoundsCells);
            Draw(_boundsEdges, _boundsEdgeMat, BoundsCells);
            Draw(_snowFill, _snowFillMat, SnowCells);
            Draw(_snowEdges, _snowEdgeMat, SnowCells);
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
                Debug.LogWarning("AreaOverlay: no 'Universal Render Pipeline/Unlit' shader in this build; areas are not drawn."); // not player text: a shader name or log line
                enabled = false;
                return false;
            }
            _boundsFillMat = Make(unlit, "Bounds", BoundsColor, 0.16f, 3003);
            _boundsEdgeMat = Make(unlit, "BoundsEdge", BoundsColor, 0.95f, 3004);
            _snowFillMat = Make(unlit, "Snow", SnowColor, 0.28f, 3003);
            _snowEdgeMat = Make(unlit, "SnowEdge", SnowColor, 0.95f, 3004);
            return true;
        }

        /// <summary>A transparent URP Unlit material in one flat colour.</summary>
        private static Material Make(Shader unlit, string name, Color tint, float alpha, int queue)
        {
            var m = new Material(unlit) { name = "SimWorld/Area_" + name };
            tint.a = alpha;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", tint);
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
            foreach (Object o in new Object[] { _boundsFill, _boundsEdges, _snowFill, _snowEdges, _boundsFillMat, _boundsEdgeMat, _snowFillMat, _snowEdgeMat })
            {
                if (o != null) Destroy(o);
            }
        }
    }
}
