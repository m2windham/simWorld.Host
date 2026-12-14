using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

using NUnit.Framework;

using UnityEngine;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// <see cref="WallLooks"/> chooses which model a wall or door wears: the age of the house it belongs to, or
    /// the town's on its own, with stone keeping its stone and a metal wall on its own keeping its own model.
    /// These pin that without any art, then check the shipped ladders are whole.
    /// </summary>
    public sealed class WallLooksTests
    {
        private static readonly string[] Ages = EraLooks.Ladder;

        private static Func<string, bool> AllLooks()
        {
            var set = new HashSet<string>(Ages.Select(a => "Wall_" + a).Concat(Ages.Select(a => "Door_" + a)));
            return set.Contains;
        }

        private static readonly List<WallLooks.HousePlot> Street = new List<WallLooks.HousePlot>
        {
            new WallLooks.HousePlot(0, 0, 4, 3, "SticksAndStones", 100),   // an old hut
            new WallLooks.HousePlot(10, 0, 5, 4, "Medieval", 900_000),     // a newer town house
        };

        [Test]
        public void A_house_keeps_the_walls_of_the_age_it_was_built_in_whatever_age_the_town_is_in()
        {
            string era = WallLooks.HouseEraAt(Street, 0, 1, out bool inHouse);
            Assert.IsTrue(inHouse);
            Assert.AreEqual("Wall_SticksAndStones", WallLooks.LookFor("Wall", "WoodLog", era, inHouse, "Industrial", AllLooks()));
            Assert.AreEqual("Door_SticksAndStones", WallLooks.LookFor("Door", "WoodLog", era, inHouse, "Industrial", AllLooks()));

            era = WallLooks.HouseEraAt(Street, 14, 3, out inHouse);
            Assert.IsTrue(inHouse);
            Assert.AreEqual("Wall_Medieval", WallLooks.LookFor("Wall", "WoodLog", era, inHouse, "Industrial", AllLooks()));
        }

        [Test]
        public void A_wall_on_its_own_wears_the_town_age()
        {
            string era = WallLooks.HouseEraAt(Street, 6, 1, out bool inHouse);
            Assert.IsFalse(inHouse);
            Assert.IsNull(era);
            Assert.AreEqual("Wall_Industrial", WallLooks.LookFor("Wall", "WoodLog", era, inHouse, "Industrial", AllLooks()));
            Assert.AreEqual("Door_Classical", WallLooks.LookFor("Door", null, era, inHouse, "Classical", AllLooks()));
        }

        [Test]
        public void A_house_with_no_age_on_record_falls_back_to_the_town_age()
        {
            var plots = new List<WallLooks.HousePlot> { new WallLooks.HousePlot(0, 0, 3, 3, null, 5) };
            string era = WallLooks.HouseEraAt(plots, 1, 1, out bool inHouse);
            Assert.IsTrue(inHouse);
            Assert.AreEqual("Wall_Bronze", WallLooks.LookFor("Wall", "WoodLog", era, inHouse, "Bronze", AllLooks()));
        }

        [Test]
        public void Where_a_house_is_rebuilt_on_its_plot_the_standing_house_keeps_its_walls()
        {
            var plots = new List<WallLooks.HousePlot>
            {
                new WallLooks.HousePlot(0, 0, 6, 4, "Information", 2_000_000),   // the new plan
                new WallLooks.HousePlot(0, 0, 4, 3, "Agrarian", 300_000),        // the old longhouse, still standing
            };
            Assert.AreEqual("Agrarian", WallLooks.HouseEraAt(plots, 0, 0, out bool inHouse));
            Assert.IsTrue(inHouse);
            Assert.AreEqual("Information", WallLooks.HouseEraAt(plots, 5, 3, out inHouse));
        }

        [TestCase("Steel")]
        [TestCase("Iron")]
        [TestCase("Bronze")]
        public void A_metal_wall_on_its_own_keeps_its_own_model_but_in_a_house_wears_the_house(string stuff)
        {
            Assert.AreEqual("Wall", WallLooks.LookFor("Wall", stuff, null, false, "Information", AllLooks()));
            Assert.AreEqual("Door", WallLooks.LookFor("Door", stuff, null, false, "Information", AllLooks()));
            Assert.AreEqual("Wall_Information", WallLooks.LookFor("Wall", stuff, "Information", true, "Exotic", AllLooks()));
        }

        [Test]
        public void Only_walls_and_doors_wear_a_wall_look_and_the_town_age_path_leaves_them_alone()
        {
            Assert.IsTrue(WallLooks.Handles("Wall"));
            Assert.IsTrue(WallLooks.Handles("Door"));
            Assert.IsFalse(WallLooks.Handles("WallGranite"));
            Assert.IsFalse(WallLooks.Handles("Bed"));
            Assert.AreEqual("Bed", WallLooks.LookFor("Bed", null, "Medieval", true, "Medieval", AllLooks()));
            Assert.AreEqual("Wall", EraLooks.FamilyFor("Wall", "Industrial"));
            Assert.AreEqual("Door", EraLooks.FamilyFor("Door", "Industrial"));
        }

        [Test]
        public void With_no_age_known_a_wall_keeps_its_own_model()
        {
            Assert.AreEqual("Wall", WallLooks.LookFor("Wall", "WoodLog", null, false, null, AllLooks()));
            Assert.AreEqual("Wall", WallLooks.LookFor("Wall", "WoodLog", null, false, "NoSuchEra", AllLooks()));
        }

        [Test]
        public void Every_age_ships_a_wall_and_a_door_in_four_variants()
        {
            string dir = Path.Combine(Application.dataPath, "Resources", "Models");
            foreach (string piece in new[] { "Wall", "Door" })
                foreach (string age in Ages)
                    foreach (char v in "abcd")
                        Assert.IsTrue(File.Exists(Path.Combine(dir, $"{piece}_{age}_{v}.fbx")), $"{piece}_{age}_{v}.fbx");
        }
    }
}
