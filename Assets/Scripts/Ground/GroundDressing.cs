using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using SimWorld.Map.View;
using UnityEngine;

using ViewTerrainLayer = SimWorld.Map.View.TerrainLayer;

namespace SimWorldHost
{
    /// <summary>
    /// What dresses the ground beside <see cref="MapRenderer"/>, without living in it (AGENTS.md §6: that
    /// file has one writer at a time, so this adds files and listens to three events instead):
    ///
    /// <list type="bullet">
    /// <item><b>Ground detail</b>: a surface texture per kind of ground (<see cref="GroundDetailTextures"/>),
    /// handed to FidelityTerrain as shader globals with a per-cell kind map.</item>
    /// <item><b>Grass tufts</b> on meadow and marsh at the close zooms (<see cref="GrassTufts"/>).</item>
    /// <item><b>The diorama base</b>: the map's edge cut as a block of earth on a wooden plinth, on a table,
    /// instead of ending in a flat colour (<see cref="DioramaBase"/>).</item>
    /// <item><b>Firelight at night</b>: a warm pool on the ground round each fire, hearth and forge, which
    /// shows as the sun goes down (<see cref="NightGlow"/>).</item>
    /// </list>
    ///
    /// <para/>Added to the renderer's object at scene load, so no scene file changes. Each part can be
    /// switched off from the command line, to measure what it costs: <c>-no-ground-dressing</c> (all),
    /// <c>-no-ground-detail</c>, <c>-no-grass</c>, <c>-no-diorama</c>, <c>-no-night-glow</c>.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GroundDressing : MonoBehaviour
    {
        public const string OffArg = "-no-ground-dressing";
        public const string NoDetailArg = "-no-ground-detail";
        public const string NoGrassArg = "-no-grass";
        public const string NoDioramaArg = "-no-diorama";
        public const string NoNightGlowArg = "-no-night-glow";

        public static readonly int KindTexId = Shader.PropertyToID("_SimGroundKind");
        public static readonly int DetailTexId = Shader.PropertyToID("_SimGroundDetail");
        public static readonly int DetailStrengthId = Shader.PropertyToID("_SimGroundDetailStrength");
        public static readonly int DetailTileId = Shader.PropertyToID("_SimGroundDetailTileCells");
        public static readonly int CellTexId = Shader.PropertyToID("_SimCellTex");
        public static readonly int MapSizeId = Shader.PropertyToID("_SimMapSize");

        /// <summary>How strongly the ground detail shows; FidelityTerrain multiplies its contrast by this.</summary>
        public const float DetailStrength = 1f;

        /// <summary>Which parts are on. Set before the first map opens; read once a frame.</summary>
        public bool DetailOn = true, GrassOn = true, DioramaOn = true, NightGlowOn = true;

        private MapRenderer _renderer;
        private readonly GrassTufts _grass = new GrassTufts();
        private readonly DioramaBase _diorama = new DioramaBase();
        private readonly NightGlow _glow = new NightGlow();

        private Texture2D _kindTex;
        private byte[] _kinds;      // the terrain's kinds
        private byte[] _codes;      // what is drawn: the kinds, with roofed meadow turned to trodden earth
        private bool[] _roofed;
        private int _sizeX, _sizeZ;

        private static Texture2DArray s_detailTex;
        private static Task<byte[][]> s_detailBuild;

        /// <summary>Puts the dressing on the scene's renderer once it has loaded, unless switched off.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            string[] args = Environment.GetCommandLineArgs();
            ClearGlobals();
            if (Array.IndexOf(args, OffArg) >= 0) return;
            MapRenderer renderer = FindAnyObjectByType<MapRenderer>();
            if (renderer == null || renderer.GetComponent<GroundDressing>() != null) return;
            GroundDressing dressing = renderer.gameObject.AddComponent<GroundDressing>();
            dressing.DetailOn = Array.IndexOf(args, NoDetailArg) < 0;
            dressing.GrassOn = Array.IndexOf(args, NoGrassArg) < 0;
            dressing.DioramaOn = Array.IndexOf(args, NoDioramaArg) < 0;
            dressing.NightGlowOn = Array.IndexOf(args, NoNightGlowArg) < 0;
        }

        /// <summary>The ground detail off, so FidelityTerrain draws as it did before this existed.</summary>
        public static void ClearGlobals()
        {
            Shader.SetGlobalFloat(DetailStrengthId, 0f);
            Shader.SetGlobalFloat(DetailTileId, GroundDetailTextures.TileCells);
        }

        private void OnEnable()
        {
            _renderer = GetComponent<MapRenderer>();
            if (_renderer == null) { enabled = false; return; }
            _renderer.TerrainRebuilt += OnTerrain;
            _renderer.ChunkViewChanged += OnChunk;
            _renderer.SceneDropped += OnDropped;
            _renderer.RoofsRebuilt += OnRoofs;
            if (DetailOn && s_detailTex == null && s_detailBuild == null)
                s_detailBuild = Task.Run(BuildAllLayers);
        }

        private void OnDisable()
        {
            if (_renderer != null)
            {
                _renderer.TerrainRebuilt -= OnTerrain;
                _renderer.ChunkViewChanged -= OnChunk;
                _renderer.SceneDropped -= OnDropped;
                _renderer.RoofsRebuilt -= OnRoofs;
            }
            ClearGlobals();
        }

        private void OnDestroy()
        {
            OnDropped();
            _grass.Dispose();
            _diorama.Dispose();
            _glow.Dispose();
        }

        /// <summary>Every kind's layer, off the main thread: a few hundred milliseconds of arithmetic.</summary>
        public static byte[][] BuildAllLayers()
        {
            var layers = new byte[GroundKinds.Count][];
            for (int k = 0; k < layers.Length; k++) layers[k] = GroundDetailTextures.BuildLayer((GroundKind)k);
            return layers;
        }

        private void OnTerrain(ViewTerrainLayer layer)
        {
            _sizeX = layer.SizeX;
            _sizeZ = layer.SizeZ;
            _kinds = GroundKinds.CellKinds(layer.Palette, layer.Cells, _kinds);
            Shader.SetGlobalVector(MapSizeId, new Vector4(_sizeX, _sizeZ, 0f, 0f));
            if (_renderer.CellTexture != null) Shader.SetGlobalTexture(CellTexId, _renderer.CellTexture);
            UploadCodes();
            _diorama.SetMap(_sizeX, _sizeZ);
        }

        /// <summary>The roofs changed: which cells are under one, so nothing grows there.</summary>
        private void OnRoofs(RoofLayer layer)
        {
            int n = layer.SizeX * layer.SizeZ;
            if (_roofed == null || _roofed.Length != n) _roofed = new bool[n];
            IReadOnlyList<int> cells = layer.Cells;
            for (int i = 0; i < n && i < cells.Count; i++) _roofed[i] = cells[i] != RoofLayer.Unroofed;
            if (_kinds != null) UploadCodes();
        }

        /// <summary>The kinds and the roofs, composed and handed to the terrain shader and the tufts.</summary>
        private void UploadCodes()
        {
            _codes = GroundKinds.Compose(_kinds, _roofed, _codes);
            if (_kindTex == null || _kindTex.width != _sizeX || _kindTex.height != _sizeZ)
            {
                if (_kindTex != null) Destroy(_kindTex);
                _kindTex = new Texture2D(_sizeX, _sizeZ, TextureFormat.R8, false, true)
                {
                    name = "SimWorld/GroundKind",
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp,
                };
            }
            _kindTex.SetPixelData(_codes, 0);
            _kindTex.Apply(false);
            Shader.SetGlobalTexture(KindTexId, _kindTex);
            _grass.SetTerrain(_sizeX, _sizeZ, _codes);
        }

        private void OnChunk(MapViewChunk chunk)
        {
            _grass.ChunkChanged(chunk);
            _glow.ChunkChanged(chunk);
        }

        private void OnDropped()
        {
            _grass.Clear();
            _glow.Clear();
            _diorama.Clear();
            _sizeX = _sizeZ = 0;
            _kinds = null;
            _roofed = null;
            if (_kindTex != null) { Destroy(_kindTex); _kindTex = null; }
            Shader.SetGlobalFloat(DetailStrengthId, 0f);
        }

        private void LateUpdate()
        {
            UploadDetailWhenReady();
            Shader.SetGlobalFloat(DetailStrengthId, DetailOn && s_detailTex != null && _kindTex != null ? DetailStrength : 0f);

            if (!_renderer.HasScene || _sizeX <= 0) return;
            Camera cam = Camera.main;
            if (cam == null) return;

            float darkness = NightGlow.Darkness(FindTimeOfDay());
            if (GrassOn) _grass.Draw(cam, _renderer.Snow);
            if (DioramaOn) _diorama.Draw(cam);
            if (NightGlowOn) _glow.Draw(cam, darkness);
        }

        private TimeOfDay _timeOfDay;
        private float _nextLookForTime;

        /// <summary>The scene's clock, looked for again every two seconds until found (it may come up after us).</summary>
        private TimeOfDay FindTimeOfDay()
        {
            if (_timeOfDay == null && Time.unscaledTime >= _nextLookForTime)
            {
                _timeOfDay = FindAnyObjectByType<TimeOfDay>();
                _nextLookForTime = Time.unscaledTime + 2f;
            }
            return _timeOfDay;
        }

        private static void UploadDetailWhenReady()
        {
            if (s_detailTex != null || s_detailBuild == null || !s_detailBuild.IsCompleted) return;
            Task<byte[][]> build = s_detailBuild;
            s_detailBuild = null;
            if (build.IsFaulted || build.Result == null)
            {
                Debug.LogWarning("Ground detail textures failed to build; the ground is drawn without them. " + build.Exception?.GetBaseException().Message);
                return;
            }
            s_detailTex = UploadLayers(build.Result);
            Shader.SetGlobalTexture(DetailTexId, s_detailTex);
            Shader.SetGlobalFloat(DetailTileId, GroundDetailTextures.TileCells);
        }

        /// <summary>The layers as one mipmapped, tiling texture array, one slice per <see cref="GroundKind"/>.</summary>
        public static Texture2DArray UploadLayers(byte[][] layers)
        {
            int size = GroundDetailTextures.Size;
            var tex = new Texture2DArray(size, size, layers.Length, TextureFormat.RGBA32, true, true)
            {
                name = "SimWorld/GroundDetail",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 4,
            };
            for (int k = 0; k < layers.Length; k++) tex.SetPixelData(layers[k], 0, k);
            tex.Apply(true, true);
            return tex;
        }
    }
}
