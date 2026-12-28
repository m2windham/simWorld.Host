using System.Collections.Generic;
using System.Globalization;
using SimWorld.God.View;
using SimWorld.Map.View;
using SimWorld.MindState;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace SimWorldHost.UI
{
    /// <summary>One citizen as the roster prints them: the five columns, already in words.</summary>
    public readonly struct RosterRow
    {
        public RosterRow(string name, string job, string mood, string health, bool alarm, string weapon)
        {
            Name = name;
            Job = job;
            Mood = mood;
            Health = health;
            Alarm = alarm;
            Weapon = weapon;
        }

        public string Name { get; }
        public string Job { get; }
        public string Mood { get; }
        public string Health { get; }

        /// <summary>The weapon in their hand (<see cref="CitizenLine.Weapon"/>), or a dash for empty hands.</summary>
        public string Weapon { get; }

        /// <summary>Someone the player should look at now: down, dead, in a mental state, at major break risk, or
        /// going hungry.</summary>
        public bool Alarm { get; }

        public override string ToString() => Name + " | " + Job + " | " + Mood + " | " + Health + " | " + Weapon;
    }

    /// <summary>What the roster is ordered by: a column, lowest first unless turned.</summary>
    public enum RosterSort { Mood, Health, Name, Doing }

    /// <summary>
    /// The Citizens screen of the <see cref="RegisterWindow"/>: one row per citizen of the focused settlement
    /// (<see cref="GodViewSnapshot.CitizensOf"/>), with what they are doing, their mood and their health, in
    /// the seam's order. The question it answers is "who needs me?": a row for someone down, dead, in a
    /// mental state, at major break risk or going hungry is drawn in the refusal colour.
    ///
    /// <para/><b>Only what the seam measured.</b> A value the core did not track at this citizen's tier
    /// (<see cref="CitizenFidelity.NotTracked"/>) prints as a dash, and a coarse or sampled one carries a
    /// tilde, so an estimate is never shown as a reading. Citizens folded into a cohort are not listed one by
    /// one; the footer says how many there are.
    ///
    /// <para/><b>Order and bars</b> (round 2). Lowest mood first, so who needs the player is at the top; a click on a
    /// column's head orders by it, a second click turns it. Mood and health each carry a slim bar beside the number
    /// (none where the value is not tracked). Untracked values and the dead go last in any order.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RosterPanel : MonoBehaviour
    {
        private const float NameWidth = 190f;
        private const float MoodWidth = 240f;
        private const float HealthWidth = 170f;
        private const float WeaponWidth = 150f;
        private const float BarWidth = 48f;

        /// <summary>The least each column gives up to when the screen is narrow (the citizen panel open beside it at
        /// 1280): the fixed columns shrink toward these before "Doing" goes below <see cref="MinJobWidth"/>.</summary>
        public const float MinNameWidth = 110f;
        public const float MinMoodWidth = 80f;
        public const float MinHealthWidth = 60f;
        public const float MinWeaponWidth = 60f;
        public const float MinJobWidth = 140f;
        private const float RowHeight = 22f;
        private const string Dash = "—";

        private readonly List<Line> _lines = new List<Line>();
        private readonly List<string> _shown = new List<string>();
        private RectTransform _list;
        private TextMeshProUGUI _footer;
        private System.Action<int> _open;
        private RosterSort _sort = RosterSort.Mood;
        private bool _descending;
        private readonly List<int> _order = new List<int>();
        private readonly TextMeshProUGUI[] _heads = new TextMeshProUGUI[4];
        private SettlementRoster _lastRoster;
        // English handles, in RosterSort order; shown through roster.head.<handle>.
        public static readonly string[] HeadNames = { "Mood", "Health", "Name", "Doing" };

        /// <summary>The weapon column's head.</summary>
        public static string WeaponHead => Strings.Get("roster.weapon");

        /// <summary>The order in force, and whether it is turned.</summary>
        public RosterSort Sort => _sort;
        public bool Descending => _descending;

        /// <summary>A column head's click: orders by <paramref name="sort"/>, or turns the order when it is already
        /// by that.</summary>
        public void SortBy(RosterSort sort)
        {
            _descending = sort == _sort && !_descending;
            _sort = sort;
            ShowHeads();
            if (_lastRoster != null) Render(_lastRoster);
        }

        /// <summary>A column head's text: its name, and an arrow on the one in force (up: lowest first).</summary>
        public static string HeadText(RosterSort column, RosterSort sort, bool descending) =>
            column != sort ? HeadName(column) : Strings.Format(descending ? "roster.headDown" : "roster.headUp", HeadName(column));

        private static string HeadName(RosterSort column) => Strings.Get("roster.head." + HeadNames[(int)column]);

        /// <summary>The citizens' indexes in <paramref name="citizens"/> ordered by <paramref name="sort"/>: lowest first
        /// (turned when <paramref name="descending"/>), the untracked and the dead after the rest, ties in the seam's
        /// order.</summary>
        public static void Order(IReadOnlyList<CitizenLine> citizens, RosterSort sort, bool descending, List<int> into)
        {
            into.Clear();
            for (int i = 0; i < citizens.Count; i++) into.Add(i);
            into.Sort((a, b) =>
            {
                CitizenLine x = citizens[a], y = citizens[b];
                int last = Last(x, sort).CompareTo(Last(y, sort));
                if (last != 0) return last;
                int c = sort switch
                {
                    RosterSort.Mood => (x.MoodLevel ?? 0f).CompareTo(y.MoodLevel ?? 0f),
                    RosterSort.Health => x.HealthFraction.CompareTo(y.HealthFraction),
                    RosterSort.Name => string.CompareOrdinal(x.Name, y.Name),
                    _ => string.CompareOrdinal(JobText(x.ActivityLabel, x.CurrentJobDefName), JobText(y.ActivityLabel, y.CurrentJobDefName)),
                };
                if (descending) c = -c;
                return c != 0 ? c : a.CompareTo(b);
            });
        }

        // 1 for a citizen who goes after the rest whatever the order: the dead, and an untracked value.
        private static int Last(CitizenLine c, RosterSort sort)
        {
            if (c.Dead) return 2;
            if (sort == RosterSort.Mood && (!c.MoodLevel.HasValue || c.MoodFidelity == CitizenFidelity.NotTracked)) return 1;
            if (sort == RosterSort.Health && c.HealthFidelity == CitizenFidelity.NotTracked) return 1;
            return 0;
        }

        /// <summary>What a click on a row does: the shell opens that citizen's <see cref="CitizenPanel"/>.</summary>
        public void Bind(System.Action<int> open) => _open = open;

        /// <summary>Clicks the row of the citizen with thing id <paramref name="thingId"/>, as a player would.
        /// False when no row on screen is theirs.</summary>
        public bool ClickRow(int thingId)
        {
            foreach (Line line in _lines)
            {
                if (!line.Root.activeSelf || line.ThingId != thingId) continue;
                _open?.Invoke(thingId);
                return true;
            }
            return false;
        }

        /// <summary>Rows as drawn, "name | job | mood | health".</summary>
        public IReadOnlyList<string> ShownRows => _shown;

        public string ShownFooter => _footer != null && _footer.gameObject.activeSelf ? _footer.text : null;

        // ---- the view model: core values to words, nothing re-ranked or added up ----

        public static RosterRow Describe(CitizenLine c)
        {
            bool alarm = c.Dead || c.Downed || c.MentalStateDefName != null
                         || (c.MoodBand.HasValue && c.MoodBand.Value >= MentalBreakIntensity.Major)
                         || NeedTerms.Urgent(c.CriticalNeedDefNames, c.Dead);
            return new RosterRow(
                c.Name,
                JobText(c.ActivityLabel, c.CurrentJobDefName),
                MoodText(c.MoodLevel, c.MoodBand, c.MoodFidelity),
                NeedTerms.ShortHealth(HealthText(c.HealthFraction, c.HealthFidelity, c.Downed, c.Dead, c.Sick), c.CriticalNeedDefNames, c.Dead),
                alarm,
                WeaponText(c.Weapon));
        }

        /// <summary>The mood cell's hover: "Worst thought: Stung by harsh words (-8)" from the core's
        /// heaviest negative thought (<see cref="CitizenLine.WorstThoughtLabel"/>), or null when nothing weighs on them.
        /// Finding who is unhappy and why took a click per person (review of 2026-12-22); the sheet still lists every
        /// thought, and its top line is this one.</summary>
        public static string WorstThoughtTip(string label, float offset)
        {
            if (string.IsNullOrEmpty(label)) return null;
            int points = Mathf.RoundToInt(offset);
            string thought = char.ToUpperInvariant(label[0]) + label.Substring(1);
            return points < 0
                ? Strings.Format("roster.worstThoughtCost", thought, points.ToString(System.Globalization.CultureInfo.InvariantCulture))
                : Strings.Format("roster.worstThought", thought);
        }

        /// <summary>The core's label for the weapon in hand ("bronze spear"); a dash for empty hands.</summary>
        public static string WeaponText(SimWorld.Map.View.GearView weapon)
        {
            if (weapon == null) return Dash;
            return string.IsNullOrEmpty(weapon.Label) ? weapon.DefName : weapon.Label;
        }

        /// <summary>The core's own words for the activity, without the sentence's full stop; its job's label when it
        /// wrote none (content's label, never the raw defName); a dash for neither.</summary>
        public static string JobText(string activityLabel, string currentJobDefName)
        {
            if (!string.IsNullOrEmpty(activityLabel)) return CitizenPanel.DoingText(activityLabel);
            if (!string.IsNullOrEmpty(currentJobDefName)) return DefLabels.LabelOf(currentJobDefName);
            return Dash;
        }

        /// <summary>The Doing cell's hover: the whole activity when it is long enough that a narrow column may cut
        /// it ("hauling to a construction site"); null for a short one, which the cell always shows whole.</summary>
        public static string JobTip(string job) =>
            job != null && job.Length > JobTipChars ? char.ToUpperInvariant(job[0]) + job.Substring(1) + "." : null;

        /// <summary>Longer than this, an activity may not fit the Doing column at its narrowest.</summary>
        public const int JobTipChars = 18;

        /// <summary>How close to breaking a mood band is, in the game's own words; shared by the roster and the
        /// citizen panel so the two never disagree.</summary>
        public static string BreakBandText(MentalBreakIntensity band)
        {
            switch (band)
            {
                case MentalBreakIntensity.Minor: return Strings.Get("roster.band.Minor");
                case MentalBreakIntensity.Major: return Strings.Get("roster.band.Major");
                case MentalBreakIntensity.Extreme: return Strings.Get("roster.band.Extreme");
                default: return Strings.Get("roster.band.None");
            }
        }

        public static string MoodText(float? level, MentalBreakIntensity? band, CitizenFidelity fidelity)
        {
            if (!level.HasValue || fidelity == CitizenFidelity.NotTracked) return Dash;
            string text = Measured(level.Value, fidelity);
            if (band.HasValue && band.Value != MentalBreakIntensity.None)
            {
                text = Strings.Format("roster.moodBand", text, BreakBandText(band.Value));
            }
            return text;
        }

        public static string HealthText(float fraction, CitizenFidelity fidelity, bool downed, bool dead, bool sick)
        {
            if (dead) return Strings.Get("roster.dead");
            string text = fidelity == CitizenFidelity.NotTracked ? Dash : Measured(fraction, fidelity);
            if (downed) text = Strings.Format("roster.down", text);
            if (sick) text = Strings.Format("roster.sick", text);
            return text;
        }

        /// <summary>A 0-1 value as a whole percentage, with a tilde when it is not a live reading.</summary>
        public static string Measured(float fraction, CitizenFidelity fidelity)
        {
            string percent = Mathf.RoundToInt(Mathf.Clamp01(fraction) * 100f).ToString(CultureInfo.InvariantCulture) + "%";
            return fidelity == CitizenFidelity.Tracked ? percent : "~" + percent;
        }

        public static string FooterText(int unlisted)
        {
            if (unlisted <= 0) return null;
            return Strings.Format("roster.footer", unlisted.ToString(CultureInfo.InvariantCulture));
        }

        // ---- the screen ----

        public void Build()
        {
            if (_list != null) return;

            UiStyle.AddVerticalStack(gameObject, 0f, 0f);

            RectTransform head = UiStyle.CreateRect("Columns", transform);
            UiStyle.AddFill(head.gameObject, UiStyle.Daub);
            Columns(head, UiStyle.MutedInk, FontStyles.Bold, out TextMeshProUGUI n, out TextMeshProUGUI w, out TextMeshProUGUI j, out TextMeshProUGUI m,
                out TextMeshProUGUI h, out Image headMood, out Image headHealth);
            // Not an order: the weapon column only says who is armed with what.
            w.text = WeaponHead;
            // The heads keep the bars' room, unseen, so each name stands over its numbers.
            foreach (Image bar in new[] { headMood, headHealth })
                foreach (Image part in bar.transform.parent.GetComponentsInChildren<Image>(true)) part.enabled = false;
            _heads[(int)RosterSort.Name] = n;
            _heads[(int)RosterSort.Doing] = j;
            _heads[(int)RosterSort.Mood] = m;
            _heads[(int)RosterSort.Health] = h;
            for (int i = 0; i < _heads.Length; i++)
            {
                TextMeshProUGUI t = _heads[i];
                t.color = UiStyle.TimberDark;
                t.raycastTarget = true;
                Button sortButton = t.gameObject.AddComponent<Button>();
                UiStyle.HoverTint(sortButton, t, 0.75f, 0.6f);
                UiStyle.Voice(sortButton);
                UiLever.Tag(sortButton, Lever.SortRoster);
                var column = (RosterSort)i;
                sortButton.onClick.AddListener(() => SortBy(column));
                UiTip.Set(t, Strings.Get("roster.sortTip." + HeadNames[i]));
            }
            ShowHeads();

            _list = UiScroll.Create(transform, horizontal: false, padding: 0f, spacing: 0f);

            _footer = UiStyle.CreateText("Footer", transform, UiStyle.SmallSize, UiStyle.MutedInk, FontStyles.Italic);
            UiStyle.Size(_footer.gameObject, -1f, RowHeight + UiStyle.Padding);
            _footer.alignment = TextAlignmentOptions.Center;
            _footer.gameObject.SetActive(false);
        }

        private void ShowHeads()
        {
            for (int i = 0; i < _heads.Length; i++)
                if (_heads[i] != null) _heads[i].text = HeadText((RosterSort)i, _sort, _descending);
        }

        private static void Columns(Transform row, Color ink, FontStyles style, out TextMeshProUGUI name, out TextMeshProUGUI weapon,
            out TextMeshProUGUI job, out TextMeshProUGUI mood, out TextMeshProUGUI health, out Image moodBar, out Image healthBar)
        {
            UiStyle.AddHorizontalRun(row.gameObject, UiStyle.Padding, UiStyle.Padding);
            UiStyle.Size(row.gameObject, -1f, RowHeight);
            name = Cell(row, "Name", NameWidth, MinNameWidth, ink, FontStyles.Bold);
            weapon = Cell(row, "Weapon", WeaponWidth, MinWeaponWidth, ink, style);
            job = Cell(row, "Job", -1f, MinJobWidth, ink, style);
            mood = BarCell(row, "Mood", MoodWidth, MinMoodWidth, ink, style, out moodBar);
            health = BarCell(row, "Health", HealthWidth, MinHealthWidth, ink, style, out healthBar);
        }

        // A column holding a slim bar and the value's words beside it.
        private static TextMeshProUGUI BarCell(Transform row, string name, float width, float min, Color ink, FontStyles style, out Image bar)
        {
            RectTransform cell = UiStyle.CreateRect(name + "Cell", row);
            HorizontalLayoutGroup run = UiStyle.AddHorizontalRun(cell.gameObject, 0f, UiStyle.Spacing * 1.5f);
            run.childAlignment = TextAnchor.MiddleLeft;
            run.childForceExpandWidth = false;
            LayoutElement size = UiStyle.Size(cell.gameObject, width, RowHeight);
            size.minWidth = min;
            RectTransform track = UiStyle.CreateRect("Bar", cell);
            LayoutElement trackSize = UiStyle.Size(track.gameObject, BarWidth, 6f);
            trackSize.minWidth = 0f;
            trackSize.flexibleWidth = 0f;
            Image back = UiStyle.AddFill(track.gameObject, new Color(UiStyle.MutedInk.r, UiStyle.MutedInk.g, UiStyle.MutedInk.b, 0.25f));
            back.raycastTarget = false;
            RectTransform fillRect = UiStyle.CreateRect("Fill", track);
            UiStyle.Stretch(fillRect, 0f);
            bar = UiStyle.AddFill(fillRect.gameObject, UiStyle.GoodInk);
            bar.sprite = UiSprites.Fill(0, UiBorder.Solid);
            bar.type = Image.Type.Filled;
            bar.fillMethod = Image.FillMethod.Horizontal;
            bar.raycastTarget = false;
            TextMeshProUGUI text = Cell(cell, name, -1f, 0f, ink, style);
            return text;
        }

        /// <summary>A bar's colour for a 0-1 value: the refusal ink in the danger band, the good ink otherwise.</summary>
        public static Color BarColour(float value, bool danger) => danger ? UiStyle.RefusalInk : value < 0.5f ? UiStyle.MutedInk : UiStyle.GoodInk;

        private static void ShowBar(Image bar, float? value, bool danger)
        {
            bool on = value.HasValue;
            Transform track = bar.transform.parent;
            if (track.gameObject.activeSelf != on) track.gameObject.SetActive(on);
            if (!on) return;
            bar.fillAmount = Mathf.Clamp01(value.Value);
            bar.color = BarColour(value.Value, danger);
        }

        /// <summary>A column of <paramref name="width"/> (-1: the rest of the row) that may shrink to
        /// <paramref name="min"/> when the row is short of room.</summary>
        private static TextMeshProUGUI Cell(Transform row, string name, float width, float min, Color ink, FontStyles style)
        {
            TextMeshProUGUI text = UiStyle.CreateText(name, row, UiStyle.SmallSize, ink, style);
            // One line, cut with "..." when the column is short: a cell that wrapped was cut mid-word by the row's
            // height ("hauling to a constructi"). The whole text is on the cell's hover where it can run long.
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Ellipsis;
            LayoutElement size = UiStyle.Size(text.gameObject, width, RowHeight);
            size.minWidth = min;
            if (width < 0f)
            {
                size.preferredWidth = min;
                size.flexibleWidth = 1f;
            }
            return text;
        }

        public void Render(SettlementRoster roster)
        {
            Build();
            _shown.Clear();
            _lastRoster = roster;

            int count = roster != null ? roster.Citizens.Count : 0;
            if (roster != null) Order(roster.Citizens, _sort, _descending, _order);
            while (_lines.Count < count) _lines.Add(CreateLine(_lines.Count));

            for (int i = 0; i < _lines.Count; i++)
            {
                Line line = _lines[i];
                if (i >= count)
                {
                    line.Root.SetActive(false);
                    continue;
                }
                line.Root.SetActive(true);
                CitizenLine c = roster.Citizens[_order[i]];
                line.ThingId = c.ThingId;
                RosterRow row = Describe(c);
                line.Name.text = row.Name;
                // How old they are, and whether a child, on the name's hover.
                string ageTip = c.Dead ? null : AgeTerms.RosterTip(c.AgeBiologicalYears, c.LifeStageLabel);
                if (ageTip != null || UiTip.Of(line.Name) != null) UiTip.Set(line.Name, ageTip);
                line.Weapon.text = row.Weapon;
                line.Job.text = row.Job;
                // The whole activity on the hover, for a row whose column cuts it short.
                string jobTip = JobTip(row.Job);
                if (jobTip != null || UiTip.Of(line.Job) != null) UiTip.Set(line.Job, jobTip);
                line.Mood.text = row.Mood;
                // What weighs on them most, on the mood cell's hover: "who is unhappy, and why" without a click per person.
                string moodTip = c.Dead ? null : WorstThoughtTip(c.WorstThoughtLabel, c.WorstThoughtOffset);
                if (moodTip != null || UiTip.Of(line.Mood) != null) UiTip.Set(line.Mood, moodTip);
                line.Health.text = row.Health;
                // Which need hurts and what it asks for, on the health cell's hover.
                string needTip = NeedTerms.Tip(c.CriticalNeedDefNames, c.Dead);
                if (needTip != null || UiTip.Of(line.Health) != null) UiTip.Set(line.Health, needTip);
                Color ink = row.Alarm ? UiStyle.RefusalInk : UiStyle.Ink;
                line.Name.color = line.Job.color = line.Mood.color = line.Health.color = ink;
                bool moodTracked = c.MoodLevel.HasValue && c.MoodFidelity != CitizenFidelity.NotTracked;
                ShowBar(line.MoodBar, moodTracked && !c.Dead ? c.MoodLevel : null,
                    c.MoodBand.HasValue && c.MoodBand.Value >= MentalBreakIntensity.Minor);
                ShowBar(line.HealthBar, c.HealthFidelity != CitizenFidelity.NotTracked && !c.Dead ? c.HealthFraction : (float?)null,
                    c.Downed || c.Sick || c.HealthFraction < 0.5f);
                _shown.Add(row.ToString());
            }

            string footer = roster == null ? Strings.Get("roles.noSettlement") : FooterText(roster.UnlistedCohortPopulation);
            _footer.gameObject.SetActive(footer != null);
            if (footer != null) _footer.text = footer;
        }

        private Line CreateLine(int index)
        {
            RectTransform root = UiStyle.CreateRect("Citizen", _list);
            // Alternate rows on a faint band so a wide row is easy to follow across.
            // The band (clear on even rows) is also what the row's button hears the click on.
            Image band = UiStyle.AddFill(root.gameObject, new Color(UiStyle.Daub.r, UiStyle.Daub.g, UiStyle.Daub.b, index % 2 == 1 ? 0.35f : 0f));
            var line = new Line { Root = root.gameObject };
            Button button = root.gameObject.AddComponent<Button>();
            UiStyle.Voice(button);
            UiStyle.HoverTint(button, band, 0.88f, 0.78f);
            UiLever.Tag(button, Lever.ViewCitizen);
            button.onClick.AddListener(() => ClickRow(line.ThingId));
            Columns(root, UiStyle.Ink, FontStyles.Normal, out line.Name, out line.Weapon, out line.Job, out line.Mood, out line.Health,
                out line.MoodBar, out line.HealthBar);
            return line;
        }

        private sealed class Line
        {
            public GameObject Root;
            public TextMeshProUGUI Name;
            public TextMeshProUGUI Weapon;
            public TextMeshProUGUI Job;
            public TextMeshProUGUI Mood;
            public TextMeshProUGUI Health;
            public Image MoodBar;
            public Image HealthBar;
            public int ThingId;
        }
    }
}
