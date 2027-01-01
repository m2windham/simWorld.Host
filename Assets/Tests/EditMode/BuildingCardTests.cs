using NUnit.Framework;

using SimWorldHost.UI;

namespace SimWorldHost.Tests
{
    /// <summary>The building card's words (<see cref="BuildingTerms"/>): every family the core names and every era has
    /// its own short words in the table, and the renewal row reads the right way round.</summary>
    public sealed class BuildingCardTests
    {
        [Test]
        public void Every_family_and_era_has_its_own_words_and_a_tip()
        {
            foreach (string family in BuildingTerms.Families)
            {
                Assert.IsTrue(Strings.Has("bcard.family." + family), family + " has no words of its own");
                Assert.IsNotNull(BuildingTerms.FamilyTip(family), family);
            }
            foreach (string era in EraLooks.Ladder)
                Assert.IsTrue(Strings.Has("bcard.era." + era), era);
            Assert.AreEqual("Bronze Age", BuildingTerms.EraWords("Bronze"));
            Assert.AreEqual("Unknown", BuildingTerms.FamilyWords("Unknown"), "a new family shows its own name, never nothing");
        }

        [Test]
        public void The_renewal_row_says_what_replaces_it_else_what_it_replaces_else_nothing()
        {
            Assert.AreEqual("Being replaced by the guild workshop", BuildingTerms.RenewalWords("guild workshop", true, null, false));
            Assert.AreEqual("Replaces the smith's workshop", BuildingTerms.RenewalWords(null, false, "smith's workshop", true));
            Assert.AreEqual("Replaces an older building", BuildingTerms.RenewalWords(null, false, null, true));
            Assert.IsNull(BuildingTerms.RenewalWords(null, false, null, false));
            Assert.AreEqual("Finished", BuildingTerms.StateWords(true));
        }
    }
}
