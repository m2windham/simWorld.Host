using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace SimWorldHost.Verify
{
    /// <summary>
    /// One threshold a group must meet: the counter named <see cref="Counter"/> must reach <see cref="Min"/>.
    /// A gate on a counter the run never recorded reads 0, so it fails rather than passing by omission.
    /// </summary>
    public sealed class VerifyGate
    {
        public VerifyGate(string counter, long min)
        {
            Counter = counter;
            Min = min;
        }

        public string Counter { get; }
        public long Min { get; }
    }

    /// <summary>
    /// The evidence for one system group of the core's tracker (<c>docs/status.json</c>, <c>systems[].id</c>):
    /// the counters the run collected and the gates that decide whether the group was exercised.
    /// <see cref="Source"/> says how the counters were read: <c>seam</c> (God/View, Map/View), <c>command</c>
    /// (driven through GodCommands or MapCommands, as the UI does), or <c>core-read</c> (a read-only look at
    /// core state the seam does not carry).
    /// </summary>
    public sealed class VerifyGroup
    {
        private readonly SortedDictionary<string, long> _counters = new SortedDictionary<string, long>(System.StringComparer.Ordinal);
        private readonly List<VerifyGate> _gates = new List<VerifyGate>();

        public VerifyGroup(string id, string source)
        {
            Id = id;
            Source = source;
        }

        public string Id { get; }
        public string Source { get; }
        public string Note { get; set; } = "";
        public IReadOnlyDictionary<string, long> Counters => _counters;
        public IReadOnlyList<VerifyGate> Gates => _gates;

        public long this[string counter] => _counters.TryGetValue(counter, out long v) ? v : 0;

        public VerifyGroup Set(string counter, long value)
        {
            _counters[counter] = value;
            return this;
        }

        public VerifyGroup Add(string counter, long by = 1)
        {
            _counters[counter] = this[counter] + by;
            return this;
        }

        public VerifyGroup Gate(string counter, long min)
        {
            _gates.Add(new VerifyGate(counter, min));
            return this;
        }

        /// <summary>True when there is at least one gate and every gate is met. A group with no gate has not
        /// said what would count as evidence, so it is not exercised.</summary>
        public bool Exercised => NotExercisedReason == null && _gates.Count > 0 && _gates.All(g => this[g.Counter] >= g.Min);

        /// <summary>Set when the run legitimately offered the group nothing to check (no quest was offered on this
        /// seed): reported as information, neither a pass nor a failure. Only a group whose path hangs on a random
        /// draw the run does not control may say so, and it says why.</summary>
        public string NotExercisedReason { get; private set; }

        public bool IsNotExercised => NotExercisedReason != null;

        public VerifyGroup MarkNotExercised(string reason)
        {
            NotExercisedReason = reason;
            Note = reason;
            return this;
        }

        /// <summary>The group does not stand in the way of a green run: exercised, or legitimately not.</summary>
        public bool Acceptable => Exercised || IsNotExercised;
    }

    /// <summary>A group's result in one scenario, or across them.</summary>
    public enum VerifyResult
    {
        /// <summary>The group is not judged in that scenario, or the scenario did not run.</summary>
        NotApplicable,
        Pass,
        Fail,
        /// <summary>The run offered nothing to check (<see cref="VerifyGroup.NotExercisedReason"/>).</summary>
        NotExercised,
    }

    /// <summary>
    /// The verify run's report: one <see cref="VerifyGroup"/> per tracker group, the conditions of the run,
    /// and the exit code the player quits with. Pure data and string building, so the threshold logic is
    /// tested in EditMode without a game.
    /// </summary>
    public sealed class VerifyReport
    {
        /// <summary>The 25 system groups of the core's <c>docs/status.json</c>, in its order.</summary>
        public static readonly string[] ExpectedGroups =
        {
            "defs", "worldgen", "mapgen", "mapcore", "pawngen", "simcore", "needs", "health", "work", "ai",
            "director", "combat", "crafting", "research", "economy", "building", "social", "quests",
            "demography", "settlements", "stats", "god", "offices", "weather", "conditions",
        };

        private readonly Dictionary<string, VerifyGroup> _groups = new Dictionary<string, VerifyGroup>();
        private readonly SortedDictionary<string, string> _run = new SortedDictionary<string, string>(System.StringComparer.Ordinal);

        /// <summary>Returns the group with this id, creating it on first use with the given source.</summary>
        public VerifyGroup Group(string id, string source)
        {
            if (!_groups.TryGetValue(id, out VerifyGroup g))
            {
                g = new VerifyGroup(id, source);
                _groups[id] = g;
            }
            return g;
        }

        public VerifyGroup Find(string id) => _groups.TryGetValue(id, out VerifyGroup g) ? g : null;

        /// <summary>Run conditions (seed, days, ticks, wall time, build kind); written verbatim.</summary>
        public void Run(string key, string value) => _run[key] = value;

        /// <summary>Set when the run itself failed (no game, an exception): every group then fails.</summary>
        public string Error { get; set; }

        /// <summary>Ids in <see cref="ExpectedGroups"/> with no entry, then ids that are not tracker groups.</summary>
        public IEnumerable<string> Missing => ExpectedGroups.Where(id => !_groups.ContainsKey(id));
        public IEnumerable<string> Unknown => _groups.Keys.Where(id => System.Array.IndexOf(ExpectedGroups, id) < 0).OrderBy(x => x, System.StringComparer.Ordinal);

        /// <summary>Every expected group present and exercised (or legitimately not exercised), no unknown group,
        /// no run error.</summary>
        public bool AllPassed =>
            string.IsNullOrEmpty(Error)
            && !Missing.Any()
            && !Unknown.Any()
            && ExpectedGroups.All(id => _groups[id].Acceptable);

        /// <summary>0 only when <see cref="AllPassed"/>; 2 otherwise (1 is what Unity uses for its own failures).</summary>
        public int ExitCode => AllPassed ? 0 : 2;

        public string ToJson()
        {
            var sb = new StringBuilder();
            sb.Append("{\n");
            sb.Append("  \"passed\": ").Append(AllPassed ? "true" : "false").Append(",\n");
            sb.Append("  \"exitCode\": ").Append(ExitCode.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            sb.Append("  \"error\": ").Append(Error == null ? "null" : Quote(Error)).Append(",\n");
            sb.Append("  \"run\": {");
            AppendMap(sb, _run.Select(kv => new KeyValuePair<string, string>(kv.Key, Quote(kv.Value))), "    ");
            sb.Append("},\n");
            sb.Append("  \"missingGroups\": [").Append(string.Join(", ", Missing.Select(Quote))).Append("],\n");
            sb.Append("  \"unknownGroups\": [").Append(string.Join(", ", Unknown.Select(Quote))).Append("],\n");
            sb.Append("  \"groups\": [");
            IEnumerable<VerifyGroup> ordered = ExpectedGroups.Where(_groups.ContainsKey).Select(id => _groups[id])
                .Concat(Unknown.Select(id => _groups[id]));
            bool first = true;
            foreach (VerifyGroup g in ordered)
            {
                sb.Append(first ? "\n" : ",\n");
                first = false;
                sb.Append("    {\n");
                sb.Append("      \"id\": ").Append(Quote(g.Id)).Append(",\n");
                sb.Append("      \"exercised\": ").Append(g.Exercised ? "true" : "false").Append(",\n");
                sb.Append("      \"notExercised\": ").Append(g.IsNotExercised ? "true" : "false").Append(",\n");
                sb.Append("      \"source\": ").Append(Quote(g.Source)).Append(",\n");
                sb.Append("      \"gates\": [");
                sb.Append(string.Join(", ", g.Gates.Select(gt =>
                    "{\"counter\": " + Quote(gt.Counter)
                    + ", \"value\": " + g[gt.Counter].ToString(CultureInfo.InvariantCulture)
                    + ", \"min\": " + gt.Min.ToString(CultureInfo.InvariantCulture)
                    + ", \"passed\": " + (g[gt.Counter] >= gt.Min ? "true" : "false") + "}")));
                sb.Append("],\n");
                sb.Append("      \"counters\": {");
                AppendMap(sb, g.Counters.Select(kv => new KeyValuePair<string, string>(kv.Key, kv.Value.ToString(CultureInfo.InvariantCulture))), "        ");
                sb.Append("},\n");
                sb.Append("      \"note\": ").Append(Quote(g.Note)).Append('\n');
                sb.Append("    }");
            }
            sb.Append(first ? "]\n" : "\n  ]\n");
            sb.Append("}\n");
            return sb.ToString();
        }

        /// <summary>A plain-text table, one row per group, for the log.</summary>
        public string ToTable()
        {
            var sb = new StringBuilder();
            foreach (string id in ExpectedGroups)
            {
                VerifyGroup g = Find(id);
                if (g == null)
                {
                    sb.Append(id).Append(": MISSING\n");
                    continue;
                }
                sb.Append(id).Append(": ").Append(g.Exercised ? "PASS" : g.IsNotExercised ? "NOT EXERCISED" : "FAIL").Append(" (")
                  .Append(string.Join(", ", g.Gates.Select(gt => gt.Counter + "=" + g[gt.Counter].ToString(CultureInfo.InvariantCulture) + "/" + gt.Min.ToString(CultureInfo.InvariantCulture))))
                  .Append(")\n");
            }
            return sb.ToString();
        }

        private static void AppendMap(StringBuilder sb, IEnumerable<KeyValuePair<string, string>> entries, string indent)
        {
            bool any = false;
            foreach (KeyValuePair<string, string> kv in entries)
            {
                sb.Append(any ? ",\n" : "\n").Append(indent).Append(Quote(kv.Key)).Append(": ").Append(kv.Value);
                any = true;
            }
            if (any) sb.Append('\n').Append(indent, 0, indent.Length - 2);
        }

        /// <summary>A JSON string literal: quotes, backslashes and control characters escaped.</summary>
        public static string Quote(string s)
        {
            if (s == null) return "null";
            var sb = new StringBuilder(s.Length + 2);
            sb.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
            return sb.ToString();
        }
    }

    /// <summary>
    /// The verify scenarios and which tracker groups each one can judge. <c>solo</c> is the shipped start: the
    /// player alone, rivals emerging over decades (simworld-spec §5b.4), so no faction exists that could send a
    /// trader and economy cannot apply. <c>populated</c> is the same seed with rival civilizations generated at
    /// time zero, as the core bench's <c>--solo false</c>; it judges the groups only rivals can reach.
    /// </summary>
    public static class VerifyScenarios
    {
        public const string Solo = "solo";
        public const string Populated = "populated";
        public static readonly string[] All = { Solo, Populated };

        /// <summary>The groups populated judges: what only rival factions can reach. Its other counters are reported
        /// as information; those groups are judged on the shipped solo start.</summary>
        public static readonly string[] PopulatedGroups = { "worldgen", "combat", "economy" };

        /// <summary>Groups judged in both scenarios. Quests: whether a quest is offered at all is a storyteller roll
        /// (about one 61-day solo run in three offers none, core <c>docs/host/verify-quest-gate.md</c>), so the check
        /// is that every offered quest can be accepted, in whichever scenario one is offered.</summary>
        public static readonly string[] BothGroups = { "quests" };

        public static bool AppliesIn(string groupId, string scenario) =>
            Array.IndexOf(BothGroups, groupId) >= 0
            || (scenario == Populated ? Array.IndexOf(PopulatedGroups, groupId) >= 0 : groupId != "economy");
    }

    /// <summary>
    /// The verdict across scenarios: a group passes when it was judged in at least one scenario it applies to and
    /// was exercised in every such scenario that ran without a run error. A group legitimately not exercised in a
    /// scenario (<see cref="VerifyGroup.MarkNotExercised"/>) neither passes nor fails there; one not exercised
    /// anywhere it applies is reported as not exercised and does not fail the run. The exit code is 0 only when
    /// all 25 pass or are not exercised.
    /// </summary>
    public sealed class VerifyVerdict
    {
        private readonly List<KeyValuePair<string, VerifyReport>> _runs = new List<KeyValuePair<string, VerifyReport>>();

        public void Add(string scenario, VerifyReport report) => _runs.Add(new KeyValuePair<string, VerifyReport>(scenario, report));

        public IEnumerable<string> Scenarios => _runs.Select(r => r.Key);

        public VerifyResult ResultIn(string groupId, string scenario)
        {
            if (!VerifyScenarios.AppliesIn(groupId, scenario)) return VerifyResult.NotApplicable;
            foreach (KeyValuePair<string, VerifyReport> run in _runs)
            {
                if (run.Key != scenario) continue;
                VerifyGroup g = run.Value.Find(groupId);
                if (!string.IsNullOrEmpty(run.Value.Error) || g == null) return VerifyResult.Fail;
                return g.Exercised ? VerifyResult.Pass : g.IsNotExercised ? VerifyResult.NotExercised : VerifyResult.Fail;
            }
            return VerifyResult.NotApplicable;
        }

        /// <summary>Fail if it failed anywhere it applies; otherwise Pass if it passed anywhere; otherwise
        /// NotExercised if a scenario legitimately offered nothing; otherwise NotApplicable (never judged).</summary>
        public VerifyResult GroupResult(string groupId)
        {
            bool pass = false, idle = false;
            foreach (KeyValuePair<string, VerifyReport> run in _runs)
            {
                switch (ResultIn(groupId, run.Key))
                {
                    case VerifyResult.Fail: return VerifyResult.Fail;
                    case VerifyResult.Pass: pass = true; break;
                    case VerifyResult.NotExercised: idle = true; break;
                }
            }
            return pass ? VerifyResult.Pass : idle ? VerifyResult.NotExercised : VerifyResult.NotApplicable;
        }

        /// <summary>True when the group does not stand in the way of a green run: passed, or not exercised.</summary>
        public bool GroupPassed(string groupId)
        {
            VerifyResult r = GroupResult(groupId);
            return r == VerifyResult.Pass || r == VerifyResult.NotExercised;
        }

        private static string Word(VerifyResult r) => r switch
        {
            VerifyResult.Pass => "pass",
            VerifyResult.Fail => "fail",
            VerifyResult.NotExercised => "not exercised",
            _ => "n/a",
        };

        public bool AllPassed => _runs.Count > 0 && VerifyReport.ExpectedGroups.All(GroupPassed);

        public int ExitCode => AllPassed ? 0 : 2;

        public string ToJson()
        {
            var sb = new StringBuilder();
            sb.Append("{\n");
            sb.Append("  \"passed\": ").Append(AllPassed ? "true" : "false").Append(",\n");
            sb.Append("  \"exitCode\": ").Append(ExitCode.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            sb.Append("  \"scenarios\": [").Append(string.Join(", ", Scenarios.Select(VerifyReport.Quote))).Append("],\n");
            sb.Append("  \"groups\": [");
            bool first = true;
            foreach (string id in VerifyReport.ExpectedGroups)
            {
                sb.Append(first ? "\n" : ",\n");
                first = false;
                sb.Append("    {\"id\": ").Append(VerifyReport.Quote(id))
                  .Append(", \"passed\": ").Append(GroupPassed(id) ? "true" : "false")
                  .Append(", \"result\": ").Append(VerifyReport.Quote(Word(GroupResult(id))))
                  .Append(", \"appliesIn\": [").Append(string.Join(", ", VerifyScenarios.All.Where(s => VerifyScenarios.AppliesIn(id, s)).Select(VerifyReport.Quote))).Append(']')
                  .Append(", \"results\": [")
                  .Append(string.Join(", ", _runs.Select(run =>
                      "{\"scenario\": " + VerifyReport.Quote(run.Key) + ", \"result\": " + VerifyReport.Quote(Word(ResultIn(id, run.Key))) + "}")))
                  .Append("]}");
            }
            sb.Append("\n  ],\n");
            sb.Append("  \"reports\": [");
            sb.Append(string.Join(",", _runs.Select(run => "\n" + run.Value.ToJson().TrimEnd())));
            sb.Append("\n  ]\n}\n");
            return sb.ToString();
        }

        public string ToTable()
        {
            var sb = new StringBuilder();
            sb.Append("group: verdict (").Append(string.Join(", ", Scenarios)).Append(")\n");
            foreach (string id in VerifyReport.ExpectedGroups)
            {
                VerifyResult g = GroupResult(id);
                sb.Append(id).Append(": ").Append(g == VerifyResult.Pass ? "PASS" : g == VerifyResult.NotExercised ? "NOT EXERCISED" : "FAIL").Append(" (")
                  .Append(string.Join(", ", _runs.Select(run => run.Key + " " + Word(ResultIn(id, run.Key)))))
                  .Append(")\n");
            }
            return sb.ToString();
        }
    }

    /// <summary>
    /// Says where two saves of the same game differ, for the round-trip note: lines present in one file more
    /// often than in the other, named by their element (a list item by the element that holds it), with counts.
    /// Order-insensitive, so a moved line is not a difference; what it reports is lost, gained or changed values.
    /// </summary>
    public static class SaveDiff
    {
        public static (long lines, string summary) Summarize(IReadOnlyList<string> a, IReadOnlyList<string> b, int maxNames)
        {
            var names = new Dictionary<string, long>();
            long lines = Side(a, b, names) + Side(b, a, names);
            string summary = string.Join(", ", names.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key, System.StringComparer.Ordinal)
                .Take(maxNames).Select(kv => kv.Key + " x" + kv.Value.ToString(CultureInfo.InvariantCulture)));
            return (lines, summary);
        }

        // Lines of `mine` with no partner left in `theirs`, counted under their element names.
        private static long Side(IReadOnlyList<string> mine, IReadOnlyList<string> theirs, Dictionary<string, long> names)
        {
            var budget = new Dictionary<string, int>();
            foreach (string l in theirs)
            {
                string t = l.Trim();
                budget[t] = (budget.TryGetValue(t, out int n) ? n : 0) + 1;
            }
            long count = 0;
            for (int i = 0; i < mine.Count; i++)
            {
                string t = mine[i].Trim();
                if (budget.TryGetValue(t, out int n) && n > 0)
                {
                    budget[t] = n - 1;
                    continue;
                }
                count++;
                string name = ElementName(t);
                for (int j = i - 1; (name == "li" || name == null) && j >= 0; j--)
                {
                    string up = mine[j].Trim();
                    if (up.StartsWith("<", System.StringComparison.Ordinal) && !up.StartsWith("</", System.StringComparison.Ordinal) && !up.Contains("</") && !up.EndsWith("/>", System.StringComparison.Ordinal))
                    {
                        string candidate = ElementName(up);
                        if (candidate != "li") name = candidate;
                    }
                }
                name = name ?? "?";
                names[name] = (names.TryGetValue(name, out long c) ? c : 0) + 1;
            }
            return count;
        }

        /// <summary>The element name a trimmed XML line opens or closes: <c>&lt;fullness&gt;0.5&lt;/fullness&gt;</c>
        /// is <c>fullness</c>, <c>&lt;/li&gt;</c> is <c>li</c>; null for a line that is not a tag.</summary>
        public static string ElementName(string line)
        {
            if (!line.StartsWith("<", System.StringComparison.Ordinal)) return null;
            int start = line.StartsWith("</", System.StringComparison.Ordinal) ? 2 : 1;
            int end = start;
            while (end < line.Length && line[end] != '>' && line[end] != ' ' && line[end] != '/') end++;
            return end > start ? line.Substring(start, end - start) : null;
        }
    }

    /// <summary>
    /// Counts jobs that ended, from successive samples of each citizen's current job: a citizen whose job
    /// changes between two samples ended the earlier one. A job that starts and ends between samples is not
    /// seen, and one job followed by another of the same def reads as one, so the counts are a lower bound.
    /// </summary>
    public sealed class JobTally
    {
        private readonly Dictionary<int, string> _current = new Dictionary<int, string>();
        private readonly SortedDictionary<string, long> _ended = new SortedDictionary<string, long>(System.StringComparer.Ordinal);
        private readonly HashSet<string> _seen = new HashSet<string>();

        public IReadOnlyDictionary<string, long> Ended => _ended;
        public IReadOnlyCollection<string> Seen => _seen;
        public long TotalEnded => _ended.Values.Sum();

        /// <summary>One citizen's job at this sample; null for no job.</summary>
        public void Observe(int pawnId, string jobDefName)
        {
            if (jobDefName != null) _seen.Add(jobDefName);
            if (_current.TryGetValue(pawnId, out string was) && was != null && was != jobDefName)
            {
                _ended[was] = (_ended.TryGetValue(was, out long n) ? n : 0) + 1;
            }
            _current[pawnId] = jobDefName;
        }

        public long EndedOf(params string[] defNames) => defNames.Sum(d => _ended.TryGetValue(d, out long n) ? n : 0);
    }

    /// <summary>
    /// Counts hediffs that appeared during the run and those seen tended. A hediff is keyed by citizen, def and
    /// body part; one present in the baseline sample is not counted as added.
    /// </summary>
    public sealed class HediffTally
    {
        private readonly HashSet<string> _baseline = new HashSet<string>();
        private readonly HashSet<string> _added = new HashSet<string>();
        private readonly HashSet<string> _tended = new HashSet<string>();
        private readonly SortedDictionary<string, long> _addedByDef = new SortedDictionary<string, long>(System.StringComparer.Ordinal);
        private bool _baselineTaken;

        public long Added => _added.Count;
        public long Tended => _tended.Count;
        public IReadOnlyDictionary<string, long> AddedByDef => _addedByDef;

        /// <summary>Call once after the first full sample: everything seen so far was there at the start.</summary>
        public void EndBaseline() => _baselineTaken = true;

        public void Observe(int pawnId, string hediffDefName, string partLabel, bool tended)
        {
            string key = pawnId.ToString(CultureInfo.InvariantCulture) + "|" + hediffDefName + "|" + (partLabel ?? "");
            if (!_baselineTaken)
            {
                _baseline.Add(key);
                return;
            }
            if (!_baseline.Contains(key) && _added.Add(key))
            {
                _addedByDef[hediffDefName] = (_addedByDef.TryGetValue(hediffDefName, out long n) ? n : 0) + 1;
            }
            if (tended) _tended.Add(key);
        }
    }
}
