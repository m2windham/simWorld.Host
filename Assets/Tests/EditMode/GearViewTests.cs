using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using NUnit.Framework;
using SimWorld.Defs;
using SimWorld.God.View;
using SimWorld.Map.View;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Things;
using SimWorldHost.UI;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// The gear-view round: what a person carries and wears (<see cref="CitizenView.Gear"/>) in the citizen panel and
    /// the cell inspector, worded once in <see cref="GearText"/>, with the core's label, era and wear; and the era
    /// panel's goals as the core's own <see cref="EraConditionLine.Text"/>; and the naming-round-3 words that did not
    /// fit where they are drawn (a know-how entry broken in two, "Later" in a work cell, "Speed 5" in the time panel).
    /// </summary>
    public sealed class GearViewTests
    {
        private PanelTestWorld _world;

        [SetUp]
        public void SetUp()
        {
            CoreContentBootstrap.EnsureLoaded();
            _world = new PanelTestWorld();
        }

        [TearDown]
        public void TearDown()
        {
            UiSelection.SelectedCell = null;
            _world.Dispose();
        }

        /// <summary>A <see cref="GearView"/> as the core would hand it; its constructor is internal.</summary>
        private static GearView Gear(string label, GearSlot slot, float hp, string era) =>
            (GearView)Activator.CreateInstance(typeof(GearView), BindingFlags.NonPublic | BindingFlags.Instance, null,
                new object[] { "Def_" + label, label, null, slot, hp, era, era }, CultureInfo.InvariantCulture);

        // ---- the words ----

        [TestCase("recurve bow", "Bronze age", 1f, "recurve bow (Bronze age)")]
        [TestCase("shirt", null, 1f, "shirt")]
        [TestCase("parka", null, 0.4f, "parka (40%)")]
        [TestCase("hide coat", "Agrarian", 0.62f, "hide coat (Agrarian, 62%)")]
        [TestCase("hide coat", "Agrarian", 0.996f, "hide coat (Agrarian)")]
        public void TheCompactLineSaysTheEraAndOnlyRealWear(string label, string era, float hp, string expected)
        {
            Assert.AreEqual(expected, GearText.Compact(label, era, hp));
        }

        [TestCase("Bronze age", 0.92f, "Bronze age · 92%")]
        [TestCase(null, 1f, "100%")]
        [TestCase("", 0.4f, "40%")]
        public void ThePanelValueIsTheEraAndTheCondition(string era, float hp, string expected)
        {
            Assert.AreEqual(expected, GearText.State(era, hp));
        }

        [Test]
        public void TheWeaponIsMarkedAsInHand()
        {
            Assert.AreEqual("bronze spear (in hand)", GearText.Name("bronze spear", GearSlot.Weapon));
            Assert.AreEqual("leather tunic", GearText.Name("leather tunic", GearSlot.Apparel));
        }

        [TestCase(0.49f, true)]
        [TestCase(0.5f, false)]
        [TestCase(1f, false)]
        public void UnderHalfIsWornOut(float hp, bool worn)
        {
            Assert.AreEqual(worn, GearText.IsWorn(hp));
        }

        [Test]
        public void ThePanelListsEachPieceInTheCoresOrderWornOutInRed()
        {
            var gear = new List<GearView>
            {
                Gear("bronze spear", GearSlot.Weapon, 1f, "Bronze age"),
                Gear("parka", GearSlot.Apparel, 0.4f, null),
                Gear("hide coat", GearSlot.Apparel, 0.8f, "Agrarian"),
            };
            List<DetailLine> lines = CitizenPanel.GearLines(gear);
            CollectionAssert.AreEqual(new[]
            {
                "Gear | era · condition",
                "bronze spear (in hand) | Bronze age · 100%",
                "parka | 40%",
                "hide coat | Agrarian · 80%",
            }, lines.ConvertAll(l => l.ToString()));
            Assert.AreEqual(DetailTone.Heading, lines[0].Tone);
            Assert.AreEqual(DetailTone.Neutral, lines[1].Tone);
            Assert.AreEqual(DetailTone.Bad, lines[2].Tone, "Worn out is drawn in the refusal colour.");
        }

        [Test]
        public void SomeoneWithNothingIsSaidToHaveNothing()
        {
            List<DetailLine> lines = CitizenPanel.GearLines(Array.Empty<GearView>());
            Assert.AreEqual(2, lines.Count);
            Assert.AreEqual(GearText.Nothing, lines[1].Label);
            Assert.AreEqual(DetailTone.Muted, lines[1].Tone);
        }

        [Test]
        public void ACitizenOnTheCellShowsTheCoresGearNotDefNames()
        {
            var blank = (PawnView)FormatterServices.GetUninitializedObject(typeof(PawnView));
            var gear = new List<GearView>
            {
                Gear("recurve bow", GearSlot.Weapon, 1f, "Bronze age"),
                Gear("parka", GearSlot.Apparel, 0.4f, null),
                Gear("shirt", GearSlot.Apparel, 1f, null),
            };
            var lines = new List<InspectorLine>();
            CellInspector.DescribePawn(blank, lines, gear);

            Assert.IsTrue(lines.Exists(l => l.Text == "Holding: recurve bow (Bronze age)"));
            Assert.IsTrue(lines.Exists(l => l.Text == "Wearing: parka (40%), shirt"));
            foreach (InspectorLine l in lines)
            {
                if (l.Label != "Holding" && l.Label != "Wearing") continue;
                Assert.AreEqual(nameof(CitizenView.Gear), l.Source);
                Assert.IsNotNull(typeof(CitizenView).GetProperty(l.Source), "The seam carries it.");
            }

            lines.Clear();
            CellInspector.DescribePawn(blank, lines, Array.Empty<GearView>());
            Assert.IsTrue(lines.Exists(l => l.Text == GearText.Nothing));
        }

        // ---- with a real game ----

        [Test]
        public void AnArmedCitizensGearReachesThePanelAndTheInspector()
        {
            Assert.IsNull(Find.CurrentGame, "Precondition: no world in EditMode.");
            UiShell shell = _world.StartedShell(out int tile);
            MapViewSnapshot map = MapViewSnapshot.Capture();
            var ids = new HashSet<int>();
            foreach (CitizenLine c in GodViewSnapshot.CitizensOf(tile).Citizens) ids.Add(c.ThingId);
            PawnView citizen = null;
            foreach (PawnView p in map.Pawns)
            {
                if (!ids.Contains(p.ThingId)) continue;
                int here = 0;
                foreach (PawnView q in map.Pawns) if (q.Position.x == p.Position.x && q.Position.z == p.Position.z) here++;
                if (here == 1) { citizen = p; break; }
            }
            Assert.IsNotNull(citizen, "A founder stands alone on a cell.");

            // Through the core, as a smith's spear would reach them: a bronze spear in hand, a worn-down garment.
            Pawn pawn = null;
            foreach (Pawn p in Find.God.Attention.FocusedSettlement.InteriorMap.mapPawns.AllPawnsSpawned)
            {
                if (p.thingIDNumber == citizen.ThingId) pawn = p;
            }
            Assert.IsNotNull(pawn);
            foreach (ThingWithComps held in new List<ThingWithComps>(pawn.equipment.AllEquipmentListForReading)) pawn.equipment.RemoveEquipment(held);
            ThingDef spear = DefDatabase<ThingDef>.GetNamed("MeleeWeapon_Spear");
            pawn.equipment.AddEquipment((ThingWithComps)ThingMaker.MakeThing(spear, DefDatabase<ThingDef>.GetNamed("Bronze")));
            if (pawn.apparel.WornApparel.Count == 0)
            {
                ThingDef coat = DefDatabase<ThingDef>.GetNamed("Apparel_HideArmor");
                pawn.apparel.Wear((ThingWithComps)ThingMaker.MakeThing(coat, coat.MadeFromStuff ? SimWorld.Crafting.GenStuff.DefaultStuffFor(coat) : null));
            }
            Thing worn = pawn.apparel.WornApparel[0];
            worn.HitPoints = Mathf.RoundToInt(worn.MaxHitPoints * 0.4f);

            CitizenView view = GodViewSnapshot.Citizen(citizen.ThingId);
            Assert.AreEqual(GearSlot.Weapon, view.Gear[0].Slot, "The weapon first.");
            StringAssert.StartsWith("bronze ", view.Gear[0].Label, "The core says what it is made of.");

            // The panel: the heading, then every piece in the core's order with its era and condition.
            shell.ShowCitizen(citizen.ThingId);
            var shown = new List<string>();
            foreach (DetailLine l in shell.Citizen.ShownLines) shown.Add(l.ToString());
            int at = shown.IndexOf(GearText.Heading + " | " + GearText.HeadingKey);
            Assert.GreaterOrEqual(at, 0, "There is a gear section.");
            for (int i = 0; i < view.Gear.Count; i++)
            {
                GearView g = view.Gear[i];
                Assert.AreEqual(GearText.Name(g.Label, g.Slot) + " | " + GearText.State(g.EraLabel, g.HitPointsFraction), shown[at + 1 + i]);
            }
            GearView wornView = view.Gear[1];
            Assert.AreEqual(GearSlot.Apparel, wornView.Slot);
            Assert.AreEqual(0.4f, wornView.HitPointsFraction, 0.02f, "The first thing worn is the one worn down.");
            StringAssert.EndsWith("40%", shown[at + 2], "The worn-down garment reads 40%.");
            Assert.AreEqual(DetailTone.Bad, shell.Citizen.ShownLines[at + 2].Tone);

            // The inspector on their cell: the same pieces, compact, from the citizen view.
            shell.Citizen.Close();
            UiSelection.SelectedCell = new Vector3Int(citizen.Position.x, 0, citizen.Position.z);
            shell.RefreshInspector();
            var texts = new List<string>();
            foreach (InspectorLine l in shell.Inspector.ShownLines) texts.Add(l.Text);
            CollectionAssert.Contains(texts, "Holding: " + GearText.HeldLine(view.Gear));
            CollectionAssert.Contains(texts, "Wearing: " + GearText.WornLine(view.Gear));
            StringAssert.Contains("40%)", GearText.WornLine(view.Gear), "The worn piece says how worn.");
        }

        [Test]
        public void TheEraPanelShowsTheCoresGoalLinesWhole()
        {
            UiShell shell = _world.StartedShell(out int _);
            shell.StatusBar.ToggleGates();
            EraOutlook era = GodViewSnapshot.Capture().Era;
            Assert.Greater(era.Conditions.Count, 0, "Precondition: the first era has a goal.");
            IReadOnlyList<string> shown = shell.StatusBar.EraPanel.ShownConditions;
            Assert.AreEqual(era.Conditions.Count, shown.Count);
            for (int i = 0; i < shown.Count; i++)
            {
                StringAssert.EndsWith(era.Conditions[i].Text, shown[i]);
                StringAssert.DoesNotContain(" needed)", shown[i], "No host-made \"(N now, M needed)\".");
            }
        }

        // ---- naming round 3: the words fit where they are drawn ----

        /// <summary>The shell's canvas as world space at the 1280x720 reference size (1920x1080 scales to it), so its
        /// layout runs in EditMode.</summary>
        private static RectTransform ReferenceCanvas(UiShell shell)
        {
            Canvas canvas = shell.GetComponentInChildren<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            var space = (RectTransform)canvas.transform;
            space.sizeDelta = new Vector2(1280f, 720f);
            return space;
        }

        private static float WidthOf(TextMeshProUGUI text)
        {
            var corners = new Vector3[4];
            ((RectTransform)text.transform).GetWorldCorners(corners);
            return ((RectTransform)text.canvas.transform).InverseTransformVector(corners[2] - corners[0]).x;
        }

        [TestCase("Speed 5")]
        [TestCase("Paused")]
        public void TheTimePanelStateIsWholeOnOneLine(string state)
        {
            UiShell shell = _world.NewShell();
            ReferenceCanvas(shell);
            TextMeshProUGUI text = shell.TimeControls.GetComponentsInChildren<TextMeshProUGUI>(true).First(t => t.name == "State");
            text.text = state;
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)shell.TimeControls.transform);
            Assert.AreEqual(TextWrappingModes.NoWrap, text.textWrappingMode, "Never wrapped onto a second line that is cut.");
            Assert.GreaterOrEqual(WidthOf(text) + 0.5f, text.preferredWidth, state + " fits its slot.");
        }

        [Test]
        public void EveryOrderWordFitsItsWorkCell()
        {
            UiShell shell = _world.StartedShell(out int _);
            ReferenceCanvas(shell);
            shell.RegisterTabs.Click(RegisterTab.Work);
            ScrollRect scroll = shell.Register.Work.transform.Find("RowsView").GetComponent<ScrollRect>();
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(scroll.content);
            Transform cell = scroll.content.GetComponentsInChildren<Transform>(false).First(t => t.name == "Cell");
            TextMeshProUGUI label = cell.GetComponentInChildren<Button>(true).GetComponentInChildren<TextMeshProUGUI>(true);
            Assert.AreEqual(TextWrappingModes.NoWrap, label.textWrappingMode);
            for (int priority = 1; priority <= 4; priority++)
            {
                label.text = WorkPrioritiesPanel.PriorityText(priority);
                Assert.GreaterOrEqual(WidthOf(label) + 0.5f, label.preferredWidth, label.text + " fits its cell.");
            }
        }

        [Test]
        public void EachKnowHowEntryStaysOnOneLine()
        {
            UiShell shell = _world.StartedShell(out int tile);
            ReferenceCanvas(shell);
            shell.ShowCitizen(GodViewSnapshot.CitizensOf(tile).Citizens[0].ThingId);
            ScrollRect scroll = shell.Citizen.GetComponentInChildren<ScrollRect>(true);
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)shell.Citizen.transform);
            LayoutRebuilder.ForceRebuildLayoutImmediate(scroll.content);
            int lists = 0;
            foreach (Transform row in scroll.content)
            {
                if (!row.gameObject.activeSelf) continue;
                TextMeshProUGUI value = row.GetComponentsInChildren<TextMeshProUGUI>(false).FirstOrDefault(t => t.name == "Value");
                if (value == null || value.text.IndexOf('\n') < 0) continue;
                lists++;
                // Unconstrained, a value is as wide as its widest entry; drawn at least that wide, none breaks.
                Assert.GreaterOrEqual(WidthOf(value) + 0.5f, value.preferredWidth, "An entry of '" + value.text + "' breaks in two.");
            }
            Assert.Greater(lists, 0, "Precondition: the know-how groups are drawn.");
        }
    }
}
