using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SimWorldHost.Verify;
using UnityEngine;

namespace SimWorldHost.Tests
{
    /// <summary>The verify mode's report, gates, exit code and tallies (<see cref="VerifyReport"/>).</summary>
    public class VerifyReportTests
    {
        [Serializable]
        private class GateDto
        {
            public string counter;
            public long value;
            public long min;
            public bool passed;
        }

        [Serializable]
        private class GroupDto
        {
            public string id;
            public bool exercised;
            public string source;
            public List<GateDto> gates;
            public string note;
        }

        [Serializable]
        private class ReportDto
        {
            public bool passed;
            public int exitCode;
            public List<string> missingGroups;
            public List<string> unknownGroups;
            public List<GroupDto> groups;
        }

        private static VerifyReport AllPassing()
        {
            var r = new VerifyReport();
            foreach (string id in VerifyReport.ExpectedGroups) r.Group(id, "seam").Set("n", 3).Gate("n", 1);
            return r;
        }

        [Test]
        public void Expected_Groups_Are_The_25_Tracker_Groups()
        {
            Assert.AreEqual(25, VerifyReport.ExpectedGroups.Length);
            Assert.AreEqual(25, VerifyReport.ExpectedGroups.Distinct().Count());
            CollectionAssert.Contains(VerifyReport.ExpectedGroups, "conditions");
            CollectionAssert.Contains(VerifyReport.ExpectedGroups, "offices");
        }

        [TestCase(0, false)]
        [TestCase(4, false)]
        [TestCase(5, true)]
        [TestCase(9, true)]
        public void Gate_Passes_At_Or_Above_Its_Minimum(long value, bool expected)
        {
            VerifyGroup g = new VerifyGroup("health", "seam").Set("hediffsAdded", value).Gate("hediffsAdded", 5);
            Assert.AreEqual(expected, g.Exercised);
        }

        [Test]
        public void Group_Without_Gates_Is_Not_Exercised()
        {
            VerifyGroup g = new VerifyGroup("stats", "core-read").Set("statEvaluations", 100);
            Assert.IsFalse(g.Exercised);
        }

        [Test]
        public void Gate_On_An_Unrecorded_Counter_Fails()
        {
            VerifyGroup g = new VerifyGroup("quests", "seam").Gate("questLettersOffered", 1);
            Assert.AreEqual(0, g["questLettersOffered"]);
            Assert.IsFalse(g.Exercised);
        }

        [Test]
        public void Every_Gate_Must_Pass()
        {
            VerifyGroup g = new VerifyGroup("demography", "seam").Set("births", 1).Set("deaths", 0).Gate("births", 1).Gate("deaths", 1);
            Assert.IsFalse(g.Exercised);
            g.Add("deaths");
            Assert.IsTrue(g.Exercised);
        }

        [Test]
        public void All_Groups_Passing_Exits_Zero()
        {
            VerifyReport r = AllPassing();
            Assert.IsTrue(r.AllPassed);
            Assert.AreEqual(0, r.ExitCode);
        }

        [Test]
        public void One_Failing_Group_Fails_The_Run()
        {
            VerifyReport r = AllPassing();
            r.Find("weather").Gate("weatherChanges", 1);
            Assert.IsFalse(r.AllPassed);
            Assert.AreNotEqual(0, r.ExitCode);
        }

        [Test]
        public void A_Missing_Group_Fails_The_Run()
        {
            var r = new VerifyReport();
            foreach (string id in VerifyReport.ExpectedGroups.Where(id => id != "god")) r.Group(id, "seam").Set("n", 1).Gate("n", 1);
            Assert.IsFalse(r.AllPassed);
            CollectionAssert.AreEqual(new[] { "god" }, r.Missing.ToArray());
            Assert.AreNotEqual(0, r.ExitCode);
        }

        [Test]
        public void An_Unknown_Group_Fails_The_Run()
        {
            VerifyReport r = AllPassing();
            r.Group("rendering", "seam").Set("n", 1).Gate("n", 1);
            Assert.IsFalse(r.AllPassed);
            CollectionAssert.AreEqual(new[] { "rendering" }, r.Unknown.ToArray());
        }

        [Test]
        public void A_Run_Error_Fails_The_Run()
        {
            VerifyReport r = AllPassing();
            r.Error = "Timed out";
            Assert.IsFalse(r.AllPassed);
            Assert.AreNotEqual(0, r.ExitCode);
        }

        [Test]
        public void Json_Parses_And_Carries_Every_Group_With_Its_Gates()
        {
            VerifyReport r = AllPassing();
            r.Find("economy").Set("tradesDone", 0).Gate("tradesDone", 1).Note = "a \"quoted\" note\nwith a newline \\ and a tab\t";
            r.Run("seed", "simworld-host");

            ReportDto dto = JsonUtility.FromJson<ReportDto>(r.ToJson());

            Assert.IsFalse(dto.passed);
            Assert.AreEqual(r.ExitCode, dto.exitCode);
            CollectionAssert.AreEqual(VerifyReport.ExpectedGroups, dto.groups.Select(g => g.id).ToArray());
            GroupDto economy = dto.groups.Single(g => g.id == "economy");
            Assert.IsFalse(economy.exercised);
            Assert.AreEqual("a \"quoted\" note\nwith a newline \\ and a tab\t", economy.note);
            GateDto trades = economy.gates.Single(g => g.counter == "tradesDone");
            Assert.AreEqual(0, trades.value);
            Assert.AreEqual(1, trades.min);
            Assert.IsFalse(trades.passed);
            Assert.IsTrue(dto.groups.Single(g => g.id == "defs").exercised);
            Assert.IsEmpty(dto.missingGroups);
            Assert.IsEmpty(dto.unknownGroups);
        }

        [Test]
        public void Json_Of_An_Empty_Report_Parses_And_Lists_Every_Group_Missing()
        {
            ReportDto dto = JsonUtility.FromJson<ReportDto>(new VerifyReport().ToJson());
            Assert.IsFalse(dto.passed);
            Assert.AreEqual(25, dto.missingGroups.Count);
            Assert.IsEmpty(dto.groups);
        }

        [TestCase("plain", "\"plain\"")]
        [TestCase("a\"b", "\"a\\\"b\"")]
        [TestCase("a\\b", "\"a\\\\b\"")]
        [TestCase("a\u0001b", "\"a\\u0001b\"")]
        public void Quote_Escapes(string input, string expected)
        {
            Assert.AreEqual(expected, VerifyReport.Quote(input));
        }

        [Test]
        public void SaveDiff_Names_Changed_And_Lost_Elements_And_Ignores_Equal_Lines()
        {
            string[] a =
            {
                "<game>", "  <fullness>0.08</fullness>", "  <fullness>0.5</fullness>",
                "  <roomTempSeedX>", "    <li>121</li>", "    <li>35</li>", "  </roomTempSeedX>", "</game>",
            };
            string[] b =
            {
                "<game>", "  <fullness>0.5</fullness>", "  <fullness>0.5</fullness>", "  <roomTempSeedX />", "</game>",
            };

            (long lines, string summary) = SaveDiff.Summarize(a, b, 10);

            // a: one fullness, two li, the open and close of roomTempSeedX; b: one fullness and the empty roomTempSeedX.
            Assert.AreEqual(7, lines);
            StringAssert.Contains("roomTempSeedX x5", summary);
            StringAssert.Contains("fullness x2", summary);
        }

        [Test]
        public void SaveDiff_Of_Identical_Saves_Is_Empty()
        {
            string[] a = { "<game>", "  <x>1</x>", "</game>" };
            (long lines, string summary) = SaveDiff.Summarize(a, a.ToArray(), 10);
            Assert.AreEqual(0, lines);
            Assert.AreEqual("", summary);
        }

        [TestCase("<fullness>0.5</fullness>", "fullness")]
        [TestCase("</roomTempSeedX>", "roomTempSeedX")]
        [TestCase("<roomTempSeedX />", "roomTempSeedX")]
        [TestCase("<li Class=\"SimWorld.Pawns.Pawn\">", "li")]
        [TestCase("plain text", null)]
        public void SaveDiff_ElementName(string line, string expected)
        {
            Assert.AreEqual(expected, SaveDiff.ElementName(line));
        }

        [Test]
        public void JobTally_Counts_A_Job_When_The_Next_Sample_Differs()
        {
            var t = new JobTally();
            t.Observe(1, "Sow");
            t.Observe(1, "Sow");        // still sowing: nothing ended
            t.Observe(1, "Harvest");    // Sow ended
            t.Observe(1, null);         // Harvest ended
            t.Observe(1, "Sow");        // nothing was running
            t.Observe(2, "Sow");        // another citizen's first sample
            t.Observe(2, "Mine");       // Sow ended

            Assert.AreEqual(2, t.EndedOf("Sow"));
            Assert.AreEqual(1, t.EndedOf("Harvest"));
            Assert.AreEqual(0, t.EndedOf("Mine"));
            Assert.AreEqual(3, t.TotalEnded);
            CollectionAssert.AreEquivalent(new[] { "Sow", "Harvest", "Mine" }, t.Seen.ToArray());
        }

        [Test]
        public void HediffTally_Ignores_The_Baseline_And_Counts_Tending_Once()
        {
            var t = new HediffTally();
            t.Observe(1, "Bruise", "left leg", false);   // there at the start
            t.EndBaseline();
            t.Observe(1, "Bruise", "left leg", true);    // tended, but not added
            t.Observe(2, "Cut", "torso", false);
            t.Observe(2, "Cut", "torso", true);
            t.Observe(2, "Cut", "torso", true);
            t.Observe(2, "Cut", "head", false);

            Assert.AreEqual(2, t.Added);
            Assert.AreEqual(2, t.Tended);
            Assert.AreEqual(2, t.AddedByDef["Cut"]);
            Assert.IsFalse(t.AddedByDef.ContainsKey("Bruise"));
        }
    }
}
