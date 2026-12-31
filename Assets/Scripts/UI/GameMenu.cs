using System;
using System.Globalization;
using System.IO;
using SimWorld.God.View;
using SimWorldHost.Audio;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace SimWorldHost.UI
{
    /// <summary>
    /// New game, save and load, over <see cref="SlotCount"/> save slots. Each action calls one
    /// <see cref="SimHarness"/> method, and the harness is where the core's own machinery is reached:
    /// <c>Game.NewGame</c> for a new game, and <c>Scribe</c> for persistence, which <c>Game.AutosaveDue</c>'s doc
    /// names as the host's job ("writing files is the host's business, not the core's"). None of them sets a
    /// value inside a running simulation; they replace or record the whole of one.
    ///
    /// <para/><b>Nothing here changes size.</b> The buttons, the slot row and the one-line report are always
    /// laid out at the same height, so the panels stacked under the menu never move under the pointer. The
    /// report names the slot, not the file; the full report, path included, shows on hovering it
    /// (<see cref="FeedbackDetail"/>). A load's or save's own problem text reaches the player as written.
    ///
    /// <para/><b>New game asks first.</b> "New game" opens a setup box beside the menu: the running world ends,
    /// so it says so, and offers the seed (<see cref="SimHarness.Seed"/>, read by <c>Game.NewGame</c>), the
    /// storyteller and the difficulty. Start is <see cref="NewGame"/>; Cancel closes the box. The storyteller and
    /// difficulty are asked for in the new world through <see cref="GodCommands.SetStoryteller"/> and
    /// <see cref="GodCommands.SetDifficulty"/>, the story's own levers, and what the core answers is shown after
    /// the harness's report. Left unchosen they are the running story's, as before.
    ///
    /// <para/>Keys: F5 saves and F9 loads the chosen slot (handled by <see cref="UiShell"/>). New game has no
    /// key: it discards the running world, and a stray key press should not.
    /// </summary>
    public sealed class GameMenu : MonoBehaviour
    {
        private const float ButtonHeight = 28f;
        private const float RowHeight = 22f;
        public const int SlotCount = 3;
        public const float SetupWidth = 316f;

        /// <summary>Width of the new-world box's row labels (Seed, Storyteller, Difficulty): wide enough for "Storyteller"
        /// in bold on one line; it broke mid-word at 70.</summary>
        public const float SetupLabelWidth = 86f;

        private SimHarness _harness;
        private TextMeshProUGUI _feedback;
        private TextMeshProUGUI _feedbackDetail;
        private UiHover _feedbackHover;
        private IsoCamera _camera;
        private int _slot;
        private readonly Button[] _slotButtons = new Button[SlotCount + SimHarness.AutosaveCount];
        private TextMeshProUGUI _slotInfo;

        private GameObject _setup;
        private GameObject _setupWarning;

        /// <summary>Called after Load or New game has put a world in place: the title closes on it.</summary>
        public Action WorldChanged;

        /// <summary>The second row's buttons: Settings, Exit to title, Quit. Set by the shell
        /// (<see cref="ReleaseShell"/>); a button whose hook is unset does nothing.</summary>
        public Action OpenSettings;
        public Action ExitToTitle;
        public Action QuitGame;

        /// <summary>
        /// Runs a slow step (world generation, reading a save) behind a loading card: shows the line, lets it draw, then
        /// runs the step (<see cref="LoadingVeil.Run"/>). Unset, as in an EditMode test or a measured run, the step runs
        /// at once.
        /// </summary>
        public Action<string, Action> RunBusy;

        /// <summary>The harness the menu saves, loads and starts games through; null with none.</summary>
        public SimHarness Harness => _harness;
        private TMP_InputField _seed;
        private TextMeshProUGUI _tellerLabel;
        private TextMeshProUGUI _levelLabel;
        private TextMeshProUGUI _setupNote;
        private string _teller;
        private string _level;

        /// <summary>Slot <paramref name="slot"/>'s file under the player's data folder. Slot 0 is the file the
        /// one-slot menu wrote, so an old save still loads from it.</summary>
        public static string SlotPath(int slot)
        {
            string name = slot == 0 ? "simworld-save.xml" : $"simworld-save-{slot + 1}.xml"; // not player text: a file name
            return Path.Combine(Application.persistentDataPath, name);
        }

        /// <summary>What the player calls slot <paramref name="slot"/>: "Slot 2", or past the menu's own
        /// slots, the autosaves, "Autosave 1".</summary>
        public static string SlotName(int slot) => slot < SlotCount
            ? Strings.Format("menu.slotName", slot + 1)
            : Strings.Format("menu.autosaveName", slot - SlotCount + 1);

        /// <summary>The chosen slot's file: a menu slot's, or an autosave's (the harness keeps those).</summary>
        public string SavePath => !OnAutosave ? SlotPath(_slot)
            : _harness != null ? _harness.AutosavePath(_slot - SlotCount) : null;

        /// <summary>The chosen slot, 0-based; from <see cref="SlotCount"/> on, an autosave.</summary>
        public int Slot => _slot;

        /// <summary>Whether an autosave is chosen: it can be loaded, never saved over from the menu.</summary>
        public bool OnAutosave => _slot >= SlotCount;

        /// <summary>What Save says with an autosave chosen.</summary>
        public static string AutosaveIsLoadOnly => Strings.Get("menu.autosaveLoadOnly");

        /// <summary>The Save and Load buttons' hovers, with their keys.</summary>
        public static string SaveTip => Strings.Get("menu.saveTip");
        public static string LoadTip => Strings.Get("menu.loadTip");

        /// <summary>The report as the line shows it: the slot's name where the harness wrote the path.</summary>
        public string ShownFeedback => _feedback != null ? _feedback.text : null;

        /// <summary>The report in full, as the hover shows it.</summary>
        public string FeedbackDetail => _feedbackDetail != null ? _feedbackDetail.text : null;

        public string ShownSlotInfo => _slotInfo != null ? _slotInfo.text : null;

        public bool SetupOpen => _setup != null && _setup.activeSelf;

        public string ShownSeed => _seed != null ? _seed.text : null;

        public string ShownTeller => _tellerLabel != null ? _tellerLabel.text : null;

        public string ShownDifficulty => _levelLabel != null ? _levelLabel.text : null;

        /// <summary>The camera New game and Load put back on the settlers. The scene's own unless one is given.</summary>
        public IsoCamera Camera
        {
            get
            {
                if (_camera == null) _camera = FindAnyObjectByType<IsoCamera>();
                return _camera;
            }
            set { _camera = value; }
        }

        // ---- view model ----

        /// <summary>The harness's report with <paramref name="path"/> put as the slot's name: the line has room
        /// for which slot, and the hover has the rest.</summary>
        public static string ShortReport(string status, string path, string slotName)
        {
            if (string.IsNullOrEmpty(status)) return "";
            return string.IsNullOrEmpty(path) ? status : status.Replace(path, slotName);
        }

        /// <summary>What the slot row says about a slot: empty, or when it was last written.</summary>
        public static string SlotInfoText(string slotName, DateTime? savedAt, DateTime now)
        {
            if (!savedAt.HasValue) return Strings.Format("menu.slotEmpty", slotName);
            return Strings.Format("menu.slotSaved", slotName, WhenText(savedAt.Value, now));
        }

        /// <summary>When a save was written, as the slot row says it: "today 14:32", or "3 Dec 09:05".</summary>
        public static string WhenText(DateTime at, DateTime now) => at.Date == now.Date
            ? Strings.Format("menu.today", at.ToString(Strings.Get("menu.timeFormat"), CultureInfo.InvariantCulture))
            : at.ToString(Strings.Get("menu.dateFormat"), CultureInfo.InvariantCulture);

        /// <summary>
        /// The slot the leave prompt's Save writes to (<see cref="SessionFlow"/>): the chosen slot when it is one of the
        /// menu's own, else the first empty one, else Slot 1. An autosave is never written from the menu.
        /// </summary>
        public int LeaveSaveSlot()
        {
            if (!OnAutosave) return _slot;
            for (int i = 0; i < SlotCount; i++) if (!File.Exists(SlotPath(i))) return i;
            return 0;
        }

        /// <summary>When <paramref name="slot"/> (a menu slot) was last written, as <see cref="WhenText"/>; null when empty.</summary>
        public string SavedWhen(int slot)
        {
            string path = SlotPath(Mathf.Clamp(slot, 0, SlotCount - 1));
            return File.Exists(path) ? WhenText(File.GetLastWriteTime(path), DateTime.Now) : null;
        }

        /// <summary>The option after <paramref name="current"/> in <paramref name="handles"/>, wrapping; the first
        /// when <paramref name="current"/> is not among them.</summary>
        public static int NextIndex(string current, string[] handles)
        {
            if (handles.Length == 0) return -1;
            int i = Array.IndexOf(handles, current);
            return (i + 1) % handles.Length;
        }

        /// <summary>A fresh seed for the setup box: readable, and different each time it is asked for.</summary>
        public static string FreshSeed(System.Random random) =>
            "world-" + random.Next(100000, 1000000).ToString(CultureInfo.InvariantCulture);

        // ---- the panel ----

        public void Build()
        {
            if (_feedback != null) return;

            RectTransform inner = UiStyle.DecoratePanel(gameObject, UiStyle.PanelFill, fitContent: true);
            UiStyle.AddVerticalStack(inner.gameObject, UiStyle.Padding * 0.5f, UiStyle.Spacing);

            RectTransform buttons = UiStyle.CreateRect("Buttons", inner);
            UiStyle.AddHorizontalRun(buttons.gameObject, UiStyle.Padding * 0.5f, UiStyle.Spacing);
            AddButton(buttons, Strings.Get("menu.newGame"), 96f, UiStyle.Plank, UiStyle.Plaster, Lever.SetupNewGame, OpenSetup);
            // The keys on the hover, not the face; the objects keep their old names.
            Button save = AddButton(buttons, "Save  F5", 86f, UiStyle.Thatch, UiStyle.TimberDark, Lever.AskSaveGame, AskSave); // not player text: the name, relabelled below
            save.GetComponentInChildren<TextMeshProUGUI>(true).text = Strings.Get("menu.save");
            UiTip.Set(save, SaveTip);
            Button load = AddButton(buttons, "Load  F9", 86f, UiStyle.Thatch, UiStyle.TimberDark, Lever.AskLoadGame, AskLoad); // not player text: the name, relabelled below
            load.GetComponentInChildren<TextMeshProUGUI>(true).text = Strings.Get("menu.load");
            UiTip.Set(load, LoadTip);

            // Settings, Exit to title and Quit: marks with their words on hover, as the top buttons are.
            RectTransform leave = UiStyle.CreateRect("Leave", inner);
            UiStyle.AddHorizontalRun(leave.gameObject, UiStyle.Padding * 0.5f, UiStyle.Spacing);
            _settingsButton = AddMarkButton(leave, "Settings", Strings.Get("menu.settings"), Lever.ShowSettings, () => OpenSettings?.Invoke(), SettingsTip);
            _titleButton = AddMarkButton(leave, "Title", Strings.Get("menu.title"), Lever.ExitToTitle, () => ExitToTitle?.Invoke(), ExitToTitleTip);
            _quitButton = AddMarkButton(leave, "Quit", Strings.Get("menu.quit"), Lever.AskQuit, () => QuitGame?.Invoke(), QuitTip);

            RectTransform slots = UiStyle.CreateRect("Slots", inner);
            UiStyle.AddHorizontalRun(slots.gameObject, UiStyle.Padding * 0.5f, UiStyle.Spacing);
            for (int i = 0; i < SlotCount; i++)
            {
                int slot = i;
                _slotButtons[i] = AddButton(slots, (i + 1).ToString(CultureInfo.InvariantCulture), 26f, UiStyle.Daub,
                    UiStyle.TimberDark, Lever.ChooseSaveSlot, () => ChooseSlot(slot), RowHeight);
            }
            // The autosaves, after the menu's own slots: load only.
            for (int i = 0; i < SimHarness.AutosaveCount; i++)
            {
                int index = i;
                _slotButtons[SlotCount + i] = AddButton(slots, Strings.Format("menu.autoSlot", i + 1), 56f,
                    UiStyle.Daub, UiStyle.TimberDark, Lever.ChooseAutosave, () => ChooseAutosave(index), RowHeight);
                _slotButtons[SlotCount + i].GetComponentInChildren<TextMeshProUGUI>(true).fontSize = UiStyle.SmallSize;
            }
            RectTransform info = UiStyle.CreateRect("SlotInfoRow", inner);
            UiStyle.AddHorizontalRun(info.gameObject, UiStyle.Padding * 0.5f, UiStyle.Spacing);
            _slotInfo = UiStyle.CreateText("SlotInfo", info, UiStyle.SmallSize, UiStyle.MutedInk);
            _slotInfo.textWrappingMode = TextWrappingModes.NoWrap;
            UiStyle.SizeWithText(_slotInfo.gameObject, 260f, RowHeight);
            _slotInfo.alignment = TextAlignmentOptions.Left;

            // The player's options, each a button that says its state and flips it.
            // One under the other: side by side they ran past the menu's right edge (it stands at the screen's).
            RectTransform options = UiStyle.CreateRect("Options", inner);
            UiStyle.AddVerticalStack(options.gameObject, UiStyle.Padding * 0.5f, UiStyle.Spacing);
            // What pauses the game, kind by kind, two to a row.
            TextMeshProUGUI pauseHead = UiStyle.CreateText("PauseHead", options, UiStyle.SmallSize, UiStyle.MutedInk);
            pauseHead.text = Strings.Get("menu.pauseFor");
            RectTransform pauses = UiStyle.CreateRect("PauseKinds", options);
            GridLayoutGroup grid = pauses.gameObject.AddComponent<GridLayoutGroup>();
            _pauseGrid = grid;
            grid.cellSize = new Vector2(PauseCellWidth, RowHeight);
            grid.spacing = new Vector2(UiStyle.Spacing, UiStyle.Spacing);
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 2;
            UiStyle.SizeWithText(pauses.gameObject, 2f * PauseCellWidth + UiStyle.Spacing,
                3f * RowHeight + 2f * UiStyle.Spacing);
            foreach (PauseKind kind in PauseKinds)
            {
                PauseKind k = kind;
                Button b = AddButton(pauses, "", PauseCellWidth, UiStyle.Daub, UiStyle.TimberDark, Lever.SetPauseOnDecisions,
                    () => TogglePause(k), RowHeight);
                b.GetComponentInChildren<TextMeshProUGUI>(true).fontSize = UiStyle.SmallSize;
                UiTip.Set(b, PauseTip(k));
                _pauseButtons[(int)k] = b;
            }
            _dayNight = AddButton(options, "", 160f, UiStyle.Daub, UiStyle.TimberDark, Lever.SetDayNight, ToggleDayNight, RowHeight);
            _dayNight.GetComponentInChildren<TextMeshProUGUI>(true).fontSize = UiStyle.SmallSize;
            _hints = AddButton(options, "", 160f, UiStyle.Daub, UiStyle.TimberDark, Lever.SetHints, ToggleHints, RowHeight);
            _hints.GetComponentInChildren<TextMeshProUGUI>(true).fontSize = UiStyle.SmallSize;
            UiTip.Set(_hints, Strings.Get("menu.hintsTip"));
            ShowOptions();
            BuildVolumes(inner);

            // The report: one line, always there, so the menu keeps its height whatever it says.
            _feedback = UiStyle.CreateText("Feedback", inner, UiStyle.SmallSize, UiStyle.Ink, FontStyles.Italic);
            _feedback.textWrappingMode = TextWrappingModes.Normal;
            _feedback.overflowMode = TextOverflowModes.Truncate;
            _feedback.raycastTarget = true;
            UiStyle.SizeWithText(_feedback.gameObject, -1f, RowHeight);
            _feedbackHover = _feedback.gameObject.AddComponent<UiHover>();

            RectTransform note = UiStyle.CreateRect("FeedbackDetail", _feedback.transform);
            note.anchorMin = note.anchorMax = new Vector2(0f, 0f);
            note.pivot = new Vector2(0f, 1f);
            note.sizeDelta = new Vector2(SetupWidth, 0f);
            _boxes.Add(note);
            Canvas over = note.gameObject.AddComponent<Canvas>();
            over.overrideSorting = true;
            over.sortingOrder = 30;
            RectTransform noteBox = UiStyle.DecoratePanel(note.gameObject, UiStyle.PanelFill, fitContent: true);
            UiStyle.AddVerticalStack(noteBox.gameObject, UiStyle.Padding * 0.5f, 0f);
            _feedbackDetail = UiStyle.CreateText("Text", noteBox, UiStyle.SmallSize, UiStyle.Ink);
            _feedbackDetail.raycastTarget = false;
            _feedbackHover.Note = note.gameObject;
            _feedbackHover.HasContent = false;
            note.gameObject.SetActive(false);

            BuildSetup();
            BuildConfirm();
            ChooseSlot(0);
        }

        private void BuildSetup()
        {
            // Beside the menu (to its left: the menu stands at the right edge), outside its layout and over everything, so opening it moves nothing.
            RectTransform box = UiStyle.CreateRect("NewGameSetup", transform);
            box.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            box.anchorMin = box.anchorMax = new Vector2(0f, 1f);
            box.pivot = new Vector2(1f, 1f);
            box.anchoredPosition = new Vector2(-UiStyle.Spacing, 0f);
            box.sizeDelta = new Vector2(SetupWidth, 0f);
            _boxes.Add(box);
            Canvas over = box.gameObject.AddComponent<Canvas>();
            over.overrideSorting = true;
            over.sortingOrder = 30;
            box.gameObject.AddComponent<GraphicRaycaster>();
            RectTransform inner = UiStyle.DecoratePanel(box.gameObject, UiStyle.PanelFill, fitContent: true);
            UiStyle.AddVerticalStack(inner.gameObject, UiStyle.Padding, UiStyle.Spacing);

            TextMeshProUGUI title = UiStyle.CreateText("Title", inner, UiStyle.BodySize, UiStyle.Ink, FontStyles.Bold);
            title.text = Strings.Get("menu.newWorldTitle");
            TextMeshProUGUI warn = UiStyle.CreateText("Warning", inner, UiStyle.SmallSize, UiStyle.RefusalInk);
            _setupWarning = warn.gameObject;
            warn.text = Strings.Get("menu.newWorldWarn");

            RectTransform seedRow = UiStyle.CreateRect("SeedRow", inner);
            UiStyle.AddHorizontalRun(seedRow.gameObject, 0f, UiStyle.Spacing);
            TextMeshProUGUI seedLabel = UiStyle.CreateText("Label", seedRow, UiStyle.SmallSize, UiStyle.Ink, FontStyles.Bold);
            seedLabel.text = Strings.Get("menu.seed");
            seedLabel.textWrappingMode = TextWrappingModes.NoWrap;
            UiStyle.SizeWithText(seedLabel.gameObject, SetupLabelWidth, RowHeight);
            _seed = CreateField(seedRow, 140f);
            AddButton(seedRow, Strings.Get("menu.newSeed"), 50f, UiStyle.Daub, UiStyle.TimberDark, Lever.SetNewGameSeed, RollSeed, RowHeight);

            _tellerLabel = AddChoiceRow(inner, "Storyteller", Strings.Get("menu.storyteller"), Lever.ChooseNewGameStoryteller, NextTeller);
            _levelLabel = AddChoiceRow(inner, "Difficulty", Strings.Get("menu.difficulty"), Lever.ChooseNewGameDifficulty, NextDifficulty);
            _setupNote = UiStyle.CreateText("About", inner, UiStyle.SmallSize, UiStyle.MutedInk, FontStyles.Italic);

            RectTransform actions = UiStyle.CreateRect("Actions", inner);
            UiStyle.AddHorizontalRun(actions.gameObject, 0f, UiStyle.Spacing);
            AddButton(actions, Strings.Get("menu.start"), 96f, UiStyle.Plank, UiStyle.Plaster, Lever.NewGame, NewGame);
            AddButton(actions, Strings.Get("menu.cancel"), 80f, UiStyle.Thatch, UiStyle.TimberDark, Lever.CancelNewGame, CancelNewGame);

            _setup = box.gameObject;
            _setup.SetActive(false);
        }

        private TextMeshProUGUI AddChoiceRow(Transform parent, string name, string shownName, Lever lever, UnityEngine.Events.UnityAction next)
        {
            RectTransform row = UiStyle.CreateRect(name + "Row", parent);
            UiStyle.AddHorizontalRun(row.gameObject, 0f, UiStyle.Spacing);
            TextMeshProUGUI label = UiStyle.CreateText("Label", row, UiStyle.SmallSize, UiStyle.Ink, FontStyles.Bold);
            label.text = shownName;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            UiStyle.SizeWithText(label.gameObject, SetupLabelWidth, RowHeight);
            Button button = AddButton(row, "", 196f, UiStyle.Daub, UiStyle.TimberDark, lever, next, RowHeight);
            TextMeshProUGUI shown = button.GetComponentInChildren<TextMeshProUGUI>();
            shown.fontSize = UiStyle.SmallSize;
            return shown;
        }

        private static TMP_InputField CreateField(Transform parent, float width)
        {
            RectTransform rect = UiStyle.CreateRect("Field", parent);
            UiStyle.AddFill(rect.gameObject, UiStyle.Plaster);
            UiStyle.SizeWithText(rect.gameObject, width, RowHeight);
            // TMP's field scrolls its text inside a masked viewport.
            RectTransform area = UiStyle.CreateRect("TextArea", rect);
            UiStyle.Stretch(area, 4f);
            area.gameObject.AddComponent<RectMask2D>();
            TextMeshProUGUI text = UiStyle.CreateText("Text", area, UiStyle.SmallSize, UiStyle.Ink);
            UiStyle.Stretch((RectTransform)text.transform, 0f);
            text.richText = false;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.alignment = TextAlignmentOptions.Left;
            TMP_InputField field = rect.gameObject.AddComponent<TMP_InputField>();
            field.textViewport = area;
            field.textComponent = text;
            field.richText = false;
            field.characterLimit = 40;
            return field;
        }

        /// <summary>Attaches the harness. With none in the scene there is no path, so nothing is offered.</summary>
        public void Bind(SimHarness harness)
        {
            Build();
            _harness = harness;
            gameObject.SetActive(harness != null);
        }

        // ---- options ----

        private Button _dayNight;
        private readonly Slider[] _volumes = new Slider[AudioVolumes.BusCount];
        private readonly TextMeshProUGUI[] _volumeTexts = new TextMeshProUGUI[AudioVolumes.BusCount];

        /// <summary>The five sound groups' sliders, in <see cref="AudioBus"/> order, named as the player reads them.</summary>
        public static readonly string[] VolumeNames = { "Master", "Music", "Ambience", "World", "UI" };

        // One row a group: its name, a slider and the value, read from and written to AudioVolumes (per user).
        private void BuildVolumes(RectTransform inner)
        {
            RectTransform box = UiStyle.CreateRect("Volumes", inner);
            UiStyle.AddVerticalStack(box.gameObject, UiStyle.Padding * 0.5f, 2f);
            for (int i = 0; i < AudioVolumes.BusCount; i++)
            {
                var bus = (AudioBus)i;
                RectTransform row = UiStyle.CreateRect("Volume_" + VolumeNames[i], box);
                UiStyle.AddHorizontalRun(row.gameObject, 0f, UiStyle.Spacing);
                UiStyle.SizeWithText(row.gameObject, -1f, RowHeight - 4f);
                TextMeshProUGUI name = UiStyle.CreateText("Name", row, UiStyle.SmallSize, UiStyle.Ink);
                name.text = Strings.Get("menu.volume." + VolumeNames[i]);
                UiStyle.SizeWithText(name.gameObject, 76f, -1f);
                Slider slider = UiStyle.CreateSlider("Slider", row, 140f, RowHeight - 8f);
                UiLever.Tag(slider, Lever.SetVolume);
                slider.SetValueWithoutNotify(AudioVolumes.Get(bus));
                slider.onValueChanged.AddListener(value => SetVolume(bus, value));
                _volumes[i] = slider;
                _volumeTexts[i] = UiStyle.CreateText("Value", row, UiStyle.SmallSize, UiStyle.MutedInk);
                UiStyle.SizeWithText(_volumeTexts[i].gameObject, 44f, -1f);
                _volumeTexts[i].text = VolumeText(AudioVolumes.Get(bus));
            }
        }

        /// <summary>"80%".</summary>
        public static string VolumeText(float value) =>
            Strings.Format("percent", Mathf.RoundToInt(Mathf.Clamp01(value) * 100f).ToString(CultureInfo.InvariantCulture));

        /// <summary>Sets <paramref name="bus"/>'s volume, as its slider does.</summary>
        public void SetVolume(AudioBus bus, float value)
        {
            AudioVolumes.Set(bus, value);
            int i = (int)bus;
            if (_volumes[i] == null) return;
            _volumes[i].SetValueWithoutNotify(AudioVolumes.Get(bus));
            _volumeTexts[i].text = VolumeText(AudioVolumes.Get(bus));
        }

        /// <summary>The value shown beside <paramref name="bus"/>'s slider.</summary>
        public string ShownVolume(AudioBus bus) => _volumeTexts[(int)bus] != null ? _volumeTexts[(int)bus].text : null;

        public static string PauseOnDecisionsName => Strings.Get("menu.pauseOnDecisions");
        private const float PauseCellWidth = 128f;

        /// <summary>The kinds in the menu's order.</summary>
        public static readonly PauseKind[] PauseKinds =
            { PauseKind.Raid, PauseKind.Letter, PauseKind.Treaty, PauseKind.EraPath, PauseKind.Trader, PauseKind.Research };

        private readonly Button[] _pauseButtons = new Button[6];

        /// <summary>A kind's short name on its toggle: "Raids: on".</summary>
        public static string PauseName(PauseKind kind) => kind switch
        {
            PauseKind.Raid or PauseKind.Letter or PauseKind.Trader or PauseKind.Treaty or PauseKind.Research
                or PauseKind.EraPath => Strings.Get("menu.pause." + kind),
            _ => kind.ToString(),
        };

        public static string PauseTip(PauseKind kind) => kind switch
        {
            PauseKind.Raid or PauseKind.Letter or PauseKind.Trader or PauseKind.Treaty or PauseKind.Research
                or PauseKind.EraPath => Strings.Get("menu.pauseTip." + kind),
            _ => string.Empty,
        };

        /// <summary>A kind's toggle as drawn, or null before the menu is built.</summary>
        public string ShownPause(PauseKind kind) =>
            _pauseButtons[(int)kind] != null ? _pauseButtons[(int)kind].GetComponentInChildren<TextMeshProUGUI>(true).text : null;

        /// <summary>Flips whether <paramref name="kind"/> pauses the game, as its button does.</summary>
        public void TogglePause(PauseKind kind)
        {
            HostOptions.SetPauseOn(kind, !HostOptions.PauseOn(kind));
            ShowOptions();
        }
        public static string DayNightName => Strings.Get("menu.dayNight");
        public static string HintsName => Strings.Get("menu.hints");

        private Button _hints;

        public string ShownHints => _hints != null ? _hints.GetComponentInChildren<TextMeshProUGUI>(true).text : null;

        /// <summary>Flips <see cref="HostOptions.Hints"/>, as its button does.</summary>
        public void ToggleHints()
        {
            HostOptions.Hints = !HostOptions.Hints;
            ShowOptions();
        }

        public string ShownDayNight => _dayNight != null ? _dayNight.GetComponentInChildren<TextMeshProUGUI>(true).text : null;

        /// <summary>Flips <see cref="HostOptions.DayNight"/>, as its button does.</summary>
        public void ToggleDayNight()
        {
            HostOptions.DayNight = !HostOptions.DayNight;
            ShowOptions();
        }

        /// <summary>Redraws the option buttons from the saved settings (the hint card can turn hints off).</summary>
        public void ShowOptions()
        {
            foreach (PauseKind k in PauseKinds)
                _pauseButtons[(int)k].GetComponentInChildren<TextMeshProUGUI>(true).text = HostOptions.ToggleText(PauseName(k), HostOptions.PauseOn(k));
            _dayNight.GetComponentInChildren<TextMeshProUGUI>(true).text = HostOptions.ToggleText(DayNightName, HostOptions.DayNight);
            _hints.GetComponentInChildren<TextMeshProUGUI>(true).text = HostOptions.ToggleText(HintsName, HostOptions.Hints);
        }

        // ---- slots ----

        /// <summary>Makes <paramref name="slot"/> the one Save, Load, F5 and F9 use.</summary>
        public void ChooseSlot(int slot) => Choose(Mathf.Clamp(slot, 0, SlotCount - 1));

        /// <summary>Makes autosave <paramref name="index"/> (0-based) the one Load and F9 use.</summary>
        public void ChooseAutosave(int index) => Choose(SlotCount + Mathf.Clamp(index, 0, SimHarness.AutosaveCount - 1));

        private void Choose(int slot)
        {
            _slot = slot;
            for (int i = 0; i < _slotButtons.Length; i++)
            {
                if (_slotButtons[i] == null) continue;
                ((Image)_slotButtons[i].targetGraphic).color = i == _slot ? UiStyle.Thatch : UiStyle.Daub;
            }
            RefreshSlotInfo();
        }

        private void RefreshSlotInfo()
        {
            string path = SavePath;
            DateTime? at = path != null && File.Exists(path) ? File.GetLastWriteTime(path) : (DateTime?)null;
            _slotInfo.text = SlotInfoText(SlotName(_slot), at, DateTime.Now);
        }

        // ---- asking before a slot is overwritten or the running world replaced ----

        private GameObject _confirm;
        private TextMeshProUGUI _confirmText;
        private Button _confirmSave;
        private Button _confirmLoad;
        private bool _askingLoad;

        public bool Asking => _confirm != null && _confirm.activeSelf;

        public string ShownQuestion => Asking ? _confirmText.text : null;

        private void BuildConfirm()
        {
            RectTransform box = UiStyle.CreateRect("Confirm", transform);
            box.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            box.anchorMin = box.anchorMax = new Vector2(0f, 1f);
            box.pivot = new Vector2(1f, 1f);
            box.anchoredPosition = new Vector2(-UiStyle.Spacing, 0f);
            box.sizeDelta = new Vector2(SetupWidth, 0f);
            _boxes.Add(box);
            Canvas over = box.gameObject.AddComponent<Canvas>();
            over.overrideSorting = true;
            over.sortingOrder = 30;
            box.gameObject.AddComponent<GraphicRaycaster>();
            RectTransform inner = UiStyle.DecoratePanel(box.gameObject, UiStyle.PanelFill, fitContent: true);
            UiStyle.AddVerticalStack(inner.gameObject, UiStyle.Padding, UiStyle.Spacing);
            _confirmText = UiStyle.CreateText("Question", inner, UiStyle.SmallSize, UiStyle.Ink);
            RectTransform actions = UiStyle.CreateRect("Actions", inner);
            UiStyle.AddHorizontalRun(actions.gameObject, 0f, UiStyle.Spacing);
            _confirmSave = AddButton(actions, Strings.Get("menu.overwrite"), 96f, UiStyle.Plank, UiStyle.Plaster, Lever.SaveGame, Save);
            _confirmLoad = AddButton(actions, Strings.Get("menu.load"), 96f, UiStyle.Plank, UiStyle.Plaster, Lever.LoadGame, Load);
            AddButton(actions, Strings.Get("menu.cancel"), 80f, UiStyle.Thatch, UiStyle.TimberDark, Lever.CancelSaveOrLoad, CancelAsk);
            _confirm = box.gameObject;
            _confirm.SetActive(false);
        }

        /// <summary>What the box asks before a save writes over <paramref name="slotName"/>, last written
        /// <paramref name="when"/> (<see cref="WhenText"/>; null leaves it out).</summary>
        public static string SaveQuestion(string slotName, string when) => when != null
            ? Strings.Format("menu.overwriteAskWhen", slotName, when)
            : Strings.Format("menu.overwriteAsk", slotName);

        /// <summary>What the box asks before a load replaces the running world. The warning about lost progress is
        /// there only when some would be lost (<paramref name="losesProgress"/>): not from the title, whose world is the
        /// backdrop, and not straight after a save.</summary>
        public static string LoadQuestion(string slotName, bool losesProgress = true) =>
            Strings.Format(losesProgress ? "menu.loadAsk" : "menu.loadAskSaved", slotName);

        /// <summary>Whether a load now would lose play since the last save (<see cref="SimHarness.HasUnsavedProgress"/>);
        /// never on the title (<see cref="UiShell.TitleShowing"/>).</summary>
        public bool LoadLosesProgress => _harness != null && !UiShell.TitleShowing && _harness.HasUnsavedProgress;

        /// <summary>Save (the button, F5): straight in to an empty slot, else asks first. A second F5 while it
        /// asks is the yes.</summary>
        public void AskSave()
        {
            if (_harness == null) return;
            if (OnAutosave) { ShowReport(AutosaveIsLoadOnly, false); return; }
            if (Asking && !_askingLoad) { Save(); return; }
            if (!File.Exists(SavePath)) { Save(); return; }
            CancelNewGame();
            _askingLoad = false;
            _confirmText.text = SaveQuestion(SlotName(_slot), WhenText(File.GetLastWriteTime(SavePath), DateTime.Now));
            _confirmSave.gameObject.SetActive(true);
            _confirmLoad.gameObject.SetActive(false);
            _confirm.SetActive(true);
        }

        /// <summary>Load (the button, F9): asks first, since it ends the running world. A second F9 is the yes.</summary>
        public void AskLoad()
        {
            if (_harness == null) return;
            if (Asking && _askingLoad) { Load(); return; }
            CancelNewGame();
            _askingLoad = true;
            _confirmText.text = LoadQuestion(SlotName(_slot), LoadLosesProgress);
            _confirmSave.gameObject.SetActive(false);
            _confirmLoad.gameObject.SetActive(true);
            _confirm.SetActive(true);
        }

        public void CancelAsk()
        {
            if (_confirm != null) _confirm.SetActive(false);
        }

        public void Save()
        {
            CancelAsk();
            if (_harness == null) return;
            if (OnAutosave) { ShowReport(AutosaveIsLoadOnly, false); return; }
            Show(_harness.SaveGame(SavePath));
            RefreshSlotInfo();
        }

        public void Load()
        {
            CancelAsk();
            if (_harness == null) return;
            if (RunBusy != null) RunBusy(LoadingVeil.LoadingLine(SlotName(_slot)), LoadNow);
            else LoadNow();
        }

        private void LoadNow()
        {
            bool ok = _harness.LoadGame(SavePath);
            if (ok) Reframe();
            Show(ok);
            if (ok) WorldChanged?.Invoke();
        }

        // ---- new game ----

        /// <summary>Opens the setup box with the running story's seed, storyteller and difficulty, or closes it.</summary>
        public void OpenSetup()
        {
            Build();
            CancelAsk();
            if (_setup.activeSelf)
            {
                CancelNewGame();
                return;
            }
            StorytellerView story = GodViewSnapshot.Capture().Storyteller;
            _teller = story.Current?.DefName;
            _level = story.CurrentDifficulty?.DefName;
            // A fresh seed, not the running one: Start with the box untouched made the same world again, so the
            // playtest's every new game was the same settlement under the same name. To replay a world, type its seed.
            _seed.text = FreshSeed(new System.Random());
            RenderChoices(story);
            _setup.SetActive(true);
        }

        public void CancelNewGame()
        {
            if (_setup != null) _setup.SetActive(false);
        }

        /// <summary>A fresh seed in the box.</summary>
        public void RollSeed() => _seed.text = FreshSeed(new System.Random());

        /// <summary>The next storyteller in the box.</summary>
        public void NextTeller()
        {
            StorytellerView story = GodViewSnapshot.Capture().Storyteller;
            var handles = new string[story.Storytellers.Count];
            for (int i = 0; i < handles.Length; i++) handles[i] = story.Storytellers[i].DefName;
            int next = NextIndex(_teller, handles);
            if (next >= 0) _teller = handles[next];
            RenderChoices(story);
        }

        /// <summary>The next difficulty in the box.</summary>
        public void NextDifficulty()
        {
            StorytellerView story = GodViewSnapshot.Capture().Storyteller;
            var handles = new string[story.Difficulties.Count];
            for (int i = 0; i < handles.Length; i++) handles[i] = story.Difficulties[i].DefName;
            int next = NextIndex(_level, handles);
            if (next >= 0) _level = handles[next];
            RenderChoices(story);
        }

        private void RenderChoices(StorytellerView story)
        {
            StorytellerOption teller = null;
            foreach (StorytellerOption o in story.Storytellers) if (o.DefName == _teller) teller = o;
            DifficultyOption level = null;
            foreach (DifficultyOption o in story.Difficulties) if (o.DefName == _level) level = o;
            _tellerLabel.text = teller != null ? teller.Label : Strings.Get("menu.asNow");
            _levelLabel.text = level != null ? level.Label : Strings.Get("menu.asNow");
            string about = teller != null ? teller.Description : "";
            if (level != null && !string.IsNullOrEmpty(level.Description)) about += (about.Length > 0 ? " " : "") + level.Description;
            _setupNote.text = about;
            _setupNote.gameObject.SetActive(about.Length > 0);
        }

        /// <summary>
        /// Starts the new world: with the setup box's seed when it was opened, then asks the new story for the
        /// chosen storyteller and difficulty (the running one's when nothing was chosen).
        /// </summary>
        public void NewGame()
        {
            if (_harness == null) return;
            StorytellerView story = GodViewSnapshot.Capture().Storyteller;
            string teller = SetupOpen && _teller != null ? _teller : story.Current?.DefName;
            string level = SetupOpen && _level != null ? _level : story.CurrentDifficulty?.DefName;
            if (SetupOpen && !string.IsNullOrWhiteSpace(_seed.text)) _harness.Seed = _seed.text.Trim();
            CancelNewGame();
            if (RunBusy != null) RunBusy(LoadingVeil.NewWorldLine, () => StartNewGame(teller, level));
            else StartNewGame(teller, level);
        }

        private void StartNewGame(string teller, string level)
        {
            _harness.StartGame();
            if (!_harness.Running)
            {
                Show(false);
                return;
            }
            Reframe();
            Show(true);
            if (teller != null) Keep(GodCommands.SetStoryteller(teller));
            if (level != null) Keep(GodCommands.SetDifficulty(level));
            WorldChanged?.Invoke();
        }

        /// <summary>Whether the setup box warns that the running world ends. Off on the title, where the world
        /// behind it is only the backdrop.</summary>
        public void ShowSetupWarning(bool show)
        {
            Build();
            _setupWarning.SetActive(show);
        }

        // ---- continue ----

        /// <summary>The newest of <paramref name="savedAt"/> (null for no file), by index; -1 when there is none.</summary>
        public static int Newest(DateTime?[] savedAt)
        {
            int best = -1;
            for (int i = 0; i < savedAt.Length; i++)
                if (savedAt[i].HasValue && (best < 0 || savedAt[i].Value > savedAt[best].Value)) best = i;
            return best;
        }

        /// <summary>The newest save among the slots and the autosaves, as a slot index (autosaves from
        /// <see cref="SlotCount"/> on); -1 for none.</summary>
        public int NewestSlot()
        {
            var at = new DateTime?[SlotCount + SimHarness.AutosaveCount];
            for (int i = 0; i < at.Length; i++)
            {
                string path = i < SlotCount ? SlotPath(i) : _harness != null ? _harness.AutosavePath(i - SlotCount) : null;
                if (path != null && File.Exists(path)) at[i] = File.GetLastWriteTime(path);
            }
            return Newest(at);
        }

        /// <summary>The title's line about what Continue loads, or null when there is nothing to continue.</summary>
        public string ContinueInfo()
        {
            int slot = NewestSlot();
            if (slot < 0) return null;
            string path = slot < SlotCount ? SlotPath(slot) : _harness.AutosavePath(slot - SlotCount);
            return SlotInfoText(SlotName(slot), File.GetLastWriteTime(path), DateTime.Now);
        }

        /// <summary>Continue: chooses the newest save and loads it, as Load does. False when there is none.</summary>
        public bool Continue()
        {
            Build();
            int slot = NewestSlot();
            if (slot < 0) return false;
            if (slot < SlotCount) ChooseSlot(slot); else ChooseAutosave(slot - SlotCount);
            Load();
            return true;
        }

        /// <summary>Adds the core's answer to a carried-over choice to the report; "already" says nothing new.</summary>
        private void Keep(GodCommandResult result)
        {
            if (result.Outcome == GodCommandOutcome.NoChange) return;
            _feedback.text += " " + result.Reason;
            _feedbackDetail.text += " " + result.Reason;
            if (result.Outcome != GodCommandOutcome.Done) _feedback.color = UiStyle.RefusalInk;
        }

        /// <summary>A new or loaded world is not where the camera was looking: put it back on the settlers.</summary>
        private void Reframe()
        {
            IsoCamera camera = Camera;
            if (camera != null) camera.ReframeOnSettlement();
        }

        private void Show(bool ok) => ShowReport(_harness.Status, ok);

        /// <summary>Puts <paramref name="status"/> on the report line, the slot's name for its file, and the
        /// whole of it on the hover. Public so a test can report without writing a save.</summary>
        public void ShowReport(string status, bool ok)
        {
            Build();
            status = status ?? "";
            _feedback.text = ShortReport(status, SavePath, SlotName(_slot));
            _feedback.color = ok ? UiStyle.Ink : UiStyle.RefusalInk;
            _feedbackDetail.text = status;
            _feedbackHover.HasContent = status.Length > 0;
        }

        public static string SettingsTip => Strings.Get("menu.settingsTip");
        public static string ExitToTitleTip => Strings.Get("menu.exitToTitleTip");
        public static string QuitTip => Strings.Get("menu.quitTip");

        private Button _settingsButton;
        private Button _titleButton;
        private Button _quitButton;

        /// <summary>The second row's buttons (Settings, Title, Quit), for tests.</summary>
        public Button SettingsButton => _settingsButton;
        public Button TitleButton => _titleButton;
        public Button QuitButton => _quitButton;

        // A square-ish button with an Actions glyph and its word on hover; the word on its face where the art is missing.
        private static Button AddMarkButton(Transform parent, string glyph, string word, Lever lever,
            UnityEngine.Events.UnityAction action, string tip)
        {
            Button button = AddButton(parent, word, 86f, UiStyle.Daub, UiStyle.TimberDark, lever, action);
            TextMeshProUGUI label = button.GetComponentInChildren<TextMeshProUGUI>(true);
            label.fontSize = UiStyle.SmallSize;
            Sprite sprite = UiArt.Icon(UiArt.Actions, glyph);
            if (sprite != null)
            {
                UiGlyph.Set(button, label, sprite, UiStyle.TimberDark, 5f);
                UiStyle.SizeWithText(button.gameObject, 40f, ButtonHeight);
            }
            UiTip.Set(button, tip);
            return button;
        }

        private GridLayoutGroup _pauseGrid;
        private readonly System.Collections.Generic.List<RectTransform> _boxes = new System.Collections.Generic.List<RectTransform>();

        /// <summary>
        /// Lays the menu out for the text size in force (<see cref="UiStyle.TextScale"/>): its buttons and labels are
        /// pinned with <see cref="UiStyle.SizeWithText"/> and grow on their own; the pause grid's cells and the boxes
        /// that hang beside the menu (new world, confirm, the report's detail) are sized here. At 120% "New game" was
        /// cut and "Auto 1", "Auto 2" and "Ambience" wrapped into their neighbours (DougPC, PR 87). The shell widens
        /// the menu's window and calls this at build and on every text-size change.
        /// </summary>
        public void LayOut()
        {
            Build();
            if (_pauseGrid != null)
            {
                _pauseGrid.cellSize = new Vector2(UiStyle.WithText(PauseCellWidth), UiStyle.WithText(RowHeight));
                LayoutRebuilder.MarkLayoutForRebuild((RectTransform)_pauseGrid.transform);
            }
            foreach (RectTransform box in _boxes)
                if (box != null) box.sizeDelta = new Vector2(UiStyle.WithText(SetupWidth), box.sizeDelta.y);
        }

        private static Button AddButton(Transform parent, string text, float width, Color fill, Color ink, Lever lever,
            UnityEngine.Events.UnityAction action, float height = ButtonHeight)
        {
            Button button = UiStyle.CreateButton(text, parent, fill, ink, out TextMeshProUGUI label);
            label.text = text;
            UiStyle.SizeWithText(button.gameObject, width, height);
            UiLever.Tag(button, lever);
            button.onClick.AddListener(action);
            return button;
        }
    }
}
