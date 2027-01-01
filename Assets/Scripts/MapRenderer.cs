using System.Collections.Generic;

// ThingCategory and AltitudeLayer are plain enums that ThingView carries by value. Importing them
// is not a crack in the seam: an enum is a number with names, not a Def, and no reference to a
// live object comes with it.
using SimWorld.Defs;
using SimWorld.Things;
using SimWorld.Map;
using SimWorld.Map.View;

using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

// UnityEngine.TerrainLayer is a real type and com.unity.modules.terrain is in the manifest, so a bare
// TerrainLayer here is ambiguous rather than wrong-in-an-obvious-way. Same family as the Map.Map and
// World.World shadowing the core's CLAUDE.md warns about: reach for the qualified form first.
using ViewTerrainLayer = SimWorld.Map.View.TerrainLayer;

namespace SimWorldHost
{
    /// <summary>
    /// Steps 1-3 of the renderer brief (<c>docs/host/renderer-brief.md</c> in the core repo): terrain as a
    /// palette-decoded texture, things as GPU-instanced boxes batched per defName, pawns as their race's
    /// model (or a capsule where there is no art) interpolated between ticks by their stable <c>ThingId</c>.
    ///
    /// <para/><b>Binds to <c>SimWorld.Map.View</c> and nothing else.</b> Everything that crosses into this
    /// file is a defName string or a number. No <c>Def</c>, <c>Thing</c> or <c>Map</c> can reach it — the
    /// core side enforces that structurally with a reflection test over the whole seam namespace, and this
    /// file is written so that test stays the only guard anyone needs.
    ///
    /// <para/><b>Primitives on purpose.</b> Nothing here needs a single art asset; that is the point of the
    /// brief's build order. <see cref="VisualRegistry"/> is consulted for a real mesh and falls back to a
    /// coloured box, so a defName gains a model without this file changing.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MapRenderer : MonoBehaviour
    {
        /// <summary>
        /// Instances per <c>RenderMeshInstanced</c> call. <c>Graphics.DrawMeshInstanced</c> documents a hard
        /// cap of 1023 and the docs for its replacement do not promise a larger one, so batch at the
        /// documented limit rather than discover the truth at 12,991 rock on someone else's GPU.
        /// </summary>
        public const int MaxInstancesPerBatch = 1023;

        /// <summary>
        /// Roofs draw just above the floor rather than at their real height, and this is a deliberate
        /// choice worth stating. Under the fixed orthographic camera a plane at height h is displaced in
        /// screen space by a constant offset — at the brief's 30 degree pitch, a roof at head height lands
        /// almost four cells away from the wall it sits on. Registering the overlay with the terrain it
        /// describes matters more than its altitude, so it renders flat; the cost is that tall geometry
        /// depth-occludes it, which reads correctly anyway.
        /// </summary>
        private const float RoofOverlayHeight = 0.02f;

        /// <summary>
        /// The height a chunk's culling box reaches. The tallest model, the poplar, is 2.76 before growth
        /// and nothing scales a thing up, so 4 leaves room without letting a box reach far enough up to
        /// keep a chunk alive that the camera only sees the sky above.
        /// </summary>
        private const float ChunkCullHeight = 4f;

        /// <summary>
        /// Cells a chunk's culling box reaches past its own rect. Footprint spill is encapsulated exactly
        /// in <see cref="RebuildChunk"/>; this is for what is not footprint — a canopy or a roof edge that
        /// overhangs its cell.
        /// </summary>
        private const float ChunkCullPad = 1f;

        /// <summary>
        /// The selection tile floats this far above the ground: over the roof overlay at
        /// <see cref="RoofOverlayHeight"/>, so an unroofed and a roofed cell highlight the same, and low
        /// enough that anything standing on the cell still occludes it.
        /// </summary>
        private const float SelectionHeight = 0.03f;

        /// <summary>A frame of a building is its own defName, <c>Frame_&lt;X&gt;</c>; see <see cref="FrameHeightScale"/>.</summary>
        private const string FramePrefix = "Frame_";

        /// <summary>A corpse's defName is its race's with this in front (<c>Corpse_Human</c>).</summary>
        public const string CorpsePrefix = "Corpse_";

        /// <summary>The body size each race was last seen at on a living pawn, for drawing its corpses at the
        /// same size: <see cref="ThingView"/> carries no size for a corpse. 1 for a race not seen alive.</summary>
        private readonly Dictionary<string, float> _raceBodySize = new Dictionary<string, float>();

        /// <summary>
        /// The batch every piece of filth draws in unless its def means something else (see
        /// <see cref="FilthKeyFor"/>). Not a defName (no def starts with a tilde), so it can never collide
        /// with a thing's own key or resolve to art by accident. Every filth batch key starts with it.
        /// </summary>
        public const string FilthKey = "~Filth";

        /// <summary>Blood: its own batch, so it draws red and the player reads a wound or a kill, not mud.</summary>
        public const string BloodFilthKey = FilthKey + "_Blood";

        /// <summary>What an animal leaves: its own batch, a darker, greener brown than tracked-in dirt.</summary>
        public const string AnimalFilthKey = FilthKey + "_AnimalFilth";

        /// <summary>Filth lies this far above the ground: clear of the terrain, under the selection tile.</summary>
        private const float FilthHeight = 0.02f;

        /// <summary>The water glint lies this far above the ground: over the terrain, under filth and roofs.</summary>
        private const float WaterGlintHeight = 0.01f;

        /// <summary>Every water terrain's defName starts with this (WaterShallow, WaterMovingChestDeep, ...).</summary>
        private const string WaterTerrainPrefix = "Water";

        /// <summary>The palette material's plant variant: M_Palette's lit surface, bent by the wind.</summary>
        public const string SwayShaderName = "SimWorld/PaletteSway";

        /// <summary>The import hook's shader for a model with its own textures or vertex colours.</summary>
        public const string FidelityLitShaderName = "SimWorld/FidelityLit";

        /// <summary>FidelityLit's plant variant: the same surface, bent by the wind (tools/make_fidelity_sway.py).</summary>
        public const string FidelitySwayShaderName = "SimWorld/FidelitySway";

        /// <summary>
        /// A model's far LOD: <c>Resources/&lt;FarModelFolder&gt;/&lt;Model&gt;.fbx</c>, the same name as the model in
        /// <c>Resources/Models</c>. Drawn instead of it when the camera's ViewSize is above
        /// <see cref="FarLodViewSize"/>. Optional per model; see CLAUDE.md §0.
        /// </summary>
        public const string FarModelFolder = "ModelsFar";

        /// <summary>
        /// ViewSize above which a model with a far LOD draws it. At 20 a cell is about 27 pixels tall at
        /// 1080p, where detail under a few pixels no longer reads but silhouettes still do.
        /// </summary>
        public const float FarLodViewSize = 20f;

        /// <summary>ViewSize below which built roofs are not drawn: zoomed in this far the player is looking at a
        /// household, not at the village, and the flat roof overlay still marks which floor is covered. Above the
        /// play zoom (12) since playtest 3: at 12 a roof hid everyone indoors, worst at night. At 20 since playtest 4,
        /// where the middle zoom (12-13) still hid them: roofs come back where the far models and the citizen marks
        /// take over (<see cref="FarLodViewSize"/>), the zoom at which the village, not a household, is the view.</summary>
        public const float RoofHideViewSize = 20f;

        /// <summary>The player's roof toggle (the R key when nothing is being placed): every built roof lifted off
        /// at every zoom. The house under the selection is lifted whatever this says (<see cref="RoofCutAt"/>).</summary>
        public static bool RoofsHidden { get; set; }

        /// <summary>Whether built roofs are drawn at <paramref name="viewSize"/>: not toggled off and not zoomed in
        /// past <see cref="RoofHideViewSize"/>. The cell picker asks the same, so a click lands where it is seen.</summary>
        public static bool RoofsDrawnAt(float viewSize) => !RoofsHidden && viewSize >= RoofHideViewSize;

        /// <summary>Probe only (FrameCostProbe -framecost-wiring): every house plot in this roof style, to see each
        /// style in place without researching each rung. Null in play.</summary>
        public static int? ProbeRoofStyle { get; set; }

        /// <summary>The built roofs as <see cref="RoofBlocks"/> read them, for the inspector and the probes.</summary>
        public IReadOnlyList<RoofBlocks.Block> RoofBlockList => _roofBlocks;

        /// <summary>The light that moves on open water, drawn over the terrain's water cells.</summary>
        public const string WaterGlintShaderName = "SimWorld/WaterGlint";

        /// <summary>How far across, in cells, an item with no art draws: an object on the floor, not a building.</summary>
        public const float ItemFallbackSize = 0.34f;

        /// <summary>
        /// The interior of a field of <c>X</c> draws the art family <c>XMass</c>, where the model pipeline has
        /// delivered one: a cell-filling slab in place of a boulder, so a rock field reads as one mass rather
        /// than a grid of stones. Not a defName; see <see cref="FamilyFor"/>.
        /// </summary>
        public const string MassSuffix = "Mass";

        // The four sides of a chunk, as bits, for "which neighbours must look again".
        private const int West = 1, East = 2, South = 4, North = 8;

        [Header("Layers")]
        [SerializeField] private bool _drawTerrain = true;
        [SerializeField] private bool _drawRoofs = true;
        [SerializeField] private bool _drawThings = true;
        [SerializeField] private bool _drawPawns = true;

        [Header("In-place changes (brief trap 1)")]
        [Tooltip("Seconds of host time between full re-pulls that catch plant growth stages and stack counts, which change without a chunk delta.")]
        [SerializeField] private float _repullSeconds = 2f;

        [Header("Optional status readout")]
        [SerializeField] private Text _status;

        // ---- seam state ----
        private MapViewVersions _held;
        private bool _hasScene;

        // ---- terrain and roofs: one version each, whole-layer, rebuilt only when the version moves ----
        private Mesh _groundQuad;
        private Texture2D _terrainTex;
        private Texture2D _roofTex;
        private Material _terrainMat;
        private bool _fidelityTerrain;  // _terrainMat is SimWorld/FidelityTerrain, not the URP Lit fallback
        private Texture2D _occTex;      // ground darkening near trees and buildings, one texel per cell
        private float[] _occWeight;     // per cell: how much stands on it, then blurred
        private float[] _occScratch;
        private byte[] _occBytes;
        private bool _occDirty;
        private float _nextOccTime;
        private Material _roofMat;
        private Mesh _roofMesh;                                         // built roofs in 3D, RoofBlocks
        private RoofLayer _roofLayer;                                   // the last roof layer, for a rebuild without a new one
        private bool[] _roofNatural;
        private bool[] _roofEarthen;
        private int _roofCut = -1;                                      // the block lifted off over the selection
        private readonly List<RoofBlocks.Block> _roofShown = new List<RoofBlocks.Block>();
        private readonly List<Material> _roofBlockMats = new List<Material>(); // per roof palette entry
        private readonly HouseKitLayer _houseKit = new HouseKitLayer(); // kit roofs, chimneys, windows (HouseKit)
        private readonly BuildingKitLayer _buildingKit = new BuildingKitLayer(); // public buildings' dressing (BuildingKit)
        private readonly List<RoofBlocks.Block> _roofBlocks = new List<RoofBlocks.Block>();
        private readonly List<RoofBlocks.Plot> _plots = new List<RoofBlocks.Plot>(); // dwelling plots, then public ones
        private int _dwellingPlots;            // how many of _plots are dwellings; the public buildings' follow
        private int _publicPlotsVersion = -1;  // the building kit's Version the public plots were last taken at
        private string _tallKey = "";          // what the stacked walls were last drawn for (Storeys.KeyOf)
        private readonly List<WallLooks.HousePlot> _housePlots = new List<WallLooks.HousePlot>(); // for wall looks
        private string _housePlotsKey = "";   // what the wall looks were last drawn for
        private int _sizeX;
        private int _sizeZ;

        // ---- motion (AGENTS.md section 3): plants sway in their own material, water glints in one overlay ----
        private readonly HashSet<string> _plantKeys = new HashSet<string>();

        // ---- wall cutaway: walls between the camera and the selected cell drawn low ----

        /// <summary>Batch keys drawn from a wall def (<c>Wall*</c>), the only things the cutaway lowers.</summary>
        private readonly HashSet<string> _wallKeys = new HashSet<string>();

        /// <summary>How far in front of the selected cell, toward the camera, walls are cut (cells along the view).</summary>
        public const float CutawayDepth = 3f;

        /// <summary>How far to either side of the line from the camera to the selected cell walls are cut.</summary>
        public const float CutawayHalfWidth = 2f;

        /// <summary>A cut wall keeps this share of its height: a stub that still shows where the wall runs.</summary>
        public const float CutawayHeight = 0.15f;

        /// <summary>No cutaway beyond this zoom: there a room is a few pixels and its roof is drawn anyway.</summary>
        public const float CutawayMaxViewSize = 24f;

        private static readonly Matrix4x4 CutawaySquash = Matrix4x4.Scale(new Vector3(1f, CutawayHeight, 1f));

        /// <summary>
        /// Whether a wall standing at <paramref name="wall"/> (its position, y ignored) is between the iso camera
        /// and the centre of <paramref name="focus"/>, the selected cell: in front of it by up to
        /// <see cref="CutawayDepth"/> along the view, and within <see cref="CutawayHalfWidth"/> of the line of
        /// sight. The camera looks along +x+z (<see cref="IsoCamera.Yaw"/> 45), so a wall on the cell's south or
        /// west side, which hid a body on a bed against it at the 30° pitch, is cut; one behind it is not.
        /// </summary>
        public static bool CutsAway(Vector3 wall, Vector2Int focus)
        {
            float dx = focus.x + 0.5f - wall.x, dz = focus.y + 0.5f - wall.z;
            const float inv = 0.70710678f;
            float along = (dx + dz) * inv;
            float side = (dx - dz) * inv;
            return along > 0f && along <= CutawayDepth && side >= -CutawayHalfWidth && side <= CutawayHalfWidth;
        }

        private bool _cutting;
        private Vector2Int _cutFocus;
        private Material _swayMat;
        private readonly Dictionary<Material, Material> _fidelitySwayByMaterial = new Dictionary<Material, Material>();
        private Texture2D _waterTex;
        private Material _waterMat;
        private bool _hasWater;

        // ---- snow: one overlay, re-uploaded only when its version moves and a cell's opacity changes ----
        private readonly SnowOverlay _snow = new SnowOverlay();
        private SnowLayer _pendingSnow;   // the newest layer a delta carried, not yet applied
        private float _nextSnowTime;

        /// <summary>
        /// Seconds between snow re-maps while it keeps changing. During a snowstorm the seam's snow version moves
        /// almost every tick (a blizzard run to tick 40,000 re-uploaded 24,562 times unthrottled), and the eye
        /// cannot see snow deepen frame by frame; the newest layer is held and applied at most this often.
        /// </summary>
        private const float SnowRebuildSeconds = 0.5f;

        // ---- things: chunk is the batch boundary, which is why they are chunked at all ----
        private readonly Dictionary<int, Dictionary<string, List<Matrix4x4>>> _chunkBatches =
            new Dictionary<int, Dictionary<string, List<Matrix4x4>>>();
        private readonly Dictionary<int, Bounds> _chunkBounds = new Dictionary<int, Bounds>();
        private readonly Dictionary<string, List<Matrix4x4>> _thingBatches =
            new Dictionary<string, List<Matrix4x4>>();
        private readonly Plane[] _frustum = new Plane[6];
        private int _visibleChunks;

        // ---- mass fields: which cell holds which mass-capable thing, so "is it surrounded" is four reads ----
        // The grid is map-wide because a cell's neighbour can be in the next chunk. Each chunk's last view is
        // kept so that chunk can be re-emitted when a neighbour's border changes; it is exactly what is drawn.
        private readonly Dictionary<string, MassFamily> _massByDefName = new Dictionary<string, MassFamily>();
        private readonly Dictionary<int, MapViewChunk> _chunkViews = new Dictionary<int, MapViewChunk>();
        private int[] _massGrid;      // per cell: MassFamily.Id of the single-cell thing standing on it, 0 for none
        private bool[] _openWater;    // per cell: open water (TerrainClass 0), for a channel's mouth (FenceLinks.JoinsWater)
        private string[] _groundKind; // per cell: the ground's look suffix for wild undergrowth, null for soil (GroundLooks)
        private int[] _massScratch;   // one chunk's worth of the same, while it is being rewritten
        private int _chunksX;

        // ---- changed chunks waiting for their rebuild: the newest view of each, oldest first ----
        private readonly Dictionary<int, MapViewChunk> _pendingChunks = new Dictionary<int, MapViewChunk>();
        private readonly List<int> _pendingOrder = new List<int>();

        // ---- era looks: the town's era the built chunks were drawn for (EraLooks) ----
        private string _drawnEra;
        private readonly System.Diagnostics.Stopwatch _chunkClock = new System.Diagnostics.Stopwatch();

        /// <summary>
        /// Real milliseconds a frame may spend rebuilding changed chunks. At the fastest speeds a frame runs tens of
        /// ticks and a dozen chunks change in it, and rebuilding them all was 3 ms of a 25 ms frame (playtest 4's
        /// town, Editor); the rest wait for the next frame, each at its newest view, so a chunk that changes again
        /// meanwhile is rebuilt once. At least one is rebuilt every frame, so nothing waits for ever.
        /// </summary>
        public const double ChunkRebuildBudgetMs = 1.0;

        /// <summary>Ticks between two map reads at or above which the sim counts as running fast.</summary>
        public const int FastPumpTicks = 12;

        /// <summary>
        /// While the sim runs fast (speed 5 runs about 65 ticks in a frame of about 32 ms), the map is read at most
        /// this often: a read of what changed cost 1.3-1.5 ms and the rebuilds behind it more, every frame, for pawns
        /// that jump tens of ticks between frames anyway (they still glide between reads, over the measured
        /// period). At the slower speeds a frame holds a few ticks and the map is read every frame, as before.
        /// </summary>
        public const float FastPumpSeconds = 1f / 15f;

        private float _nextPumpTime;
        private int _lastPumpTicks = int.MinValue;

        /// <summary>How long to wait before the next map read, after one that found the sim <paramref name="ticksSinceLast"/>
        /// ticks on from the read before.</summary>
        public static float PumpDelayAfter(int ticksSinceLast) => ticksSinceLast >= FastPumpTicks ? FastPumpSeconds : 0f;

        /// <summary>Changed chunks not yet rebuilt, for the speed probe and the tests.</summary>
        public int PendingChunkCount => _pendingOrder.Count;

        /// <summary>Queues <paramref name="chunk"/> for its rebuild, replacing any older view of the same chunk
        /// still waiting. Its place in the queue is where it first came in.</summary>
        public static void QueueChunk(Dictionary<int, MapViewChunk> pending, List<int> order, MapViewChunk chunk)
        {
            if (!pending.ContainsKey(chunk.Index)) order.Add(chunk.Index);
            pending[chunk.Index] = chunk;
        }

        /// <summary>Rebuilds queued chunks, oldest first, until <see cref="ChunkRebuildBudgetMs"/> is spent (at least one).</summary>
        private void RebuildPendingChunks()
        {
            if (_pendingOrder.Count == 0) return;
            _chunkClock.Restart();
            int done = 0;
            while (done < _pendingOrder.Count)
            {
                int index = _pendingOrder[done++];
                RebuildChunk(_pendingChunks[index]);
                _pendingChunks.Remove(index);
                if (_chunkClock.Elapsed.TotalMilliseconds >= ChunkRebuildBudgetMs) break;
            }
            _pendingOrder.RemoveRange(0, done);
        }

        // ---- in-place re-pull: what each chunk's growth stages and stack counts were when last rebuilt ----
        private readonly Dictionary<int, int> _chunkSignatures = new Dictionary<int, int>();
        private float _nextRepullTime;

        // ---- selection: one flat tile, one draw ----
        private Material _selectionMat;

        // ---- placement ghost: one translucent draw of the pending blueprint's art ----
        private const string BlueprintPrefix = "Blueprint_";
        private const float GhostAlpha = 0.5f;
        private Material _ghostMat;
        private string _ghostDefName;   // the defName the cache below was resolved for
        private string _ghostKey;
        private bool _ghostIsFallback;
        private Color _ghostBaseTint;     // the ghost's own colour, before the fits / does-not-fit tint
        private bool? _ghostFitsDrawn;    // the fit the material was last tinted for

        // ---- pawns: never chunked, never versioned, always complete ----
        private readonly Dictionary<int, PawnDraw> _pawns = new Dictionary<int, PawnDraw>();
        private readonly Dictionary<string, List<Matrix4x4>> _pawnBatches =
            new Dictionary<string, List<Matrix4x4>>();
        private readonly Dictionary<string, List<Matrix4x4>> _pawnModelBatches =
            new Dictionary<string, List<Matrix4x4>>();
        // Parallel to _pawnModelBatches, one tunic tint per matrix: the colours ride the same instanced draw.
        private readonly Dictionary<string, List<Vector4>> _pawnModelTints =
            new Dictionary<string, List<Vector4>>();
        private static readonly Vector4[] TintScratch = new Vector4[MaxInstancesPerBatch];
        private static readonly int TunicTintId = Shader.PropertyToID("_TunicTint");
        private MaterialPropertyBlock _tintBlock;

        // ---- stuff: what a wall or door is built of (graphics plan E2) ----
        // Per chunk and merged, parallel to the batch lists of the same key, one tint per matrix; only keys a
        // stuff-built thing drew in carry one (a key with none draws as it always did).
        private readonly Dictionary<int, Dictionary<string, List<Vector4>>> _chunkStuffTints =
            new Dictionary<int, Dictionary<string, List<Vector4>>>();
        private readonly Dictionary<string, List<Vector4>> _thingStuffTints = new Dictionary<string, List<Vector4>>();
        private static readonly int StuffTintId = Shader.PropertyToID("_StuffTint");
        private MaterialPropertyBlock _stuffBlock;

        // ---- fire (graphics plan X1): flames per chunk, merged for the chunks on screen ----
        private readonly Dictionary<int, List<Vector3>> _chunkFires = new Dictionary<int, List<Vector3>>();
        private readonly List<Vector3> _fires = new List<Vector3>();
        private readonly Matrix4x4[] _flameScratch = new Matrix4x4[MaxInstancesPerBatch];
        private Mesh _flameMesh;
        private Material _flameOuterMat;
        private Material _flameInnerMat;
        private readonly List<int> _retired = new List<int>();
        // One list and one unlit material per PawnMark (index 0, None, stays empty): four draws at most.
        private readonly List<Matrix4x4>[] _markBatches =
            { new List<Matrix4x4>(), new List<Matrix4x4>(), new List<Matrix4x4>(), new List<Matrix4x4>(), new List<Matrix4x4>() };
        private readonly Material[] _markMats = new Material[5];
        // The dark trim behind every marker (PawnMarks.TrimScale), one batch whatever the mark.
        private readonly List<Matrix4x4> _markTrims = new List<Matrix4x4>();
        private Material _markTrimMat;
        private Mesh _capsule;
        private Mesh _markMesh;
        private Mesh _smudgeMesh;
        private int _lastTicksGame = int.MinValue;
        private float _lastTickRealTime;
        private float _tickPeriod = 1f / 60f;

        // ---- fidelity ground: shader properties, read once ----
        private static readonly int CellTexId = Shader.PropertyToID("_CellTex");
        private static readonly int OccTexId = Shader.PropertyToID("_OccTex");
        private static readonly int MapSizeId = Shader.PropertyToID("_MapSize");
        private static readonly int NoiseTexId = Shader.PropertyToID("_NoiseTex");
        private Texture2D _noiseTex;
        private static readonly int DetailId = Shader.PropertyToID("_Detail");

        /// <summary>Seconds between rebuilds of the ground occlusion map while chunks keep changing.</summary>
        private const float OcclusionRebuildSeconds = 0.5f;

        // ---- shared caches ----
        private readonly Dictionary<string, GameObject> _prefabByBatchKey = new Dictionary<string, GameObject>();
        private readonly Dictionary<string, Mesh> _meshByBatchKey = new Dictionary<string, Mesh>();
        private readonly Dictionary<string, Mesh> _farMeshByBatchKey = new Dictionary<string, Mesh>();   // null: none
        private readonly Dictionary<string, Matrix4x4> _modelMatrixByBatchKey = new Dictionary<string, Matrix4x4>();
        private readonly Dictionary<string, float> _modelBackByBatchKey = new Dictionary<string, float>();
        private readonly Dictionary<string, Material> _matByBatchKey = new Dictionary<string, Material>();
        private static readonly Matrix4x4[] Scratch = new Matrix4x4[MaxInstancesPerBatch];

        /// <summary>What the renderer is doing, in the words the seam used. Never an exception: "no game",
        /// "no settlement on that tile" and "no interior yet" are three different sentences to show.</summary>
        public string Status { get; private set; } = "Waiting for content.";

        /// <summary>Whether a map is currently built and drawing. Public so a test or a HUD can ask.</summary>
        public bool HasScene => _hasScene;

        /// <summary>Cells across, of the map currently built. Zero when there is no scene.</summary>
        public int SizeX => _sizeX;

        /// <summary>Cells deep, of the map currently built. Zero when there is no scene.</summary>
        public int SizeZ => _sizeZ;

        /// <summary>Distinct instanced batches things currently draw in — one per defName per variant.</summary>
        public int ThingBatchCount => _thingBatches.Count;

        /// <summary>Chunks whose things the map holds geometry for. Zero when there is no scene.</summary>
        public int ChunkCount => _chunkBatches.Count;

        /// <summary>Chunks that passed the frustum test last frame and had their things drawn.</summary>
        public int VisibleChunkCount => _visibleChunks;

        /// <summary>Pawns currently drawn. A pawn that left the map or died is retired, not stale.</summary>
        public int PawnCount => _pawns.Count;

        /// <summary>The snow overlay, for tests and probes that ask whether it redrew.</summary>
        public SnowOverlay Snow => _snow;

        /// <summary>The ground's cell texture (RGB palette colour, A class), or null with no scene. Read by the
        /// ground dressing (<see cref="GroundDressing"/>), which draws beside this renderer, not in it.</summary>
        public Texture2D CellTexture => _terrainTex;

        /// <summary>Raised after the terrain layer is rebuilt (open, and whenever its version moves).</summary>
        public event System.Action<ViewTerrainLayer> TerrainRebuilt;

        /// <summary>Raised when a chunk's view is taken in: on open, and whenever the chunk changed.</summary>
        public event System.Action<MapViewChunk> ChunkViewChanged;

        /// <summary>Raised when the scene is dropped (a load, a resync, the map gone).</summary>
        public event System.Action SceneDropped;

        /// <summary>Raised when the roof layer is taken in: on open, and whenever roofs change.</summary>
        public event System.Action<RoofLayer> RoofsRebuilt;

        /// <summary>
        /// Snow depth per cell (0..1, the core's cell index order) at <paramref name="version"/>; see
        /// <see cref="SnowOverlay.Apply"/>. The pump calls it with the seam's <c>SnowLayer</c> on first open and
        /// whenever a delta carries one; the probe's synthetic field (<c>-framecost-snow</c>) comes in here too.
        /// Ignored while no map is built, since the overlay is sized to the map.
        /// </summary>
        public bool SetSnowDepths(int version, IReadOnlyList<float> depths)
        {
            if (!_hasScene || depths == null || depths.Count != _sizeX * _sizeZ) return false;
            return _snow.Apply(version, _sizeX, _sizeZ, depths);
        }

        /// <summary>Chunks the last scheduled re-pull rebuilt because a plant changed growth stage or a stack
        /// changed count. Zero when nothing grew; public so the Editor can verify the schedule runs.</summary>
        public int RepulledChunksLastPass { get; private set; }

        private void Awake()
        {
            CoreContentBootstrap.EnsureLoaded();
            VisualRegistry.EnsureLoaded();
            _groundQuad = BuildUnitQuadDoubleSided();
            _capsule = BuiltinMesh(PrimitiveType.Capsule);
            _markMesh = BuiltinMesh(PrimitiveType.Cube);
            _flameMesh = BuildFlameMesh();
        }

        // Profiler samples for the per-frame work (no-ops in a non-development player), so a speed-5 frame can be
        // split into the seam read, the rebuilds and the draw.
        private static readonly ProfilerMarker PumpMarker = new ProfilerMarker("MapRenderer.Pump");
        private static readonly ProfilerMarker DeltaMarker = new ProfilerMarker("MapRenderer.CaptureChanges");
        private static readonly ProfilerMarker ChunksMarker = new ProfilerMarker("MapRenderer.RebuildChunks");
        private static readonly ProfilerMarker PawnsMarker = new ProfilerMarker("MapRenderer.SetPawns");
        private static readonly ProfilerMarker RepullMarker = new ProfilerMarker("MapRenderer.Repull");
        private static readonly ProfilerMarker DrawMarker = new ProfilerMarker("MapRenderer.Draw");

        private void Update()
        {
            using (PumpMarker.Auto()) Pump();
            using (DrawMarker.Auto()) Draw();
            if (_status != null) _status.text = Status;
        }

        // ------------------------------------------------------------------ the loop from the brief

        private void Pump()
        {
            if (!_hasScene)
            {
                MapViewSnapshot snapshot = MapViewSnapshot.Capture();

                // ContentLoaded before anything else: an unloaded host otherwise gets a valid-looking
                // empty snapshot, which reads exactly like a civilization that has not started. The god
                // view was bitten by this once already.
                if (!snapshot.ContentLoaded) { Status = "Core content not loaded."; return; }
                if (!snapshot.HasMap) { Status = snapshot.AbsenceReason; return; }

                BuildScene(snapshot);
                _held = snapshot.Versions;   // carries the snow version back, as it does terrain's and roofs'
                _hasScene = true;
                SetSnowDepths(snapshot.Snow.Version, snapshot.Snow.Depths);
                return;
            }

            if (Time.unscaledTime < _nextPumpTime)
            {
                // Between reads, the queued rebuilds go on.
                using (ChunksMarker.Auto()) RebuildPendingChunks();
                return;
            }
            MapViewDelta delta;
            using (DeltaMarker.Auto()) delta = MapViewSnapshot.CaptureChanges(_held);
            if (!delta.HasMap) { DropScene(); Status = delta.AbsenceReason; return; }

            // A resync means the held versions describe a map this one no longer is. Drop and let the
            // branch above rebuild from a full capture next frame, rather than patch across the seam.
            if (delta.FullResync) { DropScene(); return; }

            if (delta.Terrain != null) RebuildTerrain(delta.Terrain);
            SetPlots(delta.Dwellings);
            if (delta.Roofs != null) RebuildRoofs(delta.Roofs);
            if (delta.Snow != null) _pendingSnow = delta.Snow;
            if (_pendingSnow != null && Time.unscaledTime >= _nextSnowTime)
            {
                _nextSnowTime = Time.unscaledTime + SnowRebuildSeconds;
                SetSnowDepths(_pendingSnow.Version, _pendingSnow.Depths);
                _pendingSnow = null;
            }
            using (ChunksMarker.Auto())
            {
                // Before the delta's chunks, so a chunk the delta also changed is rebuilt at its newer view.
                string era = CurrentEra();
                if (!string.Equals(era, _drawnEra, System.StringComparison.Ordinal)) RedrawForEra(era);
                for (int i = 0; i < delta.ChangedChunks.Count; i++) QueueChunk(_pendingChunks, _pendingOrder, delta.ChangedChunks[i]);
                RebuildPendingChunks();
            }
            using (PawnsMarker.Auto()) SetPawns(delta.Pawns, delta.TicksGame);

            _held = delta.Versions;
            if (_lastPumpTicks != int.MinValue) _nextPumpTime = Time.unscaledTime + PumpDelayAfter(delta.TicksGame - _lastPumpTicks);
            _lastPumpTicks = delta.TicksGame;

            if (Time.unscaledTime >= _nextRepullTime)
            {
                _nextRepullTime = Time.unscaledTime + _repullSeconds;
                using (RepullMarker.Auto()) RepullInPlaceChanges();
            }
            Status = $"{_sizeX}x{_sizeZ} — tick {delta.TicksGame} — {_pawns.Count} pawns, {_thingBatches.Count} batches";
        }

        /// <summary>The civilization's era as the god view last saw it, or null before the first capture.</summary>
        private static string CurrentEra() => SimWorldHost.UI.UiShell.LatestSnapshot?.Era?.CurrentEraDefName;

        /// <summary>The model family a thing is drawn as in the era the chunks are built for (see
        /// <see cref="EraLooks"/>): an era look such as <c>Bed_SticksAndStones</c>, or the defName itself.</summary>
        private string EraFamily(string defName) => EraLooks.FamilyFor(defName, _drawnEra);

        /// <summary>
        /// The town has entered another era: every built chunk is queued again from its last view, so beds,
        /// graves and benches change to the new era's look over the next few frames, inside the usual rebuild
        /// budget. A chunk already waiting keeps its newer view. The placement ghost resolves again too.
        /// </summary>
        private void RedrawForEra(string era)
        {
            _drawnEra = era;
            _ghostDefName = null;
            foreach (KeyValuePair<int, MapViewChunk> kv in _chunkViews)
                if (!_pendingChunks.ContainsKey(kv.Key)) QueueChunk(_pendingChunks, _pendingOrder, kv.Value);
        }

        private void BuildScene(MapViewSnapshot snapshot)
        {
            SizeMassGrid(snapshot.SizeX, snapshot.SizeZ, snapshot.ChunksX);
            RebuildTerrain(snapshot.Terrain);
            SetPlots(snapshot.Dwellings);
            RebuildRoofs(snapshot.Roofs);
            _drawnEra = CurrentEra();
            for (int i = 0; i < snapshot.Chunks.Count; i++) RebuildChunk(snapshot.Chunks[i]);
            SetPawns(snapshot.Pawns, snapshot.TicksGame);
            _nextRepullTime = Time.unscaledTime + _repullSeconds;
            Status = $"Opened {snapshot.SettlementName} — {_sizeX}x{_sizeZ}, {_pawns.Count} pawns";
        }

        private void DropScene()
        {
            _hasScene = false;
            _held = null;
            _sizeX = 0;
            _sizeZ = 0;
            _chunkBatches.Clear();
            _chunkStuffTints.Clear();
            _thingStuffTints.Clear();
            _chunkFires.Clear();
            _fires.Clear();
            _chunkBounds.Clear();
            _chunkSignatures.Clear();
            _chunkViews.Clear();
            _pendingChunks.Clear();
            _pendingOrder.Clear();
            _nextPumpTime = 0f;
            _lastPumpTicks = int.MinValue;
            _massGrid = null;
            _chunksX = 0;
            RepulledChunksLastPass = 0;
            _thingBatches.Clear();
            _pawns.Clear();
            _pawnBatches.Clear();
            _pawnModelBatches.Clear();
            _pawnModelTints.Clear();
            _visibleChunks = 0;
            _lastTicksGame = int.MinValue;
            if (_terrainTex != null) { Destroy(_terrainTex); _terrainTex = null; }
            if (_occTex != null) { Destroy(_occTex); _occTex = null; }
            if (_noiseTex != null) { Destroy(_noiseTex); _noiseTex = null; }
            _occDirty = false;
            if (_roofTex != null) { Destroy(_roofTex); _roofTex = null; }
            if (_roofMesh != null) { Destroy(_roofMesh); _roofMesh = null; }
            _roofBlocks.Clear();
            _houseKit.Clear();
            _buildingKit.Clear();
            _roofLayer = null;
            _roofCut = -1;
            _plots.Clear();
            _dwellingPlots = 0;
            _tallKey = "";
            PublicPlots = System.Array.Empty<RoofBlocks.Plot>();
            if (_waterTex != null) { Destroy(_waterTex); _waterTex = null; }
            _hasWater = false;
            _snow.Clear();
            _pendingSnow = null;
            _nextSnowTime = 0f;
            SceneDropped?.Invoke();
        }

        /// <summary>
        /// The answer to the brief's trap 1. Plant growth and stack counts are field writes that dirty no
        /// chunk, so no delta ever carries them; this re-captures the whole map on a slow schedule and
        /// rebuilds only the chunks whose <see cref="InPlaceSignature"/> moved since that chunk was last
        /// built. Versions stay the delta path's business: a chunk rebuilt here from a newer read is rebuilt
        /// again by the next delta, which costs one chunk and is never wrong.
        /// </summary>
        private void RepullInPlaceChanges()
        {
            MapViewSnapshot snapshot = MapViewSnapshot.Capture();

            // A different session or no map is the delta path's to handle next frame, as a resync.
            if (!snapshot.HasMap || _held == null || snapshot.SessionId != _held.SessionId) return;

            int rebuilt = 0;
            IReadOnlyList<MapViewChunk> chunks = snapshot.Chunks;
            for (int i = 0; i < chunks.Count; i++)
            {
                MapViewChunk chunk = chunks[i];
                // This read is newer than any view still queued: a queued chunk is rebuilt from it now instead.
                if (_pendingChunks.Remove(chunk.Index))
                {
                    _pendingOrder.Remove(chunk.Index);
                    RebuildChunk(chunk);
                    rebuilt++;
                    continue;
                }
                int held;
                if (_chunkSignatures.TryGetValue(chunk.Index, out held) && held == InPlaceSignature(chunk.Things)) continue;
                RebuildChunk(chunk);
                rebuilt++;
            }
            RepulledChunksLastPass = rebuilt;
        }

        /// <summary>
        /// Growth stage of a plant, from <see cref="ThingView.PlantGrowth"/>: 0 below 25%, 1 from 25% to
        /// below 60%, 2 from 60%. The core's suggested thresholds, the same 25/60 bands REQ-001 section 3
        /// uses for construction. Only a stage change triggers a re-pull rebuild; the drawn scale stays
        /// continuous.
        /// </summary>
        public static int GrowthStage(float growth)
        {
            if (growth < 0.25f) return 0;
            if (growth < 0.60f) return 1;
            return 2;
        }

        /// <summary>
        /// One number for everything in a chunk that changes in place: each plant's growth stage and each
        /// item's stack count, keyed by ThingId. Anything else that changes moves the chunk's version and
        /// arrives as a delta. A hash, so a collision could hide one change until the next one; that is a
        /// few seconds' staleness at worst and the price of comparing without allocating.
        /// </summary>
        private static int InPlaceSignature(IReadOnlyList<ThingView> things)
        {
            unchecked
            {
                int h = 17;
                for (int i = 0; i < things.Count; i++)
                {
                    ThingView t = things[i];
                    int value;
                    if (t.Category == ThingCategory.Plant) value = GrowthStage(t.PlantGrowth);
                    else if (t.Category == ThingCategory.Item) value = t.StackCount;
                    else continue;
                    h = (h * 31 + t.ThingId) * 31 + value;
                }
                return h;
            }
        }

        // ------------------------------------------------------------------ terrain and roofs

        private void RebuildTerrain(ViewTerrainLayer layer)
        {
            _sizeX = layer.SizeX;
            _sizeZ = layer.SizeZ;

            var palette = new Color32[layer.Palette.Count];
            for (int i = 0; i < palette.Length; i++)
            {
                Color32 c = StableColor(layer.Palette[i]);
                c.a = TerrainClass(layer.Palette[i]);   // read only by FidelityTerrain; URP Lit ignores it
                palette[i] = c;
            }

            EnsureTexture(ref _terrainTex, "SimWorld/Terrain", layer.SizeX, layer.SizeZ);
            var pixels = new Color32[layer.Cells.Count];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = palette[layer.Cells[i]];
            if (_openWater == null || _openWater.Length != pixels.Length) _openWater = new bool[pixels.Length];
            for (int i = 0; i < pixels.Length; i++) _openWater[i] = palette[layer.Cells[i]].a == 0;
            var kinds = new string[layer.Palette.Count];
            for (int i = 0; i < kinds.Length; i++) kinds[i] = GroundLooks.KindFor(layer.Palette[i]);
            if (_groundKind == null || _groundKind.Length != pixels.Length) _groundKind = new string[pixels.Length];
            for (int i = 0; i < pixels.Length; i++) _groundKind[i] = kinds[layer.Cells[i]];
            _terrainTex.SetPixels32(pixels);
            _terrainTex.Apply(false);

            if (_terrainMat == null)
            {
                // The fidelity ground (FidelityTerrain: blended cell edges, noise, shoreline, occlusion near
                // what stands on it). If that shader is missing, the old ground: the palette colour straight on
                // a lit, matte surface with the cell texture as its base map.
                Shader ground = Shader.Find("SimWorld/FidelityTerrain");
                _fidelityTerrain = ground != null;
                _terrainMat = new Material(ground != null ? ground : RequireShader("Universal Render Pipeline/Lit")) { name = "SimWorld/TerrainMat" };
                if (!_fidelityTerrain) _terrainMat.SetFloat("_Smoothness", 0f);
            }
            if (_fidelityTerrain)
            {
                _terrainMat.SetTexture(CellTexId, _terrainTex);
                if (_noiseTex == null) _noiseTex = BuildNoiseTexture();
                _terrainMat.SetTexture(NoiseTexId, _noiseTex);
                _snow.SetNoise(_noiseTex);
                _terrainMat.SetVector(MapSizeId, new Vector4(layer.SizeX, layer.SizeZ, 0f, 0f));
                EnsureOcclusion(layer.SizeX, layer.SizeZ);
            }
            else
            {
                _terrainMat.mainTexture = _terrainTex;
            }

            RebuildWater(layer);
            TerrainRebuilt?.Invoke(layer);
        }

        /// <summary>
        /// What kind of ground a terrain defName is, for FidelityTerrain, in the cell texture's alpha:
        /// 0 water, 128 bare ground, 255 vegetated ground. Blended across cell edges by the shader, so the
        /// shoreline and the edge of a meadow come out soft. By name, as the palette maps terrain.
        /// </summary>
        public static byte TerrainClass(string defName)
        {
            if (string.IsNullOrEmpty(defName)) return 128;
            if (defName.StartsWith("Water", System.StringComparison.Ordinal)) return 0;
            if (defName.StartsWith("Soil", System.StringComparison.Ordinal) || defName.StartsWith("Marsh", System.StringComparison.Ordinal)) return 255;
            return 128;
        }

        // ------------------------------------------------------------------ ground occlusion

        private void EnsureOcclusion(int w, int h)
        {
            int cells = w * h;
            if (_occTex == null || _occTex.width != w || _occTex.height != h)
            {
                if (_occTex != null) Destroy(_occTex);
                _occTex = new Texture2D(w, h, TextureFormat.R8, false, true)
                {
                    name = "SimWorld/GroundOcclusion",
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                };
                _occWeight = new float[cells];
                _occScratch = new float[cells];
                _occBytes = new byte[cells];
            }
            _terrainMat.SetTexture(OccTexId, _occTex);
            _occDirty = true;
        }

        /// <summary>
        /// How much a thing darkens the ground it stands on (before the blur spreads it to the neighbours):
        /// a grown tree and a building fully, a bush or crop a little, a floor, an item or filth not at all.
        /// </summary>
        public static float OcclusionWeight(ThingCategory category, AltitudeLayer altitude, string defName, float plantGrowth)
        {
            switch (category)
            {
                case ThingCategory.Plant:
                    float grown = 0.25f + 0.75f * Mathf.Clamp01(plantGrowth);
                    return (defName != null && defName.Contains("Tree") ? 1f : 0.25f) * grown;
                case ThingCategory.Building:
                    return altitude == AltitudeLayer.Floor || altitude == AltitudeLayer.FloorEmplacement ? 0f : 0.9f;
                default:
                    return 0f;
            }
        }

        /// <summary>
        /// Rebuilds the ground occlusion map from every chunk's last view: each thing's weight on its
        /// footprint, then two passes of a separable [1 2 1] blur so the darkening reaches about two cells
        /// out. Whole-map (40,000 cells on 200x200), at most every <see cref="OcclusionRebuildSeconds"/> and
        /// only when a chunk changed. Allocates nothing after the first build.
        /// </summary>
        private void RebuildOcclusion()
        {
            _occDirty = false;
            int w = _sizeX, h = _sizeZ;
            System.Array.Clear(_occWeight, 0, _occWeight.Length);
            foreach (KeyValuePair<int, MapViewChunk> kv in _chunkViews)
            {
                IReadOnlyList<ThingView> things = kv.Value.Things;
                for (int i = 0; i < things.Count; i++)
                {
                    ThingView t = things[i];
                    float weight = OcclusionWeight(t.Category, t.Altitude, t.DefName, t.PlantGrowth);
                    if (weight <= 0f) continue;
                    int x1 = Mathf.Min(w, t.OccupiedMin.x + Mathf.Max(1, t.OccupiedSize.x));
                    int z1 = Mathf.Min(h, t.OccupiedMin.z + Mathf.Max(1, t.OccupiedSize.z));
                    for (int z = Mathf.Max(0, t.OccupiedMin.z); z < z1; z++)
                        for (int x = Mathf.Max(0, t.OccupiedMin.x); x < x1; x++)
                            _occWeight[z * w + x] = Mathf.Max(_occWeight[z * w + x], weight);
                }
            }

            for (int pass = 0; pass < 2; pass++)
            {
                BlurAxis(_occWeight, _occScratch, w, 1, w);
                BlurAxis(_occScratch, _occWeight, w, w, h);
            }

            for (int i = 0; i < _occBytes.Length; i++) _occBytes[i] = (byte)(Mathf.Clamp01(_occWeight[i] * 1.4f) * 255f);
            _occTex.SetPixelData(_occBytes, 0);
            _occTex.Apply(false);
        }

        /// <summary>Side of <see cref="BuildNoiseTexture"/>, in texels.</summary>
        public const int NoiseSize = 256;

        /// <summary>Noise lattice cells across <see cref="BuildNoiseTexture"/>: FidelityTerrain samples it at
        /// noise coordinate / NoisePeriod, so one unit of noise coordinate is one lattice cell.</summary>
        public const int NoisePeriod = 32;

        /// <summary>
        /// FidelityTerrain's value noise, baked once into a tiling, mipmapped texture so the ground pays a few
        /// texture reads per pixel instead of about thirty hashes (that arithmetic was 0.6 to 1.1 ms of GPU
        /// per frame in a Release player). R, G, A: single value-noise octaves with different seeds; B: three
        /// octaves (periods 32, 64, 128 at weights 0.6, 0.3, 0.1), the patch noise. Wraps exactly at the edge.
        /// </summary>
        public static Texture2D BuildNoiseTexture()
        {
            var pixels = new Color32[NoiseSize * NoiseSize];
            float scale = (float)NoisePeriod / NoiseSize;
            for (int y = 0; y < NoiseSize; y++)
                for (int x = 0; x < NoiseSize; x++)
                {
                    float u = x * scale, v = y * scale;
                    float fbm = TileNoise(u, v, NoisePeriod, 3) * 0.6f
                                + TileNoise(u * 2f, v * 2f, NoisePeriod * 2, 4) * 0.3f
                                + TileNoise(u * 4f, v * 4f, NoisePeriod * 4, 5) * 0.1f;
                    pixels[y * NoiseSize + x] = new Color32(
                        (byte)(TileNoise(u, v, NoisePeriod, 0) * 255f + 0.5f),
                        (byte)(TileNoise(u, v, NoisePeriod, 1) * 255f + 0.5f),
                        (byte)(fbm * 255f + 0.5f),
                        (byte)(TileNoise(u, v, NoisePeriod, 2) * 255f + 0.5f));
                }
            var tex = new Texture2D(NoiseSize, NoiseSize, TextureFormat.RGBA32, true, true)
            {
                name = "SimWorld/GroundNoise",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Trilinear,
            };
            tex.SetPixels32(pixels);
            tex.Apply(true);
            return tex;
        }

        /// <summary>Value noise in [0,1] at (u, v), smooth across lattice cells and periodic in both axes.</summary>
        public static float TileNoise(float u, float v, int period, int seed)
        {
            int ix = Mathf.FloorToInt(u), iy = Mathf.FloorToInt(v);
            float fx = u - ix, fy = v - iy;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);
            float a = LatticeHash(ix, iy, period, seed), b = LatticeHash(ix + 1, iy, period, seed);
            float c = LatticeHash(ix, iy + 1, period, seed), d = LatticeHash(ix + 1, iy + 1, period, seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        private static float LatticeHash(int x, int y, int period, int seed)
        {
            x = ((x % period) + period) % period;
            y = ((y % period) + period) % period;
            unchecked
            {
                uint h = (uint)x * 0x8da6b343u ^ (uint)y * 0xd8163841u ^ (uint)seed * 0xcb1ab31fu;
                h ^= h >> 13;
                h *= 0x5bd1e995u;
                h ^= h >> 15;
                return (h & 0xffffff) / 16777215f;
            }
        }

        /// <summary>One [1 2 1]/4 pass along an axis: <paramref name="step"/> 1 runs along rows (whose
        /// <paramref name="length"/> is the width), step w along columns (length the height). Edges clamp.</summary>
        public static void BlurAxis(float[] src, float[] dst, int w, int step, int length)
        {
            for (int i = 0; i < src.Length; i++)
            {
                int along = step == 1 ? i % w : i / w;
                float prev = along > 0 ? src[i - step] : src[i];
                float next = along < length - 1 ? src[i + step] : src[i];
                dst[i] = (prev + 2f * src[i] + next) * 0.25f;
            }
        }

        /// <summary>
        /// The water glint's mask: one texel per cell, opaque where the terrain is water. Built with the
        /// terrain and only then, so the glint costs nothing per frame but its one draw.
        /// </summary>
        private void RebuildWater(ViewTerrainLayer layer)
        {
            var isWater = new bool[layer.Palette.Count];
            for (int i = 0; i < isWater.Length; i++) isWater[i] = IsWaterTerrain(layer.Palette[i]);

            EnsureTexture(ref _waterTex, "SimWorld/WaterMask", layer.SizeX, layer.SizeZ);
            var water = new Color32(255, 255, 255, 255);
            var dry = new Color32(0, 0, 0, 0);
            var pixels = new Color32[layer.Cells.Count];
            _hasWater = false;
            for (int i = 0; i < pixels.Length; i++)
            {
                bool wet = isWater[layer.Cells[i]];
                pixels[i] = wet ? water : dry;
                _hasWater |= wet;
            }
            _waterTex.SetPixels32(pixels);
            _waterTex.Apply(false);

            if (_waterMat == null)
            {
                // Found by name like StylizedLit: a missing shader costs the glint, never the map.
                Shader shader = Shader.Find(WaterGlintShaderName);
                if (shader != null) _waterMat = new Material(shader) { name = "SimWorld/WaterGlintMat" };
            }
            if (_waterMat != null) _waterMat.SetTexture("_MaskTex", _waterTex);
        }

        /// <summary>Whether a terrain defName is open water, which glints. Marsh and ice are not.</summary>
        public static bool IsWaterTerrain(string terrainDefName) =>
            terrainDefName != null && terrainDefName.StartsWith(WaterTerrainPrefix, System.StringComparison.Ordinal);

        private void RebuildRoofs(RoofLayer layer)
        {
            RoofsRebuilt?.Invoke(layer);
            var palette = new Color32[layer.Palette.Count];
            for (int i = 0; i < palette.Length; i++)
            {
                RoofView roof = layer.Palette[i];

                // Open ground under overhead mountain shades darker; at 0.13 and 0.88 alpha it read as a black hole
                // in the map (playtest 2, east of the river), so it is a shade, not a blackout.
                // Never hardcode "RoofRockThick". IsThickRoof and IsNatural are carried for exactly this
                // reason, and getting it wrong draws a solid mountain as open sky — on the settlements
                // where roofs matter most.
                Color c = roof.IsNatural
                    ? (roof.IsThickRoof ? new Color(0.22f, 0.21f, 0.24f, 0.6f) : new Color(0.30f, 0.29f, 0.32f, 0.4f))
                    : new Color(0.62f, 0.58f, 0.50f, 0.32f);
                palette[i] = c;
            }

            EnsureTexture(ref _roofTex, "SimWorld/Roofs", layer.SizeX, layer.SizeZ);
            var pixels = new Color32[layer.Cells.Count];
            var clear = new Color32(0, 0, 0, 0);
            for (int i = 0; i < pixels.Length; i++)
            {
                int p = layer.Cells[i];
                pixels[i] = p == RoofLayer.Unroofed ? clear : palette[p];
            }
            _roofTex.SetPixels32(pixels);
            _roofTex.Apply(false);

            if (_roofMat == null)
            {
                _roofMat = new Material(RequireShader("Universal Render Pipeline/Unlit")) { name = "SimWorld/RoofMat" };
                if (_roofMat.HasProperty("_Surface"))
                {
                    _roofMat.SetFloat("_Surface", 1.0f); // Transparent
                    _roofMat.SetFloat("_Blend", 0.0f);   // Alpha blend
                    _roofMat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                    _roofMat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                    _roofMat.SetFloat("_ZWrite", 0.0f);
                    _roofMat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
                    _roofMat.SetOverrideTag("RenderType", "Transparent");
                    _roofMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                }
            }
            _roofMat.mainTexture = _roofTex;

            _roofLayer = layer;
            RebuildRoofBlocks(layer);
        }

        /// <summary>Rebuilds the roof blocks from the last roof layer, with the plots as they are now. For the probe,
        /// which changes <see cref="ProbeRoofStyle"/> between captures; play rebuilds on the roof version.</summary>
        public void RebuildRoofsNow()
        {
            if (_roofLayer == null) return;
            // The plots carry the style they were read with; the probe's forced style replaces it now, not at the
            // next delta, so a capture shows the style it names.
            if (ProbeRoofStyle.HasValue)
            {
                for (int i = 0; i < _plots.Count; i++)
                {
                    _plots[i] = _plots[i].WithStyle(ProbeRoofStyle.Value);
                }
            }
            RebuildRoofBlocks(_roofLayer);
        }

        /// <summary>
        /// The roof block over <paramref name="cell"/> (the selected cell), whose roof is lifted so the house under
        /// it shows its people and beds at any zoom; -1 for none. Public and static for a test.
        /// </summary>
        public static int RoofCutAt(IReadOnlyList<RoofBlocks.Block> blocks, Vector2Int? cell, int sizeX)
        {
            if (!cell.HasValue) return -1;
            for (int i = 0; i < blocks.Count; i++)
            {
                if (blocks[i].Contains(cell.Value.x, cell.Value.y, sizeX)) return i;
            }
            return -1;
        }

        /// <summary>Lifts the roof of block <paramref name="cut"/> (-1: none) by building the mesh without it. Only
        /// when the cut block changes, so a frame with the same selection builds nothing.</summary>
        private void CutRoof(int cut)
        {
            if (cut == _roofCut || _roofLayer == null) return;
            _roofCut = cut;
            BuildRoofMesh();
        }

        /// <summary>Which swatch a built roof is drawn in, by its defName. An earthen roof
        /// (<see cref="RoofView.IsEarthen"/>) not named here is sod, <see cref="EarthenRoofSwatch"/>; any other falls
        /// back to <see cref="DefColors.For"/>. Appearance is the host's to decide, as <see cref="VisualRegistry"/>
        /// decides a model's.</summary>
        public static readonly Dictionary<string, string> RoofSwatches = new Dictionary<string, string>
        {
            // Weathered straw, not new gold (the thatch swatch read as painted gold in the editor, 2026-12-08):
            // the same grey-brown as the house kit's thatch, which lies over this roof and shows it at the verge.
            { "RoofConstructed", "wattle" },
        };

        /// <summary>The swatch of every earthen roof, and of the earth banked against a pit house's walls.</summary>
        public const string EarthenRoofSwatch = "moss";

        /// <summary>A roof is one large flat-lit plane facing the sun, where a model's faces turn away from it; at its
        /// swatch it read as a sheet of yellow at ViewSize 30 (2026-11-22 capture), so it is drawn this much darker.</summary>
        public const float RoofShade = 0.72f;

        public static Color RoofColour(string defName, bool earthen)
        {
            string swatch;
            Color c;
            if (!RoofSwatches.TryGetValue(defName, out swatch)) swatch = earthen ? EarthenRoofSwatch : null;
            if (swatch == null || !DefColors.TryPalette(swatch, out c)) c = DefColors.For(defName);
            return new Color(c.r * RoofShade, c.g * RoofShade, c.b * RoofShade, 1f);
        }

        /// <summary>The colour of a house roof in style <paramref name="style"/> (<see cref="RoofBlocks.Styles"/>): its
        /// swatch at its own shade, or <paramref name="fallback"/> when the palette lacks the swatch.</summary>
        public static Color RoofStyleColour(int style, Color fallback)
        {
            RoofBlocks.RoofStyle rs = RoofBlocks.Styles[style];
            if (rs.Swatch == null || !DefColors.TryPalette(rs.Swatch, out Color c)) return fallback;
            return new Color(Mathf.Clamp01(c.r * rs.Shade), Mathf.Clamp01(c.g * rs.Shade), Mathf.Clamp01(c.b * rs.Shade), 1f);
        }

        /// <summary>The dwelling plots, held for the next roof rebuild (a pit house's earth is banked on every side
        /// but its front). Plots come on every delta; the berm is rebuilt with the roof, which is laid after the plot
        /// and is what makes a berm appear at all.</summary>
        private void SetPlots(IReadOnlyList<DwellingView> dwellings)
        {
            _plots.Clear();
            for (int i = 0; i < dwellings.Count; i++) _plots.Add(PlotFor(dwellings[i]));
            _dwellingPlots = _plots.Count;
            AppendPublicPlots();
            SetHousePlots(dwellings);
            RestackIfTaller();
        }

        /// <summary>The public buildings' plots (<see cref="BuildingKitLayer.Plots"/>: roof style by age and family,
        /// floors), as the roof mesh and the stacked walls read them; the cell picker reads the same list.</summary>
        public static IReadOnlyList<RoofBlocks.Plot> PublicPlots { get; private set; } = System.Array.Empty<RoofBlocks.Plot>();

        private void AppendPublicPlots()
        {
            _plots.RemoveRange(_dwellingPlots, _plots.Count - _dwellingPlots);
            _plots.AddRange(_buildingKit.Plots);
            PublicPlots = _buildingKit.Plots;
            _publicPlotsVersion = _buildingKit.Version;
        }

        /// <summary>The building kit read the public buildings again and one changed: their roofs are laid again with
        /// the style and height of their plots, and the walls drawn again if a building's floors changed.</summary>
        private void ApplyPublicPlots()
        {
            AppendPublicPlots();
            if (_roofLayer != null)
            {
                if (ProbeRoofStyle.HasValue) RebuildRoofsNow();
                else BuildRoofMesh();
            }
            RestackIfTaller();
        }

        /// <summary>Draws every chunk again when the plots taller than one floor change, so their walls stack to the
        /// new height (<see cref="Storeys"/>). Buildings gain floors rarely: on a new plan, a renewal or a load.</summary>
        private void RestackIfTaller()
        {
            string k = Storeys.KeyOf(_plots);
            if (string.Equals(k, _tallKey, System.StringComparison.Ordinal)) return;
            _tallKey = k;
            foreach (KeyValuePair<int, MapViewChunk> kv in _chunkViews)
                if (!_pendingChunks.ContainsKey(kv.Key)) QueueChunk(_pendingChunks, _pendingOrder, kv.Value);
        }

        /// <summary>
        /// The houses' plots and ages, for <see cref="WallLooks"/>: a house's walls and door wear the age it was
        /// built for. Read on every delta, like the plots; when a house is planned, rebuilt or given its age the
        /// walls are drawn again (every chunk, as a change of era does: houses change rarely).
        /// </summary>
        private void SetHousePlots(IReadOnlyList<DwellingView> dwellings)
        {
            _housePlots.Clear();
            var key = new System.Text.StringBuilder();
            for (int i = 0; i < dwellings.Count; i++)
            {
                DwellingView d = dwellings[i];
                _housePlots.Add(new WallLooks.HousePlot(d.OccupiedMin.x, d.OccupiedMin.z, d.OccupiedSize.x, d.OccupiedSize.z,
                    d.EraDefName, d.BuiltTick));
                key.Append(d.DwellingId).Append(':').Append(d.EraDefName).Append(':').Append(d.OccupiedMin.x).Append(',')
                    .Append(d.OccupiedMin.z).Append(',').Append(d.OccupiedSize.x).Append(',').Append(d.OccupiedSize.z).Append(';');
            }
            string k = key.ToString();
            if (string.Equals(k, _housePlotsKey, System.StringComparison.Ordinal)) return;
            _housePlotsKey = k;
            foreach (KeyValuePair<int, MapViewChunk> kv in _chunkViews)
                if (!_pendingChunks.ContainsKey(kv.Key)) QueueChunk(_pendingChunks, _pendingOrder, kv.Value);
        }

        /// <summary>A dwelling as the roof mesh reads it: its plot, its facing, its roof style (a dense home's by its
        /// age, <see cref="BuildingRoofs.ForDwelling"/>) and its floors. Shared with
        /// <see cref="SimWorldHost.UI.CellPicker"/>, which must meet the roof as it is drawn.</summary>
        public static RoofBlocks.Plot PlotFor(DwellingView d) =>
            new RoofBlocks.Plot(d.OccupiedMin.x, d.OccupiedMin.z, d.OccupiedSize.x, d.OccupiedSize.z,
                frontNorth: d.Rotation == Rot4.South, style: ProbeRoofStyle ?? BuildingRoofs.ForDwelling(d.DefName, d.EraDefName),
                storeys: d.Storeys);

        /// <summary>A built roof in 3D, on top of its walls (<see cref="RoofBlocks"/>): what makes a house read as
        /// a house at the play zoom. Rebuilt only when the roof version moves, as the overlay is.</summary>
        private void RebuildRoofBlocks(RoofLayer layer)
        {
            var natural = new bool[layer.Palette.Count];
            var earthen = new bool[layer.Palette.Count];
            for (int i = 0; i < natural.Length; i++)
            {
                natural[i] = layer.Palette[i].IsNatural;
                earthen[i] = layer.Palette[i].IsEarthen;
            }
            _roofBlocks.Clear();
            _roofBlocks.AddRange(RoofBlocks.Find(layer.SizeX, layer.SizeZ, layer.Cells, natural));
            _roofNatural = natural;
            _roofEarthen = earthen;
            _roofCut = -1;
            BuildRoofMesh();

            // One material per roof def, then one per house style (RoofBlocks.SubmeshFor), so the house roofs of
            // every rung on screen cost at most one draw each.
            int submeshes = RoofBlocks.SubmeshCount(natural.Length);
            while (_roofBlockMats.Count < submeshes) _roofBlockMats.Add(null);
            Color constructed = RoofColour("RoofConstructed", false);
            for (int i = 0; i < submeshes; i++)
            {
                if (i < natural.Length && natural[i])
                {
                    // Rock overhead is never a block; a slot that held a style before the palette grew is let go.
                    if (_roofBlockMats[i] != null) { Destroy(_roofBlockMats[i]); _roofBlockMats[i] = null; }
                    continue;
                }
                if (_roofBlockMats[i] == null)
                {
                    _roofBlockMats[i] = new Material(RequireShader("Universal Render Pipeline/Lit")) { name = "SimWorld/Roof" };
                    if (_roofBlockMats[i].HasProperty("_Smoothness")) _roofBlockMats[i].SetFloat("_Smoothness", 0.05f);
                }
                _roofBlockMats[i].SetColor("_BaseColor", i < natural.Length
                    ? RoofColour(layer.Palette[i].DefName, earthen[i])
                    : RoofStyleColour(i - natural.Length + 1, constructed));
            }
        }

        private void BuildRoofMesh()
        {
            if (_roofMesh != null) { Destroy(_roofMesh); _roofMesh = null; }
            _roofShown.Clear();
            for (int i = 0; i < _roofBlocks.Count; i++)
            {
                if (i != _roofCut) _roofShown.Add(_roofBlocks[i]);
            }
            _roofMesh = RoofBlocks.BuildMesh(_roofShown, _roofLayer.SizeX, _roofNatural.Length, _roofEarthen, _plots);
            _houseKit.Rebuild(_roofShown, _roofEarthen, _plots);
        }

        private static void EnsureTexture(ref Texture2D tex, string name, int w, int h)
        {
            if (tex != null && tex.width == w && tex.height == h) return;
            if (tex != null) Destroy(tex);
            tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                name = name,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
            };
        }

        // ------------------------------------------------------------------ things

        /// <summary>A mass family for a defName: its id in <see cref="_massGrid"/> (0 when the defName has no
        /// mass art, which is nearly every defName) and the family's name, composed once. A fence
        /// (<see cref="FenceLinks"/>) takes an id too, so the grid knows its neighbours, but has no name: it
        /// joins its neighbours rather than filling in between them.</summary>
        private readonly struct MassFamily
        {
            public MassFamily(int id, string name)
            {
                Id = id;
                Name = name;
            }

            public int Id { get; }
            public string Name { get; }
        }

        /// <summary>Whether <paramref name="defName"/> has an <c>XMass</c> family in the registry. Asked of
        /// the registry once per defName; after that it is one dictionary read and no string is built.</summary>
        private MassFamily MassFor(string defName)
        {
            MassFamily mass;
            if (_massByDefName.TryGetValue(defName, out mass)) return mass;

            string family = defName + MassSuffix;
            if (VisualRegistry.Has(family)) mass = new MassFamily(_massByDefName.Count + 1, family);
            else if (FenceLinks.Links(defName) && VisualRegistry.Has(defName)) mass = new MassFamily(_massByDefName.Count + 1, null);
            else mass = default(MassFamily);
            _massByDefName[defName] = mass;
            return mass;
        }

        /// <summary>Sizes the mass grid for a map of this many cells, whose chunks run
        /// <paramref name="chunksX"/> to a row, and forgets what stood on the last one.</summary>
        private void SizeMassGrid(int sizeX, int sizeZ, int chunksX)
        {
            _sizeX = sizeX;
            _sizeZ = sizeZ;
            _chunksX = chunksX;
            _chunkViews.Clear();

            int cells = sizeX * sizeZ;
            if (_massGrid == null || _massGrid.Length != cells) _massGrid = new int[cells];
            else System.Array.Clear(_massGrid, 0, cells);
            if (_restGrid == null || _restGrid.Length != cells) _restGrid = new float[cells];
            else System.Array.Clear(_restGrid, 0, cells);
            if (_bedGrid == null || _bedGrid.Length != cells) _bedGrid = new BedUnder[cells];
            else System.Array.Clear(_bedGrid, 0, cells);
        }

        /// <summary>The bed a body lying on a cell lies in, if any: which way the bed faces, the middle of its
        /// footprint and its length head to foot. A sleeper takes the bed's direction from this, not its own:
        /// the simulation never turns a pawn to fit the bed it gets into, so the pawn's facing is just the way
        /// it last walked. Written per chunk beside <see cref="_restGrid"/>.</summary>
        private BedUnder[] _bedGrid;

        private struct BedUnder
        {
            public bool Has;
            public int Turns;
            public Vector2 Centre;
            public float Length;
        }

        /// <summary>True for a bed: every bed is in <see cref="MattressTopByBedFamily"/> under its own
        /// defName, whatever age's look it wears.</summary>
        public static bool IsBed(string defName) => defName != null && MattressTopByBedFamily.ContainsKey(defName);

        /// <summary>How far in from the bed's head edge the top of a sleeper's head lies: the pillow, not the
        /// headboard. Every bed model puts its pillow end at -Z and its head edge within 0.1 of the footprint's
        /// edge; 0.2 in puts the head on the pillow of each of them.</summary>
        public const float SleeperHeadInset = 0.2f;

        /// <summary>Which way a bed's head end lies from its middle, on the ground plane, for a bed turned
        /// <paramref name="quarterTurns"/> (its Rot4). The bed models put the head at -Z, and the simulation's
        /// sleeping slot (the bed's own Position, the back of its footprint) is the same end at every facing.</summary>
        public static Vector3 BedHeadDirection(int quarterTurns) => Quaternion.Euler(0f, 90f * quarterTurns, 0f) * Vector3.back;

        /// <summary>
        /// A sleeper lying in a bed the way a person does: along the bed, on their back, the head on the pillow
        /// at the bed's head end and the feet toward its foot, whatever way they walked in. Across the bed the
        /// body keeps its own cell (each slot of a wider bed has its own column); along it the body is placed
        /// from the head end. <paramref name="cellCentre"/>'s y is the mattress it lies on.
        /// </summary>
        public static Matrix4x4 SleeperMatrix(Vector3 cellCentre, int bedQuarterTurns, Vector2 bedCentre, float bedLength,
            float size, float back, Matrix4x4 model)
        {
            return LyingMatrix(SleeperMiddle(cellCentre, bedQuarterTurns, bedCentre, bedLength, size),
                SleeperYaw(bedQuarterTurns), size, back, model);
        }

        /// <summary>The yaw a sleeper lies at in a bed turned <paramref name="bedQuarterTurns"/>:
        /// <see cref="LyingMatrix"/> lays the head toward +Z of its yaw, so this turns +Z onto
        /// <see cref="BedHeadDirection"/>.</summary>
        public static float SleeperYaw(int bedQuarterTurns) => 90f * bedQuarterTurns + 180f;

        /// <summary>The middle of a sleeper's body, from head to feet, as <see cref="SleeperMatrix"/> lays it.</summary>
        public static Vector3 SleeperMiddle(Vector3 cellCentre, int bedQuarterTurns, Vector2 bedCentre, float bedLength, float size)
        {
            Vector3 head = BedHeadDirection(bedQuarterTurns);
            var centre = new Vector3(bedCentre.x, cellCentre.y, bedCentre.y);
            Vector3 offset = cellCentre - centre;
            offset.y = 0f;
            Vector3 across = offset - head * Vector3.Dot(offset, head);
            return centre + across + head * (0.5f * bedLength - SleeperHeadInset - 0.5f * size);
        }

        /// <summary>The bed under cell (<paramref name="x"/>, <paramref name="z"/>), as a sleeper lies in it;
        /// false off the map or where no finished bed stands.</summary>
        public bool TryBedUnder(int x, int z, out int quarterTurns, out Vector2 centre, out float length)
        {
            quarterTurns = 0;
            centre = Vector2.zero;
            length = 0f;
            if (_bedGrid == null || x < 0 || z < 0 || x >= _sizeX || z >= _sizeZ) return false;
            BedUnder bed = _bedGrid[z * _sizeX + x];
            if (!bed.Has) return false;
            quarterTurns = bed.Turns;
            centre = bed.Centre;
            length = bed.Length;
            return true;
        }

        /// <summary>How high above the ground a body lying on each cell rests: the bed (or other low
        /// furniture) it lies on, else 0. Without it a body in a bed lay on the floor inside the bed's model and
        /// was not seen at all. Written per chunk in <see cref="EmitChunk"/>.</summary>
        private float[] _restGrid;

        /// <summary>A lying body on low furniture rests this share of the way up its model: the mattress, not
        /// the posts or the headboard that stand above it.</summary>
        public const float RestShareOfTop = 0.6f;

        /// <summary>Furniture whose model stands taller than this is not lain on (walls, doors, trees).</summary>
        public const float RestMaxTop = 0.8f;

        /// <summary>What a body lying on a piece of furniture of model height <paramref name="top"/> rests on;
        /// 0 for anything too tall to be lain on.</summary>
        public static float RestHeightFor(float top) => top > 0f && top <= RestMaxTop ? top * RestShareOfTop : 0f;

        /// <summary>Where a sleeper lies on each bed model: the top of its mattress, measured under the middle of
        /// the bed. A share of the model's top missed every bed with a canopy, posts or a tall headboard
        /// (Medieval, Industrial, Information, Exotic): they stand above <see cref="RestMaxTop"/>, so their
        /// sleepers lay on the floor inside the bed. Read from the art, not the meshes: the models are not
        /// readable at run time. A test measures every bed model against this table.</summary>
        public static readonly IReadOnlyDictionary<string, float> MattressTopByBedFamily = new Dictionary<string, float>
        {
            { "Bed_SticksAndStones", 0.12f },
            { "Bed_Agrarian", 0.33f },
            { "Bed_Bronze", 0.34f },
            { "Bed", 0.387f },
            { "Bed_Medieval", 0.45f },
            { "Bed_Industrial", 0.41f },
            { "Bed_Information", 0.46f },
            { "Bed_Exotic", 0.593f },
        };

        /// <summary>The rest height on cell (<paramref name="x"/>, <paramref name="z"/>); 0 off the map.</summary>
        public float RestAt(int x, int z)
        {
            if (_restGrid == null || x < 0 || z < 0 || x >= _sizeX || z >= _sizeZ) return 0f;
            return _restGrid[z * _sizeX + x];
        }

        private void WriteRestGrid(MapViewChunk chunk)
        {
            if (_restGrid == null) return;
            for (int z = chunk.MinZ; z < chunk.MinZ + chunk.Height && z < _sizeZ; z++)
                for (int x = chunk.MinX; x < chunk.MinX + chunk.Width && x < _sizeX; x++)
                {
                    _restGrid[z * _sizeX + x] = 0f;
                    if (_bedGrid != null) _bedGrid[z * _sizeX + x] = default(BedUnder);
                }

            IReadOnlyList<ThingView> things = chunk.Things;
            for (int i = 0; i < things.Count; i++)
            {
                ThingView t = things[i];
                if (t.Category != ThingCategory.Building) continue;
                if (_bedGrid != null && IsBed(t.DefName) && t.BuildProgress >= 1f) MarkBed(t);
                string key = BatchKeyFor(EraFamily(t.DefName), t.ThingId);
                if (!_prefabByBatchKey.ContainsKey(key)) continue;
                float mattress;
                float rest = MattressTopByBedFamily.TryGetValue(EraFamily(t.DefName), out mattress) ? mattress : RestHeightFor(ModelTopFor(key));
                if (rest <= 0f) continue;
                int sx = Mathf.Max(1, t.OccupiedSize.x), sz = Mathf.Max(1, t.OccupiedSize.z);
                for (int z = t.OccupiedMin.z; z < t.OccupiedMin.z + sz; z++)
                    for (int x = t.OccupiedMin.x; x < t.OccupiedMin.x + sx; x++)
                        if (x >= 0 && z >= 0 && x < _sizeX && z < _sizeZ && rest > _restGrid[z * _sizeX + x]) _restGrid[z * _sizeX + x] = rest;
            }
        }

        /// <summary>Marks every cell of bed <paramref name="t"/>'s footprint with the bed a body there lies in.</summary>
        private void MarkBed(ThingView t)
        {
            int sx = Mathf.Max(1, t.OccupiedSize.x), sz = Mathf.Max(1, t.OccupiedSize.z);
            int turns = ((t.Rotation.AsInt % 4) + 4) % 4;
            var bed = new BedUnder
            {
                Has = true,
                Turns = turns,
                Centre = new Vector2(t.OccupiedMin.x + sx * 0.5f, t.OccupiedMin.z + sz * 0.5f),
                // OccupiedSize is already turned to the map, so the bed's length lies along z when it faces
                // north or south and along x when it faces east or west.
                Length = turns % 2 == 0 ? sz : sx,
            };
            for (int z = t.OccupiedMin.z; z < t.OccupiedMin.z + sz; z++)
                for (int x = t.OccupiedMin.x; x < t.OccupiedMin.x + sx; x++)
                    if (x >= 0 && z >= 0 && x < _sizeX && z < _sizeZ) _bedGrid[z * _sizeX + x] = bed;
        }

        private readonly Dictionary<string, float> _modelTopByBatchKey = new Dictionary<string, float>();

        /// <summary>How tall a model stands, in cells: the top of its mesh's box through its child transform.</summary>
        private float ModelTopFor(string batchKey)
        {
            float top;
            if (_modelTopByBatchKey.TryGetValue(batchKey, out top)) return top;
            Mesh mesh = MeshFor(batchKey);
            top = 0f;
            if (mesh != null)
            {
                Bounds box = mesh.bounds;
                Matrix4x4 model = ModelMatrixFor(batchKey);
                for (int corner = 0; corner < 8; corner++)
                {
                    Vector3 p = model.MultiplyPoint3x4(new Vector3(
                        (corner & 1) != 0 ? box.max.x : box.min.x,
                        (corner & 2) != 0 ? box.max.y : box.min.y,
                        (corner & 4) != 0 ? box.max.z : box.min.z));
                    if (p.y > top) top = p.y;
                }
            }
            _modelTopByBatchKey[batchKey] = top;
            return top;
        }

        /// <summary>
        /// The art family a single-cell thing on (<paramref name="x"/>, <paramref name="z"/>) draws:
        /// <c>XMass</c> when its defName <c>X</c> has that family and the four orthogonal neighbour cells
        /// each hold an <c>X</c> too, otherwise <c>X</c> itself. A cell on the map's edge has a side with no
        /// neighbour at all, so it is never surrounded and keeps its boulder: the field's rim is always
        /// ordinary art, which is what gives it a silhouette. Four reads of <see cref="_massGrid"/>; the
        /// variant is still chosen from the thing id by <see cref="BatchKeyFor"/>.
        /// </summary>
        private string FamilyFor(string defName, int x, int z, out bool isMass)
        {
            isMass = false;
            MassFamily mass = MassFor(defName);
            if (mass.Id == 0 || mass.Name == null) return defName;
            if (x <= 0 || z <= 0 || x >= _sizeX - 1 || z >= _sizeZ - 1) return defName;

            int i = z * _sizeX + x;
            isMass = _massGrid[i - 1] == mass.Id && _massGrid[i + 1] == mass.Id
                && _massGrid[i - _sizeX] == mass.Id && _massGrid[i + _sizeX] == mass.Id;
            return isMass ? mass.Name : defName;
        }

        /// <summary>Wild undergrowth's look for the ground under (<paramref name="x"/>, <paramref name="z"/>):
        /// scrub on sand, heath on gravel, ferns on rich soil, reeds on marsh (<see cref="GroundLooks"/>).</summary>
        private string GroundFamilyAt(string family, int x, int z)
        {
            if (_groundKind == null || x < 0 || z < 0 || x >= _sizeX || z >= _sizeZ) return family;
            int i = z * _sizeX + x;
            return i < _groundKind.Length ? GroundLooks.FamilyFor(family, _groundKind[i], VisualRegistry.Has) : family;
        }

        /// <summary>
        /// The batch key a fence on (<paramref name="x"/>, <paramref name="z"/>) draws, and its turn: the piece
        /// of its look that reaches exactly the neighbouring cells holding fence too, read from
        /// <see cref="_massGrid"/> like a rock field's (<see cref="FenceLinks"/>). The look is its material's
        /// first (<see cref="FenceLinks.MaterialFamily"/>), then that material's for the town's age; a wood
        /// fence keeps <paramref name="family"/>, the fence's own already aged. A cell on the map's edge simply
        /// has no neighbour on that side. A look without all four pieces keeps <paramref name="key"/> and the
        /// thing's own turn. The same serves every line that joins (<see cref="FenceLinks.Links"/>): a channel
        /// also counts open water beside it as joined, so its mouth opens onto the river, and a look with a fifth
        /// piece draws that crossing where all four sides join.
        /// </summary>
        private string FenceKeyFor(string defName, string stuffDefName, string family, int x, int z, string key, ref int quarterTurns)
        {
            string material = FenceLinks.MaterialFamily(defName, stuffDefName, VisualRegistry.Has);
            if (material != defName) family = EraFamily(material);
            int id = MassFor(defName).Id;
            if (id == 0 || VisualRegistry.VariantCount(family) < 4) return key;

            int i = z * _sizeX + x;
            int neighbours = 0;
            if (x + 1 < _sizeX && _massGrid[i + 1] == id) neighbours |= FenceLinks.East;
            if (z > 0 && _massGrid[i - _sizeX] == id) neighbours |= FenceLinks.South;
            if (x > 0 && _massGrid[i - 1] == id) neighbours |= FenceLinks.West;
            if (z + 1 < _sizeZ && _massGrid[i + _sizeX] == id) neighbours |= FenceLinks.North;
            if (FenceLinks.JoinsWater(defName) && _openWater != null && _openWater.Length == _sizeX * _sizeZ)
            {
                if (x + 1 < _sizeX && _openWater[i + 1]) neighbours |= FenceLinks.East;
                if (z > 0 && _openWater[i - _sizeX]) neighbours |= FenceLinks.South;
                if (x > 0 && _openWater[i - 1]) neighbours |= FenceLinks.West;
                if (z + 1 < _sizeZ && _openWater[i + _sizeX]) neighbours |= FenceLinks.North;
            }

            FenceLinks.PieceFor(neighbours, VisualRegistry.VariantCount(family) > FenceLinks.Cross, out int piece, out quarterTurns);
            GameObject prefab = VisualRegistry.Variant(family, piece);
            return prefab == null ? key : BatchKeyForPrefab(prefab);
        }

        /// <summary>
        /// How many quarter turns about Y a mass slab is given, 0 to 3, from its thing id. Every rock on a
        /// map faces north and the four slab variants share one rim, so unturned they repeat as a lattice;
        /// the rim maps onto itself under a quarter turn, so a turned slab still meets its neighbours.
        ///
        /// <para/>A pure function of the id, like the variant: no roll, the same slab the same way round in
        /// every session and on every machine. It is a different mix from the one
        /// <see cref="VisualRegistry.Resolve"/> picks the variant with (murmur3's finaliser, not Knuth's
        /// multiplicative hash), because bits of one multiplicative hash move together across consecutive
        /// ids and would tie the turn to the variant; with two mixes all sixteen variant and turn pairings
        /// occur. Never a mirror: a negative scale would flip the winding.
        /// </summary>
        public static int MassTurn(int thingId)
        {
            return (int)(MixId(thingId) & 3u);
        }

        /// <summary>Murmur3's finaliser over a thing id: every output bit depends on every input bit, so
        /// separate bit fields of the result can be used as independent choices.</summary>
        private static uint MixId(int thingId)
        {
            unchecked
            {
                uint h = (uint)thingId;
                h ^= h >> 16;
                h *= 0x85EBCA6Bu;
                h ^= h >> 13;
                h *= 0xC2B2AE35u;
                h ^= h >> 16;
                return h;
            }
        }

        /// <summary>
        /// Where a piece of filth on cell (x, z) is drawn: the smudge mesh flat on the ground at the cell's
        /// centre, <see cref="FilthHeight"/> up, turned, sized (0.60 to 0.85 of a cell across) and squashed
        /// along one axis by its thing id, so a dirty yard is a scatter of unlike marks and not a tiling. A
        /// pure function of the id, no roll: the same mark in every frame, session and machine. Always well
        /// inside its cell, which is what keeps it from reading as a floor.
        /// </summary>
        public static Matrix4x4 FilthMatrix(int x, int z, int thingId)
        {
            uint h = MixId(thingId);
            float yaw = (h & 0xFFu) / 256f * 360f;
            float across = 0.60f + ((h >> 8) & 0xFFu) / 255f * 0.25f;
            float squash = 0.65f + ((h >> 16) & 0xFFu) / 255f * 0.35f;
            return Matrix4x4.TRS(
                new Vector3(x + 0.5f, FilthHeight, z + 0.5f),
                Quaternion.Euler(0f, yaw, 0f),
                new Vector3(across, 1f, across * squash));
        }

        /// <summary>
        /// Rewrites <paramref name="chunk"/>'s cells of <see cref="_massGrid"/> from its things and returns
        /// the sides (<see cref="West"/>, <see cref="East"/>, <see cref="South"/>, <see cref="North"/>) on
        /// which a border cell changed. Only single-cell things with a mass family are written; everything
        /// else leaves its cell 0.
        /// </summary>
        private int WriteMassGrid(MapViewChunk chunk)
        {
            int w = chunk.Width, h = chunk.Height;
            if (_massScratch == null || _massScratch.Length < w * h) _massScratch = new int[w * h];
            System.Array.Clear(_massScratch, 0, w * h);

            IReadOnlyList<ThingView> things = chunk.Things;
            for (int i = 0; i < things.Count; i++)
            {
                ThingView t = things[i];
                if (t.OccupiedSize.x > 1 || t.OccupiedSize.z > 1) continue;
                int id = MassFor(t.DefName).Id;
                if (id != 0) _massScratch[(t.Position.z - chunk.MinZ) * w + (t.Position.x - chunk.MinX)] = id;
            }

            int sides = 0;
            for (int lz = 0; lz < h; lz++)
            {
                int row = (chunk.MinZ + lz) * _sizeX + chunk.MinX;
                for (int lx = 0; lx < w; lx++)
                {
                    int id = _massScratch[lz * w + lx];
                    if (_massGrid[row + lx] == id) continue;
                    _massGrid[row + lx] = id;

                    if (lx == 0) sides |= West;
                    if (lx == w - 1) sides |= East;
                    if (lz == 0) sides |= South;
                    if (lz == h - 1) sides |= North;
                }
            }
            return sides;
        }

        /// <summary>
        /// Takes a chunk's new view: the mass grid first, then this chunk's geometry, then the geometry of
        /// any neighbour whose facing border changed. That last step is what keeps a field honest across a
        /// chunk border: a rock mined on this side takes a neighbour away from the cell beside it on the
        /// other, which must go back from slab to boulder although its own chunk's version never moved.
        /// A neighbour not yet seen (the first build runs in index order) is skipped; its own turn comes.
        /// </summary>
        private void RebuildChunk(MapViewChunk chunk)
        {
            _chunkViews[chunk.Index] = chunk;
            ChunkViewChanged?.Invoke(chunk);
            int sides = WriteMassGrid(chunk);
            EmitChunk(chunk);
            if (sides == 0) return;

            if ((sides & West) != 0 && chunk.MinX > 0) ReemitChunk(chunk.Index - 1);
            if ((sides & East) != 0 && chunk.MinX + chunk.Width < _sizeX) ReemitChunk(chunk.Index + 1);
            if ((sides & South) != 0 && chunk.MinZ > 0) ReemitChunk(chunk.Index - _chunksX);
            if ((sides & North) != 0 && chunk.MinZ + chunk.Height < _sizeZ) ReemitChunk(chunk.Index + _chunksX);
        }

        private void ReemitChunk(int index)
        {
            MapViewChunk neighbour;
            if (_chunkViews.TryGetValue(index, out neighbour)) EmitChunk(neighbour);
        }

        private void EmitChunk(MapViewChunk chunk)
        {
            WriteRestGrid(chunk);
            // Replace this chunk's contribution wholesale. A multi-cell thing is emitted once, in the chunk
            // that owns its Position, even where OccupiedSize spills into the neighbour — so rebuilding the
            // neighbour alone can never clear geometry this chunk placed.
            Dictionary<string, List<Matrix4x4>> batches;
            if (!_chunkBatches.TryGetValue(chunk.Index, out batches))
            {
                batches = new Dictionary<string, List<Matrix4x4>>();
                _chunkBatches[chunk.Index] = batches;
            }
            else
            {
                foreach (KeyValuePair<string, List<Matrix4x4>> kv in batches) kv.Value.Clear();
            }
            Dictionary<string, List<Vector4>> stuffTints;
            if (!_chunkStuffTints.TryGetValue(chunk.Index, out stuffTints))
            {
                stuffTints = new Dictionary<string, List<Vector4>>();
                _chunkStuffTints[chunk.Index] = stuffTints;
            }
            else
            {
                foreach (KeyValuePair<string, List<Vector4>> kv in stuffTints) kv.Value.Clear();
            }
            List<Vector3> fires;
            if (!_chunkFires.TryGetValue(chunk.Index, out fires))
            {
                fires = new List<Vector3>();
                _chunkFires[chunk.Index] = fires;
            }
            else
            {
                fires.Clear();
            }

            Bounds cull = ChunkBounds(chunk.MinX, chunk.MinZ, chunk.Width, chunk.Height);

            IReadOnlyList<ThingView> things = chunk.Things;
            List<(ThingView, int, int)> tallDoors = null;              // doors of tall buildings: thing, turns, floors
            Dictionary<int, (string, Vector4)> tallWalls = null;       // cell -> batch key and tint of a tall wall
            for (int i = 0; i < things.Count; i++)
            {
                ThingView t = things[i];
                // A fire is the one ethereal thing drawn: flames on its cell (DrawFires), never a cube.
                if (t.DefName == FireDefName)
                {
                    fires.Add(new Vector3(t.Position.x + 0.5f, 0f, t.Position.z + 0.5f));
                    continue;
                }
                if (t.Category == ThingCategory.Mote || t.Category == ThingCategory.Ethereal) continue;

                // Filth is a mark on the ground, never a thing standing on it: by the seam's own category,
                // not by name, so a kind of filth content adds later is a smudge too.
                if (t.Category == ThingCategory.Filth)
                {
                    string filthKey = FilthKeyFor(t.DefName);
                    List<Matrix4x4> smudges;
                    if (!batches.TryGetValue(filthKey, out smudges))
                    {
                        smudges = new List<Matrix4x4>();
                        batches[filthKey] = smudges;
                    }
                    smudges.Add(FilthMatrix(t.Position.x, t.Position.z, t.ThingId));
                    continue;
                }

                // A corpse is its race's body lying down, as a downed pawn is drawn, not a cube.
                string race = CorpseRace(t.DefName);
                if (race != null)
                {
                    string raceKey = ModelKeyFor(race, t.ThingId);
                    // On the bed it lies in, if any, not on the floor inside the bed.
                    var cell = new Vector3(t.Position.x + 0.5f, RestAt(t.Position.x, t.Position.z), t.Position.z + 0.5f);
                    float size = _raceBodySize.TryGetValue(race, out float known) ? known : 1f;
                    string corpseKey = raceKey ?? BatchKeyFor(t.DefName, t.ThingId);
                    List<Matrix4x4> bodies;
                    if (!batches.TryGetValue(corpseKey, out bodies))
                    {
                        bodies = new List<Matrix4x4>();
                        batches[corpseKey] = bodies;
                    }
                    if (raceKey != null)
                    {
                        bodies.Add(LyingMatrix(cell, CorpseYaw(t.ThingId), size, ModelBackFor(raceKey), ModelMatrixFor(raceKey)));
                    }
                    else
                    {
                        // No art for the race: a low, long box lying on its cell, never a standing cube.
                        cell.y += 0.12f * size;
                        bodies.Add(Matrix4x4.TRS(cell, Quaternion.Euler(0f, CorpseYaw(t.ThingId), 0f), new Vector3(0.4f * size, 0.24f * size, 0.9f * size)));
                    }
                    continue;
                }

                float sx = Mathf.Max(1, t.OccupiedSize.x);
                float sz = Mathf.Max(1, t.OccupiedSize.z);

                // A slab fills one cell, so only a single-cell thing can be the interior of a mass. A slab is
                // also turned by its id (MassTurn); a boulder and everything else keeps the thing's own facing.
                bool isMass = false;
                string family = sx > 1f || sz > 1f ? t.DefName : FamilyFor(t.DefName, t.Position.x, t.Position.z, out isMass);
                int quarterTurns = isMass ? t.Rotation.AsInt + MassTurn(t.ThingId) : t.Rotation.AsInt;
                // A wall of stone blocks wears the stone wall's own model, before any age's look.
                string stuffArt = StuffModelFor(family, t.StuffDefName);
                if (stuffArt != null && VisualRegistry.Resolve(stuffArt, t.ThingId) != null) family = stuffArt;
                else stuffArt = null;
                if (stuffArt == null && WallLooks.Handles(family))
                {
                    // A wall or door wears the age of the house it belongs to, or the town's on its own (WallLooks).
                    string houseEra = WallLooks.HouseEraAt(_housePlots, t.Position.x, t.Position.z, out bool inHouse);
                    family = WallLooks.FamilyFor(family, t.StuffDefName, houseEra, inHouse, _drawnEra);
                }
                else family = EraFamily(family);   // a bed, grave or bench wears its look for the town's era
                if (GroundLooks.Handles(t.DefName)) family = GroundFamilyAt(family, t.Position.x, t.Position.z);
                // A young crop is green shoots, then a leafy plant, before it shows its harvest (CropStages).
                if (t.Category == ThingCategory.Plant) family = CropStages.FamilyFor(family, GrowthStage(t.PlantGrowth), VisualRegistry.Has);
                string key = BatchKeyFor(family, t.ThingId);
                if (FenceLinks.Links(t.DefName)) key = FenceKeyFor(t.DefName, t.StuffDefName, family, t.Position.x, t.Position.z, key, ref quarterTurns);
                if (t.Category == ThingCategory.Plant) _plantKeys.Add(key);
                else if (t.Category == ThingCategory.Building && t.DefName.StartsWith("Wall", System.StringComparison.Ordinal)) _wallKeys.Add(key);
                List<Matrix4x4> list;
                if (!batches.TryGetValue(key, out list))
                {
                    list = new List<Matrix4x4>();
                    batches[key] = list;
                }
                // The tint goes in before the matrix, at the matrix's index; a key that has carried a tint
                // keeps one per matrix (zero for none) so the two lists stay parallel.
                // A wall or door in its own model takes the stuff's colour; an age's look is already its material.
                Vector4 stuffTint = IsStuffBuilt(family) ? StuffTintFor(t.StuffDefName) : Vector4.zero;
                List<Vector4> tints;
                if (stuffTint.w > 0f && !stuffTints.TryGetValue(key, out tints))
                {
                    tints = new List<Vector4>();
                    stuffTints[key] = tints;
                }
                if (stuffTints.TryGetValue(key, out tints))
                {
                    while (tints.Count < list.Count) tints.Add(Vector4.zero);
                    tints.Add(stuffTint);
                }

                // A thing is emitted by the chunk holding its Position, so a footprint that spills into the
                // neighbour must widen this chunk's box, or culling the owner would clip the spill.
                cull.Encapsulate(new Vector3(t.OccupiedMin.x - ChunkCullPad, 0f, t.OccupiedMin.z - ChunkCullPad));
                cull.Encapsulate(new Vector3(t.OccupiedMin.x + sx + ChunkCullPad, 0f, t.OccupiedMin.z + sz + ChunkCullPad));

                float rise = t.DefName.StartsWith(FramePrefix, System.StringComparison.Ordinal)
                    ? FrameHeightScale(t.BuildProgress)
                    : 1f;

                // A wall of a building taller than one floor stands again on every floor above (Storeys); a door
                // stays one floor high and the wall goes on above it, once the chunk's walls are known.
                int floors = _tallKey.Length > 0 && t.Category == ThingCategory.Building
                    && (Storeys.IsWall(t.DefName) || Storeys.IsDoor(t.DefName))
                    ? Storeys.At(_plots, t.Position.x, t.Position.z) : 1;
                if (floors > 1 && Storeys.IsDoor(t.DefName))
                {
                    if (tallDoors == null) tallDoors = new List<(ThingView, int, int)>();
                    tallDoors.Add((t, quarterTurns, floors));
                }

                if (_prefabByBatchKey.ContainsKey(key))
                {
                    // A model is authored at one unit per cell, base on the ground, centred on its unrotated
                    // footprint and facing north. The core turns the footprint about the thing's own cell
                    // (GenAdj.OccupiedRect), so the footprint's centre plus its Rot4 lands the model exactly;
                    // nothing is stretched to fit. Plants still grow: the same ramp the cube used, uniform.
                    // A frame rises about its base (y=0) as it is built; see FrameHeightScale.
                    float grow = t.Category == ThingCategory.Plant ? 0.25f + 0.75f * Mathf.Clamp01(t.PlantGrowth) : 1f;
                    var centre = new Vector3(t.OccupiedMin.x + sx * 0.5f, 0f, t.OccupiedMin.z + sz * 0.5f);
                    list.Add(Matrix4x4.TRS(centre, Quaternion.Euler(0f, 90f * quarterTurns, 0f), new Vector3(grow, grow * rise, grow))
                        * ModelMatrixFor(key));
                    if (floors > 1 && Storeys.IsWall(t.DefName))
                    {
                        AddFloors(batches, stuffTints, key, list[list.Count - 1], WallTopFor(key), stuffTint, floors, ref cull);
                        if (tallWalls == null) tallWalls = new Dictionary<int, (string, Vector4)>();
                        tallWalls[t.Position.z * _sizeX + t.Position.x] = (key, stuffTint);
                    }
                    continue;
                }

                // No art: the cube. A building, a blueprint or a frame fills its footprint, because how much
                // ground it takes is information. A loose item does not: it is an object lying on its cell.
                float height = HeightFor(t) * rise;
                bool loose = t.Category == ThingCategory.Item;
                var pos = new Vector3(t.OccupiedMin.x + sx * 0.5f, height * 0.5f, t.OccupiedMin.z + sz * 0.5f);
                list.Add(Matrix4x4.TRS(pos, Quaternion.identity,
                    new Vector3(loose ? ItemFallbackSize : sx, height, loose ? ItemFallbackSize : sz)));
                if (floors > 1 && Storeys.IsWall(t.DefName) && height > 0f)
                {
                    AddFloors(batches, stuffTints, key, list[list.Count - 1], height, stuffTint, floors, ref cull);
                    if (tallWalls == null) tallWalls = new Dictionary<int, (string, Vector4)>();
                    tallWalls[t.Position.z * _sizeX + t.Position.x] = (key, stuffTint);
                }
            }

            if (tallDoors != null) AddWallOverDoors(batches, stuffTints, tallDoors, tallWalls, ref cull);

            _chunkBounds[chunk.Index] = cull;
            _chunkSignatures[chunk.Index] = InPlaceSignature(things);
            _occDirty = true;
        }

        /// <summary>
        /// How tall a <c>Frame_&lt;X&gt;</c> stands, as a fraction of its model, from
        /// <see cref="ThingView.BuildProgress"/>: <c>lerp(0.25, 1, progress)</c>, so a frame visibly rises as
        /// it is built and never vanishes at 0.
        ///
        /// <para/>How this maps onto REQ-001 section 3's four-stage convention: <c>Blueprint_&lt;X&gt;</c>
        /// (progress 0, its own ghost-outline art) and <c>&lt;X&gt;</c> (complete) are already separate
        /// defNames and need nothing here. Stages 0-2 (0-25%, 25-60%, 60-100%) are all <c>Frame_&lt;X&gt;</c>
        /// and share the bare-frame model until per-stage art exists; this continuous rise stands in for
        /// them rather than inventing stage meshes. Deltas carry progress every 5%, so the rise moves in 5%
        /// steps.
        /// </summary>
        public static float FrameHeightScale(float progress) => Mathf.Lerp(0.25f, 1f, Mathf.Clamp01(progress));

        /// <summary>
        /// The box a chunk is frustum-tested with: its cell rect padded by <see cref="ChunkCullPad"/>, from
        /// the ground to <see cref="ChunkCullHeight"/>. Public and static so a test can cull without a scene.
        /// </summary>
        public static Bounds ChunkBounds(int minX, int minZ, int width, int height)
        {
            var b = new Bounds();
            b.SetMinMax(
                new Vector3(minX - ChunkCullPad, 0f, minZ - ChunkCullPad),
                new Vector3(minX + width + ChunkCullPad, ChunkCullHeight, minZ + height + ChunkCullPad));
            return b;
        }

        // ------------------------------------------------------------------ tall buildings (Storeys)

        private readonly Dictionary<string, float> _wallTopByKey = new Dictionary<string, float>();

        /// <summary>How high the model of batch <paramref name="key"/> stands, drawn at its ground matrix: its visual
        /// mesh's top (the exporter's child transform included), read once per key; 1 with no model.</summary>
        private float WallTopFor(string key)
        {
            if (_wallTopByKey.TryGetValue(key, out float top)) return top;
            top = 1f;
            MeshRenderer r = VisualRendererFor(key);
            MeshFilter f = r != null ? r.GetComponent<MeshFilter>() : null;
            if (f != null && f.sharedMesh != null)
            {
                Bounds local = f.sharedMesh.bounds;
                Matrix4x4 m = ModelMatrixFor(key);
                top = float.MinValue;
                for (int i = 0; i < 8; i++)
                {
                    var corner = new Vector3((i & 1) == 0 ? local.min.x : local.max.x, (i & 2) == 0 ? local.min.y : local.max.y,
                        (i & 4) == 0 ? local.min.z : local.max.z);
                    top = Mathf.Max(top, m.MultiplyPoint3x4(corner).y);
                }
            }
            _wallTopByKey[key] = top;
            return top;
        }

        /// <summary>The floors above the ground of a wall drawn at <paramref name="ground"/> in batch
        /// <paramref name="key"/>, with its tint kept parallel, and the chunk's cull box raised to their top.</summary>
        private static void AddFloors(Dictionary<string, List<Matrix4x4>> batches, Dictionary<string, List<Vector4>> stuffTints,
            string key, Matrix4x4 ground, float modelTop, Vector4 tint, int floors, ref Bounds cull)
        {
            if (!batches.TryGetValue(key, out List<Matrix4x4> list)) batches[key] = list = new List<Matrix4x4>();
            if (!stuffTints.TryGetValue(key, out List<Vector4> tints) && tint.w > 0f) stuffTints[key] = tints = new List<Vector4>();
            int from = list.Count;
            Storeys.AddFloors(ground, modelTop, floors, list);
            if (tints != null)
            {
                while (tints.Count < from) tints.Add(Vector4.zero);
                while (tints.Count < list.Count) tints.Add(tint);
            }
            Vector4 at = ground.GetColumn(3);
            cull.Encapsulate(new Vector3(at.x, Storeys.WallTop(modelTop, floors), at.z));
        }

        /// <summary>
        /// The wall above each door of a tall building: the floors above the ground of the wall beside it (the first
        /// of its four neighbours this chunk drew as a tall wall), so it wears that wall's model, stuff and age; with no
        /// wall beside it in the chunk, the wall the door's own stuff would make. Its ground floor is the door.
        /// </summary>
        private void AddWallOverDoors(Dictionary<string, List<Matrix4x4>> batches, Dictionary<string, List<Vector4>> stuffTints,
            List<(ThingView, int, int)> doors, Dictionary<int, (string, Vector4)> walls, ref Bounds cull)
        {
            foreach ((ThingView t, int turns, int floors) in doors)
            {
                int x = t.Position.x, z = t.Position.z;
                string key = null;
                Vector4 tint = Vector4.zero;
                if (walls != null)
                {
                    int[] around = { z * _sizeX + x - 1, z * _sizeX + x + 1, (z - 1) * _sizeX + x, (z + 1) * _sizeX + x };
                    foreach (int c in around)
                    {
                        if (c < 0 || !walls.TryGetValue(c, out (string k, Vector4 v) w)) continue;
                        key = w.k;
                        tint = w.v;
                        break;
                    }
                }
                if (key == null)
                {
                    string family = StuffModelFor("Wall", t.StuffDefName);
                    if (family == null || VisualRegistry.Resolve(family, t.ThingId) == null)
                    {
                        string houseEra = WallLooks.HouseEraAt(_housePlots, x, z, out bool inHouse);
                        family = WallLooks.FamilyFor("Wall", t.StuffDefName, houseEra, inHouse, _drawnEra);
                    }
                    key = BatchKeyFor(family, t.ThingId);
                    tint = IsStuffBuilt(family) ? StuffTintFor(t.StuffDefName) : Vector4.zero;
                }
                _wallKeys.Add(key); // cut away with the walls
                var centre = new Vector3(x + 0.5f, 0f, z + 0.5f);
                bool model = _prefabByBatchKey.ContainsKey(key);
                Matrix4x4 ground = model
                    ? Matrix4x4.TRS(centre, Quaternion.Euler(0f, 90f * turns, 0f), Vector3.one) * ModelMatrixFor(key)
                    : Matrix4x4.TRS(centre + Vector3.up * 0.5f, Quaternion.identity, Vector3.one);
                AddFloors(batches, stuffTints, key, ground, model ? WallTopFor(key) : 1f, tint, floors, ref cull);
            }
        }

        /// <summary>
        /// How tall a thing's box stands. Plant growth is read here and will not refresh from a delta: stack
        /// count, hit points and growth are in-place field writes with no grid call to hook, so they dirty
        /// no chunk. That is the seam's documented trap 1; <see cref="RepullInPlaceChanges"/> re-pulls
        /// growth stages and stack counts on its own schedule instead.
        /// </summary>
        private static float HeightFor(ThingView t)
        {
            switch (t.Category)
            {
                case ThingCategory.Building:
                    return t.Altitude == AltitudeLayer.Floor || t.Altitude == AltitudeLayer.FloorEmplacement
                        ? 0.08f
                        : 1f;
                case ThingCategory.Plant:
                    return 0.25f + 0.75f * Mathf.Clamp01(t.PlantGrowth);
                case ThingCategory.Item:
                    return 0.3f;
                case ThingCategory.Filth:
                    return 0.03f;
                case ThingCategory.Blueprint:
                    return 0.12f;
                default:
                    return 0.35f;
            }
        }

        /// <summary>
        /// Merges the chunks the camera can see into one list per batch key, every frame. Merging rather than
        /// drawing each chunk's lists on their own keeps the draw-call count at or below the unculled one —
        /// per chunk it would be up to 49 times the keys at ViewSize 60 — and the copy is the same size as the
        /// one <see cref="DrawBatches"/> already makes into <see cref="Scratch"/>. Lists are cleared, never
        /// replaced, so after the first frame this allocates nothing.
        /// </summary>
        private void MergeVisibleThingBatches(Camera cam)
        {
            foreach (KeyValuePair<string, List<Matrix4x4>> kv in _thingBatches) kv.Value.Clear();
            foreach (KeyValuePair<string, List<Vector4>> kv in _thingStuffTints) kv.Value.Clear();
            _fires.Clear();

            // No camera (a test, a scene mid-load) is not a reason to draw nothing; skip the culling instead.
            if (cam != null) GeometryUtility.CalculateFrustumPlanes(cam, _frustum);
            _visibleChunks = 0;

            foreach (KeyValuePair<int, Dictionary<string, List<Matrix4x4>>> chunk in _chunkBatches)
            {
                if (cam != null && !GeometryUtility.TestPlanesAABB(_frustum, _chunkBounds[chunk.Key])) continue;
                _visibleChunks++;

                Dictionary<string, List<Vector4>> chunkTints;
                _chunkStuffTints.TryGetValue(chunk.Key, out chunkTints);
                foreach (KeyValuePair<string, List<Matrix4x4>> kv in chunk.Value)
                {
                    if (kv.Value.Count == 0) continue;
                    List<Matrix4x4> merged;
                    if (!_thingBatches.TryGetValue(kv.Key, out merged))
                    {
                        merged = new List<Matrix4x4>();
                        _thingBatches[kv.Key] = merged;
                    }
                    List<Vector4> tints;
                    if (chunkTints != null && chunkTints.TryGetValue(kv.Key, out tints) && tints.Count > 0)
                    {
                        List<Vector4> mergedTints;
                        if (!_thingStuffTints.TryGetValue(kv.Key, out mergedTints))
                        {
                            mergedTints = new List<Vector4>();
                            _thingStuffTints[kv.Key] = mergedTints;
                        }
                        while (mergedTints.Count < merged.Count) mergedTints.Add(Vector4.zero);
                        mergedTints.AddRange(tints);
                    }
                    merged.AddRange(kv.Value);
                }

                List<Vector3> fires;
                if (_chunkFires.TryGetValue(chunk.Key, out fires)) _fires.AddRange(fires);
            }
        }

        // ------------------------------------------------------------------ pawns

        private void SetPawns(IReadOnlyList<PawnView> pawns, int ticksGame)
        {
            // Pawns arrive complete every call, so a tick boundary is simply a change in TicksGame. Measure
            // the real time one took rather than assume 60 Hz: the harness drives ticks as fast as it can.
            bool newTick = ticksGame != _lastTicksGame;
            if (newTick)
            {
                if (_lastTicksGame != int.MinValue)
                {
                    _tickPeriod = Mathf.Clamp(Time.unscaledTime - _lastTickRealTime, 1f / 240f, 0.5f);
                }
                _lastTicksGame = ticksGame;
                _lastTickRealTime = Time.unscaledTime;
            }

            foreach (KeyValuePair<int, PawnDraw> kv in _pawns) kv.Value.Seen = false;

            for (int i = 0; i < pawns.Count; i++)
            {
                PawnView p = pawns[i];
                var to = new Vector3(p.Position.x + 0.5f, 0f, p.Position.z + 0.5f);

                PawnDraw draw;
                if (!_pawns.TryGetValue(p.ThingId, out draw))
                {
                    // The race never changes under a ThingId, so the model is resolved once, here, and
                    // every later frame reads the key back rather than ask the registry again.
                    draw = new PawnDraw { From = to, ModelKey = ModelKeyFor(p.DefName, p.ThingId) };
                    _pawns[p.ThingId] = draw;
                }
                else if (newTick)
                {
                    draw.From = draw.To;
                }

                draw.To = to;
                draw.Seen = true;
                draw.Lying = p.Lying;
                draw.BodySize = Mathf.Max(0.2f, p.BodySize);
                _raceBodySize[p.DefName] = draw.BodySize;
                draw.Yaw = 90f * p.Rotation.AsInt;
                draw.Key = PawnBatchKey(p);
                draw.Mark = PawnMarks.MarkFor(p.Dead, p.Downed, p.MentalStateDefName, p.FactionDefName);
                draw.Tint = PawnMarks.TunicTint(p.FactionDefName, p.ApparelDefNames);
                UpdateGear(draw, p);
            }

            // A pawn absent from Pawns has left the map or died. Retire what we drew for it — do not let a
            // stale capsule stand where a citizen used to be.
            _retired.Clear();
            foreach (KeyValuePair<int, PawnDraw> kv in _pawns)
            {
                if (!kv.Value.Seen) _retired.Add(kv.Key);
            }
            for (int i = 0; i < _retired.Count; i++) _pawns.Remove(_retired[i]);
        }

        /// <summary>
        /// Re-reads what the pawn holds and wears when it changed since the last read (PawnGear): the weapon in
        /// its right hand and the shells over its body, each with its place relative to the body worked out here,
        /// once. An unchanged pawn costs a string compare per item and allocates nothing.
        /// </summary>
        private void UpdateGear(PawnDraw d, PawnView p)
        {
            if (d.ModelKey == null) return;
            if (d.GearRead && d.WeaponDef == p.PrimaryEquipmentDefName && d.GearFaction == p.FactionDefName
                && SameDefs(d.ApparelDefs, p.ApparelDefNames)) return;
            d.GearRead = true;
            d.GearFaction = p.FactionDefName;
            d.WeaponDef = p.PrimaryEquipmentDefName;
            d.WeaponKey = null;
            d.ApparelDefs.Clear();
            d.ShellKeys.Clear();
            d.ShellLocals.Clear();
            d.ShellTints.Clear();
            if (p.ApparelDefNames != null) d.ApparelDefs.AddRange(p.ApparelDefNames);

            IReadOnlyDictionary<string, Matrix4x4> sockets = PawnGear.SocketsFor(d.ModelKey);
            if (sockets == null) return;

            GameObject weapon = PawnGear.WeaponModel(d.WeaponDef);
            if (weapon != null)
            {
                PawnGear.Attach a = PawnGear.AttachFor(weapon.name);
                if (sockets.TryGetValue(a.Socket, out Matrix4x4 socket))
                {
                    d.WeaponKey = BatchKeyFor(d.WeaponDef, 0);
                    MeshFor(d.WeaponKey);
                    d.WeaponLocal = PawnGear.WeaponLocal(socket, PawnGear.PoseFor(d.WeaponDef), PawnGear.ScaleFor(d.WeaponDef), a.Grip)
                        * ModelMatrixFor(d.WeaponKey);
                }
            }

            for (int i = 0; i < d.ApparelDefs.Count; i++)
            {
                GameObject shell = PawnGear.ShellModel(d.ApparelDefs[i], p.ThingId);
                if (shell == null) continue;
                PawnGear.Attach a = PawnGear.AttachFor(shell.name);
                if (!sockets.TryGetValue(a.Socket, out Matrix4x4 socket)) continue;
                // Keyed by the shell itself: a worn shell is not the defName's item model, so resolving the
                // defName again would draw the garment folded.
                string key = BatchKeyForPrefab(shell);
                MeshFor(key);
                d.ShellKeys.Add(key);
                d.ShellLocals.Add(PawnGear.ShellLocal(socket, a.Offset) * ModelMatrixFor(key));
                d.ShellTints.Add(PawnMarks.ShellTint(p.FactionDefName, d.ApparelDefs[i]));
            }
        }

        private static bool SameDefs(List<string> held, IReadOnlyList<string> now)
        {
            int n = now?.Count ?? 0;
            if (held.Count != n) return false;
            for (int i = 0; i < n; i++)
            {
                if (held[i] != now[i]) return false;
            }
            return true;
        }

        private static string PawnBatchKey(PawnView p)
        {
            // '\0' cannot occur in a defName, so these three never collide with a real faction.
            if (p.Dead) return "\0dead";
            if (p.MentalStateDefName != null) return "\0berserk";
            return p.FactionDefName ?? "\0wild";
        }

        private void RebuildPawnBatches(float viewSize)
        {
            foreach (KeyValuePair<string, List<Matrix4x4>> kv in _pawnBatches) kv.Value.Clear();
            foreach (KeyValuePair<string, List<Matrix4x4>> kv in _pawnModelBatches) kv.Value.Clear();
            foreach (KeyValuePair<string, List<Vector4>> kv in _pawnModelTints) kv.Value.Clear();
            for (int i = 0; i < _markBatches.Length; i++) _markBatches[i].Clear();
            _markTrims.Clear();

            float t = Mathf.Clamp01((Time.unscaledTime - _lastTickRealTime) / _tickPeriod);
            // Pulled back, a body is drawn bigger so it still reads as someone (PawnMarks.ZoomScale), and a
            // marker floats over it in a colour that says whose it is.
            float zoom = PawnMarks.ZoomScale(viewSize);
            bool marks = viewSize > PawnMarks.MarkViewSize;
            float markSize = viewSize * PawnMarks.MarkShare;
            // The marker sits a little toward the camera from its trim, so the dark outline shows round it and
            // never over it. The camera is orthographic: the step moves nothing on screen.
            Camera markCam = Camera.main;
            Vector3 toCamera = markCam != null ? -markCam.transform.forward * (MarkLift * markSize) : Vector3.zero;

            foreach (KeyValuePair<int, PawnDraw> kv in _pawns)
            {
                PawnDraw d = kv.Value;

                if (marks && d.Mark != PawnMark.None)
                {
                    Vector3 over = Vector3.Lerp(d.From, d.To, t);
                    over.y = (d.Lying ? 0.6f : 1.4f) * d.BodySize * zoom + markSize;
                    _markTrims.Add(Matrix4x4.TRS(over, MarkTurn, Vector3.one * (markSize * PawnMarks.TrimScale)));
                    _markBatches[(int)d.Mark].Add(Matrix4x4.TRS(over + toCamera, MarkTurn, Vector3.one * markSize));
                }

                if (d.ModelKey != null)
                {
                    // Gear only where a body is a body: past the marker zoom the marker stands for the pawn.
                    AddPawnModel(d, Vector3.Lerp(d.From, d.To, t), zoom, gear: !marks);
                    continue;
                }

                List<Matrix4x4> list;
                if (!_pawnBatches.TryGetValue(d.Key, out list))
                {
                    list = new List<Matrix4x4>();
                    _pawnBatches[d.Key] = list;
                }

                Vector3 pos = Vector3.Lerp(d.From, d.To, t);
                float r = 0.3f * d.BodySize * zoom;
                float half = 0.45f * d.BodySize * zoom;   // the built-in capsule is 2 units tall

                if (d.Lying)
                {
                    int cx = Mathf.FloorToInt(d.To.x), cz = Mathf.FloorToInt(d.To.z);
                    pos.y = r + RestAt(cx, cz);
                    Quaternion lie = Quaternion.Euler(90f, 0f, 0f);
                    int turns;
                    Vector2 bedCentre;
                    float bedLength;
                    if (TryBedUnder(cx, cz, out turns, out bedCentre, out bedLength))
                    {
                        // In a bed, the capsule lies along it with the head on the pillow, as a model body does.
                        float length = 2f * half;
                        pos = SleeperMiddle(pos, turns, bedCentre, bedLength, length);
                        lie = Quaternion.Euler(0f, SleeperYaw(turns), 0f) * lie;
                    }
                    list.Add(Matrix4x4.TRS(pos, lie, new Vector3(r * 2f, half, r * 2f)));
                }
                else
                {
                    pos.y = half;
                    list.Add(Matrix4x4.TRS(pos, Quaternion.identity, new Vector3(r * 2f, half, r * 2f)));
                }
            }
        }

        /// <summary>
        /// A pawn model is authored like a thing's: one unit per cell, centred, feet at y=0, facing -Z, so a
        /// 1.0 body stands one cell tall. Lying, it tips onto its back about the feet, slides back half a
        /// body so it still covers its own cell, and lifts by its own depth so the back does not sink.
        /// </summary>
        private void AddPawnModel(PawnDraw d, Vector3 pos, float zoom, bool gear)
        {
            // The model's own child transform goes on last, as it does for a thing (ModelMatrixFor), and the
            // depth a lying pawn lifts by is measured in the same space, so an swm-built race draws at size.
            // The body without it is what the gear hangs on (PawnGear): a sidecar is in the model's space.
            float s = d.BodySize * zoom;
            Quaternion yaw = Quaternion.Euler(0f, d.Yaw, 0f);
            Matrix4x4 body;
            if (d.Lying)
            {
                int cx = Mathf.FloorToInt(d.To.x), cz = Mathf.FloorToInt(d.To.z);
                pos.y = RestAt(cx, cz);
                int turns;
                Vector2 bedCentre;
                float bedLength;
                // In a bed a sleeper lies along it, head on the pillow (SleeperMatrix); anywhere else a lying
                // body keeps its own facing and its own cell.
                body = TryBedUnder(cx, cz, out turns, out bedCentre, out bedLength)
                    ? SleeperMatrix(pos, turns, bedCentre, bedLength, s, ModelBackFor(d.ModelKey), Matrix4x4.identity)
                    : LyingMatrix(pos, d.Yaw, s, ModelBackFor(d.ModelKey), Matrix4x4.identity);
            }
            else
            {
                body = Matrix4x4.TRS(pos, yaw, Vector3.one * s);
            }
            AddPawnInstance(d.ModelKey, body * ModelMatrixFor(d.ModelKey), d.Tint);
            if (!gear) return;

            // Gear rides the same instanced pass, one batch per model on its shared material. A worn shell takes
            // its own garment's tint (PawnMarks.ShellTint): a raider's parka is its band's colour, the player's
            // the parka's own. A weapon is untinted.
            for (int i = 0; i < d.ShellKeys.Count; i++) AddPawnInstance(d.ShellKeys[i], body * d.ShellLocals[i], d.ShellTints[i]);
            // A downed pawn's weapon is not in its hand.
            if (d.WeaponKey != null && !d.Lying) AddPawnInstance(d.WeaponKey, body * d.WeaponLocal, Vector4.zero);
        }

        private void AddPawnInstance(string key, Matrix4x4 matrix, Vector4 tint)
        {
            List<Matrix4x4> list;
            if (!_pawnModelBatches.TryGetValue(key, out list))
            {
                list = new List<Matrix4x4>();
                _pawnModelBatches[key] = list;
                _pawnModelTints[key] = new List<Vector4>();
            }
            list.Add(matrix);
            _pawnModelTints[key].Add(tint);
        }

        /// <summary>
        /// A body lying on its back on cell centre <paramref name="cellCentre"/> (its y the height of what it
        /// lies on, 0 for the ground): tipped about the feet onto
        /// its back, slid back half a body so it still covers its cell, lifted by <paramref name="back"/> (the
        /// model's depth behind its origin) so it does not sink. Shared by downed pawns and corpses.
        /// </summary>
        public static Matrix4x4 LyingMatrix(Vector3 cellCentre, float yawDegrees, float size, float back, Matrix4x4 model)
        {
            Quaternion yaw = Quaternion.Euler(0f, yawDegrees, 0f);
            Vector3 pos = cellCentre - yaw * new Vector3(0f, 0f, 0.5f * size);
            pos.y = cellCentre.y + back * size;
            return Matrix4x4.TRS(pos, yaw * Quaternion.Euler(90f, 0f, 0f), Vector3.one * size) * model;
        }

        /// <summary>The race a corpse's defName names (<c>Corpse_Human</c> is <c>Human</c>), or null for
        /// anything that is not a corpse.</summary>
        public static string CorpseRace(string defName)
        {
            if (defName == null || !defName.StartsWith(CorpsePrefix, System.StringComparison.Ordinal)) return null;
            return defName.Length > CorpsePrefix.Length ? defName.Substring(CorpsePrefix.Length) : null;
        }

        /// <summary>Which way a corpse lies: one of eight, by its thing id, so a pile of the dead is not
        /// laid out in rows and the same body lies the same way every frame.</summary>
        public static float CorpseYaw(int thingId) => 45f * (((thingId % 8) + 8) % 8);

        /// <summary>
        /// The batch key a pawn's model draws under, or null when its race has no art and it stays a
        /// capsule. Same key space as things, so the batch table, mesh and material caches cover it too.
        /// </summary>
        private string ModelKeyFor(string defName, int thingId)
        {
            if (VisualRegistry.Resolve(defName, thingId) == null) return null;
            string key = BatchKeyFor(defName, thingId);
            MeshFor(key);   // populate the batch table now rather than on the first frame it draws
            return key;
        }

        private sealed class PawnDraw
        {
            public Vector3 From;
            public Vector3 To;
            public bool Seen;
            public bool Lying;
            public float BodySize = 1f;
            public float Yaw;
            public string Key = "\0wild";
            public string ModelKey;
            public PawnMark Mark;
            public Vector4 Tint;

            // Gear (PawnGear), re-read only when the pawn's weapon or apparel changes.
            public bool GearRead;
            public string GearFaction;
            public string WeaponDef;
            public string WeaponKey;
            public Matrix4x4 WeaponLocal;
            public readonly List<string> ApparelDefs = new List<string>();
            public readonly List<string> ShellKeys = new List<string>();
            public readonly List<Matrix4x4> ShellLocals = new List<Matrix4x4>();
            public readonly List<Vector4> ShellTints = new List<Vector4>();
        }

        /// <summary>
        /// Pawn models, as <see cref="DrawBatches"/> draws things, with each body's tunic tint
        /// (<see cref="PawnMarks.TunicTint"/>) passed per instance in a property block: one draw per model
        /// and slice of instances whatever the colours, never one per colour.
        /// </summary>
        private void DrawPawnModels(Bounds bounds, bool far)
        {
            _tintBlock ??= new MaterialPropertyBlock();
            foreach (KeyValuePair<string, List<Matrix4x4>> kv in _pawnModelBatches)
            {
                List<Matrix4x4> list = kv.Value;
                if (list.Count == 0) continue;

                Mesh mesh = far ? FarMeshFor(kv.Key) : null;
                if (mesh == null) mesh = MeshFor(kv.Key);
                if (mesh == null) continue;

                List<Vector4> tints = _pawnModelTints[kv.Key];
                var rp = new RenderParams(MaterialFor(kv.Key))
                {
                    worldBounds = bounds,
                    shadowCastingMode = ShadowCastingMode.On,
                    receiveShadows = true,
                    lightProbeUsage = LightProbeUsage.Off,
                    matProps = _tintBlock,
                };
                for (int start = 0; start < list.Count; start += MaxInstancesPerBatch)
                {
                    int n = Mathf.Min(MaxInstancesPerBatch, list.Count - start);
                    list.CopyTo(start, Scratch, 0, n);
                    tints.CopyTo(start, TintScratch, 0, n);
                    _tintBlock.SetVectorArray(TunicTintId, TintScratch);
                    Graphics.RenderMeshInstanced(rp, mesh, 0, Scratch, n);
                }
            }
        }

        /// <summary>A marker is a cube stood on its corner: a diamond from the iso camera.</summary>
        private static readonly Quaternion MarkTurn = Quaternion.Euler(45f, 0f, 45f);

        /// <summary>How far, in marker sizes, a marker stands toward the camera from its trim: more than the
        /// trim's own depth past the marker's (a cube on its corner is about 0.87 of its size deep each way).</summary>
        private const float MarkLift = 1.3f;

        /// <summary>The far-zoom markers, unlit so they read the same by day and night, casting nothing: a dark
        /// trim first, then each marker in its colour over it.</summary>
        private void DrawMarks(Bounds bounds)
        {
            if (_markTrims.Count > 0)
            {
                if (_markTrimMat == null)
                {
                    _markTrimMat = new Material(RequireShader("Universal Render Pipeline/Unlit")) { name = "SimWorld/PawnMarkTrim", enableInstancing = true };
                    _markTrimMat.SetColor("_BaseColor", PawnMarks.TrimColour);
                }
                var trp = new RenderParams(_markTrimMat) { worldBounds = bounds, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false };
                for (int start = 0; start < _markTrims.Count; start += MaxInstancesPerBatch)
                {
                    int n = Mathf.Min(MaxInstancesPerBatch, _markTrims.Count - start);
                    _markTrims.CopyTo(start, Scratch, 0, n);
                    Graphics.RenderMeshInstanced(trp, _markMesh, 0, Scratch, n);
                }
            }
            for (int m = 1; m < _markBatches.Length; m++)
            {
                List<Matrix4x4> list = _markBatches[m];
                if (list.Count == 0) continue;
                if (_markMats[m] == null)
                {
                    _markMats[m] = new Material(RequireShader("Universal Render Pipeline/Unlit")) { name = "SimWorld/PawnMark", enableInstancing = true };
                    _markMats[m].SetColor("_BaseColor", PawnMarks.MarkColour((PawnMark)m));
                }
                var rp = new RenderParams(_markMats[m]) { worldBounds = bounds, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false };
                for (int start = 0; start < list.Count; start += MaxInstancesPerBatch)
                {
                    int n = Mathf.Min(MaxInstancesPerBatch, list.Count - start);
                    list.CopyTo(start, Scratch, 0, n);
                    Graphics.RenderMeshInstanced(rp, _markMesh, 0, Scratch, n);
                }
            }
        }

        // ------------------------------------------------------------------ drawing

        private void Draw()
        {
            if (!_hasScene) return;

            var bounds = new Bounds(
                new Vector3(_sizeX * 0.5f, 2f, _sizeZ * 0.5f),
                new Vector3(_sizeX + 8f, 16f, _sizeZ + 8f));

            Camera cam = Camera.main;
            float viewSize = cam != null ? cam.orthographicSize : 60f;
            bool far = viewSize > FarLodViewSize;

            if (_drawTerrain && _terrainMat != null)
            {
                if (_fidelityTerrain)
                {
                    if (_occDirty && Time.unscaledTime >= _nextOccTime)
                    {
                        _nextOccTime = Time.unscaledTime + OcclusionRebuildSeconds;
                        RebuildOcclusion();
                    }
                    // Sub-cell ground detail only at the close zooms, where a cell is tens of pixels across.
                    _terrainMat.SetFloat(DetailId, Mathf.Clamp01((16f - viewSize) / 8f));
                }
                Graphics.RenderMesh(
                    new RenderParams(_terrainMat) { worldBounds = bounds, shadowCastingMode = ShadowCastingMode.Off },
                    _groundQuad, 0,
                    Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(_sizeX, 1f, _sizeZ)));
            }

            if (_drawTerrain && _hasWater && _waterMat != null)
            {
                Graphics.RenderMesh(
                    new RenderParams(_waterMat) { worldBounds = bounds, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false },
                    _groundQuad, 0,
                    Matrix4x4.TRS(new Vector3(0f, WaterGlintHeight, 0f), Quaternion.identity, new Vector3(_sizeX, 1f, _sizeZ)));
            }

            if (_drawTerrain) _snow.Draw(_groundQuad, bounds);

            if (_drawRoofs && _roofMat != null)
            {
                Graphics.RenderMesh(
                    new RenderParams(_roofMat) { worldBounds = bounds, shadowCastingMode = ShadowCastingMode.Off },
                    _groundQuad, 0,
                    Matrix4x4.TRS(new Vector3(0f, RoofOverlayHeight, 0f), Quaternion.identity, new Vector3(_sizeX, 1f, _sizeZ)));
            }

            bool roofs = _drawRoofs && RoofsDrawnAt(viewSize);
            // The selected house's own roof comes off, so its people and beds show at any zoom; its neighbours keep theirs.
            if (roofs && _roofLayer != null)
            {
                Vector3Int? sel = SimWorldHost.UI.UiSelection.SelectedCell;
                CutRoof(RoofCutAt(_roofBlocks, sel.HasValue ? new Vector2Int(sel.Value.x, sel.Value.z) : (Vector2Int?)null, _roofLayer.SizeX));
            }
            if (roofs && _roofMesh != null)
            {
                for (int i = 0; i < _roofMesh.subMeshCount && i < _roofBlockMats.Count; i++)
                {
                    // A style with no house on screen has an empty submesh: nothing to draw.
                    if (_roofBlockMats[i] == null || _roofMesh.GetSubMesh(i).indexCount == 0) continue;
                    Graphics.RenderMesh(
                        new RenderParams(_roofBlockMats[i]) { worldBounds = bounds, shadowCastingMode = ShadowCastingMode.On, receiveShadows = true },
                        _roofMesh, i, Matrix4x4.identity);
                }
            }

            Vector3Int? selected = SimWorldHost.UI.UiSelection.SelectedCell;
            _cutting = selected.HasValue && viewSize <= CutawayMaxViewSize;
            if (_cutting) _cutFocus = new Vector2Int(selected.Value.x, selected.Value.z);
            if (roofs && _roofMesh != null) _houseKit.Draw(bounds, viewSize, _cutting, _cutFocus);
            _buildingKit.Draw(bounds, viewSize, _cutting, _cutFocus, roofs);
            if (_buildingKit.Version != _publicPlotsVersion) ApplyPublicPlots();

            if (_drawThings)
            {
                MergeVisibleThingBatches(cam);
                DrawBatches(_thingBatches, bounds, null, far);
                DrawFires(cam, bounds);
            }

            if (_drawPawns)
            {
                RebuildPawnBatches(viewSize);
                DrawBatches(_pawnBatches, bounds, _capsule, false);
                DrawPawnModels(bounds, far);
                DrawMarks(bounds);
            }

            DrawSelection(bounds);
            DrawGhost(bounds);
        }

        /// <summary>
        /// The placement ghost: the art of what the player is about to place, once, at half alpha. Art order
        /// is <c>Blueprint_&lt;defName&gt;</c> (the outline art), then the def's own model, then the fallback
        /// cube. The resolve (and the one string concat) runs only when the pending defName changes; every
        /// other frame is a string compare and one <c>Graphics.RenderMesh</c>.
        /// </summary>
        private void DrawGhost(Bounds bounds)
        {
            Matrix4x4 m;
            if (!GhostPlacement(SimWorldHost.UI.UiSelection.Pending, out m)) return;

            string defName = SimWorldHost.UI.UiSelection.Pending.Value.defName;
            if (!string.Equals(defName, _ghostDefName)) ResolveGhost(defName);
            bool? fits = SimWorldHost.UI.UiSelection.PendingFits;
            if (fits != _ghostFitsDrawn)
            {
                _ghostMat.SetColor("_BaseColor", GhostTint(_ghostBaseTint, fits));
                _ghostFitsDrawn = fits;
            }

            Mesh mesh = MeshFor(_ghostKey);
            if (mesh == null) return;

            Graphics.RenderMesh(
                new RenderParams(_ghostMat) { worldBounds = bounds, shadowCastingMode = ShadowCastingMode.Off },
                mesh, 0, GhostMeshMatrix(m, _ghostKey, _ghostIsFallback));
        }

        /// <summary>
        /// The matrix the ghost's mesh is drawn with, from where the ghost is placed. The fallback cube is
        /// centred on its origin, not based on the ground like a model, so it is lifted half its height; a
        /// model takes its own child transform, as it does when it is drawn as a thing (ModelMatrixFor).
        /// </summary>
        private Matrix4x4 GhostMeshMatrix(Matrix4x4 placement, string batchKey, bool isFallback)
        {
            // The cube fills the footprint, as the built fallback does: how much ground it takes is information.
            Vector2Int size = SimWorldHost.UI.UiSelection.PendingSize;
            return isFallback
                ? placement * Matrix4x4.Translate(new Vector3(0f, 0.5f, 0f)) * Matrix4x4.Scale(new Vector3(Mathf.Max(1, size.x), 1f, Mathf.Max(1, size.y)))
                : placement * ModelMatrixFor(batchKey);
        }

        private void ResolveGhost(string defName)
        {
            _ghostDefName = defName;
            // The solid model at half alpha, not the blueprint outline: an outline at half alpha is too
            // faint to see at ViewSize 8, and the preview's job is to show what will stand here.
            // A wall or door placed now goes up in the town's age, as WallLooks draws it once built.
            string family = WallLooks.Handles(defName) ? WallLooks.FamilyFor(defName, null, null, false, _drawnEra) : EraFamily(defName);
            string key = BatchKeyFor(family, 0);
            if (!_prefabByBatchKey.ContainsKey(key)) key = BatchKeyFor(BlueprintPrefix + defName, 0);
            _ghostKey = key;
            _ghostIsFallback = !_prefabByBatchKey.ContainsKey(key);

            // Our own material: the palette material is shared by every model, so making it translucent
            // would make the whole map translucent. The ghost borrows only its texture.
            if (_ghostMat == null)
            {
                _ghostMat = new Material(RequireShader("Universal Render Pipeline/Unlit")) { name = "SimWorld/GhostMat" };
                if (_ghostMat.HasProperty("_Surface"))
                {
                    _ghostMat.SetFloat("_Surface", 1.0f); // Transparent
                    _ghostMat.SetFloat("_Blend", 0.0f);   // Alpha blend
                    _ghostMat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                    _ghostMat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                    _ghostMat.SetFloat("_ZWrite", 0.0f);
                    _ghostMat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
                    _ghostMat.SetOverrideTag("RenderType", "Transparent");
                    _ghostMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                }
            }

            MeshRenderer renderer = VisualRendererFor(key);
            Texture palette = renderer != null && renderer.sharedMaterial != null ? renderer.sharedMaterial.mainTexture : null;
            Color tint = _ghostIsFallback || palette == null ? new Color32(0xB7, 0x90, 0x3F, 0xFF) : Color.white;
            tint.a = GhostAlpha;
            _ghostBaseTint = tint;
            _ghostMat.SetTexture("_BaseMap", palette != null ? palette : Texture2D.whiteTexture);
            _ghostMat.SetColor("_BaseColor", GhostTint(tint, SimWorldHost.UI.UiSelection.PendingFits));
            _ghostFitsDrawn = SimWorldHost.UI.UiSelection.PendingFits;
        }

        /// <summary>Green where the building can go and red where it cannot, as the core answers before the click
        /// (<see cref="SimWorldHost.UI.UiSelection.PendingFits"/>); the ghost's own colour while the answer is not known.
        /// The convention every building game players know: the rule shows on the ghost before the click, not after.</summary>
        public static Color GhostTint(Color baseTint, bool? fits)
        {
            if (fits == null) return baseTint;
            Color wash = fits.Value ? new Color(0.55f, 1f, 0.55f) : new Color(1f, 0.35f, 0.3f);
            return new Color(baseTint.r * wash.r, baseTint.g * wash.g, baseTint.b * wash.b, fits.Value ? baseTint.a : Mathf.Max(baseTint.a, 0.6f));
        }

        /// <summary>
        /// Whether a ghost draws and where: false when nothing is pending (or the defName is empty), else
        /// <see cref="GhostMatrix"/>. Public and static so a test can check the null case without a camera.
        /// </summary>
        public static bool GhostPlacement((Vector3Int cell, int rot, string defName)? pending, out Matrix4x4 matrix)
        {
            if (!pending.HasValue || string.IsNullOrEmpty(pending.Value.defName))
            {
                matrix = Matrix4x4.identity;
                return false;
            }

            matrix = GhostMatrix(pending.Value.cell, pending.Value.rot, SimWorldHost.UI.UiSelection.PendingSize);
            return true;
        }

        /// <summary>
        /// Where a ghost lands: the centre of the cell's 1x1, turned rot*90 degrees about Y.
        /// </summary>
        public static Matrix4x4 GhostMatrix(Vector3Int cell, int rot) => GhostMatrix(cell, rot, new Vector2Int(1, 1));

        /// <summary>
        /// Where a ghost of footprint <paramref name="size"/> (unrotated, x by z cells) lands: the centre of the
        /// footprint the core will give it at <paramref name="cell"/> facing <paramref name="rot"/>
        /// (<see cref="GhostFootprint"/>), turned rot*90 degrees, exactly as the built thing is drawn (footprint centre
        /// plus its Rot4). The ghost used to sit on the cursor's cell whatever its size, so a 2x2 stood half a cell
        /// off where it would be built and a turned one further off (review of 2026-12-22): the biggest buildings,
        /// the 28x12 stores, showed farthest from the truth.
        /// </summary>
        public static Matrix4x4 GhostMatrix(Vector3Int cell, int rot, Vector2Int size)
        {
            RectInt rect = GhostFootprint(cell, rot, size);
            var centre = new Vector3(rect.x + rect.width * 0.5f, 0f, rect.y + rect.height * 0.5f);
            return Matrix4x4.TRS(centre, Quaternion.Euler(0f, 90f * rot, 0f), Vector3.one);
        }

        /// <summary>
        /// The cells a thing of <paramref name="size"/> takes at <paramref name="cell"/> facing <paramref name="rot"/>
        /// (x, z as RectInt x, y): the core's <c>GenAdj.OccupiedRect</c>, which turns the footprint about the thing's
        /// own cell. East and West swap the spans; an even span lands on the side the thing faces (East moves an even
        /// depth down one, South an even width and depth, West an even width). Ported because an unplaced def's
        /// footprint is not on the seam; a test holds the two together.
        /// </summary>
        public static RectInt GhostFootprint(Vector3Int cell, int rot, Vector2Int size)
        {
            int sx = Mathf.Max(1, size.x), sz = Mathf.Max(1, size.y);
            int cx = cell.x, cz = cell.z;
            if (sx != 1 || sz != 1)
            {
                rot = ((rot % 4) + 4) % 4;
                if (rot == 1 || rot == 3) { int t = sx; sx = sz; sz = t; }
                if (rot == 1 && sz % 2 == 0) cz--;
                if (rot == 2) { if (sx % 2 == 0) cx--; if (sz % 2 == 0) cz--; }
                if (rot == 3 && sx % 2 == 0) cx--;
            }
            return new RectInt(cx - (sx - 1) / 2, cz - (sz - 1) / 2, sx, sz);
        }

        /// <summary>
        /// One flat tile on the cell the UI has selected, nothing when it has none. The colour is the
        /// settlement register's thatch (#B7903F, <c>UiStyle.Thatch</c>), written out rather than read from
        /// the UI so the renderer's only dependency on the UI lane is <c>UiSelection</c>.
        /// </summary>
        private void DrawSelection(Bounds bounds)
        {
            Matrix4x4 m;
            if (!SelectionMatrix(SimWorldHost.UI.UiSelection.SelectedCell, out m)) return;

            if (_selectionMat == null)
            {
                _selectionMat = new Material(RequireShader("Universal Render Pipeline/Unlit")) { name = "SimWorld/SelectionMat" };
                Color thatch = new Color32(0xB7, 0x90, 0x3F, 0xFF);
                if (_selectionMat.HasProperty("_BaseColor")) _selectionMat.SetColor("_BaseColor", thatch);
            }

            Graphics.RenderMesh(
                new RenderParams(_selectionMat) { worldBounds = bounds, shadowCastingMode = ShadowCastingMode.Off },
                _groundQuad, 0, m);
        }

        /// <summary>
        /// Where the selection tile goes: the unit ground quad on cell (x, z), lifted to
        /// <see cref="SelectionHeight"/>. False, and nothing to draw, when no cell is selected. Public and
        /// static so a test can check the null case without a camera.
        /// </summary>
        public static bool SelectionMatrix(Vector3Int? cell, out Matrix4x4 matrix)
        {
            if (!cell.HasValue)
            {
                matrix = Matrix4x4.identity;
                return false;
            }

            Vector3Int c = cell.Value;
            matrix = Matrix4x4.Translate(new Vector3(c.x, SelectionHeight, c.z));
            return true;
        }

        private void DrawBatches(Dictionary<string, List<Matrix4x4>> batches, Bounds bounds, Mesh forced, bool far)
        {
            foreach (KeyValuePair<string, List<Matrix4x4>> kv in batches)
            {
                List<Matrix4x4> list = kv.Value;
                if (list.Count == 0) continue;

                Mesh mesh = forced;
                if (mesh == null && far) mesh = FarMeshFor(kv.Key);
                if (mesh == null) mesh = MeshFor(kv.Key);
                if (mesh == null) continue;

                // A mark on the ground casts nothing; everything else does.
                bool smudge = IsFilthKey(kv.Key);
                var rp = new RenderParams(MaterialFor(kv.Key))
                {
                    worldBounds = bounds,
                    shadowCastingMode = smudge ? ShadowCastingMode.Off : ShadowCastingMode.On,
                    receiveShadows = !smudge,
                    lightProbeUsage = LightProbeUsage.Off,
                };

                bool cut = _cutting && _wallKeys.Contains(kv.Key);
                List<Vector4> tints = null;
                if (forced == null && _thingStuffTints.TryGetValue(kv.Key, out tints) && tints.Count > 0)
                {
                    while (tints.Count < list.Count) tints.Add(Vector4.zero);
                    if (_stuffBlock == null) _stuffBlock = new MaterialPropertyBlock();
                }
                else
                {
                    tints = null;
                }
                for (int start = 0; start < list.Count; start += MaxInstancesPerBatch)
                {
                    int n = Mathf.Min(MaxInstancesPerBatch, list.Count - start);
                    list.CopyTo(start, Scratch, 0, n);
                    if (tints != null)
                    {
                        tints.CopyTo(start, TintScratch, 0, n);
                        _stuffBlock.SetVectorArray(StuffTintId, TintScratch);
                        rp.matProps = _stuffBlock;
                    }
                    if (cut)
                    {
                        // Squashed about the ground (walls stand on y 0), only in the copy drawn this frame; an upper
                        // floor of a tall building is taken away instead (Storeys.Cut).
                        for (int i = 0; i < n; i++)
                            Scratch[i] = Storeys.Cut(Scratch[i], _cutFocus, CutawaySquash, CutawayDepth, CutawayHalfWidth);
                    }
                    Graphics.RenderMeshInstanced(rp, mesh, 0, Scratch, n);
                }
            }
        }

        // ------------------------------------------------------------------ meshes, materials, colour

        /// <summary>
        /// The batch key is the resolved prefab's name where a model exists and the defName otherwise.
        /// That matters: rock ships as Granite_a..Granite_d and the variants are different meshes, so they
        /// have to batch apart — while still sharing one colour, which is keyed off the defName.
        ///
        /// <para/>The prefab is remembered against its key here, because the registry is keyed by defName
        /// and cannot be asked for "Granite_a" later: <see cref="MeshFor"/> and <see cref="MaterialFor"/>
        /// read the prefab back from the key rather than resolve a name the registry does not know.
        /// </summary>
        private string BatchKeyFor(string defName, int thingId)
        {
            GameObject prefab = VisualRegistry.Resolve(defName, thingId);
            if (prefab == null) return defName;
            _prefabByBatchKey[prefab.name] = prefab;
            return prefab.name;
        }

        /// <summary>The batch key of a prefab already in hand (a worn shell, which the registry does not hold).</summary>
        private string BatchKeyForPrefab(GameObject prefab)
        {
            _prefabByBatchKey[prefab.name] = prefab;
            return prefab.name;
        }

        /// <summary>
        /// The one child the import hook left a <see cref="MeshRenderer"/> on. A model also carries a
        /// UCX_/UBX_ collision child with a MeshFilter and no renderer, and it is often first in the
        /// hierarchy, so the first MeshFilter is the wrong thing to draw.
        /// </summary>
        private MeshRenderer VisualRendererFor(string batchKey)
        {
            GameObject prefab;
            return _prefabByBatchKey.TryGetValue(batchKey, out prefab) ? prefab.GetComponentInChildren<MeshRenderer>() : null;
        }

        /// <summary>
        /// Where a model's visual mesh sits inside its prefab, which is part of what the model looks like.
        /// The original pipeline bakes it into the vertices and leaves the child at identity. An swm-built
        /// FBX (CollapsedRocks, SandstoneMass) arrives in centimetres and Z-up with the conversion left on
        /// the child as a 100x scale and a quarter turn about X, so its bare mesh is a hundredth of a cell
        /// across and lying on its side: drawn without this it is there, and invisible. Read once per key.
        /// </summary>
        private Matrix4x4 ModelMatrixFor(string batchKey)
        {
            Matrix4x4 m;
            if (_modelMatrixByBatchKey.TryGetValue(batchKey, out m)) return m;

            MeshRenderer renderer = VisualRendererFor(batchKey);
            m = renderer != null ? renderer.transform.localToWorldMatrix : Matrix4x4.identity;
            _modelMatrixByBatchKey[batchKey] = m;
            return m;
        }

        /// <summary>
        /// How far a model reaches behind its origin: the greatest +Z of its mesh's box in the prefab's own
        /// space, which is the mesh's box through <see cref="ModelMatrixFor"/>. A lying pawn is lifted by
        /// this so its back rests on the ground. Read once per key.
        /// </summary>
        private float ModelBackFor(string batchKey)
        {
            float back;
            if (_modelBackByBatchKey.TryGetValue(batchKey, out back)) return back;

            Bounds box = MeshFor(batchKey).bounds;
            Matrix4x4 model = ModelMatrixFor(batchKey);
            back = float.NegativeInfinity;
            for (int corner = 0; corner < 8; corner++)
            {
                Vector3 p = model.MultiplyPoint3x4(new Vector3(
                    (corner & 1) != 0 ? box.max.x : box.min.x,
                    (corner & 2) != 0 ? box.max.y : box.min.y,
                    (corner & 4) != 0 ? box.max.z : box.min.z));
                if (p.z > back) back = p.z;
            }

            _modelBackByBatchKey[batchKey] = back;
            return back;
        }

        private Mesh MeshFor(string batchKey)
        {
            Mesh mesh;
            if (_meshByBatchKey.TryGetValue(batchKey, out mesh)) return mesh;

            if (IsFilthKey(batchKey))
            {
                // Every filth batch draws the one smudge; only its material's colour differs.
                if (_smudgeMesh == null) _smudgeMesh = BuildSmudgeMesh();
                mesh = _smudgeMesh;
                _meshByBatchKey[batchKey] = mesh;
                return mesh;
            }

            MeshRenderer renderer = VisualRendererFor(batchKey);
            MeshFilter filter = renderer != null ? renderer.GetComponent<MeshFilter>() : null;
            if (filter != null) mesh = filter.sharedMesh;
            if (mesh == null) mesh = VisualRegistry.FallbackMesh;

            _meshByBatchKey[batchKey] = mesh;
            return mesh;
        }

        /// <summary>
        /// The model's far LOD mesh (<see cref="FarModelFolder"/>), or null when it has none or the one delivered
        /// cannot stand in for it. Drawn with the model's own material and child transform, so it must share
        /// both; a mismatch is logged once, as a warning, and the model keeps its detailed mesh. Read once per key.
        /// </summary>
        private Mesh FarMeshFor(string batchKey)
        {
            Mesh mesh;
            if (_farMeshByBatchKey.TryGetValue(batchKey, out mesh)) return mesh;

            GameObject farPrefab = _prefabByBatchKey.ContainsKey(batchKey)
                ? Resources.Load<GameObject>(FarModelFolder + "/" + batchKey)
                : null;
            MeshRenderer farRenderer = farPrefab != null ? farPrefab.GetComponentInChildren<MeshRenderer>() : null;
            if (farRenderer != null)
            {
                string mismatch = FarLodMismatch(VisualRendererFor(batchKey), farRenderer);
                if (mismatch == null) mesh = farRenderer.GetComponent<MeshFilter>().sharedMesh;
                else Debug.LogWarning($"[MapRenderer] {FarModelFolder}/{batchKey} not used as a far LOD: {mismatch}.");
            }

            _farMeshByBatchKey[batchKey] = mesh;
            return mesh;
        }

        /// <summary>
        /// Why <paramref name="far"/> cannot be drawn in place of <paramref name="near"/>, or null when it can: it
        /// needs a mesh, the same child transform (the instance matrices carry the near model's), and a material
        /// on the same shader (it is drawn with the near model's material, so palette UVs or vertex colours
        /// must mean the same thing on both).
        /// </summary>
        public static string FarLodMismatch(MeshRenderer near, MeshRenderer far)
        {
            if (near == null) return "the model has no renderer";
            MeshFilter filter = far.GetComponent<MeshFilter>();
            if (filter == null || filter.sharedMesh == null) return "it has no mesh";
            Matrix4x4 a = near.transform.localToWorldMatrix, b = far.transform.localToWorldMatrix;
            for (int i = 0; i < 16; i++)
                if (Mathf.Abs(a[i] - b[i]) > 1e-4f) return "its child transform differs from the model's";
            Shader nearShader = near.sharedMaterial != null ? near.sharedMaterial.shader : null;
            Shader farShader = far.sharedMaterial != null ? far.sharedMaterial.shader : null;
            if (nearShader != farShader) return "its material's shader differs from the model's";
            return null;
        }

        private Material MaterialFor(string batchKey)
        {
            Material mat;
            if (_matByBatchKey.TryGetValue(batchKey, out mat)) return mat;

            if (IsFilthKey(batchKey))
            {
                mat = BuildSmudgeMaterial(SmudgeColorFor(batchKey));
                _matByBatchKey[batchKey] = mat;
                return mat;
            }

            // A real model draws with the material the import hook gave it — the one shared M_Palette.
            // Its colour is in its UVs into the palette atlas, so there is nothing to override here.
            MeshRenderer renderer = VisualRendererFor(batchKey);
            if (renderer != null) mat = renderer.sharedMaterial;
            if (mat != null)
            {
                // A plant bends in the wind; nothing built does, so plants alone take the sway variant.
                if (_plantKeys.Contains(batchKey)) mat = SwayMaterialFor(mat);
                _matByBatchKey[batchKey] = mat;
                return mat;
            }

            // One material per batch key, so colour is an ordinary material property and never an
            // instancing-buffer question. Per-batch is exactly the granularity the brief asks for.
            Shader shader = Shader.Find("SimWorld/StylizedLit") ?? RequireShader("Universal Render Pipeline/Lit");
            mat = new Material(shader) { name = "SimWorld/" + batchKey, enableInstancing = true };
            Color color = FallbackColor(VisualRegistry.BaseNameOf(batchKey));
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.05f);
            if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0.05f);
            _matByBatchKey[batchKey] = mat;
            return mat;
        }

        /// <summary>
        /// The material a plant model sways with. Every palette plant shares one, built from the first
        /// plant's M_Palette so it keeps the atlas. A FidelityLit plant has its own textures and vertex
        /// colours, so each FidelityLit material gets its own sway copy, built once. Without the sway shader
        /// the plant keeps its material and stands still.
        /// </summary>
        private Material SwayMaterialFor(Material still)
        {
            if (still.shader.name == FidelityLitShaderName)
            {
                Material fidelitySway;
                if (!_fidelitySwayByMaterial.TryGetValue(still, out fidelitySway))
                {
                    fidelitySway = BuildSwayMaterial(still);
                    _fidelitySwayByMaterial[still] = fidelitySway;
                }
                return fidelitySway != null ? fidelitySway : still;
            }

            if (_swayMat == null) _swayMat = BuildSwayMaterial(still);
            return _swayMat != null ? _swayMat : still;
        }

        /// <summary>
        /// <paramref name="still"/>'s properties and keywords on its sway shader, instanced:
        /// <see cref="FidelitySwayShaderName"/> for a FidelityLit material, <see cref="SwayShaderName"/> for
        /// anything else. Null when that shader is not in the build. Public and static so a test can check
        /// it keeps the textures.
        /// </summary>
        public static Material BuildSwayMaterial(Material still)
        {
            bool fidelity = still.shader.name == FidelityLitShaderName;
            Shader shader = Shader.Find(fidelity ? FidelitySwayShaderName : SwayShaderName);
            if (shader == null) return null;
            string name = fidelity ? still.name + " (sway)" : "SimWorld/PaletteSway";
            var mat = new Material(shader) { name = name, enableInstancing = true };
            mat.CopyPropertiesFromMaterial(still);
            mat.shaderKeywords = still.shaderKeywords;
            return mat;
        }

        /// <summary>
        /// The colour a thing with no art draws its cube in. A blueprint or a frame with no stage art takes
        /// the palette's own stage swatch, <c>blueprint</c> (a plan) or <c>plank</c> (raw timber), whatever it
        /// is a stage of: hashed, <c>Frame_StorageHut</c> came out magenta, which every player reads as a
        /// broken material. Anything else keeps <see cref="StableColor"/>.
        /// </summary>
        public static Color FallbackColor(string defName)
        {
            Color swatch;
            if (defName != null && defName.StartsWith(BlueprintPrefix, System.StringComparison.Ordinal))
                return DefColors.TryPalette("blueprint", out swatch) ? swatch : new Color(0.35f, 0.56f, 0.71f);
            if (defName != null && defName.StartsWith(FramePrefix, System.StringComparison.Ordinal))
                return DefColors.TryPalette("plank", out swatch) ? swatch : new Color(0.48f, 0.32f, 0.19f);
            return StableColor(defName);
        }

        /// <summary>
        /// A colour per defName, the same colour in every session and on every machine.
        /// <c>string.GetHashCode</c> is explicitly not stable across processes or runtimes, so this is
        /// FNV-1a: a rock that is olive today must be olive after a save, a reload and on someone else's
        /// GPU, for the same reason the core picks mesh variants from a ThingId rather than a roll.
        /// </summary>
        public static Color StableColor(string key)
        {
            if (string.IsNullOrEmpty(key)) return new Color(0.8f, 0f, 0.8f);   // unmistakably wrong

            unchecked
            {
                uint h = 2166136261u;
                for (int i = 0; i < key.Length; i++)
                {
                    h ^= key[i];
                    h *= 16777619u;
                }

                float hue = (h % 3600u) / 3600f;
                float sat = 0.32f + ((h >> 12) % 43u) / 100f;   // 0.32 .. 0.74
                float val = 0.42f + ((h >> 21) % 47u) / 100f;   // 0.42 .. 0.88
                return DefColors.Family(key, hue, sat, val);
            }
        }

        // ------------------------------------------------------------------ stuff (graphics plan E2)

        /// <summary>The defNames built from a stuff (<c>stuffCategories</c> in the core), whose stuff shows.</summary>
        public static bool IsStuffBuilt(string defName) => defName == "Wall" || defName == "Door";

        /// <summary>
        /// The model a stuff-built thing wears for its stuff, where a model of that stuff exists as its own def:
        /// a <c>Wall</c> of granite, limestone or sandstone blocks is drawn as <c>WallGranite</c>,
        /// <c>WallLimestone</c> or <c>WallSandstone</c>, the stone walls the build menu also offers. Null for
        /// anything else (the thing keeps its own model and takes <see cref="StuffTintFor"/>).
        /// </summary>
        public static string StuffModelFor(string defName, string stuffDefName)
        {
            if (defName != "Wall") return null;
            switch (stuffDefName)
            {
                case "BlocksGranite": return "WallGranite";
                case "BlocksLimestone": return "WallLimestone";
                case "BlocksSandstone": return "WallSandstone";
                default: return null;
            }
        }

        /// <summary>The palette swatch a stuff colours a wall or door in (its hue; <see cref="StuffTone"/> sets how
        /// light and how strong), or null for wood (the models are plank already) and any stuff with no swatch.</summary>
        public static string StuffSwatchFor(string stuffDefName)
        {
            switch (stuffDefName)
            {
                case "BlocksGranite": return "granite";
                case "BlocksLimestone": return "limestone";
                case "BlocksSandstone": return "sandstone";
                case "Steel": return "ore_steel";
                case "Iron": return "iron";
                case "Bronze": return "thatch";   // yellow-brown, apart from copper's red-orange (windowed pass 2026-11-25)
                case "Copper": return "copper";
                case "Tin": return "ore_silver";
                default: return null;
            }
        }

        /// <summary>
        /// The per-instance <c>_StuffTint</c> for a stuff (FidelityLit's <c>ApplyStuffTint</c>): the swatch's
        /// colour, linear, toned for a whole lit face (<see cref="StuffTone"/>), divided by the luminance
        /// of the plank the models are painted in, so the shaded surface keeps its brightness and takes the
        /// stuff's hue; W is the blend, 0 for no tint.
        /// </summary>
        public static Vector4 StuffTintFor(string stuffDefName)
        {
            string swatch = StuffSwatchFor(stuffDefName);
            if (swatch == null || !DefColors.TryPalette(swatch, out Color colour)) return Vector4.zero;
            Color plank = DefColors.TryPalette("plank", out Color p) ? p.linear : new Color(0.3f, 0.2f, 0.1f);
            float reference = Mathf.Max(0.02f, Luminance(plank));
            Color c = StuffTone(colour.linear);
            return new Vector4(c.r / reference, c.g / reference, c.b / reference, 1f);
        }

        /// <summary>The share of a swatch's chroma a stuff tint keeps. A whole wall face of one swatch goes through
        /// the grading's contrast (35) and saturation (10) as one flat area, and came out at about twice the chroma
        /// the swatch shows on a model: copper a flat orange, bronze a flat yellow, a sandstone door orange
        /// (2026-11-25 captures). Half of it renders back near the swatch.</summary>
        public const float StuffChroma = 0.5f;

        /// <summary>The brightest a stuff tint's strongest channel may be, linear. Under the hour-14 sun a face
        /// above it clipped: tin's pale silver came out white (2026-11-25 capture). Steel (0.19) sits under it.</summary>
        public const float StuffMaxChannel = 0.27f;

        /// <summary>The darkest a stuff tint may be, linear luminance: iron's trim swatch (0.025) read as a black
        /// wall with no faces, where iron is a dark grey.</summary>
        public const float StuffMinLuminance = 0.09f;

        /// <summary>
        /// A swatch's linear colour toned for a stuff-built face: its chroma cut to <see cref="StuffChroma"/> about
        /// its own luminance, then scaled as a whole into the value band, down until its strongest channel is
        /// <see cref="StuffMaxChannel"/> or up until its luminance is <see cref="StuffMinLuminance"/>. The hue is
        /// the palette's throughout: only how strong and how light it is move.
        /// </summary>
        public static Color StuffTone(Color linear)
        {
            float lum = Luminance(linear);
            Color c = new Color(
                lum + (linear.r - lum) * StuffChroma,
                lum + (linear.g - lum) * StuffChroma,
                lum + (linear.b - lum) * StuffChroma,
                linear.a);
            float max = Mathf.Max(c.r, Mathf.Max(c.g, c.b));
            if (max <= 0f) return c;
            float k = max > StuffMaxChannel ? StuffMaxChannel / max
                : lum < StuffMinLuminance ? Mathf.Min(StuffMinLuminance / lum, StuffMaxChannel / max)
                : 1f;
            return new Color(c.r * k, c.g * k, c.b * k, c.a);
        }

        private static float Luminance(Color linear) => 0.2126f * linear.r + 0.7152f * linear.g + 0.0722f * linear.b;

        // ------------------------------------------------------------------ fire (graphics plan X1)

        /// <summary>The seam's defName for a fire: an ethereal thing on a burning cell.</summary>
        public const string FireDefName = "Fire";

        /// <summary>How tall a flame stands at full height, in cells. The seam carries no fire size yet.</summary>
        public const float FlameHeight = 1.15f;

        private static readonly Color FlameOuterColour = new Color(0.95f, 0.32f, 0.05f, 0.9f);
        private static readonly Color FlameInnerColour = new Color(1f, 0.85f, 0.35f, 0.9f);

        /// <summary>
        /// A flame's height scale at <paramref name="time"/> seconds, 0.7 to 1.15: two waves at rates and phases
        /// from the cell, so neighbouring flames never move together and one flame never repeats its rhythm
        /// exactly. A pure function of time and cell, so nothing is held per fire.
        /// </summary>
        public static float FlameFlicker(float time, int x, int z)
        {
            int h = (x * 73856093) ^ (z * 19349663);
            float phase = (h & 1023) / 1023f * 6.2831853f;
            float rate = 7f + ((h >> 10) & 7);
            float wave = 0.6f * Mathf.Sin(time * rate + phase) + 0.4f * Mathf.Sin(time * rate * 2.3f + phase * 1.7f);
            return 0.925f + 0.225f * wave;
        }

        /// <summary>
        /// A flame: a pointed tongue one unit tall and half a unit wide in the XY plane, base at the origin,
        /// drawn with culling off (<see cref="BuildFlameMaterial"/>) and turned to face the camera.
        /// </summary>
        public static Mesh BuildFlameMesh()
        {
            var vertices = new[]
            {
                new Vector3(0f, 0f, 0f),
                new Vector3(-0.25f, 0.3f, 0f),
                new Vector3(-0.12f, 0.68f, 0f),
                new Vector3(0f, 1f, 0f),
                new Vector3(0.14f, 0.62f, 0f),
                new Vector3(0.25f, 0.28f, 0f),
            };
            var triangles = new List<int>();
            for (int i = 1; i < vertices.Length - 1; i++)
            {
                triangles.Add(0);
                triangles.Add(i + 1);
                triangles.Add(i);
            }
            var mesh = new Mesh { name = "SimWorld/Flame" };
            mesh.vertices = vertices;
            mesh.triangles = triangles.ToArray();
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// The flames on screen: an outer blended and an inner additive tongue per fire, unlit so they show by day
        /// and by night, turned to the camera and flickering (<see cref="FlameFlicker"/>). Two instanced draws
        /// for any number of fires; the matrices are written into a held array, so nothing allocates.
        /// </summary>
        private void DrawFires(Camera cam, Bounds bounds)
        {
            if (_fires.Count == 0 || _flameMesh == null) return;
            if (_flameOuterMat == null)
            {
                // The outer tongue is blended, not added: added over sunlit ground it washed out to a pale
                // yellow that did not read as fire (windowed pass 2026-11-25). The core still glows.
                _flameOuterMat = BuildFlameMaterial(FlameOuterColour, additive: false);
                _flameInnerMat = BuildFlameMaterial(FlameInnerColour, additive: true);
            }
            Quaternion face = cam != null ? Quaternion.Euler(0f, cam.transform.eulerAngles.y, 0f) : Quaternion.identity;
            float time = Time.time;
            int n = Mathf.Min(_fires.Count, MaxInstancesPerBatch);
            for (int pass = 0; pass < 2; pass++)
            {
                float size = pass == 0 ? 1f : 0.55f;
                for (int i = 0; i < n; i++)
                {
                    Vector3 at = _fires[i];
                    float flicker = FlameFlicker(time + pass * 0.37f, (int)at.x, (int)at.z);
                    float h = FlameHeight * size * flicker;
                    _flameScratch[i] = Matrix4x4.TRS(at, face, new Vector3(size * (1.6f - 0.6f * flicker), h, 1f));
                }
                var rp = new RenderParams(pass == 0 ? _flameOuterMat : _flameInnerMat)
                {
                    worldBounds = bounds,
                    shadowCastingMode = ShadowCastingMode.Off,
                    receiveShadows = false,
                    lightProbeUsage = LightProbeUsage.Off,
                };
                Graphics.RenderMeshInstanced(rp, _flameMesh, 0, _flameScratch, n);
            }
        }

        /// <summary>A flame's material: unlit and instanced; additive brightens what is behind it, blended covers it.</summary>
        private static Material BuildFlameMaterial(Color color, bool additive)
        {
            var mat = new Material(RequireShader("Universal Render Pipeline/Unlit")) { name = "SimWorld/FlameMat", enableInstancing = true };
            if (mat.HasProperty("_Surface"))
            {
                mat.SetFloat("_Surface", 1.0f);                // Transparent
                mat.SetFloat("_Blend", additive ? 2.0f : 0.0f); // Additive or Alpha
                mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                mat.SetFloat("_DstBlend", (float)(additive ? UnityEngine.Rendering.BlendMode.One : UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha));
                mat.SetFloat("_ZWrite", 0.0f);
                mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
                mat.SetOverrideTag("RenderType", "Transparent");
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            }
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", 0f);
            return mat;
        }

        /// <summary>
        /// The smudge every piece of filth draws with: a flat, uneven seven-sided blot one unit across in the
        /// XZ plane, centred on the origin, facing up. Uneven so that turned and squashed per thing
        /// (<see cref="FilthMatrix"/>) no two marks line up; a disc or a square would read as placed.
        /// </summary>
        public static Mesh BuildSmudgeMesh()
        {
            float[] radii = { 0.50f, 0.36f, 0.47f, 0.31f, 0.44f, 0.38f, 0.29f };
            var vertices = new Vector3[radii.Length + 1];
            var normals = new Vector3[radii.Length + 1];
            var uv = new Vector2[radii.Length + 1];
            var triangles = new int[radii.Length * 3];

            vertices[0] = Vector3.zero;
            normals[0] = Vector3.up;
            uv[0] = new Vector2(0.5f, 0.5f);
            for (int i = 0; i < radii.Length; i++)
            {
                float a = i * Mathf.PI * 2f / radii.Length;
                vertices[i + 1] = new Vector3(Mathf.Sin(a) * radii[i], 0f, Mathf.Cos(a) * radii[i]);
                normals[i + 1] = Vector3.up;
                uv[i + 1] = new Vector2(0.5f + vertices[i + 1].x, 0.5f + vertices[i + 1].z);

                // Clockwise seen from above, which is the side the camera is always on.
                triangles[i * 3] = 0;
                triangles[i * 3 + 1] = i + 1;
                triangles[i * 3 + 2] = (i + 1) % radii.Length + 1;
            }

            var mesh = new Mesh { name = "SimWorld/Smudge" };
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.uv = uv;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// The batch a piece of filth draws in, by the defName the seam gives it: blood and animal filth
        /// each in their own colour, because they tell the player something different (someone bled here;
        /// animals are living here); dirt and any filth content adds later share <see cref="FilthKey"/>.
        /// </summary>
        public static string FilthKeyFor(string defName)
        {
            switch (defName)
            {
                case "Filth_Blood": return BloodFilthKey;
                case "Filth_AnimalFilth": return AnimalFilthKey;
                default: return FilthKey;
            }
        }

        /// <summary>Whether a batch key is one of the filth batches. Ordinal, so it allocates nothing per frame.</summary>
        public static bool IsFilthKey(string batchKey)
        {
            return batchKey.StartsWith(FilthKey, System.StringComparison.Ordinal);
        }

        /// <summary>The colour a filth batch draws in; see <see cref="FilthKeyFor"/>.</summary>
        public static Color SmudgeColorFor(string batchKey)
        {
            switch (batchKey)
            {
                case BloodFilthKey: return BloodSmudgeColor;
                case AnimalFilthKey: return AnimalSmudgeColor;
                default: return SmudgeColor;
            }
        }

        /// <summary>
        /// Filth's material: a dark mark, partly see-through, unlit and instanced. Blended over whatever
        /// ground is under it, dirt comes out as that ground clearly darker, on soil, sand or stone alike,
        /// which needs no colour per terrain. It writes no depth and casts no shadow (see
        /// <see cref="DrawBatches"/>).
        /// </summary>
        private static Material BuildSmudgeMaterial(Color color)
        {
            var mat = new Material(RequireShader("Universal Render Pipeline/Unlit")) { name = "SimWorld/SmudgeMat", enableInstancing = true };
            if (mat.HasProperty("_Surface"))
            {
                mat.SetFloat("_Surface", 1.0f); // Transparent
                mat.SetFloat("_Blend", 0.0f);   // Alpha blend
                mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                mat.SetFloat("_ZWrite", 0.0f);
                mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
                mat.SetOverrideTag("RenderType", "Transparent");
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            }
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            return mat;
        }

        /// <summary>
        /// Dark earth (the soil swatch taken well down). At 0.38 opacity and half a cell a dirty yard did
        /// not read at ViewSize 12; at 0.62 and two thirds of a cell it does, and the ground still shows.
        /// </summary>
        public static readonly Color SmudgeColor = new Color(0.17f, 0.12f, 0.07f, 0.62f);

        /// <summary>Dried blood: a dark, saturated red, the one red mark on the land.</summary>
        public static readonly Color BloodSmudgeColor = new Color(0.46f, 0.04f, 0.03f, 0.72f);

        /// <summary>Animal filth: a darker, greener brown than dirt.</summary>
        public static readonly Color AnimalSmudgeColor = new Color(0.16f, 0.15f, 0.05f, 0.66f);

        /// <summary>
        /// A unit quad in the XZ plane, wound both ways. The shaders it carries are unlit, so a back face
        /// costs nothing and lights nothing wrong — and it removes the one bug that is genuinely tedious to
        /// diagnose against a camera that never rotates: a quad that is simply invisible because its
        /// winding faced away.
        /// </summary>
        public static Mesh BuildUnitQuadDoubleSided()
        {
            var mesh = new Mesh { name = "SimWorld/GroundQuad" };
            mesh.vertices = new[]
            {
                new Vector3(0f, 0f, 0f),
                new Vector3(0f, 0f, 1f),
                new Vector3(1f, 0f, 1f),
                new Vector3(1f, 0f, 0f),
            };
            mesh.uv = new[]
            {
                new Vector2(0f, 0f),
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(1f, 0f),
            };
            mesh.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3, 0, 2, 1, 0, 3, 2 };
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Shader RequireShader(string name)
        {
            Shader shader = Shader.Find(name);
            if (shader == null)
                throw new System.InvalidOperationException(
                    $"Shader '{name}' not found. It is almost certainly a Built-in " +
                    "pipeline shader that does not exist under the active render " +
                    "pipeline. Renderer materials must name URP shaders.");
            return shader;
        }

        private static Mesh BuiltinMesh(PrimitiveType type)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            Mesh mesh = go.GetComponent<MeshFilter>().sharedMesh;
            if (Application.isPlaying) Destroy(go); else DestroyImmediate(go);
            return mesh;
        }
    }
}
