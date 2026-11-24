using System.Collections.Generic;
using SimWorld.Map.View;
using UnityEngine;
using UnityEngine.EventSystems;

namespace SimWorldHost
{
    /// <summary>
    /// The fixed isometric camera of <c>docs/host/rendering-method.md</c>. It pans and it zooms; it never
    /// rotates, and that is a load-bearing guarantee rather than a missing feature — back faces and hidden
    /// geometry can be culled at author time and walls can be facades precisely because no viewer will ever
    /// see round them. The rotation is written once, in <see cref="Apply"/>, and nothing else assigns it.
    ///
    /// <para/><b>The game opens on the settlement, not the map.</b> The player is making decisions about
    /// this settlement (CLAUDE.md section 9: every visual element answers a question the player is asking),
    /// so <see cref="AutoFrameOnce"/> and <see cref="ReframeOnSettlement"/> centre on the settlers at the
    /// Region band instead of fitting the whole map, which on a 200x200 map is a tiny diamond in a brown
    /// plane. Only when there are no settlers does it fall back to the old whole-map fit.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Camera))]
    public sealed class IsoCamera : MonoBehaviour
    {
        /// <summary>Named zoom levels, in <see cref="ViewSize"/> order.</summary>
        public enum ZoomBand { Settlement = 0, District = 1, Region = 2 }

        /// <summary>ViewSize of each <see cref="ZoomBand"/>, indexed by the enum.</summary>
        private static readonly float[] BandViewSizes = { 12f, 30f, 60f };

        /// <summary>Distance from camera to the pivot along its view axis (see <see cref="Apply"/>).</summary>
        public const float CameraDistance = 500f;

        /// <summary>Below this ViewSize the diorama blur is off; it ramps to full at <see cref="DioramaFullViewSize"/>.</summary>
        public const float DioramaStartViewSize = 20f;

        /// <summary>At and above this ViewSize the diorama blur is at full strength.</summary>
        public const float DioramaFullViewSize = 60f;

        /// <summary>Pitch and yaw of the classic two-to-one-ish isometric view, in degrees.</summary>
        public const float Pitch = 30f;

        /// <summary>Yaw. 45 degrees puts map X and Z symmetrically across the screen.</summary>
        public const float Yaw = 45f;

        [Header("Framing")]
        [SerializeField] private Vector3 _pivot = new Vector3(100f, 0f, 100f);
        [SerializeField] private float _viewSize = 60f;
        [SerializeField] private float _minViewSize = 6f;
        [SerializeField] private float _maxViewSize = 260f;

        [Header("Controls")]
        [SerializeField] private float _panCellsPerSecond = 40f;
        [SerializeField] private float _zoomStep = 0.12f;
        [Tooltip("Zoom easing rate per second; the remaining gap shrinks by exp(-rate * dt).")]
        [SerializeField] private float _zoomEaseRate = 12f;
        [SerializeField] private bool _dragToPan = true;

        [Header("Auto-frame")]
        [SerializeField] private MapRenderer _renderer;

        private Camera _camera;
        private bool _framed;
        private float _targetViewSize;
        private Vector3 _dragOrigin;
        private bool _dragging;
        private Vector3? _zoomAnchor;

        /// <summary>How far past the map's edge, in cells, the pivot may go: enough to bring an edge cell to
        /// the middle of the screen, never so far the map leaves it.</summary>
        public const float EdgeMargin = 8f;

        /// <summary>The ground point the camera is centred on.</summary>
        public Vector3 Pivot
        {
            get { return _pivot; }
            set { _pivot = value; Apply(); }
        }

        /// <summary>Half the vertical extent of the view, in cells.</summary>
        public float ViewSize
        {
            get { return _viewSize; }
            set
            {
                // A direct set is a snap: it cancels any easing in flight.
                _viewSize = _targetViewSize = Mathf.Clamp(value, _minViewSize, _maxViewSize);
                Apply();
            }
        }

        /// <summary>The ViewSize the zoom is easing toward.</summary>
        public float TargetViewSize
        {
            get { return _targetViewSize; }
        }

        /// <summary>The band whose ViewSize is nearest (by ratio) to the current ViewSize, for a UI label.</summary>
        public ZoomBand Band
        {
            get
            {
                // Geometric midpoints, since zoom is multiplicative.
                if (_viewSize < Mathf.Sqrt(BandViewSizes[0] * BandViewSizes[1])) return ZoomBand.Settlement;
                if (_viewSize < Mathf.Sqrt(BandViewSizes[1] * BandViewSizes[2])) return ZoomBand.District;
                return ZoomBand.Region;
            }
        }

        /// <summary>0 at or below <see cref="DioramaStartViewSize"/>, 1 at or above <see cref="DioramaFullViewSize"/>.
        /// Scale a depth-of-field effect by this so it is off at close range.</summary>
        public float DioramaBlend
        {
            get { return Mathf.InverseLerp(DioramaStartViewSize, DioramaFullViewSize, _viewSize); }
        }

        /// <summary>Distance from the camera to the ground at the pivot, along the view axis. Orthographic
        /// depth is distance along the axis, so this is the depth value that is in focus.</summary>
        public float FocusDistance
        {
            get { return CameraDistance - _pivot.y * Mathf.Sin(Pitch * Mathf.Deg2Rad); }
        }

        /// <summary>Ease toward the named band. Pass <paramref name="immediate"/> to jump instead.</summary>
        public void SnapToBand(ZoomBand band, bool immediate = false)
        {
            SnapToBand((int)band, immediate);
        }

        /// <summary>Ease toward band <paramref name="index"/> (0 settlement, 1 district, 2 region); clamped to the zoom limits.</summary>
        public void SnapToBand(int index, bool immediate = false)
        {
            index = Mathf.Clamp(index, 0, BandViewSizes.Length - 1);
            _targetViewSize = Mathf.Clamp(BandViewSizes[index], _minViewSize, _maxViewSize);
            if (immediate) { _viewSize = _targetViewSize; Apply(); }
        }

        /// <summary>Advance the zoom easing by <paramref name="dt"/> seconds. Frame-rate independent.</summary>
        public void StepZoom(float dt)
        {
            float before = _viewSize;
            float t = 1f - Mathf.Exp(-_zoomEaseRate * dt);
            _viewSize = Mathf.Lerp(_viewSize, _targetViewSize, t);
            if (Mathf.Abs(_viewSize - _targetViewSize) < 0.001f) _viewSize = _targetViewSize;
            if (_zoomAnchor.HasValue && before > 0f) _pivot = ZoomAbout(_pivot, _zoomAnchor.Value, _viewSize / before);
            if (_viewSize == _targetViewSize) _zoomAnchor = null;
        }

        /// <summary>
        /// The pivot after the view scales by <paramref name="ratio"/> about ground point
        /// <paramref name="anchor"/>, so the anchor stays under the same screen pixel. Orthographic with a
        /// fixed rotation, a screen point's ground offset from the pivot is linear in ViewSize, so this is exact.
        /// </summary>
        public static Vector3 ZoomAbout(Vector3 pivot, Vector3 anchor, float ratio)
        {
            Vector3 p = anchor + (pivot - anchor) * ratio;
            p.y = pivot.y;
            return p;
        }

        /// <summary>The pivot held to the map (<paramref name="sizeX"/> by <paramref name="sizeZ"/>) plus
        /// <see cref="EdgeMargin"/>, so the view can never be panned off into empty space.</summary>
        public static Vector3 ClampPivot(Vector3 pivot, int sizeX, int sizeZ)
        {
            if (sizeX <= 0 || sizeZ <= 0) return pivot;
            pivot.x = Mathf.Clamp(pivot.x, -EdgeMargin, sizeX + EdgeMargin);
            pivot.z = Mathf.Clamp(pivot.z, -EdgeMargin, sizeZ + EdgeMargin);
            return pivot;
        }

        /// <summary>Back to the settlement (the Home key): the same framing a load gets.</summary>
        public void Recenter()
        {
            _zoomAnchor = null;
            ReframeOnSettlement();
        }

        private void Awake()
        {
            _camera = GetComponent<Camera>();
            _targetViewSize = _viewSize;
            _camera.orthographic = true;
            _camera.nearClipPlane = 0.1f;
            _camera.farClipPlane = 2000f;
            Apply();
        }

        private void LateUpdate()
        {
            AutoFrameOnce();
            if (Input.GetKeyDown(KeyCode.Home) && !TypingInUi()) Recenter();
            HandleZoom();
            StepZoom(Time.unscaledDeltaTime);
            HandlePan();
            Apply();
        }

        /// <summary>ViewSize a jump to an event zooms in to, when the view is wider: close enough to see what
        /// happened, wide enough to see around it.</summary>
        public const float FocusViewSize = 18f;

        /// <summary>Centres on cell (<paramref name="x"/>, <paramref name="z"/>) and eases in to
        /// <see cref="FocusViewSize"/> if the view is wider. A host camera move, nothing more.</summary>
        public void FocusCell(int x, int z)
        {
            _zoomAnchor = null;
            _pivot = new Vector3(x + 0.5f, 0f, z + 0.5f);
            if (_targetViewSize > FocusViewSize) _targetViewSize = Mathf.Clamp(FocusViewSize, _minViewSize, _maxViewSize);
            Apply();
        }

        /// <summary>Centre on a map of this size and zoom out far enough to hold all of it.</summary>
        public void Frame(int sizeX, int sizeZ)
        {
            _pivot = new Vector3(sizeX * 0.5f, 0f, sizeZ * 0.5f);

            // The map's diagonal is what spans the screen under a 45 degree yaw, not its edge.
            float diagonal = Mathf.Sqrt(sizeX * (float)sizeX + sizeZ * (float)sizeZ);
            _viewSize = _targetViewSize = Mathf.Clamp(diagonal * 0.6f, _minViewSize, _maxViewSize);
            Apply();
        }

        /// <summary>Centre on the player's settlers at the Region band, on demand (call after a load). Falls
        /// back to <see cref="Frame"/> on the whole map when no settlers are found. Allocates; call at
        /// frame time only, never per frame.</summary>
        public void ReframeOnSettlement()
        {
            if (_renderer == null || !_renderer.HasScene || _renderer.SizeX <= 0) return;

            var positions = new List<Vector3>();
            MapViewSnapshot snapshot = MapViewSnapshot.Capture();
            if (snapshot.HasMap) CollectSettlerPositions(snapshot.Pawns, positions);

            FramingFor(positions, _renderer.SizeX, _renderer.SizeZ, out Vector3 pivot, out float viewSize);
            _pivot = pivot;
            if (positions.Count > 0) SnapToBand(ZoomBand.Region, true);
            else _viewSize = _targetViewSize = Mathf.Clamp(viewSize, _minViewSize, _maxViewSize);
            Apply();
        }

        /// <summary>
        /// The pivot and ViewSize that frame <paramref name="settlerPositions"/>: their centroid at the Region
        /// band (60), or the whole-map diagonal fit centred on the map when the list is empty.
        /// </summary>
        public static void FramingFor(IReadOnlyList<Vector3> settlerPositions, int sizeX, int sizeZ,
            out Vector3 pivot, out float viewSize)
        {
            if (settlerPositions == null || settlerPositions.Count == 0)
            {
                pivot = new Vector3(sizeX * 0.5f, 0f, sizeZ * 0.5f);
                viewSize = Mathf.Sqrt(sizeX * (float)sizeX + sizeZ * (float)sizeZ) * 0.6f;
                return;
            }

            Vector3 sum = Vector3.zero;
            for (int i = 0; i < settlerPositions.Count; i++) sum += settlerPositions[i];
            pivot = sum / settlerPositions.Count;
            pivot.y = 0f;
            viewSize = BandViewSizes[(int)ZoomBand.Region];
        }

        /// <summary>
        /// Cell-centre positions of the player's settlers. The view has no "is the player's" flag on
        /// <see cref="PawnView"/> (only <c>FactionDefName</c>, null for wild animals), so this uses a proxy:
        /// living <c>Human</c> pawns that have a faction, restricted to the most numerous faction among them,
        /// which at game start is the settlers rather than a visiting party.
        /// </summary>
        private static void CollectSettlerPositions(IReadOnlyList<PawnView> pawns, List<Vector3> into)
        {
            string best = null;
            int bestCount = 0;
            for (int i = 0; i < pawns.Count; i++)
            {
                if (!IsFactionHuman(pawns[i])) continue;
                int n = 0;
                for (int j = 0; j < pawns.Count; j++)
                    if (IsFactionHuman(pawns[j]) && pawns[j].FactionDefName == pawns[i].FactionDefName) n++;
                if (n > bestCount) { bestCount = n; best = pawns[i].FactionDefName; }
            }

            for (int i = 0; i < pawns.Count; i++)
                if (IsFactionHuman(pawns[i]) && pawns[i].FactionDefName == best)
                    into.Add(new Vector3(pawns[i].Position.x + 0.5f, 0f, pawns[i].Position.z + 0.5f));
        }

        private static bool IsFactionHuman(PawnView p)
        {
            return p.DefName == "Human" && !p.Dead && p.FactionDefName != null;
        }

        private void AutoFrameOnce()
        {
            if (_framed || _renderer == null) return;
            if (!_renderer.HasScene || _renderer.SizeX <= 0) return;

            ReframeOnSettlement();
            _framed = true;
        }

        /// <summary>
        /// Whether the mouse is over a UI panel, by the EventSystem's own account (the last pointer raycast
        /// its input module made, so no raycast and no allocation here). With no EventSystem there is no UI
        /// to be over, which is also the EditMode situation. Asked each time rather than cached in
        /// <c>Awake</c>: <c>UiShell</c> may create the EventSystem after this component wakes.
        /// </summary>
        public static bool PointerOverUi()
        {
            EventSystem events = EventSystem.current;
            return events != null && events.IsPointerOverGameObject();
        }

        /// <summary>
        /// One wheel movement of <paramref name="scroll"/> notches. Over a panel the wheel is the panel's
        /// (it scrolls a list there), so the camera leaves its zoom alone. Public, with the pointer's
        /// whereabouts passed in, so a test can make the decision without a pointer.
        /// </summary>
        public void Zoom(float scroll, bool pointerOverUi) => Zoom(scroll, pointerOverUi, null);

        /// <summary>As <see cref="Zoom(float, bool)"/>, about <paramref name="anchor"/>: the ground point
        /// under the cursor stays under it while the zoom eases (null zooms about the screen centre).</summary>
        public void Zoom(float scroll, bool pointerOverUi, Vector3? anchor)
        {
            if (pointerOverUi) return;
            _zoomAnchor = anchor;

            // Multiplicative, so a step feels the same close in as far out.
            // Scroll moves the target; StepZoom eases the view toward it.
            _targetViewSize = Mathf.Clamp(_targetViewSize * Mathf.Exp(-scroll * _zoomStep), _minViewSize, _maxViewSize);
        }

        /// <summary>
        /// The middle button went down at <paramref name="screen"/>. Pressed over a panel it is not a drag of
        /// the map, and stays not one until the button is pressed again, wherever the pointer goes meanwhile.
        /// </summary>
        public void BeginDrag(Vector3 screen, bool pointerOverUi)
        {
            _dragging = !pointerOverUi;
            _dragOrigin = screen;
        }

        /// <summary>The middle button is held and the pointer is at <paramref name="screen"/>. Pans only for
        /// a drag that began on the map; one that did keeps panning when it crosses a panel.</summary>
        public void Drag(Vector3 screen)
        {
            if (!_dragging) return;

            _zoomAnchor = null;
            Vector3 delta = screen - _dragOrigin;
            _dragOrigin = screen;

            // Orthographic: one screen pixel is a fixed number of world units, so the drag can be
            // converted exactly rather than tuned by feel.
            float unitsPerPixel = _viewSize * 2f / Mathf.Max(1, Screen.height);
            Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            _pivot -= (transform.right * delta.x + forward * delta.y) * unitsPerPixel;
        }

        private void HandleZoom()
        {
            float scroll = Input.mouseScrollDelta.y;
            if (Mathf.Approximately(scroll, 0f)) return;

            Vector3? anchor = null;
            if (_camera != null)
            {
                Ray ray = _camera.ScreenPointToRay(Input.mousePosition);
                if (ray.direction.y < -1e-6f) anchor = ray.GetPoint(-ray.origin.y / ray.direction.y);
            }
            Zoom(scroll, PointerOverUi(), anchor);
        }

        /// <summary>Whether a text field has the keyboard, so Home edits text rather than moving the view.</summary>
        private static bool TypingInUi()
        {
            EventSystem events = EventSystem.current;
            GameObject selected = events != null ? events.currentSelectedGameObject : null;
            return selected != null && selected.GetComponent<UnityEngine.UI.InputField>() != null;
        }

        private void HandlePan()
        {
            // Screen right and screen "up the map" flattened onto the ground, so panning follows the keys
            // the way the view looks rather than the way world axes happen to run.
            Vector3 right = transform.right;
            Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;

            float h = Input.GetAxisRaw("Horizontal");
            float v = Input.GetAxisRaw("Vertical");
            if (!Mathf.Approximately(h, 0f) || !Mathf.Approximately(v, 0f))
            {
                // Scale with zoom: at a wide view a keypress should cross a comparable part of the screen.
                float speed = _panCellsPerSecond * (_viewSize / 60f);
                _pivot += (right * h + forward * v) * (speed * Time.unscaledDeltaTime);
            }

            if (!_dragToPan) return;

            if (Input.GetMouseButtonDown(2)) BeginDrag(Input.mousePosition, PointerOverUi());
            else if (Input.GetMouseButton(2)) Drag(Input.mousePosition);
        }

        private void Apply()
        {
            if (_camera == null) _camera = GetComponent<Camera>();

            if (_renderer != null && _renderer.HasScene) _pivot = ClampPivot(_pivot, _renderer.SizeX, _renderer.SizeZ);

            // The one place rotation is ever written.
            transform.rotation = Quaternion.Euler(Pitch, Yaw, 0f);

            // Orthographic, so distance changes nothing about the image — it only has to clear the tallest
            // thing on the map and stay inside the far plane.
            transform.position = _pivot - transform.forward * CameraDistance;

            _camera.orthographic = true;
            _camera.orthographicSize = _viewSize;

            // Tilt-shift follows the zoom: none at the settlement band, full at the region band.
            TiltShiftFeature.Strength = DioramaBlend;
        }

        private void OnDisable()
        {
            // A stale strength would blur the Game view in edit mode after play stops.
            TiltShiftFeature.Strength = 0f;
        }
    }
}
