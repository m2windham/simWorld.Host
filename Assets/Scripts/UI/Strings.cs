using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace SimWorldHost.UI
{
    /// <summary>
    /// The host's own player text by key, so another language can follow without a code change. English ships in code
    /// (<c>Strings.En.cs</c>) and is always there underneath. A translation is a text file at
    /// <c>Resources/Strings/&lt;code&gt;.txt</c>, one <c>key = text</c> per line, read by <see cref="UseLanguage"/>; a key
    /// it leaves out falls back to English, so a half-done translation still shows every line.
    ///
    /// <para/>English only at launch (decided 2026-12-27). Screens built from then on take their words from here, and the
    /// strings lane (2026-12-28) moved the title, menu, settings, status bar, dock, alerts and letters screens' own words
    /// in; <c>docs/localisation.md</c> lists what is still to move. Words that come from the simulation (a refusal's
    /// reason, a letter, a recap's headline) are the core's and are shown as they arrive, never looked up.
    /// </summary>
    public static partial class Strings
    {
        private static Dictionary<string, string> _overlay;

        /// <summary>The language shown: "en" unless <see cref="UseLanguage"/> found another.</summary>
        public static string Language { get; private set; } = "en";

        /// <summary>Every key the English table holds.</summary>
        public static IEnumerable<string> Keys => English.Keys;

        /// <summary>True when the English table has <paramref name="key"/>.</summary>
        public static bool Has(string key) => key != null && English.ContainsKey(key);

        /// <summary>The text for <paramref name="key"/>: the chosen language's, else English, else the key itself (a
        /// test fails on any key the code asks for that the table lacks, so a player never sees one).</summary>
        public static string Get(string key)
        {
            if (key == null) return string.Empty;
            if (_overlay != null && _overlay.TryGetValue(key, out string local)) return local;
            return English.TryGetValue(key, out string text) ? text : key;
        }

        /// <summary>The English text for <paramref name="key"/> whatever language is shown: for an object's name, which
        /// tests and tools find by, so it stays the same in every language.</summary>
        public static string EnglishOf(string key) =>
            key != null && English.TryGetValue(key, out string text) ? text : key;

        /// <summary>"1 cell" or "3 cells": <paramref name="key"/> + ".one" for one, else + ".many" with the number in
        /// <c>{0}</c>. A language with more plural forms can say it in the ".many" line.</summary>
        public static string Count(string key, int n) =>
            n == 1 ? Format(key + ".one", n) : Format(key + ".many", n);

        /// <summary><see cref="Get"/> with <c>{0}</c>-style slots filled.</summary>
        public static string Format(string key, params object[] args) =>
            string.Format(CultureInfo.InvariantCulture, Get(key), args);

        /// <summary>"a, b, c": items joined by the language's list rule, <c>list.pair</c> ("{0}, {1}") applied left to
        /// right, so a language that writes lists another way (Chinese "、") changes one line. Empty for none.</summary>
        public static string List(IEnumerable<string> items)
        {
            string joined = null;
            if (items == null) return string.Empty;
            foreach (string item in items) joined = joined == null ? item : Format("list.pair", joined, item);
            return joined ?? string.Empty;
        }

        /// <summary>
        /// <paramref name="text"/> with its first letter capitalised by the shown language's own rule (Turkish "i"
        /// becomes "İ"), nothing else changed: for a word from the core that starts a line. A script without case
        /// (Chinese) comes back as it was.
        /// </summary>
        public static string Capitalise(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            return char.ToUpper(text[0], Culture) + text.Substring(1);
        }

        private static CultureInfo _culture;
        private static string _cultureOf;

        /// <summary>The culture of <see cref="Language"/>, for case; the invariant one where the runtime has none.</summary>
        private static CultureInfo Culture
        {
            get
            {
                if (_culture != null && _cultureOf == Language) return _culture;
                CultureInfo found;
                try
                {
                    found = Language == "en" ? CultureInfo.InvariantCulture : CultureInfo.GetCultureInfo(Language);
                }
                catch (System.ArgumentException) // CultureNotFoundException, and what a runtime without the culture throws
                {
                    found = CultureInfo.InvariantCulture;
                }
                _cultureOf = Language;
                return _culture = found;
            }
        }

        /// <summary>A whole number as the player reads it ("1,204").</summary>
        public static string Number(int value) => value.ToString("N0", CultureInfo.InvariantCulture);

        /// <summary>The per-user setting that names the language (no menu offers it yet: English only at launch).</summary>
        public const string LanguageKey = "simworld.language";

        /// <summary>The language to show: <c>-lang &lt;code&gt;</c> on the command line, else <paramref name="saved"/>
        /// (<see cref="LanguageKey"/>), else "en". A translator tries a file with <c>-lang de</c>.</summary>
        public static string ChosenLanguage(string[] args, string saved)
        {
            if (args != null)
                for (int i = 0; i + 1 < args.Length; i++)
                    if (args[i] == "-lang" && !string.IsNullOrWhiteSpace(args[i + 1])) return args[i + 1].Trim();
            return string.IsNullOrWhiteSpace(saved) ? "en" : saved.Trim();
        }

        /// <summary>The English table as a translation file: a translator's starting point, the same format
        /// <see cref="Parse"/> reads (a line break written as <c>\n</c>), keys in table order.</summary>
        public static string EnglishFile()
        {
            var text = new System.Text.StringBuilder("# simWorld host strings: English. One key = text per line.\n");
            foreach (KeyValuePair<string, string> line in English)
                text.Append(line.Key).Append(" = ").Append(line.Value.Replace("\n", "\\n")).Append('\n');
            return text.ToString();
        }

        /// <summary>
        /// Shows <paramref name="code"/>'s table over English, from <c>Resources/Strings/&lt;code&gt;.txt</c>. "en", an
        /// empty code or a missing file puts English back. Returns whether a table was found.
        /// </summary>
        public static bool UseLanguage(string code)
        {
            if (string.IsNullOrEmpty(code) || code == "en")
            {
                _overlay = null;
                Language = "en";
                return true;
            }
            TextAsset asset = Resources.Load<TextAsset>("Strings/" + code);
            if (asset == null)
            {
                _overlay = null;
                Language = "en";
                return false;
            }
            UseTable(code, asset.text);
            return true;
        }

        /// <summary>Shows a table already read as text (public for a test).</summary>
        public static void UseTable(string code, string text)
        {
            _overlay = Parse(text);
            Language = code;
        }

        /// <summary>
        /// Reads a translation file: one <c>key = text</c> per line; blank lines and lines starting with <c>#</c> are
        /// skipped; <c>\n</c> in the text is a line break. Keys are trimmed, text is trimmed at both ends.
        /// </summary>
        public static Dictionary<string, string> Parse(string text)
        {
            var table = new Dictionary<string, string>();
            if (string.IsNullOrEmpty(text)) return table;
            string[] lines = text.Replace("\r\n", "\n").Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0 || line[0] == '#') continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string key = line.Substring(0, eq).Trim();
                string value = line.Substring(eq + 1).Trim().Replace("\\n", "\n");
                if (key.Length > 0) table[key] = value;
            }
            return table;
        }
    }
}
