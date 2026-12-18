using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using SimWorld.God.View;
using SimWorldHost.UI;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// A quest offer's terms say, under who sends it, what the sender holds against us (feedback blueprint D): a
    /// tribute demand from a civilization whose tribute we refused reads differently from one out of nowhere.
    /// </summary>
    public sealed class QuestGrievanceTests
    {
        private const string Soured = "things soured when you refused their tribute, 3 days ago.";

        private static QuestOfferView Offer(string civId = "F_Varn") =>
            (QuestOfferView)Activator.CreateInstance(typeof(QuestOfferView), BindingFlags.NonPublic | BindingFlags.Instance, null,
                new object[]
                {
                    "Tribute demand", "A rival civilization demands tribute or threatens reprisal.", "Varn Reach",
                    civId, DiplomaticStanding.Hostile, -40, "140 silver", 140, 312, "nothing", "none", "a raid", 60000, null, null, null,
                },
                CultureInfo.InvariantCulture);

        private static FactionRelationView Civ(string id, string grievance)
        {
            var civ = (FactionRelationView)Activator.CreateInstance(typeof(FactionRelationView), BindingFlags.NonPublic | BindingFlags.Instance, null,
                new object[]
                {
                    id, "Varn Reach", "Rivals", "rival civilization", false, -40, DiplomaticStanding.Hostile, false,
                    (IReadOnlyList<TreatyView>)new List<TreatyView>(), false, "They are hostile.",
                    (IReadOnlyList<TreatyOfferView>)new List<TreatyOfferView>(),
                },
                CultureInfo.InvariantCulture);
            typeof(FactionRelationView).GetProperty(nameof(FactionRelationView.Grievance)).SetValue(civ, grievance);
            return civ;
        }

        [Test]
        public void TheSendersGrievanceFollowsTheFromLine()
        {
            List<TermLine> lines = QuestTerms.Lines(Offer(), null, new[] { Civ("F_Other", "something else"), Civ("F_Varn", Soured) });
            Assert.AreEqual(QuestTerms.From, lines[0].Label);
            Assert.AreEqual(QuestTerms.Grievance, lines[1].Label);
            Assert.AreEqual("Things soured when you refused their tribute, 3 days ago.", lines[1].Value);
            Assert.AreEqual(TermTone.Bad, lines[1].Tone);
        }

        [Test]
        public void NoGrievanceLineWhenTheCoreNamesNoneOrTheSenderIsUnknown()
        {
            Assert.IsFalse(QuestTerms.Lines(Offer(), null, new[] { Civ("F_Varn", null) }).Any(l => l.Label == QuestTerms.Grievance));
            Assert.IsFalse(QuestTerms.Lines(Offer(civId: null), null, new[] { Civ("F_Varn", Soured) }).Any(l => l.Label == QuestTerms.Grievance));
            Assert.IsFalse(QuestTerms.Lines(Offer(), null, null).Any(l => l.Label == QuestTerms.Grievance));
            Assert.AreEqual(QuestTerms.Lines(Offer()).Count, QuestTerms.Lines(Offer(), null, null).Count);
        }

        [Test]
        public void GrievanceOfFindsTheCivilizationById()
        {
            var civs = new[] { Civ("F_A", "a"), Civ("F_B", "b") };
            Assert.AreEqual("b", QuestTerms.GrievanceOf("F_B", civs));
            Assert.IsNull(QuestTerms.GrievanceOf("F_C", civs));
            Assert.IsNull(QuestTerms.GrievanceOf(null, civs));
        }
    }
}
