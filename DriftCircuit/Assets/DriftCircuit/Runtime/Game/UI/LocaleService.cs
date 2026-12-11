using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;

namespace DriftCircuit
{
    /// <summary>Loads the 17-language translation table, persists the active locale, and provides script fonts.</summary>
    internal static class LocaleService
    {
        private const string PrefKey = "DriftCircuit.Language";
        private const string ResourcePath = "Translations/drift_circuit_translations";

        private static readonly Dictionary<string, Dictionary<string, string>> Table = new(StringComparer.Ordinal);
        private static readonly Dictionary<string, Font> ScriptFonts = new(StringComparer.Ordinal);
        private static bool loaded;
        private static LocaleCatalog.Language current;

        /// <summary>Raised whenever the active language changes.</summary>
        internal static event Action LanguageChanged;

        /// <summary>Currently active language (defaults to English).</summary>
        internal static LocaleCatalog.Language Current
        {
            get
            {
                EnsureLoaded();
                return current;
            }
        }

        /// <summary>Switches the active language, persists it, and notifies listeners.</summary>
        internal static void SetLanguage(string localeKey)
        {
            EnsureLoaded();
            LocaleCatalog.Language next = LocaleCatalog.Resolve(localeKey);
            if (next.Key == current.Key)
                return;
            current = next;
            PlayerPrefs.SetString(PrefKey, current.Key);
            PlayerPrefs.Save();
            LanguageChanged?.Invoke();
        }

        /// <summary>Cycles to the next language in catalog order.</summary>
        internal static void CycleLanguage()
        {
            EnsureLoaded();
            IReadOnlyList<LocaleCatalog.Language> all = LocaleCatalog.All;
            int idx = 0;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].Key == current.Key)
                {
                    idx = (i + 1) % all.Count;
                    break;
                }
            }
            SetLanguage(all[idx].Key);
        }

        /// <summary>Returns the localized string for <paramref name="key"/> in the active language.</summary>
        internal static string T(string key) => T(key, null);

        /// <summary>Returns the localized string with named <c>{placeholder}</c> substitutions.</summary>
        internal static string T(string key, params (string Name, string Value)[] args)
        {
            EnsureLoaded();
            if (string.IsNullOrEmpty(key))
                return "";
            string value = key;
            if (Table.TryGetValue(key, out Dictionary<string, string> row))
            {
                if (row.TryGetValue(current.Key, out string localized) && !string.IsNullOrEmpty(localized))
                    value = localized;
                else if (row.TryGetValue("english", out string english) && !string.IsNullOrEmpty(english))
                    value = english;
            }
            if (args != null)
            {
                foreach ((string name, string replacement) in args)
                    value = value.Replace("{" + name + "}", replacement ?? "");
            }
            return current.Rtl ? ArabicShaper.FormatForLtrUi(value) : value;
        }

        /// <summary>Applies the active language's font to <paramref name="label"/>.</summary>
        internal static void ApplyFont(Text label, bool bold = false)
        {
            if (!label)
                return;
            EnsureLoaded();
            Font target = FontFor(current, bold);
            if (target && label.font != target)
                label.font = target;
        }

        /// <summary>Returns the UI font for the given language, preserving ChakraPetch for English.</summary>
        internal static Font FontFor(LocaleCatalog.Language language, bool bold)
        {
            if (language == null || language.Key == "english")
                return bold ? UiKit.BoldFont : UiKit.RegularFont;

            string fontName = Path.GetFileNameWithoutExtension(language.Font);
            if (!ScriptFonts.TryGetValue(fontName, out Font loadedFont))
            {
                loadedFont = Resources.Load<Font>("Fonts/" + fontName);
                ScriptFonts[fontName] = loadedFont;
            }
            return loadedFont ? loadedFont : (bold ? UiKit.BoldFont : UiKit.RegularFont);
        }

        /// <summary>Parses the CSV translation table on first access.</summary>
        private static void EnsureLoaded()
        {
            if (loaded)
                return;
            loaded = true;
            current = LocaleCatalog.Resolve(PlayerPrefs.GetString(PrefKey, "english"));

            TextAsset csv = Resources.Load<TextAsset>(ResourcePath);
            if (!csv || string.IsNullOrEmpty(csv.text))
                return;

            List<string[]> rows = ParseCsv(csv.text);
            if (rows.Count < 2)
                return;

            string[] headers = rows[0];
            for (int r = 1; r < rows.Count; r++)
            {
                string[] cols = rows[r];
                if (cols.Length == 0 || string.IsNullOrWhiteSpace(cols[0]))
                    continue;
                string key = cols[0].Trim();
                var map = new Dictionary<string, string>(StringComparer.Ordinal);
                for (int c = 1; c < headers.Length && c < cols.Length; c++)
                    map[headers[c].Trim()] = cols[c];
                Table[key] = map;
            }
        }

        /// <summary>RFC-4180 CSV parser supporting quoted fields and escaped quotes.</summary>
        internal static List<string[]> ParseCsv(string text)
        {
            var rows = new List<string[]>();
            var row = new List<string>();
            var cell = new System.Text.StringBuilder();
            bool inQuotes = false;

            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];
                if (inQuotes)
                {
                    if (ch == '"' && i + 1 < text.Length && text[i + 1] == '"')
                    {
                        cell.Append('"');
                        i++;
                    }
                    else if (ch == '"')
                    {
                        inQuotes = false;
                    }
                    else
                    {
                        cell.Append(ch);
                    }
                }
                else if (ch == '"')
                {
                    inQuotes = true;
                }
                else if (ch == ',')
                {
                    row.Add(cell.ToString());
                    cell.Clear();
                }
                else if (ch == '\r')
                {
                    if (i + 1 < text.Length && text[i + 1] == '\n')
                        i++;
                    row.Add(cell.ToString());
                    rows.Add(row.ToArray());
                    row.Clear();
                    cell.Clear();
                }
                else if (ch == '\n')
                {
                    row.Add(cell.ToString());
                    rows.Add(row.ToArray());
                    row.Clear();
                    cell.Clear();
                }
                else
                {
                    cell.Append(ch);
                }
            }
            if (cell.Length > 0 || row.Count > 0)
            {
                row.Add(cell.ToString());
                rows.Add(row.ToArray());
            }
            return rows;
        }
    }
}
