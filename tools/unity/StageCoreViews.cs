// The core-views round's screens, drawn by the real shell in a live Editor in play mode, each at 1280x720 and 1920x1080:
//   unity command run_script --file tools/unity/StageCoreViews.cs --entry StageCoreViews.Run --args '["<outDir>","<label>","<scene,scene or empty for all>"]'
//   then poll: unity command eval 'return System.AppDomain.CurrentDomain.GetData("StageCoreViews");'
// Load a game first (the playtest-4 Bronze save, H:/dev/_builds/playtest4/playtest4-slot3-bronze.xml). Scenes:
//   build                   the Build tab, nothing selected (the stock list shows at the left)
//   build_bed, build_granary the Build tab with Bed chosen (cost, stuff buttons) and the greyed Granary chosen (reason)
//   hall, hall_lifted       the inspector on a cell inside the communal hall, roof drawn (VS 30), then lifted (VS 10)
//   store, bench, house     the inspector on a store, a bench standing alone, a house (VS 30)
//   rock                    the inspector on natural rock nearest the hall (VS 10)
//   roster                  the Citizens screen with the first citizen's panel open
//   letters                 the Letters screen after four research letters arrive side by side
//   orders                  the first citizen's cell selected: the inspector, the orders beside it, Back to settlement
//   alerts                  one citizen downed, another cut: the alerts strip
//   chips                   the alerts strip as it stands, nothing done first (not in the default list)
//   firststeps              the first citizen's cell selected with the first-steps card allowed to show
// One-shot actions (letters, wounds) are done once, before the first size. Captures <outDir>/<label>_<scene>_<w>.png
// and writes what each scene showed to <label>_notes.txt. The first-steps option is set to "not done" for the last
// scene only and put back as it was. Adds a "views720" Game view size while it runs and removes it after.
// Not compiled into the project: run_script compiles it in memory.
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using SimWorld.God.View;
using SimWorld.Map;
using SimWorld.Map.View;
using SimWorldHost;
using SimWorldHost.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

public static class StageCoreViews
{
    private static readonly string[] AllScenes =
    {
        "build", "build_bed", "build_granary", "hall", "hall_lifted", "store", "bench", "house", "rock", "roster", "letters", "orders", "alerts", "firststeps",
    };
    private static string[] Scenes = AllScenes;
    private static readonly Vector2Int[] Sizes = { new Vector2Int(1280, 720), new Vector2Int(1920, 1080) };
    private const string SizeName = "views720";

    private static string _outDir, _label;
    private static int _citizen;
    private static UiShell _shell;
    private static SimHarness _harness;
    private static IsoCamera _cam;
    private static int _scene, _size, _phase, _frame, _oldSizeIndex, _addedIndex = -1;
    private static bool? _stepsDone;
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
        _stepsDone = null;
        _oldSizeIndex = SelectedSize();
        _scene = 0;
        _size = 0;
        _phase = 0;
        EditorApplication.update -= Tick;
        EditorApplication.update += Tick;
        Report("running");
        return "started on citizen " + _citizen;
    }

    private static void Report(string state) => System.AppDomain.CurrentDomain.SetData("StageCoreViews", state);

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
            case 2: // the strip and the inspector settle over a few refreshes
                if (Time.frameCount - _frame < 30) return;
                if (scene != "firststeps") _shell.FirstSteps.gameObject.SetActive(false);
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

    private static void Finish(string state)
    {
        EditorApplication.update -= Tick;
        if (_harness != null) _harness.Paused = true;
        if (_stepsDone.HasValue) HostOptions.FirstStepsDone = _stepsDone.Value;
        if (_oldSizeIndex >= 0) SelectSize(_oldSizeIndex);
        RemoveAddedSize();
        if (_outDir != null) File.WriteAllText(Path.Combine(_outDir, $"{_label}_notes.txt"), Notes.ToString());
        Report(state);
    }

    // ---- the scenes ----

    /// <summary>A scene's one-shot change to the world, before its first capture.</summary>
    private static void Once(string scene)
    {
        switch (scene)
        {
            case "letters":
                Notes.AppendLine("research letters: " + SendResearchLetters());
                break;
            case "alerts":
                Notes.AppendLine("wounds: " + Wound());
                // The alerts are read on the sim's clock: let a few ticks run.
                for (int i = 0; i < 30; i++) SimWorld.Sim.Find.TickManager.DoSingleTick();
                break;
            case "firststeps":
                _stepsDone = HostOptions.FirstStepsDone;
                HostOptions.FirstStepsDone = false;
                break;
        }
    }

    private static void SetScene(string scene)
    {
        _shell.ClearSelection();
        _shell.Menu.CancelAsk();
        _shell.Citizen.Close();
        _shell.MakeRoomForCitizen();
        if (_shell.Register.Open != RegisterTab.None) _shell.RegisterTabs.Click(_shell.Register.Open);
        _shell.Edicts.SetOpen(false);
        if (_shell.StatusBar.GatesOpen) _shell.StatusBar.ToggleGates();
        _shell.Notice.gameObject.SetActive(false);
        _shell.EraBanner.gameObject.SetActive(false);
        _shell.BuildPanel.EndMode();
        _shell.BuildPanel.ShowSection(BuildSection.Build);
        _harness.Paused = true;
        MapRenderer.RoofsHidden = false;

        MapViewSnapshot map = MapViewSnapshot.Capture();
        SettlementBuildings buildings = MapViewSnapshot.CaptureBuildings();
        switch (scene)
        {
            case "build":
                _cam.Recenter();
                break;
            case "build_bed":
                _cam.Recenter();
                _shell.BuildPanel.ChooseOption("Bed");
                ScrollTo("Bed");
                break;
            case "build_granary":
                _cam.Recenter();
                _shell.BuildPanel.ChooseOption("Granary");
                ScrollTo("Granary");
                break;
            case "hall":
                SelectBuilding(buildings, BuildingRole.Hall, 30f);
                break;
            case "hall_lifted":
                SelectBuilding(buildings, BuildingRole.Hall, 10f);
                break;
            case "store":
                SelectBuilding(buildings, BuildingRole.Store, 30f);
                break;
            case "bench":
                SelectBuilding(buildings, BuildingRole.Bench, 30f);
                break;
            case "house":
                SelectBuilding(buildings, BuildingRole.House, 30f);
                break;
            case "rock":
                Vector2Int rock = RockCell(map, buildings);
                Select(rock.x, rock.y, 10f);
                Notes.AppendLine("rock cell " + rock);
                break;
            case "roster":
                _shell.OpenTab(RegisterTab.Citizens);
                _shell.ShowCitizen(_citizen);
                _shell.MakeRoomForCitizen();
                break;
            case "letters":
                _shell.OpenTab(RegisterTab.Letters);
                break;
            case "orders":
            case "firststeps":
                SelectCitizen(map, 10f);
                _shell.Citizen.Close();
                break;
            case "alerts":
            case "chips":
                _cam.Recenter();
                break;
        }
        _shell.Refresh();
        _shell.RefreshInspector();
    }

    private static void SelectCitizen(MapViewSnapshot map, float viewSize)
    {
        foreach (PawnView p in map.Pawns)
        {
            if (p.ThingId == _citizen) Select(p.Position.x, p.Position.z, viewSize);
        }
    }

    private static void SelectBuilding(SettlementBuildings buildings, BuildingRole role, float viewSize)
    {
        foreach (BuildingView b in buildings.Buildings)
        {
            if (b.Role != role) continue;
            IntVec3 c = b.Cells[b.Cells.Count / 2];
            Select(c.x, c.z, viewSize);
            Notes.AppendLine($"{role}: {b.Label} at {c.x},{c.z}, {b.BoundsSize.x}x{b.BoundsSize.z}, roofed {b.Roofed}, complete {b.IsComplete}");
            return;
        }
        Notes.AppendLine("no " + role);
        _cam.Recenter();
    }

    private static void Select(int x, int z, float viewSize)
    {
        UiSelection.SelectedCell = new Vector3Int(x, 0, z);
        _cam.Pivot = new Vector3(x + 0.5f, 0f, z + 0.5f);
        _cam.ViewSize = viewSize;
    }

    /// <summary>The natural rock nearest the hall (else the map's middle) that has open ground beside it, so it is
    /// a face the camera sees.</summary>
    private static Vector2Int RockCell(MapViewSnapshot s, SettlementBuildings buildings)
    {
        Vector2 from = new Vector2(s.SizeX * 0.5f, s.SizeZ * 0.5f);
        foreach (BuildingView b in buildings.Buildings)
        {
            if (b.Role == BuildingRole.Hall) from = new Vector2(b.BoundsMin.x, b.BoundsMin.z);
        }
        var rock = new HashSet<Vector2Int>();
        foreach (ThingView t in s.AllThings())
        {
            if (t.IsNaturalRock) rock.Add(new Vector2Int(t.Position.x, t.Position.z));
        }
        Vector2Int best = new Vector2Int(-1, -1);
        float bestDist = float.MaxValue;
        foreach (Vector2Int c in rock)
        {
            if (rock.Contains(c + Vector2Int.down) && rock.Contains(c + Vector2Int.left)) continue;
            float d = (new Vector2(c.x, c.y) - from).sqrMagnitude;
            if (d < bestDist) { bestDist = d; best = c; }
        }
        return best;
    }

    private static string SendResearchLetters()
    {
        var names = new List<string>();
        foreach (SimWorld.Research.ResearchProjectDef p in SimWorld.Defs.DefDatabase<SimWorld.Research.ResearchProjectDef>.AllDefsListForReading)
        {
            if (p.label == null || p.label.Length < 10) continue;
            SimWorld.Research.ResearchFinishedLetter.Send(p, null);
            names.Add(p.label);
            if (names.Count == 4) break;
        }
        return string.Join(", ", names);
    }

    /// <summary>The second citizen beaten down (needs rescue), the third cut once (needs treatment).</summary>
    /// <summary>Scrolls the build list so the option named <paramref name="defName"/> is in view.</summary>
    private static void ScrollTo(string defName)
    {
        Transform list = _shell.BuildPanel.transform.Find("Fill/BuildSection/RowsView/Buildables");
        Canvas.ForceUpdateCanvases();
        foreach (Transform t in list.GetComponentsInChildren<Transform>(true))
        {
            if (t.name != defName) continue;
            var content = (RectTransform)list;
            float y = -content.InverseTransformPoint(t.position).y;
            content.anchoredPosition = new Vector2(content.anchoredPosition.x, Mathf.Max(0f, y - 40f));
            return;
        }
    }

    private static string Wound()
    {
        MapViewSnapshot map = MapViewSnapshot.Capture();
        SettlementRoster roster = GodViewSnapshot.CitizensOf(map.Tile);
        var ids = new HashSet<int>();
        foreach (CitizenLine c in roster.Citizens) ids.Add(c.ThingId);
        var sb = new StringBuilder();
        SimWorld.Map.Map interior = SimWorld.Sim.Find.God.Attention.FocusedSettlement.InteriorMap;
        // Both alerts skip a citizen in bed, so two who are up: one downed (as the core's own tests down a pawn),
        // one cut and left untended.
        int n = 0;
        foreach (SimWorld.Pawns.Pawn p in new List<SimWorld.Pawns.Pawn>(interior.mapPawns.AllPawnsSpawned))
        {
            if (!ids.Contains(p.thingIDNumber) || p.Dead || p.Downed || SimWorld.AI.RestUtility.InBed(p)) continue;
            n++;
            if (n == 1)
            {
                p.health.ForceDowned = true;
                sb.Append(p.Label + (p.Downed ? " downed" : " not downed") + "; ");
            }
            else
            {
                // A pawn takes no hit-point damage (Thing.TakeDamage), so the cut is added as the core's health tests add one.
                SimWorld.Health.BodyPartRecord torso = p.RaceProps.body.corePart;
                var cut = (SimWorld.Health.Hediff_Injury)SimWorld.Health.HediffMaker.MakeHediff(
                    SimWorld.Defs.DefDatabase<SimWorld.Health.HediffDef>.GetNamed("Cut"), p, torso);
                cut.Severity = 6f;
                p.health.AddHediff(cut, torso, null);
                sb.Append(p.Label + " cut, needs tending " + SimWorld.Health.HealthAIUtility.HasHediffsNeedingTend(p) + "; ");
                break;
            }
        }
        return sb.Length > 0 ? sb.ToString() : "no spawned citizen found";
    }

    private static string Describe(string scene)
    {
        switch (scene)
        {
            case "build_bed":
            case "build_granary":
                return "mode " + _shell.BuildPanel.Mode + " :: " + string.Join(" / ", _shell.BuildPanel.ShownDetail) + " :: stuffs "
                    + string.Join(" / ", _shell.BuildPanel.ShownStuffs) + " :: feedback " + _shell.BuildPanel.ShownFeedback;
            case "build":
                return "build: " + string.Join(" / ", Labels(_shell.BuildPanel.transform)) + " :: stock " + string.Join(" / ", _shell.Stock.ShownLines);
            case "roster":
                return string.Join(" / ", _shell.Register.Roster.ShownRows);
            case "letters":
                return string.Join(" // ", _shell.Register.Letters.ShownRows);
            case "alerts":
            case "chips":
                return "chips: " + string.Join(" / ", _shell.Alerts.ShownChips);
            default:
                var shown = new List<string>();
                foreach (InspectorLine l in _shell.Inspector.ShownLines) shown.Add(l.Text);
                return _shell.Inspector.ShownTitle + " :: " + string.Join(" / ", shown)
                    + (_shell.Inspector.Orders.gameObject.activeSelf ? " :: orders shown" : "")
                    + (_shell.FirstSteps.gameObject.activeSelf ? " :: first steps shown" : "");
        }
    }

    /// <summary>Every active button's label under <paramref name="root"/>, in order.</summary>
    private static List<string> Labels(Transform root)
    {
        var labels = new List<string>();
        foreach (Button b in root.GetComponentsInChildren<Button>(false))
        {
            TextMeshProUGUI t = b.GetComponentInChildren<TextMeshProUGUI>();
            if (t != null) labels.Add(t.text);
        }
        return labels;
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
