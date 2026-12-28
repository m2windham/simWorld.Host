using System.Collections.Generic;
using System.Globalization;
using System.Text;
using SimWorld.God.View;
using SimWorld.Map.View;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace SimWorldHost.UI
{
    /// <summary>
    /// The era, opened from the status bar's era readout: where the civilization is on the ladder and what moves
    /// it. Everything comes off <see cref="EraOutlook"/> as the core wrote it (the progress, the conditions and the
    /// renewal share are the core's numbers, never recounted here):
    /// <list type="bullet">
    /// <item><b>Progress</b> toward the next era (<see cref="EraOutlook.Progress"/>: research gates and conditions
    /// together), with the research still to do and each condition against its target.</item>
    /// <item><b>What this era opened</b>: its edicts (marked when in force), buildings and houses.</item>
    /// <item><b>Renewal</b> (<see cref="EraOutlook.Renewal"/>): how much of the town stands in this era's forms or
    /// the last, by kind, how much is kept as heritage, and why rebuilding is waiting, in the core's words.</item>
    /// <item><b>Rivals</b>: the era the other civilizations are in, how far ahead or behind, and the era of the arms
    /// their raiders carry.</item>
    /// </list>
    /// Presentation only: the one action it points to (picking research) is the Research register's, and where the
    /// panel says to pick one there it has an "Open Research" button that goes there (<see cref="OpenResearch"/>),
    /// so the player is not left to find the page from a sentence.
    /// </summary>
    public sealed class EraPanel : MonoBehaviour
    {
        public const float Width = 480f;

        /// <summary>Research gates listed before the rest are summed up in one line.</summary>
        public const int MaxGateLines = 8;

        private const float BarHeight = 6f;

        private readonly StringBuilder _builder = new StringBuilder(512);
        private readonly List<string> _shownGates = new List<string>();
        private readonly List<string> _shownConditions = new List<string>();

        private TextMeshProUGUI _title;
        private TextMeshProUGUI _progress;
        private RectTransform _barFill;
        private TextMeshProUGUI _research;
        private RectTransform _conditions;
        private readonly List<ConditionRow> _conditionRows = new List<ConditionRow>();
        private readonly List<string> _shownConditionMarks = new List<string>();
        private TextMeshProUGUI _opened;
        private TextMeshProUGUI _renewal;
        private TextMeshProUGUI _rivals;

        public IReadOnlyList<string> ShownGates => _shownGates;
        public IReadOnlyList<string> ShownConditions => _shownConditions;

        /// <summary>The mark before each goal shown, in order: <see cref="ConditionMark"/>'s name.</summary>
        public IReadOnlyList<string> ShownConditionMarks => _shownConditionMarks;
        public string ShownTitle => _title != null ? _title.text : null;
        public string ShownProgress => _progress != null ? _progress.text : null;
        public float ShownBar => _barFill != null ? _barFill.anchorMax.x : -1f;
        public string ShownOpened => _opened != null && _opened.gameObject.activeSelf ? _opened.text : null;
        public string ShownOpenedTip => _opened != null ? UiTip.Of(_opened) : null;
        public string ShownRenewal => _renewal != null && _renewal.gameObject.activeSelf ? _renewal.text : null;
        public string ShownRivals => _rivals != null && _rivals.gameObject.activeSelf ? _rivals.text : null;

        // ---- in words: pure, so a test can pin them without a game ----

        /// <summary>A whole percentage of a 0-1 share.</summary>
        /// <summary>What to do about the missing gates: pick one only when one can start and none is being
        /// studied; null when one is under way.</summary>
        public static string ResearchNextText(IReadOnlyList<EraGateLine> gates)
        {
            bool startable = false;
            for (int i = 0; i < gates.Count; i++)
            {
                if (gates[i].IsCurrent) return null;
                startable |= gates[i].CanStartNow;
            }
            return startable ? PickText : NoneStartableText;
        }

        /// <summary>The line that sends the player to the Research page, with the button beside it.</summary>
        public static string PickText => Strings.Get("era.pick");

        /// <summary>The research line when every gate left waits on other research.</summary>
        public static string NoneStartableText => Strings.Get("era.noneStartable");

        /// <summary>Whether the panel offers "Open Research": only where it tells the player to pick one there.</summary>
        public static bool OffersResearch(string nextText) => nextText == PickText;

        /// <summary>What "Open Research" does: the shell opens the Research page (and folds this panel).</summary>
        public event System.Action OpenResearch;

        /// <summary>Whether "Open Research" is shown.</summary>
        public bool ShownOpenResearch => _openResearchRow != null && _openResearchRow.activeSelf;

        /// <summary>Clicks "Open Research", as a player would. False when it is not shown.</summary>
        public bool ClickOpenResearch()
        {
            if (!ShownOpenResearch) return false;
            _openResearch.onClick.Invoke();
            return true;
        }

        private Button _openResearch;
        private GameObject _openResearchRow;

        /// <summary>The research line once every gate is done (8 of 8): nothing is left to pick, so it says what
        /// is left instead.</summary>
        public static string ResearchDoneText(bool conditionsMet) =>
            Strings.Get(conditionsMet ? "era.researchDone" : "era.researchDoneGoals");

        private static bool AllMet(IReadOnlyList<EraConditionLine> conditions)
        {
            for (int i = 0; i < conditions.Count; i++)
            {
                if (!conditions[i].IsMet) return false;
            }
            return true;
        }

        public static string Percent(float fraction) =>
            Mathf.RoundToInt(Mathf.Clamp01(fraction) * 100f).ToString(CultureInfo.InvariantCulture) + "%";

        /// <summary>The panel's head: the era the civilization is in.</summary>
        public static string TitleText(string current) =>
            current == null ? Strings.Get("era.none") : EraName(current);

        /// <summary>An era's name as a heading: "The Agrarian era", but "The Bronze age", never "The Bronze age era".</summary>
        public static string EraName(string label)
        {
            if (string.IsNullOrEmpty(label)) return Strings.Get("era.none");
            // The core's labels are English: these test its words, not the host's (core text stays as sent).
            bool hasThe = label.StartsWith("The ", System.StringComparison.Ordinal); // not player text: the core's word
            bool hasNoun = label.EndsWith(" age", System.StringComparison.OrdinalIgnoreCase) // not player text: the core's word
                || label.EndsWith(" era", System.StringComparison.OrdinalIgnoreCase); // not player text: the core's word
            if (hasThe) return hasNoun ? label : Strings.Format("era.nameNoun", label);
            return Strings.Format(hasNoun ? "era.nameThe" : "era.nameTheNoun", label);
        }

        /// <summary>The progress line: toward the next era, the share done, and what it is made of.</summary>
        public static string ProgressText(string next, float progress, int gatesDone, int gatesTotal, int conditionsMet, int conditions)
        {
            if (next == null) return FinalEraText;
            string line = Strings.Format("era.progress", NextEraText(next, progress), gatesDone, gatesTotal);
            if (conditions > 0) line = Strings.Format(conditions == 1 ? "era.progressGoal" : "era.progressGoals", line, conditionsMet, conditions);
            return line;
        }

        /// <summary>The progress line in the last era.</summary>
        public static string FinalEraText => Strings.Get("era.final");

        /// <summary>The head of the progress line, which the objective card shows too: "Next era: Classical 43%".</summary>
        public static string NextEraText(string next, float progress) => Strings.Format("era.next", next, Percent(progress));

        /// <summary>
        /// One goal of the era as the core words it (<see cref="EraConditionLine.Text"/>: "Food in store for 10 days:
        /// 95 days' worth held"), marked done or not from <see cref="EraConditionLine.IsMet"/>. The reading, the
        /// target and the unit are never recomposed here; the fourth playtest's "(95 of 10)" came from doing that.
        /// </summary>
        public static string ConditionText(string coreText, bool met) => coreText;

        /// <summary>The mark before a goal's line, as a checklist has one: a tick once it is met, an empty ring while it
        /// is not (UI round 2, batch 4; it replaced the "Done: " and "Not yet: " in front of the core's words).</summary>
        public static string ConditionMark(bool met) => met ? "Check" : "Pending";

        /// <summary>The hover on a goal's line: the word the mark stands for.</summary>
        public static string ConditionTip(bool met) => Strings.Get(met ? "era.met" : "era.notMet");

        /// <summary>One kind of structure in the renewal: how many stand in this era's form or the last, of all of
        /// them, and how many are being rebuilt now.</summary>
        public static string RenewalLine(string category, int count, int upToDate, int underway)
        {
            string line = Strings.Format("era.renewalLine", category, upToDate, count);
            return underway > 0 ? Strings.Format("era.renewalUnderway", line, underway) : line;
        }

        /// <summary>The rivals' era against the civilization's: ahead, behind or level, and the arms they field.</summary>
        public static string RivalText(string rivalEra, int lead, string armsEra)
        {
            if (rivalEra == null) return null;
            string standing;
            if (lead == 0) standing = Strings.Get("era.level");
            else standing = Strings.Count(lead > 0 ? "era.ahead" : "era.behind", Mathf.Abs(lead));
            string line = Strings.Format("era.rivals", rivalEra, standing);
            return armsEra != null ? Strings.Format("era.raiderArms", line, armsEra) : line;
        }

        /// <summary>The label of an edict by defName from the snapshot's own list, marked when it is in force.</summary>
        public static string EdictLabel(string defName, IReadOnlyList<EdictOption> edicts)
        {
            if (edicts != null)
            {
                for (int i = 0; i < edicts.Count; i++)
                {
                    if (edicts[i].DefName != defName) continue;
                    return edicts[i].IsActive ? Strings.Format("era.inForce", edicts[i].Label) : edicts[i].Label;
                }
            }
            return DefLabels.LabelOf(defName);
        }

        public void Build()
        {
            if (_title != null) return;
            UiStyle.AddVerticalStack(gameObject, UiStyle.Padding, 3f);

            _title = UiStyle.CreateText("Title", transform, UiStyle.BodySize, UiStyle.Ink, FontStyles.Bold);
            _progress = UiStyle.CreateText("Progress", transform, UiStyle.SmallSize, UiStyle.Ink);

            RectTransform bar = UiStyle.CreateRect("Bar", transform);
            UiStyle.AddFill(bar.gameObject, UiStyle.Daub).raycastTarget = false;
            UiStyle.Size(bar.gameObject, -1f, BarHeight);
            _barFill = UiStyle.CreateRect("Done", bar);
            _barFill.anchorMin = Vector2.zero;
            _barFill.anchorMax = new Vector2(0f, 1f);
            _barFill.offsetMin = Vector2.zero;
            _barFill.offsetMax = Vector2.zero;
            UiStyle.AddFill(_barFill.gameObject, UiStyle.Copper).raycastTarget = false;

            _research = UiStyle.CreateText("Research", transform, UiStyle.SmallSize, UiStyle.Ink);
            // In a run of its own, so the stack does not stretch it across the panel.
            RectTransform openRow = UiStyle.CreateRect("OpenResearchRow", transform);
            UiStyle.AddHorizontalRun(openRow.gameObject, 0f, 0f);
            _openResearch = UiStyle.CreateButton("OpenResearch", openRow, UiStyle.Thatch, UiStyle.TimberDark, out TextMeshProUGUI open);
            open.text = Strings.Get("era.openResearch");
            open.fontSize = UiStyle.SmallSize;
            open.textWrappingMode = TextWrappingModes.NoWrap;
            UiStyle.Size(_openResearch.gameObject, 140f, 26f);
            UiTip.Set(_openResearch, Strings.Get("era.openResearchTip"));
            UiLever.Tag(_openResearch, Lever.ViewResearch);
            _openResearch.onClick.AddListener(() => OpenResearch?.Invoke());
            _openResearchRow = openRow.gameObject;
            _openResearchRow.SetActive(false);
            _conditions = UiStyle.CreateRect("Conditions", transform);
            UiStyle.AddVerticalStack(_conditions.gameObject, 0f, 1f);
            _opened = UiStyle.CreateText("Opened", transform, UiStyle.SmallSize, UiStyle.MutedInk);
            _renewal = UiStyle.CreateText("Renewal", transform, UiStyle.SmallSize, UiStyle.Ink);
            _rivals = UiStyle.CreateText("Rivals", transform, UiStyle.SmallSize, UiStyle.MutedInk);
        }

        /// <summary>Shows <paramref name="era"/>; <paramref name="edicts"/> names the edicts it opened.</summary>
        public void Render(EraOutlook era, IReadOnlyList<EdictOption> edicts)
        {
            Build();
            _shownGates.Clear();
            _shownConditions.Clear();

            _title.text = TitleText(era.CurrentEraLabel);
            int met = 0;
            for (int i = 0; i < era.Conditions.Count; i++) if (era.Conditions[i].IsMet) met++;
            _progress.text = ProgressText(era.NextEraLabel, era.Progress, era.GatesFinished, era.GatesTotal, met, era.Conditions.Count);
            _barFill.parent.gameObject.SetActive(era.NextEraLabel != null);
            _barFill.anchorMax = new Vector2(Mathf.Clamp01(era.Progress), 1f);

            // Research still to do: each gate with whether it can start, then where to pick one.
            _builder.Clear();
            bool offer = false;
            if (era.NextEraLabel != null && era.MissingGates.Count > 0)
            {
                _builder.Append(Strings.Get("era.stillToDo"));
                for (int i = 0; i < era.MissingGates.Count; i++)
                {
                    EraGateLine g = era.MissingGates[i];
                    string line = SettlementStatusBar.GateText(g.Label, g.IsCurrent, g.CanStartNow, g.ProgressPercent, g.LockedBehind);
                    _shownGates.Add(line);
                    if (i < MaxGateLines) _builder.Append("\n  ").Append(line);
                }
                if (era.MissingGates.Count > MaxGateLines)
                {
                    _builder.Append("\n  ").Append(Strings.Format("era.andMore", era.MissingGates.Count - MaxGateLines));
                }
                string next = ResearchNextText(era.MissingGates);
                if (next != null) _builder.Append('\n').Append(next);
                offer = OffersResearch(next);
            }
            else if (era.NextEraLabel != null)
            {
                _builder.Append(ResearchDoneText(AllMet(era.Conditions)));
            }
            SetText(_research, _builder.ToString());
            if (_openResearchRow.activeSelf != offer) _openResearchRow.SetActive(offer);

            _shownConditionMarks.Clear();
            for (int i = 0; i < era.Conditions.Count; i++)
            {
                EraConditionLine c = era.Conditions[i];
                string line = ConditionText(c.Text, c.IsMet);
                _shownConditions.Add(line);
                _shownConditionMarks.Add(ConditionMark(c.IsMet));
                if (i == _conditionRows.Count) _conditionRows.Add(NewConditionRow());
                ConditionRow row = _conditionRows[i];
                row.Root.SetActive(true);
                row.Text.text = line;
                row.Mark.sprite = UiArt.Icon(UiArt.Actions, ConditionMark(c.IsMet));
                row.Mark.color = c.IsMet ? UiStyle.GoodInk : UiStyle.MutedInk;
                row.Mark.enabled = row.Mark.sprite != null;
                UiTip.Set(row.Root.transform, ConditionTip(c.IsMet));
            }
            for (int i = era.Conditions.Count; i < _conditionRows.Count; i++) _conditionRows[i].Root.SetActive(false);
            _conditions.gameObject.SetActive(era.Conditions.Count > 0);

            SetText(_opened, OpenedText(era, edicts));
            UiTip.Set(_opened, OpenedTip(era, edicts));
            SetText(_renewal, RenewalText(era.Renewal));
            SetText(_rivals, RivalText(era.RivalEraLabel, era.RivalLead,
                string.IsNullOrEmpty(era.RivalArmsEraDefName) ? null : DefLabels.LabelOf(era.RivalArmsEraDefName)));
        }

        /// <summary>What the era the civilization is in opened, as counts on one line ("This era opened: 3 edicts,
        /// 5 buildings, 1 house"); the names are on the line's tooltip (<see cref="OpenedTip"/>). The panel listed
        /// every name inline, which ran to a paragraph by the Bronze age (text cleanup: names behind a hover).</summary>
        public static string OpenedText(EraOutlook era, IReadOnlyList<EdictOption> edicts)
        {
            var parts = new List<string>(3);
            AddCount(parts, era.EdictsOpenedHere, "era.count.edict");
            AddCount(parts, era.BuildingsOfThisEra, "era.count.building");
            AddCount(parts, era.DwellingsOfThisEra, "era.count.house");
            return parts.Count == 0 ? string.Empty : Strings.Format("era.opened", string.Join(", ", parts));
        }

        /// <summary>The names behind <see cref="OpenedText"/>'s counts: its edicts, buildings and houses, by label.</summary>
        public static string OpenedTip(EraOutlook era, IReadOnlyList<EdictOption> edicts)
        {
            var b = new StringBuilder(256);
            AppendList(b, "era.list.edicts", era.EdictsOpenedHere, d => EdictLabel(d, edicts));
            AppendList(b, "era.list.buildings", era.BuildingsOfThisEra, DefLabels.LabelOf);
            AppendList(b, "era.list.houses", era.DwellingsOfThisEra, DefLabels.LabelOf);
            return b.ToString();
        }

        private static void AddCount(List<string> parts, IReadOnlyList<string> defNames, string countKey)
        {
            if (defNames == null || defNames.Count == 0) return;
            parts.Add(Strings.Count(countKey, defNames.Count));
        }

        private static void AppendList(StringBuilder b, string head, IReadOnlyList<string> defNames, System.Func<string, string> label)
        {
            if (defNames == null || defNames.Count == 0) return;
            if (b.Length > 0) b.Append('\n');
            var items = new List<string>(defNames.Count);
            for (int i = 0; i < defNames.Count; i++) items.Add(label(defNames[i]));
            b.Append(Strings.Format("era.listLine", Strings.Get(head), string.Join(", ", items)));
        }

        /// <summary>The renewal block: the share rebuilt, each kind that stands, heritage, and why it waits.</summary>
        public static string RenewalText(RenewalSummary r)
        {
            if (r == null) return string.Empty;
            var b = new StringBuilder(256);
            b.Append(Strings.Format("era.rebuilt", Percent(r.Share)));
            for (int i = 0; i < r.Categories.Count; i++)
            {
                RenewalCategoryLine c = r.Categories[i];
                if (c.Count == 0) continue;
                b.Append("\n  ").Append(RenewalLine(c.Category, c.Count, c.InCurrentOrPreviousEra, c.Underway));
            }
            if (r.HeritageCount > 0)
            {
                b.Append("\n  ").Append(Strings.Format("era.heritage", r.HeritageCount));
            }
            // The core's own words for why nothing is being rebuilt now.
            if (!string.IsNullOrEmpty(r.WaitingFor)) b.Append('\n').Append(Strings.Format("era.waits", r.WaitingFor));
            return b.ToString();
        }

        private ConditionRow NewConditionRow()
        {
            var row = new ConditionRow();
            RectTransform root = UiStyle.CreateRect("Goal", _conditions);
            row.Root = root.gameObject;
            UiStyle.AddHorizontalRun(row.Root, 0f, 4f).childAlignment = TextAnchor.UpperLeft;
            RectTransform mark = UiStyle.CreateRect("Mark", root);
            row.Mark = mark.gameObject.AddComponent<Image>();
            row.Mark.raycastTarget = false;
            row.Mark.preserveAspect = true;
            UiStyle.Size(mark.gameObject, ConditionMarkSize, ConditionMarkSize);
            row.Text = UiStyle.CreateText("Text", root, UiStyle.SmallSize, UiStyle.Ink);
            row.Text.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
            return row;
        }

        private const float ConditionMarkSize = 13f;

        private sealed class ConditionRow
        {
            public GameObject Root;
            public Image Mark;
            public TextMeshProUGUI Text;
        }

        private static void SetText(TextMeshProUGUI text, string value)
        {
            bool any = !string.IsNullOrEmpty(value);
            text.gameObject.SetActive(any);
            if (any) text.text = value;
        }
    }
}
