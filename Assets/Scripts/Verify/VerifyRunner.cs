using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;

using SimWorld.Defs;
using SimWorld.God.View;
using SimWorld.Map;
using SimWorld.Map.View;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Social;
using SimWorld.Stats;

using UnityEngine;

using Debug = UnityEngine.Debug;

namespace SimWorldHost.Verify
{
    /// <summary>
    /// One scenario of the verify mode (<see cref="VerifySession"/> installs it and runs the scenarios in turn).
    /// The solo scenario uses the game the scene's own <see cref="SimHarness"/> started from its fixed seed, as the
    /// shipped player does; any other scenario, or any scenario after the first, starts a new game through the
    /// harness (the New game path) with <see cref="SimHarness.SoloStart"/> set for it. It raises only the host
    /// pacing (<see cref="ITickPacer.TicksPerSecond"/> and <see cref="SimHarness.MaxTicksPerFrame"/>, never
    /// simulation state), and lets the real loop (<c>SimHarness.Update</c>, one <c>DoSingleTick</c> at a time, the
    /// UI shell running) carry the world for <c>n</c> in-game days with nothing ablated. It watches through the
    /// seam, consuming the map's deltas each frame as the renderer does, drives what needs a player through the
    /// same commands the UI uses (<see cref="GodCommands"/>, <see cref="MapCommands"/>), saves and reloads through
    /// the harness, and writes <c>verify_report_&lt;scenario&gt;.json</c> with one entry per tracker system group.
    ///
    /// <para/><b>Reads.</b> Almost all evidence comes through <c>God/View</c> and <c>Map/View</c>. What the seam
    /// does not carry is read directly from core state, read-only: the world's tile and faction counts (once, in
    /// <see cref="Baseline"/>), and hourly in <see cref="CoreReads"/> the open map's weather, two stats per
    /// citizen, and citizens' opinions of each other. Each is a seam gap, and the report marks those groups
    /// <c>core-read</c>. The tick counter is read as <see cref="SimHarness"/> itself reads it.
    ///
    /// <para/>Meant for a Release player launched with <c>-batchmode -nographics</c>: no window, no graphics
    /// device, no network. It opens nothing and raises no dialog.
    /// </summary>
    public sealed class VerifyRunner : MonoBehaviour
    {
        private const int TicksPerHour = GenDate.TicksPerDay / 24;
        private const int TicksPerFrame = 60;

        private static readonly string[] WorkJobs =
        {
            "Mine", "HaulToBuildingSite", "ConstructFinishFrame", "Sow", "Harvest", "Tame", "Train", "FeedPatient",
            "TendPatient", "Rescue", "ButcherCorpse", "DoBill", "HaulToCell", "Hunt", "CutPlant", "Repair",
            "Research", "ClearSnow", "Clean", "PlaceNoCostFrame", "BeatFire", "DeliverFood",
        };
        private static readonly string[] CraftJobs = { "DoBill", "ButcherCorpse" };
        private static readonly string[] AttackJobs = { "AttackMelee", "AttackStatic" };
        private static readonly string[] InjuryHediffs = { "Cut", "Scratch", "Stab", "Bite", "Gunshot", "Crush", "Bruise", "Crack", "Burn" };

        private enum Phase { Waiting, Running, RoundTrip, AfterLoad, Done }

        private string _outDir;
        private int _days;
        private double _timeoutMinutes;
        private string _scenario;
        private bool _newGame;
        private Action<VerifyRunner> _finished;
        private Phase _phase = Phase.Waiting;
        private MapViewVersions _held;
        private long _deltas, _deltaChunks, _deltaResyncs;
        private SimHarness _harness;
        private readonly Stopwatch _wall = new Stopwatch();
        private int _frames;

        private int _tile = -1;
        private int _startTick;
        private int _targetTick;
        private int _lastTick = -1;
        private int _nextHour;
        private int _nextDayLog;
        private int _chronicleTick;
        private int _afterLoadTarget;
        private int _loadedTick;

        // Observations, folded into the report in Finish.
        private readonly VerifyReport _report = new VerifyReport();
        private readonly JobTally _jobs = new JobTally();
        private readonly HediffTally _hediffs = new HediffTally();
        private readonly Dictionary<string, float> _needLevels = new Dictionary<string, float>();
        private readonly HashSet<string> _needDefs = new HashSet<string>();
        private readonly Dictionary<string, int> _skillLevels = new Dictionary<string, int>();
        private readonly HashSet<string> _mentalStates = new HashSet<string>();
        private readonly Dictionary<int, (string def, ThingCategory cat)> _things = new Dictionary<int, (string, ThingCategory)>();
        private readonly Dictionary<int, int> _chunkVersions = new Dictionary<int, int>();
        private readonly HashSet<int> _pawnsSeen = new HashSet<int>();
        private readonly HashSet<int> _downed = new HashSet<int>();
        private readonly HashSet<string> _officeDefs = new HashSet<string>();
        private readonly HashSet<string> _conditions = new HashSet<string>();
        private readonly HashSet<string> _traderVisits = new HashSet<string>();
        private readonly HashSet<string> _tradedVisits = new HashSet<string>();
        private readonly HashSet<string> _questLetters = new HashSet<string>();
        private readonly HashSet<string> _questsClosed = new HashSet<string>();
        private readonly HashSet<string> _questsWithoutAccept = new HashSet<string>();
        private readonly HashSet<int> _households = new HashSet<int>();
        private readonly Dictionary<string, long> _incidents = new Dictionary<string, long>();
        private readonly Dictionary<string, long> _deathsByCause = new Dictionary<string, long>();
        private readonly Dictionary<string, int> _goodwill = new Dictionary<string, int>();
        private readonly Dictionary<string, float> _stats = new Dictionary<string, float>();
        private readonly Dictionary<string, int> _opinions = new Dictionary<string, int>();
        private readonly Dictionary<string, long> _weatherSeen = new Dictionary<string, long>();
        private bool _baselineTaken;
        private string _weather;
        private int _storedUnits = int.MinValue;
        private string _researchDef;
        private float _researchProgress;
        private int _researchFinished = -1;
        private string _edictIssued;
        private int _edictIssuedTick;
        private bool _edictRescinded;
        private bool _placedByCommand;

        private long _citizensAtStart, _citizensFullyGenerated, _civilizations, _settlementsAtStart, _settlementsFounded;
        private long _terrainTypes, _thingsAtStart, _plantsAtStart, _defsLoaded, _mapDefNames;
        private long _spawned, _despawned, _chunkBumps, _buildingsCompleted, _blueprintsSeen, _framesSeen, _mealsAppeared, _newPawns;
        private long _movingSamples, _needChanges, _skillUps, _incidentsTotal, _raids, _deaths, _births, _injuryDeaths;
        private long _researchSteps, _researchSet, _trades, _goodwillChanges, _questsAccepted, _questsClosedWithReason, _storedUnitChanges;
        private long _statEvals, _statChanges, _opinionChanges, _weatherChanges, _officesHeldMax;
        private long _edictsIssued, _edictsRescinded, _godDone, _godRefused, _blueprintsPlaced, _zonesMarked, _mapRefused;
        private long _roundTripEqual, _saveBytes, _ticksAfterLoad, _hourSamples, _worldTiles, _factions, _saveDiffLines;
        private string _saveDiff = "";
        private long _threats, _nonHostileMax, _hostileMax;

        /// <summary>The scenario this run judges (<see cref="VerifyScenarios"/>).</summary>
        public string Scenario => _scenario;

        /// <summary>This scenario's report; complete once the finished callback has run.</summary>
        public VerifyReport Report => _report;

        /// <summary>Configures the run; <paramref name="newGame"/> forces a new game even for the solo scenario.</summary>
        public void Configure(string scenario, string outDir, int days, double timeoutMinutes, bool newGame, Action<VerifyRunner> finished)
        {
            _scenario = scenario;
            _outDir = outDir;
            _days = days;
            _timeoutMinutes = timeoutMinutes;
            _newGame = newGame;
            _finished = finished;
        }

        private void Start()
        {
            _wall.Start();
            _harness = FindAnyObjectByType<SimHarness>();
            bool solo = _scenario == VerifyScenarios.Solo;
            if (_harness != null && (_newGame || _harness.SoloStart != solo))
            {
                _harness.SoloStart = solo;
                _harness.Paused = true;
                _harness.StartGame();
            }
            Debug.Log($"[Verify] Scenario {_scenario}: {_days} in-game days, {(_newGame || !solo ? "new game" : "the scene's game")}.");
        }

        private void LateUpdate()
        {
            if (_phase == Phase.Done) return;
            _frames++;
            try
            {
                Step();
            }
            catch (Exception e)
            {
                _report.Error = "Exception in verify run: " + e;
                Finish();
                return;
            }
            if (_phase != Phase.Done && _wall.Elapsed.TotalMinutes > _timeoutMinutes)
            {
                _report.Error = $"Timed out after {_timeoutMinutes} minutes at tick {_lastTick} of {_targetTick}.";
                Finish();
            }
        }

        private void Step()
        {
            if (_harness == null) _harness = FindAnyObjectByType<SimHarness>();
            switch (_phase)
            {
                case Phase.Waiting:
                    if (_harness != null && _harness.Running)
                    {
                        Baseline();
                        _phase = Phase.Running;
                    }
                    else if (_frames > 600)
                    {
                        _report.Error = "No game is running: " + (_harness == null ? "no SimHarness in the scene" : _harness.Status);
                        Finish();
                    }
                    return;

                case Phase.Running:
                {
                    int tick = Find.TickManager.TicksGame;
                    if (tick == _lastTick) return;
                    _lastTick = tick;
                    PumpDeltas();
                    SampleJobs();
                    if (tick >= _nextHour)
                    {
                        Hourly(tick);
                        _nextHour = tick - tick % TicksPerHour + TicksPerHour;
                    }
                    if (tick >= _nextDayLog)
                    {
                        _nextDayLog += GenDate.TicksPerDay;
                        double s = _wall.Elapsed.TotalSeconds;
                        Debug.Log($"[Verify] day {(tick - _startTick) / GenDate.TicksPerDay}/{_days}, tick {tick}, {s:0} s wall, {(tick - _startTick) / Math.Max(1, s):0} ticks/s");
                    }
                    if (tick >= _targetTick) _phase = Phase.RoundTrip;
                    return;
                }

                case Phase.RoundTrip:
                    _harness.Paused = true;
                    RoundTrip();
                    _loadedTick = Find.TickManager.TicksGame;
                    _afterLoadTarget = _loadedTick + TicksPerHour;
                    _harness.Paused = false;
                    _phase = Phase.AfterLoad;
                    return;

                case Phase.AfterLoad:
                {
                    int tick = Find.TickManager.TicksGame;
                    _ticksAfterLoad = tick - _loadedTick;
                    if (tick >= _afterLoadTarget)
                    {
                        _harness.Paused = true;
                        Finish();
                    }
                    return;
                }
            }
        }

        // ---- start ----

        private void Baseline()
        {
            _tile = _harness.OpenTile;
            _startTick = Find.TickManager.TicksGame;
            _targetTick = _startTick + _days * GenDate.TicksPerDay;
            _nextHour = _startTick;
            _nextDayLog = _startTick + GenDate.TicksPerDay;
            _chronicleTick = -1;

            GodViewSnapshot god = GodViewSnapshot.Capture();
            _civilizations = god.Civilizations.Count;
            _settlementsAtStart = god.Settlements.Count;
            // Core read: the seam carries no world-grid or faction count, and a solo start has no rival
            // civilization for the diplomacy view to list.
            _worldTiles = Find.World != null ? Find.World.grid.TilesCount : 0;
            _factions = Find.CurrentGame != null ? Find.FactionManager.AllFactionsListForReading.Count : 0;
            _settlementsFounded = god.Settlements.Count(s => s.FoundingTick <= _startTick);
            _defsLoaded = DefDatabase.Global != null ? DefDatabase.Global.DefCount : 0;

            SettlementRoster roster = GodViewSnapshot.CitizensOf(_tile);
            if (roster != null)
            {
                foreach (CitizenLine c in roster.Citizens)
                {
                    _citizensAtStart++;
                    CitizenView v = GodViewSnapshot.Citizen(c.ThingId);
                    if (v != null && v.Skills.Count > 0 && v.ChildhoodTitle != null) _citizensFullyGenerated++;
                }
            }

            MapViewSnapshot map = MapViewSnapshot.Capture();
            var used = new HashSet<int>(map.Terrain.Cells);
            _terrainTypes = used.Count;
            var names = new HashSet<string>(used.Select(i => map.Terrain.Palette[i]));
            foreach (MapViewChunk chunk in map.Chunks)
            {
                foreach (ThingView t in chunk.Things)
                {
                    names.Add(t.DefName);
                    _thingsAtStart++;
                    if (t.Category == ThingCategory.Plant) _plantsAtStart++;
                }
            }
            _mapDefNames = names.Count;

            _report.Run("seed", _harness.Seed);
            _report.Run("bandSize", _harness.BandSize.ToString(CultureInfo.InvariantCulture));
            _report.Run("soloStart", _harness.SoloStart ? "true" : "false");
            _report.Run("days", _days.ToString(CultureInfo.InvariantCulture));
            _report.Run("startTick", _startTick.ToString(CultureInfo.InvariantCulture));
            _report.Run("tile", _tile.ToString(CultureInfo.InvariantCulture));
            _report.Run("ablated", Ablation.Any ? string.Join(",", Ablation.Disabled) : "none");
            _report.Run("storyteller", god.Storyteller.Current != null ? god.Storyteller.Current.DefName : "none");
            _report.Run("difficulty", god.Storyteller.CurrentDifficulty != null ? god.Storyteller.CurrentDifficulty.DefName : "none");
            _report.Run("batchMode", Application.isBatchMode ? "true" : "false");
            _report.Run("graphicsDevice", SystemInfo.graphicsDeviceType.ToString());
            _report.Run("debugBuild", Debug.isDebugBuild ? "true" : "false");
            _report.Run("unity", Application.unityVersion);
            _report.Run("startupSeconds", (Time.realtimeSinceStartup).ToString("0.0", CultureInfo.InvariantCulture));

            // Host pacing only: as fast as the ticks themselves allow, a frame at most TicksPerFrame ticks so the
            // renderer and UI still run between them.
            _harness.TicksPerSecond = 1e7f;
            _harness.MaxTicksPerFrame = TicksPerFrame;
            _harness.Paused = false;
            Debug.Log($"[Verify] Game running on tile {_tile} at tick {_startTick}; {_citizensAtStart} citizens. Target tick {_targetTick}.");
        }

        // ---- every tick that ran ----

        /// <summary>
        /// The map read model as <c>MapRenderer.Pump</c> consumes it: a full capture once, then
        /// <see cref="MapViewSnapshot.CaptureChanges"/> against the versions held, every frame. Done here because
        /// with no graphics device the session disables the renderer, which cannot draw.
        /// </summary>
        private void PumpDeltas()
        {
            if (_held == null)
            {
                MapViewSnapshot full = MapViewSnapshot.Capture();
                if (full.HasMap) _held = full.Versions;
                return;
            }
            MapViewDelta delta = MapViewSnapshot.CaptureChanges(_held);
            if (!delta.HasMap || delta.FullResync)
            {
                _deltaResyncs++;
                _held = null;
                return;
            }
            _deltas++;
            _deltaChunks += delta.ChangedChunks.Count;
            _held = delta.Versions;
        }

        private void SampleJobs()
        {
            SettlementRoster roster = GodViewSnapshot.CitizensOf(_tile);
            if (roster == null) return;
            foreach (CitizenLine c in roster.Citizens)
            {
                if (c.Dead) continue;
                _jobs.Observe(c.ThingId, c.CurrentJobDefName);
            }
        }

        // ---- every in-game hour ----

        private void Hourly(int tick)
        {
            _hourSamples++;
            GodViewSnapshot god = GodViewSnapshot.Capture();
            Chronicle();
            Citizens();
            MapSample();
            CoreReads();
            Civilization(god, tick);
            Drive(god, tick);
            if (!_baselineTaken)
            {
                _baselineTaken = true;
                _hediffs.EndBaseline();
            }
        }

        private void Chronicle()
        {
            foreach (ChronicleLine line in GodViewSnapshot.ChronicleSince(_chronicleTick))
            {
                _chronicleTick = Math.Max(_chronicleTick, line.Tick);
                if (line.Tick < _startTick) continue;
                switch (line.Kind)
                {
                    case ChronicleKind.Incident:
                        _incidentsTotal++;
                        string def = line.IncidentDefName ?? "unknown";
                        Bump(_incidents, def);
                        if (def.IndexOf("Raid", StringComparison.OrdinalIgnoreCase) >= 0) _raids++;
                        if (def.IndexOf("Raid", StringComparison.OrdinalIgnoreCase) >= 0 || def.IndexOf("ManhunterPack", StringComparison.OrdinalIgnoreCase) >= 0) _threats++;
                        break;
                    case ChronicleKind.Death:
                        _deaths++;
                        string cause = line.DeathCause.HasValue ? line.DeathCause.Value.ToString() : "unknown";
                        Bump(_deathsByCause, cause);
                        if (line.DeathCause == DeathCause.Injury) _injuryDeaths++;
                        break;
                    case ChronicleKind.Event:
                        if (line.Text != null && line.Text.StartsWith("Birth:", StringComparison.Ordinal)) _births++;
                        break;
                }
            }
        }

        private void Citizens()
        {
            SettlementRoster roster = GodViewSnapshot.CitizensOf(_tile);
            if (roster == null) return;
            int offices = 0;
            foreach (CitizenLine c in roster.Citizens)
            {
                if (c.HouseholdId.HasValue) _households.Add(c.HouseholdId.Value);
                if (c.Dead) continue;
                if (c.OfficeDefName != null)
                {
                    offices++;
                    _officeDefs.Add(c.OfficeDefName);
                }
                if (c.MentalStateDefName != null) _mentalStates.Add(c.MentalStateDefName);

                CitizenView v = GodViewSnapshot.Citizen(c.ThingId);
                if (v == null) continue;
                string id = c.ThingId.ToString(CultureInfo.InvariantCulture);
                foreach (NeedLine n in v.Needs)
                {
                    _needDefs.Add(n.DefName);
                    string key = id + "|" + n.DefName;
                    if (_needLevels.TryGetValue(key, out float was) && Math.Abs(was - n.Level) >= 0.005f) _needChanges++;
                    _needLevels[key] = n.Level;
                }
                foreach (SkillLine s in v.Skills)
                {
                    string key = id + "|" + s.DefName;
                    if (_skillLevels.TryGetValue(key, out int was) && s.Level > was) _skillUps += s.Level - was;
                    _skillLevels[key] = s.Level;
                }
                foreach (HediffLine h in v.Hediffs) _hediffs.Observe(c.ThingId, h.DefName, h.PartLabel, h.IsTended);
            }
            _officesHeldMax = Math.Max(_officesHeldMax, offices);
        }

        private void MapSample()
        {
            MapViewSnapshot map = MapViewSnapshot.Capture();
            if (!map.HasMap) return;
            var now = new HashSet<int>();
            foreach (MapViewChunk chunk in map.Chunks)
            {
                if (_chunkVersions.TryGetValue(chunk.Index, out int v) && v != chunk.Version) _chunkBumps++;
                _chunkVersions[chunk.Index] = chunk.Version;
                foreach (ThingView t in chunk.Things)
                {
                    now.Add(t.ThingId);
                    if (_things.ContainsKey(t.ThingId)) continue;
                    _things[t.ThingId] = (t.DefName, t.Category);
                    if (!_baselineTaken) continue;
                    _spawned++;
                    if (t.Category == ThingCategory.Blueprint) _blueprintsSeen++;
                    else if (t.Category == ThingCategory.Frame) _framesSeen++;
                    else if (t.Category == ThingCategory.Building) _buildingsCompleted++;
                    else if (t.Category == ThingCategory.Item && t.DefName.StartsWith("Meal", StringComparison.Ordinal)) _mealsAppeared++;
                }
            }
            var gone = _things.Keys.Where(id => !now.Contains(id)).ToList();
            foreach (int id in gone) _things.Remove(id);
            if (_baselineTaken) _despawned += gone.Count;

            foreach (PawnView p in map.Pawns)
            {
                if (_pawnsSeen.Add(p.ThingId) && _baselineTaken) _newPawns++;
                if (p.Moving) _movingSamples++;
                if (p.Downed) _downed.Add(p.ThingId);
            }
        }

        /// <summary>
        /// The only reads that go past the seam, because it carries none of them: the open map's weather, two
        /// stats per living citizen, and citizens' opinions of each other. Read-only; nothing here writes.
        /// </summary>
        private void CoreReads()
        {
            SimWorld.Map.Map map = Find.CurrentGame?.Maps.FirstOrDefault(m => m.tile == _tile);
            if (map == null) return;

            string weather = map.weatherManager.CurWeather?.defName;
            if (weather != null)
            {
                Bump(_weatherSeen, weather);
                if (_weather != null && weather != _weather) _weatherChanges++;
                _weather = weather;
            }

            SettlementRoster roster = GodViewSnapshot.CitizensOf(_tile);
            if (roster == null) return;
            var ids = new HashSet<int>(roster.Citizens.Where(c => !c.Dead).Select(c => c.ThingId));
            List<Pawn> pawns = map.mapPawns.AllPawns.Where(p => ids.Contains(p.thingIDNumber) && !p.Dead).ToList();
            foreach (Pawn p in pawns)
            {
                foreach (StatDef stat in new[] { StatDefOf.MoveSpeed, StatDefOf.WorkSpeedGlobal })
                {
                    float value = p.GetStatValue(stat);
                    if (float.IsNaN(value) || float.IsInfinity(value) || value <= 0f) continue;
                    _statEvals++;
                    string key = p.thingIDNumber.ToString(CultureInfo.InvariantCulture) + "|" + stat.defName;
                    if (_stats.TryGetValue(key, out float was) && Math.Abs(was - value) > 1e-4f) _statChanges++;
                    _stats[key] = value;
                }
            }
            foreach (Pawn a in pawns)
            {
                foreach (Pawn b in pawns)
                {
                    if (a == b) continue;
                    int opinion = SocialUtility.OpinionOf(a, b);
                    string key = a.thingIDNumber.ToString(CultureInfo.InvariantCulture) + ">" + b.thingIDNumber.ToString(CultureInfo.InvariantCulture);
                    if (_opinions.TryGetValue(key, out int was) && was != opinion) _opinionChanges++;
                    _opinions[key] = opinion;
                }
            }
        }

        private void Civilization(GodViewSnapshot god, int tick)
        {
            foreach (ConditionLine c in god.Conditions)
            {
                if (c.StartTick >= _startTick) _conditions.Add(c.DefName + "@" + c.StartTick.ToString(CultureInfo.InvariantCulture));
            }
            SettlementSummary home = god.Settlements.FirstOrDefault(s => s.Tile == _tile);
            if (home != null)
            {
                if (_storedUnits != int.MinValue && home.StoredUnits != _storedUnits) _storedUnitChanges++;
                _storedUnits = home.StoredUnits;
            }
            _nonHostileMax = Math.Max(_nonHostileMax, god.Civilizations.Count(c => !c.Defeated && c.Standing != DiplomaticStanding.Hostile));
            _hostileMax = Math.Max(_hostileMax, god.Civilizations.Count(c => !c.Defeated && c.Standing == DiplomaticStanding.Hostile));
            foreach (FactionRelationView f in god.Civilizations)
            {
                if (_goodwill.TryGetValue(f.CivilizationId, out int was) && was != f.Goodwill) _goodwillChanges++;
                _goodwill[f.CivilizationId] = f.Goodwill;
            }

            ResearchOverview research = god.Research;
            int finished = research.Projects.Count(p => p.IsFinished);
            if (_researchFinished >= 0 && finished > _researchFinished) _researchSteps += finished - _researchFinished;
            _researchFinished = finished;
            if (research.CurrentProjectDefName != null && research.CurrentProjectDefName == _researchDef
                && research.CurrentProjectProgressPercent > _researchProgress) _researchSteps++;
            _researchDef = research.CurrentProjectDefName;
            _researchProgress = research.CurrentProjectProgressPercent;

            foreach (LetterView l in god.Letters)
            {
                if (l.DefName == "AcceptQuest") _questLetters.Add(l.LetterID);
            }
        }

        // ---- the player's levers, through the commands the UI uses ----

        private void Drive(GodViewSnapshot god, int tick)
        {
            // Research: the god picks a project whenever none is set, as a player would on the Research screen.
            if (god.Research.CurrentProjectDefName == null)
            {
                ResearchProjectOption next = god.Research.Projects.FirstOrDefault(p => p.CanStartNow && !p.IsFinished);
                if (next != null && Count(GodCommands.SetResearchProject(next.DefName))) _researchSet++;
            }

            // Edicts: issue the first available one after the first day, rescind it a day later, while it is surely
            // still in force (at the half-way mark it had lapsed or been left behind by an era: "was not in force").
            if (_edictIssued == null && tick >= _startTick + GenDate.TicksPerDay)
            {
                EdictOption edict = god.Edicts.FirstOrDefault(e => e.Availability == EdictAvailability.Available && !e.IsActive);
                if (edict != null && Count(GodCommands.IssueEdict(edict.DefName)))
                {
                    _edictIssued = edict.DefName;
                    _edictIssuedTick = tick;
                    _edictsIssued++;
                }
            }
            if (_edictIssued != null && !_edictRescinded && tick >= _edictIssuedTick + GenDate.TicksPerDay)
            {
                _edictRescinded = true;
                if (Count(GodCommands.RescindEdict(_edictIssued))) _edictsRescinded++;
            }

            // Quests: accept every offered quest whose Accept the core says can be carried out now. A ransom or a border
            // price is handed over the moment it is accepted, and the core closes that answer, with its reason, while the
            // stores cannot cover it (core QuestAcceptRefusal): pressing it anyway is the impossible answer the Letters
            // screen greys out, not a defect of the seam. Such a letter is logged once, with the core's own words.
            foreach (PendingLetterView letter in god.PendingLetters)
            {
                if (!_questLetters.Contains(letter.LetterID)) continue;
                // Found by what the answer does, not its words: a border price's accept reads "Pay for the harm"
                // (core PendingLetterChoiceView.AcceptsQuest). A quest letter with no accept at all is logged once.
                PendingLetterChoiceView accept = letter.Choices.FirstOrDefault(c => c.AcceptsQuest);
                if (accept == null)
                {
                    if (_questsWithoutAccept.Add(letter.LetterID))
                        Debug.Log($"[Verify] Quest letter '{letter.LetterID}' ({letter.Label}) offers no accept answer: "
                            + string.Join(", ", letter.Choices.Select(c => c.Label)));
                    continue;
                }
                if (!accept.CanChooseNow)
                {
                    if (_questsClosed.Add(letter.LetterID))
                    {
                        if (!string.IsNullOrEmpty(accept.Refusal)) _questsClosedWithReason++;
                        Debug.Log($"[Verify] Quest '{letter.LetterID}' cannot be accepted now: {accept.Refusal}");
                    }
                    continue;
                }
                if (Count(GodCommands.ResolveLetterChoice(letter.LetterID, accept.Index))) _questsAccepted++;
            }

            // Trade: one trade with each caravan that stands on our tile, selling one unit if the trader can pay,
            // otherwise buying the cheapest unit we can pay for.
            foreach (VisitingTraderView trader in god.VisitingTraders)
            {
                if (trader.SettlementTile != _tile) continue;
                string visit = trader.TraderKindDefName + "@" + trader.ArrivalTick.ToString(CultureInfo.InvariantCulture);
                _traderVisits.Add(visit);
                if (_tradedVisits.Contains(visit)) continue;
                TradeLineView sell = trader.Goods.Where(g => g.CountSettlementHas > 0 && g.UnitSellPrice > 0f && g.UnitSellPrice <= trader.TraderSilver)
                    .OrderBy(g => g.DefName, StringComparer.Ordinal).FirstOrDefault();
                GodCommandResult result = null;
                if (sell != null) result = GodCommands.SellToTrader(_tile, sell.DefName, 1);
                if (result == null || result.Outcome != GodCommandOutcome.Done)
                {
                    TradeLineView buy = trader.Goods.Where(g => g.CountTraderHas > 0 && g.UnitBuyPrice > 0f && g.UnitBuyPrice <= trader.SettlementSilver)
                        .OrderBy(g => g.UnitBuyPrice).ThenBy(g => g.DefName, StringComparer.Ordinal).FirstOrDefault();
                    if (buy != null) result = GodCommands.BuyFromTrader(_tile, buy.DefName, 1);
                }
                if (result != null && Count(result))
                {
                    _trades++;
                    _tradedVisits.Add(visit);
                }
            }

            // Build: once, a wall blueprint and a 3x3 potato field near the first citizen, as the Build panel does.
            if (!_placedByCommand)
            {
                _placedByCommand = true;
                PlaceNearSettlers();
            }
        }

        private void PlaceNearSettlers()
        {
            MapViewSnapshot map = MapViewSnapshot.Capture();
            SettlementRoster roster = GodViewSnapshot.CitizensOf(_tile);
            if (!map.HasMap || roster == null) return;
            var ids = new HashSet<int>(roster.Citizens.Select(c => c.ThingId));
            PawnView anchor = map.Pawns.FirstOrDefault(p => ids.Contains(p.ThingId));
            if (anchor == null) return;
            IntVec3 at = anchor.Position;

            foreach (IntVec3 cell in Spiral(at, 12))
            {
                MapCommandResult r = MapCommands.PlaceBlueprint("Wall", cell);
                if (r.Outcome == MapCommandOutcome.Done) { _blueprintsPlaced++; break; }
                _mapRefused++;
            }
            foreach (IntVec3 corner in Spiral(at + new IntVec3(6, 0, 6), 16))
            {
                var cells = new List<IntVec3>();
                for (int dx = 0; dx < 3; dx++)
                    for (int dz = 0; dz < 3; dz++)
                        cells.Add(new IntVec3(corner.x + dx, 0, corner.z + dz));
                MapCommandResult r = MapCommands.MarkGrowingZone("Plant_Potato", cells);
                if (r.Outcome == MapCommandOutcome.Done) { _zonesMarked++; break; }
                _mapRefused++;
            }
        }

        private static IEnumerable<IntVec3> Spiral(IntVec3 center, int radius)
        {
            yield return center;
            for (int r = 1; r <= radius; r++)
            {
                for (int x = -r; x <= r; x++)
                {
                    yield return new IntVec3(center.x + x, 0, center.z - r);
                    yield return new IntVec3(center.x + x, 0, center.z + r);
                }
                for (int z = -r + 1; z <= r - 1; z++)
                {
                    yield return new IntVec3(center.x - r, 0, center.z + z);
                    yield return new IntVec3(center.x + r, 0, center.z + z);
                }
            }
        }

        private bool Count(GodCommandResult result)
        {
            if (result.Outcome == GodCommandOutcome.Done)
            {
                _godDone++;
                return true;
            }
            _godRefused++;
            Debug.Log($"[Verify] Command not done ({result.Outcome}): {result.Reason}");
            return false;
        }

        // ---- save and load ----

        private void RoundTrip()
        {
            string a = Path.Combine(_outDir, $"verify_save_{_scenario}_a.xml");
            string b = Path.Combine(_outDir, $"verify_save_{_scenario}_b.xml");
            if (!_harness.SaveGame(a)) return;
            if (!_harness.LoadGame(a)) return;
            if (!_harness.SaveGame(b)) return;
            byte[] first = File.ReadAllBytes(a);
            byte[] second = File.ReadAllBytes(b);
            _saveBytes = first.Length;
            _roundTripEqual = first.Length == second.Length && first.SequenceEqual(second) ? 1 : 0;
            if (_roundTripEqual == 0)
            {
                (_saveDiffLines, _saveDiff) = SaveDiff.Summarize(File.ReadAllLines(a), File.ReadAllLines(b), 12);
            }
            Debug.Log($"[Verify] Save/load round trip: {first.Length} and {second.Length} bytes, {(_roundTripEqual == 1 ? "identical" : "DIFFERENT: " + _saveDiff)}.");
        }

        // ---- the report ----

        private void Finish()
        {
            if (_phase == Phase.Done) return;
            _phase = Phase.Done;
            int ranTo = _lastTick < 0 ? 0 : _lastTick;
            _report.Run("endTick", ranTo.ToString(CultureInfo.InvariantCulture));
            _report.Run("wallSeconds", _wall.Elapsed.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture));
            _report.Run("frames", _frames.ToString(CultureInfo.InvariantCulture));
            _report.Run("scenario", _scenario);
            Fill(_report, ranTo);

            File.WriteAllText(Path.Combine(_outDir, $"verify_report_{_scenario}.json"), _report.ToJson());
            Debug.Log($"[Verify] Scenario {_scenario} result:\n" + _report.ToTable() + (_report.Error ?? ""));
            if (_harness != null) _harness.Paused = true;
            _finished?.Invoke(this);
        }

        private void Fill(VerifyReport r, int ranTo)
        {
            long ticksRun = Math.Max(0, ranTo - _startTick);
            long target = (long)_days * GenDate.TicksPerDay;

            r.Group("defs", "seam").Set("defsLoaded", _defsLoaded).Set("mapDefNames", _mapDefNames)
                .Gate("defsLoaded", 100).Gate("mapDefNames", 10)
                .Note = "Core content loaded into DefDatabase.Global by the host bootstrap; every map defName came from it.";

            bool solo = _scenario == VerifyScenarios.Solo;
            r.Group("worldgen", "core-read").Set("worldTiles", _worldTiles).Set("factions", _factions)
                .Set("rivalCivilizations", _civilizations).Set("settlementsAtStart", _settlementsAtStart)
                .Gate("worldTiles", 1).Gate("factions", solo ? 1 : 2).Gate("settlementsAtStart", 1)
                .Note = "Tiles and factions read from Find.World and Find.FactionManager, read-only (not on the seam). "
                    + (solo
                        ? "The solo start makes only the player's faction: rival-faction generation is judged in the populated scenario."
                        : "Populated: rival civilizations generated at time zero (rivalCivilizations from the diplomacy view).");

            r.Group("mapgen", "seam").Set("terrainTypes", _terrainTypes).Set("thingsAtStart", _thingsAtStart).Set("plantsAtStart", _plantsAtStart)
                .Gate("terrainTypes", 2).Gate("thingsAtStart", 100).Gate("plantsAtStart", 10);

            r.Group("mapcore", "seam").Set("thingsSpawned", _spawned).Set("thingsDespawned", _despawned).Set("chunkVersionBumps", _chunkBumps)
                .Set("deltasConsumed", _deltas).Set("deltaChangedChunks", _deltaChunks).Set("deltaResyncs", _deltaResyncs)
                .Gate("thingsSpawned", 10).Gate("thingsDespawned", 10).Gate("chunkVersionBumps", 1).Gate("deltaChangedChunks", 1);

            r.Group("pawngen", "seam").Set("citizensAtStart", _citizensAtStart).Set("citizensFullyGenerated", _citizensFullyGenerated).Set("newPawnsOnMap", _newPawns)
                .Gate("citizensFullyGenerated", 1).Gate("newPawnsOnMap", 1)
                .Note = "Fully generated: skills and a childhood backstory on the citizen view. New pawns: ids first seen on the map after the start (visitors, raiders, animals, newborns).";

            r.Group("simcore", "seam").Set("ticksRun", ticksRun).Set("ticksTarget", target).Set("saveLoadRoundTripEqual", _roundTripEqual)
                .Set("saveBytes", _saveBytes).Set("saveDiffLines", _saveDiffLines).Set("ticksAfterLoad", _ticksAfterLoad)
                .Gate("ticksRun", target).Gate("saveLoadRoundTripEqual", 1).Gate("ticksAfterLoad", TicksPerHour)
                .Note = "Round trip: SimHarness.SaveGame, LoadGame, SaveGame again; the two files must be byte-identical, then the loaded game ticks an hour."
                    + (_saveDiff.Length > 0 ? " Differing elements: " + _saveDiff : "");

            VerifyGroup needs = r.Group("needs", "seam").Set("needLevelChanges", _needChanges).Set("distinctNeeds", _needDefs.Count)
                .Set("mentalStatesSeen", _mentalStates.Count)
                .Gate("needLevelChanges", 100).Gate("distinctNeeds", 3);
            needs.Note = _mentalStates.Count > 0 ? "Mental states: " + string.Join(", ", _mentalStates.OrderBy(x => x, StringComparer.Ordinal)) : "";

            VerifyGroup health = r.Group("health", "seam").Set("hediffsAdded", _hediffs.Added).Set("hediffsTended", _hediffs.Tended)
                .Gate("hediffsAdded", 1).Gate("hediffsTended", 1);
            foreach (KeyValuePair<string, long> kv in _hediffs.AddedByDef) health.Set("added." + kv.Key, kv.Value);

            VerifyGroup work = r.Group("work", "seam").Set("workJobsEnded", _jobs.EndedOf(WorkJobs))
                .Set("distinctWorkJobsEnded", WorkJobs.Count(j => _jobs.EndedOf(j) > 0)).Set("skillLevelUps", _skillUps)
                .Gate("workJobsEnded", 50).Gate("distinctWorkJobsEnded", 4).Gate("skillLevelUps", 1);
            foreach (KeyValuePair<string, long> kv in _jobs.Ended) work.Set("ended." + kv.Key, kv.Value);
            work.Note = "Jobs ended: a citizen's job changed between per-frame samples (at most " + TicksPerFrame + " ticks apart); a lower bound.";

            r.Group("ai", "seam").Set("jobsEnded", _jobs.TotalEnded).Set("distinctJobsSeen", _jobs.Seen.Count).Set("movingPawnSamples", _movingSamples)
                .Gate("jobsEnded", 100).Gate("distinctJobsSeen", 6).Gate("movingPawnSamples", 1);

            VerifyGroup director = r.Group("director", "seam").Set("incidentsFired", _incidentsTotal).Gate("incidentsFired", 1);
            foreach (KeyValuePair<string, long> kv in _incidents) director.Set("incident." + kv.Key, kv.Value);

            long injuries = InjuryHediffs.Sum(h => _hediffs.AddedByDef.TryGetValue(h, out long n) ? n : 0);
            long attacks = _jobs.EndedOf(AttackJobs);
            r.Group("combat", "seam").Set("hostileIncidents", _threats).Set("raids", _raids).Set("attackJobsEnded", attacks)
                .Set("injuryHediffsAdded", injuries).Set("pawnsDowned", _downed.Count).Set("injuryDeaths", _injuryDeaths)
                .Set("combatEvidence", attacks + injuries + _injuryDeaths)
                .Gate("hostileIncidents", 1).Gate("combatEvidence", 1)
                .Note = "hostileIncidents = raids + maddened-beast packs from the chronicle. combatEvidence = attack jobs ended + injury hediffs "
                    + "added to citizens + deaths by injury. A raid needs a hostile faction, which a solo start does not have.";

            if (_raids == 0)
            {
                r.Find("director").Note = solo
                    ? "No raid: the solo start has no faction to raid from."
                    : "No raid fired within the window.";
            }

            r.Group("crafting", "seam").Set("craftJobsEnded", _jobs.EndedOf(CraftJobs)).Set("mealsAppeared", _mealsAppeared)
                .Gate("craftJobsEnded", 1);

            r.Group("research", "seam+command").Set("researchProgressSteps", _researchSteps).Set("projectsSetByCommand", _researchSet)
                .Set("projectsFinished", Math.Max(0, _researchFinished))
                .Gate("researchProgressSteps", 1);

            r.Group("economy", "seam+command").Set("traderVisits", _traderVisits.Count).Set("tradesDone", _trades).Set("goodwillChanges", _goodwillChanges)
                .Set("traderIncidents", _incidents.Where(kv => kv.Key.IndexOf("Trader", StringComparison.OrdinalIgnoreCase) >= 0).Sum(kv => kv.Value))
                .Set("nonHostileCivilizationsMax", _nonHostileMax).Set("hostileCivilizationsMax", _hostileMax)
                .Gate("traderVisits", 1).Gate("tradesDone", 1)
                .Note = solo
                    ? "Not judged in solo (VerifyScenarios.AppliesIn): a caravan comes only from a non-hostile faction with trader kinds "
                      + "(IncidentWorker_TraderCaravanArrival), and the solo start has none until a rival emerges (simworld-spec 5b.4)."
                    : "Populated: one trade per caravan on our tile, sell one unit if the trader can pay, else buy the cheapest.";

            r.Group("building", "seam+command").Set("buildingsCompleted", _buildingsCompleted).Set("blueprintsSeen", _blueprintsSeen)
                .Set("framesSeen", _framesSeen).Set("blueprintsPlacedByCommand", _blueprintsPlaced).Set("growingZonesByCommand", _zonesMarked)
                .Set("mapCommandRefusals", _mapRefused)
                .Gate("buildingsCompleted", 1).Gate("blueprintsPlacedByCommand", 1);

            r.Group("social", "core-read").Set("opinionChanges", _opinionChanges).Gate("opinionChanges", 1)
                .Note = "Opinions are not on the seam; read with SocialUtility.OpinionOf, read-only.";

            // Whether a quest is offered at all is the storyteller's roll (GiveQuest is 5 of 80 on a RandomMain
            // firing; about one 61-day solo run in three offers none, core docs/host/verify-quest-gate.md), and the
            // core suite proves it can (DirectorTests, QuestTests). What the host owns is the path from an offered
            // letter to an accepted quest, so that is the gate: every quest letter offered is accepted through
            // GodCommands.ResolveLetterChoice, as the Letters screen does. None offered: not exercised, not failed.
            VerifyGroup quests = r.Group("quests", "seam+command").Set("questLettersOffered", _questLetters.Count)
                .Set("questsAcceptedByCommand", _questsAccepted)
                .Set("questsClosedByCore", _questsClosed.Count)
                .Set("questsClosedWithReason", _questsClosedWithReason)
                .Set("questsWithoutAccept", _questsWithoutAccept.Count);
            if (_questLetters.Count == 0)
            {
                quests.MarkNotExercised("No quest letter was offered in this run: the storyteller's GiveQuest pick did not come up "
                    + "(about one 61-day solo run in three, core docs/host/verify-quest-gate.md). Information, not a failure.");
            }
            else
            {
                // Every letter is either accepted through the command or closed by the core with a reason the player
                // reads; a closed answer with no reason, or an open one the command refused, fails.
                quests.Gate("questLettersOffered", 1)
                    .Gate("questsAcceptedByCommand", _questLetters.Count - _questsClosed.Count - _questsWithoutAccept.Count)
                    .Gate("questsClosedWithReason", _questsClosed.Count);
                quests.Note = "Every offered quest letter must be accepted through GodCommands.ResolveLetterChoice (its accept found by "
                    + "AcceptsQuest, not by label), unless the core closes it with a reason (a ransom or price the stores cannot cover). "
                    + "Closed accepts and quest letters with no accept answer are logged; questsWithoutAccept should be 0.";
            }

            r.Group("demography", "seam").Set("births", _births).Set("deaths", _deaths).Set("households", _households.Count)
                .Gate("births", 1)
                .Note = "Deaths are information, not a gate (core verdict 2026-12-07): a healthy solo town without raids often "
                + "loses nobody in 61 days; the death path is covered by the core suite and by the populated run's chronicle.";
            VerifyGroup demo = r.Find("demography");
            foreach (KeyValuePair<string, long> kv in _deathsByCause) demo.Set("deaths." + kv.Key, kv.Value);

            r.Group("settlements", "seam").Set("settlementsFounded", _settlementsFounded).Set("storedUnitChanges", _storedUnitChanges)
                .Gate("settlementsFounded", 1).Gate("storedUnitChanges", 1)
                .Note = "Founded at game start. Emergence of new settlements is checked yearly with a 50-60 year MTB, so none is expected in a run of days.";

            r.Group("stats", "core-read").Set("statEvaluations", _statEvals).Set("statValueChanges", _statChanges)
                .Gate("statEvaluations", 1).Gate("statValueChanges", 1)
                .Note = "MoveSpeed and WorkSpeedGlobal per living citizen each hour through GetStatValue, read-only; the seam carries no stat.";

            r.Group("god", "command").Set("edictsIssued", _edictsIssued).Set("edictsRescinded", _edictsRescinded)
                .Set("godCommandsDone", _godDone).Set("godCommandsRefused", _godRefused)
                .Gate("edictsIssued", 1).Gate("edictsRescinded", 1)
                .Note = _edictIssued != null ? "Edict: " + _edictIssued : "No edict was available to issue.";

            r.Group("offices", "seam").Set("officesHeldMax", _officesHeldMax).Set("officeDefsSeen", _officeDefs.Count)
                .Gate("officesHeldMax", 1);

            VerifyGroup weather = r.Group("weather", "core-read").Set("weatherChanges", _weatherChanges).Set("weatherDefsSeen", _weatherSeen.Count)
                .Gate("weatherChanges", 1);
            weather.Note = "Weather is not on the seam; read from the open map's WeatherManager, read-only, hourly. Seen: "
                + string.Join(", ", _weatherSeen.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key + " " + kv.Value + "h"));

            r.Group("conditions", "seam").Set("conditionsStarted", _conditions.Count).Gate("conditionsStarted", 1)
                .Note = string.Join(", ", _conditions.OrderBy(x => x, StringComparer.Ordinal));

            r.Run("hourSamples", _hourSamples.ToString(CultureInfo.InvariantCulture));
        }

        private static void Bump(Dictionary<string, long> map, string key) => map[key] = (map.TryGetValue(key, out long n) ? n : 0) + 1;
    }
}
