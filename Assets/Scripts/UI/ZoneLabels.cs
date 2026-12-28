using System;
using System.Collections.Generic;
using System.Globalization;
using SimWorld.Map;
using SimWorld.Map.View;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SimWorldHost.UI
{
    /// <summary>
    /// A name on each stockpile and field, where the zone lies on the map: "Rice field", "Store: food, materials".
    /// <see cref="ZoneOverlay"/> draws the zones as a tinted hatch (stockpile, blue) and tinted furrows (field,
    /// yellow), and that was all: the playtest of 2026-12-24 saw "yellow or blue shaded areas across the map" with
    /// "no definition". A real farm's field has a name and a crop, a warehouse has a sign over the door, and
    /// Cities: Skylines writes a district's name across it, so the shading now says what it is where it is.
    ///
    /// <para/>Read from <see cref="SettlementLevers.Zones"/> every <see cref="PollSeconds"/>; placed over the zone's
    /// <see cref="AnchorCell"/> each frame by projecting it through the camera. A screen-space card under every
    /// panel (built first on the shell's canvas), never taking a click, hidden with the other player marks
    /// (<see cref="MapOverlays.Hidden"/>), past <see cref="MaxViewSize"/> where the zones are specks, and while no
    /// settlement is open.
    /// </summary>
    public sealed class ZoneLabels : MonoBehaviour
    {
        public const float PollSeconds = 1f;

        /// <summary>Above this ViewSize a zone is a few pixels across and its name would cover it.</summary>
        public const float MaxViewSize = 90f;

        /// <summary>A zone smaller than this gets no name at the far zooms (above <see cref="SmallViewSize"/>),
        /// where its name would be bigger than it.</summary>
        public const int SmallCells = 9;

        public const float SmallViewSize = 30f;

        private const float StripeWidth = 4f;

        private readonly List<Entry> _entries = new List<Entry>();
        private readonly List<Card> _cards = new List<Card>();
        private RectTransform _root;
        private RectTransform _canvas;
        private float _nextPoll;
        private bool _open;

        /// <summary>The names placed now, in zone order, for tests.</summary>
        public IReadOnlyList<string> ShownNames
        {
            get
            {
                var names = new List<string>();
                foreach (Card c in _cards) if (c.Root.gameObject.activeSelf) names.Add(c.Text.text);
                return names;
            }
        }

        private struct Entry
        {
            public string Name;
            public Vector2Int Anchor;
            public int Cells;
            public ZoneKind Kind;
        }

        private sealed class Card
        {
            public RectTransform Root;
            public Image Stripe;
            public TextMeshProUGUI Text;
        }

        // ---------------------------------------------------------------- what a zone is called

        /// <summary>A field's name, marked when its sowing is stopped, on the map and in the inspector alike.</summary>
        public static string WithSowing(string name, bool allowSow) => allowSow ? name : Strings.Format("zone.sowingStopped", name);

        /// <summary>
        /// The name a zone wears on the map. A field is called by its crop ("Rice field"), and says so when sowing
        /// is stopped; a stockpile by the name a settlement gave it, or else by what it keeps (<see cref="StoreName"/>).
        /// <paramref name="labelOf"/> is the content's label for a defName (<see cref="DefLabels.LabelOf"/>).
        /// </summary>
        public static string NameFor(ZoneView zone, Func<string, string> labelOf)
        {
            if (zone == null) return string.Empty;
            if (zone.Kind == ZoneKind.Growing)
            {
                string crop = zone.PlantDefToGrow != null ? CropWord(labelOf(zone.PlantDefToGrow)) : null;
                string name = string.IsNullOrEmpty(crop) ? Strings.Get("zone.field") : Strings.Format("zone.cropField", crop);
                return WithSowing(name, zone.AllowSow);
            }
            if (!string.IsNullOrEmpty(zone.Label) && zone.Label != "Stockpile") return zone.Label; // not player text: the core's default name
            var kept = new List<string>(zone.Allowed.Count);
            foreach (DefOption o in zone.Allowed) kept.Add(o.DefName);
            return StoreName(kept);
        }

        /// <summary>A crop's content label as the word before "field": "rice crop" → "Rice", "potato plant" →
        /// "Potato".</summary>
        public static string CropWord(string label)
        {
            if (string.IsNullOrWhiteSpace(label)) return null;
            string w = label.Trim();
            foreach (string tail in new[] { " crop", " plant", " bush" }) // not player text: the core's English labels
            {
                if (w.EndsWith(tail, StringComparison.OrdinalIgnoreCase)) w = w.Substring(0, w.Length - tail.Length);
            }
            return char.ToUpper(w[0], CultureInfo.InvariantCulture) + w.Substring(1);
        }

        /// <summary>
        /// A stockpile named by what it keeps, in the Build panel's goods groups (<see cref="BuildPanel.GoodsGroups"/>):
        /// "Store: food", "Store: food, materials", "Store: everything" when every group is in, and "Store: nothing"
        /// for an empty filter, which is a real state and worth seeing.
        /// </summary>
        public static string StoreName(IReadOnlyCollection<string> kept)
        {
            if (kept == null || kept.Count == 0) return Strings.Get("zone.storeNothing");
            var set = new HashSet<string>(kept);
            var groups = new List<string>();
            foreach ((string name, string[] defNames) in BuildPanel.GoodsGroups)
            {
                foreach (string d in defNames)
                {
                    if (!set.Contains(d)) continue;
                    groups.Add(BuildPanel.GoodsNameInLine(name));
                    break;
                }
            }
            if (groups.Count == BuildPanel.GoodsGroups.Length) return Strings.Get("zone.storeEverything");
            if (groups.Count == 0) return Strings.Get("zone.storeOther");
            if (groups.Count > 2)
                return Strings.Format("zone.storeMore", groups[0], groups[1], (groups.Count - 2).ToString(CultureInfo.InvariantCulture));
            return Strings.Format("zone.store", Strings.List(groups));
        }

        /// <summary>The zone's cell nearest its middle, so a name sits inside even an L or a ring of a zone.</summary>
        public static Vector2Int AnchorCell(IReadOnlyList<IntVec3> cells)
        {
            if (cells == null || cells.Count == 0) return new Vector2Int(-1, -1);
            double sx = 0, sz = 0;
            foreach (IntVec3 c in cells) { sx += c.x; sz += c.z; }
            double mx = sx / cells.Count, mz = sz / cells.Count;
            IntVec3 best = cells[0];
            double bestD = double.MaxValue;
            foreach (IntVec3 c in cells)
            {
                double d = (c.x - mx) * (c.x - mx) + (c.z - mz) * (c.z - mz);
                if (d < bestD) { bestD = d; best = c; }
            }
            return new Vector2Int(best.x, best.z);
        }

        /// <summary>Whether a zone of <paramref name="cells"/> shows its name at <paramref name="viewSize"/>.</summary>
        public static bool ShowsAt(int cells, float viewSize) =>
            viewSize <= MaxViewSize && (cells >= SmallCells || viewSize <= SmallViewSize);

        // ---------------------------------------------------------------- building and placing

        /// <summary>Builds the root under <paramref name="canvas"/>. Idempotent.</summary>
        public void Build(RectTransform canvas)
        {
            if (_root != null) return;
            _canvas = canvas;
            _root = (RectTransform)transform;
            _root.anchorMin = Vector2.zero;
            _root.anchorMax = Vector2.zero;
            _root.pivot = Vector2.zero;
            _root.anchoredPosition = Vector2.zero;
            _root.sizeDelta = Vector2.zero;
        }

        /// <summary>Whether a settlement's map is the one on screen; nothing is named over the world view.</summary>
        public void SetOpen(bool open) => _open = open;

        /// <summary>Re-reads the zones. Public so a test can step it.</summary>
        public void Poll()
        {
            SettlementLevers levers = MapViewSnapshot.CaptureLevers();
            IReadOnlyList<ZoneView> zones = levers.HasMap ? levers.Zones : Array.Empty<ZoneView>();
            Take(zones);
        }

        /// <summary>Takes <paramref name="zones"/> as the ones to name. Public so a test can hand them over.</summary>
        public void Take(IReadOnlyList<ZoneView> zones)
        {
            _entries.Clear();
            foreach (ZoneView z in zones)
            {
                if (z.Cells.Count == 0) continue;
                _entries.Add(new Entry { Name = NameFor(z, DefLabels.LabelOf), Anchor = AnchorCell(z.Cells), Cells = z.Cells.Count, Kind = z.Kind });
            }
            while (_cards.Count < _entries.Count) _cards.Add(NewCard(_cards.Count));
            for (int i = 0; i < _cards.Count; i++)
            {
                if (i >= _entries.Count) { _cards[i].Root.gameObject.SetActive(false); continue; }
                if (_cards[i].Text.text != _entries[i].Name) _cards[i].Text.text = _entries[i].Name;
                _cards[i].Stripe.color = KindColour(_entries[i].Kind);
            }
        }

        /// <summary>
        /// The card behind a name: the theme's dark map-card fill, a little see-through, under <see cref="UiStyle.CardInk"/>.
        /// Not <see cref="UiStyle.CardTint"/>, which is white for a theme whose card art brings the colour: a plain fill has
        /// no art, and the first DougPC look (2026-12-24) found light ink on a near-white card.
        /// </summary>
        public static Color CardBackground
        {
            get
            {
                Color c = UiStyle.CardFill;
                return new Color(c.r, c.g, c.b, 0.85f);
            }
        }

        /// <summary>The zone's own tint, the same as its hatch (<see cref="ZoneOverlay"/>), so name and shading pair.</summary>
        public static Color KindColour(ZoneKind kind) => kind == ZoneKind.Stockpile
            ? (DefColors.TryPalette("blueprint", out Color s) ? s : new Color(0.35f, 0.56f, 0.71f))
            : (DefColors.TryPalette("leaf_dry", out Color f) ? f : new Color(0.62f, 0.60f, 0.30f));

        private Card NewCard(int index)
        {
            RectTransform rect = UiStyle.CreateRect("ZoneName_" + index.ToString(CultureInfo.InvariantCulture), _root);
            rect.anchorMin = rect.anchorMax = Vector2.zero;
            rect.pivot = new Vector2(0.5f, 0.5f);
            Image back = UiStyle.AddFill(rect.gameObject, CardBackground);
            back.raycastTarget = false;
            HorizontalLayoutGroup run = UiStyle.AddHorizontalRun(rect.gameObject, 6f, 4f);
            run.childAlignment = TextAnchor.MiddleLeft;
            run.childForceExpandWidth = false;
            run.childControlWidth = true;
            run.childControlHeight = true;
            var fit = rect.gameObject.AddComponent<ContentSizeFitter>();
            fit.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            RectTransform stripe = UiStyle.CreateRect("Stripe", rect);
            Image s = UiStyle.AddFill(stripe.gameObject, Color.white);
            s.raycastTarget = false;
            UiStyle.Size(stripe.gameObject, StripeWidth, 18f);

            TextMeshProUGUI text = UiStyle.CreateText("Name", rect, UiStyle.SmallSize, UiStyle.CardInk);
            text.raycastTarget = false;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            return new Card { Root = rect, Stripe = s, Text = text };
        }

        private void Update()
        {
            float now = Time.unscaledTime;
            if (now >= _nextPoll)
            {
                _nextPoll = now + PollSeconds;
                if (_open) Poll();
            }
        }

        private void LateUpdate()
        {
            Camera cam = Camera.main;
            bool any = _open && !MapOverlays.Hidden && cam != null && _canvas != null;
            float viewSize = cam != null ? cam.orthographicSize : 0f;
            for (int i = 0; i < _cards.Count; i++)
            {
                Card card = _cards[i];
                bool show = any && i < _entries.Count && ShowsAt(_entries[i].Cells, viewSize);
                Vector2 local = default;
                if (show)
                {
                    Vector2Int a = _entries[i].Anchor;
                    Vector3 screen = cam.WorldToScreenPoint(new Vector3(a.x + 0.5f, 0.1f, a.y + 0.5f));
                    show = screen.z > 0f && screen.x >= 0f && screen.y >= 0f && screen.x <= Screen.width && screen.y <= Screen.height
                        && RectTransformUtility.ScreenPointToLocalPointInRectangle(_canvas, screen, null, out local);
                }
                if (card.Root.gameObject.activeSelf != show) card.Root.gameObject.SetActive(show);
                if (show) card.Root.anchoredPosition = local + _canvas.rect.size * _canvas.pivot;
            }
        }
    }
}
