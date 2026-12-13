using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using SimWorld.God.View;
using SimWorld.Map;
using SimWorld.Map.View;
using SimWorld.Sim;
using SimWorldHost.UI;
using UnityEngine;
using UnityEngine.UI;

namespace SimWorldHost
{
    /// <summary>
    /// Companion to <see cref="SoakDriver"/> for a release playtest. Inert unless the player is launched with
    /// <c>-soak &lt;outDir&gt;</c> and at least one of:
    /// <list type="bullet">
    /// <item><c>-soak-shots</c>: screenshots of the real frame (UI included) into <c>outDir/shots</c> at the first
    /// nights, in winter by day and by night, when a raid's attackers are first on the map and when they reach the
    /// town, and one overview every ten minutes. <c>shots.tsv</c> records the game day, hour and season of each.</item>
    /// <item><c>-soak-play</c>: a busy player. Twice a second it presses a random visible, interactable button
    /// tagged with a player lever (pages, edicts, research, trade, diplomacy, letters, work, bills, citizens);
    /// every few seconds it places a blueprint or marks a zone near the town through <see cref="MapCommands"/>,
    /// as the Build panel does, and moves the camera to a citizen; every five minutes it saves into
    /// <c>outDir</c> and loads that save back. It never touches the title, new game, quit, settings or the
    /// player's own save slots. <c>actions.tsv</c> counts each kind of action and its outcome.</item>
    /// <item><c>-soak-seed &lt;text&gt;</c>: typed into the new-game box's seed field before the soak presses Start,
    /// so a run can be repeated, or sent somewhere with a winter (the box rolls a fresh seed otherwise).</item>
    /// </list>
    /// A host instrument only: the game is driven through the same buttons and commands a player reaches.
    /// </summary>
    public sealed class SoakPlay : MonoBehaviour
    {
        private static readonly HashSet<Lever> Pressable = new HashSet<Lever>
        {
            Lever.IssueEdict, Lever.RescindEdict, Lever.ViewRoster, Lever.ViewWorkPriorities, Lever.SetWorkPriority,
            Lever.ViewResearch, Lever.SetResearchProject, Lever.ViewTrade, Lever.BuyFromTrader, Lever.SellToTrader,
            Lever.GiftToTrader, Lever.ViewDiplomacy, Lever.MakePeace, Lever.SignTreaty, Lever.DeclareWar,
            Lever.ViewRoles, Lever.ApplyRoleToSettlement, Lever.ApplyRoleToCivilization, Lever.ViewAlerts,
            Lever.ViewLetters, Lever.DismissLetter, Lever.ResolveLetterChoice, Lever.ViewChronicle, Lever.QueueBill,
            Lever.SetBillSuspended, Lever.SetStockpileFilter, Lever.ShowBuildSection, Lever.SetMedicalCare,
            Lever.SetSettlementInitiative, Lever.ViewCitizen, Lever.CloseCitizen, Lever.ViewEra, Lever.JumpToEvent,
            Lever.ShowDecision, Lever.ShowEdicts, Lever.ShowOtherEraEdicts, Lever.ViewStrikes, Lever.StrikeCamp,
            Lever.ChooseStrikeFighters, Lever.ShowBuild, Lever.SortRoster, Lever.ShowFullStock, Lever.ShowOlderLetters,
            Lever.FocusCitizen, Lever.ShowOrders, Lever.ShowEraPath, Lever.CloseEraPath, Lever.ChooseEraPath,
            Lever.CloseEraBanner, Lever.RecenterView, Lever.DismissHint, Lever.CloseFirstSteps, Lever.ViewStoryteller,
        };

        private const int MaxWars = 2;

        private string _outDir;
        private bool _shots;
        private bool _play;
        private string _seed;
        private UiShell _shell;
        private SimHarness _harness;
        private IsoCamera _camera;
        private readonly System.Random _rng = new System.Random(2026_12_11);
        private bool _running;
        private float _startAt;
        private float _nextCheck, _nextPress, _nextMap, _nextCamera, _nextRoundTrip, _nextOverview;
        private int _wars, _roundTrips;
        private readonly Dictionary<string, int> _counts = new Dictionary<string, int>();
        private StreamWriter _shotLog;

        // Screenshot state.
        private int _nights, _winterDays, _winterNights, _overviews, _beastShots;
        private string _pendingShot;
        private float _pendingAt;
        private int _lastThreatTick = -1;
        private readonly List<Raid> _raids = new List<Raid>();

        private sealed class Raid
        {
            public int Index;
            public int[] Ids;
            public bool Arrived, Fought;
            public int ArriveTick;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            string[] args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-soak");
            bool shots = Array.IndexOf(args, "-soak-shots") >= 0;
            bool play = Array.IndexOf(args, "-soak-play") >= 0;
            int s = Array.IndexOf(args, "-soak-seed");
            string seed = s >= 0 && s + 1 < args.Length ? args[s + 1] : null;
            if (i < 0 || i + 1 >= args.Length || (!shots && !play && seed == null)) return;
            var driver = new GameObject("SoakPlay").AddComponent<SoakPlay>();
            driver._outDir = args[i + 1];
            driver._shots = shots;
            driver._play = play;
            driver._seed = seed;
            DontDestroyOnLoad(driver.gameObject);
        }

        private void Update()
        {
            float now = Time.realtimeSinceStartup;
            if (_shell == null) _shell = FindAnyObjectByType<UiShell>();
            if (_harness == null) _harness = FindAnyObjectByType<SimHarness>();
            if (_camera == null) _camera = FindAnyObjectByType<IsoCamera>();
            if (_shell == null || _harness == null) return;

            if (!_running)
            {
                // -soak-seed: typed into the new-game box's seed field while it is open, as a player would.
                if (_seed != null && _shell.Menu != null && _shell.Menu.SetupOpen && _shell.Menu.ShownSeed != _seed)
                {
                    foreach (TMPro.TMP_InputField field in _shell.Menu.GetComponentsInChildren<TMPro.TMP_InputField>(true))
                    {
                        if (field.text != _shell.Menu.ShownSeed) continue;
                        field.text = _seed;
                        Debug.Log("[SoakPlay] seed " + _seed + " typed into the new-game box");
                        break;
                    }
                }
                // Start once the soak has pressed Start and the world is up, with a few seconds to settle.
                if (_shell.TitleOpen || _harness.OpenTile < 0) return;
                if (_startAt == 0f) { _startAt = now + 5f; return; }
                if (now < _startAt) return;
                _running = true;
                Directory.CreateDirectory(Path.Combine(_outDir, "shots"));
                _shotLog = new StreamWriter(Path.Combine(_outDir, "shots.tsv"), false) { AutoFlush = true };
                _shotLog.WriteLine("file\twall_s\ttick\tday\thour\tseason\tpop\tnote");
                _nextOverview = now + 30f;
                _nextRoundTrip = now + 300f;
                Debug.Log($"[SoakPlay] running: shots {_shots}, play {_play}");
            }

            if (_pendingShot != null && now >= _pendingAt) Capture(now);

            if (_play)
            {
                if (now >= _nextPress) { _nextPress = now + 0.5f; PressSomething(); }
                if (now >= _nextMap) { _nextMap = now + 4f; MapAction(); }
                if (now >= _nextCamera) { _nextCamera = now + 10f; MoveCamera(); }
                if (now >= _nextRoundTrip) { _nextRoundTrip = now + 300f; RoundTrip(); }
            }

            if (_shots && _pendingShot == null && now >= _nextCheck)
            {
                _nextCheck = now + 0.5f;
                LookForShot(now);
            }
        }

        // ---- the busy player ----

        private void PressSomething()
        {
            // A kind of lever first, then one of its buttons: a page of forty work cells is one choice, not forty.
            var live = new Dictionary<Lever, List<UiLever>>();
            foreach (UiLever tag in FindObjectsByType<UiLever>(FindObjectsInactive.Exclude))
            {
                if (!Pressable.Contains(tag.Lever)) continue;
                if (tag.Lever == Lever.DeclareWar && _wars >= MaxWars) continue;
                Button b = tag.GetComponent<Button>();
                if (b == null || !b.IsInteractable() || !b.gameObject.activeInHierarchy) continue;
                if (!live.TryGetValue(tag.Lever, out List<UiLever> list)) live[tag.Lever] = list = new List<UiLever>();
                list.Add(tag);
            }
            if (live.Count == 0) { Count("press:none"); return; }
            var kinds = new List<Lever>(live.Keys);
            kinds.Sort();
            List<UiLever> ofKind = live[kinds[_rng.Next(kinds.Count)]];
            UiLever pick = ofKind[_rng.Next(ofKind.Count)];
            if (pick.Lever == Lever.DeclareWar) _wars++;
            Count("press:" + pick.Lever);
            pick.GetComponent<Button>().onClick.Invoke();
        }

        private void MapAction()
        {
            MapViewSnapshot map = MapViewSnapshot.Capture();
            if (!map.HasMap || !TryTownCentre(map, out IntVec3 centre)) { Count("map:nomap"); return; }
            int roll = _rng.Next(10);
            if (roll < 6)
            {
                BuildCatalogue catalogue = MapViewSnapshot.CaptureBuildables();
                var placeable = new List<BuildableOption>();
                foreach (BuildableOption o in catalogue.Options) if (o.CanPlace) placeable.Add(o);
                if (placeable.Count == 0) { Count("blueprint:none-placeable"); return; }
                BuildableOption pick = placeable[_rng.Next(placeable.Count)];
                IntVec3 at = new IntVec3(centre.x + _rng.Next(-14, 15), 0, centre.z + _rng.Next(-14, 15));
                MapCommandResult r = MapCommands.PlaceBlueprint(pick.DefName, at);
                Count("blueprint:" + r.Outcome);
            }
            else
            {
                int size = roll < 8 ? 3 : 4;
                IntVec3 corner = new IntVec3(centre.x + _rng.Next(-18, 19), 0, centre.z + _rng.Next(-18, 19));
                var cells = new List<IntVec3>();
                for (int dx = 0; dx < size; dx++)
                    for (int dz = 0; dz < size; dz++)
                        cells.Add(new IntVec3(corner.x + dx, 0, corner.z + dz));
                MapCommandResult r = roll < 8 ? MapCommands.MarkStockpile(cells) : MapCommands.MarkGrowingZone("Plant_Potato", cells);
                Count((roll < 8 ? "stockpile:" : "field:") + r.Outcome);
            }
        }

        private void MoveCamera()
        {
            if (_camera == null) return;
            MapViewSnapshot map = MapViewSnapshot.Capture();
            List<PawnView> citizens = Citizens(map);
            if (citizens.Count == 0) return;
            PawnView p = citizens[_rng.Next(citizens.Count)];
            _camera.FocusCell(p.Position.x, p.Position.z);
            Count("camera:citizen");
        }

        private void RoundTrip()
        {
            string path = Path.Combine(_outDir, $"soakplay_{_roundTrips++ % 2}.xml");
            float t0 = Time.realtimeSinceStartup;
            bool saved = _harness.SaveGame(path);
            float t1 = Time.realtimeSinceStartup;
            bool loaded = saved && _harness.LoadGame(path);
            float t2 = Time.realtimeSinceStartup;
            Count("save:" + saved);
            Count("load:" + loaded);
            Debug.Log($"[SoakPlay] save {saved} in {(t1 - t0) * 1000f:F0} ms, load {loaded} in {(t2 - t1) * 1000f:F0} ms, {(saved ? new FileInfo(path).Length / 1024 : 0)} KB");
        }

        private void Count(string key)
        {
            _counts.TryGetValue(key, out int n);
            _counts[key] = n + 1;
        }

        private void OnApplicationQuit()
        {
            if (!_running) return;
            if (_play)
            {
                var lines = new List<string> { "action\tcount" };
                var keys = new List<string>(_counts.Keys);
                keys.Sort(StringComparer.Ordinal);
                foreach (string k in keys) lines.Add(k + "\t" + _counts[k].ToString(CultureInfo.InvariantCulture));
                File.WriteAllLines(Path.Combine(_outDir, "actions.tsv"), lines);
            }
            _shotLog?.Dispose();
        }

        // ---- the screenshots ----

        private void LookForShot(float now)
        {
            GodViewSnapshot god = GodViewSnapshot.Capture(0);
            MapViewSnapshot map = MapViewSnapshot.Capture();
            if (!map.HasMap) return;
            float hour = Mathf.Repeat(god.HourOfDay, 24f);
            bool night = hour >= 22f || hour < 3.5f;
            AmbienceView amb = GodViewSnapshot.AmbienceAt(_harness.OpenTile);
            bool winter = amb != null && amb.Season == Season.Winter;

            // Raids first: a threat letter names its attackers.
            foreach (LetterView letter in god.Letters)
            {
                if (!ThreatWatch.IsThreat(letter.DefName) || letter.ArrivalTick <= _lastThreatTick) continue;
                _lastThreatTick = letter.ArrivalTick;
                if (_raids.Count < 3 && letter.LookTargetThingIds.Count > 0)
                {
                    var ids = new int[letter.LookTargetThingIds.Count];
                    for (int i = 0; i < ids.Length; i++) ids[i] = letter.LookTargetThingIds[i];
                    _raids.Add(new Raid { Index = _raids.Count + 1, Ids = ids });
                    Debug.Log($"[SoakPlay] raid {_raids.Count}: {letter.Label} ({ids.Length} named)");
                }
            }
            foreach (Raid raid in _raids)
            {
                if (raid.Fought) continue;
                if (!RaidersOnMap(map, raid, out IntVec3 at)) continue;
                if (!raid.Arrived)
                {
                    raid.Arrived = true;
                    raid.ArriveTick = map.TicksGame;
                    if (!AnyFaction(map, raid))
                    {
                        // Maddened beasts are a threat letter too, but not a raid: one shot, and the slot goes back.
                        raid.Fought = true;
                        _raids.Remove(raid);
                        if (_beastShots++ == 0) Shoot(now, at, "beasts", "a threat with no faction: animals");
                        return;
                    }
                    Shoot(now, at, $"raid{raid.Index}_arrive", "raiders on the map");
                    return;
                }
                bool near = TryTownCentre(map, out IntVec3 centre) && Mathf.Abs(at.x - centre.x) + Mathf.Abs(at.z - centre.z) <= 24;
                if (near || map.TicksGame - raid.ArriveTick > 2500 * 8)
                {
                    raid.Fought = true;
                    Shoot(now, at, $"raid{raid.Index}_fight", near ? "raiders at the town" : "8 game hours after arrival");
                    return;
                }
            }

            if (winter && !night && hour >= 10f && hour <= 15f && _winterDays < 2) { _winterDays++; ShootTown(now, map, $"winter_day{_winterDays}", amb.WeatherLabel); return; }
            if (winter && night && _winterNights < 2) { _winterNights++; ShootTown(now, map, $"winter_night{_winterNights}", amb.WeatherLabel); return; }
            if (night && !winter && hour < 1f && _nights < 3 && map.TicksGame / 60000 >= _nights * 25) { _nights++; ShootTown(now, map, $"night{_nights}", amb?.WeatherLabel); return; }
            if (now >= _nextOverview) { _nextOverview = now + 600f; _overviews++; ShootTown(now, map, $"overview{_overviews:00}", amb?.SeasonLabel); }
        }

        private void ShootTown(float now, MapViewSnapshot map, string name, string note)
        {
            IntVec3 at = TryTownCentre(map, out IntVec3 c) ? c : IntVec3.Invalid;
            Shoot(now, at, name, note);
        }

        private void Shoot(float now, IntVec3 focus, string name, string note)
        {
            if (_play)
            {
                // The busy player stands back for the shot: pages closed, nothing pressed until it is taken.
                for (int i = 0; i < 12 && !_shell.MenuOpen; i++) _shell.Escape();
                if (_shell.MenuOpen) _shell.Escape();
                _nextPress = now + 3f;
                _nextMap = now + 3f;
            }
            if (_camera != null && focus.IsValid) _camera.FocusCell(focus.x, focus.z);
            _nextCamera = now + 6f; // hold the busy player's camera off until the shot is taken
            _pendingShot = name + "\t" + (note ?? "");
            _pendingAt = now + 1.5f;
        }

        private void Capture(float now)
        {
            string[] parts = _pendingShot.Split('\t');
            _pendingShot = null;
            string file = parts[0] + ".png";
            ScreenCapture.CaptureScreenshot(Path.Combine(_outDir, "shots", file));
            GodViewSnapshot god = GodViewSnapshot.Capture(0);
            MapViewSnapshot map = MapViewSnapshot.Capture();
            AmbienceView amb = GodViewSnapshot.AmbienceAt(_harness.OpenTile);
            _shotLog.WriteLine(string.Join("\t", file, (now - _startAt).ToString("F0", CultureInfo.InvariantCulture), map.TicksGame,
                (map.TicksGame / 60000f).ToString("F1", CultureInfo.InvariantCulture),
                Mathf.Repeat(god.HourOfDay, 24f).ToString("F1", CultureInfo.InvariantCulture),
                amb?.SeasonLabel ?? "-", Citizens(map).Count, parts.Length > 1 ? parts[1] : ""));
            Debug.Log($"[SoakPlay] shot {file}");
        }

        // ---- reading the map ----

        private List<PawnView> Citizens(MapViewSnapshot map)
        {
            var result = new List<PawnView>();
            SettlementRoster roster = GodViewSnapshot.CitizensOf(_harness.OpenTile);
            if (roster == null) return result;
            var ids = new HashSet<int>();
            foreach (CitizenLine c in roster.Citizens) ids.Add(c.ThingId);
            foreach (PawnView p in map.Pawns) if (ids.Contains(p.ThingId) && !p.Dead) result.Add(p);
            return result;
        }

        private bool TryTownCentre(MapViewSnapshot map, out IntVec3 centre)
        {
            List<PawnView> citizens = Citizens(map);
            centre = IntVec3.Invalid;
            if (citizens.Count == 0) return false;
            long x = 0, z = 0;
            foreach (PawnView p in citizens) { x += p.Position.x; z += p.Position.z; }
            centre = new IntVec3((int)(x / citizens.Count), 0, (int)(z / citizens.Count));
            return true;
        }

        private static bool AnyFaction(MapViewSnapshot map, Raid raid)
        {
            foreach (PawnView p in map.Pawns)
                if (Array.IndexOf(raid.Ids, p.ThingId) >= 0 && !string.IsNullOrEmpty(p.FactionDefName)) return true;
            return false;
        }

        private static bool RaidersOnMap(MapViewSnapshot map, Raid raid, out IntVec3 at)
        {
            long x = 0, z = 0;
            int n = 0;
            foreach (PawnView p in map.Pawns)
            {
                if (p.Dead || Array.IndexOf(raid.Ids, p.ThingId) < 0) continue;
                x += p.Position.x;
                z += p.Position.z;
                n++;
            }
            at = n == 0 ? IntVec3.Invalid : new IntVec3((int)(x / n), 0, (int)(z / n));
            return n > 0;
        }
    }
}
