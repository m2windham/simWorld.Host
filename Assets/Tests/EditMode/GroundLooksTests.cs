using NUnit.Framework;

namespace SimWorldHost.Tests
{
    /// <summary>Wild undergrowth draws the growth of the ground it stands on (<see cref="GroundLooks"/>).</summary>
    public sealed class GroundLooksTests
    {
        [TestCase("Sand", "Sand")]
        [TestCase("SoilRich", "Rich")]
        [TestCase("Gravel", "Gravel")]
        [TestCase("Marsh", "Marsh")]
        [TestCase("MarshyTerrain", "Marsh")]
        [TestCase("Mud", "Marsh")]
        [TestCase("Soil", null)]
        [TestCase("IrrigatedSand", null)]
        [TestCase("WaterShallow", null)]
        [TestCase(null, null)]
        public void Each_ground_has_its_kind_and_ordinary_or_watered_soil_keeps_the_own_look(string terrain, string expected)
        {
            Assert.AreEqual(expected, GroundLooks.KindFor(terrain));
        }

        [Test]
        public void A_ground_look_is_drawn_where_its_art_exists_and_otherwise_the_own_look()
        {
            Assert.AreEqual("WildPlant_Sand", GroundLooks.FamilyFor("WildPlant", "Sand", f => f == "WildPlant_Sand"));
            Assert.AreEqual("WildPlant", GroundLooks.FamilyFor("WildPlant", "Sand", f => false));
            Assert.AreEqual("WildPlant", GroundLooks.FamilyFor("WildPlant", null, f => true));
        }

        [Test]
        public void Only_wild_undergrowth_takes_its_look_from_the_ground()
        {
            Assert.IsTrue(GroundLooks.Handles("WildPlant"));
            Assert.IsFalse(GroundLooks.Handles("Plant_Potato"), "A sown crop is the crop, whatever it is sown in.");
            Assert.AreEqual("Plant_Potato", GroundLooks.FamilyFor("Plant_Potato", "Sand", f => true));
        }

        [TestCase("WildPlant")]
        [TestCase("WildPlant_Rich")]
        [TestCase("WildPlant_Sand")]
        [TestCase("WildPlant_Gravel")]
        [TestCase("WildPlant_Marsh")]
        public void Every_ground_look_ships_four_kinds_of_growth(string family)
        {
            VisualRegistry.EnsureLoaded();
            if (VisualRegistry.LoadedDefNameCount == 0) Assert.Ignore("No art imported; the fallback path covers this case.");
            Assert.AreEqual(4, VisualRegistry.VariantCount(family), family);
        }
    }
}
