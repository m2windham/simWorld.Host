using System.Collections.Generic;
using NUnit.Framework;
using SimWorld.Pawns;
using SimWorldHost.UI;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// The Chronicle's toll counts the food the land was kept from yielding in days of the town's own eating (famine
    /// read as noise in the engagement playtests; a chronicler counts a failed year in hungry months, not bushels).
    /// </summary>
    public sealed class FoodLostTests
    {
        private static KeyValuePair<string, int> S(string source, int n) => new KeyValuePair<string, int>(source, n);

        [Test]
        public void FoodLostIsCountedInDaysOfTheTownsEating()
        {
            Assert.AreEqual(40, LossTally.FoodDays(800f, 20f));
            Assert.AreEqual(0, LossTally.FoodDays(8f, 20f), "Under a day is not worth a word.");
            Assert.AreEqual(0, LossTally.FoodDays(800f, 0f), "With nobody to feed, days mean nothing.");
            Assert.AreEqual(0, LossTally.FoodDays(0f, 20f));
        }

        [Test]
        public void TheTollEndsWithTheFoodLost()
        {
            Assert.AreEqual(LossTally.Head + "2 people (2 to hunger)  ·  food for 40 days",
                LossTally.Line(2, new[] { new KeyValuePair<DeathCause, int>(DeathCause.Starvation, 2) }, 0, 40));
            Assert.AreEqual(LossTally.Head + "food for 1 day", LossTally.Line(0, null, 0, 1));
            Assert.IsNull(LossTally.Line(0, null, 0, 0));
            Assert.AreEqual(LossTally.Line(0, null, 3), LossTally.Line(0, null, 3, 0), "No food lost reads as before.");
        }

        [Test]
        public void TheHoverNamesWhatTookTheFoodMostFirst()
        {
            string tip = LossTally.FoodTip(new[] { S("Blight", 4), S("Drought", 30), S("ColdSnap", 0) },
                d => d == "Drought" ? "drought" : d == "Blight" ? "blight" : "cold snap");
            Assert.AreEqual("Drought: food for 30 days\nBlight: food for 4 days", tip);
            Assert.IsNull(LossTally.FoodTip(new[] { S("Drought", 0) }, d => d));
        }
    }
}
