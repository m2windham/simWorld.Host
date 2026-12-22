using System;
using System.Reflection;
using NUnit.Framework;
using SimWorld.God.View;
using SimWorldHost.UI;
using UnityEngine;

namespace SimWorldHost.Tests
{
    /// <summary>The title screen and the pinned objective: which save Continue takes, when the title shows, that
    /// its buttons are the menu's own levers and that it gives the map back, and the objective's line against a
    /// real game.</summary>
    public sealed class TitleTests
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

        [Test]
        public void ContinueTakesTheNewestSave()
        {
            var at = new DateTime?[] { new DateTime(2026, 12, 1), null, new DateTime(2026, 12, 5), new DateTime(2026, 12, 3), null };
            Assert.AreEqual(2, GameMenu.Newest(at));
            Assert.AreEqual(-1, GameMenu.Newest(new DateTime?[5]), "No file anywhere: nothing to continue.");
        }

        [TestCase(false, new string[0], true)]
        [TestCase(true, new string[0], false)]
        [TestCase(false, new[] { "-noTitle" }, false)]
        public void PlayStartsOnTheTitleUnlessTold(bool batch, string[] args, bool expected)
        {
            Assert.AreEqual(expected, UiShell.ShowsTitle(batch, args));
        }

        [Test]
        public void TheOrbitStartsWhereTheCameraIsAndCircles()
        {
            Assert.AreEqual(Vector3.zero, TitleScreen.OrbitOffset(0f));
            Vector3 half = TitleScreen.OrbitOffset(TitleScreen.OrbitSeconds * 0.5f);
            Assert.AreEqual(-2f * TitleScreen.OrbitRadius, half.x, 1e-3f);
            Assert.AreEqual(0f, half.y);
            Assert.Less(TitleScreen.OrbitOffset(TitleScreen.OrbitSeconds).magnitude, 1e-3f, "One circle comes home.");
        }

        [Test]
        public void TheTitlesButtonsAreRealLeversAndItGivesTheMapBack()
        {
            UiShell shell = _world.NewShell();
            Assert.IsFalse(shell.TitleOpen, "Built hidden: only play shows it.");

            int tags = 0;
            foreach (UiLever tag in shell.Title.GetComponentsInChildren<UiLever>(true))
            {
                tags++;
                (Type type, string member) = UiLever.Target(tag.Lever);
                Assert.IsNotEmpty(type.GetMember(member, BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static),
                    tag.name + ": " + type.Name + "." + member);
            }
            Assert.AreEqual(5, tags, "Continue, New world, Load, Options, Quit.");

            UiSelection.SelectedCell = new Vector3Int(3, 0, 4);
            shell.ShowTitle();
            Assert.IsTrue(shell.TitleOpen);
            Assert.IsTrue(MapOverlays.Hidden, "The title's backdrop shows no zones, marks or drag rectangle.");
            Assert.IsNull(UiSelection.SelectedCell, "Nor a selection.");
            shell.Menu.WorldChanged();
            Assert.IsFalse(shell.TitleOpen, "A world loaded or started closes the title.");
            Assert.IsFalse(shell.MenuOpen);
            Assert.IsFalse(MapOverlays.Hidden, "The overlays come back with the world.");
            Assert.Less(TitleScreen.BackdropViewSize, SimWorldHost.PawnMarks.MarkViewSize, "No far-map markers on the backdrop.");
        }

        [Test]
        public void TheObjectiveNamesTheNextEraAndStep()
        {
            Assert.AreEqual("Reach Classical: 2 of 5 done  ·  Next: Writing",
                ObjectiveCard.ObjectiveText("Classical", 2, 5, "Writing"));
            Assert.AreEqual("Reach Classical: 5 of 5 done", ObjectiveCard.ObjectiveText("Classical", 5, 5, null));

            UiShell shell = _world.StartedShell(out int _);
            EraOutlook era = GodViewSnapshot.Capture().Era;
            Assume.That(era.NextEraLabel, Is.Not.Null, "The start era has a next one.");
            Assert.IsTrue(shell.Objective.gameObject.activeSelf);
            StringAssert.StartsWith("Reach " + era.NextEraLabel + ": ", shell.Objective.ShownLine);
            string step = ObjectiveCard.NextStep(era, out string study, out string tip);
            StringAssert.EndsWith(step ?? "Everything it needs is done.", shell.Objective.ShownLine);
            Assert.AreEqual(tip, shell.Objective.ShownStepTip, "An unmet condition's whole line is on the hover.");
            Assert.AreEqual(study, shell.Objective.StudyTarget);
            if (study == null) return;

            shell.Objective.Study();
            Assert.AreEqual(study, GodViewSnapshot.Capture().Research.CurrentProjectDefName, "Study set the gate.");
        }
    }
}
