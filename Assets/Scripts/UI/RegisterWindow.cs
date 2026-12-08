using SimWorld.God.View;
using UnityEngine;
using UnityEngine.UI;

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
        private Text _title;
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
            _title = UiStyle.CreateText("Title", header, UiStyle.TitleSize, UiStyle.HeaderInk, FontStyle.Bold);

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

        /// <summary>Opens <paramref name="tab"/>, or closes the window for <see cref="RegisterTab.None"/>.</summary>
        public void Show(RegisterTab tab)
        {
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
        }

        /// <summary>A tab clicked again closes the window; another tab switches to it.</summary>
        public void Toggle(RegisterTab tab) => Show(Open == tab ? RegisterTab.None : tab);

        public static string TitleFor(RegisterTab tab)
        {
            switch (tab)
            {
                case RegisterTab.Citizens: return "Citizens";
                case RegisterTab.Work: return "Work";
                case RegisterTab.Letters: return "Letters";
                case RegisterTab.Chronicle: return "Chronicle";
                case RegisterTab.Research: return "Research";
                case RegisterTab.Trade: return "Trade";
                case RegisterTab.Diplomacy: return "Diplomacy";
                case RegisterTab.Story: return "Story";
                case RegisterTab.Roles: return "Roles";
                case RegisterTab.Strike: return "Strike";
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
                    _letters.Render(snapshot.Letters, snapshot.PendingLetters);
                    break;
                case RegisterTab.Chronicle:
                    _chronicle.Render(snapshot.TicksGame);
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
