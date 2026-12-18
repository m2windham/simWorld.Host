using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

using NUnit.Framework;

using UnityEngine;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// <see cref="EraLooks"/> chooses which model a bed, a grave or a research bench wears for the town's age.
    /// These pin the walk along the ladder without any art: a look serves its own era and the ones after it,
    /// the thing's own model holds before the first look and from its base era on, and nothing goes wrong
    /// for an era the host does not know.
    /// </summary>
    public sealed class EraLooksTests
    {
        private static Func<string, bool> Art(params string[] families)
        {
            var set = new HashSet<string>(families);
            return set.Contains;
        }

        private static readonly Func<string, bool> BedArt =
            Art("Bed_SticksAndStones", "Bed_Agrarian", "Bed_Industrial", "Bed_Information");

        [TestCase("SticksAndStones", "Bed_SticksAndStones")]
        [TestCase("Agrarian", "Bed_Agrarian")]
        [TestCase("Bronze", "Bed_Agrarian")]
        [TestCase("Classical", null)]
        [TestCase("Medieval", null)]
        [TestCase("Industrial", "Bed_Industrial")]
        [TestCase("Information", "Bed_Information")]
        [TestCase("Exotic", "Bed_Information")]
        public void A_bed_wears_the_newest_look_its_age_has_reached(string era, string expected)
        {
            Assert.AreEqual(expected, EraLooks.LookFor("Bed", era, BedArt));
        }

        [Test]
        public void A_thing_with_no_base_era_keeps_its_own_model_only_before_its_first_look()
        {
            var art = Art("Grave_SticksAndStones", "Grave_Bronze", "Grave_Medieval", "Grave_Industrial");
            Assert.AreEqual("Grave_SticksAndStones", EraLooks.LookFor("Grave", "Agrarian", art));
            Assert.AreEqual("Grave_Bronze", EraLooks.LookFor("Grave", "Classical", art));
            Assert.AreEqual("Grave_Industrial", EraLooks.LookFor("Grave", "Exotic", art));

            var late = Art("Lamp_Industrial");
            Assert.IsNull(EraLooks.LookFor("Lamp", "Medieval", late));
            Assert.AreEqual("Lamp_Industrial", EraLooks.LookFor("Lamp", "Information", late));
        }

        [TestCase("SticksAndStones", "DiningTable_SticksAndStones")]
        [TestCase("Agrarian", "DiningTable_Agrarian")]
        [TestCase("Classical", "DiningTable_Classical")]
        [TestCase("Medieval", null)]
        [TestCase("Industrial", "DiningTable_Industrial")]
        [TestCase("Information", "DiningTable_Information")]
        [TestCase("Exotic", "DiningTable_Exotic")]
        public void The_trestle_table_is_the_medieval_look_between_its_own_looks(string era, string expected)
        {
            var art = Art("DiningTable_SticksAndStones", "DiningTable_Agrarian", "DiningTable_Classical",
                "DiningTable_Industrial", "DiningTable_Information", "DiningTable_Exotic");
            Assert.AreEqual(expected, EraLooks.LookFor("DiningTable", era, art));
        }

        [Test]
        public void The_iron_range_serves_only_the_industrial_age()
        {
            var art = Art("FueledStove_Medieval", "FueledStove_Information");
            Assert.AreEqual("FueledStove_Medieval", EraLooks.LookFor("FueledStove", "Medieval", art));
            Assert.IsNull(EraLooks.LookFor("FueledStove", "Industrial", art));
            Assert.AreEqual("FueledStove_Information", EraLooks.LookFor("FueledStove", "Exotic", art));
        }

        [TestCase("SticksAndStones", "StorageHut_SticksAndStones")]
        [TestCase("Classical", "StorageHut_Classical")]
        [TestCase("Medieval", null)]
        [TestCase("Industrial", "StorageHut_Industrial")]
        [TestCase("Exotic", "StorageHut_Exotic")]
        public void The_log_hut_is_the_medieval_store_between_its_own_looks(string era, string expected)
        {
            var art = Art("StorageHut_SticksAndStones", "StorageHut_Agrarian", "StorageHut_Bronze",
                "StorageHut_Classical", "StorageHut_Industrial", "StorageHut_Information", "StorageHut_Exotic");
            Assert.AreEqual(expected, EraLooks.LookFor("StorageHut", era, art));
        }

        [Test]
        public void The_stone_ring_fire_is_the_stone_age_look_and_later_ages_wear_their_own()
        {
            var art = Art("Campfire_Agrarian", "Campfire_Medieval", "Campfire_Exotic");
            Assert.IsNull(EraLooks.LookFor("Campfire", "SticksAndStones", art));
            Assert.AreEqual("Campfire_Agrarian", EraLooks.LookFor("Campfire", "Classical", art));
            Assert.AreEqual("Campfire_Medieval", EraLooks.LookFor("Campfire", "Information", art));
            Assert.AreEqual("Campfire_Exotic", EraLooks.LookFor("Campfire", "Exotic", art));
        }

        [TestCase("Heater")]
        [TestCase("Cooler")]
        [TestCase("Battery")]
        public void The_shipped_electric_machines_are_todays_look_between_the_industrial_and_exotic(string defName)
        {
            var art = Art(defName + "_Industrial", defName + "_Exotic");
            Assert.AreEqual(defName + "_Industrial", EraLooks.LookFor(defName, "Industrial", art));
            Assert.IsNull(EraLooks.LookFor(defName, "Information", art));
            Assert.AreEqual(defName + "_Exotic", EraLooks.LookFor(defName, "Exotic", art));
        }

        [TestCase("TrapIED")]
        [TestCase("TrapIEDIncendiary")]
        public void A_buried_charge_is_a_powder_mine_then_a_shell_then_todays_then_a_smart_mine(string defName)
        {
            var art = Art(defName + "_Medieval", defName + "_Industrial", defName + "_Exotic");
            Assert.AreEqual(defName + "_Medieval", EraLooks.LookFor(defName, "Medieval", art));
            Assert.AreEqual(defName + "_Industrial", EraLooks.LookFor(defName, "Industrial", art));
            Assert.IsNull(EraLooks.LookFor(defName, "Information", art));
            Assert.AreEqual(defName + "_Exotic", EraLooks.LookFor(defName, "Exotic", art));
        }

        [Test]
        public void Spike_traps_and_passive_coolers_keep_their_own_model_until_their_first_later_look()
        {
            var spikes = Art("TrapSpike_Classical", "TrapSpike_Medieval", "TrapSpike_Industrial",
                "TrapSpike_Information", "TrapSpike_Exotic");
            Assert.IsNull(EraLooks.LookFor("TrapSpike", "Agrarian", spikes));
            Assert.IsNull(EraLooks.LookFor("TrapSpike", "Bronze", spikes));
            Assert.AreEqual("TrapSpike_Classical", EraLooks.LookFor("TrapSpike", "Classical", spikes));
            Assert.AreEqual("TrapSpike_Information", EraLooks.LookFor("TrapSpike", "Information", spikes));

            var coolers = Art("PassiveCooler_Classical", "PassiveCooler_Medieval", "PassiveCooler_Industrial",
                "PassiveCooler_Information", "PassiveCooler_Exotic");
            Assert.IsNull(EraLooks.LookFor("PassiveCooler", "Bronze", coolers));
            Assert.AreEqual("PassiveCooler_Medieval", EraLooks.LookFor("PassiveCooler", "Medieval", coolers));
            Assert.AreEqual("PassiveCooler_Exotic", EraLooks.LookFor("PassiveCooler", "Exotic", coolers));
        }

        [Test]
        public void Furnaces_and_power_pieces_keep_their_own_model_in_the_age_they_arrive()
        {
            var furnaces = Art("SmeltingFurnace_Classical", "SmeltingFurnace_Medieval", "SmeltingFurnace_Industrial",
                "SmeltingFurnace_Information", "SmeltingFurnace_Exotic");
            Assert.IsNull(EraLooks.LookFor("SmeltingFurnace", "Bronze", furnaces));
            Assert.AreEqual("SmeltingFurnace_Medieval", EraLooks.LookFor("SmeltingFurnace", "Medieval", furnaces));
            Assert.AreEqual("SmeltingFurnace_Exotic", EraLooks.LookFor("SmeltingFurnace", "Exotic", furnaces));

            var blooms = Art("Bloomery_Medieval", "Bloomery_Industrial", "Bloomery_Information", "Bloomery_Exotic");
            Assert.IsNull(EraLooks.LookFor("Bloomery", "Classical", blooms));
            Assert.AreEqual("Bloomery_Industrial", EraLooks.LookFor("Bloomery", "Industrial", blooms));

            var power = Art("ElectricSmelter_Information", "ElectricSmelter_Exotic", "WoodFiredGenerator_Information",
                "WoodFiredGenerator_Exotic", "PowerConduit_Information", "PowerConduit_Exotic");
            foreach (var piece in new[] { "ElectricSmelter", "WoodFiredGenerator", "PowerConduit" })
            {
                Assert.IsNull(EraLooks.LookFor(piece, "Industrial", power), piece);
                Assert.AreEqual(piece + "_Information", EraLooks.LookFor(piece, "Information", power), piece);
                Assert.AreEqual(piece + "_Exotic", EraLooks.LookFor(piece, "Exotic", power), piece);
            }
        }

        [Test]
        public void A_thing_with_no_looks_or_an_unknown_era_keeps_its_own_model()
        {
            Assert.IsNull(EraLooks.LookFor("Wall", "Industrial", BedArt));
            Assert.IsNull(EraLooks.LookFor("Bed", "NotAnEra", BedArt));
            Assert.IsNull(EraLooks.LookFor("Bed", null, BedArt));
            Assert.IsNull(EraLooks.LookFor(null, "Industrial", BedArt));
            Assert.IsNull(EraLooks.LookFor("Bed", "Industrial", null));
        }

        [Test]
        public void The_ladder_has_eight_distinct_eras_and_every_base_era_is_on_it()
        {
            Assert.AreEqual(8, EraLooks.Ladder.Length);
            Assert.AreEqual(8, EraLooks.Ladder.Distinct().Count());
            foreach (var pair in EraLooks.BaseEra)
                CollectionAssert.Contains(EraLooks.Ladder, pair.Value, pair.Key + "'s base era is not on the ladder");
        }
    }

    /// <summary>Holds the ladder and the look files to what ships in the project. Needs the editor's asset folder.</summary>
    public sealed class EraLooksArtTests
    {
        [Test]
        public void Every_era_on_the_ladder_has_the_icon_the_status_bar_shows()
        {
            string dir = Path.Combine(Application.dataPath, "Art", "Icons", "Resources", "Icons", "Eras");
            var icons = Directory.GetFiles(dir, "*.png").Select(Path.GetFileNameWithoutExtension).OrderBy(n => n).ToArray();
            CollectionAssert.AreEquivalent(icons, EraLooks.Ladder);
        }

        [Test]
        public void Every_era_named_model_family_ships_four_variants()
        {
            string dir = Path.Combine(Application.dataPath, "Resources", "Models");
            foreach (string era in EraLooks.Ladder)
            {
                foreach (string a in Directory.GetFiles(dir, "*_" + era + "_a.fbx"))
                {
                    string family = Path.GetFileNameWithoutExtension(a);
                    family = family.Substring(0, family.Length - 2);
                    // Building stages (Frame_Furnishing_Bronze and the like) ship one model; they are not era looks.
                    if (family.StartsWith("Blueprint_") || family.StartsWith("Frame_")) continue;
                    foreach (char v in "bcd")
                        Assert.IsTrue(File.Exists(Path.Combine(dir, family + "_" + v + ".fbx")), family + " has no variant " + v);
                }
            }
        }
    }
}
