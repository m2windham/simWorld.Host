using NUnit.Framework;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// Irrigation channels and power conduits draw as joined runs (<see cref="FenceLinks"/>), as fences do: a
    /// crossing where four lengths meet, and a channel's mouth open onto the water it is dug from.
    /// </summary>
    public sealed class LinkedRunsTests
    {
        [Test]
        public void Four_neighbours_draw_the_crossing_where_the_family_has_one_and_the_tee_where_it_does_not()
        {
            FenceLinks.PieceFor(15, true, out int piece, out int turns);
            Assert.AreEqual(FenceLinks.Cross, piece);
            Assert.AreEqual(0, turns);
            Assert.AreEqual(15, FenceLinks.SidesOf(piece, turns), "The crossing reaches all four sides.");

            FenceLinks.PieceFor(15, false, out piece, out turns);
            Assert.AreEqual(FenceLinks.Tee, piece, "A fence has four pieces and draws the tee where four meet.");
        }

        [Test]
        public void Fewer_than_four_neighbours_draw_the_same_piece_with_or_without_a_crossing()
        {
            for (int neighbours = 0; neighbours < 15; neighbours++)
            {
                FenceLinks.PieceFor(neighbours, false, out int without, out int turnsWithout);
                FenceLinks.PieceFor(neighbours, true, out int with, out int turnsWith);
                Assert.AreEqual(without, with, $"neighbours {neighbours}");
                Assert.AreEqual(turnsWithout, turnsWith, $"neighbours {neighbours}");
            }
        }

        [Test]
        public void Only_a_channel_opens_onto_open_water()
        {
            Assert.IsTrue(FenceLinks.JoinsWater("IrrigationChannel"));
            Assert.IsFalse(FenceLinks.JoinsWater("PowerConduit"));
            Assert.IsFalse(FenceLinks.JoinsWater("Fence"));
        }

        [TestCase("IrrigationChannel")]
        [TestCase("IrrigationChannel_Bronze")]
        [TestCase("IrrigationChannel_Classical")]
        [TestCase("IrrigationChannel_Medieval")]
        [TestCase("IrrigationChannel_Industrial")]
        [TestCase("IrrigationChannel_Information")]
        [TestCase("IrrigationChannel_Exotic")]
        [TestCase("PowerConduit")]
        [TestCase("PowerConduit_Information")]
        [TestCase("PowerConduit_Exotic")]
        public void Every_channel_and_conduit_look_ships_its_five_pieces(string family)
        {
            VisualRegistry.EnsureLoaded();
            if (VisualRegistry.LoadedDefNameCount == 0) Assert.Ignore("No art imported; the fallback path covers this case.");
            Assert.AreEqual(5, VisualRegistry.VariantCount(family), family + " ships _a end to _e crossing");
        }
    }
}
