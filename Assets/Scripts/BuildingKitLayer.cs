using System.Collections.Generic;
using System.Text;
using SimWorld.Map.View;
using UnityEngine;
using UnityEngine.Rendering;

namespace SimWorldHost
{
    /// <summary>
    /// Draws the <see cref="BuildingKit"/> pieces over the town's public buildings. The buildings are a slow-clock read
    /// (<see cref="MapViewSnapshot.CaptureBuildings()"/>, every <see cref="RefreshSeconds"/>, as the inspector and the
    /// audio director read them), and the pieces are laid again only when a public building is added, finished,
    /// roofed, renewed or gone; the door cells come from one full map read at that moment. Drawn instanced every frame,
    /// one batch per piece. A piece with no art in <c>Resources/Kits/Building</c> is skipped.
    ///
    /// <para/>Roof pieces (stacks, towers, the bell, finials) go with the roof: not drawn when roofs are hidden, nor on
    /// the building whose roof is lifted because a cell of it is selected. Wall pieces come down with the walls in the
    /// cutaway, and the small ones are left out past <see cref="HouseKit.WallDressingMaxViewSize"/>.
    /// </summary>
    public sealed class BuildingKitLayer
    {
        /// <summary>How often the public buildings are read, in real seconds.</summary>
        public const float RefreshSeconds = 2.5f;

        private sealed class Art
        {
            public Mesh Mesh;
            public Material Material;
            public Matrix4x4 Child;
        }

        private readonly Dictionary<string, Art> _art = new Dictionary<string, Art>();
        private readonly List<BuildingKit.Site> _sites = new List<BuildingKit.Site>();
        private readonly List<List<BuildingKit.Piece>> _pieces = new List<List<BuildingKit.Piece>>();
        private readonly Dictionary<string, List<Matrix4x4>> _walls = new Dictionary<string, List<Matrix4x4>>();
        private readonly Dictionary<string, List<Matrix4x4>> _roofs = new Dictionary<string, List<Matrix4x4>>();
        private readonly Matrix4x4[] _scratch = new Matrix4x4[1023];
        private string _signature = "";
        private float _nextRead;
        private int _lifted = int.MinValue; // the site whose roof pieces are left out, by index; -1 none
        private bool _loaded;

        /// <summary>How many pieces the last layout placed, art or not. For a test.</summary>
        public int Placed { get; private set; }

        private readonly List<RoofBlocks.Plot> _plots = new List<RoofBlocks.Plot>();

        /// <summary>Every public building's plot (<see cref="BuildingRoofs.TryPlot"/>: its roof style and floors), for the
        /// roof mesh and the stacked walls, as of the last read. Finished or not: a building going up already has the
        /// height of its plan.</summary>
        public IReadOnlyList<RoofBlocks.Plot> Plots => _plots;

        /// <summary>Moves whenever <see cref="Plots"/> may have changed, so the map knows to lay its roofs and walls
        /// again.</summary>
        public int Version { get; private set; }

        public void Clear()
        {
            _sites.Clear();
            _pieces.Clear();
            foreach (List<Matrix4x4> list in _walls.Values) list.Clear();
            foreach (List<Matrix4x4> list in _roofs.Values) list.Clear();
            _signature = "";
            _nextRead = 0f;
            _lifted = int.MinValue;
            Placed = 0;
            if (_plots.Count > 0) Version++;
            _plots.Clear();
        }

        /// <summary>Reads the buildings when it is time, then draws every piece. <paramref name="roofs"/> is whether the
        /// map is drawing roofs at all this frame.</summary>
        public void Draw(Bounds bounds, float viewSize, bool cutting, Vector2Int focus, bool roofs)
        {
            if (Time.unscaledTime >= _nextRead)
            {
                _nextRead = Time.unscaledTime + RefreshSeconds;
                Read();
            }
            if (_sites.Count == 0) return;

            Vector3Int? sel = SimWorldHost.UI.UiSelection.SelectedCell;
            int lifted = -1;
            if (sel.HasValue)
            {
                for (int i = 0; i < _sites.Count; i++)
                {
                    if (_sites[i].Contains(sel.Value.x, sel.Value.z)) { lifted = i; break; }
                }
            }
            if (lifted != _lifted) BatchRoofs(lifted);

            bool small = viewSize <= HouseKit.WallDressingMaxViewSize;
            Matrix4x4 squash = Matrix4x4.Scale(new Vector3(1f, MapRenderer.CutawayHeight, 1f));
            foreach (KeyValuePair<string, List<Matrix4x4>> kv in _walls)
            {
                if (!small && BuildingKit.IsSmall(kv.Key)) continue;
                DrawBatch(kv.Key, kv.Value, bounds, cutting, focus, squash);
            }
            if (!roofs) return;
            foreach (KeyValuePair<string, List<Matrix4x4>> kv in _roofs) DrawBatch(kv.Key, kv.Value, bounds, false, focus, squash);
        }

        private void DrawBatch(string key, List<Matrix4x4> list, Bounds bounds, bool cutting, Vector2Int focus, Matrix4x4 squash)
        {
            if (list.Count == 0) return;
            Art art = _art[key];
            var rp = new RenderParams(art.Material)
            {
                worldBounds = bounds,
                shadowCastingMode = ShadowCastingMode.On,
                receiveShadows = true,
                lightProbeUsage = LightProbeUsage.Off,
            };
            for (int start = 0; start < list.Count; start += _scratch.Length)
            {
                int n = Mathf.Min(_scratch.Length, list.Count - start);
                list.CopyTo(start, _scratch, 0, n);
                if (cutting)
                {
                    for (int i = 0; i < n; i++)
                        _scratch[i] = Storeys.Cut(_scratch[i], focus, squash, MapRenderer.CutawayDepth, MapRenderer.CutawayHalfWidth);
                }
                Graphics.RenderMeshInstanced(rp, art.Mesh, 0, _scratch, n);
            }
        }

        /// <summary>The slow-clock read: the public buildings, and a new layout only when one of them changed.</summary>
        private void Read()
        {
            SettlementBuildings buildings = MapViewSnapshot.CaptureBuildings();
            IReadOnlyList<BuildingView> list = buildings.HasMap ? buildings.Buildings : null;
            string signature = SignatureOf(list);
            if (signature == _signature) return;
            _signature = signature;
            Layout(list, signature.Length > 0 ? DoorCells(list) : null);
        }

        /// <summary>What the layout depends on, one line per public building: which, where, which way, its era and
        /// storeys, finished and roofed.</summary>
        public static string SignatureOf(IReadOnlyList<BuildingView> list)
        {
            if (list == null) return "";
            var sb = new StringBuilder();
            for (int i = 0; i < list.Count; i++)
            {
                BuildingView b = list[i];
                if (b.Role != BuildingRole.Public) continue;
                sb.Append(b.PlanId).Append(' ').Append(b.Family).Append(' ').Append(b.EraDefName).Append(' ').Append(b.Storeys)
                    .Append(' ').Append(b.Facing).Append(' ').Append(b.BoundsMin.x).Append(',').Append(b.BoundsMin.z)
                    .Append(' ').Append(b.BoundsSize.x).Append('x').Append(b.BoundsSize.z)
                    .Append(b.IsComplete ? " done" : " raising").Append(b.Roofed ? " roofed" : " open").Append('\n');
            }
            return sb.ToString();
        }

        /// <summary>The cells of every built door on or next to a public building, from one full map read.</summary>
        private static List<Vector2Int> DoorCells(IReadOnlyList<BuildingView> list)
        {
            var doors = new List<Vector2Int>();
            MapViewSnapshot snapshot = MapViewSnapshot.Capture();
            if (!snapshot.HasMap) return doors;
            foreach (ThingView t in snapshot.AllThings())
            {
                if (t.DefName != "Door" || t.BuildProgress < 1f) continue;
                for (int i = 0; i < list.Count; i++)
                {
                    BuildingView b = list[i];
                    if (b.Role != BuildingRole.Public || !b.Contains(t.Position)) continue;
                    doors.Add(new Vector2Int(t.Position.x, t.Position.z));
                    break;
                }
            }
            return doors;
        }

        private void Layout(IReadOnlyList<BuildingView> list, List<Vector2Int> doors)
        {
            _sites.Clear();
            _pieces.Clear();
            _plots.Clear();
            Version++;
            Placed = 0;
            if (list != null)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    if (BuildingRoofs.TryPlot(list[i], out RoofBlocks.Plot plot)) _plots.Add(plot);
                    if (!BuildingKit.TrySite(list[i], doors, out BuildingKit.Site site)) continue;
                    var pieces = new List<BuildingKit.Piece>();
                    BuildingKit.Place(site, Storeys.EaveFor(site.Storeys), pieces);
                    _sites.Add(site);
                    _pieces.Add(pieces);
                    Placed += pieces.Count;
                }
            }

            foreach (List<Matrix4x4> l in _walls.Values) l.Clear();
            for (int s = 0; s < _pieces.Count; s++)
            {
                foreach (BuildingKit.Piece p in _pieces[s])
                {
                    if (!p.OnRoof) Add(_walls, p);
                }
            }
            _lifted = int.MinValue; // roofs batched again on the next draw
        }

        /// <summary>The roof pieces of every site but <paramref name="lifted"/>.</summary>
        private void BatchRoofs(int lifted)
        {
            _lifted = lifted;
            foreach (List<Matrix4x4> l in _roofs.Values) l.Clear();
            for (int s = 0; s < _pieces.Count; s++)
            {
                if (s == lifted) continue;
                foreach (BuildingKit.Piece p in _pieces[s])
                {
                    if (p.OnRoof) Add(_roofs, p);
                }
            }
        }

        private void Add(Dictionary<string, List<Matrix4x4>> batches, BuildingKit.Piece p)
        {
            Art art = ArtFor(p.Key);
            if (art == null) return;
            if (!batches.TryGetValue(p.Key, out List<Matrix4x4> list)) batches[p.Key] = list = new List<Matrix4x4>();
            list.Add(p.Matrix * art.Child);
        }

        /// <summary>A piece's mesh, material and the model's own child transform, as <see cref="HouseKitLayer"/> takes
        /// them; null when the piece has no art.</summary>
        private Art ArtFor(string key)
        {
            if (!_loaded)
            {
                _loaded = true;
                foreach (string piece in BuildingKit.Pieces) _art[piece] = Load(piece);
            }
            return _art.TryGetValue(key, out Art a) ? a : null;
        }

        private static Art Load(string piece)
        {
            var prefab = Resources.Load<GameObject>(BuildingKit.Folder + "/" + piece);
            if (prefab == null) return null;
            foreach (MeshRenderer r in prefab.GetComponentsInChildren<MeshRenderer>(true))
            {
                MeshFilter f = r.GetComponent<MeshFilter>();
                if (f == null || f.sharedMesh == null || r.sharedMaterial == null) continue;
                return new Art { Mesh = f.sharedMesh, Material = r.sharedMaterial, Child = r.transform.localToWorldMatrix };
            }
            return null;
        }
    }
}
