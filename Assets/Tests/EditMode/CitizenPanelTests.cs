using System.Collections.Generic;
using NUnit.Framework;
using SimWorld.God.View;
using SimWorld.Map.View;
using SimWorld.Sim;
using SimWorld.Work;
using SimWorldHost.UI;
using UnityEngine;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// The citizen detail (<see cref="CitizenPanel"/>): its view model turns <see cref="CitizenView"/> into
    /// lines without re-ranking the core's reasons, colours by sign, reads how near breaking a citizen is against the core's own
    /// thresholds, and with a real game shows exactly <see cref="CitizenPanel.Describe"/> of the seam's view,
    /// opened from a Citizens row or a click on the citizen's cell.
    /// </summary>
    public sealed class CitizenPanelTests
    {
        private PanelTestWorld _world;

        [SetUp]
        public void SetUp()
        {
            CoreContentBootstrap.EnsureLoaded();
            _world = new PanelTestWorld();
        }

        [TearDown]
        public void TearDown() => _world.Dispose();

        [TestCase(5f, "+5")]
        [TestCase(-3f, "−3")]
        [TestCase(-2.5f, "−2.5")]
        [TestCase(0f, "0")]
        [TestCase(0.01f, "0")]
        public void AnOffsetCarriesItsSign(float offset, string expected)
        {
            Assert.AreEqual(expected, CitizenPanel.Signed(offset));
        }

        [TestCase(4f, DetailTone.Good)]
        [TestCase(-4f, DetailTone.Bad)]
        [TestCase(0f, DetailTone.Neutral)]
        public void AReasonIsColouredBySign(float offset, DetailTone expected)
        {
            Assert.AreEqual(expected, CitizenPanel.ToneOf(offset));
        }

        [Test]
        public void StackedReasonsSayHowMany()
        {
            Assert.AreEqual("slept outside x2", CitizenPanel.ThoughtText("slept outside", 2));
            Assert.AreEqual("ate without table", CitizenPanel.ThoughtText("ate without table", 1));
        }

        [TestCase(0.62f, "comfortable", DetailTone.Good, "Well above breaking")]
        [TestCase(0.50f, "steady", DetailTone.Good, "A fair way above breaking")]
        [TestCase(0.40f, "close to low spirits", DetailTone.Neutral, "a little more weight")]
        [TestCase(0.30f, "low spirits", DetailTone.Bad, "An outburst could come")]
        [TestCase(0.15f, "near breaking", DetailTone.Bad, "A bad breakdown could come")]
        [TestCase(0.05f, "at breaking point", DetailTone.Bad, "Anything could set them off")]
        public void BreakRiskIsReadAgainstTheCoresThresholds(float mood, string expected, DetailTone tone, string tipHas)
        {
            Assert.AreEqual(expected, CitizenPanel.BreakRiskText(mood, 0.35f, 0.20f, 0.10f, out DetailTone got));
            Assert.AreEqual(tone, got);
            // The face is one short phrase; what it could lead to is on the hover.
            Assert.LessOrEqual(expected.Length, 20, "The Spirits value fits on one line.");
            StringAssert.Contains(tipHas, CitizenPanel.BreakRiskTip(mood, 0.35f, 0.20f, 0.10f));
        }

        [TestCase("researching.", "researching")]
        [TestCase("hauling wood", "hauling wood")]
        [TestCase("thinking...", "thinking...")]
        [TestCase(null, null)]
        public void DoingDropsTheSentencesFullStop(string activity, string expected)
        {
            Assert.AreEqual(expected, CitizenPanel.DoingText(activity));
        }

        [Test]
        public void NoMoodNoBreakLine()
        {
            Assert.IsNull(CitizenPanel.BreakRiskText(null, 0.35f, 0.2f, 0.1f, out _));
            Assert.IsNull(CitizenPanel.BreakRiskText(0.5f, null, null, null, out _));
        }

        [Test]
        public void AnIllnessRacingImmunitySaysWhoIsAhead()
        {
            DetailLine losing = CitizenPanel.HediffLineText("flu", null, 0.5f, 0.3f, 1f, false, true, 0f, true);
            Assert.AreEqual("flu | immunity 30% vs severity 50%, losing, tended", losing.ToString());
            Assert.AreEqual(DetailTone.Bad, losing.Tone);

            DetailLine winning = CitizenPanel.HediffLineText("infection", "left leg", 0.2f, 0.6f, 0.8f, true, false, 0f, true);
            Assert.AreEqual("infection (left leg) | immunity 60% vs severity 25%, recovering, needs tending", winning.ToString());
            Assert.AreEqual(DetailTone.Neutral, winning.Tone);
        }

        [Test]
        public void AWoundSaysItBleedsAndWantsCare()
        {
            DetailLine cut = CitizenPanel.HediffLineText("cut", "torso", 3f, null, null, true, false, 0.2f, true);
            Assert.AreEqual("cut (torso) | bleeding, needs tending", cut.ToString());
            Assert.AreEqual(DetailTone.Bad, cut.Tone);
        }

        [TestCase(0.1f, CitizenFidelity.Tracked, "10%", DetailTone.Bad)]
        [TestCase(0.5f, CitizenFidelity.Coarse, "~50%", DetailTone.Neutral)]
        [TestCase(0.9f, CitizenFidelity.Tracked, "90%", DetailTone.Good)]
        [TestCase(0.9f, CitizenFidelity.NotTracked, "—", DetailTone.Muted)]
        public void ANeedIsMeasuredAndRedWhenLow(float level, CitizenFidelity fidelity, string value, DetailTone tone)
        {
            DetailLine line = CitizenPanel.NeedText("Food", level, fidelity);
            Assert.AreEqual(value, line.Value);
            Assert.AreEqual(tone, line.Tone);
        }

        [TestCase(7, Passion.Major, false, "7, devoted")]
        [TestCase(5, Passion.Minor, false, "5, keen")]
        [TestCase(3, Passion.None, false, "3")]
        [TestCase(0, Passion.None, true, "unable")]
        public void ASkillIsItsLevelAndPassion(int level, Passion passion, bool disabled, string expected)
        {
            Assert.AreEqual(expected, CitizenPanel.SkillText(level, passion, disabled));
        }

        [Test]
        public void ASkillInItsGroupReadsAsItsNameAndLevel()
        {
            Assert.AreEqual("close fighting 7, keen", CitizenPanel.SkillEntry("close fighting", 7, Passion.Minor, false));
            Assert.AreEqual("artistry (unable)", CitizenPanel.SkillEntry("artistry", 0, Passion.Major, true));
        }

        [Test]
        public void EverySkillHasOneGroup()
        {
            var seen = new HashSet<string>();
            foreach ((string _, string[] skills) in CitizenPanel.SkillGroups)
            {
                foreach (string skill in skills) Assert.IsTrue(seen.Add(skill), skill + " is in two groups.");
            }
            foreach (SimWorld.Work.SkillDef def in SimWorld.Defs.DefDatabase<SimWorld.Work.SkillDef>.AllDefs)
            {
                Assert.IsTrue(seen.Contains(def.defName), def.defName + " is in no group, so it would fall under Other.");
            }
            Assert.AreEqual(seen.Count, SimWorld.Defs.DefDatabase<SimWorld.Work.SkillDef>.DefCount, "Every grouped skill is shipped.");
        }

        // ---- with a real game ----

        [Test]
        public void TheRosterRowOpensTheSeamsCitizenWorstReasonFirst()
        {
            Assert.IsNull(Find.CurrentGame, "Precondition: no world in EditMode.");
            UiShell shell = _world.StartedShell(out int tile);
            for (int i = 0; i < 600; i++) Find.TickManager.DoSingleTick(); // thoughts need a few ticks to form

            shell.RegisterTabs.Click(RegisterTab.Citizens);
            SettlementRoster roster = GodViewSnapshot.CitizensOf(tile);
            Assert.Greater(roster.Citizens.Count, 0);
            int id = roster.Citizens[0].ThingId;

            Assert.IsTrue(shell.Register.Roster.ClickRow(id), "The row is on screen and clickable.");
            Assert.AreEqual(id, shell.Citizen.CitizenId);

            CitizenView view = GodViewSnapshot.Citizen(id);
            Assert.IsNotNull(view);
            var expected = new List<string>();
            foreach (DetailLine l in CitizenPanel.Describe(view)) expected.Add(l.ToString());
            var shown = new List<string>();
            foreach (DetailLine l in shell.Citizen.ShownLines) shown.Add(l.ToString());
            CollectionAssert.AreEqual(expected, shown);
            Assert.AreEqual(view.FullName, shell.Citizen.ShownTitle);

            // The reasons, the same ones stacked (UI round 2), worst first, each with its signed offset.
            int at = shown.FindIndex(l => l == "Mood" || l.StartsWith("Mood | "));
            Assert.GreaterOrEqual(at, 0, "There is a mood section.");
            Assert.AreEqual(1, shown.FindAll(l => l == "Mood" || l.StartsWith("Mood | ")).Count, "Mood is drawn once, as its heading.");
            var reasons = CitizenPanel.ReasonLines(view.Thoughts);
            for (int i = 0; i < reasons.Count; i++)
            {
                string line = CitizenPanel.ThoughtText(reasons[i].Label, reasons[i].Count) + " | " + CitizenPanel.Signed(reasons[i].Offset);
                Assert.Contains(line, shown);
                Assert.AreEqual(1, shown.FindAll(l => l == line).Count, reasons[i].Label + " is one line.");
                if (i > 0) Assert.LessOrEqual(reasons[i - 1].Offset, reasons[i].Offset, "Worst first.");
            }
            for (int i = 1; i < view.Thoughts.Count; i++)
            {
                Assert.LessOrEqual(view.Thoughts[i - 1].MoodOffset, view.Thoughts[i].MoodOffset, "The core lists worst first.");
            }
            if (view.MoodLevel.HasValue && view.BreakThresholdMinor.HasValue)
            {
                Assert.IsTrue(shown.Exists(s => s.StartsWith(CitizenPanel.SpiritsLabel + " | ")), "Their spirits are drawn.");
            }

            // Know-how: the skills in their groups, each skill once, never as the source game's twelve rows.
            int knowHow = shown.IndexOf(CitizenPanel.KnowHowHeading);
            Assert.GreaterOrEqual(knowHow, 0, "There is a know-how section.");
            string skillText = string.Join("\n", shown.GetRange(knowHow + 1, shown.Count - knowHow - 1));
            foreach (SkillLine skill in view.Skills)
            {
                Assert.IsFalse(shown.Exists(s => s.StartsWith(skill.Label + " | ")), skill.Label + " has a row of its own.");
                StringAssert.Contains(CitizenPanel.SkillEntry(skill.Label, skill.Level, skill.Passion, skill.TotallyDisabled), skillText);
            }

            shell.Escape();
            Assert.IsNull(shell.Citizen.CitizenId, "Escape closes the detail.");
        }

        [Test]
        public void AClickOnACitizensCellFindsThem()
        {
            Assert.IsNull(Find.CurrentGame, "Precondition: no world in EditMode.");
            _world.StartedShell(out int tile);
            MapViewSnapshot map = MapViewSnapshot.Capture();
            SettlementRoster roster = GodViewSnapshot.CitizensOf(tile);
            var ids = new HashSet<int>();
            foreach (CitizenLine c in roster.Citizens) ids.Add(c.ThingId);

            PawnView citizen = null;
            foreach (PawnView p in map.Pawns) if (ids.Contains(p.ThingId)) { citizen = p; break; }
            Assert.IsNotNull(citizen, "A founder stands on the map.");

            int? found = UiShell.CitizenOn(map, citizen.Position.x, citizen.Position.z);
            Assert.IsTrue(found.HasValue && ids.Contains(found.Value));
            Assert.IsNull(UiShell.CitizenOn(map, -5, -5), "Nobody stands off the map.");
        }

        [Test]
        public void WhileACitizenIsOpenTheRegisterEndsLeftOfThem()
        {
            UiShell shell = _world.StartedShell(out int tile);
            shell.RegisterTabs.Click(RegisterTab.Work);
            var register = (RectTransform)shell.Register.transform;
            float wide = register.offsetMax.x;

            shell.ShowCitizen(GodViewSnapshot.CitizensOf(tile).Citizens[0].ThingId);
            shell.MakeRoomForCitizen();
            Assert.LessOrEqual(register.offsetMax.x, -CitizenPanel.Width, "The grid is not under the citizen.");

            shell.Citizen.Close();
            shell.MakeRoomForCitizen();
            Assert.AreEqual(wide, register.offsetMax.x, 1e-3f, "Closed: the register has the width back.");
        }
    }
}
