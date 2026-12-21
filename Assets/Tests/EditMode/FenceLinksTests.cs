using System;
using System.Collections.Generic;

using NUnit.Framework;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// The fence piece table: every combination of neighbouring fence cells draws a piece that reaches exactly
    /// those neighbours, so a run reads as one line with no rail ending in mid-air and no gap where two meet.
    /// </summary>
    public sealed class FenceLinksTests
    {
        [Test]
        public void Every_set_of_one_to_three_neighbours_gets_a_piece_reaching_exactly_those()
        {
            for (int neighbours = 1; neighbours < 15; neighbours++)
            {
                FenceLinks.PieceFor(neighbours, out int piece, out int turns);
                Assert.AreEqual(neighbours, FenceLinks.SidesOf(piece, turns), $"neighbours {neighbours}: piece {piece} turned {turns}");
            }
        }

        [Test]
        public void A_quarter_turn_carries_east_to_south_south_to_west_west_to_north_and_north_to_east()
        {
            // The renderer's turn, Quaternion.Euler(0, 90, 0), sends +x to -z: east to south.
            Assert.AreEqual(FenceLinks.South, FenceLinks.Turn(FenceLinks.East));
            Assert.AreEqual(FenceLinks.West, FenceLinks.Turn(FenceLinks.South));
            Assert.AreEqual(FenceLinks.North, FenceLinks.Turn(FenceLinks.West));
            Assert.AreEqual(FenceLinks.East, FenceLinks.Turn(FenceLinks.North));
        }

        [TestCase(FenceLinks.East | FenceLinks.West, FenceLinks.Straight, 0)]
        [TestCase(FenceLinks.North | FenceLinks.South, FenceLinks.Straight, 1)]
        [TestCase(FenceLinks.East | FenceLinks.North, FenceLinks.Corner, 0)]
        [TestCase(FenceLinks.West | FenceLinks.North, FenceLinks.Corner, 3)]
        [TestCase(FenceLinks.East, FenceLinks.End, 0)]
        [TestCase(FenceLinks.West, FenceLinks.End, 2)]
        public void The_pieces_of_a_fold(int neighbours, int expectedPiece, int expectedTurns)
        {
            FenceLinks.PieceFor(neighbours, out int piece, out int turns);
            Assert.AreEqual(expectedPiece, piece);
            Assert.AreEqual(expectedTurns, turns);
        }

        [Test]
        public void A_lone_length_stands_straight_and_a_crossing_draws_a_tee()
        {
            FenceLinks.PieceFor(0, out int piece, out int turns);
            Assert.AreEqual(FenceLinks.Straight, piece);
            Assert.AreEqual(0, turns);
            FenceLinks.PieceFor(15, out piece, out turns);
            Assert.AreEqual(FenceLinks.Tee, piece);
        }

        [Test]
        public void Fences_channels_and_conduits_link_and_nothing_else()
        {
            Assert.IsTrue(FenceLinks.Links("Fence"));
            Assert.IsTrue(FenceLinks.Links("IrrigationChannel"));
            Assert.IsTrue(FenceLinks.Links("PowerConduit"));
            Assert.IsFalse(FenceLinks.Links("Frame_IrrigationChannel"), "A cut being dug stands on its own.");
            Assert.IsFalse(FenceLinks.Links("Wall"));
            Assert.IsFalse(FenceLinks.Links("Frame_Fence"));
            Assert.IsFalse(FenceLinks.Links("Fence_Medieval"), "An era look is drawn for a Fence thing; no thing has that defName.");
        }
            [TestCase("WoodLog", null)]
        [TestCase("BlocksGranite", "Stony")]
        [TestCase("BlocksSandstone", "Stony")]
        [TestCase("Steel", "Metallic")]
        [TestCase("Bronze", "Metallic")]
        [TestCase(null, null)]
        public void A_fences_material_is_its_stuffs_category(string stuff, string expected)
        {
            Assert.AreEqual(expected, FenceLinks.MaterialFor(stuff));
        }

        [Test]
        public void Material_comes_first_and_the_age_styles_it_a_stone_wall_built_in_the_middle_ages_is_still_stone()
        {
            var families = new HashSet<string> { "Fence", "Fence_Medieval", "Fence_Stony", "Fence_Stony_Medieval", "Fence_Metallic" };
            Func<string, bool> art = families.Contains;

            string stone = FenceLinks.MaterialFamily("Fence", "BlocksGranite", art);
            Assert.AreEqual("Fence_Stony", stone);
            Assert.AreEqual("Fence_Stony_Medieval", EraLooks.LookFor(stone, "Medieval", art));
            Assert.IsNull(EraLooks.LookFor(stone, "Agrarian", art), "Before its first age look, the material's own family.");

            Assert.AreEqual("Fence", FenceLinks.MaterialFamily("Fence", "WoodLog", art), "Wood is the fence's own family.");
            Assert.AreEqual("Fence_Metallic", FenceLinks.MaterialFamily("Fence", "Steel", art));
            Assert.AreEqual("Fence", FenceLinks.MaterialFamily("Fence", "Steel", f => f == "Fence"),
                "A material with no art falls back to the fence's own.");
        }
    }
}
