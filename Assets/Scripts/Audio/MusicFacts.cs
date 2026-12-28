using System;
using System.Collections.Generic;
using SimWorld.God.View;

namespace SimWorldHost.Audio
{
    /// <summary>
    /// The few facts of one god snapshot the music is chosen from: the era, the great work, the alerts and
    /// conditions that mean danger or hard times, and when the last threat arrived. Filled from a
    /// <see cref="GodViewSnapshot"/> by <see cref="Read"/>, or by hand in a test; <see cref="Danger"/>,
    /// <see cref="Hardship"/> and <see cref="Celebrates"/> are pure over them.
    /// </summary>
    public sealed class MusicFacts
    {
        /// <summary>A threat letter or a raid's chronicle line keeps the danger up this long after it arrived:
        /// eight game hours, about as long as a raid takes to arrive, fight and leave. Not sourced; a guess pinned by
        /// a test as a band. The war-party and fire alerts say danger for as long as they are up.</summary>
        public const int ThreatWindowTicks = 8 * SimWorld.Sim.GenDate.TicksPerHour;

        public const string WarPartyAlert = "Alert_WarPartyComing";
        public const string FireAlert = "Alert_FireInHomeArea";
        public const string StarvingAlert = "Alert_StarvationColonists";
        public const string ColdSnapCondition = "ColdSnap";
        public const string DroughtCondition = "Drought";

        public bool Loaded { get; set; }
        public int TicksGame { get; set; }
        public string EraDefName { get; set; }
        public bool GreatWorkFinished { get; set; }
        public bool TownLost { get; set; }

        /// <summary>The tick of the newest threat letter or raid line, or null for none.</summary>
        public int? LastThreatTick { get; set; }

        public List<string> Alerts { get; } = new List<string>();
        public List<string> Conditions { get; } = new List<string>();

        public void Clear()
        {
            Loaded = false;
            TicksGame = 0;
            EraDefName = null;
            GreatWorkFinished = false;
            TownLost = false;
            LastThreatTick = null;
            Alerts.Clear();
            Conditions.Clear();
        }

        /// <summary>Notes a threat arriving at <paramref name="tick"/>, keeping the newest.</summary>
        public MusicFacts Threat(int tick)
        {
            if (!LastThreatTick.HasValue || tick > LastThreatTick.Value) LastThreatTick = tick;
            return this;
        }

        /// <summary>Danger near: a war party sighted, fire in the town, or a threat (a threat letter, a raid or a
        /// beast pack in the chronicle) inside <see cref="ThreatWindowTicks"/>. Not once the town is lost.</summary>
        public bool Danger()
        {
            if (!Loaded || TownLost) return false;
            if (Alerts.Contains(WarPartyAlert) || Alerts.Contains(FireAlert)) return true;
            if (!LastThreatTick.HasValue) return false;
            int age = TicksGame - LastThreatTick.Value;
            return age >= 0 && age <= ThreatWindowTicks;
        }

        /// <summary>Hard times the god view names: people starving, a cold snap or a drought over the land.</summary>
        public bool Hardship() =>
            Loaded && (Alerts.Contains(StarvingAlert) || Conditions.Contains(ColdSnapCondition)
                || Conditions.Contains(DroughtCondition));

        /// <summary>Something worth a celebration happened between two consecutive looks: a new age, or the great
        /// work raised. Never on the first look, after a load (a jump over <see cref="GameSounds.MaxTickStep"/>) or
        /// when time ran backwards, so a loaded game that is already in its third age does not cheer.</summary>
        public static bool Celebrates(MusicFacts before, MusicFacts after)
        {
            if (before == null || after == null || !before.Loaded || !after.Loaded || after.TownLost) return false;
            int step = after.TicksGame - before.TicksGame;
            if (step < 0 || step > GameSounds.MaxTickStep) return false;
            bool newAge = before.EraDefName != null && after.EraDefName != null
                && !string.Equals(before.EraDefName, after.EraDefName, StringComparison.Ordinal);
            bool raised = after.GreatWorkFinished && !before.GreatWorkFinished;
            return newAge || raised;
        }

        /// <summary>Replaces these facts with what <paramref name="snapshot"/> says. Index loops, not foreach, as in
        /// <see cref="GameSoundState.Read"/>.</summary>
        public void Read(GodViewSnapshot snapshot)
        {
            Clear();
            if (snapshot == null || !snapshot.ContentLoaded) return;
            Loaded = true;
            TicksGame = snapshot.TicksGame;
            EraDefName = snapshot.Era?.CurrentEraDefName;
            GreatWorkFinished = snapshot.GreatWork?.Status == GreatWorkStatus.Finished;
            TownLost = snapshot.TownLost;

            IReadOnlyList<LetterView> letters = snapshot.Letters;
            for (int i = 0; i < letters.Count; i++)
            {
                if (IsThreatLetter(letters[i].DefName)) Threat(letters[i].ArrivalTick);
            }

            IReadOnlyList<ChronicleLine> history = snapshot.RecentHistory;
            for (int i = 0; i < history.Count; i++)
            {
                ChronicleLine line = history[i];
                if (line.Kind == ChronicleKind.Incident && IsThreatIncident(line.IncidentDefName)) Threat(line.Tick);
            }

            IReadOnlyList<AlertView> alerts = snapshot.Alerts;
            for (int i = 0; i < alerts.Count; i++) Alerts.Add(alerts[i].DefName);

            IReadOnlyList<ConditionLine> conditions = snapshot.Conditions;
            for (int i = 0; i < conditions.Count; i++) Conditions.Add(conditions[i].DefName);
        }

        public static bool IsThreatLetter(string letterDefName) =>
            letterDefName == "ThreatBig" || letterDefName == "ThreatSmall";

        /// <summary>The incidents that bring enemies: the same two that sound the raid horn
        /// (<see cref="GameSounds.ChronicleCue"/>).</summary>
        public static bool IsThreatIncident(string incidentDefName) =>
            incidentDefName == "RaidEnemy" || incidentDefName == "ManhunterPack";
    }
}
