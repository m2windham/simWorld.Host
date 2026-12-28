using System;
using System.Collections.Generic;
using NUnit.Framework;
using SimWorldHost.Audio;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// The situational music's pure parts: which track a situation asks for, the holding and bands that keep it from
    /// flapping, the day's two voices, the crossfade, and the facts read off the god view (danger, hard times, a
    /// celebration). No Unity here, so these run outside the Editor too; the clips themselves are checked in
    /// <see cref="MusicClipTests"/>.
    /// </summary>
    public sealed class MusicTests
    {
        private static MusicSituation Day() => new MusicSituation { Loaded = true, Night = 0f, OutdoorCelsius = 15f };

        /// <summary>Steps the choice every half second from <paramref name="from"/> to <paramref name="to"/>
        /// (inclusive) with the same situation, like the director does, and returns the last answer.</summary>
        private static MusicTrack Run(MusicChoice choice, MusicSituation s, float from, float to)
        {
            MusicTrack track = choice.Current;
            for (float t = from; t <= to + 1e-4f; t += 0.5f)
            {
                track = choice.Step(s, t, out _);
                s.Celebrate = false;
            }
            return track;
        }

        private static MusicChoice LoadedAtNoon(float at = 0f)
        {
            var choice = new MusicChoice();
            Assert.AreEqual(MusicTrack.Title, choice.Current, "Before any game: the title.");
            Run(choice, Day(), at, at);
            return choice;
        }

        // ------------------------------------------------------------ the order of moods

        [Test]
        public void NoGameIsTheTitleAndALoadLeavesItAtOnce()
        {
            var choice = new MusicChoice();
            Assert.AreEqual(MusicTrack.Title, Run(choice, new MusicSituation { OutdoorCelsius = float.NaN }, 0f, 10f));
            Assert.IsTrue(MusicChoice.IsDay(choice.Step(Day(), 10.5f, out bool changed)), "A day game: a day voice.");
            Assert.IsTrue(changed);
            Assert.AreEqual(MusicTrack.Title, choice.Step(new MusicSituation(), 11f, out _), "Back to the menu: at once.");
        }

        [Test]
        public void TheTownLostOutranksDangerAndTheDay()
        {
            MusicChoice choice = LoadedAtNoon();
            MusicSituation lost = Day();
            lost.TownLost = true;
            lost.Danger = true;
            Assert.AreEqual(MusicTrack.HardTimes, Run(choice, lost, 0.5f, 10f));
        }

        [Test]
        public void HardTimesFromFrostAColdSnapOrHunger()
        {
            MusicSituation frost = Day();
            frost.OutdoorCelsius = -3f;
            Assert.AreEqual(MusicTrack.HardTimes, Run(LoadedAtNoon(), frost, 0.5f, 60f));

            MusicSituation hungry = Day();
            hungry.Hardship = true;
            Assert.AreEqual(MusicTrack.HardTimes, Run(LoadedAtNoon(), hungry, 0.5f, 60f));

            MusicSituation unknown = Day();
            unknown.OutdoorCelsius = float.NaN;
            Assert.IsTrue(MusicChoice.IsDay(Run(LoadedAtNoon(), unknown, 0.5f, 60f)), "No map, no thermometer: no frost.");
        }

        [Test]
        public void FrostHasABandSoAThermometerAtZeroDoesNotToggleIt()
        {
            MusicChoice choice = LoadedAtNoon();
            MusicSituation s = Day();
            s.OutdoorCelsius = MusicChoice.FrostOnCelsius - 1f;
            Assert.AreEqual(MusicTrack.HardTimes, Run(choice, s, 0.5f, 60f));
            s.OutdoorCelsius = (MusicChoice.FrostOnCelsius + MusicChoice.FrostOffCelsius) / 2f;
            Assert.AreEqual(MusicTrack.HardTimes, Run(choice, s, 60.5f, 200f), "Inside the band: still winter.");
            s.OutdoorCelsius = MusicChoice.FrostOffCelsius + 1f;
            Assert.IsTrue(MusicChoice.IsDay(Run(choice, s, 200.5f, 260f)), "Above the band: the thaw.");
        }

        [Test]
        public void NightHasABandAcrossDusk()
        {
            MusicChoice choice = LoadedAtNoon();
            MusicSituation s = Day();
            s.Night = 0.5f;
            Assert.IsTrue(MusicChoice.IsDay(Run(choice, s, 0.5f, 60f)), "Half dark: still day.");
            s.Night = 0.9f;
            Assert.AreEqual(MusicTrack.Night, Run(choice, s, 60.5f, 120f));
            s.Night = 0.5f;
            Assert.AreEqual(MusicTrack.Night, Run(choice, s, 120.5f, 200f), "Half light at dawn: still night.");
            s.Night = 0.1f;
            Assert.IsTrue(MusicChoice.IsDay(Run(choice, s, 200.5f, 260f)));
        }

        // ------------------------------------------------------------ holding

        [Test]
        public void ACalmChangeWaitsForTheTrackToHaveItsTime()
        {
            MusicChoice choice = LoadedAtNoon();
            MusicSituation night = Day();
            night.Night = 1f;
            Assert.IsTrue(MusicChoice.IsDay(Run(choice, night, 0.5f, MusicChoice.MinHoldSeconds - 1f)), "Too soon.");
            Assert.AreEqual(MusicTrack.Night, Run(choice, night, MusicChoice.MinHoldSeconds - 0.5f, MusicChoice.MinHoldSeconds + 1f));
            Assert.Greater(MusicChoice.MinHoldSeconds, 20f, "Long enough not to flap.");
            Assert.Less(MusicChoice.MinHoldSeconds, 120f, "Short enough to follow the game.");
        }

        [Test]
        public void DangerCutsInQuicklyButNotOnTheSameBreath()
        {
            MusicChoice choice = LoadedAtNoon();
            MusicSituation raid = Day();
            raid.Danger = true;
            Assert.IsTrue(MusicChoice.IsDay(choice.Step(raid, 1f, out _)), "Inside the urgent gap of a fresh track.");
            Assert.AreEqual(MusicTrack.Tension, Run(choice, raid, 1.5f, MusicChoice.UrgentGapSeconds + 0.5f));
            Assert.LessOrEqual(MusicChoice.UrgentGapSeconds, 10f);
        }

        [Test]
        public void TensionHoldsThroughAFlickerAndUntilTheDangerHasGoneAWhile()
        {
            MusicChoice choice = LoadedAtNoon();
            MusicSituation raid = Day();
            raid.Danger = true;
            Run(choice, raid, 0.5f, 10f);
            Assert.AreEqual(MusicTrack.Tension, choice.Current);
            float started = choice.StartedAt;

            MusicSituation calm = Day();
            Assert.AreEqual(MusicTrack.Tension, Run(choice, calm, 10.5f, 12f), "One quiet look: still the drums.");
            Assert.AreEqual(MusicTrack.Tension, Run(choice, raid, 12.5f, 13f));
            float lastDanger = 13f;
            float released = Math.Max(lastDanger + MusicChoice.DangerReleaseSeconds, started + MusicChoice.MinHoldSeconds);
            Assert.AreEqual(MusicTrack.Tension, Run(choice, calm, 13.5f, released - 1f), "Not yet released.");
            Assert.IsTrue(MusicChoice.IsDay(Run(choice, calm, released - 0.5f, released + 1f)), "Released: back to the day.");
        }

        [Test]
        public void ACelebrationPlaysForItsSpanThenTheDayReturns()
        {
            MusicChoice choice = LoadedAtNoon();
            Run(choice, Day(), 0.5f, 30f);
            MusicSituation cheer = Day();
            cheer.Celebrate = true;
            Assert.AreEqual(MusicTrack.Celebration, Run(choice, cheer, 30.5f, 31f), "An age reached: at once.");
            Assert.AreEqual(MusicTrack.Celebration, Run(choice, Day(), 31.5f, 30.5f + MusicChoice.CelebrationSeconds - 1f));
            Assert.IsTrue(MusicChoice.IsDay(Run(choice, Day(), 30.5f + MusicChoice.CelebrationSeconds, 30.5f + MusicChoice.CelebrationSeconds + 2f)));
        }

        [Test]
        public void DangerOutranksACelebration()
        {
            MusicChoice choice = LoadedAtNoon();
            MusicSituation cheer = Day();
            cheer.Celebrate = true;
            Run(choice, cheer, 10f, 20f);
            Assert.AreEqual(MusicTrack.Celebration, choice.Current);
            MusicSituation raid = Day();
            raid.Danger = true;
            Assert.AreEqual(MusicTrack.Tension, Run(choice, raid, 20.5f, 30f));
        }

        [Test]
        public void TheDaysTwoVoicesTakeTurns()
        {
            MusicChoice choice = LoadedAtNoon();
            MusicTrack first = choice.Current;
            Assert.IsTrue(MusicChoice.IsDay(first));
            Assert.AreEqual(first, Run(choice, Day(), 0.5f, MusicChoice.DayVoiceSeconds - 1f));
            MusicTrack second = Run(choice, Day(), MusicChoice.DayVoiceSeconds - 0.5f, MusicChoice.DayVoiceSeconds + 1f);
            Assert.IsTrue(MusicChoice.IsDay(second));
            Assert.AreNotEqual(first, second, "After its time the other voice takes over.");

            MusicSituation night = Day();
            night.Night = 1f;
            float t = MusicChoice.DayVoiceSeconds + 1.5f;
            Run(choice, night, t, t + MusicChoice.MinHoldSeconds + 1f);
            Assert.AreEqual(MusicTrack.Night, choice.Current);
            t += MusicChoice.MinHoldSeconds + 1.5f;
            MusicTrack morning = Run(choice, Day(), t, t + MusicChoice.MinHoldSeconds + 1f);
            Assert.AreEqual(first, morning, "The next morning opens with the voice the last day did not end on.");
        }

        [Test]
        public void AStepThatChangesNothingSaysSo()
        {
            MusicChoice choice = LoadedAtNoon();
            choice.Step(Day(), 1f, out bool changed);
            Assert.IsFalse(changed);
        }

        // ------------------------------------------------------------ the crossfade

        [TestCase(0f)]
        [TestCase(0.25f)]
        [TestCase(0.5f)]
        [TestCase(0.9f)]
        [TestCase(1f)]
        public void TheCrossfadeKeepsThePowerConstant(float t)
        {
            MusicChoice.CrossfadeLevels(t, out float outgoing, out float incoming);
            Assert.AreEqual(1f, outgoing * outgoing + incoming * incoming, 1e-4f);
        }

        [Test]
        public void TheCrossfadeStartsOnTheOldTrackAndEndsOnTheNew()
        {
            MusicChoice.CrossfadeLevels(-1f, out float o0, out float i0);
            MusicChoice.CrossfadeLevels(2f, out float o1, out float i1);
            Assert.AreEqual(1f, o0, 1e-5f);
            Assert.AreEqual(0f, i0, 1e-5f);
            Assert.AreEqual(0f, o1, 1e-5f);
            Assert.AreEqual(1f, i1, 1e-5f);
        }

        [Test]
        public void DangerFadesInFasterThanACalmChangeAndNoFadeOutlastsTheUrgentGap()
        {
            Assert.Less(MusicChoice.FadeSeconds(MusicTrack.DayA, MusicTrack.Tension),
                MusicChoice.FadeSeconds(MusicTrack.DayA, MusicTrack.Night));
            foreach (MusicTrack from in Enum.GetValues(typeof(MusicTrack)))
            {
                foreach (MusicTrack to in Enum.GetValues(typeof(MusicTrack)))
                {
                    float fade = MusicChoice.FadeSeconds(from, to);
                    Assert.Greater(fade, 0.5f, $"{from} to {to}: no abrupt cut.");
                    Assert.LessOrEqual(fade, MusicChoice.UrgentGapSeconds, $"{from} to {to}: done before the next change may come.");
                }
            }
        }

        // ------------------------------------------------------------ the table

        [Test]
        public void EveryTrackHasItsOwnClipAndALevel()
        {
            Array tracks = Enum.GetValues(typeof(MusicTrack));
            Assert.AreEqual(tracks.Length, MusicTracks.Count);
            var clips = new HashSet<string>();
            foreach (MusicTrack track in tracks)
            {
                MusicTrackSpec spec = MusicTracks.For(track);
                Assert.IsTrue(clips.Add(spec.Clip), $"{track} shares '{spec.Clip}'.");
                Assert.Greater(spec.Gain, 0f, track.ToString());
                Assert.LessOrEqual(spec.Gain, 1f, track.ToString());
            }
            Assert.AreEqual(CueTable.For(LoopBed.Music).Clip, MusicTracks.For(MusicTrack.Title).Clip,
                "The old music bed's pad is the title.");
        }

        // ------------------------------------------------------------ the facts off the god view

        private static MusicFacts Facts(int tick, string era = "Era_Tribal") =>
            new MusicFacts { Loaded = true, TicksGame = tick, EraDefName = era };

        [Test]
        public void DangerIsAWarPartyAFireOrARecentThreat()
        {
            Assert.IsFalse(Facts(100000).Danger());
            MusicFacts party = Facts(100000);
            party.Alerts.Add(MusicFacts.WarPartyAlert);
            Assert.IsTrue(party.Danger());
            MusicFacts fire = Facts(100000);
            fire.Alerts.Add(MusicFacts.FireAlert);
            Assert.IsTrue(fire.Danger());
            Assert.IsTrue(Facts(100000).Threat(100000 - 1000).Danger(), "A raid just in.");
            Assert.IsFalse(Facts(100000).Threat(100000 - MusicFacts.ThreatWindowTicks - 1).Danger(), "Long over.");
            Assert.IsFalse(Facts(100000).Threat(100500).Danger(), "A tick from the future (a load) is not danger.");
        }

        [Test]
        public void TheThreatWindowIsHoursNotMinutesOrDays()
        {
            const int hour = 2500;
            Assert.GreaterOrEqual(MusicFacts.ThreatWindowTicks, 3 * hour);
            Assert.LessOrEqual(MusicFacts.ThreatWindowTicks, 24 * hour);
        }

        [Test]
        public void NoDangerOnceTheTownIsLost()
        {
            MusicFacts lost = Facts(100000).Threat(99000);
            lost.Alerts.Add(MusicFacts.WarPartyAlert);
            lost.TownLost = true;
            Assert.IsFalse(lost.Danger());
        }

        [Test]
        public void HardshipIsStarvingAColdSnapOrADroughtButNotLowFood()
        {
            MusicFacts low = Facts(1);
            low.Alerts.Add("Alert_LowFood");
            Assert.IsFalse(low.Hardship(), "Low food is a warning, not hard times.");
            MusicFacts starving = Facts(1);
            starving.Alerts.Add(MusicFacts.StarvingAlert);
            Assert.IsTrue(starving.Hardship());
            MusicFacts snap = Facts(1);
            snap.Conditions.Add(MusicFacts.ColdSnapCondition);
            Assert.IsTrue(snap.Hardship());
            MusicFacts drought = Facts(1);
            drought.Conditions.Add(MusicFacts.DroughtCondition);
            Assert.IsTrue(drought.Hardship());
            Assert.IsFalse(new MusicFacts { Alerts = { MusicFacts.StarvingAlert } }.Hardship(), "No game, no hardship.");
        }

        [Test]
        public void ANewAgeOrTheGreatWorkRaisedIsACelebration()
        {
            Assert.IsTrue(MusicFacts.Celebrates(Facts(1000, "Era_Tribal"), Facts(1500, "Era_Bronze")));
            Assert.IsFalse(MusicFacts.Celebrates(Facts(1000), Facts(1500)), "Same age.");
            MusicFacts raised = Facts(1500);
            raised.GreatWorkFinished = true;
            Assert.IsTrue(MusicFacts.Celebrates(Facts(1000), raised));
            MusicFacts stillRaised = Facts(2000);
            stillRaised.GreatWorkFinished = true;
            Assert.IsFalse(MusicFacts.Celebrates(raised, stillRaised), "Once, not every look after.");
        }

        [Test]
        public void NoCelebrationOnTheFirstLookAfterALoadOrBackwards()
        {
            Assert.IsFalse(MusicFacts.Celebrates(new MusicFacts(), Facts(1500, "Era_Bronze")), "First look.");
            Assert.IsFalse(MusicFacts.Celebrates(Facts(1000), Facts(1000 + GameSounds.MaxTickStep + 1, "Era_Bronze")), "A load.");
            Assert.IsFalse(MusicFacts.Celebrates(Facts(5000), Facts(4000, "Era_Bronze")), "Time ran backwards.");
            Assert.IsFalse(MusicFacts.Celebrates(Facts(1000, null), Facts(1500, "Era_Bronze")), "No age before.");
        }

        [Test]
        public void ThreatsAreTheRaidHornsIncidentsAndTheThreatLetters()
        {
            Assert.IsTrue(MusicFacts.IsThreatIncident("RaidEnemy"));
            Assert.IsTrue(MusicFacts.IsThreatIncident("ManhunterPack"));
            Assert.IsFalse(MusicFacts.IsThreatIncident("TraderCaravanArrival"));
            Assert.IsTrue(MusicFacts.IsThreatLetter("ThreatBig"));
            Assert.IsTrue(MusicFacts.IsThreatLetter("ThreatSmall"));
            Assert.IsFalse(MusicFacts.IsThreatLetter("NegativeEvent"));
            var newest = new MusicFacts().Threat(300).Threat(100);
            Assert.AreEqual(300, newest.LastThreatTick);
        }
    }

    /// <summary>The music's clips, which need the Editor's asset database: every track loads, and each loop is long
    /// enough to be music rather than a cue.</summary>
    public sealed class MusicClipTests
    {
        [Test]
        public void EveryTrackHasAClipThatLoads()
        {
            foreach (MusicTrack track in Enum.GetValues(typeof(MusicTrack)))
            {
                string clip = MusicTracks.For(track).Clip;
                UnityEngine.AudioClip loaded = UnityEngine.Resources.Load<UnityEngine.AudioClip>(CueTable.ResourcePath(clip));
                Assert.IsNotNull(loaded, $"{track}: no clip '{clip}'.");
                Assert.Greater(loaded.length, 40f, $"{track} is a loop of music.");
            }
        }
    }
}
