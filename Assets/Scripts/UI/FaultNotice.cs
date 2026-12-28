using System.Collections.Generic;
using System.Globalization;
using SimWorld.God.View;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SimWorldHost.UI
{
    /// <summary>How many entries of a list that grows at its end are new since the last read. Counted from the last
    /// entry seen, by its key, not by length: the core keeps only its latest twenty faults, so past that the list stops
    /// growing while new ones still arrive. A list whose last-seen entry is gone (a new game, a load) is all new. Pure.</summary>
    public sealed class FaultWatch
    {
        private string _lastKey;

        /// <summary>The number of entries at the end of a list of <paramref name="count"/> whose keys
        /// <paramref name="keyAt"/> gives that were not there at the last read.</summary>
        public int Read(int count, System.Func<int, string> keyAt)
        {
            if (count <= 0)
            {
                _lastKey = null;
                return 0;
            }
            int fresh = count;
            if (_lastKey != null)
                for (int i = count - 1; i >= 0; i--)
                    if (keyAt(i) == _lastKey) { fresh = count - 1 - i; break; }
            _lastKey = keyAt(count - 1);
            return fresh;
        }

        /// <summary>One entry's key: its tick, source and words together.</summary>
        public static string Key(int tick, string source, string message) =>
            tick.ToString(CultureInfo.InvariantCulture) + "|" + source + "|" + message;
    }

    /// <summary>
    /// A small notice when something went wrong: the core caught an error and kept the game running
    /// (<see cref="GodViewSnapshot.Faults"/>), a tick threw out of the simulation and the host paused the game
    /// (<see cref="HostFaults"/>), or the game's data could not be loaded (<see cref="CoreContentBootstrap.LastError"/>).
    /// A warning mark and one short line; what happened, in the error's own words, is in the tooltip, with where the
    /// log is. Every new core fault is also written to the log, which a player sends with a bug report.
    /// The notice stays until closed; a new fault brings it back.
    /// </summary>
    public sealed class FaultNotice : MonoBehaviour
    {
        public const float Width = 360f;
        public const float Height = 32f;

        public static string KeptRunningLine => Strings.Get("fault.keptRunning");
        public static string PausedLine => Strings.Get("fault.paused");

        private readonly FaultWatch _core = new FaultWatch();
        private int _hostSeen;
        private TextMeshProUGUI _line;
        private UiTip _tip;
        private string _contentShown;

        public bool Showing => gameObject.activeSelf;
        public string ShownLine => Showing && _line != null ? _line.text : null;
        public string ShownDetail => _tip != null ? _tip.Text : null;

        /// <summary>The tooltip: what went wrong, then where the full details are.</summary>
        public static string DetailText(string source, string message, string logPath)
        {
            string what = string.IsNullOrEmpty(source) ? message : source + ": " + message;
            return string.IsNullOrEmpty(logPath) ? what : what + "\n" + Strings.Format("fault.details", logPath);
        }

        /// <summary>The log line for one core fault.</summary>
        public static string LogLine(int tick, string source, string message) =>
            "[Fault] tick " + tick.ToString(CultureInfo.InvariantCulture) + " " + source + ": " + message; // not player text: the log

        public void Build()
        {
            if (_line != null) return;
            var rect = (RectTransform)transform;
            UiStyle.DecorateCard(gameObject, fitContent: false);
            HorizontalLayoutGroup run = UiStyle.AddHorizontalRun(gameObject, UiStyle.Padding, UiStyle.Spacing * 2f);
            run.childForceExpandHeight = false;
            rect.sizeDelta = new Vector2(Width, Height);

            RectTransform mark = UiStyle.CreateRect("Mark", transform);
            Image icon = mark.gameObject.AddComponent<Image>();
            icon.sprite = UiArt.Icon(UiArt.Actions, "Warning");
            icon.color = UiStyle.CardBad;
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            UiStyle.Size(mark.gameObject, 18f, 18f);
            mark.gameObject.SetActive(icon.sprite != null);

            _line = UiStyle.CreateText("Line", transform, UiStyle.SmallSize, UiStyle.CardInk);
            _line.textWrappingMode = TextWrappingModes.NoWrap;
            _line.overflowMode = TextOverflowModes.Ellipsis;
            _line.raycastTarget = true;
            UiStyle.Size(_line.gameObject, -1f, Height - 8f).flexibleWidth = 1f;
            _tip = UiTip.Set(_line, KeptRunningLine);

            Button close = UiStyle.CreateButton("Close", transform, new Color(1f, 1f, 1f, 0.10f), UiStyle.CardInk, out TextMeshProUGUI closeLabel);
            closeLabel.text = "x";
            closeLabel.fontSize = UiStyle.SmallSize;
            UiGlyph.Set(close, closeLabel, UiArt.Icon(UiArt.Actions, "Close"), UiStyle.CardInk, 5f);
            UiStyle.Size(close.gameObject, 22f, 22f);
            UiLever.Tag(close, Lever.DismissFault);
            UiTip.Set(close, Strings.Get("settings.close"));
            close.onClick.AddListener(Dismiss);
            gameObject.SetActive(false);
        }

        /// <summary>Reads what went wrong since the last call: the core's faults in <paramref name="coreFaults"/> (null
        /// with no content), the host's, and the content load.</summary>
        public void Render(IReadOnlyList<FaultLine> coreFaults)
        {
            Build();
            string log = Application.consoleLogPath;

            string content = CoreContentBootstrap.LastError;
            if (content != null && content != _contentShown)
            {
                _contentShown = content;
                Show(content, DetailText(null, content, log));
            }

            // HostFaults.Count counts every one ever added, so a count is enough there.
            if (HostFaults.Count < _hostSeen) _hostSeen = 0;
            if (HostFaults.Count > _hostSeen)
            {
                _hostSeen = HostFaults.Count;
                HostFault f = HostFaults.Latest;
                Show(PausedLine, DetailText(f.Source, f.Message, log));
            }

            int count = coreFaults != null ? coreFaults.Count : 0;
            int fresh = _core.Read(count, i => FaultWatch.Key(coreFaults[i].Tick, coreFaults[i].Source, coreFaults[i].Message));
            if (fresh > 0)
            {
                for (int i = count - fresh; i < count; i++)
                {
                    FaultLine f = coreFaults[i];
                    Debug.LogWarning(LogLine(f.Tick, f.Source, f.Message));
                }
                FaultLine last = coreFaults[count - 1];
                Show(KeptRunningLine, DetailText(last.Source, last.Message, log));
            }
        }

        private void Show(string line, string detail)
        {
            _line.text = line;
            _tip.Text = detail;
            if (!gameObject.activeSelf)
            {
                gameObject.SetActive(true);
                UiCues.Play(Audio.UiCue.Refuse);
            }
        }

        /// <summary>Closes the notice until something else goes wrong.</summary>
        public void Dismiss() => gameObject.SetActive(false);
    }
}
