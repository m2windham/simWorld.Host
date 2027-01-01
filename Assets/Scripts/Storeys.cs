using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace SimWorldHost
{
    /// <summary>
    /// How tall a building stands on the street: its walls and roof raised by the floors it has. The sim is one level;
    /// a public building (<see cref="SimWorld.Map.View.BuildingView.Storeys"/>) and a dense home
    /// (<see cref="SimWorld.Map.View.DwellingView.Storeys"/>: a shop house and a terrace 2, a tenement 4, an apartment
    /// block 6) only say how many floors to draw.
    ///
    /// <para/><b>How a wall rises.</b> The ground floor is the wall model as it always was. Each floor above is the same
    /// model again, stacked on top of the one below and stretched to one <see cref="Step"/>, so a stone wall (0.89
    /// high) and a brick one (1.03) both close up with no gap and their tops keep the same distance under the eaves a
    /// one-storey wall keeps. A door stays one floor high: the wall goes on above it.
    ///
    /// <para/><b>How the roof rises.</b> The eaves lift by <see cref="Step"/> for every floor above the ground
    /// (<see cref="EaveFor"/>), and the roof sits on them as it does on a cottage.
    ///
    /// <para/>Pure functions of plots and matrices, so a test can build a tall wall without art or a map.
    /// </summary>
    public static class Storeys
    {
        /// <summary>One floor up. A storey of a real town house is about as high as a cell is wide.</summary>
        public const float Step = 1.0f;

        /// <summary>The most floors drawn, whatever the plan says: a guard, not a design number.</summary>
        public const int Most = 8;

        /// <summary>At the cutaway's pitch (<see cref="IsoCamera"/>, 30 degrees) a wall this many cells high hides this
        /// many cells behind it: 1 / tan 30.</summary>
        public const float HiddenPerHeight = 1.7320508f;

        public static int Clamp(int storeys) => Mathf.Clamp(storeys, 1, Most);

        /// <summary>How far the eaves of a building of <paramref name="storeys"/> floors stand above a cottage's.</summary>
        public static float Lift(int storeys) => (Clamp(storeys) - 1) * Step;

        /// <summary>Where the eaves of a building of <paramref name="storeys"/> floors sit.</summary>
        public static float EaveFor(int storeys) => RoofBlocks.EaveHeight + Lift(storeys);

        /// <summary>The floors at cell (<paramref name="x"/>, <paramref name="z"/>): the most of any plot holding it, 1
        /// outside every plot.</summary>
        public static int At(IReadOnlyList<RoofBlocks.Plot> plots, int x, int z)
        {
            int most = 1;
            if (plots == null) return most;
            for (int i = 0; i < plots.Count; i++)
            {
                RoofBlocks.Plot p = plots[i];
                if (p.Storeys <= most || x < p.MinX || z < p.MinZ || x >= p.MinX + p.Width || z >= p.MinZ + p.Depth) continue;
                most = Clamp(p.Storeys);
            }
            return most;
        }

        /// <summary>What the stacked walls depend on: every plot taller than one floor, where and how tall. When it
        /// changes the walls are drawn again.</summary>
        public static string KeyOf(IReadOnlyList<RoofBlocks.Plot> plots)
        {
            if (plots == null) return "";
            var sb = new StringBuilder();
            for (int i = 0; i < plots.Count; i++)
            {
                RoofBlocks.Plot p = plots[i];
                if (p.Storeys <= 1) continue;
                sb.Append(p.MinX).Append(',').Append(p.MinZ).Append(' ').Append(p.Width).Append('x').Append(p.Depth)
                    .Append(' ').Append(Clamp(p.Storeys)).Append(';');
            }
            return sb.ToString();
        }

        /// <summary>Whether a thing of <paramref name="defName"/> is stacked as a wall: a built wall of any kind (not its
        /// frame or blueprint, which carry their own prefix).</summary>
        public static bool IsWall(string defName) =>
            defName != null && defName.StartsWith("Wall", System.StringComparison.Ordinal);

        /// <summary>Whether a thing of <paramref name="defName"/> is a door, which stays one floor high with wall above it.</summary>
        public static bool IsDoor(string defName) => defName == "Door";

        /// <summary>
        /// Floor <paramref name="k"/> (1 the first floor up) of a wall whose ground floor is drawn at
        /// <paramref name="ground"/> (standing on y 0) and whose model's top stands at <paramref name="modelTop"/>: the
        /// same model stretched to one <see cref="Step"/> and set on top of the floor below, so floor 1 starts where the
        /// ground floor's model ends.
        /// </summary>
        public static Matrix4x4 Floor(Matrix4x4 ground, float modelTop, int k)
        {
            float top = Mathf.Clamp(modelTop, 0.5f, 1.5f);
            float y0 = top + (k - 1) * Step;
            return Matrix4x4.Translate(new Vector3(0f, y0, 0f)) * Matrix4x4.Scale(new Vector3(1f, Step / top, 1f)) * ground;
        }

        /// <summary>The top of the wall stacked to <paramref name="storeys"/> floors, for a model
        /// <paramref name="modelTop"/> high: as far under <see cref="EaveFor"/> as the model stands under a cottage's
        /// eaves.</summary>
        public static float WallTop(float modelTop, int storeys) => Mathf.Clamp(modelTop, 0.5f, 1.5f) + Lift(storeys);

        /// <summary>Every floor above the ground of a wall <paramref name="storeys"/> high, into
        /// <paramref name="into"/>.</summary>
        public static void AddFloors(Matrix4x4 ground, float modelTop, int storeys, List<Matrix4x4> into)
        {
            int n = Clamp(storeys);
            for (int k = 1; k < n; k++) into.Add(Floor(ground, modelTop, k));
        }

        /// <summary>Whether a piece drawn at <paramref name="m"/> stands on an upper floor (its origin a floor up).</summary>
        public static bool IsUpper(Matrix4x4 m) => IsUpperAt(m.m13);

        /// <summary>
        /// Whether a wall piece at <paramref name="at"/> is cut away for the selected cell <paramref name="focus"/>:
        /// between the iso camera and the cell's centre, in front of it by up to <paramref name="depth"/> cells along the
        /// view and within <paramref name="halfWidth"/> of the line of sight (<see cref="MapRenderer.CutsAway"/>'s rule,
        /// which passes its own numbers), reaching further back the higher the piece stands, since a tall wall hides more
        /// of the floor behind it. On the ground it is exactly the ground rule.
        /// </summary>
        public static bool CutsAway(Vector3 at, Vector2Int focus, float depth, float halfWidth)
        {
            float dx = focus.x + 0.5f - at.x, dz = focus.y + 0.5f - at.z;
            const float inv = 0.70710678f;
            float along = (dx + dz) * inv;
            float side = (dx - dz) * inv;
            float reach = depth + (IsUpperAt(at.y) ? at.y * HiddenPerHeight : 0f);
            return along > 0f && along <= reach && side >= -halfWidth && side <= halfWidth;
        }

        /// <summary>Where a cut-away piece goes: far under the ground and a speck, so it draws nothing a player sees and
        /// its matrix stays invertible.</summary>
        public static Matrix4x4 Hidden(Matrix4x4 m)
        {
            Vector4 at = m.GetColumn(3);
            return Matrix4x4.TRS(new Vector3(at.x, -50f, at.z), Quaternion.identity, Vector3.one * 1e-3f);
        }

        /// <summary>
        /// A wall piece drawn at <paramref name="m"/> with the cutaway on at <paramref name="focus"/>: a ground-floor
        /// piece in front of it lowered to a stub by <paramref name="squash"/>, an upper floor in front of it taken away
        /// (squashed, it would hang as a stub in mid-air); anything else as it was.
        /// </summary>
        public static Matrix4x4 Cut(Matrix4x4 m, Vector2Int focus, Matrix4x4 squash, float depth, float halfWidth)
        {
            if (!CutsAway(m.GetColumn(3), focus, depth, halfWidth)) return m;
            return IsUpper(m) ? Hidden(m) : squash * m;
        }

        private static bool IsUpperAt(float y) => y > Step * 0.5f;
    }
}
