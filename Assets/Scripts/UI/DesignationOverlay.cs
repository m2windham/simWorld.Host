using System.Collections.Generic;
using SimWorld.Map.View;
using UnityEngine;
using UnityEngine.Rendering;

namespace SimWorldHost.UI
{
    /// <summary>
    /// A flat diamond over every designated cell or thing on the open settlement: warm red for the player's
    /// marks, slate for the settlement's own. Read from <see cref="MapViewSnapshot.DesignationsOf()"/> every
    /// <see cref="PollSeconds"/> real seconds (a marked animal's position comes with each read), drawn every frame
    /// with one instanced call per owner.
    ///
    /// <para/><b>Why a component of its own.</b> <c>MapRenderer.cs</c> has one writer; this draws beside it with
    /// <see cref="Graphics.RenderMeshInstanced{T}(in RenderParams, Mesh, int, List{T}, int, int)"/> and touches
    /// nothing of it. The shader is <c>Universal Render Pipeline/Unlit</c>, the one <c>MapRenderer</c> already
    /// finds at run time for the selection tile and the roofs, so it is in every build that draws those. It
    /// installs itself after the scene loads, so no shared scene or shell file is edited either.
    /// </summary>
    public sealed class DesignationOverlay : MonoBehaviour
    {
        /// <summary>How high the marker floats: above a rock's top, so a mining mark is not buried in it.</summary>
        public const float MarkerHeight = 1.35f;

        /// <summary>The marker's width in cells.</summary>
        public const float MarkerSize = 0.65f;

        // Real time, like ZoneOverlay: a frame count polled faster the faster the machine drew.
        public const float PollSeconds = 0.2f;

        private static readonly Color PlayerColour = new Color(0.93f, 0.33f, 0.20f);
        private static readonly Color SettlementColour = new Color(0.52f, 0.58f, 0.68f);

        private readonly List<Matrix4x4> _player = new List<Matrix4x4>();
        private readonly List<Matrix4x4> _settlement = new List<Matrix4x4>();
        private Mesh _mesh;
        private Material _playerMat;
        private Material _settlementMat;
        private float _nextPoll;

        /// <summary>The markers drawn now, for the player's marks and the settlement's.</summary>
        public int PlayerMarkers => _player.Count;

        public int SettlementMarkers => _settlement.Count;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            // A -nographics player (verify) has no device to draw with; RenderMeshInstanced throws every frame there.
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            if (FindAnyObjectByType<DesignationOverlay>() != null) return;
            new GameObject("DesignationOverlay").AddComponent<DesignationOverlay>();
        }

        /// <summary>One marker matrix per designation in <paramref name="marks"/>, sorted by owner. Public and
        /// static so a test can check placement without a camera.</summary>
        public static void Fill(DesignationsView marks, List<Matrix4x4> player, List<Matrix4x4> settlement)
        {
            player.Clear();
            settlement.Clear();
            if (!marks.HasMap) return;
            Quaternion diamond = Quaternion.Euler(0f, 45f, 0f);
            var scale = new Vector3(MarkerSize, 1f, MarkerSize);
            foreach (DesignationView d in marks.Designations)
            {
                Matrix4x4 m = Matrix4x4.TRS(new Vector3(d.Cell.x + 0.5f, MarkerHeight, d.Cell.z + 0.5f), diamond, scale);
                (d.ByPlayer ? player : settlement).Add(m);
            }
        }

        private void Update()
        {
            float now = Time.unscaledTime;
            if (now >= _nextPoll)
            {
                _nextPoll = now + PollSeconds;
                Fill(MapViewSnapshot.DesignationsOf(), _player, _settlement);
            }
            if (MapOverlays.Hidden || (_player.Count == 0 && _settlement.Count == 0)) return;

            if (_mesh == null) Create();
            if (!enabled) return;
            if (_player.Count > 0) Graphics.RenderMeshInstanced(Params(_playerMat), _mesh, 0, _player);
            if (_settlement.Count > 0) Graphics.RenderMeshInstanced(Params(_settlementMat), _mesh, 0, _settlement);
        }

        private static RenderParams Params(Material m) =>
            new RenderParams(m) { shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false };

        private void Create()
        {
            _mesh = new Mesh { name = "DesignationMarker" };
            _mesh.SetVertices(new[]
            {
                new Vector3(-0.5f, 0f, -0.5f), new Vector3(-0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, -0.5f),
            });
            _mesh.SetNormals(new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up });
            _mesh.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
            _mesh.bounds = new Bounds(Vector3.zero, new Vector3(1f, 0.1f, 1f));

            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit"); // not player text: a shader name or log line
            if (unlit == null)
            {
                Debug.LogWarning("DesignationOverlay: no 'Universal Render Pipeline/Unlit' shader in this build; marks are not drawn."); // not player text: a shader name or log line
                enabled = false;
                return;
            }
            _playerMat = Make(unlit, PlayerColour, "SimWorld/DesignationPlayer");
            _settlementMat = Make(unlit, SettlementColour, "SimWorld/DesignationSettlement");
        }

        private static Material Make(Shader shader, Color colour, string name)
        {
            var m = new Material(shader) { name = name, enableInstancing = true };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", colour);
            return m;
        }

        private void OnDestroy()
        {
            if (_mesh != null) Destroy(_mesh);
            if (_playerMat != null) Destroy(_playerMat);
            if (_settlementMat != null) Destroy(_settlementMat);
        }
    }
}
