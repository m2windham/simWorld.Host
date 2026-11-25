using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using NUnit.Framework;
using SimWorld.Defs;
using UnityEngine;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// Nothing a player can read names RimWorld (Doug, 2026-11-24). The core checks its own defs, calendar
    /// and C#; this checks what only the host can add: the string literals in <c>Assets/Scripts</c> and the
    /// text assets under <c>Assets</c>.
    ///
    /// <para/>The banned list is the core's own <c>tests/SimWorld.Core.Tests/Content/player-text-banned.txt</c>,
    /// read from the sibling core checkout this project already builds against (the same
    /// <c>../../simWorld</c> <see cref="CoreContentBootstrap"/> loads content from), so the two repositories
    /// enforce one list. A literal that is exactly a core defName (<c>"Plasteel"</c> in the build palette's
    /// stock list) is a handle, not text, and is skipped: the label a player sees for it is the core's.
    /// </summary>
    public sealed class PlayerTextTests
    {
        private static readonly string[] TextAssetExtensions = { ".txt", ".json", ".xml", ".csv", ".uxml", ".uss", ".md", ".yaml", ".bytes" };

        private static string ListPath => Path.GetFullPath(Path.Combine(
            Application.dataPath, "..", "..", "simWorld", "tests", "SimWorld.Core.Tests", "Content", "player-text-banned.txt"));

        private Regex _banned;
        private HashSet<string> _defNames;

        [SetUp]
        public void SetUp()
        {
            Assert.IsTrue(File.Exists(ListPath), "The core's banned list is missing at " + ListPath);
            string[] terms = File.ReadAllLines(ListPath).Select(l => l.Trim())
                .Where(l => l.Length > 0 && !l.StartsWith("#", StringComparison.Ordinal)).ToArray();
            Assert.Greater(terms.Length, 50, "The banned list is nearly empty, so this test would pass on anything.");
            string alternatives = string.Join("|", terms.OrderByDescending(t => t.Length)
                .Select(t => string.Join(@"\s+", t.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(Regex.Escape))));
            _banned = new Regex(@"(?<![\p{L}\p{N}_])(?:" + alternatives + @")(?![\p{L}\p{N}_])",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

            CoreContentBootstrap.EnsureLoaded();
            _defNames = new HashSet<string>(DefDatabase.Global.AllDefs.Select(d => d.defName), StringComparer.Ordinal);
        }

        [Test]
        public void TheMatcherCatchesBannedTermsAndLeavesHandlesAlone()
        {
            Assert.IsTrue(_banned.IsMatch("Cassandra Classic tells this story"));
            Assert.IsTrue(_banned.IsMatch("Day 3 of APRIMAY"));
            Assert.IsTrue(_banned.IsMatch("These colonists are idle"));
            Assert.IsFalse(_banned.IsMatch("ManhunterPack"));
            Assert.IsFalse(_banned.IsMatch("The Annalist tells this story"));
        }

        [Test]
        public void NoScriptLiteralShowsAPlayerABannedTerm()
        {
            var offences = new List<string>();
            int literals = 0;
            string scripts = Path.Combine(Application.dataPath, "Scripts");
            foreach (string file in Directory.EnumerateFiles(scripts, "*.cs", SearchOption.AllDirectories))
            {
                foreach ((int line, string text) in StringLiterals(File.ReadAllText(file)))
                {
                    literals++;
                    if (_defNames.Contains(text)) continue;
                    MatchCollection hits = _banned.Matches(text);
                    if (hits.Count > 0) offences.Add(Relative(file) + ":" + line + " [" + hits[0].Value + "] \"" + text + "\"");
                }
            }

            Assert.Greater(literals, 500, "Only " + literals + " literals were found; the scanner is broken.");
            Assert.IsEmpty(offences, "Host literals name RimWorld:\n  " + string.Join("\n  ", offences));
        }

        [Test]
        public void NoTextAssetShowsAPlayerABannedTerm()
        {
            var offences = new List<string>();
            foreach (string file in Directory.EnumerateFiles(Application.dataPath, "*", SearchOption.AllDirectories)
                         .Where(f => TextAssetExtensions.Contains(Path.GetExtension(f).ToLowerInvariant())))
            {
                string text = File.ReadAllText(file);
                // JSON keys and values are often defNames (the palette is keyed by them); read it string by string.
                IEnumerable<string> pieces = Path.GetExtension(file).Equals(".json", StringComparison.OrdinalIgnoreCase)
                    ? StringLiterals(text).Select(l => l.Text)
                    : new[] { text };
                foreach (string piece in pieces.Where(p => !_defNames.Contains(p)))
                {
                    Match hit = _banned.Match(piece);
                    if (hit.Success) offences.Add(Relative(file) + " [" + hit.Value + "]");
                }
            }

            Assert.IsEmpty(offences, "Host text assets name RimWorld:\n  " + string.Join("\n  ", offences));
        }

        [Test]
        public void TheLiteralScannerSkipsCommentsAndReadsEveryLiteralForm()
        {
            const string source = "// \"cassandra\" in a comment\n/* \"jugust\" */ var a = \"one\"; var b = @\"two \"\"q\"\"\";\n"
                + "var c = $\"three {x}\"; var d = '\"'; var e = \"esc \\\" four\";\n"
                + "var f = $\"five {(y ? \"six\" : \"seven\")} done\";";
            CollectionAssert.AreEqual(
                new[] { "one", "two \"q\"", "three {x}", "esc \\\" four", "five {(y ? \"six\" : \"seven\")} done", "six", "seven" },
                StringLiterals(source).Select(l => l.Text).ToArray());
        }

        private static string Relative(string path) =>
            path.Substring(Path.GetDirectoryName(Application.dataPath).Length + 1).Replace('\\', '/');

        /// <summary>
        /// The string literals of a C# source, comments skipped: regular, verbatim and interpolated, with each
        /// string inside an interpolation hole read as a literal of its own. A copy of the core's scanner in
        /// <c>PlayerTextTests</c> there; the host cannot reference the core's test assembly.
        /// </summary>
        internal static IEnumerable<(int Line, string Text)> StringLiterals(string src)
        {
            int i = 0, line = 1;
            while (i < src.Length)
            {
                char c = src[i];
                if (c == '\n') { line++; i++; continue; }
                if (c == '/' && i + 1 < src.Length && src[i + 1] == '/')
                {
                    while (i < src.Length && src[i] != '\n') i++;
                    continue;
                }
                if (c == '/' && i + 1 < src.Length && src[i + 1] == '*')
                {
                    int end = src.IndexOf("*/", i + 2, StringComparison.Ordinal);
                    if (end < 0) end = src.Length - 2;
                    for (int k = i; k < end; k++) if (src[k] == '\n') line++;
                    i = end + 2;
                    continue;
                }
                if (c == '\'')
                {
                    i++;
                    while (i < src.Length && src[i] != '\'') i += src[i] == '\\' ? 2 : 1;
                    i++;
                    continue;
                }

                int start = i;
                bool verbatim = false, interpolated = false;
                while (i < src.Length && (src[i] == '$' || src[i] == '@'))
                {
                    verbatim |= src[i] == '@';
                    interpolated |= src[i] == '$';
                    i++;
                }
                if (i < src.Length && src[i] == '"')
                {
                    int startLine = line;
                    var text = new StringBuilder();
                    var nested = new List<(int, string)>();
                    i++;
                    while (i < src.Length)
                    {
                        char ch = src[i];
                        if (verbatim && ch == '"' && i + 1 < src.Length && src[i + 1] == '"') { text.Append('"'); i += 2; continue; }
                        if (!verbatim && ch == '\\' && i + 1 < src.Length) { text.Append(ch).Append(src[i + 1]); i += 2; continue; }
                        if (interpolated && ch == '{' && i + 1 < src.Length && src[i + 1] == '{') { text.Append("{{"); i += 2; continue; }
                        if (interpolated && ch == '{')
                        {
                            int depth = 0, holeStart = i;
                            while (i < src.Length)
                            {
                                if (src[i] == '{') depth++;
                                else if (src[i] == '}' && --depth == 0) { i++; break; }
                                else if (src[i] == '"' || (src[i] == '$' && i + 1 < src.Length && src[i + 1] == '"'))
                                {
                                    int open = i;
                                    while (src[i] != '"') i++;
                                    int close = i + 1;
                                    while (close < src.Length && src[close] != '"') close += src[close] == '\\' ? 2 : 1;
                                    nested.AddRange(StringLiterals(src.Substring(open, close + 1 - open)).Select(l => (line, l.Text)));
                                    i = close + 1;
                                    continue;
                                }
                                i++;
                            }
                            text.Append(src, holeStart, i - holeStart);
                            continue;
                        }
                        if (ch == '"') break;
                        if (ch == '\n') line++;
                        text.Append(ch);
                        i++;
                    }
                    i++;
                    yield return (startLine, text.ToString());
                    foreach ((int, string) inner in nested) yield return inner;
                    continue;
                }
                i = start == i ? i + 1 : i;
            }
        }
    }
}
