using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SimWorld.God.View;
using SimWorld.Map.View;
using SimWorld.Sim;
using SimWorldHost.UI;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// The second playtest's host findings: bodies on beds, a status bar that cuts rather than overlaps, an
    /// inspector that names the place in words, fits under the left column and closes on a second click, a
    /// recenter the player can find, a question before a load or an overwrite, frozen work names, one research
    /// percentage, the new-era card, and a note on where "Jump to" goes.
    /// </summary>
    public sealed class PlaytestTwoTests
    {
        private PanelTestWorld _world;

        [SetUp]
        public void SetUp()
        {
            CoreContentBootstrap.EnsureLoaded();
            Assert.IsNull(Find.CurrentGame, "Precondition: no world in EditMode.");
            _world = new PanelTestWorld();
        }

        [TearDown]
        public void TearDown() => _world.Dispose();

        [TestCase(0.4f, 0.24f)]
        [TestCase(0f, 0f)]
        [TestCase(1f, 0f)]
        public void ABodyRestsOnLowFurnitureNotOnWalls(float top, float rest)
        {
            Assert.AreEqual(rest, MapRenderer.RestHeightFor(top), 1e-5f);
        }

        [Test]
        public void EveryBedModelHasItsMattressHeight()
        {
            int measured = 0;
            foreach (var bed in MapRenderer.MattressTopByBedFamily)
                foreach (string variant in new[] { "a", "b", "c", "d" })
                {
                    var model = Resources.Load<GameObject>("Models/" + bed.Key + "_" + variant);
                    if (model == null) continue;
                    MeshFilter filter = model.GetComponentInChildren<MeshFilter>();
                    float surface = MattressUnderMiddle(filter.sharedMesh, filter.transform.localToWorldMatrix);
                    Assert.AreEqual(bed.Value, surface, 0.02f, $"{model.name}: the mattress under the middle of the bed");
                    measured++;
                }
            Assert.GreaterOrEqual(measured, MapRenderer.MattressTopByBedFamily.Count, "every bed family has a model");
            CollectionAssert.IsSubsetOf(new[] { "Bed_Medieval", "Bed_Industrial", "Bed_Information", "Bed_Exotic" },
                new List<string>(MapRenderer.MattressTopByBedFamily.Keys), "the tall beds lie their sleepers on the mattress");
        }

        /// <summary>The highest face at or below <see cref="MapRenderer.RestMaxTop"/> straight under the middle of
        /// the mesh's footprint: a bed's mattress under its canopy.</summary>
        private static float MattressUnderMiddle(Mesh mesh, Matrix4x4 model)
        {
            Vector3[] v = mesh.vertices;
            int[] tris = mesh.triangles;
            var w = new Vector3[v.Length];
            float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
            for (int i = 0; i < v.Length; i++)
            {
                Vector3 p = w[i] = model.MultiplyPoint3x4(v[i]);
                minX = Mathf.Min(minX, p.x); maxX = Mathf.Max(maxX, p.x);
                minZ = Mathf.Min(minZ, p.z); maxZ = Mathf.Max(maxZ, p.z);
            }
            float cx = (minX + maxX) * 0.5f, cz = (minZ + maxZ) * 0.5f, best = 0f;
            for (int t = 0; t + 2 < tris.Length; t += 3)
            {
                Vector3 a = w[tris[t]], b = w[tris[t + 1]], c = w[tris[t + 2]];
                float d = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
                if (Mathf.Abs(d) < 1e-9f) continue;
                float wa = ((b.z - c.z) * (cx - c.x) + (c.x - b.x) * (cz - c.z)) / d;
                float wb = ((c.z - a.z) * (cx - c.x) + (a.x - c.x) * (cz - c.z)) / d;
                float wc = 1f - wa - wb;
                if (wa < 0f || wb < 0f || wc < 0f) continue;
                float y = wa * a.y + wb * b.y + wc * c.y;
                if (y <= MapRenderer.RestMaxTop && y > best) best = y;
            }
            return best;
        }

        [Test]
        public void ALyingBodyIsLiftedByWhatItLiesOn()
        {
            Matrix4x4 floor = MapRenderer.LyingMatrix(new Vector3(3.5f, 0f, 3.5f), 0f, 1f, 0.2f, Matrix4x4.identity);
            Matrix4x4 bed = MapRenderer.LyingMatrix(new Vector3(3.5f, 0.3f, 3.5f), 0f, 1f, 0.2f, Matrix4x4.identity);
            Assert.AreEqual(0.3f, bed.GetColumn(3).y - floor.GetColumn(3).y, 1e-5f);
        }

        [Test]
        public void TheTopCardsKeepTheirValuesInsideThem()
        {
            UiShell shell = _world.NewShell();
            Canvas canvas = shell.GetComponentInChildren<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            var space = (RectTransform)canvas.transform;
            space.sizeDelta = UiStyle.ReferenceResolution;
            shell.StatusBar.ShowTime("Speed 5 (behind) and a very long label that cannot possibly fit its slot");
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)shell.StatusBar.transform);

            // Each value stays in its own card, cut there rather than spilled into the next.
            string[] cards = { "Badge", "Stats", "Clock" };
            var rects = new List<Rect>();
            foreach (string name in cards)
            {
                Transform card = shell.StatusBar.transform.Find(name);
                Assert.IsNotNull(card, name);
                Rect box = RectIn(space, card);
                rects.Add(box);
                foreach (TextMeshProUGUI t in card.GetComponentsInChildren<TextMeshProUGUI>(false))
                {
                    Rect r = RectIn(space, t.transform);
                    Assert.GreaterOrEqual(r.xMin, box.xMin - 0.5f, $"'{name}/{t.name}' starts outside its card.");
                    Assert.LessOrEqual(r.xMax, box.xMax + 0.5f, $"'{name}/{t.name}' ends outside its card.");
                    if (t.textWrappingMode == TextWrappingModes.NoWrap && !string.IsNullOrEmpty(t.text) && name != "Stats")
                    {
                        Assert.AreNotEqual(TextOverflowModes.Overflow, t.overflowMode, $"'{name}/{t.name}' would spill.");
                    }
                }
            }
            for (int i = 1; i < rects.Count; i++) Assert.IsFalse(rects[i - 1].Overlaps(rects[i]), $"{cards[i - 1]} runs into {cards[i]}.");
        }

        [Test]
        public void TheInspectorNamesThePlaceInWords()
        {
            var lines = new List<InspectorLine>
            {
                new InspectorLine("Ground", "soil", "Terrain"),
                new InspectorLine(null, "Pellham", "Label", heading: true),
            };
            Assert.AreEqual("Pellham", CellInspector.PlaceTitle(lines));
            Assert.AreEqual("Soil", CellInspector.PlaceTitle(lines.Take(1).ToList()));
            Assert.AreEqual("", CellInspector.PlaceTitle(new List<InspectorLine>()));
        }

        [Test]
        public void ATallCellScrollsInsideTheRoomItHas()
        {
            Assert.AreEqual(300f, CellInspector.BodyHeight(300f, 0f, 34f, 0f), "No cap: all of it.");
            Assert.AreEqual(166f, CellInspector.BodyHeight(900f, 200f, 34f, 0f), "Capped: what the room leaves.");
            Assert.AreEqual(60f, CellInspector.BodyHeight(900f, 50f, 34f, 0f), "Never below a few lines.");
        }

        [Test]
        public void ASecondClickOnTheShownCellClosesTheInspector()
        {
            UiShell shell = _world.StartedShell(out int _);
            var ray = new Ray(new Vector3(20.5f, 50f, 20.5f), Vector3.down);
            CellPicker.Invalidate();
            shell.SelectAt(ray);
            Assert.IsTrue(shell.Inspector.gameObject.activeSelf);
            Assert.IsFalse(shell.Inspector.ShownTitle.StartsWith("Cell "), "No coordinates in the header.");
            shell.SelectAt(ray);
            Assert.IsFalse(shell.Inspector.gameObject.activeSelf, "The second click closed it.");
            shell.SelectAt(ray);
            shell.Escape();
            if (shell.Citizen.CitizenId.HasValue) shell.Escape();
            Assert.IsFalse(shell.Inspector.gameObject.activeSelf, "Escape closes it too.");
            CellPicker.Invalidate();
        }

        [Test]
        public void TheRecenterButtonSaysItsKeys()
        {
            UiShell shell = _world.NewShell();
            StringAssert.Contains("[Home]", shell.ShownRecenterTip);
            StringAssert.Contains("[C]", shell.ShownRecenterTip);
        }

        [Test]
        public void LoadAsksFirstAndEscapeTakesTheQuestionBack()
        {
            UiShell shell = _world.StartedShell(out int _);
            GameMenu menu = shell.Menu;
            menu.Bind(_world.Harness);
            menu.AskLoad();
            Assert.IsTrue(menu.Asking, "Load asks before it ends the running world.");
            StringAssert.Contains("Load Slot 1?", menu.ShownQuestion);
            shell.Escape();
            Assert.IsFalse(menu.Asking);
            Assert.IsTrue(_world.Harness.Running, "Nothing was loaded.");
            StringAssert.Contains("F5", menu.GetComponentsInChildren<TextMeshProUGUI>(true).First(t => t.text.StartsWith("Save")).text);
            StringAssert.Contains("F9", menu.GetComponentsInChildren<TextMeshProUGUI>(true).First(t => t.text.StartsWith("Load")).text);
        }

        [Test]
        public void TheWorkNamesAreFrozenOnBothAxes()
        {
            UiShell shell = _world.StartedShell(out int _);
            shell.RegisterTabs.Click(RegisterTab.Work);
            WorkPrioritiesPanel work = shell.Register.Work;
            List<string> names = work.ShownPinnedNames.ToList();
            Assert.Greater(names.Count, 0);
            Assert.AreEqual(work.ShownRows.Select(r => r.Split('|')[0]).Take(names.Count).Count(), names.Count);

            var rows = (RectTransform)work.transform.Find("RowsView/Rows");
            rows.anchoredPosition = new Vector2(-200f, 90f);
            work.FollowScroll();
            Assert.AreEqual(90f, work.PinnedOffset, 1e-3f, "The names follow the rows up and down, not sideways.");
        }

        [TestCase(0.59f, "59%")]
        [TestCase(0.01f, "1%")]
        public void TheEraListAndTheResearchPanelAgree(float fraction, string expected)
        {
            Assert.AreEqual(expected, ResearchPanel.Percent(fraction));
            StringAssert.Contains(expected, SettlementStatusBar.GateText("Copper", true, true, fraction, null));
        }

        [Test]
        public void AnEraIsAnnouncedOnlyWhenItChanges()
        {
            Assert.IsFalse(EraBanner.IsNewEra(false, null, "Neolithic"), "The first read of a game is the baseline.");
            Assert.IsFalse(EraBanner.IsNewEra(true, "Neolithic", "Neolithic"));
            Assert.IsTrue(EraBanner.IsNewEra(true, null, "Neolithic"));
            Assert.IsTrue(EraBanner.IsNewEra(true, "Paleolithic", "Neolithic"));
            Assert.AreEqual("A new era: Sticks and stones", EraBanner.TitleText("Sticks and stones"));
        }

        [Test]
        public void TheNewEraCardIsBuiltClosedWithAnOnwardButton()
        {
            UiShell shell = _world.NewShell();
            Assert.IsFalse(shell.EraBanner.gameObject.activeSelf);
            Assert.IsTrue(shell.EraBanner.GetComponentsInChildren<UiLever>(true).Any(l => l.Lever == Lever.CloseEraBanner));
        }

        [TestCase("ThreatBig", true)]
        [TestCase("NeutralEvent", true)]
        [TestCase("Death", false)]
        [TestCase("NegativeEvent", false)]
        public void ACardSaysWhenJumpGoesToWhereTheyArrived(string kind, bool note)
        {
            Assert.AreEqual(note, LettersPanel.JumpNote(kind, following: false) != null);
        }

        private static Rect RectIn(RectTransform space, Transform panel)
        {
            var corners = new Vector3[4];
            ((RectTransform)panel).GetWorldCorners(corners);
            Vector3 min = space.InverseTransformPoint(corners[0]);
            Vector3 max = space.InverseTransformPoint(corners[2]);
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }
    }
}
