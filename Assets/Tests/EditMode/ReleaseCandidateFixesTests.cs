using NUnit.Framework;
using SimWorldHost.UI;
using UnityEngine;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// Three small findings from the release candidate run on DougPC (2026-12-31): the "is finished" card sat over the
    /// Research page's lower rows, the load prompt warned that progress would be lost straight after a save and on the
    /// title, and "Storyteller" broke mid-word in the new-world box. From the recap check (2027-01-01): a raised great work
    /// showed its celebration and a second card reading "Complete".
    /// </summary>
    public sealed class ReleaseCandidateFixesTests
    {
        [Test]
        public void TheFinishedCardStandsDownForAPageAndComesBackForTheRestOfItsTime()
        {
            var go = new GameObject("Built", typeof(RectTransform));
            try
            {
                BuildFinishedNotice notice = go.AddComponent<BuildFinishedNotice>();
                notice.Build();
                notice.Announce("Granary finished", "Town's first granary", new Vector2Int(1, 1));

                notice.Tick(-1, 0f);
                Assert.AreEqual("Granary finished", notice.ShownTitle, "A queued card shows at the next tick.");

                notice.Tick(-1, 5f, held: true);
                Assert.IsNull(notice.ShownTitle, "A page opened: the card stands down.");
                Assert.IsTrue(notice.Held);

                notice.Tick(-1, 100f, held: true);
                Assert.IsNull(notice.ShownTitle, "Still down while the page stays open, however long.");

                notice.Tick(-1, 101f);
                Assert.AreEqual("Granary finished", notice.ShownTitle, "The page closed: the card is back.");
                Assert.IsFalse(notice.Held);

                float left = BuildFinishedNotice.ShowSeconds - 5f;
                notice.Tick(-1, 101f + left - 0.1f);
                Assert.AreEqual("Granary finished", notice.ShownTitle, "Its clock stopped while it was down.");
                notice.Tick(-1, 101f + left + 0.1f);
                Assert.IsNull(notice.ShownTitle, "It closes once the rest of its time has run.");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void TheLoadPromptWarnsOfLostProgressOnlyWhenThereIsSome()
        {
            StringAssert.Contains("Unsaved", GameMenu.LoadQuestion("Slot 1", true));
            string saved = GameMenu.LoadQuestion("Slot 1", false);
            StringAssert.DoesNotContain("nsaved", saved, "Nothing to lose: no warning.");
            StringAssert.Contains("Slot 1", saved);
            StringAssert.Contains("F9", saved, "It still says how to confirm.");
        }

        [Test]
        public void ARaisedGreatWorkShowsOneCardNotTwo()
        {
            Assert.IsFalse(GreatWorkCard.ShowsProgress(SimWorld.God.View.GreatWorkStatus.Finished),
                "Raised: the celebration card alone, not a second card reading Complete.");
            Assert.IsTrue(GreatWorkCard.ShowsProgress(SimWorld.God.View.GreatWorkStatus.NotStarted));
        }

        [Test]
        public void TheNewWorldRowsLeaveRoomForTheirLabelsAndButtons()
        {
            Assert.GreaterOrEqual(GameMenu.SetupLabelWidth, 86f, "\"Storyteller\" in bold broke mid-word at 70.");
            Assert.GreaterOrEqual(GameMenu.SetupWidth - 2f * UiStyle.Padding,
                GameMenu.SetupLabelWidth + UiStyle.Spacing + 196f, "The label and the choice button fit across the box.");
        }
    }
}
