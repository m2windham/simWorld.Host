using System;
using System.Collections.Generic;

using NUnit.Framework;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// The well arrives with farming villages and the town pump with industrial sanitation. Each ships its arrival
    /// age's look as its own model, so <see cref="EraLooks"/> returns no look in that age and each later age's own
    /// after it; neither needs a base-era entry.
    /// </summary>
    public sealed class EraLooksWellAndPumpTests
    {
        private static Func<string, bool> Art(params string[] families)
        {
            var set = new HashSet<string>(families);
            return set.Contains;
        }

        [TestCase("Agrarian", null)]
        [TestCase("Bronze", "Well_Bronze")]
        [TestCase("Classical", "Well_Classical")]
        [TestCase("Medieval", "Well_Medieval")]
        [TestCase("Industrial", "Well_Industrial")]
        [TestCase("Information", "Well_Information")]
        [TestCase("Exotic", "Well_Exotic")]
        public void A_timber_pit_is_the_farming_well_and_every_later_age_draws_water_its_own_way(string era, string expected)
        {
            var art = Art("Well_Bronze", "Well_Classical", "Well_Medieval", "Well_Industrial", "Well_Information",
                "Well_Exotic");
            Assert.AreEqual(expected, EraLooks.LookFor("Well", era, art));
        }

        [Test]
        public void The_iron_parish_pump_is_the_industrial_pump_and_later_ages_wear_their_own()
        {
            var art = Art("WaterPump_Information", "WaterPump_Exotic");
            Assert.IsNull(EraLooks.LookFor("WaterPump", "Industrial", art));
            Assert.AreEqual("WaterPump_Information", EraLooks.LookFor("WaterPump", "Information", art));
            Assert.AreEqual("WaterPump_Exotic", EraLooks.LookFor("WaterPump", "Exotic", art));
        }
    }
}
