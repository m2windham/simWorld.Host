using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace SimWorldHost.Tests
{
    /// <summary>Zoom bands, the ViewSize clamp contract and the zoom easing of <see cref="IsoCamera"/>.</summary>
    public class IsoCameraTests
    {
        private GameObject _go;
        private IsoCamera _cam;

        [SetUp]
        public void SetUp()
        {
            _go = new GameObject("IsoCameraTest", typeof(Camera), typeof(IsoCamera));
            _cam = _go.GetComponent<IsoCamera>();
            // Awake does not run on AddComponent in EditMode; a direct set initialises view and target.
            _cam.ViewSize = 60f;
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_go);
        }

        [TestCase(IsoCamera.ZoomBand.Settlement, 12f)]
        [TestCase(IsoCamera.ZoomBand.District, 30f)]
        [TestCase(IsoCamera.ZoomBand.Region, 60f)]
        public void SnapToBand_Immediate_Lands_On_Band_Value(IsoCamera.ZoomBand band, float expected)
        {
            _cam.SnapToBand(band, true);

            Assert.AreEqual(expected, _cam.ViewSize, 1e-4f);
            Assert.AreEqual(expected, _cam.TargetViewSize, 1e-4f);
            Assert.AreEqual(band, _cam.Band);
        }

        [Test]
        public void SnapToBand_Index_Is_Clamped_To_The_Bands()
        {
            _cam.SnapToBand(99, true);
            Assert.AreEqual(60f, _cam.ViewSize, 1e-4f);

            _cam.SnapToBand(-5, true);
            Assert.AreEqual(12f, _cam.ViewSize, 1e-4f);
        }

        [Test]
        public void ViewSize_Setter_Still_Clamps_And_Cancels_Easing()
        {
            _cam.ViewSize = 100000f;
            Assert.AreEqual(260f, _cam.ViewSize, 1e-4f);

            _cam.ViewSize = 0f;
            Assert.AreEqual(6f, _cam.ViewSize, 1e-4f);
            Assert.AreEqual(6f, _cam.TargetViewSize, 1e-4f);
        }

        [Test]
        public void Easing_Converges_Monotonically_Without_Overshoot()
        {
            _cam.SnapToBand(IsoCamera.ZoomBand.Settlement);
            Assert.AreEqual(60f, _cam.ViewSize, 1e-4f, "A non-immediate snap must not jump.");

            float previous = _cam.ViewSize;
            for (int i = 0; i < 300; i++)
            {
                _cam.StepZoom(1f / 60f);
                Assert.LessOrEqual(_cam.ViewSize, previous);
                Assert.GreaterOrEqual(_cam.ViewSize, 12f);
                previous = _cam.ViewSize;
            }

            Assert.AreEqual(12f, _cam.ViewSize, 1e-3f);
        }

        [Test]
        public void Easing_Is_Frame_Rate_Independent()
        {
            var otherGo = new GameObject("IsoCameraTest2", typeof(Camera), typeof(IsoCamera));
            var other = otherGo.GetComponent<IsoCamera>();
            other.ViewSize = 60f;

            _cam.SnapToBand(IsoCamera.ZoomBand.District);
            other.SnapToBand(IsoCamera.ZoomBand.District);

            for (int i = 0; i < 30; i++) _cam.StepZoom(1f / 60f);
            for (int i = 0; i < 15; i++) other.StepZoom(1f / 30f);

            Assert.AreEqual(_cam.ViewSize, other.ViewSize, 1e-3f);
            Object.DestroyImmediate(otherGo);
        }

        [Test]
        public void Wheel_Over_A_Panel_Does_Not_Zoom()
        {
            _cam.Zoom(1f, pointerOverUi: true);
            Assert.AreEqual(60f, _cam.TargetViewSize, 1e-4f, "The wheel over UI is the UI's.");

            _cam.Zoom(1f, pointerOverUi: false);
            Assert.AreEqual(60f * Mathf.Exp(-0.12f), _cam.TargetViewSize, 1e-3f, "One notch over the map zooms in a step.");
            Assert.AreEqual(60f, _cam.ViewSize, 1e-4f, "The wheel moves the target; the view eases after it.");
        }

        [Test]
        public void A_Drag_Begun_On_A_Panel_Does_Not_Pan_And_One_Begun_On_The_Map_Does()
        {
            Vector3 start = _cam.Pivot;

            _cam.BeginDrag(new Vector3(400f, 300f, 0f), pointerOverUi: true);
            _cam.Drag(new Vector3(500f, 350f, 0f));
            Assert.AreEqual(start, _cam.Pivot, "A middle-button drag that began on UI must leave the map where it is.");

            _cam.BeginDrag(new Vector3(400f, 300f, 0f), pointerOverUi: false);
            _cam.Drag(new Vector3(500f, 350f, 0f));
            Vector3 dragged = _cam.Pivot;
            Assert.AreNotEqual(start, dragged, "A drag that began on the map pans.");
            Assert.AreEqual(0f, dragged.y, 1e-4f, "Panning stays on the ground plane.");

            // Where the pointer is later does not matter: Drag is not told, so the drag carries on over a panel.
            _cam.Drag(new Vector3(600f, 400f, 0f));
            Assert.AreNotEqual(dragged, _cam.Pivot);
        }

        [Test]
        public void With_No_EventSystem_The_Pointer_Is_Not_Over_Ui()
        {
            // EditMode: the scene's EventSystem is not enabled outside play, so there is none current. The
            // camera must read that as "not over UI", not throw.
            Assert.IsFalse(IsoCamera.PointerOverUi());
        }

        [Test]
        public void DioramaBlend_Is_Off_Below_20_And_Full_At_60()
        {
            _cam.ViewSize = 12f;
            Assert.AreEqual(0f, _cam.DioramaBlend, 1e-5f);
            _cam.ViewSize = 60f;
            Assert.AreEqual(1f, _cam.DioramaBlend, 1e-5f);
        }

        [Test]
        public void TiltShift_Strength_Follows_DioramaBlend()
        {
            _cam.ViewSize = 12f;
            Assert.AreEqual(0f, TiltShiftFeature.Strength, 1e-5f, "No tilt-shift at the settlement band.");
            _cam.ViewSize = 40f;
            Assert.AreEqual(_cam.DioramaBlend * IsoCamera.TiltShiftAtFull, TiltShiftFeature.Strength, 1e-5f);
            _cam.ViewSize = 60f;
            Assert.AreEqual(IsoCamera.TiltShiftAtFull, TiltShiftFeature.Strength, 1e-5f, "Its most at the region band.");
            Assert.LessOrEqual(IsoCamera.TiltShiftAtFull, 0.4f, "Playtest 4: at full strength the far map was hard to read.");

            // Clearing on OnDisable is not testable here: EditMode never calls OnDisable on a component that
            // is not ExecuteAlways. It is checked after a play run instead (strength 0 once play stops).
            TiltShiftFeature.Strength = 0f;
        }

        [Test]
        public void FramingFor_Settlers_Is_Their_Centroid_At_Region_Band()
        {
            var pts = new List<Vector3> { new Vector3(10f, 0f, 20f), new Vector3(20f, 0f, 20f), new Vector3(15f, 0f, 50f) };

            IsoCamera.FramingFor(pts, 200, 200, out Vector3 pivot, out float viewSize);

            Assert.AreEqual(15f, pivot.x, 1e-4f);
            Assert.AreEqual(30f, pivot.z, 1e-4f);
            Assert.AreEqual(60f, viewSize, 1e-4f);
        }

        [Test]
        public void FramingFor_No_Settlers_Falls_Back_To_The_Diagonal_Fit()
        {
            IsoCamera.FramingFor(new List<Vector3>(), 200, 100, out Vector3 pivot, out float viewSize);

            Assert.AreEqual(100f, pivot.x, 1e-4f);
            Assert.AreEqual(50f, pivot.z, 1e-4f);
            Assert.AreEqual(Mathf.Sqrt(200f * 200f + 100f * 100f) * 0.6f, viewSize, 1e-3f);
        }

        [Test]
        public void ZoomingKeepsTheGroundPointUnderTheCursorWhereItWas()
        {
            _cam.Pivot = new Vector3(50f, 0f, 50f);
            Camera camera = _go.GetComponent<Camera>();
            var anchor = new Vector3(70f, 0f, 40f);
            Vector3 screenBefore = camera.WorldToScreenPoint(anchor);

            _cam.Zoom(3f, false, anchor);
            for (int i = 0; i < 200; i++) _cam.StepZoom(0.05f);
            _cam.Pivot = _cam.Pivot;   // Apply
            Vector3 screenAfter = camera.WorldToScreenPoint(anchor);

            Assert.Less(_cam.ViewSize, 60f, "Zoomed in.");
            Assert.AreEqual(screenBefore.x, screenAfter.x, 0.5f);
            Assert.AreEqual(screenBefore.y, screenAfter.y, 0.5f);
        }

        [Test]
        public void ZoomWithoutAnAnchorKeepsThePivot()
        {
            _cam.Pivot = new Vector3(50f, 0f, 50f);
            _cam.Zoom(3f, false);
            for (int i = 0; i < 50; i++) _cam.StepZoom(0.05f);
            Assert.AreEqual(new Vector3(50f, 0f, 50f), _cam.Pivot);
        }

        [Test]
        public void ThePivotIsHeldSoTheViewStaysOnTheMap()
        {
            const float aspect = 16f / 9f;
            Vector3 corner = IsoCamera.ClampPivotToView(new Vector3(-500f, 0f, 900f), 200, 200, 30f, aspect);
            Assert.Greater(corner.x, 0f, "Not just the pivot: the view's edge is held to the map.");
            Assert.Less(corner.z, 200f);
            AssertEdgeMiddlesOnMap(corner, 200, 200, 30f, aspect);
            Assert.AreEqual(new Vector3(100f, 0f, 100f), IsoCamera.ClampPivotToView(new Vector3(100f, 0f, 100f), 200, 200, 30f, aspect),
                "The middle is free.");
            Assert.AreEqual(new Vector3(-500f, 0f, 0f), IsoCamera.ClampPivotToView(new Vector3(-500f, 0f, 0f), 0, 0, 30f, aspect), "No map, no limit.");
            Vector3 wide = IsoCamera.ClampPivotToView(new Vector3(3f, 0f, 190f), 200, 200, 260f, aspect);
            Assert.AreEqual(new Vector3(100f, 0f, 100f), wide, "A view wider than the map is centred on it.");
            Vector3 settlers = new Vector3(140f, 0f, 100f);
            Assert.AreEqual(settlers, IsoCamera.ClampPivotToView(settlers, 200, 200, 60f, aspect), "The Region band can centre 60 cells in.");
        }

        [TestCase(200, 200, 16f / 9f)]
        [TestCase(250, 150, 16f / 9f)]
        [TestCase(200, 200, 4f / 3f)]
        public void TheWidestZoomJustHoldsTheWholeMap(int sizeX, int sizeZ, float aspect)
        {
            float fit = IsoCamera.FitViewSize(sizeX, sizeZ, aspect);
            var rotation = Quaternion.Inverse(Quaternion.Euler(IsoCamera.Pitch, IsoCamera.Yaw, 0f));
            var centre = new Vector3(sizeX * 0.5f, 0f, sizeZ * 0.5f);
            float tightest = 0f;
            for (int i = 0; i < 4; i++)
            {
                Vector3 c = rotation * (new Vector3((i & 1) == 0 ? 0f : sizeX, 0f, (i & 2) == 0 ? 0f : sizeZ) - centre);
                Assert.LessOrEqual(Mathf.Abs(c.y), fit, "Every corner is on screen vertically.");
                Assert.LessOrEqual(Mathf.Abs(c.x), fit * aspect, "And sideways.");
                tightest = Mathf.Max(tightest, Mathf.Abs(c.y) / fit, Mathf.Abs(c.x) / (fit * aspect));
            }
            Assert.AreEqual(1f / (1f + IsoCamera.FitMargin), tightest, 1e-3f, "With only the margin to spare.");
            Assert.Less(IsoCamera.FitViewSize(200, 200, 16f / 9f), 90f, "A 200-cell map fits well inside the old 260.");
        }

        private static void AssertEdgeMiddlesOnMap(Vector3 pivot, int sizeX, int sizeZ, float viewSize, float aspect)
        {
            Quaternion rotation = Quaternion.Euler(IsoCamera.Pitch, IsoCamera.Yaw, 0f);
            Vector3 right = rotation * Vector3.right;
            Vector3 ahead = Vector3.ProjectOnPlane(rotation * Vector3.forward, Vector3.up).normalized;
            Vector3 side = right * IsoCamera.ViewHold * viewSize * aspect;
            Vector3 up = ahead * IsoCamera.ViewHold * viewSize / Mathf.Sin(IsoCamera.Pitch * Mathf.Deg2Rad);
            foreach (Vector3 p in new[] { pivot + side, pivot - side, pivot + up, pivot - up })
            {
                Assert.That(p.x, Is.InRange(-1e-3f, sizeX + 1e-3f), $"{p}");
                Assert.That(p.z, Is.InRange(-1e-3f, sizeZ + 1e-3f), $"{p}");
            }
        }
    }
}
