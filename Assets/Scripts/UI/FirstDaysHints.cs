using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace SimWorldHost.UI
{
    /// <summary>The first-days hints, in the order they are listed in the menu's tip. Each is a bit in
    /// <see cref="HostOptions.HintsSeen"/>.</summary>
    public enum Hint
    {
        Stockpile,
        Field,
        Build,
        ResearchPick,
        Letter,
        Trader,
    }

    /// <summary>
    /// A short hint for the calm first days of a game (decided 2026-12-07: the opening stays soft so the player can
    /// learn): one small card above the dock, shown once per player when its moment comes. The moments are the
    /// player's first stockpile, first field and first blueprint (counted by the build panel), the first research
    /// pick waiting, the first letter of a game and the first caravan. A hint never pauses the game. "Got it" closes
    /// it; "Hints off" closes it and turns them all off (<see cref="HostOptions.Hints"/>, also in the game menu). Which
    /// have been seen is kept per user (<see cref="HostOptions.HintsSeen"/>), like the first-steps guide: a hint
    /// teaches the player, not the save.
    /// </summary>
    public sealed class FirstDaysHints : MonoBehaviour
    {
        public const float Width = 420f;
        private const float ButtonHeight = 24f;

        /// <summary>What the shell sees at a refresh, for the hints' moments.</summary>
        public struct State
        {
            public int StockpilesMarked;
            public int FieldsMarked;
            public int BlueprintsPlaced;
            public bool ResearchPickWaiting;
            public int Letters;
            public bool TraderHere;
        }

        /// <summary>Each hint's line. The words name only what the HUD shows and the game does.</summary>
        public static string Text(Hint hint) => hint switch
        {
            Hint.Stockpile => "Stockpile marked. Your people carry loose goods into it when they have a free hand. "
                + "Next, food: Build, then Zones, to mark a growing field.",
            Hint.Field => "Field marked. Growers sow it, tend it and bring in the harvest. Food, top left, says how many "
                + "days the stores would last.",
            Hint.Build => "Blueprint placed. Haulers bring its materials and a builder raises it, when they have a free "
                + "hand.",
            Hint.ResearchPick => "A research is done and the scholars have begun the next. The card at the top says how long "
                + "you have to change course; after that their choice stands.",
            Hint.Letter => "A letter has come. Letters, in the dock, keeps them. A question waits on the card at the top "
                + "until you answer it.",
            Hint.Trader => "A caravan is at your settlement. Meet the trader from the card at the top to buy, sell or "
                + "gift before they move on.",
            _ => string.Empty,
        };

        /// <summary>The hint whose moment <paramref name="state"/> has reached and that has not been seen, first in
        /// <see cref="Hint"/> order; null for none. <paramref name="lettersAtStart"/> is the game's letter count at its
        /// first read, so the letters a save already holds are not news.</summary>
        public static Hint? Due(State state, int seen, int lettersAtStart)
        {
            for (int i = 0; i <= (int)Hint.Trader; i++)
            {
                var hint = (Hint)i;
                if ((seen & (1 << i)) != 0) continue;
                bool due = hint switch
                {
                    Hint.Stockpile => state.StockpilesMarked > 0,
                    Hint.Field => state.FieldsMarked > 0,
                    Hint.Build => state.BlueprintsPlaced > 0,
                    Hint.ResearchPick => state.ResearchPickWaiting,
                    Hint.Letter => lettersAtStart >= 0 && state.Letters > lettersAtStart,
                    Hint.Trader => state.TraderHere,
                    _ => false,
                };
                if (due) return hint;
            }
            return null;
        }

        private TextMeshProUGUI _kicker;
        private TextMeshProUGUI _text;
        private Hint? _showing;
        private int _lettersAtStart = -1;

        /// <summary>The hint on the card, or null.</summary>
        public Hint? Showing => gameObject.activeSelf ? _showing : null;

        /// <summary>The card's line as drawn, or null while hidden.</summary>
        public string ShownText => gameObject.activeSelf && _text != null ? _text.text : null;

        public void Build()
        {
            if (_text != null) return;
            UiStyle.DecorateCard(gameObject, fitContent: true);
            var stack = GetComponent<VerticalLayoutGroup>();
            int pad = Mathf.RoundToInt(UiStyle.Padding * 1.5f);
            stack.padding = new RectOffset(pad, pad, Mathf.RoundToInt(UiStyle.Padding), Mathf.RoundToInt(UiStyle.Padding));

            _kicker = UiStyle.CreateText("Kicker", transform, UiStyle.SmallSize, UiStyle.AccentInk, FontStyles.Bold | FontStyles.UpperCase);
            _kicker.characterSpacing = 4f;
            _kicker.text = "First days  ·  hint";
            _text = UiStyle.CreateText("Text", transform, UiStyle.SmallSize, UiStyle.CardInk);

            RectTransform row = UiStyle.CreateRect("Actions", transform);
            HorizontalLayoutGroup run = UiStyle.AddHorizontalRun(row.gameObject, 0f, UiStyle.Spacing);
            run.childForceExpandWidth = false;
            run.childAlignment = TextAnchor.MiddleRight;
            UiStyle.Size(row.gameObject, -1f, ButtonHeight);
            UiStyle.Size(UiStyle.CreateRect("Gap", row).gameObject, -1f, -1f).flexibleWidth = 1f;
            Button off = UiStyle.CreateButton("Off", row, new Color(1f, 1f, 1f, 0.10f), UiStyle.CardInk, out TextMeshProUGUI offLabel);
            offLabel.text = "Hints off";
            offLabel.fontSize = UiStyle.SmallSize;
            UiStyle.Size(off.gameObject, 84f, ButtonHeight);
            UiLever.Tag(off, Lever.SetHints);
            UiTip.Set(off, "No more hints. The game menu turns them back on.");
            off.onClick.AddListener(TurnOff);
            Button ok = UiStyle.CreateButton("GotIt", row, UiStyle.Accent, UiStyle.TimberDark, out TextMeshProUGUI okLabel);
            okLabel.text = "Got it";
            okLabel.fontSize = UiStyle.SmallSize;
            UiStyle.Size(ok.gameObject, 84f, ButtonHeight);
            UiLever.Tag(ok, Lever.DismissHint);
            ok.onClick.AddListener(Dismiss);
            gameObject.SetActive(false);
        }

        /// <summary>
        /// Shows the next due hint while <paramref name="room"/> (the map in view, nothing standing where the card does),
        /// or keeps the one showing. A hint is marked seen as it is shown, so it comes once. The first call of a game
        /// takes its letter count as the baseline. Hidden, with nothing lost, while there is no room.
        /// </summary>
        public void Render(State state, bool room)
        {
            Build();
            if (_lettersAtStart < 0) _lettersAtStart = state.Letters;
            if (!HostOptions.Hints) { Hide(); return; }
            if (_showing == null)
            {
                Hint? due = Due(state, HostOptions.HintsSeen, _lettersAtStart);
                if (due.HasValue && room)
                {
                    _showing = due;
                    HostOptions.HintsSeen |= 1 << (int)due.Value;
                    _text.text = Text(due.Value);
                }
            }
            bool show = _showing != null && room;
            if (gameObject.activeSelf != show) gameObject.SetActive(show);
        }

        /// <summary>Got it: the card closes; the next hint comes at its own moment.</summary>
        public void Dismiss()
        {
            _showing = null;
            Hide();
        }

        /// <summary>Hints off: closes the card and turns every hint off.</summary>
        public void TurnOff()
        {
            HostOptions.Hints = false;
            Dismiss();
        }

        /// <summary>Another game: its first read is the letters' baseline again. What was shown stays seen.</summary>
        public void Forget()
        {
            _lettersAtStart = -1;
            _showing = null;
            Hide();
        }

        private void Hide()
        {
            if (gameObject.activeSelf) gameObject.SetActive(false);
        }
    }
}
