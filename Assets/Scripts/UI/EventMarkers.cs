using System.Collections.Generic;
using SimWorld.God.View;
using SimWorld.Map;
using UnityEngine;
using UnityEngine.Rendering;

namespace SimWorldHost.UI
{
    /// <summary>One place to mark: a cell, whether it is the event's centre or a cell it touched, and the
    /// letter kind that picks its colour (null for a chronicle line).</summary>
    public readonly struct MarkSpot
    {
        public MarkSpot(Vector2Int cell, bool centre, string kind)
        {
            Cell = cell;
            Centre = centre;
            Kind = kind;
        }

        public Vector2Int Cell { get; }
        public bool Centre { get; }
        public string Kind { get; }
    }

    /// <summary>
    /// Short-lived marks on the open settlement where something recently happened
    /// (<see cref="GodViewSnapshot.RecentEvents"/>): a raised, pulsing diamond over the event's centre and a
    /// flat tile on each cell it touched — where each structure fell in a quake, where raiders came in. The
    /// playtest watched "128 structures come down" with nothing on the map to show where.
    ///
    /// <para/><b>Short-lived.</b> A mark shows for <see cref="LifeSeconds"/> seconds of the game running from when
    /// it was first seen, and only for events from the last <see cref="MaxAgeTicks"/> of game time, so a load does
    /// not light up last month. The seconds are real ones, so a mark lasts as long to the eye at any speed, but they
    /// count only while the world is running (<see cref="RunClock"/>): a player who pauses on a quake to look round
    /// finds its marks still there when they unpause (UX review, 2026-12-22; they aged away under the pause before).
    /// Coloured by letter kind with the letter cards' stripe swatches.
    ///
    /// <para/>A component of its own beside <see cref="DesignationOverlay"/>, drawn the same way (instanced
    /// URP Unlit quads, installed after scene load, not on a device-less player), so <c>MapRenderer.cs</c> is
    /// untouched.
    /// </summary>
    public sealed class EventMarkers : MonoBehaviour
    {
        public const float LifeSeconds = 45f;
        public const int MaxAgeTicks = 2 * 60000;
        public const float PollSeconds = 0.5f;
        public const float CentreHeight = 2.2f;
        public const float CellHeight = 0.07f;

        // Keyed by the event itself, not a string built per poll; pruned once an event is past MaxAgeTicks.
        private readonly Dictionary<(int tick, string label), float> _firstSeen = new Dictionary<(int tick, string label), float>();
        private readonly List<(int tick, string label)> _expired = new List<(int tick, string label)>();
        private readonly List<MarkSpot> _spots = new List<MarkSpot>();
        private readonly Dictionary<Color, Batch> _batches = new Dictionary<Color, Batch>();
        private Mesh _mesh;
        private Shader _unlit;
        private float _nextPoll;
        private float _runClock;
        private float _lastPollAt = float.NaN;
        private int _lastTick = int.MinValue;

        /// <summary>The spots marked now.</summary>
        public IReadOnlyList<MarkSpot> Spots => _spots;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            if (FindAnyObjectByType<EventMarkers>() != null) return;
            new GameObject("EventMarkers").AddComponent<EventMarkers>();
        }

        /// <summary>
        /// The spots for one event on <paramref name="markTile"/>, if that is the open settlement: its centre
        /// cell, then each touched cell other than the centre. Nothing for an event elsewhere or with no cell.
        /// </summary>
        public static void AddSpots(int focusedTile, int markTile, IntVec3? centre, IReadOnlyList<IntVec3> affected,
            string kind, List<MarkSpot> into)
        {
            if (markTile != focusedTile) return;
            if (centre.HasValue) into.Add(new MarkSpot(new Vector2Int(centre.Value.x, centre.Value.z), true, kind));
            if (affected == null) return;
            foreach (IntVec3 c in affected)
            {
                if (centre.HasValue && c.x == centre.Value.x && c.z == centre.Value.z) continue;
                into.Add(new MarkSpot(new Vector2Int(c.x, c.z), false, kind));
            }
        }

        /// <summary>Whether an event of <paramref name="tick"/>, first seen at <paramref name="firstSeen"/>, is
        /// still marked at <paramref name="now"/> (the marks' clock, <see cref="RunClock"/>) and game tick <paramref name="nowTick"/>.</summary>
        public static bool Live(int tick, int nowTick, float firstSeen, float now)
        {
            return nowTick - tick <= MaxAgeTicks && now - firstSeen <= LifeSeconds;
        }

        /// <summary>
        /// The marks' clock: <paramref name="clock"/> moved on by the <paramref name="realSeconds"/> since the last poll
        /// only if the game ran in them, which is to say its tick moved forward from <paramref name="lastTick"/> to
        /// <paramref name="nowTick"/>. Paused, stalled, or at the first poll (no last tick), it stands still; a load
        /// that takes the tick back does not move it either.
        /// </summary>
        public static float RunClock(float clock, float realSeconds, int lastTick, int nowTick)
        {
            if (lastTick == int.MinValue || nowTick <= lastTick || realSeconds <= 0f) return clock;
            return clock + realSeconds;
        }

        /// <summary>Re-reads the recent events and rebuilds <see cref="Spots"/>. <paramref name="now"/> is the marks'
        /// clock (<see cref="RunClock"/>, seconds of the game running); public so a test can step it.</summary>
        public void Poll(float now) => Poll(now, UiShell.LatestSnapshot ?? GodViewSnapshot.Capture());

        /// <summary><see cref="Poll(float)"/> on <paramref name="god"/>: the shell's own capture, so the
        /// markers do not take a second one beside it.</summary>
        public void Poll(float now, GodViewSnapshot god)
        {
            _spots.Clear();
            if (!god.ContentLoaded || !god.FocusedSettlementTile.HasValue) return;
            int tile = god.FocusedSettlementTile.Value;

            _expired.Clear();
            foreach (KeyValuePair<(int tick, string label), float> kv in _firstSeen)
            {
                if (god.TicksGame - kv.Key.tick > MaxAgeTicks) _expired.Add(kv.Key);
            }
            for (int i = 0; i < _expired.Count; i++) _firstSeen.Remove(_expired[i]);

            foreach (EventMark mark in GodViewSnapshot.RecentEvents())
            {
                var key = (mark.Tick, mark.Label);
                if (!_firstSeen.TryGetValue(key, out float seen))
                {
                    seen = now;
                    _firstSeen[key] = seen;
                }
                if (!Live(mark.Tick, god.TicksGame, seen, now)) continue;
                EventLocationView where = mark.Location;
                AddSpots(tile, where.Tile, where.Cell, where.AffectedCells, mark.LetterDefName, _spots);
            }

            AddAlertSpots(tile, god.Alerts, _spots);
        }

        /// <summary>
        /// A mark on each place an alert up on <paramref name="focusedTile"/> points at (<see cref="AlertView.Cells"/>):
        /// the middle of the edge a sighted war party will come in by, in the threat colour, for as long as the alert
        /// is up rather than <see cref="LifeSeconds"/>. A real town's lookouts kept pointing until the band came.
        /// </summary>
        public static void AddAlertSpots(int focusedTile, IReadOnlyList<AlertView> alerts, List<MarkSpot> into)
        {
            if (alerts == null) return;
            foreach (AlertView alert in alerts)
            {
                if (alert.SettlementTile != focusedTile || alert.Cells == null) continue;
                foreach (IntVec3 c in alert.Cells) into.Add(new MarkSpot(new Vector2Int(c.x, c.z), true, AlertMarkKind));
            }
        }

        /// <summary>The letter kind whose colour an alert's place is marked in: a threat's.</summary>
        public const string AlertMarkKind = "ThreatBig";

        private void Update()
        {
            float now = Time.unscaledTime;
            if (now >= _nextPoll)
            {
                _nextPoll = now + PollSeconds;
                GodViewSnapshot god = UiShell.LatestSnapshot ?? GodViewSnapshot.Capture();
                float since = float.IsNaN(_lastPollAt) ? 0f : now - _lastPollAt;
                _runClock = RunClock(_runClock, since, _lastTick, god.TicksGame);
                _lastPollAt = now;
                _lastTick = god.TicksGame;
                Poll(_runClock, god);
                Rebuild();
            }
            if (MapOverlays.Hidden || _spots.Count == 0) return;
            if (_mesh == null && !Create()) return;

            // A slow pulse on the centres, so a new mark catches the eye without a particle system.
            float pulse = 1f + 0.18f * Mathf.Sin(now * 4f);
            foreach (Batch b in _batches.Values)
            {
                b.Pulsed.Clear();
                foreach (Matrix4x4 m in b.Centres) b.Pulsed.Add(m * Matrix4x4.Scale(new Vector3(pulse, 1f, pulse)));
                var rp = new RenderParams(b.Material) { shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false };
                if (b.Pulsed.Count > 0) Graphics.RenderMeshInstanced(rp, _mesh, 0, b.Pulsed);
                if (b.Cells.Count > 0) Graphics.RenderMeshInstanced(rp, _mesh, 0, b.Cells);
            }
        }

        private void Rebuild()
        {
            foreach (Batch b in _batches.Values)
            {
                b.Centres.Clear();
                b.Cells.Clear();
            }
            if (_spots.Count == 0) return;
            if (_mesh == null && !Create()) return;

            Quaternion diamond = Quaternion.Euler(0f, 45f, 0f);
            foreach (MarkSpot s in _spots)
            {
                Batch b = BatchFor(LettersPanel.StripeColour(s.Kind, false));
                if (s.Centre)
                {
                    b.Centres.Add(Matrix4x4.TRS(new Vector3(s.Cell.x + 0.5f, CentreHeight, s.Cell.y + 0.5f), diamond, new Vector3(1.1f, 1f, 1.1f)));
                }
                else
                {
                    b.Cells.Add(Matrix4x4.TRS(new Vector3(s.Cell.x + 0.5f, CellHeight, s.Cell.y + 0.5f), Quaternion.identity, new Vector3(0.8f, 1f, 0.8f)));
                }
            }
        }

        private Batch BatchFor(Color colour)
        {
            if (_batches.TryGetValue(colour, out Batch b)) return b;
            var m = new Material(_unlit) { name = "SimWorld/EventMarker", enableInstancing = true };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", colour);
            b = new Batch { Material = m };
            _batches[colour] = b;
            return b;
        }

        private bool Create()
        {
            _unlit = Shader.Find("Universal Render Pipeline/Unlit"); // not player text: a shader name or log line
            if (_unlit == null)
            {
                Debug.LogWarning("EventMarkers: no 'Universal Render Pipeline/Unlit' shader in this build; events are not marked."); // not player text: a shader name or log line
                enabled = false;
                return false;
            }
            _mesh = new Mesh { name = "EventMarker" };
            _mesh.SetVertices(new[]
            {
                new Vector3(-0.5f, 0f, -0.5f), new Vector3(-0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, -0.5f),
            });
            _mesh.SetNormals(new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up });
            _mesh.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
            _mesh.bounds = new Bounds(Vector3.zero, new Vector3(1.5f, 0.1f, 1.5f));
            return true;
        }

        private void OnDestroy()
        {
            if (_mesh != null) Destroy(_mesh);
            foreach (Batch b in _batches.Values) if (b.Material != null) Destroy(b.Material);
        }

        private sealed class Batch
        {
            public Material Material;
            public readonly List<Matrix4x4> Centres = new List<Matrix4x4>();
            public readonly List<Matrix4x4> Pulsed = new List<Matrix4x4>();
            public readonly List<Matrix4x4> Cells = new List<Matrix4x4>();
        }
    }
}
