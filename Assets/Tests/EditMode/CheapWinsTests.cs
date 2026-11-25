using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SimWorld.Sim;
using SimWorldHost.UI;
using UnityEngine;
using UnityEngine.UI;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// The cheap wins of the 2026-11-24 UX and graphics plans: the work grid's column names, decisions that
    /// wait for the player, the research pick, autosave, the map edge, pawn markers and outfit colours.
    /// </summary>
    public sealed class CheapWinsTests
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

        // ---- 1. work grid headers ----

        [Test]
        public void TheWorkColumnNamesFollowWhereTheScrollLeavesTheRows()
        {
            UiShell shell = _world.StartedShell(out int _);
            shell.RegisterTabs.Click(RegisterTab.Work);
            WorkPrioritiesPanel work = shell.Register.Work;
            ScrollRect scroll = work.transform.Find("RowsView").GetComponent<ScrollRect>();

            // The panel follows a position the rows were asked for, then the scroll clamps them back and says
            // so (its LateUpdate): the names must end where the rows end, not where they were asked to go.
            scroll.content.anchoredPosition = new Vector2(-5000f, 0f);
            work.FollowScroll();
            scroll.content.anchoredPosition = new Vector2(-40f, 0f);
            scroll.onValueChanged.Invoke(scroll.normalizedPosition);
            Assert.AreEqual(UiStyle.Padding - 40f, work.HeaderOffset, 1e-3f);
        }

        [Test]
        public void EveryWorkColumnNameSitsOverItsCells()
        {
            UiShell shell = _world.StartedShell(out int _);
            shell.RegisterTabs.Click(RegisterTab.Work);
            WorkPrioritiesPanel work = shell.Register.Work;
            var panel = (RectTransform)work.transform;
            ScrollRect scroll = work.transform.Find("RowsView").GetComponent<ScrollRect>();
            scroll.content.anchoredPosition = new Vector2(-90f, 0f);
            work.FollowScroll();
            LayoutRebuilder.ForceRebuildLayoutImmediate(panel);
            work.FollowScroll();

            List<RectTransform> headers = work.transform.Find("ColumnsView/Columns").Cast<RectTransform>()
                .Where(t => t.name == "Column" && t.gameObject.activeSelf).ToList();
            RectTransform firstRow = scroll.content.Cast<RectTransform>().First(t => t.name == "Citizen" && t.gameObject.activeSelf);
            List<RectTransform> cells = firstRow.Cast<RectTransform>().Where(t => t.name == "Cell" && t.gameObject.activeSelf).ToList();

            Assert.Greater(headers.Count, 0);
            Assert.AreEqual(cells.Count, headers.Count, "One name per column, all of them.");
            for (int i = 0; i < headers.Count; i++)
            {
                float headerX = panel.InverseTransformPoint(headers[i].TransformPoint(headers[i].rect.center)).x;
                float cellX = panel.InverseTransformPoint(cells[i].TransformPoint(cells[i].rect.center)).x;
                Assert.AreEqual(cellX, headerX, 0.5f, $"Column {i} ({headers[i].GetComponent<Text>().text}) is over its cells.");
            }
        }
    }
}
