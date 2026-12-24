using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SimWorld.Map;
using SimWorld.Map.View;
using SimWorld.Sim;
using SimWorldHost.UI;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// Playtest of 2026-12-24: "the orange blobs above villagers' heads need work", and "yellow or blue shaded
    /// areas across the map ... have no definition". The first are the far-zoom people markers, which were the
    /// colour of the dry grass under them and big enough for a crew to merge into one blot; the second are the
    /// stockpile hatch and the field furrows, which said nothing about what they were.
    /// </summary>
    public sealed class MarkersAndZoneNamesTests
    {
        private readonly List<GameObject> _created = new List<GameObject>();

        [SetUp]
        public void SetUp() => CoreContentBootstrap.EnsureLoaded();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _created) Object.DestroyImmediate(go);
            _created.Clear();
        }

        private static float Luminance(Color c) => 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;

        private static Color Palette(string swatch)
        {
            Assert.IsTrue(DefColors.TryPalette(swatch, out Color c), swatch + " is in the palette");
            return c;
        }

        // ---- the markers

        [TestCase("leaf_dry")]
        [TestCase("leaf")]
        [TestCase("soil")]
        [TestCase("sandstone")]
        [TestCase("moss")]
        public void OurPeoplesMarkerStandsOutFromTheGround(string ground)
        {
            float gap = Mathf.Abs(Luminance(PawnMarks.MarkColour(PawnMark.Citizen)) - Luminance(Palette(ground)));
            Assert.Greater(gap, 0.15f, $"our people's marker reads against {ground}");
        }

        [Test]
        public void EveryMarkerHasADarkTrimRoundIt()
        {
            Assert.Greater(PawnMarks.TrimScale, 1.2f, "the trim shows round the marker");
            foreach (PawnMark m in new[] { PawnMark.Citizen, PawnMark.Hostile, PawnMark.Downed, PawnMark.Dead })
            {
                // Berry red sits 0.18 above timber dark; hue carries the rest, as a red pin on a dark rim does.
                Assert.Greater(Luminance(PawnMarks.MarkColour(m)) - Luminance(PawnMarks.TrimColour), 0.15f, $"{m} is lighter than its trim");
            }
        }

        [Test]
        public void TwoNeighboursKeepAMarkEach()
        {
            // At the far band, two people a cell apart: their markers (with trim) must not overlap.
            float far = 60f;
            Assert.Less(far * PawnMarks.MarkShare * PawnMarks.TrimScale, 1.4f, "a marker with its trim is narrower than a cell and a half");
        }

        // ---- the zone names

        [TestCase("rice crop", "Rice")]
        [TestCase("potato plant", "Potato")]
        [TestCase("cotton", "Cotton")]
        [TestCase("  cotton plant ", "Cotton")]
        [TestCase("", null)]
        public void ACropIsCalledByItsPlainName(string label, string word)
        {
            Assert.AreEqual(word, ZoneLabels.CropWord(label));
        }

        [Test]
        public void AStockpileIsCalledByWhatItKeeps()
        {
            Assert.AreEqual("Store: nothing", ZoneLabels.StoreName(new string[0]));
            Assert.AreEqual("Store: food", ZoneLabels.StoreName(BuildPanel.GoodsFor("Food")));
            Assert.AreEqual("Store: food, materials", ZoneLabels.StoreName(BuildPanel.GoodsFor("Food").Concat(new[] { "WoodLog" }).ToList()));
            Assert.AreEqual("Store: everything", ZoneLabels.StoreName(BuildPanel.GoodsFor(BuildPanel.AllGoods)));
            var three = BuildPanel.GoodsFor("Food").Concat(BuildPanel.GoodsFor("Medicine")).Concat(BuildPanel.GoodsFor("Gear")).ToList();
            Assert.AreEqual("Store: food, medicine and 1 more", ZoneLabels.StoreName(three));
        }

        [Test]
        public void ANameSitsInsideItsZone()
        {
            // An L: the middle of its cells falls outside it, so the name takes the nearest cell that is in it.
            var l = new List<IntVec3>();
            for (int x = 0; x < 10; x++) l.Add(new IntVec3(x, 0, 0));
            for (int z = 1; z < 10; z++) l.Add(new IntVec3(0, 0, z));
            Vector2Int a = ZoneLabels.AnchorCell(l);
            Assert.IsTrue(l.Any(c => c.x == a.x && c.z == a.y), "the anchor is one of the zone's cells");

            var square = new List<IntVec3>();
            for (int x = 10; x < 15; x++) for (int z = 20; z < 25; z++) square.Add(new IntVec3(x, 0, z));
            Assert.AreEqual(new Vector2Int(12, 22), ZoneLabels.AnchorCell(square), "a square is named at its middle");
        }

        [Test]
        public void ANameCardIsDarkUnderLightInk()
        {
            // The first Editor look found light ink on a near-white card: the fill must be the dark map-card colour.
            Color back = ZoneLabels.CardBackground;
            Assert.Greater(Luminance(UiStyle.CardInk) - Luminance(back), 0.4f, "the name reads against its card");
            Assert.Greater(back.a, 0.6f, "the card is solid enough to read over any ground");
        }

        [Test]
        public void SmallZonesKeepQuietWhenTheMapIsFarOff()
        {
            Assert.IsTrue(ZoneLabels.ShowsAt(4, 12f), "close in, every zone is named");
            Assert.IsFalse(ZoneLabels.ShowsAt(4, 60f), "far off, a four-cell pile would be smaller than its name");
            Assert.IsTrue(ZoneLabels.ShowsAt(618, 60f), "a big field is named far off");
            Assert.IsFalse(ZoneLabels.ShowsAt(618, ZoneLabels.MaxViewSize + 1f), "past the far limit nothing is named");
        }

        [Test]
        public void TheZonesOfARealSettlementAreNamed()
        {
            Assert.IsNull(Find.CurrentGame, "Precondition: no world in EditMode.");
            try
            {
                var harnessGo = new GameObject("ZoneNamesTest.Harness");
                _created.Add(harnessGo);
                SimHarness harness = harnessGo.AddComponent<SimHarness>();
                harness.StartGame();
                Assert.IsTrue(harness.Running, harness.Status);
                SimWorld.Map.Map map = Find.God.Attention.FocusedSettlement.InteriorMap;

                // A stockpile told to keep food only.
                Vector3Int a = FreeSquare(map, 3);
                BuildPanel panel = NewComponent<BuildPanel>();
                panel.Build();
                panel.BeginStockpile();
                panel.ClickCell(a);
                MapCommandResult marked = panel.ClickCell(a + new Vector3Int(2, 0, 2));
                Assert.AreEqual(MapCommandOutcome.Done, marked.Outcome, marked.Reason);
                panel.BeginStockpileGoods("Food");
                panel.ClickCell(a);

                IReadOnlyList<ZoneView> zones = MapViewSnapshot.CaptureLevers().Zones;
                ZoneLabels names = NewComponent<ZoneLabels>();
                names.Build((RectTransform)names.transform);
                names.Take(zones);

                foreach (ZoneView z in zones)
                {
                    string name = ZoneLabels.NameFor(z, DefLabels.LabelOf);
                    Assert.IsNotEmpty(name);
                    if (z.Kind == ZoneKind.Growing) StringAssert.Contains("field", name, "a field says it is one");
                    else StringAssert.StartsWith(z.Label == "Stockpile" ? "Store: " : z.Label, name, "a stockpile says what it is");
                }
                ZoneView pile = zones.Single(z => z.Kind == ZoneKind.Stockpile && z.Cells.Any(c => c.x == a.x && c.z == a.z));
                Assert.AreEqual("Store: food", ZoneLabels.NameFor(pile, DefLabels.LabelOf));
            }
            finally
            {
                Find.Reset();
            }
        }

        private static Vector3Int FreeSquare(SimWorld.Map.Map map, int n)
        {
            for (int z = map.Size.z / 2; z < map.Size.z - n; z++)
            {
                for (int x = map.Size.x / 2; x < map.Size.x - n; x++)
                {
                    bool free = true;
                    for (int dz = 0; dz < n && free; dz++)
                    {
                        for (int dx = 0; dx < n && free; dx++) free = map.zoneManager.ZoneAt(new IntVec3(x + dx, 0, z + dz)) == null;
                    }
                    if (free) return new Vector3Int(x, 0, z);
                }
            }
            Assert.Fail("No free square.");
            return default;
        }

        private T NewComponent<T>() where T : Component
        {
            var go = new GameObject(typeof(T).Name + "Test", typeof(RectTransform));
            _created.Add(go);
            return go.AddComponent<T>();
        }
    }
}
