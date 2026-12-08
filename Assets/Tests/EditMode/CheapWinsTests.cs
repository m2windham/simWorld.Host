using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SimWorld.Sim;
using SimWorldHost;
using SimWorldHost.UI;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// The cheap wins of the 2026-11-24 UX and graphics plans: the work grid's column names, decisions that
    /// wait for the player, the research pick, autosave, the map edge, pawn markers and outfit colours.
    /// </summary>
    public sealed class CheapWinsTests
    {
        private PanelTestWorld _world;

        [SetUp]
        public void SetUp()
        {
            CoreContentBootstrap.EnsureLoaded();
            Assert.IsNull(Find.CurrentGame, "Precondition: no world in EditMode.");
            _world = new PanelTestWorld();
        }

        [TearDown]
        public void TearDown() => _world.Dispose();

        // ---- 1. work grid headers ----

        [Test]
        public void TheWorkColumnNamesFollowWhereTheScrollLeavesTheRows()
        {
            UiShell shell = _world.StartedShell(out int _);
            shell.RegisterTabs.Click(RegisterTab.Work);
            WorkPrioritiesPanel work = shell.Register.Work;
            ScrollRect scroll = work.transform.Find("RowsView").GetComponent<ScrollRect>();

            // The panel follows a position the rows were asked for, then the scroll clamps them back and says
            // so (its LateUpdate): the names must end where the rows end, not where they were asked to go.
            scroll.content.anchoredPosition = new Vector2(-5000f, 0f);
            work.FollowScroll();
            scroll.content.anchoredPosition = new Vector2(-40f, 0f);
            scroll.onValueChanged.Invoke(scroll.normalizedPosition);
            Assert.AreEqual(UiStyle.Padding - 40f, work.HeaderOffset, 1e-3f);
        }

        [Test]
        public void EveryWorkColumnNameSitsOverItsCells()
        {
            UiShell shell = _world.StartedShell(out int _);
            shell.RegisterTabs.Click(RegisterTab.Work);
            WorkPrioritiesPanel work = shell.Register.Work;
            var panel = (RectTransform)work.transform;
            ScrollRect scroll = work.transform.Find("RowsView").GetComponent<ScrollRect>();
            scroll.content.anchoredPosition = new Vector2(-90f, 0f);
            work.FollowScroll();
            LayoutRebuilder.ForceRebuildLayoutImmediate(panel);
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)work.transform.Find("ColumnsView/Columns"));
            LayoutRebuilder.ForceRebuildLayoutImmediate(scroll.content);
            work.FollowScroll();

            List<RectTransform> headers = work.transform.Find("ColumnsView/Columns").Cast<RectTransform>()
                .Where(t => t.name == "Column" && t.gameObject.activeSelf).ToList();
            RectTransform firstRow = scroll.content.Cast<RectTransform>().First(t => t.name == "Citizen" && t.gameObject.activeSelf);
            List<RectTransform> cells = firstRow.Cast<RectTransform>().Where(t => t.name == "Cell" && t.gameObject.activeSelf).ToList();

            Assert.Greater(headers.Count, 0);
            Assert.AreEqual(cells.Count, headers.Count, "One name per column, all of them.");
            for (int i = 0; i < headers.Count; i++)
            {
                float headerX = panel.InverseTransformPoint(headers[i].TransformPoint(headers[i].rect.center)).x;
                float cellX = panel.InverseTransformPoint(cells[i].TransformPoint(cells[i].rect.center)).x;
                Assert.AreEqual(cellX, headerX, 0.5f, $"Column {i} ({headers[i].GetComponent<TextMeshProUGUI>().text}) is over its cells.");
            }
        }

        // ---- 2. decisions wait for the player ----

        private static Decision D(DecisionKind kind, string key) => new Decision(kind, key, key);

        [Test]
        public void WhatIsThereAtTheFirstReadWaitsButHasNotArrived()
        {
            var watch = new DecisionWatch();
            var arrived = new List<Decision>();
            watch.Read(new[] { D(DecisionKind.Letter, "letter:1"), D(DecisionKind.Trader, "trader:5:100"), D(DecisionKind.Treaty, "treaty:9") }, arrived);
            Assert.AreEqual(0, arrived.Count, "A load or a new game is the baseline.");
            CollectionAssert.AreEqual(new[] { "letter:1", "trader:5:100" }, watch.Pending.Select(d => d.Key),
                "A treaty open at the start is not news; the question and the trader still wait.");
        }

        [Test]
        public void ANewQuestionArrivesOnceAndWaitsUntilItIsAnswered()
        {
            var watch = new DecisionWatch();
            var arrived = new List<Decision>();
            watch.Read(new Decision[0], arrived);
            watch.Read(new[] { D(DecisionKind.Letter, "letter:2") }, arrived);
            Assert.AreEqual(1, arrived.Count);
            Assert.AreEqual(RegisterTab.Letters, arrived[0].Tab);
            watch.Read(new[] { D(DecisionKind.Letter, "letter:2") }, arrived);
            Assert.AreEqual(0, arrived.Count, "Still there is not arriving again.");
            Assert.AreEqual(1, watch.Pending.Count);
            watch.Acknowledge(RegisterTab.Letters);
            Assert.AreEqual(1, watch.Pending.Count, "Looking at a question does not answer it.");
            watch.Read(new Decision[0], arrived);
            Assert.AreEqual(0, watch.Pending.Count, "Answered: gone.");
        }

        [Test]
        public void ATreatyOfferIsNewsOnceAndSeenOnceDiplomacyIsOpen()
        {
            var watch = new DecisionWatch();
            var arrived = new List<Decision>();
            watch.Read(new Decision[0], arrived);
            watch.Read(new[] { D(DecisionKind.Treaty, "treaty:4") }, arrived);
            Assert.AreEqual(RegisterTab.Diplomacy, arrived.Single().Tab);
            watch.Acknowledge(RegisterTab.Diplomacy);
            Assert.AreEqual(0, watch.Pending.Count);
            watch.Read(new Decision[0], arrived);
            watch.Read(new[] { D(DecisionKind.Treaty, "treaty:4") }, arrived);
            Assert.AreEqual(0, arrived.Count, "An offer that comes and goes is news once a game, not on every swing.");
        }

        [TestCase(true, false, 1, true)]
        [TestCase(false, false, 1, false)]
        [TestCase(true, true, 1, false)]
        [TestCase(true, false, 0, false)]
        public void TheGamePausesForANewDecisionOnlyWithTheOptionOn(bool option, bool paused, int arrivals, bool pauses)
        {
            Assert.AreEqual(pauses, DecisionWatch.ShouldPause(option, paused, arrivals));
        }

        [Test]
        public void TheChipCountsWhatWaits()
        {
            Assert.IsNull(DecisionWatch.ChipText(0));
            Assert.AreEqual("Waiting for you (2)", DecisionWatch.ChipText(2));
            Assert.AreEqual("Trader at Blackland", DecisionWatch.TraderLabel("trader", "Blackland"));
            Assert.AreEqual("Pause on decisions: on", HostOptions.ToggleText(GameMenu.PauseOnDecisionsName, true));
        }

        [Test]
        public void AQuestionLetterPausesTheGameAndOpensTheLetters()
        {
            using (new PausePrefsScope())
            {
                UiShell shell = _world.StartedShell(out int _);
                var pacer = new FakePacer { TicksPerSecond = 30f };
                shell.Bind(pacer, _world.Harness);
                shell.Refresh();
                Assert.IsFalse(pacer.Paused);
                Assert.AreEqual(RegisterTab.None, shell.Register.Open);

                var letter = new SimWorld.Letters.ChoiceLetter
                {
                    def = SimWorld.Letters.LetterDefOf.AcceptQuest,
                    label = "A question",
                    text = "Will you?",
                };
                letter.choices.Add(new SimWorld.Letters.LetterChoice("Yes"));
                letter.choices.Add(new SimWorld.Letters.LetterChoice("No"));
                Find.LetterStack.ReceiveLetter(letter);
                shell.Refresh();

                Assert.IsTrue(pacer.Paused, "A new decision pauses.");
                Assert.AreEqual(RegisterTab.Letters, shell.Register.Open, "And its letter is open.");
                Assert.IsNull(shell.DecisionChip.ShownChip, "The page stands where the card does: the card waits.");
                shell.RegisterTabs.Click(RegisterTab.Letters);
                Assert.AreEqual(RegisterTab.None, shell.Register.Open, "Closed unanswered.");
                StringAssert.StartsWith("Decision", shell.DecisionChip.ShownChip, "Back on the map, the decision card names what waits.");
                Assert.IsNotEmpty(shell.DecisionChip.ShownTitle);
                float cardHeight = ((RectTransform)shell.DecisionChip.transform).rect.height;
                Assert.Greater(shell.CitizenCard.TopMargin, cardHeight, "A pinned citizen card keeps under the decision card.");

                GodCommandsResolve(letter);
                shell.Refresh();
                Assert.IsNull(shell.DecisionChip.ShownChip, "Answered: nothing waits.");
            }
        }

        [Test]
        public void WithTheOptionOffANewDecisionOpensButDoesNotPause()
        {
            using (new PausePrefsScope())
            {
                HostOptions.SetPauseOn(PauseKind.Letter, false);
                UiShell shell = _world.StartedShell(out int _);
                var pacer = new FakePacer { TicksPerSecond = 30f };
                shell.Bind(pacer, _world.Harness);
                shell.Refresh();
                var letter = new SimWorld.Letters.ChoiceLetter { def = SimWorld.Letters.LetterDefOf.AcceptQuest, label = "Q", text = "?" };
                letter.choices.Add(new SimWorld.Letters.LetterChoice("Yes"));
                Find.LetterStack.ReceiveLetter(letter);
                shell.Refresh();
                Assert.IsFalse(pacer.Paused);
                Assert.AreEqual(RegisterTab.Letters, shell.Register.Open);
            }
        }

        [TestCase(1280f, 0f, false)]
        [TestCase(1280f, 388f, true)]
        [TestCase(1920f, 388f, false)]
        public void TheStockCardRisesOverTheDockOnlyWhenTheBuildColumnPushesItThere(float width, float shift, bool raised)
        {
            Assert.AreEqual(raised, UiShell.StockOverDock(width, shift));
        }

        [Test]
        public void ADemandsCardSaysWhatRefusingBrings()
        {
            Assert.AreEqual("If refused: they raid you 2 days later with about 14 raiders",
                DecisionWatch.StakesText("they raid you 2 days later with about 14 raiders"));
            Assert.IsNull(DecisionWatch.StakesOf(System.Array.Empty<SimWorld.God.View.PendingLetterView>(), "letter-1"));
        }

        [Test]
        public void EveryKindPausesByDefaultButAResearchPick()
        {
            using (new PausePrefsScope())
            {
                foreach (PauseKind k in GameMenu.PauseKinds)
                    Assert.AreEqual(k != PauseKind.Research, HostOptions.PauseOn(k), k.ToString());
            }
        }

        [TestCase(1)]
        [TestCase(0)]
        public void TheOldSingleSettingKeepsItsMeaningForEveryKind(int old)
        {
            using (new PausePrefsScope())
            {
                PlayerPrefs.SetInt(HostOptions.PauseOnDecisionsKey, old);
                foreach (PauseKind k in GameMenu.PauseKinds)
                    Assert.AreEqual(old != 0, HostOptions.PauseOn(k), "Saved before the split: " + k);
                HostOptions.SetPauseOn(PauseKind.Research, old == 0);
                Assert.AreEqual(old == 0, HostOptions.PauseOn(PauseKind.Research), "A kind's own setting wins.");
                Assert.AreEqual(old != 0, HostOptions.PauseOn(PauseKind.Raid), "The others keep the old one.");
            }
        }

        [TestCase(SimWorldHost.UI.DecisionKind.Letter, PauseKind.Letter)]
        [TestCase(SimWorldHost.UI.DecisionKind.Trader, PauseKind.Trader)]
        [TestCase(SimWorldHost.UI.DecisionKind.Treaty, PauseKind.Treaty)]
        [TestCase(SimWorldHost.UI.DecisionKind.Research, PauseKind.Research)]
        [TestCase(SimWorldHost.UI.DecisionKind.EraPath, PauseKind.EraPath)]
        public void EachDecisionAnswersToItsKindsOption(SimWorldHost.UI.DecisionKind kind, PauseKind option)
        {
            Assert.AreEqual(option, DecisionWatch.PauseKindOf(kind));
        }

        [Test]
        public void TheMenuTogglesEachKindAndRemembersIt()
        {
            using (new PausePrefsScope())
            {
                UiShell shell = _world.StartedShell(out _);
                GameMenu menu = shell.Menu;
                foreach (PauseKind k in GameMenu.PauseKinds)
                    Assert.AreEqual(HostOptions.ToggleText(GameMenu.PauseName(k), k != PauseKind.Research), menu.ShownPause(k));
                menu.TogglePause(PauseKind.Research);
                Assert.IsTrue(HostOptions.PauseOn(PauseKind.Research));
                Assert.AreEqual(1, PlayerPrefs.GetInt(HostOptions.PauseKey(PauseKind.Research), 0), "Kept per user.");
                Assert.AreEqual("Research: on", menu.ShownPause(PauseKind.Research));
                menu.TogglePause(PauseKind.Raid);
                Assert.AreEqual("Raids: off", menu.ShownPause(PauseKind.Raid));
                Assert.IsTrue(HostOptions.PauseOn(PauseKind.Letter), "One kind's toggle leaves the others.");
            }
        }

        [Test]
        public void ARaidLetterPausesWhenTheRaidOptionIsOn()
        {
            using (new PausePrefsScope())
            {
                UiShell shell = _world.StartedShell(out int _);
                var pacer = new FakePacer { TicksPerSecond = 30f };
                shell.Bind(pacer, _world.Harness);
                shell.Refresh();
                var raid = new SimWorld.Letters.StandardLetter { def = SimWorld.Letters.LetterDefOf.ThreatBig, label = "Raid", text = "They come." };
                Find.LetterStack.ReceiveLetter(raid);
                shell.Refresh();
                Assert.IsTrue(pacer.Paused, "A raid pauses by default.");

                pacer.Paused = false;
                HostOptions.SetPauseOn(PauseKind.Raid, false);
                Find.TickManager.DoSingleTick();
                var second = new SimWorld.Letters.StandardLetter { def = raid.def, label = "Raid", text = "More come." };
                Find.LetterStack.ReceiveLetter(second);
                shell.Refresh();
                Assert.IsFalse(pacer.Paused, "Off: the raid is news, not a pause.");
            }
        }

        // ---- 3. research pick on finish ----

        [Test]
        public void TheResearchNoticeOffersWhatCanStartNowGatesFirst()
        {
            UiShell shell = _world.StartedShell(out int _);
            shell.Refresh();
            SimWorld.God.View.GodViewSnapshot god = SimWorld.God.View.GodViewSnapshot.Capture();
            SimWorld.God.View.ResearchProjectOption done = god.Research.Projects.First(p => !p.IsFinished && p.CanStartNow);
            SimWorld.Research.ResearchFinishedLetter.Send(SimWorld.Defs.DefDatabase<SimWorld.Research.ResearchProjectDef>.GetNamed(done.DefName), null);
            shell.Refresh();
            Assert.IsNotNull(shell.Notice.ShownNotice);

            god = SimWorld.God.View.GodViewSnapshot.Capture();
            List<ResearchPick> picks = ResearchNotice.Picks(god.Research.Projects, god.Era.MissingGates, ResearchNotice.MaxPicks);
            Assert.That(picks.Count, Is.InRange(1, ResearchNotice.MaxPicks));
            CollectionAssert.AreEqual(picks.Select(ResearchNotice.PickText), shell.Notice.ShownPicks);
            foreach (ResearchPick pick in picks)
            {
                SimWorld.God.View.ResearchProjectOption o = god.Research.Projects.Single(p => p.DefName == pick.DefName);
                Assert.IsTrue(o.CanStartNow && !o.IsFinished && !o.IsCurrent, pick.DefName);
            }
            int firstOther = picks.FindIndex(p => !p.IsEraGate);
            if (firstOther >= 0) Assert.IsFalse(picks.Skip(firstOther).Any(p => p.IsEraGate), "The era's gates come first.");
            Assert.AreEqual(god.Era.MissingGates.Count(g => g.CanStartNow && !g.IsCurrent) > 0, picks[0].IsEraGate);

            shell.Notice.Study(0);
            Assert.AreEqual(picks[0].DefName, SimWorld.God.View.GodViewSnapshot.Capture().Research.CurrentProjectDefName,
                "Study starts it, through the core.");
            Assert.IsNotNull(shell.Notice.ShownAnswer, "And the core's answer is shown.");
        }

        [Test]
        public void AStudyButtonSaysWhenItGatesTheNextEra()
        {
            Assert.AreEqual("Study Fire, toward the next era", ResearchNotice.PickText(new ResearchPick("Fire", "Fire", true)));
            Assert.AreEqual("Study Slings", ResearchNotice.PickText(new ResearchPick("Slings", "Slings", false)));
        }

        // ---- 4. autosave ----

        [Test]
        public void AutosavesRotateFromTheEmptyOneToTheOldest()
        {
            var t0 = new System.DateTime(2026, 11, 24, 10, 0, 0);
            Assert.AreEqual(0, SimHarness.NextAutosave(new System.DateTime?[] { null, null }));
            Assert.AreEqual(1, SimHarness.NextAutosave(new System.DateTime?[] { t0, null }));
            Assert.AreEqual(0, SimHarness.NextAutosave(new System.DateTime?[] { t0, t0.AddMinutes(1) }));
            Assert.AreEqual(1, SimHarness.NextAutosave(new System.DateTime?[] { t0.AddMinutes(2), t0.AddMinutes(1) }));
        }

        [TestCase(new[] { "Unity.exe", "-batchmode" }, false)]
        [TestCase(new[] { "simWorld.exe", "-verify", "out" }, true)]
        [TestCase(new[] { "simWorld.exe", "-framecost", "out", "-framecost-playtest2" }, true)]
        public void VerifyAndFrameCostRunsDoNotAutosave(string[] args, bool measured)
        {
            Assert.AreEqual(measured, SimHarness.IsMeasuredRun(args));
        }

        [Test]
        public void TheGameCallsForAnAutosaveAndItGoesToItsOwnRotatingFiles()
        {
            string folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "simworld-autosave-test-" + System.Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(folder);
            try
            {
                UiShell shell = _world.StartedShell(out int _);
                SimHarness harness = _world.Harness;
                harness.AutosaveFolder = folder;
                Assert.IsTrue(harness.AutosaveHooked, "The running game's call reaches the harness.");
                Assert.AreEqual(SimHarness.AutosaveIntervalTicks, Find.CurrentGame.AutosaveIntervalTicks, "Once a game day.");

                Find.CurrentGame.AutosaveIntervalTicks = 1;
                Find.TickManager.DoSingleTick();
                Find.TickManager.DoSingleTick();
                Assert.IsTrue(harness.AutosavePending, "The call is noted inside the tick, to be written after it.");

                for (int i = 0; i < SimHarness.AutosaveCount; i++)
                {
                    Assert.IsFalse(Enumerable.Range(0, GameMenu.SlotCount).Select(GameMenu.SlotPath).Contains(harness.AutosavePath(i)),
                        "Autosaves never write over the menu's own slots.");
                }
                string first = harness.WriteAutosave();
                Assert.AreEqual(harness.AutosavePath(0), first);
                System.IO.File.SetLastWriteTimeUtc(first, System.DateTime.UtcNow.AddMinutes(-5));
                Assert.AreEqual(harness.AutosavePath(1), harness.WriteAutosave());
                Assert.AreEqual(harness.AutosavePath(0), harness.WriteAutosave(), "Then the oldest again.");

                GameMenu menu = shell.Menu;
                menu.Bind(harness);
                menu.ChooseAutosave(0);
                Assert.AreEqual(harness.AutosavePath(0), menu.SavePath);
                StringAssert.StartsWith("Autosave 1", menu.ShownSlotInfo);
                StringAssert.Contains("saved", menu.ShownSlotInfo);
                menu.AskSave();
                Assert.AreEqual(GameMenu.AutosaveIsLoadOnly, menu.ShownFeedback, "An autosave is load only.");
                Assert.IsTrue(harness.LoadGame(menu.SavePath), harness.Status);
                Assert.IsTrue(harness.AutosaveHooked, "A loaded game is listened to as well.");
            }
            finally
            {
                System.IO.Directory.Delete(folder, true);
            }
        }

        // ---- 6. pawn visibility

        [TestCase(6f, 1f)]
        [TestCase(12f, 1f)]
        [TestCase(36f, 1.4f)]
        [TestCase(60f, 1.8f)]
        [TestCase(260f, 1.8f)]
        public void PawnsGrowAsTheCameraPullsBack(float viewSize, float scale)
        {
            Assert.AreEqual(scale, PawnMarks.ZoomScale(viewSize), 1e-4f);
        }

        [TestCase(true, true, "Berserk", PawnMarks.PlayerFaction, PawnMark.Dead)]
        [TestCase(false, true, "Berserk", PawnMarks.PlayerFaction, PawnMark.Downed)]
        [TestCase(false, false, "Berserk", PawnMarks.PlayerFaction, PawnMark.Hostile)]
        [TestCase(false, false, null, PawnMarks.PlayerFaction, PawnMark.Citizen)]
        [TestCase(false, false, null, "TribalCivilization", PawnMark.None)]
        [TestCase(false, false, null, null, PawnMark.None)]
        [TestCase(false, false, "Manhunter", null, PawnMark.Hostile)]
        public void APawnsMarkerSaysWhoseItIsAndWhetherItIsDown(bool dead, bool downed, string mental, string faction, PawnMark mark)
        {
            PawnMarks.SetHostile(null);
            Assert.AreEqual(mark, PawnMarks.MarkFor(dead, downed, mental, faction));
        }

        [Test]
        public void EveryMarkerHasItsOwnColour()
        {
            var seen = new HashSet<Color>();
            foreach (PawnMark m in new[] { PawnMark.Citizen, PawnMark.Hostile, PawnMark.Downed, PawnMark.Dead })
            {
                Color c = PawnMarks.MarkColour(m);
                Assert.AreEqual(1f, c.a, $"{m} is opaque");
                Assert.IsTrue(seen.Add(c), $"{m} has a colour of its own");
            }
        }

        // ---- 7. tunic tint

        [TestCase(new[] { "Apparel_Pants", "Apparel_TribalRobe" }, "hide", 1f)]
        [TestCase(new[] { "Apparel_TribalRobe", "Apparel_Parka" }, "wattle", 1f)]
        [TestCase(new[] { "Apparel_HideArmor", "Apparel_Parka" }, "hide", 0.75f)]
        [TestCase(new[] { "Apparel_Parka", "Apparel_ChainShirt" }, "ore_silver", 1f)]
        [TestCase(new[] { "Apparel_ChainShirt", "Apparel_PlateArmor" }, "ore_steel", 1f)]
        [TestCase(new[] { "Apparel_FlakVest" }, "leaf_dry", 1f)]
        [TestCase(new[] { "Apparel_Shirt", "Apparel_Pants" }, null, 1f)]
        [TestCase(new string[0], null, 1f)]
        public void OurOwnTunicsTakeTheColourOfTheOutermostApparel(string[] apparel, string swatch, float shade)
        {
            Assert.AreEqual(swatch, PawnMarks.TunicSwatch(PawnMarks.PlayerFaction, apparel, out float got));
            Assert.AreEqual(shade, got);
        }

        [Test]
        public void AnotherCivilizationsPeopleWearItsColourWhateverTheyWear()
        {
            var armour = new[] { "Apparel_PlateArmor" };
            Assert.AreEqual("copper", PawnMarks.TunicSwatch("TribalCivilization", armour, out _));
            Assert.AreEqual("roof_tile", PawnMarks.TunicSwatch("RoughOutlanders", null, out _));
            string other = PawnMarks.TunicSwatch("SomeNewFaction", null, out _);
            Assert.IsNotNull(other);
            Assert.AreEqual(other, PawnMarks.TunicSwatch("SomeNewFaction", armour, out _), "Stable per faction.");
            Assert.IsNull(PawnMarks.TunicSwatch(null, null, out _), "A wild animal keeps its own colours.");
        }

        [Test]
        public void TheTintIsThePaletteSwatchAndThePaletteStillHasTheTunicTheShaderLooksFor()
        {
            Assert.IsTrue(DefColors.TryPalette("tunic", out Color tunic));
            Assert.IsTrue(ColorUtility.TryParseHtmlString(PawnMarks.TunicSwatchHex, out Color expected));
            Assert.AreEqual((Color32)expected, (Color32)tunic, "FidelityLitForwardPass.hlsl hard-codes this swatch.");

            Assert.IsTrue(DefColors.TryPalette("ore_steel", out Color steel));
            Vector4 tint = PawnMarks.TunicTint(PawnMarks.PlayerFaction, new[] { "Apparel_PlateArmor" });
            Assert.AreEqual(new Vector4(steel.r, steel.g, steel.b, 1f), tint);
            Assert.AreEqual(Vector4.zero, PawnMarks.TunicTint(PawnMarks.PlayerFaction, new[] { "Apparel_Shirt" }), "Alpha 0: untinted.");
            Assert.IsTrue(DefColors.TryPalette("hide", out Color hide));
            Assert.AreEqual(hide.r * 0.75f, PawnMarks.TunicTint(PawnMarks.PlayerFaction, new[] { "Apparel_HideArmor" }).x, 1e-5f);
        }

        // ---- 8. per-frame costs

        [Test]
        public void ThePickersReReadRefillsTheArrayItAlreadyHas()
        {
            _world.StartedShell(out _);
            SimWorld.Map.View.MapViewSnapshot s = SimWorld.Map.View.MapViewSnapshot.Capture();
            float[] fresh = CellPicker.HeightsOf(s, roofsShown: true);
            Assert.IsNotNull(fresh);
            var reuse = new float[fresh.Length];
            for (int i = 0; i < reuse.Length; i++) reuse[i] = 9f;
            Assert.AreSame(reuse, CellPicker.HeightsOf(s, true, reuse), "No new array for the same map.");
            CollectionAssert.AreEqual(fresh, reuse, "And nothing left over from the last read.");
            Assert.AreNotSame(reuse, CellPicker.HeightsOf(s, true, new float[3]), "A different size is a new array.");
        }

        [Test]
        public void TheShellPublishesTheSnapshotItTookForTheEventMarkers()
        {
            UiShell shell = _world.StartedShell(out _);
            shell.Refresh();
            Assert.IsNotNull(UiShell.LatestSnapshot);
            Assert.IsTrue(UiShell.LatestSnapshot.ContentLoaded);
        }

        // ---- 9. day and night

        [Test]
        public void AtHourFourteenTheLightIsExactlyTheBaseline()
        {
            TimeOfDay.DayLight l = TimeOfDay.LightAt(14f, 35f, 25f);
            Assert.AreEqual(35f, l.Pitch);
            Assert.AreEqual(25f, l.Yaw);
            Assert.AreEqual(1f, l.Intensity);
            Assert.AreEqual(Color.white, l.SunTint);
            Assert.AreEqual(Color.white, l.Ambient);
            Assert.IsTrue(l.Shadows);
        }

        [TestCase(0f)]
        [TestCase(2f)]
        [TestCase(4.5f)]
        [TestCase(22f)]
        public void NightIsMoonlitAndReadableNotBlack(float hour)
        {
            TimeOfDay.DayLight l = TimeOfDay.LightAt(hour, 35f, 25f);
            Assert.That(l.Intensity, Is.InRange(0.2f, 0.5f), "A soft moon.");
            Assert.Greater(l.SunTint.b, l.SunTint.r, "Cool.");
            Assert.Greater(l.Ambient.grayscale, 0.4f, "The fill keeps the shaded side readable.");
            Assert.IsFalse(l.Shadows, "No moon shadows.");
        }

        [Test]
        public void TheLightRisesToMiddayAndFallsToEvening()
        {
            Assert.Less(TimeOfDay.LightAt(6.5f, 35f, 25f).Intensity, TimeOfDay.LightAt(9f, 35f, 25f).Intensity);
            Assert.Less(TimeOfDay.LightAt(9f, 35f, 25f).Intensity, TimeOfDay.LightAt(13f, 35f, 25f).Intensity);
            Assert.Less(TimeOfDay.LightAt(18.5f, 35f, 25f).Intensity, TimeOfDay.LightAt(16f, 35f, 25f).Intensity);
            Color dawn = TimeOfDay.LightAt(6.5f, 35f, 25f).SunTint;
            Assert.Less(dawn.b, dawn.r, "Dawn is warm.");
            Assert.Greater(TimeOfDay.LightAt(12f, 35f, 25f).Pitch, TimeOfDay.LightAt(7f, 35f, 25f).Pitch, "Higher at noon.");
        }

        [Test]
        public void TheLightNeverJumpsInStrengthOrFill()
        {
            TimeOfDay.DayLight was = TimeOfDay.LightAt(0f, 35f, 25f);
            for (float h = 0.02f; h <= 24f; h += 0.02f)
            {
                TimeOfDay.DayLight l = TimeOfDay.LightAt(h, 35f, 25f);
                Assert.Less(Mathf.Abs(l.Intensity - was.Intensity), 0.02f, $"{h}");
                Assert.Less(Mathf.Abs(l.Ambient.grayscale - was.Ambient.grayscale), 0.02f, $"{h}");
                was = l;
            }
        }

        [Test]
        public void WithDayAndNightOffOrNoGameTheHourIsFourteen()
        {
            Assert.AreEqual(14f, TimeOfDay.TargetHour(false, null));
            Assert.AreEqual(14f, TimeOfDay.TargetHour(true, null));
            _world.StartedShell(out _);
            SimWorld.God.View.GodViewSnapshot g = SimWorld.God.View.GodViewSnapshot.Capture();
            Assert.AreEqual(g.HourOfDay, TimeOfDay.TargetHour(true, g), 1e-4f, "On, the game's own hour.");
            Assert.AreEqual(14f, TimeOfDay.TargetHour(false, g), "Off, the baseline whatever the hour.");
        }

        [Test]
        public void TheLightEasesTheShortWayRoundAndJumpsOnABigChange()
        {
            Assert.AreEqual(10f, TimeOfDay.Ease(14f, 10f, 0.016f), "Four hours away: a jump.");
            float h = TimeOfDay.Ease(23.5f, 0.5f, 0.05f);
            Assert.That(h, Is.GreaterThan(23.5f).Or.LessThan(0.5f), "Through midnight, not back across the day.");
            Assert.AreEqual(14f, TimeOfDay.Ease(14f, 14f, 0.016f));
        }

        [Test]
        public void TheMenuTurnsDayAndNightOffAndOnAndRemembersIt()
        {
            bool before = HostOptions.DayNight;
            try
            {
                HostOptions.DayNight = true;
                UiShell shell = _world.StartedShell(out _);
                GameMenu menu = shell.Menu;
                Assert.AreEqual(HostOptions.ToggleText(GameMenu.DayNightName, true), menu.ShownDayNight);
                menu.ToggleDayNight();
                Assert.IsFalse(HostOptions.DayNight);
                Assert.AreEqual(0, PlayerPrefs.GetInt(HostOptions.DayNightKey, 1), "Kept per user.");
                Assert.AreEqual(HostOptions.ToggleText(GameMenu.DayNightName, false), menu.ShownDayNight);
            }
            finally
            {
                HostOptions.DayNight = before;
            }
        }

        private static void GodCommandsResolve(SimWorld.Letters.ChoiceLetter letter)
        {
            SimWorld.God.View.PendingLetterView pending = SimWorld.God.View.GodViewSnapshot.Capture().PendingLetters.Single(p => p.Label == letter.label);
            SimWorld.God.View.GodCommands.ResolveLetterChoice(pending.LetterID, 0);
        }

        private sealed class FakePacer : ITickPacer
        {
            public bool Paused { get; set; }
            public float TicksPerSecond { get; set; }
        }
    }
}
