using System.Collections.Generic;
using SimWorld.God.View;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace SimWorldHost.UI
{
    /// <summary>Which register screen is open. <see cref="None"/>: the window is off screen.</summary>
    public enum RegisterTab
    {
        None,
        Citizens,
        Work,
        Letters,
        Chronicle,
        Research,
        Trade,
        Diplomacy,
        Story,
        Roles,
        Strike,
    }

    /// <summary>
    /// The settlement register: one window in the middle of the screen that shows whichever screen its tab
    /// row (<see cref="RegisterTabs"/>) has open, the people of the focused settlement first. One screen at a
    /// time, and only the open one is read: each is a fresh read of the seam on the shell's refresh, so a
    /// closed screen costs nothing.
    ///
    /// <para/>It is drawn over the right column while open (<see cref="UiShell"/> hides that column), as a
    /// wide table needs the room and a register is something the player opens, reads and closes.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RegisterWindow : MonoBehaviour
    {
        private TextMeshProUGUI _title;
        private RosterPanel _roster;
        private WorkPrioritiesPanel _work;
        private LettersPanel _letters;
        private ChroniclePanel _chronicle;
        private ResearchPanel _research;
        private TradePanel _trade;
        private DiplomacyPanel _diplomacy;
        private StorytellerPanel _story;
        private RolesPanel _roles;
        private StrikePanel _strike;

        public RegisterTab Open { get; private set; }

        public RosterPanel Roster => _roster;
        public WorkPrioritiesPanel Work => _work;
        public LettersPanel Letters => _letters;
        public ChroniclePanel Chronicle => _chronicle;
        public ResearchPanel Research => _research;
        public TradePanel Trade => _trade;
        public DiplomacyPanel Diplomacy => _diplomacy;
        public StorytellerPanel Story => _story;
        public RolesPanel Roles => _roles;
        public StrikePanel Strike => _strike;

        public string ShownTitle => _title != null && gameObject.activeSelf ? _title.text : null;

        private readonly List<(RegisterTab tab, Button button, Image fill, TextMeshProUGUI label)> _ledger =
            new List<(RegisterTab, Button, Image, TextMeshProUGUI)>();
        private readonly List<string> _shownLedger = new List<string>();
        private System.Action<RegisterTab> _select;

        /// <summary>The ledger tabs on the frame for the open page's group, as drawn; empty for a page alone.</summary>
        public IReadOnlyList<string> ShownLedgerTabs => _shownLedger;

        /// <summary>What a ledger tab does when clicked: the shell's switch, so the dock and the room follow.</summary>
        public void BindLedger(System.Action<RegisterTab> select) => _select = select;

        /// <summary>Clicks the ledger tab for <paramref name="tab"/>, as a player would. False when it is not on the frame.</summary>
        public bool ClickLedger(RegisterTab tab)
        {
            foreach ((RegisterTab which, Button button, Image _, TextMeshProUGUI _) in _ledger)
            {
                if (which != tab || !button.gameObject.activeSelf) continue;
                button.onClick.Invoke();
                return true;
            }
            return false;
        }

        /// <summary>The lever each ledger tab's screen reads through.</summary>
        public static Lever LeverFor(RegisterTab tab)
        {
            switch (tab)
            {
                case RegisterTab.Citizens: return Lever.ViewRoster;
                case RegisterTab.Roles: return Lever.ViewRoles;
                case RegisterTab.Diplomacy: return Lever.ViewDiplomacy;
                case RegisterTab.Trade: return Lever.ViewTrade;
                case RegisterTab.Strike: return Lever.ViewStrikes;
                case RegisterTab.Story: return Lever.ViewStoryteller;
                case RegisterTab.Work: return Lever.ViewWorkPriorities;
                case RegisterTab.Letters: return Lever.ViewLetters;
                case RegisterTab.Research: return Lever.ViewResearch;
                default: return Lever.ViewChronicle;
            }
        }

        /// <summary>Builds the frame and every screen, all hidden. Idempotent.</summary>
        public void Build()
        {
            if (_title != null) return;

            RectTransform inner = UiStyle.DecoratePanel(gameObject, UiStyle.PanelFill, fitContent: false);
            UiStyle.AddVerticalStack(inner.gameObject, 0f, 0f);

            RectTransform header = UiStyle.CreateRect("Header", inner);
            UiStyle.AddFill(header.gameObject, UiStyle.Trim);
            UiStyle.AddHorizontalRun(header.gameObject, UiStyle.Padding, 0f);
            UiStyle.Size(header.gameObject, -1f, 30f);
            _title = UiStyle.CreateText("Title", header, UiStyle.TitleSize, UiStyle.HeaderInk, FontStyles.Bold);
            UiStyle.Size(_title.gameObject, -1f, -1f).flexibleWidth = 1f;
            _title.textWrappingMode = TextWrappingModes.NoWrap;

            // Ledger tabs on the frame (B2 "Hearth"): the open page's siblings, the open one in the page's colour
            // so it reads as joined to the page under it.
            RectTransform ledger = UiStyle.CreateRect("Ledger", header);
            HorizontalLayoutGroup ledgerRun = UiStyle.AddHorizontalRun(ledger.gameObject, 0f, UiStyle.Spacing);
            ledgerRun.childAlignment = TextAnchor.LowerRight;
            UiStyle.Size(ledger.gameObject, -1f, 30f);
            foreach (RegisterTab tab in new[] { RegisterTab.Citizens, RegisterTab.Roles, RegisterTab.Diplomacy, RegisterTab.Trade, RegisterTab.Strike, RegisterTab.Chronicle, RegisterTab.Story })
            {
                Button button = UiStyle.CreateButton("Ledger_" + tab, ledger, new Color(1f, 1f, 1f, 0.08f), UiStyle.HeaderInk, out TextMeshProUGUI label);
                label.text = TitleFor(tab);
                label.fontSize = UiStyle.SmallSize;
                UiStyle.Size(button.gameObject, 104f, 26f);
                UiLever.Tag(button, LeverFor(tab));
                RegisterTab target = tab;
                button.onClick.AddListener(() => { if (Open != target) _select?.Invoke(target); });
                _ledger.Add((tab, button, (Image)button.targetGraphic, label));
            }

            // A close cross at the header's end, as the citizen sheet has: Escape closes the register too, but a
            // window with no visible way out reads as one you are stuck in (UX review, 2026-12-22).
            _close = UiStyle.CreateButton("Close", header, UiStyle.Plank, UiStyle.Plaster, out TextMeshProUGUI x);
            x.text = "x";
            UiGlyph.Set(_close, x, UiArt.Icon(UiArt.Actions, "Close"), UiStyle.Plaster, 6f);
            UiTip.Set(_close, CloseTip);
            UiStyle.Size(_close.gameObject, 26f, 24f);
            UiLever.Tag(_close, Lever.ViewChronicle);
            _close.onClick.AddListener(Close);

            RectTransform body = UiStyle.CreateRect("Body", inner);
            UiStyle.Size(body.gameObject, -1f, -1f).flexibleHeight = 1f;

            _roster = Screen<RosterPanel>("Roster", body);
            _roster.Build();
            _work = Screen<WorkPrioritiesPanel>("Work", body);
            _work.Build();
            _letters = Screen<LettersPanel>("Letters", body);
            _letters.Build();
            _chronicle = Screen<ChroniclePanel>("Chronicle", body);
            _chronicle.Build();
            _research = Screen<ResearchPanel>("Research", body);
            _research.Build();
            _trade = Screen<TradePanel>("Trade", body);
            _trade.Build();
            _diplomacy = Screen<DiplomacyPanel>("Diplomacy", body);
            _diplomacy.Build();
            _story = Screen<StorytellerPanel>("Story", body);
            _story.Build();
            _roles = Screen<RolesPanel>("Roles", body);
            _roles.Build();
            _strike = Screen<StrikePanel>("Strike", body);
            _strike.Build();

            Show(RegisterTab.None);
        }

        private static T Screen<T>(string name, Transform body) where T : Component
        {
            RectTransform rect = UiStyle.CreateRect(name, body);
            UiStyle.Stretch(rect, 0f);
            return rect.gameObject.AddComponent<T>();
        }

        private Button _close;

        /// <summary>The close cross's hover.</summary>
        public static string CloseTip => Strings.Get("register.closeTip");

        /// <summary>
        /// Closes the window as Escape does: through the shell's tab switch (<see cref="BindLedger"/>), clicking the
        /// open tab again, so the dock and the room follow; straight to <see cref="RegisterTab.None"/> when no shell
        /// is bound.
        /// </summary>
        public void Close()
        {
            if (Open == RegisterTab.None) return;
            if (_select != null) _select(Open);
            else Show(RegisterTab.None);
        }

        /// <summary>Clicks the close cross, as a player would. False when the window is closed.</summary>
        public bool ClickClose()
        {
            if (_close == null || !gameObject.activeSelf) return false;
            _close.onClick.Invoke();
            return true;
        }

        /// <summary>Opens <paramref name="tab"/>, or closes the window for <see cref="RegisterTab.None"/>.</summary>
        public void Show(RegisterTab tab)
        {
            if (tab != RegisterTab.Letters) _letters.FirstPage();
            if (tab != RegisterTab.Chronicle) _chronicle.FirstPage();
            // An answer to a press on a page that is left is stale by the time the page is seen again.
            if (tab != RegisterTab.Letters) _letters.ClearAnswer();
            if (tab != RegisterTab.Research) _research.ClearAnswer();
            if (tab != RegisterTab.Work) _work.ClearAnswer();
            if (tab != RegisterTab.Story) _story.ClearAnswer();
            Open = tab;
            gameObject.SetActive(tab != RegisterTab.None);
            _roster.gameObject.SetActive(tab == RegisterTab.Citizens);
            _work.gameObject.SetActive(tab == RegisterTab.Work);
            _letters.gameObject.SetActive(tab == RegisterTab.Letters);
            _chronicle.gameObject.SetActive(tab == RegisterTab.Chronicle);
            _research.gameObject.SetActive(tab == RegisterTab.Research);
            _trade.gameObject.SetActive(tab == RegisterTab.Trade);
            _diplomacy.gameObject.SetActive(tab == RegisterTab.Diplomacy);
            _story.gameObject.SetActive(tab == RegisterTab.Story);
            _roles.gameObject.SetActive(tab == RegisterTab.Roles);
            _strike.gameObject.SetActive(tab == RegisterTab.Strike);
            _title.text = TitleFor(tab);
            // The cross does what clicking the open tab again does, so it carries that tab's lever.
            if (tab != RegisterTab.None) UiLever.Tag(_close, LeverFor(tab));

            _shownLedger.Clear();
            RegisterTab[] group = RegisterTabs.GroupOf(tab);
            foreach ((RegisterTab which, Button button, Image fill, TextMeshProUGUI label) in _ledger)
            {
                bool on = group.Length > 1 && System.Array.IndexOf(group, which) >= 0;
                button.gameObject.SetActive(on);
                if (!on) continue;
                bool open = which == tab;
                fill.color = open ? UiStyle.Plaster : new Color(1f, 1f, 1f, 0.08f);
                label.color = open ? UiStyle.TimberDark : UiStyle.HeaderInk;
                _shownLedger.Add(label.text);
            }
        }

        /// <summary>A tab clicked again closes the window; another tab switches to it.</summary>
        public void Toggle(RegisterTab tab) => Show(Open == tab ? RegisterTab.None : tab);

        public static string TitleFor(RegisterTab tab)
        {
            switch (tab)
            {
                case RegisterTab.Citizens: return "People";
                case RegisterTab.Work: return "Work";
                case RegisterTab.Letters: return "Letters";
                case RegisterTab.Chronicle: return "Chronicle";
                case RegisterTab.Research: return "Research";
                case RegisterTab.Trade: return "Trade";
                case RegisterTab.Diplomacy: return "Diplomacy";
                case RegisterTab.Story: return "Storyteller";
                case RegisterTab.Roles: return "Roles";
                case RegisterTab.Strike: return "Strikes";
                default: return "";
            }
        }

        /// <summary>Draws the open screen from the seam. Nothing is read for a closed window.</summary>
        public void Render(GodViewSnapshot snapshot)
        {
            Build();
            if (Open == RegisterTab.None) return;

            int? tile = snapshot.ContentLoaded ? snapshot.FocusedSettlementTile : null;
            switch (Open)
            {
                case RegisterTab.Citizens:
                    _roster.Render(tile.HasValue ? GodViewSnapshot.CitizensOf(tile.Value) : null);
                    break;
                case RegisterTab.Work:
                    _work.Render(tile, tile.HasValue ? GodViewSnapshot.WorkPrioritiesOf(tile.Value) : null, snapshot.Edicts);
                    break;
                case RegisterTab.Letters:
                    _letters.Render(snapshot.Letters, snapshot.PendingLetters, snapshot.Civilizations);
                    break;
                case RegisterTab.Chronicle:
                    _chronicle.Render(snapshot.TicksGame, snapshot.Losses, SettlementStatusBar.FindFocused(snapshot)?.NutritionPerDay ?? 0f);
                    break;
                case RegisterTab.Research:
                    _research.Render(snapshot.Research);
                    break;
                case RegisterTab.Trade:
                    _trade.Render(snapshot.VisitingTraders);
                    break;
                case RegisterTab.Diplomacy:
                    _diplomacy.Render(snapshot.Civilizations, GodViewSnapshot.CurrentIdeology(), TreatyCatalogue.Treaties());
                    break;
                case RegisterTab.Story:
                    _story.Render(snapshot.Storyteller);
                    break;
                case RegisterTab.Roles:
                    _roles.Render(tile, RoleCatalogue.Roles(), tile.HasValue ? GodViewSnapshot.CitizensOf(tile.Value) : null);
                    break;
                case RegisterTab.Strike:
                    _strike.Render(snapshot.StrikeOptions, snapshot.StrikesUnderway, snapshot.TicksGame);
                    break;
            }
        }
    }
}
