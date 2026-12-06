using System.Collections.Generic;
using System.Globalization;
using System.Text;
using SimWorld.God.View;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace SimWorldHost.UI
{
    /// <summary>
    /// The Roles screen of the <see cref="RegisterWindow"/>: the work policy lever at settlement and
    /// civilization scale. Every role in <see cref="RoleCatalogue.Roles"/>, in the core's order (ordinary roles,
    /// then office roles), with the work it emphasises and how many of the open settlement's citizens hold it
    /// now (<see cref="CitizenLine.RoleDefName"/>). Each has "Here" (<see cref="GodCommands.ApplyRoleToSettlement"/>
    /// on the open settlement) and "Everywhere" (<see cref="GodCommands.ApplyRoleToCivilization"/>); a first
    /// "No role" row clears the role the same two ways (null). The core's answer is shown verbatim.
    ///
    /// <para/><b>Office roles are offered, marked.</b> The core accepts them, and its office sweep later decides
    /// who keeps one, so they are drawn in copper with the office named rather than hidden.
    ///
    /// <para/>Under the list, who holds what: a count per role and each listed citizen's role, from the roster.
    /// With no settlement open there is no "Here" (no tile to name) and no roster to read.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RolesPanel : MonoBehaviour
    {
        private const float ButtonHeight = 26f;
        private const float HereWidth = 72f;
        private const float EverywhereWidth = 108f;
        private const float StripeWidth = 4f;

        public const string HereLabel = "Here";
        public const string EverywhereLabel = "Everywhere";
        public const string NoRoleLabel = "No role";
        public const string NoSettlement = "No settlement is open.";

        private readonly List<Row> _rows = new List<Row>();
        private readonly List<string> _shown = new List<string>();
        private RectTransform _list;
        private TextMeshProUGUI _holders;
        private GameObject _feedbackRow;
        private TextMeshProUGUI _feedback;
        private int? _tile;

        /// <summary>Rows as drawn: "label | office | emphasis | held | controls", the first row "No role".</summary>
        public IReadOnlyList<string> ShownRows => _shown;

        public string ShownHolders => _holders != null ? _holders.text : null;

        public string ShownFeedback => _feedbackRow != null && _feedbackRow.activeSelf ? _feedback.text : null;

        // ---- the view model ----

        /// <summary>A role's label from the catalogue; a defName the catalogue does not list is shown as it
        /// came; none is "no role".</summary>
        public static string RoleLabel(string roleDefName, IReadOnlyList<RoleOption> roles)
        {
            if (roleDefName == null) return "no role";
            foreach (RoleOption r in roles) if (r.DefName == roleDefName) return r.Label;
            return roleDefName;
        }

        public static string EmphasisText(RoleOption role) =>
            role.EmphasizedWorkTypeLabels.Count == 0 ? "emphasises no work" : "emphasises " + string.Join(", ", role.EmphasizedWorkTypeLabels);

        public static string OfficeText(RoleOption role) => role.OfficeDefName == null ? "" : "office role (" + role.OfficeDefName + ")";

        /// <summary>How many listed citizens hold <paramref name="roleDefName"/> (null: none).</summary>
        public static int HeldBy(string roleDefName, SettlementRoster roster)
        {
            if (roster == null) return 0;
            int n = 0;
            foreach (CitizenLine c in roster.Citizens) if (c.RoleDefName == roleDefName) n++;
            return n;
        }

        /// <summary>"Ada: Hunter; Bo: no role; ..." in the roster's order, or that no settlement is open.</summary>
        public static string HoldersText(SettlementRoster roster, IReadOnlyList<RoleOption> roles)
        {
            if (roster == null) return NoSettlement;
            if (roster.Citizens.Count == 0) return "Nobody is listed in this settlement.";
            var sb = new StringBuilder("Who holds what: ");
            for (int i = 0; i < roster.Citizens.Count; i++)
            {
                if (i > 0) sb.Append("; ");
                sb.Append(roster.Citizens[i].Name).Append(": ").Append(RoleLabel(roster.Citizens[i].RoleDefName, roles));
            }
            return sb.Append('.').ToString();
        }

        // ---- the screen ----

        public void Build()
        {
            if (_list != null) return;

            UiStyle.AddVerticalStack(gameObject, 0f, 0f);

            RectTransform top = UiStyle.CreateRect("Notes", transform);
            UiStyle.AddVerticalStack(top.gameObject, UiStyle.Padding, 2f);
            _holders = UiStyle.CreateText("Holders", top, UiStyle.SmallSize, UiStyle.Ink);
            _feedbackRow = UiStyle.CreateText("Feedback", top, UiStyle.SmallSize, UiStyle.Ink, FontStyles.Italic).gameObject;
            _feedback = _feedbackRow.GetComponent<TextMeshProUGUI>();
            _feedbackRow.SetActive(false);

            _list = UiScroll.Create(transform, horizontal: false, padding: UiStyle.Padding, spacing: UiStyle.Spacing);
        }

        /// <summary>Draws the catalogue against the open settlement's roster (<paramref name="tile"/> null and
        /// <paramref name="roster"/> null: none open).</summary>
        public void Render(int? tile, IReadOnlyList<RoleOption> roles, SettlementRoster roster)
        {
            Build();
            _tile = tile;
            _shown.Clear();
            _holders.text = HoldersText(roster, roles);

            int count = roles.Count + 1;
            while (_rows.Count < count) _rows.Add(CreateRow());
            for (int i = 0; i < _rows.Count; i++)
            {
                Row row = _rows[i];
                row.Root.SetActive(i < count);
                if (i >= count) continue;
                if (i == 0) Apply(row, null, roster);
                else Apply(row, roles[i - 1], roster);
            }
        }

        private void Apply(Row row, RoleOption role, SettlementRoster roster)
        {
            row.RoleDefName = role?.DefName;
            bool office = role != null && role.OfficeDefName != null;
            row.Label.text = role != null ? role.Label : NoRoleLabel;
            row.Office.text = role != null ? OfficeText(role) : "";
            row.Office.gameObject.SetActive(office);
            row.Emphasis.text = role != null ? EmphasisText(role) : "clears the role";
            int held = HeldBy(row.RoleDefName, roster);
            row.Held.text = roster == null ? "" : "held by " + held.ToString(CultureInfo.InvariantCulture) + " here";
            row.Stripe.color = office ? UiStyle.Copper : role == null ? UiStyle.Daub : UiStyle.Thatch;
            row.Here.gameObject.SetActive(_tile.HasValue);
            bool describe = role != null && !string.IsNullOrEmpty(role.Description);
            row.Description.gameObject.SetActive(describe);
            if (describe) row.Description.text = role.Description;

            string controls = _tile.HasValue ? HereLabel + ", " + EverywhereLabel : EverywhereLabel;
            _shown.Add(row.Label.text + " | " + row.Office.text + " | " + row.Emphasis.text + " | " + row.Held.text + " | " + controls);
        }

        private Row CreateRow()
        {
            var row = new Row();
            RectTransform root = UiStyle.CreateRect("Role", _list);
            UiStyle.AddVerticalStack(root.gameObject, 0f, 0f);
            row.Root = root.gameObject;

            RectTransform top = UiStyle.CreateRect("Top", root);
            UiStyle.AddHorizontalRun(top.gameObject, 0f, UiStyle.Padding);

            RectTransform stripe = UiStyle.CreateRect("Stripe", top);
            row.Stripe = UiStyle.AddFill(stripe.gameObject, UiStyle.Thatch);
            row.Stripe.raycastTarget = false;
            UiStyle.Size(stripe.gameObject, StripeWidth, ButtonHeight);

            row.Label = UiStyle.CreateText("Label", top, UiStyle.BodySize, UiStyle.Ink, FontStyles.Bold);
            UiStyle.Size(row.Label.gameObject, 170f, -1f);
            row.Emphasis = UiStyle.CreateText("Emphasis", top, UiStyle.SmallSize, UiStyle.MutedInk);
            UiStyle.Size(row.Emphasis.gameObject, -1f, -1f).flexibleWidth = 1f;
            row.Held = UiStyle.CreateText("Held", top, UiStyle.SmallSize, UiStyle.Ink);
            UiStyle.Size(row.Held.gameObject, 110f, -1f);

            row.Here = UiStyle.CreateButton("Here", top, UiStyle.Thatch, UiStyle.TimberDark, out TextMeshProUGUI here);
            here.text = HereLabel;
            here.fontSize = UiStyle.SmallSize;
            UiStyle.Size(row.Here.gameObject, HereWidth, ButtonHeight);
            UiLever.Tag(row.Here, Lever.ApplyRoleToSettlement);
            row.Here.onClick.AddListener(() =>
            {
                if (_tile.HasValue) Show(GodCommands.ApplyRoleToSettlement(_tile.Value, row.RoleDefName));
            });

            row.Everywhere = UiStyle.CreateButton("Everywhere", top, UiStyle.Plank, UiStyle.Plaster, out TextMeshProUGUI everywhere);
            everywhere.text = EverywhereLabel;
            everywhere.fontSize = UiStyle.SmallSize;
            UiStyle.Size(row.Everywhere.gameObject, EverywhereWidth, ButtonHeight);
            UiLever.Tag(row.Everywhere, Lever.ApplyRoleToCivilization);
            row.Everywhere.onClick.AddListener(() => Show(GodCommands.ApplyRoleToCivilization(row.RoleDefName)));

            row.Office = UiStyle.CreateText("Office", root, UiStyle.SmallSize, UiStyle.Copper, FontStyles.Italic);
            row.Description = UiStyle.CreateText("Description", root, UiStyle.SmallSize, UiStyle.MutedInk);
            return row;
        }

        private void Show(GodCommandResult result)
        {
            _feedbackRow.SetActive(true);
            _feedback.text = result.Reason;
            _feedback.color = result.Outcome == GodCommandOutcome.Done ? UiStyle.Ink : UiStyle.RefusalInk;
            if (!(result.Outcome == GodCommandOutcome.Done)) UiCues.Play(Audio.UiCue.Refuse);
            Render(_tile, RoleCatalogue.Roles(), _tile.HasValue ? GodViewSnapshot.CitizensOf(_tile.Value) : null);
        }

        /// <summary>Clicks Here (or, with <paramref name="everywhere"/>, Everywhere) on the row for
        /// <paramref name="roleDefName"/> (null: the No role row), as a player would. False when not on screen.</summary>
        public bool Click(string roleDefName, bool everywhere)
        {
            foreach (Row row in _rows)
            {
                if (!row.Root.activeSelf || row.RoleDefName != roleDefName) continue;
                Button button = everywhere ? row.Everywhere : row.Here;
                if (!button.gameObject.activeSelf) return false;
                button.onClick.Invoke();
                return true;
            }
            return false;
        }

        private sealed class Row
        {
            public GameObject Root;
            public Image Stripe;
            public TextMeshProUGUI Label;
            public TextMeshProUGUI Office;
            public TextMeshProUGUI Emphasis;
            public TextMeshProUGUI Held;
            public TextMeshProUGUI Description;
            public Button Here;
            public Button Everywhere;
            public string RoleDefName;
        }
    }
}
