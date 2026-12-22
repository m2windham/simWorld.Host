using NUnit.Framework;

namespace SimWorldHost.Tests
{
    /// <summary>A sown crop shows shoots, then leaves, then its harvest (<see cref="CropStages"/>).</summary>
    public sealed class CropStagesTests
    {
        [Test]
        public void A_crop_is_a_sprout_then_growing_then_its_own_model()
        {
            System.Func<string, bool> art = f => f == "Plant_Potato_Sprout" || f == "Plant_Potato_Growing";
            Assert.AreEqual("Plant_Potato_Sprout", CropStages.FamilyFor("Plant_Potato", 0, art));
            Assert.AreEqual("Plant_Potato_Growing", CropStages.FamilyFor("Plant_Potato", 1, art));
            Assert.AreEqual("Plant_Potato", CropStages.FamilyFor("Plant_Potato", 2, art));
        }

        [Test]
        public void A_plant_with_no_young_art_keeps_its_own_model_at_every_stage()
        {
            for (int stage = 0; stage <= 2; stage++)
                Assert.AreEqual("Plant_TreeOak", CropStages.FamilyFor("Plant_TreeOak", stage, f => false));
        }

        [Test]
        public void The_stage_boundaries_are_the_renderers_own()
        {
            Assert.AreEqual(CropStages.SproutSuffix, CropStages.SuffixFor(MapRenderer.GrowthStage(0.24f)));
            Assert.AreEqual(CropStages.GrowingSuffix, CropStages.SuffixFor(MapRenderer.GrowthStage(0.25f)));
            Assert.AreEqual(CropStages.GrowingSuffix, CropStages.SuffixFor(MapRenderer.GrowthStage(0.59f)));
            Assert.IsNull(CropStages.SuffixFor(MapRenderer.GrowthStage(0.6f)));
        }

        [TestCase("Plant_Potato")]
        [TestCase("Plant_Rice")]
        [TestCase("Plant_Cotton")]
        [TestCase("Plant_Berry")]
        [TestCase("Plant_Healroot")]
        public void Every_sown_crop_ships_its_young_looks(string crop)
        {
            VisualRegistry.EnsureLoaded();
            if (VisualRegistry.LoadedDefNameCount == 0) Assert.Ignore("No art imported; the fallback path covers this case.");
            Assert.AreEqual(4, VisualRegistry.VariantCount(crop + CropStages.SproutSuffix), crop);
            Assert.AreEqual(4, VisualRegistry.VariantCount(crop + CropStages.GrowingSuffix), crop);
        }
    }
}
