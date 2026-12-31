using System.Collections.Generic;
using System.Globalization;
using SimWorld.God.View;
using SimWorld.Map.View;
using SimWorld.MindState;
using SimWorld.Work;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace SimWorldHost.UI
{
    /// <summary>How a line of the citizen panel reads at a glance: its colour.</summary>
    public enum DetailTone
    {
        Neutral,
        /// <summary>Lifts them: a positive mood reason, a need well met.</summary>
        Good,
        /// <summary>Weighs on them or endangers them: a negative reason, a break risk, a wound.</summary>
        Bad,
        /// <summary>Not a reading: "nobody is tracking this".</summary>
        Muted,
        /// <summary>A section title.</summary>
        Heading,
    }

    /// <summary>One line of the citizen panel: a label, its value already in words, and its tone.</summary>
    public readonly struct DetailLine
    {
        public DetailLine(string label, string value, DetailTone tone, string tip = null)
        {
            Label = label;
            Value = value;
            Tone = tone;
            Tip = tip;
        }

        public string Label { get; }
        public string Value { get; }
        public DetailTone Tone { get; }

        /// <summary>What the row says on hover: the long form of a short value, or what a row stands in for. Null for none.</summary>
        public string Tip { get; }

        /// <summary>The label as the player reads it. <see cref="Label"/> is an English handle code and tests match on
        /// (or a name from the core), shown through <c>cit.label.&lt;Label without spaces&gt;</c> where the table has it.</summary>
        public string ShownLabel
        {
            get
            {
                if (string.IsNullOrEmpty(Label)) return Label;
                string key = "cit.label." + Label.Replace(" ", string.Empty);
                return Strings.Has(key) ? Strings.Get(key) : Label;
            }
        }

        public override string ToString() => string.IsNullOrEmpty(Value) ? Label : Label + " | " + Value;
    }

    /// <summary>
    /// One citizen in depth (<see cref="GodViewSnapshot.Citizen"/>): why their mood is where it is, how close
    /// they are to breaking, what they need, what is wrong with them, what they are doing and what they are
    /// good at. It answers the break-risk alert's "find out what is weighing on them", which had nowhere to
    /// send the player.
    ///
    /// <para/><b>Read at a glance.</b> Mood reasons come in the core's order, worst first, each with its
    /// offset; a burden is drawn in the refusal colour and a lift in green. The break line compares the mood
    /// with the core's own thresholds. Health puts bleeding and "needs tending" first, then each condition,
    /// and an illness that races immunity says who is winning.
    ///
    /// <para/><b>Only what the seam measured.</b> An empty thought list at a tier where nobody tracks
    /// thoughts says so instead of reading as "nothing is wrong", and coarse or sampled values carry a tilde
    /// (<see cref="RosterPanel.Measured"/>).
    ///
    /// <para/>Opened from a Citizens row, from a click on a citizen on the map, or from an alert's culprit;
    /// read again on every shell refresh while open. A view, never a setter: it has one control, Close.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CitizenPanel : MonoBehaviour
    {
        public const float Width = 380f;
        private const float LabelWidth = 190f;
        /// <summary>The label column of a line whose value is a list (a know-how group): narrower, so each entry
        /// ("Marksmanship 5, devoted") fits on its own line instead of breaking in two.</summary>
        private const float ListLabelWidth = 130f;
        private const float RowHeight = 20f;
        private const string Minus = "−";

        private readonly List<DetailLine> _lines = new List<DetailLine>();
        private readonly List<Row> _rows = new List<Row>();
        private TextMeshProUGUI _title;
        private RectTransform _list;

        /// <summary>The citizen shown, by thing id, or null when the panel is closed.</summary>
        public int? CitizenId { get; private set; }

        /// <summary>The lines as last drawn.</summary>
        public IReadOnlyList<DetailLine> ShownLines => _lines;

        public string ShownTitle => _title != null && gameObject.activeSelf ? _title.text : null;

        // ---- the view model: core values to words, nothing re-ranked ----

        /// <summary>A mood offset in points with its sign: "+5", "−3", "0". Whole points, as RimWorld shows them.</summary>
        public static string Signed(float offset)
        {
            float rounded = Mathf.Round(offset * 10f) / 10f;
            string magnitude = Mathf.Abs(rounded).ToString("0.#", CultureInfo.InvariantCulture);
            if (rounded > 0f) return "+" + magnitude;
            if (rounded < 0f) return Minus + magnitude;
            return "0";
        }

        public static DetailTone ToneOf(float offset)
        {
            if (offset > 0.05f) return DetailTone.Good;
            if (offset < -0.05f) return DetailTone.Bad;
            return DetailTone.Neutral;
        }

        /// <summary>A mood reason as listed: "ate without table", "slept outside x2".</summary>
        public static string ThoughtText(string label, int count)
        {
            return count > 1 ? Strings.Format("cit.thoughtTimes", label, count) : label;
        }

        /// <summary>
        /// Their spirits: where the mood stands against the core's break thresholds (all 0-1), as the band's
        /// short word for the row's face (UI round 2: the old clauses wrapped onto two lines). Under a threshold
        /// it names the band; above them all, how much give is left. <see cref="BreakRiskTip"/> carries what each
        /// band could lead to. Null with no mood or no thresholds.
        /// </summary>
        public static string BreakRiskText(float? mood, float? minor, float? major, float? extreme, out DetailTone tone)
        {
            tone = DetailTone.Neutral;
            if (!mood.HasValue || !minor.HasValue || !major.HasValue || !extreme.HasValue) return null;
            float m = mood.Value;
            tone = DetailTone.Bad;
            if (m < extreme.Value) return RosterPanel.BreakBandText(MentalBreakIntensity.Extreme);
            if (m < major.Value) return RosterPanel.BreakBandText(MentalBreakIntensity.Major);
            if (m < minor.Value) return RosterPanel.BreakBandText(MentalBreakIntensity.Minor);
            // Above every threshold: how much give there is before low spirits, in words, not points against a line.
            float margin = m - minor.Value;
            if (margin < 0.10f)
            {
                tone = DetailTone.Neutral;
                return Strings.Get("cit.closeToLow");
            }
            tone = DetailTone.Good;
            return Strings.Get(margin < 0.25f ? "cit.steady" : "cit.comfortable");
        }

        /// <summary>The Spirits row's hover: what the band <see cref="BreakRiskText"/> names could lead to, in the
        /// words the row used to carry on its face. Null with no mood or no thresholds.</summary>
        public static string BreakRiskTip(float? mood, float? minor, float? major, float? extreme)
        {
            if (!mood.HasValue || !minor.HasValue || !major.HasValue || !extreme.HasValue) return null;
            float m = mood.Value;
            string why;
            if (m < extreme.Value) why = "cit.risk.extreme";
            else if (m < major.Value) why = "cit.risk.major";
            else if (m < minor.Value) why = "cit.risk.minor";
            else if (m - minor.Value < 0.10f) why = "cit.risk.close";
            else if (m - minor.Value < 0.25f) why = "cit.risk.fair";
            else why = "cit.risk.well";
            return Strings.Format("cit.riskTip", Strings.Get(why));
        }

        /// <summary>
        /// Mood reasons as the panel lists them: reasons with the same words and the same pull's sign stand as one
        /// line, their counts and offsets summed ("Given the cold shoulder x2, -4"), worst first. The core keeps a
        /// social reason once per other person; listed apart they read as a bug and push other reasons off the
        /// card (UI round 2). Order among equal pulls keeps the core's.
        /// </summary>
        public static List<(string Label, int Count, float Offset)> ReasonLines(IReadOnlyList<ThoughtLine> thoughts)
        {
            var merged = new List<(string Label, int Count, float Offset)>();
            if (thoughts == null) return merged;
            foreach (ThoughtLine t in thoughts)
            {
                int count = Mathf.Max(1, t.Count);
                int at = merged.FindIndex(m => m.Label == t.Label && Mathf.Sign(m.Offset) == Mathf.Sign(t.MoodOffset));
                if (at < 0) merged.Add((t.Label, count, t.MoodOffset));
                else merged[at] = (t.Label, merged[at].Count + count, merged[at].Offset + t.MoodOffset);
            }
            // A stable sort: List.Sort is not, so order by (offset, first seen).
            var order = new List<int>(merged.Count);
            for (int i = 0; i < merged.Count; i++) order.Add(i);
            order.Sort((a, b) =>
            {
                int byOffset = merged[a].Offset.CompareTo(merged[b].Offset);
                return byOffset != 0 ? byOffset : a.CompareTo(b);
            });
            var sorted = new List<(string Label, int Count, float Offset)>(merged.Count);
            foreach (int i in order) sorted.Add(merged[i]);
            return sorted;
        }

        /// <summary>What a citizen is doing, as a row's value: the core's words without the sentence's full stop
        /// ("researching." reads "researching"). Null stays null.</summary>
        public static string DoingText(string activity)
        {
            if (string.IsNullOrEmpty(activity)) return activity;
            string text = activity.Trim();
            while (text.EndsWith(".", System.StringComparison.Ordinal) && !text.EndsWith("...", System.StringComparison.Ordinal))
            {
                text = text.Substring(0, text.Length - 1).TrimEnd();
            }
            return text;
        }

        /// <summary>
        /// One condition as listed: its label with the body part, and a value that answers "is it getting
        /// worse": an illness racing immunity says who is ahead (severity read against the lethal severity), a
        /// wound wanting care says so, a tended one says so.
        /// </summary>
        public static DetailLine HediffLineText(string label, string part, float severity, float? immunity,
            float? lethalSeverity, bool needsTendingNow, bool tended, float bleedRate, bool isBad)
        {
            string name = string.IsNullOrEmpty(part) ? label : label + " (" + part + ")";
            var parts = new List<string>(3);
            DetailTone tone = isBad ? DetailTone.Bad : DetailTone.Neutral;

            if (immunity.HasValue && lethalSeverity.HasValue && lethalSeverity.Value > 0f)
            {
                float toward = Mathf.Clamp01(severity / lethalSeverity.Value);
                bool winning = immunity.Value >= toward;
                parts.Add(Strings.Format(winning ? "cit.immunityWinning" : "cit.immunityLosing", Pct(immunity.Value), Pct(toward)));
                tone = winning ? DetailTone.Neutral : DetailTone.Bad;
            }
            else if (immunity.HasValue)
            {
                parts.Add(Strings.Format("cit.immunity", Pct(immunity.Value)));
            }
            else if (lethalSeverity.HasValue && lethalSeverity.Value > 0f)
            {
                parts.Add(Strings.Format("cit.towardFatal", Pct(Mathf.Clamp01(severity / lethalSeverity.Value))));
            }

            if (bleedRate > 0f) parts.Add(Strings.Get("cit.bleeding"));
            if (needsTendingNow) parts.Add(Strings.Get("cit.needsTending"));
            else if (tended) parts.Add(Strings.Get("cit.tended"));

            return new DetailLine(name, string.Join(", ", parts), tone);
        }

        /// <summary>A need's level, measured, and red when it is running low.</summary>
        public static DetailLine NeedText(string label, float level, CitizenFidelity fidelity)
        {
            if (fidelity == CitizenFidelity.NotTracked) return new DetailLine(label, "—", DetailTone.Muted);
            DetailTone tone = level < 0.25f ? DetailTone.Bad : level >= 0.75f ? DetailTone.Good : DetailTone.Neutral;
            return new DetailLine(label, RosterPanel.Measured(level, fidelity), tone);
        }

        /// <summary>The Mood need's defName: the Needs list skips it, since the Mood heading carries the figure.</summary>
        public const string MoodNeedDefName = "Mood";

        /// <summary>The label of the line that reads the mood against the break thresholds.</summary>
        public const string SpiritsLabel = "Spirits";

        /// <summary>The heading over the skills.</summary>
        public const string KnowHowHeading = "Know-how";

        /// <summary>A skill's level and how drawn to it they are: "7", "7, keen", "7, devoted", or "unable".</summary>
        public static string SkillText(int level, Passion passion, bool disabled)
        {
            if (disabled) return Strings.Get("cit.unable");
            string text = level.ToString(CultureInfo.InvariantCulture);
            switch (passion)
            {
                case Passion.Minor: return Strings.Format("cit.keen", text);
                case Passion.Major: return Strings.Format("cit.devoted", text);
                default: return text;
            }
        }

        /// <summary>
        /// The skills shown as this game's own know-how: four groups by the part of life they serve, each a
        /// line whose value lists its skills, rather than the source game's twelve rows (player-names3). Keyed
        /// by skill defName; a skill no group names goes under <see cref="OtherSkills"/>.
        /// </summary>
        public static readonly (string Group, string[] Skills)[] SkillGroups =
        {
            ("Arms", new[] { "Shooting", "Melee" }),
            ("Land and beasts", new[] { "Mining", "Plants", "Animals" }), // not player text: a group's handle (cit.label.*)
            ("Handiwork", new[] { "Construction", "Cooking", "Crafting", "Artistic" }),
            ("Care and wits", new[] { "Medicine", "Social", "Intellectual" }), // not player text: a group's handle (cit.label.*)
        };

        public const string OtherSkills = "Other";

        /// <summary>One skill inside its group's line: "close fighting 7, keen", or "artistry (unable)".</summary>
        public static string SkillEntry(string label, int level, Passion passion, bool disabled) =>
            disabled ? Strings.Format("cit.skillUnable", label) : Strings.Format("cit.skill", label, SkillText(level, passion, false));

        /// <summary>The know-how lines: one per group that holds a skill, in <see cref="SkillGroups"/> order, each
        /// skill on its own line of the value. Muted when every skill in the group is barred.</summary>
        public static List<DetailLine> SkillLines(IReadOnlyList<SkillLine> skills)
        {
            var lines = new List<DetailLine>();
            var placed = new HashSet<string>();
            foreach ((string group, string[] members) in SkillGroups)
            {
                var entries = new List<string>();
                bool anyAble = false;
                foreach (string member in members)
                {
                    foreach (SkillLine s in skills)
                    {
                        if (s.DefName != member) continue;
                        entries.Add(SkillEntry(s.Label, s.Level, s.Passion, s.TotallyDisabled));
                        anyAble |= !s.TotallyDisabled;
                        placed.Add(s.DefName);
                    }
                }
                if (entries.Count > 0) lines.Add(new DetailLine(group, string.Join("\n", entries), anyAble ? DetailTone.Neutral : DetailTone.Muted));
            }
            var rest = new List<string>();
            bool restAble = false;
            foreach (SkillLine s in skills)
            {
                if (placed.Contains(s.DefName)) continue;
                rest.Add(SkillEntry(s.Label, s.Level, s.Passion, s.TotallyDisabled));
                restAble |= !s.TotallyDisabled;
            }
            if (rest.Count > 0) lines.Add(new DetailLine(OtherSkills, string.Join("\n", rest), restAble ? DetailTone.Neutral : DetailTone.Muted));
            return lines;
        }

        /// <summary>
        /// The gear lines: a heading whose value names the columns, then one line per piece in the core's order (the
        /// weapon first, then what is worn in the order it was put on), its label on the left and its era and condition
        /// on the right, in the refusal colour when it is worn out. With nothing at all, one muted line says so.
        /// </summary>
        public static List<DetailLine> GearLines(IReadOnlyList<GearView> gear)
        {
            var lines = new List<DetailLine> { new DetailLine(GearText.Heading, GearText.HeadingKey, DetailTone.Heading) };
            if (gear == null || gear.Count == 0)
            {
                lines.Add(new DetailLine(GearText.Nothing, null, DetailTone.Muted));
                return lines;
            }
            foreach (GearView g in gear)
            {
                lines.Add(new DetailLine(GearText.Name(g.Label, g.Slot), GearText.State(g.EraLabel, g.HitPointsFraction),
                    GearText.IsWorn(g.HitPointsFraction) ? DetailTone.Bad : DetailTone.Neutral));
            }
            return lines;
        }

        /// <summary>Blood lost per day (a fraction of all their blood) in words.</summary>
        public static string BleedText(float perDay) => Strings.Format("cit.bleedPerDay", Pct(perDay));

        private static string Pct(float fraction)
        {
            return Mathf.RoundToInt(fraction * 100f).ToString(CultureInfo.InvariantCulture) + "%";
        }

        /// <summary>Every line of the panel for <paramref name="c"/>, top to bottom.</summary>
        public static List<DetailLine> Describe(CitizenView c)
        {
            var lines = new List<DetailLine>();

            // Who and what they are doing.
            if (c.Dead) lines.Add(new DetailLine("Dead", null, DetailTone.Bad));
            else if (c.Downed) lines.Add(new DetailLine("Down", Strings.Get("cit.cannotWalk"), DetailTone.Bad));
            string age = AgeTerms.Panel(c.AgeBiologicalYears, c.AgeChronologicalYears);
            if (age != null) lines.Add(new DetailLine(AgeTerms.Label, age, DetailTone.Neutral));
            if (!string.IsNullOrEmpty(c.MentalStateLabel)) lines.Add(new DetailLine("State of mind", c.MentalStateLabel, DetailTone.Bad)); // not player text: a row's handle (cit.label.*)
            // Doing says it; the job's own name, a second row that only ever repeated it ("researching." over
            // "research"), moves to Doing's hover.
            string doing = DoingText(!string.IsNullOrEmpty(c.ActivityLabel) ? c.ActivityLabel : c.CurrentJobLabel);
            if (!string.IsNullOrEmpty(doing))
            {
                string jobTip = !string.IsNullOrEmpty(c.CurrentJobLabel) && DoingText(c.CurrentJobLabel) != doing
                    ? Strings.Format("cit.jobTip", c.CurrentJobLabel)
                    : null;
                lines.Add(new DetailLine("Doing", doing, DetailTone.Neutral, jobTip));
            }
            if (!string.IsNullOrEmpty(c.RoleLabel)) lines.Add(new DetailLine("Role", c.RoleLabel, DetailTone.Neutral));
            if (!string.IsNullOrEmpty(c.OfficeLabel)) lines.Add(new DetailLine("Office", c.OfficeLabel, DetailTone.Neutral));

            // Mood, its figure on the heading (it was a heading, a row and a need, three times), the break line,
            // then why.
            lines.Add(new DetailLine("Mood", RosterPanel.MoodText(c.MoodLevel, null, c.MoodFidelity), DetailTone.Heading,
                Strings.Get("cit.moodTip")));
            string risk = BreakRiskText(c.MoodLevel, c.BreakThresholdMinor, c.BreakThresholdMajor, c.BreakThresholdExtreme, out DetailTone riskTone);
            if (risk != null)
            {
                lines.Add(new DetailLine(SpiritsLabel, risk, riskTone,
                    BreakRiskTip(c.MoodLevel, c.BreakThresholdMinor, c.BreakThresholdMajor, c.BreakThresholdExtreme)));
            }
            if (c.ThoughtsFidelity == CitizenFidelity.NotTracked)
            {
                lines.Add(new DetailLine(Strings.Get("cit.thoughtsNotTracked"), null, DetailTone.Muted));
            }
            else if (c.Thoughts.Count == 0)
            {
                lines.Add(new DetailLine(Strings.Get("cit.nothingOnMind"), null, DetailTone.Muted));
            }
            else
            {
                foreach ((string label, int count, float offset) in ReasonLines(c.Thoughts))
                {
                    lines.Add(new DetailLine(ThoughtText(label, count), Signed(offset), ToneOf(offset)));
                }
                lines.Add(new DetailLine("Total", Signed(c.ThoughtsMoodOffset), ToneOf(c.ThoughtsMoodOffset)));
            }

            // Needs.
            lines.Add(new DetailLine("Needs", null, DetailTone.Heading));
            if (c.NeedsFidelity == CitizenFidelity.NotTracked || c.Needs.Count == 0)
            {
                lines.Add(new DetailLine(Strings.Get("cit.needsNotTracked"), null, DetailTone.Muted));
            }
            else
            {
                // Mood is a need to the core, and already the Mood heading's figure above.
                foreach (NeedLine n in c.Needs)
                {
                    if (n.DefName == MoodNeedDefName) continue;
                    lines.Add(NeedText(n.Label, n.Level, n.Fidelity));
                }
            }

            // Health: the urgent first.
            lines.Add(new DetailLine("Health",
                c.HealthFraction.HasValue && c.HealthFidelity != CitizenFidelity.NotTracked
                    ? RosterPanel.Measured(c.HealthFraction.Value, c.HealthFidelity)
                    : "—",
                DetailTone.Heading));
            if (c.BleedRateTotal > 0f) lines.Add(new DetailLine("Bleeding", BleedText(c.BleedRateTotal), DetailTone.Bad));
            if (c.NeedsTending) lines.Add(new DetailLine("Needs tending", Strings.Get("cit.doctorNeeded"), DetailTone.Bad) // not player text: a row's handle (cit.label.*)
);
            if (c.HediffFidelity == CitizenFidelity.NotTracked)
            {
                lines.Add(new DetailLine(Strings.Get("cit.healthNotTracked"), null, DetailTone.Muted));
            }
            else
            {
                foreach (HediffLine h in c.Hediffs)
                {
                    lines.Add(HediffLineText(h.Label, h.PartLabel, h.Severity, h.Immunity, h.LethalSeverity,
                        h.NeedsTendingNow, h.IsTended, h.BleedRate, h.IsBad));
                }
            }

            // What they carry and wear, and how worn it is.
            lines.AddRange(GearLines(c.Gear));

            // Traits and skills: what they are like, what they are good at.
            if (c.Traits.Count > 0)
            {
                lines.Add(new DetailLine("Traits", null, DetailTone.Heading));
                var names = new List<string>(c.Traits.Count);
                foreach (TraitLine t in c.Traits) names.Add(t.Label);
                lines.Add(new DetailLine(string.Join(", ", names), null, DetailTone.Neutral));
            }
            // Who they are bound to, before what they are good at: a parish register names the family first.
            lines.AddRange(KinTerms.Lines(c.Relationships));
            lines.Add(new DetailLine(KnowHowHeading, null, DetailTone.Heading));
            if (c.SkillsFidelity == CitizenFidelity.NotTracked || c.Skills.Count == 0)
            {
                lines.Add(new DetailLine(Strings.Get("cit.skillsNotTracked"), null, DetailTone.Muted));
            }
            else
            {
                lines.AddRange(SkillLines(c.Skills));
            }

            // Last, what happened to them: the town's chronicle where it names them.
            lines.AddRange(StoryTerms.Lines(c.History, LettersPanel.WhenText));
            return lines;
        }

        public static Color InkFor(DetailTone tone)
        {
            switch (tone)
            {
                case DetailTone.Good: return UiStyle.GoodInk;
                case DetailTone.Bad: return UiStyle.RefusalInk;
                case DetailTone.Muted: return UiStyle.MutedInk;
                case DetailTone.Heading: return UiStyle.HeaderInk;
                default: return UiStyle.Ink;
            }
        }

        // ---- the panel ----

        public void Build()
        {
            if (_list != null) return;

            RectTransform inner = UiStyle.DecoratePanel(gameObject, UiStyle.PanelFill, fitContent: false);
            UiStyle.AddVerticalStack(inner.gameObject, 0f, 0f);

            RectTransform header = UiStyle.CreateRect("Header", inner);
            UiStyle.AddFill(header.gameObject, UiStyle.Trim);
            UiStyle.AddHorizontalRun(header.gameObject, UiStyle.Padding, UiStyle.Spacing);
            UiStyle.Size(header.gameObject, -1f, 30f);
            _title = UiStyle.CreateText("Title", header, UiStyle.TitleSize, UiStyle.HeaderInk, FontStyles.Bold);
            _title.textWrappingMode = TextWrappingModes.NoWrap;
            UiStyle.Size(_title.gameObject, -1f, 30f).flexibleWidth = 1f;
            // Show on map: the sheet answers "who is this", and the next question is "where are they". From People the
            // player had no way to find a person on the map (review of 2026-12-22); RimWorld's names jump to them.
            Button show = UiStyle.CreateButton("ShowOnMap", header, UiStyle.Plank, UiStyle.Plaster, out TextMeshProUGUI showLabel);
            showLabel.text = ShowOnMapLabel;
            showLabel.fontSize = UiStyle.SmallSize;
            // The locate mark, as on a letter, with the words on hover; the words where there is no art.
            Sprite locate = UiArt.Icon(UiArt.Actions, "JumpTo");
            UiGlyph.Set(show, showLabel, locate, UiStyle.Plaster, 5f);
            UiTip.Set(show, ShowOnMapLabel);
            UiStyle.Size(show.gameObject, locate != null ? 26f : 108f, 24f);
            UiLever.Tag(show, Lever.FocusCitizen);
            show.onClick.AddListener(() => { if (CitizenId.HasValue) ShowOnMap?.Invoke(CitizenId.Value); });
            Button close = UiStyle.CreateButton("Close", header, UiStyle.Plank, UiStyle.Plaster, out TextMeshProUGUI x);
            x.text = "x";
            UiGlyph.Set(close, x, UiArt.Icon(UiArt.Actions, "Close"), UiStyle.Plaster, 6f);
            UiTip.Set(close, Strings.Get("cit.close"));
            UiStyle.Size(close.gameObject, 26f, 24f);
            UiLever.Tag(close, Lever.CloseCitizen);
            close.onClick.AddListener(Close);

            _list = UiScroll.Create(inner, horizontal: false, padding: UiStyle.Padding, spacing: 1f);
            gameObject.SetActive(false);
        }

        /// <summary>The header button that takes the view to the person.</summary>
        public static string ShowOnMapLabel => Strings.Get("cit.showOnMap");

        /// <summary>What Show on map does with the open citizen's thing id; the shell binds it.</summary>
        public System.Action<int> ShowOnMap;

        /// <summary>Opens the panel on the citizen with thing id <paramref name="thingId"/> and reads them now.</summary>
        public void Show(int thingId)
        {
            Build();
            CitizenId = thingId;
            gameObject.SetActive(true);
            Render();
        }

        public void Close()
        {
            CitizenId = null;
            if (gameObject != null) gameObject.SetActive(false);
        }

        /// <summary>Reads the open citizen again (<see cref="GodViewSnapshot.Citizen"/>); nothing when closed.</summary>
        public void Render()
        {
            Build();
            if (!CitizenId.HasValue) return;
            Render(GodViewSnapshot.Citizen(CitizenId.Value));
        }

        public void Render(CitizenView citizen)
        {
            Build();
            _lines.Clear();
            if (citizen == null)
            {
                _title.text = Strings.Get("cit.citizen");
                _lines.Add(new DetailLine(Strings.Get("cit.gone"), null, DetailTone.Muted));
            }
            else
            {
                _title.text = string.IsNullOrEmpty(citizen.FullName) ? citizen.Name : citizen.FullName;
                _lines.AddRange(Describe(citizen));
            }

            while (_rows.Count < _lines.Count) _rows.Add(CreateRow());
            for (int i = 0; i < _rows.Count; i++)
            {
                Row row = _rows[i];
                bool on = i < _lines.Count;
                row.Root.SetActive(on);
                if (!on) continue;

                DetailLine line = _lines[i];
                bool heading = line.Tone == DetailTone.Heading;
                row.Fill.enabled = heading;
                row.Label.text = line.ShownLabel;
                row.Label.fontStyle = heading ? FontStyles.Bold : FontStyles.Normal;
                row.Value.text = line.Value ?? "";
                row.Value.gameObject.SetActive(!string.IsNullOrEmpty(line.Value));
                if (line.Tip != null || UiTip.Of(row.Label) != null) UiTip.Set(row.Label, line.Tip);
                // A whole-row sentence ("Thoughts not tracked") takes the full width.
                float labelWidth = string.IsNullOrEmpty(line.Value) ? Width
                    : line.Value.IndexOf('\n') >= 0 ? ListLabelWidth : LabelWidth;
                row.LabelSize.preferredWidth = labelWidth;
                row.LabelSize.minWidth = Mathf.Min(labelWidth, LabelWidth);
                row.LabelSize.flexibleWidth = string.IsNullOrEmpty(line.Value) ? 1f : 0f;
                Color ink = InkFor(line.Tone);
                // The label of a mood reason stays ink; its offset carries the sign's colour. A line that is
                // bad or good as a whole (bleeding, a losing illness) colours both.
                row.Label.color = heading || line.Tone == DetailTone.Muted || line.Tone == DetailTone.Bad ? ink : UiStyle.Ink;
                row.Value.color = ink;
            }
        }

        private Row CreateRow()
        {
            RectTransform root = UiStyle.CreateRect("Line", _list);
            var row = new Row { Root = root.gameObject };
            row.Fill = UiStyle.AddFill(root.gameObject, UiStyle.Plank);
            row.Fill.raycastTarget = false;
            HorizontalLayoutGroup run = UiStyle.AddHorizontalRun(root.gameObject, 4f, UiStyle.Spacing);
            run.childAlignment = TextAnchor.UpperLeft;
            row.Label = UiStyle.CreateText("Label", root, UiStyle.SmallSize, UiStyle.Ink);
            row.Label.alignment = TextAlignmentOptions.TopLeft;
            row.LabelSize = UiStyle.Size(row.Label.gameObject, LabelWidth, -1f);
            row.LabelSize.minHeight = RowHeight;
            row.Value = UiStyle.CreateText("Value", root, UiStyle.SmallSize, UiStyle.Ink, FontStyles.Bold);
            row.Value.alignment = TextAlignmentOptions.TopRight;
            UiStyle.Size(row.Value.gameObject, -1f, -1f).flexibleWidth = 1f;
            return row;
        }

        private sealed class Row
        {
            public GameObject Root;
            public Image Fill;
            public TextMeshProUGUI Label;
            public LayoutElement LabelSize;
            public TextMeshProUGUI Value;
        }
    }
}
