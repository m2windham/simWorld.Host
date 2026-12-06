// The gear-view round's screens, drawn by the real shell in a live Editor in play mode, each at 1280x720 and 1920x1080:
//   unity command run_script --file tools/unity/StageGearView.cs --entry StageGearView.Run --args '["<outDir>","<label>",<citizenId>]'
//   then poll: unity command eval 'return System.AppDomain.CurrentDomain.GetData("StageGearView");'
// Load a game first (the playtest-4 Bronze save is the one this was written against). One step per scene, both sizes
// before the next scene, so a one-shot action (issue an edict, fire a quest offer, Reject it, an earthquake) is done
// once and seen at both sizes:
//   citizen_top, citizen_gear, citizen_end  the citizen panel on <citizenId>: its top (Spirits), its gear, its know-how
//   inspector                               the inspector on <citizenId>'s cell
//   cave                                    the inspector on an open cell under a cave ceiling
//   erapanel                                the era panel (its goal lines)
//   edicts                                  Break the sod issued, the drawer open on its reason
//   marks, work                             the Mark section (clear growth, carry first), the work grid
//   quest, questreject                      a quest offer letter (GiveQuest_Random at 100 points), then its Reject clicked
//   quake                                   an earthquake on the open settlement, its letter
//   speed5                                  speed 5 running, the top bar (the "(behind)" marker)
//   edicts_run                              the drawer again once time has run (its reason after ticks)
// Before the first scene it wears down the citizen's second piece of apparel to 40%, so a worn line shows.
// Captures <outDir>/<label>_<scene>_<w>.png and writes what each scene showed to <label>_notes.txt.
// Adds a "gear720" 1280x720 Game view size while it runs and removes it after, putting the old size back.
// Not compiled into the project: run_script compiles it in memory.
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using SimWorld.Defs;
using SimWorld.Map.View;
using SimWorldHost;
using SimWorldHost.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

public static class StageGearView
{
    private static readonly string[] Scenes =
    {
        "citizen_top", "citizen_gear", "citizen_end", "inspector", "cave", "erapanel", "edicts", "marks", "work",
        "quest", "questreject", "quake", "speed5", "edicts_run",
    };
    private static readonly Vector2Int[] Sizes = { new Vector2Int(1280, 720), new Vector2Int(1920, 1080) };
    private const string SizeName = "gear720";

    private static string _outDir, _label;
    private static int _citizen;
    private static UiShell _shell;
    private static SimHarness _harness;
    private static IsoCamera _cam;
    private static int _scene, _size, _phase, _frame, _oldSizeIndex, _addedIndex = -1;
    private static float _since;
    private static readonly StringBuilder Notes = new StringBuilder();
    private static readonly HashSet<string> Done = new HashSet<string>();

    public static string Run(string outDir, string label, int citizen)
    {
        if (!Application.isPlaying) return "not in play mode";
        _shell = Object.FindAnyObjectByType<UiShell>();
        _harness = Object.FindAnyObjectByType<SimHarness>();
        _cam = Object.FindAnyObjectByType<IsoCamera>();
        if (_shell == null || _harness == null || _cam == null) return "no shell yet";
        _outDir = outDir;
        _label = label;
        _citizen = citizen;
        Directory.CreateDirectory(outDir);
        Notes.Clear();
        Done.Clear();
        _harness.Paused = true;
        WearDown();
        _oldSizeIndex = SelectedSize();
        _scene = 0;
        _size = 0;
        _phase = 0;
        EditorApplication.update -= Tick;
        EditorApplication.update += Tick;
        Report("running");
        return "started";
    }

    private static void Report(string state) => System.AppDomain.CurrentDomain.SetData("StageGearView", state);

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
            case 0: // size the Game view, then let the canvases lay out at it
                SetSize(size.x, size.y);
                _frame = Time.frameCount;
                _phase = 1;
                return;
            case 1:
                if (Time.frameCount - _frame < 10) return;
                SetScene(scene, Done.Add(scene));
                _frame = Time.frameCount;
                _since = Time.realtimeSinceStartup;
                _phase = 2;
                return;
            case 2:
                if (Time.frameCount - _frame < 20) return;
                if (scene == "speed5" && Time.realtimeSinceStartup - _since < 4f) return;
                Settle(scene);
                _frame = Time.frameCount;
                _phase = 3;
                return;
            case 3: // a second layout pass after scrolling, then the shot
                if (Time.frameCount - _frame < 10) return;
                string path = Path.Combine(_outDir, $"{_label}_{scene}_{size.x}.png");
                ScreenCapture.CaptureScreenshot(path);
                Notes.AppendLine($"{scene} {size.x}x{size.y} (screen {Screen.width}x{Screen.height}): {Describe(scene)}");
                _frame = Time.frameCount;
                _phase = 4;
                return;
            case 4:
                if (Time.frameCount - _frame < 5) return;
                _phase = 0;
                if (++_size < Sizes.Length) return;
                _size = 0;
                if (scene == "speed5") _harness.Paused = true;
                if (++_scene < Scenes.Length) return;
                Finish("done");
                return;
        }
    }

    private static void Finish(string state)
    {
        EditorApplication.update -= Tick;
        if (_harness != null) _harness.Paused = true;
        if (_oldSizeIndex >= 0) SelectSize(_oldSizeIndex);
        RemoveAddedSize();
        if (_outDir != null) File.WriteAllText(Path.Combine(_outDir, $"{_label}_notes.txt"), Notes.ToString());
        Report(state);
    }

    // ---- the scenes ----

    private static void SetScene(string scene, bool first)
    {
        _shell.ClearSelection();
        _shell.Menu.CancelAsk();
        _shell.Citizen.Close();
        _shell.MakeRoomForCitizen();
        // Through the tab, as a player closes it, so the shell gives the right column (edicts, build) back.
        if (_shell.Register.Open != RegisterTab.None) _shell.RegisterTabs.Click(_shell.Register.Open);
        _shell.Edicts.SetOpen(false);
        if (_shell.StatusBar.GatesOpen) _shell.StatusBar.ToggleGates();
        _shell.Notice.gameObject.SetActive(false);
        _shell.FirstSteps.gameObject.SetActive(false);
        _shell.EraBanner.gameObject.SetActive(false);
        _shell.BuildPanel.ShowSection(BuildSection.Build);
        if (scene != "speed5") _harness.Paused = true;

        MapViewSnapshot map = MapViewSnapshot.Capture();
        switch (scene)
        {
            case "citizen_top":
            case "citizen_gear":
            case "citizen_end":
                _shell.OpenTab(RegisterTab.Citizens);
                _shell.ShowCitizen(_citizen);
                _shell.MakeRoomForCitizen();
                break;
            case "inspector":
                foreach (PawnView p in map.Pawns)
                {
                    if (p.ThingId != _citizen) continue;
                    Select(p.Position.x, p.Position.z);
                }
                break;
            case "cave":
                Vector2Int cave = CaveCell(map);
                Select(cave.x, cave.y);
                break;
            case "erapanel":
                _shell.StatusBar.ToggleGates();
                break;
            case "edicts":
                _shell.Edicts.SetOpen(true);
                _shell.Refresh(); // the drawer's rows are laid out by a render
                if (first) Notes.AppendLine("issue BreakTheSod: " + _shell.Edicts.Click("BreakTheSod"));
                Notes.AppendLine("seat: " + (SimWorld.Sim.Find.CurrentGame?.CivilizationTarget?.Seat?.name ?? "none"));
                break;
            case "edicts_run":
                _shell.Edicts.SetOpen(true);
                Notes.AppendLine("seat: " + (SimWorld.Sim.Find.CurrentGame?.CivilizationTarget?.Seat?.name ?? "none"));
                break;
            case "marks":
                _shell.BuildPanel.ShowSection(BuildSection.Mark);
                break;
            case "work":
                _shell.OpenTab(RegisterTab.Work);
                break;
            case "quest":
                if (first) Notes.AppendLine("quest offer: " + FireQuest());
                _shell.OpenTab(RegisterTab.Letters);
                break;
            case "questreject":
                _shell.OpenTab(RegisterTab.Letters);
                if (first) Notes.AppendLine("reject clicked: " + ClickButton(_shell.Register.Letters.transform, "Reject"));
                break;
            case "quake":
                if (first) Notes.AppendLine("earthquake: " + FireQuake());
                _shell.OpenTab(RegisterTab.Letters);
                break;
            case "speed5":
                _shell.TimeControls.SetSpeed(4); // 0-based: the fifth speed
                _harness.Paused = false;
                break;
        }
        _shell.Refresh();
        _shell.RefreshInspector();
        // The refresh brings the first-steps card back over the map for a game that never dismissed it; it is not
        // what these captures are about, and dismissing it for good would write the player's options.
        _shell.FirstSteps.gameObject.SetActive(false);
    }

    /// <summary>After the scene has laid out: scroll the citizen panel to the part the scene is about.</summary>
    private static void Settle(string scene)
    {
        _shell.FirstSteps.gameObject.SetActive(false);
        if (!scene.StartsWith("citizen_")) return;
        _shell.Citizen.Render();
        ScrollRect scroll = _shell.Citizen.GetComponentInChildren<ScrollRect>(true);
        if (scroll == null) return;
        Canvas.ForceUpdateCanvases();
        switch (scene)
        {
            case "citizen_top": scroll.verticalNormalizedPosition = 1f; break;
            case "citizen_end": scroll.verticalNormalizedPosition = 0f; break;
            default: scroll.verticalNormalizedPosition = PositionOf(scroll, "Gear", "Traits"); break;
        }
    }

    /// <summary>The scroll position that puts the first row headed <paramref name="heading"/> (else
    /// <paramref name="fallback"/>) near the top of the view.</summary>
    private static float PositionOf(ScrollRect scroll, string heading, string fallback)
    {
        RectTransform row = RowHeaded(scroll.content, heading) ?? RowHeaded(scroll.content, fallback);
        if (row == null) return 1f;
        RectTransform view = scroll.viewport != null ? scroll.viewport : (RectTransform)scroll.transform;
        float room = scroll.content.rect.height - view.rect.height;
        if (room <= 0f) return 1f;
        float top = -row.anchoredPosition.y - row.rect.height * (1f - row.pivot.y) - 40f;
        return Mathf.Clamp01(1f - top / room);
    }

    private static RectTransform RowHeaded(RectTransform content, string heading)
    {
        for (int i = 0; i < content.childCount; i++)
        {
            var row = (RectTransform)content.GetChild(i);
            if (!row.gameObject.activeSelf) continue;
            TextMeshProUGUI label = row.GetComponentInChildren<TextMeshProUGUI>();
            if (label != null && label.text == heading && label.fontStyle == FontStyles.Bold) return row;
        }
        return null;
    }

    private static void Select(int x, int z)
    {
        UiSelection.SelectedCell = new Vector3Int(x, 0, z);
        _cam.Pivot = new Vector3(x + 0.5f, 0f, z + 0.5f);
        _cam.ViewSize = 10f;
    }

    private static Vector2Int CaveCell(MapViewSnapshot s)
    {
        SimWorld.Map.Map map = SimWorld.Sim.Find.God.Attention.FocusedSettlement.InteriorMap;
        for (int z = 0; z < s.SizeZ; z++)
            for (int x = 0; x < s.SizeX; x++)
            {
                if (s.Roofs.RoofAt(x, z) != "RoofRockThick") continue;
                if (map.edificeGrid[new SimWorld.Map.IntVec3(x, 0, z)] != null) continue;
                return new Vector2Int(x, z);
            }
        return new Vector2Int(100, 100);
    }

    private static string FireQuest()
    {
        var def = DefDatabase<SimWorld.Director.IncidentDef>.GetNamed("GiveQuest_Random");
        bool fired = def.Worker.TryExecute(new SimWorld.Director.IncidentParms
        {
            target = new SimWorld.Director.CivilizationTarget(SimWorld.Sim.Find.Storyteller),
            // Within the manual-accept scripts' range and above every auto-accept one's (the core's LetterChoiceTests).
            points = 100f,
        });
        return fired ? "fired" : "refused";
    }

    private static string FireQuake()
    {
        SimWorld.World.Settlement home = SimWorld.Sim.Find.God.Attention.FocusedSettlement;
        if (home == null) return "no open settlement";
        var target = new SimWorld.Director.CivilizationTarget(SimWorld.Sim.Find.Storyteller);
        target.SetSettlements(new[] { home });
        target.Map = home.InteriorMap;
        bool fired = DefDatabase<SimWorld.Director.IncidentDef>.GetNamed("Earthquake").Worker
            .TryExecute(new SimWorld.Director.IncidentParms { target = target });
        return fired ? "fired on " + home.name : "refused";
    }

    /// <summary>Clicks the first active button under <paramref name="root"/> whose label reads <paramref name="label"/>,
    /// as a player would.</summary>
    private static bool ClickButton(Transform root, string label)
    {
        foreach (Button b in root.GetComponentsInChildren<Button>(false))
        {
            TextMeshProUGUI t = b.GetComponentInChildren<TextMeshProUGUI>();
            if (t == null || t.text != label) continue;
            b.onClick.Invoke();
            return true;
        }
        return false;
    }

    /// <summary>The citizen's second piece of apparel worn down to 40%, so the panel has a worn line to show.</summary>
    private static void WearDown()
    {
        foreach (SimWorld.Pawns.Pawn p in SimWorld.Sim.Find.God.Attention.FocusedSettlement.InteriorMap.mapPawns.AllPawnsSpawned)
        {
            if (p.thingIDNumber != _citizen || p.apparel == null) continue;
            if (p.apparel.WornApparel.Count < 2) break;
            SimWorld.Things.Thing worn = p.apparel.WornApparel[1];
            worn.HitPoints = Mathf.RoundToInt(worn.MaxHitPoints * 0.4f);
            Notes.AppendLine($"wore down {worn.def.defName} of {p.Label} to {worn.HitPoints}/{worn.MaxHitPoints}");
        }
    }

    private static string Describe(string scene)
    {
        switch (scene)
        {
            case "citizen_top":
            case "citizen_gear":
            case "citizen_end":
                var lines = new List<string>();
                foreach (DetailLine l in _shell.Citizen.ShownLines) lines.Add(l.ToString());
                return _shell.Citizen.ShownTitle + " :: " + string.Join(" / ", lines);
            case "inspector":
            case "cave":
                var shown = new List<string>();
                foreach (InspectorLine l in _shell.Inspector.ShownLines) shown.Add(l.Text);
                return string.Join(" / ", shown);
            case "erapanel":
                return string.Join(" / ", _shell.StatusBar.EraPanel.ShownConditions);
            case "edicts":
            case "edicts_run":
                return "reason: " + _shell.Edicts.ShownReason("BreakTheSod");
            case "quest":
            case "questreject":
            case "quake":
                return string.Join(" // ", _shell.Register.Letters.ShownRows) + " :: feedback " + _shell.Register.Letters.ShownFeedback;
            case "work":
                return string.Join(" / ", _shell.Register.Work.ShownRows);
            case "speed5":
                return "ticks " + SimWorld.Sim.Find.TickManager.TicksGame;
            default:
                return "";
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
