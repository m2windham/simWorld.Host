using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

using SimWorld.Defs;
using SimWorld.God.View;
using SimWorld.Scenario;
using SimWorld.Sim;

using SimWorldHost.UI;
using UnityEngine;
using UnityEngine.UI;

using Debug = UnityEngine.Debug;

namespace SimWorldHost
{
    /// <summary>
    /// The host's tick pacing, and nothing else: whether the host is asking for ticks and how many per real
    /// second. Neither is simulation state. The time controls hold only this, so they cannot reach the
    /// simulation by construction.
    /// </summary>
    public interface ITickPacer
    {
        bool Paused { get; set; }
        float TicksPerSecond { get; set; }
    }

    /// <summary>
    /// Gives the renderer something to render. The retired <c>GodViewBootstrap</c> deliberately never started a
    /// game — it reads the "nothing founded yet" state honestly rather than faking a save — which is right
    /// for the god view and leaves <see cref="MapRenderer"/> with no map at all. This starts one: found a
    /// civilization, open its settlement through <c>God/View</c>, then drive the tick loop.
    ///
    /// <para/><b>The settlement is opened by tile through the seam, not by reaching into the world.</b> The
    /// core's own integration test walks <c>game.World.worldObjects.OfType&lt;Settlement&gt;()</c> because it
    /// is inside the core; a host that did the same would be holding a live object the seam exists to keep
    /// away from it. <see cref="GodViewSnapshot.Settlements"/> carries the tile, and
    /// <see cref="GodCommands.OpenSettlement"/> takes one, so the whole path is defNames and integers.
    ///
    /// <para/><b>Starting a game is the one thing that is not a View call</b>, because there is no seam for
    /// it and a god cannot open a settlement in a world nobody generated. That is bootstrap, the same
    /// category as <see cref="CoreContentBootstrap"/>, and it is confined to this file.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SimHarness : MonoBehaviour, ITickPacer
    {
        [Header("New game")] // not player text: an Inspector heading
        [SerializeField] private string _seed = "simworld-host";
        [SerializeField] private int _bandSize = 20;
        [SerializeField] private int _worldSubdivisions = 3;

        /// <summary>The shipped game starts solo: the player alone, rivals emerging over decades (simworld-spec
        /// §5b.4). False generates rival civilizations at time zero, as the core bench's <c>--solo false</c>.</summary>
        [SerializeField] private bool _soloStart = true;
        [SerializeField] private bool _startOnAwake = true;

        [Header("Tick pacing")] // not player text: an Inspector heading
        [SerializeField] private bool _paused;
        [SerializeField] private float _ticksPerSecond = 30f;

        /// <summary>
        /// Ticks per frame are capped so a slow tick cannot spiral. Without it, a frame that overran its
        /// budget would ask for more ticks next frame, which overruns further — the editor stops responding
        /// and it looks like a hang rather than a game running behind. This is the floor of the cap; a high
        /// speed raises it (<see cref="TickPacing.CapFor"/>), and <see cref="_frameBudgetMs"/> is what actually
        /// holds the frame rate.
        /// </summary>
        [SerializeField] private int _maxTicksPerFrame = 8;

        /// <summary>
        /// Real milliseconds a frame may spend ticking (<see cref="TickPacing.Run"/>). When the simulation
        /// cannot run the speed asked for inside it, the game runs slower instead of the frame rate dropping,
        /// so the UI stays responsive. 0 turns it off.
        /// </summary>
        [SerializeField] private float _frameBudgetMs = 12f;

        [Header("Optional status readout")] // not player text: an Inspector heading
        [SerializeField] private Text _status;

        private float _tickCredit;
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private Func<double> _nowMs;
        private Action _tick;
        private float _achieved;

        /// <summary>True once a world exists and a settlement has been opened.</summary>
        public bool Running { get; private set; }

        /// <summary>The tile whose interior is open, or -1.</summary>
        public int OpenTile { get; private set; } = -1;

        /// <summary>Plain words for what the harness did or could not do.</summary>
        public string Status
        {
            get => _statusText ?? Strings.Get("harness.notStarted");
            private set => _statusText = value;
        }

        private string _statusText;

        /// <summary>Pause or resume the tick loop without tearing the world down.</summary>
        public bool Paused
        {
            get { return _paused; }
            set { _paused = value; }
        }

        /// <summary>
        /// How many ticks the host asks for per real second. This is the host's pacing, not simulation
        /// state: a tick is the same tick at any rate, so changing it is how fast the player watches, never
        /// what happens. Still capped per frame by <c>_maxTicksPerFrame</c>.
        /// </summary>
        public float TicksPerSecond
        {
            get { return _ticksPerSecond; }
            set { _ticksPerSecond = Mathf.Max(0f, value); }
        }

        /// <summary>The per-frame tick cap (host pacing, like <see cref="TicksPerSecond"/>). The verify mode
        /// (<see cref="Verify.VerifyRunner"/>) raises it so a run of days finishes in minutes.</summary>
        public int MaxTicksPerFrame
        {
            get { return _maxTicksPerFrame; }
            set { _maxTicksPerFrame = Mathf.Max(1, value); }
        }

        /// <summary>Real milliseconds a frame may spend ticking; see <c>_frameBudgetMs</c>.</summary>
        public float FrameBudgetMs
        {
            get { return _frameBudgetMs; }
            set { _frameBudgetMs = Mathf.Max(0f, value); }
        }

        /// <summary>Ticks per real second actually run lately (smoothed): below <see cref="TicksPerSecond"/>
        /// when the simulation cannot keep up. Host pacing, read for the time controls.</summary>
        public float AchievedTicksPerSecond => _achieved;

        /// <summary>Ticks run in the last frame, and the real milliseconds they took (host pacing, for the speed
        /// probe and the frame-cost reports: the rest of the frame is the host's own work).</summary>
        public int LastFrameTicks { get; private set; }

        public float LastFrameTickMs { get; private set; }

        /// <summary>The new-game seed string this harness starts from. Read only when a game starts: it is
        /// what <c>Game.NewGame</c> is given, never a value inside a running world.</summary>
        public string Seed
        {
            get { return _seed; }
            set { _seed = value; }
        }

        /// <summary>The founding band size this harness starts with.</summary>
        public int BandSize => _bandSize;

        /// <summary>Whether the next <see cref="StartGame"/> starts solo (the shipped default) or in a world
        /// already holding rival civilizations. Read only when a game starts.</summary>
        public bool SoloStart
        {
            get { return _soloStart; }
            set { _soloStart = value; }
        }

        /// <summary>
        /// Writes the running game to <paramref name="path"/> through the core's own persistence,
        /// <see cref="Scribe.SaveToFile{T}"/> with the root label <c>"game"</c>, which is the path
        /// <see cref="Game.AutosaveDue"/>'s doc tells a host to take ("writing files is the host's business,
        /// not the core's"). Bootstrap, like <see cref="StartGame"/>: there is no View seam for it.
        /// Called between ticks (UI input runs in <c>Update</c> on the same thread), never inside one.
        /// The outcome is left in <see cref="Status"/>.
        /// </summary>
        public bool SaveGame(string path)
        {
            Game game = Find.CurrentGame;
            if (game == null)
            {
                Status = Strings.Get("harness.nothingToSave");
                return false;
            }

            // The core writes the file aside and swaps it in whole (core safe saves, 2026-12-27), so a failed save leaves
            // the slot's previous save as it was. Any exception is caught: a save that throws must not take the game
            // down with it.
            try
            {
                Scribe.SaveToFile(game, "game", path);
            }
            catch (Exception e)
            {
                Status = Strings.Format("harness.saveFailed", e.Message);
                if (e is ScribeException || e is IOException || e is UnauthorizedAccessException) Debug.LogWarning("[SimHarness] " + Status); // not player text: a log line
                else Debug.LogException(e);
                return false;
            }

            _savedAtTick = CurrentTick;
            Status = Strings.Format("harness.saved", path);
            Debug.Log("[SimHarness] " + Status); // not player text: a log line
            return true;
        }

        // ---- unsaved progress ----

        private int _savedAtTick = int.MinValue;

        private static int CurrentTick => Find.CurrentGame != null && Find.TickManager != null ? Find.TickManager.TicksGame : 0;

        /// <summary>
        /// Whether the running game has moved on since it was last saved, loaded or started: the clock has run since.
        /// An autosave counts as a save. What the quit and exit-to-title prompt asks about (<c>UI/SessionFlow.cs</c>).
        /// </summary>
        public bool HasUnsavedProgress => Running && Find.CurrentGame != null && CurrentTick != _savedAtTick;

        /// <summary>Marks the running game as saved at this tick, as a save does (for a test).</summary>
        public void MarkSaved() => _savedAtTick = CurrentTick;

        // ---- a tick that throws ----

        /// <summary>
        /// Raised when a tick throws out of the simulation, after it is logged and put in <see cref="HostFaults"/>. The
        /// shell pauses the clock and shows the error notice. With nobody listening the harness pauses itself, so a
        /// tick that throws every time cannot spin the frame on the same exception unseen.
        /// </summary>
        public event Action<Exception> TickFaulted;

        /// <summary>
        /// Replaces the running game with the one saved at <paramref name="path"/>, through
        /// <see cref="Scribe.Load{T}(string,string,out IReadOnlyList{string},DefDatabase)"/>, which makes the
        /// loaded game current itself (<see cref="Game.ExposeData"/>). The god's focus is part of the save,
        /// so the map view follows the loaded focus with no host-side memory of it. Non-fatal problems the
        /// loader collected are reported in <see cref="Status"/> as the loader wrote them.
        ///
        /// <para/><b>A failed load puts the previous game back.</b> <c>Game.ExposeData</c> makes the
        /// half-loaded game current before anything inside it can fail, so a bad file would otherwise leave
        /// the host ticking a broken world. The file is untrusted input, hence the broad catch.
        /// </summary>
        public bool LoadGame(string path)
        {
            if (!File.Exists(path))
            {
                Status = Strings.Format("harness.noSave", path);
                return false;
            }

            Game previous = Find.CurrentGame;
            IReadOnlyList<string> errors;
            try
            {
                Scribe.Load<Game>(File.ReadAllText(path), "game", out errors, DefDatabase.Global);
            }
            catch (Exception e)
            {
                Find.CurrentGame = previous;
                Status = Strings.Format("harness.loadFailed", e.Message);
                Debug.LogWarning("[SimHarness] " + Status); // not player text: a log line
                return false;
            }

            int? focus = GodViewSnapshot.Capture().FocusedSettlementTile;
            OpenTile = focus ?? -1;
            Running = true;
            _tickCredit = 0f;
            _savedAtTick = CurrentTick;

            Status = errors.Count == 0
                ? Strings.Format("harness.loaded", path)
                : Strings.Format(errors.Count == 1 ? "harness.loadedProblems.one" : "harness.loadedProblems.many", path, errors.Count, errors[0]);
            Debug.Log("[SimHarness] " + Status); // not player text: a log line
            HookAutosave();
            return true;
        }

        private void Awake()
        {
            CoreContentBootstrap.EnsureLoaded();
            AutosaveOn = !IsMeasuredRun(Environment.GetCommandLineArgs());
            if (_startOnAwake) StartGame();
        }

        // ---- autosave ----

        /// <summary>How many rotating autosave files there are, beside the menu's own slots.</summary>
        public const int AutosaveCount = 2;

        /// <summary>How often the core is asked to call for an autosave: one game day. A host setting
        /// (<see cref="Game.AutosaveIntervalTicks"/> is not saved).</summary>
        public const int AutosaveIntervalTicks = GenDate.TicksPerDay;

        /// <summary>
        /// The least real time between two autosaves. A game day is 20 real seconds at the fastest speed, and a save
        /// of a grown town is about 7 MB and a tenth of a second of the main thread, so a call that comes sooner
        /// waits until this much has passed since the last write (or the game's start or load). Playtest 4 saw 119
        /// autosaves in 72 minutes.
        /// </summary>
        public const float AutosaveMinRealSeconds = 300f;

        private Game _autosaveHooked;
        private bool _autosaveDue;
        private float _lastAutosaveAt;

        /// <summary>Whether a pending autosave call is written now: the core has called for one and
        /// <see cref="AutosaveMinRealSeconds"/> have passed since the last write.</summary>
        public static bool AutosaveReady(bool due, float now, float lastWrite) =>
            due && now - lastWrite >= AutosaveMinRealSeconds;

        /// <summary>Whether <see cref="Game.AutosaveDue"/> writes an autosave. Off for the verify and frame-cost
        /// runs, whose timings and disk must not include one.</summary>
        public bool AutosaveOn { get; set; } = true;

        /// <summary>The folder the autosaves go in; the player's data folder unless a test gives its own.</summary>
        public string AutosaveFolder { get; set; }

        /// <summary>Autosave <paramref name="index"/>'s file (0-based).</summary>
        public string AutosavePath(int index) =>
            Path.Combine(AutosaveFolder ?? Application.persistentDataPath,
                "simworld-autosave-" + (index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) + ".xml");

        /// <summary>Whether this process is a verify or frame-cost run (<c>-verify</c>, <c>-framecost*</c>).</summary>
        public static bool IsMeasuredRun(string[] args)
        {
            if (args == null) return false;
            foreach (string a in args)
            {
                if (a == "-verify" || a.StartsWith("-framecost", StringComparison.Ordinal)) return true;
            }
            return false;
        }

        /// <summary>The autosave to write next: the first that has never been written, else the oldest.
        /// <paramref name="writtenAt"/> holds each one's last write, null for none.</summary>
        public static int NextAutosave(IReadOnlyList<DateTime?> writtenAt)
        {
            int oldest = 0;
            for (int i = 0; i < writtenAt.Count; i++)
            {
                if (!writtenAt[i].HasValue) return i;
                if (writtenAt[i].Value < writtenAt[oldest].Value) oldest = i;
            }
            return oldest;
        }

        /// <summary>Listens to the running game's <see cref="Game.AutosaveDue"/>, and to no other game's.</summary>
        private void HookAutosave()
        {
            Game game = Find.CurrentGame;
            if (ReferenceEquals(game, _autosaveHooked)) return;
            if (_autosaveHooked != null) _autosaveHooked.AutosaveDue -= OnAutosaveDue;
            _autosaveHooked = game;
            _autosaveDue = false;
            _lastAutosaveAt = Time.unscaledTime;
            if (game == null) return;
            game.AutosaveIntervalTicks = AutosaveIntervalTicks;
            game.AutosaveDue += OnAutosaveDue;
        }

        /// <summary>Whether the core has called for an autosave that this frame's end will write.</summary>
        public bool AutosavePending => _autosaveDue;

        /// <summary>Whether the running game's autosave call reaches this harness.</summary>
        public bool AutosaveHooked => _autosaveHooked != null && ReferenceEquals(_autosaveHooked, Find.CurrentGame);

        // Called inside a tick: only noted here, and written once the frame's ticks are done.
        private void OnAutosaveDue(Game game) => _autosaveDue = AutosaveOn;

        /// <summary>
        /// Writes the running game to the next autosave (<see cref="NextAutosave"/>), with no question asked.
        /// Between ticks, as <see cref="SaveGame"/> always is. Returns the path written, or null.
        /// </summary>
        public string WriteAutosave()
        {
            var at = new DateTime?[AutosaveCount];
            for (int i = 0; i < AutosaveCount; i++)
            {
                string path = AutosavePath(i);
                at[i] = File.Exists(path) ? File.GetLastWriteTimeUtc(path) : (DateTime?)null;
            }
            string target = AutosavePath(NextAutosave(at));
            string status = Status;
            bool ok = SaveGame(target);
            Status = status; // the menu's report stays the player's own last action
            return ok ? target : null;
        }

        /// <summary>
        /// Ends the game this harness started. The core keeps the running game in a static
        /// (<see cref="Find.CurrentGame"/>), and leaving play mode destroys the scene but does not reload the
        /// domain, so without this the Editor went on holding a world nobody was ticking: every seam read in
        /// edit mode, the EditMode tests included, saw a settlement that was no longer on screen.
        /// <see cref="Find.Reset"/> is the core's own way to drop it. Bootstrap, like <see cref="StartGame"/>.
        /// </summary>
        private void OnDestroy()
        {
            if (_autosaveHooked != null) _autosaveHooked.AutosaveDue -= OnAutosaveDue;
            _autosaveHooked = null;
            Find.Reset();
        }

        [ContextMenu("Start game")] // not player text: an Editor menu item
        public void StartGame()
        {
            var watch = Stopwatch.StartNew();

            // World generation and founding are seconds of main-thread work on a 200x200 interior. Say so
            // in the log rather than let a one-off freeze read as the crash this project has already spent
            // an evening chasing.
            Debug.Log("[SimHarness] Generating world and founding a settlement — this blocks for a few seconds."); // not player text: a log line

            // Map ids come from a process-wide counter that neither Game.NewGame nor Find.Reset rewinds, and a
            // map's id seeds its wild plant and animal spawners. Without this a second new game in one process
            // (the menu's New game, or a test after another) grew a different settlement from the same seed.
            // A loaded game is unaffected: its maps take their ids from the save.
            SimWorld.Map.Map.ResetMapIdCounter();
            Game.NewGame(
                ScenarioDefOf.TribalStart.scenario,
                _seed,
                subdivisionOverride: _worldSubdivisions,
                soloStart: _soloStart,
                bandSize: _bandSize);

            long worldMs = watch.ElapsedMilliseconds;

            GodViewSnapshot god = GodViewSnapshot.Capture();
            if (god.Settlements.Count == 0)
            {
                Running = false;
                Status = Strings.Get("harness.noSettlement");
                Debug.LogWarning("[SimHarness] " + Status); // not player text: a log line
                return;
            }

            // The founding settlement is the one NewGame focuses. Not Settlements[0]: the list is every settlement
            // in the world, and in a populated world generation places rivals before the player is founded.
            int tile = god.FocusedSettlementTile ?? god.Settlements[0].Tile;
            SettlementSummary home = god.Settlements.First(s => s.Tile == tile);
            GodCommandResult opened = GodCommands.OpenSettlement(tile);
            if (opened.Outcome != GodCommandOutcome.Done)
            {
                Running = false;
                // Status is shown to the player (the game menu's report): plain words, no world-tile number.
                Status = Strings.Format("harness.couldNotOpen", home.Name, opened.Reason);
                Debug.LogWarning($"[SimHarness] {Status} (tile {tile})"); // not player text: a log line
                return;
            }

            OpenTile = tile;
            Running = true;
            _tickCredit = 0f;
            _savedAtTick = CurrentTick;
            HookAutosave();
            Status = Strings.Format("harness.founded", home.Name);
            Debug.Log($"[SimHarness] {Status} Tile {tile}. World {worldMs} ms, interior {watch.ElapsedMilliseconds - worldMs} ms."); // not player text: a log line
        }

        private void Update()
        {
            if (_status != null) _status.text = Status;
            float dt = Time.unscaledDeltaTime;
            LastFrameTicks = 0;
            LastFrameTickMs = 0f;
            if (!Running || _paused || _ticksPerSecond <= 0f)
            {
                _achieved = 0f;
                return;
            }

            int cap = TickPacing.CapFor(_ticksPerSecond, _maxTicksPerFrame);
            int ticks = TickPacing.Plan(ref _tickCredit, dt, _ticksPerSecond, cap);
            int done = 0;
            TickManager tm = Find.TickManager;
            if (ticks > 0 && tm != null)
            {
                _nowMs ??= () => _clock.Elapsed.TotalMilliseconds;
                if (_tick == null || !ReferenceEquals(_tickTarget, tm))
                {
                    _tickTarget = tm;
                    _tick = tm.DoSingleTick;
                }
                double start = _nowMs();
                try
                {
                    done = TickPacing.Run(ticks, TickPacing.BudgetFor(_ticksPerSecond, _frameBudgetMs), _nowMs, _tick);
                }
                catch (Exception e)
                {
                    // Before this the exception left Update every frame: the clock stopped and nothing said why.
                    _tickCredit = 0f;
                    HostFaults.Add(tm.TicksGame, "Simulation", e.GetType().Name + ": " + e.Message);
                    Debug.LogException(e);
                    if (TickFaulted != null) TickFaulted(e);
                    else _paused = true;
                }
                LastFrameTicks = done;
                LastFrameTickMs = (float)(_nowMs() - start);
            }
            if (AutosaveReady(_autosaveDue, Time.unscaledTime, _lastAutosaveAt))
            {
                _autosaveDue = false;
                _lastAutosaveAt = Time.unscaledTime;
                WriteAutosave();
            }

            // Smoothed over about a second, so the readout says how fast the game is really going.
            if (dt > 0f) _achieved = Mathf.Lerp(_achieved, done / dt, Mathf.Clamp01(dt * 2f));
        }

        private TickManager _tickTarget;

        /// <summary>
        /// The calendar date and hour of a past game tick (a letter's arrival, a chronicle entry), in the form
        /// <see cref="GodViewSnapshot.DateTimeLabel"/> gives for now: the core's own
        /// <see cref="GenDate.DateFullStringAt"/> on the absolute tick, at longitude 0 and the town's latitude
        /// (<see cref="GodViewSnapshot.CalendarLatitude"/>: south of the tropics the quarter names shift with the
        /// seasons), as the snapshot does.
        /// The seam hands out game ticks but not the game's start on the calendar, so the harness, the one
        /// host class that holds the tick manager, adds it. Null with no game running.
        /// </summary>
        public static string DateTimeLabelAt(int ticksGame)
        {
            TickManager tm = Find.CurrentGame != null ? Find.TickManager : null;
            return tm == null ? null : GenDate.DateFullStringAt(tm.GameStartAbsTick + (long)ticksGame, 0f, GodViewSnapshot.CalendarLatitude());
        }

        /// <summary>As <see cref="DateTimeLabelAt"/>, short: "15 Frosttide, 18h", the form
        /// <see cref="GodViewSnapshot.DateShortLabel"/> gives for now (<see cref="GenDate.DateShortStringAt"/>).
        /// Null with no game running.</summary>
        public static string DateShortLabelAt(int ticksGame)
        {
            TickManager tm = Find.CurrentGame != null ? Find.TickManager : null;
            return tm == null ? null : GenDate.DateShortStringAt(tm.GameStartAbsTick + (long)ticksGame, 0f, GodViewSnapshot.CalendarLatitude());
        }

        /// <summary>Which season of the calendar a past game tick falls in, as a running count of quadrums from the
        /// calendar's start, on the same absolute tick and longitude as <see cref="DateShortLabelAt"/>, so two letters
        /// whose dates name the same season count as one. Null with no game running.</summary>
        public static int? SeasonIndexAt(int ticksGame)
        {
            TickManager tm = Find.CurrentGame != null ? Find.TickManager : null;
            if (tm == null) return null;
            long abs = tm.GameStartAbsTick + (long)ticksGame;
            long q = abs >= 0 ? abs / GenDate.TicksPerQuadrum : (abs - GenDate.TicksPerQuadrum + 1) / GenDate.TicksPerQuadrum;
            return (int)q;
        }
    }
}
