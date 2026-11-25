using System.Collections.Generic;
using System.Globalization;
using SimWorld.God.View;
using UnityEngine;
using UnityEngine.UI;

namespace SimWorldHost.UI
{
    /// <summary>What kind of decision is waiting, and so which register screen answers it.</summary>
    public enum DecisionKind
    {
        /// <summary>A letter that asks a question (<see cref="GodViewSnapshot.PendingLetters"/>).</summary>
        Letter,

        /// <summary>A caravan at one of our settlements (<see cref="GodViewSnapshot.VisitingTraders"/>).</summary>
        Trader,

        /// <summary>A civilization a treaty can now be signed with (<see cref="TreatyOfferView.CanSign"/>).</summary>
        Treaty,
    }

    /// <summary>One decision waiting for the player: a stable key, what to call it, and its kind.</summary>
    public readonly struct Decision
    {
        public Decision(DecisionKind kind, string key, string label)
        {
            Kind = kind;
            Key = key;
            Label = label;
        }

        public DecisionKind Kind { get; }
        public string Key { get; }
        public string Label { get; }

        /// <summary>The register screen where it is answered.</summary>
        public RegisterTab Tab => Kind switch
        {
            DecisionKind.Letter => RegisterTab.Letters,
            DecisionKind.Trader => RegisterTab.Trade,
            _ => RegisterTab.Diplomacy,
        };
    }

    /// <summary>
    /// Which decisions are waiting, and which of them have just arrived (UX plan 2.1, 2.4, 5.4). The first read
    /// of a game (a new game, a load) is its baseline: what is already there waits, but has not "arrived", so
    /// it neither pauses nor opens anything. A question letter waits until it is answered and a trader until
    /// they leave. A treaty offer is news only when it becomes signable, and stops waiting once the player has
    /// looked at Diplomacy; a civilization already open to a treaty at the baseline is not news at all.
    /// </summary>
    public sealed class DecisionWatch
    {
        private const string TreatyPrefix = "treaty:";

        private HashSet<string> _known;
        private readonly HashSet<string> _seen = new HashSet<string>();
        private readonly HashSet<string> _now = new HashSet<string>();
        private readonly List<Decision> _pending = new List<Decision>();
        private readonly System.Predicate<string> _gone;

        public DecisionWatch() => _gone = key => !_now.Contains(key) && !key.StartsWith(TreatyPrefix, System.StringComparison.Ordinal);

        /// <summary>Every decision waiting now, in <see cref="Collect"/>'s order.</summary>
        public IReadOnlyList<Decision> Pending => _pending;

        /// <summary>The decisions <paramref name="snapshot"/> holds: question letters, then traders, then
        /// civilizations with a treaty ready to sign.</summary>
        public static void Collect(GodViewSnapshot snapshot, List<Decision> into)
        {
            into.Clear();
            foreach (PendingLetterView p in snapshot.PendingLetters)
            {
                if (p.Choices.Count > 0) into.Add(new Decision(DecisionKind.Letter, "letter:" + p.LetterID, p.Label));
            }
            foreach (VisitingTraderView t in snapshot.VisitingTraders)
            {
                into.Add(new Decision(DecisionKind.Trader,
                    "trader:" + t.SettlementTile.ToString(CultureInfo.InvariantCulture) + ":" + t.ArrivalTick.ToString(CultureInfo.InvariantCulture),
                    TraderLabel(t.TraderKindLabel, t.SettlementName)));
            }
            foreach (FactionRelationView c in snapshot.Civilizations)
            {
                if (c.Defeated) continue;
                foreach (TreatyOfferView o in c.TreatyOffers)
                {
                    if (!o.CanSign) continue;
                    into.Add(new Decision(DecisionKind.Treaty, TreatyPrefix + c.CivilizationId, TreatyLabel(c.Name)));
                    break;
                }
            }
        }

        public static string TraderLabel(string kind, string settlement) =>
            (string.IsNullOrEmpty(kind) ? "A trader" : char.ToUpperInvariant(kind[0]) + kind.Substring(1)) + " at " + settlement;

        public static string TreatyLabel(string civilization) => civilization + " would sign a treaty";

        /// <summary>The chip's text, or null with nothing waiting.</summary>
        public static string ChipText(int count) =>
            count <= 0 ? null : "Waiting for you (" + count.ToString(CultureInfo.InvariantCulture) + ")";

        /// <summary>The pause rule: an arrival pauses a running game when the player has the option on.</summary>
        public static bool ShouldPause(bool option, bool paused, int arrivals) => option && !paused && arrivals > 0;

        /// <summary>
        /// Takes <paramref name="current"/> (from <see cref="Collect"/>) as what is there now. Fills
        /// <paramref name="arrived"/> with what was not there at the last read; nothing on the baseline read.
        /// </summary>
        public void Read(IReadOnlyList<Decision> current, List<Decision> arrived)
        {
            arrived.Clear();
            bool baseline = _known == null;
            _known ??= new HashSet<string>();
            _now.Clear();
            foreach (Decision d in current)
            {
                _now.Add(d.Key);
                if (!_known.Add(d.Key)) continue;
                if (!baseline) arrived.Add(d);
                else if (d.Kind == DecisionKind.Treaty) _seen.Add(d.Key);
            }
            // Letters and traders never come back under the same key; a treaty offer counts once a game.
            _known.RemoveWhere(_gone);

            _pending.Clear();
            foreach (Decision d in current) if (!_seen.Contains(d.Key)) _pending.Add(d);
        }

        /// <summary>The player is looking at <paramref name="open"/>: a treaty offer shown there has been seen.</summary>
        public void Acknowledge(RegisterTab open)
        {
            if (open != RegisterTab.Diplomacy) return;
            for (int i = _pending.Count - 1; i >= 0; i--)
            {
                if (_pending[i].Kind != DecisionKind.Treaty) continue;
                _seen.Add(_pending[i].Key);
                _pending.RemoveAt(i);
            }
        }

        /// <summary>Another game: the next read is its baseline.</summary>
        public void Forget()
        {
            _known = null;
            _seen.Clear();
            _pending.Clear();
        }
    }

    /// <summary>
    /// "Waiting for you (2)" at the head of the alerts strip while any decision waits (<see cref="DecisionWatch"/>).
    /// The button opens the first one's screen. Hidden with nothing waiting; the shell moves the alerts along
    /// while it shows.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DecisionChip : MonoBehaviour
    {
        public const float Width = 190f;

        private Button _button;
        private Text _label;
        private System.Action<RegisterTab> _open;
        private RegisterTab _first;

        public string ShownChip => gameObject.activeSelf && _label != null ? _label.text : null;

        public void Bind(System.Action<RegisterTab> open) => _open = open;

        public void Build()
        {
            if (_button != null) return;
            _button = UiStyle.CreateButton("Waiting", transform, UiStyle.Copper, UiStyle.Plaster, out _label);
            UiStyle.Stretch((RectTransform)_button.transform, 0f);
            _label.fontStyle = FontStyle.Bold;
            _label.fontSize = UiStyle.SmallSize;
            UiLever.Tag(_button, Lever.ShowDecision);
            _button.onClick.AddListener(Open);
            gameObject.SetActive(false);
        }

        /// <summary>Opens the first waiting decision's screen, as the button does.</summary>
        public void Open() => _open?.Invoke(_first);

        /// <summary>Shows the count of <paramref name="pending"/>. True when that changed whether it shows.</summary>
        public bool Render(IReadOnlyList<Decision> pending)
        {
            Build();
            string chip = DecisionWatch.ChipText(pending.Count);
            bool was = gameObject.activeSelf;
            gameObject.SetActive(chip != null);
            if (chip != null)
            {
                _first = pending[0].Tab;
                if (_label.text != chip) _label.text = chip;
            }
            return was != gameObject.activeSelf;
        }
    }
}
