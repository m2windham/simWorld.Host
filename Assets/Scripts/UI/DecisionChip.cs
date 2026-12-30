using System.Collections.Generic;
using System.Globalization;
using SimWorld.God.View;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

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

        /// <summary>The next research to pick (<see cref="ResearchOverview.AwaitingResearchPick"/>): answered on the
        /// research notice, not a register screen.</summary>
        Research,

        /// <summary>The new era's civic path (<see cref="EraPathView.AwaitingChoice"/>): answered on the era path page,
        /// not a register screen.</summary>
        EraPath,
    }

    /// <summary>One decision waiting for the player: a stable key, what to call it, and its kind.</summary>
    public readonly struct Decision
    {
        public Decision(DecisionKind kind, string key, string label, string timeLeft = null, string summary = null,
            string stakes = null)
        {
            Kind = kind;
            Key = key;
            Label = label;
            TimeLeft = timeLeft;
            Summary = summary;
            Stakes = stakes;
        }

        /// <summary>What refusing a demand brings, in the core's words (<see cref="QuestOfferView.IfRefused"/>: since
        /// core #169 a tribute names the war party, "about 14 raiders, against the 22 of your people..."), or null.</summary>
        public string Stakes { get; }

        /// <summary>What it is about, in the core's words (<see cref="PendingDecisionView.Summary"/>), or null.</summary>
        public string Summary { get; }

        public DecisionKind Kind { get; }
        public string Key { get; }
        public string Label { get; }

        /// <summary>How long the offer stands, in the core's words ("4.5 days"), or null when it does not say.</summary>
        public string TimeLeft { get; }

        /// <summary>The register screen where it is answered.</summary>
        public RegisterTab Tab => Kind switch
        {
            DecisionKind.Letter => RegisterTab.Letters,
            DecisionKind.Trader => RegisterTab.Trade,
            DecisionKind.Research => RegisterTab.Research,
            _ => RegisterTab.Diplomacy,
        };
    }

    /// <summary>
    /// Whether a raid or other threat has just arrived: a <c>ThreatBig</c> or <c>ThreatSmall</c> letter newer than any
    /// seen before. Not a decision (nothing waits on the card), but news the player may want the game paused for
    /// (<see cref="PauseKind.Raid"/>). As with <see cref="DecisionWatch"/>, a game's first read is its baseline.
    /// </summary>
    public sealed class ThreatWatch
    {
        private int _newest = int.MinValue;
        private bool _baselined;

        public static bool IsThreat(string letterDefName) => letterDefName == "ThreatBig" || letterDefName == "ThreatSmall";

        /// <summary>True when <paramref name="letters"/> holds a threat that arrived after every one seen so far.</summary>
        public bool Read(IReadOnlyList<LetterView> letters)
        {
            int newest = int.MinValue;
            for (int i = 0; i < letters.Count; i++)
                if (IsThreat(letters[i].DefName) && letters[i].ArrivalTick > newest) newest = letters[i].ArrivalTick;
            bool arrived = _baselined && newest > _newest;
            if (newest > _newest) _newest = newest;
            _baselined = true;
            return arrived;
        }

        /// <summary>Another game: the next read is its baseline.</summary>
        public void Forget()
        {
            _newest = int.MinValue;
            _baselined = false;
        }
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

        /// <summary>The decisions <paramref name="snapshot"/> holds: the core's own list first
        /// (<see cref="GodViewSnapshot.PendingDecisions"/>: choice letters and quests, traders, treaties about to lapse,
        /// soonest to lapse first, with its titles and time left), then civilizations with a new treaty ready to sign,
        /// which that list does not carry.</summary>
        public static void Collect(GodViewSnapshot snapshot, List<Decision> into)
        {
            into.Clear();
            foreach (PendingDecisionView d in snapshot.PendingDecisions)
            {
                switch (d.Kind)
                {
                    case SimWorld.God.View.DecisionKind.Quest:
                    case SimWorld.God.View.DecisionKind.Letter:
                        into.Add(new Decision(DecisionKind.Letter, "letter:" + d.LetterID, d.Title, d.TimeLeftText, d.Summary,
                            StakesOf(snapshot.PendingLetters, d.LetterID)));
                        break;
                    case SimWorld.God.View.DecisionKind.Trader:
                        into.Add(new Decision(DecisionKind.Trader, TraderKey(snapshot, d), d.Title, d.TimeLeftText, d.Summary));
                        break;
                    case SimWorld.God.View.DecisionKind.TreatyLapsing:
                        into.Add(new Decision(DecisionKind.Treaty, "lapse:" + d.CivilizationId + ":" + d.TreatyDefName, d.Title, d.TimeLeftText, d.Summary));
                        break;
                    case SimWorld.God.View.DecisionKind.Research:
                        into.Add(new Decision(DecisionKind.Research, "research:" + d.ResearchDefName, d.Title, d.TimeLeftText, d.Summary));
                        break;
                    case SimWorld.God.View.DecisionKind.EraPath:
                        into.Add(new Decision(DecisionKind.EraPath, "erapath:" + snapshot.Era.CurrentEraDefName, d.Title, d.TimeLeftText, d.Summary));
                        break;
                }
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

        /// <summary>The card's line for a demand (a quest asking silver of us, as a tribute does): "If refused: " and the
        /// core's own words. Null for an offer that asks nothing, where refusing costs nothing worth the card's room.</summary>
        public static string StakesOf(IReadOnlyList<PendingLetterView> pending, string letterID)
        {
            for (int i = 0; i < pending.Count; i++)
            {
                if (pending[i].LetterID != letterID) continue;
                QuestOfferView q = pending[i].Quest;
                if (q == null || q.SilverAsked <= 0 || string.IsNullOrEmpty(q.IfRefused)) return null;
                return StakesText(q.IfRefused);
            }
            return null;
        }

        public static string StakesText(string ifRefused) => Strings.Format("chip.ifRefused", ifRefused);

        // A caravan's key is its settlement and arrival tick, so the next caravan at the same place is news again.
        private static string TraderKey(GodViewSnapshot snapshot, PendingDecisionView d)
        {
            string key = "trader:" + d.SettlementTile.GetValueOrDefault().ToString(CultureInfo.InvariantCulture);
            foreach (VisitingTraderView t in snapshot.VisitingTraders)
                if (t.SettlementTile == d.SettlementTile) return key + ":" + t.ArrivalTick.ToString(CultureInfo.InvariantCulture);
            return key;
        }

        public static string TraderLabel(string kind, string settlement) =>
            Strings.Format("chip.traderAt", string.IsNullOrEmpty(kind) ? Strings.Get("chip.aTrader") : Strings.Capitalise(kind),
                settlement);

        public static string TreatyLabel(string civilization) => Strings.Format("chip.treaty", civilization);

        /// <summary>The chip's text, or null with nothing waiting.</summary>
        public static string ChipText(int count) =>
            count <= 0 ? null : Strings.Format("chip.text", count.ToString(CultureInfo.InvariantCulture));

        /// <summary>The pause rule: an arrival pauses a running game when the player has the option on.</summary>
        public static bool ShouldPause(bool option, bool paused, int arrivals) => option && !paused && arrivals > 0;

        /// <summary>The pause option a decision of <paramref name="kind"/> answers to. A tribute demand or a quest is a
        /// letter.</summary>
        public static PauseKind PauseKindOf(DecisionKind kind) => kind switch
        {
            DecisionKind.Trader => PauseKind.Trader,
            DecisionKind.Treaty => PauseKind.Treaty,
            DecisionKind.Research => PauseKind.Research,
            DecisionKind.EraPath => PauseKind.EraPath,
            _ => PauseKind.Letter,
        };

        /// <summary>Whether any of <paramref name="arrived"/> is of a kind the player pauses for.</summary>
        public static bool AnyPauses(IReadOnlyList<Decision> arrived)
        {
            for (int i = 0; i < arrived.Count; i++)
                if (HostOptions.PauseOn(PauseKindOf(arrived[i].Kind))) return true;
            return false;
        }

        /// <summary>The arrival to open on its screen: the first, except that a research pick the player does not pause
        /// for only waits on the card (the scholars pick within a day). Null when there is none to open.</summary>
        public static Decision? ToOpen(IReadOnlyList<Decision> arrived)
        {
            for (int i = 0; i < arrived.Count; i++)
            {
                if (arrived[i].Kind == DecisionKind.Research && !HostOptions.PauseOn(PauseKind.Research)) continue;
                return arrived[i];
            }
            return null;
        }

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

        /// <summary>The player has the decisions of <paramref name="kind"/> in front of them (the research pick on its
        /// notice): they stop waiting on the card.</summary>
        public void Acknowledge(DecisionKind kind)
        {
            for (int i = _pending.Count - 1; i >= 0; i--)
            {
                if (_pending[i].Kind != kind) continue;
                _seen.Add(_pending[i].Key);
                _pending.RemoveAt(i);
            }
        }

        /// <summary>The player closed the decision card on <paramref name="key"/>: it stops naming that one (it still
        /// waits on its page, and the Letters badge still counts it). The next decision to arrive shows.</summary>
        public void PutAside(string key)
        {
            for (int i = _pending.Count - 1; i >= 0; i--)
            {
                if (_pending[i].Key != key) continue;
                _seen.Add(key);
                _pending.RemoveAt(i);
            }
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
    /// The decision card, top centre under the cards (UX plan 2.1; B3 "Nightwatch", 2026-12-06): while anything waits
    /// for the player (<see cref="DecisionWatch"/>: a choice letter, a quest, a treaty offer, a trader), a dark card
    /// names the first of them: a small-capitals line with what it is and how long it stands ("Decision · 4.5 days
    /// left", the core's own <c>QuestOfferView.TimeLeftText</c>), its title, and one button that opens the screen where
    /// it is answered. "Pause on decisions" (the game menu) still pauses when one arrives. Hidden with nothing waiting.
    /// Its cross puts the decision it names aside (<see cref="Closed"/>, <see cref="DecisionWatch.PutAside"/>): the
    /// card goes until another decision arrives, and the one put aside still waits on its page.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DecisionChip : MonoBehaviour
    {
        public const float Width = 420f;

        private Button _button;
        private TextMeshProUGUI _kicker;
        private TextMeshProUGUI _title;
        private TextMeshProUGUI _label;
        private System.Action<Decision> _open;
        private Decision _first;

        /// <summary>The card's small-capitals line as written (drawn in capitals), or null when hidden.</summary>
        public string ShownChip => gameObject.activeSelf && _kicker != null ? _kicker.text : null;

        /// <summary>The first decision's title on the card, or null when hidden.</summary>
        private TextMeshProUGUI _stakes;
        private const float StakesWidth = 380f;

        /// <summary>The demand's "If refused: ..." line as drawn, or null.</summary>
        public string ShownStakes => gameObject.activeSelf && _stakes != null && _stakes.gameObject.activeSelf ? _stakes.text : null;

        public string ShownTitle => gameObject.activeSelf && _title != null ? _title.text : null;

        /// <summary>The card's button, or null when hidden.</summary>
        public string ShownButton => gameObject.activeSelf && _label != null ? _label.text : null;

        public void Bind(System.Action<Decision> open) => _open = open;

        /// <summary>The cross: the shell puts the decision shown aside.</summary>
        public event System.Action Closed;

        /// <summary>The key of the decision shown, or null when hidden.</summary>
        public string ShownKey => gameObject.activeSelf && _button != null ? _first.Key : null;

        /// <summary>The cross, as a player would press it.</summary>
        public void Close() => Closed?.Invoke();

        /// <summary>The small-capitals line: what kind of decision, how long it stands, and how many wait.</summary>
        public static string KickerText(Decision first, int count)
        {
            string kind = first.Kind switch
            {
                DecisionKind.Trader => Strings.Get("chip.kind.Trader"),
                DecisionKind.Treaty => Strings.Get("chip.kind.Treaty"),
                DecisionKind.Research => Strings.Get("chip.kind.Research"),
                DecisionKind.EraPath => Strings.Get("chip.kind.EraPath"),
                _ => Strings.Get("chip.kind.Other"),
            };
            string text = string.IsNullOrEmpty(first.TimeLeft) ? kind : Strings.Format("chip.timeLeft", kind, first.TimeLeft);
            return count > 1 ? Strings.Format("chip.oneOf", text, count.ToString(CultureInfo.InvariantCulture)) : text;
        }

        /// <summary>The card's one button for a decision of <paramref name="kind"/>.</summary>
        public static string ButtonText(DecisionKind kind) => kind switch
        {
            DecisionKind.Trader => Strings.Get("chip.button.Trader"),
            DecisionKind.Treaty => Strings.Get("chip.button.Treaty"),
            DecisionKind.Research => Strings.Get("chip.button.Research"),
            DecisionKind.EraPath => Strings.Get("chip.button.EraPath"),
            _ => Strings.Get("chip.button.Other"),
        };

        public void Build()
        {
            if (_button != null) return;
            UiStyle.DecorateCard(gameObject, fitContent: true);
            var stack = GetComponent<VerticalLayoutGroup>();
            int pad = Mathf.RoundToInt(UiStyle.Padding * 1.5f);
            stack.padding = new RectOffset(pad, pad, Mathf.RoundToInt(UiStyle.Padding), Mathf.RoundToInt(UiStyle.Padding));
            stack.childAlignment = TextAnchor.UpperCenter;
            UiTip.Set(AffairsUi.CornerClose(transform, Lever.PutDecisionAside, Close, UiStyle.CardInk), Strings.Get("chip.asideTip"));

            _kicker = UiStyle.CreateText("Kicker", transform, UiStyle.SmallSize, UiStyle.AccentInk, FontStyles.Bold | FontStyles.UpperCase);
            _kicker.alignment = TextAlignmentOptions.Center;
            _kicker.characterSpacing = 4f;
            _title = UiStyle.CreateText("Title", transform, UiStyle.TitleSize, UiStyle.CardInk);
            _title.alignment = TextAlignmentOptions.Center;
            _stakes = UiStyle.CreateText("Stakes", transform, UiStyle.SmallSize, UiStyle.CardMuted);
            _stakes.alignment = TextAlignmentOptions.Center;
            UiStyle.Size(_stakes.gameObject, StakesWidth, -1f);
            _stakes.gameObject.SetActive(false);

            RectTransform row = UiStyle.CreateRect("Actions", transform);
            HorizontalLayoutGroup run = UiStyle.AddHorizontalRun(row.gameObject, 0f, UiStyle.Spacing);
            run.childAlignment = TextAnchor.MiddleCenter;
            UiStyle.Size(row.gameObject, -1f, 30f);
            _button = UiStyle.CreateButton("Open", row, UiStyle.Accent, UiStyle.TimberDark, out _label);
            UiStyle.Size(_button.gameObject, 180f, 28f);
            _label.fontSize = UiStyle.SmallSize;
            UiLever.Tag(_button, Lever.ShowDecision);
            _button.onClick.AddListener(Open);
            gameObject.SetActive(false);
        }

        /// <summary>Opens the first waiting decision's screen, as the button does.</summary>
        public void Open() => _open?.Invoke(_first);

        /// <summary>Shows the first of <paramref name="pending"/>. True when that changed whether the card shows.</summary>
        public bool Render(IReadOnlyList<Decision> pending, bool pageOpen = false)
        {
            Build();
            bool was = gameObject.activeSelf;
            // A register page stands where the card does: the card waits for the map (the Letters badge still counts).
            bool show = pending.Count > 0 && !pageOpen;
            gameObject.SetActive(show);
            if (show)
            {
                Decision first = pending[0];
                _first = first;
                string kicker = KickerText(first, pending.Count);
                if (_kicker.text != kicker) _kicker.text = kicker;
                if (_title.text != first.Label) _title.text = first.Label;
                bool stakes = !string.IsNullOrEmpty(first.Stakes);
                if (_stakes.gameObject.activeSelf != stakes) _stakes.gameObject.SetActive(stakes);
                if (stakes && _stakes.text != first.Stakes) _stakes.text = first.Stakes;
                string button = ButtonText(first.Kind);
                if (_label.text != button) _label.text = button;
                UiTip.Set(_button, first.Summary);
            }
            return was != gameObject.activeSelf;
        }
    }
}
