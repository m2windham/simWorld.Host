using System.Collections.Generic;
using NUnit.Framework;
using SimWorld.God.View;
using SimWorld.Sim;
using SimWorldHost.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// The DougPC check of PR 88 (2026-12-30): the story recap showed its formatting tags and ran off the screen with a
    /// full age, taking its buttons with it; and the town's choice cards covered "Pick research" and the stock card and
    /// ran off the bottom over the dock at 1280x720 with text 120% and interface 125%, the end-story button cut at
    /// both ends. These hold the fixes at that size and at 1920x1080.
    /// </summary>
    public sealed class CardStackAndRecapLayoutTests
    {
        private const float Big = 1.2f;

        // 1280x720 at interface 125% draws on a 1024x576 canvas; 1920x1080 at 100% on 1280x720 (DisplayOptions.ReferenceFor).
        private static readonly Vector2 Small = new Vector2(1024f, 576f);
        private static readonly Vector2 Wide = new Vector2(1280f, 720f);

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
            _world.Dispose();
            UiStyle.SetTextScale(1f);
        }

        // ---- the recap ----

        [Test]
        public void ARecapTitleIsTheCoresWordsWithItsNoteAndNoTagsShowing()
        {
            Color muted = new Color(0.42f, 0.33f, 0.22f);
            string text = StoryRecapCard.TitleText("First divorce", "Day 1", muted);
            StringAssert.StartsWith("<noparse>First divorce</noparse>", text);
            StringAssert.Contains("<noparse>Day 1</noparse>", text);
            Assert.AreEqual("<noparse>Ada</noparse>", StoryRecapCard.TitleText("Ada", null, muted), "No note: the name alone.");

            // Drawn by a rich-text label: the note's tags are read, the core's words are not.
            var go = new GameObject("TitleProbe", typeof(RectTransform), typeof(Canvas)); // TextMeshPro builds no text without a Canvas above it
            try
            {
                TextMeshProUGUI label = UiStyle.CreateText("Title", go.transform, UiStyle.BodySize, UiStyle.Ink);
                label.richText = true;
                label.text = StoryRecapCard.TitleText("First feast <b>x</b>", "Day 1", muted);
                label.ForceMeshUpdate();
                Assert.AreEqual("First feast <b>x</b>  Day 1", label.GetParsedText(), "A tag in the core's words is shown as written.");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void TheRecapsTitlesDrawWithNoVisibleTags()
        {
            UiShell shell = _world.StartedShell(out _);
            ObserveStory(); // the story begins on its first read; lines written after it are what the recap tells
            RectTransform space = WorldCanvas(shell, Wide);
            Find.Storyteller.RecordChronicle("Feast <i>x</i>: the first feast with a tag in its name.");
            for (int i = 0; i < 4; i++) Find.Storyteller.RecordChronicle(Category(i) + ": something happened in the town.");
            StoryRecapCard recap = ShowLongestAge(shell);
            Canvas.ForceUpdateCanvases();

            int titles = 0;
            bool tagged = false;
            foreach (TextMeshProUGUI t in RecapRoot(space).GetComponentsInChildren<TextMeshProUGUI>(false))
            {
                if (t.name != "Title" || string.IsNullOrEmpty(t.text)) continue;
                titles++;
                Assert.IsTrue(t.richText, "The note's colour and size need rich text on.");
                t.ForceMeshUpdate();
                string shown = t.GetParsedText();
                StringAssert.DoesNotContain("<color", shown, "'" + shown + "' shows its colour tag.");
                StringAssert.DoesNotContain("<size", shown, "'" + shown + "' shows its size tag.");
                StringAssert.DoesNotContain("noparse", shown);
                if (shown.Contains("<i>x</i>")) tagged = true;
            }
            Assert.GreaterOrEqual(titles, 3, "Precondition: the age's moments were drawn.");
            Assert.IsTrue(tagged, "The core's own words, a tag in them, are shown as written, not read as markup.");
            recap.Close();
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ALongAgeScrollsAndTheRecapsButtonsStayOnScreen(bool small)
        {
            UiShell shell = _world.StartedShell(out _);
            ObserveStory(); // the story begins on its first read; lines written after it are what the recap tells
            RectTransform space = WorldCanvas(shell, small ? Small : Wide);
            if (small) shell.Release.Text.SetScale(Big);
            for (int i = 0; i < 18; i++)
                Find.Storyteller.RecordChronicle(Category(i) + ": a long line about what the town lived through that day, "
                    + "who was there and what it cost them, long enough to wrap onto a second line and a third.");
            StoryRecapCard recap = ShowLongestAge(shell);
            for (int i = 0; i < 3; i++)
            {
                Settle(shell.Release.Text);
                recap.Fit();
            }
            Canvas.ForceUpdateCanvases();

            Rect canvas = space.rect;
            Transform root = RecapRoot(space);
            Rect card = RectIn(space, root.Find("Card"));
            AssertInside(canvas, card, "the recap card");
            var view = (RectTransform)root.GetComponentInChildren<ScrollRect>(true).transform;
            var content = (RectTransform)view.GetComponent<ScrollRect>().content;
            Assert.Greater(content.rect.height, view.rect.height + 1f, "Precondition: the age is longer than the screen holds, so it scrolls.");
            Assert.AreEqual(recap.ShownBodyHeight, view.rect.height, 0.5f);

            int buttons = 0;
            foreach (UiLever tag in root.GetComponentsInChildren<UiLever>(false))
            {
                if (tag.GetComponent<Button>() == null) continue;
                AssertInside(canvas, RectIn(space, tag.transform), tag.Lever.ToString());
                buttons++;
            }
            Assert.GreaterOrEqual(buttons, 4, "Previous, Next, Keep playing and Exit to title were checked.");
            recap.Close();
        }

        [Test]
        public void TheRecapsBodyIsItsMomentsCappedToTheRoom()
        {
            Assert.AreEqual(StoryRecapCard.BodyMinHeight, StoryRecapCard.BodyHeight(40f, 500f), "A quiet age keeps the card's size.");
            Assert.AreEqual(300f, StoryRecapCard.BodyHeight(300f, 500f), "All of it while it fits.");
            Assert.AreEqual(500f, StoryRecapCard.BodyHeight(900f, 500f), "No taller than the room; the rest scrolls.");
            Assert.AreEqual(150f, StoryRecapCard.BodyHeight(900f, 150f), "A screen too short for the minimum: the room wins.");
            Assert.AreEqual(900f, StoryRecapCard.BodyHeight(900f, -1f), "No room known yet: nothing is capped.");
        }

        // ---- the town's choice cards ----

        [Test]
        public void TheColumnsFreeSpanStepsAroundTheNeighboursItWouldCover()
        {
            var canvas = new Rect(-512f, -288f, 1024f, 576f);
            float left = 200f, right = 460f;
            Vector2 open = AffairsStack.FreeSpan(canvas, left, right, 80f, new List<Rect>());
            Assert.AreEqual(288f - 80f, open.x, 1e-3f, "Under the top cards.");
            Assert.AreEqual(-288f + AffairsStack.Margin, open.y, 1e-3f, "Down to the screen's edge.");

            var decision = Rect.MinMaxRect(-210f, 100f, 210f, 205f);   // top centre, reaching over the column's left
            var stock = Rect.MinMaxRect(250f, -280f, 504f, -60f);       // bottom right, reaching under its right
            var beside = Rect.MinMaxRect(470f, -200f, 504f, 200f);      // the alert chips, clear of it side to side
            Vector2 span = AffairsStack.FreeSpan(canvas, left, right, 80f, new List<Rect> { decision, stock, beside });
            Assert.AreEqual(100f - AffairsStack.Margin, span.x, 1e-3f, "Under the decision card.");
            Assert.AreEqual(-60f + AffairsStack.Margin, span.y, 1e-3f, "Over the stock card.");
        }

        [TestCase(false)]
        [TestCase(true)]
        public void FourCardsStayClearOfPickResearchTheStockCardAndTheDock(bool small)
        {
            UiShell shell = _world.StartedShell(out int tile);
            RectTransform space = WorldCanvas(shell, small ? Small : Wide);
            if (small) shell.Release.Text.SetScale(Big);
            shell.Refresh();
            Assume.That(shell.StockCornerShown, "The town has a store, so the stock card is up.");

            // The four cards: the outlaws, the great work, its celebration, and the offer to end the story.
            Find.Storyteller.raidAftermath.Outlaws.Notify_Robbed(4, tile);
            shell.Release.Poll(GodViewSnapshot.Capture());
            GreatWorkView work = GodViewSnapshot.Capture().GreatWork;
            Assume.That(work, Is.Not.Null, "This content ships a great work.");
            shell.Release.GreatWork.Celebrate(work);
            ShowEndingOffer(shell);
            Assert.IsTrue(shell.Release.Outlaws.Showing && shell.Release.GreatWork.Showing && shell.Release.GreatWork.Celebrating
                && shell.Release.Ending.Showing, "Precondition: four cards up.");
            // And a decision waiting, its card top centre with "Pick research".
            shell.DecisionChip.Render(new List<Decision> { new Decision(SimWorldHost.UI.DecisionKind.Research, "research:pick", "Pottery") });
            Assert.AreEqual(DecisionChip.ButtonText(SimWorldHost.UI.DecisionKind.Research), shell.DecisionChip.ShownButton);

            for (int i = 0; i < 3; i++)
            {
                Settle(shell.Release.Text);
                shell.Release.Affairs.Rebuild();
                shell.Release.PlaceAffairs();
            }
            Canvas.ForceUpdateCanvases();

            Rect canvas = space.rect;
            AffairsStack stack = shell.Release.Affairs;
            Rect column = RectIn(space, stack.View);
            AssertInside(canvas, column, "the card column");
            Assert.Greater(column.height, 40f, "The column has room for its cards.");
            AssertClear(column, RectIn(space, shell.DecisionChip.transform), "the decision card");
            AssertClear(column, RectIn(space, shell.DecisionChip.transform.Find("Actions/Open")), "Pick research");
            AssertClear(column, RectIn(space, shell.Stock.transform.parent), "the stock card");
            AssertClear(column, RectIn(space, shell.Stock.transform), "the stock card itself");
            AssertClear(column, RectIn(space, shell.RegisterTabs.transform), "the dock");
            if (small)
                Assert.Greater(stack.Cards.rect.height, column.height + 1f, "Four cards are taller than the room here: the column scrolls.");

            // The end-story button holds its words.
            Button ask = shell.Release.Ending.AskButton;
            TextMeshProUGUI label = ask.GetComponentInChildren<TextMeshProUGUI>();
            Rect face = RectIn(space, ask.transform);
            Rect words = RectIn(space, label.transform);
            Assert.GreaterOrEqual(words.xMin, face.xMin - 0.5f, "The label starts inside its button.");
            Assert.LessOrEqual(words.xMax, face.xMax + 0.5f, "And ends inside it.");
            Vector2 needs = label.GetPreferredValues(label.text, words.width, 0f);
            Assert.LessOrEqual(needs.x, words.width + 0.5f, "\"" + label.text + "\" is not cut at either end.");
            Assert.LessOrEqual(needs.y, words.height + 0.5f, "\"" + label.text + "\" has the height it needs.");
            Rect card = RectIn(space, ask.transform.parent.parent);
            Assert.LessOrEqual(face.xMax, card.xMax + 0.5f, "The button sits inside its card.");
        }

        // ---- helpers ----

        // A category the recap reads as a first of its kind, distinct for each i.
        private static string Category(int i) => "Omen " + (char)('a' + i % 26) + (i >= 26 ? (i / 26).ToString() : string.Empty);

        // The game reads its run story every RunStory.CheckIntervalTicks on its own tick step; a test steps that far.
        private static void ObserveStory()
        {
            for (int i = 0; i < RunStory.CheckIntervalTicks; i++) Find.TickManager.DoSingleTick();
        }

        // The recap of the run so far, opened on its age with the most moments.
        private static StoryRecapCard ShowLongestAge(UiShell shell)
        {
            ObserveStory();
            RunRecap run = GodViewSnapshot.Capture().Recap;
            Assume.That(run, Is.Not.Null, "The story has begun.");
            Assume.That(run.Chapters.Count, Is.GreaterThan(0));
            int longest = 0;
            for (int i = 1; i < run.Chapters.Count; i++)
                if (run.Chapters[i].Highlights.Count > run.Chapters[longest].Highlights.Count) longest = i;
            StoryRecapCard recap = shell.Release.Recap;
            Assert.IsTrue(recap.Show(run));
            recap.Step(longest + 1);
            return recap;
        }

        // The ending offer comes from the core only near the last age; for the layout, its card is shown as the core
        // would fill it.
        private static void ShowEndingOffer(UiShell shell)
        {
            Transform card = shell.Release.Affairs.Cards.Find("EndingOffer");
            Assert.IsNotNull(card, "Precondition: the ending card is in the column.");
            card.gameObject.SetActive(true);
            shell.Release.Ending.AskButton.GetComponentInChildren<TextMeshProUGUI>().text = RunEndings.EndStoryLabel;
            foreach (TextMeshProUGUI t in card.GetComponentsInChildren<TextMeshProUGUI>(true))
                if (t.name == "Line") t.text = "The last age has come. The town's story may end here, or go on.";
        }

        private static Transform RecapRoot(RectTransform space)
        {
            Transform root = space.Find("StoryRecap");
            Assert.IsNotNull(root, "Precondition: the recap card is on the canvas.");
            return root;
        }

        private static void AssertInside(Rect canvas, Rect r, string what)
        {
            Assert.GreaterOrEqual(r.yMin, canvas.yMin - 0.5f, what + " runs off the bottom.");
            Assert.LessOrEqual(r.yMax, canvas.yMax + 0.5f, what + " runs off the top.");
            Assert.GreaterOrEqual(r.xMin, canvas.xMin - 0.5f, what + " runs off the left.");
            Assert.LessOrEqual(r.xMax, canvas.xMax + 0.5f, what + " runs off the right.");
        }

        private static void AssertClear(Rect a, Rect b, string what)
        {
            if (b.width <= 0f || b.height <= 0f) return;
            bool overlaps = a.xMin < b.xMax - 0.5f && b.xMin < a.xMax - 0.5f && a.yMin < b.yMax - 0.5f && b.yMin < a.yMax - 0.5f;
            Assert.IsFalse(overlaps, "The card column " + a + " covers " + what + " " + b + ".");
        }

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

        private static RectTransform WorldCanvas(UiShell shell, Vector2 size)
        {
            Canvas canvas = shell.GetComponentInChildren<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            var space = (RectTransform)canvas.transform;
            space.sizeDelta = size;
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
