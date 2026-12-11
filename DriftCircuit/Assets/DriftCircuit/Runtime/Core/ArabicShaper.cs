using System.Collections.Generic;
using System.Text;

namespace DriftCircuit
{
    /// <summary>
    /// Shapes Arabic letters into contextual Presentation Forms-B and reverses Arabic/Hebrew
    /// runs so UnityEngine.UI.Text (which is left-to-right only) renders RTL scripts properly.
    /// </summary>
    internal static class ArabicShaper
    {
        private static readonly Dictionary<char, (char Isolated, char Final, char Initial, char Medial)> Forms = new()
        {
            ['\u0621'] = ('\uFE80', '\0', '\0', '\0'),
            ['\u0622'] = ('\uFE81', '\uFE82', '\0', '\0'),
            ['\u0623'] = ('\uFE83', '\uFE84', '\0', '\0'),
            ['\u0624'] = ('\uFE85', '\uFE86', '\0', '\0'),
            ['\u0625'] = ('\uFE87', '\uFE88', '\0', '\0'),
            ['\u0626'] = ('\uFE89', '\uFE8A', '\uFE8B', '\uFE8C'),
            ['\u0627'] = ('\uFE8D', '\uFE8E', '\0', '\0'),
            ['\u0628'] = ('\uFE8F', '\uFE90', '\uFE91', '\uFE92'),
            ['\u0629'] = ('\uFE93', '\uFE94', '\0', '\0'),
            ['\u062A'] = ('\uFE95', '\uFE96', '\uFE97', '\uFE98'),
            ['\u062B'] = ('\uFE99', '\uFE9A', '\uFE9B', '\uFE9C'),
            ['\u062C'] = ('\uFE9D', '\uFE9E', '\uFE9F', '\uFEA0'),
            ['\u062D'] = ('\uFEA1', '\uFEA2', '\uFEA3', '\uFEA4'),
            ['\u062E'] = ('\uFEA5', '\uFEA6', '\uFEA7', '\uFEA8'),
            ['\u062F'] = ('\uFEA9', '\uFEAA', '\0', '\0'),
            ['\u0630'] = ('\uFEAB', '\uFEAC', '\0', '\0'),
            ['\u0631'] = ('\uFEAD', '\uFEAE', '\0', '\0'),
            ['\u0632'] = ('\uFEAF', '\uFEB0', '\0', '\0'),
            ['\u0633'] = ('\uFEB1', '\uFEB2', '\uFEB3', '\uFEB4'),
            ['\u0634'] = ('\uFEB5', '\uFEB6', '\uFEB7', '\uFEB8'),
            ['\u0635'] = ('\uFEB9', '\uFEBA', '\uFEBB', '\uFEBC'),
            ['\u0636'] = ('\uFEBD', '\uFEBE', '\uFEBF', '\uFEC0'),
            ['\u0637'] = ('\uFEC1', '\uFEC2', '\uFEC3', '\uFEC4'),
            ['\u0638'] = ('\uFEC5', '\uFEC6', '\uFEC7', '\uFEC8'),
            ['\u0639'] = ('\uFEC9', '\uFECA', '\uFECB', '\uFECC'),
            ['\u063A'] = ('\uFECD', '\uFECE', '\uFECF', '\uFED0'),
            ['\u0640'] = ('\u0640', '\u0640', '\u0640', '\u0640'),
            ['\u0641'] = ('\uFED1', '\uFED2', '\uFED3', '\uFED4'),
            ['\u0642'] = ('\uFED5', '\uFED6', '\uFED7', '\uFED8'),
            ['\u0643'] = ('\uFED9', '\uFEDA', '\uFEDB', '\uFEDC'),
            ['\u0644'] = ('\uFEDD', '\uFEDE', '\uFEDF', '\uFEE0'),
            ['\u0645'] = ('\uFEE1', '\uFEE2', '\uFEE3', '\uFEE4'),
            ['\u0646'] = ('\uFEE5', '\uFEE6', '\uFEE7', '\uFEE8'),
            ['\u0647'] = ('\uFEE9', '\uFEEA', '\uFEEB', '\uFEEC'),
            ['\u0648'] = ('\uFEED', '\uFEEE', '\0', '\0'),
            ['\u0649'] = ('\uFEEF', '\uFEF0', '\0', '\0'),
            ['\u064A'] = ('\uFEF1', '\uFEF2', '\uFEF3', '\uFEF4'),
        };

        private static readonly Dictionary<char, (char Isolated, char Final)> LamAlef = new()
        {
            ['\u0622'] = ('\uFEF5', '\uFEF6'),
            ['\u0623'] = ('\uFEF7', '\uFEF8'),
            ['\u0625'] = ('\uFEF9', '\uFEFA'),
            ['\u0627'] = ('\uFEFB', '\uFEFC'),
        };

        /// <summary>Shapes Arabic and reverses Arabic/Hebrew runs for LTR Unity UI Text.</summary>
        internal static string FormatForLtrUi(string text)
        {
            if (string.IsNullOrEmpty(text))
                return text ?? string.Empty;

            bool hasArabic = ContainsArabic(text);
            bool hasHebrew = ContainsHebrew(text);
            if (!hasArabic && !hasHebrew)
                return text;

            string shaped = hasArabic ? ShapeArabic(text) : text;
            return ReverseRtlRuns(shaped);
        }

        private static string ShapeArabic(string text)
        {
            var output = new StringBuilder(text.Length);
            for (int i = 0; i < text.Length; i++)
            {
                char current = text[i];
                if (IsTransparent(current) || !Forms.TryGetValue(current, out var form))
                {
                    output.Append(current);
                    continue;
                }

                if (current == '\u0644')
                {
                    int alefIndex = NextNonTransparentIndex(text, i + 1);
                    if (alefIndex >= 0 && LamAlef.TryGetValue(text[alefIndex], out var ligature))
                    {
                        bool prevConnects = ConnectsLeft(PreviousNonTransparent(text, i - 1));
                        output.Append(prevConnects ? ligature.Final : ligature.Isolated);
                        for (int t = i + 1; t < alefIndex; t++)
                            output.Append(text[t]);
                        i = alefIndex;
                        continue;
                    }
                }

                bool joinPrev = ConnectsLeft(PreviousNonTransparent(text, i - 1)) && form.Final != '\0';
                bool joinNext = ConnectsRight(NextNonTransparent(text, i + 1)) && form.Initial != '\0';

                char glyph = (joinPrev, joinNext) switch
                {
                    (true, true) => form.Medial != '\0' ? form.Medial : form.Final,
                    (true, false) => form.Final,
                    (false, true) => form.Initial,
                    (false, false) => form.Isolated
                };
                output.Append(glyph);
            }
            return output.ToString();
        }

        private static bool ContainsArabic(string text)
        {
            foreach (char c in text)
                if (c >= '\u0600' && c <= '\u06FF')
                    return true;
            return false;
        }

        private static bool ContainsHebrew(string text)
        {
            foreach (char c in text)
                if (c >= '\u0590' && c <= '\u05FF')
                    return true;
            return false;
        }

        private static bool IsTransparent(char c) =>
            (c >= '\u064B' && c <= '\u065F') || c == '\u0670';

        private static int NextNonTransparentIndex(string text, int start)
        {
            for (int i = start; i < text.Length; i++)
                if (!IsTransparent(text[i]))
                    return i;
            return -1;
        }

        private static char PreviousNonTransparent(string text, int start)
        {
            for (int i = start; i >= 0; i--)
                if (!IsTransparent(text[i]))
                    return text[i];
            return '\0';
        }

        private static char NextNonTransparent(string text, int start)
        {
            int idx = NextNonTransparentIndex(text, start);
            return idx >= 0 ? text[idx] : '\0';
        }

        private static bool ConnectsLeft(char c) =>
            Forms.TryGetValue(c, out var form) && form.Initial != '\0';

        private static bool ConnectsRight(char c) =>
            Forms.TryGetValue(c, out var form) && form.Final != '\0';

        private static bool IsRtlGlyph(char c) =>
            (c >= '\u0600' && c <= '\u06FF')
            || (c >= '\uFE70' && c <= '\uFEFF')
            || (c >= '\u0590' && c <= '\u05FF');

        private static string ReverseRtlRuns(string text)
        {
            char[] chars = text.ToCharArray();
            int i = 0;
            while (i < chars.Length)
            {
                if (!IsRtlGlyph(chars[i]))
                {
                    i++;
                    continue;
                }

                int start = i;
                int end = i;
                while (i < chars.Length)
                {
                    if (IsRtlGlyph(chars[i]))
                    {
                        end = i;
                        i++;
                    }
                    else if (chars[i] == ' ' && i + 1 < chars.Length && IsRtlGlyph(chars[i + 1]))
                    {
                        i++;
                    }
                    else
                    {
                        break;
                    }
                }

                System.Array.Reverse(chars, start, end - start + 1);
            }
            return new string(chars);
        }
    }
}
