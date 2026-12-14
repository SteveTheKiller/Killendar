using System;
using System.Windows.Media;

namespace Killendar.Services
{
    /// <summary>
    /// The family UI font stack for an interface language. Neither Killer Sans UI nor Segoe UI has
    /// CJK glyphs, so the first CJK face after them decides how Chinese, Japanese and Korean text is
    /// drawn: Simplified Chinese takes Microsoft YaHei UI, Japanese Yu Gothic UI and Korean Malgun
    /// Gothic (which has no separate UI cut), the faces Windows uses for those languages.
    /// Microsoft JhengHei UI and Nirmala UI stay at the end for characters the
    /// chosen face lacks, and every other language keeps exactly the stack it always had.
    /// </summary>
    internal static class UiFontStack
    {
        /// <summary>A stack as a font. Avalonia takes one embedded face and lets the system fill in what it lacks, so
        /// there the stack is its first real face; the composite faces and their CJK scale are Windows only.</summary>
        internal static FontFamily Family(Uri fontBase, string stack)
        {
#if NET48
            return new FontFamily(fontBase, stack);
#else
            string face = stack.Split(", ").First(f => !f.StartsWith("./") || !(f.EndsWith(" SC") || f.EndsWith(" JP") || f.EndsWith(" KR") || f.EndsWith(" CJK")));
            return new FontFamily("avares://Killendar/" + face.Replace("./", ""));
#endif
        }

        /// <summary>The system faces after Killer Sans UI, Segoe UI first.</summary>
        internal static string Fallbacks(string? cultureName) =>
            "Segoe UI, " + CjkFace(cultureName ?? "") + "Microsoft JhengHei UI, Nirmala UI";

        /// <summary>Killer Sans UI over the system faces: the interface stack.</summary>
        internal static string For(string? cultureName) => "./Fonts/#Killer Sans UI, " + Fallbacks(cultureName);

        /// <summary>Killer Sans over the system faces: the title bar's file name stack.</summary>
        internal static string Title(string? cultureName) => "./Fonts/#Killer Sans, " + Fallbacks(cultureName);

        /// <summary>Lacquer over the interface stack: the heading stack.</summary>
        internal static string Heading(string? cultureName) => "./Fonts/#Lacquer, " + For(cultureName);

        private static string CjkFace(string name)
        {
            if (IsLanguage(name, "ja")) return "Yu Gothic UI, ";
            if (IsLanguage(name, "ko")) return "Malgun Gothic, ";
            if (!IsLanguage(name, "zh")) return "";
            bool traditional = name.IndexOf("-Hans", StringComparison.OrdinalIgnoreCase) < 0 &&
                               (name.IndexOf("-Hant", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                name.EndsWith("-TW", StringComparison.OrdinalIgnoreCase) ||
                                name.EndsWith("-HK", StringComparison.OrdinalIgnoreCase) ||
                                name.EndsWith("-MO", StringComparison.OrdinalIgnoreCase));
            return traditional ? "" : "Microsoft YaHei UI, ";
        }

        private static bool IsLanguage(string name, string language) =>
            name.Equals(language, StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith(language + "-", StringComparison.OrdinalIgnoreCase);
    }
}
