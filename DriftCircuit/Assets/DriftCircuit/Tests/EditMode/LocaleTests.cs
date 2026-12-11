using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;

namespace DriftCircuit.Tests
{
    public sealed class LocaleTests
    {
        [Test]
        public void CatalogHasAllSeventeenLanguages()
        {
            Assert.That(LocaleCatalog.All.Count, Is.EqualTo(17));
            Assert.That(LocaleCatalog.Resolve("en").Key, Is.EqualTo("english"));
            Assert.That(LocaleCatalog.Resolve("french").Key, Is.EqualTo("eurofrench"));
            Assert.That(LocaleCatalog.Resolve("portuguese").Key, Is.EqualTo("brazilianportuguese"));
            Assert.That(LocaleCatalog.Resolve("zh-Hant").Key, Is.EqualTo("traditionalchinese"));
            Assert.That(LocaleCatalog.Resolve("zh-CN").Key, Is.EqualTo("mandarin"));
            Assert.That(LocaleCatalog.Resolve("ar").Rtl, Is.True);
            Assert.That(LocaleCatalog.Resolve("he").Rtl, Is.True);
            Assert.That(LocaleCatalog.Resolve("unknown-locale").Key, Is.EqualTo("english"));
        }

        [Test]
        public void TranslationCsvCoversAllSeventeenLanguagesAndPlaceholders()
        {
            TextAsset csv = Resources.Load<TextAsset>("Translations/drift_circuit_translations");
            Assert.That(csv, Is.Not.Null);

            List<string[]> rows = LocaleService.ParseCsv(csv.text);
            Assert.That(rows.Count, Is.GreaterThan(40));

            string[] header = rows[0];
            Assert.That(header.Length, Is.EqualTo(18));
            for (int i = 0; i < LocaleCatalog.All.Count; i++)
                Assert.That(header[i + 1].Trim(), Is.EqualTo(LocaleCatalog.All[i].Key));

            var placeholderRegex = new Regex(@"\{[a-zA-Z0-9_]+\}");
            for (int r = 1; r < rows.Count; r++)
            {
                string[] cols = rows[r];
                Assert.That(cols.Length, Is.EqualTo(18), $"Row {r} ({cols[0]}) column count mismatch.");
                string english = cols[1];
                var expectedPlaceholders = new HashSet<string>();
                foreach (Match m in placeholderRegex.Matches(english))
                    expectedPlaceholders.Add(m.Value);

                for (int c = 1; c < cols.Length; c++)
                {
                    Assert.That(string.IsNullOrWhiteSpace(cols[c]), Is.False,
                        $"Empty translation for key '{cols[0]}' in '{header[c]}'.");
                    foreach (string ph in expectedPlaceholders)
                    {
                        Assert.That(cols[c], Does.Contain(ph),
                            $"Missing placeholder '{ph}' for key '{cols[0]}' in '{header[c]}'.");
                    }
                }
            }
        }

        [Test]
        public void ArabicAndHebrewAreFormattedForLtrUi()
        {
            Assert.That(ArabicShaper.FormatForLtrUi("WARDLINE 2157"), Is.EqualTo("WARDLINE 2157"));

            string arabic = ArabicShaper.FormatForLtrUi("سباق الزمن");
            Assert.That(arabic, Is.Not.EqualTo("سباق الزمن"));
            Assert.That(arabic.Length, Is.EqualTo("سباق الزمن".Length));

            string hebrew = ArabicShaper.FormatForLtrUi("מרוץ Epic");
            Assert.That(hebrew, Is.EqualTo("ץורמ Epic"));
        }
    }
}
