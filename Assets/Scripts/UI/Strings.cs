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
    /// <para/>English only at launch (decided 2026-12-27). Screens built from then on take their words from here; older
    /// screens keep theirs until a translation pass converts them. Words that come from the simulation (a refusal's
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

        /// <summary><see cref="Get"/> with <c>{0}</c>-style slots filled.</summary>
        public static string Format(string key, params object[] args) =>
            string.Format(CultureInfo.InvariantCulture, Get(key), args);

        /// <summary>A whole number as the player reads it ("1,204").</summary>
        public static string Number(int value) => value.ToString("N0", CultureInfo.InvariantCulture);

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
