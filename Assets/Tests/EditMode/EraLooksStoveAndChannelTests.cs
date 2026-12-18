using System;
using System.Collections.Generic;

using NUnit.Framework;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// The iron stove arrives with the industrial age and the irrigation channel with farming. Each ships its
    /// arrival age's look as its own model, so <see cref="EraLooks"/> returns no look in that age and the later
    /// looks after it; neither needs a base-era entry.
    /// </summary>
    public sealed class EraLooksStoveAndChannelTests
    {
        private static Func<string, bool> Art(params string[] families)
        {
            var set = new HashSet<string>(families);
            return set.Contains;
        }

        [Test]
        public void The_iron_range_is_the_industrial_stove_and_later_ages_wear_their_own()
        {
            var art = Art("IronStove_Information", "IronStove_Exotic");
            Assert.IsNull(EraLooks.LookFor("IronStove", "Industrial", art));
            Assert.AreEqual("IronStove_Information", EraLooks.LookFor("IronStove", "Information", art));
            Assert.AreEqual("IronStove_Exotic", EraLooks.LookFor("IronStove", "Exotic", art));
        }

        [TestCase("Agrarian", null)]
        [TestCase("Bronze", "IrrigationChannel_Bronze")]
        [TestCase("Classical", "IrrigationChannel_Classical")]
        [TestCase("Medieval", "IrrigationChannel_Medieval")]
        [TestCase("Industrial", "IrrigationChannel_Industrial")]
        [TestCase("Information", "IrrigationChannel_Information")]
        [TestCase("Exotic", "IrrigationChannel_Exotic")]
        public void An_earth_ditch_is_the_farming_channel_and_every_later_age_lines_it_its_own_way(string era, string expected)
        {
            var art = Art("IrrigationChannel_Bronze", "IrrigationChannel_Classical", "IrrigationChannel_Medieval",
                "IrrigationChannel_Industrial", "IrrigationChannel_Information", "IrrigationChannel_Exotic");
            Assert.AreEqual(expected, EraLooks.LookFor("IrrigationChannel", era, art));
        }
    }
}
