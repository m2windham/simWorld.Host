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

        [Serializable]
        private class ScenarioResultDto
        {
            public string scenario;
            public string result;
        }

        [Serializable]
        private class VerdictGroupDto
        {
            public string id;
            public bool passed;
            public List<string> appliesIn;
            public List<ScenarioResultDto> results;
        }

        [Serializable]
        private class VerdictDto
        {
            public bool passed;
            public int exitCode;
            public List<string> scenarios;
            public List<VerdictGroupDto> groups;
            public List<ReportDto> reports;
        }

        [Test]
        public void Economy_Applies_Only_In_The_Populated_Scenario()
        {
            Assert.IsFalse(VerifyScenarios.AppliesIn("economy", VerifyScenarios.Solo));
            Assert.IsTrue(VerifyScenarios.AppliesIn("economy", VerifyScenarios.Populated));
            Assert.IsTrue(VerifyReport.ExpectedGroups.Where(id => id != "economy").All(id => VerifyScenarios.AppliesIn(id, VerifyScenarios.Solo)));
        }

        [Test]
        public void Populated_Judges_The_Groups_Rivals_Reach_And_Quests()
        {
            CollectionAssert.AreEquivalent(
                new[] { "worldgen", "combat", "economy", "quests" },
                VerifyReport.ExpectedGroups.Where(id => VerifyScenarios.AppliesIn(id, VerifyScenarios.Populated)));
        }

        [Test]
        public void Verdict_Ignores_A_Populated_Failure_In_A_Group_Judged_On_Solo()
        {
            VerifyReport populated = AllPassing();
            populated.Find("demography").Gate("births", 1);
            var v = new VerifyVerdict();
            v.Add(VerifyScenarios.Solo, AllPassing());
            v.Add(VerifyScenarios.Populated, populated);
            Assert.AreEqual(VerifyResult.NotApplicable, v.ResultIn("demography", VerifyScenarios.Populated));
            Assert.IsTrue(v.AllPassed);
        }

        // ---- quests: not exercised when none is offered, every offered quest accepted otherwise ----

        [Test]
        public void A_Not_Exercised_Group_Neither_Passes_Nor_Fails_The_Run()
        {
            VerifyReport r = AllPassing();
            VerifyGroup quests = new VerifyReport().Group("quests", "seam+command");
            r.Find("quests").MarkNotExercised("No quest was offered.");

            Assert.IsFalse(r.Find("quests").Exercised);
            Assert.IsTrue(r.Find("quests").IsNotExercised);
            Assert.AreEqual("No quest was offered.", r.Find("quests").Note, "the reason is in the report");
            Assert.IsTrue(r.AllPassed);
            Assert.IsFalse(quests.Acceptable, "a group that neither met a gate nor said why is not acceptable");
            StringAssert.Contains("quests: NOT EXERCISED", r.ToTable());
        }

        [Test]
        public void Quests_Not_Offered_In_Either_Scenario_Are_Not_Exercised_And_Do_Not_Fail()
        {
            VerifyReport solo = AllPassing();
            VerifyReport populated = AllPassing();
            solo.Find("quests").MarkNotExercised("none offered");
            populated.Find("quests").MarkNotExercised("none offered");
            var v = new VerifyVerdict();
            v.Add(VerifyScenarios.Solo, solo);
            v.Add(VerifyScenarios.Populated, populated);

            Assert.AreEqual(VerifyResult.NotExercised, v.GroupResult("quests"));
            Assert.IsTrue(v.AllPassed);
            Assert.AreEqual(0, v.ExitCode);
            StringAssert.Contains("quests: NOT EXERCISED (solo not exercised, populated not exercised)", v.ToTable());
        }

        [Test]
        public void Quests_Offered_In_One_Scenario_Are_Judged_There()
        {
            VerifyReport solo = AllPassing();
            solo.Find("quests").MarkNotExercised("none offered");
            var v = new VerifyVerdict();
            v.Add(VerifyScenarios.Solo, solo);
            v.Add(VerifyScenarios.Populated, AllPassing());

            Assert.AreEqual(VerifyResult.NotExercised, v.ResultIn("quests", VerifyScenarios.Solo));
            Assert.AreEqual(VerifyResult.Pass, v.ResultIn("quests", VerifyScenarios.Populated));
            Assert.AreEqual(VerifyResult.Pass, v.GroupResult("quests"));
        }

        [Test]
        public void An_Offered_Quest_That_Was_Not_Accepted_Fails_The_Group()
        {
            // The runner's gate when quests are offered: every offered letter accepted through the command.
            VerifyReport solo = AllPassing();
            VerifyReport populated = AllPassing();
            solo.Find("quests").MarkNotExercised("none offered");
            const long offered = 2;
            populated.Group("quests", "seam+command").Set("questLettersOffered", offered).Set("questsAcceptedByCommand", 1)
                .Gate("questLettersOffered", 1).Gate("questsAcceptedByCommand", offered);
            var v = new VerifyVerdict();
            v.Add(VerifyScenarios.Solo, solo);
            v.Add(VerifyScenarios.Populated, populated);

            Assert.AreEqual(VerifyResult.Fail, v.GroupResult("quests"));
            Assert.IsFalse(v.AllPassed);
        }

        [Test]
        public void Verdict_Passes_A_Group_Failed_Only_Where_It_Does_Not_Apply()
        {
            VerifyReport solo = AllPassing();
            solo.Find("economy").Gate("tradesDone", 1);   // fails in solo, where economy is not judged
            var v = new VerifyVerdict();
            v.Add(VerifyScenarios.Solo, solo);
            v.Add(VerifyScenarios.Populated, AllPassing());

            Assert.AreEqual(VerifyResult.NotApplicable, v.ResultIn("economy", VerifyScenarios.Solo));
            Assert.IsTrue(v.GroupPassed("economy"));
            Assert.IsTrue(v.AllPassed);
            Assert.AreEqual(0, v.ExitCode);
        }

        [Test]
        public void Verdict_Fails_A_Group_That_Fails_In_Any_Scenario_It_Applies_To()
        {
            VerifyReport populated = AllPassing();
            populated.Find("combat").Gate("raids", 1);
            var v = new VerifyVerdict();
            v.Add(VerifyScenarios.Solo, AllPassing());
            v.Add(VerifyScenarios.Populated, populated);

            Assert.AreEqual(VerifyResult.Pass, v.ResultIn("combat", VerifyScenarios.Solo));
            Assert.AreEqual(VerifyResult.Fail, v.ResultIn("combat", VerifyScenarios.Populated));
            Assert.IsFalse(v.GroupPassed("combat"));
            Assert.AreNotEqual(0, v.ExitCode);
        }

        [Test]
        public void Verdict_Of_Solo_Alone_Fails_Because_Economy_Was_Never_Judged()
        {
            var v = new VerifyVerdict();
            v.Add(VerifyScenarios.Solo, AllPassing());
            Assert.IsFalse(v.GroupPassed("economy"));
            Assert.IsFalse(v.AllPassed);
        }

        [Test]
        public void Verdict_Fails_A_Scenario_That_Errored()
        {
            VerifyReport populated = AllPassing();
            populated.Error = "Timed out";
            var v = new VerifyVerdict();
            v.Add(VerifyScenarios.Solo, AllPassing());
            v.Add(VerifyScenarios.Populated, populated);
            Assert.IsFalse(v.AllPassed);
        }

        [Test]
        public void Empty_Verdict_Fails()
        {
            Assert.IsFalse(new VerifyVerdict().AllPassed);
        }

        [Test]
        public void Verdict_Json_Parses_With_Per_Scenario_Results_And_Embedded_Reports()
        {
            var v = new VerifyVerdict();
            v.Add(VerifyScenarios.Solo, AllPassing());
            v.Add(VerifyScenarios.Populated, AllPassing());

            VerdictDto dto = JsonUtility.FromJson<VerdictDto>(v.ToJson());

            Assert.IsTrue(dto.passed);
            Assert.AreEqual(0, dto.exitCode);
            CollectionAssert.AreEqual(new[] { "solo", "populated" }, dto.scenarios);
            Assert.AreEqual(25, dto.groups.Count);
            VerdictGroupDto economy = dto.groups.Single(g => g.id == "economy");
            CollectionAssert.AreEqual(new[] { "populated" }, economy.appliesIn);
            Assert.AreEqual("n/a", economy.results.Single(r => r.scenario == "solo").result);
            Assert.AreEqual("pass", economy.results.Single(r => r.scenario == "populated").result);
            Assert.AreEqual(2, dto.reports.Count);
            Assert.AreEqual(25, dto.reports[1].groups.Count);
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
