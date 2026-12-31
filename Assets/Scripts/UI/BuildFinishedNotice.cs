using System.Collections.Generic;
using System.Globalization;
using SimWorld.Map;
using SimWorld.Map.View;
using SimWorldHost.Audio;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SimWorldHost.UI
{
    /// <summary>
    /// A small card when something the town will remember is finished: the communal hall, a house, a store, the
    /// research bench. A sound played (<see cref="SoundCue.BuildingDone"/>) but nothing said what had been finished or
    /// where, so the end of thirty days of hauling looked like nothing happened (review of 2026-12-22, "moments the
    /// game can show off"). A town finishing its first granary is an occasion in real life: the card names it, says
    /// which of its kind it is, and offers Show to take the view there. It never pauses, never moves the camera on its
    /// own and closes itself after <see cref="ShowSeconds"/>, so it costs the player nothing when they are busy.
    ///
    /// <para/>It reads <see cref="MapViewSnapshot.CaptureBuildings"/> (a slow-clock capture, as the audio director
    /// does) every <see cref="ReadSeconds"/>, and announces a building that is complete now and was not at the last
    /// read of the same game. The first read of a game, a load or a jump back in time sets the baseline only.
    /// </summary>
    public sealed class BuildFinishedNotice : MonoBehaviour
    {
        public const float Width = 380f;
        public const float ShowSeconds = 12f;
        public const float ReadSeconds = 2f;

        /// <summary>The roles worth a card. Rooms are left out: a room "appears" when a wall or roof closes it, which
        /// is not a build the player ordered; benches are many and small.</summary>
        public static bool Announces(BuildingRole role) =>
            role == BuildingRole.Hall || role == BuildingRole.House || role == BuildingRole.Store || role == BuildingRole.Research;

        private readonly HashSet<long> _complete = new HashSet<long>();
        private readonly HashSet<long> _next = new HashSet<long>();
        private readonly Queue<(string title, string line, Vector2Int cell)> _queue = new Queue<(string, string, Vector2Int)>();
        private int _tile = -1;
        private int _tick = -1;
        private float _readAt;
        private float _until;
        private Vector2Int _cell;
        private TextMeshProUGUI _title;
        private TextMeshProUGUI _line;
        private System.Action<Vector2Int> _show;

        /// <summary>The card's title as shown, or null when it is closed.</summary>
        public string ShownTitle => gameObject.activeSelf && _title != null ? _title.text : null;

        /// <summary>The card's line as shown, or null when it is closed.</summary>
        public string ShownLine => gameObject.activeSelf && _line != null ? _line.text : null;

        /// <summary>"Granary finished"</summary>
        public static string TitleText(string label)
        {
            string what = string.IsNullOrEmpty(label) ? Strings.Get("notice.building") : label;
            return Strings.Format("notice.finished", Strings.Capitalise(what));
        }

        /// <summary>Which of its kind it is: "Town's first granary", "Town's 3rd house"; the hall is one of a kind
        /// and says so.</summary>
        public static string LineText(BuildingRole role, string label, int ordinal)
        {
            if (role == BuildingRole.Hall) return Strings.Get("notice.hall");
            string what = string.IsNullOrEmpty(label) ? Strings.Get("notice.building") : label;
            return Strings.Format("notice.townsNth", Ordinal(ordinal), what);
        }

        /// <summary>first, second, third, then 4th, 5th…</summary>
        public static string Ordinal(int n)
        {
            switch (n)
            {
                case 1:
                case 2:
                case 3:
                    return Strings.Get("notice.ordinal." + n);
            }
            string s = n.ToString(CultureInfo.InvariantCulture);
            // Which of four lines an ordinal takes is English's rule (21st, 22nd, 23rd, 11th); the words are the table's,
            // so a language with one form (German "4.") writes the same line four times.
            int last2 = n % 100, last = n % 10;
            string form = last2 >= 11 && last2 <= 13 ? "th" : last == 1 ? "st" : last == 2 ? "nd" : last == 3 ? "rd" : "th"; // not player text: a key's last part
            return Strings.Format("notice.ordinalN." + form, s);
        }

        /// <summary>
        /// The buildings in <paramref name="now"/> worth a card that are complete and were not in
        /// <paramref name="before"/> (keys as <see cref="GameSounds.BuildingKey"/>), each with which of its kind (by
        /// label) it is among the complete ones. Pure, for a test.
        /// </summary>
        public static List<(BuildingView building, int ordinal)> NewlyFinished(HashSet<long> before, IReadOnlyList<BuildingView> now)
        {
            var found = new List<(BuildingView, int)>();
            var counts = new Dictionary<string, int>();
            for (int i = 0; i < now.Count; i++)
            {
                BuildingView b = now[i];
                if (!b.IsComplete || !Announces(b.Role)) continue;
                string label = b.Label ?? string.Empty;
                counts.TryGetValue(label, out int c);
                counts[label] = c + 1;
            }
            for (int i = 0; i < now.Count; i++)
            {
                BuildingView b = now[i];
                if (!b.IsComplete || !Announces(b.Role) || before.Contains(GameSounds.BuildingKey(b))) continue;
                found.Add((b, counts.TryGetValue(b.Label ?? string.Empty, out int c) ? c : 1));
            }
            return found;
        }

        public void Bind(System.Action<Vector2Int> show) => _show = show;

        public void Build()
        {
            if (_title != null) return;
            RectTransform inner = UiStyle.DecoratePanel(gameObject, UiStyle.PanelFill, fitContent: true);
            UiStyle.AddVerticalStack(inner.gameObject, UiStyle.Padding, UiStyle.Spacing);
            _title = UiStyle.CreateText("Title", inner, UiStyle.TitleSize, UiStyle.Ink, FontStyles.Bold);
            _title.textWrappingMode = TextWrappingModes.Normal;
            _line = UiStyle.CreateText("Line", inner, UiStyle.BodySize, UiStyle.MutedInk);
            _line.textWrappingMode = TextWrappingModes.Normal;

            RectTransform actions = UiStyle.CreateRect("Actions", inner);
            HorizontalLayoutGroup run = UiStyle.AddHorizontalRun(actions.gameObject, 0f, UiStyle.Spacing);
            run.childForceExpandWidth = false;
            run.childForceExpandHeight = true;
            UiStyle.Size(actions.gameObject, -1f, 28f);
            Button show = UiStyle.CreateButton("Show", actions, UiStyle.Accent, UiStyle.TimberDark, out TextMeshProUGUI showLabel);
            showLabel.text = Strings.Get("card.show");
            showLabel.fontSize = UiStyle.SmallSize;
            // The locate mark and the cross, as on a letter, with the words on hover; the words where there is no art.
            Sprite locate = UiArt.Icon(UiArt.Actions, "JumpTo");
            UiGlyph.Set(show, showLabel, locate, UiStyle.TimberDark, 4f);
            UiTip.Set(show, Strings.Get("cit.showOnMap"));
            UiStyle.Size(show.gameObject, locate != null ? 28f : 96f, -1f);
            UiLever.Tag(show, Lever.JumpToEvent);
            show.onClick.AddListener(() => { _show?.Invoke(_cell); Close(); });
            Button close = UiStyle.CreateButton("Close", actions, UiStyle.Plank, UiStyle.Plaster, out TextMeshProUGUI closeLabel);
            closeLabel.text = Strings.Get("cit.close");
            closeLabel.fontSize = UiStyle.SmallSize;
            Sprite cross = UiArt.Icon(UiArt.Actions, "Close");
            UiGlyph.Set(close, closeLabel, cross, UiStyle.Plaster, 6f);
            UiTip.Set(close, Strings.Get("cit.close"));
            UiStyle.Size(close.gameObject, cross != null ? 28f : 96f, -1f);
            UiLever.Tag(close, Lever.DismissBuildNotice);
            close.onClick.AddListener(Close);
            gameObject.SetActive(false);
        }

        /// <summary>Reads the open settlement's buildings when <see cref="ReadSeconds"/> have passed (unscaled
        /// <paramref name="now"/>) and opens the card on anything newly finished. <paramref name="tile"/> is the open
        /// settlement, or -1 for none.
        /// <paramref name="held"/> is true while a page holds the middle of the screen (<see cref="UiShell.PageOpen"/>):
        /// the card stands down with its clock stopped, and comes back for the rest of its time when the page closes. It
        /// sat over the Research page's lower rows (DougPC release candidate run, 2026-12-31).</summary>
        public void Tick(int tile, float now, bool held = false)
        {
            if (held) Hold(now);
            else if (_held) Resume(now);
            if (!_held && gameObject.activeSelf && now >= _until) Next(now);
            if (!_held && !gameObject.activeSelf && _queue.Count > 0) Next(now);
            if (now < _readAt) return;
            _readAt = now + ReadSeconds;
            if (tile < 0) { _tile = -1; return; }
            SettlementBuildings buildings = MapViewSnapshot.CaptureBuildings(tile);
            if (!buildings.HasMap) { _tile = -1; return; }

            bool sameGame = _tile == tile && buildings.TicksGame >= _tick && buildings.TicksGame - _tick <= GameSounds.MaxTickStep;
            if (sameGame)
            {
                foreach ((BuildingView b, int ordinal) in NewlyFinished(_complete, buildings.Buildings))
                {
                    var cell = new Vector2Int(b.BoundsMin.x + b.BoundsSize.x / 2, b.BoundsMin.z + b.BoundsSize.z / 2);
                    _queue.Enqueue((TitleText(b.Label), LineText(b.Role, b.Label, ordinal), cell));
                }
            }
            _next.Clear();
            IReadOnlyList<BuildingView> list = buildings.Buildings;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].IsComplete) _next.Add(GameSounds.BuildingKey(list[i]));
            }
            _complete.Clear();
            _complete.UnionWith(_next);
            _tile = tile;
            _tick = buildings.TicksGame;
            if (!_held && !gameObject.activeSelf) Next(now);
        }

        private bool _held;
        private float _left;

        /// <summary>Whether the card is standing down for an open page.</summary>
        public bool Held => _held;

        private void Hold(float now)
        {
            if (_held) return;
            _held = true;
            _left = gameObject.activeSelf ? Mathf.Max(0f, _until - now) : 0f;
            if (gameObject.activeSelf) gameObject.SetActive(false);
        }

        private void Resume(float now)
        {
            _held = false;
            if (_left > 0f && _title != null)
            {
                _until = now + _left;
                gameObject.SetActive(true);
            }
            _left = 0f;
        }

        /// <summary>Puts a card in the queue as a finished building would, shown at the next tick (for a test).</summary>
        public void Announce(string title, string line, Vector2Int cell) => _queue.Enqueue((title, line, cell));

        private void Next(float now)
        {
            if (_queue.Count == 0) { gameObject.SetActive(false); return; }
            Build();
            (string title, string line, Vector2Int cell) = _queue.Dequeue();
            _title.text = title;
            _line.text = _queue.Count > 0 ? line + "  ·  " + MoreText(_queue.Count) : line;
            _cell = cell;
            _until = now + ShowSeconds;
            gameObject.SetActive(true);
        }

        /// <summary>"+1 more" when others wait behind this one.</summary>
        public static string MoreText(int waiting) => Strings.Format("notice.more", waiting);

        /// <summary>Closes the card; the next waiting one, if any, shows at the next tick.</summary>
        public void Close()
        {
            _until = 0f;
            if (gameObject != null) gameObject.SetActive(false);
        }
    }
}
