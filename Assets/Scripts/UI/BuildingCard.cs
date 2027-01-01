using System.Collections.Generic;
using SimWorld.Map;
using SimWorld.Map.View;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SimWorldHost.UI
{
    /// <summary>
    /// The top of the inspector when the selected cell is a public building (<see cref="BuildingRole.Public"/>): what
    /// kind of building it is, the age its plan comes from, whether it is finished, and, while it is being renewed, what
    /// replaces it or what it replaces. An icon and a word or two per row; the rest on hover. The inspector's title
    /// already names the building (the core's label), so the card does not repeat it.
    ///
    /// <para/>It reads the inspector's own click-time <see cref="SettlementBuildings"/> read, so no second capture and no
    /// input of its own: <see cref="CellInspector"/> builds it under its header and hands it each render.
    /// </summary>
    public sealed class BuildingCard : MonoBehaviour
    {
        /// <summary>Where the family marks live: <c>Icons/Buildings/&lt;Family&gt;</c>, and <c>Renewal</c>.</summary>
        public const string IconFolder = "Buildings";

        private const float IconSize = 18f;

        private Row _family;
        private Row _era;
        private Row _state;
        private Row _renewal;

        /// <summary>The words on the rows last shown, for tests: family, era, state, renewal (empty when hidden).</summary>
        public IReadOnlyList<string> Shown => new[]
        {
            _family?.Text.text ?? "", _era?.Text.text ?? "", _state?.Text.text ?? "",
            _renewal != null && _renewal.Root.gameObject.activeSelf ? _renewal.Text.text : "",
        };

        private sealed class Row
        {
            public RectTransform Root;
            public Image Icon;
            public TextMeshProUGUI Text;
        }

        /// <summary>Builds the card inside this GameObject's rect. Idempotent.</summary>
        public void Build()
        {
            if (_family != null) return;
            UiStyle.AddVerticalStack(gameObject, UiStyle.Padding, 2f);
            _family = NewRow("Family");
            _era = NewRow("Era");
            _state = NewRow("State");
            _renewal = NewRow("Renewal");
        }

        private Row NewRow(string name)
        {
            RectTransform root = UiStyle.CreateRect(name, transform);
            UiStyle.AddHorizontalRun(root.gameObject, 0f, 6f);
            RectTransform iconRect = UiStyle.CreateRect("Icon", root);
            Image icon = iconRect.gameObject.AddComponent<Image>();
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            UiStyle.Size(iconRect.gameObject, IconSize, IconSize);
            TextMeshProUGUI text = UiStyle.CreateText("Text", root, UiStyle.SmallSize, UiStyle.Ink);
            return new Row { Root = root, Icon = icon, Text = text };
        }

        /// <summary>Shows the public building holding (<paramref name="x"/>, <paramref name="z"/>) in
        /// <paramref name="buildings"/>, or hides the card when there is none.</summary>
        public void Render(SettlementBuildings buildings, int x, int z)
        {
            Build();
            BuildingView b = buildings != null && buildings.HasMap ? buildings.BuildingAt(new IntVec3(x, 0, z)) : null;
            bool show = b != null && b.Role == BuildingRole.Public;
            gameObject.SetActive(show);
            if (!show) return;

            Set(_family, UiArt.Icon(IconFolder, b.Family), UiStyle.Ink, BuildingTerms.FamilyWords(b.Family), BuildingTerms.FamilyTip(b.Family));
            Set(_era, UiArt.Icon(UiArt.Eras, b.EraDefName), Color.white, BuildingTerms.EraWords(b.EraDefName), BuildingTerms.EraTip(b.EraDefName));
            Set(_state, UiArt.Icon(UiArt.Actions, b.IsComplete ? "Check" : "Pending"), b.IsComplete ? UiStyle.GoodInk : UiStyle.MutedInk,
                BuildingTerms.StateWords(b.IsComplete), BuildingTerms.StateTip(b.IsComplete));

            string renewal = BuildingTerms.RenewalWords(LabelOf(buildings, b.ReplacedByPlanId), b.ReplacedByPlanId.HasValue,
                LabelOf(buildings, b.ReplacesPlanId), b.ReplacesPlanId.HasValue);
            _renewal.Root.gameObject.SetActive(renewal != null);
            if (renewal != null)
                Set(_renewal, UiArt.Icon(IconFolder, "Renewal"), UiStyle.Ink, renewal, BuildingTerms.RenewalTip(b.ReplacedByPlanId.HasValue));
        }

        private static void Set(Row row, Sprite icon, Color ink, string words, string tip)
        {
            UiPage.SetIcon(row.Icon, icon, ink);
            row.Icon.gameObject.SetActive(icon != null);
            row.Text.text = words;
            UiTip.Set(row.Root, tip);
        }

        /// <summary>The label of the public building with <paramref name="planId"/>, or null.</summary>
        private static string LabelOf(SettlementBuildings buildings, int? planId)
        {
            if (!planId.HasValue) return null;
            IReadOnlyList<BuildingView> list = buildings.Buildings;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].Role == BuildingRole.Public && list[i].PlanId == planId) return list[i].Label;
            }
            return null;
        }
    }
}
