using System.Collections.Generic;
using System.Globalization;
using SimWorld.God.View;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SimWorldHost.UI
{
    /// <summary>
    /// The selected citizen, pinned beside them on the map (B3 "Nightwatch", 2026-12-06): a small dark card with a
    /// short leader line to the pawn, saying who they are (name, mood, role, what they are doing) and the three
    /// thoughts that weigh most on their mood either way, each with its signed offset in the core's numbers
    /// (<see cref="GodViewSnapshot.Citizen"/>). Two buttons: Order (the orders beside the inspector, for the cell they
    /// stand on) and Full sheet (<see cref="CitizenPanel"/>).
    ///
    /// <para/>It follows the pawn smoothly: the shell hands it the pawn's cell at each refresh
    /// (<see cref="SetCell"/>), and every frame the card eases toward the spot beside that cell's screen point,
    /// clamped inside the screen between the top cards and the dock. With the pawn off screen (or no camera, as in
    /// an EditMode test) it stands at a fixed spot on the right with no leader line.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CitizenCard : MonoBehaviour
    {
        public const float Width = 280f;
        public const int Reasons = 3;

        /// <summary>How far the card stands off the pawn's point, right and up (left when there is no room).</summary>
        private const float Offset = 44f;

        /// <summary>Keep-out at the top (the cards) and the bottom (the dock), in reference pixels.</summary>
        public float TopMargin { get; set; } = 90f;
        public float BottomMargin { get; set; } = 70f;

        /// <summary>Ease rate: how much of the remaining distance is closed per second, as an exponent.</summary>
        private const float Ease = 12f;

        private TextMeshProUGUI _name;
        private TextMeshProUGUI _mood;
        private TextMeshProUGUI _role;
        private TextMeshProUGUI _idle;
        private readonly List<(TextMeshProUGUI label, TextMeshProUGUI value)> _rows = new List<(TextMeshProUGUI, TextMeshProUGUI)>();
        private readonly List<string> _shownReasons = new List<string>();
        private RectTransform _line;
        private RectTransform _canvas;
        private Camera _camera;
        private System.Action<int> _fullSheet;

        /// <summary>What Show does with the card's person; the shell binds it.</summary>
        public System.Action<int> ShowOnMap;
        private System.Action _order;

        private int? _id;
        private Vector2Int? _cell;
        private Vector2 _at;
        private bool _placed;

        /// <summary>The citizen on the card, or null when it is closed.</summary>
        public int? CitizenId => _id;

        /// <summary>The cell the card was last told they stand on.</summary>
        public Vector2Int? Cell => _cell;

        public string ShownName => _name != null ? _name.text : null;
        public string ShownMood => _mood != null ? _mood.text : null;
        public string ShownRole => _role != null ? _role.text : null;

        /// <summary>The idle line as drawn, or null when it is hidden.</summary>
        public string ShownIdle => _idle != null && _idle.gameObject.activeSelf ? _idle.text : null;

        /// <summary>The reasons as drawn, each "label | signed offset", strongest first.</summary>
        public IReadOnlyList<string> ShownReasons => _shownReasons;

        /// <summary>True while the leader line is drawn (the pawn is on screen).</summary>
        public bool Pinned => _line != null && _line.gameObject.activeSelf;

        public void Bind(RectTransform canvas, Camera camera, System.Action<int> fullSheet, System.Action order)
        {
            _canvas = canvas;
            _camera = camera;
            _fullSheet = fullSheet;
            _order = order;
        }

        public void Build()
        {
            if (_name != null) return;
            var rect = (RectTransform)transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0f, 0f);
            rect.sizeDelta = new Vector2(Width, 0f);
            UiStyle.DecorateCard(gameObject, fitContent: true);

            // The leader line: a thin accent bar from the pawn's point to the card's corner, behind the card.
            _line = UiStyle.CreateRect("Leader", transform);
            _line.pivot = new Vector2(0f, 0.5f);
            _line.anchorMin = _line.anchorMax = Vector2.zero;
            _line.sizeDelta = new Vector2(0f, 2f);
            Image lineImage = UiStyle.AddFill(_line.gameObject, UiStyle.Accent);
            lineImage.raycastTarget = false;
            _line.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            _line.gameObject.SetActive(false);

            RectTransform head = UiStyle.CreateRect("Head", transform);
            UiStyle.AddHorizontalRun(head.gameObject, 0f, UiStyle.Spacing);
            _name = UiStyle.CreateText("Name", head, UiStyle.TitleSize, UiStyle.CardInk);
            UiStyle.Size(_name.gameObject, -1f, -1f).flexibleWidth = 1f;
            _name.textWrappingMode = TextWrappingModes.NoWrap;
            _name.overflowMode = TextOverflowModes.Ellipsis;
            _mood = UiStyle.CreateText("Mood", head, UiStyle.BodySize, UiStyle.CardGood, FontStyles.Bold);
            _mood.alignment = TextAlignmentOptions.Right;
            _mood.textWrappingMode = TextWrappingModes.NoWrap;

            _role = UiStyle.CreateText("Role", transform, UiStyle.SmallSize, UiStyle.CardMuted);
            // Why they stand about, when they do: the core's own sentence (CitizenView.WhyNotWorking).
            _idle = UiStyle.CreateText("Idle", transform, UiStyle.SmallSize, UiStyle.CardBad, FontStyles.Italic);
            _idle.gameObject.SetActive(false);

            for (int i = 0; i < Reasons; i++)
            {
                RectTransform row = UiStyle.CreateRect("Reason" + i, transform);
                UiStyle.AddHorizontalRun(row.gameObject, 0f, UiStyle.Spacing);
                TextMeshProUGUI label = UiStyle.CreateText("Label", row, UiStyle.SmallSize, UiStyle.CardInk);
                label.textWrappingMode = TextWrappingModes.NoWrap;
                label.overflowMode = TextOverflowModes.Ellipsis;
                UiStyle.Size(label.gameObject, -1f, -1f).flexibleWidth = 1f;
                TextMeshProUGUI value = UiStyle.CreateText("Value", row, UiStyle.SmallSize, UiStyle.CardGood, FontStyles.Bold);
                value.alignment = TextAlignmentOptions.Right;
                value.textWrappingMode = TextWrappingModes.NoWrap;
                UiStyle.Size(value.gameObject, 44f, -1f);
                _rows.Add((label, value));
            }

            RectTransform actions = UiStyle.CreateRect("Actions", transform);
            HorizontalLayoutGroup run = UiStyle.AddHorizontalRun(actions.gameObject, 0f, UiStyle.Spacing);
            // Order and Full sheet share the row; Close is a small cross at its end, as on any card you can dismiss.
            run.childForceExpandWidth = false;
            run.childForceExpandHeight = true; // the buttons have no height of their own: the row's 28 is theirs
            UiStyle.Size(actions.gameObject, -1f, 28f);
            Button order = UiStyle.CreateButton("Order", actions, UiStyle.Accent, UiStyle.TimberDark, out TextMeshProUGUI orderLabel);
            orderLabel.text = Strings.Get("card.order");
            orderLabel.fontSize = UiStyle.SmallSize;
            UiStyle.Size(order.gameObject, -1f, -1f).flexibleWidth = 1f;
            UiTip.Set(order, Strings.Get("card.orderTip"));
            UiLever.Tag(order, Lever.ShowOrders);
            order.onClick.AddListener(() => _order?.Invoke());
            Button sheet = UiStyle.CreateButton("FullSheet", actions, new Color(1f, 1f, 1f, 0.12f), UiStyle.CardInk, out TextMeshProUGUI sheetLabel);
            sheetLabel.text = Strings.Get("card.sheet");
            sheetLabel.fontSize = UiStyle.SmallSize;
            UiStyle.Size(sheet.gameObject, -1f, -1f).flexibleWidth = 1f;
            UiTip.Set(sheet, Strings.Get("card.sheetTip"));
            UiLever.Tag(sheet, Lever.ViewCitizen);
            sheet.onClick.AddListener(() => { if (_id.HasValue) _fullSheet?.Invoke(_id.Value); });
            // Show: the view goes back to them (a pinned card keeps its person after the player has panned away).
            Button show = UiStyle.CreateButton("Show", actions, new Color(1f, 1f, 1f, 0.12f), UiStyle.CardInk, out TextMeshProUGUI showLabel);
            showLabel.text = Strings.Get("card.show");
            showLabel.fontSize = UiStyle.SmallSize;
            // The locate mark, as on a letter, with the words on hover; the word where there is no art.
            Sprite locate = UiArt.Icon(UiArt.Actions, "JumpTo");
            UiGlyph.Set(show, showLabel, locate, UiStyle.CardInk, 6f);
            UiTip.Set(show, Strings.Get("cit.showOnMap"));
            LayoutElement showSize = UiStyle.Size(show.gameObject, locate != null ? 28f : -1f, -1f);
            showSize.flexibleWidth = locate != null ? 0f : 1f;
            UiLever.Tag(show, Lever.FocusCitizen);
            show.onClick.AddListener(() => { if (_id.HasValue) ShowOnMap?.Invoke(_id.Value); });
            Button close = UiStyle.CreateButton("Close", actions, new Color(1f, 1f, 1f, 0.12f), UiStyle.CardInk, out TextMeshProUGUI closeLabel);
            closeLabel.text = Strings.Get("cit.close");
            closeLabel.fontSize = UiStyle.SmallSize;
            Sprite cross = UiArt.Icon(UiArt.Actions, "Close");
            UiGlyph.Set(close, closeLabel, cross, UiStyle.CardInk, 7f);
            UiTip.Set(close, Strings.Get("cit.close"));
            LayoutElement closeSize = UiStyle.Size(close.gameObject, cross != null ? 28f : -1f, -1f);
            closeSize.flexibleWidth = cross != null ? 0f : 1f;
            UiLever.Tag(close, Lever.CloseCitizen);
            close.onClick.AddListener(Close);

            gameObject.SetActive(false);
        }

        /// <summary>The <paramref name="count"/> thoughts of <paramref name="thoughts"/> that move the mood most, either
        /// way, strongest first (ties keep the core's order).</summary>
        public static List<ThoughtLine> Strongest(IReadOnlyList<ThoughtLine> thoughts, int count)
        {
            var picked = new List<ThoughtLine>(count);
            if (thoughts == null) return picked;
            foreach (ThoughtLine t in thoughts)
            {
                int at = picked.Count;
                while (at > 0 && Mathf.Abs(picked[at - 1].MoodOffset) < Mathf.Abs(t.MoodOffset)) at--;
                if (at >= count) continue;
                picked.Insert(at, t);
                if (picked.Count > count) picked.RemoveAt(count);
            }
            return picked;
        }

        /// <summary>The <paramref name="count"/> merged reasons (<see cref="CitizenPanel.ReasonLines"/>) that move the
        /// mood most, either way, strongest first (ties keep their order): the same pick as <see cref="Strongest"/>,
        /// made after the same reasons are stacked, so two "Given the cold shoulder" never take two of three slots.</summary>
        public static List<(string Label, int Count, float Offset)> StrongestReasons(
            List<(string Label, int Count, float Offset)> reasons, int count)
        {
            var picked = new List<(string Label, int Count, float Offset)>(count);
            if (reasons == null) return picked;
            foreach (var r in reasons)
            {
                int at = picked.Count;
                while (at > 0 && Mathf.Abs(picked[at - 1].Offset) < Mathf.Abs(r.Offset)) at--;
                if (at >= count) continue;
                picked.Insert(at, r);
                if (picked.Count > count) picked.RemoveAt(count);
            }
            return picked;
        }

        /// <summary>The role line: their role or office and what they are doing, as the core words them, without the
        /// sentence's full stop.</summary>
        public static string RoleText(string role, string activity)
        {
            activity = CitizenPanel.DoingText(activity);
            bool hasRole = !string.IsNullOrEmpty(role), hasActivity = !string.IsNullOrEmpty(activity);
            if (hasRole && hasActivity) return role + "  ·  " + activity;
            if (hasRole) return role;
            return hasActivity ? activity : "";
        }

        /// <summary>Shows the citizen with thing id <paramref name="thingId"/> standing on <paramref name="cell"/>.
        /// False (and closed) when the core has no such citizen.</summary>
        public bool Show(int thingId, Vector2Int? cell)
        {
            Build();
            CitizenView view = GodViewSnapshot.Citizen(thingId);
            if (view == null)
            {
                Close();
                return false;
            }
            bool fresh = _id != thingId;
            _id = thingId;
            if (cell.HasValue) _cell = cell;
            if (fresh) _placed = false;
            gameObject.SetActive(true);
            Render(view);
            return true;
        }

        /// <summary>Redraws from the core, as each refresh does while the card is open.</summary>
        public void Render()
        {
            if (!_id.HasValue) return;
            CitizenView view = GodViewSnapshot.Citizen(_id.Value);
            if (view == null) { Close(); return; }
            Render(view);
        }

        private void Render(CitizenView view)
        {
            _name.text = view.Name;
            bool tracked = view.MoodLevel.HasValue && view.MoodFidelity != CitizenFidelity.NotTracked;
            _mood.text = tracked ? Mathf.RoundToInt(view.MoodLevel.Value * 100f).ToString(CultureInfo.InvariantCulture) + "%" : "";
            bool risk = view.MoodBand.HasValue && view.MoodBand.Value != SimWorld.MindState.MentalBreakIntensity.None;
            _mood.color = risk ? UiStyle.CardBad : UiStyle.CardGood;
            _role.text = RoleText(view.RoleLabel ?? view.OfficeLabel, view.ActivityLabel);
            string idle = SeamText.IdleText(view.WhyNotWorking);
            _idle.gameObject.SetActive(idle != null);
            _idle.text = idle ?? "";

            _shownReasons.Clear();
            List<(string Label, int Count, float Offset)> strongest = StrongestReasons(CitizenPanel.ReasonLines(view.Thoughts), Reasons);
            for (int i = 0; i < _rows.Count; i++)
            {
                (TextMeshProUGUI label, TextMeshProUGUI value) = _rows[i];
                bool on = i < strongest.Count;
                label.transform.parent.gameObject.SetActive(on);
                if (!on) continue;
                (string reason, int count, float offset) = strongest[i];
                label.text = CitizenPanel.ThoughtText(reason, count);
                value.text = CitizenPanel.Signed(offset);
                value.color = offset < 0f ? UiStyle.CardBad : UiStyle.CardGood;
                _shownReasons.Add(label.text + " | " + value.text);
            }
        }

        /// <summary>Where the citizen now stands, from the refresh's map read; null leaves the last one.</summary>
        public void SetCell(Vector2Int cell) => _cell = cell;

        public void Close()
        {
            _id = null;
            _cell = null;
            _placed = false;
            if (_line != null) _line.gameObject.SetActive(false);
            gameObject.SetActive(false);
        }

        private void LateUpdate() => Place(Time.unscaledDeltaTime);

        /// <summary>Eases the card toward the spot beside its citizen (or the fixed spot) by <paramref name="dt"/>
        /// seconds' worth. Public so an EditMode test can place it without a frame loop.</summary>
        public void Place(float dt)
        {
            if (_canvas == null || !_id.HasValue) return;
            var rect = (RectTransform)transform;
            Rect area = _canvas.rect;
            float height = rect.rect.height;
            float margin = 8f;

            bool onScreen = false;
            Vector2 pawn = default;
            if (_camera != null && _cell.HasValue)
            {
                Vector3 world = new Vector3(_cell.Value.x + 0.5f, 0.5f, _cell.Value.y + 0.5f);
                Vector3 screen = _camera.WorldToScreenPoint(world);
                onScreen = screen.z > 0f && screen.x >= 0f && screen.y >= 0f && screen.x <= Screen.width && screen.y <= Screen.height
                    && RectTransformUtility.ScreenPointToLocalPointInRectangle(_canvas, screen, null, out pawn);
            }

            Vector2 target;
            if (onScreen)
            {
                // Right of and above the pawn; left of it when the right edge has no room.
                float x = pawn.x + Offset;
                if (x + Width > area.xMax - margin) x = pawn.x - Offset - Width;
                target = new Vector2(x, pawn.y + Offset * 0.5f);
            }
            else
            {
                // The fixed spot: the right side, under the top cards.
                target = new Vector2(area.xMax - margin - Width - AlertsStrip.ChipWidth - margin, area.yMax - TopMargin - height);
            }
            target.x = Mathf.Clamp(target.x, area.xMin + margin, area.xMax - margin - Width);
            target.y = Mathf.Clamp(target.y, area.yMin + BottomMargin, Mathf.Max(area.yMin + BottomMargin, area.yMax - TopMargin - height));

            _at = _placed ? Vector2.Lerp(_at, target, 1f - Mathf.Exp(-Ease * dt)) : target;
            _placed = true;
            rect.anchoredPosition = _at;

            if (_line.gameObject.activeSelf != onScreen) _line.gameObject.SetActive(onScreen);
            if (!onScreen) return;
            // From the card's nearer bottom corner to the pawn, in the card's own space (pivot bottom-left).
            Vector2 corner = new Vector2(pawn.x < _at.x + Width * 0.5f ? 0f : Width, 0f);
            Vector2 toPawn = pawn - _at - corner;
            _line.anchoredPosition = corner;
            _line.sizeDelta = new Vector2(toPawn.magnitude, 2f);
            _line.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(toPawn.y, toPawn.x) * Mathf.Rad2Deg);
        }
    }
}
