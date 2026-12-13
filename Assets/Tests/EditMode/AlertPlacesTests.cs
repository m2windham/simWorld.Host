using System.Collections.Generic;
using NUnit.Framework;
using SimWorldHost.UI;

namespace SimWorldHost.Tests
{
    /// <summary>A war party's alert points at the edge it comes in by (sim AlertView.Cells): a "Look west" button and a
    /// threat mark on that edge for as long as the alert is up. Pure, so it runs without the editor.</summary>
    public sealed class AlertPlacesTests
    {
        [Test]
        public void EachEdgeIsNamedFromItsCell()
        {
            Assert.AreEqual("west", AlertPlaces.EdgeName(0, 19, 50, 40));
            Assert.AreEqual("east", AlertPlaces.EdgeName(49, 19, 50, 40));
            Assert.AreEqual("south", AlertPlaces.EdgeName(24, 0, 50, 40));
            Assert.AreEqual("north", AlertPlaces.EdgeName(24, 39, 50, 40));
            Assert.IsNull(AlertPlaces.EdgeName(10, 10, 50, 40), "Inside the map is no edge.");
            Assert.IsNull(AlertPlaces.EdgeName(0, 0, 0, 0), "No map, no edge.");
        }

        [Test]
        public void TheButtonSaysWhichWayToLook()
        {
            Assert.AreEqual("Look west", AlertPlaces.LookLabel("west"));
            Assert.AreEqual("Look there", AlertPlaces.LookLabel(null));
            StringAssert.Contains("west edge", AlertPlaces.LookTip("west"));
        }

        [Test]
        public void NoAlertsMarkNothing()
        {
            var spots = new List<MarkSpot>();
            EventMarkers.AddAlertSpots(7, null, spots);
            Assert.IsEmpty(spots);
        }
    }
}
