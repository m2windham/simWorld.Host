using System.Collections.Generic;
using UnityEngine;

namespace SimWorldHost
{
    /// <summary>
    /// Houses put together from kit pieces: roof coverings (thatch, clay tile, slate) laid bay by bay over the
    /// pitched roofs <see cref="RoofBlocks"/> builds, a ridge cap along the top, the gable's end wall and edge
    /// boards, a chimney, and the wall dressing a finished house shows (windows, corner posts).
    ///
    /// <para/><b>Why a kit, and why over the roof that is already drawn.</b> One model per house cannot fit houses
    /// of every size, and cannot swap a roof when a town moves up an era. A kit can: the same few pieces cover a
    /// house of any length, and a house's style picks which pieces (<see cref="CoveringFor"/>). The procedural roof
    /// stays the body under them. It closes the gaps between bays, carries the eave's edge, is what
    /// <see cref="RoofBlocks.TopAt"/> answers a click against, and is what still draws when a kit piece has no art:
    /// a missing piece is skipped, so the kit can never leave a house roofless or turn it magenta.
    ///
    /// <para/><b>Real life is the blueprint.</b> Thatch over the plain constructed roof (a dormitory, a workshop);
    /// clay tile on a courtyard house; slate on the stone town house and on the brick terrace, as on the houses
    /// those are drawn from; a chimney once houses had hearths with flues (medieval on); timber corner posts on a
    /// timber-framed house; shuttered windows before glass was cheap and sash windows after; no window on a
    /// house's front, where its door is, and none on a hut or a pit house.
    ///
    /// <para/>Pieces live in <c>Resources/Kits/House</c>, built by simWorld.Model (<c>recipes/kit_house.py</c>),
    /// each in its own kit frame, which the placement here scales to fit. Pure placement functions, so a test can
    /// check where a piece lands without art or a map.
    /// </summary>
    public static class HouseKit
    {
        /// <summary>The Resources folder the pieces load from. Not <c>Models</c>: a piece is not a defName.</summary>
        public const string Folder = "Kits/House";

        public const string ThatchSlope = "Kit_Roof_Thatch_Slope";
        public const string ThatchRidge = "Kit_Roof_Thatch_Ridge";
        public const string TileSlope = "Kit_Roof_Tile_Slope";
        public const string TileRidge = "Kit_Roof_Tile_Ridge";
        public const string SlateSlope = "Kit_Roof_Slate_Slope";
        public const string SlateRidge = "Kit_Roof_Slate_Ridge";
        public const string Barge = "Kit_Roof_Barge";
        public const string GableDaub = "Kit_Roof_Gable_Daub";
        public const string GableStone = "Kit_Roof_Gable_Stone";
        public const string Chimney = "Kit_Chimney";
        public const string WindowShutter = "Kit_Wall_WindowShutter";
        public const string WindowSash = "Kit_Wall_WindowSash";
        public const string CornerPost = "Kit_Wall_CornerPost";

        /// <summary>Every piece, for loading.</summary>
        public static readonly string[] Pieces =
        {
            ThatchSlope, ThatchRidge, TileSlope, TileRidge, SlateSlope, SlateRidge, Barge, GableDaub, GableStone,
            Chimney, WindowShutter, WindowSash, CornerPost,
        };

        /// <summary>The kit chimney is this tall in its own frame; it is stretched so its top clears the ridge.</summary>
        public const float ChimneyModelHeight = 1.6f;

        /// <summary>How far a chimney's top stands above the ridge.</summary>
        public const float ChimneyClearance = 0.5f;

        /// <summary>Where a wall's outer face is, out from its cell's centre: the widest wall model's half width
        /// (<c>Wall_a</c>, 0.535 measured 2026-12-08). Dressing reaches 0.04 back into the wall, so a thinner wall
        /// (the stone walls, 0.5) shows no gap behind a window.</summary>
        public const float WallFace = 0.535f;

        /// <summary>Wall dressing is too small to read past this zoom; it is not drawn there.</summary>
        public const float WallDressingMaxViewSize = 40f;

        /// <summary>A roof covering: which pieces lay over a pitched roof, or none.</summary>
        public enum Covering
        {
            None,
            Thatch,
            Tile,
            Slate,
        }

        /// <summary>A house's windows.</summary>
        public enum WindowKind
        {
            None,
            Shutter,
            Sash,
        }

        /// <summary>
        /// The covering over a roof of house style <paramref name="style"/> (<see cref="RoofBlocks.Styles"/>; 0 for
        /// the roof def's own look). Only a gable takes one: a hip's corners, a flat deck and an earthen mound keep
        /// the procedural roof, and so does the hide hut, whose roof is skins over poles.
        /// </summary>
        public static Covering CoveringFor(int style, bool earthen)
        {
            if (earthen) return Covering.None;
            if (style == 0) return Covering.Thatch;
            switch (Dwelling(style))
            {
                case "House_Classical": return Covering.Tile;
                case "House_Medieval": return Covering.Slate;
                case "House_Industrial": return Covering.Slate;
                default: return Covering.None;
            }
        }

        /// <summary>Whether a house of <paramref name="style"/> has a chimney: hearths with flues, medieval on.</summary>
        public static bool ChimneyFor(int style)
        {
            string d = Dwelling(style);
            return d == "House_Medieval" || d == "House_Industrial";
        }

        /// <summary>The windows of a house of <paramref name="style"/>: none on a hut, shutters before glass was
        /// cheap, sashes in a brick terrace and after.</summary>
        public static WindowKind WindowsFor(int style)
        {
            switch (Dwelling(style))
            {
                case "House_Chalco":
                case "House_Classical":
                case "House_Medieval":
                    return WindowKind.Shutter;
                case "House_Industrial":
                case "House_Information":
                case "House_Exotic":
                    return WindowKind.Sash;
                default:
                    return WindowKind.None;
            }
        }

        /// <summary>A window on every this many wall cells. A Roman house faced its courtyard, not the street, so
        /// its outer walls had few.</summary>
        public static int WindowSpacing(int style) => Dwelling(style) == "House_Classical" ? 3 : 2;

        /// <summary>Corner posts on a timber-framed (medieval) house.</summary>
        public static bool CornerPostsFor(int style) => Dwelling(style) == "House_Medieval";

        private static string Dwelling(int style) =>
            style > 0 && style < RoofBlocks.Styles.Length ? RoofBlocks.Styles[style].Dwelling : null;

        public static string SlopeOf(Covering c) =>
            c == Covering.Thatch ? ThatchSlope : c == Covering.Tile ? TileSlope : c == Covering.Slate ? SlateSlope : null;

        public static string RidgeOf(Covering c) =>
            c == Covering.Thatch ? ThatchRidge : c == Covering.Tile ? TileRidge : c == Covering.Slate ? SlateRidge : null;

        /// <summary>Thatch wraps round the verge; tile and slate end at a board.</summary>
        public static bool HasBarge(Covering c) => c == Covering.Tile || c == Covering.Slate;

        /// <summary>A timber-framed gable under thatch and on a medieval house; masonry under tile and the terrace's
        /// slate, and on every public building under tile or slate (a church or a guildhall is stone to the ridge).</summary>
        public static string GableOf(Covering c, int style, bool isPublic = false) =>
            c == Covering.None ? null
            : c == Covering.Thatch || (!isPublic && Dwelling(style) == "House_Medieval") ? GableDaub : GableStone;

        /// <summary>One piece to draw: its key (a piece name) and where.</summary>
        public readonly struct Placed
        {
            public Placed(string key, Matrix4x4 matrix)
            {
                Key = key;
                Matrix = matrix;
            }

            public string Key { get; }
            public Matrix4x4 Matrix { get; }
        }

        /// <summary>
        /// The pieces over block <paramref name="b"/>'s roof, drawn in form <paramref name="f"/>, under house style
        /// <paramref name="style"/>: nothing unless it is a rectangular gable with a covering. Each slope is laid in
        /// bays about a cell long along the ridge and in courses about a cell long up the slope, so a piece is never
        /// stretched far from its own proportions; a ridge cap per bay; the gable's end wall at both ends, under the
        /// slopes; and, for tile and slate, an edge board up both verges. Uses the same frame as
        /// <see cref="RoofBlocks"/>' pitched roof, so a covering lies on the surface <see cref="RoofBlocks.TopAt"/> answers.
        /// Over a public building (<paramref name="isPublic"/>) no house chimney: its stacks are the building kit's.
        /// </summary>
        public static void PlaceRoof(RoofBlocks.Block b, RoofBlocks.Form f, int style, bool earthen, List<Placed> into,
            bool isPublic = false)
        {
            Covering c = CoveringFor(style, earthen);
            if (c == Covering.None || f.Slab || f.Hip || f.Rise <= 0f || !b.IsRectangle) return;

            bool alongX = b.Width >= b.Depth;
            float u0 = (alongX ? b.MinX : b.MinZ) - RoofBlocks.Overhang;
            float u1 = (alongX ? b.MaxX : b.MaxZ) + 1 + RoofBlocks.Overhang;
            float v0 = (alongX ? b.MinZ : b.MinX) - RoofBlocks.Overhang;
            float v1 = (alongX ? b.MaxZ : b.MaxX) + 1 + RoofBlocks.Overhang;
            float vc = (v0 + v1) * 0.5f;
            float half = (v1 - v0) * 0.5f;
            float e = f.Eave, top = f.Eave + f.Rise;

            Vector3 P(float u, float y, float w) => alongX ? new Vector3(u, y, w) : new Vector3(w, y, u);
            Vector3 along = P(1f, 0f, 0f), across = P(0f, 0f, 1f);

            int bays = Mathf.Max(1, Mathf.RoundToInt(u1 - u0));
            float bay = (u1 - u0) / bays;
            string slope = SlopeOf(c), ridge = RidgeOf(c);

            for (int side = 0; side < 2; side++)
            {
                float eaveV = side == 0 ? v0 : v1;
                Vector3 up = P(0f, f.Rise, vc - eaveV);            // eave to ridge
                Vector3 normal = Vector3.Cross(along, up).normalized;
                if (normal.y < 0f) normal = -normal;
                int courses = Mathf.Max(1, Mathf.RoundToInt(up.magnitude));
                for (int i = 0; i < bays; i++)
                {
                    for (int j = 0; j < courses; j++)
                    {
                        Vector3 origin = P(u0 + (i + 0.5f) * bay, e, eaveV) + up * ((float)j / courses);
                        into.Add(new Placed(slope, Frame(along * bay, normal, up / courses, origin)));
                    }
                }
                if (HasBarge(c))
                {
                    const float inset = 0.045f;
                    into.Add(new Placed(Barge, Frame(along, normal, up, P(u0 + inset, e, eaveV))));
                    into.Add(new Placed(Barge, Frame(along, normal, up, P(u1 - inset, e, eaveV))));
                }
            }

            for (int i = 0; i < bays; i++)
                into.Add(new Placed(ridge, Frame(along * bay, Vector3.up, across, P(u0 + (i + 0.5f) * bay, top, vc))));

            // The end wall, just outside the roof's own gable triangle and tucked under the slopes.
            string gable = GableOf(c, style, isPublic);
            float hb = half - 0.15f;
            float h = f.Rise * hb / half - 0.04f;
            if (gable != null && hb > 0f && h > 0f)
            {
                into.Add(new Placed(gable, Frame(across * (2f * hb), Vector3.up * h, along, P(u0 - 0.02f, e, vc))));
                into.Add(new Placed(gable, Frame(across * (2f * hb), Vector3.up * h, along, P(u1 + 0.02f, e, vc))));
            }

            if (!isPublic && ChimneyFor(style))
            {
                // On the ridge a quarter of the way along, as a stack rising from a hearth against the end wall.
                float baseY = e - 0.05f;
                float scaleY = (top + ChimneyClearance - baseY) / ChimneyModelHeight;
                Vector3 at = P(u0 + RoofBlocks.Overhang + 0.25f * (u1 - u0 - 2f * RoofBlocks.Overhang), baseY, vc);
                into.Add(new Placed(Chimney, Matrix4x4.TRS(at, Quaternion.identity, new Vector3(1f, scaleY, 1f))));
            }
        }

        /// <summary>
        /// The dressing on the walls of a house plot <paramref name="p"/> whose roof is laid (so its walls stand):
        /// windows along the back and both sides, never on the front, where the door is, nor at a corner; and corner
        /// posts where the style has them. Walls are the plot's edge cells; a window sits on a wall's outer face
        /// (<see cref="WallFace"/>) and stands on the ground, as the wall does, and again on every floor above
        /// (<see cref="Storeys"/>), where the corner posts reach up too. A side shared with the next home of a row
        /// (<paramref name="sharedLow"/>: the low-x side; <paramref name="sharedHigh"/>: the high-x side) is a party wall
        /// and has no window. Nothing on a public building, which the building kit dresses.
        /// </summary>
        public static void PlaceWalls(RoofBlocks.Plot p, List<Placed> into, bool sharedLow = false, bool sharedHigh = false)
        {
            if (p.IsPublic) return;
            int floors = SimWorldHost.Storeys.Clamp(p.Storeys);
            WindowKind w = WindowsFor(p.Style);
            if (w != WindowKind.None && p.Width >= 3 && p.Depth >= 3)
            {
                string key = w == WindowKind.Sash ? WindowSash : WindowShutter;
                int every = WindowSpacing(p.Style);
                int x0 = p.MinX, x1 = p.MinX + p.Width - 1, z0 = p.MinZ, z1 = p.MinZ + p.Depth - 1;
                for (int k = 0; k < floors; k++)
                {
                    float y = k * SimWorldHost.Storeys.Step;
                    // The back is the edge opposite the front.
                    if (p.FrontNorth) Row(key, every, x0, x1, z0, true, new Vector3(0f, 0f, -1f), y, into);
                    else Row(key, every, x0, x1, z1, true, new Vector3(0f, 0f, 1f), y, into);
                    if (!sharedLow) Row(key, every, z0, z1, x0, false, new Vector3(-1f, 0f, 0f), y, into);
                    if (!sharedHigh) Row(key, every, z0, z1, x1, false, new Vector3(1f, 0f, 0f), y, into);
                }
            }

            if (CornerPostsFor(p.Style))
            {
                float ax = p.MinX + 0.5f - WallFace, bx = p.MinX + p.Width - 0.5f + WallFace;
                float az = p.MinZ + 0.5f - WallFace, bz = p.MinZ + p.Depth - 0.5f + WallFace;
                var tall = new Vector3(1f, SimWorldHost.Storeys.EaveFor(floors) / RoofBlocks.EaveHeight, 1f);
                into.Add(new Placed(CornerPost, Matrix4x4.TRS(new Vector3(ax, 0f, az), Quaternion.identity, tall)));
                into.Add(new Placed(CornerPost, Matrix4x4.TRS(new Vector3(bx, 0f, az), Quaternion.identity, tall)));
                into.Add(new Placed(CornerPost, Matrix4x4.TRS(new Vector3(ax, 0f, bz), Quaternion.identity, tall)));
                into.Add(new Placed(CornerPost, Matrix4x4.TRS(new Vector3(bx, 0f, bz), Quaternion.identity, tall)));
            }
        }

        /// <summary>Whether the low-x (<paramref name="low"/>) or high-x side of plot <paramref name="p"/> is shared
        /// with another home in <paramref name="plots"/>: one whose plot touches or overlaps that side along the depth
        /// both share, as the units of a terrace or a tenement block do.</summary>
        public static bool SharesSide(RoofBlocks.Plot p, IReadOnlyList<RoofBlocks.Plot> plots, bool low)
        {
            if (plots == null) return false;
            int edge = low ? p.MinX : p.MinX + p.Width - 1;
            for (int i = 0; i < plots.Count; i++)
            {
                RoofBlocks.Plot o = plots[i];
                if (o.IsPublic || (o.MinX == p.MinX && o.MinZ == p.MinZ && o.Width == p.Width && o.Depth == p.Depth)) continue;
                if (o.MinZ > p.MinZ + p.Depth - 1 || o.MinZ + o.Depth - 1 < p.MinZ) continue;
                int oLo = o.MinX, oHi = o.MinX + o.Width - 1;
                bool touches = low ? oHi == edge || oHi == edge - 1 : oLo == edge || oLo == edge + 1;
                bool beside = low ? oLo < edge : oHi > edge;
                if (touches && beside) return true;
            }
            return false;
        }

        /// <summary>Windows along one wall, cells <paramref name="a"/>..<paramref name="b"/> on line
        /// <paramref name="line"/>, corners left bare, spaced <paramref name="every"/> and centred on the wall.</summary>
        private static void Row(string key, int every, int a, int b, int line, bool alongX, Vector3 outward, float y,
            List<Placed> into)
        {
            int inner = b - a - 1; // cells between the corners
            if (inner < 1) return;
            int count = (inner - 1) / every + 1;
            int span = (count - 1) * every;
            int first = a + 1 + (inner - 1 - span) / 2;
            Vector3 tangent = alongX ? Vector3.right : Vector3.forward;
            for (int k = 0; k < count; k++)
            {
                int c = first + k * every;
                Vector3 centre = alongX ? new Vector3(c + 0.5f, y, line + 0.5f) : new Vector3(line + 0.5f, y, c + 0.5f);
                into.Add(new Placed(key, Frame(tangent, Vector3.up, outward, centre + outward * WallFace)));
            }
        }

        /// <summary>A placement with these three axes and origin; when they make a mirror (a negative
        /// determinant) the first axis is turned round, which every piece, being symmetric in x, does not show.</summary>
        public static Matrix4x4 Frame(Vector3 x, Vector3 y, Vector3 z, Vector3 origin)
        {
            if (Vector3.Dot(Vector3.Cross(x, y), z) < 0f) x = -x;
            var m = new Matrix4x4();
            m.SetColumn(0, new Vector4(x.x, x.y, x.z, 0f));
            m.SetColumn(1, new Vector4(y.x, y.y, y.z, 0f));
            m.SetColumn(2, new Vector4(z.x, z.y, z.z, 0f));
            m.SetColumn(3, new Vector4(origin.x, origin.y, origin.z, 1f));
            return m;
        }

        /// <summary>Whether a piece is wall dressing, which stands on the ground and comes down with the walls in
        /// the cutaway.</summary>
        public static bool IsWallDressing(string key) => key == WindowShutter || key == WindowSash || key == CornerPost;
    }
}
