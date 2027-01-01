using SimWorld.God.View;
using SimWorld.Map.View;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TMPro;

namespace SimWorldHost.UI
{
    /// <summary>
    /// Builds the settlement-register UI in code, at runtime, so it needs no scene edit: one overlay canvas,
    /// the <see cref="SettlementStatusBar"/> across the top and the <see cref="StyledEdictPanel"/> down the
    /// right, above <see cref="BuildPanel"/> in one column. Belongs on the scene's <c>GodView</c> GameObject.
    ///
    /// <para/><b>One capture per refresh, handed to every panel.</b> The shell captures once and the panels draw
    /// that one value, so no two show different ticks.
    ///
    /// <para/><b>The scene's own UI is gone.</b> The legacy label and edict rows (the scene's <c>Canvas</c>,
    /// <c>GodViewBootstrap</c> and <c>EdictPanel</c>) were removed from the scene in the Editor on 2026-12-06. On
    /// <c>Awake</c> the shell still deactivates any other screen-space root canvas, so a stray one cannot draw under it.
    ///
    /// <para/><b>The map first (B3 "Nightwatch", 2026-12-06).</b> No panel is open all the time. Across the top,
    /// <see cref="SettlementStatusBar"/>'s cards: the settlement badge with its era ring and the four figures at the
    /// left, the date and <see cref="TimeControls"/> (Space, 1-5) at the right, beside the Edicts and Menu buttons.
    /// Under them, centred, the <see cref="DecisionChip"/> card while a decision waits; down the right edge the
    /// <see cref="AlertsStrip"/> chips. At the foot, centred, the dock (<see cref="RegisterTabs"/>): People, Build,
    /// Work, Research, Letters, Realm, Chronicle, each opening its page in the <see cref="RegisterWindow"/> or, for
    /// Build, the build column (<see cref="BuildPanel"/> under the edicts drawer). Bottom left, <see cref="NeedsYou"/>;
    /// bottom right, the <see cref="StockReadout"/> card with the recenter button. The <see cref="GameMenu"/> (F5
    /// save, F9 load) opens on Escape or its button, top right. A citizen clicked on the map gets the
    /// <see cref="CitizenCard"/> pinned beside them; its Full sheet is <see cref="CitizenPanel"/>.
    ///
    /// <para/><b>Selection.</b> <see cref="CellInspector"/>, bottom left, for the cell last clicked, which is published in
    /// <see cref="UiSelection.SelectedCell"/>; a click off the map or Escape clears it. With nothing selected
    /// the inspector is not on screen at all; with a cell selected it is re-read on its own, slower timer,
    /// because that read is a whole-map capture. When the map under the UI becomes another one (New game,
    /// Load, another settlement opened, a focus the simulation moved) the selection and any placement in
    /// progress are dropped: see <see cref="FollowMap"/>. Every button carries
    /// a <see cref="UiLever"/> naming the one seam call it makes. The shell owns all keyboard and map-click
    /// input so no two components disagree about a key.
    ///
    /// <para/><b>Build mode.</b> While the build panel has a mode on, map clicks
    /// are its (left places, or presses and drags a zone's rectangle and lets go; right drops a rectangle in
    /// progress, or leaves), R turns the placement, Escape leaves build
    /// mode before it clears the selection, and the cell under the mouse is handed to it every frame for
    /// <see cref="UiSelection.Pending"/>.
    ///
    /// <para/><b>Era chrome.</b> Each refresh sets the theme for the era the core reports
    /// (<see cref="UiTheme.ForEra"/>, <see cref="UiStyle.SetTheme"/>), so the chrome changes the moment an era is reached.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class UiShell : MonoBehaviour
    {
        [SerializeField] private float _refreshSeconds = 0.5f;
        [SerializeField] private float _inspectorRefreshSeconds = 2f;

        private const float Margin = 8f;

        private const float LeftColumnWidth = 300f;

        /// <summary>From the top of the screen to under the top cards, which grow with the text size
        /// (<see cref="SettlementStatusBar.Height"/>): everything hung under them moves with them (<see cref="LayTop"/>).</summary>
        private static float TopBelow => 2f * Margin + SettlementStatusBar.Height;

        // The register window starts under the badge with its path line, which it covered ("Path: ...", polish
        // 2026-12-07). Only the window: the right-hand column and cards are clear of the badge.
        private static float RegisterTop => TopBelow + SettlementStatusBar.PathLine;

        /// <summary>The dock's height, and from the bottom of the screen to over it.</summary>
        private const float DockHeight = RegisterTabs.ButtonHeight + 2f * UiStyle.Spacing;
        private const float DockAbove = 2f * Margin + DockHeight;

        /// <summary>The top-right buttons beside the clock: Edicts and Menu.</summary>
        private const float TopButtonsWidth = 76f;

        /// <summary>The alert chips end over the bottom-right corner's stock card and recenter button.</summary>
        private const float AlertsBottom = 260f;

        /// <summary>The register window's right edge, clear of the alert chips.</summary>
        // Clear of the alert chips down the right edge and of the stock card under them, the wider of the two.
        private const float RegisterRight = -2f * Margin - (AlertsStrip.ChipWidth > StockReadout.Width ? AlertsStrip.ChipWidth : StockReadout.Width);

        private Canvas _canvas;
        private SettlementStatusBar _statusBar;
        private StyledEdictPanel _edicts;
        private TimeControls _time;
        private GameMenu _menu;
        private StockReadout _stock;
        private SettlementPicker _picker;
        private CellInspector _inspector;
        private BuildPanel _build;
        private RegisterTabs _tabs;
        private RegisterWindow _register;
        private AlertsStrip _alerts;
        private CitizenPanel _citizen;
        private ResearchNotice _notice;
        private DecisionChip _decisionChip;
        private readonly DecisionWatch _decisions = new DecisionWatch();
        private readonly ThreatWatch _threats = new ThreatWatch();
        private readonly System.Collections.Generic.List<Decision> _decisionsNow = new System.Collections.Generic.List<Decision>();
        private readonly System.Collections.Generic.List<Decision> _decisionsArrived = new System.Collections.Generic.List<Decision>();
        private IsoCamera _iso;
        private GameObject _rightColumn;
        private GameObject _menuWindow;
        private GameObject _bottomRight;
        private CitizenCard _card;
        private NeedsYou _needs;
        private bool _buildOpen;
        private float _nextNeeds;
        private readonly System.Collections.Generic.Dictionary<int, Vector2Int> _pawnCells = new System.Collections.Generic.Dictionary<int, Vector2Int>();
        private Camera _camera;
        private float _nextRefresh;
        private float _nextInspectorRefresh;
        private MapViewVersions _mapVersions;
        private long _mapSession;

        public SettlementStatusBar StatusBar => _statusBar;
        public StyledEdictPanel Edicts => _edicts;
        public TimeControls TimeControls => _time;
        public GameMenu Menu => _menu;
        public StockReadout Stock => _stock;
        public SettlementPicker Picker => _picker;
        public CellInspector Inspector => _inspector;
        public BuildPanel BuildPanel => _build;
        public RegisterTabs RegisterTabs => _tabs;
        public RegisterWindow Register => _register;
        public AlertsStrip Alerts => _alerts;
        public CitizenPanel Citizen => _citizen;
        public ResearchNotice Notice => _notice;

        /// <summary>The selected citizen's card, pinned beside them on the map.</summary>
        public CitizenCard CitizenCard => _card;

        /// <summary>"Needs you", bottom left.</summary>
        public NeedsYou NeedsYou => _needs;

        /// <summary>True while the build column (the build panel and the edicts drawer) is open.</summary>
        public bool BuildOpen => _buildOpen;

        /// <summary>True while the game menu is open.</summary>
        public bool MenuOpen => _menuWindow != null && _menuWindow.activeSelf;

        /// <summary>The first-minutes card, top centre, until the player closes it.</summary>
        public FirstSteps FirstSteps => _firstSteps;

        /// <summary>The far map's marker legend, over the recenter button.</summary>
        public MarkLegend Legend => _legend;
        public DecisionChip DecisionChip => _decisionChip;
        public DecisionWatch Decisions => _decisions;

        /// <summary>How old the inspector's values may get while a cell stays selected.</summary>
        public float InspectorRefreshSeconds => _inspectorRefreshSeconds;

        private void Awake()
        {
            s_live = this;
            CoreContentBootstrap.EnsureLoaded();
            RetireSceneUi();
            // Before any screen is built, so each takes its words in the chosen language (English unless chosen).
            Strings.UseLanguage(Strings.ChosenLanguage(System.Environment.GetCommandLineArgs(),
                PlayerPrefs.GetString(Strings.LanguageKey, "en")));
            Build();
            Bind(FindAnyObjectByType<SimHarness>());

            _iso = FindAnyObjectByType<IsoCamera>();
            _camera = _iso != null ? _iso.GetComponent<Camera>() : null;
            _card.Bind((RectTransform)_canvas.transform, _camera, ShowCitizen, () => OrderCitizen());

            EnsureEventSystem();
            _measured = SimHarness.IsMeasuredRun(System.Environment.GetCommandLineArgs());
            Refresh();
            if (ShowsTitle(Application.isBatchMode, System.Environment.GetCommandLineArgs())) ShowTitle();
        }

        /// <summary>Whether play starts on the title: not in batch mode, a measured run, or with -noTitle.</summary>
        public static bool ShowsTitle(bool batch, string[] args)
        {
            if (batch || SimHarness.IsMeasuredRun(args)) return false;
            if (args != null) foreach (string a in args) if (a == "-noTitle") return false;
            return true;
        }

        /// <summary>The title over the world: the shell's own cards hidden, the world paused, the camera drifting.</summary>
        public void ShowTitle()
        {
            Build();
            _title.ShowContinue(_menu.ContinueInfo());
            _title.Show(_iso);
            _hud.alpha = 0f;
            _hud.blocksRaycasts = false;
            _menu.ShowSetupWarning(false);
            _time.Pause();
            // The backdrop is the settlement, not the player's plans over it: no zones, marks or selection.
            MapOverlays.Hidden = true;
            ClearSelection();
            UiSelection.Pending = null;
            UiSelection.PendingRect = null;
        }

        /// <summary>Leaves the title for the world now in place: paused, framed on the settlers, the cards back.</summary>
        public void CloseTitle()
        {
            if (!TitleOpen) return;
            _title.Close();
            MapOverlays.Hidden = false;
            _hud.alpha = 1f;
            _hud.blocksRaycasts = true;
            _menu.ShowSetupWarning(true);
            SetMenuOpen(false);
            _time.Pause();
            if (_iso != null) _iso.ReframeOnSettlement();
        }

        private void TitleContinue()
        {
            _menu.Continue();
            // A load that failed leaves the title up; the menu shows the harness's reason.
            if (TitleOpen) SetMenuOpen(true);
        }

        private void TitleNewWorld()
        {
            SetMenuOpen(true);
            if (!_menu.SetupOpen) _menu.OpenSetup();
        }

        private void LateUpdate() => UiCues.Flush();

        private void Update()
        {
            HandleKeys();
            _alerts.TrackPointer(Input.mousePosition);
            MakeRoomForCitizen();
            PlaceCorner();
            TrackHover();
            HandleMapClick();
            HandleDragRelease();
            Tick(Time.unscaledTime);
            ShowLegend(_iso != null ? _iso.ViewSize : 0f);
            if (_hints != null && _hints.gameObject.activeSelf != _builtPlacedOverHint) PlaceBuilt();
        }

        /// <summary>Shows the marker legend while the markers are on the map and the map is in view (with the
        /// recenter button, which hides under a register screen), and the inspector, which it would overlap at
        /// 1080p, is closed. Public for an EditMode test.</summary>
        public void ShowLegend(float viewSize)
        {
            bool show = _recenter.transform.parent.gameObject.activeSelf && !_inspector.gameObject.activeSelf
                && MarkLegend.ShowsAt(viewSize);
            if (_legend.gameObject.activeSelf != show) _legend.gameObject.SetActive(show);
        }

        /// <summary>Runs whichever refreshes are due at <paramref name="now"/> (unscaled seconds). Public so
        /// an EditMode test, where <c>Update</c> does not run, can step the shell past its timers.</summary>
        public void Tick(float now)
        {
            if (now >= _nextInspectorRefresh) RefreshInspector();
            if (now >= _nextRefresh) Refresh();
            _ceremony.Step(now);
        }

        private void OnDestroy()
        {
            if (ReferenceEquals(s_live, this)) s_live = null;
            UiStyle.TextScaleChanged -= OnTextScale;
            UiSelection.SelectedCell = null;
            UiSelection.Pending = null;
            UiSelection.PendingRect = null;
            MapOverlays.Hidden = false;
            if (_canvas != null) Destroy(_canvas.gameObject);
        }

        /// <summary>Builds the canvas and every panel. Idempotent; public so an EditMode test, where
        /// <c>Awake</c> does not run, can build the same shell.</summary>
        public void Build()
        {
            if (_canvas != null) return;
            BuildCanvas();
            LayTop();
            UiStyle.TextScaleChanged += OnTextScale;
        }

        // The text size changed: the top cards and the objective take their new heights and all that hangs under them
        // follows. A shell destroyed without OnDestroy (an EditMode test) lets go of the event here.
        private void OnTextScale()
        {
            if (this == null) { UiStyle.TextScaleChanged -= OnTextScale; return; }
            LayTop();
        }

        /// <summary>
        /// Lays out the top band for the text size in force: the top cards' height (<see cref="SettlementStatusBar.LayOut"/>),
        /// the objective's, the game menu's width and Needs-you's, and every card, column and window hung under the
        /// band (<see cref="TopBelow"/>, <see cref="RegisterTop"/>). Run at build and on every text-size change; at
        /// 100% it lays out exactly what was built. Public for an EditMode test.
        /// </summary>
        public void LayTop()
        {
            float top = TopBelow;
            var bar = (RectTransform)_statusBar.transform;
            bar.offsetMin = new Vector2(Margin, -Margin - SettlementStatusBar.Height);
            bar.offsetMax = new Vector2(-Margin, -Margin);
            _statusBar.LayOut();
            _topButtons.sizeDelta = new Vector2(TopButtonsWidth, SettlementStatusBar.Height);

            var right = (RectTransform)_rightColumn.transform;
            right.offsetMax = new Vector2(right.offsetMax.x, -top);
            var column = (RectTransform)_picker.transform.parent;
            column.anchoredPosition = new Vector2(Margin, -RegisterTop);
            var register = (RectTransform)_register.transform;
            register.offsetMax = new Vector2(register.offsetMax.x, -RegisterTop);
            var waiting = (RectTransform)_decisionChip.transform;
            waiting.anchoredPosition = new Vector2(0f, -top);
            var citizen = (RectTransform)_citizen.transform;
            citizen.offsetMax = new Vector2(citizen.offsetMax.x, -top);
            var menu = (RectTransform)_menuWindow.transform;
            menu.anchoredPosition = new Vector2(-Margin, -top);
            menu.sizeDelta = new Vector2(UiStyle.WithText(LeftColumnWidth), menu.sizeDelta.y);
            _menu.LayOut();
            var objective = (RectTransform)_objective.transform;
            objective.anchoredPosition = new Vector2(-Margin, -top);
            objective.sizeDelta = new Vector2(ObjectiveCard.Width, ObjectiveCard.Height);
            _needs.LayOut();

            _placedAlertsTop = float.NaN;
            PlaceAlerts();
            _card.TopMargin = UnderDecision();
            PlaceNotice(_register.Open != RegisterTab.None);
            _placedColumn = null;
            PlaceColumns();
            if (_release != null) _release.PlaceNotice();
        }

        private RectTransform _topButtons;
        private float _placedAlertsTop = float.NaN;

        /// <summary>Hands the pacer and the harness to the controls that need them. Null hides those controls:
        /// no harness, no path. The two are separate so a test can hand the time controls a fake pacer.</summary>
        public void Bind(ITickPacer pacer, SimHarness harness)
        {
            Build();
            _time.Bind(pacer);
            _menu.Bind(harness);
        }

        public void Bind(SimHarness harness) => Bind(harness, harness);

        /// <summary>Captures once and draws every god-view panel from that one value.</summary>
        /// <summary>The god snapshot the last <see cref="Refresh"/> took, for a component that reads the same
        /// few fields on its own clock (<see cref="EventMarkers"/>) instead of taking a capture of its own.</summary>
        public static GodViewSnapshot LatestSnapshot { get; private set; }

        public void Refresh()
        {
            _nextRefresh = Time.unscaledTime + _refreshSeconds;

            GodViewSnapshot snapshot = GodViewSnapshot.Capture();
            LatestSnapshot = snapshot;
            // Which map is under the UI, by the seam's own account. Asked as changes since the last
            // refresh, so it costs what changed rather than the whole map. Before the edicts and the era: a new game
            // or a load is not news about them (it resets what the era was last seen as).
            MapViewDelta map = MapViewSnapshot.CaptureChanges(_mapVersions);
            _mapVersions = map.Versions;
            FollowMap(map.SessionId);

            // The era's chrome, before anything is drawn in the old one.
            int eraOrder = snapshot.ContentLoaded && snapshot.Era != null ? snapshot.Era.CurrentEraOrder : -1;
            UiTheme theme = UiTheme.ForEra(eraOrder);
            if (EraCeremony.Celebrates(_eraOrderSeen, eraOrder))
            {
                // An era reached in this game: the camera eases to the settlement, the chrome crossfades (UX 4.4).
                _ceremony.Begin(theme != UiStyle.Theme ? theme : null, _canvas.transform, _hud, _iso, Time.unscaledTime, _tabs.ShowOpen);
            }
            else if (theme != UiStyle.Theme && !_ceremony.Running)
            {
                UiStyle.SetTheme(theme, _canvas.transform);
                _tabs.ShowOpen();
            }
            if (eraOrder >= 0) _eraOrderSeen = eraOrder;
            _statusBar.Render(snapshot);
            // Where everyone stands, for the citizen card and Needs-you's Go: pawns come whole in every delta.
            _pawnCells.Clear();
            if (map.Pawns != null) foreach (PawnView p in map.Pawns) _pawnCells[p.ThingId] = new Vector2Int(p.Position.x, p.Position.z);

            // With no content there are no edicts to explain; the status bar already says why.
            _edicts.gameObject.SetActive(snapshot.ContentLoaded);
            if (snapshot.ContentLoaded)
            {
                _edicts.ShowSlots(snapshot.EdictSlotsUsed, snapshot.EdictSlotLimit);
                _edicts.Render(snapshot.Edicts);
            }
            _stock.Render(snapshot.ContentLoaded ? SettlementStatusBar.FindFocused(snapshot) : null);

            bool choice = snapshot.ContentLoaded && SettlementPicker.HasChoice(snapshot);
            _picker.gameObject.SetActive(choice);
            if (choice) _picker.Render(snapshot);

            // Every map command acts on the open settlement; with none open there is no path, so the panel is
            // not offered. A settlement open but with no interior yet is left to the core's own NoMap reason.
            bool settlementOpen = snapshot.FocusedSettlementTile.HasValue;
            if (!settlementOpen && _build.Active) _build.EndMode();
            _build.gameObject.SetActive(settlementOpen);
            if (settlementOpen) _build.TickCatalogue(Time.unscaledTime);
            // Only over the map: the register window covers it, and the button would cover the window's last row.
            _recenter.transform.parent.gameObject.SetActive(settlementOpen && _register.Open == RegisterTab.None);
            _tabs.gameObject.SetActive(snapshot.ContentLoaded);

            _time.Render();
            _statusBar.ShowTime(_time.StateLabel);

            // Decisions: a new one pauses (when the player has that on) and opens its screen; the chip lists
            // whatever still waits. Only with a settlement open, which is to say with a game.
            if (snapshot.ContentLoaded && settlementOpen)
            {
                DecisionWatch.Collect(snapshot, _decisionsNow);
                PawnMarks.SetHostile(snapshot.Civilizations);
                _decisions.Read(_decisionsNow, _decisionsArrived);
                // A measured run (-verify, -framecost) keeps its clock: a pause there stalls the run, as a research
                // pick did to the 2026-12-06 release verify (tick 23,135 of 3,660,000 in four hours).
                if (_threats.Read(snapshot.Letters) && !_measured && !_time.Paused && HostOptions.PauseOn(PauseKind.Raid))
                    _time.Pause(PauseForRaid);
                if (_decisionsArrived.Count > 0)
                {
                    if (!_measured && DecisionWatch.ShouldPause(DecisionWatch.AnyPauses(_decisionsArrived), _time.Paused, _decisionsArrived.Count))
                        _time.Pause(PauseForDecision);
                    Decision? open = DecisionWatch.ToOpen(_decisionsArrived);
                    if (open.HasValue) OpenDecision(open.Value);
                }
                _decisions.Acknowledge(_register.Open);
                if (_notice.PickOpen) _decisions.Acknowledge(DecisionKind.Research);
                if (_eraPath.Open) _decisions.Acknowledge(DecisionKind.EraPath);
                if (_decisionChip.Render(_decisions.Pending, _register.Open != RegisterTab.None || _eraPath.Open)) MakeRoomForDecisions();
            }
            else if (_decisionChip.Render(System.Array.Empty<Decision>()))
            {
                MakeRoomForDecisions();
            }

            // Nothing selected, nothing to inspect: the panel is hidden rather than left as an empty box.
            if (!UiSelection.SelectedCell.HasValue) _inspector.gameObject.SetActive(false);
            _settlementOpen = settlementOpen;
            if (_zoneLabels != null) _zoneLabels.SetOpen(settlementOpen && !TitleOpen);
            ShowFirstSteps();
            RenderHints(snapshot, settlementOpen);
            TickBuilt(snapshot);

            _alerts.Render(snapshot.ContentLoaded ? snapshot.Alerts : System.Array.Empty<AlertView>(),
                snapshot.ContentLoaded ? snapshot.FocusedSettlementTile : null,
                snapshot.ContentLoaded ? snapshot.Conditions : null);
            _tabs.ShowLetterCount(snapshot.ContentLoaded ? LettersPanel.CardCount(snapshot.Letters) : 0);
            _register.Render(snapshot);
            if (_citizen.CitizenId.HasValue) _citizen.Render();
            if (_card.CitizenId.HasValue)
            {
                if (_pawnCells.TryGetValue(_card.CitizenId.Value, out Vector2Int at)) _card.SetCell(at);
                _card.Render();
            }
            RenderNeeds(snapshot, settlementOpen);
            _notice.Render(snapshot.ContentLoaded ? snapshot : null, Time.unscaledTime);
            _eraBanner.Render(snapshot.ContentLoaded ? snapshot.Era : null, Time.unscaledTime);
            // The path page replaces the new-era card: it carries the age's name and what it opens.
            if (_eraPath.Open && _eraBanner.gameObject.activeSelf) _eraBanner.Close();
            _eraPath.Refresh(snapshot.ContentLoaded ? snapshot.Era : null);
            PlaceColumns();
            RenderObjective(snapshot.ContentLoaded && settlementOpen ? snapshot.Era : null);
        }

        // The objective shows over the map only: the build column and a page stand where it does.
        private void RenderObjective(EraOutlook era)
        {
            bool room = !_buildOpen && _register.Open == RegisterTab.None && !_roomForCitizen && !_eraPath.Open;
            _objective.Render(room ? era : null, room && era != null ? LatestSnapshot.Research : null);
            PlaceAlerts();
        }

        // The alert chips start under the objective while it shows.
        private void PlaceAlerts()
        {
            bool shown = _objective.gameObject.activeSelf;
            float top = TopBelow + (shown ? ObjectiveCard.Height + Margin : 0f);
            if (shown == _objectiveShown && top == _placedAlertsTop) return;
            _objectiveShown = shown;
            _placedAlertsTop = top;
            var alerts = (RectTransform)_alerts.transform;
            alerts.offsetMax = new Vector2(alerts.offsetMax.x, -top);
        }

        /// <summary>
        /// A letter's "Jump to": opens the settlement it happened on if another is open
        /// (<see cref="GodCommands.OpenSettlement"/>), pans the camera to its cell and selects it, so the
        /// inspector says what stands there now. False when there is no cell or the settlement cannot be opened.
        /// </summary>
        public bool JumpTo(EventLocationView where) =>
            where != null && where.Cell.HasValue && JumpTo(where.Tile, where.Cell.Value.x, where.Cell.Value.z);

        /// <summary>A letter's "Jump to" (<see cref="LettersPanel.JumpSpotFor(LetterView)"/>): as
        /// <see cref="JumpTo(EventLocationView)"/>.</summary>
        public bool JumpTo(JumpSpot spot) => JumpTo(spot.Tile, spot.X, spot.Z);

        private bool JumpTo(int tile, int x, int z)
        {
            GodViewSnapshot god = GodViewSnapshot.Capture();
            if (tile >= 0 && god.FocusedSettlementTile != tile)
            {
                if (GodCommands.OpenSettlement(tile).Outcome != GodCommandOutcome.Done) return false;
            }
            if (_iso != null) _iso.FocusCell(x, z);

            MapViewSnapshot map = MapViewSnapshot.Capture();
            FollowMap(map.SessionId);
            if (map.HasMap && x >= 0 && z >= 0 && x < map.SizeX && z < map.SizeZ)
            {
                UiSelection.SelectedCell = new Vector3Int(x, 0, z);
                RenderInspector(map);
            }
            return true;
        }

        /// <summary>Opens the register at <paramref name="tab"/>, leaving it as it is when that tab is open.</summary>
        public void OpenTab(RegisterTab tab)
        {
            if (tab == RegisterTab.None || _register.Open == tab) return;
            _tabs.Click(tab);
        }

        /// <summary>The "Waiting for you" chip's button: the first waiting decision's screen.</summary>
        public void ShowNextDecision()
        {
            if (_decisions.Pending.Count > 0) OpenDecision(_decisions.Pending[0]);
        }

        /// <summary>The decision card's cross: the decision it names stops waiting on the card (it still waits on its
        /// page); the next to arrive shows.</summary>
        public void PutDecisionAside()
        {
            if (_decisions.Pending.Count == 0) return;
            _decisions.PutAside(_decisions.Pending[0].Key);
            if (_decisionChip.Render(_decisions.Pending, _register.Open != RegisterTab.None || _eraPath.Open)) MakeRoomForDecisions();
        }

        /// <summary>Where <paramref name="d"/> is answered: the research pick on the research notice, the rest on
        /// their register screens.</summary>
        public void OpenDecision(Decision d)
        {
            if (d.Kind == DecisionKind.EraPath) { OpenEraPath(); return; }
            if (d.Kind != DecisionKind.Research) { OpenTab(d.Tab); return; }
            if (_register.Open != RegisterTab.None) _tabs.Click(_register.Open);
            GodViewSnapshot snapshot = GodViewSnapshot.Capture();
            if (!_notice.ShowPick(snapshot, Time.unscaledTime)) { OpenTab(RegisterTab.Research); return; }
            _decisions.Acknowledge(DecisionKind.Research);
            if (_decisionChip.Render(_decisions.Pending, false)) MakeRoomForDecisions();
            PlaceNotice(false);
        }

        /// <summary>Opens the era's path page (the decision card, the badge's path line): the register makes way and the
        /// new-era card closes, since the page names the age and what it opens. Nothing when the era offers no path.</summary>
        public void OpenEraPath()
        {
            GodViewSnapshot snapshot = GodViewSnapshot.Capture();
            if (!snapshot.ContentLoaded || snapshot.Era.Path == null) return;
            if (_register.Open != RegisterTab.None) _tabs.Click(_register.Open);
            _eraBanner.Close();
            if (!_eraPath.Show(snapshot.Era)) return;
            _decisions.Acknowledge(DecisionKind.EraPath);
            // Its top-right corner ran under the objective card at 1280: the card waits for the map.
            _objective.gameObject.SetActive(false);
            PlaceAlerts();
            PlaceCorner();
            // The page stands where the decision card does: any other decision waits behind it, as behind a register page.
            if (_decisionChip.Render(_decisions.Pending, true)) MakeRoomForDecisions();
        }

        /// <summary>Opens the full sheet of the citizen with thing id <paramref name="thingId"/> (the card makes way).</summary>
        public void ShowCitizen(int thingId)
        {
            _citizen.Show(thingId);
            if (_citizen.CitizenId.HasValue) _card.Close();
        }

        /// <summary>Pins the card to the citizen with thing id <paramref name="thingId"/>, standing on
        /// <paramref name="cell"/> (or where the last refresh saw them).</summary>
        public void PinCitizen(int thingId, Vector2Int? cell = null)
        {
            if (!cell.HasValue && _pawnCells.TryGetValue(thingId, out Vector2Int seen)) cell = seen;
            _card.Show(thingId, cell);
            UpdateNeedsVisibility();
        }

        /// <summary>The card's Order: selects the cell the citizen stands on now, which offers their orders beside
        /// the inspector (<see cref="OrdersPanel"/>). False with no citizen on the card or no map.</summary>
        public bool OrderCitizen()
        {
            if (!_card.CitizenId.HasValue) return false;
            MapViewSnapshot map = MapViewSnapshot.Capture();
            FollowMap(map.SessionId);
            if (!map.HasMap || !_card.CitizenId.HasValue) return false;
            foreach (PawnView p in map.Pawns)
            {
                if (p.ThingId != _card.CitizenId.Value) continue;
                _card.SetCell(new Vector2Int(p.Position.x, p.Position.z));
                UiSelection.SelectedCell = new Vector3Int(p.Position.x, 0, p.Position.z);
                RenderInspector(map);
                return true;
            }
            return false;
        }

        /// <summary>The sheet's Show on map: closes the sheet and any page over the map, then takes the view to the
        /// person and pins their card. False when the last refresh did not see them on the map (the sheet stays).</summary>
        public bool ShowCitizenOnMap(int thingId)
        {
            if (!_pawnCells.ContainsKey(thingId)) return false;
            _citizen.Close();
            if (_register.Open != RegisterTab.None) _tabs.Click(_register.Open);
            return FocusCitizen(thingId);
        }

        /// <summary>Needs-you's Go: pans the camera to the citizen and pins the card to them. False when the last
        /// refresh did not see them on the map.</summary>
        public bool FocusCitizen(int thingId)
        {
            if (!_pawnCells.TryGetValue(thingId, out Vector2Int cell)) return false;
            if (_iso != null) _iso.FocusCell(cell.x, cell.y);
            PinCitizen(thingId, cell);
            return true;
        }

        /// <summary>The dock's Build: opens or closes the build column (the build panel under the edicts drawer).
        /// Opening it closes a register page, as the page would cover it; closing it leaves build mode.</summary>
        public void ToggleBuild() => SetBuildOpen(!_buildOpen);

        public void SetBuildOpen(bool open)
        {
            if (open != _buildOpen) UiCues.Play(open ? Audio.UiCue.Open : Audio.UiCue.Close);
            _buildOpen = open;
            if (open && _register.Open != RegisterTab.None) _tabs.Click(_register.Open);
            if (!open && _build.Active) _build.EndMode();
            PlaceColumns();
            _tabs.ShowOpen();
            if (open) { _objective.gameObject.SetActive(false); PlaceAlerts(); }
        }

        /// <summary>The Edicts button: opens the build column with the edicts drawer open, or folds the drawer.</summary>
        public void ToggleEdicts()
        {
            if (!_buildOpen || _register.Open != RegisterTab.None) SetBuildOpen(true);
            else if (_edicts.IsOpen) { _edicts.SetOpen(false); return; }
            _edicts.SetOpen(true);
        }

        /// <summary>Opens or closes the game menu (also Escape when there is nothing else to close).</summary>
        public void ToggleMenu() => SetMenuOpen(!MenuOpen);

        /// <summary>What the clock says a pause the game made is for (<see cref="TimeControls.PauseReason"/>).</summary>
        public static string PauseForRaid => Strings.Get("pause.raid");
        public static string PauseForDecision => Strings.Get("pause.decision");
        public static string PauseForMenu => Strings.Get("pause.menu");

        public void SetMenuOpen(bool open)
        {
            if (_menuWindow.activeSelf == open) return;
            UiCues.Play(open ? Audio.UiCue.Open : Audio.UiCue.Close);
            _menuWindow.SetActive(open);
            if (open) _menu.ShowOptions();
            // The menu holds the world still, as every building game's Escape menu does (it ran on behind it, and F5
            // and F9 opened it with the clock going). Closing it resumes only a pause the menu itself made: a game the
            // player had paused, or one a raid paused, stays paused. A measured run keeps its clock.
            if (open && !_measured && !TitleOpen) _time.Pause(PauseForMenu);
            if (!open)
            {
                if (_menu.SetupOpen) _menu.CancelNewGame();
                if (_menu.Asking) _menu.CancelAsk();
                _time.ResumeFrom(PauseForMenu);
            }
        }

        /// <summary>The right-hand furniture follows what is open: the build column (while Build is on and no page
        /// covers it), the alerts and the stock card left of it.</summary>
        private void PlaceColumns()
        {
            bool column = _buildOpen && _register.Open == RegisterTab.None;
            float shift = column ? Margin + StyledEdictPanel.Width : 0f;
            var corner = (RectTransform)_bottomRight.transform;
            float width = ((RectTransform)corner.parent).rect.width;
            // On a narrow screen (1280) the shifted stock card would sit over the dock's right end: it rises above it.
            bool raised = StockOverDock(width, shift);
            // And at the left: on a narrow canvas (125% UI scale) Needs-you and the inspector sat under the dock's
            // left end and the dock covered "All people" (DougPC, PR 87): that corner rises above the dock too.
            bool lifted = width > 0f && NeedsOverDock(width, ((RectTransform)_needs.transform).sizeDelta.x);
            if (column == _placedColumn && raised == _placedRaised && lifted == _placedLifted) return;
            _placedColumn = column;
            _placedRaised = raised;
            _placedLifted = lifted;
            float foot = lifted ? DockAbove : Margin;
            ((RectTransform)_needs.transform).anchoredPosition = new Vector2(Margin, foot);
            ((RectTransform)_inspector.transform).anchoredPosition = new Vector2(Margin, foot);
            _rightColumn.SetActive(column);
            var alerts = (RectTransform)_alerts.transform;
            alerts.offsetMin = new Vector2(-Margin - shift - AlertsStrip.ChipWidth, alerts.offsetMin.y);
            alerts.offsetMax = new Vector2(-Margin - shift, alerts.offsetMax.y);
            corner.anchoredPosition = new Vector2(-Margin - shift, raised ? DockAbove : Margin);
        }

        private bool? _placedColumn;
        private bool _placedRaised;
        private bool _placedLifted;

        /// <summary>Whether the bottom-left corner's card, <paramref name="cardWidth"/> wide from the left margin of a
        /// canvas <paramref name="width"/> wide, would reach under the dock (centred at the bottom).</summary>
        public static bool NeedsOverDock(float width, float cardWidth) =>
            Margin + cardWidth > (width - RegisterTabs.Width) * 0.5f - UiStyle.Spacing;

        /// <summary>The bottom-left corner's lower edge above the screen's: raised over the dock, or at the margin.</summary>
        public float NeedsCornerBottom => ((RectTransform)_needs.transform).anchoredPosition.y;

        /// <summary>Whether the stock card, <paramref name="shift"/> left of the right margin on a canvas
        /// <paramref name="width"/> wide, would reach over the dock (centred at the bottom).</summary>
        public static bool StockOverDock(float width, float shift) =>
            width - Margin - shift - StockReadout.Width < (width + RegisterTabs.Width) * 0.5f + UiStyle.Spacing;

        /// <summary>The stock corner's lower edge above the screen's: raised over the dock, or at the margin.</summary>
        public float StockCornerBottom => ((RectTransform)_bottomRight.transform).anchoredPosition.y;

        private void RenderNeeds(GodViewSnapshot snapshot, bool settlementOpen)
        {
            if (!snapshot.ContentLoaded || !settlementOpen)
            {
                _needs.Render(null, 0);
                return;
            }
            if (Time.unscaledTime >= _nextNeeds || _needs.ShownCount == null)
            {
                _nextNeeds = Time.unscaledTime + 2f;
                int tile = snapshot.FocusedSettlementTile.Value;
                SettlementRoster roster = GodViewSnapshot.CitizensOf(tile);
                int people = 0;
                if (roster != null) foreach (CitizenLine c in roster.Citizens) if (!c.Dead) people++;
                _needs.Render(GodViewSnapshot.NeedsYou(tile), people);
            }
            UpdateNeedsVisibility();
        }

        /// <summary>Needs-you gives way to the inspector, which holds the same corner, and to a register page.</summary>
        private void UpdateNeedsVisibility()
        {
            bool show = _needs.HasRoster && !_inspector.gameObject.activeSelf && _register.Open == RegisterTab.None;
            if (_needs.gameObject.activeSelf != show) _needs.gameObject.SetActive(show);
        }

        /// <summary>The thing id of a citizen of the open settlement standing on (<paramref name="x"/>,
        /// <paramref name="z"/>), or null. A pawn that is not one of the settlement's people (a raider, an
        /// animal) has no detail to open.</summary>
        public static int? CitizenOn(MapViewSnapshot map, int x, int z)
        {
            if (!map.HasMap) return null;
            SettlementRoster roster = null;
            foreach (PawnView p in map.Pawns)
            {
                if (p.Position.x != x || p.Position.z != z) continue;
                roster ??= GodViewSnapshot.CitizensOf(map.Tile);
                if (roster == null) return null;
                foreach (CitizenLine c in roster.Citizens) if (c.ThingId == p.ThingId) return c.ThingId;
            }
            return null;
        }

        /// <summary>Starts the alerts strip after the "Waiting for you" chip while it shows. Only on a change.</summary>
        private void MakeRoomForDecisions()
        {
            // The pinned citizen card keeps under the decision card while it shows (captures: it rode up over it).
            _card.TopMargin = UnderDecision();
            PlaceNotice(_register.Open != RegisterTab.None);
        }

        /// <summary>From the top of the screen to under the decision card, while it shows.</summary>
        private float UnderDecision()
        {
            if (!_decisionChip.gameObject.activeSelf) return TopBelow;
            var rect = (RectTransform)_decisionChip.transform;
            LayoutRebuilder.ForceRebuildLayoutImmediate(rect);
            return TopBelow + rect.rect.height + Margin;
        }

        /// <summary>A register tab changed the window: it takes the right column's room while open (build mode
        /// is left, as its panel goes with that column), and its screen is drawn now rather than at the next
        /// refresh.</summary>
        private bool _roomForCitizen;

        /// <summary>
        /// The citizen detail stands down the right edge; while it is open the register window ends left of it,
        /// so it never covers the grid or the list the player is reading. Cheap: acts only when it changes.
        /// </summary>
        public void MakeRoomForCitizen()
        {
            bool open = _citizen.CitizenId.HasValue && _citizen.gameObject.activeSelf;
            if (open == _roomForCitizen) return;
            _roomForCitizen = open;
            // The sheet stands where the objective does (polish 2026-12-07: it covered the sheet's head); the stock
            // corner is PlaceCorner's.
            if (open) { _objective.gameObject.SetActive(false); PlaceAlerts(); }
            var rect = (RectTransform)_register.transform;
            rect.offsetMax = new Vector2(open ? -2f * Margin - CitizenPanel.Width : RegisterRight, rect.offsetMax.y);
        }

        /// <summary>The stock corner stands down while the citizen sheet or the era path page covers it (at 1280 the
        /// page's right edge ran over the stock card, round 5). Cheap: acts only on a change.</summary>
        public void PlaceCorner()
        {
            bool covered = _roomForCitizen || _eraPath.Open;
            if (_bottomRight.activeSelf == covered) _bottomRight.SetActive(!covered);
        }

        /// <summary>Whether the stock corner (stock card, recenter, legend) is on screen.</summary>
        public bool StockCornerShown => _bottomRight.activeSelf;

        private bool _settlementOpen;

        /// <summary>The first-steps card while the open settlement's map is in view and the player is not reading
        /// the inspector or a citizen (playtest: it kept coming back over the inspector). Acts only on a change.</summary>
        public void ShowFirstSteps()
        {
            FollowGuide();
            bool reading = _inspector.gameObject.activeSelf || (_citizen.CitizenId.HasValue && _citizen.gameObject.activeSelf);
            bool steps = FirstSteps.ShowsFor(_settlementOpen && _register.Open == RegisterTab.None, HostOptions.FirstStepsDone, reading);
            if (_firstSteps.gameObject.activeSelf == steps) return;
            _firstSteps.gameObject.SetActive(steps);
            PlaceNotice(_register.Open != RegisterTab.None);
        }

        private RegisterTab _soundedTab;

        // The guide's step ticks off when the player has done it, by whatever way they did it.
        private void FollowGuide()
        {
            if (HostOptions.FirstStepsDone) return;
            ResearchOverview research = LatestSnapshot != null && LatestSnapshot.ContentLoaded ? LatestSnapshot.Research : null;
            _firstSteps.Follow(new FirstSteps.State
            {
                CitizenSelected = _card.CitizenId.HasValue || _citizen.CitizenId.HasValue,
                BuildOpen = _buildOpen,
                ZonesMarked = _build.ZonesMarked,
                ResearchProject = research?.CurrentProjectDefName,
                Running = !_time.Paused,
            });
        }

        // The guide's first step: the camera to one of our people, their card pinned.
        private void ShowSomeone()
        {
            int? tile = LatestSnapshot != null ? LatestSnapshot.FocusedSettlementTile : null;
            SettlementRoster roster = tile.HasValue ? GodViewSnapshot.CitizensOf(tile.Value) : null;
            if (roster == null) return;
            foreach (CitizenLine c in roster.Citizens)
                if (!c.Dead && FocusCitizen(c.ThingId)) return;
        }

        private void RegisterChanged()
        {
            bool open = _register.Open != RegisterTab.None;
            // One sound for the change: a page opening, closing, or turning to another of its tabs.
            if (_register.Open != _soundedTab)
                UiCues.Play(!open ? Audio.UiCue.Close : _soundedTab == RegisterTab.None ? Audio.UiCue.Open : Audio.UiCue.Tab);
            _soundedTab = _register.Open;
            // A register page and the era path page stand in the same place: the newer one closes the other.
            if (open && _eraPath.Open) _eraPath.Close();
            if (open && _build.Active) _build.EndMode();
            if (open) _buildOpen = false;
            PlaceColumns();
            _tabs.ShowOpen();
            UpdateNeedsVisibility();
            // The first-steps card is for the map; a register screen is under it (the next refresh brings it back).
            if (open) _firstSteps.gameObject.SetActive(false);
            if (open) { _objective.gameObject.SetActive(false); PlaceAlerts(); }
            if (_decisionChip.Render(_decisions.Pending, open)) _card.TopMargin = UnderDecision();
            PlaceNotice(open);
            _register.Render(GodViewSnapshot.Capture());
        }

        /// <summary>Re-reads the selected cell so what the inspector shows does not go stale. A fresh map
        /// capture only while something is selected, and on its own timer: it is a whole-map read.</summary>
        public void RefreshInspector()
        {
            _nextInspectorRefresh = Time.unscaledTime + _inspectorRefreshSeconds;
            if (UiSelection.SelectedCell.HasValue) RenderInspector(MapViewSnapshot.Capture());
        }

        /// <summary>
        /// Tells the shell which map-view session is under the UI: <see cref="MapViewSnapshot.SessionId"/>,
        /// 0 for no map. A cell or a placement picked on one map means nothing on another, so when the
        /// session is not the one they were picked on, the selection is cleared and build mode is left.
        ///
        /// <para/>This is the one place New game, Load and a settlement switch meet, along with a focus the
        /// simulation moves on its own (the open town destroyed): each gives the host a map with a session id
        /// it has not seen, which is the seam's own signal to drop what was cached for the old one. Public so
        /// an EditMode test, which has no world, can change the map under the shell.
        /// </summary>
        public void FollowMap(long session)
        {
            if (session == _mapSession) return;
            bool first = _mapSession == 0;
            _mapSession = session;
            // Another world under the title (a load from elsewhere): the title has done its job.
            if (!first && TitleOpen) CloseTitle();

            ClearSelection();
            _citizen.Close();
            _card.Close();
            CellPicker.Invalidate();
            if (_build.Active) _build.EndMode();
            // Another game's history: the feed starts over from it, and so does what research is finished.
            _register.Chronicle.Reset();
            _notice.Forget();
            _decisions.Forget();
            _objective.Forget();
            if (_release != null) _release.Forget();
            _threats.Forget();
            _hints.Forget();
            _eraBanner.Forget();
            _eraPath.Close();
            _ceremony.Finish();
            _eraOrderSeen = -1;
            _edicts.Forget();
            _build.Forget();
        }

        /// <summary>Selects the cell <paramref name="ray"/> meets on the focused map, or clears the selection
        /// when it meets none (off the map, or no map open).</summary>
        public void SelectAt(Ray ray)
        {
            MapViewSnapshot map = MapViewSnapshot.Capture();

            // Before the cell is taken, so a click made just after the map changed is not then cleared as
            // if it had been made on the old one.
            FollowMap(map.SessionId);
            if (map.HasMap && CellInspector.TryCellAt(ray, _camera, out Vector2Int cell)
                && cell.x >= 0 && cell.y >= 0 && cell.x < map.SizeX && cell.y < map.SizeZ)
            {
                // A second click on the cell already shown closes it.
                if (_inspector.gameObject.activeSelf && UiSelection.SelectedCell == new Vector3Int(cell.x, 0, cell.y))
                {
                    ClearSelection();
                    return;
                }
                // A click on one of the settlement's people pins who they are beside them; the card's Order selects
                // their cell, which opens the inspector and their orders. Anything else is inspected.
                int? citizen = CitizenOn(map, cell.x, cell.y);
                if (citizen.HasValue)
                {
                    ClearSelection();
                    PinCitizen(citizen.Value, cell);
                    return;
                }
                UiSelection.SelectedCell = new Vector3Int(cell.x, 0, cell.y);
                RenderInspector(map);
                return;
            }

            ClearSelection();
        }

        /// <summary>A left click on the map along <paramref name="ray"/>: the build panel's while it has a
        /// mode on, the inspector's otherwise. In build mode the cell is not bounds-checked here; off the map
        /// is the core's refusal to make, in its own words.</summary>
        public void ClickMap(Ray ray)
        {
            if (!_build.Active)
            {
                // An armed order takes the click as its target (OrdersPanel).
                if (_inspector.Orders.Targeting)
                {
                    if (CellInspector.TryCellAt(ray, _camera, out Vector2Int target)) _inspector.Orders.ClickTarget(MapViewSnapshot.Capture(), target.x, target.y);
                    return;
                }
                SelectAt(ray);
                return;
            }
            // A press, not a click: a zone's rectangle is finished when the button comes up (HandleDragRelease).
            if (CellInspector.TryCellAt(ray, _camera, out Vector2Int cell)) _build.PressCell(new Vector3Int(cell.x, 0, cell.y));
        }

        /// <summary>Escape: leaves build mode if it is on, otherwise clears the selection.</summary>
        public void Escape()
        {
            if (_release != null && _release.Escape()) return;
            if (_build.Active) _build.Back();
            else if (_inspector.Orders.Targeting) _inspector.Orders.Disarm();
            else if (_menu.SetupOpen) _menu.CancelNewGame();
            else if (_menu.Asking) _menu.CancelAsk();
            else if (MenuOpen) SetMenuOpen(false);
            else if (_eraBanner.gameObject.activeSelf) _eraBanner.Close();
            else if (_eraPath.Open) _eraPath.Close();
            else if (_alerts.Collapse()) { }
            else if (_citizen.CitizenId.HasValue) _citizen.Close();
            else if (_inspector.gameObject.activeSelf) ClearSelection();
            else if (_card.CitizenId.HasValue) { _card.Close(); ClearSelection(); }
            else if (_register.Open != RegisterTab.None) _tabs.Click(_register.Open);
            else if (_buildOpen) SetBuildOpen(false);
            else if (UiSelection.SelectedCell.HasValue) ClearSelection();
            // Then the cards over the map, newest kind first: the research notice, then the town's choices.
            else if (_notice.Showing) _notice.Close();
            else if (_release != null && _release.CloseCard()) { }
            else SetMenuOpen(true);
        }

        public void ClearSelection()
        {
            UiSelection.SelectedCell = null;
            _inspector.gameObject.SetActive(false);
            UpdateNeedsVisibility();
        }

        private EraBanner _eraBanner;
        private EraPathPage _eraPath;
        private EraCeremony _ceremony;
        private int _eraOrderSeen = -1;
        private bool _measured;
        private TitleScreen _title;
        private ReleaseShell _release;
        private CanvasScaler _scaler;
        private ObjectiveCard _objective;
        private CanvasGroup _hud;
        private bool _objectiveShown;

        public TitleScreen Title => _title;

        /// <summary>Leaving, the town-lost card, the error notice, loading, Settings and Credits.</summary>
        public ReleaseShell Release => _release;
        public ObjectiveCard Objective => _objective;
        public bool TitleOpen => _title != null && _title.Open;

        private static UiShell s_live;

        /// <summary>Whether the title screen is up, for a component on its own clock (the music: the title pad plays on
        /// the title even with a game loaded behind it, DougPC check of PR 88).</summary>
        public static bool TitleShowing => s_live != null && s_live.TitleOpen;

        /// <summary>Whether a page holds the middle of the screen (a register tab, the age path, a citizen's sheet, the
        /// build menu), so the choice cards stand down rather than cover it (DougPC check of PR 88, 2026-12-30).</summary>
        public bool PageOpen =>
            _buildOpen || (_register != null && _register.Open != RegisterTab.None) || (_eraPath != null && _eraPath.Open)
            || (_citizen != null && _citizen.CitizenId.HasValue && _citizen.gameObject.activeSelf);

        public EraBanner EraBanner => _eraBanner;
        public EraPathPage EraPath => _eraPath;
        public EraCeremony Ceremony => _ceremony;
        private Button _recenter;
        private MarkLegend _legend;
        private FirstSteps _firstSteps;
        private FirstDaysHints _hints;
        private BuildFinishedNotice _built;
        private ZoneLabels _zoneLabels;

        /// <summary>The names on the map's zones, for tests.</summary>
        public ZoneLabels ZoneNames => _zoneLabels;

        /// <summary>The "is finished" card, for tests.</summary>
        public BuildFinishedNotice BuildFinished => _built;

        private void TickBuilt(GodViewSnapshot snapshot)
        {
            if (_built == null) return;
            int tile = snapshot.ContentLoaded && snapshot.FocusedSettlementTile.HasValue && !TitleOpen ? snapshot.FocusedSettlementTile.Value : -1;
            _built.Tick(tile, Time.unscaledTime, PageOpen);
            PlaceBuilt();
        }

        // The "is finished" card stands above the hint card while one shows. The hint's height is read after its layout
        // is brought up to date: a hint opened or re-worded this refresh still had last frame's height (zero for a
        // new one), so the finished card covered it until the next refresh (Dec 27 Editor run). Also run every frame
        // the hint shows or hides between refreshes ("Got it").
        private void PlaceBuilt()
        {
            if (_built == null || _hints == null) return;
            var rect = (RectTransform)_built.transform;
            var hint = (RectTransform)_hints.transform;
            bool hinted = _hints.gameObject.activeSelf;
            if (hinted) LayoutRebuilder.ForceRebuildLayoutImmediate(hint);
            _builtPlacedOverHint = hinted;
            float y = BuiltCardY(DockAbove, hinted, hint.rect.height);
            if (!Mathf.Approximately(rect.anchoredPosition.y, y)) rect.anchoredPosition = new Vector2(0f, y);
        }

        private bool _builtPlacedOverHint;

        /// <summary>Where the "is finished" card's foot stands: over the dock, and over the hint card when it shows.</summary>
        public static float BuiltCardY(float dockAbove, bool hintShown, float hintHeight) =>
            dockAbove + (hintShown ? hintHeight + Margin : 0f);

        /// <summary>The first-days hint card above the dock.</summary>
        public FirstDaysHints Hints => _hints;

        /// <summary>The first-days hints: their moments from this refresh, and room for the card over the open
        /// settlement's map, with no page, title or path page over it and the stock card not raised into its place.</summary>
        private void RenderHints(GodViewSnapshot snapshot, bool settlementOpen)
        {
            if (!snapshot.ContentLoaded || !settlementOpen)
            {
                if (_hints.gameObject.activeSelf) _hints.gameObject.SetActive(false);
                return;
            }
            bool room = _register.Open == RegisterTab.None && !TitleOpen && !_eraPath.Open && !_placedRaised;
            _hints.Render(new FirstDaysHints.State
            {
                StockpilesMarked = _build.StockpilesMarked,
                FieldsMarked = _build.FieldsMarked,
                BlueprintsPlaced = _build.BlueprintsPlaced,
                ResearchPickWaiting = snapshot.Research.AwaitingResearchPick,
                Letters = snapshot.Letters.Count,
                TraderHere = snapshot.VisitingTraders.Count > 0,
            }, room);
        }

        /// <summary>The recenter button's label, which carries its keys.</summary>
        public string ShownRecenter => _recenter != null ? _recenter.GetComponentInChildren<TextMeshProUGUI>(true).text : null;

        /// <summary>The recenter button's tooltip, which carries its keys.</summary>
        public string ShownRecenterTip => _recenter != null ? UiTip.Of(_recenter) : null;

        /// <summary>Back to the settlement (Home or C, or the button): the framing a load gets.</summary>
        public void Recenter()
        {
            if (_iso != null) _iso.Recenter();
        }

        /// <summary>The room under the register's buttons, down to the bottom margin: the most the inspector may
        /// stand. It may cover the stock list below them (the playtest's first room, under the whole column, left
        /// three lines); never the buttons. 0 (no cap) before the canvas has a size.</summary>
        public float InspectorRoom()
        {
            var canvas = (RectTransform)_canvas.transform;
            if (canvas.rect.height <= 0f) return 0f;
            // From the corner's foot (the bottom margin, or over the dock on a narrow canvas) up to under the top cards.
            return Mathf.Max(0f, canvas.rect.height - NeedsCornerBottom - TopBelow);
        }

        /// <summary>
        /// The finished-research notice: top centre over the map, or, while a register screen covers the map,
        /// in the left column over the game menu, just under the time controls, so it never covers a screen's
        /// headers or its columns (playtest 3: it hid Citizens' and Letters' headers and the Doing column) nor the
        /// stock (playtest 4: at the column's foot it hid the stock). The menu is what is least needed while a
        /// register screen is being read.
        /// </summary>
        private void PlaceNotice(bool registerOpen)
        {
            var rect = (RectTransform)_notice.transform;
            if (registerOpen)
            {
                // Bottom left over the page's last rows, where Needs-you stands on the map: never the page's headers.
                rect.anchorMin = rect.anchorMax = Vector2.zero;
                rect.pivot = Vector2.zero;
                rect.anchoredPosition = new Vector2(Margin, DockAbove);
                rect.sizeDelta = new Vector2(LeftColumnWidth, 0f);
            }
            else
            {
                // Under the decision card and the first-steps card while they show, which hold the same spot.
                float top = UnderDecision();
                var steps = (RectTransform)_firstSteps.transform;
                if (!Mathf.Approximately(steps.anchoredPosition.y, -top)) steps.anchoredPosition = new Vector2(0f, -top);
                float below = _firstSteps.gameObject.activeSelf ? steps.rect.height + Margin : 0f;
                rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
                rect.pivot = new Vector2(0.5f, 1f);
                rect.anchoredPosition = new Vector2(0f, -top - below);
                rect.sizeDelta = new Vector2(ResearchNotice.Width, 0f);
            }
        }

        private void RenderInspector(MapViewSnapshot map)
        {
            Vector3Int cell = UiSelection.SelectedCell.Value;
            _inspector.gameObject.SetActive(true);
            _inspector.MaxHeight = InspectorRoom();
            _inspector.Render(map, cell.x, cell.z);
            ShowFirstSteps();
            UpdateNeedsVisibility();
        }

        private void HandleKeys()
        {
            if (!Input.anyKeyDown) return;
            // On the title only Escape works, and only to fold the menu it opened.
            if (TitleOpen)
            {
                if (Input.GetKeyDown(KeyCode.Escape))
                {
                    if (_release != null && _release.Escape()) { }
                    else if (_menu.SetupOpen) _menu.CancelNewGame();
                    else if (_menu.Asking) _menu.CancelAsk();
                    else SetMenuOpen(false);
                }
                return;
            }
            // A card of the release shell (the leave prompt, Settings, the town-lost card) holds the keys but Escape.
            if (_release != null && _release.ModalOpen)
            {
                if (Input.GetKeyDown(KeyCode.Escape)) Escape();
                return;
            }
            // Typing a seed is not pausing the game or saving it, nor moving the view.
            IsoCamera.KeysHeld = TypingInUi();
            if (IsoCamera.KeysHeld)
            {
                if (Input.GetKeyDown(KeyCode.Escape)) Escape();
                return;
            }

            if (Input.GetKeyDown(KeyCode.Space)) _time.TogglePause();
            if (Input.GetKeyDown(KeyCode.Alpha1) || Input.GetKeyDown(KeyCode.Keypad1)) _time.SetSpeed(0);
            if (Input.GetKeyDown(KeyCode.Alpha2) || Input.GetKeyDown(KeyCode.Keypad2)) _time.SetSpeed(1);
            if (Input.GetKeyDown(KeyCode.Alpha3) || Input.GetKeyDown(KeyCode.Keypad3)) _time.SetSpeed(2);
            if (Input.GetKeyDown(KeyCode.Alpha4) || Input.GetKeyDown(KeyCode.Keypad4)) _time.SetSpeed(3);
            if (Input.GetKeyDown(KeyCode.Alpha5) || Input.GetKeyDown(KeyCode.Keypad5)) _time.SetSpeed(4);
            if (Input.GetKeyDown(KeyCode.F5)) { SetMenuOpen(true); _menu.AskSave(); }
            if (Input.GetKeyDown(KeyCode.F9)) { SetMenuOpen(true); _menu.AskLoad(); }
            if (Input.GetKeyDown(KeyCode.Escape)) Escape();
            // R turns a placement; with nothing being placed it lifts every roof off, or puts them back.
            if (Input.GetKeyDown(KeyCode.R))
            {
                if (_build.Mode == BuildMode.Place) _build.Rotate();
                else MapRenderer.RoofsHidden = !MapRenderer.RoofsHidden;
            }
            if (Input.GetKeyDown(KeyCode.Home) || Input.GetKeyDown(KeyCode.C)) Recenter();
            // The dock's pages from the keyboard; each tooltip names its key (DockKeys).
            foreach ((string label, RegisterTab tab, Lever _) in RegisterTabs.Items)
            {
                KeyCode key = DockKeys.For(label);
                if (key == KeyCode.None || !Input.GetKeyDown(key)) continue;
                if (tab == RegisterTab.None) ToggleBuild();
                else _tabs.Click(tab);
                break;
            }

            // Show a key's effect now rather than at the next refresh.
            _statusBar.ShowTime(_time.StateLabel);
        }

        /// <summary>Whether a text field has the keyboard.</summary>
        private static bool TypingInUi()
        {
            EventSystem events = EventSystem.current;
            GameObject selected = events != null ? events.currentSelectedGameObject : null;
            return selected != null && selected.GetComponent<TMP_InputField>() != null;
        }

        private void TrackHover()
        {
            if (_camera == null || !_build.Active) return;
            if (CellInspector.TryCellAt(_camera.ScreenPointToRay(Input.mousePosition), _camera, out Vector2Int cell))
            {
                _build.Hover(new Vector3Int(cell.x, 0, cell.y));
            }
            _build.TickFit();
        }

        private void HandleMapClick()
        {
            if (_camera == null) return;
            bool left = Input.GetMouseButtonDown(0);
            bool right = Input.GetMouseButtonDown(1);
            if (!left && !right) return;

            // A click on a panel is the panel's, not the map's.
            EventSystem events = EventSystem.current;
            if (events != null && events.IsPointerOverGameObject()) return;
            // Aimed at an alert that cleared as it was clicked: nobody's, and certainly not a map selection.
            if (_alerts.SwallowsClick(Input.mousePosition, Time.unscaledTime)) return;
            _alerts.Collapse();

            if (right)
            {
                if (_build.Active) _build.Back();
                else if (_inspector.Orders.Targeting) _inspector.Orders.Disarm();
                return;
            }
            ClickMap(_camera.ScreenPointToRay(Input.mousePosition));
        }

        /// <summary>The button that started a zone's rectangle came up: finish it where the mouse is, or where
        /// the rectangle last followed it to when the mouse is over a panel or off the ground. Checked every
        /// frame the button is not held, so a release the frame missed still finishes the rectangle.</summary>
        private void HandleDragRelease()
        {
            if (!_build.Dragging || Input.GetMouseButton(0)) return;
            Vector3Int at = _build.DragCell;
            EventSystem events = EventSystem.current;
            bool overPanel = events != null && events.IsPointerOverGameObject();
            if (!overPanel && _camera != null
                && CellInspector.TryCellAt(_camera.ScreenPointToRay(Input.mousePosition), _camera, out Vector2Int cell))
            {
                at = new Vector3Int(cell.x, 0, cell.y);
            }
            _build.ReleaseCell(at);
        }

        private void RetireSceneUi()
        {
            // Before this shell's own canvas exists, so it cannot retire itself. World-space canvases
            // (nameplates, markers) are another lane's and are left alone.
            foreach (Canvas canvas in FindObjectsByType<Canvas>())
            {
                if (canvas.isRootCanvas && canvas.renderMode != RenderMode.WorldSpace)
                {
                    canvas.gameObject.SetActive(false);
                }
            }
        }

        private void BuildCanvas()
        {
            var canvasGo = new GameObject("UiShellCanvas", typeof(RectTransform));
            canvasGo.transform.SetParent(transform, false);

            _canvas = canvasGo.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 10;

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            _scaler = scaler;
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = UiStyle.ReferenceResolution;
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            canvasGo.AddComponent<GraphicRaycaster>();
            // Hides every card at once while the title is up; the title and the menu window ignore it.
            _hud = canvasGo.AddComponent<CanvasGroup>();

            // Zone names on the map, first so every card and window draws over them.
            RectTransform zoneNames = UiStyle.CreateRect("ZoneLabels", canvasGo.transform);
            _zoneLabels = zoneNames.gameObject.AddComponent<ZoneLabels>();
            _zoneLabels.Build((RectTransform)canvasGo.transform);

            // The top cards: the badge and figures at the left, the clock at the right.
            RectTransform bar = UiStyle.CreateRect("StatusBar", canvasGo.transform);
            bar.anchorMin = new Vector2(0f, 1f);
            bar.anchorMax = new Vector2(1f, 1f);
            bar.pivot = new Vector2(0.5f, 1f);
            bar.offsetMin = new Vector2(Margin, -Margin - SettlementStatusBar.Height);
            bar.offsetMax = new Vector2(-Margin, -Margin);
            _statusBar = bar.gameObject.AddComponent<SettlementStatusBar>();
            _statusBar.Build();
            _statusBar.BindPath(OpenEraPath);
            _statusBar.EraPanel.OpenResearch += () => { if (_statusBar.GatesOpen) _statusBar.ToggleGates(); OpenTab(RegisterTab.Research); };

            RectTransform timeRect = UiStyle.CreateRect("TimeControls", _statusBar.ClockSlot);
            UiStyle.Stretch(timeRect, 0f);
            _time = timeRect.gameObject.AddComponent<TimeControls>();
            _time.Build();

            // Edicts and Menu, a small card left of the clock.
            RectTransform topButtons = UiStyle.CreateRect("TopButtons", bar);
            _topButtons = topButtons;
            topButtons.anchorMin = topButtons.anchorMax = new Vector2(1f, 1f);
            topButtons.pivot = new Vector2(1f, 1f);
            topButtons.anchoredPosition = new Vector2(-SettlementStatusBar.ClockWidth - UiStyle.Padding, 0f);
            topButtons.sizeDelta = new Vector2(TopButtonsWidth, SettlementStatusBar.Height);
            UiStyle.DecorateCard(topButtons.gameObject, fitContent: false);
            VerticalLayoutGroup topStack = UiStyle.AddVerticalStack(topButtons.gameObject, UiStyle.Spacing, UiStyle.Spacing);
            topStack.childForceExpandHeight = true;
            Button edictsButton = TopButton(topButtons, "Edicts", Lever.ShowEdicts);
            edictsButton.onClick.AddListener(ToggleEdicts);
            // The edict mark the chronicle uses, with the word on hover; the word where there is no art.
            UiGlyph.Set(edictsButton, edictsButton.GetComponentInChildren<TextMeshProUGUI>(true),
                UiArt.Icon(ChronicleMarks.Folder, ChronicleMarks.Edict), UiStyle.CardInk, 4f);
            UiTip.Set(edictsButton, Strings.Get("shell.edictsTip"));
            Button menuButton = TopButton(topButtons, "Menu", Lever.ShowGameMenu);
            menuButton.onClick.AddListener(ToggleMenu);
            UiTip.Set(menuButton, Strings.Get("shell.menuTip"));

            // The build column, from under the top cards to the bottom margin, while Build is on: Edicts above,
            // Build below. Build takes its own height and Edicts takes what is left, scrolling its rows inside it,
            // so neither is ever drawn over the other. Each keeps its own width against the right edge, and Build
            // stays at the bottom when Edicts is hidden.
            RectTransform right = UiStyle.CreateRect("RightColumn", canvasGo.transform);
            _rightColumn = right.gameObject;
            right.anchorMin = new Vector2(1f, 0f);
            right.anchorMax = new Vector2(1f, 1f);
            right.pivot = new Vector2(1f, 1f);
            right.offsetMin = new Vector2(-Margin - StyledEdictPanel.Width, Margin);
            right.offsetMax = new Vector2(-Margin, -TopBelow);
            VerticalLayoutGroup stack = UiStyle.AddVerticalStack(right.gameObject, 0f, Margin);
            stack.childAlignment = TextAnchor.LowerRight;
            stack.childControlWidth = false;
            stack.childForceExpandWidth = false;

            RectTransform panel = UiStyle.CreateRect("EdictPanel", right);
            panel.sizeDelta = new Vector2(StyledEdictPanel.Width, 0f);
            UiStyle.Size(panel.gameObject, -1f, -1f).flexibleHeight = 1f;
            _edicts = panel.gameObject.AddComponent<StyledEdictPanel>();
            _edicts.Build();

            // While the edict drawer is closed this takes the room it gave up, so its header stays at the top.
            RectTransform spacer = UiStyle.CreateRect("EdictSpacer", right);
            _edicts.BindSpacer(UiStyle.Size(spacer.gameObject, -1f, 0f));

            RectTransform build = UiStyle.CreateRect("BuildPanel", right);
            build.sizeDelta = new Vector2(BuildPanel.Width, 0f);
            _build = build.gameObject.AddComponent<BuildPanel>();
            _build.Build();
            _rightColumn.SetActive(false);

            // Under the badge: the settlement picker, while there is a choice.
            RectTransform column = UiStyle.CreateRect("LeftColumn", canvasGo.transform);
            column.anchorMin = new Vector2(0f, 1f);
            column.anchorMax = new Vector2(0f, 1f);
            column.pivot = new Vector2(0f, 1f);
            column.anchoredPosition = new Vector2(Margin, -RegisterTop);
            column.sizeDelta = new Vector2(LeftColumnWidth, 0f);
            UiStyle.AddVerticalStack(column.gameObject, 0f, Margin);
            column.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            _picker = UiStyle.CreateRect("SettlementPicker", column).gameObject.AddComponent<SettlementPicker>();
            _picker.Build();
            _picker.gameObject.SetActive(false);

            // Bottom left: Needs you, and the inspector in the same corner while a cell is selected.
            RectTransform needs = UiStyle.CreateRect("NeedsYou", canvasGo.transform);
            needs.anchorMin = needs.anchorMax = Vector2.zero;
            needs.pivot = Vector2.zero;
            needs.anchoredPosition = new Vector2(Margin, Margin);
            _needs = needs.gameObject.AddComponent<NeedsYou>();
            _needs.Build();
            _needs.Bind(id => FocusCitizen(id), () => OpenTab(RegisterTab.Citizens));
            _needs.gameObject.SetActive(false);

            // Bottom right: the far map's legend over the recenter button over the stock card.
            RectTransform corner = UiStyle.CreateRect("BottomRight", canvasGo.transform);
            _bottomRight = corner.gameObject;
            corner.anchorMin = corner.anchorMax = new Vector2(1f, 0f);
            corner.pivot = new Vector2(1f, 0f);
            corner.anchoredPosition = new Vector2(-Margin, Margin);
            corner.sizeDelta = new Vector2(StockReadout.Width, 0f);
            VerticalLayoutGroup cornerStack = UiStyle.AddVerticalStack(corner.gameObject, 0f, UiStyle.Spacing);
            cornerStack.childAlignment = TextAnchor.LowerRight;
            cornerStack.childControlWidth = false;
            cornerStack.childForceExpandWidth = false;
            corner.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            RectTransform legend = UiStyle.CreateRect("MarkLegend", corner);
            legend.sizeDelta = new Vector2(380f, MarkLegend.Height);
            UiStyle.Size(legend.gameObject, 380f, MarkLegend.Height);
            _legend = legend.gameObject.AddComponent<MarkLegend>();
            _legend.Build();
            _legend.gameObject.SetActive(false);

            // Recenter: its keys on its hover.
            RectTransform centre = UiStyle.CreateRect("Recenter", corner);
            centre.sizeDelta = new Vector2(StockReadout.Width, 28f);
            UiStyle.Size(centre.gameObject, StockReadout.Width, 28f);
            _recenter = UiStyle.CreateButton("Button", centre, UiStyle.CardFill, UiStyle.CardInk, out TextMeshProUGUI centreLabel);
            centreLabel.text = Strings.Get("shell.recenter");
            centreLabel.fontSize = UiStyle.SmallSize;
            UiStyle.Stretch((RectTransform)_recenter.transform, 0f);
            UiLever.Tag(_recenter, Lever.RecenterView);
            _recenter.onClick.AddListener(Recenter);
            UiTip.Set(_recenter, Strings.Get("shell.recenterTip"));

            RectTransform stock = UiStyle.CreateRect("StockReadout", corner);
            stock.sizeDelta = new Vector2(StockReadout.Width, 0f);
            _stock = stock.gameObject.AddComponent<StockReadout>();
            _stock.Build();
            _stock.gameObject.SetActive(false);

            // The register window: a framed page between the top cards and the dock, left of the alert chips.
            RectTransform register = UiStyle.CreateRect("RegisterWindow", canvasGo.transform);
            register.anchorMin = Vector2.zero;
            register.anchorMax = Vector2.one;
            register.offsetMin = new Vector2(Margin, DockAbove);
            register.offsetMax = new Vector2(RegisterRight, -RegisterTop);
            _register = register.gameObject.AddComponent<RegisterWindow>();
            _register.Build();

            // The dock, bottom centre.
            RectTransform dock = UiStyle.CreateRect("RegisterTabs", canvasGo.transform);
            dock.anchorMin = dock.anchorMax = new Vector2(0.5f, 0f);
            dock.pivot = new Vector2(0.5f, 0f);
            dock.anchoredPosition = new Vector2(0f, Margin);
            dock.sizeDelta = new Vector2(RegisterTabs.Width, DockHeight);
            _tabs = dock.gameObject.AddComponent<RegisterTabs>();
            _tabs.Build();
            _tabs.Bind(_register, RegisterChanged, ToggleBuild, () => _buildOpen);
            _register.BindLedger(tab => _tabs.Click(tab));

            RectTransform inspector = UiStyle.CreateRect("CellInspector", canvasGo.transform);
            inspector.anchorMin = Vector2.zero;
            inspector.anchorMax = Vector2.zero;
            inspector.pivot = Vector2.zero;
            inspector.anchoredPosition = new Vector2(Margin, Margin);
            inspector.sizeDelta = new Vector2(CellInspector.Width, 0f);
            _inspector = inspector.gameObject.AddComponent<CellInspector>();
            _inspector.Build();
            _inspector.gameObject.SetActive(false);

            // The alert chips: down the right edge from under the top cards to over the stock corner. Built after
            // the window so an opened explanation hangs over it.
            RectTransform alerts = UiStyle.CreateRect("AlertsStrip", canvasGo.transform);
            alerts.anchorMin = new Vector2(1f, 0f);
            alerts.anchorMax = new Vector2(1f, 1f);
            alerts.pivot = new Vector2(1f, 1f);
            alerts.offsetMin = new Vector2(-Margin - AlertsStrip.ChipWidth, AlertsBottom);
            alerts.offsetMax = new Vector2(-Margin, -TopBelow);
            _alerts = alerts.gameObject.AddComponent<AlertsStrip>();
            _alerts.Build();
            _alerts.gameObject.SetActive(false);

            // The decision card, top centre under the top cards.
            RectTransform waiting = UiStyle.CreateRect("DecisionChip", canvasGo.transform);
            waiting.anchorMin = waiting.anchorMax = new Vector2(0.5f, 1f);
            waiting.pivot = new Vector2(0.5f, 1f);
            waiting.anchoredPosition = new Vector2(0f, -TopBelow);
            waiting.sizeDelta = new Vector2(DecisionChip.Width, 0f);
            _decisionChip = waiting.gameObject.AddComponent<DecisionChip>();
            _decisionChip.Build();
            _decisionChip.Bind(OpenDecision);
            _decisionChip.Closed += PutDecisionAside;

            // The citizen's full sheet: down the right under the top cards, over the alerts and the register's right
            // edge. Built after them so it draws over both.
            RectTransform citizen = UiStyle.CreateRect("CitizenPanel", canvasGo.transform);
            citizen.anchorMin = new Vector2(1f, 0f);
            citizen.anchorMax = new Vector2(1f, 1f);
            citizen.pivot = new Vector2(1f, 1f);
            citizen.offsetMin = new Vector2(-Margin - CitizenPanel.Width, DockAbove);
            citizen.offsetMax = new Vector2(-Margin, -TopBelow);
            _citizen = citizen.gameObject.AddComponent<CitizenPanel>();
            _citizen.Build();
            _register.Roster.Bind(ShowCitizen);
            _citizen.ShowOnMap = id => ShowCitizenOnMap(id);
            _register.Letters.Bind(JumpTo);

            // The selected citizen's card, pinned beside them on the map (bound to the camera in Awake).
            RectTransform card = UiStyle.CreateRect("CitizenCard", canvasGo.transform);
            _card = card.gameObject.AddComponent<CitizenCard>();
            _card.Build();
            _card.TopMargin = TopBelow;
            _card.BottomMargin = DockAbove;
            _card.Bind((RectTransform)canvasGo.transform, null, ShowCitizen, () => OrderCitizen());
            _card.ShowOnMap = id => FocusCitizen(id);

            // The first-minutes card, top centre under the decision card: each line opens its lever.
            RectTransform steps = UiStyle.CreateRect("FirstSteps", canvasGo.transform);
            steps.anchorMin = steps.anchorMax = new Vector2(0.5f, 1f);
            steps.pivot = new Vector2(0.5f, 1f);
            steps.anchoredPosition = new Vector2(0f, -TopBelow);
            steps.sizeDelta = new Vector2(FirstSteps.Width, 0f);
            _firstSteps = steps.gameObject.AddComponent<FirstSteps>();
            _firstSteps.Build();
            _firstSteps.gameObject.SetActive(false);

            // The first-days hint, a small card just above the dock (it never pauses).
            RectTransform hints = UiStyle.CreateRect("FirstDaysHints", canvasGo.transform);
            hints.anchorMin = hints.anchorMax = new Vector2(0.5f, 0f);
            hints.pivot = new Vector2(0.5f, 0f);
            hints.anchoredPosition = new Vector2(0f, DockAbove);
            hints.sizeDelta = new Vector2(FirstDaysHints.Width, 0f);
            _hints = hints.gameObject.AddComponent<FirstDaysHints>();
            _hints.Build();

            // "The granary is finished.": bottom centre over the dock, above a first-days hint when one shows.
            RectTransform built = UiStyle.CreateRect("BuildFinished", canvasGo.transform);
            built.anchorMin = built.anchorMax = new Vector2(0.5f, 0f);
            built.pivot = new Vector2(0.5f, 0f);
            built.anchoredPosition = new Vector2(0f, DockAbove);
            built.sizeDelta = new Vector2(BuildFinishedNotice.Width, 0f);
            _built = built.gameObject.AddComponent<BuildFinishedNotice>();
            _built.Build();
            _built.Bind(cell => { if (_iso != null) _iso.FocusCell(cell.x, cell.y); });
            _firstSteps.Bind(
                ShowSomeone,
                () => SetBuildOpen(true),
                () => { SetBuildOpen(true); _build.BeginStockpile(); },
                () => OpenTab(RegisterTab.Research),
                () => _time.SetSpeed(0));

            // A finished project's notice, top centre under the first-steps card.
            RectTransform notice = UiStyle.CreateRect("ResearchNotice", canvasGo.transform);
            notice.anchorMin = notice.anchorMax = new Vector2(0.5f, 1f);
            notice.pivot = new Vector2(0.5f, 1f);
            notice.anchoredPosition = new Vector2(0f, -TopBelow);
            notice.sizeDelta = new Vector2(ResearchNotice.Width, 0f);
            _notice = notice.gameObject.AddComponent<ResearchNotice>();
            _notice.Build();

            // The game menu, top right under the clock, on Escape or its button.
            RectTransform menu = UiStyle.CreateRect("MenuWindow", canvasGo.transform);
            _menuWindow = menu.gameObject;
            menu.anchorMin = menu.anchorMax = new Vector2(1f, 1f);
            menu.pivot = new Vector2(1f, 1f);
            menu.anchoredPosition = new Vector2(-Margin, -TopBelow);
            menu.sizeDelta = new Vector2(LeftColumnWidth, 0f);
            UiStyle.AddVerticalStack(menu.gameObject, 0f, 0f);
            menu.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            _menu = UiStyle.CreateRect("GameMenu", menu).gameObject.AddComponent<GameMenu>();
            _menu.Build();
            _menu.WorldChanged = CloseTitle;
            // Over the title, which opens it for Load, Options and New world.
            Canvas menuOver = menu.gameObject.AddComponent<Canvas>();
            menuOver.overrideSorting = true;
            menuOver.sortingOrder = 25;
            menu.gameObject.AddComponent<GraphicRaycaster>();
            menu.gameObject.AddComponent<CanvasGroup>().ignoreParentGroups = true;
            _menuWindow.SetActive(false);

            // The moment an era is reached, in the middle of the screen over everything.
            RectTransform banner = UiStyle.CreateRect("EraBanner", canvasGo.transform);
            banner.anchorMin = banner.anchorMax = new Vector2(0.5f, 0.5f);
            banner.pivot = new Vector2(0.5f, 0.5f);
            banner.sizeDelta = new Vector2(EraBanner.Width, 0f);
            _eraBanner = banner.gameObject.AddComponent<EraBanner>();
            _eraBanner.Build();

            // The era's path, a framed page in the middle of the screen, over the banner's place.
            RectTransform path = UiStyle.CreateRect("EraPath", canvasGo.transform);
            path.anchorMin = path.anchorMax = new Vector2(0.5f, 0.5f);
            path.pivot = new Vector2(0.5f, 0.5f);
            path.sizeDelta = new Vector2(EraPathPage.Width, 0f);
            _eraPath = path.gameObject.AddComponent<EraPathPage>();
            _eraPath.Build();
            _ceremony = canvasGo.AddComponent<EraCeremony>();

            // The objective, under the clock at the right edge; the alert chips start under it.
            RectTransform objective = UiStyle.CreateRect("Objective", canvasGo.transform);
            objective.anchorMin = objective.anchorMax = new Vector2(1f, 1f);
            objective.pivot = new Vector2(1f, 1f);
            objective.anchoredPosition = new Vector2(-Margin, -TopBelow);
            objective.sizeDelta = new Vector2(ObjectiveCard.Width, ObjectiveCard.Height);
            _objective = objective.gameObject.AddComponent<ObjectiveCard>();
            _objective.Build();
            _objective.Opened += () => { if (!_statusBar.GatesOpen) _statusBar.ToggleGates(); };

            // The title, over everything but the menu window, at the start of play.
            RectTransform title = UiStyle.CreateRect("Title", canvasGo.transform);
            Canvas titleOver = title.gameObject.AddComponent<Canvas>();
            titleOver.overrideSorting = true;
            titleOver.sortingOrder = 20;
            title.gameObject.AddComponent<GraphicRaycaster>();
            title.gameObject.AddComponent<CanvasGroup>().ignoreParentGroups = true;
            // The one tooltip card, over everything.
            UiStyle.CreateRect("Tips", canvasGo.transform).gameObject.AddComponent<UiTips>().Build((RectTransform)canvasGo.transform);

            _title = title.gameObject.AddComponent<TitleScreen>();
            _title.Build();
            _title.Bind(TitleContinue, TitleNewWorld, () => SetMenuOpen(true), () => SetMenuOpen(true));
            // Leaving with a save prompt, the town-lost card, the error notice, loading, Settings and Credits.
            _release = canvasGo.AddComponent<ReleaseShell>();
            _release.Build(this, canvasGo.transform, _scaler);
            // A name on an alert takes the view to that person and pins their card, as Needs-you's Go does: the
            // player wants to see who needs rescue, not read their sheet. Off the map, the sheet as before.
            _alerts.Bind(id => { if (!FocusCitizen(id)) ShowCitizen(id); });
            _alerts.BindLook(JumpTo);
        }

        private static Button TopButton(Transform parent, string text, Lever lever)
        {
            Button button = UiStyle.CreateButton(text, parent, new Color(1f, 1f, 1f, 0.10f), UiStyle.CardInk, out TextMeshProUGUI label);
            label.text = text;
            label.fontSize = UiStyle.SmallSize;
            UiLever.Tag(button, lever);
            return button;
        }

        /// <summary>
        /// The scene carries an EventSystem, so this normally finds it. If it ever does not, buttons silently
        /// stop clicking, so make one. <c>StandaloneInputModule</c> because the project's active input
        /// handling is the legacy Input Manager (<c>activeInputHandler: 0</c>).
        /// </summary>
        private static void EnsureEventSystem()
        {
            if (FindAnyObjectByType<EventSystem>() != null) return;

            var go = new GameObject("EventSystem");
            go.AddComponent<EventSystem>();
            go.AddComponent<StandaloneInputModule>();
        }
    }
}
