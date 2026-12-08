using System;
using System.Collections.Generic;
using SimWorld.Map.View;
using UnityEngine;
using UnityEngine.Rendering;

namespace SimWorldHost
{
    /// <summary>
    /// Firelight on the ground at night: a warm pool round each fire, campfire, stove, furnace, bloomery,
    /// smithy and wood-fired generator that is burning. By day the sun drowns it, as it does a real fire; from
    /// dusk it shows, and at night it is what you see a village by. It flickers, as firelight does.
    ///
    /// <para/>A pool drawn flat on the ground that brightens what is under it, so it costs one instanced draw
    /// and no real lights (a URP point light per hearth would cost far more across a town). The shader pulls the
    /// pool toward the camera in depth only, which under the orthographic camera does not move it on screen, so
    /// it also lights what lies low on the ground: a floor, a rug, filth, a pawn's feet. Taller things stand
    /// dark against the lit floor, which reads as their shadow. The first version sat at a fixed height and a
    /// floor (drawn above it) hid it, so a stove on a hall's floor threw no light at all (DougPC, 2026-12-08).
    /// The electric heater is left out: it does not throw firelight.
    /// </summary>
    public sealed class NightGlow : IDisposable
    {
        public const string ShaderName = "SimWorld/NightGlow";
        public const float Height = 0.03f;

        public static readonly int StrengthId = Shader.PropertyToID("_SimGlowStrength");

        private readonly Dictionary<int, List<Vector4>> _byChunk = new Dictionary<int, List<Vector4>>();
        private Matrix4x4[] _matrices = new Matrix4x4[64];
        private int _count;
        private bool _dirty;
        private Mesh _quad;
        private Material _material;

        /// <summary>The radius, in cells, of the light a thing throws on the ground, or 0 if it throws none.</summary>
        public static float RadiusFor(string defName)
        {
            switch (defName)
            {
                // An open fire lights the ground usefully for five or six metres round it; a forge's mouth and a
                // stove's door less, a generator's firebox least.
                case "Campfire": return 6f;
                case "Fire": return 5f;
                case "SmeltingFurnace":
                case "Bloomery":
                case "Smithy": return 4f;
                case "FueledStove": return 3f;
                case "WoodFiredGenerator": return 2.5f;
                default: return 0f;
            }
        }

        /// <summary>Whether <paramref name="t"/> is burning now: out of fuel or switched off, it is dark.</summary>
        public static bool Burning(in ThingView t)
        {
            if (t.SwitchedOn == false) return false;
            if (t.BurnsFuel && t.FuelFraction <= 0f) return false;
            return true;
        }

        /// <summary>
        /// How dark it is, 0 by day to 1 at night, from the light <see cref="TimeOfDay"/> gives the hour. Off
        /// (or with no clock) the hour is the baseline afternoon, so the glow is 0 and the look is unchanged.
        /// </summary>
        public static float Darkness(TimeOfDay time)
        {
            if (time == null) return 0f;
            return DarknessAt(time.Hour);
        }

        public static float DarknessAt(float hour)
        {
            float intensity = TimeOfDay.LightAt(hour, 50f, 0f).Intensity;
            return Mathf.Clamp01((0.85f - intensity) / 0.55f);
        }

        public void ChunkChanged(MapViewChunk chunk)
        {
            List<Vector4> list = null;
            IReadOnlyList<ThingView> things = chunk.Things;
            for (int i = 0; i < things.Count; i++)
            {
                ThingView t = things[i];
                float r = RadiusFor(t.DefName);
                if (r <= 0f || !Burning(t)) continue;
                float cx = t.OccupiedMin.x + Mathf.Max(1, t.OccupiedSize.x) * 0.5f;
                float cz = t.OccupiedMin.z + Mathf.Max(1, t.OccupiedSize.z) * 0.5f;
                if (t.DefName == "Fire") { cx = t.Position.x + 0.5f; cz = t.Position.z + 0.5f; }
                if (list == null) list = new List<Vector4>();
                list.Add(Source(cx, cz, r, t.ThingId));
            }
            SetChunkSources(chunk.Index, list);
        }

        /// <summary>A light source: centre (x, z), radius in cells, and the thing id that sets its flicker beat.</summary>
        public static Vector4 Source(float x, float z, float radius, int thingId) => new Vector4(x, z, radius, thingId);

        /// <summary>Chunk <paramref name="index"/>'s burning sources, or none (null or empty).</summary>
        public void SetChunkSources(int index, List<Vector4> sources)
        {
            if (sources == null || sources.Count == 0) { if (_byChunk.Remove(index)) _dirty = true; }
            else { _byChunk[index] = sources; _dirty = true; }
        }

        /// <summary>How many pools the next draw puts down: one per burning source on the map.</summary>
        public int InstanceCount
        {
            get
            {
                if (_dirty) Rebuild();
                return _count;
            }
        }

        /// <summary>Pool <paramref name="i"/>'s matrix, as drawn; for tests.</summary>
        public Matrix4x4 InstanceMatrix(int i)
        {
            if (_dirty) Rebuild();
            return _matrices[i];
        }

        public void Clear()
        {
            _byChunk.Clear();
            _count = 0;
            _dirty = false;
        }

        public void Draw(Camera cam, float darkness)
        {
            Shader.SetGlobalFloat(StrengthId, darkness);
            if (darkness <= 0.01f) return;
            if (_dirty) Rebuild();
            if (_count == 0 || !EnsureResources()) return;

            var rp = new RenderParams(_material)
            {
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false,
                worldBounds = new Bounds(Vector3.zero, new Vector3(1e5f, 10f, 1e5f)),
            };
            for (int start = 0; start < _count; start += 1023)
                Graphics.RenderMeshInstanced(rp, _quad, 0, _matrices, Math.Min(1023, _count - start), start);
        }

        private void Rebuild()
        {
            _dirty = false;
            _count = 0;
            foreach (List<Vector4> list in _byChunk.Values) _count += list.Count;
            if (_matrices.Length < _count) _matrices = new Matrix4x4[Mathf.NextPowerOfTwo(_count)];
            int i = 0;
            foreach (List<Vector4> list in _byChunk.Values)
                foreach (Vector4 g in list)
                {
                    // The quad is 1 across, so the x and z scale is the pool's width. A flat quad never uses its y
                    // scale, so that carries the flicker phase, from the thing id: each fire on its own beat.
                    float phase = (Mathf.Abs(g.w) * 0.6180339f) % 1f;
                    _matrices[i++] = Matrix4x4.TRS(new Vector3(g.x, Height, g.y), Quaternion.identity,
                        new Vector3(g.z * 2f, 1f + phase, g.z * 2f));
                }
        }

        private bool EnsureResources()
        {
            if (_material != null && _quad != null) return true;
            Shader shader = Shader.Find(ShaderName);
            if (shader == null) return false;
            _material = new Material(shader) { name = "SimWorld/NightGlow (runtime)", enableInstancing = true };
            _quad = BuildQuad();
            return true;
        }

        /// <summary>A flat quad one unit across, centred on the origin, facing up.</summary>
        public static Mesh BuildQuad()
        {
            var mesh = new Mesh { name = "SimWorld/GlowQuad" };
            mesh.vertices = new[]
            {
                new Vector3(-0.5f, 0f, -0.5f), new Vector3(0.5f, 0f, -0.5f),
                new Vector3(-0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, 0.5f),
            };
            mesh.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) };
            mesh.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
            mesh.triangles = new[] { 0, 2, 1, 1, 2, 3 };
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);
            return mesh;
        }

        public void Dispose()
        {
            DestroySafely(_material);
            DestroySafely(_quad);
            _material = null;
            _quad = null;
        }

        private static void DestroySafely(UnityEngine.Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(o);
            else UnityEngine.Object.DestroyImmediate(o);
        }
    }
}
