using System;
using System.Collections.Generic;
using NUnit.Framework;
using SimWorld.God.View;
using SimWorldHost.Audio;
using UnityEngine;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// The audio foundation (<see cref="AudioDirector"/> and its pure parts): every cue and bed has a row and a clip
    /// that loads, the rate and burst limits hold, game events are detected from two consecutive snapshot states
    /// once each, the clock cues, the ambience choice, and the volume settings' round trip through PlayerPrefs.
    /// </summary>
    public sealed class AudioTests
    {
        // ------------------------------------------------------------ the table

        [Test]
        public void EveryCueHasARowAndAClipThatLoads()
        {
            Array cues = Enum.GetValues(typeof(SoundCue));
            Assert.AreEqual(cues.Length, CueTable.CueCount, "One row per cue, in enum order.");
            var names = new HashSet<string>();
            foreach (SoundCue cue in cues)
            {
                CueSpec spec = CueTable.For(cue);
                Assert.IsFalse(string.IsNullOrEmpty(spec.Clip), $"{cue} names no clip.");
                Assert.IsTrue(names.Add(spec.Clip), $"{cue} shares its clip '{spec.Clip}' with another cue.");
                Assert.IsNotNull(Resources.Load<AudioClip>(CueTable.ResourcePath(spec.Clip)), $"{cue}: no clip '{spec.Clip}'.");
                Assert.Greater(spec.Gain, 0f, cue.ToString());
            }
        }

        [Test]
        public void EveryBedHasALoopingClipThatLoads()
        {
            Array beds = Enum.GetValues(typeof(LoopBed));
            Assert.AreEqual(beds.Length, CueTable.LoopCount);
            foreach (LoopBed bed in beds)
            {
                CueSpec spec = CueTable.For(bed);
                AudioClip clip = Resources.Load<AudioClip>(CueTable.ResourcePath(spec.Clip));
                Assert.IsNotNull(clip, $"{bed}: no clip '{spec.Clip}'.");
                Assert.Greater(clip.length, 5f, $"{bed} is a bed, not a one-shot.");
                Assert.AreEqual(bed == LoopBed.Music ? AudioBus.Music : AudioBus.Ambience, spec.Bus, bed.ToString());
            }
        }

        [Test]
        public void EachUiCueIsTheUiSoundOfTheSameName()
        {
            foreach (UiCue cue in Enum.GetValues(typeof(UiCue)))
            {
                SoundCue sound = CueTable.Of(cue);
                Assert.AreEqual("Ui" + cue, sound.ToString());
                Assert.AreEqual(AudioBus.UI, CueTable.For(sound).Bus, cue.ToString());
            }
        }

        [Test]
        public void UiSoundIsSilentAndSafeWithNoDirector()
        {
            Assert.IsNull(AudioDirector.Instance);
            Assert.DoesNotThrow(() => UiSound.Play(UiCue.Click));
        }

        // ------------------------------------------------------------ the limiter

        [Test]
        public void ACueDoesNotRepeatInsideItsOwnInterval()
        {
            var limiter = new CueLimiter();
            float gap = CueTable.For(SoundCue.LetterInfo).MinInterval;
            Assert.IsTrue(limiter.Allow(SoundCue.LetterInfo, 10f));
            Assert.IsFalse(limiter.Allow(SoundCue.LetterInfo, 10f + gap * 0.5f), "Inside the interval: dropped.");
            Assert.IsTrue(limiter.Allow(SoundCue.LetterInfo, 10f + gap + 0.01f), "After it: plays.");
        }

        [Test]
        public void ABurstOfWorldSoundsIsCappedButUrgentOnesGetThrough()
        {
            var limiter = new CueLimiter();
            Assert.IsTrue(limiter.Allow(SoundCue.Birth, 1f));
            Assert.IsTrue(limiter.Allow(SoundCue.Trader, 1.1f));
            Assert.IsFalse(limiter.Allow(SoundCue.ResearchDone, 1.2f), "A third world sound inside the window.");
            Assert.IsTrue(limiter.Allow(SoundCue.Raid, 1.25f), "A raid is urgent and is never held back by a burst.");
            Assert.IsTrue(limiter.Allow(SoundCue.UiClick, 1.25f), "UI sounds are not world sounds.");
            Assert.IsTrue(limiter.Allow(SoundCue.ResearchDone, 1.1f + CueLimiter.BurstWindow + 0.7f), "Once the window passes.");
        }

        // ------------------------------------------------------------ event detection

        private static GameSoundState State(int tick, string era = "Era_Stone")
        {
            return new GameSoundState { Loaded = true, TicksGame = tick, EraDefName = era };
        }

        private static List<SoundCue> Detect(GameSoundState before, GameSoundState after)
        {
            var cues = new List<SoundCue>();
            GameSounds.Detect(before, after, cues);
            return cues;
        }

        [TestCase("ThreatBig", false, SoundCue.LetterThreat)]
        [TestCase("ThreatSmall", false, SoundCue.LetterThreat)]
        [TestCase("NeutralEvent", false, SoundCue.LetterInfo)]
        [TestCase("PositiveEvent", false, SoundCue.LetterInfo)]
        [TestCase("NegativeEvent", true, SoundCue.LetterChoice)]
        [TestCase("AcceptQuest", false, SoundCue.LetterChoice)]
        [TestCase("EraReached", false, SoundCue.EraReached)]
        [TestCase("ResearchFinished", false, SoundCue.ResearchDone)]
        [TestCase("Death", false, SoundCue.Death)]
        public void ANewLetterSoundsItsTierOnceAndOnlyOnce(string def, bool choice, SoundCue expected)
        {
            GameSoundState a = State(1000).AddLetter("L1", "NeutralEvent");
            GameSoundState b = State(1100).AddLetter("L1", "NeutralEvent").AddLetter("L2", def, choice);
            GameSoundState c = State(1200).AddLetter("L1", "NeutralEvent").AddLetter("L2", def, choice);

            CollectionAssert.AreEqual(new[] { expected }, Detect(a, b));
            CollectionAssert.IsEmpty(Detect(b, c), "The same letter on the next look is not news.");
        }

        [Test]
        public void TheFirstLookALoadAndTimeRunningBackwardsAreSilent()
        {
            GameSoundState loaded = State(5000).AddLetter("L1", "ThreatBig");
            CollectionAssert.IsEmpty(Detect(new GameSoundState(), loaded), "Nothing before: the first look.");
            CollectionAssert.IsEmpty(Detect(null, loaded));

            GameSoundState jumped = State(5000 + GameSounds.MaxTickStep + 1).AddLetter("L9", "ThreatBig");
            CollectionAssert.IsEmpty(Detect(State(5000), jumped), "A jump that size is a load.");

            GameSoundState earlier = State(4000).AddLetter("L9", "ThreatBig");
            CollectionAssert.IsEmpty(Detect(State(5000), earlier), "Time went backwards: a load.");
        }

        [Test]
        public void ARaidSoundsTheHornNotTheThreatBellAndOnlyOnce()
        {
            GameSoundState a = State(1000);
            GameSoundState b = State(1100).AddLetter("L1", "ThreatBig")
                .AddChronicle(1090, ChronicleKind.Incident, "RaidEnemy", "Raid: the Hill Clan attack.");
            GameSoundState c = State(1200).AddLetter("L1", "ThreatBig")
                .AddChronicle(1090, ChronicleKind.Incident, "RaidEnemy", "Raid: the Hill Clan attack.");

            CollectionAssert.AreEqual(new[] { SoundCue.Raid }, Detect(a, b));
            CollectionAssert.IsEmpty(Detect(b, c));
        }

        [TestCase(ChronicleKind.Incident, "ManhunterPack", "A pack", SoundCue.Raid)]
        [TestCase(ChronicleKind.Incident, "TraderCaravanArrival", "Traders", SoundCue.Trader)]
        [TestCase(ChronicleKind.Death, null, "Ada died.", SoundCue.Death)]
        [TestCase(ChronicleKind.Event, null, "Birth: Wren joins family 3.", SoundCue.Birth)]
        public void ANewChronicleLineSoundsItsEvent(ChronicleKind kind, string incident, string text, SoundCue expected)
        {
            GameSoundState a = State(1000).AddChronicle(900, ChronicleKind.Event, null, "Edict issued: Rationing");
            GameSoundState b = State(1100).AddChronicle(900, ChronicleKind.Event, null, "Edict issued: Rationing")
                .AddChronicle(1050, kind, incident, text);
            CollectionAssert.AreEqual(new[] { expected }, Detect(a, b));
        }

        [Test]
        public void LinesWithNoSoundOfTheirOwnAreQuiet()
        {
            GameSoundState a = State(1000);
            GameSoundState b = State(1100).AddChronicle(1050, ChronicleKind.Event, null, "Edict issued: Rationing")
                .AddChronicle(1060, ChronicleKind.Incident, "Drought", "Drought");
            CollectionAssert.IsEmpty(Detect(a, b));
        }

        [Test]
        public void ReachingAnEraSoundsTheFanfareOnceEvenWithItsLetter()
        {
            GameSoundState a = State(1000, "Era_Stone");
            GameSoundState b = State(1100, "Era_Bronze").AddLetter("L5", "EraReached");
            GameSoundState c = State(1200, "Era_Bronze").AddLetter("L5", "EraReached");
            CollectionAssert.AreEqual(new[] { SoundCue.EraReached }, Detect(a, b));
            CollectionAssert.IsEmpty(Detect(b, c));
            CollectionAssert.IsEmpty(Detect(State(1000, null), State(1100, "Era_Stone")), "An era first known is not one reached.");
        }

        [Test]
        public void AFireSoundsWhenItsAlertAppearsNotWhileItStays()
        {
            GameSoundState a = State(1000).AddAlert("Alert_LowFood");
            GameSoundState b = State(1100).AddAlert("Alert_LowFood").AddAlert(GameSounds.FireAlert);
            GameSoundState c = State(1200).AddAlert(GameSounds.FireAlert);
            CollectionAssert.AreEqual(new[] { SoundCue.Fire }, Detect(a, b));
            CollectionAssert.IsEmpty(Detect(b, c));
        }

        [Test]
        public void SeveralAtOnceComeMostImportantFirstAndTheNewsChimeStandsAside()
        {
            GameSoundState a = State(1000);
            GameSoundState b = State(1100)
                .AddLetter("L1", "PositiveEvent")
                .AddLetter("L2", "NegativeEvent", isChoice: true)
                .AddChronicle(1090, ChronicleKind.Event, null, "Birth: Wren joins family 3.")
                .AddAlert(GameSounds.FireAlert);
            CollectionAssert.AreEqual(new[] { SoundCue.Fire, SoundCue.LetterChoice, SoundCue.Birth }, Detect(a, b));
        }

        [Test]
        public void DetectClearsTheListItIsHanded()
        {
            var cues = new List<SoundCue> { SoundCue.UiClick };
            GameSounds.Detect(State(1000), State(1100), cues);
            CollectionAssert.IsEmpty(cues);
        }

        // ------------------------------------------------------------ the clock and the buildings

        [TestCase(false, 30f, true, 30f, SoundCue.TimePause)]
        [TestCase(true, 30f, false, 30f, SoundCue.TimeResume)]
        [TestCase(true, 30f, false, 120f, SoundCue.TimeResume)]
        [TestCase(false, 30f, false, 120f, SoundCue.TimeFaster)]
        [TestCase(false, 120f, false, 30f, SoundCue.TimeSlower)]
        public void TheClockSoundsItsChange(bool wasPaused, float was, bool paused, float now, SoundCue expected)
        {
            Assert.IsTrue(GameSounds.SpeedCue(wasPaused, was, paused, now, out SoundCue cue));
            Assert.AreEqual(expected, cue);
        }

        [Test]
        public void AnUnchangedClockOrASpeedSetWhilePausedIsQuiet()
        {
            Assert.IsFalse(GameSounds.SpeedCue(false, 30f, false, 30f, out _));
            Assert.IsFalse(GameSounds.SpeedCue(true, 30f, true, 120f, out _));
        }

        [Test]
        public void OnlyBuildingsNewlyFinishedCount()
        {
            var before = new HashSet<long> { 1, 2, 3 };
            Assert.AreEqual(0, GameSounds.NewlyBuilt(before, new HashSet<long> { 1, 2, 3 }));
            Assert.AreEqual(0, GameSounds.NewlyBuilt(before, new HashSet<long> { 1, 2 }), "A demolition is not a build.");
            Assert.AreEqual(2, GameSounds.NewlyBuilt(before, new HashSet<long> { 1, 2, 3, 7, 8 }));
        }

        // ------------------------------------------------------------ ambience

        [Test]
        public void AWarmNightHasCricketsAndAWarmDayHasBirds()
        {
            AmbienceLevels night = AmbienceMix.Compute(true, 23f, 18f, 10f, 0f, false);
            Assert.Greater(night.Night, 0.9f);
            Assert.AreEqual(0f, night.Day);
            Assert.AreEqual(0f, night.Cold);

            AmbienceLevels day = AmbienceMix.Compute(true, 13f, 18f, 10f, 0f, false);
            Assert.Greater(day.Day, 0.8f);
            Assert.AreEqual(0f, day.Night);
        }

        [Test]
        public void BelowFreezingTheWindTurnsColdAndTheInsectsStop()
        {
            AmbienceLevels winter = AmbienceMix.Compute(true, 23f, -8f, 10f, 0f, false);
            Assert.AreEqual(0f, winter.Night);
            Assert.Greater(winter.Cold, 0.7f);
        }

        [Test]
        public void WindRisesWithTheCameraAndAStorm()
        {
            float low = AmbienceMix.Compute(true, 13f, 15f, 8f, 0f, false).Wind;
            float high = AmbienceMix.Compute(true, 13f, 15f, 60f, 0f, false).Wind;
            float storm = AmbienceMix.Compute(true, 13f, 15f, 8f, 0f, true).Wind;
            Assert.Greater(high, low + 0.5f);
            Assert.Greater(storm, low);
        }

        [Test]
        public void WithNoGameOnlyTheMusicPlays()
        {
            AmbienceLevels none = AmbienceMix.Compute(false, 13f, 15f, 20f, 1f, true);
            Assert.AreEqual(0f, none.Day + none.Night + none.Wind + none.Cold + none.Rain);
            Assert.Greater(none.Music, 0f);
        }

        [TestCase(12f, 0f)]
        [TestCase(0f, 1f)]
        [TestCase(5.5f, 0.5f)]
        [TestCase(19.5f, 0.5f)]
        public void NightComesAndGoesAcrossDawnAndDusk(float hour, float expected)
        {
            Assert.AreEqual(expected, AmbienceMix.NightAmount(hour), 0.01f);
        }

        // ------------------------------------------------------------ volume settings

        [Test]
        public void VolumesRoundTripThroughPlayerPrefsClampedAndPerGroup()
        {
            var saved = new Dictionary<AudioBus, float?>();
            foreach (AudioBus bus in Enum.GetValues(typeof(AudioBus)))
            {
                string key = AudioVolumes.KeyFor(bus);
                saved[bus] = PlayerPrefs.HasKey(key) ? PlayerPrefs.GetFloat(key) : (float?)null;
            }
            try
            {
                AudioVolumes.Set(AudioBus.Master, 0.5f);
                AudioVolumes.Set(AudioBus.World, 0.25f);
                AudioVolumes.Set(AudioBus.UI, 3f);
                PlayerPrefs.DeleteKey(AudioVolumes.KeyFor(AudioBus.Music));
                AudioVolumes.ForgetCache();

                Assert.AreEqual(0.5f, AudioVolumes.Get(AudioBus.Master), 1e-6f, "Read back from PlayerPrefs, not the cache.");
                Assert.AreEqual(0.25f, PlayerPrefs.GetFloat(AudioVolumes.KeyFor(AudioBus.World)), 1e-6f);
                Assert.AreEqual(1f, AudioVolumes.Get(AudioBus.UI), "Clamped to 1.");
                Assert.AreEqual(AudioVolumes.DefaultFor(AudioBus.Music), AudioVolumes.Get(AudioBus.Music), "Unset: the default.");
                Assert.AreEqual(0.125f, AudioVolumes.Effective(AudioBus.World), 1e-6f, "A group is scaled by Master.");
                Assert.AreEqual(0.5f, AudioVolumes.Effective(AudioBus.Master), 1e-6f);
            }
            finally
            {
                foreach (KeyValuePair<AudioBus, float?> kv in saved)
                {
                    string key = AudioVolumes.KeyFor(kv.Key);
                    if (kv.Value.HasValue) PlayerPrefs.SetFloat(key, kv.Value.Value);
                    else PlayerPrefs.DeleteKey(key);
                }
                PlayerPrefs.Save();
                AudioVolumes.ForgetCache();
            }
        }
    }
}
