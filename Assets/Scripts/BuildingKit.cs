using System.Collections.Generic;
using SimWorld.Map.View;
using UnityEngine;

namespace SimWorldHost
{
    /// <summary>
    /// The dressing that tells one public building from another: a smith's forge and hanging anvil, a healer's
    /// porch and leaf sign, a market's arcade or stalls, a counting house's iron-banded door and barred windows, a
    /// school's tall windows and bell, a hall's steps, portico and clock tower, a temple's finials or its bell tower
    /// and spire. The walls, doors and roof of a public building are ordinary walls, doors and roof the map already
    /// draws; these pieces go over them, as <see cref="HouseKit"/>'s go over a house.
    ///
    /// <para/><b>Real life is the blueprint.</b> Each family gets what real buildings of that age showed the street:
    /// a stone forge chimney until coke and brick stacks came in (Industrial); an open forge on the street until the
    /// smith moved into the works, where there is none; a lean-to porch and a herbalist's sign over a healer's door; a
    /// Bronze Age market place lined with stalls, a Classical market hall behind an arcade; an iron-banded door and
    /// barred windows on a counting house, a columned portico on an Industrial bank; a bell on the ridge of a grammar
    /// school and a Victorian schoolhouse, tall windows from the Classical library on; steps up to every hall, a
    /// portico on the forum and the town hall, a clock tower once town clocks kept factory time (Industrial on);
    /// finials on a Bronze Age temple and a bell tower with a spire at the corner of a medieval great church.
    ///
    /// <para/><b>Finished buildings only.</b> Signs, porches and columns went up last, so nothing is laid on a
    /// building still being raised; a roof piece needs the roof (an open market place has none).
    ///
    /// <para/><b>Storeys.</b> A string course marks each upper floor line (<see cref="StoreyBand"/>), where the walls
    /// stand that tall: the map raises a public building's walls and roof to its <see cref="BuildingView.Storeys"/>
    /// (<see cref="SimWorldHost.Storeys"/>), and <see cref="Place"/> takes the height its eaves stand at and lays no band
    /// above it.
    ///
    /// <para/>Pieces live in <c>Resources/Kits/Building</c>, built by simWorld.Model (<c>recipes/kit_building.py</c>),
    /// each in its own kit frame. Pure placement functions, so a test can check where a piece lands without art or a
    /// map. A piece with no art is skipped by the layer, never drawn magenta.
    /// </summary>
    public static class BuildingKit
    {
        /// <summary>The Resources folder the pieces load from. Not <c>Models</c>: a piece is not a defName.</summary>
        public const string Folder = "Kits/Building";

        public const string ForgeStackStone = "Kit_Bldg_ForgeStack_Stone";
        public const string ForgeStackBrick = "Kit_Bldg_ForgeStack_Brick";
        public const string ForgeFront = "Kit_Bldg_ForgeFront";
        public const string SignAnvil = "Kit_Bldg_SignAnvil";
        public const string WorksStack = "Kit_Bldg_WorksStack";
        public const string LoadingDoor = "Kit_Bldg_LoadingDoor";
        public const string ShopFront = "Kit_Bldg_ShopFront";
        public const string SignBoard = "Kit_Bldg_SignBoard";
        public const string WaterWheel = "Kit_Bldg_WaterWheel";
        public const string MillSails = "Kit_Bldg_MillSails";
        public const string Porch = "Kit_Bldg_Porch";
        public const string SignHealer = "Kit_Bldg_SignHealer";
        public const string ArcadeBay = "Kit_Bldg_ArcadeBay";
        public const string StallAwning = "Kit_Bldg_StallAwning";
        public const string HeavyDoor = "Kit_Bldg_HeavyDoor";
        public const string BarredWindow = "Kit_Bldg_BarredWindow";
        public const string ColumnFront = "Kit_Bldg_ColumnFront";
        public const string Pediment = "Kit_Bldg_Pediment";
        public const string BellCote = "Kit_Bldg_BellCote";
        public const string TallWindow = "Kit_Bldg_TallWindow";
        public const string SignBook = "Kit_Bldg_SignBook";
        public const string Steps = "Kit_Bldg_Steps";
        public const string ClockTower = "Kit_Bldg_ClockTower";
        public const string Finial = "Kit_Bldg_Finial";
        public const string TowerStone = "Kit_Bldg_Tower_Stone";
        public const string Spire = "Kit_Bldg_Spire";
        public const string PartyWallCap = "Kit_Bldg_PartyWallCap";
        public const string StoreyBand = "Kit_Bldg_StoreyBand";
        public const string StairDoor = "Kit_Bldg_StairDoor";

        /// <summary>Every piece simWorld.Model builds, for loading. Some (the mill's wheel and sails, the loading
        /// door, the pediment, the row houses' party wall and stair door) have no public building to go on yet.</summary>
        public static readonly string[] Pieces =
        {
            ForgeStackStone, ForgeStackBrick, ForgeFront, SignAnvil, WorksStack, LoadingDoor, ShopFront, SignBoard,
            WaterWheel, MillSails, Porch, SignHealer, ArcadeBay, StallAwning, HeavyDoor, BarredWindow, ColumnFront,
            Pediment, BellCote, TallWindow, SignBook, Steps, ClockTower, Finial, TowerStone, Spire, PartyWallCap,
            StoreyBand, StairDoor,
        };

        /// <summary>The forge stacks are this tall to the flue in their own frame, like <see cref="HouseKit.Chimney"/>;
        /// they are stretched so the flue clears the roof.</summary>
        public const float StackModelHeight = 1.6f;

        /// <summary>How far a stack's flue stands above the roof under it.</summary>
        public const float StackClearance = 0.5f;

        /// <summary>The works stack's own height; it is never stretched.</summary>
        public const float WorksStackHeight = 3.88f;

        /// <summary>The bell tower's deck, where the spire stands, in its own frame.</summary>
        public const float TowerDeck = 2.52f;

        /// <summary>How far a bell tower's deck stands above the church's ridge, once scaled.</summary>
        public const float TowerOverRidge = 0.8f;

        /// <summary>How far a clock tower's base is sunk below the ridge, so the slopes meet its sides.</summary>
        public const float ClockTowerSink = 0.3f;

        /// <summary>How far a finial stands in from the wall line at each end of the ridge.</summary>
        public const float FinialInset = 0.15f;

        /// <summary>A stack's base, just under the eaves, so it rises out of the roof rather than standing on it.</summary>
        public const float StackSink = 0.05f;

        /// <summary>A string course is laid only this far below the top of the wall, or lower.</summary>
        public const float BandBelowTop = 0.15f;

        /// <summary>The way a public building's front faces (<see cref="BuildingView.Facing"/>): North puts the front on
        /// the south edge of its bounds, as a house's; East on the west edge.</summary>
        public enum Facing
        {
            North,
            East,
            South,
            West,
        }

        /// <summary><see cref="BuildingView.Facing"/> read; false for anything else.</summary>
        public static bool TryFacing(string text, out Facing facing)
        {
            switch (text)
            {
                case "North": facing = Facing.North; return true;
                case "East": facing = Facing.East; return true;
                case "South": facing = Facing.South; return true;
                case "West": facing = Facing.West; return true;
                default: facing = Facing.North; return false;
            }
        }

        /// <summary>
        /// One public building as the kit needs it: its family and the era of its form, its bounds and facing, whether
        /// it stands finished and roofed, and the cells its doors stand on (as the map shows them; none known, and the
        /// door is taken to be the middle of the front).
        /// </summary>
        public readonly struct Site
        {
            public Site(int planId, string family, string eraDefName, int storeys, Facing facing, int minX, int minZ,
                int sizeX, int sizeZ, bool complete, bool roofed, IReadOnlyCollection<Vector2Int> doors = null)
            {
                PlanId = planId;
                Family = family;
                EraDefName = eraDefName;
                Storeys = storeys;
                Facing = facing;
                MinX = minX;
                MinZ = minZ;
                SizeX = sizeX;
                SizeZ = sizeZ;
                Complete = complete;
                Roofed = roofed;
                Doors = doors;
            }

            public int PlanId { get; }
            public string Family { get; }
            public string EraDefName { get; }
            public int Storeys { get; }
            public Facing Facing { get; }
            public int MinX { get; }
            public int MinZ { get; }
            public int SizeX { get; }
            public int SizeZ { get; }
            public bool Complete { get; }
            public bool Roofed { get; }
            public IReadOnlyCollection<Vector2Int> Doors { get; }

            /// <summary>Cells along the front, as the plan's rows run.</summary>
            public int Width => Facing == Facing.North || Facing == Facing.South ? SizeX : SizeZ;

            /// <summary>Cells from the front to the back.</summary>
            public int Depth => Facing == Facing.North || Facing == Facing.South ? SizeZ : SizeX;

            /// <summary>The era of the form on the core's ladder (<see cref="EraLooks.Ladder"/>), or -1.</summary>
            public int Era => System.Array.IndexOf(EraLooks.Ladder, EraDefName);

            public bool Contains(int x, int z) => x >= MinX && z >= MinZ && x < MinX + SizeX && z < MinZ + SizeZ;

            /// <summary>
            /// The map cell of the plan's (<paramref name="i"/>, <paramref name="j"/>): j = 0 the front row, i running to
            /// the right of someone standing in front of it. The core's own <c>PublicBuilding.CellAt</c>, so a door the
            /// map shows lands on the plan cell the layout put it on.
            /// </summary>
            public Vector2Int CellAt(int i, int j)
            {
                int maxX = MinX + SizeX - 1, maxZ = MinZ + SizeZ - 1;
                switch (Facing)
                {
                    case Facing.South: return new Vector2Int(maxX - i, maxZ - j);
                    case Facing.East: return new Vector2Int(MinX + j, maxZ - i);
                    case Facing.West: return new Vector2Int(maxX - j, MinZ + i);
                    default: return new Vector2Int(MinX + i, MinZ + j);
                }
            }

            public bool IsDoor(int i, int j)
            {
                if (Doors == null) return false;
                Vector2Int c = CellAt(i, j);
                foreach (Vector2Int d in Doors)
                {
                    if (d == c) return true;
                }
                return false;
            }
        }

        /// <summary>One piece to draw: its key (a piece name), where, and whether it stands on the roof (hidden with the
        /// roof, and with a selected building's lifted roof) or on a wall (lowered with the walls in the cutaway).</summary>
        public readonly struct Piece
        {
            public Piece(string key, Matrix4x4 matrix, bool onRoof)
            {
                Key = key;
                Matrix = matrix;
                OnRoof = onRoof;
            }

            public string Key { get; }
            public Matrix4x4 Matrix { get; }
            public bool OnRoof { get; }
        }

        /// <summary>A public building read from the core's view, with the door cells the map shows; false for anything
        /// that is not a public building with a facing the kit knows.</summary>
        public static bool TrySite(BuildingView b, IReadOnlyCollection<Vector2Int> doors, out Site site)
        {
            site = default;
            if (b == null || b.Role != BuildingRole.Public || !TryFacing(b.Facing, out Facing facing)) return false;
            if (b.BoundsSize.x < 1 || b.BoundsSize.z < 1) return false;
            site = new Site(b.PlanId ?? 0, b.Family, b.EraDefName, b.Storeys, facing, b.BoundsMin.x, b.BoundsMin.z,
                b.BoundsSize.x, b.BoundsSize.z, b.IsComplete, b.Roofed, doors);
            return true;
        }

        private static int EraOf(string defName) => System.Array.IndexOf(EraLooks.Ladder, defName);

        private static readonly int Agrarian = EraOf("Agrarian");
        private static readonly int Classical = EraOf("Classical");
        private static readonly int Medieval = EraOf("Medieval");
        private static readonly int Industrial = EraOf("Industrial");
        private static readonly int Information = EraOf("Information");

        // ------------------------------------------------------------------ what each family shows

        /// <summary>The forge's chimney: stone until coke smelting brought brick stacks (Industrial).</summary>
        public static string ForgeStackFor(int era) => era >= Industrial ? ForgeStackBrick : ForgeStackStone;

        /// <summary>An open forge on the street: the smith's shop, until the works took the fire indoors.</summary>
        public static bool ForgeFrontFor(int era) => era < Industrial;

        /// <summary>A works stack over the building: an ironworks or a factory.</summary>
        public static bool WorksStackFor(string family, int era) => (family == "Forge" || family == "Workshop") && era >= Industrial;

        /// <summary>A columned portico: the forum and the town hall, and the Industrial bank.</summary>
        public static bool PorticoFor(string family, int era) =>
            (family == "Hall" && (era == Classical || era == Industrial)) || (family == "Money" && era >= Industrial);

        /// <summary>A clock on a tower over the hall, once town clocks kept factory time.</summary>
        public static bool ClockTowerFor(string family, int era) => family == "Hall" && era >= Industrial;

        /// <summary>A bell on the ridge: the grammar school and the Victorian schoolhouse.</summary>
        public static bool BellCoteFor(string family, int era) => family == "Learning" && (era == Medieval || era == Industrial);

        /// <summary>Finials at the ridge's ends of a temple before the medieval church.</summary>
        public static bool FinialsFor(string family, int era) => family == "Faith" && era > Agrarian && era < Medieval;

        /// <summary>A bell tower with a spire: the medieval great church.</summary>
        public static bool TowerFor(string family, int era) => family == "Faith" && era == Medieval;

        /// <summary>The windows along a building's sides, or null for none.</summary>
        public static string SideWindowFor(string family, int era)
        {
            switch (family)
            {
                case "Money": return BarredWindow;
                case "Learning": return era >= Classical ? TallWindow : null;
                case "Care": return era >= Industrial ? TallWindow : null; // a pavilion hospital's light and air
                default: return null;
            }
        }

        /// <summary>The hanging sign by the door, or null for none.</summary>
        public static string SignFor(string family, int era)
        {
            switch (family)
            {
                case "Forge": return SignAnvil;
                case "Care": return SignHealer;
                case "Learning": return era < Information ? SignBook : null;
                default: return null;
            }
        }

        // ------------------------------------------------------------------ placement

        /// <summary>
        /// Every piece for <paramref name="s"/>, whose eaves stand at <paramref name="wallTop"/>
        /// (<see cref="SimWorldHost.Storeys.EaveFor"/> of its floors; <see cref="RoofBlocks.EaveHeight"/> for one), into
        /// <paramref name="into"/>. Nothing until it is finished; roof pieces only under a roof.
        /// </summary>
        public static void Place(Site s, float wallTop, List<Piece> into)
        {
            if (!s.Complete || s.Width < 3 || s.Depth < 3) return;
            int era = s.Era;
            List<(int start, int end)> runs = DoorRuns(s);

            switch (s.Family)
            {
                case "Forge":
                {
                    int sign = SignCell(s, runs);
                    Sign(s, sign, SignAnvil, into);
                    if (ForgeFrontFor(era)) Front(s, OtherSide(s, runs, sign), ForgeFront, into);
                    else if (runs.Count > 0) Front(s, runs[0].start, SignBoard, into);
                    break;
                }
                case "Workshop":
                    if (runs.Count > 0) Front(s, runs[0].start, SignBoard, into);
                    if (era < Industrial && runs.Count > 0)
                    {
                        Front(s, runs[0].start - 1, ShopFront, into);
                        Front(s, runs[0].end + 1, ShopFront, into);
                    }
                    break;
                case "Care":
                    foreach ((int a, int b) in runs) FrontSpan(s, a, b, Porch, into);
                    Sign(s, SignCell(s, runs), SignHealer, into);
                    break;
                case "Market":
                    if (era >= Classical)
                    {
                        for (int i = 1; i < s.Width - 1; i++) Front(s, i, ArcadeBay, into);
                    }
                    else
                    {
                        Row(s, Side.Front, StallAwning, 2, into);
                    }
                    break;
                case "Money":
                    foreach ((int a, int b) in runs)
                        for (int i = a; i <= b; i++) OnWall(s, Side.Front, i, HeavyDoor, into, doorOk: true);
                    break;
                case "Learning":
                    Sign(s, SignCell(s, runs), SignFor(s.Family, era), into);
                    break;
                case "Hall":
                    foreach ((int a, int b) in runs) FrontSpan(s, a, b, Steps, into, widen: 1);
                    break;
            }

            string window = SideWindowFor(s.Family, era);
            if (window != null)
            {
                Row(s, Side.Left, window, 2, into);
                Row(s, Side.Right, window, 2, into);
            }
            if (PorticoFor(s.Family, era)) Portico(s, runs, into);
            Bands(s, wallTop, into);
            if (TowerFor(s.Family, era)) Tower(s, wallTop, into);

            if (!s.Roofed) return;
            Roof r = RoofOver(s, wallTop);
            if (s.Family == "Forge")
            {
                Stack(s, r, Mathf.Max(1, s.Width / 4), ForgeStackFor(era), into);
            }
            if (WorksStackFor(s.Family, era))
            {
                Vector3 at = Centre(s, s.Width - 1 - Mathf.Max(1, s.Width / 4), s.Depth - 2);
                into.Add(new Piece(WorksStack, Frame(s, Side.Back, at + Vector3.up * (wallTop - StackSink)), true));
            }
            if (BellCoteFor(s.Family, era))
            {
                into.Add(new Piece(BellCote, HouseKit.Frame(r.Along, Vector3.up, r.Across, r.Point(r.Mid, r.Top)), true));
            }
            if (FinialsFor(s.Family, era))
            {
                into.Add(new Piece(Finial, HouseKit.Frame(r.Along, Vector3.up, r.Across, r.Point(r.Lo + FinialInset, r.Top)), true));
                into.Add(new Piece(Finial, HouseKit.Frame(r.Along, Vector3.up, r.Across, r.Point(r.Hi - FinialInset, r.Top)), true));
            }
            if (ClockTowerFor(s.Family, era))
            {
                // Over the entrance: the ridge's middle when it runs along the front, a cell in from the front when
                // it runs front to back.
                Vector3 front = Centre(s, (s.Width - 1) * 0.5f, 0f);
                float u = Mathf.Clamp(r.U(front), r.Lo + 1f, r.Hi - 1f);
                into.Add(new Piece(ClockTower, HouseKit.Frame(r.Along, Vector3.up, r.Across, r.Point(u, r.Top - ClockTowerSink)), true));
            }
        }

        /// <summary>The front's door cells in runs of neighbours, left to right; the front's middle when the map shows
        /// none (a door not yet known, or none on the front).</summary>
        public static List<(int start, int end)> DoorRuns(Site s)
        {
            var runs = new List<(int, int)>();
            int start = -1;
            for (int i = 0; i <= s.Width; i++)
            {
                bool door = i < s.Width && s.IsDoor(i, 0);
                if (door && start < 0) start = i;
                if (!door && start >= 0)
                {
                    runs.Add((start, i - 1));
                    start = -1;
                }
            }
            if (runs.Count == 0) runs.Add((s.Width / 2, s.Width / 2));
            return runs;
        }

        /// <summary>The wall cell beside the first door for a hanging sign: on its left as you face it, else its right;
        /// -1 when neither is a plain wall.</summary>
        public static int SignCell(Site s, List<(int start, int end)> runs)
        {
            if (runs.Count == 0) return -1;
            if (FrontFree(s, runs[0].start - 1)) return runs[0].start - 1;
            if (FrontFree(s, runs[0].end + 1)) return runs[0].end + 1;
            return -1;
        }

        /// <summary>The wall cell on the other side of the first door from <paramref name="taken"/>, or -1.</summary>
        private static int OtherSide(Site s, List<(int start, int end)> runs, int taken)
        {
            if (runs.Count == 0) return -1;
            int left = runs[0].start - 1, right = runs[0].end + 1;
            if (right != taken && FrontFree(s, right)) return right;
            if (left != taken && FrontFree(s, left)) return left;
            return -1;
        }

        /// <summary>A front cell that is a plain wall: not a corner and not a door.</summary>
        public static bool FrontFree(Site s, int i) => i >= 1 && i <= s.Width - 2 && !s.IsDoor(i, 0);

        /// <summary>A building's four walls, as the plan sees them.</summary>
        public enum Side
        {
            Front,
            Back,
            Left,
            Right,
        }

        /// <summary>The world centre of plan cell (<paramref name="i"/>, <paramref name="j"/>) at ground level; halves
        /// give the point between cells.</summary>
        public static Vector3 Centre(Site s, float i, float j)
        {
            Vector2Int a = s.CellAt(0, 0);
            Vector3 origin = new Vector3(a.x + 0.5f, 0f, a.y + 0.5f);
            return origin + Right(s.Facing) * i + Inward(s.Facing) * j;
        }

        /// <summary>The front wall's outward normal.</summary>
        public static Vector3 Outward(Facing f)
        {
            switch (f)
            {
                case Facing.South: return new Vector3(0f, 0f, 1f);
                case Facing.East: return new Vector3(-1f, 0f, 0f);
                case Facing.West: return new Vector3(1f, 0f, 0f);
                default: return new Vector3(0f, 0f, -1f);
            }
        }

        private static Vector3 Inward(Facing f) => -Outward(f);

        /// <summary>The way the plan's i runs: to the right of someone standing in front.</summary>
        public static Vector3 Right(Facing f) => Vector3.Cross(Vector3.up, Inward(f));

        /// <summary>The outward normal of one of the walls.</summary>
        public static Vector3 NormalOf(Facing f, Side side)
        {
            switch (side)
            {
                case Side.Back: return Inward(f);
                case Side.Left: return -Right(f);
                case Side.Right: return Right(f);
                default: return Outward(f);
            }
        }

        /// <summary>A wall piece's frame on <paramref name="side"/>: x along the face, y up, z out, origin on the
        /// face; a proper turn, never a mirror (x is the face's tangent that makes it one).</summary>
        private static Matrix4x4 Frame(Site s, Side side, Vector3 origin, float stretch = 1f, float scale = 1f)
        {
            Vector3 n = NormalOf(s.Facing, side);
            return HouseKit.Frame(Vector3.Cross(Vector3.up, n) * (stretch * scale), Vector3.up * scale, n * scale, origin);
        }

        /// <summary>Plan cell (i, j) of a wall cell on <paramref name="side"/> at position <paramref name="k"/> along it.</summary>
        private static Vector2 WallCell(Site s, Side side, float k)
        {
            switch (side)
            {
                case Side.Back: return new Vector2(k, s.Depth - 1);
                case Side.Left: return new Vector2(0f, k);
                case Side.Right: return new Vector2(s.Width - 1, k);
                default: return new Vector2(k, 0f);
            }
        }

        /// <summary>The point on <paramref name="side"/>'s outer face in front of wall position <paramref name="k"/>.</summary>
        private static Vector3 Face(Site s, Side side, float k)
        {
            Vector2 c = WallCell(s, side, k);
            return Centre(s, c.x, c.y) + NormalOf(s.Facing, side) * HouseKit.WallFace;
        }

        private static void OnWall(Site s, Side side, int k, string key, List<Piece> into, bool doorOk = false)
        {
            Vector2 c = WallCell(s, side, k);
            int length = side == Side.Front || side == Side.Back ? s.Width : s.Depth;
            if (key == null || k < 1 || k > length - 2) return;
            if (!doorOk && s.IsDoor((int)c.x, (int)c.y)) return;
            into.Add(new Piece(key, Frame(s, side, Face(s, side, k)), false));
        }

        private static void Front(Site s, int i, string key, List<Piece> into) => OnWall(s, Side.Front, i, key, into, doorOk: key == SignBoard);

        private static void Sign(Site s, int i, string key, List<Piece> into)
        {
            if (i >= 0) Front(s, i, key, into);
        }

        /// <summary>A piece stretched across front cells <paramref name="a"/>..<paramref name="b"/>, and
        /// <paramref name="widen"/> more, half each side, kept off the corners.</summary>
        private static void FrontSpan(Site s, int a, int b, string key, List<Piece> into, float widen = 0f)
        {
            float lo = Mathf.Max(0.5f, a - widen * 0.5f), hi = Mathf.Min(s.Width - 1.5f, b + widen * 0.5f);
            if (hi < lo) return;
            into.Add(new Piece(key, Frame(s, Side.Front, Face(s, Side.Front, (lo + hi) * 0.5f), hi - lo + 1f), false));
        }

        /// <summary>Pieces along one wall every <paramref name="every"/> cells, corners and doors left bare, centred.</summary>
        private static void Row(Site s, Side side, string key, int every, List<Piece> into)
        {
            int length = side == Side.Front || side == Side.Back ? s.Width : s.Depth;
            int inner = length - 2;
            if (inner < 1) return;
            int count = (inner - 1) / every + 1;
            int first = 1 + (inner - 1 - (count - 1) * every) / 2;
            for (int k = 0; k < count; k++) OnWall(s, side, first + k * every, key, into);
        }

        /// <summary>
        /// A columned portico centred on the doors: from two cells left of the first door to two right of the last,
        /// kept off the corners, one bay per column with the columns on the lines between cells, so every door stands
        /// between two columns and none stands in a doorway.
        /// </summary>
        public static void Portico(Site s, List<(int start, int end)> runs, List<Piece> into)
        {
            if (runs.Count == 0) return;
            int lo = Mathf.Max(1, runs[0].start - 2), hi = Mathf.Min(s.Width - 2, runs[runs.Count - 1].end + 2);
            for (int line = lo; line <= hi + 1; line++)
                into.Add(new Piece(ColumnFront, Frame(s, Side.Front, Face(s, Side.Front, line - 0.5f)), false));
        }

        /// <summary>A string course round the building at each upper floor line that the walls reach.</summary>
        public static void Bands(Site s, float wallTop, List<Piece> into)
        {
            for (int k = 1; k < s.Storeys; k++)
            {
                float y = k * SimWorldHost.Storeys.Step;
                if (y > wallTop - BandBelowTop) break;
                foreach (Side side in new[] { Side.Front, Side.Back, Side.Left, Side.Right })
                {
                    int length = side == Side.Front || side == Side.Back ? s.Width : s.Depth;
                    float run = length - 1 + 2f * HouseKit.WallFace; // corner to corner, outer faces
                    Vector3 at = Face(s, side, (length - 1) * 0.5f) + Vector3.up * y;
                    into.Add(new Piece(StoreyBand, Frame(s, side, at, run), false));
                }
            }
        }

        /// <summary>
        /// A bell tower at the front corner on the left as you face the church, standing from the ground, scaled so its
        /// deck stands <see cref="TowerOverRidge"/> over the ridge, with the spire on its deck. At the corner, not over
        /// the doors, so the way in stays in sight.
        /// </summary>
        public static void Tower(Site s, float wallTop, List<Piece> into)
        {
            float ridge = RoofOver(s, wallTop).Top;
            float k = Mathf.Max(1f, (ridge + TowerOverRidge) / TowerDeck);
            Vector3 at = Centre(s, 0f, 0f);
            into.Add(new Piece(TowerStone, Frame(s, Side.Front, at, 1f, k), true));
            into.Add(new Piece(Spire, Frame(s, Side.Front, at + Vector3.up * (TowerDeck * k), 1f, k), true));
        }

        /// <summary>A stack over the back row at plan column <paramref name="i"/>, rising from under the eaves and
        /// stretched so its flue clears the roof where it stands.</summary>
        private static void Stack(Site s, Roof r, int i, string key, List<Piece> into)
        {
            Vector3 at = Centre(s, i, s.Depth - 2);
            float baseY = r.WallTop - StackSink;
            float roof = r.TopAt(at);
            float scaleY = Mathf.Max(0.6f, (roof + StackClearance - baseY) / StackModelHeight);
            Vector3 n = NormalOf(s.Facing, Side.Back);
            into.Add(new Piece(key, HouseKit.Frame(Vector3.Cross(Vector3.up, n), Vector3.up * scaleY, n, at + Vector3.up * baseY), true));
        }

        /// <summary>The roof the map draws over the building: the footprint's block as <see cref="RoofBlocks"/> draws
        /// it under the building's own plot (<see cref="BuildingRoofs.PlotOf"/>: the style of its age and family, the
        /// ridge along the longer side), its eaves at <paramref name="wallTop"/>.</summary>
        public static Roof RoofOver(Site s, float wallTop)
        {
            var b = new RoofBlocks.Block { MinX = s.MinX, MinZ = s.MinZ, MaxX = s.MinX + s.SizeX - 1, MaxZ = s.MinZ + s.SizeZ - 1 };
            for (int k = 0; k < s.SizeX * s.SizeZ; k++) b.Cells.Add(k);
            return new Roof(b, RoofBlocks.FormOf(b, false, new[] { BuildingRoofs.PlotOf(s) }), wallTop);
        }

        /// <summary>A roof's ridge and surface, in (u along the ridge, v across it) as <see cref="RoofBlocks"/> works.</summary>
        public readonly struct Roof
        {
            public Roof(RoofBlocks.Block block, RoofBlocks.Form form, float wallTop)
            {
                Block = block;
                Form = form;
                WallTop = wallTop;
                AlongX = block.Width >= block.Depth;
                Lo = AlongX ? block.MinX : block.MinZ;
                Hi = (AlongX ? block.MaxX : block.MaxZ) + 1;
                V = ((AlongX ? block.MinZ : block.MinX) + (AlongX ? block.MaxZ : block.MaxX) + 1) * 0.5f;
            }

            public RoofBlocks.Block Block { get; }
            public RoofBlocks.Form Form { get; }
            public float WallTop { get; }
            public bool AlongX { get; }

            /// <summary>The wall lines at the ridge's two ends (the overhang left out).</summary>
            public float Lo { get; }
            public float Hi { get; }

            /// <summary>The ridge line across.</summary>
            public float V { get; }

            public float Mid => (Lo + Hi) * 0.5f;
            public float Top => WallTop + Form.Rise;
            public Vector3 Along => AlongX ? Vector3.right : Vector3.forward;
            public Vector3 Across => AlongX ? Vector3.forward : Vector3.right;

            public float U(Vector3 p) => AlongX ? p.x : p.z;

            public Vector3 Point(float u, float y) => AlongX ? new Vector3(u, y, V) : new Vector3(V, y, u);

            /// <summary>The roof's top over <paramref name="p"/> (<see cref="RoofBlocks.TopAt"/>), lifted to the walls.</summary>
            public float TopAt(Vector3 p) => RoofBlocks.TopAt(Block, Form, p.x, p.z) - Form.Eave + WallTop;
        }

        /// <summary>Whether a piece is small enough that it is not drawn past <see cref="HouseKit.WallDressingMaxViewSize"/>:
        /// the signs, windows, doors and string courses; a portico, an arcade, steps, stalls and a porch still read.</summary>
        public static bool IsSmall(string key) =>
            key == SignAnvil || key == SignHealer || key == SignBook || key == SignBoard || key == BarredWindow
            || key == TallWindow || key == HeavyDoor || key == StoreyBand || key == ShopFront;
    }
}
