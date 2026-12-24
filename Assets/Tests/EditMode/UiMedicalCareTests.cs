using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SimWorld.Health;
using SimWorld.Map.View;
using SimWorld.Sim;
using SimWorldHost.UI;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// Medical care under the build panel's Care list: one button per setting the core has, each tagged
    /// with <see cref="MapCommands.SetMedicalCare"/>, and a click sets the open map's own setting and shows
    /// the core's reason.
    /// </summary>
    public sealed class UiMedicalCareTests
    {
        private const string ButtonTypeName = "UnityEngine.UI.Button";

        private readonly List<GameObject> _created = new List<GameObject>();

        [SetUp]
        public void SetUp() => CoreContentBootstrap.EnsureLoaded();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _created) Object.DestroyImmediate(go);
            _created.Clear();
        }

        [TestCase(MedicalCareCategory.NoCare, "No care")]
        [TestCase(MedicalCareCategory.NoMeds, "No medicine")]
        [TestCase(MedicalCareCategory.HerbalOrWorse, "Herbal only")]
        [TestCase(MedicalCareCategory.NormalOrWorse, "Normal or less")]
        [TestCase(MedicalCareCategory.Best, "Best medicine")]
        public void LabelsArePlainWords(MedicalCareCategory category, string label)
        {
            Assert.AreEqual(label, BuildPanel.CareLabel(category));
        }

        [Test]
        public void ThereIsOneTaggedButtonPerSetting()
        {
            CollectionAssert.AreEqual(Enum.GetValues(typeof(MedicalCareCategory)), BuildPanel.MedicalCareOptions);
            BuildPanel panel = NewPanel();
            UiLever[] tags = panel.GetComponentsInChildren<UiLever>(true).Where(t => t.Lever == Lever.SetMedicalCare).ToArray();
            Assert.AreEqual(BuildPanel.MedicalCareOptions.Length, tags.Length);
            Assert.AreEqual((typeof(MapCommands), nameof(MapCommands.SetMedicalCare)), UiLever.Target(Lever.SetMedicalCare));
        }

        [Test]
        public void WithNoMapTheCoresReasonIsShown()
        {
            BuildPanel panel = NewPanel();
            MapCommandResult result = panel.SetMedicalCare(MedicalCareCategory.NoMeds);
            Assert.AreEqual(MapCommandOutcome.NoMap, result.Outcome);
            Assert.AreEqual(result.Reason, panel.ShownFeedback);
        }

        [Test]
        public void EachButtonSetsTheOpenMapsMedicalCare()
        {
            Assert.IsNull(Find.CurrentGame, "Precondition: no world in EditMode.");
            try
            {
                var harnessGo = new GameObject("MedicalCareTest.Harness");
                _created.Add(harnessGo);
                SimHarness harness = harnessGo.AddComponent<SimHarness>();
                harness.StartGame();
                Assert.IsTrue(harness.Running, harness.Status);
                SimWorld.Map.Map map = Find.God.Attention.FocusedSettlement.InteriorMap;

                BuildPanel panel = NewPanel();
                panel.ShowSection(BuildSection.Care);
                foreach (MedicalCareCategory category in BuildPanel.MedicalCareOptions.Reverse())
                {
                    Click(panel, "Care " + category);
                    Assert.AreEqual(category, map.medicalCare, $"The '{BuildPanel.CareLabel(category)}' button set the map's own care.");
                    StringAssert.StartsWith("Medical care set to ", panel.ShownFeedback, "The core's reason names the setting, in plain words.");
                    StringAssert.DoesNotContain(category.ToString(), panel.ShownFeedback, "No enum name reaches the player.");
                    Assert.AreEqual(category, MapViewSnapshot.CaptureLevers().MedicalCare, "The read agrees with the map.");
                    StringAssert.StartsWith(BuildPanel.CareInForce + BuildPanel.CareLabel(category), panel.ShownMode,
                        "The setting in force, read back from the core.");
                }
            }
            finally
            {
                Find.Reset();
            }
        }

        private static void Click(BuildPanel panel, string name)
        {
            UiLever tag = panel.GetComponentsInChildren<UiLever>(true).FirstOrDefault(t => t.gameObject.name == name);
            Assert.IsTrue(tag != null, $"No button named '{name}'.");
            Assert.IsTrue(tag.gameObject.activeInHierarchy, $"'{name}' is not on screen.");
            Component button = Array.Find(tag.GetComponents<Component>(), c => c.GetType().FullName == ButtonTypeName);
            object onClick = button.GetType().GetProperty("onClick").GetValue(button);
            onClick.GetType().GetMethod("Invoke", Type.EmptyTypes).Invoke(onClick, null);
        }

        private BuildPanel NewPanel()
        {
            var go = new GameObject("BuildPanelTest", typeof(RectTransform));
            _created.Add(go);
            BuildPanel panel = go.AddComponent<BuildPanel>();
            panel.Build();
            return panel;
        }
    }
}
