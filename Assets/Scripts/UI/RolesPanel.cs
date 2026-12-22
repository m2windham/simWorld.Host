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
    /// <para/>Under the list, who holds what: a count per role and each listed citizen's role, one per line, from the
    /// roster. With no settlement open there is no "Here" (no tile to name) and no roster to read.
    ///
    /// <para/><b>The buttons say whom they reach, and ask twice</b> (<see cref="UiConfirm"/>). "Here" and "Everywhere"
    /// read as places to look, not as a role for every working person at once, which is what they are; the old roles
    /// are not kept anywhere to go back to. So the face is "Give to all 12 here" and "Give to all in every settlement",
    /// and the first press turns it to a confirm.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RolesPanel : MonoBehaviour
    {
        private const float ButtonHeight = 26f;
        private const float HereWidth = 160f;
        private const float EverywhereWidth = 240f;
        private const float StripeWidth = 4f;

        public const string EverywhereLabel = "Give to all in every settlement";
        public const string ClearEverywhereLabel = "Clear for all in every settlement";
        public const string NoRoleLabel = "No role";
        public const string NoSettlement = "No settlement is open.";

        private readonly List<Row> _rows = new List<Row>();
        private readonly List<string> _shown = new List<string>();
        private RectTransform _list;
        private TextMeshProUGUI _holders;
        private GameObject _feedbackRow;
        private TextMeshProUGUI _feedback;
        private float _answerAt;
        private int? _tile;
        private int _listed;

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

        /// <summary>"office role (Chief)": the office by its content label (<see cref="DefLabels.LabelOf"/>), never its
        /// defName; empty for an ordinary role.</summary>
        public static string OfficeText(RoleOption role) =>
            role.OfficeDefName == null ? "" : "office role (" + DefLabels.LabelOf(role.OfficeDefName) + ")";

        /// <summary>"Give to all 12 here"; for the No role row (<paramref name="clears"/>), "Clear for all 12 here".
        /// The count is everyone listed in the open settlement: the core skips children too young to work and anyone
        /// whose role is their seat (<see cref="HereTip"/> says so).</summary>
        public static string HereLabel(int listed, bool clears) =>
            (clears ? "Clear for all " : "Give to all ") + listed.ToString(CultureInfo.InvariantCulture) + " here";

        /// <summary>The Everywhere button's face.</summary>
        public static string EverywhereText(bool clears) => clears ? ClearEverywhereLabel : EverywhereLabel;

        /// <summary>The faces after the first press.</summary>
        public static string HereConfirm(int listed) => UiConfirm.ConfirmText("all " + listed.ToString(CultureInfo.InvariantCulture) + " here");

        public static readonly string EverywhereConfirm = UiConfirm.ConfirmText("every settlement");

        /// <summary>The hovers on the two buttons: who it reaches and that it replaces what each had.</summary>
        public static string HereTip(string role, bool clears) =>
            (clears ? "Takes the role from everyone who works here" : "Gives " + role + " to everyone who works here")
            + ", in place of the role each has now. Office holders keep theirs; children too young to work are left out. Asks twice.";

        public static string EverywhereTip(string role, bool clears) =>
            (clears ? "Takes the role from everyone who works, in every settlement" : "Gives " + role + " to everyone who works, in every settlement")
            + ", in place of the role each has now. Office holders keep theirs. Asks twice.";

        /// <summary>How many listed citizens hold <paramref name="roleDefName"/> (null: none).</summary>
        public static int HeldBy(string roleDefName, SettlementRoster roster)
        {
            if (roster == null) return 0;
            int n = 0;
            foreach (CitizenLine c in roster.Citizens) if (c.RoleDefName == roleDefName) n++;
            return n;
        }

        /// <summary>"Who holds what:" then "Ada: Hunter", "Bo: no role", one person per line in the roster's order, or
        /// that no settlement is open. One run-on line of twenty names could not be scanned for a person.</summary>
        public static string HoldersText(SettlementRoster roster, IReadOnlyList<RoleOption> roles)
        {
            if (roster == null) return NoSettlement;
            if (roster.Citizens.Count == 0) return "Nobody is listed in this settlement.";
            var sb = new StringBuilder("Who holds what:");
            for (int i = 0; i < roster.Citizens.Count; i++)
                sb.Append('\n').Append(roster.Citizens[i].Name).Append(": ").Append(RoleLabel(roster.Citizens[i].RoleDefName, roles));
            return sb.ToString();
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
            _listed = roster != null ? roster.Citizens.Count : 0;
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

            bool clears = role == null;
            string label = role != null ? role.Label : NoRoleLabel;
            string here = HereLabel(_listed, clears);
            string everywhere = EverywhereText(clears);
            // The subject is the role and, for Here, the settlement and its head count: a confirm armed for twelve
            // in one town does not go to fourteen in another.
            row.HereConfirm.Describe(row.RoleDefName + "@" + _tile + ":" + _listed, here, HereConfirm(_listed));
            row.EverywhereConfirm.Describe(row.RoleDefName, everywhere, EverywhereConfirm);
            UiTip.Set(row.Here, HereTip(label, clears));
            UiTip.Set(row.Everywhere, EverywhereTip(label, clears));

            string controls = _tile.HasValue ? here + ", " + everywhere : everywhere;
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
            here.fontSize = UiStyle.SmallSize;
            UiStyle.Size(row.Here.gameObject, HereWidth, ButtonHeight);
            UiLever.Tag(row.Here, Lever.ApplyRoleToSettlement);
            row.HereConfirm = UiConfirm.Attach(row.Here, here, () =>
            {
                if (_tile.HasValue) Show(GodCommands.ApplyRoleToSettlement(_tile.Value, row.RoleDefName));
            });

            row.Everywhere = UiStyle.CreateButton("Everywhere", top, UiStyle.Plank, UiStyle.Plaster, out TextMeshProUGUI everywhere);
            everywhere.fontSize = UiStyle.SmallSize;
            UiStyle.Size(row.Everywhere.gameObject, EverywhereWidth, ButtonHeight);
            UiLever.Tag(row.Everywhere, Lever.ApplyRoleToCivilization);
            row.EverywhereConfirm = UiConfirm.Attach(row.Everywhere, everywhere, () => Show(GodCommands.ApplyRoleToCivilization(row.RoleDefName)));

            row.Office = UiStyle.CreateText("Office", root, UiStyle.SmallSize, UiStyle.Copper, FontStyles.Italic);
            row.Description = UiStyle.CreateText("Description", root, UiStyle.SmallSize, UiStyle.MutedInk);
            return row;
        }

        private void Show(GodCommandResult result)
        {
            _feedbackRow.SetActive(true);
            _feedback.text = result.Reason;
            _feedback.color = result.Outcome == GodCommandOutcome.Done ? UiStyle.Ink : UiStyle.RefusalInk;
            _answerAt = Time.unscaledTime;
            if (!(result.Outcome == GodCommandOutcome.Done)) UiCues.Play(Audio.UiCue.Refuse);
            Render(_tile, RoleCatalogue.Roles(), _tile.HasValue ? GodViewSnapshot.CitizensOf(_tile.Value) : null);
        }

        // The answer to the last press goes after a few seconds and when the page is hidden (UiAnswerLine).
        private void Update()
        {
            if (_feedbackRow != null && _feedbackRow.activeSelf && UiAnswerLine.Expired(_answerAt, Time.unscaledTime))
                _feedbackRow.SetActive(false);
        }

        private void OnDisable()
        {
            if (_feedbackRow != null) _feedbackRow.SetActive(false);
        }

        /// <summary>Clicks Here (or, with <paramref name="everywhere"/>, Everywhere) on the row for
        /// <paramref name="roleDefName"/> (null: the No role row) and confirms, as a player who means it would. False
        /// when not on screen.</summary>
        public bool Click(string roleDefName, bool everywhere)
        {
            foreach (Row row in _rows)
            {
                if (!row.Root.activeSelf || row.RoleDefName != roleDefName) continue;
                Button button = everywhere ? row.Everywhere : row.Here;
                if (!button.gameObject.activeSelf) return false;
                (everywhere ? row.EverywhereConfirm : row.HereConfirm).PressAndConfirm();
                return true;
            }
            return false;
        }

        /// <summary>The face of Here (or Everywhere) on the row for <paramref name="roleDefName"/> after one press, as
        /// the EventSystem would make it; null when not on screen.</summary>
        public string PressOnce(string roleDefName, bool everywhere)
        {
            foreach (Row row in _rows)
            {
                if (!row.Root.activeSelf || row.RoleDefName != roleDefName) continue;
                Button button = everywhere ? row.Everywhere : row.Here;
                if (!button.gameObject.activeSelf) return null;
                button.onClick.Invoke();
                return (everywhere ? row.EverywhereConfirm : row.HereConfirm).ShownLabel;
            }
            return null;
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
            public UiConfirm HereConfirm;
            public UiConfirm EverywhereConfirm;
            public string RoleDefName;
        }
    }
}
