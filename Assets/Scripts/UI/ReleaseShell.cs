using System;
using System.Collections.Generic;
using SimWorld.God.View;
using UnityEngine;
using UnityEngine.UI;

namespace SimWorldHost.UI
{
    /// <summary>
    /// What a game needs around play before it ships, in one place the shell adds once (<see cref="UiShell"/>): leaving
    /// a game with a save prompt (<see cref="SessionFlow"/>), the end of a town (<see cref="TownLostCard"/>), the error
    /// notice (<see cref="FaultNotice"/>), the loading card (<see cref="LoadingVeil"/>), the Settings and Credits pages,
    /// and the display settings with the interface scale and text size they carry. Each piece is its own file; this
    /// builds them, wires them to the game menu and the title, polls the shell's latest snapshot for the town-lost and
    /// fault views, and answers Escape for whichever of its cards is open.
    /// </summary>
    public sealed class ReleaseShell : MonoBehaviour
    {
        public const float PollSeconds = 0.5f;

        /// <summary>What the clock says after a tick threw and the game paused.</summary>
        public static string PauseForError => Strings.Get("fault.pauseReason");

        private UiShell _shell;
        private CanvasScaler _scaler;
        private SessionFlow _session;
        private TownLostCard _townLost;
        private StoryRecapCard _recap;
        private EndingOffer _ending;
        private GreatWorkCard _greatWork;
        private OutlawCard _outlaws;
        private AffairsStack _affairs;
        private RectTransform _canvas;
        private readonly List<RectTransform> _neighbours = new List<RectTransform>();
        private bool _aside;
        private FaultNotice _faults;
        private LoadingVeil _veil;
        private SettingsPanel _settings;
        private CreditsPanel _credits;
        private TextScaler _text;
        private SimHarness _hookedHarness;
        private bool _measured;
        private float _next;

        public SessionFlow Session => _session;
        public TownLostCard TownLost => _townLost;
        public StoryRecapCard Recap => _recap;
        public EndingOffer Ending => _ending;
        public GreatWorkCard GreatWork => _greatWork;
        public OutlawCard Outlaws => _outlaws;
        public FaultNotice Faults => _faults;
        public LoadingVeil Veil => _veil;
        public SettingsPanel Settings => _settings;
        public CreditsPanel Credits => _credits;
        public TextScaler Text => _text;

        /// <summary>The column the town's choice cards stand in.</summary>
        public AffairsStack Affairs => _affairs;

        /// <summary>Whether one of its cards is up and holds the keyboard (the shell's hotkeys wait).</summary>
        public bool ModalOpen =>
            (_veil != null && _veil.Showing) || (_session != null && _session.Asking) || (_settings != null && _settings.Open)
            || (_credits != null && _credits.Open) || (_townLost != null && _townLost.Open)
            || (_recap != null && _recap.Open) || (_ending != null && _ending.Asking);

        public void Build(UiShell shell, Transform canvas, CanvasScaler scaler)
        {
            if (_shell != null) return;
            _shell = shell;
            _scaler = scaler;
            _canvas = (RectTransform)canvas;
            _measured = SimHarness.IsMeasuredRun(Environment.GetCommandLineArgs());

            // The notice at the top left, right of the left column, on its own canvas so it shows over the title too
            // (a content load that failed is news there).
            RectTransform notice = UiStyle.CreateRect("FaultNotice", canvas);
            notice.anchorMin = notice.anchorMax = new Vector2(0f, 1f);
            notice.pivot = new Vector2(0f, 1f);
            notice.anchoredPosition = new Vector2(NoticeLeft, -NoticeTop);
            _notice = notice;
            Canvas over = notice.gameObject.AddComponent<Canvas>();
            over.overrideSorting = true;
            over.sortingOrder = 22;
            notice.gameObject.AddComponent<GraphicRaycaster>();
            notice.gameObject.AddComponent<CanvasGroup>().ignoreParentGroups = true;
            _faults = notice.gameObject.AddComponent<FaultNotice>();
            _faults.Build();

            _townLost = gameObject.AddComponent<TownLostCard>();
            _townLost.Build(canvas, shell.TimeControls, () => shell.SetMenuOpen(true), () => _session.ExitToTitle());
            _recap = gameObject.AddComponent<StoryRecapCard>();
            _recap.Build(canvas, shell.TimeControls, () => shell.SetMenuOpen(true), () => _session.ExitToTitle());
            _townLost.ShowStory = _recap.Show;

            // The town's standing choices: a column left of the alert chips and the stock card, in the room they and
            // the top-centre cards leave it, scrolling when its cards are taller (AffairsStack).
            _affairs = AffairsStack.Create(canvas);
            _ending = gameObject.AddComponent<EndingOffer>();
            _ending.Build(_affairs.Cards, canvas, _recap.Show);
            _greatWork = gameObject.AddComponent<GreatWorkCard>();
            _greatWork.Build(_affairs.Cards);
            _outlaws = gameObject.AddComponent<OutlawCard>();
            _outlaws.Build(_affairs.Cards);
            _session = gameObject.AddComponent<SessionFlow>();
            _session.Build(shell, canvas);
            _settings = gameObject.AddComponent<SettingsPanel>();
            _settings.Build(canvas);
            _credits = gameObject.AddComponent<CreditsPanel>();
            _credits.Build(canvas);
            _veil = gameObject.AddComponent<LoadingVeil>();
            _veil.Build(canvas);
            _text = canvas.gameObject.AddComponent<TextScaler>();

            GameMenu menu = shell.Menu;
            menu.OpenSettings = _settings.Toggle;
            menu.ExitToTitle = _session.ExitToTitle;
            menu.QuitGame = _session.Quit;
            // A measured run's tools call New game and Load and read the world straight after: no loading card there.
            if (Application.isPlaying && !_measured && !Application.isBatchMode) menu.RunBusy = _veil.Run;
            shell.Title.BindCredits(_credits.Show);
            DisplayOptions.Changed += ApplyInterface;
        }

        // Right of the left column (300 wide at the 8 px margin), level with its top under the badge and its path line.
        private const float NoticeLeft = 8f + 300f + 8f;
        private static float NoticeTop => 16f + SettlementStatusBar.Height + SettlementStatusBar.PathLine;
        private RectTransform _notice;

        /// <summary>The column's right edge in from the screen's: clear of the alert chips and of the stock card under
        /// them (the wider of the two), at the 8 px margin each side. Left of the chips alone, it overlapped the stock
        /// card's left edge (DougPC check of PR 88).</summary>
        public const float AffairsRight = 8f + (AlertsStrip.ChipWidth > StockReadout.Width ? AlertsStrip.ChipWidth : StockReadout.Width) + 8f;

        // Under the top cards, which grow with the text size.
        private static float AffairsTop => 2f * 8f + SettlementStatusBar.Height;

        /// <summary>
        /// Puts the town's choice cards in the room their neighbours leave (<see cref="AffairsStack.Place"/>): under the
        /// top cards and whatever top-centre card reaches over the column (the decision card with its "Pick research",
        /// the first steps, the research notice), over the stock card's corner, the dock and the hints above it.
        /// Every frame, so a card that appears beside it moves it at once.
        /// </summary>
        public void PlaceAffairs()
        {
            if (_affairs == null || _shell == null) return;
            _neighbours.Clear();
            Add(_shell.Objective);
            Add(_shell.DecisionChip);
            Add(_shell.FirstSteps);
            Add(_shell.Notice);
            // The stock card's corner, each part on its own: the far map's legend there is wider than the corner.
            if (_shell.Stock != null)
            {
                Transform corner = _shell.Stock.transform.parent;
                _neighbours.Add((RectTransform)corner);
                for (int i = 0; i < corner.childCount; i++) _neighbours.Add((RectTransform)corner.GetChild(i));
            }
            Add(_shell.RegisterTabs);
            Add(_shell.Hints);
            Add(_shell.BuildFinished);
            _affairs.Place(_canvas, AffairsRight, AffairsTop, _neighbours);
        }

        private void Add(Component c)
        {
            if (c != null) _neighbours.Add((RectTransform)c.transform);
        }

        /// <summary>Puts the error notice under the badge as it stands: the badge grows with the text size, and the
        /// shell calls this when it does (<see cref="UiShell.LayTop"/>).</summary>
        public void PlaceNotice()
        {
            if (_notice != null) _notice.anchoredPosition = new Vector2(NoticeLeft, -NoticeTop);
            PlaceAffairs();
        }

        private void Start()
        {
            if (!Application.isPlaying || _measured) return;
            DisplayOptions.ApplySaved();
            ApplyInterface();
        }

        private void OnDestroy()
        {
            DisplayOptions.Changed -= ApplyInterface;
            if (_hookedHarness != null) _hookedHarness.TickFaulted -= OnTickFault;
            _hookedHarness = null;
            // Leaving Play mode must leave the project's pipeline asset and quality tier as authored.
            GraphicsQuality.Restore();
        }

        private void Update()
        {
            Hook();
            // A page, a card or the menu opening stands the choice cards down on that frame, not at the next poll
            // (they showed over a page just opened for up to half a second); closing brings them back as quickly.
            if (_shell != null && Aside != _aside) _next = 0f;
            PlaceAffairs();
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + PollSeconds;
            Poll(UiShell.LatestSnapshot);
        }

        /// <summary>Reads <paramref name="snapshot"/> for the town-lost card and the error notice (public so an EditMode
        /// test, where <c>Update</c> does not run, can step it).</summary>
        public void Poll(GodViewSnapshot snapshot)
        {
            bool loaded = snapshot != null && snapshot.ContentLoaded;
            _townLost.Render(snapshot, _shell.TitleOpen);
            bool aside = Aside;
            _aside = aside;
            _ending.Render(snapshot, aside && !_ending.Asking);
            _greatWork.Render(snapshot, aside);
            _outlaws.Render(snapshot, aside);
            _affairs.Rebuild();
            PlaceAffairs();
            _faults.Render(loaded ? snapshot.Faults : null);
        }

        // The harness can be bound after this is built: listen to whichever is bound now.
        private void Hook()
        {
            SimHarness harness = _shell != null && _shell.Menu != null ? _shell.Menu.Harness : null;
            if (ReferenceEquals(harness, _hookedHarness)) return;
            if (_hookedHarness != null) _hookedHarness.TickFaulted -= OnTickFault;
            _hookedHarness = harness;
            if (harness != null) harness.TickFaulted += OnTickFault;
        }

        // A tick threw: pause (a measured run keeps its clock and fails on its own count of exceptions), and say so now.
        private void OnTickFault(Exception e)
        {
            if (!_measured && _shell.TimeControls != null) _shell.TimeControls.Pause(PauseForError);
            _faults.Render(UiShell.LatestSnapshot != null && UiShell.LatestSnapshot.ContentLoaded ? UiShell.LatestSnapshot.Faults : null);
        }

        // The choice cards stand down while a page or card of the shell holds the screen, and while the game menu is
        // open: it opens top right, over the same corner.
        private bool Aside => _shell.TitleOpen || ModalOpen || _shell.PageOpen || _shell.MenuOpen;

        /// <summary>The interface scale and text size, from the saved settings.</summary>
        public void ApplyInterface()
        {
            if (_scaler != null) _scaler.referenceResolution = DisplayOptions.ReferenceFor(DisplayOptions.UiScale);
            if (_text != null) _text.SetScale(DisplayOptions.TextScale);
        }

        /// <summary>
        /// Escape over the map, after everything else has had it: closes the top card of the town's choices (the great
        /// work's celebration, the ending offer, the great work, the outlaws). True when it closed one; false leaves
        /// Escape to open the menu, as before.
        /// </summary>
        public bool CloseCard()
        {
            if (_greatWork != null && _greatWork.Celebrating) { _greatWork.DismissCelebration(); return true; }
            if (_ending != null && _ending.Showing) { _ending.Hide(); return true; }
            if (_greatWork != null && _greatWork.Showing) { _greatWork.Close(); return true; }
            if (_outlaws != null && _outlaws.Showing) { _outlaws.Close(); return true; }
            return false;
        }

        /// <summary>Another game: no card of the town's choices is put aside.</summary>
        public void Forget()
        {
            _greatWork?.Forget();
            _outlaws?.Forget();
        }

        /// <summary>Escape for its cards, top first: true when it took the key.</summary>
        public bool Escape()
        {
            if (_veil != null && _veil.Showing) return true;
            if (_session != null && _session.Asking) { _session.CancelLeave(); return true; }
            if (_settings != null && _settings.Open) { _settings.Close(); return true; }
            if (_credits != null && _credits.Open) { _credits.Close(); return true; }
            if (_ending != null && _ending.Asking) { _ending.Cancel(); return true; }
            if (_recap != null && _recap.Open) { _recap.Close(); return true; }
            if (_townLost != null && _townLost.Open) { _townLost.KeepWatching(); return true; }
            return false;
        }
    }
}
