using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SimWorldHost.UI
{
    /// <summary>
    /// The rectangle a zone, area or mark is being drawn over, shown on the ground while the player drags it
    /// (<see cref="UiSelection.PendingRect"/>, written by <see cref="BuildPanel"/>): a light wash over every
    /// cell and a solid border round the outside, in the blueprint colour when cells are being added and in
    /// the colour of removal when they are being taken away. It shows only what the player is drawing; whether
    /// the core accepts it is the core's to say, in its words, on the release.
    ///
    /// <para/>Built like <see cref="ZoneOverlay"/>: a component of its own, installed after scene load and not
    /// on a device-less player, drawing URP Unlit (transparent) meshes beside <c>MapRenderer</c> without
    /// touching it. The mesh is rebuilt only when the rectangle changes, so a drag costs one small mesh per
    /// cell crossed.
    /// </summary>
    public sealed class RectPreview : MonoBehaviour
    {
        /// <summary>Above the zone overlay (<see cref="ZoneOverlay.Height"/>), so a rectangle drawn over an
        /// existing zone reads on top of it.</summary>
        public const float Height = 0.06f;

        public const float EdgeWidth = 0.12f;

        public const float FillAlpha = 0.28f;

        private static readonly Color RemovalColour = new Color(0.93f, 0.33f, 0.20f);
        private static readonly Color AddFallback = new Color(0.35f, 0.56f, 0.71f);

        private Mesh _fill;
        private Mesh _edge;
        private Material _addFill, _addEdge, _removeFill, _removeEdge;
        private (Vector3Int a, Vector3Int b, bool removing)? _shown;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            if (FindAnyObjectByType<RectPreview>() != null) return;
            new GameObject("RectPreview").AddComponent<RectPreview>();
        }

        /// <summary>The ground-plane bounds of the rectangle between two cells, both inclusive: from the lower
        /// corner of the smaller cell to the upper corner of the larger. Public for a test.</summary>
        public static Rect GroundRect(Vector3Int a, Vector3Int b)
        {
            int minX = Mathf.Min(a.x, b.x), maxX = Mathf.Max(a.x, b.x);
            int minZ = Mathf.Min(a.z, b.z), maxZ = Mathf.Max(a.z, b.z);
            return Rect.MinMaxRect(minX, minZ, maxX + 1, maxZ + 1);
        }

        /// <summary>The four border strips just inside <paramref name="r"/>, each as four corners, for a test
        /// and for the edge mesh. A strip is never wider than half the rectangle.</summary>
        public static List<Vector3[]> BorderOf(Rect r, float width, float y)
        {
            float w = Mathf.Min(width, r.width * 0.5f, r.height * 0.5f);
            float x0 = r.xMin, x1 = r.xMax, z0 = r.yMin, z1 = r.yMax;
            return new List<Vector3[]>
            {
                // North and south run the full width; east and west fill between them.
                new[] { new Vector3(x0, y, z1), new Vector3(x1, y, z1), new Vector3(x1, y, z1 - w), new Vector3(x0, y, z1 - w) },
                new[] { new Vector3(x1, y, z0), new Vector3(x0, y, z0), new Vector3(x0, y, z0 + w), new Vector3(x1, y, z0 + w) },
                new[] { new Vector3(x1, y, z1 - w), new Vector3(x1, y, z0 + w), new Vector3(x1 - w, y, z0 + w), new Vector3(x1 - w, y, z1 - w) },
                new[] { new Vector3(x0, y, z0 + w), new Vector3(x0, y, z1 - w), new Vector3(x0 + w, y, z1 - w), new Vector3(x0 + w, y, z0 + w) },
            };
        }

        private void Update()
        {
            (Vector3Int a, Vector3Int b, bool removing)? pending = UiSelection.PendingRect;
            if (!pending.HasValue || MapOverlays.Hidden)
            {
                _shown = null;
                return;
            }
            if (_addFill == null && !CreateMaterials()) return;
            if (!_shown.HasValue || !_shown.Value.Equals(pending.Value))
            {
                _shown = pending;
                Rebuild(GroundRect(pending.Value.a, pending.Value.b));
            }
            bool removing = pending.Value.removing;
            Draw(_fill, removing ? _removeFill : _addFill);
            Draw(_edge, removing ? _removeEdge : _addEdge);
        }

        private void Rebuild(Rect r)
        {
            if (_fill == null) _fill = new Mesh { name = "RectPreviewFill" };
            if (_edge == null) _edge = new Mesh { name = "RectPreviewEdge" };

            _fill.Clear();
            _fill.SetVertices(new[]
            {
                new Vector3(r.xMin, Height, r.yMin), new Vector3(r.xMin, Height, r.yMax),
                new Vector3(r.xMax, Height, r.yMax), new Vector3(r.xMax, Height, r.yMin),
            });
            _fill.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
            _fill.RecalculateBounds();

            var v = new List<Vector3>(16);
            var tri = new List<int>(24);
            foreach (Vector3[] strip in BorderOf(r, EdgeWidth, Height + 0.005f))
            {
                int i = v.Count;
                v.AddRange(strip);
                tri.Add(i); tri.Add(i + 1); tri.Add(i + 2);
                tri.Add(i); tri.Add(i + 2); tri.Add(i + 3);
            }
            _edge.Clear();
            _edge.SetVertices(v);
            _edge.SetTriangles(tri, 0);
            _edge.RecalculateBounds();
        }

        private static void Draw(Mesh mesh, Material material)
        {
            if (mesh == null || material == null) return;
            var rp = new RenderParams(material) { shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false };
            Graphics.RenderMesh(rp, mesh, 0, Matrix4x4.identity);
        }

        private bool CreateMaterials()
        {
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit"); // not player text: a shader name or log line
            if (unlit == null)
            {
                Debug.LogWarning("RectPreview: no 'Universal Render Pipeline/Unlit' shader in this build; the zone rectangle is not drawn."); // not player text: a shader name or log line
                enabled = false;
                return false;
            }
            Color add = DefColors.TryPalette("blueprint", out Color c) ? c : AddFallback;
            _addFill = Make(unlit, add, FillAlpha, 3003, "SimWorld/RectPreviewAddFill");
            _addEdge = Make(unlit, add, 1f, 3004, "SimWorld/RectPreviewAddEdge");
            _removeFill = Make(unlit, RemovalColour, FillAlpha, 3003, "SimWorld/RectPreviewRemoveFill");
            _removeEdge = Make(unlit, RemovalColour, 1f, 3004, "SimWorld/RectPreviewRemoveEdge");
            return true;
        }

        /// <summary>URP Unlit as transparent, alpha-blended, no depth write, the way <see cref="ZoneOverlay"/>
        /// makes its own, and drawn after it.</summary>
        private static Material Make(Shader unlit, Color tint, float alpha, int queue, string name)
        {
            var m = new Material(unlit) { name = name };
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
            foreach (Object o in new Object[] { _fill, _edge, _addFill, _addEdge, _removeFill, _removeEdge })
            {
                if (o != null) Destroy(o);
            }
        }
    }
}
