using System.Collections.Generic;
using NUnit.Framework;
using SimWorld.God.View;
using SimWorldHost.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// The text-size setting grows the boxes, not only the text (DougPC check of PR 87, 2026-12-27): at 110% the town's
    /// name, era and path went blank, at 120% the weather and the objective's head too, "New game" was cut, "Auto 1",
    /// "Auto 2" and "Ambience" wrapped into their neighbours and the Needs-you count ran over its title; at 125% UI
    /// scale the dock covered "All people". A label that cuts what does not fit draws nothing at all once its one line
    /// is taller than its box, so the guard is: at 120% every cutting label on the top cards and the objective has a
    /// box at least one line tall, and the text still drew at the size asked for.
    /// </summary>
    public sealed class TextScaleLayoutTests
    {
        private const float Big = 1.2f;
        private PanelTestWorld _world;
        private readonly List<GameObject> _made = new List<GameObject>();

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
            foreach (GameObject go in _made) Object.DestroyImmediate(go);
            _made.Clear();
            _world.Dispose();
        }

        // ---- the arithmetic ----

        [Test]
        public void ACuttingLabelGrowsOnlyAsFarAsItsBoxHoldsOneLine()
        {
            Assert.AreEqual(19.2f, TextScaler.FitSize(16f, 19.2f, 30f, 1.18f), 1e-4f, "Room to spare: the size asked for.");
            float fitted = TextScaler.FitSize(16f, 19.2f, 20f, 1.18f);
            Assert.LessOrEqual(fitted * 1.18f, 20f + 1e-3f, "Its line fits the box.");
            Assert.Greater(fitted, 16f, "And it grew as far as that allows.");
            Assert.AreEqual(16f, TextScaler.FitSize(16f, 19.2f, 10f, 1.18f), 1e-4f, "Never below its own size.");
            Assert.AreEqual(19.2f, TextScaler.FitSize(16f, 19.2f, float.PositiveInfinity, 1.18f), 1e-4f, "A box that follows it asks nothing.");
            Assert.AreEqual(19.2f, TextScaler.FitSize(16f, 19.2f, 0f, 1.18f), 1e-4f, "Nor does a box not laid out yet.");
        }

        [Test]
        public void TheTopCardsAndTheObjectiveGrowWithTheText()
        {
            Assert.AreEqual(SettlementStatusBar.BaseHeight, SettlementStatusBar.HeightAt(1f), "Unchanged at 100%.");
            Assert.AreEqual(ObjectiveCard.BaseHeight, ObjectiveCard.HeightAt(1f), "Unchanged at 100%.");
            foreach (float scale in DisplayOptions.TextScales)
            {
                Assert.GreaterOrEqual(SettlementStatusBar.HeightAt(scale), SettlementStatusBar.BaseHeight * scale - 0.5f, scale + ": the cards.");
                Assert.GreaterOrEqual(SettlementStatusBar.PathLineAt(scale), SettlementStatusBar.BasePathLine * scale - 0.5f, scale + ": the path line.");
                Assert.GreaterOrEqual(ObjectiveCard.HeightAt(scale), ObjectiveCard.BaseHeight * scale - 0.5f, scale + ": the objective.");
            }
            Assert.AreEqual(-1f, TextBox.Grown(24f, 1f), "A text box offers nothing at 100%: its LayoutElement stands.");
            Assert.AreEqual(28.8f, TextBox.Grown(24f, Big), 1e-4f);
            Assert.AreEqual(-1f, TextBox.Grown(-1f, Big), "Nothing pinned, nothing grown.");
        }

        [Test]
        public void OnANarrowCanvasTheBottomLeftCardRisesOverTheDock()
        {
            float narrow = DisplayOptions.ReferenceFor(1.25f).x;
            Assert.IsTrue(UiShell.NeedsOverDock(narrow, NeedsYou.Width), "125% UI scale: the dock would cover \"All people\".");
            Assert.IsFalse(UiShell.NeedsOverDock(UiStyle.ReferenceResolution.x, NeedsYou.Width), "At 100% it stays at the margin.");
        }

        // ---- in a built shell ----

        [Test]
        public void ALabelInABoxThatDoesNotGrowStillDrawsAt120Percent()
        {
            var canvasGo = new GameObject("ScaleCanvas", typeof(RectTransform));
            _made.Add(canvasGo);
            Canvas canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            ((RectTransform)canvasGo.transform).sizeDelta = new Vector2(400f, 200f);
            TextScaler scaler = canvasGo.AddComponent<TextScaler>();
            RectTransform stack = UiStyle.CreateRect("Stack", canvasGo.transform);
            UiStyle.Stretch(stack, 0f);
            UiStyle.AddVerticalStack(stack.gameObject, 0f, 0f);
            TextMeshProUGUI label = UiStyle.CreateText("Pinned", stack, UiStyle.SmallSize, Color.white);
            label.text = "Toward Classical: 43%";
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Ellipsis;
            UiStyle.Size(label.gameObject, -1f, 20f); // pinned for 100%, deliberately not SizeWithText

            scaler.SetScale(Big);
            Settle(scaler);
            float box = ((RectTransform)label.transform).rect.height;
            Assert.AreEqual(20f, box, 0.01f, "Precondition: the box stayed 20 tall.");
            Assert.LessOrEqual(UiStyle.LineHeight(label.font, label.fontSize), box + 0.01f, "Its line fits: it draws, never blank.");
            Assert.GreaterOrEqual(label.fontSize, UiStyle.SmallSize, "Never smaller than its own size.");
            scaler.SetScale(1f);
            Assert.AreEqual(UiStyle.SmallSize, label.fontSize, 1e-3f, "Back to its own size at 100%.");
        }

        [Test]
        public void EveryCuttingLineOnTheTopCardsDrawsAt120Percent()
        {
            UiShell shell = _world.StartedShell(out _);
            RectTransform space = WorldCanvas(shell, UiStyle.ReferenceResolution.x, UiStyle.ReferenceResolution.y);
            shell.StatusBar.ShowPath("Path: Palace economy");
            TextMeshProUGUI place = Find(shell.StatusBar.transform, "Place");
            float placeBase = place.fontSize;

            shell.Release.Text.SetScale(Big);
            shell.Refresh();
            Settle(shell.Release.Text);

            Assert.AreEqual(SettlementStatusBar.HeightAt(Big), ((RectTransform)shell.StatusBar.transform.Find("Stats")).rect.height, 0.5f, "The cards grew.");
            Assert.AreEqual(TextScaler.Scaled(placeBase, Big), place.fontSize, 1e-3f, "The name drew at the size asked for, in a box that grew for it.");
            int checkedLines = AssertEveryCuttingLineFits(shell.StatusBar.transform, "top cards");
            Assert.GreaterOrEqual(checkedLines, 4, "Precondition: the name, era, path and date were checked.");

            if (shell.Objective.gameObject.activeSelf)
            {
                AssertEveryCuttingLineFits(shell.Objective.transform, "objective");
                Rect bar = RectIn(space, shell.StatusBar.transform.Find("Clock"));
                Rect objective = RectIn(space, shell.Objective.transform);
                Assert.LessOrEqual(objective.yMax, bar.yMin + 0.5f, "The objective hangs under the taller clock, not over it.");
            }
        }

        [Test]
        public void TheWeatherIconSitsInsideTheClockCardAtEveryTextSize()
        {
            UiShell shell = _world.StartedShell(out _);
            WorldCanvas(shell, UiStyle.ReferenceResolution.x, UiStyle.ReferenceResolution.y);
            var mark = (RectTransform)shell.StatusBar.transform.Find("Clock/WeatherMark");
            Assert.IsNotNull(mark, "Precondition: the weather icon exists.");
            var weather = (RectTransform)shell.StatusBar.transform.Find("Clock/Weather");
            foreach (float scale in DisplayOptions.TextScales)
            {
                shell.Release.Text.SetScale(scale);
                shell.Refresh();
                Settle(shell.Release.Text);
                Assert.AreEqual(UiStyle.Padding, mark.anchoredPosition.x, 1e-3f, scale + ": the icon starts inside the card's padding, not on its edge.");
                if (weather != null && mark.gameObject.activeSelf)
                    Assert.GreaterOrEqual(weather.anchoredPosition.x, mark.anchoredPosition.x + mark.sizeDelta.x, scale + ": the weather words start after the icon.");
            }
        }

        [Test]
        public void TheMenuAndNeedsYouHoldTheirWordsAt120Percent()
        {
            UiShell shell = _world.StartedShell(out _);
            WorldCanvas(shell, UiStyle.ReferenceResolution.x, UiStyle.ReferenceResolution.y);
            shell.Bind(_world.Harness);
            shell.SetMenuOpen(true);
            shell.NeedsYou.Render(new List<AttentionLine>(), 23);
            shell.NeedsYou.gameObject.SetActive(true);
            shell.Release.Text.SetScale(Big);
            Settle(shell.Release.Text);

            // The buttons and names that wrapped or were cut: each word fits its own box on one line.
            foreach (string word in new[] { "New game", "Auto 1", "Auto 2", "Ambience" })
            {
                TextMeshProUGUI label = FindByText(shell.Menu.transform, word);
                Assert.IsNotNull(label, "Precondition: \"" + word + "\" is on the menu.");
                float box = ((RectTransform)label.transform).rect.width - label.margin.x - label.margin.z;
                Assert.LessOrEqual(label.GetPreferredValues(word).x, box + 0.5f, "\"" + word + "\" fits its box on one line.");
            }

            // The header's three parts sit side by side, each holding its words.
            Transform head = shell.NeedsYou.transform.Find("Head");
            Assert.IsNotNull(head);
            float lastEnd = float.NegativeInfinity;
            foreach (RectTransform part in head)
            {
                if (!part.gameObject.activeSelf) continue;
                float start = part.anchoredPosition.x - part.rect.width * part.pivot.x;
                Assert.GreaterOrEqual(start, lastEnd - 0.5f, "'" + part.name + "' starts clear of the part before it.");
                lastEnd = start + part.rect.width;
                TextMeshProUGUI text = part.GetComponent<TextMeshProUGUI>();
                if (text != null && !string.IsNullOrEmpty(text.text))
                    Assert.LessOrEqual(text.GetPreferredValues(text.text).x, part.rect.width + 0.5f, "'" + part.name + "' holds its words.");
            }
        }

        // ---- helpers ----

        // The text-size change is laid out, then the scaler runs as LateUpdate would, then the layout settles.
        private static void Settle(TextScaler scaler)
        {
            for (int i = 0; i < 3; i++)
            {
                Canvas.ForceUpdateCanvases();
                scaler.Walk();
            }
            Canvas.ForceUpdateCanvases();
        }

        private static int AssertEveryCuttingLineFits(Transform root, string where)
        {
            int count = 0;
            foreach (TextMeshProUGUI t in root.GetComponentsInChildren<TextMeshProUGUI>(false))
            {
                if (!TextScaler.Cuts(t) || string.IsNullOrEmpty(t.text)) continue;
                float box = ((RectTransform)t.transform).rect.height - t.margin.y - t.margin.w;
                Assert.LessOrEqual(UiStyle.LineHeight(t.font, t.fontSize), box + 0.01f,
                    where + ": '" + t.name + "' (\"" + t.text + "\") has a box shorter than its line and would draw blank.");
                count++;
            }
            return count;
        }

        private static TextMeshProUGUI Find(Transform root, string name)
        {
            foreach (TextMeshProUGUI t in root.GetComponentsInChildren<TextMeshProUGUI>(true))
                if (t.name == name) return t;
            return null;
        }

        private static TextMeshProUGUI FindByText(Transform root, string text)
        {
            foreach (TextMeshProUGUI t in root.GetComponentsInChildren<TextMeshProUGUI>(true))
                if (t.text == text && t.gameObject.activeInHierarchy) return t;
            return null;
        }

        private static RectTransform WorldCanvas(UiShell shell, float width, float height)
        {
            Canvas canvas = shell.GetComponentInChildren<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            var space = (RectTransform)canvas.transform;
            space.sizeDelta = new Vector2(width, height);
            return space;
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
