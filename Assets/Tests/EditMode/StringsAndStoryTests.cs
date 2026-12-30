using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using SimWorld.God.View;
using SimWorld.Health;
using SimWorldHost.UI;
using UnityEngine;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// The host string table (<see cref="Strings"/>) and the logic of the story screens built on it: every key the code
    /// asks for exists, the screens built on the table carry no player words of their own, a translation falls back to
    /// English, and the recap's pages, the ending notice and the great work's celebration step as they should.
    /// </summary>
    public sealed class StringsAndStoryTests
    {
        /// <summary>The files that take every player word from the table. A new screen built on it joins this list.</summary>
        public static readonly string[] TableFiles =
        {
            "Scripts/UI/StoryRecapCard.cs",
            "Scripts/UI/EndingOffer.cs",
            "Scripts/UI/GreatWorkCard.cs",
            "Scripts/UI/OutlawCard.cs",
            "Scripts/UI/AffairsUi.cs",
            // The older screens, converted by the strings lane (2026-12-28), biggest-visible first.
            "Scripts/UI/TitleScreen.cs",
            "Scripts/UI/GameMenu.cs",
            "Scripts/UI/HostOptions.cs",
            "Scripts/UI/SettingsPanel.cs",
            "Scripts/UI/DisplayOptions.cs",
            "Scripts/UI/CreditsPanel.cs",
            "Scripts/UI/TownLostCard.cs",
            "Scripts/UI/FaultNotice.cs",
            "Scripts/UI/LoadingVeil.cs",
            "Scripts/UI/TimeControls.cs",
            "Scripts/UI/SessionFlow.cs",
            "Scripts/UI/ReleaseShell.cs",
            "Scripts/UI/UiConfirm.cs",
            "Scripts/UI/SettlementStatusBar.cs",
            "Scripts/UI/DockKeys.cs",
            "Scripts/UI/RegisterTabs.cs",
            "Scripts/UI/UiShell.cs",
            "Scripts/UI/AlertsStrip.cs",
            "Scripts/UI/LettersPanel.cs",
            // The strings-2 lane (2026-12-28).
            "Scripts/UI/BuildPanel.cs",
            "Scripts/UI/CellInspector.cs",
            "Scripts/UI/CitizenPanel.cs",
            "Scripts/UI/CitizenCard.cs",
            "Scripts/UI/EraPanel.cs",
            "Scripts/UI/EraPathPage.cs",
            "Scripts/UI/ObjectiveCard.cs",
            "Scripts/UI/BuildFinishedNotice.cs",
            "Scripts/UI/StockReadout.cs",
            "Scripts/UI/StorytellerPanel.cs",
            "Scripts/UI/MarkLegend.cs",
            // The strings-3 lane (2026-12-28).
            "Scripts/UI/ChronicleMarks.cs",
            "Scripts/UI/TradePanel.cs",
            "Scripts/UI/RolesPanel.cs",
            "Scripts/UI/StyledEdictPanel.cs",
            "Scripts/UI/DiplomacyPanel.cs",
            "Scripts/UI/NeedsYou.cs",
            "Scripts/UI/BenchBillsPanel.cs",
            "Scripts/UI/ZoneLabels.cs",
            "Scripts/UI/OrdersPanel.cs",
            "Scripts/UI/FirstDaysHints.cs",
            "Scripts/UI/DecisionChip.cs",
            "Scripts/UI/ResearchPanel.cs",
            "Scripts/UI/WorkPrioritiesPanel.cs",
            "Scripts/UI/RosterPanel.cs",
            "Scripts/UI/FirstSteps.cs",
            "Scripts/UI/StrikePanel.cs",
            "Scripts/UI/ChroniclePanel.cs",
            "Scripts/UI/LossTally.cs",
            "Scripts/UI/ResearchNotice.cs",
            "Scripts/UI/EraBanner.cs",
            "Scripts/UI/AlertPlaces.cs",
            "Scripts/UI/LetterFold.cs",
            "Scripts/UI/SettlementPicker.cs",
            "Scripts/UI/ZoneOverlay.cs",
            "Scripts/UI/AreaOverlay.cs",
            "Scripts/UI/DesignationOverlay.cs",
            "Scripts/UI/MapOverlays.cs",
            "Scripts/UI/RectPreview.cs",
            "Scripts/UI/EventMarkers.cs",
            "Scripts/UI/AgeTerms.cs",
            "Scripts/UI/CreedTerms.cs",
            "Scripts/UI/EdictTerms.cs",
            "Scripts/UI/KinTerms.cs",
            "Scripts/UI/NeedTerms.cs",
            "Scripts/UI/StoryTerms.cs",
            "Scripts/UI/TradeTerms.cs",
            "Scripts/UI/GearText.cs",
            "Scripts/UI/TreatyTerms.cs",
            // The strings-4 lane (2026-12-28).
            "Scripts/UI/StrikeTerms.cs",
            "Scripts/UI/ResearchTerms.cs",
            "Scripts/UI/QuestTerms.cs",
            "Scripts/SimHarness.cs",
            "Scripts/CoreContentBootstrap.cs",
            "Scripts/UI/RegisterWindow.cs",
            // The UI polish lane (2026-12-30).
            "Scripts/UI/CardAside.cs",
            "Scripts/UI/UiPage.cs",
        };

        /// <summary>A comment that clears its line: the literal on it is a name, a log line or the core's own text that
        /// the host matches, never shown as the host's words.</summary>
        public const string NotPlayerText = "// not player text";

        // Application.dataPath inside Unity; SIMWORLD_HOST_ASSETS lets the same test run outside it.
        private static string Assets =>
            Environment.GetEnvironmentVariable("SIMWORLD_HOST_ASSETS") ?? Application.dataPath;

        private static readonly Regex KeyCall = new Regex(@"Strings\.(?:Get|Format|EnglishOf)\(\s*""([^""]+)""");
        // A count's key names two lines, ".one" and ".many".
        private static readonly Regex CountCall = new Regex(@"Strings\.Count\(\s*""([^""]+)""");
        private static readonly Regex NameLike = new Regex(@"^[A-Za-z][A-Za-z0-9]*$");
        // What hands a literal straight to the player: a label's text, a hover, a dialog button's or title's words.
        // The screens' own AddButton(parent, "words", ...) helpers count too (their names are the words).
        private static readonly Regex PlayerSink = new Regex(@"(?:\.text\s*=|UiTip\.Set\([^,]+,|(?:Add|Text)Button\([^,]+,|Title\([^,]+,)\s*$");
        // A handle, a file name, a key prefix or a format: no space, and a mark no word carries.
        private static readonly Regex HandleLike = new Regex(@"^[^\s]*[_.\-:/\[\]][^\s]*$");

        /// <summary>Why a literal on <paramref name="line"/> would be player text the table should hold, or null.</summary>
        public static string HardCoded(string literal, string line)
        {
            if (Strings.Has(literal)) return null;
            if (line.Contains(NotPlayerText)) return null;
            if (literal.Length == 1) return null;
            // A key's stem, completed in code from a value ("recap.cause." + cause).
            if (literal.EndsWith(".", StringComparison.Ordinal) && Strings.Keys.Any(k => k.StartsWith(literal, StringComparison.Ordinal))) return null;
            // Rich-text markup and format slots carry no words.
            string bare = Regex.Replace(Regex.Replace(Regex.Replace(literal, "<[^>]*>", string.Empty), @"\{\d+\}", string.Empty),
                @"\\.", string.Empty);
            if (!bare.Any(char.IsLetter)) return null;
            // A single word naming an object or an icon, where it is not handed to something the player reads.
            int at = line.IndexOf("\"" + literal + "\"", StringComparison.Ordinal);
            string before = at >= 0 ? line.Substring(0, at) : line;
            if (NameLike.IsMatch(literal) && !PlayerSink.IsMatch(before)) return null;
            if (HandleLike.IsMatch(literal) && !PlayerSink.IsMatch(before)) return null;
            return "\"" + literal + "\" is player text outside the table";
        }

        [Test]
        public void TheHardCodedMatcherCatchesWordsAndPassesNamesKeysAndMarkup()
        {
            Assert.IsNotNull(HardCoded("Next", "label.text = \"Next\";"));
            Assert.IsNotNull(HardCoded("Go on", "UiTip.Set(button, \"Go on\");"));
            Assert.IsNotNull(HardCoded("Pay", "UiModal.TextButton(row, \"Pay\", 80f, false, Lever.PayOutlaws, Pay);"));
            Assert.IsNotNull(HardCoded("The town is gone.", "x = \"The town is gone.\";"));
            Assert.IsNull(HardCoded("StoryRecap", "UiModal.Create(\"StoryRecap\", parent, Width, out inner);"));
            Assert.IsNull(HardCoded("recap.next", "Strings.Get(\"recap.next\")"));
            Assert.IsNull(HardCoded("\\n", "a + \"\\n\" + b"));
            Assert.IsNull(HardCoded("recap.cause.", "Strings.Get(\"recap.cause.\" + cause)"));
            Assert.IsNull(HardCoded("Previous", "UiModal.GlyphButton(nav, \"Previous\", Strings.Get(\"recap.back\"), 30f, Lever.RecapStep, Back, tip);"));
            Assert.IsNull(HardCoded("Quiet", "Text(_body, \"Quiet\", 18, ink).text = Strings.Get(\"recap.quietAge\");"));
            Assert.IsNull(HardCoded("{0}  <color=#{1}><size=85%>{2}</size></color>", "const string NoteMarkup = ..."));
            Assert.IsNotNull(HardCoded("Credits", "AddButton(card, \"Credits\", false, Lever.ShowCredits, Show);"), "A screen's own AddButton helper.");
            Assert.IsNull(HardCoded("simworld-save.xml", "string name = \"simworld-save.xml\";"));
            Assert.IsNull(HardCoded("Volume_", "UiStyle.CreateRect(\"Volume_\" + name, box);"));
            Assert.IsNull(HardCoded("x", "closeLabel.text = \"x\";"), "A one-character fallback glyph.");
            Assert.IsNull(HardCoded("Save  F5", "AddButton(b, \"Save  F5\", 86f, Save); " + NotPlayerText + ": a name"));
            Assert.IsNotNull(HardCoded("Done:", "label.text = \"Done:\";"), "A word with a colon, shown, is still words.");
        }

        [Test]
        public void TheTableScreensCarryNoPlayerWordsOfTheirOwn()
        {
            var problems = new List<string>();
            foreach (string file in TableFiles)
            {
                string path = Path.Combine(Assets, file);
                Assert.IsTrue(File.Exists(path), "Missing " + path);
                string[] lines = File.ReadAllLines(path);
                foreach ((int line, string text) in PlayerTextTests.StringLiterals(File.ReadAllText(path)))
                {
                    string why = HardCoded(text, lines[line - 1]);
                    if (why != null) problems.Add(file + ":" + line + ": " + why);
                }
            }
            Assert.IsEmpty(problems, string.Join("\n", problems));
        }

        [Test]
        public void EveryKeyTheCodeAsksForIsInTheTable()
        {
            var missing = new List<string>();
            int asked = 0;
            foreach (string file in Directory.EnumerateFiles(Path.Combine(Assets, "Scripts"), "*.cs", SearchOption.AllDirectories))
            {
                foreach (Match m in KeyCall.Matches(File.ReadAllText(file)))
                {
                    asked++;
                    // A stem ending in a dot is completed from a value; the enum checks below cover those.
                    if (m.Groups[1].Value.EndsWith(".", StringComparison.Ordinal)) continue;
                    if (!Strings.Has(m.Groups[1].Value)) missing.Add(Path.GetFileName(file) + ": " + m.Groups[1].Value);
                }
                foreach (Match m in CountCall.Matches(File.ReadAllText(file)))
                {
                    asked++;
                    foreach (string form in new[] { ".one", ".many" })
                        if (!Strings.Has(m.Groups[1].Value + form)) missing.Add(Path.GetFileName(file) + ": " + m.Groups[1].Value + form);
                }
            }
            // Keys built from a value: one per cause of a loss (bar Unknown) and per remembered role.
            foreach (RecapCause cause in Enum.GetValues(typeof(RecapCause)))
                if (cause != RecapCause.Unknown && !Strings.Has("recap.cause." + cause)) missing.Add("recap.cause." + cause);
            foreach (RecapRole role in Enum.GetValues(typeof(RecapRole)))
                if (!Strings.Has("recap.role." + role)) missing.Add("recap.role." + role);
            // The older screens' keys built from an enum or a handle list.
            foreach (PauseKind kind in GameMenu.PauseKinds)
            {
                if (!Strings.Has("menu.pause." + kind)) missing.Add("menu.pause." + kind);
                if (!Strings.Has("menu.pauseTip." + kind)) missing.Add("menu.pauseTip." + kind);
            }
            foreach (string bus in GameMenu.VolumeNames)
                if (!Strings.Has("menu.volume." + bus)) missing.Add("menu.volume." + bus);
            foreach (DisplaySetting setting in Enum.GetValues(typeof(DisplaySetting)))
            {
                if (!Strings.Has("display.label." + setting)) missing.Add("display.label." + setting);
                if (!Strings.Has("display.tip." + setting)) missing.Add("display.tip." + setting);
            }
            foreach (WindowChoice choice in Enum.GetValues(typeof(WindowChoice)))
                if (!Strings.Has("display.window." + choice)) missing.Add("display.window." + choice);
            foreach (GraphicsLevel level in Enum.GetValues(typeof(GraphicsLevel)))
                if (!Strings.Has("display.quality." + level)) missing.Add("display.quality." + level);
            foreach (string group in BuildPanel.HeadingWords)
                if (!Strings.Has("build.heading." + group)) missing.Add("build.heading." + group);
            foreach ((string group, string[] _) in BuildPanel.GoodsGroups)
            {
                if (!Strings.Has("build.goods." + group.Replace(" ", string.Empty))) missing.Add("build.goods." + group);
                if (!Strings.Has("build.goodsInLine." + group.Replace(" ", string.Empty))) missing.Add("build.goodsInLine." + group);
            }
            foreach (string head in RosterPanel.HeadNames)
            {
                if (!Strings.Has("roster.head." + head)) missing.Add("roster.head." + head);
                if (!Strings.Has("roster.sortTip." + head)) missing.Add("roster.sortTip." + head);
            }
            foreach (string edge in new[] { "west", "east", "south", "north" })
            {
                if (!Strings.Has("alert.look." + edge)) missing.Add("alert.look." + edge);
                if (!Strings.Has("alert.lookTip." + edge)) missing.Add("alert.lookTip." + edge);
            }
            foreach (DiplomaticStanding standing in Enum.GetValues(typeof(DiplomaticStanding)))
                if (!Strings.Has("diplo.standing." + standing)) missing.Add("diplo.standing." + standing);
            if (!Strings.Has("build.goods." + BuildPanel.AllGoods.Replace(" ", string.Empty))) missing.Add("build.goods.AllGoods");
            foreach (MedicalCareCategory care in BuildPanel.MedicalCareOptions)
                if (!Strings.Has("build.care." + care)) missing.Add("build.care." + care);
            foreach (string stat in new[] { "People", "Food", "Mood", "Health" })
                if (!Strings.Has("status.stat." + stat)) missing.Add("status.stat." + stat);
            foreach ((string label, RegisterTab _, Lever _) in RegisterTabs.Items)
            {
                if (!Strings.Has("dock." + label)) missing.Add("dock." + label);
                if (!Strings.Has("dock.tip." + label)) missing.Add("dock.tip." + label);
            }
            // The inspector's line labels are English handles, shown through insp.label.<label without spaces>.
            string inspector = File.ReadAllText(Path.Combine(Assets, "Scripts/UI/CellInspector.cs"));
            foreach (Match m in new Regex(@"(?:new InspectorLine\(|AddIfAny\(into, |const string \w+Label = )""([^""]+)""").Matches(inspector))
                if (!Strings.Has("insp.label." + m.Groups[1].Value.Replace(" ", string.Empty))) missing.Add("insp.label." + m.Groups[1].Value);
            // An ordinal's four forms (BuildFinishedNotice.Ordinal), one per English suffix.
            foreach (string form in new[] { "st", "nd", "rd", "th" })
                if (!Strings.Has("notice.ordinalN." + form)) missing.Add("notice.ordinalN." + form);
            // The quest offer's line labels are handles too, shown through quest.label.<label without spaces>.
            foreach (string label in QuestTerms.LabelHandles)
                if (!Strings.Has("quest.label." + label.Replace(" ", string.Empty))) missing.Add("quest.label." + label);
            foreach (DiplomaticStanding standing in Enum.GetValues(typeof(DiplomaticStanding)))
                if (!Strings.Has("quest.standing." + standing)) missing.Add("quest.standing." + standing);
            foreach ((string group, string[] _) in CitizenPanel.SkillGroups)
                if (!Strings.Has("cit.label." + group.Replace(" ", string.Empty))) missing.Add("cit.label." + group);
            foreach (string label in new[] { CitizenPanel.SpiritsLabel, CitizenPanel.KnowHowHeading, CitizenPanel.OtherSkills })
                if (!Strings.Has("cit.label." + label.Replace(" ", string.Empty))) missing.Add("cit.label." + label);
            foreach ((PawnMark mark, string _) in MarkLegend.Entries)
                if (!Strings.Has("legend." + mark)) missing.Add("legend." + mark);
            foreach (SimWorld.Pawns.Gender gender in Enum.GetValues(typeof(SimWorld.Pawns.Gender)))
                if (!Strings.Has("insp.gender." + gender)) missing.Add("insp.gender." + gender);
            Assert.Greater(asked, 20, "Found almost no table calls: the scan is looking in the wrong place.");
            Assert.IsEmpty(missing, string.Join("\n", missing));
        }

        [Test]
        public void EveryTableLineHasWordsAndItsSlotsAreWellFormed()
        {
            foreach (string key in Strings.Keys)
            {
                string text = Strings.Get(key);
                Assert.IsFalse(string.IsNullOrWhiteSpace(text), key);
                Assert.DoesNotThrow(() => string.Format(text, "a", "b", "c", "d", "e", "f"), key);
            }
        }

        [Test]
        public void CapitalisingAndOrdinalsGoThroughTheLanguagesRules()
        {
            Assert.AreEqual("Food", Strings.Capitalise("food"));
            Assert.AreEqual("Hauling to a site", Strings.Capitalise("hauling to a site"), "Only the first letter changes.");
            Assert.AreEqual("粮食", Strings.Capitalise("粮食"), "A script without case comes back as it was.");
            Assert.IsNull(Strings.Capitalise(null));
            Assert.AreEqual(string.Empty, Strings.Capitalise(string.Empty));
            Assert.AreEqual("first", BuildFinishedNotice.Ordinal(1));
            Assert.AreEqual("4th", BuildFinishedNotice.Ordinal(4));
            Assert.AreEqual("22nd", BuildFinishedNotice.Ordinal(22));
            Assert.AreEqual("12th", BuildFinishedNotice.Ordinal(12));
            try
            {
                // A language with one ordinal form writes the line four times; a code the runtime has no culture for
                // still capitalises.
                Strings.UseTable("xx", "notice.ordinalN.st = {0}.\nnotice.ordinalN.nd = {0}.\nnotice.ordinalN.rd = {0}.\nnotice.ordinalN.th = {0}.\n");
                Assert.AreEqual("21.", BuildFinishedNotice.Ordinal(21));
                Assert.AreEqual("4.", BuildFinishedNotice.Ordinal(4));
                Assert.AreEqual("Food", Strings.Capitalise("food"));
            }
            finally
            {
                Strings.UseTable("en", string.Empty);
                Assert.IsTrue(Strings.UseLanguage("en"));
            }
        }

        [Test]
        public void ATranslationShowsOverEnglishAndFallsBackWhereItIsSilent()
        {
            try
            {
                Strings.UseTable("xx", "# a test table\nrecap.next = Weiter\n\nnot a line\nrecap.day = Tag {0}\\nzwei\n");
                Assert.AreEqual("xx", Strings.Language);
                Assert.AreEqual("Weiter", Strings.Get("recap.next"));
                Assert.AreEqual("Tag 4\nzwei", Strings.Format("recap.day", 4));
                Assert.AreEqual("Back", Strings.Get("recap.back"), "A key the translation leaves out shows in English.");
                Assert.AreEqual("no.such.key", Strings.Get("no.such.key"));
            }
            finally
            {
                Strings.UseTable("en", string.Empty);
                Assert.IsTrue(Strings.UseLanguage("en"));
            }
            Assert.AreEqual("en", Strings.Language);
            Assert.AreEqual("Next", Strings.Get("recap.next"));
        }

        [Test]
        public void TheEnglishFileReadsBackAsTheTableSoATranslatorCanStartFromIt()
        {
            System.Collections.Generic.Dictionary<string, string> read = Strings.Parse(Strings.EnglishFile());
            Assert.AreEqual(Strings.Keys.Count(), read.Count);
            foreach (string key in Strings.Keys) Assert.AreEqual(Strings.Get(key), read[key], key);
        }

        [Test]
        public void TheLanguageIsTheCommandLinesThenTheSavedOneThenEnglish()
        {
            Assert.AreEqual("de", Strings.ChosenLanguage(new[] { "game.exe", "-lang", "de" }, "fr"));
            Assert.AreEqual("fr", Strings.ChosenLanguage(new[] { "game.exe" }, "fr"));
            Assert.AreEqual("en", Strings.ChosenLanguage(new[] { "game.exe", "-lang" }, null));
            Assert.AreEqual("en", Strings.ChosenLanguage(null, " "));
        }

        [Test]
        public void TheRecapPagesAreTheStoryThenEachAgeThenThePeople()
        {
            Assert.AreEqual(5, RecapPages.Count(3, 2));
            Assert.AreEqual(4, RecapPages.Count(3, 0));
            Assert.AreEqual(RecapPageKind.Overview, RecapPages.Kind(0, 3, 2));
            Assert.AreEqual(RecapPageKind.Chapter, RecapPages.Kind(1, 3, 2));
            Assert.AreEqual(0, RecapPages.Chapter(1));
            Assert.AreEqual(RecapPageKind.Chapter, RecapPages.Kind(3, 3, 2));
            Assert.AreEqual(2, RecapPages.Chapter(3));
            Assert.AreEqual(RecapPageKind.People, RecapPages.Kind(4, 3, 2));
            Assert.AreEqual(0, RecapPages.Step(0, -1, 5), "Back on the first page stays there.");
            Assert.AreEqual(4, RecapPages.Step(4, 1, 5), "Next on the last page stays there.");
            Assert.AreEqual(2, RecapPages.Step(1, 1, 5));
            Assert.AreEqual(0, RecapPages.Step(0, 1, 1), "A recap with one page cannot step.");
        }

        [Test]
        public void TheEndingNoticeComesBackOnlyWhenTheOfferChanges()
        {
            var watch = new EndingOfferWatch();
            Assert.IsFalse(watch.Shows(false, RecapEnding.None));
            Assert.IsTrue(watch.Shows(true, RecapEnding.LastAge));
            watch.Hide(RecapEnding.LastAge);
            Assert.IsFalse(watch.Shows(true, RecapEnding.LastAge), "Later keeps it away.");
            Assert.IsTrue(watch.Shows(true, RecapEnding.GreatWork), "Another ending is news.");
            watch.Hide(RecapEnding.GreatWork);
            Assert.IsFalse(watch.Shows(false, RecapEnding.None));
            Assert.IsTrue(watch.Shows(true, RecapEnding.GreatWork), "An offer that went and came back shows again.");
        }

        [Test]
        public void TheGreatWorkIsCelebratedOnceWhenSeenRaisedInThisGame()
        {
            var watch = new GreatWorkWatch();
            Assert.IsFalse(watch.Read(true, 0, false), "Not begun.");
            Assert.IsFalse(watch.Read(true, 300, false), "Begun.");
            Assert.IsFalse(watch.Read(true, 300, false));
            Assert.IsTrue(watch.Read(true, 300, true), "Raised while watched.");
            Assert.IsFalse(watch.Read(true, 300, true), "Once.");

            var loaded = new GreatWorkWatch();
            Assert.IsFalse(loaded.Read(true, 120, true), "A save where it already stands is no news.");
            Assert.IsFalse(loaded.Read(true, 120, true));
            Assert.IsFalse(loaded.Read(false, 0, false));
            Assert.IsFalse(loaded.Read(true, 500, true), "Another game where it stands is no news either.");
        }

        [Test]
        public void ThePercentNeverReadsDoneBeforeItIs()
        {
            Assert.AreEqual(0, AffairsUi.Percent(0f));
            Assert.AreEqual(99, AffairsUi.Percent(0.996f));
            Assert.AreEqual(100, AffairsUi.Percent(1f));
            Assert.AreEqual(0, AffairsUi.Percent(-0.5f));
        }
    }
}
