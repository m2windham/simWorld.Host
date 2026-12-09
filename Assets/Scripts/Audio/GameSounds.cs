using System;
using System.Collections.Generic;
using SimWorld.God.View;
using SimWorld.Map.View;

namespace SimWorldHost.Audio
{
    /// <summary>
    /// The few facts of one god snapshot that sounds are made from: which letters are up, the recent chronicle,
    /// the era, the alerts. Filled from a <see cref="GodViewSnapshot"/> by <see cref="Read"/>, or by hand in a
    /// test. Its lists are reused, so reading a new snapshot into an old state allocates nothing once warm.
    /// </summary>
    public sealed class GameSoundState
    {
        public readonly struct LetterMark
        {
            public LetterMark(string id, string defName, bool isChoice)
            {
                Id = id;
                DefName = defName;
                IsChoice = isChoice;
            }

            public string Id { get; }
            public string DefName { get; }
            public bool IsChoice { get; }
        }

        public readonly struct ChronicleMark
        {
            public ChronicleMark(int tick, ChronicleKind kind, string incident, string text)
            {
                Tick = tick;
                Kind = kind;
                Incident = incident;
                Text = text;
            }

            public int Tick { get; }
            public ChronicleKind Kind { get; }
            public string Incident { get; }
            public string Text { get; }

            public bool SameAs(ChronicleMark other) =>
                Tick == other.Tick && Kind == other.Kind && string.Equals(Text, other.Text, StringComparison.Ordinal);
        }

        public bool Loaded { get; set; }
        public int TicksGame { get; set; }
        public string EraDefName { get; set; }

        public List<LetterMark> Letters { get; } = new List<LetterMark>();
        public List<ChronicleMark> Chronicle { get; } = new List<ChronicleMark>();
        public List<string> Alerts { get; } = new List<string>();

        public void Clear()
        {
            Loaded = false;
            TicksGame = 0;
            EraDefName = null;
            Letters.Clear();
            Chronicle.Clear();
            Alerts.Clear();
        }

        public GameSoundState AddLetter(string id, string defName, bool isChoice = false)
        {
            Letters.Add(new LetterMark(id, defName, isChoice));
            return this;
        }

        public GameSoundState AddChronicle(int tick, ChronicleKind kind, string incident, string text)
        {
            Chronicle.Add(new ChronicleMark(tick, kind, incident, text));
            return this;
        }

        public GameSoundState AddAlert(string defName)
        {
            Alerts.Add(defName);
            return this;
        }

        /// <summary>Replaces this state with what <paramref name="snapshot"/> says. Index loops, not foreach,
        /// because the lists arrive as interfaces and their enumerators would be boxed.</summary>
        public void Read(GodViewSnapshot snapshot)
        {
            Clear();
            if (snapshot == null || !snapshot.ContentLoaded) return;
            Loaded = true;
            TicksGame = snapshot.TicksGame;
            EraDefName = snapshot.Era?.CurrentEraDefName;

            IReadOnlyList<LetterView> letters = snapshot.Letters;
            for (int i = 0; i < letters.Count; i++) AddLetter(letters[i].LetterID, letters[i].DefName, letters[i].IsChoice);

            IReadOnlyList<ChronicleLine> history = snapshot.RecentHistory;
            for (int i = 0; i < history.Count; i++)
            {
                ChronicleLine line = history[i];
                AddChronicle(line.Tick, line.Kind, line.IncidentDefName, line.Text);
            }

            IReadOnlyList<AlertView> alerts = snapshot.Alerts;
            for (int i = 0; i < alerts.Count; i++) AddAlert(alerts[i].DefName);
        }
    }

    /// <summary>
    /// Which sounds the game asks for, as pure functions of a before and an after. The director calls these on
    /// the shell's refresh (the god snapshot the UI already took), never inside the simulation's tick.
    /// </summary>
    public static class GameSounds
    {
        /// <summary>A jump of more than this many ticks between two looks is a load, not play: the letters and
        /// chronicle of the loaded game are not news, so nothing sounds. Speed 5 moves about 1,500 ticks per
        /// half-second refresh.</summary>
        public const int MaxTickStep = 30000;

        public const string FireAlert = "Alert_FireInHomeArea";

        /// <summary>
        /// The cues for what changed between <paramref name="before"/> and <paramref name="after"/>, each at most
        /// once, most important first, into <paramref name="into"/> (cleared first). A letter or a chronicle line
        /// sounds only on the look where it first appears, so each event fires once. Nothing sounds on the first
        /// look, after a load, or when time ran backwards.
        /// </summary>
        public static void Detect(GameSoundState before, GameSoundState after, List<SoundCue> into)
        {
            into.Clear();
            if (before == null || after == null || !before.Loaded || !after.Loaded) return;
            int step = after.TicksGame - before.TicksGame;
            if (step < 0 || step > MaxTickStep) return;

            for (int i = 0; i < after.Letters.Count; i++)
            {
                GameSoundState.LetterMark letter = after.Letters[i];
                if (!HasLetter(before, letter.Id)) AddOnce(into, LetterCue(letter.DefName, letter.IsChoice));
            }

            for (int i = 0; i < after.Chronicle.Count; i++)
            {
                GameSoundState.ChronicleMark line = after.Chronicle[i];
                if (HasLine(before, line)) continue;
                if (ChronicleCue(line, out SoundCue cue)) AddOnce(into, cue);
            }

            if (before.EraDefName != null && after.EraDefName != null
                && !string.Equals(before.EraDefName, after.EraDefName, StringComparison.Ordinal))
            {
                AddOnce(into, SoundCue.EraReached);
            }

            if (after.Alerts.Contains(FireAlert) && !before.Alerts.Contains(FireAlert)) AddOnce(into, SoundCue.Fire);

            Supersede(into);
            SortByPriority(into);
        }

        /// <summary>The tier a letter sounds at, by its kind: threat, choice or decision, or plain news; and the
        /// kinds that have a sound of their own (era, research, death).</summary>
        public static SoundCue LetterCue(string letterDefName, bool isChoice)
        {
            switch (letterDefName)
            {
                case "ThreatBig":
                case "ThreatSmall": return SoundCue.LetterThreat;
                case "EraReached": return SoundCue.EraReached;
                case "ResearchFinished": return SoundCue.ResearchDone;
                case "Death": return SoundCue.Death;
                case "AcceptQuest": return SoundCue.LetterChoice;
                default: return isChoice ? SoundCue.LetterChoice : SoundCue.LetterInfo;
            }
        }

        /// <summary>The cue for one new chronicle line, if it has one: a raid or a beast pack arriving, a trader,
        /// a death, a birth ("Birth: ..." is the family manager's own wording).</summary>
        public static bool ChronicleCue(GameSoundState.ChronicleMark line, out SoundCue cue)
        {
            switch (line.Kind)
            {
                case ChronicleKind.Incident:
                    switch (line.Incident)
                    {
                        case "RaidEnemy":
                        case "ManhunterPack": cue = SoundCue.Raid; return true;
                        case "TraderCaravanArrival": cue = SoundCue.Trader; return true;
                    }
                    break;
                case ChronicleKind.Death:
                    cue = SoundCue.Death;
                    return true;
                case ChronicleKind.Event:
                    if (line.Text != null && line.Text.StartsWith("Birth: ", StringComparison.Ordinal))
                    {
                        cue = SoundCue.Birth;
                        return true;
                    }
                    break;
            }
            cue = default;
            return false;
        }

        /// <summary>The cue for the player changing the clock, if they did: pausing or resuming wins over a
        /// speed change made in the same frame.</summary>
        public static bool SpeedCue(bool wasPaused, float wasTicksPerSecond, bool paused, float ticksPerSecond,
            out SoundCue cue)
        {
            if (paused != wasPaused)
            {
                cue = paused ? SoundCue.TimePause : SoundCue.TimeResume;
                return true;
            }
            if (!paused && Math.Abs(ticksPerSecond - wasTicksPerSecond) > 0.01f)
            {
                cue = ticksPerSecond > wasTicksPerSecond ? SoundCue.TimeFaster : SoundCue.TimeSlower;
                return true;
            }
            cue = default;
            return false;
        }

        /// <summary>The key a finished building is known by between two reads: its thing, its house, or its
        /// corner.</summary>
        public static long BuildingKey(BuildingView building)
        {
            if (building.ThingId.HasValue) return building.ThingId.Value;
            if (building.DwellingId.HasValue) return -1L - building.DwellingId.Value;
            return long.MinValue / 2 + building.BoundsMin.x * 100000L + building.BoundsMin.z;
        }

        /// <summary>How many buildings are finished in <paramref name="after"/> that were not in
        /// <paramref name="before"/>, two reads of the same settlement.</summary>
        public static int NewlyBuilt(HashSet<long> before, HashSet<long> after)
        {
            int count = 0;
            foreach (long key in after)
            {
                if (!before.Contains(key)) count++;
            }
            return count;
        }

        private static bool HasLetter(GameSoundState state, string id)
        {
            for (int i = 0; i < state.Letters.Count; i++)
            {
                if (string.Equals(state.Letters[i].Id, id, StringComparison.Ordinal)) return true;
            }
            return false;
        }

        private static bool HasLine(GameSoundState state, GameSoundState.ChronicleMark line)
        {
            for (int i = 0; i < state.Chronicle.Count; i++)
            {
                if (state.Chronicle[i].SameAs(line)) return true;
            }
            return false;
        }

        private static void AddOnce(List<SoundCue> into, SoundCue cue)
        {
            if (!into.Contains(cue)) into.Add(cue);
        }

        /// <summary>A specific sound says what the generic letter tier would: the raid horn covers the threat
        /// bell, and any event of its own covers the plain news chime.</summary>
        private static void Supersede(List<SoundCue> cues)
        {
            if (cues.Contains(SoundCue.Raid)) cues.Remove(SoundCue.LetterThreat);
            if (cues.Count > 1) cues.Remove(SoundCue.LetterInfo);
        }

        /// <summary>Insertion sort, highest priority first: a handful of items, and no comparer allocated.</summary>
        private static void SortByPriority(List<SoundCue> cues)
        {
            for (int i = 1; i < cues.Count; i++)
            {
                SoundCue item = cues[i];
                int p = CueTable.For(item).Priority;
                int j = i - 1;
                while (j >= 0 && CueTable.For(cues[j]).Priority < p)
                {
                    cues[j + 1] = cues[j];
                    j--;
                }
                cues[j + 1] = item;
            }
        }
    }
}
