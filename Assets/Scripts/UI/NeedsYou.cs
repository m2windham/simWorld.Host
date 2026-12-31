using System.Collections.Generic;
using System.Globalization;
using SimWorld.God.View;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SimWorldHost.UI
{
    /// <summary>
    /// "Needs you", bottom left over the map (B3 "Nightwatch", 2026-12-06): only the citizens the player should look
    /// at now, as the core ranks them (<see cref="GodViewSnapshot.NeedsYou"/>, most severe first), up to
    /// <see cref="MaxRows"/>. Each line is a dot in its severity's colour, the name, the core's reason in a few words
    /// and "Go", which pans the camera to them. The header counts them against everyone ("2 of 23", then "All people"),
    /// and "All people" opens the full roster. Who is listed, why and how badly are the core's; the host only words
    /// the reason short enough for a row (<see cref="ReasonText"/>). Hovering a row shows the core's whole sentence
    /// and every other reason that holds (<see cref="RowTip"/>): a starving citizen who is also sick showed only
    /// "Starving" until the UX review of 2026-12-22.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NeedsYou : MonoBehaviour
    {
        /// <summary>The card's width at 100% text; it grows with the text size (<see cref="LayOut"/>).</summary>
        public const float Width = 300f;
        public const int MaxRows = 4;

        /// <summary>The least a name keeps beside a long reason; a short reason leaves the name the rest of the row.
        /// A fixed 78 px cut "Bartholomew" and most two-part names with room to spare.</summary>
        public const float NameMinWidth = 78f;

        /// <summary>The least the reason keeps beside a long name.</summary>
        public const float ReasonMinWidth = 64f;

        private readonly List<Row> _rows = new List<Row>();
        private readonly List<string> _lines = new List<string>();
        private TextMeshProUGUI _count;
        private UiTip _headTip;

        /// <summary>The header's tooltip with people listed.</summary>
        public static string HeadTip => Strings.Get("needs.headTip");

        /// <summary>The header's tooltip with nobody listed: the card folds to its header, and this says why.</summary>
        public static string CalmTip => Strings.Get("needs.calmTip");

        /// <summary>The header's tooltip as it stands.</summary>
        public string ShownHeadTip => _headTip != null ? _headTip.Text : null;
        private RectTransform _list;
        private System.Action<int> _go;
        private System.Action _roster;

        /// <summary>The lines on the card, worst first: "Name | reason".</summary>
        public IReadOnlyList<string> ShownLines => _lines;

        /// <summary>True once a list has been drawn and until the card is told there is no settlement.</summary>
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
            UiStyle.SizeWithText(head.gameObject, -1f, 24f);
            _headTip = UiTip.Set(head, HeadTip);
            TextMeshProUGUI title = UiStyle.CreateText("Title", head, UiStyle.SmallSize, UiStyle.AccentInk, FontStyles.Bold | FontStyles.UpperCase);
            title.text = Strings.Get("needs.title");
            title.characterSpacing = 3f;
            title.textWrappingMode = TextWrappingModes.NoWrap;
            _count = UiStyle.CreateText("Count", head, UiStyle.SmallSize, UiStyle.CardMuted);
            _count.textWrappingMode = TextWrappingModes.NoWrap;
            UiStyle.Size(_count.gameObject, -1f, -1f).flexibleWidth = 1f;
            _count.alignment = TextAlignmentOptions.Right;
            Button all = UiStyle.CreateButton("AllPeople", head, new Color(1f, 1f, 1f, 0f), UiStyle.AccentInk, out TextMeshProUGUI allLabel);
            allLabel.text = Strings.Get("needs.allPeople");
            allLabel.fontSize = UiStyle.SmallSize;
            allLabel.fontStyle = FontStyles.Underline;
            allLabel.textWrappingMode = TextWrappingModes.NoWrap;
            UiStyle.SizeWithText(all.gameObject, 92f, 22f);
            UiLever.Tag(all, Lever.ViewRoster);
            UiTip.Set(all, Strings.Get("needs.allPeopleTip"));
            all.onClick.AddListener(() => _roster?.Invoke());

            _list = UiStyle.CreateRect("Lines", transform);
            UiStyle.AddVerticalStack(_list.gameObject, 0f, 2f);
        }

        /// <summary>
        /// Widens the card with the text size (<see cref="UiStyle.TextScale"/>): its header holds "Needs you", the count
        /// and "All people" on one line, and at 120% text in a 300-wide card the count ran over the title (DougPC,
        /// PR 87). The shell calls this at build and when the text size changes.
        /// </summary>
        public void LayOut()
        {
            Build();
            var rect = (RectTransform)transform;
            rect.sizeDelta = new Vector2(UiStyle.WithText(Width), rect.sizeDelta.y);
        }

        /// <summary>The core's reason in a few words, for a row that already shows the name (the core's own sentence,
        /// <c>AttentionLine.Text</c>, names them again).</summary>
        public static string ReasonText(AttentionReason reason)
        {
            switch (reason)
            {
                case AttentionReason.Downed: return Strings.Get("needs.reason.Downed");
                case AttentionReason.MentalBreak: return Strings.Get("needs.reason.MentalBreak");
                case AttentionReason.Starving: return Strings.Get("needs.reason.Starving");
                case AttentionReason.BreakRisk: return Strings.Get("needs.reason.BreakRisk");
                case AttentionReason.Sick: return Strings.Get("needs.reason.Sick");
                case AttentionReason.Hungry: return Strings.Get("needs.reason.Hungry");
                case AttentionReason.NoWorkAllowed: return Strings.Get("needs.reason.NoWorkAllowed");
                default: return reason.ToString();
            }
        }

        /// <summary>A row's hover: the core's own sentence (<c>AttentionLine.Text</c>, "Tam is starving."), then every
        /// further reason that holds, in the core's order ("Also: Sick  ·  Very hungry"). The row itself has room for
        /// the first reason only.</summary>
        public static string RowTip(string text, IReadOnlyList<AttentionReason> reasons)
        {
            string tip = text ?? string.Empty;
            if (reasons == null || reasons.Count < 2) return tip;
            string more = null;
            for (int i = 1; i < reasons.Count; i++)
                more = more == null ? ReasonText(reasons[i]) : Strings.Format("needs.alsoPair", more, ReasonText(reasons[i]));
            string also = Strings.Format("needs.also", more);
            return tip.Length == 0 ? also : tip + "\n" + also;
        }

        /// <summary>The dot for a severity: High in the bad colour, Medium in the accent, Low muted.</summary>
        public static Color DotFor(AttentionSeverity severity) =>
            severity == AttentionSeverity.High ? UiStyle.CardBad : severity == AttentionSeverity.Medium ? UiStyle.Accent : UiStyle.CardMuted;

        /// <summary>The header's count: how many need the player of how many there are.</summary>
        public static string CountText(int needing, int all) =>
            Strings.Format("needs.count", needing.ToString(CultureInfo.InvariantCulture), all.ToString(CultureInfo.InvariantCulture));

        /// <summary>Draws the card for <paramref name="lines"/> (the core's, most severe first) of <paramref name="people"/>
        /// living citizens; hides it when <paramref name="lines"/> is null (no settlement open).</summary>
        public void Render(IReadOnlyList<AttentionLine> lines, int people)
        {
            Build();
            _lines.Clear();
            HasRoster = lines != null;
            if (lines == null)
            {
                gameObject.SetActive(false);
                return;
            }

            int shown = Mathf.Min(lines.Count, MaxRows);
            _count.text = CountText(lines.Count, people);
            while (_rows.Count < shown) _rows.Add(CreateRow());
            for (int i = 0; i < _rows.Count; i++)
            {
                Row row = _rows[i];
                bool on = i < shown;
                row.Root.SetActive(on);
                if (!on) continue;
                AttentionLine line = lines[i];
                string reason = ReasonText(line.Reason);
                row.Id = line.ThingId;
                row.Dot.color = DotFor(line.Severity);
                row.Name.text = line.Name;
                row.Reason.text = reason;
                row.Tip.Text = RowTip(line.Text, line.Reasons);
                _lines.Add(line.Name + " | " + reason);
            }
            // With nobody listed the card is its header alone ("Needs you  0 of 23"); the sentence that used to sit
            // under it is the header's tooltip (text cleanup, 2026-12-12).
            _list.gameObject.SetActive(shown > 0);
            _headTip.Text = shown == 0 ? CalmTip : HeadTip;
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
            UiStyle.SizeWithText(root.gameObject, -1f, 24f);
            row.Root = root.gameObject;
            row.Tip = UiTip.Set(root, null);

            RectTransform dot = UiStyle.CreateRect("Dot", root);
            row.Dot = dot.gameObject.AddComponent<Image>();
            row.Dot.sprite = UiSprites.Disc(16);
            row.Dot.raycastTarget = false;
            UiStyle.Size(dot.gameObject, 10f, 10f);

            row.Name = UiStyle.CreateText("Name", root, UiStyle.SmallSize, UiStyle.CardInk, FontStyles.Bold);
            row.Name.textWrappingMode = TextWrappingModes.NoWrap;
            // The name takes its own width and gives way to the reason only down to NameMinWidth: both shrink
            // together toward their minimums when the row is short, and the reason takes what is left over.
            UiStyle.Size(row.Name.gameObject, -1f, -1f).minWidth = NameMinWidth;
            row.Name.overflowMode = TextOverflowModes.Ellipsis;
            row.Reason = UiStyle.CreateText("Reason", root, UiStyle.SmallSize, UiStyle.CardMuted);
            row.Reason.textWrappingMode = TextWrappingModes.NoWrap;
            row.Reason.overflowMode = TextOverflowModes.Ellipsis;
            LayoutElement reasonSize = UiStyle.Size(row.Reason.gameObject, -1f, -1f);
            reasonSize.minWidth = ReasonMinWidth;
            reasonSize.flexibleWidth = 1f;

            row.Go = UiStyle.CreateButton("Go", root, new Color(1f, 1f, 1f, 0.12f), UiStyle.AccentInk, out TextMeshProUGUI go);
            go.text = Strings.Get("needs.go");
            go.fontSize = UiStyle.SmallSize;
            // The same locate mark as a letter's "Jump to": show them on the map.
            Sprite locate = UiArt.Icon(UiArt.Actions, "JumpTo");
            UiGlyph.Set(row.Go, go, locate, UiStyle.AccentInk, 4f);
            UiTip.Set(row.Go, Strings.Get("needs.goTip"));
            UiStyle.Size(row.Go.gameObject, locate != null ? 22f : 40f, 22f);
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
            public UiTip Tip;
            public int Id;
        }
    }
}
