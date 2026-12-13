using System.Collections.Generic;
using NUnit.Framework;
using SimWorld.God.View;
using SimWorldHost.UI;
using UnityEngine;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// The UI shell's two promises, checked against a real snapshot rather than a fake: the core's
    /// <see cref="EdictOption"/> has an internal constructor, so the only honest source of options is
    /// <see cref="GodViewSnapshot.Capture()"/> — the same source <see cref="GodViewSeamTests"/> uses. With no
    /// world, no era has been reached, so every era-gated edict in content comes back refused with its
    /// reason, which is exactly the case under test.
    ///
    /// <para/>The panels are built on bare GameObjects in EditMode. <c>Awake</c> does not run there for a
    /// plain <c>AddComponent</c>, which is why the panels take their data through <c>Render</c> rather than
    /// capturing on their own. Assertions go through the panels' <c>Shown*</c> read-back, which reads the
    /// drawn <c>Text</c> and <c>Button</c> components; this assembly does not reference UnityEngine.UI.
    /// </summary>
    public sealed class UiShellTests
    {
        private readonly List<GameObject> _created = new List<GameObject>();
        private readonly List<string> _issued = new List<string>();

        [SetUp]
        public void SetUp() => CoreContentBootstrap.EnsureLoaded();

        [TearDown]
        public void TearDown()
        {
            // Leave the god's edicts as this test found them, for whichever test runs next.
            foreach (string defName in _issued) GodCommands.RescindEdict(defName);
            _issued.Clear();

            foreach (GameObject go in _created) Object.DestroyImmediate(go);
            _created.Clear();
        }

        [TestCase(EdictAvailability.Available, EdictControl.Issue)]
        [TestCase(EdictAvailability.Active, EdictControl.Rescind)]
        [TestCase(EdictAvailability.RequiresLaterEra, EdictControl.None)]
        [TestCase(EdictAvailability.Obsolete, EdictControl.None)]
        [TestCase(EdictAvailability.NoSlotFree, EdictControl.None)]
        [TestCase(EdictAvailability.NeedsSeatedOffice, EdictControl.None)]
        [TestCase(EdictAvailability.Suspended, EdictControl.Rescind)]
        [TestCase(EdictAvailability.Cooldown, EdictControl.None)]
        public void OnlyAcceptableOptionsGetAControl(EdictAvailability availability, EdictControl expected)
        {
            Assert.AreEqual(expected, StyledEdictPanel.ControlFor(availability));
        }

        [Test]
        public void EveryAvailabilityHasADecidedControl()
        {
            // A new EdictAvailability added in the core must land in one of the cases above on purpose.
            // This fails if the enum grows, so the mapping is reviewed rather than defaulted.
            Assert.AreEqual(8, System.Enum.GetValues(typeof(EdictAvailability)).Length,
                "EdictAvailability changed in the core: review StyledEdictPanel.ControlFor and the cases above.");
        }

        [Test]
        public void RefusedOptionsShowTheReasonVerbatimAndOfferNoControl()
        {
            IReadOnlyList<EdictOption> edicts = GodViewSnapshot.Capture().Edicts;
            StyledEdictPanel panel = NewEdictPanel();
            panel.Render(edicts);
            panel.SetOpen(true);   // a drawer: its controls are on screen once it is open

            int refused = 0;
            foreach (EdictOption option in edicts)
            {
                if (StyledEdictPanel.ReasonIsTheButton(option.Availability))
                {
                    Assert.IsNull(panel.ShownReason(option.DefName), $"'{option.DefName}': the live Issue button says it.");
                    Assert.AreEqual(option.Reason, panel.ShownActionTip(option.DefName), "The core's sentence, on the button's hover.");
                }
                else
                {
                    Assert.AreEqual(option.Reason, panel.ShownReason(option.DefName),
                        $"'{option.DefName}': the reason must be the core's sentence, character for character.");
                }

                string control = panel.ShownControl(option.DefName);
                switch (option.Availability)
                {
                    case EdictAvailability.Available:
                        Assert.AreEqual("Issue", control, $"'{option.DefName}' is Available.");
                        break;
                    case EdictAvailability.Active:
                        Assert.AreEqual("Rescind", control, $"'{option.DefName}' is in force.");
                        break;
                    case EdictAvailability.Suspended:
                        Assert.AreEqual("Rescind", control, $"'{option.DefName}' is issued but suspended.");
                        break;
                    default:
                        refused++;
                        Assert.IsNull(control,
                            $"'{option.DefName}' is {option.Availability}; the simulation would refuse it, so no control may be offered.");
                        Assert.IsFalse(panel.Click(option.DefName), "A refused row must have nothing to click.");
                        break;
                }
            }

            Assert.Greater(refused, 0,
                "No refused edict in the snapshot, so this test proved nothing. With no world no era is reached; "
                + "content should hold era-gated edicts.");
        }

        [Test]
        public void IssuingFromTheRowGoesThroughTheSeamAndShowsTheResult()
        {
            StyledEdictPanel panel = NewEdictPanel();
            panel.Render(GodViewSnapshot.Capture().Edicts);
            panel.SetOpen(true);   // a drawer: its controls are on screen once it is open

            EdictOption option = FindAvailable(GodViewSnapshot.Capture());
            Assert.IsNull(panel.ShownFeedback, "Nothing has been issued yet, so no result should be shown.");

            _issued.Add(option.DefName);
            Assert.IsTrue(panel.Click(option.DefName));

            EdictOption after = Find(GodViewSnapshot.Capture(), option.DefName);
            Assert.AreEqual(EdictAvailability.Active, after.Availability, "The click should have issued the edict.");
            Assert.IsNotEmpty(panel.ShownFeedback, "The command's result should be on screen.");

            // The row re-read the snapshot at once: it now offers Rescind and carries the core's new reason.
            Assert.AreEqual(after.Reason, panel.ShownReason(option.DefName));
            Assert.AreEqual("Rescind", panel.ShownControl(option.DefName));
        }

        [Test]
        public void StatusBarShowsTheDateAsTheCoreWroteIt()
        {
            GodViewSnapshot snapshot = GodViewSnapshot.Capture();

            var go = new GameObject("StatusBarTest", typeof(RectTransform));
            _created.Add(go);
            SettlementStatusBar bar = go.AddComponent<SettlementStatusBar>();
            bar.Render(snapshot);

            Assert.AreEqual(snapshot.DateShortLabel, bar.ShownDate, "The short date with its hour, as the core wrote it.");
            StringAssert.StartsWith(snapshot.DateTimeLabel, bar.ShownDateTip, "The long date, year and all, is the tooltip.");
            Assert.AreEqual(0, snapshot.Civilization.SettlementCount, "Precondition: no world in EditMode.");
            Assert.AreEqual("No settlement founded", bar.ShownPlace);
        }

        [Test]
        public void TheTopCardsStandAtTheCornersAndNothingResizesTheBar()
        {
            var go = new GameObject("StatusBarTest", typeof(RectTransform));
            _created.Add(go);
            go.AddComponent<SettlementStatusBar>().Build();

            // The badge and the figures hold the top left, the clock the top right, at any width; a size fitter on
            // the bar would size it to its text and drag the clock off its corner.
            var badge = (RectTransform)go.transform.Find("Badge");
            var clock = (RectTransform)go.transform.Find("Clock");
            Assert.IsNotNull(badge, "The bar should build its badge card.");
            Assert.IsNotNull(clock, "The bar should build its clock card.");
            Assert.AreEqual(new Vector2(0f, 1f), badge.anchorMin);
            Assert.AreEqual(new Vector2(1f, 1f), clock.anchorMin);
            Assert.IsTrue(go.GetComponent("ContentSizeFitter") == null, "Nothing may resize the bar to its content.");
        }

        private StyledEdictPanel NewEdictPanel()
        {
            var go = new GameObject("EdictPanelTest", typeof(RectTransform));
            _created.Add(go);
            return go.AddComponent<StyledEdictPanel>();
        }

        private static EdictOption FindAvailable(GodViewSnapshot snapshot)
        {
            foreach (EdictOption option in snapshot.Edicts)
            {
                if (option.Availability == EdictAvailability.Available) return option;
            }

            Assert.Fail("No edict is Available right now — nothing to issue in this test.");
            return null;
        }

        private static EdictOption Find(GodViewSnapshot snapshot, string defName)
        {
            foreach (EdictOption option in snapshot.Edicts)
            {
                if (option.DefName == defName) return option;
            }

            Assert.Fail($"'{defName}' is not in the snapshot's edict list.");
            return null;
        }

        /// <summary>The clock's weather line, from GodViewSnapshot.AmbienceAt: season, weather (none without a map),
        /// the outdoor air rounded.</summary>
        [TestCase("Winter", "Rain", -3.6f, "Winter  ·  Rain  ·  -4 °C")]
        [TestCase("Summer", null, 21.2f, "Summer  ·  21 °C")]
        [TestCase(null, "Clear", 0f, "Clear  ·  0 °C")]
        public void TheWeatherLineSaysSeasonWeatherAndAir(string season, string weather, float celsius, string expected)
        {
            Assert.AreEqual(expected, SettlementStatusBar.WeatherText(season, weather, celsius));
        }

        /// <summary>The theme by the core's era order (EraOutlook.CurrentEraOrder): Stone before Bronze, Dusk from
        /// Bronze to Medieval, Slate from Industrial; Dusk with no era loaded.</summary>
        [TestCase(-1, "Dusk")]
        [TestCase(0, "Stone")]
        [TestCase(1, "Stone")]
        [TestCase(2, "Dusk")]
        [TestCase(4, "Dusk")]
        [TestCase(5, "Slate")]
        [TestCase(7, "Slate")]
        public void TheThemeFollowsTheEraOrder(int order, string theme)
        {
            Assert.AreEqual(theme, UiTheme.ForEra(order).Name);
        }

        /// <summary>WCAG AA (4.5:1) for every text pairing a theme draws: its inks on its card composited over a light
        /// sandstone map (the worst ground a translucent card stands on), dark ink on its accent buttons, and the
        /// parchment page's inks on the page.</summary>
        [TestCase("Stone")]
        [TestCase("Dusk")]
        [TestCase("Slate")]
        public void EveryThemesTextClearsAAOnItsOwnGround(string name)
        {
            UiTheme theme = name == "Stone" ? UiTheme.Stone : name == "Slate" ? UiTheme.Slate : UiTheme.Dusk;
            Color map = new Color32(0xD8, 0xC8, 0xA8, 0xFF);
            Color card = Color.Lerp(map, theme.Frame, theme.Panel.a);
            foreach ((string what, Color ink) in new[] { ("ink", theme.Ink), ("muted", theme.Muted), ("bad", theme.Bad), ("good", theme.Good), ("accent ink", theme.AccentInk) })
                Assert.GreaterOrEqual(Contrast(ink, card), 4.5f, $"{name}: {what} on the card.");
            Assert.GreaterOrEqual(Contrast(theme.PageInk, theme.Accent), 4.5f, $"{name}: dark ink on the accent.");
            foreach ((string what, Color ink) in new[] { ("ink", theme.PageInk), ("muted", theme.PageMuted), ("bad", theme.PageBad), ("good", theme.PageGood) })
                Assert.GreaterOrEqual(Contrast(ink, theme.Page), 4.5f, $"{name}: {what} on the page.");
        }

        private static float Contrast(Color a, Color b)
        {
            float la = Luminance(a), lb = Luminance(b);
            return (Mathf.Max(la, lb) + 0.05f) / (Mathf.Min(la, lb) + 0.05f);
        }

        private static float Luminance(Color c)
        {
            static float Lin(float v) => v <= 0.04045f ? v / 12.92f : Mathf.Pow((v + 0.055f) / 1.055f, 2.4f);
            return 0.2126f * Lin(c.r) + 0.7152f * Lin(c.g) + 0.0722f * Lin(c.b);
        }
    }
}
