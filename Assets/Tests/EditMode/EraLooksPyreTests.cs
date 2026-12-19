using System;
using System.Collections.Generic;

using NUnit.Framework;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// The funeral pyre is raised in the ages whose custom was fire: its own model is the Bronze Age urnfield crib,
    /// and the Greek and Roman squared stack is its Classical look, worn from then on.
    /// </summary>
    public sealed class EraLooksPyreTests
    {
        [TestCase("Bronze", null)]
        [TestCase("Classical", "FuneralPyre_Classical")]
        [TestCase("Medieval", "FuneralPyre_Classical")]
        public void The_bronze_age_crib_is_the_pyre_and_the_classical_stack_follows_it(string era, string expected)
        {
            var art = new HashSet<string> { "FuneralPyre_Classical" };
            Func<string, bool> has = art.Contains;
            Assert.AreEqual(expected, EraLooks.LookFor("FuneralPyre", era, has));
        }
    }
}
