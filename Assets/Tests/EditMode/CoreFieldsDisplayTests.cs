using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using NUnit.Framework;
using SimWorld.Map.View;
using SimWorldHost.UI;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// Backlog 11, host side: the Build list under the core's headings (<see cref="BuildHeadings"/>) and the
    /// roster's hover saying what each person has in hand (<see cref="GearText.InHand"/>). Pure: no scene.
    /// </summary>
    public class CoreFieldsDisplayTests
    {
        private static GearView Gear(string label, string era, float hp) =>
            (GearView)System.Activator.CreateInstance(typeof(GearView), BindingFlags.NonPublic | BindingFlags.Instance, null,
                new object[] { "Spear", label, null, GearSlot.Weapon, hp, era == null ? null : "Bronze", era }, CultureInfo.InvariantCulture);

        [Test]
        public void HeadingsFollowTheCoresOrderAndOptionsKeepTheirs()
        {
            var items = new List<(string def, string cat, string label, int order)>
            {
                ("Bed", "Furniture", "furniture", 20),
                ("Wall", "Structure", "structure", 10),
                ("StorageHut", "Storage", "storage", 30),
                ("Door", "Structure", "structure", 10),
                ("Stool", "Furniture", "furniture", 20),
            };
            var groups = BuildHeadings.Group(items, i => i.order, i => i.cat, i => i.label);
            Assert.AreEqual(3, groups.Count);
            Assert.AreEqual("Structure", groups[0].group);
            CollectionAssert.AreEqual(new[] { "Wall", "Door" }, groups[0].options.ConvertAll(i => i.def));
            Assert.AreEqual("Furniture", groups[1].group);
            CollectionAssert.AreEqual(new[] { "Bed", "Stool" }, groups[1].options.ConvertAll(i => i.def));
            Assert.AreEqual("Storage", groups[2].group);
        }

        [Test]
        public void AHeadingReadsWithACapital()
        {
            Assert.AreEqual("Miscellaneous", BuildHeadings.HeadingOf("miscellaneous"));
            Assert.AreEqual("Other", BuildHeadings.HeadingOf(null));
        }

        [Test]
        public void TheRosterSaysWhatIsInHand()
        {
            Assert.AreEqual("In hand: bronze spear (Bronze age)", GearText.InHand(Gear("bronze spear", "Bronze age", 1f)));
            Assert.AreEqual("In hand: club (40%)", GearText.InHand(Gear("club", null, 0.4f)));
            Assert.AreEqual("Nothing in hand.", GearText.InHand(null));
        }
    }
}
