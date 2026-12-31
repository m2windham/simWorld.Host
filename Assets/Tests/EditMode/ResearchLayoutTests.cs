using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using SimWorld.God.View;
using SimWorldHost.UI;
using TMPro;
using UnityEngine;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// The research page's layout (the owner's playtest, 2026-12-30: "research looks messy"): four groups under ruled
    /// headings, Studying first; one line of fixed columns per project, the age's mark in a column of its own with its
    /// reason on hover; the locked fold says what a click does; and at 120% text every cut line still has room to draw
    /// and every name in Next fits its column.
    /// </summary>
    public sealed class ResearchLayoutTests
    {
        private const float Big = 1.2f;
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
            UiStyle.SetTextScale(1f);
            _world.Dispose();
        }

        private static ResearchProjectOption Option(bool asks = false, bool gate = false, bool current = false, bool canStart = true,
            float progress = 0f, float? days = null, params string[] lockedBehind)
        {
            ConstructorInfo ctor = typeof(ResearchProjectOption)
                .GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic)
                .Single(c => c.GetParameters().Length == 14);
            return (ResearchProjectOption)ctor.Invoke(new object[]
            {
                "Pottery", "Pottery", "Fire clay into pots.", 250f, null, current, false, canStart, progress,
                (IReadOnlyList<string>)new List<string>(lockedBehind), days, 1870f, asks, gate,
            });
        }

        [Test]
        public void TheMarkHasItsOwnColumnAndItsReasonOnHover()
        {
            ResearchProjectOption gate = Option(gate: true);
            Assert.AreEqual("Next era", ResearchPanel.TagText(gate), "A tag, capitalised.");
            Assert.AreEqual("Cost 1870", ResearchPanel.StateColumn(gate), "The state column carries no mark.");
            Assert.AreEqual(ResearchTerms.StateCore(gate) + "  ·  next era", ResearchTerms.StateText(gate),
                "Read across the columns, the row says what it did before.");
            StringAssert.StartsWith("Next era", ResearchTerms.MarkTip(gate));
            StringAssert.StartsWith("Era goal", ResearchTerms.MarkTip(Option(asks: true)));
            Assert.IsNull(ResearchPanel.TagText(Option()));
            Assert.IsNull(ResearchTerms.MarkTip(Option()));
            StringAssert.StartsWith("Needs Fire", ResearchPanel.StateColumn(Option(canStart: false, lockedBehind: new[] { "Fire", "Clay" })));
        }

        [Test]
        public void ThePageIsStudyingThenNextThenLockedThenDone()
        {
            UiShell shell = _world.StartedShell(out _);
            shell.RegisterTabs.Click(RegisterTab.Research);
            ResearchPanel panel = shell.Register.Research;
            ResearchOverview research = GodViewSnapshot.Capture().Research;

            Assert.AreEqual(ResearchPanel.CurrentHeading, panel.ShownHeadings[0], "Studying leads, with or without a project.");
            Assert.AreEqual(ResearchPanel.CurrentText(research), panel.ShownCurrent);
            bool anyNext = research.Projects.Any(p => ResearchPanel.GroupOf(p) == ResearchPanel.Group.Available);
            Assert.AreEqual(anyNext, panel.ShownHeadings.Contains(ResearchPanel.AvailableHeading));
            int locked = ResearchPanel.LockedCount(research.Projects);
            if (locked > 0)
            {
                Assert.AreEqual(ResearchPanel.LockedHeading(locked, false), panel.ShownHeadings.Last());
                Assert.AreEqual(ResearchPanel.LockedTip(false), panel.ShownLockedTip, "Folded: its hover says a click shows them.");
                Assert.IsTrue(panel.ClickLockedHeading());
                Assert.AreEqual(ResearchPanel.LockedTip(true), panel.ShownLockedTip);
            }

            // Every project on the page carries its long words on its name's hover.
            foreach (ResearchProjectOption p in ResearchPanel.Rows(research.Projects, panel.LockedOpen))
                Assert.AreEqual(ResearchPanel.RowTip(p), panel.ShownTip(p.DefName), p.Label + ": the description and cost go on hover.");

            // The age icon leads each row wherever the project's age has art.
            bool art = research.Projects.Any(p => !p.IsFinished && UiArt.Icon(UiArt.Eras, p.EraDefName) != null);
            if (art) Assert.Greater(panel.ShownIcons, 0, "Rows lead with their age's icon.");
        }

        [Test]
        public void At120PercentEveryLineDrawsAndTheNamesFitTheirColumn()
        {
            UiShell shell = _world.StartedShell(out _);
            Canvas canvas = shell.GetComponentInChildren<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            ((RectTransform)canvas.transform).sizeDelta = UiStyle.ReferenceResolution;
            shell.RegisterTabs.Click(RegisterTab.Research);
            ResearchPanel panel = shell.Register.Research;
            panel.ClickLockedHeading();

            shell.Release.Text.SetScale(Big);
            shell.Refresh();
            for (int i = 0; i < 3; i++)
            {
                Canvas.ForceUpdateCanvases();
                shell.Release.Text.Walk();
            }
            Canvas.ForceUpdateCanvases();

            int lines = 0;
            foreach (TextMeshProUGUI t in panel.GetComponentsInChildren<TextMeshProUGUI>(false))
            {
                if (!TextScaler.Cuts(t) || string.IsNullOrEmpty(t.text)) continue;
                float box = ((RectTransform)t.transform).rect.height - t.margin.y - t.margin.w;
                Assert.LessOrEqual(UiStyle.LineHeight(t.font, t.fontSize), box + 0.01f, "'" + t.name + "' (\"" + t.text + "\") would draw blank.");
                lines++;
                if (t.name == "Label" && t.color == UiStyle.Ink)
                {
                    float width = ((RectTransform)t.transform).rect.width;
                    Assert.LessOrEqual(t.GetPreferredValues(t.text).x, width + 0.5f, "\"" + t.text + "\" fits its column at 120%.");
                }
            }
            Assert.Greater(lines, 3, "Precondition: the page's lines were checked.");
        }
    }
}
