// The UI-dusk round's screens, drawn by the real shell in a live Editor in play mode, each at 1280x720 and 1920x1080:
//   unity command run_script --file tools/unity/StageDusk.cs --entry StageDusk.Run --args '["<outDir>","<label>","<scene,scene or empty for all>"]'
//   then poll: unity command eval 'return System.AppDomain.CurrentDomain.GetData("StageDusk");'
// Load a game first (the playtest-4 Bronze save, H:/dev/_builds/playtest4/playtest4-slot3-bronze.xml). Scenes:
//   hud        the first citizen's cell selected and their card open, as a click on them does (VS 10)
//   roster     the Citizens screen
//   decision   the map after a quest offer arrived through the storyteller's own GiveQuest incident
//   letters    the Letters screen with that offer waiting
//   title      the title screen over the world (round 2)
//   newworld   the title with New world's setup box open
//   guide      the first-steps guide at its first step, and the Food figure's tooltip (the player's own
//              guide progress is put back after)
//   pick       the research pick: the scholars' project finished in place and their next taken, as the works tick
//              does, then the decision opened (changes the running game; autosave is off while staging)
//   menu       the game menu open, with its volume sliders (round 2)
// One-shot actions (the quest offer) are done once, before the first size. Captures <outDir>/<label>_<scene>_<w>.png
// and writes what each scene showed to <label>_notes.txt. Adds a "dusk720" Game view size while it runs and removes it.
// Not compiled into the project: run_script compiles it in memory.
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using SimWorld.God.View;
using SimWorld.Map.View;
using SimWorldHost;
using SimWorldHost.UI;
using UnityEditor;
using UnityEngine;

public static class StageDusk
{
    private static readonly string[] AllScenes = { "hud", "roster", "decision", "letters", "stone", "bronze", "industrial", "title", "newworld", "menu", "guide", "pick", "erapath" };
    private static string[] Scenes = AllScenes;
    private static readonly Vector2Int[] Sizes = { new Vector2Int(1280, 720), new Vector2Int(1920, 1080) };
    private const string SizeName = "dusk720";

    private static string _outDir, _label;
    private static int _citizen;
    private static UiShell _shell;
    private static SimHarness _harness;
    private static IsoCamera _cam;
    private static int _scene, _size, _phase, _frame, _oldSizeIndex, _addedIndex = -1;
    private static readonly StringBuilder Notes = new StringBuilder();
    private static readonly HashSet<string> Done = new HashSet<string>();

    public static string Run(string outDir, string label, string only)
    {
        Scenes = string.IsNullOrEmpty(only) ? AllScenes : only.Split(',');
        if (!Application.isPlaying) return "not in play mode";
        _shell = Object.FindAnyObjectByType<UiShell>();
        _harness = Object.FindAnyObjectByType<SimHarness>();
        _cam = Object.FindAnyObjectByType<IsoCamera>();
        if (_shell == null || _harness == null || _cam == null) return "no shell yet";
        MapViewSnapshot map = MapViewSnapshot.Capture();
        SettlementRoster roster = map.HasMap ? GodViewSnapshot.CitizensOf(map.Tile) : null;
        if (roster == null || roster.Citizens.Count < 2) return "no settlement with two citizens open";
        _citizen = roster.Citizens[0].ThingId;
        _outDir = outDir;
        _label = label;
        Directory.CreateDirectory(outDir);
        Notes.Clear();
        Done.Clear();
        _harness.AutosaveOn = false;
        _harness.Paused = true;
        _oldSizeIndex = SelectedSize();
        _scene = 0;
        _size = 0;
        _phase = 0;
        EditorApplication.update -= Tick;
        EditorApplication.update += Tick;
        Report("running");
        return "started on citizen " + _citizen;
    }

    private static void Report(string state) => System.AppDomain.CurrentDomain.SetData("StageDusk", state);

    private static void Tick()
    {
        if (!Application.isPlaying) { Finish("play mode ended"); return; }
        try { Step(); }
        catch (System.Exception e) { Finish("failed in " + Scenes[_scene] + ": " + e); }
    }

    private static void Step()
    {
        string scene = Scenes[_scene];
        Vector2Int size = Sizes[_size];
        switch (_phase)
        {
            case 0:
                SetSize(size.x, size.y);
                _frame = Time.frameCount;
                _phase = 1;
                return;
            case 1:
                if (Time.frameCount - _frame < 10) return;
                if (Done.Add(scene)) Once(scene);
                SetScene(scene);
                _frame = Time.frameCount;
                _phase = 2;
                return;
            case 2: // the shell settles over a few refreshes
                if (Time.frameCount - _frame < 40) return;
                if (scene != "pick") _shell.Notice.gameObject.SetActive(false);
                if (scene != "guide") _shell.FirstSteps.gameObject.SetActive(false);
                else UiTips.ShowNow(UiTip.Set(_shell.StatusBar.transform.Find("Stats/Food"), SettlementStatusBar.StatTips[1]),
                    RectTransformUtility.WorldToScreenPoint(null, _shell.StatusBar.transform.Find("Stats/Food").position));
                _frame = Time.frameCount;
                _phase = 3;
                return;
            case 3:
                if (Time.frameCount - _frame < 10) return;
                ScreenCapture.CaptureScreenshot(Path.Combine(_outDir, $"{_label}_{scene}_{size.x}.png"));
                Notes.AppendLine($"{scene} {size.x}x{size.y} (screen {Screen.width}x{Screen.height}): {Describe(scene)}");
                _frame = Time.frameCount;
                _phase = 4;
                return;
            case 4:
                if (Time.frameCount - _frame < 5) return;
                _phase = 0;
                if (++_size < Sizes.Length) return;
                _size = 0;
                if (++_scene < Scenes.Length) return;
                Finish("done");
                return;
        }
    }

    private static bool? _guideDone;
    private static int _guideStep;
    private static int? _hintsSeen;
    private static bool _hintsOn;

    // The player's own guide progress back, after the guide scene.
    private static void RestoreGuide()
    {
        if (_hintsSeen.HasValue)
        {
            HostOptions.HintsSeen = _hintsSeen.Value;
            HostOptions.Hints = _hintsOn;
            _hintsSeen = null;
            if (_shell != null) _shell.Hints.Dismiss();
        }
        if (!_guideDone.HasValue) return;
        HostOptions.FirstStepsDone = _guideDone.Value;
        HostOptions.GuideStep = _guideStep;
        _guideDone = null;
        if (_shell != null) _shell.FirstSteps.gameObject.SetActive(false);
    }

    private static void Finish(string state)
    {
        RestoreGuide();
        EditorApplication.update -= Tick;
        if (_harness != null) _harness.Paused = true;
        HoldTheme(false);
        if (_oldSizeIndex >= 0) SelectSize(_oldSizeIndex);
        RemoveAddedSize();
        if (_outDir != null) File.WriteAllText(Path.Combine(_outDir, $"{_label}_notes.txt"), Notes.ToString());
        Report(state);
    }

    // ---- the scenes ----

    private static void Once(string scene)
    {
        switch (scene)
        {
            case "decision":
            case "letters":
                if (!Done.Contains("decision") || scene == "decision") Notes.AppendLine("quest: " + OfferQuest());
                break;
        }
    }

    private static void SetScene(string scene)
    {
        HoldTheme(false);
        RestoreGuide();
        UiTips.Leave(UiTip.Set(_shell.StatusBar.transform.Find("Stats/Food"), SettlementStatusBar.StatTips[1]));
        _shell.CloseTitle();
        _shell.ClearSelection();
        _shell.Menu.CancelAsk();
        _shell.Menu.CancelNewGame();
        _shell.SetMenuOpen(false);
        _shell.SetBuildOpen(false);
        _shell.CitizenCard.Close();
        _shell.Citizen.Close();
        _shell.MakeRoomForCitizen();
        if (_shell.Register.Open != RegisterTab.None) _shell.RegisterTabs.Click(_shell.Register.Open);
        _shell.Edicts.SetOpen(false);
        if (_shell.StatusBar.GatesOpen) _shell.StatusBar.ToggleGates();
        _shell.EraBanner.gameObject.SetActive(false);
        _shell.EraPath.Close();
        _shell.BuildPanel.EndMode();
        if (_shell.Stock.Full) _shell.Stock.ToggleFull();
        _harness.Paused = true;
        MapRenderer.RoofsHidden = false;

        MapViewSnapshot map = MapViewSnapshot.Capture();
        switch (scene)
        {
            case "title":
                _shell.ShowTitle();
                return;
            case "newworld":
                _shell.ShowTitle();
                _shell.SetMenuOpen(true);
                _shell.Menu.OpenSetup();
                return;
            case "guide":
                if (_guideDone == null) { _guideDone = HostOptions.FirstStepsDone; _guideStep = HostOptions.GuideStep; }
                HostOptions.FirstStepsDone = false;
                HostOptions.GuideStep = 0;
                _shell.Refresh();
                return;
            case "pick":
                if (!GodViewSnapshot.Capture().Research.AwaitingResearchPick)
                {
                    var current = SimWorld.Research.ResearchAgenda.EnsureProject();
                    if (current != null) SimWorld.Sim.Find.ResearchManager.FinishProject(current);
                    SimWorld.Research.ResearchAgenda.EnsureProject();
                }
                _shell.Refresh();
                _shell.OpenDecision(new Decision(SimWorldHost.UI.DecisionKind.Research, "stage", "Pick the next research"));
                return;
            case "erapath":
                // The save predates era paths: open the era's choice as its turn would (the core's own handler).
                EraPathView path = GodViewSnapshot.Capture().Era.Path;
                if (path != null && !path.AwaitingChoice && !path.ChosenByPlayer)
                    SimWorld.Sim.Find.God.EraPaths.Notify_EraReached(SimWorld.Sim.Find.ResearchManager.CurrentEra);
                _shell.Refresh();
                _shell.OpenEraPath();
                Notes.AppendLine("erapath: " + (_shell.EraPath.Open ? string.Join(", ", _shell.EraPath.ShownPaths) : "no path page") + "; badge: " + _shell.StatusBar.ShownPath);
                return;
            case "menu":
                _shell.SetMenuOpen(true);
                return;
            case "hint":
                // A first-days hint at its moment: the first letter of the game, with no hint seen yet.
                if (!_hintsSeen.HasValue) { _hintsSeen = HostOptions.HintsSeen; _hintsOn = HostOptions.Hints; }
                HostOptions.HintsSeen = 0;
                HostOptions.Hints = true;
                _shell.Hints.Forget();
                _shell.Refresh();
                SimWorld.Sim.Find.LetterStack.ReceiveLetter(new SimWorld.Letters.StandardLetter
                    { def = SimWorld.Letters.LetterDefOf.NeutralEvent, label = "Wanderers sighted", text = "Travellers pass along the river." });
                _shell.Refresh();
                Notes.AppendLine("hint: " + _shell.Hints.Showing);
                return;
            case "hud":
            case "stone":
            case "bronze":
            case "industrial":
                foreach (PawnView p in map.Pawns)
                {
                    if (p.ThingId != _citizen) continue;
                    // The pawn a little left of centre, so the card pinned to its right has the room.
                    _cam.Pivot = new Vector3(p.Position.x + 3.5f, 0f, p.Position.z - 2.5f);
                    _cam.ViewSize = 10f;
                    _shell.PinCitizen(_citizen, new Vector2Int(p.Position.x, p.Position.z));
                }
                break;
            case "roster":
                _shell.OpenTab(RegisterTab.Citizens);
                break;
            case "decision":
                _cam.Recenter();
                break;
            case "letters":
                _shell.OpenTab(RegisterTab.Letters);
                break;
            case "sheet":
                _shell.ShowCitizen(_citizen);
                break;
            case "build":
                _shell.SetBuildOpen(true);
                break;
            case "edicts":
                _shell.ToggleEdicts();
                break;
            case "stock":
                if (!_shell.Stock.Full) _shell.Stock.ToggleFull();
                break;
            default:
                // "tab-Work", "tab-Chronicle", ...: any register screen, for the polish walk.
                if (scene.StartsWith("tab-", System.StringComparison.Ordinal))
                    _shell.OpenTab((RegisterTab)System.Enum.Parse(typeof(RegisterTab), scene.Substring(4)));
                break;
        }
        _shell.Refresh();
        // A new decision opens its letter; the decision scene is the card on the map, as after closing it.
        if (scene == "decision" && _shell.Register.Open != RegisterTab.None) _shell.RegisterTabs.Click(_shell.Register.Open);
        _shell.RefreshInspector();
        // A theme other than the era's: held against the shell's refresh until the capture is taken.
        UiTheme forced = scene == "stone" ? UiTheme.Stone : scene == "bronze" ? UiTheme.Dusk : scene == "industrial" ? UiTheme.Slate : null;
        if (forced != null)
        {
            HoldTheme(true);
            UiStyle.SetTheme(forced, _shell.transform);
            _shell.RegisterTabs.ShowOpen();
        }
    }

    // The shell sets the era's theme at each refresh; a long refresh interval keeps a forced one on screen.
    private static float _heldRefresh = -1f;

    private static void HoldTheme(bool hold)
    {
        if (_shell == null) return;
        FieldInfo field = typeof(UiShell).GetField("_refreshSeconds", BindingFlags.Instance | BindingFlags.NonPublic);
        if (hold && _heldRefresh < 0f)
        {
            _heldRefresh = (float)field.GetValue(_shell);
            field.SetValue(_shell, 100000f);
            // The refresh just taken already booked the next one at the old interval: push that one out too.
            typeof(UiShell).GetField("_nextRefresh", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(_shell, float.MaxValue);
        }
        else if (!hold && _heldRefresh >= 0f)
        {
            field.SetValue(_shell, _heldRefresh);
            typeof(UiShell).GetField("_nextRefresh", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(_shell, 0f);
            _heldRefresh = -1f;
            _shell.Refresh();
        }
    }

    /// <summary>The storyteller's own quest offer (IncidentWorker_GiveQuest), forced on the open settlement's map,
    /// so the letter is the core's real text. Falls back to saying why when no quest script can run.</summary>
    private static string OfferQuest()
    {
        var def = SimWorld.Defs.DefDatabase<SimWorld.Director.IncidentDef>.GetNamed("GiveQuest_Random");
        SimWorld.Director.IIncidentTarget civ = null;
        foreach (SimWorld.Director.IIncidentTarget t in SimWorld.Sim.Find.Storyteller.AllIncidentTargets)
        {
            if (t is SimWorld.Director.CivilizationTarget) { civ = t; break; }
        }
        if (civ == null) return "no civilization target";
        foreach (float points in new[] { 300f, 600f, 1200f, 2500f })
        {
            var parms = new SimWorld.Director.IncidentParms { target = civ, points = points, forced = true };
            if (def.Worker.TryExecute(parms))
            {
                var pending = GodViewSnapshot.Capture().PendingLetters;
                return $"offered at {points} points; pending letters {pending.Count}"
                    + (pending.Count > 0 ? ": " + pending[pending.Count - 1].Label : "");
            }
        }
        return "no quest script could run";
    }

    private static string Describe(string scene)
    {
        switch (scene)
        {
            case "roster":
                return string.Join(" / ", _shell.Register.Roster.ShownRows);
            case "letters":
                return string.Join(" // ", _shell.Register.Letters.ShownRows);
            default:
                return "theme " + UiStyle.Theme.Name + " :: era " + _shell.StatusBar.ShownEra + " :: decisions " + _shell.Decisions.Pending.Count
                    + " :: card " + _shell.CitizenCard.ShownName + " " + string.Join(" / ", _shell.CitizenCard.ShownReasons)
                    + " :: needs " + _shell.NeedsYou.ShownCount;
        }
    }

    // ---- the Game view's size, through the Editor's own size list ----

    private static readonly Assembly EditorAsm = typeof(Editor).Assembly;
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    private static object Group()
    {
        System.Type sizes = EditorAsm.GetType("UnityEditor.GameViewSizes");
        object inst = typeof(ScriptableSingleton<>).MakeGenericType(sizes).GetProperty("instance").GetValue(null);
        object groupType = sizes.GetProperty("currentGroupType").GetValue(inst);
        return sizes.GetMethod("GetGroup").Invoke(inst, new[] { groupType });
    }

    private static int SelectedSize()
    {
        System.Type gv = EditorAsm.GetType("UnityEditor.GameView");
        foreach (Object w in Resources.FindObjectsOfTypeAll(gv)) return (int)gv.GetProperty("selectedSizeIndex", Any).GetValue(w);
        return -1;
    }

    private static void SelectSize(int index)
    {
        System.Type gv = EditorAsm.GetType("UnityEditor.GameView");
        foreach (Object w in Resources.FindObjectsOfTypeAll(gv)) gv.GetProperty("selectedSizeIndex", Any).SetValue(w, index);
    }

    private static void SetSize(int w, int h)
    {
        object group = Group();
        System.Type gt = group.GetType();
        int total = (int)gt.GetMethod("GetTotalCount").Invoke(group, null);
        int index = -1;
        for (int i = 0; i < total && index < 0; i++)
        {
            object size = gt.GetMethod("GetGameViewSize").Invoke(group, new object[] { i });
            System.Type st = size.GetType();
            if ((int)st.GetProperty("width").GetValue(size) == w && (int)st.GetProperty("height").GetValue(size) == h
                && st.GetProperty("sizeType").GetValue(size).ToString() == "FixedResolution") index = i;
        }
        if (index < 0)
        {
            System.Type sizeType = EditorAsm.GetType("UnityEditor.GameViewSize");
            System.Type kind = EditorAsm.GetType("UnityEditor.GameViewSizeType");
            object size = System.Activator.CreateInstance(sizeType, System.Enum.Parse(kind, "FixedResolution"), w, h, SizeName);
            gt.GetMethod("AddCustomSize").Invoke(group, new[] { size });
            index = total;
            _addedIndex = index;
        }
        SelectSize(index);
    }

    private static void RemoveAddedSize()
    {
        if (_addedIndex < 0) return;
        object group = Group();
        group.GetType().GetMethod("RemoveCustomSize").Invoke(group, new object[] { _addedIndex });
        _addedIndex = -1;
    }
}
