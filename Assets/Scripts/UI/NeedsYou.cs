using System.Collections.Generic;
using System.Globalization;
using SimWorld.God.View;
using SimWorld.MindState;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SimWorldHost.UI
{
    /// <summary>How pressing a Needs-you line is: the colour of its dot.</summary>
    public enum NeedTone
    {
        Bad,
        Warn,
        Quiet,
    }

    /// <summary>One citizen who needs the player, and why, in a line.</summary>
    public readonly struct AttentionLine
    {
        public AttentionLine(int thingId, string name, string reason, NeedTone tone)
        {
            ThingId = thingId;
            Name = name;
            Reason = reason;
            Tone = tone;
        }

        public int ThingId { get; }
        public string Name { get; }
        public string Reason { get; }
        public NeedTone Tone { get; }

        public override string ToString() => Name + " | " + Reason;
    }

    /// <summary>
    /// "Needs you", bottom left over the map (B3 "Nightwatch", 2026-12-06): only the citizens the player should look
    /// at now, worst first, up to <see cref="MaxRows"/>, from the focused settlement's roster
    /// (<see cref="GodViewSnapshot.CitizensOf"/>): downed, in a mental break, sick, at risk of breaking (the core's
    /// <c>MoodBand</c>), in low mood, or idle (the core's own idle alert names them). Each line is a coloured dot,
    /// the name, the reason in a few words and "Go", which pans the camera to them. The header counts them against
    /// everyone ("2 of 23 · all people"), and "all people" opens the full roster.
    ///
    /// <para/>Nothing is derived that the core does not say: the reasons are its flags and bands, the mood its number.
    /// The one threshold the host sets is <see cref="LowMood"/>, a reading of the core's level, not a rule.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NeedsYou : MonoBehaviour
    {
        public const float Width = 300f;
        public const int MaxRows = 4;

        /// <summary>Below this mood (0-1) a citizen not yet in a break band is listed as in low mood.</summary>
        public const float LowMood = 0.35f;

        /// <summary>The core's idle alert (<c>Alert.DefName</c> is its type name): its culprits are the idle.</summary>
        public const string IdleAlert = "Alert_ColonistsIdle";

        private readonly List<Row> _rows = new List<Row>();
        private readonly List<AttentionLine> _lines = new List<AttentionLine>();
        private readonly HashSet<int> _idle = new HashSet<int>();
        private TextMeshProUGUI _count;
        private TextMeshProUGUI _calm;
        private RectTransform _list;
        private System.Action<int> _go;
        private System.Action _roster;

        /// <summary>The lines on the card, worst first.</summary>
        public IReadOnlyList<AttentionLine> ShownLines => _lines;

        /// <summary>True once a roster has been drawn and until the card is told there is none.</summary>
        public bool HasRoster { get; private set; }

        /// <summary>The header's count, "2 of 23".</summary>
        public string ShownCount => _count != null ? _count.text : null;

        public void Bind(System.Action<int> go, System.Action roster)
        {
            _go = go;
            _roster = roster;
        }

        public void Build()
        {
            if (_count != null) return;
            ((RectTransform)transform).sizeDelta = new Vector2(Width, 0f);
            UiStyle.DecorateCard(gameObject, fitContent: true);

            RectTransform head = UiStyle.CreateRect("Head", transform);
            HorizontalLayoutGroup run = UiStyle.AddHorizontalRun(head.gameObject, 0f, UiStyle.Spacing);
            run.childAlignment = TextAnchor.MiddleLeft;
            UiStyle.Size(head.gameObject, -1f, 24f);
            TextMeshProUGUI title = UiStyle.CreateText("Title", head, UiStyle.SmallSize, UiStyle.AccentInk, FontStyles.Bold | FontStyles.UpperCase);
            title.text = "Needs you";
            title.characterSpacing = 3f;
            title.textWrappingMode = TextWrappingModes.NoWrap;
            _count = UiStyle.CreateText("Count", head, UiStyle.SmallSize, UiStyle.CardMuted);
            _count.textWrappingMode = TextWrappingModes.NoWrap;
            UiStyle.Size(_count.gameObject, -1f, -1f).flexibleWidth = 1f;
            _count.alignment = TextAlignmentOptions.Right;
            Button all = UiStyle.CreateButton("AllPeople", head, new Color(1f, 1f, 1f, 0f), UiStyle.AccentInk, out TextMeshProUGUI allLabel);
            allLabel.text = "· all people";
            allLabel.fontSize = UiStyle.SmallSize;
            allLabel.fontStyle = FontStyles.Underline;
            allLabel.textWrappingMode = TextWrappingModes.NoWrap;
            UiStyle.Size(all.gameObject, 92f, 22f);
            UiLever.Tag(all, Lever.ViewRoster);
            all.onClick.AddListener(() => _roster?.Invoke());

            _list = UiStyle.CreateRect("Lines", transform);
            UiStyle.AddVerticalStack(_list.gameObject, 0f, 2f);
            _calm = UiStyle.CreateText("Calm", transform, UiStyle.SmallSize, UiStyle.CardMuted, FontStyles.Italic);
            _calm.text = "Nobody needs you right now.";
            _calm.gameObject.SetActive(false);
        }

        /// <summary>
        /// Why <paramref name="c"/> needs the player, worst reason first, or null when nothing does. Idle comes from
        /// <paramref name="idle"/> (the idle alert's culprits).
        /// </summary>
        public static bool TryReason(CitizenLine c, bool idle, out string reason, out NeedTone tone)
        {
            if (c.Dead) { reason = null; tone = NeedTone.Quiet; return false; }
            if (c.Downed) { reason = "Downed, needs rescue"; tone = NeedTone.Bad; return true; }
            if (!string.IsNullOrEmpty(c.MentalStateDefName)) { reason = "Not in their right mind"; tone = NeedTone.Bad; return true; }
            if (c.MoodBand.HasValue && c.MoodBand.Value >= MentalBreakIntensity.Major)
            {
                reason = RosterPanel.BreakBandText(c.MoodBand.Value) + MoodSuffix(c);
                tone = NeedTone.Bad;
                return true;
            }
            if (c.Sick) { reason = "Sick"; tone = NeedTone.Warn; return true; }
            if (c.MoodBand.HasValue && c.MoodBand.Value != MentalBreakIntensity.None)
            {
                reason = RosterPanel.BreakBandText(c.MoodBand.Value) + MoodSuffix(c);
                tone = NeedTone.Warn;
                return true;
            }
            if (c.MoodLevel.HasValue && c.MoodFidelity != CitizenFidelity.NotTracked && c.MoodLevel.Value < LowMood)
            {
                reason = "Low mood" + MoodSuffix(c);
                tone = NeedTone.Warn;
                return true;
            }
            if (idle) { reason = "Idle"; tone = NeedTone.Quiet; return true; }
            reason = null;
            tone = NeedTone.Quiet;
            return false;
        }

        private static string MoodSuffix(CitizenLine c) =>
            c.MoodLevel.HasValue && c.MoodFidelity != CitizenFidelity.NotTracked
                ? ", " + Mathf.RoundToInt(c.MoodLevel.Value * 100f).ToString(CultureInfo.InvariantCulture) + "%"
                : "";

        /// <summary>The header's count: how many need the player of how many there are.</summary>
        public static string CountText(int needing, int all) =>
            needing.ToString(CultureInfo.InvariantCulture) + " of " + all.ToString(CultureInfo.InvariantCulture);

        /// <summary>Draws the card for <paramref name="roster"/> with <paramref name="alerts"/> naming the idle; hides it
        /// with no roster.</summary>
        public void Render(SettlementRoster roster, IReadOnlyList<AlertView> alerts)
        {
            Build();
            _lines.Clear();
            HasRoster = roster != null;
            if (roster == null)
            {
                gameObject.SetActive(false);
                return;
            }

            _idle.Clear();
            if (alerts != null)
            {
                foreach (AlertView a in alerts)
                {
                    if (a.DefName != IdleAlert) continue;
                    foreach (int id in a.CulpritThingIds) _idle.Add(id);
                }
            }

            int needing = 0;
            // Worst tone first, then the roster's order; the count is of everyone who needs the player.
            for (int pass = 0; pass < 3; pass++)
            {
                foreach (CitizenLine c in roster.Citizens)
                {
                    if (!TryReason(c, _idle.Contains(c.ThingId), out string reason, out NeedTone tone) || (int)tone != pass) continue;
                    needing++;
                    if (_lines.Count < MaxRows) _lines.Add(new AttentionLine(c.ThingId, c.Name, reason, tone));
                }
            }

            int all = 0;
            foreach (CitizenLine c in roster.Citizens) if (!c.Dead) all++;
            _count.text = CountText(needing, all);

            while (_rows.Count < _lines.Count) _rows.Add(CreateRow());
            for (int i = 0; i < _rows.Count; i++)
            {
                Row row = _rows[i];
                bool on = i < _lines.Count;
                row.Root.SetActive(on);
                if (!on) continue;
                AttentionLine line = _lines[i];
                row.Id = line.ThingId;
                row.Dot.color = line.Tone == NeedTone.Bad ? UiStyle.CardBad : line.Tone == NeedTone.Warn ? UiStyle.Accent : UiStyle.CardMuted;
                row.Name.text = line.Name;
                row.Reason.text = line.Reason;
            }
            _calm.gameObject.SetActive(_lines.Count == 0);
            gameObject.SetActive(true);
        }

        /// <summary>Clicks "Go" on the line for <paramref name="thingId"/>, as a player would. False if none shows it.</summary>
        public bool ClickGo(int thingId)
        {
            foreach (Row row in _rows)
            {
                if (!row.Root.activeSelf || row.Id != thingId) continue;
                row.Go.onClick.Invoke();
                return true;
            }
            return false;
        }

        private Row CreateRow()
        {
            var row = new Row();
            RectTransform root = UiStyle.CreateRect("Line", _list);
            HorizontalLayoutGroup run = UiStyle.AddHorizontalRun(root.gameObject, 0f, UiStyle.Spacing + 2f);
            run.childAlignment = TextAnchor.MiddleLeft;
            UiStyle.Size(root.gameObject, -1f, 24f);
            row.Root = root.gameObject;

            RectTransform dot = UiStyle.CreateRect("Dot", root);
            row.Dot = dot.gameObject.AddComponent<Image>();
            row.Dot.sprite = UiSprites.Disc(16);
            row.Dot.raycastTarget = false;
            UiStyle.Size(dot.gameObject, 10f, 10f);

            row.Name = UiStyle.CreateText("Name", root, UiStyle.SmallSize, UiStyle.CardInk, FontStyles.Bold);
            row.Name.textWrappingMode = TextWrappingModes.NoWrap;
            UiStyle.Size(row.Name.gameObject, 78f, -1f);
            row.Name.overflowMode = TextOverflowModes.Ellipsis;
            row.Reason = UiStyle.CreateText("Reason", root, UiStyle.SmallSize, UiStyle.CardMuted);
            row.Reason.textWrappingMode = TextWrappingModes.NoWrap;
            row.Reason.overflowMode = TextOverflowModes.Ellipsis;
            UiStyle.Size(row.Reason.gameObject, -1f, -1f).flexibleWidth = 1f;

            row.Go = UiStyle.CreateButton("Go", root, new Color(1f, 1f, 1f, 0.12f), UiStyle.AccentInk, out TextMeshProUGUI go);
            go.text = "Go";
            go.fontSize = UiStyle.SmallSize;
            UiStyle.Size(row.Go.gameObject, 40f, 22f);
            UiLever.Tag(row.Go, Lever.FocusCitizen);
            row.Go.onClick.AddListener(() => _go?.Invoke(row.Id));
            return row;
        }

        private sealed class Row
        {
            public GameObject Root;
            public Image Dot;
            public TextMeshProUGUI Name;
            public TextMeshProUGUI Reason;
            public Button Go;
            public int Id;
        }
    }
}
