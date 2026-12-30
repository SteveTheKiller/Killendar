using System;
using System.Globalization;
using System.Linq;
using System.Reflection;
using Killendar.Controls;
using Killendar.Services;
using Xunit;

namespace Killendar.Tests
{
    // Swedish and Korean are wired in every place the other languages are: the string file, the
    // culture, the Windows display language on first run, and the language menu row.
    public sealed class LocaleWiringTests
    {
        [Theory]
        [InlineData("sv-SE", "SvSE")]
        [InlineData("ko-KR", "KoKR")]
        [InlineData("ar", "Ar")]
        [InlineData("he-IL", "HeIL")]
        [InlineData("fa-IR", "FaIR")]
        [InlineData("ur-PK", "UrPK")]
        [InlineData("hi-IN", "HiIN")]
        [InlineData("id-ID", "IdID")]
        [InlineData("nl-NL", "NlNL")]
        [InlineData("th-TH", "ThTH")]
        public void LocaleMapsToItsFileCultureAndMenuRow(string code, string name)
        {
            var locale = (Locale)Enum.Parse(typeof(Locale), name);
            Assert.Equal(code, LocaleManager.FileFor(locale));
            Assert.Equal(code, LocaleManager.CultureFor(locale).Name);
            Assert.Equal(locale, LocaleManager.LocaleForCulture(new CultureInfo(code)));

            var field = typeof(LanguageMenu).GetField("Languages", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.NotNull(field);
            var rows = (((Locale Loc, string Name, string Code)[])field!.GetValue(null)!)
                .Select(row => (row.Loc, row.Code));
            Assert.Contains((locale, code), rows);
        }

        // The family rule (2026-12-08): a pick leaves the menu open, and a pick across reading directions
        // reopens it turned, beside the rail's new side.
        [Fact]
        public void PickingALanguageLeavesTheMenuOpenAndTurnsIt()
        {
            string root = AppContext.BaseDirectory;
            for (var dir = new System.IO.DirectoryInfo(root); dir != null; dir = dir.Parent)
                if (System.IO.File.Exists(System.IO.Path.Combine(dir.FullName, "Killendar.csproj"))) { root = dir.FullName; break; }
            string menu = System.IO.File.ReadAllText(System.IO.Path.Combine(root, "Controls", "LanguageMenu.cs")).Replace("\r\n", "\n");
            int start = menu.IndexOf("private void LocaleItem_Checked", StringComparison.Ordinal);
            string handler = menu.Substring(start, menu.IndexOf("\n        }", start, StringComparison.Ordinal) - start);
            Assert.DoesNotContain("_localeChanged();\n            _menu.IsOpen = false;", handler);
            Assert.Contains("LayoutDirection.Current != before", handler);
            Assert.Contains("FlyoutPlacement.Attach(_menu, null);", handler);
        }

        [Fact]
        public void KoreanFallsBackToMalgunGothicAndSwedishKeepsTheLatinStack()
        {
            Assert.Contains("Malgun Gothic", UiFontStack.For("ko-KR"));
            Assert.DoesNotContain("Malgun Gothic", UiFontStack.For("sv-SE"));
            Assert.Equal(UiFontStack.For("en-US"), UiFontStack.For("sv-SE"));
        }
    }
}
