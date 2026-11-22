using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

using UnityEngine;

namespace SimWorldHost
{
    /// <summary>
    /// Turns a defName into a colour, for a renderer that has no art yet.
    ///
    /// <para/><b>The seam hands the host a defName and nothing else</b> — no colour, no category, by
    /// design. So this is entirely the host's guess, and it is kept in its own file because it is policy
    /// rather than rendering: it will be replaced wholesale when real models land, and a test can pin its
    /// behaviour without standing a renderer up.
    ///
    /// <para/>Two rules it follows. <b>Stable</b>: the same defName is the same colour in every session
    /// and on every machine, because <c>string.GetHashCode</c> is explicitly not stable across processes
    /// and a rock that changes colour between runs is a bug report waiting to happen — the same discipline
    /// that makes the core pick mesh variants from a ThingId rather than a roll. <b>Legible</b>: a pure
    /// hash is stable and distinct but meaningless, and a first render that paints shallow water olive and
    /// soil pink is worse than useless, because it is confidently wrong about the one thing the reader is
    /// checking.
    /// </summary>
    public static class DefColors
    {
        /// <summary>Reserved for an empty or missing defName: nothing in content should ever be this.</summary>
        public static readonly Color Missing = new Color(0.8f, 0f, 0.8f);

        /// <summary>The colour for a defName.</summary>
        public static Color For(string defName)
        {
            if (string.IsNullOrEmpty(defName)) return Missing;

            uint h = Hash(defName);
            float hue = (h % 3600u) / 3600f;
            float sat = 0.32f + ((h >> 12) % 43u) / 100f;   // 0.32 .. 0.74
            float val = 0.42f + ((h >> 21) % 47u) / 100f;   // 0.42 .. 0.88
            return Family(defName, hue, sat, val);
        }

        /// <summary>
        /// Nudges an already-hashed HSV into a family the eye expects, where the name says one plainly.
        ///
        /// <para/><b>This carries no authority.</b> Matching on name stems is the soft form of the mistake
        /// the seam's trap 4 warns about — a content pack whose stone def is not spelled "stone" simply
        /// falls through to the hash, which is exactly why the hash has to stay good on its own rather than
        /// become a fallback nobody looks at. The real fix is for the seam to carry a category per palette
        /// entry; that is a core change to propose, not something to fake convincingly on this side.
        /// </summary>
        public static Color Family(string defName, float hue, float sat, float val)
        {
            if (string.IsNullOrEmpty(defName)) return Missing;

            // The palette wins. Everything below is the fallback for a name the palette has no swatch for.
            if (TryPalette(defName, out Color swatch)) return swatch;

            string k = defName.ToLowerInvariant();
            uint h = Hash(defName);

            float famHue;
            float satScale;
            float valBias;

            // Order matters: "Sandstone" is stone, not sand, and "ChunkGranite" is stone, not a chunk of
            // anything in particular. Most specific first.
            if (Has(k, "water", "marsh")) { famHue = 0.56f; satScale = 1.20f; valBias = -0.05f; }
            else if (Has(k, "ice", "snow")) { famHue = 0.52f; satScale = 0.30f; valBias = 0.25f; }
            else if (Has(k, "gold")) { famHue = 0.13f; satScale = 1.40f; valBias = 0.10f; }
            else if (Has(k, "silver")) { famHue = 0.00f; satScale = 0.08f; valBias = 0.22f; }
            else if (Has(k, "steel")) { famHue = 0.58f; satScale = 0.18f; valBias = 0.00f; }
            else if (Has(k, "stone", "rock", "granite", "limestone", "slate", "marble", "gravel", "chunk"))
            {
                famHue = 0.08f; satScale = 0.22f; valBias = 0.00f;
            }
            else if (Has(k, "plant", "tree", "grass", "bush", "berry")) { famHue = 0.28f; satScale = 1.10f; valBias = 0.00f; }
            else if (Has(k, "sand")) { famHue = 0.11f; satScale = 0.70f; valBias = 0.10f; }
            else if (Has(k, "soil", "mud", "dirt", "earth")) { famHue = 0.07f; satScale = 0.75f; valBias = -0.05f; }
            else if (Has(k, "wood", "log")) { famHue = 0.08f; satScale = 0.90f; valBias = 0.00f; }
            else
            {
                // No family the name admits to. The hash alone, which is the honest answer.
                return Color.HSVToRGB(hue, sat, val);
            }

            // Keep a slice of the hash inside the family, so two soils still read apart.
            float shifted = Repeat01(famHue + ((h % 1000u) / 1000f - 0.5f) * 0.05f);
            return Color.HSVToRGB(shifted, Clamp01(sat * satScale), Clamp01(val + valBias));
        }

        // ------------------------------------------------------------------ palette.json

        /// <summary>Where the asset pipeline delivers the palette, as a <c>Resources.Load</c> path.</summary>
        public const string PaletteResourcePath = "Palette/palette";

        private static bool _paletteAttempted;
        private static Dictionary<string, string> _swatches;   // swatch name -> hex
        private static Dictionary<string, string> _terrain;    // terrain defName -> swatch name

        /// <summary>True when a palette.json was found and parsed.</summary>
        public static bool PaletteLoaded { get { EnsurePalette(); return _swatches != null; } }

        /// <summary>The palette's <c>version</c> field, 0 when no palette is loaded.</summary>
        public static int PaletteVersion { get { EnsurePalette(); return _paletteVersion; } }

        private static int _paletteVersion;

        /// <summary>
        /// The palette colour for a terrain defName (through its swatch) or a swatch name. Exact match
        /// first, then case-insensitive. False when there is no palette or the name is in neither map.
        /// </summary>
        public static bool TryPalette(string defName, out Color color)
        {
            color = default;
            EnsurePalette();
            if (_swatches == null || string.IsNullOrEmpty(defName)) return false;

            string hex = Lookup(defName, StringComparison.Ordinal) ?? Lookup(defName, StringComparison.OrdinalIgnoreCase);
            return hex != null && ColorUtility.TryParseHtmlString(hex, out color);
        }

        /// <summary>Re-reads the palette, from <paramref name="source"/> or else from Resources.</summary>
        public static void ReloadPalette(TextAsset source = null)
        {
            if (source == null) source = Resources.Load<TextAsset>(PaletteResourcePath);
            LoadPaletteJson(source != null ? source.text : null);
        }

        /// <summary>
        /// Replaces the palette with this JSON text. Null, empty or malformed text leaves no palette
        /// loaded, so every name falls back to the hashed family colour.
        /// </summary>
        public static void LoadPaletteJson(string json)
        {
            _paletteAttempted = true;
            _swatches = null;
            _terrain = null;
            _paletteVersion = 0;
            if (string.IsNullOrWhiteSpace(json)) return;

            // The one try/catch in this file, and deliberate: the file arrives from another repository's
            // pipeline, and a bad drop must cost the palette colours, not the renderer.
            try
            {
                if (!(new MiniJson(json).ParseDocument() is Dictionary<string, object> root)) return;
                Dictionary<string, string> swatches = StringMap(root, "swatches");
                if (swatches == null) return;
                _terrain = StringMap(root, "terrain") ?? new Dictionary<string, string>();
                _swatches = swatches;
                _paletteVersion = root.TryGetValue("version", out object v) && v is double d ? (int)d : 0;
            }
            catch (FormatException e)
            {
                _swatches = null;
                _terrain = null;
                _paletteVersion = 0;
                Debug.LogWarning($"palette.json is malformed; falling back to hashed colours. {e.Message}");
            }
        }

        private static void EnsurePalette()
        {
            if (!_paletteAttempted) ReloadPalette();
        }

        private static string Lookup(string name, StringComparison cmp)
        {
            string swatchName = Find(_terrain, name, cmp);
            if (swatchName != null) return Find(_swatches, swatchName, StringComparison.Ordinal);
            return Find(_swatches, name, cmp);
        }

        private static string Find(Dictionary<string, string> map, string key, StringComparison cmp)
        {
            if (cmp == StringComparison.Ordinal) return map.TryGetValue(key, out string hit) ? hit : null;
            foreach (KeyValuePair<string, string> kv in map)
            {
                if (string.Equals(kv.Key, key, cmp)) return kv.Value;
            }
            return null;
        }

        private static Dictionary<string, string> StringMap(Dictionary<string, object> root, string key)
        {
            if (!root.TryGetValue(key, out object o) || !(o is Dictionary<string, object> obj)) return null;
            var map = new Dictionary<string, string>(obj.Count, StringComparer.Ordinal);
            foreach (KeyValuePair<string, object> kv in obj)
            {
                if (kv.Value is string s) map[kv.Key] = s;
            }
            return map;
        }

        /// <summary>
        /// Just enough JSON for palette.json: objects, arrays, strings, numbers, true/false/null.
        /// <c>JsonUtility</c> cannot deserialize a dictionary, and both maps in the file are dictionaries.
        /// Throws <see cref="FormatException"/> on anything it does not understand.
        /// </summary>
        private sealed class MiniJson
        {
            private readonly string _s;
            private int _i;

            public MiniJson(string s) { _s = s; }

            public object ParseDocument()
            {
                object v = Value();
                Ws();
                if (_i != _s.Length) throw Fail("trailing text");
                return v;
            }

            private object Value()
            {
                Ws();
                if (_i >= _s.Length) throw Fail("unexpected end");
                char c = _s[_i];
                if (c == '{') return Obj();
                if (c == '[') return Arr();
                if (c == '"') return Str();
                if (Word("true")) return true;
                if (Word("false")) return false;
                if (Word("null")) return null;
                return Num();
            }

            private Dictionary<string, object> Obj()
            {
                var o = new Dictionary<string, object>(StringComparer.Ordinal);
                _i++;
                if (Peek('}')) return o;
                do
                {
                    Ws();
                    string k = Str();
                    Expect(':');
                    o[k] = Value();
                } while (Peek(','));
                Expect('}');
                return o;
            }

            private List<object> Arr()
            {
                var a = new List<object>();
                _i++;
                if (Peek(']')) return a;
                do { a.Add(Value()); } while (Peek(','));
                Expect(']');
                return a;
            }

            private string Str()
            {
                if (_i >= _s.Length || _s[_i] != '"') throw Fail("expected string");
                var sb = new StringBuilder();
                for (_i++; _i < _s.Length; _i++)
                {
                    char c = _s[_i];
                    if (c == '"') { _i++; return sb.ToString(); }
                    if (c != '\\') { sb.Append(c); continue; }
                    if (++_i >= _s.Length) break;
                    switch (_s[_i])
                    {
                        case 'n': sb.Append('\n'); break;
                        case 't': sb.Append('\t'); break;
                        case 'r': sb.Append('\r'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'u':
                            if (_i + 4 >= _s.Length
                                || !int.TryParse(_s.Substring(_i + 1, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int code))
                            {
                                throw Fail("bad \\u escape");
                            }
                            sb.Append((char)code);
                            _i += 4;
                            break;
                        default: sb.Append(_s[_i]); break;   // \" \\ \/
                    }
                }
                throw Fail("unterminated string");
            }

            private double Num()
            {
                int start = _i;
                while (_i < _s.Length && "+-0123456789.eE".IndexOf(_s[_i]) >= 0) _i++;
                if (_i == start || !double.TryParse(_s.Substring(start, _i - start), NumberStyles.Float, CultureInfo.InvariantCulture, out double d))
                {
                    throw Fail("expected a value");
                }
                return d;
            }

            private bool Word(string w)
            {
                if (string.CompareOrdinal(_s, _i, w, 0, w.Length) != 0) return false;
                _i += w.Length;
                return true;
            }

            private bool Peek(char c)
            {
                Ws();
                if (_i < _s.Length && _s[_i] == c) { _i++; return true; }
                return false;
            }

            private void Expect(char c)
            {
                if (!Peek(c)) throw Fail($"expected '{c}'");
            }

            private void Ws()
            {
                while (_i < _s.Length && char.IsWhiteSpace(_s[_i])) _i++;
            }

            private FormatException Fail(string what) => new FormatException($"{what} at offset {_i}");
        }

        /// <summary>
        /// FNV-1a. Chosen over <c>string.GetHashCode</c> for one reason: the runtime is free to randomise
        /// that per process, and this colour has to survive a save, a reload and a different machine.
        /// </summary>
        public static uint Hash(string s)
        {
            unchecked
            {
                uint h = 2166136261u;
                for (int i = 0; i < s.Length; i++)
                {
                    h ^= s[i];
                    h *= 16777619u;
                }
                return h;
            }
        }

        private static bool Has(string lowered, params string[] stems)
        {
            for (int i = 0; i < stems.Length; i++)
            {
                if (lowered.Contains(stems[i])) return true;
            }
            return false;
        }

        private static float Clamp01(float v)
        {
            return v < 0f ? 0f : (v > 1f ? 1f : v);
        }

        private static float Repeat01(float v)
        {
            v -= Mathf.Floor(v);
            return v < 0f ? v + 1f : v;
        }
    }
}
