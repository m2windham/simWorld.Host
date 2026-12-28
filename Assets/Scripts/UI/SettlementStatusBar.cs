using System.Collections.Generic;
using System.Globalization;
using System.Text;
using SimWorld.God.View;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SimWorldHost.UI
{
    /// <summary>
    /// The top of the map (B3 "Nightwatch", 2026-12-06): three dark cards, no bar across the screen. Every field
    /// comes off <see cref="GodViewSnapshot"/> as the core wrote it; nothing here is derived from a rule the host
    /// would have to keep in step with the simulation.
    ///
    /// <para/>What each part is for, because §9 says an element that answers no question is decoration:
    /// <list type="bullet">
    /// <item><b>The badge</b> (top left): which settlement the god is attending (the read-back of focus,
    /// <see cref="GodViewSnapshot.FocusedSettlementTile"/>), in the display face, and the era under it: the era
    /// it is in, the next and how far toward it (<see cref="EraOutlook.Progress"/>, also drawn as the ring round
    /// the era's icon). The era is what gates half the edicts; a click on the badge opens the
    /// <see cref="EraPanel"/>: the missing gates, the conditions, what the era opened, renewal and rivals.</item>
    /// <item><b>The stats</b> (beside it, two by two): people, food in days
    /// (<see cref="SettlementSummary.FoodDays"/>), mood and health, the focused settlement's own means. These are
    /// what an edict is chosen to move. With no settlement in focus they are the civilization's.</item>
    /// <item><b>The clock</b> (top right): <see cref="GodViewSnapshot.DateShortLabel"/> verbatim ("15 Frosttide, 18h":
    /// the quadrum, so the season comes with it, and the hour), with <see cref="GodViewSnapshot.DateTimeLabel"/>, the
    /// long form with the year, as its tooltip; the host's pacing state
    /// (<see cref="TimeControls.StateLabel"/>), and under them <see cref="ClockSlot"/>, where the shell puts the
    /// pause and speed buttons.</item>
    /// </list>
    /// Resource counts are <see cref="StockReadout"/>'s; conditions in force are chips in the <see cref="AlertsStrip"/>.
    ///
    /// <para/>The era line tightens when it is longer than its slot (<see cref="Tightness"/> 2: the era without
    /// "toward"); the name, the stats, the date and the speed each have a slot of their own and are never cut.
    ///
    /// <para/>Driven by <see cref="UiShell"/>, which captures one snapshot per refresh and hands it to
    /// <see cref="Render"/>. The bar never captures on its own, so two panels never show two different ticks.
    /// </summary>
    public sealed class SettlementStatusBar : MonoBehaviour
    {
        /// <summary>The cards' height at 100% text, from the top margin.</summary>
        public const float BaseHeight = 56f;

        /// <summary>The cards' height at the text size in force: they hold three lines at the left and two at the
        /// right, so they grow with the text (<see cref="UiStyle.TextScale"/>) or those lines go blank.</summary>
        public static float Height => HeightAt(UiStyle.TextScale);

        /// <summary>The cards' height at text scale <paramref name="scale"/>, never below their 100% height.</summary>
        public static float HeightAt(float scale) => Mathf.Round(BaseHeight * Mathf.Max(1f, scale));

        public const float BadgeWidth = 300f;
        public const float StatsWidth = 210f;
        public const float ClockWidth = 400f;

        /// <summary>The weather line, bottom left of the clock beside the speed buttons.</summary>
        public const float WeatherWidth = 196f;
        private const float Ring = 48f;

        /// <summary>A figure's icon, square, beside its value.</summary>
        public const float StatIconSize = 18f;

        private readonly StringBuilder _builder = new StringBuilder(128);

        private TextMeshProUGUI _place;
        private TextMeshProUGUI _era;
        private TextMeshProUGUI _path;
        private RectTransform _badge;
        private RectTransform _gatesRect;
        private System.Action _openPath;
        private TextMeshProUGUI _date;
        private TextMeshProUGUI _weather;
        private UiTip _weatherTip;
        private Image _weatherMark;
        private const float WeatherMarkSize = 14f;
        private UiTip _badgeTip;
        private string _historyShown = string.Empty;
        private static string BadgeTip => Strings.Get("status.badgeTip");

        /// <summary>The badge's tooltip as it stands: what the badge is, then the paths taken, when there are any.</summary>
        public string ShownBadgeTip => _badgeTip != null ? _badgeTip.Text : null;
        private static string WeatherTip => Strings.Get("status.weatherTip");
        private TextMeshProUGUI _time;
        private readonly TextMeshProUGUI[] _stats = new TextMeshProUGUI[4];
        private string _eraFull, _eraShort;
        private string _shownNeeds;
        private RectTransform _clockSlot;
        private RectTransform _statsCard;
        private RectTransform _clockCard;
        private RectTransform _when;
        private GridLayoutGroup _statsGrid;

        /// <summary>How far the era line had to tighten to fit: 0 not at all, 2 the short era.</summary>
        public int Tightness { get; private set; }
        private Image _eraIcon;
        private Image _ring;
        private GameObject _gates;
        private EraPanel _eraPanel;
        private GodViewSnapshot _lastSnapshot;
        private static readonly List<string> NoGates = new List<string>();

        private static readonly string[] StatNames = { "People", "Food", "Mood", "Health" };

        /// <summary>
        /// Each figure's icon, in <see cref="StatNames"/> order, as (folder, handle). Where the art exists the icon
        /// stands in for the word (text cleanup, 2026-12-12) and the word opens the figure's tooltip; where it does not
        /// the word stays. Health's glyph (a heart with a pulse) came with UI round 2, 2026-12-14.
        /// </summary>
        private static readonly string[,] StatIcons =
        {
            { UiArt.Dock, "People" },
            { UiArt.Needs, "Food" },
            { UiArt.Needs, "Mood" },
            { UiArt.Needs, "Health" },
        };

        /// <summary>The four figures' tooltips, in <see cref="StatNames"/> order. Each opens with the figure's name,
        /// because the card may show its icon in place of the word.</summary>
        public static string[] StatTips => new[]
        {
            Strings.Get("status.tip.People"),
            Strings.Get("status.tip.Food"),
            Strings.Get("status.tip.Mood"),
            Strings.Get("status.tip.Health"),
        };

        private readonly bool[] _statIconShown = new bool[4];

        /// <summary>For each figure, whether its icon stands in for its word.</summary>
        public IReadOnlyList<bool> ShownStatIcons => _statIconShown;

        private static string DateTip => Strings.Get("status.dateTip");
        private UiTip _dateTip;

        /// <summary>The date's tooltip as it stands: the long date with the year, then what the line is.</summary>
        public string ShownDateTip => _dateTip != null ? _dateTip.Text : null;

        // Read-back of what is drawn, for a test assembly that does not reference UnityEngine.UI.
        public string ShownPlace => _place != null ? _place.text : null;

        /// <summary>The four stats as one line: "People 23   Food 86 d   Mood 62%   Health 100%".</summary>
        public string ShownNeeds => _shownNeeds;
        public string ShownDate => _date != null ? _date.text : null;

        /// <summary>The weather line under the date: "Winter · Rain · 4 °C".</summary>
        public string ShownWeather => _weather != null ? _weather.text : null;

        /// <summary>The weather glyph's name as shown beside the line (null: none shown), for tests.</summary>
        public string ShownWeatherMark => _weatherMark != null && _weatherMark.gameObject.activeSelf && _weatherMark.sprite != null ? _weatherMark.sprite.name : null;
        public string ShownTime => _time != null ? _time.text : null;
        public string ShownEra => _era != null ? _era.text : null;

        /// <summary>The badge's path line as drawn, or null when the era offers no path.</summary>
        public string ShownPath => _path != null && _path.gameObject.activeSelf ? _path.text : null;

        /// <summary>The badge grows by this much at 100% text when it carries the era's path line.</summary>
        public const float BasePathLine = 20f;

        /// <summary>The badge grows by this much when it carries the era's path line, at the text size in force.</summary>
        public static float PathLine => PathLineAt(UiStyle.TextScale);

        /// <summary>The path line's height at text scale <paramref name="scale"/>.</summary>
        public static float PathLineAt(float scale) => Mathf.Round(BasePathLine * Mathf.Max(1f, scale));

        /// <summary>The badge's path line: "Path: Palace economy". While the choice is open the decision card and the page
        /// carry the prompt and its time left; the badge has room for one short line.</summary>
        public static string PathText(EraPathView path) =>
            path == null ? null : Strings.Format("status.path", path.CurrentPathLabel ?? Strings.Get("status.noPathYet"));

        /// <summary>What the path line does when clicked: the shell opens the path page.</summary>
        public void BindPath(System.Action openPath) => _openPath = openPath;

        /// <summary>The era's progress as the ring draws it, 0-1.</summary>
        public float ShownProgress => _ring != null ? _ring.fillAmount : 0f;

        /// <summary>Where the shell puts the pause and speed buttons, inside the clock card.</summary>
        public RectTransform ClockSlot
        {
            get
            {
                Build();
                return _clockSlot;
            }
        }

        /// <summary>The missing gates as listed when the era panel is open; empty when it is closed.</summary>
        public IReadOnlyList<string> ShownGates => GatesOpen ? _eraPanel.ShownGates : NoGates;

        /// <summary>The era panel under the badge (shown while <see cref="GatesOpen"/>).</summary>
        public EraPanel EraPanel => _eraPanel;

        public bool GatesOpen => _gates != null && _gates.activeSelf;

        // ---- the era, in words ----

        /// <summary>The era readout: the era the civilization is in, the next and how far toward it
        /// (<see cref="EraOutlook.Progress"/>, 0-1).</summary>
        public static string EraText(string current, string next, float progress)
        {
            if (current == null) return next == null ? Strings.Get("status.noEra") : Strings.Format("status.nextEra", next, EraPanel.Percent(progress));
            if (next == null) return Strings.Format("status.finalEra", current);
            return Strings.Format("status.eraToNext", current, next, EraPanel.Percent(progress));
        }

        /// <summary>The era readout when the slot is short of room: "Next: Bronze age 43%" (the badge's icon is the
        /// era it is in).</summary>
        public static string ShortEraText(string current, string next, float progress)
        {
            if (current == null || next == null) return EraText(current, next, progress);
            return Strings.Format("status.nextEra", next, EraPanel.Percent(progress));
        }

        /// <summary>
        /// How far a line of values must tighten to fit <paramref name="room"/> (see <see cref="Tightness"/>):
        /// <paramref name="full"/>, <paramref name="small"/> and <paramref name="shortEra"/> are its widths at
        /// each step. No room known yet (0 or less) is no tightening.
        /// </summary>
        public static int TightnessFor(float room, float full, float small, float shortEra)
        {
            if (room <= 0f || full <= room) return 0;
            if (small <= room) return 1;
            return shortEra <= room ? 2 : 3;
        }

        /// <summary>One missing gate: its name and where it stands.</summary>
        public static string GateText(string label, bool isCurrent, bool canStartNow, float progress, IReadOnlyList<string> lockedBehind)
        {
            string pct = ResearchPanel.Percent(progress);
            if (isCurrent) return Strings.Format("status.gateResearching", label, pct);
            string state;
            if (canStartNow) state = Strings.Get("status.gateReady");
            else if (lockedBehind != null && lockedBehind.Count > 0) state = Strings.Format("status.gateNeeds", string.Join(", ", lockedBehind));
            else state = Strings.Get("status.gateLocked");
            return progress > 0f ? Strings.Format("status.gateWithShare", label, state, pct) : Strings.Format("status.gate", label, state);
        }

        /// <summary>The era line's slot: the badge less its ring and padding.</summary>
        public const float EraSlot = BadgeWidth - Ring - 3f * UiStyle.Padding;

        /// <summary>Puts the full era on its line, or the short one when the full does not fit.</summary>
        private void Fit()
        {
            string full = _eraFull ?? _era.text;
            _era.text = full;
            Tightness = 0;
            if (_eraShort == null) return;
            float want = _era.GetPreferredValues(full).x;
            if (want <= EraSlot) return;
            Tightness = 2;
            _era.text = _eraShort;
        }

        /// <summary>Builds the three cards inside this GameObject's rect (the top band of the screen). Idempotent.</summary>
        public void Build()
        {
            if (_place != null) return;

            // ---- the badge ----
            RectTransform badge = Card("Badge", new Vector2(0f, 1f), 0f, BadgeWidth);
            _badge = badge;
            Button badgeButton = badge.gameObject.AddComponent<Button>();
            UiStyle.Voice(badgeButton);
            badgeButton.transition = Selectable.Transition.None;
            UiLever.Tag(badgeButton, Lever.ViewEra);
            badgeButton.onClick.AddListener(ToggleGates);
            _badgeTip = UiTip.Set(badgeButton, BadgeTip);

            RectTransform ringRect = UiStyle.CreateRect("Ring", badge);
            ringRect.anchorMin = ringRect.anchorMax = new Vector2(0f, 0.5f);
            ringRect.pivot = new Vector2(0f, 0.5f);
            ringRect.anchoredPosition = new Vector2(UiStyle.Padding, 0f);
            ringRect.sizeDelta = new Vector2(Ring, Ring);
            Image track = UiStyle.AddFill(ringRect.gameObject, new Color(1f, 1f, 1f, 0.12f));
            track.sprite = UiSprites.Ring((int)(Ring * 0.5f), 4, UiBorder.Solid);
            track.raycastTarget = false;
            RectTransform fill = UiStyle.CreateRect("Progress", ringRect);
            UiStyle.Stretch(fill, 0f);
            _ring = UiStyle.AddFill(fill.gameObject, UiStyle.Accent);
            _ring.sprite = UiSprites.Ring((int)(Ring * 0.5f), 4, UiBorder.Solid);
            _ring.type = Image.Type.Filled;
            _ring.fillMethod = Image.FillMethod.Radial360;
            _ring.fillOrigin = (int)Image.Origin360.Top;
            _ring.fillClockwise = true;
            _ring.fillAmount = 0f;
            _ring.raycastTarget = false;
            RectTransform icon = UiStyle.CreateRect("EraIcon", ringRect);
            icon.anchorMin = icon.anchorMax = new Vector2(0.5f, 0.5f);
            icon.sizeDelta = new Vector2(Ring - 18f, Ring - 18f);
            _eraIcon = icon.gameObject.AddComponent<Image>();
            _eraIcon.raycastTarget = false;
            _eraIcon.preserveAspect = true;
            _eraIcon.gameObject.SetActive(false);

            RectTransform words = UiStyle.CreateRect("Words", badge);
            words.anchorMin = new Vector2(0f, 0f);
            words.anchorMax = new Vector2(1f, 1f);
            words.offsetMin = new Vector2(Ring + 2f * UiStyle.Padding, UiStyle.Spacing);
            words.offsetMax = new Vector2(-UiStyle.Padding, -UiStyle.Spacing);
            VerticalLayoutGroup stack = UiStyle.AddVerticalStack(words.gameObject, 0f, 0f);
            stack.childAlignment = TextAnchor.MiddleLeft;
            _place = UiStyle.CreateText("Place", words, UiStyle.TitleSize + 2, UiStyle.CardInk);
            _place.textWrappingMode = TextWrappingModes.NoWrap;
            _place.overflowMode = TextOverflowModes.Ellipsis;
            _era = UiStyle.CreateText("Era", words, UiStyle.SmallSize, UiStyle.CardMuted);
            // The badge answers the pointer through its name.
            UiStyle.HoverTint(badge.GetComponent<Button>(), _place, 0.8f, 0.65f);
            _era.textWrappingMode = TextWrappingModes.NoWrap;
            _era.overflowMode = TextOverflowModes.Ellipsis;
            // The era's civic path, under the era: its own button, so a click reads the paths rather than the gates.
            _path = UiStyle.CreateText("Path", words, UiStyle.SmallSize, UiStyle.Accent);
            _path.textWrappingMode = TextWrappingModes.NoWrap;
            _path.overflowMode = TextOverflowModes.Ellipsis;
            _path.raycastTarget = true;
            Button pathButton = _path.gameObject.AddComponent<Button>();
            UiStyle.HoverTint(pathButton, _path, 0.8f, 0.65f);
            UiStyle.Voice(pathButton);
            UiLever.Tag(pathButton, Lever.ShowEraPath);
            pathButton.onClick.AddListener(() => _openPath?.Invoke());
            UiTip.Set(pathButton, Strings.Get("status.pathTip"));
            _path.gameObject.SetActive(false);

            // ---- the stats, two by two ----
            RectTransform stats = Card("Stats", new Vector2(0f, 1f), BadgeWidth + UiStyle.Padding, StatsWidth);
            _statsCard = stats;
            GridLayoutGroup grid = stats.gameObject.AddComponent<GridLayoutGroup>();
            _statsGrid = grid;
            int pad = Mathf.RoundToInt(UiStyle.Padding);
            grid.padding = new RectOffset(pad, pad, Mathf.RoundToInt(UiStyle.Spacing), Mathf.RoundToInt(UiStyle.Spacing));
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 2;
            for (int i = 0; i < StatNames.Length; i++)
            {
                RectTransform cell = UiStyle.CreateRect(StatNames[i], stats);
                UiStyle.AddHorizontalRun(cell.gameObject, 0f, UiStyle.Spacing);
                string folder = StatIcons[i, 0], handle = StatIcons[i, 1];
                Sprite glyph = folder == null ? null : UiArt.Icon(folder, handle, true);
                _statIconShown[i] = glyph != null;
                if (glyph != null)
                {
                    RectTransform iconRect = UiStyle.CreateRect("Icon", cell);
                    Image image = iconRect.gameObject.AddComponent<Image>();
                    image.sprite = glyph;
                    image.preserveAspect = true;
                    image.raycastTarget = false;
                    // A Dusk or dock glyph is white, inked as the word was; a parchment icon keeps its colours.
                    bool white = folder == UiArt.Dock || glyph != UiArt.Icon(folder, handle);
                    image.color = white ? UiStyle.CardMuted : Color.white;
                    UiStyle.Size(iconRect.gameObject, StatIconSize, StatIconSize);
                }
                else
                {
                    TextMeshProUGUI name = UiStyle.CreateText("Name", cell, UiStyle.SmallSize, UiStyle.CardMuted);
                    name.text = Strings.Get("status.stat." + StatNames[i]);
                    name.textWrappingMode = TextWrappingModes.NoWrap;
                }
                _stats[i] = UiStyle.CreateText("Value", cell, UiStyle.SmallSize, UiStyle.CardInk, FontStyles.Bold);
                _stats[i].textWrappingMode = TextWrappingModes.NoWrap;
                UiTip.Set(cell, StatTips[i]);
            }

            // ---- the clock ----
            RectTransform clock = Card("Clock", new Vector2(1f, 1f), 0f, ClockWidth);
            _clockCard = clock;
            RectTransform top = UiStyle.CreateRect("When", clock);
            _when = top;
            top.anchorMin = new Vector2(0f, 1f);
            top.anchorMax = new Vector2(1f, 1f);
            top.pivot = new Vector2(0.5f, 1f);
            UiStyle.AddHorizontalRun(top.gameObject, 0f, UiStyle.Padding);
            _date = UiStyle.CreateText("Date", top, UiStyle.SmallSize, UiStyle.CardInk);
            _date.textWrappingMode = TextWrappingModes.NoWrap;
            _date.overflowMode = TextOverflowModes.Ellipsis;
            UiStyle.Size(_date.gameObject, -1f, -1f).flexibleWidth = 1f;
            _time = UiStyle.CreateText("Time", top, UiStyle.SmallSize, UiStyle.AccentInk, FontStyles.Bold);
            _time.textWrappingMode = TextWrappingModes.NoWrap;
            _time.overflowMode = TextOverflowModes.Ellipsis;
            _time.alignment = TextAlignmentOptions.Right;
            _dateTip = UiTip.Set(_date, DateTip);
            UiTip.Set(_time, Strings.Get("status.speedTip"));
            _clockSlot = UiStyle.CreateRect("Controls", clock);
            _clockSlot.anchorMin = new Vector2(0f, 0f);
            _clockSlot.anchorMax = new Vector2(1f, 0f);
            _clockSlot.pivot = new Vector2(0.5f, 0f);
            // The open settlement's season and weather (GodViewSnapshot.AmbienceAt), left of the right-aligned speeds.
            _weather = UiStyle.CreateText("Weather", clock, UiStyle.SmallSize, UiStyle.CardMuted);
            var weather = (RectTransform)_weather.transform;
            weather.anchorMin = weather.anchorMax = new Vector2(0f, 0f);
            weather.pivot = new Vector2(0f, 0f);
            weather.anchoredPosition = new Vector2(UiStyle.Padding, UiStyle.Spacing);
            weather.sizeDelta = new Vector2(WeatherWidth, 0f);
            _weather.textWrappingMode = TextWrappingModes.NoWrap;
            _weather.overflowMode = TextOverflowModes.Ellipsis;
            _weather.alignment = TextAlignmentOptions.MidlineLeft;
            _weatherTip = UiTip.Set(_weather, WeatherTip);
            // The weather as a glyph, as a weather app shows it; the line then keeps the season and the air.
            RectTransform mark = UiStyle.CreateRect("WeatherMark", clock);
            mark.anchorMin = mark.anchorMax = new Vector2(0f, 0f);
            mark.pivot = new Vector2(0f, 0.5f);
            mark.sizeDelta = new Vector2(WeatherMarkSize, WeatherMarkSize);
            _weatherMark = mark.gameObject.AddComponent<Image>();
            _weatherMark.raycastTarget = false;
            _weatherMark.preserveAspect = true;
            _weatherMark.color = UiStyle.CardMuted;
            _weatherMark.gameObject.SetActive(false);

            // The era panel hangs under the badge, over everything built after the bar.
            RectTransform gates = UiStyle.CreateRect("EraGates", transform);
            gates.anchorMin = new Vector2(0f, 1f);
            gates.anchorMax = new Vector2(0f, 1f);
            gates.pivot = new Vector2(0f, 1f);
            gates.anchoredPosition = new Vector2(0f, -Height - UiStyle.Spacing);
            _gatesRect = gates;
            gates.sizeDelta = new Vector2(EraPanel.Width, 0f);
            Canvas over = gates.gameObject.AddComponent<Canvas>();
            over.overrideSorting = true;
            over.sortingOrder = 30;
            gates.gameObject.AddComponent<GraphicRaycaster>();
            RectTransform box = UiStyle.DecoratePanel(gates.gameObject, UiStyle.PanelFill, fitContent: true);
            _eraPanel = box.gameObject.AddComponent<EraPanel>();
            _eraPanel.Build();
            _gates = gates.gameObject;
            _gates.SetActive(false);
            LayOut();
        }

        /// <summary>
        /// Sizes the cards and everything in them that depends on their height, for the text size in force
        /// (<see cref="Height"/>): the shell calls this again when the text size changes. The widths stay: the cards
        /// already fill the top of the narrowest canvas (1024 wide at 125% UI scale), and every line in them cuts or
        /// shortens what does not fit across.
        /// </summary>
        public void LayOut()
        {
            Build();
            float height = Height;
            float half = height * 0.5f;
            _statsCard.sizeDelta = new Vector2(_statsCard.sizeDelta.x, height);
            _clockCard.sizeDelta = new Vector2(_clockCard.sizeDelta.x, height);
            int pad = Mathf.RoundToInt(UiStyle.Padding);
            _statsGrid.cellSize = new Vector2((StatsWidth - 2f * pad) * 0.5f, (height - 2f * UiStyle.Spacing) * 0.5f);
            _when.offsetMin = new Vector2(UiStyle.Padding, -half + 2f);
            _when.offsetMax = new Vector2(-UiStyle.Padding, -2f);
            _clockSlot.offsetMin = new Vector2(UiStyle.Padding * 0.5f, UiStyle.Spacing);
            _clockSlot.offsetMax = new Vector2(-UiStyle.Padding * 0.5f, half - 2f);
            var weather = (RectTransform)_weather.transform;
            float line = half - 2f - UiStyle.Spacing;
            weather.sizeDelta = new Vector2(weather.sizeDelta.x, line);
            var mark = (RectTransform)_weatherMark.transform;
            // Inside the card's left padding, where the weather line starts (PR 87 recheck: left at 0 it sat on the edge).
            mark.anchoredPosition = new Vector2(UiStyle.Padding, UiStyle.Spacing + line * 0.5f);
            SizeBadge(_path.gameObject.activeSelf);
        }

        // The badge: the cards' height, and the path line under the era while it shows; the era panel hangs under it.
        private void SizeBadge(bool path)
        {
            float height = Height + (path ? PathLine : 0f);
            if (_badge.sizeDelta.y == height) return;
            _badge.sizeDelta = new Vector2(_badge.sizeDelta.x, height);
            _gatesRect.anchoredPosition = new Vector2(0f, -height - UiStyle.Spacing);
        }

        // A dark card at the top of the band, anchored at its corner (left or right), Height tall.
        private RectTransform Card(string name, Vector2 anchor, float inset, float width)
        {
            RectTransform card = UiStyle.CreateRect(name, transform);
            card.anchorMin = card.anchorMax = anchor;
            card.pivot = anchor;
            card.anchoredPosition = new Vector2(anchor.x > 0.5f ? -inset : inset, 0f);
            card.sizeDelta = new Vector2(width, Height);
            UiStyle.DecorateCard(card.gameObject, fitContent: false);
            return card;
        }

        /// <summary>Opens or closes the era panel under the badge.</summary>
        public void ToggleGates()
        {
            Build();
            _gates.SetActive(!_gates.activeSelf);
            if (_gates.activeSelf && _lastSnapshot != null) _eraPanel.Render(_lastSnapshot.Era, _lastSnapshot.Edicts);
        }

        /// <summary>The host's tick pacing (<see cref="TimeControls.StateLabel"/>), beside the date it moves.
        /// Not from the snapshot: whether the host is asking for ticks is the host's own state.</summary>
        public void ShowTime(string state)
        {
            Build();
            string text = state ?? string.Empty;
            if (_time.text == text) return;
            _time.text = text;
        }

        /// <summary>Shows <paramref name="snapshot"/>. Called at the shell's refresh rate, not per frame.</summary>
        public void Render(GodViewSnapshot snapshot)
        {
            Build();

            if (!snapshot.ContentLoaded)
            {
                // GodViewSnapshot.ContentLoaded's own doc: say so, rather than draw an empty civilization.
                _place.text = Strings.Get("status.noContent");
                _place.color = UiStyle.CardBad;
                ShowStats(null, null, null, null);
                _eraIcon.gameObject.SetActive(false);
                _ring.fillAmount = 0f;
                _gates.SetActive(false);
                _lastSnapshot = null;
                _date.text = string.Empty;
                _weather.text = string.Empty;
                ShowWeatherMark(null);
                _eraFull = _eraShort = null;
                _era.text = string.Empty;
                ShowPath(null);
                return;
            }

            _place.color = UiStyle.CardInk;
            EraOutlook era = snapshot.Era;
            _lastSnapshot = snapshot;
            Sprite icon = UiArt.Icon(UiArt.Eras, era.CurrentEraDefName, true);
            _eraIcon.sprite = icon;
            // The Dusk glyph is white, drawn in the era's accent; a parchment icon (no glyph yet) in its own colours.
            _eraIcon.color = icon != null && icon != UiArt.Icon(UiArt.Eras, era.CurrentEraDefName) ? UiStyle.Accent : Color.white;
            _eraIcon.gameObject.SetActive(icon != null);
            _ring.fillAmount = Mathf.Clamp01(era.NextEraLabel == null ? 1f : era.Progress);
            if (_gates.activeSelf) _eraPanel.Render(snapshot.Era, snapshot.Edicts);
            // The era is always the core's current one (EraOutlook.CurrentEraLabel), as the era panel and the
            // new-era card read it, so the three never name two eras at once.
            Show(FormatPlace(snapshot), null,
                EraText(era.CurrentEraLabel, era.NextEraLabel, era.Progress),
                ShortEraText(era.CurrentEraLabel, era.NextEraLabel, era.Progress),
                snapshot.DateShortLabel);
            string dateTip = snapshot.DateTimeLabel + "\n" + DateTip;
            if (_dateTip.Text != dateTip) _dateTip.Text = dateTip;
            FormatStats(snapshot);
            ShowPath(PathText(era.Path));
            string history = EraPathPage.HistoryText(era.PathHistory);
            if (history != _historyShown)
            {
                _historyShown = history;
                _badgeTip.Text = history.Length == 0 ? BadgeTip : BadgeTip + "\n" + Strings.Format("status.pathsTaken", history);
            }
            AmbienceView ambience = snapshot.FocusedSettlementTile.HasValue ? GodViewSnapshot.AmbienceAt(snapshot.FocusedSettlementTile.Value) : null;
            Sprite weatherMark = ambience == null ? null : UiArt.Icon(UiArt.Weather, ambience.WeatherDefName);
            ShowWeatherMark(weatherMark);
            string weather = ambience == null ? string.Empty
                : FitWeatherLine(ambience.SeasonLabel, ambience.WeatherLabel, ambience.OutdoorTemperature, weatherMark != null,
                    t => _weather.GetPreferredValues(t).x, ((RectTransform)_weather.transform).sizeDelta.x);
            if (weather != _weather.text)
            {
                _weather.text = weather;
                // The line is cut short at its end when long (the season goes first, the air never), and drops the
                // weather's word when its glyph shows: the tip says it whole, words and all.
                string whole = ambience == null ? string.Empty : WeatherText(ambience.SeasonLabel, ambience.WeatherLabel, ambience.OutdoorTemperature);
                _weatherTip.Text = whole.Length == 0 ? WeatherTip : whole + "\n" + WeatherTip;
            }
        }

        /// <summary>The weather line in the core's words: its season, its weather (none without a map) and the outdoor
        /// air, rounded: "Winter · Rain · -4 °C".</summary>
        public static string WeatherText(string season, string weather, float celsius)
        {
            string text = Strings.Format("status.celsius", Mathf.RoundToInt(celsius).ToString(CultureInfo.InvariantCulture));
            if (!string.IsNullOrEmpty(weather)) text = weather + "  ·  " + text;
            if (!string.IsNullOrEmpty(season)) text = season + "  ·  " + text;
            return text;
        }

        /// <summary>The line beside the weather glyph, the air first, as a weather app puts it: "-4 °C  ·  Winter".
        /// The line is narrow and cut at its end, so a long season ("Permanent summer") is what loses letters,
        /// never the temperature the player reads it for; the tip still says it whole. With a glyph
        /// (<paramref name="marked"/>) the weather's word goes, as the glyph says it; without one it follows the
        /// air: "-4 °C  ·  Rain  ·  Winter".</summary>
        public static string WeatherLine(string season, string weather, float celsius, bool marked)
        {
            string text = Strings.Format("status.celsius", Mathf.RoundToInt(celsius).ToString(CultureInfo.InvariantCulture));
            if (!marked && !string.IsNullOrEmpty(weather)) text += "  ·  " + weather;
            if (!string.IsNullOrEmpty(season)) text += "  ·  " + season;
            return text;
        }

        /// <summary>
        /// <see cref="WeatherLine"/>, or, when that is wider than <paramref name="room"/> by <paramref name="width"/>, the
        /// line without the season: a long season ("Permanent summer") was cut mid-word at 1280 ("Permanent s...", the
        /// Dec 27 Editor run). Whole words or none; the tip still says the season.
        /// </summary>
        public static string FitWeatherLine(string season, string weather, float celsius, bool marked, System.Func<string, float> width, float room)
        {
            string line = WeatherLine(season, weather, celsius, marked);
            if (string.IsNullOrEmpty(season) || width == null || room <= 0f || width(line) <= room) return line;
            return WeatherLine(null, weather, celsius, marked);
        }

        private void ShowWeatherMark(Sprite sprite)
        {
            if (_weatherMark == null) return;
            bool shown = sprite != null;
            if (shown) _weatherMark.sprite = sprite;
            if (_weatherMark.gameObject.activeSelf != shown) _weatherMark.gameObject.SetActive(shown);
            var line = (RectTransform)_weather.transform;
            float left = UiStyle.Padding + (shown ? WeatherMarkSize + 4f : 0f);
            if (line.anchoredPosition.x != left)
            {
                line.anchoredPosition = new Vector2(left, line.anchoredPosition.y);
                line.sizeDelta = new Vector2(WeatherWidth - (shown ? WeatherMarkSize + 4f : 0f), line.sizeDelta.y);
            }
        }

        /// <summary>Shows <paramref name="line"/> under the era (null: no line) and sizes the badge and the gates under it.</summary>
        public void ShowPath(string line)
        {
            Build();
            bool shown = line != null;
            if (shown) _path.text = line;
            if (_path.gameObject.activeSelf != shown) _path.gameObject.SetActive(shown);
            SizeBadge(shown);
        }

        /// <summary>Lays the cards out for these values (<see cref="Render"/>'s, or a test's longest ones).
        /// <paramref name="needs"/> is unused since the stats moved to their own cells; kept for callers.</summary>
        public void Show(string place, string needs, string era, string shortEra, string date)
        {
            Build();
            _place.text = place;
            _eraFull = era;
            _eraShort = shortEra;
            _era.text = era;
            _date.text = date;
            Fit();
        }

        private string FormatPlace(GodViewSnapshot s)
        {
            CivilizationSummary civ = s.Civilization;
            if (civ.SettlementCount == 0) return Strings.Get("status.noSettlement");

            SettlementSummary focused = FindFocused(s);
            if (focused != null) return focused.Name;
            return Strings.Format(civ.SettlementCount == 1 ? "status.civOne" : "status.civMany",
                civ.SettlementCount.ToString(CultureInfo.InvariantCulture));
        }

        private void FormatStats(GodViewSnapshot s)
        {
            // The same place the badge names: the focused settlement, or the civilization with none.
            SettlementSummary focused = FindFocused(s);
            int population = focused != null ? focused.TotalPopulation : s.Civilization.TotalPopulation;
            if (population == 0)
            {
                // A mean over nobody is not zero, it is nothing. "Mood 0%" for an empty place would read as despair.
                ShowStats("0", "—", "—", "—");
                return;
            }
            string food = focused != null ? FoodStat(focused.FoodDays, focused.MeanFoodNeed) : Percent(s.Civilization.MeanFoodNeed);
            float mood = focused != null ? focused.MeanMood : s.Civilization.MeanMood;
            float health = focused != null ? focused.MeanHealth : s.Civilization.MeanHealth;
            ShowStats(population.ToString(CultureInfo.InvariantCulture), food, Percent(mood), Percent(health));
            _stats[1].color = focused != null && focused.FoodDays.HasValue && focused.FoodDays.Value < 5f ? UiStyle.CardBad : UiStyle.CardInk;
            _stats[2].color = mood < 0.35f ? UiStyle.CardBad : UiStyle.CardInk;
            _stats[3].color = health < 0.5f ? UiStyle.CardBad : UiStyle.CardInk;
        }

        /// <summary>Food as days in store, short: "86 d", "1 d", "&lt;1 d"; with no days (nobody to feed) the food
        /// need's mean.</summary>
        public static string FoodStat(float? days, float meanFoodNeed)
        {
            if (!days.HasValue) return Percent(meanFoodNeed);
            int whole = Mathf.FloorToInt(Mathf.Max(0f, days.Value));
            return whole == 0 ? Strings.Get("status.foodUnderDay") : whole == 1 ? Strings.Get("status.foodOneDay")
                : Strings.Format("status.foodDays", whole.ToString(CultureInfo.InvariantCulture));
        }

        private void ShowStats(string people, string food, string mood, string health)
        {
            _stats[0].text = people ?? string.Empty;
            _stats[1].text = food ?? string.Empty;
            _stats[2].text = mood ?? string.Empty;
            _stats[3].text = health ?? string.Empty;
            if (people == null)
            {
                _shownNeeds = null;
                return;
            }
            _builder.Clear();
            for (int i = 0; i < StatNames.Length; i++)
            {
                if (i > 0) _builder.Append("   ");
                _builder.Append(Strings.Get("status.stat." + StatNames[i])).Append(' ').Append(_stats[i].text);
            }
            _shownNeeds = _builder.ToString();
        }

        /// <summary>The settlement the god is attending, by the snapshot's own focus, or null with none.</summary>
        public static SettlementSummary FindFocused(GodViewSnapshot s)
        {
            if (!s.FocusedSettlementTile.HasValue) return null;

            int tile = s.FocusedSettlementTile.Value;
            for (int i = 0; i < s.Settlements.Count; i++)
            {
                if (s.Settlements[i].Tile == tile) return s.Settlements[i];
            }
            return null;
        }

        private static string Percent(float fraction) =>
            Strings.Format("percent", Mathf.RoundToInt(Mathf.Clamp01(fraction) * 100f).ToString(CultureInfo.InvariantCulture));
    }
}
