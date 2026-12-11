using System.Collections.Generic;

namespace DriftCircuit
{
    /// <summary>Stable 17-language catalog shared with Axiom Force.</summary>
    internal static class LocaleCatalog
    {
        /// <summary>Catalog column key, ISO code, selector label, RTL flag, and script font filename.</summary>
        internal sealed class Language
        {
            internal string Key { get; }
            internal string Iso { get; }
            internal string DisplayName { get; }
            internal bool Rtl { get; }
            internal string Font { get; }

            internal Language(string key, string iso, string displayName, bool rtl = false, string font = "NotoSans-Regular.ttf")
            {
                Key = key;
                Iso = iso;
                DisplayName = displayName;
                Rtl = rtl;
                Font = font;
            }
        }

        /// <summary>The seventeen supported languages, in catalog order.</summary>
        internal static IReadOnlyList<Language> All { get; } = new Language[]
        {
            new("english", "en", "English"),
            new("spanish", "es", "Spanish (Español)"),
            new("eurofrench", "fr", "French (Français)"),
            new("brazilianportuguese", "pt_BR", "Portuguese (Português)"),
            new("german", "de", "German (Deutsch)"),
            new("italian", "it", "Italian (Italiano)"),
            new("polish", "pl", "Polish (Polski)"),
            new("arabic", "ar", "Arabic (العربية)", true, "Cairo.ttf"),
            new("turkish", "tr", "Turkish (Türkçe)"),
            new("japanese", "ja", "Japanese (日本語)", false, "NotoSansCJKjp-Regular.otf"),
            new("korean", "ko", "Korean (한국어)", false, "NotoSansCJKkr-Regular.otf"),
            new("mandarin", "zh_CN", "Simplified Chinese (简体中文)", false, "NotoSansCJKsc-Regular.otf"),
            new("hebrew", "he", "Hebrew (עברית)", true, "NotoSansHebrew.ttf"),
            new("traditionalchinese", "zh_TW", "Traditional Chinese (繁體中文)", false, "NotoSansCJKtc-Regular.otf"),
            new("indonesian", "id", "Indonesian (Bahasa Indonesia)"),
            new("vietnamese", "vi", "Vietnamese (Tiếng Việt)"),
            new("thai", "th", "Thai (ไทย)", false, "NotoSansThai.ttf")
        };

        /// <summary>Resolves a catalog key or ISO/region alias; unsupported locales fall back to English.</summary>
        internal static Language Resolve(string locale)
        {
            string value = (locale ?? "").Trim().Replace('-', '_').ToLowerInvariant();
            foreach (Language language in All)
                if (value == language.Key || value == language.Iso.ToLowerInvariant())
                    return language;
            if (value == "french") return All[2];
            if (value == "portuguese") return All[3];
            string code = value.Split('_')[0];
            if (code == "zh")
                return value.Contains("hant") || value.Contains("tw") || value.Contains("hk") || value.Contains("mo")
                    ? All[13] : All[11];
            if (code == "iw") return All[12];
            if (code == "in") return All[14];
            foreach (Language language in All)
                if (code == language.Iso.Split('_')[0])
                    return language;
            return All[0];
        }
    }
}
